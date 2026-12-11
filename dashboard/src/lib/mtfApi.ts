// Client des Multi-Timeframe-Laufs (5m / 1m / rangeXV) – /api/backtest/mtf. Plus reine Hilfen für den Trade-Rewind
// (sichtbarer Zustand zu einer Ereignisposition: nichts, was erst danach bekannt wurde).
import { apiUrl } from "./apiBase.ts";

export interface MtfRunRequest {
  dataset: "synthetic" | "recording" | "synthetic-setup" | "atas-capture" | "tick-sessions" | "paper"; seed: number; minutes: number; day: string | null; sessions: "London" | "NewYork" | "both";
  strategy: string; oneMinuteDeltaMin: number; rangePeriod: number; demoWithGenerated: boolean; initialBalance: number; closeOutMinutes: number;
  /** synthetic-setup: long-ziel | short-stop | filter-vergleich */
  scenario?: string | null;
  /** atas-capture: Mitschnitt, Marktquelle (Rohtrades), Start-C-Quelle, Scales */
  captureId?: string | null; captureMarketSource?: number | null; startCRefSource?: number | null; rangeScale?: number | null; m1Scale?: number | null; m5Scale?: number | null;
  /** tick-sessions: letzter Handelstag des Zeitraums [day, toDay]; Slippage je Fill in Ticks (leer = Gebührenprofil). */
  toDay?: string | null; slippageTicks?: number | null;
}
/** Eine London-/NY-Session der ATAS-Mitschnitte und ob sie echte Tick-Reihenfolge hat (Server-Inventar). */
export interface TickSession {
  id: string; day: string; key: string; label: string; startUtc: string; endUtc: string; closeOutUtc: string; captureId: string; sourceFile: string;
  status: string; use: string; evidence: string; sessionTrades: number; coverageFromUtc: string | null; coverageToUtc: string | null; warmupMinutes: number; duplicateOf: string | null;
}
export interface TickSessionInventory { createdUtc: string; rule: string; sessions: TickSession[]; notes: string[]; }
export interface MtfSegmentInfo { id: string; session: string; day: string; windowStartUtc: string; windowEndUtc: string; recordingId: string | null; provenance: string; streams: Record<string, string>; drops: number | null; conflict: string | null; events: number;
  /** „Generierte Replay-Ticks“ | „Echte Einzeltrades belegt“ | „Herkunft unbekannt“ (Inventar bzw. Live-Erkennung) */
  origin?: string; originEvidence?: string; }
/** Ab wann eine Session verlässlich auswertbar war (je Datensegment). */
export interface SegmentReadiness {
  session: string; segmentStart: string; rangeScale: number; firstEvent: number | null; firstTick: string | null; rangeSettledEvent: number | null; rangeSettledAt: string | null;
  firstCompleteRangeClose: string | null; firstCompleteM1Close: string | null; firstCompleteM5Close: string | null; firstReadyEvent: number | null; firstReadyAt: string | null;
  blockedSignals: number; firstBlockReason: string | null; events: number; lastTick: string | null;
}
export interface MtfDataCheck {
  dataset: string; label: string; segments: MtfSegmentInfo[]; statements: { category: string; text: string }[];
  requirements: { need: string; availability: string; status: string; text: string }[]; runnable: boolean; requiresDemoFlag: boolean; blockers: string[]; rangeSemantics: string;
}
export interface RuleCheck { rule: string; role: string; view: string; barStatus: string; actual: string; expected: string; result: string; }
export interface BarSnap { view: string; index: number; start: string; open: number; high: number; low: number; close: number; volume: number; buyVolume: number; sellVolume: number; trades: number; status: string; closedAtEvent: number | null; delta?: number; }
export interface DecisionTrace {
  id: number; kind: string; eventIndex: number; marketTime: string; price: number; session: string; direction: string | null; signalId: string | null;
  strategy: string; strategyVersion: string; parameters: Record<string, string>;
  m5Open: BarSnap | null; m5Closed: BarSnap | null; m1Open: BarSnap | null; m1Closed: BarSnap | null; r4Open: BarSnap | null; r4Closed: BarSnap | null;
  context: { sessionVwap: number | null; vwapBasis: string; cvd: number; cvdAnchor: string; volumeProfile: Profile; tpoProfile: Profile; tpoClock: string; sessionHigh: number | null; sessionLow: number | null;
    lastSwingHigh: Swing | null; lastSwingLow: Swing | null; structureBreak: string | null; absorption: { side: string; priceLow: number; priceHigh: number; aggressiveVolume: number; progressTicks: number; definition: string } | null };
  checks: RuleCheck[]; summary: string; contextUsed: string[]; position: string;
}
export interface Profile { poc: number | null; vah: number | null; val: number | null; total: number; levels: number; }
export interface Swing { kind: string; price: number; extremeBarIndex: number; extremeBarStart: string; confirmedAtEvent: number; confirmedAt: string; }
export interface MtfTradeEvent { kind: string; eventIndex: number; timeUtc: string; price: number | null; text: string; }
export interface MtfTrade {
  index: number; session: string; side: string; qty: number; entryTimeUtc: string; entryPrice: number; exitTimeUtc: string; exitPrice: number; grossPnL: number; fees: number; netPnL: number;
  balanceAfter: number; entryTraceId: number | null; exitTraceId: number | null; signalEvent: number | null; entryFillEvent: number | null; exitSignalEvent: number | null; exitFillEvent: number | null;
  events: MtfTradeEvent[]; explanation: string; entrySignalId: string | null; entryOrderId: string | null; entryFillId: string | null; exitOrderId: string | null; exitFillId: string | null;
}
export interface MtfRunResult {
  runId: string; createdUtc: string; status: string; error: string | null; request: MtfRunRequest; dataCheck: MtfDataCheck | null; isDemonstration: boolean; runKind: string;
  strategy: string; strategyVersion: string; parameters: Record<string, string>; symbol: string; tickSize: number; pointValue: number; feePerSide: number; slippageTicks: number;
  rangeSemantics: string; processingOrder: string; events: number; trades: MtfTrade[]; traces: DecisionTrace[]; transitions: { eventIndex: number; marketTime: string; from: string; to: string; avgPrice: number; tickPrice: number }[];
  startBalance: number; endBalance: number; netPnL: number; grossPnL: number; fees: number; maxDrawdown: number; finalPosition: string; openValuation: number; fingerprint: string; elapsedSeconds: number; notes: string[];
  readiness?: SegmentReadiness[]; blockedSignals?: number; contextScales?: Record<string, number>;
  /** Nur beim Setup-Beobachter: gespeicherte Entscheidungen der Regel (das Dashboard rechnet nichts nach). */
  setup?: MtfSetupReport | null;
  /** Nur bei „POI-Pullback V1“ (echte Ticks). */
  poiPullback?: PpReport | null;
}
// ---------------------------------------------------------------- POI-Pullback V1 (gespeicherte Kandidaten; das Dashboard rechnet nichts nach)
export interface PpStep { kind: string; time: string; event: number | null; text: string; price: number | null }
export interface PpCounter { no: number; barIndex: number; start: string; end: string; rawHigh: number; rawLow: number; delta: number; event: number | null }
export interface PpAbsorption { barStart: string; knownAt: string; knownEvent: number | null; side: string; price: number; volume: number; threshold: number; rowTop: number }
export interface PpCase {
  id: number; session: string; direction: string; situation: string; zoneIds: string[]; zoneLabels: string[]; zoneLower: number; zoneUpper: number;
  contactBarStart: string; contactKnownAt: string; contactEvent: number | null; status: string; phase: string; extreme: number; impulseAt: string | null;
  counters: PpCounter[]; triggerLine: number | null; lastCounterHigh: number | null; breakTime: string | null; breakEvent: number | null; breakPrice: number | null;
  deltaAtBreak: number | null; deltaRef: number | null; deltaRequired: number | null; lastCounterDelta: number | null; deltaResult: string; absorptionResult: string;
  absorption: PpAbsorption | null; divergence: boolean | null; divergenceText: string; baseSignal: boolean; fullSignal: boolean; fullEvaluable: boolean; stop: number | null;
  endReason: string | null; endTime: string | null; endEvent: number | null; sentence: string; steps: PpStep[]; boxLow: number; boxHigh: number; long: boolean;
  trade?: SetupTradeRecord | null;
}
export interface PpShadowCost { caseId: number; direction: string; status: string; reason: string | null; entryTimeUtc: string | null; entryRaw: number | null; entryFill: number | null; stop: number;
  stopTicks: number | null; target: number | null; exitKind: string | null; exitTimeUtc: string | null; exitRaw: number | null; exitFill: number | null; grossPnL: number | null; fees: number | null;
  netPnL: number | null; netPnLSlip2: number | null; fullSignal: boolean; fullEvaluable: boolean }
export interface PpFunnelRow { step: string; count: number; note: string }
export interface PpCompareRow { model: string; trades: number; wins: number; losses: number; netPnL: number; avgPerTrade: number; maxDrawdown: number; netPnLSlip2: number }
export interface PpReport { rule: string; version: string; variant: string; testModel: string; haSource: string; cases: PpCase[]; shadows: PpShadowCost[]; funnel: PpFunnelRow[];
  comparison: PpCompareRow[]; droppedWinners: string[]; droppedLosers: string[]; missing: string[]; fingerprint: string }
/** Ein gespeicherter Schritt eines Setup-Kandidaten – bekannt ab `event`. */
export interface SetupStep { kind: string; event: number; time: string; text: string; level: number | null; rawPrice: number | null; displayedPrice: number | null; view: string | null; bar: number | null; }
export interface SetupCandidate {
  id: number; direction: "Long" | "Short"; session: string; status: string; level: number; levelBar5: number; levelBarStart: string; levelKnownAtEvent: number;
  breakEvent: number; breakTime: string; breakRawPrice: number; breakDisplayed5m: number; confirmBar1: number; confirmBar1Start: string;
  confirmEvent: number | null; confirmTime: string | null; confirm1mExtreme: number | null; confirm1mClose: number | null;
  triggerBarIndex: number | null; triggerBarFirstEvent: number | null; triggerBarClosedEvent: number | null; triggerBarClosedTime: string | null; triggerBarDelta: number | null; triggerLevel: number | null;
  triggerEvent: number | null; triggerTime: string | null; triggerRawPrice: number | null; triggerDisplayed: number | null;
  endReason: string | null; endEvent: number | null; endTime: string | null; steps: SetupStep[]; anchorEvent: number; anchorTime: string;
  confirmRawLow?: number | null; confirmRawHigh?: number | null;
  /** Nur Filtervariante. */
  filter?: SetupFilterVerdict | null;
  /** Nur Backtest. */
  trade?: SetupTradeRecord | null;
}
export interface SetupZone { low: number; high: number; profileStart: string; profileEnd: string; profileOpen: boolean; containsPoc: boolean; }
export interface SetupHvnCheck { result: string; source: string; text: string; event: number; time: string; rawPrice: number; priceLevel: number; zone: SetupZone | null; activeZones: SetupZone[]; historyBars: number;
  rowSize?: number; instrumentTick?: number; rowRawLow?: number; rowRawHigh?: number; zoneRawLow?: number | null; zoneRawHigh?: number | null;
  lastIncludedRawTop?: number | null; firstRawAbove?: number | null; firstRawBelow?: number | null; rule?: string;
  chartHistoryStart?: string | null; chartConnected?: string | null; footprintStart?: string | null; historyCovered?: boolean | null; coverage?: string; }
export interface SetupHaCheck { result: string; source: string; text: string; wick: string; firstSeenEvent: number | null; firstSeenTime: string | null; price: number | null; value: number | null;
  threshold: number | null; presentAtClose: boolean | null; priceAtClose: number | null; valueAtClose: number | null; closeEvent: number | null; historyBars: number; }
export interface SetupFilterVerdict { result: string; text: string; decidedAtEvent: number | null; decidedAt: string | null; hvn: SetupHvnCheck | null; ha: SetupHaCheck | null; }
export interface SetupTradeRecord {
  status: string; reason: string | null; signalEvent: number; signalTime: string; signalRawPrice: number; stop: number | null; stopBasis: string;
  entryEvent: number | null; entryTime: string | null; entryPrice: number | null; r: number | null; target: number | null;
  exitKind: string | null; exitTriggerEvent: number | null; exitTriggerTime: string | null; exitTriggerRawPrice: number | null; exitEvent: number | null; exitTime: string | null; exitPrice: number | null;
  tradeIndex: number | null; grossPnL: number | null; fees: number | null; netPnL: number | null;
}
export interface SetupLevel { bar5: number; start: string; low: number; high: number; knownAtEvent: number; knownAt: string; longBreakEvent: number | null; shortBreakEvent: number | null;
  lowestRawUntilNext: number | null; highestRawUntilNext: number | null; validUntilEvent: number | null; validUntil: string | null; outcome: string | null; }
export interface MtfSetupReport { rule: string; version: string; candidates: SetupCandidate[]; levels: SetupLevel[]; notes: SetupStep[]; startC: string | null; fingerprint: string;
  variant: string; testModel: string | null; counts: { label: string; count: number; note: string | null }[];
  handCalc: { case: string; field: string; expected: string; engine: string; equal: boolean }[]; handCalcText: string | null; expectedVerdicts: string[];
  windowFrom?: string | null; windowTo?: string | null; }
export interface StartCBar { source: string; atasBar: number | null; start: string; startTrade: number | null; open: number; high: number; low: number; close: number; volume: number; delta: number; trades: number | null; footprint: { p: number; b: number; a: number }[]; }
export interface StartCTick { trade: number; marketTime: string; receivedUtc: string | null; rawPrice: number; price: number; volume: number; side: string; usableByStrategy: boolean; bot: StartCBar; botClosed: StartCBar | null; atas: StartCBar | null; atasKind: string | null; differences: string[]; }
export interface StartCHandover {
  resolved: boolean; resolution: string; snapshotBar: number; snapshotSeq: number; atasBarStart: string; atasMarketTime: string; snapshotReceivedUtc: string | null;
  prevBar: number; prevOpen: number; prevClose: number; prevDirection: number; prevReceivedUtc: string | null; barStartTrade: number | null; cutAfterTrade: number | null;
  firstBotTrade: number | null; groupCompleteAtTrade: number | null; usableFromTrade: number | null; usableFromReceivedUtc: string | null; bufferedTrades: number;
  cutsMatching: number; tradesAtCutTimestamp: number; includedOfCutTimestamp: number; seed: StartCBar | null;
}
export interface StartCReport {
  captureId: string; rawSource: number; refSource: number; scale: number; grid: number; checks: string[]; blocked: boolean; handover: StartCHandover | null; skipped: string[];
  ticks: StartCTick[]; momentHandover: number | null; momentMiddle: number | null; momentNextOpen: number | null; atasCompared: number; atasEqual: number;
  firstDeviation: string | null; prefixCheck: string | null; notes: string[]; origin: string; originEvidence: string;
}
export interface MtfRunIndexEntry { runId: string; createdUtc: string; status: string; runKind: string; strategy: string; trades: number; netPnL: number; isDemonstration: boolean; dataset: string | null; }
export interface MtfReplayWindow {
  runId: string; trade: number; fromUtc: string; toUtc: string; fromEvent: number; toEvent: number; reproduced: boolean; firstDifference: string | null;
  events: [number, string, number, number, number][]; states: any[][]; closedBars: Record<string, any[][]>; traces: DecisionTrace[];
  transitions: { eventIndex: number; marketTime: string; from: string; to: string; avgPrice: number; tickPrice: number }[]; tradeInfo: MtfTrade | null; stateLegend: string; barLegend: string;
  /** Nur bei „Setup ansehen“. */
  setup?: SetupCandidate | null; startEvent?: number | null; levels?: SetupLevel[]; setupNotes?: SetupStep[]; setupStartC?: string | null;
  /** Nur bei „POI-Pullback V1“: der geöffnete Kandidat. */
  pullback?: PpCase | null;
  /** POI-Pullback: alle Heavy-Absorption-Marker (1m-Nachbau), die die Wiederholung im Fenster kannte – je mit Ereignis, ab dem sie bekannt waren. */
  pullbackMarkers?: PpAbsorption[];
}

const BASE = apiUrl("/api/backtest/mtf");
async function j<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) { let m = `${what} -> HTTP ${r.status}`; try { const e = await r.json(); if (e?.error) m += `: ${e.error}`; } catch { /* */ } throw new Error(m); }
  return (await r.json()) as T;
}
const post = (u: string, b: unknown, s?: AbortSignal) => fetch(u, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(b), signal: s });
export const mtfApi = {
  check: async (r: MtfRunRequest, s?: AbortSignal) => j<MtfDataCheck>(await post(`${BASE}/check`, r, s), "Datenprüfung"),
  run: async (r: MtfRunRequest) => j<MtfRunResult>(await post(`${BASE}/run`, r), "Lauf"),
  runs: async () => j<MtfRunIndexEntry[]>(await fetch(`${BASE}/runs`), "Läufe"),
  tickSessions: async (s?: AbortSignal) => j<TickSessionInventory>(await fetch(`${BASE}/tick-sessions`, { signal: s }), "Tick-Sessions"),
  get: async (id: string) => j<MtfRunResult>(await fetch(`${BASE}/runs/${encodeURIComponent(id)}`), "Lauf"),
  replay: async (id: string, trade: number, preroll: number, postroll: number, s?: AbortSignal) =>
    j<MtfReplayWindow>(await fetch(`${BASE}/runs/${encodeURIComponent(id)}/replay?trade=${trade}&preroll=${preroll}&postroll=${postroll}`, { signal: s }), "Replay"),
  /** „Setup ansehen“: gespeicherter Kandidat (id) oder gespeicherter Moment ohne Kandidat (at, ISO). */
  setup: async (id: string, pick: { id?: number; at?: string }, s?: AbortSignal) =>
    j<MtfReplayWindow>(await fetch(`${BASE}/runs/${encodeURIComponent(id)}/setup?${new URLSearchParams(pick.id != null ? { id: String(pick.id) } : { at: pick.at ?? "" })}`, { signal: s }), "Setup"),
  // ATAS-Parität (Diagnose, keine Orders, nicht in der Ergebnisliste)
  parityChecklist: async () => j<ParityRow[]>(await fetch(`${BASE}/parity/checklist`), "Prüfliste"),
  parityCaptures: async () => j<string[]>(await fetch(`${BASE}/parity/captures`), "Mitschnitte"),
  startC: async (capture: string, raw: number, ref: number, scale: number, at: string) =>
    j<StartCReport>(await fetch(`${BASE}/parity/start-c?${new URLSearchParams({ capture, raw: String(raw), ref: String(ref), scale: String(scale), at })}`), "Start C"),
  parityReports: async () => j<string[]>(await fetch(`${BASE}/parity/reports`), "Berichte"),
  parityReport: async (id: string) => j<ParityReport>(await fetch(`${BASE}/parity/reports/${encodeURIComponent(id)}`), "Bericht"),
  parityRun: async (captureId: string, checkpoints: string[], cutAtUtc: string | null) =>
    j<ParityReport>(await post(`${BASE}/parity/run`, { captureId, checkpoints, cutAtUtc }), "Abgleich"),
};

export interface ParityRow { chart: string; output: string; instance: string; visibility: string; referenceSource: string; atasExample: string; botValue: string; checked: string; firstDeviation: string; verdict: string; }
export interface ParityField { name: string; atas: string; bot: string; diff: string; equal: boolean; }
export interface ParityBarComparison { chart: string; atasBar: number; start: string; end: string; equal: boolean; fields: ParityField[]; }
export interface ParityCheckpointView { time: string; chart: string; atasKnown: string; fields: ParityField[]; }
export interface ParityReport {
  id: string; captureId: string; createdUtc: string; determinism: string; prefix: string; sessionRule: string; sessionBoundaryCheck: string; sources: string[]; notes: string[];
  stream: { marketSource: number; trades: number; seqMissing: number; outOfOrder: number; unknownAggressor: number; sameTimestampGroups: number; maxSameTimestamp: number; timeResolution: string; otherSourcesTradeCounts: string[]; notes: string[] } | null;
  barBuild: { chart: string; nativeBars: number; consecutiveEqualFromStart: number; equalTotal: number; firstDeviation: string | null; verdict: string }[];
  rows: ParityRow[]; bars: ParityBarComparison[]; checkpoints: ParityCheckpointView[];
}

// ------------------------------------------------------------------------------------------------ Rewind-Logik (rein)

export type ViewKey = "rangeXV" | "1m" | "5m";
/** Index im Zustandsarray je Sicht. */
const VIEW_COL: Record<ViewKey, number> = { "5m": 1, "1m": 2, rangeXV: 3 };

export interface VisibleBar { index: number; open: number; high: number; low: number; close: number; volume: number; buy: number; sell: number; status: "geschlossen" | "offen"; }

/** Bars einer Sicht, wie sie bei Ereignis `cursor` sichtbar waren: geschlossene Bars nur, wenn ihr Abschluss ≤ cursor bekannt
 *  war; dazu die offene Bar mit ihren BISHERIGEN Werten aus dem Zustand bei `cursor`. Nichts aus der Zukunft. */
export function visibleBars(w: Pick<MtfReplayWindow, "closedBars" | "states">, view: ViewKey, cursor: number): VisibleBar[] {
  const closed = (w.closedBars[view] ?? []).filter((b) => b[10] <= cursor && b[9] <= cursor)
    .map((b): VisibleBar => ({ index: b[0], open: b[2], high: b[3], low: b[4], close: b[5], volume: b[6], buy: b[7], sell: b[8], status: "geschlossen" }));
  const st = stateAt(w, cursor);
  const cur = st?.[VIEW_COL[view]] as number[] | undefined;
  if (cur && cur.length) {
    const open: VisibleBar = { index: cur[0], open: cur[1], high: cur[2], low: cur[3], close: cur[4], volume: cur[5], buy: cur[6], sell: cur[7], status: "offen" };
    return [...closed.filter((b) => b.index !== open.index), open];
  }
  return closed;
}

/** Zustand (Zeile aus states) für die letzte Ereignisposition ≤ cursor. */
export function stateAt(w: Pick<MtfReplayWindow, "states">, cursor: number): any[] | null {
  let lo = 0, hi = w.states.length - 1, best = -1;
  while (lo <= hi) { const m = (lo + hi) >> 1; if (w.states[m][0] <= cursor) { best = m; lo = m + 1; } else hi = m - 1; }
  return best >= 0 ? w.states[best] : null;
}

/** Was bei `cursor` bereits bekannt war (Marker, Entscheidungen, Fills); spätere bleiben verborgen. */
export function knownAt<T extends { eventIndex: number }>(items: T[], cursor: number): T[] { return items.filter((x) => x.eventIndex >= 0 && x.eventIndex <= cursor); }

/** Kennzahlen aus Trades (geschlossene Trades; offene Endbewertung getrennt). */
export function tradeStats(trades: { netPnL: number }[]) {
  const wins = trades.filter((t) => t.netPnL > 0), losses = trades.filter((t) => t.netPnL < 0);
  const gw = wins.reduce((a, t) => a + t.netPnL, 0), gl = -losses.reduce((a, t) => a + t.netPnL, 0);
  return { trades: trades.length, winRate: trades.length ? wins.length / trades.length : null, profitFactor: gl > 0 ? gw / gl : null, net: trades.reduce((a, t) => a + t.netPnL, 0) };
}

/** Art des Filterurteils: eine nachweislich verfehlte Regel ist etwas anderes als fehlende Daten für ein Urteil.
 *  UND-Verknüpfung: ein belegtes „nicht erfüllt“ entscheidet, auch wenn der andere Filter nicht auswertbar war. */
export function filterCategory(f: { result: string } | null | undefined): "zugelassen" | "Filterregel nicht erfüllt" | "Daten reichen für ein Urteil nicht" | "ohne Filterentscheidung" {
  if (!f) return "ohne Filterentscheidung";
  if (f.result === "erfüllt") return "zugelassen";
  if (f.result === "Filter nicht erfüllt") return "Filterregel nicht erfüllt";
  if (f.result === "nicht auswertbar") return "Daten reichen für ein Urteil nicht";
  return "ohne Filterentscheidung";
}

/** Warum ein Signal ohne Fill blieb – nur aus dem gespeicherten Lauf. „Position offen“ wird mit dem Journal-Trade belegt,
 *  der zur Signalzeit lief (Einstieg ≤ Signal < Ausstieg). Fehlt ein Grund in der Aufzeichnung: „unbekannt“. */
export function noFillReason(t: { status: string; reason: string | null; signalTime: string } | null | undefined,
  journal: { index: number; entryTimeUtc: string; exitTimeUtc: string }[]): { reason: string; blockedBy: number | null; known: boolean } {
  if (!t) return { reason: "kein Signal", blockedBy: null, known: true };
  if (!t.reason) return { reason: "Grund nicht aufgezeichnet (unbekannt)", blockedBy: null, known: false };
  if (t.reason.startsWith("Position offen")) {
    const s = Date.parse(t.signalTime);
    const open = journal.find((j) => Date.parse(j.entryTimeUtc) <= s && s < Date.parse(j.exitTimeUtc));
    return open ? { reason: `${t.reason} – Journal-Trade #${open.index + 1} lief noch`, blockedBy: open.index, known: true }
      : { reason: `${t.reason} – offener Trade im Journal nicht gefunden (unbekannt)`, blockedBy: null, known: false };
  }
  return { reason: t.reason, blockedBy: null, known: true };
}
