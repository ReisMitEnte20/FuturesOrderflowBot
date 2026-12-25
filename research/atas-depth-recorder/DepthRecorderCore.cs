using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace FobDepth
{
    /// <summary>Eine Orderbuch-Änderung, wie ATAS sie meldet (ohne ATAS-Typen). Menge 0 = Ebene entfernt.</summary>
    public readonly record struct DepthInput(bool IsAsk, decimal Price, decimal Volume, DateTime AtasTime);
    public readonly record struct TradeInput(TradeSide Side, decimal Price, decimal Volume, DateTime AtasTime);
    public readonly record struct BboInput(bool IsAsk, decimal Price, decimal Volume, DateTime AtasTime);
    public readonly record struct BookLevel(decimal Price, decimal Volume);
    /// <summary>Vollständiges Buch aus ATAS (GetMarketDepthSnapshot). null statt eines Snapshots = ATAS lieferte nichts.</summary>
    public sealed record BookSnapshot(IReadOnlyList<BookLevel> Bids, IReadOnlyList<BookLevel> Asks, DateTime AtasTime);

    public sealed class DepthCoreOptions
    {
        public string Root { get; init; } = "";
        public string Contract { get; init; } = "unbekannt";
        public string Instrument { get; init; } = "";
        public string Exchange { get; init; } = "";
        public decimal TickSize { get; init; }
        /// <summary>live | replay | unknown (unbekannt wird wie Wiedergabe behandelt: nie „echt“).</summary>
        public string Mode { get; init; } = "unknown";
        public DateTime? PlaybackFromUtc { get; init; }
        public DateTime? PlaybackToUtc { get; init; }
        public string RecorderVersion { get; init; } = "";
        public bool HourlyFiles { get; init; } = true;
        public TimeSpan SnapshotInterval { get; init; } = TimeSpan.FromMinutes(5);
        public TimeSpan GapThreshold { get; init; } = TimeSpan.FromSeconds(30);
        public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(5);
        public TimeSpan QuietBeforeTimerWork { get; init; } = TimeSpan.FromSeconds(2);
        public TimeSpan IdleClose { get; init; } = TimeSpan.FromMinutes(10);
        public TimeSpan SnapshotRetry { get; init; } = TimeSpan.FromSeconds(10);
        public TimeSpan WriteErrorBackoff { get; init; } = TimeSpan.FromSeconds(10);
        public int QualityWarmupUpdates { get; init; } = 200;
        public TimeSpan QualityWarmupTime { get; init; } = TimeSpan.FromMinutes(2);
        public bool Compress { get; init; } = true;
        public bool RecordTrades { get; init; } = true;
        public bool RecordBbo { get; init; } = true;
        /// <summary>Handelstag für Ordner und Tageswechsel (im Indikator: CME-Kalender). Standard: UTC-Datum.</summary>
        public Func<DateTime, DateOnly>? TradingDay { get; init; }
        public string? Session { get; init; }
    }

    /// <summary>
    /// Aufnahme-Logik ohne ATAS: Dateiwechsel (stündlich oder je Handelstag), vollständige Snapshots (Start, nach Lücke/Wiederverbindung,
    /// alle N Minuten, an jedem Dateianfang), Lücken, Lebenszeichen, Qualität und Status. Alle Ereignisse laufen über EINE Uhr
    /// (lokale Empfangszeit UTC, nie rückwärts). Snapshots werden VOR den Änderungen eines Pakets geschrieben: L2-Änderungen sind
    /// absolute Mengen, daher stimmt das Buch beim Lesen, egal ob ATAS das Paket schon in den Snapshot übernommen hat.
    /// Erfindet nichts: Snapshot-Ebenen kommen nur aus ATAS, fehlt das Buch, steht im Datensatz „nicht verfügbar“.
    /// Threadsicher (eine Sperre); ATAS ruft aus verschiedenen Threads.
    /// </summary>
    public sealed class DepthRecorderCore : IDisposable
    {
        private readonly DepthCoreOptions _o;
        private readonly Func<BookSnapshot?> _snapshot;
        private readonly Func<DateTime> _utcNow;
        private readonly Func<DateTime>? _atasNow;
        private readonly Func<DateTime, DateOnly> _tradingDay;
        private readonly object _gate = new();
        private readonly Dictionary<long, long> _bids = new(), _asks = new();
        private readonly List<object> _closedFiles = new();
        private DepthFileWriter? _w;
        private (DateOnly Day, int Hour) _fileKey;
        private SnapshotReason? _snapPending;
        private GapReason? _gapPending;
        private long _gapSince, _gapDropped;
        private long _lastRecv, _startRecv, _lastHeartbeat, _backoffUntil;
        private long? _lastDepthRecv, _lastEventRecv, _lastSnapshotRecv, _lastSnapshotAttempt;
        private bool _started, _paused, _disposed, _mirrorValid;
        private int _fileSeq, _hbDepth, _hbTrades, _maxSnapBid, _maxSnapAsk, _lastMismatch = -1, _lastSnapBid, _lastSnapAsk;
        private long _nDepth, _nTrades, _nBbo, _nSnapshots, _nSnapshotFailed, _nGaps, _nHeartbeats, _nDropped, _nIgnored, _nInexact,
            _nClockBack, _nBeforeStart, _nNegative, _nFiles, _nWriteErrors, _nMismatchSnapshots, _nSnapshotsAttempted;
        private string? _lastError;
        private FileStats _f = new();

        private sealed class FileStats
        {
            public long First, Last, Depth, Trades, Bbo, Snapshots, Gaps, Heartbeats, MismatchSnapshots;
            public int MaxSnapBid, MaxSnapAsk;
        }

        public DepthRecorderCore(DepthCoreOptions options, Func<BookSnapshot?> snapshot, Func<DateTime>? utcNow = null, Func<DateTime>? atasNow = null)
        {
            _o = options;
            if (string.IsNullOrWhiteSpace(_o.Root)) throw new ArgumentException("Speicherordner fehlt", nameof(options));
            _snapshot = snapshot;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _atasNow = atasNow;
            _tradingDay = _o.TradingDay ?? (t => DateOnly.FromDateTime(t));
            Session = _o.Session ?? Guid.NewGuid().ToString("N")[..6];
        }

        public string Session { get; }
        public string? CurrentFile { get { lock (_gate) return _w?.PartPath; } }
        public string Quality { get { lock (_gate) return QualityAt(_lastRecv); } }
        public bool Real { get { lock (_gate) return IsReal(_lastRecv); } }

        /// <summary>Ab jetzt aufnehmen. Die erste Datei beginnt mit Lücke „Recorder-Start“ und einem vollständigen Snapshot.</summary>
        public void Start()
        {
            lock (_gate)
            {
                if (_started) return;
                _startRecv = Now();
                _started = true;
                _gapPending = GapReason.RecorderStart;
                _gapSince = 0;
                _snapPending = SnapshotReason.Start;
            }
        }

        public void OnDepth(IReadOnlyList<DepthInput> batch)
        {
            if (batch.Count == 0) return;
            lock (_gate)
            {
                if (_disposed) return;
                if (!_started) { _nBeforeStart += batch.Count; return; }
                long now = Now();
                // Stille im Orderbuch über der Schwelle (Verbindungsabbruch, Tagespause): Lücke + neuer Snapshot vor diesem Paket.
                if (_lastDepthRecv is { } last && now - last > _o.GapThreshold.Ticks) MarkGap(GapReason.NoDepthEvents, last, SnapshotReason.AfterGap);
                try
                {
                    if (!Ready(now, batch)) { Drop(now, batch.Count); return; }
                    if (SnapshotDue(now)) WriteSnapshot(now, _snapPending ?? SnapshotReason.Periodic, batch);
                    for (int i = 0; i < batch.Count; i++)
                    {
                        var d = batch[i];
                        bool inexact = false;
                        long p = DepthFormat.ToE8(d.Price, ref inexact), v = DepthFormat.ToE8(d.Volume, ref inexact);
                        if (v < 0) _nNegative++;
                        var side = d.IsAsk ? DepthSide.Ask : DepthSide.Bid;
                        var change = Apply(side, p, v);
                        int flags = (int)side | ((int)change << 1) | (i == batch.Count - 1 ? DepthFormat.FlagBatchEnd : 0) | (inexact ? DepthFormat.FlagInexact : 0);
                        if (inexact) _nInexact++;
                        _w!.Depth((byte)flags, now, DepthFormat.UtcTicks(d.AtasTime), p, v);
                    }
                    _nDepth += batch.Count; _f.Depth += batch.Count; _hbDepth += batch.Count;
                    _lastDepthRecv = now;
                    Touch(now);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { WriteFailed(now, ex); }
            }
        }

        public void OnTrades(IReadOnlyList<TradeInput> batch)
        {
            if (batch.Count == 0) return;
            lock (_gate)
            {
                if (_disposed || !_o.RecordTrades) return;
                if (!_started) { _nBeforeStart += batch.Count; return; }
                long now = Now();
                try
                {
                    if (!Ready(now, null)) { Drop(now, batch.Count); return; }
                    for (int i = 0; i < batch.Count; i++)
                    {
                        var t = batch[i];
                        if (t.Volume <= 0) { _nIgnored++; continue; }
                        bool inexact = false;
                        long p = DepthFormat.ToE8(t.Price, ref inexact), v = DepthFormat.ToE8(t.Volume, ref inexact);
                        int flags = (int)t.Side | (i == batch.Count - 1 ? DepthFormat.FlagBatchEnd : 0) | (inexact ? DepthFormat.FlagInexact : 0);
                        if (inexact) _nInexact++;
                        _w!.Trade((byte)flags, now, DepthFormat.UtcTicks(t.AtasTime), p, v);
                        _nTrades++; _f.Trades++; _hbTrades++;
                    }
                    Touch(now);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { WriteFailed(now, ex); }
            }
        }

        public void OnBbo(BboInput b)
        {
            lock (_gate)
            {
                if (_disposed || !_o.RecordBbo) return;
                if (!_started) { _nBeforeStart++; return; }
                long now = Now();
                try
                {
                    if (!Ready(now, null)) { Drop(now, 1); return; }
                    bool inexact = false;
                    long p = DepthFormat.ToE8(b.Price, ref inexact), v = DepthFormat.ToE8(b.Volume, ref inexact);
                    if (inexact) _nInexact++;
                    _w!.Bbo((byte)((b.IsAsk ? DepthFormat.FlagSide : 0) | (inexact ? DepthFormat.FlagInexact : 0)), now, DepthFormat.UtcTicks(b.AtasTime), p, v);
                    _nBbo++; _f.Bbo++;
                    Touch(now);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { WriteFailed(now, ex); }
            }
        }

        /// <summary>ATAS hat den Datenanbieter gewechselt (z. B. nach Wiederverbindung): Lücke, Buch neu aus ATAS.</summary>
        public void OnProviderChanged()
        {
            lock (_gate)
            {
                if (_disposed || !_started) return;
                MarkGap(GapReason.ProviderChanged, _lastEventRecv ?? 0, SnapshotReason.ProviderChanged);
                _snapPending = SnapshotReason.ProviderChanged;
            }
        }

        public void NoteIgnored(int n = 1) { lock (_gate) _nIgnored += n; }

        /// <summary>Speicherschutz: pausiert = nichts schreiben, Ereignisse zählen; danach Lücke mit Anzahl + neuer Snapshot.</summary>
        public void SetPaused(bool paused)
        {
            lock (_gate)
            {
                if (_disposed || paused == _paused) return;
                _paused = paused;
                if (!paused || !_started) return;
                MarkGap(GapReason.SpacePaused, _lastEventRecv ?? 0, SnapshotReason.Resume);
                CloseFile("Speicher knapp");
            }
        }

        /// <summary>Jede Sekunde: Block schreiben, Lebenszeichen, Dateiwechsel/Snapshots in ruhigen Phasen, ruhende Datei abschließen.</summary>
        public void OnTimer()
        {
            lock (_gate)
            {
                if (_disposed || !_started || _w is null) return;
                long now = Now();
                try
                {
                    long quietDepth = now - (_lastDepthRecv ?? _startRecv), idle = now - (_lastEventRecv ?? _startRecv);
                    if (idle >= _o.IdleClose.Ticks)
                    {
                        // Keine Daten (Wochenende, Pause, Abbruch): Datei abschließen; die nächste beginnt mit Lücke + Snapshot.
                        MarkGap(GapReason.NoDepthEvents, _lastEventRecv ?? 0, SnapshotReason.AfterGap);
                        CloseFile("keine Daten");
                        return;
                    }
                    if (quietDepth >= _o.QuietBeforeTimerWork.Ticks)
                    {
                        if (!Key(now).Equals(_fileKey)) { CloseFile("Dateiwechsel"); return; }
                        if (_gapPending is not null) WritePendingGap(now);
                        if (_snapPending is not null && SnapshotDue(now)) WriteSnapshot(now, _snapPending.Value, null);
                    }
                    if (now - _lastHeartbeat >= _o.HeartbeatInterval.Ticks)
                    {
                        _w.Heartbeat(now, _atasNow is null ? 0 : SafeTicks(_atasNow), _bids.Count, _asks.Count, _hbDepth, _hbTrades);
                        _hbDepth = 0; _hbTrades = 0; _lastHeartbeat = now; _nHeartbeats++; _f.Heartbeats++;
                    }
                    _w.FlushBlock();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { WriteFailed(now, ex); }
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                CloseFile("Ende");
            }
        }

        // ---------------------------------------------------------------- intern

        private long Now()
        {
            long t = DepthFormat.UtcTicks(_utcNow());
            if (t < _lastRecv) { _nClockBack++; t = _lastRecv; }   // eine Uhr, nie rückwärts (Zeitsprung wird gezählt)
            _lastRecv = t;
            return t;
        }

        private static long SafeTicks(Func<DateTime> f)
        {
            try { return DepthFormat.UtcTicks(f()); } catch (Exception) { return 0; }
        }

        private (DateOnly Day, int Hour) Key(long t)
        {
            var dt = new DateTime(t, DateTimeKind.Utc);
            return (_tradingDay(dt), _o.HourlyFiles ? dt.Hour : -1);
        }

        private void Touch(long now)
        {
            _lastEventRecv = now;
            if (_f.First == 0) _f.First = now;
            _f.Last = now;
        }

        private void MarkGap(GapReason reason, long since, SnapshotReason snap)
        {
            if (_gapPending is null) { _gapPending = reason; _gapSince = since; }
            _snapPending ??= snap;
            _mirrorValid = false;
        }

        private void Drop(long now, int n)
        {
            _nDropped += n;
            _gapDropped += n;
            MarkGap(_paused ? GapReason.SpacePaused : GapReason.WriteError, _lastEventRecv ?? now, _paused ? SnapshotReason.Resume : SnapshotReason.AfterGap);
        }

        /// <summary>Datei offen (sonst öffnen = Kopf + ausstehende Lücke + Snapshot) und ausstehende Lücke geschrieben.</summary>
        private bool Ready(long now, IReadOnlyList<DepthInput>? batch)
        {
            if (_w is not null && !Key(now).Equals(_fileKey)) CloseFile("Dateiwechsel");
            if (_w is null)
            {
                if (_paused || now < _backoffUntil) return false;
                return OpenFile(now, batch);
            }
            if (_gapPending is not null) WritePendingGap(now);
            return true;
        }

        private bool OpenFile(long now, IReadOnlyList<DepthInput>? batch)
        {
            var reason = _snapPending ?? SnapshotReason.FileStart;
            var snap = Normalize(TakeSnapshot());
            var key = Key(now);
            var dt = new DateTime(now, DateTimeKind.Utc);
            string contract = SafeName(_o.Contract);
            string dir = Path.Combine(_o.Root, contract, key.Day.ToString("yyyy-MM-dd"));
            string name = $"{contract}_{dt:yyyyMMdd'T'HHmmss}Z_{Session}_{_fileSeq + 1:000}{DepthFormat.Extension}";
            try
            {
                Directory.CreateDirectory(dir);
                _w = new DepthFileWriter(Path.Combine(dir, name), HeaderJson(now, key.Day, snap), _o.Compress);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { WriteFailed(now, ex); return false; }
            _fileSeq++; _nFiles++;
            _fileKey = key;
            _f = new FileStats();
            _lastHeartbeat = now;
            if (_gapPending is not null) WritePendingGap(now);
            WriteSnapshot(now, reason, batch, snap);
            return true;
        }

        private sealed record Norm(List<LevelE8> Bids, List<LevelE8> Asks, byte Flags, long Atas, bool Available);

        private BookSnapshot? TakeSnapshot()
        {
            _nSnapshotsAttempted++;
            try { return _snapshot(); }
            catch (Exception ex) { _lastError = "Snapshot: " + ex.Message; return null; }
        }

        private Norm Normalize(BookSnapshot? s)
        {
            if (s is null) return new Norm(new List<LevelE8>(), new List<LevelE8>(), DepthFormat.SnapUnavailable, 0, false);
            bool inexact = false, dup = false;
            var b = new Dictionary<long, long>();
            var a = new Dictionary<long, long>();
            foreach (var (src, dst) in new[] { (s.Bids, b), (s.Asks, a) })
                foreach (var l in src ?? Array.Empty<BookLevel>())
                {
                    if (l.Volume <= 0) continue;   // leere Ebene = keine Ebene; nichts auffüllen
                    long p = DepthFormat.ToE8(l.Price, ref inexact), v = DepthFormat.ToE8(l.Volume, ref inexact);
                    if (!dst.TryAdd(p, v)) { dup = true; dst[p] = v; }
                }
            if (inexact) _nInexact++;
            _maxSnapBid = Math.Max(_maxSnapBid, b.Count);   // Qualität nur aus ATAS-Snapshots (der Spiegel könnte veraltete Ebenen behalten)
            _maxSnapAsk = Math.Max(_maxSnapAsk, a.Count);
            byte flags = (byte)((inexact ? DepthFormat.FlagInexact : 0) | (dup ? DepthFormat.SnapDuplicates : 0));
            return new Norm(b.OrderByDescending(x => x.Key).Select(x => new LevelE8(x.Key, x.Value)).ToList(),
                a.OrderBy(x => x.Key).Select(x => new LevelE8(x.Key, x.Value)).ToList(), flags, DepthFormat.UtcTicks(s.AtasTime), true);
        }

        private bool SnapshotDue(long now) => _snapPending switch
        {
            null => _o.SnapshotInterval > TimeSpan.Zero && _lastSnapshotRecv is { } l && now - l >= _o.SnapshotInterval.Ticks,
            SnapshotReason.Retry => _lastSnapshotAttempt is not { } a || now - a >= _o.SnapshotRetry.Ticks,
            _ => true,
        };

        private void WriteSnapshot(long now, SnapshotReason reason, IReadOnlyList<DepthInput>? batch, Norm? taken = null)
        {
            var s = taken ?? Normalize(TakeSnapshot());
            // Vergleich Spiegel ↔ ATAS-Buch nur, wenn der Spiegel gültig sein sollte; Preise des laufenden Pakets zählen nicht.
            int mismatch = _mirrorValid && s.Available && reason is SnapshotReason.Periodic or SnapshotReason.FileStart ? Mismatch(s, batch) : -1;
            _w!.Snapshot(reason, s.Flags, now, s.Atas, s.Bids, s.Asks, mismatch);
            _lastSnapshotAttempt = now;
            _nSnapshots++; _f.Snapshots++;
            _lastMismatch = mismatch; _lastSnapBid = s.Bids.Count; _lastSnapAsk = s.Asks.Count;
            if (mismatch > 0) { _nMismatchSnapshots++; _f.MismatchSnapshots++; }
            _bids.Clear(); _asks.Clear();
            foreach (var l in s.Bids) _bids[l.Price] = l.Volume;
            foreach (var l in s.Asks) _asks[l.Price] = l.Volume;
            bool hasBook = s.Available && s.Bids.Count + s.Asks.Count > 0;
            _f.MaxSnapBid = Math.Max(_f.MaxSnapBid, s.Bids.Count); _f.MaxSnapAsk = Math.Max(_f.MaxSnapAsk, s.Asks.Count);
            if (hasBook) { _snapPending = null; _lastSnapshotRecv = now; _mirrorValid = true; }
            else { _snapPending = SnapshotReason.Retry; _nSnapshotFailed++; _mirrorValid = false; }
        }

        private int Mismatch(Norm s, IReadOnlyList<DepthInput>? batch)
        {
            HashSet<(bool, long)>? ex = null;
            if (batch is not null)
            {
                ex = new HashSet<(bool, long)>();
                foreach (var d in batch) { bool i = false; ex.Add((d.IsAsk, DepthFormat.ToE8(d.Price, ref i))); }
            }
            return SideMismatch(_bids, s.Bids, false, ex) + SideMismatch(_asks, s.Asks, true, ex);
        }

        private static int SideMismatch(Dictionary<long, long> mirror, List<LevelE8> snap, bool isAsk, HashSet<(bool, long)>? ex)
        {
            int n = 0;
            var seen = new HashSet<long>();
            foreach (var l in snap)
            {
                seen.Add(l.Price);
                if (ex is not null && ex.Contains((isAsk, l.Price))) continue;
                if (!mirror.TryGetValue(l.Price, out var v) || v != l.Volume) n++;
            }
            foreach (var kv in mirror)
                if (!seen.Contains(kv.Key) && (ex is null || !ex.Contains((isAsk, kv.Key)))) n++;
            return n;
        }

        private DepthChange Apply(DepthSide side, long price, long volume)
        {
            var d = side == DepthSide.Bid ? _bids : _asks;
            if (volume <= 0) return d.Remove(price) ? DepthChange.Delete : DepthChange.DeleteUnknown;
            if (d.TryGetValue(price, out var old))
            {
                if (old == volume) return DepthChange.Same;
                d[price] = volume;
                return DepthChange.Update;
            }
            d[price] = volume;
            return DepthChange.Add;
        }

        private void WritePendingGap(long now)
        {
            if (_gapPending is not { } r || _w is null) return;
            _w.Gap(r, now, _gapSince, _gapDropped);
            _gapPending = null; _gapSince = 0; _gapDropped = 0;
            _nGaps++; _f.Gaps++;
        }

        private void WriteFailed(long now, Exception ex)
        {
            _lastError = "Schreiben: " + ex.Message;
            _nWriteErrors++;
            if (_w is not null)
            {
                _nDropped += _w.PendingRecords; _gapDropped += _w.PendingRecords;   // noch nicht geschriebener Block ist verloren – gezählt
                _w.Abandon();
                _w = null;
            }
            _backoffUntil = now + _o.WriteErrorBackoff.Ticks;
            MarkGap(GapReason.WriteError, _lastEventRecv ?? now, SnapshotReason.AfterGap);
        }

        private void CloseFile(string why)
        {
            if (_w is null) return;
            var w = _w;
            _w = null;
            string final;
            try { final = w.Close(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _lastError = "Abschließen: " + ex.Message;
                w.Abandon();
                return;
            }
            bool clean = final.EndsWith(DepthFormat.Extension, StringComparison.Ordinal);
            var meta = new
            {
                format = DepthFormat.FormatName,
                file = Path.GetFileName(final),
                clean,
                closedBecause = why,
                session = Session,
                fileSeq = _fileSeq,
                contract = _o.Contract,
                instrument = _o.Instrument,
                mode = _o.Mode,
                firstRecvUtc = _f.First == 0 ? (DateTime?)null : new DateTime(_f.First, DateTimeKind.Utc),
                lastRecvUtc = _f.Last == 0 ? (DateTime?)null : new DateTime(_f.Last, DateTimeKind.Utc),
                bytes = w.Bytes,
                records = w.Records,
                blocks = w.Blocks,
                sha256 = w.Sha256,
                counts = new { depth = _f.Depth, trades = _f.Trades, bbo = _f.Bbo, snapshots = _f.Snapshots, gaps = _f.Gaps, heartbeats = _f.Heartbeats },
                maxSnapshotLevels = new { bid = _f.MaxSnapBid, ask = _f.MaxSnapAsk },
                mismatchSnapshots = _f.MismatchSnapshots,
                depthQuality = QualityAt(_lastRecv),
                real = IsReal(_lastRecv),
            };
            try
            {
                string metaPath = (clean ? final[..^DepthFormat.Extension.Length] : final[..^DepthFormat.PartExtension.Length]) + DepthFormat.MetaExtension;
                WriteJsonAtomic(metaPath, meta);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _lastError = "Meta: " + ex.Message; }
            _closedFiles.Add(new { file = meta.file, meta.clean, meta.bytes, meta.records, why });
            if (_closedFiles.Count > 20) _closedFiles.RemoveAt(0);
        }

        private string QualityAt(long now)
        {
            if (_maxSnapBid >= 2 && _maxSnapAsk >= 2) return "multi_level";
            bool warm = _nDepth >= _o.QualityWarmupUpdates || (_started && now - _startRecv >= _o.QualityWarmupTime.Ticks);
            return warm && _nSnapshotsAttempted > 0 ? "insufficient" : "unknown";
        }

        private bool IsReal(long now) => _o.Mode == "live" && QualityAt(now) == "multi_level";

        private string HeaderJson(long now, DateOnly day, Norm snap)
        {
            string quality = QualityAt(now);
            bool real = IsReal(now);
            var header = new
            {
                format = DepthFormat.FormatName,
                recorder = "FOB Depth-Recorder (nur lesend)",
                recorderVersion = _o.RecorderVersion,
                createdUtc = new DateTime(now, DateTimeKind.Utc),
                session = Session,
                fileSeq = _fileSeq + 1,
                instrument = _o.Instrument,
                contract = _o.Contract,
                exchange = _o.Exchange,
                tickSize = _o.TickSize,
                mode = _o.Mode,
                playbackFromUtc = _o.PlaybackFromUtc,
                playbackToUtc = _o.PlaybackToUtc,
                rotation = _o.HourlyFiles ? "hour" : "day",
                tradingDay = day.ToString("yyyy-MM-dd"),
                scale = DepthFormat.Scale,
                clock = "recv = lokale Empfangszeit UTC (100-ns-Ticks, eine Uhr fuer alle Datensaetze, nie rueckwaerts); atas = MarketDataArg.Time wie von ATAS gemeldet, als UTC behandelt (Boersen- oder Feedzeit: ungeprueft)",
                snapshotMinutes = _o.SnapshotInterval.TotalMinutes,
                gapSeconds = _o.GapThreshold.TotalSeconds,
                records = new Dictionary<string, string>
                {
                    ["1"] = "DEPTH", ["2"] = "TRADE", ["3"] = "BBO", ["16"] = "SNAPSHOT", ["32"] = "GAP", ["48"] = "HEARTBEAT",
                },
                depthAtOpen = new { available = snap.Available, bidLevels = snap.Bids.Count, askLevels = snap.Asks.Count },
                depthQuality = quality,
                real,
                note = real ? "Live-Feed mit mehreren Ebenen je Seite beim Oeffnen."
                    : _o.Mode != "live" ? "KEINE echten Live-Daten (Wiedergabe oder Modus unbekannt). CandlesAndGeneratedBestPrices erzeugt BBO und nur 1 DOM-Ebene je Seite."
                    : "Orderbuch noch nicht als mehrstufig belegt (unknown) oder hoechstens 1 Ebene je Seite (insufficient) - nicht als echtes L2 verwenden.",
            };
            return JsonSerializer.Serialize(header);
        }

        public static string SafeName(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_');
            return sb.Length == 0 ? "unbekannt" : sb.ToString();
        }

        public static void WriteJsonAtomic(string path, object value)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, path, true);
        }

        /// <summary>Zustand für depth-status-*.json (der Indikator ergänzt Ordner, Speicher, Kontrakt-Hinweise).</summary>
        public object Status()
        {
            lock (_gate)
            {
                DateTime? T(long? t) => t is { } v && v > 0 ? new DateTime(v, DateTimeKind.Utc) : null;
                return new
                {
                    session = Session,
                    started = _started,
                    paused = _paused,
                    mode = _o.Mode,
                    depthQuality = QualityAt(_lastRecv),
                    real = IsReal(_lastRecv),
                    file = _w is null ? null : new { name = Path.GetFileName(_w.PartPath), bytes = _w.Bytes + _w.PendingBytes, records = _w.Records, blocks = _w.Blocks },
                    files = _nFiles,
                    counts = new
                    {
                        depth = _nDepth, trades = _nTrades, bbo = _nBbo, snapshots = _nSnapshots, snapshotsWithoutBook = _nSnapshotFailed,
                        gaps = _nGaps, heartbeats = _nHeartbeats, dropped = _nDropped, ignored = _nIgnored, inexact = _nInexact,
                        negativeVolume = _nNegative, beforeStart = _nBeforeStart, clockBackSteps = _nClockBack /* angehobene Zeitstempel */, writeErrors = _nWriteErrors,
                    },
                    book = new
                    {
                        mirrorBidLevels = _bids.Count, mirrorAskLevels = _asks.Count, lastSnapshotBidLevels = _lastSnapBid, lastSnapshotAskLevels = _lastSnapAsk,
                        maxSnapshotBidLevels = _maxSnapBid, maxSnapshotAskLevels = _maxSnapAsk, lastSnapshotMismatch = _lastMismatch,
                        mismatchSnapshots = _nMismatchSnapshots, pendingSnapshot = _snapPending?.ToString(), pendingGap = _gapPending?.ToString(),
                    },
                    lastSnapshotUtc = T(_lastSnapshotRecv),
                    lastDepthUtc = T(_lastDepthRecv),
                    lastEventUtc = T(_lastEventRecv),
                    closedFiles = _closedFiles.ToList(),
                    lastError = _lastError,
                };
            }
        }
    }
}
