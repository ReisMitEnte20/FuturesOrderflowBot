using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using ATAS.Indicators;
using ATAS.Indicators.Technical;
using TradeDirection = ATAS.Indicators.TradeDirection;
using MarketDataType = ATAS.Indicators.MarketDataType;

namespace OrderFlowTools
{
    /// <summary>
    /// NUR-LESENDE ATAS-Live-Bridge „OF Live Bridge (read-only)“.
    ///
    /// Ein <see cref="Indicator"/> (keine ChartStrategy) – es wird KEINE Order-/Konto-API benutzt (kein TradingManager,
    /// keine Portfolio-/Order-Methoden). Die Bridge liest dieselben, im Recorder (proto-2c) bereits bewährten SDK-Callbacks und
    /// sendet sie als NDJSON an das lokale Backend (TCP, ausschließlich 127.0.0.1). Aufnahme-/Archivpfad des Recorders bleibt
    /// unverändert – beide Indikatoren sind unabhängig.
    ///
    /// Nachrichten (Schema atas-live-1): hello, trade, bbo, dom, domSnapshot, cum (new/update), bar (closed/laufend), hb.
    /// Version 2 ergänzt für den Wertevergleich: inst (Konfiguration einer gleich konfigurierten ZWEITEN Instanz eines
    /// ATAS-Indikators: gewünscht und tatsächlich wirksam), ind (Wert dieser Instanz je Kerze, offen/geschlossen), reset (ATAS
    /// rechnet neu, z. B. Rücksprung/Neustart im Replay) und an jeder Kerze ns (ATAS-Sessionbeginn laut IsNewSession).
    /// Die Originalinstanzen im Chart sind über die öffentliche API nicht lesbar – die zweite Instanz ist ausdrücklich KEIN Originalwert.
    /// Version 4 (Standard-Build): ausschließlich dokumentierte Wege – siehe OrderFlowLiveBridge.Documented.cs. Der Inventar-/Private-
    /// Felder-Teil (OrderFlowLiveBridge.Inventory.cs) ist nur mit BRIDGE_UNDOCUMENTED übersetzt und hier NICHT enthalten.
    /// Verlorene Ereignisse werden gezählt (Puffer voll oder Backend nicht verbunden) und im Heartbeat gemeldet – nie still.
    /// </summary>
    [DisplayName("OF Live Bridge (read-only)")]
    public partial class OrderFlowLiveBridge : Indicator
    {
        public const string Schema = "atas-live-1";
        public const string BridgeVersion = "OF Live Bridge 4";

        [Display(Name = "Backend-Port (nur 127.0.0.1)")]
        public int Port { get; set; } = 5036;

        [Display(Name = "Kerzen (OHLC/Delta/Footprint) senden")]
        public bool SendBars { get; set; } = true;

        [Display(Name = "Laufende Kerze alle n ms senden (0 = nur geschlossene)")]
        public int CurrentBarIntervalMs { get; set; } = 1000;

        [Display(Name = "Vergleich: zweite Instanzen (VWAP, CVD, Delta, Super Trend, Imbalance Ratio, OFK) wie im Workspace konfiguriert senden")]
        public bool SendTwins { get; set; } = true;

        [Display(Name = "Vergleich: geschlossene Kerzen der laufenden Session beim Verbinden nachsenden (ohne Footprint)")]
        public bool SendSessionHistory { get; set; } = true;

        // Einstellungen der ORIGINALinstanzen aus dem gespeicherten Workspace Trading321.ws (26.11.2026 17:33): „VWAP/TWAP“ ist in
        // MNQ 1m, 5m und 4RXV identisch konfiguriert; „CVD - Cumulative Volume Delta“ liegt nur im MNQ 5m Chart. Werte wörtlich wie
        // serialisiert (ATAS-Enums ohne Groß-/Kleinschreibung).
        internal static readonly (string Key, string Value)[] VwapWorkspaceSettings =
        {
            ("Type", "daily"), ("TWAPMode", "vwap"), ("VolumeMode", "total"), ("Period", "300"), ("Days", "20"), ("ResetOnSession", "false"),
            ("AllowCustomStartPoint", "false"), ("SavePoint", "false"), ("StartBar", "0"), ("CustomSessionStart", "00:00:00"),
            ("CustomSessionEnd", "23:59:59"), ("ShowFirstPeriod", "false"), ("VWAPOnly", "true"), ("StDev", "1.0"), ("StDev1", "2.0"), ("StDev2", "3.0"),
        };
        internal static readonly (string Key, string Value)[] CvdWorkspaceSettings =
        {
            ("Mode", "candles"), ("SessionDeltaMode", "false"), ("SessionCumDeltaMode", "defaultSession"), ("CustomSessionStart", "00:00:00"),
            ("UseScale", "false"), ("ChangeSize", "0"),
        };

        private sealed class Twin
        {
            public string Id, Source, Label, Charts;
            public int[] Series = Array.Empty<int>();
            public Indicator Ind;
            public (string Key, string Value)[] Wanted;
            public readonly List<string> Failed = new();
        }
        private readonly List<Twin> _twins = new();
        private volatile bool _needHistory = true;
        private DateTime _lastTradeMarket;      // Marktzeit des zuletzt bekannten Trades = Zeitpunkt, zu dem eine Nachricht bekannt war

        private const int QueueCapacity = 200_000;
        private BlockingCollection<string> _queue;
        private Thread _sender;
        private volatile bool _running;
        private volatile bool _connected;
        private readonly string _sessionId = Guid.NewGuid().ToString("N");
        private long _seq;
        private readonly ConcurrentDictionary<string, long> _drops = new();
        private readonly ConcurrentDictionary<string, long> _sent = new();
        private readonly Dictionary<CumulativeTrade, long> _cumIds = new(ReferenceEqualityComparer.Instance);
        private long _cumIdSeq;
        private volatile bool _realtime;          // ab dem ersten Trade-Callback (historischer Rechenlauf feuert keine Trades)
        private int _lastSentClosedBar = -1;
        private long _lastCurrentBarSentTicks;

        public OrderFlowLiveBridge() : base(true)
        {
            DenyToChangePanel = true;
            // Zweite Instanzen: ATAS rechnet sie selbst auf denselben Chartkerzen (Kind-Indikatoren über Add).
            AddDocumentedTwins();
            foreach (var t in _twins) { HideTwinSeries(t.Ind); Add(t.Ind); }
        }

        private static Twin MakeTwin(string id, Indicator ind, (string Key, string Value)[] wanted, string label, string charts, int[] series)
        {
            var t = new Twin { Id = id, Ind = ind, Wanted = wanted, Label = label, Charts = charts, Series = series,
                Source = "Trading321.ws (27.11.2026 06:13) · MNQ " + charts + " · " + label + " (Original nicht lesbar)" };
            foreach (var (k, v) in wanted)
            {
                var pi = ind.GetType().GetProperty(k, BindingFlags.Public | BindingFlags.Instance);
                if (pi == null || !pi.CanWrite) { t.Failed.Add(k + ": Eigenschaft fehlt"); continue; }
                try { pi.SetValue(ind, ConvertSetting(v, pi.PropertyType)); }
                catch (Exception e) { t.Failed.Add(k + ": " + e.GetType().Name); }
            }
            return t;
        }

        private static object ConvertSetting(string v, Type ty)
        {
            if (ty.IsEnum) return Enum.Parse(ty, v, true);
            if (ty == typeof(TimeSpan)) return TimeSpan.Parse(v, CultureInfo.InvariantCulture);
            if (ty == typeof(bool)) return bool.Parse(v);
            if (ty == typeof(int)) return int.Parse(v, CultureInfo.InvariantCulture);
            if (ty == typeof(decimal)) return decimal.Parse(v, CultureInfo.InvariantCulture);
            return Convert.ChangeType(v, ty, CultureInfo.InvariantCulture);
        }

        /// <summary>ATAS rechnet neu (Rücksprung/Neustart im Replay, Einstellungsänderung): Aufzeichnung sauber trennen.</summary>
        protected override void OnRecalculate()
        {
            _lastSentClosedBar = -1;
            _needHistory = true;
            ResetDerived();
            if (_running && _connected) Enqueue("reset", J(("type", "reset"), ("seq", NextSeq()), ("r", Iso(DateTime.UtcNow))));
        }

        // ================= Lebenszyklus =================
        private void StartIfNeeded()
        {
            if (_running) return;
            lock (_drops)
            {
                if (_running) return;
                _queue = new BlockingCollection<string>(QueueCapacity);
                _running = true;
                _sender = new Thread(SenderLoop) { IsBackground = true, Name = "OFLiveBridgeSender" };
                _sender.Start();
            }
        }

        protected override void OnDispose()
        {
            _running = false;
            try { _queue?.CompleteAdding(); } catch { }
            try { _sender?.Join(2000); } catch { }
            base.OnDispose();
        }

        private void SenderLoop()
        {
            var lastHb = Stopwatch.StartNew();
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    client = new TcpClient();
                    client.NoDelay = true;
                    client.Connect(IPAddress.Loopback, Port);     // ausschließlich lokal
                    using var stream = client.GetStream();
                    using var w = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = false, NewLine = "\n" };
                    // Neue Verbindung: Quelle melden, Buch aus frischem Snapshot (alte Level gelten im Backend nicht weiter).
                    w.WriteLine(HelloJson());
                    if (SendTwins) foreach (var t in _twins) w.WriteLine(InstJson(t));
                    w.WriteLine(DomSnapshotJson());
                    _needHistory = true;
                    w.Flush();
                    _connected = true;
                    while (_running)
                    {
                        if (_queue.TryTake(out var line, 200))
                        {
                            w.WriteLine(line);
                            int n = 1;
                            while (n < 5000 && _queue.TryTake(out line)) { w.WriteLine(line); n++; }
                            w.Flush();
                        }
                        if (lastHb.ElapsedMilliseconds >= 1000)
                        {
                            w.WriteLine(HeartbeatJson());
                            w.Flush();
                            lastHb.Restart();
                        }
                    }
                }
                catch (Exception) { /* Backend nicht erreichbar oder Verbindung weg -> erneut versuchen */ }
                finally
                {
                    _connected = false;
                    try { client?.Close(); } catch { }
                }
                if (_running) Thread.Sleep(2000);
            }
        }

        /// <summary>Nicht blockierend einreihen. Ohne Backend-Verbindung oder bei vollem Puffer: zählen, nicht still verwerfen.</summary>
        private void Enqueue(string stream, string json)
        {
            if (!_running) return;
            if (!_connected) { _drops.AddOrUpdate("offline_" + stream, 1, (_, c) => c + 1); return; }
            bool added;
            try { added = _queue.TryAdd(json); } catch (InvalidOperationException) { return; }
            if (added) _sent.AddOrUpdate(stream, 1, (_, c) => c + 1);
            else _drops.AddOrUpdate(stream, 1, (_, c) => c + 1);
        }

        private long NextSeq() => Interlocked.Increment(ref _seq);

        // ================= Markt-Callbacks (SDK, wie im Recorder verifiziert) =================
        protected override void OnNewTrade(MarketDataArg trade)
        {
            StartIfNeeded();
            if (trade.DataType != MarketDataType.Trade) return;
            _realtime = true;
            _lastTradeMarket = trade.Time;
            Enqueue("trade", J(("type", "trade"), ("seq", NextSeq()), ("t", Iso(trade.Time)), ("r", Iso(DateTime.UtcNow)),
                ("p", trade.Price), ("v", trade.Volume), ("d", Aggressor(trade.Direction))));
        }

        protected override void OnCumulativeTrade(CumulativeTrade trade) => Cum(trade, false);
        protected override void OnUpdateCumulativeTrade(CumulativeTrade trade) => Cum(trade, true);

        private void Cum(CumulativeTrade t, bool isUpdate)
        {
            StartIfNeeded();
            long id;
            lock (_cumIds)
            {
                if (!_cumIds.TryGetValue(t, out id))
                {
                    id = ++_cumIdSeq;
                    _cumIds[t] = id;
                    if (_cumIds.Count > 100_000) _cumIds.Clear();
                }
            }
            // Backend ersetzt je id den Stand (volume/tickCount sind kumuliert) – nie aufsummieren.
            Enqueue("cum", J(("type", "cum"), ("seq", NextSeq()), ("id", id), ("ev", isUpdate ? "update" : "new"), ("t", Iso(t.Time)),
                ("p0", t.FirstPrice), ("p1", t.Lastprice), ("v", t.Volume), ("n", t.Ticks?.Count ?? 0), ("d", Aggressor(t.Direction))));
        }

        protected override void OnBestBidAskChanged(MarketDataArg depth)
        {
            StartIfNeeded();
            Enqueue("bbo", J(("type", "bbo"), ("seq", NextSeq()), ("t", Iso(depth.Time)), ("side", depth.IsBid ? "Bid" : depth.IsAsk ? "Ask" : "?"),
                ("p", depth.Price), ("v", depth.Volume)));
        }

        protected override void MarketDepthChanged(MarketDataArg depth) => Dom(depth);
        protected override void MarketDepthsChanged(IEnumerable<MarketDataArg> depths) { foreach (var d in depths) Dom(d); }

        private void Dom(MarketDataArg d)
        {
            StartIfNeeded();
            Enqueue("dom", J(("type", "dom"), ("seq", NextSeq()), ("t", Iso(d.Time)), ("side", d.IsBid ? "Bid" : d.IsAsk ? "Ask" : "?"),
                ("p", d.Price), ("v", d.Volume)));
        }

        // ================= Kerzen der Chartinstanz (GetCandle) =================
        protected override void OnCalculate(int bar, decimal value)
        {
            StartIfNeeded();
            if (!SendBars || !_realtime) { _lastSentClosedBar = Math.Max(_lastSentClosedBar, CurrentBar - 2); return; }
            if (_needHistory && _connected && SendSessionHistory) SendSessionHistoryBars();
            // Geschlossen sind alle Kerzen vor der laufenden (CurrentBar - 1).
            for (int i = _lastSentClosedBar + 1; i <= CurrentBar - 2; i++) SendBar(i, true);
            if (CurrentBar - 2 > _lastSentClosedBar) _lastSentClosedBar = CurrentBar - 2;
            if (CurrentBarIntervalMs > 0)
            {
                long now = DateTime.UtcNow.Ticks;
                if (now - _lastCurrentBarSentTicks >= CurrentBarIntervalMs * TimeSpan.TicksPerMillisecond)
                {
                    _lastCurrentBarSentTicks = now;
                    SendBar(CurrentBar - 1, false);
                }
            }
        }

        /// <summary>Geschlossene Kerzen ab dem letzten ATAS-Sessionbeginn nachsenden (ohne Footprint), damit eigene Werte ab
        /// derselben Grenze rechnen können wie die ATAS-Instanz. Gekennzeichnet mit hist=true.</summary>
        private void SendSessionHistoryBars()
        {
            _needHistory = false;
            int last = CurrentBar - 2, start = last;
            for (int i = last; i >= 0 && last - i < 20000; i--) { start = i; bool ns = false; try { ns = IsNewSession(i); } catch { } if (ns) break; }
            for (int i = start; i <= last; i++) SendBar(i, true, history: true);
            _lastSentClosedBar = Math.Max(_lastSentClosedBar, last);
        }

        private void SendBar(int i, bool closed, bool history = false)
        {
            if (i < 0) return;
            IndicatorCandle c;
            try { c = GetCandle(i); } catch { return; }
            if (c == null) return;
            bool ns = false;
            try { ns = IsNewSession(i); } catch { }
            var sb = new StringBuilder(256);
            sb.Append("{\"type\":\"bar\",\"seq\":").Append(NextSeq()).Append(",\"bar\":").Append(i).Append(",\"closed\":").Append(closed ? "true" : "false")
              .Append(",\"ns\":").Append(ns ? "true" : "false").Append(",\"hist\":").Append(history ? "true" : "false")
              .Append(",\"t\":\"").Append(Iso(c.Time)).Append("\",\"tLast\":\"").Append(Iso(c.LastTime)).Append("\",\"tm\":\"").Append(Iso(KnownAt(c))).Append('"');
            Num(sb, "o", c.Open); Num(sb, "h", c.High); Num(sb, "l", c.Low); Num(sb, "c", c.Close); Num(sb, "v", c.Volume);
            Num(sb, "bid", c.Bid); Num(sb, "ask", c.Ask); Num(sb, "delta", c.Delta); Num(sb, "ticks", c.Ticks); Num(sb, "vwap", c.VWAP);
            Num(sb, "maxDelta", c.MaxDelta); Num(sb, "minDelta", c.MinDelta);
            sb.Append(",\"fp\":[");
            bool first = true;
            IEnumerable<PriceVolumeInfo> levels = null;
            if (!history) { try { levels = c.GetAllPriceLevels(); } catch { levels = null; } }
            if (levels != null)
                foreach (var p in levels)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"p\":").Append(N(p.Price)).Append(",\"b\":").Append(N(p.Bid)).Append(",\"a\":").Append(N(p.Ask)).Append('}');
                }
            sb.Append("]}");
            Enqueue("bar", sb.ToString());
            if (SendTwins) SendTwinValues(i, closed, c, ns, history);
            SendDocumentedValues(i, closed, c, history);
        }

        /// <summary>Werte der zweiten Instanzen für dieselbe Kerze, unmittelbar nach der Kerzennachricht (gleicher Rechenzeitpunkt).</summary>
        private void SendTwinValues(int i, bool closed, IndicatorCandle c, bool ns, bool history)
        {
            foreach (var t in _twins)
            {
                if (t.Id != "VWAP#2" && t.Id != "CVD#2") continue;   // Abgleich mit eigener Rechnung (IndicatorTwinCompare); alle übrigen in chartvals
                var sb = new StringBuilder(200);
                sb.Append("{\"type\":\"ind\",\"seq\":").Append(NextSeq()).Append(",\"inst\":\"").Append(Escape(t.Id)).Append("\",\"bar\":").Append(i)
                  .Append(",\"closed\":").Append(closed ? "true" : "false").Append(",\"ns\":").Append(ns ? "true" : "false")
                  .Append(",\"hist\":").Append(history ? "true" : "false")
                  .Append(",\"t\":\"").Append(Iso(c.Time)).Append("\",\"tLast\":\"").Append(Iso(c.LastTime)).Append("\",\"tm\":\"").Append(Iso(KnownAt(c))).Append("\",\"vals\":[");
                int k = 0;
                try
                {
                    foreach (var ds in t.Ind.DataSeries)
                    {
                        if (k >= 2) break;
                        string name = "";
                        try { name = ds.GetType().GetProperty("Name")?.GetValue(ds)?.ToString() ?? ""; } catch { }
                        string v = "null";
                        try
                        {
                            if (ds is ValueDataSeries vs) v = N(vs[i]);
                            else if (ds is CandleDataSeries cs) v = N(cs[i].Close);
                        }
                        catch { v = "null"; }
                        if (k > 0) sb.Append(',');
                        sb.Append("{\"i\":").Append(k).Append(",\"s\":\"").Append(Escape(name)).Append("\",\"k\":\"").Append(ds.GetType().Name).Append("\",\"v\":").Append(v).Append('}');
                        k++;
                    }
                }
                catch { }
                sb.Append("]}");
                Enqueue("ind", sb.ToString());
            }
        }

        /// <summary>Marktzeit, zu der der Stand bekannt war: letzter empfangener Trade (mindestens die letzte Ausführung der Kerze).</summary>
        private DateTime KnownAt(IndicatorCandle c) => _lastTradeMarket > c.LastTime ? _lastTradeMarket : c.LastTime;

        private string InstJson(Twin t)
        {
            var sb = new StringBuilder(600);
            sb.Append("{\"type\":\"inst\",\"inst\":\"").Append(Escape(t.Id)).Append("\",\"indicator\":\"").Append(Escape(t.Ind.GetType().FullName ?? ""))
              .Append("\",\"source\":\"").Append(Escape(t.Source)).Append("\",\"settings\":[");
            for (int n = 0; n < t.Wanted.Length; n++)
            {
                var (k, want) = t.Wanted[n];
                string eff = "";
                try { eff = t.Ind.GetType().GetProperty(k)?.GetValue(t.Ind) is { } o ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; } catch { eff = "?"; }
                if (n > 0) sb.Append(',');
                sb.Append("{\"k\":\"").Append(Escape(k)).Append("\",\"want\":\"").Append(Escape(want)).Append("\",\"eff\":\"").Append(Escape(eff ?? "")).Append("\"}");
            }
            sb.Append("],\"failed\":[").Append(string.Join(",", t.Failed.Select(f => "\"" + Escape(f) + "\""))).Append("]}");
            return sb.ToString();
        }

        // ================= Nachrichten =================
        private string HelloJson()
        {
            string ver = "";
            try { ver = FileVersionInfo.GetVersionInfo(typeof(Indicator).Assembly.Location).FileVersion ?? ""; } catch { }
            string chartType = "", tf = "";
            try { chartType = ChartInfo?.ChartType ?? ""; tf = ChartInfo?.TimeFrame ?? ""; } catch { }
            decimal tick = 0m; string inst = "UNKNOWN", exch = "";
            try { if (InstrumentInfo != null) { tick = InstrumentInfo.TickSize; inst = InstrumentInfo.Instrument ?? inst; exch = InstrumentInfo.Exchange ?? ""; } } catch { }
            return J(("type", "hello"), ("schema", Schema), ("source", "atas"), ("instrument", inst), ("exchange", exch), ("tickSize", tick),
                ("chartType", chartType), ("timeFrame", tf), ("atasVersion", ver), ("bridge", BridgeVersion), ("sessionId", _sessionId),
                ("startedUtc", Iso(DateTime.UtcNow)), ("chartKey", ChartKey()),
                ("access", "dokumentiert: Kerzen/Footprint, zweite Instanzen (öffentliche DataSeries), Nachbau; keine privaten Felder, keine ATAS-Interna"),
                ("twinErrors", _twinErrors));
        }

        private string DomSnapshotJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\"type\":\"domSnapshot\",\"seq\":").Append(NextSeq()).Append(",\"t\":\"").Append(Iso(DateTime.UtcNow)).Append("\",\"levels\":[");
            bool first = true;
            try
            {
                var snap = MarketDepthInfo?.GetMarketDepthSnapshot();
                if (snap != null)
                    foreach (var d in snap)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        sb.Append("{\"side\":\"").Append(d.IsBid ? "Bid" : d.IsAsk ? "Ask" : "?").Append("\",\"p\":").Append(N(d.Price)).Append(",\"v\":").Append(N(d.Volume)).Append('}');
                    }
            }
            catch { }
            sb.Append("]}");
            return sb.ToString();
        }

        private string HeartbeatJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\"type\":\"hb\",\"seq\":").Append(NextSeq()).Append(",\"r\":\"").Append(Iso(DateTime.UtcNow)).Append("\",\"queue\":").Append(_queue?.Count ?? 0)
              .Append(",\"drops\":{");
            bool first = true;
            foreach (var kv in _drops)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(kv.Key).Append("\":").Append(kv.Value);
            }
            sb.Append("}}");
            return sb.ToString();
        }

        // ================= Helfer =================
        private static string Aggressor(TradeDirection d) => d == TradeDirection.Buy ? "Buy" : d == TradeDirection.Sell ? "Sell" : "Unknown";

        private static string Iso(DateTime t) =>
            (t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : t.ToUniversalTime())
            .ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture);

        private static string N(decimal d) => d.ToString(CultureInfo.InvariantCulture);
        private static void Num(StringBuilder sb, string k, decimal v) => sb.Append(",\"").Append(k).Append("\":").Append(N(v));

        private static string J(params (string k, object v)[] kv)
        {
            var sb = new StringBuilder(160);
            sb.Append('{');
            for (int i = 0; i < kv.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('"').Append(kv[i].k).Append("\":");
                switch (kv[i].v)
                {
                    case null: sb.Append("null"); break;
                    case bool b: sb.Append(b ? "true" : "false"); break;
                    case decimal d: sb.Append(N(d)); break;
                    case int n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                    case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); break;
                    default: sb.Append('"').Append(Escape(kv[i].v.ToString())).Append('"'); break;
                }
            }
            sb.Append('}');
            return sb.ToString();
        }

        private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
