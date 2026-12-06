using TradingBot.Application.Sessions;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

/// <summary>
/// NY POC REACTION V1 (docs/NY_POC_REACTION_V1.md) – eingefroren am 2026-12-06, vor jeder Auswertung neuer Daten.
/// Genau die Regeln, unter denen „ny-poc“ im Lauf poi-20261204-185534 gemessen wurde (POI + Preisreaktion, Setup A und B, Initialstop + 2R),
/// aber als eigenständige Strategie: EINZIGES handelbares Level ist der POC des vorherigen aufgenommenen NY-Fensters (09:30–12:00 ET).
/// Keine anderen POIs, keine Bündelung mit anderen Levels, keine Filter. Liefert nur Reaktionen (Signale mit Stop) – keine Orders.
/// </summary>
public static class NyPocReactionV1
{
    public const string Id = "ny-poc-reaction-v1";
    public const string Name = "NY POC REACTION V1";
    public const string RulesDoc = "docs/NY_POC_REACTION_V1.md";
    public const string FrozenAt = "2026-12-06";
    public const string SourceRun = "poi-20261204-185534";
    /// <summary>Festes Ziel in Vielfachen des Initialrisikos (Abstand Fill – Initialstop).</summary>
    public const decimal RMultiple = 2m;
    public const string LevelType = "ny-poc";

    /// <summary>
    /// Das Level für eine Session am Tag <c>day</c>: POC des NY-Fensters am vorherigen Wochentag (bekannt ab dessen Fensterende).
    /// null + Grund, wenn diese NY-Session oder ihr Footprint fehlt (kein Rückgriff auf ältere Tage).
    /// </summary>
    public static PoiLevel? Level(PoiSessionData? prevNy, decimal tick, decimal zoneGrid, out string? unavailable)
    {
        var (levels, missing) = PoiCatalog.StaticLevels(null, prevNy, tick, zoneGrid);
        var l = levels.FirstOrDefault(x => x.Type == LevelType);
        unavailable = l is null ? missing.GetValueOrDefault(LevelType) ?? "kein POC" : null;
        return l;
    }

    /// <summary>Vorheriger Wochentag (Sa/So übersprungen) – Quelle des NY-Profils.</summary>
    public static DateOnly PreviousWeekday(DateOnly d)
    {
        var p = d.AddDays(-1);
        while (p.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) p = p.AddDays(-1);
        return p;
    }

    /// <summary>Reaktionen A/B nur am NY-POC (HVN/VWAP nicht handelbar, nur Merkmale).</summary>
    public static List<PoiReaction> Detect(PlannedSessionWindow w, IReadOnlyList<Candle> bars, Func<DateTimeOffset, MinuteFootprint?> footprint, PoiLevel? level, decimal tick, decimal zoneGrid)
        => level is null ? new List<PoiReaction>() : new PoiReactionDetector(tick, zoneGrid, dynamicLevels: false).Run(w, bars, footprint, new[] { level });
}
