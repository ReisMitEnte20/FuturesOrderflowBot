// Automatischer Import des Vorwärtsregisters: die Statuszeile sagt ehrlich, ob er läuft, warum nicht, ob der letzte Lauf fehlschlug,
// und zählt nur, was das Register gemeldet hat (neu/unverändert/abgelehnt). Kein Schalter, keine Orders.
import { test } from "node:test";
import assert from "node:assert/strict";
import { autoLine } from "../src/lib/forwardApi.ts";

const base = { enabled: true, state: "aktiv", reason: "zentrales Register – Import automatisch nach jedem Sessionende", registerDir: "R", centralDir: "R", captureRoot: "C",
  markerPath: "M", backupDir: "B", nextRunUtc: "2026-12-21T17:10:00Z", nextTrigger: "NewYork 2026-12-21 beendet", last: null, recent: [], logPath: "L" };
const run = { utc: "2026-12-21T11:10:05Z", trigger: "London 2026-12-21 beendet", new: 1, unchanged: 0, rejected: 0, running: 0, results: [], shadow: "P1-Shadow nachgerechnet: 1 vollständige Sessions, 0 Kontotage, Konto nicht gestartet", backup: null, error: null };

test("aus: Grund steht in der Zeile, keine Erfolgsfarbe", () => {
  const l = autoLine({ ...base, enabled: false, state: "aus", reason: "dieses Backend ist nicht das zentrale Register (zentral: X)" });
  assert.equal(l.tone, "warn"); assert.match(l.text, /aus – dieses Backend ist nicht das zentrale Register/);
});

test("aktiv ohne Lauf: nächster Termin", () => {
  const l = autoLine(base);
  assert.equal(l.tone, "ok"); assert.match(l.text, /noch kein Lauf/); assert.match(l.text, /nächster 21\.12\. 17:10 UTC \(NewYork 2026-12-21 beendet\)/);
});

test("letzter Lauf: Zählung aus dem Register, P1 nachgerechnet", () => {
  const l = autoLine({ ...base, last: run });
  assert.equal(l.tone, "ok"); assert.match(l.text, /zuletzt 21\.12\. 11:10 UTC: 1 neu · 0 unverändert · 0 abgelehnt/); assert.match(l.text, /P1-Shadow nachgerechnet/);
});

test("abgelehnte Session (anderer Datenstand) → Warnung; Fehler → rot; kein Status → Warnung", () => {
  assert.equal(autoLine({ ...base, last: { ...run, new: 0, rejected: 1 } }).tone, "warn");
  const e = autoLine({ ...base, last: { ...run, error: "Import: Datei gesperrt" } });
  assert.equal(e.tone, "bad"); assert.match(e.text, /fehlgeschlagen – Import: Datei gesperrt/);
  assert.equal(autoLine(null).tone, "warn");
});
