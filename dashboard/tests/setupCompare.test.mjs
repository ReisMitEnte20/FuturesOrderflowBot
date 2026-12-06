// London 03.12.: Signal ohne Fill wird mit dem Journal-Trade belegt, der zur Signalzeit lief; Filterurteile werden nach Art getrennt.
import { test } from "node:test";
import assert from "node:assert/strict";
import { filterCategory, noFillReason } from "../src/lib/mtfApi.ts";

const journal = [
  { index: 4, entryTimeUtc: "2026-12-03T09:26:25.838Z", exitTimeUtc: "2026-12-03T09:35:04.755Z" },
  { index: 9, entryTimeUtc: "2026-12-03T10:41:05.303Z", exitTimeUtc: "2026-12-03T10:55:00.009Z" },
];

test("„Position offen“ nennt den Journal-Trade, der beim Signal lief (#96 → Trade #5, #115 → Trade #10)", () => {
  const r96 = noFillReason({ status: "nicht eingestiegen", reason: "Position offen (Testmodell v1: höchstens eine Position)", signalTime: "2026-12-03T09:31:13.465Z" }, journal);
  assert.equal(r96.blockedBy, 4); assert.equal(r96.known, true); assert.match(r96.reason, /Journal-Trade #5/);
  const r115 = noFillReason({ status: "nicht eingestiegen", reason: "Position offen (Testmodell v1: höchstens eine Position)", signalTime: "2026-12-03T10:53:19.977Z" }, journal);
  assert.equal(r115.blockedBy, 9);
});

test("Ohne aufgezeichneten Grund oder ohne passenden Journal-Trade: unbekannt, nicht geraten", () => {
  assert.equal(noFillReason({ status: "nicht eingestiegen", reason: null, signalTime: "2026-12-03T09:00:00Z" }, journal).known, false);
  const x = noFillReason({ status: "nicht eingestiegen", reason: "Position offen (Testmodell v1: höchstens eine Position)", signalTime: "2026-12-03T09:35:04.755Z" }, journal);
  assert.equal(x.known, false); assert.equal(x.blockedBy, null); // Ausstiegszeitpunkt selbst zählt nicht mehr als offen
});

test("Filterurteil: Regel verfehlt ≠ Daten reichen nicht", () => {
  assert.equal(filterCategory({ result: "Filter nicht erfüllt" }), "Filterregel nicht erfüllt");
  assert.equal(filterCategory({ result: "nicht auswertbar" }), "Daten reichen für ein Urteil nicht");
  assert.equal(filterCategory({ result: "erfüllt" }), "zugelassen");
  assert.equal(filterCategory(null), "ohne Filterentscheidung");
});
