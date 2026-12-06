// Aktive Ausgaben der MNQ-Charts laut Workspace Trading321.ws (gespeichert 27.11.2026 06:13) und „Hinzugefügt (10)“ im 4RXV-Dialog.
// Jede Ausgabe bleibt in der Liste – auch ohne Zugriff. Zugriffsart:
//   Original        = Kerzen-/Footprint-Daten der Chartinstanz (dokumentiert, GetCandle)
//   zweite Instanz  = gleich konfigurierter ATAS-Indikator in der Bridge, öffentliche Datenreihe (NICHT die Originalinstanz)
//   Nachbau         = selbst aus Kerzen/Footprint berechnet
//   nur visuell     = kein dokumentierter Zugriff gefunden; Vergleich nur am Bildschirm
import type { ChartAtTime, ChartInstanceValues } from "./marketdataApi";

export type ChartClass = "1m" | "5m" | "4RXV" | "?";
export type Access = "Original" | "zweite Instanz" | "Nachbau" | "nur visuell";
export interface ActiveOutput { chart: ChartClass; output: string; instance: string; access: Access; botValue: (c: ChartAtTime) => string | null; }

export function classifyChart(chartType: string | null, timeFrame: string | null): ChartClass {
  const ct = (chartType ?? "").toLowerCase(), tf = (timeFrame ?? "").toLowerCase();
  if (ct.includes("range")) return /(^|\D)4(\D|$)/.test(tf) ? "4RXV" : "?";
  if (/(^|\D)5(\D|$)/.test(tf)) return "5m";
  if (/(^|\D)1(\D|$)/.test(tf)) return "1m";
  return "?";
}

const fmt = (x: unknown): string => (typeof x === "number" ? x.toLocaleString("de-DE", { maximumFractionDigits: 4 }) : x == null ? "–" : String(x));
export function instance(c: ChartAtTime, id: string): ChartInstanceValues | undefined { return c.values?.instances?.find((x) => x.id === id); }
function named(c: ChartAtTime, id: string): Record<string, unknown> | null {
  const v = instance(c, id)?.v;
  return v && !Array.isArray(v) && typeof v === "object" ? (v as Record<string, unknown>) : null;
}
function field(c: ChartAtTime, id: string, key: string): string | null { const v = named(c, id); return v && key in v ? fmt(v[key]) : null; }
function candleClose(c: ChartAtTime, id: string, key: string): string | null {
  const v = named(c, id)?.[key];
  return Array.isArray(v) ? fmt(v[3]) : v == null ? null : fmt(v);
}
function profile(c: ChartAtTime, id: string, keys: string[]): string | null {
  const v = named(c, id);
  if (!v) return null;
  const p = v as Record<string, unknown>;
  return keys.map((k) => `${k.toUpperCase()} ${fmt(p[k])}`).join(" · ") + (p.start ? ` (ab ${String(p.start).slice(11, 16)} UTC)` : "");
}
function prevDay(c: ChartAtTime): string | null {
  const v = named(c, "Vortag");
  return v ? `O ${fmt(v.o)} · H ${fmt(v.h)} · L ${fmt(v.l)} · C ${fmt(v.c)}` : null;
}
function imbalances(c: ChartAtTime): string | null {
  const v = named(c, "ImbalanceRatio#2");
  if (!v) return null;
  const l = Object.values(v)[0];
  return Array.isArray(l) ? (l.length ? l.map((x: { lo: number; hi: number; side: string }) => `${fmt(x.lo)}–${fmt(x.hi)} ${x.side}`).join(", ") : "keine in dieser Kerze") : null;
}
function absorptionDots(c: ChartAtTime): string | null {
  const m = c.markers.filter((x) => x.instance === "Delta#2");
  if (!instance(c, "Delta#2")) return null;
  return m.length ? m.slice(0, 3).map((x) => `Kerze ${x.markerBar}${x.afterItsBar ? " (nachträglich)" : ""}: ${x.lastValue}`).join(" · ") : "kein Ereignis zum Vergleich";
}
const bar = (c: ChartAtTime) => c.bar;
const candleFields = (c: ChartAtTime) => (bar(c) ? `Δ ${fmt(bar(c)!.delta)} · maxΔ ${fmt(bar(c)!.maxDelta)} · minΔ ${fmt(bar(c)!.minDelta)} · Vol ${fmt(bar(c)!.volume)}` : null);
const ohlc = (c: ChartAtTime) => (bar(c) ? `O ${fmt(bar(c)!.open)} H ${fmt(bar(c)!.high)} L ${fmt(bar(c)!.low)} C ${fmt(bar(c)!.close)}` : null);
const footprint = (c: ChartAtTime) => (bar(c) && bar(c)!.footprint.length ? `${bar(c)!.footprint.length} Preisstufen Bid×Ask` : null);
const visual = () => null;

function common(chart: ChartClass): ActiveOutput[] {
  return [
    { chart, output: "Kerze OHLC" + (chart === "4RXV" ? " (native 4RxV-Bar, aus ATAS gelesen)" : ""), instance: "Chart", access: "Original", botValue: ohlc },
    { chart, output: "Footprint Bid×Ask je Preisstufe", instance: "Chart (Cluster)", access: "Original", botValue: footprint },
    { chart, output: chart === "4RXV" ? "gelbe Zelle = Max-Level nach Trades" : "gelbe Zelle = Max-Level nach Volumen", instance: "Cluster-Einstellung MaxVol", access: "Original",
      botValue: (c) => (chart === "4RXV" ? field(c, "Kerze", "maxTickPrice") : field(c, "Kerze", "maxVolPrice")) },
    { chart, output: "Current price" + (chart === "5m" ? " (ausgeblendet)" : ""), instance: "Current price", access: "Original", botValue: (c) => fmt(bar(c)?.close ?? null) },
    { chart, output: "Volume on the chart" + (chart === "5m" ? " (ausgeblendet)" : ""), instance: "Volume on the chart", access: "Original", botValue: (c) => fmt(bar(c)?.volume ?? null) },
    { chart, output: "VWAP-Linie", instance: "VWAP/TWAP (Close, Daily)", access: "zweite Instanz", botValue: (c) => field(c, "VWAP#2", "VWAP|TWAP") },
    { chart, output: "Imbalance Ratio (ausgeblendet)", instance: "Imbalance Ratio (1, 0, 0)", access: "zweite Instanz", botValue: imbalances },
    { chart, output: "Daily Lines Vortag O/H/L/C" + (chart === "1m" ? " (2 Instanzen, gleich eingestellt)" : ""), instance: "Daily Lines (previousDay)", access: "Nachbau", botValue: prevDay },
    { chart, output: "Heavy Absorption Marker (Preis, Richtung, Zeit)", instance: "Heavy Absorption (FuturesFlow.io)", access: "nur visuell", botValue: visual },
    { chart, output: "HVN-Zonen (Ober-/Untergrenze), POC", instance: `HVN Profile (FuturesFlow.io) ${chart === "4RXV" ? "m15" : chart === "5m" ? "h1" : "m30"}`, access: "nur visuell", botValue: visual },
  ];
}

export const ACTIVE_OUTPUTS: Record<Exclude<ChartClass, "?">, ActiveOutput[]> = {
  "4RXV": [
    ...common("4RXV"),
    { chart: "4RXV", output: "Delta / Max.Delta / Min.Delta / Volumen je Bar", instance: "Cluster Statistic", access: "Original", botValue: candleFields },
    { chart: "4RXV", output: "Delta-Panel (Bars, Filter 300)", instance: "Delta", access: "zweite Instanz", botValue: (c) => field(c, "Delta#2", "Delta") },
    { chart: "4RXV", output: "Delta-Absorptionspunkte (ab 250)", instance: "Delta", access: "zweite Instanz", botValue: absorptionDots },
    { chart: "4RXV", output: "Volume Profile & TPO m15: VAH / VAL / POC", instance: "Volume Profile & TPO (Plattform-Modul)", access: "Nachbau", botValue: (c) => profile(c, "VP m15", ["vah", "val", "poc"]) },
  ],
  "5m": [
    ...common("5m"),
    { chart: "5m", output: "CVD (Kerzen, Standard-Session)", instance: "CVD - Cumulative Volume Delta", access: "zweite Instanz", botValue: (c) => candleClose(c, "CVD#2", Object.keys(named(c, "CVD#2") ?? {})[0] ?? "") },
    { chart: "5m", output: "Super Trend (14, 1.7)", instance: "Super Trend", access: "zweite Instanz", botValue: (c) => field(c, "SuperTrend#2", "Super Trend") },
    { chart: "5m", output: "Volume Profile & TPO Woche: vPOC / VAH / VAL", instance: "Volume Profile & TPO (Plattform-Modul)", access: "Nachbau", botValue: (c) => profile(c, "VP Woche", ["poc", "vah", "val"]) },
  ],
  "1m": [
    ...common("1m"),
    { chart: "1m", output: "Delta / Max.Delta / Min.Delta / Volumen je Bar", instance: "Cluster Statistic", access: "Original", botValue: candleFields },
    { chart: "1m", output: "OFK NQ Context Score (Bullish HIGH … Bearish HIGH)", instance: "OFK NQ Context Score", access: "zweite Instanz",
      botValue: (c) => { const v = named(c, "OFKContext#2"); return v ? Object.entries(v).filter(([, x]) => typeof x === "number" && x !== 0).map(([k, x]) => `${k} ${fmt(x)}`).join(" · ") || "alle 0" : null; } },
    { chart: "1m", output: "Volume Profile & TPO m15 (ausgeblendet)", instance: "Volume Profile & TPO (Plattform-Modul)", access: "Nachbau", botValue: (c) => profile(c, "VP m15", ["vah", "val", "poc"]) },
  ],
};
