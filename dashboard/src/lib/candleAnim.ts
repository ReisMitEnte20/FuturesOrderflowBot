// Offene Kerze im Einzeltrade-Replay, wenn NUR OHLC (Minutenkerze/Minuten-Footprint) vorliegt.
// Reine Darstellung – „Kerze animieren · simuliert“: ein schematischer, reproduzierbarer Pfad Open → Extrem 1 → Extrem 2 → Close.
// Die Reihenfolge der Extreme folgt allein aus der Bar-ID (Hash), nie aus Tradeergebnis, Richtung oder Zufall. Körper und Dochte
// wachsen nur aus bisher erreichten Teilwerten; das finale High/Low erscheint erst, wenn der Pfad es erreicht, der Endzustand ist
// exakt OHLC. Strategie, Indikatoren, Statistik, Risiko, Fills und Mustererkennung lesen diese Werte NIE (nur Chart-Slots).
// Volumen, Delta und Footprint der laufenden Minute sind unbekannt → erst beim Kerzenschluss.

export interface Ohlc { open: number; high: number; low: number; close: number }

/** Anzeige der offenen OHLC-Kerze: animiert (simuliert) oder erst bei Schluss. */
export type CandleAnimMode = "animiert" | "bestaetigt";

export const ANIM_BADGE = "Kerze animiert · simuliert";
export const CONFIRMED_BADGE = "Nur bestätigte Kerzen";
export const UNKNOWN_INTRABAR = "innerhalb dieser Minute · Zeitpunkt unbekannt";

/** FNV-1a über die Bar-ID – stabil über Sitzungen, Browser und Neuladen. */
export function barSeed(id: string | number): number {
  const s = String(id);
  let h = 0x811c9dc5;
  for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 0x01000193) >>> 0; }
  return h >>> 0;
}

/** Schematischer Pfad [Open, Extrem 1, Extrem 2, Close]; highFirst allein aus der Bar-ID. */
export function animPath(b: Ohlc, id: string | number): { highFirst: boolean; pts: [number, number, number, number] } {
  const highFirst = (barSeed(id) & 1) === 1;
  return { highFirst, pts: highFirst ? [b.open, b.high, b.low, b.close] : [b.open, b.low, b.high, b.close] };
}

const snap = (p: number, tick: number, lo: number, hi: number) => {
  const v = tick > 0 ? Math.round(p / tick) * tick : p;
  return Math.min(hi, Math.max(lo, Number(v.toFixed(8))));
};

/** Teilkerze beim Anteil `frac` (0…1) der Kerzendauer. frac ≥ 1 → exakt die gespeicherte OHLC-Kerze. */
export function partialAt(b: Ohlc, id: string | number, frac: number, tick = 0): Ohlc {
  if (!(frac > 0)) return { open: b.open, high: b.open, low: b.open, close: b.open };
  if (frac >= 1) return { open: b.open, high: b.high, low: b.low, close: b.close };
  const { pts } = animPath(b, id);
  const x = frac * 3, seg = Math.min(2, Math.floor(x)), u = x - seg;
  const price = snap(pts[seg] + (pts[seg + 1] - pts[seg]) * u, tick, b.low, b.high);
  let hi = Math.max(b.open, price), lo = Math.min(b.open, price);
  for (let i = 1; i <= seg; i++) { hi = Math.max(hi, pts[i]); lo = Math.min(lo, pts[i]); }
  return { open: b.open, high: hi, low: lo, close: price };
}

/** Anteil der laufenden Kerze an der Marktuhr (0…1). */
export function barFraction(clock: number, openMs: number, durMs = 60_000): number {
  if (!(durMs > 0)) return 1;
  return Math.max(0, Math.min(1, (clock - openMs) / durMs));
}

/** Mehrere Teilkerzen (z. B. abgeschlossene 1m + laufende 1m) zu einer Kerze höherer Ordnung (5m) zusammenfassen. */
export function mergeOhlc(list: readonly Ohlc[]): Ohlc | null {
  if (!list.length) return null;
  let high = -Infinity, low = Infinity;
  for (const k of list) { high = Math.max(high, k.high); low = Math.min(low, k.low); }
  return { open: list[0].open, high, low, close: list[list.length - 1].close };
}

/** Laufende (offene) OHLC-Kerze an der Marktuhr: Kerze nach der letzten geschlossenen, Teilwerte entlang des Pfads.
 *  null bei „Nur bestätigte Kerzen“, ohne Folgekerze oder vor ihrem Open (z. B. Datenlücke/Pause). Bar-ID = Kerzenzeit `t`. */
export function liveCandle<B extends Ohlc & { t: string }>(bars: readonly B[], closedIdx: number, clock: number, mode: CandleAnimMode, grid = 0, durMs = 60_000):
  { i: number; ohlc: Ohlc; frac: number } | null {
  const i = closedIdx + 1;
  if (mode !== "animiert" || i < 0 || i >= bars.length) return null;
  const frac = barFraction(clock, Date.parse(bars[i].t), durMs);
  if (frac <= 0 || frac >= 1) return null;
  return { i, ohlc: partialAt(bars[i], bars[i].t, frac, grid), frac };
}

/** Preisraster aus den Daten selbst (keine fest verdrahteten Tickgrößen): größtes Raster, auf dem alle geprüften Preise liegen. */
export function inferGrid(bars: readonly Ohlc[], sample = 300): number {
  const cands = [1, 0.5, 0.25, 0.1, 0.05, 0.025, 0.01, 0.005, 0.001];
  const xs: number[] = [];
  for (let i = 0; i < Math.min(sample, bars.length); i++) xs.push(bars[i].open, bars[i].high, bars[i].low, bars[i].close);
  if (!xs.length) return 0;
  for (const g of cands) if (xs.every((x) => Math.abs(x / g - Math.round(x / g)) < 1e-6)) return g;
  return 0;
}

const msFmt = new Map<string, Intl.DateTimeFormat>();
/** Marktzeit „hh:mm:ss.mmm“ in der Session-Zeitzone. */
export function clockText(ms: number, tz: string): string {
  if (!Number.isFinite(ms)) return "–";
  let f = msFmt.get(tz);
  if (!f) { f = new Intl.DateTimeFormat("de-DE", { timeZone: tz, hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23" }); msFmt.set(tz, f); }
  const frac = String(((Math.floor(ms) % 1000) + 1000) % 1000).padStart(3, "0");
  return `${f.format(ms)},${frac}`;
}
