// Diagramme „LucidFlex Intelligent Trader“: Konto-Equity (Tagesschluss, Tagestief, MLL, DLL, Ziel, Auszahlungen, Verletzungen – eine USD-Achse),
// Zeit bis Bestehen (Histogramm + kumulierte Kurve mit 14-Tage-Marke, getrennte Diagramme), Verzögerungsursachen (gestapelt), einfache Balken.
// Nur Anzeige gespeicherter Simulationswerte.
import { useEffect, useRef } from "react";
import * as echarts from "echarts";
import { money } from "@/lib/backtestingApi";
import type { LucidProfile } from "@/lib/lucidApi";
import type { TrCif, TrDay } from "@/lib/traderApi";

export const C = { grid: "#14273f", axis: "#6b8399", fg: "#eefcf6", dim: "#a9c3cf", panel: "#0a1a30", line2: "#1d3654",
  balance: "#22b8f0", low: "#8fa3b8", mll: "#f0566a", dll: "#ff8f40", target: "#f0b429", green: "#3cf0a0", red: "#f0566a", gold: "#f0b429", gray: "#6b8399", violet: "#a78bfa" };
const axisLabel = { color: C.axis, fontSize: 10, hideOverlap: true };
const tooltipBase = { backgroundColor: C.panel, borderColor: C.line2, textStyle: { color: C.fg, fontSize: 11 } };

/** Generischer ECharts-Container (Größenänderung, Klick auf Datenpunkt). */
export function Chart({ option, height = 280, testid, label, onClick, onPrice }: { option: echarts.EChartsOption; height?: number; testid?: string; label: string; onClick?: (i: number) => void;
  /** Optional: Klick irgendwo im ersten Raster → (Kategorie-Index, Preis der Klickhöhe). */ onPrice?: (i: number, price: number) => void }) {
  const ref = useRef<HTMLDivElement | null>(null);
  const chartRef = useRef<echarts.ECharts | null>(null);
  const clickRef = useRef(onClick);
  clickRef.current = onClick;
  const priceRef = useRef(onPrice);
  priceRef.current = onPrice;
  useEffect(() => {
    if (!ref.current) return;
    const chart = echarts.init(ref.current);
    chartRef.current = chart;
    chart.on("click", (p: { dataIndex?: number }) => { if (p.dataIndex != null && !priceRef.current) clickRef.current?.(p.dataIndex); });
    chart.getZr().on("click", (e: { offsetX: number; offsetY: number }) => {
      if (!priceRef.current) return;
      const pt = [e.offsetX, e.offsetY];
      if (!chart.containPixel({ gridIndex: 0 }, pt)) return;
      const v = chart.convertFromPixel({ gridIndex: 0 }, pt) as number[];
      if (Array.isArray(v) && Number.isFinite(v[1])) priceRef.current(Math.round(v[0]), v[1]);
    });
    const ro = new ResizeObserver(() => chart.resize());
    ro.observe(ref.current);
    return () => { ro.disconnect(); chart.dispose(); chartRef.current = null; };
  }, []);
  useEffect(() => { chartRef.current?.setOption(option, { notMerge: true }); }, [option]);
  return <div ref={ref} style={{ height }} className="w-full" data-testid={testid} role="img" aria-label={label} />;
}

/** Konto-Equity. known = Anzahl bekannter Tage (Replay: keine Zukunft), sonst alle. */
export function equityOption(p: LucidProfile, days: TrDay[], known: number, selected: number | null): echarts.EChartsOption {
  const n = Math.max(0, Math.min(days.length, known));
  const cut = <T,>(f: (d: TrDay) => T) => days.map((d, i) => (i < n ? f(d) : null));
  const phaseSwitch: number[] = [];
  days.forEach((d, i) => { if (i > 0 && d.phase !== days[i - 1].phase) phaseSwitch.push(i); else if (i > 0 && d.day <= days[i - 1].day) phaseSwitch.push(i); });
  const step = (name: string, color: string, data: (number | null)[], type: "solid" | "dashed" | "dotted", width = 2) =>
    ({ name, type: "line" as const, data, step: "middle" as const, showSymbol: false, symbol: "none", connectNulls: false, lineStyle: { color, width, type }, itemStyle: { color } });
  return {
    animationDuration: 450,
    tooltip: {
      ...tooltipBase, trigger: "axis",
      formatter: (ps: unknown) => {
        const i = (ps as { dataIndex: number }[])[0]?.dataIndex ?? 0;
        const d = days[i];
        if (!d || i >= n) return "";
        const row = (k: string, v: string, c?: string) => `<div style="display:flex;gap:12px;justify-content:space-between"><span style="color:${C.dim}">${k}</span><b${c ? ` style="color:${c}"` : ""}>${v}</b></div>`;
        return `<div style="min-width:220px"><b>${d.day.split("-").reverse().join(".")}</b> · ${d.phase} · ${d.status}<br/>`
          + row("Kontostand", money(d.balance)) + row("Tages-PnL", `${d.dayPnl > 0 ? "+" : ""}${money(d.dayPnl)}`) + row("Tagestief", money(d.intradayLow))
          + row("Max Loss Limit", money(d.mll), C.mll) + (d.dllLevel != null ? row("Daily Loss Limit", money(d.dllLevel), C.dll) : "")
          + row("Abstand zur MLL", money(d.balance - d.mll)) + row("Trades", `${d.trades}${d.skipped ? ` (+${d.skipped} gesperrt)` : ""}`)
          + (d.payout > 0 ? row("Auszahlung", money(d.payout), C.green) : "")
          + (d.event ? `<div style="margin-top:4px;max-width:300px;white-space:normal;color:${d.breach ? C.mll : C.dim}">${d.event}</div>` : "") + "</div>";
      },
    },
    legend: { top: 0, left: 8, textStyle: { color: C.dim, fontSize: 11 }, itemWidth: 16, itemHeight: 2,
      data: ["Kontostand", "Tagestief", "Max Loss Limit (EOD)", "Daily Loss Limit", "Ziel inkl. Consistency", "Auszahlung", "Regelverletzung"] },
    grid: { left: 70, right: 18, top: 44, bottom: 46 },
    xAxis: { type: "category", data: days.map((d) => d.day), boundaryGap: false, axisLabel: { ...axisLabel, formatter: (v: string) => v.slice(5).split("-").reverse().join(".") }, axisLine: { lineStyle: { color: C.grid } } },
    yAxis: { type: "value", scale: true, axisLabel: { ...axisLabel, formatter: (v: number) => v.toLocaleString("de-DE") }, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
    dataZoom: [{ type: "inside" }, { type: "slider", height: 14, bottom: 8, borderColor: C.line2, textStyle: { color: C.axis, fontSize: 9 }, fillerColor: "rgba(34,184,240,0.12)" }],
    series: [
      { ...step("Kontostand", C.balance, cut((d) => d.balance), "solid", 2), step: false, areaStyle: { color: "rgba(34,184,240,0.07)" },
        markLine: { symbol: "none", silent: true, label: { color: C.dim, fontSize: 10, formatter: "{b}", position: "insideEndTop" }, lineStyle: { color: C.gray, type: "dashed", width: 1 },
          data: [...phaseSwitch.map((i) => ({ name: days[i].phase === "Funded" ? "Funded" : "neues Konto", xAxis: i })),
            ...(selected != null ? [{ name: "", xAxis: selected, lineStyle: { color: C.fg, type: "solid" as const, width: 1, opacity: 0.5 } }] : [])] } },
      step("Tagestief", C.low, cut((d) => d.intradayLow), "dotted", 1),
      step("Max Loss Limit (EOD)", C.mll, cut((d) => d.mll), "solid", 2),
      step("Daily Loss Limit", C.dll, cut((d) => d.dllLevel), "dashed", 1.5),
      step("Ziel inkl. Consistency", C.target, cut((d) => (d.phase === "Evaluation" ? p.startBalance + d.required : null)), "dashed", 1.5),
      { name: "Auszahlung", type: "scatter", symbol: "diamond", symbolSize: 12, itemStyle: { color: C.green, borderColor: C.panel, borderWidth: 2 },
        data: days.map((d, i) => (i < n && d.payout > 0 ? [i, d.balance + d.payout] : null)).filter(Boolean) as number[][] },
      { name: "Regelverletzung", type: "scatter", symbol: "triangle", symbolRotate: 180, symbolSize: 12, itemStyle: { color: C.mll, borderColor: C.panel, borderWidth: 2 },
        data: days.map((d, i) => (i < n && d.breach ? [i, d.intradayLow] : null)).filter(Boolean) as number[][] },
    ],
  };
}

/** Histogramm: Kalendertage bis bestanden in Wochenklassen (bestandene Konten); Klassen 1–2 liegen innerhalb von 14 Tagen. */
export function histOption(hist: number[]): echarts.EChartsOption {
  const x = hist.map((_, i) => `${i * 7 + 1}–${i * 7 + 7}`);
  return {
    animationDuration: 450,
    tooltip: { ...tooltipBase, trigger: "axis", formatter: (ps: unknown) => { const p = (ps as { dataIndex: number; value: number }[])[0]; return `${x[p.dataIndex]} Kalendertage: <b>${p.value}</b> Starts`; } },
    grid: { left: 44, right: 14, top: 14, bottom: 34 },
    xAxis: { type: "category", data: x, axisLabel: { ...axisLabel, interval: 1 }, axisLine: { lineStyle: { color: C.grid } }, name: "Kalendertage bis bestanden", nameLocation: "middle", nameGap: 22, nameTextStyle: { color: C.axis, fontSize: 10 } },
    yAxis: { type: "value", minInterval: 1, axisLabel, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
    series: [{ type: "bar", data: hist.map((v, i) => ({ value: v, itemStyle: { color: i < 2 ? C.green : C.balance, borderRadius: [3, 3, 0, 0] } })), barCategoryGap: "18%",
      markLine: { symbol: "none", silent: true, data: [{ xAxis: 1.5 }], lineStyle: { color: C.gold, type: "dashed" }, label: { formatter: "14 Tage", color: C.gold, fontSize: 10 } } }],
  };
}

/** Kumulierte Inzidenz bestanden / verloren (Aalen-Johansen) über Kalendertage, 14-Tage-Marke. */
export function cifOption(c: TrCif, maxT = 200): echarts.EChartsOption {
  const idx = c.t.map((t, i) => (t <= maxT ? i : -1)).filter((i) => i >= 0);
  return {
    animationDuration: 450,
    tooltip: { ...tooltipBase, trigger: "axis", formatter: (ps: unknown) => {
      const i = idx[(ps as { dataIndex: number }[])[0]?.dataIndex ?? 0];
      return `Tag ${c.t[i]}<br/>bestanden <b style="color:${C.green}">${(c.pass[i] * 100).toFixed(1)} %</b><br/>verloren <b style="color:${C.red}">${(c.fail[i] * 100).toFixed(1)} %</b><br/><span style="color:${C.dim}">unter Beobachtung: ${c.atRisk[i]}</span>`;
    } },
    legend: { top: 0, left: 8, textStyle: { color: C.dim, fontSize: 11 }, itemWidth: 16, itemHeight: 2, data: ["bestanden (kumuliert)", "verloren (kumuliert)"] },
    grid: { left: 44, right: 14, top: 40, bottom: 34 },
    xAxis: { type: "category", data: idx.map((i) => c.t[i]), boundaryGap: false, axisLabel: { ...axisLabel, interval: 19 }, axisLine: { lineStyle: { color: C.grid } }, name: "Kalendertage ab Start", nameLocation: "middle", nameGap: 22, nameTextStyle: { color: C.axis, fontSize: 10 } },
    yAxis: { type: "value", max: 1, axisLabel: { ...axisLabel, formatter: (v: number) => `${Math.round(v * 100)} %` }, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
    series: [
      { name: "bestanden (kumuliert)", type: "line", step: "end", showSymbol: false, data: idx.map((i) => c.pass[i]), lineStyle: { color: C.green, width: 2 }, itemStyle: { color: C.green }, areaStyle: { color: "rgba(60,240,160,0.08)" },
        markLine: { symbol: "none", silent: true, data: [{ xAxis: idx.findIndex((i) => c.t[i] === 14) }], lineStyle: { color: C.gold, type: "dashed" }, label: { formatter: "14 Tage", color: C.gold, fontSize: 10 } } },
      { name: "verloren (kumuliert)", type: "line", step: "end", showSymbol: false, data: idx.map((i) => c.fail[i]), lineStyle: { color: C.red, width: 2 }, itemStyle: { color: C.red } },
    ],
  };
}

export const CATEGORY_COLOR: Record<string, string> = {
  "ohne Signal": C.gray, "Gewinntag": C.green, "Verlusttag": C.red, "DLL-Sperre": C.gold, "Consistency-Warten": C.violet, "Risiko übersprungen": C.low,
};
/** Gestapelte Balken: mittlere Börsentage je Tagesart bis bestanden (je Szenario). */
export function delayOption(rows: { label: string; cats: Record<string, number> }[]): echarts.EChartsOption {
  const cats = Object.keys(CATEGORY_COLOR);
  return {
    animationDuration: 450,
    tooltip: { ...tooltipBase, trigger: "axis", axisPointer: { type: "shadow" } },
    legend: { top: 0, left: 8, textStyle: { color: C.dim, fontSize: 11 }, itemWidth: 12, itemHeight: 8, data: cats },
    grid: { left: 190, right: 18, top: 30, bottom: 26 },
    xAxis: { type: "value", axisLabel, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } }, name: "Ø Börsentage bis bestanden", nameLocation: "middle", nameGap: 20, nameTextStyle: { color: C.axis, fontSize: 10 } },
    yAxis: { type: "category", data: rows.map((r) => r.label), inverse: true, axisLabel: { color: C.dim, fontSize: 11, width: 180, overflow: "truncate" }, axisLine: { lineStyle: { color: C.grid } } },
    series: cats.map((k) => ({ name: k, type: "bar" as const, stack: "d", barWidth: 14, itemStyle: { color: CATEGORY_COLOR[k], borderColor: C.panel, borderWidth: 1 }, data: rows.map((r) => r.cats[k] ?? 0) })),
  };
}

/** Einfache horizontale Balken (eine Kennzahl, eine Achse). */
export function barsOption(rows: { label: string; value: number | null; color?: string }[], unit: string, marker?: { value: number; label: string }): echarts.EChartsOption {
  return {
    animationDuration: 450,
    tooltip: { ...tooltipBase, trigger: "axis", axisPointer: { type: "shadow" }, valueFormatter: (v: unknown) => (v == null ? "–" : `${Number(v).toLocaleString("de-DE")} ${unit}`) },
    grid: { left: 190, right: 40, top: 10, bottom: 26 },
    xAxis: { type: "value", axisLabel, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } }, name: unit, nameLocation: "middle", nameGap: 20, nameTextStyle: { color: C.axis, fontSize: 10 } },
    yAxis: { type: "category", data: rows.map((r) => r.label), inverse: true, axisLabel: { color: C.dim, fontSize: 11, width: 180, overflow: "truncate" }, axisLine: { lineStyle: { color: C.grid } } },
    series: [{ type: "bar", barWidth: 12, data: rows.map((r) => ({ value: r.value, itemStyle: { color: r.color ?? C.balance, borderRadius: [0, 4, 4, 0] } })),
      label: { show: true, position: "right", color: C.dim, fontSize: 10, formatter: (p: { value: unknown }) => (p.value == null ? "" : Number(p.value).toLocaleString("de-DE")) },
      ...(marker ? { markLine: { symbol: "none", silent: true, data: [{ xAxis: marker.value }], lineStyle: { color: C.gold, type: "dashed" as const }, label: { formatter: marker.label, color: C.gold, fontSize: 10 } } } : {}) }],
  };
}
