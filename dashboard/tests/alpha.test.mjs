// Tests der Research-Lab-Hilfsfunktionen (node --test): deutsche Formate, Ansichten, Heatmap-Palette, Spec-Baukasten,
// Replay-Link, Leaderboard-Abfrage. Kleine synthetische Werte – keine Marktdaten.
import { test } from "node:test";
import assert from "node:assert/strict";
import {
  ALPHA_VIEWS, normalizeAlphaView, num, usd, pct, pval, deDate, deDateTimeUtc, divergingColor, DIVERGING, paperLink, replayLinkFor,
  buildSpec, specLabel, specWarnings, DEFAULT_FORM, leaderboardQuery, DEFAULT_LEADERBOARD, countRows, groupName, CAT, FAMILY_COLOR,
} from "../src/lib/alphaFormat.ts";

test("fünfundzwanzig Ansichten (inkl. ALPHA IV), unbekannte → Command Center", () => {
  assert.equal(ALPHA_VIEWS.length, 25);
  assert.equal(new Set(ALPHA_VIEWS.map((v) => v.key)).size, 25);
  assert.equal(normalizeAlphaView("funded"), "funded");
  assert.equal(normalizeAlphaView("quatsch"), "command");
  assert.equal(normalizeAlphaView(null), "command");
  assert.equal(normalizeAlphaView("a4papers"), "a4papers");
});

test("deutsche Zahlen- und Datumsformate", () => {
  assert.equal(num(1234.56, 2), "1.234,56");
  assert.equal(num(3849.5, 2), "3.849,50");
  assert.equal(num(null), "–");
  assert.equal(usd(-544.5, 2), "-544,50 USD");
  assert.equal(usd(1400, 0, true), "+1.400 USD");
  assert.equal(pct(33.8), "33,8 %");
  assert.equal(pct(0.4, 0, true), "40 %");
  assert.equal(pval(0.0856), "0,086");
  assert.equal(pval(0.00002), "< 0,001");
  assert.equal(deDate("2026-12-13"), "13.12.2026");
  assert.equal(deDate("x"), "–");
  assert.equal(deDateTimeUtc("2026-12-13T05:01:28Z"), "13.12.2026, 05:01 UTC");
});

test("divergierende Palette: 0 neutral, Vorzeichen bestimmt den Farbton, symmetrisch begrenzt", () => {
  assert.equal(divergingColor(0, 100), DIVERGING.mid);
  assert.equal(divergingColor(100, 100), DIVERGING.pos);
  assert.equal(divergingColor(-250, 100), DIVERGING.neg);
  assert.equal(divergingColor(null, 100), DIVERGING.mid);
  const half = divergingColor(50, 100);
  assert.notEqual(half, DIVERGING.mid);
  assert.notEqual(half, DIVERGING.pos);
});

test("Farbe folgt der Entität (feste Reihenfolge)", () => {
  assert.equal(FAMILY_COLOR.v1, CAT[0]);
  assert.equal(FAMILY_COLOR.oipp, CAT[1]);
  assert.equal(FAMILY_COLOR.br0, CAT[2]);
});

test("Spec-Baukasten: Originalregel minimal, Abweichungen ausdrücklich, keine Gebühren im Text", () => {
  const base = buildSpec(DEFAULT_FORM);
  assert.deepEqual(base, { Schema: "alpha-spec-1", Strategy: "br0", Instrument: "MNQ", Sessions: "both", Direction: "both",
    Stop: { Kind: "structural", Value: 0 }, Target: { Kind: "r", Value: 2 }, Contracts: 1, SlipTicks: 1 });
  assert.equal("FeePerSide" in base, false);
  const f = { ...DEFAULT_FORM, strategy: "v1", direction: "short", stop: { kind: "atr", value: 3 }, breakEvenR: 1, timeLimitBars: 30, sizing: "R1", riskBudget: 500, lucid: "Pro", contracts: 4 };
  const s = buildSpec(f);
  assert.deepEqual(s.Stop, { Kind: "atr", Value: 3 });
  assert.equal(s.BreakEvenR, 1);
  assert.equal(s.TimeLimitBars, 30);
  assert.equal(s.Sizing, "R1");
  assert.equal(s.RiskBudget, 500);
  assert.equal(s.Lucid, "Pro");
  assert.match(specLabel(f), /NY POC Reaction V1 · nur Short · 3× ATR14 · Ziel 2R · BE ab 1R · max\. 30 min · R1 500 USD Risiko je Trade · LucidPro 50K/);
  const per = buildSpec({ ...DEFAULT_FORM, perDirection: true, stopShort: { kind: "fixed", value: 40 } });
  assert.deepEqual(per.StopShort, { Kind: "fixed", Value: 40 });
  assert.ok(specWarnings({ ...DEFAULT_FORM, sizing: "R1" }).some((w) => w.includes("R1")));
});

test("Replay-Link für Tag + Session nutzt das bestehende Backtesting-Replay", () => {
  assert.equal(replayLinkFor("2026-01-06", "NewYork"), "/backtesting?view=replay&day=2026-01-06&sess=newyork&chart=1m&speed=1");
  assert.equal(replayLinkFor("2026-01-06", "London"), "/backtesting?view=replay&day=2026-01-06&sess=london&chart=1m&speed=1");
});

test("Paper-Link: URL vor DOI vor arXiv vor SSRN", () => {
  assert.equal(paperLink({ url: "https://doi.org/10.1/x", doi: "10.1/x" }), "https://doi.org/10.1/x");
  assert.equal(paperLink({ doi: "10.2139/ssrn.1" }), "https://doi.org/10.2139/ssrn.1");
  assert.equal(paperLink({ arxivId: "2401.00001" }), "https://arxiv.org/abs/2401.00001");
  assert.equal(paperLink({ ssrnId: "123" }), "https://papers.ssrn.com/sol3/papers.cfm?abstract_id=123");
  assert.equal(paperLink({}), null);
});

test("Leaderboard-Abfrage: Standard 1 MNQ, 1 Tick, ≥ 30 Trades, nach Netto absteigend", () => {
  const p = new URLSearchParams(leaderboardQuery(DEFAULT_LEADERBOARD));
  assert.equal(p.get("contracts"), "1");
  assert.equal(p.get("slip"), "1");
  assert.equal(p.get("minTrades"), "30");
  assert.equal(p.get("sort"), "net");
  assert.equal(p.get("desc"), "true");
  assert.equal(p.has("study"), false);
});

test("Lucid-Zählungen je Stichtag, fehlende → null; Gruppennamen lesbar", () => {
  const rows = countRows({ alle: { "7": { N: 10, Passed: 1, Lost: 0, Blocked: 0, Open: 9, NoData: 0 } } }, "alle");
  assert.equal(rows.length, 7);
  assert.equal(rows[0].c.Passed, 1);
  assert.equal(rows[1].c, null);
  assert.equal(groupName("v1|Flex"), "NY POC Reaction V1 · LucidFlex 50K (DLL 1.200)");
  assert.equal(groupName("br0|short"), "B/R0 · nur Short");
});
