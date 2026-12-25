using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using ATAS.Indicators;
using TradingBot.TickStore;
using TradeDirection = ATAS.Indicators.TradeDirection;
using MarketDataType = ATAS.Indicators.MarketDataType;

namespace FobDepth
{
    /// <summary>
    /// „FOB Depth-Recorder (nur lesend)“ – schreibt ab jetzt das echte L2-Orderbuch (DOM) mit, damit Limit-Scalping später mit
    /// echtem Warteschlangen-Modell getestet werden kann. Eigener Indikator, eigene Dateien; der FOB Tick-Recorder bleibt unberührt.
    ///
    /// NUR LESEND: ein <see cref="Indicator"/>, keine Order-/Konto-API, kein Netzwerk, liest keine ATAS-Konfiguration. Öffentliche API (ATAS 8.0.16):
    ///  - Orderbuch: <c>MarketDepthsChanged(IEnumerable&lt;MarketDataArg&gt;)</c> (ein Paket = ein Aufruf; Basis ruft je Element
    ///    <c>MarketDepthChanged</c> – wird hier bewusst NICHT aufgerufen, sonst doppelt), Menge 0 = Ebene entfernt;
    ///  - vollständiges Buch: <c>MarketDepthInfo.GetMarketDepthSnapshot()</c>;
    ///  - Trades: <c>OnNewTrades(IEnumerable&lt;MarketDataArg&gt;)</c> (nur DataType = Trade); BBO: <c>OnBestBidAskChanged</c>;
    ///  - Wiedergabe: <c>IMarketDataModeProvider.IsReplay/PlaybackRange</c>; Anbieterwechsel: <c>OnDataProviderChanged</c>.
    /// Format, Dateiwechsel, Lücken, Qualität: <see cref="DepthRecorderCore"/> und <see cref="DepthFileWriter"/> (ohne ATAS, getestet).
    /// Ordner: Einstellung, sonst &lt;Tick-Ordner&gt;\depth (Tick-Ordner wie beim Tick-Recorder: <see cref="TickRoot.Resolve"/>).
    /// </summary>
    [DisplayName("FOB Depth-Recorder (nur lesend)")]
    public class FobDepthRecorder : Indicator
    {
        public const string RecorderVersion = "1.0.0";

        [Display(Name = "Speicherordner (leer = <Tick-Ordner des FOB Tick-Recorders>\\depth)")]
        public string Root { get; set; } = "";

        [Display(Name = "Vollständiger Snapshot alle N Minuten (1–60, Standard 5)")]
        public int SnapshotMinutes { get; set; } = 5;

        [Display(Name = "Neue Datei jede Stunde (aus = eine Datei je CME-Handelstag)")]
        public bool HourlyFiles { get; set; } = true;

        [Display(Name = "Lücke ab Sekunden ohne Orderbuch-Änderung (5–600, Standard 30)")]
        public int GapSeconds { get; set; } = 30;

        [Display(Name = "Trades mitschreiben (eigener Strom, Tick-Recorder unberührt)")]
        public bool RecordTrades { get; set; } = true;

        [Display(Name = "Best Bid/Ask mitschreiben")]
        public bool RecordBbo { get; set; } = true;

        private readonly object _timerGate = new();
        private readonly CmeCalendar _cal = new();
        private DepthRecorderCore? _core;
        private FileStream? _lock;
        private Timer? _timer;
        private string _root = "", _rootSource = "", _contract = "", _contractNote = "", _instrument = "", _statusPath = "";
        private string? _front, _rollsUntil, _rollsError, _lastError;
        private SpaceState _space = new(null, SpaceLevel.Unbekannt, "noch nicht geprüft");
        private bool _started, _secondInstance;
        private bool? _replay;
        private int _ticks;

        public FobDepthRecorder() : base(true) { DenyToChangePanel = true; }

        protected override void OnCalculate(int bar, decimal value)
        {
            if (_started || bar < CurrentBar - 1) return;   // erst nach dem historischen Rechenlauf (letzte Kerze)
            _started = true;
            try { Start(); } catch (Exception ex) { _lastError = "Start: " + ex.Message; }
        }

        private void Start()
        {
            var ticks = TickRoot.Resolve(null);   // derselbe Tick-Ordner wie der FOB Tick-Recorder (liest nur)
            if (!string.IsNullOrWhiteSpace(Root)) { _root = Root.Trim(); _rootSource = "Recorder-Einstellung"; }
            else { _root = Path.Combine(ticks.Root, "depth"); _rootSource = "Tick-Ordner (" + ticks.Source + ") + \\depth"; }
            // Ein Ordner je MONATSKONTRAKT wie beim Tick-Recorder; Endloskontrakt → „<Name>_endlos“, Wiedergabe → „…_replay“.
            var raw = InstrumentInfo?.Instrument ?? "unbekannt";
            _instrument = raw;
            var root3 = new string(raw.TakeWhile(char.IsLetter).ToArray());
            root3 = root3.Length > 1 && "FGHJKMNQUVXZ".Contains(char.ToUpperInvariant(root3[^1])) && raw.Length > root3.Length && char.IsDigit(raw[root3.Length]) ? root3[..^1] : root3;
            var rolls = LoadRolls();
            var today = _cal.TradingDay(DateTime.UtcNow);
            _front = rolls?.Front(root3, today)?.Code;
            _rollsUntil = rolls?.ValidUntil.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (FuturesContract.TryParse(raw, root3, today, out var fc))
            {
                _contract = fc.Code;
                _contractNote = _front is null ? "Monatskontrakt (Front laut CME-Rollkalender nicht bestimmbar)"
                    : fc.Code == _front ? "Monatskontrakt = Front laut CME-Rollkalender"
                    : $"Monatskontrakt, aber NICHT Front laut CME-Rollkalender (Front: {_front})";
            }
            else { _contract = TickPaths.Safe(raw) + "_endlos"; _contractNote = $"KEIN Monatskontrakt („{raw}“) – Kontrakte über den Roll gemischt; für saubere Daten den Monatskontrakt-Chart verwenden"; }
            _replay = ReplayState();
            if (_replay != false) _contract += "_replay";   // Wiedergabe oder unbekannt: nie mit Live-Daten mischen
            Directory.CreateDirectory(_root);
            CheckSpace();
            try { _lock = new FileStream(Path.Combine(_root, $"depth-recorder-{TickPaths.Safe(_contract)}.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { _secondInstance = true; }   // zweite Instanz auf demselben Kontrakt schreibt nicht
            _statusPath = Path.Combine(_root, $"depth-status-{TickPaths.Safe(_contract)}{(_secondInstance ? ".zweite-instanz" : "")}.json");
            if (!_secondInstance)
            {
                var range = Playback();
                _core = new DepthRecorderCore(new DepthCoreOptions
                {
                    Root = _root,
                    Contract = _contract,
                    Instrument = raw,
                    Exchange = InstrumentInfo?.Exchange ?? "",
                    TickSize = InstrumentInfo?.TickSize ?? 0m,
                    Mode = _replay == false ? "live" : _replay == true ? "replay" : "unknown",
                    PlaybackFromUtc = range?.From,
                    PlaybackToUtc = range?.To,
                    RecorderVersion = RecorderVersion,
                    HourlyFiles = HourlyFiles,
                    SnapshotInterval = TimeSpan.FromMinutes(Math.Clamp(SnapshotMinutes, 1, 60)),
                    GapThreshold = TimeSpan.FromSeconds(Math.Clamp(GapSeconds, 5, 600)),
                    RecordTrades = RecordTrades,
                    RecordBbo = RecordBbo,
                    TradingDay = _cal.TradingDay,
                }, TakeSnapshot, null, () => UtcTime);
                _core.SetPaused(Stopped);
                _core.Start();
            }
            _timer = new Timer(_ => OnTimer(), null, 1000, 1000);
        }

        /// <summary>Eingebetteter CME-Rollkalender (beim Build aus config/calendars/cme-equity-rolls.json), nur für den Status.</summary>
        private RollCalendar? LoadRolls()
        {
            try
            {
                using var s = typeof(FobDepthRecorder).Assembly.GetManifestResourceStream("cme-equity-rolls.json");
                if (s is null) { _rollsError = "Rollkalender nicht eingebettet"; return null; }
                using var r = new StreamReader(s);
                return RollCalendar.Parse(r.ReadToEnd(), "eingebettet");
            }
            catch (Exception ex) { _rollsError = "Rollkalender: " + ex.Message; return null; }
        }

        private IMarketDataModeProvider? ModeProvider()
        {
            try { return DataProvider?.OnlineDataProvider as IMarketDataModeProvider ?? DataProvider?.GetService<IMarketDataModeProvider>(); }
            catch (Exception) { return null; }
        }

        /// <summary>true = ATAS-Wiedergabe, false = echter Datenfeed, null = nicht feststellbar (wird wie Wiedergabe behandelt).</summary>
        private bool? ReplayState()
        {
            try { return ModeProvider()?.IsReplay; } catch (Exception) { return null; }
        }

        private MarketDataPlaybackRange? Playback()
        {
            try { return ModeProvider()?.PlaybackRange; } catch (Exception) { return null; }
        }

        /// <summary>Vollständiges Buch, genau wie ATAS es liefert (Menge ≤ 0 verwirft der Kern). Fehler → Kern schreibt „nicht verfügbar“.</summary>
        private BookSnapshot? TakeSnapshot()
        {
            var src = MarketDepthInfo;
            if (src is null) return null;
            var bids = new List<BookLevel>();
            var asks = new List<BookLevel>();
            foreach (var d in src.GetMarketDepthSnapshot() ?? Enumerable.Empty<MarketDataArg>())
            {
                if (d is null) continue;
                if (d.DataType == MarketDataType.Bid) bids.Add(new BookLevel(d.Price, d.Volume));
                else if (d.DataType == MarketDataType.Ask) asks.Add(new BookLevel(d.Price, d.Volume));
            }
            DateTime atas;
            try { atas = UtcTime; } catch (Exception) { atas = default; }
            return new BookSnapshot(bids, asks, atas);
        }

        private static DepthInput? ToDepth(MarketDataArg? d) => d?.DataType switch
        {
            MarketDataType.Bid => new DepthInput(false, d.Price, d.Volume, d.Time),
            MarketDataType.Ask => new DepthInput(true, d.Price, d.Volume, d.Time),
            _ => null,
        };

        private static TradeSide Side(TradeDirection d) => d == TradeDirection.Buy ? TradeSide.Buy : d == TradeDirection.Sell ? TradeSide.Sell : TradeSide.Unknown;

        protected override void MarketDepthsChanged(IEnumerable<MarketDataArg> depths)
        {
            // Basis absichtlich NICHT aufrufen: sie ruft je Element MarketDepthChanged auf (IL-Prüfung ATAS 8.0.16) – sonst doppelt.
            var core = _core;
            if (core is null || depths is null) return;
            try
            {
                var list = new List<DepthInput>();
                int ignored = 0;
                foreach (var d in depths) { if (ToDepth(d) is { } x) list.Add(x); else ignored++; }
                if (ignored > 0) core.NoteIgnored(ignored);
                core.OnDepth(list);
            }
            catch (Exception ex) { _lastError = "Orderbuch: " + ex.Message; }
        }

        protected override void MarketDepthChanged(MarketDataArg depth)
        {
            // Nur falls ATAS diesen Einzelweg direkt nutzt (die Basis von MarketDepthsChanged wird oben nicht aufgerufen).
            var core = _core;
            if (core is null) return;
            try { if (ToDepth(depth) is { } x) core.OnDepth(new[] { x }); else core.NoteIgnored(); }
            catch (Exception ex) { _lastError = "Orderbuch: " + ex.Message; }
        }

        protected override void OnNewTrades(IEnumerable<MarketDataArg> trades)
        {
            // Basis absichtlich NICHT aufrufen: sie ruft je Element OnNewTrade auf – so bleibt ein ATAS-Paket ein Paket.
            var core = _core;
            if (core is null || trades is null || !RecordTrades) return;
            try
            {
                var list = new List<TradeInput>();
                int ignored = 0;
                foreach (var t in trades)
                    if (t is not null && t.DataType == MarketDataType.Trade && t.Volume > 0) list.Add(new TradeInput(Side(t.Direction), t.Price, t.Volume, t.Time));
                    else ignored++;
                if (ignored > 0) core.NoteIgnored(ignored);
                core.OnTrades(list);
            }
            catch (Exception ex) { _lastError = "Trades: " + ex.Message; }
        }

        protected override void OnNewTrade(MarketDataArg trade)
        {
            var core = _core;
            if (core is null || !RecordTrades) return;
            try
            {
                if (trade is not null && trade.DataType == MarketDataType.Trade && trade.Volume > 0)
                    core.OnTrades(new[] { new TradeInput(Side(trade.Direction), trade.Price, trade.Volume, trade.Time) });
                else core.NoteIgnored();
            }
            catch (Exception ex) { _lastError = "Trades: " + ex.Message; }
        }

        protected override void OnBestBidAskChanged(MarketDataArg depth)
        {
            var core = _core;
            if (core is null || depth is null || !RecordBbo) return;
            try
            {
                if (depth.DataType == MarketDataType.Bid || depth.DataType == MarketDataType.Ask)
                    core.OnBbo(new BboInput(depth.DataType == MarketDataType.Ask, depth.Price, depth.Volume, depth.Time));
                else core.NoteIgnored();
            }
            catch (Exception ex) { _lastError = "BBO: " + ex.Message; }
        }

        protected override void OnDataProviderChanged(IIndicatorDataProvider? oldDataProvider, IIndicatorDataProvider? newDataProvider)
        {
            base.OnDataProviderChanged(oldDataProvider, newDataProvider);   // Pflicht: die Basis meldet die Ereignisse (Orderbuch/BBO/Trades) an
            _core?.OnProviderChanged();
        }

        private void OnTimer()
        {
            if (!Monitor.TryEnter(_timerGate)) return;   // kein Überlappen langsamer Durchläufe
            try
            {
                _core?.OnTimer();
                if (++_ticks % 5 == 0)
                {
                    CheckSpace();
                    _core?.SetPaused(Stopped);
                    WriteStatus();
                }
            }
            catch (Exception ex) { _lastError = "Timer: " + ex.Message; }
            finally { Monitor.Exit(_timerGate); }
        }

        private bool Stopped => _space.Level == SpaceLevel.Stopp;

        private void CheckSpace()
        {
            bool was = Stopped;
            _space = TickSpace.Check(TickSpace.Free(_root), was);
            if (Stopped && !was) _lastError = "Speicher: " + _space.Text;
        }

        private void WriteStatus()
        {
            if (string.IsNullOrEmpty(_statusPath)) return;
            var status = new
            {
                recorder = "FOB Depth-Recorder", version = RecorderVersion, updatedUtc = DateTime.UtcNow, instrument = _instrument, contract = _contract,
                contractNote = _contractNote, frontContract = _front, rollCalendarUntil = _rollsUntil, rollCalendarError = _rollsError,
                secondInstance = _secondInstance, root = _root, rootSource = _rootSource,
                space = new { level = _space.Level.ToString(), freeBytes = _space.FreeBytes, text = _space.Text },
                settings = new { snapshotMinutes = SnapshotMinutes, hourlyFiles = HourlyFiles, gapSeconds = GapSeconds, recordTrades = RecordTrades, recordBbo = RecordBbo },
                core = _core?.Status(),
                lastError = _lastError,
            };
            DepthRecorderCore.WriteJsonAtomic(_statusPath, status);
        }

        protected override void OnDispose()
        {
            try
            {
                _timer?.Dispose(); _timer = null;
                _core?.Dispose();
                lock (_timerGate) WriteStatus();
                _core = null;
                _lock?.Dispose(); _lock = null;
            }
            catch (Exception) { }
            base.OnDispose();
        }
    }
}
