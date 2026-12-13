using System.Globalization;
using TradingBot.Alpha;

namespace TradingBot.AlphaLab;

/// <summary>Auswertungen genau nach den registrierten Regeln (Studies.cs). Keine nachträglichen Schwellen.</summary>
public static class StudyAnalyses
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string E(decimal d) => d.ToString("N2", De);
    private static string E(double d) => d.ToString("N2", De);
    private static bool Dev(string day) => string.CompareOrdinal(day, Studies.TestFrom) < 0;
    private static decimal NetWhere(AlphaResult r, Func<AlphaTradeRow, bool> f) => r.Trades.Where(f).Sum(t => t.Net) * r.Spec.Contracts;
    private static int CountWhere(AlphaResult r, Func<AlphaTradeRow, bool> f) => r.Trades.Count(f);

    public static object Curve(AlphaResult r)
    {
        decimal c = 0m;
        return r.Trades.Select(t => { c += t.Net * r.Spec.Contracts; return new object[] { t.Day, Math.Round(c, 2) }; }).ToList();
    }

    public static double[] Daily(AlphaResult r, IReadOnlyList<string> days)
    {
        var by = r.Trades.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => (double)g.Sum(t => t.Net));
        return days.Select(d => by.GetValueOrDefault(d)).ToArray();
    }

    public static double[] Monthly(AlphaResult r, IReadOnlyList<string> months)
    {
        var by = r.Trades.GroupBy(t => t.Day[..7]).ToDictionary(g => g.Key, g => (double)g.Sum(t => t.Net));
        return months.Select(m => by.GetValueOrDefault(m)).ToArray();
    }

    // =====================================================================================================================  ALPHA-001
    public static StudyAnalysis Alpha001(StudyContext ctx)
    {
        var res = ctx.Results;
        AlphaResult Get(string group, string cell) => res.First(x => x.Arm.Group == group && x.Arm.Cell == cell).Res;
        var table = new List<object>();
        foreach (var (arm, r) in res)
        {
            var p = arm.Group.Split('|'); var c = arm.Cell.Split('|');
            table.Add(new
            {
                family = p[0], familyName = AlphaSignals.FamilyName(p[0]), session = p[1], direction = c[0], slip = int.Parse(c[1]), hash = r.Hash, label = r.Label,
                trades = r.Stats.Trades, net = r.Stats.Net, pf = r.Stats.ProfitFactor, winRate = r.Stats.WinRate, expectancy = r.Stats.Expectancy, maxDd = r.Stats.MaxDrawdown,
                avgR = r.Stats.AvgRMultiple, noBest5 = r.Robust.NetNoBest5, noBestDay = r.Robust.NetNoBestDay, devNet = NetWhere(r, t => Dev(t.Day)),
                testNet = NetWhere(r, t => !Dev(t.Day)), devTrades = CountWhere(r, t => Dev(t.Day)), testTrades = CountWhere(r, t => !Dev(t.Day)),
                posMonths = r.Robust.PositiveMonths, months = r.Robust.Months,
            });
        }
        var groups = res.Select(x => x.Arm.Group).Distinct().ToList();
        var pRaw = new List<double?>(); var tests = new List<Dictionary<string, object?>>();
        foreach (var g in groups)
        {
            var b = Get(g, "both|1");
            var lg = b.Trades.Where(t => t.Long).Select(t => (double)t.Net).ToList();
            var sh = b.Trades.Where(t => !t.Long).Select(t => (double)t.Net).ToList();
            var p = AlphaStatsTests.PermutationP(lg, sh, 10000, 1);
            pRaw.Add(p);
            tests.Add(new Dictionary<string, object?>
            {
                ["group"] = g, ["longN"] = lg.Count, ["longMean"] = lg.Count > 0 ? Math.Round(lg.Average(), 2) : null, ["shortN"] = sh.Count,
                ["shortMean"] = sh.Count > 0 ? Math.Round(sh.Average(), 2) : null, ["p"] = p is null ? null : Math.Round(p.Value, 4),
            });
        }
        var holm = AlphaStatsTests.Holm(pRaw);
        for (int i = 0; i < tests.Count; i++) tests[i]["pHolm"] = holm[i] is null ? null : Math.Round(holm[i]!.Value, 4);

        var cands = new List<StudyCandidate>(); var checks = new List<object>();
        for (int gi = 0; gi < groups.Count; gi++)
        {
            var g = groups[gi]; var both = Get(g, "both|1");
            foreach (var d in new[] { "long", "short" })
            {
                var r1 = Get(g, $"{d}|1"); var r2 = Get(g, $"{d}|2");
                var crit = new (string, bool)[]
                {
                    ("≥ 30 Trades", r1.Stats.Trades >= 30), ("Netto > 0 (1 Tick)", r1.Stats.Net > 0), ("Netto > 0 (2 Ticks)", r2.Stats.Net > 0),
                    ("PF ≥ 1,30", (r1.Stats.ProfitFactor ?? 0) >= 1.30m), ("ohne beste 5 > 0", r1.Robust.NetNoBest5 > 0),
                    ("beide Hälften > 0", NetWhere(r1, t => Dev(t.Day)) > 0 && NetWhere(r1, t => !Dev(t.Day)) > 0),
                    ("besser als beidseitig", r1.Stats.Net > both.Stats.Net), ("Holm-p < 0,05", holm[gi] is { } hp && hp < 0.05),
                };
                bool ok = crit.All(c => c.Item2);
                checks.Add(new { group = g, direction = d, hash = r1.Hash, label = r1.Label, passed = ok, criteria = crit.Select(c => new { name = c.Item1, ok = c.Item2 }).ToList() });
                if (ok) cands.Add(new StudyCandidate(r1.Hash, r1.Label, g, "alle registrierten Kriterien erfüllt"));
            }
        }
        var curves = new Dictionary<string, object>();
        foreach (var f in Studies.Families)
            curves[f] = new { both = Curve(Get($"{f}|both", "both|1")), @long = Curve(Get($"{f}|both", "long|1")), @short = Curve(Get($"{f}|both", "short|1")) };

        var sum = new List<string>();
        foreach (var f in Studies.Families)
        {
            AlphaResult B(string d) => Get($"{f}|both", $"{d}|1");
            sum.Add($"{AlphaSignals.FamilyName(f)} (beide Sessions, 1 Tick): beidseitig {B("both").Stats.Trades} Trades / {E(B("both").Stats.Net)} USD · nur Long " +
                    $"{B("long").Stats.Trades} / {E(B("long").Stats.Net)} · nur Short {B("short").Stats.Trades} / {E(B("short").Stats.Net)}.");
        }
        int sig = holm.Count(h => h is < 0.05);
        sum.Add($"Long-/Short-Differenz signifikant (Holm, p < 0,05) in {sig} von {groups.Count} Familie×Session-Tests.");
        string verdict = cands.Count == 0
            ? "Kein richtungsspezifischer Forschungskandidat nach den registrierten Kriterien."
            : $"{cands.Count} richtungsspezifische(r) Forschungskandidat(en): " + string.Join("; ", cands.Select(c => c.Label));
        return new StudyAnalysis(verdict, sum, new Dictionary<string, object> { ["table"] = table, ["tests"] = tests, ["checks"] = checks, ["curves"] = curves }, cands);
    }

    // =====================================================================================================================  ALPHA-002
    private sealed record Cell(string StopKind, decimal StopVal, string TgtKind, decimal TgtVal, AlphaResult R, decimal DevNet, int DevN, decimal TestNet, int TestN);

    public static StudyAnalysis Alpha002(StudyContext ctx)
    {
        var days = ctx.Runner.Data.Days;
        var months = days.Select(d => d[..7]).Distinct().OrderBy(x => x).ToList();
        var pboMonths = months.Skip(Math.Max(0, months.Count - 10)).ToList();
        var groups = ctx.Results.Select(x => x.Arm.Group).Distinct().ToList();
        var groupOut = new List<object>(); var heat = new Dictionary<string, object>(); var cands = new List<StudyCandidate>(); var summary = new List<string>();
        int stableGroups = 0;
        foreach (var g in groups)
        {
            var cells = ctx.Results.Where(x => x.Arm.Group == g).Select(x =>
            {
                var c = x.Arm.Cell.Split('|'); var s = c[0].Split(':'); var t = c[1].Split(':');
                return new Cell(s[0], decimal.Parse(s[1], CultureInfo.InvariantCulture), t[0], decimal.Parse(t[1], CultureInfo.InvariantCulture), x.Res,
                    NetWhere(x.Res, r => Dev(r.Day)), CountWhere(x.Res, r => Dev(r.Day)), NetWhere(x.Res, r => !Dev(r.Day)), CountWhere(x.Res, r => !Dev(r.Day)));
            }).ToList();
            Cell? At(string sk, decimal sv, string tk, decimal tv) => cells.FirstOrDefault(c => c.StopKind == sk && c.StopVal == sv && c.TgtKind == tk && c.TgtVal == tv);
            var baseline = At("structural", 0, "r", 2m)!;

            // Teilflächen und Nachbarschaften
            var subs = new (string Name, string Sk, decimal[] Sv, string Tk, decimal[] Tv)[]
            {
                ("Fester Stop × R-Ziel", "fixed", Studies.FixedStops, "r", Studies.RTargets),
                ("Fester Stop × festes Ziel", "fixed", Studies.FixedStops, "fixed", Studies.FixedTargets),
                ("ATR-Stop × R-Ziel", "atr", Studies.AtrStops, "r", Studies.RTargets),
                ("Strukturstop × R-Ziel", "structural", new[] { 0m }, "r", Studies.RTargets),
            };
            Cell? best = null; decimal bestScore = decimal.MinValue; string? bestSub = null;
            var gHeat = new Dictionary<string, object>();
            foreach (var sub in subs)
            {
                var grid = new List<object>();
                for (int i = 0; i < sub.Sv.Length; i++)
                    for (int j = 0; j < sub.Tv.Length; j++)
                    {
                        var c = At(sub.Sk, sub.Sv[i], sub.Tk, sub.Tv[j]); if (c is null) continue;
                        var nb = new List<Cell>();
                        for (int di = -1; di <= 1; di++) for (int dj = -1; dj <= 1; dj++)
                            if (i + di >= 0 && i + di < sub.Sv.Length && j + dj >= 0 && j + dj < sub.Tv.Length && At(sub.Sk, sub.Sv[i + di], sub.Tk, sub.Tv[j + dj]) is { } n) nb.Add(n);
                        bool eligible = nb.All(n => n.DevN >= 20 && n.DevNet > 0);
                        var sorted = nb.Select(n => n.DevNet).OrderBy(x => x).ToList();
                        decimal med = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2m;
                        if (eligible && med > bestScore) { bestScore = med; best = c; bestSub = sub.Name; }
                        int stops = c.R.Trades.Count(t => t.ExitReason == "StopLoss");
                        grid.Add(new
                        {
                            s = sub.Sv[i], t = sub.Tv[j], net = c.R.Stats.Net, dev = c.DevNet, test = c.TestNet, n = c.R.Stats.Trades, pf = c.R.Stats.ProfitFactor,
                            stopShare = c.R.Stats.Trades > 0 ? Math.Round(100m * stops / c.R.Stats.Trades, 1) : 0m, eligible, hash = c.R.Hash,
                        });
                    }
                gHeat[sub.Name] = new { stopKind = sub.Sk, stops = sub.Sv, targetKind = sub.Tk, targets = sub.Tv, cells = grid };
            }
            heat[g] = gHeat;

            // Familie: PBO, Reality Check, DSR über ALLE Zellen der Gruppe
            var perfM = cells.Select(c => Monthly(c.R, pboMonths)).ToArray();
            var pbo = AlphaStatsTests.Pbo(perfM);
            var dailyAll = cells.Select(c => Daily(c.R, days)).ToArray();
            var rc = AlphaStatsTests.RealityCheck(dailyAll, 2000, 5, 7);
            var srs = dailyAll.Select(d => { double m = d.Average(); double sd = Math.Sqrt(d.Sum(x => (x - m) * (x - m)) / Math.Max(1, d.Length - 1)); return sd > 0 ? m / sd : 0; }).ToArray();
            int bi = Array.IndexOf(srs, srs.Max());
            double srVar = srs.Length > 1 ? srs.Sum(x => Math.Pow(x - srs.Average(), 2)) / (srs.Length - 1) : 0;
            var dsr = AlphaStatsTests.DeflatedSharpe(dailyAll[bi], cells.Count, srVar);

            // Kennzahlen der Ausgangslage (struktureller Stop / 2R)
            var bt = baseline.R.Trades;
            decimal pv = ctx.Runner.Instrument.PointValue;
            double stopOut = bt.Count > 0 ? 100.0 * bt.Count(t => t.ExitReason == "StopLoss") / bt.Count : 0;
            double mfeR = bt.Count > 0 ? (double)bt.Average(t => t.RPoints > 0 ? t.Mfe / t.RPoints : 0) : 0;
            double realR = bt.Count > 0 ? (double)bt.Average(t => t.RPoints > 0 ? t.Net / (t.RPoints * pv) : 0) : 0;
            var winMae = bt.Where(t => t.Net > 0 && t.RPoints > 0).Select(t => (double)(t.Mae / t.RPoints)).OrderBy(x => x).ToList();
            double? P(List<double> l, double q) => l.Count == 0 ? null : l[(int)Math.Min(l.Count - 1, Math.Floor(q * l.Count))];
            var rStruct = bt.Select(t => (double)t.RPoints).OrderBy(x => x).ToList();

            object? sel = null; bool candidate = false; string why = "keine stabile Region nach der registrierten Regel";
            if (best is not null)
            {
                stableGroups++;
                var s2 = ctx.RunExtra(best.R.Spec with { SlipTicks = 2 });
                var s3 = ctx.RunExtra(best.R.Spec with { SlipTicks = 3 });
                var f15 = ctx.RunExtra(best.R.Spec with { FeePerSide = best.R.Spec.FeePerSide * 1.5m });
                var crit = new (string, bool)[]
                {
                    ("Prüfhälfte Netto > 0", best.TestNet > 0), ("Prüfhälfte > Strukturstop/2R", best.TestNet > baseline.TestNet),
                    ("Netto > 0 bei 2 Ticks", s2.Stats.Net > 0), ("Netto > 0 bei +50 % Gebühr", f15.Stats.Net > 0), ("PBO < 0,5", pbo is { } pb && pb.Pbo < 0.5),
                };
                candidate = crit.All(c => c.Item2);
                bool robustStat = candidate && rc is < 0.05;
                why = candidate ? (robustStat ? "Forschungskandidat, Reality Check p < 0,05" : "Forschungskandidat (Reality Check nicht signifikant)")
                    : "verworfen: " + string.Join(", ", crit.Where(c => !c.Item2).Select(c => c.Item1));
                sel = new
                {
                    sub = bestSub, hash = best.R.Hash, label = best.R.Label, stop = best.R.Spec.Stop.Label, target = best.R.Spec.Target.Label, neighborhoodMedianDev = bestScore,
                    trades = best.R.Stats.Trades, net = best.R.Stats.Net, pf = best.R.Stats.ProfitFactor, dev = best.DevNet, test = best.TestNet, devN = best.DevN, testN = best.TestN,
                    slip2 = s2.Stats.Net, slip3 = s3.Stats.Net, fee150 = f15.Stats.Net, noBest5 = best.R.Robust.NetNoBest5, maxDd = best.R.Stats.MaxDrawdown,
                    criteria = crit.Select(c => new { name = c.Item1, ok = c.Item2 }).ToList(), candidate, statisticallyRobust = robustStat,
                };
                if (candidate) cands.Add(new StudyCandidate(best.R.Hash, best.R.Label, g, why));
            }
            var topFull = cells.OrderByDescending(c => c.R.Stats.Net).First();
            groupOut.Add(new
            {
                group = g, family = g.Split('|')[0], direction = g.Split('|')[1], cells = cells.Count,
                baseline = new { hash = baseline.R.Hash, trades = baseline.R.Stats.Trades, net = baseline.R.Stats.Net, pf = baseline.R.Stats.ProfitFactor, dev = baseline.DevNet, test = baseline.TestNet },
                stopOutPct = Math.Round(stopOut, 1), avgMfeR = Math.Round(mfeR, 2), avgRealizedR = Math.Round(realR, 2), giveBackR = Math.Round(mfeR - realR, 2),
                winnerMaeP50R = P(winMae, 0.5) is { } a ? Math.Round(a, 2) : (double?)null, winnerMaeP90R = P(winMae, 0.9) is { } b ? Math.Round(b, 2) : (double?)null,
                structStopPointsP50 = P(rStruct, 0.5), structStopPointsP90 = P(rStruct, 0.9),
                positiveCellsPct = Math.Round(100.0 * cells.Count(c => c.R.Stats.Net > 0) / cells.Count, 1),
                bestFull = new { label = topFull.R.Label, net = topFull.R.Stats.Net, test = topFull.TestNet, hash = topFull.R.Hash },
                pbo = pbo?.Pbo, pboSplits = pbo?.Splits, realityCheckP = rc, deflatedSharpe = dsr, selected = sel, verdict = why,
            });
            summary.Add($"{g}: Ausgangslage Strukturstop/2R {baseline.R.Stats.Trades} Trades / {E(baseline.R.Stats.Net)} USD (Prüfhälfte {E(baseline.TestNet)}); " +
                        $"{Math.Round(100.0 * cells.Count(c => c.R.Stats.Net > 0) / cells.Count)} % der 600 Zellen positiv; PBO {(pbo is { } pp ? pp.Pbo.ToString("0.00", De) : "–")}, " +
                        $"Reality Check p {(rc is { } rr ? rr.ToString("0.000", De) : "–")} → {why}.");
        }
        string verdict = cands.Count == 0
            ? $"Keine Stop-/Ziel-Variante besteht die registrierten Kriterien ({stableGroups} von {groups.Count} Gruppen mit stabiler Trainingsregion)."
            : $"{cands.Count} Forschungskandidat(en): " + string.Join("; ", cands.Select(c => $"{c.Group}: {c.Label}"));
        return new StudyAnalysis(verdict, summary, new Dictionary<string, object> { ["groups"] = groupOut, ["heat"] = heat }, cands);
    }

    // =====================================================================================================================  ALPHA-003
    private static int? MedianInt(IEnumerable<int> v) { var l = v.OrderBy(x => x).ToList(); return l.Count == 0 ? null : l[(l.Count - 1) / 2]; }
    private static int Score(IEnumerable<AlphaAccount> acc, string h = "60") { var l = acc.ToList(); return l.Count(a => a.Status[h] == AlphaLucid.SPassed) - l.Count(a => a.Status[h] == AlphaLucid.SLost); }

    public static StudyAnalysis Alpha003(StudyContext ctx)
    {
        var res = ctx.Results;
        var summary = new List<string>(); var cands = new List<StudyCandidate>(); var groupsOut = new List<object>(); var table = new List<object>();
        // Vorbedingung: 1-MNQ-Erwartungswert (Backtest ohne Kontoregeln, Größe 1 – unabhängig von Konto/Größe)
        var pre = new Dictionary<string, bool>();
        foreach (var f in new[] { "v1", "br0" })
        {
            decimal n1 = res.First(x => x.Arm.Group.StartsWith(f + "|") && x.Arm.Cell == "R0:1|1").Res.Stats.Net;
            decimal n2 = res.First(x => x.Arm.Group.StartsWith(f + "|") && x.Arm.Cell == "R0:1|2").Res.Stats.Net;
            pre[f] = n1 > 0 && n2 > 0;
            summary.Add($"Vorbedingung {AlphaSignals.FamilyName(f)}: 1 MNQ Netto {E(n1)} USD (1 Tick) / {E(n2)} USD (2 Ticks) → {(pre[f] ? "erfüllt" : "NICHT erfüllt")}");
        }
        foreach (var (arm, r) in res)
        {
            var L = r.Lucid!; var fair = L.Accounts.Where(a => a.Fair60).ToList();
            var c = arm.Cell.Split('|');
            var paid = L.Accounts.Where(a => a.Funded == "erste Auszahlung erreicht").ToList();
            table.Add(new
            {
                group = arm.Group, size = c[0], slip = int.Parse(c[1]), hash = r.Hash, label = r.Label, net1 = r.Stats.Net,
                fair = fair.Count, pass30 = L.Counts["fair60"]["30"].Passed, lost30 = L.Counts["fair60"]["30"].Lost,
                pass60 = L.Counts["fair60"]["60"].Passed, lost60 = L.Counts["fair60"]["60"].Lost, blocked60 = L.Counts["fair60"]["60"].Blocked, open60 = L.Counts["fair60"]["60"].Open,
                score = Score(fair), allPass60 = L.Counts["alle"]["60"].Passed, allLost60 = L.Counts["alle"]["60"].Lost, allN = L.Counts["alle"]["60"].N,
                noPass60 = L.Counts["nicht überlappend"]["60"].Passed, noLost60 = L.Counts["nicht überlappend"]["60"].Lost, noN = L.Counts["nicht überlappend"]["60"].N,
                medPassCal = MedianInt(fair.Where(a => a.PassCal is not null && a.PassCal <= 60).Select(a => a.PassCal!.Value)),
                fundedObs = L.FundedObservable, fundedPay = L.FundedPayout, fundedLost = L.FundedLostBefore, fundedUnd = L.FundedUndecided,
                payoutTraderAvg = paid.Count == 0 ? 0m : Math.Round(paid.Average(a => a.PayoutTrader60), 2),
            });
        }
        foreach (var g in res.Select(x => x.Arm.Group).Distinct())
        {
            var fam = g.Split('|')[0];
            var arms = res.Where(x => x.Arm.Group == g).ToList();
            AlphaResult A(string size, int slip) => arms.First(x => x.Arm.Cell == $"{size}|{slip}").Res;
            var sizes = Studies.SizeContracts.Select(c => $"R0:{c}").Concat(Studies.SizeBudgets.Select(b => $"R1:{b}")).ToList();
            List<AlphaAccount> Fair(AlphaResult r) => r.Lucid!.Accounts.Where(a => a.Fair60).ToList();
            var refR = A("R0:3", 1); int refScore = Score(Fair(refR));
            if (!pre[fam]) { groupsOut.Add(new { group = g, chosen = (string?)null, why = "Vorbedingung nicht erfüllt" }); continue; }
            // Gleichstand: weniger verlorene Konten bis Tag 60, dann kleinere Stufe (R0 nach Kontrakten, R1 nach Budget; R0 vor R1)
            var best = sizes.Select((sz, i) => (sz, i, sc: Score(Fair(A(sz, 1))), lost: A(sz, 1).Lucid!.Counts["fair60"]["60"].Lost))
                .OrderByDescending(x => x.sc).ThenBy(x => x.lost).ThenBy(x => x.i).Select(x => (x.sz, x.sc)).First();
            var bR = A(best.sz, 1); var bR2 = A(best.sz, 2); var ref2 = A("R0:3", 2);
            var fairStarts = Fair(refR).Select(a => a.Start).OrderBy(x => x, StringComparer.Ordinal).ToList();
            string mid = fairStarts[fairStarts.Count / 2];
            int H(AlphaResult r, bool first) => Score(Fair(r).Where(a => first ? string.CompareOrdinal(a.Start, mid) < 0 : string.CompareOrdinal(a.Start, mid) >= 0));
            int NoOv(AlphaResult r) { var c = r.Lucid!.Counts["nicht überlappend"]["60"]; return c.Passed - c.Lost; }
            var ladder = sizes.Where(sz => sz[..2] == best.sz[..2]).ToList(); int bi = ladder.IndexOf(best.sz);
            var neigh = new[] { bi - 1, bi + 1 }.Where(i => i >= 0 && i < ladder.Count).Select(i => ladder[i]).ToList();
            var checks = new List<(string Name, bool Ok, string Detail)>
            {
                ("besser als Referenz (1 Tick)", best.sc > refScore, $"{best.sc} vs. {refScore}"),
                ("besser als Referenz (2 Ticks)", Score(Fair(bR2)) > Score(Fair(ref2)), $"{Score(Fair(bR2))} vs. {Score(Fair(ref2))}"),
                ("nicht überlappend nicht schlechter", NoOv(bR) >= NoOv(refR), $"{NoOv(bR)} vs. {NoOv(refR)}"),
                ("1. Hälfte nicht schlechter", H(bR, true) >= H(refR, true), $"{H(bR, true)} vs. {H(refR, true)}"),
                ("2. Hälfte nicht schlechter", H(bR, false) >= H(refR, false), $"{H(bR, false)} vs. {H(refR, false)}"),
                ("Nachbargrößen nicht schlechter als Referenz", neigh.All(n => Score(Fair(A(n, 1))) >= refScore), string.Join(", ", neigh.Select(n => $"{n}: {Score(Fair(A(n, 1)))}"))),
            };
            bool ok = checks.All(c => c.Ok) && best.sz != "R0:3";
            if (ok) cands.Add(new StudyCandidate(bR.Hash, bR.Label, g, string.Join("; ", checks.Select(c => $"{c.Name} {c.Detail}"))));
            groupsOut.Add(new
            {
                group = g, family = fam, product = g.Split('|')[1], chosen = best.sz, chosenLabel = bR.Label, chosenScore = best.sc, refScore, candidate = ok,
                checks = checks.Select(c => new { name = c.Name, ok = c.Ok, detail = c.Detail }).ToList(),
                ladder = sizes.Select(sz => new { size = sz, score1 = Score(Fair(A(sz, 1))), score2 = Score(Fair(A(sz, 2))), pass60 = A(sz, 1).Lucid!.Counts["fair60"]["60"].Passed,
                    lost60 = A(sz, 1).Lucid!.Counts["fair60"]["60"].Lost, pay = A(sz, 1).Lucid!.FundedPayout, fObs = A(sz, 1).Lucid!.FundedObservable }).ToList(),
            });
            summary.Add($"{g}: gewählt {bR.Label} ({best.sc} bestanden−verloren bis Tag 60, fair60) vs. Referenz 3 MNQ {refScore} → {(ok ? "Forschungskandidat" : best.sz == "R0:3" ? "Referenz selbst am besten" : "verworfen: " + string.Join(", ", checks.Where(c => !c.Ok).Select(c => c.Name)))}");
        }
        string verdict = cands.Count == 0 ? "Keine Positionsgröße besteht die registrierten Kriterien gegenüber 3 MNQ fest."
            : $"{cands.Count} Forschungskandidat(en): " + string.Join("; ", cands.Select(c => $"{c.Group}: {c.Label}"));
        return new StudyAnalysis(verdict, summary, new Dictionary<string, object> { ["groups"] = groupsOut, ["table"] = table }, cands);
    }
}
