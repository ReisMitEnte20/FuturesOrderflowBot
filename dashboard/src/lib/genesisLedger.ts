// GENESIS-Forschungs-Ledger: Typen, API und reine Hilfsfunktionen (ohne React, mit node --test prüfbar).
// Quelle: GET /api/research/genesis/ledger|variants|bars (nur lesen). Erzeugt von research/genesis-engine/export_ledger.py
// aus den gespeicherten Studien-Tagesdateien. Hier wird nichts hochgerechnet oder geschätzt.
import { apiUrl } from "./apiBase.ts";

export interface LedgerItem {
  slug: string; study: string; variant: string; title: string; block: string; verdict: "passed" | "failed" | "diagnostic" | "unknown";
  inRegister: boolean; trades: number; net: number; netS2: number | null; pf: number | null; maxDrawdown: number; from: string | null; to: string | null;
  /** Ab Studie 34 im Index; fehlt bei älteren Ledgern (dort immer MNQ). */
  instrument?: string | null;
  priority: number | null;
}
export interface LedgerCandidate {
  slug: string; study: string; variant: string; title: string; status: "awaiting-oos" | "oos-passed" | "oos-failed" | "oos-unknown"; statusText: string;
  dev: LedgerItem; oos: LedgerItem | null; next: (LedgerItem & { label: string }) | null;
}
export interface LedgerIndex { configured: boolean; dir: string | null; version?: string; generatedUtc?: string; items: LedgerItem[]; candidate?: LedgerCandidate | null }

export interface LedgerMetrics {
  trades: number; net: number; netS2: number | null; winRate: number | null; pf: number | null; expectancy: number | null; avgTicks: number | null;
  avgWin: number | null; avgLoss: number | null; fees: number; avgHoldMin: number | null;
}
export interface LedgerTrade {
  n: number; day: string; side: "Long" | "Short"; qty: number; signalUtc: string | null; entryUtc: string | null; exitUtc: string | null;
  entryEt: string | null; exitEt: string | null; entry: number | null; exit: number | null; grossTicks: number; grossUsd: number; feesUsd: number;
  slippageTicks: number; slippageUsd: number; netUsd: number; netS2Usd: number | null; exitReason: string; segment: string | null; holdMin: number;
  /** Ab Studie 34: MNQ, MES oder „MNQ+MES“ (Spread). Ältere Ledger handeln nur MNQ und lassen das Feld weg. */
  instrument?: string;
  block?: string;
}
export interface LedgerMeta {
  study: string; variant: string; slug: string; title: string; block: string; from: string | null; to: string | null; years: number | null;
  tradedFrom?: string | null; tradedDays?: number; instrument: string; qty: number; tickSize: number; tickValue: number; feePerSide: number | null;
  costs: { S1: string; S2: string }; execution: string; protocol: string; result: string; inRegister: boolean; note: string | null;
  verdict: LedgerItem["verdict"]; registerResult: Record<string, unknown> | null; generatedUtc: string;
  blockResults?: Record<string, { trades: number | null; net: number | null; pf: number | null }> | null;
}
export interface LedgerDetail {
  meta: LedgerMeta; summary: LedgerMetrics;
  curve: { equity: { day: string; net: number; equity: number; drawdown: number }[]; maxDrawdown: number; bestDays: { day: string; net: number }[];
    worstDays: { day: string; net: number }[]; top10Share: number | null; netWithoutTop10: number; days: number; tradeDays: number };
  byYear: Record<string, LedgerMetrics>; bySide: Record<string, LedgerMetrics>; exitReasons: Record<string, number>;
  gate: Record<string, boolean> | null; controls: Record<string, unknown> | null; tradeCount: number;
}
export interface TradePage { total: number; skip: number; take: number; items: LedgerTrade[] }
export interface DayBars { day: string; cols: string[]; rows: [number, number, number, number, number, number, number][] }

async function getJson<T>(path: string, what: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(apiUrl(path), { signal });
  if (!r.ok) {
    let msg = `${what}: HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = j.error; } catch { /* ohne JSON */ }
    throw new Error(msg);
  }
  return r.json() as Promise<T>;
}

/** Ledger-Slug → (Studie, Variante als URL-Segment). */
export function parseSlug(slug: string): { study: string; variant: string } | null {
  const i = slug.indexOf("__");
  if (i <= 0) return null;
  return { study: slug.slice(0, i), variant: slug.slice(i + 2) };
}
/** Register-Strategie „STUDY5/N03/HI“ → Ledger-Slug „STUDY5__N03-HI“. */
export function slugOfStrategy(strategy: string): string {
  const i = strategy.indexOf("/");
  return i > 0 ? `${strategy.slice(0, i)}__${strategy.slice(i + 1).replace(/\//g, "-")}` : strategy;
}
/** configId → Variante im Slug: alles außer A–Z a–z 0–9 - wird „-“, höchstens 24 Zeichen
 *  (gleiche Regel wie research/genesis-engine/export_ledger_s34.py → variant_of). „DEV|z2.5“ → „DEV-z2-5“. */
export function variantOfConfig(configId: string): string {
  return configId.replace(/[^A-Za-z0-9-]+/g, "-").replace(/-{2,}/g, "-").replace(/^-+|-+$/g, "").slice(0, 24).replace(/-+$/, "");
}
/** Ledger-Slug einer Registerzeile. Ab Studie 34 heißen Strategien „S34-…“ und alle Varianten einer Studie teilen den Namen –
 *  dort unterscheidet erst die configId. Ein Ledger gibt es nur für den DEV-Block (Prüfjahre → null, nicht anklickbar). */
export function slugOfExperiment(e: { strategy: string; configId?: string | null; block?: string | null }): string | null {
  const m = /^S(\d{1,4})-/.exec(e.strategy);
  if (!m) return slugOfStrategy(e.strategy);
  if (!e.configId || (e.block != null && e.block !== "DEV")) return null;
  const v = variantOfConfig(e.configId);
  return v ? `STUDY${Number(m[1])}__${v}` : null;
}

export const ledgerApi = {
  index: (signal?: AbortSignal) => getJson<LedgerIndex>("/api/research/genesis/ledger", "Forschungs-Ledger", signal),
  variant: (slug: string, signal?: AbortSignal) => {
    const k = parseSlug(slug);
    if (!k) return Promise.reject(new Error("Ungültige Ledger-Kennung"));
    return getJson<LedgerDetail>(`/api/research/genesis/variants/${encodeURIComponent(k.study)}/${encodeURIComponent(k.variant)}`, "Variante", signal);
  },
  trades: (slug: string, opts: { skip?: number; take?: number; side?: string; year?: string; result?: string } = {}, signal?: AbortSignal) => {
    const k = parseSlug(slug);
    if (!k) return Promise.reject(new Error("Ungültige Ledger-Kennung"));
    const p = new URLSearchParams({ skip: String(opts.skip ?? 0), take: String(opts.take ?? 5000) });
    for (const x of ["side", "year", "result"] as const) if (opts[x]) p.set(x, opts[x]!);
    return getJson<TradePage>(`/api/research/genesis/variants/${encodeURIComponent(k.study)}/${encodeURIComponent(k.variant)}/trades?${p}`, "Trades", signal);
  },
  bars: (day: string, signal?: AbortSignal) => getJson<DayBars>(`/api/research/genesis/bars/${day}`, "Balken", signal),
};

// ------------------------------------------------------------------------------------------ Darstellung (rein)

export const VERDICT_LABEL: Record<LedgerItem["verdict"], string> = {
  passed: "bestanden", failed: "durchgefallen", diagnostic: "Diagnose (nicht im Register)", unknown: "ohne Urteil",
};

/** „2021-01-04“ → „01.2021“. */
export function monthYear(d: string | null | undefined): string {
  return d && /^\d{4}-\d{2}/.test(d) ? `${d.slice(5, 7)}.${d.slice(0, 4)}` : "–";
}

/** Klartext der Einheit: Zeitraum, Länge, 1 Kontrakt, Kostenannahme – überall gleich formuliert. */
export function unitNote(m: Pick<LedgerMeta, "block" | "from" | "to" | "years" | "instrument" | "qty">): string {
  const yrs = m.years != null ? ` (${m.years.toLocaleString("de-DE", { maximumFractionDigits: 1 })} Jahre)` : "";
  const what = m.instrument.includes("Spread") ? "Paar-Trades aus 2 MNQ gegen MES"
    : m.instrument.includes("+") ? `${m.qty} Kontrakt je Trade (MNQ oder MES)` : `${m.qty} ${m.instrument}-Kontrakt`;
  return `Netto über ${m.block} ${monthYear(m.from)}–${monthYear(m.to)}${yrs}, ${what}, nach Gebühren + 1 Tick Slippage je Seite`;
}

/** Kurzetikett für Listen: „Forschung · DEV 01.2021–06.2024 · 1 MNQ · nach Kosten“. */
export function sourceTag(m: Pick<LedgerItem, "block" | "from" | "to"> & { instrument?: string | null }): string {
  const ins = !m.instrument || m.instrument === "MNQ" ? "1 MNQ" : m.instrument.includes("Spread") ? "Spread MNQ/MES" : "MNQ + MES";
  return `Forschung · ${m.block} ${monthYear(m.from)}–${monthYear(m.to)} · ${ins} · nach Kosten`;
}

/** Gate-Schlüssel des Berichts → lesbare Zeile. Unbekannte Schlüssel bleiben sichtbar (nichts verschwindet). */
const GATE_LABEL: Record<string, string> = {
  "trades>=200": "Mindestens 200 Trades",
  "pf>=1.10": "Profit Factor ≥ 1,10",
  "expectancy>0": "Erwartungswert je Trade > 0",
  "netS2>0": "Netto bei 2 Ticks Slippage > 0",
  "pDir<0.10": "Besser als zufällige Richtung (p < 0,10)",
  "controlP<0.10": "Besser als Kontrolle (p < 0,10)",
  "holm<=0.20": "Mehrfachtest-Korrektur Holm ≤ 0,20",
  "mechP<0.10": "Mechanismus belegt (p < 0,10)",
  "kill:negYears<2": "Höchstens 1 negatives Jahr",
  "(a)beta>0&p<0.10": "Mehr als „einfach long“ (Beta, p < 0,10)",
  "(b)shortNotSigNeg": "Short-Seite nicht signifikant negativ",
  "(c)pTime<0.10": "Einstiegszeitpunkt besser als Zufall (p < 0,10)",
  "clean2021-2022:net>0&pf>=1": "Unberührter Teil 2021–2022: netto > 0, PF ≥ 1",
  "beta:excess>0&p<0.10": "Mehr als „einfach long“ (Beta-Überschuss, p < 0,10)",
  "betaAdjExp>0": "Erwartungswert nach Beta-Abzug > 0",
  "controlP<0.10(dir+timePlacebo)": "Besser als Zufallsrichtung und Zeit-Placebo (p < 0,10)",
  "maxTradesPerDay<=3": "Höchstens 3 Trades je Tag",
  "symmetry:shortNotSigNeg": "Short-Seite nicht signifikant negativ",
  "timing:pTime<0.10": "Einstiegszeitpunkt besser als Zufall (p < 0,10)",
};
export function gateRows(gate: Record<string, boolean> | null | undefined): { key: string; label: string; ok: boolean }[] {
  if (!gate) return [];
  return Object.entries(gate).map(([key, ok]) => ({ key, label: GATE_LABEL[key] ?? key, ok: !!ok }));
}

/** Trades → geschlossene Trades für Equity/Kennzahlen (Zeit = Ausstieg). */
export function toClosed(trades: readonly Pick<LedgerTrade, "exitUtc" | "netUsd" | "feesUsd" | "block">[]): { t: number; net: number; fees: number; period: string | null }[] {
  return trades.filter((x) => x.exitUtc).map((x) => ({ t: Date.parse(x.exitUtc!), net: x.netUsd, fees: x.feesUsd, period: x.block ?? null }));
}

/** Ziel-URLs – eine Stelle, damit Forschung, Ergebnisse, Replay und Cockpit gleich verlinken. */
export function reportHref(slug: string): string { return `/backtesting?view=results&gen=${encodeURIComponent(slug)}`; }
export function replayHref(slug: string, day?: string | null, n?: number | null): string {
  const p = new URLSearchParams({ view: "replay", gen: slug });
  if (day) p.set("gday", day);
  if (n != null) p.set("gt", String(n));
  return `/backtesting?${p}`;
}

/** Studie für Gruppierung im Auswahlfeld: Kandidaten zuerst (priority), dann Studie/Variante. */
export function sortItems(items: readonly LedgerItem[]): LedgerItem[] {
  const num = (s: string) => Number((s.match(/\d+/) ?? ["999"])[0]);
  return [...items].sort((a, b) => (a.priority ?? 99) - (b.priority ?? 99) || num(a.study) - num(b.study) || a.study.localeCompare(b.study) || a.variant.localeCompare(b.variant));
}

/** Status des Kandidaten als Ampel-Klasse + Kurztext (ehrlich; C02X durchgefallen = geschlossen). */
export function candidateTone(c: Pick<LedgerCandidate, "status"> | null | undefined): "good" | "warn" | "bad" | "idle" {
  if (!c) return "idle";
  return c.status === "oos-passed" ? "good" : c.status === "oos-failed" ? "bad" : c.status === "awaiting-oos" ? "warn" : "idle";
}

/** Minutenbalken eines Tages auf ein Fenster um die Trades kürzen (± Rand in Minuten); ohne Trades: RTH 09:30–16:00 ET. */
export function windowRows(rows: DayBars["rows"], trades: readonly Pick<LedgerTrade, "entryUtc" | "exitUtc">[], padMin = 45): DayBars["rows"] {
  if (!rows.length) return rows;
  const ts = trades.flatMap((t) => [t.entryUtc, t.exitUtc]).filter(Boolean).map((x) => Date.parse(x!) / 1000);
  if (!ts.length) {
    const rth = rows.filter((r) => { const hm = etHm(r[0]); return hm >= "09:30" && hm < "16:00"; });
    return rth.length ? rth : rows;
  }
  const lo = Math.min(...ts) - padMin * 60, hi = Math.max(...ts) + padMin * 60;
  const out = rows.filter((r) => r[0] + 60 > lo && r[0] <= hi);
  return out.length ? out : rows;
}

// ------------------------------------------------------------------------------------------ Replay (rein)

const ET_HM = new Intl.DateTimeFormat("en-GB", { timeZone: "America/New_York", hour: "2-digit", minute: "2-digit", hourCycle: "h23" });
/** Unix-Sekunden → „HH:MM“ New York. */
export function etHm(sec: number): string { return ET_HM.format(new Date(sec * 1000)); }

export interface ReplayTradeMark { n: number; side: "Long" | "Short"; entrySlot: number | null; exitSlot: number | null; entry: number | null; exit: number | null; net: number }
/** Minutenbalken + Trades → Slot-Index (Balken, der die Minute enthält) je Ein-/Ausstieg. Außerhalb des Fensters: null. */
export function replayMarks(rows: DayBars["rows"], trades: readonly LedgerTrade[]): ReplayTradeMark[] {
  const idx = (iso: string | null) => {
    if (!iso || !rows.length) return null;
    const s = Math.floor(Date.parse(iso) / 1000);
    if (s < rows[0][0] || s >= rows[rows.length - 1][0] + 60) return null;
    let lo = 0, hi = rows.length - 1;
    while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (rows[mid][0] <= s) lo = mid; else hi = mid - 1; }
    return lo;
  };
  return trades.map((t) => ({ n: t.n, side: t.side, entrySlot: idx(t.entryUtc), exitSlot: idx(t.exitUtc), entry: t.entry, exit: t.exit, net: t.netUsd }));
}

/** Das Replay zeigt MNQ-1-Minuten-Balken: nur MNQ-Trades passen auf diesen Chart (MES/Spread ab Studie 34 nicht). */
export function onMnqChart(t: Pick<LedgerTrade, "instrument">): boolean { return !t.instrument || t.instrument === "MNQ"; }

/** Handelstage einer Variante (sortiert) und Nachbarn eines Tages. */
export function tradeDays(trades: readonly Pick<LedgerTrade, "day">[]): string[] { return [...new Set(trades.map((t) => t.day))].sort(); }
export function neighbourDays(days: readonly string[], day: string): { prev: string | null; next: string | null } {
  const i = days.indexOf(day);
  if (i < 0) { const j = days.findIndex((d) => d > day); return { prev: j > 0 ? days[j - 1] : j < 0 ? days[days.length - 1] ?? null : null, next: j >= 0 ? days[j] : null }; }
  return { prev: i > 0 ? days[i - 1] : null, next: i < days.length - 1 ? days[i + 1] : null };
}

/** Gültige Ledger-Kennung in URLs (wie im Backend geprüft). */
export const GEN_SLUG_RE = /^[A-Z][A-Z0-9_]{1,23}__[A-Za-z0-9][A-Za-z0-9-]{0,23}$/;
