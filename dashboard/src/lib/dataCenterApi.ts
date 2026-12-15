// Data Center: lokale MNQ-Tickdatenbank. Typen, API und reine Hilfsfunktionen (ohne React, mit node --test prüfbar).
// Nur LESEN – Downloads werden im ATAS Session Collector gestartet/gestoppt, nicht im Dashboard.
import { apiUrl } from "./apiBase.ts";

export type DayStatus = "COMPLETE" | "PARTIAL" | "DOWNLOADING" | "MISSING" | "CORRUPT" | "UNAVAILABLE" | "MARKET_CLOSED" | "UNVERIFIED";

export interface DcDay {
  day: string; contract: string | null; status: DayStatus; kind: string | null; trades: number | null; volume: number | null; delta: number | null;
  bytes: number | null; maxGapSeconds: number | null; source: string | null; speed: string | null; reasons: string[];
  firstTradeUtc: string | null; lastTradeUtc: string | null; hasManifest: boolean; lastError: string | null;
}
export interface DcProgress {
  running: boolean; paused: string | null; currentDay: string | null; updatedUtc: string | null; lastEvents: { utc: string; kind: string; msg: string }[];
  secondsPerDayAvg: number | null; openDays: number; hoursRemaining: number | null;
}
export interface DcView {
  configured: boolean; root: string | null; rootSource: string; stateDir: string | null; days: DcDay[]; byStatus: Record<string, number>;
  totalBytes: number; totalTrades: number; freeBytes: number | null; download: DcProgress | null; note: string | null;
}

export async function fetchDataCenter(signal?: AbortSignal): Promise<DcView> {
  const r = await fetch(apiUrl("/api/datacenter/"), { signal });
  if (!r.ok) throw new Error(`Data Center: HTTP ${r.status}`);
  return r.json();
}

// eslint-disable-next-line @typescript-eslint/no-explicit-any
export async function fetchDayManifest(day: string, contract: string, signal?: AbortSignal): Promise<any> {
  const r = await fetch(apiUrl(`/api/datacenter/day?day=${encodeURIComponent(day)}&contract=${encodeURIComponent(contract)}`), { signal });
  if (!r.ok) throw new Error(`Tagesdetail: HTTP ${r.status}`);
  return r.json();
}

/** Status: Farbe (Status-Palette, nie für Serien verwendet), Symbol (Farbe nie allein) und Klartext. */
export const STATUS_META: Record<DayStatus, { label: string; glyph: string; color: string; text: string; pattern?: "hatch" | "outline" }> = {
  COMPLETE: { label: "Vollständig", glyph: "✓", color: "#2fbf71", text: "#06140c" },
  PARTIAL: { label: "Teilweise", glyph: "◐", color: "#e0a526", text: "#1d1300" },
  UNVERIFIED: { label: "Ungeprüft", glyph: "?", color: "#e2702d", text: "#1f0d02" },
  CORRUPT: { label: "Beschädigt", glyph: "✕", color: "#e5484d", text: "#ffffff" },
  DOWNLOADING: { label: "Lädt", glyph: "↓", color: "#3b8eea", text: "#ffffff" },
  MISSING: { label: "Fehlt", glyph: "·", color: "transparent", text: "#8aa0b8", pattern: "outline" },
  UNAVAILABLE: { label: "Nicht verfügbar", glyph: "–", color: "#3a4656", text: "#c9d4e0" },
  MARKET_CLOSED: { label: "Börse geschlossen", glyph: "⌀", color: "#1d2735", text: "#8aa0b8", pattern: "hatch" },
};
export const STATUS_ORDER: DayStatus[] = ["COMPLETE", "PARTIAL", "DOWNLOADING", "UNVERIFIED", "CORRUPT", "MISSING", "UNAVAILABLE", "MARKET_CLOSED"];

/** Kalender eines Monats: Wochenzeilen × Mo–Fr. Leere Zellen = null. Datumsrechnung in UTC (Handelstage sind reine Kalendertage). */
export function monthGrid(year: number, month0: number): (string | null)[][] {
  const days = new Date(Date.UTC(year, month0 + 1, 0)).getUTCDate();
  const rows: (string | null)[][] = [];
  let row: (string | null)[] = [null, null, null, null, null];
  for (let d = 1; d <= days; d++) {
    const dt = new Date(Date.UTC(year, month0, d));
    const wd = (dt.getUTCDay() + 6) % 7; // Mo=0 … So=6; Wochenende gehört zum Montag (keine eigene Zelle)
    if (wd > 4) continue;
    row[wd] = dt.toISOString().slice(0, 10);
    if (wd === 4) { rows.push(row); row = [null, null, null, null, null]; }
  }
  if (row.some((x) => x !== null)) rows.push(row);
  return rows;
}

export function yearsOf(days: DcDay[], fallback: number): number[] {
  const ys = new Set(days.map((d) => Number(d.day.slice(0, 4))));
  ys.add(fallback);
  return [...ys].sort((a, b) => b - a);
}

export function fmtBytes(n: number | null | undefined): string {
  if (n == null) return "–";
  const u = ["B", "KB", "MB", "GB", "TB"]; let i = 0; let v = n;
  while (v >= 1000 && i < u.length - 1) { v /= 1000; i++; }
  return `${v.toFixed(v >= 100 || i === 0 ? 0 : 1).replace(".", ",")} ${u[i]}`;
}

export function fmtInt(n: number | null | undefined): string {
  return n == null ? "–" : n.toLocaleString("de-DE");
}

/** Kurztext für die Hover-Anzeige einer Kalenderzelle. */
export function dayTooltip(d: DcDay | undefined, iso: string): string {
  if (!d) return `${iso}: kein Eintrag (nicht geplant)`;
  const m = STATUS_META[d.status];
  const parts = [`${iso} · ${m.label}`, d.contract ? `Kontrakt ${d.contract}` : null, d.trades != null ? `${fmtInt(d.trades)} Trades` : null,
    d.bytes != null ? fmtBytes(d.bytes) : null, d.reasons.length ? d.reasons.join("; ") : null, d.lastError ? `Fehler: ${d.lastError}` : null];
  return parts.filter(Boolean).join(" · ");
}
