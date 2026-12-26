// PROJECT NEXUS – alles, was die Charts zeigen, berechnet ausschließlich aus der kausalen Sicht (nexusData.prefixAt).
// Kerzen M1/M5/M15/H1 + Tageskontext, Footprint (Volumen je Preis und Aggressorseite), Delta je Kerze, CVD, Volumenprofil mit
// Value Area (CBOT 70 %, wie research/genesis-engine/profile1d.value_area), VWAP (Sitzung, RTH), POIs, 4RxV und die
// Achsen-Autoskalierung. Entscheidungs-Feed und Bot-Trades: nur Einträge mit Zeit < Cursor.
import type { Cols, InstrumentCtx, InstrumentView, SessionView } from "./nexusData.ts";
import { lowerBound } from "./nexusData.ts";

export type TfKey = "M1" | "M5" | "M15" | "H1" | "D";
export const TF_KEYS: TfKey[] = ["M1", "M5", "M15", "H1", "D"];
export const TF_SEC: Record<Exclude<TfKey, "D">, number> = { M1: 60, M5: 300, M15: 900, H1: 3600 };
export const TF_LABEL: Record<TfKey, string> = { M1: "1 Min", M5: "5 Min", M15: "15 Min", H1: "1 Std", D: "Tag" };
export const VA_FRAC = 0.7;

// ------------------------------------------------------------------------------------------------ Fluss (kumuliert je Mikrobalken)

/** Kumulierte Summen je bekanntem Mikrobalken: Preis×Volumen und Volumen (Sitzung, RTH) aus den Zellen, CVD aus dem Delta. */
export interface Flow { n: number; pv: Float64Array; v: Float64Array; rpv: Float64Array; rv: Float64Array; cvd: Float64Array }

export function flowOf(iv: InstrumentView, rthOpenS: number, rthCloseS: number): Flow {
  const n = iv.sec.len, { s, l, d } = iv.sec.c, { p, b, a } = iv.cell.c, cs = iv.cellStart;
  const pv = new Float64Array(n), v = new Float64Array(n), rpv = new Float64Array(n), rv = new Float64Array(n), cvd = new Float64Array(n);
  let P = 0, V = 0, RP = 0, RV = 0, C = 0;
  for (let i = 0; i < n; i++) {
    let bp = 0, bv = 0;
    for (let j = cs[i]; j < cs[i + 1]; j++) {
      const vol = b[j] + a[j];
      bp += (l[i] + p[j]) * vol;
      bv += vol;
    }
    P += bp; V += bv;
    if (s[i] >= rthOpenS && s[i] < rthCloseS) { RP += bp; RV += bv; }
    C += d[i];
    pv[i] = P; v[i] = V; rpv[i] = RP; rv[i] = RV; cvd[i] = C;
  }
  return { n, pv, v, rpv, rv, cvd };
}

// ------------------------------------------------------------------------------------------------ Kerzen

export interface Candle {
  /** Eimer (Intraday: Zeitindex seit Sitzungsbeginn; Tag: Index in der Tagesliste). */
  b: number; t0: number;
  /** Mikrobalken [i0, i1) dieser Kerze (Tag aus dem Kontext: -1). */
  i0: number; i1: number;
  o: number; h: number; l: number; c: number; v: number; d: number;
  cvd: number | null; vwap: number | null; vwapRth: number | null;
  forming: boolean; label?: string;
}

export function candlesOf(iv: InstrumentView, flow: Flow, tfSec: number, cursorS: number, rthOpenS: number, rthCloseS: number): Candle[] {
  const out: Candle[] = [];
  const { s, o, h, l, c, v, d } = iv.sec.c, n = iv.sec.len;
  let cur: Candle | null = null;
  for (let i = 0; i < n; i++) {
    const bk = Math.floor(s[i] / tfSec);
    if (!cur || cur.b !== bk) {
      cur = { b: bk, t0: bk * tfSec, i0: i, i1: i + 1, o: o[i], h: h[i], l: l[i], c: c[i], v: v[i], d: d[i], cvd: null, vwap: null, vwapRth: null, forming: false };
      out.push(cur);
    } else {
      cur.i1 = i + 1;
      if (h[i] > cur.h) cur.h = h[i];
      if (l[i] < cur.l) cur.l = l[i];
      cur.c = c[i]; cur.v += v[i]; cur.d += d[i];
    }
  }
  for (const k of out) {
    const j = k.i1 - 1;
    k.cvd = flow.cvd[j];
    k.vwap = flow.v[j] > 0 ? flow.pv[j] / flow.v[j] : null;
    k.vwapRth = s[j] >= rthOpenS && k.t0 < rthCloseS && flow.rv[j] > 0 ? flow.rpv[j] / flow.rv[j] : null;
    k.forming = (k.b + 1) * tfSec > cursorS;
  }
  return out;
}

/** Tageskontext: Vortage (ohne Datum, „T−n“) plus die laufende Sitzung aus den bekannten Mikrobalken. */
export function dailyOf(ctx: InstrumentCtx | undefined, iv: InstrumentView, sessionOver: boolean): Candle[] {
  const out: Candle[] = [];
  const dl = ctx?.daily;
  const n = dl?.n ?? 0;
  for (let i = 0; i < n; i++)
    out.push({ b: i, t0: 0, i0: -1, i1: -1, o: dl!.o[i], h: dl!.h[i], l: dl!.l[i], c: dl!.c[i], v: dl!.v[i] ?? 0, d: dl!.d[i] ?? 0,
      cvd: null, vwap: null, vwapRth: null, forming: false, label: `T−${n - i}` });
  const m = iv.sec.len;
  if (m > 0) {
    const { o, h, l, c, v, d } = iv.sec.c;
    let hi = h[0], lo = l[0], vol = 0, del = 0;
    for (let i = 0; i < m; i++) { if (h[i] > hi) hi = h[i]; if (l[i] < lo) lo = l[i]; vol += v[i]; del += d[i]; }
    out.push({ b: n, t0: 0, i0: 0, i1: m, o: o[0], h: hi, l: lo, c: c[m - 1], v: vol, d: del, cvd: null, vwap: null, vwapRth: null,
      forming: !sessionOver, label: "Heute" });
  }
  return out;
}

// ------------------------------------------------------------------------------------------------ Profil, Value Area, Footprint

/** POC/VAL/VAH als Index in `dense` – exakt wie profile1d.value_area (POC: Maximum nächst der Mitte; je 2 Preise je Schritt). */
export function valueArea(dense: ArrayLike<number>, frac = VA_FRAC): { poc: number; val: number; vah: number } | null {
  const n = dense.length;
  if (!n) return null;
  let mx = -Infinity, total = 0;
  for (let i = 0; i < n; i++) { if (dense[i] > mx) mx = dense[i]; total += dense[i]; }
  const mid = (n - 1) / 2;
  let poc = 0, best = Infinity;
  for (let i = 0; i < n; i++) if (dense[i] === mx) { const dist = Math.abs(i - mid); if (dist < best) { best = dist; poc = i; } }
  const sum = (a: number, b: number) => { let x = 0; for (let i = a; i < b; i++) x += dense[i]; return x; };
  let acc = dense[poc], lo = poc, hi = poc;
  while (acc < frac * total && (lo > 0 || hi < n - 1)) {
    const up = hi < n - 1 ? sum(hi + 1, Math.min(n, hi + 3)) : -1;
    const dn = lo > 0 ? sum(Math.max(0, lo - 2), lo) : -1;
    if (up >= dn) { const k = Math.min(n - 1, hi + 2); acc += sum(hi + 1, k + 1); hi = k; }
    else { const k = Math.max(0, lo - 2); acc += sum(k, lo); lo = k; }
  }
  return { poc, val: lo, vah: hi };
}

export interface Profile { lo: number; bid: Float64Array; ask: Float64Array; vol: Float64Array; total: number; max: number; poc: number; val: number; vah: number }

/** Volumenprofil der Mikrobalken [i0, i1) (Standard: alles Bekannte). Null ohne Daten. */
export function profileOf(iv: InstrumentView, i0 = 0, i1 = iv.sec.len): Profile | null {
  if (i1 <= i0) return null;
  const { h, l } = iv.sec.c, { p, b, a } = iv.cell.c, cs = iv.cellStart;
  let lo = Infinity, hi = -Infinity;
  for (let i = i0; i < i1; i++) { if (l[i] < lo) lo = l[i]; if (h[i] > hi) hi = h[i]; }
  const N = hi - lo + 1;
  const bid = new Float64Array(N), ask = new Float64Array(N), vol = new Float64Array(N);
  for (let i = i0; i < i1; i++)
    for (let j = cs[i]; j < cs[i + 1]; j++) {
      const k = l[i] + p[j] - lo;
      if (k < 0 || k >= N) continue;
      bid[k] += b[j]; ask[k] += a[j];
    }
  let total = 0, max = 0;
  for (let k = 0; k < N; k++) { vol[k] = bid[k] + ask[k]; total += vol[k]; if (vol[k] > max) max = vol[k]; }
  const va = valueArea(vol)!;
  return { lo, bid, ask, vol, total, max, poc: lo + va.poc, val: lo + va.val, vah: lo + va.vah };
}

export interface FpRow { p: number; b: number; a: number }
export interface Footprint { rows: FpRow[]; max: number; poc: number | null; rowTicks: number }

/** Footprint einer Kerze: Volumen am Bid (Verkaufsaggressor) und am Ask (Kaufaggressor) je Preiszeile (rowTicks Ticks). */
export function footprintOf(iv: InstrumentView, i0: number, i1: number, rowTicks: number): Footprint {
  const m = new Map<number, FpRow>();
  const { l } = iv.sec.c, { p, b, a } = iv.cell.c, cs = iv.cellStart;
  const rt = Math.max(1, Math.floor(rowTicks));
  for (let i = Math.max(0, i0); i < Math.min(i1, iv.sec.len); i++)
    for (let j = cs[i]; j < cs[i + 1]; j++) {
      const r = Math.floor((l[i] + p[j]) / rt) * rt;
      let row = m.get(r);
      if (!row) { row = { p: r, b: 0, a: 0 }; m.set(r, row); }
      row.b += b[j]; row.a += a[j];
    }
  const rows = [...m.values()].sort((x, y) => y.p - x.p);
  let max = 0, poc: number | null = null, pv = -1;
  for (const r of rows) {
    max = Math.max(max, r.b, r.a);
    if (r.b + r.a > pv) { pv = r.b + r.a; poc = r.p; }
  }
  return { rows, max, poc, rowTicks: rt };
}

// ------------------------------------------------------------------------------------------------ POIs

export type PoiGroup = "prior" | "on" | "or" | "ib";
export interface Poi { key: string; label: string; price: number; group: PoiGroup; running: boolean }

function rangeOfSeconds(iv: InstrumentView, fromS: number, toS: number): { hi: number; lo: number } | null {
  const s = iv.sec.c.s, n = iv.sec.len;
  const i0 = lowerBound(s, n, fromS), i1 = lowerBound(s, n, toS);
  if (i1 <= i0) return null;
  const { h, l } = iv.sec.c;
  let hi = h[i0], lo = l[i0];
  for (let i = i0 + 1; i < i1; i++) { if (h[i] > hi) hi = h[i]; if (l[i] < lo) lo = l[i]; }
  return { hi, lo };
}

/** POIs beim Cursor: Vortag (RTH-Hoch/Tief/Schluss, VAH/POC/VAL), Overnight-Hoch/Tief (läuft bis RTH), Opening Range, Initial Balance. */
export function poisOf(sv: SessionView, iv: InstrumentView): Poi[] {
  const out: Poi[] = [];
  const pr = sv.context?.[iv.name]?.prior;
  if (pr?.available) {
    const add = (key: string, label: string, v: number | undefined) => { if (typeof v === "number") out.push({ key, label, price: v, group: "prior", running: false }); };
    add("pdh", "PDH", pr.rthHigh); add("pdl", "PDL", pr.rthLow); add("pdc", "PDC", pr.rthClose);
    add("vah1", "VAH−1", pr.vah); add("poc1", "POC−1", pr.poc); add("val1", "VAL−1", pr.val);
  }
  const cur = sv.cursorMs / 1000, open = sv.rthOpenMs / 1000;
  const win = (key: string, label: string, group: PoiGroup, a: number, b: number) => {
    const r = rangeOfSeconds(iv, a, b);
    if (!r) return;
    const running = cur < b;
    out.push({ key: `${key}h`, label: `${label}-Hoch`, price: r.hi, group, running });
    out.push({ key: `${key}l`, label: `${label}-Tief`, price: r.lo, group, running });
  };
  win("on", "ON", "on", 0, open);
  win("or", "OR", "or", open, open + sv.orMinutes * 60);
  win("ib", "IB", "ib", open, open + sv.ibMinutes * 60);
  return out;
}

// ------------------------------------------------------------------------------------------------ 4RxV

export interface RxBar { k: number; t0: number; t1: number | null; o: number; h: number; l: number; c: number; v: number; d: number; dn: number; dx: number; forming: boolean }
export interface RangeState { scale: string; closed: number; cols: Cols; live: RxBar | null; consistent: boolean }

/** Abgeschlossene 4RxV-Kerzen (Bruchtrade vor dem Cursor) und die laufende Kerze aus dem letzten bekannten Laufzustand. */
export function rangeStateOf(iv: InstrumentView, scale: string): RangeState | null {
  const rx = iv.rx[scale], rl = iv.rxl[scale];
  if (!rx || !rl) return null;
  let live: RxBar | null = null;
  if (rl.len > 0) {
    const j = rl.len - 1, c = rl.c;
    live = { k: c.k[j], t0: c.t0[j], t1: null, o: c.o[j], h: c.h[j], l: c.l[j], c: c.c[j], v: c.v[j], d: c.d[j], dn: c.dn[j], dx: c.dx[j], forming: true };
  }
  return { scale, closed: rx.len, cols: rx, live, consistent: !live || live.k === rx.len };
}

export function rxBarAt(r: RangeState, k: number): RxBar | null {
  if (k >= 0 && k < r.closed) {
    const c = r.cols.c;
    return { k, t0: c.t0[k], t1: c.t1[k], o: c.o[k], h: c.h[k], l: c.l[k], c: c.c[k], v: c.v[k], d: c.d[k], dn: c.dn[k], dx: c.dx[k], forming: false };
  }
  return r.live && r.live.k === k ? r.live : null;
}

/** Anzahl der Kerzen inklusive laufender. */
export const rxCount = (r: RangeState) => (r.live ? r.live.k + 1 : r.closed);

/** Index der 4RxV-Kerze, die zur Zeit (ms) lief – für den synchronisierten Zeit-Cursor. */
export function rxIndexAtTime(r: RangeState, ms: number): number | null {
  if (r.live && ms >= r.live.t0) return r.live.k;
  const t0 = r.cols.c.t0;
  const i = lowerBound(t0, r.closed, ms + 1) - 1;          // letzte Kerze mit t0 ≤ ms
  return i >= 0 ? i : null;
}

// ------------------------------------------------------------------------------------------------ Panel-Modell (inkl. Autoskalierung)

export interface InstrumentFrame { sv: SessionView; iv: InstrumentView; flow: Flow; profile: Profile | null; pois: Poi[]; candles: Partial<Record<TfKey, Candle[]>> }

export function instrumentFrame(sv: SessionView, name: string): InstrumentFrame {
  const iv = sv.instruments[name];
  const flow = flowOf(iv, sv.rthOpenMs / 1000, sv.rthCloseMs / 1000);
  return { sv, iv, flow, profile: profileOf(iv), pois: poisOf(sv, iv), candles: {} };
}

export function frameCandles(f: InstrumentFrame, tf: TfKey): Candle[] {
  const hit = f.candles[tf];
  if (hit) return hit;
  const sv = f.sv;
  const out = tf === "D"
    ? dailyOf(sv.context?.[f.iv.name], f.iv, sv.cursorMs >= sv.sessionLenMs)
    : candlesOf(f.iv, f.flow, TF_SEC[tf], sv.cursorMs / 1000, sv.rthOpenMs / 1000, sv.rthCloseMs / 1000);
  f.candles[tf] = out;
  return out;
}

export interface PanelModel {
  tf: TfKey; tfSec: number; cursorS: number;
  /** Sichtbare Eimer [bFirst, bEnd] (bFirst darf negativ sein: leere Plätze links). */
  bFirst: number; bEnd: number; slots: number;
  candles: Candle[];
  /** Preisachse in Ticks; null = bis zum Cursor noch kein Kurs bekannt (keine Achse). */
  yLo: number | null; yHi: number | null;
  dMax: number; cvdLo: number; cvdHi: number;
}

export interface PanelOpts { slots: number; back: number; vwap: boolean; extraPrices?: number[] }

/** Sichtfenster + Achsenbereiche – nur aus bekannten Kerzen (keine Zukunft in der Autoskalierung). */
export function panelModel(f: InstrumentFrame, tf: TfKey, o: PanelOpts): PanelModel {
  const sv = f.sv, all = frameCandles(f, tf);
  const tfSec = tf === "D" ? 0 : TF_SEC[tf];
  const cursorS = sv.cursorMs / 1000;
  const slots = Math.max(1, Math.floor(o.slots));
  let last: number;
  if (tf === "D") last = all.length - 1;
  else {
    const maxB = Math.max(0, Math.ceil(sv.sessionLenMs / 1000 / tfSec) - 1);
    last = Math.min(Math.floor(cursorS / tfSec), maxB);
  }
  const bEnd = last - Math.max(0, Math.floor(o.back));
  const bFirst = bEnd - slots + 1;
  const candles = all.filter((k) => k.b >= bFirst && k.b <= bEnd);
  let lo = Infinity, hi = -Infinity, dMax = 0, cLo = Infinity, cHi = -Infinity;
  for (const k of candles) {
    if (k.l < lo) lo = k.l;
    if (k.h > hi) hi = k.h;
    if (o.vwap) for (const x of [k.vwap, k.vwapRth]) if (x != null) { if (x < lo) lo = x; if (x > hi) hi = x; }
    dMax = Math.max(dMax, Math.abs(k.d));
    if (k.cvd != null) { cLo = Math.min(cLo, k.cvd); cHi = Math.max(cHi, k.cvd); }
  }
  if (candles.length && o.extraPrices) for (const x of o.extraPrices) if (Number.isFinite(x)) { lo = Math.min(lo, x); hi = Math.max(hi, x); }
  let yLo: number | null = null, yHi: number | null = null;
  if (candles.length) {
    const span = Math.max(4, hi - lo), pad = span * 0.06;
    yLo = lo - pad; yHi = hi + pad;
  }
  if (!Number.isFinite(cLo)) { cLo = 0; cHi = 0; }
  return { tf, tfSec, cursorS, bFirst, bEnd, slots, candles, yLo, yHi, dMax, cvdLo: cLo, cvdHi: cHi };
}

// ------------------------------------------------------------------------------------------------ Entscheidungsprotokoll

export const LEVELS = ["context", "direction", "setup", "timing", "veto", "risk", "execution"] as const;
export type Level = (typeof LEVELS)[number];
export const LEVEL_LABEL: Record<Level, string> = {
  context: "Kontext", direction: "Richtung", setup: "Setup", timing: "Timing", veto: "Veto", risk: "Risiko", execution: "Ausführung",
};

export interface DecEvent {
  t: number; level: Level; key: string; label: string; value: number | string | boolean | null; unit: string | null;
  threshold: string | null; met: boolean | null; updated: number; source: string;
}
export interface BotTrade {
  tDec: number; side: 1 | -1; entryT: number; entryPx: number; stopPx: number; targetPx: number | null; exitT: number; exitPx: number;
  reason: string; contracts: number; feesUsd: number; slippageTicks: number; grossUsd: number; netUsd: number;
}
export interface DecisionLogClient {
  available: boolean; reason?: string; invalid?: boolean; errors?: string[];
  strategy?: string; version?: string; generatedUtc?: string; day?: string;
  events?: DecEvent[]; trades?: BotTrade[]; skipped?: { dayFilter: boolean; reason: string | null };
}

/** Bekannt bei Cursor T: Zeitpunkt strikt vor T (dieselbe Regel wie für Trades: alles mit Zeit < T). */
export const knownAt = (t: number, cursorMs: number) => t < cursorMs;

export interface FeedState { rows: DecEvent[]; known: number; total: number; lastT: number | null }

/** Aktueller Stand je Schlüssel (letztes bekanntes Ereignis), sortiert nach Ebene und Bezeichnung. */
export function feedAt(events: readonly DecEvent[], cursorMs: number): FeedState {
  const latest = new Map<string, DecEvent>();
  let known = 0, lastT: number | null = null;
  for (const e of events) {
    if (!knownAt(e.t, cursorMs)) continue;
    known++;
    if (lastT == null || e.t > lastT) lastT = e.t;
    const k = `${e.level}|${e.key}`;
    const prev = latest.get(k);
    if (!prev || e.t >= prev.t) latest.set(k, e);
  }
  const rank = (l: string) => { const i = (LEVELS as readonly string[]).indexOf(l); return i < 0 ? 99 : i; };
  const rows = [...latest.values()].sort((a, b) => rank(a.level) - rank(b.level) || a.label.localeCompare(b.label, "de"));
  return { rows, known, total: events.length, lastT };
}

export interface BotTradeView {
  i: number; side: 1 | -1; tDec: number; stopPx: number; targetPx: number | null; contracts: number;
  entryT: number | null; entryPx: number | null; exitT: number | null; exitPx: number | null; reason: string | null;
  feesUsd: number | null; slippageTicks: number | null; grossUsd: number | null; netUsd: number | null;
  state: "entschieden" | "offen" | "geschlossen";
}

/** Bot-Trades beim Cursor: Entscheidung ab tDec, Einstieg ab entryT, Ausstieg samt Kosten und Netto erst ab exitT. */
export function botTradesAt(trades: readonly BotTrade[], cursorMs: number): BotTradeView[] {
  const out: BotTradeView[] = [];
  trades.forEach((t, i) => {
    if (!knownAt(t.tDec, cursorMs)) return;
    const inn = knownAt(t.entryT, cursorMs), out_ = inn && knownAt(t.exitT, cursorMs);
    out.push({
      i, side: t.side, tDec: t.tDec, stopPx: t.stopPx, targetPx: t.targetPx, contracts: t.contracts,
      entryT: inn ? t.entryT : null, entryPx: inn ? t.entryPx : null,
      exitT: out_ ? t.exitT : null, exitPx: out_ ? t.exitPx : null, reason: out_ ? t.reason : null,
      feesUsd: out_ ? t.feesUsd : null, slippageTicks: out_ ? t.slippageTicks : null, grossUsd: out_ ? t.grossUsd : null, netUsd: out_ ? t.netUsd : null,
      state: out_ ? "geschlossen" : inn ? "offen" : "entschieden",
    });
  });
  return out;
}

// ------------------------------------------------------------------------------------------------ Zeit und Preise

const pad2 = (n: number) => String(n).padStart(2, "0");
/** Verstrichene Zeit hh:mm:ss (auch negativ, z. B. relativ zur RTH-Eröffnung). */
export function hms(ms: number, withSec = true): string {
  const neg = ms < 0, t = Math.floor(Math.abs(ms) / 1000);
  const h = Math.floor(t / 3600), m = Math.floor((t % 3600) / 60), s = t % 60;
  return `${neg ? "−" : ""}${pad2(h)}:${pad2(m)}${withSec ? `:${pad2(s)}` : ""}`;
}

const ET_FMT = new Intl.DateTimeFormat("de-DE", { timeZone: "America/New_York", hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23" });
const ET_FMT_HM = new Intl.DateTimeFormat("de-DE", { timeZone: "America/New_York", hour: "2-digit", minute: "2-digit", hourCycle: "h23" });

/**
 * Zeitbeschriftung: Lab mit Anker = New-York-Uhrzeit; Blind (kein Anker) = Sitzungsuhr ab Sitzungsbeginn („S+hh:mm“),
 * damit weder Datum noch Wochentag erkennbar sind.
 */
export function timeLabel(ms: number, anchorUtcMs: number | null, withSec = false): string {
  if (anchorUtcMs != null) return (withSec ? ET_FMT : ET_FMT_HM).format(new Date(anchorUtcMs + ms));
  return `S+${hms(ms, withSec)}`;
}

/** Relativ zur RTH-Eröffnung („RTH −00:30:00“ / „RTH +01:05:00“). */
export const rthRel = (ms: number, rthOpenMs: number) => `RTH ${ms - rthOpenMs >= 0 ? "+" : ""}${hms(ms - rthOpenMs)}`;

/** Preis aus Ticks (de-DE, Dezimalstellen der Tickgröße). */
export function pxText(ticks: number, tickSize: number): string {
  const dec = tickSize < 1 ? Math.min(4, Math.max(2, String(tickSize).split(".")[1]?.length ?? 2)) : 0;
  return (ticks * tickSize).toLocaleString("de-DE", { minimumFractionDigits: dec, maximumFractionDigits: dec });
}

export const usdText = (x: number | null | undefined) =>
  x == null ? "–" : `${x < 0 ? "−" : x > 0 ? "+" : ""}${Math.abs(x).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })} $`;

/** Kompakte Volumen-/Deltazahl (1.284 / 12,9K / 1,2M). */
export function compact(x: number): string {
  const a = Math.abs(x), sgn = x < 0 ? "−" : "";
  if (a >= 1e6) return `${sgn}${(a / 1e6).toLocaleString("de-DE", { maximumFractionDigits: 1 })}M`;
  if (a >= 1e4) return `${sgn}${(a / 1e3).toLocaleString("de-DE", { maximumFractionDigits: 1 })}K`;
  return `${sgn}${a.toLocaleString("de-DE", { maximumFractionDigits: 0 })}`;
}
