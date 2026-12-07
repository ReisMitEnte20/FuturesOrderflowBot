// LucidFlex 21 Tage: Replay zeigt beim Zurückspulen nichts Späteres, Kalender endet an Tag 21 (Start + 20), Tagesangaben, Kontoabfrage,
// Direktlinks überleben die Navigation. Synthetische Werte.
import { test } from "node:test";
import assert from "node:assert/strict";
import { replayAt, calendar21, dayInfo, accountQuery21, modeRange } from "../src/lib/l21Api.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const t = (m) => `2026-06-10T07:${String(m).padStart(2, "0")}:00Z`;
const RP = {
  day: "2026-06-10", session: "London", startUtc: t(0), endUtc: "2026-06-10T10:00:00Z", closeOutUtc: "2026-06-10T09:55:00Z", tick: 0.25,
  rangeHigh: 100, rangeLow: 99, rangeKnownAt: t(15), activation: t(19), activationClose: t(20), long: true, pullback: t(21), confirm: t(22),
  price: { long: true, decidedAt: t(23), refPrice: 101.5, stop: 99.5 }, priceBlock: null,
  delta: null, deltaBlock: "Delta-Bedingung nicht erfüllt",
  bars: Array.from({ length: 40 }, (_, i) => ({ t: t(i), open: 100, high: 101, low: 99, close: 100, delta: i % 2 ? 3 : -3, vwap: 100 })),
  fives: [], trades: [{ id: 500001, kind: "OIP-P", long: true, entryUtc: t(23), exitUtc: t(30), entry: 101.75, stop: 99.5, target: 106.25, exit: 106.25, exitReason: "TakeProfit", net1: 8 }],
};

test("Replay: nur Kerzen und Ereignisse bis zum Schluss der aktuellen Kerze", () => {
  const a = replayAt(RP, 14, false);
  assert.equal(a.bars.length, 15);
  assert.equal(a.range, true, "Range bekannt ab 07:15 = Schluss der 15. Kerze");
  assert.equal(replayAt(RP, 13, false).range, false);
  assert.equal(a.activation, null);
  const b = replayAt(RP, 21, false);
  assert.equal(b.activation, t(19)); assert.equal(b.pullback, t(21)); assert.equal(b.confirm, null); assert.equal(b.signal, null);
  const c = replayAt(RP, 22, false);
  assert.equal(c.confirm, t(22)); assert.equal(c.signal?.refPrice, 101.5);
  assert.deepEqual(c.trades, [], "Fill erst ab Open der nächsten Kerze sichtbar");
  const d = replayAt(RP, 23, false);
  assert.deepEqual(d.trades, [{ id: 500001, kind: "OIP-P", entered: true, exited: false }]);
  assert.equal(replayAt(RP, 29, false).trades[0].exited, true);
  // Zurückspulen: derselbe Stand wie vorher, kein Wissen aus späteren Kerzen
  assert.deepEqual(replayAt(RP, 21, false), b);
  assert.equal(replayAt(RP, 39, true).signal, null, "Delta-Variante ohne Signal bleibt leer");
});

test("Kalender: Tag 21 = Start + 20, Wochen Mo–So", () => {
  const c = calendar21("2026-01-05", 21);
  assert.equal(c.length, 21);
  assert.equal(c[20].day, "2026-01-25");
  assert.equal(c[0].dow, 0); assert.equal(c[20].dow, 6); assert.equal(c[20].week, 2);
  const w = calendar21("2026-01-07", 21);
  assert.equal(w[0].dow, 2); assert.equal(w[0].week, 0); assert.equal(w[5].week, 1);
  assert.equal(calendar21("2026-03-26", 22)[21].day, "2026-04-16");
});

test("Tagesangaben: Restbetrag, bester Tag, Setups, Sperrgrund; Wochenende ohne Angaben", () => {
  const acc = { result: { days: [{ day: "2026-01-05", phase: "Evaluation", trades: 1, skipped: 1, skipReason: "x", dayPnl: 300, balance: 50300, intradayLow: 50000, mll: 48000, dllLevel: 48800,
    profit: 300, bestDay: 300, consistencyPct: 100, required: 3000, tradingDays: 1, status: "WAITING_FOR_SETUP", category: "Gewinntag", event: null }],
    events: [{ seq: 2, at: "", day: "2026-01-05", phase: "Evaluation", kind: "Übersprungen", status: "POSITION_OPEN", reason: "Position offen", tradeId: 1, net: null }],
    taken: [{ day: "2026-01-05", phase: "Evaluation", id: 600001, kind: "OIP-D", qty: 3, net: 300 }] } };
  const d = dayInfo(acc, "2026-01-05");
  assert.equal(d.remaining, 2700); assert.equal(d.best, 300); assert.deepEqual(d.setups, ["OIP-D 3 MNQ +300"]); assert.equal(d.block, "Position offen");
  assert.equal(dayInfo(acc, "2026-01-10").dayPnl, null);
});

test("Kontoabfrage und Modus-Spanne", () => {
  assert.equal(accountQuery21({ model: "M4", start: "2026-03-02" }), "model=M4&start=2026-03-02");
  assert.equal(accountQuery21({ model: "M1", start: "2026-03-02", qty: 1, slip: 2, mode: "Realized", h: 30 }), "model=M1&start=2026-03-02&qty=1&slip=2&mode=Realized&h=30");
  const a = (mode, passed, lost) => ({ model: "M4", h: 21, qty: 3, slip: 1, mode, passed, lost });
  assert.deepEqual(modeRange({ aggregates: [a("OpenSure", 2, 1), a("OpenMax", 1, 2), a("Realized", 3, 0)] }, "M4", 21), { passed: { min: 1, max: 3 }, lost: { min: 0, max: 2 } });
});

test("Direktlinks des 21-Tage-Berichts überleben die Navigation", () => {
  const q = new URLSearchParams("view=results&l21=l21-20261207-031238&l21tab=replay&l21h=30&l21q=1&l21p=2&l21m=M3&l21d=2026-03-02&l21t=2026-03-04&l21r=2026-03-04|London&l21s=22&l21x=p");
  const { params, changed } = normalizeBacktestingParams(q);
  assert.equal(changed, false);
  for (const k of ["l21", "l21tab", "l21h", "l21q", "l21p", "l21m", "l21d", "l21t", "l21r", "l21s", "l21x"]) assert.equal(params.get(k), q.get(k), k);
});
