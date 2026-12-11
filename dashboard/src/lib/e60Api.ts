// E60 – dieselben LucidFlex-50K-Konten bis Tag 60 fortgeführt (docs/LUCID_E60_REGISTER.md). Typen, API und reine Hilfsfunktionen.
// Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { apiUrl } from "./apiBase.ts";

export const S_PASSED = "bestanden", S_LOST = "verloren", S_BLOCKED = "zuletzt risikoblockiert", S_OPEN = "offen", S_NODATA = "Daten fehlen";
export const STATUS_ORDER = [S_PASSED, S_LOST, S_BLOCKED, S_OPEN, S_NODATA] as const;

export interface E60Model { key: string; label: string; short: string; kinds: string[]; risk: string; contracts: number; budget: number; extra: boolean }
export interface E60Acc {
  start: string; fair60: boolean; observedTo: string; obsLimit: string | null; status: Record<string, string>; passDay: string | null; passCal: number | null;
  lostDay: string | null; lostCal: number | null; blockReason: string | null; profit30: number; best30: number; required30: number; gap30: number; tradingDays30: number;
  profitEnd: number; bestEnd: number; trades: number; tempLocks: number; decisiveDay: string | null; funded: string; firstPayoutDay: string | null; fundedEnd: string | null;
}
export interface E60Count { n: number; passed: number; lost: number; blocked: number; open: number; noData: number }
export interface E60Row { model: string; slip: number; view: string; h: number; c: E60Count }
export interface E60Transition { model: string; slip: number; view: string; open30: number; passed: number; lost: number; blocked: number; open60: number; noData: number;
  passed3145: number; lost3145: number; blocked3145: number; open45: number; noData45: number; passed4660: number; lost4660: number; blocked4660: number; noData4660: number }
export interface DayCount { day: string; count: number }
export interface E60Extra { model: string; slip: number; view: string; h: number; addPass: number; lostPass: number; addLost: number; addBlocked: number; distinctDays: number;
  topDays: DayCount[]; addPassStarts: string[]; lostPassStarts: string[] }
export interface E60Funded { model: string; slip: number; passed60: number; observable: number; payout: number; lostBefore: number; undecided: number; notObservable: number }
export interface Check { name: string; expected: string; actual: string; ok: boolean }
export interface NaStat { variant: string; slip: number; signals: number; days: number; evalDays: number; notEvaluable: number; net: number; netPerSignal: number; winRate: number;
  netNonV1Days: number; nonV1Days: number; netWithoutTop: number; topDays: DayCount[]; netBefore: number; netFrom: number; maxDd: number; months: Record<string, number>; monthsPositive: number }
export interface NaPair { model: string; slip: number; view: string; h: number; passRef: number; passNew: number; lostRef: number; lostNew: number; blockedRef: number; blockedNew: number;
  addPass: number; lostPass: number; distinctDays: number; topDays: DayCount[]; addPassStarts: string[]; lostPassStarts: string[] }
export interface NaWithout { model: string; slip: number; removedDays: string[]; pass60: number; lost60: number; blocked60: number; passRef60: number; addPass: number }
export interface NaStudy { kind: "NA"; config?: { reference: string }; stage1: NaStat[]; gate1: Check[]; gate1Passed: boolean; pairs: NaPair[]; without: NaWithout[]; selection: Check[]; accepted: boolean; decision: string }
export interface E60Run {
  runId: string; createdUtc: string; sourceRun: string; days: number; firstDay: string; lastDay: string; obsLimitNote: string; starts30: number; fair60: number;
  config: { stichtage: number[]; slipTicks: number[]; horizon: number; reference: string; testFrom: string };
  models: E60Model[]; checks: Check[]; rows: E60Row[]; transitions: E60Transition[]; extras: E60Extra[]; funded: E60Funded[]; accounts: Record<string, E60Acc[]>;
  sentences: string[]; definitions: string[]; notes: string[]; limits: string[]; seconds: number; study?: NaStudy | null;
}
export interface E60RunSummary { runId: string; createdUtc: string; sourceRun: string; headline: string }
export interface LtDay { day: string; phase: string; trades: number; skipped: number; skipReason: string | null; dayStart: number; dayPnl: number; balance: number;
  intradayLow: number; highEod: number; mll: number; dllLevel: number | null; profit: number; bestDay: number; consistencyPct: number | null; required: number; tradingDays: number;
  status: string; event: string | null; breach: string | null }
export interface LtTaken { day: string; phase: string; id: number; kind: string; qty: number; net: number }
export interface E60AccountView { model: string; label: string; slip: number; start: string; acc: E60Acc; days: LtDay[]; taken: LtTaken[]; day30: string; day60: string }

const base = () => apiUrl("/api/backtest/ofv2/e60");
async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(url, { signal });
  if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
  return r.json() as Promise<T>;
}
export const e60Api = {
  runs: (signal?: AbortSignal) => getJson<E60RunSummary[]>(`${base()}/runs`, signal),
  run: (id: string, signal?: AbortSignal) => getJson<E60Run>(`${base()}/runs/${encodeURIComponent(id)}`, signal),
  account: (id: string, model: string, slip: number, start: string, signal?: AbortSignal) =>
    getJson<E60AccountView>(`${base()}/runs/${encodeURIComponent(id)}/account?model=${encodeURIComponent(model)}&slip=${slip}&start=${encodeURIComponent(start)}`, signal),
};

export const e60Row = (r: Pick<E60Run, "rows">, model: string, slip: number, view: string, h: number) =>
  r.rows.find((x) => x.model === model && x.slip === slip && x.view === view && x.h === h)?.c;
export const e60Trans = (r: Pick<E60Run, "transitions">, model: string, slip: number, view: string) =>
  r.transitions.find((x) => x.model === model && x.slip === slip && x.view === view);
export const e60Accs = (r: Pick<E60Run, "accounts">, model: string, slip: number, view: string) =>
  (r.accounts[`${model}|${slip}`] ?? []).filter((a) => view === "alle" || a.fair60);

/** Balkenteile am Stichtag, immer mit Nenner. */
export function statusParts(c: E60Count | undefined): { key: string; label: string; n: number; of: number }[] {
  if (!c) return [];
  return [
    { key: S_PASSED, label: "bestanden", n: c.passed, of: c.n },
    { key: S_LOST, label: "verloren", n: c.lost, of: c.n },
    { key: S_BLOCKED, label: "zuletzt risikoblockiert", n: c.blocked, of: c.n },
    { key: S_OPEN, label: "offen", n: c.open, of: c.n },
    { key: S_NODATA, label: "Daten fehlen", n: c.noData, of: c.n },
  ];
}

/** Was aus den an Tag 30 offenen Konten bis zum Stichtag h (≥ 30) wurde. */
export function afterDay30(accs: E60Acc[], h: number): { key: string; label: string; n: number; of: number; starts: string[] }[] {
  const o = accs.filter((a) => a.status["30"] === S_OPEN);
  const at = (a: E60Acc) => a.status[String(h)] ?? a.status["60"];
  const part = (key: string, label: string) => { const s = o.filter((a) => at(a) === key).map((a) => a.start); return { key, label, n: s.length, of: o.length, starts: s }; };
  return [part(S_PASSED, "nach Tag 30 bestanden"), part(S_LOST, "verloren"), part(S_BLOCKED, "zuletzt risikoblockiert"), part(S_OPEN, `an Tag ${h} weiter offen`),
    part(S_NODATA, "Daten fehlen")];
}

/** Der vereinbarte Satz (fünf Zahlen, Summe = offen an Tag 30). */
export function transitionSentence(t: E60Transition | undefined): string {
  if (!t) return "–";
  return `Von den ${t.open30} offenen Konten an Tag 30 bestanden bis Tag 60 nachträglich ${t.passed}; ${t.lost} gingen verloren; ${t.blocked} waren nach der vereinbarten Definition festgefahren (zuletzt risikoblockiert); ${t.open60} waren an Tag 60 weiter offen; bei ${t.noData} endete die verwertbare Beobachtung vorher.`;
}
export const transitionSums = (t: E60Transition) => t.passed + t.lost + t.blocked + t.open60 + t.noData === t.open30;

/** Tempo-Kosten: gleiche Signale, R1/R2 gegen R0 am Stichtag (Δ bestanden, Δ verloren, Δ blockiert). */
export function speedCost(r: Pick<E60Run, "rows" | "models">, model: string, slip: number, view: string, h: number) {
  const sig = model.split("-")[0].split("+")[0];
  const r0 = e60Row(r, `${sig}-R0`, slip, view, h);
  return r.models.filter((m) => !m.extra && m.key.startsWith(`${sig}-`)).map((m) => {
    const c = e60Row(r, m.key, slip, view, h);
    return { key: m.key, label: m.label, c, dPass: c && r0 ? c.passed - r0.passed : 0, dLost: c && r0 ? c.lost - r0.lost : 0, dBlocked: c && r0 ? c.blocked - r0.blocked : 0 };
  });
}

/** Kurzer Kalendertag-Text: „Tag 42 (13.07.2026)“. */
export function calText(start: string, day: string): string {
  const d0 = Date.UTC(+start.slice(0, 4), +start.slice(5, 7) - 1, +start.slice(8, 10));
  const d1 = Date.UTC(+day.slice(0, 4), +day.slice(5, 7) - 1, +day.slice(8, 10));
  return `Tag ${Math.round((d1 - d0) / 86400000) + 1} (${deDate(day)})`;
}
export const deDate = (d: string) => `${d.slice(8, 10)}.${d.slice(5, 7)}.${d.slice(0, 4)}`;

/** Ein Satz zum Kontoverlauf: Stand an Tag 30, echte Lücke inkl. Consistency, späterer Ausgang. */
export function accountStory(a: E60Acc): string {
  const usd = (x: number) => `${x < 0 ? "−" : ""}${Math.abs(x).toLocaleString("de-DE", { maximumFractionDigits: 2 })} USD`;
  const s30 = `An Tag 30 stand das Konto bei ${usd(a.profit30)} Gewinn; bester Tag ${usd(a.best30)} → wegen 40 % Consistency nötig ${usd(a.required30)} → echte Lücke ${usd(a.gap30)} (${a.tradingDays30} Handelstage).`;
  const end = a.status["60"] === S_PASSED ? `Bestanden am ${deDate(a.passDay!)} (Kalendertag ${a.passCal}).`
    : a.status["60"] === S_LOST ? `Verloren am ${deDate(a.lostDay!)} (Kalendertag ${a.lostCal}).`
    : a.status["60"] === S_BLOCKED ? `An Tag 60 zuletzt risikoblockiert: ${a.blockReason ?? ""}`
    : a.status["60"] === S_NODATA ? `Beobachtung endet am ${deDate(a.observedTo)} (${a.obsLimit ?? "Datenende"}) – Ausgang unbekannt.`
    : `An Tag 60 weiter offen mit ${usd(a.profitEnd)}.`;
  return `${s30} ${end}`;
}
