using System.Text.Json;
using System.Text.RegularExpressions;

namespace TradingBot.DevDashboard.Services.DataCenter;

/// <summary>
/// Nur lesend: Übersicht der lokalen MNQ-Tickdatenbank (research/data-engine: tickdb.py + dlm.py).
/// Liest ausschließlich <c>catalog.json</c>, Tages-Manifeste (<c>*.manifest.json</c>) und die Zustandsdatei des Download-Managers –
/// nie die Parquet-Dateien selbst, keine Marktdaten über die API. Kein Start/Stopp von Downloads (das macht der Collector).
/// Zwei Quellen: <c>genesis</c> (Standard; historische kontinuierliche MNQ-Datenbank) und <c>replay</c> (alte ATAS-Replay-Datenbank).
/// genesis: FOB_GENESIS_TICKDB → fob-local.json „genesisTickdbRoot“ → A:\FOB-Data\TickDB-Continuous (falls vorhanden);
///          Zustand FOB_GENESIS_STATE → „genesisTickdbState“ → Geschwisterordner _state\genesis.
/// replay:  FOB_TICKDB → fob-local.json „tickdbRoot“; Zustand FOB_TICKDB_STATE → „tickdbState“ → &lt;root&gt;\_state.
/// fob-local.json wird nur gelesen, nie geschrieben.
/// </summary>
public sealed partial class DataCenterService
{
    private readonly string? _fixedRoot, _fixedState;
    public DataCenterService(string? root = null, string? stateDir = null) { _fixedRoot = root; _fixedState = stateDir; }

    public static readonly string[] Statuses = { "COMPLETE", "COMPLETE_SINGLE_SOURCE", "COMPLETE_THIN_MARKET", "PARTIAL", "CONTRACT_UNCERTAIN", "SUSPECT",
        "DOWNLOADING", "MISSING", "SOURCE_INVALID", "CORRUPT", "UNAVAILABLE", "MARKET_CLOSED", "UNVERIFIED" };

    /// <summary>Vollständig geprüfte Tage (alle COMPLETE-Varianten).</summary>
    public static bool IsComplete(string s) => s.StartsWith("COMPLETE", StringComparison.Ordinal);

    public const string SourceGenesis = "genesis", SourceReplay = "replay";
    public static string NormalizeSource(string? s) => string.Equals(s, SourceReplay, StringComparison.OrdinalIgnoreCase) ? SourceReplay : SourceGenesis;
    private const string GenesisDefaultRoot = @"A:\FOB-Data\TickDB-Continuous";

    public sealed record DayRow(string Day, string? Contract, string Status, string? Kind, long? Trades, long? Volume, long? Delta, long? Bytes,
        double? MaxGapSeconds, string? Source, string? Speed, IReadOnlyList<string> Reasons, string? FirstTradeUtc, string? LastTradeUtc,
        bool HasManifest, string? LastError);

    public sealed record Progress(bool Running, string? Paused, string? CurrentDay, string? UpdatedUtc, IReadOnlyList<JsonElement> LastEvents,
        double? SecondsPerDayAvg, int OpenDays, double? HoursRemaining);

    public sealed record View(bool Configured, string? Root, string RootSource, string? StateDir, IReadOnlyList<DayRow> Days,
        IReadOnlyDictionary<string, int> ByStatus, long TotalBytes, long TotalTrades, long? FreeBytes, Progress? Download, string? Note,
        string ForwardFrom = ForwardFromDefault, IReadOnlyList<string>? StateDirs = null, long? CacheFreeBytes = null, string? CacheDir = null,
        string Source = SourceGenesis, int CompleteDays = 0);

    /// <summary>Ab hier gehören Tage dem Live-Recorder (Forward), nie der historischen Datenbank (wie dlm.py „forwardFrom“).</summary>
    public const string ForwardFromDefault = "2026-12-14";

    /// <summary>Wurzel der GENESIS-Tickdatenbank (nur Pfadauflösung, kein Scan).</summary>
    public string? GenesisRoot() => ResolveRoot(SourceGenesis).root;

    private (string? root, string source) ResolveRoot(string source = SourceReplay)
    {
        if (_fixedRoot is not null) return (_fixedRoot, "fest (Test)");
        if (source == SourceGenesis)
        {
            var g = Environment.GetEnvironmentVariable("FOB_GENESIS_TICKDB");
            if (!string.IsNullOrWhiteSpace(g)) return (g, "FOB_GENESIS_TICKDB");
            var gl = LocalJson("genesisTickdbRoot");
            if (gl is not null) return (gl, "%APPDATA%\\FOB\\fob-local.json (genesis)");
            return Directory.Exists(GenesisDefaultRoot) ? (GenesisDefaultRoot, "GENESIS-Standardordner") : (null, "GENESIS-Datenbank nicht gefunden");
        }
        var env = Environment.GetEnvironmentVariable("FOB_TICKDB");
        if (!string.IsNullOrWhiteSpace(env)) return (env, "FOB_TICKDB");
        var v = LocalJson("tickdbRoot");
        return v is not null ? (v, "%APPDATA%\\FOB\\fob-local.json") : (null, "nicht konfiguriert");
    }

    private string? ResolveState(string? root, string source = SourceReplay)
    {
        if (_fixedState is not null) return _fixedState;
        if (_fixedRoot is not null) return root is null ? null : Path.Combine(root, "_state");   // Test: nie die Maschinen-Konfiguration lesen
        if (source == SourceGenesis)
        {
            var g = Environment.GetEnvironmentVariable("FOB_GENESIS_STATE");
            if (!string.IsNullOrWhiteSpace(g)) return g;
            var gl = LocalJson("genesisTickdbState");
            if (gl is not null) return gl;
            var parent = root is null ? null : Directory.GetParent(Path.GetFullPath(root))?.FullName;
            return parent is null ? null : Path.Combine(parent, "_state", "genesis");
        }
        var env = Environment.GetEnvironmentVariable("FOB_TICKDB_STATE");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        return LocalJson("tickdbState") ?? (root is null ? null : Path.Combine(root, "_state"));
    }

    private static string? LocalJson(string key)
    {
        try
        {
            var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FOB", "fob-local.json");
            if (!File.Exists(p)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(p));
            return doc.RootElement.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.String && e.GetString() is { Length: > 0 } s ? s : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static JsonElement? ReadJson(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(fs);
            return doc.RootElement.Clone();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static string? Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static long? Long(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l) ? l : null;
    private static double? Dbl(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    private static IReadOnlyList<string> Strs(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList() : Array.Empty<string>();

    public View Get(DateTimeOffset now, string? source = null)
    {
        var srcKind = _fixedRoot is not null && source is null ? SourceReplay : NormalizeSource(source);
        var (root, src) = ResolveRoot(srcKind);
        if (root is null)
            return new View(false, null, src, null, Array.Empty<DayRow>(), new Dictionary<string, int>(), 0, 0, null, null,
                srcKind == SourceGenesis
                    ? "GENESIS-Datenbank nicht gefunden: FOB_GENESIS_TICKDB setzen oder „genesisTickdbRoot“ in %APPDATA%\\FOB\\fob-local.json."
                    : "Tickdatenbank nicht konfiguriert: „tickdbRoot“ in %APPDATA%\\FOB\\fob-local.json setzen (oder FOB_TICKDB).",
                Source: srcKind);
        var stateDir = ResolveState(root, srcKind);
        var rows = new Dictionary<string, DayRow>();
        if (ReadJson(Path.Combine(root, "catalog.json")) is { } cat && cat.TryGetProperty("days", out var days) && days.ValueKind == JsonValueKind.Array)
        {
            foreach (var d in days.EnumerateArray())
            {
                var day = Str(d, "tradingDay"); if (day is null) continue;
                rows[day] = new DayRow(day, Str(d, "contract"), Str(d, "status") ?? "UNVERIFIED", null, Long(d, "trades"), Long(d, "volume"), Long(d, "delta"),
                    Long(d, "bytes"), Dbl(d, "maxGapSeconds"), Str(d, "dataSource"), Str(d, "replaySpeed"), Strs(d, "statusReasons"),
                    Str(d, "firstTradeUtc"), Str(d, "lastTradeUtc"), true, null);
            }
        }
        // Mehrere Zustandsordner (z. B. _state = Jahresplan, _state_probe = Probetag): Tage zusammenführen; Fortschritt = zuletzt aktualisierter.
        var stateDirs = new List<string>();
        if (stateDir is not null) stateDirs.Add(stateDir);
        if (_fixedState is null && srcKind == SourceReplay && Directory.Exists(root))
            foreach (var extra in Directory.GetDirectories(root, "_state*").OrderBy(x => x, StringComparer.Ordinal))
                if (!stateDirs.Any(x => string.Equals(Path.GetFullPath(x), Path.GetFullPath(extra), StringComparison.OrdinalIgnoreCase))) stateDirs.Add(extra);
        Progress? prog = null; DateTimeOffset progAt = DateTimeOffset.MinValue;
        var mergedFromState = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sdir in stateDirs)
        {
            if (ReadJson(Path.Combine(sdir, "download_state.json")) is not { } st) continue;
            string? current = null; var secs = new List<double>(); int open = 0;
            if (st.TryGetProperty("days", out var sd) && sd.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in sd.EnumerateObject())
                {
                    var e = p.Value; var status = Str(e, "status") ?? "MISSING";
                    if (status == "DOWNLOADING") current = p.Name;
                    if (!IsComplete(status) && status is not ("MARKET_CLOSED" or "UNAVAILABLE")) open++;
                    if (IsComplete(status) && Dbl(e, "probeSeconds") is { } s) secs.Add(s);
                    string? err = e.TryGetProperty("lastError", out var le) && le.ValueKind == JsonValueKind.Object ? Str(le, "why") : null;
                    if (rows.TryGetValue(p.Name, out var have))
                    {
                        // Manifest = Wahrheit über die Daten; nur „läuft gerade“ und Fehlertext kommen aus dem Zustand.
                        bool fromManifest = have.HasManifest;
                        var st2 = status == "DOWNLOADING" ? "DOWNLOADING" : fromManifest ? have.Status : Better(have.Status, status);
                        rows[p.Name] = have with { Status = st2, Kind = Str(e, "kind") ?? have.Kind, LastError = err ?? have.LastError };
                    }
                    else
                    {
                        rows[p.Name] = new DayRow(p.Name, Str(e, "contract"), status, Str(e, "kind"), null, null, null, null, null, null, null,
                            Str(e, "why") is { } w ? new[] { w } : Array.Empty<string>(), null, null, false, err);
                    }
                    mergedFromState.Add(p.Name);
                }
            }
            var updated = Str(st, "updatedUtc");
            var at = updated is not null && DateTimeOffset.TryParse(updated, out var u) ? u : DateTimeOffset.MinValue;
            bool running = current is not null && at != DateTimeOffset.MinValue && (now - at).TotalMinutes < 120;
            var ev = st.TryGetProperty("events", out var evs) && evs.ValueKind == JsonValueKind.Array ? evs.EnumerateArray().TakeLast(12).ToList() : new List<JsonElement>();
            double? avg = secs.Count > 0 ? Math.Round(secs.Average()) : null;
            var pr = new Progress(running, Str(st, "paused"), current, updated, ev, avg, open, avg is null ? null : Math.Round(open * avg.Value / 3600.0, 1));
            if (prog is null || (running && !prog.Running) || (running == prog.Running && at > progAt)) { prog = pr; progAt = at; }
        }
        var list = rows.Values.OrderBy(r => r.Day, StringComparer.Ordinal).ToList();
        var by = Statuses.ToDictionary(s => s, s => list.Count(r => r.Status == s));
        long? free = null;
        try { var full = Path.GetFullPath(root); var drive = new DriveInfo(Path.GetPathRoot(full)!); if (drive.IsReady) free = drive.AvailableFreeSpace; } catch (Exception) { }
        string? cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ATAS", "Cache_v2");
        long? cacheFree = null;
        try { if (Directory.Exists(cacheDir)) { var target = new DirectoryInfo(cacheDir).LinkTarget ?? cacheDir; var dr = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(target))!); if (dr.IsReady) cacheFree = dr.AvailableFreeSpace; } else cacheDir = null; }
        catch (Exception) { }
        return new View(true, root, src, stateDir, list, by, list.Sum(r => r.Bytes ?? 0), list.Sum(r => r.Trades ?? 0), free, prog,
            Directory.Exists(root) ? null : "Ordner existiert (noch) nicht – es wurden noch keine Tage gespeichert.",
            ForwardFromDefault, stateDirs, cacheFree, cacheDir, srcKind, list.Count(r => IsComplete(r.Status)));
    }

    // Zwei Zustände desselben Tages ohne Manifest: der „weitere“ gewinnt (DOWNLOADING > PARTIAL > MISSING …).
    private static string Better(string a, string b)
    {
        static int R(string s) => s switch { "DOWNLOADING" => 6, _ when IsComplete(s) => 5, "PARTIAL" => 4, "UNVERIFIED" => 3, "CORRUPT" => 2, "MARKET_CLOSED" => 1, "UNAVAILABLE" => 1, _ => 0 };
        return R(b) > R(a) ? b : a;
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")] private static partial Regex DayRx();
    [GeneratedRegex(@"^(?:[A-Z]{2,4}[FGHJKMNQUVXZ]\d|[A-Z]{2,4}\.CONT)$")] private static partial Regex ContractRx();

    /// <summary>Manifest eines Tages (Status, Zahlen, Lücken, Quelle, Prüfsummen). Nur validierte Namen, kein freier Pfad.</summary>
    public JsonElement? Day(string day, string contract, string instrument = "MNQ", string? source = null)
    {
        if (!DayRx().IsMatch(day ?? "") || !ContractRx().IsMatch(contract ?? "") || !Regex.IsMatch(instrument, "^[A-Z]{2,4}$"))
            throw new ArgumentException("Ungültiger Tag/Kontrakt");
        var (root, _) = ResolveRoot(_fixedRoot is not null && source is null ? SourceReplay : NormalizeSource(source));
        if (root is null) return null;
        return ReadJson(Path.Combine(root, instrument, contract!, day![..4], day + ".manifest.json"));
    }
}
