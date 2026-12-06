// Ergebnis „Momentum am Preislevel“ (docs/POI_MOMENTUM_RULES.md): Kurzantwort, Matrix Variante × Exit, Aufschlüsselung nach Session, Setup A/B,
// POI-Typ und Exit, Abdeckung je Typ, Momentum- und Exit-Vergleich (mit Trade-Links), realistischer Lauf, Größen-Szenario, Tick-Studie, Journal.
// Nur gespeicherte Simulationsergebnisse – keine Orders. Jan–Nov ist bekannte Forschungshistorie, kein Holdout.
import { useEffect, useMemo, useRef, useState } from "react";
import { Link } from "react-router";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { equitySeries, tradeFigures } from "@/lib/runView";
import {
  POI_MODE_LABEL, POI_PLAN_LABEL, POI_SESSION_LABEL, poiApi, poiCell,
  type PoiCell, type PoiJournal, type PoiMode, type PoiPlan, type PoiRunView, type PoiSession,
} from "@/lib/poiApi";
import { EquityPanel, KpiPanel } from "./RunResults";

export interface PoiReportState { variant: string; plan: PoiPlan; mode: PoiMode; session: PoiSession; setup: string; poi: string; rid: number | null; ids: number[] | null; idsLabel: string | null; }

const SESSIONS: PoiSession[] = ["Beide", "London", "NewYork"];
const PLANS: PoiPlan[] = ["fix2r", "trailing"];
const MODES: PoiMode[] = ["paarweise", "realistisch"];
const tone = (v: number | null | undefined) => (v == null ? "" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "");
const dt = (iso: string) => iso.slice(0, 16).replace("T", " ");
const pf = (v: number | null | undefined) => (v == null ? "–" : num(v, 2));
const sgn = (v: number) => `${v > 0 ? "+" : ""}${money(v)}`;
const btn = (on: boolean) => cn("h-8 rounded-md px-3 text-[13px]", on ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg)]");

export function PoiMomentumReport({ runId, state, onState, onReplay, onBack, onOpenRun }: {
  runId: string; state: PoiReportState; onState: (s: Partial<PoiReportState>) => void; onReplay: (rid: number, plan: PoiPlan) => void; onBack: () => void; onOpenRun: (id: string) => void;
}) {
  const [run, setRun] = useState<PoiRunView | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    poiApi.run(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId]);
  const [journal, setJournal] = useState<PoiJournal | null>(null);
  const jMode = state.ids ? "paarweise" : state.mode;
  useEffect(() => {
    const ac = new AbortController();
    setJournal(null);
    poiApi.journal(runId, { variant: state.variant, plan: state.plan, mode: jMode, session: state.session, setup: state.setup, poi: state.poi, ids: state.ids ?? undefined }, ac.signal)
      .then(setJournal).catch(() => setJournal(null));
    return () => ac.abort();
  }, [runId, state.variant, state.plan, jMode, state.session, state.setup, state.poi, state.ids?.join(",")]); // eslint-disable-line react-hooks/exhaustive-deps
  const closed = useMemo(() => (state.ids ? [] : journal?.trades ?? []).map((t) => ({ t: Date.parse(t.exitUtc), net: t.net })), [journal, state.ids]);
  const series = useMemo(() => equitySeries(closed), [closed]);
  const figs = useMemo(() => tradeFigures(closed), [closed]);

  if (err) return <div className="space-y-2"><Back onBack={onBack} /><p className="text-[13px] text-[var(--red)]">{err}</p></div>;
  if (!run) return <div className="space-y-2"><Back onBack={onBack} /><p className="text-[13px] text-[var(--fg-dim)]">Lade POI-Lauf …</p></div>;

  const vLabel = (id: string) => run.variants.find((v) => v.id === id)?.label ?? id;
  const tLabel = (k: string) => (k === "alle" ? "alle POIs" : run.types.find((t) => t.key === k)?.label ?? k);
  const sel = { variant: state.variant, plan: state.plan, mode: state.mode, session: state.session, setup: state.setup, poi: state.poi };
  const cur = poiCell(run.cells, sel);
  const sessDays = state.session === "London" ? run.london : state.session === "NewYork" ? run.newYork : run.sessions;

  // ---- Kurzantwort aus den gespeicherten Zellen (paarweise, 1 Tick, Profilkosten) ----
  const poiRows = run.types.filter((t) => !t.blocked).map((t) => poiCell(run.cells, { variant: "preis", plan: "fix2r", mode: "paarweise", session: "Beide", setup: "alle", poi: t.key }))
    .filter((c): c is PoiCell => !!c && c.figures.trades >= 30).sort((a, b) => (b.figures.avgNet ?? 0) - (a.figures.avgNet ?? 0));
  const positive = poiRows.filter((c) => c.figures.net > 0 && (c.netPlus1Tick ?? -1) > 0);
  const fc = (v: string) => run.filterComparisons.find((x) => x.variant === v && x.plan === "fix2r" && x.session === "Beide");
  const ex = (v: string, s: PoiSession = "Beide") => run.exitComparisons.find((x) => x.variant === v && x.session === s);
  const exP = ex("preis");
  const realP = [poiCell(run.cells, { variant: "preis", plan: "fix2r", mode: "realistisch", session: "Beide", setup: "alle", poi: "alle" }),
    poiCell(run.cells, { variant: "preis", plan: "trailing", mode: "realistisch", session: "Beide", setup: "alle", poi: "alle" })];

  const openIds = (ids: number[], label: string, plan: PoiPlan) => onState({ ids, idsLabel: label, plan, rid: null });

  return (
    <div className="space-y-3" data-testid="poi-report">
      <Back onBack={onBack} />
      <header className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-head">
        <h2 className="text-[17px] font-semibold text-[var(--fg)]">Momentum am Preislevel <span className="text-[13px] font-normal text-[var(--fg-dim)]">· {run.runId}</span></h2>
        <p className="mt-1 rounded-md border border-[var(--gold)] px-2 py-1 text-[12px] text-[var(--fg)]" data-testid="poi-history-note">
          02.01.–24.11.2026 ist bekannte Forschungshistorie – <b>kein frischer Holdout</b>. Viele Zellen (Session × Setup × POI × Variante × Exit) werden gleichzeitig gezeigt;
          einzelne positive Zellen können Zufall sein (Mehrfachvergleich).</p>
        <div className="mt-2 flex flex-wrap items-center gap-x-4 gap-y-2 text-[13px]">
          <label className="flex items-center gap-2"><span className="text-[var(--fg-dim)]">Variante</span>
            <select value={state.variant} onChange={(e) => onState({ variant: e.target.value, ids: null, rid: null })} data-testid="poi-variant"
              className="h-8 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[13px] text-[var(--fg)]">
              {run.variants.map((v) => <option key={v.id} value={v.id}>{v.label}</option>)}
            </select></label>
          <div className="flex items-center gap-1" role="group" aria-label="Exit" data-testid="poi-plan">
            {PLANS.map((p) => <button key={p} onClick={() => onState({ plan: p, rid: null })} aria-pressed={state.plan === p} className={btn(state.plan === p)}>{POI_PLAN_LABEL[p]}</button>)}
          </div>
          <div className="flex items-center gap-1" role="group" aria-label="Modus" data-testid="poi-mode">
            {MODES.map((m) => <button key={m} onClick={() => onState({ mode: m, ids: null, rid: null })} aria-pressed={state.mode === m} className={btn(state.mode === m)}>{POI_MODE_LABEL[m]}</button>)}
          </div>
        </div>
        <div className="mt-2 flex flex-wrap items-center gap-x-4 gap-y-2 text-[13px]">
          <div className="flex items-center gap-1" role="group" aria-label="Session" data-testid="poi-session">
            {SESSIONS.map((s) => <button key={s} onClick={() => onState({ session: s, rid: null })} aria-pressed={state.session === s} className={btn(state.session === s)}>{POI_SESSION_LABEL[s]}</button>)}
          </div>
          <div className="flex items-center gap-1" role="group" aria-label="Setup" data-testid="poi-setup">
            {["alle", "A", "B"].map((s) => <button key={s} onClick={() => onState({ setup: s, rid: null })} aria-pressed={state.setup === s} className={btn(state.setup === s)}>
              {s === "alle" ? "A + B" : s === "A" ? "A Rücksetzer" : "B Durchbruch"}</button>)}
          </div>
          <label className="flex items-center gap-2"><span className="text-[var(--fg-dim)]">POI-Typ</span>
            <select value={state.poi} onChange={(e) => onState({ poi: e.target.value, rid: null })} data-testid="poi-type"
              className="h-8 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[13px] text-[var(--fg)]">
              <option value="alle">alle POIs</option>
              {run.types.map((t) => <option key={t.key} value={t.key} disabled={t.blocked}>{t.label}{t.blocked ? " (gesperrt)" : ""}</option>)}
            </select></label>
          <span><span className="text-[var(--fg-dim)]">Daten </span>1m-Kerzen + 1m-Footprint · {sessDays} Session-Tage</span>
          <span><span className="text-[var(--fg-dim)]">Kosten </span>{money(run.feePerSide)} USD je Seite · {num(run.baseSlippage, 0)} Tick Slippage · 1 MNQ</span>
        </div>
      </header>

      {/* Kurzantwort */}
      <section className="rounded-lg border border-[var(--cyan)] bg-[var(--panel)] p-3 text-[13px]" data-testid="poi-answers">
        <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Kurzantwort (paarweise, POI + Preisreaktion als Basis, London + New York)</h3>
        <ol className="list-decimal space-y-1 pl-5 text-[var(--fg)]">
          <li>Positiver Erwartungswert nach Kosten (≥ 30 Trades, auch mit +1 Tick):{" "}
            {positive.length === 0 ? "kein POI-Typ." : positive.map((c, i) => (
              <span key={c.poi}>{i > 0 && " · "}<button className="underline" onClick={() => onState({ variant: "preis", plan: "fix2r", mode: "paarweise", poi: c.poi, setup: "alle", session: "Beide", ids: null })}>
                {tLabel(c.poi)}</button> {c.figures.trades} Trades, <span className={tone(c.figures.avgNet)}>{money(c.figures.avgNet ?? 0)}</span>/Trade, PF {pf(c.figures.profitFactor)}</span>))}
            {" "}– auf {run.sessions} bekannten Sessions, nicht frisch geprüft.</li>
          <li>Momentum (Kerze + Delta) gegenüber derselben Preisreaktion: {fc("momentum") ? <>Netto/Trade {money(fc("momentum")!.baseAvg ?? 0)} → {money(fc("momentum")!.variantAvg ?? 0)} ({fc("momentum")!.baseTrades} → {fc("momentum")!.variantTrades} Trades)</> : "–"}.
            {" "}Mit Volumen-Bedingung: {fc("momentum-vol") ? <>{money(fc("momentum-vol")!.baseAvg ?? 0)} → <span className={tone(fc("momentum-vol")!.variantAvg)}>{money(fc("momentum-vol")!.variantAvg ?? 0)}</span> ({fc("momentum-vol")!.variantTrades} Trades, Netto {money(fc("momentum-vol")!.variantNet)})</> : "–"}.</li>
          <li>Trailing gegenüber festem 2R-Ziel (gleiche Einstiege): {exP ? <>Netto {money(exP.netFixed)} → <span className={tone(exP.netTrail - exP.netFixed)}>{money(exP.netTrail)}</span>, Max-DD {money(exP.ddFixed)} → {money(exP.ddTrail)};
            {" "}{exP.winToLoss} Gewinner wurden zu Verlusten, {exP.trailBeyond2R} Trades liefen über 2R hinaus.</> : "–"}
            {realP[0] && realP[1] && <> Realistisch (max. 1 Position): {money(realP[0].figures.net)} → {money(realP[1].figures.net)}, DD {money(realP[0].figures.maxDrawdown)} → {money(realP[1].figures.maxDrawdown)}.</>}</li>
        </ol>
      </section>

      {/* Matrix Variante × Exit */}
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-matrix">
        <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Varianten × Exit · {POI_MODE_LABEL[state.mode]} · {POI_SESSION_LABEL[state.session]} · Setup {state.setup === "alle" ? "A + B" : state.setup} · {tLabel(state.poi)}</h3>
        <FigTable cells={run.variants.flatMap((v) => PLANS.map((p) => poiCell(run.cells, { ...sel, variant: v.id, plan: p })))}
          label={(c) => <>{vLabel(c.variant)} <span className="text-[var(--fg-dim)]">· {c.plan === "fix2r" ? "2R" : "Trailing"}</span></>}
          active={(c) => c.variant === state.variant && c.plan === state.plan} onPick={(c) => onState({ variant: c.variant, plan: c.plan, ids: null, rid: null })} testid="poi-matrix-t" />
        <p className="mt-1 text-[12px] text-[var(--fg-dim)]">Alle Varianten auf denselben {sessDays} Session-Tagen und denselben bestätigten Reaktionen; Varianten filtern nur. „blockiert“ = im realistischen Lauf
          wegen offener Position übersprungen. Supertrend: kein geprüfter Nachbau vorhanden → nicht verfügbar, nicht als Filter verwendet.</p>
      </section>

      {/* Aufschlüsselung Session / Setup */}
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-split">
        <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Nach Session und Setup · {vLabel(state.variant)} · {POI_PLAN_LABEL[state.plan]} · {tLabel(state.poi)}</h3>
        <FigTable cells={SESSIONS.flatMap((s) => ["alle", "A", "B"].map((st) => poiCell(run.cells, { ...sel, session: s, setup: st })))}
          label={(c) => <>{POI_SESSION_LABEL[c.session]} <span className="text-[var(--fg-dim)]">· {c.setup === "alle" ? "A + B" : c.setup === "A" ? "A Rücksetzer" : "B Durchbruch"}</span></>}
          active={(c) => c.session === state.session && c.setup === state.setup} onPick={(c) => onState({ session: c.session, setup: c.setup, ids: null, rid: null })} testid="poi-split-t" />
      </section>

      {/* POI-Typ */}
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-types">
        <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Nach POI-Typ · {vLabel(state.variant)} · {POI_PLAN_LABEL[state.plan]} · {POI_SESSION_LABEL[state.session]} · Setup {state.setup === "alle" ? "A + B" : state.setup}</h3>
        <FigTable cells={["alle", ...run.types.filter((t) => !t.blocked).map((t) => t.key)].map((k) => poiCell(run.cells, { ...sel, poi: k }))}
          label={(c) => <>{tLabel(c.poi)}</>} active={(c) => c.poi === state.poi} onPick={(c) => onState({ poi: c.poi, ids: null, rid: null })} testid="poi-types-t" />
        <p className="mt-1 text-[12px] text-[var(--fg-dim)]">Eine Reaktion an mehreren überlappenden POIs zählt bei jedem ihrer Typen (alle Treffer gespeichert), eröffnet aber nur einen Trade – die Typzeilen summieren sich deshalb nicht zu „alle POIs“.
          Gesperrte Typen: {run.coverage.filter((c) => c.blockedReason).map((c) => c.label).join(", ") || "keine"}.</p>
      </section>

      {/* Abdeckung */}
      <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-coverage">
        <summary className="cursor-pointer text-[14px] font-semibold text-[var(--fg)]">Abdeckung je POI-Typ (auswertbare Sessions, Berührungen, Reaktionen)</summary>
        <div className="mt-2 overflow-x-auto">
          <table className="w-full text-[13px]">
            <thead><tr className="text-left text-[12px] text-[var(--fg-dim)]">
              {["Typ", "Gruppe", "London", "New York", "berührt", "Reaktionen", "bestätigt", "Grund / Beispiel fehlend"].map((h) => <th key={h} className="py-1 font-normal">{h}</th>)}
            </tr></thead>
            <tbody>{run.coverage.map((c) => (
              <tr key={c.type} className="border-t border-[var(--line)]">
                <td className="py-1 text-[var(--fg)]">{c.label}</td><td className="text-[var(--fg-dim)]">{c.group}</td>
                <td className="mono">{c.london}/{c.totalLondon}</td><td className="mono">{c.newYork}/{c.totalNewYork}</td>
                <td className="mono">{c.touched}</td><td className="mono">{c.reactions}</td><td className="mono">{c.confirmed}</td>
                <td className={cn("text-[12px]", c.blockedReason ? "text-[var(--gold)]" : "text-[var(--fg-dim)]")}>{c.blockedReason ?? c.missingExample ?? ""}</td>
              </tr>
            ))}</tbody>
          </table>
        </div>
      </details>

      {/* Momentum-Vergleich */}
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-momentum">
        <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Hilft Momentum gegenüber derselben Preisreaktion? · {POI_PLAN_LABEL[state.plan]} · {POI_SESSION_LABEL[state.session]} · paarweise</h3>
        <div className="overflow-x-auto">
          <table className="w-full text-[13px]">
            <thead><tr className="text-left text-[12px] text-[var(--fg-dim)]">
              {["Variante", "Netto ggü. Basis", "je Trade (Basis → Variante)", "zugelassen", "vermiedene Verluste", "verpasste Gewinne", "Daten fehlen"].map((h) => <th key={h} className="py-1 font-normal">{h}</th>)}
            </tr></thead>
            <tbody>{run.filterComparisons.filter((x) => x.plan === state.plan && x.session === state.session).map((x) => (
              <tr key={x.variant} className="border-t border-[var(--line)]">
                <td className="py-1 text-[var(--fg)]">{vLabel(x.variant)}</td>
                <td className={cn("mono font-semibold", tone(x.netDiff))}>{sgn(x.netDiff)}</td>
                <td className="mono"><span className={tone(x.baseAvg)}>{money(x.baseAvg ?? 0)}</span> → <span className={tone(x.variantAvg)}>{money(x.variantAvg ?? 0)}</span></td>
                <td className="mono">{x.variantTrades} von {x.baseTrades}</td>
                <td className="mono">{x.avoidedLosses} <span className={tone(x.avoidedLossNet)}>({money(x.avoidedLossNet)})</span></td>
                <td className="mono">{x.missedWins} <span className={tone(x.missedWinNet)}>({money(x.missedWinNet)})</span></td>
                <td className="mono">{x.dataMissing}</td>
              </tr>
            ))}</tbody>
          </table>
        </div>
        <p className="mt-1 text-[12px] text-[var(--fg-dim)]">Netto ggü. Basis = vermiedene Verluste − verpasste Gewinne. Je-Trade-Wert ist entscheidend: ein Filter, der nur weniger handelt, „spart“ Netto, ohne die Qualität zu verbessern.</p>
      </section>

      {/* Exit-Vergleich */}
      <ExitSection run={run} variant={state.variant} session={state.session} vLabel={vLabel} onIds={openIds} />

      {/* Positionsgröße */}
      <SizingSection run={run} variant={state.variant} vLabel={vLabel} onOpenRun={onOpenRun} onJournal={(p) => onState({ mode: "realistisch", plan: p, ids: null })} />

      {/* Tick-Studie */}
      {run.tickStudy && <TickStudySection ts={run.tickStudy} />}

      {/* Journal */}
      <Journal title={state.ids ? `${state.idsLabel ?? "Auswahl"} · ${POI_PLAN_LABEL[state.plan]}` : `Journal · ${vLabel(state.variant)} · ${POI_PLAN_LABEL[state.plan]} · ${POI_MODE_LABEL[state.mode]} · ${POI_SESSION_LABEL[state.session]} · ${tLabel(state.poi)}`}
        journal={journal} selected={state.rid} onSelect={(rid) => onState({ rid })} onReplay={(rid) => onReplay(rid, state.plan)}
        onClear={state.ids ? () => onState({ ids: null, idsLabel: null }) : undefined} />
      {!state.ids && cur && (
        <>
          <KpiPanel row f={figs} extra={[
            { label: "Netto mit +1 Tick je Fill", value: cur.netPlus1Tick == null ? "–" : money(cur.netPlus1Tick) },
            { label: "berührte Level · bestätigte Setups", value: `${cur.touched} · ${cur.confirmed}` },
          ]} />
          <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3">
            <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Equity und Drawdown der Auswahl</h3>
            <EquityPanel series={series} height={320} />
          </section>
        </>
      )}

      <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[13px]" data-testid="poi-notes">
        <summary className="cursor-pointer text-[var(--fg)]">Datenbasis, Regeln und Grenzen</summary>
        <ul className="mt-2 list-disc space-y-1 pl-5 text-[var(--fg)]">
          <li>{run.dataNote}</li>{run.notes.map((n) => <li key={n}>{n}</li>)}
          <li>Reaktionen: {run.reactions} (bestätigt {run.confirmed}); A und B zugleich: {run.abConflicts}.</li>
          <li>Regeln vorab festgelegt: {run.rulesDoc}</li>
        </ul>
      </details>
    </div>
  );
}

function Back({ onBack }: { onBack: () => void }) {
  return <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="poi-back">← Alle Ergebnisse</button>;
}

function FigTable({ cells, label, active, onPick, testid }: {
  cells: (PoiCell | null)[]; label: (c: PoiCell) => React.ReactNode; active: (c: PoiCell) => boolean; onPick: (c: PoiCell) => void; testid: string;
}) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-[13px]" data-testid={testid}>
        <thead><tr className="text-left text-[12px] text-[var(--fg-dim)]">
          {["", "Sessions", "berührte Level", "bestätigte Setups", "Trades", "Netto nach Kosten", "je Trade", "PF", "Max. DD", "+1 Tick", "blockiert"].map((h, i) =>
            <th key={i} className={cn("py-1 font-normal", i > 0 && "text-right")}>{h}</th>)}
        </tr></thead>
        <tbody>{cells.map((c, i) => c && (
          <tr key={i} onClick={() => onPick(c)} className={cn("cursor-pointer border-t border-[var(--line)] hover:bg-[var(--panel-3)]", active(c) && "bg-[var(--panel-3)]")}>
            <td className="py-1 pr-2 text-[var(--fg)]">{label(c)}</td>
            <td className="mono text-right">{c.sessions}</td><td className="mono text-right">{c.touched}</td><td className="mono text-right">{c.confirmed}</td>
            <td className="mono text-right">{c.figures.trades}</td>
            <td className={cn("mono text-right font-semibold", tone(c.figures.net))}>{money(c.figures.net)}</td>
            <td className={cn("mono text-right", tone(c.figures.avgNet))}>{c.figures.avgNet == null ? "–" : money(c.figures.avgNet)}</td>
            <td className="mono text-right">{pf(c.figures.profitFactor)}</td><td className="mono text-right">{money(c.figures.maxDrawdown)}</td>
            <td className={cn("mono text-right", tone(c.netPlus1Tick))}>{c.netPlus1Tick == null ? "–" : money(c.netPlus1Tick)}</td>
            <td className="mono text-right text-[var(--fg-dim)]">{c.mode === "realistisch" ? c.blocked : "–"}</td>
          </tr>
        ))}</tbody>
      </table>
    </div>
  );
}

function ExitSection({ run, variant, session, vLabel, onIds }: {
  run: PoiRunView; variant: string; session: PoiSession; vLabel: (v: string) => string; onIds: (ids: number[], label: string, plan: PoiPlan) => void;
}) {
  const x = run.exitComparisons.find((e) => e.variant === variant && e.session === session);
  const real = PLANS.map((p) => poiCell(run.cells, { variant, plan: p, mode: "realistisch", session, setup: "alle", poi: "alle" }));
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-exit">
      <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Trailing gegen festes 2R-Ziel · {vLabel(variant)} · {POI_SESSION_LABEL[session]}</h3>
      {!x ? <p className="text-[13px] text-[var(--fg-dim)]">Kein Exit-Vergleich für diese Auswahl.</p> : (
        <div className="grid gap-3 lg:grid-cols-2">
          <table className="w-full text-[13px]">
            <thead><tr className="text-left text-[12px] text-[var(--fg-dim)]"><th className="py-1 font-normal">dieselben {x.pairs} Einstiege (paarweise)</th><th className="text-right font-normal">2R</th><th className="text-right font-normal">Trailing</th></tr></thead>
            <tbody>
              <Row l="Netto nach Kosten" a={money(x.netFixed)} b={money(x.netTrail)} tb={tone(x.netTrail - x.netFixed)} />
              <Row l="Max. Drawdown" a={money(x.ddFixed)} b={money(x.ddTrail)} tb={x.ddTrail < x.ddFixed ? "text-[var(--key)]" : "text-[var(--red)]"} />
              <Row l="Profit Factor" a={pf(x.pfFixed)} b={pf(x.pfTrail)} />
              <Row l="zurückgegebener offener Gewinn (MFE − Ergebnis, Summe)" a={money(x.givenBackFixed)} b={money(x.givenBackTrail)} />
              {real[0] && real[1] && <Row l="realistisch (max. 1 Position): Netto" a={`${money(real[0].figures.net)} (${real[0].figures.trades})`} b={`${money(real[1].figures.net)} (${real[1].figures.trades})`} tb={tone(real[1].figures.net - real[0].figures.net)} />}
              {real[0] && real[1] && <Row l="realistisch: Max. Drawdown" a={money(real[0].figures.maxDrawdown)} b={money(real[1].figures.maxDrawdown)} />}
            </tbody>
          </table>
          <ul className="space-y-1.5 text-[13px] text-[var(--fg)]">
            <li><b>{x.trailBeyond2R}</b> Trailing-Trades liefen über 2R hinaus: Netto {money(x.trailBeyond2RNet)}, davon <span className="text-[var(--key)]">{money(x.trailBeyond2RExtra)}</span> mehr als das 2R-Ziel gebracht hätte.</li>
            <li><b>{x.winToLoss}</b> ursprüngliche 2R-Gewinner wurden mit Trailing zu Verlusten (Unterschied {money(x.winToLossNetDiff)}).</li>
            <li>Trailing besser bei <b>{x.helped}</b> Trades (<span className="text-[var(--key)]">{sgn(x.helpedSum)}</span>), schlechter bei <b>{x.hurt}</b> (<span className="text-[var(--red)]">{sgn(x.hurtSum)}</span>).</li>
            <li className="flex flex-wrap gap-2">
              <button className="h-7 rounded-md border border-[var(--key)] px-2 text-[12px] text-[var(--key)]" data-testid="poi-helped" onClick={() => onIds(x.topHelped, `Trailing hat am meisten geholfen (${vLabel(variant)})`, "trailing")}>Größte Hilfe ({x.topHelped.length})</button>
              <button className="h-7 rounded-md border border-[var(--red)] px-2 text-[12px] text-[var(--red)]" data-testid="poi-hurt" onClick={() => onIds(x.topHurt, `Trailing hat am meisten geschadet (${vLabel(variant)})`, "trailing")}>Größter Schaden ({x.topHurt.length})</button>
            </li>
          </ul>
        </div>
      )}
      <p className="mt-1 text-[12px] text-[var(--fg-dim)]">Trailing: gleicher Einstieg und Initialstop, kein Ziel. Ab MFE ≥ 1R am Kerzenschluss zieht der Stop hinter das letzte bestätigte höhere Tief (tiefere Hoch) − 1 Tick;
        bestätigt nach zwei Kerzen, gilt ab der nächsten Kerze, nur enger.</p>
    </section>
  );
}

function Row({ l, a, b, tb }: { l: string; a: string; b: string; tb?: string }) {
  return <tr className="border-t border-[var(--line)]"><td className="py-1 text-[var(--fg)]">{l}</td><td className="mono text-right">{a}</td><td className={cn("mono text-right", tb)}>{b}</td></tr>;
}

function SizingSection({ run, variant, vLabel, onOpenRun, onJournal }: {
  run: PoiRunView; variant: string; vLabel: (v: string) => string; onOpenRun: (id: string) => void; onJournal: (p: PoiPlan) => void;
}) {
  const [budget, setBudget] = useState(String(run.sizing?.riskBudget ?? ""));
  const [maxC, setMaxC] = useState(String(run.sizing?.maxContracts ?? "5"));
  const [daily, setDaily] = useState(run.sizing?.dailyLossLimit == null ? "" : String(run.sizing.dailyLossLimit));
  const [busy, setBusy] = useState(false);
  const [msg, setMsg] = useState<string | null>(null);
  const start = () => {
    const b = Number(budget), m = Number(maxC), d = daily.trim() ? Number(daily) : null;
    if (!(b > 0) || !(m >= 1) || (d != null && !(d > 0))) { setMsg("Budget > 0, max. Kontrakte ≥ 1, Tageslimit leer oder > 0."); return; }
    setBusy(true); setMsg("Simulationslauf läuft (alle 448 Sessions, einige Minuten) …");
    poiApi.start({ riskBudget: b, maxContracts: Math.floor(m), dailyLoss: d }).then((r) => onOpenRun(r.runId)).catch((e) => setMsg(String(e?.message ?? e))).finally(() => setBusy(false));
  };
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-sizing">
      <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Positionsgröße (eigenes Szenario, realistisch, max. 1 Position)</h3>
      {run.sizing ? (
        <>
          <p className="text-[12px] text-[var(--gold)]">Budget {money(run.sizing.riskBudget)} USD je Trade · max. {run.sizing.maxContracts} MNQ · Tageslimit {run.sizing.dailyLossLimit == null ? "keins" : `${money(run.sizing.dailyLossLimit)} USD`} (London + New York gemeinsam)
            · Kostenpuffer {money(run.sizing.costBufferPerContract)} USD/MNQ. Quelle: {run.sizing.source}.</p>
          <div className="mt-1 overflow-x-auto">
            <table className="w-full text-[13px]">
              <thead><tr className="text-left text-[12px] text-[var(--fg-dim)]">
                {["Exit", "Trades", "Kontrakte (max.)", "Netto", "Max. DD", "geplantes Risiko (Summe)", "Verlust > geplant (Gap/Slippage)", "größter Verlust", "übersprungen"].map((h) => <th key={h} className="py-1 font-normal">{h}</th>)}
              </tr></thead>
              <tbody>{PLANS.map((p) => {
                const s = run.sized[`${variant}|${p}`];
                if (!s) return null;
                return (
                  <tr key={p} className="cursor-pointer border-t border-[var(--line)] hover:bg-[var(--panel-3)]" onClick={() => onJournal(p)}>
                    <td className="py-1 text-[var(--fg)]">{POI_PLAN_LABEL[p]}</td><td className="mono">{s.trades}</td><td className="mono">{s.contracts} ({s.maxQty})</td>
                    <td className={cn("mono font-semibold", tone(s.net))}>{money(s.net)}</td><td className="mono">{money(s.dd)}</td><td className="mono">{money(s.planned)}</td>
                    <td className="mono">{s.overPlan} × (+{money(s.overPlanSum)})</td><td className="mono text-[var(--red)]">{money(s.worstLoss)}</td>
                    <td className="text-[12px]">{Object.entries(s.skips ?? {}).map(([k, n]) => `${k}: ${n}`).join(" · ") || "–"}</td>
                  </tr>
                );
              })}</tbody>
            </table>
          </div>
          <p className="mt-1 text-[12px] text-[var(--fg-dim)]">{vLabel(variant)}. Geplant = |Signalkurs − Initialstop| × 2 USD + Kostenpuffer, je MNQ; Größe = abgerundet Budget / geplant, begrenzt auf max. Kontrakte; passt 1 MNQ nicht → Trade entfällt.</p>
        </>
      ) : <p className="text-[13px] text-[var(--fg)]">Dieser Lauf ist mit 1 MNQ gerechnet – im Profil steht kein Risikobudget, deshalb wurde keins angenommen.</p>}
      <div className="mt-2 flex flex-wrap items-end gap-2 text-[13px]">
        <label className="flex flex-col"><span className="text-[12px] text-[var(--fg-dim)]">Risikobudget je Trade (USD)</span>
          <input value={budget} onChange={(e) => setBudget(e.target.value)} inputMode="decimal" className="h-8 w-32 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2" data-testid="poi-budget" /></label>
        <label className="flex flex-col"><span className="text-[12px] text-[var(--fg-dim)]">max. Kontrakte</span>
          <input value={maxC} onChange={(e) => setMaxC(e.target.value)} inputMode="numeric" className="h-8 w-24 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2" data-testid="poi-maxc" /></label>
        <label className="flex flex-col"><span className="text-[12px] text-[var(--fg-dim)]">Tagesverlustlimit (USD, optional)</span>
          <input value={daily} onChange={(e) => setDaily(e.target.value)} inputMode="decimal" className="h-8 w-32 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2" data-testid="poi-daily" /></label>
        <button disabled={busy} onClick={start} className="h-8 rounded-md bg-grad-brand px-3 font-semibold text-[var(--bg)] disabled:opacity-40" data-testid="poi-sizing-run">Backtest mit diesem Budget rechnen</button>
        {msg && <span className="text-[12px] text-[var(--fg-dim)]">{msg}</span>}
      </div>
    </section>
  );
}

function TickStudySection({ ts }: { ts: NonNullable<PoiRunView["tickStudy"]> }) {
  const tz = "Europe/London";
  const hm = (iso: string | null) => (iso ? new Intl.DateTimeFormat("de-DE", { timeZone: tz, hour: "2-digit", minute: "2-digit", second: "2-digit" }).format(Date.parse(iso)) : "–");
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-ticks">
      <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Echte Ticks: 1m-Schluss gegen 4RxV-Trigger · {ts.sessionId.replace(":", " ")} · {ts.scale}</h3>
      <p className="text-[12px] text-[var(--fg-dim)]">{ts.note} Reaktionen {ts.reactions}, bestätigt {ts.confirmed}. Nur eine geeignete Session – kein statistisches Ergebnis.</p>
      <div className="mt-1 overflow-x-auto">
        <table className="w-full text-[13px]">
          <thead><tr className="text-left text-[12px] text-[var(--fg-dim)]">
            {["Signal (London)", "Seite · Setup", "POI", "Fill 1m", "Fill 4RxV", "4RxV-Kerze", "Netto 2R: 1m / 4RxV", "Netto Trailing: 1m / 4RxV"].map((h) => <th key={h} className="py-1 font-normal">{h}</th>)}
          </tr></thead>
          <tbody>{ts.pairs.map((p) => (
            <tr key={p.reactionId} className="border-t border-[var(--line)]">
              <td className="mono py-1">{hm(p.decidedAt)}</td><td>{p.direction} · {p.setup}</td><td>{p.poiTypes.join(", ")}</td>
              <td className="mono">{p.entry1m == null ? "–" : num(p.entry1m, 2)} <span className="text-[var(--fg-dim)]">{hm(p.entry1mUtc)}</span></td>
              <td className="mono">{p.entry4Rxv == null ? "–" : num(p.entry4Rxv, 2)} <span className="text-[var(--fg-dim)]">{hm(p.entry4RxvUtc)}</span></td>
              <td className="text-[12px] text-[var(--fg-dim)]">{p.rxBar ?? p.note}</td>
              <td className="mono"><span className={tone(p.netFixed1m)}>{p.netFixed1m == null ? "–" : money(p.netFixed1m)}</span> / <span className={tone(p.netFixed4Rxv)}>{p.netFixed4Rxv == null ? "–" : money(p.netFixed4Rxv)}</span></td>
              <td className="mono"><span className={tone(p.netTrail1m)}>{p.netTrail1m == null ? "–" : money(p.netTrail1m)}</span> / <span className={tone(p.netTrail4Rxv)}>{p.netTrail4Rxv == null ? "–" : money(p.netTrail4Rxv)}</span></td>
            </tr>
          ))}</tbody>
        </table>
      </div>
      {ts.unavailable.length > 0 && <p className="mt-1 text-[12px] text-[var(--gold)]">Nicht verfügbar an diesem Tag: {ts.unavailable.join(" · ")}</p>}
      <p className="mt-1 text-[12px]"><Link className="text-[var(--key)] underline" to={`/backtesting?view=replay&day=${ts.day}&sess=london&chart=range`} data-testid="poi-ticks-replay">
        Synchronisierte Ansicht 4RxV / 1m / 5m für {ts.day.split("-").reverse().join(".")} öffnen →</Link> <span className="text-[var(--fg-dim)]">(freies Tages-Replay; POI-Zonen und Stops sind dort nicht eingezeichnet)</span></p>
    </section>
  );
}

function Journal({ title, journal, selected, onSelect, onReplay, onClear }: {
  title: string; journal: PoiJournal | null; selected: number | null; onSelect: (rid: number) => void; onReplay: (rid: number) => void; onClear?: () => void;
}) {
  const [onlyLoss, setOnlyLoss] = useState(false);
  const rows = (journal?.trades ?? []).filter((t) => !onlyLoss || t.net < 0);
  const limit = 400;
  const selIdx = rows.findIndex((t) => t.reactionId === selected);
  const shown = selIdx >= limit ? rows.slice(Math.max(0, selIdx - 50), selIdx + 50) : rows.slice(0, limit);
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => { if (selected != null) ref.current?.querySelector(`[data-rid="${selected}"]`)?.scrollIntoView({ block: "center" }); }, [selected, journal]);
  const other = journal?.plan === "fix2r" ? "Trailing" : "2R";
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-journal">
      <div className="mb-2 flex flex-wrap items-center gap-3">
        <h3 className="text-[14px] font-semibold text-[var(--fg)]">{title}{journal ? ` · ${rows.length}` : ""}</h3>
        <label className="flex items-center gap-1 text-[12px] text-[var(--fg)]"><input type="checkbox" checked={onlyLoss} onChange={(e) => setOnlyLoss(e.target.checked)} /> nur Verluste</label>
        {onClear && <button onClick={onClear} className="text-[12px] text-[var(--key)]">× Auswahl aufheben</button>}
      </div>
      {journal == null ? <p className="text-[13px] text-[var(--fg-dim)]">Lade Journal …</p> : rows.length === 0 ? <p className="text-[13px] text-[var(--fg)]">Keine Trades in dieser Auswahl.</p> : (
        <div ref={ref} className="max-h-[420px] overflow-y-auto">
          <table className="w-full text-[13px]">
            <thead className="sticky top-0 bg-[var(--panel)]"><tr className="text-left text-[12px] text-[var(--fg-dim)]">
              {["Einstieg (UTC)", "Session", "Seite", "Setup", "POI", "MNQ", "Einstieg", "Initialstop", "Ausstieg", "Grund", "Stopänd.", "Netto", `Netto ${other}`, ""].map((h, i) => <th key={i} className="py-1 font-normal">{h}</th>)}
            </tr></thead>
            <tbody>{shown.map((t) => (
              <tr key={t.reactionId} data-rid={t.reactionId} onClick={() => onSelect(t.reactionId)}
                className={cn("cursor-pointer border-t border-[var(--line)] hover:bg-[var(--panel-3)]", t.reactionId === selected && "bg-[var(--panel-3)] outline outline-1 outline-[var(--cyan)]")}>
                <td className="mono py-1">{dt(t.entryUtc)}</td><td>{t.session === "NewYork" ? "New York" : t.session}</td><td>{t.side}</td><td>{t.setup}</td>
                <td className="text-[12px]">{t.poiTypes.join(", ")}</td><td className="mono">{t.qty}</td>
                <td className="mono">{num(t.entry, 2)}</td><td className="mono">{num(t.initialStop, 2)}</td><td className="mono">{num(t.exit, 2)}</td>
                <td>{t.exitReason}{t.ambiguous ? " · mehrdeutig" : ""}</td><td className="mono">{t.stopChanges || ""}</td>
                <td className={cn("mono", tone(t.net))}>{money(t.net)}</td><td className={cn("mono text-[12px]", tone(t.other))}>{t.other == null ? "–" : money(t.other)}</td>
                <td><button onClick={(e) => { e.stopPropagation(); onReplay(t.reactionId); }} data-testid={`poi-replay-${t.reactionId}`}
                  className="h-7 rounded-md border border-[var(--cyan)] px-2 text-[12px] text-[var(--cyan)]">Replay</button></td>
              </tr>
            ))}</tbody>
          </table>
          {rows.length > shown.length && <p className="mt-1 text-[12px] text-[var(--fg-dim)]">{shown.length} von {rows.length} Zeilen gezeigt – POI-Typ, Setup oder „nur Verluste“ grenzt ein.</p>}
        </div>
      )}
    </section>
  );
}
