// LucidFlex-Equity-Kurve: Kontostand (Tagesschluss), Tagestief, Max Loss Limit (EOD-Trailing), Daily Loss Limit, erforderlicher Ziel-Kontostand,
// Auszahlungen und Regelverletzungen – alles in USD auf EINER Achse. Klick auf einen Tag wählt ihn. Nur Anzeige gespeicherter Simulationswerte.
import { useEffect, useRef } from "react";
import * as echarts from "echarts";
import { money } from "@/lib/backtestingApi";
import { equityLines, type LucidDay, type LucidProfile } from "@/lib/lucidApi";

const C = { grid: "#14273f", axis: "#6b8399", fg: "#eefcf6", dim: "#a9c3cf", panel: "#0a1a30", line2: "#1d3654",
  balance: "#22b8f0", low: "#8fa3b8", mll: "#f0566a", dll: "#f0b429", target: "#3cf0a0", payout: "#3cf0a0", phase: "#6b8399" };

export function LucidEquity({ profile, days, selected, onPick, height = 400 }: { profile: LucidProfile; days: LucidDay[]; selected: number; onPick: (i: number) => void; height?: number }) {
  const ref = useRef<HTMLDivElement | null>(null);
  const chartRef = useRef<echarts.ECharts | null>(null);
  const pickRef = useRef(onPick);
  pickRef.current = onPick;
  useEffect(() => {
    if (!ref.current || days.length === 0) return;
    const chart = echarts.init(ref.current);
    chartRef.current = chart;
    const L = equityLines(profile, days);
    const x = days.map((d) => d.day);
    const axisLabel = { color: C.axis, fontSize: 10, hideOverlap: true };
    const step = (name: string, color: string, data: (number | null)[], type: "solid" | "dashed" | "dotted", width = 2) =>
      ({ name, type: "line", data, step: "middle", showSymbol: false, symbol: "none", connectNulls: false, lineStyle: { color, width, type }, itemStyle: { color } });
    chart.setOption({
      animation: false,
      tooltip: {
        trigger: "axis", backgroundColor: C.panel, borderColor: C.line2, textStyle: { color: C.fg, fontSize: 11 },
        formatter: (ps: { dataIndex: number }[]) => {
          const d = days[ps[0]?.dataIndex ?? 0];
          if (!d) return "";
          const row = (k: string, v: string, c?: string) => `<div style="display:flex;gap:12px;justify-content:space-between"><span style="color:${C.dim}">${k}</span><b${c ? ` style="color:${c}"` : ""}>${v}</b></div>`;
          return `<div style="min-width:220px"><b>${d.day.split("-").reverse().join(".")}</b> · ${d.phase}<br/>`
            + row("Kontostand", money(d.balance)) + row("Tages-PnL", `${d.dayPnl > 0 ? "+" : ""}${money(d.dayPnl)}`)
            + row("Tagestief", money(d.intradayLow)) + row("Max Loss Limit", money(d.mll), C.mll)
            + (d.dllLevel != null ? row("Daily Loss Limit", money(d.dllLevel), C.dll) : "")
            + row("Trades", `${d.trades}${d.skipped ? ` (+${d.skipped} gesperrt)` : ""}`)
            + (d.payout > 0 ? row("Auszahlung", money(d.payout), C.payout) : "")
            + (d.event ? `<div style="margin-top:4px;max-width:300px;white-space:normal;color:${d.breach ? C.mll : C.dim}">${d.event}</div>` : "") + "</div>";
        },
      },
      legend: { top: 0, left: 8, textStyle: { color: C.dim, fontSize: 11 }, itemWidth: 16, itemHeight: 2,
        data: ["Kontostand", "Tagestief", "Max Loss Limit (EOD)", "Daily Loss Limit", "Ziel inkl. Consistency", "Auszahlung", "Regelverletzung"] },
      grid: { left: 70, right: 18, top: 52, bottom: 46 },
      xAxis: { type: "category", data: x, boundaryGap: false, axisLabel: { ...axisLabel, formatter: (v: string) => v.slice(5).split("-").reverse().join(".") },
        axisLine: { lineStyle: { color: C.grid } } },
      yAxis: { type: "value", scale: true, axisLabel: { ...axisLabel, formatter: (v: number) => v.toLocaleString("de-DE") },
        splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
      dataZoom: [{ type: "inside" }, { type: "slider", height: 14, bottom: 8, borderColor: C.line2, textStyle: { color: C.axis, fontSize: 9 }, fillerColor: "rgba(34,184,240,0.12)" }],
      series: [
        { ...step("Kontostand", C.balance, L.balance, "solid", 2), step: false,
          markLine: { symbol: "none", silent: true, label: { color: C.dim, fontSize: 10, formatter: "{b}", position: "insideEndTop" }, lineStyle: { color: C.phase, type: "dashed", width: 1 },
            data: [...(L.phaseSwitch > 0 ? [{ name: "Funded-Start", xAxis: L.phaseSwitch }] : []), { name: "", xAxis: selected, lineStyle: { color: C.fg, type: "solid", width: 1, opacity: 0.5 } }] } },
        step("Tagestief", C.low, L.low, "dotted", 1),
        step("Max Loss Limit (EOD)", C.mll, L.mll, "solid", 2),
        step("Daily Loss Limit", C.dll, L.dll, "dashed", 1.5),
        step("Ziel inkl. Consistency", C.target, L.target, "dashed", 1.5),
        { name: "Auszahlung", type: "scatter", symbol: "diamond", symbolSize: 12, itemStyle: { color: C.payout, borderColor: C.panel, borderWidth: 2 },
          data: L.payouts.map((i) => [i, days[i].balance + days[i].payout]) },
        { name: "Regelverletzung", type: "scatter", symbol: "triangle", symbolRotate: 180, symbolSize: 12, itemStyle: { color: C.mll, borderColor: C.panel, borderWidth: 2 },
          data: L.breaches.map((i) => [i, days[i].intradayLow]) },
      ],
    });
    chart.getZr().on("click", (e: { offsetX: number; offsetY: number }) => {
      const p = chart.convertFromPixel({ seriesIndex: 0 }, [e.offsetX, e.offsetY]) as number[] | undefined;
      if (p && Number.isFinite(p[0])) pickRef.current(Math.max(0, Math.min(days.length - 1, Math.round(p[0]))));
    });
    const ro = new ResizeObserver(() => chart.resize());
    ro.observe(ref.current);
    return () => { ro.disconnect(); chart.dispose(); chartRef.current = null; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [profile, days]);
  useEffect(() => {
    const chart = chartRef.current;
    if (!chart) return;
    const L = equityLines(profile, days);
    chart.setOption({ series: [{ markLine: { data: [...(L.phaseSwitch > 0 ? [{ name: "Funded-Start", xAxis: L.phaseSwitch }] : []),
      { name: "", xAxis: selected, lineStyle: { color: C.fg, type: "solid", width: 1, opacity: 0.5 } }] } }] });
  }, [selected, profile, days]);
  if (days.length === 0) return <div className="flex items-center justify-center rounded-lg border border-[var(--line)] bg-[var(--bg-2)] text-[13px] text-[var(--fg-dim)]" style={{ height }}>Keine Tage.</div>;
  return <div ref={ref} style={{ height }} className="w-full" data-testid="lf-equity" role="img"
    aria-label="Kontostand mit Max Loss Limit, Daily Loss Limit, Ziel, Auszahlungen und Regelverletzungen" />;
}
