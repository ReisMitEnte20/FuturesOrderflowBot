// Kommandozentrale – Aktualität von Telemetrie und Marktdaten (rein, Node-getestet).
// Grundsatz: Unbekanntes Alter = veraltet. Nichts wird als „live“ gezeigt, was nicht nachweislich frisch ist.

/** Ab diesem Alter (s) gilt Telemetrie als veraltet (wie STALE_AFTER_SECONDS im API-Vertrag). */
export const STALE_SECONDS = 10;
/** Bis zu diesem Alter (s) gilt eine Quelle als „live“. Dazwischen: „verzögert“. */
export const LIVE_SECONDS = 3;

export type Freshness = "live" | "delayed" | "stale" | "unknown";

/** Alter in Sekunden aus ISO-Zeit oder ms; null wenn unbekannt/ungültig. Negative Alter (Uhrversatz) → 0. */
export function ageSeconds(at: string | number | null | undefined, nowMs: number): number | null {
  if (at == null || at === "") return null;
  const ms = typeof at === "number" ? at : Date.parse(at);
  if (!Number.isFinite(ms)) return null;
  return Math.max(0, (nowMs - ms) / 1000);
}

export function freshness(ageSec: number | null | undefined, liveSec = LIVE_SECONDS, staleSec = STALE_SECONDS): Freshness {
  if (ageSec == null || !Number.isFinite(ageSec)) return "unknown";
  if (ageSec <= liveSec) return "live";
  if (ageSec <= staleSec) return "delayed";
  return "stale";
}

/** true = nicht als aktuell darstellen (veraltet oder unbekannt). */
export function isStaleAge(ageSec: number | null | undefined, staleSec = STALE_SECONDS): boolean {
  return ageSec == null || !Number.isFinite(ageSec) || ageSec > staleSec;
}

/** Kompakte Altersangabe: „850 ms“, „12 s“, „3 min“, „2 h“, „3 T“. */
export function fmtAge(sec: number | null | undefined): string {
  if (sec == null || !Number.isFinite(sec)) return "unbekannt";
  if (sec < 0) sec = 0; // Uhrversatz zwischen Quellen – nie negative Alter anzeigen
  if (sec < 1) return `${Math.round(sec * 1000)} ms`;
  if (sec < 60) return `${Math.floor(sec)} s`;
  if (sec < 3600) return `${Math.floor(sec / 60)} min`;
  if (sec < 86400) return `${Math.floor(sec / 3600)} h`;
  return `${Math.floor(sec / 86400)} T`;
}

/** Text für den Veraltet-Zustand, z. B. „veraltet seit 42 s“. */
export function staleText(sec: number | null | undefined): string {
  return sec == null ? "Alter unbekannt" : `veraltet seit ${fmtAge(sec)}`;
}

/** Gleitendes Fenster für Ereignisraten (z. B. Ticks/s). */
export class RateWindow {
  private buckets: { ms: number; n: number }[] = [];
  readonly windowMs: number;
  constructor(windowMs = 5000) { this.windowMs = windowMs; }
  add(nowMs: number, n: number) {
    const last = this.buckets[this.buckets.length - 1];
    const slot = Math.floor(nowMs / 250) * 250;
    if (last && last.ms === slot) last.n += n;
    else this.buckets.push({ ms: slot, n });
    this.trim(nowMs);
  }
  rate(nowMs: number): number {
    this.trim(nowMs);
    const total = this.buckets.reduce((s, b) => s + b.n, 0);
    return total / (this.windowMs / 1000);
  }
  private trim(nowMs: number) {
    const min = nowMs - this.windowMs;
    while (this.buckets.length && this.buckets[0].ms < min) this.buckets.shift();
  }
}
