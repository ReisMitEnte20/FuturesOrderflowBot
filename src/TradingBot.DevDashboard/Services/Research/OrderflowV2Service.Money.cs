using System.Security.Cryptography;
using System.Text.Json;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// Geldrechnung EIN LucidFlex-50K-Konto je Start (docs/LUCID_MONEY_REGISTER.md, config/propfirms/lucid-money.json): Eval → bestanden → Funded handelbar →
// Auszahlung möglich → beantragt (Regel P0) → modellierter Zahlungseingang (+2 Werktage). Strategie unverändert aus e60-20261211-011303 (B/R0, Vergleich A/R0).
// Alle Zahlungen sind MODELLIERT (heutige Vertragsregeln auf historische Kurse), keine beobachteten Auszahlungen. Nur Simulation – keine Orders.

public sealed record MoneySource(string Topic, string Url, string Retrieved, string Quote);
public sealed record MoneyConfigFile(string Id, string FrozenAt, string FreezeUtc, string Note, string SourceRun, string Primary, string Compare, int[] SlipTicks, int[] Horizons,
    int SegmentDays, int Segments, decimal Target, int ReceiptBusinessDays, string PayoutRule, decimal? EvalPriceUsd, string EvalPriceNote, string[] StressDays,
    decimal? PersonalDayStop, string ContractualDll, List<MoneySource> Sources, List<string> Alternatives);
public sealed record MoneyPayout(int No, string Request, string Receipt, decimal Gross, decimal Trader, decimal BalanceAfter, decimal BufferAfter, int FundedDay);
/// <summary>Stand an einem Stichtag. State: noch Eval / Funded ohne Zahlung / mit Zahlung / verloren / Daten fehlen. Beträge nur, wenn Known.</summary>
public sealed record MoneyCut(string Cut, string State, bool Known, decimal Received, decimal Requested, decimal Pending, int PaidCount, decimal TradingPnl,
    decimal First, decimal Second, decimal Further);
public sealed record MoneySeg(int K, string From, string To, bool Known, decimal Pnl, decimal Requested, decimal Received);
public sealed record MoneyAcc(string Start, string ObsLimit, string ObsWhy, string? PassDay, string? FundedStart, string? EvalLostDay, string? FundedLostDay, string? LiveDay,
    List<MoneyPayout> Payouts, Dictionary<string, MoneyCut> FromEval, Dictionary<string, MoneyCut>? FromFunded, List<MoneySeg> SegEval, List<MoneySeg>? SegFunded,
    List<int> FixedEval, string EndState, decimal EndBalance);
public sealed record MoneyCase(string Start, decimal Received);
public sealed record MoneyRow(string Key, string Perspective, string Set, int H, int Starts, int Known, int Excluded, int EvalRunning, int FundedNoPay, int Paid, int Lost,
    int LostAfterPay, int NoPayment, int Pending, decimal Median, decimal P25, decimal P75, decimal Mean, decimal MeanPnl, decimal MeanRequested, List<MoneyCase> TopCases,
    decimal TopShare, decimal MeanFirst, decimal MeanSecond, decimal MeanFurther, decimal? MedianDaysToFirstRequest, decimal? MedianDaysToFirstReceipt, int WithFirst);
public sealed record MoneyMonth(string Key, string Perspective, int K, int Known, decimal AvgPnl, decimal AvgRequested, decimal AvgReceived, int Hit, int WithAny, int HitPnl, int HitRequested);
public sealed record MoneyConsec(string Key, string Perspective, int K, int Known, int Hit);
public sealed record MoneyConsecAny(string Key, string Perspective, int Known, int Hit, List<string> Starts);
public sealed record MoneyExample(string Role, string Rule, decimal Quantile, MoneyAcc Acc, decimal Received90, string State90, string? FirstRequest, string? FirstReceipt);
public sealed record MoneyDays(string Key, int AccountsWithPayout, int Payouts, int DistinctRequestDays, int DistinctPassDays, List<E30DayCount> TopRequestDays,
    List<E30DayCount> TopPassDays, List<E30DayCount> TopDecisive);
public sealed record ForwardEntry(string Session, string Day, string Class, string Status, string Reason, string Source, int? Minutes, bool? Raw, int Trades);
public sealed record ForwardState(string FreezeUtc, string LastResearchNy, string LastResearchLondon, int ResearchSessions, List<ForwardEntry> Entries, int NewSessions,
    int Trades, string NextCall, string LedgerPath);
public sealed record MoneyRun(string RunId, string CreatedUtc, MoneyConfigFile Config, string StrategyVersion, Dictionary<string, string> Fingerprint, decimal FeePerSide,
    decimal TickSize, decimal PointValue, PropFirmProfile Profile, int Days, string FirstDay, string LastDay, int Starts, List<L21Check> Checks, List<MoneyRow> Rows,
    List<MoneyMonth> Months, List<MoneyConsec> Consec, List<MoneyConsecAny> ConsecAny, List<MoneyExample> Examples, List<MoneyDays> PayDays,
    Dictionary<string, List<MoneyAcc>> Accounts, ForwardState Forward, List<string> Notes, List<string> Limits, double Seconds);
public sealed record MoneyRunSummary(string RunId, string CreatedUtc, string SourceRun, string Headline);
public sealed record MoneyDayRow(string Day, string Phase, int Trades, decimal DayPnl, decimal Balance, decimal Mll, decimal PaidGross, decimal TraderCum, string? Event);
public sealed record MoneyAccountView(string Key, string Label, string Start, MoneyAcc Acc, List<MoneyDayRow> Days, string Day30, string Day60, string Day90, string Day120);

public sealed partial class OrderflowV2Service
{
    private string MoneyDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "lucid-money-runs");
    private static bool ValidMoneyId(string id) => id.StartsWith("mny-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');
    public const string MEval = "noch Eval", MFundedNoPay = "Funded ohne Zahlung", MPaid = "mit Zahlung", MLost = "verloren", MNoData = "Daten fehlen";
    public static readonly string[] MoneyVariants = { "base", "stress" };

    public async Task<MoneyRun> RunMoneyAsync(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunMoneyCore(ct), ct); }
        finally { _one.Release(); }
    }

    private MoneyConfigFile LoadMoneyConfig() => JsonSerializer.Deserialize<MoneyConfigFile>(File.ReadAllText(Path.Combine(RepoRoot, "config", "propfirms", "lucid-money.json")), CfgJson)
        ?? throw new InvalidOperationException("Konfiguration lucid-money.json leer.");

    /// <summary>Datum + n Werktage (Mo–Fr; Feiertage nicht berücksichtigt – modelliert).</summary>
    public static DateTime AddBusinessDays(DateTime d, int n)
    {
        var x = d;
        while (n > 0) { x = x.AddDays(1); if (x.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) n--; }
        return x;
    }

    /// <summary>Lineares Quantil (Typ 7) einer sortierten Liste.</summary>
    public static decimal Quantile(IReadOnlyList<decimal> sorted, decimal p)
    {
        if (sorted.Count == 0) return 0m;
        decimal pos = p * (sorted.Count - 1); int lo = (int)Math.Floor(pos); int hi = Math.Min(sorted.Count - 1, lo + 1);
        return Math.Round(sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo), 2);
    }

    /// <summary>Stand an Stichtag <paramref name="cut"/>. Bekannte Verluste bleiben bekannt, auch wenn danach Daten fehlen; fehlende Zukunft ist unbekannt (nicht 0).</summary>
    public static MoneyCut MoneyCutAt(DateTime cut, DateTime obsLimit, string? passDay, string? evalLost, string? fundedLost, string? liveDay, IReadOnlyList<MoneyPayout> pays,
        IReadOnlyList<(DateTime Day, decimal Pnl)> pnl, bool fromFunded)
    {
        string c = cut.ToString("yyyy-MM-dd", Inv);
        DateTime? lost = evalLost is { } e ? D(e) : fundedLost is { } f ? D(f) : null;
        string state;
        bool known;
        if (lost is { } l && l <= cut) { state = MLost; known = true; }
        else if (cut > obsLimit || (liveDay is { } lv && D(lv) < cut)) { state = MNoData; known = false; }
        else
        {
            known = true;
            var rec0 = pays.Where(p => D(p.Receipt) <= cut).Sum(p => p.Trader);
            state = !fromFunded && (passDay is null || D(passDay) > cut) ? MEval : rec0 > 0 ? MPaid : MFundedNoPay;
        }
        var rec = pays.Where(p => D(p.Receipt) <= cut).ToList();
        var req = pays.Where(p => D(p.Request) <= cut).ToList();
        decimal Amt(Func<MoneyPayout, bool> f) => rec.Where(f).Sum(p => p.Trader);
        return new MoneyCut(c, state, known, known ? rec.Sum(p => p.Trader) : 0m, known ? req.Sum(p => p.Gross) : 0m, known ? req.Sum(p => p.Trader) - rec.Sum(p => p.Trader) : 0m,
            known ? rec.Count : 0, known ? pnl.Where(x => x.Day <= cut).Sum(x => x.Pnl) : 0m, known ? Amt(p => p.No == 1) : 0m, known ? Amt(p => p.No == 2) : 0m, known ? Amt(p => p.No >= 3) : 0m);
    }

    private static List<MoneySeg> MoneySegs(DateTime from, int n, int len, DateTime obsLimit, bool lost, string? liveDay, IReadOnlyList<MoneyPayout> pays,
        IReadOnlyList<(DateTime Day, decimal Pnl)> pnl)
    {
        var res = new List<MoneySeg>();
        for (int k = 1; k <= n; k++)
        {
            var a = from.AddDays(len * (k - 1)); var b = from.AddDays(len * k - 1);
            bool known = (b <= obsLimit || lost) && !(liveDay is { } lv && D(lv) < b);
            res.Add(new MoneySeg(k, a.ToString("yyyy-MM-dd", Inv), b.ToString("yyyy-MM-dd", Inv), known,
                known ? pnl.Where(x => x.Day >= a && x.Day <= b).Sum(x => x.Pnl) : 0m,
                known ? pays.Where(p => D(p.Request) >= a && D(p.Request) <= b).Sum(p => p.Gross) : 0m,
                known ? pays.Where(p => D(p.Receipt) >= a && D(p.Receipt) <= b).Sum(p => p.Trader) : 0m));
        }
        return res;
    }

    private sealed record MoneyCtx(PropFirmProfile Profile, List<string> Days, List<int> Starts, List<DateTime> Gaps, DateTime LastD, decimal PlannedCost, decimal Pv,
        decimal Tick, int MaxContracts, MoneyConfigFile Cf, Dictionary<int, HashSet<int>> FixedEval);

    /// <summary>Ein Konto je Start, chronologisch von der Eval bis zur Beobachtungsgrenze (kein Neukauf, kein Reset).</summary>
    private static List<MoneyAcc> MoneyAccounts(string[] kinds, Dictionary<string, List<LtTrade>> c, int slip, MoneyCtx x, HashSet<string>? skipDays = null)
    {
        var cf = x.Cf; var profile = x.Profile; var days = x.Days;
        var by = kinds.SelectMany(k => c.GetValueOrDefault(k) ?? new()).Where(t => skipDays is null || !skipDays.Contains(t.Day))
            .GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        var md = new E30ModelDef("M", kinds.Contains("OIP-P") ? "B" : "A", "R0", 3, 0m);
        var cfg = E30Cfg(LtOpenLoss.OpenSure, E30Risk(md, x.PlannedCost, x.MaxContracts), x.PlannedCost, x.Pv, slip, x.Tick, keep: true);
        var list = new List<MoneyAcc>();
        foreach (var i in x.Starts)
        {
            var st = D(days[i]);
            var (lim, why) = E60ObsLimit(st, x.LastD, x.Gaps);
            int end = i; while (end < days.Count && D(days[end]) <= lim) end++;
            var r = LucidTraderEngine.Run(profile, days, by, i, cfg, end);
            string? pass = r.EvalStatus == LucidTraderEngine.Passed ? r.PassDay : null, evLost = r.EvalStatus == LucidTraderEngine.Failed ? r.PassDay : null;
            string? fLost = r.FundedStatus == LucidTraderEngine.Failed ? r.FundedEnd : null, live = r.FundedStatus == LucidTraderEngine.Live ? r.FundedEnd : null;
            var rows = r.Days ?? Array.Empty<LtDay>();
            var fRows = rows.Where(d => d.Phase == "Funded").ToList();
            string? fStart = fRows.Count > 0 ? fRows[0].Day : null;
            var pays = r.Payouts.Select(p => new MoneyPayout(p.No, p.Day, AddBusinessDays(D(p.Day), cf.ReceiptBusinessDays).ToString("yyyy-MM-dd", Inv), p.Gross, p.Trader,
                p.BalanceAfter, p.BufferAfter, p.FundedDay)).ToList();
            // Handels-PnL vor Entnahme: Die Engine-Tageszeile zieht die Auszahlung schon vom Kontostand ab.
            var pnl = rows.Select(d => (D(d.Day), d.DayPnl + d.Payout)).ToList();
            bool lost = evLost is not null || fLost is not null;
            var fromEval = cf.Horizons.ToDictionary(h => h.ToString(Inv), h => MoneyCutAt(st.AddDays(h - 1), lim, pass, evLost, fLost, live, pays, pnl, false));
            Dictionary<string, MoneyCut>? fromFunded = null; List<MoneySeg>? segF = null;
            if (fStart is not null)
            {
                var f0 = D(fStart);
                var fp = pnl.Where(p => p.Item1 >= f0).ToList();
                fromFunded = cf.Horizons.ToDictionary(h => h.ToString(Inv), h => MoneyCutAt(f0.AddDays(h - 1), lim, pass, null, fLost, live, pays, fp, true));
                segF = MoneySegs(f0, cf.Segments, cf.SegmentDays, lim, fLost is not null, live, pays, fp);
            }
            var segE = MoneySegs(st, cf.Segments, cf.SegmentDays, lim, lost, live, pays, pnl);
            string endState = evLost is not null ? $"Eval verloren am {evLost}" : fLost is not null ? $"Funded verloren am {fLost}" : live is not null ? $"5. Auszahlung am {live} → Live (nicht simuliert)"
                : pass is null ? $"Eval offen bis {days[Math.Max(i, end - 1)]}" : fStart is null ? $"bestanden am {pass}, Funded ab nächstem Tag (keine Daten mehr)" : $"Funded aktiv bis {days[Math.Max(i, end - 1)]}";
            decimal endBal = fRows.Count > 0 ? fRows[^1].Balance : r.EvalFinalBalance;
            list.Add(new MoneyAcc(days[i], lim.ToString("yyyy-MM-dd", Inv), why ?? "", pass, fStart, evLost, fLost, live, pays, fromEval, fromFunded, segE, segF,
                x.FixedEval.Where(kv => kv.Value.Contains(i)).Select(kv => kv.Key).OrderBy(h => h).ToList(), endState, endBal));
        }
        return list;
    }

    private static MoneyRow MoneyRowOf(string key, string persp, string set, int h, List<MoneyAcc> accs, Func<MoneyAcc, MoneyCut?> pick)
    {
        var all = accs.Select(a => (A: a, C: pick(a))).Where(x => x.C is not null).ToList();
        var known = all.Where(x => x.C!.Known).ToList();
        var vals = known.Select(x => x.C!.Received).OrderBy(v => v).ToList();
        decimal median = Quantile(vals, 0.5m), mean = vals.Count > 0 ? Math.Round(vals.Average(), 2) : 0m;
        var top = known.Where(x => x.C!.Received > 0).OrderByDescending(x => x.C!.Received).ThenBy(x => x.A.Start, StringComparer.Ordinal).Take(5)
            .Select(x => new MoneyCase(x.A.Start, x.C!.Received)).ToList();
        decimal sum = vals.Sum();
        int S(string s) => known.Count(x => x.C!.State == s);
        decimal? Med(IEnumerable<decimal> xs) { var l = xs.OrderBy(v => v).ToList(); return l.Count == 0 ? null : Quantile(l, 0.5m); }
        DateTime From(MoneyAcc a) => persp == "funded" ? D(a.FundedStart!) : D(a.Start);
        var firsts = known.Select(x => x.A.Payouts.FirstOrDefault()).Zip(known, (p, x) => (P: p, x.A, x.C)).Where(z => z.P is not null && D(z.P.Receipt) <= D(z.C!.Cut)).ToList();
        return new MoneyRow(key, persp, set, h, all.Count, known.Count, all.Count - known.Count, S(MEval), S(MFundedNoPay), S(MPaid), S(MLost),
            known.Count(x => x.C!.State == MLost && x.C.Received > 0), known.Count(x => x.C!.Received == 0), known.Count(x => x.C!.Pending > 0),
            median, Quantile(vals, 0.25m), Quantile(vals, 0.75m), mean, known.Count > 0 ? Math.Round(known.Average(x => x.C!.TradingPnl), 2) : 0m,
            known.Count > 0 ? Math.Round(known.Average(x => x.C!.Requested), 2) : 0m, top, sum > 0 ? Math.Round(top.Sum(t => t.Received) / sum, 3) : 0m,
            known.Count > 0 ? Math.Round(known.Average(x => x.C!.First), 2) : 0m, known.Count > 0 ? Math.Round(known.Average(x => x.C!.Second), 2) : 0m,
            known.Count > 0 ? Math.Round(known.Average(x => x.C!.Further), 2) : 0m,
            Med(firsts.Select(z => (decimal)((D(z.P!.Request) - From(z.A)).Days + 1))), Med(firsts.Select(z => (decimal)((D(z.P!.Receipt) - From(z.A)).Days + 1))), firsts.Count);
    }

    private MoneyRun RunMoneyCore(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var cf = LoadMoneyConfig();
        var e60 = GetE60(cf.SourceRun) ?? throw new InvalidOperationException($"Quelllauf {cf.SourceRun} fehlt.");
        var src = GetE30(e60.SourceRun) ?? throw new InvalidOperationException($"Eval30-Lauf {e60.SourceRun} fehlt.");
        var e30 = src.Config; var profile = e60.Profile;
        decimal tick = src.TickSize, pv = src.PointValue, fee = e30.FeePerSideUsd, plannedCost = 2m * fee + 2m * e30.PlannedSlipTicks * tick * pv;
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var gapDays = e30.DataGaps.Select(g => g.Day).Distinct().ToList();
        var gaps = gapDays.Select(D).ToList();
        var starts = L21Starts(days, 30, gapDays);
        var fixedEval = cf.Horizons.ToDictionary(h => h, h => L21Starts(days, h, gapDays).ToHashSet());
        var ctx = new MoneyCtx(profile, days, starts, gaps, D(days[^1]), plannedCost, pv, tick, e30.MaxContracts, cf, fixedEval);
        var srcDir = Path.Combine(E60Dir, cf.SourceRun);
        var cands = cf.SlipTicks.ToDictionary(s => s, s => JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(srcDir, $"cands.{s}.json")), Json)!);
        var models = new[] { cf.Primary, cf.Compare }.Select(k => e60.Models.First(m => m.Key == k)).ToList();
        var checks = new List<L21Check>();
        // ---------------- Kontrolle: dieselbe Strategie wie Eval60 (bis Tag 60 identisch)
        var e60cf = e60.Config;
        var ectx = new E60Ctx(profile, days, starts, L21Starts(days, 60, gapDays).ToHashSet(), gaps, D(days[^1]), plannedCost, pv, tick, e30.MaxContracts, e60cf);
        foreach (var m in models)
        {
            var acc = E60Accounts(m, cands[1], 1, ectx);
            int pa = acc.Count(a => a.Status["60"] == SPassed), pf = acc.Count(a => a.Fair60 && a.Status["60"] == SPassed);
            var sv = e60.Rows.First(r => r.Model == m.Key && r.Slip == 1 && r.View == "alle" && r.H == 60).C.Passed;
            var sf = e60.Rows.First(r => r.Model == m.Key && r.Slip == 1 && r.View == "fair60" && r.H == 60).C.Passed;
            checks.Add(new($"Kontrolle {m.Short} 1 Tick: Pässe bis Tag 60 (alle / fair60) wie {cf.SourceRun}", $"{sv} / {sf}", $"{pa} / {pf}", pa == sv && pf == sf));
            if (m.Key == "B-R0")
            {
                var o = acc.Where(a => a.Status["30"] == SOpen).ToList();
                string t = $"{o.Count}: {o.Count(a => a.Status["60"] == SPassed)} / {o.Count(a => a.Status["60"] == SLost)} / {o.Count(a => a.Status["60"] == SBlocked)} / {o.Count(a => a.Status["60"] == SOpen)} / {o.Count(a => a.Status["60"] == SNoData)}";
                checks.Add(new("Kontrolle B/R0: offene Konten an Tag 30 bis Tag 60 (bestanden / verloren / risikoblockiert / offen / Daten fehlen)", "150: 66 / 0 / 1 / 69 / 14", t, t == "150: 66 / 0 / 1 / 69 / 14"));
            }
        }
        // ---------------- Konten
        var accounts = new Dictionary<string, List<MoneyAcc>>();
        var stress = cf.StressDays.ToHashSet();
        foreach (var m in models)
            foreach (var slip in cf.SlipTicks)
                foreach (var v in MoneyVariants)
                {
                    ct.ThrowIfCancellationRequested();
                    accounts[$"{m.Key}|{slip}|{v}"] = MoneyAccounts(m.Kinds, cands[slip], slip, ctx, v == "stress" ? stress : null);
                }
        // Gleiche Eval-Pässe wie in der Kontrolle (der lange Lauf ändert die ersten 60 Tage nicht)
        foreach (var m in models)
        {
            var acc = accounts[$"{m.Key}|1|base"];
            int p60 = acc.Count(a => a.PassDay is { } p && D(p) <= D(a.Start).AddDays(59));
            var sv = e60.Rows.First(r => r.Model == m.Key && r.Slip == 1 && r.View == "alle" && r.H == 60).C.Passed;
            checks.Add(new($"Geldlauf {m.Short} 1 Tick: Eval-Pässe bis Tag 60 identisch mit Eval60", $"{sv}", $"{p60}", p60 == sv));
        }
        // ---------------- Tabellen
        var rows = new List<MoneyRow>(); var months = new List<MoneyMonth>(); var consec = new List<MoneyConsec>(); var consecAny = new List<MoneyConsecAny>();
        foreach (var (key, accs) in accounts)
            foreach (var h in cf.Horizons)
            {
                string hk = h.ToString(Inv);
                rows.Add(MoneyRowOf(key, "eval", "alle", h, accs, a => a.FromEval[hk]));
                rows.Add(MoneyRowOf(key, "eval", "fest", h, accs.Where(a => a.FixedEval.Contains(h)).ToList(), a => a.FromEval[hk]));
                rows.Add(MoneyRowOf(key, "funded", "alle", h, accs.Where(a => a.FromFunded is not null).ToList(), a => a.FromFunded![hk]));
            }
        foreach (var (key, accs) in accounts)
            foreach (var persp in new[] { "eval", "funded" })
            {
                var segs = accs.Select(a => (A: a, S: persp == "eval" ? a.SegEval : a.SegFunded)).Where(x => x.S is not null).ToList();
                for (int k = 1; k <= cf.Segments; k++)
                {
                    var kn = segs.Select(x => x.S![k - 1]).Where(s => s.Known).ToList();
                    months.Add(new MoneyMonth(key, persp, k, kn.Count, kn.Count > 0 ? Math.Round(kn.Average(s => s.Pnl), 2) : 0m, kn.Count > 0 ? Math.Round(kn.Average(s => s.Requested), 2) : 0m,
                        kn.Count > 0 ? Math.Round(kn.Average(s => s.Received), 2) : 0m, kn.Count(s => s.Received >= cf.Target), kn.Count(s => s.Received > 0),
                        kn.Count(s => s.Pnl >= cf.Target), kn.Count(s => s.Requested >= cf.Target)));
                    if (k < cf.Segments)
                    {
                        var both = segs.Where(x => x.S![k - 1].Known && x.S[k].Known).ToList();
                        consec.Add(new MoneyConsec(key, persp, k, both.Count, both.Count(x => x.S![k - 1].Received >= cf.Target && x.S[k].Received >= cf.Target)));
                    }
                }
                var anyKnown = segs.Where(x => Enumerable.Range(0, cf.Segments - 1).Any(k => x.S![k].Known && x.S[k + 1].Known)).ToList();
                var anyHit = anyKnown.Where(x => Enumerable.Range(0, cf.Segments - 1).Any(k => x.S![k].Known && x.S[k + 1].Known && x.S[k].Received >= cf.Target && x.S[k + 1].Received >= cf.Target)).ToList();
                consecAny.Add(new MoneyConsecAny(key, persp, anyKnown.Count, anyHit.Count, anyHit.Select(x => x.A.Start).ToList()));
            }
        // ---------------- Beispiele (vorab festgelegte Regel): Hauptmodell, 1 Tick, ohne Stress, ab Eval-Start, Tag 90, alle beobachtbaren Starts;
        // je Quantil P25 / Median / P75 der bei dir angekommenen Summe das Konto mit dem nächstliegenden Betrag (bei Gleichstand das früheste Startdatum).
        var examples = new List<MoneyExample>();
        {
            var accs = accounts[$"{cf.Primary}|1|base"];
            var kn = accs.Where(a => a.FromEval["90"].Known).ToList();
            var vals = kn.Select(a => a.FromEval["90"].Received).OrderBy(v => v).ToList();
            foreach (var (role, p) in new[] { ("schwach", 0.25m), ("typisch", 0.5m), ("stark", 0.75m) })
            {
                if (kn.Count == 0) break;
                decimal q = Quantile(vals, p);
                // Nachtrag (nach dem ersten Lauf dokumentiert): ein bereits gewähltes Konto wird nicht zweimal gezeigt – dann das nächstfrühe mit gleichem Abstand.
                var a = kn.Where(x => examples.All(e => e.Acc.Start != x.Start)).OrderBy(x => Math.Abs(x.FromEval["90"].Received - q)).ThenBy(x => x.Start, StringComparer.Ordinal).First();
                examples.Add(new MoneyExample(role, $"nächstliegend an P{(int)(p * 100)} der bis Tag 90 angekommenen Summe", q, a, a.FromEval["90"].Received, a.FromEval["90"].State,
                    a.Payouts.FirstOrDefault()?.Request, a.Payouts.FirstOrDefault()?.Receipt));
            }
        }
        // ---------------- Markt- und Auszahlungstage hinter den Konten
        var payDays = accounts.Select(kv =>
        {
            var withPay = kv.Value.Where(a => a.Payouts.Count > 0).ToList();
            var dec = withPay.Select(a => a.Payouts[0].Request).ToList();
            return new MoneyDays(kv.Key, withPay.Count, withPay.Sum(a => a.Payouts.Count), withPay.SelectMany(a => a.Payouts).Select(p => p.Request).Distinct().Count(),
                withPay.Select(a => a.PassDay!).Distinct().Count(), Count(withPay.SelectMany(a => a.Payouts).Select(p => p.Request)).Take(5).ToList(),
                Count(withPay.Select(a => a.PassDay)).Take(5).ToList(), Count(dec).Take(5).ToList());
        }).ToList();
        // ---------------- Fingerabdruck und Strategieversion
        string Sha(string path) => File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))[..16] : "fehlt";
        var fp = new Dictionary<string, string>
        {
            [$"{cf.SourceRun}/cands.1.json"] = Sha(Path.Combine(srcDir, "cands.1.json")), [$"{cf.SourceRun}/cands.2.json"] = Sha(Path.Combine(srcDir, "cands.2.json")),
            [$"{cf.SourceRun}/config.frozen.json"] = Sha(Path.Combine(srcDir, "config.frozen.json")),
            ["config/propfirms/lucidflex-50k.json"] = Sha(Path.Combine(RepoRoot, "config", "propfirms", "lucidflex-50k.json")),
            ["config/propfirms/lucid-money.json"] = Sha(Path.Combine(RepoRoot, "config", "propfirms", "lucid-money.json")),
            ["candles/MNQ_1m_NewYork.csv"] = Sha(Path.Combine(_candleDir, "MNQ_1m_NewYork.csv")), ["candles/MNQ_1m_London.csv"] = Sha(Path.Combine(_candleDir, "MNQ_1m_London.csv")),
            ["footprint1m/index.json"] = Sha(Path.Combine(_footprintDir, "index.json")),
        };
        string version = $"B/R0 = {models[0].Label}: Signale V1 + OIP-P (ohne Delta) aus {cf.SourceRun} (Kandidaten unverändert), Market-Einstieg, 3 MNQ fest (R0), " +
            $"Tagessteuerung wie Eval30 (eine Position, Zusatzsignale nur vor dem ersten V1-Trade), Lucid-DLL {profile.DailyLossLimit:0} USD, kein persönlicher Tagesstopp, kein Limit-Einstieg, kein Rauschband. " +
            $"Vergleich A/R0 = {models[1].Label}. Gebühr {fee:0.00} USD/Seite, Slippage 1 bzw. 2 Ticks je Fill.";
        var forward = ForwardInventory(cf, days);
        var notes = new List<string>
        {
            "Alle Zahlungseingänge sind modelliert: heutige LucidFlex-Regeln (Abruf 2026-12-11) auf historische Kurse 2026; keine beobachteten Auszahlungen.",
            $"Entnahmeregel (vorab): {cf.PayoutRule} Zahlungseingang = Antragstag + {cf.ReceiptBusinessDays} Werktage („within 2 business days“).",
            "Persönlicher Cashflow vor Steuern = Zahlungen an dich (90 % Split) − Kaufpreis der Eval (nicht belegbar, im Bericht einstellbar). Keine Aktivierungsgebühr (belegt); laufende oder Auszahlungsgebühren sind nicht dokumentiert und nicht angesetzt.",
            "Handelsgebühren und Slippage stecken bereits im Trade-Netto und senken Kontostand und Auszahlungsbetrag; sie werden nicht ein zweites Mal abgezogen.",
            "Ein Konto je Start; überlappende Starts sind alternative Starttermine, kein Portfolio und keine unabhängigen Versuche.",
        };
        var limits = new List<string>
        {
            $"Beobachtung je Konto bis zum Tag vor der nächsten Datenlücke (NY 20.02., 19.03., ab 19.11.) bzw. {days[^1]}; danach unbekannt (nicht 0).",
            "Tag 90 / 120 ab Eval-Start ist nur für Starts bis etwa Juli / August beobachtbar; Fallzahlen stehen in jeder Zeile.",
            "Die Strategie wurde auf genau diesen Daten entwickelt; die Geldrechnung ist eine Rückschau, keine Erfolgswahrscheinlichkeit.",
        };
        var runId = "mny-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(MoneyDir, runId); Directory.CreateDirectory(dir);
        File.Copy(Path.Combine(RepoRoot, "config", "propfirms", "lucid-money.json"), Path.Combine(dir, "config.frozen.json"));
        foreach (var s in cf.SlipTicks) File.WriteAllText(Path.Combine(dir, $"cands.{s}.json"), JsonSerializer.Serialize(cands[s], Json));
        var run = new MoneyRun(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), cf, version, fp, fee, tick, pv, profile, days.Count, days[0], days[^1], starts.Count,
            checks, rows, months, consec, consecAny, examples, payDays, accounts, forward, notes, limits, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    public MoneyRun? GetMoney(string id)
    {
        if (!ValidMoneyId(id)) return null;
        var p = Path.Combine(MoneyDir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<MoneyRun>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<MoneyRunSummary> ListMoney() => !Directory.Exists(MoneyDir) ? Array.Empty<MoneyRunSummary>()
        : Directory.GetDirectories(MoneyDir).Select(d => GetMoney(Path.GetFileName(d))).Where(r => r is not null).Select(r =>
        {
            var row = r!.Rows.FirstOrDefault(x => x.Key == $"{r.Config.Primary}|1|base" && x.Perspective == "eval" && x.Set == "alle" && x.H == 60);
            return new MoneyRunSummary(r.RunId, r.CreatedUtc, r.Config.SourceRun, row is null ? "" : $"B/R0 Tag 60: Median {row.Median:0} USD angekommen, {row.NoPayment} von {row.Known} ohne Zahlung");
        }).OrderByDescending(x => x.CreatedUtc, StringComparer.Ordinal).ToList();

    /// <summary>Echter Kontoverlauf: Tageszeilen über Eval und Funded mit Kontostand und kumuliertem Geld beim Trader (nach Zahlungseingang).</summary>
    public MoneyAccountView? MoneyAccount(string id, string key, string start)
    {
        var run = GetMoney(id);
        if (run is null || !run.Accounts.TryGetValue(key, out var accs) || accs.FirstOrDefault(a => a.Start == start) is not { } acc) return null;
        var parts = key.Split('|'); if (parts.Length != 3 || !int.TryParse(parts[1], out var slip)) return null;
        var e60 = GetE60(run.Config.SourceRun)!; var m = e60.Models.First(x => x.Key == parts[0]);
        var src = GetE30(e60.SourceRun)!; var e30 = src.Config;
        var cands = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(MoneyDir, id, $"cands.{slip}.json")), Json)!;
        var days = Sessions("MNQ").Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        int i = days.IndexOf(start); if (i < 0) return null;
        decimal plannedCost = 2m * e30.FeePerSideUsd + 2m * e30.PlannedSlipTicks * src.TickSize * src.PointValue;
        var skip = parts[2] == "stress" ? run.Config.StressDays.ToHashSet() : null;
        var by = m.Kinds.SelectMany(k => cands.GetValueOrDefault(k) ?? new()).Where(t => skip is null || !skip.Contains(t.Day)).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        var md = new E30ModelDef(m.Key, m.Kinds.Contains("OIP-P") ? "B" : "A", "R0", 3, 0m);
        var cfg = E30Cfg(LtOpenLoss.OpenSure, E30Risk(md, plannedCost, e30.MaxContracts), plannedCost, src.PointValue, slip, src.TickSize, keep: true);
        int end = i; while (end < days.Count && string.CompareOrdinal(days[end], acc.ObsLimit) <= 0) end++;
        var r = LucidTraderEngine.Run(run.Profile, days, by, i, cfg, end);
        var res = new List<MoneyDayRow>(); decimal cum = 0m;
        var rec = acc.Payouts.ToList();
        foreach (var d in r.Days ?? Array.Empty<LtDay>())
        {
            cum = rec.Where(p => string.CompareOrdinal(p.Receipt, d.Day) <= 0).Sum(p => p.Trader);
            res.Add(new MoneyDayRow(d.Day, d.Phase, d.Trades, d.DayPnl + d.Payout, d.Balance, d.Mll, d.Payout, cum, d.Event));
        }
        var st = D(start); string F(int n) => st.AddDays(n - 1).ToString("yyyy-MM-dd", Inv);
        return new MoneyAccountView(key, m.Label, start, acc, res, F(30), F(60), F(90), F(120));
    }

    // ---------------- Vorwärtstest: Inventar, Stichtag, Ledger (jede Session genau einmal)

    public sealed record ForwardLedgerEntry(string Session, string Day, string Fingerprint, string RegisteredUtc, string Status, string Reason, int Trades);

    /// <summary>Trägt eine Session genau einmal ein. Gleicher Fingerabdruck → unverändert; abweichender → abgelehnt (kein Duplikat, kein stilles Überschreiben).</summary>
    public static (List<ForwardLedgerEntry> Ledger, string Result) ForwardRegister(List<ForwardLedgerEntry> ledger, ForwardLedgerEntry e)
    {
        var old = ledger.FirstOrDefault(x => x.Session == e.Session && x.Day == e.Day);
        if (old is null) return (ledger.Append(e).OrderBy(x => x.Day, StringComparer.Ordinal).ThenBy(x => x.Session, StringComparer.Ordinal).ToList(), "neu");
        if (old.Fingerprint == e.Fingerprint) return (ledger, "unverändert");
        return (ledger, "abgelehnt: andere Daten für bereits gespeicherte Session");
    }

    private ForwardState ForwardInventory(MoneyConfigFile cf, List<string> researchDays)
    {
        var freeze = DateTimeOffset.Parse(cf.FreezeUtc, Inv);
        var entries = new List<ForwardEntry>();
        var lastNy = Sessions("MNQ").Where(s => s.W.Key == "NewYork").Max(s => DayOf(s))!;
        var lastLd = Sessions("MNQ").Where(s => s.W.Key == "London").Max(s => DayOf(s))!;
        int research = Sessions("MNQ").Count;
        var freshPath = Path.Combine(Path.GetDirectoryName(_candleDir)!, "candles-fresh", "days.json");
        var haveNy = Sessions("MNQ").Where(s => s.W.Key == "NewYork").Select(DayOf).ToHashSet();
        var rawNy = new HashSet<string>();
        if (File.Exists(freshPath))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(freshPath));
            var fresh = doc.RootElement.GetProperty("days").EnumerateArray().Select(x => (S: x.GetProperty("session").GetString()!, D: x.GetProperty("day").GetString()!,
                Used: x.TryGetProperty("used", out var u) && u.ValueKind == JsonValueKind.True, Ex: x.TryGetProperty("excluded", out var ex) && ex.ValueKind == JsonValueKind.String ? ex.GetString() : null,
                Src: x.GetProperty("sources").EnumerateArray().Select(s => (K: s.GetProperty("kind").GetString() ?? "", M: s.TryGetProperty("minutes", out var mm) && mm.ValueKind == JsonValueKind.Number ? mm.GetInt32() : (int?)null,
                    R: s.TryGetProperty("raw", out var rr) && rr.ValueKind == JsonValueKind.True)).ToList())).ToList();
            foreach (var f in fresh.Where(f => f.S == "NewYork" && f.Used)) rawNy.Add(f.D);
            foreach (var f in fresh.Where(f => string.CompareOrdinal(f.D, f.S == "NewYork" ? lastNy : lastLd) > 0).OrderBy(f => f.D, StringComparer.Ordinal).ThenBy(f => f.S))
            {
                var best = f.Src.OrderByDescending(s => s.R).ThenByDescending(s => s.M ?? 0).FirstOrDefault();
                bool afterFreeze = D(f.D) > freeze.UtcDateTime.Date;
                string cls = afterFreeze ? "echte neue Session (nach dem Freeze)" : f.Ex is { } e0 && e0.StartsWith("2:", StringComparison.Ordinal)
                    ? "bereits für Forschung verwendet" : "historisch vor dem Freeze vorhanden, für B/R0 bisher unangesehen";
                // Voraussetzungen: Rohpreise, ≥ 95 % Minuten, NY-Vortagsprofil (vorherige NY-Session mit Footprint) für das NY-POC-Level
                var prevNy = Enumerable.Range(1, 5).Select(k => D(f.D).AddDays(-k)).First(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToString("yyyy-MM-dd", Inv);
                bool prevProfile = haveNy.Contains(prevNy) && File.Exists(Path.Combine(_footprintDir, $"NewYork_{prevNy}.json.gz"));
                string reason = cls == "bereits für Forschung verwendet" ? $"gesperrt: {f.Ex}"
                    : f.Ex is { } ex2 ? $"gesperrt: {ex2}"
                    : !prevProfile ? $"gesperrt: NY-Vortagsprofil {prevNy} fehlt (kein NY-POC ohne vollständige Vortags-Session mit Footprint; nichts erfunden)"
                    : "auswertbar";
                entries.Add(new ForwardEntry(f.S, f.D, cls, reason == "auswertbar" ? "auswertbar" : "gesperrt", reason, best.K, best.M, best.R, 0));
            }
        }
        // ATAS-Mitschnitte nach dem letzten Inventar ohne extrahierte Kerzen
        var cap = Path.Combine(RepoRoot, "artifacts", "atas-capture");
        if (Directory.Exists(cap))
            foreach (var d in Directory.GetDirectories(cap).Select(Path.GetFileName).Where(n => n is { Length: 15 } && string.CompareOrdinal(n, "20261205") > 0).OrderBy(n => n))
                entries.Add(new ForwardEntry("?", $"{d![..4]}-{d[4..6]}-{d[6..8]}", D($"{d[..4]}-{d[4..6]}-{d[6..8]}") > freeze.UtcDateTime.Date ? "echte neue Session (nach dem Freeze)" : "historisch vor dem Freeze vorhanden",
                    "gesperrt", $"Mitschnitt {d}: Beginn {d[9..11]}:{d[11..13]} UTC liegt außerhalb London 08:00–11:00 / NY 09:30–12:00; keine extrahierten Rohpreis-Kerzen", "ATAS-Live-Mitschnitt", null, null, 0));
        // Ledger: jede Session genau einmal
        var ledgerPath = Path.Combine(Path.GetDirectoryName(_candleDir)!, "forward", "ledger.json");
        Directory.CreateDirectory(Path.GetDirectoryName(ledgerPath)!);
        var ledger = File.Exists(ledgerPath) ? JsonSerializer.Deserialize<List<ForwardLedgerEntry>>(File.ReadAllText(ledgerPath), Json) ?? new() : new();
        foreach (var e in entries.Where(e => e.Session != "?"))
        {
            string fpr = $"{e.Source}|{e.Minutes}|{e.Raw}|{e.Status}";
            (ledger, _) = ForwardRegister(ledger, new ForwardLedgerEntry(e.Session, e.Day, fpr, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), e.Status, e.Reason, e.Trades));
        }
        File.WriteAllText(ledgerPath, JsonSerializer.Serialize(ledger, Json));
        int fresh0 = entries.Count(e => e.Status == "auswertbar" && e.Class.StartsWith("echte", StringComparison.Ordinal));
        var nextNy = Enumerable.Range(1, 7).Select(k => freeze.UtcDateTime.Date.AddDays(k)).Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).Take(2).ToList();
        string call = $"Zwei aufeinanderfolgende NY-Sessions mitschneiden (Vortagsprofil + Handelstag), z. B.: " +
            $"powershell -ExecutionPolicy Bypass -File research\\atas-live-bridge\\capture-session.ps1 -Session NewYork -Date {nextNy[0]:yyyy-MM-dd}  und danach  -Session London -Date {nextNy[1]:yyyy-MM-dd}  sowie  -Session NewYork -Date {nextNy[1]:yyyy-MM-dd} " +
            "(MNQ-Chart Scale 1 mit Bridge für Rohpreise und Footprint). Danach Kerzen/Footprint extrahieren und POST /api/backtest/ofv2/money/run erneut aufrufen – bereits eingetragene Sessions bleiben unverändert.";
        return new ForwardState(cf.FreezeUtc, lastNy, lastLd, research, entries, fresh0, 0, call, Path.GetRelativePath(RepoRoot, ledgerPath));
    }
}
