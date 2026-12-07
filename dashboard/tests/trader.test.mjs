// LucidFlex Intelligent Trader: Sprungmarken im Konto-Replay (keine Zukunft), Stand bis Schritt, kumulierte Inzidenz, Vergleichstabelle,
// Kontoabfrage nur mit Schlüsselfeldern, Startkalender, Direktlinks überleben die Navigation. Synthetische Werte.
import { test } from "node:test";
import assert from "node:assert/strict";
import { jumpsOf, knownAt, cifAt, compareRows, accountQuery, calendarCells, aggOf, pct, weekBins } from "../src/lib/traderApi.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const ev = (seq, day, kind, extra = {}) => ({ seq, at: `${day}T15:00:00Z`, day, phase: "Evaluation", kind, status: "WAITING_FOR_SETUP", reason: "", balance: 50000, profit: 0, dayPnl: 0,
  bestDay: 0, consistencyPct: null, required: 3000, dllLevel: 48800, mll: 48000, buffer: 2000, tradingDays: 0, winDays: 0, qualDays: 0, tradeId: null, long: null, qty: 0,
  entry: null, stop: null, target: null, exit: null, net: null, riskUsd: null, maxQty: 0, ...extra });

const EVENTS = [
  ev(0, "2026-01-02", "Tagesende", { reason: "kein Signal" }),
  ev(1, "2026-01-05", "Einstieg", { tradeId: 1, qty: 3 }),
  ev(2, "2026-01-05", "Ausstieg", { tradeId: 1, net: 600, balance: 50600 }),
  ev(3, "2026-01-05", "Tagesende", { balance: 50600 }),
  ev(4, "2026-01-06", "Einstieg", { tradeId: 2, qty: 3 }),
  ev(5, "2026-01-06", "Tagessperre", { tradeId: 2, net: -1200, balance: 49400 }),
  ev(6, "2026-01-06", "Tagesende", { balance: 49400 }),
  ev(7, "2026-01-07", "Einstieg", { tradeId: 3, qty: 3 }),
  ev(8, "2026-01-07", "Ausstieg", { tradeId: 3, net: 3800, balance: 53200, status: "EVALUATION_PASSED" }),
  ev(9, "2026-01-07", "Tagesende", { balance: 53200, status: "EVALUATION_PASSED" }),
  { ...ev(10, "2026-01-08", "Tagesende", { balance: 50000, reason: "Auszahlung 1: 1.000" }), phase: "Funded" },
  { ...ev(11, "2026-01-09", "Verletzung", { tradeId: 4, net: -2000, balance: 48100 }), phase: "Funded" },
];

test("Sprungmarken: erster Trade, Gewinner, Verlierer, DLL, Bestehen, Auszahlung, Verlust", () => {
  const j = Object.fromEntries(jumpsOf(EVENTS).map((x) => [x.key, x.idx]));
  assert.equal(j.first, 1);
  assert.equal(j.best, 8);
  assert.equal(j.worst, 11);
  assert.equal(j.dll, 5);
  assert.equal(j.pass, 9);
  assert.equal(j.payout, 10);
  assert.equal(j.breach, 11);
  assert.ok(j.dd >= 0);
  const order = jumpsOf(EVENTS).map((x) => x.idx);
  assert.deepEqual(order, [...order].sort((a, b) => a - b), "nach Zeit sortiert");
});

test("Stand bis Schritt: nur abgeschlossene Tage bekannt, keine Zukunft", () => {
  const k = knownAt(EVENTS, 4);
  assert.equal(k.event.seq, 4);
  assert.deepEqual([...k.knownDays], ["2026-01-02", "2026-01-05"]);
  assert.equal(k.trades, 1);
  assert.equal(knownAt(EVENTS, 999).event.seq, 11);
  assert.equal(knownAt(EVENTS, -5).event.seq, 0);
});

test("Kumulierte Inzidenz: Wert am letzten Zeitpunkt ≤ t", () => {
  const c = { t: [1, 2, 3, 14, 20], pass: [0, 0.1, 0.1, 0.2, 0.5], fail: [0, 0, 0.05, 0.05, 0.1], atRisk: [10, 9, 8, 7, 5] };
  assert.deepEqual(cifAt(c, 0), { pass: 0, fail: 0, atRisk: 10 });
  assert.deepEqual(cifAt(c, 14), { pass: 0.2, fail: 0.05, atRisk: 7 });
  assert.deepEqual(cifAt(c, 16), { pass: 0.2, fail: 0.05, atRisk: 7 });
});

test("Vergleichstabelle folgt Szenario-Reihenfolge und Modus", () => {
  const P = { median: 50, n: 1, min: 1, p10: 1, p25: 1, p75: 1, p90: 1, max: 1 };
  const agg = (key, mode, passed) => ({ key, label: `${key} · x`, risk: key.includes("R1") ? "R1" : "R0", mode, starts: 231, passed, failed: 0, incomplete: 0, within14Cal: 2, observable14: 222,
    cal: P, exch: P, maxDdMax: 1000, dllEvents: 0, mllEvents: 0, fundedStarted: passed, withPayout: 1, firstPayoutCal: P, avgTraderPerFunded: 10, lostAfterPayout: 0 });
  const run = { scenarios: [{ key: "A-R0-3", contracts: 3, budget: 0 }, { key: "A-R1-250", contracts: 1, budget: 250 }],
    aggregates: [agg("A-R1-250", "OpenSure", 5), agg("A-R0-3", "OpenSure", 7), agg("A-R0-3", "Realized", 9)] };
  const rows = compareRows(run, "OpenSure");
  assert.deepEqual(rows.map((r) => r.key), ["A-R0-3", "A-R1-250"]);
  assert.equal(rows[0].size, "3 MNQ");
  assert.equal(rows[1].size, "Budget 250");
  assert.equal(rows[0].passed, 7);
  assert.equal(aggOf(run, { scenario: "A-R0-3", mode: "Realized" }).passed, 9);
  assert.equal(pct(1, 3), 33.3);
});

test("Kontoabfrage: nur Schlüsselfelder, Standardwerte weggelassen", () => {
  assert.equal(accountQuery({ scenario: "A-R0-3", mode: "OpenSure" }), "scenario=A-R0-3&mode=OpenSure");
  assert.equal(accountQuery({ scenario: "B-R0-4", mode: "Realized", start: "2026-03-02", payout: "P1" }), "scenario=B-R0-4&mode=Realized&start=2026-03-02&payout=P1");
  assert.equal(accountQuery({ scenario: "A-R0-3", mode: "OpenSure", single: true, rebuy: true }), "scenario=A-R0-3&mode=OpenSure&single=true&rebuy=true");
});

test("Startkalender: Wochentag Mo=0, fortlaufende Wochen", () => {
  const sims = [{ start: "2026-01-02", evalStatus: "bestanden", calDays: 10 }, { start: "2026-01-05", evalStatus: "verloren", calDays: null }];
  const c = calendarCells(sims);
  assert.equal(c[0].dow, 4);
  assert.equal(c[1].dow, 0);
  assert.equal(c[1].week, c[0].week + 1);
});

test("Wochenklassen: nur bestandene Konten, 14 Tage = Klassen 1 und 2", () => {
  const sims = [7, 8, 14, 15, 30].map((c) => ({ evalStatus: "bestanden", calDays: c })).concat([{ evalStatus: "verloren", calDays: null }, { evalStatus: "unvollständig", calDays: null }]);
  assert.deepEqual(weekBins(sims), [1, 2, 1, 0, 1]);
  assert.deepEqual(weekBins([]), [0]);
});

test("Direktlinks des Intelligent Trader überleben die Navigation", () => {
  const q = new URLSearchParams("view=results&lt=ltr-20261207-005527&lttab=replay&lts=B-R0-4&ltm=Realized&ltd=2026-03-02&ltp=P1&lte=12&ltx=single");
  const { params, view, changed } = normalizeBacktestingParams(q);
  assert.equal(view, "results");
  assert.equal(changed, false);
  for (const k of ["lt", "lttab", "lts", "ltm", "ltd", "ltp", "lte", "ltx"]) assert.equal(params.get(k), q.get(k), k);
  const r = normalizeBacktestingParams(new URLSearchParams("view=replay&lt=ltr-1&v2=ofv2-x&v2s=5&v2c=s1-ny-poc&lttab=replay&lte=3"));
  assert.equal(r.params.get("lt"), "ltr-1");
  assert.equal(r.params.get("lte"), "3");
});
