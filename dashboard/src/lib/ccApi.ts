// Command Center – API-Vertrag (Backend: src/TradingBot.DevDashboard/Services/CommandCenter, Doku: docs/STRATEGY_TELEMETRY.md).
// Read-only. Keine Order-Endpunkte. Jede Zahl trägt ihre Quelle; Sim-Fills, Shadow und Backtest werden nie zusammengerechnet.
import { apiUrl } from "./apiBase";

/** Telemetrie gilt als veraltet, wenn älter als dieser Wert (Sekunden). Dashboard zeigt dann ausdrücklich „veraltet“. */
export const STALE_AFTER_SECONDS = 10;

export type Health = "ok" | "warn" | "error" | "unknown" | "off";

export interface InfraItem {
  id: "atas" | "bridge" | "recorder" | "backend" | "simulator" | "contract" | "session" | "disk" | string;
  label: string;
  state: Health;
  value: string;
  detail?: string | null;
  ageSeconds?: number | null;
  source: string;
}

export type StrategyStatus =
  | "OFFLINE" | "INITIALIZING" | "WARMING_UP" | "OBSERVING" | "SHADOW" | "ARMED"
  | "WAITING_FOR_SETUP" | "SETUP_DETECTED" | "WAITING_FOR_CONFIRMATION" | "ENTRY_READY"
  | "ORDER_PENDING" | "PARTIALLY_FILLED" | "IN_POSITION" | "MANAGING_POSITION" | "COOLDOWN"
  | "DAILY_TARGET_REACHED" | "DAILY_LOSS_LIMIT_REACHED" | "DATA_STALE" | "RISK_BLOCKED"
  | "ACCOUNT_LOCKED" | "ERROR" | "SESSION_CLOSED" | "RESEARCH_ONLY";

/** Technische Schichten – strikt getrennt. state "unknown" wenn die Quelle veraltet ist. */
export type LayerId =
  | "atas.process" | "installed" | "loaded" | "started" | "data.fresh" | "sim.confirmed"
  | "armed" | "risk.allows" | "session.allows" | "signal" | "order.sent" | "order.ack" | "fill";
export interface Layer {
  id: LayerId;
  label: string;
  state: "yes" | "no" | "unknown" | "n/a";
  detail?: string | null;
  source: string;
  ageSeconds?: number | null;
}

export type ConditionState = "PASSED" | "FAILED" | "WAITING" | "UNKNOWN" | "NOT_APPLICABLE" | "EXPIRED" | "BLOCKED";
export interface Condition {
  id: string;
  name: string;
  state: ConditionState;
  actual?: string | null;
  expected?: string | null;
  op?: string | null;
  unit?: string | null;
  timeUtc?: string | null;
  source: string;
  reason?: string | null;
  next?: string | null;
  required: boolean;
  price?: number | null;
}

export type LevelKind = "poc" | "zone" | "trigger" | "entry" | "stop" | "target" | "range" | "vwap" | "level" | "exit" | "invalidation";
export interface ChartLevel {
  id: string;
  label: string;
  kind: LevelKind;
  /** decision = entscheidungsrelevant (Standard sichtbar), analysis = optional, history = vergangene Information */
  category: "decision" | "analysis" | "history";
  price?: number | null;
  upper?: number | null;
  lower?: number | null;
  fromUtc?: string | null;
  toUtc?: string | null;
  strategyId: string;
}

export type DecisionKind = "session" | "profile" | "setup" | "signal" | "risk" | "order" | "fill" | "exit" | "block" | "system";
export interface Decision {
  timeUtc: string;
  /** Marktzeit (Kerzenschluss/Trade), falls bekannt – Sprungziel im Chart */
  marketTimeUtc?: string | null;
  strategyId: string;
  kind: DecisionKind;
  text: string;
  side?: "Long" | "Short" | null;
  price?: number | null;
  /** Gleiche Meldung zusammengefasst */
  count?: number;
  source: "atas-sim" | "atas-observe" | "shadow" | "journal";
  ref?: string | null;
}

export interface PositionView {
  side: "Long" | "Short";
  qty: number;
  avg: number;
  stop: number;
  target: number;
  last?: number | null;
  unrealized?: number | null;
  currentR?: number | null;
  /** Schutzorder-Zustände getrennt: geplant ≠ bestätigt */
  stopOrder: "geplant" | "gesendet" | "bestätigt" | "abgelehnt" | "-";
  targetOrder: "geplant" | "gesendet" | "bestätigt" | "abgelehnt" | "-";
  oco?: string | null;
  source: "atas-sim" | "shadow";
}

export interface RiskView {
  source: string;
  dayTarget?: number | null;
  dayLossLimit?: number | null;
  riskPerTrade?: number | null;
  maxQty?: number | null;
  realized?: number | null;
  unrealized?: number | null;
  lossBudgetLeft?: number | null;
  tradesToday?: number | null;
  tradesLeft?: number | null;
  londonLeft?: number | null;
  plannedRisk?: number | null;
  actualRiskAfterFill?: number | null;
  stopTicks?: number | null;
  cooldownUntilUtc?: string | null;
  nextAllowedUtc?: string | null;
  locked?: string | null;
  notes: string[];
}

export interface TradeRow {
  id: string;
  strategyId: string;
  source: "atas-sim" | "shadow" | "backtest";
  day: string;
  session?: string | null;
  side: "Long" | "Short";
  qty: number;
  signalUtc?: string | null;
  entryUtc?: string | null;
  exitUtc?: string | null;
  signalPrice?: number | null;
  expectedFill?: number | null;
  entry?: number | null;
  exit?: number | null;
  stop?: number | null;
  target?: number | null;
  fees?: number | null;
  gross?: number | null;
  net?: number | null;
  r?: number | null;
  mae?: number | null;
  mfe?: number | null;
  exitReason?: string | null;
  setup?: string | null;
  /** Link zum Replay (Tickdaten oder Minuten – siehe dataKind) */
  replayUrl?: string | null;
  dataKind?: "ticks" | "m1" | null;
}

export interface StrategySummary {
  id: string;
  name: string;
  version: string;
  instrument: string;
  /** atas-sim = darf (nach Freigabe in ATAS) Sim-Orders senden; shadow = rechnet nur; research = deaktivierter Kandidat */
  mode: "atas-sim" | "shadow" | "research";
  origin: string;
  status: StrategyStatus;
  statusText: string;
  /** true = letzte Meldung älter als STALE_AFTER_SECONDS → nie als aktiv/orderfähig darstellen */
  stale: boolean;
  telemetryAgeSeconds: number | null;
  /** Darf JETZT Orders senden (scharf + alle Sperren frei + Lock). Nur atas-sim kann true sein. */
  orderCapable: boolean;
  layers: Layer[];
  lastDecision?: Decision | null;
  position?: PositionView | null;
  dayPnl?: number | null;
  dayPnlSource?: string | null;
  tradesToday?: number | null;
  conditionsSummary?: { passed: number; total: number } | null;
  detailUrl: string;
}

export interface PnlBlock {
  source: "atas-sim" | "shadow" | "backtest";
  strategyId: string;
  label: string;
  realized: number | null;
  unrealized: number | null;
  trades: number;
  winners: number;
  losers: number;
  dayTarget?: number | null;
  lossLimit?: number | null;
  lossBudgetLeft?: number | null;
  maxDrawdown?: number | null;
  openPositions: number;
  openOrders: number;
  asOfUtc: string;
}

export interface SessionInfo {
  name: string;
  phase: "geplant" | "läuft" | "Close-out" | "beendet" | "Pause";
  startUtc?: string | null;
  endUtc?: string | null;
  closeOutUtc?: string | null;
  next?: { name: string; startUtc: string } | null;
}

export interface CcOverview {
  generatedUtc: string;
  infra: InfraItem[];
  session: SessionInfo;
  contract: { code: string | null; source: string };
  market: { last?: number | null; lastTickUtc?: string | null; tickAgeMs?: number | null; ticksPerSecond?: number | null; source: string };
  bots: { total: number; started: number; armed: number; orderCapable: number };
  pnl: PnlBlock[];
  strategies: StrategySummary[];
}

export interface StrategyLogic {
  summary: string;
  pois: string[];
  long: string;
  short: string;
  invalid: string[];
  sizing: string;
  stop: string;
  exit: string;
  limits: string[];
  notes: string[];
}

export interface StrategyDetail extends StrategySummary {
  logic: StrategyLogic;
  conditions: Condition[];
  levels: ChartLevel[];
  risk: RiskView | null;
  decisions: Decision[];
  trades: TradeRow[];
  config: Record<string, unknown>;
  diagnostics: { label: string; value: string; state?: Health }[];
  nextStep?: string | null;
  whyNoEntry?: string | null;
}

/** M1-Kerze aus der gemeinsamen Marktdatenquelle. t = Öffnungszeit (Unix-Sekunden). fp = [Preis, Verkäufer, Käufer]. */
export interface Bar { t: number; o: number; h: number; l: number; c: number; v: number; d: number | null; fp?: [number, number, number][] }
/** Einzeltrade: [Zeit ms, Preis, Menge, Aggressor B/S/U] */
export type Tick = [number, number, number, "B" | "S" | "U"];

export interface MarketSnapshot {
  contract: string | null;
  day: string | null;
  seq: number;
  bars: Bar[];
  forming: Bar | null;
  ticks: Tick[];
  source: string;
  gaps: { fromUtc: string; toUtc: string; seconds: number }[];
  error?: string | null;
}

/** Vergleich: je Strategie eigene Trades und beobachtete Tage. Kennzahlen rechnet das Dashboard (src/lib/cc/metrics.ts). */
export interface CompareStrategy {
  id: string;
  name: string;
  /** Herkunft der Trades – nie mit anderen Quellen zusammenrechnen */
  source: "atas-sim" | "shadow" | "backtest";
  dataKind: "ticks" | "m1" | string;
  /** Hinweis zur Stichprobe (z. B. „Backtest 2024–2026, Minutendaten“) */
  note: string;
  /** Tage, an denen die Strategie beobachtet wurde (auch ohne Trade) – Grundlage für „gleiche Tage“ */
  days: string[];
  trades: TradeRow[];
}
export interface CompareResponse {
  generatedUtc?: string;
  strategies: CompareStrategy[];
}

/** Recorder-Watchdog (/api/cc/recorder): sechs Stufen mit eigenem Nachweis. Ein steigender Zähler allein ist nie „ok“. */
export type WatchState = "ok" | "warn" | "error" | "unknown" | "idle";
export interface WatchLevel { n: number; id: "received" | "processed" | "on-disk" | "readable" | "growing" | "dashboard" | string; label: string; state: WatchState; value: string; evidence: string; source: string }
export interface WatchSample { t: string; written: number | null; fileBytes: number | null; file: string | null; lastTickInFile: string | null; hubSeq: number }
export interface RecorderWatch {
  generatedUtc: string;
  overall: WatchState;
  headline: string;
  recorderVersion: string | null;
  contract: string | null;
  liveFile: string | null;
  liveFilePath: string | null;
  levels: WatchLevel[];
  history: WatchSample[];
  rules: string[];
  backfill?: RecorderBackfill | null;
  days?: RecorderDay[] | null;
}

export interface RecorderBackfill {
  planned?: number | null;
  pending?: number | null;
  histTicks?: number | null;
  liveGaps?: number | null;
  lastLiveGap?: string | null;
  historyTradingDays?: number | null;
  liveGapSeconds?: number | null;
}

export interface RecorderDay {
  day: string;
  status: string;
  count: number;
  gaps: number;
  gapMinutes: number;
  london?: number | null;
  newYork?: number | null;
  openParts: number;
  lastUtc?: string | null;
}

async function get<T>(path: string): Promise<T> {
  const r = await fetch(apiUrl(path), { cache: "no-store" });
  if (!r.ok) throw new Error(`${r.status} ${path}`);
  return (await r.json()) as T;
}

export const ccApi = {
  overview: () => get<CcOverview>("/api/cc/overview"),
  strategies: () => get<StrategySummary[]>("/api/cc/strategies"),
  strategy: (id: string) => get<StrategyDetail>(`/api/cc/strategies/${encodeURIComponent(id)}`),
  feed: (since?: string, strategy?: string) =>
    get<Decision[]>(`/api/cc/feed?${new URLSearchParams({ ...(since ? { since } : {}), ...(strategy ? { strategy } : {}) })}`),
  market: (ticks = 20000) => get<MarketSnapshot>(`/api/cc/market?ticks=${ticks}`),
  /** Vergleich (Ergänzung): Trades je Strategie im Zeitraum [from, to] (YYYY-MM-DD, beide optional). */
  compare: (from?: string, to?: string) =>
    get<CompareResponse>(`/api/cc/compare?${new URLSearchParams({ ...(from ? { from } : {}), ...(to ? { to } : {}) })}`),
  /** Recorder-Watchdog (6 Stufen) */
  recorder: () => get<RecorderWatch>("/api/cc/recorder"),
  /** Server-Sent Events: "snapshot" (MarketSnapshot), "ticks" ({seq, ticks}), "bar" (Bar, geschlossen), "resync" ({}) */
  streamUrl: () => apiUrl("/api/cc/stream"),
};

/** true, wenn eine Telemetrie-Altersangabe als veraltet gilt (null = unbekannt = veraltet). */
export function isStale(ageSeconds: number | null | undefined): boolean {
  return ageSeconds == null || ageSeconds > STALE_AFTER_SECONDS;
}
