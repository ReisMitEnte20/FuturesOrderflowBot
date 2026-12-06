// Smart Orderflow V2: reine Hilfsfunktionen des Replays/Berichts + Direktlinks überleben die Navigation.
import { test } from "node:test";
import assert from "node:assert/strict";
import { zonesAt, fivesClosedAt, regimeSegments, ofStatus, verdict, bestCell } from "../src/lib/ofv2Api.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const zone = (o) => ({ id: "z", createdBar: 2, invalidBar: null, low: 0, high: 0, hvn: false, lvn: false, priority: 1, members: [], ...o });

test("zonesAt: nur bekannte, gültige Zonen; Grenzen nur aus bis dahin bekannten Mitgliedern", () => {
  const z = zone({ invalidBar: 9, members: [{ type: "a", label: "a", low: 100, high: 101, knownBar: 2 }, { type: "b", label: "b", low: 99, high: 103, knownBar: 6 }] });
  assert.equal(zonesAt([z], 1).length, 0, "vor Entstehung unsichtbar");
  const at3 = zonesAt([z], 3)[0];
  assert.deepEqual([at3.knownLow, at3.knownHigh], [100, 101], "späteres Mitglied noch unbekannt");
  const at6 = zonesAt([z], 6)[0];
  assert.deepEqual([at6.knownLow, at6.knownHigh], [99, 103]);
  assert.equal(zonesAt([z], 9).length, 0, "ab Ungültigkeit ausgeblendet");
  assert.equal(zonesAt([zone({ members: [{ type: "a", label: "a", low: 1, high: 2, knownBar: 5 }] })], 3).length, 0, "ohne bekanntes Mitglied unsichtbar");
});

test("fivesClosedAt: 5m-Kerze erst nach ihrem Schluss sichtbar", () => {
  const fives = [{ close: "2026-01-02T14:35:00Z" }, { close: "2026-01-02T14:40:00Z" }, { close: "2026-01-02T14:45:00Z" }];
  assert.equal(fivesClosedAt(fives, Date.parse("2026-01-02T14:34:00Z")), 0);
  assert.equal(fivesClosedAt(fives, Date.parse("2026-01-02T14:35:00Z")), 1);
  assert.equal(fivesClosedAt(fives, Date.parse("2026-01-02T14:44:00Z")), 2);
  assert.equal(fivesClosedAt(fives, Date.parse("2026-01-02T15:00:00Z")), 3);
});

test("regimeSegments: zusammenhängende Abschnitte nur bis zur Uhr", () => {
  const r = ["A", "A", "B", "B", "B", "A"].map((regime) => ({ regime }));
  assert.deepEqual(regimeSegments(r, 3), [{ from: 0, to: 1, regime: "A" }, { from: 2, to: 3, regime: "B" }]);
  assert.equal(regimeSegments(r, 99).length, 3);
  assert.deepEqual(regimeSegments(r, 0), [{ from: 0, to: 0, regime: "A" }]);
});

test("ofStatus: nicht auswertbar ist nie „nein“", () => {
  assert.equal(ofStatus("jn-", 0), "ja");
  assert.equal(ofStatus("jn-", 1), "nein");
  assert.equal(ofStatus("jn-", 2), "n. a.");
  assert.equal(ofStatus("jn-", 7), "n. a.", "fehlende Stelle = n. a.");
});

const cell = (id, trades, net, criteria) => ({ id, criteria, accounts: [{ key: "Beide", metrics: { trades, net } }] });
test("verdict/bestCell: Urteil nur aus den festgelegten Kriterien; beste Zelle mit Mindestanzahl", () => {
  assert.deepEqual(verdict(cell("a", 0, 0, [])), { ok: false, failed: [] }, "ohne Kriterien nie überzeugend");
  assert.deepEqual(verdict(cell("a", 0, 0, [{ name: "x", pass: true }, { name: "y", pass: false }])).failed, ["y"]);
  assert.equal(verdict(cell("a", 0, 0, [{ name: "x", pass: true }])).ok, true);
  const run = { cells: [cell("klein", 10, 9999, []), cell("a", 120, 500, []), cell("b", 200, 800, [])] };
  assert.equal(bestCell(run).id, "b");
  assert.equal(bestCell({ cells: [cell("klein", 10, 1, [])] }), null);
});

test("V2-Direktlinks bleiben bei der Normalisierung erhalten", () => {
  for (const q of ["view=results&v2=ofv2-1&v2tab=exits&v2c=s2-voll&v2acc=London&v2k=traded", "view=replay&v2=ofv2-1&v2c=s3-any&v2s=42", "view=backtest&data=ofv2"]) {
    const r = normalizeBacktestingParams(new URLSearchParams(q));
    assert.equal(r.changed, false, q);
    for (const [k, v] of new URLSearchParams(q)) assert.equal(r.params.get(k), v, `${q}: ${k}`);
  }
});
