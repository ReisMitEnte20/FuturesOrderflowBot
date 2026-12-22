// Kommandozentrale – Entscheidungs-Feed (rein, Node-getestet).
// Gleiche, direkt aufeinanderfolgende Meldungen werden zusammengefasst (count), nichts wird erfunden oder umformuliert.
import type { Decision } from "../ccApi.ts";

export interface FeedItem extends Decision {
  /** Zeit der ältesten zusammengefassten Meldung */
  firstUtc: string;
  key: string;
}

export function decisionKey(d: Decision): string {
  return `${d.timeUtc}|${d.strategyId}|${d.kind}|${d.text}|${d.side ?? ""}|${d.price ?? ""}`;
}

function sameMessage(a: Decision, b: Decision): boolean {
  return a.strategyId === b.strategyId && a.kind === b.kind && a.text === b.text && (a.side ?? null) === (b.side ?? null) && a.source === b.source;
}

/**
 * Fasst aufeinanderfolgende gleiche Meldungen je Strategie zusammen. Eingabe beliebig sortiert; Ausgabe neueste zuerst.
 * count = Summe der Einzelzähler (fehlend = 1). Zeit = neueste, firstUtc = älteste.
 */
export function collapseFeed(items: readonly Decision[]): FeedItem[] {
  const asc = [...items].sort((a, b) => Date.parse(a.timeUtc) - Date.parse(b.timeUtc));
  const out: FeedItem[] = [];
  const lastByStrategy = new Map<string, FeedItem>();
  for (const d of asc) {
    const prev = lastByStrategy.get(d.strategyId);
    if (prev && sameMessage(prev, d)) {
      prev.count = (prev.count ?? 1) + (d.count ?? 1);
      prev.timeUtc = d.timeUtc;
      prev.marketTimeUtc = d.marketTimeUtc ?? prev.marketTimeUtc;
      prev.price = d.price ?? prev.price;
      continue;
    }
    const item: FeedItem = { ...d, count: d.count ?? 1, firstUtc: d.timeUtc, key: decisionKey(d) };
    out.push(item);
    lastByStrategy.set(d.strategyId, item);
  }
  return out.reverse();
}

/** Vereinigt bisherige und neue Rohmeldungen ohne Duplikate (gleicher Schlüssel), begrenzt auf max (neueste behalten). */
export function mergeDecisions(existing: readonly Decision[], incoming: readonly Decision[], max = 1000): Decision[] {
  const seen = new Map<string, Decision>();
  for (const d of existing) seen.set(decisionKey(d), d);
  for (const d of incoming) seen.set(decisionKey(d), d);
  const all = [...seen.values()].sort((a, b) => Date.parse(a.timeUtc) - Date.parse(b.timeUtc));
  return all.length > max ? all.slice(all.length - max) : all;
}

export const DECISION_KIND_LABEL: Record<Decision["kind"], string> = {
  session: "Session",
  profile: "Profil",
  setup: "Setup",
  signal: "Signal",
  risk: "Risiko",
  order: "Order",
  fill: "Fill",
  exit: "Exit",
  block: "Sperre",
  system: "System",
};
