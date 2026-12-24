// Data Center: lokale MNQ-Tickdatenbank. Typen, API und reine Hilfsfunktionen (ohne React, mit node --test prüfbar).
// Nur LESEN – Downloads werden im ATAS Session Collector gestartet/gestoppt, nicht im Dashboard.
import { apiUrl } from "./apiBase.ts";

export type DayStatus = "COMPLETE" | "COMPLETE_SINGLE_SOURCE" | "COMPLETE_THIN_MARKET" | "PARTIAL" | "CONTRACT_UNCERTAIN" | "SUSPECT" | "DOWNLOADING"
  | "MISSING" | "SOURCE_INVALID" | "CORRUPT" | "UNAVAILABLE" | "MARKET_CLOSED" | "UNVERIFIED";

/** Datenquelle des Data Centers: „genesis“ = historische kontinuierliche MNQ-Datenbank (Standard), „replay“ = alte ATAS-Replay-Datenbank. */
export type DcSource = "genesis" | "replay";

/** Alle COMPLETE-Varianten gelten als vollständig geprüft. */
export const isComplete = (s: string | null | undefined): boolean => !!s && s.startsWith("COMPLETE");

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
  forwardFrom?: string; stateDirs?: string[] | null; cacheFreeBytes?: number | null; cacheDir?: string | null;
  source?: DcSource; completeDays?: number;
}

/** Vollständige Tage aus byStatus (alle COMPLETE-Varianten) – funktioniert auch mit älteren Backends ohne completeDays. */
export function completeDays(v: Pick<DcView, "byStatus" | "completeDays">): number {
  if (typeof v.completeDays === "number" && v.completeDays > 0) return v.completeDays;
  return Object.entries(v.byStatus ?? {}).filter(([k]) => isComplete(k)).reduce((a, [, n]) => a + (n ?? 0), 0);
}

export async function fetchDataCenter(signal?: AbortSignal, source: DcSource = "genesis"): Promise<DcView> {
  const r = await fetch(apiUrl(`/api/datacenter/?source=${source}`), { signal });
  if (!r.ok) throw new Error(`Data Center: HTTP ${r.status}`);
  return r.json();
}

// eslint-disable-next-line @typescript-eslint/no-explicit-any
export async function fetchDayManifest(day: string, contract: string, signal?: AbortSignal, source: DcSource = "genesis"): Promise<any> {
  const r = await fetch(apiUrl(`/api/datacenter/day?day=${encodeURIComponent(day)}&contract=${encodeURIComponent(contract)}&source=${source}`), { signal });
  if (!r.ok) throw new Error(`Tagesdetail: HTTP ${r.status}`);
  return r.json();
}

/** Status: Farbe (Status-Palette, nie für Serien verwendet), Symbol (Farbe nie allein) und Klartext. */
export const STATUS_META: Record<DayStatus, { label: string; glyph: string; color: string; text: string; pattern?: "hatch" | "outline" }> = {
  COMPLETE: { label: "Vollständig", glyph: "✓", color: "#2fbf71", text: "#06140c" },
  COMPLETE_SINGLE_SOURCE: { label: "Vollständig (eine Quelle)", glyph: "✔", color: "#2fbf71", text: "#06140c" },
  COMPLETE_THIN_MARKET: { label: "Vollständig (dünner Markt)", glyph: "◒", color: "#2fbf71", text: "#06140c" },
  PARTIAL: { label: "Teilweise", glyph: "◐", color: "#e0a526", text: "#1d1300" },
  CONTRACT_UNCERTAIN: { label: "Kontrakt unsicher", glyph: "⇄", color: "#e0a526", text: "#1d1300" },
  SUSPECT: { label: "Verdächtig", glyph: "!", color: "#e0a526", text: "#1d1300" },
  SOURCE_INVALID: { label: "Quelle ungültig", glyph: "⊘", color: "#e5484d", text: "#ffffff" },
  UNVERIFIED: { label: "Ungeprüft", glyph: "?", color: "#e2702d", text: "#1f0d02" },
  CORRUPT: { label: "Beschädigt", glyph: "✕", color: "#e5484d", text: "#ffffff" },
  DOWNLOADING: { label: "Lädt", glyph: "↓", color: "#3b8eea", text: "#ffffff" },
  MISSING: { label: "Fehlt", glyph: "·", color: "transparent", text: "#8aa0b8", pattern: "outline" },
  UNAVAILABLE: { label: "Nicht verfügbar", glyph: "–", color: "#3a4656", text: "#c9d4e0" },
  MARKET_CLOSED: { label: "Börse geschlossen", glyph: "⌀", color: "#1d2735", text: "#8aa0b8", pattern: "hatch" },
};
export const STATUS_ORDER: DayStatus[] = ["COMPLETE", "COMPLETE_SINGLE_SOURCE", "COMPLETE_THIN_MARKET", "PARTIAL", "CONTRACT_UNCERTAIN", "SUSPECT",
  "DOWNLOADING", "UNVERIFIED", "SOURCE_INVALID", "CORRUPT", "MISSING", "UNAVAILABLE", "MARKET_CLOSED"];

/** Status-Metadaten mit Rückfall für unbekannte (neuere) Statuswerte – nie undefined. */
export function statusMeta(s: string | null | undefined): { label: string; glyph: string; color: string; text: string; pattern?: "hatch" | "outline" } {
  return (s && STATUS_META[s as DayStatus]) || { label: s ? String(s) : "Unbekannt", glyph: "?", color: "#3a4656", text: "#c9d4e0" };
}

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
  const m = statusMeta(d.status);
  const parts = [`${iso} · ${m.label}`, d.contract ? `Kontrakt ${d.contract}` : null, d.trades != null ? `${fmtInt(d.trades)} Trades` : null,
    d.bytes != null ? fmtBytes(d.bytes) : null, d.reasons.length ? d.reasons.join("; ") : null, d.lastError ? `Fehler: ${d.lastError}` : null];
  return parts.filter(Boolean).join(" · ");
}

// ---------------- Jahreskalender (PULSE GLOBAL, 2026-12-22): sechs Farben + Forward getrennt ----------------
export type CalClass = "verified" | "partial" | "gap" | "pending" | "running" | "closed" | "forward";

/** Kalenderfarben laut Vorgabe; Symbol + Klartext zusätzlich (Farbe nie allein). */
export const CAL_META: Record<CalClass, { label: string; glyph: string; color: string; text: string; outline?: boolean }> = {
  verified: { label: "Vollständig und geprüft", glyph: "✓", color: "#2fbf71", text: "#06140c" },
  partial: { label: "Teilweise / ungeprüft", glyph: "◐", color: "#e0c326", text: "#1d1700" },
  gap: { label: "Bestätigte Datenlücke", glyph: "✕", color: "#e5484d", text: "#ffffff" },
  pending: { label: "Noch nicht heruntergeladen", glyph: "·", color: "#5b6675", text: "#e6edf5" },
  running: { label: "Download läuft", glyph: "↓", color: "#3b8eea", text: "#ffffff" },
  closed: { label: "Kein Handelstag", glyph: "⌀", color: "#1d2735", text: "#8aa0b8" },
  forward: { label: "Forward (Live-Recorder, nicht historisch)", glyph: "▸", color: "transparent", text: "#b49cf0", outline: true },
};
export const CAL_ORDER: CalClass[] = ["verified", "partial", "gap", "pending", "running", "closed", "forward"];

/** Ganztägig geschlossene CME-Globex-Tage (Aktienindex) – Spiegel der Tabelle in research/data-engine/globex.py (ungeprüft wie dort). */
export const CME_CLOSED = new Set(["2023-01-02", "2023-04-07", "2023-12-25", "2024-01-01", "2024-03-29", "2024-12-25", "2025-01-01", "2025-04-18",
  "2025-12-25", "2026-01-01", "2026-04-03", "2026-12-25", "2027-01-01", "2027-03-26", "2027-12-24"]);

/** Ein Kalendertag → Klasse. Forward-Tage (ab forwardFrom) gehören nie zur historischen Datenbank. */
export function calendarClass(d: DcDay | undefined, iso: string, forwardFrom = "2026-12-14"): CalClass {
  if (d?.status === "DOWNLOADING") return "running";
  if (d?.status === "MARKET_CLOSED" || CME_CLOSED.has(iso)) return "closed";
  if (iso >= forwardFrom) return "forward";
  if (!d) return "pending";
  if (isComplete(d.status)) return "verified";
  switch (d.status) {
    case "PARTIAL": case "UNVERIFIED": case "CONTRACT_UNCERTAIN": case "SUSPECT": return "partial";
    case "CORRUPT": case "UNAVAILABLE": case "SOURCE_INVALID": return "gap";
    default: return "pending";
  }
}

export function countClasses(days: DcDay[], isos: string[], forwardFrom?: string): Record<CalClass, number> {
  const by = new Map(days.map((d) => [d.day, d]));
  const out = Object.fromEntries(CAL_ORDER.map((c) => [c, 0])) as Record<CalClass, number>;
  for (const iso of isos) out[calendarClass(by.get(iso), iso, forwardFrom)]++;
  return out;
}

export interface MinuteBar { t: number; o: number; h: number; l: number; c: number; v: number; d: number }

/** minuteBars aus dem Manifest ({fields, rows}) → Objekte; fehlend/unbekannt → leer (nichts erfinden). */
export function parseMinuteBars(m: unknown): MinuteBar[] {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const mb = (m as any)?.minuteBars;
  if (!mb || !Array.isArray(mb.rows) || !Array.isArray(mb.fields) || mb.fields[0] !== "minuteUtcEpoch") return [];
  return mb.rows.filter((r: unknown) => Array.isArray(r) && r.length >= 7)
    .map((r: number[]) => ({ t: r[0], o: r[1], h: r[2], l: r[3], c: r[4], v: r[5], d: r[6] }));
}

/** Abdeckung je Session aus dem Manifest; ältere Manifeste ohne Feld → null je Session. */
export function sessionCoverage(m: unknown): { name: string; pct: number | null }[] {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const c = (m as any)?.sessionCoveragePct ?? {};
  return [["Asien", "Asien"], ["London", "London"], ["New York", "New York"], ["Spät", "Spaet"]]
    .map(([name, key]) => ({ name, pct: typeof c[key] === "number" ? c[key] : null }));
}
