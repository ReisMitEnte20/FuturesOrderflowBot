// ATAS-Demo-Bot: Statusfarben unterscheiden „Feed lebt, kein Signal“ von „Feed unterbrochen“; Replay zeigt nur Bekanntes; Auszahlungen: Null ≠ unbekannt.
import { test } from "node:test";
import assert from "node:assert/strict";
import { nowTone, eventsAt, tickIndexAt, barsAt, protectionAt, modelProtectionAt, replayStart, payoutHeadline } from "../src/lib/demoApi.ts";

test("Feed lebt ohne Signal sieht anders aus als Feed unterbrochen", () => {
  const a = nowTone({ state: "wartet", feed: "lebt", adapterReporting: true });
  const b = nowTone({ state: "wartet", feed: "unterbrochen", adapterReporting: true });
  assert.notEqual(a.tone, b.tone);
  assert.equal(a.word, "WARTET · FEED LEBT");
  assert.equal(b.word, "FEED UNTERBROCHEN");
  assert.equal(nowTone({ state: "gesperrt", feed: "lebt", adapterReporting: true }).tone, "stop");
  assert.equal(nowTone({ state: "Position", feed: "lebt", adapterReporting: true }).word, "POSITION");
  assert.equal(nowTone({ state: "wartet", feed: "lebt", adapterReporting: false }).word, "AUS");
});

const T = Date.parse("2026-12-14T15:00:00Z");
const ev = [
  { t: T, type: "signal", label: "Signal", px: 100, stop: null, target: null, fillKind: null, side: "Long" },
  { t: T + 2000, type: "fill", label: "fill", px: 100.5, stop: null, target: null, fillKind: "ATAS-Demo-Fill", side: "Long" },
  { t: T + 2500, type: "protect-send", label: "Schutz", px: 100.5, stop: 90, target: 121.5, fillKind: null, side: "Long" },
  { t: T + 540000, type: "exit", label: "Ausstieg", px: null, stop: null, target: null, fillKind: null, side: "Long" },
];

test("Rückspulen blendet spätere Fills, Stopänderungen und Ausstieg aus", () => {
  assert.equal(eventsAt(ev, T + 1000).length, 1);
  assert.deepEqual(protectionAt(ev, T + 1000), { stop: null, target: null });
  assert.deepEqual(protectionAt(ev, T + 3000), { stop: 90, target: 121.5 });
  assert.deepEqual(protectionAt(ev, T + 600000), { stop: null, target: null });
  assert.equal(eventsAt(ev, T + 3000).length, 3);
  const mev = [{ t: T, type: "model-fill", label: "", px: 1, stop: 0, target: 3, fillKind: "Modell-Fill", side: "Long" }, { t: T + 60000, type: "model-exit", label: "", px: 3, stop: null, target: null, fillKind: "Modell-Fill", side: "Long" }];
  assert.deepEqual(modelProtectionAt(mev, T - 1), { stop: null, target: null });
  assert.deepEqual(modelProtectionAt(mev, T + 1), { stop: 0, target: 3 });
  assert.deepEqual(modelProtectionAt(mev, T + 60000), { stop: null, target: null });
});

test("Tickindex und Minutendaten: nichts aus der Zukunft", () => {
  const ticks = [{ t: T, p: 1, v: 1, s: 1 }, { t: T + 10, p: 2, v: 1, s: -1 }, { t: T + 20, p: 3, v: 1, s: 1 }];
  assert.equal(tickIndexAt(ticks, T - 1), -1);
  assert.equal(tickIndexAt(ticks, T + 10), 1);
  assert.equal(tickIndexAt(ticks, T + 99), 2);
  const bars = [{ t: "2026-12-14T15:00:00Z", o: 1, h: 2, l: 0, c: 1, v: 1 }, { t: "2026-12-14T15:01:00Z", o: 1, h: 2, l: 0, c: 1, v: 1 }];
  assert.equal(barsAt(bars, T + 59_999).length, 0);
  assert.equal(barsAt(bars, T + 60_000).length, 1);
});

test("Replay beginnt kurz vor dem Signal, nicht vor Datenbeginn", () => {
  assert.equal(replayStart({ startMs: T - 900000, trade: { decidedAt: "2026-12-14T15:00:00Z" } }), T - 120000);
  assert.equal(replayStart({ startMs: T - 60000, trade: { decidedAt: "2026-12-14T15:00:00Z" } }), T - 60000);
});

test("Auszahlungen: wer Geld bekam, Summe, Null getrennt von unbekannt", () => {
  const cut = (known, received) => ({ cut: "", state: "", known, received, requested: 0, pending: 0, paidCount: received > 0 ? 1 : 0, tradingPnl: 0, first: 0, second: 0, further: 0 });
  const acc = (fundedStart, e, f) => ({ start: "", obsLimit: "", obsWhy: "", passDay: null, fundedStart, evalLostDay: null, fundedLostDay: null, liveDay: null, payouts: [],
    fromEval: { "60": e }, fromFunded: f ? { "60": f } : null, segEval: [], segFunded: null, fixedEval: [], endState: "", endBalance: 0 });
  const run = { runId: "mny-x", days: 10, firstDay: "2026-01-02", lastDay: "2026-01-15",
    accounts: { k: [acc("2026-01-05", cut(true, 450), cut(true, 450)), acc(null, cut(true, 0), null), acc("2026-01-06", cut(false, 0), cut(false, 0))] } };
  const e = payoutHeadline(run, "k", "eval", 60);
  assert.deepEqual([e.known, e.unknown, e.withMoney, e.zero, e.total], [2, 1, 1, 1, 450]);
  const f = payoutHeadline(run, "k", "funded", 60);
  assert.deepEqual([f.known, f.unknown, f.withMoney, f.zero], [1, 1, 1, 0]);
});
