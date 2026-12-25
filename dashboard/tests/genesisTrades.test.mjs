// GENESIS-Trade-Replay: HVN/Value Area exakt wie der Python-Code (Golden-Daten), Profil nur bis zum Cursor, Tape-Abdeckung,
// Kerzen, Stoppverlauf, Filter (node --test, ohne zusätzliche Abhängigkeiten).
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import {
  GT_ID_RE, GT_STUDY_RE, HVN, MIN_MS, bucketStepMs, completeRows, etClock, filterTrades, hasSharedEntries, hvnState, hvnZones, indexBlocks,
  indexRules, isWfGe, minuteCandles, mixedNote, ruleLabel,
  neighbours, periodKey, profileAt, profileVolume, pxText, replayTradeHref, stopAt, tapeCovers, ticksUpTo, timeStep, touchPartial, valueArea,
} from "../src/lib/genesisTrades.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const golden = JSON.parse(readFileSync(new URL("./fixtures/hvn_golden.json", import.meta.url), "utf8"));

test("Parameter wie study14/profile1d", () => {
  assert.equal(HVN.drop, golden.params.drop);
  assert.equal(HVN.minw, golden.params.minw);
  assert.equal(HVN.gap, golden.params.gap);
  assert.equal(HVN.graceMin, golden.params.graceMin);
  assert.equal(golden.params.vaFrac, 0.7);
});

test("hvnZones = study14.hvn_zones (alle Golden-Fälle, Schwellen 60/70/80)", () => {
  assert.ok(golden.hvn.length >= 200);
  for (const c of golden.hvn) assert.deepEqual(hvnZones(c.lo, c.vol, c.thr), c.zones, `lo=${c.lo} thr=${c.thr} vol=${JSON.stringify(c.vol)}`);
});

test("valueArea = profile1d.value_area (POC-Gleichstand zur Mitte, 2-Tick-Schritte, 70 %)", () => {
  for (const c of golden.va) assert.deepEqual(valueArea(c.lo, c.vol), c.va, `lo=${c.lo} vol=${JSON.stringify(c.vol)}`);
  assert.equal(valueArea(10, [0, 0]), null);
});

test("hvnState = study14.HvnState: gleiche Perioden-Zonen, Scharfschaltung +5 min, gleiche unberührte Zonen", () => {
  for (const c of golden.state) {
    const fp = { t0Ms: c.t0Ms, stepMs: 60000, rows: c.rows };
    const edge = Math.floor(c.lastTickMs / MIN_MS) * MIN_MS + MIN_MS;
    for (const tf of [30, 60, 240]) {
      const st = hvnState(fp, null, tf, [60, 70, 80], edge);
      // Python schließt eine Periode erst mit einem späteren Tick: nur Perioden mit Ende ≤ letztem Tick vergleichen.
      const ends = new Map(st.periods.map((p) => [p.key, p.endMs]));
      const mine = st.zones.filter((z) => ends.get(z.key) <= c.lastTickMs);
      const key = (z) => `${z.key}|${z.thr}|${z.armedMs}|${z.a}|${z.b}`;
      const want = c.closed.filter((z) => z.tf === tf).map(key).sort();
      assert.deepEqual(mine.map(key).sort(), want, `tf=${tf} ${c.day}`);
      const rem = (z) => `${z.thr}|${z.armedMs}|${z.a}|${z.b}`;
      assert.deepEqual(mine.filter((z) => z.touchedMs == null).map(rem).sort(), c.remaining.filter((z) => z.tf === tf).map(rem).sort(), `rest tf=${tf} ${c.day}`);
    }
  }
});

// Synthetischer Tag: 3 Minuten Footprint ab 15:00 UTC, Tape mit vollen Ticks in der 3. Minute.
const T0 = Date.UTC(2022, 0, 3, 15, 0, 0);
const fp = { t0Ms: T0, stepMs: 60000, rows: [
  [0, 100, [5, 0, 7], [5, 0, 0], 100, 102],
  [1, 101, [3, 9], [3, 0], 102, 101],
  [2, 99, [1, 1, 1, 1], [1, 0, 1, 0], 100, 99],
] };
const tape = { startMs: T0 + 120000, endMs: T0 + 240000,
  ticks: { t: [0, 10000, 30000, 59000], p: [100, 99, 101, 102], v: [1, 1, 1, 1], s: [1, -1, 1, -1] },
  buckets: { t: [], o: [], h: [], l: [], c: [], v: [], d: [] } };

test("profileAt: abgeschlossene Minuten + laufende Minute nur aus vollen Ticks bis zum Cursor", () => {
  const a = profileAt(fp, null, T0, T0 + 3 * MIN_MS, T0 + 90000);           // Minute 2 läuft, ohne Tape
  assert.equal(profileVolume(a.profile), 5 + 7);                               // nur Minute 0 abgeschlossen
  assert.equal(a.partialKnown, false);
  const b = profileAt(fp, tape, T0, T0 + 3 * MIN_MS, T0 + 150000);         // Minuten 0+1, dazu Ticks 120 s..150 s
  assert.equal(b.partialTicks, 3);
  assert.equal(profileVolume(b.profile), 12 + 12 + 3);
  assert.equal(b.partialKnown, true);
  const c = profileAt(fp, tape, T0, T0 + 3 * MIN_MS, T0 + 10 * MIN_MS);    // alles abgeschlossen
  assert.equal(profileVolume(c.profile), 12 + 12 + 4);
  assert.equal(c.partialTicks, 0);
});

test("tapeCovers / bucketStepMs: Buckets sperren die Ergänzung, Grenzen exakt", () => {
  assert.equal(bucketStepMs({ startMs: 0, endMs: 3_000_000 }), 1000);
  assert.equal(bucketStepMs({ startMs: 0, endMs: 9_001_000 }), 4000);
  assert.ok(tapeCovers(tape, T0 + 120000, T0 + 150000));
  assert.ok(!tapeCovers(tape, T0 + 60000, T0 + 150000));                    // vor Tape-Beginn
  const withBucket = { ...tape, buckets: { ...tape.buckets, t: [40000], o: [1], h: [1], l: [1], c: [1], v: [1], d: [1] } };
  assert.ok(!tapeCovers(withBucket, T0 + 120000, T0 + 170000));
  assert.ok(tapeCovers(withBucket, T0 + 120000, T0 + 150000));
  assert.equal(ticksUpTo(tape, T0 + 130000), 2);
  assert.equal(completeRows(fp, T0 + 120000), 2);
});

test("hvnState: Zone erst nach Periodenende + 5 min scharf, Berührung tickgenau bei vollem Tape, sonst minutengenau", () => {
  const rows = [];
  for (let m = 0; m < 5; m++) rows.push([m, 200, [1, 2, 8, 9, 8, 2, 1], [0, 0, 0, 0, 0, 0, 0]]);      // Periode 0-5 (tf 5)
  for (let m = 5; m < 10; m++) rows.push([m, 230, [1, 1], [0, 0]]);                                   // weit weg
  rows.push([10, 203, [1], [0]]);                                                                       // Minute 10: berührt
  const f = { t0Ms: T0, stepMs: 60000, rows };
  const k0 = periodKey(T0, 5);
  const st = hvnState(f, null, 5, [70], T0 + 11 * MIN_MS);
  assert.equal(st.periods.filter((p) => p.complete).length, 2);                                        // 0-5 und 5-10 abgeschlossen
  const z = st.zones.find((x) => x.key === k0);
  assert.equal(z.armedMs, T0 + 10 * MIN_MS);
  assert.deepEqual([z.a, z.b, z.poc], [201, 205, true]);
  assert.equal(z.touchedMs, T0 + 10 * MIN_MS);
  assert.equal(z.touchExact, false);
  const before = hvnState(f, null, 5, [70], T0 + 10 * MIN_MS);
  assert.equal(before.zones.find((x) => x.key === k0).touchedMs, null);
  const tp = { startMs: T0 + 10 * MIN_MS, endMs: T0 + 12 * MIN_MS, ticks: { t: [12345], p: [203], v: [1], s: [1] }, buckets: { t: [], o: [], h: [], l: [], c: [], v: [], d: [] } };
  assert.equal(touchPartial(before, tp, T0 + 10 * MIN_MS + 12000).find((x) => x.key === k0).touchedMs, null); // Cursor vor dem Tick
  const hit = touchPartial(before, tp, T0 + 10 * MIN_MS + 20000).find((x) => x.key === k0);
  assert.equal(hit.touchedMs, T0 + 10 * MIN_MS + 12345);
  assert.equal(hit.touchExact, true);
});

test("minuteCandles: Hoch/Tief aus der Preisachse, Delta aus Käufervolumen", () => {
  const cs = minuteCandles(fp);
  assert.deepEqual(cs[0], { t: T0, o: 100, h: 102, l: 100, c: 102, v: 12, d: -2 });
  assert.equal(cs[1].d, 3 - 9);
  assert.equal(minuteCandles({ t0Ms: 0, stepMs: 60000, rows: [[0, 5, [1], [1]]] })[0].o, null);
});

test("Zeit ET, Preise, Achsen, Stoppverlauf", () => {
  assert.equal(etClock(1641241800004, true), "15:30:00.004");
  assert.equal(etClock(Date.UTC(2022, 6, 1, 13, 30)), "09:30:00");
  assert.equal(pxText(65924, 0.25), "16.481,00");
  assert.equal(timeStep(30 * MIN_MS, 6), 300000);
  const ex = { fillTs: 100, stopPath: [[100, 50, "Start"], [200, 55, "Break-even"]] };
  assert.equal(stopAt(ex, 99), null);
  assert.equal(stopAt(ex, 150), 50);
  assert.equal(stopAt(ex, 200), 55);
});

test("Kennungen, Links, Filter, Nachbarn", () => {
  assert.ok(GT_STUDY_RE.test("STUDY24"));
  assert.ok(!GT_STUDY_RE.test("../x"));
  assert.ok(GT_ID_RE.test("2022-01-03_OR15-D-OR25-BE_ABS"));
  assert.ok(!GT_ID_RE.test("2022-01-03_../x"));
  assert.equal(replayTradeHref("STUDY24", "2022-01-03_R12_SL400"), "/backtesting?view=replay&gtr=STUDY24&gtid=2022-01-03_R12_SL400");
  const rows = [
    { id: "a", block: "OOS 2022", netS1G: 5 }, { id: "b", block: "OOS 2023", netS1G: -3 }, { id: "c", block: "OOS 2022", netS1G: 0 },
  ];
  assert.deepEqual(filterTrades(rows, { block: "OOS 2022", result: "all" }).map((r) => r.id), ["a", "c"]);
  assert.deepEqual(filterTrades(rows, { block: "all", result: "loss" }).map((r) => r.id), ["b", "c"]);
  assert.deepEqual(indexBlocks(rows), ["OOS 2022", "OOS 2023"]);
  assert.deepEqual(neighbours(rows, "b"), { prev: "a", next: "c" });
  assert.deepEqual(neighbours(rows, null), { prev: null, next: "a" });
});

test("Replay-Links überstehen die URL-Normalisierung der Backtesting-Seite (gtr/gtid bleiben erhalten)", () => {
  for (const href of [replayTradeHref("STUDY23"), replayTradeHref("STUDY24", "2022-01-03_R12_SL400"), replayTradeHref("STUDY23", "2022-02-24_OR15-D-OR25-BE_ABS")]) {
    const q = new URLSearchParams(href.split("?")[1]);
    const r = normalizeBacktestingParams(q);
    assert.equal(r.changed, false, href);
    assert.equal(r.view, "replay");
    assert.equal(r.params.get("gtr"), q.get("gtr"));
    assert.equal(r.params.get("gtid"), q.get("gtid"));
  }
});

test("Regel-Filter: gleiche Einstiege unter mehreren Regeln (Studie 26) werden erkannt und lassen sich trennen", () => {
  const row = (id, day, rule, decisionMs, cat, netS1G = 1) => ({ id, day, block: "DEV-A", rule, side: 1, netS1G, netS1: netS1G, reason: "x", checkOk: true, cat, decisionMs });
  const s26 = [
    row("a", "2021-01-04", "S26|ANY|TREND|0.4|POS|R2", 5, "ANY-TREND"),
    row("b", "2021-01-04", "S26|ANY|TREND|0.4|POS|T60", 5, "ANY-TREND", -2),
    row("c", "2021-01-05", "S26|ANY|TREND|0.4|POS|T60", 9, "ANY-TREND"),
  ];
  assert.deepEqual(indexRules(s26), ["S26|ANY|TREND|0.4|POS|R2", "S26|ANY|TREND|0.4|POS|T60"]);
  assert.equal(ruleLabel("S26|ANY|TREND|0.4|POS|R2"), "ANY · TREND · 0.4 · POS · R2");
  assert.equal(hasSharedEntries(s26), true);
  assert.equal(isWfGe(s26), false);
  const all = { block: "all", result: "all" };
  assert.match(mixedNote(s26, s26, all), /^2 Regeln gemischt/);
  const t60 = { ...all, rule: "S26|ANY|TREND|0.4|POS|T60" };
  assert.deepEqual(filterTrades(s26, t60).map((r) => r.id), ["b", "c"]);
  assert.equal(mixedNote(s26, filterTrades(s26, t60), t60), null);
  assert.deepEqual(filterTrades(s26, { ...all, rule: "all" }).map((r) => r.id), ["a", "b", "c"]);
  // Walk-Forward: Regel wechselt je Fenster, keine gemeinsamen Einstiege → kein Hinweis
  const wf = [row("w1", "2022-01-03", "R1", 1), row("w2", "2022-07-01", "R7", 2)];
  assert.equal(hasSharedEntries(wf), false);
  assert.equal(mixedNote(wf, wf, all), null);
  // Studie 25: Kategorien WF/GE bestimmen den Hinweis, nicht die Regel
  const s25 = [row("g", "2022-01-03", "R1", 1, "GE"), row("h", "2022-01-03", "R2", 1, "WF")];
  assert.equal(isWfGe(s25), true);
  assert.match(mixedNote(s25, s25, all), /^Walk-Forward und Grundeinstellung gemischt/);
  assert.equal(mixedNote(s25, s25.slice(0, 1), { ...all, block: "cat:GE" }), null);
});
