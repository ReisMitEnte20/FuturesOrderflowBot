// LucidFlex 50K – 21 Kalendertage (docs/LUCID_21D_FREEZE.md): Typen, API und reine Hilfsfunktionen (Replay ohne Zukunft, 3-Wochen-Kalender,
// Tagesangaben, Vergleichszeilen). Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { LucidProfile } from "./lucidApi.ts";

export interface L21Model { key: string; label: string; kinds: string[] }
export interface L21Check { name: string; expected: string; actual: string; ok: boolean }
export interface L21Agg { model: string; qty: number; slip: number; mode: string; h: number; n: number; passed: number; lost: number; open: number; fundedLost: number; fundedOpen: number;
  payout: number; medianPassCal: number | null; vetoes: number; gapOverruns: number; startsWithVeto: number }
export interface L21Transition { model: string; base: string; h: number; n: number; newlyPassed: number; passMissed: number; newlyLost: number; lossPrevented: number; unchanged: number;
  distinctDays: number; newlyPassedStarts: string[]; passMissedStarts: string[]; newlyLostStarts: string[]; lossPreventedStarts: string[] }
export interface L21Cont { model: string; slip: number; trades: number; supplement: number; net: number; pf: number | null; winRate: number; maxDd: number; lossStreak: number; activeDays: number;
  greenDays: number; redDays: number; noSignalDays: number; netLondon: number; netNy: number; netWithoutBest5: number; months: Record<string, number>; ambiguous: number; blocks: Record<string, number> }
export interface L21Added { model: string; base: string; slip: number; netDiff: number; suppTrades: number; suppNet: number; displacedV1: number; displacedV1Net: number; extraV1: number;
  extraV1Net: number; extraGreenDays: number; extraGreenNet: number; extraRedDays: number; extraRedNet: number; shiftDays: number; shiftNet: number; v1FreeDays: number; v1FreeSuppDays: number;
  v1FreeSuppNet: number }
export interface L21Session { day: string; session: string; startUtc: string; rangeHigh: number | null; rangeLow: number | null; activation: string | null; long: boolean | null;
  pullback: string | null; confirm: string | null; priceSignal: boolean; priceBlock: string | null; deltaSignal: boolean; deltaBlock: string | null; tradeSkip: string | null }
export interface L21Run {
  runId: string; createdUtc: string; sourceRun: string; config: { feePerSideUsd: number; oldFeePerSideUsd: number; contracts: number[]; slipTicks: number[]; horizons: number[]; mainHorizon: number;
    maxEntriesPerDay: number; dayLossR: number; dataGaps: { day: string; session: string }[] };
  profile: LucidProfile; tickSize: number; pointValue: number; days: number; firstDay: string; lastDay: string; models: L21Model[]; checks: L21Check[]; startsPerH: Record<string, number>;
  coverage: Record<string, number>; priceBlocks: Record<string, number>; deltaBlocks: Record<string, number>; aggregates: L21Agg[]; transitions: L21Transition[]; continuous: L21Cont[];
  added: L21Added[]; nonOverlap: { start: string; end: string; eval: Record<string, string> }[]; decision: { text: string; value: string; ok: boolean }[]; verdict: string; verdictText: string;
  examples: { kind: string; start: string; text: string; day: string | null; session: string | null; tradeId: number | null }[]; notes: string[]; sessions: L21Session[]; seconds: number;
}
export interface L21RunSummary { runId: string; createdUtc: string; sourceRun: string; verdict: string }
export interface L21Outcome { start: string; eval: string; evalDay: string | null; evalCal: number | null; funded: string; firstPayoutDay: string | null; trades: number; supplement: number; profit: number }
export interface L21Trade { id: number; day: string; session: string; entryUtc: string; exitUtc: string; long: boolean; entry: number; stop: number; target: number | null; exit: number;
  exitReason: string; net1: number; kind: string; ambiguous: boolean }
export interface L21Day { day: string; phase: string; trades: number; skipped: number; skipReason: string | null; dayPnl: number; balance: number; intradayLow: number; mll: number;
  dllLevel: number | null; profit: number; bestDay: number; consistencyPct: number | null; required: number; tradingDays: number; status: string; category: string; event: string | null }
export interface L21Event { seq: number; at: string; day: string; phase: string; kind: string; status: string; reason: string; tradeId: number | null; net: number | null }
export interface L21Account { model: string; start: string; qty: number; slip: number; mode: string; h: number; cutoff: string; calendar: string[];
  result: { evalStatus: string; passDay: string | null; fundedStatus: string; days: L21Day[]; events: L21Event[]; taken: { day: string; phase: string; id: number; kind: string; qty: number; net: number }[];
    vetoes: number; gapOverruns: number; payouts: { day: string }[] };
  trades: L21Trade[]; dayR: Record<string, number | null> }
export interface L21Bar { t: string; open: number; high: number; low: number; close: number; delta: number | null; vwap: number | null }
export interface L21Replay { day: string; session: string; startUtc: string; endUtc: string; closeOutUtc: string; tick: number; rangeHigh: number | null; rangeLow: number | null;
  rangeKnownAt: string | null; activation: string | null; activationClose: string | null; long: boolean | null; pullback: string | null; confirm: string | null;
  price: { long: boolean; decidedAt: string; refPrice: number; stop: number } | null; priceBlock: string | null;
  delta: { long: boolean; decidedAt: string; refPrice: number; stop: number } | null; deltaBlock: string | null;
  bars: L21Bar[]; fives: { t: string; close: string; open: number; high: number; low: number; closePx: number; complete: boolean }[];
  trades: { id: number; kind: string; long: boolean; entryUtc: string; exitUtc: string; entry: number; stop: number; target: number | null; exit: number; exitReason: string; net1: number }[] }

const base = () => apiUrl("/api/backtest/ofv2/l21");
async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(url, { signal });
  if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
  return r.json() as Promise<T>;
}
const enc = encodeURIComponent;
export const l21Api = {
  runs: (signal?: AbortSignal) => getJson<L21RunSummary[]>(`${base()}/runs`, signal),
  run: (id: string, signal?: AbortSignal) => getJson<L21Run>(`${base()}/runs/${enc(id)}`, signal),
  outcomes: (id: string, model: string, signal?: AbortSignal) => getJson<L21Outcome[]>(`${base()}/runs/${enc(id)}/outcomes?model=${enc(model)}`, signal),
  account: (id: string, q: AccountKey, signal?: AbortSignal) => getJson<L21Account>(`${base()}/runs/${enc(id)}/account?${accountQuery21(q)}`, signal),
  replay: (id: string, day: string, session: string, signal?: AbortSignal) => getJson<L21Replay>(`${base()}/runs/${enc(id)}/replay?day=${enc(day)}&session=${enc(session)}`, signal),
  start: async (): Promise<{ runId: string }> => {
    const r = await fetch(`${base()}/run`, { method: "POST" });
    if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
    return r.json();
  },
};

export interface AccountKey { model: string; start: string; qty?: number; slip?: number; mode?: string; h?: number }
/** Kontoabfrage: Standardwerte (3 MNQ, 1 Tick, offen sicher, 21 Tage) weggelassen. */
export function accountQuery21(k: AccountKey): string {
  const p = new URLSearchParams({ model: k.model, start: k.start });
  if (k.qty != null && k.qty !== 3) p.set("qty", String(k.qty));
  if (k.slip != null && k.slip !== 1) p.set("slip", String(k.slip));
  if (k.mode && k.mode !== "OpenSure") p.set("mode", k.mode);
  if (k.h != null && k.h !== 21) p.set("h", String(k.h));
  return p.toString();
}

export const aggOf21 = (run: L21Run, model: string, h: number, qty = 3, slip = 1, mode = "OpenSure") =>
  run.aggregates.find((a) => a.model === model && a.h === h && a.qty === qty && a.slip === slip && a.mode === mode) ?? null;

/** Spanne über die Offene-Verlust-Modi (nur 1 Tick gerechnet): min–max bestanden/verloren. */
export function modeRange(run: L21Run, model: string, h: number, qty = 3) {
  const l = run.aggregates.filter((a) => a.model === model && a.h === h && a.qty === qty && a.slip === 1);
  if (l.length === 0) return null;
  const r = (f: (a: L21Agg) => number) => ({ min: Math.min(...l.map(f)), max: Math.max(...l.map(f)) });
  return { passed: r((a) => a.passed), lost: r((a) => a.lost) };
}

export interface CalCell { day: string; dow: number; week: number; inWindow: boolean }
/** Kalender ab Starttag: Wochen Mo–So; Tage vor dem Start (gleiche Woche) bleiben leer, Tag h endet bei Start + h − 1. */
export function calendar21(start: string, h = 21): CalCell[] {
  const s = new Date(`${start}T00:00:00Z`);
  const dow0 = (s.getUTCDay() + 6) % 7;
  const out: CalCell[] = [];
  for (let k = 0; k < h; k++) {
    const d = new Date(s.getTime() + k * 86400000);
    out.push({ day: d.toISOString().slice(0, 10), dow: (d.getUTCDay() + 6) % 7, week: Math.floor((dow0 + k) / 7), inWindow: true });
  }
  return out;
}

export interface DayInfo { day: string; traded: boolean; dayPnl: number | null; remaining: number | null; best: number | null; consistency: number | null; setups: string[]; block: string | null;
  status: string | null; balance: number | null }
/** Angaben je Kalendertag (Restbetrag bis Bestehen, bester Tag, Consistency, Setups, Sperrgrund). Kein Handelstag → nur Datum. */
export function dayInfo(acc: L21Account, day: string): DayInfo {
  const d = acc.result.days?.find((x) => x.day === day && x.phase === "Evaluation") ?? acc.result.days?.find((x) => x.day === day) ?? null;
  const tk = acc.result.taken.filter((t) => t.day === day);
  const blocks = (acc.result.events ?? []).filter((e) => e.day === day && e.kind === "Übersprungen").map((e) => e.reason);
  if (!d) return { day, traded: false, dayPnl: null, remaining: null, best: null, consistency: null, setups: [], block: null, status: null, balance: null };
  return {
    day, traded: tk.length > 0, dayPnl: d.dayPnl, remaining: d.phase === "Evaluation" ? Math.max(0, Math.round((d.required - d.profit) * 100) / 100) : null, best: d.bestDay,
    consistency: d.consistencyPct, setups: tk.map((t) => `${t.kind} ${t.qty} MNQ ${t.net >= 0 ? "+" : ""}${Math.round(t.net)}`), block: blocks[0] ?? d.skipReason ?? null,
    status: d.status, balance: d.balance,
  };
}

export interface ReplayView { bars: L21Bar[]; now: string | null; range: boolean; activation: string | null; pullback: string | null; confirm: string | null;
  signal: { long: boolean; decidedAt: string; refPrice: number; stop: number } | null; trades: { id: number; kind: string; entered: boolean; exited: boolean }[] }
/** Stand bis Kerze i (inkl.): nur bekannte Kerzen und Ereignisse, deren Zeitpunkt ≤ Schluss der Kerze i liegt – Zurückspulen zeigt nie Späteres. */
export function replayAt(r: L21Replay, i: number, withDelta = true): ReplayView {
  const k = Math.max(-1, Math.min(r.bars.length - 1, i));
  const bars = r.bars.slice(0, k + 1);
  const now = k >= 0 ? new Date(new Date(r.bars[k].t).getTime() + 60000).toISOString().replace(".000Z", "Z") : null;
  const known = (t: string | null | undefined) => t != null && now != null && t <= now;
  const closeOf = (t: string | null) => (t ? new Date(new Date(t).getTime() + 60000).toISOString().replace(".000Z", "Z") : null);
  const sig = withDelta ? r.delta : r.price;
  return {
    bars, now, range: known(r.rangeKnownAt), activation: known(r.activationClose) ? r.activation : null, pullback: known(closeOf(r.pullback)) ? r.pullback : null,
    confirm: known(closeOf(r.confirm)) ? r.confirm : null, signal: sig && known(sig.decidedAt) ? sig : null,
    // Fill = Open der Einstiegskerze: erst sichtbar, wenn diese Kerze gezeigt wird (nicht schon am Schluss der Signalkerze)
    trades: r.trades.filter((t) => t.kind !== (withDelta ? "OIP-P" : "OIP-D") && now != null && t.entryUtc < now).map((t) => ({ id: t.id, kind: t.kind, entered: true, exited: known(t.exitUtc) })),
  };
}

export const MODEL_COLOR: Record<string, string> = { M1: "#22b8f0", M2: "#a78bfa", M3: "#f0b429", M4: "#3cf0a0" };
export const BLOCK_LABEL: Record<string, string> = { POSITION_OPEN: "Position offen", MAX_ENTRIES: "max. 2 Einstiege", D9_STOP: "D9 (−2R)", SUPPLEMENT_AFTER_V1: "Ergänzung nach V1", ACCOUNT_VETO: "Konto-Veto" };
