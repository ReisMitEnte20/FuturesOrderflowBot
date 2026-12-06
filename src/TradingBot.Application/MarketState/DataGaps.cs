using TradingBot.Domain.Models;

namespace TradingBot.Application.MarketState;

/// <summary>Art einer Datenlücke im Mitschnitt.</summary>
public enum GapKind
{
    /// <summary>Liegt in einer planmäßigen Handelspause der Börse (CME Globex Aktienindex: täglich 16:00–17:00 Chicago, Wochenende).</summary>
    TradingPause,
    /// <summary>Durch Verbindungsdaten belegter Ausfall des Datenanschlusses (z. B. ATAS-Log „Rithmic disconnected“ → „connected“).</summary>
    FeedOutage,
    /// <summary>Weder Börsenpause noch belegter Ausfall: Ursache unbekannt (z. B. sehr ruhiger Markt oder unprotokollierter Ausfall).</summary>
    Unexplained,
}

/// <summary>Belegter Ausfall des Datenanschlusses (UTC), mit Herkunft des Belegs.</summary>
public sealed record FeedOutage(DateTimeOffset FromUtc, DateTimeOffset ToUtc, string Evidence);

/// <summary>Lücke zwischen zwei aufeinanderfolgenden Trades, die den Mitschnitt teilt.</summary>
public sealed record DataGap(int FirstIndexAfter, DateTimeOffset LastTradeBefore, DateTimeOffset FirstTradeAfter, GapKind Kind, string Evidence)
{
    public double Seconds => (FirstTradeAfter - LastTradeBefore).TotalSeconds;
    public string KindText => Kind switch
    {
        GapKind.TradingPause => "erkannte Handelspause",
        GapKind.FeedOutage => "Feed-Ausfall (durch Verbindungsdaten belegt)",
        _ => "Ursache unbelegt",
    };
}

/// <summary>Ein zusammenhängender Abschnitt [From, To) des Tradestroms mit seinem Datenfenster.</summary>
public sealed record DataSegment(int From, int To, DateTimeOffset StartUtc, DateTimeOffset EndUtc, DataGap? GapBefore);

/// <summary>
/// Teilt einen Tradestrom an Datenlücken. Eine Lücke ist ein Abstand von MEHR als <see cref="SplitAfterSeconds"/> zwischen zwei
/// aufeinanderfolgenden Trades (genau 60 s ist keine Lücke). Nach einer Lücke beginnen Bars, 4RxV-Ketten, Setup-Kandidaten und
/// Filter-Vorgeschichte neu (der Host bekommt je Abschnitt einen Segmentstart). Jeder Trade gehört genau einem Abschnitt an.
/// </summary>
public static class DataGaps
{
    public const double SplitAfterSeconds = 60;

    public static IReadOnlyList<DataSegment> Split(IReadOnlyList<MarketTick> ticks, DateTimeOffset dataStart, DateTimeOffset dataEnd,
        IReadOnlyList<FeedOutage>? outages = null, double splitAfterSeconds = SplitAfterSeconds)
    {
        var res = new List<DataSegment>();
        if (ticks.Count == 0) { res.Add(new DataSegment(0, 0, dataStart, dataEnd, null)); return res; }
        int from = 0; DataGap? before = null;
        for (int i = 1; i <= ticks.Count; i++)
        {
            bool cut = i < ticks.Count && (ticks[i].Timestamp - ticks[i - 1].Timestamp).TotalSeconds > splitAfterSeconds;
            if (!cut && i < ticks.Count) continue;
            var s0 = from == 0 ? dataStart : ticks[from].Timestamp;
            var s1 = i == ticks.Count ? dataEnd : ticks[i - 1].Timestamp.AddTicks(1);
            res.Add(new DataSegment(from, i, s0, s1, before));
            if (i < ticks.Count)
            {
                var (kind, ev) = Classify(ticks[i - 1].Timestamp, ticks[i].Timestamp, outages);
                before = new DataGap(i, ticks[i - 1].Timestamp, ticks[i].Timestamp, kind, ev);
                from = i;
            }
        }
        return res;
    }

    /// <summary>Börsenpause vor belegtem Ausfall: Liegt die Lücke vollständig in einer planmäßigen Pause, erklärt die Pause sie.
    /// Sonst zählt ein überlappender, durch Verbindungsdaten belegter Ausfall. Ohne beides: Ursache unbelegt.</summary>
    public static (GapKind Kind, string Evidence) Classify(DateTimeOffset lastBefore, DateTimeOffset firstAfter, IReadOnlyList<FeedOutage>? outages)
    {
        if (InExchangePause(lastBefore, firstAfter, out var pause)) return (GapKind.TradingPause, pause);
        var o = outages?.FirstOrDefault(x => x.FromUtc < firstAfter && x.ToUtc > lastBefore);
        if (o is not null) return (GapKind.FeedOutage, $"getrennt {o.FromUtc:HH:mm:ss}–{o.ToUtc:HH:mm:ss} UTC ({o.Evidence})");
        return (GapKind.Unexplained, outages is null || outages.Count == 0
            ? "keine Verbindungsdaten zum Mitschnitt vorhanden, nicht im Börsenzeitplan"
            : "kein Verbindungsabbruch protokolliert, nicht im Börsenzeitplan");
    }

    private static readonly TimeZoneInfo Chicago = FindChicago();
    private static TimeZoneInfo FindChicago()
    {
        foreach (var id in new[] { "America/Chicago", "Central Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { }
        return TimeZoneInfo.Utc;
    }

    /// <summary>CME Globex Aktienindex-Futures: Handelspause täglich 16:00–17:00 Chicago (Mo–Do) und Fr 16:00 bis So 17:00.
    /// Die Lücke zählt als Handelspause, wenn die Pause zwischen dem letzten Trade davor und dem ersten danach liegt.</summary>
    public static bool InExchangePause(DateTimeOffset lastBefore, DateTimeOffset firstAfter, out string text)
    {
        var a = TimeZoneInfo.ConvertTime(lastBefore, Chicago);
        var b = TimeZoneInfo.ConvertTime(firstAfter, Chicago);
        for (var d = a.Date.AddDays(-3); d <= b.Date; d = d.AddDays(1))
        {
            var pStart = new DateTimeOffset(d.AddHours(16), Chicago.GetUtcOffset(d.AddHours(16)));
            int days = d.DayOfWeek == DayOfWeek.Friday ? 2 : 0;
            var endLocal = d.AddDays(days).AddHours(17);
            var pEnd = new DateTimeOffset(endLocal, Chicago.GetUtcOffset(endLocal));
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            // Pause innerhalb der Lücke (Toleranz 2 min: der letzte Trade fällt oft kurz vor 16:00, der erste kurz nach 17:00)
            if (pStart >= lastBefore.AddMinutes(-2) && pStart <= firstAfter && pEnd <= firstAfter.AddMinutes(2) && pEnd >= lastBefore)
            {
                text = $"CME-Handelspause {pStart.UtcDateTime:dd.MM. HH:mm}–{pEnd.UtcDateTime:dd.MM. HH:mm} UTC ({(days > 0 ? "Wochenende" : "täglich 16:00–17:00 Chicago")})";
                return true;
            }
        }
        text = "";
        return false;
    }
}
