using System.Globalization;
using System.Text;
using System.Text.Json;
using TradingBot.DevDashboard.Services.Demo;
using TradingBot.TickStore;

namespace TradingBot.DevDashboard.Services.CommandCenter;

/// <summary>
/// Dauerhafter Recorder-Watchdog. Unterscheidet sechs Stufen, jede mit eigenem Nachweis:
/// 1 Marktdaten empfangen · 2 Ticks verarbeitet · 3 auf die Platte geschrieben · 4 wieder lesbar · 5 Datei wächst · 6 Dashboard aktuell.
/// Grundsatz (Lehre aus Recorder 1.3.0, 22.12.2026): ein steigender interner Zähler allein gilt NIE als funktionierende Aufnahme –
/// „Aufnahme ok“ verlangt sichtbare Datei, lesbaren Inhalt und Wachstum auf der Platte. Nur lesend; öffnet Dateien so, dass der Recorder nie blockiert wird.
/// </summary>
public sealed class RecorderWatchdog : BackgroundService
{
    public const int SampleSeconds = 5;
    const int HistoryCap = 240;   // 20 Minuten
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    readonly Func<string> _root;
    readonly MarketHub _hub;
    readonly Func<DateTimeOffset, (DateTimeOffset? LastTradeWall, bool Connected)?> _adapterFeed;
    readonly object _g = new();
    readonly List<Sample> _hist = new();
    View? _last;

    public sealed record Sample(string T, long? Written, long? FileBytes, string? File, string? LastTickInFile, long HubSeq);
    public sealed record Level(int N, string Id, string Label, string State, string Value, string Evidence, string Source);
    public sealed record View(string GeneratedUtc, string Overall, string Headline, string? RecorderVersion, string? Contract, string? LiveFile, string? LiveFilePath,
        List<Level> Levels, List<Sample> History, List<string> Rules, BackfillInfo? Backfill = null, List<DayRow>? Days = null);
    /// <summary>Nachladen aus der ATAS-Historie laut recorder-status.json (Start-Nachladen + ab 1.3.2 automatische Live-Lücken).</summary>
    public sealed record BackfillInfo(int? Planned, int? Pending, long? HistTicks, long? LiveGaps, string? LastLiveGap, int? HistoryTradingDays, int? LiveGapSeconds);
    /// <summary>Bestand je Handelstag (Tagesdatei-Meta + offene Teile) – Lücken sind sichtbar, nicht versteckt.</summary>
    public sealed record DayRow(string Day, string Status, long Count, int Gaps, double GapMinutes, double? London, double? NewYork, int OpenParts, string? LastUtc);

    (DateTimeOffset At, string? Contract, List<DayRow> Rows) _days;
    List<DayRow> Days(string root, string? contract, DateTimeOffset now)
    {
        if (contract is null) return new();
        lock (_g) if (_days.Contract == contract && (now - _days.At).TotalSeconds < 60) return _days.Rows;
        List<DayRow> rows;
        try
        {
            rows = TickStorage.Overview(root).Rows.Where(r => r.Contract == contract).OrderByDescending(r => r.Day, StringComparer.Ordinal).Take(7)
                .Select(r => new DayRow(r.Day, r.Status, r.Count, r.Gaps, Math.Round(r.GapMinutes, 1), r.CoveragePct.TryGetValue("London", out var l) ? l : null,
                    r.CoveragePct.TryGetValue("New York", out var n) ? n : null, r.OpenParts, r.LastUtc?.ToString("O", Inv))).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { rows = new(); }
        lock (_g) _days = (now, contract, rows);
        return rows;
    }

    public RecorderWatchdog(Func<string> tickRoot, MarketHub hub, Func<DateTimeOffset, (DateTimeOffset? LastTradeWall, bool Connected)?> adapterFeed)
    { _root = tickRoot; _hub = hub; _adapterFeed = adapterFeed; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { Tick(DateTimeOffset.UtcNow); } catch { /* Watchdog darf nie den Host stoppen */ }
            try { await Task.Delay(TimeSpan.FromSeconds(SampleSeconds), stop); } catch (TaskCanceledException) { break; }
        }
    }

    public View Current(DateTimeOffset now)
    {
        lock (_g) if (_last is { } v && (now - DateTimeOffset.Parse(v.GeneratedUtc, Inv)).TotalSeconds < SampleSeconds * 2) return v;
        return Tick(now);
    }

    /// <summary>Eine Messung (öffentlich für Tests).</summary>
    public View Tick(DateTimeOffset now)
    {
        string root = _root();
        JsonElement rec = default; bool hasRec = false; double? recAge = null;
        var rp = Path.Combine(root, "recorder-status.json");
        try
        {
            if (File.Exists(rp))
            {
                using var fs = new FileStream(rp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var d = JsonDocument.Parse(fs);
                rec = d.RootElement.Clone(); hasRec = true;
                recAge = Str(rec, "updatedUtc") is { } u && DateTimeOffset.TryParse(u, Inv, DateTimeStyles.AssumeUniversal, out var ut) ? Math.Max(0, (now - ut).TotalSeconds) : null;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }

        JsonElement live = hasRec && rec.TryGetProperty("live", out var lv) && lv.ValueKind == JsonValueKind.Object ? lv : default;
        long? written = live.ValueKind == JsonValueKind.Object && live.TryGetProperty("written", out var w) && w.TryGetInt64(out var wi) ? wi : null;
        string? liveFile = live.ValueKind == JsonValueKind.Object ? Str(live, "file") : null;
        DateTimeOffset? recLast = live.ValueKind == JsonValueKind.Object && Str(live, "lastUtc") is { } ls && DateTimeOffset.TryParse(ls, Inv, DateTimeStyles.AssumeUniversal, out var lt) ? lt : null;
        string? contract = hasRec ? Str(rec, "frontContract") ?? Str(rec, "instrument") : null;
        string? version = hasRec ? Str(rec, "version") : null;

        // Datei der laufenden Live-Aufnahme: Teilordner des Handelstags, den der Recorder zuletzt beschrieben hat
        string? path = null; long? bytes = null; string? lastLineTime = null; string? readErr = null;
        if (liveFile is not null && contract is not null)
        {
            var day = new CmeCalendar().TradingDay((recLast ?? now).UtcDateTime);
            foreach (var d in new[] { day, day.AddDays(-1), day.AddDays(1) })
            {
                var cand = Path.Combine(TickPaths.PartDir(root, contract, d), liveFile);
                if (File.Exists(cand)) { path = cand; break; }
            }
            if (path is not null)
                try
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    bytes = fs.Length;
                    var tail = (int)Math.Min(4096, fs.Length);
                    fs.Seek(-tail, SeekOrigin.End);
                    var buf = new byte[tail]; int n = fs.Read(buf, 0, tail);
                    var lines = Encoding.UTF8.GetString(buf, 0, n).Split('\n');
                    // letzte VOLLSTÄNDIGE Zeile (die allerletzte kann noch geschrieben werden)
                    for (int i = lines.Length - 2; i >= 0; i--)
                        if (TickLine.TryParse(lines[i].TrimEnd('\r'), out var t)) { lastLineTime = new DateTimeOffset(t.TimeUtc).ToString("O", Inv); break; }
                    if (lastLineTime is null && fs.Length > 0) readErr = "keine lesbare Zeile im Dateiende";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { readErr = ex.Message; }
        }

        var hub = _hub.Get(now);
        Sample s = new(now.ToString("O", Inv), written, bytes, liveFile, lastLineTime, hub.Seq);
        List<Sample> hist;
        lock (_g) { _hist.Add(s); if (_hist.Count > HistoryCap) _hist.RemoveAt(0); hist = _hist.ToList(); }
        var older = hist.LastOrDefault(h => (now - DateTimeOffset.Parse(h.T, Inv)).TotalSeconds >= 55);   // Vergleich über ~60 s

        var adapter = _adapterFeed(now);
        double? adapterAge = adapter?.LastTradeWall is { } aw ? Math.Max(0, (now - aw).TotalSeconds) : null;
        double? recLastAge = recLast is { } rl ? Math.Max(0, (now - rl).TotalSeconds) : null;
        bool marketActive = (adapterAge is <= 60) || (recLastAge is <= 60);
        var levels = new List<Level>();

        // 1 Empfangen
        levels.Add(new(1, "received", "Marktdaten werden empfangen",
            adapterAge is <= 30 || recLastAge is <= 30 ? "ok" : adapterAge is null && recLastAge is null ? "unknown" : "warn",
            adapterAge is not null ? $"ATAS-Adapter: letzter Trade vor {Fmt(adapterAge)}" : recLastAge is not null ? $"Recorder: letzter Trade vor {Fmt(recLastAge)}" : "keine Quelle meldet",
            "unabhängig vom Recorder: B/R0-Adapter feed.lastTradeWallUtc; sonst recorder live.lastUtc", "ATAS-Adapter + recorder-status.json"));
        // 2 Verarbeitet (Zähler – allein nie ausreichend)
        long? dW = written is not null && older?.Written is not null ? written - older.Written : null;
        levels.Add(new(2, "processed", "Ticks werden verarbeitet",
            !hasRec || recAge > 30 ? "error" : dW is > 0 ? "ok" : !marketActive ? "idle" : dW is null ? "unknown" : "warn",
            !hasRec ? "kein recorder-status.json" : recAge > 30 ? $"Recorder meldet seit {Fmt(recAge)} nicht" : dW is null ? $"Zähler {written:#,0} (Vergleich folgt)" : $"+{dW:#,0} Ticks in ~60 s (Zähler {written:#,0})",
            "recorder-status.json live.written – ein steigender Zähler allein ist KEIN Nachweis einer Aufnahme", "recorder-status.json"));
        // 3 Auf Platte geschrieben (Datei sichtbar)
        levels.Add(new(3, "on-disk", "Ticks liegen auf der Platte",
            liveFile is null ? (hasRec ? "warn" : "unknown") : path is null ? "error" : bytes > 0 ? "ok" : "warn",
            liveFile is null ? "Recorder nennt keine Live-Datei" : path is null ? $"Live-Datei {liveFile} existiert NICHT im Teilordner – Ticks gehen verloren (Fehlerbild Recorder 1.3.0)" : $"{liveFile} · {bytes:#,0} Bytes",
            "Datei im Ordner <Kontrakt>/parts/<Tag> sichtbar", "Dateisystem"));
        // 4 Lesbar
        double? lagFileVsRec = lastLineTime is not null && recLast is not null ? Math.Abs((recLast.Value - DateTimeOffset.Parse(lastLineTime, Inv)).TotalSeconds) : null;
        levels.Add(new(4, "readable", "Gespeicherte Ticks sind lesbar",
            path is null ? (liveFile is null ? "unknown" : "error") : readErr is not null ? "error" : lastLineTime is null ? "warn" : lagFileVsRec is <= 15 ? "ok" : "warn",
            path is null ? "nichts zu lesen" : readErr ?? (lastLineTime is null ? "Datei leer" : $"letzte Zeile {lastLineTime[11..19]}Z" + (lagFileVsRec is not null ? $" · Abstand zum Recorder {lagFileVsRec:0.#} s" : "")),
            "letzte vollständige Zeile wird geparst; Zeit muss zum zuletzt empfangenen Trade passen (≤ 15 s, Recorder schreibt alle 5 s)", "Dateisystem"));
        // 5 Datei wächst
        long? dB = bytes is not null && older?.FileBytes is not null && older.File == liveFile ? bytes - older.FileBytes : null;
        levels.Add(new(5, "growing", "Datei wächst",
            path is null ? (liveFile is null ? "unknown" : "error") : dB is > 0 ? "ok" : !marketActive ? "idle" : dB is null ? "unknown" : "error",
            dB is null ? (path is null ? "keine Datei" : "Vergleich folgt") : $"+{dB:#,0} Bytes in ~60 s" + (dW is > 0 && dB == 0 ? " – Zähler steigt, Datei NICHT" : ""),
            "Dateigröße steigt bei aktivem Markt", "Dateisystem"));
        // 6 Dashboard aktuell
        double? hubAge = hub.LastTickUtc is { } hl ? Math.Max(0, (now - hl).TotalSeconds) : null;
        levels.Add(new(6, "dashboard", "Dashboard erhält aktuelle Daten",
            hubAge is null ? "error" : hubAge <= 30 ? "ok" : !marketActive ? "idle" : "error",
            hubAge is null ? "Marktdaten-Hub hat keine Ticks" : $"letzter Tick im Hub vor {Fmt(hubAge)} · {hub.Seq:#,0} Ticks",
            "Marktdaten-Hub (liest Tagesdatei + Live-Teile, dieselben Dateien wie Strategien/Chart)", "MarketHub"));

        string overall; string head;
        bool recordingOk = levels[2].State == "ok" && levels[3].State == "ok" && levels[4].State is "ok";
        if (!hasRec) { overall = "error"; head = "Kein Recorder-Status – Recorder läuft nicht oder anderer Tick-Ordner"; }
        else if (!marketActive && levels.All(l => l.State is "ok" or "idle" or "unknown")) { overall = "idle"; head = "Markt ruhig – keine neuen Trades (Pause/Wochenende)"; }
        else if (levels.Any(l => l.State == "error")) { overall = "error"; head = levels.First(l => l.State == "error").Label + ": " + levels.First(l => l.State == "error").Value; }
        else if (recordingOk && levels[5].State == "ok") { overall = "ok"; head = "Aufnahme nachweislich ok: Datei sichtbar, lesbar, wächst; Dashboard aktuell"; }
        else { overall = "warn"; head = "Nicht alle Stufen belegt: " + string.Join(", ", levels.Where(l => l.State is not ("ok" or "idle")).Select(l => l.Label)); }

        JsonElement hj = hasRec && rec.TryGetProperty("hist", out var hx) && hx.ValueKind == JsonValueKind.Object ? hx : default;
        static long? L(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var x) && x.TryGetInt64(out var n) ? n : null;
        string? lastGap = hj.ValueKind == JsonValueKind.Object && hj.TryGetProperty("lastLiveGap", out var lg) && lg.ValueKind == JsonValueKind.Object
            ? $"{Str(lg, "fromUtc")} → {Str(lg, "toUtc")}" : null;
        var backfill = hj.ValueKind == JsonValueKind.Object
            ? new BackfillInfo((int?)L(hj, "planned"), (int?)L(hj, "pending"), L(hj, "ticks"), L(hj, "liveGaps"), lastGap, (int?)L(hj, "historyTradingDays"), (int?)L(hj, "liveGapSeconds"))
            : null;
        var v = new View(now.ToString("O", Inv), overall, head, version, contract, liveFile, path, levels, hist.TakeLast(60).ToList(), new()
        {
            "Ein steigender Zähler allein gilt nie als funktionierende Aufnahme.",
            "„ok“ erst, wenn die Live-Datei sichtbar ist, ihre letzte Zeile lesbar ist und sie wächst.",
            "Bei ruhigem Markt (keine Trades) gelten die Stufen 2, 5 und 6 als „ruhig“, nicht als Fehler.",
            "Lücken werden beim Start (bis zur Feed-Tiefe) und ab Recorder 1.3.2 auch im laufenden Betrieb aus der ATAS-Historie nachgeladen.",
        }, backfill, Days(root, contract, now));
        lock (_g) _last = v;
        return v;
    }

    static string? Str(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static string Fmt(double? s) => s is not double x ? "?" : x < 90 ? $"{x:0} s" : x < 5400 ? $"{x / 60:0} min" : $"{x / 3600:0.#} h";
}
