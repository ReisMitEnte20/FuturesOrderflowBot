// Variantenstudie X30 (docs/LUCID_X30_REGISTER.md): Signal × Ausstieg × Größe × eigener Tagesstopp, Auswahl auf Entwicklung, Prüfung ab 01.08.
// Typen, API und reine Hilfsfunktionen. Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { apiUrl } from "./apiBase.ts";

export interface XRow { key: string; label: string; slip: number; h: number; part: string; n: number; passed: number; lost: number; blocked: number; open: number;
  worstDay: number; netMedian: number; medianPassCal: number | null; trades: number; dayStopSkips: number; fundedObservable: number; payout: number; fundedLost: number; uncertain: number }
export interface XScore { key: string; label: string; score: number; passed: number; lost: number; blocked: number; worstDay: number }
export interface X30Run {
  runId: string; createdUtc: string; variants: number; checks: { name: string; expected: string; actual: string; ok: boolean }[]; notes: string[]; limits: string[];
  devStarts30: number; testStarts30: number; rows: XRow[]; scores: XScore[]; selected: string; final: XRow[]; criteria: { text: string; value: string; ok: boolean }[];
  candidate: boolean; verdict: string; sentences: string[]; dayStopExample: string[]; seconds: number;
  config: { dayStops: number[]; slipTicks: number[]; stressSlip: number; horizons: number[]; devEndsBy: string; testStartsFrom: string; exits: string[]; sizes: { key: string }[] };
}
export interface X30RunSummary { runId: string; createdUtc: string; verdict: string; selected: string }

const base = () => apiUrl("/api/backtest/ofv2/x30");
async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(url, { signal });
  if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
  return r.json() as Promise<T>;
}
export const x30Api = {
  runs: (signal?: AbortSignal) => getJson<X30RunSummary[]>(`${base()}/runs`, signal),
  run: (id: string, signal?: AbortSignal) => getJson<X30Run>(`${base()}/runs/${encodeURIComponent(id)}`, signal),
};

export function xRow(rows: XRow[], key: string, slip: number, h: number, part: string): XRow | undefined {
  return rows.find((r) => r.key === key && r.slip === slip && r.h === h && r.part === part);
}

/** „bestanden / verloren / festgefahren von N“. */
export function plbN(r: XRow | undefined): string {
  return r ? `${r.passed} / ${r.lost} / ${r.blocked} von ${r.n}` : "–";
}

/** Mittel einer Dimension (z. B. Ausstieg „-E1-“) über alle Varianten: Pässe, verloren, festgefahren (alle Starts). */
export function dimMean(rows: XRow[], token: string, slip: number, h: number): { passed: number; lost: number; blocked: number } {
  const l = rows.filter((r) => r.part === "alle" && r.slip === slip && r.h === h && `-${r.key}-`.includes(`-${token}-`));
  const m = (f: (r: XRow) => number) => (l.length ? Math.round((10 * l.reduce((a, r) => a + f(r), 0)) / l.length) / 10 : 0);
  return { passed: m((r) => r.passed), lost: m((r) => r.lost), blocked: m((r) => r.blocked) };
}

export const REF_NAMES: Record<string, string> = { "A-E0-F3-D0": "A/R0 (V1, 3 MNQ)", "B-E0-F3-D0": "B/R0 (V1 + OIP-P, 3 MNQ)", "B-E0-R450-D0": "B/R2 (V1 + OIP-P, ≤ 450 USD)" };
