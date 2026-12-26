// Navigationsmodell (ohne React, mit node --test prüfbar): zehn Menüpunkte in drei Gruppen, Hubs mit Reitern (?sec=…)
// und Weiterleitungen alter Routen. Sidebar.tsx, HubTabs.tsx, router.tsx und die Hub-Seiten lesen alles von hier.

export type NavKey = "cockpit" | "strategies" | "results" | "forschung" | "nexus" | "backtesting" | "replay" | "archive" | "data" | "system";

export interface NavItemModel {
  key: NavKey; to: string; label: string; hint: string;
  /** Pfade, die diesen Punkt aktiv machen (inkl. alter Routen, die hierher weiterleiten). */
  paths: string[];
  /** Nur für /backtesting: Replay ist ein eigener Punkt, alles andere gehört zu „Backtesting“. */
  view?: "replay" | "not-replay";
}

export const NAV_MODEL: { title: string; items: NavItemModel[] }[] = [
  {
    title: "Trading",
    items: [
      { key: "cockpit", to: "/", label: "Cockpit", hint: "Live-Chart, Inspector, Position und Entscheidungen der gewählten Strategie", paths: ["/", "/live"] },
      { key: "strategies", to: "/strategies", label: "Strategien", hint: "Alle Strategien mit Status und Detailseite", paths: ["/strategies", "/strategies/*"] },
      { key: "results", to: "/performance", label: "Ergebnisse", hint: "Performance, Journal, Positionen & Risiko, Forschungskandidaten", paths: ["/performance", "/journal", "/risk", "/positions"] },
    ],
  },
  {
    title: "Forschung",
    items: [
      { key: "forschung", to: "/forschung", label: "Forschung", hint: "GENESIS: Datenbasis, Studien, Kostenhülle, Register", paths: ["/forschung"] },
      { key: "nexus", to: "/nexus", label: "NEXUS Lab", hint: "MNQ + ES synchron und kausal, Entscheidungs-Feed, Blind Replay Mensch vs. Algorithmus", paths: ["/nexus"] },
      { key: "backtesting", to: "/backtesting", label: "Backtesting", hint: "Lauf starten, Ergebnisse vergleichen", paths: ["/backtesting", "/research", "/backtest"], view: "not-replay" },
      { key: "replay", to: "/backtesting?view=replay", label: "Replay", hint: "Trades Tick für Tick nachspielen", paths: ["/backtesting"], view: "replay" },
      { key: "archive", to: "/alpha", label: "Archiv", hint: "Project Alpha und PULSE-24-Labor (frühere Forschung)", paths: ["/alpha", "/pulse"] },
    ],
  },
  {
    title: "System",
    items: [
      { key: "data", to: "/datacenter", label: "Daten", hint: "Tickdatenbank, Live-Aufzeichnung, Rithmic-Kerzen", paths: ["/datacenter", "/marktdaten", "/market"] },
      { key: "system", to: "/system", label: "System", hint: "Zustand, ATAS & Demo-Bot, Einstellungen", paths: ["/system", "/health", "/demo", "/settings"] },
    ],
  },
];

export function navMatches(item: NavItemModel, path: string, q: URLSearchParams): boolean {
  const hit = item.paths.some((p) => (p.endsWith("/*") ? path.startsWith(p.slice(0, -1)) : path === p));
  if (!hit) return false;
  if (item.view && path === "/backtesting") return item.view === "replay" ? q.get("view") === "replay" : q.get("view") !== "replay";
  return true;
}

export function activeNav(path: string, q: URLSearchParams): NavItemModel | null {
  for (const g of NAV_MODEL) for (const i of g.items) if (navMatches(i, path, q)) return i;
  return null;
}

// ---------------------------------------------------------------- Hubs
export const HUB_PARAM = "sec";
export const HUB_TABS = {
  "/performance": ["performance", "journal", "risk", "research"],
  "/datacenter": ["tickdb", "recorder", "rithmic"],
  "/system": ["health", "atas", "settings"],
  "/alpha": ["alpha", "pulse24"],
} as const satisfies Record<string, readonly string[]>;

/** Reiter aus der URL; unbekannt/leer → erster Reiter. */
export function activeHubTab(ids: readonly string[], value: string | null): string {
  return value && ids.includes(value) ? value : ids[0];
}

/** Ziel-URL eines Reiters: nur `sec` (erster Reiter ganz ohne Parameter). */
export function hubHref(pathname: string, ids: readonly string[], id: string): string {
  return id === ids[0] ? pathname : `${pathname}?${HUB_PARAM}=${encodeURIComponent(id)}`;
}

// ---------------------------------------------------------------- Weiterleitungen
/** Alte Routen → neuer Ort (Query bleibt erhalten). */
export const LEGACY_REDIRECTS: { path: string; to: string; set?: Record<string, string> }[] = [
  { path: "/live", to: "/" },
  { path: "/journal", to: "/performance", set: { sec: "journal" } },
  { path: "/positions", to: "/performance", set: { sec: "risk" } },
  { path: "/risk", to: "/performance", set: { sec: "risk" } },
  { path: "/marktdaten", to: "/datacenter", set: { sec: "recorder" } },
  { path: "/market", to: "/datacenter", set: { sec: "rithmic" } },
  { path: "/health", to: "/system" },
  { path: "/demo", to: "/system", set: { sec: "atas" } },
  { path: "/settings", to: "/system", set: { sec: "settings" } },
  { path: "/pulse", to: "/alpha", set: { sec: "pulse24" } },
  // Entfernte Altseiten (Paper-Desk, Signals, Pipeline – Demo-Daten ohne Bezug zur heutigen Forschung): zum Cockpit.
  { path: "/desk", to: "/" },
  { path: "/signals", to: "/" },
  { path: "/pipeline", to: "/" },
];

/** Routen mit eigener Seite (router.tsx). */
export const PAGE_ROUTES = ["/", "/strategies", "/strategies/:id", "/performance", "/forschung", "/nexus", "/backtesting", "/research", "/alpha", "/datacenter", "/system"] as const;

export function redirectTarget(to: string, search: string, set: Record<string, string> = {}): string {
  const [path, own] = to.split("?");
  const p = new URLSearchParams(search);
  for (const [k, v] of new URLSearchParams(own ?? "")) p.set(k, v);
  for (const [k, v] of Object.entries(set)) p.set(k, v);
  const q = p.toString();
  return q ? `${path}?${q}` : path;
}

/** Reiter, auf denen die Rithmic-Kerzenquelle (Marktdaten-Login, keine Orders) bedient wird. */
export function isRithmicPage(pathname: string, sec: string | null): boolean {
  return (pathname === "/datacenter" && sec === "rithmic") || (pathname === "/system" && sec === "settings");
}
