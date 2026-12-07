// Ergebnisseite „Tagesmanagement“ (docs/DAILY_TRADE_MANAGEMENT_RULES.md): Überblick | Tradeanzahl | Reihenfolge | Tagesregeln | Giveback | Regime V2 |
// Setup-Qualität | Tage. Alle Regeln vor dem Lauf festgelegt; Urteil ehrlich (ohne Holm-Signifikanz kein „verbessert“). Keine Orders, keine Live-Steuerung.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import type { NyPocTrade } from "@/lib/nypocApi";
import { DTM_CONFIG_LABEL, configLabel, dtmApi, dtmStatusAt, verdict, type DtmDay, type DtmRun } from "@/lib/dtmApi";
import { DayCalendar } from "./nypocCharts";
import { CompareCurves, DayCountBars, DtmStatusPanel, OrderBars } from "./DailyMgmtCharts";

export type DtmTab = "overview" | "count" | "order" | "rules" | "giveback" | "regime" | "quality" | "days";
export const DTM_TABS: { key: DtmTab; label: string }[] = [
  { key: "overview", label: "Überblick" }, { key: "count", label: "Tradeanzahl" }, { key: "order", label: "Reihenfolge" }, { key: "rules", label: "Tagesregeln" },
  { key: "giveback", label: "Giveback" }, { key: "regime", label: "Regime V2" }, { key: "quality", label: "Setup-Qualität" }, { key: "days", label: "Tage & Replay" },
];
export interface DtmState { tab: DtmTab; config: string; rule: string; day: string | null }
type On = (p: Partial<DtmState>) => void;

const f2 = (v: number | null | undefined) => (v == null ? "–" : (Math.abs(v) < 0.005 ? 0 : v).toFixed(2).replace(".", ","));
const pc = (v: number | null | undefined) => (v == null ? "–" : `${num(v, 1)} %`);
const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");
const deDay = (d: string | null | undefined) => (d ? d.split("-").reverse().join(".") : "–");
const sgn = (v: number) => <span className={tone(v)}>{v > 0 ? "+" : ""}{money(v, 0)}</span>;
const pv = (p: number) => (p >= 0.9995 ? "1" : p < 0.001 ? "< 0,001" : p.toFixed(3).replace(".", ","));

export function DailyMgmtReport({ runId, state, onState, onBack, onReplay }: {
  runId: string; state: DtmState; onState: On; onBack: () => void; onReplay: (sourceRun: string, config: string, signal: number) => void;
}) {
  const [run, setRun] = useState<DtmRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setRun(null); setErr(null);
    dtmApi.run(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId]);
  if (err) return <Frame onBack={onBack}><p className="text-[13px] text-[var(--red)]" role="alert">{err}</p></Frame>;
  if (!run) return <Frame onBack={onBack}><div className="h-[460px] animate-pulse rounded-lg bg-[var(--panel)]" /></Frame>;
  const improves = run.cells.filter((c) => c.improves).length, comps = run.cells.filter((c) => c.rule !== "D0").length;
  const config = run.ruleConfigs.includes(state.config) ? state.config : "s1-ny-poc";
  const rule = run.rules.some((r) => r.id === state.rule) ? state.rule : "ST1";
  const st = { ...state, config, rule };
  return (
    <Frame onBack={onBack}>
      <header className="flex flex-wrap items-center gap-x-3 gap-y-1.5 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="dtm-head">
        <span className="text-[16px] font-semibold text-[var(--fg)]">Tagesmanagement & SELECTIVE TRADER V1</span>
        <Chip>{run.londonSessions + run.nySessions} Sessions · {run.days} Handelstage</Chip>
        <Chip>1 MNQ · max. 1 Position · {money(run.feePerSide)} USD/Seite · {run.slippageTicks} Tick</Chip>
        <Chip tone="gold" title={run.rulesDoc}>Regeln vor dem Lauf festgelegt · keine Nachoptimierung</Chip>
        <Chip title={run.d0Check}>{run.idsMatch ? `Signale = V2-Standardlauf ${run.sourceRun}` : "Signale weichen vom V2-Lauf ab"}</Chip>
        <span className={cn("ml-auto rounded-full px-2.5 py-0.5 text-[12px] font-semibold", improves ? "bg-[var(--key)] text-[var(--bg)]" : "border border-[var(--red)] text-[var(--red)]")} data-testid="dtm-verdict">
          {improves ? `${improves} von ${comps} Regel-Vergleichen verbessern signifikant` : `Kein Vorteil: 0 von ${comps} Regel-Vergleichen verbessern Netto signifikant`}
        </span>
      </header>
      <nav role="tablist" className="flex flex-wrap gap-1" data-testid="dtm-tabs">
        {DTM_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={st.tab === t.key} onClick={() => onState({ tab: t.key })} data-testid={`dtm-tab-${t.key}`}
            className={cn("h-8 rounded-md px-4 text-[13px] transition-colors duration-150", st.tab === t.key ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)] ring-1 ring-[var(--cyan)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </nav>
      <div key={st.tab} className="report-fade space-y-3">
        {st.tab === "overview" && <Overview run={run} st={st} onState={onState} />}
        {st.tab === "count" && <CountTab run={run} st={st} onState={onState} />}
        {st.tab === "order" && <OrderTab run={run} st={st} onState={onState} />}
        {st.tab === "rules" && <RulesTab run={run} st={st} onState={onState} />}
        {st.tab === "giveback" && <GivebackTab run={run} st={st} onState={onState} />}
        {st.tab === "regime" && <RegimeTab run={run} />}
        {st.tab === "quality" && <QualityTab run={run} />}
        {st.tab === "days" && <DaysTab run={run} st={st} onState={onState} onReplay={onReplay} />}
      </div>
    </Frame>
  );
}

function Frame({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-3" data-testid="dtm-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="dtm-back">← Alle Ergebnisse</button>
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
      {(title || right) && <div className="mb-2 flex flex-wrap items-center gap-2"><h3 className="text-[13px] font-semibold text-[var(--fg)]">{title}</h3>{right && <div className="ml-auto flex flex-wrap items-center gap-2">{right}</div>}</div>}
      {children}
    </section>
  );
}
function Tile({ label, value, cls, sub }: { label: string; value: React.ReactNode; cls?: string; sub?: React.ReactNode }) {
  return (
    <div className="nyp-tile rounded-lg border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2">
      <div className="text-[11px] text-[var(--fg-dim)]">{label}</div>
      <div className={cn("mono text-[18px] font-semibold leading-tight", cls ?? "text-[var(--fg)]")}>{value}</div>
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
function Pick({ value, onChange, opts, label, testid }: { value: string; onChange: (v: string) => void; opts: { value: string; label: string }[]; label: string; testid?: string }) {
  return (
    <select aria-label={label} value={value} onChange={(e) => onChange(e.target.value)} data-testid={testid}
      className="h-7 rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]">
      {opts.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
    </select>
  );
}
const configOpts = (run: DtmRun) => run.ruleConfigs.map((c) => ({ value: c, label: configLabel(c) }));
const ruleOpts = (run: DtmRun) => run.rules.map((r) => ({ value: r.id, label: `${r.id} · ${r.label}` }));
function Table({ head, rows, testid, onRow, hi }: { head: string[]; rows: React.ReactNode[][]; testid?: string; onRow?: (i: number) => void; hi?: number }) {
  return (
    <div className="overflow-x-auto" data-testid={testid}>
      <table className="w-full text-[12px]">
        <thead><tr className="text-[var(--fg-dim)]">{head.map((h, i) => <th key={i} className={cn("py-1 pr-2 font-normal", i ? "text-right" : "text-left")}>{h}</th>)}</tr></thead>
        <tbody>{rows.map((r, i) => (
          <tr key={i} onClick={onRow ? () => onRow(i) : undefined} className={cn("mono border-t border-[var(--line)]", onRow && "cursor-pointer transition-colors hover:bg-[var(--panel-3)]", hi === i && "bg-[var(--panel-3)]")}>
            {r.map((c, j) => <td key={j} className={cn("py-1 pr-2", j ? "text-right" : "font-sans text-[var(--fg)]")}>{c}</td>)}
          </tr>))}</tbody>
      </table>
    </div>
  );
}
const toneCls = { good: "text-[var(--key)]", neutral: "text-[var(--fg-dim)]", bad: "text-[var(--red)]" } as const;

function useTrades(runId: string, config: string, rule: string) {
  const [x, setX] = useState<NyPocTrade[] | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setX(null);
    dtmApi.trades(runId, config, rule, ac.signal).then(setX).catch(() => !ac.signal.aborted && setX([]));
    return () => ac.abort();
  }, [runId, config, rule]);
  return x;
}

// ------------------------------------------------------------------ Überblick
function Overview({ run, st, onState }: { run: DtmRun; st: DtmState; onState: On }) {
  const cell = (c: string, r: string) => run.cells.find((x) => x.config === c && x.rule === r)!;
  const base = useTrades(run.runId, st.config, "D0"), mine = useTrades(run.runId, st.config, st.rule);
  const sel = cell(st.config, st.rule), d0 = cell(st.config, "D0");
  const ruleLabel = run.rules.find((r) => r.id === st.rule)?.label ?? st.rule;
  const v1 = run.counts.find((c) => c.config === "s1-ny-poc");
  return (
    <>
      <Card title="Ergebnistabelle – unverändert (D0) vs. SELECTIVE TRADER V1 (ST1)" testid="dtm-result-table"
        right={<span className="text-[11px] text-[var(--fg-dim)]">Δ = ST1 − D0 · Holm über {run.cells.filter((c) => c.rule !== "D0").length} Vergleiche</span>}>
        <Table head={["Konfiguration", "D0 Trades", "D0 Netto", "D0 MaxDD", "ST1 Trades", "ST1 Netto", "Δ Netto", "ST1 MaxDD", "Δ DD", "Holm p", "Urteil"]}
          onRow={(i) => onState({ config: run.ruleConfigs[i], rule: "ST1" })} hi={run.ruleConfigs.indexOf(st.config)}
          rows={run.ruleConfigs.map((c) => {
            const a = cell(c, "D0"), b = cell(c, "ST1"), v = verdict(b);
            return [configLabel(c), a.trades, <span className={tone(a.net)}>{money(a.net, 0)}</span>, money(a.maxDrawdown, 0), b.trades, <span className={tone(b.net)}>{money(b.net, 0)}</span>,
              sgn(b.deltaNet), money(b.maxDrawdown, 0), <span className={tone(-b.deltaDd)}>{b.deltaDd > 0 ? "+" : ""}{money(b.deltaDd, 0)}</span>, pv(b.holmP), <span className={toneCls[v.tone]}>{v.text}</span>];
          })} />
        {v1 && <p className="mt-2 text-[11px] text-[var(--fg-dim)]">NY POC V1 handelt an {v1.days0} von {run.days} Tagen gar nicht, an {v1.days1} Tagen einmal, an {v1.days2 + v1.days3to5 + v1.daysOver5} Tagen ≥ 2-mal
          (Ø {f2(v1.perDay)} Trades/Tag) – Regeln ab dem 2. Trade greifen dort nur selten.</p>}
      </Card>
      <Card title={<>Mit vs. ohne Tagesmanagement · {configLabel(st.config)}</>} testid="dtm-compare"
        right={<><Pick label="Konfiguration" value={st.config} onChange={(v) => onState({ config: v })} opts={configOpts(run)} testid="dtm-config" />
          <Pick label="Regel" value={st.rule} onChange={(v) => onState({ rule: v })} opts={ruleOpts(run)} testid="dtm-rule" /></>}>
        <div className="mb-2 grid gap-2 sm:grid-cols-3 lg:grid-cols-6">
          <Tile label="Netto ohne → mit" value={<><span className={tone(d0.net)}>{money(d0.net, 0)}</span> → <span className={tone(sel.net)}>{money(sel.net, 0)}</span></>} sub={<>Δ {sgn(sel.deltaNet)}</>} />
          <Tile label="Max. Drawdown" value={`${money(d0.maxDrawdown, 0)} → ${money(sel.maxDrawdown, 0)}`} sub={<>Δ <span className={tone(-sel.deltaDd)}>{money(sel.deltaDd, 0)}</span></>} />
          <Tile label="Trades" value={`${d0.trades} → ${sel.trades}`} sub={`${sel.affectedDays} Tage betroffen · ausgelöst an ${sel.triggerDays}`} />
          <Tile label="verhinderte Verluste" value={<span className="text-[var(--key)]">{money(sel.preventedLosses, 0)}</span>} sub={`${sel.preventedLossTrades} Verlusttrades`} />
          <Tile label="verpasste Gewinner" value={<span className="text-[var(--red)]">{money(sel.missedWinners, 0)}</span>} sub={`${sel.missedWinnerTrades} Gewinntrades · Gebühren gespart ${money(sel.savedFees, 0)}`} />
          <Tile label="Bootstrap Δ (95 %)" value={`${money(sel.ciLow, 0)} … ${money(sel.ciHigh, 0)}`} sub={`p ${pv(sel.p)} · Holm ${pv(sel.holmP)}`} />
        </div>
        {base && mine ? <CompareCurves base={base} withRule={mine} ruleLabel={`${st.rule} ${ruleLabel}`} /> : <div className="h-[380px] animate-pulse rounded-lg bg-[var(--bg-2)]" />}
        {sel.note && <p className="mt-1 text-[11px] text-[var(--gold)]">{sel.note}</p>}
      </Card>
      <Card title={`Tagesgewinn-Kalender · ${st.rule}`} testid="dtm-day-calendar">
        <DayCalendar daily={sel.daily} onDay={(d) => onState({ tab: "days", day: d })} />
      </Card>
      <Card title="Hinweise">
        <ul className="list-disc space-y-0.5 pl-4 text-[12px] text-[var(--fg-dim)]">{run.notes.filter(Boolean).map((n) => <li key={n}>{n}</li>)}</ul>
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ Tradeanzahl
function CountTab({ run, st, onState }: { run: DtmRun; st: DtmState; onState: On }) {
  const pf = run.counts.find((c) => c.config === "portfolio"), v1 = run.counts.find((c) => c.config === "s1-ny-poc");
  const sel = run.counts.find((c) => c.config === st.config) ?? run.counts[0];
  return (
    <>
      <Card title="Warum zeigt das Dashboard Hunderte Trades?" testid="dtm-why">
        <p className="text-[12px] text-[var(--fg-dim)]">
          Ein Lauf rechnet {run.counts.length} Konfigurationen (Strategien × Varianten, Router, Portfolio) über dieselben {run.signals.toLocaleString("de-DE")} bestätigten Signale.
          Jede Konfiguration ist ein eigenes, unabhängiges Konto. {pf && <>Allein das Portfolio ohne Regime-Filter handelt {pf.trades} Trades (Ø {f2(pf.perDay)}/Tag), </>}
          {v1 && <>NY POC V1 dagegen nur {v1.trades} (Ø {f2(v1.perDay)}/Tag).</>} Signale ≠ Trades: mit max. 1 Position, Risiko- und Close-Out-Grenzen wird nur ein Teil ausgeführt.
        </p>
      </Card>
      <Card title="Zählstufen: Zonen → Berührungen → Setup-Kandidaten → bestätigte Signale" testid="dtm-funnel">
        <Table head={["Strategie / Level", "Zonen", "Berührungen", "Kandidaten", "bestätigte Signale", "Hinweis"]}
          rows={run.funnel.map((f) => [f.strategy, f.zones.toLocaleString("de-DE"), f.touches.toLocaleString("de-DE"), f.candidates.toLocaleString("de-DE"), f.confirmed.toLocaleString("de-DE"), <span className="font-sans text-[11px] text-[var(--fg-dim)]">{f.note}</span>])} />
      </Card>
      <Card title="Trades pro Tag je Konfiguration (D0, ohne Tagesmanagement)" testid="dtm-counts">
        <DayCountBars rows={run.counts} picked={sel.config} onPick={(c) => onState({ config: c })} />
      </Card>
      <Card title={`Ausgeführt vs. blockiert · ${sel.config}`} testid="dtm-count-detail">
        <div className="grid gap-2 sm:grid-cols-4 lg:grid-cols-8">
          <Tile label="Signale" value={sel.signals} /><Tile label="ausgeführt" value={sel.trades} /><Tile label="blockiert" value={sel.blocked} />
          <Tile label="Ø / Tag" value={f2(sel.perDay)} /><Tile label="Ø / London" value={f2(sel.perLondon)} /><Tile label="Ø / New York" value={f2(sel.perNy)} />
          <Tile label="Median / Tag" value={sel.medianDay} /><Tile label="Max / Tag" value={sel.maxDay} />
        </div>
        <ul className="mt-2 grid gap-x-4 text-[12px] text-[var(--fg-dim)] sm:grid-cols-2">
          {Object.entries(sel.blockedBy).sort((a, b) => b[1] - a[1]).map(([k, v]) => <li key={k} className="flex justify-between border-t border-[var(--line)] py-0.5"><span>{k}</span><span className="mono text-[var(--fg)]">{v}</span></li>)}
        </ul>
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ Reihenfolge
function OrderTab({ run, st, onState }: { run: DtmRun; st: DtmState; onState: On }) {
  const [scope, setScope] = useState<"Tag" | "London" | "New York">("Tag");
  const rows = run.order.filter((o) => o.config === st.config && o.scope === scope);
  const conds = run.conditions.filter((o) => o.config === st.config);
  return (
    <>
      <Card title={`Ergebnis nach Trade-Nummer · ${configLabel(st.config)}`} testid="dtm-order"
        right={<><Seg label="Bereich" value={scope} onChange={setScope} opts={[{ key: "Tag", label: "ganzer Tag" }, { key: "London", label: "London" }, { key: "New York", label: "New York" }]} />
          <Pick label="Konfiguration" value={st.config} onChange={(v) => onState({ config: v })} opts={configOpts(run)} /></>}>
        <div className="grid gap-3 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.3fr)]">
          <OrderBars rows={rows} />
          <Table head={["Trade", "n", "Treffer", "Netto", "Erwartung", "PF", "Ø Risiko", "Ø R", "Gebühren"]}
            rows={rows.map((o) => [`#${o.group}`, o.n, pc(o.winRate), <span className={tone(o.net)}>{money(o.net, 0)}</span>, <span className={tone(o.expectancy)}>{f2(o.expectancy)}</span>, f2(o.profitFactor), f2(o.avgRisk), f2(o.avgR), money(o.fees, 0)])} />
        </div>
      </Card>
      <Card title="Bedingte Gruppen (Zustand vor dem Einstieg, nur Vergangenes)" testid="dtm-conditions">
        <Table head={["Bedingung", "n", "Treffer", "Netto", "Erwartung", "PF", "Ø R"]}
          rows={conds.map((o) => [o.condition, o.n, pc(o.winRate), <span className={tone(o.net)}>{money(o.net, 0)}</span>, <span className={tone(o.expectancy)}>{f2(o.expectancy)}</span>, f2(o.profitFactor), f2(o.avgR)])} />
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ Tagesregeln
function RulesTab({ run, st, onState }: { run: DtmRun; st: DtmState; onState: On }) {
  const cells = run.cells.filter((c) => c.config === st.config);
  const maxAbs = Math.max(1, ...run.cells.map((c) => Math.abs(c.deltaNet)));
  return (
    <>
      <Card title={`Regeln D0–D10 + ST1 · ${configLabel(st.config)}`} testid="dtm-rules"
        right={<Pick label="Konfiguration" value={st.config} onChange={(v) => onState({ config: v })} opts={configOpts(run)} />}>
        <Table head={["Regel", "Trades", "Netto", "Δ Netto", "MaxDD", "Δ DD", "PF", "verh. Verluste", "verp. Gewinner", "Gebühren gespart", "Tage betr.", "ausgelöst", "Holm p", "Urteil"]}
          onRow={(i) => onState({ rule: cells[i].rule, tab: "overview" })}
          rows={cells.map((c) => {
            const v = verdict(c);
            return [<span title={c.note ?? ""}>{c.rule} · {c.label}{c.note?.startsWith("greift kaum") ? " ⚑" : ""}</span>, c.trades, <span className={tone(c.net)}>{money(c.net, 0)}</span>, sgn(c.deltaNet), money(c.maxDrawdown, 0),
              <span className={tone(-c.deltaDd)}>{money(c.deltaDd, 0)}</span>, f2(c.profitFactor), `${money(c.preventedLosses, 0)} (${c.preventedLossTrades})`, `${money(c.missedWinners, 0)} (${c.missedWinnerTrades})`,
              money(c.savedFees, 0), c.affectedDays, c.triggerDays, pv(c.holmP), <span className={toneCls[v.tone]}>{v.text}</span>];
          })} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">⚑ = greift kaum. Tagesstopps können keine zusätzlichen Trades erzeugen (der Rest des Tages entfällt) – „hinzugekommene Trades“ ist daher überall 0.
          Tages-R = Median des geplanten Risikos der letzten 50 Signale vor dem Tag.</p>
      </Card>
      <Card title="Δ Netto je Konfiguration × Regel (USD, gegen D0)" testid="dtm-rule-matrix">
        <div className="overflow-x-auto">
          <table className="text-[11px]">
            <thead><tr><th className="pr-2 text-left font-normal text-[var(--fg-dim)]" />{run.rules.filter((r) => r.id !== "D0").map((r) => <th key={r.id} className="px-1 font-normal text-[var(--fg-dim)]" title={r.label}>{r.id}</th>)}</tr></thead>
            <tbody>{run.ruleConfigs.map((c) => (
              <tr key={c}><td className="pr-2 text-[var(--fg)]">{c}</td>{run.rules.filter((r) => r.id !== "D0").map((r) => {
                const x = run.cells.find((y) => y.config === c && y.rule === r.id)!;
                const a = 0.12 + 0.73 * Math.min(1, Math.abs(x.deltaNet) / maxAbs);
                return <td key={r.id} className="p-[1px]"><button onClick={() => onState({ config: c, rule: r.id, tab: "overview" })} title={`${c} · ${r.id}: Δ ${money(x.deltaNet)} · ΔDD ${money(x.deltaDd)} · Holm ${pv(x.holmP)}`}
                  className="mono h-6 w-[58px] rounded-[3px] text-[10px] text-[var(--fg)]" style={{ background: x.deltaNet === 0 ? "rgba(169,195,207,0.08)" : x.deltaNet > 0 ? `rgba(60,240,160,${a})` : `rgba(240,86,106,${a})` }}>{Math.round(x.deltaNet)}</button></td>;
              })}</tr>))}</tbody>
          </table>
        </div>
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ Giveback
function GivebackTab({ run, st, onState }: { run: DtmRun; st: DtmState; onState: On }) {
  const g = run.giveback.find((x) => x.config === st.config) ?? run.giveback[0];
  const top = useMemo(() => [...g.dayRows].filter((d) => d.giveback > 0).sort((a, b) => b.giveback - a.giveback).slice(0, 15), [g]);
  const cal = useMemo(() => g.dayRows.map((d) => ({ day: d.day, trades: d.trades, net: -d.giveback })), [g]);
  const d0 = run.cells.find((c) => c.config === st.config && c.rule === "D0")!;
  return (
    <>
      <Card title={`Giveback · ${configLabel(st.config)}`} testid="dtm-giveback" right={<Pick label="Konfiguration" value={st.config} onChange={(v) => onState({ config: v })} opts={configOpts(run)} />}>
        <div className="grid gap-2 sm:grid-cols-4 lg:grid-cols-8">
          <Tile label="Tage mit Trades" value={g.daysWithTrades} sub={`von ${g.days}`} />
          <Tile label="Tage mit Tagesgewinn" value={g.daysWithHigh} sub="realisiertes Hoch > 0" />
          <Tile label="Tage mit Rückgabe" value={g.daysGiveback} sub={`${g.share50}× ≥ 50 % · ${g.fullGiveback}× komplett`} />
          <Tile label="Rückgabe gesamt" value={<span className="text-[var(--gold)]">{money(g.totalGiveback, 0)}</span>} sub={`Ø ${money(g.avgGivebackPerDay)} je Tag`} />
          <Tile label="Ø an Rückgabe-Tagen" value={money(g.avgGivebackOnDays, 0)} sub={`Median-Anteil ${g.medianShare == null ? "–" : pc(g.medianShare * 100)}`} />
          <Tile label="tatsächlich" value={<span className={tone(g.actualNet)}>{money(g.actualNet, 0)}</span>} sub="Netto D0" />
          <Tile label="NY nach Plus-London auslassen" value={<span className={tone(g.skipNyAfterLondonPosNet)}>{money(g.skipNyAfterLondonPosNet, 0)}</span>} sub={<>Δ {sgn(g.skipNyAfterLondonPosNet - g.actualNet)} (feste Regel)</>} />
          <Tile label="rückblickend bester Schluss" value={money(g.hindsightBestNet, 0)} sub="nicht handelbar" />
        </div>
      </Card>
      <div className="grid gap-3 lg:grid-cols-2">
        <Card title="London vs. New York" testid="dtm-london-ny">
          <Table head={["Situation", "Tage", "NY-Netto danach"]} rows={[
            ["London profitabel", g.londonPos, <span className={tone(g.nyNetAfterLondonPos)}>{money(g.nyNetAfterLondonPos, 0)}</span>],
            ["  → NY zerstört den Gewinn (Tag ≤ 0)", g.nyDestroyed, ""],
            ["  → NY gibt einen Teil zurück", g.nyPartly, ""],
            ["  → NY verbessert", g.nyImprovedAfterPos, ""],
            ["London negativ", g.londonNeg, <span className={tone(g.nyNetAfterLondonNeg)}>{money(g.nyNetAfterLondonNeg, 0)}</span>],
            ["  → NY rettet den Tag (Tag > 0)", g.nyRescued, ""],
            ["  → NY verschlechtert", g.nyWorsenedAfterNeg, ""],
          ]} />
        </Card>
        <Card title="Giveback-Heatmap (zurückgegebener Tagesgewinn)" testid="dtm-giveback-heatmap">
          <DayCalendar daily={cal} onDay={(d) => onState({ tab: "days", day: d, rule: "D0" })} />
          <p className="text-[11px] text-[var(--fg-dim)]">Intensität = zurückgegebener Betrag (rot). Grau = Tag mit Trades ohne Rückgabe. Klick öffnet den Tag.</p>
        </Card>
      </div>
      <Card title="Tage mit der größten Rückgabe" testid="dtm-giveback-days">
        <Table head={["Tag", "Trades", "Tageshoch", "Ende", "zurückgegeben", "Anteil", "Rückgang ab Trade", "London", "New York", "rückblickend Schluss nach"]}
          onRow={(i) => onState({ tab: "days", day: top[i].day, rule: "D0" })}
          rows={top.map((d) => [deDay(d.day), d.trades, money(d.high, 0), <span className={tone(d.final)}>{money(d.final, 0)}</span>, <span className="text-[var(--gold)]">{money(d.giveback, 0)}</span>,
            d.share == null ? "–" : pc(d.share * 100), d.fromTrade ?? "–", d.london == null ? "–" : money(d.london, 0), d.newYork == null ? "–" : money(d.newYork, 0), `Trade ${d.bestStopAfter} (${money(d.bestStopNet, 0)})`])} />
        <p className="mt-1 text-[11px] text-[var(--gold)]">Rückblickende Analyse – kein handelbarer Schlusspunkt. Die festen Regeln D4–D10/ST1 sind die einzige handelbare Prüfung. Netto D0: {money(d0.net, 0)}.</p>
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ Regime V2
const UNCLEAR_COLOR = "#6b8399";
function RegimeTab({ run }: { run: DtmRun }) {
  const un = run.regime.filter((r) => r.group === "unklar"), v2 = run.regime.filter((r) => r.group === "v2"), v1 = run.regime.filter((r) => r.group === "v1");
  const unclear = v1.find((r) => r.key === "Unklarer Markt");
  const maxShare = Math.max(1, ...un.map((r) => r.share));
  return (
    <>
      <Card title="Was steckt hinter „Unklarer Markt“?" testid="dtm-unclear">
        {unclear && <p className="mb-2 text-[12px] text-[var(--fg-dim)]">V1 nennt {pc(unclear.share)} aller Minuten „unklar“ – dort liegen {unclear.v1Trades} der NY-POC-V1-Trades mit {money(unclear.v1Net, 0)} Netto.
          Deshalb wird „unklar“ nicht pauschal gesperrt, sondern in feste, damals bekannte Gründe zerlegt (erste zutreffende Regel gewinnt).</p>}
        <div className="space-y-1">
          {un.map((r) => (
            <div key={r.key} className="grid grid-cols-[220px_minmax(0,1fr)_260px] items-center gap-2 text-[11px]" data-testid={`dtm-unclear-${r.key}`}>
              <span className="text-[var(--fg)]">{r.key}</span>
              <span className="h-[12px] rounded-[3px] bg-[var(--bg-2)]"><span className="block h-full rounded-[3px]" style={{ width: `${(r.share / maxShare) * 100}%`, background: UNCLEAR_COLOR }} /></span>
              <span className="mono text-right text-[var(--fg-dim)]">{pc(r.share)} der Minuten · V1 {r.v1Trades} T <span className={tone(r.v1Net)}>{money(r.v1Net, 0)}</span> · PF-Portf. <span className={tone(r.pfNet)}>{money(r.pfNet, 0)}</span></span>
            </div>
          ))}
        </div>
        <p className="mt-2 text-[11px] text-[var(--fg-dim)]">„fehlende Daten“ = noch keine geschlossene 5m-Kerze (erste Minuten der Session) bzw. VWAP nicht berechenbar · „unzureichende Vorgeschichte“ = weniger als 4 geschlossene 5m-Kerzen ·
          „Übergang“ = in den 15 Minuten davor war das Regime klar (nur frühere Kerzen).</p>
      </Card>
      <Card title="Market Regime V2 – jeder Zustand mit Begründung, „Unclassified“ bleibt bestehen" testid="dtm-regime-v2">
        <Table head={["Zustand", "Minuten", "Anteil", "London", "New York", "V1 Trades", "V1 Netto", "V1 Erwartung", "Portfolio Trades", "Portfolio Netto", "Beispiel-Begründung"]}
          rows={v2.map((r) => [r.key, r.minutes.toLocaleString("de-DE"), pc(r.share), r.londonMinutes.toLocaleString("de-DE"), r.nyMinutes.toLocaleString("de-DE"), r.v1Trades,
            <span className={tone(r.v1Net)}>{money(r.v1Net, 0)}</span>, f2(r.v1Expectancy), r.pfTrades, <span className={tone(r.pfNet)}>{money(r.pfNet, 0)}</span>, <span className="font-sans text-[11px] text-[var(--fg-dim)]">{r.example}</span>])} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Vergleich mit V1 ohne Filter: V2 ist eine Beschreibung, kein Filter – es wird nichts gesperrt. Kein Zustand wurde gegen die Ergebnisse optimiert.</p>
      </Card>
      <Card title="Regime V1 (unverändert)">
        <Table head={["Regime", "Minuten", "Anteil", "V1 Trades", "V1 Netto", "Portfolio Trades", "Portfolio Netto"]}
          rows={v1.map((r) => [r.key, r.minutes.toLocaleString("de-DE"), pc(r.share), r.v1Trades, <span className={tone(r.v1Net)}>{money(r.v1Net, 0)}</span>, r.pfTrades, <span className={tone(r.pfNet)}>{money(r.pfNet, 0)}</span>])} />
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ Setup-Qualität
function QualityTab({ run }: { run: DtmRun }) {
  const strategies = [...new Set(run.features.map((f) => f.strategy))];
  const [s, setS] = useState(strategies[0] ?? "");
  const rows = run.features.filter((f) => f.strategy === s);
  return (
    <>
      <div className={cn("rounded-lg border px-3 py-2 text-[13px]", run.anyStableFeature ? "border-[var(--key)] text-[var(--key)]" : "border-[var(--gold)] text-[var(--gold)]")} data-testid="dtm-quality-verdict">
        {run.anyStableFeature ? "Mindestens ein Merkmal trennt stabil (Holm, Drittel, Sessions) – nur dieses wird angezeigt." : "Kein Merkmal trennt stabil – es gibt keine belastbare Qualitätsstufe. Deshalb keine A+-Bewertung und kein Punktescore."}
      </div>
      <Card title={`Merkmale je Strategie (${run.features.length} Tests, Holm, Permutation)`} testid="dtm-features"
        right={<Seg label="Strategie" value={s} onChange={setS} opts={strategies.map((x) => ({ key: x, label: configLabel(x) }))} />}>
        <Table head={["Merkmal", "hoch", "niedrig", "n hoch", "n niedrig", "Erw. hoch", "Erw. niedrig", "Diff.", "Drittel", "London", "NY", "p", "Holm p", "stabil", "Hinweis"]}
          rows={rows.map((f) => [f.feature, <span className="font-sans">{f.high}</span>, <span className="font-sans">{f.low}</span>, f.nHigh, f.nLow, f2(f.expHigh), f2(f.expLow), <span className={tone(f.diff)}>{f2(f.diff)}</span>,
            f.thirdDiffs.map((x) => (x == null ? "–" : Math.round(x))).join(" / "), f2(f.londonDiff), f2(f.nyDiff), pv(f.p), pv(f.holmP), f.stable ? "ja" : "nein", <span className="font-sans text-[11px] text-[var(--fg-dim)]">{f.note}</span>])} />
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ Tage & Replay
function DaysTab({ run, st, onState, onReplay }: { run: DtmRun; st: DtmState; onState: On; onReplay: (sourceRun: string, config: string, signal: number) => void }) {
  const cell = run.cells.find((c) => c.config === st.config && c.rule === st.rule)!;
  const days = cell.daily.filter((d) => d.trades > 0);
  const day = st.day ?? days[days.length - 1]?.day ?? null;
  return (
    <>
      <Card title={`Tage · ${configLabel(st.config)} · ${st.rule}`} testid="dtm-days"
        right={<><Pick label="Konfiguration" value={st.config} onChange={(v) => onState({ config: v })} opts={configOpts(run)} />
          <Pick label="Regel" value={st.rule} onChange={(v) => onState({ rule: v })} opts={ruleOpts(run)} /></>}>
        <DayCalendar daily={cell.daily} onDay={(d) => onState({ day: d })} />
      </Card>
      {day && <DayView key={`${st.config}-${st.rule}-${day}`} run={run} config={st.config} rule={st.rule} day={day} onReplay={onReplay} />}
    </>
  );
}

function DayView({ run, config, rule, day, onReplay }: { run: DtmRun; config: string; rule: string; day: string; onReplay: (sourceRun: string, config: string, signal: number) => void }) {
  const [d, setD] = useState<DtmDay | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [t, setT] = useState<number | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    dtmApi.day(run.runId, config, rule, day, ac.signal).then((x) => { setD(x); }).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [run.runId, config, rule, day]);
  if (err) return <p className="text-[13px] text-[var(--red)]" role="alert">{err}</p>;
  if (!d) return <div className="h-[300px] animate-pulse rounded-lg bg-[var(--panel)]" />;
  if (!d.sessions.length) return <p className="text-[12px] text-[var(--fg-dim)]">Keine Session an diesem Tag.</p>;
  const from = Date.parse(d.sessions[0].startUtc), to = Date.parse(d.sessions[d.sessions.length - 1].endUtc);
  const marks = [...new Set(d.events.map((e) => Date.parse(e.at)))].sort((a, b) => a - b);
  const now = t ?? to;
  const status = dtmStatusAt(d, now);
  const hm = (ms: number) => new Date(ms).toISOString().slice(11, 16);
  const step = (dir: 1 | -1) => { const xs = dir > 0 ? marks.filter((m) => m > now) : marks.filter((m) => m < now).reverse(); if (xs.length) setT(xs[0]); };
  const canReplay = run.idsMatch;
  return (
    <div className="grid gap-3 xl:grid-cols-[minmax(0,1fr)_380px]" data-testid="dtm-day-view">
      <div className="space-y-3">
        <Card title={<>{deDay(day)} · {d.label}{!d.consistent && <span className="ml-2 text-[11px] text-[var(--gold)]">Neuberechnung weicht ab</span>}</>}
          right={<span className="mono text-[11px] text-[var(--fg-dim)]">1R = {d.rUsd != null ? money(d.rUsd) : "n. a."}</span>}>
          <div className="mb-2 flex items-center gap-2">
            <button onClick={() => step(-1)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px]" aria-label="vorheriges Ereignis">◀</button>
            <input type="range" min={from} max={to} step={60_000} value={now} onChange={(e) => setT(Number(e.target.value))} className="flex-1" aria-label="Uhrzeit" data-testid="dtm-clock" />
            <button onClick={() => step(1)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px]" aria-label="nächstes Ereignis">▶</button>
            <span className="mono w-[86px] text-right text-[12px] text-[var(--fg)]">{hm(now)} UTC</span>
          </div>
          <ol className="max-h-[300px] space-y-0.5 overflow-y-auto text-[12px]" data-testid="dtm-events">
            {d.events.map((e, i) => {
              const past = Date.parse(e.at) <= now;
              const col = e.action === "StopDay" ? "text-[var(--red)]" : e.action === "StopSession" || e.action === "Wait" ? "text-[var(--gold)]" : e.action === "Allow" ? "text-[var(--key)]" : "text-[var(--fg-dim)]";
              return (
                <li key={i} className={cn("flex cursor-pointer gap-2 rounded px-1 transition-opacity hover:bg-[var(--panel-3)]", !past && "opacity-40")} onClick={() => setT(Date.parse(e.at))}>
                  <span className="mono w-[44px] shrink-0 text-[var(--fg-dim)]">{hm(Date.parse(e.at))}</span>
                  <span className="w-[62px] shrink-0 text-[var(--fg-dim)]">{e.session === "NewYork" ? "New York" : e.session}</span>
                  <span className={cn("w-[92px] shrink-0 font-semibold", col)}>{e.kind === "Abschluss" ? "Abschluss" : e.action ?? "nicht handelbar"}</span>
                  <span className="text-[var(--fg)]">{e.reason}</span>
                </li>
              );
            })}
          </ol>
        </Card>
        <Card title="Trades und nicht genommene Einstiege" testid="dtm-day-trades">
          <Table head={["Zeit", "Session", "Strategie", "Seite", "Status", "Netto", "Grund", ""]}
            rows={[
              ...d.trades.map((x) => [hm(Date.parse(x.entryUtc)), x.session, x.strategy, x.side, <span className="text-[var(--key)]">gehandelt</span>, <span className={tone(x.net)}>{money(x.net)}</span>, x.exitReason,
                canReplay ? <button onClick={() => onReplay(run.sourceRun, config, x.id)} className="text-[var(--cyan)]" data-testid="dtm-replay-link">Replay</button> : ""]),
              ...d.blocked.map((x) => [hm(Date.parse(x.decidedAt)), x.session, x.strategy, x.side,
                <span className={x.kind === "dtm" ? "text-[var(--gold)]" : "text-[var(--fg-dim)]"} style={{ textDecoration: "underline dashed" }}>{x.kind === "dtm" ? "blockiert (Tagesmgmt.)" : x.kind === "position" ? "Position offen" : "nicht handelbar"}</span>,
                x.wouldBe ? <span className="text-[var(--fg-dim)]">wäre {money(x.wouldBe.net)}</span> : "–", <span className="font-sans text-[11px] text-[var(--fg-dim)]">{x.reason}</span>,
                canReplay && x.kind !== "other" ? <button onClick={() => onReplay(run.sourceRun, config, x.id)} className="text-[var(--cyan)]">Replay</button> : ""]),
            ].sort((a, b) => String(a[0]).localeCompare(String(b[0])))} />
        </Card>
      </div>
      <div className="space-y-3">
        <DtmStatusPanel status={status} maxTrades={d.maxTrades} lossLimitR={d.lossLimitR} />
        <Card title="Statusfarben">
          <ul className="space-y-0.5 text-[11px] text-[var(--fg-dim)]">
            <li><b className="text-[#3cf0a0]">● GRÜN</b> Handelsbereit – Signal liegt an, Regeln erlauben den Einstieg</li>
            <li><b className="text-[#22b8f0]">◌ BLAU</b> Warte auf Setup</li>
            <li><b className="text-[#f5e05a]">Ⅱ GELB</b> Handelspause – Position offen oder Session-Stopp</li>
            <li><b className="text-[#d9a441]">★ GOLD</b> Tagesziel erreicht</li>
            <li><b className="text-[#f0566a]">■ ROT</b> Tagesverlustlimit / Verlustserie</li>
            <li><b className="text-[#8fa3b8]">— GRAU</b> Session beendet (Close-Out, Tradezahl erreicht)</li>
          </ul>
        </Card>
      </div>
    </div>
  );
}

export const DTM_CONFIGS = Object.keys(DTM_CONFIG_LABEL);
