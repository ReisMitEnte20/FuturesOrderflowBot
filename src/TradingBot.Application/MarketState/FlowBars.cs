using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Application.MarketState;

// =====================================================================================================================
// Bars aus EINER geordneten Ereignisfolge (Trades mit Aggressor). Jede Sicht (5 min, 1 min, RangeXV) wird bei JEDEM
// Ereignis fortgeschrieben – unabhängig davon, welcher Chart im Browser offen ist.
//
// Reihenfolge je Ereignis k (verbindlich, für Schnelllauf, Replay und Rewind gleich):
//   1. Barabschluss erkennen: Eine Zeitbar [s, s+p) gilt als geschlossen, sobald das ERSTE Ereignis mit Marktzeit >= s+p
//      eintrifft (ClosedAtEvent = k). Vorher ist sie offen – ihre bisherigen Werte sind sichtbar, ihre endgültigen nie.
//      Eine RangeXV-Bar schließt, wenn Ereignis k ihre Spanne überschreiten würde; k eröffnet dann die neue Bar.
//   2. Ereignis k fließt in die (neue) offene Bar und in den Sessionkontext.
//   3. Die Strategie wertet den Zustand NACH Ereignis k aus.
//   4. Eine Order daraus wird frühestens beim Ereignis k+1 gefüllt (Engine: Fills vor Marktupdate des Folgeereignisses).
// Gleiche Zeitstempel: Dateireihenfolge = Ereignisposition (aus den Quelldaten). Andere Datenströme (BBO/DOM) sind hier
// nicht beteiligt; ihre relative Reihenfolge zu Trades wäre unbekannt und wird nicht behauptet.
// =====================================================================================================================

public enum BarStatus { Offen, Geschlossen }

/// <summary>Bar einer Sicht. Werte werden nur durch Ereignisse ≤ aktuellem Ereignis gebildet.</summary>
public sealed class FlowBar
{
    public required string View { get; init; }
    public int Index { get; init; }
    public DateTimeOffset Start { get; init; }
    /// <summary>Planmäßiges Ende (Zeitbar) bzw. null (RangeXV: Ende erst beim Abschluss bekannt).</summary>
    public DateTimeOffset? PlannedEnd { get; init; }
    public long FirstEvent { get; init; }
    public long LastEvent { get; internal set; }
    public DateTimeOffset LastTime { get; internal set; }
    public decimal Open { get; init; }
    public decimal High { get; internal set; }
    public decimal Low { get; internal set; }
    public decimal Close { get; internal set; }
    public decimal Volume { get; internal set; }
    public decimal BuyVolume { get; internal set; }
    public decimal SellVolume { get; internal set; }
    public decimal Delta => BuyVolume - SellVolume;
    public int Trades { get; internal set; }
    public BarStatus Status { get; internal set; } = BarStatus.Offen;
    /// <summary>Ereignis, mit dem der Abschluss bekannt wurde (bei Zeitbars das erste Ereignis der Folgebar).</summary>
    public long? ClosedAtEvent { get; internal set; }
    public DateTimeOffset? ClosedAtTime { get; internal set; }
    /// <summary>Footprint: Preis → (Bid = Verkäufer-Aggressor, Ask = Käufer-Aggressor).</summary>
    public SortedDictionary<decimal, (decimal Bid, decimal Ask)> Footprint { get; } = new();
    /// <summary>Gesamtvolumen je Preisstufe (inkl. Trades ohne bekannte Aggressorseite).</summary>
    public SortedDictionary<decimal, decimal> LevelVolume { get; } = new();
    /// <summary>Anzahl Trades je Preisstufe.</summary>
    public SortedDictionary<decimal, int> LevelTrades { get; } = new();
    /// <summary>Höchstes/niedrigstes laufendes Delta innerhalb der Bar (nach jedem Trade; Start = Delta nach dem ersten Trade).</summary>
    public decimal MaxDelta { get; internal set; }
    public decimal MinDelta { get; internal set; }
    /// <summary>Nur 4RxV-Start C: Die Kerze wurde einmal aus einem ATAS-Zwischenstand übernommen (Werte bis einschließlich Seed.LastTradeTime);
    /// alles danach hat der Bot selbst aus Rohtrades gerechnet. Trades je Stufe sind für den übernommenen Teil unbekannt.</summary>
    public RangeBarSeed? Seed { get; internal set; }

    internal void Apply(long ev, MarketTick t) => Apply(ev, t, t.Price);

    /// <summary>Wendet Trade t mit dem Preis dieser Sicht an (RangeXV: auf das Scale-Raster gruppiert; der Rohtrade bleibt unverändert).</summary>
    internal void Apply(long ev, MarketTick t, decimal price)
    {
        LastEvent = ev; LastTime = t.Timestamp;
        if (price > High) High = price;
        if (price < Low) Low = price;
        Close = price;
        Volume += t.Volume;
        Trades++;
        Footprint.TryGetValue(price, out var f);
        if (t.Aggressor == AggressorSide.Buy) { BuyVolume += t.Volume; f.Ask += t.Volume; }
        else if (t.Aggressor == AggressorSide.Sell) { SellVolume += t.Volume; f.Bid += t.Volume; }
        Footprint[price] = f;
        LevelVolume[price] = LevelVolume.GetValueOrDefault(price) + t.Volume;
        LevelTrades[price] = LevelTrades.GetValueOrDefault(price) + 1;
        var d = Delta;
        if (Trades == 1) { MaxDelta = d; MinDelta = d; }
        else { if (d > MaxDelta) MaxDelta = d; if (d < MinDelta) MinDelta = d; }
    }

    public BarSnapshot Snapshot() => new(View, Index, Start, PlannedEnd, FirstEvent, LastEvent, Open, High, Low, Close, Volume, BuyVolume, SellVolume, Trades,
        Status == BarStatus.Offen ? "offen" : "geschlossen", ClosedAtEvent, ClosedAtTime) { MaxDelta = MaxDelta, MinDelta = MinDelta };
}

/// <summary>Vollständiger ATAS-Zustand der offenen 4RxV-Kerze zum Übergabepunkt („Start C“). Enthält alle Trades der Kerze bis einschließlich
/// des Trades <see cref="LastTradeTime"/>; der Bot verarbeitet danach ausschließlich die FOLGENDEN Rohtrades.</summary>
public sealed record RangeBarSeed(DateTimeOffset Start, decimal Open, decimal High, decimal Low, decimal Close, decimal BuyVolume, decimal SellVolume,
    int Trades, IReadOnlyDictionary<decimal, (decimal Bid, decimal Ask)> Footprint, decimal? MaxDelta, decimal? MinDelta,
    DateTimeOffset LastTradeTime, string Source)
{
    public decimal Volume => BuyVolume + SellVolume;
    public decimal Delta => BuyVolume - SellVolume;
}

/// <summary>Unveränderliche Kopie einer Bar (für Entscheidungsspur und Rewind).</summary>
public sealed record BarSnapshot(string View, int Index, DateTimeOffset Start, DateTimeOffset? PlannedEnd, long FirstEvent, long LastEvent,
    decimal Open, decimal High, decimal Low, decimal Close, decimal Volume, decimal BuyVolume, decimal SellVolume, int Trades, string Status,
    long? ClosedAtEvent, DateTimeOffset? ClosedAtTime)
{
    public decimal Delta => BuyVolume - SellVolume;
    public decimal MaxDelta { get; init; }
    public decimal MinDelta { get; init; }
}

public abstract class BarBuilder
{
    protected readonly List<FlowBar> Bars = new();
    public string View { get; }
    public FlowBar? Current => Bars.Count > 0 && Bars[^1].Status == BarStatus.Offen ? Bars[^1] : null;
    public IReadOnlyList<FlowBar> All => Bars;
    /// <summary>Hat das zuletzt verarbeitete Ereignis eine Bar geschlossen?</summary>
    public bool ClosedOnLastEvent { get; private set; }
    public FlowBar? LastClosed { get; private set; }
    public int ClosedCount { get; private set; }

    protected BarBuilder(string view) => View = view;

    /// <summary>Verarbeitet Ereignis ev; liefert die dabei geschlossene Bar (oder null).</summary>
    public FlowBar? OnEvent(long ev, MarketTick t)
    {
        ClosedOnLastEvent = false;
        FlowBar? closed = null;
        var cur = Current;
        decimal price = PriceOf(t);
        BeforeEvent(ev, t, price);
        if (cur is not null && ShouldClose(cur, t, price))
        {
            OnClosing(cur, price);
            cur.Status = BarStatus.Geschlossen;
            cur.ClosedAtEvent = ev;
            cur.ClosedAtTime = t.Timestamp;
            closed = cur; LastClosed = cur; ClosedCount++;
            ClosedOnLastEvent = true;
            cur = null;
        }
        cur ??= StartBar(ev, t, price);
        cur.Apply(ev, t, price);
        return closed;
    }

    /// <summary>Sessionende/-wechsel: offene Bar schließen (sie spannt nie über eine Pause).</summary>
    public void CloseOpenBar(long atEvent, DateTimeOffset at)
    {
        var cur = Current;
        OnGap();
        if (cur is null) return;
        cur.Status = BarStatus.Geschlossen; cur.ClosedAtEvent = atEvent; cur.ClosedAtTime = at; LastClosed = cur; ClosedCount++;
    }

    /// <summary>Preis, mit dem diese Sicht den Trade führt (Standard: Rohpreis).</summary>
    protected virtual decimal PriceOf(MarketTick t) => t.Price;
    /// <summary>Vor jedem Ereignis (z. B. Einschwing-Prüfung), mit dem Preis dieser Sicht.</summary>
    protected virtual void BeforeEvent(long ev, MarketTick t, decimal price) { }
    /// <summary>Unmittelbar bevor die laufende Bar wegen Trade t (Preis dieser Sicht) geschlossen wird.</summary>
    protected virtual void OnClosing(FlowBar current, decimal price) { }
    /// <summary>Datenlücke (Sessionwechsel): Folgezustand ist unbekannt.</summary>
    protected virtual void OnGap() { }
    protected abstract bool ShouldClose(FlowBar current, MarketTick t, decimal price);
    protected abstract FlowBar NewBar(int index, long ev, MarketTick t, decimal price);

    private FlowBar StartBar(long ev, MarketTick t, decimal price)
    {
        var b = NewBar(Bars.Count, ev, t, price);
        Bars.Add(b);
        return b;
    }
}

/// <summary>Zeitbars [Start, Start+Periode) an UTC-Rastergrenzen (5 min, 1 min).</summary>
public sealed class TimeBarBuilder : BarBuilder
{
    private readonly TimeSpan _period;
    /// <summary>Preisraster wie der ATAS-Chart (Instrument-Tick × Scale, abgerundet); 0 = Rohpreis.</summary>
    public decimal Grid { get; }
    public TimeBarBuilder(string view, TimeSpan period, decimal grid = 0) : base(view) { _period = period; Grid = grid; }

    protected override decimal PriceOf(MarketTick t) => Grid > 0 ? Math.Floor(t.Price / Grid) * Grid : t.Price;

    protected override bool ShouldClose(FlowBar c, MarketTick t, decimal price) => t.Timestamp >= c.PlannedEnd!.Value;

    protected override FlowBar NewBar(int index, long ev, MarketTick t, decimal price)
    {
        long ticks = t.Timestamp.UtcTicks - t.Timestamp.UtcTicks % _period.Ticks;
        var start = new DateTimeOffset(ticks, TimeSpan.Zero);
        return new FlowBar { View = View, Index = index, Start = start, PlannedEnd = start + _period, FirstEvent = ev, Open = price, High = price, Low = price, Close = price };
    }
}

/// <summary>
/// ATAS-Charttyp „Range XV“ (MNQ: Period 4), gegen native ATAS-Bars geprüft (Scale 1, 2, 4; docs/ATAS_PARITY.md, Abschnitt 4RxV).
/// Regel:
/// 1. Preis je Trade = Rohpreis auf das Raster abgerundet (Raster = Instrument-Tick × Scale; ATAS „ScaleByLowerValue“).
///    Der Rohtrade selbst bleibt unverändert (1m/5m, Fills und Kontext sehen den Originalpreis).
/// 2. R = Period × Raster. War die Vorkerze aufwärts: oben = Open + R, unten = Open der Vorkerze − R (abwärts gespiegelt).
///    Ohne Vorkerze (Kettenstart): oben = Open + R, unten = Open − R.
/// 3. Ein Trade jenseits einer Grenze schließt die laufende Kerze: Close = überschrittene Grenze, High/Low bis zu seinem Preis
///    (ohne sein Volumen). Dieser Trade eröffnet die neue Kerze zu seinem (gruppierten) Preis mit Volumen und Delta.
///    Preissprünge über mehrere Stufen erzeugen keine Zwischenkerzen.
/// Einschwingen: ATAS rechnet die Kette über die gesamte geladene Historie. Ab einem Kettenstart (Datenbeginn, Lücke) laufen alle
/// mit dem ersten Preis vereinbaren Startzustände mit; erst wenn sie zu einem Zustand zusammengefallen sind, ist die Kette
/// unabhängig vom Startpunkt und damit gleich jeder länger laufenden ATAS-Kette (<see cref="Settled"/>).
/// </summary>
public sealed class RangeXvBarBuilder : BarBuilder
{
    public const string SemanticsNote = "ATAS Range XV (gegen native ATAS-Bars geprüft): Preis = Rohpreis abgerundet auf Tick × Scale; R = Period × Raster; "
        + "nach Aufwärtskerze schließt ein Trade über Open+R oder unter Open der Vorkerze−R (abwärts gespiegelt); Close = überschrittene Grenze, "
        + "High/Low bis zum auslösenden Preis; der auslösende Trade eröffnet die neue Kerze mit Volumen und Delta. Bars vor dem Einschwingen der Kette können von ATAS abweichen.";
    /// <summary>Regel gegen native ATAS-Range-XV-Bars geprüft (Scale 1, 2, 4; echte Ticks und Replay).</summary>
    public static bool VerifiedAgainstAtas => true;
    public int Period { get; }
    public int Scale { get; }
    public decimal InstrumentTick { get; }
    public decimal Grid { get; }
    public decimal Range { get; }
    private decimal _prevOpen;
    private int _dir;                 // Richtung der Vorkerze: +1 / −1, 0 = keine Vorkerze (Kettenstart)
    private HashSet<(decimal O, decimal Op, int D)>? _candidates;
    private bool _seedPending = true;
    /// <summary>Kette ist vom Startpunkt unabhängig (alle möglichen Startzustände zusammengefallen).</summary>
    public bool Settled { get; private set; }
    public long? SettledAtEvent { get; private set; }
    public DateTimeOffset? SettledAt { get; private set; }
    /// <summary>Anzahl noch unterscheidbarer Startzustände (1 = eingeschwungen).</summary>
    public int OpenCandidates => Settled ? 1 : _candidates?.Count ?? 0;

    public RangeXvBarBuilder(string view, int period, decimal instrumentTick, int scale = 1) : base(view)
    {
        if (period <= 0 || instrumentTick <= 0 || scale <= 0) throw new ArgumentException("Period, Tick und Scale müssen > 0 sein.");
        Period = period; Scale = scale; InstrumentTick = instrumentTick; Grid = instrumentTick * scale; Range = period * Grid;
    }

    /// <summary>Rohpreis → Preisstufe dieser Scale (abgerundet).</summary>
    public decimal Group(decimal price) => Math.Floor(price / Grid) * Grid;

    protected override decimal PriceOf(MarketTick t) => Group(t.Price);

    private (decimal Up, decimal Down) Bounds(decimal open, decimal prevOpen, int dir) =>
        dir > 0 ? (open + Range, prevOpen - Range) : dir < 0 ? (prevOpen + Range, open - Range) : (open + Range, open - Range);

    private (decimal O, decimal Op, int D) Next((decimal O, decimal Op, int D) s, decimal p)
    {
        var (up, down) = Bounds(s.O, s.Op, s.D);
        if (p > up) return (p, s.O, +1);
        if (p < down) return (p, s.O, -1);
        return s;
    }

    protected override void BeforeEvent(long ev, MarketTick t, decimal price)
    {
        if (_seedPending)
        {
            _seedPending = false; Settled = false; SettledAtEvent = null; SettledAt = null;
            // Eigener Startzustand + alle mit dem ersten Preis vereinbaren Zustände einer (unbekannten) längeren Kette.
            _candidates = new HashSet<(decimal, decimal, int)> { (price, 0m, 0) };
            int lo = -(Period + 2), hi = 5 * Period + 6, gap = 4 * Period + 4;
            for (int k = lo; k <= hi; k++)
                for (int j = 1; j <= gap; j++)
                {
                    decimal oUp = price - k * Grid; _candidates.Add((oUp, oUp - j * Grid, +1));
                    decimal oDn = price + k * Grid; _candidates.Add((oDn, oDn + j * Grid, -1));
                }
            // Die Fremdkandidaten verarbeiten den ersten Trade bereits; der eigene Startzustand beginnt mit ihm.
            var first = new HashSet<(decimal, decimal, int)>();
            foreach (var c in _candidates) first.Add(c.Item3 == 0 ? c : Next(c, price));
            _candidates = first;
            return;
        }
        if (Settled || _candidates is null) return;
        var next = new HashSet<(decimal, decimal, int)>();
        foreach (var c in _candidates) next.Add(Next(c, price));
        _candidates = next;
        if (_candidates.Count == 1) { Settled = true; SettledAtEvent = ev; SettledAt = t.Timestamp; _candidates = null; }
    }

    protected override bool ShouldClose(FlowBar c, MarketTick t, decimal price)
    {
        var (up, down) = Bounds(c.Open, _prevOpen, _dir);
        return price > up || price < down;
    }

    protected override void OnClosing(FlowBar c, decimal price)
    {
        var (up, down) = Bounds(c.Open, _prevOpen, _dir);
        decimal level = price > up ? up : down;
        c.Close = level;
        if (price > c.High) c.High = price;
        if (price < c.Low) c.Low = price;
        _dir = level > c.Open ? +1 : -1;
        _prevOpen = c.Open;
    }

    protected override void OnGap() { _seedPending = true; _dir = 0; _prevOpen = 0; }

    /// <summary>Kette an einem bekannten ATAS-Zustand fortsetzen (Abgleich): die nächste Bar folgt auf eine Vorkerze mit diesem Open
    /// und dieser Richtung. Der Zustand gilt damit als bekannt (eingeschwungen).</summary>
    public void ResumeAfter(decimal previousOpen, int previousDirection)
    {
        if (Bars.Count > 0) throw new InvalidOperationException("ResumeAfter nur vor dem ersten Ereignis.");
        _prevOpen = previousOpen; _dir = Math.Sign(previousDirection); _seedPending = false; _candidates = null; Settled = true;
    }

    /// <summary>
    /// Start C: Kette mit dem vollständigen ATAS-Zustand fortsetzen – Vorkerze (Open, Richtung) und die OFFENE Kerze samt OHLC, Volumen, Delta
    /// und Bid×Ask je Preisstufe. Wird genau einmal benutzt; danach rechnet der Builder nur mit den folgenden Rohtrades (OnEvent) weiter.
    /// Preise des Seeds müssen schon auf dem Raster dieser Scale liegen.
    /// </summary>
    public void ResumeInBar(decimal previousOpen, int previousDirection, RangeBarSeed seed, long atEvent, long? usableFromEvent = null)
    {
        if (Current is { } open)
        {
            // Eine noch NICHT eingeschwungene Kaltstart-Kerze ist nur eine Vermutung → wird durch den ATAS-Zustand ersetzt.
            // Eine bestätigte Kette wird nie still überschrieben.
            if (Settled) throw new InvalidOperationException("ResumeInBar: Kette ist bereits eingeschwungen – kein stilles Überschreiben.");
            Bars.Remove(open);
        }
        foreach (var p in new[] { seed.Open, seed.High, seed.Low, seed.Close }.Concat(seed.Footprint.Keys))
            if (Group(p) != p) throw new ArgumentException($"Seed-Preis {p} liegt nicht auf dem Raster {Grid} (falsche Scale?).");
        _prevOpen = previousOpen; _dir = Math.Sign(previousDirection); _seedPending = false; _candidates = null;
        // Verwendbar erst ab dem Ereignis, an dem die Übergabe eindeutig bekannt war (Empfang), nie früher.
        Settled = true; SettledAtEvent = Math.Max(atEvent, usableFromEvent ?? atEvent); SettledAt = seed.LastTradeTime;
        var b = new FlowBar { View = View, Index = Bars.Count, Start = seed.Start, PlannedEnd = null, FirstEvent = atEvent, Open = seed.Open,
            High = seed.High, Low = seed.Low, Close = seed.Close, Volume = seed.Volume, BuyVolume = seed.BuyVolume, SellVolume = seed.SellVolume,
            Trades = seed.Trades, LastEvent = atEvent - 1, LastTime = seed.LastTradeTime, Seed = seed,
            MaxDelta = seed.MaxDelta ?? seed.Delta, MinDelta = seed.MinDelta ?? seed.Delta };
        foreach (var (p, ba) in seed.Footprint)
        {
            if (ba.Bid == 0 && ba.Ask == 0) continue;
            b.Footprint[p] = ba; b.LevelVolume[p] = ba.Bid + ba.Ask;
        }
        Bars.Add(b);
    }

    protected override FlowBar NewBar(int index, long ev, MarketTick t, decimal price) =>
        new() { View = View, Index = index, Start = t.Timestamp, PlannedEnd = null, FirstEvent = ev, Open = price, High = price, Low = price, Close = price };
}
