// PROJECT NEXUS – Sitzungsfenster dekodieren, im Blind Replay anhängen und am Cursor kausal abschneiden (ohne React, node --test).
//
// Draht-Format (Server: NexusInstrument.WriteWindow): je Gruppe {"i0","len", Spalte: [Basis, d1, d2, …]}. Basis = absoluter Vorwert
// (bei Preisspalten o/h/l/c inklusive Blind-Preisversatz). Zeiten relativ zum Sitzungsbeginn: Mikrobalken s in Sekunden,
// 4RxV t0/t1 in ms. Preise in Ticks; Zellpreise p relativ zum Tief ihres Mikrobalkens.
//
// Kausalität durch Konstruktion: prefixAt(session, T) liefert nur Sichten (subarray) auf das, was beim Cursor T bekannt ist:
//   Mikrobalken s mit s + 1 ≤ T (alle Trades vor T), abgeschlossene 4RxV-Kerzen mit Bruchtrade t1 < T, Laufzustände mit s + 1 ≤ T.
// Alles Spätere ist in der Sicht nicht erreichbar – sämtliche Anzeigen (auch die Achsen-Autoskalierung) rechnen nur auf dieser Sicht.

export const SEC_COLS = ["s", "o", "h", "l", "c", "v", "d", "n"] as const;
export const CELL_COLS = ["p", "b", "a"] as const;
export const RX_COLS = ["t0", "t1", "o", "h", "l", "c", "v", "d", "dn", "dx"] as const;
export const RXL_COLS = ["s", "k", "t0", "o", "h", "l", "c", "v", "d", "dn", "dx"] as const;
const PRICE = new Set(["o", "h", "l", "c"]);

export class NexusDataError extends Error {}

/** Wachsende Spalten (Int32) einer Gruppe; gültig sind die ersten `len` Einträge. */
export interface Store { names: readonly string[]; cols: Record<string, Int32Array>; len: number }

export interface PriorCtx { available: boolean; note: string | null; rthHigh?: number; rthLow?: number; rthClose?: number; poc?: number; vah?: number; val?: number }
export interface DailyCtx { n: number; o: number[]; h: number[]; l: number[]; c: number[]; v: number[]; d: number[] }
export interface InstrumentCtx { tickSize: number; prior: PriorCtx; daily: DailyCtx }
export type Context = Record<string, InstrumentCtx>;

export interface Instrument {
  name: string; tickSize: number;
  sec: Store; cell: Store;
  /** cellStart[i] = Zellen vor Mikrobalken i (gültig bis Index sec.len). */
  cellStart: Int32Array;
  rx: Record<string, Store>; rxl: Record<string, Store>;
}

export interface Session {
  mode: "lab" | "blind";
  id: string | null; runId: string | null;
  /** Nur im Lab (und nach dem Aufdecken) – im Blind-Fenster nie vorhanden. */
  day: string | null; weekday: string | null; anchorUtcMs: number | null;
  sessionLenMs: number; rthOpenMs: number; rthCloseMs: number; orMinutes: number; ibMinutes: number; scales: number[];
  /** Geladener Horizont: Lab = toMs des Fensters, Blind = vom Server gewährter Cursor. */
  cursorMs: number;
  names: string[];
  instruments: Record<string, Instrument>;
  context: Context | null;
  /** Steigt bei jedem angehängten Fenster (für Memo-Schlüssel). */
  version: number;
}

const isInt = (x: unknown): x is number => typeof x === "number" && Number.isInteger(x);
const obj = (x: unknown, what: string): Record<string, unknown> => {
  if (!x || typeof x !== "object" || Array.isArray(x)) throw new NexusDataError(`${what}: Objekt erwartet`);
  return x as Record<string, unknown>;
};
const intField = (o: Record<string, unknown>, k: string, what: string): number => {
  const v = o[k];
  if (!isInt(v)) throw new NexusDataError(`${what}.${k}: ganze Zahl erwartet`);
  return v;
};

export function newStore(names: readonly string[], cap = 16): Store {
  const cols: Record<string, Int32Array> = {};
  for (const n of names) cols[n] = new Int32Array(Math.max(16, cap));
  return { names, cols, len: 0 };
}

function reserve(st: Store, need: number): void {
  const cap = st.cols[st.names[0]].length;
  if (need <= cap) return;
  let nc = cap;
  while (nc < need) nc *= 2;
  for (const n of st.names) {
    const a = new Int32Array(nc);
    a.set(st.cols[n].subarray(0, st.len));
    st.cols[n] = a;
  }
}

/** Eine Draht-Gruppe an eine Spaltengruppe anhängen (i0 ≤ len; ab i0 wird überschrieben). Prüft Basis und Längen. */
export function applyGroup(st: Store, g: unknown, what: string): { i0: number; len: number } {
  const w = obj(g, what);
  const i0 = intField(w, "i0", what), len = intField(w, "len", what);
  if (i0 < 0 || len < 0) throw new NexusDataError(`${what}: i0/len negativ`);
  if (i0 > st.len) throw new NexusDataError(`${what}: Lücke im Fenster (i0 ${i0} > ${st.len})`);
  for (const n of st.names) {
    const a = w[n];
    if (!Array.isArray(a) || a.length !== len + 1) throw new NexusDataError(`${what}.${n}: Länge passt nicht`);
    const base = a[0];
    if (!isInt(base)) throw new NexusDataError(`${what}.${n}: Basis keine ganze Zahl`);
    if (i0 > 0 ? st.cols[n][i0 - 1] !== base : !PRICE.has(n) && base !== 0)
      throw new NexusDataError(`${what}.${n}: Basis passt nicht zum bisherigen Stand`);
  }
  reserve(st, i0 + len);
  for (const n of st.names) {
    const a = w[n] as unknown[], c = st.cols[n];
    let acc = a[0] as number;
    for (let j = 1; j <= len; j++) {
      const d = a[j];
      if (!isInt(d)) throw new NexusDataError(`${what}.${n}: Wert keine ganze Zahl`);
      acc += d;
      c[i0 + j - 1] = acc;
    }
  }
  st.len = i0 + len;
  return { i0, len };
}

function applyInstrument(prev: Instrument | null, name: string, wire: unknown, scales: number[]): Instrument {
  const o = obj(wire, name);
  const tickSize = Number(o.tickSize);
  if (!(tickSize > 0)) throw new NexusDataError(`${name}: Tickgröße fehlt`);
  if (prev && prev.tickSize !== tickSize) throw new NexusDataError(`${name}: Tickgröße geändert`);
  const ins: Instrument = prev ?? {
    name, tickSize, sec: newStore(SEC_COLS), cell: newStore(CELL_COLS), cellStart: new Int32Array(17), rx: {}, rxl: {},
  };
  const g = applyGroup(ins.sec, o.sec, `${name}.sec`);
  if (ins.cellStart.length < ins.sec.len + 1) {
    let nc = ins.cellStart.length;
    while (nc < ins.sec.len + 1) nc *= 2;
    const a = new Int32Array(nc);
    a.set(ins.cellStart.subarray(0, g.i0 + 1));
    ins.cellStart = a;
  }
  const n = ins.sec.cols.n, cs = ins.cellStart;
  for (let i = g.i0; i < ins.sec.len; i++) {
    if (n[i] < 0) throw new NexusDataError(`${name}.sec.n: negativ`);
    cs[i + 1] = cs[i] + n[i];
  }
  applyGroup(ins.cell, o.cell, `${name}.cell`);
  if (cs[ins.sec.len] !== ins.cell.len) throw new NexusDataError(`${name}: Zellenzahl passt nicht zu den Mikrobalken`);
  const rx = obj(o.rx, `${name}.rx`), rxl = obj(o.rxl, `${name}.rxl`);
  for (const sc of scales) {
    const k = String(sc);
    if (!ins.rx[k]) ins.rx[k] = newStore(RX_COLS);
    if (!ins.rxl[k]) ins.rxl[k] = newStore(RXL_COLS);
    applyGroup(ins.rx[k], rx[k], `${name}.rx.${k}`);
    applyGroup(ins.rxl[k], rxl[k], `${name}.rxl.${k}`);
    if (ins.rxl[k].len !== ins.sec.len) throw new NexusDataError(`${name}: 4RxV-Laufzeilen passen nicht zu den Mikrobalken`);
  }
  return ins;
}

function parseContext(x: unknown): Context | null {
  if (x == null) return null;
  const o = obj(x, "context");
  const out: Context = {};
  for (const [name, v] of Object.entries(o)) {
    if (!v || typeof v !== "object" || Array.isArray(v)) continue;          // z. B. "schema"
    const c = v as Record<string, unknown>;
    const prior = obj(c.prior ?? { available: false, note: null }, `context.${name}.prior`) as unknown as PriorCtx;
    const dl = obj(c.daily ?? { n: 0, o: [], h: [], l: [], c: [], v: [], d: [] }, `context.${name}.daily`);
    const arr = (k: string): number[] => (Array.isArray(dl[k]) ? (dl[k] as unknown[]).map(Number) : []);
    const daily: DailyCtx = { n: Number(dl.n ?? 0), o: arr("o"), h: arr("h"), l: arr("l"), c: arr("c"), v: arr("v"), d: arr("d") };
    if ([daily.o, daily.h, daily.l, daily.c].some((a) => a.length !== daily.n)) throw new NexusDataError(`context.${name}.daily: Längen`);
    out[name] = { tickSize: Number(c.tickSize), prior: { ...prior, available: prior.available === true }, daily };
  }
  return out;
}

const str = (x: unknown): string | null => (typeof x === "string" ? x : null);

/**
 * Fenster anwenden: fromMs = 0 → neu aufbauen; sonst an den bisherigen Stand anhängen (Blind Replay: Daten zwischen altem und
 * neuem Cursor). Wirft NexusDataError bei Lücke oder Widerspruch – der Aufrufer lädt dann das ganze Fenster neu.
 */
export function applyWindow(prev: Session | null, wire: unknown): Session {
  const w = obj(wire, "Fenster");
  const fromMs = intField(w, "fromMs", "Fenster"), toMs = intField(w, "toMs", "Fenster");
  const mode = w.mode === "blind" ? "blind" : "lab";
  const scales = Array.isArray(w.scales) ? (w.scales as unknown[]).map(Number) : [];
  const fresh = fromMs === 0 || !prev;
  if (!fresh) {
    if (prev.mode !== mode || prev.runId !== str(w.runId) || prev.id !== str(w.id)) throw new NexusDataError("Fenster gehört zu einem anderen Lauf");
    if (fromMs > prev.cursorMs) throw new NexusDataError(`Lücke: Fenster ab ${fromMs} ms, Stand ${prev.cursorMs} ms`);
  } else if (fromMs !== 0) throw new NexusDataError("Erstes Fenster muss bei 0 beginnen");
  const insWire = obj(w.instruments, "instruments");
  const names = fresh ? Object.keys(insWire) : prev.names;
  const instruments: Record<string, Instrument> = fresh ? {} : prev.instruments;
  for (const name of names) instruments[name] = applyInstrument(fresh ? null : prev.instruments[name], name, insWire[name], scales);
  const base = fresh
    ? {
        mode, id: str(w.id), runId: str(w.runId), day: str(w.day), weekday: str(w.weekday),
        anchorUtcMs: isInt(w.anchorUtcMs) ? w.anchorUtcMs : null,
        sessionLenMs: intField(w, "sessionLenMs", "Fenster"), rthOpenMs: intField(w, "rthOpenMs", "Fenster"),
        rthCloseMs: intField(w, "rthCloseMs", "Fenster"), orMinutes: Number(w.orMinutes ?? 15), ibMinutes: Number(w.ibMinutes ?? 60),
        scales, names, instruments, context: parseContext(w.context), version: 0,
      }
    : prev;
  return { ...base, instruments, cursorMs: Math.max(toMs, fresh ? 0 : prev.cursorMs), version: (prev?.version ?? 0) + 1 } as Session;
}

// ------------------------------------------------------------------------------------------------ Kausale Sicht

/** Spaltensicht (subarray, keine Kopie) mit `len` gültigen Zeilen. */
export interface Cols { len: number; c: Record<string, Int32Array> }
export interface InstrumentView {
  name: string; tickSize: number;
  sec: Cols; cell: Cols; cellStart: Int32Array;
  rx: Record<string, Cols>; rxl: Record<string, Cols>;
}
export interface SessionView {
  cursorMs: number; sessionLenMs: number; rthOpenMs: number; rthCloseMs: number; orMinutes: number; ibMinutes: number;
  scales: number[]; names: string[]; instruments: Record<string, InstrumentView>; context: Context | null;
}

/** Erster Index i < n mit a[i] ≥ x (a aufsteigend). */
export function lowerBound(a: Int32Array, n: number, x: number): number {
  let lo = 0, hi = n;
  while (lo < hi) {
    const m = (lo + hi) >>> 1;
    if (a[m] < x) lo = m + 1; else hi = m;
  }
  return lo;
}

/** Cursor auf volle Sekunden, nie hinter den geladenen Horizont (Blind: gewährter Cursor) und nie hinter das Sitzungsende. */
export function clampCursor(s: Pick<Session, "cursorMs" | "sessionLenMs">, cursorMs: number): number {
  const t = Math.floor(Math.max(0, cursorMs) / 1000) * 1000;
  return Math.min(t, s.cursorMs, s.sessionLenMs);
}

function view(st: Store, n: number): Cols {
  const c: Record<string, Int32Array> = {};
  for (const k of st.names) c[k] = st.cols[k].subarray(0, n);
  return { len: n, c };
}

/** Zeilenzahlen, die beim Cursor bekannt sind (dieselben Regeln wie der Server). */
export function knownCounts(ins: Instrument, cursorMs: number): { nSec: number; nRx: Record<string, number>; nRxl: Record<string, number> } {
  const sec = cursorMs / 1000;
  const nSec = lowerBound(ins.sec.cols.s, ins.sec.len, sec);
  const nRx: Record<string, number> = {}, nRxl: Record<string, number> = {};
  for (const k of Object.keys(ins.rx)) {
    nRx[k] = lowerBound(ins.rx[k].cols.t1, ins.rx[k].len, cursorMs);
    nRxl[k] = lowerBound(ins.rxl[k].cols.s, ins.rxl[k].len, sec);
  }
  return { nSec, nRx, nRxl };
}

export function instrumentAt(ins: Instrument, cursorMs: number): InstrumentView {
  const k = knownCounts(ins, cursorMs);
  const rx: Record<string, Cols> = {}, rxl: Record<string, Cols> = {};
  for (const sc of Object.keys(ins.rx)) {
    rx[sc] = view(ins.rx[sc], k.nRx[sc]);
    rxl[sc] = view(ins.rxl[sc], k.nRxl[sc]);
  }
  return {
    name: ins.name, tickSize: ins.tickSize, sec: view(ins.sec, k.nSec),
    cell: view(ins.cell, ins.cellStart[k.nSec]), cellStart: ins.cellStart.subarray(0, k.nSec + 1), rx, rxl,
  };
}

/** Kausale Sicht der Sitzung beim Cursor (volle Sekunden). */
export function prefixAt(s: Session, cursorMs: number): SessionView {
  const T = clampCursor(s, cursorMs);
  const instruments: Record<string, InstrumentView> = {};
  for (const n of s.names) instruments[n] = instrumentAt(s.instruments[n], T);
  return {
    cursorMs: T, sessionLenMs: s.sessionLenMs, rthOpenMs: s.rthOpenMs, rthCloseMs: s.rthCloseMs, orMinutes: s.orMinutes,
    ibMinutes: s.ibMinutes, scales: s.scales, names: s.names, instruments, context: s.context,
  };
}
