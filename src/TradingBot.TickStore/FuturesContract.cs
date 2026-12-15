using System.Globalization;
using System.Text.RegularExpressions;

namespace TradingBot.TickStore;

/// <summary>
/// Monatskontrakt eines CME-Aktienindex-Futures (z. B. MNQZ6, MNQH7). Erkennt Endloskontrakte („MNQ“) als NICHT-Monatskontrakt.
/// Rolltermine kommen ausschließlich aus dem CME-Rollkalender (<see cref="RollCalendar"/>, config/calendars/cme-equity-rolls.json).
/// <see cref="Expiry"/> (dritter Freitag) ist nur Information. Reine Kalenderrechnung, keine Marktdaten.
/// </summary>
public sealed record FuturesContract(string Root, char Month, int Year)
{
    private const string Codes = "FGHJKMNQUVXZ";
    private static readonly char[] Quarterly = { 'H', 'M', 'U', 'Z' };

    public string Code => $"{Root}{Month}{Year % 10}";
    public int MonthNumber => Codes.IndexOf(Month) + 1;
    public bool IsQuarterly => Array.IndexOf(Quarterly, Month) >= 0;

    /// <summary>Dritter Freitag des Kontraktmonats.</summary>
    public DateOnly Expiry
    {
        get
        {
            var d = new DateOnly(Year, MonthNumber, 1);
            while (d.DayOfWeek != DayOfWeek.Friday) d = d.AddDays(1);
            return d.AddDays(14);
        }
    }


    /// <summary>„MNQH7“, „mnqh7“, „MNQH7@CME“, „MNQH27“ → Monatskontrakt. „MNQ“, „MNQ@CME“, „MNQ CONT“ oder fremde Wurzel → false.</summary>
    public static bool TryParse(string? code, string root, DateOnly reference, out FuturesContract contract)
    {
        contract = null!;
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(root)) return false;
        var c = code.Trim();
        int at = c.IndexOfAny(new[] { '@', ' ', '.', ':' });
        if (at >= 0) c = c[..at];
        var m = Regex.Match(c, "^" + Regex.Escape(root) + "([FGHJKMNQUVXZ])(\\d{1,2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!m.Success) return false;
        int y = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        int year;
        if (m.Groups[2].Value.Length == 2) year = 2000 + y;
        else
        {
            // eine Ziffer: Jahr im Fenster [Referenz − 1, Referenz + 8]
            year = reference.Year - reference.Year % 10 + y;
            if (year < reference.Year - 1) year += 10;
            if (year > reference.Year + 8) year -= 10;
        }
        contract = new FuturesContract(root.ToUpperInvariant(), char.ToUpperInvariant(m.Groups[1].Value[0]), year);
        return true;
    }

    /// <summary>Kurzer deutscher Klartext für die Kontrakt-Prüfung, oder null wenn alles passt. Ohne Kalender oder hinter seinem Ende: Sperre.</summary>
    public static string? Problem(string? code, string root, DateOnly tradingDay, RollCalendar? calendar)
    {
        if (calendar is null) return "CME-Rollkalender fehlt (config/calendars/cme-equity-rolls.json) – neu installieren; ohne Kalender keine Signale.";
        var front = calendar.Front(root, tradingDay);
        if (front is null && tradingDay < calendar.ValidFrom) return $"CME-Rollkalender beginnt erst am {calendar.ValidFrom:dd.MM.yyyy} – für frühere Tage ist kein Front-Kontrakt bestimmbar.";
        if (front is null) return $"CME-Rollkalender endet am {calendar.ValidUntil:dd.MM.yyyy} – Kalender ergänzen und neu installieren; bis dahin keine Signale.";
        string rollTxt = calendar.Of(front)!.RollDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        if (!TryParse(code, root, tradingDay, out var c))
            return $"Kein Monatskontrakt: „{(string.IsNullOrWhiteSpace(code) ? "unbekannt" : code)}“ (Endloskontrakt oder unbekannter Name). " +
                   $"Ein verketteter Verlauf kann das NY-Vortagsprofil aus einem anderen Kontrakt übernehmen – Chart auf {front.Code} umstellen.";
        if (!c.IsQuarterly) return $"{c.Code} ist kein Quartalskontrakt – Chart auf {front.Code} umstellen.";
        if (c.Code != front.Code)
        {
            var own = calendar.Of(c);
            return own is not null && tradingDay >= own.RollDate
                ? $"{c.Code} ist seit dem CME-Rolltermin {own.RollDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)} nicht mehr Front-Kontrakt – Chart auf {front.Code} umstellen."
                : $"{c.Code} ist nicht Front-Kontrakt (Front bis zum CME-Rolltermin {rollTxt}: {front.Code}) – Chart auf {front.Code} umstellen.";
        }
        return null;
    }
}
