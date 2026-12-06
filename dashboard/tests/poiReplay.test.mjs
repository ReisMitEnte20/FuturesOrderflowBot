// Stopführung im POI-Replay (node --test): Stop-Treppe nur bis zur Uhr, Zurückspulen entfernt spätere Stopstufen,
// eine am Kerzenschluss berechnete Änderung gilt erst ab der nächsten Kerze. Synthetischer Trade – keine Marktdaten.
import { test } from "node:test";
import assert from "node:assert/strict";
import { knownStop, stopAt, stopSeries } from "../src/lib/poiApi.ts";

const T0 = Date.parse("2026-03-02T14:00:00Z"), MIN = 60_000;
const iso = (m) => new Date(T0 + m * MIN).toISOString();
// Long: Fill bei Kerze 1, Initialstop 98; Änderung berechnet am Schluss von Kerze 5 (= 14:06), gilt ab Kerze 6; Ausstieg Kerze 8.
const tr = {
  entryUtc: iso(1), exitUtc: iso(8), initialStop: 98, finalStop: 99.25,
  stopChanges: [{ at: iso(6), effectiveFrom: iso(6), from: 98, to: 99.25, swingBar: iso(3), swingPrice: 99.5, text: "" }],
};
const starts = Array.from({ length: 10 }, (_, i) => T0 + i * MIN);

test("Stop-Treppe: Initialstop bis Kerze 5, neuer Stop erst ab Kerze 6", () => {
  assert.deepEqual(stopSeries(tr, starts, 9), [null, 98, 98, 98, 98, 98, 99.25, 99.25, 99.25, null]);
  assert.equal(stopAt(tr, T0 + 5 * MIN), 98);
});

test("Zurückspulen: vor dem Schluss von Kerze 6 gibt es die spätere Stopstufe nicht", () => {
  const atFive = stopSeries(tr, starts, 5);
  assert.ok(!atFive.includes(99.25));
  assert.deepEqual(atFive.slice(6), [null, null, null, null]);
});

test("Bekannter Stop folgt der Uhr – nie rückwirkend", () => {
  assert.equal(knownStop(tr, T0 + 1 * MIN - 1), null, "vor dem Fill");
  assert.equal(knownStop(tr, T0 + 6 * MIN - 1), 98, "Kerze 5 noch nicht geschlossen");
  assert.equal(knownStop(tr, T0 + 6 * MIN), 99.25, "ab Schluss Kerze 5 bekannt");
  assert.equal(knownStop(tr, T0 + 9 * MIN), 99.25);
});
