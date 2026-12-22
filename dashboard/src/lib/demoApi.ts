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
  lastTradeMarketUtc: string | null; updatedUtc: string | null; chart?: DemoChart | null; today?: DemoToday | null; quote?: DemoQuote | null;
}
/** Geld/Brief laut Adapter (ab 1.3.5). Quelle „Security“ = ATAS-Feld ohne Zeitstempel, „BBO-Ereignis“ = letzte Kursmeldung mit Alter. */
export interface DemoQuote { bid: number | null; ask: number | null; bidSource: string | null; askSource: string | null; bidAgeMs: number | null; askAgeMs: number | null; maxAgeSeconds: number | null; statusAgeSeconds: number }
/** Klartext + Ton für Geld/Brief: Alter = Kursalter beim letzten Status + Alter des Status selbst. Nie grün aus alten Daten. */
export function quoteLine(q: DemoQuote | null | undefined, adapterVersion: string | null): { text: string; sub: string; ok: boolean | null } {
  if (!q) return { text: "Adapter meldet keine Kurse", sub: adapterVersion && adapterVersion < "1.3.5" ? `ab Adapter 1.3.5 (installiert: ${adapterVersion}) – Testtrade braucht frischen Briefkurs` : "kein Kursstatus", ok: null };
  const st = Number.isFinite(q.statusAgeSeconds) ? q.statusAgeSeconds * 1000 : NaN;
  const age = (ms: number | null, src: string | null) => (src === "Security" ? "Alter unbekannt (ATAS-Feld)" : ms == null ? (src ?? "–") : `${((ms + (Number.isFinite(st) ? st : 0)) / 1000).toFixed(1)} s alt`);
  const max = (q.maxAgeSeconds ?? 30) * 1000;
  const fresh = (ms: number | null, src: string | null, px: number | null) => px != null && (src === "Security" ? Number.isFinite(st) && st <= 15000 : ms != null && ms + (Number.isFinite(st) ? st : 0) <= max);
  const ok = fresh(q.bidAgeMs, q.bidSource, q.bid) && fresh(q.askAgeMs, q.askSource, q.ask);
  const f = (x: number | null) => (x == null ? "–" : x.toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
  return {
    text: `Geld ${f(q.bid)} · Brief ${f(q.ask)}${q.bid != null && q.ask != null ? ` · Spread ${f(q.ask - q.bid)}` : ""}`,
    sub: `Geld: ${age(q.bidAgeMs, q.bidSource)} · Brief: ${age(q.askAgeMs, q.askSource)} · ohne frischen Kurs (≤ ${q.maxAgeSeconds ?? 30} s) rechnet der Bot mit dem Signalpreis`,
    ok,
  };
}
/** Chart-Prüfung des Adapters. scale = Chart-Tick / Kontrakt-Tick (MNQ 0,25 → 1, 1,00 → 4). Nur Scale 1 ist erlaubt. */
export interface DemoChart {
  ok: boolean; blockers: string[]; instrument: string | null; physicalTick: number | null; chartTick: number | null; scale: number | null;
  chartType: string | null; timeFrame: string | null; expectedInstrument: string | null; expectedTick: number | null;
}
export interface DemoToday { day: string; signals: number; sent: number; blocked: number; closedTrades: number; netUsd: number }
/** Kurzer Klartext für die Strategie-/Chart-Kachel. */
export function chartLine(c: DemoChart | null | undefined): { text: string; ok: boolean | null } {
  if (!c) return { text: "noch keine Chart-Prüfung gemeldet", ok: null };
  if (c.ok) return { text: `${c.instrument ?? "?"} · 1 Minute · Scale 1 (Tick ${c.physicalTick ?? "?"})`, ok: true };
  return { text: c.blockers[0] ?? "gesperrt", ok: false };
}
export interface DemoFill { kind: string; role: string; time: string; qty: number; price: number; fee: number | null; feeSource: string | null; tag: string | null }
export interface DemoTrade {
  runId: string; signalId: string; kind: string; session: string; day: string; side: string; decidedAt: string; ref: number; stop: number; decision: string; blockers: string[];
  signalText: string | null; demoEntry: number | null; demoExit: number | null; demoQty: number; demoExitReason: string | null; demoExitTime: string | null; demoPoints: number | null;
  demoNetUsd: number | null; demoFeeSource: string | null; modelEntry: number | null; modelExit: number | null; modelExitReason: string | null; modelSkip: string | null;
  modelPoints: number | null; modelNetUsd: number | null; hasTicks: boolean; hasBars: boolean; fills: DemoFill[]; technicalTest: boolean;
  /** Monatskontrakt des Journal-Laufs (run.json), z. B. MNQH7 – Replay-Daten stammen aus demselben Lauf. */
  contract?: string | null;
  /** Ab Adapter 1.3.5: erwarteter Fill zum Signalzeitpunkt (Brief/Geld oder Rückfall Signalpreis) und Quelle. */
  expectedFill?: number | null; expectedSource?: string | null; quoteText?: string | null;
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
  control: (signal?: AbortSignal) => j<DemoControl>("/api/demo/control", signal),
  gates: (signal?: AbortSignal) => j<PropGateStatus>("/api/demo/gates", signal),
  ticks: (signal?: AbortSignal) => j<TickDbView>("/api/demo/ticks", signal),
  day: (day?: string, signal?: AbortSignal) => j<DemoDayTrace>(`/api/demo/day${day ? `?day=${encodeURIComponent(day)}` : ""}`, signal),
  cashflow: (id: string, signal?: AbortSignal) => j<CfRun>(`/api/backtest/ofv2/cashflow/runs/${encodeURIComponent(id)}`, signal),
  trades: (history = false, signal?: AbortSignal) => j<DemoTrade[]>(`/api/demo/trades?history=${history}`, signal),
  replay: (run: string, sig: string, history = false, signal?: AbortSignal) =>
    j<DemoReplay>(`/api/demo/replay?run=${encodeURIComponent(run)}&sig=${encodeURIComponent(sig)}&history=${history}`, signal),
};

// ------------------------------------------------------------------ Prop-Readiness (Gate T)

/** Ein vorregistriertes Kriterium aus docs/PROP_READINESS_GATES.md. „offen“ = noch zu wenig Daten, nicht verletzt. */
export type GateState = "ok" | "offen" | "verletzt";
export interface PropGateCheck { key: string; label: string; state: GateState; value: string; rule: string; details: string[] }
export interface PropGateStatus { gate: string; overall: "bestanden" | "offen" | "verletzt"; headline: string; forwardStart: string; updatedUtc: string; checks: PropGateCheck[]; note: string }
/** Zeichen + Wort je Zustand – nie nur Farbe. */
export const GATE_MARK: Record<GateState, { sym: string; word: string }> = {
  ok: { sym: "✓", word: "ERFÜLLT" }, offen: { sym: "…", word: "OFFEN" }, verletzt: { sym: "✕", word: "VERLETZT" },
};
/** Fortschritt: erfüllte Kriterien von allen; verletzte zuerst nennen. */
export function gateProgress(g: Pick<PropGateStatus, "checks">): { ok: number; total: number; violated: string[] } {
  return { ok: g.checks.filter((c) => c.state === "ok").length, total: g.checks.length, violated: g.checks.filter((c) => c.state === "verletzt").map((c) => c.key) };
}

// ------------------------------------------------------------------ Jetzt

/** Ein Punkt der Kontrollzentrale (serverseitig berechnet). hint = konkrete Handlungsanweisung, wenn nicht ok. */
export type CheckState = "ok" | "warn" | "bad" | "info";
export interface DemoCheck { key: string; label: string; state: CheckState; value: string; hint: string | null }
export interface DemoControl { overall: "ok" | "warn" | "bad"; headline: string; noEntryReason: string; checks: DemoCheck[]; updatedUtc: string; ticksRoot: string; ticksRootSource: string }
/** Zeichen + Wort je Zustand – nie nur Farbe. */
export const CHECK_MARK: Record<CheckState, { sym: string; word: string }> = {
  ok: { sym: "✓", word: "OK" }, warn: { sym: "!", word: "PRÜFEN" }, bad: { sym: "✕", word: "FEHLT" }, info: { sym: "i", word: "INFO" },
};
/** Zähler für die Kopfzeile; rote Punkte zuerst, damit die nächste Handlung oben steht. */
export function checkSummary(checks: DemoCheck[]): { bad: number; warn: number; ok: number; first: DemoCheck | null } {
  const bad = checks.filter((c) => c.state === "bad"), warn = checks.filter((c) => c.state === "warn");
  return { bad: bad.length, warn: warn.length, ok: checks.filter((c) => c.state === "ok").length, first: bad[0] ?? warn[0] ?? null };
}

export type Tone = "ok" | "wait" | "warn" | "stop" | "off";
/** Ein Wort + Farbe für die große Statuszeile. „Feed lebt, kein Signal“ (wait) sieht anders aus als „Feed unterbrochen“ (warn). */
export function nowTone(n: Pick<DemoNow, "state" | "feed" | "adapterReporting"> & { chart?: DemoChart | null }): { tone: Tone; word: string } {
  if (!n.adapterReporting) return { tone: "off", word: "AUS" };
  if (n.chart && !n.chart.ok) return { tone: "stop", word: "CHART GESPERRT" };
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

// ------------------------------------------------------------------ Tick-Datenbank (Recorder, nur lesend)

export interface TickDbOverview { root: string; exists: boolean; totalBytes: number; freeBytes: number | null; days: number; complete: number; partial: number; running: number;
  ticks: number; openParts: number; openPartBytes: number; contracts: string[] }
export interface TickDbView { overview: TickDbOverview; recorder: { version?: string; mode?: string; live?: { written: number; lastUtc: string | null }; lastError?: string | null } | null;
  recorderAgeSeconds: number | null }

// Binäre Einheiten wie Windows-Explorer, Startskript und Recorder (1 GB = 1024³ Byte) – überall dieselbe Zahl.
const GIB = 1024 ** 3, MIB = 1024 ** 2;
const gb = (b: number) => `${(b / GIB).toLocaleString("de-DE", { maximumFractionDigits: 1 })} GB`;
const mb = (b: number) => (b >= GIB ? gb(b) : `${Math.round(b / MIB).toLocaleString("de-DE")} MB`);

/** Klartext für die Kachel „Tick-Datenbank“. tone: ok = Recorder schreibt (Status < 60 s), warn = wenig Platz oder Fehler, off = nichts aufgenommen. */
export function tickLine(v: TickDbView | null | undefined): { text: string; sub: string; tone: "ok" | "warn" | "off" } {
  if (!v) return { text: "–", sub: "Backend fragt den Speicher ab", tone: "off" };
  const o = v.overview;
  const free = o.freeBytes != null ? ` · frei ${gb(o.freeBytes)}` : "";
  const low = o.freeBytes != null && o.freeBytes < 20 * GIB;   // gleiche Warngrenze wie Recorder/Kontrollzentrale
  const live = v.recorderAgeSeconds != null && v.recorderAgeSeconds < 60;
  if (!o.exists || o.days === 0)
    return { text: live ? "Recorder läuft, noch kein Tag gespeichert" : "noch keine Ticks aufgenommen", sub: `Recorder ${live ? "aktiv" : "aus"}${free}`, tone: low ? "warn" : live ? "ok" : "off" };
  const err = v.recorder?.lastError;
  return {
    text: `${o.days} Tag(e) · ${o.complete} vollständig · ${mb(o.totalBytes)}`,
    sub: `${o.ticks.toLocaleString("de-DE")} Ticks · ${o.openParts} offene Teile · Recorder ${live ? "aktiv" : "aus"}${free}${err ? ` · Fehler: ${err}` : ""}`,
    tone: low || err ? "warn" : live ? "ok" : "off",
  };
}

// ------------------------------------------------------------------ Funded-Cashflow (Lucid, Varianten A/B/C)

export interface CfRow { plan: string; interp: string; variant: string; slip: number; set: string; h: number; starts: number; known: number; unknown: number; lost: number; alive: number;
  noPay: number; req1: number; req2: number; req3: number; req4: number; lostAfterFirst: number; sum: number; median: number; p25: number; p75: number; mean: number;
  buf1Med: number | null; buf1Min: number | null; buf2Med: number | null; buf2Min: number | null; buf3Med: number | null; buf3Min: number | null; meanAliveDays: number }
export interface CfRun { runId: string; createdUtc: string; firstDay: string; lastDay: string; rows: CfRow[] }
export const CF_VARIANTS: Record<string, string> = { A: "A · früh, maximal", B: "B · früh, kleiner Betrag", C: "C · erst Puffer, dann maximal" };

/** Zeile eines Plans (Flex mit Auslegung „gesamt“/„zyklus“, Pro ohne Auslegung „-“). */
export function cfRow(run: CfRun, plan: "Flex" | "Pro", variant: string, slip: number, set: string, h: number, flexInterp = "gesamt"): CfRow | undefined {
  const interp = plan === "Pro" ? "-" : flexInterp;
  return run.rows.find((r) => r.plan === plan && r.interp === interp && r.variant === variant && r.slip === slip && r.set === set && r.h === h);
}

/** Bester Plan je Produkt und Horizont nach Mittelwert je bekanntem Konto (Unterschied < 50 USD gilt als gleich → beide genannt). */
export function cfBest(run: CfRun, plan: "Flex" | "Pro", slip: number, set: string, h: number, flexInterp = "gesamt"): { variants: string[]; mean: number } | null {
  const rows = ["A", "B", "C"].map((v) => cfRow(run, plan, v, slip, set, h, flexInterp)).filter((r): r is CfRow => !!r && r.known > 0);
  if (rows.length === 0) return null;
  const top = Math.max(...rows.map((r) => r.mean));
  return { variants: rows.filter((r) => top - r.mean < 50).map((r) => r.variant), mean: top };
}

// ------------------------------------------------------------------ Tagesprotokoll (auch an Tagen ohne Trade)

/** Schrittzustand – serverseitig aus denselben Regeln wie der Bot berechnet. */
export type TraceStepState = "erfüllt" | "nicht erfüllt" | "offen" | "nicht auswertbar";
export interface DemoTraceStep { label: string; state: TraceStepState; text: string; price: number | null; time: string | null }
export interface DemoTraceTrigger { label: string; price: number; text: string }
export interface DemoTraceSetup { kind: string; name: string; state: "Signal" | "kein Signal" | "wartet" | "aus"; summary: string; steps: DemoTraceStep[]; triggers: DemoTraceTrigger[] }
export interface DemoTraceDecision { time: string; kind: string; side: string; decision: string; text: string }
export interface DemoTraceSession {
  key: string; label: string; phase: "geplant" | "läuft" | "Close-out" | "beendet"; startUtc: string; endUtc: string; closeOutUtc: string; bars: number; expectedBars: number; coverage: string;
  high: number | null; low: number | null; lastClose: number | null; pocLower: number | null; pocUpper: number | null; pocProfile: string | null; pocMissing: string | null;
  setups: DemoTraceSetup[]; decisions: DemoTraceDecision[]; recomputed: string[]; verdict: string;
}
export interface DemoDayTrace { day: string; runId: string | null; contract: string | null; source: string; generatedUtc: string; nextTrade: string; nextTradeDetail: string; sessions: DemoTraceSession[]; notes: string[] }

/** Zeichen + Wort je Schrittzustand – nie nur Farbe. */
export const STEP_MARK: Record<TraceStepState, { sym: string; tone: Tone }> = {
  "erfüllt": { sym: "✓", tone: "ok" }, "nicht erfüllt": { sym: "✕", tone: "stop" }, "offen": { sym: "…", tone: "wait" }, "nicht auswertbar": { sym: "?", tone: "warn" },
};
export const SETUP_TONE: Record<DemoTraceSetup["state"], Tone> = { Signal: "ok", "kein Signal": "off", wartet: "wait", aus: "warn" };

/** Abstand des letzten Kurses zur NY-POC-Zone in Punkten (0 = in der Zone; null = unbekannt). */
export function pocDistance(s: Pick<DemoTraceSession, "lastClose" | "pocLower" | "pocUpper">): number | null {
  if (s.lastClose == null || s.pocLower == null || s.pocUpper == null) return null;
  if (s.lastClose > s.pocUpper) return +(s.lastClose - s.pocUpper).toFixed(2);
  if (s.lastClose < s.pocLower) return +(s.lastClose - s.pocLower).toFixed(2);
  return 0;
}

/** Aktuell relevante Triggerpreise der laufenden (sonst der nächsten geplanten) Session, nach Nähe zum letzten Kurs sortiert. */
export function activeTriggers(t: Pick<DemoDayTrace, "sessions">): { session: string; kind: string; label: string; price: number; text: string; dist: number | null }[] {
  const s = t.sessions.find((x) => x.phase === "läuft") ?? t.sessions.find((x) => x.phase === "geplant");
  if (!s) return [];
  const last = s.lastClose;
  return s.setups.flatMap((st) => st.triggers.map((g) => ({ session: s.label, kind: st.kind, label: g.label, price: g.price, text: g.text, dist: last == null ? null : +(g.price - last).toFixed(2) })))
    .sort((a, b) => (a.dist == null || b.dist == null ? 0 : Math.abs(a.dist) - Math.abs(b.dist)));
}
