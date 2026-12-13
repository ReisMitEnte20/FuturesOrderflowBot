using System.Globalization;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.Alpha;

/// <summary>CLAUDE-CASH-01: reine Geldhelfer (modellierte Eingänge, Stichtage, Abschnitte, volle Kalendermonate). Fehlend ≠ 0; nach Verlust bekannte Nullen;
/// nach der 5. Auszahlung (Live, nicht simuliert) unbekannt; Eingänge nach Datenende liegen außerhalb jedes bekannten Fensters.</summary>
public static class AlphaCash
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static DateTime D(string d) => DateTime.ParseExact(d, "yyyy-MM-dd", Inv);

    public sealed record Pay(int No, string Request, string Receipt, decimal Gross, decimal Trader, int FundedDay);
    public sealed record Chain(string Start, bool Fair60, string ObsLimit, string? PassDay, int? PassCal, string? FundedStart, List<string> QualDays, List<Pay> Payouts,
        string? EvalLost, string? FundedLost, string? Live, string EndState, string? PathHash,
        bool A003Counted, bool A003Observable, bool A003Payout, bool OldKnown60, bool OldPaid60, List<LtTaken> Taken);

    public const int ReceiptBusinessDays = 2, FundedObsDays = 60;
    public static readonly int[] Bins = { 30, 60, 90, 120 };

    /// <summary>Datum + n Werktage (Mo–Fr, Feiertage nicht berücksichtigt) – wie Referenz-Geldmodell.</summary>
    public static DateTime AddBusinessDays(DateTime d, int n)
    {
        var x = d;
        while (n > 0) { x = x.AddDays(1); if (x.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) n--; }
        return x;
    }

    public static decimal Median(IEnumerable<decimal> xs)
    {
        var l = xs.OrderBy(v => v).ToList();
        if (l.Count == 0) return 0m;
        decimal pos = 0.5m * (l.Count - 1); int lo = (int)Math.Floor(pos); int hi = Math.Min(l.Count - 1, lo + 1);
        return Math.Round(l[lo] + (l[hi] - l[lo]) * (pos - lo), 2);
    }

    /// <summary>Eingänge je 30-Tage-Abschnitt ab Kauf (bzw. ab Funded-Start). Bekannt, wenn Abschnittsende ≤ Grenze oder Konto vorher verloren; nach „Live“ unbekannt.</summary>
    private static DateTime? LostDay(Chain c) => c.EvalLost is { } e ? D(e) : c.FundedLost is { } f ? D(f) : null;
    /// <summary>Nach einem Verlust zählt nur, was vor dem Verlusttag beantragt war (dann bereits fällig); spätere Zahlungen gibt es nicht.</summary>
    private static bool Due(Chain c, Pay p) => LostDay(c) is not { } l || D(p.Request) <= l;

    public static decimal? BinReceived(Chain c, DateTime from, int k)
    {
        var a = from.AddDays(30 * (k - 1)); var b = from.AddDays(30 * k - 1);
        DateTime? lost = c.EvalLost is { } e ? D(e) : c.FundedLost is { } f ? D(f) : null;
        bool known = (b <= D(c.ObsLimit) || (lost is { } l && l <= b)) && !(c.Live is { } lv && D(lv) < b);
        if (!known) return null;
        return c.Payouts.Where(p => Due(c, p) && D(p.Receipt) >= a && D(p.Receipt) <= b).Sum(p => p.Trader);
    }

    public static decimal? CumReceived(Chain c, DateTime from, int h)
    {
        var cut = from.AddDays(h - 1);
        DateTime? lost = c.EvalLost is { } e ? D(e) : c.FundedLost is { } f ? D(f) : null;
        bool known = (lost is { } l && l <= cut) || !(cut > D(c.ObsLimit) || (c.Live is { } lv && D(lv) < cut));
        return known ? c.Payouts.Where(p => Due(c, p) && D(p.Receipt) <= cut).Sum(p => p.Trader) : null;
    }

    /// <summary>Volle Kalendermonate im beobachteten Zeitraum [Start, Grenze] (bzw. bis Verlust: danach bekannte Nullmonate bis zur Grenze); angebrochene Monate zählen nicht.</summary>
    public static List<(string Month, decimal Received)> FullMonths(Chain c, bool fromFunded)
    {
        var res = new List<(string, decimal)>();
        if (fromFunded && c.FundedStart is null) return res;
        var from = D(fromFunded ? c.FundedStart! : c.Start); var lim = D(c.ObsLimit);
        var m = new DateTime(from.Year, from.Month, 1); if (m < from) m = m.AddMonths(1);
        for (; m.AddMonths(1).AddDays(-1) <= lim; m = m.AddMonths(1))
        {
            var me = m.AddMonths(1).AddDays(-1);
            if (c.Live is { } lv && D(lv) < me) break;
            res.Add((m.ToString("yyyy-MM", Inv), c.Payouts.Where(p => Due(c, p) && D(p.Receipt) >= m && D(p.Receipt) <= me).Sum(p => p.Trader)));
        }
        return res;
    }

}
