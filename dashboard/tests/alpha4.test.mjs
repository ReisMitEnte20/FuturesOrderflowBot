// ALPHA IV Hilfsfunktionen (node --test): Statusfarben ohne falsches Grün, Auswahl der Geldzeile, Monats-Bins, Zugriffstiefe.
import { test } from "node:test";
import assert from "node:assert/strict";
import { statusTone, statusLabel, pickMoney, per100, binSeries, accessLabel, authorsShort, combos } from "../src/lib/alpha4Format.ts";

test("kein Grün für leere oder unbekannte Status", () => {
  assert.equal(statusTone(undefined), "neutral");
  assert.equal(statusTone("UNTESTED"), "neutral");
  assert.equal(statusTone("PENDING_DATA"), "neutral");
  assert.equal(statusTone("REJECTED"), "bad");
  assert.equal(statusTone("FORWARD_VALIDATED"), "ok");
  assert.equal(statusLabel("EXPLORATORY"), "explorativ");
});

test("Geldzeile wird exakt nach Produkt/Slip/Horizont/Kombi gewählt", () => {
  const rows = [
    { horizon: 60, product: "Flex_total", slip: 1, combo: "EVAL P0x3->FUNDED P0x3", n: 129 },
    { horizon: 60, product: "Flex_total", slip: 2, combo: "EVAL P0x3->FUNDED P0x3", n: 7 },
  ];
  assert.equal(pickMoney(rows, "Flex_total", 2, 60, "EVAL P0x3->FUNDED P0x3").n, 7);
  assert.equal(pickMoney(rows, "Pro_caps", 1, 60, "EVAL P0x3->FUNDED P0x3"), null);
  assert.deepEqual(combos(rows), ["EVAL P0x3->FUNDED P0x3"]);
});

test("von 100 mit echtem Nenner, Bins vollständig mit Nullen", () => {
  assert.equal(per100(59, 129), "46 von 100");
  assert.equal(per100(1, 0), "–");
  const b = binSeries({ "0-0": 5, "3000-+": 1 });
  assert.equal(b.length, 8);
  assert.equal(b[0].count, 5); assert.equal(b[1].count, 0); assert.equal(b[7].label, "3.000+");
});

test("Zugriffstiefe und Autoren kurz", () => {
  assert.equal(accessLabel(3), "Abstract gelesen");
  assert.equal(accessLabel(null), "unbekannt");
  assert.equal(authorsShort(["A", "B", "C"]), "A u. a.");
  assert.equal(authorsShort([]), "–");
});
