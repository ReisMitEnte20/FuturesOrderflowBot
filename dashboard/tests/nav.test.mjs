// Navigation: zehn Punkte in drei Gruppen, keine Doppelungen; jede alte Route landet an einem gültigen Ort (gültiger Hub-Reiter),
// Query-Parameter alter Lesezeichen bleiben erhalten.
import { test } from "node:test";
import assert from "node:assert/strict";
import { NAV_MODEL, activeNav, navMatches, HUB_TABS, activeHubTab, hubHref, LEGACY_REDIRECTS, PAGE_ROUTES, redirectTarget, isRithmicPage } from "../src/lib/navModel.ts";

const q = (s = "") => new URLSearchParams(s);
const items = NAV_MODEL.flatMap((g) => g.items);

test("zehn Menüpunkte in drei Gruppen, Labels und Ziele eindeutig", () => {
  assert.equal(NAV_MODEL.length, 3);
  assert.equal(items.length, 10);
  assert.equal(new Set(items.map((i) => i.label)).size, items.length);
  assert.equal(new Set(items.map((i) => i.to)).size, items.length);
  for (const i of items) assert.ok(i.hint.length > 10, i.label);
});

test("jede Route aktiviert genau einen Menüpunkt", () => {
  const cases = [["/", "", "cockpit"], ["/live", "", "cockpit"], ["/strategies/b-r0", "", "strategies"], ["/journal", "", "results"],
    ["/backtesting", "", "backtesting"], ["/backtesting", "view=results", "backtesting"], ["/backtesting", "view=replay", "replay"],
    ["/research", "", "backtesting"], ["/forschung", "", "forschung"], ["/nexus", "view=blind", "nexus"], ["/pulse", "", "archive"], ["/marktdaten", "tab=aufzeichnung", "data"],
    ["/settings", "", "system"], ["/system", "sec=atas", "system"]];
  for (const [p, s, key] of cases) {
    const hits = items.filter((i) => navMatches(i, p, q(s)));
    assert.equal(hits.length, 1, `${p}?${s}: ${hits.map((h) => h.key)}`);
    assert.equal(activeNav(p, q(s)).key, key, p);
  }
  assert.equal(activeNav("/gibtsnicht", q()), null);
});

test("Weiterleitungen: Ziel ist eine echte Seite, gesetzter Reiter existiert im Ziel-Hub, keine Kette", () => {
  const sources = new Set(LEGACY_REDIRECTS.map((r) => r.path));
  for (const r of LEGACY_REDIRECTS) {
    assert.ok(PAGE_ROUTES.includes(r.to), r.path);
    assert.ok(!sources.has(r.to), `Kette: ${r.path} → ${r.to}`);
    assert.ok(!PAGE_ROUTES.includes(r.path), `${r.path} ist zugleich Seite`);
    if (r.set?.sec) assert.ok(HUB_TABS[r.to]?.includes(r.set.sec), `${r.path}: Reiter ${r.set.sec} fehlt in ${r.to}`);
  }
  // Alles, was früher im Menü stand, ist weiterhin erreichbar
  for (const old of ["/live", "/positions", "/journal", "/risk", "/health", "/demo", "/marktdaten", "/settings", "/pulse", "/market", "/signals", "/pipeline", "/desk"])
    assert.ok(sources.has(old), old);
});

test("Weiterleitung behält Query (Marktdaten ?tab/?day) und setzt den Reiter", () => {
  assert.equal(redirectTarget("/datacenter", "?tab=aufzeichnung&day=2026-12-03", { sec: "recorder" }), "/datacenter?tab=aufzeichnung&day=2026-12-03&sec=recorder");
  assert.equal(redirectTarget("/", "", {}), "/");
  assert.equal(redirectTarget("/system", "?sec=alt", { sec: "atas" }), "/system?sec=atas");
  assert.equal(redirectTarget("/backtesting?view=backtest", "?x=1"), "/backtesting?x=1&view=backtest");
});

test("Hub-Reiter: unbekannt → erster; erster Reiter ohne Parameter", () => {
  const ids = HUB_TABS["/datacenter"];
  assert.equal(activeHubTab(ids, null), "tickdb");
  assert.equal(activeHubTab(ids, "rithmic"), "rithmic");
  assert.equal(activeHubTab(ids, "../x"), "tickdb");
  assert.equal(hubHref("/datacenter", ids, "tickdb"), "/datacenter");
  assert.equal(hubHref("/datacenter", ids, "recorder"), "/datacenter?sec=recorder");
  for (const [path, tabs] of Object.entries(HUB_TABS)) {
    assert.ok(PAGE_ROUTES.includes(path), path);
    assert.equal(new Set(tabs).size, tabs.length, path);
  }
});

test("Rithmic-Login nur auf den Reitern Rithmic-Kerzen und Einstellungen", () => {
  assert.equal(isRithmicPage("/datacenter", "rithmic"), true);
  assert.equal(isRithmicPage("/system", "settings"), true);
  assert.equal(isRithmicPage("/datacenter", null), false);
  assert.equal(isRithmicPage("/", null), false);
});
