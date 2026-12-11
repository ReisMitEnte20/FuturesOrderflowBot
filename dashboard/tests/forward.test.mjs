// Vorwärtstest B/R0: Zurückspulen blendet spätere Trades, Fills und Bot-Entscheidungen aus; laufende Kerze wächst Trade für Trade;
// Vergleichsregel ich ↔ Bot; keine Markierung = „nicht bewertet“; Stichtage in der Zukunft = „noch nicht erreicht“; Empfangsampel.
import { test } from "node:test";
import assert from "node:assert/strict";
import { minuteIndex, candlesAt, fullCandles, visibleBot, visibleMarks, sameOpportunity, compareSession, catsOf, cutText, liveVerdict, gap, NOT_RATED } from "../src/lib/forwardApi.ts";

const T0 = Date.parse("2026-12-14T14:30:00Z");
const ticks = [
  { t: T0 + 1_000, p: 100, v: 1, s: 1 }, { t: T0 + 20_000, p: 101, v: 2, s: 1 }, { t: T0 + 50_000, p: 99.5, v: 1, s: -1 },
  { t: T0 + 61_000, p: 99.75, v: 3, s: -1 }, { t: T0 + 90_000, p: 102, v: 1, s: 1 },
];
const sig = { id: 1, kind: "V1", session: "NewYork", day: "2026-12-14", long: true, decidedAt: "2026-12-14T14:31:00Z", refPrice: 100, stop: 99, entryUtc: "2026-12-14T14:31:00Z",
  entry: 100.25, exitUtc: "2026-12-14T14:40:00Z", exit: 104, exitReason: "Ziel", taken: true, qty: 3, net: 20, note: null };
const rule = { maxMinutes: 15, maxTicks: 40, rule: "" };
const mark = (o = {}) => ({ id: "m1", session: "NewYork", day: "2026-12-14", marketTime: "2026-12-14T14:33:00Z", capturedUtc: "2026-12-14T20:00:00Z", source: "x",
  mode: "später im blinden Replay markiert", modeClaimed: "–", verdict: "Long", trigger: 101, stop: 99, reason: null, amends: null, probe: false, ...o });

test("laufende Kerze wächst Trade für Trade, spätere Trades fließen nie ein", () => {
  const mi = minuteIndex(ticks);
  assert.equal(mi.length, 2);
  const a = candlesAt(ticks, mi, 1);
  assert.equal(a.length, 1); assert.deepEqual([a[0].o, a[0].h, a[0].l, a[0].c, a[0].v, a[0].partial], [100, 101, 100, 101, 3, true]);
  const b = candlesAt(ticks, mi, 2);
  assert.deepEqual([b[0].l, b[0].c, b[0].partial], [99.5, 99.5, false]);
  const c = candlesAt(ticks, mi, 3, fullCandles(ticks, mi));
  assert.equal(c.length, 2); assert.deepEqual([c[1].o, c[1].h, c[1].c, c[1].partial], [99.75, 99.75, 99.75, true]);
  // Zurückspulen: wieder genau der frühere Zustand
  assert.deepEqual(candlesAt(ticks, mi, 1), a);
});

test("Zurückspulen blendet spätere Fills und Bot-Entscheidungen aus; ohne „Bot einblenden“ nichts", () => {
  assert.deepEqual(visibleBot([sig], Date.parse("2026-12-14T14:45:00Z"), false), []);
  assert.equal(visibleBot([sig], Date.parse("2026-12-14T14:30:59Z"), true).length, 0);
  const mid = visibleBot([sig], Date.parse("2026-12-14T14:35:00Z"), true)[0];
  assert.equal(mid.showEntry, true); assert.equal(mid.showExit, false); assert.equal(mid.exit, null); assert.equal(mid.net, null);
  const end = visibleBot([sig], Date.parse("2026-12-14T14:40:00Z"), true)[0];
  assert.equal(end.exit, 104); assert.equal(end.net, 20);
  // zurück vor den Ausstieg: Ausstieg und Netto wieder weg
  assert.equal(visibleBot([sig], Date.parse("2026-12-14T14:39:59Z"), true)[0].net, null);
  assert.equal(visibleMarks([mark()], Date.parse("2026-12-14T14:32:00Z")).length, 0);
  assert.equal(visibleMarks([mark()], Date.parse("2026-12-14T14:33:00Z")).length, 1);
});

test("dieselbe Gelegenheit: Richtung, ≤ 15 Minuten, ≤ 40 Roh-Ticks", () => {
  assert.equal(sameOpportunity(sig, mark(), rule, 0.25), true);
  assert.equal(sameOpportunity(sig, mark({ verdict: "Short" }), rule, 0.25), false);
  assert.equal(sameOpportunity(sig, mark({ marketTime: "2026-12-14T14:46:01Z" }), rule, 0.25), false);
  assert.equal(sameOpportunity(sig, mark({ trigger: 110.25 }), rule, 0.25), false);
  assert.equal(sameOpportunity(sig, mark({ trigger: 110 }), rule, 0.25), true);
  assert.deepEqual(gap(sig, mark(), 0.25), { minutes: 2, ticks: 4, sameDir: true });
});

test("Kategorien: keine Markierung = nicht bewertet, nie „kein Setup“; Nachträge zählen nicht doppelt; freie Markierung = nur ich", () => {
  assert.deepEqual(compareSession([sig], [], rule, 0.25).cats, [NOT_RATED]);
  assert.deepEqual(compareSession([], [], rule, 0.25).cats, [NOT_RATED]);
  assert.deepEqual(compareSession([sig], [mark(), mark({ id: "m2", amends: "m1", trigger: 130 })], rule, 0.25).cats, ["Bot und ich"]);
  assert.deepEqual(compareSession([sig], [mark({ verdict: "Auslassen", trigger: null })], rule, 0.25).cats, ["nur Bot"]);
  assert.deepEqual(compareSession([], [mark()], rule, 0.25).cats, ["nur ich"]);
  assert.deepEqual(catsOf("Bot und ich 1 · nur ich 2"), ["Bot und ich", "nur ich"]);
  assert.deepEqual(catsOf("nicht bewertet"), [NOT_RATED]);
});

test("Stichtag in der Zukunft zeigt „noch nicht erreicht“ statt 0 USD", () => {
  const f = (n) => `${n} USD`;
  assert.equal(cutText({ h: 60, cut: "2027-02-11", state: "noch nicht erreicht", balance: null, net: null, buffer: null, toPass: null, payable: null, received: null, phase: "–" }, f), "noch nicht erreicht");
  assert.equal(cutText({ h: 14, cut: "2026-12-27", state: "erreicht", balance: 50100, net: 100, buffer: 2100, toPass: 2900, payable: 0, received: 0, phase: "Evaluation" }, f), "100 USD netto");
});

test("Empfangsampel: nur verbundenes MNQ mit Tick 0,25 und frischem Trade ist grün", () => {
  const st = (o) => ({ listener: { port: 5036, error: null }, state: { status: "verbunden", statusNote: "", instrument: "MNQZ6", tickSize: 0.25, lastMarketTime: "2026-12-14T14:30:00Z",
    lastMessageUtc: null, counters: { linesReceived: 10, trades: 5 }, ...o } });
  const now = Date.parse("2026-12-14T14:30:05Z");
  assert.equal(liveVerdict(null, now).ok, false);
  assert.equal(liveVerdict(st({ status: "nie_verbunden" }), now).ok, false);
  assert.equal(liveVerdict(st({ instrument: "NQZ6" }), now).ok, false);
  assert.equal(liveVerdict(st({ tickSize: 1 }), now).ok, false);
  assert.equal(liveVerdict(st({ lastMarketTime: "2026-12-14T14:29:00Z" }), now).ok, false);
  assert.equal(liveVerdict(st({}), now).ok, true);
});

test("Direktlink auf Vorwärtstest-Replay überlebt die Navigation", async () => {
  const { normalizeBacktestingParams } = await import("../src/lib/backtestingNav.ts");
  const q = new URLSearchParams("view=results&e60=e60-20261211-011303&fws=2026-12-14|NewYork&fwp=1&fwc=nur Bot");
  const n = normalizeBacktestingParams(q, "results");
  for (const k of ["e60", "fws", "fwp", "fwc"]) assert.equal(n.params.get(k), q.get(k));
});
