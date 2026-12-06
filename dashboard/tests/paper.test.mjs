// Paper-Modus: Marker landen in der Kerze ihres Zeitpunkts (nichts vor der ersten gezeigten Kerze), Zustand aktiv/inaktiv, Geldformat.
import { test } from "node:test";
import assert from "node:assert/strict";
import { slotOf, isActive, usd, px } from "../src/lib/paperApi.ts";

const c = [{ tStart: "2026-12-04T08:00:00Z" }, { tStart: "2026-12-04T08:01:00Z" }, { tStart: "2026-12-04T08:02:00Z" }];

test("slotOf: Zeitpunkt → Kerze [Beginn, nächster Beginn); davor/ungültig → null", () => {
  assert.equal(slotOf(c, "2026-12-04T08:00:00Z"), 0);
  assert.equal(slotOf(c, "2026-12-04T08:01:59.9Z"), 1);
  assert.equal(slotOf(c, "2026-12-04T08:05:00Z"), 2);
  assert.equal(slotOf(c, "2026-12-04T07:59:59Z"), null);
  assert.equal(slotOf([], "2026-12-04T08:00:00Z"), null);
  assert.equal(slotOf(c, "kein Datum"), null);
});

test("isActive: nur Vorlauf/läuft/stoppt sperren den Start", () => {
  for (const p of ["catchup", "running", "stopping"]) assert.equal(isActive({ phase: p }), true);
  for (const p of ["idle", "stopped", "error"]) assert.equal(isActive({ phase: p }), false);
  assert.equal(isActive(null), false);
});

test("usd/px: Vorzeichen und deutsches Format, fehlende Werte als –", () => {
  assert.equal(usd(42.22), "+42,22 USD");
  assert.equal(usd(-29.78), "−29,78 USD");
  assert.equal(usd(null), "–");
  assert.equal(px(20111.25), "20.111,25");
  assert.equal(px(null), "–");
});
