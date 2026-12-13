using System.Globalization;
using System.Text.RegularExpressions;

namespace TradingBot.TickStore;

/// <summary>
/// Monatskontrakt eines CME-Aktienindex-Futures (z. B. MNQZ6, MNQH7). Erkennt Endloskontrakte („MNQ“) als NICHT-Monatskontrakt.
/// Verfall = dritter Freitag des Kontraktmonats; Rolltermin = Verfall − <c>rollDaysBeforeExpiry</c> Kalendertage
/// (Wert aus config/instruments, CME-Regel für Aktienindizes: 8 → Donnerstag der Vorwoche). Reine Kalenderrechnung, keine Marktdaten.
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

    public DateOnly RollDate(int rollDaysBeforeExpiry) => Expiry.AddDays(-rollDaysBeforeExpiry);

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

    /// <summary>Front-Kontrakt (Quartal) an einem Handelstag: der früheste Quartalskontrakt, dessen Rolltermin noch NICHT erreicht ist.
    /// Ab dem Rolltermin gilt der nächste Quartalskontrakt.</summary>
    public static FuturesContract Front(string root, DateOnly tradingDay, int rollDaysBeforeExpiry)
    {
        for (int i = 0; i < 6; i++)
        {
            var month = new DateOnly(tradingDay.Year, tradingDay.Month, 1).AddMonths(i);
            if (month.Month % 3 != 0) continue;
            var c = new FuturesContract(root.ToUpperInvariant(), Codes[month.Month - 1], month.Year);
            if (tradingDay < c.RollDate(rollDaysBeforeExpiry)) return c;
        }
        throw new InvalidOperationException("kein Front-Kontrakt bestimmbar");
    }

    /// <summary>Kurzer deutscher Klartext für die Kontrakt-Prüfung, oder null wenn alles passt.</summary>
    public static string? Problem(string? code, string root, DateOnly tradingDay, int rollDaysBeforeExpiry)
    {
        var front = Front(root, tradingDay, rollDaysBeforeExpiry);
        string rollTxt = front.RollDate(rollDaysBeforeExpiry).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        if (!TryParse(code, root, tradingDay, out var c))
            return $"Kein Monatskontrakt: „{(string.IsNullOrWhiteSpace(code) ? "unbekannt" : code)}“ (Endloskontrakt oder unbekannter Name). " +
                   $"Ein verketteter Verlauf kann das NY-Vortagsprofil aus einem anderen Kontrakt übernehmen – Chart auf {front.Code} umstellen.";
        if (!c.IsQuarterly) return $"{c.Code} ist kein Quartalskontrakt – Chart auf {front.Code} umstellen.";
        if (c.Code != front.Code)
        {
            var prevRoll = c.RollDate(rollDaysBeforeExpiry);
            return tradingDay >= prevRoll
                ? $"{c.Code} ist seit dem Rolltermin {prevRoll:dd.MM.yyyy} nicht mehr Front-Kontrakt – Chart auf {front.Code} umstellen."
                : $"{c.Code} ist noch nicht Front-Kontrakt (Front bis {rollTxt}: {front.Code}) – Chart auf {front.Code} umstellen.";
        }
        return null;
    }
}
