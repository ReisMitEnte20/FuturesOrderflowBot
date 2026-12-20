// PROJECT ALPHA III – reine Hilfsfunktionen (ohne React, mit node --test prüfbar): acht Bereiche des Research Terminals,
// Equity/Drawdown/Monatskalender aus Tagesergebnissen, Zeiträume des Vorwärtsvergleichs, Replay-Start vor dem Signal.
import type { AlphaView } from "./alphaFormat.ts";
import { CAT } from "./alphaFormat.ts";

export interface AlphaArea { key: string; label: string; hint: string; views: AlphaView[] }

/** Acht Bereiche; jede bisherige Ansicht bleibt über ?view= erreichbar (Unteransicht ihres Bereichs). */
export const AREAS: AlphaArea[] = [
  { key: "command", label: "Command Center", hint: "Was läuft, heute, Abstand, Zahlungen", views: ["command"] },
  { key: "alpha4", label: "ALPHA IV Lab", hint: "Neue Forschung, Geld, Literatur", views: ["a4command", "a4board", "a4money", "a4papers", "a4graveyard"] },
  { key: "compare", label: "Strategievergleich", hint: "P0 gegen P1, P0–P5", views: ["p0p1", "compare"] },
  { key: "evaluation", label: "Evaluation", hint: "Lucid-Größen, Bestehen", views: ["evaluation"] },
  { key: "money", label: "Funded & Auszahlungen", hint: "Was tatsächlich ankommt", views: ["money", "funded"] },
  { key: "forward", label: "Forward Test", hint: "P0 | P1 virtuell, getrennt", views: ["shadow", "forward"] },
  { key: "trades", label: "Trade Explorer", hint: "jeder Trade, Replay", views: ["explorer", "trades"] },
  { key: "lab", label: "Research Lab", hint: "Kreuzprüfung, Robustheit, Studien", views: ["lab3", "overview", "research", "papers", "strategies", "optimizer", "leaderboard", "robustness"] },
  { key: "data", label: "Datenqualität", hint: "Ticks, Sessions, Lücken", views: ["data3", "data"] },
];

export const SUBVIEW_LABEL: Partial<Record<AlphaView, string>> = {
  command: "Übersicht", p0p1: "P0 gegen P1", compare: "P0–P5 & Konten", evaluation: "Evaluation", money: "Geld (ALPHA3)", funded: "Funded Monte Carlo",
  shadow: "P0 | P1 Shadow", forward: "Datenordner", explorer: "P0/P1 Trades", trades: "Versuchs-Trades", lab3: "ALPHA III Prüfungen", overview: "Status",
  research: "Studien", papers: "Paper Library", strategies: "Strategien", optimizer: "Optimizer", leaderboard: "Leaderboard", robustness: "Robustheit ALPHA-002",
  data3: "Tickdaten", data: "Sessions",
  a4command: "Übersicht", a4board: "Leaderboard", a4money: "Geld", a4papers: "Paper Library", a4graveyard: "Graveyard",
};

export function areaOf(view: AlphaView): AlphaArea {
  return AREAS.find((a) => a.views.includes(view)) ?? AREAS[0];
}

/** Feste Entitätsfarben (validierte Palette): P0 Cyan, P1 Rosa – wie „beidseitig“/„Short“. */
export const STRAT_COLOR: Record<string, string> = { P0: CAT[0], P1: CAT[3] };

export interface DayRow { day: string; [k: string]: number | string }

/** Kumulierte Equity und Drawdown (vom bisherigen Hoch) einer Spalte der Tagesergebnisse. */
export function equityCurve(rows: DayRow[], col: string, qty = 1): { day: string; equity: number; dd: number }[] {
  let eq = 0, peak = 0;
  return rows.map((r) => {
    eq += Number(r[col] ?? 0) * qty;
    peak = Math.max(peak, eq);
    return { day: r.day, equity: Math.round(eq * 100) / 100, dd: Math.round((eq - peak) * 100) / 100 };
  });
}

/** Monatssummen je Spalte („2026-07“ → Summe). */
export function monthly(rows: DayRow[], col: string, qty = 1): { month: string; net: number; days: number }[] {
  const m = new Map<string, { net: number; days: number }>();
  for (const r of rows) {
    const k = r.day.slice(0, 7); const v = Number(r[col] ?? 0) * qty;
    const e = m.get(k) ?? { net: 0, days: 0 };
    e.net += v; if (v !== 0) e.days += 1; m.set(k, e);
  }
  return [...m.entries()].sort(([a], [b]) => a.localeCompare(b)).map(([month, e]) => ({ month, net: Math.round(e.net * 100) / 100, days: e.days }));
}

export type Period = "today" | "week" | "month" | "freeze" | "all";
export const PERIODS: { value: Period; label: string }[] = [
  { value: "today", label: "Heute" }, { value: "week", label: "Woche" }, { value: "month", label: "Monat" }, { value: "freeze", label: "Seit Freeze" }, { value: "all", label: "Alles (vorwärts)" },
];

/** Vorwärtstage eines Zeitraums. „Seit Freeze“ und „Alles“ sind im Shadow identisch (es gibt keine Vorwärtsdaten vor dem Freeze). */
export function inPeriod(day: string, period: Period, today: string, freezeDay: string): boolean {
  if (day < freezeDay) return false;
  if (period === "today") return day === today;
  if (period === "month") return day.slice(0, 7) === today.slice(0, 7);
  if (period === "week") {
    const t = new Date(`${today}T00:00:00Z`); const dow = (t.getUTCDay() + 6) % 7;
    const mon = new Date(t.getTime() - dow * 86400000).toISOString().slice(0, 10);
    return day >= mon && day <= today;
  }
  return true;
}

/** Replay-Start: alle Kerzen VOR der Signalkerze (Signal = Schluss der Kerze vor dem Einstieg) – das Signal ist noch nicht sichtbar. */
export function replayStartIndex(bars: { t: string }[], entryUtc: string | null): number {
  if (!entryUtc || bars.length === 0) return Math.min(30, bars.length);
  const e = Date.parse(entryUtc);
  const signalBarOpen = e - 60_000;
  const idx = bars.findIndex((b) => Date.parse(b.t) >= signalBarOpen);
  return idx < 0 ? bars.length : Math.max(1, idx);
}

/** Was zum Zeitpunkt „cursor Kerzen sichtbar“ bekannt ist: Linien erst ab ihrem Zeitpunkt (keine Zukunftsinformation). */
export function visibleMarks(bars: { t: string }[], cursor: number, tr: { entryUtc: string | null; exitUtc: string | null }) {
  const last = cursor > 0 ? Date.parse(bars[Math.min(cursor, bars.length) - 1].t) + 60_000 : -Infinity;   // Schlusszeit der letzten sichtbaren Kerze
  const entry = tr.entryUtc ? Date.parse(tr.entryUtc) : Infinity;
  const exit = tr.exitUtc ? Date.parse(tr.exitUtc) : Infinity;
  return { signal: last >= entry, entry: last > entry, exit: last >= exit + 60_000 };
}

/** 5m-Kerzen aus 1m (nur aus sichtbaren Kerzen). */
export function to5m<T extends { t: string; o: number; h: number; l: number; c: number; v: number; delta: number }>(bars: T[]) {
  const out: { t: string; o: number; h: number; l: number; c: number; v: number; delta: number }[] = [];
  for (const b of bars) {
    const d = new Date(b.t); const k = new Date(Math.floor(d.getTime() / 300_000) * 300_000).toISOString().replace(".000Z", "Z");
    const x = out[out.length - 1];
    if (x && x.t === k) { x.h = Math.max(x.h, b.h); x.l = Math.min(x.l, b.l); x.c = b.c; x.v += b.v; x.delta += b.delta; }
    else out.push({ t: k, o: b.o, h: b.h, l: b.l, c: b.c, v: b.v, delta: b.delta });
  }
  return out;
}
