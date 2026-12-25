// Kommandozentrale – Darstellung von Strategie-, Bedingungs- und Schichtzuständen (rein, Node-getestet).
// Grundsatz: Veraltete Telemetrie wird nie als aktiv oder orderfähig gezeigt.
import type { Condition, ConditionState, Health, Layer, PositionView, StrategyStatus, StrategySummary } from "../ccApi.ts";

export type Tone = "ok" | "warn" | "error" | "info" | "armed" | "neutral" | "muted";

export const STATUS_META: Record<StrategyStatus, { label: string; tone: Tone }> = {
  OFFLINE: { label: "Offline", tone: "muted" },
  INITIALIZING: { label: "Initialisiert", tone: "info" },
  WARMING_UP: { label: "Warm-up", tone: "info" },
  OBSERVING: { label: "Beobachtet", tone: "info" },
  SHADOW: { label: "Shadow", tone: "info" },
  ARMED: { label: "Scharf", tone: "armed" },
  WAITING_FOR_SETUP: { label: "Wartet auf Setup", tone: "neutral" },
  SETUP_DETECTED: { label: "Setup erkannt", tone: "warn" },
  WAITING_FOR_CONFIRMATION: { label: "Wartet auf Bestätigung", tone: "warn" },
  ENTRY_READY: { label: "Einstieg bereit", tone: "warn" },
  ORDER_PENDING: { label: "Order ausstehend", tone: "warn" },
  PARTIALLY_FILLED: { label: "Teilweise gefüllt", tone: "warn" },
  IN_POSITION: { label: "In Position", tone: "ok" },
  MANAGING_POSITION: { label: "Position wird verwaltet", tone: "ok" },
  COOLDOWN: { label: "Cooldown", tone: "neutral" },
  DAILY_TARGET_REACHED: { label: "Tagesziel erreicht", tone: "ok" },
  DAILY_LOSS_LIMIT_REACHED: { label: "Tagesverlustlimit erreicht", tone: "error" },
  DATA_STALE: { label: "Daten veraltet", tone: "warn" },
  RISK_BLOCKED: { label: "Risiko-Sperre", tone: "error" },
  ACCOUNT_LOCKED: { label: "Konto gesperrt", tone: "error" },
  ERROR: { label: "Fehler", tone: "error" },
  SESSION_CLOSED: { label: "Session geschlossen", tone: "muted" },
  RESEARCH_ONLY: { label: "Nur Research", tone: "muted" },
};

export function statusMeta(s: StrategyStatus | string | null | undefined): { label: string; tone: Tone } {
  return (s && STATUS_META[s as StrategyStatus]) || { label: s ? String(s) : "Unbekannt", tone: "muted" };
}

export const MODE_META: Record<StrategySummary["mode"], { label: string; short: string; title: string }> = {
  "atas-sim": { label: "ATAS-Simulator", short: "SIM", title: "Darf nach Freigabe in ATAS Simulator-Orders senden" },
  shadow: { label: "Shadow", short: "SHADOW", title: "Rechnet nur mit – sendet keine Orders" },
  research: { label: "Research", short: "RESEARCH", title: "Deaktivierter Kandidat – nur Auswertung" },
};

export const CONDITION_META: Record<ConditionState, { label: string; symbol: string; tone: Tone }> = {
  PASSED: { label: "erfüllt", symbol: "✓", tone: "ok" },
  FAILED: { label: "nicht erfüllt", symbol: "✕", tone: "error" },
  WAITING: { label: "wartet", symbol: "…", tone: "warn" },
  BLOCKED: { label: "gesperrt", symbol: "⊘", tone: "error" },
  EXPIRED: { label: "abgelaufen", symbol: "⌛", tone: "muted" },
  UNKNOWN: { label: "unbekannt", symbol: "?", tone: "muted" },
  NOT_APPLICABLE: { label: "nicht relevant", symbol: "–", tone: "muted" },
};

export function conditionMeta(s: ConditionState | string): { label: string; symbol: string; tone: Tone } {
  return CONDITION_META[s as ConditionState] ?? CONDITION_META.UNKNOWN;
}

/** Pflichtbedingungen: erfüllt / gesamt. NIE als Wahrscheinlichkeit interpretieren. */
export function requiredSummary(conds: readonly Condition[]): { passed: number; total: number; text: string } {
  const req = conds.filter((c) => c.required && c.state !== "NOT_APPLICABLE");
  const passed = req.filter((c) => c.state === "PASSED").length;
  return { passed, total: req.length, text: `${passed} von ${req.length} Pflichtbedingungen erfüllt` };
}

export function summaryText(s: { passed: number; total: number } | null | undefined): string {
  return s ? `${s.passed} von ${s.total} Pflichtbedingungen erfüllt` : "Bedingungen unbekannt";
}

/** Erste nicht erfüllte Pflichtbedingung (in Listenreihenfolge). */
export function firstOpenRequired(conds: readonly Condition[]): Condition | null {
  return conds.find((c) => c.required && c.state !== "PASSED" && c.state !== "NOT_APPLICABLE") ?? null;
}

export function layerState(layers: readonly Layer[], id: Layer["id"]): Layer["state"] {
  return layers.find((l) => l.id === id)?.state ?? "unknown";
}

/**
 * Anzeige „scharf“ (darf Orders senden): nur wenn Telemetrie frisch, Modus atas-sim, orderCapable und Schicht armed = yes.
 * Veraltete oder unbekannte Telemetrie ⇒ nie scharf.
 */
export function armedDisplay(s: Pick<StrategySummary, "mode" | "stale" | "orderCapable" | "layers">): "scharf" | "nicht scharf" | "unbekannt" {
  if (s.stale) return "unbekannt";
  if (s.mode !== "atas-sim") return "nicht scharf";
  const armed = layerState(s.layers, "armed");
  if (armed === "unknown") return "unbekannt";
  return s.orderCapable && armed === "yes" ? "scharf" : "nicht scharf";
}

/** Status, wie er angezeigt wird: bei veralteter Telemetrie immer DATA_STALE-Darstellung statt eines aktiven Zustands. */
export function displayStatus(s: Pick<StrategySummary, "status" | "stale">): { label: string; tone: Tone; stale: boolean } {
  if (s.stale && s.status === "DATA_STALE") return { label: "Daten veraltet", tone: "warn", stale: true };
  if (s.stale && s.status !== "RESEARCH_ONLY" && s.status !== "OFFLINE") {
    return { label: `${statusMeta(s.status).label} (veraltet)`, tone: "warn", stale: true };
  }
  return { ...statusMeta(s.status), stale: false };
}

export function healthTone(h: Health | string | null | undefined): Tone {
  return h === "ok" ? "ok" : h === "warn" ? "warn" : h === "error" ? "error" : h === "off" ? "muted" : "muted";
}

/** Schutzorder-Zustand: „geplant“ ist nie „bestätigt“. */
export function protectiveMeta(state: PositionView["stopOrder"]): { label: string; tone: Tone; confirmed: boolean } {
  switch (state) {
    case "bestätigt": return { label: "bestätigt", tone: "ok", confirmed: true };
    case "gesendet": return { label: "gesendet – unbestätigt", tone: "warn", confirmed: false };
    case "geplant": return { label: "nur geplant", tone: "warn", confirmed: false };
    case "abgelehnt": return { label: "abgelehnt", tone: "error", confirmed: false };
    default: return { label: "keine", tone: "muted", confirmed: false };
  }
}

/** Shadow-Bedingungen rechnet das Backend selbst aus Recorder-Ticks – unabhängig von der ATAS-Telemetrie. */
export const INDEPENDENT_FRESH_SECONDS = 15;
export function isIndependentFresh(c: Pick<Condition, "source" | "timeUtc">, nowMs: number): boolean {
  if (!/^Shadow\b/.test(c.source ?? "") || !c.timeUtc) return false;
  const age = (nowMs - Date.parse(c.timeUtc)) / 1000;
  return Number.isFinite(age) && age <= INDEPENDENT_FRESH_SECONDS;
}

/**
 * Angezeigter Zustand einer Bedingung. Bei veralteter Strategie-Telemetrie wird nur noch angezeigt, was eine
 * unabhängige, frische Quelle (Shadow-Auswertung im Backend, Zeitstempel ≤ 15 s) belegt; alles andere ist „unbekannt“.
 */
export function effectiveCondition<C extends Condition>(c: C, strategyStale: boolean, nowMs: number): C & { shownState: Condition["state"]; viaShadow: boolean } {
  const indep = isIndependentFresh(c, nowMs);
  return { ...c, shownState: strategyStale && !indep ? "UNKNOWN" : c.state, viaShadow: strategyStale && indep };
}
