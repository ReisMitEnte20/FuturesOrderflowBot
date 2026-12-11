// MNQ Orderflow Confluence Scalper V1 (docs/CONFLUENCE_SCALPER_V1_FREEZE.md): Typen, API und reine Hilfsfunktionen
// (Kopfzahlen, Größentabelle, Gegenprobe, Replay-Wissensstand ohne Zukunft). Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { LucidProfile } from "./lucidApi.ts";
import type { L21Account, L21Outcome } from "./l21Api.ts";

export interface CsVariantCfg { key: string; track: "H" | "T"; votes: number; label: string }
export interface CsExitCfg { key: string; label: string; stopTicks: number | null; targetTicks: number | null; structural: boolean; rMultiple: number | null }
export interface CsConfig {
  id: string; version: string; frozenAt: string; feePerSideUsd: number; feeSource: string; slipTicks: number[]; stressBufferTicks: number; contracts: number[];
  qualityContracts: number; legacyContracts: number; defaultContracts: number; horizons: number[]; mainHorizon: number; monthHorizon: number;
  variants: CsVariantCfg[]; exits: CsExitCfg[]; mainVariant: string; mainExit: string;
  counterCheck: { minutes: number[]; levelsTicks: number[]; stopTicks: number };
  monteCarlo: { paths: number; blockDays: number; seed: number }; bootstrap: { resamples: number; blockDays: number; seed: number; alpha: number };
}
export interface CsFillKey { key: string; label: string; slip: number; through: boolean; targetFirst: boolean }
export interface CsInvRow { track: string; day: string; session: string; status: string; use: string; minutes: number; missingFootprint: number; source: string; note: string }
export interface CsCheck { name: string; expected: string; actual: string; ok: boolean }
export interface CsQuality { variant: string; exit: string; fill: string; signals: number; trades: number; skipped: number; skipReasons: Record<string, number>; wins: number; losses: number;
  winRate: number; gross: number; fees: number; slippage: number; net: number; netPerTrade: number | null; pf: number | null; avgMfeTicks: number; avgMaeTicks: number; avgHoldMin: number;
  ambiguous: number; avgStopTicks: number; maxStopTicks: number; netLondon: number; netNy: number; netLong: number; netShort: number; months: Record<string, number>; withoutBest5Days: number }
export interface CsCont { variant: string; exit: string; fill: string; trades: number; net: number; pf: number | null; winRate: number; maxDd: number; lossStreak: number; activeDays: number;
  minutesInMarket: number; blockedPositionOpen: number }
export interface CsFlip { variant: string; exit: string; ambiguous: number; flipped: number; netMain: number; netOptimistic: number; verdict: string }
export interface CsProbeAgg { variant: string; levelTicks: number; minute: number; n: number; categories: Record<string, number>; hypothetical: number }
export interface CsComboRow { variant: string; combo: string; signals: number; trades: number; net: number; netPerTrade: number | null; winRate: number; medianWaitSec: number | null }
export interface CsThird { reactions: number; bothEntered: number; onlyH2: number; medianWaitSec: number; meanEntryShiftTicks: number; worseEntry: number; betterEntry: number;
  missedWinners: number; missedWinnersNet: number; avoidedLosers: number; avoidedLosersNet: number; netH2Same: number; netH3Same: number; exit: string }
export interface CsCounts { track: string; sessions: number; reactions: number; endReasons: Record<string, number>; states: Record<string, number>; withFirstConfirmation: number;
  evidence: Record<string, number>; rejectedHaMarkers: number; kindStatus: Record<string, Record<string, number>>; signals: Record<string, number>;
  independentReactions: Record<string, number>; signalDays: Record<string, number>; mergeBlocked: Record<string, number>; raw3Events: number; h3AfterMerge: number;
  combos: Record<string, Record<string, number>> }
export interface CsAgg { variant: string; exit: string; qty: number; fill: string; mode: string; h: number; n: number; notCovered: number; passed: number; lost: number; open: number;
  dllHits: number; vetoes: number; gapOverruns: number; medianPassCal: number | null; meanActiveDays: number; meanTrades: number; meanMinBuffer: number; meanNet: number;
  accountsWithVeto: number; accountsWithDll: number; uncertainLosses: number; stuck: number }
export interface CsTrans { variant: string; qty: number; h: number; n: number; newlyPassed: number; passMissed: number; newlyLost: number; lossPrevented: number; lossEvents: number; newlyLostStarts: string[] }
export interface CsMc { variant: string; exit: string; qty: number; h: number; len: number; paths: number; passed: number; lost: number; open: number; stuck: number }
export interface CsTest { variant: string; exit: string; meanDayNet: number; total: number; p: number; pHolm: number; significant: boolean }
export interface CsNonOverlap { variant: string; qty: number; h: number; n: number; passed: number; lost: number; stuck: number }
export interface CsProfitStop { variant: string; rule: string; h: number; n: number; passed: number; lost: number; open: number; blocked: number; blockedNet: number; contNet: number; contMaxDd: number }
export interface CsTSignal { variant: string; signalId: number; reactionId: number; decidedAt: string; long: boolean; combo: string; byC: boolean; fill: number | null; net: number | null;
  exitReason: string | null; skip: string | null; probe: Record<string, string> }
export interface CsTCompare { reactionKey: number; touch: string; long: boolean; zones: string; h2At: string | null; t2At: string | null; h3At: string | null; t3At: string | null; change2: string; change3: string }
export interface CsTickTrack { day: string; session: string; captureId: string; scale: string; trades: number; rxSettledAt: string | null; rxBars: number; reactions: number;
  evidence: Record<string, number>; signals: CsTSignal[]; compare: CsTCompare[]; unavailable: string[]; note: string }
export interface CsExample { kind: "winner" | "loser" | "rejected" | "blocked" | string; text: string; day: string; session: string; signalId: number | null; reactionId: number | null;
  start: string | null; variant: string | null; exit: string | null }
export interface CsRun {
  runId: string; createdUtc: string; version: string; configHash: string; dataHash: string; config: CsConfig; profile: LucidProfile; tickSize: number; pointValue: number;
  days: number; firstDay: string; lastDay: string; fills: CsFillKey[]; inventory: CsInvRow[]; checks: CsCheck[]; counts: CsCounts[]; quality: CsQuality[]; continuous: CsCont[];
  flips: CsFlip[]; probes: CsProbeAgg[]; combos: CsComboRow[]; third: CsThird | null; startsPerH: Record<string, number>; excludedPerH: Record<string, number>;
  aggregates: CsAgg[]; transitions: CsTrans[]; monteCarlo: CsMc[]; tests: CsTest[]; nonOverlap: CsNonOverlap[]; profitStop: CsProfitStop[]; ticks: CsTickTrack[];
  examples: CsExample[]; notes: string[]; seconds: number;
}
export interface CsRunSummary { runId: string; createdUtc: string; version: string; signalsH2: number; netH2E2: number }
export interface CsProbe { levelTicks: number; category: "ziel" | "stop" | "mehrdeutig" | "keiner" | "daten" | string; minute: number | null; covered: number; hypothetical: boolean }
export interface CsJournalRow { signalId: number; reactionId: number; variant: string; exitKey: string; day: string; session: string; long: boolean; decidedAt: string; firstConfAt: string;
  combo: string; votes: number; rawKinds: number; rawSignals: number; zones: string; refPrice: number; extreme: number; entryUtc: string | null; entry: number | null; stop: number | null;
  target: number | null; exitUtc: string | null; exit: number | null; exitReason: string | null; ambiguous: boolean; gross: number | null; fees: number | null; slippage: number | null;
  net: number | null; netOptimistic: number | null; mfeTicks: number | null; maeTicks: number | null; holdMin: number | null; skip: string | null; probe: CsProbe[] }
export type CsAccount = L21Account & { skipped: { id: number; kind: string; day: string; session: string; entryUtc: string; long: boolean; net1: number; code: string }[] };

// ---- Replay-Dokument (sessions/, ticks/)
export interface CsZone { id: number; type: string; label: string; source: string; lo: number; hi: number; grid: number; origin: string; availableFrom: string; rebuild: boolean }
export interface CsEvidence { id: number; kind: "A" | "B" | "C" | "D"; long: boolean; bar: number; eventBar: number; knownAt: string; price: number; priceHi: number; source: string;
  quality: string; detail: string; volume: number | null; threshold: number | null; tradeIndex: number | null; revokedAt: string | null; revokeReason: string | null }
export interface CsStep { at: string; kind: string; text: string }
export interface CsReaction { id: number; long: boolean; lo: number; hi: number; zoneIds: number[]; zoneTypes: string[]; touchBar: number; touchAt: string; extreme: number;
  firstConfAt: string | null; windowEnd: string | null; state: string; endReason: string | null; endAt: string | null; evidence: number[]; steps: CsStep[];
  signals: Record<string, number>; status: Record<string, string>; mergeBlocked: number[] }
export interface CsSignal { id: number; reactionId: number; threshold: number; long: boolean; bar: number; decidedAt: string; refPrice: number; extreme: number; votes: number;
  rawKinds: number; rawSignals: number; combo: string; evidenceIds: number[]; firstConfAt: string; byC: boolean; triggerTrade: number | null }
export interface CsHaMark { bar: number; side: string; price: number; volume: number; threshold: number; lowerWick: boolean; upperWick: boolean }
export interface CsDetail { zones: CsZone[]; evidence: CsEvidence[]; reactions: CsReaction[]; signals: CsSignal[]; haMarks: CsHaMark[]; vwap: (number | null)[]; delta: (number | null)[];
  cvd: (number | null)[]; haEvaluable: boolean[]; unavailable: string[]; rejected: { kind: string; bar: number; text?: string }[] }
export interface CsBar { t: string; open: number; high: number; low: number; close: number; delta?: number | null; vwap?: number | null }
export interface CsFive { t: string; close: string; open: number; high: number; low: number; closePx: number; complete: boolean }
/** Footprint-Zeile je Minute: [Preis, Bid, Ask] im Raster. */
export type CsFpRow = [number, number, number];
export interface CsSessionDoc { day: string; session: string; track: "H"; startUtc: string; endUtc: string; closeOutUtc: string; tick: number; grid: number; bars: CsBar[]; fives: CsFive[];
  footprint: (CsFpRow[] | null)[]; detail: CsDetail; trades: CsJournalRow[] }
export interface CsRxBar { i: number; t: string; closedAt: string; open: number; high: number; low: number; close: number; delta: number; volume: number }
export interface CsTickDoc { day: string; session: string; track: "T"; startUtc: string; endUtc: string; closeOutUtc: string; tick: number; grid: number; rx: CsRxBar[]; bars: CsBar[];
  s0: number; doc: CsDetail; docH: CsDetail; fp: (CsFpRow[] | null)[]; signals: CsTSignal[] }

const base = () => apiUrl("/api/backtest/ofv2/cs1");
async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(url, { signal });
  if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
  return r.json() as Promise<T>;
}
const enc = encodeURIComponent;
export const cs1Api = {
  runs: (signal?: AbortSignal) => getJson<CsRunSummary[]>(`${base()}/runs`, signal),
  run: (id: string, signal?: AbortSignal) => getJson<CsRun>(`${base()}/runs/${enc(id)}`, signal),
  journal: (id: string, v: string, x: string, signal?: AbortSignal) => getJson<CsJournalRow[]>(`${base()}/runs/${enc(id)}/journal?v=${enc(v)}&x=${enc(x)}`, signal),
  outcomes: (id: string, v: string, x: string, qty: number, h: number, signal?: AbortSignal) =>
    getJson<L21Outcome[]>(`${base()}/runs/${enc(id)}/outcomes?v=${enc(v)}&x=${enc(x)}&qty=${qty}&h=${h}`, signal),
  account: (id: string, v: string, x: string, start: string, qty: number, h: number, signal?: AbortSignal) =>
    getJson<CsAccount>(`${base()}/runs/${enc(id)}/account?v=${enc(v)}&x=${enc(x)}&start=${enc(start)}&qty=${qty}&h=${h}`, signal),
  session: (id: string, day: string, session: string, x: string, signal?: AbortSignal) =>
    getJson<CsSessionDoc>(`${base()}/runs/${enc(id)}/session?day=${enc(day)}&session=${enc(session)}&x=${enc(x)}`, signal),
  ticks: (id: string, day: string, session: string, signal?: AbortSignal) => getJson<CsTickDoc>(`${base()}/runs/${enc(id)}/ticks?day=${enc(day)}&session=${enc(session)}`, signal),
  start: async (): Promise<{ runId: string }> => {
    const r = await fetch(`${base()}/run`, { method: "POST" });
    if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
    return r.json();
  },
};

// ------------------------------------------------------------------ Kopfzahlen und Größen
/** Größen der Auswertung: Einstiegsqualität (1 MNQ), alter Vergleich (3 MNQ), dann die Evaluationsgrößen. */
export const csSizes = (run: CsRun) => [run.config.qualityContracts, run.config.legacyContracts, ...run.config.contracts].filter((x, i, a) => a.indexOf(x) === i);
export const aggCs = (run: CsRun, v: string, x: string, qty: number, h: number, fill = "main", mode = "OpenSure") =>
  run.aggregates.find((a) => a.variant === v && a.exit === x && a.qty === qty && a.h === h && a.fill === fill && a.mode === mode) ?? null;

export interface CsHead { n: number; passed: number; lost: number; stuck: number; open: number; notCovered: number; medianPassCal: number | null; vetoes: number; gapOverruns: number }
/** Oberste Zeile: bestanden / verloren / offen (davon festgefahren) / nicht abgedeckt für Variante, Exit, Größe und Horizont. */
export function headCs(run: CsRun, v: string, x: string, qty: number, h: number): CsHead | null {
  const a = aggCs(run, v, x, qty, h);
  if (!a) return null;
  return { n: a.n, passed: a.passed, lost: a.lost, stuck: a.stuck, open: a.open, notCovered: a.notCovered, medianPassCal: a.medianPassCal, vetoes: a.vetoes, gapOverruns: a.gapOverruns };
}

export interface CsSizeRow { qty: number; n: number; passed: number; lost: number; stuck: number; open: number; failedEffective: number; medianPassCal: number | null;
  meanTrades: number; vetoes: number; mcPassed: number | null; mcStuck: number | null; mcPaths: number | null; trans: CsTrans | null; non: CsNonOverlap | null; base: boolean }
/**
 * Größentabelle eines Horizonts: bestanden UND verloren je Größe; „festgefahren" (letzte Entscheidung = Konto-Veto) zählt als faktischer Ausfall
 * (failedEffective = verloren + festgefahren). MC/Übergänge/nicht überlappend nur für die Evaluationsgrößen.
 */
export function sizeRows(run: CsRun, v: string, x: string, h: number): CsSizeRow[] {
  return csSizes(run).map((q) => {
    const a = aggCs(run, v, x, q, h);
    const mc = run.monteCarlo.find((m) => m.variant === v && m.exit === x && m.qty === q && m.h === h) ?? null;
    return {
      qty: q, n: a?.n ?? 0, passed: a?.passed ?? 0, lost: a?.lost ?? 0, stuck: a?.stuck ?? 0, open: a?.open ?? 0, failedEffective: (a?.lost ?? 0) + (a?.stuck ?? 0),
      medianPassCal: a?.medianPassCal ?? null, meanTrades: a?.meanTrades ?? 0, vetoes: a?.vetoes ?? 0,
      mcPassed: mc?.passed ?? null, mcStuck: mc?.stuck ?? null, mcPaths: mc?.paths ?? null,
      trans: run.transitions.find((t) => t.variant === v && t.qty === q && t.h === h) ?? null,
      non: run.nonOverlap.find((t) => t.variant === v && t.qty === q && t.h === h) ?? null,
      base: q === run.config.defaultContracts,
    };
  });
}

export const PROBE_CATS = ["ziel", "stop", "mehrdeutig", "keiner", "daten"] as const;
export const PROBE_LABEL: Record<string, string> = { ziel: "Ziel zuerst", stop: "Stop zuerst", mehrdeutig: "gleiche Minute", keiner: "keins erreicht", daten: "Daten fehlen" };
/** Gegenprobe: Anteil „Ziel vor Stop (40 Ticks)" je Zielweite zu einer Minute. */
export function probeRows(run: CsRun, v: string, minute: number) {
  return run.probes.filter((p) => p.variant === v && p.minute === minute).sort((a, b) => a.levelTicks - b.levelTicks).map((p) => {
    const z = p.categories.ziel ?? 0, s = p.categories.stop ?? 0;
    return { level: p.levelTicks, n: p.n, cats: PROBE_CATS.map((c) => p.categories[c] ?? 0), hitRate: z + s > 0 ? z / (z + s) : null, hypothetical: p.hypothetical };
  });
}
/** Gewinnschwelle einer Ziel-/Stopweite vor Kosten: Trefferquote, ab der +Ziel × p − Stop × (1−p) > 0. */
export const breakEven = (targetTicks: number, stopTicks: number) => stopTicks / (targetTicks + stopTicks);

// ------------------------------------------------------------------ Replay: Wissensstand zu einem Zeitpunkt (keine Zukunft)
const ms = (s: string | null | undefined) => (s ? Date.parse(s) : Number.POSITIVE_INFINITY);
/** „Jetzt" eines Replay-Schritts = Schluss der Minute (Minutenschluss-Spur). */
export const csNow = (bars: CsBar[], step: number) => (bars.length === 0 ? 0 : Date.parse(bars[Math.max(0, Math.min(step, bars.length - 1))].t) + 60_000);
/** Erster Schritt, an dem ein Zeitpunkt bekannt ist (Klick auf Element → erste Sichtung). */
export function stepOf(bars: CsBar[], at: string | null): number {
  if (!at || bars.length === 0) return 0;
  const t = Date.parse(at);
  for (let i = 0; i < bars.length; i++) if (Date.parse(bars[i].t) + 60_000 >= t) return i;
  return bars.length - 1;
}

/** Stimmen wie im C#-Kern (ConfluenceScalperV1.Votes): A und D derselben Schubkerze zählen einmal. */
export function votesOf(ev: Pick<CsEvidence, "kind" | "eventBar">[]): { votes: number; rawKinds: number; rawSignals: number; combo: string } {
  const a = new Set(ev.filter((e) => e.kind === "A").map((e) => e.eventBar)), d = new Set(ev.filter((e) => e.kind === "D").map((e) => e.eventBar));
  const b = ev.some((e) => e.kind === "B"), c = ev.some((e) => e.kind === "C");
  const ad = a.size === 0 && d.size === 0 ? 0 : a.size > 0 && d.size > 0 && [...a].some((x) => [...d].some((y) => y !== x)) ? 2 : 1;
  const parts: string[] = [];
  if (a.size > 0 && d.size > 0) parts.push(ad === 2 ? "A+D" : "A/D"); else if (a.size > 0) parts.push("A"); else if (d.size > 0) parts.push("D");
  if (b) parts.push("B");
  if (c) parts.push("C");
  return { votes: ad + (b ? 1 : 0) + (c ? 1 : 0), rawKinds: (a.size > 0 ? 1 : 0) + (d.size > 0 ? 1 : 0) + (b ? 1 : 0) + (c ? 1 : 0), rawSignals: ev.length, combo: parts.length ? parts.join("+") : "–" };
}

export type KindState = "erfüllt" | "widerrufen" | "nicht erfüllt" | "nicht auswertbar" | "offen";
export interface CsReactionAt { r: CsReaction; ended: boolean; state: string; steps: CsStep[]; evidence: (CsEvidence & { revoked: boolean })[]; kinds: Record<string, KindState>;
  votes: ReturnType<typeof votesOf>; signals: CsSignal[]; windowOpen: boolean }
export interface CsKnown { zones: CsZone[]; evidence: (CsEvidence & { revoked: boolean })[]; reactions: CsReactionAt[]; signals: CsSignal[]; haMarks: CsHaMark[] }
/** Alles, was zum Zeitpunkt now bekannt war: Zonen ab availableFrom, Bestätigungen ab knownAt (Widerruf ab revokedAt), Reaktionen ab Berührung, Signale ab Entscheidung,
 *  HA-Marker ab Schluss ihrer Kerze (barClose: Kerzenindex → Schlusszeit in ms). */
export function knownAt(d: CsDetail, now: number, barClose: (bar: number) => number = () => Number.POSITIVE_INFINITY): CsKnown {
  const evidence = d.evidence.filter((e) => ms(e.knownAt) <= now).map((e) => ({ ...e, revoked: ms(e.revokedAt) <= now }));
  const byId = new Map(evidence.map((e) => [e.id, e]));
  const signals = d.signals.filter((s) => ms(s.decidedAt) <= now);
  const reactions = d.reactions.filter((r) => ms(r.touchAt) <= now).map((r) => {
    const ended = ms(r.endAt) <= now;
    const ev = r.evidence.map((id) => byId.get(id)).filter((e): e is CsEvidence & { revoked: boolean } => e != null);
    const valid = ev.filter((e) => !e.revoked);
    const kinds: Record<string, KindState> = {};
    for (const k of ["A", "B", "C", "D"]) {
      kinds[k] = valid.some((e) => e.kind === k) ? "erfüllt" : ev.some((e) => e.kind === k) ? "widerrufen"
        : r.status[k] === "nicht auswertbar" ? "nicht auswertbar" : ended ? "nicht erfüllt" : "offen";
    }
    const sig = signals.filter((s) => s.reactionId === r.id);
    const v = votesOf(valid);
    const windowOpen = r.windowEnd != null && ms(r.firstConfAt) <= now && now < ms(r.windowEnd) && !ended;
    const state = ended ? r.state : sig.length > 0 ? "Signal" : v.votes > 0 ? `${v.votes} unabhängige Bestätigung${v.votes > 1 ? "en" : ""}` : "berührt";
    return { r, ended, state, steps: r.steps.filter((s) => ms(s.at) <= now), evidence: ev, kinds, votes: v, signals: sig, windowOpen };
  });
  return { zones: d.zones.filter((z) => ms(z.availableFrom) <= now), evidence, reactions, signals, haMarks: d.haMarks.filter((m) => barClose(m.bar) <= now) };
}

/** Zeile des Bestätigungs-Panels: „3 Rohsignale · 2 unabhängige Bestätigungen". */
export const panelLine = (v: { votes: number; rawSignals: number }) =>
  `${v.rawSignals} Rohsignal${v.rawSignals === 1 ? "" : "e"} · ${v.votes} unabhängige Bestätigung${v.votes === 1 ? "" : "en"}`;

export const END_LABEL: Record<string, string> = { ZONE_BREAK: "Zone gebrochen", NO_CONFIRMATION: "keine Bestätigung (Beobachtung abgelaufen)", WINDOW: "5-Minuten-Fenster abgelaufen",
  COUNTER_SIGNAL: "Gegensignal", SESSION_END: "Sessionende", DATA_GAP: "Datenlücke", SIGNAL: "Signal" };
export const SKIP_LABEL: Record<string, string> = { POSITION_OPEN: "Position offen", ACCOUNT_VETO: "Konto-Veto", EVALUATION_PASSED: "bestanden – keine Einstiege mehr" };
export const KIND_LABEL: Record<string, string> = { A: "A Heavy Absorption", B: "B Delta-/CVD-Divergenz", C: "C 4RxV-Gegenreaktion", D: "D Aggressoren ohne Fortschritt" };
