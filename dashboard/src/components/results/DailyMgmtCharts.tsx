// Bausteine „Tagesmanagement“: Statuspanel (Farbe + Symbol + Text, nie nur Farbe), Equity/Drawdown mit vs. ohne Tagesmanagement
// (zwei Diagramme mit je eigener Achse, gemeinsame Zeitachse), Verteilung der Trades je Tag. Nur Anzeige gespeicherter Simulationswerte.
import { useEffect, useRef } from "react";
import * as echarts from "echarts";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { DTM_STATUS, curve, dayBuckets, type DtmCountRow, type DtmStatus } from "@/lib/dtmApi";
import type { NyPocTrade } from "@/lib/nypocApi";

const C = { grid: "#14273f", axis: "#6b8399", fg: "#eefcf6", dim: "#a9c3cf", panel: "#0a1a30", line2: "#1d3654", base: "#8fa3b8", with: "#22b8f0" };
const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");

/** Statuspanel zur Uhrzeit: Tages-PnL, Tageshoch, Rückgabe, Trades, Restbudget, Serien, Marktphase, Handelsstatus mit Grund. */
export function DtmStatusPanel({ status, maxTrades, lossLimitR, phase, compact }: { status: DtmStatus; maxTrades: number | null; lossLimitR: number | null; phase?: string | null; compact?: boolean }) {
  const s = status.state, st = DTM_STATUS[status.key];
  const budget = s.remainingBudget ?? (lossLimitR != null && s.rUsd != null ? lossLimitR * s.rUsd + s.dayNet : null);
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[12px]" data-testid="dtm-status" data-status={status.key}>
      <div className="mb-1.5 flex items-center gap-2">
        <b className="text-[var(--fg)]">Tagesmanagement</b>
        <span className="ml-auto flex items-center gap-1.5 rounded-full px-2 py-0.5 text-[11px] font-semibold text-[var(--bg)] transition-colors duration-300 motion-reduce:transition-none"
          style={{ background: st.color }} data-testid="dtm-status-label"><span aria-hidden>{st.icon}</span>{st.label}</span>
      </div>
      <p className="mb-1.5 text-[11px] text-[var(--fg-dim)]" data-testid="dtm-status-reason">{status.reason}</p>
      <div className={cn("mono grid gap-x-3 gap-y-0.5 text-[11px]", compact ? "grid-cols-2" : "grid-cols-3")}>
        <span className="text-[var(--fg-dim)]">Tages-PnL <b className={tone(s.dayNet)}>{money(s.dayNet)}</b></span>
        <span className="text-[var(--fg-dim)]">Tageshoch <b className="text-[var(--fg)]">{money(s.dayHigh)}</b></span>
        <span className="text-[var(--fg-dim)]">zurückgegeben <b className={s.giveback > 0 ? "text-[var(--gold)]" : "text-[var(--fg)]"}>{money(s.giveback)}</b></span>
        <span className="text-[var(--fg-dim)]">Trades <b className="text-[var(--fg)]">{s.trades}{maxTrades != null ? ` / ${maxTrades}` : ""}</b></span>
        <span className="text-[var(--fg-dim)]">Restbudget <b className="text-[var(--fg)]">{budget != null ? money(budget) : "–"}</b></span>
        <span className="text-[var(--fg-dim)]">1R <b className="text-[var(--fg)]">{s.rUsd != null ? money(s.rUsd) : "n. a."}</b></span>
        <span className="text-[var(--fg-dim)]">Serie G/V <b className="text-[var(--fg)]">{s.consecWins} / {s.consecLosses}</b></span>
        <span className="text-[var(--fg-dim)]">Gew./Verl. <b className="text-[var(--fg)]">{s.wins} / {s.losses}</b></span>
        {phase !== undefined && <span className="text-[var(--fg-dim)]">Marktphase <b className="text-[var(--fg)]">{phase ?? "–"}</b></span>}
      </div>
    </section>
  );
}

/** Equity oben, Drawdown darunter – je zwei Linien (ohne / mit Tagesmanagement). Zwei Achsen-Gitter, gleiche Zeitachse. */
export function CompareCurves({ base, withRule, ruleLabel, height = 380 }: { base: NyPocTrade[]; withRule: NyPocTrade[]; ruleLabel: string; height?: number }) {
  const ref = useRef<HTMLDivElement | null>(null);
  useEffect(() => {
    if (!ref.current || base.length === 0) return;
    const chart = echarts.init(ref.current);
    const a = curve(base), b = curve(withRule);
    const axisLabel = { color: C.axis, fontSize: 10, hideOverlap: true };
    const line = (name: string, color: string, data: [number, number][], xi: number, dashed = false) =>
      ({ name, type: "line", xAxisIndex: xi, yAxisIndex: xi, data, showSymbol: false, symbol: "none", step: "end", lineStyle: { color, width: 2, type: dashed ? "dashed" : "solid" }, itemStyle: { color } });
    chart.setOption({
      animation: false,
      axisPointer: { link: [{ xAxisIndex: "all" }], lineStyle: { color: C.dim } },
      tooltip: { trigger: "axis", backgroundColor: C.panel, borderColor: C.line2, textStyle: { color: C.fg, fontSize: 11 },
        valueFormatter: (v: number) => money(v) },
      legend: { top: 0, right: 8, textStyle: { color: C.dim, fontSize: 11 }, itemWidth: 16, itemHeight: 2, data: ["ohne Tagesmanagement", `mit ${ruleLabel}`] },
      grid: [{ left: 64, right: 16, top: 24, height: "56%" }, { left: 64, right: 16, top: "72%", bottom: 26 }],
      xAxis: [
        { type: "time", gridIndex: 0, axisLabel: { show: false }, axisLine: { lineStyle: { color: C.grid } }, splitLine: { show: true, lineStyle: { color: C.grid, opacity: 0.6 } } },
        { type: "time", gridIndex: 1, axisLabel, axisLine: { lineStyle: { color: C.grid } }, splitLine: { show: true, lineStyle: { color: C.grid, opacity: 0.6 } } },
      ],
      yAxis: [
        { type: "value", gridIndex: 0, scale: true, name: "Netto kumuliert (USD)", nameTextStyle: { color: C.axis, fontSize: 10, align: "left" }, axisLabel, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
        { type: "value", gridIndex: 1, max: 0, name: "Drawdown (USD)", nameTextStyle: { color: C.axis, fontSize: 10, align: "left" }, axisLabel, splitNumber: 2, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
      ],
      series: [
        line("ohne Tagesmanagement", C.base, a.map((p) => [p.t, p.equity]), 0),
        line(`mit ${ruleLabel}`, C.with, b.map((p) => [p.t, p.equity]), 0),
        line("ohne Tagesmanagement", C.base, a.map((p) => [p.t, p.drawdown]), 1),
        line(`mit ${ruleLabel}`, C.with, b.map((p) => [p.t, p.drawdown]), 1),
      ],
    });
    const ro = new ResizeObserver(() => chart.resize());
    ro.observe(ref.current);
    return () => { ro.disconnect(); chart.dispose(); };
  }, [base, withRule, ruleLabel]);
  if (base.length === 0) return <div className="flex items-center justify-center rounded-lg border border-[var(--line)] bg-[var(--bg-2)] text-[13px] text-[var(--fg-dim)]" style={{ height }}>Keine Trades.</div>;
  return <div ref={ref} style={{ height }} className="w-full" data-testid="dtm-curves" role="img" aria-label={`Equity und Drawdown ohne und mit ${ruleLabel}`} />;
}

/** Ordinale Stufen 0 · 1 · 2 · 3–5 · > 5 Trades/Tag: ein Farbton, mehr Trades = heller (dunkler Hintergrund). */
export const BUCKET_COLORS = ["#2b4057", "#1f6f8f", "#22a3c8", "#62c9ec", "#b5e9fb"];

export function DayCountBars({ rows, onPick, picked }: { rows: DtmCountRow[]; onPick?: (config: string) => void; picked?: string }) {
  return (
    <div data-testid="dtm-count-bars">
      <div className="mb-1.5 flex flex-wrap items-center gap-3 text-[11px] text-[var(--fg-dim)]" aria-label="Legende">
        <span>Handelstage nach Anzahl Trades:</span>
        {["0", "1", "2", "3–5", "> 5"].map((k, i) => <span key={k} className="flex items-center gap-1"><span className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: BUCKET_COLORS[i] }} />{k}</span>)}
      </div>
      <div className="space-y-[3px]">
        {rows.map((r) => {
          const bs = dayBuckets(r), total = Math.max(1, bs.reduce((s, b) => s + b.count, 0));
          return (
            <button key={r.config} onClick={() => onPick?.(r.config)} data-testid={`dtm-count-${r.config}`}
              className={cn("grid w-full grid-cols-[150px_minmax(0,1fr)_200px] items-center gap-2 rounded px-1 py-[2px] text-left text-[11px] transition-colors hover:bg-[var(--panel-3)]", picked === r.config && "bg-[var(--panel-3)] ring-1 ring-[var(--cyan)]")}>
              <span className="truncate text-[var(--fg)]" title={r.label}>{r.config}</span>
              <span className="flex h-[14px] gap-[2px] overflow-hidden rounded-[3px]">
                {bs.map((b, i) => b.count > 0 && (
                  <span key={b.key} title={`${b.key} Trades: ${b.count} Tage`} className="flex items-center justify-center text-[9px] font-semibold" style={{ width: `${(b.count / total) * 100}%`, background: BUCKET_COLORS[i], color: i >= 3 ? "#0a1a30" : "#eefcf6" }}>
                    {b.count / total > 0.06 ? b.count : ""}</span>))}
              </span>
              <span className="mono text-right text-[var(--fg-dim)]">Ø {r.perDay.toFixed(2).replace(".", ",")} · Median {r.medianDay} · max {r.maxDay}</span>
            </button>
          );
        })}
      </div>
    </div>
  );
}

/** Erwartungswert je Trade-Nummer: Balken um die Nulllinie (Text-Wert immer daneben). */
export function OrderBars({ rows }: { rows: { group: string; n: number; expectancy: number | null }[] }) {
  const max = Math.max(1, ...rows.map((r) => Math.abs(r.expectancy ?? 0)));
  return (
    <div className="space-y-1" data-testid="dtm-order-bars">
      {rows.map((r) => {
        const v = r.expectancy ?? 0, w = (Math.abs(v) / max) * 50;
        return (
          <div key={r.group} className="grid grid-cols-[60px_minmax(0,1fr)_120px] items-center gap-2 text-[11px]">
            <span className="text-[var(--fg)]">Trade {r.group}</span>
            <span className="relative h-[14px] rounded-[3px] bg-[var(--bg-2)]">
              <span className="absolute top-0 h-full w-px bg-[var(--line-2)]" style={{ left: "50%" }} />
              {r.n > 0 && <span className="absolute top-[2px] h-[10px] rounded-[2px]" style={{ left: v >= 0 ? "50%" : `${50 - w}%`, width: `${w}%`, background: v >= 0 ? "#3cf0a0" : "#f0566a" }} />}
            </span>
            <span className="mono text-right"><span className={tone(r.expectancy)}>{r.expectancy == null ? "–" : money(r.expectancy)}</span> <span className="text-[var(--fg-dim)]">· n {r.n}</span></span>
          </div>
        );
      })}
    </div>
  );
}
