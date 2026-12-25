// GENESIS-Trade-Replay: Typen, API und reine Rechenfunktionen (Kerzen, Volumenprofil, HVN-Zonen, Value Area).
// HVN und Value Area sind exakte Portierungen des eingefrorenen Python-Codes – study14.hvn_zones / study14.HvnState
// (FuturesFlow-HVN-Nachbau) und profile1d.value_area – und werden in tests/genesisTrades.test.mjs gegen Golden-Daten aus
// research/genesis-engine/make_hvn_golden.py geprüft. Alles wird nur aus Daten bis zum Replay-Cursor berechnet (kein Lookahead).
// Forschung, nur lesen, keine Orders.
import { apiUrl } from "./apiBase.ts";

export const GT_STUDY_RE = /^[A-Z][A-Z0-9_]{1,23}$/;
export const GT_ID_RE = /^\d{4}-\d{2}-\d{2}_[A-Za-z0-9_-]{1,48}$/;
/** Parameter des HVN-Nachbaus (study14: HVN_DROP, HVN_MINW, HVN_GAP, HVN_GRACE_MIN). */
export const HVN = { drop: 80, minw: 5, gap: 3, graceMin: 5 } as const;
export const VA_FRAC = 0.7;
export const MIN_MS = 60_000;
/** Periodenlängen im Dashboard (Minuten). 30/60/240 entsprechen dem Studien-Indikator, 5/15 sind zusätzliche Ansichten. */
export const HVN_TFS = [5, 15, 30, 60, 240] as const;
export const HVN_THRS = [60, 70, 80] as const;

// ------------------------------------------------------------------------------------------------ Typen (Export-Format)
export type GtStudy = { study: string; title: string | null; count: number | null; checkedOk: number | null; createdUtc: string | null; note: string | null };
export type GtStudies = { configured: boolean; items: GtStudy[] };
/** Studie 25 zusätzlich: cat (WF = Walk-Forward/Robustheit, GE = Grundeinstellung), sess (Session-Block), exit, decisionMs. */
export type GtIndexRow = {
  id: string; day: string; block: string; rule: string; side: number; netS1G: number; netS1: number; reason: string; checkOk: boolean;
  cat?: string; sess?: string; exit?: string; decisionMs?: number;
};
export type GtIndex = { study: string; title: string; createdUtc: string; note: string; trades: GtIndexRow[]; checkedOk: number; count: number };
/** [Minute ab t0, tiefster Preis (Ticks), Volumen je Tick ab dort, davon Käufer-Aggressor, Eröffnung, Schluss,
 *  Min-Delta, Max-Delta (laufendes Delta innerhalb der Minute ab 0, wie die ATAS-Delta-Kerze)]. Spätere Felder optional. */
export type FpRow = [number, number, number[], number[], number?, number?, number?, number?];
export type Footprint = { t0Ms: number; stepMs: number; rows: FpRow[] };
/** Buckets: Zeit = erster Trade (ms ab startMs), Raster ab startMs mit stepMs (ab Exporter v2 explizit, sonst Obergrenze). */
export type Tape = {
  startMs: number; endMs: number;
  ticks: { t: number[]; p: number[]; v: number[]; s: number[] };
  buckets: { t: number[]; o: number[]; h: number[]; l: number[]; c: number[]; v: number[]; d: number[]; stepMs?: number };
};
export type GtExecution = {
  decisionTs: number; decisionPx: number; fillTs: number; fillPx: number; fillTradePx: number; latencyMs: number;
  stop0: number; target: number | null; stopPath: [number, number, string][]; exitTs: number; exitPx: number; exitTradePx: number;
  reason: string; gross: number; netS1: number; netS1G: number; flatMs: number;
  /** Studie 25: Trailing-Anforderungen [Zeit, Stop-Kandidat] zwischen Fill und Ausstieg (wirksam erst +100 ms und nach dem Break-even). */
  trailReq?: [number, number][];
};
/**
 * 4RxV-Kerze (Studie 25): Raster-OHLC wie im Chart (h/l inkl. Docht bis zum brechenden Trade), rohe Extreme der eigenen Trades,
 * t0 = erster Trade, t1 = brechender Trade (Schluss bekannt; null = Sessionende-Kerze), Delta/Min-/Max-Delta/Volumen, Q80 |Δ| der
 * 100 Vorkerzen, Heavy-Absorption-Schwelle, HA-Zellen [Preis, Volumen, +1 Bid unten | −1 Ask oben], letztes bestätigtes Swing-Hoch/
 * -Tief beim Schluss, tk/bk = Index-Bereiche [von, bis) der eigenen Trades in tape.ticks bzw. tape.buckets.
 */
export type RangeBar = {
  b: number; o: number; h: number; l: number; c: number; rlo: number; rhi: number; t0Ms: number; t1Ms: number | null;
  delta: number; dMin: number; dMax: number; vol: number; qd: number | null; thr: number | null; closed: boolean;
  haCells: [number, number, number][]; sh: number | null; sl: number | null; tk: [number, number]; bk: [number, number];
};
export type GtSetup = {
  j: number; a: number; g: number; scale: number; retestMs: number; absorptionMs: number; decisionMs: number;
  zone: { kind: string; lo: number; hi: number; kinds: string[]; fromMs: number | null };
  cell: [number, number]; stop0: number; d: number; dq: number; thr: number; dmin: number; dmax: number; da: number; dg: number; vg: number;
  bits: Record<string, boolean>; block: string; exit: string; exitLabel: string; bubQ: number | null; ctlNet: number | null;
};
export type GtTrade = {
  id: string; study: string; day: string; block: string; rule: string; side: number;
  tickSize: number; tickValue: number; feePerSide: number; creditTicksRT: number;
  overview: { t0: number; stepMs: number; c: (number | null)[] };
  fp: Footprint; tape: Tape;
  /** fromMs: erst ab diesem Zeitpunkt bekannt (z. B. Overnight-Hoch ab 09:30) – davor nicht zeichnen. */
  levels: { label: string; px: number; fromMs?: number }[];
  zones?: { label: string; lo: number; hi: number; fromMs?: number }[];
  windows: { label: string; fromMs: number; toMs: number }[];
  signal: (string | number | boolean | null)[][];
  execution: GtExecution;
  own: { fillTs: number; fillPx: number; exitTs: number; exitPx: number; reason: string; netS1: number };
  check: Record<string, boolean>;
  // Studie 25 (optional, ältere Exporte haben das nicht)
  rangeBars?: RangeBar[];
  setup?: GtSetup;
  /** Bubbles ≥ Blockschwelle: [Zeit, Preis, Volumen, Seite]. */
  bubbles?: [number, number, number, number][];
  /** 5-min-SuperTrend: Band der Kerze ab ihrem Ende gültig (Richtung 0 = Aufwärmphase). */
  superTrend5?: { endMs: number; dir: number; band: number | null }[];
};

/** Darf ein Element mit Bekanntwerden fromMs beim Stand limit gezeichnet werden (ohne fromMs: immer)? */
export const knownAt = (fromMs: number | null | undefined, limit: number) => fromMs == null || fromMs <= limit;

async function getJson<T>(path: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(apiUrl(path), { signal });
  if (!r.ok) {
    let msg = `HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = String(j.error); } catch { /* Text ohne JSON */ }
    throw new Error(msg);
  }
  return r.json() as Promise<T>;
}

export const tradesApi = {
  studies: (signal?: AbortSignal) => getJson<GtStudies>("/api/research/genesis/trade-replay", signal),
  index: (study: string, signal?: AbortSignal) => getJson<GtIndex>(`/api/research/genesis/trade-replay/${encodeURIComponent(study)}`, signal),
  trade: (study: string, id: string, signal?: AbortSignal) =>
    getJson<GtTrade>(`/api/research/genesis/trade-replay/${encodeURIComponent(study)}/${encodeURIComponent(id)}`, signal),
};

export const replayTradeHref = (study: string, id?: string | null) =>
  `/backtesting?view=replay&gtr=${encodeURIComponent(study)}${id ? `&gtid=${encodeURIComponent(id)}` : ""}`;

// ------------------------------------------------------------------------------------------------ HVN / Value Area (Portierung)
export type HvnZone = [number, number, boolean]; // [unten, oben, enthält POC] in Ticks

/** study14.hvn_zones: ein abgeschlossenes Profil (dichte Preisachse ab lo, Volumen 0 = nicht gehandelt). SmoothingPasses = 0. */
export function hvnZones(lo: number, vol: ArrayLike<number>, thrPct: number, dropPct: number = HVN.drop, minw: number = HVN.minw, gap: number = HVN.gap): HvnZone[] {
  const n = vol.length;
  const present = (k: number) => k >= 0 && k < n && vol[k] > 0;
  const pr: number[] = [];
  for (let k = 0; k < n; k++) if (vol[k] > 0) pr.push(k);
  if (!pr.length) return [];
  let poc = pr[0], mx = vol[pr[0]];
  for (const k of pr) if (vol[k] > mx) { mx = vol[k]; poc = k; } // np.argmax: erstes Maximum
  const thr = (mx * thrPct) / 100;
  const peaks: number[] = [];
  for (const k of pr) {
    const upOk = present(k + 1) ? vol[k + 1] <= vol[k] : true;
    const dnOk = present(k - 1) ? vol[k - 1] <= vol[k] : true;
    if (vol[k] >= thr && upOk && dnOk) peaks.push(k);
  }
  if (!peaks.includes(poc)) peaks.push(poc);
  const cl: HvnZone[] = [];
  for (const pk of peaks) {
    const drop = (vol[pk] * dropPct) / 100;
    let a = pk, b = pk;
    while (a - 1 >= 0 && present(a - 1) && vol[a - 1] >= drop) a--;
    while (b + 1 < n && present(b + 1) && vol[b + 1] >= drop) b++;
    const w = b - a + 1;
    if (w < minw) { const dfc = minw - w, ph = Math.floor(dfc / 2); b += ph; a -= dfc - ph; }
    cl.push([a, b, pk === poc]);
  }
  cl.sort((x, y) => x[0] - y[0]); // stabil wie Pythons sort(key=z[0])
  const out: HvnZone[] = [];
  let cur = cl[0];
  for (const nx of cl.slice(1)) {
    if (nx[0] <= cur[1] + gap) cur = [Math.min(cur[0], nx[0]), Math.max(cur[1], nx[1]), cur[2] || nx[2]];
    else { out.push(cur); cur = nx; }
  }
  out.push(cur);
  return out.map(([a, b, pc]) => [lo + a, lo + b, pc]);
}

export type ValueArea = { poc: number; val: number; vah: number; high: number; low: number; volume: number; vaVolume: number };

/** profile1d.value_area: POC = Maximum (bei Gleichstand das der Mitte nächste), Ausdehnung in 2-Tick-Schritten zur größeren Seite bis 70 %. */
export function valueArea(lo: number, vol: ArrayLike<number>): ValueArea | null {
  let i0 = 0, i1 = vol.length - 1;
  while (i0 <= i1 && !(vol[i0] > 0)) i0++;
  while (i1 >= i0 && !(vol[i1] > 0)) i1--;
  if (i0 > i1) return null;
  const n = i1 - i0 + 1;
  const d = new Float64Array(n);
  for (let k = 0; k < n; k++) d[k] = vol[i0 + k] > 0 ? vol[i0 + k] : 0;
  let mx = -Infinity;
  for (let k = 0; k < n; k++) if (d[k] > mx) mx = d[k];
  const mid = (n - 1) / 2;
  let poc = 0, best = Infinity;
  for (let k = 0; k < n; k++) if (d[k] === mx && Math.abs(k - mid) < best) { best = Math.abs(k - mid); poc = k; }
  const sum = (x: number, y: number) => { let s = 0; for (let k = x; k < y; k++) s += d[k]; return s; };
  const total = sum(0, n);
  let acc = d[poc], a = poc, b = poc;
  while (acc < VA_FRAC * total && (a > 0 || b < n - 1)) {
    const up = b < n - 1 ? sum(b + 1, Math.min(n, b + 3)) : -1;
    const dn = a > 0 ? sum(Math.max(0, a - 2), a) : -1;
    if (up >= dn) { const k = Math.min(n - 1, b + 2); acc += sum(b + 1, k + 1); b = k; }
    else { const k = Math.max(0, a - 2); acc += sum(k, a); a = k; }
  }
  const loP = lo + i0;
  return { poc: loP + poc, val: loP + a, vah: loP + b, high: lo + i1, low: loP, volume: total, vaVolume: sum(a, b + 1) };
}

// ------------------------------------------------------------------------------------------------ Footprint / Tape
export const rowStart = (fp: Footprint, r: FpRow) => fp.t0Ms + r[0] * fp.stepMs;
export const rowHigh = (r: FpRow) => r[1] + r[2].length - 1;

/** Anzahl Footprint-Zeilen, deren Minute vor ms vollständig abgeschlossen ist (Start + 1 min ≤ ms). */
export function completeRows(fp: Footprint, ms: number): number {
  let lo = 0, hi = fp.rows.length;
  while (lo < hi) { const m = (lo + hi) >> 1; if (rowStart(fp, fp.rows[m]) + fp.stepMs <= ms) lo = m + 1; else hi = m; }
  return lo;
}

/** Erste Zeile mit Minutenbeginn ≥ ms. */
export function firstRowAtOrAfter(fp: Footprint, ms: number): number {
  let lo = 0, hi = fp.rows.length;
  while (lo < hi) { const m = (lo + hi) >> 1; if (rowStart(fp, fp.rows[m]) < ms) lo = m + 1; else hi = m; }
  return lo;
}

/** Anzahl Tape-Ticks mit Zeit ≤ ms (absolute ms). */
export function ticksUpTo(tape: Tape, ms: number): number {
  const t = tape.ticks.t, rel = ms - tape.startMs;
  let lo = 0, hi = t.length;
  while (lo < hi) { const m = (lo + hi) >> 1; if (t[m] <= rel) lo = m + 1; else hi = m; }
  return lo;
}

/** Bucket-Breite des Exports: explizit (Studie 25: tape.buckets.stepMs), sonst die Obergrenze aus export_trades.tape
 *  (ceil(Spanne s / 3000) s). */
export function bucketStepMs(tape: Pick<Tape, "startMs" | "endMs"> & { buckets?: { stepMs?: number } }): number {
  const st = tape.buckets?.stepMs;
  if (st != null && st > 0) return st;
  const spanS = Math.max(1, Math.floor((tape.endMs - tape.startMs) / 1000));
  return Math.max(1, Math.ceil(spanS / 3000)) * 1000;
}

/** Liegen ALLE Trades im Zeitraum [fromMs, toMs] als volle Ticks im Tape (kein Bucket überlappt)? Sonst nichts ergänzen. */
export function tapeCovers(tape: Tape, fromMs: number, toMs: number): boolean {
  if (fromMs < tape.startMs || toMs >= tape.endMs) return false;
  const step = bucketStepMs(tape), bt = tape.buckets.t;
  for (let i = 0; i < bt.length; i++) {
    const a = tape.startMs + bt[i];
    if (a <= toMs && a + step > fromMs) return false;
  }
  return true;
}

export type Candle = { t: number; o: number | null; h: number; l: number; c: number | null; v: number; d: number; dMin?: number; dMax?: number };

/** 1-Minuten-Kerzen aus dem Footprint (Hoch/Tief aus der Preisachse, Eröffnung/Schluss falls exportiert). */
export function minuteCandles(fp: Footprint): Candle[] {
  return fp.rows.map((r) => {
    let v = 0, b = 0;
    for (let k = 0; k < r[2].length; k++) { v += r[2][k]; b += r[3][k] ?? 0; }
    const c: Candle = { t: rowStart(fp, r), o: r[4] ?? null, h: rowHigh(r), l: r[1], c: r[5] ?? null, v, d: 2 * b - v };
    if (r[6] != null && r[7] != null) { c.dMin = r[6]; c.dMax = r[7]; }
    return c;
  });
}

// ------------------------------------------------------------------------------------------------ Profile
export type Profile = { lo: number; vol: number[]; buy: number[] };

export const emptyProfile = (): Profile => ({ lo: 0, vol: [], buy: [] });

function ensure(pf: Profile, lo: number, hi: number) {
  if (!pf.vol.length) { pf.lo = lo; pf.vol = new Array(hi - lo + 1).fill(0); pf.buy = new Array(hi - lo + 1).fill(0); return; }
  if (lo < pf.lo) { const pad = new Array(pf.lo - lo).fill(0); pf.vol = pad.concat(pf.vol); pf.buy = pad.slice().concat(pf.buy); pf.lo = lo; }
  const top = pf.lo + pf.vol.length - 1;
  if (hi > top) { const pad = new Array(hi - top).fill(0); pf.vol = pf.vol.concat(pad); pf.buy = pf.buy.concat(pad.slice()); }
}

export function addRow(pf: Profile, r: FpRow) {
  ensure(pf, r[1], rowHigh(r));
  const off = r[1] - pf.lo;
  for (let k = 0; k < r[2].length; k++) { pf.vol[off + k] += r[2][k]; pf.buy[off + k] += r[3][k] ?? 0; }
}

export function addTick(pf: Profile, p: number, v: number, s: number) {
  ensure(pf, p, p);
  pf.vol[p - pf.lo] += v;
  if (s > 0) pf.buy[p - pf.lo] += v;
}

export const profileVolume = (pf: Profile) => pf.vol.reduce((a, b) => a + b, 0);

export type ProfileAt = { profile: Profile; minutesUntil: number; partialTicks: number; partialKnown: boolean };

/**
 * Volumenprofil im Zeitraum [fromMs, toMs) mit Stand cursorMs: abgeschlossene Footprint-Minuten plus – nur wenn das Tape die
 * laufende Minute lückenlos als volle Ticks enthält – deren Ticks bis zum Cursor. Nichts nach dem Cursor, nichts erfunden.
 */
export function profileAt(fp: Footprint, tape: Tape | null, fromMs: number, toMs: number, cursorMs: number): ProfileAt {
  const pf = emptyProfile();
  const until = Math.min(toMs, cursorMs);
  const minuteEdge = Math.floor(until / MIN_MS) * MIN_MS; // Minuten [.., minuteEdge) sind abgeschlossen
  for (let i = firstRowAtOrAfter(fp, fromMs); i < fp.rows.length; i++) {
    const r = fp.rows[i], st = rowStart(fp, r);
    if (st + fp.stepMs > minuteEdge || st >= toMs) break;
    addRow(pf, r);
  }
  let partialTicks = 0, partialKnown = until <= minuteEdge;
  if (tape && until > minuteEdge && minuteEdge >= fromMs && tapeCovers(tape, minuteEdge, until)) {
    partialKnown = true;
    const t = tape.ticks;
    for (let i = ticksUpTo(tape, minuteEdge - 1); i < t.t.length; i++) {
      const abs = tape.startMs + t.t[i];
      if (abs > until) break;
      if (abs < minuteEdge) continue;
      addTick(pf, t.p[i], t.v[i], t.s[i]); partialTicks++;
    }
  }
  return { profile: pf, minutesUntil: minuteEdge, partialTicks, partialKnown };
}

// ------------------------------------------------------------------------------------------------ HVN-Perioden (study14.HvnState)
export const periodKey = (ms: number, tf: number) => Math.floor(Math.floor(ms / MIN_MS) / tf);
export const periodStart = (key: number, tf: number) => key * tf * MIN_MS;

export type Period = { key: number; startMs: number; endMs: number; profile: Profile; complete: boolean };
export type HvnZoneT = { key: number; thr: number; armedMs: number; a: number; b: number; poc: boolean; touchedMs: number | null; touchExact: boolean };
export type HvnState = { tf: number; periods: Period[]; zones: HvnZoneT[]; edgeMs: number };

/**
 * Perioden (an UTC-Epochenminuten ausgerichtet wie study14) bis zur Minutengrenze edgeMs: abgeschlossene Perioden liefern
 * HVN-Zonen je Schwelle, scharf ab Periodenende + 5 min; eine Zone ist verbraucht, sobald nach der Scharfschaltung ein Trade in
 * [unten, oben] stattfindet (Footprint je Minute exakt, Zeitpunkt minutengenau bzw. tickgenau, wenn das Tape die Minute voll enthält).
 */
export function hvnState(fp: Footprint, tape: Tape | null, tf: number, thrs: readonly number[], edgeMs: number): HvnState {
  const periods: Period[] = [];
  let cur: Period | null = null;
  for (const r of fp.rows) {
    const st = rowStart(fp, r);
    if (st + fp.stepMs > edgeMs) break;
    const k = periodKey(st, tf);
    if (!cur || cur.key !== k) {
      cur = { key: k, startMs: periodStart(k, tf), endMs: periodStart(k + 1, tf), profile: emptyProfile(), complete: false };
      periods.push(cur);
    }
    addRow(cur.profile, r);
  }
  for (const p of periods) p.complete = p.endMs <= edgeMs;
  const zones: HvnZoneT[] = [];
  for (const p of periods) {
    if (!p.complete || !p.profile.vol.length) continue;
    const armedMs = p.endMs + HVN.graceMin * MIN_MS;
    for (const th of thrs) for (const [a, b, poc] of hvnZones(p.profile.lo, p.profile.vol, th)) zones.push({ key: p.key, thr: th, armedMs, a, b, poc, touchedMs: null, touchExact: false });
  }
  if (zones.length) {
    for (const z of zones) {
      for (let i = firstRowAtOrAfter(fp, z.armedMs); i < fp.rows.length; i++) {
        const r = fp.rows[i], st = rowStart(fp, r);
        if (st + fp.stepMs > edgeMs) break;
        const q0 = Math.max(z.a, r[1]), q1 = Math.min(z.b, rowHigh(r));
        let hit = false;
        for (let q = q0; q <= q1; q++) if (r[2][q - r[1]] > 0) { hit = true; break; }
        if (!hit) continue;
        z.touchedMs = st;
        if (tape && tapeCovers(tape, st, st + fp.stepMs - 1)) {
          const t = tape.ticks;
          for (let j = ticksUpTo(tape, st - 1); j < t.t.length; j++) {
            const abs = tape.startMs + t.t[j];
            if (abs >= st + fp.stepMs) break;
            if (abs >= st && t.p[j] >= z.a && t.p[j] <= z.b) { z.touchedMs = abs; z.touchExact = true; break; }
          }
        }
        break;
      }
    }
  }
  return { tf, periods, zones, edgeMs };
}

/** Ergänzt Berührungen in der laufenden Minute [edgeMs, cursorMs] – nur wenn das Tape sie lückenlos enthält. */
export function touchPartial(st: HvnState, tape: Tape | null, cursorMs: number): HvnZoneT[] {
  if (!tape || cursorMs <= st.edgeMs || !tapeCovers(tape, st.edgeMs, cursorMs)) return st.zones;
  const t = tape.ticks, i0 = ticksUpTo(tape, st.edgeMs - 1), i1 = ticksUpTo(tape, cursorMs);
  return st.zones.map((z) => {
    if (z.touchedMs != null || z.armedMs > cursorMs) return z;
    for (let j = i0; j < i1; j++) {
      const abs = tape.startMs + t.t[j];
      if (abs >= Math.max(z.armedMs, st.edgeMs) && t.p[j] >= z.a && t.p[j] <= z.b) return { ...z, touchedMs: abs, touchExact: true };
    }
    return z;
  });
}

// ------------------------------------------------------------------------------------------------ Anzeige-Helfer
const ET_FMT = new Intl.DateTimeFormat("de-DE", { timeZone: "America/New_York", hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23" });

/** Uhrzeit New York (ET) „HH:MM:SS“ bzw. mit Millisekunden. */
export function etClock(ms: number, withMs = false): string {
  const s = ET_FMT.format(new Date(ms));
  return withMs ? `${s}.${String(((ms % 1000) + 1000) % 1000).padStart(3, "0")}` : s;
}

export const pxText = (ticks: number, tickSize: number) => (ticks * tickSize).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

export const REASON_LABEL: Record<string, string> = {
  stop: "Stop", target: "Ziel", flat_time: "Zeitausstieg", session_end: "Sessionende", be: "Break-even", stop_at_fill: "Stop am Fill",
};

export const CHECK_LABEL: Record<string, string> = {
  fillZeit: "Fill-Zeit", fillPreis: "Fill-Preis", ausstiegZeit: "Ausstiegszeit", ausstiegPreis: "Ausstiegspreis", grund: "Ausstiegsgrund",
  netto: "Netto", stopVerlauf: "Stoppverlauf", stopPfad: "Stopppfad (jede Stufe)", trailStruktur: "Trailing-Struktur (X1, eigene Swings)",
  engineEqualsStored: "Engine = gespeichertes Studienergebnis", tagGleichGespeichert: "Tag neu gerechnet = gespeicherter Studientag", ok: "Gesamt",
};

/** Glatte Achsenschritte (1/2/5 · 10^k) für min..max mit ungefähr n Teilstrichen. */
export function niceStep(span: number, n: number): number {
  if (!(span > 0) || n <= 0) return 1;
  const raw = span / n, p = Math.pow(10, Math.floor(Math.log10(raw))), f = raw / p;
  return (f < 1.5 ? 1 : f < 3.5 ? 2 : f < 7.5 ? 5 : 10) * p;
}

/** Zeitachsen-Schritt in ms (1 s … 1 h) für eine Spanne und ungefähr n Teilstriche. */
export function timeStep(spanMs: number, n: number): number {
  const steps = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200].map((s) => s * 1000);
  const raw = spanMs / Math.max(1, n);
  return steps.find((s) => s >= raw) ?? steps[steps.length - 1];
}

/** sess (optional, Studie 25): Session-Block ASIA/LONDON/NY bzw. "all".
 *  block: "all", ein Block-Label oder "cat:<Kategorie>" (Studie 25: ganze Kategorie WF bzw. GE).
 *  rule (optional, z. B. Studie 26): genau eine exportierte Regel bzw. "all". */
export type IndexFilter = { block: string; result: "all" | "win" | "loss"; sess?: string; rule?: string };

export function filterTrades(rows: GtIndexRow[], f: IndexFilter): GtIndexRow[] {
  const blockOk = (r: GtIndexRow) => f.block === "all" || (f.block.startsWith("cat:") ? r.cat === f.block.slice(4) : r.block === f.block);
  return rows.filter((r) => blockOk(r) && (f.result === "all" || (f.result === "win" ? r.netS1G > 0 : r.netS1G <= 0))
    && (f.sess == null || f.sess === "all" || r.sess === f.sess)
    && (f.rule == null || f.rule === "all" || r.rule === f.rule));
}

/** Regeln des Index in Export-Reihenfolge. */
export function indexRules(rows: GtIndexRow[]): string[] {
  return [...new Set(rows.map((r) => r.rule))];
}

/** Kurzname einer Regel fürs Auswahlfeld: Studienpräfix weg, Teile mit „·“ ("S26|ANY|TREND|0.4|POS|R2" → "ANY · TREND · 0.4 · POS · R2"). */
export function ruleLabel(rule: string): string {
  return rule.replace(/^S\d+[A-Z]?\|/, "").split("|").join(" · ");
}

/** Studie 25: Index mit Kategorien WF/GE (dort zeigt die Kategorie das Doppel an, nicht die Regel). */
export function isWfGe(rows: GtIndexRow[]): boolean {
  const cats = indexCats(rows);
  return cats.length > 0 && cats.every((c) => c === "WF" || c === "GE");
}

/** Gibt es Einstiege, die unter mehreren Regeln exportiert sind (gleicher Tag und Entscheidungszeitpunkt)? */
export function hasSharedEntries(rows: GtIndexRow[]): boolean {
  const seen = new Map<string, string>();
  for (const r of rows) {
    if (r.decisionMs == null) continue;
    const k = `${r.day}|${r.decisionMs}`, prev = seen.get(k);
    if (prev != null && prev !== r.rule) return true;
    seen.set(k, r.rule);
  }
  return false;
}

/** Hinweis, wenn die Liste Trades mehrerer Varianten mischt (sonst null).
 *  Studie 25 (Kategorien WF/GE): beide Kategorien sichtbar → dasselbe Ereignis steht doppelt.
 *  Andere Exporte (z. B. Studie 26): derselbe Einstieg unter mehreren Regeln sichtbar (anderer Ausstieg) → mehrfach in Liste und Σ.
 *  Im Walk-Forward wechselt die Regel je Fenster ohne gemeinsame Einstiege; das löst keinen Hinweis aus. */
export function mixedNote(all: GtIndexRow[], visible: GtIndexRow[], f: IndexFilter): string | null {
  if (isWfGe(all)) {
    return indexCats(all).length > 1 && f.block === "all"
      ? "Walk-Forward und Grundeinstellung gemischt: Trades aus beiden Kategorien stehen doppelt in der Liste und zählen doppelt in der Σ."
      : null;
  }
  if (!hasSharedEntries(visible)) return null;
  const n = new Set(visible.map((r) => r.rule)).size;
  return `${n} Regeln gemischt: gleiche Einstiege mit anderem Ausstieg stehen mehrfach in der Liste und zählen mehrfach in der Σ. Oben eine Regel wählen.`;
}

export function indexBlocks(rows: GtIndexRow[]): string[] {
  return [...new Set(rows.map((r) => r.block))];
}

/** Kategorien des Index (Studie 25): WF = Walk-Forward-OOS + Robustheit/Stress, GE = alle Trades der Grundeinstellung.
 *  Dasselbe Ereignis kann in beiden stehen (eigene ID je Kategorie). Ältere Exporte ohne cat → leer. */
export const CAT_LABEL: Record<string, string> = { WF: "Walk-Forward (OOS + Robustheit/Stress)", GE: "Grundeinstellung (alle Trades)" };

export function indexCats(rows: GtIndexRow[]): string[] {
  const order = ["WF", "GE"], have = new Set(rows.map((r) => r.cat).filter((c): c is string => !!c));
  return [...order.filter((c) => have.has(c)), ...[...have].filter((c) => !order.includes(c)).sort()];
}

/** Session-Blöcke des Index in fester Reihenfolge (nur Exporte mit sess, sonst leer). */
export function indexSessions(rows: GtIndexRow[]): string[] {
  const order = ["ASIA", "LONDON", "NY"], have = new Set(rows.map((r) => r.sess).filter((s): s is string => !!s));
  return [...order.filter((s) => have.has(s)), ...[...have].filter((s) => !order.includes(s)).sort()];
}

export function neighbours(rows: GtIndexRow[], id: string | null): { prev: string | null; next: string | null } {
  const i = id == null ? -1 : rows.findIndex((r) => r.id === id);
  return { prev: i > 0 ? rows[i - 1].id : null, next: i >= 0 && i < rows.length - 1 ? rows[i + 1].id : rows.length && i < 0 ? rows[0].id : null };
}

/** Stoppkurs zum Zeitpunkt ms (Stufenfunktion des Stoppverlaufs; vor dem Fill null). */
export function stopAt(ex: GtExecution, ms: number): number | null {
  if (ms < ex.fillTs) return null;
  let s: number | null = null;
  for (const [t, px] of ex.stopPath) if (t <= ms) s = px;
  return s;
}
