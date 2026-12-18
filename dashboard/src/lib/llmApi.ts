// Lokale KI (Qwen 3.5 o. Ä.) über das Backend /api/llm. Nur Text: keine Tools, keine Orders, keine Signale.
// Reine Hilfsfunktionen ohne React, mit node --test prüfbar (tests/llm.test.mjs).
import { apiUrl } from "./apiBase.ts";

export const LLM_API: string = apiUrl("/api/llm");

export interface LlmStatus {
  enabled: boolean;
  baseUrl?: string;
  model?: string;
  reachable?: boolean;
  modelAvailable?: boolean;
  availableModels?: string[];
  error?: string | null;
  message?: string;
}

export interface ChatTurn {
  id: string;
  role: "user" | "assistant";
  content: string;
  reasoning?: string;
  /** Fehlertext statt Antwort (geht nicht als Verlauf an die KI). */
  error?: string;
  pending?: boolean;
  /** Nutzerfrage: gewählte Kontextquellen; Antwort: was das Backend tatsächlich angehängt hat. */
  context?: string[];
  contextInfo?: ContextInfo;
  timestamp: string;
}

/** Research-Kontextquelle (GET /api/llm/context). */
export interface ContextSource {
  key: string;
  label: string;
  description: string;
  available: boolean;
  chars: number;
  approxTokens: number;
  note?: string | null;
}

export interface ContextInfo {
  used: string[];
  missing: string[];
  truncated: string[];
  chars: number;
}

export interface StreamEvent {
  content?: string;
  reasoning?: string;
  error?: string;
  context?: ContextInfo;
  done?: boolean;
}

export type Tone = "on" | "warn" | "off";

/** Kurzer Klartext + Ampel für den Kopf der Chat-Spalte. */
export function statusLine(s: LlmStatus | null | undefined, loadError?: string | null): { text: string; tone: Tone } {
  if (loadError) return { text: "Backend nicht erreichbar", tone: "off" };
  if (!s) return { text: "prüfe …", tone: "warn" };
  if (!s.enabled) return { text: "KI deaktiviert", tone: "off" };
  if (!s.reachable) return { text: "KI-Server offline", tone: "off" };
  if (!s.modelAvailable) return { text: `Modell „${s.model ?? "?"}“ fehlt`, tone: "warn" };
  return { text: s.model ?? "bereit", tone: "on" };
}

/**
 * Zerlegt einen SSE-Puffer in vollständige Ereignisse. Rückgabe: Ereignisse und unvollständiger Rest
 * (für den nächsten Netzwerk-Block). Unlesbare Zeilen werden übersprungen.
 */
export function parseSse(buffer: string): { events: StreamEvent[]; rest: string } {
  const events: StreamEvent[] = [];
  const normalized = buffer.replace(/\r\n/g, "\n");
  const blocks = normalized.split("\n\n");
  const rest = blocks.pop() ?? "";
  for (const block of blocks) {
    for (const line of block.split("\n")) {
      if (!line.startsWith("data:")) continue;
      const data = line.slice(5).trim();
      if (!data) continue;
      if (data === "[DONE]") { events.push({ done: true }); continue; }
      try {
        const o = JSON.parse(data);
        const ev: StreamEvent = {};
        if (typeof o.content === "string") ev.content = o.content;
        if (typeof o.reasoning === "string") ev.reasoning = o.reasoning;
        if (typeof o.error === "string") ev.error = o.error;
        if (o.context && typeof o.context === "object") {
          const c = o.context;
          ev.context = { used: arr(c.used), missing: arr(c.missing), truncated: arr(c.truncated), chars: Number(c.chars) || 0 };
        }
        if (ev.content !== undefined || ev.reasoning !== undefined || ev.error !== undefined || ev.context) events.push(ev);
      } catch {
        /* unvollständig/ungültig: ignorieren */
      }
    }
  }
  return { events, rest };
}

const arr = (v: unknown): string[] => (Array.isArray(v) ? v.filter((x) => typeof x === "string") : []);

/** Summe der geschätzten Token der gewählten, verfügbaren Quellen. */
export function contextTokens(sources: ContextSource[], selected: string[]): number {
  const set = new Set(selected);
  return sources.filter((s) => s.available && set.has(s.key)).reduce((n, s) => n + s.approxTokens, 0);
}

/** Auswahl bereinigen: nur bekannte, verfügbare Quellen (z. B. nach Neuladen der Liste). */
export function validContext(sources: ContextSource[], selected: string[]): string[] {
  const ok = new Set(sources.filter((s) => s.available).map((s) => s.key));
  return selected.filter((k) => ok.has(k));
}

/** Kurzer Text, was als Kontext angehängt wurde (Labels statt Schlüssel). */
export function contextSummary(info: ContextInfo | undefined, sources: ContextSource[]): string | null {
  if (!info) return null;
  const label = (k: string) => sources.find((s) => s.key === k)?.label ?? k;
  const parts: string[] = [];
  if (info.used.length) parts.push(`Kontext: ${info.used.map(label).join(", ")} (~${Math.round(info.chars / 3.5 / 100) / 10}k Token)`);
  if (info.truncated.length) parts.push(`gekürzt: ${info.truncated.map(label).join(", ")}`);
  if (info.missing.length) parts.push(`nicht verfügbar: ${info.missing.map(label).join(", ")}`);
  return parts.length ? parts.join(" · ") : null;
}

export async function fetchContextSources(signal?: AbortSignal): Promise<ContextSource[]> {
  const r = await fetch(`${LLM_API}/context`, { signal });
  if (!r.ok) throw new Error(`Status ${r.status}`);
  return (await r.json()) as ContextSource[];
}

/** Verlauf → Nachrichten für die KI: ohne Fehler-/leere/laufende Antworten, nur die letzten `max` Einträge. */
export function toApiMessages(turns: ChatTurn[], max = 30): { role: "user" | "assistant"; content: string }[] {
  return turns
    .filter((t) => !t.error && !t.pending && t.content.trim().length > 0)
    .slice(-max)
    .map((t) => ({ role: t.role, content: t.content }));
}

export async function fetchLlmStatus(signal?: AbortSignal): Promise<LlmStatus> {
  const r = await fetch(`${LLM_API}/status`, { signal });
  if (!r.ok) throw new Error(`Status ${r.status}`);
  return (await r.json()) as LlmStatus;
}

/** Streamt eine Antwort; onEvent wird je Stück aufgerufen. Wirft bei HTTP-Fehlern mit der Meldung des Backends. */
export async function streamChat(
  messages: { role: string; content: string }[],
  onEvent: (e: StreamEvent) => void,
  opts: { signal?: AbortSignal; think?: boolean; context?: string[] } = {},
): Promise<void> {
  const r = await fetch(`${LLM_API}/chat/stream`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ messages, think: opts.think, context: opts.context?.length ? opts.context : undefined }),
    signal: opts.signal,
  });
  if (!r.ok || !r.body) {
    let msg = `Fehler ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = String(j.error); } catch { /* kein JSON */ }
    throw new Error(msg);
  }
  const reader = r.body.getReader();
  const dec = new TextDecoder();
  let buf = "";
  for (;;) {
    const { value, done } = await reader.read();
    if (done) break;
    buf += dec.decode(value, { stream: true });
    const { events, rest } = parseSse(buf);
    buf = rest;
    for (const e of events) {
      if (e.done) return;
      onEvent(e);
    }
  }
  const { events } = parseSse(buf + "\n\n");
  for (const e of events) if (!e.done) onEvent(e);
}
