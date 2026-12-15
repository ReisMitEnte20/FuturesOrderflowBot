// PROJECT ALPHA – Research Lab: reine Hilfsfunktionen (ohne React, mit node --test prüfbar).
// Zahlen/Daten deutsch (de-DE: 1.234,56 · 13.12.2026), Ansichten der Seite /alpha, Farben je Entität, Heatmap-Palette,
// Spec-Baukasten (nur Text zum Kopieren – keine Ausführung im Browser), Replay-Link je Trade.

// ---------------------------------------------------------------- Ansichten

export type AlphaView =
  | "overview" | "research" | "papers" | "strategies" | "optimizer" | "leaderboard"
  | "robustness" | "evaluation" | "funded" | "compare" | "trades" | "data" | "forward"
  | "command" | "p0p1" | "money" | "shadow" | "explorer" | "lab3" | "data3"
  | "a4command" | "a4board" | "a4money" | "a4papers" | "a4graveyard";

export const ALPHA_VIEWS: { key: AlphaView; label: string; hint: string }[] = [
  { key: "command", label: "Command Center", hint: "P0 | P1, Abstand, Zahlungen" },
  { key: "a4command", label: "ALPHA IV Übersicht", hint: "Forschungsstand, Zähler, Kandidaten" },
  { key: "a4board", label: "ALPHA IV Leaderboard", hint: "Status je Strategie" },
  { key: "a4money", label: "ALPHA IV Geld", hint: "Evaluation → Funded → Auszahlung" },
  { key: "a4papers", label: "ALPHA IV Paper Library", hint: "Literaturdatenbank" },
  { key: "a4graveyard", label: "Research Graveyard", hint: "verworfen und warum" },
  { key: "p0p1", label: "P0 gegen P1", hint: "Equity, Drawdown, Kalender" },
  { key: "money", label: "Geld (ALPHA3)", hint: "sieben Ebenen, ab Eval/Funded" },
  { key: "shadow", label: "Forward P0 | P1", hint: "virtuell, ab Freeze" },
  { key: "explorer", label: "P0/P1 Trades", hint: "jeder Trade, Replay" },
  { key: "lab3", label: "ALPHA III Prüfungen", hint: "Kreuzprüfung, Robustheit, ML" },
  { key: "data3", label: "Tickdaten", hint: "echt/generiert, Lücken" },
  { key: "overview", label: "Übersicht", hint: "Status, Reproduktion, Hinweise" },
  { key: "research", label: "Forschung", hint: "Studien, Registrierung, Urteil" },
  { key: "papers", label: "Paper Library", hint: "Literatur, Bewertungen, Mechanismen" },
  { key: "strategies", label: "Strategien", hint: "Inventar, Lücken, Baukasten" },
  { key: "optimizer", label: "Optimizer", hint: "Status, Start/Pause als Text" },
  { key: "leaderboard", label: "Leaderboard", hint: "Rangliste ≠ Empfehlung" },
  { key: "robustness", label: "Robustheit", hint: "ALPHA-002 / ALPHA-001" },
  { key: "evaluation", label: "Evaluation", hint: "ALPHA-003 Lucid-Größen" },
  { key: "funded", label: "Funded", hint: "ALPHA-006 Monte Carlo" },
  { key: "compare", label: "Vergleich & Auszahlungen", hint: "ALPHA2 P0–P5, Geldkette" },
  { key: "trades", label: "Trade Explorer", hint: "Trades eines Versuchs" },
  { key: "data", label: "Datenqualität", hint: "Sessions, Lücken, Quelle" },
  { key: "forward", label: "Vorwärtstest", hint: "getrennt von Forschung" },
];

export function normalizeAlphaView(raw: string | null | undefined): AlphaView {
  return (ALPHA_VIEWS.find((v) => v.key === raw)?.key ?? "command");
}

// ---------------------------------------------------------------- Zahlen / Daten (de-DE)

const nf = new Map<string, Intl.NumberFormat>();
function fmt(min: number, max: number): Intl.NumberFormat {
  const k = `${min}-${max}`;
  let f = nf.get(k);
  if (!f) { f = new Intl.NumberFormat("de-DE", { minimumFractionDigits: min, maximumFractionDigits: max }); nf.set(k, f); }
  return f;
}

/** Zahl deutsch: 1.234,56 (– bei null/NaN). */
export function num(v: number | null | undefined, digits = 0, minDigits = digits): string {
  if (v == null || !Number.isFinite(v)) return "–";
  return fmt(Math.min(minDigits, digits), digits).format(v);
}
/** USD-Betrag: „1.234,50 USD“; signed = Vorzeichen immer zeigen. */
export function usd(v: number | null | undefined, digits = 0, signed = false): string {
  if (v == null || !Number.isFinite(v)) return "–";
  const s = num(v, digits);
  return `${signed && v > 0 ? "+" : ""}${s} USD`;
}
/** Prozent mit Leerzeichen: „33,8 %“. ratio=true → v ist Anteil 0..1. */
export function pct(v: number | null | undefined, digits = 1, ratio = false): string {
  if (v == null || !Number.isFinite(v)) return "–";
  return `${num(ratio ? v * 100 : v, digits)} %`;
}
/** p-Wert: kleine Werte wissenschaftlich lesbar („< 0,001“). */
export function pval(v: number | null | undefined): string {
  if (v == null || !Number.isFinite(v)) return "–";
  if (v < 0.001) return "< 0,001";
  return num(v, 3, 3);
}
/** ISO-Tag → „13.12.2026“. */
export function deDate(iso: string | null | undefined): string {
  if (!iso || !/^\d{4}-\d{2}-\d{2}/.test(iso)) return "–";
  return `${iso.slice(8, 10)}.${iso.slice(5, 7)}.${iso.slice(0, 4)}`;
}
/** ISO-Zeitpunkt → „13.12.2026, 05:01 UTC“ (UTC, damit Forschungsberichte überall gleich lesen). */
export function deDateTimeUtc(iso: string | null | undefined): string {
  if (!iso) return "–";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return "–";
  const p = (n: number) => String(n).padStart(2, "0");
  return `${p(d.getUTCDate())}.${p(d.getUTCMonth() + 1)}.${d.getUTCFullYear()}, ${p(d.getUTCHours())}:${p(d.getUTCMinutes())} UTC`;
}
/** UTC-Uhrzeit „16:48“ aus ISO. */
export function utcTime(iso: string | null | undefined): string {
  if (!iso) return "–";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return "–";
  return `${String(d.getUTCHours()).padStart(2, "0")}:${String(d.getUTCMinutes()).padStart(2, "0")}`;
}
/** Sekunden → „vor 3 min“ / „vor 2 h“ / „vor 4 Tagen“. */
export function ago(seconds: number | null | undefined): string {
  if (seconds == null || !Number.isFinite(seconds)) return "–";
  if (seconds < 90) return `vor ${Math.max(0, Math.round(seconds))} s`;
  if (seconds < 5400) return `vor ${Math.round(seconds / 60)} min`;
  if (seconds < 172800) return `vor ${num(seconds / 3600, 0)} h`;
  return `vor ${num(seconds / 86400, 0)} Tagen`;
}

// ---------------------------------------------------------------- Namen

export const FAMILY_NAMES: Record<string, string> = { v1: "NY POC Reaction V1", oipp: "OIP-P", br0: "B/R0" };
export const familyName = (f: string) => FAMILY_NAMES[f] ?? f;
export const DIRECTION_NAMES: Record<string, string> = { both: "Long + Short", long: "nur Long", short: "nur Short" };
export const SESSION_NAMES: Record<string, string> = { both: "London + New York", London: "London", NewYork: "New York" };
export const LUCID_NAMES: Record<string, string> = { Flex: "LucidFlex 50K (DLL 1.200)", FlexNoDll: "LucidFlex 50K ohne DLL", Pro: "LucidPro 50K" };
export const STRATEGY_STATUS: Record<string, string> = {
  reference: "Referenz", rejected: "verworfen", open: "offen", blocked_by_data: "Daten fehlen", candidate: "Kandidat", no_trades: "keine Trades",
};
export const PAPER_STATUS: Record<string, string> = { journal: "Journal", working_paper: "Working Paper", preprint: "Preprint", book: "Buch", other: "Sonstiges" };
export const CATEGORY_NAMES: Record<string, string> = {
  A: "A – direkt reproduzierbar", B: "B – übertragbare Hypothese", C: "C – braucht andere Daten", D: "D – bei uns schon getestet", E: "E – kein Alpha-Lieferant / schwach",
};
/** Gruppen-Schlüssel der Berichte „v1|both“ → „NY POC Reaction V1 · Long + Short“. */
export function groupName(g: string): string {
  const [f, x] = g.split("|");
  const second = DIRECTION_NAMES[x] ?? LUCID_NAMES[x] ?? SESSION_NAMES[x] ?? x;
  return x ? `${familyName(f)} · ${second}` : familyName(f);
}

// ---------------------------------------------------------------- Farben (validiert: dark, Fläche #0a1a30, scripts/validate_palette.js)

/** Kategoriale Reihenfolge, fest (nie zyklisch): Cyan, Gold, Violett, Rosa. */
export const CAT = ["#1aa3dc", "#bf9028", "#8b7cf0", "#d9708a"] as const;
/** Farbe folgt der Entität, nicht dem Rang. */
export const FAMILY_COLOR: Record<string, string> = { v1: CAT[0], oipp: CAT[1], br0: CAT[2] };
export const PRODUCT_COLOR: Record<string, string> = { Flex: CAT[0], FlexNoDll: CAT[1], Pro: CAT[2] };
export const VIEW_COLOR: Record<string, string> = { alle: CAT[0], fair60: CAT[1], "nicht überlappend": CAT[2] };
export const familyColor = (f: string) => FAMILY_COLOR[f] ?? CAT[3];
/** Richtung (eigene Entität, eigene feste Zuordnung): beidseitig, Long, Short. */
export const DIRECTION_COLOR: Record<string, string> = { both: CAT[0], long: CAT[1], short: CAT[3] };
/** Slippage-Varianten: 1 Tick durchgezogen, 2 Ticks gestrichelt (gleiche Farbe = gleiche Entität). */
export const SLIP_DASH: Record<number, "solid" | "dashed" | "dotted"> = { 1: "solid", 2: "dashed", 3: "dotted" };
/** Produkt als Linienart (bei Farbe = Familie): Flex durchgezogen, ohne DLL gestrichelt, Pro gepunktet. */
export const PRODUCT_DASH: Record<string, "solid" | "dashed" | "dotted"> = { Flex: "solid", FlexNoDll: "dashed", Pro: "dotted" };

/** Divergierende Palette: Rot (negativ) ↔ neutrales Grau (0) ↔ Blau (positiv). */
export const DIVERGING = { neg: "#e0566a", mid: "#2c3646", pos: "#3a8ff0" } as const;

function hex(c: string): [number, number, number] {
  const h = c.replace("#", "");
  return [parseInt(h.slice(0, 2), 16), parseInt(h.slice(2, 4), 16), parseInt(h.slice(4, 6), 16)];
}
function mix(a: string, b: string, t: number): string {
  const x = hex(a), y = hex(b);
  return "#" + x.map((v, i) => Math.round(v + (y[i] - v) * t).toString(16).padStart(2, "0")).join("");
}
/** Farbe für Wert v bei symmetrischer Skala ±maxAbs (0 = neutral). */
export function divergingColor(v: number | null | undefined, maxAbs: number): string {
  if (v == null || !Number.isFinite(v) || !(maxAbs > 0)) return DIVERGING.mid;
  const t = Math.max(-1, Math.min(1, v / maxAbs));
  return t >= 0 ? mix(DIVERGING.mid, DIVERGING.pos, t) : mix(DIVERGING.mid, DIVERGING.neg, -t);
}

// ---------------------------------------------------------------- Links

/** Externer Link eines Papers: URL → DOI → arXiv → SSRN. */
export function paperLink(p: { url?: string | null; doi?: string | null; arxivId?: string | null; ssrnId?: string | null }): string | null {
  if (p.url && /^https?:\/\//.test(p.url)) return p.url;
  if (p.doi) return `https://doi.org/${p.doi}`;
  if (p.arxivId) return `https://arxiv.org/abs/${p.arxivId}`;
  if (p.ssrnId) return `https://papers.ssrn.com/sol3/papers.cfm?abstract_id=${p.ssrnId}`;
  return null;
}

/** Bestehendes Replay (Backtesting → Replay) für Tag + Session eines Trades. Der Alpha-Trade selbst wird dort nicht eingezeichnet. */
export function replayLinkFor(day: string, session: string): string {
  const sess = session === "London" ? "london" : session === "NewYork" || session === "New York" ? "newyork" : "both";
  const q = new URLSearchParams({ view: "replay", day, sess, chart: "1m", speed: "1" });
  return `/backtesting?${q}`;
}

// ---------------------------------------------------------------- Lucid-Zählungen

export const HORIZONS = ["7", "14", "21", "30", "45", "60", "90"] as const;
export const COUNT_VIEWS = ["alle", "fair60", "nicht überlappend"] as const;
export interface LucidCount { N: number; Passed: number; Lost: number; Blocked: number; Open: number; NoData: number }
/** Zeilen je Stichtag für eine Perspektive; fehlende Stichtage → null. */
export function countRows(counts: Record<string, Record<string, LucidCount>> | null | undefined, view: string) {
  const v = counts?.[view];
  return HORIZONS.map((h) => ({ h: Number(h), c: v?.[h] ?? null }));
}

// ---------------------------------------------------------------- Spec-Baukasten (nur Text)

export interface StopForm { kind: "structural" | "fixed" | "atr"; value: number }
export interface TargetForm { kind: "r" | "fixed" | "none"; value: number }
export interface SpecForm {
  strategy: string; sessions: string; direction: string;
  stop: StopForm; target: TargetForm;
  perDirection: boolean; stopLong: StopForm; stopShort: StopForm; targetLong: TargetForm; targetShort: TargetForm;
  breakEvenR: number | null; breakEvenOffsetTicks: number; timeLimitBars: number | null; maxTradesPerDay: number | null;
  contracts: number; sizing: "R0" | "R1"; riskBudget: number | null; slipTicks: number; lucid: string;
}

export const DEFAULT_FORM: SpecForm = {
  strategy: "br0", sessions: "both", direction: "both",
  stop: { kind: "structural", value: 0 }, target: { kind: "r", value: 2 },
  perDirection: false, stopLong: { kind: "structural", value: 0 }, stopShort: { kind: "structural", value: 0 },
  targetLong: { kind: "r", value: 2 }, targetShort: { kind: "r", value: 2 },
  breakEvenR: null, breakEvenOffsetTicks: 0, timeLimitBars: null, maxTradesPerDay: null,
  contracts: 1, sizing: "R0", riskBudget: null, slipTicks: 1, lucid: "",
};

const stopJson = (s: StopForm) => ({ Kind: s.kind, Value: s.kind === "structural" ? 0 : s.value });
const targetJson = (t: TargetForm) => ({ Kind: t.kind, Value: t.kind === "none" ? 0 : t.value });

/**
 * AlphaSpec (Schema alpha-spec-1) aus dem Formular: Pflichtfelder + nur die Werte, die von der Originalregel abweichen.
 * FeePerSide wird bewusst NICHT gesetzt (Kostenprofil kommt aus der Engine/config, keine hartkodierten Gebühren).
 */
export function buildSpec(f: SpecForm): Record<string, unknown> {
  const s: Record<string, unknown> = { Schema: "alpha-spec-1", Strategy: f.strategy, Instrument: "MNQ", Sessions: f.sessions, Direction: f.direction };
  s.Stop = stopJson(f.stop);
  s.Target = targetJson(f.target);
  if (f.perDirection) {
    s.StopLong = stopJson(f.stopLong); s.StopShort = stopJson(f.stopShort);
    s.TargetLong = targetJson(f.targetLong); s.TargetShort = targetJson(f.targetShort);
  }
  if (f.breakEvenR != null && f.breakEvenR > 0) { s.BreakEvenR = f.breakEvenR; if (f.breakEvenOffsetTicks) s.BreakEvenOffsetTicks = f.breakEvenOffsetTicks; }
  if (f.timeLimitBars != null && f.timeLimitBars > 0) s.TimeLimitBars = Math.round(f.timeLimitBars);
  if (f.maxTradesPerDay != null && f.maxTradesPerDay > 0) s.MaxTradesPerDay = Math.round(f.maxTradesPerDay);
  s.Contracts = Math.max(1, Math.round(f.contracts));
  if (f.sizing === "R1") { s.Sizing = "R1"; s.RiskBudget = f.riskBudget ?? 300; }
  s.SlipTicks = Math.max(0, Math.round(f.slipTicks));
  if (f.lucid) s.Lucid = f.lucid;
  return s;
}

/** Lesbares Etikett wie AlphaSpec.Label (vereinfachte Vorschau). */
export function specLabel(f: SpecForm): string {
  const stop = (x: StopForm) => (x.kind === "fixed" ? `fest ${num(x.value)} Ticks` : x.kind === "atr" ? `${num(x.value, 2, 0)}× ATR14` : "strukturell");
  const tgt = (x: TargetForm) => (x.kind === "fixed" ? `Ziel ${num(x.value)} Ticks` : x.kind === "none" ? "ohne Ziel" : `Ziel ${num(x.value, 2, 0)}R`);
  const p = [familyName(f.strategy)];
  if (f.sessions !== "both") p.push(f.sessions === "London" ? "nur London" : "nur New York");
  if (f.direction !== "both") p.push(f.direction === "long" ? "nur Long" : "nur Short");
  if (f.perDirection) { p.push(`Stop L ${stop(f.stopLong)} / S ${stop(f.stopShort)}`); p.push(`Ziel L ${tgt(f.targetLong)} / S ${tgt(f.targetShort)}`); }
  else { p.push(stop(f.stop)); p.push(tgt(f.target)); }
  if (f.breakEvenR) p.push(`BE ab ${num(f.breakEvenR, 2, 0)}R`);
  if (f.timeLimitBars) p.push(`max. ${f.timeLimitBars} min`);
  if (f.maxTradesPerDay) p.push(`max. ${f.maxTradesPerDay} Trades/Tag`);
  p.push(f.sizing === "R1" ? `R1 ${num(f.riskBudget ?? 300)} USD Risiko je Trade` : `${f.contracts} MNQ`);
  if (f.lucid) p.push(LUCID_NAMES[f.lucid] ?? f.lucid);
  return p.join(" · ");
}

/** Hinweise zur Plausibilität (keine Ausführung, nur Text). */
export function specWarnings(f: SpecForm): string[] {
  const w: string[] = [];
  if (f.direction !== "both" && f.perDirection) w.push("Richtungsfilter aktiv: Long-/Short-Werte der Gegenrichtung bleiben wirkungslos.");
  if (f.sizing === "R1" && !f.lucid) w.push("R1 (Risikobudget) wirkt nur in der Lucid-Kontosimulation – ohne Lucid-Produkt zählt die feste Kontraktzahl.");
  if (f.stop.kind === "fixed" && f.stop.value < 4) w.push("Sehr enger fester Stop (< 4 Ticks): Mehrdeutigkeit in der 1m-Kerze wird häufig (Stop vor Ziel).");
  if (f.contracts > 20) w.push("Mehr als 20 MNQ übersteigen das Lucid-Eval-Limit nach Skalierung meist – die Simulation begrenzt dann.");
  return w;
}

// ---------------------------------------------------------------- Leaderboard

export interface LeaderboardState {
  study: string; family: string; direction: string; sessions: string; contracts: string; slip: string; lucid: string; minTrades: string; q: string;
  sort: string; desc: boolean; page: number; pageSize: number;
}
export const DEFAULT_LEADERBOARD: LeaderboardState = {
  study: "", family: "", direction: "", sessions: "", contracts: "1", slip: "1", lucid: "", minTrades: "30", q: "", sort: "net", desc: true, page: 1, pageSize: 50,
};
/** Abfrageparameter für /api/alpha/experiments (leere Filter entfallen). */
export function leaderboardQuery(s: LeaderboardState): string {
  const p = new URLSearchParams();
  for (const k of ["study", "family", "direction", "sessions", "contracts", "slip", "lucid", "minTrades", "q", "sort"] as const) if (s[k]) p.set(k, String(s[k]));
  p.set("desc", String(s.desc));
  p.set("page", String(s.page));
  p.set("pageSize", String(s.pageSize));
  return p.toString();
}
export const BADGE_LABEL: Record<string, string> = { candidate: "Kandidat", reference: "Originalregel", trial: "Versuch" };
