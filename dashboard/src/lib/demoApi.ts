// ATAS-Demo-Bot (B/R0): Status „Jetzt“, Journal-Trades, Replay, Ergebnisse. Typen, API und reine Hilfsfunktionen (ohne React, mit node --test prüfbar).
// Nur LESEN – das Dashboard sendet keine Orders. Bedienung (scharf schalten, stoppen, glattstellen) ausschließlich in ATAS.
import { apiUrl } from "./apiBase.ts";
import type { MoneyRun, Persp } from "./moneyApi.ts";

export const FILL_DEMO = "ATAS-Demo-Fill", FILL_MODEL = "Modell-Fill", LUCID_SIM = "Lucid-Kontosimulation";

export interface DemoInstall { installed: boolean; strategiesDir: string; version: string | null; git: string | null; builtUtc: string | null; note: string }
export interface DemoPosition { side: string; qty: number; avg: number; stop: number; target: number; signalId: string | null }
export interface DemoNow {
  state: string; headline: string; why: string; adapterReporting: boolean; statusAgeText: string | null; feed: string; feedText: string; armed: boolean | null;
  ordersAllowed: boolean | null; blockers: string[]; account: string | null; mode: string | null; contract: string | null; strategy: string | null; strategyVersion: string | null;
  adapterVersion: string | null; runId: string | null; position: DemoPosition | null; haltReason: string | null; journalRoot: string; install: DemoInstall;
  lastTradeMarketUtc: string | null; updatedUtc: string | null;
}
export interface DemoFill { kind: string; role: string; time: string; qty: number; price: number; fee: number | null; feeSource: string | null; tag: string | null }
export interface DemoTrade {
  runId: string; signalId: string; kind: string; session: string; day: string; side: string; decidedAt: string; ref: number; stop: number; decision: string; blockers: string[];
  signalText: string | null; demoEntry: number | null; demoExit: number | null; demoQty: number; demoExitReason: string | null; demoExitTime: string | null; demoPoints: number | null;
  demoNetUsd: number | null; demoFeeSource: string | null; modelEntry: number | null; modelExit: number | null; modelExitReason: string | null; modelSkip: string | null;
  modelPoints: number | null; modelNetUsd: number | null; hasTicks: boolean; hasBars: boolean; fills: DemoFill[]; technicalTest: boolean;
}
export interface DemoBar { t: string; o: number; h: number; l: number; c: number; v: number }
export interface DemoTick { t: number; p: number; v: number; s: number }
export interface DemoEvent { t: number; type: string; label: string; px: number | null; stop: number | null; target: number | null; fillKind: string | null; side: string | null }
export interface DemoReplay { trade: DemoTrade; resolution: "ticks" | "minuten" | "keine"; resolutionText: string; startMs: number; endMs: number; bars: DemoBar[]; ticks: DemoTick[]; events: DemoEvent[]; dataRef: string }

async function j<T>(path: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(apiUrl(path), { signal });
  const body = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error((body as { error?: string }).error ?? `HTTP ${r.status}`);
  return body as T;
}
export const demoApi = {
  now: (signal?: AbortSignal) => j<DemoNow>("/api/demo/now", signal),
  trades: (history = false, signal?: AbortSignal) => j<DemoTrade[]>(`/api/demo/trades?history=${history}`, signal),
  replay: (run: string, sig: string, history = false, signal?: AbortSignal) =>
    j<DemoReplay>(`/api/demo/replay?run=${encodeURIComponent(run)}&sig=${encodeURIComponent(sig)}&history=${history}`, signal),
};

// ------------------------------------------------------------------ Jetzt

export type Tone = "ok" | "wait" | "warn" | "stop" | "off";
/** Ein Wort + Farbe für die große Statuszeile. „Feed lebt, kein Signal“ (wait) sieht anders aus als „Feed unterbrochen“ (warn). */
export function nowTone(n: Pick<DemoNow, "state" | "feed" | "adapterReporting">): { tone: Tone; word: string } {
  if (!n.adapterReporting) return { tone: "off", word: "AUS" };
  if (n.state === "gesperrt") return { tone: "stop", word: "GESPERRT" };
  if (n.state === "Position" || n.state === "Einstieg läuft" || n.state === "schließt") return { tone: "ok", word: "POSITION" };
  if (n.feed === "unterbrochen" || n.feed === "unbekannt") return { tone: "warn", word: "FEED UNTERBROCHEN" };
  if (n.state === "nicht scharf") return { tone: "off", word: "NICHT SCHARF" };
  return { tone: "wait", word: n.feed === "lebt" ? "WARTET · FEED LEBT" : "WARTET · MARKT RUHIG" };
}

// ------------------------------------------------------------------ Replay (nur Bekanntes bis zur Uhr)

/** Ereignisse bis zur Uhr (Rückspulen blendet spätere aus). */
export function eventsAt(ev: readonly DemoEvent[], clockMs: number): DemoEvent[] { return ev.filter((e) => e.t <= clockMs); }

/** Index des letzten Trades mit Zeit ≤ Uhr (−1 = noch keiner). */
export function tickIndexAt(ticks: readonly DemoTick[], clockMs: number): number {
  let lo = 0, hi = ticks.length - 1, ans = -1;
  while (lo <= hi) { const m = (lo + hi) >> 1; if (ticks[m].t <= clockMs) { ans = m; lo = m + 1; } else hi = m - 1; }
  return ans;
}

/** Nur Minutendaten: Kerze erscheint erst nach ihrem Schluss ganz (offen gekennzeichnet, kein Tick-Wachstum). */
export function barsAt(bars: readonly DemoBar[], clockMs: number): DemoBar[] { return bars.filter((b) => Date.parse(b.t) + 60_000 <= clockMs); }

/** Aktueller Stop/Ziel bis zur Uhr (letzte Schutz-Meldung). */
export function protectionAt(ev: readonly DemoEvent[], clockMs: number): { stop: number | null; target: number | null } {
  let stop: number | null = null, target: number | null = null;
  for (const e of ev) {
    if (e.t > clockMs) break;
    if (e.type === "protect-send" || e.type === "protect-change") { if (e.stop != null) stop = e.stop; if (e.target != null) target = e.target; }
    if (e.type === "exit") { stop = null; target = null; }
  }
  return { stop, target };
}

/** Modell-Stop/-Ziel (Shadow) zwischen Modell-Fill und Modell-Ausstieg – getrennt vom Demo-Schutz. */
export function modelProtectionAt(ev: readonly DemoEvent[], clockMs: number): { stop: number | null; target: number | null } {
  let stop: number | null = null, target: number | null = null;
  for (const e of ev) {
    if (e.t > clockMs) break;
    if (e.type === "model-fill") { stop = e.stop; target = e.target; }
    if (e.type === "model-exit") { stop = null; target = null; }
  }
  return { stop, target };
}

/** Startposition: kurz vor dem Signal (Signal − 2 min, nicht vor Datenbeginn), pausiert. */
export function replayStart(r: Pick<DemoReplay, "startMs" | "trade">): number {
  return Math.max(r.startMs, Date.parse(r.trade.decidedAt) - 2 * 60_000);
}

// ------------------------------------------------------------------ Ergebnisse: Auszahlungen zuerst

export interface PayoutHeadline { h: number; known: number; unknown: number; withMoney: number; zero: number; total: number; median: number | null; basis: string }
/** Wie viele bekamen Geld, wie viel insgesamt, auf welcher Basis – je Stichtag. Null-Zahlung und „unbekannt“ getrennt. */
export function payoutHeadline(run: MoneyRun, key: string, persp: Persp, h: number): PayoutHeadline {
  const accs = run.accounts[key] ?? [];
  const cuts = accs.map((a) => (persp === "eval" ? a.fromEval[String(h)] : a.fromFunded?.[String(h)]) ?? null);
  const relevant = persp === "eval" ? cuts : cuts.filter((_, i) => accs[i].fundedStart != null);
  const known = relevant.filter((c) => c?.known);
  const got = known.map((c) => c!.received).filter((x) => x > 0).sort((a, b) => a - b);
  const total = Math.round(known.reduce((s, c) => s + c!.received, 0) * 100) / 100;
  const all = known.map((c) => c!.received).sort((a, b) => a - b);
  const median = all.length ? (all.length % 2 ? all[(all.length - 1) / 2] : (all[all.length / 2 - 1] + all[all.length / 2]) / 2) : null;
  return {
    h, known: known.length, unknown: relevant.length - known.length, withMoney: got.length, zero: known.length - got.length, total, median,
    basis: `${run.days} Handelstage ${run.firstDay} bis ${run.lastDay}, Starts überlappen (ein Start je Handelstag), modellierte Zahlungen (${run.runId})`,
  };
}
