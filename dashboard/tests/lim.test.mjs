// LIM: Zeilensuche je Variante/Slippage/Behandlung, Kontotext „bestanden / verloren / blockiert / offen von N“, Vorzeichen-USD, Direktlink überlebt die Navigation.
import { test } from "node:test";
import assert from "node:assert/strict";
import { limPair, limSeq, limAcc, accText, signedUsd, MARKET } from "../src/lib/limApi.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const run = {
  pairs: [{ slip: 1, treatment: "pessimistisch", perSignal: -19.85 }, { slip: 1, treatment: "optimistisch", perSignal: -19.95 }],
  seq: [{ variant: "Market", slip: 1, treatment: MARKET, net: 3849.5 }, { variant: "Limit", slip: 2, treatment: "pessimistisch", net: 910 }],
  accounts: [{ variant: "Market", slip: 1, treatment: MARKET, h: 30, n: 165, passed: 9, lost: 0, blocked: 0, open: 156 }],
};

test("Zeilensuche nach Variante, Slippage, Behandlung und Horizont", () => {
  assert.equal(limPair(run, 1, "optimistisch").perSignal, -19.95);
  assert.equal(limSeq(run, "Limit", 2, "pessimistisch").net, 910);
  assert.equal(limSeq(run, "Limit", 1, "pessimistisch"), undefined);
  assert.equal(accText(limAcc(run, "Market", 1, MARKET, 30)), "9 / 0 / 0 / 156 von 165");
  assert.equal(accText(undefined), "–");
});

test("USD mit Vorzeichen", () => {
  assert.equal(signedUsd(661), "+661,00");
  assert.equal(signedUsd(-4162.5), "−4.162,50");
  assert.equal(signedUsd(0), "0,00");
});

test("LIM-Direktlink mit Slippage bleibt bei der Normalisierung erhalten", () => {
  const { params: p, view } = normalizeBacktestingParams(new URLSearchParams("view=results&lim=lim-20261211-004427&lims=2"));
  assert.equal(view, "results");
  assert.equal(p.get("lim"), "lim-20261211-004427");
  assert.equal(p.get("lims"), "2");
});
