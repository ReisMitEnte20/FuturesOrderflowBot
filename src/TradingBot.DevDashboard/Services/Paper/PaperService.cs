using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Setups;
using TradingBot.Application.Sessions;
using TradingBot.Backtesting;
using TradingBot.Backtesting.Positions;
using TradingBot.DevDashboard.Services.Live;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Paper;

// =====================================================================================================================
// PAPER-MODUS (nur simulierte Fills, kein Broker, keine Orders nach außen)
//   ATAS → Bridge → laufender Mitschnitt (artifacts/atas-capture, nur lesend) → Tail → Kanal → BESTEHENDE BacktestEngine
//   (BacktestExecutionAdapter + FillModel, RiskManager, OrderManager, PositionManager) mit derselben Regel und denselben
//   Chart-Buildern wie der Backtest. Jeder verarbeitete Trade wird mitgeschrieben → jede Entscheidung ist wiederholbar.
// =====================================================================================================================

public sealed record PaperCandle(string TStart, string TEnd, decimal Open, decimal High, decimal Low, decimal Close, decimal Volume, decimal BuyVolume, decimal SellVolume,
    decimal Delta, int Ticks, decimal? Vwap, bool Closed, IReadOnlyList<object> Footprint, string Source);
public sealed record PaperLine(decimal Price, string Label, string Kind);
public sealed record PaperMarker(string Kind, string TimeUtc, decimal Price, string Side, string Label);
public sealed record PaperPosition(string Side, int Quantity, string EntryTimeUtc, decimal EntryPrice, decimal? Stop, decimal? Target, decimal LastPrice,
    decimal UnrealizedGross, decimal UnrealizedNetEstimate, string? ExitPending, int? CandidateId);
public sealed record PaperJournalRow(int Index, int? CandidateId, string Side, string SignalTimeUtc, string EntryTimeUtc, decimal EntryPrice, decimal? Stop, decimal? Target,
    string ExitTimeUtc, decimal ExitPrice, string ExitKind, decimal GrossPnL, decimal Fees, decimal NetPnL, string Session, string? ReplayUrl, bool? Reproduced, string ReplayNote);
public sealed record PaperCandidateRow(int Id, string Direction, string Status, string BreakTimeUtc, decimal Level, string Stage, string? Result, string? Filter);

public sealed record PaperStatus
{
    public string Phase { get; init; } = "idle";              // idle | catchup | running | stopping | stopped | error
    public string Reason { get; init; } = "";
    public string Tone { get; init; } = "neutral";            // neutral | wait | warn | active | error
    public string? RunId { get; init; }
    public string? Variant { get; init; }
    public string? StrategyId { get; init; }
    public string? StartedUtc { get; init; }
    public string? EntriesFromUtc { get; init; }
    public string? StoppedUtc { get; init; }
    public string? MarketTimeUtc { get; init; }
    public decimal? LastPrice { get; init; }
    public string? Session { get; init; }
    public string? SessionPhase { get; init; }
    public string? SessionText { get; init; }
    public int? RangeScale { get; init; }
    public bool EntriesAllowed { get; init; }
    public IReadOnlyList<string> Blocks { get; init; } = Array.Empty<string>();
    public PaperPosition? Position { get; init; }
    public decimal StartBalance { get; init; }
    public decimal Balance { get; init; }
    public decimal RealizedNet { get; init; }
    public int TradesClosed { get; init; }
    public IReadOnlyList<PaperJournalRow> Journal { get; init; } = Array.Empty<PaperJournalRow>();
    public IReadOnlyList<PaperCandidateRow> Candidates { get; init; } = Array.Empty<PaperCandidateRow>();
    public IReadOnlyList<PaperCandle> Candles { get; init; } = Array.Empty<PaperCandle>();
    public IReadOnlyList<PaperLine> Lines { get; init; } = Array.Empty<PaperLine>();
    public IReadOnlyList<PaperMarker> Markers { get; init; } = Array.Empty<PaperMarker>();
    public IReadOnlyList<string> Incidents { get; init; } = Array.Empty<string>();
    public PaperFeed Feed { get; init; } = new();
    public long Events { get; init; }
    public int Decisions { get; init; }
    public string? Error { get; init; }
    public string Safety { get; init; } = "Paper: ausschließlich lokale simulierte Fills (BacktestExecutionAdapter + FillModel). Kein Broker, keine Orders nach außen.";
}

public sealed record PaperFeed
{
    public string? CaptureId { get; init; }
    public string? SourceFile { get; init; }
    public string? Instrument { get; init; }
    public long TradesAccepted { get; init; }
    public long TradesNotLive { get; init; }
    public double? TradeAgeSec { get; init; }
    public double? HeartbeatAgeSec { get; init; }
    public bool CaughtUp { get; init; }
    public string State { get; init; } = "unbekannt";   // ok | stale | missing | not-live | catchup
    public string Text { get; init; } = "";
}

public sealed class PaperService : IDisposable
{
    public const double LiveLagSeconds = 30, FeedStaleSeconds = 15, CatchUpHours = 8;
    private static readonly TimeZoneInfo Berlin = FindTz("Europe/Berlin", "W. Europe Standard Time");
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private readonly MtfRunService _mtf;
    private readonly string _captureRoot, _paperRoot;
    private readonly TradingSessionSchedule? _schedule;
    private readonly object _gate = new();
    private Run? _run;

    public PaperService(MtfRunService mtf, string captureRoot, string paperRoot, TradingSessionSchedule? schedule)
    { _mtf = mtf; _captureRoot = captureRoot; _paperRoot = paperRoot; _schedule = schedule; }

    public static string StrategyIdOf(string? variant) => variant is "filter" or SetupBacktestStrategy.IdFiltered ? SetupBacktestStrategy.IdFiltered : SetupBacktestStrategy.IdBase;

    // ------------------------------------------------------------------------------------------------ Bedienung

    public PaperStatus Start(string? variant)
    {
        lock (_gate)
        {
            if (_run is { Done: false }) throw new InvalidOperationException("Paper läuft bereits.");
            if (_schedule is null) throw new InvalidOperationException("Sessionplan fehlt (config/sessions/london-newyork*.json) – Paper kann die Sessions nicht bestimmen.");
            string sid = StrategyIdOf(variant);
            var now = DateTimeOffset.UtcNow;
            string runId = $"mtf-paper-{now:yyyyMMdd-HHmmss}-{(sid == SetupBacktestStrategy.IdFiltered ? "filter" : "basis")}";
            var dir = Path.Combine(_paperRoot, runId);
            Directory.CreateDirectory(dir);
            var req = new MtfRunRequest
            {
                Dataset = "paper", CaptureId = runId, Strategy = sid, EvaluateFromUtc = Iso(now), Sessions = "both",
            };
            _run = new Run(this, runId, req, now, dir);
            _run.Begin();
            return _run.Status();
        }
    }

    public async Task<PaperStatus> StopAsync()
    {
        Run? r;
        lock (_gate) r = _run;
        if (r is null || r.Done) return State();
        await r.StopAsync();
        return r.Status();
    }

    public PaperStatus State()
    {
        Run? r;
        lock (_gate) r = _run;
        return r?.Status() ?? Idle();
    }

    private PaperStatus Idle()
    {
        var feed = ProbeFeed();
        string next = _schedule is null ? "Sessionplan fehlt" : SessionText(_schedule.StateAt(DateTimeOffset.UtcNow));
        return new PaperStatus
        {
            Phase = "idle", Tone = "neutral", Feed = feed,
            Reason = feed.State == "ok" ? $"Bereit. ATAS-Tradestrom kommt an. {next}. „Paper starten“ hängt die Strategie an den laufenden Strom."
                : $"Bereit, aber: {feed.Text}. {next}.",
        };
    }

    public void Dispose() { _run?.Abort(); }

    // ------------------------------------------------------------------------------------------------ ATAS-Quelle

    private sealed record SourceInfo(string Path, string CaptureId, string? Instrument, decimal? TickSize, string? ChartType, string? TimeFrame);

    /// <summary>Rohquelle des laufenden Mitschnitts: neuester Mitschnittordner, MNQ-Chart mit Instrument-Tickgröße (Scale 1), zuletzt beschrieben.</summary>
    private SourceInfo? FindRawSource(decimal instrumentTick)
    {
        var id = AtasCaptureReader.List(_captureRoot).FirstOrDefault();
        if (id is null) return null;
        var dir = Path.Combine(_captureRoot, id);
        SourceInfo? best = null; DateTime bestW = DateTime.MinValue;
        foreach (var f in Directory.EnumerateFiles(dir, "source-*.ndjson"))
        {
            var h = ReadHello(f);
            if (h is null || h.Instrument is null || !h.Instrument.StartsWith("MNQ", StringComparison.OrdinalIgnoreCase) || h.TickSize != instrumentTick) continue;
            if ((h.ChartType ?? "").Contains("range", StringComparison.OrdinalIgnoreCase)) continue;
            var w = File.GetLastWriteTimeUtc(f);
            if (w > bestW) { bestW = w; best = h with { CaptureId = id }; }
        }
        return best;
    }

    private static readonly Dictionary<string, SourceInfo?> HelloCache = new();
    private static SourceInfo? ReadHello(string f)
    {
        lock (HelloCache) if (HelloCache.TryGetValue(f, out var c) && c is not null) return c;
        try
        {
            using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            var line = sr.ReadLine();
            if (line is null || !line.StartsWith("{\"type\":\"hello\"", StringComparison.Ordinal)) return null;
            using var d = JsonDocument.Parse(line);
            var e = d.RootElement;
            string? S(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            decimal? tick = e.TryGetProperty("tickSize", out var ts) && ts.ValueKind == JsonValueKind.Number ? ts.GetDecimal() : null;
            var info = new SourceInfo(f, "", S("instrument"), tick, S("chartType"), S("timeFrame"));
            lock (HelloCache) HelloCache[f] = info;
            return info;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Feed-Zustand ohne laufenden Paper-Lauf (für „Bereit“): nur Dateizeitpunkte, keine Inhalte.</summary>
    private PaperFeed ProbeFeed()
    {
        var src = FindRawSource(0.25m);
        if (src is null) return new PaperFeed { State = "missing", Text = "kein ATAS-Mitschnitt mit MNQ-Rohchart gefunden (Bridge/Aufnahme läuft nicht)" };
        double age = (DateTime.UtcNow - File.GetLastWriteTimeUtc(src.Path)).TotalSeconds;
        return new PaperFeed
        {
            CaptureId = src.CaptureId, SourceFile = Path.GetFileName(src.Path), Instrument = src.Instrument, HeartbeatAgeSec = Math.Round(age, 1),
            State = age <= FeedStaleSeconds ? "ok" : "stale",
            Text = age <= FeedStaleSeconds ? $"ATAS-Mitschnitt {src.CaptureId} ({src.Instrument}) wird beschrieben" : $"ATAS-Mitschnitt {src.CaptureId} seit {age:0} s nicht mehr beschrieben (ATAS/Bridge aus?)",
        };
    }

    // ------------------------------------------------------------------------------------------------ Lauf

    private sealed class Run
    {
        private readonly PaperService _svc;
        public readonly string Id;
        private MtfRunRequest _req;
        private readonly DateTimeOffset _started;
        private readonly string _dir;
        private readonly Channel<MarketTick> _ch = Channel.CreateUnbounded<MarketTick>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        private readonly CancellationTokenSource _cts = new();
        private Task? _engine, _tail;
        private Task _snapshot = Task.CompletedTask;
        private MtfRunService.PaperWiring? _w;
        private volatile PaperStatus _status;
        private volatile string? _error;
        private volatile bool _stopping, _done, _caughtUp;
        private DateTimeOffset? _stoppedAt;
        private readonly object _lock = new();
        // Tail-Zustand
        private SourceInfo? _src;
        private long _pos;
        private DateTimeOffset _lastT = DateTimeOffset.MinValue;
        private bool _switched;
        private long _accepted, _notLive;
        private DateTimeOffset? _lastTradeWall, _lastHbRecv, _lastAcceptedMarket;
        private DateTime _lastScan = DateTime.MinValue;
        private decimal _instrumentTick = 0.25m;
        // Engine-Ablauf
        private DateTime _lastBuild = DateTime.MinValue;
        private DateTimeOffset? _lastEngineTick;
        private decimal? _lastEnginePrice;
        private int _tracesWritten, _incidentsWritten, _decisions;
        private readonly HashSet<int> _candWritten = new();
        private int _tradesSeen;
        private readonly Dictionary<int, (bool? Ok, string Note)> _repro = new();
        private StreamWriter? _ticks, _dec;

        public Run(PaperService svc, string id, MtfRunRequest req, DateTimeOffset started, string dir)
        {
            _svc = svc; Id = id; _req = req; _started = started; _dir = dir;
            _status = new PaperStatus { Phase = "catchup", RunId = id, Reason = "Paper startet – suche den ATAS-Tradestrom …", Tone = "wait" };
        }

        public bool Done => _done;

        public void Begin()
        {
            _ticks = new StreamWriter(new FileStream(Path.Combine(_dir, "ticks.ndjson"), FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
            _dec = new StreamWriter(new FileStream(Path.Combine(_dir, "decisions.ndjson"), FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(_dir, "run.json"), JsonSerializer.Serialize(new { runId = Id, startedUtc = Iso(_started), request = _req, note = "Paper: lokale simulierte Fills, kein Broker" }));
            var provider = new ChannelTickProvider(_ch.Reader) { Between = OnBetween };
            _tail = Task.Run(() => TailLoop(_cts.Token));
            _engine = Task.Run(async () =>
            {
                try
                {
                    await _svc._mtf.RunPaperLiveAsync(_req, Id, provider, w => _w = w, null, FinalRequest, CancellationToken.None);
                }
                catch (Exception ex) { _error = ex.Message; }
                finally
                {
                    _done = true;
                    try { BuildStatus(force: true); } catch (Exception ex) { _error ??= ex.Message; }
                    lock (_lock) { _dec?.Flush(); _dec?.Dispose(); _dec = null; }
                }
            });
        }

        private MtfRunRequest FinalRequest()
        {
            lock (_lock) _ticks?.Flush();
            return _req with { CutAtUtc = _lastEngineTick is { } t ? Iso(t) : null, PaperStopAtUtc = _w?.Gate.StopAtUtc is { } s ? Iso(s) : null };
        }

        public async Task StopAsync()
        {
            if (_stopping) { if (_engine is not null) await _engine; return; }
            _stopping = true; _stoppedAt = DateTimeOffset.UtcNow;
            // Marktzeit des zuletzt verarbeiteten Trades: jeder spätere Trade → keine Einstiege, offene Position wird glattgestellt.
            if (_w is { } w) w.Gate.StopAtUtc = _lastEngineTick ?? DateTimeOffset.UtcNow;
            // Glattstellung braucht einen Trade nach dem Stopp – höchstens 20 s darauf warten.
            for (int i = 0; i < 100 && _w?.Gate.Positions?.GetPosition(_w.Instrument.Symbol) is { Quantity: not 0 }; i++) await Task.Delay(200);
            _cts.Cancel();
            if (_tail is not null) { try { await _tail; } catch (OperationCanceledException) { } }
            try { await _snapshot; } catch (Exception) { /* Zwischenstand ist optional */ }
            _ch.Writer.TryComplete();
            if (_engine is not null) await _engine;
            lock (_lock) { _ticks?.Flush(); _ticks?.Dispose(); _ticks = null; }
        }

        public void Abort() { _cts.Cancel(); _ch.Writer.TryComplete(); }

        // ---------------------------------------------------------------- Tail (nur lesend, stört die Aufnahme nicht)

        private async Task TailLoop(CancellationToken ct)
        {
            try { _instrumentTick = await _svc._mtf.InstrumentTickAsync(ct); } catch (Exception) { /* Standard 0,25 */ }
            var catchFrom = DateTimeOffset.UtcNow.AddHours(-CatchUpHours);
            var buf = new byte[1 << 20];
            var batch = new List<MarketTick>(4096);
            var lines = new StringBuilder();
            while (!ct.IsCancellationRequested)
            {
                bool more = false;
                try
                {
                    if (_src is null || DateTime.UtcNow - _lastScan > TimeSpan.FromSeconds(5))
                    {
                        _lastScan = DateTime.UtcNow;
                        var s = _svc.FindRawSource(_instrumentTick);
                        if (s is not null && s.Path != _src?.Path) { _src = s; _pos = 0; _switched = _lastT != DateTimeOffset.MinValue; }
                    }
                    if (_src is { } src)
                    {
                        using var fs = new FileStream(src.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        if (fs.Length > _pos)
                        {
                            fs.Seek(_pos, SeekOrigin.Begin);
                            int n = await fs.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, fs.Length - _pos)), ct);
                            int lastNl = Array.LastIndexOf(buf, (byte)'\n', Math.Max(0, n - 1));
                            if (lastNl >= 0)
                            {
                                var text = Encoding.UTF8.GetString(buf, 0, lastNl + 1);
                                _pos += lastNl + 1;
                                more = _pos < fs.Length;
                                foreach (var line in text.Split('\n')) ParseLine(line.TrimEnd('\r'), catchFrom, batch);
                            }
                            else if (n == buf.Length) _pos += n;   // überlange Zeile (sollte nicht vorkommen) überspringen
                        }
                        if (!more && !_caughtUp) _caughtUp = true;
                    }
                    if (batch.Count > 0)
                    {
                        // Erst mitschreiben (und flushen), dann an die Engine – so enthält die Mitschrift jeden verarbeiteten Trade.
                        lock (_lock) { if (_ticks is not null) { foreach (var t in batch) _ticks.WriteLine(PaperTicks.Line(t)); _ticks.Flush(); } }
                        foreach (var t in batch) _ch.Writer.TryWrite(t);
                        batch.Clear();
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (IOException) { /* Datei kurz gesperrt/rotiert – nächster Durchlauf */ }
                if (!more) { try { await Task.Delay(200, ct); } catch (OperationCanceledException) { break; } }
            }
        }

        private void ParseLine(string line, DateTimeOffset catchFrom, List<MarketTick> batch)
        {
            if (line.StartsWith("{\"type\":\"hb\"", StringComparison.Ordinal))
            {
                if (Field(line, "\"r\":\"") is { } hr && TryTime(hr, out var hv)) _lastHbRecv = hv;
                return;
            }
            if (!line.StartsWith("{\"type\":\"trade\"", StringComparison.Ordinal)) return;
            if (Field(line, "\"t\":\"") is not { } ts || !TryTime(ts, out var t)) return;
            if (Field(line, "\"r\":\"") is { } rs && TryTime(rs, out var r))
            {
                _lastHbRecv = r;
                if ((r - t).TotalSeconds > LiveLagSeconds) { _notLive++; return; }   // Replay/Historie: nie als Live-Trade verarbeiten
            }
            else { _notLive++; return; }
            if (t < catchFrom) return;
            if (t < _lastT || (_switched && t <= _lastT)) return;               // Reihenfolge strikt nach Marktzeit; Quellwechsel ohne Doppelte
            _switched = false;
            try
            {
                using var d = JsonDocument.Parse(line);
                var e = d.RootElement;
                var side = e.TryGetProperty("d", out var dv) ? dv.GetString() : null;
                batch.Add(new MarketTick
                {
                    Symbol = "MNQ", Timestamp = t, Price = e.GetProperty("p").GetDecimal(), Volume = e.GetProperty("v").GetDecimal(),
                    Aggressor = side == "Buy" ? AggressorSide.Buy : side == "Sell" ? AggressorSide.Sell : AggressorSide.Unknown,
                });
                _lastT = t; _accepted++; _lastTradeWall = DateTimeOffset.UtcNow; _lastAcceptedMarket = t;
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { }
        }

        private static string? Field(string line, string key)
        {
            int i = line.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return null;
            i += key.Length;
            int j = line.IndexOf('"', i);
            return j > i ? line[i..j] : null;
        }

        private static bool TryTime(string s, out DateTimeOffset t) =>
            DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t);

        // ---------------------------------------------------------------- Engine-Ablauf: Zustand zwischen zwei Trades lesen

        private void OnBetween(bool idle)
        {
            if (_w is { } w && w.Gate.LastTick is { } lt) { _lastEngineTick = lt.Timestamp; _lastEnginePrice = lt.Price; }
            var now = DateTime.UtcNow;
            if ((now - _lastBuild).TotalMilliseconds < (idle ? 120 : 500)) return;
            _lastBuild = now;
            try { BuildStatus(force: false); } catch (Exception ex) { _error = "Statusaufbau: " + ex.Message; }
        }

        public PaperStatus Status()
        {
            // Wanduhr-Anteile (Feed-Alter) bei jeder Abfrage frisch; der Rest stammt aus dem letzten konsistenten Engine-Zustand.
            var s = _status;
            var feed = Feed();
            var res = s with { Feed = feed, Error = _error ?? s.Error };
            if (_error is not null && _done) return res with { Phase = "error", Tone = "error", Reason = "Paper abgebrochen: " + _error };
            if (_done) return res with { Phase = "stopped", Tone = "neutral", StoppedUtc = _stoppedAt is { } st ? Iso(st) : null,
                Reason = $"Paper gestoppt. {s.TradesClosed} abgeschlossene Trades, Paper-PnL netto {Usd(s.RealizedNet)}. Lauf gespeichert ({Id})." };
            if (_stopping) return res with { Phase = "stopping", Tone = "wait", Reason = "Paper wird gestoppt – keine neuen Einstiege; offene Position wird am nächsten Trade glattgestellt." };
            if (feed.State is "missing" or "stale" or "not-live")
                return res with { Tone = "warn", EntriesAllowed = false, Reason = feed.Text + " – keine neuen Einstiege." + (s.Position is not null ? " Offene Position bleibt mit Stop/Ziel aktiv, sobald wieder Trades kommen." : "") };
            return res;
        }

        private PaperFeed Feed()
        {
            var now = DateTimeOffset.UtcNow;
            double? tradeAge = _lastTradeWall is { } lw ? (now - lw).TotalSeconds : null;
            double? hbAge = _lastHbRecv is { } hb ? (now - hb).TotalSeconds : null;
            string state, text;
            if (_src is null) { state = "missing"; text = "Kein ATAS-Mitschnitt mit MNQ-Rohchart gefunden (Bridge/Aufnahme läuft nicht)"; }
            else if (!_caughtUp) { state = "catchup"; text = $"Vorlauf: lese den laufenden Mitschnitt nach (bis {Bt(_lastAcceptedMarket)})"; }
            else if (_accepted == 0 && _notLive > 0) { state = "not-live"; text = "ATAS liefert keine Live-Trades (Empfang − Marktzeit > 30 s, z. B. ATAS-Replay)"; }
            else if (hbAge is null || hbAge > FeedStaleSeconds) { state = "stale"; text = $"ATAS-Feed fehlt seit {(hbAge is { } h ? $"{h:0} s" : "Start")} (kein Heartbeat)"; }
            else { state = "ok"; text = tradeAge is { } ta ? $"ATAS live · letzter Trade vor {ta:0} s" : "ATAS live · noch kein Trade"; }
            return new PaperFeed
            {
                CaptureId = _src?.CaptureId, SourceFile = _src is null ? null : Path.GetFileName(_src.Path), Instrument = _src?.Instrument, TradesAccepted = _accepted,
                TradesNotLive = _notLive, TradeAgeSec = tradeAge is { } a ? Math.Round(a, 1) : null, HeartbeatAgeSec = hbAge is { } b ? Math.Round(b, 1) : null,
                CaughtUp = _caughtUp, State = state, Text = text,
            };
        }

        private void BuildStatus(bool force)
        {
            if (_w is not { } w) return;
            var gate = w.Gate; var host = w.Host; var strat = w.Strategy;
            var rec = gate.Positions as RecordingPositionManager;
            var trades = rec?.Trades ?? Array.Empty<BacktestTrade>();
            var cands = strat.Rule.Candidates;
            var from = gate.EntriesFrom;

            // 1) Entscheidungen mitschreiben (Marktzeit, auslösender Trade, damals bekannte Werte, Grund).
            lock (_lock)
            {
                if (_dec is not null)
                {
                    var inc = gate.Incidents;
                    for (; _incidentsWritten < inc.Count; _incidentsWritten++)
                    {
                        var x = inc[_incidentsWritten];
                        if (x.Time < from && x.Kind == "Datenlücke") continue;
                        Write(new { kind = "vorfall", timeUtc = Iso(x.Time), @event = x.Event, type = x.Kind, text = x.Text });
                    }
                    var tr = host.Traces;
                    for (; _tracesWritten < tr.Count; _tracesWritten++)
                    {
                        var x = tr[_tracesWritten];
                        if (x.MarketTime < from) continue;
                        Write(new
                        {
                            kind = "entscheidung", timeUtc = Iso(x.MarketTime), @event = x.EventIndex, triggerPrice = x.Price, decision = x.Kind, x.Direction, x.Session, x.Summary,
                            checks = x.Checks, known = new { m5Closed = x.M5Closed, m1Closed = x.M1Closed, r4Closed = x.R4Closed, m5Open = x.M5Open, m1Open = x.M1Open, r4Open = x.R4Open,
                                vwap = x.Context.SessionVwap, cvd = x.Context.Cvd }, x.Position,
                        });
                    }
                    foreach (var c in cands)
                    {
                        if (c.BreakTime < from || _candWritten.Contains(c.Id)) continue;
                        bool final = c.EndEvent is not null && (c.Trade is null || c.Trade.Status is "nicht eingestiegen" or "beendet");
                        if (!final) continue;
                        _candWritten.Add(c.Id);
                        Write(new
                        {
                            kind = "kandidat", id = c.Id, c.Direction, c.Session, c.Status, level = c.Level, levelBar5Start = Iso(c.LevelBarStart),
                            breakUtc = Iso(c.BreakTime), breakEvent = c.BreakEvent, breakRawPrice = c.BreakRawPrice,
                            confirmUtc = c.ConfirmTime is { } ctm ? Iso(ctm) : null, confirm1mClose = c.Confirm1mClose,
                            triggerLevel = c.TriggerLevel, triggerBarDelta = c.TriggerBarDelta, triggerUtc = c.TriggerTime is { } tt ? Iso(tt) : null, triggerEvent = c.TriggerEvent, triggerRawPrice = c.TriggerRawPrice,
                            endReason = c.EndReason, filter = c.Filter is { } f ? new { f.Result, f.Text, hvn = f.Hvn?.Text, hvnCoverage = f.Hvn?.Coverage, ha = f.Ha?.Text } : null,
                            trade = c.Trade, steps = c.Steps,
                        });
                    }
                    _dec.Flush();
                }
            }

            // 2) Abgeschlossene Trades: Zwischenstand für „Im Replay öffnen“ speichern (Wiederholung über die Mitschrift).
            if (trades.Count > _tradesSeen && !_done)
            {
                _tradesSeen = trades.Count;
                var live = trades.ToList();
                var cut = _lastEngineTick;
                if (_snapshot.IsCompleted && cut is not null) _snapshot = Task.Run(() => Snapshot(cut.Value, live));
            }

            // 3) Lesbarer Zustand.
            var st = gate.RuleState;
            var pos = gate.Positions?.GetPosition(w.Instrument.Symbol);
            bool open = pos is { Quantity: not 0 } && pos.Side != PositionSide.Flat;
            decimal last = host.Bars1.Count > 0 ? host.Bars1[^1].Close : 0m;
            var lastTick = gate.LastTickUtc;
            PaperPosition? pp = null;
            if (open && strat.Open is { } so)
            {
                decimal pv = w.Instrument.PointValue;
                decimal lp = _lastEnginePrice ?? last;
                decimal ug = (pos!.Side == PositionSide.Long ? lp - pos.AverageEntryPrice : pos.AverageEntryPrice - lp) * pos.Quantity * pv;
                decimal fees = 2 * w.FeePerSide * pos.Quantity;
                pp = new PaperPosition(pos.Side.ToString(), pos.Quantity, so.Trade.EntryTime is { } et ? Iso(et) : "", pos.AverageEntryPrice, so.Trade.Stop, so.Trade.Target, lp, ug, ug - fees,
                    strat.ExitSent ? so.Trade.ExitKind : null, so.Candidate.Id);
            }
            else if (open)
                pp = new PaperPosition(pos!.Side.ToString(), pos.Quantity, "", pos.AverageEntryPrice, null, null, last, 0, 0, gate.Strategy.ExitSent ? "Session-Close" : null, null);

            var journal = new List<PaperJournalRow>();
            decimal realized = 0;
            for (int i = 0; i < trades.Count; i++)
            {
                var t = trades[i];
                realized += t.NetPnL;
                var c = cands.FirstOrDefault(x => x.Trade?.EntryTime == t.EntryTime) ?? cands.LastOrDefault(x => x.Trade?.EntryTime is { } e && e <= t.EntryTime);
                var (ok, note) = _repro.TryGetValue(i, out var rp) ? rp : ((bool?)null, "Zwischenstand für das Replay wird erstellt …");
                journal.Add(new PaperJournalRow(i + 1, c?.Id, t.Side.ToString(), c?.Trade?.SignalTime is { } sg ? Iso(sg) : "", Iso(t.EntryTime), t.EntryPrice, c?.Trade?.Stop, c?.Trade?.Target,
                    Iso(t.ExitTime), t.ExitPrice, c?.Trade?.ExitKind ?? "–", t.GrossPnL, t.Fees, t.NetPnL, c?.Session ?? "",
                    ok == true && c is not null ? $"/backtesting?view=replay&setup={Id}&sid={c.Id}" : null, ok, note));
            }

            var (reason, tone, blocks) = Reason(w, st, pp, open);
            var lines = new List<PaperLine>();
            if (strat.Rule.CurrentLevel is { } lv && !open)
            {
                if (!strat.Rule.LevelUsed("Long", lv.Bar5)) lines.Add(new PaperLine(lv.Low, $"5m-Tief {P(lv.Low)}", "level"));
                if (!strat.Rule.LevelUsed("Short", lv.Bar5)) lines.Add(new PaperLine(lv.High, $"5m-Hoch {P(lv.High)}", "level"));
            }
            foreach (var c in strat.Rule.ActiveCandidates)
                if (c.TriggerLevel is { } tl) lines.Add(new PaperLine(tl, $"Trigger {c.Direction} {P(tl)}", "trigger"));
            if (pp is not null)
            {
                lines.Add(new PaperLine(pp.EntryPrice, $"Einstieg {P(pp.EntryPrice)}", "entry"));
                if (pp.Stop is { } sp) lines.Add(new PaperLine(sp, $"Stop {P(sp)}", "stop"));
                if (pp.Target is { } tg) lines.Add(new PaperLine(tg, $"Ziel {P(tg)}", "target"));
            }
            var bars = host.Bars1;
            var shown = bars.Skip(Math.Max(0, bars.Count - 90)).ToList();
            var candles = shown.Select(b => new PaperCandle(Iso(b.Start), Iso(b.ClosedAtTime ?? b.LastTime), b.Open, b.High, b.Low, b.Close, b.Volume, b.BuyVolume, b.SellVolume, b.Delta,
                b.Trades, null, b.Status == BarStatus.Geschlossen, Array.Empty<object>(), "Paper · 1m (Scale " + (host.Bars1Grid > 0 && w.Instrument.TickSize > 0 ? (int)Math.Round(host.Bars1Grid / w.Instrument.TickSize) : 1) + ")")).ToList();
            var markers = new List<PaperMarker>();
            var firstShown = shown.FirstOrDefault()?.Start ?? DateTimeOffset.MaxValue;
            foreach (var c in cands.Where(c => c.BreakTime >= from && c.Trade is { } tt && tt.SignalTime >= firstShown))
            {
                var t = c.Trade!;
                markers.Add(new PaperMarker("signal", Iso(t.SignalTime), t.SignalRawPrice, c.Direction, $"Signal #{c.Id}"));
                if (t.EntryTime is { } et && t.EntryPrice is { } ep) markers.Add(new PaperMarker("entry", Iso(et), ep, c.Direction, $"Einstieg {P(ep)}"));
                if (t.ExitTime is { } xt) markers.Add(new PaperMarker("exit", Iso(xt), t.ExitPrice ?? 0, c.Direction, $"{t.ExitKind} {P(t.ExitPrice ?? 0)}"));
            }
            var w0 = gate.Window;
            _status = new PaperStatus
            {
                Phase = _caughtUp ? "running" : "catchup", RunId = Id, Variant = strat.Variant, StrategyId = _req.Strategy, StartedUtc = Iso(_started), EntriesFromUtc = Iso(from),
                MarketTimeUtc = lastTick is { } lt2 ? Iso(lt2) : null, LastPrice = _lastEnginePrice ?? (bars.Count > 0 ? last : null),
                Session = w0?.Label, SessionPhase = st?.Phase.ToString(), SessionText = st is null ? null : SessionText(st), RangeScale = host.RangeChain(host.RangeScaleOf(host.SessionKey)) is { } rc ? rc.Scale : null,
                EntriesAllowed = blocks.Count == 0 && !open && st?.Phase == SessionPhase.Open, Blocks = blocks, Position = pp,
                StartBalance = _req.InitialBalance, RealizedNet = realized, Balance = _req.InitialBalance + realized, TradesClosed = trades.Count, Journal = journal,
                Candidates = cands.Where(c => c.BreakTime >= from).TakeLast(12).Reverse().Select(c => new PaperCandidateRow(c.Id, c.Direction, c.Status, Iso(c.BreakTime), c.Level, Stage(c),
                    c.Trade?.Reason ?? c.EndReason, c.Filter?.Text)).ToList(),
                Candles = candles, Lines = lines, Markers = markers,
                Incidents = gate.Incidents.Where(x => x.Time >= from || x.Kind != "Datenlücke").TakeLast(6).Select(x => $"{Bt(x.Time)} · {x.Kind}: {x.Text}").ToList(),
                Events = host.EventCount, Decisions = _decisions, Reason = reason, Tone = tone,
            };
        }

        private void Write(object o) { _dec!.WriteLine(JsonSerializer.Serialize(o, JsonOut)); _decisions++; }

        /// <summary>Der eine Satz über dem Chart: was der Bot gerade tut bzw. worauf er wartet (nur aus dem Zustand nach dem letzten Trade).</summary>
        private (string Text, string Tone, List<string> Blocks) Reason(MtfRunService.PaperWiring w, SessionRuleState? st, PaperPosition? pp, bool open)
        {
            var host = w.Host; var strat = w.Strategy; var gate = w.Gate;
            var blocks = host.CurrentGaps.ToList();
            if (!_caughtUp) return ($"Vorlauf: Mitschnitt seit Aufnahmebeginn wird nachgelesen (Marktzeit {Bt(gate.LastTickUtc)}) – 5m/1m/4RxV und Filter bauen sich auf, Einstiege erst ab Paper-Start.", "wait", blocks);
            if (pp is not null)
            {
                string side = pp.Side == "Long" ? "Long" : "Short";
                string pnl = $"Paper-PnL {Usd(pp.UnrealizedGross)} brutto ({Usd(pp.UnrealizedNetEstimate)} nach Gebühren)";
                if (pp.ExitPending is { } xk) return ($"{side} offen @ {P(pp.EntryPrice)} – {xk} ausgelöst, Ausstieg (Marktorder) füllt beim nächsten Trade. {pnl}.", "active", blocks);
                return ($"{side} offen seit {Bt(pp.EntryTimeUtc)} @ {P(pp.EntryPrice)} · Stop {P(pp.Stop)} · Ziel {P(pp.Target)} · {pnl}. Warte auf Stop oder Ziel.", "active", blocks);
            }
            if (strat.Pending is { } pd)
                return ($"Signal #{pd.Candidate.Id} {pd.Candidate.Direction} bei {P(pd.Trade.SignalRawPrice)} – Einstieg als Marktorder beim nächsten Trade (Stop {P(pd.Trade.Stop)}).", "active", blocks);
            if (st is null) return ("Warte auf den ersten Trade.", "wait", blocks);
            if (st.Phase != SessionPhase.Open)
            {
                string why = st.Phase == SessionPhase.CloseOut ? $"Close-Out {st.Current?.Label}: keine neuen Einstiege bis Sessionende {Bt(st.Current?.EndUtc)}" : SessionText(st);
                blocks.Insert(0, why);
                return ($"{why}. Der Bot wartet und setzt danach mit demselben Paper-Konto fort.", "wait", blocks);
            }
            if (blocks.Count > 0) return ($"Keine Einstiege: {blocks[0]}.", "warn", blocks);
            // Laufende Kandidaten: der am weitesten fortgeschrittene bestimmt den Satz.
            var act = strat.Rule.ActiveCandidates.OrderByDescending(c => c.TriggerLevel is not null ? 2 : c.ConfirmEvent is not null ? 1 : 0).FirstOrDefault();
            if (act is not null)
            {
                bool lg = act.Direction == "Long";
                string filt = strat.WithFilters && act.Filter is { } f && f.Result != SetupVerdict.Open && f.Result != SetupVerdict.Met ? $" Achtung, Filter: {Short(f.Text)} → kein Einstieg." : "";
                if (act.TriggerLevel is { } tl)
                    return ($"Triggerkerze 4RxV (Δ {act.TriggerBarDelta?.ToString("0", De)}) – warte auf Trade {(lg ? "über" : "unter")} {P(tl)} für {act.Direction}.{filt}", filt.Length > 0 ? "warn" : "active", blocks);
                if (act.ConfirmEvent is not null)
                    return ($"1m bestätigt ({act.Direction}, Rücklauf über {P(act.Level)}) – warte auf 4RxV-Kerze mit {(lg ? "positivem" : "negativem")} Delta bis {Bt(act.ConfirmTime + strat.Rule.Expiry)}.{filt}", filt.Length > 0 ? "warn" : "active", blocks);
                return ($"Ausbruch erkannt ({act.Direction}: {P(act.BreakRawPrice)} {(lg ? "unter" : "über")} {P(act.Level)}) – warte auf 1m-Schluss {Bt(act.ConfirmBar1Start.AddMinutes(1))}.", "active", blocks);
            }
            // Zuletzt beendeter Kandidat (≤ 2 Marktminuten) als Nachsatz.
            string tail = "";
            if (strat.Rule.Candidates.LastOrDefault(c => c.BreakTime >= gate.EntriesFrom && c.EndTime is { } et && gate.LastTickUtc is { } lt && lt - et < TimeSpan.FromMinutes(2)) is { } lc)
                tail = $" Letzter Kandidat #{lc.Id} {lc.Direction}: {Short(lc.Trade?.Reason ?? lc.EndReason ?? "")}.";
            if (strat.Rule.CurrentLevel is { } lv)
            {
                bool l = !strat.Rule.LevelUsed("Long", lv.Bar5), s = !strat.Rule.LevelUsed("Short", lv.Bar5);
                string k = Bt(lv.Start);
                if (l && s) return ($"Warte auf Bruch des 5m-Tiefs bei {P(lv.Low)} oder des 5m-Hochs bei {P(lv.High)} (5m-Kerze {k}).{tail}", "wait", blocks);
                if (l) return ($"Warte auf Bruch des 5m-Tiefs bei {P(lv.Low)} (5m-Kerze {k}; Hoch bereits verwendet).{tail}", "wait", blocks);
                if (s) return ($"Warte auf Bruch des 5m-Hochs bei {P(lv.High)} (5m-Kerze {k}; Tief bereits verwendet).{tail}", "wait", blocks);
                return ($"Beide Level der 5m-Kerze {k} verwendet – warte auf die nächste 5m-Kerze ({Bt(lv.Start.AddMinutes(10))}).{tail}", "wait", blocks);
            }
            return ($"Warte auf die erste vollständige 5m-Kerze (Level).{tail}", "wait", blocks);
        }

        private static string Stage(SetupCandidate c) => c.Trade?.Status switch
        {
            "beendet" => $"Trade {c.Trade.ExitKind}",
            "eingestiegen" => "Position offen",
            "nicht eingestiegen" => "kein Einstieg",
            "Signal" => "Signal",
            _ => c.Status switch { "Kandidat" => "Ausbruch – warte auf 1m", "bestätigt" => "1m bestätigt – warte auf 4RxV", "Triggerkerze" => "Triggerkerze – warte auf Trigger", _ => c.Status },
        };

        private async Task Snapshot(DateTimeOffset cut, List<BacktestTrade> live)
        {
            try
            {
                lock (_lock) _ticks?.Flush();
                var r = _req with { CutAtUtc = Iso(cut), PaperStopAtUtc = _w?.Gate.StopAtUtc is { } s ? Iso(s) : null };
                var res = await _svc._mtf.RunPaperSnapshotAsync(r, Id);
                for (int i = 0; i < live.Count; i++)
                {
                    var a = live[i]; var b = i < res.Trades.Count ? res.Trades[i] : null;
                    bool ok = b is not null && b.EntryPrice == a.EntryPrice && b.ExitPrice == a.ExitPrice && b.NetPnL == a.NetPnL
                        && b.EntryTimeUtc == Iso(a.EntryTime) && b.ExitTimeUtc == Iso(a.ExitTime);
                    _repro[i] = (ok, ok ? "Wiederholung über die mitgeschriebenen Trades ergibt denselben Trade." : "Wiederholung weicht ab – Replay zeigt die Abweichung.");
                }
            }
            catch (Exception ex)
            {
                for (int i = 0; i < live.Count; i++) if (!_repro.ContainsKey(i)) _repro[i] = (false, "Zwischenstand fehlgeschlagen: " + ex.Message);
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ Formatierung

    private static readonly JsonSerializerOptions JsonOut = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static string SessionText(SessionRuleState st)
    {
        if (st.Phase == SessionPhase.Open && st.Current is { } c) return $"{c.Label} offen bis {Bt(c.CloseOutUtc)} (Close-Out), Sessionende {Bt(c.EndUtc)}";
        if (st.Phase == SessionPhase.CloseOut && st.Current is { } c2) return $"{c2.Label} im Close-Out bis {Bt(c2.EndUtc)}";
        return st.Next is { } n ? $"Sessionpause – nächste Session {n.Label} ab {Bt(n.StartUtc)}" : "keine Session geplant";
    }

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    private static string Bt(DateTimeOffset? t) => t is { } v ? TimeZoneInfo.ConvertTime(v, Berlin).ToString("HH:mm:ss", CultureInfo.InvariantCulture) : "–";
    private static string Bt(string iso) => DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? Bt(t) : "–";
    private static string P(decimal? p) => p is { } v ? v.ToString("0.##", De) : "–";
    private static string Usd(decimal v) => (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("0.00", De) + " USD";
    private static string Short(string s) { s = s.Trim().TrimEnd('.'); return s.Length > 160 ? s[..157] + "…" : s; }

    private static TimeZoneInfo FindTz(params string[] ids)
    {
        foreach (var id in ids) { try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { } }
        return TimeZoneInfo.Utc;
    }
}
