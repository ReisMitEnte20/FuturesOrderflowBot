using System.Text;

namespace TradingBot.TickStore;

public sealed record TickDayRow(string Contract, string Day, string Status, long Count, long Bytes, int Gaps, double GapMinutes,
    IReadOnlyDictionary<string, double> CoveragePct, DateTime? FirstUtc, DateTime? LastUtc, long Duplicates, long Conflicts,
    int OpenParts, long OpenPartBytes);

public sealed record TickStorageOverview(string Root, bool Exists, long TotalBytes, long? FreeBytes, int Days, int Complete, int Partial,
    int Running, long Ticks, int OpenParts, long OpenPartBytes, IReadOnlyList<string> Contracts, IReadOnlyList<TickDayRow> Rows);

public sealed record BackfillRange(DateOnly Day, DateTime FromUtc, DateTime ToUtc, string Reason);

/// <summary>Speicherübersicht und Nachlade-Plan der lokalen Tickdatenbank (nur Dateisystem, keine Marktdatenquelle).</summary>
public static class TickStorage
{
    public static TickStorageOverview Overview(string root)
    {
        if (!Directory.Exists(root))
            return new(root, false, 0, Free(root), 0, 0, 0, 0, 0, 0, 0, Array.Empty<string>(), Array.Empty<TickDayRow>());
        var rows = new List<TickDayRow>();
        var contracts = new List<string>();
        long total = 0;
        foreach (var cdir in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.Ordinal))
        {
            var contract = Path.GetFileName(cdir);
            var days = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var m in Directory.GetFiles(cdir, "*.meta.json")) days.Add(Path.GetFileName(m)[..10]);
            var partsRoot = Path.Combine(cdir, "parts");
            if (Directory.Exists(partsRoot)) foreach (var p in Directory.GetDirectories(partsRoot)) days.Add(Path.GetFileName(p));
            if (days.Count == 0) continue;
            contracts.Add(contract);
            foreach (var day in days)
            {
                var meta = TickDayMerger.ReadMeta(Path.Combine(cdir, day + ".meta.json"));
                var pdir = Path.Combine(partsRoot, day);
                var parts = Directory.Exists(pdir) ? Directory.GetFiles(pdir, "*.jsonl").Select(f => new FileInfo(f)).ToList() : new List<FileInfo>();
                long pb = parts.Sum(p => p.Length);
                long bytes = meta?.Bytes ?? 0;
                total += bytes + pb;
                rows.Add(new TickDayRow(contract, day, meta?.Status ?? "offen", meta?.Count ?? 0, bytes, meta?.Gaps.Count ?? 0,
                    Math.Round((meta?.Gaps.Sum(g => g.Seconds) ?? 0) / 60.0, 1), meta?.CoveragePct ?? new Dictionary<string, double>(),
                    meta?.FirstUtc, meta?.LastUtc, meta?.Duplicates ?? 0, meta?.Conflicts ?? 0, parts.Count, pb));
            }
        }
        return new(root, true, total, Free(root), rows.Count, rows.Count(r => r.Status == "complete"), rows.Count(r => r.Status == "partial"),
            rows.Count(r => r.Status == "laufend"), rows.Sum(r => r.Count), rows.Sum(r => r.OpenParts), rows.Sum(r => r.OpenPartBytes),
            contracts, rows);
    }

    /// <summary>Spätester Zeitstempel in den noch nicht zusammengeführten Teil-Dateien eines Tages (liest nur das Dateiende).</summary>
    public static DateTime? LastInParts(string root, string contract, DateOnly day)
    {
        var dir = TickPaths.PartDir(root, contract, day);
        if (!Directory.Exists(dir)) return null;
        DateTime? best = null;
        foreach (var f in Directory.GetFiles(dir, "*.jsonl"))
            if (LastLine(f) is { } t && (best is null || t > best)) best = t;
        return best;
    }

    /// <summary>Frühester Zeitstempel in den Teil-Dateien eines Tages (liest je Datei nur den Anfang; Teile sind in sich zeitlich geordnet).</summary>
    public static DateTime? FirstInParts(string root, string contract, DateOnly day)
    {
        var dir = TickPaths.PartDir(root, contract, day);
        if (!Directory.Exists(dir)) return null;
        DateTime? best = null;
        foreach (var f in Directory.GetFiles(dir, "*.jsonl"))
            if (FirstLine(f) is { } t && (best is null || t < best)) best = t;
        return best;
    }

    private static DateTime? FirstLine(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            for (int i = 0; i < 20 && sr.ReadLine() is { } line; i++)
                if (TickLine.TryParse(line, out var t)) return t.TimeUtc;
        }
        catch (IOException) { }
        return null;
    }

    /// <summary>Welche Zeitbereiche der letzten Tage fehlen noch? Pro Handelstag: kein Bestand → ganzer Tag (bis jetzt);
    /// sonst die Lücken der Tagesdatei (offener Tag ohne Tagesdatei: fehlender Anfang vor dem ersten Teil-Trade)
    /// plus das Stück nach dem letzten gespeicherten Trade. Alles vor <paramref name="earliestUtc"/>
    /// (maximale Historientiefe des Datenfeeds) wird abgeschnitten. Bereiche werden in Stücke von <paramref name="chunk"/> zerlegt.</summary>
    /// <summary>
    /// Live-Lücke: Zwischen zwei aufeinanderfolgenden Live-Trades lag mehr als <paramref name="thresholdSeconds"/> Börsenzeit (Feed-Ausfall,
    /// Verbindungsabbruch). Ergebnis = die Teile der Lücke, die innerhalb von Handelstagen liegen (tägliche Pause und Wochenende fallen weg),
    /// je Teil nur, wenn er selbst länger als die Schwelle ist. Diese Bereiche lädt der Recorder sofort aus der ATAS-Historie nach.
    /// </summary>
    public static List<BackfillRange> LiveGap(DateTime prevUtc, DateTime tickUtc, CmeCalendar cal, double thresholdSeconds = 120)
    {
        var list = new List<BackfillRange>();
        if (thresholdSeconds <= 0 || (tickUtc - prevUtc).TotalSeconds <= thresholdSeconds) return list;
        foreach (var day in CmeCalendar.Days(cal.TradingDay(prevUtc), cal.TradingDay(tickUtc)))
        {
            var (start, end) = cal.Bounds(day);
            var a = prevUtc > start ? prevUtc : start;
            var b = tickUtc < end ? tickUtc : end;
            if ((b - a).TotalSeconds > thresholdSeconds) list.Add(new BackfillRange(day, a, b, "Live-Lücke"));
        }
        return list;
    }

    public static List<BackfillRange> PlanBackfill(string root, string contract, CmeCalendar cal, DateTime nowUtc, int days,
        DateTime earliestUtc, TimeSpan chunk, double toleranceSeconds = 120)
    {
        var today = cal.TradingDay(nowUtc);
        var from = today;
        for (int n = 1; n < days;)
        {
            from = from.AddDays(-1);
            if (from.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) n++;
        }
        var plan = new List<BackfillRange>();
        foreach (var day in CmeCalendar.Days(from, today))
        {
            var (start, end) = cal.Bounds(day);
            var stop = nowUtc < end ? nowUtc : end;
            if (stop <= start) continue;
            var meta = TickDayMerger.ReadMeta(TickPaths.MetaFile(root, contract, day));
            var partsLast = LastInParts(root, contract, day);
            var wanted = new List<(DateTime, DateTime, string)>();
            if (meta is null && partsLast is null) wanted.Add((start, stop, "kein Bestand"));
            else
            {
                if (meta is not null)
                    foreach (var g in meta.Gaps.Where(g => g.Where is "innen" or "Anfang"))
                        wanted.Add((g.FromUtc, g.ToUtc, "Lücke " + g.Where));
                else if (FirstInParts(root, contract, day) is { } first && (first - start).TotalSeconds > toleranceSeconds)
                    wanted.Add((start, first, "Lücke Anfang (offener Tag)"));   // 1.3.3: Tag noch nicht zusammengeführt, Anfang fehlt
                var lastKnown = Max(meta?.LastUtc, partsLast) ?? start;
                if ((stop - lastKnown).TotalSeconds > toleranceSeconds) wanted.Add((lastKnown, stop, "nach letztem Trade"));
            }
            foreach (var (a0, b, why) in wanted)
            {
                var a = a0 < earliestUtc ? earliestUtc : a0;
                for (var s = a; s < b; s += chunk)
                {
                    var e = s + chunk < b ? s + chunk : b;
                    if (e > s) plan.Add(new BackfillRange(day, s, e, why));
                }
            }
        }
        return plan;
    }

    private static DateTime? Max(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : (a > b ? a : b);

    private static DateTime? LastLine(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long len = fs.Length, take = Math.Min(len, 4096);
            if (take == 0) return null;
            fs.Seek(len - take, SeekOrigin.Begin);
            var buf = new byte[take];
            fs.ReadExactly(buf);
            var lines = Encoding.UTF8.GetString(buf).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            for (int i = lines.Length - 1; i >= 0; i--)
                if (TickLine.TryParse(lines[i], out var t)) return t.TimeUtc;
        }
        catch (IOException) { }
        return null;
    }

    private static long? Free(string root)
    {
        try
        {
            var full = Path.GetFullPath(root);
            var drive = Path.GetPathRoot(full);
            return string.IsNullOrEmpty(drive) ? null : new DriveInfo(drive).AvailableFreeSpace;
        }
        catch (Exception) { return null; }
    }
}
