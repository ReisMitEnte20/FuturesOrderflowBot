// Ergebnisse für Tick-Läufe (Multi-Timeframe) und Session-Läufe: Equity + Drawdown, Kernzahlen, Robustheit.
// Monte Carlo rechnet auf den gespeicherten Netto-Trades; Kostenstress vergleicht Läufe mit identischer Anfrage und anderer Slippage.
import { useEffect, useMemo, useState } from "react";
import { money } from "@/lib/backtestingApi";
import { equitySeries, tradeFigures } from "@/lib/runView";
import { mtfApi, type MtfRunResult } from "@/lib/mtfApi";
import type { SessionRunResult } from "@/lib/sessionsApi";
import { EquityPanel, HBars, KpiPanel, MonteCarloContent, OverviewGrid, RobustnessPanel, useMonteCarlo, type RobustTab } from "./RunResults";

const NO_RATIO = "nur im Backtest-Bericht berechnet (Tages-Renditen über viele Handelstage)";

export function MtfOverview({ run }: { run: MtfRunResult }) {
  const closed = useMemo(() => run.trades.map((t) => ({ t: Date.parse(t.exitTimeUtc), net: t.netPnL, fees: t.fees })), [run]);
  const series = useMemo(() => equitySeries(closed), [closed]);
  const fig = useMemo(() => tradeFigures(closed), [closed]);
  const mc = useMonteCarlo(run.trades.length >= 2 ? { kind: "mtf", runId: run.runId } : null);
  const cost = useCostSiblings(run);
  const tabs: RobustTab[] = [
    run.trades.length < 2 ? { key: "mc", status: "unavailable", reason: `Nur ${run.trades.length} Trade(s) – für eine Verteilung sind mindestens 2 nötig.` }
      : { key: "mc", status: mc.res ? "result" : "compute", content: <MonteCarloContent mc={mc} trades={run.trades.length} /> },
    { key: "wf", status: "missing", reason: "Walk-forward ist im Projekt nur für Backtest-Berichte (Kerzen/Tick-Bars mit Parametergitter) umgesetzt – für Tick-Läufe (Multi-Timeframe) nicht." },
    { key: "holdout", status: "missing", reason: "Tick-Läufe reservieren keinen Holdout; die Trennung Entwicklung/Schluss gibt es im Projekt nur für Backtest-Berichte und die Strategiesuche." },
    cost.tab,
  ];
  return (
    <div className="space-y-3">
      <OverviewGrid chart={<EquityPanel series={series} />} kpis={<KpiPanel f={fig} extra={[
        { label: "Brutto vor Kosten", value: money(run.grossPnL) },
        { label: "Kostenannahme", value: `${money(run.feePerSide)} je Seite · ${run.slippageTicks} Tick Slippage` },
        { label: "Position am Ende", value: run.openValuation ? `${run.finalPosition} (offen ${money(run.openValuation)}, nicht gebucht)` : run.finalPosition },
        { label: "Sharpe / Sortino / Calmar", value: "nicht berechnet", hint: NO_RATIO },
      ]} />} />
      <RobustnessPanel tabs={tabs} initial={mc.res ? "mc" : undefined} />
    </div>
  );
}

/** Läufe mit identischer Anfrage (bis auf die Slippage) – gespeicherte Kostenstress-Paare; sonst auf Knopfdruck +1 Tick rechnen. */
function useCostSiblings(run: MtfRunResult): { tab: RobustTab } {
  const [sibs, setSibs] = useState<MtfRunResult[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const [n, setN] = useState(0);
  const sig = (r: MtfRunResult) => JSON.stringify({ ...r.request, slippageTicks: null });
  useEffect(() => {
    let stop = false;
    setSibs(null);
    mtfApi.runs().then(async (idx) => {
      const cands = idx.filter((x) => x.runId !== run.runId && x.status === "Completed" && x.strategy === run.strategy && x.dataset === (run.dataCheck?.label ?? null));
      const got = await Promise.all(cands.slice(0, 12).map((x) => mtfApi.get(x.runId).catch(() => null)));
      if (!stop) setSibs(got.filter((r): r is MtfRunResult => !!r && sig(r) === sig(run) && r.slippageTicks !== run.slippageTicks));
    }).catch(() => !stop && setSibs([]));
    return () => { stop = true; };
  }, [run.runId, n]); // eslint-disable-line react-hooks/exhaustive-deps
  const compute = () => {
    setBusy(true); setErr(null);
    mtfApi.run({ ...run.request, slippageTicks: run.slippageTicks + 1 }).then(() => { setBusy(false); setN((x) => x + 1); })
      .catch((e) => { setBusy(false); setErr(String(e?.message ?? e)); });
  };
  if (sibs == null) return { tab: { key: "cost", status: "compute", content: <p className="text-[13px] text-[var(--fg-dim)]">Suche gespeicherte Läufe mit anderer Slippage …</p> } };
  const bySlip = new Map<number, MtfRunResult>();
  for (const r of [run, ...sibs]) if (!bySlip.has(r.slippageTicks) || r === run) bySlip.set(r.slippageTicks, r);
  const rows = [...bySlip.values()].sort((a, b) => a.slippageTicks - b.slippageTicks);
  const button = (
    <div className="flex flex-wrap items-center gap-3">
      <button onClick={compute} disabled={busy} data-testid="cost-compute" className="h-9 rounded-md bg-grad-brand px-4 text-[13px] font-semibold text-[var(--bg)] disabled:opacity-50">
        {busy ? "Rechne …" : `Berechnen: gleicher Lauf mit ${run.slippageTicks + 1} Tick Slippage`}</button>
      {err && <span className="text-[12px] text-[var(--red)]">{err}</span>}
    </div>
  );
  if (rows.length < 2) return { tab: { key: "cost", status: "compute", content: (
    <div className="space-y-2"><p className="text-[13px] text-[var(--fg)]">Kein gespeicherter Lauf mit gleicher Anfrage und anderer Slippage. Dieser Lauf: {run.slippageTicks} Tick je Fill, Netto {money(run.netPnL)}.</p>{button}</div>) } };
  return { tab: { key: "cost", status: "result", content: (
    <div className="space-y-3" data-testid="cost-view">
      <HBars testid="cost-slip" title="Gleicher Lauf, höhere Slippage je Fill" rows={rows.map((r) => ({
        label: `${r.slippageTicks} Tick Slippage${r.runId === run.runId ? " (dieser Lauf)" : ""}`, sub: `${r.trades.length} Trades`, value: r.netPnL,
      }))} />
      <p className="text-[12px] text-[var(--fg-dim)]">Veränderung je zusätzlichem Tick: {money((rows[rows.length - 1].netPnL - rows[0].netPnL) / Math.max(1, rows[rows.length - 1].slippageTicks - rows[0].slippageTicks))} · Läufe {rows.map((r) => r.runId).join(", ")}</p>
      {!bySlip.has(run.slippageTicks + 1) && button}
    </div>) } };
}

export function SessionOverview({ run }: { run: SessionRunResult }) {
  const closed = useMemo(() => run.trades.map((t) => ({ t: Date.parse(t.exitTimeUtc), net: t.netPnL, fees: t.fees })), [run]);
  const series = useMemo(() => equitySeries(closed), [closed]);
  const fig = useMemo(() => tradeFigures(closed), [closed]);
  const mc = useMonteCarlo(run.trades.length >= 2 ? { kind: "session", runId: run.runId } : null);
  const tabs: RobustTab[] = [
    run.trades.length < 2 ? { key: "mc", status: "unavailable", reason: `Nur ${run.trades.length} Trade(s) – für eine Verteilung sind mindestens 2 nötig.` }
      : { key: "mc", status: mc.res ? "result" : "compute", content: <MonteCarloContent mc={mc} trades={run.trades.length} /> },
    { key: "wf", status: "missing", reason: "Walk-forward ist für Session-Läufe (London + New York auf Aufnahmen) im Projekt nicht umgesetzt." },
    { key: "holdout", status: "missing", reason: "Session-Läufe reservieren keinen Holdout." },
    { key: "cost", status: "missing", reason: `Kostenstress ist für Session-Läufe nicht umgesetzt; der Lauf rechnet fest mit ${money(run.feePerSide)} je Seite und ${run.slippageTicks} Tick Slippage.` },
  ];
  return (
    <div className="space-y-3">
      <OverviewGrid chart={<EquityPanel series={series} />} kpis={<KpiPanel f={fig} extra={[
        { label: "Kostenannahme", value: `${money(run.feePerSide)} je Seite · ${run.slippageTicks} Tick Slippage` },
        { label: "Sharpe / Sortino / Calmar", value: "nicht berechnet", hint: NO_RATIO },
      ]} />} />
      <RobustnessPanel tabs={tabs} initial={mc.res ? "mc" : undefined} />
    </div>
  );
}
