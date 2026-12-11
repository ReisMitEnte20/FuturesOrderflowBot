using System.Globalization;
using System.Text.Json;

namespace TradingBot.Backtesting.PropFirm;

// LucidFlex-50K-Simulator (docs/LUCIDFLEX_50K_RULES.md): Evaluation und Funded als getrennte Phasen auf einer festen, chronologischen Tradefolge.
// MLL = End-of-Day-Trailing (höchster Tagesschluss − 2.000, gesperrt bei Start + 100) – kein Intraday-Trailing. DLL = Soft Breach (Rest des Tages gesperrt),
// MLL = Hard Breach (Konto verloren). Offene Verluste: wahlweise intraday über den MAE des Trades (konservativ) oder nur realisiert – die Dokumentation
// legt das nicht fest. Nur Simulation – keine Orders, keine Verbindung zu einem Konto.

public sealed record PropScalingTier(decimal FromProfit, int MaxMicros);

public sealed record PropFirmProfile(string Id, string Name, string Source, decimal StartBalance, decimal ProfitTarget, decimal MaxLossLimit, decimal LockedMllOffset,
    decimal? DailyLossLimit, bool DailyLossInFunded, decimal ConsistencyPct, int MinTradingDays, int MaxMicrosEval, decimal ProfitSplit, int QualifyingDays,
    decimal MinDayProfit, decimal MinPayout, decimal MaxPayoutPct, decimal MaxPayout, int MaxPayouts, IReadOnlyList<PropScalingTier> Scaling)
{
    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
    public static PropFirmProfile Load(string path) => JsonSerializer.Deserialize<PropFirmProfile>(File.ReadAllText(path), Opt)
        ?? throw new InvalidOperationException($"Prop-Firm-Profil {path} ist leer.");
    public decimal LockedMll => StartBalance + LockedMllOffset;
    public decimal InitialTrailBalance => LockedMll + MaxLossLimit;
    public decimal TargetBalance => StartBalance + ProfitTarget;
    public int FundedMaxMicros(decimal profit) => Scaling.Where(s => profit >= s.FromProfit).Select(s => s.MaxMicros).DefaultIfEmpty(Scaling.Min(s => s.MaxMicros)).Max();

    // ---- LucidPro (docs/LUCID_EVAL30_FREEZE.md, Abschnitt 3). Ohne Angabe gelten die Flex-Regeln unverändert.
    /// <summary>"Flex" (Standard) oder "Pro" (andere Auszahlungsregeln im Funded).</summary>
    public string Product { get; init; } = "Flex";
    /// <summary>Consistency in der Evaluation (Flex ja, Pro nein).</summary>
    public bool EvalConsistency { get; init; } = true;
    /// <summary>Pro Funded: ab Tagesschluss-Hoch ≥ InitialTrailBalance DLL = max(DLL; Anteil × höchster Tagesschluss-Gewinn).</summary>
    public decimal? ScaleDllPct { get; init; }
    /// <summary>Pro Funded: Kontostand, der nach einer Auszahlung mindestens bleiben muss.</summary>
    public decimal? PayoutBufferBalance { get; init; }
    /// <summary>Pro Funded: Mindestgewinn je Auszahlungszyklus.</summary>
    public decimal MinCycleProfit { get; init; }
    /// <summary>Pro Funded: Höchstbetrag je Auszahlung (letzter Wert gilt für alle weiteren).</summary>
    public decimal[]? PayoutCaps { get; init; }
    /// <summary>Consistency-Anteil für die Evaluation; ohne Consistency so groß, dass nur das Ziel zählt.</summary>
    public decimal EvalConsistencyPct => EvalConsistency ? ConsistencyPct : 1_000_000m;
}

/// <summary>Ein Trade für 1 Kontrakt (Netto nach Gebühren/Slippage), MAE in Punkten bis zum Ausstieg.</summary>
public sealed record PropTrade(int Id, string Day, string Session, DateTimeOffset EntryUtc, DateTimeOffset ExitUtc, decimal Net1, decimal Fees1, decimal MaePoints, bool Ambiguous);

public sealed record PropSimOptions(int Micros, bool OpenLoss, decimal PointValue);

/// <summary>Consistency nach einem Handelstag: bester Tag / Gesamtgewinn; Gesamtgewinn ≤ 0 → Prozent n. a.</summary>
public sealed record ConsistencyView(decimal TotalProfit, decimal BestDay, decimal? Pct, decimal MissingToTarget, decimal ExtraForConsistency, decimal RequiredProfit, int TradingDays)
{
    public static ConsistencyView Of(decimal totalProfit, decimal bestDay, int days, decimal target, decimal pct)
    {
        decimal required = Math.Max(target, bestDay > 0 ? Math.Round(bestDay / pct, 2) : 0m);
        return new(totalProfit, bestDay, totalProfit > 0 ? Math.Round(bestDay / totalProfit * 100m, 1) : null, Math.Max(0m, target - totalProfit), required - target,
            required, days);
    }
}

public sealed record PropDay(string Day, string Phase, int Trades, int Skipped, decimal DayStart, decimal DayPnl, decimal Balance, decimal IntradayLow, decimal HighEod, decimal Mll,
    decimal? DllLevel, ConsistencyView? Consistency, int QualDays, decimal CycleNet, decimal PossiblePayout, decimal Payout, int MaxMicros, string? Event, string? Breach, bool Uncertain);

public sealed record PropBreach(string Day, string Phase, string Kind, DateTimeOffset At, int TradeId, decimal Level, bool Uncertain, string Text);

public sealed record PropSimResult(string Start, string EvalStatus, string? EvalEnd, int EvalTradingDays, int EvalCalendarDays, int EvalTrades, int DllHitsEval,
    bool ConsistencyBlocked, int ConsistencyBlockedDays, bool MinDaysBlocked, decimal MaxProfitEval, decimal MinBufferEval, bool EvalUncertain, string? EvalNote,
    string FundedStatus, string? FundedEnd, int FundedDays, int FundedTrades, int Payouts, decimal PayoutGross, decimal PayoutTrader, string? FirstPayoutDay, int DllHitsFunded,
    bool FundedUncertain, decimal FundedFinalBalance, IReadOnlyList<PropDay> Days, IReadOnlyList<PropBreach> Breaches);

public static class LucidFlexSimulator
{
    public const string Passed = "bestanden", Failed = "verloren", Incomplete = "unvollständig", Live = "5 Auszahlungen → Live (nicht simuliert)", NotStarted = "nicht erreicht";
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string U(decimal x) => x.ToString("#,##0.00", De);

    private sealed class Acc
    {
        public decimal Start, Balance, HighEod; public bool Locked;
        public Acc(decimal start) { Start = start; Balance = start; HighEod = start; }
        public decimal Mll(PropFirmProfile p) => Locked ? p.LockedMll : Math.Min(HighEod - p.MaxLossLimit, p.LockedMll);
        public void EndOfDay(PropFirmProfile p) { HighEod = Math.Max(HighEod, Balance); if (HighEod >= p.InitialTrailBalance) Locked = true; }
    }

    private enum DayOutcome { Ok, Hard }

    /// <summary>Ein Handelstag auf einem Konto. Liefert Hard Breach, sonst Ok; DLL sperrt nur den Rest des Tages.</summary>
    private static (DayOutcome O, PropDay Row, PropBreach? Br, int DllHit) Day(PropFirmProfile p, Acc a, string day, string phase, IReadOnlyList<PropTrade> trades,
        int micros, bool openLoss, decimal pv, bool dllOn, Func<decimal, int> maxMicros)
    {
        decimal dayStart = a.Balance, mll = a.Mll(p), low = a.Balance;
        decimal? dll = dllOn && p.DailyLossLimit is { } d ? dayStart - d : null;
        int n = 0, skipped = 0, dllHit = 0; bool stopped = false, uncertain = false; string? ev = null, breach = null; PropBreach? br = null;
        int cap = maxMicros(a.Balance - a.Start);
        int q = Math.Min(micros, cap);
        foreach (var t in trades)
        {
            if (stopped) { skipped++; continue; }
            n++;
            decimal net = t.Net1 * q, worst = a.Balance + (openLoss ? -t.MaePoints * pv * q : Math.Min(0m, net));
            low = Math.Min(low, worst);
            decimal stopLevel = dll is { } dl ? Math.Max(mll, dl) : mll;
            if (worst <= stopLevel)
            {
                bool viaOpen = openLoss && a.Balance + net > stopLevel;           // realisiert wäre nichts verletzt worden
                bool unc = viaOpen || t.Ambiguous;
                if (stopLevel == mll && (dll is null || mll >= dll))
                {
                    a.Balance = mll; low = Math.Min(low, mll);
                    br = new PropBreach(day, phase, "MLL", t.ExitUtc, t.Id, mll, unc, $"Max Loss Limit {U(mll)} erreicht{(viaOpen ? " (offener Verlust, MAE)" : "")} – Konto verloren");
                    breach = "MLL"; uncertain |= unc; ev = br.Text;
                    return (DayOutcome.Hard, Row(), br, dllHit);
                }
                // offen: Liquidation an der Grenze; nur realisiert: der Trade schließt vollständig, danach ist der Tag gesperrt
                a.Balance = openLoss ? dll!.Value : a.Balance + net; stopped = true; dllHit = 1; uncertain |= unc; breach = "DLL";
                br = new PropBreach(day, phase, "DLL", t.ExitUtc, t.Id, dll!.Value, unc, $"Daily Loss Limit {U(dll!.Value)} erreicht{(viaOpen ? " (offener Verlust, MAE)" : "")} – Rest des Tages gesperrt");
                ev = br.Text;
                if (a.Balance <= mll)
                {
                    a.Balance = mll;
                    br = new PropBreach(day, phase, "MLL", t.ExitUtc, t.Id, mll, unc, $"Max Loss Limit {U(mll)} erreicht (realisierter Verlust über die Tagesgrenze hinaus) – Konto verloren");
                    breach = "MLL"; ev = br.Text;
                    return (DayOutcome.Hard, Row(), br, dllHit);
                }
                continue;
            }
            a.Balance += net;
        }
        return (DayOutcome.Ok, Row(), br, dllHit);
        PropDay Row() => new(day, phase, n, skipped, dayStart, a.Balance - dayStart, a.Balance, low, a.HighEod, mll, dll, null, 0, 0, 0, 0, q, ev, breach, uncertain);
    }

    /// <summary>
    /// Ein neues Konto ab <paramref name="startIndex"/> (Index in <paramref name="days"/>): Evaluation bis bestanden/verloren/Datenende,
    /// danach (nur wenn bestanden) ein neues Funded-Konto ab dem nächsten Handelstag.
    /// </summary>
    public static PropSimResult Run(PropFirmProfile p, IReadOnlyList<string> days, IReadOnlyDictionary<string, List<PropTrade>> byDay, int startIndex, PropSimOptions o, bool keepDays = true)
    {
        var rows = new List<PropDay>(); var breaches = new List<PropBreach>();
        var empty = new List<PropTrade>();
        // ---------------- Evaluation
        var a = new Acc(p.StartBalance);
        int tradingDays = 0, cal = 0, trades = 0, dllE = 0, consDays = 0; decimal best = 0m, maxProfit = 0m, minBuf = decimal.MaxValue;
        bool consBlocked = false, minBlocked = false, uncE = false; string status = Incomplete; string? end = null, note = null;
        int i = startIndex;
        for (; i < days.Count; i++)
        {
            cal++;
            var dts = byDay.TryGetValue(days[i], out var l) ? l : empty;
            var (oc, row, br, hit) = Day(p, a, days[i], "Evaluation", dts, o.Micros, o.OpenLoss, o.PointValue, p.DailyLossLimit is not null, _ => p.MaxMicrosEval);
            trades += row.Trades; dllE += hit;
            if (br is not null) { breaches.Add(br); uncE |= br.Uncertain && br.Kind == "MLL"; }
            minBuf = Math.Min(minBuf, row.IntradayLow - row.Mll);
            if (oc == DayOutcome.Hard)
            {
                status = Failed; end = days[i]; note = br!.Text;
                if (keepDays) rows.Add(row with { Consistency = ConsistencyView.Of(a.Balance - p.StartBalance, best, tradingDays, p.ProfitTarget, p.ConsistencyPct) });
                break;
            }
            if (row.Trades > 0) { tradingDays++; best = Math.Max(best, row.DayPnl); }
            a.EndOfDay(p);
            decimal profit = a.Balance - p.StartBalance; maxProfit = Math.Max(maxProfit, profit);
            var cv = ConsistencyView.Of(profit, best, tradingDays, p.ProfitTarget, p.ConsistencyPct);
            string? ev = row.Event;
            bool pass = tradingDays >= p.MinTradingDays && profit >= cv.RequiredProfit;
            if (!pass && profit >= p.ProfitTarget)
            {
                if (profit < cv.RequiredProfit) { consBlocked = true; consDays++; ev = Join(ev, $"Ziel erreicht, Consistency {cv.Pct:0.#} % > {p.ConsistencyPct * 100:0} % – erforderlich {U(cv.RequiredProfit)}"); }
                if (tradingDays < p.MinTradingDays) { minBlocked = true; ev = Join(ev, $"erst {tradingDays} von {p.MinTradingDays} Handelstagen"); }
            }
            if (pass) ev = Join(ev, $"Evaluation bestanden: Gewinn {U(profit)} ≥ {U(cv.RequiredProfit)}, {tradingDays} Handelstage");
            if (keepDays) rows.Add(row with { HighEod = a.HighEod, Consistency = cv, Event = ev });
            if (pass) { status = Passed; end = days[i]; break; }
        }
        if (minBuf == decimal.MaxValue) minBuf = 0m;
        // ---------------- Funded (neues Konto, nächster Handelstag)
        string fStatus = NotStarted; string? fEnd = null, firstPayout = null; int fDays = 0, fTrades = 0, payouts = 0, dllF = 0; decimal gross = 0m, trader = 0m; bool uncF = false;
        var f = new Acc(p.StartBalance);
        if (status == Passed)
        {
            fStatus = Incomplete;
            int qual = 0; decimal cycleNet = 0m;
            for (int j = i + 1; j < days.Count; j++)
            {
                fDays++;
                var dts = byDay.TryGetValue(days[j], out var l) ? l : empty;
                var (oc, row, br, hit) = Day(p, f, days[j], "Funded", dts, o.Micros, o.OpenLoss, o.PointValue, p.DailyLossLimit is not null && p.DailyLossInFunded, p.FundedMaxMicros);
                fTrades += row.Trades; dllF += hit;
                if (br is not null) { breaches.Add(br); uncF |= br.Uncertain && br.Kind == "MLL"; }
                if (oc == DayOutcome.Hard) { fStatus = Failed; fEnd = days[j]; if (keepDays) rows.Add(row with { QualDays = qual, CycleNet = cycleNet }); break; }
                cycleNet += row.DayPnl;
                if (row.Trades > 0 && row.DayPnl >= p.MinDayProfit) qual++;
                f.EndOfDay(p);
                decimal profit = f.Balance - f.Start;
                decimal possible = Math.Floor(Math.Min(p.MaxPayout, Math.Max(0m, profit) * p.MaxPayoutPct) * 100m) / 100m;
                decimal paid = 0m; string? ev = row.Event;
                if (qual >= p.QualifyingDays && cycleNet > 0 && possible >= p.MinPayout)
                {
                    paid = possible; f.Balance -= paid; f.Locked = true; payouts++; gross += paid; trader += paid * p.ProfitSplit; firstPayout ??= days[j];
                    ev = Join(ev, $"Auszahlung {payouts}: {U(paid)} (Trader {U(paid * p.ProfitSplit)}) – MLL fest bei {U(p.LockedMll)}, qualifizierende Tage zurückgesetzt");
                    qual = 0; cycleNet = 0m;
                }
                else if (qual >= p.QualifyingDays && possible < p.MinPayout) ev = Join(ev, $"{qual} qualifizierende Tage, mögliche Auszahlung {U(possible)} < Minimum {U(p.MinPayout)}");
                else if (qual >= p.QualifyingDays && cycleNet <= 0) ev = Join(ev, "qualifizierende Tage erreicht, aber Zyklus-Netto ≤ 0");
                if (keepDays) rows.Add(row with { Balance = f.Balance, HighEod = f.HighEod, QualDays = qual, CycleNet = cycleNet, PossiblePayout = paid > 0 ? 0 : possible, Payout = paid, Event = ev });
                if (payouts >= p.MaxPayouts) { fStatus = Live; fEnd = days[j]; break; }
            }
        }
        return new PropSimResult(days[startIndex], status, end, tradingDays, cal, trades, dllE, consBlocked, consDays, minBlocked, maxProfit, minBuf, uncE, note,
            fStatus, fEnd, fDays, fTrades, payouts, gross, Math.Round(trader, 2), firstPayout, dllF, uncF, f.Balance, rows, breaches);
    }

    private static string Join(string? a, string b) => string.IsNullOrEmpty(a) ? b : a + " · " + b;
}
