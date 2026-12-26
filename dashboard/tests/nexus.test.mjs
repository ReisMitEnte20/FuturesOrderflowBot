// PROJECT NEXUS – Dekodierung, Anhängen (Blind), Kausalität der Anzeige (Präfix-Invarianz, andere Zukunft = gleiches Bild),
// Value Area wie profile1d, Entscheidungs-Feed/Bot-Trades nur bis zum Cursor, Abspiellogik. Synthetische Daten, keine Marktdaten.
import { test } from "node:test";
import assert from "node:assert/strict";
import { applyWindow, prefixAt, clampCursor, NexusDataError } from "../src/lib/nexus/nexusData.ts";
import {
  TF_KEYS, instrumentFrame, panelModel, footprintOf, rangeStateOf, rxBarAt, rxCount, rxIndexAtTime, valueArea, feedAt, botTradesAt,
  timeLabel, hms, frameCandles,
} from "../src/lib/nexus/nexusView.ts";
import { labTick, blindStep, jumpTargets, nextBoundary, prevBoundary } from "../src/lib/nexus/nexusPlay.ts";
import { encodeWindow } from "../scripts/nexusWire.mjs";

// ------------------------------------------------------------------------------------------------ synthetische Sitzung
function rng(seed) {
  let x = (seed >>> 0) || 1;
  return () => { x ^= x << 13; x >>>= 0; x ^= x >>> 17; x ^= x << 5; x >>>= 0; return x / 4294967296; };
}

const LEN_S = 3 * 3600, RTH_OPEN_S = 3600, RTH_CLOSE_S = 3 * 3600 - 600;

/** Trades {t ms, p Ticks, q, side +1 Kauf-/−1 Verkaufsaggressor} ab fromS, Startpreis p0. */
function genTrades(seed, fromS, toS, p0) {
  const r = rng(seed), out = [];
  let p = p0;
  for (let s = fromS; s < toS; s++) {
    if (r() < 0.35) continue;                         // ruhige Sekunden ohne Trades
    const n = 1 + Math.floor(r() * 4);
    const ms = [...Array(n)].map(() => Math.floor(r() * 1000)).sort((a, b) => a - b);
    for (const m of ms) {
      p += Math.floor(r() * 5) - 2;
      out.push({ t: s * 1000 + m, p, q: 1 + Math.floor(r() * 6), side: r() < 0.5 ? 1 : -1 });
    }
  }
  return out;
}

/** Paket aus Trades (wie session_export: Mikrobalken, Zellen relativ zum Sekundentief, 4RxV inkl. Laufzeilen, Endkerze t1 = Sitzungsende). */
function buildPkg(trades, scales = [1, 4]) {
  const sec = { s: [], o: [], h: [], l: [], c: [], v: [], d: [], n: [] }, cell = { p: [], b: [], a: [] };
  const groups = new Map();
  for (const tr of trades) { const s = Math.floor(tr.t / 1000); if (!groups.has(s)) groups.set(s, []); groups.get(s).push(tr); }
  for (const [s, ts] of groups) {
    const ps = ts.map((x) => x.p), lo = Math.min(...ps);
    const cells = new Map();
    let d = 0, v = 0;
    for (const x of ts) {
      const c = cells.get(x.p) ?? { b: 0, a: 0 };
      if (x.side > 0) c.a += x.q; else c.b += x.q;
      cells.set(x.p, c); d += x.side * x.q; v += x.q;
    }
    sec.s.push(s); sec.o.push(ps[0]); sec.h.push(Math.max(...ps)); sec.l.push(lo); sec.c.push(ps[ps.length - 1]); sec.v.push(v); sec.d.push(d);
    const keys = [...cells.keys()].sort((a, b) => a - b);
    sec.n.push(keys.length);
    for (const k of keys) { cell.p.push(k - lo); cell.b.push(cells.get(k).b); cell.a.push(cells.get(k).a); }
  }
  const cellStart = [0];
  for (const n of sec.n) cellStart.push(cellStart[cellStart.length - 1] + n);
  const rx = {}, rxl = {};
  for (const sc of scales) {
    const R = 4 * sc;
    const bars = { t0: [], t1: [], o: [], h: [], l: [], c: [], v: [], d: [], dn: [], dx: [] };
    const live = { s: [], k: [], t0: [], o: [], h: [], l: [], c: [], v: [], d: [], dn: [], dx: [] };
    let cur = null, k = 0;
    const close = (t1) => { for (const f of ["t0", "o", "h", "l", "c", "v", "d", "dn", "dx"]) bars[f].push(cur[f]); bars.t1.push(t1); k++; };
    let lastSec = null;
    const snap = (s) => { live.s.push(s); live.k.push(k); for (const f of ["t0", "o", "h", "l", "c", "v", "d", "dn", "dx"]) live[f].push(cur[f]); };
    for (const x of trades) {
      const s = Math.floor(x.t / 1000);
      if (lastSec !== null && s !== lastSec) snap(lastSec);
      if (cur && (Math.max(cur.h, x.p) - Math.min(cur.l, x.p) > R)) { close(x.t); cur = null; }
      if (!cur) cur = { t0: x.t, o: x.p, h: x.p, l: x.p, c: x.p, v: 0, d: 0, dn: 0, dx: 0 };
      cur.h = Math.max(cur.h, x.p); cur.l = Math.min(cur.l, x.p); cur.c = x.p; cur.v += x.q; cur.d += x.side * x.q;
      cur.dn = Math.min(cur.dn, cur.d); cur.dx = Math.max(cur.dx, cur.d);
      lastSec = s;
    }
    if (lastSec !== null) snap(lastSec);
    if (cur) close(LEN_S * 1000);
    rx[sc] = bars; rxl[sc] = live;
  }
  const context = {
    MNQ: { tickSize: 0.25, prior: { available: true, note: null, rthHigh: 40100, rthLow: 39900, rthClose: 40010, poc: 40000, vah: 40050, val: 39950 },
      daily: { n: 3, o: [39800, 39850, 39950], h: [39900, 40000, 40100], l: [39700, 39800, 39900], c: [39850, 39950, 40010], v: [1, 2, 3], d: [0, 1, -1] } },
  };
  return {
    sessionLenMs: LEN_S * 1000, rthOpenMs: RTH_OPEN_S * 1000, rthCloseMs: RTH_CLOSE_S * 1000, orMinutes: 15, ibMinutes: 60, scales,
    instruments: { MNQ: { tickSize: 0.25, sec, cell, cellStart, rx, rxl } }, context,
  };
}

/** Alles, was die Charts beim Cursor zeigen (Kerzen je Zeitebene inkl. Achsenbereich, Footprint, Profil, POIs, 4RxV). */
function screen(session, T) {
  const sv = prefixAt(session, T), out = { cursor: sv.cursorMs };
  for (const name of sv.names) {
    const f = instrumentFrame(sv, name);
    const p = f.profile;
    const o = { prof: p && { lo: p.lo, poc: p.poc, val: p.val, vah: p.vah, total: p.total, vol: Array.from(p.vol), bid: Array.from(p.bid) }, pois: f.pois, tf: {}, rx: {} };
    for (const tf of TF_KEYS) {
      const pm = panelModel(f, tf, { slots: 40, back: 0, vwap: true });
      const pm2 = panelModel(f, tf, { slots: 12, back: 3, vwap: false, extraPrices: [40000] });
      o.tf[tf] = { pm, pm2, fp: pm.candles.slice(-3).map((k) => (k.i0 >= 0 ? footprintOf(f.iv, k.i0, k.i1, 2) : null)) };
    }
    for (const sc of sv.scales) {
      const r = rangeStateOf(f.iv, String(sc)), n = rxCount(r);
      o.rx[sc] = { n, closed: r.closed, live: r.live, consistent: r.consistent, tail: [...Array(Math.min(n, 25)).keys()].map((i) => rxBarAt(r, n - 1 - i)) };
    }
    out[name] = o;
  }
  return out;
}

const tradesA = genTrades(11, 0, LEN_S, 40000);
const pkgA = buildPkg(tradesA);
const fullA = applyWindow(null, encodeWindow(pkgA, 0, LEN_S * 1000));
const CURSORS = [0, 1000, 59_000, 60_000, 61_000, 900_000, RTH_OPEN_S * 1000 - 1000, RTH_OPEN_S * 1000, RTH_OPEN_S * 1000 + 15 * 60_000 + 1000,
  2 * 3600_000 + 123_000, LEN_S * 1000 - 1000, LEN_S * 1000];

// ------------------------------------------------------------------------------------------------ Dekodierung
test("Fenster dekodiert exakt die Paketspalten (Delta-Kodierung, Zellen, 4RxV)", () => {
  const m = fullA.instruments.MNQ, src = pkgA.instruments.MNQ;
  assert.equal(m.sec.len, src.sec.s.length);
  for (const k of ["s", "o", "h", "l", "c", "v", "d", "n"]) assert.deepEqual(Array.from(m.sec.cols[k].subarray(0, m.sec.len)), src.sec[k], k);
  for (const k of ["p", "b", "a"]) assert.deepEqual(Array.from(m.cell.cols[k].subarray(0, m.cell.len)), src.cell[k], k);
  assert.deepEqual(Array.from(m.cellStart.subarray(0, m.sec.len + 1)), src.cellStart);
  for (const sc of [1, 4]) assert.deepEqual(Array.from(m.rx[sc].cols.t1.subarray(0, m.rx[sc].len)), src.rx[sc].t1.filter((t) => t < LEN_S * 1000), "Endkerze nur als Laufzeile");
  assert.equal(fullA.cursorMs, LEN_S * 1000);
  assert.equal(fullA.day, null, "kein Datum im synthetischen Fenster");
});

test("Blind: Fenster in Schritten angehängt = ein Fenster bis zum letzten Cursor", () => {
  const steps = [0, 7000, 7000, 65_000, 3_600_000, 3_601_000, 5_000_000, LEN_S * 1000];
  let s = null;
  for (let i = 1; i < steps.length; i++) s = applyWindow(s, encodeWindow(pkgA, steps[i - 1], steps[i], {}, { mode: "blind", runId: "r1" }));
  const one = applyWindow(null, encodeWindow(pkgA, 0, LEN_S * 1000, {}, { mode: "blind", runId: "r1" }));
  assert.equal(s.cursorMs, one.cursorMs);
  for (const T of CURSORS) assert.deepEqual(screen(s, T), screen(one, T), `T=${T}`);
});

test("Lücke oder falsche Basis wird erkannt (dann wird das ganze Fenster neu geladen)", () => {
  const a = applyWindow(null, encodeWindow(pkgA, 0, 60_000, {}, { mode: "blind", runId: "r1" }));
  assert.throws(() => applyWindow(a, encodeWindow(pkgA, 120_000, 180_000, {}, { mode: "blind", runId: "r1" })), NexusDataError);
  const w = encodeWindow(pkgA, 60_000, 120_000, {}, { mode: "blind", runId: "r1" });
  w.instruments.MNQ.sec.c[0] += 1;
  assert.throws(() => applyWindow(a, w), /Basis/);
  assert.throws(() => applyWindow(a, encodeWindow(pkgA, 60_000, 120_000, {}, { mode: "blind", runId: "anderer" })), /anderen Lauf/);
});

test("Preisversatz verschiebt nur Preise (Kerzen, Profil, POIs, 4RxV), nie Volumen, Delta oder Zeit", () => {
  const off = 400;
  const s0 = applyWindow(null, encodeWindow(pkgA, 0, 4_000_000, {}, { mode: "blind", runId: "r" }));
  const s1 = applyWindow(null, encodeWindow(pkgA, 0, 4_000_000, { MNQ: off }, { mode: "blind", runId: "r" }));
  const a = screen(s0, 4_000_000).MNQ, b = screen(s1, 4_000_000).MNQ;
  const ka = a.tf.M5.pm.candles, kb = b.tf.M5.pm.candles;
  assert.equal(ka.length, kb.length);
  ka.forEach((x, i) => {
    for (const k of ["o", "h", "l", "c"]) assert.equal(kb[i][k], x[k] + off);
    for (const k of ["v", "d", "t0", "cvd"]) assert.equal(kb[i][k], x[k]);
    assert.ok(Math.abs(kb[i].vwap - x.vwap - off) < 1e-6);
  });
  assert.equal(b.prof.poc, a.prof.poc + off);
  assert.deepEqual(b.prof.vol, a.prof.vol);
  assert.deepEqual(b.pois.map((p) => p.price), a.pois.map((p) => p.price + off));
  assert.equal(b.rx[4].live.c, a.rx[4].live.c + off);
  assert.equal(b.rx[4].live.d, a.rx[4].live.d);
});

// ------------------------------------------------------------------------------------------------ Kausalität
test("Präfix-Invarianz: Anzeige aus dem ganzen Fenster = Anzeige aus dem Server-Fenster bis zum Cursor", () => {
  for (const T of CURSORS) {
    const prefix = applyWindow(null, encodeWindow(pkgA, 0, T));
    assert.deepEqual(screen(fullA, T), screen(prefix, T), `T=${T}`);
  }
});

test("Andere Zukunft, gleiches Bild: Daten ab dem Cursor ändern nichts an der Anzeige (inkl. Autoskalierung)", () => {
  for (const T of [61_000, RTH_OPEN_S * 1000 + 2_000, 2 * 3600_000 + 7_000]) {
    const before = tradesA.filter((x) => x.t < T);
    const lastP = before.length ? before[before.length - 1].p : 40000;
    const future = genTrades(99 + T, Math.floor(T / 1000), LEN_S, lastP + 37).filter((x) => x.t >= T);
    const B = applyWindow(null, encodeWindow(buildPkg([...before, ...future]), 0, LEN_S * 1000));
    assert.deepEqual(screen(fullA, T), screen(B, T), `T=${T}`);
    // nicht trivial: kurz danach unterscheiden sich die Bilder
    assert.notDeepEqual(screen(fullA, T + 120_000), screen(B, T + 120_000), `T=${T}+120s`);
  }
});

test("4RxV: laufende Kerze passt zu den abgeschlossenen (k = Anzahl), Endkerze bleibt laufend; Zeit→Kerze", () => {
  for (const T of [...CURSORS, 1_234_000, 2_345_000]) {
    const sv = prefixAt(fullA, T), iv = sv.instruments.MNQ;
    for (const sc of ["1", "4"]) {
      const r = rangeStateOf(iv, sc);
      assert.ok(r.consistent, `T=${T} sc=${sc}`);
      for (let k = 0; k < r.closed; k++) assert.ok(r.cols.c.t1[k] < T);
      if (r.live) { assert.ok(r.live.t0 < T); assert.equal(rxIndexAtTime(r, T - 1), r.live.k); }
    }
  }
  const end = rangeStateOf(prefixAt(fullA, LEN_S * 1000).instruments.MNQ, "4");
  assert.equal(end.closed, pkgA.instruments.MNQ.rx[4].t1.length - 1, "Sitzungsende-Kerze nie abgeschlossen");
});

test("Cursor: volle Sekunden, nie hinter den geladenen Horizont (Blind) oder das Sitzungsende", () => {
  const part = applyWindow(null, encodeWindow(pkgA, 0, 600_000, {}, { mode: "blind", runId: "r" }));
  assert.equal(clampCursor(part, 1_234_567), 600_000);
  assert.equal(clampCursor(part, 1_999), 1000);
  assert.equal(clampCursor(fullA, 99_999_999), LEN_S * 1000);
  const sv = prefixAt(part, 5_000_000);
  assert.equal(sv.cursorMs, 600_000);
  assert.ok(sv.instruments.MNQ.sec.c.s.every((s) => s + 1 <= 600));
});

test("Kerzen: abgeschlossen nur bis zur Kerzengrenze vor dem Cursor, laufende Kerze nur aus Sekunden vor dem Cursor", () => {
  const T = 3_725_000, f = instrumentFrame(prefixAt(fullA, T), "MNQ");
  const m5 = frameCandles(f, "M5"), lastK = m5[m5.length - 1];
  assert.equal(lastK.forming, true);
  assert.equal(lastK.b, Math.floor(T / 1000 / 300));
  for (const k of m5.slice(0, -1)) assert.equal(k.forming, false);
  const src = pkgA.instruments.MNQ.sec;
  const want = src.s.map((s, i) => [s, i]).filter(([s]) => s >= lastK.t0 && s + 1 <= T / 1000);
  assert.equal(lastK.v, want.reduce((x, [, i]) => x + src.v[i], 0));
  const day = frameCandles(f, "D");
  assert.deepEqual(day.map((k) => k.label), ["T−3", "T−2", "T−1", "Heute"]);
  assert.equal(day[3].forming, true);
});

// ------------------------------------------------------------------------------------------------ Profil
test("Value Area wie research/genesis-engine/profile1d.value_area (Referenzfälle aus Python)", () => {
  const cases = [{ lo: 2326, vol: [1], poc: 2326, val: 2326, vah: 2326 }, { lo: 2617, vol: [5, 0], poc: 2617, val: 2617, vah: 2617 },
    { lo: 4363, vol: [100, 0, 12, 0, 100], poc: 4363, val: 4363, vah: 4367 },
    { lo: 1879, vol: [0, 0, 40, 40, 0, 3, 0, 100, 40], poc: 1886, val: 1882, vah: 1887 },
    { lo: 1242, vol: [0, 3, 0, 40, 0, 3, 0, 100, 1, 7, 40, 1, 100, 0, 7, 100, 1], poc: 1249, val: 1249, vah: 1257 },
    { lo: 1422, vol: [3, 12, 0, 100, 0, 0, 3, 41, 100, 40, 12, 41, 41, 12, 7, 3, 1, 3, 0, 7, 100, 41, 12, 41, 7, 0, 0, 100, 40, 1, 12, 1, 41, 40, 0, 0, 100, 12, 12, 12], poc: 1442, val: 1428, vah: 1454 },
    { lo: 100, vol: [5, 9, 1, 9, 5], poc: 101, val: 101, vah: 104 }];
  for (const c of cases) {
    const va = valueArea(c.vol);
    assert.deepEqual({ poc: c.lo + va.poc, val: c.lo + va.val, vah: c.lo + va.vah }, { poc: c.poc, val: c.val, vah: c.vah }, JSON.stringify(c.vol));
  }
});

test("Profil und Footprint summieren das Volumen der bekannten Sekunden (Bid = Verkaufs-, Ask = Kaufaggressor)", () => {
  const T = 2_000_000, f = instrumentFrame(prefixAt(fullA, T), "MNQ");
  const known = tradesA.filter((x) => x.t < T);
  assert.equal(f.profile.total, known.reduce((a, x) => a + x.q, 0));
  const k = frameCandles(f, "M15").at(-2), fp = footprintOf(f.iv, k.i0, k.i1, 1);
  const inK = known.filter((x) => Math.floor(x.t / 1000) >= k.t0 && Math.floor(x.t / 1000) < k.t0 + 900);
  assert.equal(fp.rows.reduce((a, r) => a + r.a, 0), inK.filter((x) => x.side > 0).reduce((a, x) => a + x.q, 0));
  assert.equal(fp.rows.reduce((a, r) => a + r.b, 0), inK.filter((x) => x.side < 0).reduce((a, x) => a + x.q, 0));
  assert.equal(k.d, inK.reduce((a, x) => a + x.side * x.q, 0));
});

// ------------------------------------------------------------------------------------------------ Entscheidungsprotokoll
const EVENTS = [
  { t: 5_000, level: "context", key: "trend", label: "Trend H1", value: "auf", unit: null, threshold: null, met: true, updated: 4_000, source: "core" },
  { t: 9_000, level: "context", key: "trend", label: "Trend H1", value: "ab", unit: null, threshold: null, met: false, updated: 9_000, source: "core" },
  { t: 9_000, level: "veto", key: "news", label: "News-Sperre", value: false, unit: null, threshold: null, met: null, updated: 1_000, source: "core" },
  { t: 12_000, level: "setup", key: "z", label: "Z-Wert", value: 2.4, unit: "σ", threshold: "≥ 2", met: true, updated: 12_000, source: "core" },
];

test("Entscheidungs-Feed: nur Ereignisse vor dem Cursor, je Schlüssel der letzte Stand, Ebenen sortiert", () => {
  assert.deepEqual(feedAt(EVENTS, 5_000).rows, []);
  const a = feedAt(EVENTS, 5_001);
  assert.equal(a.rows.length, 1); assert.equal(a.rows[0].value, "auf");
  const b = feedAt(EVENTS, 10_000);
  assert.deepEqual(b.rows.map((r) => r.key), ["trend", "news"]);
  assert.equal(b.rows[0].value, "ab");
  assert.equal(feedAt(EVENTS, 20_000).rows.map((r) => r.level).join(), "context,setup,veto");
  // spätere Ereignisse ändern nichts am Stand vor ihnen
  const changed = EVENTS.map((e) => (e.t >= 10_000 ? { ...e, value: 999, label: "anders" } : e));
  assert.deepEqual(feedAt(changed, 10_000), feedAt(EVENTS, 10_000));
});

test("Bot-Trades: Entscheidung, Einstieg, Ausstieg samt Kosten erst ab ihrem Zeitpunkt", () => {
  const tr = [{ tDec: 10_000, side: 1, entryT: 11_000, entryPx: 10000.25, stopPx: 9995, targetPx: 10010, exitT: 20_000, exitPx: 10010,
    reason: "target", contracts: 1, feesUsd: 1, slippageTicks: 1, grossUsd: 19.5, netUsd: 18.5 }];
  assert.equal(botTradesAt(tr, 10_000).length, 0);
  const a = botTradesAt(tr, 11_000)[0];
  assert.equal(a.state, "entschieden"); assert.equal(a.entryPx, null); assert.equal(a.stopPx, 9995);
  const b = botTradesAt(tr, 12_000)[0];
  assert.equal(b.state, "offen"); assert.equal(b.entryPx, 10000.25); assert.equal(b.netUsd, null); assert.equal(b.exitPx, null);
  const c = botTradesAt(tr, 21_000)[0];
  assert.equal(c.state, "geschlossen"); assert.equal(c.netUsd, 18.5); assert.equal(c.feesUsd, 1); assert.equal(c.reason, "target");
  const other = [{ ...tr[0], exitPx: 1, netUsd: -999, reason: "stop" }];
  assert.deepEqual(botTradesAt(other, 19_000), botTradesAt(tr, 19_000));
});

// ------------------------------------------------------------------------------------------------ Abspielen, Zeit
test("Abspielen: Lab-Takt in vollen Sekunden, Blind-Takt (1× = 1 s/s, 100× = 25 s je 250 ms), Sprungziele", () => {
  let st = { cursorMs: 0, acc: 0 };
  for (let i = 0; i < 4; i++) st = labTick(st.cursorMs, st.acc, 250, 1, 10_000);
  assert.equal(st.cursorMs, 1000);
  assert.equal(labTick(0, 0, 5_000, 1, 10_000).cursorMs, 0, "Hintergrund-Tab: höchstens 250 ms je Bild");
  assert.deepEqual(labTick(9_000, 0, 250, 100, 10_000), { cursorMs: 10_000, acc: 0, ended: true });
  assert.deepEqual(blindStep(1, 0), { intervalMs: 1000, byMs: 1000, acc: 0 });
  assert.deepEqual(blindStep(100, 0), { intervalMs: 250, byMs: 25_000, acc: 0 });
  let acc = 0, sum = 0;
  for (let i = 0; i < 8; i++) { const r = blindStep(5, acc); acc = r.acc; sum += r.byMs; }
  assert.equal(sum, 10_000, "5× über 2 s Wandzeit = 10 s Marktzeit");
  const j = jumpTargets({ sessionLenMs: LEN_S * 1000, rthOpenMs: RTH_OPEN_S * 1000, rthCloseMs: RTH_CLOSE_S * 1000, orMinutes: 15, ibMinutes: 60 });
  assert.ok(j.every((x, i) => i === 0 || x.ms >= j[i - 1].ms));
  assert.equal(nextBoundary(61_000, 60), 120_000);
  assert.equal(prevBoundary(61_000, 60), 60_000);
  assert.equal(prevBoundary(60_000, 60), 0);
});

test("Zeitbeschriftung: Blind ohne Anker nur Sitzungsuhr (kein Datum, keine Uhrzeit), Lab mit New-York-Zeit", () => {
  assert.equal(timeLabel(3_723_000, null, true), "S+01:02:03");
  assert.equal(timeLabel(0, Date.UTC(2024, 5, 19, 22, 0, 0), false), "18:00");
  assert.equal(hms(-1_800_000), "−00:30:00");
});

// ------------------------------------------------------------------------------------------------ Zeichnen (Rauchtest)
import { candleLayout, drawCandlePanel, drawRangePanel, rangeLayout, rangeView, candleHoverMs, footprintRowTicks } from "../src/components/nexus/nexusDraw.ts";

/** Aufzeichnender 2D-Kontext: jede Zeichenoperation mit nicht endlicher Koordinate wird gemeldet. */
function fakeCtx() {
  const bad = [], t = { measureText: (s) => ({ width: String(s).length * 6 }) };
  let n = 0;
  const ctx = new Proxy(t, {
    get(o, k) {
      if (k in o) return o[k];
      return (...args) => { n++; if (args.some((a) => typeof a === "number" && !Number.isFinite(a))) bad.push(`${String(k)}(${args.join(",")})`); };
    },
    set(o, k, v) { o[k] = v; return true; },
  });
  return { ctx, bad, count: () => n };
}

test("Zeichnen: Kerzen/Footprint/Tag und 4RxV ohne NaN/Unendlich, auch ohne Daten und mit Trades", () => {
  const marks = [{ who: "bot", side: 1, decisionMs: 3_700_000, entryMs: 3_701_000, entryTicks: 40000, stopTicks: 39990, targetTicks: 40030, exitMs: null, exitTicks: null },
    { who: "user", side: -1, decisionMs: 3_000_000, entryMs: 3_001_000, entryTicks: 40010, stopTicks: 40020, targetTicks: null, exitMs: 3_100_000, exitTicks: 40000 }];
  for (const T of [0, 61_000, RTH_OPEN_S * 1000 + 61_000, LEN_S * 1000]) {
    const f = instrumentFrame(prefixAt(fullA, T), "MNQ");
    for (const tf of TF_KEYS) for (const footprint of [false, true]) {
      const lay = candleLayout(900, 430, true);
      const slots = footprint ? Math.floor((lay.R - lay.L) / 80) : 90;
      const pm = panelModel(f, tf, { slots, back: 0, vwap: true });
      const { ctx, bad, count } = fakeCtx();
      drawCandlePanel(ctx, f, pm, { footprint, vwap: true, profile: true, pois: true, anchorUtcMs: null, marks, hover: { ms: Math.max(0, T - 30_000), x: 400, y: 120, local: true } }, lay);
      assert.deepEqual(bad, [], `T=${T} ${tf} fp=${footprint}`);
      assert.ok(count() > 0);
      if (tf !== "D") { const ms = candleHoverMs(pm, lay, 400); assert.ok(ms === null || Number.isFinite(ms)); }
    }
    for (const sc of ["1", "4"]) {
      const r = rangeStateOf(f.iv, sc), rl = rangeLayout(900, 230), rv = rangeView(r, 70, 0);
      const { ctx, bad } = fakeCtx();
      drawRangePanel(ctx, rv, 0.25, null, rv.kEnd, { ms: null, x: 300, y: 50, local: true }, rl, "4RxV");
      assert.deepEqual(bad, [], `T=${T} rx ${sc}`);
    }
  }
  assert.equal(footprintRowTicks(3, 12), 4);
  assert.equal(footprintRowTicks(20, 12), 1);
});
