// Eval30 (docs/LUCID_EVAL30_FREEZE.md): sechs Kombinationen A/B × R0/R1/R2 auf identischen 30-Kalendertage-Fenstern, LucidFlex 50K (primär) und LucidPro 50K
// (separat). Typen, API und reine Hilfsfunktionen. Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { LucidProfile } from "./lucidApi.ts";
import type { L21Account } from "./l21Api.ts";

export interface E30ModelDef { key: string; signal: string; risk: string; contracts: number; budget: number }
export interface E30DayCount { day: string; count: number }
export interface E30Row {
  product: string; model: string; slip: number; n: number; passBy: Record<string, number>; lost: number; openTradable: number; blocked: number; medianPassCal: number | null;
  netMedian: number; maxDdMedian: number; maxDdMax: number; dllDays: number; startsWithDll: number; targetNoConsistency: number; uncertain: number; passBest: number; passWorst: number;
  lostBest: number; lostWorst: number; trades: number; maxQty: number; medianQty: number | null; riskSkips: number; skipCodes: Record<string, number>; fundedObservable: number;
  payoutReached: number; fundedLostBefore: number; fundedOpen: number; fundedNotObserved: number; examplePass: string | null; exampleFail: string | null; exampleFailKind: string | null;
  passDays: E30DayCount[]; lostDays: E30DayCount[]; passMonths: E30DayCount[];
}
export interface E30Pair {
  product: string; model: string; slip: number; n: number; addPass: number; lostToPass: number; passToLost: number; openToLost: number; stillOpen: number; passToOpen: number;
  lostToOpen: number; samePass: number; sameLost: number; addLost: number; addBlocked: number; addUnable: number; addPassStarts: string[]; addLostStarts: string[];
  topDays: E30DayCount[]; distinctDecisiveDays: number; topShare: number; addLostDays: E30DayCount[];
}
export interface E30Answer { product: string; candidate: string | null; model: string; addPass1: number; addLost1: number; addUnable1: number; addPass2: number; addLost2: number;
  addUnable2: number; driver: string; text: string; conflict: string }
export interface E30Run {
  runId: string; createdUtc: string; sourceRun: string;
  config: { frozenAt: string; feePerSideUsd: number; plannedSlipTicks: number; slipTicks: number[]; horizon: number; milestones: number[]; maxContracts: number; fundedObsDays: number;
    models: E30ModelDef[]; dataGaps: { day: string; session: string }[] };
  profiles: Record<string, LucidProfile & { product?: string; source: string; note?: string }>; tickSize: number; pointValue: number; days: number; firstDay: string; lastDay: string;
  possibleStarts: number; observable: number; excluded: Record<string, number>; checks: { name: string; expected: string; actual: string; ok: boolean }[]; limitations: string[];
  coverage: Record<string, number>; rows: E30Row[]; pairs: E30Pair[]; answers: E30Answer[]; notes: string[]; seconds: number;
}
export interface E30RunSummary { runId: string; createdUtc: string; headline: string }
export interface E30Outcome { start: string; eval: string; evalBest: string; evalWorst: string; passDay: string | null; passCal: number | null; blocked: boolean; blockReason: string | null;
  net: number; maxDd: number; dllDays: number; trades: number; supplement: number; maxQty: number; riskSkips: number; consistencyPending: boolean; decisiveDay: string | null;
  decisiveNet: number; funded: string; firstPayoutDay: string | null; lostDay: string | null }

const base = () => apiUrl("/api/backtest/ofv2/e30");
async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(url, { signal });
  if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
  return r.json() as Promise<T>;
}
const enc = encodeURIComponent;
export interface E30AccountKey { product: string; model: string; start: string; slip?: number; mode?: string }
/** Kontoabfrage: Standardwerte (1 Tick, offen sicher) weggelassen. */
export function accountQuery30(k: E30AccountKey): string {
  const p = new URLSearchParams({ product: k.product, model: k.model, start: k.start });
  if (k.slip != null && k.slip !== 1) p.set("slip", String(k.slip));
  if (k.mode && k.mode !== "OpenSure") p.set("mode", k.mode);
  return p.toString();
}
export const e30Api = {
  runs: (signal?: AbortSignal) => getJson<E30RunSummary[]>(`${base()}/runs`, signal),
  run: (id: string, signal?: AbortSignal) => getJson<E30Run>(`${base()}/runs/${enc(id)}`, signal),
  outcomes: (id: string, product: string, model: string, slip: number, signal?: AbortSignal) =>
    getJson<E30Outcome[]>(`${base()}/runs/${enc(id)}/outcomes?product=${enc(product)}&model=${enc(model)}&slip=${slip}`, signal),
  account: (id: string, k: E30AccountKey, signal?: AbortSignal) => getJson<L21Account>(`${base()}/runs/${enc(id)}/account?${accountQuery30(k)}`, signal),
  start: async (): Promise<{ runId: string }> => {
    const r = await fetch(`${base()}/run`, { method: "POST" });
    if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
    return r.json();
  },
};

export const rowOf30 = (run: E30Run, product: string, model: string, slip: number) =>
  run.rows.find((r) => r.product === product && r.model === model && r.slip === slip) ?? null;
export const pairOf30 = (run: E30Run, product: string, model: string, slip: number) =>
  run.pairs.find((p) => p.product === product && p.model === model && p.slip === slip) ?? null;

/** „A/R2“ aus „A-R2“; Beschreibung je Kombination. */
export const modelName = (key: string) => key.replace("-", "/");
/** Klartext für Einsteiger: was die Kombination tut (Signal + Größe). */
export function plainModel(m: E30ModelDef): string {
  const sig = m.signal === "A" ? "Nur NY POC V1" : "NY POC V1 plus Opening-Impulse-Pullback (OIP-P) an Tagen ohne V1-Einstieg";
  return m.risk === "R0" ? `${sig}. Immer ${m.contracts} MNQ.` : `${sig}. Größe so gewählt, dass ein Stop geplant höchstens ${m.budget} USD kostet (real kann es durch Slippage mehr sein; kein Tageslimit außer Lucid 1.200).`;
}

/** Anteile für den Balken: bestanden / offen / festgefahren / verloren (Summe = Starts). */
export function outcomeParts(r: E30Row): { key: "pass" | "open" | "blocked" | "lost"; label: string; n: number }[] {
  return [
    { key: "pass", label: "bestanden", n: r.passBy["30"] ?? 0 }, { key: "open", label: "noch offen", n: r.openTradable },
    { key: "blocked", label: "festgefahren", n: r.blocked }, { key: "lost", label: "verloren", n: r.lost },
  ];
}

export function modelLabel(m: E30ModelDef): string {
  const sig = m.signal === "A" ? "V1" : "V1 + OIP-P";
  return m.risk === "R0" ? `${sig} · ${m.contracts} MNQ fest` : `${sig} · max. ${m.budget} USD je Trade`;
}

/** Spanne der unklaren Intrabar-Reihenfolge: nur anzeigen, wenn günstigster und ungünstigster Ausgang abweichen. */
export function rangeText(main: number, worst: number, best: number): string {
  return worst === best ? String(main) : `${main} (${Math.min(worst, best)}–${Math.max(worst, best)})`;
}

/** Ballung: Anteil der zusätzlichen Pässe auf den drei häufigsten Markttagen als Text, ab 50 % hervorgehoben. */
export function concentration(p: E30Pair): { text: string; short: string; strong: boolean } {
  if (p.addPass === 0) return { text: "–", short: "–", strong: false };
  const top = p.topDays.slice(0, 3).map((d) => `${d.day.slice(8, 10)}.${d.day.slice(5, 7)}. (${d.count})`).join(", ");
  const share = Math.round(p.topShare * 100);
  return { text: `${share} % auf ${Math.min(3, p.topDays.length)} Tagen: ${top} · ${p.distinctDecisiveDays} verschiedene Tage`,
    short: `${share} % · ${top}`, strong: p.topShare >= 0.5 };
}
