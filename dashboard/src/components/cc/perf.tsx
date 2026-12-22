// Kommandozentrale – Performance-Darstellungen. Jede Strategie/Quelle bleibt eine eigene Reihe; nichts wird addiert.
import { useEffect, useRef } from "react";
import * as echarts from "echarts";
import type { TradeRow } from "@/lib/ccApi";
import { dailyPnl, equityCurve, heatmapWeekdayHour, rDistribution, type Metrics } from "@/lib/cc/metrics";
import { fmtDay, fmtInt, fmtNum, fmtPct, fmtR, fmtUsd } from "@/lib/cc/format";
import { cn } from "@/lib/utils";
import { SourceTag, StrategySwatch, strategyHex } from "./ui";

const AXIS = { axisLine: { lineStyle: { color: "#22354f" } }, axisLabel: { color: "#7f95ad", fontFamily: "JetBrains Mono", fontSize: 10 }, splitLine: { lineStyle: { color: "rgba(34,53,79,0.45)" } } };
const TOOLTIP = { backgroundColor: "#0f1b2d", borderColor: "#22354f", textStyle: { color: "#e8eef5", fontSize: 11, fontFamily: "JetBrains Mono" } };

export function EChart({ option, className, ariaLabel }: { option: echarts.EChartsOption; className?: string; ariaLabel: string }) {
  const ref = useRef<HTMLDivElement>(null);
  const chart = useRef<echarts.ECharts | null>(null);
  useEffect(() => {
    if (!ref.current) return;
    const c = chart.current ?? echarts.init(ref.current, undefined, { renderer: "canvas" });
    chart.current = c;
    c.setOption({ animation: false, backgroundColor: "transparent", textStyle: { fontFamily: "Inter, ui-sans-serif" }, ...option }, { notMerge: true });
    const ro = new ResizeObserver(() => c.resize());
    ro.observe(ref.current);
    return () => ro.disconnect();
  }, [option]);
  useEffect(() => () => { chart.current?.dispose(); chart.current = null; }, []);
  return <div ref={ref} className={cn("w-full", className)} role="img" aria-label={ariaLabel} />;
}

export interface PerfGroup { id: string; name: string; source: TradeRow["source"]; note: string; dataKind: string; days: string[]; trades: TradeRow[]; metrics: Metrics; index: number }

const ROWS: { k: string; label: string; fmt: (m: Metrics) => string; title?: string }[] = [
  { k: "trades", label: "Trades", fmt: (m) => `${fmtInt(m.trades)}${m.withPnl !== m.trades ? ` (${m.withPnl} mit PnL)` : ""}` },
  { k: "days", label: "Aktive Tage", fmt: (m) => fmtInt(m.activeDays) },
  { k: "tpw", label: "Trades / Woche", fmt: (m) => fmtNum(m.tradesPerWeek, 1) },
  { k: "wr", label: "Trefferquote", fmt: (m) => fmtPct(m.winRate) },
  { k: "pf", label: "Profit-Faktor", fmt: (m) => fmtNum(m.profitFactor, 2) },
  { k: "exp", label: "Expectancy / Trade", fmt: (m) => fmtUsd(m.expectancy, { signed: true }) },
  { k: "aw", label: "Ø Gewinner", fmt: (m) => fmtUsd(m.avgWin, { signed: true }) },
  { k: "al", label: "Ø Verlierer", fmt: (m) => fmtUsd(m.avgLoss, { signed: true }) },
  { k: "ar", label: "Ø R", fmt: (m) => fmtR(m.avgR) },
  { k: "net", label: "Netto (nach Gebühren)", fmt: (m) => fmtUsd(m.net, { signed: true }) },
  { k: "dd", label: "Max. Drawdown", fmt: (m) => fmtUsd(-m.maxDrawdown) },
  { k: "ls", label: "Längste Verlustserie", fmt: (m) => fmtInt(m.longestLossStreak) },
  { k: "long", label: "Long: Trades · Netto", fmt: (m) => `${m.long.trades} · ${fmtUsd(m.long.net, { signed: true, digits: 0 })}` },
  { k: "short", label: "Short: Trades · Netto", fmt: (m) => `${m.short.trades} · ${fmtUsd(m.short.net, { signed: true, digits: 0 })}` },
  { k: "lon", label: "London: Trades · Netto", fmt: (m) => `${m.london.trades} · ${fmtUsd(m.london.net, { signed: true, digits: 0 })}` },
  { k: "ny", label: "New York: Trades · Netto", fmt: (m) => `${m.newYork.trades} · ${fmtUsd(m.newYork.net, { signed: true, digits: 0 })}` },
  { k: "fees", label: "Gebühren", fmt: (m) => fmtUsd(m.fees) },
  { k: "slip", label: "Slippage Ø (Ticks)", fmt: (m) => (m.slippage.measured ? `${fmtNum(m.slippage.avgTicks, 2)} T (n=${m.slippage.measured})` : "nicht gemessen"), title: "Einstieg gegen erwarteten Fill; positiv = ungünstig" },
  { k: "tim", label: "Zeit im Markt Ø", fmt: (m) => (m.timeInMarket.measured ? `${fmtNum(m.timeInMarket.avgMin, 1)} min` : "–") },
  { k: "best", label: "Bester / schlechtester Trade", fmt: (m) => `${fmtUsd(m.best, { signed: true, digits: 0 })} / ${fmtUsd(m.worst, { signed: true, digits: 0 })}` },
];

export function MetricsCompare({ groups }: { groups: PerfGroup[] }) {
  return (
    <div className="overflow-x-auto">
      <table className="cc-table" data-testid="metrics-compare">
        <thead>
          <tr>
            <th>Kennzahl</th>
            {groups.map((g) => (
              <th key={g.id} className="num !normal-case !tracking-normal">
                <div className="flex items-center justify-end gap-1.5"><StrategySwatch id={g.id} index={g.index} /><span className="text-[11px] text-[var(--fg)]">{g.name}</span></div>
                <div className="mt-0.5 flex items-center justify-end gap-1"><SourceTag source={g.source} /><span className="text-[9.5px] text-[var(--cc-muted)]">{g.dataKind === "m1" ? "Minutendaten" : g.dataKind === "ticks" ? "Ticks" : g.dataKind}</span></div>
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {ROWS.map((r) => (
            <tr key={r.k} className="cc-row">
              <td className="text-[var(--fg-dim)]" title={r.title}>{r.label}</td>
              {groups.map((g) => {
                const v = r.fmt(g.metrics);
                const neg = (r.k === "net" || r.k === "exp") && (g.metrics[r.k === "net" ? "net" : "expectancy"] ?? 0) < 0;
                const pos = (r.k === "net" || r.k === "exp") && (g.metrics[r.k === "net" ? "net" : "expectancy"] ?? 0) > 0;
                return <td key={g.id} className={cn("num cc-num", neg && "cc-down", pos && "cc-up")}>{v}</td>;
              })}
            </tr>
          ))}
          <tr>
            <td className="text-[var(--cc-muted)]">Stichprobe</td>
            {groups.map((g) => <td key={g.id} className="num max-w-[240px] text-[10.5px] leading-snug text-[var(--cc-muted)]">{g.note} · {g.days.length} beobachtete Tage</td>)}
          </tr>
        </tbody>
      </table>
    </div>
  );
}

export function EquityCompare({ groups, mode }: { groups: PerfGroup[]; mode: "equity" | "drawdown" }) {
  const series = groups.map((g) => {
    const eq = equityCurve(g.trades);
    const color = strategyHex(g.id, g.index);
    return {
      name: g.name, type: "line" as const, showSymbol: false, smooth: false, color, lineStyle: { width: 2 },
      areaStyle: mode === "drawdown" ? { color, opacity: 0.08 } : undefined,
      data: eq.map((p) => [p.ms, mode === "equity" ? p.equity : p.drawdown]),
      endLabel: { show: true, formatter: () => g.name.split(" – ")[0], color: "#a9c3cf", fontSize: 10.5 },
    };
  });
  const option: echarts.EChartsOption = {
    grid: { left: 64, right: 110, top: 40, bottom: 28 },
    legend: { type: "scroll", top: 0, left: 0, right: 0, pageIconColor: "#a9c3cf", pageTextStyle: { color: "#a9c3cf" }, textStyle: { color: "#a9c3cf", fontSize: 11 }, icon: "roundRect", itemHeight: 3, itemWidth: 14 },
    tooltip: { trigger: "axis", ...TOOLTIP, valueFormatter: (v) => fmtUsd(Number(v), { signed: mode === "equity" }) },
    xAxis: { type: "time", ...AXIS, splitLine: { show: false }, axisLabel: { ...AXIS.axisLabel, hideOverlap: true, formatter: (v: number) => new Date(v).toLocaleDateString("de-DE", { day: "2-digit", month: "2-digit" }) } },
    yAxis: { type: "value", ...AXIS, axisLabel: { ...AXIS.axisLabel, formatter: (v: number) => `${Math.round(v).toLocaleString("de-DE")} $` } },
    series,
  };
  return <EChart option={option} className="h-[260px]" ariaLabel={mode === "equity" ? "Equity-Kurven je Strategie" : "Drawdown je Strategie"} />;
}

/** Tageskalender: Netto je beobachtetem Tag (grau = beobachtet ohne Trade, leer = nicht beobachtet). */
export function DayCalendar({ group }: { group: PerfGroup }) {
  const daily = dailyPnl(group.trades);
  const days = [...new Set([...group.days, ...daily.keys()])].sort();
  if (!days.length) return <p className="px-3 py-3 text-[12px] text-[var(--cc-muted)]">Keine beobachteten Tage im Zeitraum.</p>;
  const max = Math.max(1, ...[...daily.values()].map((d) => Math.abs(d.net)));
  // Wochen (Mo–Fr) als Zeilen
  const weeks = new Map<string, (string | null)[]>();
  for (const d of days) {
    const dt = new Date(`${d}T12:00:00Z`);
    const wd = (dt.getUTCDay() + 6) % 7;
    if (wd > 4) continue;
    const monday = new Date(dt); monday.setUTCDate(dt.getUTCDate() - wd);
    const key = monday.toISOString().slice(0, 10);
    const row = weeks.get(key) ?? [null, null, null, null, null];
    row[wd] = d;
    weeks.set(key, row);
  }
  return (
    <div className="px-3 py-2" data-testid="day-calendar">
      <div className="grid grid-cols-[52px_repeat(5,minmax(0,1fr))] gap-[3px] text-[10px] text-[var(--cc-muted)]">
        <span />{["Mo", "Di", "Mi", "Do", "Fr"].map((d) => <span key={d} className="text-center">{d}</span>)}
        {[...weeks.entries()].map(([wk, row]) => (
          <WeekRow key={wk} wk={wk} row={row} daily={daily} max={max} />
        ))}
      </div>
      <p className="mt-1.5 text-[10px] text-[var(--cc-muted)]">Farbe = Netto des Tages (grün Gewinn, rot Verlust, grau beobachtet ohne Trade). Zahl = Netto in $.</p>
    </div>
  );
}
function WeekRow({ wk, row, daily, max }: { wk: string; row: (string | null)[]; daily: Map<string, { net: number; trades: number }>; max: number }) {
  return (
    <>
      <span className="cc-num self-center">{fmtDay(wk).slice(0, 5)}</span>
      {row.map((d, i) => {
        if (!d) return <span key={i} className="h-[30px] rounded-[3px] border border-dashed border-[var(--cc-line)]" />;
        const v = daily.get(d);
        const a = v ? Math.max(0.18, Math.min(0.85, Math.abs(v.net) / max)) : 0;
        const bg = !v || v.net === 0 ? "rgba(127,149,173,0.18)" : v.net > 0 ? `rgba(38,199,154,${a})` : `rgba(240,86,106,${a})`;
        return (
          <span key={i} className="flex h-[30px] flex-col items-center justify-center rounded-[3px] text-[10px] leading-tight text-[var(--fg)]" style={{ background: bg }} title={`${fmtDay(d)}: ${v ? `${fmtUsd(v.net, { signed: true })} · ${v.trades} Trades` : "beobachtet, kein Trade"}`}>
            <span className="cc-num">{v ? `${v.net > 0 ? "+" : v.net < 0 ? "−" : ""}${Math.abs(Math.round(v.net))}` : "·"}</span>
          </span>
        );
      })}
    </>
  );
}

/** Heatmap Wochentag × Stunde (New-York-Zeit) – Netto je Zelle, Anzahl als Text. */
export function HourHeatmap({ trades }: { trades: TradeRow[] }) {
  const h = heatmapWeekdayHour(trades);
  const hours: number[] = [];
  for (let x = 0; x < 24; x++) if (h.count.some((r) => r[x] > 0)) hours.push(x);
  if (!hours.length) return <p className="px-3 py-3 text-[12px] text-[var(--cc-muted)]">Keine Trades mit Einstiegszeit.</p>;
  const lo = Math.min(...hours), hi = Math.max(...hours);
  const span = Array.from({ length: hi - lo + 1 }, (_, i) => lo + i);
  const max = Math.max(1, ...h.net.flat().map(Math.abs));
  return (
    <div className="overflow-x-auto px-3 py-2" data-testid="hour-heatmap">
      <div className="grid gap-[2px] text-[10px] text-[var(--cc-muted)]" style={{ gridTemplateColumns: `28px repeat(${span.length}, minmax(26px, 1fr))` }}>
        <span />{span.map((x) => <span key={x} className="cc-num text-center">{String(x).padStart(2, "0")}</span>)}
        {["Mo", "Di", "Mi", "Do", "Fr"].map((wd, r) => (
          <HeatRow key={wd} wd={wd} cells={span.map((x) => ({ x, n: h.count[r][x], v: h.net[r][x] }))} max={max} />
        ))}
      </div>
      <p className="mt-1.5 text-[10px] text-[var(--cc-muted)]">Stunde in New-York-Zeit (ET) nach Einstieg · Zahl = Anzahl Trades · Farbe = Netto{h.unplaced ? ` · ${h.unplaced} Trades ohne Einstiegszeit nicht eingeordnet` : ""}.</p>
    </div>
  );
}
function HeatRow({ wd, cells, max }: { wd: string; cells: { x: number; n: number; v: number }[]; max: number }) {
  return (
    <>
      <span className="self-center">{wd}</span>
      {cells.map((c) => {
        const a = c.n ? Math.max(0.15, Math.min(0.85, Math.abs(c.v) / max)) : 0;
        const bg = !c.n ? "rgba(20,35,58,0.6)" : c.v > 0 ? `rgba(38,199,154,${a})` : c.v < 0 ? `rgba(240,86,106,${a})` : "rgba(127,149,173,0.25)";
        return <span key={c.x} className="cc-num flex h-[24px] items-center justify-center rounded-[2px] text-[10px] text-[var(--fg)]" style={{ background: bg }} title={`${wd} ${String(c.x).padStart(2, "0")}:00 ET · ${c.n} Trades · ${fmtUsd(c.v, { signed: true })}`}>{c.n || ""}</span>;
      })}
    </>
  );
}

export function RDistChart({ groups }: { groups: PerfGroup[] }) {
  const width = 0.5;
  const all = groups.map((g) => ({ g, bins: rDistribution(g.trades, width) }));
  const xs = [...new Set(all.flatMap((a) => a.bins.map((b) => b.from)))].sort((a, b) => a - b);
  if (!xs.length) return <p className="px-3 py-3 text-[12px] text-[var(--cc-muted)]">Keine R-Werte gemeldet.</p>;
  const option: echarts.EChartsOption = {
    grid: { left: 40, right: 12, top: 28, bottom: 28 },
    legend: { type: "scroll", top: 0, left: 0, right: 0, pageIconColor: "#a9c3cf", pageTextStyle: { color: "#a9c3cf" }, textStyle: { color: "#a9c3cf", fontSize: 11 }, itemHeight: 8, itemWidth: 12 },
    tooltip: { trigger: "axis", ...TOOLTIP },
    xAxis: { type: "category", data: xs.map((x) => `${x.toLocaleString("de-DE")}…${(x + width).toLocaleString("de-DE")}`), ...AXIS, axisLabel: { ...AXIS.axisLabel, interval: "auto" } },
    yAxis: { type: "value", ...AXIS, minInterval: 1 },
    series: all.map(({ g, bins }) => ({ name: g.name, type: "bar" as const, barGap: "10%", color: strategyHex(g.id, g.index), itemStyle: { borderRadius: [2, 2, 0, 0] }, data: xs.map((x) => bins.find((b) => b.from === x)?.count ?? 0) })),
  };
  return <EChart option={option} className="h-[240px]" ariaLabel="Verteilung der R-Vielfachen je Strategie" />;
}
