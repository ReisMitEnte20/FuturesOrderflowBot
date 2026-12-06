// Client für den MNQ Orderflow Scalper (/api/backtest/scalp). Regeln vor dem Lauf festgelegt: docs/SCALPER_RULES.md. Nur Simulation – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { NyPocCost, NyPocDayRow, NyPocMetrics, NyPocMonteCarlo, NyPocPeriodRow, NyPocSelectionBias, NyPocCellStat, NyPocTrade } from "./nypocApi.ts";

export type ScalpAccountKey = "London" | "NewYork" | "Beide";
export type ScalpPlanId = "fixed" | "be" | "struct" | "atr" | "time";
export const SCALP_ACCOUNTS: { key: ScalpAccountKey; label: string }[] = [
  { key: "Beide", label: "London + New York" }, { key: "London", label: "London" }, { key: "NewYork", label: "New York" },
];
export const SCALP_PLANS: { id: ScalpPlanId; label: string; short: string }[] = [
  { id: "fixed", label: "Festes Ziel 1,5 R", short: "Fest 1,5 R" }, { id: "be", label: "Break-even ab +1 R", short: "Break-even" },
  { id: "struct", label: "Struktur-Trailing ab +1 R", short: "Struktur" }, { id: "atr", label: "ATR-Trailing 2 × ATR ab +1 R", short: "ATR" },
  { id: "time", label: "Zeitausstieg nach 10 Kerzen", short: "Zeit 10" },
];

export interface ScalpAccount { key: ScalpAccountKey; label: string; sessions: number; trades: number; tradesPerSession: number | null; metrics: NyPocMetrics }
export interface ScalpPlanResult { plan: ScalpPlanId; label: string; accounts: ScalpAccount[]; skips: Record<string, number> }
export interface ScalpVariant {
  id: string; label: string; signals: number; signalsLong: number; signalsShort: number; plans: ScalpPlanResult[]; costStress: NyPocCost[];
  withoutBestDays: Record<string, number>; monthly: NyPocPeriodRow[]; daily: NyPocDayRow[]; monteCarlo: NyPocMonteCarlo; long: NyPocMetrics; short: NyPocMetrics;
  comboOrigin: Record<string, number>;
}
export interface ScalpV1 {
  runId: string; sessions: number; metrics: NyPocMetrics; london: NyPocMetrics | null; newYork: NyPocMetrics | null; costStress: NyPocCost[];
  withoutBestDays: Record<string, number>; monthly: NyPocPeriodRow[]; daily: NyPocDayRow[]; monteCarlo: NyPocMonteCarlo | null;
}
export interface ScalpCoverage { sessions: number; london: number; newYork: number; withFootprint: number; footprintComplete: number; haEvaluableSessions: number; withLvn: number; missingFootprintMinutes: number }
export interface ScalpRun {
  runId: string; createdUtc: string; strategy: string; rulesDoc: string; frozenAt: string; feePerSide: number; slippageTicks: number; tickSize: number; pointValue: number;
  closeOutMinutes: number; from: string; to: string; coverage: ScalpCoverage; variants: ScalpVariant[]; v1: ScalpV1 | null; multipleTesting: NyPocSelectionBias;
  cells: NyPocCellStat[]; notes: string[];
}
export interface ScalpRunSummary { runId: string; createdUtc: string; period: string; variants: number; best: string; bestNet: number; comboTrades: number; comboNet: number; comboPf: number | null }
export interface ScalpFact { name: string; kind: "Auslöser" | "Kontext"; text: string; value: number | null; threshold: number | null; result: string }
export interface ScalpLevel { label: string; kind: string; low: number; high: number; knownAt: string }
export interface ScalpStopChange { at: string; effectiveFrom: string; from: number; to: number; text: string }
export interface ScalpTradeView {
  trade: NyPocTrade; variant: string; variantLabel: string | null; origin: string; originLabel: string | null; plan: ScalpPlanId; planLabel: string;
  signal: { variant: string; session: string; day: string; long: boolean; signalBarOpen: string; decidedAt: string; stop: number; refPrice: number; facts: ScalpFact[]; levels: ScalpLevel[] } | null;
  stopChanges: ScalpStopChange[]; consistent: boolean; slippage: number; rMultiple: number; pointValue: number;
}
export interface ScalpBar {
  t: string; open: number; high: number; low: number; close: number; volume: number | null; delta: number | null; cvd: number | null; vwap: number | null; atr: number | null;
  volMean10: number | null; haThreshold: number | null; haEvaluable: boolean; rows: [number, number, number][] | null;
}
export interface ScalpBars {
  session: string; day: string; grid: number; rawTick: number; startUtc: string; endUtc: string; closeOutUtc: string; note: string; bars: ScalpBar[];
  ha: { bar: number; side: string; price: number; volume: number; threshold: number }[];
  hvn: { label: string; low: number; high: number; knownAt: string; activeFrom: number; activeTo: number }[];
  lvn: { label: string; low: number; high: number }[];
  five: { close: string; o: number; h: number; l: number; c: number }[];
}

const BASE = apiUrl("/api/backtest/scalp");

async function body<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) {
    let msg = `${what}: HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = `${what}: ${j.error}`; } catch { /* kein JSON */ }
    throw new Error(msg);
  }
  return (await r.json()) as T;
}

export const scalpApi = {
  runs: (signal?: AbortSignal) => fetch(`${BASE}/runs`, { signal }).then((r) => body<ScalpRunSummary[]>(r, "Scalper-Läufe")),
  run: (id: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${encodeURIComponent(id)}`, { signal }).then((r) => body<ScalpRun>(r, "Scalper-Lauf")),
  trades: (id: string, variant: string, plan: string, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${encodeURIComponent(id)}/trades?variant=${encodeURIComponent(variant)}&plan=${encodeURIComponent(plan)}`, { signal }).then((r) => body<NyPocTrade[]>(r, "Trades")),
  trade: (id: string, variant: string, plan: string, rid: number, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${encodeURIComponent(id)}/trade?variant=${encodeURIComponent(variant)}&plan=${encodeURIComponent(plan)}&rid=${rid}`, { signal }).then((r) => body<ScalpTradeView>(r, "Trade")),
  bars: (session: string, day: string, signal?: AbortSignal) =>
    fetch(`${BASE}/bars?session=${encodeURIComponent(session)}&day=${encodeURIComponent(day)}`, { signal }).then((r) => body<ScalpBars>(r, "Kerzen")),
};

/** Konto eines Plans (Standard: gemeinsames Konto, festes Ziel). */
export function accountOf(v: ScalpVariant, plan: ScalpPlanId = "fixed", acc: ScalpAccountKey = "Beide"): ScalpAccount | null {
  return v.plans.find((p) => p.plan === plan)?.accounts.find((a) => a.key === acc) ?? null;
}

export interface CompareRow {
  id: string; label: string; v1: boolean; trades: number; tradesPerSession: number | null; net: number; pf: number | null; winRate: number | null; expectancy: number | null;
  maxDd: number; losingStreak: number; holdMin: number | null; ambiguous: number; stress: (number | null)[]; withoutBest5: number | null; mcLossPct: number | null;
}

/** Vergleichszeilen V1 + Varianten für ein Konto (Kostenstress, ohne beste Tage, MC nur gemeinsames Konto). */
export function compareRows(run: ScalpRun, acc: ScalpAccountKey): CompareRow[] {
  const out: CompareRow[] = [];
  const both = acc === "Beide";
  const dayblock = (mc: NyPocMonteCarlo | null | undefined) => mc?.methods.find((m) => m.key === "dayblock")?.lossProbability ?? null;
  if (run.v1) {
    const m = acc === "London" ? run.v1.london : acc === "NewYork" ? run.v1.newYork : run.v1.metrics;
    if (m) out.push({
      id: "v1", label: "NY POC REACTION V1", v1: true, trades: m.trades, tradesPerSession: run.v1.sessions ? m.trades / (acc === "Beide" ? run.v1.sessions : run.v1.sessions / 2) : null,
      net: m.net, pf: m.profitFactor, winRate: m.winRate, expectancy: m.expectancy, maxDd: m.maxDrawdown, losingStreak: m.maxLosingStreak, holdMin: m.avgHoldMinutes,
      ambiguous: m.ambiguous, stress: both ? [1, 2, 3].map((s) => run.v1!.costStress.find((c) => c.slippageTicks === s)?.net ?? null) : [null, null, null],
      withoutBest5: both ? run.v1.withoutBestDays["5"] ?? null : null, mcLossPct: both ? dayblock(run.v1.monteCarlo) : null,
    });
  }
  for (const v of run.variants) {
    const a = accountOf(v, "fixed", acc);
    if (!a) continue;
    const m = a.metrics;
    out.push({
      id: v.id, label: v.label, v1: false, trades: a.trades, tradesPerSession: a.tradesPerSession, net: m.net, pf: m.profitFactor, winRate: m.winRate, expectancy: m.expectancy,
      maxDd: m.maxDrawdown, losingStreak: m.maxLosingStreak, holdMin: m.avgHoldMinutes, ambiguous: m.ambiguous,
      stress: both ? [1, 2, 3].map((s) => v.costStress.find((c) => c.slippageTicks === s)?.net ?? null) : [null, null, null],
      withoutBest5: both ? v.withoutBestDays["5"] ?? null : null, mcLossPct: both ? dayblock(v.monteCarlo) : null,
    });
  }
  return out;
}

/** Ehrliches Urteil je Variante aus gespeicherten Zahlen (gemeinsames Konto, festes Ziel). Keine Schwellen-Optimierung – reine Feststellung. */
export function verdictOf(v: ScalpVariant): { ok: boolean; reasons: string[] } {
  const a = accountOf(v);
  const reasons: string[] = [];
  if (!a) return { ok: false, reasons: ["keine Kennzahlen"] };
  const m = a.metrics;
  const s3 = v.costStress.find((c) => c.slippageTicks === 3)?.net ?? null;
  const wb5 = v.withoutBestDays["5"] ?? null;
  const mcLoss = v.monteCarlo.methods.find((x) => x.key === "dayblock")?.lossProbability ?? null;
  if (m.net <= 0) reasons.push("Netto nach Kosten ≤ 0");
  if (m.profitFactor != null && m.profitFactor < 1) reasons.push(`Profit-Faktor ${m.profitFactor.toFixed(2)} < 1`);
  if (s3 != null && s3 <= 0) reasons.push("bei 3 Ticks Slippage negativ");
  if (wb5 != null && wb5 <= 0) reasons.push("ohne die 5 besten Tage negativ");
  if (mcLoss != null && mcLoss > 5) reasons.push(`Verlustwahrscheinlichkeit (Tagesblock) ${mcLoss.toFixed(1)} %`);
  if (m.trades < 30) reasons.push(`nur ${m.trades} Trades`);
  return { ok: reasons.length === 0, reasons };
}

/** Kumuliertes Tagesnetto (für den Variantenvergleich). */
export function cumulative(daily: NyPocDayRow[]): { day: string; value: number }[] {
  let c = 0;
  return [...daily].sort((a, b) => a.day.localeCompare(b.day)).map((d) => { c = Math.round((c + d.net) * 100) / 100; return { day: d.day, value: c }; });
}

/** Quartale aus Monatszeilen (Netto/Trades summiert; PF/Treffer nicht aus Monaten rekonstruierbar → null). */
export function quartersOf(monthly: NyPocPeriodRow[]): NyPocPeriodRow[] {
  const by = new Map<string, NyPocPeriodRow>();
  for (const m of monthly) {
    const q = `${m.key.slice(0, 4)}-Q${Math.floor((Number(m.key.slice(5, 7)) - 1) / 3) + 1}`;
    const o = by.get(q) ?? { key: q, trades: 0, net: 0, profitFactor: null, winRate: null, maxDrawdown: 0 };
    by.set(q, { ...o, trades: o.trades + m.trades, net: Math.round((o.net + m.net) * 100) / 100 });
  }
  return [...by.values()].sort((a, b) => a.key.localeCompare(b.key));
}

/** Stop je 1m-Kerze (Initialstop, dann Stopänderungen ab ihrer Gültigkeit) – nur bis zur Uhr und nur während der Position. */
export function stopPath(barTimes: number[], entryMs: number, exitMs: number, initial: number, changes: Pick<ScalpStopChange, "effectiveFrom" | "to">[], clockIdx: number): (number | null)[] {
  const ch = [...changes].map((c) => ({ at: Date.parse(c.effectiveFrom), to: c.to })).sort((a, b) => a.at - b.at);
  return barTimes.map((t, i) => {
    if (i > clockIdx || t < entryMs || t > exitMs) return null;
    let s = initial;
    for (const c of ch) if (c.at <= t) s = c.to;
    return s;
  });
}
