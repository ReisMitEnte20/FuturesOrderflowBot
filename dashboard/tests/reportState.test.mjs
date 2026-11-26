// Bericht bedienen: Journalfilter und die Basis-Beschriftung der Kernwerte (Entwicklung / Walk-forward-OOS / gesamter Zeitraum).
import { test } from "node:test";
import assert from "node:assert/strict";
import { journalFilterMatch, scopeOf } from "../src/lib/reportState.ts";

test("„Nur Verlusttrades“ zeigt genau die Trades mit negativem Netto nach Kosten", () => {
  const nets = [-12.5, 0, 3.2, -0.01, 40];
  assert.deepEqual(nets.filter((n) => journalFilterMatch("loss", n)), [-12.5, -0.01]);
  assert.deepEqual(nets.filter((n) => journalFilterMatch("win", n)), [3.2, 40]);
  assert.equal(nets.filter((n) => journalFilterMatch("all", n)).length, nets.length);
  // Break-even ist weder Gewinner noch Verlierer.
  assert.equal(journalFilterMatch("loss", 0), false);
  assert.equal(journalFilterMatch("win", 0), false);
  assert.equal(journalFilterMatch("amb", 5, true), true);
  assert.equal(journalFilterMatch("amb", 5, false), false);
});

test("Basis der Kernwerte steht direkt am Wert", () => {
  // Wörtliche Basis-Texte aus gespeicherten Berichten.
  assert.equal(scopeOf("Basislauf (Entwicklungsbereich, ohne reservierten Holdout)").kind, "dev");
  assert.equal(scopeOf("Basislauf (Entwicklungsbereich der Trade-Ticks, ohne reservierten Holdout)").short, "Entwicklung · ohne Holdout");
  assert.equal(scopeOf("Walk-forward-Testdaten (OOS) — Rollierender Walk-forward").short, "Walk-forward-OOS");
  assert.equal(scopeOf("Basislauf (alle Trade-Ticks, kein Holdout reserviert)").short, "gesamter Zeitraum");
  assert.equal(scopeOf("Simulation — Bootstrap (OOS-Trades des rollierenden Walk-forward)").kind, "oos");
  assert.equal(scopeOf(null).kind, "other");
});
