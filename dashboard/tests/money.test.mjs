// Geld-Prognose: Nullkonten zählen mit 0, fehlende Zukunft wird ausgeschlossen, unterwegs befindliche Zahlungen zählen nicht,
// Median-0-Überschrift, „nicht belastbar“ bei kleiner Fallzahl, Kaufpreis als Formel, Direktlink überlebt die Navigation.
import { test } from "node:test";
import assert from "node:assert/strict";
import { aggregate, personal, rowHeadline, quantile, accsOf, moneyStory, M_EVAL, M_FNP, M_PAID, M_LOST, M_NODATA } from "../src/lib/moneyApi.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const cut = (state, received = 0, extra = {}) => ({ cut: "2026-06-01", state, known: state !== M_NODATA, received, requested: received / 0.9, pending: 0, paidCount: received > 0 ? 1 : 0,
  tradingPnl: 0, first: received, second: 0, further: 0, ...extra });
const acc = (start, c60, extra = {}) => ({ start, obsLimit: "2026-11-18", obsWhy: "", passDay: null, fundedStart: null, evalLostDay: null, fundedLostDay: null, liveDay: null, payouts: [],
  fromEval: { "30": cut(M_EVAL), "60": c60, "90": c60, "120": c60 }, fromFunded: null, segEval: [], segFunded: null, fixedEval: [], endState: "", endBalance: 50000, ...extra });

test("Nullkonten zählen mit 0, fehlende Zukunft ist ausgeschlossen, Verlust ist bekannt", () => {
  const l = [acc("a", cut(M_PAID, 504.9)), acc("b", cut(M_EVAL)), acc("c", cut(M_FNP)), acc("d", cut(M_NODATA)), acc("e", cut(M_LOST))];
  const a = aggregate(l, "eval", 60);
  assert.equal(a.starts, 5); assert.equal(a.known, 4); assert.deepEqual(a.excluded, ["d"]);
  assert.deepEqual(a.noPayment, ["b", "c", "e"]); assert.deepEqual(a.lost, ["e"]);
  assert.equal(a.median, 0); assert.equal(a.mean, 126.23);
});

test("beantragt, aber am Stichtag noch nicht angekommen: zählt nicht als Geld, wird aber ausgewiesen", () => {
  const a = aggregate([acc("a", cut(M_FNP, 0, { requested: 561, pending: 561 }))], "eval", 60);
  assert.equal(a.median, 0); assert.deepEqual(a.pending, ["a"]); assert.deepEqual(a.noPayment, ["a"]);
});

test("Überschrift: Median 0 wird genannt, kleine Fallzahl ist nicht belastbar", () => {
  assert.match(rowHeadline({ known: 129, median: 0, mean: 35.31, p25: 0, p75: 0, noPayment: Array(120) }, 60), /^Tag 60: Median 0 USD – 120 von 129 ohne Zahlung/);
  assert.match(rowHeadline({ known: 14, median: 2373, mean: 2361, p25: 0, p75: 0, noPayment: [] }, 90), /nur 14 beobachtbare Starts – nicht belastbar/);
  assert.match(rowHeadline({ known: 0, median: 0, mean: 0, p25: 0, p75: 0, noPayment: [] }, 120), /keine beobachtbaren Starts/);
});

test("Quantil Typ 7 und Kaufpreis als Formel", () => {
  assert.equal(quantile([0, 0, 504.9, 735.75], 0.5), 252.45);
  assert.equal(personal(504.9, null).gesamt, null);
  assert.match(personal(504.9, null).formula, /minus Kaufpreis/);
  assert.equal(personal(504.9, 100).gesamt, 404.9);
});

test("feste Startmenge: nur bis Tag 120 beobachtbare Konten, in jeder Zeile dieselben", () => {
  const run = { accounts: { k: [acc("a", cut(M_EVAL)), acc("b", cut(M_EVAL), { fromEval: { "30": cut(M_EVAL), "60": cut(M_EVAL), "90": cut(M_NODATA), "120": cut(M_NODATA) } })] } };
  const fest = accsOf(run, "k", "eval", "fest");
  assert.deepEqual(fest.map((a) => a.start), ["a"]);
  assert.equal(aggregate(fest, "eval", 60).known, aggregate(fest, "eval", 120).known);
});

test("Kontogeschichte in Ereignisreihenfolge, Zahlungen als modelliert", () => {
  const s = moneyStory(acc("2026-05-26", cut(M_PAID, 504.9), { passDay: "2026-07-31", fundedStart: "2026-08-03",
    payouts: [{ no: 1, request: "2026-08-19", receipt: "2026-08-21", gross: 561, trader: 504.9, balanceAfter: 50561, bufferAfter: 461, fundedDay: 13 }], endState: "Funded aktiv bis 2026-11-18" }));
  assert.match(s, /^Eval-Start 26\.05\.2026 → bestanden 31\.07\.2026 → Funded handelbar ab 03\.08\.2026 → Auszahlung 1: beantragt 19\.08\.2026 561 USD → bei dir 504,90 USD am 21\.08\.2026 \(modelliert\)/);
});

test("Direktlink auf Geld-Prognose und Kontopfad überlebt die Navigation", () => {
  const q = new URLSearchParams("view=results&e60=e60-20261211-011303&mny=mny-20261211-015000&mnyh=90&mnyc=90:zero&mnya=2026-05-26&mnyx=99");
  const n = normalizeBacktestingParams(q, "results");
  for (const k of ["mny", "mnyh", "mnyc", "mnya", "mnyx"]) assert.equal(n.params.get(k), q.get(k));
});
