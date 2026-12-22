// Vorwärtstest B/R0 (docs/LUCID_FORWARD_REGISTER.md, config/propfirms/lucid-forward.json): EIN simuliertes LucidFlex-50K-Konto auf neuen MNQ-Sessions nach dem Freeze.
// Typen, API und reine Hilfsfunktionen (ohne React, mit node --test prüfbar). Nur Simulation – keine Orders, keine Broker-Verbindung, keine echten Zahlungen.
import { apiUrl } from "./apiBase.ts";

export const K_FORWARD = "Vorwärtssession", K_PRERUN = "Vorlauf (Profilaufbau, vor Kontostart)", K_MISSING = "Daten fehlen", K_PENDING = "noch nicht beendet",
  K_CLOSED = "Börse geschlossen", K_AFTERGAP = "nach Datenlücke (Konto ab hier unvollständig)";
export const NOT_RATED = "nicht bewertet";
export const CATS = ["Bot und ich", "nur Bot", "nur ich", NOT_RATED] as const;
export type Cat = (typeof CATS)[number];
export const VERDICTS = ["Long", "Short", "Auslassen"] as const;
export type FwdVerdict = (typeof VERDICTS)[number];

export interface FwdMatchRule { maxMinutes: number; maxTicks: number; rule: string }
export interface FwdConfig { id: string; frozenAt: string; freezeUtc: string; sourceRun: string; model: string; primarySlip: number; stressSlip: number; horizons: number[];
  receiptBusinessDays: number; dllLabel: string; marketClosed: string[]; match: FwdMatchRule }
export interface FwdSessionRow { session: string; day: string; startUtc: string; endUtc: string; kind: string; reason: string; v1Ok: boolean; v1Why: string | null; signals: number;
  trades: number; net: number; compare: string; myMarks: number }
export interface FwdSignal { id: number; kind: string; session: string; day: string; long: boolean; decidedAt: string; refPrice: number; stop: number; entryUtc: string | null;
  entry: number | null; exitUtc: string | null; exit: number | null; exitReason: string | null; taken: boolean; qty: number; net: number | null; note: string | null }
export interface FwdCut { h: number; cut: string; state: string; balance: number | null; net: number | null; buffer: number | null; toPass: number | null; payable: number | null;
  received: number | null; phase: string }
export interface FwdPayout { no: number; request: string; receipt: string; gross: number; trader: number; receiptReached: boolean }
export interface FwdDayRow { day: string; phase: string; trades: number; dayPnl: number; balance: number; mll: number; profit: number; required: number; bestDay: number; possible: number;
  payout: number; event: string | null }
export interface FwdAccount { slip: number; start: string | null; status: string; through: string | null; incompleteFrom: string | null; incompleteWhy: string | null; phase: string;
  netAfterCosts: number; balance: number; buffer: number; toPass: number | null; toPassNote: string | null; payableNow: number; requestedGross: number; receivedTrader: number;
  pendingTrader: number; trades: number; payouts: FwdPayout[]; cuts: FwdCut[]; days: FwdDayRow[] }
export interface FwdDecision { id: string; session: string; day: string; marketTime: string; capturedUtc: string; source: string; mode: string; modeClaimed: string; verdict: FwdVerdict;
  trigger: number | null; stop: number | null; reason: string | null; amends: string | null; probe: boolean }
export interface FwdLedgerEntry { session: string; day: string; status: string; reason: string; captureId: string; sourceFile: string; fingerprint: string; registeredUtc: string;
  minutes: number; expected: number; trades: number }
export interface FwdCheck { name: string; expected: string; actual: string; ok: boolean }
export interface FwdProbe { session: string; day: string; captureId: string; note: string }
export interface FwdView { generatedUtc: string; config: FwdConfig; strategyVersion: string; accountStart: string | null; complete: number; missing: number; prerun: number;
  incomplete: number; pending: number; signalCount: number; tradeCount: number; sessions: FwdSessionRow[]; primary: FwdAccount; stress: FwdAccount; signals: FwdSignal[];
  checks: FwdCheck[]; ledger: FwdLedgerEntry[]; decisions: FwdDecision[]; nextCall: string; liveHint: string; notes: string[]; probes: FwdProbe[] }
/** Tick: t = Marktzeit ms, p = Preis, v = Volumen, s = Aggressor (1 Käufer, −1 Verkäufer, 0 unbekannt). */
export interface FwdTick { t: number; p: number; v: number; s: number }
export interface FwdReplay { session: string; day: string; startUtc: string; endUtc: string; closeOutUtc: string; source: string; probe: boolean; tickData: boolean; ticks: FwdTick[];
  signals: FwdSignal[]; decisions: FwdDecision[]; note: string | null }
export interface FwdRecorder { root: string; captureId: string | null; file: string | null; bytes: number; lastWriteUtc: string | null; ageSeconds: number | null; note: string }
/** Automatischer Import (nur im zentralen Register): ruft nach jedem Sessionende den unveränderten Import auf, rechnet P1 nach, sichert. */
export interface ForwardAutoRun { utc: string; trigger: string; new: number; unchanged: number; rejected: number; running: number; results: string[]; shadow: string | null; backup: string | null; error: string | null }
export interface ForwardAutoStatus {
  enabled: boolean; state: string; reason: string; registerDir: string; centralDir: string | null; captureRoot: string; markerPath: string; backupDir: string | null;
  nextRunUtc: string | null; nextTrigger: string | null; last: ForwardAutoRun | null; recent: ForwardAutoRun[]; logPath: string;
}

/** Eine Zeile Klartext zum automatischen Import (ehrlich: aus → Grund; Fehler → Fehler; sonst letzter und nächster Lauf). */
export function autoLine(a: ForwardAutoStatus | null): { tone: "ok" | "warn" | "bad"; text: string } {
  if (!a) return { tone: "warn", text: "Automatischer Import: Status nicht abrufbar" };
  if (!a.enabled) return { tone: "warn", text: `Automatischer Import aus – ${a.reason}` };
  const hm = (iso: string | null) => (iso ? `${iso.slice(8, 10)}.${iso.slice(5, 7)}. ${iso.slice(11, 16)} UTC` : "–");
  const next = a.nextRunUtc ? ` · nächster ${hm(a.nextRunUtc)} (${a.nextTrigger})` : "";
  const l = a.last;
  if (!l) return { tone: "ok", text: `Automatischer Import aktiv – noch kein Lauf seit Backend-Start${next}` };
  if (l.error) return { tone: "bad", text: `Automatischer Import: letzter Lauf ${hm(l.utc)} fehlgeschlagen – ${l.error}${next}` };
  const counts = `${l.new} neu · ${l.unchanged} unverändert · ${l.rejected} abgelehnt`;
  return { tone: l.rejected > 0 ? "warn" : "ok", text: `Automatischer Import aktiv – zuletzt ${hm(l.utc)}: ${counts}${l.shadow ? ` · ${l.shadow}` : ""}${next}` };
}
export interface FwdDecisionRequest { session: string; day: string; marketTime: string; mode: string | null; verdict: FwdVerdict; trigger: number | null; stop: number | null;
  reason: string | null; amends: string | null; botVisible: boolean; seenUntil: string | null; probe: boolean; source: string | null }
export interface LiveCounters { linesReceived: number; trades: number }
export interface LiveState { listener: { port: number; error: string | null }; state: { status: string; statusNote: string; instrument: string | null; tickSize: number | null;
  lastMarketTime: string | null; lastMessageUtc: string | null; counters: LiveCounters } }

// ALPHA3-SHADOW-01: P0 | P1 virtuell auf denselben Vorwärtssessions (nur Rechnung, keine Orders).
export interface ShadowStrategyDef { key: string; label: string; direction: string }
export interface ShadowConfig { id: string; frozenAt: string; freezeUtc: string; note: string; baseConfig: string; orderPermission: boolean; qty: number;
  primarySlip: number; stressSlip: number; journalSlips: number[]; strategies: ShadowStrategyDef[] }
export interface ShadowSignal { strategy: string; id: number; kind: string; session: string; day: string; long: boolean; decidedAt: string; refPrice: number; stop: number;
  stopPts: number | null; entryUtc: string | null; entry: number | null; exitUtc: string | null; exit: number | null; exitReason: string | null; decision: string; reason: string | null;
  qty: number; net: number | null; netBySlip: Record<string, number | null>; maePts: number | null; mfePts: number | null; maeR: number | null; mfeR: number | null;
  movePts: number | null; missedNet: number | null }
export interface ShadowSide { strategy: string; label: string; primary: FwdAccount; stress: FwdAccount; signals: number; taken: number; rejectedByRules: number;
  droppedByDirection: number; missedNet: number }
export interface ShadowView { generatedUtc: string; config: ShadowConfig; configSha256: string; sourceDir: string; sourceIsOwn: boolean; accountStart: string | null;
  accountDays: string[]; incompleteFrom: string | null; incompleteWhy: string | null; completeSessions: number; sides: ShadowSide[]; signals: ShadowSignal[];
  checks: FwdCheck[]; notes: string[] }
/** Diagnose ALPHA3-SHADOW-01 (außerhalb des eingefrorenen Pfads): Datenbereitschaft getrennt von technischen Kontrollen. */
export interface ShadowSessionState { day: string; session: string; startUtc: string; endUtc: string; state: string; stage: string; expectedContract: string; contract: string;
  captureId: string | null; rawTrades: number | null; minutes: number | null; expectedMinutes: number | null; ledgerStatus: string | null; ledgerReason: string | null;
  registeredUtc: string | null; sessionFileReadable: boolean | null; nyPriorDay: string | null; nyPrior: string; rawSignals: number; takenP0: number; takenP1: number;
  droppedP1: number; detail: string }
export interface ShadowCheck { name: string; kind: string; state: string; expected: string; actual: string }
export interface ShadowReadiness { generatedUtc: string; status: string; statusText: string; tone: "ok" | "warn" | "bad"; blockReason: string | null; nextStep: string;
  firstMissingStage: string | null; sourceDir: string; sourceFromEnv: boolean; sourceExists: boolean; ledgerEntries: number; completeSessions: number; accountDays: number;
  accountStart: string | null; incompleteFrom: string | null; tradesP0: number; tradesP1: number; lastIngestUtc: string | null; journalLines: number;
  lastJournalUtc: string | null; interimAllowed: boolean; decisionAllowed: boolean; shadowFreezeUtc: string; sessions: ShadowSessionState[]; technical: ShadowCheck[];
  data: ShadowCheck[]; notes: string[]; error: string | null }

async function j<T>(path: string, init?: RequestInit): Promise<T> {
  const r = await fetch(apiUrl(path), init);
  const body = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error((body as { error?: string }).error ?? `HTTP ${r.status}`);
  return body as T;
}
export const forwardApi = {
  view: (signal?: AbortSignal) => j<FwdView>("/api/backtest/ofv2/forward", { signal }),
  shadow: (signal?: AbortSignal) => j<ShadowView>("/api/backtest/ofv2/forward/shadow", { signal }),
  shadowStatus: (signal?: AbortSignal) => j<ShadowReadiness>("/api/backtest/ofv2/forward/shadow/status", { signal }),
  shadowSession: (day: string, session: string, signal?: AbortSignal) =>
    j<import("./alphaApi").Alpha3Session>(`/api/backtest/ofv2/forward/shadow/session?day=${encodeURIComponent(day)}&session=${encodeURIComponent(session)}`, { signal }),
  ingest: () => j<{ results: string[]; view: FwdView }>("/api/backtest/ofv2/forward/ingest", { method: "POST" }),
  auto: (signal?: AbortSignal) => j<ForwardAutoStatus>("/api/backtest/ofv2/forward/auto", { signal }),
  recorder: (signal?: AbortSignal) => j<FwdRecorder>("/api/backtest/ofv2/forward/recorder", { signal }),
  live: (signal?: AbortSignal) => j<LiveState>("/api/marketdata/live/state", { signal }),
  session: (key: string, day: string, probe: boolean, signal?: AbortSignal) =>
    j<FwdReplay>(`/api/backtest/ofv2/forward/session?key=${encodeURIComponent(key)}&day=${encodeURIComponent(day)}&probe=${probe}`, { signal }),
  decide: (q: FwdDecisionRequest) => j<FwdDecision>("/api/backtest/ofv2/forward/decisions", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(q) }),
};

// ------------------------------------------------------------------ Replay: nur, was bis zur Uhr bekannt ist

export interface Candle { t: number; o: number; h: number; l: number; c: number; v: number; partial: boolean }
const MIN = 60_000;

/** Minutenindex über die Trades: [Minutenbeginn, erster Trade, letzter Trade+1]. Einmal je Session. */
export function minuteIndex(ticks: readonly FwdTick[]): { t0: number; i0: number; i1: number }[] {
  const out: { t0: number; i0: number; i1: number }[] = [];
  for (let i = 0; i < ticks.length; i++) {
    const m = ticks[i].t - (ticks[i].t % MIN);
    if (!out.length || out[out.length - 1].t0 !== m) out.push({ t0: m, i0: i, i1: i + 1 }); else out[out.length - 1].i1 = i + 1;
  }
  return out;
}

function agg(ticks: readonly FwdTick[], t0: number, i0: number, i1: number, partial: boolean): Candle {
  let h = -Infinity, l = Infinity, v = 0;
  for (let i = i0; i < i1; i++) { const p = ticks[i].p; if (p > h) h = p; if (p < l) l = p; v += ticks[i].v; }
  return { t: t0, o: ticks[i0].p, h, l, c: ticks[i1 - 1].p, v, partial };
}

/** Kerzen bis einschließlich Trade `idx`: abgeschlossene Minuten voll, die laufende Minute wächst Trade für Trade. Spätere Trades fließen nie ein. */
export function candlesAt(ticks: readonly FwdTick[], mi: readonly { t0: number; i0: number; i1: number }[], idx: number, full?: Candle[]): Candle[] {
  if (!ticks.length || idx < 0) return [];
  const k = lastMinuteAtOrBefore(mi, idx);
  const done = full ? full.slice(0, k) : mi.slice(0, k).map((m) => agg(ticks, m.t0, m.i0, m.i1, false));
  const m = mi[k];
  return [...done, agg(ticks, m.t0, m.i0, Math.min(m.i1, idx + 1), idx + 1 < m.i1)];
}
function lastMinuteAtOrBefore(mi: readonly { i0: number }[], idx: number): number {
  let lo = 0, hi = mi.length - 1;
  while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (mi[mid].i0 <= idx) lo = mid; else hi = mid - 1; }
  return lo;
}
export function fullCandles(ticks: readonly FwdTick[], mi: readonly { t0: number; i0: number; i1: number }[]): Candle[] {
  return mi.map((m) => agg(ticks, m.t0, m.i0, m.i1, false));
}

/** Bot-Signale und Fills, die bis zur Uhr bekannt sind. Ohne „Bot einblenden“ nichts. Einstieg/Ausstieg/Netto erst ab ihrer eigenen Marktzeit. */
export function visibleBot(signals: readonly FwdSignal[], clockMs: number, botOn: boolean): (FwdSignal & { showEntry: boolean; showExit: boolean })[] {
  if (!botOn) return [];
  return signals.filter((s) => Date.parse(s.decidedAt) <= clockMs).map((s) => {
    const showEntry = s.entryUtc != null && Date.parse(s.entryUtc) <= clockMs;
    const showExit = showEntry && s.exitUtc != null && Date.parse(s.exitUtc) <= clockMs;
    return { ...s, entryUtc: showEntry ? s.entryUtc : null, entry: showEntry ? s.entry : null, exitUtc: showExit ? s.exitUtc : null, exit: showExit ? s.exit : null,
      exitReason: showExit ? s.exitReason : null, net: showExit ? s.net : null, showEntry, showExit };
  });
}

/** Markierungen bis zur Uhr (beim Zurückspulen verschwinden spätere). */
export function visibleMarks(ds: readonly FwdDecision[], clockMs: number): FwdDecision[] {
  return ds.filter((d) => Date.parse(d.marketTime) <= clockMs);
}

// ------------------------------------------------------------------ Vergleich ich ↔ Bot (Regel aus der Konfiguration, vorab festgelegt)

/** Dieselbe Gelegenheit: Session, Tag und Richtung gleich, Zeitabstand ≤ maxMinutes, Abstand Trigger ↔ Signalpreis ≤ maxTicks Roh-Ticks. */
export function sameOpportunity(s: FwdSignal, m: FwdDecision, rule: FwdMatchRule, tick: number): boolean {
  if (m.session !== s.session || m.day !== s.day || m.verdict === "Auslassen" || (m.verdict === "Long") !== s.long || m.trigger == null) return false;
  return Math.abs(Date.parse(m.marketTime) - Date.parse(s.decidedAt)) / MIN <= rule.maxMinutes && Math.abs(m.trigger - s.refPrice) / tick <= rule.maxTicks;
}

/** Abstand in Minuten und Roh-Ticks (für die Anzeige), auch wenn es nicht dieselbe Gelegenheit ist. */
export function gap(s: FwdSignal, m: FwdDecision, tick: number): { minutes: number; ticks: number | null; sameDir: boolean } {
  return { minutes: Math.round(((Date.parse(m.marketTime) - Date.parse(s.decidedAt)) / MIN) * 10) / 10,
    ticks: m.trigger == null ? null : Math.round((m.trigger - s.refPrice) / tick), sameDir: m.verdict !== "Auslassen" && (m.verdict === "Long") === s.long };
}

/** Gültige Erstmarkierungen (Nachträge ersetzen nichts – sie hängen an der ersten). */
export function firstMarks(ds: readonly FwdDecision[]): FwdDecision[] { return ds.filter((d) => d.amends == null); }
export function amendmentsOf(ds: readonly FwdDecision[], id: string): FwdDecision[] { return ds.filter((d) => d.amends === id); }

/** Kategorien je Session wie im Server: keine Markierung = „nicht bewertet“ (nie „kein Setup“). */
export function compareSession(bot: readonly FwdSignal[], mine: readonly FwdDecision[], rule: FwdMatchRule, tick: number): { cats: Cat[]; both: number; onlyBot: number; onlyMe: number } {
  const first = firstMarks(mine);
  if (!first.length) return { cats: [NOT_RATED], both: 0, onlyBot: 0, onlyMe: 0 };
  const marks = first.filter((m) => m.verdict !== "Auslassen");
  const used = new Set<string>(); let both = 0, onlyBot = 0;
  for (const s of bot) { const hit = marks.find((m) => !used.has(m.id) && sameOpportunity(s, m, rule, tick)); if (hit) { used.add(hit.id); both++; } else onlyBot++; }
  const onlyMe = marks.filter((m) => !used.has(m.id)).length;
  const cats: Cat[] = [];
  if (both) cats.push("Bot und ich"); if (onlyBot) cats.push("nur Bot"); if (onlyMe) cats.push("nur ich");
  return { cats, both, onlyBot, onlyMe };
}

/** Kategorien aus der Server-Zeile (Text „Bot und ich 1 · nur Bot 2“). */
export function catsOf(compare: string): Cat[] {
  if (compare === NOT_RATED) return [NOT_RATED];
  return CATS.filter((c) => c !== NOT_RATED && compare.split(" · ").some((p) => p.startsWith(c + " ")));
}

// ------------------------------------------------------------------ Kennzahlen

/** Stichtag: zukünftig = „noch nicht erreicht“ (nie 0 USD), nach einer Datenlücke = unbekannt. */
export function cutText(c: FwdCut, f: (n: number) => string): string {
  if (c.state !== "erreicht") return c.state;
  return `${f(c.net ?? 0)} netto`;
}

export function sessionCounts(rows: readonly FwdSessionRow[]): { forward: number; missing: number; prerun: number; pending: number; afterGap: number } {
  return { forward: rows.filter((r) => r.kind === K_FORWARD).length, missing: rows.filter((r) => r.kind === K_MISSING).length, prerun: rows.filter((r) => r.kind === K_PRERUN).length,
    pending: rows.filter((r) => r.kind === K_PENDING).length, afterGap: rows.filter((r) => r.kind === K_AFTERGAP).length };
}

/** Empfangsampel aus dem Live-Status: echte MNQ-Daten = verbunden, Instrument MNQ, Tick 0,25, letzter Trade ≤ 15 s alt. */
export function liveVerdict(l: LiveState | null, nowMs: number): { ok: boolean; text: string } {
  if (!l) return { ok: false, text: "Backend nicht erreichbar – API auf :5034 starten" };
  if (l.listener.error) return { ok: false, text: `Bridge-Port ${l.listener.port} belegt: ${l.listener.error}` };
  const s = l.state;
  if (s.status === "nie_verbunden") return { ok: false, text: `Bridge wartet auf ATAS (Port ${l.listener.port}) – noch keine Verbindung` };
  const age = s.lastMarketTime ? (nowMs - Date.parse(s.lastMarketTime)) / 1000 : null;
  const mnq = (s.instrument ?? "").toUpperCase().startsWith("MNQ");
  if (!mnq) return { ok: false, text: `verbunden, aber Instrument ${s.instrument ?? "unbekannt"} – MNQ-Chart nötig` };
  if (s.tickSize !== 0.25) return { ok: false, text: `MNQ verbunden, Tickgröße ${s.tickSize ?? "?"} – Rohstrom braucht Scale 1 (0,25)` };
  if (age == null || age > 15) return { ok: false, text: `MNQ verbunden, aber letzter Trade ${age == null ? "–" : `vor ${Math.round(age)} s`} (Markt zu oder Feed steht)` };
  return { ok: true, text: `echte MNQ-Daten: letzter Trade vor ${Math.max(0, Math.round(age))} s · ${s.counters.trades.toLocaleString("de-DE")} Trades empfangen` };
}
