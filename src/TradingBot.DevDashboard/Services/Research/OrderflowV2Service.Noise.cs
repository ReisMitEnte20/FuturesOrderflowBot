using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// Idee „Rauschband“ (NA, docs/LUCID_E60_REGISTER.md, config/propfirms/lucid-na.json): Stufe 1 einzeln bei 1 MNQ gegen zwei Kontrollen,
// Stufe 2 auf dem gemeinsamen Konto innerhalb von E60 gegen A/R0 und B/R0. Nur Simulation.

public sealed record NaAccountModel(string Key, string Base, string[] Kinds);
public sealed record NaConfigFile(string Id, string FrozenAt, string Note, string Session, int Lookback, int MinMinutes, decimal Vm, int[] CheckMinutes, int[] SlipTicks,
    string TestFrom, int TopDaysOut, List<NaAccountModel> AccountModels, string Reference);
public sealed record NaStat(string Variant, int Slip, int Signals, int Days, int EvalDays, int NotEvaluable, decimal Net, decimal NetPerSignal, decimal WinRate, decimal NetNonV1Days,
    int NonV1Days, decimal NetWithoutTop, List<E30DayCount> TopDays, decimal NetBefore, decimal NetFrom, decimal MaxDd, Dictionary<string, decimal> Months, int MonthsPositive);
public sealed record NaPair(string Model, int Slip, string View, int H, int PassRef, int PassNew, int LostRef, int LostNew, int BlockedRef, int BlockedNew, int AddPass,
    int LostPass, int DistinctDays, List<E30DayCount> TopDays, List<string> AddPassStarts, List<string> LostPassStarts);
public sealed record NaWithout(string Model, int Slip, List<string> RemovedDays, int Pass60, int Lost60, int Blocked60, int PassRef60, int AddPass);
public sealed record NaBlock(string Model, int Slip, string Block, int N, int PassRef, int PassNew, int LostRef, int LostNew, int BlockedRef, int BlockedNew);

public sealed partial class OrderflowV2Service
{
    public const string NaKind = "NA";

    public async Task<E60Run> RunNaAsync(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunNaCore(ct), ct); }
        finally { _one.Release(); }
    }

    private NaConfigFile LoadNaConfig() => JsonSerializer.Deserialize<NaConfigFile>(File.ReadAllText(Path.Combine(RepoRoot, "config", "propfirms", "lucid-na.json")), CfgJson)
        ?? throw new InvalidOperationException("Konfiguration lucid-na.json leer.");

    /// <summary>NA- und Kontrollpositionen je NY-Session (nur Vergangenheit für σ). Rückgabe: Variante → (Tag, Session, Raster, Positionen); plus nicht auswertbare Tage.</summary>
    private (Dictionary<string, List<(string Day, Sess S, TradingBot.Domain.Models.Candle?[] G, List<NoiseArea.NaPosition> P)>> ByVariant, int NotEvaluable) NaPositions(NaConfigFile na)
    {
        var ny = Sessions("MNQ").Where(s => s.W.Key == na.Session).OrderBy(s => s.W.StartUtc).ToList();
        var grids = ny.Select(s => NoiseArea.Grid(s.Bars, s.W.StartUtc)).ToList();
        var res = new Dictionary<string, List<(string, Sess, TradingBot.Domain.Models.Candle?[], List<NoiseArea.NaPosition>)>> { ["NA"] = new(), ["K1"] = new(), ["K2"] = new() };
        int notEval = 0;
        for (int i = 0; i < ny.Count; i++)
        {
            var prev = new List<TradingBot.Domain.Models.Candle?[]>();
            for (int j = i - 1; j >= 0 && prev.Count < na.Lookback; j--) if (NoiseArea.Present(grids[j]) >= na.MinMinutes) prev.Add(grids[j]);
            int closeOut = (int)Math.Round((ny[i].W.CloseOutUtc - ny[i].W.StartUtc).TotalMinutes);
            var sTod = prev.Count >= na.Lookback ? NoiseArea.SigmaTod(prev, na.Lookback) : new decimal?[NoiseArea.Minutes];
            var sRw = prev.Count >= na.Lookback ? NoiseArea.SigmaRw(prev, na.Lookback) : new decimal?[NoiseArea.Minutes];
            if (prev.Count < na.Lookback || grids[i][0] is null) { notEval++; continue; }
            string day = DayOf(ny[i]);
            res["NA"].Add((day, ny[i], grids[i], NoiseArea.Run(grids[i], sTod, na.CheckMinutes, closeOut, na.Vm)));
            res["K1"].Add((day, ny[i], grids[i], NoiseArea.Run(grids[i], sRw, na.CheckMinutes, closeOut, na.Vm)));
            int fc = na.CheckMinutes.Min();
            res["K2"].Add((day, ny[i], grids[i], NoiseArea.RunClock(grids[i], fc, closeOut, sTod[fc - 1])));
        }
        return (res, notEval);
    }

    /// <summary>Position → LtTrade (1 MNQ): Fill zum Open ± Slippage, Ausstieg zum Open der Ausstiegsminute ∓ Slippage, offener Verlust aus vollständig gehaltenen Kerzen.</summary>
    public static LtTrade? NaTrade(int id, string day, string session, TradingBot.Domain.Models.Candle?[] g, NoiseArea.NaPosition p, decimal tick, decimal pv, decimal fee, int slip, string kind)
    {
        if (g[p.EntryMinute] is not { } eb) return null;
        int x = p.ExitMinute; string reason = p.ExitReason;
        while (x < NoiseArea.Minutes && g[x] is null) x++;
        decimal dir = p.Long ? 1m : -1m, s = slip * tick;
        decimal entry = eb.Open + dir * s;
        decimal exitRaw; DateTimeOffset exitAt;
        if (x < NoiseArea.Minutes) { exitRaw = g[x]!.Open; exitAt = g[x]!.OpenTime; }
        else
        {
            var last = Enumerable.Range(p.EntryMinute, NoiseArea.Minutes - p.EntryMinute).Select(m => g[m]).Last(b => b is not null)!;
            exitRaw = last.Close; exitAt = last.CloseTime; reason += " (letzte Kerze)"; x = NoiseArea.Minutes;
        }
        decimal exit = exitRaw - dir * s;
        decimal mae = 0m;
        for (int m = p.EntryMinute; m < x; m++) if (g[m] is { } b) mae = Math.Max(mae, p.Long ? entry - b.Low : b.High - entry);
        decimal fees = 2m * fee, net = Math.Round(dir * (exit - entry) * pv - fees, 2);
        return new LtTrade(id, day, session, eb.OpenTime, exitAt, p.Long, entry, p.StopLine, null, exit, reason, net, fees, p.DeclaredRiskPoints, mae, mae, mae, false, kind,
            p.DeclaredRiskPoints);
    }

    private static NaStat NaStatOf(string variant, int slip, List<LtTrade> l, int evalDays, int notEval, HashSet<string> v1Days, string testFrom, int topOut)
    {
        var byDay = l.GroupBy(t => t.Day).Select(g => (Day: g.Key, Net: g.Sum(t => t.Net1))).OrderByDescending(x => x.Net).ThenBy(x => x.Day).ToList();
        decimal net = l.Sum(t => t.Net1);
        decimal cum = 0, peak = 0, dd = 0;
        foreach (var t in l.OrderBy(t => t.EntryUtc)) { cum += t.Net1; peak = Math.Max(peak, cum); dd = Math.Max(dd, peak - cum); }
        var months = l.GroupBy(t => t.Day[..7]).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Sum(t => t.Net1));
        var nonV1 = l.Where(t => !v1Days.Contains(t.Day)).ToList();
        return new NaStat(variant, slip, l.Count, byDay.Count, evalDays, notEval, net, l.Count > 0 ? Math.Round(net / l.Count, 2) : 0m,
            l.Count > 0 ? Math.Round(100m * l.Count(t => t.Net1 > 0) / l.Count, 1) : 0m, nonV1.Sum(t => t.Net1), nonV1.Select(t => t.Day).Distinct().Count(),
            net - byDay.Take(topOut).Sum(x => x.Net), byDay.Take(topOut).Select(x => new E30DayCount(x.Day, (int)Math.Round(x.Net))).ToList(),
            l.Where(t => string.CompareOrdinal(t.Day, testFrom) < 0).Sum(t => t.Net1), l.Where(t => string.CompareOrdinal(t.Day, testFrom) >= 0).Sum(t => t.Net1),
            Math.Round(dd, 2), months, months.Count(kv => kv.Value > 0));
    }

    private E60Run RunNaCore(CancellationToken ct)
    {
        var na = LoadNaConfig();
        var e60 = LoadE60Config();
        var src = GetE30(e60.SourceRun) ?? throw new InvalidOperationException($"Gespeicherter Lauf {e60.SourceRun} fehlt.");
        decimal tick = src.TickSize, pv = src.PointValue, fee = src.Config.FeePerSideUsd;
        var (pos, notEval) = NaPositions(na);
        var stage1 = new List<NaStat>();
        var naCands = new Dictionary<int, Dictionary<string, List<LtTrade>>>();
        foreach (var slip in na.SlipTicks)
        {
            var srcC = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(E30Dir, e60.SourceRun, $"cands.{slip}.json")), Json)!;
            var v1Days = srcC["V1"].Select(t => t.Day).ToHashSet();
            foreach (var (variant, list) in pos)
            {
                int id = variant == "NA" ? 700000 : variant == "K1" ? 800000 : 900000;
                var trades = new List<LtTrade>();
                foreach (var (day, s, g, ps) in list)
                    foreach (var p in ps)
                        if (NaTrade(id++, day, s.W.Key, g, p, tick, pv, fee, slip, variant == "NA" ? NaKind : variant) is { } t) trades.Add(t);
                stage1.Add(NaStatOf(variant, slip, trades, list.Count, notEval, v1Days, na.TestFrom, na.TopDaysOut));
                if (variant == "NA") naCands[slip] = new() { [NaKind] = trades };
            }
        }
        NaStat S(string v, int slip) => stage1.First(x => x.Variant == v && x.Slip == slip);
        var gateItems = new List<L21Check>();
        foreach (var slip in na.SlipTicks)
        {
            var a = S("NA", slip);
            gateItems.Add(new($"Netto je Signal > 0 ({slip} Tick)", "> 0", $"{a.NetPerSignal:0.00} USD", a.NetPerSignal > 0));
            gateItems.Add(new($"Netto > K1 Volatilitäts-Kontrolle ({slip} Tick)", $"> {S("K1", slip).Net:0}", $"{a.Net:0}", a.Net > S("K1", slip).Net));
            gateItems.Add(new($"Netto > K2 Uhrzeit-Kontrolle ({slip} Tick)", $"> {S("K2", slip).Net:0}", $"{a.Net:0}", a.Net > S("K2", slip).Net));
            gateItems.Add(new($"Netto ohne die {na.TopDaysOut} besten Tage > 0 ({slip} Tick)", "> 0", $"{a.NetWithoutTop:0}", a.NetWithoutTop > 0));
            gateItems.Add(new($"Beide Zeitblöcke > 0 ({slip} Tick)", "vor / ab " + na.TestFrom, $"{a.NetBefore:0} / {a.NetFrom:0}", a.NetBefore > 0 && a.NetFrom > 0));
        }
        bool gate1 = gateItems.All(x => x.Ok);

        // ---------------- Stufe 2: gemeinsames Konto (E60 mit Zusatzmodellen), immer gerechnet, aber nur bei bestandenem Gate verwertbar
        var models = na.AccountModels.Select(m => new E60Model(m.Key, (m.Base == "A-R0" ? "NY-POC" : "NY-POC + Eröffnungs-Pullback") + " + Rauschband · 3 MNQ fest",
            m.Key.Replace('-', '/'), m.Kinds, "R0", 3, 0m, true)).ToList();
        var study = new Dictionary<string, object> { ["kind"] = "NA", ["config"] = na, ["stage1"] = stage1, ["gate1"] = gateItems, ["gate1Passed"] = gate1 };
        var run = RunE60Core((models, naCands, study), ct);

        // Paarvergleich gegen die stärkere Referenz und gegen die eigene Basis
        var pairs = new List<NaPair>(); var blocks = new List<NaBlock>(); var without = new List<NaWithout>();
        foreach (var m in na.AccountModels)
            foreach (var refKey in new[] { na.Reference, m.Base }.Distinct())
                foreach (var slip in na.SlipTicks)
                    foreach (var view in E60Views)
                        foreach (var h in new[] { 14, 30, 60 })
                        {
                            string hk = h.ToString(Inv);
                            var a = run.Accounts[$"{refKey}|{slip}"].ToDictionary(x => x.Start);
                            var l = run.Accounts[$"{m.Key}|{slip}"].Where(x => view == "alle" || x.Fair60).ToList();
                            var add = l.Where(x => x.Status[hk] == SPassed && a[x.Start].Status[hk] != SPassed).ToList();
                            var lost = l.Where(x => x.Status[hk] != SPassed && a[x.Start].Status[hk] == SPassed).ToList();
                            var top = Count(add.Select(x => x.DecisiveDay));
                            pairs.Add(new NaPair(m.Key + " vs " + refKey, slip, view, h, l.Count(x => a[x.Start].Status[hk] == SPassed), l.Count(x => x.Status[hk] == SPassed),
                                l.Count(x => a[x.Start].Status[hk] == SLost), l.Count(x => x.Status[hk] == SLost), l.Count(x => a[x.Start].Status[hk] == SBlocked),
                                l.Count(x => x.Status[hk] == SBlocked), add.Count, lost.Count, top.Count, top.Take(5).ToList(), add.Select(x => x.Start).ToList(),
                                lost.Select(x => x.Start).ToList()));
                        }
        foreach (var m in na.AccountModels)
            foreach (var slip in na.SlipTicks)
                foreach (var (blk, f) in new (string, Func<string, bool>)[] { ($"Starts vor {na.TestFrom}", d => string.CompareOrdinal(d, na.TestFrom) < 0), ($"Starts ab {na.TestFrom}", d => string.CompareOrdinal(d, na.TestFrom) >= 0) })
                {
                    var a = run.Accounts[$"{na.Reference}|{slip}"].Where(x => f(x.Start)).ToList();
                    var l = run.Accounts[$"{m.Key}|{slip}"].Where(x => f(x.Start)).ToList();
                    blocks.Add(new NaBlock(m.Key, slip, blk, l.Count, a.Count(x => x.Status["60"] == SPassed), l.Count(x => x.Status["60"] == SPassed), a.Count(x => x.Status["60"] == SLost),
                        l.Count(x => x.Status["60"] == SLost), a.Count(x => x.Status["60"] == SBlocked), l.Count(x => x.Status["60"] == SBlocked)));
                }

        // Gegenrechnung ohne die (bis zu 2) entscheidenden Tage der Zusatzpässe: NA-Kandidaten dieser Tage entfernt, Konten neu gerechnet
        var cf = run.Config; var profile = run.Profile;
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var gapDays = src.Config.DataGaps.Select(g => g.Day).Distinct().ToList();
        var ctx = new E60Ctx(profile, days, L21Starts(days, 30, gapDays), L21Starts(days, cf.Horizon, gapDays).ToHashSet(), gapDays.Select(D).ToList(), D(days[^1]),
            2m * fee + 2m * src.Config.PlannedSlipTicks * tick * pv, pv, tick, src.Config.MaxContracts, cf);
        foreach (var m in na.AccountModels)
            foreach (var slip in na.SlipTicks)
            {
                var pr = pairs.First(p => p.Model == m.Key + " vs " + na.Reference && p.Slip == slip && p.View == "alle" && p.H == 60);
                var rm = pr.TopDays.Take(2).Select(x => x.Day).ToList();
                var c = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(E60Dir, run.RunId, $"cands.{slip}.json")), Json)!;
                c[NaKind] = c[NaKind].Where(t => !rm.Contains(t.Day)).ToList();
                var accs = E60Accounts(run.Models.First(x => x.Key == m.Key), c, slip, ctx);
                var refA = run.Accounts[$"{na.Reference}|{slip}"].ToDictionary(x => x.Start);
                without.Add(new NaWithout(m.Key, slip, rm, accs.Count(x => x.Status["60"] == SPassed), accs.Count(x => x.Status["60"] == SLost), accs.Count(x => x.Status["60"] == SBlocked),
                    refA.Values.Count(x => x.Status["60"] == SPassed), accs.Count(x => x.Status["60"] == SPassed && refA[x.Start].Status["60"] != SPassed)));
            }

        // Vorab festgelegte Auswahl (Register Stufe 2)
        var sel = new List<L21Check>();
        foreach (var m in na.AccountModels)
            foreach (var slip in na.SlipTicks)
            {
                var p = pairs.First(x => x.Model == m.Key + " vs " + na.Reference && x.Slip == slip && x.View == "alle" && x.H == 60);
                var pf = pairs.First(x => x.Model == m.Key + " vs " + na.Reference && x.Slip == slip && x.View == "fair60" && x.H == 60);
                sel.Add(new($"{m.Key}: mehr 60-Tage-Pässe als {na.Reference}, nicht mehr verloren/blockiert ({slip} Tick, alle Starts)",
                    $"> {p.PassRef}, ≤ {p.LostRef} verloren, ≤ {p.BlockedRef} blockiert", $"{p.PassNew}, {p.LostNew} verloren, {p.BlockedNew} blockiert",
                    p.PassNew > p.PassRef && p.LostNew <= p.LostRef && p.BlockedNew <= p.BlockedRef));
                sel.Add(new($"{m.Key}: dasselbe auf fair60 ({slip} Tick)", $"> {pf.PassRef}, ≤ {pf.LostRef}, ≤ {pf.BlockedRef}", $"{pf.PassNew}, {pf.LostNew}, {pf.BlockedNew}",
                    pf.PassNew > pf.PassRef && pf.LostNew <= pf.LostRef && pf.BlockedNew <= pf.BlockedRef));
                sel.Add(new($"{m.Key}: Zusatzpässe nicht nur an 1–2 Markttagen ({slip} Tick)", "≥ 3 verschiedene entscheidende Tage", $"{p.DistinctDays} Tage",
                    p.AddPass == 0 || p.DistinctDays >= 3));
            }
        bool accepted = gate1 && na.AccountModels.Any(m => sel.Where(x => x.Name.StartsWith(m.Key + ":", StringComparison.Ordinal)).All(x => x.Ok));
        study["pairs"] = pairs; study["blocks"] = blocks; study["without"] = without; study["selection"] = sel; study["accepted"] = accepted;
        study["decision"] = accepted ? "unverändert weiter beobachten (Kandidat)" : "verwerfen";
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var final = run with { Study = study.ToDictionary(kv => kv.Key, kv => (object)JsonSerializer.SerializeToElement(kv.Value, web)) };
        File.WriteAllText(Path.Combine(E60Dir, run.RunId, "summary.json"), JsonSerializer.Serialize(final, Json));
        return final;
    }
}
