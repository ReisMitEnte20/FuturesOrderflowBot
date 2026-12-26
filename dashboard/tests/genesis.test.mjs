// Forschung (GENESIS): ehrliche Kopfzeile, Sortierung der Varianten, Urteil je Registerzeile, Kostenhülle.
import { test } from "node:test";
import assert from "node:assert/strict";
import { headline, sortExperiments, verdictOf, variantLabel, variantName, studyTitle, blockLine, horizonSeries, minHold, yearShare } from "../src/lib/genesisApi.ts";

test("Kopfzeile: ohne Überlebende kein Erfolg behauptet", () => {
  assert.equal(headline({ survivors: 0, registerEntries: 26 }).tone, "warn");
  assert.match(headline({ survivors: 0, registerEntries: 26 }).text, /Noch keine Strategie/);
  assert.equal(headline({ survivors: 1, registerEntries: 27 }).tone, "ok");
  assert.match(headline({ survivors: 1, registerEntries: 27 }).text, /Validierung/);
  assert.match(headline({ survivors: 0, registerEntries: 0 }).text, /Noch keine Experimente/);
});

test("Urteil: pass=true bestanden; Handelszeile ohne pass durchgefallen; reine Messung bleibt Messung", () => {
  assert.equal(verdictOf({ passed: true, trades: 300, net: 10 }), "passed");
  assert.equal(verdictOf({ passed: false, trades: 15, net: 119.8 }), "failed");
  assert.equal(verdictOf({ passed: null, trades: 70, net: -146.6 }), "failed");   // G08: kein pass-Feld, aber gehandelt
  assert.equal(verdictOf({ passed: null, trades: null, net: null }), "measure");  // G01
});

test("Varianten: absteigend nach Netto, ohne Netto ans Ende; Namen ohne Präfix", () => {
  const xs = [{ strategy: "S/A", net: -5 }, { strategy: "S/G01", net: null }, { strategy: "S/B", net: 12 }];
  assert.deepEqual(sortExperiments(xs).map((x) => x.strategy), ["S/B", "S/A", "S/G01"]);
  assert.equal(variantName("STUDY2/G05/OVR"), "G05/OVR");
  assert.equal(variantName("ORACLE"), "ORACLE");
  assert.equal(variantLabel({ strategy: "S40-CONTEXT-MODEL", configId: "WF|300", block: "DEV" }), "WF|300");
  assert.equal(variantLabel({ strategy: "S35-NOISE-AREA-MOMENTUM", configId: "H35|noise14|vwap|30min", block: "Y2019" }), "H35|noise14|vwap|30min · Y2019");
  assert.equal(variantLabel({ strategy: "STUDY2/G05/OVR", configId: "x", block: "DEV" }), "G05/OVR");
  assert.equal(studyTitle("STUDY41"), "Studie 41");
  assert.equal(studyTitle("STUDY2"), "Studie 2");
  assert.equal(studyTitle("XYZ"), "XYZ");
});

test("Kostenhülle: Sperrlinie, Reihen nach Sekunden, RTH zuerst, Mindesthaltedauer", () => {
  const c = { costRoundTurnTicks: 3.56, blockFactor: 3, source: "x", horizons: [
    { segment: "NIGHT", horizon: "1m", seconds: 60, mean: 12.6, median: 8, blocked: false, n: 1 },
    { segment: "NIGHT", horizon: "30s", seconds: 30, mean: 9.2, median: 6, blocked: true, n: 1 },
    { segment: "RTH", horizon: "10s", seconds: 10, mean: 10.6, median: 7, blocked: true, n: 1 },
    { segment: "RTH", horizon: "30s", seconds: 30, mean: 17.9, median: 12, blocked: false, n: 1 },
    { segment: "NIGHT", horizon: "10s", seconds: 10, mean: 5.6, median: 3, blocked: true, n: 1 },
  ] };
  assert.equal(blockLine(c), 10.68);
  const s = horizonSeries(c);
  assert.deepEqual(s.horizons, ["10s", "30s", "1m"]);
  assert.deepEqual(s.segments.map((x) => x.name), ["RTH", "NIGHT"]);
  assert.equal(s.segments[0].points[2], null);              // RTH hat keinen 1m-Punkt in diesem Beispiel
  assert.deepEqual(minHold(c), { RTH: "30s", NIGHT: "1m" });
});

test("Jahresanteil: geschlossene Börsentage zählen nicht mit", () => {
  assert.equal(yearShare({ year: "2023", complete: 248, partial: 2, closed: 9, other: 0, trades: 1 }), 248 / 250);
  assert.equal(yearShare({ year: "2019", complete: 0, partial: 0, closed: 0, other: 0, trades: 0 }), 0);
});
