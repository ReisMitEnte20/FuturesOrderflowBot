using System.Globalization;

namespace TradingBot.Backtesting.PropFirm;

// LucidFlex Intelligent Trader (docs/LUCIDFLEX_INTELLIGENT_TRADER.md): Konto-Engine für Evaluation Mode und Funded Mode auf einer festen,
// chronologischen Tradefolge (Signale/Ausstiege unverändert). Variabel sind nur VORHER festgelegte Konto-Regeln: Positionsgröße (R0–R4),
// Einstiegs-Sperren für Consistency (C0–C4), Bestehensprüfung nach jedem Trade, Auszahlungspolitik (P0–P3). Kein Martingale, kein Nachkaufen,
// keine Risikoerhöhung nach Verlusten, wegen Zeitdruck oder kurz vor dem Ziel. Laufende Trades erhalten nie eine andere Ausstiegslogik.
// Offener Verlust: Realized (nur geschlossene Trades) | OpenSure (sicher erlittener offener Verlust) | OpenMax (höchstens möglicher) | RawMae (Altwert,
// nur zur Reproduktion des Laufs lucid-20261207-000539 – enthält den Teil der Stop-Kerze nach dem Ausstieg). Nur Simulation – keine Orders.

/// <summary>Trade für 1 Kontrakt: Netto nach Gebühren/Slippage; Stopabstand RPoints ist beim Einstieg bekannt (Fill − Stop).</summary>
public sealed record LtTrade(int Id, string Day, string Session, DateTimeOffset EntryUtc, DateTimeOffset ExitUtc, bool Long, decimal Entry, decimal Stop, decimal? Target,
    decimal Exit, string ExitReason, decimal Net1, decimal Fees1, decimal RPoints, decimal MaeRawPoints, decimal OpenSurePoints, decimal OpenMaxPoints, bool Ambiguous,
    string Kind = "V1", decimal DecisionRiskPoints = 0m);

public enum LtOpenLoss { Realized, OpenSure, OpenMax, RawMae }

/// <summary>Risikomodell. R0 = feste Kontraktzahl (ohne Zusatzgrenzen, Referenz). R1–R4 = Budget/RiskPerContract mit allen Grenzen.</summary>
public sealed record LtRisk(string Model = "R0", int Contracts = 1, decimal Budget = 250m, int MaxContracts = 10, decimal CostPerContract = 2.78m,
    decimal VolMult = 1.5m, int VolLookback = 50, decimal VolFactor = 0.5m, decimal DdTrigger = 500m, decimal DdFactor = 0.5m, decimal BufferFrac = 0.25m, decimal MinLiqBuffer = 100m,
    bool SizeOnDecision = false, decimal? DayStopUsd = null)
{
    public string Label => Model switch
    {
        "R0" => $"R0 · {Contracts} MNQ fest",
        "R1" => $"R1 · {Budget:0} USD Risiko je Trade",
        "R2" => $"R2 · {Budget:0} USD, halbiert bei Stop > {VolMult:0.#}× Median",
        "R3" => $"R3 · {Budget:0} USD, halbiert ab {DdTrigger:0} USD Drawdown",
        "R4" => $"R4 · {Budget:0} USD, max. {BufferFrac * 100:0} % des Puffers",
        _ => Model,
    };
}

public sealed record LtConfig(LtOpenLoss OpenLoss, LtRisk Risk, string Consistency = "C0", decimal C2Usd = 1000m, decimal C3Usd = 600m, bool StopWhenPassed = true,
    string Payout = "P0", decimal P1Buffer = 1000m, decimal P2Buffer = 750m, int P3Interval = 10, decimal PointValue = 2m, bool KeepDetail = false, decimal SlipCost1 = 0m, LtControlRules? Control = null,
    string FlexProfitBase = "total");
// Payout: P0 = sofort Höchstbetrag · PB = sofort nur den Mindestbetrag (MinPayout) · P1 = Höchstbetrag erst, wenn danach ≥ P1Buffer Abstand zur fixen MLL bleibt ·
// P2 = Betrag so, dass P2Buffer stehen bleibt · P3 = frühestens alle P3Interval Funded-Tage.
// FlexProfitBase (nur LucidFlex, „50 % of Profit“): "total" = Kontostand − Startkapital (nach früheren Auszahlungen) · "cycle" = Gewinn seit der letzten Auszahlung.

public sealed record LtBreach(string Day, string Phase, string Kind, int TradeId, string At, decimal BalanceBefore, decimal DayStart, decimal DayPnlBefore, decimal DayHighBefore,
    decimal DayLowBefore, decimal HighEod, decimal? DllLevel, decimal MllLevel, int Qty, bool Long, decimal Entry, decimal Stop, decimal Exit, string ExitReason,
    decimal RealizedUsd, decimal OpenSureUsd, decimal OpenMaxUsd, decimal OpenUsedUsd, string Certainty, string Evidence);

public sealed record LtPayout(int No, string Day, decimal Gross, decimal Trader, decimal BalanceAfter, decimal BufferAfter, int FundedDay);

public sealed record LtDay(string Day, string Phase, int Trades, int Skipped, string? SkipReason, decimal DayStart, decimal DayPnl, decimal Balance, decimal IntradayLow,
    decimal HighEod, decimal Mll, decimal? DllLevel, decimal Profit, decimal BestDay, decimal? ConsistencyPct, decimal Required, int TradingDays, int QualDays, decimal CycleNet,
    decimal PossiblePayout, decimal Payout, int MaxQty, string Status, string Category, string? Event, string? Breach, bool Uncertain);

/// <summary>Ein Zeitpunkt im Konto-Replay (nur Bekanntes zu diesem Zeitpunkt).</summary>
public sealed record LtEvent(int Seq, string At, string Day, string Phase, string Kind, string Status, string Reason, decimal Balance, decimal Profit, decimal DayPnl,
    decimal BestDay, decimal? ConsistencyPct, decimal Required, decimal? DllLevel, decimal Mll, decimal Buffer, int TradingDays, int WinDays, int QualDays,
    int? TradeId, bool? Long, int Qty, decimal? Entry, decimal? Stop, decimal? Target, decimal? Exit, decimal? Net, decimal? RiskUsd, int MaxQty);

public sealed record LtResult(string Start, string EvalStatus, string? PassDay, string? FirstTradeDay, int EvalExchangeDays, int EvalTradingDays, int EvalTrades, int EvalSkipped,
    int DllHitsEval, bool ConsistencyBlocked, int ConsistencyWaitDays, bool MinDaysBlocked, decimal MaxProfitEval, decimal MaxDdEval, decimal MinBufferEval,
    string EvalCertainty, string? EvalNote, IReadOnlyDictionary<int, string> Milestones, IReadOnlyDictionary<string, int> DayCategories, decimal EvalCosts,
    string FundedStatus, string? FundedEnd, int FundedDays, int FundedTrades, int DllHitsFunded, decimal MaxDdFunded, string FundedCertainty,
    IReadOnlyList<LtPayout> Payouts, decimal FundedFinalBalance, decimal MinBufferAfterPayout,
    IReadOnlyList<LtBreach> Breaches, IReadOnlyList<LtDay>? Days, IReadOnlyList<LtEvent>? Events, string? FirstWinDay = null, int DaysBelowPeak = 0, int EndIndex = -1)
{
    public decimal PayoutGross => Payouts.Sum(p => p.Gross);
    public decimal PayoutTrader => Payouts.Sum(p => p.Trader);
    /// <summary>Nur mit Tagessteuerung: ausgeführte Trades (Tag, Id, Kontrakte, Netto), Konto-Vetos, Gap-Überschreitungen, Sperrgründe.</summary>
    public IReadOnlyList<LtTaken> Taken { get; init; } = Array.Empty<LtTaken>();
    public int Vetoes { get; init; }
    public int GapOverruns { get; init; }
    public IReadOnlyDictionary<string, int> Blocks { get; init; } = new Dictionary<string, int>();
    public IReadOnlyList<LtSkip> Skips { get; init; } = Array.Empty<LtSkip>();
    /// <summary>Kontostand am Ende der Evaluation (bestanden, verloren oder Stichtag).</summary>
    public decimal EvalFinalBalance { get; init; }
}

public sealed record LtTaken(string Day, string Phase, int Id, string Kind, int Qty, decimal Net);
/// <summary>Nur mit Tagessteuerung: gesperrter Kandidat (Tag, Phase, Id, Sperrcode).</summary>
public sealed record LtSkip(string Day, string Phase, int Id, string Code, string? Reason = null);

public static class LucidTraderEngine
{
    public const string Passed = LucidFlexSimulator.Passed, Failed = LucidFlexSimulator.Failed, Incomplete = LucidFlexSimulator.Incomplete,
        Live = LucidFlexSimulator.Live, NotStarted = LucidFlexSimulator.NotStarted;
    public static readonly int[] MilestoneUsd = { 500, 1000, 1500, 2000, 2500, 3000 };
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string U(decimal x) => x.ToString("#,##0.00", De);
    private static string P(decimal x) => x.ToString("0.##", De);

    private sealed class Acc
    {
        public decimal Start, Balance, HighEod, PeakBal, MaxDd; public bool Locked;
        public Acc(decimal start) { Start = start; Balance = start; HighEod = start; PeakBal = start; }
        public decimal Mll(PropFirmProfile p) => Locked ? p.LockedMll : Math.Min(HighEod - p.MaxLossLimit, p.LockedMll);
        public void EndOfDay(PropFirmProfile p) { HighEod = Math.Max(HighEod, Balance); if (HighEod >= p.InitialTrailBalance) Locked = true; }
        public void Mark(decimal low) { MaxDd = Math.Max(MaxDd, PeakBal - low); PeakBal = Math.Max(PeakBal, Balance); }
    }

    /// <summary>Stopabstände der vorherigen Trades (für R2, nur Vergangenes).</summary>
    private sealed class VolMemory
    {
        private readonly List<decimal> _r = new();
        public decimal? Median(int n) { if (_r.Count == 0) return null; var l = _r.Skip(Math.Max(0, _r.Count - n)).OrderBy(x => x).ToList(); return l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2m; }
        public void Add(decimal r) => _r.Add(r);
    }

    /// <summary>Kontraktzahl für einen Einstieg – 0 = Trade überspringen (Grund in <paramref name="why"/>). Nie größer wegen Verlusten oder Zeitdruck.</summary>
    public static int Size(LtRisk rk, LtTrade t, decimal balance, decimal mll, decimal? dll, decimal ddFromPeak, decimal? volMedian, int propCap, decimal pv, out decimal riskUsd, out string? why)
    {
        why = null;
        // Eval30 (SizeOnDecision): Stopweite ab Signalkurs – zum Entscheidungszeitpunkt bekannt; der Fill (nächstes Open) noch nicht.
        decimal perContract = (rk.SizeOnDecision ? t.DecisionRiskPoints : t.RPoints) * pv + rk.CostPerContract;
        if (rk.Model == "R0")
        {
            int q0 = Math.Min(rk.Contracts, propCap);
            riskUsd = perContract * q0;
            if (q0 < 1) { why = "Positionslimit 0"; return 0; }
            return q0;
        }
        decimal budget = rk.Budget;
        if (rk.Model == "R2" && volMedian is { } m && m > 0 && t.RPoints > rk.VolMult * m) budget *= rk.VolFactor;
        if (rk.Model == "R3" && ddFromPeak >= rk.DdTrigger) budget *= rk.DdFactor;
        decimal toLimit = balance - Math.Max(mll, dll ?? decimal.MinValue);
        if (rk.Model == "R4") budget = Math.Min(budget, Math.Max(0m, toLimit) * rk.BufferFrac);
        // harte Grenzen: Tagesbudget bis DLL, Puffer bis MLL mit Mindestabstand, Prop-Limit (Scaling), Forschungs-Maximum
        decimal dllRoom = dll is { } d ? balance - d : decimal.MaxValue;
        decimal mllRoom = balance - mll - rk.MinLiqBuffer;
        decimal cap = Math.Min(budget, Math.Min(dllRoom, mllRoom));
        int q = perContract > 0 ? (int)Math.Floor(cap / perContract) : 0;
        q = Math.Min(q, Math.Min(rk.MaxContracts, propCap));
        if (rk.SizeOnDecision) while (q > 0 && q * perContract >= Math.Min(dllRoom, mllRoom)) q--;   // Risiko bleibt unter dem Puffer
        riskUsd = perContract * Math.Max(q, 1);
        if (q >= 1) return q;
        why = q == 0 && Math.Min(rk.MaxContracts, propCap) < 1 ? "Positionslimit 0"
            : perContract > budget ? $"1 Kontrakt ({U(perContract)}) > Risikobudget {U(budget)}"
            : perContract >= dllRoom ? $"1 Kontrakt ({U(perContract)}) ≥ verbleibendes Tagesbudget {U(dllRoom)}"
            : $"1 Kontrakt ({U(perContract)}) > Puffer zur MLL {U(Math.Max(0m, mllRoom))}";
        return 0;
    }

    private static decimal OpenPts(LtOpenLoss m, LtTrade t) => m switch
    {
        LtOpenLoss.OpenSure => t.OpenSurePoints, LtOpenLoss.OpenMax => t.OpenMaxPoints, LtOpenLoss.RawMae => t.MaeRawPoints, _ => 0m,
    };

    private sealed class DayCtx
    {
        public int N, Skipped, DllHit, WinStreak, Trades; public bool Stopped, Uncertain, PassReached; public string? SkipReason, Ev, BreachKind;
        public decimal DayStart, Low, High, LowPnl, Mll, Costs; public decimal? Dll; public LtBreach? Br; public int MaxQty;
        public int Vetoes, GapOverruns;
    }

    private enum Outcome { Ok, Hard }

    /// <summary>Stand vor dem Tag (Handelstage, Gewinntage, qualifizierende Tage, bester Tag) – Ereignisse ergänzen nur den laufenden Tag.</summary>
    private sealed class LiveState { public int Td, Wd, Qd; public decimal Best; }

    private static (Outcome O, DayCtx C) RunDay(PropFirmProfile p, Acc a, string day, string phase, IReadOnlyList<LtTrade> trades, LtConfig c, bool dllOn,
        Func<decimal, int> propCap, VolMemory vol, Func<decimal, decimal, bool>? passCheck, List<LtEvent>? ev, LiveState stateCounts,
        LtDayControl? ctl = null, List<LtTaken>? taken = null, Dictionary<string, int>? blocks = null, List<LtSkip>? skips = null)
    {
        ctl?.NewDay(day);
        var x = new DayCtx { DayStart = a.Balance, Low = a.Balance, High = a.Balance, Mll = a.Mll(p) };
        decimal? dllAmt = p.DailyLossLimit;
        if (phase == "Funded" && dllAmt is { } d0 && p.ScaleDllPct is { } sp && a.HighEod >= p.InitialTrailBalance)
            dllAmt = Math.Max(d0, Math.Round(sp * (a.HighEod - a.Start), 2));   // LucidPro: LucidScale-DLL
        x.Dll = dllOn && dllAmt is { } d ? x.DayStart - d : null;
        int cap = propCap(a.Balance - a.Start);
        decimal pv = c.PointValue;
        foreach (var t in trades)
        {
            string? block = null;
            if (x.Stopped) block = "DAILY_LOSS_LOCKED";
            else if (x.PassReached) block = "EVALUATION_PASSED";
            else if (phase == "Evaluation" && c.Consistency != "C0")
            {
                decimal dp = a.Balance - x.DayStart;
                block = c.Consistency switch
                {
                    "C1" when x.WinStreak >= 2 => "DAILY_TARGET_REACHED",
                    "C2" when dp >= c.C2Usd => "DAILY_TARGET_REACHED",
                    "C3" when dp >= c.C3Usd => "DAILY_TARGET_REACHED",
                    "C4" when x.Trades >= 2 && dp > 0 => "DAILY_TARGET_REACHED",
                    _ => null,
                };
            }
            string? why = null; int q = 0; decimal risk = 0m;
            if (block is null && ctl is not null && ctl.Block(t, a.Balance - x.DayStart, Math.Min(c.Risk.Contracts, cap)) is { } cb) { block = cb.Code; why = cb.Reason; }
            if (block is null)
            {
                q = Size(c.Risk, t, a.Balance, x.Mll, x.Dll, a.PeakBal - a.Balance, vol.Median(c.Risk.VolLookback), cap, pv, out risk, out why);
                if (q == 0) block = "WAITING_FOR_SETUP";
            }
            // Eigener Tagesstopp der Strategie (unabhängig von der DLL der Firma): verbrauchtes Tagesbudget sperrt, Größe passt ins Restbudget (geplantes Risiko).
            if (block is null && c.Risk.DayStopUsd is { } ds)
            {
                decimal roomP = ds + (a.Balance - x.DayStart);
                decimal per = (c.Risk.SizeOnDecision ? t.DecisionRiskPoints : t.RPoints) * pv + c.Risk.CostPerContract;
                int q0 = q;
                while (q > 0 && q * per > roomP) q--;
                if (q == 0)
                {
                    block = "PERSONAL_DAY_STOP";
                    why = roomP <= 0 ? $"eigener Tagesstopp {U(ds)} erreicht (Tag {U(a.Balance - x.DayStart)})"
                        : $"1 Kontrakt ({U(per)}) > verbleibendes eigenes Tagesbudget {U(roomP)} von {U(ds)}";
                }
                else if (q < q0) risk = per * q;
            }
            decimal room = a.Balance - (x.Dll is { } dlx ? Math.Max(x.Mll, dlx) : x.Mll);
            if (block is null && ctl is not null && ctl.Rules.Veto)
            {
                decimal decisionRisk = q * (t.DecisionRiskPoints * pv + ctl.Rules.CostPerContract);
                if (decisionRisk >= room) { block = "ACCOUNT_VETO"; why = $"Stoprisiko {U(decisionRisk)} ≥ Abstand zur Verlustgrenze {U(room)}"; x.Vetoes++; }
            }
            if (block is not null && blocks is not null) blocks[block] = blocks.GetValueOrDefault(block) + 1;
            if (block is not null) skips?.Add(new LtSkip(day, phase, t.Id, block, why));
            vol.Add(t.RPoints);
            if (block is not null)
            {
                x.Skipped++;
                string reason = block switch
                {
                    "DAILY_LOSS_LOCKED" => "Daily Loss Limit erreicht – Rest des Tages gesperrt",
                    "EVALUATION_PASSED" => "Bestehenskriterien erfüllt – keine weiteren Einstiege",
                    "DAILY_TARGET_REACHED" => $"Consistency-Schutz {c.Consistency}: keine weiteren Einstiege heute",
                    "POSITION_OPEN" or "MAX_ENTRIES" or "D9_STOP" or "PROFIT_STOP" or "SUPPLEMENT_AFTER_V1" => why!,
                    "ACCOUNT_VETO" => $"Konto-Veto: {why}",
                    "PERSONAL_DAY_STOP" => $"Eigener Tagesstopp: {why}",
                    _ => $"Risiko: {why}",
                };
                x.SkipReason ??= reason;
                Emit(ev, t.EntryUtc, day, phase, "Übersprungen", block, reason, a, p, x, stateCounts, t, 0, null, null, null, cap);
                continue;
            }
            x.N++; x.Trades++; x.Costs += (t.Fees1 + c.SlipCost1) * q;
            if (ctl is not null)
            {
                ctl.Taken(t);
                if (q * (t.RPoints * pv + ctl.Rules.CostPerContract) >= room) x.GapOverruns++;
                taken?.Add(new LtTaken(day, phase, t.Id, t.Kind, q, t.Net1 * q));
            }
            x.MaxQty = Math.Max(x.MaxQty, q);
            decimal net = t.Net1 * q;
            decimal openUsd = OpenPts(c.OpenLoss, t) * pv * q;
            decimal worst = c.OpenLoss switch
            {
                LtOpenLoss.Realized => a.Balance + Math.Min(0m, net),
                LtOpenLoss.RawMae => a.Balance - openUsd,
                _ => a.Balance + Math.Min(net, -openUsd - t.Fees1 * q),
            };
            Emit(ev, t.EntryUtc, day, phase, "Einstieg", "POSITION_OPEN", $"Einstieg {(t.Long ? "Long" : "Short")} {q} MNQ · Risiko {U(risk)}", a, p, x, stateCounts, t, q, null, null, risk, cap);
            x.Low = Math.Min(x.Low, worst);
            decimal stopLevel = x.Dll is { } dl ? Math.Max(x.Mll, dl) : x.Mll;
            if (worst <= stopLevel)
            {
                string cert = Certainty(a.Balance, t, q, pv, stopLevel);
                bool unc = cert != "sicher" || t.Ambiguous;
                decimal before = a.Balance;
                bool mllFirst = stopLevel == x.Mll && (x.Dll is null || x.Mll >= x.Dll);
                if (mllFirst)
                {
                    a.Balance = x.Mll; x.Low = Math.Min(x.Low, x.Mll);
                    x.Br = Breach(day, phase, "MLL", t, q, before, x, a, pv, openUsd, cert, net);
                    x.BreachKind = "MLL"; x.Uncertain |= unc; x.Ev = $"Max Loss Limit {U(x.Mll)} erreicht ({cert}) – Konto verloren";
                    Emit(ev, t.ExitUtc, day, phase, "Verletzung", "ACCOUNT_BREACHED", x.Ev, a, p, x, stateCounts, t, q, t.Exit, a.Balance - before, risk, cap);
                    return (Outcome.Hard, x);
                }
                a.Balance = c.OpenLoss == LtOpenLoss.Realized ? a.Balance + net : x.Dll!.Value;
                x.Stopped = true; x.DllHit = 1; x.Uncertain |= unc; x.BreachKind = "DLL";
                x.Br = Breach(day, phase, "DLL", t, q, before, x, a, pv, openUsd, cert, net);
                x.Ev = $"Daily Loss Limit {U(x.Dll!.Value)} erreicht ({cert}) – Rest des Tages gesperrt (Soft Breach)";
                if (a.Balance <= x.Mll)
                {
                    a.Balance = x.Mll;
                    x.Br = Breach(day, phase, "MLL", t, q, before, x, a, pv, openUsd, cert, net);
                    x.BreachKind = "MLL"; x.Ev = $"Max Loss Limit {U(x.Mll)} erreicht (realisierter Verlust über die Tagesgrenze) – Konto verloren";
                    Emit(ev, t.ExitUtc, day, phase, "Verletzung", "ACCOUNT_BREACHED", x.Ev, a, p, x, stateCounts, t, q, t.Exit, a.Balance - before, risk, cap);
                    return (Outcome.Hard, x);
                }
                Emit(ev, t.ExitUtc, day, phase, "Tagessperre", "DAILY_LOSS_LOCKED", x.Ev, a, p, x, stateCounts, t, q, t.Exit, a.Balance - before, risk, cap);
                continue;
            }
            a.Balance += net;
            x.High = Math.Max(x.High, a.Balance);
            x.LowPnl = Math.Min(x.LowPnl, worst - x.DayStart);
            x.WinStreak = net > 0 ? x.WinStreak + 1 : 0;
            if (passCheck is not null && passCheck(a.Balance - a.Start, a.Balance - x.DayStart)) x.PassReached = true;
            Emit(ev, t.ExitUtc, day, phase, "Ausstieg", x.PassReached ? "EVALUATION_PASSED" : "WAITING_FOR_SETUP",
                $"Ausstieg {t.ExitReason} · {(net >= 0 ? "+" : "")}{U(net)}" + (x.PassReached ? " · Bestehenskriterien erfüllt" : ""), a, p, x, stateCounts, t, q, t.Exit, net, risk, cap);
        }
        return (Outcome.Ok, x);
    }

    /// <summary>sicher = schon der realisierte Verlust oder der sicher erlittene offene Verlust verletzt; möglich = nur das Extrem der Ausstiegskerze.</summary>
    private static string Certainty(decimal balance, LtTrade t, int q, decimal pv, decimal level)
    {
        decimal net = t.Net1 * q;
        if (balance + net <= level) return "sicher";
        if (balance - (t.OpenSurePoints * pv + t.Fees1) * q <= level) return "sicher";
        if (balance - (t.OpenMaxPoints * pv + t.Fees1) * q <= level) return "möglich";
        return "Altwert (Kerze nach Ausstieg)";
    }

    private static LtBreach Breach(string day, string phase, string kind, LtTrade t, int q, decimal before, DayCtx x, Acc a, decimal pv, decimal openUsed, string cert, decimal net)
    {
        decimal sureUsd = t.OpenSurePoints * pv * q, maxUsd = t.OpenMaxPoints * pv * q;
        string order = t.ExitReason switch
        {
            "StopLoss" or "TrailingStop" => $"Stop {t.Stop.ToString("0.##", Inv)} wurde getroffen, Ausstieg {t.Exit.ToString("0.##", Inv)}; der offene Verlust war höchstens der Stopverlust ({U(sureUsd)}). Kerzenteile nach dem Stop zählen nicht.",
            "Target" or "TakeProfit" => maxUsd > sureUsd
                ? $"Ziel getroffen. Sicher erlittener offener Verlust vor der Ausstiegskerze {U(sureUsd)}; ob das Extrem der Ausstiegskerze (bis {U(maxUsd)}) vor dem Ziel lag, ist aus 1m-Kerzen nicht bestimmbar."
                : $"Ziel getroffen. Der offene Verlust von {U(sureUsd)} lag in Kerzen vollständig vor der Ausstiegskerze – sicher erlitten, bevor das Ziel kam.",
            _ => $"Ausstieg {t.ExitReason} zum Kerzenschluss; alle Kerzen lagen vollständig in der Position (sicher {U(sureUsd)} offen).",
        };
        return new LtBreach(day, phase, kind, t.Id, t.ExitUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), before, x.DayStart, before - x.DayStart, x.High - x.DayStart,
            x.LowPnl, a.HighEod, x.Dll, x.Mll, q, t.Long, t.Entry, t.Stop, t.Exit, t.ExitReason, net, sureUsd, maxUsd, openUsed, cert,
            $"{t.Session} {t.EntryUtc.UtcDateTime:HH:mm}–{t.ExitUtc.UtcDateTime:HH:mm} UTC · {order}");
    }
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static void Emit(List<LtEvent>? ev, DateTimeOffset at, string day, string phase, string kind, string status, string reason, Acc a, PropFirmProfile p, DayCtx x,
        LiveState sc, LtTrade t, int q, decimal? exit, decimal? net, decimal? risk, int cap)
    {
        if (ev is null) return;
        decimal profit = a.Balance - a.Start, dayPnl = a.Balance - x.DayStart;
        bool traded = x.N > 0;
        int td = sc.Td + (traded ? 1 : 0), wd = sc.Wd + (traded && dayPnl > 0 ? 1 : 0), qd = sc.Qd + (traded && dayPnl >= p.MinDayProfit ? 1 : 0);
        decimal best = phase == "Evaluation" ? Math.Max(sc.Best, traded ? dayPnl : 0m) : 0m;
        var cv = ConsistencyView.Of(profit, best, td, p.ProfitTarget, p.EvalConsistencyPct);
        ev.Add(new LtEvent(ev.Count, at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), day, phase, kind, status, reason, a.Balance, profit, dayPnl, best,
            phase == "Evaluation" ? cv.Pct : null, phase == "Evaluation" ? cv.RequiredProfit : 0m, x.Dll, x.Mll, a.Balance - Math.Max(x.Mll, x.Dll ?? decimal.MinValue), td, wd, qd,
            t.Id, t.Long, q, t.Entry, t.Stop, t.Target, exit, net, risk, cap));
    }

    /// <summary>
    /// Ein Konto ab <paramref name="startIndex"/>: Evaluation bis bestanden/verloren/Datenende, danach (nur wenn bestanden) ein neues Funded-Konto ab
    /// dem nächsten Handelstag bis verloren / maximale Auszahlungen / Datenende.
    /// </summary>
    public static LtResult Run(PropFirmProfile p, IReadOnlyList<string> days, IReadOnlyDictionary<string, List<LtTrade>> byDay, int startIndex, LtConfig c, int? endIndex = null,
        bool fundedOnly = false)
    {
        int last = Math.Min(days.Count, endIndex ?? days.Count);
        var empty = new List<LtTrade>();
        var rows = c.KeepDetail ? new List<LtDay>() : null; var ev = c.KeepDetail ? new List<LtEvent>() : null;
        var breaches = new List<LtBreach>();
        var vol = new VolMemory();
        var ctl = c.Control is { } cr ? new LtDayControl(cr) : null;
        var taken = ctl is not null ? new List<LtTaken>() : null; var skipList = ctl is not null ? new List<LtSkip>() : null; var blocks = new Dictionary<string, int>(); int vetoes = 0, gaps = 0;
        // ---------------- Evaluation
        var a = new Acc(p.StartBalance);
        int tradingDays = 0, winDays = 0, exch = 0, trades = 0, skipped = 0, dllE = 0, consWait = 0; decimal best = 0m, maxProfit = 0m, minBuf = decimal.MaxValue, costs = 0m;
        bool consBlocked = false, minBlocked = false; string status = Incomplete, cert = "–"; string? passDay = null, firstTrade = null, note = null;
        var miles = new Dictionary<int, string>(); var cats = new Dictionary<string, int> { ["ohne Signal"] = 0, ["DLL-Sperre"] = 0, ["Verlusttag"] = 0, ["Gewinntag"] = 0, ["Consistency-Warten"] = 0, ["Risiko übersprungen"] = 0 };
        bool reached3000 = false; string? firstWin = null; int belowPeak = 0;
        int i = startIndex;
        // fundedOnly: Funded-Konto direkt ab days[startIndex] (gleiche Funded-Starttage für verschiedene Kontoregeln, ohne deren Evaluation).
        if (fundedOnly) { status = Passed; passDay = startIndex > 0 ? days[startIndex - 1] : days[startIndex]; i = startIndex - 1; }
        else for (; i < last; i++)
        {
            exch++;
            var dts = byDay.TryGetValue(days[i], out var l) ? l : empty;
            int tdLocal = tradingDays; decimal bestLocal = best;
            var sc = new LiveState { Td = tradingDays, Wd = winDays, Best = best };
            Func<decimal, decimal, bool>? pc = c.StopWhenPassed ? (profit, dayPnl) => tdLocal + 1 >= p.MinTradingDays && profit >= Math.Max(p.ProfitTarget, Math.Max(bestLocal, dayPnl) / p.EvalConsistencyPct) : null;
            var (oc, x) = RunDay(p, a, days[i], "Evaluation", dts, c, p.DailyLossLimit is not null, _ => p.MaxMicrosEval, vol, pc, ev, sc, ctl, taken, blocks, skipList);
            vetoes += x.Vetoes; gaps += x.GapOverruns;
            trades += x.N; skipped += x.Skipped; dllE += x.DllHit;
            costs += x.Costs;
            if (x.N > 0) firstTrade ??= days[i];
            a.Mark(x.Low);
            if (x.Br is not null) breaches.Add(x.Br);
            minBuf = Math.Min(minBuf, x.Low - x.Mll);
            decimal dayPnl = a.Balance - x.DayStart;
            if (oc == Outcome.Hard)
            {
                status = Failed; passDay = days[i]; note = x.Ev; cert = x.Br!.Certainty;
                rows?.Add(DayRow(days[i], "Evaluation", x, a, p, best, tradingDays, 0, 0, 0, 0, "ACCOUNT_BREACHED", "Verlusttag"));
                break;
            }
            string cat = x.N == 0 ? (x.Skipped > 0 && x.SkipReason?.StartsWith("Risiko") == true ? "Risiko übersprungen" : "ohne Signal")
                : x.DllHit > 0 ? "DLL-Sperre" : reached3000 ? "Consistency-Warten" : dayPnl > 0 ? "Gewinntag" : "Verlusttag";
            if (x.N > 0) { tradingDays++; best = Math.Max(best, dayPnl); if (dayPnl > 0) { winDays++; firstWin ??= days[i]; } }
            a.EndOfDay(p);
            decimal profit = a.Balance - p.StartBalance;
            if (profit < maxProfit) belowPeak++;
            maxProfit = Math.Max(maxProfit, profit);
            foreach (var m in MilestoneUsd) if (profit >= m) miles.TryAdd(m, days[i]);
            var cv = ConsistencyView.Of(profit, best, tradingDays, p.ProfitTarget, p.EvalConsistencyPct);
            bool pass = tradingDays >= p.MinTradingDays && profit >= cv.RequiredProfit;
            string st = pass ? "EVALUATION_PASSED" : x.DllHit > 0 ? "DAILY_LOSS_LOCKED" : profit >= p.ProfitTarget && profit < cv.RequiredProfit ? "CONSISTENCY_PENDING"
                : profit >= p.ProfitTarget ? "PROFIT_TARGET_REACHED" : "WAITING_FOR_SETUP";
            string? evText = x.Ev;
            if (!pass && profit >= p.ProfitTarget)
            {
                if (profit < cv.RequiredProfit) { consBlocked = true; consWait++; evText = Join(evText, $"Ziel erreicht, Consistency {P(cv.Pct ?? 0)} % > {P(p.ConsistencyPct * 100)} % – erforderlich {U(cv.RequiredProfit)}"); }
                if (tradingDays < p.MinTradingDays) { minBlocked = true; evText = Join(evText, $"erst {tradingDays} von {p.MinTradingDays} Handelstagen"); }
            }
            if (profit >= p.ProfitTarget) reached3000 = true;
            cats[cat]++;
            if (pass) evText = Join(evText, $"Evaluation bestanden: Gewinn {U(profit)} ≥ {U(cv.RequiredProfit)}, {tradingDays} Handelstage");
            rows?.Add(DayRow(days[i], "Evaluation", x, a, p, best, tradingDays, 0, 0, 0, 0, st, cat, evText, cv));
            if (ev is not null) ev.Add(DayEvent(ev.Count, days[i], "Evaluation", st, evText ?? (x.N == 0 ? "kein Signal" : "Tagesende"), a, p, x, best, cv, tradingDays, winDays, 0));
            if (pass) { status = Passed; passDay = days[i]; break; }
        }
        if (status == Incomplete && ev is not null && i >= last && last > startIndex)
            ev.Add(DayEvent(ev.Count, days[last - 1], "Evaluation", "DATA_INCOMPLETE", "Datenende – Evaluation nicht entschieden", a, p, new DayCtx { DayStart = a.Balance, Mll = a.Mll(p) }, best,
                ConsistencyView.Of(a.Balance - a.Start, best, tradingDays, p.ProfitTarget, p.EvalConsistencyPct), tradingDays, winDays, 0));
        if (minBuf == decimal.MaxValue) minBuf = 0m;
        if (status == Passed) cert = "–";
        decimal maxDdEval = a.MaxDd, evalFinal = a.Balance;
        // ---------------- Funded (neues Konto ab dem nächsten Handelstag)
        int endIdx = Math.Min(i, last - 1);
        string fStatus = NotStarted, fCert = "–"; string? fEnd = null; int fDays = 0, fTrades = 0, dllF = 0; var pays = new List<LtPayout>();
        var f = new Acc(p.StartBalance); decimal minBufPay = decimal.MaxValue;
        if (status == Passed)
        {
            fStatus = Incomplete;
            int qual = 0, sinceLast = 0; decimal cycleNet = 0m, cycleBest = 0m;
            for (int j = i + 1; j < last; j++)
            {
                fDays++; sinceLast++; endIdx = j;
                var dts = byDay.TryGetValue(days[j], out var l) ? l : empty;
                var sc = new LiveState { Qd = qual };
                var (oc, x) = RunDay(p, f, days[j], "Funded", dts, c, p.DailyLossLimit is not null && p.DailyLossInFunded, p.FundedMaxMicros, vol, null, ev, sc, ctl, taken, blocks, skipList);
                vetoes += x.Vetoes; gaps += x.GapOverruns;
                fTrades += x.N; dllF += x.DllHit;
                f.Mark(x.Low);
                if (x.Br is not null) breaches.Add(x.Br);
                if (pays.Count > 0) minBufPay = Math.Min(minBufPay, x.Low - x.Mll);
                if (oc == Outcome.Hard)
                {
                    fStatus = Failed; fEnd = days[j]; fCert = x.Br!.Certainty;
                    rows?.Add(DayRow(days[j], "Funded", x, f, p, 0, 0, qual, cycleNet, 0, 0, "ACCOUNT_BREACHED", "Verlusttag"));
                    break;
                }
                decimal dayPnl = f.Balance - x.DayStart;
                cycleNet += dayPnl;
                if (x.N > 0) cycleBest = Math.Max(cycleBest, dayPnl);
                if (x.N > 0 && dayPnl >= p.MinDayProfit) qual++;
                f.EndOfDay(p);
                decimal profit = f.Balance - f.Start;
                decimal possible; bool eligible;
                if (p.Product == "Pro")
                {
                    // LucidPro: Zyklusgewinn ≥ Mindestgewinn, bester Tag ≤ Consistency × Zyklusgewinn, Kontostand bleibt ≥ Puffer; Betrag bis zur Stufengrenze
                    decimal cap = p.PayoutCaps is { Length: > 0 } pc ? pc[Math.Min(pays.Count, pc.Length - 1)] : p.MaxPayout;
                    decimal above = f.Balance - (p.PayoutBufferBalance ?? p.InitialTrailBalance);
                    possible = Math.Floor(Math.Min(cap, Math.Max(0m, above)) * 100m) / 100m;
                    eligible = cycleNet >= p.MinCycleProfit && cycleBest <= p.ConsistencyPct * cycleNet && possible >= p.MinPayout;
                }
                else
                {
                    decimal baseProfit = c.FlexProfitBase == "cycle" ? Math.Min(profit, cycleNet) : profit;
                    possible = Math.Floor(Math.Min(p.MaxPayout, Math.Max(0m, baseProfit) * p.MaxPayoutPct) * 100m) / 100m;
                    eligible = qual >= p.QualifyingDays && cycleNet > 0 && possible >= p.MinPayout;
                }
                decimal paid = 0m; string? evText = x.Ev; string st = x.DllHit > 0 ? "DAILY_LOSS_LOCKED" : "READY";
                if (eligible)
                {
                    decimal amount = c.Payout switch
                    {
                        "P1" => f.Balance - possible - p.LockedMll >= c.P1Buffer ? possible : 0m,
                        "P2" => Math.Floor(Math.Min(possible, f.Balance - p.LockedMll - c.P2Buffer) * 100m) / 100m,
                        "P3" => sinceLast >= c.P3Interval ? possible : 0m,
                        "PB" => p.MinPayout,
                        _ => possible,
                    };
                    if (amount >= p.MinPayout)
                    {
                        paid = amount; f.Balance -= paid; f.Locked = true; f.PeakBal = f.Balance;
                        var po = new LtPayout(pays.Count + 1, days[j], paid, Math.Round(paid * p.ProfitSplit, 2), f.Balance, f.Balance - p.LockedMll, fDays);
                        pays.Add(po); minBufPay = Math.Min(minBufPay, f.Balance - p.LockedMll);
                        evText = Join(evText, $"Auszahlung {po.No}: {U(paid)} (Trader {U(po.Trader)}) – MLL fest bei {U(p.LockedMll)}, Puffer danach {U(po.BufferAfter)}, qualifizierende Tage zurückgesetzt");
                        qual = 0; cycleNet = 0m; cycleBest = 0m; sinceLast = 0; st = "PAYOUT";
                    }
                    else evText = Join(evText, $"auszahlungsberechtigt ({U(possible)}), Politik {c.Payout} wartet");
                }
                rows?.Add(DayRow(days[j], "Funded", x, f, p, 0, 0, qual, cycleNet, paid > 0 ? 0 : possible, paid, st, x.N == 0 ? "ohne Signal" : dayPnl > 0 ? "Gewinntag" : "Verlusttag", evText));
                if (ev is not null) ev.Add(DayEvent(ev.Count, days[j], "Funded", st, evText ?? (x.N == 0 ? "kein Signal" : "Tagesende"), f, p, x, 0, null, 0, 0, qual));
                if (pays.Count >= p.MaxPayouts) { fStatus = Live; fEnd = days[j]; break; }
            }
        }
        return new LtResult(days[startIndex], status, passDay, firstTrade, exch, tradingDays, trades, skipped, dllE, consBlocked, consWait, minBlocked, maxProfit, maxDdEval, minBuf,
            cert, note, miles, cats, Math.Round(costs, 2), fStatus, fEnd, fDays, fTrades, dllF, f.MaxDd, fCert, pays, f.Balance,
            minBufPay == decimal.MaxValue ? 0m : minBufPay, breaches, rows, ev, firstWin, belowPeak, endIdx)
        { Taken = (IReadOnlyList<LtTaken>?)taken ?? Array.Empty<LtTaken>(), Vetoes = vetoes, GapOverruns = gaps, Blocks = blocks, Skips = (IReadOnlyList<LtSkip>?)skipList ?? Array.Empty<LtSkip>(), EvalFinalBalance = evalFinal };
    }

    private static LtDay DayRow(string day, string phase, DayCtx x, Acc a, PropFirmProfile p, decimal best, int td, int qual, decimal cycle, decimal possible, decimal paid,
        string status, string cat, string? evText = null, ConsistencyView? cv = null) =>
        new(day, phase, x.N, x.Skipped, x.SkipReason, x.DayStart, a.Balance - x.DayStart, a.Balance, x.Low, a.HighEod, x.Mll, x.Dll, a.Balance - a.Start, best, cv?.Pct,
            cv?.RequiredProfit ?? p.ProfitTarget, td, qual, cycle, possible, paid, x.MaxQty, status, cat, evText ?? x.Ev, x.BreachKind, x.Uncertain);

    private static LtEvent DayEvent(int seq, string day, string phase, string status, string reason, Acc a, PropFirmProfile p, DayCtx x, decimal best, ConsistencyView? cv,
        int td, int wd, int qd) =>
        new(seq, day + "T23:59:00Z", day, phase, "Tagesende", status, reason, a.Balance, a.Balance - a.Start, a.Balance - x.DayStart, best, cv?.Pct, cv?.RequiredProfit ?? 0m,
            x.Dll, x.Mll, a.Balance - Math.Max(x.Mll, x.Dll ?? decimal.MinValue), td, wd, qd, null, null, 0, null, null, null, null, null, null, 0);

    private static string Join(string? a, string b) => string.IsNullOrEmpty(a) ? b : a + " · " + b;
}
