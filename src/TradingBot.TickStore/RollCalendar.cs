using System.Globalization;
using System.Text.Json;

namespace TradingBot.TickStore;

public sealed record RollEntry(char Month, int Year, DateOnly RollDate, DateOnly LastTradeDate);

/// <summary>
/// CME-Rollkalender (config/calendars/cme-equity-rolls.json) – EINE Quelle für Adapter, Recorder, Backend und Startskript.
/// Front-Kontrakt an einem CME-Handelstag = der früheste Eintrag, dessen Rolltermin noch NICHT erreicht ist. Liegt der Tag hinter dem letzten
/// Rolltermin, ist kein Front-Kontrakt bestimmbar → null (fail-closed: keine Signale, „Kalender ergänzen“). Ebenso VOR dem ersten Rolltermin:
/// dort ist der Vorgängerkontrakt unbekannt (früher lieferte Front für jedes frühere Datum den ersten Eintrag – falsch für Historie).
/// </summary>
public sealed class RollCalendar
{
    public IReadOnlyList<RollEntry> Entries { get; }
    public string Source { get; }
    public RollCalendar(IReadOnlyList<RollEntry> entries, string source = "")
    {
        if (entries.Count == 0) throw new ArgumentException("Rollkalender leer");
        for (int i = 1; i < entries.Count; i++)
            if (entries[i].RollDate <= entries[i - 1].RollDate) throw new ArgumentException("Rollkalender nicht aufsteigend");
        Entries = entries; Source = source;
    }

    /// <summary>Letzter Tag, für den ein Front-Kontrakt bestimmbar ist (Tag vor dem letzten Rolltermin).</summary>
    public DateOnly ValidUntil => Entries[^1].RollDate.AddDays(-1);

    /// <summary>Erster Tag, für den ein Front-Kontrakt bestimmbar ist (erster Rolltermin; ab dort gilt der zweite Eintrag).</summary>
    public DateOnly ValidFrom => Entries[0].RollDate;

    public FuturesContract? Front(string root, DateOnly tradingDay)
    {
        if (tradingDay < ValidFrom) return null;
        foreach (var e in Entries)
            if (tradingDay < e.RollDate) return new FuturesContract(root.ToUpperInvariant(), e.Month, e.Year);
        return null;
    }

    public RollEntry? Of(FuturesContract c) => Entries.FirstOrDefault(e => e.Month == c.Month && e.Year == c.Year);

    public static RollCalendar Parse(string json, string source = "")
    {
        using var d = JsonDocument.Parse(json);
        var list = new List<RollEntry>();
        foreach (var r in d.RootElement.GetProperty("rolls").EnumerateArray())
        {
            var code = r.GetProperty("contract").GetString() ?? "";
            if (code.Length != 3 || !"FGHJKMNQUVXZ".Contains(code[0]) || !int.TryParse(code[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var yy))
                throw new FormatException("Ungültiger Kontrakt im Rollkalender: " + code);
            list.Add(new RollEntry(code[0], 2000 + yy,
                DateOnly.ParseExact(r.GetProperty("rollDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                DateOnly.ParseExact(r.GetProperty("lastTradeDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }
        return new RollCalendar(list, source);
    }

    public static RollCalendar? TryLoad(string path, out string? error)
    {
        error = null;
        try
        {
            if (!File.Exists(path)) { error = "Rollkalender fehlt: " + path; return null; }
            return Parse(File.ReadAllText(path), path);
        }
        catch (Exception ex) when (ex is IOException or JsonException or FormatException or ArgumentException or KeyNotFoundException or InvalidOperationException)
        { error = "Rollkalender ungültig: " + ex.Message; return null; }
    }
}
