using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using TradingBot.Application.Sessions;

namespace TradingBot.DevDashboard.Services.Research;

// Betrieb des Vorwärtsregisters (docs/FORWARD_OPERATIONS.md). Ruft ausschließlich die unveränderten, eingefrorenen Pfade auf:
// ForwardIngest (Forward.cs – jede Session genau einmal, erster Abschluss bleibt, vor dem Freeze nie) und danach ShadowCompare (Shadow.cs – P1-Journal nur anhängen).
// Keine eigene Session-, Lücken- oder Signallogik, keine Orders, keine Broker-Verbindung, kein Eingriff in ATAS.
// Genau EIN Register wird automatisch gespeist: das, dessen Pfad in der maschinenlokalen Festlegung (%APPDATA%\FOB\forward-register.json) steht.

public sealed record ForwardSetupFile(string? RegisterDir, string? CaptureRoot, string? BackupDir, string? Note);
public sealed record ForwardAutoRun(string Utc, string Trigger, int New, int Unchanged, int Rejected, int Running, List<string> Results, string? Shadow, string? Backup, string? Error);
public sealed record ForwardAutoStatus(bool Enabled, string State, string Reason, string RegisterDir, string? CentralDir, string CaptureRoot, string MarkerPath, string? BackupDir,
    string? NextRunUtc, string? NextTrigger, ForwardAutoRun? Last, List<ForwardAutoRun> Recent, string LogPath);

public sealed partial class OrderflowV2Service
{
    /// <summary>Mitschnittordner der Bridge, falls er außerhalb des Repos liegt (maschinenlokale Festlegung). Null = artifacts/atas-capture des Repos.</summary>
    public string? CaptureRootOverride { get; init; }
    /// <summary>Verzeichnis des B/R0-Vorwärtsregisters dieses Backends.</summary>
    public string ForwardRegisterDir => FwdDir;
    /// <summary>Verzeichnis des P1-Shadow-Journals dieses Backends.</summary>
    public string ShadowJournalDir => ShadowDir;
    /// <summary>Mitschnittordner, aus dem dieses Backend Vorwärtssessions einliest.</summary>
    public string ForwardCaptureRoot => CaptureRoot;
}

/// <summary>Reine Hilfsfunktionen des automatischen Imports (testbar ohne Dienst, Daten oder Netz).</summary>
public static class ForwardAuto
{
    /// <summary>Puffer nach Sessionende. ForwardIngest schließt eine Session frühestens 5 min nach ihrem Ende ab.</summary>
    public static readonly TimeSpan AfterSessionEnd = TimeSpan.FromMinutes(10);

    public static string DefaultMarkerPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FOB", "forward-register.json");

    /// <summary>Maschinenlokale Festlegung lesen. Fehlt oder unlesbar: null (dann gilt alles wie bisher: Repo-Pfade, kein automatischer Import).</summary>
    public static ForwardSetupFile? ParseSetup(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var d = JsonDocument.Parse(json);
            string? S(string k) => d.RootElement.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
            return new ForwardSetupFile(S("registerDir"), S("captureRoot"), S("backupDir"), S("note"));
        }
        catch (JsonException) { return null; }
    }

    public static ForwardSetupFile? LoadSetup(string markerPath)
    {
        try { return File.Exists(markerPath) ? ParseSetup(File.ReadAllText(markerPath)) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>Mitschnittordner: ausdrückliche Konfiguration vor Festlegung vor Repo-Standard.</summary>
    public static string CaptureRoot(string? configured, ForwardSetupFile? setup, string repoDefault) =>
        configured is { Length: > 0 } c ? c : setup?.CaptureRoot is { Length: > 0 } s ? s : repoDefault;

    /// <summary>Automatischer Import nur, wenn die Festlegung existiert und auf genau dieses Register zeigt.</summary>
    public static (bool Enabled, string Reason) Central(ForwardSetupFile? setup, string ownRegisterDir, bool configEnabled)
    {
        if (!configEnabled) return (false, "per Konfiguration ausgeschaltet (ForwardAutoIngest:Enabled = false) – „Neue Sessions einlesen“ bleibt möglich");
        if (setup is null) return (false, "keine Festlegung des zentralen Registers (forward-register.json fehlt oder unlesbar) – „Neue Sessions einlesen“ bleibt möglich");
        if (setup.RegisterDir is null) return (false, "Festlegung ohne registerDir");
        return SamePath(setup.RegisterDir, ownRegisterDir)
            ? (true, "zentrales Register – Import automatisch nach jedem Sessionende")
            : (false, $"dieses Backend ist nicht das zentrale Register (zentral: {setup.RegisterDir}) – kein automatischer Import, damit nur EIN Register gespeist wird");
    }

    public static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Nächster Importzeitpunkt: Ende der nächsten Session des Plans plus Puffer.</summary>
    public static (DateTimeOffset At, string Why)? NextRun(TradingSessionSchedule plan, DateTimeOffset now, TimeSpan delay)
    {
        var d0 = DateOnly.FromDateTime(now.UtcDateTime);
        for (var d = d0.AddDays(-1); d <= d0.AddDays(10); d = d.AddDays(1))
            foreach (var w in plan.WindowsFor(d).OrderBy(w => w.EndUtc))
                if (w.EndUtc + delay > now) return (w.EndUtc + delay, $"{w.Key} {w.Day:yyyy-MM-dd} beendet");
        return null;
    }

    /// <summary>Ergebniszeilen von ForwardIngest zählen („Key Tag: neu (…)“, „unverändert“, „abgelehnt: …“, „läuft noch – …“).</summary>
    public static (int New, int Unchanged, int Rejected, int Running) Count(IEnumerable<string> results)
    {
        int n = 0, u = 0, r = 0, run = 0;
        foreach (var line in results)
        {
            var i = line.IndexOf(": ", StringComparison.Ordinal);
            var res = i >= 0 ? line[(i + 2)..] : line;
            if (res.StartsWith("neu", StringComparison.Ordinal)) n++;
            else if (res.StartsWith("unverändert", StringComparison.Ordinal)) u++;
            else if (res.StartsWith("abgelehnt", StringComparison.Ordinal)) r++;
            else if (res.StartsWith("läuft noch", StringComparison.Ordinal)) run++;
        }
        return (n, u, r, run);
    }

    /// <summary>Sicherung, nur anhängen: Sessiondateien werden kopiert, wenn sie im Ziel fehlen (vorhandene nie überschrieben);
    /// veränderliche Dateien (Ledger, Entscheidungen, P1-Journal) als neuer Schnappschuss, sobald sich ihr Inhalt gegenüber dem letzten geändert hat.</summary>
    public static int Backup(string registerDir, string shadowDir, string backupRoot, DateTimeOffset now)
    {
        int copied = 0;
        string stamp = now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var sessSrc = Path.Combine(registerDir, "sessions");
        if (Directory.Exists(sessSrc))
        {
            var sessDst = Path.Combine(backupRoot, "b-r0", "sessions");
            Directory.CreateDirectory(sessDst);
            foreach (var f in Directory.EnumerateFiles(sessSrc))
            {
                var dst = Path.Combine(sessDst, Path.GetFileName(f));
                if (File.Exists(dst)) continue;
                File.Copy(f, dst, overwrite: false);
                copied++;
            }
        }
        copied += Snapshot(Path.Combine(registerDir, "ledger.json"), Path.Combine(backupRoot, "b-r0"), "ledger", ".json", stamp);
        copied += Snapshot(Path.Combine(registerDir, "decisions.ndjson"), Path.Combine(backupRoot, "b-r0"), "decisions", ".ndjson", stamp);
        copied += Snapshot(Path.Combine(shadowDir, "journal.ndjson"), Path.Combine(backupRoot, "alpha3-shadow"), "journal", ".ndjson", stamp);
        return copied;
    }

    private static int Snapshot(string src, string dstDir, string prefix, string ext, string stamp)
    {
        if (!File.Exists(src)) return 0;
        byte[] data;
        using (var fs = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var ms = new MemoryStream()) { fs.CopyTo(ms); data = ms.ToArray(); }
        Directory.CreateDirectory(dstDir);
        var last = Directory.EnumerateFiles(dstDir, $"{prefix}-*{ext}").OrderBy(x => x, StringComparer.Ordinal).LastOrDefault();
        if (last is not null && SHA256.HashData(File.ReadAllBytes(last)).AsSpan().SequenceEqual(SHA256.HashData(data))) return 0;
        var dst = Path.Combine(dstDir, $"{prefix}-{stamp}{ext}");
        if (File.Exists(dst)) return 0;
        using (var w = new FileStream(dst, FileMode.CreateNew, FileAccess.Write)) w.Write(data);
        return 1;
    }
}

/// <summary>Hintergrunddienst: nach jedem Sessionende (+10 min) und beim Backend-Start beendete Vorwärtssessions einlesen, danach P1 nachrechnen und sichern.
/// Protokoll (nur anhängen): artifacts/strategy-research/forward/auto-ingest.ndjson.</summary>
public sealed class ForwardAutoIngestService : BackgroundService
{
    private readonly OrderflowV2Service _svc;
    private readonly TradingSessionSchedule _plan;
    private readonly string _markerPath;
    private readonly bool _configEnabled;
    private readonly TimeSpan _startupDelay;
    private readonly ILogger<ForwardAutoIngestService>? _log;
    private readonly object _lock = new();
    private readonly List<ForwardAutoRun> _recent = new();
    private readonly SemaphoreSlim _one = new(1, 1);
    private (DateTimeOffset At, string Why)? _next;
    private string _state = "startet";

    public ForwardAutoIngestService(OrderflowV2Service svc, TradingSessionSchedule plan, string markerPath, bool configEnabled, TimeSpan startupDelay,
        ILogger<ForwardAutoIngestService>? log = null)
    {
        _svc = svc; _plan = plan; _markerPath = markerPath; _configEnabled = configEnabled; _startupDelay = startupDelay; _log = log;
    }

    private string LogPath => Path.Combine(Path.GetDirectoryName(_svc.ForwardRegisterDir)!, "auto-ingest.ndjson");
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private (bool Enabled, string Reason, ForwardSetupFile? Setup) Evaluate()
    {
        var setup = ForwardAuto.LoadSetup(_markerPath);
        var (en, why) = ForwardAuto.Central(setup, _svc.ForwardRegisterDir, _configEnabled);
        return (en, why, setup);
    }

    public ForwardAutoStatus Status()
    {
        var (en, why, setup) = Evaluate();
        lock (_lock)
            return new ForwardAutoStatus(en, en ? _state : "aus", why, _svc.ForwardRegisterDir, setup?.RegisterDir, _svc.ForwardCaptureRoot, _markerPath, setup?.BackupDir,
                _next is { } n ? Iso(n.At) : null, _next?.Why, _recent.FirstOrDefault(), _recent.ToList(), LogPath);
    }

    /// <summary>Ein Durchlauf: Import (idempotent) → P1-Shadow nachrechnen (Journal nur anhängen) → Sicherung. Läuft nie doppelt gleichzeitig.</summary>
    public async Task<ForwardAutoRun> RunOnceAsync(string trigger, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            var started = DateTimeOffset.UtcNow;
            lock (_lock) _state = "liest ein";
            List<string> results = new(); string? err = null, shadow = null, backup = null;
            try { results = (await Task.Run(() => _svc.ForwardIngest(), ct)).Results; }
            catch (Exception e) when (e is not OperationCanceledException) { err = "Import: " + e.Message; }
            var (n, u, rej, run) = ForwardAuto.Count(results);
            if (err is null)
            {
                try
                {
                    var sv = await Task.Run(() => _svc.ShadowCompare(), ct);
                    shadow = $"P1-Shadow nachgerechnet: {sv.CompleteSessions} vollständige Sessions, {sv.AccountDays.Count} Kontotage" + (sv.AccountStart is { } st ? $", Start {st}" : ", Konto nicht gestartet");
                }
                catch (Exception e) when (e is not OperationCanceledException) { shadow = "P1-Shadow nicht gerechnet: " + e.Message; }
            }
            var setup = ForwardAuto.LoadSetup(_markerPath);
            if (setup?.BackupDir is { } bd)
            {
                try { int c = ForwardAuto.Backup(_svc.ForwardRegisterDir, _svc.ShadowJournalDir, bd, started); backup = c == 0 ? $"Sicherung aktuell ({bd})" : $"{c} Datei(en) gesichert nach {bd}"; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { backup = "Sicherung fehlgeschlagen: " + e.Message; }
            }
            var r = new ForwardAutoRun(Iso(started), trigger, n, u, rej, run, results, shadow, backup, err);
            lock (_lock) { _recent.Insert(0, r); if (_recent.Count > 20) _recent.RemoveAt(_recent.Count - 1); _state = "aktiv"; }
            try { Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!); await File.AppendAllTextAsync(LogPath, JsonSerializer.Serialize(r) + "\n", ct); }
            catch (IOException e) { _log?.LogWarning("Vorwärtsimport-Protokoll nicht geschrieben: {Msg}", e.Message); }
            _log?.LogInformation("Vorwärtsimport ({Trigger}): neu {New}, unverändert {Unchanged}, abgelehnt {Rejected}{Err}", trigger, n, u, rej, err is null ? "" : " – " + err);
            return r;
        }
        finally { _one.Release(); }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var (en, why, _) = Evaluate();
        if (!en) { lock (_lock) _state = "aus"; _log?.LogInformation("Automatischer Vorwärtsimport aus: {Why}", why); return; }
        lock (_lock) _state = "aktiv";
        try { await Task.Delay(_startupDelay, ct); } catch (OperationCanceledException) { return; }
        try { await RunOnceAsync("Backend-Start: beendete Sessions nachholen", ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            var next = ForwardAuto.NextRun(_plan, DateTimeOffset.UtcNow, ForwardAuto.AfterSessionEnd);
            lock (_lock) _next = next;
            var wait = next is { } nx ? nx.At - DateTimeOffset.UtcNow : TimeSpan.FromHours(6);
            if (wait > TimeSpan.FromHours(1)) wait = TimeSpan.FromHours(1);          // stündlich neu bewerten (Ruhezustand, Uhr)
            if (wait > TimeSpan.Zero) { try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { return; } }
            if (next is not { } due || DateTimeOffset.UtcNow < due.At) continue;
            if (!Evaluate().Enabled) { lock (_lock) _state = "aus"; continue; }    // Festlegung geändert (Umzug): nicht mehr zentral
            try { await RunOnceAsync(due.Why, ct); } catch (OperationCanceledException) { return; }
        }
    }
}
