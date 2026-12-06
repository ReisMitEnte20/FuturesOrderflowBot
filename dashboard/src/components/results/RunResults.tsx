// Bausteine der Ansicht „Ergebnisse“ für alle Lauftypen: Equity mit zeitgleichem Drawdown, Kernzahlen, Robustheit (Monte Carlo |
// Walk-forward | Holdout | Kostenstress). Zeigt nur gespeicherte bzw. auf Knopfdruck aus gespeicherten Trades berechnete Werte.
import { useEffect, useRef, useState, type ReactNode } from "react";
import * as echarts from "echarts";
import { cn } from "@/lib/utils";
import { money, num, pct, type SimulationResult } from "@/lib/backtestingApi";
import { ROBUST_LABEL, type EquitySeries, type RobustStatus, type TradeFigures } from "@/lib/runView";
import { robustnessApi, type McScope, type StoredMonteCarlo } from "@/lib/robustnessApi";
import { Histogram } from "@/components/backtesting/charts";

const C = { key: "#3cf0a0", red: "#f0566a", cyan: "#22b8f0", gold: "#f0c35a", grid: "#14273f", axis: "#6b8399", fg: "#eefcf6", dim: "#a9c3cf", panel: "#0a1a30", line2: "#1d3654" };
const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");
const isoDay = (ms: number) => new Date(ms).toISOString().slice(0, 10);

// ---------------------------------------------------------------------------------------------
// Equity oben, Drawdown darunter – gleiche Zeitachse, gemeinsames Fadenkreuz.
// ---------------------------------------------------------------------------------------------

export interface PeriodStyle { key: string; label: string; color: string }

export function EquityPanel({ series, periods, height = 380, emptyText = "Keine abgeschlossenen Trades – keine Kurve." }: {
  series: EquitySeries; periods?: PeriodStyle[]; height?: number; emptyText?: string;
}) {
  const ref = useRef<HTMLDivElement | null>(null);
  const n = series.t.length;
  useEffect(() => {
    if (!ref.current || n === 0) return;
    const chart = echarts.init(ref.current);
    const styles = periods?.length ? periods : [{ key: "", label: "Equity", color: C.key }];
    // Eine Linie je Zeitraum; der Folgeabschnitt beginnt am letzten Punkt des vorigen (durchgehende Kurve, Farbe = Zeitraum).
    const lines = styles.map((s, si) => {
      const data: [number, number][] = [];
      for (let i = 0; i < n; i++) {
        const mine = !periods?.length || (series.period[i] ?? "") === s.key;
        if (!mine) continue;
        if (periods?.length && i > 0 && (series.period[i - 1] ?? "") !== s.key) data.push([series.t[i - 1], series.equity[i - 1]]);
        data.push([series.t[i], series.equity[i]]);
      }
      return { name: s.label, type: "line", data, showSymbol: false, symbol: "none", lineStyle: { color: s.color, width: 2 }, itemStyle: { color: s.color }, z: 3 + si };
    });
    const bounds: { t: number; label: string }[] = [];
    if (periods?.length) for (let i = 1; i < n; i++) if (series.period[i] !== series.period[i - 1]) bounds.push({ t: series.t[i], label: styles.find((s) => s.key === series.period[i])?.label ?? "" });
    const markLine = bounds.length ? { symbol: "none", silent: true, label: { show: false }, lineStyle: { color: C.dim, type: "dashed", width: 1 },
      data: bounds.map((b) => ({ name: b.label, xAxis: b.t })) } : undefined;
    if (markLine) (lines[0] as any).markLine = markLine;
    const axisLabel = { color: C.axis, fontSize: 10, hideOverlap: true };
    chart.setOption({
      animation: false,
      axisPointer: { link: [{ xAxisIndex: "all" }], lineStyle: { color: C.dim } },
      tooltip: {
        trigger: "axis", backgroundColor: C.panel, borderColor: C.line2, textStyle: { color: C.fg, fontSize: 11 },
        formatter: (ps: any[]) => {
          const t = ps[0]?.value?.[0];
          const i = series.t.indexOf(t);
          if (i < 0) return "";
          return `${new Date(t).toISOString().slice(0, 16).replace("T", " ")} UTC<br/>Trade ${i + 1} von ${n}<br/>Equity ${money(series.equity[i])}<br/>Drawdown ${money(series.drawdown[i])}`;
        },
      },
      legend: periods && periods.length > 1 ? { top: 0, right: 8, textStyle: { color: C.dim, fontSize: 11 }, itemWidth: 14, itemHeight: 2 } : undefined,
      grid: [{ left: 64, right: 16, top: 22, height: "58%" }, { left: 64, right: 16, top: "72%", bottom: 26 }],
      xAxis: [
        { type: "time", gridIndex: 0, axisLabel: { show: false }, axisLine: { lineStyle: { color: C.grid } }, splitLine: { show: true, lineStyle: { color: C.grid, opacity: 0.6 } } },
        { type: "time", gridIndex: 1, axisLabel, axisLine: { lineStyle: { color: C.grid } }, splitLine: { show: true, lineStyle: { color: C.grid, opacity: 0.6 } } },
      ],
      yAxis: [
        { type: "value", gridIndex: 0, scale: true, name: "Netto kumuliert (USD)", nameTextStyle: { color: C.axis, fontSize: 10, align: "left" }, axisLabel, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
        { type: "value", gridIndex: 1, max: 0, name: "Drawdown (USD)", nameTextStyle: { color: C.axis, fontSize: 10, align: "left" }, axisLabel, splitNumber: 2, splitLine: { lineStyle: { color: C.grid, opacity: 0.6 } } },
      ],
      series: [
        ...lines,
        { name: "Drawdown", type: "line", xAxisIndex: 1, yAxisIndex: 1, showSymbol: false, symbol: "none", data: series.t.map((t, i) => [t, series.drawdown[i]]),
          lineStyle: { color: C.red, width: 1.5 }, itemStyle: { color: C.red }, areaStyle: { color: "rgba(240,86,106,0.18)" } },
      ],
    });
    const ro = new ResizeObserver(() => chart.resize());
    ro.observe(ref.current);
    return () => { ro.disconnect(); chart.dispose(); };
  }, [series, periods, n]);
  if (n === 0) return <div className="flex items-center justify-center rounded-lg border border-[var(--line)] bg-[var(--bg-2)] text-[13px] text-[var(--fg-dim)]" style={{ height }}>{emptyText}</div>;
  return <div ref={ref} style={{ height }} className="w-full" data-testid="equity-panel" data-points={n} role="img" aria-label="Equity-Kurve mit Drawdown darunter" />;
}

// ---------------------------------------------------------------------------------------------
// Kernzahlen: vier große Werte, alle weiteren aufklappbar.
// ---------------------------------------------------------------------------------------------

export interface ExtraFigure { label: string; value: ReactNode; hint?: string }

export function KpiPanel({ f, extra = [], netLabel = "Netto nach Kosten", row = false }: { f: TradeFigures; extra?: ExtraFigure[]; netLabel?: string; row?: boolean }) {
  const big = (label: string, value: ReactNode, cls: string, testid: string, hint?: string) => (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2.5" data-testid={testid} title={hint}>
      <div className="text-[12px] text-[var(--fg-dim)]">{label}</div>
      <div className={cn("mono text-[22px] font-semibold leading-tight", cls)}>{value}</div>
    </div>
  );
  const na = <span className="text-[13px] font-normal text-[var(--fg-dim)]">nicht definiert</span>;
  const rows: ExtraFigure[] = [
    { label: "Gebühren", value: f.fees == null ? "nicht im Lauf gespeichert" : money(f.fees) },
    { label: "Erwartungswert je Trade", value: f.expectancy == null ? "–" : money(f.expectancy) },
    { label: "Trefferquote", value: f.winRate == null ? "–" : pct(f.winRate) },
    { label: "Ø Gewinn / Ø Verlust", value: `${f.avgWin == null ? "–" : money(f.avgWin)} / ${f.avgLoss == null ? "–" : money(f.avgLoss)}` },
    { label: "Bruttogewinne / -verluste", value: `${money(f.grossProfit)} / ${money(-f.grossLoss)}` },
    { label: "Längste Gewinnserie", value: `${f.longestWinStreak} Trades` },
    { label: "Längste Verlustserie", value: `${f.longestLossStreak} Trades` },
    { label: "Bester / schlechtester Trade", value: `${f.best == null ? "–" : money(f.best)} / ${f.worst == null ? "–" : money(f.worst)}` },
    ...extra,
  ];
  return (
    <div className="space-y-2" data-testid="kpi-panel">
      <div className={cn("grid grid-cols-2 gap-2", row && "lg:grid-cols-4")}>
        {big(netLabel, money(f.net), tone(f.net), "kpi-net")}
        {big("Max. Drawdown", money(-f.maxDrawdown), f.maxDrawdown > 0 ? "text-[var(--gold)]" : "text-[var(--fg)]", "kpi-dd", "größter Rückgang vom bisherigen Hoch, abgeschlossene Trades")}
        {big("Profit Factor", f.profitFactor == null ? na : num(f.profitFactor, 2), f.profitFactor == null ? "" : f.profitFactor >= 1 ? "text-[var(--key)]" : "text-[var(--red)]", "kpi-pf",
          f.profitFactor == null ? "ohne Verlusttrade nicht definiert" : "Bruttogewinne ÷ Bruttoverluste")}
        {big("Trades", num(f.trades, 0), "text-[var(--fg)]", "kpi-trades")}
      </div>
      <details className="rounded-lg border border-[var(--line)] bg-[var(--bg-2)]" data-testid="kpi-all">
        <summary className="cursor-pointer select-none px-3 py-2 text-[12px] font-medium text-[var(--fg)]">Alle Kennzahlen</summary>
        <dl className="grid grid-cols-1 gap-x-4 gap-y-1 px-3 pb-3 text-[12px] sm:grid-cols-2">
          {rows.map((r) => (
            <div key={r.label} className="flex items-baseline justify-between gap-3 border-t border-[var(--line)] pt-1" title={r.hint}>
              <dt className="text-[var(--fg-dim)]">{r.label}</dt><dd className="mono text-right text-[var(--fg)]">{r.value}</dd>
            </div>
          ))}
        </dl>
      </details>
    </div>
  );
}

/** Übersicht: Kurve links (breit), Kernzahlen rechts. */
export function OverviewGrid({ chart, kpis }: { chart: ReactNode; kpis: ReactNode }) {
  return (
    <div className="grid gap-3 xl:grid-cols-[minmax(0,1fr)_360px]" data-testid="run-overview">
      <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2">{chart}</div>
      <div>{kpis}</div>
    </div>
  );
}

// ---------------------------------------------------------------------------------------------
// Robustheit
// ---------------------------------------------------------------------------------------------

export interface RobustTab { key: "mc" | "wf" | "holdout" | "cost"; status: RobustStatus; reason?: string; content?: ReactNode }
const TAB_LABEL: Record<RobustTab["key"], string> = { mc: "Monte Carlo", wf: "Walk-forward", holdout: "Holdout", cost: "Kostenstress" };
const STATUS_CLS: Record<RobustStatus, string> = {
  result: "bg-[var(--key)]", compute: "bg-[var(--cyan)]", unavailable: "bg-[var(--gold)]", missing: "bg-[var(--fg-faint)]",
};

export function RobustnessPanel({ tabs, initial }: { tabs: RobustTab[]; initial?: RobustTab["key"] }) {
  const first = initial ?? tabs.find((t) => t.status === "result")?.key ?? tabs[0]?.key ?? "mc";
  const [active, setActive] = useState<RobustTab["key"]>(first);
  const tab = tabs.find((t) => t.key === active) ?? tabs[0];
  return (
    <section className="rounded-lg border border-[var(--line-2)] bg-[var(--panel)]" data-testid="robustness" id="robustheit">
      <div className="flex flex-wrap items-center gap-3 border-b border-[var(--line)] px-3 pt-2">
        <h3 className="pb-2 text-[15px] font-semibold text-[var(--fg)]">Robustheit</h3>
        <div role="tablist" aria-label="Robustheit" className="flex flex-wrap gap-1">
          {tabs.map((t) => (
            <button key={t.key} role="tab" aria-selected={t.key === active} onClick={() => setActive(t.key)} data-testid={`robust-tab-${t.key}`} data-status={t.status}
              className={cn("flex items-center gap-2 rounded-t-md border-b-2 px-3 py-2 text-[13px] transition-colors duration-150 motion-reduce:transition-none",
                t.key === active ? "border-[var(--cyan)] font-semibold text-[var(--fg)]" : "border-transparent text-[var(--fg-dim)] hover:text-[var(--fg)]")}>
              <span className={cn("h-2 w-2 rounded-full", STATUS_CLS[t.status])} aria-hidden />
              {TAB_LABEL[t.key]}
            </button>
          ))}
        </div>
      </div>
      {tab && (
        <div className="p-3" role="tabpanel" data-testid={`robust-panel-${tab.key}`} data-status={tab.status}>
          {tab.status !== "result" && tab.status !== "compute" && (
            <p className="text-[13px] text-[var(--fg)]"><span className="font-semibold">{ROBUST_LABEL[tab.status]}:</span> {tab.reason}</p>
          )}
          {tab.content}
        </div>
      )}
    </section>
  );
}

/** Monte-Carlo-Verteilungen eines Verfahrens: Endnetto und Max. Drawdown, Originallauf als Referenz. */
export function McView({ m, originalNet, originalDd, refWhat = "Originallauf" }: { m: SimulationResult; originalNet: number | null; originalDd: number | null; refWhat?: string }) {
  if (m.unavailableReason) return <p className="text-[13px] text-[var(--fg)]">Für dieses Verfahren nicht möglich: {m.unavailableReason}</p>;
  const flat = (d: SimulationResult["finalNet"]) => !!d && d.max - d.min < 0.005;
  const block = (d: SimulationResult["finalNet"], title: string, xLabel: string, ref: number | null, color: string, testid: string, note?: string) => !d || flat(d) ? null : (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--bg-2)] p-2" data-testid={testid}>
      <div className="flex items-baseline justify-between gap-2"><div className="text-[13px] font-semibold text-[var(--fg)]">{title}</div>
        <div className="mono text-[11px] text-[var(--fg-dim)]">P5 {money(d.p5, 0)} · Median {money(d.median, 0)} · P95 {money(d.p95, 0)}</div></div>
      <div className="mx-auto max-w-[520px]"><Histogram bins={d.histogram} min={d.histogramMin} max={d.histogramMax} p5={d.p5} median={d.median} p95={d.p95} reference={ref} referenceLabel="Lauf"
        ariaLabel={`${title}: Verteilung über ${m.iterations} Pfade`} color={color} /></div>
      <div className="flex justify-between text-[11px] text-[var(--fg-dim)]"><span>x: {xLabel}</span><span>Balkenhöhe: Anzahl Pfade (von {num(m.iterations, 0)})</span></div>
      {ref != null && <div className="text-[11px] text-[var(--gold)]">Gold = {refWhat} {money(ref)}</div>}
      {note && <div className="text-[11px] text-[var(--fg-dim)]">{note}</div>}
    </div>
  );
  return (
    <div className="space-y-2">
      <p className="text-[12px] text-[var(--fg-dim)]">{m.question} · {num(m.observations, 0)} {m.observationUnit} · {num(m.iterations, 0)} Pfade · Seed {m.seed}
        {m.shareLossPaths != null && !flat(m.finalNet) && <> · <span className="text-[var(--fg)]">Anteil Verlustpfade {pct(m.shareLossPaths)}</span></>}</p>
      {flat(m.finalNet) && (
        <p className="text-[13px] text-[var(--fg)]" data-testid="mc-final" data-degenerate="true">
          Endnetto in allen {num(m.iterations, 0)} Pfaden <span className="mono font-semibold">{money(m.finalNet!.median)}</span>
          <span className="text-[var(--fg-dim)]"> – Umordnen ändert die Summe nicht; aussagekräftig ist hier nur der Drawdown.</span></p>
      )}
      <div className={cn("grid gap-2", !flat(m.finalNet) && !flat(m.maxDrawdown) && "lg:grid-cols-2")}>
        {block(m.finalNet, "Endnetto", "Endnetto nach Kosten (USD)", originalNet, C.cyan, "mc-final")}
        {block(m.maxDrawdown, "Max. Drawdown", "Max. Drawdown (USD)", originalDd, C.red, "mc-dd")}
      </div>
    </div>
  );
}

/** Verfahrenswahl + Verteilung. */
export function McMethods({ methods, originalNet, originalDd, header, refWhat }: { methods: SimulationResult[]; originalNet: number | null; originalDd: number | null; header?: ReactNode; refWhat?: string }) {
  const [k, setK] = useState(methods[0]?.key);
  const m = methods.find((x) => x.key === k) ?? methods[0];
  if (!m) return null;
  return (
    <div className="space-y-2" data-testid="mc-view">
      {header}
      {methods.length > 1 && (
        <div className="flex flex-wrap gap-1" role="radiogroup" aria-label="Verfahren">
          {methods.map((x) => (
            <button key={x.key} role="radio" aria-checked={x.key === m.key} onClick={() => setK(x.key)} data-testid={`mc-method-${x.key}`}
              className={cn("rounded-md border px-2.5 py-1 text-[12px]", x.key === m.key ? "border-[var(--cyan)] text-[var(--fg)]" : "border-[var(--line-2)] text-[var(--fg-dim)] hover:text-[var(--fg)]")}>
              {x.title}
            </button>
          ))}
        </div>
      )}
      <McView m={m} originalNet={originalNet} originalDd={originalDd} refWhat={refWhat} />
    </div>
  );
}

/** Monte Carlo auf gespeicherten Trades: vorhandenes Ergebnis laden, sonst „Berechnen“. Hält den Ladezustand selbst. */
export function useMonteCarlo(scope: McScope | null) {
  const key = scope ? JSON.stringify(scope) : "";
  const [state, setState] = useState<{ res: StoredMonteCarlo | null; loading: boolean; busy: boolean; err: string | null }>({ res: null, loading: !!scope, busy: false, err: null });
  useEffect(() => {
    if (!scope) { setState({ res: null, loading: false, busy: false, err: null }); return; }
    const ac = new AbortController();
    setState({ res: null, loading: true, busy: false, err: null });
    robustnessApi.monteCarlo(scope, ac.signal).then((res) => setState({ res, loading: false, busy: false, err: null }))
      .catch((e) => !ac.signal.aborted && setState({ res: null, loading: false, busy: false, err: String(e?.message ?? e) }));
    return () => ac.abort();
  }, [key]); // eslint-disable-line react-hooks/exhaustive-deps
  const compute = () => {
    if (!scope) return;
    setState((s) => ({ ...s, busy: true, err: null }));
    robustnessApi.computeMonteCarlo(scope).then((res) => setState({ res, loading: false, busy: false, err: null }))
      .catch((e) => setState((s) => ({ ...s, busy: false, err: String(e?.message ?? e) })));
  };
  return { ...state, compute };
}

export function MonteCarloContent({ mc, trades, scope, refWhat }: { mc: ReturnType<typeof useMonteCarlo>; trades: number; scope?: string; refWhat?: string }) {
  if (mc.loading) return <p className="text-[13px] text-[var(--fg-dim)]">Lade gespeichertes Ergebnis …</p>;
  if (mc.res) return (
    <McMethods methods={mc.res.methods} originalNet={mc.res.originalNet} originalDd={mc.res.originalMaxDrawdown} refWhat={refWhat}
      header={<p className="text-[12px] text-[var(--fg-dim)]">{scope && <span className="font-semibold text-[var(--fg)]">{scope} · </span>}Berechnet {mc.res.createdUtc.slice(0, 16).replace("T", " ")} UTC aus {num(mc.res.trades, 0)} gespeicherten Netto-Trades{mc.res.notes[0] ? ` · ${mc.res.notes[0]}` : ""}</p>} />
  );
  return (
    <div className="flex flex-wrap items-center gap-3">
      <p className="text-[13px] text-[var(--fg)]">Noch nicht berechnet. Grundlage: {scope ? `${scope}, ` : ""}{num(trades, 0)} gespeicherte Netto-Trades (Umordnung und Bootstrap, je 5 000 Pfade).</p>
      <button onClick={mc.compute} disabled={mc.busy} data-testid="mc-compute" className="h-9 rounded-md bg-grad-brand px-4 text-[13px] font-semibold text-[var(--bg)] disabled:opacity-50">
        {mc.busy ? "Berechne …" : "Berechnen"}
      </button>
      {mc.err && <p className="w-full text-[12px] text-[var(--red)]">{mc.err}</p>}
    </div>
  );
}

/** Waagerechte Balken für positive/negative Werte mit Nulllinie (Walk-forward-Fenster, Kostenszenarien, Entwicklung vs. Schluss). */
export interface BarRow { label: string; value: number | null; sub?: string; color?: string; missing?: string }
export function HBars({ rows, title, xLabel = "Netto nach Kosten (USD)", testid }: { rows: BarRow[]; title?: string; xLabel?: string; testid?: string }) {
  const vals = rows.map((r) => r.value).filter((v): v is number => v != null);
  const maxAbs = Math.max(1, ...vals.map(Math.abs));
  const hasNeg = vals.some((v) => v < 0), hasPos = vals.some((v) => v > 0);
  const zero = hasNeg && hasPos ? 50 : hasNeg ? 100 : 0;
  const span = hasNeg && hasPos ? 50 : 100;
  return (
    <div className="space-y-1" data-testid={testid}>
      {title && <div className="text-[13px] font-semibold text-[var(--fg)]">{title}</div>}
      {rows.map((r, i) => {
        const w = r.value == null ? 0 : (Math.abs(r.value) / maxAbs) * span;
        const left = r.value == null || r.value >= 0 ? zero : zero - w;
        return (
          <div key={i} className="grid grid-cols-[minmax(180px,340px)_minmax(0,1fr)_96px] items-center gap-2 text-[12px]" data-testid={testid ? `${testid}-row` : undefined}>
            <div className="truncate text-[var(--fg)]" title={r.sub ? `${r.label} · ${r.sub}` : r.label}>{r.label}{r.sub && <span className="ml-1 text-[11px] text-[var(--fg-dim)]">{r.sub}</span>}</div>
            <div className="relative h-4 rounded-sm bg-[var(--bg-2)]">
              <div className="absolute top-0 h-4 w-px bg-[var(--line-2)]" style={{ left: `${zero}%` }} />
              {r.value != null && <div className="absolute top-0.5 h-3 rounded-sm" style={{ left: `${left}%`, width: `${Math.max(0.5, w)}%`, background: r.color ?? (r.value >= 0 ? C.key : C.red) }} />}
            </div>
            <div className={cn("mono text-right", r.value == null ? "text-[var(--fg-dim)]" : tone(r.value))}>{r.value == null ? (r.missing ?? "kein Ergebnis") : money(r.value)}</div>
          </div>
        );
      })}
      <div className="grid grid-cols-[minmax(180px,340px)_minmax(0,1fr)_96px] gap-2 text-[11px] text-[var(--fg-dim)]"><span /><span>x: {xLabel} · Strich = 0</span><span /></div>
    </div>
  );
}

/** Zeitleiste Entwicklung | Holdout (reserviert) – deutlich verschiedene Farben/Muster. */
export function HoldoutTimeline({ from, devTo, holdFrom, holdTo, devLabel = "Entwicklung (Backtest)", holdLabel = "Holdout – reserviert, im Lauf nicht verwendet" }: {
  from: number; devTo: number; holdFrom: number; holdTo: number; devLabel?: string; holdLabel?: string;
}) {
  const total = Math.max(1, holdTo - from);
  const devW = ((devTo - from) / total) * 100;
  return (
    <div className="space-y-1" data-testid="holdout-timeline">
      <div className="flex h-8 overflow-hidden rounded-md border border-[var(--line-2)]">
        <div className="flex items-center px-2 text-[11px] font-semibold text-[var(--bg)]" style={{ width: `${devW}%`, background: C.cyan }}>{devLabel}</div>
        <div className="flex items-center px-2 text-[11px] font-semibold text-[var(--bg)]" style={{ width: `${100 - devW}%`, background: `repeating-linear-gradient(135deg, ${C.gold}, ${C.gold} 6px, #c99d3f 6px, #c99d3f 10px)` }}>{holdLabel}</div>
      </div>
      <div className="flex justify-between mono text-[11px] text-[var(--fg-dim)]"><span>{isoDay(from)}</span><span>{isoDay(holdFrom)}</span><span>{isoDay(holdTo)}</span></div>
    </div>
  );
}
