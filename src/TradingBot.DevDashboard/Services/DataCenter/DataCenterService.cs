using System.Text.Json;
using System.Text.RegularExpressions;

namespace TradingBot.DevDashboard.Services.DataCenter;

/// <summary>
/// Nur lesend: Übersicht der lokalen MNQ-Tickdatenbank (research/data-engine: tickdb.py + dlm.py).
/// Liest ausschließlich <c>catalog.json</c>, Tages-Manifeste (<c>*.manifest.json</c>) und die Zustandsdatei des Download-Managers –
/// nie die Parquet-Dateien selbst, keine Marktdaten über die API. Kein Start/Stopp von Downloads (das macht der Collector).
/// Ordner: FOB_TICKDB → %APPDATA%\FOB\fob-local.json „tickdbRoot“; Zustand: FOB_TICKDB_STATE → „tickdbState“ → &lt;root&gt;\_state.
/// </summary>
public sealed partial class DataCenterService
{
    private readonly string? _fixedRoot, _fixedState;
    public DataCenterService(string? root = null, string? stateDir = null) { _fixedRoot = root; _fixedState = stateDir; }

    public static readonly string[] Statuses = { "COMPLETE", "PARTIAL", "DOWNLOADING", "MISSING", "CORRUPT", "UNAVAILABLE", "MARKET_CLOSED", "UNVERIFIED" };

    public sealed record DayRow(string Day, string? Contract, string Status, string? Kind, long? Trades, long? Volume, long? Delta, long? Bytes,
        double? MaxGapSeconds, string? Source, string? Speed, IReadOnlyList<string> Reasons, string? FirstTradeUtc, string? LastTradeUtc,
        bool HasManifest, string? LastError);

    public sealed record Progress(bool Running, string? Paused, string? CurrentDay, string? UpdatedUtc, IReadOnlyList<JsonElement> LastEvents,
        double? SecondsPerDayAvg, int OpenDays, double? HoursRemaining);

    public sealed record View(bool Configured, string? Root, string RootSource, string? StateDir, IReadOnlyList<DayRow> Days,
        IReadOnlyDictionary<string, int> ByStatus, long TotalBytes, long TotalTrades, long? FreeBytes, Progress? Download, string? Note,
        string ForwardFrom = ForwardFromDefault, IReadOnlyList<string>? StateDirs = null, long? CacheFreeBytes = null, string? CacheDir = null);

    /// <summary>Ab hier gehören Tage dem Live-Recorder (Forward), nie der historischen Datenbank (wie dlm.py „forwardFrom“).</summary>
    public const string ForwardFromDefault = "2026-12-14";

    private (string? root, string source) ResolveRoot()
    {
        if (_fixedRoot is not null) return (_fixedRoot, "fest (Test)");
        var env = Environment.GetEnvironmentVariable("FOB_TICKDB");
        if (!string.IsNullOrWhiteSpace(env)) return (env, "FOB_TICKDB");
        var v = LocalJson("tickdbRoot");
        return v is not null ? (v, "%APPDATA%\\FOB\\fob-local.json") : (null, "nicht konfiguriert");
    }

    private string? ResolveState(string? root)
    {
        if (_fixedState is not null) return _fixedState;
        if (_fixedRoot is not null) return root is null ? null : Path.Combine(root, "_state");   // Test: nie die Maschinen-Konfiguration lesen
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

    public View Get(DateTimeOffset now)
    {
        var (root, src) = ResolveRoot();
        if (root is null)
            return new View(false, null, src, null, Array.Empty<DayRow>(), new Dictionary<string, int>(), 0, 0, null, null,
                "Tickdatenbank nicht konfiguriert: „tickdbRoot“ in %APPDATA%\\FOB\\fob-local.json setzen (oder FOB_TICKDB).");
        var stateDir = ResolveState(root);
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
        if (_fixedState is null && Directory.Exists(root))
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
                    if (status is not ("COMPLETE" or "MARKET_CLOSED" or "UNAVAILABLE")) open++;
                    if (status == "COMPLETE" && Dbl(e, "probeSeconds") is { } s) secs.Add(s);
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
            ForwardFromDefault, stateDirs, cacheFree, cacheDir);
    }

    // Zwei Zustände desselben Tages ohne Manifest: der „weitere“ gewinnt (DOWNLOADING > PARTIAL > MISSING …).
    private static string Better(string a, string b)
    {
        static int R(string s) => s switch { "DOWNLOADING" => 6, "COMPLETE" => 5, "PARTIAL" => 4, "UNVERIFIED" => 3, "CORRUPT" => 2, "MARKET_CLOSED" => 1, "UNAVAILABLE" => 1, _ => 0 };
        return R(b) > R(a) ? b : a;
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")] private static partial Regex DayRx();
    [GeneratedRegex(@"^[A-Z]{2,4}[FGHJKMNQUVXZ]\d$")] private static partial Regex ContractRx();

    /// <summary>Manifest eines Tages (Status, Zahlen, Lücken, Quelle, Prüfsummen). Nur validierte Namen, kein freier Pfad.</summary>
    public JsonElement? Day(string day, string contract, string instrument = "MNQ")
    {
        if (!DayRx().IsMatch(day ?? "") || !ContractRx().IsMatch(contract ?? "") || !Regex.IsMatch(instrument, "^[A-Z]{2,4}$"))
            throw new ArgumentException("Ungültiger Tag/Kontrakt");
        var (root, _) = ResolveRoot();
        if (root is null) return null;
        return ReadJson(Path.Combine(root, instrument, contract!, day![..4], day + ".manifest.json"));
    }
}
