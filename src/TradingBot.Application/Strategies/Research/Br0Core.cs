using System.Globalization;
using TradingBot.Application.Sessions;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

/// <summary>Signal der Strategie B/R0. Id ist deterministisch (Art, Session, Entscheidungsminute) – dieselbe Gelegenheit hat überall dieselbe Id.</summary>
public sealed record Br0Signal(string Id, string Kind, string Session, string Day, bool Long, DateTimeOffset DecidedAt, decimal RefPrice, decimal Stop, string Reason);

/// <summary>
/// Gemeinsamer deterministischer Kern von B/R0 („NY-POC + Eröffnungs-Pullback · 3 MNQ fest“, Referenz e60-20261211-011303) für Forschung, Vorwärtstest,
/// Shadow-Engine und ATAS-Demo-Adapter. Setzt nur die vorhandenen Detektoren zusammen – keine zweite Regelkopie:
/// V1 = <see cref="PoiReactionDetector"/> (nur statisch, Status „bestätigt“) am POC der New-York-Session des vorherigen Wochentags (09:30–12:00 ET),
/// OIP-P = <see cref="OpeningImpulsePullback"/> (Preisvariante, ohne Deltafilter). Entscheidung am 1m-Schluss, Einstieg Market zur nächsten Minute,
/// Stop = Signalstop, Ziel = 2 × |Fill − Stop| ab dem TATSÄCHLICHEN Fill, Ausstieg spätestens zum Close-out. Eine Position; OIP-P nur vor dem ersten V1-Einstieg des Tages.
/// </summary>
public static class Br0Core
{
    public const string StrategyId = "br0-ny-poc-oip";
    public const string Name = "NY-POC + Eröffnungs-Pullback";
    public const string Version = "B/R0 v1 (e60-20261211-011303)";
    public const int Contracts = 3;
    /// <summary>Raster der Profilzonen in Ticks (1m-Kontextskala 4 → 1 Punkt bei MNQ), wie im Referenzlauf.</summary>
    public const int ZoneGridTicks = 4;
    public const decimal TargetR = 2m;

    public static readonly string[] Rules =
    {
        "Gehandelt wird nur in London (08:00–11:00 Londoner Zeit) und New York (09:30–12:00 New Yorker Zeit); kurz vor Sessionende wird glattgestellt und nicht mehr eingestiegen.",
        "Hauptsignal V1: Der Preis reagiert am Volumen-POC der New-York-Session des vorherigen Wochentags – Berührung und Rückeroberung oder Durchbruch mit gehaltenem Rücktest –, entschieden erst am Schluss der 1-Minuten-Kerze.",
        "Zusatzsignal OIP-P: Nach dem Eröffnungsimpuls der Session kommt ein Rücksetzer, dessen Bestätigungskerze in Impulsrichtung schließt – ohne Deltafilter, und nur solange heute noch kein V1-Einstieg ausgeführt wurde.",
        "Einstieg sofort per Market-Order mit 3 MNQ; der Stop liegt am Signalstop hinter der Struktur, das Ziel bei 2 R vom tatsächlichen Einstiegspreis.",
        "Es gibt immer höchstens eine Position; Signale während einer offenen Position verfallen, fehlt das Vortagsprofil, gibt es kein V1 und kein Ersatzlevel.",
    };

    public static decimal Grid(decimal tick) => tick * ZoneGridTicks;
    public static decimal RoundToTick(decimal p, decimal tick) => Math.Round(p / tick, MidpointRounding.AwayFromZero) * tick;

    /// <summary>Volumen je Rohpreis aus den Minuten-Footprints (Bid + Ask je Preis), wie im Referenzlauf. Null ohne Footprint.</summary>
    public static IReadOnlyDictionary<decimal, decimal>? VolumeProfile(IEnumerable<MinuteFootprint?> fps)
    {
        Dictionary<decimal, decimal>? res = null;
        foreach (var m in fps)
        {
            if (m is null) continue;
            res ??= new Dictionary<decimal, decimal>();
            foreach (var (p, b, a, _) in m.Levels) res[p] = res.GetValueOrDefault(p) + a + b;
        }
        return res;
    }

    /// <summary>Abgeschlossene Session als Profilquelle (Hoch, Tief, Volumen je Preis).</summary>
    public static PoiSessionData? Profile(PlannedSessionWindow w, IReadOnlyList<Candle> bars, IEnumerable<MinuteFootprint?> fps) =>
        bars.Count == 0 ? null : new PoiSessionData(w.Key, w.Day, w.StartUtc, w.EndUtc, bars.Max(b => b.High), bars.Min(b => b.Low), VolumeProfile(fps));

    /// <summary>NY-POC-Level aus dem Profil der vorherigen New-York-Session (London-Profil beeinflusst den NY-POC nicht, wird aber wie in der Referenz mitgegeben).</summary>
    public static (PoiLevel? Level, string? Missing) NyPoc(PoiSessionData? prevLondon, PoiSessionData? prevNy, decimal tick)
    {
        var (levels, missing) = PoiCatalog.StaticLevels(prevLondon, prevNy, tick, Grid(tick));
        var l = levels.FirstOrDefault(x => x.Type == "ny-poc");
        return (l, l is null ? missing.GetValueOrDefault("ny-poc") ?? "NY-POC nicht verfügbar" : null);
    }

    public static string SignalId(string kind, string session, DateTimeOffset decidedAt) =>
        $"br0-{kind.ToLowerInvariant()}-{session.ToLowerInvariant()}-{decidedAt.UtcDateTime.ToString("yyyyMMdd'T'HHmm", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Alle Signale einer Session aus den Kerzen bis zum aktuellen Schluss (aufsteigend, nur Session). Kausal: ein Aufruf mit den Kerzen bis Minute k
    /// liefert genau die Signale mit Entscheidung ≤ Schluss von k (per Test gegen den vollständigen Lauf geprüft). Reihenfolge: Entscheidungszeit, V1 vor OIP-P.
    /// </summary>
    public static List<Br0Signal> Signals(PlannedSessionWindow w, IReadOnlyList<Candle> bars, IReadOnlyList<MinuteFootprint?> fps, PoiLevel? nyPoc, decimal tick)
    {
        var res = new List<Br0Signal>();
        if (bars.Count == 0) return res;
        string day = w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var fpBy = new Dictionary<DateTimeOffset, MinuteFootprint?>();
        for (int k = 0; k < bars.Count; k++) fpBy[bars[k].OpenTime] = k < fps.Count ? fps[k] : null;
        var closes = new HashSet<DateTimeOffset>(bars.Select(b => b.CloseTime));
        if (nyPoc is not null)
            foreach (var rx in new PoiReactionDetector(tick, Grid(tick), dynamicLevels: false).Run(w, bars, t => fpBy.GetValueOrDefault(t), new[] { nyPoc }))
            {
                if (rx.Status != "bestätigt" || !closes.Contains(rx.DecidedAt)) continue;
                bool lg = rx.Direction == "Long";
                res.Add(new Br0Signal(SignalId("V1", w.Key, rx.DecidedAt), "V1", w.Key, day, lg, rx.DecidedAt, rx.BarClose, rx.Stop,
                    $"V1 Setup {rx.Setup} am NY-POC {nyPoc.Lower.ToString("0.##", CultureInfo.InvariantCulture)}–{nyPoc.Upper.ToString("0.##", CultureInfo.InvariantCulture)} ({nyPoc.Profile})"));
            }
        var oip = OpeningImpulsePullback.Detect(w, bars, fps, tick);
        if (oip.Price is { } p)
            res.Add(new Br0Signal(SignalId("OIP-P", w.Key, p.DecidedAt), "OIP-P", w.Key, day, p.Long, p.DecidedAt, p.RefPrice, p.Stop,
                $"OIP-P Rücksetzer nach Eröffnungsimpuls ({(p.Long ? "Long" : "Short")})"));
        return res.OrderBy(s => s.DecidedAt).ThenBy(s => s.Kind == "V1" ? 0 : 1).ToList();
    }

    /// <summary>Ziel ab dem tatsächlichen Fill: Fill ± 2 × |Fill − Stop|, auf Tick gerundet (wie V2Exit.V1 im Simulator).</summary>
    public static decimal Target(bool lng, decimal fill, decimal stop, decimal tick)
    {
        decimal r = Math.Abs(fill - RoundToTick(stop, tick));
        return RoundToTick(lng ? fill + TargetR * r : fill - TargetR * r, tick);
    }

    /// <summary>Stop liegt auf der Verlustseite des (erwarteten) Einstiegs? Sonst kein Trade (Referenz: „Stop nach Gap nicht auf der Verlustseite des Fills“).</summary>
    public static bool StopOnLossSide(bool lng, decimal entry, decimal stop, decimal tick) =>
        lng ? RoundToTick(stop, tick) < entry : RoundToTick(stop, tick) > entry;
}

/// <summary>Tagessteuerung von B/R0 im Live-/Demo-Betrieb (wie LtDayControl mit SupplementOnlyBeforeV1, ohne Kontoregeln): eine Position, Ergänzung nur vor dem ersten V1-Einstieg.</summary>
public sealed class Br0DayGate
{
    private string? _day; private bool _v1;
    public bool PositionOpen { get; private set; }
    public void NewDay(string day) { if (day != _day) { _day = day; _v1 = false; } }
    /// <summary>Sperrgrund oder null.</summary>
    public string? Block(Br0Signal s, DateTimeOffset now, DateTimeOffset closeOut)
    {
        NewDay(s.Day);
        if (now >= closeOut) return "Close-out erreicht – keine neuen Einstiege";
        if (PositionOpen) return "Position offen – Signal verfällt (nicht nachgeholt)";
        if (s.Kind != "V1" && _v1) return "OIP-P nur, solange heute noch kein V1-Einstieg ausgeführt wurde";
        return null;
    }
    public void Entered(Br0Signal s) { NewDay(s.Day); PositionOpen = true; if (s.Kind == "V1") _v1 = true; }
    public void Flat() => PositionOpen = false;
}
