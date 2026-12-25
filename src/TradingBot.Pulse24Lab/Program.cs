using System.Globalization;
using System.Text;
using System.Text.Json;
using TradingBot.Pulse24;

// PULSE 24 Lab – Register PULSE24-R1 (docs/pulse24/PULSE24_REGISTER.md). Nur Simulation auf lokalen Dateien, keine Orders.
//   pulse24lab families --phase dev|val|ho --data <csv> --out <dir> [--families S1,S2,S4,S5,S6] [--root <repo>]
//   pulse24lab tick --data <csv> --out <dir> [--function-check]
var inv = CultureInfo.InvariantCulture;
var a = Args.Parse(args);
var root = a.Get("root") ?? FindRoot();
var cfg = Pulse24Config.Load(root);
var cal = CmeEquityCalendar.Load(cfg.CalendarPath);
if (cfg.OrderPermission) throw new InvalidOperationException("orderPermission muss false sein (Research/Shadow).");
var outDir = a.Get("out") ?? "F:/FOB-Alpha/pulse24/runs";
Directory.CreateDirectory(outDir);
var reservedFrom = new DateOnly(2026, 12, 14);
var json = new JsonSerializerOptions { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

var phases = new Dictionary<string, (DateOnly From, DateOnly To)>
{
    ["dev"] = (new(2023, 1, 3), new(2024, 6, 28)),
    ["val"] = (new(2024, 7, 1), new(2025, 3, 31)),
    ["ho"] = (new(2025, 4, 1), new(2025, 12, 11)),
};
var confirmatory = new[] { "S1", "S2", "S4", "S5", "S6" };

switch (args.FirstOrDefault())
{
    case "families": RunFamilies(); break;
    case "tick": RunTick(); break;
    case "signals": RunSignals(); break;
    default: Console.WriteLine("Befehle: families | tick | signals"); break;
}

void RunFamilies()
{
    var phase = a.Get("phase") ?? "dev";
    var (from, to) = phases[phase];
    var fams = (a.Get("families") ?? string.Join(",", confirmatory)).Split(',').Select(Pulse24FamilyNames.Parse).ToList();
    // Sperren: VAL nur für DEV-Besteher, HO nur mit VAL-Besteher (Register §6)
    if (phase is "val" or "ho")
    {
        var prev = phase == "val" ? "dev" : "val";
        var dec = Path.Combine(outDir, $"decision_{prev}.json");
        if (!File.Exists(dec)) throw new InvalidOperationException($"{phase.ToUpper()} gesperrt: {dec} fehlt.");
        var passed = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(dec))!;
        var bad = fams.Where(f => !passed.TryGetValue(f.Code(), out var ok) || !ok).ToList();
        if (bad.Count > 0) throw new InvalidOperationException($"{phase.ToUpper()} gesperrt für {string.Join(",", bad.Select(f => f.Code()))}: Vorstufe nicht bestanden.");
        if (phase == "ho" && fams.Count != 1) throw new InvalidOperationException("HO: genau eine vorab bestimmte Familie.");
    }
    var cutoff = to.AddDays(2);
    var bars = LoadBars(a.Get("data")!, cutoff, functionCheck: false);
    Console.WriteLine($"Phase {phase}: {from}..{to}, {bars.Count} Bars geladen (bis {cutoff}, ohne spätere Daten)");
    var segIndex = Pulse24Backtest.SegmentIndex(bars, cal, from, to);
    var primary = ExitPlan.Primary(cfg.PrimaryExit);
    var report = new Dictionary<string, object>();
    var decision = new Dictionary<string, bool>();
    var pvals = new List<(string Code, double P)>();
    var md = new StringBuilder();
    md.AppendLine($"# PULSE 24 Lab – Phase {phase.ToUpper()} ({from:yyyy-MM-dd} … {to:yyyy-MM-dd})\n");
    md.AppendLine($"Daten: {Path.GetFileName(a.Get("data"))}, Kosten {cfg.Costs.FeePerSideUsd:0.00} USD/Seite, Slippage {cfg.Costs.SlippageTicksMarket} Tick, Tick {cfg.Costs.TickSize} = {cfg.Costs.TickValue} USD.\n");

    foreach (var f in fams)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var opt = new BacktestOptions(from, to, primary);
        var run = Pulse24Backtest.Run(bars, cal, cfg, new[] { f }, opt);
        var m = Pulse24Stats.Compute(run.Trades, run.TradingDays, cal);
        var p = Pulse24Stats.DayBootstrapP(run.TradingDays, run.Trades, 5000, 42);
        pvals.Add((f.Code(), p));
        // Robustheit
        var slip2 = Pulse24Backtest.Resimulate(bars, cal, cfg, run.Entries, PlanFor(f, primary), cfg.Costs.WithSlippage(2)).Sum(x => x.NetUsd);
        var slip3 = Pulse24Backtest.Resimulate(bars, cal, cfg, run.Entries, PlanFor(f, primary), cfg.Costs.WithSlippage(3)).Sum(x => x.NetUsd);
        var tgtFirst = Pulse24Backtest.Resimulate(bars, cal, cfg, run.Entries, PlanFor(f, primary), null, targetFirst: true).Sum(x => x.NetUsd);
        var delay = Pulse24Backtest.Run(bars, cal, cfg, new[] { f }, opt with { DelayBars = 1 });
        var max3 = Pulse24Backtest.Run(bars, cal, cfg, new[] { f }, opt with { MaxEntriesOverride = 3 });
        var k0 = Enumerable.Range(1, 200).Select(s => Pulse24Backtest.RandomControlNet(bars, cal, cfg, run.Trades, PlanFor(f, primary), segIndex, s)).OrderBy(x => x).ToArray();
        var mc = Pulse24Stats.MonteCarlo(run.TradingDays, run.Trades, 5000, 250, 7);
        var famRep = new Dictionary<string, object>
        {
            ["family"] = f.Code(), ["title"] = f.Title(), ["metrics"] = m, ["bootstrapP"] = p,
            ["robust"] = new Dictionary<string, object>
            {
                ["net_slip2"] = R(slip2), ["net_slip3"] = R(slip3), ["net_targetFirstOnAmbiguous"] = R(tgtFirst),
                ["net_delay1"] = R(delay.Trades.Sum(x => x.NetUsd)), ["trades_delay1"] = delay.Trades.Count,
                ["net_max3"] = R(max3.Trades.Sum(x => x.NetUsd)), ["trades_max3"] = max3.Trades.Count,
                ["k0_median"] = R(k0[k0.Length / 2]), ["k0_p95"] = R(k0[(int)(0.95 * k0.Length)]), ["k0_p5"] = R(k0[(int)(0.05 * k0.Length)]),
                ["mc250_p5"] = R(mc.P5Net), ["mc250_median"] = R(mc.MedianNet), ["mc250_p95"] = R(mc.P95Net), ["mc250_medianDD"] = R(mc.MedianDd), ["mc250_p95DD"] = R(mc.P95Dd), ["mc250_probLoss"] = R(mc.ProbLoss),
            },
            ["rejections"] = run.Rejections,
        };
        bool devPass = m.Trades >= 150 && m.NetUsd > 0 && m.ProfitFactor >= 1.10 && m.ExpectancyUsd >= 2.0;
        famRep["devCriterion"] = devPass;
        famRep["valCriterionParts"] = new Dictionary<string, object>
        {
            ["net>0"] = m.NetUsd > 0, ["pf>=1.05"] = m.ProfitFactor >= 1.05, ["net>k0_p95"] = m.NetUsd > k0[(int)(0.95 * k0.Length)], ["net_slip2>0"] = slip2 > 0,
        };
        if (phase == "dev")
        {
            decision[f.Code()] = devPass;
            famRep["exits"] = ExitGrid(bars, run, f);
            famRep["management"] = MgmtGrid(bars, run, f);
        }
        report[f.Code()] = famRep;
        WriteTrades(Path.Combine(outDir, $"trades_{phase}_{f.Code()}.csv"), run.Trades);
        md.AppendLine($"## {f.Code()} {f.Title()}  ({sw.Elapsed.TotalSeconds:0}s)\n");
        md.AppendLine($"Handelstage {m.TradingDays} · Trades {m.Trades} ({m.TradesPerDay:0.00}/Tag, L {m.Long} / S {m.Short}) · Treffer {m.HitRate:P1} · PF {m.ProfitFactor:0.00} · **Netto {m.NetUsd:0.00} USD** · Erwartung {m.ExpectancyUsd:0.00} · Median {m.MedianUsd:0.00} · MaxDD {m.MaxDrawdownUsd:0.00} · Bootstrap-p {p:0.000}");
        md.AppendLine($"\nRobust: 2 Ticks {slip2:0.00} · 3 Ticks {slip3:0.00} · Ziel zuerst {tgtFirst:0.00} · +1 Bar {delay.Trades.Sum(x => x.NetUsd):0.00} · max 3/Tag {max3.Trades.Sum(x => x.NetUsd):0.00} · ohne beste 3/5/10 Tage {m.NetWithoutBest3Days:0.00}/{m.NetWithoutBest5Days:0.00}/{m.NetWithoutBest10Days:0.00} · K0 Median {k0[100]:0.00}, 95 % {k0[190]:0.00}");
        md.AppendLine($"\nDEV-Kriterium: {(devPass ? "BESTANDEN" : "nicht bestanden")}\n");
        Console.WriteLine($"{f.Code()}: n={m.Trades} net={m.NetUsd:0.00} PF={m.ProfitFactor:0.00} p={p:0.000} slip2={slip2:0.00} K0p95={k0[190]:0.00} dev={devPass} ({sw.Elapsed.TotalSeconds:0}s)");
    }

    // Holm über die 5 konfirmatorischen Familien (m fest = 5)
    var adj = Pulse24Stats.Holm(pvals.Select(x => x.P).ToList(), 5);
    report["holm"] = pvals.Select((x, i) => new { family = x.Code, p = x.P, holm = adj[i] }).ToList();
    if (phase == "val")
        foreach (var (x, i) in pvals.Select((x, i) => (x, i)))
        {
            var parts = (Dictionary<string, object>)((Dictionary<string, object>)report[x.Code])["valCriterionParts"];
            decision[x.Code] = parts.Values.All(v => v is true) && adj[i] < 0.05;
        }

    // Portfolio (beschreibend): alle Familien zusammen, max. 1 Position, feste Priorität
    if (fams.Count > 1)
    {
        var pr = Pulse24Backtest.Run(bars, cal, cfg, fams, new BacktestOptions(from, to, primary));
        var pm = Pulse24Stats.Compute(pr.Trades, pr.TradingDays, cal);
        report["portfolio"] = new { metrics = pm, byFamily = pr.Trades.GroupBy(t => t.Family.Code()).ToDictionary(g => g.Key, g => new { n = g.Count(), net = R(g.Sum(t => t.NetUsd)) }), rejections = pr.Rejections };
        md.AppendLine($"## Portfolio ({string.Join("+", fams.Select(x => x.Code()))}, max 5/Tag, 1 Position)\n\nTrades {pm.Trades} ({pm.TradesPerDay:0.00}/Tag) · PF {pm.ProfitFactor:0.00} · Netto {pm.NetUsd:0.00} · MaxDD {pm.MaxDrawdownUsd:0.00}\n");
    }
    if (decision.Count > 0) File.WriteAllText(Path.Combine(outDir, $"decision_{phase}.json"), JsonSerializer.Serialize(decision, json));
    report["decision"] = decision;
    File.WriteAllText(Path.Combine(outDir, $"report_{phase}.json"), JsonSerializer.Serialize(report, json));
    md.AppendLine("## Holm (m = 5)\n");
    foreach (var (x, i) in pvals.Select((x, i) => (x, i))) md.AppendLine($"- {x.Code}: p {x.P:0.000} → Holm {adj[i]:0.000}");
    md.AppendLine($"\nEntscheidung {phase.ToUpper()}: " + string.Join(", ", decision.Select(kv => $"{kv.Key} {(kv.Value ? "bestanden" : "nicht bestanden")}")));
    File.WriteAllText(Path.Combine(outDir, $"report_{phase}.md"), md.ToString());
    Console.WriteLine(md.ToString());
}

ExitPlan PlanFor(Pulse24Family f, ExitPlan primary) =>
    f == Pulse24Family.S6DirectionalChange ? primary with { Kind = ExitKind.Native, Name = "native" } : primary;

object ExitGrid(List<Bar1m> bars, BacktestRun run, Pulse24Family f)
{
    var plans = new[]
    {
        new ExitPlan("E1", ExitKind.Fixed, 20, 30, 60), new ExitPlan("E2", ExitKind.Fixed, 30, 40, 60),
        new ExitPlan("E3", ExitKind.Fixed, 40, 60, 60), new ExitPlan("E4", ExitKind.Fixed, 40, 80, 60),
        new ExitPlan("E5", ExitKind.Volatility, 0, 0, 60), new ExitPlan("E6", ExitKind.Structural, 0, 0, 60),
    };
    return plans.ToDictionary(p => p.Name, p =>
    {
        var t = Pulse24Backtest.Resimulate(bars, cal, cfg, run.Entries, p);
        var m = Pulse24Stats.Compute(t, run.TradingDays, cal);
        return (object)new { n = m.Trades, net = R(m.NetUsd), pf = R(m.ProfitFactor), hit = R(m.HitRate), exp = R(m.ExpectancyUsd), dd = R(m.MaxDrawdownUsd) };
    });
}

object MgmtGrid(List<Bar1m> bars, BacktestRun run, Pulse24Family f)
{
    var e3 = new ExitPlan("E3", ExitKind.Fixed, 40, 60, 60);
    var res = new Dictionary<string, object>();
    var baseT = Pulse24Backtest.Resimulate(bars, cal, cfg, run.Entries, e3);
    foreach (var mg in Enum.GetValues<Management>())
    {
        var t = mg == Management.None ? baseT : Pulse24Backtest.Resimulate(bars, cal, cfg, run.Entries, e3 with { Management = mg, Name = mg.ToString() });
        var m = Pulse24Stats.Compute(t, run.TradingDays, cal);
        var entry = new Dictionary<string, object> { ["n"] = m.Trades, ["net"] = R(m.NetUsd), ["pf"] = R(m.ProfitFactor), ["hit"] = R(m.HitRate), ["dd"] = R(m.MaxDrawdownUsd) };
        if (mg != Management.None)
        {
            int killed = 0, prevented = 0;
            for (var i = 0; i < t.Count; i++)
            {
                if (baseT[i].NetUsd > 0 && t[i].NetUsd < baseT[i].NetUsd && t[i].ExitReason.StartsWith("Stop (BE")) killed++;
                if (baseT[i].NetUsd <= 0 && t[i].NetUsd > baseT[i].NetUsd) prevented++;
            }
            entry["winnersKilled"] = killed; entry["losersImproved"] = prevented;
        }
        res[mg.ToString()] = entry;
    }
    res["givebackTicksAvg_M0"] = R(baseT.Count == 0 ? 0 : baseT.Average(x => x.MfeTicks - Math.Max(0, x.GrossTicks)));
    res["mfeTicksAvg_M0"] = R(baseT.Count == 0 ? 0 : baseT.Average(x => x.MfeTicks));
    return res;
}

// Explorative Diagnose (nur DEV): jedes Signal unabhängig simuliert, ohne Tageslimit/Positionssperre, primärer Exit.
// Zeigt den Brutto-/Netto-Gehalt je Familie und CME-Segment unabhängig von der Tageslimit-Reihenfolge. Kein konfirmatorischer Test.
void RunSignals()
{
    var (from, to) = phases["dev"];
    var bars = LoadBars(a.Get("data")!, to.AddDays(2), functionCheck: false);
    var primary = ExitPlan.Primary(cfg.PrimaryExit);
    var rep = new Dictionary<string, object>();
    var md = new StringBuilder("# PULSE 24 – Signal-Diagnose DEV (explorativ, jedes Signal unabhängig, kein Tageslimit)\n\n| Familie | Segment | Signale | Brutto USD/Signal | Netto USD/Signal | Netto Summe | Treffer |\n|---|---|---:|---:|---:|---:|---:|\n");
    foreach (var f in confirmatory.Select(Pulse24FamilyNames.Parse))
    {
        var core = new Pulse24Core(cal, null, new[] { f });
        var entries = new List<(Pulse24Signal, int)>();
        for (var i = 0; i < bars.Count - 1; i++)
        {
            foreach (var s in core.OnBarClosed(bars[i]))
            {
                var nb = bars[i + 1]; var d = cal.TradingDay(nb.StartUtc);
                if (d < from || d > to || (nb.StartUtc - s.BarCloseUtc).TotalMinutes > 1 || !cal.IsOpen(nb.StartUtc)) continue;
                if ((cal.NextCloseUtc(nb.StartUtc) - nb.StartUtc).TotalMinutes < cfg.Risk.NoNewEntriesBeforeCloseMinutes) continue;
                entries.Add((s, i + 1));
            }
        }
        var t = Pulse24Backtest.Resimulate(bars, cal, cfg, entries, PlanFor(f, primary));
        var bySeg = t.GroupBy(x => x.Segment).OrderBy(g => g.Key).ToList();
        rep[f.Code()] = bySeg.ToDictionary(g => g.Key.ToString(), g => new { n = g.Count(), grossUsd = R(g.Average(x => x.GrossTicks) * cfg.Costs.TickValue), netUsd = R(g.Average(x => x.NetUsd)), netSum = R(g.Sum(x => x.NetUsd)), hit = R(g.Count(x => x.NetUsd > 0) / (double)g.Count()) });
        foreach (var g in bySeg)
            md.AppendLine($"| {f.Code()} | {g.Key} | {g.Count()} | {g.Average(x => x.GrossTicks) * cfg.Costs.TickValue:0.00} | {g.Average(x => x.NetUsd):0.00} | {g.Sum(x => x.NetUsd):0} | {g.Count(x => x.NetUsd > 0) / (double)g.Count():P0} |");
        md.AppendLine($"| **{f.Code()} gesamt** | | **{t.Count}** | **{t.Average(x => x.GrossTicks) * cfg.Costs.TickValue:0.00}** | **{t.Average(x => x.NetUsd):0.00}** | **{t.Sum(x => x.NetUsd):0}** | {t.Count(x => x.NetUsd > 0) / (double)t.Count:P0} |");
        Console.WriteLine($"{f.Code()}: {t.Count} Signale, brutto {t.Average(x => x.GrossTicks) * cfg.Costs.TickValue:0.00} USD/Signal");
    }
    File.WriteAllText(Path.Combine(outDir, "signals_dev.json"), JsonSerializer.Serialize(rep, json));
    File.WriteAllText(Path.Combine(outDir, "signals_dev.md"), md.ToString());
    Console.WriteLine(md.ToString());
}

void RunTick()
{
    var fc = a.Has("function-check");
    var bars = LoadBars(a.Get("data")!, DateOnly.MaxValue, fc);
    var core = new Pulse24Core(cal);
    var timeline = new Dictionary<string, Dictionary<string, int>>();
    var signals = new List<object>();
    foreach (var b in bars)
    {
        foreach (var s in core.OnBarClosed(b)) signals.Add(new { t = s.BarCloseUtc, fam = s.Family.Code(), dir = s.Direction, px = s.SignalPrice, s.Reason });
        foreach (var st in core.Status.Values)
        {
            if (!timeline.TryGetValue(st.Family.Code(), out var d)) timeline[st.Family.Code()] = d = new();
            d[st.State.ToString()] = d.TryGetValue(st.State.ToString(), out var v) ? v + 1 : 1;
        }
    }
    var day = cal.TradingDay(bars[0].StartUtc);
    var from = day; var to = day;
    var runs = new Dictionary<string, object>();
    foreach (var f in Enum.GetValues<Pulse24Family>())
    {
        var r = Pulse24Backtest.Run(bars, cal, cfg, new[] { f }, new BacktestOptions(from, to, ExitPlan.Primary(cfg.PrimaryExit)));
        runs[f.Code()] = new { n = r.Trades.Count, net = R(r.Trades.Sum(x => x.NetUsd)), trades = r.Trades.Select(x => new { x.EntryUtc, x.Direction, x.EntryPrice, x.ExitUtc, x.ExitPrice, x.ExitReason, net = R(x.NetUsd), x.SignalReason }) };
    }
    var rep = new { note = (fc ? "FUNKTIONSPRÜFUNG auf Forward-Reserve – kein Forschungsergebnis. " : "") + "1 Tag = Funktionsprüfung, kein Beweis.", bars = bars.Count, statusBars = timeline, signals, runs };
    var name = (fc ? "FUNKTIONSPRUEFUNG_" : "") + $"tick_{day:yyyy-MM-dd}.json";
    File.WriteAllText(Path.Combine(outDir, name), JsonSerializer.Serialize(rep, json));
    Console.WriteLine(JsonSerializer.Serialize(new { rep.note, rep.bars, rep.statusBars, signals = signals.Count, runs = runs.ToDictionary(k => k.Key, k => k.Value) }, json));
}

List<Bar1m> LoadBars(string path, DateOnly cutoff, bool functionCheck)
{
    var list = new List<Bar1m>(1_100_000);
    using var r = new StreamReader(path);
    var header = r.ReadLine()!.Split(',');
    var hasOf = header.Length >= 8;
    string? line;
    while ((line = r.ReadLine()) is not null)
    {
        var p = line.Split(',');
        var t = DateTime.Parse(p[0], inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        var d = DateOnly.FromDateTime(t);
        if (d >= cutoff) break;
        if (d >= reservedFrom && !functionCheck) throw new InvalidOperationException($"Forward-Reserve ab {reservedFrom}: {path} enthält {t:u}. Nur mit --function-check.");
        list.Add(new Bar1m(t, D(p[1]), D(p[2]), D(p[3]), D(p[4]), D(p[5]), hasOf ? D(p[6]) : null, hasOf ? D(p[7]) : null));
    }
    return list;
}

static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
static double R(double v) => double.IsFinite(v) ? Math.Round(v, 3) : v;

void WriteTrades(string path, IReadOnlyList<TradeResult> t)
{
    using var w = new StreamWriter(path);
    w.WriteLine("family,dir,trading_day,segment,signal_utc,entry_utc,entry,exit_utc,exit,reason,stop_t,target_t,gross_t,net_usd,mfe_t,mae_t,ambiguous");
    foreach (var x in t)
        w.WriteLine(string.Join(",", x.Family.Code(), x.Direction, x.TradingDay.ToString("yyyy-MM-dd"), x.Segment, x.SignalUtc.ToString("o"), x.EntryUtc.ToString("o"),
            x.EntryPrice.ToString(inv), x.ExitUtc.ToString("o"), x.ExitPrice.ToString(inv), x.ExitReason.Replace(',', ';'), x.StopTicks, x.TargetTicks,
            x.GrossTicks.ToString("0.##", inv), x.NetUsd.ToString("0.##", inv), x.MfeTicks.ToString("0.##", inv), x.MaeTicks.ToString("0.##", inv), x.Ambiguous));
}

static string FindRoot()
{
    var d = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (d is not null && !File.Exists(Path.Combine(d.FullName, "TradingBot.sln"))) d = d.Parent;
    return d?.FullName ?? throw new InvalidOperationException("Repo-Wurzel (TradingBot.sln) nicht gefunden; --root angeben.");
}

sealed class Args
{
    private readonly Dictionary<string, string?> _d = new();
    public static Args Parse(string[] a)
    {
        var r = new Args();
        for (var i = 1; i < a.Length; i++)
            if (a[i].StartsWith("--")) { var k = a[i][2..]; var v = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[++i] : null; r._d[k] = v; }
        return r;
    }
    public string? Get(string k) => _d.TryGetValue(k, out var v) ? v : null;
    public bool Has(string k) => _d.ContainsKey(k);
}
