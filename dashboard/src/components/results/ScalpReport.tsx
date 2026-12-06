// Ergebnisseite MNQ Orderflow Scalper (docs/SCALPER_RULES.md): Vergleich mit NY POC V1 | Variante | Management | Journal.
// Nur gespeicherte Simulationswerte; Urteil wird aus den Zahlen abgeleitet, nicht geschönt. Keine Orders, keine Live-Steuerung.
import { useEffect, useMemo, useRef, useState } from "react";
import * as echarts from "echarts";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { equityOf, type NyPocTrade } from "@/lib/nypocApi";
import {
  SCALP_ACCOUNTS, SCALP_PLANS, accountOf, compareRows, cumulative, quartersOf, scalpApi, verdictOf,
  type ScalpAccountKey, type ScalpPlanId, type ScalpRun, type ScalpVariant,
} from "@/lib/scalpApi";
import { EquityPanel } from "./RunResults";
import { Histogram } from "@/components/backtesting/charts";
import { DayCalendar, McFan, MonthHeatmap, pnlFill } from "./nypocCharts";

export type ScalpTab = "compare" | "variant" | "manage" | "journal";
export const SCALP_TABS: { key: ScalpTab; label: string }[] = [
  { key: "compare", label: "Vergleich mit V1" }, { key: "variant", label: "Variante im Detail" }, { key: "manage", label: "Trade-Management" }, { key: "journal", label: "Journal" },
];
export interface ScalpState { tab: ScalpTab; variant: string; plan: ScalpPlanId; account: ScalpAccountKey }

const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");
const deDay = (d: string | null | undefined) => (d ? d.split("-").reverse().join(".") : "–");
const sessLabel = (s: string) => (s === "NewYork" ? "New York" : s);
/** Feste Reihenfolge (folgt der Variante, nie dem Rang). */
const SERIES_COLOR: Record<string, string> = {
  v1: "#3cf0a0", sweep: "#22b8f0", momentum: "#f0c35a", vwap: "#c08cff", "hvn-ha": "#ff8a5c", lvn: "#e86fb0", range5m: "#9fb4c8", combo: "#eefcf6",
};
const shortLabel = (l: string) => l.split(" ")[0];

export function ScalpReport({ runId, state, onState, onBack, onReplay }: {
  runId: string; state: ScalpState; onState: (p: Partial<ScalpState>) => void; onBack: () => void; onReplay: (variant: string, plan: ScalpPlanId, rid: number) => void;
}) {
  const [run, setRun] = useState<ScalpRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setRun(null); setErr(null);
    scalpApi.run(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId]);
  if (err) return <Frame onBack={onBack}><p className="text-[13px] text-[var(--red)]" role="alert">{err}</p></Frame>;
  if (!run) return <Frame onBack={onBack}><div className="h-[420px] animate-pulse rounded-lg bg-[var(--panel)]" /></Frame>;
  const variant = run.variants.find((v) => v.id === state.variant) ?? run.variants[run.variants.length - 1];
  return (
    <Frame onBack={onBack}>
      <header className="flex flex-wrap items-center gap-x-3 gap-y-1.5 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="scalp-head">
        <span className="text-[16px] font-semibold text-[var(--fg)]">{run.strategy}</span>
        <Chip>{run.coverage.sessions} Sessions · London {run.coverage.london} · New York {run.coverage.newYork}</Chip>
        <Chip>{deDay(run.from)} – {deDay(run.to)}</Chip>
        <Chip>1 MNQ · max. 1 Position · Ziel 1,5 R</Chip>
        <Chip>{money(run.feePerSide)} USD/Seite · {run.slippageTicks} Tick</Chip>
        <Chip tone="gold" title={`Regeln: ${run.rulesDoc}`}>Regeln vor dem Lauf festgelegt {deDay(run.frozenAt)}</Chip>
        <Chip tone="gold">bekannte Forschungsdaten – kein Holdout</Chip>
      </header>
      <nav role="tablist" className="flex flex-wrap gap-1" data-testid="scalp-tabs">
        {SCALP_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={state.tab === t.key} onClick={() => onState({ tab: t.key })} data-testid={`scalp-tab-${t.key}`}
            className={cn("h-8 rounded-md px-4 text-[13px] transition-colors duration-150", state.tab === t.key ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)] ring-1 ring-[var(--cyan)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </nav>
      <div key={state.tab} className="report-fade space-y-3">
        {state.tab === "compare" && <CompareTab run={run} account={state.account} onAccount={(a) => onState({ account: a })} onVariant={(v) => onState({ tab: "variant", variant: v })} />}
        {state.tab === "variant" && <VariantTab run={run} v={variant} onVariant={(v) => onState({ variant: v })} onReplay={onReplay} />}
        {state.tab === "manage" && <ManageTab run={run} onCell={(v, p) => onState({ tab: "journal", variant: v, plan: p })} />}
        {state.tab === "journal" && <JournalTab run={run} variant={variant.id} plan={state.plan} onPick={(v, p) => onState({ variant: v, plan: p })} onReplay={onReplay} />}
      </div>
    </Frame>
  );
}

function Frame({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-3" data-testid="scalp-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="scalp-back">← Alle Ergebnisse</button>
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
function Seg<T extends string>({ value, onChange, opts, label }: { value: T; onChange: (v: T) => void; opts: { key: T; label: string }[]; label: string }) {
  return (
    <div className="flex flex-wrap gap-1" role="group" aria-label={label}>
      {opts.map((o) => (
        <button key={o.key} onClick={() => onChange(o.key)} aria-pressed={value === o.key}
          className={cn("h-7 rounded-md px-2.5 text-[12px] transition-colors", value === o.key ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{o.label}</button>
      ))}
    </div>
  );
}

// =============================================================================================
// Vergleich
// =============================================================================================

function CompareTab({ run, account, onAccount, onVariant }: { run: ScalpRun; account: ScalpAccountKey; onAccount: (a: ScalpAccountKey) => void; onVariant: (v: string) => void }) {
  const rows = compareRows(run, account);
  const verdicts = run.variants.map((v) => ({ v, ...verdictOf(v) }));
  const anyOk = verdicts.some((x) => x.ok);
  const v1 = run.v1;
  const combo = run.variants.find((v) => v.id === "combo");
  const comboAcc = combo ? accountOf(combo) : null;
  const mt = run.multipleTesting;
  return (
    <>
      <Card testid="scalp-verdict" className={anyOk ? "border-[var(--key)]" : "border-[var(--red)]"}
        title={anyOk ? "Urteil: mindestens eine Variante besteht alle Prüfungen" : "Urteil: keine Scalper-Variante ist nach Kosten profitabel"}>
        <p className="text-[13px] text-[var(--fg)]">
          {anyOk ? "Bestandene Varianten unten – trotzdem bekannte Forschungsdaten, kein Holdout." :
            <>Alle {run.variants.length} Varianten verlieren über {run.coverage.sessions} Sessions nach Gebühren und Slippage – auch bei geänderter Verwaltung (5 Pläne).
              {comboAcc && <> Der Kombi-Scalper findet {num(comboAcc.tradesPerSession, 1)} Trades je Session ({comboAcc.trades} statt {v1?.metrics.trades ?? "–"} bei V1), verliert aber {money(comboAcc.metrics.net, 0)}.</>}
              {" "}Beste der {mt.cells} Zellen mit ≥ 30 Trades (von {run.cells.length}): {mt.candidate} mit t = {num(mt.candidateT, 2)} (Holm-p {num(mt.holm, 2)}) – keine ist statistisch von null verschieden.</>}
        </p>
        <ul className="mt-2 grid gap-1 text-[12px] sm:grid-cols-2">
          {verdicts.map(({ v, ok, reasons }) => (
            <li key={v.id} className="flex items-baseline gap-2">
              <span aria-hidden className="inline-block h-2.5 w-2.5 shrink-0 rounded-sm" style={{ background: SERIES_COLOR[v.id] }} />
              <button onClick={() => onVariant(v.id)} className="text-left text-[var(--fg)] hover:underline">{v.label}</button>
              <span className={ok ? "text-[var(--key)]" : "text-[var(--red)]"}>{ok ? "✓ besteht" : `✗ ${reasons.slice(0, 2).join(" · ")}`}</span>
            </li>
          ))}
        </ul>
      </Card>

      <Card title="Kennzahlen gegen NY POC REACTION V1" testid="scalp-compare"
        right={<Seg value={account} onChange={onAccount} opts={SCALP_ACCOUNTS} label="Konto" />}>
        <div className="overflow-x-auto">
          <table className="w-full min-w-[1180px] text-[12px]">
            <thead><tr className="text-[var(--fg-dim)]">
              {["", "Trades", "je Session", "Ø Halten", "Netto", "PF", "Treffer", "Erwartung", "Max. DD", "Verlustserie", "mehrdeutig", "Stress 1 T", "2 T", "3 T", "ohne 5 beste Tage", "MC Verlust-P"]
                .map((h, i) => <th key={i} className={cn("py-1 font-normal", i ? "text-right" : "text-left")}>{h}</th>)}
            </tr></thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.id} className={cn("mono border-t border-[var(--line)]", r.v1 && "bg-[var(--bg-2)]")} data-testid={`scalp-cmp-${r.id}`}>
                  <td className="py-1 pr-2 font-sans text-[var(--fg)]"><span aria-hidden className="mr-1.5 inline-block h-2.5 w-2.5 rounded-sm align-middle" style={{ background: SERIES_COLOR[r.id] }} />
                    {r.v1 ? <b>{r.label}</b> : <button onClick={() => onVariant(r.id)} className="hover:underline">{r.label}</button>}</td>
                  <td className="text-right">{r.trades}</td><td className="text-right">{num(r.tradesPerSession, 2)}</td><td className="text-right">{r.holdMin == null ? "–" : `${num(r.holdMin, 1)} min`}</td>
                  <td className={cn("text-right font-semibold", tone(r.net))}>{money(r.net, 0)}</td><td className="text-right">{num(r.pf, 2)}</td>
                  <td className="text-right">{r.winRate == null ? "–" : `${num(r.winRate, 1)} %`}</td><td className={cn("text-right", tone(r.expectancy))}>{money(r.expectancy)}</td>
                  <td className="text-right text-[var(--red)]">{money(-r.maxDd, 0)}</td><td className="text-right">{r.losingStreak}</td><td className="text-right">{r.ambiguous}</td>
                  {r.stress.map((s, i) => <td key={i} className={cn("text-right", tone(s))}>{s == null ? "–" : money(s, 0)}</td>)}
                  <td className={cn("text-right", tone(r.withoutBest5))}>{r.withoutBest5 == null ? "–" : money(r.withoutBest5, 0)}</td>
                  <td className="text-right">{r.mcLossPct == null ? "–" : `${num(r.mcLossPct, 1)} %`}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <p className="mt-2 text-[11px] text-[var(--fg-dim)]">
          Festes Ziel 1,5 R (V1: 2 R), 1 MNQ, max. 1 Position je Konto. Kostenstress, „ohne 5 beste Tage“ und Monte Carlo (Tagesblock, 10 000 Läufe) nur für das gemeinsame Konto.
          „je Session“ bei V1 = Trades / auswertbare Sessions ({v1?.sessions ?? "–"}; London/NY je Hälfte angenähert). Mehrdeutig = Kerze berührte Stop und Ziel (Stop gewertet).
        </p>
      </Card>

      <Card title="Kumuliertes Netto je Handelstag · gemeinsames Konto" testid="scalp-cum"><CumChart run={run} /></Card>

      <div className="grid gap-3 lg:grid-cols-2">
        <Card title="Monate · Netto je Variante (USD)" testid="scalp-months"><MonthMatrix run={run} /></Card>
        <Card title="Datenbasis">
          <ul className="space-y-1 text-[12px] text-[var(--fg)]">
            <li>{run.coverage.sessions} Sessions (London {run.coverage.london}, New York {run.coverage.newYork}), Footprint vollständig in {run.coverage.footprintComplete}, fehlende Minuten {run.coverage.missingFootprintMinutes}.</li>
            <li>Heavy Absorption auswertbar in {run.coverage.haEvaluableSessions} Sessions (ab Minute 100). LVN-Vortagsprofil in {run.coverage.withLvn} Sessions mit mindestens einer LVN.</li>
            <li>Signale: {run.variants.map((v) => `${shortLabel(v.label)} ${v.signals}`).join(" · ")}</li>
          </ul>
          <ul className="mt-2 list-disc pl-5 text-[11px] text-[var(--fg-dim)]">{run.notes.map((n) => <li key={n}>{n}</li>)}</ul>
        </Card>
      </div>
    </>
  );
}

function CumChart({ run }: { run: ScalpRun }) {
  const ref = useRef<HTMLDivElement | null>(null);
  const series = useMemo(() => [
    ...(run.v1 ? [{ id: "v1", name: "NY POC V1", data: cumulative(run.v1.daily) }] : []),
    ...run.variants.map((v) => ({ id: v.id, name: shortLabel(v.label), data: cumulative(v.daily) })),
  ], [run]);
  useEffect(() => {
    if (!ref.current) return;
    const chart = echarts.init(ref.current);
    chart.setOption({
      animationDuration: 500,
      grid: { left: 70, right: 70, top: 34, bottom: 28 },
      legend: { top: 0, textStyle: { color: "#a9c3cf", fontSize: 11 }, itemWidth: 14, itemHeight: 3 },
      tooltip: { trigger: "axis", backgroundColor: "#0a1a30", borderColor: "#1d3654", textStyle: { color: "#eefcf6", fontSize: 11 },
        valueFormatter: (v: unknown) => (typeof v === "number" ? `${money(v, 0)} USD` : "–") },
      xAxis: { type: "time", axisLine: { lineStyle: { color: "#1d3654" } }, axisLabel: { color: "#6b8399", fontSize: 10 }, splitLine: { show: false } },
      yAxis: { type: "value", axisLabel: { color: "#6b8399", fontSize: 10, formatter: (v: number) => money(v, 0) }, splitLine: { lineStyle: { color: "#14273f" } } },
      series: series.map((s) => ({
        name: s.name, type: "line", showSymbol: false, data: s.data.map((p) => [p.day, p.value]),
        lineStyle: { width: s.id === "v1" ? 2.5 : 1.6, color: SERIES_COLOR[s.id], type: s.id === "combo" ? "dashed" : "solid" }, itemStyle: { color: SERIES_COLOR[s.id] },
        endLabel: { show: true, color: "#a9c3cf", fontSize: 10, formatter: (p: { value: [string, number] }) => `${s.name} ${money(p.value[1], 0)}` },
        emphasis: { focus: "series" }, labelLayout: { moveOverlap: "shiftY" },
      })),
    });
    const ro = new ResizeObserver(() => chart.resize());
    ro.observe(ref.current);
    return () => { ro.disconnect(); chart.dispose(); };
  }, [series]);
  return <div ref={ref} style={{ height: 380 }} role="img" aria-label="Kumuliertes Netto je Handelstag für V1 und alle Scalper-Varianten" />;
}

function MonthMatrix({ run }: { run: ScalpRun }) {
  const months = useMemo(() => [...new Set(run.variants.flatMap((v) => v.monthly.map((m) => m.key)).concat(run.v1?.monthly.map((m) => m.key) ?? []))].sort(), [run]);
  const lines = [...(run.v1 ? [{ id: "v1", label: "NY POC V1", monthly: run.v1.monthly }] : []), ...run.variants.map((v) => ({ id: v.id, label: shortLabel(v.label), monthly: v.monthly }))];
  const maxAbs = Math.max(1, ...lines.flatMap((l) => l.monthly.map((m) => Math.abs(m.net))));
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-[11px]">
        <thead><tr className="text-[var(--fg-dim)]"><th className="text-left font-normal" />{months.map((m) => <th key={m} className="px-0.5 font-normal">{m.slice(5)}</th>)}</tr></thead>
        <tbody>{lines.map((l) => (
          <tr key={l.id}><td className="pr-2 text-[var(--fg)]">{l.label}</td>
            {months.map((k) => { const m = l.monthly.find((x) => x.key === k); return (
              <td key={k} className="nyp-cell mono px-0.5 py-0.5 text-center" title={m ? `${l.label} ${k}: ${money(m.net)} USD · ${m.trades} Trades` : `${l.label} ${k}: kein Trade`}>
                <div className="rounded px-0.5 py-1 text-[10px] text-[var(--fg)]" style={{ background: pnlFill(m?.net ?? 0, maxAbs) }}>{m ? num(m.net, 0) : "·"}</div>
              </td>); })}
          </tr>
        ))}</tbody>
      </table>
    </div>
  );
}

// =============================================================================================
// Variante
// =============================================================================================

function VariantTab({ run, v, onVariant, onReplay }: { run: ScalpRun; v: ScalpVariant; onVariant: (v: string) => void; onReplay: (variant: string, plan: ScalpPlanId, rid: number) => void }) {
  const [trades, setTrades] = useState<NyPocTrade[] | null>(null);
  const [mcKey, setMcKey] = useState("dayblock");
  useEffect(() => { const ac = new AbortController(); setTrades(null); scalpApi.trades(run.runId, v.id, "fixed", ac.signal).then(setTrades).catch(() => setTrades([])); return () => ac.abort(); }, [run.runId, v.id]);
  const a = accountOf(v)!;
  const m = a.metrics;
  const series = useMemo(() => equityOf(trades ?? []), [trades]);
  const mc = v.monteCarlo;
  const mm = mc.methods.find((x) => x.key === mcKey) ?? mc.methods[0];
  const obs = useMemo(() => {
    if (mm?.key === "dayblock") { const o = [0]; let c = 0; for (const d of v.daily) { c += d.net; o.push(c); } return o; }
    const o = [0]; let c = 0; for (const t of [...(trades ?? [])].sort((x, y) => x.exitUtc.localeCompare(y.exitUtc))) { c += t.net; o.push(c); } return o;
  }, [mm?.key, v.daily, trades]);
  const sorted = [...(trades ?? [])].sort((x, y) => x.net - y.net);
  const bins = (h: { from: number; to: number; count: number }[]) => ({ bins: h.map((b) => b.count), min: h[0]?.from ?? 0, max: h[h.length - 1]?.to ?? 1 });
  const vd = verdictOf(v);
  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <Seg value={v.id} onChange={onVariant} opts={run.variants.map((x) => ({ key: x.id, label: shortLabel(x.label) }))} label="Variante" />
        <span className="text-[13px] font-semibold text-[var(--fg)]">{v.label}</span>
        <span className="ml-auto flex gap-1.5">
          {sorted[sorted.length - 1] && <button onClick={() => onReplay(v.id, "fixed", sorted[sorted.length - 1].reactionId)} className="h-8 rounded-md border border-[var(--key)] px-2.5 text-[12px] text-[var(--key)] hover:bg-[var(--panel-3)]">Bester Trade {money(sorted[sorted.length - 1].net, 0)} ▸</button>}
          {sorted[0] && <button onClick={() => onReplay(v.id, "fixed", sorted[0].reactionId)} className="h-8 rounded-md border border-[var(--red)] px-2.5 text-[12px] text-[var(--red)] hover:bg-[var(--panel-3)]">Schlechtester {money(sorted[0].net, 0)} ▸</button>}
        </span>
      </div>
      <p className={cn("text-[12px]", vd.ok ? "text-[var(--key)]" : "text-[var(--red)]")}>{vd.ok ? "Besteht alle Prüfungen." : `Fällt durch: ${vd.reasons.join(" · ")}.`}</p>
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-4 xl:grid-cols-8" data-testid="scalp-kpis">
        <Tile label="Netto nach Kosten" value={money(m.net, 0)} cls={tone(m.net)} sub={`${m.trades} Trades · ${num(a.tradesPerSession, 2)} je Session`} />
        <Tile label="Profit-Faktor" value={num(m.profitFactor, 2)} />
        <Tile label="Trefferquote" value={m.winRate == null ? "–" : `${num(m.winRate, 1)} %`} sub={`Gewinnschwelle bei 1,5 R ≈ 40 %`} />
        <Tile label="Erwartung / Trade" value={money(m.expectancy)} cls={tone(m.expectancy)} sub={`Ø ${num(m.avgR, 2)} R`} />
        <Tile label="Max. Drawdown" value={money(-m.maxDrawdown, 0)} cls="text-[var(--red)]" sub={`intraday ${money(-m.intradayMaxDrawdown, 0)}`} />
        <Tile label="Verlustserie" value={`${m.maxLosingStreak}`} sub={`Gewinnserie ${m.maxWinningStreak}`} />
        <Tile label="Ø Haltedauer" value={m.avgHoldMinutes == null ? "–" : `${num(m.avgHoldMinutes, 1)} min`} sub={`mehrdeutig ${m.ambiguous}`} />
        <Tile label="Signale" value={`${v.signals}`} sub={`Long ${v.signalsLong} · Short ${v.signalsShort}`} />
      </div>
      <Card title="Equity & Drawdown · gemeinsames Konto, festes Ziel">{trades ? <EquityPanel series={series} height={380} /> : <div className="h-[380px] animate-pulse rounded bg-[var(--bg-2)]" />}</Card>
      <div className="grid gap-3 xl:grid-cols-[minmax(0,0.82fr)_minmax(0,1.18fr)]">
        <Card title="Monate & Quartale"><MonthHeatmap monthly={v.monthly} quarterly={quartersOf(v.monthly)} /></Card>
        <Card title="Tages-PnL"><DayCalendar daily={v.daily} onDay={(d) => { const t = trades?.find((x) => x.day === d); if (t) onReplay(v.id, "fixed", t.reactionId); }} /></Card>
      </div>
      <div className="grid gap-3 lg:grid-cols-3">
        <Card title="Konten getrennt und gemeinsam">
          <SmallTable head={["Konto", "Trades", "je Session", "Netto", "PF", "Treffer", "MaxDD"]}
            rows={v.plans[0].accounts.map((x) => [x.label, x.trades, num(x.tradesPerSession, 2), <span className={tone(x.metrics.net)}>{money(x.metrics.net, 0)}</span>, num(x.metrics.profitFactor, 2), `${num(x.metrics.winRate, 1)} %`, money(-x.metrics.maxDrawdown, 0)])} />
          <SmallTable head={["Richtung", "Trades", "Netto", "PF"]} rows={[["Long", v.long.trades, <span className={tone(v.long.net)}>{money(v.long.net, 0)}</span>, num(v.long.profitFactor, 2)], ["Short", v.short.trades, <span className={tone(v.short.net)}>{money(v.short.net, 0)}</span>, num(v.short.profitFactor, 2)]]} />
        </Card>
        <Card title="Kostenstress & beste Tage">
          <SmallTable head={["Slippage je Seite", "Trades", "Netto", "PF", "MaxDD"]} rows={v.costStress.map((c) => [`${c.slippageTicks} Tick`, c.trades, <span className={tone(c.net)}>{money(c.net, 0)}</span>, num(c.profitFactor, 2), money(-c.maxDrawdown, 0)])} />
          <SmallTable head={["ohne beste", "1 Tag", "3 Tage", "5 Tage", "10 Tage"]} rows={[["Netto", ...["1", "3", "5", "10"].map((k) => <span className={tone(v.withoutBestDays[k])}>{money(v.withoutBestDays[k] ?? null, 0)}</span>)]]} />
        </Card>
        <Card title="Verworfene Signale (gemeinsames Konto)">
          <SmallTable head={["Grund", "Anzahl"]} rows={Object.entries(v.plans[0].skips).sort((x, y) => y[1] - x[1]).map(([k, n]) => [k, n])} />
          {Object.keys(v.comboOrigin).length > 0 && <SmallTable head={["Kombi-Trades aus", "Trades"]} rows={Object.entries(v.comboOrigin).sort((x, y) => y[1] - x[1]).map(([k, n]) => [k, n])} />}
        </Card>
      </div>
      {mm && (
        <Card title={`Monte Carlo · ${mm.label}`} right={<Seg value={mcKey} onChange={setMcKey} opts={mc.methods.map((x) => ({ key: x.key, label: x.label.split(" (")[0] }))} label="Verfahren" />}>
          <div className="mb-2 grid grid-cols-2 gap-2 sm:grid-cols-4">
            <Tile label="Verlustwahrscheinlichkeit" value={`${num(mm.lossProbability, 1)} %`} cls={mm.lossProbability > 5 ? "text-[var(--red)]" : "text-[var(--key)]"} />
            <Tile label="Netto P5 · Median · P95" value={<span className="text-[15px]">{money(mm.finalNet.p5, 0)} · {money(mm.finalNet.p50, 0)} · {money(mm.finalNet.p95, 0)}</span>} />
            <Tile label="MaxDD Median · P95" value={<span className="text-[15px]">{money(-mm.maxDrawdown.p50, 0)} · {money(-mm.maxDrawdown.p95, 0)}</span>} cls="text-[var(--red)]" />
            <Tile label="Läufe · Seed" value={<span className="text-[15px]">{num(mc.iterations, 0)} · {mc.seed}</span>} />
          </div>
          <div className="grid gap-3 lg:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)]">
            <McFan m={mm} observed={obs} height={300} />
            <Histogram {...bins(mm.netHistogram)} p5={mm.finalNet.p5} median={mm.finalNet.p50} p95={mm.finalNet.p95} reference={mc.observedNet} referenceLabel="beobachtet" ariaLabel="Histogramm Endergebnis" />
          </div>
        </Card>
      )}
    </>
  );
}

function SmallTable({ head, rows }: { head: string[]; rows: React.ReactNode[][] }) {
  return (
    <table className="mb-2 w-full text-[12px]">
      <thead><tr className="text-[var(--fg-dim)]">{head.map((h, i) => <th key={i} className={cn("font-normal", i ? "text-right" : "text-left")}>{h}</th>)}</tr></thead>
      <tbody>{rows.map((r, i) => <tr key={i} className="mono border-t border-[var(--line)]">{r.map((c, j) => <td key={j} className={cn("py-0.5", j ? "text-right" : "font-sans text-[var(--fg)]")}>{c}</td>)}</tr>)}</tbody>
    </table>
  );
}

// =============================================================================================
// Management
// =============================================================================================

function ManageTab({ run, onCell }: { run: ScalpRun; onCell: (v: string, p: ScalpPlanId) => void }) {
  const [metric, setMetric] = useState<"net" | "pf" | "exp">("net");
  const maxAbs = Math.max(1, ...run.variants.flatMap((v) => v.plans.map((p) => Math.abs(accountOf(v, p.plan)?.metrics.net ?? 0))));
  const mt = run.multipleTesting;
  return (
    <>
      <Card title="Gleiche Einstiege, fünf Ausstiegsregeln · gemeinsames Konto" testid="scalp-manage"
        right={<Seg value={metric} onChange={setMetric} opts={[{ key: "net", label: "Netto" }, { key: "pf", label: "Profit-Faktor" }, { key: "exp", label: "Erwartung" }]} label="Kennzahl" />}>
        <div className="overflow-x-auto">
          <table className="w-full min-w-[820px] text-[12px]">
            <thead><tr className="text-[var(--fg-dim)]"><th className="text-left font-normal" />{SCALP_PLANS.map((p) => <th key={p.id} className="px-1 text-center font-normal">{p.label}</th>)}</tr></thead>
            <tbody>{run.variants.map((v) => (
              <tr key={v.id}><td className="pr-2 text-[var(--fg)]">{v.label}</td>
                {SCALP_PLANS.map((p) => { const a = accountOf(v, p.id); const m = a?.metrics; return (
                  <td key={p.id} className="p-0.5">
                    <button onClick={() => onCell(v.id, p.id)} data-testid={`scalp-cell-${v.id}-${p.id}`}
                      className="nyp-cell w-full rounded px-1 py-1.5 text-center transition-transform hover:scale-[1.03]" style={{ background: pnlFill(m?.net ?? 0, maxAbs) }}
                      title={m ? `${v.label} · ${p.label}: Netto ${money(m.net)} · PF ${num(m.profitFactor, 2)} · ${m.trades} Trades · Treffer ${num(m.winRate, 1)} % · MaxDD ${money(m.maxDrawdown, 0)} · Ø ${num(m.avgHoldMinutes, 1)} min` : ""}>
                      <div className="mono text-[13px] font-semibold text-[var(--fg)]">{!m ? "–" : metric === "net" ? money(m.net, 0) : metric === "pf" ? num(m.profitFactor, 2) : money(m.expectancy)}</div>
                      <div className="text-[10px] text-[var(--fg-dim)]">{m ? `${m.trades} Tr · ${num(m.winRate, 0)} % · ${num(m.avgHoldMinutes, 0)} min` : ""}</div>
                    </button>
                  </td>); })}
              </tr>
            ))}</tbody>
          </table>
        </div>
        <ul className="mt-2 list-disc pl-5 text-[11px] text-[var(--fg-dim)]">
          <li>Break-even: ab erstem 1m-Schluss mit ≥ +1 R Stop auf Einstieg, gültig ab der nächsten Kerze. Struktur: bestätigtes Swing-Tief/-Hoch (2/2) − 1 Tick ab +1 R. ATR: Schluss ∓ 2 × ATR 14 ab +1 R. Zeit: spätestens Schluss der 10. Kerze.</li>
          <li>Stops nur enger, nie rückwirkend. Feste Größe 1 MNQ – keine Positionsvergrößerung, kein Martingale. Klick auf eine Zelle öffnet ihre Trades im Journal.</li>
        </ul>
      </Card>
      <Card title="Mehrfachtest über alle Zellen" testid="scalp-mt">
        <div className="grid grid-cols-2 gap-2 sm:grid-cols-5">
          <Tile label="Bester Kandidat (≥ 30 Trades)" value={<span className="text-[14px]">{mt.candidate}</span>} sub={`${mt.candidateN} Trades · Ø ${money(mt.candidateMean)}`} />
          <Tile label="t-Statistik" value={num(mt.candidateT, 2)} cls={mt.candidateT > 2 ? "text-[var(--key)]" : "text-[var(--red)]"} sub={`roh p ${num(mt.rawP, 3)}`} />
          <Tile label="Holm p" value={num(mt.holm, 2)} cls="text-[var(--red)]" />
          <Tile label="Benjamini-Hochberg q" value={num(mt.bhQ, 2)} cls="text-[var(--red)]" />
          <Tile label="Reality Check p" value={num(mt.realityCheckP, 2)} cls="text-[var(--red)]" sub={`${mt.cellsP05} Zellen p < 0,05 (Zufall ≈ ${num(mt.expectedP05, 1)})`} />
        </div>
        <table className="mt-2 w-full text-[11px]"><tbody>{run.cells.slice(0, 12).map((c, i) => <tr key={c.key} className="mono border-t border-[var(--line)]"><td className="py-0.5 pr-2 text-[var(--fg-dim)]">{i + 1}</td><td className="font-sans text-[var(--fg)]">{c.key}</td><td className="text-right">{c.n}</td><td className={cn("text-right", tone(c.mean))}>{money(c.mean)}</td><td className="text-right">t {num(c.t, 2)}</td><td className="text-right">p {num(c.p, 3)}</td></tr>)}</tbody></table>
        <ul className="mt-2 list-disc pl-5 text-[11px] text-[var(--fg-dim)]">{mt.notes.map((n) => <li key={n}>{n}</li>)}</ul>
      </Card>
    </>
  );
}

// =============================================================================================
// Journal
// =============================================================================================

const PAGE = 250;
function JournalTab({ run, variant, plan, onPick, onReplay }: { run: ScalpRun; variant: string; plan: ScalpPlanId; onPick: (v: string, p: ScalpPlanId) => void; onReplay: (variant: string, plan: ScalpPlanId, rid: number) => void }) {
  const [trades, setTrades] = useState<NyPocTrade[] | null>(null);
  const [sess, setSess] = useState("alle"), [side, setSide] = useState("alle"), [exit, setExit] = useState("alle"), [sort, setSort] = useState<"time" | "net">("time");
  const [shown, setShown] = useState(PAGE);
  useEffect(() => { const ac = new AbortController(); setTrades(null); setShown(PAGE); scalpApi.trades(run.runId, variant, plan, ac.signal).then(setTrades).catch(() => setTrades([])); return () => ac.abort(); }, [run.runId, variant, plan]);
  const rows = useMemo(() => (trades ?? [])
    .filter((t) => (sess === "alle" || t.session === sess) && (side === "alle" || t.side === side) && (exit === "alle" || t.exitReason === exit))
    .sort((a, b) => (sort === "net" ? a.net - b.net : a.entryUtc.localeCompare(b.entryUtc))), [trades, sess, side, exit, sort]);
  const sum = rows.reduce((a, t) => a + t.net, 0);
  const exits = [...new Set((trades ?? []).map((t) => t.exitReason))];
  const vLabel = (id: string) => shortLabel(run.variants.find((v) => v.id === id)?.label ?? id);
  return (
    <Card title={`Journal · ${run.variants.find((v) => v.id === variant)?.label ?? variant} · ${SCALP_PLANS.find((p) => p.id === plan)?.label}`} testid="scalp-journal"
      right={<span className={cn("mono text-[12px] font-semibold", tone(sum))}>{rows.length} Trades · {money(sum)}</span>}>
      <div className="mb-2 flex flex-wrap gap-3">
        <Seg value={variant} onChange={(v) => onPick(v, plan)} opts={run.variants.map((x) => ({ key: x.id, label: shortLabel(x.label) }))} label="Variante" />
        <Seg value={plan} onChange={(p) => onPick(variant, p)} opts={SCALP_PLANS.map((p) => ({ key: p.id, label: p.short }))} label="Plan" />
      </div>
      <div className="mb-2 flex flex-wrap gap-3">
        <Seg value={sess} onChange={setSess} opts={[{ key: "alle", label: "alle Sessions" }, { key: "London", label: "London" }, { key: "NewYork", label: "New York" }]} label="Session" />
        <Seg value={side} onChange={setSide} opts={[{ key: "alle", label: "Long + Short" }, { key: "Long", label: "Long" }, { key: "Short", label: "Short" }]} label="Richtung" />
        <Seg value={exit} onChange={setExit} opts={[{ key: "alle", label: "alle Exits" }, ...exits.map((e) => ({ key: e, label: exitShort(e) }))]} label="Ausstieg" />
        <Seg value={sort} onChange={setSort} opts={[{ key: "time", label: "Zeit" }, { key: "net", label: "Ergebnis" }]} label="Sortierung" />
      </div>
      {!trades ? <div className="h-[300px] animate-pulse rounded bg-[var(--bg-2)]" /> : (
        <div className="max-h-[640px] overflow-y-auto">
          <table className="w-full text-[12px]">
            <thead className="sticky top-0 bg-[var(--panel)]"><tr className="text-[var(--fg-dim)]">
              {["#", "Tag", "Session", "Richtung", "Signal", "Einstieg", "SL", "Ziel", "Ausstieg", "Grund", "R", "MAE", "MFE", "Netto", ""].map((h, i) => <th key={i} className={cn("py-1 font-normal", i >= 5 ? "text-right" : "text-left")}>{h}</th>)}
            </tr></thead>
            <tbody>
              {rows.slice(0, shown).map((t) => {
                const r = t.rPoints ? ((t.exit - t.entry) * (t.side === "Long" ? 1 : -1)) / t.rPoints : null;
                return (
                  <tr key={t.reactionId} onClick={() => onReplay(variant, plan, t.reactionId)} className="mono cursor-pointer border-t border-[var(--line)] transition-colors hover:bg-[var(--panel-3)]" data-testid={`scalp-row-${t.reactionId}`}>
                    <td className="py-1 text-[var(--fg-faint)]">{t.reactionId}</td><td>{deDay(t.day)}</td><td className="font-sans">{sessLabel(t.session)}</td>
                    <td className={t.side === "Long" ? "text-[var(--key)]" : "text-[var(--red)]"}>{t.side}</td><td className="font-sans">{vLabel(t.setup)}</td>
                    <td className="text-right">{num(t.entry, 2)}</td><td className="text-right">{num(t.initialStop, 2)}</td><td className="text-right">{num(t.target, 2)}</td><td className="text-right">{num(t.exit, 2)}</td>
                    <td className="text-right font-sans">{exitShort(t.exitReason)}{t.ambiguous ? " ⚠" : ""}</td>
                    <td className="text-right">{num(r, 2)}</td><td className="text-right">{num(t.maePoints, 2)}</td><td className="text-right">{num(t.mfePoints, 2)}</td>
                    <td className={cn("text-right font-semibold", tone(t.net))}>{money(t.net)}</td><td className="text-right text-[var(--cyan)]">▸</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
          {rows.length > shown && <button onClick={() => setShown((s) => s + PAGE)} className="mt-2 h-8 w-full rounded-md border border-[var(--line-2)] text-[12px] text-[var(--fg-dim)] hover:text-[var(--fg)]">weitere {Math.min(PAGE, rows.length - shown)} von {rows.length - shown} anzeigen</button>}
        </div>
      )}
      <p className="mt-2 text-[11px] text-[var(--fg-dim)]">⚠ = Kerze berührte Stop und Ziel (Stop gewertet). Klick öffnet das Replay mit Entscheidungsspur.</p>
    </Card>
  );
}

export const exitShort = (r: string) => ({ TakeProfit: "TP", StopLoss: "SL", SessionClose: "Close", BreakEven: "BE", TrailingStop: "Trail", TimeExit: "Zeit", EndOfData: "Ende" } as Record<string, string>)[r] ?? r;
