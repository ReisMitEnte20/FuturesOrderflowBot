using System.Globalization;
using System.Text.Json;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.AtasDemo;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Demo;

// Nur LESEN: Tagesprotokoll des ATAS-Demo-Bots – auch an Tagen ohne Trade nachvollziehbar.
// Quelle sind die 1m-Kerzen mit Footprint aus dem Journal des Adapter-Laufs (bars.jsonl, genau die Kerzen, die die Engine gesehen hat).
// Sie werden mit demselben Kern nachgerechnet (Br0LiveEngine → Br0Core: NY-POC, PoiReactionDetector, OpeningImpulsePullback).
// Keine Strategieänderung, keine Orders, kein ATAS-/Broker-Zugriff.

/// <summary>State: „erfüllt“ | „nicht erfüllt“ | „offen“ | „nicht auswertbar“.</summary>
public sealed record DemoTraceStep(string Label, string State, string Text, decimal? Price = null, string? Time = null);
public sealed record DemoTraceTrigger(string Label, decimal Price, string Text);
/// <summary>State: „Signal“ | „kein Signal“ | „wartet“ | „aus“.</summary>
public sealed record DemoTraceSetup(string Kind, string Name, string State, string Summary, IReadOnlyList<DemoTraceStep> Steps, IReadOnlyList<DemoTraceTrigger> Triggers);
public sealed record DemoTraceDecision(string Time, string Kind, string Side, string Decision, string Text);
public sealed record DemoTraceSession(string Key, string Label, string Phase, string StartUtc, string EndUtc, string CloseOutUtc, int Bars, int ExpectedBars, string Coverage,
    decimal? High, decimal? Low, decimal? LastClose, decimal? PocLower, decimal? PocUpper, string? PocProfile, string? PocMissing,
    IReadOnlyList<DemoTraceSetup> Setups, IReadOnlyList<DemoTraceDecision> Decisions, IReadOnlyList<string> Recomputed, string Verdict);
public sealed record DemoDayTrace(string Day, string? RunId, string? Contract, string Source, string GeneratedUtc, string NextTrade, string NextTradeDetail,
    IReadOnlyList<DemoTraceSession> Sessions, IReadOnlyList<string> Notes);

public sealed class DemoDayTraceService
{
    public const string Met = "erfüllt", NotMet = "nicht erfüllt", Open = "offen", NotEval = "nicht auswertbar";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly HashSet<string> FrontierReasons = new(StringComparer.Ordinal)
        { "Eröffnungsrange unvollständig", "Datenlücke vor Aktivierung", "Datenlücke im Pullback-Fenster", "Bestätigungskerze fehlt" };

    private readonly DemoJournalService _journal;
    private readonly TradingSessionSchedule? _plan;
    private readonly decimal? _tick;
    private readonly object _lk = new();
    private (string Key, List<(Candle Bar, MinuteFootprint? Fp)> Bars)? _cache;

    public DemoDayTraceService(DemoJournalService journal, TradingSessionSchedule? plan, decimal? tick = null)
    {
        _journal = journal; _plan = plan; _tick = tick ?? TickFromConfig(journal.RepoRoot);
    }

    /// <summary>Tickgröße aus config/instruments/mnq*.json (keine hardcodierten Tickwerte). Null, wenn keine Datei.</summary>
    public static decimal? TickFromConfig(string repo)
    {
        foreach (var n in new[] { "mnq.local.json", "mnq.json", "mnq.example.json" })
        {
            var p = Path.Combine(repo, "config", "instruments", n);
            if (!File.Exists(p)) continue;
            using var d = JsonDocument.Parse(File.ReadAllText(p));
            if (d.RootElement.TryGetProperty("tickSize", out var v) && v.TryGetDecimal(out var t) && t > 0) return t;
        }
        return null;
    }

    public DemoDayTrace Trace(DateTimeOffset now, string? day = null)
    {
        var d = day is null ? DateOnly.FromDateTime(now.UtcDateTime) : DateOnly.ParseExact(day, "yyyy-MM-dd", Inv);
        string ds = d.ToString("yyyy-MM-dd", Inv);
        var notes = new List<string>();
        if (_plan is null || _tick is not { } tick)
            return new DemoDayTrace(ds, null, null, "–", Iso(now), "unbekannt", _plan is null ? "Kein Sessionplan konfiguriert." : "Keine Tickgröße in config/instruments.",
                Array.Empty<DemoTraceSession>(), new[] { "Tagesprotokoll nicht berechenbar." });

        var (runId, contract, bars) = FindRun(d);
        var (nextTrade, nextDetail) = NextTrade(now);
        if (runId is null)
            return new DemoDayTrace(ds, null, null, "kein Adapter-Lauf mit Kerzen für diesen Tag", Iso(now), nextTrade, nextDetail,
                _plan.WindowsFor(d).Select(w => Empty(w, now)).ToList(), new[] { "Für diesen Tag liegen keine Journal-Kerzen vor (ATAS/Strategie lief nicht oder Tag liegt in der Zukunft)." });

        // Engine exakt wie im Adapter füttern: alle Kerzen des Laufs aufsteigend (Historie + Echtzeit).
        var engine = new Br0LiveEngine(_plan, tick, contract);
        var fpBy = new Dictionary<DateTimeOffset, MinuteFootprint?>();
        var engineSignals = new List<Br0Signal>();
        foreach (var (bar, fp) in bars)
        {
            fpBy[bar.OpenTime] = fp;
            engineSignals.AddRange(engine.OnClosedBar(bar, fp));
        }
        var journalRows = _journal.Trades(false).Where(t => t.Day == ds).ToList();
        var sessions = new List<DemoTraceSession>();
        foreach (var w in _plan.WindowsFor(d))
            sessions.Add(Session(w, now, tick, engine, fpBy, engineSignals.Where(s => s.Session == w.Key && s.Day == ds).ToList(),
                journalRows.Where(t => t.Session == w.Key).ToList()));
        notes.Add("Nachgerechnet aus den Journal-Kerzen des Adapter-Laufs mit demselben Strategiekern (B/R0) – keine Parameteränderung.");
        notes.Add("OIP-P gilt nur, solange heute noch kein V1-Einstieg ausgeführt wurde; immer höchstens eine Position.");
        return new DemoDayTrace(ds, runId, contract, $"Journal {runId}/bars.jsonl", Iso(now), nextTrade, nextDetail, sessions, notes);
    }

    private DemoTraceSession Empty(PlannedSessionWindow w, DateTimeOffset now) =>
        new(w.Key, w.Label, Phase(w, now), Iso(w.StartUtc), Iso(w.EndUtc), Iso(w.CloseOutUtc), 0, Expected(w, now), "keine Kerzen", null, null, null, null, null, null, null,
            Array.Empty<DemoTraceSetup>(), Array.Empty<DemoTraceDecision>(), Array.Empty<string>(), now < w.StartUtc ? "Session noch nicht begonnen." : "Keine Daten – nicht nachvollziehbar.");

    private DemoTraceSession Session(PlannedSessionWindow w, DateTimeOffset now, decimal tick, Br0LiveEngine engine, Dictionary<DateTimeOffset, MinuteFootprint?> fpBy,
        List<Br0Signal> recomputed, List<DemoTradeRow> journal)
    {
        var bars = engine.BarsOf(w.Id).ToList();
        string phase = Phase(w, now);
        var (lvl, missing) = engine.LevelFor(w, fix: false);
        if (bars.Count == 0 && now < w.StartUtc)
        {
            var preview = Empty(w, now);
            var trig = lvl is null ? new List<DemoTraceTrigger>() : PocTriggers(lvl);
            return preview with
            {
                PocLower = lvl?.Lower, PocUpper = lvl?.Upper, PocProfile = lvl?.Profile, PocMissing = missing,
                Setups = new[]
                {
                    new DemoTraceSetup("V1", "NY-POC-Reaktion", lvl is null ? "aus" : "wartet", lvl is null ? $"V1 aus: {missing}" : $"NY-POC {N(lvl.Lower)}–{N(lvl.Upper)} steht fest – wartet auf Sessionbeginn.",
                        new[] { PocStep(lvl, missing) }, trig),
                    new DemoTraceSetup("OIP-P", "Eröffnungs-Pullback", "wartet", $"Eröffnungsrange ab {Hm(w.StartUtc)}–{Hm(w.StartUtc.AddMinutes(OpeningImpulsePullback.RangeMinutes))} UTC.", Array.Empty<DemoTraceStep>(), Array.Empty<DemoTraceTrigger>()),
                },
            };
        }
        var fps = bars.Select(b => fpBy.GetValueOrDefault(b.OpenTime)).ToList();
        int expected = Expected(w, now);
        var gaps = Gaps(w, bars, now);
        string coverage = bars.Count == 0 ? "keine Kerzen" : gaps.Count == 0 ? $"lückenlos ({bars.Count} von {expected} Minuten)"
            : $"{bars.Count} von {expected} Minuten – Lücken: {string.Join(", ", gaps.Take(3))}{(gaps.Count > 3 ? " …" : "")}";
        bool running = phase == "läuft";

        var v1 = V1(w, bars, fps, lvl, missing, tick, running);
        var oip = Oip(w, bars, fps, tick, running, gaps.Count == 0);
        var decisions = journal.OrderBy(t => t.DecidedAt, StringComparer.Ordinal)
            .Select(t => new DemoTraceDecision(t.DecidedAt, t.Kind, t.Side, t.Decision, string.Join(" · ", new[] { t.SignalText }.Concat(t.Blockers).Where(x => !string.IsNullOrWhiteSpace(x))))).ToList();
        var rec = recomputed.Select(s => $"{s.Kind} {(s.Long ? "Long" : "Short")} {Hm(s.DecidedAt)} UTC · Ref {N(s.RefPrice)} · Stop {N(s.Stop)}"
            + (journal.Any(j => j.SignalId == s.Id) ? " – im Journal" : " – NICHT im Journal (prüfen)")).ToList();

        string verdict;
        if (decisions.Count > 0) verdict = $"{decisions.Count} Signal(e) im Journal: " + string.Join("; ", decisions.Select(x => $"{x.Kind} {x.Side} → {x.Decision}"));
        else if (running) verdict = $"Bisher kein Signal. V1: {v1.Summary} OIP-P: {oip.Summary}";
        else if (now < w.EndUtc) verdict = $"Close-out – keine neuen Einstiege. V1: {v1.Summary} OIP-P: {oip.Summary}";
        else verdict = $"Kein Trade. V1: {v1.Summary} OIP-P: {oip.Summary}";

        return new DemoTraceSession(w.Key, w.Label, phase, Iso(w.StartUtc), Iso(w.EndUtc), Iso(w.CloseOutUtc), bars.Count, expected, coverage,
            bars.Count > 0 ? bars.Max(b => b.High) : null, bars.Count > 0 ? bars.Min(b => b.Low) : null, bars.Count > 0 ? bars[^1].Close : null,
            lvl?.Lower, lvl?.Upper, lvl?.Profile, missing, new[] { v1, oip }, decisions, rec, verdict);
    }

    // ------------------------------------------------------------------ V1 (NY-POC-Reaktion)
    private static DemoTraceStep PocStep(PoiLevel? lvl, string? missing) => lvl is null
        ? new DemoTraceStep("NY-POC Vortag", NotMet, $"Kein NY-POC: {missing} – heute kein V1, kein Ersatzlevel.")
        : new DemoTraceStep("NY-POC Vortag", Met, $"Zone {N(lvl.Lower)}–{N(lvl.Upper)} ({lvl.Profile}).", lvl.Price);

    private static List<DemoTraceTrigger> PocTriggers(PoiLevel l) => new()
    {
        new("Obere Zonenkante", l.Upper, "Long-Reaktion: von oben kommend Berührung und 1m-Schluss zurück darüber (A) oder von unten Durchbruch mit gehaltenem Rücktest (B); Entscheidung erst am 1m-Schluss."),
        new("Untere Zonenkante", l.Lower, "Short-Reaktion: von unten kommend Berührung und 1m-Schluss zurück darunter (A) oder von oben Durchbruch mit gehaltenem Rücktest (B); Entscheidung erst am 1m-Schluss."),
    };

    private static DemoTraceSetup V1(PlannedSessionWindow w, List<Candle> bars, List<MinuteFootprint?> fps, PoiLevel? lvl, string? missing, decimal tick, bool running)
    {
        var steps = new List<DemoTraceStep> { PocStep(lvl, missing) };
        if (lvl is null) return new DemoTraceSetup("V1", "NY-POC-Reaktion", "aus", $"aus – {missing}", steps, Array.Empty<DemoTraceTrigger>());
        if (bars.Count == 0)
        {
            steps.Add(new DemoTraceStep("Preis an der Zone", NotEval, "Keine Kerzen in dieser Session."));
            return new DemoTraceSetup("V1", "NY-POC-Reaktion", "kein Signal", "keine Kerzen.", steps, Array.Empty<DemoTraceTrigger>());
        }
        var inZone = bars.Where(b => b.Low <= lvl.Upper && b.High >= lvl.Lower).ToList();
        decimal hi = bars.Max(b => b.High), lo = bars.Min(b => b.Low);
        string touch;
        if (inZone.Count > 0)
        {
            touch = $"{inZone.Count} Minute(n) mit Berührung, erste {Hm(inZone[0].OpenTime)} UTC.";
            steps.Add(new DemoTraceStep("Preis an der Zone", Met, touch, null, Iso(inZone[0].OpenTime)));
        }
        else
        {
            decimal dist = lo > lvl.Upper ? lo - lvl.Upper : lvl.Lower - hi;
            touch = lo > lvl.Upper ? $"Zone nicht erreicht – Sessiontief {N(lo)} lag {N(dist)} Punkte über der Zone."
                : $"Zone nicht erreicht – Sessionhoch {N(hi)} lag {N(dist)} Punkte unter der Zone.";
            steps.Add(new DemoTraceStep("Preis an der Zone", running ? Open : NotMet, touch));
        }
        var fpBy = new Dictionary<DateTimeOffset, MinuteFootprint?>();
        for (int k = 0; k < bars.Count; k++) fpBy[bars[k].OpenTime] = fps[k];
        var rxs = new PoiReactionDetector(tick, Br0Core.Grid(tick), dynamicLevels: false).Run(w, bars, t => fpBy.GetValueOrDefault(t), new[] { lvl });
        var ok = rxs.Where(r => r.Status == "bestätigt").ToList();
        if (rxs.Count == 0)
            steps.Add(new DemoTraceStep("Reaktion bestätigt", running ? Open : NotMet,
                inZone.Count == 0 ? "Ohne Berührung keine Reaktion möglich." : "Berührung ohne Rückeroberung bzw. ohne Durchbruch mit gehaltenem Rücktest – kein Setup A/B ausgelöst."));
        foreach (var r in rxs)
            steps.Add(new DemoTraceStep($"Reaktion {r.Direction} Setup {r.Setup}", r.Status == "bestätigt" ? Met : NotMet,
                r.Status == "bestätigt" ? $"Bestätigt am Schluss {Hm(r.DecidedAt)} UTC · Schluss {N(r.BarClose)}{(r.TriggerLine is { } tl ? $" · Triggerlinie {N(tl)}" : "")} · Stop {N(r.Stop)}."
                    : $"{r.Status}: {r.StatusText}", r.TriggerLine, Iso(r.DecidedAt)));
        string state = ok.Count > 0 ? "Signal" : running ? "wartet" : "kein Signal";
        string summary = ok.Count > 0 ? $"{ok.Count} bestätigte Reaktion(en) am NY-POC {N(lvl.Lower)}–{N(lvl.Upper)}."
            : rxs.Count > 0 ? $"Reaktion(en) am NY-POC verworfen ({string.Join(", ", rxs.Select(r => r.Status).Distinct())})."
            : inZone.Count == 0 ? touch : "Zone berührt, aber keine bestätigte Reaktion.";
        return new DemoTraceSetup("V1", "NY-POC-Reaktion", state, summary, steps, running ? PocTriggers(lvl) : Array.Empty<DemoTraceTrigger>());
    }

    // ------------------------------------------------------------------ OIP-P (Eröffnungs-Pullback, Preisvariante)
    private static DemoTraceSetup Oip(PlannedSessionWindow w, List<Candle> bars, List<MinuteFootprint?> fps, decimal tick, bool running, bool contiguous)
    {
        var steps = new List<DemoTraceStep>();
        var trig = new List<DemoTraceTrigger>();
        if (bars.Count == 0) return new DemoTraceSetup("OIP-P", "Eröffnungs-Pullback", "kein Signal", "keine Kerzen.", steps, trig);
        var r = OpeningImpulsePullback.Detect(w, bars, fps, tick);
        string? block = r.Price is null ? r.PriceBlock : null;
        bool waiting = running && contiguous && block is not null && FrontierReasons.Contains(block);
        var rangeEnd = w.StartUtc.AddMinutes(OpeningImpulsePullback.RangeMinutes);

        // 1 Range
        if (r.RangeHigh is { } rh && r.RangeLow is { } rl)
            steps.Add(new DemoTraceStep("Eröffnungsrange (15 min)", Met, $"{Hm(w.StartUtc)}–{Hm(rangeEnd)} UTC: Hoch {N(rh)}, Tief {N(rl)}.", null, Iso(rangeEnd)));
        else steps.Add(new DemoTraceStep("Eröffnungsrange (15 min)", waiting ? Open : NotMet, waiting ? $"bekannt ab {Hm(rangeEnd)} UTC" : block ?? "–"));
        if (r.RangeHigh is null) return Done();

        // 2 Aktivierung
        if (r.ActivationBar is { } a)
            steps.Add(new DemoTraceStep("Aktivierung (5m-Schluss jenseits Range und VWAP)", Met,
                $"{(r.Long == true ? "Long" : "Short")}: 5m-Kerze bis {Hm(r.ActivationClose!.Value)} UTC schloss bei {N(bars[a].Close)} {(r.Long == true ? $"über Range-Hoch {N(r.RangeHigh!.Value)}" : $"unter Range-Tief {N(r.RangeLow!.Value)}")} und auf der richtigen VWAP-Seite.",
                bars[a].Close, Iso(r.ActivationClose!.Value)));
        else
        {
            steps.Add(new DemoTraceStep("Aktivierung (5m-Schluss jenseits Range und VWAP)", waiting ? Open : NotMet, waiting ? "noch keine – wartet" : block ?? "–"));
            if (waiting)
            {
                trig.Add(new DemoTraceTrigger("Long-Aktivierung", r.RangeHigh.Value, $"5m-Schluss über {N(r.RangeHigh.Value)} und über dem Session-VWAP."));
                trig.Add(new DemoTraceTrigger("Short-Aktivierung", r.RangeLow!.Value, $"5m-Schluss unter {N(r.RangeLow.Value)} und unter dem Session-VWAP."));
            }
            return Done();
        }
        decimal level = r.Long == true ? r.RangeHigh.Value : r.RangeLow!.Value;

        // 3 Rücksetzer
        if (r.PullbackBar is { } p)
            steps.Add(new DemoTraceStep("Rücksetzer an die Range-Kante (≤ 10 Kerzen)", Met, $"Berührung {Hm(bars[p].OpenTime)} UTC an {N(level)}.", level, Iso(bars[p].OpenTime)));
        else
        {
            steps.Add(new DemoTraceStep("Rücksetzer an die Range-Kante (≤ 10 Kerzen)", waiting ? Open : NotMet, waiting ? $"wartet bis {Hm(r.ActivationClose!.Value.AddMinutes(OpeningImpulsePullback.PullbackBars))} UTC" : block ?? "–", level));
            if (waiting) trig.Add(new DemoTraceTrigger("Rücksetzer", level, $"{(r.Long == true ? "Tief" : "Hoch")} einer 1m-Kerze erreicht {N(level)} bis {Hm(r.ActivationClose!.Value.AddMinutes(OpeningImpulsePullback.PullbackBars))} UTC."));
            return Done();
        }

        // 4 Halten der ersten Berührung
        string holdState = block == "erste Berührung hält nicht" ? NotMet
            : r.ConfirmBar is not null || r.Price is not null || block == "Bestätigungskerze fehlt" ? Met : NotEval;
        steps.Add(new DemoTraceStep("Erste Berührung hält (Schluss jenseits Kante und VWAP)", holdState,
            holdState == Met ? $"Schluss {N(bars[p].Close)}." : block ?? "–", bars[p].Close));
        if (holdState != Met) return Done();

        // 5 Bestätigung
        if (r.Price is { } sig)
            steps.Add(new DemoTraceStep("Bestätigungskerze", Met, $"Schluss {N(sig.RefPrice)} am {Hm(sig.DecidedAt)} UTC → Signal {(sig.Long ? "Long" : "Short")}, Stop {N(sig.Stop)}.", sig.RefPrice, Iso(sig.DecidedAt)));
        else
        {
            decimal need = r.Long == true ? bars[p].High : bars[p].Low;
            steps.Add(new DemoTraceStep("Bestätigungskerze", waiting ? Open : NotMet, waiting ? "wartet auf die nächste 1m-Kerze" : block ?? "–", need));
            if (waiting) trig.Add(new DemoTraceTrigger("Bestätigung", need, $"nächste 1m-Kerze schließt {(r.Long == true ? "über" : "unter")} {N(need)} und auf der richtigen VWAP-Seite."));
        }
        return Done();

        DemoTraceSetup Done()
        {
            string state = r.Price is not null ? "Signal" : waiting ? "wartet" : "kein Signal";
            string summary = r.Price is { } s ? $"Signal {(s.Long ? "Long" : "Short")} am {Hm(s.DecidedAt)} UTC."
                : waiting ? $"wartet ({steps.LastOrDefault(x => x.State == Open)?.Label ?? "nächster Schritt"})." : $"{block}.";
            return new DemoTraceSetup("OIP-P", "Eröffnungs-Pullback", state, summary, steps, trig);
        }
    }

    // ------------------------------------------------------------------ Hilfen
    private (string Next, string Detail) NextTrade(DateTimeOffset now)
    {
        var st = _plan!.StateAt(now);
        DemoNow? n = null;
        try { n = _journal.Now(now); } catch { }
        bool armed = n?.Armed == true, allowed = n?.OrdersAllowed == true;
        string cond = armed && allowed ? "Strategie ist scharf, Orders erlaubt." : armed ? "Strategie scharf, aber Order-Gate gesperrt: " + string.Join("; ", n?.Blockers ?? Array.Empty<string>())
            : "Strategie NICHT scharf – handelt erst nach manuellem Scharfschalten in ATAS.";
        if (st.Phase == SessionPhase.Open && st.Current is { } c)
            return (armed && allowed ? $"jetzt – {c.Label} bis Close-out {Hm(c.CloseOutUtc)} UTC" : $"{c.Label} läuft bis {Hm(c.CloseOutUtc)} UTC – aber nicht freigegeben", cond);
        var next = st.Next;
        if (st.Phase == SessionPhase.CloseOut && st.Current is { } cc)
            return ($"{cc.Label}: Close-out – nächste Session {(next is null ? "unbekannt" : $"{next.Label} {next.Day:dd.MM.} ab {Hm(next.StartUtc)} UTC")}", cond);
        return (next is null ? "keine Session geplant" : $"{next.Label} {next.Day:dd.MM.} ab {Hm(next.StartUtc)} UTC", cond);
    }

    private (string? Run, string? Contract, List<(Candle Bar, MinuteFootprint? Fp)> Bars) FindRun(DateOnly day)
    {
        string runs = Path.Combine(_journal.Root, "runs");
        if (!Directory.Exists(runs)) return (null, null, new());
        string prefix = day.ToString("yyyy-MM-dd", Inv);
        foreach (var dir in Directory.GetDirectories(runs, "run-*").OrderByDescending(x => Path.GetFileName(x), StringComparer.Ordinal))
        {
            var bp = Path.Combine(dir, "bars.jsonl");
            var fi = new FileInfo(bp);
            if (!fi.Exists || fi.Length == 0) continue;
            if (string.CompareOrdinal(Path.GetFileName(dir), "run-" + day.AddDays(-7).ToString("yyyyMMdd", Inv)) < 0) break;   // ältere Läufe tragen den Tag nicht
            var bars = ReadBars(bp, fi);
            if (!bars.Any(b => b.Bar.OpenTime.UtcDateTime.ToString("yyyy-MM-dd", Inv) == prefix)) continue;
            return (Path.GetFileName(dir), RunContract(dir), bars);
        }
        return (null, null, new());
    }

    private List<(Candle Bar, MinuteFootprint? Fp)> ReadBars(string path, FileInfo fi)
    {
        string key = $"{path}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
        lock (_lk) if (_cache is { } c && c.Key == key) return c.Bars;
        var res = new List<(Candle, MinuteFootprint?)>();
        foreach (var l in DemoJournal.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(l)) continue;
            try { res.Add(ParseBar(l)); } catch (JsonException) { /* angeschnittene letzte Zeile beim Schreiben */ }
        }
        lock (_lk) _cache = (key, res);
        return res;
    }

    /// <summary>Eine Journalzeile (WriteBar: t,o,h,l,c,v,live,fp[[Preis,Bid,Ask]…]) → Kerze + Footprint wie im Adapter (Summen Bid/Ask je Kerze).</summary>
    public static (Candle Bar, MinuteFootprint? Fp) ParseBar(string line)
    {
        using var d = JsonDocument.Parse(line);
        var r = d.RootElement;
        var t = DateTimeOffset.Parse(r.GetProperty("t").GetString()!, Inv, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        var bar = new Candle { Symbol = "MNQ", OpenTime = t, CloseTime = t.AddMinutes(1), Open = r.GetProperty("o").GetDecimal(), High = r.GetProperty("h").GetDecimal(),
            Low = r.GetProperty("l").GetDecimal(), Close = r.GetProperty("c").GetDecimal(), Volume = r.GetProperty("v").GetDecimal() };
        MinuteFootprint? fp = null;
        if (r.TryGetProperty("fp", out var f) && f.ValueKind == JsonValueKind.Array && f.GetArrayLength() > 0)
        {
            var lv = new List<(decimal Price, decimal Bid, decimal Ask, int Trades)>();
            foreach (var x in f.EnumerateArray()) lv.Add((x[0].GetDecimal(), x[1].GetDecimal(), x[2].GetDecimal(), 0));
            fp = new MinuteFootprint(lv.Sum(x => x.Ask), lv.Sum(x => x.Bid), lv);
        }
        return (bar, fp);
    }

    private static string? RunContract(string dir)
    {
        var p = Path.Combine(dir, "run.json");
        if (!File.Exists(p)) return null;
        try
        {
            using var d = JsonDocument.Parse(File.ReadAllText(p));
            foreach (var k in new[] { "contract", "Contract" })
                if (d.RootElement.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String) return v.GetString();
        }
        catch (JsonException) { }
        return null;
    }

    private static string Phase(PlannedSessionWindow w, DateTimeOffset now) =>
        now < w.StartUtc ? "geplant" : now < w.CloseOutUtc ? "läuft" : now < w.EndUtc ? "Close-out" : "beendet";

    /// <summary>Erwartete Minuten von Sessionbeginn bis jetzt bzw. Sessionende (nur geschlossene Kerzen).</summary>
    private static int Expected(PlannedSessionWindow w, DateTimeOffset now)
    {
        var end = now < w.EndUtc ? now : w.EndUtc;
        return end <= w.StartUtc ? 0 : (int)Math.Floor((end - w.StartUtc).TotalMinutes);
    }

    private static List<string> Gaps(PlannedSessionWindow w, List<Candle> bars, DateTimeOffset now)
    {
        var have = new HashSet<DateTimeOffset>(bars.Select(b => b.OpenTime));
        var res = new List<string>();
        int n = Expected(w, now);
        DateTimeOffset? from = null;
        for (int m = 0; m <= n; m++)
        {
            var t = w.StartUtc.AddMinutes(m);
            bool miss = m < n && !have.Contains(t);
            if (miss) from ??= t;
            else if (from is { } f) { res.Add(t - f == TimeSpan.FromMinutes(1) ? $"{Hm(f)}" : $"{Hm(f)}–{Hm(t.AddMinutes(-1))}"); from = null; }
        }
        return res;
    }

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv);
    private static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", Inv);
    private static string N(decimal x) => x.ToString("0.##", Inv);
}
