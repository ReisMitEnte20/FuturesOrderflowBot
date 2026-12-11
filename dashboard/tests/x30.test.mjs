// X30: Zeilensuche, Kurztext „bestanden / verloren / festgefahren von N“, Dimensionsmittel, Klartext der Eval30-Karten, Direktlink überlebt die Navigation.
import { test } from "node:test";
import assert from "node:assert/strict";
import { xRow, plbN, dimMean } from "../src/lib/x30Api.ts";
import { plainModel, outcomeParts } from "../src/lib/e30Api.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const r = (key, passed, lost, blocked, part = "alle", slip = 1, h = 30) => ({ key, slip, h, part, n: 165, passed, lost, blocked });
const rows = [
  r("B-E0-R450-D0", 47, 0, 42), r("B-E1-R450-D0", 40, 5, 20), r("A-E0-F3-D600", 9, 0, 0),
  r("B-E0-R450-D0", 17, 0, 21, "Prüfung"), r("B-E0-R450-D0", 39, 18, 25, "alle", 2),
];

test("Zeilensuche nach Variante, Slippage, Horizont und Teil", () => {
  assert.equal(xRow(rows, "B-E0-R450-D0", 1, 30, "Prüfung").passed, 17);
  assert.equal(xRow(rows, "B-E0-R450-D0", 2, 30, "alle").lost, 18);
  assert.equal(xRow(rows, "B-E0-R450-D0", 3, 30, "alle"), undefined);
  assert.equal(plbN(rows[0]), "47 / 0 / 42 von 165");
  assert.equal(plbN(undefined), "–");
});

test("Dimensionsmittel nur über ganze Schlüsselteile (R450 ≠ R4500), nur Teil „alle“", () => {
  assert.deepEqual(dimMean(rows, "E0", 1, 30), { passed: 28, lost: 0, blocked: 21 });
  assert.deepEqual(dimMean(rows, "R450", 1, 30), { passed: 43.5, lost: 2.5, blocked: 31 });
  assert.deepEqual(dimMean(rows, "D600", 1, 30), { passed: 9, lost: 0, blocked: 0 });
  assert.deepEqual(dimMean(rows, "X9", 1, 30), { passed: 0, lost: 0, blocked: 0 });
});

test("Eval30-Karten: Klartext sagt, dass das Budget je Trade kein Tageslimit ist; Balkenteile summieren sich zu den Starts", () => {
  assert.match(plainModel({ signal: "A", risk: "R0", contracts: 3 }), /Nur NY POC V1\. Immer 3 MNQ\./);
  const t = plainModel({ signal: "B", risk: "R2", budget: 450 });
  assert.match(t, /OIP-P/);
  assert.match(t, /höchstens 450 USD/);
  assert.match(t, /kein Tageslimit/);
  const parts = outcomeParts({ passBy: { "30": 47 }, openTradable: 59, blocked: 42, lost: 17 });
  assert.deepEqual(parts.map((p) => p.key), ["pass", "open", "blocked", "lost"]);
  assert.equal(parts.reduce((a, p) => a + p.n, 0), 165);
  assert.equal(outcomeParts({ passBy: {}, openTradable: 1, blocked: 0, lost: 0 })[0].n, 0);
});

test("X30-Direktlink mit Slippage bleibt bei der Normalisierung erhalten", () => {
  const { params: p, view } = normalizeBacktestingParams(new URLSearchParams("view=results&x30=x30-20261210-225100&x30s=2"));
  assert.equal(view, "results");
  assert.equal(p.get("x30"), "x30-20261210-225100");
  assert.equal(p.get("x30s"), "2");
});
