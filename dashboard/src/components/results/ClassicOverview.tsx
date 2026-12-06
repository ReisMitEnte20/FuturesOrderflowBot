// Ergebnisse eines Backtest-Berichts (Kerzen-/Tick-Bar-Lauf mit eingebauten Prüfungen): Equity + Drawdown, Kernzahlen, Robustheit.
// Alle Werte stammen aus dem gespeicherten Bericht (Abschnitte 02–08); nichts wird hier simuliert.
import { useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { day, money, num, type OosVariant, type ReportRun } from "@/lib/backtestingApi";
import { equitySeries, tradeFigures } from "@/lib/runView";
import { EquityPanel, HBars, HoldoutTimeline, KpiPanel, McMethods, OverviewGrid, RobustnessPanel, type ExtraFigure, type RobustTab } from "./RunResults";

const STEP_REASON = (run: ReportRun, key: string) => {
  const s = run.steps.find((x) => x.key === key);
  return s ? `${s.status === "Completed" ? "" : s.status + ": "}${s.reason ?? "im Bericht ohne Ergebnis"}` : "Dieser Bericht enthält den Schritt nicht.";
};

export function ClassicOverview({ run, onHoldout }: { run: ReportRun; onHoldout: () => void }) {
  const rep = run.report!;
  const rows = rep.trades?.trades ?? [];
  const closed = useMemo(() => rows.map((r) => ({ t: r.exitT, net: r.net, fees: r.fees })), [rows]);
  const series = useMemo(() => equitySeries(closed), [closed]);
  const fig = useMemo(() => tradeFigures(closed), [closed]);
  const metric = (k: string) => rep.risk?.metrics.find((m) => m.key === k);
  const extra: ExtraFigure[] = [
    ...[["sharpe", "Sharpe"], ["sortino", "Sortino"], ["calmar", "Calmar"]].map(([k, l]) => {
      const m = metric(k);
      return { label: l, value: m?.value != null ? num(m.value, 2) : "nicht berechenbar", hint: m ? (m.value != null ? `${m.method} · n = ${m.sampleSize}` : m.unavailableReason ?? undefined) : "nicht im Bericht" };
    }),
  ];
  const oosFig = rep.overview.figures.find((f) => f.key === "oos");
  if (oosFig?.value != null) extra.unshift({ label: "Netto auf Walk-forward-Testdaten", value: money(oosFig.value), hint: oosFig.basis });

  const tabs: RobustTab[] = [mcTab(run), wfTab(run), holdoutTab(run, onHoldout), costTab(run)];
  return (
    <div className="space-y-3">
      <OverviewGrid chart={<EquityPanel series={series} />} kpis={<KpiPanel f={fig} extra={extra} />} />
      <RobustnessPanel tabs={tabs} />
    </div>
  );
}

function mcTab(run: ReportRun): RobustTab {
  const sim = run.report?.simulation;
  const ok = (sim?.methods ?? []).filter((m) => !m.unavailableReason);
  if (!sim || ok.length === 0) return { key: "mc", status: "unavailable", reason: STEP_REASON(run, "simulation") };
  // Referenz = Originalwert DERSELBEN Trades, die simuliert wurden: ganzer Lauf oder die Walk-forward-Testtrades der Hauptvariante.
  const st = run.report?.result?.stats;
  const obs = sim.methods.find((m) => !m.unavailableReason && m.observationUnit !== "Handelstage")?.observations ?? sim.methods[0]?.observations ?? -1;
  const oos = run.report?.oos;
  const prim = oos?.variants.find((v) => v.key === oos.primaryVariant);
  const ref = obs === (run.report?.trades?.trades.length ?? -2) ? { net: st?.netPnL ?? null, dd: run.report?.equity?.closedTrades.maxDrawdown ?? null, what: "ganzer Lauf" }
    : prim && obs === prim.oosTrades ? { net: prim.oosNet, dd: prim.oosMaxDrawdown, what: `${prim.label}, Testfenster` } : null;
  return {
    key: "mc", status: "result",
    content: <McMethods methods={sim.methods} originalNet={ref?.net ?? null} originalDd={ref?.dd ?? null}
      header={<p className="text-[12px] text-[var(--fg-dim)]">Grundlage: {sim.basis}{ref ? ` · Gold = Original (${ref.what})` : " · keine Referenzlinie: Originalwert dieser Trade-Auswahl nicht im Bericht"}</p>} />,
  };
}

function wfTab(run: ReportRun): RobustTab {
  const oos = run.report?.oos;
  const variants = (oos?.variants ?? []).filter((v) => v.folds.length > 0);
  if (!oos || variants.length === 0) return { key: "wf", status: "unavailable", reason: oos?.variants?.[0]?.reason ?? STEP_REASON(run, "oos") };
  return { key: "wf", status: "result", content: <WfView variants={variants} primary={oos.primaryVariant ?? null} /> };
}

function WfView({ variants, primary }: { variants: OosVariant[]; primary: string | null }) {
  const [k, setK] = useState(primary ?? variants[0]?.key);
  const v = variants.find((x) => x.key === k) ?? variants[0];
  return (
    <div className="space-y-2" data-testid="wf-view">
      {variants.length > 1 && (
        <div className="flex flex-wrap gap-1">
          {variants.map((x) => (
            <button key={x.key} onClick={() => setK(x.key)} className={cn("rounded-md border px-2.5 py-1 text-[12px]", x.key === v.key ? "border-[var(--cyan)] text-[var(--fg)]" : "border-[var(--line-2)] text-[var(--fg-dim)]")}>{x.label}</button>
          ))}
        </div>
      )}
      <p className="text-[12px] text-[var(--fg)]">Summe der Testfenster <span className={cn("mono font-semibold", v.oosNet >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{money(v.oosNet)}</span> aus {v.oosTrades} Trades ·
        Basisparameter auf denselben Sessions <span className="mono">{money(v.baseNetSameSessions)}</span></p>
      <HBars testid="wf-bars" xLabel="Netto im Testfenster nach Kosten (USD); Parameter nur im Training gewählt" rows={v.folds.map((f) => ({
        label: `Fenster ${f.index + 1} · ${day(f.testFromT)} – ${day(f.testToT)}`, sub: `${f.testTrades} Trades`, value: f.testNet ?? null, missing: f.note ?? "kein Ergebnis",
      }))} />
    </div>
  );
}

function holdoutTab(run: ReportRun, onHoldout: () => void): RobustTab {
  const p = run.report?.provenance;
  const t = (s?: string | null) => (s ? Date.parse(s) : NaN);
  const from = t(p?.dataFrom), devTo = t(p?.developmentTo), hFrom = t(p?.holdoutFrom), hTo = t(p?.holdoutTo);
  if (!p?.holdoutFrom || [from, devTo, hFrom, hTo].some((x) => !Number.isFinite(x)))
    return { key: "holdout", status: "unavailable", reason: "Dieser Lauf hat keinen Holdout reserviert (ganzer Zeitraum im Backtest)." };
  return {
    key: "holdout", status: "compute",
    content: (
      <div className="space-y-2">
        <HoldoutTimeline from={from} devTo={devTo} holdFrom={hFrom} holdTo={hTo} />
        <div className="flex flex-wrap items-center gap-3">
          <p className="text-[13px] text-[var(--fg)]">Der Holdout ist reserviert und in diesem Bericht nicht ausgewertet. Die Schlussprüfung ist bewusst einmalig.</p>
          <button onClick={onHoldout} data-testid="holdout-open" className="h-9 rounded-md border border-[var(--gold)] px-4 text-[13px] font-semibold text-[var(--gold)]">Schlussprüfung öffnen</button>
        </div>
      </div>
    ),
  };
}

function costTab(run: ReportRun): RobustTab {
  const c = run.report?.costs;
  const scen = c?.breakeven.scenarios ?? [];
  const grid = (c?.costGrid?.cells ?? []).filter((x) => x.feeMultiplier === 1 && x.delayBars === 0).sort((a, b) => a.slippageMultiplier - b.slippageMultiplier);
  const tick = run.report?.oos?.tickStress;
  const tickRows = tick?.status === "Completed" ? tick.rows : [];
  if (scen.length === 0 && grid.length === 0 && tickRows.length === 0) return { key: "cost", status: "unavailable", reason: STEP_REASON(run, "costs") };
  return {
    key: "cost", status: "result",
    content: (
      <div className="grid gap-4 lg:grid-cols-2" data-testid="cost-view">
        {scen.length > 0 && <HBars testid="cost-scen" title="Kostenszenarien auf allen Trades" rows={scen.map((s) => ({ label: s.label, value: s.net, sub: s.hypothetical ? "" : "Basis" }))} />}
        {grid.length > 0 && <HBars testid="cost-slip" title="Höhere Slippage (Gebühren unverändert)" rows={grid.map((g) => ({ label: `Slippage ×${num(g.slippageMultiplier, 1)}`, value: g.value, sub: `${g.tradeCount} Trades` }))} />}
        {tickRows.length > 0 && <HBars testid="cost-tick" title={`Tick-Ausführung (${tick?.variant ?? "Walk-forward"})`} rows={tickRows.map((r) => ({ label: r.label, value: r.value, sub: r.assumption }))} />}
      </div>
    ),
  };
}
