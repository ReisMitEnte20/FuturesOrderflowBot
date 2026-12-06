// Diagramme der V1-Ergebnisseite: Monats-Heatmap, Tageskalender, Monte-Carlo-Fächer. Divergierend: Rot (Verlust) – neutral – Grün (Gewinn),
// Intensität = Betrag. Werte immer als Text daneben/im Tooltip (nie nur Farbe). Nur Anzeige gespeicherter Simulationswerte.
import { useEffect, useMemo, useRef, useState } from "react";
import * as echarts from "echarts";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { calendarWeeks, type NyPocDayRow, type NyPocMcMethod, type NyPocPeriodRow } from "@/lib/nypocApi";

const C = { key: "#3cf0a0", red: "#f0566a", cyan: "#22b8f0", gold: "#f0c35a", grid: "#14273f", axis: "#6b8399", fg: "#eefcf6", dim: "#a9c3cf", panel: "#0a1a30", line2: "#1d3654" };
const MONTHS = ["Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez"];

/** Hintergrund für einen PnL-Wert: Pol-Farbe mit Deckkraft nach Betrag (0,12 … 0,85); 0 = neutral. */
export function pnlFill(v: number, maxAbs: number): string {
  if (!v || !maxAbs) return "rgba(169,195,207,0.08)";
  const a = 0.12 + 0.73 * Math.min(1, Math.abs(v) / maxAbs);
  return v > 0 ? `rgba(60,240,160,${a.toFixed(3)})` : `rgba(240,86,106,${a.toFixed(3)})`;
}

export function MonthHeatmap({ monthly, quarterly }: { monthly: NyPocPeriodRow[]; quarterly: NyPocPeriodRow[] }) {
  const maxAbs = Math.max(1, ...monthly.map((m) => Math.abs(m.net)));
  const maxQ = Math.max(1, ...quarterly.map((m) => Math.abs(m.net)));
  return (
    <div className="space-y-1.5" data-testid="nypoc-month-heatmap">
      <div className="grid gap-1" style={{ gridTemplateColumns: `repeat(${Math.max(1, monthly.length)}, minmax(0,1fr))` }}>
        {monthly.map((m) => (
          <div key={m.key} className="nyp-cell rounded-md px-1.5 py-1.5 text-center" style={{ background: pnlFill(m.net, maxAbs) }}
            title={`${m.key}: ${m.trades} Trades · Netto ${money(m.net)} · PF ${m.profitFactor ?? "–"} · Treffer ${m.winRate ?? "–"} % · MaxDD ${money(m.maxDrawdown)}`}>
            <div className="text-[11px] text-[var(--fg)] opacity-80">{MONTHS[Number(m.key.slice(5, 7)) - 1]}</div>
            <div className="mono text-[13px] font-semibold text-[var(--fg)]">{money(m.net, 0)}</div>
            <div className="text-[10px] text-[var(--fg)] opacity-75">{m.trades} T</div>
          </div>
        ))}
      </div>
      <div className="grid gap-1" style={{ gridTemplateColumns: `repeat(${Math.max(1, quarterly.length)}, minmax(0,1fr))` }}>
        {quarterly.map((q) => (
          <div key={q.key} className="nyp-cell flex items-baseline justify-between rounded-md px-2 py-1" style={{ background: pnlFill(q.net, maxQ) }}
            title={`${q.key}: ${q.trades} Trades · PF ${q.profitFactor ?? "–"} · MaxDD ${money(q.maxDrawdown)}`}>
            <span className="text-[11px] text-[var(--fg)] opacity-80">{q.key.slice(5)}</span>
            <span className="mono text-[12px] font-semibold text-[var(--fg)]">{money(q.net, 0)}</span>
          </div>
        ))}
      </div>
    </div>
  );
}

/** Tageskalender (Mo–Fr je Spalte eine Woche). Leer = keine auswertbare Session, grau = Session ohne Trade. */
export function DayCalendar({ daily, onDay }: { daily: NyPocDayRow[]; onDay?: (day: string) => void }) {
  const weeks = useMemo(() => calendarWeeks(daily), [daily]);
  const maxAbs = Math.max(1, ...daily.map((d) => Math.abs(d.net)));
  const [hover, setHover] = useState<NyPocDayRow | null>(null);
  return (
    <div data-testid="nypoc-calendar">
      <div className="flex gap-[3px] overflow-x-auto pb-1">
        <div className="flex flex-col gap-[3px] pr-1 pt-[14px] text-[9px] leading-[13px] text-[var(--fg-faint)]">{["Mo", "Di", "Mi", "Do", "Fr"].map((d) => <span key={d}>{d}</span>)}</div>
        {weeks.map((w, i) => (
          <div key={w.week} className="flex flex-col gap-[3px]">
            <span className="h-[11px] text-[9px] leading-[11px] text-[var(--fg-faint)]">{i === 0 || weeks[i - 1].month !== w.month ? MONTHS[Number(w.month.slice(5)) - 1] : ""}</span>
            {w.days.map((d, j) => (
              <button key={j} disabled={!d} onMouseEnter={() => setHover(d)} onMouseLeave={() => setHover(null)} onClick={() => d && d.trades > 0 && onDay?.(d.day)}
                aria-label={d ? `${d.day}: ${d.trades} Trades, Netto ${money(d.net)}` : "keine auswertbare Session"}
                className={cn("h-[13px] w-[13px] rounded-[3px] transition-transform duration-100 motion-reduce:transition-none", d ? "hover:scale-125" : "border border-dashed border-[var(--line)]")}
                style={{ background: d ? (d.trades ? pnlFill(d.net, maxAbs) : "rgba(169,195,207,0.10)") : "transparent" }} />
            ))}
          </div>
        ))}
      </div>
      <div className="mt-1 h-4 text-[11px] text-[var(--fg-dim)]" aria-live="polite">
        {hover ? <>{hover.day.split("-").reverse().join(".")} · {hover.trades} Trades · <span className={hover.net > 0 ? "text-[var(--key)]" : hover.net < 0 ? "text-[var(--red)]" : ""}>{money(hover.net)}</span></> : <>&nbsp;</>}
      </div>
    </div>
  );
}

/** Monte-Carlo-Fächer: P5–P95 und P25–P75 als Bänder, Median, beobachteter Verlauf. */
export function McFan({ m, observed, height = 320 }: { m: NyPocMcMethod; observed: number[]; height?: number }) {
  const ref = useRef<HTMLDivElement | null>(null);
  useEffect(() => {
    if (!ref.current) return;
    const chart = echarts.init(ref.current);
    const x = m.fanX;
    const band = (lo: number[], hi: number[], name: string, color: string) => [
      { name, type: "line", data: x.map((s, i) => [s, lo[i]]), stack: name, stackStrategy: "all", lineStyle: { opacity: 0 }, itemStyle: { color }, symbol: "none", silent: true },
      { name, type: "line", data: x.map((s, i) => [s, hi[i] - lo[i]]), stack: name, stackStrategy: "all", lineStyle: { opacity: 0 }, itemStyle: { color }, symbol: "none", areaStyle: { color }, silent: true },
    ];
    // observed[0] = 0 (Start), observed[s] = Stand nach s Schritten.
    const obs = x.map((s) => [s, observed[Math.min(observed.length - 1, s)] ?? 0]);
    chart.setOption({
      animationDuration: 450,
      grid: { left: 64, right: 16, top: 24, bottom: 30 },
      tooltip: {
        trigger: "axis", backgroundColor: C.panel, borderColor: C.line2, textStyle: { color: C.fg, fontSize: 11 },
        formatter: (ps: any[]) => {
          const i = x.indexOf(ps[0]?.value?.[0]);
          if (i < 0) return "";
          return `${m.unit} ${x[i]}<br/>P95 ${money(m.fanP95[i], 0)}<br/>P75 ${money(m.fanP75[i], 0)}<br/><b>Median ${money(m.fanP50[i], 0)}</b><br/>P25 ${money(m.fanP25[i], 0)}<br/>P5 ${money(m.fanP5[i], 0)}<br/>beobachtet ${money(obs[i][1] as number, 0)}`;
        },
      },
      legend: { top: 0, right: 8, data: ["P5–P95", "P25–P75", "Median", "beobachtet"], textStyle: { color: C.dim, fontSize: 11 }, itemWidth: 14, itemHeight: 6 },
      xAxis: { type: "value", min: 0, max: x[x.length - 1], name: m.unit, nameLocation: "middle", nameGap: 22, nameTextStyle: { color: C.axis, fontSize: 10 },
        axisLabel: { color: C.axis, fontSize: 10 }, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
      yAxis: { type: "value", name: "Netto kumuliert (USD)", nameTextStyle: { color: C.axis, fontSize: 10, align: "left" }, axisLabel: { color: C.axis, fontSize: 10 }, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
      series: [
        ...band(m.fanP5, m.fanP95, "P5–P95", "rgba(34,184,240,0.16)"),
        ...band(m.fanP25, m.fanP75, "P25–P75", "rgba(34,184,240,0.30)"),
        { name: "Median", type: "line", data: x.map((s, i) => [s, m.fanP50[i]]), symbol: "none", lineStyle: { color: C.cyan, width: 2 }, itemStyle: { color: C.cyan } },
        { name: "beobachtet", type: "line", data: obs, symbol: "none", lineStyle: { color: C.key, width: 2 }, itemStyle: { color: C.key } },
      ],
    });
    const ro = new ResizeObserver(() => chart.resize());
    ro.observe(ref.current);
    return () => { ro.disconnect(); chart.dispose(); };
  }, [m, observed]);
  return <div ref={ref} style={{ height }} className="w-full" role="img" aria-label={`Monte-Carlo-Fächer ${m.label}`} data-testid="nypoc-mc-fan" />;
}
