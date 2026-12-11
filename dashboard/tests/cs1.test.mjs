// MNQ Orderflow Confluence Scalper V1: Kopfzahlen (festgefahren getrennt), Größentabelle (verloren + festgefahren), Gegenprobe, Stimmen (A/D einmal),
// Replay-Wissensstand ohne Zukunft (Zurückspulen blendet Unbekanntes aus), erste Sichtung, Direktlinks. Synthetische Werte.
import { test } from "node:test";
import assert from "node:assert/strict";
import { headCs, sizeRows, probeRows, breakEven, votesOf, knownAt, panelLine, stepOf, csNow, csSizes } from "../src/lib/cs1Api.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const agg = (qty, h, passed, lost, stuck, extra = {}) => ({ variant: "H2", exit: "E2", qty, fill: "main", mode: "OpenSure", h, n: 100, notCovered: 3, passed, lost, open: 100 - passed - lost,
  dllHits: 0, vetoes: stuck * 3, gapOverruns: 0, medianPassCal: passed ? 14 : null, meanActiveDays: 5, meanTrades: 20, meanMinBuffer: 0, meanNet: 0, accountsWithVeto: stuck, accountsWithDll: 0,
  uncertainLosses: 0, stuck, ...extra });
const RUN = {
  config: { qualityContracts: 1, legacyContracts: 3, contracts: [10, 15, 20, 25, 30], defaultContracts: 10, monteCarlo: { paths: 4000 } },
  aggregates: [agg(1, 21, 0, 0, 0), agg(3, 21, 0, 0, 0), agg(10, 21, 0, 0, 69), agg(15, 21, 1, 0, 133), agg(20, 21, 4, 0, 155), agg(25, 21, 7, 0, 167), agg(30, 21, 5, 2, 168),
    agg(10, 21, 9, 9, 9, { fill: "s3" })],
  monteCarlo: [{ variant: "H2", exit: "E2", qty: 10, h: 21, paths: 4000, passed: 6, lost: 0, open: 3994, stuck: 1300 }],
  transitions: [{ variant: "H2", qty: 30, h: 21, n: 100, newlyPassed: 5, passMissed: 0, newlyLost: 2, lossPrevented: 0, lossEvents: 2, newlyLostStarts: [] }],
  nonOverlap: [{ variant: "H2", qty: 30, h: 21, n: 14, passed: 1, lost: 0, stuck: 13 }],
  probes: [
    { variant: "H2", levelTicks: 50, minute: 10, n: 597, categories: { ziel: 228, stop: 293, mehrdeutig: 7, keiner: 64, daten: 5 }, hypothetical: 0 },
    { variant: "H2", levelTicks: 40, minute: 10, n: 597, categories: { ziel: 263, stop: 268, mehrdeutig: 11, keiner: 52, daten: 3 }, hypothetical: 0 },
    { variant: "H2", levelTicks: 40, minute: 1, n: 597, categories: { ziel: 1, stop: 1 }, hypothetical: 0 },
  ],
};

test("Kopfzahlen: bestanden, verloren und festgefahren getrennt; fehlende Kombination → null", () => {
  const h = headCs(RUN, "H2", "E2", 10, 21);
  assert.equal(h.passed, 0);
  assert.equal(h.lost, 0);
  assert.equal(h.stuck, 69, "Veto-gesperrte Konten erscheinen nicht als 0 Verluste ohne Hinweis");
  assert.equal(h.notCovered, 3);
  assert.equal(headCs(RUN, "H3", "E2", 10, 21), null);
});

test("Größentabelle: 1/3 MNQ zuerst, 10 als Basis, verloren + festgefahren als faktischer Ausfall, Hauptfüllung", () => {
  assert.deepEqual(csSizes(RUN), [1, 3, 10, 15, 20, 25, 30]);
  const rows = sizeRows(RUN, "H2", "E2", 21);
  assert.equal(rows.length, 7);
  const r10 = rows.find((r) => r.qty === 10), r30 = rows.find((r) => r.qty === 30);
  assert.equal(r10.base, true);
  assert.equal(r10.passed, 0, "Stressfüllung s3 wird nicht mit der Hauptfüllung vermischt");
  assert.equal(r10.mcPassed, 6);
  assert.equal(r10.mcStuck, 1300);
  assert.equal(r30.failedEffective, 170);
  assert.equal(r30.trans.newlyLost, 2);
  assert.equal(r30.non.stuck, 13);
  assert.equal(rows.find((r) => r.qty === 15).mcPaths, null, "ohne MC-Zeile kein erfundener Wert");
});

test("Gegenprobe: sortiert nach Zielweite, Ziel/(Ziel+Stop), Gewinnschwelle 40/50", () => {
  const p = probeRows(RUN, "H2", 10);
  assert.deepEqual(p.map((r) => r.level), [40, 50]);
  assert.equal(Math.round(p[0].hitRate * 1000), 495);
  assert.deepEqual(p[1].cats, [228, 293, 7, 64, 5]);
  assert.equal(breakEven(50, 40), 40 / 90);
  assert.equal(breakEven(40, 40), 0.5);
});

test("Stimmen wie im C#-Kern: A und D derselben Schubkerze zählen einmal, spätere Welle zählt", () => {
  assert.deepEqual(votesOf([{ kind: "A", eventBar: 5 }, { kind: "D", eventBar: 5 }, { kind: "B", eventBar: 7 }]), { votes: 2, rawKinds: 3, rawSignals: 3, combo: "A/D+B" });
  assert.equal(votesOf([{ kind: "A", eventBar: 5 }, { kind: "D", eventBar: 9 }]).votes, 2);
  assert.equal(votesOf([{ kind: "A", eventBar: 5 }, { kind: "D", eventBar: 9 }]).combo, "A+D");
  assert.deepEqual(votesOf([]), { votes: 0, rawKinds: 0, rawSignals: 0, combo: "–" });
  assert.equal(panelLine({ votes: 2, rawSignals: 3 }), "3 Rohsignale · 2 unabhängige Bestätigungen");
  assert.equal(panelLine({ votes: 1, rawSignals: 1 }), "1 Rohsignal · 1 unabhängige Bestätigung");
});

const T = (m) => `2026-01-02T09:${String(m).padStart(2, "0")}:00Z`;
const BARS = Array.from({ length: 20 }, (_, i) => ({ t: T(i), open: 1, high: 2, low: 0, close: 1 }));
const ev = (id, kind, bar, knownMin, extra = {}) => ({ id, kind, long: false, bar, eventBar: bar, knownAt: T(knownMin), price: 10, priceHi: 10, source: "", quality: "", detail: "", volume: null,
  threshold: null, tradeIndex: null, revokedAt: null, revokeReason: null, ...extra });
const DETAIL = {
  zones: [{ id: 1, type: "swing-high", label: "Swing-Hoch", source: "", lo: 9, hi: 11, grid: 1, origin: "", availableFrom: "2026-01-02T09:02:00+00:00", rebuild: false }],
  evidence: [ev(20, "A", 4, 5), ev(21, "D", 4, 5), ev(22, "B", 6, 7), ev(23, "B", 8, 9, { revokedAt: T(11), revokeReason: "Swing gebrochen" })],
  reactions: [{ id: 36, long: false, lo: 9, hi: 11, zoneIds: [1], zoneTypes: ["swing-high"], touchBar: 4, touchAt: T(5), extreme: 11, firstConfAt: T(5), windowEnd: T(10), state: "eingestiegen",
    endReason: "WINDOW", endAt: T(10), evidence: [20, 21, 22], steps: [{ at: T(5), kind: "beruehrt", text: "Berührung" }, { at: T(7), kind: "signal", text: "Signal" }, { at: T(10), kind: "ende", text: "Ende" }],
    signals: { 2: 1 }, status: { A: "erfüllt", B: "erfüllt", C: "nicht auswertbar", D: "erfüllt" }, mergeBlocked: [2, 3] }],
  signals: [{ id: 1, reactionId: 36, threshold: 2, long: false, bar: 6, decidedAt: T(7), refPrice: 10, extreme: 11, votes: 2, rawKinds: 3, rawSignals: 3, combo: "A/D+B", evidenceIds: [20, 21, 22],
    firstConfAt: T(5), byC: false, triggerTrade: null }],
  haMarks: [{ bar: 4, side: "Buy", price: 10, volume: 143, threshold: 94, lowerWick: false, upperWick: true }],
  vwap: [], delta: [], cvd: [], haEvaluable: [], unavailable: [], rejected: [],
};
const close = (b) => Date.parse(BARS[b].t) + 60_000;

test("Replay ohne Zukunft: vor der Berührung nichts, danach schrittweise; Zurückspulen blendet wieder aus", () => {
  const k0 = knownAt(DETAIL, csNow(BARS, 0), close);
  assert.equal(knownAt(DETAIL, csNow(BARS, 1), close).zones.length, 1, "Zone genau ab Schluss der Minute 09:01 (availableFrom 09:02)");
  assert.equal(k0.zones.length, 0, "Zone erst ab availableFrom");
  assert.equal(k0.reactions.length, 0);
  assert.equal(k0.haMarks.length, 0);
  const k5 = knownAt(DETAIL, csNow(BARS, 4), close);
  assert.equal(k5.zones.length, 1);
  assert.equal(k5.reactions.length, 1);
  const r5 = k5.reactions[0];
  assert.equal(r5.ended, false);
  assert.deepEqual([r5.kinds.A, r5.kinds.B, r5.kinds.C, r5.kinds.D], ["erfüllt", "offen", "nicht auswertbar", "erfüllt"]);
  assert.equal(r5.votes.votes, 1, "A/D derselben Kerze = eine Bestätigung");
  assert.equal(panelLine(r5.votes), "2 Rohsignale · 1 unabhängige Bestätigung");
  assert.equal(r5.signals.length, 0, "Signal erst ab Entscheidung");
  assert.equal(r5.windowOpen, true);
  assert.equal(k5.haMarks.length, 1);
  const k7 = knownAt(DETAIL, csNow(BARS, 6), close);
  assert.equal(k7.signals.length, 1);
  assert.equal(k7.reactions[0].votes.combo, "A/D+B");
  assert.equal(k7.reactions[0].steps.length, 2, "Schritte nur bis jetzt");
  const k12 = knownAt(DETAIL, csNow(BARS, 11), close);
  assert.equal(k12.reactions[0].ended, true);
  assert.equal(k12.reactions[0].state, "eingestiegen");
  assert.equal(k12.evidence.find((e) => e.id === 23).revoked, true, "Widerruf ab revokedAt sichtbar");
  assert.equal(knownAt(DETAIL, csNow(BARS, 8), close).evidence.find((e) => e.id === 23).revoked, false, "vor dem Widerruf noch gültig");
  // zurück auf Minute 2 → wieder leer
  assert.equal(knownAt(DETAIL, csNow(BARS, 1), close).evidence.length, 0);
});

test("Erste Sichtung: Klick springt auf die Minute, deren Schluss den Zeitpunkt enthält", () => {
  assert.equal(stepOf(BARS, T(5)), 4);
  assert.equal(stepOf(BARS, "2026-01-02T09:05:30Z"), 5);
  assert.equal(stepOf(BARS, "2026-01-02T08:00:00Z"), 0);
  assert.equal(stepOf(BARS, "2026-01-02T12:00:00Z"), 19);
  assert.equal(stepOf(BARS, null), 0);
});

test("Direktlinks: Scalper-Parameter überleben die Normalisierung (Ergebnisse und Replay)", () => {
  const p = new URLSearchParams("view=results&cs1=cs1-20261207-052127&cs1tab=replay&cs1v=H3&cs1x=E4&cs1q=30&cs1h=30&cs1r=2026-01-02|London&cs1s=105&cs1g=s1&cs1k=verlierer&cs1m=5&cs1d=2026-03-31&cs1t=2026-04-20&cs1n=London&cs1c=A%2BB");
  const r = normalizeBacktestingParams(p);
  assert.equal(r.view, "results");
  for (const k of ["cs1", "cs1tab", "cs1v", "cs1x", "cs1q", "cs1h", "cs1r", "cs1s", "cs1g", "cs1k", "cs1m", "cs1d", "cs1t", "cs1n", "cs1c"]) assert.equal(r.params.get(k), p.get(k), k);
});
