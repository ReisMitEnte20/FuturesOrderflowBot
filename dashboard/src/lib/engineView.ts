// Engine-Ansicht (Studie 26 ff.): reine, kausale Rechenfunktionen fuer die Darstellung wie in den Engine-GIFs – alle
// Kontextebenen gleichzeitig, 4RxV-Kerze mit live mitlaufendem Delta/Min/Max, Live-Pruefung des Delta-Flips, Phasen und
// Bildplan. Alles nur aus Daten bis zum Cursor (kein Lookahead). Forschung, nur lesen, keine Orders.
import { MIN_MS, minuteCandles, type Candle, type GtTrade, type RangeBar, type Tape } from "./genesisTrades.ts";
import { gridOf, RX_GRID } from "./rangeBarsReplay.ts";

export type EvCtx = {
  vwap1m: [number, number][];                       // [Minutenbeginn, VWAP nach dem letzten Trade der Minute]
  vwap1s?: { t0Ms: number; v: (number | null)[] };  // VWAP nach jeder vollen Sekunde ab t0Ms (Index s = Sekunde (s, s+1])
  kinds: string[]; rthStartMs: number; rthEndMs: number; bubbleThr: number;
};
export type EvFlip = { q: number; mode: string; qf: number; level: number; xmin: number; xk: number };
export type EvTrade = GtTrade & {
  ctx?: EvCtx;
  setup?: NonNullable<GtTrade["setup"]> & { flip?: EvFlip; share?: { above: number; below: number; minutes: number }; poc?: number | null };
  levels: { label: string; px: number; fromMs?: number; kind?: string }[];
  zones?: { label: string; lo: number; hi: number; fromMs?: number; toMs?: number; kind?: string }[];
};

export const KIND_COLOR: Record<string, string> = {
  SETUP: "#9887ef", PD: "#c9a227", ON: "#9a9a9a", PW: "#b07cd8", VWAP: "#e76624", H1440: "#2f6fb5", H240: "#3b8fd6",
  H60: "#3f9f9f", H30: "#4cb3a6", H15: "#58c2ab", LVN: "#b45a5a",
};
export const KIND_NAME: Record<string, string> = {
  PD: "Vortag", ON: "Overnight", PW: "Vorwoche", VWAP: "VWAP", H1440: "HVN 1 Tag", H240: "HVN 4 h", H60: "HVN 60 min",
  H30: "HVN 30 min", H15: "HVN 15 min", LVN: "LVN",
};

// ------------------------------------------------------------------------------------------------ Phasen
export type PhaseKey = "start" | "retest" | "absorption" | "flip" | "fill" | "exit" | "end";
export type Phase = { key: PhaseKey; label: string; ms: number };

export function phases(tr: EvTrade): Phase[] {
  const su = tr.setup, ex = tr.execution;
  const first = su ? su.retestMs : ex.decisionTs;
  const out: Phase[] = [{ key: "start", label: "Start", ms: Math.max(tr.tape.startMs, first - 3 * MIN_MS) }];
  if (su) {
    out.push({ key: "retest", label: "Retest", ms: su.retestMs });
    out.push({ key: "absorption", label: "Absorption", ms: su.absorptionMs });
  }
  out.push({ key: "flip", label: "Delta-Flip", ms: ex.decisionTs });
  out.push({ key: "fill", label: "Fill", ms: ex.fillTs });
  out.push({ key: "exit", label: "Ausstieg", ms: ex.exitTs });
  out.push({ key: "end", label: "Ende", ms: Math.min(tr.tape.endMs, ex.exitTs + 2 * MIN_MS) });
  return out;
}

// ------------------------------------------------------------------------------------------------ VWAP
/** VWAP zum Cursor: Stand der letzten vollen Sekunde (vwap1s), sonst der letzten vollen Minute; vor 09:30 null. */
export function vwapAt(tr: EvTrade, ms: number): number | null {
  const c = tr.ctx;
  if (!c || ms < c.rthStartMs) return null;
  if (c.vwap1s) {
    const i = Math.floor((ms - c.vwap1s.t0Ms) / 1000) - 1;
    if (i >= 0 && i < c.vwap1s.v.length) return c.vwap1s.v[i];
  }
  let v: number | null = null;
  for (const [m, x] of c.vwap1m) { if (m + MIN_MS <= ms) v = x; else break; }
  return v;
}

/** VWAP-Linie im Zeitraum [from, min(to, ms)]: Sekundenwerte bei kurzen Spannen, sonst Minutenwerte (jeweils nach Abschluss). */
export function vwapLine(tr: EvTrade, from: number, to: number, ms: number): [number, number][] {
  const c = tr.ctx; if (!c) return [];
  const lim = Math.min(to, ms), pts: [number, number][] = [];
  if (c.vwap1s && to - from <= 20 * MIN_MS) {
    const { t0Ms, v } = c.vwap1s;
    const step = to - from > 8 * MIN_MS ? 5 : 1;
    for (let s = Math.max(0, Math.floor((from - t0Ms) / 1000)); s < v.length; s += step) {
      const tEnd = t0Ms + (s + 1) * 1000;
      if (tEnd > lim) break;
      const x = v[s]; if (x != null) pts.push([tEnd, x]);
    }
  } else {
    for (const [m, x] of c.vwap1m) { const e = m + MIN_MS; if (e < from) continue; if (e > lim) break; pts.push([e, x]); }
  }
  const live = vwapAt(tr, ms);
  if (live != null && ms >= from && ms <= to) pts.push([ms, live]);
  return pts;
}

// ------------------------------------------------------------------------------------------------ Minutenkerzen zum Cursor
/** Bucket überlappt [a, b] → Tape dort nicht vollständig als volle Ticks. */
export function tapeFullBetween(tape: Tape, a: number, b: number): boolean {
  const bt = tape.buckets.t, step = tape.buckets.stepMs ?? 1000;
  for (let i = 0; i < bt.length; i++) {
    const s = tape.startMs + bt[i];
    if (s <= b && s + step > a) return false;
  }
  return a >= tape.startMs && b <= tape.endMs;
}

/** Abgeschlossene 1-min-Kerzen bis ms plus laufende Minute aus vollen Ticks (nur wenn lückenlos bekannt). */
export function candlesAt(tr: EvTrade, ms: number, all?: Candle[]): Candle[] {
  const cs = (all ?? minuteCandles(tr.fp)).filter((c) => c.t + MIN_MS <= ms);
  const m0 = Math.floor(ms / MIN_MS) * MIN_MS;
  if (ms > m0 && tapeFullBetween(tr.tape, m0, ms)) {
    const tk = tr.tape.ticks; let o: number | null = null, h = -Infinity, l = Infinity, c = 0, v = 0, d = 0, run = 0, mn = 0, mx = 0;
    for (let i = 0; i < tk.t.length; i++) {
      const t = tr.tape.startMs + tk.t[i]; if (t < m0) continue; if (t > ms) break;
      const p = tk.p[i]; if (o == null) o = p; h = Math.max(h, p); l = Math.min(l, p); c = p; v += tk.v[i]; d += tk.s[i] * tk.v[i];
      run += tk.s[i] * tk.v[i]; mn = Math.min(mn, run); mx = Math.max(mx, run);
    }
    if (o != null) cs.push({ t: m0, o, h, l, c, v, d, dMin: mn, dMax: mx });
  }
  return cs;
}

// ------------------------------------------------------------------------------------------------ Live-Flip
export type FlipLive = {
  state: "vor" | "wartet" | "laeuft" | "ausgeloest" | "danach";
  bar: number | null;            // Index in rangeBars
  b: number | null;              // Kerzennummer
  x: number; xmin: number; xmax: number;   // echte Deltawerte der laufenden Kerze bis ms (Long: x = Delta)
  green: boolean; okMin: boolean; okDelta: boolean; okGreen: boolean;
  qf: number; level: number; exact: boolean;
};

/** Laufender Zustand der Flip-Kerze(n) a+1..g zum Cursor, aus vollen Ticks. Schwellen Q/F gelten fuer die Flip-Kerze g. */
export function flipLive(tr: EvTrade, ms: number): FlipLive | null {
  const su = tr.setup, rb = tr.rangeBars, f = su?.flip;
  if (!su || !rb || !f) return null;
  const side = tr.side, base: FlipLive = {
    state: "vor", bar: null, b: null, x: 0, xmin: 0, xmax: 0, green: false, okMin: false, okDelta: false, okGreen: false,
    qf: f.qf, level: f.level, exact: true,
  };
  if (ms < su.absorptionMs) return base;
  if (ms > tr.execution.decisionTs) return { ...base, state: "danach" };
  let k = -1;
  for (let i = 0; i < rb.length; i++) if (rb[i].b > su.a && rb[i].b <= su.g && rb[i].t0Ms <= ms) k = i;
  if (k < 0) return { ...base, state: "wartet" };
  const bar: RangeBar = rb[k], tk = tr.tape.ticks, rel = ms - tr.tape.startMs;
  let run = 0, mn = Infinity, mx = -Infinity, last: number | null = null, n = 0;
  for (let i = bar.tk[0]; i < bar.tk[1] && i < tk.t.length; i++) {
    if (tk.t[i] > rel) break;
    run += tk.s[i] * tk.v[i]; mn = Math.min(mn, run); mx = Math.max(mx, run); last = tk.p[i]; n++;
  }
  const exact = bar.bk[1] <= bar.bk[0];            // keine Buckets in dieser Kerze
  if (!n) return { ...base, state: "laeuft", bar: k, b: bar.b, exact };
  const green = side * (gridOf(last as number, RX_GRID) - bar.o) > 0;
  const xn = side * run, xminN = side > 0 ? mn : -mx;  // normiert: Long = Delta, Short = −Delta
  const okMin = xminN <= -f.qf, okDelta = xn >= f.level, okGreen = green;
  const fired = ms >= tr.execution.decisionTs && bar.b === su.g;
  return {
    state: fired ? "ausgeloest" : "laeuft", bar: k, b: bar.b, x: run, xmin: mn, xmax: mx, green, okMin, okDelta, okGreen,
    qf: f.qf, level: f.level, exact,
  };
}

// ------------------------------------------------------------------------------------------------ Tempo / Bildplan
export type Frame = { ms: number; dur: number };

/** Bildfolge wie in den Engine-GIFs: schnell bis zum Retest, langsam durch Absorption und Flip (Tick fuer Tick), Halt an den
 *  Phasen, Trade im Zeitraffer, Ausstieg Tick fuer Tick, Schlussbild. */
export function framePlan(tr: EvTrade): Frame[] {
  const ph = Object.fromEntries(phases(tr).map((p) => [p.key, p.ms])) as Record<PhaseKey, number>;
  const ex = tr.execution, out: Frame[] = [];
  const lin = (a: number, b: number, n: number, dur: number) => { for (let i = 0; i < n; i++) out.push({ ms: Math.round(a + ((b - a) * i) / n), dur }); };
  const rt = ph.retest ?? ex.decisionTs - MIN_MS, ab = ph.absorption ?? rt;
  lin(ph.start, rt, 10, 140);
  out.push({ ms: rt, dur: 1400 });
  lin(rt, ab, 14, 120);
  out.push({ ms: ab, dur: 1600 });
  // Flip-Kerze(n): volle Ticks zwischen Absorptionsschluss und Entscheidung, hoechstens 40 Bilder
  const tk = tr.tape.ticks, rel0 = ab - tr.tape.startMs, rel1 = ex.decisionTs - tr.tape.startMs, ts: number[] = [];
  for (let i = 0; i < tk.t.length; i++) if (tk.t[i] > rel0 && tk.t[i] <= rel1) ts.push(tr.tape.startMs + tk.t[i]);
  const pick = ts.length > 40 ? Array.from({ length: 40 }, (_, i) => ts[Math.round((i * (ts.length - 1)) / 39)]) : ts;
  for (const t of pick) out.push({ ms: t, dur: 110 });
  out.push({ ms: ex.decisionTs, dur: 2600 });
  out.push({ ms: ex.fillTs, dur: 1800 });
  lin(ex.fillTs, ex.exitTs, 30, 120);
  out.push({ ms: ex.exitTs, dur: 2200 });
  out.push({ ms: ph.end, dur: 6000 });
  return out.filter((f, i, a) => i === 0 || f.ms >= a[i - 1].ms);
}

/** Abspieltempo „wie GIF“ (Faktor Echtzeit) am Cursor: Zeitlupe um den Flip, schnell davor und waehrend des Trades. */
export function autoSpeed(tr: EvTrade, ms: number): number {
  const su = tr.setup, ex = tr.execution;
  if (Math.abs(ms - ex.decisionTs) <= 5000) return 1;
  if (su && ms >= su.absorptionMs && ms < ex.decisionTs) return 4;
  if (su && ms >= su.retestMs && ms < su.absorptionMs) return 12;
  if (ms >= ex.fillTs && ms < ex.exitTs) return Math.max(10, (ex.exitTs - ex.fillTs) / 20000);
  return 40;
}

// ------------------------------------------------------------------------------------------------ Ansicht
export type EvView = { from: number; to: number; follow: boolean };

export function defaultView(tr: EvTrade): EvView {
  const ph = phases(tr), a = ph[0].ms, e = tr.execution.exitTs;
  return { from: a - 12 * MIN_MS, to: Math.max(e + 6 * MIN_MS, a + 30 * MIN_MS), follow: false };
}

/** Zoom um den Anker (ms) mit Faktor (>1 = herauszoomen); Spanne 2 min … 8 h. */
export function zoomView(v: EvView, anchor: number, factor: number): EvView {
  const span = Math.min(8 * 60 * MIN_MS, Math.max(2 * MIN_MS, (v.to - v.from) * factor));
  const r = (anchor - v.from) / Math.max(1, v.to - v.from);
  return { from: Math.round(anchor - r * span), to: Math.round(anchor - r * span + span), follow: false };
}

export const panView = (v: EvView, dMs: number): EvView => ({ from: Math.round(v.from + dMs), to: Math.round(v.to + dMs), follow: false });

/** Folgt der Cursor, bleibt er im rechten Drittel sichtbar. */
export function followView(v: EvView, ms: number): EvView {
  const span = v.to - v.from;
  if (ms > v.from + 0.75 * span || ms < v.from) return { ...v, from: Math.round(ms - 0.6 * span), to: Math.round(ms + 0.4 * span) };
  return v;
}

export const signedDe = (n: number) => `${n > 0 ? "+" : n < 0 ? "−" : "±"}${Math.abs(Math.round(n)).toLocaleString("de-DE")}`;

// ------------------------------------------------------------------------------------------------ Kennzahlen der Regel
const usd = (x: number) => `${x >= 0 ? "+" : "−"}${Math.abs(x).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })} USD`;

/** Kennzahlen der exportierten Trades derselben Regel (nur exportierte Forschungs-Trades, keine reservierten Daten). */
export function ruleSummary(all: { id: string; day: string; rule: string; block: string; netS1G: number }[], rule: string, id: string): string[] {
  const rs = all.filter((r) => r.rule === rule);
  if (!rs.length) return [];
  const net = rs.reduce((a, r) => a + r.netS1G, 0), win = rs.filter((r) => r.netS1G > 0);
  const gp = win.reduce((a, r) => a + r.netS1G, 0), gl = -rs.filter((r) => r.netS1G < 0).reduce((a, r) => a + r.netS1G, 0);
  const pos = rs.findIndex((r) => r.id === id) + 1, blocks = [...new Set(rs.map((r) => r.block))].join(" + ");
  const days = rs.map((r) => r.day).sort();
  return [
    `Regel: ${rs.length} exportierte Trades (${blocks}, ${days[0]} … ${days[days.length - 1]})`,
    `Netto S1G ${usd(net)} · PF ${gl > 0 ? (gp / gl).toFixed(2).replace(".", ",") : "–"} · Treffer ${Math.round((100 * win.length) / rs.length)} %`,
    pos ? `dieser Trade: Nr. ${pos} von ${rs.length}` : "",
    "1 Kontrakt MNQ · Kosten/Tickwert aus config/ · nur lesen",
  ].filter(Boolean);
}
