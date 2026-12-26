// GENESIS-Forschungsstand: Typen, API und reine Hilfsfunktionen (ohne React, mit node --test prüfbar).
// Quelle: GET /api/research/genesis (nur lesen) – Experiment-Register, Datenabdeckung, Kostenhülle G01.
// Hier wird nichts berechnet, was nicht im Register steht: keine erfundenen Kennzahlen, keine Hochrechnung.
import { apiUrl } from "./apiBase.ts";

export interface GenExperiment {
  utc: string; study: string; strategy: string; configId: string | null; from: string | null; to: string | null; block: string | null;
  trades: number | null; net: number | null; pf: number | null; pHolm: number | null; passed: boolean | null;
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  result: any;
}
export interface GenStudy {
  study: string; variants: number; passed: number; trades: number; bestNet: number | null; bestStrategy: string | null; lastUtc: string | null;
  /** configId der besten DEV-Zeile (ab Studie 34 der eigentliche Variantenname). */
  bestConfig?: string | null;
  experiments: GenExperiment[]; protocol: string | null; resultDoc: string | null;
}
export interface GenYear { year: string; complete: number; partial: number; closed: number; other: number; trades: number }
export interface GenCoverage { configured: boolean; root: string | null; days: number; completeDays: number; trades: number; bytes: number; years: GenYear[] }
export interface GenHorizon { segment: string; horizon: string; seconds: number; mean: number; median: number; q75: number | null; q90: number | null; blocked: boolean; n: number }
export interface GenCost { costRoundTurnTicks: number; blockFactor: number; horizons: GenHorizon[]; source: string }
export interface GenView {
  registerEntries: number; survivors: number; studies: GenStudy[]; coverage: GenCoverage; cost: GenCost | null;
  blocks: { dev: string; val: string; final: string; cmp: string; fwd: string }; note: string | null;
}

export async function fetchGenesis(signal?: AbortSignal): Promise<GenView> {
  const r = await fetch(apiUrl("/api/research/genesis"), { signal });
  if (!r.ok) throw new Error(`Forschung: HTTP ${r.status}`);
  return r.json();
}

/** Lesbarer Name je Studie (Register-Präfix). Unbekannte Präfixe bleiben wie sie sind. */
export const STUDY_META: Record<string, { title: string; what: string }> = {
  PULSE: { title: "PULSE v1 · P1", what: "Fünf Orderflow-Module (RETEST, ABSORB, IMPULSE, SWEEP, FLOW) auf Einzeltrades" },
  ORACLE: { title: "ORACLE", what: "Unabhängige Gegenprüfung: Nutzen der Flip-Signale gegenüber Kontrolle" },
  STUDY2: { title: "Studie 2", what: "G01 Kostenhülle · G05 Extrem-Minuten-Umkehr nach Orderfluss · G08 Tages-Imbalance" },
  STUDY3: { title: "Studie 3", what: "G11 Volatilitäts-Regime und G20 Residual-Orderflow (vorregistriert)" },
  STUDY4: { title: "Studie 4", what: "G06 S/R-Gedächtnis mit Limit-Einstieg (konservativer Trade-through-Fill)" },
  STUDY5: { title: "Studie 5", what: "Vola-Überraschung (H4-N03) und Orderfluss erste Stunde / über Nacht bis Schluss" },
  STUDY6: { title: "Studie 6", what: "Sammeltest auf 1-Minuten-Cache, vorregistrierte Mechanismen" },
  STUDY7: { title: "Studie 7", what: "Trend-/Fortsetzungsfamilie RTH mit Beta-, Symmetrie- und Timing-Kontrolle" },
  STUDY8: { title: "Studie 8", what: "Nicht-RTH-Sitzungen (Tokio, London, Schlussfluss) mit Beta-Kontrolle" },
  STUDY9: { title: "Studie 9", what: "Markt-/Volumenprofil (80-%-Regel, Naked POC, Poor High/Low, VA-Beziehung, Balance)" },
  STUDY10: { title: "Studie 10", what: "Lernmodell (L2-Logit, 23 Merkmale) streng walk-forward, out-of-sample" },
  STUDY12: { title: "Studie 12", what: "Scalping 60 s–5 min tickgenau (Nachrichten, Sprünge, Stop-Läufe, Groß-Prints, Kaskaden)" },
  STUDY_C02X: { title: "C02X · 2019/2020", what: "Noise-Band unverändert auf reservierten Blöcken (einmalig) – nicht bestanden" },
  STUDY11: { title: "Studie 11", what: "Abdeckungs-Sweep: FOMC-Zyklus, Noise-Band (Tagesmomentum), Fehlausbruch in Trendrichtung" },
  STUDY14: { title: "Studie 14", what: "Orderflow-Scalping mit Einstellungs-Suche" },
  STUDY15: { title: "Studie 15", what: "Orderflow im Kontext: Zone × Absorption × Bubble, Zonen-Überlappung, Ausbruch/Retest" },
  STUDY16: { title: "Studie 16", what: "Kontext-Regelsuche an Zonen (Walk-Forward)" },
  STUDY17: { title: "Studie 17", what: "POI → Absorption → Aggression auf Range-Kerzen, im Kontext (Walk-Forward)" },
  STUDY18: { title: "Studie 18", what: "Limit-Einstieg am POI, Orderflow-Management auf Range-Kerzen (Walk-Forward)" },
  STUDY19: { title: "Studie 19", what: "POI-Durchbruch mit Fortsetzung, Orderflow-Kontext (Walk-Forward)" },
  STUDY20: { title: "Studie 20", what: "POI-Absorption mit frühem Einstieg im Kerzen-Delta, Zeit-Ausstieg und Tagestrend" },
  STUDY21: { title: "Studie 21", what: "NQ und ES zusammen: Divergenz-Rückkehr und SMT, Ausführung in MNQ" },
  STUDY22: { title: "Studie 22", what: "NY-Opening-Range-Breakout mit Volumenprofil, gefiltertem Orderflow und Tagestrend" },
  STUDY22B: { title: "Studie 22B", what: "ORB-Basis ohne Filter: Robustheit 2019, Stress 2020 (keine Auswahl)" },
  STUDY23: { title: "Studie 23", what: "ORB mit korrektem Retest, harten Rauschfiltern und strukturellem Trailing-Stop" },
  STUDY24: { title: "Studie 24", what: "Momentum der letzten halben Stunde (Retest von L4-M01 auf MNQ-Tickdaten)" },
  STUDY25: { title: "Studie 25", what: "Strenge Multi-Chart-Abfolge: Retest → Absorption in der Zone → Aggression" },
  STUDY26: { title: "Studie 26", what: "Alles im Kontext: Level-Konfluenz → Heavy Absorption → Delta- und Kerzen-Flip" },
  STUDY27: { title: "Studie 27", what: "Studie 26 nur mit dem Tagestrend" },
  STUDY28: { title: "Studie 28", what: "Studie-26-Regel ANY|TREND|0.4|POS|T60 außerhalb 2023/24 geprüft" },
  STUDY29: { title: "Studie 29", what: "K02 außerhalb 2021–2024 geprüft" },
  TRAIL1720: { title: "Trailing 17/20", what: "Trailing-Check auf den Einstiegen der Studien 17 und 20 (beschreibend, kein Gate)" },
  STUDY34: { title: "Studie 34", what: "Grünauer-Kernsetup: gescheitertes Hoch über dem Vortageshoch im ES, Handel im NQ" },
  STUDY35: { title: "Studie 35", what: "Intraday-Momentum „Noise Area“ auf NQ und ES (DEV bestanden, Prüfjahre 2019/2020 nicht)" },
  STUDY36: { title: "Studie 36", what: "Momentum der letzten halben Stunde auf NQ und ES" },
  STUDY37: { title: "Studie 37", what: "5-Minuten-Opening-Range-Breakout auf NQ und ES" },
  STUDY38: { title: "Studie 38", what: "Normierte Orderflow-Ereignisse auf NQ und ES (Bibliothek, Auswahl genau einer Hypothese)" },
  STUDY39: { title: "Studie 39", what: "Nachrichten-Schock 08:30 ET auf NQ und ES (Auswahl genau einer Hypothese)" },
  STUDY40: { title: "Studie 40", what: "Kontext-Modell: Orderflow- und POI-Ereignisse im Tageskontext (Walk-Forward)" },
  STUDY41: { title: "Studie 41", what: "NQ–ES-Spread: Intraday-Mean-Reversion mit beiden Beinen" },
};
export function studyTitle(id: string): string { return STUDY_META[id]?.title ?? id; }
export function studyWhat(id: string): string { return STUDY_META[id]?.what ?? ""; }

/** Variante ohne Studienpräfix („STUDY2/G05/OVR“ → „G05/OVR“). */
export function variantName(strategy: string): string { const i = strategy.indexOf("/"); return i > 0 ? strategy.slice(i + 1) : strategy; }
/** Anzeigename einer Registerzeile. Ab Studie 34 („S34-…“) teilen alle Varianten den Strategienamen – dort ist die configId
 *  die Variante („WF|300“, „DEV|z2.5“); Prüfjahre bekommen den Block dazu („… · Y2019“). */
export function variantLabel(e: Pick<GenExperiment, "strategy" | "configId" | "block">): string {
  if (/^S\d{1,4}-/.test(e.strategy) && e.configId) return e.block && e.block !== "DEV" ? `${e.configId} · ${e.block}` : e.configId;
  return variantName(e.strategy);
}

/** Varianten mit Handelsergebnis zuerst, absteigend nach Netto; ohne Netto (z. B. G01-Messung) ans Ende. */
export function sortExperiments(xs: GenExperiment[]): GenExperiment[] {
  return [...xs].sort((a, b) => (b.net ?? -Infinity) - (a.net ?? -Infinity) || a.strategy.localeCompare(b.strategy));
}

export type Verdict = "passed" | "failed" | "measure";
/** Ergebnis einer Registerzeile: bestanden / durchgefallen / reine Messung (kein Handels-Gate, z. B. G01). */
export function verdictOf(e: Pick<GenExperiment, "passed" | "trades" | "net">): Verdict {
  if (e.passed === true) return "passed";
  if (e.passed === false || e.trades != null || e.net != null) return "failed";
  return "measure";
}

/** Gesamturteil für die Kopfzeile – ehrlich, ohne Beschönigung. */
export function headline(v: Pick<GenView, "survivors" | "registerEntries">): { tone: "ok" | "warn"; text: string } {
  if (v.registerEntries === 0) return { tone: "warn", text: "Noch keine Experimente im Register." };
  if (v.survivors > 0) return { tone: "ok", text: `${v.survivors} Kandidat${v.survivors === 1 ? "" : "en"} hat das DEV-Gate bestanden – nächster Schritt: Validierung (einmalig).` };
  return { tone: "warn", text: "Noch keine Strategie hat das DEV-Gate bestanden. Negative Ergebnisse sind dokumentiert, nichts wurde nachoptimiert." };
}

/** Kostensperre in Ticks (Faktor × Round-Turn-Kosten). */
export function blockLine(c: Pick<GenCost, "costRoundTurnTicks" | "blockFactor">): number { return Math.round(c.costRoundTurnTicks * c.blockFactor * 100) / 100; }

/** Horizonte je Segment, sortiert nach Sekunden – Grundlage für die Kostenhüllen-Grafik. */
export function horizonSeries(c: GenCost): { horizons: string[]; segments: { name: string; points: (GenHorizon | null)[] }[] } {
  const hs = [...new Map(c.horizons.map((h) => [h.horizon, h.seconds])).entries()].sort((a, b) => a[1] - b[1]).map(([h]) => h);
  const segs = [...new Set(c.horizons.map((h) => h.segment))].sort((a, b) => (a === "RTH" ? -1 : b === "RTH" ? 1 : a.localeCompare(b)));
  return { horizons: hs, segments: segs.map((s) => ({ name: s, points: hs.map((h) => c.horizons.find((x) => x.segment === s && x.horizon === h) ?? null) })) };
}

/** Kürzester nicht gesperrter Horizont je Segment (Mindesthaltedauer für jede Strategie). */
export function minHold(c: GenCost): Record<string, string | null> {
  const out: Record<string, string | null> = {};
  for (const s of horizonSeries(c).segments) out[s.name] = s.points.find((p) => p && !p.blocked)?.horizon ?? null;
  return out;
}

export const SEGMENT_LABEL: Record<string, string> = { RTH: "RTH (09:30–16:00 ET)", NIGHT: "Nacht (Globex außerhalb RTH)" };

/** Anteil vollständiger Tage an allen Handelstagen eines Jahres (geschlossene Börsentage zählen nicht). */
export function yearShare(y: GenYear): number {
  const denom = y.complete + y.partial + y.other;
  return denom > 0 ? y.complete / denom : 0;
}
