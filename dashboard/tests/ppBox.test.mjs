// POI-Pullback V1: gelbe Box/Schritte nur bis zum Cursor; Zurückspulen vor den Trigger entfernt Bruch, Signal und Satz. Synthetische Werte.
import { test } from "node:test";
import assert from "node:assert/strict";
import { ppAt } from "../src/lib/ppBox.ts";

const c = {
  id: 7, session: "London", direction: "Long", situation: "A", zoneIds: ["vwap"], zoneLabels: ["VWAP"], zoneLower: 99.75, zoneUpper: 100.25,
  contactBarStart: "2026-01-05T09:10:00Z", contactKnownAt: "2026-01-05T09:11:00Z", contactEvent: 100, status: "ausgelöst", phase: "Rücksetzer", extreme: 100, impulseAt: null,
  counters: [
    { no: 1, barIndex: 12, start: "2026-01-05T09:12:00Z", end: "2026-01-05T09:13:00Z", rawHigh: 101.75, rawLow: 100.75, delta: -5, event: 130 },
    { no: 2, barIndex: 13, start: "2026-01-05T09:13:00Z", end: "2026-01-05T09:14:00Z", rawHigh: 101.25, rawLow: 100.5, delta: -4, event: 140 },
  ],
  triggerLine: 101.75, lastCounterHigh: 101.25, breakTime: "2026-01-05T09:15:00Z", breakEvent: 150, breakPrice: 102, deltaAtBreak: 8, deltaRef: 11.7, deltaRequired: 17.55,
  lastCounterDelta: -4, deltaResult: "nicht erfüllt", absorptionResult: "erfüllt", absorption: null, divergence: false, divergenceText: "", baseSignal: true, fullSignal: false,
  fullEvaluable: true, stop: 100.25, endReason: "nur Preisbruch (Baseline)", endTime: "2026-01-05T09:15:00Z", endEvent: 150,
  sentence: "Long verworfen: Hoch 101,75 gebrochen, Delta beim Bruch +8, erforderlich +17,55.", boxLow: 100, boxHigh: 102, long: true,
  steps: [
    { kind: "poi", time: "2026-01-05T09:11:00Z", event: 100, text: "Kontakt", price: 100.25 },
    { kind: "gegen1", time: "2026-01-05T09:13:00Z", event: 130, text: "Gegenkerze 1", price: 101.75 },
    { kind: "gegen2", time: "2026-01-05T09:14:00Z", event: 140, text: "Gegenkerze 2", price: 101.75 },
    { kind: "bruch", time: "2026-01-05T09:15:00Z", event: 150, text: "Bruch", price: 101.75 },
    { kind: "verworfen", time: "2026-01-05T09:15:00Z", event: 150, text: "Long verworfen …", price: 102 },
  ],
};
const byEvent = (cursor) => (x) => x.event != null && x.event <= cursor;

test("vor dem Kontakt: keine Box", () => {
  const a = ppAt(c, byEvent(99));
  assert.equal(a.visible, false);
  assert.equal(a.steps.length, 0);
});

test("Box wächst nur bis zum Cursor: nach Gegenkerze 1 nur deren Linie, kein Bruch", () => {
  const a = ppAt(c, byEvent(135));
  assert.equal(a.visible, true);
  assert.deepEqual(a.steps.map((s) => s.kind), ["poi", "gegen1"]);
  assert.equal(a.line, 101.75);
  assert.equal(a.broke, false);
  assert.equal(a.ended, false);
  assert.match(a.sentence, /wartet auf einen Trade über 101,75 \+ 1 Tick/);
});

test("am Bruch: Satz des gespeicherten Urteils; zurückgespult davor wieder verschwunden", () => {
  const at = ppAt(c, byEvent(150));
  assert.equal(at.broke, true);
  assert.equal(at.sentence, "Long verworfen: Hoch 101,75 gebrochen, Delta beim Bruch +8, erforderlich +17,55.");
  const back = ppAt(c, byEvent(149));
  assert.equal(back.broke, false);
  assert.ok(!back.steps.some((s) => s.kind === "bruch" || s.kind === "verworfen"));
  assert.equal(back.line, 101.75);      // höchstes Hoch beider Gegenkerzen
  assert.equal(back.lastHigh, 101.25);  // letzte Gegenkerze getrennt
});

test("Minutenpfad: Zeit statt Ereignis", () => {
  const known = (now) => (x) => Date.parse(x.time) <= Date.parse(now);
  assert.equal(ppAt(c, known("2026-01-05T09:14:59Z")).broke, false);
  assert.equal(ppAt(c, known("2026-01-05T09:15:00Z")).broke, true);
});
