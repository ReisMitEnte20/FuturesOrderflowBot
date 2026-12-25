// 4RxV-Panel des GENESIS-Trade-Replays (Studie 25): reine Rechenfunktionen ohne React/Canvas.
// Kausal: zum Cursor T gibt es nur Kerzen mit Beginn t0 ≤ T; eine Kerze gilt erst als abgeschlossen, wenn ihr brechender Trade
// (t1) ≤ T liegt. Die laufende Kerze wird aus den Tape-Trades ≤ T auf dem 4-Tick-Raster nachgebaut (rangexv.py R1/R6/R7) –
// aus vollen Ticks exakt, aus Buckets nur, wenn der Bucket bis T sicher vollständig ist (dann ohne Min/Max-Delta, „ungefähr“).
// Zeit wie im Tape: ein Trade ist bei T bekannt, wenn seine Zeit in ganzen ms ≤ T ist. Forschung, nur lesen, keine Orders.
import { bucketStepMs, etClock, MIN_MS, type GtSetup, type GtTrade, type RangeBar, type Tape } from "./genesisTrades.ts";

export const RX_GRID = 4;           // study25.SCALE: 1-Punkt-Raster = 4 Ticks, R = 16 Ticks
export const ABS_TOL = 4;           // study25.ABS_TOL: Absorptionszelle in [unten − 4, oben + 4]
export const STAT_PRE = 3;          // Kerzenstatistik ab R − 3 …
export const STAT_POST = 4;         // … bis G + 4

/** Rasterpreis (rangexv R1: floor(p / G) · G, auch für negative Werte korrekt). */
export const gridOf = (p: number, g: number = RX_GRID) => Math.floor(p / g) * g;

/** Schluss der Kerze bis T bekannt (brechender Trade ≤ T)? Die Sessionende-Kerze (t1 = null) schließt nie. */
export const closedAt = (bar: RangeBar, T: number) => bar.closed && bar.t1Ms != null && bar.t1Ms <= T;

/** Anzahl der Kerzen mit Beginn t0 ≤ T (die Kerzen sind nach t0 sortiert). */
export function startedCount(bars: readonly RangeBar[], T: number): number {
  let lo = 0, hi = bars.length;
  while (lo < hi) { const m = (lo + hi) >> 1; if (bars[m].t0Ms <= T) lo = m + 1; else hi = m; }
  return lo;
}

function upper(arr: ArrayLike<number>, x: number): number {
  let lo = 0, hi = arr.length;
  while (lo < hi) { const m = (lo + hi) >> 1; if (arr[m] <= x) lo = m + 1; else hi = m; }
  return lo;
}

/**
 * Ist Bucket i bis rel (ms ab tape.startMs) sicher vollständig? Ja, wenn sein Zeitraster vorbei ist (explizites stepMs: Fenster
 * [⌊t/step⌋·step, +step); ohne: vorsichtig erster Trade + Obergrenze) oder wenn danach schon ein anderer Trade bekannt ist –
 * Buckets sind zusammenhängende Läufe ohne volle Ticks dazwischen, ein späterer Trade folgt also allen Trades des Buckets.
 */
export function bucketDoneAt(tape: Tape, i: number, rel: number): boolean {
  const bt = tape.buckets.t, step = bucketStepMs(tape), explicit = (tape.buckets.stepMs ?? 0) > 0;
  const lastMs = explicit ? (Math.floor(bt[i] / step) + 1) * step - 1 : bt[i] + step;
  if (lastMs <= rel) return true;
  if (i + 1 < bt.length && bt[i + 1] <= rel) return true;
  const tk = tape.ticks.t, j = upper(tk, bt[i]);          // erster voller Tick strikt nach dem Bucket-Beginn
  return j < tk.length && tk[j] <= rel;
}

/** Kerze zum Stand T (Preise in Ticks; o/h/l/c auf dem 4-Tick-Raster wie im Chart). */
export type BarState = {
  k: number;                    // Index in trade.rangeBars
  b: number;                    // Kerzennummer der Tagesdatei (wie setup.j/a/g)
  o: number; h: number; l: number; c: number;
  vol: number; delta: number;
  dMin: number | null; dMax: number | null;   // laufendes Kerzendelta nach jedem Trade; null = aus Buckets nicht bekannt
  rlo: number | null; rhi: number | null;     // rohe Extreme der bekannten eigenen Trades
  closed: boolean;              // Schluss bis T bekannt → Werte = Export
  exact: boolean;               // laufende Kerze vollständig aus vollen Ticks nachgebaut (abgeschlossene: immer true)
  future: boolean;              // nur bei „Zukunft zeigen“: liegt nach dem Cursor
  ghost?: BarState;             // nur bei „Zukunft zeigen“: Endstand der laufenden Kerze (blass dahinter)
};

const fromExport = (bar: RangeBar, k: number, future: boolean): BarState => ({
  k, b: bar.b, o: bar.o, h: bar.h, l: bar.l, c: bar.c, vol: bar.vol, delta: bar.delta, dMin: bar.dMin, dMax: bar.dMax,
  rlo: bar.rlo, rhi: bar.rhi, closed: closedAt(bar, Number.POSITIVE_INFINITY), exact: true, future,
});

/**
 * Laufende Kerze bis T aus dem Tape: Eröffnung = Export (gerasterter brechender Trade der Vorkerze, bei t0 bekannt),
 * h/l = max/min(Eröffnung, Raster der bekannten Extreme), Schluss = Raster des letzten bekannten Trades.
 */
export function partialRangeBar(bar: RangeBar, k: number, tape: Tape, T: number, grid: number = RX_GRID): BarState {
  const tk = tape.ticks, bt = tape.buckets, rel = T - tape.startMs;
  type Ev = { t: number; h: number; l: number; c: number; v: number; d: number; tick: boolean };
  const evs: Ev[] = [];
  for (let i = bar.tk[0]; i < bar.tk[1] && i < tk.t.length; i++) {
    if (tk.t[i] > rel) break;
    const p = tk.p[i];
    evs.push({ t: tk.t[i], h: p, l: p, c: p, v: tk.v[i], d: tk.s[i] * tk.v[i], tick: true });
  }
  let exact = true;
  for (let i = bar.bk[0]; i < bar.bk[1] && i < bt.t.length; i++) {
    if (bt.t[i] > rel) break;
    exact = false;                                    // Buckets: Reihenfolge/Verlauf innerhalb unbekannt
    if (!bucketDoneAt(tape, i, rel)) break;           // noch offen; ein späterer bekannter Trade hätte ihn abgeschlossen
    evs.push({ t: bt.t[i], h: bt.h[i], l: bt.l[i], c: bt.c[i], v: bt.v[i], d: bt.d[i], tick: false });
  }
  // Volle Ticks und Buckets sind getrennte Läufe in Zeitfolge; Gleichstand nur im selben ms (dann ist exact ohnehin false).
  evs.sort((a, b) => a.t - b.t || (a.tick === b.tick ? 0 : a.tick ? -1 : 1));
  let h = bar.o, l = bar.o, vol = 0, delta = 0, run = 0, dMin = Number.POSITIVE_INFINITY, dMax = Number.NEGATIVE_INFINITY;
  let rlo = Number.POSITIVE_INFINITY, rhi = Number.NEGATIVE_INFINITY;
  for (const e of evs) {
    h = Math.max(h, gridOf(e.h, grid)); l = Math.min(l, gridOf(e.l, grid));
    rlo = Math.min(rlo, e.l); rhi = Math.max(rhi, e.h);
    vol += e.v; delta += e.d;
    if (e.tick) { run += e.d; dMin = Math.min(dMin, run); dMax = Math.max(dMax, run); }
  }
  exact = exact && evs.length > 0;
  return {
    k, b: bar.b, o: bar.o, h, l, c: evs.length ? gridOf(evs[evs.length - 1].c, grid) : bar.o, vol, delta,
    dMin: exact ? dMin : null, dMax: exact ? dMax : null,
    rlo: evs.length ? rlo : null, rhi: evs.length ? rhi : null, closed: false, exact, future: false,
  };
}

export type BarsAt = {
  bars: BarState[];             // begonnene Kerzen (bei „Zukunft zeigen“ zusätzlich alle späteren, future = true)
  cur: number;                  // Index der letzten begonnenen Kerze (−1 = noch keine)
  total: number;                // exportierte Kerzen
  afterLast: boolean;           // letzte exportierte Kerze bis T abgeschlossen (Ende des Exportfensters)
};

/** Kerzenstand zum Cursor T (kausal). reveal = „Zukunft zeigen“: spätere Kerzen und Endstand der laufenden blass dazu. */
export function rangeBarsAt(trade: GtTrade, T: number, reveal = false): BarsAt {
  const rb = trade.rangeBars ?? [];
  const n = startedCount(rb, T);
  const bars: BarState[] = [];
  for (let k = 0; k < n; k++) {
    const bar = rb[k];
    if (closedAt(bar, T) || k < n - 1) bars.push(fromExport(bar, k, false));
    else {
      const pb = partialRangeBar(bar, k, trade.tape, T);
      if (reveal) pb.ghost = fromExport(bar, k, true);
      bars.push(pb);
    }
  }
  if (reveal) for (let k = n; k < rb.length; k++) bars.push(fromExport(rb[k], k, true));
  return { bars, cur: n - 1, total: rb.length, afterLast: n > 0 && n === rb.length && closedAt(rb[n - 1], T) };
}

/**
 * Zeit → Kerzenplatz: k − 0,45 … k + 0,45 nach Zeitanteil in der Kerze. Abgeschlossene Kerze: Anteil an [t0, t1]; laufende: an
 * [t0, T] (rechter Rand = jetzt, keine Kenntnis der späteren Kerzendauer). Vor der ersten Kerze −0,5.
 */
export function slotAt(rb: readonly RangeBar[], ms: number, limit: number): number {
  if (!rb.length) return 0;
  const n = startedCount(rb, ms);
  if (n === 0) return -0.5;
  const k = n - 1, bar = rb[k];
  const end = bar.t1Ms != null && bar.t1Ms <= limit ? bar.t1Ms : Number.isFinite(limit) ? Math.max(limit, ms) : ms;
  const fr = end > bar.t0Ms ? Math.min(1, Math.max(0, (ms - bar.t0Ms) / (end - bar.t0Ms))) : 0;
  return k - 0.45 + 0.9 * fr;
}

/** Index der Kerze mit Nummer b in trade.rangeBars (zusammenhängend), sonst −1. */
export function barIndex(trade: GtTrade, b: number): number {
  const rb = trade.rangeBars;
  if (!rb?.length) return -1;
  const k = b - rb[0].b;
  return k >= 0 && k < rb.length && rb[k].b === b ? k : -1;
}

/** Beginn der Setup-Ansicht: Kerze R − 3 (bzw. erste exportierte), ohne 4RxV-Daten null. */
export function setupStartMs(trade: GtTrade): number | null {
  const rb = trade.rangeBars, su = trade.setup;
  if (!rb?.length || !su) return null;
  const k = Math.max(0, Math.min(rb.length - 1, su.j - STAT_PRE - rb[0].b));
  return rb[k].t0Ms;
}

/**
 * Start-Cursor und „Trade“-Ausschnitt des Replays: Studien ohne 4RxV-Kerzen wie bisher (1 min vor der Entscheidung, Fenster bis
 * Ausstieg + 3 min, 6 min … 2 h); Studie 25 ab Setup-Beginn (Kerze R − 3), Fenster ab 2 min davor bis Ausstieg + 3 min
 * (höchstens 3 h – dann ab Setup-Beginn, damit die Abfolge R → A → G sichtbar bleibt).
 */
export function replayStart(trade: GtTrade): { cursor: number; span: number; end: number } {
  const ex = trade.execution, s25 = setupStartMs(trade);
  if (s25 == null) {
    const span = Math.min(120 * MIN_MS, Math.max(6 * MIN_MS, ex.exitTs - ex.decisionTs + 8 * MIN_MS));
    return { cursor: ex.decisionTs - 60_000, span, end: ex.exitTs + 3 * MIN_MS };
  }
  const a = Math.min(s25, ex.decisionTs - 60_000) - 2 * MIN_MS, b = ex.exitTs + 3 * MIN_MS;
  const span = Math.min(180 * MIN_MS, Math.max(6 * MIN_MS, b - a));
  return { cursor: s25, span, end: b - a <= span ? b : a + span };
}

export type SetupTag = "R" | "A" | "G" | "R+A" | "";

export function setupTag(su: GtSetup, b: number): SetupTag {
  if (b === su.j && b === su.a) return "R+A";
  return b === su.j ? "R" : b === su.a ? "A" : b === su.g ? "G" : "";
}

/** HA-Zelle der Trade-Seite: Absorptionskerze = genau die Zelle der Engine, sonst größte in Zone ± ABS_TOL, sonst größte. */
export function haPick(bar: RangeBar, side: number, su: GtSetup): { px: number; vol: number; more: number } | null {
  const cells = bar.haCells.filter((c) => c[2] === side);
  if (!cells.length) return null;
  if (bar.b === su.a && cells.some((c) => c[0] === su.cell[0])) return { px: su.cell[0], vol: su.cell[1], more: cells.length - 1 };
  const inz = cells.filter((c) => c[0] >= su.zone.lo - ABS_TOL && c[0] <= su.zone.hi + ABS_TOL);
  const pool = inz.length ? inz : cells;
  let best = pool[0];
  for (const c of pool) if (c[1] > best[1]) best = c;   // erstes Maximum (wie Pythons max)
  return { px: best[0], vol: best[1], more: cells.length - 1 };
}

export const STAT_ROWS = ["Zeit (Schluss)", "Delta", "Min-Delta", "Max-Delta", "Volumen", "Q80 |Δ|", "HA-Zelle (Volumen)", "HA-Zelle (Preis)"] as const;

export type StatCol = {
  k: number; b: number; label: string; tag: SetupTag;
  known: boolean;                       // Kerze bis T abgeschlossen (oder „Zukunft zeigen“) → Werte sichtbar
  future: boolean;                      // nur bei „Zukunft zeigen“: Schluss liegt nach dem Cursor (blass anzeigen)
  closeMs: number | null; delta: number | null; dMin: number | null; dMax: number | null; vol: number | null; qd: number | null;
  ha: { px: number; vol: number; more: number } | null;
  aggr: boolean;                        // |Δ| ≥ Q80 in Trade-Richtung (Bedingung der Aggressionskerze)
};

/** Kerzenstatistik der Setup-Kerzen R − 3 … G + 4 wie die ATAS-Cluster-Statistik; jeder Wert erst ab Kerzenschluss. */
export function setupStats(trade: GtTrade, T: number, reveal = false): StatCol[] {
  const rb = trade.rangeBars, su = trade.setup;
  if (!rb?.length || !su) return [];
  const base = rb[0].b, side = trade.side;
  const k0 = Math.max(0, su.j - STAT_PRE - base), k1 = Math.min(rb.length - 1, su.g + STAT_POST - base);
  const out: StatCol[] = [];
  for (let k = k0; k <= k1; k++) {
    const bar = rb[k], b = bar.b, tag = setupTag(su, b);
    const known = reveal ? bar.closed : closedAt(bar, T);
    const label = tag || (b < su.j ? `R${b - su.j}` : b > su.g ? `G+${b - su.g}` : `R+${b - su.j}`);
    out.push({
      k, b, label, tag: known ? tag : "", known, future: known && !closedAt(bar, T),
      closeMs: known ? bar.t1Ms : null, delta: known ? bar.delta : null, dMin: known ? bar.dMin : null, dMax: known ? bar.dMax : null,
      vol: known ? bar.vol : null, qd: known ? bar.qd : null, ha: known ? haPick(bar, side, su) : null,
      aggr: known && bar.qd != null && side * bar.delta >= bar.qd,
    });
  }
  return out;
}

/** Vorzeichen immer sichtbar (Minus als „−“), 0 ohne Vorzeichen. */
export const signed = (n: number) => `${n > 0 ? "+" : n < 0 ? "−" : ""}${Math.abs(n).toLocaleString("de-DE")}`;

/** Text einer Statistik-Zelle (Zeile r) – „·“ solange die Kerze nicht abgeschlossen ist. */
export function statText(col: StatCol, r: number, tickSize: number): string {
  if (!col.known) return "·";
  const px = (t: number) => (t * tickSize).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  switch (r) {
    case 0: return col.closeMs == null ? "–" : etClock(col.closeMs);
    case 1: return col.delta == null ? "–" : signed(col.delta);
    case 2: return col.dMin == null ? "–" : signed(col.dMin);
    case 3: return col.dMax == null ? "–" : signed(col.dMax);
    case 4: return col.vol == null ? "–" : col.vol.toLocaleString("de-DE");
    case 5: return col.qd == null ? "–" : Math.round(col.qd).toLocaleString("de-DE");
    case 6: return col.ha == null ? "–" : `${col.ha.vol.toLocaleString("de-DE")}${col.ha.more > 0 ? ` (+${col.ha.more})` : ""}`;
    case 7: return col.ha == null ? "–" : px(col.ha.px);
    default: return "";
  }
}

/** Sichtbares Kerzenfenster: die letzten (Plätze − rechter Rand) Kerzen bis zur laufenden, rechts Platz für die nächsten. */
export function visibleWindow(cur: number, slots: number, rightPad = 8): { first: number; slots: number } {
  const keep = Math.max(1, slots - rightPad);
  return { first: Math.max(0, cur - keep + 1), slots };
}

/**
 * Preisbereich des Panels: sichtbare Kerzen, Zone (sobald gültig), Fill/Stop/Ziel bei offener Position, mit Rand ≥ 8 Ticks.
 * Nur bis T bekannte Preise; ohne Kerzen und gültige Zone null (dann zeigt das Panel keine Preisachse statt späterer Preise).
 */
export function rxPriceRange(trade: GtTrade, vis: readonly BarState[], T: number, reveal: boolean): [number, number] | null {
  let lo = Number.POSITIVE_INFINITY, hi = Number.NEGATIVE_INFINITY;
  const take = (a: number, b: number) => { if (a < lo) lo = a; if (b > hi) hi = b; };
  for (const b of vis) if (!b.future || reveal) take(b.l, b.h);
  const su = trade.setup, ex = trade.execution, limit = reveal ? Number.POSITIVE_INFINITY : T;
  if (su && (su.zone.fromMs == null || su.zone.fromMs <= limit)) take(su.zone.lo, su.zone.hi);
  if (!Number.isFinite(lo)) return null;
  if (ex.fillTs <= limit && limit < ex.exitTs + 5 * 60_000) {
    take(ex.fillPx, ex.fillPx);
    for (const [t, px] of ex.stopPath) if (t <= Math.min(limit, ex.exitTs)) take(px, px);
    if (ex.target != null) take(ex.target, ex.target);
  }
  const pad = Math.max(8, (hi - lo) * 0.11);
  return [lo - pad, hi + pad];
}

export type HeldRange = { key: string; r: [number, number]; t: number };

/**
 * Preisbereich mit Hysterese (kein Springen bei jeder neuen Kerze): der vorige Bereich bleibt, solange er den neuen enthält und
 * höchstens 1,6× so groß ist – nur bei gleichem Schlüssel und nicht rückwärts laufendem Cursor. Rückwärts wird neu gerechnet,
 * sonst verriete die Achse Preise, die erst nach dem Cursor kommen.
 */
export function holdRange(prev: HeldRange | null, key: string, target: [number, number] | null, T: number): [number, number] | null {
  if (!target) return null;
  if (!prev || prev.key !== key || T < prev.t) return target;
  const [a, b] = prev.r, [ta, tb] = target;
  return ta >= a && tb <= b && b - a <= 1.6 * (tb - ta) ? prev.r : target;
}

/** Tooltip-Zeilen einer Kerze (nur die im BarState bekannten Werte; Q80/HA/Swings erst ab Kerzenschluss). */
export function barInfoLines(trade: GtTrade, st: BarState): string[] {
  const bar = trade.rangeBars?.[st.k];
  if (!bar) return [];
  const ts = trade.tickSize, px = (t: number) => (t * ts).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const su = trade.setup, tag = su ? setupTag(su, st.b) : "";
  const state = st.future ? "nach dem Cursor" : st.closed ? `Schluss ${bar.t1Ms != null ? etClock(bar.t1Ms, true) : "–"}` : st.exact ? "läuft (volle Ticks)" : "läuft (≈ aus Buckets)";
  const out = [`4RxV-Kerze ${st.b}${tag ? ` · ${tag}` : ""} · ab ${etClock(bar.t0Ms, true)} · ${state}`];
  out.push(`O ${px(st.o)}  H ${px(st.h)}  L ${px(st.l)}  C ${px(st.c)}`);
  out.push(`Δ ${signed(st.delta)}  Min ${st.dMin == null ? "–" : signed(st.dMin)}  Max ${st.dMax == null ? "–" : signed(st.dMax)}  Vol ${st.vol.toLocaleString("de-DE")}`);
  if (st.closed || st.future) {
    out.push(`Q80 |Δ| ${bar.qd == null ? "–" : Math.round(bar.qd)}  HA-Schwelle ${bar.thr == null ? "–" : Math.round(Math.max(bar.thr, 100))}`);
    const cells = bar.haCells.map(([p, v, s]) => `${s > 0 ? "Bid" : "Ask"} ${v} @ ${px(p)}`);
    if (cells.length) out.push(`HA: ${cells.join(" · ")}`);
    if (bar.sh != null || bar.sl != null) out.push(`Swing-Hoch ${bar.sh == null ? "–" : px(bar.sh)}  Swing-Tief ${bar.sl == null ? "–" : px(bar.sl)}`);
  }
  return out;
}
