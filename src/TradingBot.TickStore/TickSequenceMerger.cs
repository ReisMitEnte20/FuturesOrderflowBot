namespace TradingBot.TickStore;

// Reiner, streamender Zusammenführer mehrerer zeitlich geordneter Trade-Ströme (je Aufnahmedatei einer).
// Schreibt nichts, löscht nichts, kennt kein Dateiformat: die Quellen liefern MergeRecord-Folgen (Leser: TickPartsReader, BridgeCaptureFiles).
// Regeln (docs/FORWARD_INGEST_V2.md):
//  - Ordnung: k-Wege-Merge nach Marktzeit; Trades mit gleichem Zeitstempel aus mehreren Quellen werden gemeinsam entschieden.
//  - Duplikate: gleiche Domäne (z. B. Bridge-sessionId) + Sequenznummer → genau derselbe Datensatz. Sonst multiset-genau nach Inhalt
//    (Preis, Menge, Aggressor) am selben Zeitstempel: aus einer weiteren Quelle zählt nur, was über die Anzahl gleicher Trades in der
//    Basis hinausgeht – legitime gleiche Trades innerhalb einer Datei bleiben erhalten.
//  - Unsortiert: eine Zeile, deren Marktzeit vor der vorherigen derselben Quelle liegt, wird gezählt und übersprungen (wie v1).
//  - Unlesbar/abgeschnitten: gezählt; ist die letzte Zeile einer Quelle unlesbar, gilt sie als abgeschnittene letzte Zeile.
//  - Lücke: mehr als GapSeconds ohne Trade im zusammengeführten Strom (von keiner Datei abgedeckt); im Fenster zusätzlich
//    Anfang (erster Trade > Start + EdgeSeconds) und Ende (letzter Trade < Ende − EdgeSeconds) – dieselbe Grenze wie v1 (FwdCoverage).

public enum MergeRecordKind { Trade = 0, Broken = 1, Skipped = 2 }

/// <summary>Ein Datensatz einer Quelle. <see cref="Seq"/> = Sequenznummer innerhalb der Domäne der Quelle (falls das Format eine hat).
/// Broken = unlesbare/abgeschnittene Zeile; Skipped = bewusst nicht verwendet (z. B. nicht live), wird nur gezählt.</summary>
public readonly record struct MergeRecord(MergeRecordKind Kind, Tick Tick, long? Seq)
{
    public static MergeRecord Trade(in Tick t, long? seq = null) => new(MergeRecordKind.Trade, t, seq);
    public static MergeRecord Broken => new(MergeRecordKind.Broken, default, null);
    public static MergeRecord Skipped => new(MergeRecordKind.Skipped, default, null);
}

/// <summary>Eine Quelle (z. B. eine Datei). <paramref name="Domain"/>: Kennung, innerhalb der Sequenznummern eindeutig sind (Bridge-sessionId);
/// null = keine Sequenznummern, Duplikate nur nach Inhalt. <paramref name="Open"/> wird genau einmal aufgerufen und gestreamt.</summary>
public sealed record MergeSource(string Name, Func<IEnumerable<MergeRecord>> Open, string? Domain = null);

/// <summary>Fenster [FromUtc, ToUtc) und Grenzen. Ohne Fenster: ganzer Strom, nur innere Lücken.</summary>
public sealed record SequenceMergeOptions(DateTime? FromUtc = null, DateTime? ToUtc = null, double GapSeconds = 60, double EdgeSeconds = 60);

/// <summary>Zeitraum ohne Trade. Where: Anfang | innen | Ende | leer.</summary>
public sealed record MergeGap(DateTime FromUtc, DateTime ToUtc, double Seconds, string Where);
/// <summary>Übergang zwischen zwei Dateien ohne Überschneidung (z. B. Neustart). AboveGap = länger als die Lückengrenze.</summary>
public sealed record MergeSeam(string Before, string After, DateTime LastBeforeUtc, DateTime FirstAfterUtc, double Seconds, bool AboveGap);
/// <summary>Zeitbereich, den zwei Dateien gemeinsam abdecken (erster bis letzter Trade im Fenster).</summary>
public sealed record MergeOverlap(string A, string B, DateTime FromUtc, DateTime ToUtc, double Seconds);
public sealed record MergeSourceReport(string Name, string? Domain, long Records, long InWindow, long Kept, long DuplicatesRemoved, long Unsorted, long Broken,
    bool TruncatedTail, long Skipped, long BeforeWindow, bool StoppedAtWindowEnd, DateTime? FirstUtc, DateTime? LastUtc);
/// <summary>Prüfbericht. Complete = mindestens ein Trade und keine Lücke (im Fenster einschließlich Anfang/Ende).
/// Conflicts = Zeitstempel, an denen mehrere Quellen Trades hatten, aber keiner übereinstimmte (Duplikaterkennung dort unsicher).</summary>
public sealed record MergeReport(DateTime? FromUtc, DateTime? ToUtc, long Count, DateTime? FirstUtc, DateTime? LastUtc,
    long DuplicatesRemoved, long DuplicatesBySeq, long DuplicatesByContent, long Conflicts, long Unsorted, long Broken, long Skipped,
    IReadOnlyList<MergeGap> Gaps, IReadOnlyList<MergeSeam> Seams, IReadOnlyList<MergeOverlap> Overlaps, IReadOnlyList<MergeSourceReport> Sources,
    int MinutesWithTrades, int MinutesExpected, double CoveragePct, bool Complete, string Verdict);

/// <summary>Führt Quellen streamend zusammen. Verwendung: <c>foreach (var t in m.Run()) …; var r = m.Report;</c> (Bericht erst nach vollständigem Durchlauf).</summary>
public sealed class TickSequenceMerger
{
    private readonly IReadOnlyList<MergeSource> _sources;
    private readonly SequenceMergeOptions _opt;
    private bool _started;

    /// <summary>Jeder Trade einer Quelle im Fenster, vor der Duplikatentfernung (Quellindex, Trade) – z. B. für einen Einzeldatei-Abgleich.</summary>
    public Action<int, Tick>? OnSourceTick { get; init; }
    public MergeReport? Report { get; private set; }

    public TickSequenceMerger(IReadOnlyList<MergeSource> sources, SequenceMergeOptions? options = null)
    {
        _sources = sources;
        _opt = options ?? new SequenceMergeOptions();
        if (_opt.FromUtc is { } f && _opt.ToUtc is { } t && t < f) throw new ArgumentException("Fensterende vor Fensterbeginn");
    }

    /// <summary>Nur den Bericht erzeugen (Strom wird verworfen bzw. an <paramref name="onTick"/> gereicht).</summary>
    public static MergeReport Analyze(IReadOnlyList<MergeSource> sources, SequenceMergeOptions? options = null, Action<Tick>? onTick = null,
        Action<int, Tick>? onSourceTick = null)
    {
        var m = new TickSequenceMerger(sources, options) { OnSourceTick = onSourceTick };
        foreach (var t in m.Run()) onTick?.Invoke(t);
        return m.Report!;
    }

    public IEnumerable<Tick> Run()
    {
        if (_started) throw new InvalidOperationException("Ein Merger wird genau einmal durchlaufen.");
        _started = true;
        var cursors = new List<Cursor>(_sources.Count);
        long count = 0, dupSeq = 0, dupContent = 0, conflicts = 0;
        DateTime? first = null, last = null;
        var gaps = new List<MergeGap>();
        var minutes = new HashSet<long>();
        try
        {
            for (int i = 0; i < _sources.Count; i++) cursors.Add(new Cursor(_sources[i], i, _opt, OnSourceTick));
            var active = cursors.Where(c => c.HasCurrent).ToList();
            var batch = new List<(Cursor C, List<(Tick T, long? Seq)> Items)>();
            while (active.Count > 0)
            {
                var t0 = active[0].Current.TimeUtc;
                for (int i = 1; i < active.Count; i++) if (active[i].Current.TimeUtc < t0) t0 = active[i].Current.TimeUtc;
                batch.Clear();
                foreach (var c in active) if (c.Current.TimeUtc == t0) batch.Add((c, c.TakeAt(t0)));
                active.RemoveAll(c => !c.HasCurrent);
                var merged = Combine(batch, ref dupSeq, ref dupContent, ref conflicts);
                foreach (var t in merged)
                {
                    if (last is { } lt && (t.TimeUtc - lt).TotalSeconds > _opt.GapSeconds) gaps.Add(Gap(lt, t.TimeUtc, "innen"));
                    first ??= t.TimeUtc;
                    last = t.TimeUtc;
                    minutes.Add(t.TimeUtc.Ticks / TimeSpan.TicksPerMinute);
                    count++;
                    yield return t;
                }
            }
        }
        finally { foreach (var c in cursors) c.Dispose(); }

        // Ränder im Fenster (gleiche Regel wie v1: erster Trade ≤ Start + 60 s, letzter ≥ Ende − 60 s).
        if (_opt.FromUtc is { } from && _opt.ToUtc is { } to)
        {
            if (count == 0) gaps.Add(Gap(from, to, "leer"));
            else
            {
                if ((first!.Value - from).TotalSeconds > _opt.EdgeSeconds) gaps.Insert(0, Gap(from, first.Value, "Anfang"));
                if ((to - last!.Value).TotalSeconds > _opt.EdgeSeconds) gaps.Add(Gap(last.Value, to, "Ende"));
            }
        }

        var srcReports = cursors.Select(c => c.ToReport()).ToList();
        var (seams, overlaps) = SeamsAndOverlaps(srcReports, _opt.GapSeconds);
        int expected = _opt.FromUtc is { } a && _opt.ToUtc is { } b ? (int)(b - a).TotalMinutes
            : first is { } f0 && last is { } l0 ? (int)(l0.Ticks / TimeSpan.TicksPerMinute - f0.Ticks / TimeSpan.TicksPerMinute) + 1 : 0;
        bool complete = count > 0 && gaps.Count == 0;
        string verdict = count == 0 ? "keine Trades"
            : complete ? (seams.Count > 0 ? $"lückenlos über {srcReports.Count(s => s.Kept > 0 || s.DuplicatesRemoved > 0)} Dateien ({seams.Count} Übergang/Übergänge ≤ {_opt.GapSeconds:0} s)" : "lückenlos")
            : Describe(gaps[0]) + (gaps.Count > 1 ? $" (+{gaps.Count - 1} weitere)" : "");
        Report = new MergeReport(_opt.FromUtc, _opt.ToUtc, count, first, last, dupSeq + dupContent, dupSeq, dupContent, conflicts,
            srcReports.Sum(s => s.Unsorted), srcReports.Sum(s => s.Broken), srcReports.Sum(s => s.Skipped), gaps, seams, overlaps, srcReports,
            minutes.Count, expected, expected > 0 ? Math.Round(100.0 * Math.Min(minutes.Count, expected) / expected, 1) : 0, complete, verdict);
    }

    private static string Describe(MergeGap g) => g.Where switch
    {
        "Anfang" => $"erst ab {g.ToUtc:HH:mm:ss} UTC (Beginn {g.FromUtc:HH:mm} UTC)",
        "Ende" => $"nur bis {g.FromUtc:HH:mm:ss} UTC (Ende {g.ToUtc:HH:mm} UTC)",
        "leer" => "keine Trades im Fenster",
        _ => $"Lücke {g.FromUtc:HH:mm:ss}–{g.ToUtc:HH:mm:ss} UTC ({g.Seconds:0.0} s)",
    };

    private static MergeGap Gap(DateTime a, DateTime b, string where) => new(a, b, Math.Round((b - a).TotalSeconds, 3), where);

    /// <summary>Trades mehrerer Quellen am selben Zeitstempel. Basis = Quelle mit den meisten Trades (bei Gleichstand die frühere), deren Reihenfolge bleibt.
    /// Je weiterer Quelle darf jeder Basis-/bereits übernommene Trade höchstens einmal als Duplikat dienen.</summary>
    internal static List<Tick> Combine(List<(Cursor C, List<(Tick T, long? Seq)> Items)> batch, ref long dupSeq, ref long dupContent, ref long conflicts)
    {
        if (batch.Count == 1)
        {
            var only = batch[0];
            var l = new List<Tick>(only.Items.Count);
            foreach (var x in only.Items) l.Add(x.T);
            only.C.Kept += l.Count;
            return l;
        }
        var order = batch.OrderByDescending(b => b.Items.Count).ThenBy(b => b.C.Index).ToList();
        var res = new List<(Tick T, long? Seq, string? Domain)>();
        foreach (var x in order[0].Items) res.Add((x.T, x.Seq, order[0].C.Domain));
        order[0].C.Kept += order[0].Items.Count;
        foreach (var (c, items) in order.Skip(1))
        {
            var used = new bool[res.Count + items.Count];
            int baseCount = res.Count;
            long matched = 0;
            foreach (var x in items)
            {
                int hit = -1; bool bySeq = false;
                bool seqDomain = c.Domain is not null && x.Seq is not null && res.Take(baseCount).Any(r => r.Domain == c.Domain && r.Seq is not null);
                if (seqDomain)
                {
                    bySeq = true;
                    for (int i = 0; i < baseCount; i++)
                        if (!used[i] && res[i].Domain == c.Domain && res[i].Seq == x.Seq) { hit = i; break; }
                }
                else
                {
                    for (int i = 0; i < baseCount; i++)
                    {
                        var r = res[i];
                        if (used[i] || (c.Domain is not null && r.Domain == c.Domain)) continue;   // gleiche Domäne ohne Sequenz: nie gegenseitig
                        if (r.T.Price == x.T.Price && r.T.Qty == x.T.Qty && r.T.Side == x.T.Side) { hit = i; break; }
                    }
                }
                if (hit >= 0)
                {
                    used[hit] = true; matched++; c.Duplicates++;
                    if (bySeq) dupSeq++; else dupContent++;
                    continue;
                }
                res.Add((x.T, x.Seq, c.Domain));
                c.Kept++;
            }
            if (matched == 0 && items.Count > 0) conflicts++;
        }
        return res.Select(r => r.T).ToList();
    }

    private static (List<MergeSeam> Seams, List<MergeOverlap> Overlaps) SeamsAndOverlaps(List<MergeSourceReport> src, double gapSeconds)
    {
        var withData = src.Where(s => s.FirstUtc is not null).OrderBy(s => s.FirstUtc).ThenBy(s => s.Name, StringComparer.Ordinal).ToList();
        var overlaps = new List<MergeOverlap>();
        for (int i = 0; i < withData.Count; i++)
            for (int j = i + 1; j < withData.Count; j++)
            {
                var a = withData[i]; var b = withData[j];
                var f = a.FirstUtc > b.FirstUtc ? a.FirstUtc!.Value : b.FirstUtc!.Value;
                var t = a.LastUtc < b.LastUtc ? a.LastUtc!.Value : b.LastUtc!.Value;
                if (f <= t) overlaps.Add(new MergeOverlap(a.Name, b.Name, f, t, Math.Round((t - f).TotalSeconds, 3)));
            }
        var seams = new List<MergeSeam>();
        if (withData.Count > 0)
        {
            var curEnd = withData[0].LastUtc!.Value; var curName = withData[0].Name;
            foreach (var s in withData.Skip(1))
            {
                if (s.FirstUtc!.Value > curEnd)
                {
                    double sec = Math.Round((s.FirstUtc.Value - curEnd).TotalSeconds, 3);
                    seams.Add(new MergeSeam(curName, s.Name, curEnd, s.FirstUtc.Value, sec, sec > gapSeconds));
                }
                if (s.LastUtc!.Value > curEnd) { curEnd = s.LastUtc.Value; curName = s.Name; }
            }
        }
        return (seams, overlaps);
    }

    /// <summary>Lesezeiger einer Quelle: Fensterfilter, Sortierprüfung, Zählung. Reihenfolge der Prüfungen wie v1 (LoadTicks).</summary>
    internal sealed class Cursor : IDisposable
    {
        private readonly MergeSource _src;
        private readonly SequenceMergeOptions _opt;
        private readonly Action<int, Tick>? _onTick;
        private IEnumerator<MergeRecord>? _e;
        private DateTime _lastT = DateTime.MinValue;
        private bool _lastBroken, _truncated, _stopped;
        private long _records, _inWindow, _unsorted, _broken, _skipped, _before;
        private DateTime? _first, _last;
        private long? _seq;

        public int Index { get; }
        public string? Domain => _src.Domain;
        public long Kept { get; set; }
        public long Duplicates { get; set; }
        public bool HasCurrent { get; private set; }
        public Tick Current { get; private set; }

        public Cursor(MergeSource src, int index, SequenceMergeOptions opt, Action<int, Tick>? onTick)
        {
            _src = src; Index = index; _opt = opt; _onTick = onTick;
            _e = src.Open().GetEnumerator();
            Advance();
        }

        private void Advance()
        {
            while (_e is not null && _e.MoveNext())
            {
                var r = _e.Current;
                _records++;
                if (r.Kind == MergeRecordKind.Broken) { _broken++; _lastBroken = true; continue; }
                if (r.Kind == MergeRecordKind.Skipped) { _skipped++; continue; }
                _lastBroken = false;
                var t = r.Tick.TimeUtc;
                if (_opt.FromUtc is { } f && t < f) { _before++; continue; }
                if (_opt.ToUtc is { } to && t >= to) { _stopped = true; Close(); break; }
                if (t < _lastT) { _unsorted++; continue; }
                _lastT = t;
                _inWindow++;
                _first ??= t; _last = t;
                _onTick?.Invoke(Index, r.Tick);
                Current = r.Tick; _seq = r.Seq; HasCurrent = true;
                return;
            }
            if (_e is not null) { _truncated = _lastBroken; Close(); }
            HasCurrent = false;
        }

        public List<(Tick T, long? Seq)> TakeAt(DateTime t0)
        {
            var list = new List<(Tick, long?)>();
            while (HasCurrent && Current.TimeUtc == t0) { list.Add((Current, _seq)); Advance(); }
            return list;
        }

        private void Close() { _e?.Dispose(); _e = null; }
        public void Dispose() => Close();

        public MergeSourceReport ToReport() => new(_src.Name, _src.Domain, _records, _inWindow, Kept, Duplicates, _unsorted, _broken, _truncated, _skipped, _before,
            _stopped, _first, _last);
    }
}

/// <summary>Teil-Dateien des Tick-Recorders (<c>&lt;root&gt;/&lt;kontrakt&gt;/parts/&lt;tag&gt;/*.jsonl</c>) überlappungsfest lesen.
/// Nur lesend (FileShare.ReadWrite|Delete): eine gerade beschriebene Datei darf weiterwachsen; ihre unvollständige letzte Zeile erscheint
/// als abgeschnittene letzte Zeile und wird nicht verwendet. Zusammenführen/Löschen der Teile bleibt Sache von <see cref="TickDayMerger"/>.</summary>
public static class TickPartsReader
{
    /// <summary>Quellen eines Teil-Ordners, ordinal nach Dateiname (Startzeit im Namen). Fehlt der Ordner: keine Quellen.</summary>
    public static IReadOnlyList<MergeSource> Sources(string partDir) =>
        Directory.Exists(partDir)
            ? Directory.GetFiles(partDir, "*.jsonl").OrderBy(f => f, StringComparer.Ordinal).Select(f => new MergeSource(Path.GetFileName(f), () => ReadPart(f))).ToList()
            : new List<MergeSource>();

    public static TickSequenceMerger ReadMerged(string partDir, SequenceMergeOptions? options = null) => new(Sources(partDir), options);

    public static TickSequenceMerger ReadMerged(string root, string contract, DateOnly day, SequenceMergeOptions? options = null) =>
        ReadMerged(TickPaths.PartDir(root, contract, day), options);

    /// <summary>Eine Teil-Datei streamend: lesbare Zeilen als Trade, unlesbare (auch abgeschnittene) als Broken, Leerzeilen übersprungen.</summary>
    public static IEnumerable<MergeRecord> ReadPart(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        using var r = new StreamReader(fs, System.Text.Encoding.UTF8);
        while (r.ReadLine() is { } line)
        {
            if (line.Length == 0) continue;
            yield return TickLine.TryParse(line, out var t) ? MergeRecord.Trade(t) : MergeRecord.Broken;
        }
    }
}
