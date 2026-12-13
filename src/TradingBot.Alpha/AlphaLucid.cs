using System.Globalization;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.Alpha;

/// <summary>Konto eines Starts: Status je Stichtag (Kalendertage ab Start), Bestehens-/Verlusttag, Funded-Ergebnis.</summary>
public sealed record AlphaAccount(string Start, bool Fair60, string ObservedTo, Dictionary<string, string> Status, string? PassDay, int? PassCal, string? LostDay, int? LostCal,
    string? BlockReason, decimal ProfitEnd, decimal BestDayEnd, int Trades, string Funded, string? FirstPayoutDay, decimal PayoutTrader60);

public sealed record AlphaCount(int N, int Passed, int Lost, int Blocked, int Open, int NoData);

/// <summary>Lucid-Ergebnis einer Konfiguration: Zählungen je Stichtag und Perspektive („alle“ beobachteten Starts, „fair60“ = vollständig vergleichbare Starts,
/// „nicht überlappend“ = jeder 30. Kalendertag ab dem ersten Start) plus Konten.</summary>
public sealed record AlphaLucidResult(string Product, int Contracts, Dictionary<string, Dictionary<string, AlphaCount>> Counts, List<AlphaAccount> Accounts, int FundedObservable,
    int FundedPayout, int FundedLostBefore, int FundedUndecided, List<AlphaDayCount> DecisiveDays);

public sealed record AlphaDayCount(string Day, int Count);

/// <summary>
/// Kontorechnung wie der Referenzlauf E60 (docs/LUCID_E60_REGISTER.md): dieselben ergebnisunabhängigen Starts (30 Tage lückenlos beobachtbar), ein durchgehender
/// Kontolauf je Start bis zur Beobachtungsgrenze (Tag vor der nächsten Datenlücke bzw. Datenende), Status je Stichtag, Funded nur auf späteren lückenlosen Daten.
/// Offener Verlust „OpenSure“ (Hauptwert der Referenz), Consistency C0, Auszahlung P0. Nur Simulation.
/// </summary>
public static class AlphaLucid
{
    public static readonly int[] Horizons = { 7, 14, 21, 30, 45, 60, 90 };
    public const string SPassed = "bestanden", SLost = "verloren", SBlocked = "zuletzt risikoblockiert", SOpen = "offen", SNoData = "Daten fehlen";
    private static readonly HashSet<string> RiskCodes = new() { "WAITING_FOR_SETUP", "ACCOUNT_VETO" };
    public const int FundedObsDays = 60, MaxContracts = 30;

    private static DateTime D(string d) => DateTime.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static List<int> Starts(IReadOnlyList<string> days, int h, IEnumerable<string> gapDays)
    {
        var gaps = gapDays.Select(D).ToList(); var last = D(days[^1]); var res = new List<int>();
        for (int i = 0; i < days.Count; i++)
        {
            var s = D(days[i]); var end = s.AddDays(h - 1);
            if (end > last || gaps.Any(g => g >= s && g <= end)) continue;
            res.Add(i);
        }
        return res;
    }

    public static int End(IReadOnlyList<string> days, int start, int h)
    {
        var cut = D(days[start]).AddDays(h - 1); int j = start;
        while (j < days.Count && D(days[j]) <= cut) j++;
        return j;
    }

    public static (DateTime Limit, string Why) ObsLimit(DateTime start, DateTime lastDay, IEnumerable<DateTime> gaps)
    {
        var g = gaps.Where(x => x > start).OrderBy(x => x).FirstOrDefault();
        if (g != default && g.AddDays(-1) < lastDay) return (g.AddDays(-1), $"Datenlücke {g:dd.MM.yyyy}");
        return (lastDay, $"Datenende {lastDay:dd.MM.yyyy}");
    }

    public static string StatusAt(DateTime start, int h, DateTime obsLimit, string? passDay, string? lostDay, bool blocked)
    {
        var cut = start.AddDays(h - 1);
        if (passDay is { } p && D(p) <= cut) return SPassed;
        if (lostDay is { } l && D(l) <= cut) return SLost;
        if (cut > obsLimit) return SNoData;
        return blocked ? SBlocked : SOpen;
    }

    public static LtConfig Config(AlphaRunner run, AlphaSpec spec, decimal plannedCost) =>
        new(LtOpenLoss.OpenSure, new LtRisk(spec.Sizing ?? "R0", spec.Contracts, Budget: spec.RiskBudget ?? 250m, CostPerContract: plannedCost, MaxContracts: MaxContracts), "C0", StopWhenPassed: true, Payout: "P0",
            PointValue: run.Instrument.PointValue, SlipCost1: 2m * spec.SlipTicks * run.Instrument.TickSize * run.Instrument.PointValue, Control: run.Rules(spec, plannedCost));

    public static AlphaLucidResult Run(AlphaRunner run, AlphaSpec spec, List<LtTrade> cands, PropFirmProfile profile, decimal plannedCost)
    {
        var days = run.Data.Days; var gapDays = run.Data.GapDays; var gaps = gapDays.Select(D).ToList(); var lastD = D(days[^1]);
        var by = AlphaRunner.ByDay(cands);
        var cfg = Config(run, spec, plannedCost);
        var starts = Starts(days, 30, gapDays);
        var fair = Starts(days, 60, gapDays).ToHashSet();
        int maxH = Horizons.Max();
        var accounts = new List<AlphaAccount>();
        int fObs = 0, fPay = 0, fLost = 0, fUnd = 0;
        var decisive = new Dictionary<string, int>();
        foreach (var i in starts)
        {
            var st = D(days[i]);
            var (lim, _) = ObsLimit(st, lastD, gaps);
            var stop = st.AddDays(maxH - 1) < lim ? st.AddDays(maxH - 1) : lim;
            int end = i; while (end < days.Count && D(days[end]) <= stop) end++;
            var r = LucidTraderEngine.Run(profile, days, by, i, cfg, end);
            string? passDay = r.EvalStatus == LucidTraderEngine.Passed ? r.PassDay : null, lostDay = r.EvalStatus == LucidTraderEngine.Failed ? r.PassDay : null;
            var evSkips = r.Skips.Where(s => s.Phase == "Evaluation").ToList();
            var evTaken = r.Taken.Where(t => t.Phase == "Evaluation").ToList();
            bool BlockedAt(int h, out string? reason)
            {
                reason = null;
                var cut = st.AddDays(h - 1);
                var lastCand = by.Where(kv => D(kv.Key) >= st && D(kv.Key) <= cut && D(kv.Key) <= stop).SelectMany(kv => kv.Value).OrderBy(t => t.EntryUtc).LastOrDefault();
                if (lastCand is null) return false;
                var ls = evSkips.LastOrDefault(s => s.Id == lastCand.Id);
                if (ls is null || !RiskCodes.Contains(ls.Code)) return false;
                reason = $"{lastCand.Day}: {ls.Reason ?? ls.Code}";
                return true;
            }
            var status = new Dictionary<string, string>(); string? blockWhy = null;
            foreach (var h in Horizons)
            {
                bool b = BlockedAt(h, out var rw);
                status[h.ToString(CultureInfo.InvariantCulture)] = StatusAt(st, h, lim, passDay, lostDay, b);
                if (b) blockWhy = rw;
            }
            var tEnd = evTaken.GroupBy(t => t.Day).Select(g => (Day: g.Key, Net: g.Sum(t => t.Net))).ToList();
            var bestEnd = tEnd.OrderByDescending(x => x.Net).ThenBy(x => x.Day).FirstOrDefault();
            if (passDay is not null && bestEnd.Day is { } dd) decisive[dd] = decisive.GetValueOrDefault(dd) + 1;
            string funded = "–"; string? firstPay = null; decimal payT = 0m;
            if (passDay is not null)
            {
                int fs = days.ToList().IndexOf(passDay) + 1;
                var fEnd = fs < days.Count ? D(days[fs]).AddDays(FundedObsDays - 1) : DateTime.MaxValue;
                bool obs = fs < days.Count && fEnd <= lastD && !gaps.Any(g => g > D(passDay) && g <= fEnd);
                if (!obs) funded = "nicht genug Daten";
                else
                {
                    fObs++;
                    var rf = LucidTraderEngine.Run(profile, days, by, i, cfg, End(days, fs, FundedObsDays));
                    if (rf.Payouts.Count > 0) { funded = "erste Auszahlung erreicht"; firstPay = rf.Payouts[0].Day; payT = rf.PayoutTrader; fPay++; }
                    else if (rf.FundedStatus == LucidTraderEngine.Failed) { funded = "vorher verloren"; fLost++; }
                    else { funded = "unentschieden"; fUnd++; }
                }
            }
            int? Cal(string? d) => d is null ? null : (D(d) - st).Days + 1;
            accounts.Add(new AlphaAccount(days[i], fair.Contains(i), days[Math.Max(i, end - 1)], status, passDay, Cal(passDay), lostDay, Cal(lostDay), blockWhy,
                Math.Round(r.EvalFinalBalance - profile.StartBalance, 2), Math.Round(Math.Max(0m, bestEnd.Net), 2), evTaken.Count, funded, firstPay, Math.Round(payT, 2)));
        }
        var counts = new Dictionary<string, Dictionary<string, AlphaCount>>();
        var nonOverlap = new HashSet<string>();
        { DateTime? next = null; foreach (var a in accounts) { var s = D(a.Start); if (next is null || s >= next) { nonOverlap.Add(a.Start); next = s.AddDays(30); } } }
        foreach (var (view, f) in new (string, Func<AlphaAccount, bool>)[] { ("alle", _ => true), ("fair60", a => a.Fair60), ("nicht überlappend", a => nonOverlap.Contains(a.Start)) })
        {
            var l = accounts.Where(f).ToList();
            counts[view] = Horizons.ToDictionary(h => h.ToString(CultureInfo.InvariantCulture), h =>
            {
                var s = l.Select(a => a.Status[h.ToString(CultureInfo.InvariantCulture)]).ToList();
                return new AlphaCount(s.Count, s.Count(x => x == SPassed), s.Count(x => x == SLost), s.Count(x => x == SBlocked), s.Count(x => x == SOpen), s.Count(x => x == SNoData));
            });
        }
        return new AlphaLucidResult(profile.Product, spec.Contracts, counts, accounts, fObs, fPay, fLost, fUnd,
            decisive.OrderByDescending(kv => kv.Value).Take(5).Select(kv => new AlphaDayCount(kv.Key, kv.Value)).ToList());
    }
}
