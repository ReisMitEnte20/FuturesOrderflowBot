// Einzeltrade-Replay wie ein laufender Chart: gemeinsame Uhr (1× = Echtzeit, Bruchteile bleiben), Tempoliste, gleiche Zeitstempel als
// Einzelschritte, offene OHLC-Kerze schematisch animiert (reproduzierbar, nur aus der Bar-ID, nie früher Endwert). Synthetische Werte.
import { test } from "node:test";
import assert from "node:assert/strict";
import { playTick, stepBy, lastAtOrBefore } from "../src/lib/replayClock.ts";
import { partialAt, animPath, barSeed, liveCandle, inferGrid, barFraction, mergeOhlc, clockText } from "../src/lib/candleAnim.ts";
import { REPLAY_SPEEDS } from "../src/lib/replayPrefs.ts";

const B = { open: 100, high: 104, low: 98, close: 101 };

test("Tempoliste 0,25× … 300×, 1× enthalten", () => {
  assert.deepEqual([...REPLAY_SPEEDS], [0.25, 0.5, 1, 2, 5, 10, 30, 60, 120, 300]);
});

test("1×: 10 s Wandzeit in 16,7-ms-Frames ≈ 10 Marktsekunden, kein Minutensprung; 0,25× behält Bruchteile", () => {
  const closes = [60_000, 120_000, 180_000];          // Kerzenschlüsse (OHLC-Lauf)
  let s = { idx: 0, clock: 60_000 };
  for (let f = 0; f < 600; f++) s = playTick(closes, s, 1000 / 60, 1);
  assert.ok(Math.abs(s.clock - 70_000) < 1, `Uhr ${s.clock}`);
  assert.equal(s.idx, 0, "nach 10 s ist keine weitere Kerze geschlossen");
  let q = { idx: 0, clock: 60_000 };
  for (let f = 0; f < 60; f++) q = playTick(closes, q, 1000 / 60, 0.25);
  assert.ok(Math.abs(q.clock - 60_250) < 1e-6, "Bruchteile summieren sich (kein Abrunden je Frame)");
});

test("Tempowechsel: Segment mit altem Tempo abschließen, dann neues – kein Sprung", () => {
  const t = [0, 1e9];
  let s = { idx: 0, clock: 0 };
  s = playTick(t, s, 100, 1);       // 100 ms bei 1×
  s = playTick(t, s, 100, 60);      // danach 100 ms bei 60×
  assert.equal(s.clock, 100 + 6000);
});

test("3 Trades mit identischem Zeitstempel: Schritt vor/zurück bewegt genau einen, Abspielen verarbeitet alle fälligen genau einmal", () => {
  const t = [1000, 2000, 2000, 2000, 3000];
  assert.deepEqual(stepBy(t, 0, 1), { idx: 1, clock: 2000 });
  assert.deepEqual(stepBy(t, 1, 1), { idx: 2, clock: 2000 });
  assert.deepEqual(stepBy(t, 2, 1), { idx: 3, clock: 2000 });
  assert.deepEqual(stepBy(t, 3, -1), { idx: 2, clock: 2000 });
  assert.deepEqual(stepBy(t, 2, -1), { idx: 1, clock: 2000 });
  const p = playTick(t, { idx: 0, clock: 1000 }, 250, 4);   // Uhr 2000: alle drei fällig
  assert.equal(p.idx, 3);
  assert.equal(lastAtOrBefore(t, 1999), 0);
});

test("Pfad: Reihenfolge der Extreme nur aus der Bar-ID, reproduzierbar", () => {
  assert.equal(barSeed("2026-12-03T09:31:00Z"), barSeed("2026-12-03T09:31:00Z"));
  const a = animPath(B, "x1"), b = animPath(B, "x1");
  assert.deepEqual(a, b);
  const both = new Set(["a", "b", "c", "d", "e", "f", "g", "h"].map((id) => animPath(B, id).highFirst));
  assert.equal(both.size, 2, "beide Reihenfolgen kommen vor – keine feste Richtung");
  // gleiche OHLC, anderes Tradeergebnis ist kein Eingang: Signatur nimmt nur Bar + ID
  assert.equal(partialAt.length >= 3, true);
});

test("Teilkerze: Start = Open, Ende = exakt OHLC, nie über finales High/Low, Docht wächst monoton", () => {
  for (const id of ["a", "b", "c", "d"]) {
    assert.deepEqual(partialAt(B, id, 0), { open: 100, high: 100, low: 100, close: 100 });
    assert.deepEqual(partialAt(B, id, 1), B);
    let hi = -Infinity, lo = Infinity;
    for (let k = 1; k < 100; k++) {
      const p = partialAt(B, id, k / 100, 0.25);
      assert.ok(p.high <= B.high && p.low >= B.low, "innerhalb der Kerze");
      assert.ok(p.high >= hi && p.low <= lo, "Docht schrumpft nie");
      assert.ok(p.close <= p.high && p.close >= p.low);
      assert.equal(Math.round(p.close / 0.25) * 0.25, p.close, "auf dem Preisraster");
      hi = p.high; lo = p.low;
    }
  }
});

test("Finales Extrem erst, wenn der Pfad es erreicht (kein früher Docht)", () => {
  const id = ["a", "b", "c", "d", "e"].find((x) => !animPath(B, x).highFirst);   // Tief zuerst
  const early = partialAt(B, id, 0.2);
  assert.ok(early.high < B.high, "High noch nicht sichtbar, solange der Pfad zum Tief läuft");
  assert.equal(partialAt(B, id, 0.34).low, B.low, "Tief nach dem ersten Drittel erreicht");
  assert.ok(partialAt(B, id, 0.5).high < B.high);
  assert.equal(partialAt(B, id, 0.67).high, B.high);
});

test("Offene Kerze: nur im Modus „animiert“, nur nach ihrem Open, sonst null (Datenlücke/Pause, bestätigt)", () => {
  const bars = [{ t: "2026-01-02T09:00:00Z", ...B }, { t: "2026-01-02T09:01:00Z", ...B }, { t: "2026-01-02T09:05:00Z", ...B }];
  const at = (iso) => Date.parse(iso);
  const l = liveCandle(bars, 0, at("2026-01-02T09:01:30Z"), "animiert", 0.25);
  assert.equal(l.i, 1);
  assert.equal(l.frac, 0.5);
  assert.equal(liveCandle(bars, 0, at("2026-01-02T09:01:30Z"), "bestaetigt"), null);
  assert.equal(liveCandle(bars, 1, at("2026-01-02T09:03:00Z"), "animiert"), null, "Lücke 09:02–09:05: nichts erfunden");
  assert.equal(liveCandle(bars, 2, at("2026-01-02T09:06:30Z"), "animiert"), null, "nach der letzten Kerze nichts");
});

test("Hilfen: Raster aus Daten, Anteil, Zusammenfassen, Uhr mit Millisekunden", () => {
  assert.equal(inferGrid([{ open: 1.25, high: 2.5, low: 1, close: 2.75 }]), 0.25);
  assert.equal(barFraction(30_000, 0), 0.5);
  assert.deepEqual(mergeOhlc([{ open: 1, high: 3, low: 1, close: 2 }, { open: 2, high: 4, low: 0, close: 3 }]), { open: 1, high: 4, low: 0, close: 3 });
  assert.equal(clockText(Date.parse("2026-01-02T09:01:30.123Z"), "UTC"), "09:01:30,123");
});
