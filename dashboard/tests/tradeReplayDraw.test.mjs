// GENESIS-Trade-Replay, Rechenteile der Zeichnung: 5-Minuten-Kerzen mit exaktem Min/Max-Delta, laufende Kerze nur aus
// vollen Ticks bzw. abgeschlossenen Buckets, Preisbereich mit weit entferntem Stop als Randmarke (node --test).
import { test } from "node:test";
import assert from "node:assert/strict";
import { aggregateCandles, fitRange, partialCandle } from "../src/components/chartreplay/tradeReplayDraw.ts";

const MIN = 60_000;
const T0 = Date.UTC(2022, 0, 3, 15, 0, 0); // volle 5 Minuten

test("aggregateCandles: OHLC/Volumen/Delta summiert, Min/Max-Delta aus dem kumulierten Verlauf, Eingabe unverändert", () => {
  const c1 = [
    { t: T0, o: 100, h: 104, l: 99, c: 103, v: 50, d: 10, dMin: -5, dMax: 12 },
    { t: T0 + MIN, o: 103, h: 106, l: 98, c: 99, v: 70, d: -20, dMin: -25, dMax: 3 },
    { t: T0 + 2 * MIN, o: 99, h: 101, l: 97, c: 100, v: 30, d: 4, dMin: -2, dMax: 6 },
    { t: T0 + 5 * MIN, o: 100, h: 102, l: 100, c: 101, v: 5, d: 1, dMin: 0, dMax: 1 },
  ];
  const copy = JSON.parse(JSON.stringify(c1));
  const out = aggregateCandles(c1, 5);
  assert.equal(out.length, 2);
  const a = out[0];
  assert.deepEqual([a.t, a.o, a.h, a.l, a.c, a.v, a.d], [T0, 100, 106, 97, 100, 150, -6]);
  // kumuliert: Kerze 1 [-5, 12]; Kerze 2 ab +10: [-15, 13]; Kerze 3 ab -10: [-12, -4]
  assert.equal(a.dMin, -15);
  assert.equal(a.dMax, 13);
  assert.deepEqual(c1, copy, "Eingabe darf nicht verändert werden");
  // fehlt in einer Minute Min/Max, ist es für die ganze 5-Minuten-Kerze unbekannt (nichts erfinden)
  const gap = aggregateCandles([c1[0], { ...c1[1], dMin: undefined, dMax: undefined }], 5)[0];
  assert.equal(gap.dMin, undefined);
  assert.equal(gap.dMax, undefined);
});

const emptyBuckets = () => ({ t: [], o: [], h: [], l: [], c: [], v: [], d: [] });
const tradeWith = (tape, execution = {}) => ({
  tape, execution: { fillTs: Number.POSITIVE_INFINITY, exitTs: Number.POSITIVE_INFINITY, fillPx: 0, stopPath: [], target: null, ...execution },
});

test("partialCandle: nur volle Ticks bis zum Cursor; überlappender oder offener Bucket → unbekannt", () => {
  const start = T0 + MIN;
  const tape = { startMs: T0, endMs: T0 + 10 * MIN, buckets: emptyBuckets(),
    ticks: { t: [MIN + 1000, MIN + 2000, MIN + 3000, MIN + 9000], p: [200, 204, 198, 250], v: [3, 2, 5, 7], s: [1, -1, 1, 1] } };
  const c = partialCandle(tradeWith(tape), start, start + 5000);
  assert.deepEqual([c.o, c.h, c.l, c.c, c.v, c.d], [200, 204, 198, 198, 10, 6]); // Tick bei +9 s liegt nach dem Cursor
  assert.equal(partialCandle(tradeWith(tape), start, start), null, "Cursor am Kerzenbeginn: noch nichts bekannt");
  assert.equal(partialCandle(tradeWith(tape), start, T0 + 10 * MIN), null, "Cursor am Tape-Ende: unbekannt");
  // Bucket (Schritt 1 s bei 10 min Tape) beginnt 0,5 s vor der Kerze → überlappt den Beginn → null
  const overlap = { ...tape, buckets: { t: [MIN - 500], o: [199], h: [199], l: [199], c: [199], v: [1], d: [1] } };
  assert.equal(partialCandle(tradeWith(overlap), start, start + 5000), null);
  // Bucket in der Kerze, aber am Cursor noch nicht abgeschlossen → null; danach zählt er mit
  const open = { ...tape, buckets: { t: [MIN + 4500], o: [201], h: [202], l: [200], c: [202], v: [4], d: [-4] } };
  assert.equal(partialCandle(tradeWith(open), start, start + 5000), null);
  const done = partialCandle(tradeWith(open), start, start + 5600);
  assert.deepEqual([done.o, done.h, done.l, done.c, done.v, done.d], [200, 204, 198, 202, 14, 2]);
});

test("fitRange: naher Stop wird einbezogen, weit entfernter nicht (Randmarke); vor dem Fill kein Stop", () => {
  const candles = [
    { t: T0, o: 100, h: 110, l: 95, c: 105, v: 10, d: 2 },
    { t: T0 + MIN, o: 105, h: 112, l: 100, c: 108, v: 10, d: 1 },
  ];
  const tape = { startMs: T0, endMs: T0 + 10 * MIN, ticks: { t: [], p: [], v: [], s: [] }, buckets: emptyBuckets() };
  const ex = (stop, target = null) => ({ fillTs: T0 + 30_000, fillPx: 106, exitTs: T0 + 10 * MIN, stopPath: [[T0 + 30_000, stop, "Start"]], target });
  const range = (e) => fitRange(tradeWith(tape, e), candles, MIN, "m1", T0, T0 + 5 * MIN, T0 + 3 * MIN);
  // Kursgeschehen 95…112 (17 Ticks) → Reichweite max(40, 25,5) = 40 Ticks
  const far = range(ex(300, 200));
  assert.ok(far[1] < 120 && far[0] > 90, `weit entfernter Stop/Ziel dürfen den Bereich nicht aufziehen: ${far}`);
  const near = range(ex(90));
  assert.ok(near[0] < 90, `naher Stop muss sichtbar sein: ${near}`);
  // vor Abschluss der ersten Minute ist nichts bekannt
  assert.equal(fitRange(tradeWith(tape, ex(90)), candles, MIN, "m1", T0, T0 + 5 * MIN, T0 + 20_000), null);
});
