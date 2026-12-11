// Eval30: Kontoabfrage ohne Standardwerte, Spanne nur bei abweichender Intrabar-Reihenfolge, Ballung der zusätzlichen Pässe, Namen, Direktlinks überleben die Navigation.
import { test } from "node:test";
import assert from "node:assert/strict";
import { accountQuery30, rangeText, concentration, modelName, modelLabel } from "../src/lib/e30Api.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

test("Kontoabfrage lässt Standardwerte weg", () => {
  assert.equal(accountQuery30({ product: "Flex", model: "B-R0", start: "2026-07-02", slip: 1, mode: "OpenSure" }), "product=Flex&model=B-R0&start=2026-07-02");
  assert.equal(accountQuery30({ product: "Pro", model: "A-R2", start: "2026-07-02", slip: 2 }), "product=Pro&model=A-R2&start=2026-07-02&slip=2");
});

test("Spanne nur, wenn günstigster und ungünstigster Ausgang abweichen", () => {
  assert.equal(rangeText(9, 9, 9), "9");
  assert.equal(rangeText(9, 7, 11), "9 (7–11)");
});

test("Ballung: Anteil auf den drei häufigsten Tagen, ab 50 % hervorgehoben", () => {
  const p = { addPass: 6, topDays: [{ day: "2026-10-20", count: 4 }, { day: "2026-07-31", count: 2 }], topShare: 1, distinctDecisiveDays: 2 };
  const c = concentration(p);
  assert.equal(c.strong, true);
  assert.match(c.text, /^100 % auf 2 Tagen: 20\.10\. \(4\), 31\.07\. \(2\)/);
  assert.equal(c.short, "100 % · 20.10. (4), 31.07. (2)");
  assert.equal(concentration({ ...p, addPass: 0 }).text, "–");
});

test("Namen der Kombinationen", () => {
  assert.equal(modelName("B-R2"), "B/R2");
  assert.equal(modelLabel({ key: "A-R0", signal: "A", risk: "R0", contracts: 3, budget: 0 }), "V1 · 3 MNQ fest");
  assert.equal(modelLabel({ key: "B-R1", signal: "B", risk: "R1", contracts: 0, budget: 300 }), "V1 + OIP-P · max. 300 USD je Trade");
});

test("Eval30-Direktlink überlebt die Navigation", () => {
  const q = new URLSearchParams("view=results&e30=e30-20261210-192233&e30p=Pro&e30s=2&e30m=A-R2");
  const { params, changed } = normalizeBacktestingParams(q);
  assert.equal(changed, false);
  for (const k of ["e30", "e30p", "e30s", "e30m"]) assert.equal(params.get(k), q.get(k), k);
});
