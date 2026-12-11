// „Meine Entscheidung“: lokale Speicherung, Vergleich mit dem Bot in Roh-Ticks, Sichtprobe ohne Blick auf Ergebnisse. Synthetische Werte.
import { test } from "node:test";
import assert from "node:assert/strict";
import { loadReview, saveReview, compareReview, botDecision, pickSample, tickDiff, catOf, EMPTY_REVIEW } from "../src/lib/ppReview.ts";

const mem = () => { const m = new Map(); return { getItem: (k) => m.get(k) ?? null, setItem: (k, v) => m.set(k, v), removeItem: (k) => m.delete(k), m }; };

test("Urteil wird je Lauf und Kandidat lokal gespeichert, leeres Urteil entfernt den Eintrag", () => {
  const s = mem();
  assert.deepEqual(loadReview("pp1-x", 5, s), EMPTY_REVIEW);
  saveReview("pp1-x", 5, { verdict: "Long", trigger: 100.25, stop: 99, savedAt: "2026-12-10T10:00:00Z" }, s);
  assert.equal(loadReview("pp1-x", 5, s).verdict, "Long");
  assert.equal(loadReview("pp1-x", 6, s).verdict, null, "anderer Kandidat bleibt „noch nicht bewertet“");
  assert.equal(loadReview("pp1-y", 5, s).verdict, null, "anderer Lauf bleibt getrennt");
  saveReview("pp1-x", 5, EMPTY_REVIEW, s);
  assert.equal(s.m.size, 0);
});

const bot = { direction: "Long", baseSignal: true, fullSignal: false, fullEvaluable: true, triggerLine: 101.75, lastCounterHigh: 101.25, stop: 100.25, extreme: 99.5, sentence: "Long verworfen: …", status: "ausgelöst" };

test("Vergleich: Abstand in Roh-Ticks zu beiden Linien und beiden Stopankern; verworfener Bruch = Auslassen", () => {
  assert.equal(botDecision(bot).verdict, "Auslassen");
  assert.equal(botDecision({ ...bot, fullSignal: true }).verdict, "Long");
  assert.equal(tickDiff(101.25, 101.75, 0.25), -2);
  const { rows, agree } = compareReview({ verdict: "Long", trigger: 101.25, stop: 99.25, savedAt: null }, bot, 0.25);
  assert.equal(agree, false);
  assert.equal(rows.find((r) => r.what === "Trigger").diff, "-2 Ticks");
  assert.equal(rows.find((r) => r.what === "Trigger (Vergleich)").diff, "0 Ticks");
  assert.equal(rows.find((r) => r.what === "Stop").diff, "-4 Ticks");
  assert.equal(rows.find((r) => r.what === "Stop (Vergleich)").diff, "0 Ticks", "Reaktionsextrem 99,5 − 1 Tick");
  assert.equal(compareReview({ ...EMPTY_REVIEW }, bot, 0.25).agree, null, "ohne Urteil kein Vergleich");
});

const rows = [];
for (let i = 0; i < 60; i++) {
  const k = i % 3;
  rows.push({ caseId: 1000 + i, day: `2026-01-${String(1 + (i % 20)).padStart(2, "0")}`, session: i % 2 ? "London" : "NewYork", direction: i % 4 < 2 ? "Long" : "Short",
    fullEvaluable: i % 7 !== 0, fullSignal: k === 0, deltaResult: k === 2 ? "erfüllt" : k === 0 ? "erfüllt" : "nicht erfüllt", absorptionResult: k === 1 ? "erfüllt" : k === 0 ? "erfüllt" : "nicht erfüllt",
    net1: i * 3 - 50, exitKind: i % 2 ? "Ziel" : "Stop" });
}
rows.push({ ...rows[3], caseId: 33081 });

test("Sichtprobe: reproduzierbar, je Kategorie ≤ 4, je Session höchstens ein Fall, bekannte Beispiele ausgeschlossen", () => {
  const a = pickSample(rows), b = pickSample(rows);
  assert.deepEqual(a, b);
  assert.ok(a.items.length <= 12 && a.items.length > 0);
  assert.ok(!a.items.some((x) => x.caseId === 33081));
  const days = a.items.map((x) => `${x.day}|${x.session}`);
  assert.equal(new Set(days).size, days.length);
  for (const cat of ["angenommen", "nur Delta verworfen", "nur Absorption verworfen"]) assert.ok(a.items.filter((x) => x.cat === cat).length <= 4);
  assert.ok(a.items.every((x) => catOf(rows.find((r) => r.caseId === x.caseId)) === x.cat));
});

test("Sichtprobe liest kein Ergebnis: andere PnL/Ausstiege ergeben dieselbe Auswahl", () => {
  const flipped = rows.map((r) => ({ ...r, net1: -r.net1, exitKind: r.exitKind === "Ziel" ? "Stop" : "Ziel" }));
  assert.deepEqual(pickSample(flipped), pickSample(rows));
});

test("Zu wenige Fälle einer Kategorie werden offen gemeldet", () => {
  const few = rows.filter((r) => catOf(r) !== "nur Delta verworfen" || r.caseId === 1001);
  const s = pickSample(few);
  assert.ok(s.notes.some((n) => n.startsWith("nur Delta verworfen: nur 1 von 4")));
});
