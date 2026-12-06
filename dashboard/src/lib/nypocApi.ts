// Client für NY POC REACTION V1 (/api/backtest/nypoc). Regeln eingefroren: docs/NY_POC_REACTION_V1.md. Nur Simulation – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { EquitySeries } from "./runView.ts";
import type { PoiBar, PoiReaction } from "./poiApi.ts";

export type NyPocSessions = "Beide" | "London" | "NewYork";

export interface NyPocTrade {
  reactionId: number; session: string; day: string; side: string; setup: string; qty: number; entryUtc: string; entry: number; initialStop: number;
  target: number | null; exitUtc: string; exit: number; exitReason: string; ambiguous: boolean; gross: number; fees: number; net: number; rPoints: number;
  mfePoints: number; maePoints: number; plannedRisk: number;
}
export interface NyPocMetrics {
  trades: number; days: number; daysWithTrades: number; net: number; grossProfit: number; grossLoss: number; profitFactor: number | null; wins: number; losses: number;
  winRate: number | null; expectancy: number | null; avgWin: number | null; avgLoss: number | null; winLossRatio: number | null; avgR: number | null;
  largestWin: number | null; largestLoss: number | null; avgHoldMinutes: number | null; tradesPerDay: number | null; maxDrawdown: number;
  maxDrawdownFrom: string | null; maxDrawdownTo: string | null; intradayMaxDrawdown: number; drawdownDurationDays: number; drawdownDurationCalendarDays: number;
  recoveryFactor: number | null; sharpe: number | null; sortino: number | null; calmar: number | null; maxLosingStreak: number; maxWinningStreak: number;
  avgMaeUsd: number | null; avgMfeUsd: number | null; timeUnderWaterPct: number | null; ambiguous: number; exitReasons: Record<string, number>;
}
export interface NyPocPeriodRow { key: string; trades: number; net: number; profitFactor: number | null; winRate: number | null; maxDrawdown: number }
export interface NyPocDayRow { day: string; trades: number; net: number }
export interface NyPocDist { p5: number; p25: number; p50: number; p75: number; p95: number; p99: number; mean: number }
export interface NyPocHistBin { from: number; to: number; count: number }
export interface NyPocMcMethod {
  key: string; label: string; unit: string; iterations: number; steps: number; finalNet: NyPocDist; maxDrawdown: NyPocDist; lossProbability: number;
  probDdAboveObserved: number; fanX: number[]; fanP5: number[]; fanP25: number[]; fanP50: number[]; fanP75: number[]; fanP95: number[];
  ddHistogram: NyPocHistBin[]; netHistogram: NyPocHistBin[]; note: string;
}
export interface NyPocMonteCarlo { seed: number; iterations: number; observedNet: number; observedMaxDrawdown: number; methods: NyPocMcMethod[]; assumptions: string[] }
export interface NyPocCellStat { key: string; n: number; mean: number; t: number; p: number }
export interface NyPocSelectionBias {
  sourceRun: string; cells: number; cellsPairwise: number; minTrades: number; candidate: string; candidateN: number; candidateMean: number; candidateT: number;
  rawP: number; bonferroni: number; holm: number; bhQ: number; rank: number; cellsP05: number; expectedP05: number; bootstrapIterations: number;
  realityCheckP: number; maxTP95: number; maxTP99: number; top: NyPocCellStat[]; notes: string[];
}
export interface NyPocDiff { kind: string; sessionId: string; decidedAt: string; direction: string; netOriginal: number | null; netV1: number | null; text: string }
export interface NyPocReconstruction {
  originalTrades: number; originalNet: number; originalPlus1Tick: number; originalOverlaps: number; originalMultiPoi: number; originalMultiPoiNet: number;
  originalStopFromOtherLevel: number; originalSetupA: number; originalSetupB: number; v1Pairwise: number; v1PairwiseNet: number; matched: number;
  onlyOriginal: number; onlyV1: number; stopDiffs: number; pairwiseDiffNet: number; v1Sequential: number; v1SequentialNet: number; blockedByOpenPosition: number;
  blockedNet: number; steps: string[]; diffs: NyPocDiff[];
}
export interface NyPocRiskModel { fixedContracts: number; riskPerTrade: number | null; maxContracts: number; dailyLossLimit: number | null; maxTradesPerDay: number | null; drawdownLimit: number | null }
export interface NyPocRiskResult {
  model: NyPocRiskModel; metrics: NyPocMetrics; trades: NyPocTrade[]; skips: Record<string, number> | null; plannedRiskSum: number; overPlan: number; overPlanSum: number;
  costBufferPerContract: number;
}
export interface NyPocCost { slippageTicks: number; trades: number; net: number; profitFactor: number | null; maxDrawdown: number; expectancy: number | null }
export interface NyPocPhase { group: string; note: string; rows: NyPocPeriodRow[] }
export interface NyPocCoverage { id: string; session: string; day: string; evaluable: boolean; reason: string | null; poc: number | null; profileDay: string | null }
export interface NyPocFreshDay { session: string; day: string; evaluable: boolean; reason: string; trades: number; net: number }
export interface NyPocRun {
  runId: string; createdUtc: string; strategy: string; strategyId: string; rulesDoc: string; frozenAt: string; sourceRun: string; sessions: NyPocSessions;
  from: string; to: string; feePerSide: number; slippageTicks: number; tickSize: number; pointValue: number; closeOutMinutes: number; dataNote: string;
  sessionsTotal: number; sessionsEvaluable: number; londonEvaluable: number; newYorkEvaluable: number; unavailable: Record<string, number>;
  coverage: NyPocCoverage[]; reactions: number; confirmed: number; metrics: NyPocMetrics; trades: NyPocTrade[]; skips: Record<string, string>;
  splits: Record<string, NyPocMetrics>; costStress: NyPocCost[]; withoutBestDays: Record<string, number>; monthly: NyPocPeriodRow[]; quarterly: NyPocPeriodRow[];
  daily: NyPocDayRow[]; phases: NyPocPhase[]; monteCarlo: NyPocMonteCarlo | null; selectionBias: NyPocSelectionBias | null; reconstruction: NyPocReconstruction | null;
  risk: NyPocRiskResult | null; fresh: NyPocFreshDay[]; notes: string[];
}
export interface NyPocRunSummary { runId: string; createdUtc: string; sessions: string; period: string; trades: number; net: number; profitFactor: number | null; maxDrawdown: number; risk: boolean }
export interface NyPocConfig {
  strategy: string; id: string; frozenAt: string; rulesDoc: string; feePerSide: number; slippageTicks: number; feeIsExample: boolean; tickSize: number; pointValue: number;
  dataFrom: string; dataTo: string;
}
export interface NyPocProfile {
  day: string; startUtc: string | null; endUtc: string | null; grid: number; poc: number | null; vah: number | null; val: number | null; total: number;
  rows: [number, number][]; lvn: { low: number; high: number }[];
}
export interface NyPocTradeView {
  reaction: PoiReaction; trade: NyPocTrade | null; riskTrade: NyPocTrade | null; skip: string | null; profile: NyPocProfile | null; slippage: number;
  rMultiple: number; pointValue: number;
}
export interface NyPocRequest { sessions?: NyPocSessions; from?: string | null; to?: string | null; slippageTicks?: number | null; risk?: NyPocRiskModel | null }

const BASE = apiUrl("/api/backtest/nypoc");

async function body<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) {
    let msg = `${what}: HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = `${what}: ${j.error}`; } catch { /* kein JSON */ }
    throw new Error(msg);
  }
  return (await r.json()) as T;
}

export const NYPOC_SESSION_LABEL: Record<NyPocSessions, string> = { Beide: "London + New York", London: "London", NewYork: "New York" };

export const nypocApi = {
  config: (signal?: AbortSignal) => fetch(`${BASE}/config`, { signal }).then((r) => body<NyPocConfig>(r, "V1-Konfiguration")),
  runs: (signal?: AbortSignal) => fetch(`${BASE}/runs`, { signal }).then((r) => body<NyPocRunSummary[]>(r, "V1-Läufe")),
  run: (id: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${encodeURIComponent(id)}`, { signal }).then((r) => body<NyPocRun>(r, "V1-Lauf")),
  /** Startet einen Simulationslauf (keine Orders). */
  start: (req: NyPocRequest) => fetch(`${BASE}/run`, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(req) })
    .then((r) => body<{ runId: string }>(r, "Start")),
  trade: (id: string, rid: number, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${encodeURIComponent(id)}/trade?rid=${rid}`, { signal }).then((r) => body<NyPocTradeView>(r, "Trade")),
};

/** Equity (geschlossen, je Trade am Ausstieg) und Drawdown in USD – Reihenfolge nach Ausstiegszeit. */
export function equityOf(trades: Pick<NyPocTrade, "exitUtc" | "net" | "session">[], periodOf?: (t: Pick<NyPocTrade, "exitUtc" | "net" | "session">) => string | null): EquitySeries {
  const xs = [...trades].sort((a, b) => a.exitUtc.localeCompare(b.exitUtc));
  const t: number[] = [], equity: number[] = [], drawdown: number[] = [], period: (string | null)[] = [];
  let eq = 0, pk = 0;
  for (const x of xs) {
    eq = Math.round((eq + x.net) * 100) / 100; pk = Math.max(pk, eq);
    t.push(Date.parse(x.exitUtc)); equity.push(eq); drawdown.push(Math.round((eq - pk) * 100) / 100); period.push(periodOf ? periodOf(x) : null);
  }
  return { t, equity, drawdown, period };
}

/** Kalender: Wochen (Mo–Fr) mit Tages-PnL; Tage ohne auswertbare Session = null. */
export function calendarWeeks(daily: NyPocDayRow[]): { week: string; month: string; days: (NyPocDayRow | null)[] }[] {
  const by = new Map(daily.map((d) => [d.day, d]));
  if (!daily.length) return [];
  const first = new Date(`${daily[0].day}T00:00:00Z`), last = new Date(`${daily[daily.length - 1].day}T00:00:00Z`);
  const mon = new Date(first); mon.setUTCDate(mon.getUTCDate() - ((mon.getUTCDay() + 6) % 7));
  const out: { week: string; month: string; days: (NyPocDayRow | null)[] }[] = [];
  for (let w = new Date(mon); w <= last; w.setUTCDate(w.getUTCDate() + 7)) {
    const days: (NyPocDayRow | null)[] = [];
    for (let i = 0; i < 5; i++) { const d = new Date(w); d.setUTCDate(d.getUTCDate() + i); days.push(by.get(d.toISOString().slice(0, 10)) ?? null); }
    out.push({ week: w.toISOString().slice(0, 10), month: w.toISOString().slice(0, 7), days });
  }
  return out;
}

/** Bestätigte Swings (Marktstruktur) aus geschlossenen 1m-Kerzen: Hoch/Tief mit k Kerzen links und rechts. Bekannt erst am Schluss
 *  der k-ten Kerze danach (knownIdx) – im Replay nur zeigen, wenn knownIdx ≤ Uhr. Reiner Kontext, nie Auslöser. */
export function swings(bars: Pick<PoiBar, "high" | "low">[], k = 2): { idx: number; knownIdx: number; kind: "H" | "L"; price: number }[] {
  const out: { idx: number; knownIdx: number; kind: "H" | "L"; price: number }[] = [];
  for (let i = k; i + k < bars.length; i++) {
    let hi = true, lo = true;
    for (let j = 1; j <= k; j++) {
      if (!(bars[i].high > bars[i - j].high && bars[i].high >= bars[i + j].high)) hi = false;
      if (!(bars[i].low < bars[i - j].low && bars[i].low <= bars[i + j].low)) lo = false;
    }
    if (hi) out.push({ idx: i, knownIdx: i + k, kind: "H", price: bars[i].high });
    if (lo) out.push({ idx: i, knownIdx: i + k, kind: "L", price: bars[i].low });
  }
  return out;
}

/** Struktur-Label je Swing (HH/LH bzw. HL/LL gegenüber dem vorigen Swing gleicher Art). */
export function structureLabels(sw: ReturnType<typeof swings>): (ReturnType<typeof swings>[number] & { label: string })[] {
  let lastH: number | null = null, lastL: number | null = null;
  return sw.map((s) => {
    let label: string;
    if (s.kind === "H") { label = lastH == null ? "H" : s.price > lastH ? "HH" : "LH"; lastH = s.price; }
    else { label = lastL == null ? "L" : s.price > lastL ? "HL" : "LL"; lastL = s.price; }
    return { ...s, label };
  });
}
