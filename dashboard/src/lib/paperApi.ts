// Client des Paper-Modus (/api/paper): Start/Stopp/Zustand. Paper = ausschließlich lokale simulierte Fills über die
// bestehende Backtest-Engine; es gibt hier KEINE Order-, Broker- oder Flatten-Aufrufe.
import { apiUrl } from "./apiBase.ts";

export interface PaperCandle {
  tStart: string; tEnd: string; open: number; high: number; low: number; close: number; volume: number; buyVolume: number; sellVolume: number;
  delta: number; ticks: number; vwap: number | null; closed: boolean; footprint: unknown[]; source: string;
}
export interface PaperLine { price: number; label: string; kind: "level" | "trigger" | "entry" | "stop" | "target" | string; }
export interface PaperMarker { kind: "signal" | "entry" | "exit"; timeUtc: string; price: number; side: string; label: string; }
export interface PaperPosition {
  side: string; quantity: number; entryTimeUtc: string; entryPrice: number; stop: number | null; target: number | null; lastPrice: number;
  unrealizedGross: number; unrealizedNetEstimate: number; exitPending: string | null; candidateId: number | null;
}
export interface PaperJournalRow {
  index: number; candidateId: number | null; side: string; signalTimeUtc: string; entryTimeUtc: string; entryPrice: number; stop: number | null; target: number | null;
  exitTimeUtc: string; exitPrice: number; exitKind: string; grossPnL: number; fees: number; netPnL: number; session: string; replayUrl: string | null;
  reproduced: boolean | null; replayNote: string;
}
export interface PaperCandidateRow { id: number; direction: string; status: string; breakTimeUtc: string; level: number; stage: string; result: string | null; filter: string | null; }
export interface PaperFeed {
  captureId: string | null; sourceFile: string | null; instrument: string | null; tradesAccepted: number; tradesNotLive: number; tradeAgeSec: number | null;
  heartbeatAgeSec: number | null; caughtUp: boolean; state: "ok" | "stale" | "missing" | "not-live" | "catchup" | string; text: string;
}
export interface PaperStatus {
  phase: "idle" | "catchup" | "running" | "stopping" | "stopped" | "error"; reason: string; tone: "neutral" | "wait" | "warn" | "active" | "error";
  runId: string | null; variant: string | null; strategyId: string | null; startedUtc: string | null; entriesFromUtc: string | null; stoppedUtc: string | null;
  marketTimeUtc: string | null; lastPrice: number | null; session: string | null; sessionPhase: string | null; sessionText: string | null; rangeScale: number | null;
  entriesAllowed: boolean; blocks: string[]; position: PaperPosition | null; startBalance: number; balance: number; realizedNet: number; tradesClosed: number;
  journal: PaperJournalRow[]; candidates: PaperCandidateRow[]; candles: PaperCandle[]; lines: PaperLine[]; markers: PaperMarker[]; incidents: string[];
  feed: PaperFeed; events: number; decisions: number; error: string | null; safety: string;
}
export type PaperVariant = "basis" | "filter";
export const VARIANT_LABEL: Record<PaperVariant, string> = { basis: "Basis", filter: "Basis + HVN + Heavy Absorption" };

const BASE = apiUrl("/api/paper");

async function call(path: string, init?: RequestInit): Promise<PaperStatus> {
  const r = await fetch(`${BASE}${path}`, { headers: { Accept: "application/json", "Content-Type": "application/json" }, ...init });
  const body = await r.json().catch(() => null);
  if (!r.ok) throw new Error((body && (body.error || body.message)) || `HTTP ${r.status}`);
  return body as PaperStatus;
}

export const paperApi = {
  state: () => call("/state"),
  start: (variant: PaperVariant) => call("/start", { method: "POST", body: JSON.stringify({ variant }) }),
  stop: () => call("/stop", { method: "POST", body: "{}" }),
};

/** Läuft ein Paper-Lauf (Start-Knopf gesperrt, Stopp-Knopf aktiv)? */
export const isActive = (s: PaperStatus | null) => !!s && (s.phase === "catchup" || s.phase === "running" || s.phase === "stopping");

/** Index der Kerze, in die ein Zeitpunkt fällt (Kerzen aufsteigend; [tStart, nächster tStart)). null = vor der ersten gezeigten Kerze. */
export function slotOf(candles: { tStart: string }[], iso: string): number | null {
  const t = Date.parse(iso);
  if (!Number.isFinite(t) || candles.length === 0 || t < Date.parse(candles[0].tStart)) return null;
  let lo = 0, hi = candles.length - 1;
  while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (Date.parse(candles[mid].tStart) <= t) lo = mid; else hi = mid - 1; }
  return lo;
}

const LINE_COLOR: Record<string, string> = { level: "#8b9bb4", trigger: "#22d3ee", entry: "#e5e7eb", stop: "#f43f5e", target: "#22c55e" };
export const lineColor = (kind: string) => LINE_COLOR[kind] ?? "#8b9bb4";

/** USD mit Vorzeichen, deutsches Format. */
export function usd(v: number | null | undefined): string {
  if (v == null || !Number.isFinite(v)) return "–";
  const s = Math.abs(v).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  return `${v > 0 ? "+" : v < 0 ? "−" : "±"}${s} USD`;
}
export const px = (v: number | null | undefined) => v == null ? "–" : v.toLocaleString("de-DE", { maximumFractionDigits: 2 });

/** Uhrzeit in Berlin (HH:mm:ss) aus einem ISO-Zeitpunkt. */
export function berlin(iso: string | null | undefined): string {
  if (!iso) return "–";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return "–";
  return d.toLocaleTimeString("de-DE", { timeZone: "Europe/Berlin", hour: "2-digit", minute: "2-digit", second: "2-digit" });
}
