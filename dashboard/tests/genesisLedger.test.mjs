// GENESIS-Forschungs-Ledger: Kennungen, Einheitstext, Gate-Zeilen, Links, Replay-Zuordnung (reine Funktionen).
import { test } from "node:test";
import assert from "node:assert/strict";
import {
  GEN_SLUG_RE, candidateTone, etHm, gateRows, monthYear, neighbourDays, onMnqChart, parseSlug, replayHref, replayMarks, reportHref, slugOfExperiment, slugOfStrategy,
  sortItems, variantOfConfig,
  sourceTag, toClosed, tradeDays, unitNote, windowRows,
} from "../src/lib/genesisLedger.ts";

test("Kennung: Register-Strategie ↔ Ledger-Slug, URL-Prüfung", () => {
  assert.equal(slugOfStrategy("STUDY5/N03/HI"), "STUDY5__N03-HI");
  assert.equal(slugOfStrategy("STUDY11/C02"), "STUDY11__C02");
  assert.deepEqual(parseSlug("STUDY_C02X__C02"), { study: "STUDY_C02X", variant: "C02" });
  assert.equal(parseSlug("ohne"), null);
  for (const ok of ["STUDY11__C02-F1559", "STUDY_C02X__C02", "STUDY5__N03-HI"]) assert.ok(GEN_SLUG_RE.test(ok), ok);
  for (const bad of ["../x", "STUDY5__", "study5__C02", "STUDY5__C0/2", "STUDY5__-x"]) assert.ok(!GEN_SLUG_RE.test(bad), bad);
});

test("Ab Studie 34: Slug aus configId, nur DEV, gleiche Regel wie der Python-Export", () => {
  assert.equal(variantOfConfig("DEV|z2.5"), "DEV-z2-5");
  assert.equal(variantOfConfig("WF-RIDGE|300"), "WF-RIDGE-300");
  assert.equal(variantOfConfig("H37|ORB5|stopExt|10R|EOD"), "H37-ORB5-stopExt-10R-EOD");      // genau 24 Zeichen
  assert.equal(variantOfConfig("POSTHOC-ABSORB-CONT|MNQ|300"), "POSTHOC-ABSORB-CONT-MNQ");   // gekürzt, ohne „-“ am Ende
  assert.equal(slugOfExperiment({ strategy: "S41-NQES-SPREAD", configId: "DEV|z2.5", block: "DEV" }), "STUDY41__DEV-z2-5");
  assert.equal(slugOfExperiment({ strategy: "S35-NOISE-AREA-MOMENTUM", configId: "H35|noise14|vwap|30min", block: "Y2019" }), null);
  assert.equal(slugOfExperiment({ strategy: "S40-CONTEXT-MODEL", configId: null, block: "DEV" }), null);
  assert.equal(slugOfExperiment({ strategy: "STUDY5/N03/HI", configId: "x", block: "DEV" }), "STUDY5__N03-HI");     // alte Studien unverändert
  for (const s of ["STUDY41__DEV-z2-5", "STUDY35__H35-noise14-vwap-30min", "STUDY37__H37-ORB5-stopExt-10R-EOD"]) assert.ok(GEN_SLUG_RE.test(s), s);
  assert.ok(onMnqChart({}) && onMnqChart({ instrument: "MNQ" }));
  assert.ok(!onMnqChart({ instrument: "MES" }) && !onMnqChart({ instrument: "MNQ+MES" }));
});

test("Einheit klar benannt: Zeitraum, Jahre, 1 Kontrakt, Kosten", () => {
  const m = { block: "DEV", from: "2021-01-04", to: "2024-06-28", years: 3.48, instrument: "MNQ", qty: 1 };
  assert.equal(unitNote(m), "Netto über DEV 01.2021–06.2024 (3,5 Jahre), 1 MNQ-Kontrakt, nach Gebühren + 1 Tick Slippage je Seite");
  assert.equal(sourceTag(m), "Forschung · DEV 01.2021–06.2024 · 1 MNQ · nach Kosten");
  assert.equal(sourceTag({ ...m, instrument: "MNQ+MES" }), "Forschung · DEV 01.2021–06.2024 · MNQ + MES · nach Kosten");
  assert.equal(sourceTag({ ...m, instrument: "MNQ+MES (Spread)" }), "Forschung · DEV 01.2021–06.2024 · Spread MNQ/MES · nach Kosten");
  assert.equal(monthYear(null), "–");
});

test("Gate-Zeilen: bekannte Schlüssel übersetzt, unbekannte bleiben sichtbar", () => {
  const rows = gateRows({ "pf>=1.10": true, "K2 Block-Bootstrap p < 0,10": false });
  assert.deepEqual(rows.map((r) => [r.label, r.ok]), [["Profit Factor ≥ 1,10", true], ["K2 Block-Bootstrap p < 0,10", false]]);
  assert.deepEqual(gateRows(null), []);
});

test("Trades → geschlossene Trades (Ausstiegszeit, Netto, Gebühren)", () => {
  const xs = toClosed([{ exitUtc: "2021-03-01T21:59:00Z", netUsd: 266.22, feesUsd: 0.78 }, { exitUtc: null, netUsd: 5, feesUsd: 0.78 }]);
  assert.equal(xs.length, 1);
  assert.deepEqual(xs[0], { t: Date.parse("2021-03-01T21:59:00Z"), net: 266.22, fees: 0.78, period: null });
});

test("Links: Bericht und Replay mit Tag/Trade", () => {
  assert.equal(reportHref("STUDY7__K02"), "/backtesting?view=results&gen=STUDY7__K02");
  assert.equal(replayHref("STUDY7__K02", "2022-03-07", 12), "/backtesting?view=replay&gen=STUDY7__K02&gday=2022-03-07&gt=12");
  assert.equal(replayHref("STUDY7__K02"), "/backtesting?view=replay&gen=STUDY7__K02");
});

test("Kandidat: Ampel ehrlich (durchgefallen = rot)", () => {
  assert.equal(candidateTone({ status: "oos-failed" }), "bad");
  assert.equal(candidateTone({ status: "awaiting-oos" }), "warn");
  assert.equal(candidateTone({ status: "oos-passed" }), "good");
  assert.equal(candidateTone(null), "idle");
});

test("Sortierung: Priorität zuerst, dann Studie numerisch", () => {
  const it = (study, variant, priority = null) => ({ study, variant, priority, slug: `${study}__${variant}` });
  const s = sortItems([it("STUDY10", "M1"), it("STUDY7", "K02", 2), it("STUDY5", "N03-HI"), it("STUDY11", "C02", 0)]);
  assert.deepEqual(s.map((x) => x.slug), ["STUDY11__C02", "STUDY7__K02", "STUDY5__N03-HI", "STUDY10__M1"]);
});

test("Replay: Minute → Balkenindex, außerhalb des Fensters null; Fenster um die Trades", () => {
  const t0 = Date.parse("2023-03-15T13:30:00Z") / 1000;
  const rows = Array.from({ length: 300 }, (_, i) => [t0 + i * 60, 1, 2, 0.5, 1.5, 10, 2]);
  const tr = { n: 7, side: "Long", entryUtc: "2023-03-15T14:00:30Z", exitUtc: "2023-03-15T15:00:00Z", entry: 1, exit: 2, netUsd: 10 };
  const [m] = replayMarks(rows, [tr]);
  assert.equal(m.entrySlot, 30);
  assert.equal(m.exitSlot, 90);
  const [out] = replayMarks(rows, [{ ...tr, exitUtc: "2023-03-16T15:00:00Z" }]);
  assert.equal(out.exitSlot, null);
  const w = windowRows(rows, [tr], 10);
  assert.equal(w[0][0], t0 + 20 * 60);
  assert.equal(w[w.length - 1][0], t0 + 100 * 60);
  assert.equal(etHm(t0), "09:30");
  const rth = windowRows(rows, [], 10);
  assert.equal(rth.length, 300);
  assert.equal(etHm(rth[0][0]), "09:30");
});

test("Handelstage und Nachbarn", () => {
  const d = tradeDays([{ day: "2021-03-02" }, { day: "2021-03-01" }, { day: "2021-03-02" }, { day: "2021-03-05" }]);
  assert.deepEqual(d, ["2021-03-01", "2021-03-02", "2021-03-05"]);
  assert.deepEqual(neighbourDays(d, "2021-03-02"), { prev: "2021-03-01", next: "2021-03-05" });
  assert.deepEqual(neighbourDays(d, "2021-03-03"), { prev: "2021-03-02", next: "2021-03-05" });
  assert.deepEqual(neighbourDays(d, "2021-03-01").prev, null);
});
