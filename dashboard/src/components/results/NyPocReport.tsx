// Ergebnisseite NY POC REACTION V1: Übersicht (KPIs, Equity + Drawdown, Monate, Kalender, Teilgruppen, Kennzahlen, Rekonstruktion, Risiko,
// frische Daten) | Monte Carlo | Robustheit | Journal. Teilgruppen nur zur Analyse – keine Auswahl. Nur gespeicherte Simulationswerte.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { NYPOC_SESSION_LABEL, equityOf, nypocApi, type NyPocMetrics, type NyPocRun, type NyPocRunSummary, type NyPocTrade } from "@/lib/nypocApi";
import { EquityPanel } from "./RunResults";
import { Histogram } from "@/components/backtesting/charts";
import { DayCalendar, McFan, MonthHeatmap } from "./nypocCharts";

export type NyPocTab = "overview" | "mc" | "robust" | "journal";
export const NYPOC_TABS: { key: NyPocTab; label: string }[] = [
  { key: "overview", label: "Übersicht" }, { key: "mc", label: "Monte Carlo" }, { key: "robust", label: "Robustheit" }, { key: "journal", label: "Journal" },
];
const RESEARCH_NET = 4117.12;
const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");
const deDay = (d: string | null | undefined) => (d ? d.split("-").reverse().join(".") : "–");
const sessLabel = (s: string) => (s === "NewYork" ? "New York" : s);

type Subset = "all" | "London" | "NewYork" | "Long" | "Short" | "A" | "B";
const SUBSETS: { key: Subset; label: string; f: (t: NyPocTrade) => boolean }[] = [
  { key: "all", label: "Konto gesamt", f: () => true },
  { key: "London", label: "London", f: (t) => t.session === "London" }, { key: "NewYork", label: "New York", f: (t) => t.session === "NewYork" },
  { key: "Long", label: "Long", f: (t) => t.side === "Long" }, { key: "Short", label: "Short", f: (t) => t.side === "Short" },
  { key: "A", label: "Setup A", f: (t) => t.setup === "A" }, { key: "B", label: "Setup B", f: (t) => t.setup === "B" },
];

export function NyPocReport({ runId, tab, onTab, onBack, onReplay, onOpenRun }: {
  runId: string; tab: NyPocTab; onTab: (t: NyPocTab) => void; onBack: () => void; onReplay: (rid: number) => void; onOpenRun: (id: string) => void;
}) {
  const [run, setRun] = useState<NyPocRun | null>(null);
  const [runs, setRuns] = useState<NyPocRunSummary[]>([]);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setRun(null); setErr(null);
    nypocApi.run(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    nypocApi.runs(ac.signal).then(setRuns).catch(() => setRuns([]));
    return () => ac.abort();
  }, [runId]);
  if (err) return <Frame onBack={onBack}><p className="text-[13px] text-[var(--red)]" role="alert">{err}</p></Frame>;
  if (!run) return <Frame onBack={onBack}><div className="h-[420px] animate-pulse rounded-lg bg-[var(--panel)]" /></Frame>;
  const sorted = [...run.trades].sort((a, b) => a.net - b.net);
  const worst = sorted[0], best = sorted[sorted.length - 1];
  return (
    <Frame onBack={onBack}>
      <header className="flex flex-wrap items-center gap-x-3 gap-y-1.5 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="nypoc-head">
        <span className="text-[16px] font-semibold text-[var(--fg)]">{run.strategy}</span>
        <Chip>{NYPOC_SESSION_LABEL[run.sessions]}</Chip>
        <Chip>{deDay(run.from)} – {deDay(run.to)}</Chip>
        <Chip>1 MNQ · max. 1 Position · 2R</Chip>
        <Chip>{money(run.feePerSide)} USD/Seite · {run.slippageTicks} Tick</Chip>
        <Chip tone="gold" title={`Regeln: ${run.rulesDoc}`}>eingefroren {deDay(run.frozenAt)}</Chip>
        {run.risk && <Chip tone="gold">Risiko-Szenario (Simulation)</Chip>}
        <span className="ml-auto flex gap-1.5">
          {best && <button onClick={() => onReplay(best.reactionId)} data-testid="nypoc-best" className="h-8 rounded-md border border-[var(--key)] px-2.5 text-[12px] text-[var(--key)] hover:bg-[var(--panel-3)]">Bester Trade {money(best.net, 0)} ▸</button>}
          {worst && <button onClick={() => onReplay(worst.reactionId)} data-testid="nypoc-worst" className="h-8 rounded-md border border-[var(--red)] px-2.5 text-[12px] text-[var(--red)] hover:bg-[var(--panel-3)]">Schlechtester {money(worst.net, 0)} ▸</button>}
        </span>
      </header>
      <nav role="tablist" className="flex gap-1" data-testid="nypoc-tabs">
        {NYPOC_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={tab === t.key} onClick={() => onTab(t.key)} data-testid={`nypoc-tab-${t.key}`}
            className={cn("h-8 rounded-md px-4 text-[13px] transition-colors duration-150", tab === t.key ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)] ring-1 ring-[var(--cyan)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </nav>
      <div key={tab} className="report-fade space-y-3">
        {tab === "overview" && <Overview run={run} runs={runs} onReplay={onReplay} onOpenRun={onOpenRun} />}
        {tab === "mc" && <MonteCarloTab run={run} />}
        {tab === "robust" && <RobustTab run={run} />}
        {tab === "journal" && <Journal trades={run.risk ? run.risk.trades : run.trades} onReplay={onReplay} risk={!!run.risk} />}
      </div>
    </Frame>
  );
}

function Frame({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-3" data-testid="nypoc-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="nypoc-back">← Alle Ergebnisse</button>
      {children}
    </div>
  );
}
function Chip({ children, tone: t, title }: { children: React.ReactNode; tone?: "gold"; title?: string }) {
  return <span title={title} className={cn("rounded-full border px-2 py-0.5 text-[11px]", t === "gold" ? "border-[var(--gold)] text-[var(--gold)]" : "border-[var(--line-2)] text-[var(--fg-dim)]")}>{children}</span>;
}
function Card({ title, right, children, className, testid }: { title?: React.ReactNode; right?: React.ReactNode; children: React.ReactNode; className?: string; testid?: string }) {
  return (
    <section className={cn("rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3", className)} data-testid={testid}>
      {(title || right) && <div className="mb-2 flex flex-wrap items-center gap-2"><h3 className="text-[13px] font-semibold text-[var(--fg)]">{title}</h3>{right && <div className="ml-auto">{right}</div>}</div>}
      {children}
    </section>
  );
}
function Tile({ label, value, cls, sub, testid }: { label: string; value: React.ReactNode; cls?: string; sub?: React.ReactNode; testid?: string }) {
  return (
    <div className="nyp-tile rounded-lg border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2" data-testid={testid}>
      <div className="text-[11px] text-[var(--fg-dim)]">{label}</div>
      <div className={cn("mono text-[20px] font-semibold leading-tight", cls ?? "text-[var(--fg)]")}>{value}</div>
      {sub && <div className="text-[11px] text-[var(--fg-dim)]">{sub}</div>}
    </div>
  );
}

// =============================================================================================
// Übersicht
// =============================================================================================

function Overview({ run, runs, onReplay, onOpenRun }: { run: NyPocRun; runs: NyPocRunSummary[]; onReplay: (rid: number) => void; onOpenRun: (id: string) => void }) {
  const m = run.risk ? run.risk.metrics : run.metrics;
  const trades = run.risk ? run.risk.trades : run.trades;
  const [sub, setSub] = useState<Subset>("all");
  const shown = useMemo(() => trades.filter(SUBSETS.find((s) => s.key === sub)!.f), [trades, sub]);
  const series = useMemo(() => equityOf(shown), [shown]);
  const subNet = shown.reduce((a, t) => a + t.net, 0);
  const diff = run.metrics.net - RESEARCH_NET;
  return (
    <>
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-4 xl:grid-cols-8" data-testid="nypoc-kpis">
        <Tile label="Netto nach Kosten" value={money(m.net, 0)} cls={tone(m.net)} sub={`${m.trades} Trades`} testid="nypoc-kpi-net" />
        <Tile label="Profit-Faktor" value={num(m.profitFactor, 2)} />
        <Tile label="Trefferquote" value={m.winRate == null ? "–" : `${num(m.winRate, 1)} %`} sub={`${m.wins} / ${m.losses}`} />
        <Tile label="Max. Drawdown" value={money(-m.maxDrawdown, 0)} cls="text-[var(--red)]" sub={`intraday ${money(-m.intradayMaxDrawdown, 0)}`} testid="nypoc-kpi-dd" />
        <Tile label="Erwartung / Trade" value={money(m.expectancy)} cls={tone(m.expectancy)} sub={`Ø ${num(m.avgR, 2)} R`} />
        <Tile label="Ø Gewinn / Verlust" value={<span>{money(m.avgWin, 0)}<span className="text-[var(--fg-dim)]"> / </span>{money(m.avgLoss, 0)}</span>} sub={`Verhältnis ${num(m.winLossRatio, 2)}`} />
        <Tile label="Sharpe (Tage)" value={num(m.sharpe, 2)} sub={`Sortino ${num(m.sortino, 2)}`} />
        <Tile label="vs. Forschung +4.117" value={money(diff, 0)} cls={tone(diff)} sub={run.reconstruction ? "siehe Rekonstruktion" : "nur im Gesamtlauf"} />
      </div>

      <Card title="Equity & Drawdown" testid="nypoc-equity"
        right={<div className="flex flex-wrap gap-1" role="group" aria-label="Teilmenge">
          {SUBSETS.map((s) => (
            <button key={s.key} onClick={() => setSub(s.key)} aria-pressed={sub === s.key}
              className={cn("h-7 rounded-md px-2.5 text-[12px] transition-colors", sub === s.key ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{s.label}</button>
          ))}
        </div>}>
        <div className="mb-1 flex gap-4 text-[12px] text-[var(--fg-dim)]">
          <span>{shown.length} Trades</span><span className={cn("mono", tone(subNet))}>{money(subNet)}</span>
          {sub !== "all" && <span className="text-[var(--gold)]">Teilmenge – nur Analyse, keine Auswahl</span>}
        </div>
        <EquityPanel series={series} height={430} />
      </Card>

      <div className="grid gap-3 xl:grid-cols-[minmax(0,0.82fr)_minmax(0,1.18fr)]">
        <Card title="Monate & Quartale"><MonthHeatmap monthly={run.monthly} quarterly={run.quarterly} /></Card>
        <Card title="Tages-PnL"><DayCalendar daily={run.daily} onDay={(d) => { const t = trades.find((x) => x.day === d); if (t) onReplay(t.reactionId); }} /></Card>
      </div>

      <div className="grid gap-3 lg:grid-cols-3" data-testid="nypoc-splits">
        <SplitPair title="London | New York" note="getrennte Konten" a={["London", run.splits["london"]]} b={["New York", run.splits["newyork"]]} />
        <SplitPair title="Long | Short" note="Teilmenge" a={["Long", run.splits["long"]]} b={["Short", run.splits["short"]]} />
        <SplitPair title="Setup A | Setup B" note="Teilmenge" a={["A Rücksetzer", run.splits["setup-A"]]} b={["B Durchbruch", run.splits["setup-B"]]} />
      </div>

      <MetricsGrid m={m} />

      {run.reconstruction && <Reconstruction run={run} />}
      <RiskBlock run={run} runs={runs} onOpenRun={onOpenRun} />
      <Fresh run={run} />
    </>
  );
}

function SplitPair({ title, note, a, b }: { title: string; note: string; a: [string, NyPocMetrics | undefined]; b: [string, NyPocMetrics | undefined] }) {
  const xs = [a, b].filter((x): x is [string, NyPocMetrics] => !!x[1]);
  if (!xs.length) return <Card title={title}><p className="text-[12px] text-[var(--fg-dim)]">nur im Lauf mit beiden Sessions</p></Card>;
  const max = Math.max(1, ...xs.map(([, m]) => Math.abs(m.net)));
  return (
    <Card title={title} right={<span className="text-[11px] text-[var(--fg-faint)]">{note} · nur Analyse</span>}>
      <div className="space-y-2">
        {xs.map(([label, m]) => (
          <div key={label}>
            <div className="flex items-baseline justify-between text-[12px]"><span className="text-[var(--fg)]">{label}</span><span className={cn("mono font-semibold", tone(m.net))}>{money(m.net, 0)}</span></div>
            <div className="mt-0.5 h-1.5 rounded-full bg-[var(--bg-2)]"><div className="nyp-bar h-1.5 rounded-full" style={{ width: `${(Math.abs(m.net) / max) * 100}%`, background: m.net >= 0 ? "var(--key)" : "var(--red)" }} /></div>
            <div className="mono mt-0.5 flex gap-3 text-[11px] text-[var(--fg-dim)]"><span>{m.trades} T</span><span>PF {num(m.profitFactor, 2)}</span><span>{num(m.winRate, 1)} %</span><span>DD {money(m.maxDrawdown, 0)}</span></div>
          </div>
        ))}
      </div>
    </Card>
  );
}

function MetricsGrid({ m }: { m: NyPocMetrics }) {
  const perf: [string, React.ReactNode][] = [
    ["Gross Profit", money(m.grossProfit)], ["Gross Loss", money(m.grossLoss)], ["Netto", money(m.net)], ["Profit-Faktor", num(m.profitFactor, 2)],
    ["Trefferquote", `${num(m.winRate, 1)} %`], ["Erwartung", money(m.expectancy)], ["Ø Gewinn", money(m.avgWin)], ["Ø Verlust", money(m.avgLoss)],
    ["Ø realisiertes R", num(m.avgR, 2)], ["Größter Gewinn", money(m.largestWin)], ["Größter Verlust", money(m.largestLoss)], ["Ø Haltedauer", `${num(m.avgHoldMinutes, 1)} min`],
    ["Trades / Tag", num(m.tradesPerDay, 2)], ["Tage mit Trade", `${m.daysWithTrades} / ${m.days}`],
    ["Exits", Object.entries(m.exitReasons).map(([k, v]) => `${k === "TakeProfit" ? "TP" : k === "StopLoss" ? "SL" : "Close"} ${v}`).join(" · ")],
  ];
  const risk: [string, React.ReactNode, string?][] = [
    ["Max. Drawdown", money(m.maxDrawdown), `${deDay(m.maxDrawdownFrom)} → ${deDay(m.maxDrawdownTo)}`], ["Intraday-DD", money(m.intradayMaxDrawdown), "aus 1m-Hoch/Tief (MAE)"],
    ["DD-Dauer", `${m.drawdownDurationDays} Handelstage`, `${m.drawdownDurationCalendarDays} Kalendertage`], ["Recovery-Faktor", num(m.recoveryFactor, 2)],
    ["Sharpe", num(m.sharpe, 2), "Tages-PnL USD · √252"], ["Sortino", num(m.sortino, 2), "Tages-PnL USD · √252"], ["Calmar", num(m.calmar, 2), "Ø Tag × 252 / MaxDD"],
    ["Verlustserie max.", String(m.maxLosingStreak)], ["Gewinnserie max.", String(m.maxWinningStreak)],
    ["Ø MAE", money(m.avgMaeUsd)], ["Ø MFE", money(m.avgMfeUsd)], ["Zeit unter Wasser", `${num(m.timeUnderWaterPct, 1)} %`], ["Stop+Ziel in 1 Kerze", String(m.ambiguous), "Stop gewertet"],
  ];
  return (
    <div className="grid gap-3 lg:grid-cols-2" data-testid="nypoc-metrics">
      <Card title="Performance">
        <dl className="grid grid-cols-2 gap-x-4 gap-y-1 text-[12px] sm:grid-cols-3">{perf.map(([k, v]) => <div key={k}><dt className="text-[var(--fg-dim)]">{k}</dt><dd className="mono text-[var(--fg)]">{v}</dd></div>)}</dl>
      </Card>
      <Card title="Risiko" right={<span className="text-[11px] text-[var(--gold)]" title="Sharpe/Sortino/Calmar ohne Kapitalbasis: Tages-PnL in USD, nur Tage mit auswertbarer Session. Nicht mit prozentbasierten Werten vergleichbar. Intraday-DD: Reihenfolge innerhalb der Minute unbekannt.">⚠ Kennzahlen ohne Kapitalbasis</span>}>
        <dl className="grid grid-cols-2 gap-x-4 gap-y-1 text-[12px] sm:grid-cols-3">{risk.map(([k, v, h]) => <div key={k} title={h}><dt className="text-[var(--fg-dim)]">{k}</dt><dd className="mono text-[var(--fg)]">{v}</dd>{h && <dd className="text-[10px] text-[var(--fg-faint)]">{h}</dd>}</div>)}</dl>
      </Card>
    </div>
  );
}

function Reconstruction({ run }: { run: NyPocRun }) {
  const r = run.reconstruction!;
  const steps: { label: string; v: number; delta?: number; cls?: string }[] = [
    { label: `Forschung paarweise (${r.originalTrades} Trades)`, v: r.originalNet },
    { label: `Stop nur vom NY-POC (${r.stopDiffs} Trade)`, v: r.v1PairwiseNet, delta: r.pairwiseDiffNet },
    { label: `max. 1 Position (${r.blockedByOpenPosition} Signale in offener Position)`, v: r.v1SequentialNet, delta: r.v1SequentialNet - r.v1PairwiseNet },
  ];
  const max = Math.max(...steps.map((s) => s.v));
  return (
    <Card title="Rekonstruktion: +4.117 → V1" testid="nypoc-recon" right={<span className="text-[11px] text-[var(--fg-dim)]">{r.matched}/{r.originalTrades} Reaktionen identisch · {r.onlyOriginal} nur Forschung · {r.onlyV1} nur V1</span>}>
      <div className="grid gap-3 lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
        <div className="space-y-1.5">
          {steps.map((s) => (
            <div key={s.label}>
              <div className="flex items-baseline justify-between text-[12px]"><span className="text-[var(--fg)]">{s.label}</span>
                <span className="mono"><b className="text-[var(--fg)]">{money(s.v)}</b>{s.delta != null && <span className={cn("ml-2", tone(s.delta))}>{s.delta >= 0 ? "+" : ""}{money(s.delta)}</span>}</span></div>
              <div className="mt-0.5 h-2 rounded bg-[var(--bg-2)]"><div className="nyp-bar h-2 rounded bg-[var(--key)]" style={{ width: `${(s.v / max) * 100}%`, opacity: 0.45 + 0.55 * (s.v / max) }} /></div>
            </div>
          ))}
        </div>
        <ul className="space-y-1 text-[12px] text-[var(--fg)]">
          <li><b>Unabhängig/ausführbar?</b> Forschung: nein – {r.originalOverlaps} überlappende Paare, paarweise gezählt. V1: ja, ein Positionsslot.</li>
          <li><b>Mehrfachzuordnung:</b> {r.originalMultiPoi} Trades ({money(r.originalMultiPoiNet, 0)}) trafen weitere POIs und zählten auch dort; {r.originalStopFromOtherLevel} mit Stop eines anderen Levels.</li>
          <li><b>ny-poc primär?</b> Jede der {r.originalTrades} Reaktionen ist am NY-POC entstanden; V1 erzeugt {r.matched} davon identisch ohne andere Levels.</li>
          <li><b>Exit:</b> fest 2R (kein Trailing) · Setups A {r.originalSetupA} / B {r.originalSetupB}.</li>
          <li><b>+1 Tick:</b> Forschung {money(r.originalPlus1Tick ?? null, 0)} (pauschal abgezogen); V1 simuliert jede Slippage neu.</li>
        </ul>
      </div>
      {r.diffs.length > 0 && <p className="mt-2 text-[11px] text-[var(--fg-dim)]">{r.diffs.map((d) => d.text).join(" · ")}</p>}
    </Card>
  );
}

function RiskBlock({ run, runs, onOpenRun }: { run: NyPocRun; runs: NyPocRunSummary[]; onOpenRun: (id: string) => void }) {
  if (run.risk) {
    const r = run.risk, m = r.metrics, mo = r.model;
    const qty = r.trades.reduce((a, t) => { a[t.qty] = (a[t.qty] ?? 0) + 1; return a; }, {} as Record<number, number>);
    return (
      <Card title="Risiko-Szenario (Simulation)" testid="nypoc-risk" right={<span className="text-[11px] text-[var(--gold)]">keine Vergrößerung nach Verlusten · keine Martingale</span>}>
        <div className="flex flex-wrap gap-2 text-[12px]">
          <Chip>Risiko/Trade {mo.riskPerTrade != null ? `${money(mo.riskPerTrade, 0)} USD` : `fest ${mo.fixedContracts} MNQ`}</Chip><Chip>max. {mo.maxContracts} MNQ</Chip>
          <Chip>Tageslimit {mo.dailyLossLimit != null ? money(mo.dailyLossLimit, 0) : "–"} (London + NY)</Chip><Chip>max. {mo.maxTradesPerDay ?? "–"} Trades/Tag</Chip>
          <Chip>DD-Abschaltung {mo.drawdownLimit != null ? money(mo.drawdownLimit, 0) : "–"}</Chip>
        </div>
        <div className="mt-2 grid grid-cols-2 gap-2 sm:grid-cols-5">
          <Tile label="Netto" value={money(m.net, 0)} cls={tone(m.net)} sub={`Basis 1 MNQ ${money(run.metrics.net, 0)}`} />
          <Tile label="Max. Drawdown" value={money(-m.maxDrawdown, 0)} cls="text-[var(--red)]" sub={`Basis ${money(-run.metrics.maxDrawdown, 0)}`} />
          <Tile label="Größter Verlust" value={money(m.largestLoss, 0)} sub={`${r.overPlan}× über Plan (${money(r.overPlanSum, 0)})`} />
          <Tile label="Kontrakte" value={Object.entries(qty).map(([k, v]) => `${k}×${v}`).join(" ")} />
          <Tile label="Übersprungen" value={Object.values(r.skips ?? {}).reduce((a, b) => a + b, 0)} sub={Object.entries(r.skips ?? {}).map(([k, v]) => `${k} ${v}`).join(" · ") || "–"} />
        </div>
      </Card>
    );
  }
  const scen = runs.filter((x) => x.risk);
  return (
    <Card title="Risiko-Szenarien (Simulation)" testid="nypoc-risk-list">
      {scen.length === 0 ? <p className="text-[12px] text-[var(--fg-dim)]">Noch kein Szenario – im Tab Backtest unter „Risiko“ einstellen.</p> : (
        <div className="flex flex-wrap gap-2">
          {scen.map((x) => (
            <button key={x.runId} onClick={() => onOpenRun(x.runId)} className="rounded-md border border-[var(--line-2)] px-3 py-1.5 text-left text-[12px] hover:border-[var(--cyan)]">
              <span className="mono text-[var(--fg-dim)]">{x.createdUtc.slice(0, 16).replace("T", " ")}</span> · <span className={cn("mono font-semibold", tone(x.net))}>{money(x.net, 0)}</span> · DD {money(x.maxDrawdown, 0)} ▸
            </button>
          ))}
        </div>
      )}
    </Card>
  );
}

function Fresh({ run }: { run: NyPocRun }) {
  return (
    <Card title="Neue Daten nach dem Freeze" testid="nypoc-fresh" right={<span className="text-[11px] text-[var(--fg-dim)]">getrennt ausgewiesen · kein Holdout im Bestand</span>}>
      <div className="grid gap-1.5 sm:grid-cols-2 xl:grid-cols-4">
        {run.fresh.map((f) => (
          <div key={`${f.session}-${f.day}`} className={cn("rounded-md border px-2 py-1.5 text-[12px]", f.evaluable ? "border-[var(--line-2)]" : "border-dashed border-[var(--gold)]")}>
            <div className="flex justify-between"><b className="text-[var(--fg)]">{sessLabel(f.session)} {deDay(f.day)}</b>
              <span className={f.evaluable ? tone(f.net) : "text-[var(--gold)]"}>{f.evaluable ? `${f.trades} T · ${money(f.net, 0)}` : "nicht auswertbar"}</span></div>
            {!f.evaluable && <div className="text-[11px] text-[var(--fg-dim)]">{f.reason}</div>}
          </div>
        ))}
      </div>
    </Card>
  );
}

// =============================================================================================
// Monte Carlo
// =============================================================================================

function MonteCarloTab({ run }: { run: NyPocRun }) {
  const mc = run.monteCarlo;
  const [key, setKey] = useState("dayblock");
  const obsTrades = useMemo(() => { const out = [0]; let c = 0; for (const t of [...run.trades].sort((a, b) => a.exitUtc.localeCompare(b.exitUtc))) { c += t.net; out.push(c); } return out; }, [run.trades]);
  const obsDays = useMemo(() => { const out = [0]; let c = 0; for (const d of run.daily) { c += d.net; out.push(c); } return out; }, [run.daily]);
  if (!mc) return <Card><p className="text-[12px] text-[var(--fg-dim)]">Zu wenige Trades für Monte Carlo.</p></Card>;
  const m = mc.methods.find((x) => x.key === key) ?? mc.methods[0];
  const bins = (h: typeof m.ddHistogram) => ({ bins: h.map((b) => b.count), min: h[0]?.from ?? 0, max: h[h.length - 1]?.to ?? 1 });
  const dd = bins(m.ddHistogram), fn = bins(m.netHistogram);
  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <div className="flex gap-1" role="group" aria-label="Verfahren">
          {mc.methods.map((x) => (
            <button key={x.key} onClick={() => setKey(x.key)} aria-pressed={key === x.key} data-testid={`nypoc-mc-${x.key}`}
              className={cn("h-8 rounded-md px-3 text-[12px]", key === x.key ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{x.label}</button>
          ))}
        </div>
        <span className="ml-auto text-[11px] text-[var(--fg-dim)]">{num(mc.iterations, 0)} Läufe · Seed {mc.seed}</span>
      </div>
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-5">
        <Tile label="Verlustwahrscheinlichkeit" value={`${num(m.lossProbability, 2)} %`} cls={m.lossProbability > 5 ? "text-[var(--red)]" : "text-[var(--key)]"} />
        <Tile label="Netto P5 · Median" value={<span>{money(m.finalNet.p5, 0)} · {money(m.finalNet.p50, 0)}</span>} />
        <Tile label="MaxDD Median" value={money(-m.maxDrawdown.p50, 0)} cls="text-[var(--red)]" />
        <Tile label="MaxDD P95 · P99" value={<span>{money(-m.maxDrawdown.p95, 0)} · {money(-m.maxDrawdown.p99, 0)}</span>} cls="text-[var(--red)]" />
        <Tile label="P(DD > beobachtet)" value={`${num(m.probDdAboveObserved, 1)} %`} sub={`beobachtet ${money(mc.observedMaxDrawdown, 0)}`} />
      </div>
      <Card title={`Equity-Fächer · ${m.label}`} testid="nypoc-mc-fancard"><McFan m={m} observed={m.key === "dayblock" ? obsDays : obsTrades} height={360} /></Card>
      <div className="grid gap-3 lg:grid-cols-2">
        <Card title="Verteilung Max. Drawdown"><Histogram {...dd} p5={m.maxDrawdown.p5} median={m.maxDrawdown.p50} p95={m.maxDrawdown.p95} reference={mc.observedMaxDrawdown} referenceLabel="beobachtet" color="#f0566a" ariaLabel="Histogramm maximaler Drawdown" /></Card>
        <Card title="Verteilung Endergebnis"><Histogram {...fn} p5={m.finalNet.p5} median={m.finalNet.p50} p95={m.finalNet.p95} reference={mc.observedNet} referenceLabel="beobachtet" ariaLabel="Histogramm Endergebnis" /></Card>
      </div>
      <Card title="Perzentile (USD)">
        <table className="w-full text-[12px]" data-testid="nypoc-mc-table">
          <thead><tr className="text-[var(--fg-dim)]"><th className="text-left font-normal">Verfahren</th><th className="text-left font-normal">Größe</th>{["P5", "P25", "P50", "P75", "P95", "P99"].map((p) => <th key={p} className="text-right font-normal">{p}</th>)}<th className="text-right font-normal">Verlust-W.</th></tr></thead>
          <tbody>
            {mc.methods.flatMap((x) => [["Endergebnis", x.finalNet], ["Max. DD", x.maxDrawdown]].map(([lab, d], i) => {
              const v = d as typeof x.finalNet;
              return (
                <tr key={`${x.key}-${lab}`} className={cn("mono", i === 0 && "border-t border-[var(--line)]")}>
                  <td className="py-0.5 font-sans text-[var(--fg)]">{i === 0 ? x.label : ""}</td><td className="font-sans text-[var(--fg-dim)]">{lab as string}</td>
                  {[v.p5, v.p25, v.p50, v.p75, v.p95, v.p99].map((n, k) => <td key={k} className="text-right text-[var(--fg)]">{money(n, 0)}</td>)}
                  <td className="text-right text-[var(--fg)]">{i === 0 ? `${num(x.lossProbability, 2)} %` : ""}</td>
                </tr>
              );
            }))}
          </tbody>
        </table>
        <ul className="mt-2 list-disc pl-5 text-[11px] text-[var(--fg-dim)]">{[...mc.assumptions, ...mc.methods.map((x) => `${x.label}: ${x.note}`)].map((a) => <li key={a}>{a}</li>)}</ul>
      </Card>
    </>
  );
}

// =============================================================================================
// Robustheit
// =============================================================================================

function RobustTab({ run }: { run: NyPocRun }) {
  const sb = run.selectionBias;
  const wobd = Object.entries(run.withoutBestDays).map(([k, v]) => ({ k: Number(k), v }));
  const maxW = Math.max(1, run.metrics.net, ...wobd.map((x) => Math.abs(x.v)));
  return (
    <>
      <div className="grid gap-3 lg:grid-cols-2">
        <Card title="Kostenstress (Slippage je Seite)" testid="nypoc-cost">
          <table className="w-full text-[12px]"><thead><tr className="text-[var(--fg-dim)]"><th className="text-left font-normal">Slippage</th><th className="text-right font-normal">Trades</th><th className="text-right font-normal">Netto</th><th className="text-right font-normal">PF</th><th className="text-right font-normal">MaxDD</th><th className="text-right font-normal">Erwartung</th></tr></thead>
            <tbody>{run.costStress.map((c) => <tr key={c.slippageTicks} className="mono border-t border-[var(--line)]"><td className="py-1 text-[var(--fg)]">{c.slippageTicks} Tick</td><td className="text-right">{c.trades}</td><td className={cn("text-right font-semibold", tone(c.net))}>{money(c.net, 0)}</td><td className="text-right">{num(c.profitFactor, 2)}</td><td className="text-right">{money(c.maxDrawdown, 0)}</td><td className="text-right">{money(c.expectancy)}</td></tr>)}</tbody></table>
          <p className="mt-1.5 text-[11px] text-[var(--fg-dim)]">Jede Stufe komplett neu simuliert. Das 2R-Ziel wird ab dem Fill gemessen: schlechterer Fill → größeres R → erreichte Ziele bringen etwas mehr (TP +, SL/Close −).</p>
        </Card>
        <Card title="Ohne die besten Tage" testid="nypoc-wobd">
          <div className="space-y-1.5">
            {[{ k: 0, v: run.metrics.net }, ...wobd].map((x) => (
              <div key={x.k} className="grid grid-cols-[110px_minmax(0,1fr)_80px] items-center gap-2 text-[12px]">
                <span className="text-[var(--fg-dim)]">{x.k === 0 ? "alle Tage" : `ohne beste ${x.k}`}</span>
                <div className="h-2 rounded bg-[var(--bg-2)]"><div className="nyp-bar h-2 rounded" style={{ width: `${(Math.abs(x.v) / maxW) * 100}%`, background: x.v >= 0 ? "var(--key)" : "var(--red)" }} /></div>
                <span className={cn("mono text-right font-semibold", tone(x.v))}>{money(x.v, 0)}</span>
              </div>
            ))}
          </div>
        </Card>
      </div>
      <div className="grid gap-3 lg:grid-cols-2">
        <PeriodTable title="Monate" rows={run.monthly} />
        <div className="space-y-3">
          <PeriodTable title="Quartale" rows={run.quarterly} />
          {run.phases.map((p) => <PeriodTable key={p.group} title={p.group} note={p.note} rows={p.rows} />)}
        </div>
      </div>
      {sb ? (
        <Card title="Auswahlbias · Mehrfachtests" testid="nypoc-bias" right={<span className="text-[11px] text-[var(--fg-dim)]">{sb.cells} Zellen mit ≥ {sb.minTrades} Trades aus {sb.sourceRun}</span>}>
          <div className="grid grid-cols-2 gap-2 sm:grid-cols-3 xl:grid-cols-6">
            <Tile label="t-Wert Kandidat" value={num(sb.candidateT, 2)} sub={`Rang ${sb.rank} von ${sb.cells}`} />
            <Tile label="p roh (einseitig)" value={num(sb.rawP, 4)} cls="text-[var(--key)]" />
            <Tile label="Bonferroni · Holm" value={<span>{num(sb.bonferroni, 2)} · {num(sb.holm, 2)}</span>} cls="text-[var(--red)]" />
            <Tile label="Benjamini-Hochberg q" value={num(sb.bhQ, 2)} cls="text-[var(--red)]" />
            <Tile label="Reality Check p" value={num(sb.realityCheckP, 2)} cls="text-[var(--red)]" sub={`${num(sb.bootstrapIterations, 0)} Bootstraps`} />
            <Tile label="Zellen p < 0,05" value={`${sb.cellsP05}`} sub={`erwartet bei Zufall ${num(sb.expectedP05, 1)}`} />
          </div>
          <p className="mt-2 text-[12px] text-[var(--fg)]">Bester Wert aller Zellen bei reinem Zufall (Bootstrap): P95 t = {num(sb.maxTP95, 2)}, P99 t = {num(sb.maxTP99, 2)} – der Kandidat liegt mit t = {num(sb.candidateT, 2)} darunter.</p>
          <table className="mt-2 w-full text-[11px]"><tbody>{sb.top.map((c, i) => <tr key={c.key} className={cn("mono border-t border-[var(--line)]", c.key === sb.candidate && "text-[var(--key)]")}><td className="py-0.5 pr-2 text-[var(--fg-dim)]">{i + 1}</td><td className="font-sans">{c.key}</td><td className="text-right">{c.n}</td><td className="text-right">{money(c.mean)}</td><td className="text-right">t {num(c.t, 2)}</td><td className="text-right">p {num(c.p, 4)}</td></tr>)}</tbody></table>
          <ul className="mt-2 list-disc pl-5 text-[11px] text-[var(--fg-dim)]">{sb.notes.map((n) => <li key={n}>{n}</li>)}</ul>
        </Card>
      ) : <Card title="Auswahlbias"><p className="text-[12px] text-[var(--fg-dim)]">Nur im Gesamtlauf (beide Sessions, ganzer Zeitraum, Profil-Slippage).</p></Card>}
      <Card title="Hinweise"><ul className="list-disc pl-5 text-[12px] text-[var(--fg)]">{run.notes.map((n) => <li key={n}>{n}</li>)}</ul></Card>
    </>
  );
}

function PeriodTable({ title, note, rows }: { title: string; note?: string; rows: { key: string; trades: number; net: number; profitFactor: number | null; winRate: number | null; maxDrawdown: number }[] }) {
  return (
    <Card title={title} right={note && <span className="text-[11px] text-[var(--fg-dim)]">{note}</span>}>
      <table className="w-full text-[12px]"><thead><tr className="text-[var(--fg-dim)]"><th className="text-left font-normal" /><th className="text-right font-normal">Trades</th><th className="text-right font-normal">Netto</th><th className="text-right font-normal">PF</th><th className="text-right font-normal">Treffer</th><th className="text-right font-normal">MaxDD</th></tr></thead>
        <tbody>{rows.map((r) => <tr key={r.key} className="mono border-t border-[var(--line)]"><td className="py-0.5 font-sans text-[var(--fg)]">{r.key}</td><td className="text-right">{r.trades}</td><td className={cn("text-right font-semibold", tone(r.net))}>{money(r.net, 0)}</td><td className="text-right">{num(r.profitFactor, 2)}</td><td className="text-right">{num(r.winRate, 1)} %</td><td className="text-right">{money(r.maxDrawdown, 0)}</td></tr>)}</tbody></table>
    </Card>
  );
}

// =============================================================================================
// Journal
// =============================================================================================

type SortKey = "time" | "net";
function Journal({ trades, onReplay, risk }: { trades: NyPocTrade[]; onReplay: (rid: number) => void; risk: boolean }) {
  const [sess, setSess] = useState("alle"), [side, setSide] = useState("alle"), [setup, setSetup] = useState("alle"), [exit, setExit] = useState("alle");
  const [sort, setSort] = useState<SortKey>("time");
  const rows = useMemo(() => trades
    .filter((t) => (sess === "alle" || t.session === sess) && (side === "alle" || t.side === side) && (setup === "alle" || t.setup === setup) && (exit === "alle" || t.exitReason === exit))
    .sort((a, b) => (sort === "net" ? a.net - b.net : a.entryUtc.localeCompare(b.entryUtc))), [trades, sess, side, setup, exit, sort]);
  const sum = rows.reduce((a, t) => a + t.net, 0);
  const F = ({ v, on, opts }: { v: string; on: (x: string) => void; opts: [string, string][] }) => (
    <div className="flex gap-0.5">{opts.map(([k, l]) => <button key={k} onClick={() => on(k)} aria-pressed={v === k} className={cn("h-7 rounded px-2 text-[11px]", v === k ? "bg-[var(--panel-3)] text-[var(--fg)] ring-1 ring-[var(--cyan)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{l}</button>)}</div>
  );
  return (
    <Card title={`Journal · ${rows.length} Trades${risk ? " (Risiko-Szenario)" : ""}`} testid="nypoc-journal"
      right={<span className={cn("mono text-[12px] font-semibold", tone(sum))}>{money(sum)}</span>}>
      <div className="mb-2 flex flex-wrap gap-3">
        <F v={sess} on={setSess} opts={[["alle", "alle"], ["London", "London"], ["NewYork", "New York"]]} />
        <F v={side} on={setSide} opts={[["alle", "alle"], ["Long", "Long"], ["Short", "Short"]]} />
        <F v={setup} on={setSetup} opts={[["alle", "A+B"], ["A", "A"], ["B", "B"]]} />
        <F v={exit} on={setExit} opts={[["alle", "alle Exits"], ["TakeProfit", "TP"], ["StopLoss", "SL"], ["SessionClose", "Close"]]} />
        <F v={sort} on={(x) => setSort(x as SortKey)} opts={[["time", "Zeit"], ["net", "Ergebnis"]]} />
      </div>
      <div className="max-h-[620px] overflow-y-auto">
        <table className="w-full text-[12px]">
          <thead className="sticky top-0 bg-[var(--panel)]"><tr className="text-[var(--fg-dim)]">
            {["#", "Tag", "Session", "Richtung", "Setup", "MNQ", "Einstieg", "SL", "TP", "Ausstieg", "Grund", "R", "MAE", "MFE", "Netto", ""].map((h, i) => <th key={i} className={cn("py-1 font-normal", i >= 5 ? "text-right" : "text-left")}>{h}</th>)}
          </tr></thead>
          <tbody>
            {rows.map((t) => {
              const r = t.rPoints ? ((t.exit - t.entry) * (t.side === "Long" ? 1 : -1)) / t.rPoints : null;
              return (
                <tr key={t.reactionId} onClick={() => onReplay(t.reactionId)} className="mono cursor-pointer border-t border-[var(--line)] transition-colors hover:bg-[var(--panel-3)]" data-testid={`nypoc-row-${t.reactionId}`}>
                  <td className="py-1 text-[var(--fg-faint)]">{t.reactionId}</td><td>{deDay(t.day)}</td><td className="font-sans">{sessLabel(t.session)}</td>
                  <td className={t.side === "Long" ? "text-[var(--key)]" : "text-[var(--red)]"}>{t.side}</td><td>{t.setup}</td><td className="text-right">{t.qty}</td>
                  <td className="text-right">{num(t.entry, 2)}</td><td className="text-right">{num(t.initialStop, 2)}</td><td className="text-right">{num(t.target, 2)}</td><td className="text-right">{num(t.exit, 2)}</td>
                  <td className="text-right font-sans">{t.exitReason === "TakeProfit" ? "TP" : t.exitReason === "StopLoss" ? "SL" : "Close"}</td>
                  <td className="text-right">{num(r, 2)}</td><td className="text-right">{num(t.maePoints, 2)}</td><td className="text-right">{num(t.mfePoints, 2)}</td>
                  <td className={cn("text-right font-semibold", tone(t.net))}>{money(t.net)}</td><td className="text-right text-[var(--cyan)]">▸</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </Card>
  );
}
