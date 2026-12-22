// Kommandozentrale: Tick→Kerze, 1m→5m/15m, Range/4RxV, Veraltet-Logik, Feed-Zusammenfassung, Kennzahlen, Status, Overlays.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import vm from "node:vm";
import { MinuteModel, aggregateBars, applyTick, newBar, bucketStart, cumulativeDelta, RangeBuilder, RxvBuilder } from "../src/lib/cc/bars.ts";
import { ageSeconds, freshness, isStaleAge, fmtAge, staleText, RateWindow } from "../src/lib/cc/stale.ts";
import { collapseFeed, mergeDecisions } from "../src/lib/cc/feed.ts";
import {
  computeMetrics, equityCurve, dailyPnl, heatmapWeekdayHour, rDistribution, periodBounds, filterDays, commonDays,
  previousWeekday, slippageTicks, tradeNet, tradingDayEt, etWeekdayHour,
} from "../src/lib/cc/metrics.ts";
import { requiredSummary, armedDisplay, displayStatus, protectiveMeta, firstOpenRequired, effectiveCondition } from "../src/lib/cc/status.ts";
import { currentR, ladder, ticksBetween, rewardRisk, unrealized } from "../src/lib/cc/position.ts";
import { selectLevels, levelActiveAt, distanceTicks, isNear, checkSeq } from "../src/lib/cc/levels.ts";

const T0 = Date.parse("2026-12-21T14:30:00Z");
const tk = (msOff, p, q = 1, a = "B") => [T0 + msOff, p, q, a];

// ---------------------------------------------------------------- Tick → Kerze
test("Tick→Kerze: OHLC, Volumen, Delta; unbekannte Seite zählt nicht ins Delta", () => {
  const b = newBar(tk(0, 100, 2, "B"), 0);
  applyTick(b, tk(1, 101, 3, "S"));
  applyTick(b, tk(2, 99.5, 4, "U"));
  applyTick(b, tk(3, 100.25, 1, "B"));
  assert.deepEqual([b.o, b.h, b.l, b.c, b.v], [100, 101, 99.5, 100.25, 10]);
  assert.equal(b.d, 2 - 3 + 1);
  assert.equal(b.u, 4);
  assert.equal(b.n, 4);
});

test("Tick→Kerze: nur Ticks ohne Seite ⇒ Delta bleibt null (nicht 0 erfinden)", () => {
  const b = newBar(tk(0, 100, 2, "U"), 0);
  applyTick(b, tk(1, 100, 1, "U"));
  assert.equal(b.d, null);
});

test("bucketStart: Minutengrenze exakt", () => {
  assert.equal(bucketStart(T0, 60), T0 / 1000);
  assert.equal(bucketStart(T0 + 59_999, 60), T0 / 1000);
  assert.equal(bucketStart(T0 + 60_000, 60), T0 / 1000 + 60);
});

test("MinuteModel: Minutenwechsel schließt Kerze, laufende Kerze entwickelt sich mit jedem Trade, kein Trade geht verloren", () => {
  const m = new MinuteModel();
  m.reset([], null);
  const ticks = [tk(0, 100), tk(10_000, 101, 2, "S"), tk(59_999, 100.5), tk(60_000, 102), tk(61_000, 101.75, 5, "S")];
  const closed = m.ingest(ticks);
  assert.equal(closed, 1);
  assert.equal(m.closed.length, 1);
  assert.deepEqual([m.closed[0].o, m.closed[0].h, m.closed[0].l, m.closed[0].c, m.closed[0].v], [100, 101, 100, 100.5, 4]);
  assert.equal(m.forming.t, T0 / 1000 + 60);
  assert.equal(m.forming.c, 101.75);
  const totalV = m.all().reduce((s, b) => s + b.v, 0);
  assert.equal(totalV, ticks.reduce((s, t) => s + t[2], 0));
  assert.equal(m.ticksSeen, 5);
});

test("MinuteModel: verspäteter Trade wird in die richtige geschlossene Minute gebucht", () => {
  const m = new MinuteModel();
  m.reset([], null);
  m.ingest([tk(0, 100), tk(60_000, 101)]);
  m.ingest([tk(30_000, 98, 7, "S")]);
  assert.equal(m.closed[0].l, 98);
  assert.equal(m.closed[0].v, 8);
  assert.equal(m.forming.v, 1);
});

test("MinuteModel: identische Server-Kerze zählt keine Abweichung", () => {
  const m = new MinuteModel();
  m.reset([], null);
  m.ingest([tk(0, 100, 2, "B"), tk(1000, 101, 1, "S"), tk(60_000, 102)]);
  m.applyServerBar({ t: T0 / 1000, o: 100, h: 101, l: 100, c: 101, v: 3, d: 1 });
  assert.equal(m.serverBars, 1);
  assert.equal(m.mismatches, 0);
});

test("MinuteModel: Server-Kerze ersetzt eigene Berechnung", () => {
  const m = new MinuteModel();
  m.reset([], null);
  m.ingest([tk(0, 100), tk(1000, 101)]);
  m.applyServerBar({ t: T0 / 1000, o: 100, h: 101, l: 100, c: 101, v: 99, d: 5 });
  assert.equal(m.mismatches, 1, "Abweichung wird gezählt");
  assert.equal(m.forming, null);
  assert.equal(m.closed[0].v, 99);
  m.ingest([tk(60_000, 102)]);
  assert.equal(m.closed.length, 1);
  assert.equal(m.forming.t, T0 / 1000 + 60);
});

// ---------------------------------------------------------------- 1m → 5m / 15m
test("Aggregation 1m→5m/15m: Grenzen, OHLC, Volumen, Delta (null+null bleibt null)", () => {
  const base = T0 / 1000; // 14:30 UTC → 5m/15m-Grenze
  const m1 = [];
  for (let i = 0; i < 20; i++) m1.push({ t: base + i * 60, o: 100 + i, h: 101 + i, l: 99 + i, c: 100.5 + i, v: 10, d: i % 2 ? -1 : 2 });
  const m5 = aggregateBars(m1, 300);
  assert.equal(m5.length, 4);
  assert.deepEqual([m5[0].t, m5[0].o, m5[0].h, m5[0].l, m5[0].c, m5[0].v, m5[0].d], [base, 100, 105, 99, 104.5, 50, 2 - 1 + 2 - 1 + 2]);
  const m15 = aggregateBars(m1, 900);
  assert.equal(m15.length, 2);
  assert.equal(m15[0].v, 150);
  assert.equal(m15[1].t, base + 900);
  const nulls = aggregateBars([{ t: base, o: 1, h: 1, l: 1, c: 1, v: 1, d: null }, { t: base + 60, o: 1, h: 1, l: 1, c: 1, v: 1, d: null }], 300);
  assert.equal(nulls[0].d, null);
});

test("Aggregation: laufende 1m-Kerze fließt in laufende 5m-Kerze ein", () => {
  const m = new MinuteModel();
  m.reset([], null);
  m.ingest([tk(0, 100), tk(60_000, 103), tk(125_000, 97, 2, "S")]);
  const m5 = aggregateBars(m.all(), 300);
  assert.equal(m5.length, 1);
  assert.deepEqual([m5[0].h, m5[0].l, m5[0].c, m5[0].v, m5[0].d], [103, 97, 97, 4, 1 + 1 - 2]);
});

test("Kumuliertes Delta markiert unbekannte Kerzen", () => {
  const cd = cumulativeDelta([{ t: 1, o: 0, h: 0, l: 0, c: 0, v: 0, d: 3 }, { t: 2, o: 0, h: 0, l: 0, c: 0, v: 0, d: null }, { t: 3, o: 0, h: 0, l: 0, c: 0, v: 0, d: -5 }]);
  assert.deepEqual(cd.map((x) => x.cd), [3, 3, -2]);
  assert.deepEqual(cd.map((x) => x.known), [true, false, true]);
});

// ---------------------------------------------------------------- Range / 4RxV
test("Range 8T: Kerze schließt an der Grenze, auslösender Trade eröffnet die nächste", () => {
  const r = new RangeBuilder(8);
  r.ingest([tk(0, 100), tk(1, 101), tk(2, 102), tk(3, 102.25)]);
  assert.equal(r.bars.length, 2);
  assert.equal(r.bars[0].h, 102);
  assert.equal(r.bars[0].c, 102);
  assert.equal(r.bars[1].o, 102.25);
  assert.equal(r.bars[0].v + r.bars[1].v, 4);
});

test("Range: Lücke > 60 s beginnt neue Kerze mit gap-Markierung", () => {
  const r = new RangeBuilder(8);
  r.ingest([tk(0, 100), tk(61_000, 100.25)]);
  assert.equal(r.bars.length, 2);
  assert.equal(r.bars[1].gap, true);
});

test("4RxV-Port entspricht engine.js (gleiche Kerzen für eine echte Tickfolge)", () => {
  const file = new URL("../public/pulse24/engine.js", import.meta.url);
  const { Tape, Bars } = vm.runInNewContext(readFileSync(file, "utf8") + "\n({ Tape, Bars })");
  // deterministische Folge (kein Zufall): Sägezahn mit Trend
  const prices = [];
  let p = 21000;
  for (let i = 0; i < 400; i++) { p += [1, 1, -1, 2, -3, 1, 0.5, -0.25, 0.25, -2, 3, -1][i % 12] * 0.25 * (1 + (i % 5)); prices.push(Math.round(p * 4) / 4); }
  const tape = new Tape();
  const ticks = [];
  prices.forEach((px, i) => {
    const ms = T0 + i * 100;
    const iso = new Date(ms).toISOString().replace("Z", "0000Z");
    const side = i % 3 ? "B" : "S";
    tape.add(iso, px, 1 + (i % 4), side, "MNQH7");
    ticks.push([ms, px, 1 + (i % 4), side]);
  });
  const ref = new Bars(tape, 4, 1);
  ref.extend();
  const mine = new RxvBuilder(4);
  mine.ingest(ticks);
  assert.equal(mine.bars.length, ref.b.length);
  ref.b.forEach((b, i) => {
    const m = mine.bars[i];
    assert.deepEqual([m.o, m.h, m.l, m.c, m.v, m.d], [b.o / 4, b.h / 4, b.l / 4, b.c / 4, b.v, b.d], `Kerze ${i}`);
    assert.equal(m.settled, b.settled, `settled ${i}`);
  });
});

test("4RxV: Beispiel aus pulse24.test (Trigger wird nächste Kerze, Docht bleibt an alter Kerze)", () => {
  const r = new RxvBuilder(4);
  r.ingest([100, 101, 102, 99, 98.75].map((p, i) => tk(i, p, 2, "S")));
  assert.equal(r.bars.length, 3);
  assert.equal(r.bars[0].c, 101);
  assert.equal(r.bars[0].h, 102);
  assert.equal(r.bars[0].v, 4);
  assert.equal(r.bars[1].c, 99);
  assert.equal(r.bars.reduce((s, b) => s + b.d, 0), -10);
});

// ---------------------------------------------------------------- Veraltet-Logik
test("Stale: unbekannt = veraltet, Schwellen live/verzögert/veraltet", () => {
  const now = Date.parse("2026-12-22T15:00:00Z");
  assert.equal(ageSeconds(null, now), null);
  assert.equal(ageSeconds("kaputt", now), null);
  assert.equal(ageSeconds("2026-12-22T14:59:58Z", now), 2);
  assert.equal(ageSeconds(now + 5000, now), 0, "Uhrversatz → 0, nicht negativ");
  assert.equal(freshness(null), "unknown");
  assert.equal(freshness(1), "live");
  assert.equal(freshness(5), "delayed");
  assert.equal(freshness(11), "stale");
  assert.equal(isStaleAge(null), true);
  assert.equal(isStaleAge(10), false);
  assert.equal(isStaleAge(10.5), true);
  assert.equal(fmtAge(0.85), "850 ms");
  assert.equal(fmtAge(-0.4), "0 ms", "negatives Alter (Uhrversatz) wird 0");
  assert.equal(fmtAge(42), "42 s");
  assert.equal(fmtAge(185), "3 min");
  assert.equal(staleText(null), "Alter unbekannt");
  assert.equal(staleText(42), "veraltet seit 42 s");
});

test("RateWindow: Ticks/s über gleitendes Fenster, alte Einträge fallen heraus", () => {
  const w = new RateWindow(5000);
  w.add(0, 100);
  w.add(1000, 150);
  assert.equal(w.rate(1000), 50);
  assert.equal(w.rate(5600), 30);
  assert.equal(w.rate(20000), 0);
});

// ---------------------------------------------------------------- Feed
const dec = (t, text, extra = {}) => ({ timeUtc: `2026-12-22T15:00:${String(t).padStart(2, "0")}Z`, strategyId: "br0", kind: "setup", text, source: "atas-sim", ...extra });

test("Feed: gleiche aufeinanderfolgende Meldungen werden zusammengefasst, neueste zuerst", () => {
  const out = collapseFeed([dec(1, "wartet auf POC"), dec(2, "wartet auf POC"), dec(3, "wartet auf POC", { count: 3 }), dec(4, "Setup erkannt"), dec(5, "wartet auf POC")]);
  assert.equal(out.length, 3);
  assert.equal(out[0].text, "wartet auf POC");
  assert.equal(out[0].count, 1);
  assert.equal(out[1].text, "Setup erkannt");
  assert.equal(out[2].count, 5);
  assert.equal(out[2].firstUtc, "2026-12-22T15:00:01Z");
  assert.equal(out[2].timeUtc, "2026-12-22T15:00:03Z");
});

test("Feed: verschiedene Strategien werden nie vermischt", () => {
  const out = collapseFeed([dec(1, "x"), dec(2, "x", { strategyId: "p1" }), dec(3, "x")]);
  assert.equal(out.length, 2);
  assert.equal(out.find((d) => d.strategyId === "br0").count, 2);
});

test("Feed: mergeDecisions entfernt Duplikate und begrenzt", () => {
  const a = [dec(1, "a"), dec(2, "b")];
  const merged = mergeDecisions(a, [dec(2, "b"), dec(3, "c")], 2);
  assert.deepEqual(merged.map((d) => d.text), ["b", "c"]);
});

// ---------------------------------------------------------------- Kennzahlen
const tr = (id, day, net, extra = {}) => ({ id, strategyId: "s", source: "backtest", day, side: "Long", qty: 1, net, ...extra });

test("Kennzahlen: Trefferquote, PF, Expectancy, Ø Gewinner/Verlierer, Max DD, Verlustserie", () => {
  const trades = [
    tr("1", "2026-12-01", 100, { entryUtc: "2026-12-01T14:35:00Z", exitUtc: "2026-12-01T14:45:00Z", r: 1 }),
    tr("2", "2026-12-01", -50, { entryUtc: "2026-12-01T15:00:00Z", exitUtc: "2026-12-01T15:05:00Z", r: -0.5 }),
    tr("3", "2026-12-02", -50, { side: "Short", exitUtc: "2026-12-02T15:05:00Z", r: -0.5 }),
    tr("4", "2026-12-03", 200, { side: "Short", exitUtc: "2026-12-03T15:05:00Z", r: 2 }),
    tr("5", "2026-12-04", null, { exitUtc: "2026-12-04T15:05:00Z" }),
  ];
  const m = computeMetrics(trades);
  assert.equal(m.trades, 5);
  assert.equal(m.withPnl, 4);
  assert.equal(m.activeDays, 4);
  assert.equal(m.wins, 2);
  assert.equal(m.losses, 2);
  assert.equal(m.winRate, 0.5);
  assert.equal(m.profitFactor, 3);
  assert.equal(m.expectancy, 50);
  assert.equal(m.avgWin, 150);
  assert.equal(m.avgLoss, -50);
  assert.equal(m.net, 200);
  assert.equal(m.maxDrawdown, 100);
  assert.equal(m.longestLossStreak, 2);
  assert.equal(m.avgR, 0.5);
  assert.equal(m.long.trades, 3);
  assert.equal(m.short.net, 150);
  assert.equal(m.timeInMarket.measured, 2);
  assert.equal(m.timeInMarket.avgMin, 7.5);
});

test("Kennzahlen: leere Liste ohne NaN", () => {
  const m = computeMetrics([]);
  assert.equal(m.trades, 0);
  assert.equal(m.winRate, null);
  assert.equal(m.profitFactor, null);
  assert.equal(m.net, 0);
  assert.equal(m.tradesPerWeek, null);
});

test("Kennzahlen: nur Gewinner ⇒ PF unendlich (nicht NaN)", () => {
  assert.equal(computeMetrics([tr("1", "2026-12-01", 10)]).profitFactor, Infinity);
});

test("Netto aus gross − fees; Slippage in Ticks (positiv = ungünstig)", () => {
  assert.equal(tradeNet({ ...tr("x", "2026-12-01", null), gross: 20, fees: 2.5 }), 17.5);
  assert.equal(slippageTicks({ ...tr("x", "d", 0), entry: 100.5, expectedFill: 100 }), 2);
  assert.equal(slippageTicks({ ...tr("x", "d", 0), side: "Short", entry: 100.5, expectedFill: 100 }), -2);
  assert.equal(slippageTicks(tr("x", "d", 0)), null);
});

test("Equity-Kurve und Drawdown chronologisch", () => {
  const eq = equityCurve([tr("b", "2026-12-02", -30), tr("a", "2026-12-01", 50), tr("c", "2026-12-03", 10)]);
  assert.deepEqual(eq.map((p) => p.equity), [50, 20, 30]);
  assert.deepEqual(eq.map((p) => p.drawdown), [0, -30, -20]);
});

test("Tageskalender: Netto je Tag", () => {
  const d = dailyPnl([tr("1", "2026-12-01", 10), tr("2", "2026-12-01", -4), tr("3", "2026-12-02", null)]);
  assert.deepEqual(d.get("2026-12-01"), { net: 6, trades: 2 });
  assert.deepEqual(d.get("2026-12-02"), { net: 0, trades: 1 });
});

test("Heatmap Wochentag × Stunde in New-York-Zeit (Sommer/Winter)", () => {
  // 22.12.2026 = Dienstag; 14:35 UTC = 09:35 ET (Winterzeit)
  assert.deepEqual(etWeekdayHour(Date.parse("2026-12-22T14:35:00Z")), { wd: 1, hour: 9 });
  // 15.07.2026 = Mittwoch; 13:35 UTC = 09:35 ET (Sommerzeit)
  assert.deepEqual(etWeekdayHour(Date.parse("2026-07-15T13:35:00Z")), { wd: 2, hour: 9 });
  const h = heatmapWeekdayHour([tr("1", "2026-12-22", 20, { entryUtc: "2026-12-22T14:35:00Z" }), tr("2", "2026-12-22", 5)]);
  assert.equal(h.count[1][9], 1);
  assert.equal(h.net[1][9], 20);
  assert.equal(h.unplaced, 1);
});

test("R-Verteilung", () => {
  const bins = rDistribution([tr("1", "d", 0, { r: -1 }), tr("2", "d", 0, { r: -0.9 }), tr("3", "d", 0, { r: 1.2 }), tr("4", "d", 0, { r: 2 })], 1);
  assert.deepEqual(bins.map((b) => [b.from, b.count]), [[-1, 2], [0, 0], [1, 1], [2, 1]]);
});

test("Zeiträume: Heute/Gestern (Wochentag)/7T/30T/Monat/Zeitraum", () => {
  const today = "2026-12-21"; // Montag
  assert.deepEqual(periodBounds("today", today), { from: today, to: today });
  assert.deepEqual(periodBounds("yesterday", today), { from: "2026-12-18", to: "2026-12-18" });
  assert.deepEqual(periodBounds("7d", today), { from: "2026-12-15", to: today });
  assert.deepEqual(periodBounds("30d", today), { from: "2026-11-22", to: today });
  assert.deepEqual(periodBounds("month", today), { from: "2026-12-01", to: today });
  assert.deepEqual(periodBounds("all", today), { from: null, to: null });
  assert.deepEqual(periodBounds("range", today, { from: "2026-12-02", to: "2026-12-05" }), { from: "2026-12-02", to: "2026-12-05" });
  assert.equal(previousWeekday("2026-12-22"), "2026-12-21");
  const rows = [{ day: "2026-12-01" }, { day: "2026-12-18" }, { day: "2026-12-21" }];
  assert.equal(filterDays(rows, periodBounds("7d", today)).length, 2);
});

test("Gleiche Tage: Schnittmenge der beobachteten Tage", () => {
  const s = commonDays([["a", "b", "c"], ["b", "c", "d"], ["c", "b"]]);
  assert.deepEqual([...s].sort(), ["b", "c"]);
  assert.equal(commonDays([]).size, 0);
});

test("Handelstag ET: ab 18:00 ET zählt der Folgetag, Wochenende → Montag", () => {
  assert.equal(tradingDayEt(Date.parse("2026-12-21T15:00:00Z")), "2026-12-21");
  assert.equal(tradingDayEt(Date.parse("2026-12-21T23:30:00Z")), "2026-12-22"); // 18:30 ET
  assert.equal(tradingDayEt(Date.parse("2026-12-19T15:00:00Z")), "2026-12-21"); // Samstag
});

// ---------------------------------------------------------------- Status / Position / Overlays
test("Pflichtbedingungen: X von Y, nicht relevante zählen nicht", () => {
  const c = (id, state, required = true) => ({ id, name: id, state, required, source: "x" });
  const s = requiredSummary([c("a", "PASSED"), c("b", "WAITING"), c("c", "NOT_APPLICABLE"), c("d", "PASSED", false), c("e", "FAILED")]);
  assert.deepEqual([s.passed, s.total], [1, 3]);
  assert.equal(s.text, "1 von 3 Pflichtbedingungen erfüllt");
  assert.equal(firstOpenRequired([c("a", "PASSED"), c("b", "WAITING")]).id, "b");
});

test("Scharf-Anzeige: veraltete Telemetrie ist nie scharf; Shadow nie; nur atas-sim + orderCapable + armed", () => {
  const layers = (armed) => [{ id: "armed", label: "armed", state: armed, source: "x" }];
  assert.equal(armedDisplay({ mode: "atas-sim", stale: true, orderCapable: true, layers: layers("yes") }), "unbekannt");
  assert.equal(armedDisplay({ mode: "shadow", stale: false, orderCapable: true, layers: layers("yes") }), "nicht scharf");
  assert.equal(armedDisplay({ mode: "atas-sim", stale: false, orderCapable: false, layers: layers("yes") }), "nicht scharf");
  assert.equal(armedDisplay({ mode: "atas-sim", stale: false, orderCapable: true, layers: layers("yes") }), "scharf");
  assert.equal(armedDisplay({ mode: "atas-sim", stale: false, orderCapable: true, layers: layers("unknown") }), "unbekannt");
  assert.equal(displayStatus({ status: "IN_POSITION", stale: true }).stale, true);
  assert.equal(displayStatus({ status: "IN_POSITION", stale: false }).label, "In Position");
});

test("Schutzorder: geplant ist nie bestätigt", () => {
  assert.equal(protectiveMeta("geplant").confirmed, false);
  assert.equal(protectiveMeta("gesendet").confirmed, false);
  assert.equal(protectiveMeta("bestätigt").confirmed, true);
});

test("Position: R, Leiste Stop–Entry–Target, Ticks, CRV, Unrealisiert", () => {
  assert.equal(currentR("Long", 100, 99, 101.5), 1.5);
  assert.equal(currentR("Short", 100, 101, 99.5), 0.5);
  assert.equal(currentR("Long", 100, 100, 101), null);
  const l = ladder(99, 100, 102, 101);
  assert.ok(Math.abs(l.entry - 1 / 3) < 1e-9);
  assert.ok(Math.abs(l.current - 2 / 3) < 1e-9);
  assert.equal(ladder(101, 100, 98, 97).current, 1.1, "Short jenseits Target am Rand begrenzt");
  assert.equal(ticksBetween(100.5, 100), 2);
  assert.equal(rewardRisk("Long", 100, 99, 102), 2);
  assert.equal(unrealized("Long", 100, 101, 3, 2), 6);
});

test("Overlays: Standard nur decision der gewählten Strategie, kein Lookahead, Nähe", () => {
  const L = [
    { id: "a", label: "POC", kind: "poc", category: "decision", price: 100, strategyId: "br0" },
    { id: "b", label: "VWAP", kind: "vwap", category: "analysis", price: 99, strategyId: "br0" },
    { id: "c", label: "Zone", kind: "zone", category: "decision", upper: 101, lower: 100.5, strategyId: "p1", fromUtc: "2026-12-22T14:30:00Z", toUtc: "2026-12-22T15:00:00Z" },
  ];
  assert.deepEqual(selectLevels(L, "br0", new Set(["decision"])).map((l) => l.id), ["a"]);
  assert.deepEqual(selectLevels(L, "br0", new Set(["decision", "analysis"])).map((l) => l.id), ["a", "b"]);
  assert.equal(levelActiveAt(L[2], Date.parse("2026-12-22T14:29:59Z")), false);
  assert.equal(levelActiveAt(L[2], Date.parse("2026-12-22T14:45:00Z")), true);
  assert.equal(levelActiveAt(L[0], 0), true);
  assert.equal(distanceTicks(L[2], 100.75), 0);
  assert.equal(distanceTicks(L[2], 102), 4);
  assert.equal(distanceTicks(L[0], 99), -4);
  assert.equal(isNear(L[0], 101.5, 8), true);
  assert.equal(isNear(L[0], 103, 8), false);
});

test("Stream-Sequenz: Lücke ⇒ gap (Snapshot neu holen), alte ⇒ duplicate", () => {
  assert.equal(checkSeq(null, 5), "first");
  assert.equal(checkSeq(5, 6), "ok");
  assert.equal(checkSeq(5, 5), "duplicate");
  assert.equal(checkSeq(5, 8), "gap");
});

test("Replay-Link: Daten-API wird auf Dashboard-Ansicht abgebildet, nie direkt auf /api", async () => {
  const { replayTarget } = await import("../src/lib/cc/replay.ts");
  const t = { id: "1", strategyId: "br0", source: "atas-sim", day: "2026-12-22", side: "Long", qty: 1 };
  assert.equal(replayTarget({ ...t, replayUrl: "/api/demo/replay?run=r1&sig=s2" }), "/demo?a=trades&run=r1&sig=s2");
  assert.equal(replayTarget({ ...t, replayUrl: "/backtesting?view=replay&day=2026-12-01" }), "/backtesting?view=replay&day=2026-12-01");
  assert.equal(replayTarget({ ...t, replayUrl: "/api/other" }), "/backtesting?view=replay&day=2026-12-22");
  assert.equal(replayTarget(t), "/backtesting?view=replay&day=2026-12-22");
});

test("Veraltete ATAS-Telemetrie: nur frische Shadow-Bedingungen bleiben sichtbar, Rest unbekannt", () => {
  const now = Date.parse("2026-12-22T19:19:20Z");
  const shadow = { id: "a", name: "A", state: "PASSED", required: true, source: "Shadow · Recorder-Ticks", timeUtc: "2026-12-22T19:19:16Z" };
  const old = { ...shadow, id: "b", timeUtc: "2026-12-22T19:18:00Z" };
  const atas = { ...shadow, id: "c", source: "PULSE-Adapter run.json", state: "EXPIRED" };
  assert.equal(effectiveCondition(shadow, true, now).shownState, "PASSED");
  assert.equal(effectiveCondition(shadow, true, now).viaShadow, true);
  assert.equal(effectiveCondition(old, true, now).shownState, "UNKNOWN"); // Backend antwortet nicht mehr ⇒ auch Shadow veraltet
  assert.equal(effectiveCondition(atas, true, now).shownState, "UNKNOWN");
  assert.equal(effectiveCondition(atas, false, now).shownState, "EXPIRED");
  assert.equal(effectiveCondition(shadow, false, now).viaShadow, false);
});

test("Versionsangabe: Nummer mit v, sprechender Text unverändert", async () => {
  const { fmtVersion } = await import("../src/lib/cc/format.ts");
  assert.equal(fmtVersion("1.3.5"), "v1.3.5");
  assert.equal(fmtVersion("Adapter 1.3.5 · B/R0 v1"), "Adapter 1.3.5 · B/R0 v1");
  assert.equal(fmtVersion(null), "–");
});
