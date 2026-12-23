using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ATAS.Indicators;
using TradingBot.TickStore;
using TradeDirection = ATAS.Indicators.TradeDirection;
using MarketDataType = ATAS.Indicators.MarketDataType;

namespace FobTicks
{
    /// <summary>
    /// „FOB Tick-Recorder (nur lesend)“ – baut lokal eine Nasdaq-Tickdatenbank (Zeit, Preis, Menge, Aggressor).
    ///
    /// NUR LESEND: ein <see cref="Indicator"/>, keine Order-/Konto-API, kein Netzwerk. Nutzt ausschließlich öffentliche ATAS-Indikator-API:
    ///  - live: <c>OnNewTrade</c> (nur echte Trades, DataType = Trade);
    ///  - Historie: <c>RequestForCumulativeTrades</c> / <c>OnCumulativeTradesResponse</c>; gespeichert werden die Einzelticks
    ///    (<c>CumulativeTrade.Ticks</c>). Liefert der Feed keine Einzelticks, wird nichts erfunden – nur gezählt.
    ///  - Feed-Tiefe: <c>DataProvider.OnlineDataProvider.GetCumulativeTradesMaxDepth/SessionLimit</c> (im Status sichtbar).
    /// Der ATAS-Cache wird NICHT gelesen. Daten bleiben lokal, nie im Repo. Ordner wie im Backend: <see cref="TickRoot.Resolve"/>
    /// (Einstellung → FOB_TICKS → %APPDATA%\FOB\fob-local.json → %USERPROFILE%\FOB-Ticks).
    /// Speicherschutz: unter 5 GB frei wird nichts mehr geschrieben (Lücke bleibt sichtbar), unter 20 GB Warnung. Nichts wird gelöscht.
    /// Wiederaufnahme, Lücken, Duplikate, Speicher: Kern <c>TradingBot.TickStore</c> (eingebaut, getestet).
    /// </summary>
    [DisplayName("FOB Tick-Recorder (nur lesend)")]
    public class FobTickRecorder : Indicator
    {
        public const string RecorderVersion = "1.3.3";

        [Display(Name = "Speicherordner (leer = gemeinsamer Ordner aus START-TRADING-DEMO / %APPDATA%\\FOB\\fob-local.json)")]
        public string Root { get; set; } = "";

        // 1.3.2: neuer Einstellungsname, damit gespeicherte Arbeitsbereiche (alter Wert 2) den neuen Standard bekommen.
        [Display(Name = "Historie nachladen: Handelstage (inkl. heute, 0 = aus; Standard 5 = volle Feed-Tiefe von 7 Tagen)")]
        public int HistoryTradingDays { get; set; } = 5;

        [Display(Name = "Live-Lücken automatisch nachladen ab Sekunden ohne Trade in der Handelszeit (0 = aus)")]
        public int LiveGapSeconds { get; set; } = 120;

        [Display(Name = "Historie: Stückgröße in Minuten")]
        public int ChunkMinutes { get; set; } = 60;

        [Display(Name = "Live mitschreiben")]
        public bool RecordLive { get; set; } = true;

        private readonly object _gate = new();
        private readonly CmeCalendar _cal = new();
        private readonly Queue<BackfillRange> _plan = new();
        private readonly Dictionary<int, BackfillRange> _pending = new();
        private readonly List<object> _requests = new();
        private readonly List<object> _merges = new();
        private Dictionary<string, object>? _feed;
        private TickPartWriter? _live;
        private FileStream? _lock;
        private Timer? _timer;
        private string _root = "", _rootSource = "", _contract = "";
        private SpaceState _space = new(null, SpaceLevel.Unbekannt, "noch nicht geprüft");
        private long _droppedLive;
        private DateTime _lastLiveUtc = DateTime.MinValue;   // Börsenzeit des letzten Live-Trades bzw. Startzeit des Nachladens (Lückenerkennung)
        private long _liveGaps; private object? _lastLiveGap;
        private string _contractNote = "";
        private string? _front, _rollsUntil, _rollsError;
        private DateTime? _pausedSinceUtc;
        private bool _started, _secondInstance, _merging;
        private bool? _replay;
        private long _histTicks, _histNoTicks, _histEmpty, _histOlder;
        private string? _lastError;
        private DateOnly? _liveDay;
        private DateTime _earliest = DateTime.MinValue;

        public FobTickRecorder() : base(true) { DenyToChangePanel = true; }

        protected override void OnCalculate(int bar, decimal value)
        {
            if (_started || bar < CurrentBar - 1) return;   // erst nach dem historischen Rechenlauf (letzte Kerze)
            _started = true;
            try { Start(); } catch (Exception ex) { _lastError = "Start: " + ex.Message; }
        }

        private void Start()
        {
            var where = TickRoot.Resolve(Root);
            _root = where.Root; _rootSource = where.Source;
            // Ein Ordner je MONATSKONTRAKT (MNQZ6, MNQH7 …) – alte und neue Kontrakte nie gemischt. Ein Endloskontrakt („MNQ“) verkettet mehrere
            // Kontrakte über den Roll: er bekommt einen eigenen, klar markierten Ordner „<Name>_endlos“ und nie den Ordner eines Monatskontrakts.
            var raw = InstrumentInfo?.Instrument ?? "unbekannt";
            var root3 = new string(raw.TakeWhile(char.IsLetter).ToArray());
            root3 = root3.Length > 1 && "FGHJKMNQUVXZ".Contains(char.ToUpperInvariant(root3[^1])) && raw.Length > root3.Length && char.IsDigit(raw[root3.Length]) ? root3[..^1] : root3;
            var rolls = LoadRolls();
            _front = rolls?.Front(root3, _cal.TradingDay(DateTime.UtcNow))?.Code;
            _rollsUntil = rolls?.ValidUntil.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (FuturesContract.TryParse(raw, root3, _cal.TradingDay(DateTime.UtcNow), out var fc))
            {
                _contract = fc.Code;
                _contractNote = _front is null ? "Monatskontrakt (Front laut CME-Rollkalender nicht bestimmbar)"
                    : fc.Code == _front ? "Monatskontrakt = Front laut CME-Rollkalender"
                    : $"Monatskontrakt, aber NICHT Front laut CME-Rollkalender (Front: {_front}) – Daten bleiben getrennt im Ordner {fc.Code}";
            }
            else { _contract = TickPaths.Safe(raw) + "_endlos"; _contractNote = $"KEIN Monatskontrakt („{raw}“) – eigener Ordner, Kontrakte über den Roll gemischt; für saubere Daten den Monatskontrakt-Chart verwenden"; }
            Directory.CreateDirectory(_root);
            CheckSpace();
            try
            {
                _lock = new FileStream(Path.Combine(_root, $"recorder-{TickPaths.Safe(_contract)}.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) { _secondInstance = true; }   // zweite Instanz auf demselben Instrument schreibt nicht
            _replay = ReplayState();
            if (_replay != false)
            {
                // Wiedergabe oder unbekannt: nie mit echten Live-Daten mischen – eigener Ordner „<Instrument>_replay“, kein Nachladen.
                _contract += "_replay";
            }
            if (!_secondInstance)
            {
                _live = new TickPartWriter(_root, _contract, _replay == false ? "live" : "replay", _cal);
                ReadFeed();
                if (HistoryTradingDays > 0 && _replay == false)
                {
                    var planNow = DateTime.UtcNow;
                    var plan = TickStorage.PlanBackfill(_root, _contract, _cal, planNow, HistoryTradingDays, _earliest, TimeSpan.FromMinutes(Math.Max(5, ChunkMinutes)));
                    lock (_gate) foreach (var r in plan) _plan.Enqueue(r);
                    // 1.3.3: Das Nachladen reicht bis zum Start. Bezugspunkt der Live-Lückenerkennung ist daher der Start – auch wenn
                    // vor dem ersten Live-Trade die Verbindung abbricht (Start in der Tagespause, Abbruch, erster Trade Stunden später).
                    _lastLiveUtc = planNow;
                }
                MergeOldDays();
                RequestNext();
            }
            _timer = new Timer(_ => OnTimer(), null, 5000, 5000);
        }

        /// <summary>Eingebetteter CME-Rollkalender (beim Build aus config/calendars/cme-equity-rolls.json).</summary>
        private RollCalendar? LoadRolls()
        {
            try
            {
                using var s = typeof(FobTickRecorder).Assembly.GetManifestResourceStream("cme-equity-rolls.json");
                if (s is null) { _rollsError = "Rollkalender nicht eingebettet"; return null; }
                using var r = new StreamReader(s);
                return RollCalendar.Parse(r.ReadToEnd(), "eingebettet");
            }
            catch (Exception ex) { _rollsError = "Rollkalender: " + ex.Message; return null; }
        }

        /// <summary>true = ATAS-Wiedergabe, false = echter Datenfeed, null = nicht feststellbar (wird wie Wiedergabe behandelt).</summary>
        private bool? ReplayState()
        {
            try
            {
                var m = DataProvider?.OnlineDataProvider as IMarketDataModeProvider ?? DataProvider?.GetService<IMarketDataModeProvider>();
                return m?.IsReplay;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Historientiefe des aktiven Datenfeeds je Modus (offizielle API). Der Modus der eigenen Anfrage begrenzt den Nachlade-Plan.</summary>
        private void ReadFeed()
        {
            var feed = new Dictionary<string, object>();
            try
            {
                var p = DataProvider?.OnlineDataProvider;
                if (p is null) { feed["fehler"] = "kein OnlineDataProvider"; _feed = feed; return; }
                foreach (CumulativeTradesMode m in Enum.GetValues(typeof(CumulativeTradesMode)))
                    feed[m.ToString()] = new { maxDepthHours = Math.Round(p.GetCumulativeTradesMaxDepth(m).TotalHours, 1), sessionLimit = p.GetCumulativeTradesSessionLimit(m) };
                var probe = NewRequest(DateTime.UtcNow.AddHours(-1), DateTime.UtcNow);
                var depth = p.GetCumulativeTradesMaxDepth(probe.Mode);
                feed["anfrageModus"] = probe.Mode.ToString();
                if (depth > TimeSpan.Zero && depth < TimeSpan.FromDays(3650)) _earliest = DateTime.UtcNow - depth;
            }
            catch (Exception ex) { feed["fehler"] = ex.Message; }
            _feed = feed;
        }

        // Anfrage ohne Volumenfilter (min/max 0) – wie die ATAS-Beispielindikatoren für große Trades.
        private static CumulativeTradesRequest NewRequest(DateTime from, DateTime to) => new(from, to, 0, 0);

        private void RequestNext()
        {
            BackfillRange r;
            lock (_gate)
            {
                if (_pending.Count > 0 || _plan.Count == 0 || Stopped) return;   // kein Nachladen bei vollem Laufwerk
                r = _plan.Dequeue();
            }
            try
            {
                var req = NewRequest(r.FromUtc, r.ToUtc);
                lock (_gate) _pending[req.RequestId] = r;
                RequestForCumulativeTrades(req);
            }
            catch (Exception ex) { _lastError = "Anfrage: " + ex.Message; }
        }

        protected override void OnCumulativeTradesResponse(CumulativeTradesRequest request, IEnumerable<CumulativeTrade> cumulativeTrades)
        {
            BackfillRange? r;
            lock (_gate) { if (_pending.Remove(request.RequestId, out var x)) r = x; else r = null; }
            if (r is null) return;   // fremde Anfrage (z. B. anderer Indikator) – ignorieren
            long ticks = 0, noTicks = 0, older = 0;
            try
            {
                var list = new List<Tick>();
                foreach (var ct in cumulativeTrades ?? Enumerable.Empty<CumulativeTrade>())
                {
                    if (ct.Ticks is null || ct.Ticks.Count == 0) { noTicks++; continue; }
                    foreach (var t in ct.Ticks)
                    {
                        if (t.DataType != MarketDataType.Trade && t.Volume <= 0) continue;
                        // Seite je Einzeltick; fehlt sie, gilt die Seite des kumulierten Trades (eine aggressive Order). Sonst Unknown.
                        var side = Side(t.Direction);
                        if (side == Aggressor.Unknown) side = Side(ct.Direction);
                        list.Add(Tick.Utc(t.Time, t.Price, t.Volume, side));
                    }
                }
                list = list.OrderBy(t => t.TimeUtc).ToList();   // stabil: gleiche Zeitstempel behalten die Feed-Reihenfolge
                if (list.Count > 0 && Stopped) { lock (_gate) _plan.Enqueue(r); list.Clear(); }   // Laufwerk voll: Bereich später erneut anfragen
                if (list.Count > 0)
                    using (var w = new TickPartWriter(_root, _contract, "hist", _cal))
                    {
                        foreach (var t in list) if (w.Add(t) == AddResult.Written) ticks++; else older++;
                    }
            }
            catch (Exception ex) { _lastError = "Antwort: " + ex.Message; }
            lock (_gate)
            {
                _histTicks += ticks; _histNoTicks += noTicks; _histOlder += older;
                if (ticks == 0) _histEmpty++;
                _requests.Add(new { day = TickPaths.Key(r.Day), from = r.FromUtc, to = r.ToUtc, why = r.Reason, ticks, ohneEinzelticks = noTicks });
                if (_requests.Count > 200) _requests.RemoveAt(0);
            }
            RequestNext();
            bool done;
            lock (_gate) done = _plan.Count == 0 && _pending.Count == 0;
            if (done) MergeOldDays(includeToday: true);
        }

        private static Aggressor Side(TradeDirection d) => d == TradeDirection.Buy ? Aggressor.Buy : d == TradeDirection.Sell ? Aggressor.Sell : Aggressor.Unknown;

        protected override void OnNewTrade(MarketDataArg trade)
        {
            if (!RecordLive || _live is null || trade.DataType != MarketDataType.Trade) return;
            if (Stopped) { Interlocked.Increment(ref _droppedLive); return; }   // Laufwerk fast voll: nicht schreiben, Lücke bleibt sichtbar
            try
            {
                var t = Tick.Utc(trade.Time, trade.Price, trade.Volume, Side(trade.Direction));
                _live.Add(t);
                // 1.3.2: Feed-Ausfall während der Handelszeit (> LiveGapSeconds ohne Trade) → genau diesen Bereich aus der ATAS-Historie nachladen.
                // Abgearbeitet vom Timer (RequestNext, alle 5 s); nach dem letzten Teil wird der laufende Tag zusammengeführt (wie beim Start).
                var prev = _lastLiveUtc;
                if (t.TimeUtc > prev) _lastLiveUtc = t.TimeUtc;
                if (LiveGapSeconds > 0 && _replay == false && prev != DateTime.MinValue)
                {
                    var gaps = TickStorage.LiveGap(prev, t.TimeUtc, _cal, LiveGapSeconds);
                    if (gaps.Count > 0)
                        lock (_gate)
                        {
                            foreach (var g in gaps) _plan.Enqueue(g);
                            _liveGaps += gaps.Count;
                            _lastLiveGap = new { fromUtc = gaps[0].FromUtc, toUtc = gaps[^1].ToUtc, seconds = Math.Round((gaps[^1].ToUtc - gaps[0].FromUtc).TotalSeconds), erkanntUtc = DateTime.UtcNow };
                        }
                }
                var day = _cal.TradingDay(t.TimeUtc);
                if (_liveDay is { } d && d != day) { _live.CloseFile(); MergeOldDays(); }   // Tageswechsel: Vortag abschließen
                _liveDay = day;
            }
            catch (Exception ex) { _lastError = "Live: " + ex.Message; }
        }

        /// <summary>Alle Tage mit offenen Teil-Dateien zusammenführen (im Hintergrund, einer nach dem anderen). Der laufende Tag nur auf Wunsch.</summary>
        private void MergeOldDays(bool includeToday = false)
        {
            if (Stopped) return;   // Zusammenführen braucht Platz für die Tagesdatei
            lock (_gate) { if (_merging) return; _merging = true; }
            Task.Run(() =>
            {
                try
                {
                    var today = _cal.TradingDay(DateTime.UtcNow);
                    var partsRoot = Path.Combine(TickPaths.ContractDir(_root, _contract), "parts");
                    if (!Directory.Exists(partsRoot)) return;
                    foreach (var dir in Directory.GetDirectories(partsRoot).OrderBy(d => d, StringComparer.Ordinal))
                    {
                        if (!DateOnly.TryParseExact(Path.GetFileName(dir), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
                        if (day == today && !includeToday) continue;
                        _live?.Flush();
                        var m = TickDayMerger.Merge(_root, _contract, day, _cal, DateTime.UtcNow);
                        lock (_gate)
                        {
                            _merges.Add(new { day = m.Day, m.Status, m.Count, gaps = m.Gaps.Count, m.Duplicates, m.Conflicts, m.CoveragePct });
                            if (_merges.Count > 50) _merges.RemoveAt(0);
                        }
                    }
                }
                catch (Exception ex) { _lastError = "Zusammenführen: " + ex.Message; }
                finally { lock (_gate) _merging = false; }
            });
        }

        private void OnTimer()
        {
            try
            {
                _live?.Flush();
                CheckSpace();
                RequestNext();   // nur wenn keine Anfrage offen ist
                WriteStatus();
            }
            catch (Exception ex) { _lastError = "Status: " + ex.Message; }
        }

        private bool Stopped => _space.Level == SpaceLevel.Stopp;

        private void CheckSpace()
        {
            bool was = Stopped;
            _space = TickSpace.Check(TickSpace.Free(_root), was);
            if (Stopped && !was) { _pausedSinceUtc = DateTime.UtcNow; _lastError = "Speicher: " + _space.Text; }
            if (!Stopped && was) { _pausedSinceUtc = null; RequestNext(); }
        }

        private void WriteStatus()
        {
            if (string.IsNullOrEmpty(_root)) return;
            object status;
            lock (_gate)
                status = new
                {
                    recorder = "FOB Tick-Recorder", version = RecorderVersion, updatedUtc = DateTime.UtcNow, instrument = _contract, contractNote = _contractNote, frontContract = _front, rollCalendarUntil = _rollsUntil, rollCalendarError = _rollsError,
                    secondInstance = _secondInstance, root = _root, rootSource = _rootSource,
                    space = new { level = _space.Level.ToString(), freeBytes = _space.FreeBytes, text = _space.Text, pausedSinceUtc = _pausedSinceUtc, droppedLive = Interlocked.Read(ref _droppedLive) },
                    mode = _replay == false ? "live" : _replay == true ? "wiedergabe" : "unbekannt (wie Wiedergabe behandelt)",
                    live = new { enabled = RecordLive, written = _live?.Written ?? 0, older = _live?.Older ?? 0, lastUtc = _live?.LastUtc, file = _live?.CurrentFile is { } f ? Path.GetFileName(f) : null },
                    hist = new { planned = _plan.Count, pending = _pending.Count, ticks = _histTicks, emptyResponses = _histEmpty, withoutTicks = _histNoTicks, older = _histOlder, earliestUtc = _earliest == DateTime.MinValue ? (DateTime?)null : _earliest, recent = _requests.TakeLast(20).ToList(), liveGaps = _liveGaps, lastLiveGap = _lastLiveGap, historyTradingDays = HistoryTradingDays, liveGapSeconds = LiveGapSeconds },
                    feed = _feed, merges = _merges.TakeLast(20).ToList(), lastError = _lastError,
                };
            var path = Path.Combine(_root, "recorder-status.json");
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(status, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, path, true);
        }

        protected override void OnDispose()
        {
            try
            {
                _timer?.Dispose(); _timer = null;
                _live?.Dispose(); _live = null;
                WriteStatus();
                _lock?.Dispose(); _lock = null;
            }
            catch (Exception) { }
            base.OnDispose();
        }
    }
}
