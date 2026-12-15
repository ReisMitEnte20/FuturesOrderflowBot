// Data Center: Kalender Mo–Fr (Wochenende gehört zum Montag), Statussymbole (Farbe nie allein), Hover-Text, Formatierung.
import { test } from "node:test";
import assert from "node:assert/strict";
import { monthGrid, STATUS_META, STATUS_ORDER, dayTooltip, fmtBytes, yearsOf } from "../src/lib/dataCenterApi.ts";

test("Dezember 2026: 5 Wochenzeilen Mo–Fr, 1.12. ist Dienstag, 31.12. ist Donnerstag", () => {
  const g = monthGrid(2026, 11);
  assert.equal(g.length, 5);
  assert.deepEqual(g[0], [null, "2026-12-01", "2026-12-02", "2026-12-03", "2026-12-04"]);
  assert.deepEqual(g[4], ["2026-12-28", "2026-12-29", "2026-12-30", "2026-12-31", null]);
  assert.ok(g.flat().every((d) => d === null || ![0, 6].includes(new Date(d + "T00:00:00Z").getUTCDay())));
});

test("Monat, der am Wochenende beginnt: keine leere erste Zeile (August 2026 beginnt Samstag)", () => {
  const g = monthGrid(2026, 7);
  assert.deepEqual(g[0], ["2026-08-03", "2026-08-04", "2026-08-05", "2026-08-06", "2026-08-07"]);
});

test("jeder Status hat Symbol und Klartext (Farbe nie allein)", () => {
  for (const s of STATUS_ORDER) { assert.ok(STATUS_META[s].glyph.length > 0); assert.ok(STATUS_META[s].label.length > 2); }
  assert.equal(new Set(STATUS_ORDER.map((s) => STATUS_META[s].glyph)).size, STATUS_ORDER.length);
});

test("Hover-Text nennt Status, Kontrakt, Trades und Gründe", () => {
  const t = dayTooltip({ day: "2026-12-04", contract: "MNQZ6", status: "PARTIAL", kind: "REGULAR", trades: 400000, volume: null, delta: null, bytes: 3_000_000,
    maxGapSeconds: null, source: null, speed: null, reasons: ["letzter Trade 900 s vor Sitzungsende"], firstTradeUtc: null, lastTradeUtc: null, hasManifest: true, lastError: null }, "2026-12-04");
  assert.match(t, /Teilweise/); assert.match(t, /MNQZ6/); assert.match(t, /400\.000 Trades/); assert.match(t, /900 s/);
  assert.match(dayTooltip(undefined, "2026-12-05"), /nicht geplant/);
});

test("Formatierung und Jahre", () => {
  assert.equal(fmtBytes(5_000_000), "5,0 MB");
  assert.equal(fmtBytes(null), "–");
  assert.deepEqual(yearsOf([{ day: "2025-03-03" }, { day: "2026-01-02" }], 2026), [2026, 2025]);
});
