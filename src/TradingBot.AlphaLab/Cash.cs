using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Alpha;
using static TradingBot.Alpha.AlphaCash;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.AlphaLab;

/// <summary>
/// CLAUDE-CASH-01: Auszahlungskette je Start (Eval-Kauf → bestanden → Funded-Start → qualifizierende Tage → Antrag → Eingang), getrennte Nenner
/// (historische Startfenster / eigenständige Funded-Starts / synthetische MC-Pfade nur verwiesen), Monatsbeträge aus modellierten Eingängen,
/// Abgleich „60 von 60“ (ALPHA-003) gegen 56/61 (mny-20261211-015000). Alle Zahlungen MODELLIERT; keine beobachteten Auszahlungen; keine Kaufempfehlung.
/// </summary>
public static class Cash
{
    private const int ReceiptBusinessDays = AlphaCash.ReceiptBusinessDays, FundedObsDays = AlphaCash.FundedObsDays;
    private static readonly int[] Bins = AlphaCash.Bins;
    private static DateTime AddBusinessDays(DateTime d, int n) => AlphaCash.AddBusinessDays(d, n);
    private static decimal Median(IEnumerable<decimal> xs) => AlphaCash.Median(xs);
    private static decimal? BinReceived(Chain c, DateTime from, int k) => AlphaCash.BinReceived(c, from, k);
    private static decimal? CumReceived(Chain c, DateTime from, int h) => AlphaCash.CumReceived(c, from, h);
    private static List<(string Month, decimal Received)> FullMonths(Chain c, bool fromFunded) => AlphaCash.FullMonths(c, fromFunded);

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static DateTime D(string d) => DateTime.ParseExact(d, "yyyy-MM-dd", Inv);
    private static string S(DateTime d) => d.ToString("yyyy-MM-dd", Inv);
    /// <summary>Ein Konto je Start bis zur Beobachtungsgrenze (wie Referenz-Geldmodell: kein Neukauf, kein Reset).</summary>
    public static List<Chain> Chains(AlphaRunner run, AlphaSpec spec1, string product)
    {
        var spec = spec1 with { Contracts = 3, Lucid = product };
        var cands = run.Candidates(spec).Cands.Select(c => c.Lt).ToList();
        var days = run.Data.Days; var gapDays = run.Data.GapDays; var gaps = gapDays.Select(D).ToList(); var lastD = D(days[^1]);
        var by = AlphaRunner.ByDay(cands);
        decimal planned = 2m * spec.FeePerSide + 2m * run.Instrument.TickSize * run.Instrument.PointValue;
        var cfg = AlphaLucid.Config(run, spec, planned) with { KeepDetail = true };
        var prof = run.Profile(product);
        var fair = AlphaLucid.Starts(days, 60, gapDays).ToHashSet();
        var res = new List<Chain>();
        foreach (var i in AlphaLucid.Starts(days, 30, gapDays))
        {
            var st = D(days[i]);
            var (lim, _) = AlphaLucid.ObsLimit(st, lastD, gaps);
            int end = i; while (end < days.Count && D(days[end]) <= lim) end++;
            var r = LucidTraderEngine.Run(prof, days, by, i, cfg, end);
            string? pass = r.EvalStatus == LucidTraderEngine.Passed ? r.PassDay : null, evLost = r.EvalStatus == LucidTraderEngine.Failed ? r.PassDay : null;
            string? fLost = r.FundedStatus == LucidTraderEngine.Failed ? r.FundedEnd : null, live = r.FundedStatus == LucidTraderEngine.Live ? r.FundedEnd : null;
            var fRows = (r.Days ?? Array.Empty<LtDay>()).Where(d => d.Phase == "Funded").ToList();
            string? fStart = fRows.Count > 0 ? fRows[0].Day : null;
            var pays = r.Payouts.Select(p => new Pay(p.No, p.Day, S(AddBusinessDays(D(p.Day), ReceiptBusinessDays)), p.Gross, p.Trader, p.FundedDay)).ToList();
            // qualifizierende Tage bis zum ersten Antrag (Zähler QualDays der Engine steigt)
            var qual = new List<string>(); int q = 0;
            foreach (var row in fRows)
            {
                if (row.QualDays > q) qual.Add(row.Day);
                q = row.QualDays;
                if (pays.Count > 0 && row.Day == pays[0].Request) break;
            }
            string? hash = fStart is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(";", fRows.Select(x => $"{x.Day}|{x.DayPnl}|{x.Payout}|{x.Balance}")))))[..16];
            // ALPHA-003-Definition: Eval-Lauf bis Tag 90 (bzw. Grenze), Funded-Fenster 60 Kalendertage ab dem Börsentag nach Bestehen, ohne Lücke, vor Datenende; Zählung nach ANTRAG.
            var stop90 = st.AddDays(AlphaLucid.Horizons.Max() - 1) < lim ? st.AddDays(AlphaLucid.Horizons.Max() - 1) : lim;
            bool counted = pass is not null && D(pass) <= stop90;
            bool a3obs = false, a3pay = false;
            if (counted)
            {
                int fs = days.ToList().IndexOf(pass!) + 1;
                var fEnd = fs < days.Count ? D(days[fs]).AddDays(FundedObsDays - 1) : DateTime.MaxValue;
                a3obs = fs < days.Count && fEnd <= lastD && !gaps.Any(g => g > D(pass!) && g <= fEnd);
                a3pay = a3obs && pays.Any(p => D(p.Request) <= fEnd);
            }
            // Referenz-Geldmodell (mny-20261211-015000) „ab Funded, Tag 60“: bekannt, wenn Funded-Start + 59 ≤ Grenze oder vorher verloren; bezahlt = EINGANG ≤ Stichtag.
            bool oldKnown = false, oldPaid = false;
            if (fStart is not null)
            {
                var cut = D(fStart).AddDays(FundedObsDays - 1);
                bool lostBy = fLost is { } fl && D(fl) <= cut;
                oldKnown = lostBy || !(cut > lim || (live is { } lv && D(lv) < cut));
                oldPaid = oldKnown && pays.Any(p => D(p.Receipt) <= cut);
            }
            string endState = evLost is not null ? $"Eval verloren am {evLost}" : fLost is not null ? $"Funded verloren am {fLost}" : live is not null ? $"5. Auszahlung am {live} → Live (nicht simuliert)"
                : pass is null ? $"Eval offen bis {days[Math.Max(i, end - 1)]}" : fStart is null ? $"bestanden am {pass}, Funded ab nächstem Tag (keine Daten mehr)" : $"Funded aktiv bis {days[Math.Max(i, end - 1)]}";
            res.Add(new Chain(days[i], fair.Contains(i), S(lim), pass, pass is null ? null : (D(pass) - st).Days + 1, fStart, qual, pays, evLost, fLost, live, endState, hash,
                counted, a3obs, a3pay, oldKnown, oldPaid, r.Taken.ToList()));
        }
        return res;
    }

    public static int Run(AlphaRunner run, string home, string outDir, JsonSerializerOptions json)
    {
        Directory.CreateDirectory(outDir);
        var days = run.Data.Days; var gapDays = run.Data.GapDays; var lastD = D(days[^1]);
        var fixedSets = new Dictionary<int, HashSet<string>>();
        foreach (var h in Bins.Append(60).Distinct()) fixedSets[h] = AlphaLucid.Starts(days, h, gapDays).Select(i => days[i]).ToHashSet();
        var scen = new List<(string Key, string Text, AlphaSpec Spec, string Product, List<string>? Drop)>
        {
            ("P0-Flex-1T", "B/R0 · Flex 50K · DLL 1.200 · 1 Tick (Referenzregeln)", Studies.Base(run, "br0") with { SlipTicks = 1 }, "Flex", null),
            ("P0-Flex-2T", "B/R0 · Flex 50K · DLL 1.200 · 2 Ticks", Studies.Base(run, "br0") with { SlipTicks = 2 }, "Flex", null),
            ("P0-FlexNoDll-1T", "B/R0 · Flex 50K ohne DLL (Betrag offiziell nicht veröffentlicht) · 1 Tick", Studies.Base(run, "br0") with { SlipTicks = 1 }, "FlexNoDll", null),
            ("P0-FlexNoDll-2T", "B/R0 · Flex 50K ohne DLL · 2 Ticks", Studies.Base(run, "br0") with { SlipTicks = 2 }, "FlexNoDll", null),
            ("P1-Flex-1T", "B/R0 nur Short · Flex 50K · 1 Tick", Studies.Base(run, "br0") with { SlipTicks = 1, Direction = "short" }, "Flex", null),
            ("P1-Flex-2T", "B/R0 nur Short · Flex 50K · 2 Ticks", Studies.Base(run, "br0") with { SlipTicks = 2, Direction = "short" }, "Flex", null),
            ("P0-Flex-1T-drop_three", "B/R0 · Flex · 1 Tick · ohne 25.06./31.07./20.10.", Studies.Base(run, "br0") with { SlipTicks = 1, ExcludeDays = new() { "2026-06-25", "2026-07-31", "2026-10-20" } }, "Flex", null),
        };
        var outScen = new List<object>(); var chainsAll = new Dictionary<string, List<Chain>>();
        foreach (var (key, text, spec, prod, _) in scen)
        {
            var ch = Chains(run, spec, prod); chainsAll[key] = ch;
            // --- (1) „60 von 60“-Kette (ALPHA-003-Definition) und Abgleich mit dem Referenz-Geldmodell
            var a3 = ch.Where(c => c.A003Observable).ToList();
            var firstReq = a3.Where(c => c.A003Payout).GroupBy(c => c.Payouts[0].Request).OrderBy(g => g.Key).Select(g => new { day = g.Key, n = g.Count() }).ToList();
            var paths = a3.GroupBy(c => c.PathHash).Select(g => new { hash = g.Key, fundedStart = g.First().FundedStart, n = g.Count(), firstRequest = g.First().Payouts.FirstOrDefault()?.Request,
                firstReceipt = g.First().Payouts.FirstOrDefault()?.Receipt, first = g.First().Payouts.FirstOrDefault()?.Trader }).OrderBy(x => x.fundedStart).ToList();
            var fundedAll = ch.Where(c => c.FundedStart is not null).ToList();
            var oldKnown = fundedAll.Where(c => c.OldKnown60).ToList();
            var onlyOld = oldKnown.Where(c => !c.A003Observable).Select(c => new { c.Start, c.PassDay, c.PassCal, why = !c.A003Counted ? "bestanden nach Tag 90 (ALPHA-003 rechnet Eval nur bis Tag 90)" : "Beobachtungsdefinition" }).ToList();
            var onlyA3 = a3.Where(c => !c.OldKnown60).Select(c => new { c.Start, c.PassDay }).ToList();
            var reqNotReceived = oldKnown.Where(c => !c.OldPaid60 && c.Payouts.Any(p => D(p.Request) <= D(c.FundedStart!).AddDays(FundedObsDays - 1))).Select(c => new { c.Start, request = c.Payouts[0].Request, receipt = c.Payouts[0].Receipt }).ToList();
            // --- (2) getrennte Nenner: ab Kauf (historische Fenster, fester Startsatz je Horizont) und ab Funded (Funded-Starts der historischen Konten)
            var fromEval = Bins.Select(h =>
            {
                var set = ch.Where(c => fixedSets[h].Contains(c.Start)).ToList();
                var v = set.Select(c => CumReceived(c, D(c.Start), h)).ToList();
                var known = v.Where(x => x is not null).Select(x => x!.Value).ToList();
                return new { h, starts = set.Count, known = known.Count, missing = v.Count(x => x is null), withPay = known.Count(x => x > 0), median = Median(known), mean = known.Count > 0 ? Math.Round(known.Average(), 2) : 0m,
                    p75 = known.Count > 0 ? known.OrderBy(x => x).ElementAt((int)Math.Floor(0.75 * (known.Count - 1))) : 0m };
            }).ToList();
            var fromFunded = Bins.Select(h =>
            {
                var v = fundedAll.Select(c => CumReceived(c, D(c.FundedStart!), h)).ToList();
                var known = v.Where(x => x is not null).Select(x => x!.Value).ToList();
                return new { h, fundedAccounts = fundedAll.Count, uniqueFundedStarts = fundedAll.Select(c => c.FundedStart).Distinct().Count(), known = known.Count, missing = v.Count(x => x is null),
                    withPay = known.Count(x => x > 0), median = Median(known), mean = known.Count > 0 ? Math.Round(known.Average(), 2) : 0m,
                    uniqueKnownPaths = fundedAll.Where(c => CumReceived(c, D(c.FundedStart!), h) is not null).Select(c => c.PathHash).Distinct().Count(),
                    medianUnweighted = Median(fundedAll.Where(c => CumReceived(c, D(c.FundedStart!), h) is not null).GroupBy(c => c.PathHash).Select(g => CumReceived(g.First(), D(g.First().FundedStart!), h)!.Value)) };
            }).ToList();
            // Monatsbeträge je 30-Tage-Abschnitt (inkl. Nullmonate) – ab Kauf auf dem festen 120-Tage-Satz, ab Funded auf allen bekannten
            var bins = new List<object>();
            foreach (var (persp, pick) in new (string, Func<Chain, DateTime?>)[] { ("ab Kauf", c => D(c.Start)), ("ab Funded-Start", c => c.FundedStart is null ? null : D(c.FundedStart)) })
                for (int k = 1; k <= 4; k++)
                {
                    var set = persp == "ab Kauf" ? ch.Where(c => fixedSets[120].Contains(c.Start)).ToList() : fundedAll;
                    var v = set.Select(c => pick(c) is { } f ? BinReceived(c, f, k) : null).ToList();
                    var known = v.Where(x => x is not null).Select(x => x!.Value).ToList();
                    bins.Add(new { perspective = persp, bin = $"Tag {30 * (k - 1) + 1}–{30 * k}", n = set.Count, known = known.Count, missing = v.Count(x => x is null), zero = known.Count(x => x == 0),
                        median = Median(known), mean = known.Count > 0 ? Math.Round(known.Average(), 2) : 0m, ge1400 = known.Count(x => x >= 1400m) });
                }
            // volle Kalendermonate
            var months = new List<object>();
            foreach (var persp in new[] { false, true })
            {
                var am = (persp ? fundedAll : ch).SelectMany(c => FullMonths(c, persp).Select(m => (c.Start, m.Month, m.Received))).ToList();
                months.Add(new { perspective = persp ? "ab Funded-Start" : "ab Kauf", accountMonths = am.Count, median = Median(am.Select(x => x.Received)), zeroShare = am.Count > 0 ? Math.Round((decimal)am.Count(x => x.Received == 0) / am.Count, 3) : 0m,
                    ge1400 = am.Count(x => x.Received >= 1400m),
                    byMonth = am.GroupBy(x => x.Month).OrderBy(g => g.Key).Select(g => new { month = g.Key, accounts = g.Count(), median = Median(g.Select(x => x.Received)), withPay = g.Count(x => x.Received > 0), uniquePaths = g.Select(x => ch.First(c => c.Start == x.Start).PathHash).Distinct().Count() }).ToList() });
            }
            var afterEnd = ch.SelectMany(c => c.Payouts.Where(p => D(p.Receipt) > lastD).Select(p => new { c.Start, p.No, p.Request, p.Receipt, p.Trader })).ToList();
            var afterLoss = ch.Where(c => c.FundedLost is not null).SelectMany(c => c.Payouts.Where(p => D(p.Receipt) > D(c.FundedLost!)).Select(p => new { c.Start, p.Request, p.Receipt, lost = c.FundedLost })).ToList();
            // Zeit bis zur ersten Zahlung
            var t1 = fundedAll.Where(c => c.Payouts.Count > 0).Select(c => (Req: (D(c.Payouts[0].Request) - D(c.Start)).Days + 1, Rec: (D(c.Payouts[0].Receipt) - D(c.Start)).Days + 1,
                RecF: (D(c.Payouts[0].Receipt) - D(c.FundedStart!)).Days + 1)).ToList();
            // maximaler kostendeckender Evaluationspreis (Mittel/Median der Eingänge je gekaufter Evaluation; KEIN Preis angenommen, keine Aktivierungsgebühr/Steuern)
            var be = fromEval.Select(x => new { x.h, maxPriceMean = x.mean, maxPriceMedian = x.median, x.starts }).ToList();
            outScen.Add(new
            {
                key, text,
                a003 = new { observable = a3.Count, withPayoutRequest = a3.Count(c => c.A003Payout), uniqueFundedStartDays = a3.Select(c => c.FundedStart).Distinct().Count(), uniquePaths = paths.Count,
                    uniqueFirstRequestDays = firstReq.Count, firstRequestDays = firstReq, paths },
                oldModel = new { fundedAccounts = fundedAll.Count, known60 = oldKnown.Count, paid60ByReceipt = oldKnown.Count(c => c.OldPaid60), noReceipt60 = oldKnown.Count(c => !c.OldPaid60),
                    requestedButNotReceived = reqNotReceived, inOldNotInA003 = onlyOld, inA003NotInOld = onlyA3, uniqueFundedStartDays = fundedAll.Select(c => c.FundedStart).Distinct().Count() },
                fromEval, fromFunded, bins, months, payoutsAfterDataEnd = afterEnd, receiptsAfterLoss = afterLoss,
                firstPayment = new { n = t1.Count, medianDaysPurchaseToRequest = Median(t1.Select(x => (decimal)x.Req)), medianDaysPurchaseToReceipt = Median(t1.Select(x => (decimal)x.Rec)),
                    medianDaysFundedToReceipt = Median(t1.Select(x => (decimal)x.RecF)) },
                breakEvenPrice = be,
            });
        }

        // Ketten je Start (P0 Flex 1/2 Ticks) für das Dashboard
        var chainOut = chainsAll.Where(kv => kv.Key is "P0-Flex-1T" or "P0-Flex-2T" or "P1-Flex-1T" or "P1-Flex-2T").ToDictionary(kv => kv.Key, kv => kv.Value.Select(c => new
        {
            c.Start, c.Fair60, c.ObsLimit, c.PassDay, c.PassCal, c.FundedStart, c.QualDays, c.Payouts, c.EvalLost, c.FundedLost, c.Live, c.EndState, c.PathHash, c.A003Observable, c.A003Payout,
            taken = c.Taken.Select(t => new { t.Day, t.Phase, t.Id, t.Kind, t.Qty, t.Net }).ToList(),
        }).ToList());
        var result = new
        {
            id = "CLAUDE-CASH-01", created_utc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), data_version = run.Data.Version, data_end = days[^1], engine = AlphaHash.EngineVersion,
            receipt = $"+{ReceiptBusinessDays} Werktage nach Antrag (Feiertage nicht berücksichtigt)",
            sets = fixedSets.OrderBy(k => k.Key).ToDictionary(k => k.Key.ToString(Inv), k => k.Value.Count),
            scenarios = outScen,
            notes = new[]
            {
                "Historische Startfenster: ein Konto je Börsentag als Kaufdatum, chronologisch bis zur Beobachtungsgrenze; Fenster überlappen (nicht unabhängig).",
                "Eigenständige Funded-Starts: Funded-Konten, die aus diesen historischen Konten entstehen; mehrere Kaufdaten mit gleichem Bestehenstag ergeben denselben Funded-Pfad.",
                "Synthetische Pfade (ALPHA-006, Block-Bootstrap) werden hier NICHT gemischt; deren Median ist ein anderer Nenner.",
                "Fehlend ≠ 0: Abschnitte/Stichtage hinter der Beobachtungsgrenze zählen nicht; nach Verlust bekannte Nullen; nach der 5. Auszahlung (Live) unbekannt.",
                "120-Tage-Median / 4 ist kein Monatsmedian; Monatswerte stammen aus den Eingängen je Abschnitt bzw. vollem Kalendermonat.",
            },
            chains = chainOut,
        };
        File.WriteAllText(Path.Combine(outDir, "cash.json"), JsonSerializer.Serialize(result, json), new UTF8Encoding(false));
        var runsDir = Path.Combine(AlphaHome.Runs(home), "CLAUDE-CASH-01"); Directory.CreateDirectory(runsDir);
        File.WriteAllText(Path.Combine(runsDir, "cash.json"), JsonSerializer.Serialize(result, json), new UTF8Encoding(false));
        Console.WriteLine(JsonSerializer.Serialize(outScen.Select(o => JsonSerializer.SerializeToNode(o)!.AsObject()).Select(o => new { k = o["key"]!.ToString(), a003 = o["a003"]!["observable"] + "/" + o["a003"]!["withPayoutRequest"] + " fundedDays " + o["a003"]!["uniqueFundedStartDays"] + " firstReqDays " + o["a003"]!["uniqueFirstRequestDays"], old = o["oldModel"]!["known60"] + "/" + o["oldModel"]!["paid60ByReceipt"], e120 = o["fromEval"]![3]!["median"]!.ToString() + " (" + o["fromEval"]![3]!["starts"] + ")" })));
        return 0;
    }
}
