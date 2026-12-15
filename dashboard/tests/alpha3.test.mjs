// Tests der ALPHA-III-Hilfsfunktionen (node --test): acht Bereiche, Equity/Drawdown, Monatssummen, Zeiträume, Replay ohne Zukunftsinformation.
// Kleine synthetische Werte – keine Marktdaten.
import { test } from "node:test";
import assert from "node:assert/strict";
import { ALPHA_VIEWS } from "../src/lib/alphaFormat.ts";
import { AREAS, areaOf, equityCurve, monthly, inPeriod, replayStartIndex, visibleMarks, to5m, STRAT_COLOR } from "../src/lib/alpha3Format.ts";

test("neun Bereiche (inkl. ALPHA IV) decken jede Ansicht genau einmal ab", () => {
  assert.equal(AREAS.length, 9);
  const all = AREAS.flatMap((a) => a.views);
  assert.equal(new Set(all).size, all.length);
  assert.deepEqual([...all].sort(), ALPHA_VIEWS.map((v) => v.key).sort());
  assert.equal(areaOf("shadow").key, "forward");
  assert.equal(areaOf("papers").key, "lab");
  assert.equal(areaOf("a4money").key, "alpha4");
});

test("P0 und P1 haben feste, verschiedene Farben", () => {
  assert.notEqual(STRAT_COLOR.P0, STRAT_COLOR.P1);
});

test("Equity und Drawdown vom bisherigen Hoch", () => {
  const rows = [{ day: "2026-01-02", P0_1: 100 }, { day: "2026-01-05", P0_1: -150 }, { day: "2026-01-06", P0_1: 80 }];
  assert.deepEqual(equityCurve(rows, "P0_1"), [
    { day: "2026-01-02", equity: 100, dd: 0 }, { day: "2026-01-05", equity: -50, dd: -150 }, { day: "2026-01-06", equity: 30, dd: -70 }]);
  assert.equal(equityCurve(rows, "P0_1", 3)[0].equity, 300);
});

test("Monatssummen und Handelstage", () => {
  const rows = [{ day: "2026-01-02", P1_1: 10 }, { day: "2026-01-30", P1_1: 0 }, { day: "2026-02-02", P1_1: -5 }];
  assert.deepEqual(monthly(rows, "P1_1"), [{ month: "2026-01", net: 10, days: 1 }, { month: "2026-02", net: -5, days: 1 }]);
});

test("Zeiträume: nie vor dem Freeze, Woche ab Montag", () => {
  assert.equal(inPeriod("2026-12-11", "all", "2026-12-16", "2026-12-13"), false);
  assert.equal(inPeriod("2026-12-14", "week", "2026-12-16", "2026-12-13"), true);    // Mo 14.12., heute Mi 16.12.
  assert.equal(inPeriod("2026-12-14", "today", "2026-12-16", "2026-12-13"), false);
  assert.equal(inPeriod("2026-12-31", "month", "2026-12-16", "2026-12-13"), true);
});

test("Replay startet vor der Signalkerze und zeigt Linien erst ab ihrem Zeitpunkt", () => {
  const bars = Array.from({ length: 10 }, (_, i) => ({ t: new Date(Date.UTC(2026, 6, 15, 14, 30 + i)).toISOString().replace(".000Z", "Z") }));
  const entry = "2026-07-15T14:35:00Z";                       // Signal = Schluss der Kerze 14:34
  const start = replayStartIndex(bars, entry);
  assert.equal(start, 4);                                     // sichtbar 14:30–14:33, die Signalkerze 14:34 noch nicht
  const tr = { entryUtc: entry, exitUtc: "2026-07-15T14:37:00Z" };
  assert.deepEqual(visibleMarks(bars, start, tr), { signal: false, entry: false, exit: false });
  assert.deepEqual(visibleMarks(bars, 5, tr), { signal: true, entry: false, exit: false });
  assert.deepEqual(visibleMarks(bars, 6, tr), { signal: true, entry: true, exit: false });
  assert.deepEqual(visibleMarks(bars, 8, tr), { signal: true, entry: true, exit: true });
});

test("5m-Kerzen aus sichtbaren 1m-Kerzen", () => {
  const b = (m, o, h, l, c) => ({ t: `2026-07-15T14:${String(m).padStart(2, "0")}:00Z`, o, h, l, c, v: 1, delta: 1 });
  const r = to5m([b(30, 1, 3, 0, 2), b(31, 2, 5, 1, 4), b(35, 4, 4, 3, 3)]);
  assert.equal(r.length, 2);
  assert.deepEqual(r[0], { t: "2026-07-15T14:30:00Z", o: 1, h: 5, l: 0, c: 4, v: 2, delta: 2 });
});
