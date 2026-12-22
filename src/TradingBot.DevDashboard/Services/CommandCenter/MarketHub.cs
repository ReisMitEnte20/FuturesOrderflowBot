using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using TradingBot.DevDashboard.Services.Demo;
using TradingBot.TickStore;

namespace TradingBot.DevDashboard.Services.CommandCenter;

/// <summary>M1-Kerze mit Footprint (Preis → Verkäufer/Käufer/unbekannt). T = Öffnungszeit (Unix-Sekunden).</summary>
public sealed class CcBar
{
    public long T; public decimal O, H, L, C, V;
    public readonly SortedDictionary<decimal, (decimal S, decimal B, decimal U)> Fp = new();
    public bool HasUnknown;
    public CcBar(long t, decimal p) { T = t; O = H = L = C = p; }
    public void Add(decimal p, decimal q, Aggressor a)
    {
        if (p > H) H = p; if (p < L) L = p; C = p; V += q;
        var f = Fp.GetValueOrDefault(p);
        Fp[p] = a switch { Aggressor.Sell => (f.S + q, f.B, f.U), Aggressor.Buy => (f.S, f.B + q, f.U), _ => (f.S, f.B, f.U + q) };
        if (a == Aggressor.Unknown) HasUnknown = true;
    }
    public decimal? Delta => HasUnknown ? null : Fp.Values.Sum(x => x.B - x.S);
    public object Json(bool withFp) => new
    {
        t = T, o = O, h = H, l = L, c = C, v = V, d = Delta,
        fp = withFp ? Fp.Select(x => new[] { x.Key, x.Value.S, x.Value.B }).ToArray() : null,
    };
}

/// <summary>
/// Gemeinsame Marktdatenversorgung der Kommandozentrale: EIN Leser für die Tick-Recorder-Teildateien des laufenden CME-Handelstags
/// (Front-Monat laut Rollkalender). Baut M1-Kerzen mit Footprint, hält die letzten Ticks im Ringpuffer und verteilt sie an
/// Shadow-Strategien und Browser (SSE, begrenzte Puffer – ein langsamer Browser bekommt „resync“, bremst aber nie den Leser).
/// Liest nur; der Recorder (ATAS-Indikator) und der ATAS-Adapter werden nie beeinflusst.
/// Teildateien nach Neustarts: chronologisch, Duplikate im Überschneidungsbereich (gleicher Zeitstempel, Preis, Menge, Seite aus einer
/// ANDEREN Datei) werden verworfen, verspätete Ticks vor der laufenden Minute verworfen und gezählt. Lücken &gt; 60 s werden ausgewiesen.
/// </summary>
public sealed class MarketHub : BackgroundService
{
    public const int RingCapacity = 300_000;
    readonly Func<string> _root;
    readonly string _repo;
    readonly CmeCalendar _cme = new();
    readonly object _gate = new();
    readonly long[] _rt = new long[RingCapacity]; readonly decimal[] _rp = new decimal[RingCapacity]; readonly decimal[] _rq = new decimal[RingCapacity]; readonly char[] _ra = new char[RingCapacity];
    long _seq;               // Anzahl angenommener Ticks seit Tagesbeginn (Sequenz für Clients)
    string? _contract; DateOnly _day; string? _error;
    readonly Dictionary<string, PartCursor> _cursors = new(StringComparer.OrdinalIgnoreCase);
    readonly List<CcBar> _bars = new();
    CcBar? _forming;
    long _lastMs; int _lastFile = -1;
    readonly Dictionary<(long, decimal, decimal, char), (int Count, int File)> _recent = new();
    readonly Queue<(long T, (long, decimal, decimal, char) K)> _recentQ = new();
    readonly List<(DateTimeOffset From, DateTimeOffset To)> _gaps = new();
    long _dupDropped, _lateDropped, _badLines;
    bool _backfilling;
    readonly List<Client> _clients = new();
    long _sentSeq;
    readonly List<CcBar> _closedPending = new();

    public MarketHub(TickDbService tickDb, string repoRoot) { _root = () => tickDb.Root; _repo = repoRoot; }
    /// <summary>Fester Tick-Ordner (Tests, Werkzeuge).</summary>
    public MarketHub(string root, string repoRoot) { _root = () => root; _repo = repoRoot; }

    /// <summary>Geschlossene Kerze (nach Backfill auch live). Aufruf unter Sperre des Hubs – Empfänger dürfen nicht blockieren.</summary>
    public event Action<CcBar, bool>? BarClosed;           // (bar, live)
    public event Action<long, decimal, decimal, char, bool>? TickAccepted;   // (tMs, p, q, a, live)
    public event Action<string, DateOnly>? DayReset;

    public sealed record Stats(string? Contract, string? Day, long Seq, int Bars, long Duplicates, long Late, long BadLines, int Files, DateTimeOffset? LastTickUtc, double? TicksPerSecond,
        decimal? Last, string? Error, IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> Gaps, bool Backfilling);

    public Stats Get(DateTimeOffset now)
    {
        lock (_gate)
        {
            double? tps = null;
            if (_seq > 0 && (now.ToUnixTimeMilliseconds() - _lastMs) <= 10_000)   // Rate nur bei frischen Daten – sonst null statt einer alten Zahl
            {
                long cut = _lastMs - 10_000; int n = 0;
                for (long i = _seq - 1; i >= Math.Max(0, _seq - RingCapacity) && _rt[i % RingCapacity] >= cut; i--) n++;
                tps = n / 10.0;
            }
            return new(_contract, _contract is null ? null : TickPaths.Key(_day), _seq, _bars.Count, _dupDropped, _lateDropped, _badLines, _cursors.Count,
                _lastMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(_lastMs) : null, tps, _seq > 0 ? _rp[(_seq - 1) % RingCapacity] : null, _error, _gaps.ToList(), _backfilling);
        }
    }

    public IReadOnlyList<CcBar> BarsSnapshot() { lock (_gate) return _bars.ToList(); }
    public CcBar? Forming() { lock (_gate) return _forming; }

    public object Snapshot(int ticks, int fpBars = 180)
    {
        lock (_gate)
        {
            int n = (int)Math.Min(Math.Min(ticks, RingCapacity), _seq);
            var arr = new object[n];
            for (int k = 0; k < n; k++) { long i = _seq - n + k; int j = (int)(i % RingCapacity); arr[k] = new object[] { _rt[j], _rp[j], _rq[j], _ra[j].ToString() }; }
            int fpFrom = Math.Max(0, _bars.Count - fpBars);
            return new
            {
                contract = _contract, day = _contract is null ? null : TickPaths.Key(_day), seq = _seq,
                bars = _bars.Select((b, i) => b.Json(i >= fpFrom)).ToArray(), forming = _forming?.Json(true), ticks = arr,
                source = "Tick-Recorder (ATAS-Bridge) · " + (_contract ?? "?"),
                gaps = _gaps.Select(g => new { fromUtc = g.From.ToString("O"), toUtc = g.To.ToString("O"), seconds = (g.To - g.From).TotalSeconds }).ToArray(),
                error = _error,
            };
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { Poll(DateTimeOffset.UtcNow); } catch (Exception ex) { lock (_gate) _error = "Recorder nicht lesbar: " + ex.Message; }
            try { Broadcast(); } catch { /* Clients dürfen den Leser nie stoppen */ }
            try { await Task.Delay(150, stop); } catch (TaskCanceledException) { break; }
        }
    }

    RollCalendar? _cal; string? _calErr; DateTimeOffset _calAt;
    bool _dayLoaded;
    (DateTime Write, long Len) _dayStamp;

    /// <summary>Ein Leseschritt (sonst alle 150 ms im Hintergrund). Öffentlich für Tests.</summary>
    public void Poll(DateTimeOffset now)
    {
        var day = _cme.TradingDay(now.UtcDateTime);
        if (_cal is null || (now - _calAt).TotalSeconds > 60) { _cal = RollCalendar.TryLoad(Path.Combine(_repo, "config", "calendars", "cme-equity-rolls.json"), out _calErr); _calAt = now; }
        var front = _cal?.Front("MNQ", day)?.Code;
        if (front is null) { lock (_gate) _error = _calErr ?? "Rollkalender abgelaufen – kein Front-Kontrakt"; return; }
        if (front != _contract || day != _day) Reset(front, day);
        // Der Recorder führt nach dem Nachladen (ATAS-Start) die Historie in die Tagesdatei zusammen: geänderte Tagesdatei → neu aufbauen,
        // damit nachgeladene Zeiträume nicht fehlen. Erst wenn die Datei ≥ 2 s unverändert ist (kein halb geschriebenes gzip).
        if (_dayLoaded && DayStamp(TickPaths.DayFile(_root(), front, day)) is { } ds && ds != _dayStamp && (DateTime.UtcNow - ds.Write).TotalSeconds >= 2)
            Reset(front, day);
        bool first = _seq == 0;
        if (first) lock (_gate) _backfilling = true;
        // 1) Beim Start: zusammengeführte Tagesdatei (der Recorder führt nach dem Nachladen auch den laufenden Tag zusammen und entfernt Teile)
        if (!_dayLoaded)
        {
            _dayLoaded = true;
            var dayFile = TickPaths.DayFile(_root(), front, day);
            _dayStamp = DayStamp(dayFile) ?? default;
            if (File.Exists(dayFile))
                try { foreach (var t in ReadGz(dayFile)) Accept(t, -1, live: false); }
                catch (Exception ex) when (ex is IOException or InvalidDataException) { lock (_gate) _error = "Tagesdatei nicht lesbar: " + ex.Message; }
        }
        // 2) Live-Teile (wachsend), inkrementell
        var dir = TickPaths.PartDir(_root(), front, day);
        var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "live-*.jsonl").OrderBy(f => f, StringComparer.Ordinal).ToArray() : Array.Empty<string>();
        for (int fi = 0; fi < files.Length; fi++)
        {
            if (!_cursors.TryGetValue(files[fi], out var cur)) _cursors[files[fi]] = cur = new PartCursor(files[fi], _cursors.Count);
            try
            {
                foreach (var t in cur.ReadNew())
                {
                    if (t is null) { _badLines++; continue; }
                    Accept(t.Value, cur.Index, live: !_backfilling);
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { /* vom Recorder zusammengeführt – Inhalt steht in der Tagesdatei */ }
        }
        lock (_gate)
        {
            _error = _seq == 0 ? $"Noch keine Ticks für {front} {TickPaths.Key(day)} (Tagesdatei/Teile unter {TickPaths.ContractDir(_root(), front)})" : null;
            _backfilling = false;
        }
    }

    static (DateTime Write, long Len)? DayStamp(string file)
    {
        try { var fi = new FileInfo(file); return fi.Exists ? (fi.LastWriteTimeUtc, fi.Length) : null; }
        catch (IOException) { return null; }
    }

    void Reset(string contract, DateOnly day)
    {
        lock (_gate)
        {
            _contract = contract; _day = day; _seq = 0; _sentSeq = 0; _cursors.Clear(); _dayLoaded = false; _bars.Clear(); _forming = null; _lastMs = 0; _lastFile = -1;
            _recent.Clear(); _recentQ.Clear(); _gaps.Clear(); _dupDropped = _lateDropped = _badLines = 0; _closedPending.Clear();
            foreach (var c in _clients) c.Resync = true;
        }
        DayReset?.Invoke(contract, day);
    }

    void Accept(Tick t, int file, bool live)
    {
        long ms = new DateTimeOffset(t.TimeUtc).ToUnixTimeMilliseconds();
        char a = t.Side switch { Aggressor.Buy => 'B', Aggressor.Sell => 'S', _ => 'U' };
        var key = (ms, t.Price, t.Qty, a);
        lock (_gate)
        {
            if (_lastMs > 0 && ms <= _lastMs && file != _lastFile && _recent.TryGetValue(key, out var r) && r.Count > 0 && r.File != file)
            { _recent[key] = (r.Count - 1, r.File); _dupDropped++; return; }
            long minute = ms / 60_000 * 60;
            if (_forming != null && minute < _forming.T) { _lateDropped++; return; }
            if (_lastMs > 0 && ms - _lastMs > 60_000) _gaps.Add((DateTimeOffset.FromUnixTimeMilliseconds(_lastMs), DateTimeOffset.FromUnixTimeMilliseconds(ms)));
            // Duplikat-Fenster (120 s)
            _recent[key] = (_recent.GetValueOrDefault(key).Count + 1, file);
            _recentQ.Enqueue((ms, key));
            while (_recentQ.Count > 0 && _recentQ.Peek().T < ms - 120_000) { var o = _recentQ.Dequeue(); if (_recent.TryGetValue(o.K, out var x)) { if (x.Count <= 1) _recent.Remove(o.K); else _recent[o.K] = (x.Count - 1, x.File); } }
            if (_forming == null || minute != _forming.T)
            {
                if (_forming != null) { _bars.Add(_forming); _closedPending.Add(_forming); BarClosed?.Invoke(_forming, live); }
                _forming = new CcBar(minute, t.Price);
            }
            _forming.Add(t.Price, t.Qty, t.Side);
            int j = (int)(_seq % RingCapacity);
            _rt[j] = ms; _rp[j] = t.Price; _rq[j] = t.Qty; _ra[j] = a;
            _seq++;
            if (ms > _lastMs) _lastMs = ms;
            _lastFile = file;
            TickAccepted?.Invoke(ms, t.Price, t.Qty, a, live);
        }
    }

    // ---------------- SSE ----------------
    sealed class Client
    {
        public readonly Channel<string> Out = Channel.CreateBounded<string>(new BoundedChannelOptions(512) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        public bool Resync; public long Seq;
    }

    void Broadcast()
    {
        List<Client> clients; string? ticksMsg = null; List<string> barMsgs = new();
        lock (_gate)
        {
            clients = _clients.ToList();
            if (_backfilling || clients.Count == 0) { _sentSeq = _seq; _closedPending.Clear(); return; }
            if (_seq > _sentSeq)
            {
                long from = Math.Max(_sentSeq, _seq - RingCapacity);
                var sb = new StringBuilder(64 * (int)Math.Min(_seq - from, 20000));
                sb.Append("{\"seq\":").Append(_seq).Append(",\"from\":").Append(from).Append(",\"ticks\":[");
                for (long i = from; i < _seq; i++)
                {
                    int j = (int)(i % RingCapacity);
                    if (i > from) sb.Append(',');
                    sb.Append('[').Append(_rt[j]).Append(',').Append(_rp[j].ToString(CultureInfo.InvariantCulture)).Append(',').Append(_rq[j].ToString(CultureInfo.InvariantCulture)).Append(",\"").Append(_ra[j]).Append("\"]");
                }
                sb.Append("]}");
                ticksMsg = sb.ToString();
                _sentSeq = _seq;
            }
            foreach (var b in _closedPending) barMsgs.Add(JsonSerializer.Serialize(b.Json(true)));
            _closedPending.Clear();
        }
        foreach (var c in clients)
        {
            if (c.Resync) { c.Out.Writer.TryWrite("event: resync\ndata: {}\n\n"); c.Out.Writer.TryComplete(); continue; }
            bool ok = true;
            foreach (var m in barMsgs) ok &= c.Out.Writer.TryWrite("event: bar\ndata: " + m + "\n\n");
            if (ticksMsg != null) ok &= c.Out.Writer.TryWrite("event: ticks\ndata: " + ticksMsg + "\n\n");
            if (!ok) { c.Resync = true; c.Out.Writer.TryComplete(); }   // Puffer voll: Client verbindet neu und holt Snapshot
        }
    }

    public async Task Stream(HttpContext ctx, int ticks)
    {
        ctx.Response.Headers.ContentType = "text/event-stream";
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers["X-Accel-Buffering"] = "no";
        var c = new Client();
        string snap;
        lock (_gate) { snap = JsonSerializer.Serialize(Snapshot(ticks)); c.Seq = _seq; _clients.Add(c); }
        try
        {
            await ctx.Response.WriteAsync("retry: 2000\nevent: snapshot\ndata: " + snap + "\n\n", ctx.RequestAborted);
            await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
            using var ping = new PeriodicTimer(TimeSpan.FromSeconds(5));
            var reader = c.Out.Reader;
            while (!ctx.RequestAborted.IsCancellationRequested)
            {
                var wait = reader.WaitToReadAsync(ctx.RequestAborted).AsTask();
                var tick = ping.WaitForNextTickAsync(ctx.RequestAborted).AsTask();
                var done = await Task.WhenAny(wait, tick);
                if (done == tick) { await ctx.Response.WriteAsync(": ping\n\n", ctx.RequestAborted); await ctx.Response.Body.FlushAsync(ctx.RequestAborted); continue; }
                if (!await wait) break;
                while (reader.TryRead(out var msg)) await ctx.Response.WriteAsync(msg, ctx.RequestAborted);
                await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally { lock (_gate) _clients.Remove(c); }
    }

    /// <summary>M1-Kerzen eines abgeschlossenen Tages (Tagesdatei .jsonl.gz, sonst Teildateien chronologisch, Duplikate wie live).
    /// Für Vortagsprofile der Shadow-Strategien. Streamend.</summary>
    public static List<CcBar> LoadDayBars(string root, string contract, DateOnly day, out string source)
    {
        var bars = new List<CcBar>();
        var file = TickPaths.DayFile(root, contract, day);
        IEnumerable<Tick> ticks;
        if (File.Exists(file)) { source = "Tagesdatei " + Path.GetFileName(file); ticks = ReadGz(file); }
        else
        {
            var dir = TickPaths.PartDir(root, contract, day);
            var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "live-*.jsonl").OrderBy(f => f, StringComparer.Ordinal).ToArray() : Array.Empty<string>();
            source = files.Length == 0 ? "keine Daten" : $"{files.Length} Teildatei(en)";
            ticks = files.SelectMany((f, i) => new PartCursor(f, i).ReadNew().Where(x => x is not null).Select(x => x!.Value));
        }
        CcBar? cur = null; long lastMs = 0;
        foreach (var t in ticks)
        {
            long ms = new DateTimeOffset(t.TimeUtc).ToUnixTimeMilliseconds(), minute = ms / 60_000 * 60;
            if (cur != null && minute < cur.T) continue;
            if (cur == null || minute != cur.T) { if (cur != null) bars.Add(cur); cur = new CcBar(minute, t.Price); }
            cur.Add(t.Price, t.Qty, t.Side); lastMs = ms;
        }
        if (cur != null) bars.Add(cur);
        return bars;
    }

    static IEnumerable<Tick> ReadGz(string file)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);   // blockiert nie das Ersetzen durch den Recorder-Merge
        using var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress);
        using var r = new StreamReader(gz, new UTF8Encoding(false));
        string? line;
        while ((line = r.ReadLine()) != null) if (TickLine.TryParse(line, out var t)) yield return t;
    }

    /// <summary>Inkrementeller Leser einer wachsenden JSONL-Datei; unvollständige letzte Zeile bleibt bis zum nächsten Lesen liegen.</summary>
    sealed class PartCursor(string path, int index)
    {
        public int Index => index;
        long _offset; string _rest = "";
        public IEnumerable<Tick?> ReadNew()
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long end = fs.Length;
            if (end < _offset) { _offset = 0; _rest = ""; }   // Datei ersetzt/gekürzt: neu lesen (Duplikate fängt Accept ab)
            if (end == _offset) yield break;
            fs.Position = _offset;
            var buf = new byte[1 << 20];
            while (_offset < end)
            {
                int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, end - _offset));
                if (n <= 0) break;
                _offset += n;
                var s = _rest + Encoding.UTF8.GetString(buf, 0, n);
                int pos = 0, nl;
                while ((nl = s.IndexOf('\n', pos)) >= 0)
                {
                    var line = s.Substring(pos, nl - pos).TrimEnd('\r');
                    pos = nl + 1;
                    if (line.Length == 0) continue;
                    yield return TickLine.TryParse(line, out var t) ? t : null;
                }
                _rest = s[pos..];
            }
        }
    }
}
