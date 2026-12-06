// Navigation „Backtesting“: drei Hauptansichten; alte Direktlinks landen an einem nachvollziehbaren Ort.
import { test } from "node:test";
import assert from "node:assert/strict";
import { normalizeBacktestingParams, mainOf, reportLink, replayLink, dePeriod, deDay } from "../src/lib/backtestingNav.ts";

const norm = (q, d) => normalizeBacktestingParams(new URLSearchParams(q), d);

test("Neue URLs bleiben unverändert (kein Ersetzen beim Laden)", () => {
  for (const q of ["view=backtest", "view=results", "view=results&run=r1&trade=4", "view=replay&day=2026-11-17&sess=both&chart=1m",
    "view=replay&srun=lnny-1&sess=both&trade=12", "view=research&run=x", "view=backtest&data=sessions"]) {
    const r = norm(q);
    assert.equal(r.changed, false, q);
  }
});

test("Ohne view: Standard Backtest; mit run: Bericht in Ergebnisse", () => {
  assert.equal(norm("").params.toString(), "view=backtest");
  assert.equal(norm("run=abc").params.toString(), "view=results&run=abc");
  assert.equal(norm("", "research").view, "research");
});

test("Alte Links werden umgeschrieben", () => {
  const cases = [
    ["view=test", "view=backtest"],
    ["view=test&run=r1", "view=results&run=r1"],
    ["view=sessions", "view=backtest&data=sessions"],
    ["view=sessions&srun=s1", "view=results&srun=s1"],
    ["view=history", "view=results"],
    ["view=compare&ids=a,b", "view=results&compare=a%2Cb"],
    ["view=chart&mode=run&run=r1&trade=3", "view=replay&run=r1&trade=3"],
    ["view=chart&run=r1", "view=replay&run=r1"],
    ["view=chart&mode=sessions&srun=s1&day=2026-11-17&trade=5", "view=replay&srun=s1&day=2026-11-17&trade=5&sess=both"],
    ["view=chart&mode=day&day=2026-11-17&overlay=report:r1", "view=replay&day=2026-11-17"],
    ["view=chart&mode=files", "view=replay"],
    ["view=orderflow", "view=replay"],
    ["view=chart&mode=quick", "view=backtest"],
    ["view=unbekannt", "view=backtest"],
  ];
  for (const [from, to] of cases) {
    const r = norm(from);
    assert.equal(r.params.toString(), to, from);
    assert.equal(r.changed, true, from);
  }
});

test("Fremde Parameter einer Ansicht werden entfernt (keine Mischzustände)", () => {
  assert.equal(norm("view=backtest&run=x&trade=3").params.toString(), "view=backtest");
  assert.equal(norm("view=replay&compare=a,b&chart=5m").params.toString(), "view=replay&chart=5m");
});

test("Hauptansicht der Expertenansicht ist „Ergebnisse“", () => {
  assert.equal(mainOf("research"), "results");
  assert.equal(mainOf("replay"), "replay");
});

test("Hin- und Rückweg Bericht ↔ Trade-Replay behalten Lauf und Trade", () => {
  assert.equal(replayLink("srun", "lnny-1", { trade: 7, day: "2026-11-17" }), "/backtesting?view=replay&srun=lnny-1&day=2026-11-17&sess=both&trade=7");
  assert.equal(reportLink("srun", "lnny-1", 7), "/backtesting?view=results&srun=lnny-1&trade=7");
  assert.equal(replayLink("run", "r1", { trade: 0 }), "/backtesting?view=replay&run=r1&trade=0");
  assert.equal(reportLink("run", "r1", null), "/backtesting?view=results&run=r1");
});

test("Multi-Timeframe-Direktlinks aus PR #24 landen in den drei Ansichten (keine eigene Leiste)", () => {
  assert.equal(norm("view=mtf").params.toString(), "view=backtest&data=mtf");
  assert.equal(norm("view=mtf&mrun=mtf-1").params.toString(), "view=results&mrun=mtf-1");
  assert.equal(norm("view=mtf&mrun=mtf-1&mtrade=2").params.toString(), "view=replay&mrun=mtf-1&trade=2");
  assert.equal(norm("view=results&mrun=mtf-1&trade=2").changed, false);
  assert.equal(replayLink("mrun", "mtf-1", { trade: 2 }), "/backtesting?view=replay&mrun=mtf-1&trade=2");
  assert.equal(reportLink("mrun", "mtf-1", 2), "/backtesting?view=results&mrun=mtf-1&trade=2");
});

test("Datumsanzeige", () => {
  assert.equal(deDay("2026-11-17"), "17.11.2026");
  assert.equal(dePeriod("2026-11-17", "2026-11-17"), "17.11.2026");
  assert.equal(dePeriod("2026-06-01T13:30:00Z", "2026-06-16T13:34:59Z"), "01.06.–16.06.2026");
  assert.equal(dePeriod("2025-12-30", "2026-01-02"), "30.12.2025–02.01.2026");
  assert.equal(dePeriod(null, null), "–");
});
