// ATAS-Demo-Bot: Statusfarben unterscheiden „Feed lebt, kein Signal“ von „Feed unterbrochen“; Replay zeigt nur Bekanntes; Auszahlungen: Null ≠ unbekannt.
import { test } from "node:test";
import assert from "node:assert/strict";
import { nowTone, tickLine, cfRow, cfBest, eventsAt, tickIndexAt, barsAt, protectionAt, modelProtectionAt, replayStart, payoutHeadline } from "../src/lib/demoApi.ts";

test("Feed lebt ohne Signal sieht anders aus als Feed unterbrochen", () => {
  const a = nowTone({ state: "wartet", feed: "lebt", adapterReporting: true });
  const b = nowTone({ state: "wartet", feed: "unterbrochen", adapterReporting: true });
  assert.notEqual(a.tone, b.tone);
  assert.equal(a.word, "WARTET · FEED LEBT");
  assert.equal(b.word, "FEED UNTERBROCHEN");
  assert.equal(nowTone({ state: "gesperrt", feed: "lebt", adapterReporting: true }).tone, "stop");
  assert.equal(nowTone({ state: "Position", feed: "lebt", adapterReporting: true }).word, "POSITION");
  assert.equal(nowTone({ state: "wartet", feed: "lebt", adapterReporting: false }).word, "AUS");
});

const T = Date.parse("2026-12-14T15:00:00Z");
const ev = [
  { t: T, type: "signal", label: "Signal", px: 100, stop: null, target: null, fillKind: null, side: "Long" },
  { t: T + 2000, type: "fill", label: "fill", px: 100.5, stop: null, target: null, fillKind: "ATAS-Demo-Fill", side: "Long" },
  { t: T + 2500, type: "protect-send", label: "Schutz", px: 100.5, stop: 90, target: 121.5, fillKind: null, side: "Long" },
  { t: T + 540000, type: "exit", label: "Ausstieg", px: null, stop: null, target: null, fillKind: null, side: "Long" },
];

test("Rückspulen blendet spätere Fills, Stopänderungen und Ausstieg aus", () => {
  assert.equal(eventsAt(ev, T + 1000).length, 1);
  assert.deepEqual(protectionAt(ev, T + 1000), { stop: null, target: null });
  assert.deepEqual(protectionAt(ev, T + 3000), { stop: 90, target: 121.5 });
  assert.deepEqual(protectionAt(ev, T + 600000), { stop: null, target: null });
  assert.equal(eventsAt(ev, T + 3000).length, 3);
  const mev = [{ t: T, type: "model-fill", label: "", px: 1, stop: 0, target: 3, fillKind: "Modell-Fill", side: "Long" }, { t: T + 60000, type: "model-exit", label: "", px: 3, stop: null, target: null, fillKind: "Modell-Fill", side: "Long" }];
  assert.deepEqual(modelProtectionAt(mev, T - 1), { stop: null, target: null });
  assert.deepEqual(modelProtectionAt(mev, T + 1), { stop: 0, target: 3 });
  assert.deepEqual(modelProtectionAt(mev, T + 60000), { stop: null, target: null });
});

test("Tickindex und Minutendaten: nichts aus der Zukunft", () => {
  const ticks = [{ t: T, p: 1, v: 1, s: 1 }, { t: T + 10, p: 2, v: 1, s: -1 }, { t: T + 20, p: 3, v: 1, s: 1 }];
  assert.equal(tickIndexAt(ticks, T - 1), -1);
  assert.equal(tickIndexAt(ticks, T + 10), 1);
  assert.equal(tickIndexAt(ticks, T + 99), 2);
  const bars = [{ t: "2026-12-14T15:00:00Z", o: 1, h: 2, l: 0, c: 1, v: 1 }, { t: "2026-12-14T15:01:00Z", o: 1, h: 2, l: 0, c: 1, v: 1 }];
  assert.equal(barsAt(bars, T + 59_999).length, 0);
  assert.equal(barsAt(bars, T + 60_000).length, 1);
});

test("Replay beginnt kurz vor dem Signal, nicht vor Datenbeginn", () => {
  assert.equal(replayStart({ startMs: T - 900000, trade: { decidedAt: "2026-12-14T15:00:00Z" } }), T - 120000);
  assert.equal(replayStart({ startMs: T - 60000, trade: { decidedAt: "2026-12-14T15:00:00Z" } }), T - 60000);
});

test("Auszahlungen: wer Geld bekam, Summe, Null getrennt von unbekannt", () => {
  const cut = (known, received) => ({ cut: "", state: "", known, received, requested: 0, pending: 0, paidCount: received > 0 ? 1 : 0, tradingPnl: 0, first: 0, second: 0, further: 0 });
  const acc = (fundedStart, e, f) => ({ start: "", obsLimit: "", obsWhy: "", passDay: null, fundedStart, evalLostDay: null, fundedLostDay: null, liveDay: null, payouts: [],
    fromEval: { "60": e }, fromFunded: f ? { "60": f } : null, segEval: [], segFunded: null, fixedEval: [], endState: "", endBalance: 0 });
  const run = { runId: "mny-x", days: 10, firstDay: "2026-01-02", lastDay: "2026-01-15",
    accounts: { k: [acc("2026-01-05", cut(true, 450), cut(true, 450)), acc(null, cut(true, 0), null), acc("2026-01-06", cut(false, 0), cut(false, 0))] } };
  const e = payoutHeadline(run, "k", "eval", 60);
  assert.deepEqual([e.known, e.unknown, e.withMoney, e.zero, e.total], [2, 1, 1, 1, 450]);
  const f = payoutHeadline(run, "k", "funded", 60);
  assert.deepEqual([f.known, f.unknown, f.withMoney, f.zero], [1, 1, 1, 0]);
});

test("Tick-Datenbank: leer, aktiv, wenig Platz", () => {
  const empty = { overview: { root: "x", exists: false, totalBytes: 0, freeBytes: 50e9, days: 0, complete: 0, partial: 0, running: 0, ticks: 0, openParts: 0, openPartBytes: 0, contracts: [] }, recorder: null, recorderAgeSeconds: null };
  assert.equal(tickLine(empty).tone, "off");
  assert.equal(tickLine(empty).text, "noch keine Ticks aufgenommen");
  const full = { ...empty, overview: { ...empty.overview, exists: true, days: 3, complete: 2, totalBytes: 120 * 1024 ** 2, ticks: 900000 }, recorderAgeSeconds: 5 };
  assert.equal(tickLine(full).tone, "ok");
  assert.match(tickLine(full).text, /3 Tag\(e\) · 2 vollständig · 120 MB/);
  assert.equal(tickLine({ ...full, overview: { ...full.overview, freeBytes: 6e9 } }).tone, "warn");
});

test("Funded-Cashflow: Pro hat keine Flex-Auslegung, Gleichstand unter 50 USD nennt beide", () => {
  const row = (plan, interp, variant, mean) => ({ plan, interp, variant, slip: 1, set: "jeder-tag", h: 60, known: 10, mean });
  const run = { runId: "cfl", createdUtc: "", firstDay: "", lastDay: "", rows: [row("Flex", "gesamt", "A", 961), row("Flex", "gesamt", "C", 968), row("Flex", "gesamt", "B", 500), row("Pro", "-", "A", 641), row("Pro", "-", "C", 300)] };
  assert.equal(cfRow(run, "Pro", "A", 1, "jeder-tag", 60, "zyklus")?.mean, 641);
  assert.equal(cfRow(run, "Flex", "A", 1, "jeder-tag", 60, "zyklus"), undefined);
  assert.deepEqual(cfBest(run, "Flex", 1, "jeder-tag", 60), { variants: ["A", "C"], mean: 968 });
  assert.deepEqual(cfBest(run, "Pro", 1, "jeder-tag", 60), { variants: ["A"], mean: 641 });
});

test("Kontrollzentrale: rote Punkte zuerst, Zeichen statt nur Farbe", async () => {
  const { checkSummary, CHECK_MARK } = await import("../src/lib/demoApi.ts");
  const c = [
    { key: "a", label: "A", state: "ok", value: "", hint: null },
    { key: "b", label: "B", state: "warn", value: "", hint: "tu was" },
    { key: "c", label: "C", state: "bad", value: "", hint: "zuerst" },
  ];
  const s = checkSummary(c);
  assert.equal(s.bad, 1); assert.equal(s.warn, 1); assert.equal(s.ok, 1);
  assert.equal(s.first.key, "c");
  assert.equal(checkSummary([]).first, null);
  for (const k of ["ok", "warn", "bad", "info"]) assert.ok(CHECK_MARK[k].sym && CHECK_MARK[k].word);
});

test("Gate T: Fortschritt zählt erfüllte Kriterien, verletzte werden benannt, jedes Wort ohne Farbe lesbar", async () => {
  const { gateProgress, GATE_MARK } = await import("../src/lib/demoApi.ts");
  const c = (key, state) => ({ key, label: key, state, value: "", rule: "", details: [] });
  const p = gateProgress({ checks: [c("T1", "offen"), c("T2", "ok"), c("T3", "verletzt"), c("T4", "ok")] });
  assert.deepEqual(p, { ok: 2, total: 4, violated: ["T3"] });
  for (const k of ["ok", "offen", "verletzt"]) assert.ok(GATE_MARK[k].word.length > 0);
});

import { pocDistance, activeTriggers, STEP_MARK } from "../src/lib/demoApi.ts";
test("Tagesprotokoll: Abstand zur NY-POC-Zone und relevante Trigger der laufenden Session", () => {
  assert.equal(pocDistance({ lastClose: 28019, pocLower: 27629.75, pocUpper: 27630.25 }), 388.75);
  assert.equal(pocDistance({ lastClose: 27630, pocLower: 27629.75, pocUpper: 27630.25 }), 0);
  assert.equal(pocDistance({ lastClose: 27600, pocLower: 27629.75, pocUpper: 27630.25 }), -29.75);
  assert.equal(pocDistance({ lastClose: null, pocLower: 1, pocUpper: 2 }), null);
  const mk = (phase, last, trig) => ({ key: phase, label: phase, phase, lastClose: last, setups: [{ kind: "OIP-P", triggers: trig }] });
  const t = { sessions: [mk("beendet", 1, [{ label: "alt", price: 5, text: "" }]), mk("läuft", 100, [{ label: "weit", price: 130, text: "" }, { label: "nah", price: 95, text: "" }])] };
  const r = activeTriggers(t);
  assert.deepEqual(r.map((x) => x.label), ["nah", "weit"]);
  assert.equal(r[0].dist, -5);
  assert.deepEqual(activeTriggers({ sessions: [mk("beendet", 1, [{ label: "alt", price: 5, text: "" }])] }), []);
  for (const k of ["erfüllt", "nicht erfüllt", "offen", "nicht auswertbar"]) assert.ok(STEP_MARK[k].sym.length > 0);
});

import { quoteLine } from "../src/lib/demoApi.ts";
test("Geld/Brief: Alter sichtbar, alte Kurse nie ok, fehlende Kurse ehrlich benannt", () => {
  assert.equal(quoteLine(null, "1.3.4").ok, null);
  assert.match(quoteLine(null, "1.3.4").sub, /ab Adapter 1\.3\.5/);
  const fresh = quoteLine({ bid: 100, ask: 100.25, bidSource: "BBO-Ereignis", askSource: "BBO-Ereignis", bidAgeMs: 400, askAgeMs: 900, maxAgeSeconds: 30, statusAgeSeconds: 1 }, "1.3.5");
  assert.equal(fresh.ok, true);
  assert.match(fresh.text, /Spread 0,25/);
  assert.match(fresh.sub, /Brief: 1\.9 s alt/);
  const stale = quoteLine({ bid: 100, ask: 100.25, bidSource: "BBO-Ereignis", askSource: "BBO-Ereignis", bidAgeMs: 400, askAgeMs: 900, maxAgeSeconds: 30, statusAgeSeconds: 45 }, "1.3.5");
  assert.equal(stale.ok, false);                                  // Status selbst ist alt → nicht grün
  assert.equal(quoteLine({ bid: null, ask: null, bidSource: "kein Kurs", askSource: "kein Kurs", bidAgeMs: null, askAgeMs: null, maxAgeSeconds: 30, statusAgeSeconds: 1 }, "1.3.5").ok, false);
});
