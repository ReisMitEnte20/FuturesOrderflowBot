using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TradingBot.TickStore;

public sealed record TickGap(DateTime FromUtc, DateTime ToUtc, double Seconds, string Where, string Segment);
public sealed record TickSourceCount(string Name, long Lines);

/// <summary>Ergebnis eines zusammengeführten Handelstages. Status: complete (Anfang+Ende abgedeckt, keine Lücke), partial, laufend
/// (Tag noch nicht vorbei), leer. Duplicates = in mehreren Quellen identisch vorhandene Trades (nur einmal gespeichert).
/// Conflicts = Zeitstempel, an denen mehrere Quellen Trades hatten, aber keiner übereinstimmte (Hinweis auf abweichende Zeitstempel).</summary>
public sealed record TickDayMeta(
    string Contract, string Day, string Status, long Count, DateTime? FirstUtc, DateTime? LastUtc, DateTime StartUtc, DateTime EndUtc,
    long Duplicates, long Conflicts, long BrokenLines, long Unsorted, decimal BuyQty, decimal SellQty, decimal UnknownQty,
    IReadOnlyList<TickGap> Gaps, IReadOnlyDictionary<string, double> CoveragePct, IReadOnlyList<TickSourceCount> Sources,
    long Bytes, string Sha256, DateTime MergedUtc);

public sealed record MergeOptions(double GapSeconds = 60, double EdgeToleranceSeconds = 120, bool DeleteParts = true);

/// <summary>Führt alle Quellen eines Handelstages (vorhandene Tagesdatei + Teil-Dateien) gestreamt zusammen (k-Wege-Merge nach Zeit).
/// Duplikate: je Zeitstempel zählt jede Quelle ihre (Preis, Menge, Aggressor)-Kombinationen; gespeichert wird je Kombination das Maximum
/// über die Quellen – so verschwinden doppelt aufgezeichnete Trades, echte gleiche Trades innerhalb einer Quelle bleiben erhalten.
/// Schreibt erst in eine Temp-Datei, prüft sie durch Neulesen und ersetzt dann atomar. Teil-Dateien werden erst danach gelöscht.</summary>
public static class TickDayMerger
{
    /// <summary>
    /// true, solange noch jemand die Datei geöffnet hat (z. B. der Live-Schreiber des Recorders). Der Schreiber öffnet mit FileShare.Delete –
    /// File.Delete gelänge daher trotzdem, und unter Windows mit POSIX-Löschsemantik verschwände der Name sofort: alle weiteren Live-Ticks
    /// landeten in einer gelöschten Datei (beobachtet 22.12.2026 nach dem Nachladen beim ATAS-Start). Exklusives Öffnen scheitert, solange ein
    /// anderer Handle offen ist – dann wird nicht gelöscht; der nächste Merge entfernt die Duplikate.
    /// </summary>
    public static bool InUse(string path)
    {
        try { using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None); return false; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    public static TickDayMeta Merge(string root, string contract, DateOnly day, CmeCalendar cal, DateTime nowUtc, MergeOptions? opt = null)
    {
        opt ??= new MergeOptions();
        var dayFile = TickPaths.DayFile(root, contract, day);
        var partDir = TickPaths.PartDir(root, contract, day);
        var parts = Directory.Exists(partDir) ? Directory.GetFiles(partDir, "*.jsonl").OrderBy(f => f, StringComparer.Ordinal).ToList() : new List<string>();
        var inputs = new List<string>();
        if (File.Exists(dayFile)) inputs.Add(dayFile);
        inputs.AddRange(parts);

        var (start, end) = cal.Bounds(day);
        var srcCounts = new long[inputs.Count];
        long broken = 0, unsorted = 0, dups = 0, conflicts = 0, count = 0;
        decimal buy = 0, sell = 0, unk = 0;
        DateTime? first = null, last = null;
        var gaps = new List<TickGap>();
        int minutes = (int)Math.Ceiling((end - start).TotalMinutes);
        var minuteHit = new bool[Math.Max(minutes, 1)];

        var tmp = dayFile + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(dayFile)!);
        var readers = inputs.Select((f, i) => new Source(f, i, () => broken++, () => unsorted++, () => srcCounts[i]++)).ToList();
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var gz = new GZipStream(fs, CompressionLevel.Optimal))
            using (var w = new StreamWriter(gz, new UTF8Encoding(false)))
            {
                var active = readers.Where(r => r.HasCurrent).ToList();
                var batch = new List<List<Tick>>();
                while (active.Count > 0)
                {
                    var t0 = active.Min(r => r.Current.TimeUtc);
                    batch.Clear();
                    foreach (var r in active.Where(r => r.Current.TimeUtc == t0)) batch.Add(r.TakeAt(t0));
                    active.RemoveAll(r => !r.HasCurrent);
                    var (merged, d, c) = Combine(batch);
                    dups += d; conflicts += c;
                    foreach (var t in merged)
                    {
                        w.Write(TickLine.Format(t)); w.Write('\n');
                        count++;
                        if (t.Side == Aggressor.Buy) buy += t.Qty; else if (t.Side == Aggressor.Sell) sell += t.Qty; else unk += t.Qty;
                        if (last is { } lt && (t.TimeUtc - lt).TotalSeconds > opt.GapSeconds)
                            gaps.Add(Gap(lt, t.TimeUtc, "innen", cal));
                        first ??= t.TimeUtc;
                        last = t.TimeUtc;
                        int m = (int)Math.Floor((t.TimeUtc - start).TotalMinutes);
                        if (m >= 0 && m < minuteHit.Length) minuteHit[m] = true;
                    }
                }
            }
        }
        finally { foreach (var r in readers) r.Dispose(); }

        // Prüfen: Temp-Datei neu lesen, Anzahl muss stimmen.
        long reread = 0;
        foreach (var _ in ReadDay(tmp)) reread++;
        if (reread != count) { File.Delete(tmp); throw new IOException($"Prüfung fehlgeschlagen: {reread} statt {count} Zeilen in {tmp}"); }

        bool over = nowUtc >= end;
        if (first is { } f0 && (f0 - start).TotalSeconds > opt.EdgeToleranceSeconds) gaps.Insert(0, Gap(start, f0, "Anfang", cal));
        if (over && last is { } l0 && (end - l0).TotalSeconds > opt.EdgeToleranceSeconds) gaps.Add(Gap(l0, end, "Ende", cal));
        if (!over && last is { } l1 && (Math.Min(nowUtc.Ticks, end.Ticks) - l1.Ticks) / (double)TimeSpan.TicksPerSecond > opt.EdgeToleranceSeconds)
            gaps.Add(Gap(l1, new DateTime(Math.Min(nowUtc.Ticks, end.Ticks), DateTimeKind.Utc), "bis jetzt", cal));

        string status = count == 0 ? "leer" : !over ? "laufend" : gaps.Count == 0 ? "complete" : "partial";

        File.Move(tmp, dayFile, overwrite: true);
        var info = new FileInfo(dayFile);
        string sha;
        using (var s = File.OpenRead(dayFile)) sha = Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();

        var coverage = Coverage(minuteHit, start, cal);
        var sources = inputs.Select((p, i) => new TickSourceCount(i == 0 && p == dayFile ? "tagesdatei" : Path.GetFileName(p), srcCounts[i])).ToList();
        var meta = new TickDayMeta(TickPaths.Safe(contract), TickPaths.Key(day), status, count, first, last, start, end, dups, conflicts, broken,
            unsorted, buy, sell, unk, gaps, coverage, sources, info.Length, sha, DateTime.UtcNow);
        WriteMeta(TickPaths.MetaFile(root, contract, day), meta);

        if (opt.DeleteParts)
            foreach (var p in parts)
                try { if (!InUse(p)) File.Delete(p); } catch (IOException) { /* noch geöffnet (Live-Schreiber) – bleibt, nächster Merge entfernt Duplikate */ }
                catch (UnauthorizedAccessException) { }
        if (Directory.Exists(partDir) && !Directory.EnumerateFileSystemEntries(partDir).Any())
            try { Directory.Delete(partDir); } catch (IOException) { }
        return meta;
    }

    /// <summary>Kombiniert die Trades mehrerer Quellen am selben Zeitstempel. Basis = Quelle mit den meisten Trades (deren Reihenfolge bleibt);
    /// aus den anderen kommt nur hinzu, was über die Anzahl gleicher (Preis, Menge, Aggressor) in der Basis hinausgeht.</summary>
    public static (List<Tick> Merged, long Duplicates, long Conflicts) Combine(IReadOnlyList<List<Tick>> perSource)
    {
        if (perSource.Count == 1) return (perSource[0], 0, 0);
        var order = perSource.OrderByDescending(l => l.Count).ToList();
        var result = new List<Tick>(order[0]);
        var have = new Dictionary<(decimal, decimal, Aggressor), int>();
        foreach (var t in result) have[(t.Price, t.Qty, t.Side)] = have.GetValueOrDefault((t.Price, t.Qty, t.Side)) + 1;
        long dups = 0, conflicts = 0;
        foreach (var other in order.Skip(1))
        {
            var seen = new Dictionary<(decimal, decimal, Aggressor), int>();
            long matched = 0;
            foreach (var t in other)
            {
                var k = (t.Price, t.Qty, t.Side);
                int n = seen[k] = seen.GetValueOrDefault(k) + 1;
                if (n <= have.GetValueOrDefault(k)) { dups++; matched++; continue; }
                result.Add(t);
                have[k] = have.GetValueOrDefault(k) + 1;
            }
            if (matched == 0 && other.Count > 0) conflicts++;
        }
        return (result, dups, conflicts);
    }

    public static IEnumerable<Tick> ReadDay(string path) => ReadLines(path, null);

    internal static IEnumerable<Tick> ReadLines(string path, Action? onBroken)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Stream s = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".gz.tmp", StringComparison.OrdinalIgnoreCase)
            ? new GZipStream(fs, CompressionMode.Decompress) : fs;
        using var r = new StreamReader(s, Encoding.UTF8);
        string? line;
        while ((line = r.ReadLine()) is not null)
        {
            if (line.Length == 0) continue;
            if (TickLine.TryParse(line, out var t)) yield return t; else onBroken?.Invoke();
        }
    }

    public static TickDayMeta? ReadMeta(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<TickDayMeta>(File.ReadAllText(path)) : null; }
        catch (JsonException) { return null; }
    }

    private static void WriteMeta(string path, TickDayMeta meta)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, path, overwrite: true);
    }

    private static TickGap Gap(DateTime a, DateTime b, string where, CmeCalendar cal) =>
        new(a, b, Math.Round((b - a).TotalSeconds, 1), where, cal.Segment(a + TimeSpan.FromTicks((b - a).Ticks / 2)));

    private static Dictionary<string, double> Coverage(bool[] hit, DateTime start, CmeCalendar cal)
    {
        var total = CmeCalendar.Segments.ToDictionary(s => s, _ => 0);
        var covered = CmeCalendar.Segments.ToDictionary(s => s, _ => 0);
        for (int m = 0; m < hit.Length; m++)
        {
            var seg = cal.Segment(start.AddMinutes(m));
            if (!total.ContainsKey(seg)) continue;
            total[seg]++;
            if (hit[m]) covered[seg]++;
        }
        return CmeCalendar.Segments.ToDictionary(s => s, s => total[s] == 0 ? 0 : Math.Round(100.0 * covered[s] / total[s], 1));
    }

    /// <summary>Sortierter Lesestrom einer Quelle; rückwärts springende Zeilen werden gezählt und übersprungen.</summary>
    private sealed class Source : IDisposable
    {
        private readonly IEnumerator<Tick> _e;
        private readonly Action _unsorted, _line;
        private DateTime _last = DateTime.MinValue;
        public bool HasCurrent { get; private set; }
        public Tick Current { get; private set; }

        public Source(string path, int index, Action broken, Action unsorted, Action line)
        {
            _e = ReadLines(path, broken).GetEnumerator(); _unsorted = unsorted; _line = line;
            Advance();
        }

        private void Advance()
        {
            while (_e.MoveNext())
            {
                _line();
                var t = _e.Current;
                if (t.TimeUtc < _last) { _unsorted(); continue; }
                _last = t.TimeUtc; Current = t; HasCurrent = true;
                return;
            }
            HasCurrent = false;
        }

        public List<Tick> TakeAt(DateTime t0)
        {
            var list = new List<Tick>();
            while (HasCurrent && Current.TimeUtc == t0) { list.Add(Current); Advance(); }
            return list;
        }

        public void Dispose() => _e.Dispose();
    }
}
