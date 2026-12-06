// MNQ Orderflow Scalper im Dashboard (node --test): Direktlinks überleben die URL-Normalisierung, Urteil aus gespeicherten Zahlen,
// Stop-Treppe erst ab Gültigkeit und nur bis zur Uhr (kein Vorgriff), Vergleichszeilen. Synthetische Werte – keine Marktdaten.
import { test } from "node:test";
import assert from "node:assert/strict";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";
import { compareRows, cumulative, quartersOf, stopPath, verdictOf } from "../src/lib/scalpApi.ts";

const metrics = (net, trades = 100, pf = 0.9) => ({ trades, net, profitFactor: pf, winRate: 40, expectancy: net / trades, maxDrawdown: 500, maxLosingStreak: 7, avgHoldMinutes: 4, ambiguous: 2 });
const mc = (loss) => ({ methods: [{ key: "dayblock", lossProbability: loss }] });
const variant = (id, net, opts = {}) => ({
  id, label: `${id} Label`, signals: 10, signalsLong: 5, signalsShort: 5, comboOrigin: {},
  plans: [{ plan: "fixed", label: "Fest", skips: {}, accounts: [
    { key: "London", label: "London", sessions: 228, trades: 60, tradesPerSession: 0.26, metrics: metrics(net / 2, 60) },
    { key: "NewYork", label: "New York", sessions: 220, trades: 40, tradesPerSession: 0.18, metrics: metrics(net / 2, 40) },
    { key: "Beide", label: "London + New York", sessions: 448, trades: 100, tradesPerSession: 0.22, metrics: metrics(net, 100, opts.pf ?? 0.9) },
  ] }],
  costStress: [1, 2, 3].map((s) => ({ slippageTicks: s, net: net - (s - 1) * 100 })), withoutBestDays: { "5": opts.wb5 ?? net - 300 },
  monteCarlo: mc(opts.loss ?? 60), monthly: [], daily: [],
});

test("Scalper-Direktlinks bleiben in Ergebnisse und Replay erhalten", () => {
  const r = normalizeBacktestingParams(new URLSearchParams("view=results&scalp=scalp-1&stab=manage&svar=lvn&splan=atr&sacc=London"));
  assert.equal(r.view, "results");
  for (const [k, v] of [["scalp", "scalp-1"], ["stab", "manage"], ["svar", "lvn"], ["splan", "atr"], ["sacc", "London"]]) assert.equal(r.params.get(k), v);
  const p = normalizeBacktestingParams(new URLSearchParams("view=replay&scalp=scalp-1&svar=combo&splan=be&rid=42"));
  assert.equal(p.view, "replay");
  assert.equal(p.params.get("rid"), "42");
  assert.equal(p.params.get("splan"), "be");
});

test("Urteil: verlierende Variante fällt mit Gründen durch, robuste besteht", () => {
  const bad = verdictOf(variant("vwap", -1000));
  assert.equal(bad.ok, false);
  assert.ok(bad.reasons.includes("Netto nach Kosten ≤ 0"));
  assert.ok(bad.reasons.some((r) => r.startsWith("Profit-Faktor")));
  const good = verdictOf(variant("x", 5000, { pf: 1.4, wb5: 2000, loss: 1 }));
  assert.deepEqual(good, { ok: true, reasons: [] });
  const fragile = verdictOf(variant("y", 400, { pf: 1.1, wb5: -50, loss: 20 }));
  assert.equal(fragile.ok, false);
  assert.ok(fragile.reasons.includes("ohne die 5 besten Tage negativ"));
});

test("Stop-Treppe: Änderungen erst ab Gültigkeit, nichts nach der Uhr oder außerhalb der Position", () => {
  const t0 = Date.parse("2026-03-03T08:00:00Z"), m = 60_000;
  const times = Array.from({ length: 10 }, (_, i) => t0 + i * m);
  const path = stopPath(times, t0 + 2 * m, t0 + 7 * m, 100, [{ effectiveFrom: new Date(t0 + 5 * m).toISOString(), to: 102 }], 6);
  assert.deepEqual(path, [null, null, 100, 100, 100, 102, 102, null, null, null]);
});

test("Vergleich: V1-Zeile zuerst, Stress und MC nur im gemeinsamen Konto; kumuliert und Quartale", () => {
  const run = {
    v1: { sessions: 426, metrics: metrics(3880, 142, 1.87), london: metrics(1000, 60), newYork: metrics(2880, 82), costStress: [1, 2, 3].map((s) => ({ slippageTicks: s, net: 3880 - s })), withoutBestDays: { "5": 1839 }, monteCarlo: mc(0.1) },
    variants: [variant("combo", -7900)],
  };
  const both = compareRows(run, "Beide");
  assert.equal(both[0].id, "v1");
  assert.equal(both[1].net, -7900);
  assert.deepEqual(both[1].stress, [-7900, -8000, -8100]);
  const lon = compareRows(run, "London");
  assert.deepEqual(lon[1].stress, [null, null, null]);
  assert.equal(lon[1].mcLossPct, null);
  assert.deepEqual(cumulative([{ day: "2026-01-03", net: 5 }, { day: "2026-01-02", net: -2 }]).map((x) => x.value), [-2, 3]);
  assert.deepEqual(quartersOf([{ key: "2026-01", trades: 2, net: 10 }, { key: "2026-03", trades: 1, net: -4 }, { key: "2026-04", trades: 3, net: 1 }]).map((q) => [q.key, q.trades, q.net]),
    [["2026-Q1", 3, 6], ["2026-Q2", 3, 1]]);
});
