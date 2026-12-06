// NY POC REACTION V1 im Dashboard (node --test): Direktlinks überleben die URL-Normalisierung, Equity/Drawdown in USD,
// Kalender Mo–Fr, Swings erst nach k Kerzen bekannt (kein Vorgriff). Synthetische Werte – keine Marktdaten.
import { test } from "node:test";
import assert from "node:assert/strict";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";
import { calendarWeeks, equityOf, structureLabels, swings } from "../src/lib/nypocApi.ts";

test("Bericht-, Tab- und Replay-Links von V1 und POI bleiben erhalten", () => {
  for (const qs of ["view=results&nypoc=nypoc-1&ntab=mc", "view=replay&nypoc=nypoc-1&rid=54", "view=results&poi=poi-1&pplan=fix2r&rid=3", "view=replay&poi=poi-1&rid=3&plan=fix2r"]) {
    const r = normalizeBacktestingParams(new URLSearchParams(qs));
    assert.equal(r.changed, false, qs);
  }
});

test("Equity nach Ausstiegszeit, Drawdown ≤ 0 in USD", () => {
  const s = equityOf([
    { exitUtc: "2026-03-02T09:00:00Z", net: 10, session: "London" },
    { exitUtc: "2026-03-02T08:00:00Z", net: -4, session: "London" },
    { exitUtc: "2026-03-03T15:00:00Z", net: -8, session: "NewYork" },
  ]);
  assert.deepEqual(s.equity, [-4, 6, -2]);
  assert.deepEqual(s.drawdown, [-4, 0, -8]);
});

test("Kalender: Wochen ab Montag, fehlende Tage = null", () => {
  const w = calendarWeeks([{ day: "2026-03-04", trades: 1, net: 5 }, { day: "2026-03-09", trades: 0, net: 0 }]);
  assert.equal(w.length, 2);
  assert.equal(w[0].week, "2026-03-02");
  assert.equal(w[0].days[2]?.net, 5);
  assert.equal(w[0].days[0], null);
  assert.equal(w[1].days[0]?.trades, 0);
});

test("Swing erst k Kerzen später bekannt; Struktur HH/HL", () => {
  const bars = [[10, 8], [11, 9], [13, 10], [12, 8.5], [11.5, 9.6], [12, 9.8], [14, 11], [13, 10.5], [12.5, 10.2]].map(([high, low]) => ({ high, low }));
  const sw = swings(bars, 2);
  const h = sw.find((s) => s.kind === "H");
  assert.equal(h.idx, 2); assert.equal(h.knownIdx, 4);
  const lab = structureLabels(sw);
  assert.ok(lab.every((s) => s.knownIdx === s.idx + 2));
  assert.deepEqual(lab.filter((s) => s.kind === "L").map((s) => s.label), ["L"]);
  assert.deepEqual(lab.filter((s) => s.kind === "H").map((s) => s.label), ["H", "HH"]);
});
