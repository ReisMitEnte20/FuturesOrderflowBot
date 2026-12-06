// Client für den Smart POI Orderflow Scalper (/api/backtest/smartpoi). Regeln vor dem Lauf festgelegt: docs/SMART_POI_RULES.md.
// Reine Hilfsfunktionen (Zonenzustand zur Uhr, Antworten, Urteil) sind ohne DOM testbar. Nur Simulation – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { NyPocCellStat, NyPocCost, NyPocMetrics, NyPocMonteCarlo, NyPocPeriodRow, NyPocSelectionBias, NyPocTrade } from "./nypocApi.ts";
import type { ScalpV1 } from "./scalpApi.ts";

export type SpAccountKey = "Beide" | "London" | "NewYork";
export const SP_ACCOUNTS: { key: SpAccountKey; label: string }[] = [
  { key: "Beide", label: "London + New York" }, { key: "London", label: "London" }, { key: "NewYork", label: "New York" },
];
export const SP_EXITS = ["A", "B", "C", "D"] as const;
export type SpExitId = (typeof SP_EXITS)[number];
export const SP_STRATEGIES = ["A", "B", "C", "D", "E"] as const;
export const CONF_NAMES = ["Heavy Absorption", "Delta-Divergenz", "CVD-Divergenz", "Delta-Flip", "Volumen ohne Fortschritt", "Stacked Imbalance", "Exhaustion", "Volumenspitze", "Momentum-Shift"];

export interface SpAccount { key: SpAccountKey; label: string; sessions: number; trades: number; tradesPerSession: number | null; metrics: NyPocMetrics }
export interface SpCell {
  key: string; strategy: string; variant: string; exit: SpExitId; signals: number; accounts: SpAccount[]; grossNet: number; costStress: NyPocCost[];
  withoutBestDays: Record<string, number>; monthly: NyPocPeriodRow[]; quarters: NyPocPeriodRow[]; halves: NyPocPeriodRow[]; skips: Record<string, number>;
  corrV1: number | null; combinedNet: number | null; combinedMaxDd: number | null;
}
export interface SpSide { n: number; net: number; expectancy: number | null; winRate: number | null }
export interface SpAblation { strategy: string; indicator: string; label: string; exit: SpExitId; signals: number; evaluable: number; notEvaluable: number; base: SpSide; pass: SpSide; rejected: SpSide; losersPrevented: number; winnersExcluded: number }
export interface SpScoreBucket { key: string; n: number; net: number; mean: number | null; winRate: number | null; london: number; londonMean: number | null; newYork: number; newYorkMean: number | null }
export interface SpScoreTest { exit: string; n: number; rho: number; p: number; buckets: SpScoreBucket[]; meanHigh: number | null; meanLow: number | null; criterion1: boolean; criterion2: boolean; criterion3: boolean; accepted: boolean; verdict: string }
export interface SpPoiTypeRow { type: string; label: string; family: string; touches: number; reactionRate: number | null; avgStrength: number | null; breakRate: number | null; firstTouches: number; firstReactionRate: number | null; repeatTouches: number; repeatReactionRate: number | null; trades: number; tradeNet: number; tradeExpectancy: number | null; tradeWinRate: number | null }
export interface SpInfo { id: string; label: string }
export interface SpRun {
  runId: string; createdUtc: string; strategy: string; rulesDoc: string; frozenAt: string; feePerSide: number; slippageTicks: number; tickSize: number; pointValue: number;
  closeOutMinutes: number; from: string; to: string;
  coverage: { sessions: number; london: number; newYork: number; withPrevLondon: number; withPrevNy: number; withComposite: number; missingFootprintMinutes: number; zones: number; candidates: number; touches: number };
  strategies: SpInfo[]; variants: SpInfo[]; exits: SpInfo[]; cells: SpCell[]; monteCarlo: Record<string, NyPocMonteCarlo>; ablation: SpAblation[]; scoreTest: SpScoreTest;
  poiTypes: SpPoiTypeRow[]; v1: ScalpV1 | null; multipleTesting: NyPocSelectionBias; cellStats: NyPocCellStat[]; unavailable: { type: string; reason: string }[]; notes: string[];
}
export interface SpRunSummary { runId: string; createdUtc: string; period: string; cells: number; best: string; bestNet: number; candidates: number }
export interface SpFact { name: string; text: string; result: string }
export interface SpScorePart { name: string; points: number; text: string }
export interface SpCandidate {
  key: string; strategy: string; side: "Long" | "Short"; bar: number; decidedAt: string; zoneId: string; dynamic: boolean; zoneLow: number; zoneHigh: number; types: string[];
  families: string[]; touchNumber: number; stop: number; targetC: number | null; full: boolean | null; fullText: string; conf: (boolean | null)[]; score: number;
  scoreParts: SpScorePart[]; facts: SpFact[];
}
export interface SpZoneEvent { bar: number; kind: string; status: string; text: string; low: number; high: number; strength: number | null; touch: number | null }
export interface SpMember { type: string; family: string; label: string; low: number; high: number; knownBar: number; knownAt: string; ageDays: number }
export interface SpZone { id: string; createdBar: number; createdAt: string; low: number; high: number; status: string; invalidReason: string | null; invalidBar: number | null; members: SpMember[]; events: SpZoneEvent[] }
export interface SpBar {
  t: string; open: number; high: number; low: number; close: number; volume: number | null; delta: number | null; cvd: number | null; vwap: number | null; sd: number | null;
  devPoc: number | null; devVah: number | null; devVal: number | null; avwapHigh: number | null; avwapLow: number | null; atrz: number; trend5: number; haEvaluable: boolean;
  rows: [number, number, number][] | null;
}
export interface SpSession {
  session: string; day: string; grid: number; rawTick: number; startUtc: string; endUtc: string; closeOutUtc: string; note: string; unavailable: string[]; bars: SpBar[];
  swings: { bar: number; high: boolean; price: number; confirmBar: number }[];
  ha: { bar: number; side: string; price: number; volume: number; threshold: number }[];
  divergences: { bar: number; kind: "delta" | "cvd"; side: "Long" | "Short" }[];
  zones: SpZone[]; candidates: SpCandidate[];
}
export interface SpStopChange { at: string; effectiveFrom: string; from: number; to: number; text: string }
export interface SpIndResult { traded: boolean; net: number; reason: string }
export interface SpCandRow { id: number; key: string; strategy: string; session: string; day: string; long: boolean; bar: number; decidedAt: string; zoneId: string; types: string[]; touchNumber: number; stop: number; targetC: number | null; full: boolean | null; conf: (boolean | null)[]; score: number; ind: SpIndResult[] }
export interface SpTradeView { trade: NyPocTrade; candidate: SpCandRow; exitLabel: string; stopChanges: SpStopChange[]; consistent: boolean }
export type SpDecision = "gehandelt" | "abgelehnt" | "verworfen" | "nicht auswertbar";
export interface SpJournalRow {
  id: number; key: string; session: string; day: string; side: "Long" | "Short"; decidedAt: string; bar: number; zoneId: string; types: string[]; score: number; full: boolean | null;
  conf: (boolean | null)[]; touchNumber: number; stop: number; decision: SpDecision; reason: string; net: number | null; whatIf: SpIndResult | null;
}
export interface SpJournal { total: number; counts: Partial<Record<SpDecision, number>>; offset: number; indicator: string; rows: SpJournalRow[] }

const BASE = apiUrl("/api/backtest/smartpoi");
async function body<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) {
    let msg = `${what}: HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = `${what}: ${j.error}`; } catch { /* kein JSON */ }
    throw new Error(msg);
  }
  return (await r.json()) as T;
}
const enc = encodeURIComponent;
const cellQ = (s: string, v: string, x: string) => `strategy=${enc(s)}&variant=${enc(v)}&exit=${enc(x)}`;

export const smartPoiApi = {
  runs: (signal?: AbortSignal) => fetch(`${BASE}/runs`, { signal }).then((r) => body<SpRunSummary[]>(r, "Smart-POI-Läufe")),
  run: (id: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${enc(id)}`, { signal }).then((r) => body<SpRun>(r, "Smart-POI-Lauf")),
  trades: (id: string, s: string, v: string, x: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${enc(id)}/trades?${cellQ(s, v, x)}`, { signal }).then((r) => body<NyPocTrade[]>(r, "Trades")),
  trade: (id: string, s: string, v: string, x: string, rid: number, signal?: AbortSignal) => fetch(`${BASE}/runs/${enc(id)}/trade?${cellQ(s, v, x)}&rid=${rid}`, { signal }).then((r) => body<SpTradeView>(r, "Trade")),
  journal: (id: string, s: string, v: string, x: string, opts: { kind?: string; key?: string; offset?: number; limit?: number } = {}, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${enc(id)}/journal?${cellQ(s, v, x)}${opts.kind ? `&kind=${enc(opts.kind)}` : ""}${opts.key ? `&key=${enc(opts.key)}` : ""}&offset=${opts.offset ?? 0}&limit=${opts.limit ?? 200}`, { signal })
      .then((r) => body<SpJournal>(r, "Journal")),
  session: (session: string, day: string, signal?: AbortSignal) => fetch(`${BASE}/session?session=${enc(session)}&day=${enc(day)}`, { signal }).then((r) => body<SpSession>(r, "Session")),
};

// ------------------------------------------------------------------------------------------------ Kennzahlen
export const cellOf = (run: SpRun, s: string, v: string, x: string) => run.cells.find((c) => c.strategy === s && c.variant === v && c.exit === x) ?? null;
export const accOf = (c: SpCell | null, k: SpAccountKey = "Beide") => c?.accounts.find((a) => a.key === k) ?? null;
export const strategyLabel = (run: SpRun, s: string) => run.strategies.find((x) => x.id === s)?.label ?? s;
export const variantLabel = (run: SpRun, v: string) => run.variants.find((x) => x.id === v)?.label ?? v;

/** Urteil einer Zelle (gemeinsames Konto) – nur aus gespeicherten Zahlen. */
export function verdictOf(run: SpRun, c: SpCell): { ok: boolean; reasons: string[] } {
  const a = accOf(c), m = a?.metrics, r: string[] = [];
  if (!m || m.trades < 30) r.push("weniger als 30 Trades");
  if (!m || m.net <= 0) r.push("Netto nach Kosten ≤ 0");
  if (m && (m.profitFactor ?? 0) < 1.2) r.push(`Profit-Faktor ${m.profitFactor ?? "–"} < 1,2`);
  if ((c.withoutBestDays["5"] ?? -1) <= 0) r.push("ohne die 5 besten Tage negativ");
  const s2 = c.costStress.find((x) => x.slippageTicks === 2);
  if (s2 && s2.net <= 0) r.push("bei 2 Ticks Slippage negativ");
  const mc = run.monteCarlo[c.key]?.methods.find((x) => x.key === "dayblock");
  if (mc && mc.lossProbability > 5) r.push(`MC Verlust-P ${mc.lossProbability} %`);
  if (run.multipleTesting.candidate === c.key && run.multipleTesting.holm > 0.05) r.push("nach Mehrfachtest nicht signifikant");
  return { ok: r.length === 0, reasons: r };
}

export interface SpAnswers {
  pois: { best: SpPoiTypeRow[]; worst: SpPoiTypeRow[]; hvn: SpPoiTypeRow | null; swing: SpPoiTypeRow | null; firstRate: number | null; repeatRate: number | null };
  indicators: { id: string; label: string; better: number; evaluated: number; avgDelta: number | null; positive: number; prevented: number; excluded: number }[];
  london: SpCell | null; newYork: SpCell | null;
  exits: { exit: SpExitId; trades: number; net: number; netPerTrade: number | null; grossPerTrade: number | null }[];
  bestExit: SpExitId | null;
  frequency: { strategy: string; trades: number; perSession: number | null; gross: number; net: number; costs: number; costPerTrade: number | null }[];
  complement: SpCell | null;
  edge: { cell: SpCell; ok: boolean; reasons: string[] } | null;
  anyEdge: boolean;
}

/** Antworten auf die acht Leitfragen – berechnet aus dem gespeicherten Lauf (Basis Ausstieg A, wo nicht anders genannt). */
export function answersOf(run: SpRun, minTrades = 30): SpAnswers {
  const t = run.poiTypes.filter((p) => p.trades >= 100 && p.tradeExpectancy != null);
  const byExp = [...t].sort((a, b) => (b.tradeExpectancy ?? 0) - (a.tradeExpectancy ?? 0));
  const tot = (k: "first" | "repeat") => {
    const rows = run.poiTypes.filter((p) => (k === "first" ? p.firstTouches : p.repeatTouches) > 0);
    const n = rows.reduce((s, p) => s + (k === "first" ? p.firstTouches : p.repeatTouches), 0);
    const r = rows.reduce((s, p) => s + (k === "first" ? p.firstTouches * (p.firstReactionRate ?? 0) : p.repeatTouches * (p.repeatReactionRate ?? 0)), 0);
    return n > 0 ? Math.round((r / n) * 10) / 10 : null;
  };
  const inds = ["c1", "c2", "c3", "c4", "c5", "c6", "c7", "c8", "c9"].map((id, k) => {
    const rows = run.ablation.filter((a) => a.indicator === id && a.exit === "A" && a.pass.n >= 30 && a.base.expectancy != null && a.pass.expectancy != null);
    const deltas = rows.map((a) => a.pass.expectancy! - a.base.expectancy!);
    return {
      id, label: `B${k + 1} ${CONF_NAMES[k]}`, better: deltas.filter((d) => d > 0).length, evaluated: rows.length,
      avgDelta: deltas.length ? Math.round((deltas.reduce((s, d) => s + d, 0) / deltas.length) * 100) / 100 : null,
      positive: rows.filter((a) => (a.pass.expectancy ?? 0) > 0).length,
      prevented: rows.reduce((s, a) => s + a.losersPrevented, 0), excluded: rows.reduce((s, a) => s + a.winnersExcluded, 0),
    };
  });
  const best = (k: SpAccountKey) => run.cells.filter((c) => (accOf(c, k)?.trades ?? 0) >= minTrades)
    .sort((a, b) => accOf(b, k)!.metrics.net - accOf(a, k)!.metrics.net)[0] ?? null;
  const exits = SP_EXITS.map((x) => {
    const cs = run.cells.filter((c) => c.exit === x && c.variant === "basis");
    const trades = cs.reduce((s, c) => s + (accOf(c)?.trades ?? 0), 0), net = cs.reduce((s, c) => s + (accOf(c)?.metrics.net ?? 0), 0), gross = cs.reduce((s, c) => s + c.grossNet, 0);
    return { exit: x, trades, net: Math.round(net), netPerTrade: trades ? Math.round((net / trades) * 100) / 100 : null, grossPerTrade: trades ? Math.round((gross / trades) * 100) / 100 : null };
  });
  const bestExit = [...exits].filter((e) => e.netPerTrade != null).sort((a, b) => b.netPerTrade! - a.netPerTrade!)[0]?.exit ?? null;
  const frequency = run.strategies.map((s) => {
    const c = cellOf(run, s.id, "basis", "A"), a = accOf(c);
    const gross = c?.grossNet ?? 0, net = a?.metrics.net ?? 0;
    return { strategy: s.id, trades: a?.trades ?? 0, perSession: a?.tradesPerSession ?? null, gross, net, costs: Math.round(gross - net), costPerTrade: a?.trades ? Math.round(((gross - net) / a.trades) * 100) / 100 : null };
  });
  const complement = run.v1 ? run.cells.filter((c) => (accOf(c)?.trades ?? 0) >= minTrades && (accOf(c)?.metrics.net ?? 0) > 0 && (c.combinedNet ?? 0) > run.v1!.metrics.net)
    .sort((a, b) => Math.abs(a.corrV1 ?? 1) - Math.abs(b.corrV1 ?? 1) || (b.combinedNet ?? 0) - (a.combinedNet ?? 0))[0] ?? null : null;
  const top = run.cells.find((c) => c.key === run.multipleTesting.candidate) ?? null;
  const edge = top ? { cell: top, ...verdictOf(run, top) } : null;
  return {
    pois: { best: byExp.slice(0, 5), worst: byExp.slice(-5).reverse(), hvn: run.poiTypes.find((p) => p.type === "hvn") ?? null,
      swing: run.poiTypes.find((p) => p.type === "swing-low") ?? null, firstRate: tot("first"), repeatRate: tot("repeat") },
    indicators: inds, london: best("London"), newYork: best("NewYork"), exits, bestExit, frequency, complement, edge,
    anyEdge: run.cells.some((c) => verdictOf(run, c).ok),
  };
}

// ------------------------------------------------------------------------------------------------ Replay: Zustand zur Uhr
export interface SpZoneState {
  id: string; low: number; high: number; status: string; touches: number; createdBar: number; invalid: boolean; invalidReason: string | null;
  members: SpMember[]; events: SpZoneEvent[]; reactions: { bar: number; strength: number }[];
}

/** Zustand einer Zone nach dem Schluss der Kerze idx – nur aus Ereignissen bis idx (Zurückspulen entfernt alles Spätere). null = noch unbekannt. */
export function zoneAt(z: SpZone, idx: number): SpZoneState | null {
  if (z.createdBar > idx) return null;
  const ev = z.events.filter((e) => e.bar <= idx);
  if (ev.length === 0) return null;
  const last = ev[ev.length - 1];
  const inv = ev.find((e) => e.status === "Invalidiert" && e.kind === "Status") ?? null;
  return {
    id: z.id, low: last.low, high: last.high, status: [...ev].reverse().find((e) => e.kind === "Status" || e.kind === "Neu" || e.kind === "Reaktion" || e.kind === "Durchbruch")?.status ?? last.status,
    touches: ev.filter((e) => e.kind === "Berührung").length, createdBar: z.createdBar, invalid: !!inv, invalidReason: inv ? z.invalidReason : null,
    members: z.members.filter((m) => m.knownBar <= idx), events: ev, reactions: ev.filter((e) => e.kind === "Reaktion").map((e) => ({ bar: e.bar, strength: e.strength ?? 0 })),
  };
}

/** Alles, was nach dem Schluss der Kerze idx bekannt war. */
export function knownAt(s: SpSession, idx: number) {
  return {
    zones: s.zones.map((z) => zoneAt(z, idx)).filter((z): z is SpZoneState => z !== null),
    swings: s.swings.filter((x) => x.confirmBar <= idx),
    ha: s.ha.filter((x) => x.bar <= idx),
    divergences: s.divergences.filter((x) => x.bar <= idx),
    candidates: s.candidates.filter((x) => x.bar <= idx),
  };
}

/** Relevante Zonen nahe am Preis: aktiv (nicht invalidiert), nach Abstand sortiert, höchstens n. */
export function nearZones(zs: SpZoneState[], price: number, n = 6): SpZoneState[] {
  const d = (z: SpZoneState) => (price > z.high ? price - z.high : price < z.low ? z.low - price : 0);
  return zs.filter((z) => !z.invalid).sort((a, b) => d(a) - d(b) || a.id.localeCompare(b.id)).slice(0, n);
}

/** Zone unter einem Klick (Kerze, Preis): bekannt bis zur Kerze und Preis innerhalb der Grenzen; die schmalste gewinnt. */
export function zoneUnder(zs: SpZoneState[], slot: number, price: number): SpZoneState | null {
  return zs.filter((z) => z.createdBar < slot + 1 && price >= z.low && price <= z.high).sort((a, b) => (a.high - a.low) - (b.high - b.low))[0] ?? null;
}

/** Candidate-Key "A|NewYork|2026-03-03|57" → Teile. */
export function parseKey(key: string): { strategy: string; session: string; day: string; bar: number } | null {
  const m = /^([A-E])\|(London|NewYork)\|(\d{4}-\d{2}-\d{2})\|(\d+)$/.exec(key);
  return m ? { strategy: m[1], session: m[2], day: m[3], bar: Number(m[4]) } : null;
}
