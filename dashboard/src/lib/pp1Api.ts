// POI-Pullback V1 – Minutenpfad (docs/POI_PULLBACK_V1_RULES.md): Typen und API. Nur gespeicherte Simulationswerte, keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { PpCase, PpAbsorption } from "./mtfApi.ts";

export interface PpmRow {
  caseId: number; day: string; session: string; direction: string; situation: string; zones: string; contactAt: string; breakAt: string | null; triggerLine: number | null;
  lastCounterHigh: number | null; counters: number; lastCounterDelta: number | null; deltaAtBreak: number | null; deltaRequired: number | null; deltaResult: string; absorptionResult: string;
  fullEvaluable: boolean; fullSignal: boolean; divergence: boolean | null; entryAt: string | null; entry: number | null; stop: number | null; stopTicks: number | null; target: number | null;
  exitKind: string | null; exitAt: string | null; exit: number | null; net1: number | null; net2: number | null; ambiguous: boolean; skip: string | null; status: string; endReason: string | null; sentence: string;
}
export interface PpmFunnel { step: string; count: number; note: string }
export interface PpmCompare { model: string; trades: number; wins: number; losses: number; net1: number; avgPerTrade: number; maxDrawdown: number; net2: number }
export interface PpmRun {
  runId: string; createdUtc: string; rule: string; version: string; tickSize: number; pointValue: number; feePerSide: number; feeSource: string; sessions: number; sessionsWithFootprint: number;
  missing: string[]; funnel: PpmFunnel[]; comparison: PpmCompare[]; breaks: PpmRow[]; nearMisses: PpmRow[]; droppedWinners: number[]; droppedLosers: number[]; model: string; assumption: string;
}
export interface PpmRunSummary { runId: string; createdUtc: string; sessions: number; breaks: number; fullSignals: number; netBaseline: number; netFull: number }
export interface PpmBar { t: string; open: number; high: number; low: number; close: number; vwap: number | null; delta: number | null }
export interface PpmZone { label: string; lower: number; upper: number }
/** markers/zones/reproduced werden beim Abruf aus einer Wiederholung der Session ergänzt (nicht gespeichert). */
export interface PpmSessionDoc { day: string; session: string; bars: PpmBar[]; cases: PpCase[]; rows: PpmRow[]; track: string;
  markers?: PpAbsorption[] | null; zones?: (PpmZone[] | null)[] | null; reproduced?: boolean | null; reproNote?: string | null }

const BASE = apiUrl("/api/backtest/ofv2/pp1");
async function j<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) { let m = `${what} -> HTTP ${r.status}`; try { const e = await r.json(); if (e?.error) m += `: ${e.error}`; } catch { /* */ } throw new Error(m); }
  return (await r.json()) as T;
}
export const pp1Api = {
  runs: async () => j<PpmRunSummary[]>(await fetch(`${BASE}/runs`), "Läufe"),
  get: async (id: string, s?: AbortSignal) => j<PpmRun>(await fetch(`${BASE}/runs/${encodeURIComponent(id)}`, { signal: s }), "Lauf"),
  session: async (id: string, day: string, session: string, s?: AbortSignal) =>
    j<PpmSessionDoc>(await fetch(`${BASE}/runs/${encodeURIComponent(id)}/session?${new URLSearchParams({ day, session })}`, { signal: s }), "Session"),
};

/** Index der 1m-Kerze, die bei `at` (ISO) gerade schließt bzw. läuft. */
export function barAt(bars: { t: string }[], at: string | null): number {
  if (!at || bars.length === 0) return 0;
  const t = Date.parse(at);
  for (let i = 0; i < bars.length; i++) if (Date.parse(bars[i].t) + 60_000 >= t) return i;
  return bars.length - 1;
}
