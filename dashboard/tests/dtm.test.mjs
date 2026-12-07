// Tagesmanagement: Status zur Uhr (nur Vergangenes), Kurven mit/ohne, Verteilung, ehrliches Urteil, Direktlinks überleben die Navigation.
import { test } from "node:test";
import assert from "node:assert/strict";
import { dtmStatusAt, curve, dayBuckets, verdict, EMPTY_STATE } from "../src/lib/dtmApi.ts";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";

const S = (o) => ({ ...EMPTY_STATE, ...o });
const day = {
  sessions: [
    { key: "London", startUtc: "2026-03-03T08:00:00Z", endUtc: "2026-03-03T11:00:00Z", closeOutUtc: "2026-03-03T10:50:00Z" },
    { key: "NewYork", startUtc: "2026-03-03T14:30:00Z", endUtc: "2026-03-03T17:30:00Z", closeOutUtc: "2026-03-03T17:20:00Z" },
  ],
  trades: [{ id: 1, session: "London", strategy: "S1 ny-poc", side: "Long", entryUtc: "2026-03-03T08:31:00Z", exitUtc: "2026-03-03T08:50:00Z", net: -20 }],
  events: [
    { at: "2026-03-03T08:30:00Z", kind: "Entscheidung", entryId: 1, session: "London", action: "Allow", reason: "erlaubt: Trade 1", net: null, state: S({}) },
    { at: "2026-03-03T08:50:00Z", kind: "Abschluss", entryId: 1, session: "London", action: null, reason: "Trade 1 geschlossen", net: -20, state: S({ trades: 1, losses: 1, consecLosses: 1, dayNet: -20 }) },
    { at: "2026-03-03T15:10:00Z", kind: "Abschluss", entryId: 2, session: "NewYork", action: "StopDay", reason: "→ Tagesverlustgrenze", net: -25,
      state: S({ trades: 2, losses: 2, consecLosses: 2, dayNet: -45, stop: "StopDay", stopReason: "Tagesverlustgrenze −2R erreicht", stopKind: "loss" }) },
  ],
};
const at = (iso) => Date.parse(iso);

test("dtmStatusAt: Farbe aus dem Zustand zur Uhr – nichts aus der Zukunft", () => {
  assert.equal(dtmStatusAt(day, at("2026-03-03T07:00:00Z")).key, "closed", "vor der Session");
  assert.equal(dtmStatusAt(day, at("2026-03-03T08:10:00Z")).key, "waiting");
  assert.equal(dtmStatusAt(day, at("2026-03-03T08:30:30Z")).key, "ready", "Signal liegt an, ALLOW");
  const sameMinute = { ...day, trades: [{ ...day.trades[0], entryUtc: "2026-03-03T08:30:00Z" }] };
  assert.equal(dtmStatusAt(sameMinute, at("2026-03-03T08:30:00Z")).key, "ready", "Fill in derselben Minute: zuerst GRÜN");
  assert.equal(dtmStatusAt(sameMinute, at("2026-03-03T08:31:00Z")).key, "pause");
  const open = dtmStatusAt(day, at("2026-03-03T08:40:00Z"));
  assert.equal(open.key, "pause"); assert.match(open.reason, /Position offen/);
  const after = dtmStatusAt(day, at("2026-03-03T09:00:00Z"));
  assert.equal(after.key, "waiting"); assert.equal(after.state.dayNet, -20);
  assert.equal(dtmStatusAt(day, at("2026-03-03T10:55:00Z")).key, "closed", "Close-Out");
  assert.equal(dtmStatusAt(day, at("2026-03-03T15:00:00Z")).state.stop, null, "Stopp erst nach dem Ereignis sichtbar");
  const stop = dtmStatusAt(day, at("2026-03-03T15:11:00Z"));
  assert.equal(stop.key, "loss"); assert.match(stop.reason, /Tagesverlustgrenze/);
});

test("dtmStatusAt: Tagesziel → GOLD, Session-Stopp → GELB, Tradezahl → GRAU", () => {
  const ev = (o) => ({ at: "2026-03-03T09:00:00Z", kind: "Abschluss", entryId: 1, session: "London", action: null, reason: "x", net: 1, state: S({}), ...o });
  const t = at("2026-03-03T09:30:00Z");
  assert.equal(dtmStatusAt({ ...day, trades: [], events: [ev({ state: S({ stop: "StopDay", stopKind: "target", stopReason: "Tagesziel" }) })] }, t).key, "target");
  assert.equal(dtmStatusAt({ ...day, trades: [], events: [ev({ state: S({ stop: "StopDay", stopKind: "count", stopReason: "max. 2" }) })] }, t).key, "closed");
  const sess = dtmStatusAt({ ...day, trades: [], events: [ev({ action: "StopSession", reason: "Trade 2 geschlossen → max. 2 Trades in dieser Session erreicht" })] }, t);
  assert.equal(sess.key, "pause"); assert.match(sess.reason, /^max\. 2 Trades/);
  assert.equal(dtmStatusAt({ ...day, trades: [], events: [ev({ action: "StopSession" })] }, at("2026-03-03T15:00:00Z")).key, "waiting", "neue Session: wieder erlaubt");
});

test("curve: Equity und Drawdown nach Ausstiegszeit", () => {
  const c = curve([{ exitUtc: "2026-01-02T10:00:00Z", net: 50 }, { exitUtc: "2026-01-01T10:00:00Z", net: 100 }, { exitUtc: "2026-01-03T10:00:00Z", net: -80 }]);
  assert.deepEqual(c.map((p) => p.equity), [100, 150, 70]);
  assert.deepEqual(c.map((p) => p.drawdown), [0, 0, -80]);
});

test("dayBuckets und Urteil", () => {
  assert.deepEqual(dayBuckets({ days0: 5, days1: 4, days2: 3, days3to5: 2, daysOver5: 1 }).map((b) => b.count), [5, 4, 3, 2, 1]);
  const c = { rule: "D1", improves: false, reducesDd: false, deltaNet: 50, deltaDd: -10, triggerDays: 3 };
  assert.equal(verdict(c).text, "kein belastbarer Vorteil", "ohne Holm-Signifikanz kein „verbessert“");
  assert.equal(verdict({ ...c, improves: true }).tone, "good");
  assert.equal(verdict({ ...c, triggerDays: 0 }).text, "greift nie");
  assert.equal(verdict({ ...c, deltaNet: -5, deltaDd: 3 }).tone, "bad");
  assert.equal(verdict({ ...c, rule: "D0" }).text, "Basis");
});

test("Direktlinks Tagesmanagement und Replay mit Panel überleben die Navigation", () => {
  const r = normalizeBacktestingParams(new URLSearchParams("view=results&dtm=dtm-20261206-233916&dtab=rules&dc=portfolio&dr=D9&dday=2026-06-29"));
  assert.equal(r.view, "results"); assert.equal(r.changed, false);
  for (const k of ["dtm", "dtab", "dc", "dr", "dday"]) assert.ok(r.params.get(k), k);
  const p = normalizeBacktestingParams(new URLSearchParams("view=replay&v2=ofv2-1&v2s=12&v2c=s1-ny-poc&dtm=dtm-1&dr=ST1"));
  assert.equal(p.params.get("dtm"), "dtm-1"); assert.equal(p.params.get("dr"), "ST1");
});
