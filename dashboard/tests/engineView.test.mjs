// Engine-Ansicht (Studie 26 ff.): Phasen, VWAP nur nach vollen Sekunden/Minuten, laufende Minute nur aus vollen Ticks, Live-Flip
// (Min-Delta ≤ −Q, Delta ≥ F, Kerze grün) Tick für Tick, Bildplan monoton, Zoom/Verschieben/Folgen, Kennzahlen der Regel und ein
// Zeichendurchlauf auf einem Aufzeichnungs-Kontext ohne Fehler (node --test).
import { test } from "node:test";
import assert from "node:assert/strict";
import {
  autoSpeed, candlesAt, defaultView, flipLive, followView, framePlan, panView, phases, ruleSummary, signedDe, tapeFullBetween, vwapAt, vwapLine, zoomView,
} from "../src/lib/engineView.ts";
import { rangeBarsAt } from "../src/lib/rangeBarsReplay.ts";
import { drawEngineView, freshZones, lastPrice, msOfX, niceTicks, timeTick, xOfMs } from "../src/components/chartreplay/engineViewDraw.ts";

const MIN = 60_000;
const S = Date.UTC(2021, 0, 6, 15, 0, 0);       // Tape-Beginn 10:00 ET
const RTH = Date.UTC(2021, 0, 6, 14, 30, 0);    // 09:30 ET
const noBuckets = () => ({ t: [], o: [], h: [], l: [], c: [], v: [], d: [], stepMs: 2000 });

function bar(b, t0, t1, o, h, l, c, extra = {}) {
  return { b, o, h, l, c, rlo: l, rhi: h, t0Ms: t0, t1Ms: t1, delta: 0, dMin: 0, dMax: 0, vol: 0, qd: null, thr: null,
    closed: t1 != null, haCells: [], sh: null, sl: null, tk: [0, 0], bk: [0, 0], ...extra };
}

// Long: Kerze 5 = Absorption (Schluss bei 10 s), Kerze 6 = Flip-Kerze ab 10 s (Open 400): Verkäufe bis −30, dann Käufe bis +5,
// Preis über das Raster-Open → Entscheidung beim Tick 16 s (Δ +5 ≥ F 1, Min −30 ≤ −Q 20, grün).
const ticks = { t: [10_000, 11_000, 12_000, 13_000, 14_000, 15_000, 16_000, 40_000], p: [400, 399, 398, 399, 401, 403, 404, 410],
  v: [10, 10, 10, 5, 10, 10, 10, 1], s: [-1, -1, -1, 1, 1, 1, 1, 1] };
const tape = { startMs: S, endMs: S + 10 * MIN, ticks, buckets: noBuckets() };
const rb = [
  bar(5, S + 1000, S + 10_000, 400, 404, 396, 400, { tk: [0, 0] }),
  bar(6, S + 10_000, S + 16_000, 400, 404, 396, 404, { delta: 5, dMin: -30, dMax: 5, vol: 65, tk: [0, 7] }),
  bar(7, S + 16_000, null, 404, 412, 404, 408, { tk: [6, 8] }),
];
const ex = { decisionTs: S + 16_000, decisionPx: 404, fillTs: S + 16_100, fillPx: 405, fillTradePx: 404, latencyMs: 100, stop0: 392, target: null,
  stopPath: [], exitTs: S + 40_000, exitPx: 410, exitTradePx: 410, reason: "time_exit", gross: 5, netS1: 8.5, netS1G: 8.9, flatMs: S + 6 * 60 * MIN };
const setup = { j: 4, a: 5, g: 6, scale: 4, retestMs: S + 500, absorptionMs: S + 10_000, decisionMs: S + 16_000,
  zone: { kind: "H60", lo: 396, hi: 400, kinds: ["H60", "VWAP"], fromMs: S - MIN }, cell: [397, 180], stop0: 392, d: 0, dq: 0, thr: 150, dmin: -30,
  dmax: 5, da: 0, dg: 5, vg: 65, bits: {}, block: "DEV-A", exit: "T60", exitLabel: "60 min", bubQ: null, ctlNet: null,
  flip: { q: 0.4, mode: "POS", qf: 20, level: 1, xmin: -30, xk: 5 }, share: { above: 0.8, below: 0.2, minutes: 30 }, poc: 380 };
const fp = { t0Ms: S - 2 * MIN, stepMs: MIN, rows: [[0, 395, [1, 2], [2, 1], 0, 0, -2, 1], [1, 396, [3], [1], 0, 0, -1, 2]] };
const vwap1s = { t0Ms: S, v: Array.from({ length: 60 }, (_, i) => 400 + i * 0.1) };
const ctx = { vwap1m: [[S - 2 * MIN, 398], [S - MIN, 399], [S, 401]], vwap1s, kinds: ["H60", "VWAP"], rthStartMs: RTH, rthEndMs: RTH + 390 * MIN, bubbleThr: 20 };
const trade = { id: "2021-01-06_x", study: "S26", day: "2021-01-06", block: "DEV-A", rule: "S26|ANY|ANY|0.4|POS|T60", side: 1, tickSize: 0.25,
  tickValue: 0.5, feePerSide: 0.62, creditTicksRT: 0.8, overview: { t0: RTH, stepMs: MIN, c: [] }, fp, tape, levels: [{ label: "Vortag Hoch", px: 420, kind: "PD" }],
  zones: [{ label: "Setup-Zone", lo: 396, hi: 400, fromMs: S - MIN, kind: "SETUP" }], windows: [], signal: [], execution: ex,
  own: {}, check: { ok: true, fillZeit: true }, rangeBars: rb, setup, bubbles: [[S + 12_000, 398, 30, -1]], ctx };

test("Phasen in Zeitfolge, Start 3 min vor dem Retest (nicht vor Tape-Beginn)", () => {
  const ph = phases(trade);
  assert.deepEqual(ph.map((p) => p.key), ["start", "retest", "absorption", "flip", "fill", "exit", "end"]);
  assert.equal(ph[0].ms, S);                              // Tape beginnt erst bei S
  for (let i = 1; i < ph.length; i++) assert.ok(ph[i].ms >= ph[i - 1].ms);
});

test("VWAP kausal: vor 09:30 null, sonst Stand der letzten vollen Sekunde, ohne Sekunden die letzte volle Minute", () => {
  assert.equal(vwapAt(trade, RTH - 1), null);
  assert.equal(vwapAt(trade, S + 999), 399);              // Sekunde 0 noch offen → Minute davor (S − 1 min, bis S abgeschlossen)
  assert.equal(vwapAt(trade, S + 1000), 400);             // Sekunde 0 abgeschlossen
  assert.equal(vwapAt(trade, S + 2500), 400.1);
  const noSec = { ...trade, ctx: { ...ctx, vwap1s: undefined } };
  assert.equal(vwapAt(noSec, S + 30_000), 399);           // Minute ab S erst bei S + 1 min abgeschlossen
  const ln = vwapLine(trade, S, S + 5 * MIN, S + 3500);
  assert.ok(ln.every(([t]) => t <= S + 3500));
  assert.deepEqual(ln.at(-1), [S + 3500, vwapAt(trade, S + 3500)]);
});

test("laufende Minute nur aus vollen Ticks; Buckets in der Minute → keine Teilkerze", () => {
  assert.equal(tapeFullBetween(tape, S, S + 20_000), true);
  const cs = candlesAt(trade, S + 14_500);
  const last = cs.at(-1);
  assert.equal(last.t, S);
  assert.deepEqual([last.o, last.h, last.l, last.c], [400, 401, 398, 401]);
  assert.equal(last.d, -10 - 10 - 10 + 5 + 10);
  assert.equal(last.dMin, -30); assert.equal(last.dMax, 0);
  const withB = { ...trade, tape: { ...tape, buckets: { ...noBuckets(), t: [5000], o: [1], h: [1], l: [1], c: [1], v: [1], d: [1] } } };
  assert.equal(candlesAt(withB, S + 14_500).some((c) => c.t === S), false);
});

test("Live-Flip Tick für Tick: wartet → läuft (Min erreicht, Delta noch negativ) → ausgelöst → danach", () => {
  assert.equal(flipLive(trade, S + 5000).state, "vor");
  const a = flipLive(trade, S + 12_500);                  // drei Verkäufe: Δ −30, Min −30
  assert.equal(a.state, "laeuft"); assert.equal(a.b, 6);
  assert.equal(a.x, -30); assert.equal(a.xmin, -30);
  assert.deepEqual([a.okMin, a.okDelta, a.okGreen], [true, false, false]);
  const b = flipLive(trade, S + 15_500);                  // Δ −5, Preis 403 → Raster 400 = Open → noch nicht grün
  assert.deepEqual([b.x, b.okMin, b.okDelta, b.okGreen], [-5, true, false, false]);
  const c = flipLive(trade, S + 16_000);                  // Δ +5, 404 → Raster 404 > 400
  assert.equal(c.state, "ausgeloest");
  assert.deepEqual([c.x, c.okMin, c.okDelta, c.okGreen], [5, true, true, true]);
  assert.equal(flipLive(trade, S + 16_001).state, "danach");
});

test("Live-Flip Short gespiegelt: Max-Delta ≥ +Q, Delta ≤ −F, Kerze rot", () => {
  const sT = { ...trade, side: -1, rangeBars: [rb[0], bar(6, S + 10_000, S + 16_000, 400, 404, 396, 396, { tk: [0, 7] })],
    tape: { ...tape, ticks: { ...ticks, p: [400, 401, 402, 401, 399, 397, 396, 390], s: ticks.s.map((x) => -x) } } };
  const f = flipLive(sT, S + 16_000);
  assert.deepEqual([f.x, f.xmax, f.okMin, f.okDelta, f.okGreen], [-5, 30, true, true, true]);
});

test("Bildplan: monoton, hält an Entscheidung (2,6 s) und Ausstieg, Flip-Ticks einzeln", () => {
  const pl = framePlan(trade);
  for (let i = 1; i < pl.length; i++) assert.ok(pl[i].ms >= pl[i - 1].ms);
  assert.ok(pl.some((f) => f.ms === ex.decisionTs && f.dur === 2600));
  assert.ok(pl.some((f) => f.ms === ex.exitTs));
  for (const t of ticks.t.slice(1, 7)) assert.ok(pl.some((f) => f.ms === S + t), `Tick ${t}`);
  assert.equal(autoSpeed(trade, ex.decisionTs), 1);
  assert.equal(autoSpeed(trade, S + 10_500), 4);
});

test("Ansicht: Zoom um den Anker (2 min … 8 h), Verschieben, Folgen hält den Cursor sichtbar", () => {
  const v = { from: 0, to: 60 * MIN, follow: false };
  const z = zoomView(v, 30 * MIN, 0.5);
  assert.deepEqual([z.from, z.to], [15 * MIN, 45 * MIN]);
  assert.equal(zoomView(v, 0, 0.001).to - zoomView(v, 0, 0.001).from, 2 * MIN);
  assert.equal(zoomView(v, 0, 1000).to - zoomView(v, 0, 1000).from, 480 * MIN);
  assert.deepEqual(panView(v, MIN), { from: MIN, to: 61 * MIN, follow: false });
  const f = followView(v, 55 * MIN);
  assert.ok(55 * MIN > f.from && 55 * MIN < f.to && f.to - f.from === 60 * MIN);
  assert.equal(followView(v, 20 * MIN), v);
  const d = defaultView(trade);
  assert.ok(d.from < phases(trade)[0].ms && d.to > ex.exitTs);
  assert.equal(Math.round(msOfX(d, xOfMs(d, S + 12_345))), S + 12_345);
});

test("Kennzahlen der Regel, Zahlenformat", () => {
  const rows = [{ id: "a", day: "2021-02-01", rule: "r", block: "DEV-A", netS1G: 10 }, { id: "b", day: "2023-05-02", rule: "r", block: "DEV-B", netS1G: -5 },
    { id: "c", day: "2021-01-01", rule: "x", block: "DEV-A", netS1G: 99 }];
  const s = ruleSummary(rows, "r", "b");
  assert.equal(s[0], "Regel: 2 exportierte Trades (DEV-A + DEV-B, 2021-02-01 … 2023-05-02)");
  assert.match(s[1], /Netto S1G \+5,00 USD · PF 2,00 · Treffer 50 %/);
  assert.equal(s[2], "dieser Trade: Nr. 2 von 2");
  assert.deepEqual(ruleSummary(rows, "none", "a"), []);
  assert.equal(signedDe(-1234), "−1.234"); assert.equal(signedDe(0), "±0"); assert.equal(signedDe(5), "+5");
  assert.equal(niceTicks(37, 6), 5); assert.equal(timeTick(60 * MIN), 10 * MIN);
  assert.equal(lastPrice(trade, S + 14_500), 401);
});

test("Zeichnen: ein Durchlauf je Phase ohne Fehler, nichts nach dem Cursor (Ausstieg erst ab Ausstieg)", () => {
  const calls = [];
  const ctx2 = new Proxy({}, {
    get: (o, k) => (k in o ? o[k] : k === "measureText" ? (s) => ({ width: String(s).length * 6 }) : (...a) => { calls.push([k, ...a]); }),
    set: (o, k, v) => { o[k] = v; return true; },
  });
  for (const ph of phases(trade)) {
    calls.length = 0;
    drawEngineView(ctx2, { tr: trade, ms: ph.ms, view: defaultView(trade), spanB: 90_000, hover: { x: 300, y: 200 },
      layers: { zones: true, levels: true, vwap: true, profile: true, bubbles: true }, candles: candlesAt(trade, ph.ms), bars: rangeBarsAt(trade, ph.ms),
      flip: flipLive(trade, ph.ms), profile: null, vwap: vwapAt(trade, ph.ms), title: "Test", summary: ["a", "b"], kiosk: false });
    const texts = calls.filter((c) => c[0] === "fillText").map((c) => String(c[1]));
    assert.ok(texts.length > 20);
    assert.equal(texts.some((t) => t.startsWith("Ausstieg ") && t.includes(":")), ph.ms >= ex.exitTs, `Phase ${ph.key}`);
  }
});

test("Zonen zum Stand: Setup immer, HVN 15 nur die 4 jüngsten bekannten, verbrauchte nicht", () => {
  const zs = [{ label: "Setup", lo: 1, hi: 2, fromMs: 0, kind: "SETUP" }, ...Array.from({ length: 6 }, (_, i) => ({ label: `H15 ${i}`, lo: i, hi: i + 1, fromMs: i * 10, kind: "H15" })),
    { label: "LVN", lo: 9, hi: 9, fromMs: 0, toMs: 5, kind: "LVN" }, { label: "H240", lo: 7, hi: 8, fromMs: 0, toMs: 100, kind: "H240" }];
  const at = (ms) => freshZones({ zones: zs }, ms).map((z) => z.label);
  assert.deepEqual(at(25), ["Setup", "H15 0", "H15 1", "H15 2", "H240"]);
  assert.deepEqual(at(60), ["Setup", "H15 2", "H15 3", "H15 4", "H15 5", "H240"]);
  assert.deepEqual(at(3), ["Setup", "H15 0", "LVN", "H240"]);
});
