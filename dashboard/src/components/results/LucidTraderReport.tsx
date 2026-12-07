// Ergebnisseite „LucidFlex Intelligent Trader V1“ (docs/LUCIDFLEX_INTELLIGENT_TRADER.md): Konto | Zeit bis Bestehen | Auszahlungen | Risiko | Konto-Replay |
// Audit | Verzögerung | Vergleich | Regeln. Historische Simulation auf NY POC V1 (unverändert). Überlappende Startdaten → keine Erfolgswahrscheinlichkeit.
// Nur Simulation – keine Orders, keine Verbindung zu Lucid, keine Live-Controls.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { MODE_LABEL, POLICY_LABEL, STATUS_TONE, aggOf, answers, calendarCells, cifAt, compareRows, jumpsOf, knownAt, pct, traderApi, weekBins,
  type TrAccount, type TrAgg, type TrPct, type TrRun, type TrSim } from "@/lib/traderApi";
import { Card, Chip, Seg, Table, Tile } from "./LucidFlexReport";
import { C, Chart, barsOption, cifOption, delayOption, equityOption, histOption } from "./LucidTraderCharts";

export type LtTab = "account" | "pass" | "payout" | "risk" | "replay" | "audit" | "delay" | "compare" | "rules";
export const LT_TABS: { key: LtTab; label: string }[] = [
  { key: "account", label: "Konto" }, { key: "pass", label: "Zeit bis Bestehen" }, { key: "payout", label: "Auszahlungen" }, { key: "risk", label: "Risiko" },
  { key: "replay", label: "Konto-Replay" }, { key: "audit", label: "Audit" }, { key: "delay", label: "Verzögerung" }, { key: "compare", label: "Vergleich" }, { key: "rules", label: "Regeln" },
];
export interface LtState { tab: LtTab; scenario: string; mode: string; start: string | null; payout: string; step: number | null; x: "" | "single" | "rebuy" }
type On = (p: Partial<LtState>) => void;

const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");
const deDay = (d: string | null | undefined) => (d ? d.split("-").reverse().join(".") : "–");
const n0 = (v: number | null | undefined) => (v == null ? "–" : Math.round(v).toLocaleString("de-DE"));
const n1 = (v: number | null | undefined) => (v == null ? "–" : v.toLocaleString("de-DE", { maximumFractionDigits: 1 }));
const usd = (v: number | null | undefined) => (v == null ? "–" : money(v));
const sgn = (v: number) => <span className={tone(v)}>{v > 0 ? "+" : ""}{money(v)}</span>;
const pctRow = (label: string, p: TrPct) => [label, String(p.n), n1(p.min), n1(p.p10), n1(p.p25), <b key="m" className="text-[var(--fg)]">{n1(p.median)}</b>, n1(p.p75), n1(p.p90), n1(p.max)];

export function LucidTraderReport({ runId, state, onState, onBack, onChartReplay }: { runId: string; state: LtState; onState: On; onBack: () => void; onChartReplay: (src: string, tradeId: number) => void }) {
  const [run, setRun] = useState<TrRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setRun(null); setErr(null);
    traderApi.run(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId]);
  if (err) return <Frame onBack={onBack}><p className="text-[13px] text-[var(--red)]" role="alert">{err}</p></Frame>;
  if (!run) return <Frame onBack={onBack}><div className="h-[460px] animate-pulse rounded-lg bg-[var(--panel)]" /></Frame>;
  const st: LtState = {
    ...state,
    scenario: run.scenarios.some((s) => s.key === state.scenario) ? state.scenario : "A-R0-3",
    mode: run.modes.includes(state.mode) ? state.mode : run.mainMode,
  };
  const p = run.profile;
  return (
    <Frame onBack={onBack}>
      <header className="flex flex-wrap items-center gap-x-3 gap-y-1.5 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="lt-head">
        <span className="text-[16px] font-semibold text-[var(--fg)]">{p.name} · Intelligent Trader V1</span>
        <Chip>NY POC V1 unverändert · {run.days} Handelstage {deDay(run.from)} – {deDay(run.to)}</Chip>
        <Chip>{run.scenarios.length} vorab festgelegte Szenarien · {(run.aggregates.reduce((s, a) => s + a.starts, 0)).toLocaleString("de-DE")} Konten · {(run.monteCarlo.reduce((s, m) => s + m.paths, 0)).toLocaleString("de-DE")} MC-Pfade</Chip>
        <Chip title="Reproduktion des Laufs lucid-20261207-000539 und Paritätsprüfung der neuen Engine">
          Reproduktion {run.repro.filter((r) => r.match).length}/{run.repro.length} · Parität {run.engineParityMismatches === 0 ? "✓" : `${run.engineParityMismatches} Abw.`}</Chip>
        <Chip tone="gold">Startdaten überlappen – keine Erfolgswahrscheinlichkeit</Chip>
        <span className="ml-auto rounded-full border border-[var(--line-2)] px-2.5 py-0.5 text-[11px] text-[var(--fg-dim)]" data-testid="lt-safety">Nur Simulation · keine Orders · keine Verbindung zum Lucid-Konto</span>
      </header>
      <nav role="tablist" className="flex flex-wrap gap-1" data-testid="lt-tabs">
        {LT_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={st.tab === t.key} onClick={() => onState({ tab: t.key })} data-testid={`lt-tab-${t.key}`}
            className={cn("h-8 rounded-md px-3.5 text-[13px] transition-colors duration-150", st.tab === t.key ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)] ring-1 ring-[var(--cyan)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </nav>
      {["account", "pass", "replay"].includes(st.tab) && <KeyBar run={run} st={st} onState={onState} />}
      <div key={st.tab} className="report-fade space-y-3">
        {st.tab === "account" && <AccountView run={run} st={st} onState={onState} />}
        {st.tab === "pass" && <PassView run={run} st={st} onState={onState} />}
        {st.tab === "payout" && <PayoutView run={run} st={st} onState={onState} />}
        {st.tab === "risk" && <RiskView run={run} />}
        {st.tab === "replay" && <ReplayView run={run} st={st} onState={onState} onChartReplay={onChartReplay} />}
        {st.tab === "audit" && <AuditView run={run} />}
        {st.tab === "delay" && <DelayView run={run} />}
        {st.tab === "compare" && <CompareView run={run} st={st} onState={onState} />}
        {st.tab === "rules" && <RulesView run={run} />}
      </div>
    </Frame>
  );
}

function Frame({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-3" data-testid="lt-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="lt-back">← Alle Ergebnisse</button>
      {children}
    </div>
  );
}

function KeyBar({ run, st, onState }: { run: TrRun; st: LtState; onState: On }) {
  const groups = [
    { label: "R0 fest", keys: run.scenarios.filter((s) => s.risk === "R0" && s.consistency === "C0") },
    { label: "Consistency", keys: run.scenarios.filter((s) => s.consistency !== "C0") },
    { label: "Risikomodell", keys: run.scenarios.filter((s) => s.risk !== "R0") },
  ];
  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2" data-testid="lt-keybar">
      <label className="flex items-center gap-1.5 text-[11px] text-[var(--fg-faint)]">Szenario
        <select value={st.scenario} onChange={(e) => onState({ scenario: e.target.value, start: null, step: null })} data-testid="lt-scenario"
          className="h-7 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]">
          {groups.map((g) => <optgroup key={g.label} label={g.label}>{g.keys.map((s) => <option key={s.key} value={s.key}>{run.labels[s.key] ?? s.key}</option>)}</optgroup>)}
        </select>
      </label>
      <Seg label="Offene Verluste" value={st.mode} onChange={(v) => onState({ mode: v, step: null })} opts={run.modes.map((m) => ({ key: m, label: MODE_LABEL[m] ?? m }))} testid="lt-mode" />
      <span className="text-[11px] text-[var(--fg-faint)]">Hauptannahme: {MODE_LABEL[run.mainMode]}</span>
    </div>
  );
}

function useSims(runId: string, scenario: string, mode: string) {
  const [sims, setSims] = useState<TrSim[] | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setSims(null);
    traderApi.sims(runId, { scenario, mode }, ac.signal).then(setSims).catch(() => !ac.signal.aborted && setSims([]));
    return () => ac.abort();
  }, [runId, scenario, mode]);
  return sims;
}
function useAccount(runId: string, st: LtState) {
  const [acc, setAcc] = useState<TrAccount | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setAcc(null); setErr(null);
    traderApi.account(runId, { scenario: st.scenario, mode: st.mode, start: st.x ? null : st.start, payout: st.payout, single: st.x !== "", rebuy: st.x === "rebuy" }, ac.signal)
      .then(setAcc).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId, st.scenario, st.mode, st.start, st.payout, st.x]);
  return { acc, err };
}

// ------------------------------------------------------------------ 18.1 Konto
function StartPicker({ sims, st, onState }: { sims: TrSim[] | null; st: LtState; onState: On }) {
  return (
    <div className="flex flex-wrap items-center gap-2">
      <Seg label="Konto" value={st.x} onChange={(v) => onState({ x: v, step: null })} opts={[{ key: "", label: "ein Startdatum" }, { key: "single", label: "ein durchgehendes Konto" }, { key: "rebuy", label: "mit Neukauf" }]} testid="lt-x" />
      {st.x === "" && (
        <label className="flex items-center gap-1.5 text-[11px] text-[var(--fg-faint)]">Start
          <select value={st.start ?? ""} onChange={(e) => onState({ start: e.target.value || null, step: null })} data-testid="lt-start"
            className="h-7 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]">
            <option value="">{sims?.[0] ? `${deDay(sims[0].start)} (erster Tag)` : "erster Tag"}</option>
            {(sims ?? []).map((s) => <option key={s.start} value={s.start}>{deDay(s.start)} · {s.evalStatus}{s.calDays ? ` in ${s.calDays} KT` : ""}{s.payouts ? ` · ${s.payouts} Ausz.` : ""}</option>)}
          </select>
        </label>
      )}
    </div>
  );
}

function AccountView({ run, st, onState }: { run: TrRun; st: LtState; onState: On }) {
  const sims = useSims(run.runId, st.scenario, st.mode);
  const { acc, err } = useAccount(run.runId, st);
  const days = useMemo(() => acc?.accounts.flatMap((a) => a.days) ?? [], [acc]);
  const opt = useMemo(() => (acc ? equityOption(acc.profile, days, days.length, null) : null), [acc, days]);
  const last = days[days.length - 1];
  const r = acc?.accounts[acc.accounts.length - 1];
  return (
    <>
      <Card title="Kontoverlauf" right={<StartPicker sims={sims} st={st} onState={onState} />} testid="lt-account">
        {err && <p className="text-[12px] text-[var(--red)]" role="alert">{err}</p>}
        {!acc || !opt ? <div className="h-[440px] animate-pulse rounded bg-[var(--bg-2)]" /> : (
          <>
            <div className="mb-2 grid grid-cols-2 gap-2 md:grid-cols-4 xl:grid-cols-8" data-testid="lt-account-tiles">
              <Tile label="Status" value={<span style={{ color: STATUS_TONE[last?.status ?? ""] ?? C.dim }} className="text-[13px]">{last?.status ?? "–"}</span>} sub={r ? `Evaluation ${r.evalStatus} · Funded ${r.fundedStatus}` : undefined} />
              <Tile label="Kontostand" value={usd(last?.balance)} sub={last ? <>Gewinn {sgn(last.balance - acc.profile.startBalance)}</> : undefined} />
              <Tile label="Abstand zur MLL" value={usd(last ? last.balance - last.mll : null)} cls={last && last.balance - last.mll < 500 ? "text-[var(--red)]" : undefined} sub={`MLL ${usd(last?.mll)}`} />
              <Tile label="Daily Loss Limit" value={usd(last?.dllLevel)} sub="Soft Breach · Tag gesperrt" />
              <Tile label="Consistency" value={last?.consistencyPct != null ? `${n1(last.consistencyPct)} %` : "–"} sub={`erforderlich ${usd(last?.required)}`} />
              <Tile label="Handelstage" value={String(r?.evalTradingDays ?? "–")} sub={r?.passDay ? `bestanden ${deDay(r.passDay)}` : "Evaluation"} />
              <Tile label="Auszahlungen" value={String(acc.accounts.reduce((s, a) => s + a.payouts.length, 0))} cls="text-[var(--key)]" sub={`Trader ${usd(acc.accounts.reduce((s, a) => s + a.payoutTrader, 0))}`} />
              <Tile label="Max. Drawdown" value={usd(Math.max(...acc.accounts.map((a) => a.maxDdEval)))} sub="Evaluation, EOD-Hoch → Tief" />
            </div>
            <Chart option={opt} height={440} testid="lt-equity" label="Kontostand mit Max Loss Limit, Daily Loss Limit, Ziel, Auszahlungen und Verletzungen" />
            {acc.single && (
              <Table testid="lt-single-table" head={["Konto", "Start", "Evaluation", "bestanden", "Funded", "Ende", "Auszahlungen", "Trader-Anteil", "Grund"]}
                rows={acc.single.accounts.map((a) => [`#${a.no}`, deDay(a.start), a.evalStatus, deDay(a.passDay), a.fundedStatus, deDay(a.end), String(a.payouts), usd(a.trader), a.endReason])} />
            )}
          </>
        )}
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ 18.2 Zeit bis Bestehen
function PassView({ run, st, onState }: { run: TrRun; st: LtState; onState: On }) {
  const a = aggOf(run, st);
  const sims = useSims(run.runId, st.scenario, st.mode);
  const hist = useMemo(() => (sims && sims.length ? histOption(weekBins(sims)) : null), [sims]);
  const cif = useMemo(() => (a ? cifOption(a.cifCal, 200) : null), [a]);
  const compare = useMemo(() => barsOption(run.aggregates.filter((x) => x.mode === st.mode).map((x) => ({ label: run.labels[x.key] ?? x.key, value: x.cal.median, color: x.key === st.scenario ? C.gold : C.balance })), "Kalendertage (Median)"), [run, st.mode, st.scenario]);
  if (!a) return <p className="text-[13px] text-[var(--fg-dim)]">Kein Szenario.</p>;
  const c14 = cifAt(a.cifCal, 14);
  const buckets = ["≤ 3 BT", "≤ 5 BT", "≤ 7 BT", "≤ 10 BT", "≤ 14 KT", "≤ 15 BT", "≤ 20 BT", "≤ 30 BT", "≤ 60 BT"];
  return (
    <>
      <div className="grid grid-cols-2 gap-2 md:grid-cols-3 xl:grid-cols-6" data-testid="lt-pass-tiles">
        <Tile label="In ≤ 14 Kalendertagen bestanden" value={<span className="text-[var(--gold)]">{a.within14Cal} / {a.observable14}</span>} sub={`beobachtbare Starts · kumuliert ${(c14.pass * 100).toFixed(1)} %`} />
        <Tile label="Bestanden gesamt" value={String(a.passed)} cls="text-[var(--key)]" sub={`von ${a.starts} Starts`} />
        <Tile label="Verloren" value={String(a.failed)} cls={a.failed ? "text-[var(--red)]" : undefined} sub={`sicher ${a.failedSure} · möglich ${a.failedPossible}`} />
        <Tile label="Unentschieden (Datenende)" value={String(a.incomplete)} sub="zensiert, nicht weggelassen" />
        <Tile label="Median bis bestanden" value={`${n1(a.cal.median)} KT`} sub={`${n1(a.exch.median)} Börsentage · ${n1(a.trading.median)} Handelstage`} />
        <Tile label="P90 bis bestanden" value={`${n1(a.cal.p90)} KT`} sub={`P10 ${n1(a.cal.p10)} KT`} />
      </div>
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Verteilung: Kalendertage bis bestanden (Wochenklassen)" testid="lt-hist">{hist && <Chart option={hist} height={250} label="Histogramm der Kalendertage bis bestanden" />}</Card>
        <Card title="Kumuliert bestanden / verloren (Zensierung am Datenende)" testid="lt-cif">{cif && <Chart option={cif} height={250} label="Kumulierte Inzidenz bestanden und verloren" />}</Card>
      </div>
      <Card title="Anteile je Zeitgrenze" right={<span className="text-[11px] text-[var(--fg-dim)]">BT = Börsentage ab Start · KT = Kalendertage · Nenner = beobachtbare Starts</span>} testid="lt-buckets">
        <Table head={["Grenze", ...buckets, "später", "verloren", "unentschieden"]}
          rows={[["bestanden", ...buckets.map((b) => <span key={b} title={`${a.within[b]} von ${a.within[`${b} beobachtbar`]} beobachtbaren Starts`}>{a.within[b]} <span className="text-[var(--fg-faint)]">/ {a.within[`${b} beobachtbar`]}</span></span>), String(a.within["später"]), String(a.within["verloren"]), String(a.within["nicht entschieden"])]]} />
      </Card>
      <Card title="Perzentile (bestandene Konten)" testid="lt-pct">
        <Table head={["Messung", "n", "Min", "P10", "P25", "Median", "P75", "P90", "Max"]}
          rows={[pctRow("A · Börsentage ab Start", a.exch), pctRow("B · Börsentage ab erstem Trade", a.fromFirst), pctRow("C · Handelstage (mit Trade)", a.trading), pctRow("D · Kalendertage ab Start", a.cal)]} />
      </Card>
      <div className="grid gap-3 xl:grid-cols-[minmax(0,1.2fr)_minmax(0,1fr)]">
        <Card title="Startkalender – Klick öffnet das Konto" right={<Legend items={[["≤ 14 KT", C.green], ["bestanden", C.balance], ["verloren", C.red], ["unentschieden", C.gray]]} />} testid="lt-calendar">
          <Calendar sims={sims} onPick={(s) => onState({ tab: "account", start: s, x: "", step: null })} />
        </Card>
        <Card title="Risikomodelle: Median Kalendertage bis bestanden" testid="lt-risk-compare"><Chart option={compare} height={Math.max(260, run.scenarios.length * 18 + 40)} label="Median Kalendertage je Szenario" /></Card>
      </div>
    </>
  );
}

function Legend({ items }: { items: [string, string][] }) {
  return <span className="flex flex-wrap items-center gap-2 text-[11px] text-[var(--fg-dim)]">{items.map(([l, c]) => <span key={l} className="inline-flex items-center gap-1"><i className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: c }} />{l}</span>)}</span>;
}

function Calendar({ sims, onPick }: { sims: TrSim[] | null; onPick: (start: string) => void }) {
  if (!sims) return <div className="h-[140px] animate-pulse rounded bg-[var(--bg-2)]" />;
  const cells = calendarCells(sims);
  const weeks = Math.max(...cells.map((c) => c.week)) + 1;
  const color = (s: TrSim) => (s.evalStatus === "verloren" ? C.red : s.evalStatus === "bestanden" ? (s.calDays != null && s.calDays <= 14 ? C.green : C.balance) : C.gray);
  const op = (s: TrSim) => (s.evalStatus === "bestanden" && s.calDays != null ? Math.max(0.35, 1 - s.calDays / 300) : 0.8);
  return (
    <div className="overflow-x-auto" data-testid="lt-calendar-grid">
      <div className="grid gap-[2px]" style={{ gridTemplateColumns: `28px repeat(${weeks}, 12px)`, gridTemplateRows: "repeat(5, 12px)" }}>
        {["Mo", "Di", "Mi", "Do", "Fr"].map((d, i) => <span key={d} className="text-[9px] leading-[12px] text-[var(--fg-faint)]" style={{ gridColumn: 1, gridRow: i + 1 }}>{d}</span>)}
        {cells.map((c, i) => c.dow < 5 && (
          <button key={c.start} title={`${deDay(c.start)} · ${sims[i].evalStatus}${sims[i].calDays ? ` in ${sims[i].calDays} KT` : ""}`} onClick={() => onPick(c.start)}
            data-testid={`lt-cal-${c.start}`} className="h-3 w-3 rounded-[2px] transition-transform hover:scale-125"
            style={{ gridColumn: c.week + 2, gridRow: c.dow + 1, background: color(sims[i]), opacity: op(sims[i]) }} />
        ))}
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ 18.3 Auszahlungen
function PayoutView({ run, st, onState }: { run: TrRun; st: LtState; onState: On }) {
  const keys = [...new Set(run.payouts.map((p) => p.key))];
  const key = keys.includes(st.scenario) ? st.scenario : keys[0];
  const rows = run.payouts.filter((p) => p.key === key);
  const bars = useMemo(() => barsOption(rows.map((p) => ({ label: POLICY_LABEL[p.policy] ?? p.policy, value: p.firstFromStartCal.median, color: C.green })), "Kalendertage bis 1. Auszahlung (Median, ab Evaluationsstart)"), [rows]);
  const singles = run.singles.filter((s) => s.mode === run.mainMode);
  return (
    <>
      <Card title="Auszahlungspolitik" right={<Seg label="Szenario" value={key} onChange={(v) => onState({ scenario: v })} opts={keys.map((k) => ({ key: k, label: run.labels[k]?.replace("NY POC ", "") ?? k }))} testid="lt-pay-key" />} testid="lt-payout">
        <Table head={["Politik", "Funded", "mit Auszahlung", "Auszahlungen*", "Ø je Auszahlung", "Median", "Ø Trader je Funded", "1. Auszahlung ab Start (Median KT)", "ab Funded (Median BT)", "Verlust vor", "Verlust nach", "Ø Puffer danach", "min. Puffer", "5 Auszahlungen"]}
          rows={rows.map((p) => [POLICY_LABEL[p.policy] ?? p.policy, String(p.fundedStarted), String(p.withPayout), String(p.payoutsTotal), usd(p.avgPerPayout), usd(p.medianPerPayout), usd(p.avgTraderPerFunded),
            n1(p.firstFromStartCal.median), n1(p.firstFromFundedExch.median), String(p.lostBefore), <span key="la" className={p.lostAfter ? "text-[var(--red)]" : ""}>{p.lostAfter}</span>, usd(p.avgBufferAfter), usd(p.minBufferAfter), String(p.live5)])} />
        <p className="mt-1.5 text-[11px] text-[var(--gold)]">* Anzahl über überlappende Startdaten – keine Summe als Einkommen darstellbar. Was ein einzelnes Konto tatsächlich ausgezahlt hätte, steht unten.</p>
        <Chart option={bars} height={170} label="Median Kalendertage bis zur ersten Auszahlung je Politik" />
      </Card>
      <Card title="Ein durchgehendes Konto (erster Handelstag → Datenende, keine freien Neustarts)" testid="lt-single">
        <Table head={["Szenario", "Variante", "Käufe", "Kaufkosten", "Auszahlungen brutto", "Trader-Anteil (90 %)", "Netto-Cashflow", "1. Auszahlung", "Tage bis 1. Auszahlung", "verlorene Konten", "Tage ohne Konto"]}
          rows={singles.map((s) => [run.labels[s.key] ?? s.key, s.rebuy ? "mit Neukauf" : "ohne Neukauf", String(s.purchases), s.purchaseCost == null ? "nicht eingetragen" : usd(s.purchaseCost), usd(s.grossTotal), usd(s.traderTotal),
            s.netCashflow == null ? "– (Kaufpreis fehlt)" : sgn(s.netCashflow), deDay(s.firstPayoutDay), n0(s.daysToFirstPayout), String(s.lostAccounts), String(s.daysWithoutAccount)])}
          onRow={(i) => onState({ tab: "account", scenario: singles[i].key, x: singles[i].rebuy ? "rebuy" : "single", step: null })} />
        <p className="mt-1.5 text-[11px] text-[var(--fg-dim)]">{run.challengeCostNote ?? ""} Klick öffnet den Kontoverlauf.</p>
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ 18.4 Risiko
function RiskView({ run }: { run: TrRun }) {
  const m = run.mainMode;
  const ags = run.aggregates.filter((a) => a.mode === m);
  const dd = useMemo(() => barsOption(ags.map((a) => ({ label: run.labels[a.key] ?? a.key, value: a.maxDdMax, color: a.maxDdMax >= 2000 ? C.red : a.maxDdMax >= 1200 ? C.gold : C.balance })), "USD (größter Drawdown)", { value: 2000, label: "MLL 2.000" }), [run, ags]);
  const stressKeys = [...new Set(run.stress.map((s) => s.key))];
  return (
    <>
      <div className="grid gap-3 xl:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]">
        <Card title="Größter Drawdown je Szenario (EOD-Hoch → Tagestief)" testid="lt-dd"><Chart option={dd} height={Math.max(280, ags.length * 18 + 40)} label="Größter Drawdown je Szenario" /></Card>
        <Card title={`Regelereignisse (${MODE_LABEL[m]})`} testid="lt-risk-table">
          <Table sticky head={["Szenario", "DLL-Treffer", "MLL-Verluste", "Eval verloren", "sicher", "möglich", "Funded verloren", "Median DD"]}
            rows={ags.map((a) => [run.labels[a.key] ?? a.key, String(a.dllEvents), <span key="m" className={a.mllEvents ? "text-[var(--red)]" : ""}>{a.mllEvents}</span>, String(a.failed), String(a.failedSure), String(a.failedPossible), String(a.fundedLost), usd(a.maxDdMedian)])} />
        </Card>
      </div>
      <Card title="Stresstests (gleiche Signale; Neusimulation vs. reine Kosten auf identischen Trades)" testid="lt-stress">
        {stressKeys.map((k) => (
          <div key={k} className="mb-3">
            <div className="mb-1 text-[12px] font-semibold text-[var(--fg)]">{run.labels[k] ?? k}</div>
            <Table head={["Art", "Stress", "Trades", "Netto 1 MNQ", "bestanden", "≤ 14 KT", "verloren", "unentsch.", "Median KT", "mit Auszahlung", "Ø Trader je Funded"]}
              rows={run.stress.filter((s) => s.key === k).map((s) => [s.kind, s.label, String(s.trades), usd(s.listNet1), String(s.passed), String(s.within14), <span key="f" className={s.failed ? "text-[var(--red)]" : ""}>{s.failed}</span>, String(s.incomplete), n1(s.medianCal), String(s.withPayout), usd(s.avgTrader)])} />
          </div>
        ))}
      </Card>
      <Card title="Monte Carlo (10.000 Pfade je Methode · modellabhängig)" testid="lt-mc">
        <Table head={["Szenario", "Methode", "Pfade", "bestanden", "≤ 10 BT (≈14 KT)", "DLL je Pfad", "MLL Eval", "MLL Funded", "Verlust nach Ausz.", "mit Auszahlung", "DD Median", "DD P95", "DD P99", "1. Ausz. Median BT", "Ø Trader"]}
          rows={run.monteCarlo.map((x) => [run.labels[x.key] ?? x.key, x.method, x.paths.toLocaleString("de-DE"), `${n1(x.passShare)} %`, `${n1(x.within10Share)} %`, `${n1(x.dllShare)} %`,
            <span key="e" className={x.mllEvalShare ? "text-[var(--red)]" : ""}>{n1(x.mllEvalShare)} %</span>, `${n1(x.mllFundedShare)} %`, `${n1(x.lostAfterPayoutShare)} %`, `${n1(x.payoutShare)} %`, usd(x.ddMedian), usd(x.ddP95), usd(x.ddP99), n1(x.firstPayoutMedian), usd(x.avgTrader)])} />
        <p className="mt-1.5 text-[11px] text-[var(--gold)]">Ziehungen aus einer einzigen Historie (142 Trades): bekannte Tage werden neu gemischt, keine neuen Marktphasen. Kein Prognosewert.</p>
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ 18.5 Konto-Replay
function ReplayView({ run, st, onState, onChartReplay }: { run: TrRun; st: LtState; onState: On; onChartReplay: (src: string, tradeId: number) => void }) {
  const sims = useSims(run.runId, st.scenario, st.mode);
  const { acc, err } = useAccount(run.runId, st);
  const events = useMemo(() => acc?.accounts.flatMap((a) => a.events) ?? [], [acc]);
  const days = useMemo(() => acc?.accounts.flatMap((a) => a.days) ?? [], [acc]);
  const jumps = useMemo(() => jumpsOf(events), [events]);
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState(1);
  const idx = Math.max(0, Math.min(events.length - 1, st.step ?? 0));
  const k = events.length ? knownAt(events, idx) : null;
  // nur abgeschlossene Tage zeigen (Tagesschlusswerte des laufenden Tages wären Zukunftswissen)
  const known = k ? days.filter((d) => k.knownDays.has(d.day)).length : 0;
  const curDay = k ? days.findIndex((d) => d.day === k.event.day) : null;
  const opt = useMemo(() => (acc ? equityOption(acc.profile, days, known, curDay) : null), [acc, days, known, curDay]);
  useEffect(() => {
    if (!playing || !events.length) return;
    const t = setInterval(() => onState({ step: Math.min(events.length - 1, idx + 1) }), 700 / speed);
    if (idx >= events.length - 1) setPlaying(false);
    return () => clearInterval(t);
  }, [playing, speed, idx, events.length, onState]);
  const e = k?.event;
  const trade = e?.tradeId != null ? acc?.trades.find((t) => t.id === e.tradeId) : null;
  return (
    <Card title="Konto-Replay – Schritt für Schritt, nur bis zum gewählten Zeitpunkt bekannt" right={<StartPicker sims={sims} st={st} onState={onState} />} testid="lt-replay">
      {err && <p className="text-[12px] text-[var(--red)]" role="alert">{err}</p>}
      {!acc || !e ? <div className="h-[420px] animate-pulse rounded bg-[var(--bg-2)]" /> : (
        <div className="space-y-2">
          <div className="flex flex-wrap items-center gap-1.5" data-testid="lt-replay-controls">
            <Btn onClick={() => onState({ step: 0 })} label="⏮" title="Anfang" testid="lt-rp-first" />
            <Btn onClick={() => onState({ step: Math.max(0, idx - 1) })} label="◀" title="Schritt zurück" testid="lt-rp-prev" />
            <Btn onClick={() => setPlaying((p) => !p)} label={playing ? "❚❚ Pause" : "▶ Abspielen"} title="Abspielen/Pause" testid="lt-rp-play" active={playing} />
            <Btn onClick={() => onState({ step: Math.min(events.length - 1, idx + 1) })} label="▶" title="Schritt vor" testid="lt-rp-next" />
            <Btn onClick={() => onState({ step: events.length - 1 })} label="⏭" title="Ende" testid="lt-rp-last" />
            <Seg label="Tempo" value={speed} onChange={setSpeed} opts={[1, 2, 4, 8].map((v) => ({ key: v, label: `${v}×` }))} testid="lt-rp-speed" />
            <span className="mono ml-1 text-[11px] text-[var(--fg-dim)]" data-testid="lt-rp-pos">Schritt {idx + 1} / {events.length}</span>
            <input type="range" min={0} max={events.length - 1} value={idx} onChange={(x) => onState({ step: Number(x.target.value) })} className="ml-2 min-w-[160px] flex-1 accent-[var(--cyan)]" aria-label="Replay-Position" data-testid="lt-rp-slider" />
          </div>
          <div className="flex flex-wrap gap-1" data-testid="lt-rp-jumps">
            {jumps.map((j) => (
              <button key={j.key} onClick={() => { setPlaying(false); onState({ step: j.idx }); }} data-testid={`lt-jump-${j.key}`}
                className={cn("h-7 rounded-full border px-2.5 text-[11px] transition-colors", idx === j.idx ? "border-[var(--cyan)] text-[var(--cyan)]" : "border-[var(--line-2)] text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{j.label}</button>
            ))}
          </div>
          <div className="grid gap-3 xl:grid-cols-[minmax(0,1fr)_330px]">
            {opt && <Chart option={opt} height={400} testid="lt-replay-equity" label="Kontoverlauf bis zum gewählten Zeitpunkt" />}
            <div className="space-y-2 rounded-lg border border-[var(--line)] bg-[var(--bg-2)] p-2.5 text-[12px]" data-testid="lt-rp-panel">
              <div className="flex items-center gap-2">
                <span className="mono text-[var(--fg-dim)]">{deDay(e.day)} {e.kind === "Tagesende" ? "Tagesende" : e.at.slice(11, 16) + " UTC"}</span>
                <span className="ml-auto rounded-full px-2 py-0.5 text-[10px] font-semibold" style={{ color: STATUS_TONE[e.status] ?? C.dim, border: `1px solid ${STATUS_TONE[e.status] ?? C.dim}` }} data-testid="lt-rp-status">{e.status}</span>
              </div>
              <div className="text-[13px] font-semibold text-[var(--fg)]">{e.phase} · {e.kind}</div>
              <p className="text-[var(--fg-dim)]">{e.reason}</p>
              <dl className="grid grid-cols-[1fr_auto] gap-x-3 gap-y-0.5">
                <dt className="text-[var(--fg-dim)]">Kontostand</dt><dd className="mono text-right">{usd(e.balance)}</dd>
                <dt className="text-[var(--fg-dim)]">Gewinn</dt><dd className="mono text-right">{sgn(e.profit)}</dd>
                <dt className="text-[var(--fg-dim)]">Tages-PnL</dt><dd className="mono text-right">{sgn(e.dayPnl)}</dd>
                <dt className="text-[var(--fg-dim)]">MLL · Abstand</dt><dd className="mono text-right"><span className="text-[var(--red)]">{usd(e.mll)}</span> · {usd(e.buffer)}</dd>
                <dt className="text-[var(--fg-dim)]">DLL</dt><dd className="mono text-right text-[var(--gold)]">{usd(e.dllLevel)}</dd>
                <dt className="text-[var(--fg-dim)]">Bester Tag · Consistency</dt><dd className="mono text-right">{usd(e.bestDay)} · {e.consistencyPct != null ? `${n1(e.consistencyPct)} %` : "–"}</dd>
                <dt className="text-[var(--fg-dim)]">Erforderlich</dt><dd className="mono text-right text-[var(--gold)]">{usd(e.required)}</dd>
                <dt className="text-[var(--fg-dim)]">Handelstage · Gewinntage</dt><dd className="mono text-right">{e.tradingDays} · {e.winDays}</dd>
                {e.phase === "Funded" && <><dt className="text-[var(--fg-dim)]">Qualifizierende Tage</dt><dd className="mono text-right">{e.qualDays} / 5</dd></>}
                {e.tradeId != null && <>
                  <dt className="text-[var(--fg-dim)]">Trade</dt><dd className="mono text-right">#{e.tradeId} {e.long ? "Long" : "Short"} {e.qty} MNQ</dd>
                  <dt className="text-[var(--fg-dim)]">Einstieg · Stop · Ziel</dt><dd className="mono text-right">{n1(e.entry)} · {n1(e.stop)} · {n1(e.target)}</dd>
                  {e.exit != null && <><dt className="text-[var(--fg-dim)]">{e.kind === "Ausstieg" ? "Ausstieg · Netto" : "Ausstieg · Kontoänderung"}</dt><dd className="mono text-right">{n1(e.exit)} · {e.net != null ? sgn(e.net) : "–"}</dd></>}
                  {e.riskUsd != null && <><dt className="text-[var(--fg-dim)]">Geplantes Risiko</dt><dd className="mono text-right">{usd(e.riskUsd)}</dd></>}
                </>}
              </dl>
              {trade && (
                <button onClick={() => onChartReplay(acc.sourceRun, trade.id)} data-testid="lt-rp-chart" title="1m/5m, POC, VWAP, Delta, Entry/Stop/Ziel/Ausstieg" className="h-8 w-full rounded-md border border-[var(--cyan)] text-[12px] text-[var(--cyan)]">
                  Chart-Replay dieses Trades →</button>
              )}
            </div>
          </div>
        </div>
      )}
    </Card>
  );
}
function Btn({ onClick, label, title, testid, active }: { onClick: () => void; label: string; title: string; testid: string; active?: boolean }) {
  return <button onClick={onClick} title={title} aria-label={title} data-testid={testid}
    className={cn("h-7 rounded-md border px-2.5 text-[12px] transition-colors", active ? "border-[var(--cyan)] text-[var(--cyan)]" : "border-[var(--line-2)] text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{label}</button>;
}

// ------------------------------------------------------------------ Audit
function AuditView({ run }: { run: TrRun }) {
  return (
    <>
      <Card title="Reproduktion lucid-20261207-000539 (alte Engine) · Paritätsprüfung der neuen Engine" testid="lt-repro"
        right={<span className={cn("text-[12px]", run.engineParityMismatches ? "text-[var(--red)]" : "text-[var(--key)]")}>Parität: {run.engineParityMismatches} Abweichungen bei {run.repro.length * run.days} Konten</span>}>
        <Table head={["Variante", "MNQ", "Modus", "alt bestanden", "alt verloren", "alt unvollst.", "neu bestanden", "neu verloren", "neu unvollst.", "gleich"]}
          rows={run.repro.map((r) => [r.variant, String(r.micros), r.mode, String(r.oldPassed), String(r.oldFailed), String(r.oldIncomplete), String(r.newPassed), String(r.newFailed), String(r.newIncomplete),
            <span key="m" className={r.match ? "text-[var(--key)]" : "text-[var(--red)]"}>{r.match ? "✓" : "✕"}</span>])} sticky />
      </Card>
      <Card title="Verluste je Verlustmodus (R0 · A/B · 1–5 MNQ)" testid="lt-audit-modes">
        <Table head={["Szenario", "Modus", "Eval verloren", "Funded verloren", "sicher", "möglich", "sicher kein Verstoß"]}
          rows={run.audit.map((a) => [run.labels[a.key] ?? a.key, MODE_LABEL[a.mode] ?? "Altwert-MAE", String(a.failed), String(a.fundedLost), String(a.sure), String(a.possible), String(a.none)])} sticky />
      </Card>
      <Card title="Einzelfälle: Evaluation-Verluste des Altlaufs (gruppiert nach auslösendem Trade)" testid="lt-audit-cases">
        <div className="space-y-2">
          {run.auditBreaches.map((b, i) => (
            <div key={i} className="rounded-lg border border-[var(--line)] bg-[var(--bg-2)] p-2.5 text-[12px]" data-testid="lt-audit-case">
              <div className="flex flex-wrap items-center gap-2">
                <b className="text-[var(--fg)]">{b.account.split("·")[0]} · {deDay(b.day)} · Trade #{b.tradeId}</b>
                <Chip>{b.starts} Startdaten (ab {deDay(b.start)})</Chip>
                <span className="ml-auto font-semibold" style={{ color: b.newCertainty.startsWith("sicher (") ? C.red : b.newCertainty.startsWith("möglich") ? C.gold : C.green }}>{b.newCertainty}</span>
              </div>
              <div className="mono mt-1 grid grid-cols-2 gap-x-4 gap-y-0.5 text-[11px] md:grid-cols-4">
                <span>Kontostand vorher {usd(b.balanceBefore)}</span><span>Tagesbeginn {usd(b.dayStart)}</span><span>Tages-PnL vorher {usd(b.dayPnlBefore)}</span><span>höchster EOD {usd(b.highEod)}</span>
                <span className="text-[var(--red)]">MLL {usd(b.mllLevel)}</span><span className="text-[var(--gold)]">DLL {usd(b.dllLevel)}</span><span>{b.side} {b.qty} MNQ · {b.entry} → {b.exit}</span><span>Stop {b.stop} · {b.exitReason}</span>
                <span>realisiert {sgn(b.realizedUsd)}</span><span>offen sicher {usd(b.openSureUsd)}</span><span>offen höchstens {usd(b.openMaxUsd)}</span><span>Alt-MAE {usd(b.oldMaeUsd)}</span>
              </div>
              <p className="mt-1 text-[var(--fg-dim)]">{b.evidence}</p>
              {b.bDay && <p className="mt-0.5 text-[var(--fg)]">{b.bDay}</p>}
            </div>
          ))}
        </div>
      </Card>
      <Card title="Prüfliste: 10 mögliche Fehlerquellen" testid="lt-checks">
        <Table head={["#", "Frage", "Ergebnis", "Begründung"]}
          rows={run.checks.map((c) => [String(c.no), c.title, <span key="r" className={c.ok ? "text-[var(--key)]" : "text-[var(--gold)]"}>{c.result}</span>, <span key="d" className="font-sans text-[var(--fg-dim)]">{c.detail}</span>])} />
      </Card>
      <Card title="Tradelisten" testid="lt-lists">
        <Table head={["Variante", "Slippage", "Trades", "Netto 1 MNQ", "schlechtester Trade", "max. Alt-MAE", "max. offen sicher", "max. offen höchstens", "Alt-MAE > möglich"]}
          rows={run.lists.map((l) => [l.variant, `${l.slip} Tick`, String(l.trades), usd(l.net1), usd(l.worstTrade), usd(l.maxRawMaeUsd), usd(l.maxOpenSureUsd), usd(l.maxOpenMaxUsd), String(l.rawMaeExceedsPossible)])} />
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ Verzögerung & 14-Tage-Fenster
function DelayView({ run }: { run: TrRun }) {
  const m = run.mainMode;
  const ags = run.aggregates.filter((a) => a.mode === m && a.passed > 0);
  const opt = useMemo(() => delayOption(ags.map((a) => ({ label: run.labels[a.key] ?? a.key, cats: a.avgCategoryDays }))), [run, ags]);
  const w = run.windows;
  const ms = ["500", "1000", "1500", "2000", "2500", "3000"];
  return (
    <>
      <Card title="Wohin die Zeit geht – Ø Börsentage je Tagesart bis bestanden" testid="lt-delay">
        <Chart option={opt} height={Math.max(300, ags.length * 22 + 60)} label="Tagesarten bis zum Bestehen je Szenario" />
      </Card>
      <Card title="Meilensteine (Median Börsentage ab Start, alle Starts die ihn erreichen)" testid="lt-milestones">
        <Table sticky head={["Szenario", "1. Trade", "1. Gewinner", ...ms.map((x) => `+${Number(x).toLocaleString("de-DE")}`), "Ø Tage unter Hoch", "Ø ohne Vortagsprofil", "Ø Kosten bis bestanden"]}
          rows={ags.map((a) => [run.labels[a.key] ?? a.key, n1(a.firstTrade.median), n1(a.firstWin.median), ...ms.map((x) => n1(a.milestoneExch[x]?.median)), n1(a.avgBelowPeak), n1(a.avgNoProfileDays), usd(a.avgCostsPassed)])} />
      </Card>
      <Card title="14-Kalendertage-Fenster (A · NY POC V1 · 1 Tick)" testid="lt-windows">
        <div className="mb-2 grid grid-cols-2 gap-2 md:grid-cols-4 xl:grid-cols-7">
          <Tile label="Fenster" value={String(w.windows)} />
          <Tile label="< 3 Gewinntage" value={<span className="text-[var(--red)]">{w.lessThan3WinDays}</span>} sub={`${pct(w.lessThan3WinDays, w.windows)} % – Bestehen unmöglich`} />
          <Tile label="Median Handelstage" value={n1(w.tradedDays.median)} sub={`Signale ${n1(w.signals.median)}`} />
          <Tile label="Median Gewinntage" value={n1(w.winDays.median)} />
          <Tile label="Tatsächlich ≥ Ziel (1/3/5 MNQ)" value={`${w.actualPass1} · ${w.actualPass3} · ${w.actualPass5}`} sub="ohne DLL/MLL" />
          <Tile label="Rückschau-Obergrenze" value={`${w.oracleQ5} · ${w.oracleQ10} · ${w.oracleQ40}`} sub="≤ 5 / 10 / 40 MNQ nötig" cls="text-[var(--gold)]" />
          <Tile label="Median Netto 1 MNQ" value={usd(w.net1.median)} sub={`bester Tag ${usd(w.bestDay1.median)}`} />
        </div>
        <p className="mb-1.5 text-[11px] text-[var(--gold)]">Rückschau-Obergrenze = nur Gewinntage, größte so lange weggelassen bis Consistency hält, Größe nachträglich gewählt. Mit Wissen über die Zukunft – nicht handelbar.</p>
        <Table sticky head={["Start", "Börsentage", "Handelstage", "Signale", "Gewinner", "Gewinntage", "Netto 1 MNQ", "bester Tag", "Consistency", "DD", "nötige MNQ (Rückschau)"]}
          rows={w.rows.map((r) => [deDay(r.start), String(r.exchDays), String(r.tradedDays), String(r.signals), String(r.winners), <span key="w" className={r.winDays < 3 ? "text-[var(--red)]" : ""}>{r.winDays}</span>,
            sgn(r.net1), usd(r.bestDay1), r.consistency != null ? `${n1(r.consistency)} %` : "–", usd(r.dd1), r.qNeeded != null ? String(r.qNeeded) : "–"])} />
      </Card>
    </>
  );
}

// ------------------------------------------------------------------ Vergleich (§19) + Antworten (§20)
function CompareView({ run, st, onState }: { run: TrRun; st: LtState; onState: On }) {
  const rows = compareRows(run, st.mode);
  const singles = run.singles.filter((s) => s.mode === st.mode || (st.mode === "OpenMax" && s.mode === run.mainMode));
  return (
    <>
      <Card title="Vergleichstabelle" right={<Seg label="Offene Verluste" value={st.mode} onChange={(v) => onState({ mode: v })} opts={run.modes.map((m) => ({ key: m, label: MODE_LABEL[m] ?? m }))} testid="lt-cmp-mode" />} testid="lt-compare">
        <Table sticky head={["Strategie", "Risikomodell", "Größe", "Starts", "≤ 14 KT", "bestanden", "verloren", "unentsch.", "Median KT", "max. DD", "DLL", "MLL", "Funded", "mit Ausz.", "Median 1. Ausz. KT", "Ø Trader je Funded", "Verlust nach Ausz."]}
          rows={rows.map((r) => [r.label.split(" · ")[0], r.risk, r.size, String(r.starts), <span key="w" className="text-[var(--gold)]">{r.within14}/{r.observable14}</span>, <span key="p" className="text-[var(--key)]">{r.passed}</span>,
            <span key="f" className={r.failed ? "text-[var(--red)]" : ""}>{r.failed}</span>, String(r.incomplete), n1(r.medianCal), usd(r.maxDd), String(r.dll), String(r.mll), String(r.funded), String(r.withPayout), n1(r.firstPayout), usd(r.avgTrader), String(r.lostAfter)])}
          onRow={(i) => onState({ tab: "pass", scenario: rows[i].key })} />
        <p className="mt-1.5 text-[11px] text-[var(--fg-dim)]">Klick öffnet „Zeit bis Bestehen“. Starts überlappen – Zählungen sind keine Wahrscheinlichkeiten. Szenarien und Parameter wurden vor dem Lauf festgelegt (config/propfirms/lucidflex-intelligent-trader.json).</p>
      </Card>
      <Card title="Ein durchgehendes Konto" testid="lt-compare-single">
        <Table head={["Szenario", "Modus", "Neukauf", "Konten", "verloren", "Trader-Anteil", "Kaufkosten", "Netto-Cashflow", "1. Auszahlung", "Tage bis 1. Ausz.", "Tage ohne Konto"]}
          rows={singles.map((s) => [run.labels[s.key] ?? s.key, MODE_LABEL[s.mode], s.rebuy ? "ja" : "nein", String(s.purchases), String(s.lostAccounts), usd(s.traderTotal), s.purchaseCost == null ? "nicht eingetragen" : usd(s.purchaseCost),
            s.netCashflow == null ? "–" : sgn(s.netCashflow), deDay(s.firstPayoutDay), n0(s.daysToFirstPayout), String(s.daysWithoutAccount)])} />
      </Card>
      <Card title="Antworten (aus den gespeicherten Simulationswerten)" testid="lt-answers">
        <ol className="space-y-1.5 text-[12px]">
          {answers(run).map((x, i) => <li key={i}><b className="text-[var(--fg)]">{i + 1}. {x.q}</b> <span className="text-[var(--fg-dim)]">{x.a}</span></li>)}
        </ol>
      </Card>
    </>
  );
}

function RulesView({ run }: { run: TrRun }) {
  return (
    <Card title="Regeln, Annahmen, Grenzen" testid="lt-rules">
      <ul className="list-disc space-y-1 pl-5 text-[12px] text-[var(--fg-dim)]">
        {run.notes.map((n, i) => <li key={i}>{n}</li>)}
        <li>Konfiguration: {run.configId} – {run.configNote}</li>
        <li>Evaluation Mode: nach jedem Trade Bestehensprüfung; danach keine neuen Einstiege. Ziel ohne Consistency ist kein Bestehen. Keine Risikoerhöhung nach 14 Tagen, kein Abbruch.</li>
        <li>Consistency C1–C4 sperren nur neue Einstiege; laufende Trades behalten ihren Ausstieg. Risikomodelle R1–R4: kein Martingale, kein Nachkaufen, keine Erhöhung nach Verlusten oder nahe am Ziel.</li>
        <li>Nicht dokumentiert bei Lucid und daher als Szenario gerechnet: offene Verluste gegen DLL/MLL (sicher/höchstens/realisiert), DLL-Reset-Zeit, Handelstag-Definition, Automatisierungs-/Microscalping-Regeln (in den gelesenen Artikeln nicht geregelt → nicht modelliert).</li>
        <li>Details: docs/LUCIDFLEX_INTELLIGENT_TRADER.md · docs/LUCIDFLEX_50K_RULES.md</li>
      </ul>
    </Card>
  );
}

export type { TrAgg };
