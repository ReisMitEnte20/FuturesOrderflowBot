// Charttyp-Wechsel im Replay (1 Min | 5 Min): reine Darstellung auf DEMSELBEN Tick-Speicher. Geprüft wird, dass die
// Darstellungs-Engine exakt der Replay-Position folgt (vor/zurück), nur Ticks [0, p) nutzt, Volumen und Delta in beiden
// Rastern identisch sind (nichts verschwindet, nichts doppelt) und in der Sessionpause keine Kerze entsteht.
import { test } from "node:test";
import assert from "node:assert/strict";
import { CHART_BUCKET_UNITS, followPosition, layoutSegments, slotTemplates, sessionDeltaCvd } from "../src/lib/sessionReplay.ts";
import { createStore, appendChunk, TickReplayEngine, aggregateReference } from "../src/lib/tickReplay.ts";

const M1 = CHART_BUCKET_UNITS["1m"], M5 = CHART_BUCKET_UNITS["5m"];
const MS = 10_000;

/** Zwei Sessions (London 08:00–11:00, New York 14:30–17:00 UTC) mit deterministischen Pseudo-Ticks. */
function fixture() {
  const ldn = Date.UTC(2026, 10, 17, 8, 0), ny = Date.UTC(2026, 10, 17, 14, 30);
  const segs = [
    { id: "L", label: "London", session: "London", anchorUnixMs: ldn, windowStartUnits: 0, windowEndUnits: 36 * M5, count: 900, bucketUnits: M5 },
    { id: "N", label: "New York", session: "NewYork", anchorUnixMs: ny, windowStartUnits: 0, windowEndUnits: 30 * M5, count: 700, bucketUnits: M5 },
  ];
  const L = layoutSegments(segs);
  const st = createStore(1600);
  let seed = 7;
  const rnd = () => ((seed = (seed * 1103515245 + 12345) % 2147483648) / 2147483648);
  for (const [k, n] of [[0, 900], [1, 700]]) {
    const s = L.segs[k];
    const t = new Float64Array(n), price = new Float64Array(n), vol = new Int32Array(n), side = new Int8Array(n);
    let tt = s.startUnits + 13 * MS, px = 27000;
    for (let i = 0; i < n; i++) {
      tt += Math.floor(rnd() * 11_000) * MS + (i % 7 === 0 ? 0 : MS); // gleiche Zeitstempel kommen vor
      if (tt >= s.endUnits) tt = s.endUnits - 1;
      px += (rnd() < 0.5 ? -0.25 : 0.25);
      t[i] = tt; price[i] = px; vol[i] = 1 + Math.floor(rnd() * 5); side[i] = rnd() < 0.5 ? 1 : -1;
    }
    appendChunk(st, st.loaded, { n, t, price, vol, side });
  }
  return { L, st };
}

const sumVol = (cs) => cs.reduce((a, c) => a + c.volume, 0);
const sumDelta = (cs) => cs.reduce((a, c) => a + c.buyVolume - c.sellVolume, 0);

test("1-Min-Darstellung folgt der 5-Min-Replay-Position exakt – vor, zurück und erneut vor", () => {
  const { st } = fixture();
  const eng = new TickReplayEngine(st, M5);
  const view = new TickReplayEngine(st, M1);
  for (const p of [0, 1, 37, 400, 899, 900, 901, 1599, 1600, 1200, 450, 3, 0, 1600, 777]) {
    eng.seek(p);
    followPosition(view, eng.p);
    assert.equal(view.p, p, "gleiche Tick-Position");
    assert.deepEqual(view.candles(), aggregateReference(st, p, M1), `1-Min-Kerzen bei p=${p} = Referenz aus Ticks [0, p)`);
    assert.deepEqual(eng.candles(), aggregateReference(st, p, M5), `5-Min-Kerzen bei p=${p}`);
    let v = 0, d = 0;
    for (let i = 0; i < p; i++) { v += st.vol[i]; d += st.side[i] > 0 ? st.vol[i] : st.side[i] < 0 ? -st.vol[i] : 0; }
    assert.equal(sumVol(view.candles()), v, "Volumen 1 Min = Summe der angewandten Ticks");
    assert.equal(sumVol(eng.candles()), v, "Volumen 5 Min = Summe der angewandten Ticks");
    assert.equal(sumDelta(view.candles()), d, "Delta bleibt beim Wechsel gleich");
    assert.equal(sumDelta(eng.candles()), d);
    assert.ok(view.candles().every((c) => c.lastIdx < p), "kein Tick aus der Zukunft");
  }
});

test("Keine Kerze in der Sessionpause – in beiden Rastern nur Pausen-Slot ohne Werte", () => {
  const { L, st } = fixture();
  for (const bucket of [M1, M5]) {
    const tpl = slotTemplates(L.segs, bucket, (u) => String(u), () => "Pause");
    const pauses = tpl.filter((t) => t.kind === "pause");
    assert.equal(pauses.length, 1, "genau ein Pausen-Slot");
    const view = new TickReplayEngine(st, bucket);
    view.advanceTo(st.total);
    const buckets = new Set(tpl.filter((t) => t.kind === "bucket").map((t) => t.bucket));
    for (const c of view.candles()) assert.ok(buckets.has(c.bucket), "jede Kerze liegt in einem Session-Slot");
    const lastLdn = Math.ceil(L.segs[0].endUnits / bucket) - 1, firstNy = Math.floor(L.segs[1].startUnits / bucket);
    assert.ok(!view.candles().some((c) => c.bucket > lastLdn && c.bucket < firstNy), "keine Kerze zwischen den Sessions");
    const cvd = sessionDeltaCvd(tpl.map((t) => ({ seg: t.seg, candle: t.kind === "pause" ? null : view.candles().find((c) => c.bucket === t.bucket) ?? null })));
    assert.equal(cvd.delta[tpl.findIndex((t) => t.kind === "pause")], null, "Pause ohne Delta");
  }
});

test("Raster passen auf die gemeinsame Zeitbasis (Anker auf 5-Min-Grenze ⇒ auch auf 1-Min-Grenze)", () => {
  const { L } = fixture();
  for (const s of L.segs) assert.equal(s.offsetUnits % M1, 0);
  assert.equal(M5 % M1, 0);
});
