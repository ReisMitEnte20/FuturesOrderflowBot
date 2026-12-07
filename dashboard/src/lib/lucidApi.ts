// Client LucidFlex 50K (/api/backtest/ofv2/lucid) – historische Challenge-/Funded-Simulation auf NY POC V1 (docs/LUCIDFLEX_50K_RULES.md).
// Reine Hilfsfunktionen (Kontostand zum Tag, Fortschritt, Linien der Equity-Kurve) sind ohne DOM mit node --test prüfbar.
// Nur Simulation – keine Orders, keine Verbindung zu einem Lucid-Konto.
import { apiUrl } from "./apiBase.ts";

export interface LucidProfile {
  id: string; name: string; source: string; startBalance: number; profitTarget: number; maxLossLimit: number; lockedMllOffset: number; dailyLossLimit: number | null;
  dailyLossInFunded: boolean; consistencyPct: number; minTradingDays: number; maxMicrosEval: number; profitSplit: number; qualifyingDays: number; minDayProfit: number;
  minPayout: number; maxPayoutPct: number; maxPayout: number; maxPayouts: number; scaling: { fromProfit: number; maxMicros: number }[];
}
export interface LucidTradeStat { variant: string; slip: number; trades: number; net: number; worstTrade: number; maxMaeUsd: number; ambiguous: number; maxDayLoss: number; bestDay: number }
export interface LucidAgg {
  variant: string; micros: number; slip: number; mode: string; starts: number; passed: number; failed: number; incomplete: number; avgTradingDays: number | null;
  medianTradingDays: number | null; avgCalendarDays: number | null; minTradingDays: number | null; maxTradingDays: number | null; consistencyBlockedPassed: number;
  consistencyBlockedOpen: number; minDaysBlocked: number; failedUncertain: number; failedByDllPath: number; avgDllHits: number; medianMinBuffer: number | null;
  fundedStarted: number; fundedLost: number; fundedLive: number; fundedIncomplete: number; withPayout: number; avgPayouts: number | null; avgTraderPayout: number | null;
  medianDaysToFirstPayout: number | null; fundedUncertain: number;
}
export interface LucidRun {
  runId: string; createdUtc: string; sourceRun: string; profile: LucidProfile; rulesDoc: string; feePerSide: number; feeIsExample: boolean; tickSize: number; pointValue: number;
  days: number; from: string; to: string; variants: string[]; sizes: number[]; slippages: number[]; modes: string[]; tradeStats: LucidTradeStat[]; aggregates: LucidAgg[];
  check: string; notes: string[];
}
export interface LucidRunSummary { runId: string; createdUtc: string; sourceRun: string; simulations: number; passedA1: number; startsA1: number; passedB1: number }
export interface LucidSim {
  variant: string; micros: number; slip: number; mode: string; start: string; evalStatus: string; evalEnd: string | null; evalTradingDays: number; evalCalendarDays: number;
  evalTrades: number; dllHitsEval: number; consistencyBlocked: boolean; consistencyBlockedDays: number; minDaysBlocked: boolean; maxProfitEval: number; minBufferEval: number;
  evalUncertain: boolean; evalNote: string | null; fundedStatus: string; fundedEnd: string | null; fundedDays: number; fundedTrades: number; payouts: number; payoutGross: number;
  payoutTrader: number; firstPayoutDay: string | null; dllHitsFunded: number; fundedUncertain: boolean; fundedFinalBalance: number;
}
export interface LucidConsistency { totalProfit: number; bestDay: number; pct: number | null; missingToTarget: number; extraForConsistency: number; requiredProfit: number; tradingDays: number }
export interface LucidDay {
  day: string; phase: "Evaluation" | "Funded"; trades: number; skipped: number; dayStart: number; dayPnl: number; balance: number; intradayLow: number; highEod: number; mll: number;
  dllLevel: number | null; consistency: LucidConsistency | null; qualDays: number; cycleNet: number; possiblePayout: number; payout: number; maxMicros: number;
  event: string | null; breach: "DLL" | "MLL" | null; uncertain: boolean;
}
export interface LucidBreach { day: string; phase: string; kind: "DLL" | "MLL"; at: string; tradeId: number; level: number; uncertain: boolean; text: string }
export interface LucidAccount {
  run: string; variant: string; label: string; micros: number; slip: number; mode: string; profile: LucidProfile;
  result: LucidSim & { days: LucidDay[]; breaches: LucidBreach[] };
  trades: { id: number; day: string; session: string; entryUtc: string; exitUtc: string; net: number; maePoints: number; ambiguous: boolean }[];
}

const BASE = apiUrl("/api/backtest/ofv2/lucid");
async function body<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) {
    let msg = `${what}: HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = `${what}: ${j.error}`; } catch { /* kein JSON */ }
    throw new Error(msg);
  }
  return (await r.json()) as T;
}
/** Nur die Schlüsselfelder in die Abfrage (Zustandsobjekte tragen weitere Felder). */
export const keyQuery = (k: LucidKey, start?: string) =>
  new URLSearchParams({ variant: k.variant, micros: String(k.micros), slip: String(k.slip), mode: k.mode, ...(start ? { start } : {}) }).toString();
export const lucidApi = {
  start: (signal?: AbortSignal) => fetch(`${BASE}/run`, { method: "POST", headers: { "Content-Type": "application/json" }, body: "{}", signal }).then((r) => body<{ runId: string }>(r, "Start")),
  runs: (signal?: AbortSignal) => fetch(`${BASE}/runs`, { signal }).then((r) => body<LucidRunSummary[]>(r, "Läufe")),
  run: (id: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${encodeURIComponent(id)}`, { signal }).then((r) => body<LucidRun>(r, "Lauf")),
  sims: (id: string, k: LucidKey, signal?: AbortSignal) => fetch(`${BASE}/runs/${encodeURIComponent(id)}/sims?${keyQuery(k)}`, { signal }).then((r) => body<LucidSim[]>(r, "Simulationen")),
  account: (id: string, k: LucidKey, start: string, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${encodeURIComponent(id)}/account?${keyQuery(k, start)}`, { signal }).then((r) => body<LucidAccount>(r, "Konto")),
};
export interface LucidKey { variant: string; micros: number; slip: number; mode: string }

export const VARIANT_LABEL: Record<string, string> = { A: "A · V1 unverändert", B: "B · V1 + Tageslimit −2R" };
export const STATUS_COLOR: Record<string, string> = { bestanden: "#3cf0a0", verloren: "#f0566a", "unvollständig": "#6b8399" };
export const aggOf = (run: Pick<LucidRun, "aggregates">, k: LucidKey) => run.aggregates.find((a) => a.variant === k.variant && a.micros === k.micros && a.slip === k.slip && a.mode === k.mode) ?? null;

/** Kennzahlen eines Kontos am Ende des Tages idx (nur bis dahin Bekanntes). Consistency-Prozent kommt vom Server als Prozentwert (52,5 = 52,5 %). */
export function accountAt(p: LucidProfile, days: LucidDay[], idx: number) {
  const i = Math.max(0, Math.min(days.length - 1, idx));
  const d = days[i];
  const profit = d.balance - p.startBalance;
  const evalPhase = d.phase === "Evaluation";
  const cons = d.consistency;
  const required = cons?.requiredProfit ?? p.profitTarget;
  const progress = evalPhase ? Math.max(0, Math.min(1, profit / required)) : null;
  const dead = d.breach === "MLL";
  const nextDll = dead || p.dailyLossLimit == null || !(evalPhase || p.dailyLossInFunded) ? null : d.balance - p.dailyLossLimit;
  const lockedBefore = days.slice(0, i + 1).some((x) => x.phase === d.phase && x.payout > 0);
  const nextMll = dead ? d.mll : mllAfter(p, d, lockedBefore);
  const requestable = !evalPhase && !dead && d.qualDays >= p.qualifyingDays && d.cycleNet > 0 && d.possiblePayout >= p.minPayout;
  return {
    day: d, profit, evalPhase, dead, required, progress, remainingProfit: evalPhase ? Math.max(0, required - profit) : null,
    nextDll, nextMll, remainingDrawdown: dead ? 0 : d.balance - nextMll, consistencyPct: cons?.pct ?? null, bestDay: cons?.bestDay ?? null,
    qualDays: d.qualDays, possiblePayout: evalPhase ? 0 : d.possiblePayout, requestable,
    traderShare: Math.round((evalPhase ? 0 : d.payout > 0 ? d.payout : d.possiblePayout) * p.profitSplit * 100) / 100,
    payoutsSoFar: days.slice(0, i + 1).filter((x) => x.payout > 0).length,
  };
}
/** MLL für den nächsten Tag: EOD-Trailing vom höchsten Tagesschluss (nicht Intraday), gesperrt bei Start + Offset; nach einer Auszahlung fest. */
export function mllAfter(p: LucidProfile, d: Pick<LucidDay, "highEod" | "mll">, lockedByPayout = false): number {
  const locked = p.startBalance + p.lockedMllOffset;
  if (lockedByPayout || d.mll >= locked || d.highEod >= locked + p.maxLossLimit) return locked;
  return Math.min(d.highEod - p.maxLossLimit, locked);
}

/** Linien der Equity-Kurve: Kontostand, Liquidationsgrenze (MLL) und Tagesverlustgrenze je Tag, Ziel-Kontostand (nur Evaluation). */
export function equityLines(p: LucidProfile, days: LucidDay[]) {
  return {
    balance: days.map((d) => d.balance),
    low: days.map((d) => d.intradayLow),
    mll: days.map((d) => d.mll),
    dll: days.map((d) => d.dllLevel),
    target: days.map((d) => (d.phase === "Evaluation" ? p.startBalance + (d.consistency?.requiredProfit ?? p.profitTarget) : null)),
    payouts: days.map((d, i) => (d.payout > 0 ? i : -1)).filter((i) => i >= 0),
    breaches: days.map((d, i) => (d.breach ? i : -1)).filter((i) => i >= 0),
    phaseSwitch: days.findIndex((d) => d.phase === "Funded"),
  };
}

/** Startdaten nach Monat gruppiert (für das Startraster). */
export function monthGroups<T extends { start: string }>(sims: T[]): { month: string; items: T[] }[] {
  const out: { month: string; items: T[] }[] = [];
  for (const s of sims) {
    const m = s.start.slice(0, 7);
    if (out.length === 0 || out[out.length - 1].month !== m) out.push({ month: m, items: [] });
    out[out.length - 1].items.push(s);
  }
  return out;
}

const n0 = (v: number | null | undefined) => (v == null ? "–" : Math.round(v).toLocaleString("de-DE"));
const n1 = (v: number | null | undefined) => (v == null ? "–" : v.toLocaleString("de-DE", { minimumFractionDigits: 1, maximumFractionDigits: 1 }));
/** Wert je Größe; unterscheiden sich die Modi, „offen | realisiert“. */
function bySize(run: Pick<LucidRun, "aggregates" | "sizes">, variant: string, slip: number, f: (a: LucidAgg) => string): string {
  return run.sizes.map((m) => {
    const o = aggOf(run, { variant, micros: m, slip, mode: "offen" }), r = aggOf(run, { variant, micros: m, slip, mode: "realisiert" });
    const a = o ? f(o) : "–", b = r ? f(r) : "–";
    return `${m} MNQ ${a === b ? a : `${a} | ${b}`}`;
  }).join(" · ");
}
/** Die 10 Fragen des Auftrags, beantwortet aus den gespeicherten Aggregaten (Slippage 1 Tick, wenn nicht anders angegeben). */
export function lucidAnswers(run: Pick<LucidRun, "aggregates" | "sizes" | "slippages">): { q: string; a: string[] }[] {
  const s1 = run.slippages[0], sMax = run.slippages[run.slippages.length - 1];
  const both = (f: (a: LucidAgg) => string) => ["A", "B"].map((v) => `${v}: ${bySize(run, v, s1, f)}`);
  return [
    { q: "1. Wie viele bestanden?", a: both((a) => `${a.passed}/${a.starts}`) },
    { q: "2. Wie viele verloren?", a: both((a) => (a.failed ? `${a.failed} (${a.failedUncertain} unsicher)` : "0")) },
    { q: "3. Wie viele unvollständig?", a: both((a) => `${a.incomplete}`) },
    { q: "4. Durchschnittliche Zeit bis zum Bestehen?", a: both((a) => (a.passed ? `${n1(a.avgTradingDays)} HT (Median ${n0(a.medianTradingDays)}, Ø ${n0(a.avgCalendarDays)} Kalendertage)` : "–")) },
    { q: "5. Wie oft war Consistency das Hindernis?", a: both((a) => `${a.consistencyBlockedPassed} verzögert + ${a.consistencyBlockedOpen} offen`) },
    { q: "6. Welche Risiken je Größe?", a: both((a) => `Median-Mindestabstand zur MLL ${n0(a.medianMinBuffer)} USD · Ø ${n1(a.avgDllHits)} DLL-Treffer`) },
    { q: "7. Wie oft waren Auszahlungen möglich?", a: both((a) => (a.fundedStarted ? `${a.withPayout}/${a.fundedStarted} mit ≥ 1 Auszahlung, Ø ${n1(a.avgPayouts)}` : "–")) },
    { q: "8. Wirkung von −2R (B gegenüber A)?", a: [bySize(run, "B", s1, (b) => {
      const a = aggOf(run, { variant: "A", micros: b.micros, slip: b.slip, mode: b.mode });
      if (!a) return "–";
      const d = (x: number) => (x > 0 ? `+${x}` : `${x}`);
      return `bestanden ${d(b.passed - a.passed)}, verloren ${d(b.failed - a.failed)}`;
    })] },
    { q: "9. Wie viele überlebten Funded?", a: both((a) => (a.fundedStarted ? `${a.fundedStarted - a.fundedLost}/${a.fundedStarted} (${a.fundedLive} mit 5 Auszahlungen)` : "–")) },
    { q: `10. Slippage-Sensitivität (${s1} → ${sMax} Tick)?`, a: ["A", "B"].map((v) => `${v}: ${run.sizes.map((m) => {
      const f = (s: number, mode: string) => aggOf(run, { variant: v, micros: m, slip: s, mode });
      const a1 = f(s1, "offen"), a3 = f(sMax, "offen"), r1 = f(s1, "realisiert"), r3 = f(sMax, "realisiert");
      if (!a1 || !a3 || !r1 || !r3) return `${m} MNQ –`;
      return `${m} MNQ bestanden ${a1.passed}→${a3.passed} / verloren ${a1.failed}→${a3.failed} (realisiert ${r1.failed}→${r3.failed})`;
    }).join(" · ")}`) },
  ];
}
