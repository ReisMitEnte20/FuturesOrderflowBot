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
    /// <summary>
    /// Lädt die Kern-Bibliotheken aus dem Unterordner „FOB-Demo-lib“ (keine Vermischung mit anderen Strategien).
    /// ATAS lädt eigene Strategien als Byte-Array (die DLL bleibt ungesperrt) – dann ist <c>Assembly.Location</c> LEER. Bis 1.3.1 brach der
    /// Resolver in diesem Fall still ab, der Konstruktor fand <c>TradingBot.AtasDemo</c> nicht und ATAS konnte die Strategie nicht hinzufügen.
    /// Deshalb: Ordner aus <c>Assembly.Location</c>, sonst aus dem ATAS-Standardordner %APPDATA%\ATAS\Strategies. Init läuft im
    /// Modul-Initialisierer UND im statischen Konstruktor der Strategie (idempotent), damit der Resolver vor jedem Kern-Typ steht.
    /// </summary>
    internal static class LibResolver
    {
        private static readonly object Gate = new();
        private static bool _done;
        /// <summary>Gefundener Bibliotheksordner (…\FOB-Demo-lib) oder null.</summary>
        internal static string? LibDir { get; private set; }
        /// <summary>Woher der Ordner stammt (für Journal und Status).</summary>
        internal static string Source { get; private set; } = "nicht gesucht";

        [ModuleInitializer]
        internal static void Init()
        {
            lock (Gate)
            {
                if (_done) return;
                _done = true;
                foreach (var (dir, src) in Candidates())
                {
                    if (string.IsNullOrEmpty(dir)) continue;
                    string lib = Path.Combine(dir, "FOB-Demo-lib");
                    if (File.Exists(Path.Combine(lib, "TradingBot.AtasDemo.dll"))) { LibDir = lib; Source = src; break; }
                }
                if (LibDir is null) { Source = "FOB-Demo-lib nicht gefunden (Assembly.Location leer, %APPDATA%\\ATAS\\Strategies ohne Bibliotheken)"; return; }
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            }
        }

        private static IEnumerable<(string? Dir, string Src)> Candidates()
        {
            string loc = "";
            try { loc = typeof(LibResolver).Assembly.Location; } catch (NotSupportedException) { }
            if (!string.IsNullOrEmpty(loc)) yield return (Path.GetDirectoryName(loc), "neben der Adapter-DLL");
            yield return (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ATAS", "Strategies"), "ATAS-Strategien-Ordner (%APPDATA%)");
        }

        private static Assembly? Resolve(object? sender, ResolveEventArgs e)
        {
            string? n = new AssemblyName(e.Name).Name;
            if (n is null || !n.StartsWith("TradingBot.", StringComparison.Ordinal) || LibDir is null) return null;
            string p = Path.Combine(LibDir, n + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;   // LoadFrom: gleiche Datei → gleiche Assembly (keine doppelten Typen)
        }
    }

    /// <summary>
    /// Konto-/Verbindungsfakten so, wie ATAS 8.0.16 sie WIRKLICH liefert (per Reflexion der installierten Plattform geprüft, 21.12.2026):
    /// <list type="bullet">
    /// <item><c>ChartStrategy.Connector</c> wird von der Plattform nie gesetzt (kein Aufrufer von set_Connector) → bis 1.3.2 immer „getrennt“, „keine Stop-Orders“.</item>
    /// <item>„ATAS Sim“ ist der ATAS-Emulationsserver, Connector-Klasse <c>OFT.Sbe.SbeConnector</c>; er füllt <c>Portfolio.AccountKind</c> nicht
    /// (nur CQG/IB/NinjaTrader setzen es). Rithmic setzt dafür FCM/IB/BrokerInfo am Portfolio, CQG BrokerInfo.</item>
    /// </list>
    /// <item>Der Chart-Handelsmanager hält nur die Sammel-Fassade <c>PlatformTradingCore</c> (selbst ein IDataFeedConnector, führt ALLE Konten); die echten
    /// Connectoren liefert dahinter der Connector-Verwalter (<c>IConnectorsManager.Connectors</c>). 1.3.3 nahm die Fassade → Konto nie erkannt (Sperre).</item>
    /// Deshalb: Der Adapter sucht den Connector, dem das Portfolio GEHÖRT – im Chart-Handelsmodul (TradingManager → Felder/Connector-Listen vom Typ
    /// IDataFeedConnector, gesucht nach TYP, nicht nach verschleierten Namen) – unter allen, deren Portfolios genau dieses Portfolio enthalten, den spezifischsten.
    /// Kontoart: Meldet ATAS eine, gilt nur sie (nur „Simulator“ öffnet). Meldet ATAS keine, gilt das Konto NUR dann als Simulator, wenn der Besitzer-Connector
    /// der ATAS-Emulations-Connector ist UND das Portfolio keine Broker-Angaben trägt. Keine Namensheuristik (Kontoname zählt nie). Nichts gefunden → Sperre.
    /// </summary>
    internal static class AtasAccountProbe
    {
        internal const string AtasEmulationConnector = "OFT.Sbe.SbeConnector";
        internal const string KindFromAtas = "ATAS (Portfolio.AccountKind)";
        internal const string KindFromEmulation = "ATAS Sim: Portfolio gehört dem ATAS-Emulations-Connector (OFT.Sbe.SbeConnector), keine Broker-FCM/IB";
        private const int MaxVisited = 400;

        /// <summary>Kontoart fürs Gate + Herkunft. Reine Entscheidung (ohne ATAS-Objekte) – in der Ladeprüfung direkt getestet.</summary>
        internal static (string? Kind, string Source) Kind(string? atasKind, string? ownerType, bool hasBrokerInfo)
        {
            if (atasKind is not null) return (atasKind, KindFromAtas);
            if (ownerType == AtasEmulationConnector && !hasBrokerInfo) return (DemoGate.SimulatorKind, KindFromEmulation);
            if (ownerType is null) return (null, "kein Besitzer-Connector des Portfolios gefunden");
            return (null, hasBrokerInfo ? $"Portfolio trägt Broker-Angaben (FCM/IB) – Connector {ownerType}" : $"Connector {ownerType} meldet keine Kontoart");
        }

        internal static bool HasBrokerInfo(Portfolio p) => !string.IsNullOrEmpty(p.FcmId) || !string.IsNullOrEmpty(p.IbId) || p.BrokerInfo is not null;

        /// <summary>Connector, dem <paramref name="p"/> gehört, oder null (siehe <see cref="Resolve"/>).</summary>
        internal static IDataFeedConnector? Owner(object? tradingManager, IDataFeedConnector? direct, Portfolio? p) => Resolve(tradingManager, direct, p).Owner;

        /// <summary>
        /// Besitzer-Connector + Diagnose (nur Typnamen und Portfolio-Anzahlen, nie Kontokennungen). Halter = Connector, dessen Portfolio-Liste exakt dieses
        /// Portfolio-Objekt enthält (sonst dieselbe Kennung). ATAS 8 reicht der Chart-Strategie nur die Sammel-Fassade (PlatformTradingCore), die ALLE Konten führt;
        /// der eigentliche Connector (z. B. ATAS Sim) steckt dahinter im Connector-Verwalter. Unter mehreren Haltern zählt der spezifischste (<see cref="Pick"/>).
        /// </summary>
        internal static (IDataFeedConnector? Owner, string Detail) Resolve(object? tradingManager, IDataFeedConnector? direct, Portfolio? p)
        {
            if (p is null) return (null, "kein Portfolio");
            var (cands, container) = Scan(tradingManager, direct);
            var holders = cands.Where(c => Holds(c, p, sameObject: true)).ToList();
            bool byId = holders.Count == 0;
            if (byId) holders = cands.Where(c => Holds(c, p, sameObject: false)).ToList();
            var counts = holders.Select(PortfolioCount).ToArray();
            var isContainer = holders.Select(h => holders.Any(o => !ReferenceEquals(o, h) && Contains(h, o, container))).ToArray();
            int i = Pick(counts, isContainer);
            var owner = i < 0 ? null : holders[i];
            string Describe(IDataFeedConnector c)
            {
                int k = holders.FindIndex(h => ReferenceEquals(h, c));
                return k < 0 ? $"{c.GetType().Name}" : $"{c.GetType().Name}[{counts[k]} Portfolios{(isContainer[k] ? ", Sammel" : "")}{(ReferenceEquals(c, owner) ? ", gewählt" : "")}]";
            }
            string detail = $"{cands.Count} Connectoren, {holders.Count} führen das Portfolio{(byId ? " (nur gleiche Kennung)" : "")}: " +
                            (holders.Count == 0 ? "–" : string.Join(" · ", holders.Select(Describe))) +
                            (owner is null && holders.Count > 1 ? " → mehrdeutig, kein Besitzer" : "");
            return (owner, detail);
        }

        /// <summary>
        /// Spezifischster Halter: Wer einen anderen Halter enthält (Sammel-Fassade), fällt weg; bleiben mehrere, gewinnt eindeutig der mit den wenigsten
        /// Portfolios. Gleichstand oder kein Halter → -1 (kein Besitzer → keine Kontoart → Sperre). Reine Entscheidung – in der Ladeprüfung direkt getestet.
        /// </summary>
        internal static int Pick(int[] counts, bool[] isContainer)
        {
            int best = -1; bool tie = false;
            for (int i = 0; i < counts.Length; i++)
            {
                if (isContainer[i]) continue;
                if (best < 0 || counts[i] < counts[best]) { best = i; tie = false; }
                else if (counts[i] == counts[best]) tie = true;
            }
            return tie ? -1 : best;
        }

        internal static List<IDataFeedConnector> Candidates(object? tm, IDataFeedConnector? direct) => Scan(tm, direct).Found;

        /// <summary>
        /// Breitensuche (Tiefe 3, höchstens <see cref="MaxVisited"/> Objekte) ab dem Trading-Manager über Instanzfelder von ATAS-Objekten – auch in Connectoren
        /// hinein (die Sammel-Fassade hält den Connector-Verwalter) – plus Connector-Listen, die ATAS-Schnittstellen als IEnumerable&lt;IDataFeedConnector&gt;
        /// anbieten (Connector-Verwalter). <c>Container</c>: für jeden Connector der Connector, in dessen Innerem er zuerst gefunden wurde.
        /// </summary>
        private static (List<IDataFeedConnector> Found, Dictionary<IDataFeedConnector, IDataFeedConnector> Container) Scan(object? tm, IDataFeedConnector? direct)
        {
            var found = new List<IDataFeedConnector>();
            var container = new Dictionary<IDataFeedConnector, IDataFeedConnector>(ReferenceEqualityComparer.Instance);
            var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            if (direct is not null && seen.Add(direct)) found.Add(direct);
            if (tm is null) return (found, container);
            var level = new List<(object O, IDataFeedConnector? Anc)> { (tm, tm as IDataFeedConnector) };
            seen.Add(tm);
            if (tm is IDataFeedConnector root) found.Add(root);
            void Add(IDataFeedConnector c, IDataFeedConnector? anc)
            {
                found.Add(c);
                if (anc is not null && !ReferenceEquals(anc, c)) container[c] = anc;
            }
            for (int depth = 0; depth < 3 && level.Count > 0 && seen.Count < MaxVisited; depth++)
            {
                var next = new List<(object, IDataFeedConnector?)>();
                foreach (var (o, anc) in level)
                {
                    foreach (var v in FieldValues(o))
                    {
                        if (!seen.Add(v)) continue;
                        if (v is IDataFeedConnector c) Add(c, anc);
                        foreach (var x in ExposedConnectors(v)) if (seen.Add(x)) Add(x, v as IDataFeedConnector ?? anc);
                        if (IsPlatformObject(v)) next.Add((v, v as IDataFeedConnector ?? anc));
                    }
                }
                level = next;
            }
            return (found, container);
        }

        /// <summary>Connectoren aus Eigenschaften von ATAS-Schnittstellen vom Typ IEnumerable&lt;IDataFeedConnector&gt; (z. B. Connector-Verwalter). Nach TYP, nicht nach Namen.</summary>
        private static List<IDataFeedConnector> ExposedConnectors(object o)
        {
            var list = new List<IDataFeedConnector>();
            if (o is string || o is Delegate) return list;
            Type[] ifaces;
            try { ifaces = o.GetType().GetInterfaces(); } catch { return list; }
            foreach (var i in ifaces)
            {
                if (!IsPlatformType(i)) continue;
                PropertyInfo[] props;
                try { props = i.GetProperties(); } catch { continue; }
                foreach (var prop in props)
                {
                    if (!prop.CanRead || prop.GetIndexParameters().Length > 0 || !IsConnectorSequence(prop.PropertyType)) continue;
                    try
                    {
                        if (prop.GetValue(o) is not System.Collections.IEnumerable e) continue;
                        int n = 0;
                        foreach (var x in e) { if (x is IDataFeedConnector c && !list.Contains(c)) list.Add(c); if (++n >= 64) break; }
                    }
                    catch { }   // Liste ändert sich gerade → diesmal ohne diese Quelle (nächster Takt sucht neu)
                }
            }
            return list;
        }

        private static bool IsConnectorSequence(Type t) =>
            t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>) && typeof(IDataFeedConnector).IsAssignableFrom(t.GetGenericArguments()[0]);

        private static bool IsPlatformType(Type t)
        {
            string? an = t.Assembly.GetName().Name;
            return an is not null && (an.StartsWith("OFT.", StringComparison.Ordinal) || an.StartsWith("ATAS.", StringComparison.Ordinal));
        }

        /// <summary>Enthält <paramref name="outer"/> den Connector <paramref name="inner"/> (über die Fundkette der Suche)?</summary>
        private static bool Contains(IDataFeedConnector outer, IDataFeedConnector inner, Dictionary<IDataFeedConnector, IDataFeedConnector> container)
        {
            var x = inner;
            for (int guard = 0; guard < 32 && container.TryGetValue(x, out var up); guard++)
            {
                if (ReferenceEquals(up, outer)) return true;
                x = up;
            }
            return false;
        }

        private static int PortfolioCount(IDataFeedConnector c)
        {
            try { return (c.Portfolios ?? Enumerable.Empty<Portfolio>()).ToList().Count; } catch { return int.MaxValue; }
        }

        private static IEnumerable<object> FieldValues(object o)
        {
            var list = new List<object>();
            for (var t = o.GetType(); t is not null && t != typeof(object); t = t.BaseType)
            {
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.FieldType.IsValueType || f.FieldType == typeof(string) || typeof(Delegate).IsAssignableFrom(f.FieldType)) continue;
                    object? v;
                    try { v = f.GetValue(o); } catch { continue; }
                    if (v is not null) list.Add(v);
                }
            }
            return list;
        }

        private static bool IsPlatformObject(object v)
        {
            if (v is string || v is Delegate || v is System.Collections.IEnumerable) return false;
            return IsPlatformType(v.GetType());
        }

        private static bool Holds(IDataFeedConnector c, Portfolio p, bool sameObject)
        {
            try
            {
                foreach (var x in (c.Portfolios ?? Enumerable.Empty<Portfolio>()).ToList())
                {
                    if (x is null) continue;
                    if (sameObject ? ReferenceEquals(x, p) : (!string.IsNullOrEmpty(p.AccountID) && string.Equals(x.AccountID, p.AccountID, StringComparison.Ordinal))) return true;
                }
            }
            catch { }   // Liste ändert sich gerade → diesmal nicht bestätigt (Sperre), nächster Takt prüft neu
            return false;
        }
    }

    [DisplayName("FOB · NY-POC + Eröffnungs-Pullback · DEMO")]
    [Description("B/R0: NY-POC V1 + OIP-P, 3 MNQ, Market-Einstieg, Stop + Ziel 2R (OCO), Close-out. Orders nur an ATAS-Simulator + freigegebenes Sim-Portfolio. Standard: AUS.")]
    public class FobBr0DemoStrategy : ChartStrategy
    {
        public const string AdapterVersion = "1.3.5";
        /// <summary>Kennung technischer Simulator-Tests: eigene Signal-Art, im Dashboard getrennt, nie in der B/R0-Statistik.</summary>
        public const string TechKind = DemoTechGuard.Kind;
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
        private decimal _bboBid, _bboAsk; private DateTime _bboBidWall = DateTime.MinValue, _bboAskWall = DateTime.MinValue;
        private string? _lastPortfolioId;
        private Timer? _timer;
        private bool _restored;
        private string _lastBlockText = "";
        private long _tradesReceived;
        private readonly DemoTechGuard _tech = new();   // technischer Test läuft: an seinem Ende wird IMMER entschärft (keine Freigabe bleibt stehen)
        private bool TechActive => _ctl is not null && _ctl.Phase != DemoPhase.Flat && (_ctl.CurrentSignalId?.StartsWith("TECH-", StringComparison.Ordinal) ?? false);

        private static DateTimeOffset Now => DateTimeOffset.UtcNow;
        private static DateTimeOffset Utc(DateTime t) => new(t.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : t.ToUniversalTime());

        /// <summary>Resolver garantiert VOR dem ersten Konstruktor (Feld-Initialisierer nutzen Kern-Typen aus TradingBot.AtasDemo).</summary>
        static FobBr0DemoStrategy() => LibResolver.Init();

        public FobBr0DemoStrategy()
        {
            // Kein Timer hier: ATAS erzeugt schon beim Auswählen im Dialog eine Instanz. Der Timer startet erst mit dem Journal (EnsureCore).
            string? lib = LibResolver.LibDir;
            _cfg = lib is null ? null : DemoConfig.TryLoad(Path.Combine(lib, "config"), out _cfgError);
            if (_cfg is null) _cfgError ??= LibResolver.Source;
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
                Log("run-start", $"Adapter {AdapterVersion}, {Br0Core.Name} {Br0Core.Version}. Standard: NICHT scharf. Bibliotheken: {LibResolver.Source}." + (_cfg is null ? " Konfiguration fehlt: " + _cfgError : ""));
                _timer ??= new Timer(_ => Tick(), null, 5000, 5000);   // Status/Uhr erst für eine Instanz, die wirklich auf einem Chart rechnet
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
                try { JournalQuote(s); } catch (Exception ex) { try { Log("error", "Kursprotokoll: " + ex.Message); } catch { } }
                Exec(_ctl!.OnSignal(s, Now, w!.CloseOutUtc, gate, QuoteBid(), QuoteAsk()));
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

        // ATAS 8 liefert Security.BestBid/AskPrice im Simulator teils als 0 – daher bestes Geld/Brief
        // zusätzlich aus OnBestBidAskChanged mitführen. Nur frische Kurse (≤ 30 s), sonst null (fail-closed).
        protected override void OnBestBidAskChanged(MarketDataArg depth)
        {
            if (depth.Price <= 0) return;
            lock (_lk)
            {
                if (depth.IsAsk) { _bboAsk = depth.Price; _bboAskWall = DateTime.UtcNow; }
                else if (depth.IsBid) { _bboBid = depth.Price; _bboBidWall = DateTime.UtcNow; }
            }
        }

        private const double MaxQuoteAgeSeconds = 30;

        /// <summary>Geld/Brief für Gate und Order: 1. Security.BestBid/AskPrice (Alter unbekannt), 2. letzter OnBestBidAskChanged-Kurs ≤ 30 s, sonst null.</summary>
        private (decimal? Px, string Source, double? AgeMs) Quote(bool ask)
        {
            decimal sec = ask ? Security?.BestAskPrice ?? 0 : Security?.BestBidPrice ?? 0;
            if (sec > 0) return (sec, "Security", null);
            lock (_lk)
            {
                decimal px = ask ? _bboAsk : _bboBid; var wall = ask ? _bboAskWall : _bboBidWall;
                if (px <= 0 || wall == DateTime.MinValue) return (null, "kein Kurs", null);
                double age = (DateTime.UtcNow - wall).TotalMilliseconds;
                return age <= MaxQuoteAgeSeconds * 1000 ? (px, "BBO-Ereignis", age) : (null, $"BBO-Ereignis zu alt ({age / 1000:0} s)", age);
            }
        }

        private decimal? QuoteAsk() => Quote(true).Px;
        private decimal? QuoteBid() => Quote(false).Px;

        /// <summary>Für Status/Dashboard: Geld, Brief, Quelle und Alter (nur lesend).</summary>
        private object QuoteStatus()
        {
            var a = Quote(true); var b = Quote(false);
            return new { bid = b.Px, ask = a.Px, bidSource = b.Source, askSource = a.Source, bidAgeMs = b.AgeMs, askAgeMs = a.AgeMs, maxAgeSeconds = MaxQuoteAgeSeconds };
        }

        /// <summary>Kurse zum Signalzeitpunkt protokollieren: Signalpreis, erwarteter Fill und dessen Quelle (Brief/Geld oder Rückfall Signalpreis).</summary>
        private void JournalQuote(Br0Signal s)
        {
            var a = Quote(true); var b = Quote(false);
            var side = s.Long ? a : b;
            decimal expected = side.Px ?? s.RefPrice;
            string F(decimal? x) => x?.ToString(CultureInfo.InvariantCulture) ?? "";
            string A(double? x) => x is { } v ? v.ToString("0", CultureInfo.InvariantCulture) : "";
            _journal!.Write(new DemoEvent
            {
                T = DemoJson.Iso(Now), Type = "quote", Sig = s.Id, Kind = s.Kind, Session = s.Session, Day = s.Day, Side = s.Long ? "Long" : "Short", Ref = s.RefPrice, Px = expected, Stop = s.Stop,
                Text = side.Px is null ? $"Erwarteter Fill = Signalpreis {F(s.RefPrice)} (kein frischer {(s.Long ? "Brief" : "Geld")}kurs: {side.Source})" : $"Erwarteter Fill {F(expected)} = {(s.Long ? "Brief" : "Geld")}kurs ({side.Source})",
                Info = new Dictionary<string, string>
                {
                    ["bid"] = F(b.Px), ["ask"] = F(a.Px), ["bidSource"] = b.Source, ["askSource"] = a.Source, ["bidAgeMs"] = A(b.AgeMs), ["askAgeMs"] = A(a.AgeMs),
                    ["expected"] = F(expected), ["expectedSource"] = side.Px is null ? "Signalpreis" : (s.Long ? "Brief" : "Geld") + " · " + side.Source,
                },
            });
        }

        // ---------- Gate ----------
        /// <summary>
        /// Konto-/Verbindungsfakten fürs Gate. Verbindung, Stop-Orders und OCO kommen vom Connector, dem das Portfolio gehört (ATAS 8 setzt
        /// <c>Connector</c> der Strategie nie); die Kontoart von ATAS oder – nur ohne ATAS-Angabe – aus dem Besitzer-Connector (siehe <see cref="AtasAccountProbe"/>).
        /// </summary>
        private SimulatorFacts Facts() => FactsWithSource().Facts;

        private (SimulatorFacts Facts, string KindSource, string? OwnerType, bool BrokerInfo) FactsWithSource()
        {
            var p = Portfolio;
            bool replay = false;
            try { replay = p is not null && ATAS.DataFeedsCore.Extensions.IsReplay(p); } catch { replay = true; }
            var owner = OwnerConnector(p);
            string? ownerType = owner?.GetType().FullName;
            bool broker = false;
            try { broker = p is not null && AtasAccountProbe.HasBrokerInfo(p); } catch { broker = true; }
            var (kind, source) = AtasAccountProbe.Kind(p?.AccountKind?.ToString(), ownerType, broker);
            bool connected = false, stops = false, oco = false;
            try { connected = owner?.IsConnected ?? false; stops = owner?.IsSupportedStopOrders ?? false; oco = owner?.IsSupportedServerOCO ?? false; } catch { connected = stops = oco = false; }
            return (new SimulatorFacts(kind, p?.IsRealAccount ?? true, replay, p?.AccountID, connected, stops, oco), source, ownerType, broker);
        }

        private sealed record OwnerCache(Portfolio? P, IDataFeedConnector? C, string Detail, DateTime At);
        private OwnerCache? _owner;

        /// <summary>Besitzer-Connector des Portfolios, höchstens alle 5 s neu gesucht (Reflexion); Portfoliowechsel → sofort neu.</summary>
        private IDataFeedConnector? OwnerConnector(Portfolio? p) => OwnerLookup(p).C;

        private OwnerCache OwnerLookup(Portfolio? p)
        {
            var o = _owner;
            if (o is not null && p is not null && ReferenceEquals(o.P, p) && (DateTime.UtcNow - o.At).TotalSeconds < 5) return o;
            IDataFeedConnector? c = null; string detail;
            try { (c, detail) = AtasAccountProbe.Resolve(TradingManager, Connector, p); } catch (Exception ex) { c = null; detail = "Suche fehlgeschlagen: " + ex.GetType().Name; }
            var n = new OwnerCache(p, c, detail, DateTime.UtcNow);
            _owner = n;
            return n;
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
            Log("armed", $"Neue Einstiege erlaubt (Simulator positiv erkannt: {FactsWithSource().KindSource}; Portfolio freigegeben). Connector: Stop-Orders {(f.SupportsStopOrders ? "ja" : "nein")}, " +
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
                        feed = new { lastTradeWallUtc = _lastTradeWall == DateTime.MinValue ? null : DemoJson.Iso(Utc(_lastTradeWall)), lastTradeMarketUtc = _lastTradeMarket == DateTime.MinValue ? null : DemoJson.Iso(Utc(_lastTradeMarket)), connected = OwnerConnector(Portfolio)?.IsConnected ?? false },
                        lastBarCloseUtc = _engine.LastBarClose is { } lb ? DemoJson.Iso(lb) : null,
                        tradesReceived = _tradesReceived, account = AccountStatus(), session = SessionStatus(now), techActive = TechActive, techRunning = _tech.Running, quote = QuoteStatus(),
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
                expectedContract = ChartGate.FrontContract(_cfg?.Instrument, Now),
                rollCalendarUntil = _cfg?.Instrument.Rolls?.ValidUntil.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            };
        }

        /// <summary>Konto-Prüfung wie vor jeder Order (nur lesend): positiv als ATAS-Simulator erkannt + exakt freigegebenes Portfolio.</summary>
        private object AccountStatus()
        {
            var (f, kindSource, ownerType, broker) = FactsWithSource();
            var b = DemoGate.AccountBlockers(f, ApprovedPortfolio?.Trim());
            return new
            {
                ok = b.Count == 0, blockers = b, kind = f.AccountKind, kindSource, connector = ownerType, owners = OwnerLookup(Portfolio).Detail, brokerInfo = broker,
                atasKind = Portfolio?.AccountKind?.ToString(), isReal = f.IsRealAccount, replay = f.IsReplay, connected = f.Connected,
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
                feed = new { lastTradeWallUtc = _lastTradeWall == DateTime.MinValue ? null : DemoJson.Iso(Utc(_lastTradeWall)), connected = OwnerConnector(Portfolio)?.IsConnected ?? false },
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
        /// Technischer Simulator-Test – Logik und ALLE Abbruchpfade im getesteten Kern (<see cref="DemoTechGuard.Run"/>): kein Kurs, Gate gesperrt,
        /// Ablehnung, Ausnahme → sofort entschärft. Laufender Test: Ende (flach/gesperrt/Zeitgrenze) wird in Gate() und Tick() erkannt → entschärft.
        /// Entschärfen storniert nichts; Schutzorders bleiben. Läuft durch denselben Order-Controller; Shadow-Modell und B/R0-Engine sehen ihn nicht.
        /// </summary>
        private void TechTest()
        {
            EnsureCore();
            _chartBlockers = CheckChart();
            _tech.Run(new DemoTechPorts
            {
                CoreReady = () => _ctl is not null && _engine is not null && _cfg is not null,
                Phase = () => _ctl?.Phase ?? DemoPhase.Halted,
                IsArmed = () => _arming.Armed,
                Arm = Arm,
                Gate = Gate,
                Ask = QuoteAsk,
                Bid = QuoteBid,
                Tick = () => _cfg!.Instrument.TickSize,
                Day = TechDay,
                Now = () => Now,
                Signal = (sig, now, closeOut, g, bid, ask) => _ctl!.OnSignal(sig, now, closeOut, g, bid, ask),
                Exec = Exec,
                Disarm = DisarmAfterTech,
                Log = Log,
            });
        }

        /// <summary>Tag wie die B/R0-Signale (Session-Tag), damit die B/R0-Tagesregel (OIP-P nur vor V1) nie zurückgesetzt wird.</summary>
        private string TechDay()
        {
            var now = Now;
            DateOnly? wd = _engine?.WindowOf(now)?.Day;
            if (wd is null && _engine?.Facts(now).NextStartUtc is { } ns) wd = _engine.WindowOf(ns)?.Day;
            return (wd ?? DateOnly.FromDateTime(now.UtcDateTime)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        /// <summary>Nur entschärfen – storniert keine Order, Schutz einer offenen Position bleibt.</summary>
        private void DisarmAfterTech(string why)
        {
            _arming.Disarm(why + " – neue Einstiege AUS");
            Log("tech-test-end", why + ". Strategie NICHT scharf. Für B/R0 bewusst neu scharf schalten.");
        }

        /// <summary>Vor JEDER Order-Entscheidung (Gate) und alle 5 s: laufender Test beendet (flach/gesperrt/Zeitgrenze) → entschärfen.</summary>
        private void TechEndCheck()
        {
            if (_ctl is null) return;
            if (_tech.EndNow(_ctl.Phase, Now) is { } why) DisarmAfterTech("Technischer Test " + why);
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
