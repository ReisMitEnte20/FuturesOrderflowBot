using System.Globalization;

namespace TradingBot.Application.MarketState.Parity;

// =====================================================================================================================
// ATAS-Parität: eigene Berechnungen der Ausgaben, die auf dem ATAS-Arbeitsplatz Trading321 (MNQ 1m / 5m / 4RxV) sichtbar
// sind – ausschließlich aus Bars und Footprint, die der Bot selbst aus dem Marktstrom gebaut hat (oder, für den getrennten
// Nachweis „Indikator auf nativen ATAS-Bars“, aus übergebenen Referenzbars). Kein Referenzwert ist Recheneingabe.
//
// Heavy Absorption und HVN Profile: Die Regel-Implementierungen liegen NICHT in diesem Repository (Lizenzlage ungeklärt).
//   Hier stehen nur Einstellungen, Datentypen und die Delegation an ein lokal registriertes Modul (siehe AtasTwins).
//   Fehlt das Modul, liefern beide „fehlt“ mit Grund bzw. keine Zonen – nie einen erfundenen Wert.
//   ATAS-Standard (VWAP, CVD): Eingabefelder im Code belegt; Sessiongrenze (Vorlage Id 7) NICHT ermittelbar → als Parameter.
//   Volume Profile & TPO (Plattformmodul): Value-Area-Regel nicht ermittelbar → vermutet.
// Fehlende Eingaben werden als Status „fehlt“ mit Grund geliefert – nie als 0/null-Wert.
// =====================================================================================================================

/// <summary>Bar einer Sicht in der Form, die die Paritätsmodelle brauchen (eigene oder native Referenzbar).</summary>
public sealed record ParityBar(int Index, DateTimeOffset Start, DateTimeOffset LastTime, bool Closed, decimal Open, decimal High, decimal Low, decimal Close,
    decimal Volume, decimal Delta, decimal MaxDelta, decimal MinDelta, IReadOnlyDictionary<decimal, ParityLevel> Levels)
{
    public static ParityBar From(FlowBar b)
    {
        var lv = new SortedDictionary<decimal, ParityLevel>();
        foreach (var (p, v) in b.LevelVolume)
        {
            b.Footprint.TryGetValue(p, out var f);
            lv[p] = new ParityLevel(f.Bid, f.Ask, v, b.LevelTrades.GetValueOrDefault(p));
        }
        return new ParityBar(b.Index, b.Start, b.LastTime, b.Status == BarStatus.Geschlossen, b.Open, b.High, b.Low, b.Close, b.Volume, b.Delta, b.MaxDelta, b.MinDelta, lv);
    }
}

public sealed record ParityLevel(decimal Bid, decimal Ask, decimal Volume, int Trades);

/// <summary>Ein Wert am Strategieeingang. Status: „verfügbar“, „vorläufig“ (Regel teils vermutet) oder „fehlt“ (Grund in Missing).</summary>
public sealed record ParityValue(string Status, string? Value, string? Missing = null, string? Basis = null)
{
    public const string Available = "verfügbar", Provisional = "vorläufig", Absent = "fehlt";
    public static ParityValue Ok(string v, string? basis = null) => new(Available, v, null, basis);
    public static ParityValue Prov(string v, string basis) => new(Provisional, v, null, basis);
    public static ParityValue Lacks(string why) => new(Absent, null, why);
}

internal static class P
{
    public static string N(decimal d) => d.ToString(CultureInfo.InvariantCulture);
    public static string T(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}

// ---------------------------------------------------------------------------------------------------------------------
// Gelbe Zelle: Preisstufe mit dem meisten Volumen bzw. den meisten Trades. Bei Gleichstand werden ALLE Stufen genannt
// (ATAS-Auswahlregel bei Gleichstand ist nicht ermittelt).
// ---------------------------------------------------------------------------------------------------------------------
public static class MaxLevel
{
    public static ParityValue ByVolume(ParityBar? b) => Pick(b, l => l.Volume, "Volumen");
    public static ParityValue ByTrades(ParityBar? b) => Pick(b, l => l.Trades, "Trades");

    private static ParityValue Pick(ParityBar? b, Func<ParityLevel, decimal> key, string what)
    {
        if (b is null || b.Levels.Count == 0) return ParityValue.Lacks("keine Bar/kein Footprint");
        var max = b.Levels.Values.Max(key);
        var at = b.Levels.Where(x => key(x.Value) == max).Select(x => x.Key).OrderBy(x => x).ToList();
        return at.Count == 1 ? ParityValue.Ok($"{P.N(at[0])} ({what} {P.N(max)})")
            : ParityValue.Prov($"Gleichstand {string.Join(" / ", at.Select(P.N))} ({what} {P.N(max)})", "ATAS-Auswahlregel bei Gleichstand nicht ermittelt");
    }
}

// ---------------------------------------------------------------------------------------------------------------------
// Heavy Absorption / HVN Profile – öffentliche Fassaden. Die Einstellungen entsprechen den sichtbaren Indikator-Eingaben
// des Workspaces; die Rechenregeln liefert ein privates, lokal registriertes Modul (AtasTwins.Register).
// ---------------------------------------------------------------------------------------------------------------------
public sealed record HaMarker(int Bar, string Side, decimal Price, decimal Volume, decimal Threshold);

public sealed record HvnZone(decimal Low, decimal High, decimal PeakVolume, bool ContainsPoc, DateTimeOffset ProfileStart, int StartBar, bool ProfileOpen,
    bool Touched, int? TouchBar, DateTimeOffset? FirstTouchTime, decimal AskSum, decimal BidSum)
{
    /// <summary>Letzte Bar des Profils (−1 = Profil offen).</summary>
    public int EndBar { get; init; } = -1;
}

/// <summary>Rechenregel Heavy Absorption (privates Modul).</summary>
public interface IHeavyAbsorptionImpl
{
    (decimal? Threshold, IReadOnlyList<HaMarker> Markers, string? Missing) Evaluate(HeavyAbsorptionRule cfg, IReadOnlyList<ParityBar> bars, int i, long? chartIndexOffset);
    IReadOnlyList<HaMarker> Markers(HeavyAbsorptionRule cfg, ParityBar b, int i, decimal thr);
}

/// <summary>Rechenregel HVN Profile (privates Modul), eine Instanz je Modell (zustandsbehaftet).</summary>
public interface IHvnProfileImpl
{
    void OnBarClosed(ParityBar b);
    void Touch(ParityBar b, DateTimeOffset at);
    IReadOnlyList<HvnZone> ZonesNow(ParityBar? open);
}

/// <summary>
/// Registrierungspunkt für die Nachbauten von Heavy Absorption und HVN Profile. Das private Modul (außerhalb des Repositorys,
/// Lizenzlage ungeklärt) registriert sich beim Laden der Assembly. Ohne Modul: <see cref="Available"/> = false.
/// </summary>
public static class AtasTwins
{
    public const string MissingReason = "Nachbau Heavy Absorption/HVN nicht installiert (privates Modul fehlt – Lizenzlage ungeklärt)";
    private static IHeavyAbsorptionImpl? _ha;
    private static Func<HvnProfileModel, decimal, IHvnProfileImpl>? _hvn;

    public static bool Available => _ha is not null && _hvn is not null;
    internal static IHeavyAbsorptionImpl? HeavyAbsorption => _ha;
    internal static IHvnProfileImpl? CreateHvn(HvnProfileModel cfg, decimal tick) => _hvn?.Invoke(cfg, tick);

    public static void Register(IHeavyAbsorptionImpl heavyAbsorption, Func<HvnProfileModel, decimal, IHvnProfileImpl> hvnFactory)
    {
        _ha = heavyAbsorption ?? throw new ArgumentNullException(nameof(heavyAbsorption));
        _hvn = hvnFactory ?? throw new ArgumentNullException(nameof(hvnFactory));
    }

    /// <summary>Fail-closed für Läufe, deren Regeln Heavy Absorption/HVN zwingend brauchen.</summary>
    public static void EnsureAvailable(string run)
    {
        if (!Available) throw new InvalidOperationException($"{run}: {MissingReason}.");
    }
}

public sealed class HeavyAbsorptionRule
{
    public int Lookback { get; init; } = 100;
    public decimal StdevMultiplier { get; init; } = 2.0m;
    public bool WickOnly { get; init; } = true;
    public bool VolumeFilterEnabled { get; init; }
    public decimal MinVolume { get; init; } = 150;

    /// <summary>Werte i: Barindex innerhalb der übergebenen Folge; chartIndexOffset = ATAS-Barindex der Bar 0 dieser Folge (unbekannt → null).
    /// Ohne privates Modul: Schwelle null, keine Marker, Missing = Grund.</summary>
    public (decimal? Threshold, IReadOnlyList<HaMarker> Markers, string? Missing) Evaluate(IReadOnlyList<ParityBar> bars, int i, long? chartIndexOffset = null)
        => AtasTwins.HeavyAbsorption is { } impl ? impl.Evaluate(this, bars, i, chartIndexOffset) : (null, Array.Empty<HaMarker>(), AtasTwins.MissingReason);

    public IReadOnlyList<HaMarker> Markers(ParityBar b, int i, decimal thr)
        => AtasTwins.HeavyAbsorption?.Markers(this, b, i, thr) ?? Array.Empty<HaMarker>();
}

public sealed class HvnProfileModel
{
    public int TimeFrameMinutes { get; init; } = 30;
    public decimal HvnThresholdPct { get; init; } = 70;
    public decimal DropOffPct { get; init; } = 80;
    public int MinClusterTicks { get; init; } = 5;
    public int GapToleranceTicks { get; init; } = 3;
    public int TouchGraceBars { get; init; } = 5;
    /// <summary>Anzeige: nur Profile, deren Ende höchstens so viele Bars zurückliegt (Workspace 2500).</summary>
    public int MaxBarsBack { get; init; } = 2500;
    private readonly IHvnProfileImpl? _impl;

    public HvnProfileModel(decimal tickSize) { _impl = AtasTwins.CreateHvn(this, tickSize); }

    /// <summary>false = privates Modul fehlt: keine Zonen (nicht „keine HVN“, sondern „nicht verfügbar“).</summary>
    public bool Available => _impl is not null;

    /// <summary>Geschlossene Bar übernehmen (in Reihenfolge). Schließt bei Periodenwechsel das vorige Profil ab.</summary>
    public void OnBarClosed(ParityBar b) => _impl?.OnBarClosed(b);

    /// <summary>Berührungsprüfung mit der (laufenden oder gerade geschlossenen) Bar – bei JEDEM Ereignis aufrufen.</summary>
    public void Touch(ParityBar b, DateTimeOffset at) => _impl?.Touch(b, at);

    /// <summary>Zonen aller Profile zum aktuellen Stand; die laufende Periode wird mit der offenen Bar neu berechnet.</summary>
    public IReadOnlyList<HvnZone> ZonesNow(ParityBar? open) => _impl?.ZonesNow(open) ?? Array.Empty<HvnZone>();
}

// ---------------------------------------------------------------------------------------------------------------------
// Kerzenbasierte ATAS-Standardwerte (Eingabefelder im Code belegt): VWAP „daily“ = Σ(Quelle × Kerzenvolumen)/Σ Kerzenvolumen ab
// Sessionbeginn (Quelle bei dir: Close); CVD (candles, defaultSession) = Σ Kerzendelta ab Sessionbeginn; Vortag = OHLC der
// letzten vollständigen Session. Sessionbeginn laut ATAS-Vorlage (Id 7) ist nicht ermittelbar → Funktion von außen.
// ---------------------------------------------------------------------------------------------------------------------
public sealed class CandleSessionModel
{
    private readonly Func<DateTimeOffset, DateTimeOffset> _sessionStartOf;
    public string SessionRule { get; }
    public CandleSessionModel(Func<DateTimeOffset, DateTimeOffset> sessionStartOf, string sessionRule) { _sessionStartOf = sessionStartOf; SessionRule = sessionRule; }

    private DateTimeOffset? _curSession;
    private decimal _cv, _v, _cvd;
    private bool _sessionComplete;            // Session ab ihrem Beginn beobachtet?
    private (decimal O, decimal H, decimal L, decimal C, DateTimeOffset From, bool Complete)? _cur, _prev;

    public void OnBarClosed(ParityBar b, DateTimeOffset dataStart)
    {
        Roll(b.Start, dataStart);
        _cv += b.Close * b.Volume; _v += b.Volume; _cvd += b.Delta;
        _cur = _cur is { } c ? (c.O, Math.Max(c.H, b.High), Math.Min(c.L, b.Low), b.Close, c.From, c.Complete) : (b.Open, b.High, b.Low, b.Close, b.Start, _sessionComplete);
    }

    private void Roll(DateTimeOffset barStart, DateTimeOffset dataStart)
    {
        var s = _sessionStartOf(barStart);
        if (_curSession == s) return;
        if (_curSession is not null) _prev = _cur;
        _curSession = s; _cv = _v = _cvd = 0; _cur = null;
        _sessionComplete = dataStart <= s;
    }

    public (ParityValue Vwap, ParityValue Cvd, ParityValue PrevDay) Values(ParityBar? open, DateTimeOffset dataStart)
    {
        decimal cv = _cv, v = _v, cvd = _cvd;
        bool complete = _sessionComplete;
        var sess = _curSession;
        if (open is not null)
        {
            var s = _sessionStartOf(open.Start);
            if (sess != s) { cv = v = cvd = 0; complete = dataStart <= s; sess = s; }
            cv += open.Close * open.Volume; v += open.Volume; cvd += open.Delta;
        }
        string basis = $"Kerzenbasis wie ATAS; {SessionRule}";
        ParityValue vw = v <= 0 ? ParityValue.Lacks("noch kein Volumen in der Session")
            : !complete ? ParityValue.Lacks($"Session ab {sess:yyyy-MM-dd HH:mm} UTC nicht vollständig in den Daten (Daten ab {P.T(dataStart)})")
            : ParityValue.Prov(P.N(Math.Round(cv / v, 6)), basis);
        ParityValue cd = !complete ? ParityValue.Lacks($"Session nicht vollständig in den Daten (Daten ab {P.T(dataStart)})") : ParityValue.Prov(P.N(cvd), basis);
        ParityValue pd = _prev is not { } p ? ParityValue.Lacks("kein vollständiger Vortag in den Daten")
            : !p.Complete ? ParityValue.Lacks($"Vortag ab {P.T(p.From)} nur teilweise in den Daten")
            : ParityValue.Prov($"O {P.N(p.O)} · H {P.N(p.H)} · L {P.N(p.L)} · C {P.N(p.C)}", basis);
        if (open is not null && _curSession is { } cs && _sessionStartOf(open.Start) != cs && _cur is { } cu)
            pd = cu.Complete ? ParityValue.Prov($"O {P.N(cu.O)} · H {P.N(cu.H)} · L {P.N(cu.L)} · C {P.N(cu.C)}", basis) : ParityValue.Lacks("Vortag nur teilweise in den Daten");
        return (vw, cd, pd);
    }

    /// <summary>CME-Handelstag (Annahme): Beginn 17:00 America/Chicago. NICHT die ATAS-Vorlage 7 – wird gegen „ns“ aus dem Mitschnitt geprüft.</summary>
    public static DateTimeOffset CmeSessionStart(DateTimeOffset t)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Central Standard Time" : "America/Chicago");
        var local = TimeZoneInfo.ConvertTime(t, tz);
        var day = local.TimeOfDay >= TimeSpan.FromHours(17) ? local.Date : local.Date.AddDays(-1);
        var startLocal = day.AddHours(17);
        return new DateTimeOffset(startLocal, tz.GetUtcOffset(startLocal)).ToUniversalTime();
    }
}

// ---------------------------------------------------------------------------------------------------------------------
// Volumenprofil je Periode (Volume Profile & TPO, Modus Volumenprofil): POC/VAH/VAL. Periodengrenzen wie oben; Value Area
// 70 % mit der Regel aus SessionContext.Profile – die ATAS-Regel ist NICHT ermittelt (vermutet).
// ---------------------------------------------------------------------------------------------------------------------
public sealed class PeriodProfileModel
{
    private readonly Func<DateTimeOffset, DateTimeOffset> _key;
    public string Period { get; }
    private DateTimeOffset? _cur;
    private readonly Dictionary<decimal, decimal> _vol = new();
    private bool _complete;

    public PeriodProfileModel(string period, Func<DateTimeOffset, DateTimeOffset> key) { Period = period; _key = key; }

    public void OnBarClosed(ParityBar b, DateTimeOffset dataStart)
    {
        var k = _key(b.Start);
        if (_cur != k) { _cur = k; _vol.Clear(); _complete = dataStart <= k; }
        foreach (var (p, l) in b.Levels) _vol[p] = _vol.GetValueOrDefault(p) + l.Volume;
    }

    public ParityValue Values(ParityBar? open, DateTimeOffset dataStart)
    {
        var lv = new Dictionary<decimal, decimal>(_vol);
        bool complete = _complete;
        DateTimeOffset? cur = _cur;
        if (open is not null)
        {
            var k = _key(open.Start);
            if (k != cur) { lv.Clear(); complete = dataStart <= k; cur = k; }
            foreach (var (p, l) in open.Levels) lv[p] = lv.GetValueOrDefault(p) + l.Volume;
        }
        if (lv.Count == 0) return ParityValue.Lacks("noch kein Volumen in der Periode");
        if (!complete) return ParityValue.Lacks($"Periode {Period} ab {cur:yyyy-MM-dd HH:mm} UTC nicht vollständig in den Daten (Daten ab {P.T(dataStart)})");
        var pv = SessionContext.Profile(lv);
        return ParityValue.Prov($"POC {P.N(pv.Poc!.Value)} · VAH {P.N(pv.Vah!.Value)} · VAL {P.N(pv.Val!.Value)}", $"Periode {Period} ab {cur:yyyy-MM-dd HH:mm} UTC; Value-Area-Regel 70 % vermutet");
    }

    public static DateTimeOffset Minutes(DateTimeOffset t, int m)
    {
        var u = t.UtcDateTime;
        return new DateTimeOffset(u.Date.AddMinutes((long)u.TimeOfDay.TotalMinutes / m * m), TimeSpan.Zero);
    }

    public static DateTimeOffset Week(DateTimeOffset t)
    {
        var d = t.UtcDateTime.Date;
        return new DateTimeOffset(d.AddDays(-(((int)d.DayOfWeek + 6) % 7)), TimeSpan.Zero);
    }
}
