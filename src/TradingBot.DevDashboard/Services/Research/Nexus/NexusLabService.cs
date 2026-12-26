using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TradingBot.DevDashboard.Services.Research.Nexus;

/// <summary>
/// PROJECT NEXUS – Research Lab (nur lesen): Sitzungsliste mit Datum, Sitzungsdaten-Fenster bis zu einem Cursor und das
/// Entscheidungsprotokoll des Strategiekerns. Pakete erzeugt research/nexus/session_export.py außerhalb des Repos.
/// Keine Berechnung von Signalen, keine Execution-Referenz, keine Orders.
/// </summary>
public sealed partial class NexusLabService
{
    public NexusConfig Config { get; }
    private readonly object _cacheGate = new();
    private readonly LinkedList<(string Key, NexusSessionPackage Pkg)> _cache = new();
    private const int CacheSize = 3;

    public NexusLabService(NexusConfig config) { Config = config; }

    [GeneratedRegex("^[0-9a-f]{16}$")] private static partial Regex IdRx();
    public static bool ValidId(string? id) => id is not null && IdRx().IsMatch(id);

    public sealed record IndexEntry(string Id, DateOnly Day, long StartNs);

    private static IReadOnlyList<IndexEntry> ReadIndex(string? path)
    {
        var list = new List<IndexEntry>();
        if (path is null || !File.Exists(path)) return list;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (JsonNode.Parse(fs)?["sessions"] is not JsonArray arr) return list;
            foreach (var n in arr)
            {
                var id = n?["id"]?.GetValue<string>();
                var day = n?["day"]?.GetValue<string>();
                if (!ValidId(id) || day is null || n?["startNs"] is not JsonValue sv || !sv.TryGetValue<long>(out var st)) continue;
                if (!DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) continue;
                list.Add(new IndexEntry(id!, d, st));
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException) { }
        return list;
    }

    /// <summary>Lab-Pool (sessions/_lab.json, mit Datum).</summary>
    public IReadOnlyList<IndexEntry> LabIndex() => ReadIndex(Config.SessionsDir is { } s ? Path.Combine(s, "_lab.json") : null);
    /// <summary>Blind-Pool (blind/mapping.json) – NUR serverseitig verwenden, nie an den Browser.</summary>
    internal IReadOnlyList<IndexEntry> BlindMapping() => ReadIndex(Config.BlindDir is { } b ? Path.Combine(b, "mapping.json") : null);

    public string? PackageDir(string id) => !ValidId(id) || Config.SessionsDir is null ? null : Path.Combine(Config.SessionsDir, id);

    /// <summary>Paket laden (geprüft, zwischengespeichert). Null, wenn nicht vorhanden.</summary>
    public NexusSessionPackage? Package(string id)
    {
        var dir = PackageDir(id);
        if (dir is null || !File.Exists(Path.Combine(dir, "meta.json"))) return null;
        var stamp = id + "|" + File.GetLastWriteTimeUtc(Path.Combine(dir, "meta.json")).Ticks.ToString(CultureInfo.InvariantCulture);
        lock (_cacheGate)
        {
            for (var n = _cache.First; n is not null; n = n.Next)
                if (n.Value.Key == stamp) { _cache.Remove(n); _cache.AddFirst(n); return n.Value.Pkg; }
        }
        var pkg = NexusSessionPackage.Load(dir);
        if (pkg.Id != id) throw new InvalidDataException("Paketkennung passt nicht zum Ordner");
        lock (_cacheGate)
        {
            _cache.AddFirst((stamp, pkg));
            while (_cache.Count > CacheSize) _cache.RemoveLast();
        }
        return pkg;
    }

    public static string WeekdayDe(DateOnly d) => CultureInfo.GetCultureInfo("de-DE").DateTimeFormat.GetDayName(d.DayOfWeek);

    /// <summary>Sitzungsliste des Labs: Lab-Pool plus bereits aufgedeckte Blind-Sitzungen (Datum erst nach dem Aufdecken).</summary>
    public JsonObject Sessions(IReadOnlySet<string>? revealedBlindIds = null)
    {
        var items = new JsonArray();
        void Add(IndexEntry e, string source)
        {
            var meta = PackageDir(e.Id) is { } dir ? NexusSessionPackage.ReadMeta(dir) : null;
            if (meta is null || meta["pool"]?.GetValue<string>() != source) return;
            items.Add(new JsonObject
            {
                ["id"] = e.Id, ["day"] = NexusDecisionLog.DayText(e.Day), ["weekday"] = WeekdayDe(e.Day), ["source"] = source,
                ["dev"] = Config.IsDev(e.Day), ["sessionKind"] = meta["sessionKind"]?.DeepClone(), ["hasDecisions"] = DecisionFile(e.Id, e.Day) is not null,
            });
        }
        foreach (var e in LabIndex()) Add(e, "lab");
        if (revealedBlindIds is { Count: > 0 })
            foreach (var e in BlindMapping().Where(x => revealedBlindIds.Contains(x.Id))) Add(e, "blind");
        var sorted = new JsonArray(items.OrderBy(x => x!["day"]!.GetValue<string>(), StringComparer.Ordinal).Select(x => x!.DeepClone()).ToArray());
        return new JsonObject
        {
            ["configured"] = Config.SessionsDir is not null && Directory.Exists(Config.SessionsDir), ["rootSource"] = Config.RootSource, ["items"] = sorted,
        };
    }

    /// <summary>Entscheidungsdatei einer Sitzung: decisions/&lt;id&gt;.json, sonst decisions/&lt;Tag&gt;.json. Null, wenn keine.</summary>
    public string? DecisionFile(string id, DateOnly day)
    {
        if (Config.DecisionsDir is not { } d || !ValidId(id)) return null;
        foreach (var n in new[] { id + ".json", NexusDecisionLog.DayText(day) + ".json" })
        {
            var p = Path.Combine(d, n);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>Protokoll laden und prüfen. Found = Datei vorhanden; Log null + Errors = abgelehnt.</summary>
    public (bool Found, NexusDecisionLog? Log, List<string> Errors) LoadDecisionLog(string id, DateOnly day, long startNs, NexusSessionPackage pkg)
    {
        var path = DecisionFile(id, day);
        if (path is null) return (false, null, []);
        string txt;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            txt = sr.ReadToEnd();
        }
        catch (IOException ex) { return (true, null, ["Datei nicht lesbar: " + ex.Message]); }
        var tick = pkg.Instruments.TryGetValue("MNQ", out var m) ? m.TickSize : 0.25m;
        var (log, errs) = NexusDecisionLog.Parse(txt, NexusDecisionLog.DayText(day), startNs, startNs + pkg.SessionLenMs * 1_000_000L, tick);
        return (true, log, errs);
    }

    public const string NoDecisions = "Keine Entscheidungsdaten des Strategiekerns für diese Sitzung";

    /// <summary>Entscheidungsprotokoll für das Lab (Zeiten relativ, echte Preise). Ohne Datei: ausdrücklich leer.</summary>
    public (int Status, JsonObject Body) LabDecisions(string id)
    {
        if (!ValidId(id)) return (400, Err("Ungültige Sitzungskennung."));
        var e = LabIndex().FirstOrDefault(x => x.Id == id);
        if (e is null) return (404, Err("Sitzung nicht im Lab."));
        var pkg = Package(id);
        if (pkg is null) return (404, Err("Sitzungspaket fehlt."));
        return (200, DecisionsBody(id, e.Day, e.StartNs, pkg, 0, true));
    }

    internal JsonObject DecisionsBody(string id, DateOnly day, long startNs, NexusSessionPackage pkg, int priceOffsetTicks, bool includeDay)
    {
        var (found, log, errs) = LoadDecisionLog(id, day, startNs, pkg);
        if (!found) return new JsonObject { ["available"] = false, ["reason"] = NoDecisions };
        if (log is null) return new JsonObject { ["available"] = false, ["invalid"] = true, ["reason"] = "Entscheidungsprotokoll abgelehnt (Formfehler)", ["errors"] = new JsonArray(errs.Select(x => (JsonNode)x).ToArray()) };
        var tick = pkg.Instruments["MNQ"].TickSize;
        return log.ToClient(startNs, priceOffsetTicks, tick, includeDay);
    }

    public static JsonObject Err(string msg) => new() { ["error"] = msg };

    /// <summary>Gemeinsamer Fenster-Writer (Lab und Blind). Header schreibt die Kopffelder.</summary>
    public byte[] WindowJson(NexusSessionPackage pkg, int fromMs, int toMs, IReadOnlyDictionary<string, int>? offsets, bool withContext,
        Action<Utf8JsonWriter> header)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            header(w);
            w.WriteNumber("sessionLenMs", pkg.SessionLenMs);
            w.WriteNumber("rthOpenMs", pkg.RthOpenMs);
            w.WriteNumber("rthCloseMs", pkg.RthCloseMs);
            w.WriteNumber("orMinutes", Config.OpeningRangeMinutes);
            w.WriteNumber("ibMinutes", Config.InitialBalanceMinutes);
            w.WriteStartArray("scales"); foreach (var s in pkg.Scales) w.WriteNumberValue(s); w.WriteEndArray();
            w.WriteNumber("fromMs", fromMs);
            w.WriteNumber("toMs", toMs);
            w.WriteStartObject("instruments");
            foreach (var (name, ins) in pkg.Instruments)
            {
                w.WritePropertyName(name);
                ins.WriteWindow(w, fromMs, toMs, offsets is not null && offsets.TryGetValue(name, out var off) ? off : 0);
            }
            w.WriteEndObject();
            if (withContext) { w.WritePropertyName("context"); pkg.ContextWithOffset(offsets).WriteTo(w); }
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    /// <summary>Lab-Fenster [0, toMs) (Standard: ganze Sitzung). Die Darstellung im Browser schneidet zusätzlich am Cursor ab.</summary>
    public (int Status, byte[]? Json, string? Error) LabWindow(string id, int? toMs)
    {
        if (!ValidId(id)) return (400, null, "Ungültige Sitzungskennung.");
        var e = LabIndex().FirstOrDefault(x => x.Id == id);
        if (e is null) return (404, null, "Sitzung nicht im Lab.");
        NexusSessionPackage? pkg;
        try { pkg = Package(id); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or KeyNotFoundException or InvalidOperationException or OverflowException)
        { return (422, null, "Sitzungspaket ungültig: " + ex.Message); }
        if (pkg is null) return (404, null, "Sitzungspaket fehlt.");
        if (pkg.Pool != "lab") return (404, null, "Sitzung nicht im Lab.");
        var to = Math.Clamp((toMs ?? pkg.SessionLenMs) / 1000 * 1000, 0, pkg.SessionLenMs);
        var json = WindowJson(pkg, 0, to, null, true, w =>
        {
            w.WriteString("mode", "lab");
            w.WriteString("id", id);
            w.WriteString("day", NexusDecisionLog.DayText(e.Day));
            w.WriteString("weekday", WeekdayDe(e.Day));
            w.WriteNumber("anchorUtcMs", e.StartNs / 1_000_000);
            w.WriteNumber("cursorMs", to);
        });
        return (200, json, null);
    }

    /// <summary>Für Tests/Diagnose: Paket-Kopf eines Lab-Pakets.</summary>
    public string? DataRoot => Config.Root;
}
