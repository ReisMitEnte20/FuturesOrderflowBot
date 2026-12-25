// Navigation im Bereich „Backtesting“: genau drei Hauptansichten (Backtest | Ergebnisse | Replay) plus die Expertenansicht
// (Holdout/klassische Läufe), die als Teil von „Ergebnisse“ geführt wird. Alte Direktlinks werden auf einen nachvollziehbaren
// Ort umgeschrieben (reine Funktion, ohne React – mit node --test prüfbar).
//
// URLs:
//   ?view=backtest[&data=sessions|mtf]
//   ?view=results[&run=<id>|&srun=<id>|&mrun=<id>|&compare=<id,id>][&trade=<n>]
//   ?view=replay[&day=YYYY-MM-DD][&sess=london|newyork|both][&chart=1m|5m|range][&srun=<id>|&run=<id>|&mrun=<id>][&trade=<n>]
//   ?view=results&v2=<id>[&v2tab=…][&v2c=<config>][&v2acc=…][&v2k=…]   (Smart Orderflow V2)
//   ?view=replay&v2=<id>&v2s=<signal>[&v2c=<config>][&dtm=<id>&dr=<regel>]   (Replay mit Tagesmanagement-Panel)
//   ?view=results&dtm=<id>[&dtab=…][&dc=<config>][&dr=<regel>][&dday=YYYY-MM-DD]   (Tagesmanagement)
//   ?view=results&lf=<id>[&lftab=…][&lfv=A|B][&lfz=<MNQ>][&lfp=<Tick>][&lfm=offen|realisiert][&lfd=YYYY-MM-DD]   (LucidFlex 50K)
//   ?view=results&lt=<id>[&lttab=…][&lts=<Szenario>][&ltm=OpenSure|OpenMax|Realized][&ltd=YYYY-MM-DD][&ltp=P0..P3][&lte=<Schritt>][&ltx=single|rebuy]   (LucidFlex Intelligent Trader)
//   ?view=results&x30=<id>[&x30s=2|3]   (X30 – Variantenstudie Tagesstopp/Ausstieg/Größe)
//   ?view=results&lim=<id>[&lims=2]     (LIM – V1 Limit- gegen Market-Einstieg)
//   ?view=results&h14=<id>[&h14s=2|3][&h14r=Tag|Session][&h14st=Kerze]   (H14 – neues Marktverhalten, Lucid 50K 14 Tage)
//   ?view=results&e60=<id>[&mny=<id>][&mnyp=funded][&mnyh=30|90|120][&mnym=A-R0][&mnys=2][&mnyv=stress][&mnyf=fest][&mnyx=Preis][&mnyb=1][&mnyc=Tag:Feld][&mnya=Start][&fws=Tag|Session][&fwp=1 Übung][&fwc=Kategorie]   (Eval60 + Vorwärtstest + Geld-Prognose)
//   ?view=results&e30=<id>[&e30p=Pro][&e30s=2][&e30m=A-R0|A-R1|A-R2|B-R1|B-R2]   (Eval30 – Lucid 50K, 30 Kalendertage)
//   ?view=results&l21=<id>[&l21tab=…][&l21h=3|7|14|21|30][&l21q=1|3][&l21p=<Tick>][&l21m=M2|M3|M4][&l21d=Start][&l21t=Tag][&l21r=Tag|Session][&l21s=Kerze][&l21x=p]   (LucidFlex 21 Tage)
//   ?view=results&lv3=<id>[&lv3tab=…][&lv3c=A|B|C][&lv3v=D0..D5|ALT][&lv3q=1|3][&lv3p=<Tick>][&lv3w=21|30][&lv3d=Start][&lv3t=Tag][&lv3r=Tag|Session][&lv3s=Kerze][&lv3x=p]   (LucidFlex V3)
//   ?view=results&pp1=<id>[&pp1tab=uebersicht|journal|replay][&pp1f=haupt|verworfen|basis|aehnlich][&pp1c=<Kandidat>][&pp1d=Tag|Session][&pp1rv=1 Meine Entscheidung][&pp1pr=1 blinde Sichtprobe]   (POI-Pullback V1, Minutenpfad)
//   ?view=results&cs1=<id>[&cs1tab=…][&cs1v=H2|H3][&cs1x=E1..E5][&cs1q=<MNQ>][&cs1h=<Tag>][&cs1d=Start][&cs1t=Tag][&cs1r=Tag|Session][&cs1s=Minute][&cs1g=r|s|e<Id>][&cs1k=Filter][&cs1m=<Minute>][&cs1n=Session][&cs1c=Kombination]   (Confluence Scalper V1)
//   ?view=results&gen=<STUDIE__VARIANTE>[&gcmp=<STUDIE__VARIANTE>]   (GENESIS-Forschungsvariante aus dem Ledger)
//   ?view=replay&gen=<STUDIE__VARIANTE>[&gday=YYYY-MM-DD][&gt=<Trade-Nr.>]
//   ?view=replay&gtr=<STUDIE>[&gtid=<YYYY-MM-DD_Regel>]   (GENESIS-Trade-Replay: exportierte Einzeltrades, Tick für Tick)
//   ?view=research[&run=<id>]

export type MainView = "backtest" | "results" | "replay";
export type View = MainView | "research";
export const MAIN_VIEWS: { key: MainView; label: string }[] = [
  { key: "backtest", label: "Backtest" },
  { key: "results", label: "Ergebnisse" },
  { key: "replay", label: "Replay" },
];
export type SessionChoice = "london" | "newyork" | "both";

/** Hauptansicht, die in der Leiste aktiv markiert wird. */
export const mainOf = (v: View): MainView => (v === "research" ? "results" : v);

const KEEP: Record<View, string[]> = {
  backtest: ["data", "ms"],
  results: ["run", "srun", "mrun", "search", "compare", "trade", "cmp", "cand", "ofv", "var", "osess", "grp", "cid",
    "poi", "pvar", "pplan", "pmode", "psess", "psetup", "ppoi", "rid", "ids", "idsl", "nypoc", "ntab", "scalp", "stab", "svar", "splan", "sacc",
    "spoi", "sptab", "sps", "spv", "spx", "spacc", "spk", "spc",
    "v2", "v2tab", "v2c", "v2acc", "v2k", "v2s", "dtm", "dtab", "dc", "dr", "dday", "lf", "lftab", "lfv", "lfz", "lfp", "lfm", "lfd",
    "lt", "lttab", "lts", "ltm", "ltd", "ltp", "lte", "ltx", "l21", "l21tab", "l21h", "l21q", "l21p", "l21m", "l21d", "l21t", "l21r", "l21s", "l21x",
    "lv3", "lv3tab", "lv3c", "lv3v", "lv3q", "lv3p", "lv3w", "lv3d", "lv3t", "lv3r", "lv3s", "lv3x",
    "cs1", "cs1tab", "cs1v", "cs1x", "cs1q", "cs1h", "cs1d", "cs1t", "cs1r", "cs1s", "cs1g", "cs1k", "cs1m", "cs1n", "cs1c", "pp1", "pp1tab", "pp1f", "pp1c", "pp1d", "pp1rv", "pp1pr",
    "e30", "e30p", "e30s", "e30m", "h14", "h14s", "h14r", "h14st", "x30", "x30s", "lim", "lims", "e60", "e60m", "e60s", "e60h", "e60v", "e60p", "e60a",
    "mny", "mnyp", "mnyh", "mnym", "mnys", "mnyv", "mnyf", "mnyx", "mnyb", "mnyc", "mnya", "fws", "fwp", "fwc", "gen", "gcmp"],
  replay: ["day", "sess", "chart", "speed", "srun", "run", "mrun", "trade", "parity", "pt", "startc", "scat", "sct", "setup", "sid", "sat", "back", "rv", "ofv", "var", "cid", "osess", "grp", "tv",
    "poi", "rid", "plan", "pvar", "pplan", "pmode", "psess", "psetup", "ppoi", "ids", "idsl", "nypoc", "ntab", "scalp", "stab", "svar", "splan", "sacc",
    "spoi", "sptab", "sps", "spv", "spx", "spacc", "spk", "spc",
    "v2", "v2tab", "v2c", "v2acc", "v2k", "v2s", "dtm", "dtab", "dc", "dr", "dday", "lf", "lftab", "lfv", "lfz", "lfp", "lfm", "lfd",
    "lt", "lttab", "lts", "ltm", "ltd", "ltp", "lte", "ltx", "l21", "l21tab", "l21h", "l21q", "l21p", "l21m", "l21d", "l21t", "l21r", "l21s", "l21x",
    "lv3", "lv3tab", "lv3c", "lv3v", "lv3q", "lv3p", "lv3w", "lv3d", "lv3t", "lv3r", "lv3s", "lv3x",
    "cs1", "cs1tab", "cs1v", "cs1x", "cs1q", "cs1h", "cs1d", "cs1t", "cs1r", "cs1s", "cs1g", "cs1k", "cs1m", "cs1n", "cs1c", "pp1", "pp1tab", "pp1f", "pp1c", "pp1d", "pp1rv", "pp1pr", "gen", "gday", "gt", "gtr", "gtid"],
  research: ["run"],
};

/**
 * Schreibt alte Parameter (view=test|sessions|history|compare|chart|orderflow, mode=…) auf die neue Struktur um.
 * changed=false, wenn die URL bereits passt (dann wird nichts ersetzt).
 */
export function normalizeBacktestingParams(input: URLSearchParams, defaultView: View = "backtest"): { params: URLSearchParams; view: View; changed: boolean } {
  const p = new URLSearchParams(input);
  const raw = p.get("view");
  const run = p.get("run"), srun = p.get("srun"), trade = p.get("trade"), day = p.get("day");
  let view: View;
  const out = new URLSearchParams();
  const set = (k: string, v: string | null | undefined) => { if (v != null && v !== "") out.set(k, v); };

  switch (raw) {
    case "backtest": case "results": case "replay": case "research":
      view = raw;
      for (const k of KEEP[view]) set(k, p.get(k));
      break;
    case "test":
      view = run ? "results" : "backtest";
      set("run", run);
      break;
    case "sessions":
      view = srun ? "results" : "backtest";
      if (srun) set("srun", srun); else set("data", "sessions");
      break;
    case "history":
      view = "results";
      break;
    case "mtf": {
      // Direktlinks des Multi-Timeframe-Laufs (PR #24): ?view=mtf[&mrun=<id>][&mtrade=<n>]
      const mrun = p.get("mrun"), mtrade = p.get("mtrade");
      if (mrun && mtrade != null) { view = "replay"; set("mrun", mrun); set("trade", mtrade); }
      else if (mrun) { view = "results"; set("mrun", mrun); }
      else { view = "backtest"; set("data", "mtf"); }
      break;
    }
    case "compare":
      view = "results";
      set("compare", p.get("ids") ?? p.get("compare"));
      break;
    case "chart": case "orderflow": {
      const mode = raw === "orderflow" ? "files" : p.get("mode") ?? (run ? "run" : srun ? "sessions" : "run");
      if (mode === "quick") { view = "backtest"; break; }
      view = "replay";
      if (mode === "run") { set("run", run); set("trade", run ? trade : null); }
      else if (mode === "sessions") { set("srun", srun); set("day", day); set("trade", srun ? trade : null); set("sess", "both"); }
      else if (mode === "day") set("day", day);
      break;
    }
    case null:
      view = run ? "results" : defaultView;
      if (run) set("run", run);
      else for (const k of KEEP[view]) set(k, p.get(k));
      break;
    default:
      view = defaultView;
  }
  out.set("view", view);
  // Reihenfolge: view zuerst (lesbare Links).
  const ordered = new URLSearchParams([["view", view], ...[...out.entries()].filter(([k]) => k !== "view")]);
  const canon = (q: URLSearchParams) => [...q.entries()].map(([k, v]) => `${k}=${v}`).sort().join("&");
  const changed = canon(ordered) !== canon(input);
  return { params: ordered, view, changed };
}

/** Zurück-Ziel aus einem Trade-Replay: derselbe Bericht, dieselbe Journalzeile. */
export function reportLink(kind: "run" | "srun" | "mrun", id: string, trade: number | null): string {
  const q = new URLSearchParams({ view: "results", [kind]: id });
  if (trade != null) q.set("trade", String(trade));
  return `/backtesting?${q}`;
}

/** Trade eines gespeicherten Laufs im Replay öffnen. */
export function replayLink(kind: "run" | "srun" | "mrun", id: string, opts: { trade?: number | null; day?: string | null } = {}): string {
  const q = new URLSearchParams({ view: "replay", [kind]: id });
  if (opts.day) q.set("day", opts.day);
  if (kind === "srun") q.set("sess", "both");
  if (opts.trade != null) q.set("trade", String(opts.trade));
  return `/backtesting?${q}`;
}

/** Datum lesbar: „17.11.2026“ (ISO-Tag bleibt die Quelle). */
export const deDay = (iso: string | null | undefined) => (iso && /^\d{4}-\d{2}-\d{2}/.test(iso) ? `${iso.slice(8, 10)}.${iso.slice(5, 7)}.${iso.slice(0, 4)}` : "–");

/** Zeitraum lesbar: ein Tag „17.11.2026“, sonst „17.11.–18.11.2026“ bzw. mit Jahr links, wenn verschieden. */
export function dePeriod(from: string | null | undefined, to: string | null | undefined): string {
  if (!from && !to) return "–";
  if (!from || !to) return deDay(from ?? to);
  const a = from.slice(0, 10), b = to.slice(0, 10);
  if (a === b) return deDay(a);
  return a.slice(0, 4) === b.slice(0, 4) ? `${deDay(a).slice(0, 6)}–${deDay(b)}` : `${deDay(a)}–${deDay(b)}`;
}
