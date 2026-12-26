// PROJECT NEXUS – Referenz-Encoder des Server-Fensters (C#: NexusInstrument.WriteWindow / NexusLabService.WindowJson) für
// tests/nexus.test.mjs und scripts/nexusCausality.mjs. Dieselben „bekannt bei“-Regeln wie der Server:
//   Mikrobalken s bekannt, wenn s + 1 ≤ T; 4RxV-Kerze abgeschlossen, wenn Bruchtrade t1 < T; Laufzeile s bekannt, wenn s + 1 ≤ T.
// Paketformat (research/nexus/session_export.py): je Spalte Deltas ab 0 (Kumulieren ergibt die absoluten Werte).

export const PRICE = new Set(["o", "h", "l", "c"]);
export const SEC = ["s", "o", "h", "l", "c", "v", "d", "n"];
export const CELL = ["p", "b", "a"];
export const RX = ["t0", "t1", "o", "h", "l", "c", "v", "d", "dn", "dx"];
export const RXL = ["s", "k", "t0", "o", "h", "l", "c", "v", "d", "dn", "dx"];

export function lowerBound(a, x) {
  let lo = 0, hi = a.length;
  while (lo < hi) { const m = (lo + hi) >>> 1; if (a[m] < x) lo = m + 1; else hi = m; }
  return lo;
}

const dec = (arr) => { let acc = 0; return arr.map((d) => (acc += d)); };

/** Paket-Instrument (Deltas ab 0) → absolute Spalten + cellStart. */
export function decodePackageInstrument(x, scales) {
  const grp = (g, names) => Object.fromEntries(names.map((n) => [n, dec(g[n])]));
  const sec = grp(x.sec, SEC), cell = grp(x.cell, CELL);
  const cellStart = [0];
  for (const n of sec.n) cellStart.push(cellStart[cellStart.length - 1] + n);
  const rx = {}, rxl = {};
  for (const sc of scales) { rx[sc] = grp(x.rx[String(sc)], RX); rxl[sc] = grp(x.rxl[String(sc)], RXL); }
  return { tickSize: x.tickSize, sec, cell, cellStart, rx, rxl };
}

function encodeGroup(cols, names, i0, i1, off) {
  if (i1 < i0) i1 = i0;
  const g = { i0, len: i1 - i0 };
  for (const n of names) {
    const col = cols[n];
    let prev = i0 > 0 ? col[i0 - 1] : 0;
    const arr = [prev + (PRICE.has(n) ? off : 0)];
    for (let i = i0; i < i1; i++) { arr.push(col[i] - prev); prev = col[i]; }
    g[n] = arr;
  }
  return g;
}

export function known(ins, scales, cursorMs) {
  const s = Math.floor(cursorMs / 1000);
  const nSec = lowerBound(ins.sec.s, s);
  const nRx = {}, nRxl = {};
  for (const sc of scales) { nRx[sc] = lowerBound(ins.rx[sc].t1, cursorMs); nRxl[sc] = lowerBound(ins.rxl[sc].s, s); }
  return { nSec, nRx, nRxl };
}

/**
 * Fenster wie der Server: Daten, die zwischen fromMs und toMs bekannt werden. pkg = { sessionLenMs, rthOpenMs, rthCloseMs, orMinutes,
 * ibMinutes, scales, instruments: { NAME: decodePackageInstrument(...) }, context }. head = zusätzliche Kopffelder.
 */
export function encodeWindow(pkg, fromMs, toMs, offsets = {}, head = { mode: "lab", id: "0000000000000000" }) {
  const instruments = {};
  for (const [name, ins] of Object.entries(pkg.instruments)) {
    const off = offsets[name] ?? 0;
    const a = known(ins, pkg.scales, fromMs), b = known(ins, pkg.scales, toMs);
    const rx = {}, rxl = {};
    for (const sc of pkg.scales) {
      rx[String(sc)] = encodeGroup(ins.rx[sc], RX, a.nRx[sc], b.nRx[sc], off);
      rxl[String(sc)] = encodeGroup(ins.rxl[sc], RXL, a.nRxl[sc], b.nRxl[sc], off);
    }
    instruments[name] = {
      tickSize: ins.tickSize,
      sec: encodeGroup(ins.sec, SEC, a.nSec, b.nSec, off),
      cell: encodeGroup(ins.cell, CELL, ins.cellStart[a.nSec], ins.cellStart[b.nSec], 0),
      rx, rxl,
    };
  }
  const w = {
    ...head, sessionLenMs: pkg.sessionLenMs, rthOpenMs: pkg.rthOpenMs, rthCloseMs: pkg.rthCloseMs, orMinutes: pkg.orMinutes ?? 15,
    ibMinutes: pkg.ibMinutes ?? 60, scales: pkg.scales, fromMs, toMs, instruments,
  };
  if (fromMs === 0) w.context = offsetContext(pkg.context ?? null, offsets);
  if (w.cursorMs == null) w.cursorMs = toMs;
  return w;
}

function offsetContext(ctx, offsets) {
  if (!ctx) return null;
  const out = JSON.parse(JSON.stringify(ctx));
  for (const [name, c] of Object.entries(out)) {
    const off = offsets[name] ?? 0;
    if (!off) continue;
    if (c.prior) for (const k of ["rthHigh", "rthLow", "rthClose", "poc", "vah", "val"]) if (typeof c.prior[k] === "number") c.prior[k] += off;
    if (c.daily) for (const k of ["o", "h", "l", "c"]) if (Array.isArray(c.daily[k])) c.daily[k] = c.daily[k].map((x) => x + off);
  }
  return out;
}
