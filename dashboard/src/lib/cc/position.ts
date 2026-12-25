// Kommandozentrale – Positions- und Risikoberechnung für die Anzeige (rein, Node-getestet).
export const TICK = 0.25;

/** Abstand in Ticks (a − b), gerundet. */
export function ticksBetween(a: number, b: number, tick = TICK): number {
  return Math.round((a - b) / tick);
}

/** Aktuelles R: Gewinn je Kontrakt geteilt durch Anfangsrisiko je Kontrakt (Entry–Stop). null bei Risiko 0. */
export function currentR(side: "Long" | "Short", entry: number, stop: number, price: number): number | null {
  const risk = side === "Long" ? entry - stop : stop - entry;
  if (!(risk > 0)) return null;
  const move = side === "Long" ? price - entry : entry - price;
  return Math.round((move / risk) * 100) / 100;
}

/** Unrealisiert in $ = Punkte × Punktwert × Menge (Punktwert aus der Konfiguration, nicht hart kodiert). */
export function unrealized(side: "Long" | "Short", entry: number, price: number, qty: number, pointValue: number): number {
  const pts = side === "Long" ? price - entry : entry - price;
  return Math.round(pts * pointValue * qty * 100) / 100;
}

/**
 * Lage auf der Leiste Stop → Entry → Target (0 = Stop, 1 = Target), unabhängig von Long/Short.
 * current wird auf [-0.1, 1.1] begrenzt, damit ein Kurs jenseits von Stop/Target am Rand sichtbar bleibt.
 */
export function ladder(stop: number, entry: number, target: number, current?: number | null): { entry: number; current: number | null; valid: boolean } {
  const span = target - stop;
  if (span === 0 || !Number.isFinite(span)) return { entry: 0.5, current: null, valid: false };
  const pos = (x: number) => (x - stop) / span;
  const e = pos(entry);
  const valid = e > 0 && e < 1;
  const c = current == null ? null : Math.max(-0.1, Math.min(1.1, pos(current)));
  return { entry: e, current: c, valid };
}

/** Risiko-Ertrags-Verhältnis (Target-Abstand / Stop-Abstand). */
export function rewardRisk(side: "Long" | "Short", entry: number, stop: number, target: number): number | null {
  const risk = side === "Long" ? entry - stop : stop - entry;
  const reward = side === "Long" ? target - entry : entry - target;
  if (!(risk > 0)) return null;
  return Math.round((reward / risk) * 100) / 100;
}
