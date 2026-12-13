using System.Globalization;
using System.Text;

namespace TradingBot.TickStore;

/// <summary>Aggressorseite eines Trades, wie vom Datenfeed geliefert. Unknown heißt: der Feed hat keine Seite geliefert – nie raten.</summary>
public enum Aggressor { Unknown = 0, Buy = 1, Sell = 2 }

/// <summary>Ein einzelner Trade (Print): Börsenzeit in UTC, Preis, Menge, Aggressor.</summary>
public readonly record struct Tick(DateTime TimeUtc, decimal Price, decimal Qty, Aggressor Side)
{
    public static Tick Utc(DateTime time, decimal price, decimal qty, Aggressor side) =>
        new(time.Kind == DateTimeKind.Utc ? time : DateTime.SpecifyKind(time, DateTimeKind.Utc), price, qty, side);
}

/// <summary>Zeilenformat (JSON Lines, feste Feldreihenfolge): {"t":"2026-12-14T23:00:00.1234567Z","p":21500.25,"q":1,"a":"B"}.
/// Eine abgeschnittene letzte Zeile (Absturz beim Schreiben) wird beim Lesen erkannt und übersprungen.</summary>
public static class TickLine
{
    public static string Format(in Tick t)
    {
        var sb = new StringBuilder(72);
        sb.Append("{\"t\":\"").Append(t.TimeUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture))
          .Append("\",\"p\":").Append(t.Price.ToString(CultureInfo.InvariantCulture))
          .Append(",\"q\":").Append(t.Qty.ToString(CultureInfo.InvariantCulture))
          .Append(",\"a\":\"").Append(t.Side switch { Aggressor.Buy => 'B', Aggressor.Sell => 'S', _ => 'U' }).Append("\"}");
        return sb.ToString();
    }

    public static bool TryParse(string? line, out Tick tick)
    {
        tick = default;
        if (string.IsNullOrEmpty(line) || line[0] != '{' || line[^1] != '}') return false;
        int ti = line.IndexOf("\"t\":\"", StringComparison.Ordinal), pi = line.IndexOf("\"p\":", StringComparison.Ordinal),
            qi = line.IndexOf("\"q\":", StringComparison.Ordinal), ai = line.IndexOf("\"a\":\"", StringComparison.Ordinal);
        if (ti < 0 || pi < 0 || qi < 0 || ai < 0) return false;
        int te = line.IndexOf('"', ti + 5);
        if (te < 0) return false;
        if (!DateTime.TryParse(line.AsSpan(ti + 5, te - ti - 5), CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var time)) return false;
        if (!decimal.TryParse(Num(line, pi + 4), NumberStyles.Number, CultureInfo.InvariantCulture, out var p)) return false;
        if (!decimal.TryParse(Num(line, qi + 4), NumberStyles.Number, CultureInfo.InvariantCulture, out var q)) return false;
        if (ai + 5 >= line.Length) return false;
        var side = line[ai + 5] switch { 'B' => Aggressor.Buy, 'S' => Aggressor.Sell, 'U' => Aggressor.Unknown, _ => (Aggressor)(-1) };
        if ((int)side < 0) return false;
        tick = new Tick(DateTime.SpecifyKind(time, DateTimeKind.Utc), p, q, side);
        return true;
    }

    private static string Num(string s, int start)
    {
        int e = start;
        while (e < s.Length && (char.IsDigit(s[e]) || s[e] is '.' or '-')) e++;
        return s.Substring(start, e - start);
    }
}

/// <summary>CME-Globex-Handelstag für Nasdaq-Futures: 18:00 ET (Vortag) bis 17:00 ET, Sommer-/Winterzeit über die Zeitzonen-Datenbank.
/// Session-Abschnitte (ET): Asien 18:00–03:00, London 03:00–09:30, New York 09:30–16:00, Spät 16:00–17:00.
/// Feiertage/verkürzte Tage kennt der Kalender nicht – sie erscheinen als Lücke am Tagesende und werden nicht „complete“.</summary>
public sealed class CmeCalendar
{
    public static readonly string[] Segments = { "Asien", "London", "New York", "Spät" };
    private static readonly TimeSpan Open = new(18, 0, 0), Close = new(17, 0, 0), LondonStart = new(3, 0, 0),
        NyStart = new(9, 30, 0), NyEnd = new(16, 0, 0);

    public TimeZoneInfo Et { get; }
    public CmeCalendar(TimeZoneInfo? et = null) => Et = et ?? FindEt();

    public static TimeZoneInfo FindEt()
    {
        foreach (var id in new[] { "America/New_York", "Eastern Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (Exception) { }
        throw new InvalidOperationException("Zeitzone America/New_York nicht gefunden");
    }

    public DateTime ToEt(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Et);
    public DateTime FromEt(DateTime et) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(et, DateTimeKind.Unspecified), Et);

    /// <summary>Handelstag (ET-Datum des Session-Endes). Wochenende zählt zum Montag.</summary>
    public DateOnly TradingDay(DateTime utc)
    {
        var et = ToEt(utc);
        var d = DateOnly.FromDateTime(et);
        if (et.TimeOfDay >= Open) d = d.AddDays(1);
        while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1);
        return d;
    }

    public (DateTime StartUtc, DateTime EndUtc) Bounds(DateOnly day)
    {
        var prev = day.AddDays(-1);
        return (FromEt(prev.ToDateTime(TimeOnly.FromTimeSpan(Open))), FromEt(day.ToDateTime(TimeOnly.FromTimeSpan(Close))));
    }

    /// <summary>Börse geschlossen: tägliche Pause 17–18 ET, Fr 17:00 – So 18:00.</summary>
    public bool IsClosed(DateTime utc)
    {
        var et = ToEt(utc);
        var t = et.TimeOfDay;
        return et.DayOfWeek switch
        {
            DayOfWeek.Saturday => true,
            DayOfWeek.Sunday => t < Open,
            DayOfWeek.Friday => t >= Close,
            _ => t >= Close && t < Open,
        };
    }

    public string Segment(DateTime utc)
    {
        var t = ToEt(utc).TimeOfDay;
        if (t >= Open || t < LondonStart) return "Asien";
        if (t < NyStart) return "London";
        if (t < NyEnd) return "New York";
        return t < Close ? "Spät" : "Pause";
    }

    /// <summary>Handelstage (Mo–Fr) im Bereich, aufsteigend.</summary>
    public static IEnumerable<DateOnly> Days(DateOnly from, DateOnly to)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) yield return d;
    }
}
