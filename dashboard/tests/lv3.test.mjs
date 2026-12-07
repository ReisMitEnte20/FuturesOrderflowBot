// LucidFlex Adaptive Trader V3: Kopfzahlen, Regelvergleich (Differenz zu D0, MC-Anteil, Holm), Gründe inkl. fehlender Daten, Kontoabfrage,
// Direktlinks überleben die Navigation. Synthetische Werte.
import { test } from "node:test";
import assert from "node:assert/strict";
import { headV3, ruleRows, reasonRows, accountQueryV3, cfgKey } from "../src/lib/lv3Api.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const agg = (cfg, h, passed, lost, extra = {}) => ({ cfg, qty: 3, slip: 1, mode: "OpenSure", h, n: 100, passed, lost, open: 100 - passed - lost, fundedLost: 0, payouts: 0,
  medianPassCal: null, meanPassCal: null, medianFirstPayCal: null, traderMean: 0, meanNet: 0, maxDd: 0, meanMaxDd: 0, vetoes: 0, gapOverruns: 0, dllHits: 0, ...extra });
const cont = (cfg, slip, net, extra = {}) => ({ cfg, slip, trades: 10, supplement: 0, net, pf: 1.5, winRate: 50, maxDd: 100, lossStreak: 2, activeDays: 5, greenDays: 3, redDays: 2,
  noSignalDays: 0, netLondon: 0, netNy: net, withoutBest1: 0, withoutBest5: 0, months: {}, blocks: {}, blockedWin: 0, blockedLoss: 0, blockedNet: 0, ...extra });
const RUN = {
  config: { slipTicks: [1, 2], mainHorizon: 21, monthHorizon: 30, variants: [{ key: "D0", label: "V1 original" }, { key: "D5", label: "≥ +2R" }] },
  aggregates: [agg("A-D0", 21, 2, 0), agg("A-D0", 30, 9, 0), agg("A-D0", 60, 40, 1, { meanPassCal: 41.5, payouts: 4, medianFirstPayCal: 57.5, traderMean: 17.48 }),
    agg("A-D5", 21, 4, 0, { maxDd: 1617, meanMaxDd: 607 }), agg("A-D5", 30, 7, 0), agg("A-D5", 60, 49, 0)],
  continuous: [cont("A-D0", 1, 3849.5), cont("A-D0", 2, 3703.5), cont("A-D5", 1, 3784), cont("A-D5", 2, 3605, { blockedWin: 4, blockedLoss: 6, blockedNet: 65.5 })],
  monteCarlo: [{ cfg: "A-D5", h: 21, paths: 10000, passed: 96 }, { cfg: "A-D5", h: 30, paths: 10000, passed: 478 }],
  tests: [{ cfg: "A-D5", pHolm: 1 }], robust: [{ cfg: "A-D5", robust: false }],
};

test("Kopfzahlen: 3 Wochen, Monat, Verluste 21/30/60, Ø Dauer, erste Auszahlung", () => {
  const h = headV3(RUN, "A-D0");
  assert.deepEqual(h.threeWeeks, { passed: 2, n: 100 });
  assert.deepEqual(h.month, { passed: 9, n: 100 });
  assert.deepEqual(h.lost, { h21: 0, h30: 0, h60: 1 });
  assert.equal(h.avgDays, 41.5);
  assert.deepEqual(h.firstPayout, { count: 4, n: 100, medianDays: 57.5, traderMean: 17.48 });
  assert.equal(headV3(RUN, "B-D0"), null, "fehlende Konfiguration → keine Kopfzahlen");
});

test("Regelvergleich: Differenz zur eigenen D0-Zeile, Netto je Tick, MC-Anteil, Holm, robust", () => {
  const [d0, d5] = ruleRows(RUN, "A");
  assert.equal(d0.diff, 0);
  assert.equal(d5.diff, -65.5);
  assert.deepEqual(d5.net, [3784, 3605]);
  assert.equal(d5.passed21, 4); assert.equal(d5.passed60, 49);
  assert.equal(d5.mc21, 0.0096); assert.equal(d5.mc30, 0.0478);
  assert.equal(d5.pHolm, 1); assert.equal(d5.robust, false);
  assert.equal(d0.pHolm, null, "Basis hat keinen Test");
  assert.equal(cfgKey("C", "D3"), "C-D3");
});

test("Gründe: feste Reihenfolge, Anteil, fehlende Daten getrennt", () => {
  const rows = reasonRows({ n: 183, primary: { bestanden: 2, "7": 1, "1": 180 }, flags: { "1": 181, "2": 67 }, missingData: 34 });
  assert.deepEqual(rows.map((r) => r.key), ["bestanden", "6", "7", "4", "5", "1", "2", "3", "8"]);
  assert.equal(rows.find((r) => r.key === "1").count, 180);
  assert.equal(rows.find((r) => r.key === "2").flagged, 67);
  assert.equal(rows.at(-1).count, 34);
  assert.ok(Math.abs(rows.reduce((s, r) => s + r.share, 0) - 1) < 1e-9);
});

test("Kontoabfrage lässt Standardwerte weg", () => {
  assert.equal(accountQueryV3({ cfg: "A-D5", start: "2026-07-15" }), "cfg=A-D5&start=2026-07-15");
  assert.equal(accountQueryV3({ cfg: "B-D3", start: "2026-07-15", qty: 1, slip: 2, h: 30 }), "cfg=B-D3&start=2026-07-15&qty=1&slip=2&h=30");
});

test("Direktlink auf den V3-Bericht überlebt die Normalisierung", () => {
  const q = new URLSearchParams("view=results&lv3=lv3-20261207-043012&lv3tab=fenster&lv3c=B&lv3v=D5&lv3w=30&lv3d=2026-07-15&lv3r=2026-11-10|NewYork");
  const { params, changed } = normalizeBacktestingParams(q);
  assert.equal(changed, false);
  for (const k of ["lv3", "lv3tab", "lv3c", "lv3v", "lv3w", "lv3d", "lv3r"]) assert.equal(params.get(k), q.get(k), k);
});
