// Ergebnisseite Smart POI Orderflow Scalper (docs/SMART_POI_RULES.md): Überblick (8 Antworten) | Alle Varianten | Zelle | Indikatoren | POI & Score | Robustheit | Journal.
// Nur gespeicherte Simulationswerte; Urteil aus den Zahlen, nicht geschönt. Keine Orders, keine Live-Steuerung.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { equityOf, type NyPocTrade } from "@/lib/nypocApi";
import {
  SP_ACCOUNTS, SP_EXITS, accOf, answersOf, cellOf, smartPoiApi, strategyLabel, variantLabel, verdictOf,
  type SpAccountKey, type SpCell, type SpDecision, type SpExitId, type SpJournal, type SpRun,
} from "@/lib/smartPoiApi";
import { EquityPanel } from "./RunResults";
import { Histogram } from "@/components/backtesting/charts";
import { McFan, MonthHeatmap } from "./nypocCharts";

export type SpTab = "overview" | "table" | "cell" | "indicators" | "poi" | "robust" | "journal";
export const SP_TABS: { key: SpTab; label: string }[] = [
  { key: "overview", label: "Überblick" }, { key: "table", label: "Alle Varianten" }, { key: "cell", label: "Variante im Detail" },
  { key: "indicators", label: "Indikatoren" }, { key: "poi", label: "POI & Score" }, { key: "robust", label: "Robustheit" }, { key: "journal", label: "Journal" },
];
export type SpKind = "all" | "traded" | "rejected" | "skipped" | "na";
export interface SpState { tab: SpTab; strategy: string; variant: string; exit: SpExitId; account: SpAccountKey; kind: SpKind }
export const SP_KINDS: { key: SpKind; label: string }[] = [
  { key: "all", label: "Alle" }, { key: "traded", label: "Gehandelt" }, { key: "rejected", label: "Abgelehnt" }, { key: "skipped", label: "Verworfen" }, { key: "na", label: "Nicht auswertbar" },
];

const f2 = (v: number | null | undefined) => (v == null ? "–" : (Math.abs(v) < 0.005 ? 0 : v).toFixed(2).replace(".", ","));
const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");
const deDay = (d: string | null | undefined) => (d ? d.split("-").reverse().join(".") : "–");
const sess = (s: string) => (s === "NewYork" ? "New York" : s);
const short = (v: string) => ({ basis: "Basis", voll: "Voll", komplett: "Komplett", score3: "Score ≥ 3" } as Record<string, string>)[v] ?? `+B${v.slice(1)}`;
const EXIT_SHORT: Record<string, string> = { A: "A 1,5 R · 3 min", B: "B 2 R · 5 min", C: "C Gegenzone · 5 min", D: "D Trailing · 5 min" };

export function SmartPoiReport({ runId, state, onState, onBack, onTrade, onCandidate }: {
  runId: string; state: SpState; onState: (p: Partial<SpState>) => void; onBack: () => void;
  onTrade: (s: string, v: string, x: string, rid: number) => void; onCandidate: (s: string, v: string, x: string, key: string) => void;
}) {
  const [run, setRun] = useState<SpRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setRun(null); setErr(null);
    smartPoiApi.run(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId]);
  if (err) return <Frame onBack={onBack}><p className="text-[13px] text-[var(--red)]" role="alert">{err}</p></Frame>;
  if (!run) return <Frame onBack={onBack}><div className="h-[420px] animate-pulse rounded-lg bg-[var(--panel)]" /></Frame>;
  const openCell = (c: SpCell) => onState({ tab: "cell", strategy: c.strategy, variant: c.variant, exit: c.exit });
  return (
    <Frame onBack={onBack}>
      <header className="flex flex-wrap items-center gap-x-3 gap-y-1.5 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="sp-head">
        <span className="text-[16px] font-semibold text-[var(--fg)]">{run.strategy}</span>
        <Chip>{run.coverage.sessions} Sessions · London {run.coverage.london} · New York {run.coverage.newYork}</Chip>
        <Chip>{deDay(run.from)} – {deDay(run.to)}</Chip>
        <Chip>1 MNQ · max. 1 Position · {money(run.feePerSide)} USD/Seite · {run.slippageTicks} Tick</Chip>
        <Chip>{num(run.coverage.zones, 0)} Zonen · {num(run.coverage.candidates, 0)} Basissignale</Chip>
        <Chip tone="gold" title={`Regeln: ${run.rulesDoc}`}>Regeln vor dem Lauf festgelegt {deDay(run.frozenAt)}</Chip>
        <Chip tone="gold">bekannte Forschungsdaten – kein Holdout</Chip>
      </header>
      <nav role="tablist" className="flex flex-wrap gap-1" data-testid="sp-tabs">
        {SP_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={state.tab === t.key} onClick={() => onState({ tab: t.key })} data-testid={`sp-tab-${t.key}`}
            className={cn("h-8 rounded-md px-4 text-[13px] transition-colors duration-150", state.tab === t.key ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)] ring-1 ring-[var(--cyan)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </nav>
      <div key={state.tab} className="report-fade space-y-3">
        {state.tab === "overview" && <Overview run={run} state={state} onState={onState} onCell={openCell} />}
        {state.tab === "table" && <AllCells run={run} state={state} onState={onState} onCell={openCell} />}
        {state.tab === "cell" && <CellTab run={run} state={state} onState={onState} onTrade={onTrade} />}
        {state.tab === "indicators" && <Indicators run={run} state={state} onState={onState} />}
        {state.tab === "poi" && <PoiScore run={run} />}
        {state.tab === "robust" && <Robust run={run} state={state} onState={onState} onCell={openCell} />}
        {state.tab === "journal" && <JournalTab run={run} state={state} onState={onState} onTrade={onTrade} onCandidate={onCandidate} />}
      </div>
    </Frame>
  );
}

function Frame({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-3" data-testid="sp-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="sp-back">← Alle Ergebnisse</button>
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
const exitOpts = SP_EXITS.map((x) => ({ key: x, label: EXIT_SHORT[x] }));
const stratOpts = (run: SpRun) => run.strategies.map((s) => ({ key: s.id, label: s.label }));
function SmallTable({ head, rows, testid }: { head: string[]; rows: React.ReactNode[][]; testid?: string }) {
  return (
    <div className="overflow-x-auto" data-testid={testid}>
      <table className="w-full text-[12px]">
        <thead><tr className="text-[var(--fg-dim)]">{head.map((h, i) => <th key={i} className={cn("py-1 font-normal", i ? "text-right" : "text-left")}>{h}</th>)}</tr></thead>
        <tbody>{rows.map((r, i) => <tr key={i} className="mono border-t border-[var(--line)]">{r.map((c, j) => <td key={j} className={cn("py-1", j ? "text-right" : "font-sans text-[var(--fg)]")}>{c}</td>)}</tr>)}</tbody>
      </table>
    </div>
  );
}

// =============================================================================================
// Überblick – Antworten auf die acht Fragen
// =============================================================================================
function Overview({ run, state, onState, onCell }: { run: SpRun; state: SpState; onState: (p: Partial<SpState>) => void; onCell: (c: SpCell) => void }) {
  const a = useMemo(() => answersOf(run), [run]);
  const mt = run.multipleTesting, v1 = run.v1;
  const pos = run.cells.filter((c) => (accOf(c)?.metrics.net ?? 0) > 0).length;
  const Ans = ({ n, q, children }: { n: number; q: string; children: React.ReactNode }) => (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--bg-2)] p-2.5" data-testid={`sp-q${n}`}>
      <div className="mb-1 text-[12px] text-[var(--fg-dim)]"><span className="mono text-[var(--cyan)]">{n}</span> · {q}</div>
      <div className="text-[13px] text-[var(--fg)]">{children}</div>
    </div>
  );
  const cellLink = (c: SpCell | null, k: SpAccountKey = "Beide") => c ? (
    <button className="text-left underline-offset-2 hover:underline" onClick={() => onCell(c)}>
      {strategyLabel(run, c.strategy)} · {short(c.variant)} · Ausstieg {c.exit}: <b className={tone(accOf(c, k)?.metrics.net)}>{money(accOf(c, k)?.metrics.net, 0)}</b> bei {accOf(c, k)?.trades} Trades (PF {num(accOf(c, k)?.metrics.profitFactor, 2)})
    </button>) : <span className="text-[var(--fg-dim)]">keine Zelle mit ≥ 30 Trades</span>;
  return (
    <>
      <Card testid="sp-verdict" className={a.anyEdge ? "border-[var(--key)]" : "border-[var(--red)]"}
        title={a.anyEdge ? "Urteil: mindestens eine Variante besteht alle Prüfungen" : "Urteil: kein belastbarer Vorteil nach Kosten und Robustheitsprüfungen"}>
        <p className="text-[13px] text-[var(--fg)]">
          {pos} von {run.cells.length} Varianten sind netto positiv – alle mit wenigen Trades. Beste Zelle nach t-Statistik: <b>{mt.candidate}</b> ({mt.candidateN} Trades,
          Ø {money(mt.candidateMean)} je Trade, t = {num(mt.candidateT, 2)}, Roh-p {num(mt.rawP, 3)}, Holm {num(mt.holm, 2)}, Reality Check p {num(mt.realityCheckP, 3)}).
          {" "}Die Basissignale liegen schon <b>vor</b> Kosten nahe null (Brutto je Trade {a.exits.map((e) => `${e.exit} ${money(e.grossPerTrade)}`).join(" · ")}) – Gebühren und Slippage machen sie negativ.
        </p>
        {a.edge && !a.edge.ok && <p className="mt-1 text-[12px] text-[var(--red)]">✗ {a.edge.reasons.join(" · ")}</p>}
      </Card>
      <div className="grid gap-2 lg:grid-cols-2">
        <Ans n={1} q="Welche POIs liefern die besten Ergebnisse?">
          Beste Basissignal-Erwartung (≥ 100 Trades, Ausstieg A): {a.pois.best.map((p) => <span key={p.type} className="mr-3 inline-block">{p.label} <b className={tone(p.tradeExpectancy)}>{money(p.tradeExpectancy)}</b></span>)}.
          {" "}Keine POI-Art ist nach Kosten positiv genug für einen Handel. HVN: Reaktion {num(a.pois.hvn?.reactionRate, 1)} % / Bruch {num(a.pois.hvn?.breakRate, 1)} % · Swing-Tief: {num(a.pois.swing?.reactionRate, 1)} % / {num(a.pois.swing?.breakRate, 1)} %.
          {" "}Erste Berührung {num(a.pois.firstRate, 1)} % Reaktion gegen wiederholte {num(a.pois.repeatRate, 1)} %.
        </Ans>
        <Ans n={2} q="Welche Orderflow-Bestätigung verbessert die Ergebnisse?">
          {a.indicators.filter((x) => x.evaluated > 0).sort((x, y) => (y.avgDelta ?? -99) - (x.avgDelta ?? -99)).slice(0, 4).map((x) => (
            <span key={x.id} className="mr-3 inline-block">{x.label}: <b className={tone(x.avgDelta)}>{x.avgDelta != null && x.avgDelta > 0 ? "+" : ""}{money(x.avgDelta)}</b>/Trade ({x.better}/{x.evaluated} Strategien besser)</span>))}
          {" "}— verbessert die Erwartung teils, macht sie aber {a.indicators.some((x) => x.positive > 0) ? "nur vereinzelt" : "nirgends"} positiv (gleiche Datenbasis, Ausstieg A, ≥ 30 Trades).
        </Ans>
        <Ans n={3} q="Welche Strategie funktioniert in London?">{cellLink(a.london, "London")}<span className="text-[12px] text-[var(--fg-dim)]"> – Einzelergebnis, Mehrfachtest nicht bestanden.</span></Ans>
        <Ans n={4} q="Welche Strategie funktioniert in New York?">{cellLink(a.newYork, "NewYork")}<span className="text-[12px] text-[var(--fg-dim)]"> – Einzelergebnis, Mehrfachtest nicht bestanden.</span></Ans>
        <Ans n={5} q="Welches Ausstiegsmodell ist am besten?">
          {a.exits.map((e) => <span key={e.exit} className="mr-3 inline-block">{EXIT_SHORT[e.exit]}: <b className={tone(e.netPerTrade)}>{money(e.netPerTrade)}</b>/Trade ({num(e.trades, 0)})</span>)}
          {" "}→ am wenigsten schlecht: <b>{a.bestExit}</b> (filtert über das Gegenzonen-Ziel ≥ 1 R die meisten Trades weg) – kein Modell macht die Basis profitabel.
        </Ans>
        <Ans n={6} q="Wie stark schadet häufigeres Trading?">
          {a.frequency.map((f) => <span key={f.strategy} className="mr-3 inline-block">{f.strategy}: {num(f.perSession, 1)}/Session, Kosten <b className="text-[var(--red)]">{money(-f.costs, 0)}</b></span>)}
          {" "}— Kosten je Trade ≈ {money(a.frequency[0]?.costPerTrade)} (2 × Gebühr + 2 Ticks). Bei Brutto ≈ 0 wächst der Verlust linear mit der Tradezahl.
        </Ans>
        <Ans n={7} q="Welche Strategie ergänzt NY POC V1 sinnvoll?">
          {a.complement ? <>{cellLink(a.complement)}; Tageskorrelation {f2(a.complement.corrV1)}, gemeinsam {money(a.complement.combinedNet, 0)} (V1 allein {money(v1?.metrics.net, 0)}) – aber zu wenige Trades und nicht signifikant: <b>keine belastbare Ergänzung</b>.</>
            : "Keine Variante mit ≥ 30 Trades erhöht das gemeinsame Ergebnis mit V1."}
        </Ans>
        <Ans n={8} q="Bleibt nach Kosten und Robustheitsprüfungen ein Vorteil?">
          <b className={a.anyEdge ? "text-[var(--key)]" : "text-[var(--red)]"}>{a.anyEdge ? "Ja – siehe bestandene Zellen." : "Nein."}</b>{" "}
          Score-Test: {run.scoreTest.verdict}
        </Ans>
      </div>
      <Headline run={run} state={state} onState={onState} onCell={onCell} />
    </>
  );
}

function Headline({ run, state, onState, onCell }: { run: SpRun; state: SpState; onState: (p: Partial<SpState>) => void; onCell: (c: SpCell) => void }) {
  const v1 = run.v1;
  const v1m = !v1 ? null : state.account === "London" ? v1.london : state.account === "NewYork" ? v1.newYork : v1.metrics;
  return (
    <Card title="Basis · Voll · Vollständige Regel je Strategie" testid="sp-headline"
      right={<><Seg value={state.exit} onChange={(x) => onState({ exit: x })} opts={exitOpts} label="Ausstieg" /><Seg value={state.account} onChange={(x) => onState({ account: x })} opts={SP_ACCOUNTS} label="Konto" /></>}>
      <div className="overflow-x-auto">
        <table className="w-full min-w-[980px] text-[12px]">
          <thead><tr className="text-[var(--fg-dim)]">{["", "Stufe", "Signale", "Trades", "je Session", "Netto", "Brutto", "PF", "Treffer", "Erwartung", "Max. DD", "Stress 2 T", "ohne 5 beste", ""].map((h, i) => <th key={i} className={cn("py-1 font-normal", i > 1 ? "text-right" : "text-left")}>{h}</th>)}</tr></thead>
          <tbody>
            {v1m && <tr className="mono border-t border-[var(--line)]"><td className="py-1 font-sans font-semibold text-[var(--key)]">NY POC V1</td><td className="font-sans text-[var(--fg-dim)]">eingefroren</td><td /><td className="text-right">{v1m.trades}</td><td /><td className={cn("text-right", tone(v1m.net))}>{money(v1m.net, 0)}</td><td /><td className="text-right">{num(v1m.profitFactor, 2)}</td><td className="text-right">{num(v1m.winRate, 1)} %</td><td className="text-right">{money(v1m.expectancy)}</td><td className="text-right">{money(-v1m.maxDrawdown, 0)}</td><td /><td className="text-right">{state.account === "Beide" ? money(v1?.withoutBestDays["5"], 0) : ""}</td><td /></tr>}
            {run.strategies.flatMap((s) => ["basis", "voll", "komplett"].map((v, k) => {
              const c = cellOf(run, s.id, v, state.exit); const a = accOf(c, state.account); const m = a?.metrics;
              if (!c || !a || !m) return null;
              const both = state.account === "Beide";
              return (
                <tr key={c.key} className={cn("mono border-t border-[var(--line)] hover:bg-[var(--panel-3)]", k === 0 && "border-t-[var(--line-2)]")}>
                  <td className="py-1 font-sans text-[var(--fg)]">{k === 0 ? s.label : ""}</td>
                  <td className="font-sans text-[var(--fg-dim)]">{short(v)}</td>
                  <td className="text-right">{num(c.signals, 0)}</td><td className="text-right">{a.trades}</td><td className="text-right">{num(a.tradesPerSession, 2)}</td>
                  <td className={cn("text-right", tone(m.net))}>{money(m.net, 0)}</td><td className={cn("text-right", tone(both ? c.grossNet : null))}>{both ? money(c.grossNet, 0) : ""}</td>
                  <td className="text-right">{num(m.profitFactor, 2)}</td><td className="text-right">{num(m.winRate, 1)} %</td><td className={cn("text-right", tone(m.expectancy))}>{money(m.expectancy)}</td>
                  <td className="text-right">{money(-m.maxDrawdown, 0)}</td>
                  <td className={cn("text-right", tone(both ? c.costStress[1]?.net : null))}>{both ? money(c.costStress[1]?.net, 0) : ""}</td>
                  <td className={cn("text-right", tone(both ? c.withoutBestDays["5"] : null))}>{both ? money(c.withoutBestDays["5"], 0) : ""}</td>
                  <td className="text-right"><button onClick={() => onCell(c)} className="text-[var(--cyan)] hover:underline">Details</button></td>
                </tr>
              );
            }))}
          </tbody>
        </table>
      </div>
      <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Basis = Preisreaktion an der Zone ohne Orderflow · Voll = mit vorgesehener Bestätigung · Komplett = Voll + Score ≥ 3. Brutto, Stress und „ohne 5 beste Tage“ im gemeinsamen Konto.</p>
    </Card>
  );
}

// =============================================================================================
// Alle Varianten (vollständige Tabelle)
// =============================================================================================
type SortKey = "net" | "trades" | "pf" | "exp" | "dd" | "gross" | "s3" | "wb5";
function AllCells({ run, state, onState, onCell }: { run: SpRun; state: SpState; onState: (p: Partial<SpState>) => void; onCell: (c: SpCell) => void }) {
  const [sort, setSort] = useState<SortKey>("net");
  const [strat, setStrat] = useState<string>("all");
  const [ex, setEx] = useState<string>("all");
  const val = (c: SpCell, k: SortKey) => {
    const m = accOf(c, state.account)!.metrics;
    return k === "net" ? m.net : k === "trades" ? m.trades : k === "pf" ? (m.profitFactor ?? 0) : k === "exp" ? (m.expectancy ?? -1e9) : k === "dd" ? -m.maxDrawdown
      : k === "gross" ? c.grossNet : k === "s3" ? (c.costStress[2]?.net ?? -1e9) : (c.withoutBestDays["5"] ?? -1e9);
  };
  const rows = run.cells.filter((c) => (strat === "all" || c.strategy === strat) && (ex === "all" || c.exit === ex)).sort((a, b) => val(b, sort) - val(a, sort));
  const H = ({ k, children }: { k?: SortKey; children: React.ReactNode }) => (
    <th className="py-1 text-right font-normal">{k ? <button onClick={() => setSort(k)} className={cn("hover:text-[var(--fg)]", sort === k && "font-semibold text-[var(--cyan)]")}>{children}{sort === k ? " ▾" : ""}</button> : children}</th>
  );
  return (
    <Card title={`Alle ${run.cells.length} Varianten (5 Strategien × 13 Varianten × 4 Ausstiege) – auch die schlechten`} testid="sp-all"
      right={<>
        <Seg value={strat} onChange={setStrat} opts={[{ key: "all", label: "Alle" }, ...run.strategies.map((s) => ({ key: s.id, label: s.id }))]} label="Strategie" />
        <Seg value={ex} onChange={setEx} opts={[{ key: "all", label: "Alle" }, ...SP_EXITS.map((x) => ({ key: x, label: x }))]} label="Ausstieg" />
        <Seg value={state.account} onChange={(x) => onState({ account: x })} opts={SP_ACCOUNTS} label="Konto" />
      </>}>
      <div className="max-h-[640px] overflow-auto">
        <table className="w-full min-w-[1280px] text-[12px]">
          <thead className="sticky top-0 bg-[var(--panel)]"><tr className="text-[var(--fg-dim)]">
            <th className="py-1 text-left font-normal">Strategie</th><th className="text-left font-normal">Variante</th><th className="text-left font-normal">Ausstieg</th>
            <H>Signale</H><H k="trades">Trades</H><H>je Sess.</H><H k="net">Netto</H><H k="gross">Brutto</H><H k="pf">PF</H><H>Treffer</H><H k="exp">Erwartung</H><H>Ø R</H>
            <H k="dd">Max. DD</H><H>Serie</H><H>Ø Halten</H><H>MAE/MFE</H><H>Stress 1/2/3 T</H><H k="wb5">ohne 5 beste</H>
          </tr></thead>
          <tbody>
            {rows.map((c) => {
              const a = accOf(c, state.account)!, m = a.metrics, both = state.account === "Beide";
              return (
                <tr key={c.key} onClick={() => onCell(c)} className="mono cursor-pointer border-t border-[var(--line)] hover:bg-[var(--panel-3)]">
                  <td className="py-1 font-sans text-[var(--fg)]">{c.strategy}</td><td className="font-sans text-[var(--fg-dim)]">{variantLabel(run, c.variant)}</td><td className="font-sans">{c.exit}</td>
                  <td className="text-right">{num(c.signals, 0)}</td><td className="text-right">{a.trades}</td><td className="text-right">{num(a.tradesPerSession, 2)}</td>
                  <td className={cn("text-right", tone(m.net))}>{money(m.net, 0)}</td><td className={cn("text-right", tone(both ? c.grossNet : null))}>{both ? money(c.grossNet, 0) : ""}</td>
                  <td className="text-right">{num(m.profitFactor, 2)}</td><td className="text-right">{num(m.winRate, 1)}</td><td className={cn("text-right", tone(m.expectancy))}>{money(m.expectancy)}</td>
                  <td className="text-right">{num(m.avgR, 2)}</td><td className="text-right">{money(-m.maxDrawdown, 0)}</td><td className="text-right">{m.maxLosingStreak}</td>
                  <td className="text-right">{num(m.avgHoldMinutes, 1)}</td><td className="text-right">{money(m.avgMaeUsd, 0)}/{money(m.avgMfeUsd, 0)}</td>
                  <td className="text-right">{both ? c.costStress.map((s) => money(s.net, 0)).join(" / ") : ""}</td>
                  <td className={cn("text-right", tone(both ? c.withoutBestDays["5"] : null))}>{both ? money(c.withoutBestDays["5"], 0) : ""}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Zeile anklicken → Variante im Detail. Spaltenkopf → sortieren. Stress und „ohne 5 beste Tage“ im gemeinsamen Konto.</p>
    </Card>
  );
}

// =============================================================================================
// Variante im Detail
// =============================================================================================
function CellPicker({ run, state, onState }: { run: SpRun; state: SpState; onState: (p: Partial<SpState>) => void }) {
  return (
    <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2">
      <Seg value={state.strategy} onChange={(x) => onState({ strategy: x })} opts={stratOpts(run)} label="Strategie" />
      <select value={state.variant} onChange={(e) => onState({ variant: e.target.value })} aria-label="Variante"
        className="h-7 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]">
        {run.variants.map((v) => <option key={v.id} value={v.id}>{v.label}</option>)}
      </select>
      <Seg value={state.exit} onChange={(x) => onState({ exit: x })} opts={exitOpts} label="Ausstieg" />
    </div>
  );
}

function CellTab({ run, state, onState, onTrade }: { run: SpRun; state: SpState; onState: (p: Partial<SpState>) => void; onTrade: (s: string, v: string, x: string, rid: number) => void }) {
  const c = cellOf(run, state.strategy, state.variant, state.exit);
  const [trades, setTrades] = useState<NyPocTrade[] | null>(null);
  useEffect(() => {
    const ac = new AbortController(); setTrades(null);
    smartPoiApi.trades(run.runId, state.strategy, state.variant, state.exit, ac.signal).then(setTrades).catch(() => setTrades([]));
    return () => ac.abort();
  }, [run.runId, state.strategy, state.variant, state.exit]);
  const series = useMemo(() => equityOf(trades ?? []), [trades]);
  if (!c) return null;
  const v = verdictOf(run, c);
  const [lon, ny, both] = (["London", "NewYork", "Beide"] as SpAccountKey[]).map((k) => accOf(c, k)!);
  const best = [...(trades ?? [])].sort((a, b) => b.net - a.net);
  return (
    <>
      <CellPicker run={run} state={state} onState={onState} />
      <Card testid="sp-cell-verdict" className={v.ok ? "border-[var(--key)]" : "border-[var(--red)]"} title={`${strategyLabel(run, c.strategy)} · ${variantLabel(run, c.variant)} · ${EXIT_SHORT[c.exit]}`}>
        <p className={cn("text-[13px]", v.ok ? "text-[var(--key)]" : "text-[var(--red)]")}>{v.ok ? "✓ besteht alle Prüfungen" : `✗ ${v.reasons.join(" · ")}`}</p>
      </Card>
      <div className="grid grid-cols-2 gap-2 md:grid-cols-4 xl:grid-cols-8">
        <Tile label="Netto (beide)" value={money(both.metrics.net, 0)} cls={tone(both.metrics.net)} sub={`Brutto ${money(c.grossNet, 0)}`} />
        <Tile label="London · New York" value={<span className="text-[15px]"><span className={tone(lon.metrics.net)}>{money(lon.metrics.net, 0)}</span> · <span className={tone(ny.metrics.net)}>{money(ny.metrics.net, 0)}</span></span>} sub={`${lon.trades} · ${ny.trades} Trades`} />
        <Tile label="Trades · je Session" value={<span className="text-[15px]">{both.trades} · {num(both.tradesPerSession, 2)}</span>} sub={`${num(c.signals, 0)} Signale`} />
        <Tile label="PF · Treffer" value={<span className="text-[15px]">{num(both.metrics.profitFactor, 2)} · {num(both.metrics.winRate, 1)} %</span>} />
        <Tile label="Erwartung · Ø R" value={<span className="text-[15px]">{money(both.metrics.expectancy)} · {num(both.metrics.avgR, 2)}</span>} cls={tone(both.metrics.expectancy)} />
        <Tile label="Max. DD · Serie" value={<span className="text-[15px]">{money(-both.metrics.maxDrawdown, 0)} · {both.metrics.maxLosingStreak}</span>} cls="text-[var(--red)]" />
        <Tile label="Ø Halten · mehrdeutig" value={<span className="text-[15px]">{num(both.metrics.avgHoldMinutes, 1)} min · {both.metrics.ambiguous}</span>} />
        <Tile label="Korrelation zu V1" value={f2(c.corrV1)} sub={c.combinedNet != null ? `gemeinsam ${money(c.combinedNet, 0)}` : undefined} />
      </div>
      <Card title="Equity & Drawdown · gemeinsames Konto">{trades ? <EquityPanel series={series} height={340} /> : <div className="h-[340px] animate-pulse rounded bg-[var(--bg-2)]" />}</Card>
      <div className="grid gap-3 xl:grid-cols-[minmax(0,1.3fr)_minmax(0,1fr)]">
        <Card title="Monate & Quartale"><MonthHeatmap monthly={c.monthly} quarterly={c.quarters} /></Card>
        <Card title="Stabilität & verworfene Signale">
          <SmallTable head={["Halbjahr", "Trades", "Netto", "PF"]} rows={c.halves.map((h) => [h.key, h.trades, <span className={tone(h.net)}>{money(h.net, 0)}</span>, num(h.profitFactor, 2)])} />
          <SmallTable head={["Kostenstress", "Trades", "Netto", "PF"]} rows={c.costStress.map((s) => [`${s.slippageTicks} Tick je Fill`, s.trades, <span className={tone(s.net)}>{money(s.net, 0)}</span>, num(s.profitFactor, 2)])} />
          <SmallTable head={["ohne beste Tage", "Netto"]} rows={Object.entries(c.withoutBestDays).map(([k, n]) => [`ohne ${k}`, <span className={tone(n)}>{money(n, 0)}</span>])} />
          <SmallTable head={["Verworfen (gemeinsames Konto)", "Anzahl"]} rows={Object.entries(c.skips).sort((a, b) => b[1] - a[1]).map(([k, n]) => [k, n])} />
        </Card>
      </div>
      {trades && trades.length > 0 && (
        <Card title="Direkt ins Replay" testid="sp-cell-trades">
          <div className="grid gap-2 md:grid-cols-2">
            {[["Größte Gewinner", best.slice(0, 5)], ["Größte Verlierer", best.slice(-5).reverse()]].map(([t, xs]) => (
              <div key={t as string}><div className="mb-1 text-[12px] text-[var(--fg-dim)]">{t as string}</div>
                {(xs as NyPocTrade[]).map((x) => (
                  <button key={x.reactionId} onClick={() => onTrade(c.strategy, c.variant, c.exit, x.reactionId)}
                    className="mono flex w-full justify-between rounded px-1.5 py-0.5 text-left text-[12px] hover:bg-[var(--panel-3)]">
                    <span className="text-[var(--fg)]">{deDay(x.day)} {sess(x.session)} {x.entryUtc.slice(11, 16)} UTC {x.side}</span><span className={tone(x.net)}>{money(x.net)}</span>
                  </button>))}
              </div>))}
          </div>
        </Card>
      )}
    </>
  );
}

// =============================================================================================
// Indikatoren (Ablation auf gleicher Datenbasis)
// =============================================================================================
function Indicators({ run, state, onState }: { run: SpRun; state: SpState; onState: (p: Partial<SpState>) => void }) {
  const rows = run.ablation.filter((a) => a.strategy === state.strategy && a.exit === state.exit);
  const a = useMemo(() => answersOf(run), [run]);
  return (
    <>
      <Card title="Welche Bestätigung verbessert die Basis? (über alle Strategien, Ausstieg A)" testid="sp-ind-summary">
        <SmallTable head={["Bestätigung", "Strategien besser", "Ø Δ Erwartung", "mit positiver Erwartung", "Verluste verhindert", "Gewinner ausgeschlossen"]}
          rows={a.indicators.map((x) => [x.label, `${x.better}/${x.evaluated}`, <span className={tone(x.avgDelta)}>{money(x.avgDelta)}</span>, x.positive, num(x.prevented, 0), num(x.excluded, 0)])} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Nur Strategien mit ≥ 30 bestätigten Trades. Fehlende Daten zählen nie als „nein“: Vergleich nur auf Signalen, bei denen der Indikator auswertbar ist.</p>
      </Card>
      <Card title={`Ablation · ${strategyLabel(run, state.strategy)} · ${EXIT_SHORT[state.exit]}`} testid="sp-ablation"
        right={<><Seg value={state.strategy} onChange={(x) => onState({ strategy: x })} opts={run.strategies.map((s) => ({ key: s.id, label: s.id }))} label="Strategie" />
          <Seg value={state.exit} onChange={(x) => onState({ exit: x })} opts={SP_EXITS.map((x) => ({ key: x, label: x }))} label="Ausstieg" /></>}>
        <div className="overflow-x-auto">
          <table className="w-full min-w-[1080px] text-[12px]">
            <thead><tr className="text-[var(--fg-dim)]">{["Filter", "auswertbar", "Basis Erwartung", "bestanden", "Erwartung", "Treffer", "abgelehnt", "Erwartung", "Verluste verhindert", "Gewinner ausgeschl.", "Δ Erwartung"].map((h, i) => <th key={i} className={cn("py-1 font-normal", i ? "text-right" : "text-left")}>{h}</th>)}</tr></thead>
            <tbody>{rows.map((r) => {
              const d = r.pass.expectancy != null && r.base.expectancy != null ? r.pass.expectancy - r.base.expectancy : null;
              return (
                <tr key={r.indicator} className="mono border-t border-[var(--line)]">
                  <td className="py-1 font-sans text-[var(--fg)]">{r.label}</td>
                  <td className="text-right">{num(r.evaluable, 0)}/{num(r.signals, 0)}</td><td className={cn("text-right", tone(r.base.expectancy))}>{money(r.base.expectancy)}</td>
                  <td className="text-right">{num(r.pass.n, 0)}</td><td className={cn("text-right", tone(r.pass.expectancy))}>{money(r.pass.expectancy)}</td><td className="text-right">{num(r.pass.winRate, 1)}</td>
                  <td className="text-right">{num(r.rejected.n, 0)}</td><td className={cn("text-right", tone(r.rejected.expectancy))}>{money(r.rejected.expectancy)}</td>
                  <td className="text-right text-[var(--key)]">{num(r.losersPrevented, 0)}</td><td className="text-right text-[var(--red)]">{num(r.winnersExcluded, 0)}</td>
                  <td className={cn("text-right font-semibold", tone(d))}>{d == null ? "–" : `${d > 0 ? "+" : ""}${money(d)}`}</td>
                </tr>);
            })}</tbody>
          </table>
        </div>
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Unabhängige Einzelsimulation je Basissignal (ohne Positionssperre), Kosten wie im Lauf. „Verluste verhindert“ = abgelehnte Signale mit Verlust; „Gewinner ausgeschlossen“ = abgelehnte mit Gewinn.</p>
      </Card>
    </>
  );
}

// =============================================================================================
// POI & Score
// =============================================================================================
function PoiScore({ run }: { run: SpRun }) {
  const [sort, setSort] = useState<"touches" | "react" | "exp">("touches");
  const rows = [...run.poiTypes].sort((a, b) => sort === "touches" ? b.touches - a.touches : sort === "react" ? (b.reactionRate ?? -1) - (a.reactionRate ?? -1) : (b.tradeExpectancy ?? -99) - (a.tradeExpectancy ?? -99));
  const st = run.scoreTest;
  return (
    <>
      <Card title="Score-Test (vorab festgelegt)" testid="sp-score" className={st.accepted ? "border-[var(--key)]" : "border-[var(--red)]"}>
        <p className={cn("mb-2 text-[13px]", st.accepted ? "text-[var(--key)]" : "text-[var(--red)]")}>{st.verdict}</p>
        <div className="mb-2 flex flex-wrap gap-3 text-[12px]">
          {[["Spearman ρ > 0, p < 0,05", st.criterion1, `ρ = ${num(st.rho, 3)}, p = ${num(st.p, 4)}`], ["Score ≥ 3 positiv und besser", st.criterion2, `${money(st.meanHigh)} vs. ${money(st.meanLow)}`], ["London und New York gleich", st.criterion3, ""]].map(([l, ok, t]) => (
            <span key={l as string} className={ok ? "text-[var(--key)]" : "text-[var(--red)]"}>{ok ? "✓" : "✗"} {l as string} {t as string}</span>))}
        </div>
        <SmallTable head={["Score", "Signale", "Netto", "Ø je Signal", "Treffer", "London Ø", "New York Ø"]}
          rows={st.buckets.map((b) => [b.key, num(b.n, 0), <span className={tone(b.net)}>{money(b.net, 0)}</span>, <span className={tone(b.mean)}>{money(b.mean)}</span>, `${num(b.winRate, 1)} %`, <span className={tone(b.londonMean)}>{money(b.londonMean)}</span>, <span className={tone(b.newYorkMean)}>{money(b.newYorkMean)}</span>])} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Alle {num(st.n, 0)} unabhängig simulierten Basissignale, Ausstieg {st.exit}. Score −4 … +8 aus Konfluenz, Volumen, Frische, Alter, früherer Reaktion, 5m-Kontext, Raum, Volatilität.</p>
      </Card>
      <Card title="POI-Arten: Reaktion an der Zone und Basissignale" testid="sp-poi-types"
        right={<Seg value={sort} onChange={setSort} opts={[{ key: "touches", label: "Berührungen" }, { key: "react", label: "Reaktionsrate" }, { key: "exp", label: "Erwartung" }]} label="Sortierung" />}>
        <div className="overflow-x-auto">
          <table className="w-full min-w-[1080px] text-[12px]">
            <thead><tr className="text-[var(--fg-dim)]">{["POI-Art", "Familie", "Berührungen", "Reaktion", "Ø Stärke", "Bruch", "1. Berührung", "Reaktion", "wiederholt", "Reaktion", "Basis-Trades", "Netto", "Erwartung", "Treffer"].map((h, i) => <th key={i} className={cn("py-1 font-normal", i > 1 ? "text-right" : "text-left")}>{h}</th>)}</tr></thead>
            <tbody>{rows.map((p) => (
              <tr key={p.type} className="mono border-t border-[var(--line)]">
                <td className="py-1 font-sans text-[var(--fg)]">{p.label}</td><td className="font-sans text-[var(--fg-dim)]">{p.family}</td>
                <td className="text-right">{num(p.touches, 0)}</td><td className="text-right">{p.reactionRate == null ? "–" : `${num(p.reactionRate, 1)} %`}</td><td className="text-right">{num(p.avgStrength, 2)}</td>
                <td className="text-right">{p.breakRate == null ? "–" : `${num(p.breakRate, 1)} %`}</td>
                <td className="text-right">{num(p.firstTouches, 0)}</td><td className="text-right">{p.firstReactionRate == null ? "–" : `${num(p.firstReactionRate, 1)} %`}</td>
                <td className="text-right">{num(p.repeatTouches, 0)}</td><td className="text-right">{p.repeatReactionRate == null ? "–" : `${num(p.repeatReactionRate, 1)} %`}</td>
                <td className="text-right">{num(p.trades, 0)}</td><td className={cn("text-right", tone(p.tradeNet))}>{money(p.tradeNet, 0)}</td><td className={cn("text-right", tone(p.tradeExpectancy))}>{money(p.tradeExpectancy)}</td><td className="text-right">{num(p.tradeWinRate, 1)}</td>
              </tr>))}</tbody>
          </table>
        </div>
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Reaktion = binnen 5 Kerzen ein Schluss ≥ max(1 Pkt, ATRz) jenseits der Zone auf der Ausgangsseite, bevor ein Schluss jenseits der Gegenkante folgt. Dynamische Levels (VWAP, AVWAP, Developing-Profil) haben keine dauerhafte Berührungsstatistik.</p>
      </Card>
      <Card title="Nicht verfügbar (mit Grund)" testid="sp-unavailable">
        <SmallTable head={["Art", "Grund"]} rows={run.unavailable.map((u) => [u.type, <span className="font-sans text-[var(--fg-dim)]">{u.reason}</span>])} />
      </Card>
    </>
  );
}

// =============================================================================================
// Robustheit
// =============================================================================================
function Robust({ run, state, onState, onCell }: { run: SpRun; state: SpState; onState: (p: Partial<SpState>) => void; onCell: (c: SpCell) => void }) {
  const mt = run.multipleTesting;
  const keys = Object.keys(run.monteCarlo);
  const cur = cellOf(run, state.strategy, ["basis", "voll", "komplett"].includes(state.variant) ? state.variant : "basis", state.exit);
  const mc = cur ? run.monteCarlo[cur.key] : undefined;
  const [mk, setMk] = useState("dayblock");
  const mm = mc?.methods.find((x) => x.key === mk) ?? mc?.methods[0];
  const [trades, setTrades] = useState<NyPocTrade[] | null>(null);
  useEffect(() => {
    if (!cur) return;
    const ac = new AbortController(); setTrades(null);
    smartPoiApi.trades(run.runId, cur.strategy, cur.variant, cur.exit, ac.signal).then(setTrades).catch(() => setTrades([]));
    return () => ac.abort();
  }, [run.runId, cur?.key]); // eslint-disable-line react-hooks/exhaustive-deps
  const obs = useMemo(() => {
    const o = [0]; let c = 0;
    if (mm?.key === "dayblock") {
      const by = new Map<string, number>(); for (const t of trades ?? []) by.set(t.day, (by.get(t.day) ?? 0) + t.net);
      const days = Array.from(new Set([...(run.v1?.daily ?? []).map((d) => d.day), ...(trades ?? []).map((t) => t.day)])).sort();
      for (const d of days) { c += by.get(d) ?? 0; o.push(c); } return o;
    }
    for (const t of [...(trades ?? [])].sort((x, y) => x.exitUtc.localeCompare(y.exitUtc))) { c += t.net; o.push(c); } return o;
  }, [trades, mm?.key, run.v1]);
  const bins = (h: { from: number; to: number; count: number }[]) => ({ bins: h.map((b) => b.count), min: h[0]?.from ?? 0, max: h[h.length - 1]?.to ?? 1 });
  return (
    <>
      <Card title="Mehrfachtest über alle Varianten" testid="sp-mt" className={mt.holm <= 0.05 ? "border-[var(--key)]" : "border-[var(--red)]"}>
        <div className="mb-2 grid grid-cols-2 gap-2 md:grid-cols-6">
          <Tile label="geprüfte Zellen (≥ 30 Trades)" value={`${mt.cells}/${run.cells.length}`} />
          <Tile label="Kandidat" value={<span className="text-[15px]">{mt.candidate}</span>} sub={`${mt.candidateN} Trades · Ø ${money(mt.candidateMean)}`} />
          <Tile label="t · Roh-p" value={<span className="text-[15px]">{num(mt.candidateT, 2)} · {num(mt.rawP, 3)}</span>} />
          <Tile label="Holm · BH-q" value={<span className="text-[15px]">{num(mt.holm, 2)} · {num(mt.bhQ, 2)}</span>} cls={mt.holm <= 0.05 ? "text-[var(--key)]" : "text-[var(--red)]"} />
          <Tile label="Reality Check p" value={num(mt.realityCheckP, 3)} cls={mt.realityCheckP <= 0.05 ? "text-[var(--key)]" : "text-[var(--red)]"} />
          <Tile label="p < 0,05 erwartet / gefunden" value={<span className="text-[15px]">{num(mt.expectedP05, 1)} / {mt.cellsP05}</span>} />
        </div>
        <SmallTable head={["Top-Zellen nach t", "Trades", "Ø je Trade", "t", "p"]} rows={mt.top.slice(0, 10).map((x) => [
          <button className="hover:underline" onClick={() => { const c = run.cells.find((y) => y.key === x.key); if (c) onCell(c); }}>{x.key}</button>, x.n, money(x.mean), num(x.t, 2), num(x.p, 4)])} />
        <ul className="mt-1 list-disc pl-4 text-[11px] text-[var(--fg-dim)]">{mt.notes.map((n) => <li key={n}>{n}</li>)}</ul>
      </Card>
      <Card title={`Monte Carlo (10 000 Ziehungen) · ${cur ? `${strategyLabel(run, cur.strategy)} · ${short(cur.variant)} · ${cur.exit}` : ""}`} testid="sp-mc"
        right={<><Seg value={state.strategy} onChange={(x) => onState({ strategy: x })} opts={run.strategies.map((s) => ({ key: s.id, label: s.id }))} label="Strategie" />
          <Seg value={["basis", "voll", "komplett"].includes(state.variant) ? state.variant : "basis"} onChange={(x) => onState({ variant: x })} opts={[{ key: "basis", label: "Basis" }, { key: "voll", label: "Voll" }, { key: "komplett", label: "Komplett" }]} label="Stufe" />
          <Seg value={state.exit} onChange={(x) => onState({ exit: x })} opts={SP_EXITS.map((x) => ({ key: x, label: x }))} label="Ausstieg" />
          {mc && <Seg value={mk} onChange={setMk} opts={mc.methods.map((x) => ({ key: x.key, label: x.label.split(" (")[0] }))} label="Verfahren" />}</>}>
        {mm && mc ? (
          <>
            <div className="mb-2 grid grid-cols-2 gap-2 sm:grid-cols-4">
              <Tile label="Verlustwahrscheinlichkeit" value={`${num(mm.lossProbability, 1)} %`} cls={mm.lossProbability > 5 ? "text-[var(--red)]" : "text-[var(--key)]"} />
              <Tile label="Netto P5 · Median · P95" value={<span className="text-[15px]">{money(mm.finalNet.p5, 0)} · {money(mm.finalNet.p50, 0)} · {money(mm.finalNet.p95, 0)}</span>} />
              <Tile label="MaxDD Median · P95" value={<span className="text-[15px]">{money(-mm.maxDrawdown.p50, 0)} · {money(-mm.maxDrawdown.p95, 0)}</span>} cls="text-[var(--red)]" />
              <Tile label="Läufe · Seed" value={<span className="text-[15px]">{num(mc.iterations, 0)} · {mc.seed}</span>} />
            </div>
            <div className="grid gap-3 lg:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)]">
              <McFan m={mm} observed={obs} height={280} />
              <Histogram {...bins(mm.netHistogram)} p5={mm.finalNet.p5} median={mm.finalNet.p50} p95={mm.finalNet.p95} reference={mc.observedNet} referenceLabel="beobachtet" ariaLabel="Histogramm Endergebnis" />
            </div>
          </>
        ) : <p className="text-[12px] text-[var(--fg-dim)]">Monte Carlo liegt für Basis, Voll und Komplett je Strategie und Ausstieg vor ({keys.length} Zellen).</p>}
      </Card>
      <Card title="Zeitliche Stabilität · Quartale (gemeinsames Konto, Basis / Voll / Komplett)" testid="sp-quarters">
        <SmallTable head={["Strategie · Stufe", ...(cellOf(run, "A", "basis", state.exit)?.quarters.map((q) => q.key) ?? [])]}
          rows={run.strategies.flatMap((s) => ["basis", "voll", "komplett"].map((v) => { const c = cellOf(run, s.id, v, state.exit); return [`${s.id} · ${short(v)}`, ...(cellOf(run, "A", "basis", state.exit)?.quarters ?? []).map((q) => { const r = c?.quarters.find((x) => x.key === q.key); return <span className={tone(r?.net)}>{r ? money(r.net, 0) : "–"}</span>; })]; }))} />
      </Card>
    </>
  );
}

// =============================================================================================
// Journal (gehandelt + abgelehnt + verworfen + nicht auswertbar)
// =============================================================================================
const DECISION_TONE: Record<SpDecision, string> = { gehandelt: "text-[var(--key)]", abgelehnt: "text-[var(--gold)]", verworfen: "text-[var(--fg-dim)]", "nicht auswertbar": "text-[var(--fg-faint)]" };
function JournalTab({ run, state, onState, onTrade, onCandidate }: {
  run: SpRun; state: SpState; onState: (p: Partial<SpState>) => void; onTrade: (s: string, v: string, x: string, rid: number) => void; onCandidate: (s: string, v: string, x: string, key: string) => void;
}) {
  const [j, setJ] = useState<SpJournal | null>(null);
  const [page, setPage] = useState(0);
  const [err, setErr] = useState<string | null>(null);
  const size = 100;
  useEffect(() => { setPage(0); }, [state.strategy, state.variant, state.exit, state.kind]);
  useEffect(() => {
    const ac = new AbortController(); setJ(null); setErr(null);
    smartPoiApi.journal(run.runId, state.strategy, state.variant, state.exit, { kind: state.kind, offset: page * size, limit: size }, ac.signal)
      .then(setJ).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [run.runId, state.strategy, state.variant, state.exit, state.kind, page]);
  const open = (r: SpJournal["rows"][number]) => r.decision === "gehandelt" ? onTrade(state.strategy, state.variant, state.exit, r.id) : onCandidate(state.strategy, state.variant, state.exit, r.key);
  return (
    <>
      <CellPicker run={run} state={state} onState={onState} />
      <Card title="Journal: jedes Basissignal mit Entscheidung" testid="sp-journal"
        right={<Seg value={state.kind} onChange={(k) => onState({ kind: k })} opts={SP_KINDS.map((k) => ({ ...k, label: k.key === "all" ? "Alle" : `${k.label}${j?.counts ? ` ${num(j.counts[(({ traded: "gehandelt", rejected: "abgelehnt", skipped: "verworfen", na: "nicht auswertbar" } as Record<string, SpDecision>)[k.key])] ?? 0, 0)}` : ""}` }))} label="Entscheidung" />}>
        {err && <p className="text-[12px] text-[var(--red)]">{err}</p>}
        {!j ? <div className="h-[320px] animate-pulse rounded bg-[var(--bg-2)]" /> : (
          <>
            <div className="max-h-[560px] overflow-auto">
              <table className="w-full min-w-[1000px] text-[12px]">
                <thead className="sticky top-0 bg-[var(--panel)]"><tr className="text-[var(--fg-dim)]">{["Zeit (UTC)", "Session", "Seite", "Zone", "Score", "Entscheidung", "Grund", "Netto", "Was wäre passiert", ""].map((h, i) => <th key={i} className={cn("py-1 font-normal", i === 4 || i === 7 || i === 8 ? "text-right" : "text-left", i === 4 ? "pr-3" : "")}>{h}</th>)}</tr></thead>
                <tbody>{j.rows.map((r) => (
                  <tr key={r.key} className="border-t border-[var(--line)] hover:bg-[var(--panel-3)]">
                    <td className="mono py-1">{deDay(r.day)} {r.decidedAt.slice(11, 16)}</td><td>{sess(r.session)}</td>
                    <td className={r.side === "Long" ? "text-[var(--key)]" : "text-[var(--red)]"}>{r.side}</td>
                    <td className="max-w-[260px] truncate text-[var(--fg-dim)]" title={r.types.join(", ")}>{r.zoneId} · {r.types.slice(0, 3).join(", ")}{r.types.length > 3 ? " …" : ""}</td>
                    <td className="mono pr-3 text-right">{r.score}</td>
                    <td className={DECISION_TONE[r.decision]}>{r.decision}</td><td className="text-[var(--fg-dim)]">{r.reason}</td>
                    <td className={cn("mono text-right", tone(r.net))}>{r.net == null ? "" : money(r.net)}</td>
                    <td className={cn("mono text-right", tone(r.whatIf?.traded ? r.whatIf.net : null))}>{r.whatIf ? (r.whatIf.traded ? money(r.whatIf.net) : <span className="font-sans text-[var(--fg-faint)]">{r.whatIf.reason}</span>) : ""}</td>
                    <td className="text-right"><button onClick={() => open(r)} className="text-[var(--cyan)] hover:underline" data-testid="sp-journal-replay">Replay</button></td>
                  </tr>))}</tbody>
              </table>
            </div>
            <div className="mt-2 flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">
              <button disabled={page === 0} onClick={() => setPage(page - 1)} className="h-7 rounded border border-[var(--line-2)] px-2 disabled:opacity-40">◀</button>
              <span>{num(j.offset + 1, 0)}–{num(Math.min(j.total, j.offset + size), 0)} von {num(j.total, 0)}</span>
              <button disabled={j.offset + size >= j.total} onClick={() => setPage(page + 1)} className="h-7 rounded border border-[var(--line-2)] px-2 disabled:opacity-40">▶</button>
              <span className="ml-2">„Was wäre passiert“ = unabhängige Einzelsimulation desselben Signals mit diesem Ausstieg (ohne Positionssperre).</span>
            </div>
          </>
        )}
      </Card>
    </>
  );
}
