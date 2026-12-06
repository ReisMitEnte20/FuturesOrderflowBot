// Smart POI im Dashboard (node --test): Zurückspulen entfernt alles später Bekannte, Zonenzustand nur aus Ereignissen bis zur Uhr,
// nahe Zonen/Zone unter Klick, Direktlinks überleben die URL-Normalisierung, Urteil aus gespeicherten Zahlen. Synthetische Werte – keine Marktdaten.
import { test } from "node:test";
import assert from "node:assert/strict";
import { normalizeBacktestingParams } from "../src/lib/backtestingNav.ts";
import { knownAt, nearZones, parseKey, verdictOf, zoneAt, zoneUnder } from "../src/lib/smartPoiApi.ts";

const zone = {
  id: "Z1", createdBar: 2, createdAt: "", low: 100, high: 101, status: "Invalidiert", invalidReason: "zweiter Durchbruch", invalidBar: 9,
  members: [{ type: "swing-low", family: "structure", label: "Swing-Tief 100", low: 99.75, high: 100.25, knownBar: 2, knownAt: "", ageDays: 0 },
    { type: "hvn", family: "dev-profile", label: "HVN 08:00", low: 100, high: 101, knownBar: 5, knownAt: "", ageDays: 0 }],
  events: [
    { bar: 2, kind: "Neu", status: "Neu", text: "", low: 99.75, high: 100.25, strength: null, touch: null },
    { bar: 3, kind: "Status", status: "Ungetestet", text: "", low: 99.75, high: 100.25, strength: null, touch: null },
    { bar: 5, kind: "Mitglied", status: "Ungetestet", text: "", low: 99.75, high: 101, strength: null, touch: null },
    { bar: 6, kind: "Berührung", status: "Ungetestet", text: "", low: 99.75, high: 101, strength: null, touch: 1 },
    { bar: 6, kind: "Status", status: "Berührt", text: "", low: 99.75, high: 101, strength: null, touch: null },
    { bar: 7, kind: "Reaktion", status: "Reaktion", text: "", low: 99.75, high: 101, strength: 1.4, touch: null },
    { bar: 7, kind: "Status", status: "Reaktion", text: "", low: 99.75, high: 101, strength: null, touch: null },
    { bar: 9, kind: "Status", status: "Invalidiert", text: "", low: 99.75, high: 101, strength: null, touch: null },
  ],
};

test("Zonenzustand nur aus Ereignissen bis zur Uhr – Zurückspulen entfernt Späteres", () => {
  assert.equal(zoneAt(zone, 1), null, "vor Entstehung unbekannt");
  const z4 = zoneAt(zone, 4);
  assert.deepEqual([z4.low, z4.high, z4.status, z4.touches, z4.members.length], [99.75, 100.25, "Ungetestet", 0, 1]);
  const z7 = zoneAt(zone, 7);
  assert.deepEqual([z7.high, z7.status, z7.touches, z7.reactions.length, z7.invalid], [101, "Reaktion", 1, 1, false]);
  const z9 = zoneAt(zone, 9);
  assert.equal(z9.invalid, true);
  assert.equal(z9.invalidReason, "zweiter Durchbruch");
  // zurück auf 4: Reaktion, Berührung, HVN-Mitglied und Invalidierung sind wieder unbekannt
  assert.deepEqual(zoneAt(zone, 4), z4);
});

test("knownAt filtert Swings ab Bestätigung, HA/Divergenzen/Kandidaten ab ihrer Kerze", () => {
  const s = {
    zones: [zone], swings: [{ bar: 3, high: false, price: 99, confirmBar: 5 }], ha: [{ bar: 6, side: "Sell", price: 100, volume: 300, threshold: 90 }],
    divergences: [{ bar: 8, kind: "delta", side: "Long" }], candidates: [{ bar: 7, key: "A|London|2026-03-03|7" }],
  };
  const k4 = knownAt(s, 4);
  assert.deepEqual([k4.zones.length, k4.swings.length, k4.ha.length, k4.divergences.length, k4.candidates.length], [1, 0, 0, 0, 0]);
  const k8 = knownAt(s, 8);
  assert.deepEqual([k8.swings.length, k8.ha.length, k8.divergences.length, k8.candidates.length], [1, 1, 1, 1]);
});

test("nahe Zonen nach Abstand, invalidierte ausgeblendet; Klick wählt die schmalste Zone unter dem Preis", () => {
  const mk = (id, low, high, invalid = false, createdBar = 0) => ({ id, low, high, invalid, createdBar, members: [], events: [], reactions: [], status: "", touches: 0, invalidReason: null });
  const zs = [mk("a", 90, 91), mk("b", 99, 102), mk("c", 100, 100.5), mk("d", 100.2, 100.4, true), mk("e", 120, 121)];
  assert.deepEqual(nearZones(zs, 100.25, 3).map((z) => z.id), ["b", "c", "a"]);
  assert.equal(zoneUnder(zs.filter((z) => !z.invalid), 5, 100.3).id, "c");
  assert.equal(zoneUnder(zs, 5, 110), null);
});

test("Smart-POI-Direktlinks bleiben in Ergebnisse und Replay erhalten; Key-Parser", () => {
  const r = normalizeBacktestingParams(new URLSearchParams("view=results&spoi=smartpoi-1&sptab=journal&sps=B&spv=komplett&spx=C&spacc=NewYork&spk=rejected"));
  assert.equal(r.view, "results");
  for (const [k, v] of [["spoi", "smartpoi-1"], ["sptab", "journal"], ["sps", "B"], ["spv", "komplett"], ["spx", "C"], ["spacc", "NewYork"], ["spk", "rejected"]]) assert.equal(r.params.get(k), v);
  const p = normalizeBacktestingParams(new URLSearchParams("view=replay&spoi=smartpoi-1&sps=A&spv=basis&spx=A&spc=A%7CLondon%7C2026-03-03%7C57"));
  assert.equal(p.view, "replay");
  assert.equal(p.params.get("spc"), "A|London|2026-03-03|57");
  assert.deepEqual(parseKey("A|London|2026-03-03|57"), { strategy: "A", session: "London", day: "2026-03-03", bar: 57 });
  assert.equal(parseKey("X|Tokyo|2026-03-03|1"), null);
});

test("Urteil: Verlust, wenige Trades und Mehrfachtest fallen mit Gründen durch", () => {
  const m = (net, trades, pf) => ({ trades, net, profitFactor: pf });
  const cell = (key, net, trades, pf, wb5, s2) => ({ key, accounts: [{ key: "Beide", metrics: m(net, trades, pf) }], withoutBestDays: { 5: wb5 }, costStress: [{ slippageTicks: 2, net: s2 }] });
  const run = { monteCarlo: {}, multipleTesting: { candidate: "B-komplett-C", holm: 1 } };
  const best = verdictOf(run, cell("B-komplett-C", 490, 103, 1.42, -253, 419));
  assert.equal(best.ok, false);
  assert.ok(best.reasons.includes("ohne die 5 besten Tage negativ"));
  assert.ok(best.reasons.includes("nach Mehrfachtest nicht signifikant"));
  const bad = verdictOf(run, cell("A-basis-A", -21000, 10887, 0.83, -23000, -30000));
  assert.ok(bad.reasons.includes("Netto nach Kosten ≤ 0"));
  const ok = verdictOf({ monteCarlo: {}, multipleTesting: { candidate: "x", holm: 0.01 } }, cell("x", 5000, 300, 1.5, 2000, 3000));
  assert.deepEqual(ok, { ok: true, reasons: [] });
});
