// Client LucidFlex Intelligent Trader V1 (/api/backtest/ofv2/trader) – docs/LUCIDFLEX_INTELLIGENT_TRADER.md.
// Reine Hilfsfunktionen (Sprungmarken im Konto-Replay, Vergleichstabelle, Zeit-bis-Bestehen) sind ohne DOM mit node --test prüfbar.
// Nur Simulation – keine Orders, keine Verbindung zu einem Lucid-Konto. Überlappende Startdaten sind nicht unabhängig.
import { apiUrl } from "./apiBase.ts";
import type { LucidProfile } from "./lucidApi.ts";

export interface TrPct { min: number | null; p10: number | null; p25: number | null; median: number | null; p75: number | null; p90: number | null; max: number | null; n: number }
export interface TrScenario { key: string; variant: string; risk: string; contracts: number; budget: number; consistency: string }
export interface TrCif { t: number[]; pass: number[]; fail: number[]; atRisk: number[] }
export interface TrAgg {
  key: string; label: string; variant: string; risk: string; consistency: string; mode: string; slip: number; starts: number; passed: number; failed: number; failedSure: number;
  failedPossible: number; incomplete: number; within14Cal: number; observable14: number; within: Record<string, number>; cal: TrPct; exch: TrPct; fromFirst: TrPct; trading: TrPct;
  maxDdMedian: number | null; maxDdMax: number; dllEvents: number; mllEvents: number; fundedStarted: number; fundedLost: number; fundedLive: number; withPayout: number;
  lostBeforePayout: number; lostAfterPayout: number; firstPayoutCal: TrPct; avgTraderPerFunded: number | null; avgCategoryDays: Record<string, number>; avgWeekendDays: number | null;
  firstTrade: TrPct; firstWin: TrPct; milestoneExch: Record<string, TrPct>; avgNoProfileDays: number; avgBelowPeak: number; avgCostsPassed: number | null; cifCal: TrCif; histCal: number[];
}
export interface TrAuditRow { key: string; mode: string; failed: number; fundedLost: number; sure: number; possible: number; none: number }
export interface TrAuditBreach {
  account: string; start: string; starts: number; day: string; phase: string; kind: string; tradeId: number; at: string; balanceBefore: number; dayStart: number; dayPnlBefore: number;
  dayHighBefore: number; dayLowBefore: number; highEod: number; dllLevel: number | null; mllLevel: number; qty: number; side: string; entry: number; stop: number; exit: number;
  exitReason: string; realizedUsd: number; openSureUsd: number; openMaxUsd: number; oldMaeUsd: number; oldCertainty: string; newCertainty: string; evidence: string; inB: string; bDay: string;
}
export interface TrCheck { no: number; title: string; result: string; ok: boolean; detail: string }
export interface TrRepro { variant: string; micros: number; mode: string; oldPassed: number; oldFailed: number; oldIncomplete: number; newPassed: number; newFailed: number; newIncomplete: number; match: boolean }
export interface TrWindows {
  windows: number; lessThan3WinDays: number; actualPass1: number; actualPass3: number; actualPass5: number; oracleQ5: number; oracleQ10: number; oracleQ40: number;
  tradedDays: TrPct; signals: TrPct; winDays: TrPct; net1: TrPct; bestDay1: TrPct;
  rows: { start: string; exchDays: number; tradedDays: number; signals: number; winners: number; winDays: number; net1: number; bestDay1: number; consistency: number | null; dd1: number; qNeeded: number | null }[];
}
export interface TrPayAgg {
  key: string; policy: string; fundedStarted: number; withPayout: number; payoutsTotal: number; avgPerPayout: number | null; medianPerPayout: number | null; grossTotal: number;
  traderTotal: number; firstFromStartCal: TrPct; firstFromFundedExch: TrPct; lostBefore: number; lostAfter: number; avgBufferAfter: number | null; minBufferAfter: number | null;
  live5: number; avgTraderPerFunded: number | null;
}
export interface TrSingleAcc { no: number; start: string; evalStatus: string; passDay: string | null; fundedStatus: string; end: string | null; payouts: number; gross: number; trader: number; endReason: string }
export interface TrSingle {
  key: string; mode: string; rebuy: boolean; accounts: TrSingleAcc[]; purchases: number; purchaseCost: number | null; traderTotal: number; grossTotal: number; netCashflow: number | null;
  firstPayoutDay: string | null; daysToFirstPayout: number | null; lostAccounts: number; daysWithoutAccount: number; note: string;
}
export interface TrStress { key: string; kind: string; label: string; passed: number; failed: number; incomplete: number; within14: number; medianCal: number | null; withPayout: number; avgTrader: number | null; listNet1: number; trades: number }
export interface TrMc {
  key: string; method: string; paths: number; passShare: number; within10Share: number; dllShare: number; mllEvalShare: number; mllFundedShare: number; lostAfterPayoutShare: number;
  payoutShare: number; ddMedian: number | null; ddP95: number | null; ddP99: number | null; firstPayoutMedian: number | null; firstPayoutP90: number | null; avgTrader: number | null;
}
export interface TrListStat { variant: string; slip: number; trades: number; net1: number; worstTrade: number; maxRawMaeUsd: number; maxOpenSureUsd: number; maxOpenMaxUsd: number; rawMaeExceedsPossible: number; ambiguous: number; tradesPerDay: number }
export interface TrRun {
  runId: string; createdUtc: string; sourceRun: string; configId: string; configNote: string; profile: LucidProfile; feePerSide: number; feeIsExample: boolean; tickSize: number;
  pointValue: number; days: number; from: string; to: string; mainMode: string; modes: string[]; scenarios: TrScenario[]; labels: Record<string, string>; lists: TrListStat[];
  repro: TrRepro[]; engineParityMismatches: number; audit: TrAuditRow[]; auditBreaches: TrAuditBreach[]; checks: TrCheck[]; aggregates: TrAgg[]; windows: TrWindows;
  payouts: TrPayAgg[]; singles: TrSingle[]; stress: TrStress[]; monteCarlo: TrMc[]; notes: string[]; challengeCostNote: string | null; seconds: number;
}
export interface TrRunSummary { runId: string; createdUtc: string; sourceRun: string; scenarios: number; simulations: number; mcPaths: number }
export interface TrSim {
  start: string; evalStatus: string; passDay: string | null; evalCertainty: string; exchDays: number; tradingDays: number; calDays: number | null; fromFirstTrade: number | null;
  firstTradeDay: string | null; firstWinDay: string | null; dllEval: number; consWait: number; maxDdEval: number; minBuffer: number; fundedStatus: string; fundedEnd: string | null;
  fundedCertainty: string; payouts: number; payoutTrader: number; firstPayoutDay: string | null; firstPayoutCalFromStart: number | null; firstPayoutExchFromFunded: number | null;
  dllFunded: number; maxDdFunded: number; minBufferAfterPayout: number; milestones: Record<string, string>; categories: Record<string, number>; noSignalNoProfile: number;
  daysBelowPeak: number; evalCosts: number;
}
export interface TrDay {
  day: string; phase: "Evaluation" | "Funded"; trades: number; skipped: number; skipReason: string | null; dayStart: number; dayPnl: number; balance: number; intradayLow: number;
  highEod: number; mll: number; dllLevel: number | null; profit: number; bestDay: number; consistencyPct: number | null; required: number; tradingDays: number; qualDays: number;
  cycleNet: number; possiblePayout: number; payout: number; maxQty: number; status: string; category: string; event: string | null; breach: string | null; uncertain: boolean;
}
export interface TrEvent {
  seq: number; at: string; day: string; phase: string; kind: string; status: string; reason: string; balance: number; profit: number; dayPnl: number; bestDay: number;
  consistencyPct: number | null; required: number; dllLevel: number | null; mll: number; buffer: number; tradingDays: number; winDays: number; qualDays: number; tradeId: number | null;
  long: boolean | null; qty: number; entry: number | null; stop: number | null; target: number | null; exit: number | null; net: number | null; riskUsd: number | null; maxQty: number;
}
export interface TrPayout { no: number; day: string; gross: number; trader: number; balanceAfter: number; bufferAfter: number; fundedDay: number }
export interface TrBreach {
  day: string; phase: string; kind: string; tradeId: number; at: string; balanceBefore: number; dayStart: number; highEod: number; dllLevel: number | null; mllLevel: number; qty: number;
  realizedUsd: number; openSureUsd: number; openMaxUsd: number; certainty: string; evidence: string;
}
export interface TrResult {
  start: string; evalStatus: string; passDay: string | null; firstTradeDay: string | null; evalExchangeDays: number; evalTradingDays: number; evalTrades: number; dllHitsEval: number;
  maxDdEval: number; minBufferEval: number; fundedStatus: string; fundedDays: number; fundedTrades: number; payouts: TrPayout[]; payoutGross: number; payoutTrader: number;
  breaches: TrBreach[]; days: TrDay[]; events: TrEvent[]; endIndex: number;
}
export interface TrTrade { id: number; day: string; session: string; entryUtc: string; exitUtc: string; long: boolean; entry: number; stop: number; target: number | null; exit: number; exitReason: string; net1: number; rPoints: number }
export interface TrAccount {
  run: string; scenario: string; label: string; mode: string; modeLabel: string; payout: string; profile: LucidProfile; sourceRun: string; single: TrSingle | null;
  accounts: TrResult[]; trades: TrTrade[];
}

export interface TrKey { scenario: string; mode: string }
const base = () => apiUrl("/api/backtest/ofv2/trader");
async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(url, { signal });
  if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
  return r.json() as Promise<T>;
}
export const traderApi = {
  runs: (signal?: AbortSignal) => getJson<TrRunSummary[]>(`${base()}/runs`, signal),
  run: (id: string, signal?: AbortSignal) => getJson<TrRun>(`${base()}/runs/${encodeURIComponent(id)}`, signal),
  sims: (id: string, k: TrKey, signal?: AbortSignal) => getJson<TrSim[]>(`${base()}/runs/${encodeURIComponent(id)}/sims?scenario=${encodeURIComponent(k.scenario)}&mode=${k.mode}`, signal),
  account: (id: string, k: TrKey & { start?: string | null; payout?: string; single?: boolean; rebuy?: boolean }, signal?: AbortSignal) =>
    getJson<TrAccount>(`${base()}/runs/${encodeURIComponent(id)}/account?${accountQuery(k)}`, signal),
  start: async () => {
    const r = await fetch(`${base()}/run`, { method: "POST" });
    if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
    return (await r.json()) as { runId: string };
  },
};
export function accountQuery(k: TrKey & { start?: string | null; payout?: string; single?: boolean; rebuy?: boolean }): string {
  const q = new URLSearchParams({ scenario: k.scenario, mode: k.mode });
  if (k.start) q.set("start", k.start);
  if (k.payout && k.payout !== "P0") q.set("payout", k.payout);
  if (k.single) q.set("single", "true");
  if (k.rebuy) q.set("rebuy", "true");
  return q.toString();
}

export const MODE_LABEL: Record<string, string> = { OpenSure: "offen (sicher)", OpenMax: "offen (höchstens)", Realized: "nur realisiert" };
export const POLICY_LABEL: Record<string, string> = { P0: "P0 · frühestmöglich", P1: "P1 · nur mit 1.000 Restabstand", P2: "P2 · Teilbetrag, 750 Puffer", P3: "P3 · fester 10-Tage-Rhythmus" };
export const STATUS_TONE: Record<string, string> = {
  READY: "#a9c3cf", WAITING_FOR_SETUP: "#a9c3cf", POSITION_OPEN: "#22b8f0", DAILY_TARGET_REACHED: "#3cf0a0", DAILY_LOSS_LOCKED: "#f0b429", CONSISTENCY_PENDING: "#f0b429",
  PROFIT_TARGET_REACHED: "#f0b429", EVALUATION_PASSED: "#3cf0a0", ACCOUNT_BREACHED: "#f0566a", DATA_INCOMPLETE: "#6b8399",
};
export const aggOf = (run: Pick<TrRun, "aggregates">, k: TrKey) => run.aggregates.find((a) => a.key === k.scenario && a.mode === k.mode) ?? null;
export const pct = (n: number, d: number) => (d > 0 ? Math.round((n / d) * 1000) / 10 : 0);

/** Kumulierter Anteil bestandener Konten bis Kalendertag t (Aalen-Johansen; Verlust = konkurrierendes Ereignis, Datenende = Zensierung). */
export function cifAt(c: TrCif, t: number): { pass: number; fail: number; atRisk: number } {
  let i = -1;
  for (let k = 0; k < c.t.length && c.t[k] <= t; k++) i = k;
  return i < 0 ? { pass: 0, fail: 0, atRisk: c.atRisk[0] ?? 0 } : { pass: c.pass[i], fail: c.fail[i], atRisk: c.atRisk[i] };
}

/** Pflicht-Vergleichstabelle (§19) – eine Zeile je Szenario im gewählten Verlustmodus. */
export function compareRows(run: Pick<TrRun, "aggregates" | "scenarios">, mode: string) {
  return run.scenarios.map((s) => aggOf(run, { scenario: s.key, mode })).filter((a): a is TrAgg => a !== null).map((a) => ({
    key: a.key, label: a.label, risk: a.risk, size: a.risk === "R0" ? `${run.scenarios.find((s) => s.key === a.key)?.contracts ?? 0} MNQ` : `Budget ${run.scenarios.find((s) => s.key === a.key)?.budget ?? 0}`,
    starts: a.starts, within14: a.within14Cal, observable14: a.observable14, passed: a.passed, failed: a.failed, incomplete: a.incomplete, medianCal: a.cal.median, medianExch: a.exch.median,
    maxDd: a.maxDdMax, dll: a.dllEvents, mll: a.mllEvents, funded: a.fundedStarted, withPayout: a.withPayout, firstPayout: a.firstPayoutCal.median,
    avgTrader: a.avgTraderPerFunded, lostAfter: a.lostAfterPayout,
  }));
}

export interface Jump { key: string; label: string; idx: number }
/** Sprungmarken im Konto-Replay – nur Ereignis-Indizes, keine Information aus der Zukunft des gewählten Schritts. */
export function jumpsOf(events: TrEvent[]): Jump[] {
  const out: Jump[] = [];
  const first = (key: string, label: string, f: (e: TrEvent) => boolean) => { const i = events.findIndex(f); if (i >= 0) out.push({ key, label, idx: i }); };
  first("first", "Erster Trade", (e) => e.kind === "Einstieg");
  const exits = events.map((e, i) => ({ e, i })).filter((x) => x.e.kind !== "Einstieg" && x.e.kind !== "Tagesende" && x.e.net != null);
  if (exits.length) {
    const best = exits.reduce((a, b) => ((b.e.net ?? 0) > (a.e.net ?? 0) ? b : a));
    const worst = exits.reduce((a, b) => ((b.e.net ?? 0) < (a.e.net ?? 0) ? b : a));
    if ((best.e.net ?? 0) > 0) out.push({ key: "best", label: "Größter Gewinner", idx: best.i });
    if ((worst.e.net ?? 0) < 0) out.push({ key: "worst", label: "Größter Verlierer", idx: worst.i });
  }
  let peak = -Infinity, dd = 0, ddIdx = -1, phase = "";
  events.forEach((e, i) => {
    if (e.phase !== phase) { phase = e.phase; peak = -Infinity; }
    peak = Math.max(peak, e.balance);
    if (peak - e.balance > dd) { dd = peak - e.balance; ddIdx = i; }
  });
  if (ddIdx >= 0 && dd > 0) out.push({ key: "dd", label: "Max. Drawdown", idx: ddIdx });
  first("dll", "Erste DLL-Sperre", (e) => e.kind === "Tagessperre");
  first("pass", "Bestanden", (e) => e.phase === "Evaluation" && e.kind === "Tagesende" && e.status === "EVALUATION_PASSED");
  first("payout", "Erste Auszahlung", (e) => e.kind === "Tagesende" && e.reason.includes("Auszahlung 1:"));
  first("breach", "Kontoverlust", (e) => e.kind === "Verletzung");
  return out.sort((a, b) => a.idx - b.idx);
}

/** Stand bis einschließlich Schritt idx (Tagesschluss-Kurve nur bis zum bekannten Tag). */
export function knownAt(events: TrEvent[], idx: number) {
  const i = Math.max(0, Math.min(events.length - 1, idx));
  const e = events[i];
  const days = new Set<string>();
  for (let k = 0; k <= i; k++) if (events[k].kind === "Tagesende") days.add(events[k].day);
  return { event: e, knownDays: days, trades: events.slice(0, i + 1).filter((x) => x.kind === "Ausstieg" || x.kind === "Verletzung" || x.kind === "Tagessperre").length };
}

/** Wochenklassen der Kalendertage bis bestanden (1–7, 8–14, …); nur bestandene Konten. */
export function weekBins(sims: Pick<TrSim, "evalStatus" | "calDays">[]): number[] {
  const days = sims.filter((s) => s.evalStatus === "bestanden" && s.calDays != null).map((s) => s.calDays as number);
  const out = new Array(Math.max(1, Math.ceil(Math.max(0, ...days) / 7))).fill(0);
  for (const d of days) out[Math.max(0, Math.ceil(d / 7) - 1)]++;
  return out;
}

/** Kalender der Startdaten: Woche × Wochentag, Wert = Kalendertage bis bestanden (oder Status). */
export function calendarCells(sims: TrSim[]) {
  return sims.map((s) => {
    const d = new Date(`${s.start}T12:00:00Z`);
    const dow = (d.getUTCDay() + 6) % 7;
    const jan1 = Date.UTC(d.getUTCFullYear(), 0, 1);
    const week = Math.floor((d.getTime() - jan1) / 86400000 / 7 + ((new Date(jan1).getUTCDay() + 6) % 7) / 7);
    return { start: s.start, week, dow, status: s.evalStatus, cal: s.calDays };
  });
}

/** Kernaussagen zu den 13 Fragen (§20) – nur aus gespeicherten Simulationswerten. */
export function answers(run: TrRun): { q: string; a: string }[] {
  const m = run.mainMode;
  const g = (k: string) => aggOf(run, { scenario: k, mode: m });
  const a3 = g("A-R0-3"), a4 = g("A-R0-4"), b4 = g("B-R0-4"), r1 = g("A-R1-250");
  const all = run.aggregates.filter((x) => x.mode === m);
  const best14 = all.reduce((x, y) => (y.within14Cal > x.within14Cal ? y : x), all[0]);
  const w = run.windows;
  const b = run.auditBreaches.filter((x) => x.account.startsWith("A-R0-4"));
  const fmt = (v: number | null | undefined) => (v == null ? "–" : v.toLocaleString("de-DE"));
  return [
    { q: "Sind 14 Tage realistisch?", a: `Historisch kaum: bestes Szenario ${best14?.label} – ${best14?.within14Cal} von ${best14?.observable14} beobachtbaren Starts in ≤ 14 Kalendertagen. ${w.lessThan3WinDays} von ${w.windows} 14-Tage-Fenstern hatten weniger als 3 Gewinntage.` },
    { q: "Wie oft hat V1 in zwei Wochen bestanden?", a: `A · 3 MNQ: ${a3?.within14Cal ?? "–"} · A · 4 MNQ: ${a4?.within14Cal ?? "–"} · B · 4 MNQ: ${b4?.within14Cal ?? "–"} (von je ~${a3?.observable14 ?? "–"} beobachtbaren Starts).` },
    { q: "Größter Zeitverlust?", a: `Tage ohne Signal: im Mittel ${fmt(a3?.avgCategoryDays["ohne Signal"])} von ${fmt(a3 ? Math.round(Object.values(a3.avgCategoryDays).reduce((x, y) => x + y, 0) * 10) / 10 : null)} Börsentagen (A · 3 MNQ, bestandene Konten); erster Trade nach median ${fmt(a3?.firstTrade.median)} Börsentagen.` },
    { q: "Wie stark bremst Consistency?", a: `A · 3 MNQ: Consistency-Wartetage im Mittel ${fmt(a3?.avgCategoryDays["Consistency-Warten"])}; A · 4 MNQ: ${fmt(a4?.avgCategoryDays["Consistency-Warten"])}.` },
    { q: "Sind die 55 Verluste technisch korrekt?", a: `Ja, unter der Annahme „offene Verluste zählen intraday“: ${b.reduce((s, x) => s + x.starts, 0)} Starts an ${b.length} Trades; der offene Verlust lag vollständig vor der Ausstiegskerze (${b.map((x) => x.newCertainty).join(", ")}). Mit „nur realisiert“: 0.` },
    { q: "Warum verlor B · 4 MNQ keines?", a: b[0]?.bDay ?? "–" },
    { q: "Folgen schlechterer Ausführung?", a: "Siehe Stress: Neusimulation 1–4 Ticks vs. reine Kosten auf identischen Trades (Neusimulation verschiebt Ziele mit dem Fill und wirkt dadurch milder)." },
    { q: "Welche Risikomodelle sind schneller / verlustärmer?", a: `R0 · 4 MNQ: Median ${fmt(a4?.cal.median)} KT, ${a4?.failed} Evaluationen verloren · R1-250: Median ${fmt(r1?.cal.median)} KT, ${r1?.failed} verloren, aber ${r1?.incomplete} unentschieden.` },
    { q: "Zeit bis zur ersten Auszahlung inkl. Evaluation?", a: `A · 3 MNQ: Median ${fmt(a3?.firstPayoutCal.median)} Kalendertage ab Start · B · 4 MNQ: ${fmt(b4?.firstPayoutCal.median)}.` },
    { q: "Auszahlung eines durchgehenden Kontos?", a: run.singles.filter((s) => !s.rebuy && s.mode === m).map((s) => `${run.labels[s.key] ?? s.key}: ${fmt(Math.round(s.traderTotal))} USD Trader-Anteil`).join(" · ") },
    { q: "Erhöht eine Auszahlung das spätere Verlustrisiko?", a: `Ja: die MLL wird bei 50.100 fixiert und der Kontostand sinkt. A · 3 MNQ P0: ${run.payouts.find((p) => p.key === "A-R0-3" && p.policy === "P0")?.lostAfter ?? "–"} Verluste nach Auszahlung, P1 (1.000 Restabstand): ${run.payouts.find((p) => p.key === "A-R0-3" && p.policy === "P1")?.lostAfter ?? "–"}.` },
    { q: "Verbleibende technische/statistische Probleme?", a: "Überlappende Starts, nur ~11 Monate / 142 Trades, offene Verluste aus 1m-Kerzen (Reihenfolge in der Ausstiegskerze), Gebühren als Beispielwert, Regel-Lücken (DLL-Reset, offene Verluste) als Annahme." },
    { q: "Was fehlt vor einem Forward-Test?", a: "Bestätigte Lucid-Regeln (offene Verluste, Automatisierung), echte Kommissionen, Out-of-Sample-Zeitraum, Paper-Forward mit identischer Signal-Engine und Tagesprotokoll." },
  ];
}
