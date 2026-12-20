// PROJECT ALPHA IV – reine Hilfsfunktionen (ohne React, mit node --test prüfbar).
// Statusfarben: grün = bestätigte Prüfung, gelb = unklar, rot = gescheitert, grau = Daten fehlen, blau = in Arbeit.
// Kein Grün für leere Tests: unbekannte/fehlende Werte sind grau.

export type Tone = "ok" | "warn" | "bad" | "neutral" | "info";

export const STATUS_TONE: Record<string, Tone> = {
  FORWARD_VALIDATED: "ok", SHADOW_ONLY: "info", PROMISING: "warn", EXPLORATORY: "warn", REFERENCE: "info",
  UNTESTED: "neutral", INSUFFICIENT_DATA: "neutral", PENDING_DATA: "neutral", WAITING_FOR_TICKS: "neutral",
  REJECTED: "bad", PRIOR: "bad",
};
export const STATUS_LABEL: Record<string, string> = {
  FORWARD_VALIDATED: "vorwärts bestätigt", SHADOW_ONLY: "nur Shadow", PROMISING: "vielversprechend", EXPLORATORY: "explorativ",
  REFERENCE: "Referenz", UNTESTED: "ungetestet", INSUFFICIENT_DATA: "Daten reichen nicht", PENDING_DATA: "Daten fehlen",
  WAITING_FOR_TICKS: "wartet auf Ticks", REJECTED: "verworfen", PRIOR: "früher verworfen",
};
export function statusTone(s: string | null | undefined): Tone { return (s && STATUS_TONE[s]) || "neutral"; }
export function statusLabel(s: string | null | undefined): string { return (s && STATUS_LABEL[s]) || (s ?? "–"); }

export const PRODUCTS: { value: string; label: string }[] = [
  { value: "Flex_total", label: "LucidFlex · Auszahlung 50 % vom Gesamtgewinn" },
  { value: "Flex_cycle", label: "LucidFlex · 50 % vom Zyklusgewinn" },
  { value: "Pro_caps", label: "LucidPro · Grenzen 2.000/2.500" },
  { value: "Pro_nocaps", label: "LucidPro · ohne Grenzen" },
  { value: "Pro_acctcons", label: "LucidPro · Consistency auf Kontogewinn" },
];
export const HORIZONS = [30, 60, 90, 120] as const;

export interface MoneyRow {
  horizon: number; product: string; slip: number; combo: string; n: number; passed: number; no_payout: number; funded_failed: number;
  cash: Dist | null; neg_share: Record<string, number>; net_after_fee: Record<string, number | null>; first_payout: Dist | null;
  monthly_A: { months: number; median_month: number | null; bins: Record<string, number> | null; months_ge: Record<string, number> | null; cells: number };
  monthly_C: { n_paths: number; median_month: number | null; months_ge: Record<string, number> | null; cells: number };
  distinct_payout_days: number; distinct_pass_days: number;
}
export interface Dist { n: number; mean: number; median: number; p5: number; p25: number; p75: number; p95: number }

export function combos(rows: MoneyRow[]): string[] {
  return [...new Set(rows.map((r) => r.combo))];
}

export function pickMoney(rows: MoneyRow[], product: string, slip: number, horizon: number, combo: string): MoneyRow | null {
  return rows.find((r) => r.product === product && r.slip === slip && r.horizon === horizon && r.combo === combo) ?? null;
}

/** "Von 100 Starts …": skaliert Zähler auf 100, rundet, gibt den echten Nenner mit. */
export function per100(count: number, n: number): string {
  if (!n) return "–";
  return `${Math.round((100 * count) / n)} von 100`;
}

export const BIN_ORDER = ["0-0", "1-249", "250-499", "500-999", "1000-1399", "1400-1999", "2000-2999", "3000-+"];
export const BIN_LABEL: Record<string, string> = {
  "0-0": "0", "1-249": "1–249", "250-499": "250–499", "500-999": "500–999", "1000-1399": "1.000–1.399",
  "1400-1999": "1.400–1.999", "2000-2999": "2.000–2.999", "3000-+": "3.000+",
};
export function binSeries(bins: Record<string, number> | null | undefined): { label: string; count: number }[] {
  return BIN_ORDER.map((k) => ({ label: BIN_LABEL[k], count: bins?.[k] ?? 0 }));
}

/** Zugriffstiefe der Literatur (1–9) als Text. */
export const ACCESS_LABEL: Record<number, string> = {
  0: "unbekannt", 1: "nur gefunden", 2: "Metadaten", 3: "Abstract gelesen", 4: "Volltext gelesen", 5: "Methodik verstanden",
  6: "reproduzierbar", 7: "implementiert", 8: "getestet", 9: "unabhängig validiert",
};
export function accessLabel(a: number | null | undefined): string { return ACCESS_LABEL[a ?? 0] ?? String(a); }

export function authorsShort(a: unknown): string {
  const list = Array.isArray(a) ? a.map(String) : typeof a === "string" ? a.split(/;|,(?=\s*[A-Z])/).map((s) => s.trim()) : [];
  if (!list.length) return "–";
  return list.length > 2 ? `${list[0]} u. a.` : list.join(", ");
}

export function familyText(f: unknown): string {
  if (Array.isArray(f)) return f.join(", ");
  return typeof f === "string" ? f : "";
}
