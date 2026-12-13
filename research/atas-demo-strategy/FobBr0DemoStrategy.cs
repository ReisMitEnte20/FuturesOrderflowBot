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
        public const string AdapterVersion = "1.3.0";
        /// <summary>Kennung technischer Simulator-Tests: eigene Signal-Art, im Dashboard getrennt, nie in der B/R0-Statistik.</summary>
        public const string TechKind = "TECH-TEST";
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

        [Display(Name = "Technischer Testtrade (nur ATAS-Simulator, Long 3 MNQ, Stop 10 Pkt, Ziel 2R, Close-out 10 min – zählt NICHT zu B/R0; danach automatisch NICHT scharf)", GroupName = ActCat, Order = 140)]
        public bool ActTechTest { get => false; set { if (value) Request(TechTest); } }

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
        private DemoOrderLock? _lock;
        private DemoConfig? _cfg;
        private string? _cfgError;
        private List<string> _chartBlockers = new();
        private ChartFacts? _chartFacts;
        private int _lastClosed = -1;
        private bool _chartOk = true;
        private string? _chartProblem;
        private DateTime _lastTradeWall = DateTime.MinValue, _lastTradeMarket = DateTime.MinValue;
        private string? _lastPortfolioId;
        private Timer? _timer;
        private bool _restored;
        private string _lastBlockText = "";
        private long _tradesReceived;
        private readonly DemoTechGuard _tech = new();   // technischer Test läuft: an seinem Ende wird IMMER entschärft (keine Freigabe bleibt stehen)
        private bool TechActive => _ctl is not null && _ctl.Phase != DemoPhase.Flat && (_ctl.CurrentSignalId?.StartsWith("TECH-", StringComparison.Ordinal) ?? false);

        private static DateTimeOffset Now => DateTimeOffset.UtcNow;
        private static DateTimeOffset Utc(DateTime t) => new(t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : t.ToUniversalTime());

        public FobBr0DemoStrategy()
        {
            _timer = new Timer(_ => Tick(), null, 5000, 5000);
            string? dir = Path.GetDirectoryName(typeof(FobBr0DemoStrategy).Assembly.Location);
            _cfg = dir is null ? null : DemoConfig.TryLoad(Path.Combine(dir, "FOB-Demo-lib", "config"), out _cfgError);
            if (_cfg is null) _cfgError ??= "Adapter-Ordner nicht ermittelbar";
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
            if (_journal is null)
            {
                string simId0 = DemoGate.SimulatorId(Portfolio?.AccountID);
                _journal = new DemoJournal(string.IsNullOrWhiteSpace(JournalDir) ? DemoJournal.DefaultRoot : JournalDir, new DemoRunInfo
                {
                    RunId = DemoJournal.NewRunId(Now), StrategyId = Br0Core.StrategyId, StrategyVersion = Br0Core.Version, AdapterVersion = AdapterVersion,
                    Contract = Security?.Code ?? InstrumentInfo?.Instrument ?? "?", TickSize = _cfg?.Instrument.TickSize ?? 0m,
                    DataSource = "ATAS-Chart 1 Minute, Scale 1 (Kerzen + Footprint je Preis) und Echtzeit-Trades dieses Charts",
                    SimulatorId = simId0, SessionPlan = _cfg?.PlanText ?? ("Konfiguration fehlt: " + _cfgError),
                    StartedUtc = DemoJson.Iso(Now),
                });
                Log("run-start", $"Adapter {AdapterVersion}, {Br0Core.Name} {Br0Core.Version}. Standard: NICHT scharf." + (_cfg is null ? " Konfiguration fehlt: " + _cfgError : ""));
            }
            if (_engine is not null || _cfg is null) return;
            // Physische Kontrakt-Tickgröße aus config/instruments – NIE InstrumentInfo.TickSize (das ist die gruppierte Chart-Tickgröße, Scale 4 = 1,00).
            decimal tick = _cfg.Instrument.TickSize;
            _plan = _cfg.Plan;
            _chartBlockers = CheckChart();
            _engine = new Br0LiveEngine(_plan, tick, TradedContract());   // alle Kerzen dieser Engine stammen aus genau diesem Monatskontrakt
            _shadow ??= new Br0ShadowModel(tick, 1m /* nur Preise, USD rechnet das Backend aus config */, ModelSlippageTicks, Br0Core.Contracts, e => _journal!.Write(e));
            _ctl ??= NewController();
        }

        /// <summary>Gehandelter Monatskontrakt (Security.Code, z. B. „MNQH7“) oder null (Endloskontrakt/unbekannt).</summary>
        private string? TradedContract() => ChartGate.TradedContract(_chartFacts, _cfg?.Instrument, Now);

        private DemoOrderController NewController() =>
            new(_cfg!.Instrument.TickSize, Br0Core.Contracts, DemoGate.SimulatorId(Portfolio?.AccountID), Security?.Code ?? "?", _journal!.RunId,
                (id, text) => _journal!.TryClaim(id, text), e => _journal!.Write(e), r => _journal!.SaveOpenPosition(r));

        /// <summary>Chart und Kontrakt prüfen (Instrument, Zeitrahmen, Scale). Liest nur – fail-closed bei Ausnahme.</summary>
        private List<string> CheckChart()
        {
            ChartFacts f;
            try
            {
                f = new ChartFacts(InstrumentInfo?.Instrument, Security?.Code, Security?.TickSize ?? 0m, Security?.TickCost ?? 0m,
                    InstrumentInfo?.TickSize ?? 0m, ChartInfo?.ChartType, ChartInfo?.TimeFrame);
            }
            catch (Exception ex) { f = new ChartFacts(null, null, 0m, 0m, 0m, null, null); _chartFacts = f; return new List<string> { "Chart nicht lesbar: " + ex.Message }; }
            _chartFacts = f;
            var b = ChartGate.Blockers(f, _cfg?.Instrument);
            if (_cfg is null) b.Insert(0, "Konfiguration fehlt: " + _cfgError);
            return b;
        }

        protected override void OnRecalculate()
        {
            lock (_lk)
            {
                // ATAS rechnet neu (Einstellungen, Neuladen): Engine neu aufbauen, Order-Zustand bleibt (gleiches Journal, gleiche Claims).
                _engine = null; _lastClosed = -1;
                if (_ctl is not null) { Log("recalculate", "Chart neu berechnet – Signale aus der Neuberechnung werden nie gesendet"); }
                var j = _journal;
                _ctl = null; _journal = null; _shadow = null;
                j?.Dispose();
                _arming.Disarm("Chart neu berechnet – bitte erneut scharf schalten");
                // Neuer Controller = neuer Abgleich aus open-position.json; Instanz gibt die Order-Sperre ab.
                _restored = false; ReleaseLock(); _tech.Reset();
            }
        }

        // ---------- Kerzen ----------
        protected override void OnCalculate(int bar, decimal value)
        {
            lock (_lk)
            {
                EnsureCore();
                if (_engine is null) { _chartBlockers = CheckChart(); return; }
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
            _chartBlockers = CheckChart();
            if (_chartBlockers.Count > 0) { _chartOk = false; _chartProblem = _chartBlockers[0]; return; }   // gruppierte/falsche Kerzen nie in Kern oder Journal
            if (!_engine!.Accepts(TradedContract()))
            {
                // Kontrakt hat ohne Neuberechnung gewechselt: Profil/Kerzen der Engine gehören zu einem anderen Kontrakt → nichts übertragen, keine Signale.
                _chartOk = false; _chartProblem = $"Kontrakt gewechselt ({_engine.Contract ?? "?"} → {TradedContract() ?? "?"}) – Strategie neu berechnen lassen (Chart neu laden). Kein Profil wird übertragen.";
                _chartBlockers = new List<string> { _chartProblem };
                return;
            }
            if (open.Second != 0 || (c.LastTime - c.Time).TotalSeconds >= 60)
            {
                _chartOk = false; _chartProblem = "Chart ist kein 1-Minuten-Zeitchart – B/R0 braucht 1-Minuten-Kerzen. Keine Signale.";
                _chartBlockers = new List<string> { _chartProblem };
                return;
            }
            _chartOk = true; _chartProblem = null;
            var levels = new List<(decimal Price, decimal Bid, decimal Ask, int Trades)>();
            try { foreach (var p in c.GetAllPriceLevels()) levels.Add((p.Price, p.Bid, p.Ask, p.Ticks)); } catch { }
            var fp = levels.Count > 0 ? new MinuteFootprint(c.Ask, c.Bid, levels) : null;
            var candle = new Candle { Symbol = Security?.Code ?? "MNQ", OpenTime = open, CloseTime = open.AddMinutes(1), Open = c.Open, High = c.High, Low = c.Low, Close = c.Close, Volume = c.Volume };
            bool live = _lastTradeWall > DateTime.MinValue && (DateTime.UtcNow - candle.CloseTime.UtcDateTime).TotalSeconds <= 90;
            var w = _engine!.WindowOf(open);
            if (w is not null || TechActive) _journal!.WriteBar(open, c.Open, c.High, c.Low, c.Close, c.Volume, levels.Select(l => (l.Price, l.Bid, l.Ask)), live);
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
                _lastTradeWall = DateTime.UtcNow; _lastTradeMarket = t.UtcDateTime; _tradesReceived++;
                if (_engine?.WindowOf(t.AddMinutes(30)) is not null || _engine?.WindowOf(t) is not null || TechActive)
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
            TechEndCheck();
            var f = Facts();
            _arming.Observe(f.PortfolioId);
            int net = ReportedNet();
            bool clear = net != int.MinValue && _restored && _ctl is not null && net == _ctl.ExpectedNet;
            var g = DemoGate.Evaluate(f, ApprovedPortfolio?.Trim(), _arming.Armed && _lock is not null, Realtime && _chartOk, clear, ForeignActive(), _chartBlockers);
            if (State != ATAS.Strategies.StrategyStates.Started)
                g = g with { OrdersAllowed = false, Blockers = g.Blockers.Append("Strategie in ATAS nicht gestartet (Start-Schalter der Strategie)").ToArray() };
            return g;
        }

        private void Arm()
        {
            EnsureCore();
            var f = Facts();
            _chartBlockers = CheckChart();
            if (_chartBlockers.Count > 0 || _ctl is null) { _arming.Disarm("Chart/Instrument gesperrt"); Log("arm-refused", string.Join("; ", _chartBlockers.DefaultIfEmpty("Kern nicht bereit"))); return; }
            if (!_arming.TryArm(f, ApprovedPortfolio?.Trim())) { Log("arm-refused", _arming.LastRefusal ?? "abgelehnt"); return; }
            // Genau EINE orderfähige Instanz je Simulator-Portfolio (über alle Charts, ATAS-Fenster und Prozesse dieses PCs).
            if (!TryTakeLock(f.PortfolioId)) { _arming.Disarm("Eine andere FOB-Demo-Instanz ist bereits orderfähig – diese bleibt Shadow"); Log("arm-refused", "Zweite Instanz – nur Shadow"); return; }
            if (!_restored) Restore();
            Log("armed", $"Neue Einstiege erlaubt (Simulator positiv erkannt, Portfolio freigegeben). Connector: Stop-Orders {(f.SupportsStopOrders ? "ja" : "nein")}, " +
                $"OCO serverseitig {(f.SupportsServerOco ? "ja" : "nein – Gegenseite storniert der Bot selbst nach einem Ausstieg")}");
        }

        private bool TryTakeLock(string? portfolioId)
        {
            if (_lock is not null) return true;
            _lock = DemoOrderLock.TryAcquire(_journal!.Root, DemoGate.SimulatorId(portfolioId), $"{Environment.ProcessId} {_journal.RunId} {DemoJson.Iso(Now)}");
            return _lock is not null;
        }

        private void ReleaseLock() { _lock?.Dispose(); _lock = null; }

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
            if (cmds.Count > 0 && _lock is null)
            {
                foreach (var c in cmds) Log("cmd-dropped", $"{c.GetType().Name} {c.Tag} verworfen – Instanz nicht orderfähig");
                foreach (var c in cmds) if (c is PlaceMarket or PlaceStop or PlaceLimit) _ctl?.OnRejected(c.Tag, Now, "Instanz nicht orderfähig");
                return;
            }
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
            // Letzte, harte Prüfung direkt vor jeder neuen Order – unabhängig vom Controller.
            if (_lock is null) throw new InvalidOperationException("diese Instanz ist nicht die orderfähige (keine Order-Sperre)");
            var acct = DemoGate.AccountBlockers(Facts(), ApprovedPortfolio?.Trim());
            if (acct.Count > 0) throw new InvalidOperationException("Konto nicht als freigegebener ATAS-Simulator bestätigt: " + acct[0]);
            if (_chartBlockers.Count > 0) throw new InvalidOperationException("Chart gesperrt: " + _chartBlockers[0]);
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
                    if (_journal is null) return;
                    var now = Now;
                    if (_ctl is null || _engine is null) { WriteBlockedStatus(now); return; }
                    _chartBlockers = CheckChart();
                    if (!_engine.Accepts(TradedContract()))
                    {
                        _chartBlockers.Add($"Kontrakt gewechselt ({_engine.Contract ?? "?"} → {TradedContract() ?? "?"}) – Strategie neu berechnen lassen (Chart neu laden)");
                        if (_arming.Armed) { _arming.Disarm("Kontraktwechsel"); Log("disarm", "Kontraktwechsel erkannt – nicht mehr scharf"); }
                    }
                    TechEndCheck();
                    AutoRestore();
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
                        waiting = _chartBlockers.Count == 0 && _chartOk ? _engine.WaitingText(now) : (_chartBlockers.FirstOrDefault() ?? _chartProblem),
                        chart = ChartStatus(), orderInstance = _lock is not null,
                        position = pos is { } p ? new { side = p.Long ? "Long" : "Short", qty = p.Qty, avg = p.Avg, stop = p.Stop, target = p.Target, signalId = _ctl.CurrentSignalId } : null,
                        reportedNet = n == int.MinValue ? (int?)null : n,
                        feed = new { lastTradeWallUtc = _lastTradeWall == DateTime.MinValue ? null : DemoJson.Iso(Utc(_lastTradeWall)), lastTradeMarketUtc = _lastTradeMarket == DateTime.MinValue ? null : DemoJson.Iso(Utc(_lastTradeMarket)), connected = Connector?.IsConnected ?? false },
                        lastBarCloseUtc = _engine.LastBarClose is { } lb ? DemoJson.Iso(lb) : null,
                        tradesReceived = _tradesReceived, account = AccountStatus(), session = SessionStatus(now), techActive = TechActive, techRunning = _tech.Running,
                    });
                }
                catch (Exception ex) { try { Log("error", "Status: " + ex.Message); } catch { } }
            }
        }

        private object ChartStatus()
        {
            var f = _chartFacts;
            return new
            {
                ok = _chartBlockers.Count == 0, blockers = _chartBlockers, instrument = f?.SecurityCode ?? f?.Instrument, physicalTick = f?.PhysicalTick, chartTick = f?.ChartTick,
                scale = f is { PhysicalTick: > 0, ChartTick: > 0 } ? f.ChartTick / f.PhysicalTick : (decimal?)null, chartType = f?.ChartType, timeFrame = f?.TimeFrame,
                expectedInstrument = _cfg?.Instrument.Symbol, expectedTick = _cfg?.Instrument.TickSize, configError = _cfgError,
                contract = TradedContract(), engineContract = _engine?.Contract,
                expectedContract = _cfg is null ? null : TradingBot.TickStore.FuturesContract.Front(_cfg.Instrument.Symbol, new TradingBot.TickStore.CmeCalendar().TradingDay(DateTime.UtcNow), _cfg.Instrument.RollDaysBeforeExpiry).Code,
            };
        }

        /// <summary>Konto-Prüfung wie vor jeder Order (nur lesend): positiv als ATAS-Simulator erkannt + exakt freigegebenes Portfolio.</summary>
        private object AccountStatus()
        {
            var f = Facts();
            var b = DemoGate.AccountBlockers(f, ApprovedPortfolio?.Trim());
            return new
            {
                ok = b.Count == 0, blockers = b, kind = f.AccountKind, isReal = f.IsRealAccount, replay = f.IsReplay, connected = f.Connected,
                approvedSet = !string.IsNullOrWhiteSpace(ApprovedPortfolio), stopOrders = f.SupportsStopOrders, serverOco = f.SupportsServerOco,
            };
        }

        private object? SessionStatus(DateTimeOffset now)
        {
            var e = _engine?.Facts(now);
            if (e is null) return null;
            return new
            {
                phase = e.Phase, current = e.Current, currentEndUtc = e.CurrentEndUtc is { } a ? DemoJson.Iso(a) : null, closeOutUtc = e.CloseOutUtc is { } c ? DemoJson.Iso(c) : null,
                next = e.Next, nextStartUtc = e.NextStartUtc is { } n ? DemoJson.Iso(n) : null,
                profile = new { ok = e.ProfileOk, lower = e.PocLower, upper = e.PocUpper, missing = e.ProfileMissing, day = e.ProfileDay, forSession = e.ProfileFor, contract = e.ProfileContract },
            };
        }

        /// <summary>Kern fehlt (Konfiguration): trotzdem Status mit Sperrgrund schreiben, damit das Dashboard ihn zeigt.</summary>
        private void WriteBlockedStatus(DateTimeOffset now)
        {
            _chartBlockers = CheckChart();
            _journal!.SaveStatus(new
            {
                updatedUtc = DemoJson.Iso(now), adapterVersion = AdapterVersion, strategy = Br0Core.Name, strategyVersion = Br0Core.Version, runId = _journal.RunId,
                state = "gesperrt", phase = "Halted", armed = false, ordersAllowed = false, blockers = _chartBlockers, haltReason = _chartBlockers.FirstOrDefault(),
                waiting = _chartBlockers.FirstOrDefault(), chart = ChartStatus(), orderInstance = false, atasStrategyState = State.ToString(),
                feed = new { lastTradeWallUtc = _lastTradeWall == DateTime.MinValue ? null : DemoJson.Iso(Utc(_lastTradeWall)), connected = Connector?.IsConnected ?? false },
                contract = Security?.Code, accountKind = Portfolio?.AccountKind?.ToString(), tradesReceived = _tradesReceived, account = AccountStatus(),
            });
        }

        /// <summary>
        /// Nach ATAS-/Strategie-Neustart: liegt eine eigene Position im Journal (open-position.json) oder eine Order mit Bot-Kennung vor, wird sie
        /// abgeglichen und weiter geschützt (Close-out, Schutz) – auch ohne erneutes Scharfschalten. Nur bei bestätigtem Simulator + Freigabe + gestarteter Strategie.
        /// Neue Einstiege bleiben aus, bis der Nutzer scharf schaltet.
        /// </summary>
        private void AutoRestore()
        {
            if (_restored || _ctl is null || State != ATAS.Strategies.StrategyStates.Started) return;
            var f = Facts();
            if (!f.Connected || _chartBlockers.Count > 0 || DemoGate.AccountBlockers(f, ApprovedPortfolio?.Trim()).Count > 0) return;
            var rec = DemoJournal.LoadOpenPosition(_journal!.Root);
            bool ownOrders = (TradingManager?.Orders ?? Enumerable.Empty<AtasOrder>()).Any(o => o.State == OrderStates.Active && SameBook(o) && _ctl.IsOwnTag(o.Comment));
            bool mine = rec is not null && rec.SimulatorId == DemoGate.SimulatorId(f.PortfolioId);
            if (!mine && !ownOrders) return;
            if (!TryTakeLock(f.PortfolioId)) return;   // eine andere Instanz verwaltet bereits
            Log("auto-restore", "Neustart erkannt: eigene Position/Orders werden abgeglichen (ohne neue Einstiege)");
            Restore();
        }

        /// <summary>
        /// Technischer Simulator-Test (Signal → Order → Fill → Stop+Ziel → Ausstieg → Journal → Replay). Nur auf ausdrückliche Nutzeraktion,
        /// nur wenn das volle Order-Gate frei ist (ATAS-Simulator positiv erkannt, Portfolio freigegeben, scharf, Echtzeit, Chart ok, keine fremden Orders).
        /// Läuft durch denselben Order-Controller wie B/R0, trägt aber die Art „TECH-TEST“ und eine eigene Signal-Id – das Dashboard zeigt ihn getrennt
        /// und zählt ihn nie in Ergebnis oder Statistik. Shadow-Modell und B/R0-Engine sehen ihn nicht.
        /// </summary>
        private void TechTest()
        {
            EnsureCore();
            if (_ctl is null || _engine is null) { Log("tech-test-refused", "Kern nicht bereit"); return; }
            if (_tech.Running) { Log("tech-test-refused", "Technischer Test läuft bereits"); return; }
            if (_ctl.Phase != DemoPhase.Flat) { Log("tech-test-refused", "Position oder Order offen"); return; }
            _chartBlockers = CheckChart();
            // Nur für diesen Test scharf (gleiche Konto-/Simulatorprüfung wie „scharf schalten“). Am Testende wird IMMER entschärft – auch wenn vorher scharf war.
            if (!_arming.Armed) Arm();
            if (!_arming.Armed) { Log("tech-test-refused", "Scharfschalten für den Test abgelehnt (siehe arm-refused)"); return; }
            var g = Gate();
            if (!g.OrdersAllowed) { Log("tech-test-refused", "Order-Gate gesperrt: " + string.Join("; ", g.Blockers)); DisarmAfterTech("Test nicht gestartet"); return; }
            decimal? ask = Security?.BestAskPrice > 0 ? Security.BestAskPrice : null, bid = Security?.BestBidPrice > 0 ? Security.BestBidPrice : null;
            if (ask is null) { Log("tech-test-refused", "Kein Briefkurs (Ask) vom Simulator"); return; }
            var now = Now;
            decimal tick = _cfg!.Instrument.TickSize;
            // Tag wie die B/R0-Signale (Session-Tag), damit die Tagesregel von B/R0 (OIP-P nur vor V1) nie zurückgesetzt wird.
            DateOnly? wd = _engine.WindowOf(now)?.Day;
            if (wd is null && _engine.Facts(now).NextStartUtc is { } ns) wd = _engine.WindowOf(ns)?.Day;
            var day = (wd ?? DateOnly.FromDateTime(now.UtcDateTime)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var s = new Br0Signal("TECH-" + now.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), TechKind, "Technischer Test", day, true, now,
                ask.Value, Br0Core.RoundToTick(ask.Value - 40 * tick, tick), "Technischer Simulator-Test auf Nutzeraktion – kein B/R0-Signal, zählt nicht");
            Log("tech-test", $"Technischer Test gestartet: {s.Id} (wird im Dashboard getrennt geführt, nie in der Statistik)");
            Exec(_ctl.OnSignal(s, now, now.AddMinutes(10), g, bid, ask));
            if (!_tech.Started(_ctl.Phase)) DisarmAfterTech("Test-Einstieg abgelehnt");   // sofort wieder entschärft; sonst Ende in Gate()/Tick()
        }

        private void DisarmAfterTech(string why)
        {
            _tech.Reset();
            _arming.Disarm("Technischer Test: " + why + " – neue Einstiege AUS");
            Log("tech-test-end", $"Technischer Test: {why}. Strategie NICHT scharf. Für B/R0 bewusst neu scharf schalten.");
        }

        /// <summary>Technischer Test beendet (flach oder gesperrt) → entschärfen. Wird vor JEDER Order-Entscheidung (Gate) und alle 5 s geprüft,
        /// damit nach dem Test keine Handelsfreigabe für B/R0 stehen bleibt.</summary>
        private void TechEndCheck()
        {
            if (_ctl is null || !_tech.EndNow(_ctl.Phase)) return;
            DisarmAfterTech(_ctl.Phase == DemoPhase.Halted ? "beendet mit Sperre" : "beendet");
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
            lock (_lk)
            {
                _arming.Disarm("ATAS-Strategie gestoppt"); _tech.Reset();
                Log("atas-stop", "Strategie in ATAS gestoppt – keine neuen Einstiege; eigene Schutzorders bleiben beim Simulator aktiv; Order-Sperre abgegeben");
                ReleaseLock();
                // Beim nächsten Start frisch aus open-position.json abgleichen (kein veralteter Zustand im Speicher).
                if (_journal is not null && _cfg is not null) { _ctl = NewController(); _restored = false; }
            }
            base.OnStopping();
        }

        protected override void OnDispose()
        {
            lock (_lk)
            {
                _timer?.Dispose(); _timer = null;
                Log("run-end", "Instanz entfernt");
                _journal?.Dispose(); _journal = null;
                ReleaseLock();
            }
            base.OnDispose();
        }
    }
}
