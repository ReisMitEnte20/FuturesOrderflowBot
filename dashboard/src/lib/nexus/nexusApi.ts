// PROJECT NEXUS – Client für /api/research/nexus (nur lesen bzw. Blind-Protokoll; keine Orders, keine Broker-Anbindung).
import { apiUrl } from "../apiBase.ts";
import type { BotTrade, DecisionLogClient } from "./nexusView.ts";

const BASE = "/api/research/nexus";

export class NexusApiError extends Error {
  status: number;
  constructor(status: number, message: string) { super(message); this.status = status; }
}

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  let res: Response;
  try {
    res = await fetch(apiUrl(`${BASE}${path}`), { cache: "no-store", ...init, headers: init?.body != null ? { "Content-Type": "application/json" } : undefined });
  } catch {
    throw new NexusApiError(0, "API-Host nicht erreichbar (DevDashboard auf Port 5034 läuft nicht oder kennt NEXUS noch nicht – neu starten).");
  }
  const text = await res.text();
  let body: unknown = null;
  try { body = text ? JSON.parse(text) : null; } catch { /* kein JSON */ }
  if (!res.ok) {
    const msg = (body as { error?: string } | null)?.error
      ?? (res.status === 404 ? "Endpunkt nicht gefunden – API-Host neu starten, damit NEXUS geladen wird." : `HTTP ${res.status}`);
    throw new NexusApiError(res.status, msg);
  }
  return body as T;
}

const post = <T>(path: string, body: unknown) => call<T>(path, { method: "POST", body: JSON.stringify(body ?? {}) });

// ------------------------------------------------------------------------------------------------ Lab
export interface LabSessionItem { id: string; day: string; weekday: string; source: "lab" | "blind"; dev: boolean; sessionKind: string | null; hasDecisions: boolean }
export interface LabSessions { configured: boolean; rootSource: string | null; items: LabSessionItem[] }

export const labSessions = () => call<LabSessions>("/lab/sessions");
/** Ganzes Lab-Fenster (Rohdaten bis Sitzungsende; die Anzeige schneidet am Cursor ab). */
export const labWindow = (id: string) => call<unknown>(`/lab/sessions/${encodeURIComponent(id)}`);
export const labDecisions = (id: string) => call<DecisionLogClient>(`/lab/sessions/${encodeURIComponent(id)}/decisions`);

// ------------------------------------------------------------------------------------------------ Blind Replay
export interface BlindProgress { finished: number; target: number; early: number }
export interface BlindRunItem { runId: string; status: string; startedUtc: string; finishedUtc: string | null; decisions: number; early: boolean; day?: string; weekday?: string; sessionId?: string }
export interface BlindStatus {
  configured: boolean; devBlock: string | null; costsOk: boolean; costsError: string | null;
  progress: BlindProgress; poolSize: number; available: number;
  active: { runId: string; cursorMs: number; sessionLenMs: number; startedUtc: string } | null;
  runs: BlindRunItem[];
}

export interface BlindTrade {
  seq: number; side: 1 | -1; state: "pending" | "open" | "closed"; decisionMs: number; entryMs: number | null; entryPx: number | null;
  stopPx: number | null; targetPx: number | null; exitMs: number | null; exitPx: number | null; exitReason: string | null;
  confidence: number | null; reason: string; grossUsd?: number; feesUsd?: number; netUsd?: number;
  entryPxTrue?: number | null; stopPxTrue?: number | null; targetPxTrue?: number | null; exitPxTrue?: number | null;
}
export interface BlindPosition { open: boolean; openState: string | null; openTicks: number | null; realizedNetUsd: number; trades: BlindTrade[] }
export interface BlindDecision {
  seq: number; cursorMs: number; wallUtc: string; action: "long" | "short" | "skip" | "exit"; stopPx: number | null; targetPx: number | null;
  reason: string; confidence: number | null; replacesSeq: number | null; replaced: boolean; editable: boolean;
}
/** Kopf eines Blind-Fensters (die Marktdaten selbst dekodiert nexusData.applyWindow). */
export interface BlindWindowHead {
  mode: "blind"; runId: string; cursorMs: number; status: string; resumed: boolean; priceOffset: boolean; ended: boolean; startCursorMs: number;
  fromMs: number; toMs: number; sessionLenMs: number;
  position: BlindPosition; decisions: BlindDecision[]; progress: BlindProgress;
}
export interface DecideRequest { action: "long" | "short" | "skip" | "exit"; stopPx?: number | null; targetPx?: number | null; reason: string; confidence?: number | null; replacesSeq?: number | null }
export interface DecideResponse { ok: boolean; seq: number; cursorMs: number; wallUtc: string; hash: string; position: BlindPosition; decisions: BlindDecision[] }

/** Bot-Trade nach dem Aufdecken: Preise wie angezeigt (mit Versatz) plus echte Preise (…True). */
export type BotTradeRevealed = BotTrade & { entryPxTrue?: number | null; stopPxTrue?: number | null; targetPxTrue?: number | null; exitPxTrue?: number | null };
export interface RevealPair { botIndex: number; userSeq: number; side: number; entryDeltaS: number; entryDeltaTicks: number; stopDistUserTicks: number; stopDistBotTicks: number; netUserUsd: number | null; netBotUsd: number }
export interface Reveal {
  runId: string; sessionId: string; day: string; weekday: string; anchorUtcMs: number; early: boolean; finishedCursorMs: number;
  priceOffset: { enabled: boolean; ticks: Record<string, number>; points: Record<string, number> };
  costs: { feePerSideUsd: number; slippageTicksPerSide: number; tickValue: number; tickSize: number; contracts: number; source: string };
  user: { trades: BlindTrade[]; netUsd: number; decisions: number; skips: number };
  bot: Omit<DecisionLogClient, "trades"> & { netUsd?: number; trades?: BotTradeRevealed[] };
  comparison: {
    available: boolean; reason?: string; missedGainsUsd?: number; avoidedLossesUsd?: number; userNetUsd?: number; botNetUsd?: number; netDiffUsd?: number;
    pairs?: RevealPair[]; botOnly?: { botIndex: number; side: number; entryMs: number; netUsd: number; userHadPosition: boolean }[];
    userOnly?: { userSeq: number; side: number; entryMs: number | null; netUsd: number | null }[]; matchWindowMinutes?: number; note?: string;
  };
  chain: { ok: boolean; records: number; lastHash: string; error: string | null };
  progress: BlindProgress;
}

export const blindStatus = () => call<BlindStatus>("/blind/status");
export const blindStart = (priceOffset: boolean, startAt: "preRth" | "session") => post<unknown>("/blind/start", { priceOffset, startAt });
export const blindAdvance = (runId: string, req: { byMs?: number; toMs?: number }) => post<unknown>(`/blind/${encodeURIComponent(runId)}/advance`, req);
export const blindWindow = (runId: string, full = false) => call<unknown>(`/blind/${encodeURIComponent(runId)}/window${full ? "?full=true" : ""}`);
export const blindDecide = (runId: string, req: DecideRequest) => post<DecideResponse>(`/blind/${encodeURIComponent(runId)}/decide`, req);
export const blindFinish = (runId: string) => post<{ ok: boolean; status: string; early: boolean; progress: BlindProgress }>(`/blind/${encodeURIComponent(runId)}/finish`, {});
export const blindReveal = (runId: string) => call<Reveal>(`/blind/${encodeURIComponent(runId)}/reveal`);
