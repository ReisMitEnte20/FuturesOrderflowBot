// Ergebnis „Fehlausbruch – Orderflow am 1m-Schluss“: Kopf (Strategie, Variante, Session, Datentyp, Zeitraum), eine Kennzahlenzeile,
// Equity mit Drawdown, Variantenvergleich gegen dieselbe Basis (Zahl → Journalzeilen → Replay), Robustheit. Nur gespeicherte Ergebnisse.
import { useEffect, useMemo, useRef, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { equitySeries, tradeFigures } from "@/lib/runView";
import { cellOf, ofvApi, OUTCOME_LABEL, SESSION_LABEL, type OfComparison, type OfGroup, type OfJournal, type OfRunView, type OfSession } from "@/lib/ofvApi";
import { EquityPanel, HBars, KpiPanel, MonteCarloContent, RobustnessPanel, useMonteCarlo, type PeriodStyle, type RobustTab } from "./RunResults";

const SESSIONS: OfSession[] = ["Beide", "London", "NewYork"];
const PERIODS: PeriodStyle[] = [
  { key: "dev", label: "Entwicklung Jan–Aug", color: "#22b8f0" },
  { key: "hold", label: "Schluss Sep–Nov (in V2 schon geöffnet)", color: "#f0c35a" },
];
const GROUP_LABEL: Record<OfGroup, string> = {
  avoided: "vermiedene Verluste (Basis-Trades, die der Filter verwirft)", missed: "verpasste Gewinne (Basis-Trades, die der Filter verwirft)",
  unknown: "unbekannt – Daten fehlen (Basis-Trades ohne auswertbaren Filter)", extra: "zusätzliche Trades (erst durch den Filter frei geworden)",
};
const tone = (v: number | null | undefined) => (v == null ? "" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "");
const dt = (iso: string) => iso.slice(0, 16).replace("T", " ");

export interface OfReportState { variant: string; session: OfSession; group: OfGroup | null; cid: number | null; }

export function OrderflowVariantReport({ runId, state, onState, onReplay, onBack }: {
  runId: string; state: OfReportState; onState: (s: Partial<OfReportState>) => void; onReplay: (variant: string, cid: number, tradeVariant: string | null) => void; onBack: () => void;
}) {
  const [run, setRun] = useState<OfRunView | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    ofvApi.run(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId]);
  const variant = run?.variants.find((v) => v.id === state.variant) ?? run?.variants[0];
  const slip = run?.baseSlippage ?? 1;
  const [journal, setJournal] = useState<OfJournal | null>(null);
  const [all, setAll] = useState<OfJournal | null>(null);
  useEffect(() => {
    if (!variant) return;
    const ac = new AbortController();
    ofvApi.journal(runId, variant.id, state.session, null, ac.signal).then(setAll).catch(() => setAll(null));
    return () => ac.abort();
  }, [runId, variant?.id, state.session]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!variant || !state.group) { setJournal(null); return; }
    const ac = new AbortController();
    ofvApi.journal(runId, variant.id, state.session, state.group, ac.signal).then(setJournal).catch(() => setJournal(null));
    return () => ac.abort();
  }, [runId, variant?.id, state.session, state.group]); // eslint-disable-line react-hooks/exhaustive-deps

  const closed = useMemo(() => (all?.trades ?? []).map((t) => ({ t: Date.parse(t.exitUtc), net: t.net, period: t.day <= "2026-08-31" ? "dev" : "hold" })), [all]);
  const series = useMemo(() => equitySeries(closed), [closed]);
  const figs = useMemo(() => tradeFigures(closed), [closed]);
  const mcScope = useMemo(() => (variant ? { kind: "ofv" as const, runId, config: variant.id, session: state.session } : null), [runId, variant?.id, state.session]); // eslint-disable-line react-hooks/exhaustive-deps
  const mc = useMonteCarlo(mcScope);

  if (err) return <div className="space-y-2"><Back onBack={onBack} /><p className="text-[13px] text-[var(--red)]">{err}</p></div>;
  if (!run || !variant) return <div className="space-y-2"><Back onBack={onBack} /><p className="text-[13px] text-[var(--fg-dim)]">Lade Variantenlauf …</p></div>;
  const level = variant.level;
  const sameLevel = run.variants.filter((v) => v.level === level);
  const base = sameLevel.find((v) => v.filter === "Preisregel allein");
  const cell = cellOf(variant, state.session, slip), stress = cellOf(variant, state.session, slip + 1);
  const comps = run.comparisons.filter((c) => c.session === state.session && sameLevel.some((v) => v.id === c.variantId));
  const sessDays = state.session === "London" ? run.london : state.session === "NewYork" ? run.newYork : run.sessions;
  const showTrades = state.group ? journal?.trades ?? null : all?.trades ?? null;

  const tabs: RobustTab[] = [
    { key: "mc", status: mc.res ? "result" : "compute", content: <MonteCarloContent mc={mc} trades={cell?.figures.trades ?? 0} scope={`${variant.label} · ${SESSION_LABEL[state.session]}`} refWhat="dieser Lauf" /> },
    { key: "wf", status: "missing", reason: "Für diese Variantenreihe ist kein Walk-forward vorab festgelegt; die Regel hat keine optimierten Parameter. Kein Ersatzwert." },
    { key: "holdout", status: "unavailable", reason: "Jan.–Nov. ist kein neuer unabhängiger Schlusszeitraum: Sep.–Nov. wurde in Strategiesuche V2 schon geöffnet. Die Equity zeigt beide Abschnitte getrennt." },
    {
      key: "cost", status: "result", content: (
        <table className="w-full max-w-[720px] text-[13px]" data-testid="ofv-cost">
          <thead><tr className="text-left text-[12px] text-[var(--fg-dim)]"><th className="py-1 font-normal">Slippage je Market-Fill</th><th className="font-normal">Trades</th><th className="font-normal">Netto nach Kosten</th><th className="font-normal">PF</th><th className="font-normal">Max. DD</th></tr></thead>
          <tbody>{[cell, stress].map((c) => c && (
            <tr key={c.slippageTicks} className="border-t border-[var(--line)]"><td className="py-1">{num(c.slippageTicks, 0)} Tick{c.slippageTicks === slip ? " (Profil)" : " (Stress)"}</td><td className="mono">{c.figures.trades}</td>
              <td className={cn("mono", tone(c.figures.net))}>{money(c.figures.net)}</td><td className="mono">{c.figures.profitFactor == null ? "nicht definiert" : num(c.figures.profitFactor, 2)}</td><td className="mono">{money(c.figures.maxDrawdown)}</td></tr>
          ))}</tbody>
        </table>
      ),
    },
  ];

  return (
    <div className="space-y-3" data-testid="ofv-report">
      <Back onBack={onBack} />
      {/* Kopf: Strategie, Variante, Session, Datentyp, Zeitraum */}
      <header className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="ofv-head">
        <h2 className="text-[17px] font-semibold text-[var(--fg)]">Fehlausbruch – Orderflow am 1m-Schluss</h2>
        <div className="mt-2 flex flex-wrap items-center gap-x-4 gap-y-2 text-[13px]">
          <label className="flex items-center gap-2"><span className="text-[var(--fg-dim)]">Variante</span>
            <select value={variant.id} onChange={(e) => onState({ variant: e.target.value, group: null, cid: null })} data-testid="ofv-variant"
              className="h-8 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[13px] text-[var(--fg)]">
              {run.variants.map((v) => <option key={v.id} value={v.id}>{v.label}</option>)}
            </select></label>
          <div className="flex items-center gap-1" role="group" aria-label="Session" data-testid="ofv-session">
            {SESSIONS.map((s) => (
              <button key={s} onClick={() => onState({ session: s, group: null, cid: null })} aria-pressed={state.session === s}
                className={cn("h-8 rounded-md px-3 text-[13px]", state.session === s ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg)]")}>{SESSION_LABEL[s]}</button>
            ))}
          </div>
          <span><span className="text-[var(--fg-dim)]">Daten </span>1m-Kerzen + Original-1m-Footprint · {sessDays} Session-Tage</span>
          <span><span className="text-[var(--fg-dim)]">Zeitraum </span>02.01.–24.11.2026</span>
          <span><span className="text-[var(--fg-dim)]">Kosten </span>{money(run.feePerSide)} USD je Seite · {num(slip, 0)} Tick Slippage · Ziel {num(run.rMultiple, 0)}R</span>
        </div>
      </header>

      {cell && <KpiPanel row f={figs} extra={[
        { label: `Netto mit ${num(slip + 1, 0)} Ticks Slippage`, value: stress ? money(stress.figures.net) : "–" },
        { label: "Mehrdeutige Kerzen (Stop vor Ziel gewertet)", value: String(cell.figures.ambiguous) },
      ]} />}
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3">
        <h3 className="mb-1 text-[14px] font-semibold text-[var(--fg)]">Equity und Drawdown · {variant.label} · {SESSION_LABEL[state.session]}</h3>
        <EquityPanel series={series} periods={PERIODS} height={400} />
      </section>

      {/* Variantenvergleich gegen dieselbe Basis */}
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 space-y-3" data-testid="ofv-compare">
        <h3 className="text-[15px] font-semibold text-[var(--fg)]">Was bringen Delta, HVN oder Heavy Absorption gegenüber derselben Basis? <span className="font-normal text-[var(--fg-dim)]">· {level} · {SESSION_LABEL[state.session]}</span></h3>
        <div className="overflow-x-auto">
          <table className="w-full text-[13px]">
            <thead><tr className="text-left text-[12px] text-[var(--fg-dim)]">
              <th className="py-1 font-normal">Variante</th><th className="font-normal">Trades</th><th className="font-normal">Netto nach Kosten</th><th className="font-normal">PF</th><th className="font-normal">Max. DD</th>
              <th className="font-normal">je Trade</th><th className="font-normal">Netto 2 Ticks</th><th className="font-normal">Kandidaten: bestätigt · verworfen · Daten fehlen · Position offen · ausgeführt</th>
            </tr></thead>
            <tbody>
              {sameLevel.map((v) => {
                const c = cellOf(v, state.session, slip), s2 = cellOf(v, state.session, slip + 1);
                if (!c) return null;
                const o = c.outcomes;
                return (
                  <tr key={v.id} onClick={() => onState({ variant: v.id, group: null, cid: null })} data-testid={`ofv-row-${v.id}`}
                    className={cn("cursor-pointer border-t border-[var(--line)] hover:bg-[var(--panel-3)]", v.id === variant.id && "bg-[var(--panel-3)]")}>
                    <td className="py-1.5 pr-2 text-[var(--fg)]">{v.filter}</td><td className="mono">{c.figures.trades}</td>
                    <td className={cn("mono font-semibold", tone(c.figures.net))}>{money(c.figures.net)}</td>
                    <td className="mono">{c.figures.profitFactor == null ? "–" : num(c.figures.profitFactor, 2)}</td><td className="mono">{money(c.figures.maxDrawdown)}</td>
                    <td className={cn("mono", tone(c.figures.avgNet))}>{c.figures.avgNet == null ? "–" : money(c.figures.avgNet)}</td>
                    <td className={cn("mono", tone(s2?.figures.net))}>{s2 ? money(s2.figures.net) : "–"}</td>
                    <td className="mono text-[12px] text-[var(--fg)]">{o.confirmed} · {o.rejected} · {o.dataMissing} · {o.positionOpen + o.closeOut} · {o.executed}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <p className="text-[12px] text-[var(--fg-dim)]">Alle Varianten auf denselben {sessDays} Session-Tagen und denselben Kandidaten ({level}); gleiche Kosten, Größe, Sessionzeiten und Ausstiege.
          Vorab festgelegt in {run.rulesDoc}. {run.dataSet ? <>Daten: {run.dataSet}. Kontrolle gegen V2 {run.control.join(", ")}.</> : <>Kontrolle gegen V2 „A Fehlausbruch · Ziel 2R“: {run.control.map((c) => `${c.split(":")[0] === "NewYork" ? "New York" : c.split(":")[0]} ${c.includes("identisch") ? "identisch" : "ABWEICHUNG"}`).join(", ")}.</>}</p>
        <HBars testid="ofv-diff" title="Netto-Unterschied zur Preisregel (1 Tick)" xLabel="mehr (+) / weniger (−) Netto als die Basis, USD"
          rows={comps.map((c) => ({ label: run.variants.find((v) => v.id === c.variantId)?.filter ?? c.variantId, value: c.netDiff, sub: `${c.baseTrades} → ${c.filterTrades} Trades` }))} />
        <div className="overflow-x-auto">
          <table className="w-full text-[13px]" data-testid="ofv-effects">
            <thead><tr className="text-left text-[12px] text-[var(--fg-dim)]">
              <th className="py-1 font-normal">Filter</th><th className="font-normal">Netto ggü. Basis</th><th className="font-normal">je Trade (Basis → Filter)</th><th className="font-normal">zugelassen</th>
              <th className="font-normal">vermiedene Verluste</th><th className="font-normal">verpasste Gewinne</th><th className="font-normal">unbekannt (Daten fehlen)</th><th className="font-normal">zusätzlich</th>
            </tr></thead>
            <tbody>{comps.map((c) => <EffectRow key={c.variantId} c={c} label={run.variants.find((v) => v.id === c.variantId)?.filter ?? c.variantId}
              perTrade={[cellOf(base, state.session, slip)?.figures.avgNet ?? null, cellOf(run.variants.find((v) => v.id === c.variantId), state.session, slip)?.figures.avgNet ?? null]}
              active={variant.id === c.variantId ? state.group : null} onPick={(g) => onState({ variant: c.variantId, group: g, cid: null })} />)}</tbody>
          </table>
        </div>
        {base && <p className="text-[12px] text-[var(--fg-dim)]">„Vermieden“/„verpasst“ = Trades der Basis ({base.label}), die der Filter fachlich verworfen hat; „unbekannt“ = der Filter war mit diesen Daten nicht auswertbar
          (HVN: 2 530 1m-Kerzen Profilverlauf fehlen; Heavy Absorption: vor der 100. 1m-Kerze). Klick auf eine Zahl zeigt die Journalzeilen.</p>}
      </section>

      <Journal trades={showTrades} title={state.group ? `${GROUP_LABEL[state.group]} · ${variant.filter}` : `Journal · ${variant.label} · ${SESSION_LABEL[state.session]}`}
        selected={state.cid} onClear={state.group ? () => onState({ group: null, cid: null }) : undefined}
        onSelect={(cid) => onState({ cid })} onReplay={(cid) => onReplay(variant.id, cid, state.group && state.group !== "extra" ? (journal?.fromVariant ?? null) : null)} />

      <RobustnessPanel tabs={tabs} initial="cost" />
      <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[13px]" data-testid="ofv-notes">
        <summary className="cursor-pointer text-[var(--fg)]">Datenbasis, Regeln und Grenzen</summary>
        <ul className="mt-2 list-disc space-y-1 pl-5 text-[var(--fg)]">
          <li>{run.dataNote}</li>{run.notes.map((n) => <li key={n}>{n}</li>)}{run.control.map((n) => <li key={n}>Kontrolle: {n}</li>)}
          <li>Regeln: {run.rulesDoc} · Datenbestand: {run.inventoryDoc}</li>
        </ul>
      </details>
    </div>
  );
}

function Back({ onBack }: { onBack: () => void }) {
  return <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="ofv-back">← Alle Ergebnisse</button>;
}

function EffectRow({ c, label, perTrade, active, onPick }: { c: OfComparison; label: string; perTrade: [number | null, number | null]; active: OfGroup | null; onPick: (g: OfGroup) => void }) {
  const cellBtn = (g: OfGroup, n: number, net: number) => (
    <td><button disabled={n === 0} onClick={() => onPick(g)} data-testid={`ofv-grp-${c.variantId}-${g}`}
      className={cn("mono rounded px-1.5 py-0.5 text-left underline-offset-2 enabled:hover:underline disabled:no-underline disabled:opacity-60", active === g && "bg-[var(--panel-3)] ring-1 ring-[var(--cyan)]")}>
      {n} <span className={cn("text-[12px]", tone(net))}>({money(net)})</span></button></td>
  );
  return (
    <tr className="border-t border-[var(--line)]">
      <td className="py-1.5 pr-2 text-[var(--fg)]">{label}</td>
      <td className={cn("mono font-semibold", tone(c.netDiff))}>{c.netDiff > 0 ? "+" : ""}{money(c.netDiff)}</td>
      <td className="mono whitespace-nowrap"><span className={tone(perTrade[0])}>{perTrade[0] == null ? "–" : money(perTrade[0])}</span> → <span className={tone(perTrade[1])}>{perTrade[1] == null ? "–" : money(perTrade[1])}</span></td>
      <td className="mono">{c.filterTrades} von {c.baseTrades}</td>
      {cellBtn("avoided", c.avoidedLosses, c.avoidedLossNet)}{cellBtn("missed", c.missedWins, c.missedWinNet)}
      {cellBtn("unknown", c.unknown, c.unknownBaseNet)}{cellBtn("extra", c.extraTrades, c.extraNet)}
    </tr>
  );
}

function Journal({ trades, title, selected, onSelect, onReplay, onClear }: {
  trades: OfJournal["trades"] | null; title: string; selected: number | null; onSelect: (cid: number) => void; onReplay: (cid: number) => void; onClear?: () => void;
}) {
  const [onlyLoss, setOnlyLoss] = useState(false);
  const rows = (trades ?? []).filter((t) => !onlyLoss || t.net < 0);
  const limit = 400;
  const selIdx = rows.findIndex((t) => t.candidateId === selected);
  const shown = selIdx >= limit ? rows.slice(Math.max(0, selIdx - 50), selIdx + 50) : rows.slice(0, limit);
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (selected == null) return;
    ref.current?.querySelector(`[data-cid="${selected}"]`)?.scrollIntoView({ block: "center" });
  }, [selected, trades]);
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="ofv-journal">
      <div className="mb-2 flex flex-wrap items-center gap-3">
        <h3 className="text-[14px] font-semibold text-[var(--fg)]">{title}{trades ? ` · ${rows.length}` : ""}</h3>
        <label className="flex items-center gap-1 text-[12px] text-[var(--fg)]"><input type="checkbox" checked={onlyLoss} onChange={(e) => setOnlyLoss(e.target.checked)} /> nur Verluste</label>
        {onClear && <button onClick={onClear} className="text-[12px] text-[var(--key)]">× Auswahl aufheben</button>}
      </div>
      {trades == null ? <p className="text-[13px] text-[var(--fg-dim)]">Lade Journal …</p> : rows.length === 0 ? <p className="text-[13px] text-[var(--fg)]">Keine Trades in dieser Auswahl.</p> : (
        <div ref={ref} className="max-h-[420px] overflow-y-auto">
          <table className="w-full text-[13px]">
            <thead className="sticky top-0 bg-[var(--panel)]"><tr className="text-left text-[12px] text-[var(--fg-dim)]">
              <th className="py-1 font-normal">Einstieg (UTC)</th><th className="font-normal">Session</th><th className="font-normal">Seite</th><th className="font-normal">Einstieg</th><th className="font-normal">Ausstieg</th>
              <th className="font-normal">Grund</th><th className="font-normal">Netto</th><th />
            </tr></thead>
            <tbody>{shown.map((t) => (
              <tr key={`${t.session}-${t.index}`} data-cid={t.candidateId} data-selected={t.candidateId === selected} onClick={() => onSelect(t.candidateId)}
                className={cn("cursor-pointer border-t border-[var(--line)] hover:bg-[var(--panel-3)]", t.candidateId === selected && "bg-[var(--panel-3)] outline outline-1 outline-[var(--cyan)]")}>
                <td className="mono py-1">{dt(t.entryUtc)}</td><td>{t.session === "NewYork" ? "New York" : t.session}</td><td>{t.side}</td>
                <td className="mono">{num(t.entry, 2)}</td><td className="mono">{num(t.exit, 2)}</td>
                <td>{t.exitReason}{t.ambiguous ? " · mehrdeutig" : ""}</td><td className={cn("mono", tone(t.net))}>{money(t.net)}</td>
                <td><button onClick={(e) => { e.stopPropagation(); onReplay(t.candidateId); }} data-testid={`ofv-replay-${t.candidateId}`}
                  className="h-7 rounded-md border border-[var(--cyan)] px-2 text-[12px] text-[var(--cyan)]">Trade in allen Charts</button></td>
              </tr>
            ))}</tbody>
          </table>
          {rows.length > shown.length && <p className="mt-1 text-[12px] text-[var(--fg-dim)]">{shown.length} von {rows.length} Zeilen gezeigt – „nur Verluste“ oder eine Zahl oben grenzt ein.</p>}
        </div>
      )}
    </section>
  );
}

export { OUTCOME_LABEL };
