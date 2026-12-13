using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Alpha;
using TradingBot.Backtesting.PropFirm;
using static TradingBot.Alpha.AlphaCash;

namespace TradingBot.AlphaLab;

/// <summary>
/// ALPHA3-MONEY-01 (docs/alpha/ALPHA3_MONEY.md): Geld-Audit mit getrennten Ebenen und Nennern.
/// Perspektive „eval“: ein Konto je Kaufdatum (Eval → Funded, keine Neukäufe). Perspektive „funded“: Funded-Konto direkt ab jedem Börsentag
/// (ohne Eval; hypothetisch). Ebenen: Handelsgewinn · Kontostand · auszahlbarer Gewinn · beantragt (brutto) · Eingang brutto · Eingang nach Split ·
/// netto nach Evaluationspreis. Horizonte nur soweit beobachtbar (fehlend ≠ 0). Überlappende Fenster → zusätzlich Anzahl verschiedener Verläufe
/// und pfadgewichtete Kennzahlen. Alle Zahlungen MODELLIERT.
/// </summary>
public static class Money
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static DateTime D(string d) => DateTime.ParseExact(d, "yyyy-MM-dd", Inv);
    private static string S(DateTime d) => d.ToString("yyyy-MM-dd", Inv);
    public static readonly int[] Horizons = { 30, 60, 90, 120, 180, 365 };
    public static readonly decimal[] MonthThresholds = { 500m, 1000m, 1400m, 2000m };

    public sealed record Row(string Day, string Phase, decimal DayPnl, decimal Balance, decimal Possible, decimal Paid);
    public sealed record Acct(string Persp, string Scen, string Start, string From, string ObsLimit, string? PassDay, string? FundedStart, string? Lost, string? LostPhase,
        string? Live, List<Row> Rows, List<Pay> Pays, string FullHash, string? FundedHash, decimal StartBalance);
    public sealed record At(decimal Trading, decimal Balance, decimal Payable, decimal Requested, decimal ReceivedGross, decimal ReceivedTrader, bool Lost);

    private static string Hash(IEnumerable<Row> rows) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(";", rows.Select(x => $"{x.Day}|{x.Phase}|{x.DayPnl}|{x.Paid}|{x.Balance}")))))[..16];

    /// <summary>Konto bis zur Beobachtungsgrenze rechnen. fundedOnly: Funded direkt ab days[i].</summary>
    public static Acct Track(AlphaRunner run, string scen, PropFirmProfile prof, LtConfig cfg, IReadOnlyDictionary<string, List<LtTrade>> by, int i, bool fundedOnly)
    {
        var days = run.Data.Days; var gaps = run.Data.GapDays.Select(D).ToList(); var lastD = D(days[^1]);
        var st = D(days[i]);
        var (lim, _) = AlphaLucid.ObsLimit(st, lastD, gaps);
        int end = i; while (end < days.Count && D(days[end]) <= lim) end++;
        var r = LucidTraderEngine.Run(prof, days, by, i, cfg, end, fundedOnly);
        var rows = (r.Days ?? Array.Empty<LtDay>()).Select(d => new Row(d.Day, d.Phase, d.DayPnl, d.Balance, d.PossiblePayout, d.Payout)).ToList();
        string? pass = fundedOnly ? null : r.EvalStatus == LucidTraderEngine.Passed ? r.PassDay : null;
        string? lost = null, lostPhase = null;
        if (!fundedOnly && r.EvalStatus == LucidTraderEngine.Failed) { lost = r.PassDay; lostPhase = "Evaluation"; }
        else if (r.FundedStatus == LucidTraderEngine.Failed) { lost = r.FundedEnd; lostPhase = "Funded"; }
        string? live = r.FundedStatus == LucidTraderEngine.Live ? r.FundedEnd : null;
        var fRows = rows.Where(x => x.Phase == "Funded").ToList();
        string? fStart = fRows.Count > 0 ? fRows[0].Day : null;
        var pays = r.Payouts.Select(p => new Pay(p.No, p.Day, S(AddBusinessDays(D(p.Day), ReceiptBusinessDays)), p.Gross, p.Trader, p.FundedDay)).ToList();
        return new Acct(fundedOnly ? "funded" : "eval", scen, days[i], fundedOnly ? days[i] : days[i], S(lim), pass, fStart, lost, lostPhase, live, rows, pays,
            Hash(rows), fRows.Count > 0 ? Hash(fRows) : null, prof.StartBalance);
    }

    private static bool Due(Acct a, Pay p) => a.Lost is not { } l || D(p.Request) <= D(l);

    /// <summary>Stand am Stichtag From+h−1; null = nicht beobachtbar (hinter der Grenze und nicht vorher verloren, oder nach „Live“).</summary>
    public static At? AtHorizon(Acct a, int h)
    {
        var cut = D(a.From).AddDays(h - 1);
        bool lostBy = a.Lost is { } l && D(l) <= cut;
        bool known = lostBy || (cut <= D(a.ObsLimit) && !(a.Live is { } lv && D(lv) < cut));
        if (!known) return null;
        var rs = a.Rows.Where(x => D(x.Day) <= cut).ToList();
        var last = rs.Count > 0 ? rs[^1] : null;
        // Kontostand: nach Verlust Endstand; Startkapital ohne Handelstag.
        decimal bal = last?.Balance ?? a.StartBalance;
        decimal payable = last is not null && last.Phase == "Funded" && !lostBy ? last.Possible : 0m;
        var due = a.Pays.Where(p => Due(a, p)).ToList();
        return new At(rs.Sum(x => x.DayPnl), bal, payable,
            due.Where(p => D(p.Request) <= cut).Sum(p => p.Gross),
            due.Where(p => D(p.Receipt) <= cut).Sum(p => p.Gross),
            due.Where(p => D(p.Receipt) <= cut).Sum(p => p.Trader), lostBy);
    }

    /// <summary>Eingänge (nach Split) und Handelsergebnis je 30-Tage-Block ab From, nur vollständig beobachtete Blöcke.</summary>
    public static List<(int K, decimal Received, decimal Trading)> Blocks(Acct a)
    {
        var res = new List<(int, decimal, decimal)>();
        for (int k = 1; k <= 13; k++)
        {
            var b = D(a.From).AddDays(30 * k - 1); var s = D(a.From).AddDays(30 * (k - 1));
            bool lostBy = a.Lost is { } l && D(l) <= b;
            bool known = lostBy || (b <= D(a.ObsLimit) && !(a.Live is { } lv && D(lv) < b));
            if (!known) break;
            res.Add((k, a.Pays.Where(p => Due(a, p) && D(p.Receipt) >= s && D(p.Receipt) <= b).Sum(p => p.Trader),
                a.Rows.Where(x => D(x.Day) >= s && D(x.Day) <= b).Sum(x => x.DayPnl)));
        }
        return res;
    }

    public static decimal Q(IReadOnlyList<decimal> sorted, double q)
    {
        if (sorted.Count == 0) return 0m;
        double pos = q * (sorted.Count - 1); int lo = (int)Math.Floor(pos); int hi = Math.Min(sorted.Count - 1, lo + 1);
        return Math.Round(sorted[lo] + (sorted[hi] - sorted[lo]) * (decimal)(pos - lo), 2);
    }

    private static object Dist(IEnumerable<decimal> xs)
    {
        var l = xs.OrderBy(v => v).ToList();
        return new { n = l.Count, median = Q(l, 0.5), mean = l.Count > 0 ? Math.Round(l.Average(), 2) : 0m, p5 = Q(l, 0.05), p25 = Q(l, 0.25), p75 = Q(l, 0.75), p95 = Q(l, 0.95) };
    }

    private static int MaxRun(IEnumerable<bool> xs) { int best = 0, cur = 0; foreach (var x in xs) { cur = x ? cur + 1 : 0; best = Math.Max(best, cur); } return best; }

    /// <summary>Kennzahlen einer Kontomenge (eine Perspektive, ein Szenario).</summary>
    public static object Stats(List<Acct> accts, IReadOnlyList<(string Key, decimal Price)> prices)
    {
        var hz = new List<object>();
        foreach (var h in Horizons)
        {
            var at = accts.Select(a => (a, x: AtHorizon(a, h))).Where(t => t.x is not null).Select(t => (t.a, x: t.x!)).ToList();
            int unobs = accts.Count - at.Count;
            // pfadgewichtet: je verschiedenem Verlauf (bis zum Stichtag) ein Gewicht
            var byPath = at.GroupBy(t => Hash(t.a.Rows.Where(r => D(r.Day) <= D(t.a.From).AddDays(h - 1)))).Select(g => g.First()).ToList();
            hz.Add(new
            {
                h, observable = at.Count, notObservable = unobs, uniquePaths = byPath.Count,
                status = unobs == accts.Count ? "nicht beobachtbar (Daten 02.01.–24.11.2026); nur Simulation möglich" : "historisch",
                trading = Dist(at.Select(t => t.x.Trading)), balance = Dist(at.Select(t => t.x.Balance)), payable = Dist(at.Select(t => t.x.Payable)),
                requested = Dist(at.Select(t => t.x.Requested)), receivedGross = Dist(at.Select(t => t.x.ReceivedGross)), receivedTrader = Dist(at.Select(t => t.x.ReceivedTrader)),
                receivedTraderPathWeighted = Dist(byPath.Select(t => t.x.ReceivedTrader)),
                net = prices.Select(p => new { price = p.Key, usd = p.Price, dist = Dist(at.Select(t => t.x.ReceivedTrader - p.Price)) }).ToList(),
                breakEvenPriceMedian = Q(at.Select(t => t.x.ReceivedTrader).OrderBy(v => v).ToList(), 0.5),
                breakEvenPriceMean = at.Count > 0 ? Math.Round(at.Average(t => t.x.ReceivedTrader), 2) : 0m,
                shareNoPayout = at.Count > 0 ? Math.Round((decimal)at.Count(t => t.x.ReceivedTrader == 0) / at.Count, 3) : 0m,
                shareLost = at.Count > 0 ? Math.Round((decimal)at.Count(t => t.x.Lost) / at.Count, 3) : 0m,
                monthlyAvgShare = MonthThresholds.Select(th => new { th, share = at.Count > 0 ? Math.Round((decimal)at.Count(t => t.x.ReceivedTrader / (h / 30m) >= th) / at.Count, 3) : 0m }).ToList(),
            });
        }
        // Zeit bis zur 1./2./3. Zahlung (Eingang) ab From – unter allen Konten mit dieser Zahlung; Zensur getrennt
        var times = Enumerable.Range(1, 3).Select(k =>
        {
            var have = accts.Where(a => a.Pays.Count(p => Due(a, p)) >= k).Select(a => (decimal)((D(a.Pays.Where(p => Due(a, p)).ElementAt(k - 1).Receipt) - D(a.From)).Days + 1)).ToList();
            return new { k, accountsWithPayment = have.Count, of = accts.Count, days = Dist(have) };
        }).ToList();
        var blocks = accts.Select(a => (a, b: Blocks(a))).ToList();
        var allB = blocks.SelectMany(t => t.b).ToList();
        var withTwo = blocks.Where(t => t.b.Count >= 2).ToList(); var withThree = blocks.Where(t => t.b.Count >= 3).ToList();
        return new
        {
            accounts = accts.Count, uniqueFullPaths = accts.Select(a => a.FullHash).Distinct().Count(),
            uniqueFundedPaths = accts.Where(a => a.FundedHash is not null).Select(a => a.FundedHash).Distinct().Count(),
            uniqueFundedStartDays = accts.Where(a => a.FundedStart is not null).Select(a => a.FundedStart).Distinct().Count(),
            horizons = hz, paymentTimes = times,
            blocks30 = new
            {
                n = allB.Count, received = Dist(allB.Select(x => x.Received)), zeroShare = allB.Count > 0 ? Math.Round((decimal)allB.Count(x => x.Received == 0) / allB.Count, 3) : 0m,
                atLeast = MonthThresholds.Select(th => new { th, share = allB.Count > 0 ? Math.Round((decimal)allB.Count(x => x.Received >= th) / allB.Count, 3) : 0m }).ToList(),
                twoConsecutivePaidShare = withTwo.Count > 0 ? Math.Round((decimal)withTwo.Count(t => MaxRun(t.b.Select(x => x.Received > 0)) >= 2) / withTwo.Count, 3) : 0m, twoOf = withTwo.Count,
                threeConsecutivePaidShare = withThree.Count > 0 ? Math.Round((decimal)withThree.Count(t => MaxRun(t.b.Select(x => x.Received > 0)) >= 3) / withThree.Count, 3) : 0m, threeOf = withThree.Count,
                twoConsecutiveProfitShare = withTwo.Count > 0 ? Math.Round((decimal)withTwo.Count(t => MaxRun(t.b.Select(x => x.Trading > 0)) >= 2) / withTwo.Count, 3) : 0m,
                threeConsecutiveProfitShare = withThree.Count > 0 ? Math.Round((decimal)withThree.Count(t => MaxRun(t.b.Select(x => x.Trading > 0)) >= 3) / withThree.Count, 3) : 0m,
            },
        };
    }

    public sealed record Scen(string Key, string Text, AlphaSpec Spec, string Product, string FlexBase = "total");

    public static List<Scen> Scenarios(AlphaRunner run)
    {
        AlphaSpec P0(int s) => Studies.Base(run, "br0") with { SlipTicks = s };
        AlphaSpec P1(int s) => Studies.Base(run, "br0") with { SlipTicks = s, Direction = "short" };
        return new()
        {
            new("P0-Flex-1T", "P0 B/R0 · Flex 50K · DLL 1.200 · 1 Tick", P0(1), "Flex"),
            new("P0-Flex-2T", "P0 B/R0 · Flex 50K · DLL 1.200 · 2 Ticks", P0(2), "Flex"),
            new("P1-Flex-1T", "P1 nur Short · Flex 50K · 1 Tick", P1(1), "Flex"),
            new("P1-Flex-2T", "P1 nur Short · Flex 50K · 2 Ticks", P1(2), "Flex"),
            new("P0-FlexCycle-1T", "P0 · Flex · „50 % of Profit“ = Zyklusgewinn (Auslegung B) · 1 Tick", P0(1), "Flex", "cycle"),
            new("P0-FlexNoDll-1T", "P0 · Flex ohne DLL · 1 Tick", P0(1), "FlexNoDll"),
            new("P0-Pro-1T", "P0 B/R0 · Pro 50K · 1 Tick", P0(1), "Pro"),
            new("P0-Pro-2T", "P0 B/R0 · Pro 50K · 2 Ticks", P0(2), "Pro"),
            new("P1-Pro-1T", "P1 nur Short · Pro 50K · 1 Tick", P1(1), "Pro"),
            new("P1-Pro-2T", "P1 nur Short · Pro 50K · 2 Ticks", P1(2), "Pro"),
        };
    }

    public static int Run(AlphaRunner run, string home, string outDir, JsonSerializerOptions json, IReadOnlyList<(string Key, decimal Price)> prices)
    {
        Directory.CreateDirectory(outDir);
        var days = run.Data.Days; var gapDays = run.Data.GapDays;
        var fair60 = AlphaLucid.Starts(days, 60, gapDays);
        var evalStarts = AlphaLucid.Starts(days, 30, gapDays);
        var scenOut = new List<object>();
        var same = new StringBuilder("variant,slip,product,funded_start,lost,first_request,requested_share,month1,month2,cash60\n");
        var paysCsv = new StringBuilder("scenario,perspective,start,funded_start,no,request,receipt,gross,trader,funded_day\n");
        var fundCsv = new StringBuilder("scenario,perspective,start,obs_limit,pass_day,funded_start,lost_day,lost_phase,live_day,payouts,trader_total,full_path,funded_path\n");
        var monthCsv = new StringBuilder("scenario,perspective,start,block,from,to,received_trader,trading_usd\n");
        foreach (var sc in Scenarios(run))
        {
            var spec = sc.Spec with { Contracts = 3, Lucid = sc.Product };
            var cands = run.Candidates(spec).Cands.Select(c => c.Lt).ToList();
            var by = AlphaRunner.ByDay(cands);
            decimal planned = 2m * spec.FeePerSide + 2m * run.Instrument.TickSize * run.Instrument.PointValue;
            var cfg = AlphaLucid.Config(run, spec, planned) with { KeepDetail = true, FlexProfitBase = sc.FlexBase };
            var prof = run.Profile(sc.Product);
            var ev = evalStarts.Select(i => Track(run, sc.Key, prof, cfg, by, i, false)).ToList();
            var fu = Enumerable.Range(0, days.Count).Select(i => Track(run, sc.Key, prof, cfg, by, i, true)).ToList();
            var fuFair = fu.Where(a => fair60.Contains(days.ToList().IndexOf(a.Start))).ToList();
            foreach (var (persp, list) in new[] { ("eval", ev), ("funded", fu) })
                foreach (var a in list)
                {
                    fundCsv.Append(string.Join(",", sc.Key, persp, a.Start, a.ObsLimit, a.PassDay, a.FundedStart, a.Lost, a.LostPhase, a.Live, a.Pays.Count,
                        a.Pays.Where(p => Due(a, p)).Sum(p => p.Trader).ToString(Inv), a.FullHash, a.FundedHash)).Append('\n');
                    foreach (var p in a.Pays.Where(p => Due(a, p)))
                        paysCsv.Append(string.Join(",", sc.Key, persp, a.Start, a.FundedStart, p.No, p.Request, p.Receipt, p.Gross.ToString(Inv), p.Trader.ToString(Inv), p.FundedDay)).Append('\n');
                    foreach (var b in Blocks(a))
                        monthCsv.Append(string.Join(",", sc.Key, persp, a.Start, b.K, S(D(a.From).AddDays(30 * (b.K - 1))), S(D(a.From).AddDays(30 * b.K - 1)), b.Received.ToString(Inv), b.Trading.ToString(Inv))).Append('\n');
                }
            // Codex-Format „funded_same_starts“: Funded direkt an den 129 fair60-Tagen; Antrag ≤ Funded-Tag 60; Eingang je Tag 1–30 / 31–60.
            if (sc.Key is "P0-Flex-1T" or "P0-Flex-2T" or "P1-Flex-1T" or "P1-Flex-2T")
                foreach (var a in fuFair)
                {
                    var f = D(a.Start); var e60 = f.AddDays(59);
                    var req = a.Pays.Where(p => Due(a, p) && D(p.Request) <= e60).ToList();
                    decimal m1 = a.Pays.Where(p => Due(a, p) && D(p.Receipt) <= f.AddDays(29)).Sum(p => p.Trader);
                    decimal m2 = a.Pays.Where(p => Due(a, p) && D(p.Receipt) > f.AddDays(29) && D(p.Receipt) <= e60).Sum(p => p.Trader);
                    bool lost = a.Lost is { } l && D(l) <= e60;
                    same.Append(string.Join(",", sc.Key[..2], sc.Key[^2..^1], sc.Product, a.Start, lost ? 1 : 0, req.FirstOrDefault()?.Request ?? "",
                        req.Sum(p => p.Trader).ToString(Inv), m1.ToString(Inv), m2.ToString(Inv), (m1 + m2).ToString(Inv))).Append('\n');
                }
            scenOut.Add(new
            {
                key = sc.Key, text = sc.Text, product = sc.Product, flexBase = sc.FlexBase,
                profile = new { prof.Id, prof.StartBalance, prof.ProfitTarget, prof.MaxLossLimit, prof.DailyLossLimit, prof.MinPayout, prof.MaxPayout, prof.ProfitSplit, prof.MaxPayouts, prof.QualifyingDays },
                eval = Stats(ev, prices), funded = Stats(fu, Array.Empty<(string, decimal)>()), fundedFair60 = Stats(fuFair, Array.Empty<(string, decimal)>()),
            });
            Console.WriteLine($"{sc.Key}: eval {ev.Count} Konten, funded {fu.Count}, fair60 {fuFair.Count}");
        }
        var result = new
        {
            id = "ALPHA3-MONEY-01", created_utc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), data_version = run.Data.Version, data_first = days[0], data_end = days[^1],
            engine = AlphaHash.EngineVersion, receipt = $"Antrag + {ReceiptBusinessDays} Werktage (Mo–Fr, Feiertage nicht berücksichtigt)",
            prices = prices.Select(p => new { p.Key, p.Price }), horizons = Horizons,
            definitions = new[]
            {
                "trading = Summe der Tagesergebnisse aller Konten der Kette bis zum Stichtag (Eval-Gewinn ist nicht auszahlbar).",
                "balance = Kontostand des zum Stichtag aktiven Kontos (nach Verlust: Endstand).",
                "payable = am letzten Handelstag bis zum Stichtag berechneter zulässiger Auszahlungsbetrag (nur Funded, 0 am Antragstag).",
                "requested = Summe beantragter Bruttobeträge bis zum Stichtag. receivedGross/receivedTrader = Eingang (Antrag + 2 Werktage) brutto bzw. nach Profit Split.",
                "net = receivedTrader − Evaluationspreis (nur Perspektive eval; Preise aus config/propfirms/lucid-alpha3-money.json). Keine Steuern, keine Aktivierungsgebühr, falls nicht offiziell.",
                "Nicht beobachtbar (Stichtag hinter Datenende/Lücke und Konto nicht vorher verloren, oder nach 5. Auszahlung/Live) zählt nicht als 0.",
                "Perspektive funded: Funded-Konto direkt ab jedem Börsentag, ohne Eval (hypothetisch, gleiche Starttage für alle Szenarien).",
                "Startfenster überlappen; uniquePaths/receivedTraderPathWeighted zeigen die Zahl tatsächlich verschiedener Verläufe.",
            },
            scenarios = scenOut,
        };
        var runs = Path.Combine(AlphaHome.Runs(home), "ALPHA3-MONEY-01"); Directory.CreateDirectory(runs);
        foreach (var dir in new[] { outDir, runs }.Distinct())
        {
            File.WriteAllText(Path.Combine(dir, "money.json"), JsonSerializer.Serialize(result, json), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "funded_same_starts_claude.csv"), same.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "payouts.csv"), paysCsv.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "funded.csv"), fundCsv.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "monthly_cashflow.csv"), monthCsv.ToString(), new UTF8Encoding(false));
        }
        return 0;
    }
}
