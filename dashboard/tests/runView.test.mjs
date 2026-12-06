// Ergebnisse: Equity und zeitgleicher Drawdown aus geschlossenen Trades; Kennzahlen aus denselben Trades, fehlende Werte = null.
import { test } from "node:test";
import assert from "node:assert/strict";
import { equitySeries, tradeFigures } from "../src/lib/runView.ts";

const trades = [
  { t: 3000, net: -50, fees: 0.78 }, { t: 1000, net: 100, fees: 0.78 }, { t: 2000, net: -30, fees: 0.78 }, { t: 4000, net: 80, fees: 0.78 },
];

test("Equity ist zeitlich sortiert und kumuliert, Drawdown liegt auf derselben Zeitachse", () => {
  const s = equitySeries(trades);
  assert.deepEqual(s.t, [1000, 2000, 3000, 4000]);
  assert.deepEqual(s.equity, [100, 70, 20, 100]);
  assert.deepEqual(s.drawdown, [0, -30, -80, 0]);
});

test("Kennzahlen: Netto, PF, Quote, Serien, Max-Drawdown, Gebühren", () => {
  const f = tradeFigures(trades);
  assert.equal(f.trades, 4);
  assert.equal(f.net, 100);
  assert.equal(f.fees, 3.12);
  assert.equal(f.profitFactor, 180 / 80);
  assert.equal(f.winRate, 0.5);
  assert.equal(f.expectancy, 25);
  assert.equal(f.maxDrawdown, 80);
  assert.equal(f.longestLossStreak, 2);
  assert.equal(f.longestWinStreak, 1);
});

test("ohne Verlusttrade ist der Profit Factor nicht definiert (null statt erfundener Zahl); unbekannte Gebühren bleiben null", () => {
  const f = tradeFigures([{ t: 1, net: 5 }, { t: 2, net: 7 }]);
  assert.equal(f.profitFactor, null);
  assert.equal(f.fees, null);
  const e = tradeFigures([]);
  assert.equal(e.winRate, null);
  assert.equal(e.expectancy, null);
  assert.equal(e.maxDrawdown, 0);
});
