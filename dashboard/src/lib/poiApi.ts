// Client für „Momentum am Preislevel“ (/api/backtest/poi-momentum). Regeln vorab: docs/POI_MOMENTUM_RULES.md. Nur Simulation – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { SearchFigures } from "./robustnessApi.ts";

export type PoiSession = "Beide" | "London" | "NewYork";
export type PoiPlan = "fix2r" | "trailing";
export type PoiMode = "paarweise" | "realistisch";
export interface PoiCell {
  variant: string; plan: PoiPlan; mode: PoiMode; session: PoiSession; setup: string; poi: string; sessions: number; touched: number; confirmed: number;
  figures: SearchFigures; netPlus1Tick: number | null; blocked: number;
}
export interface PoiCoverage {
  type: string; label: string; group: string; blockedReason: string | null; london: number; newYork: number; totalLondon: number; totalNewYork: number;
  touched: number; reactions: number; confirmed: number; missingExample: string | null;
}
export interface PoiFilterComparison {
  variant: string; plan: PoiPlan; session: PoiSession; baseTrades: number; variantTrades: number; baseNet: number; variantNet: number; netDiff: number;
  avoidedLosses: number; avoidedLossNet: number; missedWins: number; missedWinNet: number; dataMissing: number; dataMissingNet: number; baseAvg: number | null; variantAvg: number | null;
}
export interface PoiExitComparison {
  variant: string; session: PoiSession; pairs: number; netFixed: number; netTrail: number; ddFixed: number; ddTrail: number; pfFixed: number | null; pfTrail: number | null;
  givenBackFixed: number; givenBackTrail: number; trailBeyond2R: number; trailBeyond2RNet: number; trailBeyond2RExtra: number; winToLoss: number; winToLossNetDiff: number;
  helped: number; helpedSum: number; hurt: number; hurtSum: number; topHelped: number[]; topHurt: number[]; avgTrailR: number | null;
}
export interface PoiTickPair {
  reactionId: number; direction: string; setup: string; poiTypes: string[]; decidedAt: string; entry1mUtc: string | null; entry1m: number | null; entry4RxvUtc: string | null;
  entry4Rxv: number | null; rxBar: string | null; netFixed1m: number | null; netFixed4Rxv: number | null; netTrail1m: number | null; netTrail4Rxv: number | null; note: string;
}
export interface PoiTickStudy { sessionId: string; day: string; captureId: string; scale: string; note: string; reactions: number; confirmed: number; pairs: PoiTickPair[]; unavailable: string[]; }
export interface PoiSized {
  trades: number; net: number; planned: number; contracts: number; maxQty: number; overPlan: number; overPlanSum: number; worstLoss: number; dd: number; skips: Record<string, number> | null;
}
export interface PoiRunView {
  runId: string; createdUtc: string; rulesDoc: string; dataNote: string; sessions: number; london: number; newYork: number; feePerSide: number; baseSlippage: number; rMultiple: number;
  sizing: { riskBudget: number; maxContracts: number; dailyLossLimit: number | null; costBufferPerContract: number; source: string } | null;
  coverage: PoiCoverage[]; cells: PoiCell[]; filterComparisons: PoiFilterComparison[]; exitComparisons: PoiExitComparison[]; notes: string[]; abConflicts: number;
  tickStudy: PoiTickStudy | null; variants: { id: string; label: string }[]; plans: { id: PoiPlan; label: string }[];
  types: { key: string; label: string; group: string; blocked: boolean }[]; reactions: number; confirmed: number; sized: Record<string, PoiSized>;
}
export interface PoiRunSummary { runId: string; createdUtc: string; sessions: number; period: string; reactions: number; trades: number; net: number; tradesTrail: number; netTrail: number; }
export interface PoiJournalRow {
  reactionId: number; session: string; day: string; side: string; setup: string; poiTypes: string[]; qty: number; entryUtc: string; entry: number; initialStop: number;
  target: number | null; exitUtc: string; exit: number; exitReason: string; ambiguous: boolean; net: number; plannedRisk: number; stopChanges: number; other: number | null;
}
export interface PoiJournal { variant: string; plan: PoiPlan; mode: string; session: string; setup: string; poi: string; trades: PoiJournalRow[]; }
export interface PoiStopChange { at: string; effectiveFrom: string; from: number; to: number; swingBar: string; swingPrice: number; text: string; }
export interface PoiTrade {
  reactionId: number; session: string; day: string; side: string; setup: string; poiTypes: string[]; qty: number; entryUtc: string; entry: number; initialStop: number;
  target: number | null; exitUtc: string; exit: number; exitReason: string; ambiguous: boolean; gross: number; net: number; rPoints: number; mfePoints: number;
  plannedRisk: number; finalStop: number; trailActiveUtc: string | null; stopChanges: PoiStopChange[];
}
export interface PoiHit {
  poiId: string; type: string; label: string; price: number; lower: number; upper: number; isZone: boolean; profile: string; origin: string; knownAt: string;
  setup: string; firstEventUtc: string; stop: number;
}
export interface PoiStep { kind: string; time: string; view: string; text: string; threshold: number | null; value: number | null; result: string | null; }
export interface PoiReaction {
  id: number; sessionId: string; session: string; day: string; direction: string; setup: string; hits: PoiHit[]; stop: number; signalBarOpen: string; decidedAt: string;
  barOpen: number; barHigh: number; barLow: number; barClose: number; status: string; statusText: string; bodyOk: boolean; delta: number | null; volume: number;
  volumeMean10: number | null; vwap: number | null; haResult: string; haPrice: number | null; supertrend: string; variants: Record<string, string>; steps: PoiStep[];
}
export interface PoiTradeView {
  reaction: PoiReaction; fix2r: PoiTrade | null; trailing: PoiTrade | null; variants: { id: string; label: string; result: string }[]; slippage: number; rMultiple: number;
}
export interface PoiBar { t: string; open: number; high: number; low: number; close: number; volume: number; delta: number; cvd: number; vwap: number | null; rows: [number, number, number][]; }
export interface PoiBars { session: string; day: string; grid: number; rawTick: number; note: string; bars: PoiBar[]; }

const BASE = apiUrl("/api/backtest/poi-momentum");

async function body<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) {
    let msg = `${what}: HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = `${what}: ${j.error}`; } catch { /* kein JSON */ }
    throw new Error(msg);
  }
  return (await r.json()) as T;
}

export const POI_SESSION_LABEL: Record<PoiSession, string> = { Beide: "London + New York", London: "London", NewYork: "New York" };
export const POI_PLAN_LABEL: Record<PoiPlan, string> = { fix2r: "Initialstop + Ziel 2R", trailing: "Trailing ab +1R (kein Ziel)" };
export const POI_MODE_LABEL: Record<PoiMode, string> = { paarweise: "paarweise (jeder Einstieg, 1 MNQ)", realistisch: "realistisch (max. 1 Position)" };

export const poiApi = {
  runs: (signal?: AbortSignal) => fetch(`${BASE}/runs`, { signal }).then((r) => body<PoiRunSummary[]>(r, "POI-Läufe")),
  run: (id: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${encodeURIComponent(id)}`, { signal }).then((r) => body<PoiRunView>(r, "POI-Lauf")),
  /** Startet einen neuen Simulationslauf (keine Orders). Budget nur, wenn ausdrücklich eingestellt. */
  start: (sizing?: { riskBudget: number; maxContracts: number; dailyLoss?: number | null }) => {
    const p = new URLSearchParams();
    if (sizing) {
      p.set("riskBudget", String(sizing.riskBudget)); p.set("maxContracts", String(sizing.maxContracts));
      if (sizing.dailyLoss != null) p.set("dailyLoss", String(sizing.dailyLoss));
      p.set("sizingSource", "im Dashboard eingestellt");
    }
    const qs = p.toString();
    return fetch(`${BASE}/run${qs ? `?${qs}` : ""}`, { method: "POST" }).then((r) => body<{ runId: string }>(r, "Start"));
  },
  journal: (id: string, q: { variant: string; plan: PoiPlan; mode: string; session: PoiSession; setup: string; poi: string; ids?: number[] }, signal?: AbortSignal) => {
    const p = new URLSearchParams({ variant: q.variant, plan: q.plan, mode: q.mode, session: q.session, setup: q.setup, poi: q.poi });
    if (q.ids?.length) p.set("ids", q.ids.join(","));
    return fetch(`${BASE}/runs/${encodeURIComponent(id)}/journal?${p}`, { signal }).then((r) => body<PoiJournal>(r, "Journal"));
  },
  trade: (id: string, rid: number, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${encodeURIComponent(id)}/trade?rid=${rid}`, { signal }).then((r) => body<PoiTradeView>(r, "Trade")),
  bars: (session: string, day: string, signal?: AbortSignal) =>
    fetch(`${BASE}/bars?${new URLSearchParams({ session, day })}`, { signal }).then((r) => body<PoiBars>(r, "1m-Kerzen")),
};

/** Zelle für eine Auswahl (null = nicht vorhanden, nie 0). */
export const poiCell = (cells: PoiCell[], k: { variant: string; plan: PoiPlan; mode: PoiMode; session: PoiSession; setup: string; poi: string }) =>
  cells.find((c) => c.variant === k.variant && c.plan === k.plan && c.mode === k.mode && c.session === k.session && c.setup === k.setup && c.poi === k.poi) ?? null;

/** Stop, der zum Zeitpunkt `t` (Kerzenbeginn) gilt: Initialstop, danach jede Änderung ab ihrem „gültig ab“. */
export function stopAt(tr: Pick<PoiTrade, "initialStop" | "stopChanges">, t: number): number {
  let s = tr.initialStop;
  for (const c of tr.stopChanges) if (Date.parse(c.effectiveFrom) <= t) s = c.to;
  return s;
}

type StopTrade = Pick<PoiTrade, "entryUtc" | "exitUtc" | "initialStop" | "finalStop" | "stopChanges">;

/** Stop-Treppe für das Replay: je 1m-Kerze (Beginn in ms) der gültige Stop – nur für bereits geschlossene Kerzen (Index ≤ closedIdx)
 *  zwischen Fill und Ausstieg, sonst null. Wird bei jeder Uhrposition neu abgeleitet: Zurückspulen entfernt spätere Stopstufen. */
export function stopSeries(tr: StopTrade | null, barStarts: number[], closedIdx: number): (number | null)[] {
  return barStarts.map((t, i) => (!tr || i > closedIdx || t < Date.parse(tr.entryUtc) || t > Date.parse(tr.exitUtc) ? null : stopAt(tr, t)));
}

/** Zur Marktzeit `clock` bekannter Stop (null vor dem Fill). Eine am Kerzenschluss berechnete Änderung ist ab ihrem Schluss bekannt. */
export function knownStop(tr: StopTrade | null, clock: number): number | null {
  if (!tr || Date.parse(tr.entryUtc) > clock) return null;
  if (Date.parse(tr.exitUtc) <= clock) return tr.finalStop;
  let s = tr.initialStop;
  for (const c of tr.stopChanges) if (Date.parse(c.at) <= clock) s = c.to;
  return s;
}
