// Ergebnisseite „LucidFlex 50K“ (docs/LUCIDFLEX_50K_RULES.md / _RESULTS.md): Überblick | Startdaten | Konto | Regeln.
// Historische Challenge-/Funded-Simulation auf NY POC V1. Startdaten überlappen → keine Erfolgswahrscheinlichkeit. Keine Orders, keine Verbindung zu Lucid.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { STATUS_COLOR, VARIANT_LABEL, accountAt, aggOf, lucidAnswers, lucidApi, monthGroups, type LucidAccount, type LucidKey, type LucidRun, type LucidSim } from "@/lib/lucidApi";
import { LucidEquity } from "./LucidFlexCharts";

export type LfTab = "overview" | "starts" | "account" | "rules";
export const LF_TABS: { key: LfTab; label: string }[] = [
  { key: "overview", label: "Überblick" }, { key: "starts", label: "Startdaten" }, { key: "account", label: "Konto" }, { key: "rules", label: "Regeln & Annahmen" },
];
export interface LfState extends LucidKey { tab: LfTab; start: string | null }
type On = (p: Partial<LfState>) => void;

const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");
const deDay = (d: string | null | undefined) => (d ? d.split("-").reverse().join(".") : "–");
const n1 = (v: number | null | undefined) => (v == null ? "–" : v.toLocaleString("de-DE", { minimumFractionDigits: 1, maximumFractionDigits: 1 }));
const sgn = (v: number) => <span className={tone(v)}>{v > 0 ? "+" : ""}{money(v)}</span>;
const STATUS_ICON: Record<string, string> = { bestanden: "✓", verloren: "✕", "unvollständig": "…" };

export function LucidFlexReport({ runId, state, onState, onBack }: { runId: string; state: LfState; onState: On; onBack: () => void }) {
  const [run, setRun] = useState<LucidRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setRun(null); setErr(null);
    lucidApi.run(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId]);
  if (err) return <Frame onBack={onBack}><p className="text-[13px] text-[var(--red)]" role="alert">{err}</p></Frame>;
  if (!run) return <Frame onBack={onBack}><div className="h-[460px] animate-pulse rounded-lg bg-[var(--panel)]" /></Frame>;
  const st: LfState = {
    ...state,
    variant: run.variants.includes(state.variant) ? state.variant : "A",
    micros: run.sizes.includes(state.micros) ? state.micros : run.sizes[Math.min(2, run.sizes.length - 1)],
    slip: run.slippages.includes(state.slip) ? state.slip : run.slippages[0],
    mode: run.modes.includes(state.mode) ? state.mode : run.modes[0],
  };
  const p = run.profile;
  return (
    <Frame onBack={onBack}>
      <header className="flex flex-wrap items-center gap-x-3 gap-y-1.5 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="lf-head">
        <span className="text-[16px] font-semibold text-[var(--fg)]">{p.name} · historische Challenge-Simulation</span>
        <Chip>NY POC V1 · {run.days} Handelstage {deDay(run.from)} – {deDay(run.to)}</Chip>
        <Chip>{run.aggregates.length * run.aggregates[0].starts} simulierte Konten · {money(run.feePerSide)} USD/Seite{run.feeIsExample ? " (Beispielwert)" : ""}</Chip>
        <Chip title={run.check}>Kontrolle: {run.check.split(" (")[0]}</Chip>
        <Chip tone="gold">Startdaten überlappen – keine Erfolgswahrscheinlichkeit</Chip>
        <span className="ml-auto rounded-full border border-[var(--line-2)] px-2.5 py-0.5 text-[11px] text-[var(--fg-dim)]" data-testid="lf-safety">Nur Simulation · keine Orders · keine Verbindung zum Lucid-Konto</span>
      </header>
      <nav role="tablist" className="flex flex-wrap gap-1" data-testid="lf-tabs">
        {LF_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={st.tab === t.key} onClick={() => onState({ tab: t.key })} data-testid={`lf-tab-${t.key}`}
            className={cn("h-8 rounded-md px-4 text-[13px] transition-colors duration-150", st.tab === t.key ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)] ring-1 ring-[var(--cyan)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </nav>
      {st.tab !== "rules" && <KeyBar run={run} st={st} onState={onState} />}
      <div key={st.tab} className="report-fade space-y-3">
        {st.tab === "overview" && <Overview run={run} st={st} onState={onState} />}
        {st.tab === "starts" && <Starts run={run} st={st} onState={onState} />}
        {st.tab === "account" && <Account run={run} st={st} onState={onState} />}
        {st.tab === "rules" && <Rules run={run} />}
      </div>
    </Frame>
  );
}

function Frame({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-3" data-testid="lf-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="lf-back">← Alle Ergebnisse</button>
      {children}
    </div>
  );
}
export function Chip({ children, tone: t, title }: { children: React.ReactNode; tone?: "gold"; title?: string }) {
  return <span title={title} className={cn("rounded-full border px-2 py-0.5 text-[11px]", t === "gold" ? "border-[var(--gold)] text-[var(--gold)]" : "border-[var(--line-2)] text-[var(--fg-dim)]")}>{children}</span>;
}
export function Card({ title, right, children, className, testid }: { title?: React.ReactNode; right?: React.ReactNode; children: React.ReactNode; className?: string; testid?: string }) {
  return (
    <section className={cn("rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3", className)} data-testid={testid}>
      {(title || right) && <div className="mb-2 flex flex-wrap items-center gap-2"><h3 className="text-[13px] font-semibold text-[var(--fg)]">{title}</h3>{right && <div className="ml-auto flex flex-wrap items-center gap-2">{right}</div>}</div>}
      {children}
    </section>
  );
}
export function Tile({ label, value, cls, sub, testid }: { label: string; value: React.ReactNode; cls?: string; sub?: React.ReactNode; testid?: string }) {
  return (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2" data-testid={testid}>
      <div className="text-[11px] text-[var(--fg-dim)]">{label}</div>
      <div className={cn("mono text-[17px] font-semibold leading-tight", cls ?? "text-[var(--fg)]")}>{value}</div>
      {sub && <div className="text-[11px] text-[var(--fg-dim)]">{sub}</div>}
    </div>
  );
}
export function Seg<T extends string | number>({ value, onChange, opts, label, testid }: { value: T; onChange: (v: T) => void; opts: { key: T; label: string }[]; label: string; testid?: string }) {
  return (
    <div className="flex flex-wrap items-center gap-1" role="group" aria-label={label} data-testid={testid}>
      <span className="mr-0.5 text-[11px] text-[var(--fg-faint)]">{label}</span>
      {opts.map((o) => (
        <button key={String(o.key)} onClick={() => onChange(o.key)} aria-pressed={value === o.key}
          className={cn("h-7 rounded-md px-2.5 text-[12px] transition-colors", value === o.key ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{o.label}</button>
      ))}
    </div>
  );
}
export function Table({ head, rows, testid, onRow, hi, sticky }: { head: string[]; rows: React.ReactNode[][]; testid?: string; onRow?: (i: number) => void; hi?: number; sticky?: boolean }) {
  return (
    <div className={cn("overflow-x-auto", sticky && "max-h-[420px] overflow-y-auto")} data-testid={testid}>
      <table className="w-full text-[12px]">
        <thead className={cn(sticky && "sticky top-0 bg-[var(--panel)]")}><tr className="text-[var(--fg-dim)]">{head.map((h, i) => <th key={i} className={cn("py-1 pr-2 font-normal", i ? "text-right" : "text-left")}>{h}</th>)}</tr></thead>
        <tbody>{rows.map((r, i) => (
          <tr key={i} onClick={onRow ? () => onRow(i) : undefined} className={cn("mono border-t border-[var(--line)]", onRow && "cursor-pointer transition-colors hover:bg-[var(--panel-3)]", hi === i && "bg-[var(--panel-3)]")}>
            {r.map((c, j) => <td key={j} className={cn("py-1 pr-2", j ? "text-right" : "font-sans text-[var(--fg)]")}>{c}</td>)}
          </tr>))}</tbody>
      </table>
    </div>
  );
}
function StatusBadge({ s }: { s: string }) {
  const c = STATUS_COLOR[s] ?? "#a9c3cf";
  return <span className="inline-flex items-center gap-1 whitespace-nowrap" style={{ color: c }}><span aria-hidden>{STATUS_ICON[s] ?? "•"}</span>{s}</span>;
}

/** Auswahl Variante · Größe · Slippage · Modus (gilt für alle Tabs außer „Regeln“). */
function KeyBar({ run, st, onState }: { run: LucidRun; st: LfState; onState: On }) {
  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2" data-testid="lf-keybar">
      <Seg label="Variante" value={st.variant} onChange={(v) => onState({ variant: v, start: null })} opts={run.variants.map((v) => ({ key: v, label: VARIANT_LABEL[v] ?? v }))} testid="lf-variant" />
      <Seg label="Größe" value={st.micros} onChange={(v) => onState({ micros: v, start: null })} opts={run.sizes.map((m) => ({ key: m, label: `${m} MNQ` }))} testid="lf-size" />
      <Seg label="Slippage/Seite" value={st.slip} onChange={(v) => onState({ slip: v, start: null })} opts={run.slippages.map((s) => ({ key: s, label: `${s} Tick` }))} testid="lf-slip" />
      <Seg label="Verlustprüfung" value={st.mode} onChange={(v) => onState({ mode: v, start: null })}
        opts={run.modes.map((m) => ({ key: m, label: m === "offen" ? "offen (MAE, konservativ)" : "nur realisiert" }))} testid="lf-mode" />
    </div>
  );
}

// ---------------------------------------------------------------- Überblick
function Overview({ run, st, onState }: { run: LucidRun; st: LfState; onState: On }) {
  const k = { variant: st.variant, micros: st.micros, slip: st.slip, mode: st.mode };
  const a = aggOf(run, k);
  const answers = useMemo(() => lucidAnswers(run), [run]);
  const rows = run.variants.flatMap((v) => run.sizes.map((m) => ({ v, m, a: aggOf(run, { variant: v, micros: m, slip: st.slip, mode: st.mode }) })));
  const sel = rows.findIndex((r) => r.v === st.variant && r.m === st.micros);
  const ts = run.tradeStats.find((t) => t.variant === st.variant && t.slip === st.slip);
  return (
    <>
      {a && (
        <div className="grid gap-2 sm:grid-cols-3 lg:grid-cols-6" data-testid="lf-kpis">
          <Tile label="Bestanden" value={<span style={{ color: STATUS_COLOR.bestanden }}>{a.passed} / {a.starts}</span>} sub={`Ø ${n1(a.avgTradingDays)} Handelstage · Median ${a.medianTradingDays ?? "–"}`} testid="lf-kpi-passed" />
          <Tile label="Verloren (MLL)" value={<span style={{ color: a.failed ? STATUS_COLOR.verloren : undefined }}>{a.failed}</span>} sub={a.failed ? `${a.failedUncertain} nur durch offenen Verlust (unsicher)` : "kein Hard Breach"} testid="lf-kpi-failed" />
          <Tile label="Unvollständig" value={<span style={{ color: STATUS_COLOR["unvollständig"] }}>{a.incomplete}</span>} sub="Datenende vor Ziel" />
          <Tile label="Consistency als Hindernis" value={a.consistencyBlockedPassed + a.consistencyBlockedOpen} sub={`${a.consistencyBlockedPassed} verzögert bestanden · ${a.consistencyBlockedOpen} offen`} />
          <Tile label="Funded: mit Auszahlung" value={`${a.withPayout} / ${a.fundedStarted}`} sub={`${a.fundedLost} verloren · ${a.fundedLive} × 5 Auszahlungen`} />
          <Tile label="Ø Trader-Auszahlung (90 %)" value={a.fundedStarted ? money(a.avgTraderPayout ?? 0, 0) : "–"} sub={`Ø ${n1(a.avgPayouts)} Auszahlungen je Funded-Konto`} />
        </div>
      )}
      <Card title={`Alle Varianten × Größen · ${st.slip} Tick · ${st.mode === "offen" ? "offener Verlust (MAE)" : "nur realisiert"}`} testid="lf-matrix"
        right={<span className="text-[11px] text-[var(--fg-dim)]">Zeile anklicken → Startdaten</span>}>
        <Table head={["Variante · Größe", "bestanden", "verloren (unsicher)", "unvollst.", "Ø HT", "Ø Kalendertage", "Consistency", "Ø DLL", "Median-Abstand MLL", "Funded verloren", "mit Auszahlung", "Ø Auszahl.", "Ø Trader USD"]}
          hi={sel} onRow={(i) => onState({ variant: rows[i].v, micros: rows[i].m, tab: "starts", start: null })}
          rows={rows.map(({ v, m, a: x }) => x ? [
            `${v} · ${m} MNQ`, <span style={{ color: STATUS_COLOR.bestanden }}>{x.passed}</span>,
            x.failed ? <span style={{ color: STATUS_COLOR.verloren }}>{x.failed} ({x.failedUncertain})</span> : "0", x.incomplete,
            n1(x.avgTradingDays), x.avgCalendarDays != null ? Math.round(x.avgCalendarDays) : "–", x.consistencyBlockedPassed + x.consistencyBlockedOpen, n1(x.avgDllHits),
            x.medianMinBuffer != null ? money(x.medianMinBuffer, 0) : "–", x.fundedLost, `${x.withPayout}/${x.fundedStarted}`, n1(x.avgPayouts), x.fundedStarted ? money(x.avgTraderPayout ?? 0, 0) : "–",
          ] : [`${v} · ${m} MNQ`, "–", "–", "–", "–", "–", "–", "–", "–", "–", "–", "–", "–"])} />
        {ts && <p className="mt-2 text-[11px] text-[var(--fg-dim)]" data-testid="lf-tradestats">
          Handelsliste {VARIANT_LABEL[ts.variant]} · {ts.slip} Tick (1 MNQ): {ts.trades} Trades, Netto {money(ts.net)} · schlechtester Trade {money(ts.worstTrade)} · größter offener Verlust (MAE) {money(-ts.maxMaeUsd)} ·
          schlechtester Tag {money(ts.maxDayLoss)} · bester Tag {money(ts.bestDay)} · {ts.ambiguous} Trades mit Stop und Ziel in derselben Kerze. Größe n MNQ skaliert linear (× n).</p>}
      </Card>
      <div className="grid gap-3 lg:grid-cols-2">
        <SlipCard run={run} st={st} />
        <Card title="Offener vs. realisierter Verlust (gleiche Variante, gleiche Slippage)" testid="lf-modes">
          <Table head={["Größe", "offen: bestanden / verloren", "realisiert: bestanden / verloren", "Funded verloren (offen | real.)"]}
            rows={run.sizes.map((m) => {
              const o = aggOf(run, { ...k, micros: m, mode: "offen" }), r = aggOf(run, { ...k, micros: m, mode: "realisiert" });
              return [`${m} MNQ`, o ? `${o.passed} / ${o.failed}` : "–", r ? `${r.passed} / ${r.failed}` : "–", `${o?.fundedLost ?? "–"} | ${r?.fundedLost ?? "–"}`];
            })} />
          <p className="mt-2 text-[11px] text-[var(--fg-dim)]">Ob Lucid offene Verluste intraday gegen DLL/MLL prüft, ist nicht dokumentiert. „offen“ prüft mit dem größten offenen Verlust (MAE) je Trade – die Spanne zwischen beiden Modi ist die Unsicherheit.</p>
        </Card>
      </div>
      <Card title="Antworten auf die 10 Fragen (aus diesem Lauf; Werte „offen | realisiert“, wo sie sich unterscheiden)" testid="lf-answers">
        <ol className="space-y-1.5 text-[12px]">
          {answers.map((x) => (
            <li key={x.q}><b className="text-[var(--fg)]">{x.q}</b>
              {x.a.map((l, i) => <div key={i} className="mono pl-3 text-[11px] text-[var(--fg-dim)]">{l}</div>)}</li>
          ))}
        </ol>
        <p className="mt-2 border-t border-[var(--line)] pt-2 text-[11px] text-[var(--gold)]">
          Die {run.days} Startdaten teilen sich überlappende Trade-Folgen und sind statistisch nicht unabhängig. Die Zählungen beschreiben diese eine Historie – sie sind keine Wahrscheinlichkeit, eine künftige Challenge zu bestehen.</p>
      </Card>
    </>
  );
}

function SlipCard({ run, st }: { run: LucidRun; st: LfState }) {
  return (
    <Card title={`Slippage-Sensitivität · ${VARIANT_LABEL[st.variant]} · ${st.mode}`} testid="lf-slipcard">
      <Table head={["Größe", ...run.slippages.map((s) => `${s} Tick: best. / verl.`), "Ø HT (1 → max)"]}
        rows={run.sizes.map((m) => {
          const xs = run.slippages.map((s) => aggOf(run, { variant: st.variant, micros: m, slip: s, mode: st.mode }));
          return [`${m} MNQ`, ...xs.map((x) => (x ? `${x.passed} / ${x.failed}` : "–")), `${n1(xs[0]?.avgTradingDays)} → ${n1(xs[xs.length - 1]?.avgTradingDays)}`];
        })} />
    </Card>
  );
}

// ---------------------------------------------------------------- Startdaten
function useSims(runId: string, k: LucidKey) {
  const [sims, setSims] = useState<LucidSim[] | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setSims(null); setErr(null);
    lucidApi.sims(runId, k, ac.signal).then(setSims).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId, k.variant, k.micros, k.slip, k.mode]); // eslint-disable-line react-hooks/exhaustive-deps
  return { sims, err };
}

function Starts({ run, st, onState }: { run: LucidRun; st: LfState; onState: On }) {
  const { sims, err } = useSims(run.runId, st);
  const [filter, setFilter] = useState<"alle" | "bestanden" | "verloren" | "unvollständig" | "consistency" | "auszahlung">("alle");
  if (err) return <p className="text-[13px] text-[var(--red)]" role="alert">{err}</p>;
  if (!sims) return <div className="h-[300px] animate-pulse rounded-lg bg-[var(--panel)]" />;
  const open = (s: string) => onState({ tab: "account", start: s });
  const shown = sims.filter((s) => filter === "alle" ? true : filter === "consistency" ? s.consistencyBlocked : filter === "auszahlung" ? s.payouts > 0 : s.evalStatus === filter);
  return (
    <>
      <Card title={`Jedes Startdatum = neues 50K-Konto · ${sims.length} Starts`} testid="lf-grid"
        right={<div className="flex items-center gap-3 text-[11px] text-[var(--fg-dim)]">
          {Object.entries(STATUS_COLOR).map(([k, c]) => <span key={k} className="flex items-center gap-1"><span className="inline-block h-3 w-3 rounded-sm" style={{ background: c }} />{STATUS_ICON[k]} {k}</span>)}
          <span className="flex items-center gap-1"><span className="inline-block h-3 w-3 rounded-sm ring-2 ring-[var(--gold)]" />unsicher (nur offener Verlust)</span>
          <span className="flex items-center gap-1"><span className="inline-block h-1.5 w-3 rounded-sm bg-[var(--fg)]" />Funded mit Auszahlung</span>
        </div>}>
        <div className="space-y-1">
          {monthGroups(sims).map((g) => (
            <div key={g.month} className="flex items-center gap-2">
              <span className="mono w-16 shrink-0 text-[11px] text-[var(--fg-dim)]">{g.month.split("-").reverse().join(".")}</span>
              <div className="flex flex-wrap gap-[3px]">
                {g.items.map((s) => {
                  const unc = s.evalUncertain || s.fundedUncertain;
                  return (
                    <button key={s.start} onClick={() => open(s.start)} data-testid="lf-cell" data-status={s.evalStatus}
                      title={`${deDay(s.start)} · Evaluation ${s.evalStatus}${s.evalEnd ? ` am ${deDay(s.evalEnd)} (${s.evalTradingDays} HT)` : ""} · Funded ${s.fundedStatus}${s.payouts ? ` · ${s.payouts} Auszahlung(en) ${money(s.payoutTrader, 0)}` : ""}`}
                      className={cn("relative h-5 w-5 rounded-[3px] transition-transform hover:scale-125 focus-visible:scale-125", unc && "ring-2 ring-[var(--gold)]", st.start === s.start && "outline outline-2 outline-offset-1 outline-[var(--fg)]")}
                      style={{ background: STATUS_COLOR[s.evalStatus] ?? "#6b8399", opacity: s.evalStatus === "unvollständig" ? 0.55 : 1 }}>
                      {s.payouts > 0 && <span className="absolute inset-x-[3px] bottom-[2px] h-[3px] rounded-sm bg-[var(--bg)]" aria-hidden />}
                      <span className="sr-only">{s.start} {s.evalStatus}</span>
                    </button>
                  );
                })}
              </div>
            </div>
          ))}
        </div>
      </Card>
      <Card title="Startdaten-Liste" testid="lf-list"
        right={<Seg label="Filter" value={filter} onChange={setFilter} opts={[{ key: "alle", label: "alle" }, { key: "bestanden", label: "bestanden" }, { key: "verloren", label: "verloren" },
          { key: "unvollständig", label: "unvollständig" }, { key: "consistency", label: "Consistency-verzögert" }, { key: "auszahlung", label: "mit Auszahlung" }]} />}>
        <Table sticky head={["Start", "Evaluation", "Ende", "HT", "Kal.-Tage", "Consistency", "DLL", "min. Abstand MLL", "Funded", "Funded-Tage", "Auszahlungen", "Trader USD", "Hinweis"]}
          onRow={(i) => open(shown[i].start)} hi={shown.findIndex((s) => s.start === st.start)}
          rows={shown.map((s) => [deDay(s.start), <StatusBadge s={s.evalStatus} />, deDay(s.evalEnd), s.evalTradingDays, s.evalCalendarDays,
            s.consistencyBlocked ? `${s.consistencyBlockedDays} T verzögert` : "–", s.dllHitsEval + s.dllHitsFunded, money(s.minBufferEval, 0),
            s.fundedStatus === "nicht erreicht" ? "–" : <StatusBadge s={s.fundedStatus.startsWith("5 ") ? "bestanden" : s.fundedStatus} />, s.fundedDays || "–", s.payouts || "–",
            s.payoutTrader ? money(s.payoutTrader, 0) : "–", (s.evalUncertain || s.fundedUncertain) ? <span className="text-[var(--gold)]">unsicher</span> : ""])} />
      </Card>
    </>
  );
}

// ---------------------------------------------------------------- Konto
function Account({ run, st, onState }: { run: LucidRun; st: LfState; onState: On }) {
  const { sims } = useSims(run.runId, st);
  const start = st.start ?? sims?.[0]?.start ?? null;
  const [acc, setAcc] = useState<LucidAccount | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [idx, setIdx] = useState(0);
  useEffect(() => {
    if (!start) return;
    const ac = new AbortController();
    setAcc(null); setErr(null);
    lucidApi.account(run.runId, st, start, ac.signal).then((a) => { setAcc(a); setIdx(a.result.days.length - 1); }).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [run.runId, st.variant, st.micros, st.slip, st.mode, start]); // eslint-disable-line react-hooks/exhaustive-deps
  if (err) return <p className="text-[13px] text-[var(--red)]" role="alert">{err}</p>;
  const pick = sims && start && (
    <select aria-label="Startdatum" value={start} onChange={(e) => onState({ start: e.target.value })} data-testid="lf-start-pick"
      className="h-7 rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]">
      {sims.map((s) => <option key={s.start} value={s.start}>{deDay(s.start)} · {s.evalStatus}{s.payouts ? ` · ${s.payouts} Ausz.` : ""}</option>)}
    </select>
  );
  if (!acc) return <div className="h-[520px] animate-pulse rounded-lg bg-[var(--panel)]" />;
  const p = acc.profile, days = acc.result.days, r = acc.result;
  const i = Math.max(0, Math.min(days.length - 1, idx));
  const x = accountAt(p, days, i);
  const d = x.day;
  const evalDays = days.filter((y) => y.phase === "Evaluation");
  const evts = days.filter((y) => y.event || y.payout > 0);
  return (
    <>
      <Card testid="lf-account-head" title={<span>Konto ab {deDay(r.start)} · {VARIANT_LABEL[acc.variant]} · {acc.micros} MNQ · {acc.slip} Tick · {acc.mode}</span>}
        right={<>{pick}<span className="text-[12px]">Evaluation <StatusBadge s={r.evalStatus} />{r.evalEnd ? ` ${deDay(r.evalEnd)}` : ""}</span>
          <span className="text-[12px]">Funded {r.fundedStatus === "nicht erreicht" ? <span className="text-[var(--fg-dim)]">nicht erreicht</span> : <StatusBadge s={r.fundedStatus.startsWith("5 ") ? "bestanden" : r.fundedStatus} />}</span></>}>
        <div className="flex items-center gap-3" data-testid="lf-slider-row">
          <button onClick={() => setIdx(Math.max(0, i - 1))} aria-label="Vorheriger Tag" className="h-7 w-7 rounded-md border border-[var(--line-2)] text-[var(--fg)]">‹</button>
          <input type="range" min={0} max={days.length - 1} value={i} onChange={(e) => setIdx(Number(e.target.value))} aria-label="Tag wählen" data-testid="lf-slider" className="flex-1 accent-[var(--cyan)]" />
          <button onClick={() => setIdx(Math.min(days.length - 1, i + 1))} aria-label="Nächster Tag" className="h-7 w-7 rounded-md border border-[var(--line-2)] text-[var(--fg)]">›</button>
          <span className="mono w-[250px] whitespace-nowrap text-right text-[12px] text-[var(--fg)]" data-testid="lf-day">{deDay(d.day)} · {d.phase} · Tag {i + 1}/{days.length}</span>
        </div>
      </Card>
      <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-4 xl:grid-cols-6" data-testid="lf-tiles">
        <Tile label="Kontostand (Tagesschluss)" value={money(d.balance)} sub={<>Tag {sgn(d.dayPnl)} · Gewinn {sgn(x.profit)}</>} testid="lf-t-balance" />
        <Tile label="Liquidationsgrenze (MLL) heute → morgen" value={<span className="text-[var(--red)]">{money(d.mll)}</span>} sub={x.dead ? "Konto verloren" : `ab nächstem Tag ${money(x.nextMll)}${x.nextMll >= p.startBalance + p.lockedMllOffset ? " (fest)" : " (EOD-Trailing)"}`} testid="lf-t-mll" />
        <Tile label="Verbleibender Drawdown" value={x.dead ? "0" : money(x.remainingDrawdown)} cls={x.remainingDrawdown < 500 ? "text-[var(--gold)]" : undefined} sub={x.dead ? "Konto verloren" : "Kontostand − Liquidationsgrenze nächster Tag"} testid="lf-t-dd" />
        <Tile label="Daily Loss Limit" value={x.nextDll != null ? <span className="text-[var(--gold)]">{money(x.nextDll)}</span> : "–"}
          sub={x.dead ? "Konto verloren" : d.breach === "DLL" ? <span className="text-[var(--gold)]">heute erreicht – Tag gesperrt (Soft Breach)</span> : p.dailyLossLimit != null ? `nächster Tag: Schluss − ${money(p.dailyLossLimit, 0)}` : "aus"} testid="lf-t-dll" />
        {x.evalPhase ? (
          <>
            <div className="rounded-lg border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2 sm:col-span-2" data-testid="lf-t-progress">
              <div className="flex text-[11px] text-[var(--fg-dim)]"><span>Profit-Target-Fortschritt</span><span className="ml-auto mono">{money(Math.max(0, x.profit), 0)} / {money(x.required, 0)}</span></div>
              <div className="mt-1.5 h-3 overflow-hidden rounded-full bg-[var(--panel-3)]" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round((x.progress ?? 0) * 100)}>
                <div className="h-full rounded-full bg-grad-brand transition-[width] duration-300" style={{ width: `${(x.progress ?? 0) * 100}%` }} />
              </div>
              <div className="mt-1 text-[11px] text-[var(--fg-dim)]">{Math.round((x.progress ?? 0) * 100)} % · noch {money(x.remainingProfit ?? 0, 0)}{x.required > p.profitTarget ? ` (davon ${money(x.required - p.profitTarget, 0)} wegen Consistency)` : ""}</div>
            </div>
          </>
        ) : (
          <>
            <Tile label="Qualifizierende Tage (≥ 150)" value={`${x.qualDays} / ${p.qualifyingDays}`} sub={`Zyklus-Netto ${money(d.cycleNet)}`} testid="lf-t-qual" />
            <Tile label="Mögliche Auszahlung" value={d.payout > 0 ? <span className="text-[var(--key)]">{money(d.payout)} ausgezahlt</span> : money(x.possiblePayout)}
              sub={d.payout > 0 ? `Auszahlung ${x.payoutsSoFar} von max. ${p.maxPayouts}` : x.requestable ? "beantragbar" : `50 % Gewinn, max. ${money(p.maxPayout, 0)}, min. ${money(p.minPayout, 0)}`} testid="lf-t-payout" />
          </>
        )}
        <Tile label="Consistency (bester Tag / Gewinn)" value={x.evalPhase ? (x.consistencyPct != null ? `${n1(x.consistencyPct)} %` : "–") : "keine (Funded)"}
          cls={x.consistencyPct != null && x.consistencyPct > p.consistencyPct * 100 ? "text-[var(--gold)]" : undefined} sub={x.evalPhase ? `Grenze ${Math.round(p.consistencyPct * 100)} % · Gewinn ≤ 0 → nicht definiert` : "gilt nur in der Evaluation"} testid="lf-t-cons" />
        <Tile label="Bester Tag (Evaluation)" value={x.bestDay != null ? money(x.bestDay) : money(Math.max(0, ...evalDays.map((y) => y.dayPnl)))} sub={x.evalPhase ? `${d.consistency?.tradingDays ?? 0} Handelstage (min. ${p.minTradingDays})` : "aus der Evaluation"} testid="lf-t-best" />
        <Tile label="Erforderlicher Gesamtgewinn" value={x.evalPhase ? money(x.required) : "–"} sub={x.evalPhase ? `max(${money(p.profitTarget, 0)}; bester Tag / ${Math.round(p.consistencyPct * 100)} %)` : ""} testid="lf-t-req" />
        <Tile label="Profit-Split" value={`${Math.round(p.profitSplit * 100)} / ${Math.round((1 - p.profitSplit) * 100)}`}
          sub={x.evalPhase ? "gilt im Funded-Konto" : `Trader ${money(x.traderShare)}${d.payout > 0 ? " (heute)" : " der möglichen Auszahlung"} · bisher ${money(r.payoutTrader)}`} testid="lf-t-split" />
        <Tile label="Max. Größe heute" value={`${d.maxMicros} Micros`} sub={x.evalPhase ? `Evaluation max. ${p.maxMicrosEval} Micros` : "Funded-Scaling nach Gewinn"} />
      </div>
      {d.event && <p className={cn("rounded-lg border px-3 py-1.5 text-[12px]", d.breach ? "border-[var(--red)] text-[var(--red)]" : "border-[var(--line-2)] text-[var(--fg)]")} data-testid="lf-event">
        {d.breach ? "⚠ " : ""}{d.event}{d.uncertain ? " · unsicher: nur der offene Verlust bzw. die Reihenfolge innerhalb der Kerze entscheidet" : ""}</p>}
      <Card title="Equity-Kurve · Kontostand mit Grenzen (USD, eine Achse)" testid="lf-equity-card" right={<span className="text-[11px] text-[var(--fg-dim)]">Klick auf einen Tag wählt ihn · Mausrad zoomt</span>}>
        <LucidEquity profile={p} days={days} selected={i} onPick={setIdx} />
      </Card>
      <div className="grid gap-3 lg:grid-cols-2">
        <Card title="Tage mit Ereignissen" testid="lf-events">
          <Table sticky head={["Tag", "Phase", "PnL", "Kontostand", "MLL", "Ereignis"]} onRow={(k) => setIdx(days.indexOf(evts[k]))}
            rows={evts.map((y) => [deDay(y.day), y.phase, sgn(y.dayPnl), money(y.balance), money(y.mll),
              <span className={cn("font-sans", y.breach ? "text-[var(--red)]" : "text-[var(--fg-dim)]")}>{y.event}</span>])} />
          {evts.length === 0 && <p className="text-[12px] text-[var(--fg-dim)]">Keine Ereignisse.</p>}
        </Card>
        <Card title={`Trades am ${deDay(d.day)} (Netto für ${d.maxMicros} MNQ)`} testid="lf-day-trades">
          <Table head={["Einstieg (UTC)", "Ausstieg", "Netto", "MAE (Punkte)", "Hinweis"]}
            rows={acc.trades.filter((t) => t.day === d.day).map((t, k) => [t.entryUtc.slice(11, 16), t.exitUtc.slice(11, 16), sgn(t.net * d.maxMicros), t.maePoints.toFixed(2),
              k >= d.trades ? <span className="text-[var(--gold)]">gesperrt (DLL)</span> : t.ambiguous ? "Stop+Ziel in einer Kerze" : ""])} />
          {d.trades === 0 && d.skipped === 0 && <p className="text-[12px] text-[var(--fg-dim)]">Kein Trade – zählt nicht als Handelstag.</p>}
        </Card>
      </div>
    </>
  );
}

// ---------------------------------------------------------------- Regeln
function Rules({ run }: { run: LucidRun }) {
  const p = run.profile;
  const row = (k: string, v: React.ReactNode) => <><dt className="text-[var(--fg-dim)]">{k}</dt><dd className="text-[var(--fg)]">{v}</dd></>;
  return (
    <div className="grid gap-3 lg:grid-cols-2">
      <Card title={`Profil ${p.name} (config/propfirms/${p.id}.json)`} testid="lf-profile">
        <dl className="grid grid-cols-[200px_minmax(0,1fr)] gap-x-3 gap-y-0.5 text-[12px]">
          {row("Start / Ziel", `${money(p.startBalance, 0)} → ${money(p.startBalance + p.profitTarget, 0)} (+${money(p.profitTarget, 0)})`)}
          {row("Max Loss Limit", `${money(p.maxLossLimit, 0)} EOD-Trailing vom höchsten Tagesschluss · Start ${money(p.startBalance - p.maxLossLimit, 0)} · fest bei ${money(p.startBalance + p.lockedMllOffset, 0)} ab Tagesschluss ${money(p.startBalance + p.lockedMllOffset + p.maxLossLimit, 0)}`)}
          {row("Daily Loss Limit", p.dailyLossLimit != null ? `${money(p.dailyLossLimit, 0)} (Soft Breach: Rest des Tages gesperrt)${p.dailyLossInFunded ? " · auch im Funded-Konto angenommen" : ""}` : "aus")}
          {row("Consistency (Evaluation)", `${Math.round(p.consistencyPct * 100)} % · erforderlich = max(${money(p.profitTarget, 0)}; bester Tag / ${p.consistencyPct.toLocaleString("de-DE")})`)}
          {row("Mindest-Handelstage", `${p.minTradingDays}`)}
          {row("Größe Evaluation", `max. ${p.maxMicrosEval} Micros (4 Minis)`)}
          {row("Funded-Scaling", p.scaling.map((s) => `${s.fromProfit < 0 ? "< 1.000" : `ab ${money(s.fromProfit, 0)}`}: ${s.maxMicros}`).join(" · ") + " Micros")}
          {row("Auszahlung", `${p.qualifyingDays} Tage ≥ ${money(p.minDayProfit, 0)} · Zyklus-Netto > 0 · min. ${money(p.minPayout, 0)} · max. ${Math.round(p.maxPayoutPct * 100)} % des Gewinns bis ${money(p.maxPayout, 0)} · Split ${Math.round(p.profitSplit * 100)}/${Math.round((1 - p.profitSplit) * 100)} · max. ${p.maxPayouts}, danach Live (nicht simuliert)`)}
          {row("Quelle", <span className="break-all text-[11px]">{p.source}</span>)}
        </dl>
      </Card>
      <Card title="Hinweise, Annahmen und Grenzen dieses Laufs" testid="lf-notes">
        <ul className="list-disc space-y-1 pl-4 text-[12px] text-[var(--fg)]">
          {run.notes.map((n, k) => <li key={k}>{n}</li>)}
        </ul>
        <p className="mt-2 text-[11px] text-[var(--fg-dim)]">Vollständig mit Quellen und offenen Regelfragen: {run.rulesDoc}</p>
      </Card>
    </div>
  );
}
