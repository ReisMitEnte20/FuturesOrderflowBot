// H14: Kopftabelle (A/R0, B/R0, beste neue Idee allein und mit V1), Kurztext bestanden · verloren · blockiert, Walk-Forward-Freigaben, Direktlink überlebt die Navigation.
import { test } from "node:test";
import assert from "node:assert/strict";
import { headModels, rowOf14, plb, wfActive, linkKey } from "../src/lib/h14Api.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const row = (model, slip, h, passed, lost = 0, blocked = 0) => ({ model, slip, h, passed, lost, blocked });
const run = {
  bestModel: "N-H4b",
  rows: [row("A-R0", 1, 14, 0), row("B-R0", 1, 14, 0), row("N-H4b", 1, 14, 0), row("VN-H4b", 1, 14, 0, 0, 1), row("A-R0", 2, 14, 1)],
  sizeRows: [row("N-H4b-S1", 1, 14, 0)],
  wf: [{ idea: "H1", active: false }, { idea: "H1", active: true }, { idea: "H2", active: false }],
};

test("Kopftabelle: Referenzen zuerst, dann die beste Idee allein und mit V1", () => {
  assert.deepEqual(headModels(run), ["A-R0", "B-R0", "N-H4b", "VN-H4b"]);
  assert.deepEqual(headModels({ ...run, bestModel: "VN-H4b" }), ["A-R0", "B-R0", "N-H4b", "VN-H4b"]);
});

test("Zeilensuche nach Modell, Slippage und Horizont, auch Größenmodelle", () => {
  assert.equal(rowOf14(run, "A-R0", 2, 14).passed, 1);
  assert.equal(rowOf14(run, "N-H4b-S1", 1, 14).model, "N-H4b-S1");
  assert.equal(rowOf14(run, "A-R0", 3, 14), undefined);
});

test("Kurztext und Walk-Forward-Freigaben", () => {
  assert.equal(plb(rowOf14(run, "VN-H4b", 1, 14)), "0 · 0 · 1");
  assert.equal(plb(undefined), "–");
  assert.equal(wfActive(run, "H1"), "1 von 2");
  assert.equal(linkKey({ day: "2026-07-09", session: "London" }), "2026-07-09|London");
});

test("Direktlink mit Slippage, Replay und Kerze bleibt erhalten", () => {
  const q = new URLSearchParams("view=results&h14=h14-20261210-222615&h14s=2&h14r=2026-07-09%7CLondon&h14st=40");
  const { params, changed } = normalizeBacktestingParams(q);
  assert.equal(changed, false);
  for (const k of ["h14", "h14s", "h14r", "h14st"]) assert.equal(params.get(k), q.get(k), k);
});
