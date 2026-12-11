// LIM – V1 Limit- gegen Market-Einstieg (docs/LUCID_LIMIT_REGISTER.md). Typen, API und reine Hilfsfunktionen. Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { apiUrl } from "./apiBase.ts";

export interface LimPair { slip: number; treatment: string; signals: number; both: number; bothDiff: number; bothSameExit: number; bothSameExitDiff: number;
  stopToTarget: number; stopToTargetDiff: number; targetToStop: number; targetToStopDiff: number; otherChange: number; otherChangeDiff: number; targetShifted: number;
  onlyMarket: number; missedWins: number; missedWinsUsd: number; avoidedLosses: number; avoidedLossesUsd: number; onlyLimit: number; onlyLimitUsd: number; neither: number;
  marketTotal: number; limitTotal: number; perSignal: number; perFilledMarket: number; perFilledLimit: number; fillBarAmbiguous: number; gapSkips: number }
export interface LimSeq { variant: string; slip: number; treatment: string; trades: number; net: number; pf: number | null; winRate: number; maxDd: number; netLondon: number;
  netNy: number; skippedBusy: number; expired: number; perTrade: number }
export interface LimAcc { variant: string; slip: number; treatment: string; h: number; n: number; passed: number; lost: number; blocked: number; open: number; uncertain: number;
  medianPassCal: number | null }
export interface LimRun {
  runId: string; createdUtc: string; feePerSide: number; checks: { name: string; expected: string; actual: string; ok: boolean }[]; pairs: LimPair[]; seq: LimSeq[];
  accounts: LimAcc[]; criteria: { text: string; value: string; ok: boolean }[]; limitWins: boolean; dependsOnTreatment: boolean; verdict: string; sentences: string[];
  notes: string[]; limits: string[]; seconds: number;
  config: { validityMinutes: number; throughTicks: number; slipTicks: number[]; horizons: number[]; contracts: number; limitAt: string };
}
export interface LimRunSummary { runId: string; createdUtc: string; verdict: string }

const base = () => apiUrl("/api/backtest/ofv2/lim");
async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(url, { signal });
  if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
  return r.json() as Promise<T>;
}
export const limApi = {
  runs: (signal?: AbortSignal) => getJson<LimRunSummary[]>(`${base()}/runs`, signal),
  run: (id: string, signal?: AbortSignal) => getJson<LimRun>(`${base()}/runs/${encodeURIComponent(id)}`, signal),
};

export const MARKET = "–";
export const limPair = (r: LimRun, slip: number, t: string) => r.pairs.find((p) => p.slip === slip && p.treatment === t);
export const limSeq = (r: LimRun, v: string, slip: number, t: string) => r.seq.find((x) => x.variant === v && x.slip === slip && x.treatment === t);
export const limAcc = (r: LimRun, v: string, slip: number, t: string, h: number) => r.accounts.find((x) => x.variant === v && x.slip === slip && x.treatment === t && x.h === h);

/** „bestanden / verloren / blockiert / offen von N“. */
export function accText(a: LimAcc | undefined): string {
  return a ? `${a.passed} / ${a.lost} / ${a.blocked} / ${a.open} von ${a.n}` : "–";
}

/** USD mit Vorzeichen (+/−), zwei Nachkommastellen, deutsch. */
export function signedUsd(x: number): string {
  const s = Math.abs(x).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  return x > 0 ? `+${s}` : x < 0 ? `−${s}` : s;
}
