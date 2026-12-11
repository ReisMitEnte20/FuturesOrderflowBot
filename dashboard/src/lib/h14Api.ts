// H14 (docs/LUCID_H14_REGISTER.md): vier neue Marktverhalten (H1–H4) mit Walk-Forward gegen A/R0 und B/R0, LucidFlex 50K 7/14/21/30 Kalendertage.
// Typen, API und reine Hilfsfunktionen. Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { L21Replay } from "./l21Api.ts";

export interface H14Check { name: string; expected: string; actual: string; ok: boolean }
export interface H14Criterion { text: string; value: string; ok: boolean }
export interface H14Stat { key: string; slip: number; scope: string; trades: number; days: number; net: number; pf: number | null; perTrade: number; winRate: number; maxDd: number;
  netNoBest: number; maxOpenUsd: number; profitDaysNoV1: number; bySession: Record<string, number>; byTime: Record<string, number>; byMonth: Record<string, number> }
export interface H14Decomp { cfg: string; control: string; slip: number; shared: number; sharedPerTrade: number; onlyCfg: number; onlyCfgPerTrade: number; onlyControl: number; onlyControlPerTrade: number }
export interface H14Wf { idea: string; month: string; chosen: string | null; active: boolean; why: string }
export interface H14Row { model: string; label: string; slip: number; h: number; n: number; notObservable: number; passed: number; lost: number; blocked: number; open: number;
  extraVsA: number; droppedVsA: number; extraVsB: number; droppedVsB: number; uniqueDecisiveDays: number; decisiveDays: { day: string; count: number }[]; gapMedian: number | null;
  medianPassCal: number | null; netMedian: number; uncertain: number; trades: number; fundedObservable: number; payout: number; fundedLost: number; fundedOpen: number; fundedNotObservable: number }
export interface H14Link { kind: string; day: string; session: string; text: string }
export interface H14Run {
  runId: string; createdUtc: string; feePerSide: number; sessions: number; firstDay: string; lastDay: string; checks: H14Check[]; limits: string[]; notes: string[];
  coverage: Record<string, number>; fixed: H14Stat[]; decomp: H14Decomp[]; wf: H14Wf[]; streams: H14Stat[]; gates: { idea: string; slip: number; pass: boolean; criteria: H14Criterion[] }[];
  accountIdeas: string[]; anyQualified: boolean; bestModel: string; rows: H14Row[]; sizeRows: H14Row[]; selection: H14Criterion[]; candidate: boolean; verdict: string;
  removal: string[]; pairs: { kind: string; start: string; text: string }[]; links: H14Link[]; sentences: string[]; seconds: number;
  config: { evalStart: string; horizons: number[]; slipTicks: number[] };
}
export interface H14RunSummary { runId: string; createdUtc: string; verdict: string }

const base = () => apiUrl("/api/backtest/ofv2/h14");
async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(url, { signal });
  if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
  return r.json() as Promise<T>;
}
const enc = encodeURIComponent;
export const h14Api = {
  runs: (signal?: AbortSignal) => getJson<H14RunSummary[]>(`${base()}/runs`, signal),
  run: (id: string, signal?: AbortSignal) => getJson<H14Run>(`${base()}/runs/${enc(id)}`, signal),
  replay: (id: string, day: string, session: string, signal?: AbortSignal) => getJson<L21Replay>(`${base()}/runs/${enc(id)}/replay?day=${enc(day)}&session=${enc(session)}`, signal),
};

/** Kopftabelle: A/R0, B/R0 und die Modelle der besten neuen Idee (allein und mit V1) in dieser Reihenfolge. */
export function headModels(run: H14Run): string[] {
  const best = run.bestModel; const idea = best.replace(/^V?N-/, "");
  return ["A-R0", "B-R0", `N-${idea}`, `VN-${idea}`].filter((m, i, a) => a.indexOf(m) === i && run.rows.some((r) => r.model === m));
}

export function rowOf14(run: H14Run, model: string, slip: number, h: number): H14Row | undefined {
  return run.rows.find((r) => r.model === model && r.slip === slip && r.h === h) ?? run.sizeRows.find((r) => r.model === model && r.slip === slip && r.h === h);
}

/** „bestanden · verloren · blockiert“ als kurzer Text. */
export function plb(r: H14Row | undefined): string {
  return r ? `${r.passed} · ${r.lost} · ${r.blocked}` : "–";
}

/** Freigegebene Walk-Forward-Monate je Idee („0 von 8“). */
export function wfActive(run: H14Run, idea: string): string {
  const l = run.wf.filter((w) => w.idea === idea);
  return `${l.filter((w) => w.active).length} von ${l.length}`;
}

/** Replay-Schlüssel „Tag|Session“. */
export const linkKey = (l: { day: string; session: string }) => `${l.day}|${l.session}`;
