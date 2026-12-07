using System.Globalization;

namespace TradingBot.Backtesting.Ohlc;

// DailyTradeManagementEngine (docs/DAILY_TRADE_MANAGEMENT_RULES.md, Abschnitt 3): strategieübergreifende Entscheidung vor jedem NEUEN Einstieg.
// Sieht nur realisierte Ergebnisse (Netto nach Kosten) bereits abgeschlossener Trades. Offene Positionen werden nicht angefasst.
// Tagesstopp gilt bis zum nächsten Handelstag; London → New York setzt nur den Session-Zähler zurück. Nur Simulation – keine Orders.

public enum DtmAction { Allow, Wait, ReducedRisk, StopSession, StopDay }

/// <summary>Feste Tagesregeln. R-Schwellen in Tages-R (vor dem Tag festgelegt); null = Regel aus.</summary>
public sealed record DtmRules(string Id, string Label, int? MaxTradesPerDay = null, int? MaxTradesPerSession = null, int? StopAfterWins = null,
    int? StopAfterLosses = null, decimal? StopAtProfitR = null, int MinTradesForProfitStop = 0, decimal? StopAtLossR = null, decimal? TrailArmR = null,
    decimal? TrailGivebackR = null, int? ReduceAfterLosses = null, decimal ReduceFactor = 0.5m)
{
    public bool UsesR => StopAtProfitR is not null || StopAtLossR is not null || TrailArmR is not null;
}

/// <summary>Zustand nach dem letzten Ereignis (alles realisiert, USD nach Kosten).</summary>
public sealed record DtmState(string Day, string Session, int Trades, int SessionTrades, int Wins, int Losses, int ConsecWins, int ConsecLosses,
    decimal DayNet, decimal GrossProfit, decimal GrossLoss, decimal DayHigh, decimal Giveback, decimal? RUsd, decimal? RemainingBudget, decimal OpenRisk,
    DtmAction? Stop, string? StopReason, string StopKind);

/// <summary>Ereignis für Journal/Replay: Entscheidung vor einem Einstieg oder Abschluss eines Trades (mit Zustand danach).</summary>
public sealed record DtmEvent(DateTimeOffset At, string Kind, int EntryId, string Session, DtmAction? Action, string Reason, DtmState State, decimal? Net);

public sealed record DtmDecision(DtmAction Action, string Reason);

public sealed class DailyTradeManagementEngine
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string U(decimal x) => x.ToString("#,##0.00", De) + " USD";
    private static string Rr(decimal x) => x.ToString("+0.0#;−0.0#;0", De) + "R";

    public DtmRules Rules { get; }
    private readonly Func<string, decimal?> _rOfDay;
    private readonly List<DtmEvent> _log = new();
    public IReadOnlyList<DtmEvent> Log => _log;

    private string _day = "", _session = "";
    private int _trades, _sessionTrades, _wins, _losses, _cw, _cl;
    private decimal _net, _gp, _gl, _high, _openRisk;
    private decimal? _r;
    private DtmAction? _stop; private string? _stopReason; private string _stopKind = "";
    private bool _sessionStop; private string? _sessionStopReason;

    /// <param name="rOfDay">Tages-R in USD für 1 MNQ (vor dem Tag festgelegt) oder null = nicht bestimmbar → R-Regeln inaktiv.</param>
    public DailyTradeManagementEngine(DtmRules rules, Func<string, decimal?> rOfDay) { Rules = rules; _rOfDay = rOfDay; }

    public DtmState State => new(_day, _session, _trades, _sessionTrades, _wins, _losses, _cw, _cl, _net, _gp, _gl, _high, _high - _net, _r,
        Rules.StopAtLossR is { } l && _r is { } r ? Math.Round(l * r + _net, 2) : null, _openRisk, _stop, _stopReason, _stopKind);

    private void Roll(string day, string session)
    {
        if (day != _day)
        {
            _day = day; _session = session; _trades = _sessionTrades = _wins = _losses = _cw = _cl = 0;
            _net = _gp = _gl = _high = _openRisk = 0m; _r = _rOfDay(day); _stop = null; _stopReason = null; _stopKind = ""; _sessionStop = false; _sessionStopReason = null;
        }
        else if (session != _session) { _session = session; _sessionTrades = 0; _sessionStop = false; _sessionStopReason = null; }
    }

    /// <summary>Stoppbedingungen (Reihenfolge fest). Liefert null, wenn kein Stopp greift.</summary>
    private (DtmAction A, string Reason, string Kind)? Check()
    {
        var p = Rules;
        if (p.StopAtLossR is { } lr && _r is { } r1 && _net <= -lr * r1)
            return (DtmAction.StopDay, $"Tagesverlustgrenze {Rr(-lr)} erreicht: Tagesnetto {U(_net)} ≤ {U(-lr * r1)} (1R = {U(r1)})", "loss");
        if (p.StopAfterLosses is { } sl && _cl >= sl)
            return (DtmAction.StopDay, $"{_cl} Verluste in Folge – Schluss für heute", "loss");
        if (p.StopAfterWins is { } sw && _cw >= sw)
            return (DtmAction.StopDay, $"{_cw} Gewinner in Folge – Schluss für heute", "target");
        if (p.StopAtProfitR is { } pr && _r is { } r2 && _trades >= p.MinTradesForProfitStop && _net >= pr * r2)
            return (DtmAction.StopDay, $"Tagesziel {Rr(pr)} erreicht: Tagesnetto {U(_net)} ≥ {U(pr * r2)}{(p.MinTradesForProfitStop > 0 ? $" nach {_trades} Trades" : "")}", "target");
        if (p.TrailArmR is { } ta && p.TrailGivebackR is { } tg && _r is { } r3 && _high >= ta * r3 && _high - _net >= tg * r3)
            return (DtmAction.StopDay, $"Gewinnschutz: Tageshoch {U(_high)} (≥ {Rr(ta)}), davon {U(_high - _net)} zurückgegeben (≥ {tg.ToString("0.#", De)}R)", "target");
        if (p.MaxTradesPerDay is { } md && _trades >= md)
            return (DtmAction.StopDay, $"max. {md} Trades pro Tag erreicht", "count");
        if (p.MaxTradesPerSession is { } ms && _sessionTrades >= ms)
            return (DtmAction.StopSession, $"max. {ms} Trades in dieser Session erreicht – nächste Session wieder erlaubt", "count");
        return null;
    }

    private string RNote => Rules.UsesR && _r is null ? " (Tages-R nicht bestimmbar – R-Regeln heute inaktiv)" : "";

    /// <summary>Entscheidung vor einem neuen Einstieg (keine Position offen).</summary>
    public DtmDecision Decide(string day, string session, DateTimeOffset at, int entryId, decimal plannedRiskUsd)
    {
        Roll(day, session);
        DtmDecision d;
        if (_stop is DtmAction.StopDay) d = new(DtmAction.StopDay, _stopReason!);
        else if (_sessionStop) d = new(DtmAction.StopSession, _sessionStopReason!);
        else if (Check() is { } c)
        {
            if (c.A == DtmAction.StopDay) { _stop = c.A; _stopReason = c.Reason; _stopKind = c.Kind; }
            else { _sessionStop = true; _sessionStopReason = c.Reason; }
            d = new(c.A, c.Reason);
        }
        else if (Rules.ReduceAfterLosses is { } ra && _cl >= ra) d = new(DtmAction.ReducedRisk, $"{_cl} Verluste in Folge – halbes Risiko");
        else d = new(DtmAction.Allow, $"erlaubt: Trade {_trades + 1} des Tages, {_sessionTrades + 1} der Session{RNote}");
        if (d.Action is DtmAction.Allow or DtmAction.ReducedRisk) _openRisk = plannedRiskUsd;
        _log.Add(new DtmEvent(at, "Entscheidung", entryId, session, d.Action, d.Reason, State, null));
        return d;
    }

    /// <summary>Signal, während eine Position offen ist (max. 1 Position): WAIT, Zustand unverändert.</summary>
    public void PositionOpen(string day, string session, DateTimeOffset at, int entryId)
    {
        Roll(day, session);
        _log.Add(new DtmEvent(at, "Entscheidung", entryId, session, DtmAction.Wait, "Position offen – max. 1 Position, Signal verfällt", State, null));
    }

    /// <summary>Signal, das aus anderem Grund nicht handelbar war (R-Grenzen, Close-Out …) – nur fürs Journal.</summary>
    public void NotTradable(string day, string session, DateTimeOffset at, int entryId, string reason)
    {
        Roll(day, session);
        _openRisk = 0m;
        _log.Add(new DtmEvent(at, "Entscheidung", entryId, session, null, reason, State, null));
    }

    /// <summary>Trade abgeschlossen: Zustand fortschreiben, danach Stoppbedingungen prüfen (Status sofort sichtbar).</summary>
    public void OnClosed(string day, string session, DateTimeOffset exitAt, int entryId, decimal net)
    {
        Roll(day, session);
        _trades++; _sessionTrades++; _openRisk = 0m;
        if (net > 0) { _wins++; _cw++; _cl = 0; _gp += net; }
        else { _losses++; _cl++; _cw = 0; _gl += net; }
        _net += net; _high = Math.Max(_high, _net);
        string reason = $"Trade {_trades} geschlossen: {U(net)}, Tagesnetto {U(_net)}" + (_r is { } r ? $" ({Rr(Math.Round(_net / r, 2))})" : "");
        DtmAction? a = null;
        if (_stop is null && Check() is { } c)
        {
            if (c.A == DtmAction.StopDay) { _stop = c.A; _stopReason = c.Reason; _stopKind = c.Kind; }
            else { _sessionStop = true; _sessionStopReason = c.Reason; }
            a = c.A; reason += " → " + c.Reason;
        }
        _log.Add(new DtmEvent(exitAt, "Abschluss", entryId, session, a, reason, State, net));
    }

    // ------------------------------------------------------------------ feste Varianten (vor dem Lauf festgelegt)
    public static readonly DtmRules D0 = new("D0", "Keine zusätzliche Begrenzung");
    public static readonly DtmRules[] Presets =
    {
        D0,
        new("D1", "Max. 2 Trades pro Tag", MaxTradesPerDay: 2),
        new("D2", "Max. 3 Trades pro Tag", MaxTradesPerDay: 3),
        new("D3", "Max. 2 Trades pro Session", MaxTradesPerSession: 2),
        new("D4", "Nach 2 Gewinnern in Folge Schluss", StopAfterWins: 2),
        new("D5", "≥ 2 Trades und ≥ +2R → Schluss", StopAtProfitR: 2m, MinTradesForProfitStop: 2),
        new("D6", "+2R Tagesgewinn → Schluss", StopAtProfitR: 2m),
        new("D7", "+3R Tagesgewinn → Schluss", StopAtProfitR: 3m),
        new("D8", "Nach 2 Verlusten in Folge Schluss", StopAfterLosses: 2),
        new("D9", "−2R Tagesverlust → Schluss", StopAtLossR: 2m),
        new("D10", "Tageshoch ≥ +2R, dann −1R Rückgang → Schluss", TrailArmR: 2m, TrailGivebackR: 1m),
        new("ST1", "SELECTIVE TRADER V1", MaxTradesPerDay: 3, StopAfterWins: 2, StopAfterLosses: 2, StopAtProfitR: 2m, MinTradesForProfitStop: 2, StopAtLossR: 2m),
    };
    public static DtmRules? Find(string id) => Presets.FirstOrDefault(x => x.Id == id);
}
