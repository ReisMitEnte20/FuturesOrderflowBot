using TradingBot.DevDashboard.Services;
using TradingBot.DevDashboard.Services.Quant;
using TradingBot.DevDashboard.Services.Sessions;
using TradingBot.Quant.Research;

var builder = WebApplication.CreateBuilder(args);

// API-only Host: Die einzige Benutzeroberflaeche ist das separate React-Dashboard (Vite, http://127.0.0.1:5899).
// Dieser .NET-Host liefert ausschliesslich die JSON-APIs unter /api/* (Backtest, Quant, Rithmic-Marktdaten).
// Es wird KEINE serverseitige Blazor-UI mehr registriert oder ausgeliefert. Keine Order-/Broker-/Execution-Referenz.

// Read-only API-Services (keine Order-/Broker-/Execution-Referenz).
var repoRoot = RepoLocator.FindRoot(builder.Environment.ContentRootPath);
// Ablage für Läufe, Register und Mitschnitte. Standard: <Repo>/artifacts. Artifacts:Root erlaubt, neuen Code gegen das bestehende,
// zentrale Register laufen zu lassen (z. B. A:\Projects\FOB-prop-ready\artifacts), ohne Daten zu kopieren oder zu verschieben.
var artifactsRoot = builder.Configuration["Artifacts:Root"] is { Length: > 0 } arRoot ? Path.GetFullPath(arRoot) : Path.Combine(repoRoot ?? AppContext.BaseDirectory, "artifacts");
// Lokale Rithmic-Einstellungen (AppName, weitere Gateways) – gitignored, keine Passwörter hier ablegen.
if (repoRoot is not null)
{
    builder.Configuration.AddJsonFile(Path.Combine(repoRoot, "config", "marketdata", "rithmic.local.json"), optional: true, reloadOnChange: false);
    // Lokale KI (Abschnitt "LocalLlm": BaseUrl, Model, ApiKey, AllowRemoteHost) – gitignored, siehe docs/LOCAL_LLM.md.
    builder.Configuration.AddJsonFile(Path.Combine(repoRoot, "config", "llm", "local-llm.local.json"), optional: true, reloadOnChange: false);
}
builder.Services.AddSingleton<RithmicDashboardService>(); // Marktdaten-API /api/rithmic (standardmaessig deaktiviert)
// Die frueheren Blazor-UI-Demo-Services (ProjectStatus/GitInfo/ConfigOverview/PaperDemo/ResearchDemo/ReplayDemo/
// SierraBacktestReplay) werden nicht mehr registriert: sie dienten ausschliesslich den entfernten Razor-Seiten.
// Die Klassen (read-only Simulation) bleiben samt Tests erhalten, sind aber nicht mehr Teil des ausgelieferten Hosts.
var backtestApi = new BacktestApiService(repoRoot);
builder.Services.AddSingleton(backtestApi); // OHLC-BACKTEST (Simulation-only, keine Execution/Broker)
// TICK-REPLAY / ORDERFLOW-CHART (read-only): echte Trades je Handelstag portionsweise fuer das Research-Dashboard.
// Standard: ALLE Collections im Datenordner des ATAS Session Collectors (TickReplay:CollectionsRoot, Standard
// F:\ATAS_Data\ATAS_Data Collection\Collections). Wird TickReplay:CollectionDir gesetzt (z. B. per Umgebungsvariable
// TickReplay__CollectionDir), gilt nur diese eine Collection. Der Cache liegt standardmaessig unter artifacts/ (gitignored);
// Originaldaten werden nur gelesen.
var tickReplayCollection = builder.Configuration["TickReplay:CollectionDir"];
var tickReplayRoot = builder.Configuration["TickReplay:CollectionsRoot"] ?? @"F:\ATAS_Data\ATAS_Data Collection\Collections";
var tickReplayCache = builder.Configuration["TickReplay:CacheDir"]
    ?? Path.Combine(artifactsRoot, "tickreplay-cache");
// London liegt in einem EIGENEN Datenordner (TickReplay:LondonCollectionsRoot); beide Ordner werden nur gelesen, keine CSV wird
// kopiert. Welche Sessions angeboten werden, steht im Sessionplan config/sessions/london-newyork*.json.
var tickReplayLondonRoot = builder.Configuration["TickReplay:LondonCollectionsRoot"] ?? @"F:\ATAS_Data\ATAS_Data Collection(London)\Collections";
TradingBot.DevDashboard.Services.Sessions.SessionScheduleFile? sessionSchedule = null;
try { if (repoRoot is not null) sessionSchedule = SessionScheduleFile.Load(repoRoot).File; } catch (Exception) { /* ohne Plan: nur New York wie bisher */ }
var tickReplay = string.IsNullOrWhiteSpace(tickReplayCollection)
    ? sessionSchedule is null
        ? TickReplayService.ForCollectionsRoot(tickReplayRoot, tickReplayCache)
        : TickReplayService.ForCollectionsRoots(new[] { tickReplayRoot, tickReplayLondonRoot }, tickReplayCache, sessionSchedule.Definitions())
    : new TickReplayService(tickReplayCollection, tickReplayCache);
builder.Services.AddSingleton(tickReplay);
// ATAS-Demo-Journal (nur lesen; der Adapter in ATAS schreibt). Keine Orders, keine Execution-Referenz.
builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Demo.DemoJournalService(repoRoot ?? AppContext.BaseDirectory));
builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Demo.TickDbService());
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.PulseLab.PulseFeed(
    () => sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.TickDbService>().Root, repoRoot));
builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.DataCenter.DataCenterService());
// GENESIS-Forschungsstand (nur lesen): Experiment-Register, Datenabdeckung, Kostenhülle. Startet keine Läufe.
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Research.GenesisResearchService(
    repoRoot, sp.GetRequiredService<TradingBot.DevDashboard.Services.DataCenter.DataCenterService>()));
// Forschungs-Trade-Ledger (nur lesen; erzeugt von research/genesis-engine/export_ledger.py außerhalb des Repos).
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Research.ResearchLedgerService(
    sp.GetRequiredService<TradingBot.DevDashboard.Services.Research.GenesisResearchService>()));
// Trade-Replay einzelner Forschungs-Trades (nur lesen; erzeugt von research/genesis-engine/export_trades.py außerhalb des Repos).
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Research.ResearchTradeReplayService(
    sp.GetRequiredService<TradingBot.DevDashboard.Services.Research.GenesisResearchService>()));
// PROJECT NEXUS: Research Lab (nur lesen) + Blind Replay (serverseitiger Cursor, Hashkette). Sitzungspakete erzeugt
// research/nexus/session_export.py außerhalb des Repos (Standard: _state\nexus neben der GENESIS-Tickdatenbank). Virtuell, keine Orders.
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Research.Nexus.NexusLabService(
    TradingBot.DevDashboard.Services.Research.Nexus.NexusConfig.Load(repoRoot, builder.Configuration["Nexus:Root"],
        () => sp.GetRequiredService<TradingBot.DevDashboard.Services.DataCenter.DataCenterService>().GenesisRoot())));
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Research.Nexus.NexusBlindService(
    sp.GetRequiredService<TradingBot.DevDashboard.Services.Research.Nexus.NexusLabService>()));
builder.Services.AddSingleton<TradingBot.DevDashboard.Services.Demo.DemoControlService>();
// Prop-Readiness Gate T (nur lesen, vorregistrierte Schwellen aus docs/PROP_READINESS_GATES.md). Schaltet nichts frei.
builder.Services.AddSingleton<TradingBot.DevDashboard.Services.Demo.PropGateService>();
// LONDON + NEW YORK (gemeinsamer Lauf, eine Strategie, ein Konto) – Plan und Lauf ueber die bestehende Tick-Engine; Laeufe
// liegen lokal unter artifacts/sessions-runs (gitignored).
builder.Services.AddSingleton(new SessionPlanService(tickReplay, repoRoot ?? AppContext.BaseDirectory));
builder.Services.AddSingleton(sp => new SessionRunService(sp.GetRequiredService<SessionPlanService>(), backtestApi,
    Path.Combine(artifactsRoot, "sessions-runs")));
// Tick-Datenquelle im Backtesting (je Handelstag; manifest-geprüfter Import, nur lesend): nur wenn eine einzelne
// Collection ausdruecklich konfiguriert ist (TickReplay:CollectionDir).
if (!string.IsNullOrWhiteSpace(tickReplayCollection))
    backtestApi.Ticks.CollectionManifest = Path.Combine(tickReplayCollection, "collection_manifest.json");
// QUANT-RESEARCH (Auswertung, Validierung, Monte Carlo, Overfitting) — rechnet ausschließlich lokal
// auf den Ergebnissen der OHLC-Engine. Keine Broker-/Marktdaten-Calls, keine Orders.
builder.Services.AddSingleton(new QuantApiService(backtestApi, repoRoot, artifactsRoot));
builder.Services.AddSingleton<QuantJobManager>();
// RESEARCH-ORCHESTRIERUNG — kettet die vorhandenen Quant-Schritte zu EINEM Lauf; Ergebnisse werden dauerhaft
// unter artifacts/quant/registry/research abgelegt. Kein automatischer Holdout-Verbrauch, keine Broker-Calls.
builder.Services.AddSingleton(sp => new ResearchRunStore(sp.GetRequiredService<QuantApiService>().RegistryDir));
builder.Services.AddSingleton(sp => new ResearchOrchestrator(
    sp.GetRequiredService<QuantApiService>(),
    sp.GetRequiredService<QuantJobManager>(),
    sp.GetRequiredService<ResearchRunStore>()));
// BACKTESTING (Ein-Knopf-Bericht + Vergleich gespeicherter Berichte) — nutzt Orchestrator/Quant-Bausteine, keine Orders.
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Quant.Report.BacktestingService(
    sp.GetRequiredService<QuantApiService>(), sp.GetRequiredService<ResearchOrchestrator>()));
// PROJECT ALPHA – Research Lab (nur lesen): Forschungsordner (AlphaHome) + research/alpha + config/propfirms. Startet keine Prozesse.
builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Alpha.AlphaLabService(
    TradingBot.Alpha.AlphaHome.Resolve(), repoRoot ?? TradingBot.Alpha.AlphaHome.RepoRoot()));

// JSON: Enums als Strings (z. B. ExitReason) für das React-Frontend.
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

// CORS: das separate React-Dashboard (Vite) darf die API lokal aufrufen.
const string ReactCors = "react-dashboard";
builder.Services.AddCors(o => o.AddPolicy(ReactCors, p => p
    // 5900 = zweite lokale Vite-Instanz (z. B. Prüfung eines Worktrees neben dem laufenden Dashboard auf 5899).
    .WithOrigins("http://127.0.0.1:5899", "http://localhost:5899", "http://127.0.0.1:5900", "http://localhost:5900", "http://127.0.0.1:4173", "http://localhost:4173", "http://127.0.0.1:5999", "http://localhost:5999")
    .AllowAnyHeader().AllowAnyMethod()));

// MARKTDATEN (nur lesend): ATAS → lokale Bridge (TCP 127.0.0.1) → AtasLiveFeed → /api/marketdata. Keine Orders, keine Broker-API.
var liveSchedule = sessionSchedule?.Schedule();
// Tagesprotokoll des Demo-Bots (nur lesend): nachgerechnet aus den Journal-Kerzen mit demselben Kern, auch an Tagen ohne Trade.
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Demo.DemoDayTraceService(sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.DemoJournalService>(), liveSchedule));
var atasLiveFeed = new TradingBot.DevDashboard.Services.Live.AtasLiveFeed(sessionOf: t =>
{
    if (liveSchedule is null) return "unbekannt (kein Sessionplan)";
    var st = liveSchedule.StateAt(t);
    return st.Current is { } c ? c.Label : "außerhalb London/New York";
});
var atasLivePort = int.TryParse(builder.Configuration["AtasLive:Port"], out var alp) ? alp : 5036;
// Mehrere Charts gleichzeitig: jede Bridge-Verbindung ist eine Quelle; Marktdaten je Instrument nur aus einer Quelle verbucht.
// Ort der Mitschnitte: AtasLive:CaptureRoot > maschinenlokale Festlegung (%APPDATA%\FOB\forward-register.json, captureRoot) > artifacts/atas-capture des Repos.
// Gleicher Rohstrom, nur ein anderes Verzeichnis (Datenlaufwerk statt Repo-Laufwerk); Einlesen und Shadow-Diagnose lesen denselben Ort.
var forwardMarkerPath = builder.Configuration["ForwardAutoIngest:Marker"] is { Length: > 0 } fmp ? fmp : TradingBot.DevDashboard.Services.Research.ForwardAuto.DefaultMarkerPath();
var forwardSetup = TradingBot.DevDashboard.Services.Research.ForwardAuto.LoadSetup(forwardMarkerPath);
var atasCaptureRootDefault = Path.Combine(artifactsRoot, "atas-capture");
var atasCaptureRoot = TradingBot.DevDashboard.Services.Research.ForwardAuto.CaptureRoot(builder.Configuration["AtasLive:CaptureRoot"], forwardSetup, atasCaptureRootDefault);
var chartSources = new TradingBot.DevDashboard.Services.Live.ChartSourceRegistry(atasLiveFeed)
    { Capture = new TradingBot.DevDashboard.Services.Live.AtasCaptureWriter(atasCaptureRoot) };
var atasLiveListener = new TradingBot.DevDashboard.Services.Live.AtasLiveListener(atasLiveFeed, chartSources, atasLivePort);
builder.Services.AddSingleton(atasLiveFeed);
builder.Services.AddSingleton(chartSources);
builder.Services.AddSingleton(atasLiveListener);
builder.Services.AddHostedService(_ => atasLiveListener);
builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Live.RecordingProvenanceService(
    builder.Configuration["DataAudit:Root"] ?? Path.Combine(artifactsRoot, "data-audit")));

// MULTI-TIMEFRAME-LAUF (5m/1m/rangeXV) über die bestehende Tick-Engine + Entscheidungsspur + Trade-Rewind (artifacts/mtf-runs, gitignored).
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Mtf.MtfRunService(backtestApi, tickReplay,
    sp.GetRequiredService<TradingBot.DevDashboard.Services.Live.RecordingProvenanceService>(),
    Path.Combine(artifactsRoot, "mtf-runs"))
{
    CaptureRoot = atasCaptureRoot,
    RangeScaleBySession = sessionSchedule?.Sessions.Where(s => s.RangeXvScale is > 0).ToDictionary(s => s.Key, s => s.RangeXvScale!.Value) ?? new Dictionary<string, int>(),
    ContextChartScales = sessionSchedule?.ContextChartScales ?? new Dictionary<string, int>(),
    // Paper: Mitschrift je Paper-Lauf (artifacts/paper-runs, gitignored) und Sessionplan für die durchgehende Sessionregel.
    PaperRoot = Path.Combine(artifactsRoot, "paper-runs"),
    Schedule = liveSchedule,
    InventoryCacheDir = Path.Combine(artifactsRoot, "tick-sessions"),
});
// PAPER (nur lokale simulierte Fills über die bestehende Engine; liest den laufenden ATAS-Mitschnitt nur, kein Broker, keine Orders nach außen).
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Paper.PaperService(sp.GetRequiredService<TradingBot.DevDashboard.Services.Mtf.MtfRunService>(),
    atasCaptureRoot, Path.Combine(artifactsRoot, "paper-runs"), liveSchedule));
// ATAS-Paritätsabnahme: Referenzmitschnitt (artifacts/atas-capture) gegen Strategieeingang; Berichte getrennt von der Ergebnisliste.
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Mtf.AtasParityService(sp.GetRequiredService<TradingBot.DevDashboard.Services.Mtf.MtfRunService>(),
    atasCaptureRoot, Path.Combine(artifactsRoot, "atas-parity")));

// STRATEGIESUCHE V2 (Kerzenvarianten A/B/C, nur Simulation; Regeln: docs/STRATEGY_RESEARCH_V2_FREEZE.md)
if (liveSchedule is not null)
    builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Research.StrategySearchService(backtestApi, liveSchedule,
        Path.Combine(artifactsRoot, "strategy-research", "candles"),
        Path.Combine(artifactsRoot, "strategy-research", "runs")));
// FEHLAUSBRUCH – ORDERFLOW AM 1M-SCHLUSS (Regel vorab: docs/ORDERFLOW_1M_VARIANTS.md; Daten: docs/SESSION_DATA_INVENTORY.md). Nur Simulation.
if (liveSchedule is not null)
    builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Research.OrderflowVariantService(backtestApi, liveSchedule,
        Path.Combine(artifactsRoot, "strategy-research", "candles"),
        Path.Combine(artifactsRoot, "strategy-research", "footprint1m"),
        Path.Combine(artifactsRoot, "strategy-research", "orderflow-runs"),
        Path.Combine(artifactsRoot, "strategy-research", "runs"),
        sessionSchedule?.ContextChartScales.GetValueOrDefault("1m") ?? 4));
// MOMENTUM AM PREISLEVEL (POI): Regeln vorab docs/POI_MOMENTUM_RULES.md; 448 Sessions + Tick-Studie London 03.12. Nur Simulation, keine Orders.
if (liveSchedule is not null)
    builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Research.PoiMomentumService(backtestApi, liveSchedule,
        Path.Combine(artifactsRoot, "strategy-research", "candles"),
        Path.Combine(artifactsRoot, "strategy-research", "candles-fresh"),
        Path.Combine(artifactsRoot, "strategy-research", "footprint1m"),
        Path.Combine(artifactsRoot, "strategy-research", "poi-runs"),
        atasCaptureRoot, Path.Combine(artifactsRoot, "tick-sessions"),
        sessionSchedule?.ContextChartScales.GetValueOrDefault("1m") ?? 4));
// NY POC REACTION V1: eingefrorene Einzelstrategie (docs/NY_POC_REACTION_V1.md) – Backtest, Kennzahlen, Monte Carlo, Auswahlbias. Nur Simulation.
if (liveSchedule is not null)
    builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Research.NyPocV1Service(backtestApi, liveSchedule,
        Path.Combine(artifactsRoot, "strategy-research", "candles"),
        Path.Combine(artifactsRoot, "strategy-research", "candles-fresh"),
        Path.Combine(artifactsRoot, "strategy-research", "footprint1m"),
        Path.Combine(artifactsRoot, "strategy-research", "poi-runs"),
        Path.Combine(artifactsRoot, "strategy-research", "nypoc-runs"),
        sessionSchedule?.ContextChartScales.GetValueOrDefault("1m") ?? 4));
// MNQ ORDERFLOW SCALPER (docs/SCALPER_RULES.md): S1–S6 + Kombi, Management-Pläne, Vergleich mit NY POC V1. Nur Simulation – keine Orders.
if (liveSchedule is not null)
    builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Research.ScalperService(backtestApi, liveSchedule,
        Path.Combine(artifactsRoot, "strategy-research", "candles"),
        Path.Combine(artifactsRoot, "strategy-research", "footprint1m"),
        Path.Combine(artifactsRoot, "strategy-research", "nypoc-runs"),
        Path.Combine(artifactsRoot, "strategy-research", "scalp-runs"),
        sessionSchedule?.ContextChartScales.GetValueOrDefault("1m") ?? 4));
// SMART POI ORDERFLOW SCALPER (docs/SMART_POI_RULES.md): Zonen, Bestätigungen, Strategien A–E, Ablation, Vergleich mit NY POC V1. Nur Simulation – keine Orders.
if (liveSchedule is not null)
    builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Research.SmartPoiService(backtestApi, liveSchedule,
        Path.Combine(artifactsRoot, "strategy-research", "candles"),
        Path.Combine(artifactsRoot, "strategy-research", "footprint1m"),
        Path.Combine(artifactsRoot, "strategy-research", "nypoc-runs"),
        Path.Combine(artifactsRoot, "strategy-research", "smartpoi-runs"),
        sessionSchedule?.ContextChartScales.GetValueOrDefault("1m") ?? 4));
// SMART ORDERFLOW V2 (docs/SMART_ORDERFLOW_V2_RULES.md): Regime, POI-Prioritäten, Strategien S1–S4, Router, Ausstiege, Risiko-Simulation. Nur Simulation – keine Orders.
if (liveSchedule is not null)
    builder.Services.AddSingleton(new TradingBot.DevDashboard.Services.Research.OrderflowV2Service(backtestApi, liveSchedule,
        Path.Combine(artifactsRoot, "strategy-research", "candles"),
        Path.Combine(artifactsRoot, "strategy-research", "footprint1m"),
        Path.Combine(artifactsRoot, "strategy-research", "ofv2-runs"),
        sessionSchedule?.ContextChartScales.GetValueOrDefault("1m") ?? 4)
        { CaptureRootOverride = TradingBot.DevDashboard.Services.Research.ForwardAuto.SamePath(atasCaptureRoot, atasCaptureRootDefault) ? null : atasCaptureRoot });
// VORWÄRTSREGISTER-BETRIEB (docs/FORWARD_OPERATIONS.md): nach jedem Sessionende beendete Sessions einlesen (unveränderter ForwardIngest), P1 nachrechnen, sichern.
// Nur im zentralen Register laut Festlegung aktiv; sonst aus (Status unter /api/backtest/ofv2/forward/auto). Keine Orders.
if (liveSchedule is not null)
{
    builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Research.ForwardAutoIngestService(
        sp.GetRequiredService<TradingBot.DevDashboard.Services.Research.OrderflowV2Service>(), liveSchedule, forwardMarkerPath,
        !string.Equals(builder.Configuration["ForwardAutoIngest:Enabled"], "false", StringComparison.OrdinalIgnoreCase),
        TimeSpan.FromSeconds(int.TryParse(builder.Configuration["ForwardAutoIngest:StartupDelaySeconds"], out var fsd) ? fsd : 90),
        sp.GetService<ILogger<TradingBot.DevDashboard.Services.Research.ForwardAutoIngestService>>()));
    builder.Services.AddHostedService(sp => sp.GetRequiredService<TradingBot.DevDashboard.Services.Research.ForwardAutoIngestService>());
}
// COMMAND CENTER (docs/COMMAND_CENTER.md): gemeinsame Marktdaten (ein Leser für die Recorder-Ticks, M1 + Footprint, SSE),
// PULSE-Guard-Shadow (verlinkter ATAS-Kern, nie Orders) und die read-only Sicht /api/cc/*. Abschaltbar über CommandCenter:Enabled=false.
var ccEnabled = !string.Equals(builder.Configuration["CommandCenter:Enabled"], "false", StringComparison.OrdinalIgnoreCase);
if (ccEnabled)
{
    builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.CommandCenter.MarketHub(
        sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.TickDbService>(), repoRoot ?? AppContext.BaseDirectory));
    builder.Services.AddHostedService(sp => sp.GetRequiredService<TradingBot.DevDashboard.Services.CommandCenter.MarketHub>());
    builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.CommandCenter.PulseGuardShadow(
        sp.GetRequiredService<TradingBot.DevDashboard.Services.CommandCenter.MarketHub>(), () => sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.TickDbService>().Root));
    builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.CommandCenter.CommandCenterService(repoRoot ?? AppContext.BaseDirectory,
        sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.DemoJournalService>(), sp.GetService<TradingBot.DevDashboard.Services.Demo.DemoDayTraceService>(),
        sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.TickDbService>(), sp.GetRequiredService<TradingBot.DevDashboard.Services.CommandCenter.MarketHub>(),
        sp.GetRequiredService<TradingBot.DevDashboard.Services.CommandCenter.PulseGuardShadow>(),
        () => sp.GetService<TradingBot.DevDashboard.Services.Research.OrderflowV2Service>(), liveSchedule)
    {
        Watchdog = sp.GetRequiredService<TradingBot.DevDashboard.Services.CommandCenter.RecorderWatchdog>(),
        PulseStudyDir = builder.Configuration["CommandCenter:PulseStudyDir"] is { Length: > 0 } psd ? psd : @"F:\FOB-Alpha\pulse-guard-parity\study-rerun",
    });
    builder.Services.AddSingleton(sp =>
    {
        var journal = sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.DemoJournalService>();
        return new TradingBot.DevDashboard.Services.CommandCenter.RecorderWatchdog(() => sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.TickDbService>().Root,
            sp.GetRequiredService<TradingBot.DevDashboard.Services.CommandCenter.MarketHub>(), now =>
            {
                if (journal.RawStatus(now) is not { } st || !st.Status.TryGetProperty("feed", out var f) || f.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
                DateTimeOffset? w = f.TryGetProperty("lastTradeWallUtc", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.String
                    && DateTimeOffset.TryParse(a.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null;
                return st.AgeSeconds <= 30 ? (w, f.TryGetProperty("connected", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.True) : null;   // veralteter Adapter-Status zählt nicht
            });
    });
    builder.Services.AddHostedService(sp => sp.GetRequiredService<TradingBot.DevDashboard.Services.CommandCenter.RecorderWatchdog>());
}
// ROBUSTHEIT für Tick-/Session-Läufe und Strategiesuche: Monte Carlo auf GESPEICHERTEN Trades (dieselbe Berechnung wie im Bericht),
// Ergebnisse unter artifacts/robustness (gitignored). Keine neuen Backtests, keine Orders.
builder.Services.AddSingleton(sp => new TradingBot.DevDashboard.Services.Research.RobustnessService(
    sp.GetService<TradingBot.DevDashboard.Services.Mtf.MtfRunService>(), sp.GetService<SessionRunService>(),
    Path.Combine(artifactsRoot, "strategy-research", "runs"),
    Path.Combine(artifactsRoot, "robustness")) { Ofv = sp.GetService<TradingBot.DevDashboard.Services.Research.OrderflowVariantService>(),
    Ledger = sp.GetService<TradingBot.DevDashboard.Services.Research.ResearchLedgerService>() });
// LOKALE KI (Qwen 3.5 o. Ä. über Ollama/LM Studio/llama.cpp/vLLM, OpenAI-kompatibel): reiner Text-Assistent unter /api/llm.
// Keine Tools/Function-Calls, keine Execution-/Order-/Broker-Referenz. Standardmäßig nur Loopback-Adressen (fail-closed).
var localLlmOptions = builder.Configuration.GetSection(TradingBot.DevDashboard.Services.Llm.LocalLlmOptions.Section)
    .Get<TradingBot.DevDashboard.Services.Llm.LocalLlmOptions>() ?? new TradingBot.DevDashboard.Services.Llm.LocalLlmOptions();
builder.Services.AddSingleton(localLlmOptions);
builder.Services.AddHttpClient<TradingBot.DevDashboard.Services.Llm.LocalLlmService>();
// Research-Kontext für die KI (nur lesen): Ergebnisdokumente aus dem Repo, Research-Lab-Studien, gespeicherte Läufe. Keine Ticks/Rohdaten.
builder.Services.AddSingleton(sp =>
{
    var root = repoRoot;
    return new TradingBot.DevDashboard.Services.Llm.LlmContextService(new[]
    {
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("alpha-results", "PROJECT ALPHA – Studienergebnisse",
            "docs/alpha/EVALUATION_RESULTS.md: Ergebnisse ALPHA-001 bis -008 (Reproduktion, Holm, PBO, Reality Check)",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.RepoFile(root, "docs/alpha/EVALUATION_RESULTS.md")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("funded", "Funded-/Prop-Firm-Ergebnisse",
            "docs/alpha/FUNDED_RESULTS.md: Lucid-Regeln und Funded-Simulation",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.RepoFile(root, "docs/alpha/FUNDED_RESULTS.md")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("strategies", "Strategiekatalog",
            "docs/alpha/STRATEGY_CATALOG.md: untersuchte Strategiefamilien und Status",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.RepoFile(root, "docs/alpha/STRATEGY_CATALOG.md")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("gaps", "Forschungslücken",
            "docs/alpha/RESEARCH_GAPS.md: offene Fragen und was noch fehlt",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.RepoFile(root, "docs/alpha/RESEARCH_GAPS.md")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("alpha-studies", "Research Lab – Studienstatus (live)",
            "Urteil, Zusammenfassung und Fortschritt je Studie aus dem lokalen Forschungsordner",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.JsonLines(
                () => sp.GetRequiredService<TradingBot.DevDashboard.Services.Alpha.AlphaLabService>().Studies()
                    .Where(x => x.HasReport || x.RegistryTrials > 0)
                    .Select(x => new { x.Id, x.Title, x.Verdict, x.Summary, x.Done, x.Total, x.Candidates, x.Stopped }),
                30, "Je Zeile eine Studie (JSON).")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("handoff", "Aktueller Projektstand",
            "oberster Abschnitt von docs/HANDOFF_CURRENT_STATE.md",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.RepoFileTopSection(root, "docs/HANDOFF_CURRENT_STATE.md", 2)),
        // ATAS-Demo / Forward (nur lesen): Gate-T-Stand, Kontrollzentrale, B/R0-Trades ab Forward-Start. Keine Kontokennung, keine Steuerung.
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("prop-gate-t", "Prop-Readiness Gate T (live)",
            "Technisches Gate Simulator → erste Lucid-Evaluation: Kriterien T1–T8 mit aktuellem Stand aus dem ATAS-Demo-Journal",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.JsonLines(
                () => { var g = sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.PropGateService>().GateT(DateTimeOffset.UtcNow);
                        return new object[] { new { g.Gate, g.Overall, g.Headline, g.ForwardStart, g.Note } }
                            .Concat(g.Checks.Select(c => (object)new { c.Key, c.Label, c.State, c.Value, c.Rule, Details = c.Details.Take(5) })); },
                12, "Erste Zeile: Gesamtstatus; danach je Zeile ein Kriterium (JSON).")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("demo-control", "ATAS-Demo – Kontrollzentrale (live)",
            "Checkliste der ATAS-Simulator-Demo: Adapter, Feed, Simulator-Erkennung, Kontrakt, Recorder, Position (nur lesen)",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.JsonLines(
                () => { var c = sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.DemoControlService>().Get(DateTimeOffset.UtcNow);
                        return new object[] { new { c.Overall, c.Headline, c.NoEntryReason, c.UpdatedUtc } }
                            .Concat(c.Checks.Select(k => (object)new { k.Key, k.Label, k.State, k.Value, k.Hint })); },
                30, "Erste Zeile: Gesamtstatus; danach je Zeile eine Prüfung (JSON).")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("demo-trades", "ATAS-Demo – B/R0-Trades (Forward)",
            "die 40 neuesten B/R0-Signale der ATAS-Simulator-Demo: Entscheidung, ATAS-Fill vs. Modell-Fill, NetPnL (ohne technische Tests)",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.JsonLines(
                () => sp.GetRequiredService<TradingBot.DevDashboard.Services.Demo.DemoJournalService>().Trades(false)
                    .Where(r => !r.TechnicalTest)
                    .Select(r => new { r.Day, r.Session, r.Kind, r.Side, r.DecidedAt, r.Decision, r.Blockers, r.Contract, r.DemoQty, r.DemoEntry, r.DemoExit,
                        r.DemoExitReason, r.DemoNetUsd, r.ModelEntry, r.ModelExit, r.ModelExitReason, r.ModelSkip, r.ModelNetUsd }),
                40, "Je Zeile ein Signal (JSON), neueste zuerst. NetPnL in USD nach Gebühren; Demo = ATAS-Simulator-Fill, Model = Schattenmodell.")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("prop-gates", "Prop-Readiness-Gates (Regeln)",
            "docs/PROP_READINESS_GATES.md: vorregistrierte Go/No-Go-Regeln T/R/S, Budget, Rolle der KI",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.RepoFile(root, "docs/PROP_READINESS_GATES.md")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("session-runs", "Letzte London+New-York-Läufe",
            "die 15 neuesten gespeicherten Session-Läufe (Zeitraum, Trades, NetPnL)",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.JsonLines(
                () => sp.GetService<SessionRunService>()?.List(), 15, "Je Zeile ein Lauf (JSON), NetPnL in USD nach Fees/Slippage.")),
        new TradingBot.DevDashboard.Services.Llm.LlmContextSource("mtf-runs", "Letzte Multi-Timeframe-/Paper-Läufe",
            "die 15 neuesten gespeicherten MTF-Läufe (Strategie, Trades, NetPnL)",
            TradingBot.DevDashboard.Services.Llm.LlmContextService.JsonLines(
                () => sp.GetService<TradingBot.DevDashboard.Services.Mtf.MtfRunService>()?.List(), 15, "Je Zeile ein Lauf (JSON), NetPnL in USD nach Fees/Slippage.")),
    }, localLlmOptions.MaxContextCharsPerSource, localLlmOptions.MaxContextChars, new[]
    {
        // Einzelne gespeicherte Läufe (nur lesen). Kennzahlen stammen aus dem gespeicherten Lauf, nichts wird neu gerechnet.
        new TradingBot.DevDashboard.Services.Llm.LlmRunProvider("backtest", "Backtesting-Bericht",
            async ct => (await sp.GetRequiredService<TradingBot.DevDashboard.Services.Quant.Report.BacktestingService>().ListAsync(ct))
                .Select(r => (r.RunId, $"{r.StrategyName} · {r.Symbol}", (string?)r.CreatedUtc.ToString("o"),
                    (string?)string.Join(" · ", new[] { r.Status, $"{r.FromUtc?[..Math.Min(10, r.FromUtc.Length)]}–{r.ToUtc?[..Math.Min(10, r.ToUtc.Length)]}" }
                        .Concat(r.Figures.Where(f => f.Value is not null).Take(3).Select(f => $"{f.Label} {f.Value:0.##}{(f.Unit is "" ? "" : " " + f.Unit)}"))))),
            async (id, ct) =>
            {
                var res = await sp.GetRequiredService<ResearchOrchestrator>().GetAsync(id, ct);
                if (res.Run is not { } run) return null;
                // Trades des Basislaufs (Entwicklungsbereich) → Statistik aus allen Trades; im Bericht selbst ohne Einzeltrades.
                var rep = run.Report;
                var rows = rep?.Trades?.Trades ?? Array.Empty<TradingBot.DevDashboard.Services.Quant.Report.TradeRow>();
                var trades = rep?.Trades is null ? null : rows.Select(TradingBot.DevDashboard.Services.Llm.LlmOosStats.ToTrade).ToList();
                // Out-of-Sample (Walk-Forward im Entwicklungsbereich): Statistik je Variante, Primärvariante mit allen OOS-Trades + Vergleich zur Entwicklung.
                var oos = TradingBot.DevDashboard.Services.Llm.LlmOosStats.Compute(rep?.Oos,
                    trades is { Count: > 0 } ? TradingBot.DevDashboard.Services.Llm.LlmTradeStats.Compute(trades) : null);
                if (rep is not null)
                    rep = rep with
                    {
                        Trades = rep.Trades is null ? null : rep.Trades with { Trades = Array.Empty<TradingBot.DevDashboard.Services.Quant.Report.TradeRow>() },
                        // Varianten/Folds stehen vollständig in der OOS-Statistik; im Bericht bleiben nur Regeln und Stress-Tabelle.
                        Oos = rep.Oos is null || oos is null ? rep.Oos : rep.Oos with { Variants = Array.Empty<TradingBot.DevDashboard.Services.Quant.Report.OosVariant>() },
                    };
                // Ohne interne Steuerdaten (Kerzen-Anfrage, Job-Id); Bericht, Konfiguration, Teilergebnisse und Notizen bleiben.
                return new TradingBot.DevDashboard.Services.Llm.LlmRunData(new { run.RunId, run.Status, run.StatusReason, run.CreatedUtc, run.CompletedUtc, run.IsDemo, run.Config, run.DataFrom, run.DataTo,
                    run.DevelopmentToUtc, run.HoldoutFrom, run.HoldoutTo, run.TotalBars, run.DevelopmentBars, run.HoldoutBars, run.Steps, run.Notes,
                    Report = rep, run.Analysis, run.WalkForward, run.Robustness, run.MonteCarlo, run.Overfitting, run.FamilyName },
                    trades, "Basislauf (Entwicklungsbereich, ohne Holdout)",
                    oos is null ? null : new[] { new TradingBot.DevDashboard.Services.Llm.LlmRunSection(
                        "Out-of-Sample-Statistik (Walk-Forward, aus allen Testfenstern berechnet, ohne Holdout)", oos) });
            }),
        new TradingBot.DevDashboard.Services.Llm.LlmRunProvider("session", "London+New-York-Lauf",
            ct => Task.FromResult((sp.GetService<SessionRunService>()?.List() ?? Array.Empty<SessionRunIndexEntry>())
                .Select(r => (r.RunId, $"{r.StrategyName} · {r.Symbol}", (string?)r.CreatedUtc,
                    (string?)$"{r.Status} · {r.From}–{r.To} · {r.Days} Tage · {r.Trades} Trades · Net {r.NetPnL:0.##} USD"))),
            (id, ct) =>
            {
                if (sp.GetService<SessionRunService>()?.Get(id) is not { } r) return Task.FromResult<TradingBot.DevDashboard.Services.Llm.LlmRunData?>(null);
                var trades = r.Trades.Select(t => new TradingBot.DevDashboard.Services.Llm.LlmTrade(t.Index,
                    TradingBot.DevDashboard.Services.Llm.LlmTradeStats.ParseTime(t.EntryTimeUtc), TradingBot.DevDashboard.Services.Llm.LlmTradeStats.ParseTime(t.ExitTimeUtc),
                    t.Side, t.NetPnL, t.GrossPnL, t.Fees, string.IsNullOrEmpty(t.SessionLabel) ? t.Session : t.SessionLabel, t.ExitReason)).ToList();
                return Task.FromResult<TradingBot.DevDashboard.Services.Llm.LlmRunData?>(
                    new(r with { Trades = Array.Empty<SessionTradeDto>() }, trades, "gesamter Lauf"));
            }),
        new TradingBot.DevDashboard.Services.Llm.LlmRunProvider("mtf", "MTF-/Paper-Lauf",
            ct => Task.FromResult((sp.GetService<TradingBot.DevDashboard.Services.Mtf.MtfRunService>()?.List() ?? Array.Empty<object>())
                .Select(o => System.Text.Json.JsonSerializer.SerializeToNode(o)!)
                .Select(n => ((string)n["RunId"]!, $"{n["Strategy"]} · {n["RunKind"]}", (string?)n["CreatedUtc"]?.ToString(),
                    (string?)$"{n["Status"]} · {n["Trades"]} Trades · Net {n["NetPnL"]} USD{(n["Dataset"] is { } d ? " · " + d : "")}"))),
            (id, ct) =>
            {
                if (sp.GetService<TradingBot.DevDashboard.Services.Mtf.MtfRunService>()?.Get(id) is not { } r)
                    return Task.FromResult<TradingBot.DevDashboard.Services.Llm.LlmRunData?>(null);
                var trades = r.Trades.Select(t => new TradingBot.DevDashboard.Services.Llm.LlmTrade(t.Index,
                    TradingBot.DevDashboard.Services.Llm.LlmTradeStats.ParseTime(t.EntryTimeUtc), TradingBot.DevDashboard.Services.Llm.LlmTradeStats.ParseTime(t.ExitTimeUtc),
                    t.Side, t.NetPnL, t.GrossPnL, t.Fees, t.Session)).ToList();
                return Task.FromResult<TradingBot.DevDashboard.Services.Llm.LlmRunData?>(
                    new(r with { Trades = Array.Empty<TradingBot.DevDashboard.Services.Mtf.MtfTrade>() }, trades, "gesamter Lauf"));
            }),
    });
});
var app = builder.Build();

app.UseCors(ReactCors);

// Lokaler API-Host: HTTPS-Redirect bleibt erhalten (im http-Profil ein No-Op). Keine Blazor-Static-Files,
// keine Antiforgery, keine Razor-Komponenten mehr — die Oberflaeche ist ausschliesslich das React-Dashboard.
app.UseHttpsRedirection();

// Backend-Wurzel: knappe API-/Statusantwort statt einer Oberflaeche. Einzige UI ist das React-Dashboard (:5899, /research).
app.MapGet("/", () => Results.Ok(new
{
    service = "FuturesOrderflowBot API",
    status = "ok",
    ui = "React-Dashboard: http://127.0.0.1:5899/research",
    api = new[] { "/api/backtest", "/api/quant", "/api/rithmic", "/api/tickreplay", "/api/llm" }
})).RequireCors(ReactCors);

// Rithmic API endpoints (R|Protocol, NUR Marktdaten: Ticker + History Plant, kein Order-/PnL-Plant).
// Standardmäßig DEAKTIVIERT: Aktivierung nur explizit über "Rithmic:Enabled" = true (z. B. Umgebungsvariable
// Rithmic__Enabled=true). Bei deaktiviertem Modus wird der Service gar nicht erreicht -> kein Netzwerkzugriff.
// Auch aktiviert geht das Netzwerk erst bei explizitem POST /connect raus.
bool rithmicEnabled = builder.Configuration.GetValue("Rithmic:Enabled", false);
var rithmic = app.MapGroup("/api/rithmic").RequireCors(ReactCors);

if (rithmicEnabled)
{
    rithmic.MapGet("/options", (RithmicDashboardService service) =>
        Results.Ok(new { enabled = true, options = service.GetOptions() }));

    rithmic.MapPost("/connect", async (RithmicConnectRequest request, RithmicDashboardService service, CancellationToken ct) =>
    {
        var result = await service.ConnectAsync(request, ct);
        return result.Success ? Results.Ok(result) : Results.Json(result, statusCode: StatusCodes.Status502BadGateway);
    });

    rithmic.MapPost("/disconnect", async (RithmicDashboardService service) => Results.Ok(await service.DisconnectAsync()));

    rithmic.MapGet("/status", (RithmicDashboardService service) => Results.Ok(service.GetStatus()));

    rithmic.MapPost("/subscribe", async (RithmicSubscribeRequest request, RithmicDashboardService service, CancellationToken ct) =>
        await RithmicCall(async () => { await service.SubscribeAsync(request.Symbol, request.Exchange, ct); return new { success = true }; }));

    // Conformance-Test (Order Plant von "Rithmic Test", nur Login/Heartbeat – keine Orders).
    rithmic.MapPost("/conformance/start", async (RithmicConformanceRequest request, RithmicDashboardService service, CancellationToken ct) =>
    {
        var result = await service.StartConformanceAsync(request, ct);
        return result.Success ? Results.Ok(result) : Results.Json(result, statusCode: StatusCodes.Status502BadGateway);
    });
    rithmic.MapPost("/conformance/stop", async (RithmicDashboardService service) => Results.Ok(await service.StopConformanceAsync()));
    rithmic.MapGet("/conformance/status", (RithmicDashboardService service) => Results.Ok(service.GetConformanceStatus()));

    // Live-Tape: inkrementell per since=<lastSeq> abholen (Ticks nur für abonnierte Instrumente).
    rithmic.MapGet("/ticks", (string symbol, string? exchange, long? since, int? limit, RithmicDashboardService service) =>
        RithmicCall(() => Task.FromResult(service.GetTicks(symbol, exchange ?? "CME", since ?? 0, limit ?? 500))));

    rithmic.MapGet("/quotes", (RithmicDashboardService service) => Results.Ok(service.GetQuotes()));

    rithmic.MapGet("/frontmonth", async (string root, string? exchange, RithmicDashboardService service, CancellationToken ct) =>
        await RithmicCall(async () => new { root, symbol = await service.GetFrontMonthAsync(root, exchange ?? "CME", ct) }));

    rithmic.MapGet("/bars", async (string symbol, string? exchange, int? minutes, int? hours, RithmicDashboardService service, CancellationToken ct) =>
    {
        var to = DateTimeOffset.UtcNow;
        var from = to.AddHours(-Math.Clamp(hours ?? 24, 1, 24 * 30));
        return await RithmicCall(() => service.GetMinuteBarsAsync(symbol, exchange ?? "CME", from, to, Math.Clamp(minutes ?? 1, 1, 1440), ct));
    });
}
else
{
    const string disabledMsg = "Rithmic ist deaktiviert (Rithmic:Enabled=false) – keine externen Broker-Calls.";
    rithmic.MapGet("/options", () => Results.Ok(new { enabled = false, message = disabledMsg }));
    // /connect erreicht den Service NICHT -> kein externer Call möglich.
    rithmic.MapPost("/connect", () => Results.Json(
        new { enabled = false, success = false, message = disabledMsg },
        statusCode: StatusCodes.Status503ServiceUnavailable));
    rithmic.MapPost("/disconnect", () => Results.Ok(new { enabled = false, success = true, message = "Bereits deaktiviert." }));
    // /status ist ein rein lokaler Snapshot (kein externer Call) und meldet den deaktivierten Zustand.
    rithmic.MapGet("/status", () => Results.Ok(new { enabled = false, isConnected = false, lastError = (string?)null, message = disabledMsg }));
}

// OHLC-Backtest API (Simulation-only) für das React-Dashboard.
// LOKALE KI (/api/llm): Status, Chat, Chat-Stream. Nur Text-Antworten; nichts davon erzeugt Signale oder Orders.
var llm = app.MapGroup("/api/llm").RequireCors(ReactCors);
if (localLlmOptions.Enabled)
{
    llm.MapGet("/status", async (TradingBot.DevDashboard.Services.Llm.LocalLlmService s, CancellationToken ct) =>
        Results.Ok(await s.GetStatusAsync(ct)));
    // Wählbare Research-Kontextquellen (Verfügbarkeit, Größe). Liest nur.
    llm.MapGet("/context", (TradingBot.DevDashboard.Services.Llm.LlmContextService c) => Results.Ok(c.List()));
    // Vorschau: genau der Text, den die KI als Kontext bekäme (?keys=a,b).
    llm.MapGet("/context/preview", async (string? keys, TradingBot.DevDashboard.Services.Llm.LlmContextService c, CancellationToken ct) =>
        // Lauf-IDs enthalten keine Kommas; Schlüssel "run:<art>:<id>".
        Results.Ok(await c.BuildAsync((keys ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), ct)));
    // Gespeicherte Läufe zur Einzelauswahl (neueste zuerst; kind = backtest|session|mtf, q = Suchtext).
    llm.MapGet("/context/runs", async (string? kind, string? q, int? limit, TradingBot.DevDashboard.Services.Llm.LlmContextService c, CancellationToken ct) =>
        Results.Ok(await c.ListRunsAsync(kind, q, limit ?? 50, ct)));
    llm.MapPost("/chat", async (TradingBot.DevDashboard.Services.Llm.LlmChatRequest request, TradingBot.DevDashboard.Services.Llm.LocalLlmService s,
        TradingBot.DevDashboard.Services.Llm.LlmContextService c, CancellationToken ct) =>
    {
        try
        {
            var result = await s.ChatAsync(request, ct, (await c.BuildAsync(request.Context, ct)).Text);
            return result.Success ? Results.Ok(result) : Results.Json(result, statusCode: StatusCodes.Status502BadGateway);
        }
        catch (TradingBot.DevDashboard.Services.Llm.LlmRequestException ex) { return Results.BadRequest(new { success = false, error = ex.Message }); }
    });
    // Server-Sent Events: "data: {"content":"…"}" bzw. {"reasoning":"…"}, am Ende "data: [DONE]" oder {"error":"…"}.
    llm.MapPost("/chat/stream", async (TradingBot.DevDashboard.Services.Llm.LlmChatRequest request, TradingBot.DevDashboard.Services.Llm.LocalLlmService s,
        TradingBot.DevDashboard.Services.Llm.LlmContextService c, HttpContext http, CancellationToken ct) =>
    {
        var context = await c.BuildAsync(request.Context, ct);
        try { s.BuildBody(request, stream: true, context.Text); }
        catch (TradingBot.DevDashboard.Services.Llm.LlmRequestException ex)
        {
            http.Response.StatusCode = StatusCodes.Status400BadRequest;
            await http.Response.WriteAsJsonAsync(new { success = false, error = ex.Message }, ct);
            return;
        }
        http.Response.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";
        var json = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
            { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
        try
        {
            // Erstes Ereignis: welcher Kontext tatsächlich angehängt wurde (für die Anzeige im Chat).
            if (request.Context is { Count: > 0 })
            {
                await http.Response.WriteAsync("data: " + System.Text.Json.JsonSerializer.Serialize(new { context = new { context.Used, context.Missing, context.Truncated, context.Chars } }, json) + "\n\n", ct);
                await http.Response.Body.FlushAsync(ct);
            }
            await foreach (var chunk in s.StreamAsync(request, ct, context.Text))
            {
                await http.Response.WriteAsync("data: " + System.Text.Json.JsonSerializer.Serialize(chunk, json) + "\n\n", ct);
                await http.Response.Body.FlushAsync(ct);
            }
            await http.Response.WriteAsync("data: [DONE]\n\n", ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            await http.Response.WriteAsync("data: " + System.Text.Json.JsonSerializer.Serialize(new { error = $"Lokale KI nicht erreichbar ({s.Options.BaseUrl}): {ex.Message}" }, json) + "\n\n", ct);
        }
    });
}
else
{
    const string llmOff = "Lokale KI ist deaktiviert (LocalLlm:Enabled=false).";
    llm.MapGet("/status", () => Results.Ok(new { enabled = false, message = llmOff }));
    llm.MapPost("/chat", () => Results.Json(new { success = false, error = llmOff }, statusCode: StatusCodes.Status503ServiceUnavailable));
    llm.MapPost("/chat/stream", () => Results.Json(new { success = false, error = llmOff }, statusCode: StatusCodes.Status503ServiceUnavailable));
    llm.MapGet("/context", () => Results.Ok(Array.Empty<object>()));
    llm.MapGet("/context/runs", () => Results.Ok(Array.Empty<object>()));
}

var bt = app.MapGroup("/api/backtest").RequireCors(ReactCors);

bt.MapGet("/strategies", (BacktestApiService s) => Results.Ok(s.GetStrategies()));
bt.MapGet("/instruments", async (BacktestApiService s, CancellationToken ct) => Results.Ok(await s.GetInstrumentsAsync(ct)));
bt.MapGet("/data-sources", (BacktestApiService s) => Results.Ok(s.GetDataSources()));
// Nur echte OHLC-Kerzen laden (ohne Strategielauf) — für „Daten laden" und das Bar-Replay.
bt.MapPost("/candles", async (BacktestRunRequest request, BacktestApiService s, CancellationToken ct) =>
{
    var result = await s.LoadDataAsync(request, ct);
    return result.Ok ? Results.Ok(result) : Results.BadRequest(result);
});
bt.MapPost("/run", async (BacktestRunRequest request, BacktestApiService s, CancellationToken ct) =>
{
    var result = await s.RunAsync(request, ct);
    return result.Ok ? Results.Ok(result) : Results.BadRequest(result);
});

// Tick-Replay-API (read-only): Sessions auflisten, Session vorbereiten (einmaliger Cache-Aufbau ueber den
// fail-closed AtasCollectionImporter) und Trades portionsweise als Binaer-Spaltenblock ausliefern.
var tr = app.MapGroup("/api/tickreplay").RequireCors(ReactCors);
tr.MapGet("/sessions", (TickReplayService s) => Results.Ok(s.ListSessions()));
tr.MapGet("/sessions/{jobId}/meta", async (string jobId, TickReplayService s, CancellationToken ct) =>
{
    try { return Results.Ok(await s.PrepareAsync(jobId, ct)); }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (InvalidDataException ex) { return Results.UnprocessableEntity(new { error = "Daten fail-closed abgelehnt: " + ex.Message }); }
    catch (FileNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
});
tr.MapGet("/sessions/{jobId}/ticks", (string jobId, long offset, int count, TickReplayService s) =>
{
    try { return Results.Bytes(s.ReadTicks(jobId, offset, count), "application/octet-stream"); }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (ArgumentOutOfRangeException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
});

// London + New York: Plan pruefen, gemeinsamen Lauf starten (synchron, max. 31 Kalendertage), gespeicherte Laeufe lesen.
// ATAS-Demo (B/R0): Status „Jetzt“, Journal-Trades (ATAS-Demo-Fill | Modell-Fill), Replay-Daten. Nur lesen.
var demo = app.MapGroup("/api/demo").RequireCors(ReactCors);
TradingBot.DevDashboard.Services.PulseLab.PulseFeed.Map(demo);
demo.MapGet("/now", (TradingBot.DevDashboard.Services.Demo.DemoJournalService s) => Results.Ok(s.Now(DateTimeOffset.UtcNow)));
demo.MapGet("/trades", (bool? history, TradingBot.DevDashboard.Services.Demo.DemoJournalService s) => Results.Ok(s.Trades(history ?? false)));
demo.MapGet("/control", (TradingBot.DevDashboard.Services.Demo.DemoControlService s) => Results.Ok(s.Get(DateTimeOffset.UtcNow)));
demo.MapGet("/day", (string? day, TradingBot.DevDashboard.Services.Demo.DemoDayTraceService s) =>
{
    try { return Results.Ok(s.Trace(DateTimeOffset.UtcNow, string.IsNullOrWhiteSpace(day) ? null : day)); }
    catch (FormatException) { return Results.BadRequest(new { error = "day im Format yyyy-MM-dd" }); }
});
demo.MapGet("/gates", (TradingBot.DevDashboard.Services.Demo.PropGateService s) => Results.Ok(s.GateT(DateTimeOffset.UtcNow)));
demo.MapGet("/ticks", (TradingBot.DevDashboard.Services.Demo.TickDbService s) => Results.Ok(s.Get(DateTimeOffset.UtcNow)));
demo.MapGet("/replay", (string run, string sig, bool? history, TradingBot.DevDashboard.Services.Demo.DemoJournalService s) =>
{
    try { return Results.Ok(s.Replay(run, sig, history ?? false)); }
    catch (Exception ex) when (ex is ArgumentException or FileNotFoundException) { return Results.NotFound(new { error = ex.Message }); }
});

// Data Center: lokale MNQ-Tickdatenbank (Kalender, Tagesdetail, Download-Fortschritt). Nur lesen; Downloads startet der Collector.
var dc = app.MapGroup("/api/datacenter").RequireCors(ReactCors);
dc.MapGet("/", (string? source, TradingBot.DevDashboard.Services.DataCenter.DataCenterService s) => Results.Ok(s.Get(DateTimeOffset.UtcNow, source)));
dc.MapGet("/day", (string day, string contract, string? source, TradingBot.DevDashboard.Services.DataCenter.DataCenterService s) =>
{
    try { return s.Day(day, contract, "MNQ", source) is { } m ? Results.Ok(m) : Results.NotFound(new { error = "kein Manifest für " + day + " " + contract }); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

// GENESIS-Forschung: Register + Datenabdeckung + Kostenhülle (nur lesen).
app.MapGet("/api/research/genesis", (TradingBot.DevDashboard.Services.Research.GenesisResearchService g) => Results.Ok(g.Get(DateTimeOffset.UtcNow)))
   .RequireCors(ReactCors);

// Forschungs-Ledger: Übersicht, Variante (ohne Trades), Trades paginiert, Handelstage, 1m-Balken eines Ledger-Tages. Nur lesen.
var lg = app.MapGroup("/api/research/genesis").RequireCors(ReactCors);
lg.MapGet("/ledger", (TradingBot.DevDashboard.Services.Research.ResearchLedgerService l) => Results.Content(l.Index().ToJsonString(), "application/json"));
lg.MapGet("/variants/{study}/{variant}", (string study, string variant, TradingBot.DevDashboard.Services.Research.ResearchLedgerService l) =>
{
    try { var v = l.Variant(study, variant); return v is null ? Results.NotFound(new { error = "Für diese Variante gibt es noch kein Ledger (export_ledger.py)." }) : Results.Content(v.ToJsonString(), "application/json"); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
lg.MapGet("/variants/{study}/{variant}/trades", (string study, string variant, int? skip, int? take, string? side, string? year, string? result,
    TradingBot.DevDashboard.Services.Research.ResearchLedgerService l) =>
{
    try { var v = l.Trades(study, variant, skip ?? 0, take ?? 200, side, year, result); return v is null ? Results.NotFound(new { error = "Kein Ledger." }) : Results.Content(v.ToJsonString(), "application/json"); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
lg.MapGet("/variants/{study}/{variant}/days", (string study, string variant, TradingBot.DevDashboard.Services.Research.ResearchLedgerService l) =>
{
    try { return Results.Ok(l.TradeDays(study, variant)); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
lg.MapGet("/bars/{day}", (string day, TradingBot.DevDashboard.Services.Research.ResearchLedgerService l) =>
{
    try { var b = l.Bars(day); return b is null ? Results.NotFound(new { error = "Für diesen Tag gibt es keine Ledger-Balken." }) : Results.Content(b, "application/json"); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
// Trade-Replay (Tick für Tick, mit unabhängiger Nachrechnung): Studienliste, Trade-Liste einer Studie, ein Trade. Nur lesen.
lg.MapGet("/trade-replay", (TradingBot.DevDashboard.Services.Research.ResearchTradeReplayService r) => Results.Content(r.Studies().ToJsonString(), "application/json"));
lg.MapGet("/trade-replay/{study}", (string study, TradingBot.DevDashboard.Services.Research.ResearchTradeReplayService r) =>
{
    try { var x = r.Index(study); return x is null ? Results.NotFound(new { error = "Für diese Studie wurden keine Trades exportiert (export_trades.py)." }) : Results.Content(x, "application/json"); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
lg.MapGet("/trade-replay/{study}/{id}", (string study, string id, TradingBot.DevDashboard.Services.Research.ResearchTradeReplayService r) =>
{
    try { var x = r.Trade(study, id); return x is null ? Results.NotFound(new { error = "Trade nicht gefunden." }) : Results.Content(x, "application/json"); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
// PROJECT NEXUS: /api/research/nexus/lab/* (nur lesen) und /api/research/nexus/blind/* (Blind-Replay-Protokoll, virtuell).
TradingBot.DevDashboard.Services.Research.Nexus.NexusEndpoints.MapNexus(app, ReactCors);

var ss = app.MapGroup("/api/backtest/sessions").RequireCors(ReactCors);
ss.MapGet("/plan", (string from, string to, int? closeOutMinutes, SessionPlanService s) =>
{
    try
    {
        return Results.Ok(s.Plan(DateOnly.ParseExact(from, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            DateOnly.ParseExact(to, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), closeOutMinutes));
    }
    catch (Exception ex) when (ex is ArgumentException or FormatException or FileNotFoundException or InvalidOperationException)
    { return Results.BadRequest(new { error = ex.Message }); }
});
ss.MapPost("/run", async (SessionRunRequest request, SessionRunService s, CancellationToken ct) =>
{
    try { return Results.Ok(await s.RunAsync(request, ct)); }
    catch (Exception ex) when (ex is ArgumentException or FormatException or FileNotFoundException or InvalidOperationException or InvalidDataException or KeyNotFoundException)
    { return Results.BadRequest(new { error = ex.Message }); }
});
ss.MapGet("/runs", (SessionRunService s) => Results.Ok(s.List()));
ss.MapGet("/runs/{runId}", (string runId, SessionRunService s) => s.Get(runId) is { } r ? Results.Ok(r) : Results.NotFound(new { error = "Lauf nicht gefunden: " + runId }));

// Marktdaten: Live-Zustand aus ATAS (gedrosselt abgefragt; Zähler zeigen empfangen/verarbeitet/verworfen) und Herkunft von Aufnahmen.
var md = app.MapGroup("/api/marketdata").RequireCors(ReactCors);
// Paper-Modus: Start/Stopp/Zustand (nur simulierte Fills; keine Order-/Broker-Endpunkte).
var paper = app.MapGroup("/api/paper").RequireCors(ReactCors);
paper.MapGet("/state", (TradingBot.DevDashboard.Services.Paper.PaperService p) => Results.Ok(p.State()));
paper.MapPost("/start", (PaperStartBody? body, TradingBot.DevDashboard.Services.Paper.PaperService p) =>
{
    try { return Results.Ok(p.Start(body?.Variant)); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
});
paper.MapPost("/stop", async (TradingBot.DevDashboard.Services.Paper.PaperService p) => Results.Ok(await p.StopAsync()));

md.MapGet("/live/state", (int? trades, int? tape, int? candles, TradingBot.DevDashboard.Services.Live.AtasLiveFeed f, TradingBot.DevDashboard.Services.Live.AtasLiveListener l) =>
    Results.Ok(new { listener = new { port = l.Port, error = l.ListenError }, state = f.Snapshot(Math.Clamp(trades ?? 200, 1, 2000), Math.Clamp(tape ?? 100, 1, 1000), Math.Clamp(candles ?? 120, 1, 240)) }));
md.MapGet("/live/compare", (TradingBot.DevDashboard.Services.Live.AtasLiveFeed f) => Results.Ok(f.Compare()));
// Mehrere Charts: Quellen und der zuletzt bekannte Stand jedes Charts zu einer gemeinsamen Marktzeit (at, ISO; ohne = gemeinsamer Stand).
md.MapGet("/live/charts", (TradingBot.DevDashboard.Services.Live.ChartSourceRegistry r) => Results.Ok(r.Sources()));
md.MapGet("/live/charts/snapshot", (string? at, TradingBot.DevDashboard.Services.Live.ChartSourceRegistry r) =>
    Results.Ok(r.Snapshot(string.IsNullOrWhiteSpace(at) ? null : TradingBot.DevDashboard.Services.Live.AtasLiveFeed.ParseTime(at))));
md.MapGet("/live/charts/{source:int}/bars", (int source, int? n, TradingBot.DevDashboard.Services.Live.ChartSourceRegistry r) =>
    Results.Ok(r.RecentBars(source, Math.Clamp(n ?? 60, 1, 2000))));
md.MapGet("/live/charts/{source:int}/bars/{bar:int}", (int source, int bar, string? at, TradingBot.DevDashboard.Services.Live.ChartSourceRegistry r) =>
    r.BarDetail(source, bar, string.IsNullOrWhiteSpace(at) ? null : TradingBot.DevDashboard.Services.Live.AtasLiveFeed.ParseTime(at)) is { } d ? Results.Ok(d) : Results.NotFound());
// Indikatorvergleich (zweite ATAS-Instanz ↔ eigene Rechnung). Abgleichpunkte zusätzlich lokal unter artifacts/live-compare (gitignored).
md.MapGet("/live/indicator-compare", (int? rows, TradingBot.DevDashboard.Services.Live.AtasLiveFeed f) => Results.Ok(f.IndicatorCompare(Math.Clamp(rows ?? 400, 1, 5000))));
md.MapPost("/live/indicator-checkpoint", async (LiveCheckpointRequest r, TradingBot.DevDashboard.Services.Live.AtasLiveFeed f) =>
{
    var cp = f.IndicatorCheckpoint(string.IsNullOrWhiteSpace(r.Label) ? "Abgleichpunkt" : r.Label.Trim(), r.OriginalReading);
    var dir = Path.Combine(artifactsRoot, "live-compare");
    Directory.CreateDirectory(dir);
    await File.AppendAllTextAsync(Path.Combine(dir, "checkpoints.jsonl"), System.Text.Json.JsonSerializer.Serialize(cp) + "\n");
    return Results.Ok(cp);
});
md.MapGet("/recordings/{recordingId}/provenance", (string recordingId, TradingBot.DevDashboard.Services.Live.RecordingProvenanceService p) =>
    recordingId.Any(c => !(char.IsLetterOrDigit(c) || c is '_' or '-')) ? Results.BadRequest(new { error = "ungültige Aufnahme-ID" }) : Results.Ok(p.Get(recordingId)));

// Multi-Timeframe-Orderflow-Lauf: Datenprüfung vor dem Start, Lauf, gespeicherte Läufe, deterministischer Trade-Rewind.
var mtf = app.MapGroup("/api/backtest/mtf").RequireCors(ReactCors);
mtf.MapPost("/check", (TradingBot.DevDashboard.Services.Mtf.MtfRunRequest r, TradingBot.DevDashboard.Services.Mtf.MtfRunService s) =>
{
    try { return Results.Ok(s.Check(r)); }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return Results.BadRequest(new { error = ex.Message }); }
});
mtf.MapPost("/run", async (TradingBot.DevDashboard.Services.Mtf.MtfRunRequest r, TradingBot.DevDashboard.Services.Mtf.MtfRunService s, CancellationToken ct) =>
{
    try { return Results.Ok(await s.RunAsync(r, ct)); }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
mtf.MapGet("/runs", (TradingBot.DevDashboard.Services.Mtf.MtfRunService s) => Results.Ok(s.List()));
// Welche London-/NY-Sessions der ATAS-Mitschnitte echte Tick-Reihenfolge haben (nur lesen, Ergebnis je Dateistand zwischengespeichert).
mtf.MapGet("/tick-sessions", async (TradingBot.DevDashboard.Services.Mtf.MtfRunService s, CancellationToken ct) =>
{
    try { return Results.Ok(await s.TickSessionsAsync(ct)); }
    catch (Exception ex) when (ex is InvalidOperationException or IOException) { return Results.BadRequest(new { error = ex.Message }); }
});
// ATAS-Parität (Diagnose, keine Orders, nicht in der Ergebnisliste)
mtf.MapGet("/parity/checklist", (TradingBot.DevDashboard.Services.Mtf.AtasParityService p) => Results.Ok(p.ChecklistOnly()));
// Bereitschaft eines Laufs über den normalen Einstieg (ohne Ablage in „Ergebnisse“): je Session erster verlässlicher Tick, 4RxV-Einschwingen,
// gesperrte Einstiege und die Feldaussagen des Datenchecks.
mtf.MapPost("/readiness", async (TradingBot.DevDashboard.Services.Mtf.MtfRunRequest r, TradingBot.DevDashboard.Services.Mtf.MtfRunService s, CancellationToken ct) =>
{
    try
    {
        var res = await s.RunUnsavedAsync(r, ct);
        return Results.Ok(new { res.Status, res.Error, res.Events, res.BlockedSignals, res.ContextScales, res.Readiness, Trades = res.Trades.Count,
            Statements = res.DataCheck?.Statements, Requirements = res.DataCheck?.Requirements, Segments = res.DataCheck?.Segments });
    }
    catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return Results.BadRequest(new { error = e.Message }); }
});
// Start C: offene 4RxV-Kerze einmal aus ATAS übernehmen, danach nur Rohtrades (echter RangeXvBarBuilder); Tick-für-Tick-Vergleich für das Replay.
mtf.MapGet("/parity/start-c", async (string capture, int raw, int @ref, int scale, string at, int? bars, TradingBot.DevDashboard.Services.Mtf.MtfRunService m, CancellationToken ct) =>
{
    try { return Results.Ok(TradingBot.DevDashboard.Services.Mtf.RangeXvStartC.Run(atasCaptureRoot, capture, raw, @ref, scale, await m.InstrumentTickAsync(ct),
        TradingBot.DevDashboard.Services.Live.AtasLiveFeed.ParseTime(at), bars ?? 1)); }
    catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException) { return Results.BadRequest(new { error = e.Message }); }
});
mtf.MapGet("/parity/start-c/summary", async (string capture, int raw, int @ref, int scale, TradingBot.DevDashboard.Services.Mtf.MtfRunService m, CancellationToken ct) =>
{
    try { return Results.Ok(TradingBot.DevDashboard.Services.Mtf.RangeXvStartC.Summary(atasCaptureRoot, capture, raw, @ref, scale, await m.InstrumentTickAsync(ct))); }
    catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException) { return Results.BadRequest(new { error = e.Message }); }
});
mtf.MapGet("/parity/captures", (TradingBot.DevDashboard.Services.Mtf.AtasParityService p) => Results.Ok(p.Captures()));
// 4RxV je Scale: Bot-Barbau (derselbe Builder wie Strategie) gegen native ATAS-Range-XV-Bars eines Mitschnitts; Bericht unter artifacts/atas-parity.
mtf.MapGet("/parity/range-xv", async (string capture, string sources, TradingBot.DevDashboard.Services.Mtf.MtfRunService m, CancellationToken ct) =>
{
    try
    {
        var ids = sources.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
        var rep = TradingBot.DevDashboard.Services.Mtf.RangeXvParity.Run(atasCaptureRoot, capture, ids, await m.InstrumentTickAsync(ct));
        var dir = Path.Combine(artifactsRoot, "atas-parity"); Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, $"rangexv-{capture}-{string.Join("_", ids)}.json"),
            System.Text.Json.JsonSerializer.Serialize(rep, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), ct);
        return Results.Ok(rep);
    }
    catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException) { return Results.BadRequest(new { error = e.Message }); }
});
mtf.MapGet("/parity/reports", (TradingBot.DevDashboard.Services.Mtf.AtasParityService p) => Results.Ok(p.Reports()));
mtf.MapGet("/parity/reports/{id}", (string id, TradingBot.DevDashboard.Services.Mtf.AtasParityService p) => p.Get(id) is { } r ? Results.Ok(r) : Results.NotFound(new { error = "Bericht nicht gefunden" }));
mtf.MapPost("/parity/run", async (ParityRunRequest r, TradingBot.DevDashboard.Services.Mtf.AtasParityService p, TradingBot.DevDashboard.Services.Live.ChartSourceRegistry reg, CancellationToken ct) =>
{
    reg.Capture?.Flush();
    try { return Results.Ok(await p.RunAsync(r.CaptureId ?? "", r.Checkpoints, r.CutAtUtc, ct)); }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or DirectoryNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
mtf.MapGet("/runs/{runId}", (string runId, TradingBot.DevDashboard.Services.Mtf.MtfRunService s) => s.Get(runId) is { } r ? Results.Ok(r) : Results.NotFound(new { error = "Lauf nicht gefunden" }));
mtf.MapGet("/runs/{runId}/replay", async (string runId, int trade, int? preroll, int? postroll, TradingBot.DevDashboard.Services.Mtf.MtfRunService s, CancellationToken ct) =>
{
    try { return Results.Ok(await s.ReplayAsync(runId, trade, preroll ?? 60, postroll ?? 30, ct)); }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return Results.BadRequest(new { error = ex.Message }); }
});
// „Setup ansehen“: gespeicherter Setup-Kandidat eines Beobachterlaufs, Fenster vom Ausbruch bis Trigger/letztem Schritt (read-only).
mtf.MapGet("/runs/{runId}/setup", async (string runId, int? id, string? at, int? postroll, TradingBot.DevDashboard.Services.Mtf.MtfRunService s, CancellationToken ct) =>
{
    try { return Results.Ok(await s.ReplaySetupAsync(runId, id, at, postroll ?? 20, ct)); }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return Results.BadRequest(new { error = ex.Message }); }
});

// Quant-Research-API (Auswertung, Validierung, Monte Carlo, Overfitting, Versuchsregister).
// Alle Berechnungen laufen im Backend; das React-Dashboard stellt ausschließlich echte Ergebnisse dar.
// Lang laufende Verfahren werden als Job gestartet: mit Fortschritt, Abbruch und Laufzeitgrenze.
var quant = app.MapGroup("/api/quant").RequireCors(ReactCors);

quant.MapGet("/status", async (QuantApiService s, CancellationToken ct) =>
    Results.Ok(await s.GetStatusAsync(rithmicEnabled, ct)));

quant.MapGet("/benchmarks", async (QuantApiService s, CancellationToken ct) =>
    Results.Ok(await s.ListBenchmarksAsync(ct)));

// Einzelauswertung: schnell genug für einen direkten Aufruf.
quant.MapPost("/analyze", async (QuantAnalyzeRequest request, QuantApiService s, CancellationToken ct) =>
{
    var result = await s.AnalyzeAsync(request, null, ct);
    return result.Ok ? Results.Ok(result) : Results.BadRequest(result);
});

// Lang laufende Verfahren als Job.
quant.MapPost("/jobs/walkforward", (QuantWalkForwardRequest request, QuantApiService s, QuantJobManager jobs) =>
    Results.Ok(new { jobId = jobs.Start("walkforward", async (p, ct) => await s.WalkForwardAsync(request, p, ct)) }));

quant.MapPost("/jobs/montecarlo", (QuantMonteCarloRequest request, QuantApiService s, QuantJobManager jobs) =>
    Results.Ok(new { jobId = jobs.Start("montecarlo", async (p, ct) => await s.MonteCarloAsync(request, p, ct)) }));

quant.MapPost("/jobs/robustness", (QuantRobustnessRequest request, QuantApiService s, QuantJobManager jobs) =>
    Results.Ok(new { jobId = jobs.Start("robustness", async (p, ct) => await s.RobustnessAsync(request, p, ct)) }));

quant.MapPost("/jobs/overfitting", (QuantOverfittingRequest request, QuantApiService s, QuantJobManager jobs) =>
    Results.Ok(new { jobId = jobs.Start("overfitting", async (p, ct) => await s.OverfittingAsync(request, p, ct)) }));

quant.MapGet("/jobs", (QuantJobManager jobs) => Results.Ok(jobs.List()));
quant.MapGet("/jobs/{id}", (string id, QuantJobManager jobs) =>
    jobs.Get(id) is { } state ? Results.Ok(state) : Results.NotFound(new { error = $"Job '{id}' unbekannt." }));
quant.MapPost("/jobs/{id}/cancel", (string id, QuantJobManager jobs) =>
    Results.Ok(new { cancelled = jobs.Cancel(id) }));

// Versuchsregister (vollständig, inklusive negativer und verworfener Versuche).
quant.MapGet("/campaigns", async (QuantApiService s, CancellationToken ct) => Results.Ok(await s.ListCampaignsAsync(ct)));
quant.MapGet("/trials", async (string? campaignId, QuantApiService s, CancellationToken ct) =>
    Results.Ok(await s.ListTrialsAsync(campaignId, ct)));
quant.MapGet("/trials/{id}", async (string id, QuantApiService s, CancellationToken ct) =>
    await s.GetTrialAsync(id, ct) is { } t ? Results.Ok(t) : Results.NotFound(new { error = $"Versuch '{id}' unbekannt." }));

// Finaler Holdout — einmalige, eingefrorene, dauerhaft gespeicherte Auswertung eines bereits
// ausgewählten Kandidaten. Status/Ergebnis überleben einen Neustart; ein zweiter/paralleler Start
// erzeugt keinen weiteren Lauf.
quant.MapGet("/campaigns/{id}/holdout", async (string id, QuantApiService s, CancellationToken ct) =>
    Results.Ok(await s.GetHoldoutAsync(id, ct)));
quant.MapPost("/campaigns/{id}/holdout/evaluate", async (string id, HoldoutEvaluateRequest body, QuantApiService s, ResearchOrchestrator orch, QuantJobManager jobs, CancellationToken ct) =>
{
    // Gehört die Kampagne zu einer Vergleichs-Gruppe, darf ihr finaler Holdout NUR über die Gruppensperre laufen —
    // der Familien-/Direkt-Endpunkt kann den Gruppenschutz nicht umgehen.
    if (await orch.IsGroupGovernedCampaignAsync(id, ct))
        return Results.BadRequest(new HoldoutEvaluationResponse
        {
            Ok = false, CampaignId = id, State = "Rejected",
            Error = "Register [GROUP_GOVERNED]: Diese Kampagne gehört zu einer Vergleichs-Gruppe. Der finale Holdout wird " +
                    "ausschließlich über POST /api/quant/research/campaign/{groupId}/holdout/evaluate (mit familyKey) ausgewertet — " +
                    "ein Holdout je Gruppe, kein Umgehen über den Familien-Endpunkt."
        });
    var res = await s.EvaluateHoldoutAsync(id, body, jobs, ct);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});
// Der frühere reine Verbrauch-Endpunkt ist deaktiviert: kein zweiter, widersprüchlicher Verbrauchspfad
// ohne gespeicherte Auswertung. Der Holdout wird ausschließlich über /holdout/evaluate verbraucht.
quant.MapPost("/campaigns/{id}/holdout/consume", (string id) =>
    Results.BadRequest(new QuantHoldoutConsumeResponse
    {
        Ok = false, CampaignId = id,
        Error = "Register [HOLDOUT_CONSUME_DISABLED]: Der finale Holdout wird ausschließlich über " +
                "POST /api/quant/campaigns/{id}/holdout/evaluate ausgewertet und dabei einmalig verbraucht."
    }));

// RESEARCH-LAUF — EINE Ablaufsteuerung koordiniert alle passenden Prüfungen automatisch (Daten/Backtest/
// Benchmark → Walk-forward → Robustheit → Monte Carlo → Overfitting → Holdout-Vorbereitung). Run-Id + Status
// + Teilergebnisse werden dauerhaft gespeichert; ein zweiter/paralleler Start liefert den laufenden Lauf zurück.
// Der finale Holdout wird NICHT automatisch verbraucht (separate Bestätigung über /holdout/evaluate).
quant.MapPost("/research/start", async (ResearchStartRequest body, ResearchOrchestrator orch, CancellationToken ct) =>
{
    var res = await orch.StartAsync(body, ct);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});
quant.MapGet("/research", async (string? campaignId, ResearchOrchestrator orch, CancellationToken ct) =>
    Results.Ok(await orch.ListAsync(campaignId, ct)));
quant.MapGet("/research/{id}", async (string id, ResearchOrchestrator orch, CancellationToken ct) =>
{
    var res = await orch.GetAsync(id, ct);
    return res.Ok ? Results.Ok(res) : Results.NotFound(res);
});
quant.MapPost("/research/{id}/cancel", (string id, ResearchOrchestrator orch) =>
    Results.Ok(new { cancelled = orch.Cancel(id) }));

// Mehrstrategie-Vergleich: EINE Kampagne, mehrere Familien; jede Familie durchläuft die Einzel-Pipeline.
quant.MapPost("/research/campaign/start", async (ResearchCampaignStartRequest body, ResearchOrchestrator orch, CancellationToken ct) =>
{
    var res = await orch.StartCampaignAsync(body, ct);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});
quant.MapGet("/research/campaign", async (ResearchOrchestrator orch, CancellationToken ct) =>
    Results.Ok(await orch.ListCampaignsAsync(ct)));
quant.MapGet("/research/campaign/{groupId}", async (string groupId, ResearchOrchestrator orch, CancellationToken ct) =>
{
    var res = await orch.GetCampaignAsync(groupId, ct);
    return res.Ok ? Results.Ok(res) : Results.NotFound(res);
});
// Finale Holdout-Auswertung EINER Familie über die GRUPPENSPERRE (ein gemeinsamer Holdout je Gruppe, kein
// Kandidatenwechsel, höchstens eine Reservierung — auch bei parallelen Starts).
quant.MapPost("/research/campaign/{groupId}/holdout/evaluate", async (string groupId, ResearchGroupHoldoutEvaluateRequest body, ResearchOrchestrator orch, QuantJobManager jobs, CancellationToken ct) =>
{
    var res = await orch.EvaluateGroupHoldoutAsync(groupId, body.FamilyKey, body.Request, jobs, ct);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});

// BACKTESTING — Ein-Knopf-Bericht: Vorschau (Daten/Kosten/mögliche Prüfungen), Start (EIN Auftrag, alle anwendbaren
// Analysen im Backend), gespeicherte Berichte und Vergleich OHNE Neuberechnung. Simulation-only, keine Orders.
var search = app.MapGroup("/api/backtest/strategy-search").RequireCors(ReactCors);
search.MapPost("/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    var svc = sp.GetService<TradingBot.DevDashboard.Services.Research.StrategySearchService>();
    if (svc is null) return Results.BadRequest(new { error = "Sessionplan fehlt – Strategiesuche nicht verfügbar." });
    try { return Results.Ok(await svc.RunAsync(ct)); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException) { return Results.BadRequest(new { error = ex.Message }); }
});
// Gespeicherte Strategiesuchen (nur lesen) – Liste, Zellen ohne Trades, Trades einer Zelle.
search.MapGet("/runs", (TradingBot.DevDashboard.Services.Research.RobustnessService r) => Results.Ok(r.ListSearchRuns()));
search.MapGet("/runs/{id}", (string id, TradingBot.DevDashboard.Services.Research.RobustnessService r) =>
    r.GetSearchRun(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Strategiesuche nicht gefunden." }));
search.MapGet("/runs/{id}/trades", (string id, string config, string session, string period, decimal? slippage,
    TradingBot.DevDashboard.Services.Research.RobustnessService r) =>
    r.SearchTrades(id, config, session, period, slippage) is { } t ? Results.Ok(t) : Results.NotFound(new { error = "Strategiesuche nicht gefunden." }));
// Orderflow am 1m-Schluss: Lauf starten, gespeicherte Läufe lesen, Journal, Kandidat mit Entscheidungskette, Session-Kerzen fürs Replay.
var ofv = app.MapGroup("/api/backtest/orderflow-variants").RequireCors(ReactCors);
TradingBot.DevDashboard.Services.Research.OrderflowVariantService? Ofv(IServiceProvider sp) => sp.GetService<TradingBot.DevDashboard.Services.Research.OrderflowVariantService>();
ofv.MapPost("/run", async (string? dataset, IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Variantenlauf nicht verfügbar." });
    // Nur feste, vorab dokumentierte Datensätze: "ungenutzt" = Tage außerhalb der 448 (docs/OR15_FRESH_DAYS_FREEZE.md).
    TradingBot.DevDashboard.Services.Research.OfDataSet? ds = null;
    if (dataset == "ungenutzt")
        ds = new("ungenutzt", Path.Combine(artifactsRoot, "strategy-research", "candles-fresh"),
            "Ungenutzte Tage (nicht in den 448)",
            "1m-OHLC aus der ATAS-1m-Chart-Historie der Live-Mitschnitte (Rohpreise, Raster 0,25), Auswahl nach docs/OR15_FRESH_DAYS_FREEZE.md. Kein Footprint, daher Filtervarianten „Daten fehlen“.",
            "docs/OR15_FRESH_DAYS_FREEZE.md",
            new[] { "Unveränderte Regel; geprüft wird nur „15-min-Opening-Range · Preisregel allein“ – die übrigen Varianten laufen mit, haben ohne Footprint aber keine Filterdaten.",
                    "Tage und Ausschlussgründe vor dem Lauf festgelegt: artifacts/strategy-research/candles-fresh/days.json.",
                    "Wenige Tage: Zusatzbeleg, keine Bestätigung.", "Stop vor Ziel, wenn eine Kerze beide berührt (konservativ, wie V2)." });
    else if (!string.IsNullOrEmpty(dataset)) return Results.BadRequest(new { error = "Unbekannter Datensatz: " + dataset });
    try { var r = await svc.RunAsync(ct, ds); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv.MapGet("/catalog", () => Results.Ok(TradingBot.DevDashboard.Services.Research.OrderflowVariantService.Catalog.Select(d => new { d.Id, d.Level, d.Filter, d.Label })));
ofv.MapGet("/runs", (IServiceProvider sp) => Results.Ok(Ofv(sp)?.List() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.OfRunSummary>()));
ofv.MapGet("/runs/{id}", (string id, IServiceProvider sp) => Ofv(sp)?.View(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv.MapGet("/runs/{id}/journal", (string id, string variant, string session, decimal? slippage, string? group, IServiceProvider sp) =>
    Ofv(sp)?.Journal(id, variant, session, slippage, group) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Journal nicht gefunden." }));
ofv.MapGet("/runs/{id}/candidate", (string id, string variant, int cid, string? tv, IServiceProvider sp) =>
    Ofv(sp)?.Candidate(id, variant, cid, tv) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Kandidat nicht gefunden." }));
ofv.MapGet("/bars", (string session, string day, IServiceProvider sp) =>
    Ofv(sp)?.SessionBars(session, day) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Keine 1m-Footprints für diese Session." }));
// MOMENTUM AM PREISLEVEL – Lauf, Ergebnisse, Journal, Trade mit Entscheidungsspur, 1m-Kerzen mit VWAP. Nur lesen/simulieren.
var poi = app.MapGroup("/api/backtest/poi-momentum").RequireCors(ReactCors);
TradingBot.DevDashboard.Services.Research.PoiMomentumService? Poi(IServiceProvider sp) => sp.GetService<TradingBot.DevDashboard.Services.Research.PoiMomentumService>();
poi.MapPost("/run", async (decimal? riskBudget, int? maxContracts, decimal? dailyLoss, string? sizingSource, IServiceProvider sp, CancellationToken ct) =>
{
    if (Poi(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – POI-Lauf nicht verfügbar." });
    // Positionsgröße nur, wenn ausdrücklich eingestellt (kein Budget im Profil → kein erfundenes Budget).
    TradingBot.Backtesting.Ohlc.PoiSizing? sz = null;
    if (riskBudget is { } rb)
    {
        if (rb <= 0 || maxContracts is not > 0 || dailyLoss is <= 0) return Results.BadRequest(new { error = "riskBudget > 0, maxContracts > 0 und dailyLoss > 0 (optional) nötig." });
        sz = new(rb, maxContracts.Value, dailyLoss);
    }
    try { var r = await svc.RunAsync(sz, sizingSource, ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException) { return Results.BadRequest(new { error = ex.Message }); }
});
poi.MapGet("/runs", (IServiceProvider sp) => Results.Ok(Poi(sp)?.List() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.PoiRunSummary>()));
poi.MapGet("/runs/{id}", (string id, IServiceProvider sp) => Poi(sp)?.View(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
poi.MapGet("/runs/{id}/journal", (string id, string variant, string plan, string mode, string? session, string? setup, string? poi, string? ids, IServiceProvider sp) =>
    Poi(sp)?.Journal(id, variant, plan, mode, session ?? "Beide", setup ?? "alle", poi ?? "alle", ids) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Journal nicht gefunden." }));
poi.MapGet("/runs/{id}/trade", (string id, int rid, IServiceProvider sp) =>
    Poi(sp)?.Trade(id, rid) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Reaktion nicht gefunden." }));
poi.MapGet("/bars", (string session, string day, IServiceProvider sp) =>
    Poi(sp)?.Bars(session, day) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Keine 1m-Footprints für diese Session." }));
// NY POC REACTION V1 – Lauf starten (Simulation), Berichte, Trade mit Entscheidungsspur und Vorprofil. Keine Orders.
var nypoc = app.MapGroup("/api/backtest/nypoc").RequireCors(ReactCors);
TradingBot.DevDashboard.Services.Research.NyPocV1Service? NyPoc(IServiceProvider sp) => sp.GetService<TradingBot.DevDashboard.Services.Research.NyPocV1Service>();
nypoc.MapGet("/config", async (IServiceProvider sp, CancellationToken ct) =>
{
    var (instrument, fee, _, feeExample) = await sp.GetRequiredService<BacktestApiService>().ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
    decimal side = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
    return Results.Ok(new { strategy = TradingBot.Application.Strategies.Research.NyPocReactionV1.Name, id = TradingBot.Application.Strategies.Research.NyPocReactionV1.Id,
        frozenAt = TradingBot.Application.Strategies.Research.NyPocReactionV1.FrozenAt, rulesDoc = TradingBot.Application.Strategies.Research.NyPocReactionV1.RulesDoc,
        feePerSide = side, slippageTicks = fee.EstimatedSlippageTicks, feeIsExample = feeExample, tickSize = instrument.TickSize, pointValue = instrument.PointValue,
        dataFrom = "2026-01-02", dataTo = "2026-11-24" });
});
nypoc.MapPost("/run", async (TradingBot.DevDashboard.Services.Research.NyPocRequest req, IServiceProvider sp, CancellationToken ct) =>
{
    if (NyPoc(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – NY-POC-Lauf nicht verfügbar." });
    if (req.SlippageTicks is < 0 or > 10) return Results.BadRequest(new { error = "Slippage 0–10 Ticks." });
    if (req.Risk is { } rk && (rk.FixedContracts < 1 || rk.MaxContracts < 1 || rk.RiskPerTrade is <= 0 || rk.DailyLossLimit is <= 0 || rk.MaxTradesPerDay is < 1 || rk.DrawdownLimit is <= 0))
        return Results.BadRequest(new { error = "Risikomodell: Kontrakte ≥ 1, Budget/Limits > 0." });
    try { var r = await svc.RunAsync(req, ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException) { return Results.BadRequest(new { error = ex.Message }); }
});
nypoc.MapGet("/runs", (IServiceProvider sp) => Results.Ok(NyPoc(sp)?.List() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.NyPocRunSummary>()));
nypoc.MapGet("/runs/{id}", (string id, IServiceProvider sp) => NyPoc(sp)?.View(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
nypoc.MapGet("/runs/{id}/trade", (string id, int rid, IServiceProvider sp) =>
    NyPoc(sp)?.Trade(id, rid) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Reaktion nicht gefunden." }));
// MNQ ORDERFLOW SCALPER – Lauf (Simulation), Berichte, Trades je Variante/Plan, Trade-Replay mit Entscheidungsspur, Session-Kerzen mit Merkmalen. Keine Orders.
var scalp = app.MapGroup("/api/backtest/scalp").RequireCors(ReactCors);
TradingBot.DevDashboard.Services.Research.ScalperService? Scalp(IServiceProvider sp) => sp.GetService<TradingBot.DevDashboard.Services.Research.ScalperService>();
scalp.MapGet("/config", async (IServiceProvider sp, CancellationToken ct) =>
{
    var (instrument, fee, _, feeExample) = await sp.GetRequiredService<BacktestApiService>().ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
    decimal side = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
    return Results.Ok(new { strategy = TradingBot.DevDashboard.Services.Research.ScalperService.Name, rulesDoc = TradingBot.DevDashboard.Services.Research.ScalperService.RulesDoc,
        frozenAt = TradingBot.DevDashboard.Services.Research.ScalperService.FrozenAt, v1Run = TradingBot.DevDashboard.Services.Research.ScalperService.V1Run,
        variants = TradingBot.Application.Strategies.Research.ScalpDetector.Variants.Select(v => new { id = v.Id, label = v.Label })
            .Append(new { id = TradingBot.Application.Strategies.Research.ScalpDetector.ComboId, label = TradingBot.Application.Strategies.Research.ScalpDetector.ComboLabel }),
        plans = TradingBot.DevDashboard.Services.Research.ScalperService.Plans.Select(p => new { id = p.Id, label = p.Label }),
        feePerSide = side, slippageTicks = fee.EstimatedSlippageTicks, feeIsExample = feeExample, tickSize = instrument.TickSize, pointValue = instrument.PointValue });
});
scalp.MapPost("/run", async (TradingBot.DevDashboard.Services.Research.ScalpRequest req, IServiceProvider sp, CancellationToken ct) =>
{
    if (Scalp(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Scalper-Lauf nicht verfügbar." });
    if (req.SlippageTicks is < 0 or > 10) return Results.BadRequest(new { error = "Slippage 0–10 Ticks." });
    try { var r = await svc.RunAsync(req, ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException) { return Results.BadRequest(new { error = ex.Message }); }
});
scalp.MapGet("/runs", (IServiceProvider sp) => Results.Ok(Scalp(sp)?.List() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.ScalpRunSummary>()));
scalp.MapGet("/runs/{id}", (string id, IServiceProvider sp) => Scalp(sp)?.Get(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
scalp.MapGet("/runs/{id}/trades", (string id, string variant, string plan, IServiceProvider sp) =>
    Scalp(sp)?.Trades(id, variant, plan) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Trades nicht gefunden." }));
scalp.MapGet("/runs/{id}/trade", async (string id, string variant, string plan, int rid, IServiceProvider sp, CancellationToken ct) =>
    Scalp(sp) is { } svc && await svc.Trade(id, variant, plan, rid, ct) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Trade nicht gefunden." }));
scalp.MapGet("/bars", async (string session, string day, IServiceProvider sp, CancellationToken ct) =>
    Scalp(sp) is { } svc && await svc.Bars(session, day, ct) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Session nicht gefunden." }));
// SMART POI ORDERFLOW SCALPER – Lauf (Simulation), Bericht, Trades/Skips je Zelle, Kandidaten-Journal, Trade mit Stopänderungen, Session-Replay. Keine Orders.
var spoi = app.MapGroup("/api/backtest/smartpoi").RequireCors(ReactCors);
TradingBot.DevDashboard.Services.Research.SmartPoiService? Spoi(IServiceProvider sp) => sp.GetService<TradingBot.DevDashboard.Services.Research.SmartPoiService>();
spoi.MapGet("/config", async (IServiceProvider sp, CancellationToken ct) =>
{
    var (instrument, fee, _, feeExample) = await sp.GetRequiredService<BacktestApiService>().ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
    decimal side = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
    return Results.Ok(new { strategy = TradingBot.DevDashboard.Services.Research.SmartPoiService.Name, rulesDoc = TradingBot.DevDashboard.Services.Research.SmartPoiService.RulesDoc,
        frozenAt = TradingBot.DevDashboard.Services.Research.SmartPoiService.FrozenAt,
        strategies = TradingBot.Application.Strategies.Research.SmartPoi.SmartPoiEngine.Strategies.Select(s => new { id = s.Id, label = s.Label }),
        variants = TradingBot.DevDashboard.Services.Research.SmartPoiService.Variants,
        feePerSide = side, slippageTicks = fee.EstimatedSlippageTicks, feeIsExample = feeExample, tickSize = instrument.TickSize, pointValue = instrument.PointValue });
});
spoi.MapPost("/run", async (TradingBot.DevDashboard.Services.Research.SpRequest req, IServiceProvider sp, CancellationToken ct) =>
{
    if (Spoi(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Smart-POI-Lauf nicht verfügbar." });
    if (req.SlippageTicks is < 0 or > 10) return Results.BadRequest(new { error = "Slippage 0–10 Ticks." });
    try { var r = await svc.RunAsync(req, ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException) { return Results.BadRequest(new { error = ex.Message }); }
});
spoi.MapGet("/runs", (IServiceProvider sp) => Results.Ok(Spoi(sp)?.List() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.SpRunSummary>()));
spoi.MapGet("/runs/{id}", (string id, IServiceProvider sp) => Spoi(sp)?.Get(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
spoi.MapGet("/runs/{id}/trades", (string id, string strategy, string variant, string exit, IServiceProvider sp) =>
    Spoi(sp)?.Trades(id, strategy, variant, exit) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Trades nicht gefunden." }));
spoi.MapGet("/runs/{id}/skips", (string id, string strategy, string variant, string exit, IServiceProvider sp) =>
    Spoi(sp)?.Skips(id, strategy, variant, exit) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Skips nicht gefunden." }));
spoi.MapGet("/runs/{id}/candidates", (string id, string? strategy, IServiceProvider sp) =>
    Spoi(sp)?.Candidates(id, strategy) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Kandidaten nicht gefunden." }));
spoi.MapGet("/runs/{id}/journal", (string id, string strategy, string variant, string exit, string? kind, string? key, int? offset, int? limit, IServiceProvider sp) =>
    Spoi(sp)?.Journal(id, strategy, variant, exit, kind, key, offset ?? 0, limit ?? 200) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Journal nicht gefunden." }));
spoi.MapGet("/runs/{id}/trade", async (string id, string strategy, string variant, string exit, int rid, IServiceProvider sp, CancellationToken ct) =>
    Spoi(sp) is { } svc && await svc.Trade(id, strategy, variant, exit, rid, ct) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Trade nicht gefunden." }));
spoi.MapGet("/session", async (string session, string day, IServiceProvider sp, CancellationToken ct) =>
    Spoi(sp) is { } svc && await svc.Session(session, day, ct) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Session nicht gefunden." }));
// SMART ORDERFLOW V2 – Lauf (Simulation), Bericht, Trades je Konfiguration, Journal, Replay je Signal. Keine Orders.
var ofv2 = app.MapGroup("/api/backtest/ofv2").RequireCors(ReactCors);
TradingBot.DevDashboard.Services.Research.OrderflowV2Service? Ofv2(IServiceProvider sp) => sp.GetService<TradingBot.DevDashboard.Services.Research.OrderflowV2Service>();
ofv2.MapGet("/config", async (IServiceProvider sp, CancellationToken ct) =>
{
    var (instrument, fee, _, feeExample) = await sp.GetRequiredService<BacktestApiService>().ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
    decimal side = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
    return Results.Ok(new { strategy = TradingBot.DevDashboard.Services.Research.OrderflowV2Service.Name, rulesDoc = TradingBot.DevDashboard.Services.Research.OrderflowV2Service.RulesDoc,
        frozenAt = TradingBot.DevDashboard.Services.Research.OrderflowV2Service.FrozenAt, configs = TradingBot.DevDashboard.Services.Research.OrderflowV2Service.Configs,
        exits = TradingBot.DevDashboard.Services.Research.OrderflowV2Service.AllExits.Where(x => x != TradingBot.Backtesting.Ohlc.V2Exit.Free)
            .Select(x => new { id = x.ToString(), label = TradingBot.Backtesting.Ohlc.OrderflowV2Simulator.Label(x) }),
        running = Ofv2(sp)?.Running ?? false,
        instrument = instrument.Symbol, feePerSide = side, slippageTicks = fee.EstimatedSlippageTicks, feeIsExample = feeExample, tickSize = instrument.TickSize, pointValue = instrument.PointValue });
});
ofv2.MapPost("/run", async (TradingBot.DevDashboard.Services.Research.OfV2Request req, IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – V2-Lauf nicht verfügbar." });
    if (req.SlippageTicks is < 0 or > 10) return Results.BadRequest(new { error = "Slippage 0–10 Ticks." });
    try { var r = await svc.RunAsync(req, ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.List() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.OfV2RunSummary>()));
ofv2.MapGet("/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.Get(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/runs/{id}/trades", (string id, string config, IServiceProvider sp) =>
    Ofv2(sp)?.Trades(id, config) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Trades nicht gefunden." }));
ofv2.MapGet("/runs/{id}/journal", (string id, string config, string? kind, string? account, int? offset, int? limit, IServiceProvider sp) =>
    Ofv2(sp)?.Journal(id, config, kind, account, offset ?? 0, limit ?? 200) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Journal nicht gefunden." }));
ofv2.MapGet("/runs/{id}/replay", async (string id, string config, int signal, IServiceProvider sp, CancellationToken ct) =>
    Ofv2(sp) is { } svc && await svc.Replay(id, config, signal, ct) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Signal nicht gefunden." }));
// Tagesmanagement (docs/DAILY_TRADE_MANAGEMENT_RULES.md) – Simulation über alle Sessions, feste Tagesregeln D0–D10 + SELECTIVE TRADER V1. Keine Orders.
ofv2.MapPost("/daily/run", async (TradingBot.DevDashboard.Services.Research.DtmRequest req, IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Tagesmanagement-Lauf nicht verfügbar." });
    if (req.SlippageTicks is < 0 or > 10) return Results.BadRequest(new { error = "Slippage 0–10 Ticks." });
    try { var r = await svc.RunDailyAsync(req, ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/daily/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListDaily() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.DtmRunSummary>()));
ofv2.MapGet("/daily/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetDaily(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/daily/runs/{id}/trades", (string id, string config, string rule, IServiceProvider sp) =>
    Ofv2(sp)?.DailyTrades(id, config, rule) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Trades nicht gefunden." }));
ofv2.MapGet("/daily/runs/{id}/day", async (string id, string config, string rule, string day, IServiceProvider sp, CancellationToken ct) =>
    Ofv2(sp) is { } svc && await svc.DailyDay(id, config, rule, day, ct) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Tag nicht gefunden." }));
// LucidFlex 50K (docs/LUCIDFLEX_50K_RULES.md) – historische Challenge-/Funded-Simulation auf NY POC V1. Keine Orders, keine Verbindung zu einem Konto.
ofv2.MapPost("/lucid/run", async (TradingBot.DevDashboard.Services.Research.LucidRequest req, IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Lucid-Simulation nicht verfügbar." });
    try { var r = await svc.RunLucidAsync(req, ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/lucid/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListLucid() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.LucidRunSummary>()));
ofv2.MapGet("/lucid/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetLucid(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/lucid/runs/{id}/sims", (string id, string variant, int micros, int slip, string mode, IServiceProvider sp) =>
    Ofv2(sp)?.LucidSims(id, variant, micros, slip, mode) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Simulationen nicht gefunden." }));
ofv2.MapGet("/lucid/runs/{id}/account", (string id, string variant, int micros, int slip, string mode, string start, IServiceProvider sp) =>
    Ofv2(sp)?.LucidAccount(id, variant, micros, slip, mode, start) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Konto nicht gefunden." }));
// LucidFlex Intelligent Trader V1 (docs/LUCIDFLEX_INTELLIGENT_TRADER.md) – Audit, Szenarien, Time-to-Pass, Auszahlungen, Stress, Monte Carlo. Nur Simulation.
ofv2.MapPost("/trader/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunTraderAsync(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/trader/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListTrader() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.TrRunSummary>()));
ofv2.MapGet("/trader/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetTrader(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/trader/runs/{id}/sims", (string id, string scenario, string mode, IServiceProvider sp) =>
    Ofv2(sp)?.TraderSims(id, scenario, mode) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Simulationen nicht gefunden." }));
ofv2.MapGet("/trader/runs/{id}/account", (string id, string scenario, string mode, string? start, string? payout, bool? single, bool? rebuy, IServiceProvider sp) =>
    Ofv2(sp)?.TraderAccount(id, scenario, mode, start, payout ?? "P0", single ?? false, rebuy ?? false) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Konto nicht gefunden." }));
// LucidFlex 50K – 21 Kalendertage (docs/LUCID_21D_FREEZE.md): V1 + Ergänzung OIP, vier Modelle, feste Startfenster. Nur Simulation.
ofv2.MapPost("/l21/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunL21Async(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/l21/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListL21() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.L21RunSummary>()));
ofv2.MapGet("/l21/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetL21(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/l21/runs/{id}/outcomes", (string id, string model, IServiceProvider sp) =>
    Ofv2(sp)?.L21Outcomes(id, model) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Ergebnisse nicht gefunden." }));
ofv2.MapGet("/l21/runs/{id}/account", (string id, string model, string start, int? qty, int? slip, string? mode, int? h, IServiceProvider sp) =>
    Ofv2(sp)?.L21Account(id, model, start, qty ?? 3, slip ?? 1, mode ?? "OpenSure", h ?? 21) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Konto nicht gefunden." }));
ofv2.MapGet("/l21/runs/{id}/replay", (string id, string day, string session, IServiceProvider sp) =>
    Ofv2(sp)?.L21Replay(id, day, session) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Session nicht gefunden." }));
// X30 (docs/LUCID_X30_REGISTER.md): 120 Varianten (Signal × Ausstieg × Größe × eigener Tagesstopp), Auswahl auf Entwicklung, Prüfung ab 01.08. Nur Simulation.
ofv2.MapPost("/x30/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunX30Async(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/x30/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListX30() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.X30RunSummary>()));
ofv2.MapGet("/x30/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetX30(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
// LIM (docs/LUCID_LIMIT_REGISTER.md): V1 Limit-Einstieg an der Triggerlinie gegen Market-Einstieg, gleiche Signale/Kosten/Sessionregeln. Nur Simulation.
ofv2.MapPost("/lim/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunLimAsync(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/lim/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListLim() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.LimRunSummary>()));
ofv2.MapGet("/lim/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetLim(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
// E60 (docs/LUCID_E60_REGISTER.md): dieselben Eval30-Konten bis Tag 60 fortgeführt, Status je Stichtag, Kontoverlauf. Nur Simulation.
ofv2.MapPost("/e60/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunE60Async(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
// Geldrechnung EIN LucidFlex-50K-Konto je Start (docs/LUCID_MONEY_REGISTER.md): Eval → Funded → modellierte Auszahlungen, Vorwärtstest-Inventar. Nur Simulation.
ofv2.MapPost("/money/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunMoneyAsync(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapPost("/cashflow/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    // Funded-Cashflow A/B/C · Flex + Pro (docs/LUCID_CASHFLOW_REGISTER.md). Nur Simulation.
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunCashflowAsync(ct); return Results.Ok(new { r.RunId, r.Seconds }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/cashflow/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListCashflow() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.CashflowRunSummary>()));
ofv2.MapGet("/cashflow/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetCashflow(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/money/runs",(IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListMoney() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.MoneyRunSummary>()));
ofv2.MapGet("/money/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetMoney(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/money/runs/{id}/account", (string id, string key, string start, IServiceProvider sp) =>
    Ofv2(sp)?.MoneyAccount(id, key, start) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Konto nicht gefunden." }));
// VORWÄRTSTEST B/R0 (docs/LUCID_FORWARD_REGISTER.md): ein simuliertes Konto auf neuen Live-Sessions nach dem Freeze. Nur Simulation – keine Orders, keine Broker-Verbindung.
// B/R0-KERN (Br0Core): Gleichheit mit dem Referenzpfad + Kausalität (Präfix-Prüfung). Nur Rechnung, keine Orders.
// Historisches Beispiel-Journal (Live-Engine + Shadow auf gespeicherten Daten, gekennzeichnet; kein Demo-Fill) in <Journal>/historisch.
ofv2.MapPost("/br0/history-example", (string? session, string? day, TradingBot.DevDashboard.Services.Demo.DemoJournalService dj, IServiceProvider sp) => Fwd(sp, s => Results.Ok(new { runId = s.Br0HistoryExample(dj.HistoryRoot, session, day), root = dj.HistoryRoot })));
ofv2.MapGet("/br0/parity", (bool? causal, bool? live, IServiceProvider sp) => Fwd(sp, s => Results.Ok(s.Br0Parity(causal ?? true, live ?? false))));
ofv2.MapGet("/forward", (IServiceProvider sp) => Fwd(sp, s => Results.Ok(s.ForwardView())));
ofv2.MapGet("/forward/recorder", (IServiceProvider sp) => Fwd(sp, s => Results.Ok(s.ForwardRecorder())));
ofv2.MapPost("/forward/ingest", (IServiceProvider sp) => Fwd(sp, s => Results.Ok(s.ForwardIngest())));
// Automatischer Import: Status (zentrales Register?, nächster Lauf, letzte Läufe) und ein sofortiger Durchlauf (Import → P1 → Sicherung). Keine Orders.
ofv2.MapGet("/forward/auto", (IServiceProvider sp) =>
    sp.GetService<TradingBot.DevDashboard.Services.Research.ForwardAutoIngestService>() is { } a ? Results.Ok(a.Status()) : Results.NotFound(new { error = "Kein Sessionplan – automatischer Import nicht verfügbar." }));
ofv2.MapPost("/forward/auto/run", async (IServiceProvider sp, CancellationToken ct) =>
    sp.GetService<TradingBot.DevDashboard.Services.Research.ForwardAutoIngestService>() is { } a ? Results.Ok(await a.RunOnceAsync("manuell (Dashboard/API)", ct)) : Results.NotFound(new { error = "Kein Sessionplan – automatischer Import nicht verfügbar." }));
// Forward-Import v2 (docs/FORWARD_INGEST_V2.md): Zusatzbewertung über alle Aufnahmedateien je Session; liest das Register nur, schreibt nur forward-ingest-v2.json.
if (liveSchedule is not null)
    TradingBot.DevDashboard.Services.Research.ForwardIngestV2.Map(app, new TradingBot.DevDashboard.Services.Research.ForwardIngestV2(liveSchedule, forwardMarkerPath,
        atasCaptureRoot, repoRoot ?? AppContext.BaseDirectory,
        app.Configuration["ForwardIngestV2:Output"] is { Length: > 0 } fv2 ? fv2 : TradingBot.DevDashboard.Services.Research.ForwardIngestV2.DefaultOutputPath()), ReactCors);
ofv2.MapGet("/forward/session", (string key, string day, bool? probe, IServiceProvider sp) =>
    Fwd(sp, s => s.ForwardReplay(key, day, probe ?? false) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Session nicht gefunden." })));
// ALPHA3-SHADOW-01: P0 (B/R0) und P1 (nur Short) virtuell auf denselben Vorwärtssessions; nur Rechnung, keine Orders (docs/alpha/ALPHA3_FORWARD_REGISTER.md).
ofv2.MapGet("/forward/shadow", (IServiceProvider sp) => Fwd(sp, s => Results.Ok(s.ShadowCompare())));
ofv2.MapGet("/forward/shadow/status", (IServiceProvider sp) => Fwd(sp, s => Results.Ok(s.ShadowStatus())));
ofv2.MapGet("/forward/shadow/session", (string day, string session, IServiceProvider sp) => Fwd(sp, s => Results.Ok(s.ShadowSession(day, session))));
ofv2.MapPost("/forward/decisions", (TradingBot.DevDashboard.Services.Research.FwdDecisionRequest q, IServiceProvider sp) => Fwd(sp, s => Results.Ok(s.AddDecision(q))));
static IResult Fwd(IServiceProvider sp, Func<TradingBot.DevDashboard.Services.Research.OrderflowV2Service, IResult> f)
{
    if (sp.GetService<TradingBot.DevDashboard.Services.Research.OrderflowV2Service>() is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { return f(svc); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException or FormatException) { return Results.BadRequest(new { error = ex.Message }); }
}
ofv2.MapPost("/e60/na/run",async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunNaAsync(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapPost("/e60/amt/run",async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunAmtAsync(ct); return Results.Ok(new { r.RunId, r.Seconds }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/e60/runs",(IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListE60() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.E60RunSummary>()));
ofv2.MapGet("/e60/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetE60(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/e60/runs/{id}/account", (string id, string model, int slip, string start, IServiceProvider sp) =>
    Ofv2(sp)?.E60Account(id, model, slip, start) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Konto nicht gefunden." }));
// H14 (docs/LUCID_H14_REGISTER.md): vier neue Marktverhalten, Walk-Forward, LucidFlex 50K 7/14/21/30 Tage. Nur Simulation.
ofv2.MapPost("/h14/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunH14Async(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/h14/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListH14() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.H14RunSummary>()));
ofv2.MapGet("/h14/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetH14(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/h14/runs/{id}/replay", (string id, string day, string session, IServiceProvider sp) =>
    Ofv2(sp)?.H14Replay(id, day, session) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Session nicht gefunden." }));
// Eval30 (docs/LUCID_EVAL30_FREEZE.md): sechs Kombinationen A/B × R0/R1/R2 auf identischen 30-Kalendertage-Fenstern, Flex + Pro. Nur Simulation.
ofv2.MapPost("/e30/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunE30Async(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/e30/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListE30() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.E30RunSummary>()));
ofv2.MapGet("/e30/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetE30(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/e30/runs/{id}/outcomes", (string id, string product, string model, int? slip, IServiceProvider sp) =>
    Ofv2(sp)?.E30Outcomes(id, product, model, slip ?? 1) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Ergebnisse nicht gefunden." }));
ofv2.MapGet("/e30/runs/{id}/account", (string id, string product, string model, string start, int? slip, string? mode, IServiceProvider sp) =>
    Ofv2(sp)?.E30Account(id, product, model, start, slip ?? 1, mode ?? "OpenSure") is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Konto nicht gefunden." }));
// LucidFlex Adaptive Trader V3 (docs/LUCID_V3_FREEZE.md): Tagessteuerung D0–D5 × Kombinationen A/B/C, Gründe, Konten, Robustheit. Nur Simulation.
ofv2.MapPost("/v3/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunV3Async(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/v3/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListV3() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.V3RunSummary>()));
ofv2.MapGet("/v3/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetV3(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/v3/runs/{id}/outcomes", (string id, string cfg, int? h, IServiceProvider sp) =>
    Ofv2(sp)?.V3Outcomes(id, cfg, h ?? 21) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Ergebnisse nicht gefunden." }));
ofv2.MapGet("/v3/runs/{id}/windows", (string id, string cfg, int? h, IServiceProvider sp) =>
    Ofv2(sp)?.V3Windows(id, cfg, h ?? 21) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Fenster nicht gefunden." }));
ofv2.MapGet("/v3/runs/{id}/account", (string id, string cfg, string start, int? qty, int? slip, string? mode, int? h, IServiceProvider sp) =>
    Ofv2(sp)?.V3Account(id, cfg, start, qty ?? 3, slip ?? 1, mode ?? "OpenSure", h ?? 21) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Konto nicht gefunden." }));
ofv2.MapGet("/v3/runs/{id}/replay", (string id, string day, string session, IServiceProvider sp) =>
    Ofv2(sp)?.V3Replay(id, day, session) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Session nicht gefunden." }));
// MNQ Orderflow Confluence Scalper V1 (docs/CONFLUENCE_SCALPER_V1_FREEZE.md): Spur H/T, Einstiegsqualität, Konten 1–30 MNQ, Replay. Nur Simulation.
ofv2.MapPost("/cs1/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunCsAsync(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/cs1/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListCs() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.CsRunSummary>()));
ofv2.MapGet("/cs1/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetCs(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/cs1/runs/{id}/journal", (string id, string v, string x, IServiceProvider sp) =>
    Ofv2(sp)?.CsJournal(id, v, x) is { } r ? Results.Ok(r) : Results.NotFound(new { error = "Journal nicht gefunden." }));
ofv2.MapGet("/cs1/runs/{id}/outcomes", (string id, string v, string x, int? qty, int? h, IServiceProvider sp) =>
    Ofv2(sp)?.CsOutcomes(id, v, x, qty ?? 10, h ?? 21) is { } r ? Results.Ok(r) : Results.NotFound(new { error = "Ergebnisse nicht gefunden." }));
ofv2.MapGet("/cs1/runs/{id}/account", (string id, string v, string x, string start, int? qty, int? h, IServiceProvider sp) =>
    Ofv2(sp)?.CsAccount(id, v, x, start, qty ?? 10, h ?? 21) is { } r ? Results.Ok(r) : Results.NotFound(new { error = "Konto nicht gefunden." }));
ofv2.MapGet("/cs1/runs/{id}/session", (string id, string day, string session, string? x, IServiceProvider sp) =>
    Ofv2(sp)?.CsSession(id, day, session, x ?? "E2") is { } r ? Results.Ok(r) : Results.NotFound(new { error = "Session nicht gefunden." }));
ofv2.MapGet("/cs1/runs/{id}/ticks", (string id, string day, string session, IServiceProvider sp) =>
    Ofv2(sp)?.CsTickSession(id, day, session) is { } r ? Results.Text(r, "application/json") : Results.NotFound(new { error = "Tick-Session nicht gefunden." }));
// POI-Pullback mit Absorption und Momentum V1 – Minutenpfad (docs/POI_PULLBACK_V1_RULES.md). Nur Simulation.
ofv2.MapPost("/pp1/run", async (IServiceProvider sp, CancellationToken ct) =>
{
    if (Ofv2(sp) is not { } svc) return Results.BadRequest(new { error = "Sessionplan fehlt – Simulation nicht verfügbar." });
    try { var r = await svc.RunPpAsync(ct); return Results.Ok(new { r.RunId }); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException) { return Results.BadRequest(new { error = ex.Message }); }
});
ofv2.MapGet("/pp1/runs", (IServiceProvider sp) => Results.Ok(Ofv2(sp)?.ListPp() ?? Array.Empty<TradingBot.DevDashboard.Services.Research.PpmRunSummary>()));
ofv2.MapGet("/pp1/runs/{id}", (string id, IServiceProvider sp) => Ofv2(sp)?.GetPp(id) is { } v ? Results.Ok(v) : Results.NotFound(new { error = "Lauf nicht gefunden." }));
ofv2.MapGet("/pp1/runs/{id}/session", (string id, string day, string session, IServiceProvider sp) =>
    Ofv2(sp)?.PpSession(id, day, session) is { } r ? Results.Ok(r) : Results.NotFound(new { error = "Session nicht gefunden." }));
// Datenbestand der Session-Tage (docs/SESSION_DATA_INVENTORY.md) – Zusammenfassung für „X von 448 Sessions auswertbar“.
app.MapGet("/api/backtest/data-inventory", () =>
{
    var p = Path.Combine(artifactsRoot, "data-audit", "2026-12-04", "session_inventory.json");
    if (!File.Exists(p)) return Results.NotFound(new { error = "Inventar fehlt – research/data-audit/session_inventory.py ausführen." });
    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p));
    var z = doc.RootElement.GetProperty("zusammenfassung");
    return Results.Ok(new
    {
        source = "artifacts/data-audit/2026-12-04/session_inventory.json", doc = "docs/SESSION_DATA_INVENTORY.md",
        sessions = z.GetProperty("sessionTage").GetInt32(), london = z.GetProperty("london").GetInt32(), newYork = z.GetProperty("newYork").GetInt32(),
        candles = z.GetProperty("kerzen").GetInt32(), orderflow1m = z.GetProperty("orderflow1m").GetInt32(), real4RxV = z.GetProperty("echter4RxV").GetInt32(),
        serverHistory5m = z.GetProperty("serverhistorie5m").GetInt32(),
        perVariant = new[]
        {
            new { kind = "Preisregel (Kerzen)", usable = z.GetProperty("kerzen").GetInt32(), note = "1m-OHLC aus belegten Originaldaten" },
            new { kind = "+ Delta am 1m-Schluss", usable = z.GetProperty("orderflow1m").GetInt32(), note = "Schlussdelta aus Bid/Ask je Minute; Max/Min-Delta fehlt" },
            new { kind = "+ HVN", usable = z.GetProperty("orderflow1m").GetInt32(), note = "nur „erfüllt“ oder „nicht auswertbar“ – 2 530 1m-Kerzen Historie fehlen" },
            new { kind = "+ Heavy Absorption", usable = z.GetProperty("orderflow1m").GetInt32(), note = "ab der 100. 1m-Kerze der Session" },
            new { kind = "4RxV-Einstieg (Tick)", usable = z.GetProperty("echter4RxV").GetInt32(), note = "keine echte Tradefolge in den 448; einziger Tick-Mitschnitt: London 03.12." },
        }
    });
});
// Monte Carlo auf gespeicherten Trades: GET = vorhandenes Ergebnis (204 = noch nicht berechnet), POST = berechnen und speichern.
var robust = app.MapGroup("/api/backtest/robustness").RequireCors(ReactCors);
robust.MapGet("/montecarlo", (string kind, string runId, string? config, string? session, string? period,
    TradingBot.DevDashboard.Services.Research.RobustnessService r) =>
    r.Cached(new(kind, runId, config, session, period)) is { } m ? Results.Ok(m) : Results.NoContent());
robust.MapPost("/montecarlo", (string kind, string runId, string? config, string? session, string? period,
    TradingBot.DevDashboard.Services.Research.RobustnessService r, CancellationToken ct) =>
{
    var (res, reason) = r.Compute(new(kind, runId, config, session, period), ct);
    return res is not null ? Results.Ok(res) : Results.BadRequest(new { error = reason });
});
var bk = app.MapGroup("/api/backtesting").RequireCors(ReactCors);
bk.MapGet("/strategies", (BacktestApiService s) => Results.Ok(s.GetStrategies()));
bk.MapPost("/preview", async (TradingBot.DevDashboard.Services.Quant.Report.BacktestingStartRequest body,
    TradingBot.DevDashboard.Services.Quant.Report.BacktestingService s, CancellationToken ct) =>
{
    var res = await s.PreviewAsync(body, ct);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});
bk.MapPost("/start", async (TradingBot.DevDashboard.Services.Quant.Report.BacktestingStartRequest body,
    TradingBot.DevDashboard.Services.Quant.Report.BacktestingService s, CancellationToken ct) =>
{
    var res = await s.StartAsync(body, ct);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});
bk.MapGet("/reports", async (TradingBot.DevDashboard.Services.Quant.Report.BacktestingService s, CancellationToken ct) =>
    Results.Ok(await s.ListAsync(ct)));
bk.MapGet("/reports/{id}", async (string id, ResearchOrchestrator orch, CancellationToken ct) =>
{
    var res = await orch.GetAsync(id, ct);
    return res.Ok ? Results.Ok(res) : Results.NotFound(res);
});
bk.MapPost("/reports/{id}/cancel", (string id, ResearchOrchestrator orch) => Results.Ok(new { cancelled = orch.Cancel(id) }));
bk.MapPost("/compare", async (CompareRequestDto body, TradingBot.DevDashboard.Services.Quant.Report.BacktestingService s, CancellationToken ct) =>
{
    var res = await s.CompareAsync(body.RunIds ?? Array.Empty<string>(), ct);
    return res.Ok ? Results.Ok(res) : Results.BadRequest(res);
});

// PROJECT ALPHA – Research Lab: nur GET, nur lesen. Fehlender Forschungsordner → leere Antwort mit deutschem Hinweis (kein 500).
var alpha = app.MapGroup("/api/alpha").RequireCors(ReactCors);
static IResult AlphaSafe(Func<object> f)
{
    try { return Results.Ok(f()); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
    { return Results.Json(new { error = $"Research Lab: Daten nicht lesbar ({ex.Message})." }, statusCode: StatusCodes.Status503ServiceUnavailable); }
}
alpha.MapGet("/overview", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.Overview));
alpha.MapGet("/studies", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.Studies));
alpha.MapGet("/studies/{id}", (string id, TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(() => s.Study(id)));
alpha.MapGet("/control", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.Control));
alpha.MapGet("/experiments", (string? study, string? family, string? direction, string? sessions, int? contracts, int? slip, string? lucid, int? minTrades,
    string? q, string? sort, bool? desc, int? page, int? pageSize, TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) =>
    AlphaSafe(() => s.Experiments(new(study, family, direction, sessions, contracts, slip, lucid, minTrades, q, sort, desc ?? true, page ?? 1, pageSize ?? 50))));
alpha.MapGet("/experiments/{hash}", (string hash, TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) =>
    s.Experiment(hash) is { } json ? Results.Text(json, "application/json; charset=utf-8")
        : Results.NotFound(new { error = $"Versuch {hash} nicht gefunden oder ohne vollständiges Ergebnis (Trades) in der Registry." }));
alpha.MapGet("/papers", (string? q, string? topic, string? status, string? category, bool? assessed, int? yearFrom, int? yearTo, string? sort, int? page, int? pageSize,
    TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) =>
    AlphaSafe(() => s.PaperSearch(new(q, topic, status, category, assessed, yearFrom, yearTo, sort, page ?? 1, pageSize ?? 50))));
alpha.MapGet("/papers/assessment", (string id, TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(() => s.Assessment(id)));
alpha.MapGet("/mechanisms", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.Mechanisms));
alpha.MapGet("/strategies", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.Strategies));
alpha.MapGet("/propfirms", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.PropFirms));
alpha.MapGet("/spec-schema", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.SpecSchema));
alpha.MapGet("/data-quality", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.DataQuality));
alpha.MapGet("/forward", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.Forward));
alpha.MapGet("/pair", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.Pair));
alpha.MapGet("/pair/starts", (string? variant, int? slip, string? stress, int? horizon, string? status, TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) =>
    AlphaSafe(() => s.PairStarts(variant, slip, stress, horizon, status)));
alpha.MapGet("/pair/account", (string? variant, int? slip, string? start, TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) =>
    AlphaSafe(() => s.PairAccount(variant, slip, start)));
// PROJECT ALPHA III (nur lesen): Ergebnisse, Entscheidungen je Variante, 1m-Session mit Delta für das Trade-Replay.
alpha.MapGet("/alpha3", (TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(s.Alpha3));
alpha.MapGet("/alpha3/trades", (string? variant, int? slip, TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(() => s.Alpha3Trades(variant, slip)));
alpha.MapGet("/alpha3/session", (string? day, string? session, TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(() => s.Alpha3Session(day, session)));
// PROJECT ALPHA IV (nur lesen): Command Center, Leaderboard, Graveyard, Geld, Paper-Bibliothek aus <AlphaHome>/alpha4/dashboard.
alpha.MapGet("/alpha4/papers", (string? q, bool? reviewed, string? family, int? minAccess, int? yearFrom, string? sort, int? page, int? pageSize,
    TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) =>
    AlphaSafe(() => s.Alpha4Papers(new(q, reviewed, family, minAccess, yearFrom, sort, page ?? 1, pageSize ?? 50))));
alpha.MapGet("/alpha4/{section}", (string section, TradingBot.DevDashboard.Services.Alpha.AlphaLabService s) => AlphaSafe(() => s.Alpha4(section)));

// Paper-Research-Einträge (Quelle, Hypothese, Regeln, dokumentierte Abweichungen).
quant.MapGet("/papers", async (QuantApiService s, CancellationToken ct) => Results.Ok(await s.ListPapersAsync(ct)));
quant.MapPost("/papers", async (PaperResearchEntry entry, QuantApiService s, CancellationToken ct) =>
{
    try { return Results.Ok(await s.SavePaperAsync(entry, ct)); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

// ---------------- COMMAND CENTER (read-only, keine Order-Endpunkte) ----------------
if (ccEnabled)
{
    // Shadow vor dem ersten Kerzenschluss abonnieren (sonst verpasst er den Tagesbeginn)
    app.Services.GetRequiredService<TradingBot.DevDashboard.Services.CommandCenter.PulseGuardShadow>();
    var cc = app.MapGroup("/api/cc");
    cc.MapGet("/overview", (TradingBot.DevDashboard.Services.CommandCenter.CommandCenterService s) => Results.Ok(s.Overview(DateTimeOffset.UtcNow)));
    cc.MapGet("/strategies", (TradingBot.DevDashboard.Services.CommandCenter.CommandCenterService s) => Results.Ok(s.Strategies(DateTimeOffset.UtcNow)));
    cc.MapGet("/strategies/{id}", (string id, TradingBot.DevDashboard.Services.CommandCenter.CommandCenterService s) =>
        s.Detail(id, DateTimeOffset.UtcNow) is { } d ? Results.Ok(d) : Results.NotFound(new { error = $"Strategie {id} unbekannt" }));
    cc.MapGet("/feed", (string? since, string? strategy, TradingBot.DevDashboard.Services.CommandCenter.CommandCenterService s) => Results.Ok(s.Feed(DateTimeOffset.UtcNow, since, strategy)));
    cc.MapGet("/market", (int? ticks, TradingBot.DevDashboard.Services.CommandCenter.MarketHub h) => Results.Ok(h.Snapshot(Math.Clamp(ticks ?? 20000, 0, TradingBot.DevDashboard.Services.CommandCenter.MarketHub.RingCapacity))));
    cc.MapGet("/market/stats", (TradingBot.DevDashboard.Services.CommandCenter.MarketHub h) =>
    {
        var st = h.Get(DateTimeOffset.UtcNow);
        return Results.Ok(new { st.Contract, st.Day, st.Seq, st.Bars, st.Duplicates, st.Late, st.BadLines, st.Files, st.LastTickUtc, st.TicksPerSecond, st.Last, st.Error, st.Backfilling,
            gaps = st.Gaps.Select(g => new { fromUtc = g.From, toUtc = g.To, seconds = (g.To - g.From).TotalSeconds }) });
    });
    cc.MapGet("/recorder", (TradingBot.DevDashboard.Services.CommandCenter.RecorderWatchdog w) => Results.Ok(w.Current(DateTimeOffset.UtcNow)));
    cc.MapGet("/compare", (string? from, string? to, TradingBot.DevDashboard.Services.CommandCenter.CommandCenterService s) => Results.Ok(s.Compare(DateTimeOffset.UtcNow, from, to)));
    cc.MapGet("/stream", (HttpContext ctx, int? ticks, TradingBot.DevDashboard.Services.CommandCenter.MarketHub h) => h.Stream(ctx, Math.Clamp(ticks ?? 5000, 0, 50000)));
}

app.Run();

// Einheitliche Fehlerabbildung für Rithmic-Marktdaten-Calls.
static async Task<IResult> RithmicCall<T>(Func<Task<T>> call)
{
    try
    {
        return Results.Ok(await call());
    }
    catch (InvalidOperationException ex)
    {
        return Results.Json(new { success = false, message = ex.Message }, statusCode: StatusCodes.Status409Conflict);
    }
    catch (TradingBot.Infrastructure.MarketData.Rithmic.Protocol.RithmicProtocolException ex)
    {
        return Results.Json(new { success = false, message = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
    }
}

/// <summary>Auswahl gespeicherter Berichte für den Vergleich (keine Neuberechnung).</summary>
internal sealed record CompareRequestDto(IReadOnlyList<string>? RunIds);

/// <summary>Abgleichpunkt im Indikatorvergleich; OriginalReading = von Hand aus dem ATAS-Chart abgelesener Wert (optional).</summary>
record LiveCheckpointRequest(string? Label, string? OriginalReading);

public sealed record ParityRunRequest(string? CaptureId, IReadOnlyList<string>? Checkpoints, string? CutAtUtc);

/// <summary>Paper starten: Variante „basis“ oder „filter“ (Basis + HVN + Heavy Absorption).</summary>
public sealed record PaperStartBody(string? Variant);
