using System.Globalization;
using TradingBot.Application.Sessions;
using System.Text.Json;
using TradingBot.AtasDemo;
using TradingBot.TickStore;

namespace TradingBot.DevDashboard.Services.Demo;

/// <summary>Ein Kriterium aus docs/PROP_READINESS_GATES.md. State: "ok" | "offen" (noch zu wenig Daten) | "verletzt".</summary>
public sealed record PropGateCheck(string Key, string Label, string State, string Value, string Rule, IReadOnlyList<string> Details);

public sealed record PropGateStatus(string Gate, string Overall, string Headline, string ForwardStart, string UpdatedUtc,
    IReadOnlyList<PropGateCheck> Checks, string Note);

/// <summary>
/// NUR LESEND: wertet Gate T (technisch, Simulator → erste Lucid-Evaluation) aus dem ATAS-Demo-Journal aus.
/// Schwellen sind vorregistriert (docs/PROP_READINESS_GATES.md, Commit „prereg(prop)“) und werden hier NICHT angepasst.
/// Keine Orders, keine Steuerung, keine Freigabe: auch „bestanden“ schaltet nichts frei – die Freigabe eines Eval-Kontos bleibt beim Nutzer.
/// Gezählt werden nur B/R0-Läufe ab dem Forward-Start; technische Tests und historische Läufe sind ausgeschlossen.
/// </summary>
public sealed class PropGateService
{
    /// <summary>Erster reservierter Forward-Handelstag (Freeze 13.12.2026).</summary>
    public static readonly DateOnly ForwardStart = new(2026, 12, 14);

    // Vorregistrierte Schwellen (Gate T).
    public const int MinArmedDays = 10, MinTrades = 8;
    public const double MaxProtectDelaySeconds = 5;
    public const decimal MaxMeanEntrySlipTicks = 2m;
    /// <summary>Rückfall, wenn die Session unbekannt ist: späteste Ausstiegszeit America/New_York.</summary>
    public static readonly TimeSpan LatestExitEt = new(16, 0, 0);
    /// <summary>Toleranz für die Glattstellung ab Sessionende (Close-out-Order und Fill brauchen Sekunden).</summary>
    public static readonly TimeSpan ExitGrace = TimeSpan.FromMinutes(2);

    private readonly DemoJournalService _journal;
    public PropGateService(DemoJournalService journal) { _journal = journal; }

    public PropGateStatus GateT(DateTimeOffset now)
    {
        var rolls = RollCalendar.TryLoad(DemoControlService.RollsPath(_journal.RepoRoot), out _);
        TradingSessionSchedule? plan = null;
        try { plan = TradingBot.DevDashboard.Services.Sessions.SessionScheduleFile.Load(_journal.RepoRoot).File.Schedule(); } catch (Exception) { }
        (string Run, DateTimeOffset Until)? live = null;
        try { var n = _journal.Now(now); if (n.AdapterReporting && n.RunId is { } r) live = (r, now); } catch (Exception) { }
        return EvaluateGateT(_journal.Root, _journal.Trades(false), TickSize(_journal.RepoRoot), rolls, now, SessionEnds(_journal.RepoRoot), plan, live);
    }

    public static PropGateStatus EvaluateGateT(string journalRoot, IReadOnlyList<DemoTradeRow> allRows, decimal? tickSize, RollCalendar? rolls, DateTimeOffset now,
        IReadOnlyDictionary<string, (TimeZoneInfo Tz, TimeSpan End)>? sessionEnds = null, TradingSessionSchedule? plan = null, (string Run, DateTimeOffset Until)? liveRun = null)
    {
        var et = Et();
        var cal = new CmeCalendar();
        var runsDir = Path.Combine(journalRoot, "runs");
        var qualifying = new HashSet<string>(StringComparer.Ordinal);
        var events = new List<(string Run, DemoEvent E)>();
        if (Directory.Exists(runsDir))
            foreach (var dir in Directory.EnumerateDirectories(runsDir))
            {
                if (File.Exists(Path.Combine(dir, "TECHNICAL-TEST")) || File.Exists(Path.Combine(dir, "HISTORICAL"))) continue;
                string run = Path.GetFileName(dir);
                qualifying.Add(run);
                foreach (var e in DemoJournal.ReadEvents(dir)) events.Add((run, e));
            }

        bool InWindow(string? iso) => Utc(iso) is { } t && cal.TradingDay(t.UtcDateTime) >= ForwardStart;
        var rows = allRows.Where(r => qualifying.Contains(r.RunId) && !r.TechnicalTest && InWindow(r.DecidedAt)).ToList();
        var traded = rows.Where(r => r.Decision == "gesendet" && r.DemoQty > 0).ToList();
        var checks = new List<PropGateCheck>();

        // T1 – scharfe Handelstage: Tage mit Gate-Ereignis „Orders erlaubt“ in einem B/R0-Lauf.
        // Der technische Test schaltet für sich selbst scharf (DemoTechGuard) – im selben Lauf wie der Normalbetrieb, ohne Lauf-Markierung.
        // „Orders erlaubt“ von 30 s vor dem Teststart bis 30 s nach dem Testende ist daher KEIN B/R0-Handelstag.
        var techWin = TechWindows(events);
        bool InTech(string run, string? iso) => Utc(iso) is { } tt && techWin.Any(w => w.Run == run && tt >= w.From && tt <= w.To);
        var allowedDays = events.Where(x => x.E.Type == "gate" && x.E.Text == "Orders erlaubt" && InWindow(x.E.T) && !InTech(x.Run, x.E.T))
            .Select(x => cal.TradingDay(Utc(x.E.T)!.Value.UtcDateTime)).Distinct().OrderBy(d => d).ToList();
        List<DateOnly> armedDays;
        List<string> t1Details;
        string t1Value;
        if (plan is null)
        {
            // Rückfall ohne Sessionplan: alte Zählung (Tag mit „Orders erlaubt“) – ausdrücklich gekennzeichnet.
            armedDays = allowedDays;
            t1Details = armedDays.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append("Kein Sessionplan – Sessionabdeckung nicht geprüft").ToList();
            t1Value = $"{armedDays.Count} / {MinArmedDays}";
        }
        else
        {
            // T1 (präzisiert 21.12.2026): Ein Tag zählt nur, wenn JEDE geplante Session von Beginn bis Close-out zu ≥ 95 % orderfähig überwacht war
            // („Orders erlaubt“ bis zum nächsten Sperr-/Stopp-/Laufende-Ereignis, ohne Fenster technischer Tests). Vollständige Datenaufnahme allein genügt nicht.
            var iv = AllowedIntervals(journalRoot, events, techWin, liveRun);
            armedDays = new(); t1Details = new();
            int partial = 0;
            foreach (var d in allowedDays)
            {
                var ws = plan.WindowsFor(d);
                if (ws.Count == 0) continue;
                var parts = ws.Select(w => (W: w, Cov: Coverage(iv, w.StartUtc, w.CloseOutUtc, now))).ToList();
                bool pending = parts.Any(p => now < p.W.CloseOutUtc);
                bool full = !pending && parts.All(p => p.Cov.Share >= MinSessionCoverage);
                string txt = string.Join(" · ", parts.Select(p => $"{p.W.Label} {(now < p.W.StartUtc ? "geplant" : $"{p.Cov.Share:P0}")}{(p.Cov.Gaps.Count > 0 ? $" (ohne Orderfähigkeit: {string.Join(", ", p.Cov.Gaps.Take(3))}{(p.Cov.Gaps.Count > 3 ? " …" : "")})" : "")}"));
                if (full) armedDays.Add(d); else if (!pending) partial++;
                t1Details.Add($"{d:yyyy-MM-dd}: {(full ? "zählt" : pending ? "läuft noch" : "zählt nicht")} – {txt}");
            }
            t1Value = $"{armedDays.Count} / {MinArmedDays}" + (partial > 0 ? $" ({partial} unvollständig)" : "");
        }
        checks.Add(new("T1", "Scharfe Handelstage", armedDays.Count >= MinArmedDays ? "ok" : "offen", t1Value,
            plan is null ? $"≥ {MinArmedDays} Tage mit „Orders erlaubt“ ab {ForwardStart:dd.MM.yyyy}"
                : $"≥ {MinArmedDays} Tage ab {ForwardStart:dd.MM.yyyy}, an denen jede Session von Beginn bis Close-out zu ≥ {MinSessionCoverage:P0} orderfähig überwacht war", t1Details));

        // T2 – ausgeführte B/R0-Trades.
        checks.Add(new("T2", "Ausgeführte B/R0-Trades", traded.Count >= MinTrades ? "ok" : "offen", $"{traded.Count} / {MinTrades}",
            $"≥ {MinTrades} Trades mit ATAS-Simulator-Fill", Array.Empty<string>()));

        // T3 – Stop + Ziel sofort nach dem Einstiegs-Fill.
        var t3Bad = new List<string>();
        foreach (var r in traded)
        {
            var ev = events.Where(x => x.Run == r.RunId && x.E.Sig == r.SignalId).Select(x => x.E).ToList();
            var firstFill = ev.Where(e => e.Type == "fill" && e.FillKind == FillKinds.AtasDemo && e.Tag?.EndsWith(":E", StringComparison.Ordinal) == true)
                .Select(e => Utc(e.T)).Where(t => t is not null).Min();
            var prot = ev.Where(e => e.Type == "protect-send").Select(e => Utc(e.T)).Where(t => t is not null).Min();
            if (firstFill is null) continue;
            if (prot is null) t3Bad.Add($"{r.SignalId}: kein Stop/Ziel gesendet");
            else if ((prot.Value - firstFill.Value).TotalSeconds > MaxProtectDelaySeconds) t3Bad.Add($"{r.SignalId}: Stop/Ziel nach {(prot.Value - firstFill.Value).TotalSeconds:0.#} s");
        }
        checks.Add(new("T3", "Stop + Ziel sofort", t3Bad.Count > 0 ? "verletzt" : traded.Count == 0 ? "offen" : "ok",
            traded.Count == 0 ? "noch keine Trades" : $"{traded.Count - t3Bad.Count} / {traded.Count}", $"100 % mit Stop+Ziel ≤ {MaxProtectDelaySeconds:0} s nach Einstiegs-Fill", t3Bad));

        // T4 – keine Position über Close-out/über Nacht.
        var t4Bad = new List<string>();
        var today = cal.TradingDay(now.UtcDateTime);
        foreach (var r in traded)
        {
            var entry = Utc(r.DecidedAt)!.Value;
            var entryDay = cal.TradingDay(entry.UtcDateTime);
            if (r.DemoNetUsd is null && r.DemoExitTime is null)
            {
                if (entryDay < today) t4Bad.Add($"{r.SignalId}: Position nicht geschlossen (Einstieg {entryDay:yyyy-MM-dd})");
                continue;
            }
            if (Utc(r.DemoExitTime) is { } x)
            {
                var (tz, end, label) = sessionEnds is not null && sessionEnds.TryGetValue(r.Session, out var se) ? (se.Tz, se.End + ExitGrace, $"Sessionende {r.Session} {se.End:hh\\:mm}") : (et, LatestExitEt, "16:00 ET");
                var xe = TimeZoneInfo.ConvertTime(x, tz);
                var ee = TimeZoneInfo.ConvertTime(entry, tz);
                if (xe.Date != ee.Date || xe.TimeOfDay > end) t4Bad.Add($"{r.SignalId}: Ausstieg {xe:yyyy-MM-dd HH:mm} Ortszeit, nach {label}");
            }
        }
        checks.Add(new("T4", "Keine Position nach Close-out / über Nacht", t4Bad.Count > 0 ? "verletzt" : traded.Count == 0 ? "offen" : "ok",
            $"{t4Bad.Count} Verstöße", $"0 Positionen nach Sessionende (+{ExitGrace.TotalMinutes:0} min Glattstellung) oder über Nacht", t4Bad));

        // T5 – richtiger Kontrakt laut CME-Rollkalender.
        var t5Bad = new List<string>();
        int t5Unknown = 0;
        foreach (var r in traded)
        {
            var day = cal.TradingDay(Utc(r.DecidedAt)!.Value.UtcDateTime);
            var front = rolls?.Front("MNQ", day)?.Code;
            if (front is null || string.IsNullOrWhiteSpace(r.Contract) || !r.Contract.StartsWith("MNQ", StringComparison.Ordinal) || r.Contract.Length < 5) { t5Unknown++; continue; }
            if (!string.Equals(r.Contract, front, StringComparison.Ordinal)) t5Bad.Add($"{r.SignalId}: {r.Contract} statt {front}");
        }
        checks.Add(new("T5", "Richtiger Kontrakt", t5Bad.Count > 0 ? "verletzt" : traded.Count == 0 || t5Unknown > 0 ? "offen" : "ok",
            t5Unknown > 0 ? $"{t5Bad.Count} falsch, {t5Unknown} ohne prüfbaren Kontrakt" : $"{t5Bad.Count} falsch", "0 Orders auf einem anderen als dem Front-Kontrakt", t5Bad));

        // T6 – Signalparität: jedes gehandelte Signal hat einen Modell-Fill oder einen begründeten Modell-Skip.
        var t6Bad = traded.Where(r => r.ModelEntry is null && string.IsNullOrWhiteSpace(r.ModelSkip)).Select(r => $"{r.SignalId}: kein Modell-Fill, kein Skip-Grund").ToList();
        checks.Add(new("T6", "Signalparität zum Schattenmodell", t6Bad.Count > 0 ? "verletzt" : traded.Count == 0 ? "offen" : "ok",
            traded.Count == 0 ? "noch keine Trades" : $"{traded.Count - t6Bad.Count} / {traded.Count} erklärt", "100 % der Trades mit Modell-Fill oder begründetem Skip", t6Bad));

        // T7 – mittlere Einstiegs-Abweichung ATAS-Fill vs. Modell-Fill in Ticks.
        var pairs = traded.Where(r => r.DemoEntry is not null && r.ModelEntry is not null).ToList();
        PropGateCheck t7;
        if (tickSize is not > 0) t7 = new("T7", "Einstiegs-Slippage ATAS vs. Modell", "offen", "Tickgröße nicht konfiguriert", $"Mittel ≤ {MaxMeanEntrySlipTicks} Ticks", new[] { "config/instruments/mnq*.json: tickSize fehlt" });
        else if (pairs.Count == 0) t7 = new("T7", "Einstiegs-Slippage ATAS vs. Modell", "offen", "noch keine Paare", $"Mittel ≤ {MaxMeanEntrySlipTicks} Ticks", Array.Empty<string>());
        else
        {
            decimal mean = pairs.Average(r => Math.Abs(r.DemoEntry!.Value - r.ModelEntry!.Value) / tickSize.Value);
            t7 = new("T7", "Einstiegs-Slippage ATAS vs. Modell", mean <= MaxMeanEntrySlipTicks ? (traded.Count >= MinTrades ? "ok" : "offen") : "verletzt",
                $"{mean.ToString("0.00", CultureInfo.InvariantCulture)} Ticks (n={pairs.Count})", $"Mittel ≤ {MaxMeanEntrySlipTicks} Ticks über ≥ {MinTrades} Trades", Array.Empty<string>());
        }
        checks.Add(t7);

        // T8 – ungeklärte Abbrüche: Halt ohne Grund, abgelehnte Orders.
        var t8Bad = events.Where(x => InWindow(x.E.T) && ((x.E.Type == "halt" && string.IsNullOrWhiteSpace(x.E.Reason)) || x.E.Type == "order-reject"))
            .Select(x => x.E.Type == "halt" ? $"{x.E.T}: Halt ohne Grund" : $"{x.E.T}: Order abgelehnt – {x.E.Reason}").ToList();
        checks.Add(new("T8", "Keine ungeklärten Abbrüche", t8Bad.Count > 0 ? "verletzt" : "ok", $"{t8Bad.Count}", "0 Halts ohne Grund und 0 abgelehnte Orders (jede Ablehnung muss geklärt werden)", t8Bad));

        string overall = checks.Any(c => c.State == "verletzt") ? "verletzt" : checks.All(c => c.State == "ok") ? "bestanden" : "offen";
        string head = overall switch
        {
            "bestanden" => "Gate T bestanden – technisch bereit. Die Freigabe eines Lucid-Eval-Kontos bleibt eine ausdrückliche Entscheidung des Nutzers.",
            "verletzt" => $"Gate T verletzt: {string.Join(", ", checks.Where(c => c.State == "verletzt").Select(c => c.Key))} – Ursache klären, keine Evaluation.",
            _ => $"Gate T offen: {armedDays.Count}/{MinArmedDays} scharfe Tage, {traded.Count}/{MinTrades} Trades.",
        };
        return new PropGateStatus("T", overall, head, ForwardStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DemoJson.Iso(now), checks, "Nur lesen. Schwellen vorregistriert in docs/PROP_READINESS_GATES.md. Bestanden schaltet nichts frei.");
    }

    private static DateTimeOffset? Utc(string? iso) =>
        DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : null;

    /// <summary>Zeitfenster technischer Tests je Lauf: „tech-test“ … „tech-test-end“ (bzw. „tech-test-refused“), jeweils ±30 s. Ohne Ende: bis Laufende.</summary>
    public static List<(string Run, DateTimeOffset From, DateTimeOffset To)> TechWindows(IEnumerable<(string Run, DemoEvent E)> events)
    {
        var res = new List<(string, DateTimeOffset, DateTimeOffset)>();
        var pad = TimeSpan.FromSeconds(30);
        foreach (var g in events.GroupBy(x => x.Run))
        {
            DateTimeOffset? open = null;
            foreach (var (t, e) in g.Select(x => (T: Utc(x.E.T), x.E)).Where(x => x.T is not null).OrderBy(x => x.T))
            {
                if (e.Type == "tech-test") open ??= t!.Value;
                else if (e.Type == "tech-test-refused") res.Add((g.Key, t!.Value - pad, t.Value + pad));
                else if (e.Type == "tech-test-end" && open is { } o) { res.Add((g.Key, o - pad, t!.Value + pad)); open = null; }
            }
            if (open is { } still) res.Add((g.Key, still - pad, DateTimeOffset.MaxValue));
        }
        return res;
    }

    /// <summary>Mindestanteil orderfähiger Zeit je Session (Beginn bis Close-out), damit ein Tag für T1 zählt.</summary>
    public const double MinSessionCoverage = 0.95;

    /// <summary>Orderfähige Zeiträume je Lauf: ab Gate „Orders erlaubt“ bis zum nächsten anderen Gate-Ereignis, „atas-stop“, „run-end“ oder „halt“.
    /// Ohne Abschlussereignis endet der Zeitraum am letzten Beleg des Laufs (letztes Ereignis bzw. letzte Journal-Kerze), beim gerade meldenden Lauf „jetzt“.
    /// Fenster technischer Tests werden herausgeschnitten.</summary>
    public static List<(DateTimeOffset From, DateTimeOffset To)> AllowedIntervals(string journalRoot, IEnumerable<(string Run, DemoEvent E)> events,
        IReadOnlyList<(string Run, DateTimeOffset From, DateTimeOffset To)> techWin, (string Run, DateTimeOffset Until)? liveRun)
    {
        var res = new List<(DateTimeOffset, DateTimeOffset)>();
        foreach (var g in events.GroupBy(x => x.Run))
        {
            var ev = g.Select(x => (T: Utc(x.E.T), x.E)).Where(x => x.T is not null).OrderBy(x => x.T).ToList();
            DateTimeOffset? open = null;
            foreach (var (t, e) in ev)
            {
                bool allow = e.Type == "gate" && e.Text == "Orders erlaubt";
                bool stop = (e.Type == "gate" && e.Text != "Orders erlaubt") || e.Type is "atas-stop" or "run-end" or "halt";
                if (allow) open ??= t!.Value;
                else if (stop && open is { } o) { res.Add((o, t!.Value)); open = null; }
            }
            if (open is { } still)
            {
                DateTimeOffset end = ev.Count > 0 ? ev[^1].T!.Value : still;
                if (liveRun is { } lr && lr.Run == g.Key) end = lr.Until;
                else if (LastBarClose(Path.Combine(journalRoot, "runs", g.Key, "bars.jsonl")) is { } lb && lb > end) end = lb;
                if (end > still) res.Add((still, end));
            }
        }
        // technische Tests herausschneiden
        foreach (var w in techWin)
            res = res.SelectMany(x => x.Item2 <= w.From || x.Item1 >= w.To ? new[] { x }
                : new[] { (x.Item1, w.From), (w.To, x.Item2) }.Where(y => y.Item2 > y.Item1)).ToList();
        return res.OrderBy(x => x.Item1).ToList();
    }

    /// <summary>Anteil orderfähiger Zeit in [from, to) (bis jetzt) und Lücken als „HH:mm:ss–HH:mm:ss“ (UTC).</summary>
    public static (double Share, List<string> Gaps) Coverage(IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> iv, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now)
    {
        if (now < to) to = now;
        if (to <= from) return (0, new());
        var cut = iv.Select(x => (F: x.From < from ? from : x.From, T: x.To > to ? to : x.To)).Where(x => x.T > x.F).OrderBy(x => x.F).ToList();
        var gaps = new List<string>(); double covered = 0; var cur = from;
        foreach (var (f, t) in cut)
        {
            if (f > cur) gaps.Add($"{cur.UtcDateTime:HH:mm:ss}–{f.UtcDateTime:HH:mm:ss}");
            if (t > cur) { covered += (t - (f > cur ? f : cur)).TotalSeconds; cur = t; }
        }
        if (cur < to) gaps.Add($"{cur.UtcDateTime:HH:mm:ss}–{to.UtcDateTime:HH:mm:ss}");
        return (covered / (to - from).TotalSeconds, gaps);
    }

    private static DateTimeOffset? LastBarClose(string path)
    {
        if (!File.Exists(path)) return null;
        string? last = null;
        foreach (var l in DemoJournal.ReadLines(path)) if (!string.IsNullOrWhiteSpace(l)) last = l;
        if (last is null) return null;
        try { using var d = JsonDocument.Parse(last); return Utc(d.RootElement.GetProperty("t").GetString())?.AddMinutes(1); } catch (JsonException) { return null; }
    }

    private static TimeZoneInfo Et()
    {
        foreach (var id in new[] { "America/New_York", "Eastern Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { }
        return TimeZoneInfo.Utc;
    }

    /// <summary>Sessionenden aus config/sessions/london-newyork(.local|.example).json (Schlüssel wie im Journal: London, NewYork).</summary>
    public static IReadOnlyDictionary<string, (TimeZoneInfo Tz, TimeSpan End)>? SessionEnds(string repoRoot)
    {
        foreach (var n in new[] { "london-newyork.local.json", "london-newyork.json", "london-newyork.example.json" })
        {
            var p = Path.Combine(repoRoot, "config", "sessions", n);
            if (!File.Exists(p)) continue;
            try
            {
                using var d = JsonDocument.Parse(File.ReadAllText(p));
                var res = new Dictionary<string, (TimeZoneInfo, TimeSpan)>(StringComparer.Ordinal);
                foreach (var s in d.RootElement.GetProperty("sessions").EnumerateArray())
                    res[s.GetProperty("key").GetString()!] = (TimeZoneInfo.FindSystemTimeZoneById(s.GetProperty("timeZone").GetString()!),
                        TimeSpan.ParseExact(s.GetProperty("end").GetString()!, @"hh\:mm", CultureInfo.InvariantCulture));
                return res;
            }
            catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or FormatException or TimeZoneNotFoundException or InvalidTimeZoneException) { }
        }
        return null;
    }

    /// <summary>Tickgröße aus config/instruments/mnq(.local|.example).json – keine hardcodierte Annahme.</summary>
    public static decimal? TickSize(string repoRoot)
    {
        foreach (var n in new[] { "mnq.local.json", "mnq.json", "mnq.example.json" })
        {
            var p = Path.Combine(repoRoot, "config", "instruments", n);
            if (!File.Exists(p)) continue;
            try
            {
                using var d = JsonDocument.Parse(File.ReadAllText(p));
                if (d.RootElement.TryGetProperty("tickSize", out var v) && v.TryGetDecimal(out var ts)) return ts;
            }
            catch (Exception ex) when (ex is IOException or JsonException) { }
        }
        return null;
    }
}
