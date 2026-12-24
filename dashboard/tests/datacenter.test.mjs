// Data Center: Kalender Mo–Fr (Wochenende gehört zum Montag), Statussymbole (Farbe nie allein), Hover-Text, Formatierung.
import { test } from "node:test";
import assert from "node:assert/strict";
import { monthGrid, STATUS_META, STATUS_ORDER, dayTooltip, fmtBytes, yearsOf, calendarClass as calClass, statusMeta, completeDays, isComplete } from "../src/lib/dataCenterApi.ts";

test("Dezember 2026: 5 Wochenzeilen Mo–Fr, 1.12. ist Dienstag, 31.12. ist Donnerstag", () => {
  const g = monthGrid(2026, 11);
  assert.equal(g.length, 5);
  assert.deepEqual(g[0], [null, "2026-12-01", "2026-12-02", "2026-12-03", "2026-12-04"]);
  assert.deepEqual(g[4], ["2026-12-28", "2026-12-29", "2026-12-30", "2026-12-31", null]);
  assert.ok(g.flat().every((d) => d === null || ![0, 6].includes(new Date(d + "T00:00:00Z").getUTCDay())));
});

test("Monat, der am Wochenende beginnt: keine leere erste Zeile (August 2026 beginnt Samstag)", () => {
  const g = monthGrid(2026, 7);
  assert.deepEqual(g[0], ["2026-08-03", "2026-08-04", "2026-08-05", "2026-08-06", "2026-08-07"]);
});

test("jeder Status hat Symbol und Klartext (Farbe nie allein)", () => {
  for (const s of STATUS_ORDER) { assert.ok(STATUS_META[s].glyph.length > 0); assert.ok(STATUS_META[s].label.length > 2); }
  assert.equal(new Set(STATUS_ORDER.map((s) => STATUS_META[s].glyph)).size, STATUS_ORDER.length);
});

test("Hover-Text nennt Status, Kontrakt, Trades und Gründe", () => {
  const t = dayTooltip({ day: "2026-12-04", contract: "MNQZ6", status: "PARTIAL", kind: "REGULAR", trades: 400000, volume: null, delta: null, bytes: 3_000_000,
    maxGapSeconds: null, source: null, speed: null, reasons: ["letzter Trade 900 s vor Sitzungsende"], firstTradeUtc: null, lastTradeUtc: null, hasManifest: true, lastError: null }, "2026-12-04");
  assert.match(t, /Teilweise/); assert.match(t, /MNQZ6/); assert.match(t, /400\.000 Trades/); assert.match(t, /900 s/);
  assert.match(dayTooltip(undefined, "2026-12-05"), /nicht geplant/);
});

test("Formatierung und Jahre", () => {
  assert.equal(fmtBytes(5_000_000), "5,0 MB");
  assert.equal(fmtBytes(null), "–");
  assert.deepEqual(yearsOf([{ day: "2025-03-03" }, { day: "2026-01-02" }], 2026), [2026, 2025]);
});

// ---- Jahreskalender PULSE GLOBAL (2026-12-22) ----
import { calendarClass, CAL_META, CAL_ORDER, countClasses, parseMinuteBars, sessionCoverage } from "../src/lib/dataCenterApi.ts";
const day = (iso, status) => ({ day: iso, status, contract: "MNQH6", kind: "REGULAR", trades: null, volume: null, delta: null, bytes: null, maxGapSeconds: null,
  source: null, speed: null, reasons: [], firstTradeUtc: null, lastTradeUtc: null, hasManifest: false, lastError: null });

test("Kalenderfarben: grün geprüft, gelb teilweise/ungeprüft, rot Lücke, grau offen, blau läuft, dunkelgrau kein Handelstag", () => {
  assert.equal(calendarClass(day("2026-01-05", "COMPLETE"), "2026-01-05"), "verified");
  assert.equal(calendarClass(day("2026-01-05", "PARTIAL"), "2026-01-05"), "partial");
  assert.equal(calendarClass(day("2026-01-05", "UNVERIFIED"), "2026-01-05"), "partial");
  assert.equal(calendarClass(day("2026-01-05", "CORRUPT"), "2026-01-05"), "gap");
  assert.equal(calendarClass(day("2026-01-05", "UNAVAILABLE"), "2026-01-05"), "gap");
  assert.equal(calendarClass(day("2026-01-05", "MISSING"), "2026-01-05"), "pending");
  assert.equal(calendarClass(undefined, "2026-01-06"), "pending");
  assert.equal(calendarClass(day("2026-01-05", "DOWNLOADING"), "2026-01-05"), "running");
  assert.equal(calendarClass(day("2026-12-25", "MARKET_CLOSED"), "2026-12-25"), "closed");
  assert.equal(calendarClass(undefined, "2026-01-01"), "closed");            // Neujahr, auch ohne Planeintrag
  assert.equal(CAL_META.verified.color, "#2fbf71"); assert.equal(CAL_META.running.color, "#3b8eea");
  for (const c of CAL_ORDER) { assert.ok(CAL_META[c].glyph.length > 0); assert.ok(CAL_META[c].label.length > 3); }
});

test("Forward-Tage ab 14.12.2026 gehören nie zur Historie (auch ohne Eintrag)", () => {
  assert.equal(calendarClass(undefined, "2026-12-14"), "forward");
  assert.equal(calendarClass(day("2026-12-18", "COMPLETE"), "2026-12-18"), "forward");
  assert.equal(calendarClass(undefined, "2026-12-11"), "pending");
  const n = countClasses([day("2026-12-11", "COMPLETE")], ["2026-12-11", "2026-12-14", "2026-12-15"]);
  assert.equal(n.verified, 1); assert.equal(n.forward, 2);
});

test("Minutenbalken und Session-Abdeckung aus dem Manifest; Unbekanntes bleibt leer", () => {
  const man = { minuteBars: { fields: ["minuteUtcEpoch", "open", "high", "low", "close", "volume", "delta"], rows: [[29460000, 1, 2, 0.5, 1.5, 10, -2]] },
    sessionCoveragePct: { Asien: 100, London: 99.5, "New York": 100, Spaet: null } };
  assert.deepEqual(parseMinuteBars(man), [{ t: 29460000, o: 1, h: 2, l: 0.5, c: 1.5, v: 10, d: -2 }]);
  assert.deepEqual(parseMinuteBars({}), []);
  assert.deepEqual(sessionCoverage(man).map((x) => x.pct), [100, 99.5, 100, null]);
  assert.deepEqual(sessionCoverage({}).map((x) => x.pct), [null, null, null, null]);
});

test("GENESIS-Status: alle COMPLETE-Varianten = geprüft, unsicher/verdächtig = teilweise, ungültige Quelle = Lücke", () => {
  const d = (status) => ({ day: "2023-03-01", status, reasons: [], hasManifest: true });
  for (const s of ["COMPLETE", "COMPLETE_SINGLE_SOURCE", "COMPLETE_THIN_MARKET"]) assert.equal(calClass(d(s), "2023-03-01"), "verified", s);
  for (const s of ["CONTRACT_UNCERTAIN", "SUSPECT"]) assert.equal(calClass(d(s), "2023-03-01"), "partial", s);
  assert.equal(calClass(d("SOURCE_INVALID"), "2023-03-01"), "gap");
  assert.equal(isComplete("COMPLETE_SINGLE_SOURCE"), true);
  assert.equal(isComplete("CONTRACT_UNCERTAIN"), false);
});

test("Unbekannter Status bricht nichts (Rückfall-Metadaten)", () => {
  assert.equal(statusMeta("NEU_IM_BACKEND").label, "NEU_IM_BACKEND");
  assert.equal(statusMeta(undefined).label, "Unbekannt");
  assert.equal(statusMeta("COMPLETE_SINGLE_SOURCE").label, "Vollständig (eine Quelle)");
});

test("Vollständige Tage: completeDays vom Backend, sonst Summe aller COMPLETE-Varianten", () => {
  assert.equal(completeDays({ byStatus: { COMPLETE: 1, COMPLETE_SINGLE_SOURCE: 1917, PARTIAL: 49 }, completeDays: 0 }), 1918);
  assert.equal(completeDays({ byStatus: {}, completeDays: 1917 }), 1917);
});
