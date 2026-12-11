// Geld-Prognose: EIN LucidFlex-50K-Konto je Start, Eval → Funded → Auszahlungen (docs/LUCID_MONEY_REGISTER.md, config/propfirms/lucid-money.json).
// Typen, API und reine Hilfsfunktionen (ohne React, mit node --test prüfbar). Alle Zahlungseingänge sind MODELLIERT – keine Orders, keine Kontoverbindung.
import { apiUrl } from "./apiBase.ts";

export const M_EVAL = "noch Eval", M_FNP = "Funded ohne Zahlung", M_PAID = "mit Zahlung", M_LOST = "verloren", M_NODATA = "Daten fehlen";
/** Unter dieser Zahl auswertbarer Starts gilt eine Zeile als „nicht belastbar“ (keine Hochrechnung). */
export const MIN_ROBUST = 20;
export const HORIZONS = [30, 60, 90, 120] as const;
export type Persp = "eval" | "funded";

export interface MoneySource { topic: string; url: string; retrieved: string; quote: string }
export interface MoneyConfig {
  id: string; freezeUtc: string; sourceRun: string; primary: string; compare: string; slipTicks: number[]; horizons: number[]; segmentDays: number; segments: number;
  target: number; receiptBusinessDays: number; payoutRule: string; evalPriceUsd: number | null; evalPriceNote: string; stressDays: string[]; personalDayStop: number | null;
  contractualDll: string; sources: MoneySource[]; alternatives: string[];
}
export interface MoneyPayout { no: number; request: string; receipt: string; gross: number; trader: number; balanceAfter: number; bufferAfter: number; fundedDay: number }
/** pending = beantragt, am Stichtag noch nicht angekommen – bereits nach Split (Betrag an dich). */
export interface MoneyCut { cut: string; state: string; known: boolean; received: number; requested: number; pending: number; paidCount: number; tradingPnl: number; first: number; second: number; further: number }
export interface MoneySeg { k: number; from: string; to: string; known: boolean; pnl: number; requested: number; received: number }
export interface MoneyAcc {
  start: string; obsLimit: string; obsWhy: string; passDay: string | null; fundedStart: string | null; evalLostDay: string | null; fundedLostDay: string | null; liveDay: string | null;
  payouts: MoneyPayout[]; fromEval: Record<string, MoneyCut>; fromFunded: Record<string, MoneyCut> | null; segEval: MoneySeg[]; segFunded: MoneySeg[] | null; fixedEval: number[];
  endState: string; endBalance: number;
}
export interface MoneyCase { start: string; received: number }
export interface MoneyRow {
  key: string; perspective: Persp; set: string; h: number; starts: number; known: number; excluded: number; evalRunning: number; fundedNoPay: number; paid: number; lost: number;
  lostAfterPay: number; noPayment: number; pending: number; median: number; p25: number; p75: number; mean: number; meanPnl: number; meanRequested: number; topCases: MoneyCase[];
  topShare: number; meanFirst: number; meanSecond: number; meanFurther: number; medianDaysToFirstRequest: number | null; medianDaysToFirstReceipt: number | null; withFirst: number;
}
export interface MoneyMonth { key: string; perspective: Persp; k: number; known: number; avgPnl: number; avgRequested: number; avgReceived: number; hit: number; withAny: number; hitPnl: number; hitRequested: number }
export interface MoneyConsec { key: string; perspective: Persp; k: number; known: number; hit: number }
export interface MoneyConsecAny { key: string; perspective: Persp; known: number; hit: number; starts: string[] }
export interface MoneyExample { role: string; rule: string; quantile: number; acc: MoneyAcc; received90: number; state90: string; firstRequest: string | null; firstReceipt: string | null }
export interface DayCount { day: string; count: number }
export interface MoneyDays { key: string; accountsWithPayout: number; payouts: number; distinctRequestDays: number; distinctPassDays: number; topRequestDays: DayCount[]; topPassDays: DayCount[]; topDecisive: DayCount[] }
export interface ForwardEntry { session: string; day: string; class: string; status: string; reason: string; source: string; minutes: number | null; raw: boolean | null; trades: number }
export interface ForwardState { freezeUtc: string; lastResearchNy: string; lastResearchLondon: string; researchSessions: number; entries: ForwardEntry[]; newSessions: number; trades: number; nextCall: string; ledgerPath: string }
export interface Check { name: string; expected: string; actual: string; ok: boolean }
export interface MoneyRun {
  runId: string; createdUtc: string; config: MoneyConfig; strategyVersion: string; fingerprint: Record<string, string>; feePerSide: number; tickSize: number; pointValue: number;
  days: number; firstDay: string; lastDay: string; starts: number; checks: Check[]; rows: MoneyRow[]; months: MoneyMonth[]; consec: MoneyConsec[]; consecAny: MoneyConsecAny[];
  examples: MoneyExample[]; payDays: MoneyDays[]; accounts: Record<string, MoneyAcc[]>; forward: ForwardState; notes: string[]; limits: string[]; seconds: number;
}
export interface MoneyRunSummary { runId: string; createdUtc: string; sourceRun: string; headline: string }
export interface MoneyDayRow { day: string; phase: string; trades: number; dayPnl: number; balance: number; mll: number; paidGross: number; traderCum: number; event: string | null }
export interface MoneyAccountView { key: string; label: string; start: string; acc: MoneyAcc; days: MoneyDayRow[]; day30: string; day60: string; day90: string; day120: string }

async function j<T>(path: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(apiUrl(path), { signal });
  if (!r.ok) throw new Error(`${r.status} ${await r.text().catch(() => "")}`.trim());
  return r.json() as Promise<T>;
}
export const moneyApi = {
  runs: (signal?: AbortSignal) => j<MoneyRunSummary[]>("/api/backtest/ofv2/money/runs", signal),
  run: (id: string, signal?: AbortSignal) => j<MoneyRun>(`/api/backtest/ofv2/money/runs/${encodeURIComponent(id)}`, signal),
  account: (id: string, key: string, start: string, signal?: AbortSignal) =>
    j<MoneyAccountView>(`/api/backtest/ofv2/money/runs/${encodeURIComponent(id)}/account?key=${encodeURIComponent(key)}&start=${encodeURIComponent(start)}`, signal),
};

export const moneyKey = (model: string, slip: number, variant: "base" | "stress") => `${model}|${slip}|${variant}`;
export const cutOf = (a: MoneyAcc, p: Persp, h: number): MoneyCut | null => (p === "eval" ? a.fromEval[String(h)] ?? null : a.fromFunded?.[String(h)] ?? null);
const r2 = (x: number) => Math.round(x * 100) / 100;

/** Lineares Quantil (Typ 7) – identisch zur Serverrechnung. */
export function quantile(sorted: number[], p: number): number {
  if (sorted.length === 0) return 0;
  const h = (sorted.length - 1) * p, lo = Math.floor(h), hi = Math.ceil(h);
  return r2(sorted[lo] + (h - lo) * (sorted[hi] - sorted[lo]));
}

/** Startmenge: „alle“ = jede beobachtbare; „fest“ = nur Starts, die bis Tag 120 (bzw. dem größten Stichtag der Perspektive) voll beobachtbar sind – dieselben Konten in jeder Zeile. */
export function accsOf(run: MoneyRun, key: string, p: Persp, set: "alle" | "fest"): MoneyAcc[] {
  const all = (run.accounts[key] ?? []).filter((a) => p === "eval" || a.fromFunded);
  if (set === "alle") return all;
  const hMax = p === "eval" ? 120 : fixedFundedH(run, key);
  return all.filter((a) => cutOf(a, p, hMax)?.known);
}
/** Größter Funded-Stichtag mit mindestens MIN_ROBUST beobachtbaren Konten (ab Funded-Start ist 120 nie beobachtbar). */
export function fixedFundedH(run: MoneyRun, key: string): number {
  const accs = (run.accounts[key] ?? []).filter((a) => a.fromFunded);
  for (const h of [...HORIZONS].reverse()) if (accs.filter((a) => cutOf(a, "funded", h)?.known).length >= MIN_ROBUST) return h;
  return 30;
}

export interface Agg {
  h: number; starts: number; known: number; excluded: string[]; evalRunning: string[]; fundedNoPay: string[]; paid: string[]; lost: string[]; noPayment: string[]; pending: string[];
  median: number; p25: number; p75: number; mean: number; meanPnl: number; meanRequested: number; top: MoneyCase[]; topShare: number;
  meanFirst: number; meanSecond: number; meanFurther: number; known_: string[];
  /** Verschiedene Pass- bzw. Funded-Starttage hinter den beobachtbaren Konten (überlappende Starts teilen dieselben Markttage). */
  distinctPass: number; distinctFunded: number;
}
/** Zeile aus Konten: beobachtbare Nullkonten zählen mit 0, fehlende Zukunft wird ausgeschlossen (nicht 0), frühe Verluste zählen als bekanntes Ergebnis. */
export function aggregate(accs: MoneyAcc[], p: Persp, h: number): Agg {
  const cs = accs.map((a) => ({ a, c: cutOf(a, p, h) })).filter((x): x is { a: MoneyAcc; c: MoneyCut } => x.c !== null);
  const kn = cs.filter((x) => x.c.known), st = (s: string) => kn.filter((x) => x.c.state === s).map((x) => x.a.start);
  const vals = kn.map((x) => x.c.received).sort((a, b) => a - b);
  const sum = vals.reduce((s, v) => s + v, 0);
  const avg = (f: (c: MoneyCut) => number) => (kn.length ? r2(kn.reduce((s, x) => s + f(x.c), 0) / kn.length) : 0);
  const top = kn.filter((x) => x.c.received > 0).sort((a, b) => b.c.received - a.c.received || a.a.start.localeCompare(b.a.start)).slice(0, 5).map((x) => ({ start: x.a.start, received: x.c.received }));
  return {
    h, starts: cs.length, known: kn.length, excluded: cs.filter((x) => !x.c.known).map((x) => x.a.start), evalRunning: st(M_EVAL), fundedNoPay: st(M_FNP), paid: st(M_PAID), lost: st(M_LOST),
    noPayment: kn.filter((x) => x.c.received === 0).map((x) => x.a.start), pending: kn.filter((x) => x.c.pending > 0).map((x) => x.a.start),
    median: quantile(vals, 0.5), p25: quantile(vals, 0.25), p75: quantile(vals, 0.75), mean: kn.length ? r2(sum / kn.length) : 0, meanPnl: avg((c) => c.tradingPnl), meanRequested: avg((c) => c.requested),
    top, topShare: sum > 0 ? r2(top.reduce((s, x) => s + x.received, 0) / sum) : 0, meanFirst: avg((c) => c.first), meanSecond: avg((c) => c.second), meanFurther: avg((c) => c.further),
    known_: kn.map((x) => x.a.start),
    distinctPass: new Set(kn.map((x) => x.a.passDay).filter(Boolean)).size, distinctFunded: new Set(kn.map((x) => x.a.fundedStart).filter(Boolean)).size,
  };
}

/** Persönlicher Cashflow: „ab heute noch zufließend“ (Kaufpreis schon bezahlt) und „Gesamtergebnis inklusive Kaufpreis“. Preis unbekannt → nur Formel. */
export function personal(received: number, price: number | null): { ab: number; gesamt: number | null; formula: string } {
  return { ab: r2(received), gesamt: price == null ? null : r2(received - price), formula: price == null ? `${usd(received)} minus Kaufpreis der Eval` : `${usd(received)} − ${usd(price)} Kaufpreis` };
}

/** Überschrift einer Zeile: kleine Fallzahl → „nicht belastbar“; Median 0 → ausdrücklich nennen. */
export function rowHeadline(a: Pick<Agg, "known" | "median" | "mean" | "p25" | "p75" | "noPayment">, h: number): string {
  if (a.known === 0) return `Tag ${h}: keine beobachtbaren Starts – nicht belastbar`;
  if (a.known < MIN_ROBUST) return `Tag ${h}: nur ${a.known} beobachtbare Starts – nicht belastbar`;
  if (a.median === 0) return `Tag ${h}: Median 0 USD – ${a.noPayment.length} von ${a.known} ohne Zahlung; der Mittelwert ${usd(a.mean)} kommt von wenigen Konten`;
  return `Tag ${h}: Median ${usd(a.median)}, mittlere 50 % ${usd(a.p25)} bis ${usd(a.p75)}; ${a.noPayment.length} von ${a.known} ohne Zahlung`;
}

export function usd(x: number): string {
  const s = Math.abs(x).toLocaleString("de-DE", { minimumFractionDigits: x % 1 === 0 ? 0 : 2, maximumFractionDigits: 2 });
  return `${x < 0 ? "−" : ""}${s} USD`;
}
export const deDate = (d: string | null | undefined) => (d ? `${d.slice(8, 10)}.${d.slice(5, 7)}.${d.slice(0, 4)}` : "–");

/** Kontoverlauf für die Grafik: Kontostand (Eval und Funded) und kumuliert bei dir angekommen. Lücke = Tage nach der Beobachtungsgrenze bis zum Stichtag. */
export function series(v: MoneyAccountView, untilDay: string): { pts: { day: string; balance: number; trader: number; phase: string }[]; gapFrom: string | null; gapTo: string | null } {
  const pts = v.days.map((d) => ({ day: d.day, balance: d.balance, trader: d.traderCum, phase: d.phase }));
  const last = pts[pts.length - 1]?.day ?? v.start;
  return { pts, gapFrom: last < untilDay ? last : null, gapTo: last < untilDay ? untilDay : null };
}

/** Kurzgeschichte eines Kontos in Ereignisreihenfolge. */
export function moneyStory(a: MoneyAcc): string {
  const parts = [`Eval-Start ${deDate(a.start)}`];
  if (a.evalLostDay) parts.push(`Eval verloren ${deDate(a.evalLostDay)}`);
  if (a.passDay) parts.push(`bestanden ${deDate(a.passDay)}`);
  if (a.fundedStart) parts.push(`Funded handelbar ab ${deDate(a.fundedStart)}`);
  for (const p of a.payouts) parts.push(`Auszahlung ${p.no}: beantragt ${deDate(p.request)} ${usd(p.gross)} → bei dir ${usd(p.trader)} am ${deDate(p.receipt)} (modelliert)`);
  if (a.fundedLostDay) parts.push(`Funded verloren ${deDate(a.fundedLostDay)}`);
  parts.push(`Ende: ${a.endState}; beobachtet bis ${deDate(a.obsLimit)}`);
  return parts.join(" → ");
}

/** Monatsblöcke ≥ Ziel (nicht überlappend). Nullmonate bleiben drin. */
export function monthsOf(run: MoneyRun, key: string, p: Persp): MoneyMonth[] {
  return run.months.filter((m) => m.key === key && m.perspective === p).sort((a, b) => a.k - b.k);
}
