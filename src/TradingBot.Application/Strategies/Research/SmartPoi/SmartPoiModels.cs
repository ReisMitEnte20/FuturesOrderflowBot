using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research.SmartPoi;

// Smart POI Orderflow Scalper (docs/SMART_POI_RULES.md, vor dem ersten Lauf festgelegt). Datenmodelle der Engine.
// Alles am 1m-Schluss aus Daten bis zu diesem Schluss. Liefert Zonen, Merkmale und Signal-Kandidaten – keine Orders.

/// <summary>Abgeschlossene Vorsession (Profilquelle). VolumeByRawPrice = Volumen je Rohpreis 0,25 aus dem Footprint.</summary>
public sealed record SpProfileSource(string Key, DateOnly Day, DateTimeOffset EndUtc, decimal High, decimal Low, IReadOnlyDictionary<decimal, decimal> VolumeByRawPrice);

public sealed record SpInput(string SessionKey, DateOnly Day, IReadOnlyList<Candle> Bars, IReadOnlyList<MinuteFootprint?> Fps, decimal Tick, decimal Grid,
    SpProfileSource? PrevLondon, SpProfileSource? PrevNy, IReadOnlyList<SpProfileSource> Composite);

/// <summary>Ein POI als Zonenmitglied. KnownBar = Kerze, an deren Schluss er bekannt wurde (−1 = vor Sessionbeginn).</summary>
public sealed record SpMember(string Type, string Family, string Label, decimal Low, decimal High, int KnownBar, DateTimeOffset KnownAt, DateOnly SourceDay, int AgeDays);

/// <summary>Zonenereignis. Kind: Neu, Mitglied, Status, Berührung, Reaktion, Durchbruch. Low/High = Grenzen NACH dem Ereignis.</summary>
public sealed record SpZoneEvent(int Bar, string Kind, string Status, string Text, decimal Low, decimal High, decimal? Strength = null, int? Touch = null);

public sealed class SpZone
{
    public required string Id { get; init; }
    public decimal Low { get; set; }
    public decimal High { get; set; }
    public int CreatedBar { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<SpMember> Members { get; } = new();
    public List<SpZoneEvent> Events { get; } = new();
    public string Status { get; set; } = SpStatus.New;
    public int Touches { get; set; }
    public int Breaks { get; set; }
    public int RefSide { get; set; }
    public string? InvalidReason { get; set; }
    public int? InvalidBar { get; set; }
    public List<(int Bar, decimal Strength)> Reactions { get; } = new();
    internal bool PrevOverlap;
    internal int EpisodeStart = -1;
    internal int TrackBar = -1, TrackSide;
    internal decimal TrackMax;
    internal bool TrackBroke;
    public decimal Mid => (Low + High) / 2m;
    public bool Invalid => InvalidReason is not null;
}

public static class SpStatus
{
    public const string New = "Neu", Untested = "Ungetestet", Approach = "Annäherung", Touched = "Berührt", Reaction = "Reaktion",
        Broken = "Durchbrochen", Retest = "Rücktest", Invalidated = "Invalidiert";
}

public sealed record SpSwing(int Bar, bool High, decimal Price, int ConfirmBar);
public sealed record SpHaMark(int Bar, string Side, decimal Price, decimal Volume, decimal Threshold);
/// <summary>Dynamisches Level einer Kerze (Wert der Vorkerze, ± 2 Ticks).</summary>
public sealed record SpDynLevel(string Type, string Family, string Label, decimal Value);

/// <summary>Ergebnis einer Zonenberührung (für POI-Reaktionsstatistik). Side +1 = von oben, −1 = von unten.</summary>
public sealed record SpTouchOutcome(string ZoneId, int Bar, int TouchNumber, int Side, IReadOnlyList<string> Types, IReadOnlyList<string> Families,
    bool Reaction, decimal? Strength, bool Broke, int ResolvedBar);

public sealed record SpFact(string Name, string Text, string Result);
public sealed record SpScorePart(string Name, int Points, string Text);

/// <summary>Basissignal einer Strategie (Preisreaktion ohne Orderflow) mit Bestätigungen 1–9 (null = nicht auswertbar), Voll-Bestätigung und Score.</summary>
public sealed record SpCandidate(int Id, string Strategy, string Session, string Day, bool Long, int Bar, DateTimeOffset SignalBarOpen, DateTimeOffset DecidedAt,
    string ZoneId, bool DynamicZone, decimal ZoneLow, decimal ZoneHigh, IReadOnlyList<string> ZoneTypes, IReadOnlyList<string> ZoneFamilies, int TouchNumber,
    decimal Stop, decimal? TargetC, bool? Full, string FullText, IReadOnlyList<bool?> Conf, int Score, IReadOnlyList<SpScorePart> ScoreParts, IReadOnlyList<SpFact> Facts);

public sealed class SpFeatures
{
    public required decimal?[] Volume, Bid, Ask, Delta, Cvd, Vwap, Sd, DevPoc, DevVah, DevVal, VolMean20, Atr14, AvwapHigh, AvwapLow;
    public required decimal[] Atrz;
    public required int[] Trend5;
    public required bool[] HaEvaluable;
    public required decimal?[] HaThreshold;
    public required List<SpHaMark>[] Ha;
    /// <summary>Divergenz-Ereignisse je Kerze (zonenunabhängig): Delta/CVD, Long/Short.</summary>
    public required bool[] DeltaDivLong, DeltaDivShort, CvdDivLong, CvdDivShort;
    public required List<(DateTimeOffset Close, decimal O, decimal H, decimal L, decimal C)> Five;
}

public sealed class SpSessionResult
{
    public required SpFeatures F { get; init; }
    public required List<SpZone> Zones { get; init; }
    public required List<SpSwing> Swings { get; init; }
    public required List<SpCandidate> Candidates { get; init; }
    public required List<SpTouchOutcome> Touches { get; init; }
    public required List<SpDynLevel>[] Dynamic { get; init; }
    public required List<string> Unavailable { get; init; }
}
