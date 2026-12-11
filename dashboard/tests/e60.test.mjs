// E60: Balken mit Nenner, „ab Tag 30“-Aufteilung summiert auf die offenen Konten, vereinbarter Satz, Tempo-Kosten gegen R0, Kontotext, Direktlink überlebt die Navigation.
import { test } from "node:test";
import assert from "node:assert/strict";
import { statusParts, afterDay30, transitionSentence, transitionSums, speedCost, accountStory, calText, e60Row } from "../src/lib/e60Api.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const acc = (start, s30, s60, extra = {}) => ({ start, fair60: true, observedTo: "2026-07-31", obsLimit: null, status: { "14": "offen", "30": s30, "45": s60, "60": s60 },
  passDay: s60 === "bestanden" ? "2026-07-31" : null, passCal: s60 === "bestanden" ? 60 : null, lostDay: null, lostCal: null, blockReason: null, profit30: 96, best30: 1392,
  required30: 3480, gap30: 3384, tradingDays30: 9, profitEnd: 3765, bestEnd: 1399.5, trades: 27, tempLocks: 0, decisiveDay: null, funded: "–", firstPayoutDay: null, fundedEnd: null, ...extra });

test("Status am Stichtag: fünf Teile, jeder mit Nenner", () => {
  const p = statusParts({ n: 165, passed: 81, lost: 0, blocked: 1, open: 69, noData: 14 });
  assert.deepEqual(p.map((x) => x.n), [81, 0, 1, 69, 14]);
  assert.ok(p.every((x) => x.of === 165));
  assert.equal(p[4].label, "Daten fehlen");
  assert.deepEqual(statusParts(undefined), []);
});

test("ab Tag 30: nur Konten, die an Tag 30 offen waren; Summe = offen an Tag 30", () => {
  const l = [acc("a", "offen", "bestanden"), acc("b", "offen", "Daten fehlen"), acc("c", "bestanden", "bestanden"), acc("d", "offen", "offen")];
  const p = afterDay30(l, 60);
  assert.equal(p[0].n, 1); assert.deepEqual(p[0].starts, ["a"]);
  assert.equal(p.reduce((s, x) => s + x.n, 0), 3);
  assert.ok(p.every((x) => x.of === 3));
});

test("vereinbarter Satz mit fünf Zahlen, Summe geprüft", () => {
  const t = { open30: 150, passed: 66, lost: 0, blocked: 1, open60: 69, noData: 14 };
  assert.match(transitionSentence(t), /^Von den 150 offenen Konten an Tag 30 bestanden bis Tag 60 nachträglich 66; 0 gingen verloren; 1 waren/);
  assert.equal(transitionSums(t), true);
  assert.equal(transitionSums({ ...t, open60: 70 }), false);
});

test("Tempo-Kosten: R1/R2 gegen R0 derselben Signale, neue Ideen ausgenommen", () => {
  const run = {
    models: [{ key: "B-R0", label: "x · 3 MNQ fest" }, { key: "B-R1", label: "x · max. 300" }, { key: "B-R0+NA", label: "y", extra: true }, { key: "A-R0", label: "a" }],
    rows: [{ model: "B-R0", slip: 1, view: "alle", h: 60, c: { n: 165, passed: 81, lost: 0, blocked: 1 } }, { model: "B-R1", slip: 1, view: "alle", h: 60, c: { n: 165, passed: 64, lost: 0, blocked: 55 } }],
  };
  const s = speedCost(run, "B-R1", 1, "alle", 60);
  assert.deepEqual(s.map((x) => x.key), ["B-R0", "B-R1"]);
  assert.equal(s[1].dPass, -17); assert.equal(s[1].dBlocked, 54);
  assert.equal(e60Row(run, "B-R0", 1, "alle", 60).passed, 81);
});

test("Kontotext: Stand Tag 30, Lücke inkl. Consistency, Ausgang; Datenende ehrlich", () => {
  assert.match(accountStory(acc("2026-06-02", "offen", "bestanden")), /nötig 3\.480 USD → echte Lücke 3\.384 USD.*Bestanden am 31\.07\.2026 \(Kalendertag 60\)/);
  const nd = acc("2026-01-02", "offen", "Daten fehlen", { observedTo: "2026-02-19", obsLimit: "Datenlücke 20.02.2026" });
  assert.match(accountStory(nd), /Beobachtung endet am 19\.02\.2026 \(Datenlücke 20\.02\.2026\) – Ausgang unbekannt/);
  assert.equal(calText("2026-06-02", "2026-07-31"), "Tag 60 (31.07.2026)");
});

test("Direktlink auf ein Konto bleibt in der Ergebnisansicht erhalten", () => {
  const { params } = normalizeBacktestingParams(new URLSearchParams("view=results&e60=e60-20261211-011303&e60p=bestanden&e60a=2026-06-02&e60s=2"));
  assert.equal(params.get("e60"), "e60-20261211-011303");
  assert.equal(params.get("e60a"), "2026-06-02");
  assert.equal(params.get("e60s"), "2");
});
