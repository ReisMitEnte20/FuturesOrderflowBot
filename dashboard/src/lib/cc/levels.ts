// Kommandozentrale – Chart-Overlays und Stream-Sequenz (rein, Node-getestet).
import type { ChartLevel } from "../ccApi.ts";

export const TICK = 0.25;

export type LevelCategory = ChartLevel["category"];

/** Kategorien-Filter und Strategie-Filter. Standard: nur „decision“ der gewählten Strategie. */
export function selectLevels(levels: readonly ChartLevel[], strategyId: string | null, categories: ReadonlySet<LevelCategory>): ChartLevel[] {
  return levels.filter((l) => (strategyId == null || l.strategyId === strategyId) && categories.has(l.category));
}

/** Kein Lookahead: Level mit Zeitraum gilt nur innerhalb [fromUtc, toUtc]. Ohne Zeitraum: immer. */
export function levelSpanMs(l: ChartLevel): { from: number | null; to: number | null } {
  const f = l.fromUtc ? Date.parse(l.fromUtc) : NaN, t = l.toUtc ? Date.parse(l.toUtc) : NaN;
  return { from: Number.isFinite(f) ? f : null, to: Number.isFinite(t) ? t : null };
}

export function levelActiveAt(l: ChartLevel, ms: number): boolean {
  const { from, to } = levelSpanMs(l);
  return (from == null || ms >= from) && (to == null || ms <= to);
}

/** Preisspanne eines Levels (Zone: lower..upper, Linie: price..price). */
export function levelRange(l: ChartLevel): { lo: number; hi: number } | null {
  if (l.upper != null && l.lower != null) return { lo: Math.min(l.upper, l.lower), hi: Math.max(l.upper, l.lower) };
  if (l.price != null) return { lo: l.price, hi: l.price };
  return null;
}

/** Abstand des Kurses zum Level in Ticks (0 = innerhalb der Zone). Vorzeichen: + Kurs über Level, − darunter. */
export function distanceTicks(l: ChartLevel, price: number, tick = TICK): number | null {
  const r = levelRange(l);
  if (!r) return null;
  if (price >= r.lo && price <= r.hi) return 0;
  return price > r.hi ? Math.round((price - r.hi) / tick) : -Math.round((r.lo - price) / tick);
}

/** Markt „nahe“ am Level (Zone wird hervorgehoben). */
export function isNear(l: ChartLevel, price: number | null | undefined, withinTicks = 8): boolean {
  if (price == null) return false;
  const d = distanceTicks(l, price);
  return d != null && Math.abs(d) <= withinTicks;
}

/** Sequenzprüfung des Tick-Streams: ok = direkt folgend, duplicate = alt/doppelt (verwerfen), gap = Lücke → Snapshot neu holen. */
export function checkSeq(lastSeq: number | null, seq: number): "ok" | "duplicate" | "gap" | "first" {
  if (lastSeq == null) return "first";
  if (seq === lastSeq + 1) return "ok";
  if (seq <= lastSeq) return "duplicate";
  return "gap";
}
