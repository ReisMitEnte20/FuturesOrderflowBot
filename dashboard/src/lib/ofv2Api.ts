// Client für Smart Orderflow V2 – Adaptive POI Trader (/api/backtest/ofv2). Regeln vor dem Lauf festgelegt: docs/SMART_ORDERFLOW_V2_RULES.md.
// Reine Hilfsfunktionen (Zonen zur Uhr, 5m-Synchronisation, Regime-Abschnitte) sind ohne DOM mit node --test prüfbar. Nur Simulation – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { NyPocCost, NyPocDayRow, NyPocMetrics, NyPocMonteCarlo, NyPocPeriodRow, NyPocSelectionBias, NyPocTrade } from "./nypocApi.ts";

export type OfV2AccountKey = "Beide" | "London" | "NewYork";
export const OFV2_ACCOUNTS: { key: OfV2AccountKey; label: string }[] = [
  { key: "Beide", label: "London + New York" }, { key: "London", label: "London" }, { key: "NewYork", label: "New York" },
];
export const REGIMES = ["Bullischer Trend", "Bärischer Trend", "Seitwärtsmarkt", "Volatilitätsausbruch", "Unklarer Markt"] as const;
/** Feste Farbe je Regime (folgt dem Regime, nie dem Rang). */
export const REGIME_COLOR: Record<string, string> = {
  "Bullischer Trend": "#3cf0a0", "Bärischer Trend": "#f0566a", "Seitwärtsmarkt": "#22b8f0", "Volatilitätsausbruch": "#f0c35a", "Unklarer Markt": "#6b8399",
};
export const STRATEGY_LABEL: Record<string, string> = {
  S1: "S1 NY POC Reaction", S2: "S2 Absorption Trap", S3: "S3 Trend Continuation", S4: "S4 Breakout Acceptance", Router: "Router", Portfolio: "Portfolio",
};
export const INDICATOR_NAMES = ["Heavy Absorption", "HVN in der Zone", "Stacked Imbalance", "Delta", "Delta-Divergenz", "CVD-Divergenz", "Delta-Flip", "Volumenspitze", "Exhaustion", "Aggressiv ohne Fortschritt", "Momentum-Shift"];

export interface OfV2Side { n: number; net: number; expectancy: number | null; winRate: number | null; profitFactor: number | null }
export interface OfV2Account { key: OfV2AccountKey; label: string; sessions: number; trades: number; tradesPerSession: number | null; metrics: NyPocMetrics }
export interface OfV2Criterion { name: string; pass: boolean; text: string }
export interface OfV2Window { key: string; trades: number; net: number }
export interface OfV2Cell {
  id: string; no: number; label: string; strategy: string; group: string; exit: string; signals: number; accounts: OfV2Account[]; grossNet: number; feesTotal: number;
  slippageTotal: number; costStress: NyPocCost[]; flatCostNet: number; withoutBestDays: Record<string, number>; monthly: NyPocPeriodRow[]; thirds: OfV2Window[];
  rolling3M: OfV2Window[]; long: OfV2Side; short: OfV2Side; skips: Record<string, number>; profitConcentration: number | null; byRegime: Record<string, OfV2Side>;
  daily: NyPocDayRow[]; rawP: number; holmP: number; historyBonferroniP: number; criteria: OfV2Criterion[]; convincing: boolean; corrV1: number | null;
}
export interface OfV2ExitRow { config: string; exit: string; label: string; n: number; net: number; expectancy: number | null; winRate: number | null; profitFactor: number | null; avgGivebackR: number | null; ambiguous: number; skipped: number }
export interface OfV2ExitSeq { config: string; exit: string; trades: number; net: number; profitFactor: number | null; maxDrawdown: number; expectancy: number | null }
export interface OfV2Excursion { config: string; n: number; avgMfeR: number | null; avgMaeR: number | null; medianMfeR: number | null; reachPct: (number | null)[]; medianMinutes: (number | null)[]; trailLostWinners: number; trailPreventedLosses: number; avgGivebackV1R: number | null }
export interface OfV2RegimeValue { base: string; filtered: string; baseSeq: OfV2Side; filteredSeq: OfV2Side; baseMaxDd: number; filteredMaxDd: number; excluded: OfV2Side }
export interface OfV2Bucket { group: string; key: string; side: OfV2Side }
export interface OfV2IndicatorRow { strategy: string; indicator: string; name: string; yes: OfV2Side; no: OfV2Side; notAvailable: number; difference: number | null }
export interface OfV2RiskRow { scenario: string; config: string; description: string; trades: number; net: number; maxDrawdown: number; profitFactor: number | null; maxContracts: number; skips: Record<string, number> }
export interface OfV2Sensitivity { parameter: string; value: string; config: string; trades: number; net: number; profitFactor: number | null }
export interface OfV2ConfigInfo { id: string; no: number; label: string; strategy: string; group: string; exit: string }
export interface OfV2Run {
  runId: string; createdUtc: string; strategy: string; rulesDoc: string; frozenAt: string; standard: boolean; feePerSide: number; slippageTicks: number; tickSize: number; pointValue: number;
  from: string; to: string;
  coverage: { sessions: number; london: number; newYork: number; signals: number; missingFootprintMinutes: number; zones: number; regimeMinutes: Record<string, number>; notEvaluable: Record<string, number> };
  configs: OfV2ConfigInfo[]; cells: OfV2Cell[]; monteCarlo: Record<string, NyPocMonteCarlo>; exits: OfV2ExitRow[]; exitPortfolio: OfV2ExitSeq[]; excursions: OfV2Excursion[];
  regimeValue: OfV2RegimeValue[]; poi: OfV2Bucket[]; indicators: OfV2IndicatorRow[]; risk: OfV2RiskRow[]; sensitivity: OfV2Sensitivity[]; multipleTesting: NyPocSelectionBias;
  historyCells: number; v1Check: string; selected: OfV2Cell | null; unavailable: string[]; notes: string[];
}
export interface OfV2RunSummary { runId: string; createdUtc: string; period: string; standard: boolean; best: string; bestNet: number; signals: number; convincing: number }
export interface OfV2Config {
  strategy: string; rulesDoc: string; frozenAt: string; configs: OfV2ConfigInfo[]; exits: { id: string; label: string }[]; running: boolean; instrument: string;
  feePerSide: number; slippageTicks: number; feeIsExample: boolean; tickSize: number; pointValue: number;
}
export type OfV2Decision = "gehandelt" | "Regime-Filter" | "Priorität" | "verworfen";
export interface OfV2JournalRow {
  id: number; strategy: string; variant: string; session: string; day: string; side: "Long" | "Short"; decidedAt: string; regime: string; priority: number; sources: number;
  zone: string; decision: OfV2Decision; reason: string; net: number | null; exitReason: string | null; whatIf: number | null;
}
export interface OfV2Journal { total: number; counts: Partial<Record<OfV2Decision, number>>; offset: number; rows: OfV2JournalRow[] }
export interface V2Zone { id: string; dynamic: boolean; low: number; high: number; priority: number; types: string[]; sources: string[]; members: number; createdAt: string | null; firstAvailable: string | null; priorTouches: number; priorReactions: number; bestPriorReaction: number | null; priorBreaks: number; invalidatedAt: string | null; invalidReason: string | null; oppDistance: number | null }
export interface OfItem { key: string; name: string; status: "ja" | "nein" | "n. a."; value: string | null; direction: string; origin: string; knownAt: string }
export interface OfV2Signal { id: number; strategy: string; variant: string; session: string; day: string; long: boolean; bar: number; decidedAt: string; refPrice: number; stop: number; oppTarget: number | null; regime: string; zone: V2Zone; of: string; gap: boolean }
export interface OfV2Bar { t: string; open: number; high: number; low: number; close: number; volume: number | null; delta: number | null; cvd: number | null; vwap: number | null; sd: number | null; devPoc: number | null; devVah: number | null; devVal: number | null; regime: string; rows: [number, number, number][] | null }
export interface OfV2Five { t: string; close: string; open: number; high: number; low: number; closePx: number; volume: number | null }
export interface OfV2RegimeState { regime: string; asOf: string | null; atr5: number | null; structure: number | null; slope: number | null; dist: number | null; pocShift: number | null; orHigh: number | null; orLow: number | null; relVol: number | null; relVolume: number | null; bullPoints: number; bearPoints: number; rangePoints: number }
export interface OfV2ReplayZone { id: string; createdBar: number; invalidBar: number | null; low: number; high: number; hvn: boolean; lvn: boolean; priority: number; members: { type: string; label: string; low: number; high: number; knownBar: number }[] }
export interface OfV2StopChange { at: string; effectiveFrom: string; from: number; to: number; text: string }
export interface OfV2Replay {
  config: string; signal: OfV2Signal; trade: NyPocTrade | null; session: string; day: string; grid: number; tick: number; startUtc: string; endUtc: string; closeOutUtc: string;
  exitLabel: string; consistent: boolean; facts: { name: string; text: string; result: string }[]; orderflow: OfItem[]; zone: V2Zone; stopChanges: OfV2StopChange[];
  ticksAvailable: boolean; bars: OfV2Bar[]; fives: OfV2Five[]; regimes: OfV2RegimeState[]; swings: { bar: number; high: boolean; price: number; confirmBar: number }[];
  ha: { bar: number; side: string; price: number; volume: number }[]; zones: OfV2ReplayZone[]; unavailable: string[];
}
export interface OfV2StartRequest { from?: string | null; to?: string | null; sessions?: string | null; slippageTicks?: number | null; config?: string | null; exit?: string | null; risk?: string | null; contracts?: number | null }

const BASE = apiUrl("/api/backtest/ofv2");
async function body<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) {
    let msg = `${what}: HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = `${what}: ${j.error}`; } catch { /* kein JSON */ }
    throw new Error(msg);
  }
  return (await r.json()) as T;
}
const enc = encodeURIComponent;

export const ofv2Api = {
  config: (signal?: AbortSignal) => fetch(`${BASE}/config`, { signal }).then((r) => body<OfV2Config>(r, "V2-Konfiguration")),
  runs: (signal?: AbortSignal) => fetch(`${BASE}/runs`, { signal }).then((r) => body<OfV2RunSummary[]>(r, "V2-Läufe")),
  run: (id: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${enc(id)}`, { signal }).then((r) => body<OfV2Run>(r, "V2-Lauf")),
  trades: (id: string, config: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${enc(id)}/trades?config=${enc(config)}`, { signal }).then((r) => body<NyPocTrade[]>(r, "Trades")),
  journal: (id: string, config: string, opts: { kind?: string; account?: string; offset?: number; limit?: number }, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${enc(id)}/journal?config=${enc(config)}${opts.kind ? `&kind=${enc(opts.kind)}` : ""}${opts.account ? `&account=${enc(opts.account)}` : ""}&offset=${opts.offset ?? 0}&limit=${opts.limit ?? 200}`, { signal })
      .then((r) => body<OfV2Journal>(r, "Journal")),
  replay: (id: string, config: string, signal: number, abort?: AbortSignal) =>
    fetch(`${BASE}/runs/${enc(id)}/replay?config=${enc(config)}&signal=${signal}`, { signal: abort }).then((r) => body<OfV2Replay>(r, "Replay")),
  start: (req: OfV2StartRequest) => fetch(`${BASE}/run`, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(req) }).then((r) => body<{ runId: string }>(r, "Start")),
};

// ------------------------------------------------------------------ reine Hilfsfunktionen

export const cellOf = (run: OfV2Run, id: string) => run.cells.find((c) => c.id === id) ?? run.cells[0];
export const accOf = (c: OfV2Cell, key: OfV2AccountKey) => c.accounts.find((a) => a.key === key) ?? c.accounts[0];

/** Zonen, die zur Uhr (Kerze idx geschlossen) bekannt und gültig sind; Grenzen nur aus Mitgliedern, die bis dahin bekannt waren. */
export function zonesAt(zones: OfV2ReplayZone[], idx: number): (OfV2ReplayZone & { knownLow: number; knownHigh: number })[] {
  const out: (OfV2ReplayZone & { knownLow: number; knownHigh: number })[] = [];
  for (const z of zones) {
    if (z.createdBar > idx || (z.invalidBar != null && z.invalidBar <= idx)) continue;
    const ms = z.members.filter((m) => m.knownBar <= idx);
    if (!ms.length) continue;
    out.push({ ...z, knownLow: Math.min(...ms.map((m) => m.low)), knownHigh: Math.max(...ms.map((m) => m.high)) });
  }
  return out;
}

/** Anzahl der 5m-Kerzen, die zur Uhr (ms, Schluss der aktuellen 1m-Kerze) geschlossen sind – synchronisiert 5m mit 1m. */
export function fivesClosedAt(fives: Pick<OfV2Five, "close">[], clockMs: number): number {
  let n = 0;
  for (const f of fives) { if (Date.parse(f.close) <= clockMs) n++; else break; }
  return n;
}

/** Zusammenhängende Regime-Abschnitte bis zur Uhr (für das Band unter dem Chart). */
export function regimeSegments(regimes: Pick<OfV2Bar, "regime">[], idx: number): { from: number; to: number; regime: string }[] {
  const out: { from: number; to: number; regime: string }[] = [];
  for (let i = 0; i <= Math.min(idx, regimes.length - 1); i++) {
    const r = regimes[i].regime;
    if (out.length && out[out.length - 1].regime === r) out[out.length - 1].to = i;
    else out.push({ from: i, to: i, regime: r });
  }
  return out;
}

/** Orderflow-Status eines Journalsignals aus dem 11-stelligen Code (j/n/-). */
export function ofStatus(code: string, i: number): "ja" | "nein" | "n. a." {
  const c = code[i];
  return c === "j" ? "ja" : c === "n" ? "nein" : "n. a.";
}

/** Urteil einer Konfiguration aus den vorab festgelegten Kriterien – nie geschönt. */
export function verdict(c: OfV2Cell): { ok: boolean; failed: string[] } {
  const failed = c.criteria.filter((x) => !x.pass).map((x) => x.name);
  return { ok: failed.length === 0 && c.criteria.length > 0, failed };
}

/** Beste Konfiguration nach Netto (gemeinsames Konto) unter denen mit ≥ minTrades – nur zur Anzeige, keine Auswahl im Sinne des Plans. */
export function bestCell(run: OfV2Run, minTrades = 30): OfV2Cell | null {
  const xs = run.cells.filter((c) => accOf(c, "Beide").metrics.trades >= minTrades);
  return xs.length ? xs.reduce((a, b) => (accOf(b, "Beide").metrics.net > accOf(a, "Beide").metrics.net ? b : a)) : null;
}
