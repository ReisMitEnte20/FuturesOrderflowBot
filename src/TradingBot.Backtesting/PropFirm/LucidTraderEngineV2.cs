using System.Globalization;
using System.Text.Json;

namespace TradingBot.Backtesting.PropFirm;

// LucidTraderEngine V2 (docs/genesis/LUCID_ENGINE_V2.md): separat versionierte Konto-Engine mit den Regelkorrekturen A4, A5, A7 (Add-on), A8, A9,
// A10, A11 und A12 aus docs/genesis/LUCID_CONFIG_V2_CHANGES.md. Grundlage ist eine Kopie der Logik von LucidTraderEngine (V1, FROZEN, unverändert).
// Widersprüchliche offizielle Regeln (Q1, Q3, Q4, Q14 in docs/genesis/LUCID_RULES_2026-12-23.md) sind PFLICHT-Szenarien ohne Standardwert:
// Der Aufrufer muss jede Lesart ausdrücklich wählen, die Engine bevorzugt keine. Eindeutig belegte Korrekturen (A9 „exceeds“, A5 „closes above“,
// A10 Real-time-Bestehen) sind die Standardwerte; mit LucidV2Rules.V1Compatible rechnet V2 exakt wie V1 (per Test belegt).
// Nur Simulation – keine Orders, keine Verbindung zu einem Konto oder Broker.

/// <summary>Q1 (F-PAY, Konflikt im selben Artikel): Basis von „50 %“ der Flex-Maximalauszahlung.</summary>
public enum LtV2FlexPayoutBase
{
    /// <summary>S1a: 0,5 × (Stand − Start), Cap. Tabelle „50% of Profit“, Profit = Gesamtgewinn.</summary>
    S1a_Total,
    /// <summary>S1b: 0,5 × min(Stand − Start, Gewinn seit letzter Auszahlung), Cap. Tabelle, Profit = Zyklusgewinn.</summary>
    S1b_Cycle,
    /// <summary>S1c: 0,5 × Stand, Cap. Fließtext „50% of their account balance“ (praktisch immer der Cap).</summary>
    S1c_Balance,
}

/// <summary>Q3 (P-PAY gegen P-CONS): Nenner der Pro-Funded-Consistency. Zähler ist in beiden Lesarten der beste Tag des Zyklus (Reset nach Auszahlung, P-PAY).</summary>
public enum LtV2ProConsistencyDenominator
{
    /// <summary>S3a: Zyklusgewinn (P-PAY „total profit during the payout cycle“).</summary>
    S3a_Cycle,
    /// <summary>S3b: Kontogewinn = Kontostand − Start nach früheren Auszahlungen (P-CONS „Account Profit“).</summary>
    S3b_Account,
}

/// <summary>Q4 (P-DLL gegen P-FUND): Basis der LucidScale-DLL (Anteil scaleDllPct).</summary>
public enum LtV2ScaleDllBase
{
    /// <summary>S4a: Anteil × (höchster Tagesschluss − Start).</summary>
    S4a_PeakMinusStart,
    /// <summary>S4b: Anteil × (höchster Tagesschluss − Initial Trail Balance).</summary>
    S4b_PeakMinusTrail,
    /// <summary>S4c: Anteil × höchster Tagesschluss-Stand (P-FUND wörtlich „60% of Peak EOD Balance“).</summary>
    S4c_PeakBalance,
    /// <summary>S4d: wie S4a, aber das Maximum startet nach jeder Auszahlung beim Stand nach der Auszahlung neu.</summary>
    S4d_PeakMinusStartResetAfterPayout,
}

/// <summary>A11 / Q14 (R-INACT): Zählweise am Grenztag der 30-Kalendertage-Regel.</summary>
public enum LtV2Inactivity
{
    /// <summary>Nicht modelliert (Verhalten V1).</summary>
    Off,
    /// <summary>S14a: Der nächste qualifizierende Trade muss spätestens am (N−1). Kalendertag nach dem letzten folgen; Schließung am N. Tag.</summary>
    S14a_TradeByDayNMinus1,
    /// <summary>S14b: Ein Trade am N. Kalendertag genügt noch; Schließung am (N+1). Tag (N volle Kalendertage ohne Trade).</summary>
    S14b_TradeByDayN,
}

/// <summary>A7 / Q11 (F-CONS, F-CUST): Flex-Evaluation mit 50-%-Consistency-Add-on (Kaufoption).</summary>
public enum LtV2FlexConsistencyAddOn
{
    /// <summary>Kein Add-on: consistencyPct des Profils (Standard 40 %).</summary>
    None,
    /// <summary>S11a: 50 % ohne Cushion (einziger veröffentlichter Prozentwert).</summary>
    S11a_Pct50,
    /// <summary>S11b: 52 % = Beispiel 1.560 / 3.000 als Cushion-Sensitivität. Formel NICHT BELEGT („not a fixed dollar amount“).</summary>
    S11b_CushionSensitivity,
}

/// <summary>A10 (F-EVAL, P-EVAL): Zeitpunkt der Bestehensprüfung.</summary>
public enum LtV2PassTiming
{
    /// <summary>Offiziell: Real-time-Aktivierung – die Evaluation endet mit dem Trade, nach dem die Kriterien erfüllt sind (unabhängig von LtConfig.StopWhenPassed).</summary>
    Realtime,
    /// <summary>V1: Bestehen am Tagesschluss; LtConfig.StopWhenPassed steuert wie in V1, ob danach noch gehandelt wird.</summary>
    EndOfDayLegacy,
}

/// <summary>Neue Regelwerte aus dem Block "v2Rules" der v2-Profile (config/propfirms/*.v2-2026-12-23.json). Keine fest codierten Regelzahlen.</summary>
public sealed record LtV2Params(int InactivityCalendarDays, decimal InactivityMinAbsNetUsd, int MaxFundedAccountsHousehold, int MaxEvalPlusFundedHousehold,
    decimal? ConsistencyAddOnPct, decimal? ConsistencyAddOnCushionSensitivityPct)
{
    public static LtV2Params Load(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        if (!doc.RootElement.TryGetProperty("v2Rules", out var v) || v.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException($"Profil {path} hat keinen Block \"v2Rules\" (nur die v2-Profile tragen ihn).");
        int Int(string k) => v.GetProperty(k).GetInt32();
        decimal Dec(string k) => v.GetProperty(k).GetDecimal();
        decimal? Opt(string k) => v.TryGetProperty(k, out var e) && e.ValueKind == JsonValueKind.Number ? e.GetDecimal() : null;
        return new(Int("inactivityCalendarDays"), Dec("inactivityMinAbsNetUsd"), Int("maxFundedAccountsHousehold"), Int("maxEvalPlusFundedHousehold"),
            Opt("consistencyAddOnPct"), Opt("consistencyAddOnCushionSensitivityPct"));
    }
}

/// <summary>
/// Regel-Szenario für V2. Die vier Konflikt-Szenarien haben bewusst KEINEN Standardwert. Standardwerte nur für belegte Korrekturen:
/// LockStrictlyAbove (A9, F-DD/P-DD „exceeds“), ScaleDllStrictlyAbove (A5, P-DLL „closes above“), ScaleDllFixedFloor = false (P-DLL „replaced“),
/// PassTiming = Realtime (A10). PayoutMllGuard = Verhaltens-Annahme (kein Antrag, der den Stand auf/unter die gelockte MLL drückt; wirkt praktisch nur in S1c).
/// </summary>
public sealed record LucidV2Rules(LtV2FlexPayoutBase FlexPayoutBase, LtV2ProConsistencyDenominator ProConsistencyDenominator, LtV2ScaleDllBase ScaleDllBase,
    LtV2Inactivity Inactivity, LtV2Params? Params, LtV2FlexConsistencyAddOn FlexAddOn = LtV2FlexConsistencyAddOn.None, bool LockStrictlyAbove = true,
    bool ScaleDllStrictlyAbove = true, bool ScaleDllFixedFloor = false, LtV2PassTiming PassTiming = LtV2PassTiming.Realtime, bool PayoutMllGuard = true)
{
    /// <summary>Kurzkennung des Szenarios für Register und Berichte.</summary>
    public string Scenario => string.Join("·", new[]
    {
        FlexPayoutBase switch { LtV2FlexPayoutBase.S1a_Total => "S1a", LtV2FlexPayoutBase.S1b_Cycle => "S1b", _ => "S1c" },
        ProConsistencyDenominator == LtV2ProConsistencyDenominator.S3a_Cycle ? "S3a" : "S3b",
        ScaleDllBase switch { LtV2ScaleDllBase.S4a_PeakMinusStart => "S4a", LtV2ScaleDllBase.S4b_PeakMinusTrail => "S4b", LtV2ScaleDllBase.S4c_PeakBalance => "S4c", _ => "S4d" },
        Inactivity switch { LtV2Inactivity.Off => "INACT-off", LtV2Inactivity.S14a_TradeByDayNMinus1 => "S14a", _ => "S14b" },
        FlexAddOn switch { LtV2FlexConsistencyAddOn.None => "AddOn-off", LtV2FlexConsistencyAddOn.S11a_Pct50 => "S11a", _ => "S11b" },
        LockStrictlyAbove ? "lock>" : "lock>=", ScaleDllStrictlyAbove ? "scale>" : "scale>=", ScaleDllFixedFloor ? "floor" : "nofloor",
        PassTiming == LtV2PassTiming.Realtime ? "pass-rt" : "pass-eod",
    });

    /// <summary>Exakt das Verhalten von LucidTraderEngine V1 (für den Paritätsnachweis): ≥-Vergleiche, Untergrenze, Bestehen am Tagesschluss, keine Inaktivität.</summary>
    public static LucidV2Rules V1Compatible(LtConfig c) => new(c.FlexProfitBase == "cycle" ? LtV2FlexPayoutBase.S1b_Cycle : LtV2FlexPayoutBase.S1a_Total,
        LtV2ProConsistencyDenominator.S3a_Cycle, LtV2ScaleDllBase.S4a_PeakMinusStart, LtV2Inactivity.Off, null, LtV2FlexConsistencyAddOn.None,
        LockStrictlyAbove: false, ScaleDllStrictlyAbove: false, ScaleDllFixedFloor: true, PassTiming: LtV2PassTiming.EndOfDayLegacy, PayoutMllGuard: false);

    public void Validate(PropFirmProfile p)
    {
        if (Inactivity != LtV2Inactivity.Off && Params is null) throw new InvalidOperationException("Inaktivitätsregel (A11) braucht LtV2Params aus einem v2-Profil.");
        if (FlexAddOn != LtV2FlexConsistencyAddOn.None)
        {
            if (p.Product == "Pro" || !p.EvalConsistency) throw new InvalidOperationException("Das 50-%-Consistency-Add-on (A7) gibt es nur für die LucidFlex-Evaluation.");
            decimal? pct = FlexAddOn == LtV2FlexConsistencyAddOn.S11a_Pct50 ? Params?.ConsistencyAddOnPct : Params?.ConsistencyAddOnCushionSensitivityPct;
            if (pct is not > 0m) throw new InvalidOperationException($"Add-on {FlexAddOn}: Prozentwert fehlt im Block v2Rules des Profils.");
        }
    }
}

/// <summary>V2-Ergebnis: das unveränderte V1-Ergebnisformat (Core) plus die neuen V2-Angaben.</summary>
/// <param name="EvalPassAt">Zeitpunkt (UTC) des Trades, nach dem die Bestehenskriterien erfüllt waren (Real-time, A10).</param>
/// <param name="InactiveOn">Kalenderdatum der Schließung wegen Inaktivität (A11), sonst null.</param>
/// <param name="MllLockDayEval">Tag, an dem der Tagesschluss die MLL gelockt hat (A9), sonst null. Auszahlungs-Lock zählt hier nicht.</param>
public sealed record LtV2Result(LtResult Core, string EngineVersion, string Scenario, string? EvalPassAt, int? EvalPassTradeId, string? InactiveOn, string? InactivePhase,
    string? MllLockDayEval, string? MllLockDayFunded, string? ScaleDllActiveFrom, int EvalStartIndex, int EvalEndIndex, int FundedStartIndex, int FundedEndIndex,
    IReadOnlyList<string> Flags);

public static class LucidTraderEngineV2
{
    public const string EngineVersion = "LucidTraderEngineV2/2026-12-23";
    public const string Passed = LucidFlexSimulator.Passed, Failed = LucidFlexSimulator.Failed, Incomplete = LucidFlexSimulator.Incomplete,
        Live = LucidFlexSimulator.Live, NotStarted = LucidFlexSimulator.NotStarted, InactiveClosed = "inaktiv gelöscht (R-INACT)";
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string U(decimal x) => x.ToString("#,##0.00", De);
    private static string P(decimal x) => x.ToString("0.##", De);

    private sealed class Acc
    {
        public decimal Start, Balance, HighEod, PeakBal, MaxDd, HighEodSincePayout; public bool Locked;
        public Acc(decimal start) { Start = start; Balance = start; HighEod = start; PeakBal = start; HighEodSincePayout = start; }
        public decimal Mll(PropFirmProfile p) => Locked ? p.LockedMll : Math.Min(HighEod - p.MaxLossLimit, p.LockedMll);
        /// <summary>Tagesschluss. A9: Lock offiziell erst, wenn der Schluss die Initial Trail Balance übersteigt (&gt;); V1 nutzte ≥. Liefert true, wenn der Lock jetzt neu greift.</summary>
        public bool EndOfDay(PropFirmProfile p, LucidV2Rules r)
        {
            HighEod = Math.Max(HighEod, Balance); HighEodSincePayout = Math.Max(HighEodSincePayout, Balance);
            bool above = r.LockStrictlyAbove ? HighEod > p.InitialTrailBalance : HighEod >= p.InitialTrailBalance;
            bool newly = above && !Locked;
            if (above) Locked = true;
            return newly;
        }
        public void Mark(decimal low) { MaxDd = Math.Max(MaxDd, PeakBal - low); PeakBal = Math.Max(PeakBal, Balance); }
    }

    private sealed class VolMemory
    {
        private readonly List<decimal> _r = new();
        public decimal? Median(int n) { if (_r.Count == 0) return null; var l = _r.Skip(Math.Max(0, _r.Count - n)).OrderBy(x => x).ToList(); return l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2m; }
        public void Add(decimal r) => _r.Add(r);
    }

    private static decimal OpenPts(LtOpenLoss m, LtTrade t) => m switch
    {
        LtOpenLoss.OpenSure => t.OpenSurePoints, LtOpenLoss.OpenMax => t.OpenMaxPoints, LtOpenLoss.RawMae => t.MaeRawPoints, _ => 0m,
    };

    private sealed class DayCtx
    {
        public int N, Skipped, DllHit, WinStreak, Trades; public bool Stopped, Uncertain, PassReached, QualTrade; public string? SkipReason, Ev, BreachKind, PassAt;
        public decimal DayStart, Low, High, LowPnl, Mll, Costs; public decimal? Dll; public LtBreach? Br; public int MaxQty; public int? PassTradeId;
        public int Vetoes, GapOverruns;
    }

    private enum Outcome { Ok, Hard }

    private sealed class LiveState { public int Td, Wd, Qd; public decimal Best; }

    /// <summary>A5: LucidPro-LucidScale-DLL je Szenario. Aktiv, sobald ein Tagesschluss die Initial Trail Balance übersteigt (offiziell &gt;; V1 ≥).</summary>
    public static bool ScaleDllActive(PropFirmProfile p, LucidV2Rules r, decimal highEod) =>
        p.ScaleDllPct is not null && (r.ScaleDllStrictlyAbove ? highEod > p.InitialTrailBalance : highEod >= p.InitialTrailBalance);

    /// <summary>A5: DLL-Betrag im Funded. Ohne Aktivierung der feste Betrag; mit Aktivierung die Szenario-Basis (V1-Untergrenze nur mit ScaleDllFixedFloor).</summary>
    public static decimal? FundedDllAmount(PropFirmProfile p, LucidV2Rules r, decimal start, decimal highEod, decimal highEodSincePayout)
    {
        decimal? amt = p.DailyLossLimit;
        if (amt is not { } d0 || p.ScaleDllPct is not { } sp || !ScaleDllActive(p, r, highEod)) return amt;
        decimal scaled = Math.Round(r.ScaleDllBase switch
        {
            LtV2ScaleDllBase.S4a_PeakMinusStart => sp * (highEod - start),
            LtV2ScaleDllBase.S4b_PeakMinusTrail => sp * (highEod - p.InitialTrailBalance),
            LtV2ScaleDllBase.S4c_PeakBalance => sp * highEod,
            _ => sp * (highEodSincePayout - start),
        }, 2);
        return r.ScaleDllFixedFloor ? Math.Max(d0, scaled) : scaled;
    }

    private static (Outcome O, DayCtx C) RunDay(PropFirmProfile p, LucidV2Rules r, Acc a, string day, string phase, IReadOnlyList<LtTrade> trades, LtConfig c, bool dllOn,
        Func<decimal, int> propCap, VolMemory vol, Func<decimal, decimal, bool>? passCheck, List<LtEvent>? ev, LiveState stateCounts,
        LtDayControl? ctl, List<LtTaken>? taken, Dictionary<string, int>? blocks, List<LtSkip>? skips)
    {
        ctl?.NewDay(day);
        var x = new DayCtx { DayStart = a.Balance, Low = a.Balance, High = a.Balance, Mll = a.Mll(p) };
        decimal? dllAmt = phase == "Funded" ? FundedDllAmount(p, r, a.Start, a.HighEod, a.HighEodSincePayout) : p.DailyLossLimit;
        x.Dll = dllOn && dllAmt is { } d ? x.DayStart - d : null;
        int cap = propCap(a.Balance - a.Start);
        decimal pv = c.PointValue;
        decimal minAbs = r.Params?.InactivityMinAbsNetUsd ?? 0m;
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
                q = LucidTraderEngine.Size(c.Risk, t, a.Balance, x.Mll, x.Dll, a.PeakBal - a.Balance, vol.Median(c.Risk.VolLookback), cap, pv, out risk, out why);
                if (q == 0) block = "WAITING_FOR_SETUP";
            }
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
            // A11 (R-INACT): ein Trade mit |Netto| ≥ Mindestbetrag setzt die Inaktivitätsfrist zurück.
            if (r.Inactivity != LtV2Inactivity.Off && Math.Abs(net) >= minAbs) x.QualTrade = true;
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
            if (passCheck is not null && passCheck(a.Balance - a.Start, a.Balance - x.DayStart))
            {
                x.PassReached = true;
                x.PassAt ??= t.ExitUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv); x.PassTradeId ??= t.Id;
            }
            Emit(ev, t.ExitUtc, day, phase, "Ausstieg", x.PassReached ? "EVALUATION_PASSED" : "WAITING_FOR_SETUP",
                $"Ausstieg {t.ExitReason} · {(net >= 0 ? "+" : "")}{U(net)}" + (x.PassReached ? " · Bestehenskriterien erfüllt" : ""), a, p, x, stateCounts, t, q, t.Exit, net, risk, cap);
        }
        return (Outcome.Ok, x);
    }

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

    /// <summary>A7: Effektives Profil – mit Add-on ersetzt der Add-on-Prozentsatz die Eval-Consistency (nur Flex). Sonst unverändert.</summary>
    public static PropFirmProfile EffectiveProfile(PropFirmProfile p, LucidV2Rules r) => r.FlexAddOn switch
    {
        LtV2FlexConsistencyAddOn.S11a_Pct50 => p with { ConsistencyPct = r.Params!.ConsistencyAddOnPct!.Value },
        LtV2FlexConsistencyAddOn.S11b_CushionSensitivity => p with { ConsistencyPct = r.Params!.ConsistencyAddOnCushionSensitivityPct!.Value },
        _ => p,
    };

    private static DateOnly D(string day) => DateOnly.TryParseExact(day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d) ? d
        : throw new FormatException($"Inaktivitätsregel (A11) braucht Kalendertage im Format yyyy-MM-dd, nicht \"{day}\".");

    /// <summary>A11: Schließungsdatum, falls die Frist seit <paramref name="lastQual"/> vor oder an <paramref name="day"/> abgelaufen ist, sonst null.</summary>
    public static DateOnly? InactivityClosure(LucidV2Rules r, DateOnly lastQual, DateOnly day)
    {
        if (r.Inactivity == LtV2Inactivity.Off) return null;
        int n = r.Params!.InactivityCalendarDays;
        int closeAfter = r.Inactivity == LtV2Inactivity.S14a_TradeByDayNMinus1 ? n : n + 1;
        return day.DayNumber - lastQual.DayNumber >= closeAfter ? lastQual.AddDays(closeAfter) : null;
    }

    /// <summary>
    /// Ein Konto ab <paramref name="startIndex"/> wie V1 (Evaluation, danach Funded ab dem nächsten Handelstag) mit den V2-Regeln aus <paramref name="r"/>.
    /// <paramref name="days"/> muss für A11 die lückenlose Liste der Börsentage im Format yyyy-MM-dd sein.
    /// </summary>
    public static LtV2Result Run(PropFirmProfile profile, LucidV2Rules r, IReadOnlyList<string> days, IReadOnlyDictionary<string, List<LtTrade>> byDay, int startIndex, LtConfig c,
        int? endIndex = null, bool fundedOnly = false)
    {
        r.Validate(profile);
        var p = EffectiveProfile(profile, r);
        var flags = new List<string>();
        if (r.FlexAddOn == LtV2FlexConsistencyAddOn.S11b_CushionSensitivity) flags.Add("S11b: Cushion-Formel NICHT BELEGT – 52 % nur Sensitivität aus dem Beispiel 1.560/3.000");
        bool inact = r.Inactivity != LtV2Inactivity.Off;
        int last = Math.Min(days.Count, endIndex ?? days.Count);
        var empty = new List<LtTrade>();
        var rows = c.KeepDetail ? new List<LtDay>() : null; var ev = c.KeepDetail ? new List<LtEvent>() : null;
        var breaches = new List<LtBreach>();
        var vol = new VolMemory();
        var ctl = c.Control is { } cr ? new LtDayControl(cr) : null;
        var taken = ctl is not null ? new List<LtTaken>() : null; var skipList = ctl is not null ? new List<LtSkip>() : null; var blocks = new Dictionary<string, int>(); int vetoes = 0, gaps = 0;
        string? passAt = null, inactiveOn = null, inactivePhase = null, lockEval = null, lockFunded = null, scaleFrom = null; int? passTradeId = null;
        // ---------------- Evaluation
        var a = new Acc(p.StartBalance);
        int tradingDays = 0, winDays = 0, exch = 0, trades = 0, skipped = 0, dllE = 0, consWait = 0; decimal best = 0m, maxProfit = 0m, minBuf = decimal.MaxValue, costs = 0m;
        bool consBlocked = false, minBlocked = false; string status = Incomplete, cert = "–"; string? passDay = null, firstTrade = null, note = null;
        var miles = new Dictionary<int, string>(); var cats = new Dictionary<string, int> { ["ohne Signal"] = 0, ["DLL-Sperre"] = 0, ["Verlusttag"] = 0, ["Gewinntag"] = 0, ["Consistency-Warten"] = 0, ["Risiko übersprungen"] = 0 };
        bool reached3000 = false; string? firstWin = null; int belowPeak = 0;
        bool realtime = r.PassTiming == LtV2PassTiming.Realtime;
        DateOnly lastQual = inact ? D(days[startIndex]) : default;   // Annahme: Kontoeröffnung am Starttag zählt als Fristbeginn (NICHT BELEGT)
        int i = startIndex;
        if (fundedOnly) { status = Passed; passDay = startIndex > 0 ? days[startIndex - 1] : days[startIndex]; i = startIndex - 1; }
        else for (; i < last; i++)
        {
            if (inact && InactivityClosure(r, lastQual, D(days[i])) is { } closed)
            {
                status = InactiveClosed; inactiveOn = closed.ToString("yyyy-MM-dd", Inv); inactivePhase = "Evaluation"; passDay = inactiveOn;
                note = $"Inaktivität: kein Trade mit |Netto| ≥ {U(r.Params!.InactivityMinAbsNetUsd)} seit {lastQual:yyyy-MM-dd} – Konto am {inactiveOn} gelöscht (R-INACT, {r.Inactivity})";
                if (ev is not null) ev.Add(new LtEvent(ev.Count, days[i] + "T00:00:00Z", days[i], "Evaluation", "Inaktivität", "ACCOUNT_INACTIVE", note, a.Balance, a.Balance - a.Start, 0m, best,
                    null, 0m, null, a.Mll(p), a.Balance - a.Mll(p), tradingDays, winDays, 0, null, null, 0, null, null, null, null, null, null, 0));
                break;
            }
            exch++;
            var dts = byDay.TryGetValue(days[i], out var l) ? l : empty;
            int tdLocal = tradingDays; decimal bestLocal = best;
            var sc = new LiveState { Td = tradingDays, Wd = winDays, Best = best };
            // A10: Real-time – Prüfung nach jedem Trade, Evaluation endet mit dem bestehenden Trade (V1: nur mit StopWhenPassed).
            Func<decimal, decimal, bool>? pc = realtime || c.StopWhenPassed ? (profit, dayPnl) => tdLocal + 1 >= p.MinTradingDays && profit >= Math.Max(p.ProfitTarget, Math.Max(bestLocal, dayPnl) / p.EvalConsistencyPct) : null;
            var (oc, x) = RunDay(p, r, a, days[i], "Evaluation", dts, c, p.DailyLossLimit is not null, _ => p.MaxMicrosEval, vol, pc, ev, sc, ctl, taken, blocks, skipList);
            vetoes += x.Vetoes; gaps += x.GapOverruns;
            trades += x.N; skipped += x.Skipped; dllE += x.DllHit;
            costs += x.Costs;
            if (x.N > 0) firstTrade ??= days[i];
            if (x.QualTrade) lastQual = D(days[i]);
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
            if (a.EndOfDay(p, r)) lockEval ??= days[i];
            decimal profit = a.Balance - p.StartBalance;
            if (profit < maxProfit) belowPeak++;
            maxProfit = Math.Max(maxProfit, profit);
            foreach (var m in LucidTraderEngine.MilestoneUsd) if (profit >= m) miles.TryAdd(m, days[i]);
            var cv = ConsistencyView.Of(profit, best, tradingDays, p.ProfitTarget, p.EvalConsistencyPct);
            bool pass = (realtime && x.PassReached) || (tradingDays >= p.MinTradingDays && profit >= cv.RequiredProfit);
            if (pass && x.PassReached) { passAt = x.PassAt; passTradeId = x.PassTradeId; }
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
        int evalEndIdx = fundedOnly ? startIndex - 1 : status == InactiveClosed ? i - 1 : Math.Min(i, last - 1);
        // ---------------- Funded (neues Konto ab dem nächsten Handelstag)
        int endIdx = status == InactiveClosed ? i - 1 : Math.Min(i, last - 1);
        int fundedStartIdx = -1;
        string fStatus = NotStarted, fCert = "–"; string? fEnd = null; int fDays = 0, fTrades = 0, dllF = 0; var pays = new List<LtPayout>();
        var f = new Acc(p.StartBalance); decimal minBufPay = decimal.MaxValue;
        if (status == Passed)
        {
            fStatus = Incomplete;
            if (i + 1 < last) fundedStartIdx = i + 1;
            // Annahme A11: Frist des Funded-Kontos beginnt am Tag des Bestehens (Real-time-Aktivierung, 5–30 min); NICHT BELEGT, konservativ.
            if (inact) lastQual = D(passDay!);
            int qual = 0, sinceLast = 0; decimal cycleNet = 0m, cycleBest = 0m;
            for (int j = i + 1; j < last; j++)
            {
                if (inact && InactivityClosure(r, lastQual, D(days[j])) is { } closed)
                {
                    fStatus = InactiveClosed; inactiveOn = closed.ToString("yyyy-MM-dd", Inv); inactivePhase = "Funded"; fEnd = inactiveOn;
                    string txt = $"Inaktivität: kein Trade mit |Netto| ≥ {U(r.Params!.InactivityMinAbsNetUsd)} seit {lastQual:yyyy-MM-dd} – Funded-Konto am {inactiveOn} gelöscht (R-INACT, {r.Inactivity})";
                    flags.Add(txt);
                    if (ev is not null) ev.Add(new LtEvent(ev.Count, days[j] + "T00:00:00Z", days[j], "Funded", "Inaktivität", "ACCOUNT_INACTIVE", txt, f.Balance, f.Balance - f.Start, 0m, 0m,
                        null, 0m, null, f.Mll(p), f.Balance - f.Mll(p), 0, 0, qual, null, null, 0, null, null, null, null, null, null, 0));
                    break;
                }
                fDays++; sinceLast++; endIdx = j;
                var dts = byDay.TryGetValue(days[j], out var l) ? l : empty;
                var sc = new LiveState { Qd = qual };
                bool scaleBefore = ScaleDllActive(p, r, f.HighEod);
                var (oc, x) = RunDay(p, r, f, days[j], "Funded", dts, c, p.DailyLossLimit is not null && p.DailyLossInFunded, p.FundedMaxMicros, vol, null, ev, sc, ctl, taken, blocks, skipList);
                if (scaleBefore && p.Product == "Pro") scaleFrom ??= days[j];
                vetoes += x.Vetoes; gaps += x.GapOverruns;
                fTrades += x.N; dllF += x.DllHit;
                if (x.QualTrade) lastQual = D(days[j]);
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
                if (f.EndOfDay(p, r)) lockFunded ??= days[j];
                decimal profit = f.Balance - f.Start;
                decimal possible; bool eligible;
                if (p.Product == "Pro")
                {
                    decimal cap = p.PayoutCaps is { Length: > 0 } pc ? pc[Math.Min(pays.Count, pc.Length - 1)] : p.MaxPayout;
                    decimal above = f.Balance - (p.PayoutBufferBalance ?? p.InitialTrailBalance);
                    possible = Math.Floor(Math.Min(cap, Math.Max(0m, above)) * 100m) / 100m;
                    // A4 / Q3: Nenner Zyklusgewinn (S3a) oder Kontogewinn (S3b); Zähler = bester Tag des Zyklus.
                    decimal denom = r.ProConsistencyDenominator == LtV2ProConsistencyDenominator.S3b_Account ? profit : cycleNet;
                    eligible = cycleNet >= p.MinCycleProfit && cycleBest <= p.ConsistencyPct * denom && possible >= p.MinPayout;
                }
                else
                {
                    // A8 / Q1: Basis S1a Gesamtgewinn, S1b min(Gesamt, Zyklus), S1c Kontostand.
                    decimal baseAmt = r.FlexPayoutBase switch
                    {
                        LtV2FlexPayoutBase.S1b_Cycle => Math.Min(profit, cycleNet),
                        LtV2FlexPayoutBase.S1c_Balance => f.Balance,
                        _ => profit,
                    };
                    possible = Math.Floor(Math.Min(p.MaxPayout, Math.Max(0m, baseAmt) * p.MaxPayoutPct) * 100m) / 100m;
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
                    if (r.PayoutMllGuard && amount >= p.MinPayout && f.Balance - amount <= p.LockedMll)
                    {
                        // Verhaltens-Annahme (keine Regelquelle): kein Antrag, der den Stand sofort auf/unter die gelockte MLL drückt. Tritt nur in S1c auf.
                        string txt = $"Auszahlung {U(amount)} nicht beantragt: Stand {U(f.Balance)} − Betrag ≤ gelockte MLL {U(p.LockedMll)} ({days[j]})";
                        flags.Add("PAYOUT_WOULD_BREACH_MLL " + days[j]); evText = Join(evText, txt);
                    }
                    else if (amount >= p.MinPayout)
                    {
                        paid = amount; f.Balance -= paid; f.Locked = true; f.PeakBal = f.Balance; f.HighEodSincePayout = f.Balance;
                        var po = new LtPayout(pays.Count + 1, days[j], paid, Math.Round(paid * p.ProfitSplit, 2), f.Balance, f.Balance - p.LockedMll, fDays);
                        pays.Add(po); minBufPay = Math.Min(minBufPay, f.Balance - p.LockedMll);
                        evText = Join(evText, $"Auszahlung {po.No}: {U(paid)} (Trader {U(po.Trader)}) – MLL fest bei {U(p.LockedMll)}, Puffer danach {U(po.BufferAfter)}, qualifizierende Tage zurückgesetzt");
                        qual = 0; cycleNet = 0m; cycleBest = 0m; sinceLast = 0; st = "PAYOUT";
                    }
                    else evText = Join(evText, $"auszahlungsberechtigt ({U(possible)}), Politik {c.Payout} wartet");
                }
                rows?.Add(DayRow(days[j], "Funded", x, f, p, 0, 0, qual, cycleNet, paid > 0 ? 0 : possible, paid, st, x.N == 0 ? "ohne Signal" : dayPnl > 0 ? "Gewinntag" : "Verlusttag", evText));
                if (ev is not null) ev.Add(DayEvent(ev.Count, days[j], "Funded", st, evText ?? (x.N == 0 ? "kein Signal" : "Tagesende"), f, p, x, 0, null, 0, 0, qual));
                // A12 / Q6 S6a: nach der letzten Sim-Auszahlung endet die Simulation (Live-Übergang nach Ermessen, nicht garantiert, nicht simuliert).
                if (pays.Count >= p.MaxPayouts) { fStatus = Live; fEnd = days[j]; break; }
            }
        }
        var core = new LtResult(days[startIndex], status, passDay, firstTrade, exch, tradingDays, trades, skipped, dllE, consBlocked, consWait, minBlocked, maxProfit, maxDdEval, minBuf,
            cert, note, miles, cats, Math.Round(costs, 2), fStatus, fEnd, fDays, fTrades, dllF, f.MaxDd, fCert, pays, f.Balance,
            minBufPay == decimal.MaxValue ? 0m : minBufPay, breaches, rows, ev, firstWin, belowPeak, endIdx)
        { Taken = (IReadOnlyList<LtTaken>?)taken ?? Array.Empty<LtTaken>(), Vetoes = vetoes, GapOverruns = gaps, Blocks = blocks, Skips = (IReadOnlyList<LtSkip>?)skipList ?? Array.Empty<LtSkip>(), EvalFinalBalance = evalFinal };
        return new LtV2Result(core, EngineVersion, r.Scenario, passAt, passTradeId, inactiveOn, inactivePhase, lockEval, lockFunded, scaleFrom,
            fundedOnly ? -1 : startIndex, evalEndIdx, fundedStartIdx, fundedStartIdx >= 0 ? endIdx : -1, flags);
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

// ---------------------------------------------------------------- A12: Haushalt (mehrere Konten)

/// <summary>Ein Konto im Haushalt: Intervalle als Indizes in der gemeinsamen Börsentag-Liste. FundedStart = -1, wenn kein Funded-Konto.</summary>
public sealed record LtHouseholdInput(string Id, int EvalStart, int EvalEnd, int FundedStart, int FundedEnd, bool ReachedLastSimPayout, IReadOnlyList<LtPayout> Payouts)
{
    public static LtHouseholdInput From(string id, LtV2Result r, int dataEndIndex) => new(id, r.EvalStartIndex, r.EvalEndIndex < 0 ? dataEndIndex : r.EvalEndIndex,
        r.FundedStartIndex, r.FundedStartIndex >= 0 ? (r.FundedEndIndex >= 0 ? r.FundedEndIndex : dataEndIndex) : -1, r.Core.FundedStatus == LucidTraderEngineV2.Live, r.Core.Payouts);
}

public sealed record LtHouseholdAccount(string Id, bool Opened, bool FundedGranted, string Status, string? ClosedByLiveOn, IReadOnlyList<LtPayout> KeptPayouts, int DroppedPayouts)
{
    public decimal KeptTrader => KeptPayouts.Sum(p => p.Trader);
}

public sealed record LtHouseholdResult(IReadOnlyList<LtHouseholdAccount> Accounts, string? LiveDay, string? LiveAccountId, decimal KeptTrader, int DroppedPayouts, IReadOnlyList<string> Notes);

/// <summary>
/// A12 (LIVE-NEW, MAXACC): deterministischer Teil der Haushaltsregeln. (1) Höchstens MaxEvalPlusFundedHousehold Konten gleichzeitig offen,
/// (2) höchstens MaxFundedAccountsHousehold Funded-Konten gleichzeitig, (3) erreicht ein Konto die letzte Sim-Auszahlung (Payout 5), wird der früheste
/// mögliche Live-Übergang an diesem Tag angenommen: alle übrigen Sim-Konten werden geschlossen, ihre Auszahlungen ab diesem Tag entfallen (gleicher Tag:
/// Reihenfolge unbekannt, konservativ entfallen). Der tatsächliche Zeitpunkt liegt im Ermessen des Lucid-Risikoteams (früher/später/nie) und ist NICHT simulierbar.
/// </summary>
public static class LucidHouseholdV2
{
    public static LtHouseholdResult Apply(IReadOnlyList<string> days, IReadOnlyList<LtHouseholdInput> accounts, LtV2Params prm)
    {
        var idx = days.Select((d, k) => (d, k)).ToDictionary(t => t.d, t => t.k);
        var opened = new HashSet<string>(); var granted = new HashSet<string>(); var status = accounts.ToDictionary(a => a.Id, _ => "nicht eröffnet: Haushalt handelt live");
        int? liveIdx = null; string? liveId = null;
        bool EvalActive(LtHouseholdInput a, int d) => opened.Contains(a.Id) && d >= a.EvalStart && d <= a.EvalEnd;
        bool FundedActive(LtHouseholdInput a, int d) => granted.Contains(a.Id) && d >= a.FundedStart && d <= a.FundedEnd;
        for (int d = 0; d < days.Count && liveIdx is null; d++)
        {
            foreach (var a in accounts.Where(a => a.EvalStart == d))
            {
                int active = accounts.Count(o => EvalActive(o, d) || FundedActive(o, d));
                if (active < prm.MaxEvalPlusFundedHousehold) { opened.Add(a.Id); status[a.Id] = "eröffnet"; }
                else status[a.Id] = $"nicht eröffnet: {prm.MaxEvalPlusFundedHousehold} Konten (Eval + Funded) im Haushalt offen";
            }
            foreach (var a in accounts.Where(a => a.FundedStart == d && opened.Contains(a.Id)))
            {
                int activeFunded = accounts.Count(o => FundedActive(o, d));
                if (activeFunded < prm.MaxFundedAccountsHousehold) { granted.Add(a.Id); status[a.Id] = "Funded"; }
                else status[a.Id] = $"bestanden, Funded nicht aktiviert: {prm.MaxFundedAccountsHousehold} Funded-Konten im Haushalt (Annahme)";
            }
            var live = accounts.FirstOrDefault(a => granted.Contains(a.Id) && a.ReachedLastSimPayout && a.FundedEnd == d);
            if (live is not null) { liveIdx = d; liveId = live.Id; status[live.Id] = "Live-Übergang (frühester möglicher Tag, Ermessen)"; }
        }
        var res = new List<LtHouseholdAccount>();
        foreach (var a in accounts)
        {
            bool isLive = a.Id == liveId;
            var pays = granted.Contains(a.Id) ? a.Payouts : Array.Empty<LtPayout>();
            var kept = pays.Where(po => isLive || liveIdx is null || idx[po.Day] < liveIdx).ToList();
            string? closedOn = null;
            if (liveIdx is { } L && !isLive && opened.Contains(a.Id))
            {
                bool activeAtLive = (a.EvalStart <= L && L <= a.EvalEnd) || (granted.Contains(a.Id) && a.FundedStart <= L && L <= a.FundedEnd)
                    || (granted.Contains(a.Id) && a.FundedStart > L);
                if (activeAtLive) { closedOn = days[L]; status[a.Id] = "durch Live-Übergang geschlossen"; }
            }
            res.Add(new LtHouseholdAccount(a.Id, opened.Contains(a.Id), granted.Contains(a.Id), status[a.Id], closedOn, kept, a.Payouts.Count - kept.Count));
        }
        var notes = new List<string>
        {
            "Live-Übergang nach Ermessen des Lucid-Risikoteams (LIVE-NEW): Zeitpunkt, Eintritt und Auswahl des Kontos sind nicht simulierbar; angenommen ist der früheste mögliche Tag (Payout 5).",
            "Gleichtägige Auszahlungen anderer Konten am Live-Tag entfallen (Reihenfolge unbekannt, konservativ).",
            "Ein bestandenes Konto ohne freien Funded-Platz bekommt kein Funded-Konto (Annahme; die Folge ist offiziell nicht beschrieben).",
        };
        return new LtHouseholdResult(res, liveIdx is { } li ? days[li] : null, liveId, res.Sum(a => a.KeptTrader), res.Sum(a => a.DroppedPayouts), notes);
    }
}
