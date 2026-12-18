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

import { contextTokens, validContext, contextSummary } from "../src/lib/llmApi.ts";

const SRC = [
  { key: "alpha-results", label: "ALPHA", description: "", available: true, chars: 7000, approxTokens: 2000 },
  { key: "funded", label: "Funded", description: "", available: true, chars: 3500, approxTokens: 1000 },
  { key: "alpha-studies", label: "Studien", description: "", available: false, chars: 0, approxTokens: 0, note: "nicht lesbar" },
];

test("parseSse liest das Kontext-Ereignis", () => {
  const r = parseSse('data: {"context":{"used":["funded"],"missing":["x"],"truncated":[],"chars":3500}}\n\n');
  assert.deepEqual(r.events, [{ context: { used: ["funded"], missing: ["x"], truncated: [], chars: 3500 } }]);
});

test("Kontextauswahl: nur verfügbare Quellen zählen und werden gesendet", () => {
  assert.deepEqual(validContext(SRC, ["funded", "alpha-studies", "weg"]), ["funded"]);
  assert.equal(contextTokens(SRC, ["alpha-results", "funded", "alpha-studies"]), 3000);
  assert.equal(contextTokens(SRC, []), 0);
});

test("contextSummary nennt Labels, Kürzung und Fehlendes", () => {
  assert.equal(contextSummary(undefined, SRC), null);
  assert.equal(contextSummary({ used: [], missing: [], truncated: [], chars: 0 }, SRC), null);
  assert.equal(
    contextSummary({ used: ["alpha-results", "funded"], missing: ["alpha-studies"], truncated: ["funded"], chars: 10500 }, SRC),
    "Kontext: ALPHA, Funded (~3k Token) · gekürzt: Funded · nicht verfügbar: Studien",
  );
});

import { contextLabel, isRunKey, shortDate } from "../src/lib/llmApi.ts";

test("Läufe bleiben in der Auswahl (Backend prüft), doppelte fallen weg", () => {
  assert.deepEqual(validContext(SRC, ["run:backtest:r1", "funded", "run:backtest:r1", "alpha-studies"]), ["run:backtest:r1", "funded"]);
  assert.equal(isRunKey("run:mtf:x"), true);
  assert.equal(isRunKey("funded"), false);
});

test("contextLabel: Quelle, gemerkter Lauf-Titel, unbekannter Lauf", () => {
  assert.equal(contextLabel("funded", SRC), "Funded");
  assert.equal(contextLabel("run:backtest:r1", SRC, { "run:backtest:r1": "Backtesting-Bericht: B/R0" }), "Backtesting-Bericht: B/R0");
  assert.equal(contextLabel("run:session:lnny-20261201-1", SRC), "Lauf session lnny-20261201-1");
  assert.equal(
    contextSummary({ used: ["run:backtest:r1"], missing: [], truncated: [], chars: 3500 }, SRC, { "run:backtest:r1": "BT r1" }),
    "Kontext: BT r1 (~1k Token)",
  );
});

test("shortDate formatiert und verträgt Leeres/Ungültiges", () => {
  assert.equal(shortDate(null), "");
  assert.match(shortDate("2026-12-05T10:07:00Z"), /^\d\d\.12\. \d\d:07$/);
  assert.equal(shortDate("kein-datum-aber-lang"), "kein-datum-aber-");
});
