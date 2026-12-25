// Kommandozentrale – Performance-Kennzahlen aus Trades (rein, Node-getestet).
// Maßgeblich ist NetPnL nach Gebühren. Trades ohne Netto-Ergebnis werden gezählt, aber nicht in PnL-Kennzahlen gemischt.
// Quellen (atas-sim / shadow / backtest) werden NIE zusammengerechnet – die Aufrufer übergeben je Strategie/Quelle eigene Listen.
import type { TradeRow } from "../ccApi.ts";

export const TICK = 0.25;
const ET = "America/New_York";

/** Netto eines Trades: net, sonst gross − fees, sonst null. */
export function tradeNet(t: TradeRow): number | null {
  if (t.net != null && Number.isFinite(t.net)) return t.net;
  if (t.gross != null && Number.isFinite(t.gross)) return t.gross - (t.fees ?? 0);
  return null;
}

/** Slippage in Ticks gegenüber erwartetem Fill (positiv = zu Ungunsten). null wenn nicht messbar. */
export function slippageTicks(t: TradeRow): number | null {
  if (t.entry == null || t.expectedFill == null) return null;
  const raw = t.side === "Long" ? t.entry - t.expectedFill : t.expectedFill - t.entry;
  return Math.round((raw / TICK) * 100) / 100;
}

export function sessionGroup(s: string | null | undefined): "London" | "New York" | "Andere" {
  const v = (s ?? "").toLowerCase();
  if (v.includes("lon")) return "London";
  if (v.includes("ny") || v.includes("new york") || v.includes("newyork")) return "New York";
  return "Andere";
}

function tradeTimeMs(t: TradeRow): number | null {
  const s = t.exitUtc ?? t.entryUtc ?? t.signalUtc;
  if (s) { const ms = Date.parse(s); if (Number.isFinite(ms)) return ms; }
  const d = Date.parse(`${t.day}T21:00:00Z`);
  return Number.isFinite(d) ? d : null;
}

/** Sortiert chronologisch (Ausstieg, sonst Einstieg, sonst Tag). */
export function sortTrades(trades: readonly TradeRow[]): TradeRow[] {
  return [...trades].sort((a, b) => (tradeTimeMs(a) ?? 0) - (tradeTimeMs(b) ?? 0) || a.id.localeCompare(b.id));
}

export interface SideStats { trades: number; net: number; winRate: number | null }
export interface Metrics {
  trades: number;
  withPnl: number;
  activeDays: number;
  tradesPerWeek: number | null;
  wins: number;
  losses: number;
  scratches: number;
  winRate: number | null;
  profitFactor: number | null;
  expectancy: number | null;
  avgWin: number | null;
  avgLoss: number | null;
  avgR: number | null;
  net: number;
  grossProfit: number;
  grossLoss: number;
  fees: number;
  maxDrawdown: number;
  longestLossStreak: number;
  best: number | null;
  worst: number | null;
  long: SideStats;
  short: SideStats;
  london: SideStats;
  newYork: SideStats;
  slippage: { measured: number; avgTicks: number | null; totalTicks: number };
  timeInMarket: { measured: number; totalMin: number; avgMin: number | null };
  firstDay: string | null;
  lastDay: string | null;
}

function sideStats(list: TradeRow[]): SideStats {
  const nets = list.map(tradeNet).filter((x): x is number => x != null);
  const wins = nets.filter((x) => x > 0).length;
  return { trades: list.length, net: round2(nets.reduce((s, x) => s + x, 0)), winRate: nets.length ? wins / nets.length : null };
}

function round2(x: number) { return Math.round(x * 100) / 100; }

export function computeMetrics(input: readonly TradeRow[]): Metrics {
  const trades = sortTrades(input);
  const nets = trades.map(tradeNet);
  const valid = nets.filter((x): x is number => x != null);
  const winsArr = valid.filter((x) => x > 0), lossArr = valid.filter((x) => x < 0);
  const grossProfit = winsArr.reduce((s, x) => s + x, 0), grossLoss = lossArr.reduce((s, x) => s + x, 0);
  const net = grossProfit + grossLoss;

  // Drawdown & Verlustserie in zeitlicher Reihenfolge
  let eq = 0, peak = 0, dd = 0, streak = 0, maxStreak = 0;
  for (const x of nets) {
    if (x == null) continue;
    eq += x;
    if (eq > peak) peak = eq;
    dd = Math.max(dd, peak - eq);
    if (x < 0) { streak++; maxStreak = Math.max(maxStreak, streak); } else if (x > 0) streak = 0;
  }

  const days = [...new Set(trades.map((t) => t.day))].sort();
  let tradesPerWeek: number | null = null;
  if (days.length) {
    const span = (Date.parse(days[days.length - 1]) - Date.parse(days[0])) / 86400000 + 1;
    const weeks = Math.max(1, span / 7);
    tradesPerWeek = Math.round((trades.length / weeks) * 100) / 100;
  }

  const rs = trades.map((t) => t.r).filter((x): x is number => x != null && Number.isFinite(x));
  const slips = trades.map(slippageTicks).filter((x): x is number => x != null);
  const durs = trades
    .map((t) => (t.entryUtc && t.exitUtc ? (Date.parse(t.exitUtc) - Date.parse(t.entryUtc)) / 60000 : null))
    .filter((x): x is number => x != null && Number.isFinite(x) && x >= 0);

  return {
    trades: trades.length,
    withPnl: valid.length,
    activeDays: days.length,
    tradesPerWeek,
    wins: winsArr.length,
    losses: lossArr.length,
    scratches: valid.length - winsArr.length - lossArr.length,
    winRate: valid.length ? winsArr.length / valid.length : null,
    profitFactor: grossLoss < 0 ? round2(grossProfit / -grossLoss) : grossProfit > 0 ? Infinity : null,
    expectancy: valid.length ? round2(net / valid.length) : null,
    avgWin: winsArr.length ? round2(grossProfit / winsArr.length) : null,
    avgLoss: lossArr.length ? round2(grossLoss / lossArr.length) : null,
    avgR: rs.length ? Math.round((rs.reduce((s, x) => s + x, 0) / rs.length) * 1000) / 1000 : null,
    net: round2(net),
    grossProfit: round2(grossProfit),
    grossLoss: round2(grossLoss),
    fees: round2(trades.reduce((s, t) => s + (t.fees ?? 0), 0)),
    maxDrawdown: round2(dd),
    longestLossStreak: maxStreak,
    best: valid.length ? Math.max(...valid) : null,
    worst: valid.length ? Math.min(...valid) : null,
    long: sideStats(trades.filter((t) => t.side === "Long")),
    short: sideStats(trades.filter((t) => t.side === "Short")),
    london: sideStats(trades.filter((t) => sessionGroup(t.session) === "London")),
    newYork: sideStats(trades.filter((t) => sessionGroup(t.session) === "New York")),
    slippage: { measured: slips.length, avgTicks: slips.length ? round2(slips.reduce((s, x) => s + x, 0) / slips.length) : null, totalTicks: round2(slips.reduce((s, x) => s + x, 0)) },
    timeInMarket: { measured: durs.length, totalMin: round2(durs.reduce((s, x) => s + x, 0)), avgMin: durs.length ? round2(durs.reduce((s, x) => s + x, 0) / durs.length) : null },
    firstDay: days[0] ?? null,
    lastDay: days[days.length - 1] ?? null,
  };
}

/** Equity-Kurve (kumuliertes Netto) mit Drawdown je Trade, chronologisch. */
export function equityCurve(input: readonly TradeRow[]): { id: string; day: string; ms: number | null; equity: number; drawdown: number }[] {
  let eq = 0, peak = 0;
  const out: { id: string; day: string; ms: number | null; equity: number; drawdown: number }[] = [];
  for (const t of sortTrades(input)) {
    const n = tradeNet(t);
    if (n == null) continue;
    eq = round2(eq + n);
    peak = Math.max(peak, eq);
    out.push({ id: t.id, day: t.day, ms: tradeTimeMs(t), equity: eq, drawdown: round2(eq - peak) });
  }
  return out;
}

/** Netto je Handelstag. */
export function dailyPnl(input: readonly TradeRow[]): Map<string, { net: number; trades: number }> {
  const m = new Map<string, { net: number; trades: number }>();
  for (const t of input) {
    const cur = m.get(t.day) ?? { net: 0, trades: 0 };
    cur.trades++;
    const n = tradeNet(t);
    if (n != null) cur.net = round2(cur.net + n);
    m.set(t.day, cur);
  }
  return m;
}

const wdFmt = new Intl.DateTimeFormat("en-US", { timeZone: ET, weekday: "short", hour: "2-digit", hourCycle: "h23" });
/** Wochentag (0 = Mo … 6 = So) und Stunde in New-York-Zeit. */
export function etWeekdayHour(ms: number): { wd: number; hour: number } {
  const parts = wdFmt.formatToParts(new Date(ms));
  const wdName = parts.find((p) => p.type === "weekday")?.value ?? "Mon";
  const hour = Number(parts.find((p) => p.type === "hour")?.value ?? "0") % 24;
  const wd = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"].indexOf(wdName);
  return { wd: wd < 0 ? 0 : wd, hour };
}

/** Heatmap Wochentag × Stunde (ET) über die Einstiegszeit: Netto und Anzahl. */
export function heatmapWeekdayHour(input: readonly TradeRow[]): { net: number[][]; count: number[][]; unplaced: number } {
  const net = Array.from({ length: 7 }, () => new Array(24).fill(0));
  const count = Array.from({ length: 7 }, () => new Array(24).fill(0));
  let unplaced = 0;
  for (const t of input) {
    const s = t.entryUtc ?? t.signalUtc;
    const ms = s ? Date.parse(s) : NaN;
    if (!Number.isFinite(ms)) { unplaced++; continue; }
    const { wd, hour } = etWeekdayHour(ms);
    count[wd][hour]++;
    net[wd][hour] = round2(net[wd][hour] + (tradeNet(t) ?? 0));
  }
  return { net, count, unplaced };
}

/** R-Verteilung in Klassen der Breite width (Untergrenze inklusiv). */
export function rDistribution(input: readonly TradeRow[], width = 0.5): { from: number; to: number; count: number }[] {
  const rs = input.map((t) => t.r).filter((x): x is number => x != null && Number.isFinite(x));
  if (!rs.length) return [];
  const lo = Math.floor(Math.min(...rs) / width) * width, hi = Math.floor(Math.max(...rs) / width) * width;
  const bins: { from: number; to: number; count: number }[] = [];
  for (let f = lo; f <= hi + 1e-9; f += width) bins.push({ from: round2(f), to: round2(f + width), count: 0 });
  for (const r of rs) {
    const i = Math.min(bins.length - 1, Math.floor((r - lo) / width + 1e-9));
    bins[i].count++;
  }
  return bins;
}

export type Period = "today" | "yesterday" | "7d" | "30d" | "month" | "all" | "range";
export const PERIODS: { id: Period; label: string }[] = [
  { id: "today", label: "Heute" },
  { id: "yesterday", label: "Gestern" },
  { id: "7d", label: "7 T" },
  { id: "30d", label: "30 T" },
  { id: "month", label: "Monat" },
  { id: "all", label: "Gesamt" },
  { id: "range", label: "Zeitraum" },
];

function addDays(day: string, n: number): string {
  const d = new Date(`${day}T12:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
}
/** Vorheriger Handelstag (Mo–Fr). */
export function previousWeekday(day: string): string {
  let d = addDays(day, -1);
  while ([0, 6].includes(new Date(`${d}T12:00:00Z`).getUTCDay())) d = addDays(d, -1);
  return d;
}

/** Tagesgrenzen [from, to] (inklusiv) für einen Zeitraum relativ zum Handelstag „today“. */
export function periodBounds(p: Period, today: string, range?: { from?: string; to?: string }): { from: string | null; to: string | null } {
  switch (p) {
    case "today": return { from: today, to: today };
    case "yesterday": { const y = previousWeekday(today); return { from: y, to: y }; }
    case "7d": return { from: addDays(today, -6), to: today };
    case "30d": return { from: addDays(today, -29), to: today };
    case "month": return { from: `${today.slice(0, 7)}-01`, to: today };
    case "range": return { from: range?.from || null, to: range?.to || null };
    default: return { from: null, to: null };
  }
}

export function filterDays<T extends { day: string }>(rows: readonly T[], b: { from: string | null; to: string | null }): T[] {
  return rows.filter((r) => (!b.from || r.day >= b.from) && (!b.to || r.day <= b.to));
}

/** Gemeinsame Tage mehrerer Quellen (Schnittmenge der beobachteten Tage). */
export function commonDays(dayLists: readonly (readonly string[])[]): Set<string> {
  if (!dayLists.length) return new Set();
  let acc = new Set(dayLists[0]);
  for (const l of dayLists.slice(1)) { const s = new Set(l); acc = new Set([...acc].filter((d) => s.has(d))); }
  return acc;
}

/** Handelstag (ET-Kalenderdatum; ab 18:00 ET zählt der Folgetag, Wochenende → Montag) für ms. */
export function tradingDayEt(ms: number): string {
  const f = new Intl.DateTimeFormat("en-CA", { timeZone: ET, year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", hourCycle: "h23" });
  const parts = f.formatToParts(new Date(ms));
  const get = (t: string) => parts.find((p) => p.type === t)?.value ?? "";
  let day = `${get("year")}-${get("month")}-${get("day")}`;
  if (Number(get("hour")) >= 18) day = addDays(day, 1);
  while ([0, 6].includes(new Date(`${day}T12:00:00Z`).getUTCDay())) day = addDays(day, 1);
  return day;
}
