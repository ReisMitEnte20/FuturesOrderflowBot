// Client für Tagesmanagement & SELECTIVE TRADER V1 (/api/backtest/ofv2/daily). Regeln vor dem Lauf festgelegt: docs/DAILY_TRADE_MANAGEMENT_RULES.md.
// Reine Hilfsfunktionen (Status zur Replay-Uhr, Equity/Drawdown mit/ohne Tagesmanagement, Verteilung) sind ohne DOM mit node --test prüfbar.
// Nur Simulation – keine Orders, keine Live-Steuerung.
import { apiUrl } from "./apiBase.ts";
import type { NyPocDayRow, NyPocTrade } from "./nypocApi.ts";

export interface DtmFunnelRow { strategy: string; zones: number; touches: number; candidates: number; confirmed: number; note: string }
export interface DtmCountRow {
  config: string; label: string; signals: number; trades: number; blocked: number; blockedBy: Record<string, number>; perDay: number; perLondon: number; perNy: number;
  medianDay: number; maxDay: number; days0: number; days1: number; days2: number; days3to5: number; daysOver5: number; histogram: number[];
}
export interface DtmOrderRow { config: string; scope: string; group: string; n: number; winRate: number | null; net: number; expectancy: number | null; profitFactor: number | null; avgRisk: number | null; avgR: number | null; fees: number }
export interface DtmCondRow { config: string; condition: string; n: number; winRate: number | null; net: number; expectancy: number | null; profitFactor: number | null; avgR: number | null }
export interface DtmRules { id: string; label: string; maxTradesPerDay: number | null; maxTradesPerSession: number | null; stopAfterWins: number | null; stopAfterLosses: number | null; stopAtProfitR: number | null; minTradesForProfitStop: number; stopAtLossR: number | null; trailArmR: number | null; trailGivebackR: number | null }
export interface DtmRuleCell {
  config: string; rule: string; label: string; trades: number; net: number; profitFactor: number | null; maxDrawdown: number; winRate: number | null; expectancy: number | null;
  deltaNet: number; deltaDd: number; deltaTrades: number; preventedLosses: number; preventedLossTrades: number; missedWinners: number; missedWinnerTrades: number; savedFees: number;
  addedNet: number; addedTrades: number; keptDayProfit: number; lostDayProfit: number; affectedDays: number; triggerDays: number; daysWith2: number; daysWith3: number;
  ciLow: number; ciHigh: number; p: number; holmP: number; historyBonferroniP: number; thirdsDelta: number[]; improves: boolean; reducesDd: boolean; note: string | null; daily: NyPocDayRow[];
}
export interface DtmGiveDay { day: string; trades: number; high: number; final: number; giveback: number; share: number | null; fromTrade: number | null; london: number | null; newYork: number | null; bestStopAfter: number; bestStopNet: number }
export interface DtmGiveSummary {
  config: string; days: number; daysWithTrades: number; daysWithHigh: number; daysGiveback: number; totalGiveback: number; avgGivebackPerDay: number; avgGivebackOnDays: number;
  medianShare: number | null; share50: number; fullGiveback: number; londonPos: number; nyDestroyed: number; nyPartly: number; nyImprovedAfterPos: number; londonNeg: number; nyRescued: number;
  nyWorsenedAfterNeg: number; nyNetAfterLondonPos: number; nyNetAfterLondonNeg: number; actualNet: number; hindsightBestNet: number; skipNyAfterLondonPosNet: number; dayRows: DtmGiveDay[];
}
export interface DtmRegimeRow { group: "unklar" | "v2" | "v1"; key: string; minutes: number; share: number; londonMinutes: number; nyMinutes: number; v1Trades: number; v1Net: number; v1Expectancy: number | null; pfTrades: number; pfNet: number; example: string }
export interface DtmFeatureRow { strategy: string; feature: string; high: string; low: string; nHigh: number; nLow: number; expHigh: number | null; expLow: number | null; diff: number | null; thirdDiffs: (number | null)[]; londonDiff: number | null; nyDiff: number | null; p: number; holmP: number; stable: boolean; note: string }
export interface DtmRun {
  runId: string; createdUtc: string; sourceRun: string; idsMatch: boolean; rulesDoc: string; frozenAt: string; feePerSide: number; slippageTicks: number; tickSize: number; pointValue: number;
  days: number; londonSessions: number; nySessions: number; signals: number; d0Check: string; funnel: DtmFunnelRow[]; counts: DtmCountRow[]; order: DtmOrderRow[]; conditions: DtmCondRow[];
  rules: DtmRules[]; ruleConfigs: string[]; cells: DtmRuleCell[]; giveback: DtmGiveSummary[]; regime: DtmRegimeRow[]; features: DtmFeatureRow[]; anyStableFeature: boolean; historyCells: number; notes: string[];
}
export interface DtmRunSummary { runId: string; createdUtc: string; sourceRun: string; comparisons: number; improves: number; reducesDd: number; v1Net: number; v1St1Net: number; pfNet: number; pfSt1Net: number }

export type DtmActionName = "Allow" | "Wait" | "ReducedRisk" | "StopSession" | "StopDay";
export interface DtmStateView {
  trades: number; sessionTrades: number; wins: number; losses: number; consecWins: number; consecLosses: number; dayNet: number; dayHigh: number; giveback: number;
  rUsd: number | null; remainingBudget: number | null; stop: DtmActionName | null; stopReason: string | null; stopKind: string;
}
export interface DtmEventView { at: string; kind: "Entscheidung" | "Abschluss"; entryId: number; session: string; action: DtmActionName | null; reason: string; net: number | null; state: DtmStateView }
export interface DtmDayTrade { id: number; session: string; strategy: string; side: string; entryUtc: string; entry: number; exitUtc: string; exit: number; exitReason: string; net: number; fees: number; stop: number; target: number | null }
export interface DtmBlocked {
  id: number; session: string; strategy: string; side: string; decidedAt: string; reason: string; kind: "dtm" | "position" | "other";
  wouldBe: { entryUtc: string; entry: number; exitUtc: string; exit: number; net: number; exitReason: string; stop: number; target: number | null } | null;
}
export interface DtmDay {
  run: string; config: string; rule: string; label: string; day: string; rUsd: number | null; maxTrades: number | null; lossLimitR: number | null; consistent: boolean;
  sessions: { key: string; startUtc: string; endUtc: string; closeOutUtc: string }[]; events: DtmEventView[]; trades: DtmDayTrade[]; blocked: DtmBlocked[];
}

const BASE = apiUrl("/api/backtest/ofv2/daily");
async function body<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) {
    let msg = `${what}: HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = `${what}: ${j.error}`; } catch { /* kein JSON */ }
    throw new Error(msg);
  }
  return (await r.json()) as T;
}
const q = (o: Record<string, string>) => new URLSearchParams(o).toString();
export const dtmApi = {
  start: (slippageTicks: number | null, signal?: AbortSignal) =>
    fetch(`${BASE}/run`, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ slippageTicks }), signal }).then((r) => body<{ runId: string }>(r, "Start")),
  runs: (signal?: AbortSignal) => fetch(`${BASE}/runs`, { signal }).then((r) => body<DtmRunSummary[]>(r, "Läufe")),
  run: (id: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${encodeURIComponent(id)}`, { signal }).then((r) => body<DtmRun>(r, "Lauf")),
  trades: (id: string, config: string, rule: string, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${encodeURIComponent(id)}/trades?${q({ config, rule })}`, { signal }).then((r) => body<NyPocTrade[]>(r, "Trades")),
  day: (id: string, config: string, rule: string, day: string, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${encodeURIComponent(id)}/day?${q({ config, rule, day })}`, { signal }).then((r) => body<DtmDay>(r, "Tag")),
};

// ------------------------------------------------------------------ Bezeichnungen
export const DTM_CONFIG_LABEL: Record<string, string> = {
  "s1-ny-poc": "NY POC Reaction V1 (Benchmark)", portfolio: "Portfolio ohne Regime-Filter", router: "Router (Regime)", "s2-voll": "S2 Absorption Trap voll",
  "s3-any": "S3 Trend Continuation", "s3-retest": "S3 Retest", "s4-voll": "S4 Breakout Acceptance voll",
};
export const configLabel = (c: string) => DTM_CONFIG_LABEL[c] ?? c;

// ------------------------------------------------------------------ Status zur Uhr (docs/DAILY_TRADE_MANAGEMENT_RULES.md, Abschnitt 9)
export type DtmStatusKey = "ready" | "waiting" | "pause" | "target" | "loss" | "closed";
export const DTM_STATUS: Record<DtmStatusKey, { label: string; color: string; icon: string }> = {
  ready: { label: "Handelsbereit", color: "#3cf0a0", icon: "●" },
  waiting: { label: "Warte auf Setup", color: "#22b8f0", icon: "◌" },
  pause: { label: "Handelspause", color: "#f5e05a", icon: "Ⅱ" },
  target: { label: "Tagesziel erreicht", color: "#d9a441", icon: "★" },
  loss: { label: "Tagesverlustlimit erreicht", color: "#f0566a", icon: "■" },
  closed: { label: "Session beendet", color: "#8fa3b8", icon: "—" },
};
export const EMPTY_STATE: DtmStateView = {
  trades: 0, sessionTrades: 0, wins: 0, losses: 0, consecWins: 0, consecLosses: 0, dayNet: 0, dayHigh: 0, giveback: 0, rUsd: null, remainingBudget: null, stop: null, stopReason: null, stopKind: "",
};
export interface DtmStatus { key: DtmStatusKey; reason: string; state: DtmStateView; session: string | null; event: DtmEventView | null }

/** Zustand und Statusfarbe zur Uhrzeit ms (nur Ereignisse bis ms – nichts aus der Zukunft). */
export function dtmStatusAt(day: Pick<DtmDay, "sessions" | "events" | "trades">, ms: number): DtmStatus {
  const past = day.events.filter((e) => Date.parse(e.at) <= ms);
  const last = past.length ? past[past.length - 1] : null;
  const state = last ? { ...last.state, rUsd: last.state.rUsd } : EMPTY_STATE;
  const sess = day.sessions.find((s) => Date.parse(s.startUtc) <= ms && ms < Date.parse(s.endUtc)) ?? null;
  const base = { state, session: sess?.key ?? null, event: last };
  if (state.stop === "StopDay") {
    if (state.stopKind === "loss") return { key: "loss", reason: state.stopReason ?? "", ...base };
    if (state.stopKind === "target") return { key: "target", reason: state.stopReason ?? "", ...base };
    return { key: "closed", reason: state.stopReason ?? "Tagesstopp", ...base };
  }
  if (!sess) return { key: "closed", reason: "außerhalb der Session", ...base };
  if (ms >= Date.parse(sess.closeOutUtc)) return { key: "closed", reason: "Close-Out – keine neuen Einstiege", ...base };
  // Signal liegt an und die Regeln erlauben es (Fill folgt in derselben Minute) → GRÜN, danach GELB solange die Position offen ist.
  if (last && last.kind === "Entscheidung" && last.action === "Allow" && ms - Date.parse(last.at) < 60_000) return { key: "ready", reason: last.reason, ...base };
  const open = day.trades.find((t) => Date.parse(t.entryUtc) <= ms && ms < Date.parse(t.exitUtc));
  if (open) return { key: "pause", reason: `Position offen (${open.strategy} ${open.side}) – max. 1 Position`, ...base };
  const sessStop = past.find((e) => e.session === sess.key && e.action === "StopSession");
  if (sessStop) return { key: "pause", reason: sessStop.reason.includes("→") ? sessStop.reason.split("→").pop()!.trim() : sessStop.reason, ...base };
  return { key: "waiting", reason: "kein Signal – Regeln erlauben weitere Einstiege", ...base };
}

// ------------------------------------------------------------------ Kurven und Verteilungen
export interface CurvePoint { t: number; equity: number; drawdown: number }
/** Equity und Drawdown (geschlossene Trades, Ausstiegszeit). */
export function curve(trades: Pick<NyPocTrade, "exitUtc" | "net">[]): CurvePoint[] {
  const xs = [...trades].sort((a, b) => a.exitUtc.localeCompare(b.exitUtc));
  let eq = 0, peak = 0;
  return xs.map((t) => { eq += t.net; peak = Math.max(peak, eq); return { t: Date.parse(t.exitUtc), equity: Math.round(eq * 100) / 100, drawdown: Math.round((eq - peak) * 100) / 100 }; });
}

/** Tageshistogramm 0, 1, 2, 3–5, > 5 (Tage mit 0 Trades zählen mit). */
export function dayBuckets(r: Pick<DtmCountRow, "days0" | "days1" | "days2" | "days3to5" | "daysOver5">): { key: string; count: number }[] {
  return [{ key: "0", count: r.days0 }, { key: "1", count: r.days1 }, { key: "2", count: r.days2 }, { key: "3–5", count: r.days3to5 }, { key: "> 5", count: r.daysOver5 }];
}

/** Kurzurteil je Regelzelle – ehrlich: ohne Holm-Signifikanz kein „verbessert“. */
export function verdict(c: Pick<DtmRuleCell, "improves" | "reducesDd" | "deltaNet" | "deltaDd" | "triggerDays" | "rule">): { text: string; tone: "good" | "neutral" | "bad" } {
  if (c.rule === "D0") return { text: "Basis", tone: "neutral" };
  if (c.triggerDays === 0) return { text: "greift nie", tone: "neutral" };
  if (c.improves) return { text: "verbessert (Holm < 0,05)", tone: "good" };
  if (c.reducesDd) return { text: "weniger DD, Netto ≈", tone: "neutral" };
  if (c.deltaNet < 0 && c.deltaDd >= 0) return { text: "schlechter", tone: "bad" };
  if (c.deltaNet < 0) return { text: "kostet Netto", tone: "bad" };
  return { text: "kein belastbarer Vorteil", tone: "neutral" };
}
