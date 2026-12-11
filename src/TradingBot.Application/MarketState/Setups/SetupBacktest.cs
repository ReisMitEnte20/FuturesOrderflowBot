using TradingBot.Application.MarketState.Parity;
using TradingBot.Domain.Enums;

namespace TradingBot.Application.MarketState.Setups;

// =====================================================================================================================
// Backtest der Regel „Gescheiterter Ausbruch mit Delta-Bestätigung“ V1 – dieselbe Regelinstanz wie der Beobachter.
// Zwei Varianten: „Basis“ und „Basis + HVN + Heavy Absorption“ (gleicher Tradestrom, gleiche Basiskandidaten).
// Testmodell v1 (KEINE optimierte Handelsregel): 1 MNQ, höchstens eine Position; Signal = Triggertrade; Einstieg als Marktorder
// frühestens beim nächsten Ereignis (Fillmodell der Tick-Engine, Slippage aus dem Profil); Stop = 1 Rohtick jenseits des
// Rohtiefs/-hochs der bestätigenden 1m-Kerze; Ziel = 2R vom TATSÄCHLICHEN Fill; Stop/Ziel werden auf Rohtrades geprüft und als
// Marktorder beim nächsten Ereignis ausgeführt; Session-Close wie bisher (SessionGate).
// =====================================================================================================================

public static class SetupVerdict
{
    public const string Met = "erfüllt", NotMet = "Filter nicht erfüllt", NotEvaluable = "nicht auswertbar", Open = "offen", NoDecision = "ohne Entscheidung";
}

/// <summary>HVN-Zone, wie sie zum Prüfzeitpunkt angezeigt war (Preisstufen des 1m-Charts).</summary>
public sealed record SetupZone(decimal Low, decimal High, DateTimeOffset ProfileStart, DateTimeOffset ProfileEnd, bool ProfileOpen, bool ContainsPoc);

public sealed class SetupHvnCheck
{
    public string Result { get; set; } = SetupVerdict.Open;
    public string Source { get; set; } = "";
    public string Text { get; set; } = "";
    public long Event { get; set; }
    public DateTimeOffset Time { get; set; }
    public decimal RawPrice { get; set; }
    /// <summary>Gehandelte Preisstufe im 1m-Chart (Rohpreis auf das Chartraster abgerundet).</summary>
    public decimal PriceLevel { get; set; }
    public SetupZone? Zone { get; set; }
    public List<SetupZone> ActiveZones { get; set; } = new();
    public int HistoryBars { get; set; }
    /// <summary>Zeilenhöhe des 1m-Charts (InstrumentInfo.TickSize im Scale-4-Chart = 1,0) – in diesen Zeilen rechnet das HVN-Original.</summary>
    public decimal RowSize { get; set; }
    public decimal InstrumentTick { get; set; }
    /// <summary>Rohpreisbereich der gehandelten Zeile (Floor-Gruppierung): [Zeile, Zeile + Zeilenhöhe − Tick].</summary>
    public decimal RowRawLow { get; set; }
    public decimal RowRawHigh { get; set; }
    /// <summary>Rohpreisbereich der geprüften Zone (getroffene oder nächstgelegene) und die Grenz-Ticks.</summary>
    public decimal? ZoneRawLow { get; set; }
    public decimal? ZoneRawHigh { get; set; }
    public decimal? LastIncludedRawTop { get; set; }
    public decimal? FirstRawAbove { get; set; }
    public decimal? FirstRawBelow { get; set; }
    public string Rule { get; set; } = "";
    /// <summary>Abdeckung des für das Original relevanten Profilverlaufs (geladene 1m-Kerzen des ATAS-Charts) durch mitgeschnittene Footprints.</summary>
    public DateTimeOffset? ChartHistoryStart { get; set; }
    public DateTimeOffset? ChartConnected { get; set; }
    public DateTimeOffset? FootprintStart { get; set; }
    public bool? HistoryCovered { get; set; }
    public string Coverage { get; set; } = "";
}

public sealed class SetupHaCheck
{
    public string Result { get; set; } = SetupVerdict.Open;
    public string Source { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>„unterer Docht“ (Long) bzw. „oberer Docht“ (Short) – geprüft über die Lage zum Kerzenkörper, nicht über Farbe/Namen.</summary>
    public string Wick { get; set; } = "";
    public long? FirstSeenEvent { get; set; }
    public DateTimeOffset? FirstSeenTime { get; set; }
    public decimal? Price { get; set; }
    public decimal? Value { get; set; }
    public decimal? Threshold { get; set; }
    public bool? PresentAtClose { get; set; }
    public decimal? PriceAtClose { get; set; }
    public decimal? ValueAtClose { get; set; }
    public long? CloseEvent { get; set; }
    public int HistoryBars { get; set; }
}

public sealed class SetupFilterVerdict
{
    public string Result { get; set; } = SetupVerdict.Open;
    /// <summary>„Zugelassen, weil …“ / „Verworfen, weil …“ / „Nicht auswertbar, weil …“ – mit echten Werten.</summary>
    public string Text { get; set; } = "";
    public long? DecidedAtEvent { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public SetupHvnCheck? Hvn { get; set; }
    public SetupHaCheck? Ha { get; set; }
}

public sealed class SetupTradeRecord
{
    /// <summary>Signal | eingestiegen | beendet | nicht eingestiegen</summary>
    public string Status { get; set; } = "Signal";
    public string? Reason { get; set; }
    public long SignalEvent { get; set; }
    public DateTimeOffset SignalTime { get; set; }
    public decimal SignalRawPrice { get; set; }
    public decimal? Stop { get; set; }
    public string StopBasis { get; set; } = "";
    public long? EntryEvent { get; set; }
    public DateTimeOffset? EntryTime { get; set; }
    public decimal? EntryPrice { get; set; }
    public decimal? R { get; set; }
    public decimal? Target { get; set; }
    /// <summary>Ziel | Stop | Session-Close</summary>
    public string? ExitKind { get; set; }
    public long? ExitTriggerEvent { get; set; }
    public DateTimeOffset? ExitTriggerTime { get; set; }
    public decimal? ExitTriggerRawPrice { get; set; }
    public long? ExitEvent { get; set; }
    public DateTimeOffset? ExitTime { get; set; }
    public decimal? ExitPrice { get; set; }
    /// <summary>Index im Engine-Journal (MtfTrade) – vom Lauf nachgetragen.</summary>
    public int? TradeIndex { get; set; }
    public decimal? GrossPnL { get; set; }
    public decimal? Fees { get; set; }
    public decimal? NetPnL { get; set; }
}

/// <summary>
/// Filter HVN Profile + Heavy Absorption auf dem 1m-Chart (Workspace „Trading321“: HA Lookback 100 / 2,0σ / nur Docht; HVN m30 70 %/80 %/5/3,
/// Berührung nach 5 Bars, 2500 Bars). Quelle offline: C#-Nachbau (keine aufgezeichneten Originalausgaben vorhanden).
///  • HVN: Die gehandelte 1m-Preisstufe des Ausbruchstrades liegt in einer aktiven (unberührten) Zone, die VOR diesem Trade angezeigt war
///    (Grenzen eingeschlossen). Spätere/verschobene Zonen zählen nicht.
///  • HA: Long – nach dem Durchbruch erscheint während derselben 1m-Kerze ein Marker UNTER dem Kerzenkörper (unterer Docht) und ist beim
///    bestätigenden Schluss noch vorhanden; Short spiegelbildlich über dem Körper.
///  • Urteil: ein Filter bei vollständigen Daten verfehlt → „Filter nicht erfüllt“; sonst fehlende Vorgeschichte → „nicht auswertbar“.
/// </summary>
public sealed class HvnHaFilter
{
    public const string HvnSource = "Nachbau – HVN Profile (FuturesFlow) 1m, Profil m30, Zeilen des Scale-4-Charts: Zonengrenzen gegen ATAS ungeprüft";
    public const string HaSource = "Nachbau – Heavy Absorption (FuturesFlow) 1m: 8/8 Marker im geprüften Replay-Ausschnitt (22.11.2026)";
    private readonly HeavyAbsorptionRule _ha = new();
    private HvnProfileModel? _hvn;
    private readonly List<ParityBar> _bars = new();
    private readonly Dictionary<int, SetupCandidate> _tracking = new();
    private ParityBar? _prevOpen;
    private DateTimeOffset? _seg;
    public int HvnMinutes { get; init; } = 30;
    /// <summary>Instrument-Tick (MNQ 0,25) – nur für die Anzeige der Rohpreis-Abdeckung einer Zeile.</summary>
    public decimal InstrumentTick { get; set; } = 0.25m;
    /// <summary>Nur Mitschnitte: geladene Kerzen des ATAS-1m-Charts zum Zeitpunkt T (Beginn der von der Bridge mitgeschickten Historie, Verbindungszeit).
    /// Das HVN-Original baut seine Zonen ausschließlich aus diesen Kerzen neu auf (IL: OnCalculate(0) leert den Profilspeicher, danach GetCandle je Bar).</summary>
    public Func<DateTimeOffset, (DateTimeOffset HistStart, DateTimeOffset Connected)?>? ChartHistoryAt { get; set; }
    /// <summary>Anzahl 1m-Kerzen seit Datenbeginn, ab der keine ältere (unbekannte) Zone mehr angezeigt sein kann: MaxBarsBack + Profilperiode.</summary>
    public int HvnHistoryBars => 2500 + HvnMinutes;
    /// <summary>Vollständige 1m-Kerzen seit Beginn des aktuellen Datensegments (nach einer Datenlücke wieder ab 0).</summary>
    public int HistoryBarCount => _bars.Count;

    public void OnSegmentStart(DateTimeOffset start)
    {
        _bars.Clear(); _prevOpen = null; _hvn = null; _seg = start;
        foreach (var c in _tracking.Values) if (c.Filter is { } f && f.Result == SetupVerdict.Open) { f.Result = SetupVerdict.NoDecision; f.Text = "Ohne Entscheidung: Datenlücke vor dem 1m-Schluss."; }
        _tracking.Clear();
    }

    /// <summary>Datenende: noch offene Urteile mit Grund abschließen.</summary>
    public void Finish()
    {
        foreach (var c in _tracking.Values) if (c.Filter is { } f && f.Result == SetupVerdict.Open) { f.Result = SetupVerdict.NoDecision; f.Text = "Ohne Entscheidung: Datenende vor dem bestätigenden 1m-Schluss."; }
        _tracking.Clear();
    }

    public void OnEvent(MarketSnapshot s, FailedBreakoutDeltaSetup rule)
    {
        _seg ??= s.MarketTime;
        decimal grid = s.M1.Grid > 0 ? s.M1.Grid : 0.25m;
        _hvn ??= new HvnProfileModel(grid) { TimeFrameMinutes = HvnMinutes };

        // (a) HVN beim Ausbruch – Zonen im Zustand VOR diesem Trade.
        foreach (var c in rule.CreatedThisEvent)
        {
            c.Filter = new SetupFilterVerdict { Hvn = CheckHvn(c, s, grid), Ha = new SetupHaCheck { Source = HaSource, Wick = c.Direction == "Long" ? "unterer Docht" : "oberer Docht" } };
            _tracking[c.Id] = c;
        }

        // (b) Modelle mit diesem Ereignis fortschreiben.
        if (s.M1.ClosedOnThisEvent && s.M1.LastClosed is { } lc && lc.Start >= _seg)
        {
            var pb = ParityBar.From(lc);
            _bars.Add(pb);
            _hvn.OnBarClosed(pb);
        }
        var open = s.M1.Current is { } cur && cur.Start >= _seg ? ParityBar.From(cur) : null;
        if (open is not null) _hvn.Touch(open, s.MarketTime);

        // (c) Heavy Absorption während der Ausbruchskerze, Entscheidung beim bestätigenden Schluss.
        foreach (var c in _tracking.Values.ToList())
        {
            var ha = c.Filter!.Ha!;
            if (rule.ConfirmedThisEvent.Contains(c)) { FinalHa(c, ha, s); Decide(c, s); _tracking.Remove(c.Id); continue; }
            if (!rule.IsActive(c) || c.ConfirmEvent is not null)
            {
                c.Filter.Result = SetupVerdict.NoDecision;
                c.Filter.Text = $"Ohne Entscheidung: Kandidat endete vor dem bestätigenden 1m-Schluss ({c.EndReason}).";
                _tracking.Remove(c.Id); continue;
            }
            if (open is not null && open.Index == c.ConfirmBar1 && s.EventIndex >= c.BreakEvent) TrackHa(c, ha, open, s);
        }
        _prevOpen = open;
    }

    private SetupHvnCheck CheckHvn(SetupCandidate c, MarketSnapshot s, decimal grid)
    {
        var chk = new SetupHvnCheck { Source = HvnSource, Event = s.EventIndex, Time = s.MarketTime, RawPrice = s.Price, PriceLevel = Math.Floor(s.Price / grid) * grid, HistoryBars = _bars.Count,
            RowSize = grid, InstrumentTick = InstrumentTick };
        chk.RowRawLow = chk.PriceLevel; chk.RowRawHigh = chk.PriceLevel + grid - InstrumentTick;
        chk.Rule = FailedBreakoutDeltaSetup.F($"Zeile(Rohpreis) = Floor(Rohpreis / {grid}) · {grid}; erfüllt, wenn Unterkante ≤ Zeile ≤ Oberkante (Zeilen des 1m-Charts, Grenzen eingeschlossen) ⇔ Unterkante ≤ Rohpreis ≤ Oberkante + {grid - InstrumentTick}");
        var seg = _seg!.Value;
        var zones = _hvn!.ZonesNow(_prevOpen);
        int curIdx = _prevOpen?.Index ?? (_bars.Count > 0 ? _bars[^1].Index : 0);
        SetupZone View(HvnZone z) => new(z.Low, z.High, z.ProfileStart, z.ProfileStart.AddMinutes(HvnMinutes), z.ProfileOpen, z.ContainsPoc);
        var active = zones.Where(z => !z.Touched && (z.ProfileOpen || z.EndBar >= curIdx - 2500)).ToList();
        var reliable = active.Where(z => z.ProfileStart >= seg).ToList();
        chk.ActiveZones = reliable.Where(z => Math.Abs(z.Low - chk.PriceLevel) <= 60 || Math.Abs(z.High - chk.PriceLevel) <= 60).Select(View).ToList();
        var hit = reliable.Where(z => z.Low <= chk.PriceLevel && chk.PriceLevel <= z.High).OrderBy(z => z.ProfileOpen).FirstOrDefault();
        var shownZone = hit ?? reliable.OrderBy(z => Math.Min(Math.Abs(z.Low - chk.PriceLevel), Math.Abs(z.High - chk.PriceLevel))).FirstOrDefault();
        if (shownZone is not null)
        {
            chk.ZoneRawLow = shownZone.Low; chk.ZoneRawHigh = shownZone.High + grid - InstrumentTick;
            chk.LastIncludedRawTop = chk.ZoneRawHigh; chk.FirstRawAbove = shownZone.High + grid; chk.FirstRawBelow = shownZone.Low - InstrumentTick;
        }
        string L = FailedBreakoutDeltaSetup.T(s.MarketTime);
        if (hit is not null)
        {
            chk.Result = SetupVerdict.Met; chk.Zone = View(hit);
            chk.Text = FailedBreakoutDeltaSetup.F($"HVN erfüllt: Preisstufe {chk.PriceLevel} (Rohtrade {s.Price}; Zeile = roh {chk.RowRawLow}–{chk.RowRawHigh}) liegt in der aktiven Zone {hit.Low}–{hit.High} (roh {chk.ZoneRawLow}–{chk.ZoneRawHigh}) des Profils {FailedBreakoutDeltaSetup.T(hit.ProfileStart)[..5]}–{FailedBreakoutDeltaSetup.T(hit.ProfileStart.AddMinutes(HvnMinutes))[..5]}{(hit.ProfileOpen ? " (laufendes Profil)" : "")}, bekannt vor dem Ausbruch um {L}.");
        }
        else if (!Covered(chk, s.MarketTime, seg) || active.Any(z => z.ProfileStart < seg))
        {
            chk.Result = SetupVerdict.NotEvaluable;
            chk.Text = FailedBreakoutDeltaSetup.F($"HVN nicht auswertbar: Preisstufe {chk.PriceLevel} in keiner bekannten Zone, aber der Profilverlauf des Originals ist nicht vollständig mitgeschnitten ({chk.Coverage}).");
        }
        else
        {
            chk.Result = SetupVerdict.NotMet;
            chk.Text = FailedBreakoutDeltaSetup.F($"HVN nicht erfüllt: Preisstufe {chk.PriceLevel} (Rohtrade {s.Price}) liegt in keiner aktiven Zone ({(chk.ActiveZones.Count == 0 ? "keine Zone in ±60 Punkten" : string.Join(", ", chk.ActiveZones.Select(z => FailedBreakoutDeltaSetup.F($"{z.Low}–{z.High}"))))}); Profilverlauf abgedeckt ({chk.Coverage}).");
        }
        return chk;
    }

    /// <summary>„Nicht erfüllt“ nur bei nachweislich vollständigem Profilverlauf: entweder ≥ 2530 vollständige 1m-Kerzen seit Datenbeginn, oder (Mitschnitt)
    /// der ATAS-1m-Chart hatte zum Zeitpunkt T keine Kerze vor dem Footprint-Beginn (belegt durch die bei Verbindung mitgeschickte Chart-Historie).</summary>
    private bool Covered(SetupHvnCheck chk, DateTimeOffset t, DateTimeOffset seg)
    {
        chk.FootprintStart = seg;
        if (_bars.Count >= HvnHistoryBars) { chk.HistoryCovered = true; chk.Coverage = $"{_bars.Count} vollständige 1m-Kerzen ≥ {HvnHistoryBars}"; return true; }
        if (ChartHistoryAt?.Invoke(t) is { } h)
        {
            chk.ChartHistoryStart = h.HistStart; chk.ChartConnected = h.Connected;
            bool ok = h.HistStart >= seg;
            chk.HistoryCovered = ok;
            chk.Coverage = $"ATAS-1m-Chart geladen ab {FailedBreakoutDeltaSetup.T(h.HistStart)} (Bridge-Historie bei Verbindung {FailedBreakoutDeltaSetup.T(h.Connected)}), Footprint ab {FailedBreakoutDeltaSetup.T(seg)}"
                + (ok ? " – keine Kerze ohne Footprint" : " – Kerzen davor ohne Footprint");
            return ok;
        }
        chk.HistoryCovered = false;
        chk.Coverage = $"nur {_bars.Count} von {HvnHistoryBars} 1m-Kerzen, geladener Chartverlauf unbelegt";
        return false;
    }

    private bool InWick(SetupCandidate c, ParityBar b, decimal price) => c.Direction == "Long" ? price < Math.Min(b.Open, b.Close) : price > Math.Max(b.Open, b.Close);

    private (decimal? Thr, HaMarker? Marker, string? Missing) Evaluate(SetupCandidate c, IReadOnlyList<ParityBar> window)
    {
        var (thr, markers, missing) = _ha.Evaluate(window, window.Count - 1);
        if (missing is not null || thr is null) return (thr, null, missing ?? "keine Schwelle");
        var b = window[^1];
        return (thr, markers.FirstOrDefault(m => InWick(c, b, m.Price)), null);
    }

    private void TrackHa(SetupCandidate c, SetupHaCheck ha, ParityBar open, MarketSnapshot s)
    {
        ha.HistoryBars = _bars.Count + 1;
        if (_bars.Count + 1 < _ha.Lookback) return;
        var window = _bars.Skip(Math.Max(0, _bars.Count - (_ha.Lookback - 1))).Append(open).ToList();
        var (thr, m, _) = Evaluate(c, window);
        if (m is not null && ha.FirstSeenEvent is null)
        { ha.FirstSeenEvent = s.EventIndex; ha.FirstSeenTime = s.MarketTime; ha.Price = m.Price; ha.Value = m.Volume; ha.Threshold = thr; }
    }

    private void FinalHa(SetupCandidate c, SetupHaCheck ha, MarketSnapshot s)
    {
        ha.CloseEvent = s.EventIndex;
        ha.HistoryBars = _bars.Count;
        var bar = _bars.LastOrDefault(b => b.Index == c.ConfirmBar1);
        if (bar is null) { ha.Result = SetupVerdict.NotEvaluable; ha.Text = "Heavy Absorption nicht auswertbar: Ausbruchskerze nicht vollständig aufgezeichnet."; return; }
        if (_bars.Count < _ha.Lookback)
        {
            ha.Result = SetupVerdict.NotEvaluable;
            ha.Text = FailedBreakoutDeltaSetup.F($"Heavy Absorption nicht auswertbar: nur {_bars.Count} von {_ha.Lookback} 1m-Kerzen Vorgeschichte (Schwelle braucht 100 Kerzen).");
            return;
        }
        int i = _bars.IndexOf(bar);
        var window = _bars.Skip(Math.Max(0, i - (_ha.Lookback - 1))).Take(i - Math.Max(0, i - (_ha.Lookback - 1)) + 1).ToList();
        var (thr, m, _) = Evaluate(c, window);
        ha.PresentAtClose = m is not null; ha.PriceAtClose = m?.Price; ha.ValueAtClose = m?.Volume;
        ha.Threshold ??= thr;
        string where = c.Direction == "Long" ? "unteren Docht (unter dem Körper)" : "oberen Docht (über dem Körper)";
        if (ha.FirstSeenEvent is not null && m is not null)
        {
            ha.Result = SetupVerdict.Met;
            ha.Text = FailedBreakoutDeltaSetup.F($"Heavy Absorption erfüllt: Marker im {where} bei {ha.Price} (Wert {ha.Value}, Schwelle {Math.Round(ha.Threshold ?? 0, 2)}) erstmals um {FailedBreakoutDeltaSetup.T(ha.FirstSeenTime!.Value)}, beim 1m-Schluss noch vorhanden bei {m.Price} (Wert {m.Volume}).");
        }
        else
        {
            ha.Result = SetupVerdict.NotMet;
            ha.Text = ha.FirstSeenEvent is null
                ? FailedBreakoutDeltaSetup.F($"Heavy Absorption nicht erfüllt: kein Marker im {where} nach dem Durchbruch (Schwelle bei Schluss {Math.Round(thr ?? 0, 2)}).")
                : FailedBreakoutDeltaSetup.F($"Heavy Absorption nicht erfüllt: Marker bei {ha.Price} erschien um {FailedBreakoutDeltaSetup.T(ha.FirstSeenTime!.Value)}, war beim 1m-Schluss aber nicht mehr vorhanden.");
        }
    }

    private static void Decide(SetupCandidate c, MarketSnapshot s)
    {
        var f = c.Filter!; var h = f.Hvn!; var a = f.Ha!;
        static string? Part(string result, string want, string text) => result == want ? text.TrimEnd('.') : null;
        f.DecidedAtEvent = s.EventIndex; f.DecidedAt = s.MarketTime;
        if (h.Result == SetupVerdict.NotMet || a.Result == SetupVerdict.NotMet)
        { f.Result = SetupVerdict.NotMet; f.Text = "Verworfen, weil " + string.Join(" und ", new[] { Part(h.Result, SetupVerdict.NotMet, h.Text), Part(a.Result, SetupVerdict.NotMet, a.Text) }.Where(t => t is not null)) + "."; }
        else if (h.Result == SetupVerdict.NotEvaluable || a.Result == SetupVerdict.NotEvaluable)
        { f.Result = SetupVerdict.NotEvaluable; f.Text = "Nicht auswertbar, weil " + string.Join(" und ", new[] { Part(h.Result, SetupVerdict.NotEvaluable, h.Text), Part(a.Result, SetupVerdict.NotEvaluable, a.Text) }.Where(t => t is not null)) + "."; }
        else { f.Result = SetupVerdict.Met; f.Text = $"Zugelassen, weil {h.Text.TrimEnd('.')} und {a.Text}"; }
    }
}

/// <summary>Strategie für den Backtest: dieselbe Regel wie der Beobachter, optional mit HVN/HA-Filter. Erzeugt nur Signale (keine Orders).</summary>
/// <summary>Welche Filterurteile einen Einstieg zulassen.</summary>
public enum SetupFilterMode { None, HvnAndHa, HvnOnly, HaOnly }

public sealed class SetupBacktestStrategy : IGatedSetupStrategy
{
    public long? PendingSignalEvent => _pending?.T.SignalEvent;
    public const string IdBase = "fehlausbruch-delta-v1", IdFiltered = "fehlausbruch-delta-v1-hvn-ha";
    public const string TestModel = "Testmodell v1 (keine optimierte Handelsregel): 1 MNQ, höchstens eine Position; Signal = Triggertrade; Einstieg als Marktorder frühestens beim nächsten Ereignis; "
        + "Stop = 1 Rohtick unter dem tiefsten (Long) bzw. über dem höchsten (Short) tatsächlich gehandelten Rohpreis der bestätigenden 1m-Kerze; Ziel = 2R, R = |Fill − Stop|; "
        + "Stop/Ziel werden auf Rohtrades geprüft (≤ Stop / ≥ Ziel bei Long) und als Marktorder beim nächsten Ereignis ausgeführt; liegt der Stop beim möglichen Fill auf der falschen Seite oder ist R = 0, wird der Einstieg verworfen; Session-Close wie bisher.";
    private long _lastEvent;
    private (SetupCandidate C, SetupTradeRecord T)? _pending, _open;
    private bool _exitSent;
    private string? _fillRejected;

    public const string IdHvnOnly = "fehlausbruch-delta-v1-hvn", IdHaOnly = "fehlausbruch-delta-v1-ha";
    /// <summary>Vergleichsvariante (Strategiesuche V2): dieselben Kandidaten, Einstieg ohne 4RxV/Delta direkt nach dem 1m-Schluss.</summary>
    public const string IdWithoutOrderflow = "fehlausbruch-v1-ohne-orderflow";
    public SetupBacktestStrategy(bool withFilters) : this(withFilters ? SetupFilterMode.HvnAndHa : SetupFilterMode.None) { }
    /// <summary>Filtervariante: beide Filter (eingefrorene V1-Variante) oder – nur zur Filteranalyse auf der Entwicklung – nur HVN bzw. nur Heavy Absorption.
    /// Beide Filterteile werden immer berechnet; die Variante bestimmt nur, welches Urteil einen Einstieg zulässt.</summary>
    public SetupBacktestStrategy(SetupFilterMode mode, bool withoutOrderflow = false)
    {
        Mode = mode; WithFilters = mode != SetupFilterMode.None; Filter = WithFilters ? new HvnHaFilter() : null;
        WithoutOrderflow = withoutOrderflow; Rule = new FailedBreakoutDeltaSetup(withoutOrderflowTrigger: withoutOrderflow);
    }
    /// <summary>Einstieg ohne 4RxV/Delta (Vergleichsvariante); sonst Regel V1.</summary>
    public bool WithoutOrderflow { get; }
    public static SetupBacktestStrategy ForId(string id) => id switch
    {
        IdBase => new(SetupFilterMode.None), IdFiltered => new(SetupFilterMode.HvnAndHa), IdHvnOnly => new(SetupFilterMode.HvnOnly), IdHaOnly => new(SetupFilterMode.HaOnly),
        IdWithoutOrderflow => new(SetupFilterMode.None, withoutOrderflow: true),
        _ => throw new ArgumentException($"Unbekannte Variante: {id}"),
    };
    public static bool IsSetupId(string? id) => id is IdBase or IdFiltered or IdHvnOnly or IdHaOnly or IdWithoutOrderflow;
    public SetupFilterMode Mode { get; }
    public bool WithFilters { get; }
    /// <summary>Urteil, das in dieser Variante über den Einstieg entscheidet (null = ohne Filter).</summary>
    public (string? Result, string? Text) Verdict(SetupCandidate c) => Mode switch
    {
        SetupFilterMode.HvnAndHa => (c.Filter?.Result, c.Filter?.Text),
        SetupFilterMode.HvnOnly => (c.Filter?.Hvn?.Result, c.Filter?.Hvn?.Text),
        SetupFilterMode.HaOnly => (c.Filter?.Ha?.Result, c.Filter?.Ha?.Text),
        _ => (null, null),
    };
    private decimal _tick = 0.25m;
    public decimal TickSize { get => _tick; set { _tick = value; if (Filter is not null) Filter.InstrumentTick = value; } }
    public FailedBreakoutDeltaSetup Rule { get; }
    public HvnHaFilter? Filter { get; }
    /// <summary>Testfenster: nur Kandidaten mit Ausbruch in [Von, Bis) dürfen einen Einstieg auslösen; davor ist Vorlauf (Indikatoraufbau).</summary>
    public DateTimeOffset? EntriesFromUtc { get; set; }
    public DateTimeOffset? EntriesToUtc { get; set; }
    public bool InWindow(SetupCandidate c) => (EntriesFromUtc is null || c.BreakTime >= EntriesFromUtc) && (EntriesToUtc is null || c.BreakTime < EntriesToUtc);
    public string Variant => WithoutOrderflow ? "Basis ohne Orderflow (Einstieg nach 1m-Schluss)" : Mode switch { SetupFilterMode.HvnAndHa => "Basis + HVN + Heavy Absorption", SetupFilterMode.HvnOnly => "Basis + nur HVN", SetupFilterMode.HaOnly => "Basis + nur Heavy Absorption", _ => "Basis" };
    public string Name => $"{FailedBreakoutDeltaSetup.RuleName} · {Variant}";
    public string Version => $"Regel {FailedBreakoutDeltaSetup.RuleVersion} · Testmodell v1";
    public IReadOnlyDictionary<string, string> Parameters => new Dictionary<string, string>
    {
        ["Variante"] = Variant, ["Testmodell"] = TestModel,
        ["HVN"] = Mode is SetupFilterMode.HvnAndHa or SetupFilterMode.HvnOnly ? HvnHaFilter.HvnSource : "aus",
        ["Heavy Absorption"] = Mode is SetupFilterMode.HvnAndHa or SetupFilterMode.HaOnly ? HvnHaFilter.HaSource : "aus",
    };
    public IReadOnlyList<string> Requires => new[] { "trades", "aggressor", "rangeXV" };
    /// <summary>Nur lesend (Paper-Status): Signal, das auf seinen Fill wartet.</summary>
    public (SetupCandidate Candidate, SetupTradeRecord Trade)? Pending => _pending;
    /// <summary>Nur lesend (Paper-Status): offene Position mit Stop/Ziel.</summary>
    public (SetupCandidate Candidate, SetupTradeRecord Trade)? Open => _open;
    /// <summary>Nur lesend: Ausstieg (Stop/Ziel) ist ausgelöst, Fill steht aus.</summary>
    public bool ExitSent => _exitSent;
    /// <summary>Paper-Sessionregel: ein gesetztes Signal wurde nicht an die Engine gegeben (außerhalb der Session/Datensperre) → kein Einstieg.</summary>
    public void CancelPending(string reason)
    {
        if (_pending is not { } p) return;
        p.T.Status = "nicht eingestiegen"; p.T.Reason = reason; _pending = null; _fillRejected = null;
    }
    public void Reset() { }
    public void Finish() { Rule.Finish(); Filter?.Finish(); }

    public void OnSegmentStart(string sessionKey, DateTimeOffset start, bool afterData)
    {
        Rule.OnSegmentStart(sessionKey, start, afterData, _lastEvent);
        Filter?.OnSegmentStart(start);
    }

    /// <summary>Fill-Wächter der Engine: Einstieg verwerfen, wenn der Stop beim möglichen Fill nicht auf der richtigen Seite liegt (oder R = 0).</summary>
    public string? CheckFill(bool isBuy, decimal fillPrice)
    {
        if (_pending is not { } p || _open is not null || p.T.Stop is not { } stop) return null;
        bool longDir = p.C.Direction == "Long";
        if (isBuy != longDir) return null;
        if (longDir ? fillPrice > stop : fillPrice < stop) return null;
        _fillRejected = FailedBreakoutDeltaSetup.F($"Einstieg verworfen: Stop {stop} läge beim möglichen Fill {fillPrice} {(fillPrice == stop ? "genau auf dem Einstieg (R = 0)" : "auf der falschen Seite")}.");
        return _fillRejected;
    }

    public StrategyEvaluation? Evaluate(MarketSnapshot s)
    {
        _lastEvent = s.EventIndex;
        Rule.OnEvent(s);
        Filter?.OnEvent(s, Rule);
        bool longPos = s.Position == PositionSide.Long;
        var used = new List<string> { "5m-Level", "1m-Bestätigung", "4RxV-Trigger", "Rohtrades (Stop/Ziel)" };

        // 1) Einstieg gefüllt oder verworfen?
        if (_pending is { } p)
        {
            if (s.Position != PositionSide.Flat && s.PositionAvgPrice is { } fill)
            {
                var t = p.T;
                t.Status = "eingestiegen"; t.EntryEvent = s.EventIndex; t.EntryTime = s.MarketTime; t.EntryPrice = fill;
                t.R = Math.Abs(fill - t.Stop!.Value);
                t.Target = p.C.Direction == "Long" ? fill + 2 * t.R : fill - 2 * t.R;
                _open = p; _pending = null; _exitSent = false;
            }
            else if (_fillRejected is { } why) { p.T.Status = "nicht eingestiegen"; p.T.Reason = why; _pending = null; _fillRejected = null; }
        }

        // 2) Position offen: Ausstieg erkannt (Fill) oder Stop/Ziel auf Rohtrades prüfen.
        if (_open is { } o)
        {
            var t = o.T;
            if (s.Position == PositionSide.Flat)
            {
                if (!_exitSent) { t.ExitKind = "Session-Close"; t.ExitTriggerEvent = null; }
                t.Status = "beendet"; t.ExitEvent = s.EventIndex; t.ExitTime = s.MarketTime;
                _open = null; _exitSent = false;
            }
            else if (!_exitSent)
            {
                decimal raw = s.Price; bool lg = o.C.Direction == "Long";
                string? kind = lg ? (raw <= t.Stop ? "Stop" : raw >= t.Target ? "Ziel" : null) : (raw >= t.Stop ? "Stop" : raw <= t.Target ? "Ziel" : null);
                if (kind is not null)
                {
                    _exitSent = true; t.ExitKind = kind; t.ExitTriggerEvent = s.EventIndex; t.ExitTriggerTime = s.MarketTime; t.ExitTriggerRawPrice = raw;
                    var chk = new RuleCheck($"Ausstieg {kind}", "Ausstieg", "Rohtrade", "Ereignis", FailedBreakoutDeltaSetup.F($"Rohtrade {raw}"),
                        kind == "Stop" ? FailedBreakoutDeltaSetup.F($"{(lg ? "≤" : "≥")} Stop {t.Stop}") : FailedBreakoutDeltaSetup.F($"{(lg ? "≥" : "≤")} Ziel {t.Target}"), RuleResult.Met);
                    return new StrategyEvaluation(SignalDirection.Flat, "ausstieg", new[] { chk },
                        FailedBreakoutDeltaSetup.F($"Ausstieg {kind}: Rohtrade {raw} {(kind == "Stop" ? $"erreicht Stop {t.Stop}" : $"erreicht Ziel {t.Target}")} – Marktorder, Fill frühestens beim nächsten Ereignis"), used);
                }
            }
        }

        // 3) Neue Trigger dieses Ereignisses.
        StrategyEvaluation? result = null;
        foreach (var c in Rule.TriggeredThisEvent)
        {
            bool lg = c.Direction == "Long";
            var rec = new SetupTradeRecord { SignalEvent = s.EventIndex, SignalTime = s.MarketTime, SignalRawPrice = s.Price };
            c.Trade = rec;
            var checks = new List<RuleCheck>
            {
                new("Trigger 4RxV", "Trigger", "rangeXV", "geschlossen", FailedBreakoutDeltaSetup.F($"Rohtrade {s.Price}"), FailedBreakoutDeltaSetup.F($"{(lg ? ">" : "<")} {c.TriggerLevel}"), RuleResult.Met),
            };
            string? veto = null;
            if (!InWindow(c)) veto = FailedBreakoutDeltaSetup.F($"Ausbruch {FailedBreakoutDeltaSetup.T(c.BreakTime)} liegt außerhalb des Testfensters (Vorlauf dient nur dem Indikatoraufbau)");
            else if (_pending is not null || _open is not null || s.Position != PositionSide.Flat) veto = "Position offen (Testmodell v1: höchstens eine Position)";
            else if (WithFilters && Verdict(c) is var (vr, vt) && vr != SetupVerdict.Met) veto = vt ?? "Filterurteil fehlt";
            else if ((lg ? c.ConfirmRawLow : c.ConfirmRawHigh) is null) veto = "Rohtief/-hoch der bestätigenden 1m-Kerze unbekannt";
            if (WithFilters && Verdict(c) is var (fr, _))
                checks.Add(new(Mode switch { SetupFilterMode.HvnOnly => "Filter nur HVN", SetupFilterMode.HaOnly => "Filter nur Heavy Absorption", _ => "Filter HVN + Heavy Absorption" },
                    "Filter", "1m", "geschlossen", fr ?? "–", SetupVerdict.Met, fr == SetupVerdict.Met ? RuleResult.Met : fr == SetupVerdict.NotEvaluable ? RuleResult.NotTestable : RuleResult.Violated));
            if (veto is not null)
            {
                rec.Status = "nicht eingestiegen"; rec.Reason = veto;
                result ??= new StrategyEvaluation(null, "kandidat_abgelehnt", checks, $"Kandidat #{c.Id} {c.Direction} nicht eingestiegen: {veto}", used);
                continue;
            }
            decimal stop = lg ? c.ConfirmRawLow!.Value - TickSize : c.ConfirmRawHigh!.Value + TickSize;
            rec.Stop = stop;
            rec.StopBasis = FailedBreakoutDeltaSetup.F($"{(lg ? "Rohtief" : "Rohhoch")} der 1m-Kerze {FailedBreakoutDeltaSetup.T(c.ConfirmBar1Start)[..5]} = {(lg ? c.ConfirmRawLow : c.ConfirmRawHigh)} {(lg ? "−" : "+")} 1 Tick ({TickSize})");
            _pending = (c, rec); _fillRejected = null;
            result = new StrategyEvaluation(lg ? SignalDirection.Long : SignalDirection.Short, "einstieg", checks,
                FailedBreakoutDeltaSetup.F($"Signal #{c.Id} {c.Direction}: Triggertrade {s.Price} {(lg ? "über" : "unter")} {c.TriggerLevel}; Stop {stop} ({rec.StopBasis}); Ziel 2R ab tatsächlichem Fill"), used);
        }
        return result;
    }
}
