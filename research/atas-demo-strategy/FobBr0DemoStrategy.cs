// FOB · NY-POC + Eröffnungs-Pullback · DEMO  –  dünner ATAS-ChartStrategy-Adapter für B/R0.
// Regeln, Gate, Order-Zustandsmaschine, Journal und Shadow liegen im getesteten Kern (src/TradingBot.AtasDemo, net8).
// Dieser Adapter übersetzt nur: ATAS-Kerzen/Trades/Orders/Fills → Kern-Ereignisse, Kern-Kommandos → ATAS-Orders.
// Orders AUSSCHLIESSLICH an ein von ATAS als Simulator gemeldetes, vom Nutzer freigegebenes Portfolio. Nie aus Historie, Replay oder Warm-up.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using ATAS.DataFeedsCore;
using ATAS.Indicators;
using ATAS.Strategies.Chart;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.AtasDemo;
using TradingBot.Domain.Models;
using MarketDataType = ATAS.Indicators.MarketDataType;
using TradeDirection = ATAS.Indicators.TradeDirection;
using AtasOrder = ATAS.DataFeedsCore.Order;
using Candle = TradingBot.Domain.Models.Candle;

namespace FOB.AtasDemo
{
    /// <summary>Lädt die Kern-Bibliotheken aus dem Unterordner „FOB-Demo-lib“ neben dieser DLL (keine Vermischung mit anderen Strategien).</summary>
    internal static class LibResolver
    {
        [ModuleInitializer]
        internal static void Init()
        {
            string? dir = Path.GetDirectoryName(typeof(LibResolver).Assembly.Location);
            if (string.IsNullOrEmpty(dir)) return;
            string lib = Path.Combine(dir, "FOB-Demo-lib");
            AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            {
                var n = new AssemblyName(e.Name).Name;
                if (n is null || !n.StartsWith("TradingBot.", StringComparison.Ordinal)) return null;
                var p = Path.Combine(lib, n + ".dll");
                return File.Exists(p) ? Assembly.LoadFrom(p) : null;
            };
        }
    }

    [DisplayName("FOB · NY-POC + Eröffnungs-Pullback · DEMO")]
    [Description("B/R0: NY-POC V1 + OIP-P, 3 MNQ, Market-Einstieg, Stop + Ziel 2R (OCO), Close-out. Orders nur an ATAS-Simulator + freigegebenes Sim-Portfolio. Standard: AUS.")]
    public class FobBr0DemoStrategy : ChartStrategy
    {
        public const string AdapterVersion = "1.0.0";
        private const string Cat = "FOB Demo";
        private const string ActCat = "Aktionen (Häkchen setzen = einmal ausführen)";

        // ---------- Einstellungen ----------
        [Display(Name = "Freigegebenes Sim-Portfolio (exakte Kennung)", GroupName = Cat, Order = 10)]
        public string ApprovedPortfolio { get; set; } = "";

        [Display(Name = "Journal-Ordner", GroupName = Cat, Order = 20)]
        public string JournalDir { get; set; } = DemoJournal.DefaultRoot;

        [Display(Name = "Modell-Slippage für Shadow (Ticks, Referenz 1)", GroupName = Cat, Order = 30)]
        public decimal ModelSlippageTicks { get; set; } = 1m;

        // ---------- Aktionen (Getter immer false → nie gespeichert „an“) ----------
        [Display(Name = "Neue Einstiege erlauben (scharf schalten)", GroupName = ActCat, Order = 100)]
        public bool ActArm { get => false; set { if (value) Request(() => Arm()); } }

        [Display(Name = "Neue Einstiege stoppen", GroupName = ActCat, Order = 110)]
        public bool ActStopEntries { get => false; set { if (value) Request(() => { _arming.Disarm("Nutzer: Neue Einstiege stoppen"); Log("action", "Neue Einstiege stoppen"); }); } }

        [Display(Name = "Eigene Demo-Orders stornieren und eigene Demo-Position glattstellen", GroupName = ActCat, Order = 120)]
        public bool ActFlattenOwn { get => false; set { if (value) Request(FlattenOwn); } }

        [Display(Name = "Sperre nach Abgleich aufheben", GroupName = ActCat, Order = 130)]
        public bool ActClearHalt { get => false; set { if (value) Request(() => _ctl?.TryClearHalt(ReportedNet(), Now)); } }

        // ---------- Zustand ----------
        private readonly object _lk = new();
        private readonly DateTime _createdUtc = DateTime.UtcNow;
        private readonly DemoArming _arming = new();
        private readonly Dictionary<string, AtasOrder> _orders = new(StringComparer.Ordinal);
        private readonly HashSet<string> _acked = new(StringComparer.Ordinal);
        private readonly HashSet<string> _seenMyTrades = new(StringComparer.Ordinal);
        private TradingSessionSchedule? _plan;
        private Br0LiveEngine? _engine;
        private Br0ShadowModel? _shadow;
        private DemoOrderController? _ctl;
        private DemoJournal? _journal;
        private Mutex? _orderMutex;
        private bool _ownsMutex;
        private int _lastClosed = -1;
        private bool _chartOk = true;
        private string? _chartProblem;
        private DateTime _lastTradeWall = DateTime.MinValue, _lastTradeMarket = DateTime.MinValue;
        private string? _lastPortfolioId;
        private Timer? _timer;
        private bool _restored;
        private string _lastBlockText = "";

        private static DateTimeOffset Now => DateTimeOffset.UtcNow;
        private static DateTimeOffset Utc(DateTime t) => new(t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : t.ToUniversalTime());

        public FobBr0DemoStrategy()
        {
            _timer = new Timer(_ => Tick(), null, 5000, 5000);
        }

        private void Request(Action a)
        {
            // Beim Laden gespeicherter Vorlagen setzt ATAS Eigenschaften vor dem Echtzeitbetrieb – Aktionen erst nach 5 s Laufzeit annehmen.
            if ((DateTime.UtcNow - _createdUtc).TotalSeconds < 5) return;
            lock (_lk) { try { a(); } catch (Exception ex) { Log("error", "Aktion fehlgeschlagen: " + ex.Message); } }
        }

        // ---------- Initialisierung ----------
        private void EnsureCore()
        {
            if (_engine is not null) return;
            _plan = new TradingSessionSchedule(new[]
            {
                new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
                new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
            }, TimeSpan.FromMinutes(5));   // = config/sessions/london-newyork.example.json (closeOutMinutesBeforeEnd 5)
            decimal tick = InstrumentInfo?.TickSize > 0 ? InstrumentInfo.TickSize : 0.25m;
            _engine = new Br0LiveEngine(_plan, tick);
            string runId = DemoJournal.NewRunId(Now);
            string simId = DemoGate.SimulatorId(Portfolio?.AccountID);
            _journal = new DemoJournal(string.IsNullOrWhiteSpace(JournalDir) ? DemoJournal.DefaultRoot : JournalDir, new DemoRunInfo
            {
                RunId = runId, StrategyId = Br0Core.StrategyId, StrategyVersion = Br0Core.Version, AdapterVersion = AdapterVersion,
                Contract = Security?.Code ?? InstrumentInfo?.Instrument ?? "?", TickSize = tick,
                DataSource = "ATAS-Chart 1 Minute (Kerzen + Footprint je Preis) und Echtzeit-Trades dieses Charts",
                SimulatorId = simId, SessionPlan = "London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York, Close-out 5 min vor Ende",
                StartedUtc = DemoJson.Iso(Now),
            });
            _shadow = new Br0ShadowModel(tick, 1m, ModelSlippageTicks, Br0Core.Contracts, e => _journal.Write(e));
            _ctl = new DemoOrderController(tick, Br0Core.Contracts, simId, Security?.Code ?? "?", runId,
                (id, text) => _journal.TryClaim(id, text), e => _journal.Write(e), r => _journal.SaveOpenPosition(r));
            Log("run-start", $"Adapter {AdapterVersion}, {Br0Core.Name} {Br0Core.Version}. Standard: NICHT scharf.");
        }

        protected override void OnRecalculate()
        {
            lock (_lk)
            {
                // ATAS rechnet neu (Einstellungen, Neuladen): Engine neu aufbauen, Order-Zustand bleibt (gleiches Journal, gleiche Claims).
                _engine = null; _lastClosed = -1;
                if (_ctl is not null) { Log("recalculate", "Chart neu berechnet – Signale aus der Neuberechnung werden nie gesendet"); }
                var ctl = _ctl; var j = _journal; var sh = _shadow;
                _ctl = null; _journal = null; _shadow = null;
                j?.Dispose();
                _arming.Disarm("Chart neu berechnet – bitte erneut scharf schalten");
                if (ctl is not null && ctl.Phase is DemoPhase.Open or DemoPhase.EntryPending or DemoPhase.Closing) _restored = false;
            }
        }

        // ---------- Kerzen ----------
        protected override void OnCalculate(int bar, decimal value)
        {
            lock (_lk)
            {
                EnsureCore();
                for (int i = _lastClosed + 1; i <= CurrentBar - 2; i++) ProcessClosed(i);
                if (CurrentBar - 2 > _lastClosed) _lastClosed = CurrentBar - 2;
            }
        }

        private void ProcessClosed(int i)
        {
            IndicatorCandle c;
            try { c = GetCandle(i); } catch { return; }
            if (c is null) return;
            var open = Utc(c.Time);
            if (open.Second != 0 || (c.LastTime - c.Time).TotalSeconds >= 60)
            {
                _chartOk = false; _chartProblem = "Chart ist kein 1-Minuten-Zeitchart – B/R0 braucht 1-Minuten-Kerzen. Keine Signale.";
                return;
            }
            var levels = new List<(decimal Price, decimal Bid, decimal Ask, int Trades)>();
            try { foreach (var p in c.GetAllPriceLevels()) levels.Add((p.Price, p.Bid, p.Ask, p.Ticks)); } catch { }
            var fp = levels.Count > 0 ? new MinuteFootprint(c.Ask, c.Bid, levels) : null;
            var candle = new Candle { Symbol = Security?.Code ?? "MNQ", OpenTime = open, CloseTime = open.AddMinutes(1), Open = c.Open, High = c.High, Low = c.Low, Close = c.Close, Volume = c.Volume };
            bool live = _lastTradeWall > DateTime.MinValue && (DateTime.UtcNow - candle.CloseTime.UtcDateTime).TotalSeconds <= 90;
            var w = _engine!.WindowOf(open);
            if (w is not null) _journal!.WriteBar(open, c.Open, c.High, c.Low, c.Close, c.Volume, levels.Select(l => (l.Price, l.Bid, l.Ask)), live);
            var signals = _engine.OnClosedBar(candle, fp);
            if (w is not null) _shadow!.OnBars(_engine.BarsOf(w.Id), Now);
            foreach (var s in signals)
            {
                _shadow!.OnSignal(s, w!, Now);
                if (!live) { _journal!.Write(new DemoEvent { T = DemoJson.Iso(Now), Type = "history-signal", Sig = s.Id, Kind = s.Kind, Session = s.Session, Day = s.Day, Side = s.Long ? "Long" : "Short", Mt = DemoJson.Iso(s.DecidedAt), Ref = s.RefPrice, Stop = s.Stop, Text = "Aus Historie/Warm-up – nie gehandelt" }); continue; }
                var gate = Gate();
                Exec(_ctl!.OnSignal(s, Now, w!.CloseOutUtc, gate, Security?.BestBidPrice > 0 ? Security.BestBidPrice : null, Security?.BestAskPrice > 0 ? Security.BestAskPrice : null));
            }
        }

        // ---------- Echtzeit-Trades ----------
        protected override void OnNewTrade(MarketDataArg trade)
        {
            if (trade.DataType != MarketDataType.Trade) return;
            lock (_lk)
            {
                var t = Utc(trade.Time);
                if (Math.Abs((DateTime.UtcNow - t.UtcDateTime).TotalSeconds) > 120) return;   // Wiedergabe/verspätet: nicht als Echtzeit werten
                _lastTradeWall = DateTime.UtcNow; _lastTradeMarket = t.UtcDateTime;
                if (_engine?.WindowOf(t.AddMinutes(30)) is not null || _engine?.WindowOf(t) is not null)
                    _journal?.WriteTick(t, trade.Price, trade.Volume, trade.Direction == TradeDirection.Buy ? 'B' : trade.Direction == TradeDirection.Sell ? 'S' : '-');
            }
        }

        private bool Realtime => (DateTime.UtcNow - _lastTradeWall).TotalSeconds <= 30;

        // ---------- Gate ----------
        private SimulatorFacts Facts()
        {
            var p = Portfolio;
            bool replay = false;
            try { replay = p is not null && ATAS.DataFeedsCore.Extensions.IsReplay(p); } catch { replay = true; }
            var con = Connector;
            return new SimulatorFacts(p?.AccountKind?.ToString(), p?.IsRealAccount ?? true, replay, p?.AccountID,
                con?.IsConnected ?? false, con?.IsSupportedStopOrders ?? false, con?.IsSupportedServerOCO ?? false);
        }

        private int ForeignActive() =>
            (TradingManager?.Orders ?? Enumerable.Empty<AtasOrder>()).Count(o => o.State == OrderStates.Active && SameBook(o) && !(_ctl?.IsOwnTag(o.Comment) ?? false));

        private bool SameBook(AtasOrder o) => o.Security?.SecurityId == Security?.SecurityId && o.Portfolio?.AccountID == Portfolio?.AccountID;

        private int ReportedNet() { try { return (int)(TradingManager?.Position?.Volume ?? 0m); } catch { return int.MinValue; } }

        private DemoGateResult Gate()
        {
            var f = Facts();
            _arming.Observe(f.PortfolioId);
            int net = ReportedNet();
            bool clear = net != int.MinValue && _restored && _ctl is not null && net == _ctl.ExpectedNet;
            var g = DemoGate.Evaluate(f, ApprovedPortfolio?.Trim(), _arming.Armed && _ownsMutex, Realtime && _chartOk, clear, ForeignActive());
            if (State != ATAS.Strategies.StrategyStates.Started)
                g = g with { OrdersAllowed = false, Blockers = g.Blockers.Append("Strategie in ATAS nicht gestartet (Start-Schalter der Strategie)").ToArray() };
            return g;
        }

        private void Arm()
        {
            EnsureCore();
            var f = Facts();
            if (!_arming.TryArm(f, ApprovedPortfolio?.Trim())) { Log("arm-refused", _arming.LastRefusal ?? "abgelehnt"); return; }
            // Genau EINE orderfähige Instanz je Simulator-Portfolio (über alle Charts und ATAS-Fenster dieses PCs).
            if (!_ownsMutex)
            {
                _orderMutex ??= new Mutex(false, "Local\\FOB-Br0-Demo-" + DemoGate.SimulatorId(f.PortfolioId));
                try { _ownsMutex = _orderMutex.WaitOne(0); } catch (AbandonedMutexException) { _ownsMutex = true; }
                if (!_ownsMutex) { _arming.Disarm("Eine andere FOB-Demo-Instanz ist bereits orderfähig – diese bleibt Shadow"); Log("arm-refused", "Zweite Instanz – nur Shadow"); return; }
            }
            if (!_restored) Restore();
            Log("armed", $"Neue Einstiege erlaubt (Simulator positiv erkannt, Portfolio freigegeben). Connector: Stop-Orders {(f.SupportsStopOrders ? "ja" : "nein")}, " +
                $"OCO serverseitig {(f.SupportsServerOco ? "ja" : "nein – Gegenseite storniert der Bot selbst nach einem Ausstieg")}");
        }

        private void Restore()
        {
            var rec = DemoJournal.LoadOpenPosition(_journal!.Root);
            if (rec is not null && rec.SimulatorId != DemoGate.SimulatorId(Portfolio?.AccountID)) rec = null;
            var mine = (TradingManager?.Orders ?? Enumerable.Empty<AtasOrder>()).Where(o => o.State == OrderStates.Active && SameBook(o) && _ctl!.IsOwnTag(o.Comment)).ToList();
            foreach (var o in mine) _orders[o.Comment!] = o;
            Exec(_ctl!.Restore(rec, ReportedNet(), mine.Select(o => o.Comment!).ToList(), ForeignActive(), Now));
            _restored = true;
        }

        // ---------- Kommandos → ATAS ----------
        private void Exec(IReadOnlyList<DemoCmd> cmds)
        {
            foreach (var c in cmds)
            {
                try
                {
                    switch (c)
                    {
                        case PlaceMarket m: Send(new AtasOrder { Type = OrderTypes.Market, Direction = m.Buy ? OrderDirections.Buy : OrderDirections.Sell, QuantityToFill = m.Qty }, m.Tag, null); break;
                        case PlaceStop s: Send(new AtasOrder { Type = OrderTypes.Stop, Direction = s.Buy ? OrderDirections.Buy : OrderDirections.Sell, QuantityToFill = s.Qty, TriggerPrice = s.Trigger }, s.Tag, s.Oco); break;
                        case PlaceLimit l: Send(new AtasOrder { Type = OrderTypes.Limit, Direction = l.Buy ? OrderDirections.Buy : OrderDirections.Sell, QuantityToFill = l.Qty, Price = l.Price }, l.Tag, l.Oco); break;
                        case TradingBot.AtasDemo.ModifyOrder md when _orders.TryGetValue(md.Tag, out var o) && o.State == OrderStates.Active:
                            var n = o.Clone(); n.QuantityToFill = md.Qty;
                            if (o.Type == OrderTypes.Stop) n.TriggerPrice = md.Price; else n.Price = md.Price;
                            ModifyOrder(o, n); break;
                        case TradingBot.AtasDemo.CancelOrder cc when _orders.TryGetValue(cc.Tag, out var o2) && o2.State == OrderStates.Active:
                            CancelOrder(o2); break;
                    }
                }
                catch (Exception ex)
                {
                    Log("error", $"{c.GetType().Name} {c.Tag}: {ex.Message}");
                    if (c is PlaceMarket or PlaceStop or PlaceLimit) Exec(_ctl!.OnRejected(c.Tag, Now, "ATAS-Ausnahme: " + ex.Message));
                }
            }
        }

        private void Send(AtasOrder o, string tag, string? oco)
        {
            o.Portfolio = Portfolio; o.Security = Security; o.Comment = tag;
            if (oco is not null) o.OCOGroup = oco;
            _orders[tag] = o;
            _journal!.Write(new DemoEvent { T = DemoJson.Iso(Now), Type = "order-send", Sig = _ctl!.CurrentSignalId, Tag = tag, Qty = (int)o.QuantityToFill, Px = o.Type == OrderTypes.Stop ? o.TriggerPrice : o.Type == OrderTypes.Limit ? o.Price : null, Text = $"{o.Type} {o.Direction}" + (oco is null ? "" : " OCO") });
            OpenOrder(o);
        }

        // ---------- ATAS-Rückmeldungen ----------
        protected override void OnOrderChanged(AtasOrder order)
        {
            base.OnOrderChanged(order);
            lock (_lk)
            {
                if (_ctl is null || !_ctl.IsOwnTag(order.Comment)) return;
                var tag = order.Comment!;
                _orders[tag] = order;
                if (order.State == OrderStates.Active && _acked.Add(tag)) _ctl.OnAccepted(tag, Now);
                if (order.State == OrderStates.Done && order.Canceled) Exec(_ctl.OnCanceled(tag, Now));
                else if (order.State == OrderStates.Failed) Exec(_ctl.OnRejected(tag, Now, order.BrokerCancellationReason ?? "Failed"));
                if (order.State == OrderStates.Done && !order.Canceled && order.Unfilled > 0 && order.Unfilled < order.QuantityToFill)
                    Exec(_ctl.OnCanceled(tag, Now));   // Rest verfallen nach Teilfill
            }
        }

        protected override void OnOrderRegisterFailed(AtasOrder order, string message)
        {
            base.OnOrderRegisterFailed(order, message);
            lock (_lk) { if (_ctl is not null && _ctl.IsOwnTag(order.Comment)) Exec(_ctl.OnRejected(order.Comment!, Now, message)); }
        }

        protected override void OnOrderCancelFailed(AtasOrder order, string message)
        {
            base.OnOrderCancelFailed(order, message);
            lock (_lk) { if (_ctl is not null && _ctl.IsOwnTag(order.Comment)) Log("cancel-failed", order.Comment + ": " + message); }
        }

        protected override void OnOrderModifyFailed(AtasOrder order, AtasOrder newOrder, string error)
        {
            base.OnOrderModifyFailed(order, newOrder, error);
            lock (_lk)
            {
                if (_ctl is null || !_ctl.IsOwnTag(order.Comment)) return;
                Log("modify-failed", order.Comment + ": " + error);
                Exec(_ctl.FlattenOwn(Now, ReportedNet()));   // Schutz passt nicht zur Menge → eigene Position schließen
            }
        }

        protected override void OnNewMyTrade(MyTrade myTrade)
        {
            base.OnNewMyTrade(myTrade);
            lock (_lk)
            {
                var tag = myTrade.Order?.Comment;
                if (_ctl is null || !_ctl.IsOwnTag(tag) || !_seenMyTrades.Add(myTrade.Id ?? (tag + myTrade.Time.Ticks))) return;
                if (Utc(myTrade.Time) < Utc(_createdUtc).AddMinutes(-1) && !_orders.ContainsKey(tag!)) return;   // alte Ausführungen aus der Historie
                bool done = myTrade.Order is { } o && (o.Unfilled <= 0 || o.State == OrderStates.Done);
                decimal? fee = myTrade.Commission;
                Exec(_ctl.OnFill(tag!, (int)myTrade.Volume, myTrade.Price, Utc(myTrade.Time), Now, fee, fee is null ? "nicht gemeldet" : "ATAS (MyTrade.Commission)", done));
            }
        }

        protected override void OnCurrentPositionChanged()
        {
            base.OnCurrentPositionChanged();
            lock (_lk) { int n = ReportedNet(); if (_ctl is not null && n != int.MinValue && _restored) _ctl.OnReportedPosition(n, Now); }
        }

        // ---------- Uhr, Status ----------
        private void Tick()
        {
            lock (_lk)
            {
                try
                {
                    if (_ctl is null || _journal is null || _engine is null) return;
                    var now = Now;
                    if (Portfolio?.AccountID != _lastPortfolioId) { _lastPortfolioId = Portfolio?.AccountID; _arming.Observe(_lastPortfolioId); }
                    Exec(_ctl.OnClock(now));
                    int n = ReportedNet();
                    if (n != int.MinValue && _restored) _ctl.OnReportedPosition(n, now);
                    var g = Gate();
                    string state = _ctl.Phase switch
                    {
                        DemoPhase.Halted => "gesperrt",
                        DemoPhase.Open => "Position",
                        DemoPhase.EntryPending => "Einstieg läuft",
                        DemoPhase.Closing => "schließt",
                        _ => g.OrdersAllowed ? "wartet" : "nicht scharf",
                    };
                    string blockText = string.Join(" | ", g.Blockers);
                    if (blockText != _lastBlockText) { _lastBlockText = blockText; _journal.Write(new DemoEvent { T = DemoJson.Iso(now), Type = "gate", Blockers = g.Blockers.ToArray(), Text = g.OrdersAllowed ? "Orders erlaubt" : "gesperrt" }); }
                    var pos = _ctl.Position;
                    _journal.SaveStatus(new
                    {
                        updatedUtc = DemoJson.Iso(now), adapterVersion = AdapterVersion, strategy = Br0Core.Name, strategyVersion = Br0Core.Version, runId = _journal.RunId,
                        contract = Security?.Code, simulatorId = g.SimulatorId, accountKind = Portfolio?.AccountKind?.ToString(), atasStrategyState = State.ToString(),
                        state, phase = _ctl.Phase.ToString(), armed = _arming.Armed, ordersAllowed = g.OrdersAllowed, blockers = g.Blockers, haltReason = _ctl.HaltReason,
                        waiting = _chartOk ? _engine.WaitingText(now) : _chartProblem,
                        position = pos is { } p ? new { side = p.Long ? "Long" : "Short", qty = p.Qty, avg = p.Avg, stop = p.Stop, target = p.Target, signalId = _ctl.CurrentSignalId } : null,
                        reportedNet = n == int.MinValue ? (int?)null : n,
                        feed = new { lastTradeWallUtc = _lastTradeWall == DateTime.MinValue ? null : DemoJson.Iso(Utc(_lastTradeWall)), lastTradeMarketUtc = _lastTradeMarket == DateTime.MinValue ? null : DemoJson.Iso(Utc(_lastTradeMarket)), connected = Connector?.IsConnected ?? false },
                        lastBarCloseUtc = _engine.LastBarClose is { } lb ? DemoJson.Iso(lb) : null,
                    });
                }
                catch (Exception ex) { try { Log("error", "Status: " + ex.Message); } catch { } }
            }
        }

        private void FlattenOwn()
        {
            _arming.Disarm("Nutzer: eigene Demo-Orders storniert / Position glattgestellt");
            if (_ctl is null) return;
            Exec(_ctl.FlattenOwn(Now, ReportedNet()));
        }

        private void Log(string type, string text) => _journal?.Write(new DemoEvent { T = DemoJson.Iso(Now), Type = type, Text = text });

        protected override void OnStopping()
        {
            lock (_lk) { _arming.Disarm("ATAS-Strategie gestoppt"); Log("atas-stop", "Strategie in ATAS gestoppt – keine neuen Einstiege; eigene Schutzorders bleiben beim Simulator aktiv"); }
            base.OnStopping();
        }

        protected override void OnDispose()
        {
            lock (_lk)
            {
                _timer?.Dispose(); _timer = null;
                Log("run-end", "Instanz entfernt");
                _journal?.Dispose(); _journal = null;
                if (_ownsMutex) { try { _orderMutex?.ReleaseMutex(); } catch { } _ownsMutex = false; }
                _orderMutex?.Dispose();
            }
            base.OnDispose();
        }
    }
}
