// LucidFlex 50K: Kontokennzahlen zum Tag (EOD-Trailing, Lock, Auszahlung → MLL fest), Linien der Equity-Kurve, Startraster,
// datengetriebene Antworten, Abfrage nur mit Schlüsselfeldern, Direktlinks überleben die Navigation. Synthetische Werte.
import { test } from "node:test";
import assert from "node:assert/strict";
import { accountAt, mllAfter, equityLines, monthGroups, lucidAnswers, keyQuery, aggOf } from "../src/lib/lucidApi.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const P = { id: "lucidflex-50k", name: "LucidFlex 50K", source: "", startBalance: 50000, profitTarget: 3000, maxLossLimit: 2000, lockedMllOffset: 100, dailyLossLimit: 1200,
  dailyLossInFunded: true, consistencyPct: 0.4, minTradingDays: 3, maxMicrosEval: 40, profitSplit: 0.9, qualifyingDays: 5, minDayProfit: 150, minPayout: 500, maxPayoutPct: 0.5,
  maxPayout: 2000, maxPayouts: 5, scaling: [] };
const cons = (total, best, days) => ({ totalProfit: total, bestDay: best, pct: total > 0 ? Math.round((best / total) * 1000) / 10 : null, missingToTarget: Math.max(0, Math.max(3000, best / 0.4) - total),
  extraForConsistency: Math.max(0, best / 0.4 - 3000), requiredProfit: Math.max(3000, best / 0.4), tradingDays: days });
const D = (o) => ({ day: "2026-03-02", phase: "Evaluation", trades: 1, skipped: 0, dayStart: 50000, dayPnl: 0, balance: 50000, intradayLow: 50000, highEod: 50000, mll: 48000,
  dllLevel: 48800, consistency: cons(0, 0, 0), qualDays: 0, cycleNet: 0, possiblePayout: 0, payout: 0, maxMicros: 3, event: null, breach: null, uncertain: false, ...o });

test("mllAfter: EOD-Trailing vom höchsten Tagesschluss, Lock bei 50.100, nach Auszahlung fest", () => {
  assert.equal(mllAfter(P, { highEod: 50900, mll: 48000 }), 48900);
  assert.equal(mllAfter(P, { highEod: 52100, mll: 49500 }), 50100, "Tagesschluss 52.100 sperrt");
  assert.equal(mllAfter(P, { highEod: 52500, mll: 50100 }), 50100, "gesperrt bleibt gesperrt");
  assert.equal(mllAfter(P, { highEod: 51000, mll: 49000 }, true), 50100, "nach Auszahlung fest");
});

test("accountAt: Fortschritt gegen den erforderlichen Gewinn (Consistency), verbleibender Drawdown, DLL nächster Tag", () => {
  const days = [D({ day: "2026-03-02", dayPnl: 1600, balance: 51600, highEod: 51600, consistency: cons(1600, 1600, 1) }),
    D({ day: "2026-03-03", dayPnl: 900, balance: 52500, highEod: 52500, mll: 49600, consistency: cons(2500, 1600, 2) })];
  const x = accountAt(P, days, 1);
  assert.equal(x.required, 4000, "1.600 / 0,4");
  assert.equal(x.progress, 2500 / 4000);
  assert.equal(x.remainingProfit, 1500);
  assert.equal(x.nextMll, 50100, "Schluss 52.500 ≥ 52.100 → fest");
  assert.equal(x.remainingDrawdown, 2400);
  assert.equal(x.nextDll, 51300);
  assert.equal(x.consistencyPct, 64);
  const neg = accountAt(P, [D({ dayPnl: -300, balance: 49700, consistency: cons(-300, 0, 1) })], 0);
  assert.equal(neg.progress, 0); assert.equal(neg.consistencyPct, null); assert.equal(neg.required, 3000);
});

test("accountAt: Funded – Auszahlung, Trader-Anteil 90 %, MLL danach fest, verloren → kein Drawdown", () => {
  const days = [D({ phase: "Funded", balance: 51000, highEod: 51000, mll: 48000, consistency: null, qualDays: 5, cycleNet: 1000, possiblePayout: 0, payout: 500 }),
    D({ day: "2026-03-03", phase: "Funded", balance: 50600, highEod: 51000, mll: 50100, consistency: null, qualDays: 0, cycleNet: 100, possiblePayout: 300 })];
  const a = accountAt(P, days, 0);
  assert.equal(a.traderShare, 450); assert.equal(a.nextMll, 50100); assert.equal(a.progress, null); assert.equal(a.payoutsSoFar, 1);
  const b = accountAt(P, days, 1);
  assert.equal(b.requestable, false, "Zyklus neu, < 5 Tage, < 500");
  const dead = accountAt(P, [D({ phase: "Funded", balance: 48000, mll: 48000, breach: "MLL", consistency: null })], 0);
  assert.equal(dead.dead, true); assert.equal(dead.remainingDrawdown, 0); assert.equal(dead.nextDll, null);
});

test("equityLines: Ziel nur in der Evaluation, Auszahlungen/Verletzungen als Indizes, Phasenwechsel", () => {
  const days = [D({ consistency: cons(0, 0, 0) }), D({ consistency: cons(2000, 1500, 2), breach: "DLL" }), D({ phase: "Funded", consistency: null, payout: 600 })];
  const L = equityLines(P, days);
  assert.deepEqual(L.target, [53000, 53750, null]);
  assert.deepEqual(L.payouts, [2]); assert.deepEqual(L.breaches, [1]); assert.equal(L.phaseSwitch, 2);
});

test("monthGroups + keyQuery: Raster nach Monat, Abfrage ohne Zustandsfelder", () => {
  const g = monthGroups([{ start: "2026-01-02" }, { start: "2026-01-05" }, { start: "2026-02-02" }]);
  assert.deepEqual(g.map((x) => [x.month, x.items.length]), [["2026-01", 2], ["2026-02", 1]]);
  const q = keyQuery({ variant: "A", micros: 3, slip: 1, mode: "offen", tab: "account", start: null }, "2026-01-02");
  assert.equal(q, "variant=A&micros=3&slip=1&mode=offen&start=2026-01-02");
});

test("lucidAnswers: 10 Antworten aus den Aggregaten, Modi getrennt wenn verschieden", () => {
  const ag = (variant, micros, slip, mode, o = {}) => ({ variant, micros, slip, mode, starts: 10, passed: 6, failed: 0, incomplete: 4, avgTradingDays: 20, medianTradingDays: 19,
    avgCalendarDays: 60, minTradingDays: 5, maxTradingDays: 40, consistencyBlockedPassed: 1, consistencyBlockedOpen: 0, minDaysBlocked: 0, failedUncertain: 0, failedByDllPath: 0,
    avgDllHits: 0, medianMinBuffer: 1200, fundedStarted: 6, fundedLost: 0, fundedLive: 0, fundedIncomplete: 6, withPayout: 2, avgPayouts: 0.5, avgTraderPayout: 400,
    medianDaysToFirstPayout: 30, fundedUncertain: 0, ...o });
  const run = { sizes: [1], slippages: [1, 3], aggregates: [] };
  for (const v of ["A", "B"]) for (const s of [1, 3]) for (const m of ["offen", "realisiert"])
    run.aggregates.push(ag(v, 1, s, m, v === "A" && m === "offen" ? { failed: 2, failedUncertain: 2, passed: 4 } : {}));
  const a = lucidAnswers(run);
  assert.equal(a.length, 10);
  assert.match(a[0].a[0], /^A: 1 MNQ 4\/10 \| 6\/10$/);
  assert.match(a[1].a[0], /2 \(2 unsicher\) \| 0/);
  assert.equal(a[7].a[0], "1 MNQ bestanden +2, verloren -2 | bestanden 0, verloren 0");
  assert.equal(aggOf(run, { variant: "B", micros: 1, slip: 3, mode: "realisiert" }).passed, 6);
});

test("Direktlinks LucidFlex überleben die Navigation", () => {
  const r = normalizeBacktestingParams(new URLSearchParams("view=results&lf=lucid-20261207-000539&lftab=account&lfv=B&lfz=4&lfp=2&lfm=realisiert&lfd=2026-01-02"));
  assert.equal(r.view, "results"); assert.equal(r.changed, false);
  for (const k of ["lf", "lftab", "lfv", "lfz", "lfp", "lfm", "lfd"]) assert.ok(r.params.get(k), k);
});
