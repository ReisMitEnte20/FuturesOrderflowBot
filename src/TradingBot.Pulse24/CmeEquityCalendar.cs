using System.Globalization;
using System.Text.Json;

namespace TradingBot.Pulse24;

/// <summary>Feines CME-Segment in Börsenzeit (America/Chicago), Register PULSE24-R1 §3.</summary>
public enum MarketSegment
{
    Closed,
    GlobexOpen,    // 17:00–18:00 CT
    Asia,          // 18:00–02:00
    LondonEu,      // 02:00–07:00
    UsPremarket,   // 07:00–08:30
    NyOpen,        // 08:30–09:30
    Midday,        // 09:30–13:00
    Afternoon,     // 13:00–14:30
    Close,         // 14:30–15:00
    PostClose,     // 15:00–16:00
}

/// <summary>Ein Feiertags-/Sondertag aus <c>config/calendars/cme-equity-holidays.json</c>.</summary>
public sealed record CmeHoliday(DateOnly Date, string Name, TimeOnly? CloseCt, string Source, bool Verified);

/// <summary>
/// CME-Globex-Kalender für Equity-Index-Futures (NQ/MNQ) in Börsenzeit America/Chicago.
/// Regulär So–Fr 17:00–16:00 CT, tägliche Wartungspause 16:00–17:00 CT, Wochenende Fr 16:00 – So 17:00.
/// Feiertage: <c>CloseCt</c> = Halt/Schluss am Datum, <c>null</c> = ganzer Tag geschlossen (auch die Sitzung ab 17:00 des Vortags).
/// Wiedereröffnung 17:00 CT desselben Datums (außer am Wochenende). Außerhalb des Gültigkeitsbereichs: geschlossen (fail-closed).
/// Handelstag (Börsentag) ≠ deutscher Kalendertag: ab 17:00 CT gehört die Zeit zum nächsten Handelstag.
/// </summary>
public sealed class CmeEquityCalendar
{
    private static readonly TimeOnly Open = new(17, 0), RegularClose = new(16, 0);
    private readonly Dictionary<DateOnly, CmeHoliday> _days;
    public TimeZoneInfo Ct { get; }
    public DateOnly ValidFrom { get; }
    public DateOnly ValidTo { get; }
    public IReadOnlyCollection<CmeHoliday> Holidays => _days.Values;

    public CmeEquityCalendar(IEnumerable<CmeHoliday> holidays, DateOnly validFrom, DateOnly validTo, TimeZoneInfo? ct = null)
    {
        _days = holidays.ToDictionary(h => h.Date);
        ValidFrom = validFrom; ValidTo = validTo;
        Ct = ct ?? FindCt();
    }

    public static TimeZoneInfo FindCt()
    {
        foreach (var id in new[] { "America/Chicago", "Central Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        throw new InvalidOperationException("Zeitzone America/Chicago nicht gefunden.");
    }

    public static CmeEquityCalendar Load(string path)
    {
        using var s = File.OpenRead(path);
        using var doc = JsonDocument.Parse(s);
        var r = doc.RootElement;
        var list = new List<CmeHoliday>();
        foreach (var d in r.GetProperty("days").EnumerateArray())
        {
            var close = d.GetProperty("closeCt");
            list.Add(new CmeHoliday(
                DateOnly.ParseExact(d.GetProperty("date").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                d.GetProperty("name").GetString() ?? "",
                close.ValueKind == JsonValueKind.Null ? null : TimeOnly.ParseExact(close.GetString()!, "HH:mm", CultureInfo.InvariantCulture),
                d.GetProperty("source").GetString() ?? "",
                d.GetProperty("verified").GetBoolean()));
        }
        return new CmeEquityCalendar(list,
            DateOnly.ParseExact(r.GetProperty("validFrom").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateOnly.ParseExact(r.GetProperty("validTo").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    public DateTime ToCt(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Ct);
    public DateTime FromCt(DateTime ct) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(ct, DateTimeKind.Unspecified), Ct);

    public CmeHoliday? Holiday(DateOnly d) => _days.TryGetValue(d, out var h) ? h : null;

    /// <summary>Ist der Markt zu diesem UTC-Zeitpunkt geöffnet?</summary>
    public bool IsOpen(DateTime utc)
    {
        var ct = ToCt(utc);
        var date = DateOnly.FromDateTime(ct);
        if (date < ValidFrom || date > ValidTo) return false;
        var t = TimeOnly.FromDateTime(ct);
        var dow = ct.DayOfWeek;
        // Wochenende und tägliche Pause
        if (dow == DayOfWeek.Saturday) return false;
        if (dow == DayOfWeek.Friday && t >= RegularClose) return false;
        if (dow == DayOfWeek.Sunday && t < Open) return false;
        if (t >= RegularClose && t < Open) return false;
        // Feiertag am Datum: Halt ab CloseCt (bzw. ganztägig) bis 17:00
        var h = Holiday(date);
        if (h is not null && t < Open && (h.CloseCt is null || t >= h.CloseCt.Value)) return false;
        // Abendsitzung ab 17:00 gehört zum nächsten Datum: ist dieses ganztägig geschlossen, findet sie nicht statt
        if (t >= Open)
        {
            var next = date.AddDays(1);
            var hn = Holiday(next);
            if (hn is not null && hn.CloseCt is null) return false;
            // 24.12.-Muster: Frühschluss ohne Abendsitzung entsteht durch den geschlossenen Folgetag (oben)
        }
        return true;
    }

    /// <summary>
    /// Nächster Zeitpunkt (UTC), an dem der Markt schließt (regulärer Schluss 16:00 CT, Feiertags-Halt oder Frühschluss).
    /// Die laufende Sitzung endet am Datum <c>sessionDate</c> (ab 17:00 CT das Folgedatum). Ist der Markt zu, wird <paramref name="utc"/> zurückgegeben.
    /// </summary>
    public DateTime NextCloseUtc(DateTime utc)
    {
        if (!IsOpen(utc)) return utc;
        var ct = ToCt(utc);
        var date = DateOnly.FromDateTime(ct);
        var sessionDate = TimeOnly.FromDateTime(ct) >= Open ? date.AddDays(1) : date;
        var closeT = Holiday(sessionDate)?.CloseCt ?? RegularClose;
        if (closeT > RegularClose) closeT = RegularClose;
        return FromCt(sessionDate.ToDateTime(closeT));
    }

    /// <summary>CME-Handelstag (Börsentag) des Zeitpunkts: ab 17:00 CT der nächste Wochentag; ganztägig geschlossene Tage werden übersprungen.</summary>
    public DateOnly TradingDay(DateTime utc)
    {
        var ct = ToCt(utc);
        var d = DateOnly.FromDateTime(ct);
        if (TimeOnly.FromDateTime(ct) >= Open) d = d.AddDays(1);
        for (var i = 0; i < 10; i++)
        {
            var weekend = d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var closed = Holiday(d) is { CloseCt: null };
            if (!weekend && !closed) return d;
            d = d.AddDays(1);
        }
        return d;
    }

    public MarketSegment Segment(DateTime utc)
    {
        if (!IsOpen(utc)) return MarketSegment.Closed;
        var t = TimeOnly.FromDateTime(ToCt(utc));
        var m = t.Hour * 60 + t.Minute;
        if (m >= 17 * 60 && m < 18 * 60) return MarketSegment.GlobexOpen;
        if (m >= 18 * 60 || m < 2 * 60) return MarketSegment.Asia;
        if (m < 7 * 60) return MarketSegment.LondonEu;
        if (m < 8 * 60 + 30) return MarketSegment.UsPremarket;
        if (m < 9 * 60 + 30) return MarketSegment.NyOpen;
        if (m < 13 * 60) return MarketSegment.Midday;
        if (m < 14 * 60 + 30) return MarketSegment.Afternoon;
        if (m < 15 * 60) return MarketSegment.Close;
        return MarketSegment.PostClose;
    }

    /// <summary>Minute des Tages in CT (0..1439) – Schlüssel für tageszeitrelative Volumen.</summary>
    public int MinuteOfDayCt(DateTime utc) { var c = ToCt(utc); return c.Hour * 60 + c.Minute; }
}
