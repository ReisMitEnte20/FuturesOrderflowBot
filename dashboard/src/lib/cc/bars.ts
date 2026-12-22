// Kommandozentrale – Kerzen aus echten Ticks (rein, ohne DOM, Node-getestet).
// Zeitkerzen: 1m aus Ticks, 5m/15m aus 1m-Kerzen aggregiert. Range-Kerzen und 4RxV ausschließlich aus Ticks.
// Kein Trade geht verloren: jede Funktion verarbeitet jeden übergebenen Tick genau einmal.
import type { Bar, Tick } from "../ccApi.ts";

/** MNQ-Tickgröße in Punkten. */
export const TICK_SIZE = 0.25;

/** Kerze mit internen Zusatzfeldern (u = Menge ohne Aggressorseite, n = Anzahl Trades). */
export interface CBar extends Bar {
  u?: number;
  n?: number;
  /** Kerzenende in ms (nur Range/4RxV: Zeit des letzten Trades) */
  e?: number;
  /** 4RxV: Zustand stand beim Kerzenbeginn fest (Warm-up abgeschlossen) */
  settled?: boolean;
  /** Vor dieser Kerze lag eine Datenlücke (> 60 s ohne Trade) */
  gap?: boolean;
}

export type TimeframeId = "1m" | "5m" | "15m" | "range" | "4rxv";
export const TIMEFRAMES: { id: TimeframeId; label: string; title: string }[] = [
  { id: "1m", label: "1m", title: "1-Minuten-Kerzen aus Ticks" },
  { id: "5m", label: "5m", title: "5-Minuten-Kerzen, aus 1m-Kerzen und laufenden Ticks aggregiert" },
  { id: "15m", label: "15m", title: "15-Minuten-Kerzen, aus 1m-Kerzen und laufenden Ticks aggregiert" },
  { id: "range", label: "Range 8T", title: "Range-Kerzen (8 Ticks), nur aus den empfangenen Ticks berechnet" },
  { id: "4rxv", label: "4RxV", title: "4RxV (Näherung, nicht gegen ATAS bestätigt) – Logik aus PULSE 24 engine.js" },
];

export function tfSeconds(tf: TimeframeId): number | null {
  return tf === "1m" ? 60 : tf === "5m" ? 300 : tf === "15m" ? 900 : null;
}

/** Aggressor als Vorzeichen: B = +1, S = −1, U = 0 (unbekannt, nie raten). */
export function sideSign(a: Tick[3]): 1 | -1 | 0 {
  return a === "B" ? 1 : a === "S" ? -1 : 0;
}

/** Wendet einen Trade auf eine Kerze an (mutiert). Delta bleibt null, solange kein Trade eine Seite hatte. */
export function applyTick(bar: CBar, tick: Tick): CBar {
  const [, p, q, a] = tick;
  if (p > bar.h) bar.h = p;
  if (p < bar.l) bar.l = p;
  bar.c = p;
  bar.v += q;
  bar.n = (bar.n ?? 0) + 1;
  const s = sideSign(a);
  if (s === 0) bar.u = (bar.u ?? 0) + q;
  else bar.d = (bar.d ?? 0) + s * q;
  return bar;
}

export function newBar(tick: Tick, startSec: number): CBar {
  const p = tick[1];
  return applyTick({ t: startSec, o: p, h: p, l: p, c: p, v: 0, d: null, n: 0, u: 0 }, tick);
}

/** Startsekunde der Zeitkerze, in die ein Trade fällt. */
export function bucketStart(ms: number, tfSec: number): number {
  const s = Math.floor(ms / 1000);
  return s - (((s % tfSec) + tfSec) % tfSec);
}

/** Fasst Kerzen (aufsteigend) in größere Zeitkerzen zusammen. tfSec muss ein Vielfaches der Quellauflösung sein. */
export function aggregateBars(bars: readonly Bar[], tfSec: number): CBar[] {
  const out: CBar[] = [];
  let cur: CBar | null = null;
  for (const b of bars) {
    const t = b.t - (((b.t % tfSec) + tfSec) % tfSec);
    if (!cur || cur.t !== t) {
      cur = { t, o: b.o, h: b.h, l: b.l, c: b.c, v: b.v, d: b.d, u: (b as CBar).u ?? 0, n: (b as CBar).n ?? 0 };
      out.push(cur);
      continue;
    }
    if (b.h > cur.h) cur.h = b.h;
    if (b.l < cur.l) cur.l = b.l;
    cur.c = b.c;
    cur.v += b.v;
    cur.d = cur.d == null && b.d == null ? null : (cur.d ?? 0) + (b.d ?? 0);
    cur.u = (cur.u ?? 0) + ((b as CBar).u ?? 0);
    cur.n = (cur.n ?? 0) + ((b as CBar).n ?? 0);
  }
  return out;
}

/** Kumuliertes Delta über die Kerzen (null-Delta zählt als 0, wird aber als „unbekannt“ markiert). */
export function cumulativeDelta(bars: readonly Bar[]): { t: number; cd: number; known: boolean }[] {
  let cd = 0;
  return bars.map((b) => {
    if (b.d != null) cd += b.d;
    return { t: b.t, cd, known: b.d != null };
  });
}

/**
 * 1-Minuten-Modell: geschlossene 1m-Kerzen + laufende Kerze. Ticks schließen Kerzen beim Minutenwechsel.
 * „bar“-Ereignisse des Servers ersetzen die geschlossene Kerze gleicher Startzeit (Server ist maßgeblich).
 */
export class MinuteModel {
  closed: CBar[] = [];
  forming: CBar | null = null;
  lastTickMs: number | null = null;
  ticksSeen = 0;

  reset(closed: readonly Bar[], forming: Bar | null) {
    this.serverBars = 0;
    this.mismatches = 0;
    this.closed = closed.map((b) => ({ ...b }));
    this.forming = forming ? { ...forming } : null;
    this.ticksSeen = 0;
  }

  /** Verarbeitet Ticks in Reihenfolge. Rückgabe: Anzahl neu geschlossener Kerzen. */
  ingest(ticks: readonly Tick[]): number {
    let closedNow = 0;
    for (const tk of ticks) {
      const start = bucketStart(tk[0], 60);
      const f = this.forming;
      if (f && start < f.t) {
        // Verspäteter Trade für eine bereits geschlossene Minute: in die passende Kerze buchen, nicht verwerfen.
        const old = this.findClosed(start);
        if (old) applyTick(old, tk);
        else this.insertClosed(newBar(tk, start));
      } else if (!f || start > f.t) {
        if (f) { this.pushClosed(f); closedNow++; }
        this.forming = newBar(tk, start);
      } else {
        applyTick(f, tk);
      }
      this.lastTickMs = Math.max(this.lastTickMs ?? 0, tk[0]);
      this.ticksSeen++;
    }
    return closedNow;
  }

  /** Server meldet eine geschlossene Kerze – maßgeblich, ersetzt eigene Berechnung. */
  applyServerBar(bar: Bar) {
    this.serverBars++;
    if (this.forming && this.forming.t === bar.t) {
      if (!sameBar(this.forming, bar)) this.mismatches++;
      this.pushClosed({ ...bar });
      this.forming = null;
      return;
    }
    const i = this.indexOf(bar.t);
    if (i >= 0) {
      if (!sameBar(this.closed[i], bar)) this.mismatches++;
      this.closed[i] = { ...bar };
    } else this.insertClosed({ ...bar });
  }
  /** Prüfzähler: vom Server gemeldete Kerzen und Abweichungen zur eigenen Tick-Berechnung. */
  serverBars = 0;
  mismatches = 0;

  /** Alle Kerzen inkl. laufender (laufende zuletzt). */
  all(): CBar[] {
    return this.forming ? [...this.closed, this.forming] : this.closed.slice();
  }

  private pushClosed(b: CBar) {
    const last = this.closed[this.closed.length - 1];
    if (!last || last.t < b.t) this.closed.push(b);
    else this.insertClosed(b);
  }
  private indexOf(t: number): number {
    let lo = 0, hi = this.closed.length - 1;
    while (lo <= hi) {
      const m = (lo + hi) >> 1, v = this.closed[m].t;
      if (v === t) return m;
      if (v < t) lo = m + 1; else hi = m - 1;
    }
    return -1;
  }
  private findClosed(t: number): CBar | null {
    const i = this.indexOf(t);
    return i >= 0 ? this.closed[i] : null;
  }
  private insertClosed(b: CBar) {
    const i = this.indexOf(b.t);
    if (i >= 0) { this.closed[i] = b; return; }
    let lo = 0, hi = this.closed.length;
    while (lo < hi) { const m = (lo + hi) >> 1; if (this.closed[m].t < b.t) lo = m + 1; else hi = m; }
    this.closed.splice(lo, 0, b);
  }
}

/** Gleiche Kerze (OHLC, Volumen, Delta) – für den Abgleich Client ↔ Server. */
export function sameBar(a: Bar, b: Bar): boolean {
  return a.t === b.t && a.o === b.o && a.h === b.h && a.l === b.l && a.c === b.c && a.v === b.v && (a.d ?? null) === (b.d ?? null);
}

/** Zeitliche Lücke (ms) ohne Trade, ab der Range/4RxV neu beginnen (wie engine.js: 60 s). */
export const GAP_MS = 60_000;

/**
 * Einfache Range-Kerzen: Kerze schließt, sobald ein Trade die Spanne über rangeTicks hinaus erweitern würde.
 * Schluss = Spannengrenze; der auslösende Trade eröffnet die nächste Kerze. t = Startzeit (Sekunden), e = letzte Tradezeit (ms).
 */
export class RangeBuilder {
  bars: CBar[] = [];
  private lastMs: number | null = null;
  readonly rangeTicks: number;
  readonly tick: number;
  constructor(rangeTicks = 8, tick = TICK_SIZE) { this.rangeTicks = rangeTicks; this.tick = tick; }

  ingest(ticks: readonly Tick[]) {
    const R = this.rangeTicks * this.tick;
    for (const tk of ticks) {
      const [ms, p] = tk;
      let b = this.bars[this.bars.length - 1];
      const gap = this.lastMs != null && ms - this.lastMs > GAP_MS;
      if (b && !gap) {
        const hi = Math.max(b.h, p), lo = Math.min(b.l, p);
        if (hi - lo > R + 1e-9) {
          b.c = p > b.h ? b.l + R : b.h - R;
          b.h = Math.max(b.h, b.c);
          b.l = Math.min(b.l, b.c);
          b = undefined as unknown as CBar;
        } else {
          applyTick(b, tk);
          b.e = ms;
          this.lastMs = ms;
          continue;
        }
      }
      const nb = newBar(tk, Math.floor(ms / 1000));
      nb.e = ms;
      if (gap) nb.gap = true;
      this.bars.push(nb);
      this.lastMs = ms;
    }
  }
}

/**
 * 4RxV – Portierung der Logik aus dashboard/public/pulse24/engine.js (Bars, mode 4, scale 1).
 * Preise intern in Ticks (Preis·4). Grenzen: oben (dir<0 ? old : o)+4, unten (dir>0 ? old : o)−4.
 * Überschreitet ein Trade eine Grenze, schließt die Kerze auf der Grenze (Docht bis zum Trade) und der Trade eröffnet die nächste.
 * Warm-up: Kandidatenmenge wie engine.js; Kerzen vor Festlegung haben settled=false.
 * Ausdrücklich: Näherung, nicht gegen ATAS bestätigt.
 */
export class RxvBuilder {
  bars: CBar[] = [];
  private old = 0;
  private dir = 0;
  private cand: [number, number, number][] | null = null;
  private settled = false;
  private lastP: number | null = null;
  private lastMs: number | null = null;
  private cur: CBar | null = null;
  // Kerzen intern in Ticks; Ausgabe in Preisen
  private curT: { o: number; h: number; l: number } | null = null;
  private pendingGap = false;
  readonly r: number;
  readonly tick: number;
  constructor(r = 4, tick = TICK_SIZE) { this.r = r; this.tick = tick; }

  private bounds(o: number, old: number, d: number): [number, number] {
    return [(d < 0 ? old : o) + this.r, (d > 0 ? old : o) - this.r];
  }
  private cold() { this.old = 0; this.dir = 0; this.cand = null; this.settled = false; this.lastP = null; }
  private warm(p: number) {
    if (this.settled || this.lastP === p) return;
    this.lastP = p;
    if (!this.cand) {
      this.cand = [[p, 0, 0]];
      for (let k = -6; k <= 26; k++) for (let j = 1; j <= 20; j++) for (const d of [1, -1]) {
        const o = p - d * k;
        this.cand.push([o, o - d * j, d]);
      }
    }
    const m = new Map<string, [number, number, number]>();
    for (const c of this.cand) {
      const [o, old, d] = c, [u, l] = this.bounds(o, old, d);
      const v: [number, number, number] = p > u ? [p, o, 1] : p < l ? [p, o, -1] : c;
      m.set(v.join("/"), v);
    }
    this.cand = [...m.values()];
    if (m.size === 1) this.settled = true;
  }

  ingest(ticks: readonly Tick[]) {
    for (const tk of ticks) {
      const [ms, price, q, a] = tk;
      const p = Math.floor(price / this.tick + 1e-9);
      if (this.lastMs != null && ms - this.lastMs > GAP_MS) {
        if (this.cur) this.cur.e = this.lastMs;
        this.cold();
        this.cur = null; this.curT = null;
        this.pendingGap = true;
      }
      this.warm(p);
      if (this.cur && this.curT) {
        const [u, l] = this.bounds(this.curT.o, this.old, this.dir);
        if (p > u || p < l) {
          const c = p > u ? u : l;
          this.curT.h = Math.max(this.curT.h, p);
          this.curT.l = Math.min(this.curT.l, p);
          this.cur.c = c * this.tick;
          this.cur.h = this.curT.h * this.tick;
          this.cur.l = this.curT.l * this.tick;
          this.old = this.curT.o;
          this.dir = c > this.curT.o ? 1 : -1;
          this.cur = null; this.curT = null;
        }
      }
      if (!this.cur) {
        this.cur = { t: Math.floor(ms / 1000), o: p * this.tick, h: p * this.tick, l: p * this.tick, c: p * this.tick, v: 0, d: null, n: 0, u: 0, settled: this.settled, e: ms };
        if (this.pendingGap) { this.cur.gap = true; this.pendingGap = false; }
        this.curT = { o: p, h: p, l: p };
        this.bars.push(this.cur);
      }
      this.curT!.h = Math.max(this.curT!.h, p);
      this.curT!.l = Math.min(this.curT!.l, p);
      applyTick(this.cur, [ms, p * this.tick, q, a]);
      this.cur.e = ms;
      this.lastMs = ms;
    }
  }
}
