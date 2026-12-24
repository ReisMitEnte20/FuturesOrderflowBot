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
};
export function studyTitle(id: string): string { return STUDY_META[id]?.title ?? id; }
export function studyWhat(id: string): string { return STUDY_META[id]?.what ?? ""; }

/** Variante ohne Studienpräfix („STUDY2/G05/OVR“ → „G05/OVR“). */
export function variantName(strategy: string): string { const i = strategy.indexOf("/"); return i > 0 ? strategy.slice(i + 1) : strategy; }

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
