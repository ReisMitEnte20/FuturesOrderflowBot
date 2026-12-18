// Lokale KI (Chat-Spalte): SSE-Stücke korrekt zusammensetzen, Verlauf ohne Fehler-/laufende Antworten, Statusampel.
import { test } from "node:test";
import assert from "node:assert/strict";
import { parseSse, toApiMessages, statusLine } from "../src/lib/llmApi.ts";

test("parseSse liefert vollständige Ereignisse und behält den unvollständigen Rest", () => {
  const a = parseSse('data: {"content":"Hal"}\n\ndata: {"reasoning":"r"}\n\ndata: {"cont');
  assert.deepEqual(a.events, [{ content: "Hal" }, { reasoning: "r" }]);
  assert.equal(a.rest, 'data: {"cont');
  const b = parseSse(a.rest + 'ent":"lo"}\n\ndata: [DONE]\n\n');
  assert.deepEqual(b.events, [{ content: "lo" }, { done: true }]);
  assert.equal(b.rest, "");
});

test("parseSse versteht CRLF, Fehler und überspringt Unlesbares", () => {
  const r = parseSse('data: kaputt\r\n\r\ndata: {"error":"offline"}\r\n\r\n: kommentar\n\n');
  assert.deepEqual(r.events, [{ error: "offline" }]);
});

test("toApiMessages lässt Fehler, laufende und leere Antworten weg und begrenzt den Verlauf", () => {
  const t = (role, content, extra = {}) => ({ id: content, role, content, timestamp: "", ...extra });
  const turns = [t("user", "a"), t("assistant", "", { error: "offline" }), t("user", "b"), t("assistant", "B"), t("assistant", "", { pending: true })];
  assert.deepEqual(toApiMessages(turns), [{ role: "user", content: "a" }, { role: "user", content: "b" }, { role: "assistant", content: "B" }]);
  assert.deepEqual(toApiMessages(turns, 1), [{ role: "assistant", content: "B" }]);
});

test("statusLine: Ampel je Zustand", () => {
  assert.equal(statusLine(null, "Failed to fetch").tone, "off");
  assert.equal(statusLine(null).tone, "warn");
  assert.equal(statusLine({ enabled: false }).text, "KI deaktiviert");
  assert.equal(statusLine({ enabled: true, reachable: false }).text, "KI-Server offline");
  assert.deepEqual(statusLine({ enabled: true, reachable: true, modelAvailable: false, model: "qwen3.5" }), { text: "Modell „qwen3.5“ fehlt", tone: "warn" });
  assert.deepEqual(statusLine({ enabled: true, reachable: true, modelAvailable: true, model: "qwen3.5" }), { text: "qwen3.5", tone: "on" });
});
