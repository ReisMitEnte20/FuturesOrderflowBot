using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TradingBot.Application.MarketState.Setups;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research.PoiPullback;

namespace TradingBot.DevDashboard.Services.Mtf;

/// <summary>Kosten eines unabhängig ausgewerteten Preisbruchs (Schatten) bei gegebener Slippage.</summary>
public sealed record PpShadowCost(int CaseId, string Direction, string Status, string? Reason, string? EntryTimeUtc, decimal? EntryRaw, decimal? EntryFill, decimal Stop, decimal? StopTicks,
    decimal? Target, string? ExitKind, string? ExitTimeUtc, decimal? ExitRaw, decimal? ExitFill, decimal? GrossPnL, decimal? Fees, decimal? NetPnL, decimal? NetPnLSlip2, bool FullSignal, bool FullEvaluable);

public sealed record PpFunnelRow(string Step, int Count, string Note);

public sealed record PpCompareRow(string Model, int Trades, int Wins, int Losses, decimal NetPnL, decimal AvgPerTrade, decimal MaxDrawdown, decimal NetPnLSlip2);

/// <summary>Bericht „POI-Pullback V1“ eines Laufs auf echten Ticks (gespeicherte Entscheidungen; das Dashboard rechnet nichts nach).</summary>
public sealed record MtfPullbackReport(string Rule, string Version, string Variant, string TestModel, string HaSource, IReadOnlyList<PpCase> Cases, IReadOnlyList<PpShadowCost> Shadows,
    IReadOnlyList<PpFunnelRow> Funnel, IReadOnlyList<PpCompareRow> Comparison, IReadOnlyList<string> DroppedWinners, IReadOnlyList<string> DroppedLosers,
    IReadOnlyList<string> Missing, string Fingerprint);

public static class PoiPullbackReport
{
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    public static string Fingerprint(PoiPullbackMtfStrategy pp)
    {
        var sb = new StringBuilder();
        foreach (var c in pp.Engine.Cases) foreach (var s in c.Steps) sb.Append(FormattableString.Invariant($"{c.Id}|{s.Kind}|{s.Event}|{s.Text}\n"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    public static MtfPullbackReport Build(PoiPullbackMtfStrategy pp, MtfRunRequest r, IReadOnlyList<MtfTrade> trades, TradingSessionSchedule? sched, decimal tick, decimal pointValue,
        decimal feePerSide, decimal slip)
    {
        DateTimeOffset from = r.EvaluateFromUtc is { Length: > 0 } ef ? DateTimeOffset.Parse(ef, CultureInfo.InvariantCulture) : DateTimeOffset.MinValue;
        bool InSession(DateTimeOffset t) => t >= from && (sched is null || sched.StateAt(t).Phase == SessionPhase.Open);
        var cases = pp.Engine.Cases.Where(c => InSession(c.ContactKnownAt)).ToList();
        // Engine-Fills an die Einstiegsprotokolle hängen.
        foreach (var c in cases)
        {
            if (c.Trade is not { } t || trades.FirstOrDefault(x => x.SignalEvent == t.SignalEvent) is not { } mt) continue;
            t.TradeIndex = mt.Index; t.EntryEvent = mt.EntryFillEvent ?? t.EntryEvent; t.EntryPrice = mt.EntryPrice; t.ExitEvent = mt.ExitFillEvent ?? t.ExitEvent;
            t.ExitTime = DateTimeOffset.Parse(mt.ExitTimeUtc, CultureInfo.InvariantCulture); t.ExitPrice = mt.ExitPrice; t.GrossPnL = mt.GrossPnL; t.Fees = mt.Fees; t.NetPnL = mt.NetPnL;
        }
        var byId = cases.ToDictionary(c => c.Id);
        PpShadowCost Cost(PpShadow s)
        {
            var c = byId[s.CaseId];
            int dir = s.Direction == "Long" ? 1 : -1;
            decimal? Net(decimal sl, out decimal? ef, out decimal? xf, out decimal? gross, out decimal? fees)
            {
                ef = xf = gross = fees = null;
                if (s.Status != "beendet" || s.EntryRaw is null || s.ExitRaw is null) return null;
                ef = s.EntryRaw + dir * sl * tick; xf = s.ExitRaw - dir * sl * tick;
                gross = (xf - ef) * dir * pointValue; fees = 2 * feePerSide;
                return gross - fees;
            }
            var n1 = Net(slip, out var e1, out var x1, out var g1, out var f1);
            var n2 = Net(2, out _, out _, out _, out _);
            return new PpShadowCost(s.CaseId, s.Direction, s.Status, s.Reason, s.EntryTime is { } et ? Iso(et) : null, s.EntryRaw, e1, s.Stop, s.StopTicks, s.Target, s.ExitKind,
                s.ExitTime is { } xt ? Iso(xt) : null, s.ExitRaw, x1, g1, f1, n1, n2, c.FullSignal, c.FullEvaluable);
        }
        var shadows = pp.Shadows.Where(s => byId.ContainsKey(s.CaseId)).Select(Cost).ToList();

        int sessions = sched is null ? 1 : cases.Select(c => sched.StateAt(c.ContactKnownAt).Current?.Id).Distinct().Count();
        var funnel = new List<PpFunnelRow>
        {
            new("Sessions mit Kontakt", sessions, "offene Sessionfenster ab Start, in denen mindestens ein POI-Kontakt lag"),
            new("POI-Kontakte", cases.Count, "Kandidaten (überlappende Zonen = ein Kandidat)"),
            new("Rücksetzer begonnen", cases.Count(c => c.Counters.Count > 0), "mindestens eine Gegenkerze nach dem Impuls bzw. in die Zone"),
            new("verfallen: Zone durchbrochen", cases.Count(c => c.EndReason?.StartsWith("Zone durchbrochen") == true), "Schluss jenseits der Zone vor dem Gegenimpuls (A)"),
            new("verfallen: 4. Gegenkerze", cases.Count(c => c.EndReason?.StartsWith("vierte Gegenkerze") == true), "Rücksetzer länger als 3 Gegenkerzen des Ausführungscharts"),
            new("verfallen: Strukturbruch", cases.Count(c => c.EndReason?.StartsWith("Strukturbruch") == true), "Rohpreis jenseits des Reaktionsextrems"),
            new("verfallen: Zeit/Daten/Session", cases.Count(c => c.Status == "verfallen" && c.EndReason is { } e && !e.StartsWith("Zone") && !e.StartsWith("vierte") && !e.StartsWith("Struktur")), "15 min ohne Bruch, Datenende/-lücke, Sessionwechsel"),
            new("gültige Rücksetzer (1–3 Gegenkerzen bis zum Bruch)", cases.Count(c => c.BaseSignal), "= Preisbrüche; ohne Bruch kein Abschluss des Rücksetzers"),
            new("Heavy-Absorption-Marker (1m, Session)", pp.Engine.Absorptions.Count(a => InSession(a.KnownAt)), "Sell- und Buy-Marker im Docht, abgeschlossene Kerzen"),
            new("Preisbrüche (Baseline-Signale)", cases.Count(c => c.BaseSignal), "Rohtrade ≥ Triggerlinie + 1 Tick"),
            new("davon Absorption erfüllt", cases.Count(c => c.BaseSignal && c.AbsorptionResult == "erfüllt"), "Heavy-Absorption-Marker der Gegenseite in der Bewegung (Näherung)"),
            new("davon starker Deltaflip", cases.Count(c => c.BaseSignal && c.DeltaResult == "erfüllt"), "Δ beim Bruch ≥ 1,5 × Ø|Δ|"),
            new("davon nicht auswertbar", cases.Count(c => c.BaseSignal && !c.FullEvaluable), "< 100 1m-Kerzen für Heavy Absorption oder < 10 4RxV-Kerzen für die Deltareferenz"),
            new("Hauptmodell-Signale", cases.Count(c => c.FullSignal), "Absorption + starker Deltaflip"),
            new("ausgeführte Trades dieses Laufs", trades.Count, pp.Full ? "Hauptmodell, höchstens eine Position" : "Baseline, höchstens eine Position"),
        };

        PpCompareRow Row(string name, IReadOnlyList<PpShadowCost> xs)
        {
            var done = xs.Where(x => x.NetPnL is not null).OrderBy(x => x.ExitTimeUtc, StringComparer.Ordinal).ToList();
            decimal bal = 0, peak = 0, dd = 0;
            foreach (var x in done) { bal += x.NetPnL!.Value; peak = Math.Max(peak, bal); dd = Math.Max(dd, peak - bal); }
            decimal net = done.Sum(x => x.NetPnL!.Value);
            return new PpCompareRow(name, done.Count, done.Count(x => x.NetPnL > 0), done.Count(x => x.NetPnL <= 0), net, done.Count > 0 ? Math.Round(net / done.Count, 2) : 0, dd,
                done.Sum(x => x.NetPnLSlip2 ?? 0));
        }
        var evaluable = shadows.Where(s => s.FullEvaluable).ToList();
        var cmp = new List<PpCompareRow>
        {
            Row("Baseline – alle Preisbrüche (unabhängig)", shadows),
            Row("Baseline – nur auswertbare Kandidaten (unabhängig)", evaluable),
            Row("Hauptmodell – dieselben auswertbaren Kandidaten (unabhängig)", evaluable.Where(s => s.FullSignal).ToList()),
        };
        decimal eBal = 0, ePeak = 0, eDd = 0;
        foreach (var t in trades) { eBal += t.NetPnL; ePeak = Math.Max(ePeak, eBal); eDd = Math.Max(eDd, ePeak - eBal); }
        cmp.Add(new PpCompareRow($"{(pp.Full ? "Hauptmodell" : "Baseline")} – ausführbares Konto (max. 1 Position, Engine-Fills)", trades.Count, trades.Count(t => t.NetPnL > 0),
            trades.Count(t => t.NetPnL <= 0), trades.Sum(t => t.NetPnL), trades.Count > 0 ? Math.Round(trades.Sum(t => t.NetPnL) / trades.Count, 2) : 0, eDd, 0));
        string D(PpShadowCost x) => FormattableString.Invariant($"#{x.CaseId} {x.Direction} {x.EntryTimeUtc?[11..19]} {x.ExitKind} netto {x.NetPnL:0.##} $ – {byId[x.CaseId].Sentence}");
        var dropped = evaluable.Where(s => !s.FullSignal && s.NetPnL is not null).ToList();
        var missing = new List<string>();
        int ne = cases.Count(c => c.BaseSignal && !c.FullEvaluable);
        if (ne > 0) missing.Add($"{ne} Preisbruch/-brüche nicht auswertbar (Vorgeschichte für Heavy Absorption < 100 1m-Kerzen bzw. Deltareferenz < 10 4RxV-Kerzen) – zählen im Vergleich nicht.");
        missing.Add("Heavy Absorption: Nachbau; ob die Screenshot-Marker aus genau diesem Indikator stammen, ist ungeprüft.");
        return new MtfPullbackReport(PoiPullbackEngine.RuleName, PoiPullbackEngine.RuleVersion, pp.Variant, PoiPullbackMtfStrategy.TestModel, PoiPullbackMtfStrategy.HaSource,
            cases, shadows, funnel, cmp, dropped.Where(x => x.NetPnL > 0).Select(D).ToList(), dropped.Where(x => x.NetPnL <= 0).Select(D).ToList(), missing, Fingerprint(pp));
    }
}
