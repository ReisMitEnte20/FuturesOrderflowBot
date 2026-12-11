using System.Diagnostics;
using TradingBot.Application.Strategies.Research;

namespace TradingBot.DevDashboard.Services.Research;

public sealed record Br0Diff(string Kind, string Session, string Day, string DecidedAt, string Side, string Text);
public sealed record Br0ParityResult(int Sessions, int ReferenceSignals, int CoreSignals, int Equal, List<Br0Diff> Diffs, int PrefixRuns, int CausalViolations,
    List<Br0Diff> CausalSamples, double Seconds, string Verdict, string[] Rules, Br0NoEntryDay? NoEntryExample,
    int? LiveEngineSignals = null, int? LiveEngineEqual = null, List<Br0Diff>? LiveEngineDiffs = null);
public sealed record Br0NoEntryDay(string Day, string Why);

public sealed partial class OrderflowV2Service
{
    /// <summary>Footprint-/Profil-Cache für einen Prüflauf (jede gz-Datei nur einmal laden – der Präfixtest ruft je Kerze neu auf).</summary>
    private sealed class Br0Cache
    {
        public readonly Dictionary<string, Dictionary<DateTimeOffset, MinuteFootprint>> Fp = new();
        public readonly Dictionary<string, PoiSessionData?> Prof = new();
    }

    private Dictionary<DateTimeOffset, MinuteFootprint> Br0Fp(Sess s, Br0Cache? c)
    {
        if (c is null) return Footprint(s);
        if (!c.Fp.TryGetValue(s.W.Id, out var m)) c.Fp[s.W.Id] = m = Footprint(s);
        return m;
    }

    private PoiSessionData? Br0Profile(Sess? s, Br0Cache? c = null)
    {
        if (s is null) return null;
        if (c is not null && c.Prof.TryGetValue(s.W.Id, out var hit)) return hit;
        var map = Br0Fp(s, c);
        var p = Br0Core.Profile(s.W, s.Bars, s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null));
        if (c is not null) { c.Prof[s.W.Id] = p; c.Fp.Remove(s.W.Id); }
        return p;
    }

    /// <summary>Signale einer Session über den gemeinsamen Kern (Vortagsprofile aus <paramref name="byKey"/>). Missing = Grund ohne V1-Level.</summary>
    private (List<Br0Signal> Signals, string? Missing) Br0SignalsFor(Sess s, Dictionary<(string, DateOnly), Sess> byKey, decimal tick, int? prefix = null, Br0Cache? c = null)
    {
        var pd = NyPocReactionV1.PreviousWeekday(s.W.Day);
        var (lvl, missing) = Br0Core.NyPoc(Br0Profile(byKey.GetValueOrDefault(("London", pd)), c), Br0Profile(byKey.GetValueOrDefault(("NewYork", pd)), c), tick);
        var map = Br0Fp(s, c);
        var bars = prefix is { } n ? s.Bars.Take(n).ToList() : s.Bars;
        var fps = bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null).ToList();
        return (Br0Core.Signals(s.W, bars, fps, lvl, tick), missing);
    }

    /// <summary>Kern = Referenzpfad? (1) Alle Forschungssessions: Signale des Kerns gegen Evaluate + s1-ny-poc + DetectOip. (2) Kausalität: jeder Kerzen-Präfix.</summary>
    public Br0ParityResult Br0Parity(bool causal = true, bool live = false)
    {
        var sw = Stopwatch.StartNew();
        const decimal tick = 0.25m;
        var all = Sessions("MNQ");
        var byKey = all.ToDictionary(s => (s.W.Key, s.W.Day));
        var idxs = Enumerable.Range(0, all.Count).ToList();
        var (_, v1rows, oip) = FwdCandidates(all, idxs, tick, 2m, 0.5m, new[] { 1 });
        string K(string kind, string sess, string day, string at, bool lg, decimal rf, decimal st) => $"{kind}|{sess}|{day}|{at}|{(lg ? "L" : "S")}|{rf:0.00}|{st:0.00}";
        var refs = v1rows.Select(r => K("V1", r.Session, r.Day, r.DecidedAt, r.Long, r.RefPrice, r.Stop)).ToList();
        foreach (var (res, s) in oip) if (res.Price is { } p) refs.Add(K("OIP-P", s.W.Key, DayOf(s), Iso(p.DecidedAt), p.Long, p.RefPrice, p.Stop));
        var core = new List<string>();
        var cache = new Br0Cache();
        var bySess = new Dictionary<string, List<Br0Signal>>();
        Br0NoEntryDay? noEntry = null;
        foreach (var s in all)
        {
            var (sig, missing) = Br0SignalsFor(s, byKey, tick, null, cache);
            bySess[s.W.Id] = sig;
            cache.Fp.Clear();
            core.AddRange(sig.Select(x => K(x.Kind, x.Session, x.Day, Iso(x.DecidedAt), x.Long, x.RefPrice, x.Stop)));
            if (noEntry is null && sig.Count == 0 && s.W.Key == "NewYork" && missing is null && s.W.Day.Month >= 10)
                noEntry = new Br0NoEntryDay(DayOf(s), "New York: NY-POC des Vortags war vorhanden, aber keine bestätigte Reaktion daran (Berührung ohne Rückeroberung bzw. Durchbruch ohne gehaltenen Rücktest) und kein bestätigter Eröffnungs-Pullback – deshalb kein Einstieg.");
        }
        var rs = refs.ToHashSet(); var cs = core.ToHashSet();
        var diffs = refs.Where(x => !cs.Contains(x)).Select(x => Diff(x, "nur Referenz")).Concat(core.Where(x => !rs.Contains(x)).Select(x => Diff(x, "nur Kern"))).Take(50).ToList();
        int runs = 0, viol = 0; var samples = new List<Br0Diff>();
        if (causal)
            foreach (var s in all)
            {
                if (s.Bars.Count == 0) continue;
                var full = bySess[s.W.Id];
                for (int n = 1; n <= s.Bars.Count; n++)
                {
                    var close = s.Bars[n - 1].CloseTime;
                    var (pre, _) = Br0SignalsFor(s, byKey, tick, n, cache);
                    runs++;
                    var expect = full.Where(x => x.DecidedAt <= close).Select(x => x.Id + x.RefPrice + x.Stop).ToList();
                    var got = pre.Select(x => x.Id + x.RefPrice + x.Stop).ToList();
                    if (!expect.SequenceEqual(got))
                    {
                        viol++;
                        if (samples.Count < 10) samples.Add(new Br0Diff("Präfix", s.W.Key, DayOf(s), Iso(close), "", $"bis {close:HH:mm}: erwartet [{string.Join(", ", expect)}], Präfix [{string.Join(", ", got)}]"));
                    }
                }
                cache.Fp.Clear();
            }
        // (3) Live-Klasse: alle Sessions Kerze für Kerze (aufsteigend, mit Footprint) durch Br0LiveEngine wie im ATAS-Adapter.
        int? liveN = null, liveEq = null; List<Br0Diff>? liveDiffs = null;
        if (live)
        {
            var eng = new TradingBot.AtasDemo.Br0LiveEngine(_plan, tick);
            var got = new List<string>();
            foreach (var s in all)
            {
                var map = Br0Fp(s, cache);
                foreach (var b in s.Bars)
                    foreach (var x in eng.OnClosedBar(b, map.TryGetValue(b.OpenTime, out var m) ? m : null))
                        got.Add(K(x.Kind, x.Session, x.Day, Iso(x.DecidedAt), x.Long, x.RefPrice, x.Stop));
                cache.Fp.Clear();
            }
            var gs = got.ToHashSet();
            liveN = got.Count; liveEq = refs.Count(gs.Contains);
            liveDiffs = refs.Where(x => !gs.Contains(x)).Select(x => Diff(x, "nur Referenz")).Concat(got.Where(x => !rs.Contains(x)).Select(x => Diff(x, "nur Live-Engine"))).Take(50).ToList();
        }
        bool ok = diffs.Count == 0 && viol == 0 && (liveDiffs is null || liveDiffs.Count == 0);
        return new Br0ParityResult(all.Count, refs.Count, core.Count, refs.Count(cs.Contains), diffs, runs, viol, samples, Math.Round(sw.Elapsed.TotalSeconds, 1),
            ok ? "Kern = Referenzpfad: gleiche Signale (Art, Zeit, Richtung, Signalkurs, Stop) und kausal (kein Präfix weicht ab)." : "ABWEICHUNG – Kern nicht freigeben.",
            Br0Core.Rules, noEntry, liveN, liveEq, liveDiffs);

        static Br0Diff Diff(string k, string side) { var p = k.Split('|'); return new Br0Diff(p[0], p[1], p[2], p[3], side, k); }
    }

    /// <summary>
    /// HISTORISCHES Beispiel-Journal (für Replay-Ansicht ohne vorhandenen Demo-Trade): dieselbe Live-Engine und dasselbe Shadow-Modell wie im ATAS-Adapter
    /// laufen Kerze für Kerze über gespeicherte Forschungsdaten (Vortage für das Profil, dann die gewählte Session). Es entsteht KEIN ATAS-Demo-Fill –
    /// nur Signale („history-signal“) und Modell-Fills. Ordner und Lauf-Id sind als historisch gekennzeichnet.
    /// </summary>
    public string Br0HistoryExample(string root, string? sessionKey = null, string? day = null)
    {
        const decimal tick = 0.25m;
        var all = Sessions("MNQ");
        var byKey = all.ToDictionary(s => (s.W.Key, s.W.Day));
        var cache = new Br0Cache();
        Sess? target = null;
        if (day is not null)
        {
            var d = DateOnly.ParseExact(day, "yyyy-MM-dd", Inv);
            target = byKey.GetValueOrDefault((sessionKey ?? "NewYork", d)) ?? throw new FileNotFoundException($"Keine Forschungssession {sessionKey ?? "NewYork"} {day}.");
        }
        else
            for (int i = all.Count - 1; i >= 0 && target is null; i--)
                if (all[i].W.Key == (sessionKey ?? "NewYork") && Br0SignalsFor(all[i], byKey, tick, null, cache).Signals.Count > 0) target = all[i];
        if (target is null) throw new FileNotFoundException("Keine Session mit B/R0-Signal gefunden.");
        string runId = $"historisch-{target.W.Key.ToLowerInvariant()}-{target.W.Day:yyyy-MM-dd}";
        string dir = Path.Combine(root, "runs", runId);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        var first = NyPocReactionV1.PreviousWeekday(NyPocReactionV1.PreviousWeekday(target.W.Day));
        using (var j = new TradingBot.AtasDemo.DemoJournal(root, new TradingBot.AtasDemo.DemoRunInfo
        {
            RunId = runId, StrategyId = Br0Core.StrategyId, StrategyVersion = Br0Core.Version, AdapterVersion = "historisch (kein Adapter)", Contract = "MNQ", TickSize = tick,
            DataSource = "HISTORISCH: gespeicherte Forschungsdaten (1m-Kerzen + Footprint), keine Ticks – kein ATAS-Demo-Fill", SimulatorId = "keiner",
            SessionPlan = "London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York, Close-out 5 min vor Ende", StartedUtc = Iso(target.W.StartUtc),
        }))
        {
            File.WriteAllText(Path.Combine(dir, "HISTORICAL"), "Historisches Beispiel – keine Demo-Order, kein ATAS-Demo-Fill.");
            var eng = new TradingBot.AtasDemo.Br0LiveEngine(_plan, tick);
            var sh = new TradingBot.AtasDemo.Br0ShadowModel(tick, 1m, 1m, Br0Core.Contracts, j.Write);
            foreach (var s in all.Where(x => x.W.Day >= first && x.W.StartUtc <= target.W.StartUtc))
            {
                var map = Br0Fp(s, cache);
                bool inT = ReferenceEquals(s, target);
                foreach (var b in s.Bars)
                {
                    var fp = map.TryGetValue(b.OpenTime, out var m) ? m : null;
                    if (inT) j.WriteBar(b.OpenTime, b.Open, b.High, b.Low, b.Close, b.Volume, fp?.Levels.Select(l => (l.Price, l.Bid, l.Ask)), false);
                    var sigs = eng.OnClosedBar(b, fp);
                    if (!inT) continue;
                    sh.OnBars(eng.BarsOf(s.W.Id), b.CloseTime);
                    foreach (var x in sigs)
                    {
                        j.Write(new TradingBot.AtasDemo.DemoEvent { T = TradingBot.AtasDemo.DemoJson.Iso(b.CloseTime), Mt = TradingBot.AtasDemo.DemoJson.Iso(x.DecidedAt), Type = "history-signal",
                            Sig = x.Id, Kind = x.Kind, Session = x.Session, Day = x.Day, Side = x.Long ? "Long" : "Short", Ref = x.RefPrice, Stop = x.Stop,
                            Text = "HISTORISCH – Signal der Live-Engine auf gespeicherten Daten; keine Order, kein ATAS-Demo-Fill. " + x.Reason });
                        sh.OnSignal(x, s.W, b.CloseTime);
                    }
                }
                cache.Fp.Clear();
            }
        }
        return runId;
    }
}
