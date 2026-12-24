// Client für gespeicherte Strategiesuchen und Monte Carlo auf gespeicherten Trades (/api/backtest/strategy-search, /api/backtest/robustness).
// Nur lesen bzw. auf gespeicherten Ergebnissen rechnen – keine neuen Backtests, keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { SimulationResult } from "./backtestingApi.ts";

export interface SearchRunSummary {
  runId: string; createdUtc: string; favorite: string | null; configs: number; daysPerSessionPeriod: Record<string, number>;
  periods: Record<string, string>; feePerSide: number; slippageTicks: number; devTrades: number; devNetBest: number; devBestConfig: string;
}
export interface SearchFigures {
  days: number; trades: number; net: number; avgNet: number | null; profitFactor: number | null; maxDrawdown: number; longestLosingStreak: number;
  wins: number; ambiguous: number; oppositeSignalExits: number; netWithoutBestDay: number | null; bestDay: string | null; bestDayNet: number | null; netWithoutBestTrade: number | null;
}
export interface SearchCellView {
  configId: string; label: string; session: string; period: string; slippageTicks: number; figures: SearchFigures;
  invalidStopSkips: number; missedEntrySkips: number; shadowMismatch: number;
}
export interface SearchRunView { summary: SearchRunSummary; freeze: string; dataNote: string; selectionLog: string[]; notes: string[]; cells: SearchCellView[]; }
export interface SearchTrade { index: number; day: string; side: string; entryUtc: string; entry: number; exitUtc: string; exit: number; stop: number; target: number; net: number; exit_: string; ambiguous: boolean; }

export interface McScope { kind: "mtf" | "session" | "search" | "ofv" | "genesis"; runId: string; config?: string | null; session?: string | null; period?: string | null; }
export interface StoredMonteCarlo {
  key: string; kind: string; runId: string; scope: string; createdUtc: string; trades: number; originalNet: number; originalMaxDrawdown: number;
  initialCapital: number; methods: SimulationResult[]; notes: string[];
}

const BASE = apiUrl("/api/backtest");
const qs = (s: McScope) => {
  const p = new URLSearchParams({ kind: s.kind, runId: s.runId });
  for (const k of ["config", "session", "period"] as const) if (s[k]) p.set(k, s[k]!);
  return p.toString();
};
async function body<T>(r: Response, what: string): Promise<T> {
  if (r.ok) return (await r.json()) as T;
  let msg = `${what}: HTTP ${r.status}`;
  try { const j = await r.json(); if (j?.error) msg = j.error; } catch { /* Text ohne JSON */ }
  throw new Error(msg);
}

export const robustnessApi = {
  searchRuns: async (signal?: AbortSignal) => body<SearchRunSummary[]>(await fetch(`${BASE}/strategy-search/runs`, { signal }), "Strategiesuchen"),
  searchRun: async (id: string, signal?: AbortSignal) => body<SearchRunView>(await fetch(`${BASE}/strategy-search/runs/${encodeURIComponent(id)}`, { signal }), "Strategiesuche"),
  searchTrades: async (id: string, config: string, session: string, period: string, slippage?: number | null, signal?: AbortSignal) => {
    const p = new URLSearchParams({ config, session, period });
    if (slippage != null) p.set("slippage", String(slippage));
    return body<SearchTrade[]>(await fetch(`${BASE}/strategy-search/runs/${encodeURIComponent(id)}/trades?${p}`, { signal }), "Trades");
  },
  /** Vorhandenes Ergebnis oder null (noch nicht berechnet). */
  monteCarlo: async (s: McScope, signal?: AbortSignal): Promise<StoredMonteCarlo | null> => {
    const r = await fetch(`${BASE}/robustness/montecarlo?${qs(s)}`, { signal });
    if (r.status === 204 || r.status === 404) return null;
    return body<StoredMonteCarlo>(r, "Monte Carlo");
  },
  computeMonteCarlo: async (s: McScope) => body<StoredMonteCarlo>(await fetch(`${BASE}/robustness/montecarlo?${qs(s)}`, { method: "POST" }), "Monte Carlo"),
};
