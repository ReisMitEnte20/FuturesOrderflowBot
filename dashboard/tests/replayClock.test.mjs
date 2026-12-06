// Wiedergabeuhr: die Marktzeit summiert sich auf – auch Lücken zwischen Trades, die länger als ein Bildschritt sind, werden
// überbrückt (früherer Fehler: Uhr wurde je Tick aus dem aktuellen Trade neu berechnet und blieb an der ersten Lücke stehen).
import { test } from "node:test";
import assert from "node:assert/strict";
import { lastAtOrBefore, playTick, stepBy, indexOfEvent, MAX_WALL_STEP_MS } from "../src/lib/replayClock.ts";

const times = [0, 280, 300, 1500, 1510, 5000];

test("lastAtOrBefore findet den letzten Eintrag bis zur Uhrzeit", () => {
  assert.equal(lastAtOrBefore(times, -1), -1);
  assert.equal(lastAtOrBefore(times, 0), 0);
  assert.equal(lastAtOrBefore(times, 299), 1);
  assert.equal(lastAtOrBefore(times, 1509), 3);
  assert.equal(lastAtOrBefore(times, 99999), 5);
});

test("Play überbrückt eine Lücke von 280 ms bei 1× (alter Code blieb hier für immer stehen)", () => {
  let s = { idx: 0, clock: 0 };
  for (let f = 0; f < 3; f++) s = playTick(times, s, 100, 1);       // 3 Schritte à 100 ms = 300 ms Marktzeit
  assert.equal(s.idx, 2);
  assert.equal(s.clock, 300);
});

test("Geschwindigkeit skaliert die Marktzeit, der Cursor läuft nie rückwärts", () => {
  const s = playTick(times, { idx: 3, clock: 1500 }, 100, 5);
  assert.equal(s.clock, 2000);
  assert.equal(s.idx, 4);
  const back = playTick(times, { idx: 4, clock: 0 }, 0, 1);         // Uhr hinter dem Cursor: Cursor bleibt
  assert.equal(back.idx, 4);
});

test("am Ende hält die Wiedergabe an und die Uhr steht auf dem letzten Eintrag", () => {
  const s = playTick(times, { idx: 4, clock: 4990 }, 100, 1);
  assert.deepEqual(s, { idx: 5, clock: 5000, ended: true });
});

test("ein Bildschritt zählt höchstens MAX_WALL_STEP_MS (Tab im Hintergrund springt nicht über Minuten)", () => {
  const s = playTick(times, { idx: 0, clock: 0 }, 60_000, 1);
  assert.equal(s.clock, MAX_WALL_STEP_MS);
});

test("Einzelschritt bewegt genau eine Einheit, Uhr springt auf deren Zeit; Grenzen bleiben stehen", () => {
  assert.deepEqual(stepBy(times, 2, 1), { idx: 3, clock: 1500 });
  assert.deepEqual(stepBy(times, 2, -1), { idx: 1, clock: 280 });
  assert.deepEqual(stepBy(times, 0, -1), { idx: 0, clock: 0 });
  assert.deepEqual(stepBy(times, 5, 1), { idx: 5, clock: 5000 });
});

test("Ereignisnummer → Position (Sprung auf Signal/Einstieg)", () => {
  const ids = [100, 101, 105, 110];
  assert.equal(indexOfEvent(ids, 105), 2);
  assert.equal(indexOfEvent(ids, 107), 2);
  assert.equal(indexOfEvent(ids, 50), 0);
});
