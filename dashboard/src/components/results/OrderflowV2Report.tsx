// Ergebnisseite Smart Orderflow V2 (docs/SMART_ORDERFLOW_V2_RULES.md): Überblick | Vergleich | Regime | POI | Indikatoren | Ausstiege | Robustheit | Journal.
// Nur gespeicherte Simulationswerte; Urteil aus den vorab festgelegten Kriterien, nicht geschönt. Keine Orders, keine Live-Steuerung.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { equityOf, type NyPocPeriodRow, type NyPocTrade } from "@/lib/nypocApi";
import {
  INDICATOR_NAMES, OFV2_ACCOUNTS, REGIMES, REGIME_COLOR, STRATEGY_LABEL, accOf, cellOf, ofv2Api, verdict,
  type OfV2AccountKey, type OfV2Journal, type OfV2Run, type OfV2Side,
} from "@/lib/ofv2Api";
import { EquityPanel } from "./RunResults";
import { DayCalendar, McFan, MonthHeatmap } from "./nypocCharts";

export type V2Tab = "overview" | "compare" | "regime" | "poi" | "indicators" | "exits" | "robust" | "journal";
export const V2_TABS: { key: V2Tab; label: string }[] = [
  { key: "overview", label: "Überblick" }, { key: "compare", label: "Vergleich" }, { key: "regime", label: "Regime" }, { key: "poi", label: "POI" },
  { key: "indicators", label: "Indikatoren" }, { key: "exits", label: "Ausstiege" }, { key: "robust", label: "Robustheit" }, { key: "journal", label: "Journal" },
];
export type V2Kind = "all" | "traded" | "filtered" | "priority" | "skipped";
export interface V2State { tab: V2Tab; config: string; account: OfV2AccountKey; kind: V2Kind }

const f2 = (v: number | null | undefined) => (v == null ? "–" : (Math.abs(v) < 0.005 ? 0 : v).toFixed(2).replace(".", ","));
const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");
const deDay = (d: string | null | undefined) => (d ? d.split("-").reverse().join(".") : "–");
const pct = (v: number | null | undefined) => (v == null ? "–" : `${num(v, 1)} %`);
const quarters = (m: NyPocPeriodRow[]): NyPocPeriodRow[] => {
  const g = new Map<string, NyPocPeriodRow>();
  for (const x of m) {
    const k = `${x.key.slice(0, 4)}-Q${Math.floor((Number(x.key.slice(5, 7)) - 1) / 3) + 1}`;
    const o = g.get(k) ?? { key: k, trades: 0, net: 0, profitFactor: null, winRate: null, maxDrawdown: 0 };
    g.set(k, { ...o, trades: o.trades + x.trades, net: Math.round((o.net + x.net) * 100) / 100 });
  }
  return [...g.values()];
};

export function OrderflowV2Report({ runId, state, onState, onBack, onReplay }: {
  runId: string; state: V2State; onState: (p: Partial<V2State>) => void; onBack: () => void; onReplay: (config: string, signal: number) => void;
}) {
  const [run, setRun] = useState<OfV2Run | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setRun(null); setErr(null);
    ofv2Api.run(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId]);
  if (err) return <Frame onBack={onBack}><p className="text-[13px] text-[var(--red)]" role="alert">{err}</p></Frame>;
  if (!run) return <Frame onBack={onBack}><div className="h-[460px] animate-pulse rounded-lg bg-[var(--panel)]" /></Frame>;
  const convincing = run.cells.filter((c) => c.convincing).length;
  return (
    <Frame onBack={onBack}>
      <header className="flex flex-wrap items-center gap-x-3 gap-y-1.5 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="v2-head">
        <span className="text-[16px] font-semibold text-[var(--fg)]">{run.strategy}</span>
        <Chip>{run.coverage.sessions} Sessions · {deDay(run.from)} – {deDay(run.to)}</Chip>
        <Chip>1 MNQ · max. 1 Position · {money(run.feePerSide)} USD/Seite · {run.slippageTicks} Tick</Chip>
        <Chip tone="gold" title={run.rulesDoc}>Regeln vor dem Lauf festgelegt · kein Holdout</Chip>
        <span className={cn("ml-auto rounded-full px-2.5 py-0.5 text-[12px] font-semibold", convincing ? "bg-[var(--key)] text-[var(--bg)]" : "border border-[var(--red)] text-[var(--red)]")} data-testid="v2-verdict">
          {convincing ? `${convincing} von ${run.cells.length} Konfigurationen erfüllen alle Kriterien` : "Keine Konfiguration erfüllt alle Kriterien"}
        </span>
      </header>
      <nav role="tablist" className="flex flex-wrap gap-1" data-testid="v2-tabs">
        {V2_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={state.tab === t.key} onClick={() => onState({ tab: t.key })} data-testid={`v2-tab-${t.key}`}
            className={cn("h-8 rounded-md px-4 text-[13px] transition-colors duration-150", state.tab === t.key ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)] ring-1 ring-[var(--cyan)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </nav>
      <div key={state.tab} className="report-fade space-y-3">
        {state.tab === "overview" && <Overview run={run} state={state} onState={onState} onReplay={onReplay} />}
        {state.tab === "compare" && <Compare run={run} onPick={(id) => onState({ tab: "overview", config: id })} />}
        {state.tab === "regime" && <RegimeTab run={run} />}
        {state.tab === "poi" && <PoiTab run={run} />}
        {state.tab === "indicators" && <IndicatorTab run={run} />}
        {state.tab === "exits" && <ExitTab run={run} state={state} onState={onState} />}
        {state.tab === "robust" && <RobustTab run={run} state={state} onState={onState} />}
        {state.tab === "journal" && <JournalTab run={run} state={state} onState={onState} onReplay={onReplay} />}
      </div>
    </Frame>
  );
}

function Frame({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-3" data-testid="v2-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="v2-back">← Alle Ergebnisse</button>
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
      {(title || right) && <div className="mb-2 flex flex-wrap items-center gap-2"><h3 className="text-[13px] font-semibold text-[var(--fg)]">{title}</h3>{right && <div className="ml-auto flex flex-wrap gap-2">{right}</div>}</div>}
      {children}
    </section>
  );
}
function Tile({ label, value, cls, sub }: { label: string; value: React.ReactNode; cls?: string; sub?: React.ReactNode }) {
  return (
    <div className="nyp-tile rounded-lg border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2">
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
function ConfigSelect({ run, value, onChange }: { run: OfV2Run; value: string; onChange: (id: string) => void }) {
  return (
    <select value={value} onChange={(e) => onChange(e.target.value)} aria-label="Konfiguration" data-testid="v2-config"
      className="h-7 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]">
      {run.configs.map((c) => <option key={c.id} value={c.id}>{c.no}. {c.label}</option>)}
    </select>
  );
}
function Table({ head, rows, testid, onRow }: { head: string[]; rows: React.ReactNode[][]; testid?: string; onRow?: (i: number) => void }) {
  return (
    <div className="overflow-x-auto" data-testid={testid}>
      <table className="w-full text-[12px]">
        <thead><tr className="text-[var(--fg-dim)]">{head.map((h, i) => <th key={i} className={cn("py-1 pr-2 font-normal", i ? "text-right" : "text-left")}>{h}</th>)}</tr></thead>
        <tbody>{rows.map((r, i) => (
          <tr key={i} onClick={onRow ? () => onRow(i) : undefined} className={cn("mono border-t border-[var(--line)]", onRow && "cursor-pointer transition-colors hover:bg-[var(--panel-3)]")}>
            {r.map((c, j) => <td key={j} className={cn("py-1 pr-2", j ? "text-right" : "font-sans text-[var(--fg)]")}>{c}</td>)}
          </tr>))}</tbody>
      </table>
    </div>
  );
}
const sideCells = (s: OfV2Side) => [s.n, <span className={tone(s.net)}>{money(s.net, 0)}</span>, <span className={tone(s.expectancy)}>{f2(s.expectancy)}</span>, pct(s.winRate), f2(s.profitFactor)];

// =============================================================================================
// Überblick
// =============================================================================================
function Overview({ run, state, onState, onReplay }: { run: OfV2Run; state: V2State; onState: (p: Partial<V2State>) => void; onReplay: (config: string, signal: number) => void }) {
  const c = cellOf(run, state.config);
  const a = accOf(c, state.account);
  const m = a.metrics;
  const [trades, setTrades] = useState<NyPocTrade[]>([]);
  useEffect(() => {
    const ac = new AbortController();
    ofv2Api.trades(run.runId, c.id, ac.signal).then(setTrades).catch(() => setTrades([]));
    return () => ac.abort();
  }, [run.runId, c.id]);
  const shown = useMemo(() => (state.account === "Beide" ? trades : trades.filter((t) => t.session === state.account)), [trades, state.account]);
  const eq = useMemo(() => equityOf(shown), [shown]);
  const v = verdict(c);
  const v1 = cellOf(run, "s1-ny-poc");
  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <ConfigSelect run={run} value={c.id} onChange={(id) => onState({ config: id })} />
        <Seg value={state.account} onChange={(x) => onState({ account: x })} opts={OFV2_ACCOUNTS} label="Konto" />
        <span className={cn("ml-auto text-[12px] font-semibold", v.ok ? "text-[var(--key)]" : "text-[var(--gold)]")}>{v.ok ? "erfüllt alle vorab festgelegten Kriterien" : `nicht überzeugend · ${v.failed.length} von ${c.criteria.length} Kriterien verfehlt`}</span>
      </div>
      <div className="grid gap-3 xl:grid-cols-[minmax(0,1fr)_300px]">
        <Card testid="v2-equity"><EquityPanel series={eq} height={420} /></Card>
        <div className="grid grid-cols-2 content-start gap-2">
          <Tile label="Netto nach Kosten" value={money(m.net, 0)} cls={tone(m.net)} sub={`brutto ${money(c.grossNet, 0)}`} />
          <Tile label="Profit-Faktor" value={f2(m.profitFactor)} />
          <Tile label="Erwartung / Trade" value={f2(m.expectancy)} cls={tone(m.expectancy)} sub={`Ø ${f2(m.avgR)} R`} />
          <Tile label="Trefferquote" value={pct(m.winRate)} />
          <Tile label="Max. Drawdown" value={money(-m.maxDrawdown, 0)} cls="text-[var(--red)]" sub={`intraday ${money(-m.intradayMaxDrawdown, 0)}`} />
          <Tile label="Trades" value={m.trades} sub={`${f2(a.tradesPerSession)} je Session`} />
          <Tile label="Ø Haltedauer" value={`${f2(m.avgHoldMinutes)} min`} />
          <Tile label="Verlustserie" value={m.maxLosingStreak} sub="längste" />
          {c.id !== "s1-ny-poc" && <Tile label="vs. V1" value={money(m.net - accOf(v1, state.account).metrics.net, 0)} cls={tone(m.net - accOf(v1, state.account).metrics.net)} sub={c.corrV1 != null ? `Tageskorrelation ${f2(c.corrV1)}` : undefined} />}
        </div>
      </div>
      <Card title="Vorab festgelegte Kriterien" testid="v2-criteria">
        <div className="flex flex-wrap gap-1.5">
          {c.criteria.map((x) => (
            <span key={x.name} title={x.text} className={cn("rounded-md border px-2 py-1 text-[12px]", x.pass ? "border-[var(--key)] text-[var(--key)]" : "border-[var(--line-2)] text-[var(--fg-dim)]")}>
              {x.pass ? "✓" : "✗"} {x.name} <span className="mono text-[11px] opacity-80">{x.text}</span>
            </span>))}
        </div>
      </Card>
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Monate"><MonthHeatmap monthly={c.monthly} quarterly={quarters(c.monthly)} /></Card>
        <Card title="Performance-Kalender"><DayCalendar daily={c.daily} /></Card>
      </div>
      {shown.length > 0 && (
        <Card title="Letzte Trades" right={<button onClick={() => onState({ tab: "journal" })} className="text-[12px] text-[var(--cyan)]">Journal →</button>}>
          <Table head={["Tag", "Session", "Setup", "Seite", "Ausstieg", "R", "Netto"]} onRow={(i) => onReplay(c.id, shown.slice(-8).reverse()[i].reactionId)}
            rows={shown.slice(-8).reverse().map((t) => [deDay(t.day), t.session === "NewYork" ? "New York" : t.session, t.setup, t.side, t.exitReason,
              f2(t.rPoints ? ((t.exit - t.entry) * (t.side === "Long" ? 1 : -1)) / t.rPoints : null), <span className={tone(t.net)}>{money(t.net)}</span>])} />
        </Card>)}
    </>
  );
}

// =============================================================================================
// Vergleich
// =============================================================================================
function Compare({ run, onPick }: { run: OfV2Run; onPick: (id: string) => void }) {
  const groups = Array.from(new Set(run.cells.map((c) => c.group)));
  return (
    <>
      {groups.map((g) => {
        const cs = run.cells.filter((c) => c.group === g);
        return (
          <Card key={g} title={g} testid={`v2-compare-${g}`}>
            <Table head={["Konfiguration", "Trades", "Netto", "PF", "Erwartung", "Max. DD", "ohne beste 5", "2 Ticks", "Holm p", "Urteil"]} onRow={(i) => onPick(cs[i].id)}
              rows={cs.map((c) => {
                const m = accOf(c, "Beide").metrics; const v = verdict(c);
                return [`${c.no}. ${c.label}`, m.trades, <span className={tone(m.net)}>{money(m.net, 0)}</span>, f2(m.profitFactor), <span className={tone(m.expectancy)}>{f2(m.expectancy)}</span>,
                  money(-m.maxDrawdown, 0), <span className={tone(c.withoutBestDays["5"])}>{money(c.withoutBestDays["5"] ?? 0, 0)}</span>,
                  <span className={tone(c.costStress.find((x) => x.slippageTicks === 2)?.net)}>{money(c.costStress.find((x) => x.slippageTicks === 2)?.net ?? 0, 0)}</span>,
                  num(c.holmP, 3), <span className={v.ok ? "text-[var(--key)]" : "text-[var(--fg-dim)]"}>{v.ok ? "überzeugend" : `${v.failed.length} ✗`}</span>];
              })} />
          </Card>);
      })}
      <p className="text-[11px] text-[var(--fg-dim)]">{run.v1Check}</p>
    </>
  );
}

// =============================================================================================
// Regime
// =============================================================================================
function RegimeTab({ run }: { run: OfV2Run }) {
  const total = Object.values(run.coverage.regimeMinutes).reduce((a, b) => a + b, 0) || 1;
  const label = (id: string) => run.configs.find((c) => c.id === id)?.label ?? id;
  return (
    <>
      <Card title="Anteil der 1m-Kerzen je Regime" testid="v2-regime-share">
        <div className="flex h-7 overflow-hidden rounded-md">
          {REGIMES.map((r) => { const w = (run.coverage.regimeMinutes[r] ?? 0) / total; return w > 0 ? <div key={r} style={{ width: `${w * 100}%`, background: REGIME_COLOR[r] }} title={`${r}: ${num(w * 100, 1)} %`} className="transition-all duration-500" /> : null; })}
        </div>
        <div className="mt-1.5 flex flex-wrap gap-3 text-[11px] text-[var(--fg-dim)]">
          {REGIMES.map((r) => <span key={r}><span className="mr-1 inline-block h-2 w-2 rounded-sm" style={{ background: REGIME_COLOR[r] }} />{r} {num(100 * (run.coverage.regimeMinutes[r] ?? 0) / total, 1)} %</span>)}
        </div>
      </Card>
      <Card title="Bringt der Regime-Filter etwas? (gleiche Signale, ohne vs. mit Filter)" testid="v2-regime-value">
        <Table head={["Basis → gefiltert", "Trades ohne", "Netto ohne", "PF ohne", "Max. DD ohne", "Trades mit", "Netto mit", "PF mit", "Max. DD mit", "ausgefiltert Ø"]}
          rows={run.regimeValue.map((x) => [`${label(x.base)} → ${label(x.filtered)}`, x.baseSeq.n, <span className={tone(x.baseSeq.net)}>{money(x.baseSeq.net, 0)}</span>, f2(x.baseSeq.profitFactor), money(-x.baseMaxDd, 0),
            x.filteredSeq.n, <span className={tone(x.filteredSeq.net)}>{money(x.filteredSeq.net, 0)}</span>, f2(x.filteredSeq.profitFactor), money(-x.filteredMaxDd, 0),
            <span className={tone(x.excluded.expectancy)} title={`${x.excluded.n} ausgefilterte Signale, einzeln simuliert`}>{f2(x.excluded.expectancy)}</span>])} />
        <p className="mt-1.5 text-[11px] text-[var(--fg-dim)]">„ausgefiltert Ø“ &lt; 0 heißt: der Filter hat im Mittel Verlierer entfernt.</p>
      </Card>
      <Card title="Ergebnis je Regime am Einstieg (sequenziell)" testid="v2-regime-cells">
        <Table head={["Konfiguration", ...REGIMES.map((r) => r.replace("Volatilitätsausbruch", "Vol.-Ausbruch"))]}
          rows={run.cells.filter((c) => c.no <= 16 || c.group === "Portfolio").map((c) => [`${c.no}. ${c.label}`, ...REGIMES.map((r) => {
            const s = c.byRegime[r]; return s && s.n ? <span className={tone(s.net)} title={`Erwartung ${f2(s.expectancy)} · PF ${f2(s.profitFactor)}`}>{s.n} · {money(s.net, 0)}</span> : "–";
          })])} />
      </Card>
    </>
  );
}

// =============================================================================================
// POI und Indikatoren
// =============================================================================================
function PoiTab({ run }: { run: OfV2Run }) {
  const groups = Array.from(new Set(run.poi.map((b) => b.group)));
  const strats = Array.from(new Set(groups.map((g) => g.split(" ")[0])));
  const [s, setS] = useState(strats[0] ?? "S1");
  return (
    <>
      <Seg value={s} onChange={setS} opts={strats.map((x) => ({ key: x, label: STRATEGY_LABEL[x] ?? x }))} label="Strategie" />
      <div className="grid gap-3 xl:grid-cols-2">
        {groups.filter((g) => g.startsWith(`${s} `)).map((g) => (
          <Card key={g} title={g.slice(s.length + 1)} testid={`v2-poi-${g}`}>
            <Table head={["", "Trades", "Netto", "Erwartung", "Treffer", "PF"]} rows={run.poi.filter((b) => b.group === g).map((b) => [b.key, ...sideCells(b.side)])} />
          </Card>))}
      </div>
      <p className="text-[11px] text-[var(--fg-dim)]">Einzelsimulation jedes Signals mit dem Primärausstieg. Nur beschreibend – Priorität und Quellenzahl sind keine Filter.</p>
    </>
  );
}

function IndicatorTab({ run }: { run: OfV2Run }) {
  const strats = Array.from(new Set(run.indicators.map((r) => r.strategy)));
  const [s, setS] = useState(strats[0] ?? "S1");
  const rows = run.indicators.filter((r) => r.strategy === s);
  return (
    <>
      <Seg value={s} onChange={setS} opts={strats.map((x) => ({ key: x, label: STRATEGY_LABEL[x] ?? x }))} label="Strategie" />
      <Card title="Erwartung je Trade mit / ohne Merkmal am Einstieg" testid="v2-indicators">
        <Table head={["Merkmal", "ja: Trades", "ja: Erwartung", "nein: Trades", "nein: Erwartung", "n. a.", "Differenz"]}
          rows={rows.map((r) => [r.name, r.yes.n, <span className={tone(r.yes.expectancy)}>{f2(r.yes.expectancy)}</span>, r.no.n, <span className={tone(r.no.expectancy)}>{f2(r.no.expectancy)}</span>,
            r.notAvailable, <span className={tone(r.difference)}>{f2(r.difference)}</span>])} />
        <p className="mt-1.5 text-[11px] text-[var(--fg-dim)]">„n. a.“ = nicht auswertbar (fehlende Daten oder privates Modul) – nie als „nein“ gezählt. Kleine Gruppen schwanken stark.</p>
      </Card>
    </>
  );
}

// =============================================================================================
// Ausstiege
// =============================================================================================
function ExitTab({ run, state, onState }: { run: OfV2Run; state: V2State; onState: (p: Partial<V2State>) => void }) {
  const base = run.configs.filter((c) => c.no <= 16);
  const cfg = base.some((c) => c.id === state.config) ? state.config : "s1-ny-poc";
  const rows = run.exits.filter((x) => x.config === cfg);
  const ex = run.excursions.find((x) => x.config === cfg);
  const seqCfgs = Array.from(new Set(run.exitPortfolio.map((x) => x.config)));
  const exits = Array.from(new Set(run.exitPortfolio.map((x) => x.exit)));
  const label = (id: string) => run.configs.find((c) => c.id === id)?.label ?? id;
  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <select value={cfg} onChange={(e) => onState({ config: e.target.value })} aria-label="Konfiguration" className="h-7 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]">
          {base.map((c) => <option key={c.id} value={c.id}>{c.no}. {c.label}</option>)}
        </select>
      </div>
      <Card title="Gleiche Einstiege, verschiedene Ausstiege (einzeln simuliert)" testid="v2-exits">
        <Table head={["Ausstieg", "Trades", "Netto", "Erwartung", "Treffer", "PF", "Ø Giveback (R)", "ohne Trade"]}
          rows={rows.map((x) => [x.label, x.n, <span className={tone(x.net)}>{money(x.net, 0)}</span>, <span className={tone(x.expectancy)}>{f2(x.expectancy)}</span>, pct(x.winRate), f2(x.profitFactor), f2(x.avgGivebackR), x.skipped])} />
      </Card>
      {ex && (
        <div className="grid gap-3 xl:grid-cols-2">
          <Card title="MFE / MAE (freier Lauf, nur Initialstop)">
            <div className="grid grid-cols-3 gap-2">
              <Tile label="Ø MFE" value={`${f2(ex.avgMfeR)} R`} sub={`Median ${f2(ex.medianMfeR)} R`} />
              <Tile label="Ø MAE" value={`${f2(ex.avgMaeR)} R`} />
              <Tile label="Ø Giveback V1" value={`${f2(ex.avgGivebackV1R)} R`} />
            </div>
            <Table head={["Ziel", "erreicht", "Median Minuten"]} rows={["0,5 R", "1 R", "1,5 R", "2 R", "3 R"].map((r, i) => [r, pct(ex.reachPct[i]), ex.medianMinutes[i] == null ? "–" : num(ex.medianMinutes[i]!, 0)])} />
          </Card>
          <Card title="Trailing gegenüber V1-Ausstieg">
            <div className="grid grid-cols-2 gap-2">
              <Tile label="verlorene Gewinner" value={ex.trailLostWinners} cls="text-[var(--red)]" sub="V1 Gewinn, Trailing ≤ 0" />
              <Tile label="verhinderte Verluste" value={ex.trailPreventedLosses} cls="text-[var(--key)]" sub="V1 Verlust, Trailing ≥ 0" />
            </div>
          </Card>
        </div>)}
      <Card title="Portfolio je Ausstieg (max. 1 Position, Netto USD)" testid="v2-exit-portfolio">
        <Table head={["Konfiguration", ...exits]} rows={seqCfgs.map((c) => [label(c), ...exits.map((x) => {
          const r = run.exitPortfolio.find((y) => y.config === c && y.exit === x);
          return r ? <span className={tone(r.net)} title={`${r.trades} Trades · PF ${f2(r.profitFactor)} · Max. DD ${money(r.maxDrawdown, 0)}`}>{money(r.net, 0)}</span> : "–";
        })])} />
      </Card>
    </>
  );
}

// =============================================================================================
// Robustheit
// =============================================================================================
function RobustTab({ run, state, onState }: { run: OfV2Run; state: V2State; onState: (p: Partial<V2State>) => void }) {
  const c = cellOf(run, state.config);
  const mc = run.monteCarlo[c.id];
  const [key, setKey] = useState("dayblock");
  const m = mc?.methods.find((x) => x.key === key) ?? mc?.methods[0];
  const obs = useMemo(() => { const out = [0]; let s = 0; for (const d of c.daily) { s += d.net; out.push(s); } return out; }, [c.daily]);
  const obsT = useMemo(() => { const out = [0]; let s = 0; for (const d of c.daily) for (let k = 0; k < d.trades; k++) { s += d.net / d.trades; out.push(s); } return out; }, [c.daily]);
  const mt = run.multipleTesting;
  const risk = run.risk.filter((r) => r.config === c.id);
  const label = (id: string) => run.configs.find((x) => x.id === id)?.label ?? id;
  return (
    <>
      <div className="flex flex-wrap items-center gap-2"><ConfigSelect run={run} value={c.id} onChange={(id) => onState({ config: id })} /></div>
      {mc && m && (
        <Card title={`Monte Carlo · ${num(mc.iterations, 0)} Läufe`} right={<Seg value={key} onChange={setKey} opts={mc.methods.map((x) => ({ key: x.key, label: x.label }))} label="Verfahren" />} testid="v2-mc">
          <div className="mb-2 grid grid-cols-2 gap-2 sm:grid-cols-4">
            <Tile label="Verlustwahrscheinlichkeit" value={`${num(m.lossProbability, 1)} %`} cls={m.lossProbability >= 20 ? "text-[var(--red)]" : "text-[var(--key)]"} />
            <Tile label="Netto P5 · Median" value={<span>{money(m.finalNet.p5, 0)} · {money(m.finalNet.p50, 0)}</span>} />
            <Tile label="Max. DD Median" value={money(-m.maxDrawdown.p50, 0)} cls="text-[var(--red)]" />
            <Tile label="Max. DD P95" value={money(-m.maxDrawdown.p95, 0)} cls="text-[var(--red)]" />
          </div>
          <McFan m={m} observed={m.key === "dayblock" ? obs : obsT} height={320} />
        </Card>)}
      <div className="grid gap-3 xl:grid-cols-3">
        <Card title="Kosten">
          <Table head={["Annahme", "Trades", "Netto", "PF"]} rows={[
            ["brutto (ohne Kosten)", accOf(c, "Beide").metrics.trades, <span className={tone(c.grossNet)}>{money(c.grossNet, 0)}</span>, "–"],
            ...c.costStress.map((x) => [`${x.slippageTicks} Tick Slippage`, x.trades, <span className={tone(x.net)}>{money(x.net, 0)}</span>, f2(x.profitFactor)]),
            ["+ 1 USD Pauschale", "", <span className={tone(c.flatCostNet)}>{money(c.flatCostNet, 0)}</span>, ""],
          ]} />
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Gebühren {money(c.feesTotal, 0)} · Slippage {money(c.slippageTotal, 0)}</p>
        </Card>
        <Card title="Abhängigkeit von wenigen Tagen">
          <Table head={["", "Netto"]} rows={[
            ["alle Tage", <span className={tone(accOf(c, "Beide").metrics.net)}>{money(accOf(c, "Beide").metrics.net, 0)}</span>],
            ...Object.entries(c.withoutBestDays).map(([k, v]) => [`ohne beste ${k}`, <span className={tone(v)}>{money(v, 0)}</span>]),
            ["Anteil beste 10 % Tage", c.profitConcentration == null ? "–" : `${num(c.profitConcentration, 0)} %`],
          ]} />
        </Card>
        <Card title="Zeitabschnitte">
          <Table head={["Drittel", "Trades", "Netto"]} rows={c.thirds.map((x) => [x.key.replace(/(\d{4})-(\d\d)-(\d\d)/g, "$3.$2."), x.trades, <span className={tone(x.net)}>{money(x.net, 0)}</span>])} />
          <div className="mt-2 flex flex-wrap gap-1">{c.rolling3M.map((x) => <span key={x.key} title={`${x.key}: ${x.trades} Trades`} className={cn("mono rounded px-1.5 py-0.5 text-[11px]", x.net > 0 ? "bg-[rgba(60,240,160,0.14)] text-[var(--key)]" : "bg-[rgba(240,86,106,0.14)] text-[var(--red)]")}>{x.key.slice(5, 7)}–{x.key.slice(-2)} {money(x.net, 0)}</span>)}</div>
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">rollende 3-Monats-Fenster · Long {money(c.long.net, 0)} ({c.long.n}) · Short {money(c.short.net, 0)} ({c.short.n})</p>
        </Card>
      </div>
      <Card title="Mehrfachtest" testid="v2-mt">
        <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
          <Tile label="roh p (diese Konfiguration)" value={num(c.rawP, 4)} />
          <Tile label="Holm (22 Konfigurationen)" value={num(c.holmP, 4)} cls={c.holmP < 0.05 ? "text-[var(--key)]" : "text-[var(--fg)]"} />
          <Tile label={`Bonferroni über ${num(run.historyCells, 0)} Zellen`} value={num(c.historyBonferroniP, 4)} cls={c.historyBonferroniP < 0.05 ? "text-[var(--key)]" : "text-[var(--fg)]"} />
          <Tile label="Reality Check (bester Kandidat)" value={num(mt.realityCheckP, 3)} sub={label(mt.candidate)} />
        </div>
        <ul className="mt-2 list-disc pl-5 text-[11px] text-[var(--fg-dim)]">{mt.notes.map((n) => <li key={n}>{n}</li>)}</ul>
      </Card>
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Parametersensitivität (nur beschreibend)">
          <Table head={["Parameter", "Wert", "Konfiguration", "Trades", "Netto", "PF"]} rows={run.sensitivity.map((x) => [x.parameter, x.value, label(x.config), x.trades, <span className={tone(x.net)}>{money(x.net, 0)}</span>, f2(x.profitFactor)])} />
        </Card>
        <Card title="Risiko-Szenarien (Simulation, keine Nutzereinstellungen)">
          <Table head={["Szenario", "Konfiguration", "Trades", "Netto", "Max. DD", "max. MNQ"]} rows={(risk.length ? risk : run.risk).map((x) => [<span title={x.description}>{x.scenario}</span>, label(x.config), x.trades, <span className={tone(x.net)}>{money(x.net, 0)}</span>, money(-x.maxDrawdown, 0), x.maxContracts])} />
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Beispiel A/B sind Rechenbeispiele. Hauptvergleich bleibt 1 MNQ.</p>
        </Card>
      </div>
    </>
  );
}

// =============================================================================================
// Journal
// =============================================================================================
const KINDS: { key: V2Kind; label: string }[] = [
  { key: "all", label: "Alle" }, { key: "traded", label: "Gehandelt" }, { key: "filtered", label: "Regime-Filter" }, { key: "priority", label: "Priorität" }, { key: "skipped", label: "Verworfen" },
];
function JournalTab({ run, state, onState, onReplay }: { run: OfV2Run; state: V2State; onState: (p: Partial<V2State>) => void; onReplay: (config: string, signal: number) => void }) {
  const c = cellOf(run, state.config);
  const [j, setJ] = useState<OfV2Journal | null>(null);
  const [offset, setOffset] = useState(0);
  const [err, setErr] = useState<string | null>(null);
  const [lossOnly, setLossOnly] = useState(false);
  useEffect(() => setOffset(0), [c.id, state.kind, state.account]);
  useEffect(() => {
    const ac = new AbortController();
    setErr(null);
    ofv2Api.journal(run.runId, c.id, { kind: state.kind === "all" ? undefined : state.kind, account: state.account, offset, limit: 200 }, ac.signal)
      .then(setJ).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [run.runId, c.id, state.kind, state.account, offset]);
  const rows = (j?.rows ?? []).filter((r) => !lossOnly || (r.net ?? r.whatIf ?? 0) < 0);
  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <ConfigSelect run={run} value={c.id} onChange={(id) => onState({ config: id })} />
        <Seg value={state.account} onChange={(x) => onState({ account: x })} opts={OFV2_ACCOUNTS} label="Konto" />
        <Seg value={state.kind} onChange={(x) => onState({ kind: x })} opts={KINDS.map((k) => ({ ...k, label: `${k.label}${k.key !== "all" && j?.counts ? ` ${j.counts[({ traded: "gehandelt", filtered: "Regime-Filter", priority: "Priorität", skipped: "verworfen" } as const)[k.key as Exclude<V2Kind, "all">]] ?? 0}` : ""}` }))} label="Entscheidung" />
        <button onClick={() => setLossOnly(!lossOnly)} aria-pressed={lossOnly} className={cn("h-7 rounded-md px-2.5 text-[12px]", lossOnly ? "bg-[var(--red)] font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg-dim)]")}>nur Verluste</button>
      </div>
      {err && <p className="text-[12px] text-[var(--red)]">{err}</p>}
      <Card testid="v2-journal">
        {!j ? <div className="h-[300px] animate-pulse rounded bg-[var(--bg-2)]" /> : (
          <Table head={["Zeit", "Session", "Strategie", "Seite", "Regime", "Zone", "Entscheidung", "Ausstieg", "Netto", "wäre"]} onRow={(i) => onReplay(c.id, rows[i].id)}
            rows={rows.map((r) => [`${deDay(r.day)} ${r.decidedAt.slice(11, 16)}`, r.session === "NewYork" ? "NY" : "LDN", `${r.strategy} ${r.variant}`, r.side,
              <span style={{ color: REGIME_COLOR[r.regime] }}>{r.regime}</span>, `P${r.priority} · ${r.sources} Q`,
              <span className={r.decision === "gehandelt" ? "text-[var(--key)]" : "text-[var(--fg-dim)]"} title={r.reason}>{r.decision}</span>, r.exitReason ?? "–",
              r.net == null ? "–" : <span className={tone(r.net)}>{money(r.net)}</span>, r.whatIf == null ? "–" : <span className={cn("opacity-80", tone(r.whatIf))}>{money(r.whatIf)}</span>])} />)}
        {j && j.total > 200 && (
          <div className="mt-2 flex items-center gap-2 text-[12px]">
            <button disabled={offset === 0} onClick={() => setOffset(Math.max(0, offset - 200))} className="h-7 rounded-md border border-[var(--line-2)] px-2 disabled:opacity-40">◀</button>
            <span className="text-[var(--fg-dim)]">{offset + 1}–{Math.min(j.total, offset + 200)} von {j.total}</span>
            <button disabled={offset + 200 >= j.total} onClick={() => setOffset(offset + 200)} className="h-7 rounded-md border border-[var(--line-2)] px-2 disabled:opacity-40">▶</button>
          </div>)}
      </Card>
      <p className="text-[11px] text-[var(--fg-dim)]">Zeile anklicken → Replay. „wäre“ = Einzelsimulation des Signals mit dem Primärausstieg (auch wenn nicht gehandelt). Merkmale: {INDICATOR_NAMES.length} Orderflow-Merkmale je Signal im Replay.</p>
    </>
  );
}
