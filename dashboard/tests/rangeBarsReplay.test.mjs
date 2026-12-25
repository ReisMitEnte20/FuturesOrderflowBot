// GENESIS-Trade-Replay, 4RxV-Panel (Studie 25): Kerzen nur bis zum Cursor (t0 ≤ T), Schluss erst mit dem brechenden Trade,
// laufende Kerze aus vollen Ticks bzw. nur sicher abgeschlossenen Buckets auf dem 4-Tick-Raster, Kerzenstatistik erst ab Schluss,
// Zeit → Kerzenplatz, HA-Zelle wie die Engine, Start-Ausschnitt; Studien ohne rangeBars unverändert (node --test).
import { test } from "node:test";
import assert from "node:assert/strict";
import {
  ABS_TOL, barIndex, barInfoLines, bucketDoneAt, closedAt, gridOf, haPick, holdRange, partialRangeBar, rangeBarsAt, replayStart, rxPriceRange,
  setupStartMs, setupStats, setupTag, signed, slotAt, startedCount, STAT_ROWS, statText, visibleWindow,
} from "../src/lib/rangeBarsReplay.ts";
import { bucketStepMs, CAT_LABEL, CHECK_LABEL, filterTrades, GT_ID_RE, GT_STUDY_RE, indexCats, indexSessions, knownAt, REASON_LABEL } from "../src/lib/genesisTrades.ts";
import { drawRangeBars, rxLayoutOf, rxPriceStep, rxSlotAtX } from "../src/components/chartreplay/rangeBarsDraw.ts";

const MIN = 60_000;
const S = Date.UTC(2023, 3, 10, 14, 0, 0); // Tape-Beginn auf voller Minute (wie export_trades: a_ns auf Minute abgerundet)
const noBuckets = (stepMs) => ({ t: [], o: [], h: [], l: [], c: [], v: [], d: [], ...(stepMs ? { stepMs } : {}) });

/** Kerze im Exportformat (rangeBars[]). */
function bar(b, t0, t1, o, h, l, c, extra = {}) {
  return {
    b, o, h, l, c, rlo: l, rhi: h, t0Ms: t0, t1Ms: t1, delta: 0, dMin: 0, dMax: 0, vol: 0, qd: null, thr: null,
    closed: t1 != null, haCells: [], sh: null, sl: null, tk: [0, 0], bk: [0, 0], ...extra,
  };
}

// Zwei Kerzen aus vollen Ticks: Kerze 0 (Trades 1/2/3 s, Bruch bei 5 s mit 420), Kerze 1 = Sessionende-Kerze ab dem Bruchtrade.
const tape2 = {
  startMs: S, endMs: S + 10 * MIN, buckets: noBuckets(1000),
  ticks: { t: [1000, 2000, 3000, 5000, 6000], p: [400, 403, 401, 420, 425], v: [2, 3, 1, 4, 1], s: [1, -1, 1, 1, -1] },
};
const rb2 = [
  bar(10, S + 1000, S + 5000, 400, 420, 400, 416, { delta: 0, dMin: -1, dMax: 2, vol: 6, rlo: 400, rhi: 403, tk: [0, 3], bk: [0, 0] }),
  bar(11, S + 5000, null, 420, 424, 420, 424, { delta: 3, dMin: 3, dMax: 4, vol: 5, rlo: 420, rhi: 425, tk: [3, 5], bk: [0, 0] }),
];
const ex0 = {
  decisionTs: S + 5000, decisionPx: 420, fillTs: S + 5100, fillPx: 421, fillTradePx: 420, latencyMs: 100, stop0: 399, target: null,
  stopPath: [[S + 5100, 399, "Start"]], exitTs: S + 6000, exitPx: 425, exitTradePx: 425, reason: "stop", gross: 4, netS1: 1, netS1G: 1, flatMs: S + 9 * MIN,
};
const trade2 = { tickSize: 0.25, side: 1, tape: tape2, rangeBars: rb2, execution: ex0 };

test("gridOf: 4-Tick-Raster wie rangexv R1 (floor, auch negativ)", () => {
  assert.deepEqual([400, 401, 403, 404, 407, -1, -4, -5].map((p) => gridOf(p)), [400, 400, 400, 404, 404, -4, -4, -8]);
});

test("startedCount/closedAt: Kerze erst ab t0 ≤ T sichtbar, Schluss erst mit dem brechenden Trade; Sessionende-Kerze schließt nie", () => {
  assert.equal(startedCount(rb2, S + 999), 0);
  assert.equal(startedCount(rb2, S + 1000), 1);
  assert.equal(startedCount(rb2, S + 4999), 1);
  assert.equal(startedCount(rb2, S + 5000), 2);
  assert.ok(!closedAt(rb2[0], S + 4999));
  assert.ok(closedAt(rb2[0], S + 5000));
  assert.ok(!closedAt(rb2[1], Number.POSITIVE_INFINITY));
});

test("partialRangeBar: nur Ticks ≤ T, Raster-OHLC (h/l inkl. Eröffnung), laufendes Delta nach jedem Trade", () => {
  const p = partialRangeBar(rb2[0], 0, tape2, S + 2500);
  assert.deepEqual([p.o, p.h, p.l, p.c], [400, 400, 400, 400]);     // 403 liegt auf dem Raster 400
  assert.deepEqual([p.vol, p.delta, p.dMin, p.dMax, p.rlo, p.rhi], [5, -1, -1, 2, 400, 403]);
  assert.ok(p.exact && !p.closed && !p.future);
  // alle eigenen Trades bekannt → Volumen/Delta/Min/Max/rohe Extreme = Export (h/l/c erst mit Bruch: Docht + Grenze)
  const q = partialRangeBar(rb2[0], 0, tape2, S + 4999);
  assert.deepEqual([q.vol, q.delta, q.dMin, q.dMax, q.rlo, q.rhi], [rb2[0].vol, rb2[0].delta, rb2[0].dMin, rb2[0].dMax, rb2[0].rlo, rb2[0].rhi]);
  assert.ok(q.h <= rb2[0].h && q.l >= rb2[0].l);
  // ms-Grenze: Trade bei 1000 ms ist bei T = 1000 bekannt, bei 999 nicht
  const r = partialRangeBar(rb2[0], 0, tape2, S + 1000);
  assert.deepEqual([r.vol, r.delta, r.dMin, r.dMax], [2, 2, 2, 2]);
  // Preis über dem Raster: Kerze 1 mit 425 → h = 424, c = 424
  const s = partialRangeBar(rb2[1], 1, tape2, S + 6000);
  assert.deepEqual([s.o, s.h, s.l, s.c, s.vol, s.delta, s.dMin, s.dMax], [420, 424, 420, 424, 5, 3, 3, 4]);
});

test("rangeBarsAt: kausal – laufende Kerze aus dem Tape, abgeschlossene = Export, bei „Zukunft zeigen“ Rest blass", () => {
  assert.deepEqual(rangeBarsAt(trade2, S + 500).bars, []);
  assert.equal(rangeBarsAt(trade2, S + 500).cur, -1);
  const a = rangeBarsAt(trade2, S + 4999);
  assert.equal(a.bars.length, 1);
  assert.equal(a.cur, 0);
  assert.ok(!a.bars[0].closed);
  assert.equal(a.bars[0].c, 400);                                    // nicht die Exportgrenze 416
  const b = rangeBarsAt(trade2, S + 5000);
  assert.equal(b.bars.length, 2);
  assert.ok(b.bars[0].closed);
  assert.deepEqual([b.bars[0].h, b.bars[0].c], [420, 416]);           // Export: Docht bis zum Bruchtrade, Schluss = Grenze
  assert.deepEqual([b.bars[1].o, b.bars[1].h, b.bars[1].vol], [420, 420, 4]);
  assert.ok(!b.afterLast);
  const r = rangeBarsAt(trade2, S + 2000, true);
  assert.equal(r.bars.length, 2);
  assert.ok(!r.bars[0].future && r.bars[0].ghost && r.bars[0].ghost.future);
  assert.equal(r.bars[0].ghost.c, 416);
  assert.ok(r.bars[1].future);
  // ohne rangeBars (Studie 23/24): nichts
  assert.deepEqual(rangeBarsAt({ tape: tape2, execution: ex0 }, S + 5000), { bars: [], cur: -1, total: 0, afterLast: false });
});

test("rangeBarsAt: Ende des Exportfensters erst, wenn die letzte Kerze bis T abgeschlossen ist", () => {
  const t = { ...trade2, rangeBars: [rb2[0]] };
  assert.ok(!rangeBarsAt(t, S + 4999).afterLast);
  assert.ok(rangeBarsAt(t, S + 5000).afterLast);
});

// Buckets mit explizitem stepMs = 2000: Bucket 0 ab 3000 (Fenster [2000, 4000)), voller Tick bei 3500, Bucket 1 ab 3600 (gleiches
// Fenster, getrennt durch den vollen Tick), Bucket 2 ab 5500 (Fenster [4000, 6000)).
const tapeB = {
  startMs: S, endMs: S + 10 * MIN,
  ticks: { t: [1000, 3500, 9000], p: [400, 402, 430], v: [2, 1, 1], s: [1, -1, 1] },
  buckets: { t: [3000, 3600, 5500], o: [401, 402, 404], h: [405, 403, 409], l: [399, 401, 404], c: [404, 403, 408], v: [10, 4, 6], d: [4, -2, 6], stepMs: 2000 },
};
const barB = bar(20, S + 1000, S + 9000, 400, 432, 396, 416, { tk: [0, 2], bk: [0, 3], vol: 23, delta: 9 });

test("bucketDoneAt: Raster-Fenster vorbei oder späterer Trade bekannt; ohne stepMs vorsichtig (erster Trade + Obergrenze)", () => {
  assert.ok(!bucketDoneAt(tapeB, 0, 3499));
  assert.ok(bucketDoneAt(tapeB, 0, 3500));                           // voller Tick bei 3500 folgt allen Trades von Bucket 0
  assert.ok(!bucketDoneAt(tapeB, 1, 3700));
  assert.ok(bucketDoneAt(tapeB, 1, 3999));                           // Fenster [2000, 4000) vorbei: letzter möglicher ms 3999
  assert.ok(!bucketDoneAt(tapeB, 2, 5998));
  assert.ok(bucketDoneAt(tapeB, 2, 5999));
  const old = { ...tapeB, buckets: { ...tapeB.buckets, stepMs: undefined } };   // Spanne 600 s → Obergrenze 1 s
  assert.equal(bucketStepMs(old), 1000);
  assert.ok(!bucketDoneAt(old, 2, 6499));
  assert.ok(bucketDoneAt(old, 2, 6500));
  assert.ok(bucketDoneAt(old, 2, 9000));                             // späterer voller Tick
});

test("partialRangeBar mit Buckets: offener Bucket fehlt noch, abgeschlossene zählen; nie Min/Max-Delta aus Buckets", () => {
  const a = partialRangeBar(barB, 0, tapeB, S + 3200);                // Bucket 0 offen → nur der Tick bei 1000
  assert.deepEqual([a.vol, a.delta, a.c], [2, 2, 400]);
  assert.ok(!a.exact);
  assert.equal(a.dMin, null);
  assert.equal(a.dMax, null);
  const b = partialRangeBar(barB, 0, tapeB, S + 3500);                // Bucket 0 durch den Tick abgeschlossen
  assert.deepEqual([b.vol, b.delta, b.h, b.l, b.c, b.rlo, b.rhi], [13, 5, 404, 396, 400, 399, 405]);
  const c = partialRangeBar(barB, 0, tapeB, S + 6000);                // alle drei Buckets abgeschlossen
  assert.deepEqual([c.vol, c.delta, c.h, c.c], [23, 9, 408, 408]);
  assert.ok(!c.exact);
  const d = partialRangeBar(barB, 0, tapeB, S + 999);                 // vor dem ersten Trade: nur die Eröffnung
  assert.deepEqual([d.o, d.h, d.l, d.c, d.vol], [400, 400, 400, 400, 0]);
  assert.ok(!d.exact);
});

// Setup mit Kerzen 100..115: R = 105, A = 106, G = 108 → Statistik 102..112
const T0 = S + 10 * MIN;
const rbS = Array.from({ length: 16 }, (_, i) => bar(100 + i, T0 + i * 10_000, T0 + (i + 1) * 10_000, 400, 420, 396, 416,
  { delta: i * 10 - 50, dMin: -60, dMax: 70, vol: 100 + i, qd: 40, haCells: i === 6 ? [[396, 300, 1], [412, 250, -1], [400, 320, 1]] : i === 7 ? [[380, 500, 1], [404, 200, 1]] : [] }));
const setup = {
  j: 105, a: 106, g: 108, scale: 4, retestMs: T0 + 52_000, absorptionMs: T0 + 70_000, decisionMs: T0 + 90_000,
  zone: { kind: "PD", lo: 398, hi: 402, kinds: ["PD", "H60"], fromMs: T0 + 20_000 }, cell: [400, 320], stop0: 395, d: 26, dq: 40, thr: 150,
  dmin: -60, dmax: 70, da: 10, dg: 30, vg: 108, bits: { st5: true, dayt: false, vol: true, bub: false, d300: false }, block: "NY", exit: "X1",
  exitLabel: "X1 Struktur", bubQ: 120, ctlNet: -10,
};
const exS = { ...ex0, decisionTs: T0 + 90_000, fillTs: T0 + 90_100, fillPx: 417, exitTs: T0 + 140_000, exitPx: 430, stopPath: [[T0 + 90_100, 395, "Start"], [T0 + 120_000, 418, "Break-even"]], trailReq: [[T0 + 110_000, 410]] };
const tradeS = { id: "2023-04-10_GE_100130000L_X1", tickSize: 0.25, side: 1, tape: tape2, rangeBars: rbS, setup, execution: exS };

test("setupStats: Spalten R−3 … G+4, Werte und Markierung erst ab Kerzenschluss, |Δ| ≥ Q80 in Trade-Richtung", () => {
  const atG = setupStats(tradeS, setup.decisionMs);                  // Schluss von G = Entscheidung
  assert.deepEqual(atG.map((c) => c.b), [102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112]);
  assert.deepEqual(atG.map((c) => c.label), ["R-3", "R-2", "R-1", "R", "A", "R+2", "G", "G+1", "G+2", "G+3", "G+4"]);
  assert.deepEqual(atG.map((c) => c.known), [true, true, true, true, true, true, true, false, false, false, false]);
  assert.equal(atG[6].tag, "G");
  assert.equal(atG[7].tag, "");
  assert.equal(atG[7].delta, null);
  assert.equal(statText(atG[7], 1, 0.25), "·");
  const before = setupStats(tradeS, setup.decisionMs - 1);            // G noch offen → keine Werte, keine Markierung
  assert.equal(before[6].known, false);
  assert.equal(before[6].tag, "");
  assert.equal(before[6].vol, null);
  // Werte = Export, Delta-Bedingung der Aggressionskerze (Long: Δ ≥ Q80)
  assert.deepEqual([atG[6].delta, atG[6].dMin, atG[6].dMax, atG[6].vol, atG[6].qd], [30, -60, 70, 108, 40]);
  assert.ok(!atG[6].aggr);                                           // 30 < 40
  assert.ok(atG[10] && !atG[10].known);
  const all = setupStats(tradeS, Number.POSITIVE_INFINITY);
  assert.ok(all[9].aggr);                                            // Kerze 111: Δ = 60 ≥ 40
  assert.deepEqual(STAT_ROWS.map((_, r) => statText(all[4], r, 0.25)),
    [all[4].closeMs != null ? statText(all[4], 0, 0.25) : "–", "+10", "−60", "+70", "106", "40", "320 (+1)", "100,00"]);
  // „Zukunft zeigen“: alle Werte sichtbar, aber nach dem Cursor als future markiert
  const rev = setupStats(tradeS, setup.decisionMs, true);
  assert.ok(rev.every((c) => c.known));
  assert.deepEqual(rev.map((c) => c.future), [false, false, false, false, false, false, false, true, true, true, true]);
  assert.ok(atG.every((c) => !c.future));
  // ohne Setup/rangeBars: leer
  assert.deepEqual(setupStats({ ...tradeS, setup: undefined }, T0), []);
  assert.deepEqual(setupStats({ ...tradeS, rangeBars: undefined }, T0), []);
});

test("setupTag/haPick: R+A auf einer Kerze; A-Kerze = Zelle der Engine, sonst größte in Zone ± 4, sonst größte; nur Trade-Seite", () => {
  assert.equal(setupTag({ ...setup, a: 105 }, 105), "R+A");
  assert.equal(setupTag(setup, 105), "R");
  assert.equal(setupTag(setup, 104), "");
  assert.deepEqual(haPick(rbS[6], 1, setup), { px: 400, vol: 320, more: 1 });          // A-Kerze: Engine-Zelle 400, eine weitere Long-Zelle
  assert.deepEqual(haPick(rbS[6], -1, setup), { px: 412, vol: 250, more: 0 });         // Short-Seite: nur Ask-Zellen
  // Kerze 107: 380 (500) liegt außerhalb [398−4, 402+4], 404 (200) innerhalb → 404, obwohl kleiner
  assert.equal(ABS_TOL, 4);
  assert.deepEqual(haPick(rbS[7], 1, setup), { px: 404, vol: 200, more: 1 });
  assert.deepEqual(haPick(rbS[7], 1, { ...setup, zone: { ...setup.zone, lo: 300, hi: 310 } }), { px: 380, vol: 500, more: 1 });
  assert.equal(haPick(rbS[0], 1, setup), null);
});

test("slotAt: Zeit → Kerzenplatz; laufende Kerze bis jetzt (T), keine Kenntnis der späteren Dauer", () => {
  const rb = [bar(0, 1000, 3000, 0, 0, 0, 0), bar(1, 3000, null, 0, 0, 0, 0)];
  assert.equal(slotAt(rb, 500, 10_000), -0.5);
  assert.ok(Math.abs(slotAt(rb, 2000, 10_000) - 0) < 1e-12);         // Mitte der abgeschlossenen Kerze 0
  assert.ok(Math.abs(slotAt(rb, 1000, 10_000) - -0.45) < 1e-12);
  assert.ok(Math.abs(slotAt(rb, 2000, 2500) - 0.15) < 1e-12);        // Kerze 0 läuft noch: Anteil an [1000, 2500]
  assert.ok(Math.abs(slotAt(rb, 3500, 4000) - 1) < 1e-12);           // Sessionende-Kerze: Anteil an [3000, 4000]
  assert.ok(Math.abs(slotAt(rb, 4000, 4000) - 1.45) < 1e-12);        // jetzt = rechter Rand der laufenden Kerze
  assert.equal(slotAt([], 1, 1), 0);
});

test("barIndex/setupStartMs/replayStart: Studie 25 ab Kerze R − 3 mit ETH-tauglichem Start, ältere Studien unverändert", () => {
  assert.equal(barIndex(tradeS, 105), 5);
  assert.equal(barIndex(tradeS, 99), -1);
  assert.equal(barIndex(tradeS, 116), -1);
  assert.equal(setupStartMs(tradeS), rbS[2].t0Ms);
  assert.equal(setupStartMs({ ...tradeS, setup: { ...setup, j: 101 } }), rbS[0].t0Ms);   // vor dem Exportfenster → erste Kerze
  assert.equal(setupStartMs({ ...tradeS, rangeBars: undefined }), null);
  const old = replayStart({ execution: { ...exS, decisionTs: S + 30 * MIN, exitTs: S + 40 * MIN } });
  assert.deepEqual(old, { cursor: S + 30 * MIN - 60_000, span: 18 * MIN, end: S + 43 * MIN });
  const s25 = replayStart(tradeS);
  assert.equal(s25.cursor, rbS[2].t0Ms);
  assert.equal(s25.end, exS.exitTs + 3 * MIN);
  assert.ok(s25.end - s25.span <= s25.cursor);                       // Setup-Beginn im Ausschnitt
  const long = replayStart({ ...tradeS, execution: { ...exS, exitTs: exS.decisionTs + 5 * 60 * MIN } });
  assert.equal(long.span, 180 * MIN);
  assert.ok(long.end - long.span <= long.cursor);                    // bei langen Trades ab Setup-Beginn
});

test("visibleWindow/rxPriceRange: letzte Kerzen bis zur laufenden; Zone erst ab Gültigkeit, Stop/Fill bei offener Position", () => {
  assert.deepEqual(visibleWindow(100, 60), { first: 49, slots: 60 });
  assert.deepEqual(visibleWindow(5, 60), { first: 0, slots: 60 });
  assert.deepEqual(visibleWindow(-1, 40), { first: 0, slots: 40 });
  const vis = [{ k: 0, l: 500, h: 520, future: false }];
  const t = { ...tradeS, setup: { ...setup, zone: { ...setup.zone, lo: 440, hi: 444, fromMs: T0 + 20_000 } } };
  const before = rxPriceRange(t, vis, T0, false);
  assert.ok(before[0] > 444);                                        // Zone noch nicht gültig
  const after = rxPriceRange(t, vis, T0 + 20_000, false);
  assert.ok(after[0] < 440);
  const open = rxPriceRange(t, vis, exS.fillTs, false);
  assert.ok(open[0] < 395);                                          // Stop 395 bei offener Position
  assert.ok(rxPriceRange(t, vis, T0, false)[1] - rxPriceRange(t, vis, T0, false)[0] >= 20 + 16); // Rand ≥ 8 Ticks je Seite
  assert.equal(rxPriceRange(t, [], T0, false), null);                // nichts bekannt → keine Preisachse
  assert.deepEqual(rxPriceRange(t, [], T0 + 20_000, false), [432, 452]); // nur die gültige Zone, Rand 8 Ticks
  // Hysterese: vorwärts bleibt der größere Bereich, rückwärts/anderer Schlüssel neu, ohne Ziel null
  const prev = { key: "x", r: [90, 130], t: 1000 };
  assert.deepEqual(holdRange(prev, "x", [100, 125], 2000), [90, 130]);
  assert.deepEqual(holdRange(prev, "x", [100, 125], 999), [100, 125]);   // Cursor rückwärts → keine späteren Preise auf der Achse
  assert.deepEqual(holdRange(prev, "y", [100, 125], 2000), [100, 125]);
  assert.deepEqual(holdRange(prev, "x", [80, 125], 2000), [80, 125]);    // neuer Bereich ragt hinaus
  assert.deepEqual(holdRange(prev, "x", [110, 120], 2000), [110, 120]);  // alter Bereich > 1,6× zu groß
  assert.equal(holdRange(prev, "x", null, 2000), null);
  assert.deepEqual(holdRange(null, "x", [1, 2], 0), [1, 2]);
});

test("barInfoLines: laufende Kerze ohne Q80/HA, abgeschlossene mit HA-Zellen und Swings", () => {
  const at = rangeBarsAt(tradeS, rbS[6].t0Ms + 5);
  const cur = at.bars[at.cur];
  assert.ok(!cur.closed);
  assert.ok(barInfoLines(tradeS, cur).every((l) => !l.startsWith("HA:") && !l.startsWith("Q80")));
  const done = rangeBarsAt(tradeS, rbS[6].t1Ms).bars[6];
  const lines = barInfoLines(tradeS, done);
  assert.ok(lines[0].includes("· A ·"));
  assert.ok(lines.some((l) => l.startsWith("HA: Bid 300 @ 99,00")));
  assert.ok(lines.some((l) => l.startsWith("Q80 |Δ| 40")));
});

test("Hilfen: signed, bucketStepMs explizit, knownAt, Session-Filter, neue Labels", () => {
  assert.deepEqual([signed(12), signed(-1234), signed(0)], ["+12", "−1.234", "0"]);
  assert.equal(bucketStepMs({ startMs: 0, endMs: 9_001_000, buckets: { stepMs: 2000 } }), 2000);
  assert.equal(bucketStepMs({ startMs: 0, endMs: 9_001_000, buckets: { stepMs: 0 } }), 4000);
  assert.ok(knownAt(undefined, 0) && knownAt(null, 0) && knownAt(5, 5) && !knownAt(6, 5));
  const rows = [{ id: "a", block: "OOS 2023", sess: "NY", netS1G: 1, result: 0 }, { id: "b", block: "OOS 2023", sess: "ASIA", netS1G: -1 }, { id: "c", block: "X", netS1G: 2 }];
  assert.deepEqual(filterTrades(rows, { block: "all", result: "all" }).map((r) => r.id), ["a", "b", "c"]);
  assert.deepEqual(filterTrades(rows, { block: "all", result: "all", sess: "all" }).map((r) => r.id), ["a", "b", "c"]);
  assert.deepEqual(filterTrades(rows, { block: "all", result: "all", sess: "ASIA" }).map((r) => r.id), ["b"]);
  assert.deepEqual(filterTrades(rows, { block: "OOS 2023", result: "win", sess: "NY" }).map((r) => r.id), ["a"]);
  assert.deepEqual(indexSessions([{ sess: "NY" }, { sess: "ASIA" }, {}, { sess: "LONDON" }, { sess: "NY" }]), ["ASIA", "LONDON", "NY"]);
  assert.deepEqual(indexSessions([{}, {}]), []);
  // Kategorie-Auswahl (Studie 25): "cat:WF" / "cat:GE" filtern die ganze Kategorie, ältere Exporte ohne cat → keine Kategorien
  const cr = [{ id: "w1", block: "OOS 2023", cat: "WF", netS1G: 1 }, { id: "g1", block: "Grundeinstellung 2023", cat: "GE", netS1G: -1 },
    { id: "w2", block: "Stress 2020", cat: "WF", netS1G: 2 }];
  assert.deepEqual(filterTrades(cr, { block: "cat:WF", result: "all" }).map((r) => r.id), ["w1", "w2"]);
  assert.deepEqual(filterTrades(cr, { block: "cat:GE", result: "all" }).map((r) => r.id), ["g1"]);
  assert.deepEqual(filterTrades(cr, { block: "cat:WF", result: "loss" }).map((r) => r.id), []);
  assert.deepEqual(filterTrades(rows, { block: "cat:WF", result: "all" }).map((r) => r.id), []);
  assert.deepEqual(indexCats([{ cat: "GE" }, { cat: "WF" }, {}, { cat: "GE" }]), ["WF", "GE"]);
  assert.deepEqual(indexCats([{}, { block: "x" }]), []);
  assert.ok(CAT_LABEL.WF && CAT_LABEL.GE);
  assert.equal(REASON_LABEL.stop_at_fill, "Stop am Fill");
  for (const k of ["stopPfad", "trailStruktur", "tagGleichGespeichert"]) assert.ok(CHECK_LABEL[k]);
  // Studie-25-Kennungen (export_trades.py s25: {Tag}_{WF|GE}_{HHMMSSmmm ET}{L|S}_{X1|X2|X3}) passen zu den Prüfmustern von Backend und UI
  assert.ok(GT_STUDY_RE.test("STUDY25"));
  for (const id of ["2019-06-06_WF_143306979L_X1", "2020-04-22_GE_234116164S_X3"]) assert.ok(GT_ID_RE.test(id), id);
});

// ---------------------------------------------------------------- Zeichnung (Aufzeichnungs-Kontext statt Canvas)
function recCtx() {
  const calls = { text: [], arcs: 0 };
  const target = { measureText: (s) => ({ width: String(s).length * 6 }), fillText: (s) => calls.text.push(String(s)), arc: () => { calls.arcs++; } };
  const ctx = new Proxy(target, { get: (o, k) => (k in o ? o[k] : () => {}), set: (o, k, v) => { o[k] = v; return true; } });
  return { ctx, calls };
}
const drawAt = (trade, T, reveal = false, show = { swings: true, trail: true }) => {
  const at = rangeBarsAt(trade, T, reveal), lay = rxLayoutOf(900, 380), w = visibleWindow(Math.max(0, at.cur), 60);
  const vis = at.bars.filter((b) => b.k >= w.first && b.k < w.first + w.slots);
  const { ctx, calls } = recCtx();
  drawRangeBars(ctx, { trade, cursor: T, reveal, at, first: w.first, slots: w.slots, priceRange: rxPriceRange(trade, vis, T, reveal), show, hover: null }, lay);
  return calls;
};

test("drawRangeBars: HA-„A“ erst nach Kerzenschluss, R/A/G erst ab ihrem Zeitpunkt, Ausstieg erst ab Ausstieg", () => {
  const countA = (c) => c.text.filter((s) => s === "A").length;
  const midA = drawAt(tradeS, rbS[6].t1Ms - 1);                       // Absorptionskerze läuft noch
  assert.equal(countA(midA), 0);
  assert.ok(midA.text.includes("R"));                                // Retest liegt davor
  assert.ok(!midA.text.includes("G"));
  const atA = drawAt(tradeS, rbS[6].t1Ms);                            // Schluss der A-Kerze: 3 HA-Zellen + A-Marke
  assert.equal(countA(atA), 4);
  assert.ok(!atA.text.some((s) => s.startsWith("Ausstieg")));
  const end = drawAt(tradeS, exS.exitTs);
  assert.ok(end.text.includes("G"));
  assert.ok(end.text.some((s) => s.startsWith("Ausstieg Stop")));
  assert.ok(end.text.some((s) => s.startsWith("POI PD")));
  const early = drawAt(tradeS, T0 + 5_000);                           // vor Gültigkeit der Zone
  assert.ok(!early.text.some((s) => s.startsWith("POI")));
  const none = drawAt({ ...tradeS, rangeBars: rbS }, T0 - 1);         // vor der ersten Kerze
  assert.ok(none.text.some((s) => s.startsWith("Kerzen ab")));
  const isPx = (s) => /^-?[\d.]+,\d\d$/.test(s);
  assert.ok(!none.text.some(isPx));                                    // keine Preisachse ohne bekannten Preis (kein Fill-Preis vorab)
  assert.ok(!none.text.some((s) => s.startsWith("Δ ±")) && end.text.some((s) => s.startsWith("Δ ±")));   // Delta-Skala nur mit Kerzen
  assert.ok(end.text.some(isPx));
});

test("rxPriceStep/rxSlotAtX: Raster ≤ 10 Linien, Mausposition → Kerzenindex", () => {
  assert.equal(rxPriceStep(30), 4);
  assert.equal(rxPriceStep(100), 16);
  assert.equal(rxPriceStep(900), 100);
  const lay = rxLayoutOf(900, 380);
  assert.equal(rxSlotAtX(lay, 10, 60, lay.L + 0.1), 10);
  assert.equal(rxSlotAtX(lay, 10, 60, lay.R - 0.1), 69);
});
