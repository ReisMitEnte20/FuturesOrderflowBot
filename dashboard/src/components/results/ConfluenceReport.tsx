// Bericht „MNQ Orderflow Confluence Scalper V1" (docs/CONFLUENCE_SCALPER_V1_FREEZE.md): Konten 10–30 MNQ (bestanden UND verloren/festgefahren), Größenvergleich,
// Einstiegsqualität (1 MNQ, Gegenprobe Ziel vor Stop), Bestätigungen A/B/C/D, Journal, Replay ohne Zukunft (1m + 5m, Footprint, Bestätigungs-Panel), Spur T (echte Ticks).
// Nur Anzeige gespeicherter Simulationswerte – keine Orders, keine Live-Steuerung.
import { useEffect, useMemo, useRef, useState } from "react";
import type * as echarts from "echarts";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import type { L21Outcome } from "@/lib/l21Api";
import {
  cs1Api, headCs, sizeRows, probeRows, breakEven, csSizes, aggCs, csNow, stepOf, knownAt, panelLine, PROBE_CATS, PROBE_LABEL, END_LABEL, SKIP_LABEL, KIND_LABEL,
  type CsRun, type CsAccount, type CsJournalRow, type CsSessionDoc, type CsTickDoc, type CsDetail, type CsBar, type CsFpRow, type CsReactionAt, type CsExample,
} from "@/lib/cs1Api";
import { Card, Chip, Seg, Table, Tile } from "./LucidFlexReport";
import { Chart, C } from "./LucidTraderCharts";
import { AccountPanel } from "./Lucid21Report";
import { ReplayBar } from "@/components/chartreplay/ReplayBar";
import { useReplayPlayer } from "@/components/chartreplay/useReplayPlayer";
import { useReplayPrefs } from "@/lib/replayPrefs";
import { liveCandle, inferGrid, clockText } from "@/lib/candleAnim";

export type CsTab = "konto" | "groessen" | "einstieg" | "signale" | "journal" | "replay" | "ticks" | "pruefung";
export const CS_TABS: { key: CsTab; label: string }[] = [
  { key: "konto", label: "Konto" }, { key: "groessen", label: "Größen 10–30" }, { key: "einstieg", label: "Einstiegsqualität" }, { key: "signale", label: "Bestätigungen" },
  { key: "journal", label: "Journal" }, { key: "replay", label: "Replay" }, { key: "ticks", label: "Ticks (Spur T)" }, { key: "pruefung", label: "Prüfung" },
];
export type CsJFilter = "alle" | "gewinner" | "verlierer" | "mehrdeutig" | "ohne";
export interface CsState { tab: CsTab; v: string; x: string; q: number; h: number; start: string | null; day: string | null; replay: string | null; step: number | null;
  sel: string | null; jf: CsJFilter; minute: number; js: "alle" | "London" | "NewYork"; jc: string }
type On = (x: Partial<CsState>) => void;

const KIND_COLOR: Record<string, string> = { A: C.gold, B: C.violet, C: C.balance, D: "#ff8f40" };
const STATE_COLOR: Record<string, string> = { "erfüllt": "text-[var(--key)]", "widerrufen": "text-[var(--red)]", "nicht erfüllt": "text-[var(--fg-dim)]", "nicht auswertbar": "text-[var(--fg-faint)]", offen: "text-[var(--gold)]" };
const tip = { backgroundColor: C.panel, borderColor: C.line2, textStyle: { color: C.fg, fontSize: 11 } };
const ax = { color: C.axis, fontSize: 10, hideOverlap: true };
const HIDDEN = ["-", "-", "-", "-"];
const pct = (n: number, d: number) => (d > 0 ? `${((100 * n) / d).toLocaleString("de-DE", { maximumFractionDigits: 1 })} %` : "–");
const de = (n: number | null | undefined, f = 1) => (n == null ? "–" : n.toLocaleString("de-DE", { maximumFractionDigits: f }));
const sgn = (v: number | null | undefined) => (v == null ? <span>–</span> : <span className={v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : ""}>{v > 0 ? "+" : ""}{money(v)}</span>);
const hm = (t: string | null | undefined) => (t ? new Date(t).toISOString().slice(11, 16) : "–");
const hms = (t: string | null | undefined) => (t ? new Date(t).toISOString().slice(11, 19) : "–");
const dm = (d: string) => d.slice(5).split("-").reverse().join(".");
const nN = (n: number, d: number) => <span>{n}<span className="text-[var(--fg-faint)]"> / {d}</span></span>;

export function ConfluenceReport({ runId, state, onState, onBack }: { runId: string; state: CsState; onState: On; onBack: () => void }) {
  const [run, setRun] = useState<CsRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { const ac = new AbortController(); cs1Api.run(runId, ac.signal).then(setRun).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId]);
  if (err) return <div className="space-y-2"><button onClick={onBack} className="text-[13px] text-[var(--key)]">← Alle Ergebnisse</button><p role="alert" className="text-[var(--red)]">{err}</p></div>;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Lauf …</p>;
  const st = state;
  const hVariants = run.config.variants.filter((v) => v.track === "H");
  const hd = headCs(run, st.v, st.x, st.q, st.h);
  const ql = run.quality.find((q) => q.variant === st.v && q.exit === st.x && q.fill === "main");
  const mc = run.monteCarlo.find((m) => m.variant === st.v && m.exit === st.x && m.qty === st.q && m.h === st.h);
  const test = run.tests.find((t) => t.variant === st.v && t.exit === st.x);
  const edge = (ql?.net ?? 0) > 0 && !!test?.significant;
  return (
    <div className="space-y-3" data-testid="cs1-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="cs1-back">← Alle Ergebnisse</button>
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-[16px] font-semibold text-[var(--fg)]">MNQ Orderflow Confluence Scalper V1 · ein Einstieg</h2>
        <Chip>{run.runId}</Chip><Chip>v{run.version} · Config {run.configHash}</Chip>
        <span data-testid="cs1-verdict" className={cn("rounded-full border px-2.5 py-0.5 text-[12px] font-semibold", edge ? "border-[var(--key)] text-[var(--key)]" : "border-[var(--red)] text-[var(--red)]")}>
          {edge ? "✓ positiver Erwartungswert (Holm)" : "✗ kein Vorteil nach Kosten"}</span>
        <Chip tone="gold">nur Simulation · keine Live-Freigabe</Chip>
      </div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2" data-testid="cs1-keybar">
        <Seg label="Variante" value={st.v} onChange={(v) => onState({ v })} opts={hVariants.map((v) => ({ key: v.key, label: v.key }))} testid="cs1-variant" />
        <Seg label="Ausstieg" value={st.x} onChange={(x) => onState({ x })} opts={run.config.exits.map((e) => ({ key: e.key, label: e.key }))} testid="cs1-exit" />
        <Seg label="Größe" value={st.q} onChange={(q) => onState({ q })} opts={csSizes(run).map((q) => ({ key: q, label: `${q} MNQ` }))} testid="cs1-qty" />
        <Seg label="Tag" value={st.h} onChange={(h) => onState({ h, start: null, day: null })} opts={run.config.horizons.map((h) => ({ key: h, label: `${h}` }))} testid="cs1-h" />
        <Chip title="Konten, Größen, Journal und Replay nutzen nur Spur H. Spur T (echte Ticks) steht getrennt im Tab „Ticks“.">Daten: Spur H · 1m-Footprint</Chip>
        <span className="text-[12px] text-[var(--fg)]" data-testid="cs1-label">{hVariants.find((v) => v.key === st.v)?.label} · {run.config.exits.find((e) => e.key === st.x)?.label}</span>
      </div>
      {hd && (
        <div className="grid grid-cols-2 gap-2 md:grid-cols-3 xl:grid-cols-6" data-testid="cs1-top">
          <Tile label={`Bestanden bis Tag ${st.h} · ${st.q} MNQ`} value={nN(hd.passed, hd.n)} cls={hd.passed > 0 ? "text-[var(--key)]" : undefined}
            sub={<>Median {de(hd.medianPassCal)} Kalendertage</>} testid="cs1-top-passed" />
          <Tile label="Verloren (Verlustgrenze)" value={nN(hd.lost, hd.n)} cls={hd.lost > 0 ? "text-[var(--red)]" : undefined} sub={<>Gap-Überschreitungen {hd.gapOverruns}</>} testid="cs1-top-lost" />
          <Tile label="Festgefahren (Konto-Veto)" value={nN(hd.stuck, hd.n)} cls={hd.stuck > 0 ? "text-[var(--red)]" : undefined}
            sub={<>Risiko passt nicht mehr unter die Grenze · faktisch nicht bestehbar</>} testid="cs1-top-stuck" />
          <Tile label="Offen, handelbar" value={nN(hd.open - hd.stuck, hd.n)} sub={<>Ziel 3.000 USD nicht erreicht</>} testid="cs1-top-open" />
          <Tile label="Nicht abgedeckt" value={`${hd.notCovered}`} sub={<>Startfenster mit Datenlücke · {run.startsPerH[String(st.h)] ?? 0} Starts</>} testid="cs1-top-nc" />
          <Tile label="Isoliert 1 MNQ · netto" value={sgn(ql?.net ?? 0)} sub={<>{ql?.trades ?? 0} Trades · MC Tag {st.h}: {mc ? pct(mc.passed, mc.paths) : "–"} bestanden</>} testid="cs1-top-net" />
        </div>
      )}
      <Examples run={run} onState={onState} />
      <div className="flex flex-wrap gap-1 border-b border-[var(--line)]" role="tablist">
        {CS_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={st.tab === t.key} onClick={() => onState({ tab: t.key })} data-testid={`cs1-tab-${t.key}`}
            className={cn("-mb-px border-b-2 px-3 py-1.5 text-[13px]", st.tab === t.key ? "border-[var(--cyan)] text-[var(--fg)]" : "border-transparent text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </div>
      {st.tab === "konto" && <AccountTab run={run} st={st} onState={onState} />}
      {st.tab === "groessen" && <SizeTab run={run} st={st} onState={onState} />}
      {st.tab === "einstieg" && <EntryTab run={run} st={st} onState={onState} />}
      {st.tab === "signale" && <SignalTab run={run} st={st} />}
      {st.tab === "journal" && <JournalTab run={run} st={st} onState={onState} />}
      {st.tab === "replay" && <ReplayTab run={run} st={st} onState={onState} />}
      {st.tab === "ticks" && <TickTab run={run} st={st} onState={onState} />}
      {st.tab === "pruefung" && <CheckTab run={run} />}
    </div>
  );
}

/** Direktlinks auf die vier Beispiele (Gewinner, Verlierer, abgelehnt, gesperrt). */
function Examples({ run, onState }: { run: CsRun; onState: On }) {
  const go = (e: CsExample) => {
    const v = e.variant ?? run.config.mainVariant, x = e.exit ?? run.config.mainExit;
    if (e.kind === "blocked" && e.start) onState({ tab: "konto", v, x, q: run.config.defaultContracts, h: run.config.mainHorizon, start: e.start, day: e.day });
    else onState({ tab: "replay", v, x, replay: `${e.day}|${e.session}`, step: null, sel: e.signalId != null ? `s${e.signalId}` : e.reactionId != null ? `r${e.reactionId}` : null });
  };
  const label: Record<string, string> = { winner: "Gewinner", loser: "Verlierer", rejected: "Abgelehnt", blocked: "Gesperrt" };
  return (
    <div className="flex flex-wrap items-center gap-2 text-[12px]" data-testid="cs1-examples">
      <span className="text-[var(--fg-dim)]">Beispiele:</span>
      {run.examples.map((e) => (
        <button key={e.kind} onClick={() => go(e)} title={e.text} data-testid={`cs1-ex-${e.kind}`}
          className={cn("rounded border px-2 py-0.5", e.kind === "winner" ? "border-[var(--key)] text-[var(--key)]" : e.kind === "loser" ? "border-[var(--red)] text-[var(--red)]" : "border-[var(--line-2)] text-[var(--fg)]")}>
          {label[e.kind] ?? e.kind} · {dm(e.day)} {e.session}</button>
      ))}
    </div>
  );
}

// ------------------------------------------------------------------ Konto: Startfenster, Kalender, Equity, gesperrte Einstiege
function AccountTab({ run, st, onState }: { run: CsRun; st: CsState; onState: On }) {
  const [outs, setOuts] = useState<L21Outcome[] | null>(null);
  useEffect(() => { const ac = new AbortController(); setOuts(null); cs1Api.outcomes(run.runId, st.v, st.x, st.q, st.h, ac.signal).then(setOuts).catch(() => setOuts([])); return () => ac.abort(); },
    [run.runId, st.v, st.x, st.q, st.h]);
  const starts = outs?.map((o) => o.start) ?? [];
  const passed = outs?.filter((o) => o.eval === "bestanden").map((o) => o.start) ?? [];
  const start = st.start && starts.includes(st.start) ? st.start : passed[0] ?? starts[0] ?? null;
  const [acc, setAcc] = useState<CsAccount | null>(null);
  useEffect(() => { if (!start) return; const ac = new AbortController(); setAcc(null);
    cs1Api.account(run.runId, st.v, st.x, start, st.q, st.h, ac.signal).then(setAcc).catch(() => undefined); return () => ac.abort(); }, [run.runId, st.v, st.x, start, st.q, st.h]);
  const sk = (acc?.skipped ?? []).filter((s) => s.code !== "POSITION_OPEN");
  const outRow = outs?.find((o) => o.start === start);
  const sizes = sizeRows(run, st.v, st.x, st.h).filter((r) => run.config.contracts.includes(r.qty));
  const ql = run.quality.find((x) => x.variant === st.v && x.exit === st.x && x.fill === "main");
  const pr = probeRows(run, st.v, 10).filter((r) => [40, 50, 60].includes(r.level));
  return (
    <div className="space-y-3">
      <Card title={`Alle fünf Größen · Tag ${st.h} · gleiche ${sizes[0]?.n ?? 0} Startfenster`} testid="cs1-acc-sizes">
        <Table head={["Größe", "bestanden", "verloren", "festgefahren", "offen", "DLL-Treffer", "Konto-Vetos (blockierte Trades)", "Ø kleinster Restpuffer"]}
          rows={sizes.map((r) => { const a = aggCs(run, st.v, st.x, r.qty, st.h)!; return [<b key="q" className={r.qty === st.q ? "text-[var(--cyan)]" : ""}>{r.qty} MNQ</b>,
            <span key="p" className={cn("text-[14px]", r.passed > 0 && "text-[var(--key)]")}>{r.passed}</span>, <span key="l" className="text-[14px]">{r.lost}</span>,
            <span key="s" className="text-[14px]">{r.stuck}</span>, r.open - r.stuck, a.dllHits, a.vetoes.toLocaleString("de-DE"), money(a.meanMinBuffer)]; })}
          onRow={(i) => onState({ q: sizes[i].qty, start: null, day: null })} hi={sizes.findIndex((r) => r.qty === st.q)} />
      </Card>
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2">
        <label className="flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">Start
          <select value={start ?? ""} onChange={(e) => onState({ start: e.target.value, day: null })} data-testid="cs1-start" className="h-7 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[var(--fg)]">
            {starts.map((s) => <option key={s} value={s}>{s}{passed.includes(s) ? " ✓" : ""}</option>)}</select></label>
        <span className="text-[12px] text-[var(--fg)]" data-testid="cs1-acc-status">{outRow ? `${outRow.eval}${outRow.evalDay ? ` am ${outRow.evalDay}` : ""} · ${outRow.trades} Trades · bester Stand ${money(outRow.profit)}` : ""}
          {acc && acc.result.days.length > 0 ? ` · Ende ${money(acc.result.days[acc.result.days.length - 1].profit)}` : ""}
          {acc && (acc.result as unknown as { vetoes: number }).vetoes > 0 ? ` · ${(acc.result as unknown as { vetoes: number }).vetoes} Konto-Vetos` : ""}</span>
        <span className="text-[11px] text-[var(--fg-dim)]">✓ = bestanden · nur Evaluation (Funded nicht ausgewertet) · Gebühr {money(run.config.feePerSideUsd)}/Seite · 1 Tick Slippage</span>
      </div>
      {start && <AccountPanel acc={acc} profile={run.profile as never} id={`${st.v}-${st.x}`} prefix="cs1" color={C.balance} label={`${st.v} · ${st.x} · ${st.q} MNQ`}
        start={start} h={st.h} day={st.day} onDay={(d) => onState({ day: d })} />}
      {sk.length > 0 && <Card title={`Nicht ausgeführte Signale in diesem Konto (${sk.length})`} testid="cs1-acc-skips">
        <Table sticky head={["Tag", "Session", "Zeit", "Richtung", "Grund", "Netto 1 MNQ"]} rows={sk.map((s) => [dm(s.day), s.session, hm(s.entryUtc), s.long ? "Long" : "Short", SKIP_LABEL[s.code] ?? s.code, sgn(s.net1)])}
          onRow={(i) => onState({ tab: "replay", replay: `${sk[i].day}|${sk[i].session}`, step: null, sel: `s${sk[i].id}` })} />
      </Card>}
      {ql && <Card title={`Einstiegsgüte · ${st.v} ${st.x} · 1 MNQ isoliert`} testid="cs1-acc-entry"
        right={<button onClick={() => onState({ tab: "journal" })} className="text-[12px] text-[var(--cyan)]" data-testid="cs1-acc-journal">Journal öffnen →</button>}>
        <div className="grid grid-cols-2 gap-2 md:grid-cols-4 xl:grid-cols-8">
          <Tile label="Trades" value={ql.trades} /><Tile label="Trefferquote" value={`${de(ql.winRate)} %`} /><Tile label="netto" value={sgn(ql.net)} />
          <Tile label="Ø MFE / MAE" value={`${de(ql.avgMfeTicks)} / ${de(ql.avgMaeTicks)}`} sub="Ticks" />
          {pr.map((r) => <Tile key={r.level} label={`${r.level} vor −${run.config.counterCheck.stopTicks} (10 min)`} value={r.hitRate == null ? "–" : pct(r.hitRate * 1000, 1000)} sub={<>Schwelle {pct(breakEven(r.level, run.config.counterCheck.stopTicks) * 1000, 1000)} · offen {r.cats[3] + r.cats[2] + r.cats[4]}</>} />)}
          <Tile label="Kostenstress 2 / 3 Ticks" value={<span className="text-[14px]">{run.fills.filter((f) => f.key === "s2" || f.key === "s3").map((f) => money(run.quality.find((x) => x.variant === st.v && x.exit === st.x && x.fill === f.key)?.net ?? 0)).join(" / ")}</span>} />
        </div>
      </Card>}
    </div>
  );
}

// ------------------------------------------------------------------ Größen: bestanden UND verloren je Größe, Horizonte, MC, Übergänge, Gewinnstopp
function SizeTab({ run, st, onState }: { run: CsRun; st: CsState; onState: On }) {
  const rows = sizeRows(run, st.v, st.x, st.h);
  const opt: echarts.EChartsOption = {
    animation: false, tooltip: { ...tip, trigger: "axis" }, legend: { top: 0, textStyle: { color: C.dim, fontSize: 11 } }, grid: { left: 40, right: 12, top: 28, bottom: 24 },
    xAxis: { type: "category", data: rows.map((r) => `${r.qty} MNQ`), axisLabel: ax }, yAxis: { type: "value", axisLabel: ax, splitLine: { lineStyle: { color: C.grid } } },
    series: [
      { name: "bestanden", type: "bar", stack: "a", data: rows.map((r) => r.passed), itemStyle: { color: C.green } },
      { name: "verloren", type: "bar", stack: "a", data: rows.map((r) => r.lost), itemStyle: { color: C.red } },
      { name: "festgefahren (Veto)", type: "bar", stack: "a", data: rows.map((r) => r.stuck), itemStyle: { color: "#ff8f40" } },
      { name: "offen, handelbar", type: "bar", stack: "a", data: rows.map((r) => r.open - r.stuck), itemStyle: { color: C.gray } },
    ],
  };
  const hs = run.config.horizons;
  const ps = run.profitStop.filter((p) => p.variant === st.v);
  const fills = run.fills;
  return (
    <div className="space-y-3">
      <Card title={`Größenvergleich · ${st.v} ${st.x} · Tag ${st.h} · feste Startfenster`} testid="cs1-sizes">
        <Table head={["Größe", "Starts", "bestanden", "verloren", "festgefahren", "verloren + festgefahren", "offen", "Median Tage", "Ø Trades", "Vetos", `MC bestanden (${run.config.monteCarlo.paths})`, "MC festgefahren",
          "neu bestanden / verpasst vs 10", "neu verloren / verhindert vs 10", "nicht überlappend"]}
          rows={rows.map((r) => [<b key="q" className={r.base ? "text-[var(--cyan)]" : ""}>{r.qty} MNQ</b>, r.n, <span key="p" className={r.passed > 0 ? "text-[var(--key)]" : ""}>{r.passed} ({pct(r.passed, r.n)})</span>,
            r.lost, r.stuck, <span key="f" className={r.failedEffective > 0 ? "text-[var(--red)]" : ""}>{r.failedEffective} ({pct(r.failedEffective, r.n)})</span>, r.open - r.stuck, de(r.medianPassCal),
            de(r.meanTrades), r.vetoes, r.mcPaths ? pct(r.mcPassed ?? 0, r.mcPaths) : "–", r.mcPaths ? pct(r.mcStuck ?? 0, r.mcPaths) : "–",
            r.trans ? `${r.trans.newlyPassed} / ${r.trans.passMissed}` : "–", r.trans ? `${r.trans.newlyLost} / ${r.trans.lossPrevented}` : "–",
            r.non ? `${r.non.passed}✓ ${r.non.lost + r.non.stuck}✗ von ${r.non.n}` : "–"])}
          onRow={(i) => onState({ q: rows[i].qty })} hi={rows.findIndex((r) => r.qty === st.q)} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Festgefahren = letzte Entscheidung im Fenster war ein Konto-Veto (Stoprisiko + Kosten ≥ Abstand zur Verlustgrenze): das Konto ist nicht verloren,
          kann bei dieser Größe aber nicht mehr handeln. Übergänge gegen 10 MNQ je Startfenster. MC = Block-Bootstrap ({run.config.monteCarlo.blockDays} Börsentage), Anteil der Pfade.</p>
      </Card>
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title={`Kontostatus je Größe · Tag ${st.h}`} testid="cs1-sizes-chart"><Chart option={opt} height={240} label="Kontostatus je Größe" /></Card>
        <Card title="Alle Horizonte · bestanden / (verloren + festgefahren)" testid="cs1-horizons">
          <Table head={["Größe", ...hs.map((h) => `Tag ${h}`)]} rows={csSizes(run).map((q) => [`${q} MNQ`, ...hs.map((h) => {
            const a = aggCs(run, st.v, st.x, q, h);
            return a ? <span key={h} className="mono"><span className="text-[var(--key)]">{a.passed}</span> / <span className={a.lost + a.stuck > 0 ? "text-[var(--red)]" : ""}>{a.lost + a.stuck}</span><span className="text-[var(--fg-faint)]"> ·{a.n}</span></span> : "–";
          })])} onRow={(i) => onState({ q: csSizes(run)[i] })} />
        </Card>
      </div>
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title={`Kostenstress · ${st.q} MNQ · Tag ${st.h}`} testid="cs1-stress">
          <Table head={["Füllung", "bestanden", "verloren", "festgefahren", "isoliert netto (1 MNQ)"]} rows={fills.map((f) => {
            const a = aggCs(run, st.v, st.x, st.q, st.h, f.key); const qq = run.quality.find((q) => q.variant === st.v && q.exit === st.x && q.fill === f.key);
            return [f.label, a?.passed ?? "–", a?.lost ?? "–", a?.stuck ?? "–", sgn(qq?.net)];
          })} />
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Konto offen sicher / offen max / realisiert: {["OpenSure", "OpenMax", "Realized"].map((m) => { const a = aggCs(run, st.v, st.x, st.q, st.h, "main", m); return `${m} ${a?.passed ?? "–"}✓ ${a ? a.lost + a.stuck : "–"}✗`; }).join(" · ")}</p>
        </Card>
        <Card title={`Gewinnstopp (Seitenanalyse, ${run.config.defaultContracts} MNQ)`} testid="cs1-profitstop">
          <Table head={["Regel", "Tag", "bestanden", "verloren", "offen", "gesperrt · netto", "fortlaufend netto", "Max. DD"]}
            rows={ps.map((p) => [p.rule, p.h, p.passed, p.lost, p.open, `${p.blocked} · ${money(p.blockedNet)}`, sgn(p.contNet), money(p.contMaxDd)])} />
        </Card>
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Einstiegsqualität: 1 MNQ isoliert, Exits, Gegenprobe Ziel vor Stop, MFE/MAE, Holm
function EntryTab({ run, st, onState }: { run: CsRun; st: CsState; onState: On }) {
  const q = run.quality.filter((x) => x.variant === st.v && x.fill === "main");
  const cont = run.continuous.filter((x) => x.variant === st.v && x.fill === "main");
  const flips = run.flips.filter((f) => f.variant === st.v);
  const pr = probeRows(run, st.v, st.minute);
  const sel = run.quality.find((x) => x.variant === st.v && x.exit === st.x && x.fill === "main");
  const opt: echarts.EChartsOption = {
    animation: false, tooltip: { ...tip, trigger: "axis" }, legend: { top: 0, textStyle: { color: C.dim, fontSize: 11 } }, grid: { left: 40, right: 12, top: 28, bottom: 24 },
    xAxis: { type: "category", data: pr.map((r) => `${r.level} T`), axisLabel: ax }, yAxis: { type: "value", axisLabel: ax, splitLine: { lineStyle: { color: C.grid } } },
    series: PROBE_CATS.map((c, k) => ({ name: PROBE_LABEL[c], type: "bar", stack: "p", data: pr.map((r) => r.cats[k]),
      itemStyle: { color: c === "ziel" ? C.green : c === "stop" ? C.red : c === "mehrdeutig" ? C.gold : c === "keiner" ? C.gray : C.low } })),
  };
  return (
    <div className="space-y-3">
      <Card title={`Ausstiege E1–E5 · ${st.v} · 1 MNQ isoliert · Hauptfüllung (1 Tick, Stop zuerst)`} testid="cs1-quality">
        <Table head={["Exit", "Signale", "Trades", "Trefferquote", "brutto", "Gebühren", "Slippage", "netto", "netto/Trade", "PF", "Ø MFE / MAE Ticks", "Ø Haltezeit", "mehrdeutig", "London / NY", "Long / Short", "ohne 5 beste Tage"]}
          rows={q.map((r) => [<b key="x" className={r.exit === st.x ? "text-[var(--cyan)]" : ""}>{r.exit}</b>, r.signals, r.trades, `${de(r.winRate)} %`, money(r.gross), money(r.fees), money(r.slippage), sgn(r.net),
            sgn(r.netPerTrade), de(r.pf, 2), `${de(r.avgMfeTicks)} / ${de(r.avgMaeTicks)}`, `${de(r.avgHoldMin)} min`, r.ambiguous, `${money(r.netLondon)} / ${money(r.netNy)}`,
            `${money(r.netLong)} / ${money(r.netShort)}`, sgn(r.withoutBest5Days)])}
          onRow={(i) => onState({ x: q[i].exit })} hi={q.findIndex((r) => r.exit === st.x)} />
        {sel && <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Nicht gehandelt ({sel.skipped}): {Object.entries(sel.skipReasons).map(([k, v]) => `${SKIP_LABEL[k] ?? k} ${v}`).join(" · ") || "–"}.
          Gewinnschwelle vor Kosten bei 40/50: {pct(breakEven(50, 40) * 1000, 1000)} Treffer.</p>}
      </Card>
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Gegenprobe: Ziel vor Stop (40 Ticks) ab Einstieg" testid="cs1-probe"
          right={<Seg label="Minute" value={st.minute} onChange={(m) => onState({ minute: m })} opts={run.config.counterCheck.minutes.map((m) => ({ key: m, label: `${m} min` }))} testid="cs1-minute" />}>
          <Chart option={opt} height={220} label="Gegenprobe Ziel vor Stop je Zielweite" />
          <Table head={["Ziel", "n", ...PROBE_CATS.map((c) => PROBE_LABEL[c]), "Ziel/(Ziel+Stop)", "Gewinnschwelle"]}
            rows={pr.map((r) => [`${r.level} Ticks`, r.n, ...r.cats, r.hitRate == null ? "–" : <span key="h" className={r.hitRate > breakEven(r.level, run.config.counterCheck.stopTicks) ? "text-[var(--key)]" : "text-[var(--red)]"}>{pct(r.hitRate * 1000, 1000)}</span>,
              pct(breakEven(r.level, run.config.counterCheck.stopTicks) * 1000, 1000)])} />
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Bis zur gewählten Minute nach Einstieg, Minutenbalken (gleiche Minute = mehrdeutig). „Gewinnschwelle" ohne Kosten; mit 3 USD Kosten je MNQ liegt sie höher.</p>
        </Card>
        <Card title="Mehrdeutige Minuten: Stop zuerst vs Ziel zuerst" testid="cs1-flips">
          <Table head={["Exit", "mehrdeutig", "netto Stop zuerst", "netto Ziel zuerst", "Urteil"]} rows={flips.map((f) => [f.exit, f.ambiguous, sgn(f.netMain), sgn(f.netOptimistic), f.verdict])} />
          <p className="mt-2 text-[12px] font-semibold text-[var(--fg)]">Fortlaufend (eine Position zur Zeit, 1 MNQ)</p>
          <Table head={["Exit", "Trades", "netto", "PF", "Treffer", "Max. DD", "Verlustserie", "aktiv Tage", "gesperrt (Position offen)"]}
            rows={cont.map((c) => [c.exit, c.trades, sgn(c.net), de(c.pf, 2), `${de(c.winRate)} %`, money(c.maxDd), c.lossStreak, c.activeDays, c.blockedPositionOpen])} />
        </Card>
      </div>
      <Card title="Erwartungswert je Tag (Block-Bootstrap, einseitig, Holm über alle Varianten × Exits)" testid="cs1-tests">
        <Table head={["Variante", "Exit", "Ø netto/Tag", "Summe", "p", "p Holm", `signifikant (α ${run.config.bootstrap.alpha})`]}
          rows={run.tests.map((t) => [t.variant, t.exit, sgn(t.meanDayNet), sgn(t.total), de(t.p, 4), de(t.pHolm, 4), t.significant ? <span key="s" className="text-[var(--key)]">ja</span> : "nein"])}
          hi={run.tests.findIndex((t) => t.variant === st.v && t.exit === st.x)} />
      </Card>
    </div>
  );
}

// ------------------------------------------------------------------ Bestätigungen: Zählungen, Status je Art, Kombinationen, dritte Bestätigung
function SignalTab({ run, st }: { run: CsRun; st: CsState }) {
  const combos = run.combos.filter((c) => c.variant === st.v);
  const t = run.third;
  return (
    <div className="space-y-3">
      <div className="grid gap-3 xl:grid-cols-2">
        {run.counts.map((c) => (
          <Card key={c.track} title={`Spur ${c.track} · ${c.sessions} Sessions · ${c.reactions.toLocaleString("de-DE")} Reaktionen`} testid={`cs1-counts-${c.track}`}>
            <Table head={["Ende", "Anzahl"]} rows={Object.entries(c.endReasons).sort((a, b) => b[1] - a[1]).map(([k, v]) => [END_LABEL[k] ?? k, v.toLocaleString("de-DE")])} />
            <p className="mt-2 text-[12px] text-[var(--fg)]">Mit 1. Bestätigung: {c.withFirstConfirmation.toLocaleString("de-DE")} · Bestätigungen: {Object.entries(c.evidence).map(([k, v]) => `${k} ${v.toLocaleString("de-DE")}`).join(" · ")}
              {c.rejectedHaMarkers > 0 ? ` · HA-Marker abgelehnt ${c.rejectedHaMarkers}` : ""}</p>
            <Table head={["Art (Reaktionen mit 1. Bestätigung)", "erfüllt", "nicht erfüllt", "nicht auswertbar"]}
              rows={["A", "B", "C", "D"].map((k) => [KIND_LABEL[k], c.kindStatus[k]?.["erfüllt"] ?? 0, c.kindStatus[k]?.["nicht erfüllt"] ?? 0, c.kindStatus[k]?.["nicht auswertbar"] ?? 0])} />
            <p className="mt-1 text-[12px] text-[var(--fg)]">Signale: {Object.entries(c.signals).map(([k, v]) => `${k} ${v} (${c.signalDays[k] ?? 0} Tage)`).join(" · ") || "–"} · durch A/D-Zusammenlegung verhindert: {Object.entries(c.mergeBlocked).map(([k, v]) => `${k} ${v}`).join(" · ")} ·
              3 Arten roh {c.raw3Events} → 3 unabhängig {c.h3AfterMerge}</p>
          </Card>
        ))}
      </div>
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title={`Kombinationen · ${st.v} · Exit ${run.config.mainExit}`} testid="cs1-combos">
          <Table head={["Kombination", "Signale", "Trades", "netto", "netto/Trade", "Treffer", "Median Wartezeit"]}
            rows={combos.map((c) => [c.combo, c.signals, c.trades, sgn(c.net), sgn(c.netPerTrade), `${de(c.winRate)} %`, c.medianWaitSec == null ? "–" : `${de(c.medianWaitSec, 0)} s`])} />
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">„A/D" = A und D aus derselben Schubkerze, zählen als eine Bestätigung. Wartezeit = 1. Bestätigung bis Entscheidung.</p>
        </Card>
        {t && <Card title="Lohnt das Warten auf die dritte Bestätigung? (gleiche Reaktionen, H2 vs H3)" testid="cs1-third">
          <ul className="space-y-1 text-[12px] text-[var(--fg)]">
            <li>Reaktionen mit H2-Signal: <b>{t.reactions}</b> · davon auch H3: <b>{t.bothEntered}</b> · nur H2: {t.onlyH2}</li>
            <li>Median Wartezeit bis zur dritten: {de(t.medianWaitSec, 0)} s · Ø Einstiegsverschiebung {de(t.meanEntryShiftTicks)} Ticks (schlechter {t.worseEntry} / besser {t.betterEntry})</li>
            <li>Durch Warten verpasste Gewinner: <span className="text-[var(--red)]">{t.missedWinners} · {money(t.missedWinnersNet)}</span></li>
            <li>Durch Warten vermiedene Verlierer: <span className="text-[var(--key)]">{t.avoidedLosers} · {money(t.avoidedLosersNet)}</span></li>
            <li>Gleiche Reaktionen netto: H2 {sgn(t.netH2Same)} · H3 {sgn(t.netH3Same)} (Exit {t.exit})</li>
          </ul>
        </Card>}
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Journal
function JournalTab({ run, st, onState }: { run: CsRun; st: CsState; onState: On }) {
  const [rows, setRows] = useState<CsJournalRow[] | null>(null);
  useEffect(() => { const ac = new AbortController(); setRows(null); cs1Api.journal(run.runId, st.v, st.x, ac.signal).then(setRows).catch(() => setRows([])); return () => ac.abort(); }, [run.runId, st.v, st.x]);
  const combos = useMemo(() => [...new Set((rows ?? []).map((r) => r.combo))].sort(), [rows]);
  const list = (rows ?? []).filter((r) => (st.jf === "alle" ? true : st.jf === "gewinner" ? (r.net ?? 0) > 0 : st.jf === "verlierer" ? (r.net ?? 0) < 0 : st.jf === "mehrdeutig" ? r.ambiguous : r.net == null)
    && (st.js === "alle" || r.session === st.js) && (st.jc === "alle" || r.combo === st.jc));
  const hit = list.findIndex((r) => `s${r.signalId}` === st.sel);
  const box = useRef<HTMLDivElement | null>(null);
  useEffect(() => { if (hit >= 0) box.current?.querySelector("[data-jrow=hit]")?.scrollIntoView({ block: "center" }); }, [hit, rows]);
  const p = (r: CsJournalRow, lv: number) => { const x = r.probe.find((q) => q.levelTicks === lv); return x ? `${PROBE_LABEL[x.category] ?? x.category}${x.minute != null ? ` @${x.minute}` : ""}` : "–"; };
  return (
    <Card title={`Journal · ${st.v} · ${st.x} · 1 MNQ isoliert`} testid="cs1-journal"
      right={<Seg label="Filter" value={st.jf} onChange={(jf) => onState({ jf })} testid="cs1-jf"
        opts={[{ key: "alle", label: "alle" }, { key: "gewinner", label: "Gewinner" }, { key: "verlierer", label: "Verlierer" }, { key: "mehrdeutig", label: "mehrdeutig" }, { key: "ohne", label: "ohne Trade" }] as { key: CsJFilter; label: string }[]} />}>
      <div className="mb-2 flex flex-wrap items-center gap-4">
        <Seg label="Session" value={st.js} onChange={(js) => onState({ js })} testid="cs1-js" opts={[{ key: "alle", label: "beide" }, { key: "London", label: "London" }, { key: "NewYork", label: "New York" }] as { key: CsState["js"]; label: string }[]} />
        <label className="flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">Bestätigungen
          <select value={st.jc} onChange={(e) => onState({ jc: e.target.value })} data-testid="cs1-jc" className="h-7 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[var(--fg)]">
            <option value="alle">alle</option>{combos.map((c) => <option key={c} value={c}>{c}</option>)}</select></label>
      </div>
      {!rows ? <p className="text-[12px] text-[var(--fg-dim)]">Lade …</p> : <div ref={box}>
        <Table sticky head={["Tag", "Session", "Richtung", "Bestätigungen", "roh", "Zone", "1. Best.", "Entscheidung", "Einstieg", "Stop", "Ziel", "Ausstieg", "netto", "MFE / MAE", "Gegenprobe 40 / 50"]}
          rows={list.map((r, i) => [i === hit ? <span key="d" data-jrow="hit">▶ {dm(r.day)}</span> : dm(r.day), r.session, r.long ? "Long" : "Short", <b key="c">{r.combo}</b>, `${r.rawKinds} Arten · ${r.rawSignals}`, r.zones, hms(r.firstConfAt), hms(r.decidedAt),
            r.entry ?? "–", r.stop ?? "–", r.target ?? "–", r.exitReason ? `${r.exitReason}${r.ambiguous ? " *" : ""}` : (r.skip ?? "–"), sgn(r.net),
            r.mfeTicks == null ? "–" : `${r.mfeTicks} / ${r.maeTicks}`, `${p(r, 40)} · ${p(r, 50)}`])}
          onRow={(i) => onState({ tab: "replay", replay: `${list[i].day}|${list[i].session}`, step: null, sel: `s${list[i].signalId}` })} testid="cs1-journal-table" hi={hit} /></div>}
      <p className="mt-1 text-[11px] text-[var(--fg-dim)]">{list.length} Zeilen · * = Stop und Ziel in derselben Minute (Stop zuerst gewertet) · Zeile anklicken = Replay an der Entscheidung.</p>
    </Card>
  );
}

// ------------------------------------------------------------------ Replay (Spur H): 1m + 5m synchron, Footprint, Bestätigungs-Panel, keine Zukunft
function ReplayTab({ run, st, onState }: { run: CsRun; st: CsState; onState: On }) {
  const [rows, setRows] = useState<CsJournalRow[] | null>(null);
  useEffect(() => { const ac = new AbortController(); cs1Api.journal(run.runId, st.v, st.x, ac.signal).then(setRows).catch(() => setRows([])); return () => ac.abort(); }, [run.runId, st.v, st.x]);
  const opts = useMemo(() => {
    const o: { key: string; label: string }[] = run.examples.map((e) => ({ key: `${e.day}|${e.session}`, label: `Beispiel: ${e.text}` }));
    for (const r of rows ?? []) o.push({ key: `${r.day}|${r.session}`, label: `${r.day} ${r.session} · ${r.combo} ${r.net == null ? "" : `${r.net >= 0 ? "+" : ""}${r.net}`}` });
    return o.filter((x, i, a) => a.findIndex((y) => y.key === x.key) === i);
  }, [run, rows]);
  const key = st.replay ?? opts[0]?.key ?? null;
  const [day, session] = key ? key.split("|") : [null, null];
  const [doc, setDoc] = useState<CsSessionDoc | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { if (!day || !session) return; const ac = new AbortController(); setDoc(null); setErr(null);
    cs1Api.session(run.runId, day, session, st.x, ac.signal).then(setDoc).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [run.runId, day, session, st.x]);
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2">
        <label className="flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">Session
          <select value={key ?? ""} onChange={(e) => onState({ replay: e.target.value, step: null, sel: null })} data-testid="cs1-replay-sel" className="h-7 max-w-[520px] rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[var(--fg)]">
            {key && !opts.some((o) => o.key === key) && <option value={key}>{key.replace("|", " ")}</option>}
            {opts.map((o) => <option key={o.key} value={o.key}>{o.label}</option>)}
          </select></label>
        {st.sel?.startsWith("s") && <button onClick={() => onState({ tab: "journal", step: null })} data-testid="cs1-back-journal" className="h-7 rounded border border-[var(--cyan)] px-2 text-[12px] text-[var(--cyan)]">← zurück zur Journalzeile</button>}
        <span className="text-[11px] text-[var(--fg-dim)]">Spur H (Minutenschluss): C ist hier nicht auswertbar · Trades der Variante {st.v}, Exit {st.x}</span>
      </div>
      {err && <p role="alert" className="text-[var(--red)]">{err}</p>}
      {!doc ? (!err && <p className="text-[12px] text-[var(--fg-dim)]">Lade Replay …</p>) :
        <ReplayCore prefix="cs1" bars={doc.bars.map((b, i) => ({ ...b, vwap: doc.detail.vwap[i] ?? null, delta: doc.detail.delta[i] ?? null }))} detail={doc.detail} offset={0}
          fp={doc.footprint} grid={doc.grid} fives={doc.fives} trades={doc.trades.filter((t) => t.variant === st.v)} st={st} onState={onState} variantVotes={run.config.variants.find((v) => v.key === st.v)?.votes ?? 2} />}
    </div>
  );
}

interface ChartTrade { id: number; long: boolean; entryUtc: string | null; entry: number | null; stop: number | null; target: number | null; exitUtc: string | null; exit: number | null; net: number | null; exitReason: string | null }
function ReplayCore({ prefix, bars, detail, offset, fp, grid, fives, trades, st, onState, variantVotes, rx }: { prefix: string; bars: CsBar[]; detail: CsDetail; offset: number; fp: (CsFpRow[] | null)[]; grid: number;
  fives: { t: string; close: string; open: number; high: number; low: number; closePx: number }[]; trades: (CsJournalRow | ChartTrade)[]; st: CsState; onState: On; variantVotes: number;
  rx?: { closedAt: string; open: number; high: number; low: number; close: number; delta: number }[] }) {
  const last = Math.max(0, bars.length - 1);
  const selSig = st.sel?.startsWith("s") ? detail.signals.find((s) => `s${s.id}` === st.sel) : null;
  const selRx = st.sel?.startsWith("r") ? detail.reactions.find((r) => `r${r.id}` === st.sel) : null;
  const initial = selSig ? stepOf(bars, selSig.decidedAt) : selRx ? stepOf(bars, selRx.endAt ?? selRx.touchAt) : last;
  // EINE gemeinsame Uhr (useReplayPlayer): Cursor = letzte geschlossene Minute, die Marktuhr läuft stetig durch die offene Minute.
  // Ausdrückliche Sprünge (Schritt, Leiste, Journal, Belege) stehen im Link (step); Abspielen schreibt nicht je Minute in die URL.
  // Schlüssel statt Arrayidentität: der Aufrufer baut `bars` je Render neu – die Uhr darf dadurch nicht zurückgesetzt werden.
  const barsKey = bars.length ? `${bars[0].t}|${bars.length}|${bars[bars.length - 1].t}` : "";
  const closes = useMemo(() => bars.map((b) => Date.parse(b.t) + 60_000), [barsKey]); // eslint-disable-line react-hooks/exhaustive-deps
  // Standard beim Öffnen aus dem Journal: 1 min vor der Zonenberührung (Setup), damit die Kerzen VOR dem Signal laufen.
  const selReaction = selSig ? detail.reactions.find((r) => r.id === selSig.reactionId) ?? null : selRx;
  const setupMs = selReaction ? Date.parse(selReaction.touchAt) - 60_000 : null;
  const pl = useReplayPlayer(closes, st.step == null ? initial : Math.min(st.step, last), st.step == null && setupMs != null && closes.length && setupMs > closes[0] ? setupMs : null);
  const step = Math.min(pl.idx, last);
  const go = (i: number) => { const j = Math.max(0, Math.min(last, i)); onState({ step: j }); pl.seek(j); };
  const { anim } = useReplayPrefs();
  const pxGrid = useMemo(() => inferGrid(bars), [barsKey]); // eslint-disable-line react-hooks/exhaustive-deps
  // Offene Minute: reine Darstellung (lib/candleAnim). Zonen, Bestätigungen, Signale, Trades und Kennzahlen bleiben am Minutenschluss.
  const live = liveCandle(bars, step, pl.clock, anim, pxGrid);
  const now = csNow(bars, step);
  const barClose = (b: number) => { const i = b - offset; return i >= 0 && i < bars.length ? Date.parse(bars[i].t) + 60_000 : Number.POSITIVE_INFINITY; };
  const k = useMemo(() => knownAt(detail, now, barClose), [detail, now]); // eslint-disable-line react-hooks/exhaustive-deps
  const focusId = selSig?.reactionId ?? selRx?.id ?? null;
  const focus: CsReactionAt | null = (focusId != null ? k.reactions.find((r) => r.r.id === focusId) : null) ?? [...k.reactions].reverse().find((r) => !r.ended) ?? k.reactions.filter((r) => r.evidence.length > 0).slice(-1)[0] ?? null;
  const tr = trades.map((t) => ("signalId" in t ? { id: t.signalId, long: t.long, entryUtc: t.entryUtc, entry: t.entry, stop: t.stop, target: t.target, exitUtc: t.exitUtc, exit: t.exit, net: t.net, exitReason: t.exitReason } : t));
  const known = (s: string | null) => s != null && Date.parse(s) <= now;
  const n = step + 1;
  const opt1 = useMemo<echarts.EChartsOption>(() => {
    const x = bars.map((b) => hm(b.t));
    const vis = bars.slice(0, n);
    const lo = Math.min(...vis.map((b) => b.low)), hi = Math.max(...vis.map((b) => b.high));
    const areas: object[] = [];
    for (const z of k.zones) {
      if (z.id < 0 || z.hi < lo - 20 || z.lo > hi + 20) continue;
      const from = Math.max(0, stepOf(bars, z.availableFrom));
      areas.push([{ name: z.label, xAxis: from, yAxis: z.lo, itemStyle: { color: "rgba(240,180,41,0.07)", borderColor: "rgba(240,180,41,0.35)", borderWidth: 0.5 } }, { xAxis: n - 1, yAxis: z.hi === z.lo ? z.hi + 0.25 : z.hi }]);
    }
    if (focus) areas.push([{ name: `Reaktion #${focus.r.id}`, xAxis: Math.max(0, focus.r.touchBar - offset), yAxis: focus.r.lo, itemStyle: { color: "rgba(34,184,240,0.16)", borderColor: C.balance, borderWidth: 1 } },
      { xAxis: Math.min(n - 1, focus.ended && focus.r.endAt ? stepOf(bars, focus.r.endAt) : n - 1), yAxis: focus.r.hi }]);
    const linked = new Set(k.reactions.flatMap((r) => r.r.evidence));
    const pts: object[] = k.evidence.filter((e) => linked.has(e.id)).map((e) => ({ name: `${e.kind} #${e.id}`, coord: [Math.min(n - 1, Math.max(0, e.bar - offset)), e.long ? Math.min(e.price, e.priceHi) : Math.max(e.price, e.priceHi)], value: e.kind,
      itemStyle: { color: e.revoked ? C.gray : KIND_COLOR[e.kind] }, symbolSize: focus?.r.evidence.includes(e.id) ? 30 : 20 }));
    for (const s of k.signals) pts.push({ name: `Signal ${s.threshold}`, coord: [Math.min(n - 1, s.bar - offset), s.refPrice], value: "S", itemStyle: { color: C.fg }, symbolSize: 30 });
    const lines: object[] = [];
    for (const t of tr) {
      if (!known(t.entryUtc) || t.entry == null) continue;
      const ei = stepOf(bars, t.entryUtc); const done = known(t.exitUtc);
      if (!done) {
        if (t.stop != null) lines.push({ name: "Stop", yAxis: t.stop, lineStyle: { color: C.red, width: 1 } });
        if (t.target != null) lines.push({ name: "Ziel", yAxis: t.target, lineStyle: { color: C.green, width: 1 } });
      }
      pts.push({ name: "Einstieg", coord: [ei, t.entry], value: t.long ? "L" : "Sh", itemStyle: { color: C.balance }, symbolSize: 26 });
      if (done && t.exit != null) pts.push({ name: `Ausstieg ${t.exitReason ?? ""}`, coord: [Math.min(n - 1, stepOf(bars, t.exitUtc)), t.exit], value: "X", itemStyle: { color: (t.net ?? 0) >= 0 ? C.green : C.red }, symbolSize: 26 });
    }
    return {
      animation: false, tooltip: { ...tip, trigger: "axis" }, axisPointer: { link: [{ xAxisIndex: "all" }] },
      grid: [{ left: 64, right: 16, top: 10, height: 270 }, { left: 64, right: 16, top: 300, height: 70 }],
      xAxis: [{ type: "category", data: x, axisLabel: ax, gridIndex: 0 }, { type: "category", data: x, axisLabel: ax, gridIndex: 1 }],
      yAxis: [{ scale: true, axisLabel: ax, splitLine: { lineStyle: { color: C.grid } }, gridIndex: 0 }, { scale: true, axisLabel: ax, splitLine: { show: false }, gridIndex: 1 }],
      series: [
        { name: "1m", type: "candlestick", data: bars.map((b, i) => (i < n ? [b.open, b.close, b.low, b.high]
            : live?.i === i ? { value: [live.ohlc.open, live.ohlc.close, live.ohlc.low, live.ohlc.high], itemStyle: { borderColor: C.gold, borderColor0: C.gold, borderWidth: 2 } } : HIDDEN)) as never,
          itemStyle: { color: C.green, color0: C.red, borderColor: C.green, borderColor0: C.red },
          markArea: { silent: true, label: { show: false }, data: areas as never },
          markLine: { symbol: "none", silent: true, label: { color: C.dim, fontSize: 9, formatter: "{b}", position: "insideEndTop" }, data: lines as never },
          markPoint: { symbol: "pin", label: { fontSize: 9, color: "#08111d", formatter: "{c}" }, data: pts as never } },
        { name: "VWAP", type: "line", data: bars.map((b, i) => (i < n ? b.vwap ?? null : null)), showSymbol: false, lineStyle: { color: C.balance, width: 1.5 }, connectNulls: false },
        { name: "Delta", type: "bar", xAxisIndex: 1, yAxisIndex: 1, data: bars.map((b, i) => (i < n && b.delta != null ? { value: b.delta, itemStyle: { color: b.delta >= 0 ? C.green : C.red } } : null)) as never },
      ],
    };
  }, [bars, n, k, focus?.r.id, offset, trades, live?.ohlc.high, live?.ohlc.low, live?.ohlc.close, live?.i]); // eslint-disable-line react-hooks/exhaustive-deps
  const opt5 = useMemo<echarts.EChartsOption>(() => ({
    animation: false, tooltip: { ...tip, trigger: "axis" }, grid: { left: 64, right: 16, top: 10, bottom: 24 },
    xAxis: { type: "category", data: fives.map((f) => hm(f.t)), axisLabel: ax }, yAxis: { scale: true, axisLabel: ax, splitLine: { lineStyle: { color: C.grid } } },
    series: [{ name: "5m (nur abgeschlossene)", type: "candlestick", data: fives.map((f) => (Date.parse(f.close) <= now ? [f.open, f.closePx, f.low, f.high] : HIDDEN)) as never,
      itemStyle: { color: C.green, color0: C.red, borderColor: C.green, borderColor0: C.red } }],
  }), [fives, now]);
  const optRx = useMemo<echarts.EChartsOption | null>(() => {
    if (!rx) return null;
    const vis = rx.filter((b) => Date.parse(b.closedAt) <= now).slice(-120);
    return {
      animation: false, tooltip: { ...tip, trigger: "axis" }, grid: { left: 64, right: 16, top: 10, bottom: 24 },
      xAxis: { type: "category", data: vis.map((b) => hms(b.closedAt)), axisLabel: ax }, yAxis: { scale: true, axisLabel: ax, splitLine: { lineStyle: { color: C.grid } } },
      series: [{ name: "4RxV (geschlossen)", type: "candlestick", data: vis.map((b) => [b.open, b.close, b.low, b.high]) as never, itemStyle: { color: C.green, color0: C.red, borderColor: C.green, borderColor0: C.red } }],
    };
  }, [rx, now]);
  const fpRows = (fp[step] ?? []).slice().sort((a, b) => b[0] - a[0]);
  const ha = k.haMarks.filter((m) => m.bar - offset === step);
  const fpMax = Math.max(1, ...fpRows.map((r) => Math.max(r[1], r[2])));
  const jump = (at: string | null, sel: string) => { const j = stepOf(bars, at); onState({ step: j, sel }); pl.seek(j); };
  return (
    <div className="space-y-2">
      <div className="flex flex-wrap items-center gap-2" data-testid={`${prefix}-replay-controls`}>
        <span className="mono text-[12px] text-[var(--fg-dim)]" data-testid={`${prefix}-replay-now`}>{new Date(now).toISOString().slice(11, 16)} UTC · Minute {step + 1}/{last + 1} geschlossen</span>
        {st.sel && <button onClick={() => onState({ sel: null })} className="h-7 rounded border border-[var(--line-2)] px-2 text-[11px] text-[var(--fg-dim)]">Auswahl lösen</button>}
      </div>
      <div className="grid gap-3 xl:grid-cols-[minmax(0,3fr)_minmax(0,1.25fr)]">
        <div className="space-y-2">
          <Chart option={opt1} height={390} label="1-Minuten-Kerzen mit VWAP, Zonen, Bestätigungen und Trades" testid={`${prefix}-replay-1m`} />
          <LeadIn sigMs={selSig ? Date.parse(selSig.decidedAt) : null} setupMs={setupMs} trade={selSig ? tr.find((t) => t.id === selSig.id) ?? null : null} onTime={pl.seekTime} prefix={prefix} />
          <ReplayBar unit="Kerze" playing={pl.playing} atEnd={pl.atEnd} onPlay={pl.play} onPause={pl.pause} onStep={(d) => { if (d < 0 && pl.clock > closes[step]) pl.step(-1); else go(step + d); }}
            speed={pl.speed} onSpeed={pl.setSpeed} pos={step} max={last} onSeek={go} onStart={() => go(0)}
            time={`${clockText(pl.clock, "UTC")} UTC`} posLabel={`Minute ${step + 1}/${last + 1} geschlossen${live ? ` · offene Minute ${Math.floor(live.frac * 60)} s` : ""}`}
            track={prefix === "cs1t" ? "1m-Kerzen aus echten Ticks (Spur T) · offene Minute ohne Tick-Reihenfolge" : "Nur OHLC · 1m-Footprint aus ATAS-Replay (Reihenfolge in der Minute generiert)"} candleToggle probe={{ clock: pl.clock, closed: step, live }} />
          <Chart option={opt5} height={180} label="5-Minuten-Kerzen (nur abgeschlossene)" testid={`${prefix}-replay-5m`} />
          {optRx && <Chart option={optRx} height={200} label="4RxV-Kerzen (nur geschlossene)" testid={`${prefix}-replay-rx`} />}
        </div>
        <div className="space-y-2">
          <Card title={focus ? `Reaktion #${focus.r.id} · ${focus.r.long ? "Long" : "Short"} · ${focus.r.zoneTypes.join(", ")}` : "Keine Reaktion bekannt"} testid={`${prefix}-panel`}>
            {focus ? <>
              <p className="text-[13px] font-semibold text-[var(--fg)]" data-testid={`${prefix}-panel-line`}>{panelLine(focus.votes)} <span className="text-[var(--fg-dim)]">({focus.votes.combo})</span></p>
              {focus.signals.length > 0 && <p className="text-[11px] text-[var(--gold)]">Ein Einstieg je Signal · keine Aufstockung · spätere Bestätigungen ändern weder Menge noch Stop noch Ziel.</p>}
              <p className="text-[11px] text-[var(--fg-dim)]">Schwelle {variantVotes} · Zone {focus.r.lo}–{focus.r.hi} · berührt {hm(focus.r.touchAt)}
                {focus.r.windowEnd && known(focus.r.firstConfAt) ? ` · Fenster bis ${hms(focus.r.windowEnd)}${focus.windowOpen ? " (läuft)" : ""}` : ""} · Status: <b className="text-[var(--fg)]">{focus.ended ? `${focus.r.state} – ${END_LABEL[focus.r.endReason ?? ""] ?? focus.r.endReason}` : focus.state}</b></p>
              <ul className="mt-1 space-y-0.5 text-[12px]" data-testid={`${prefix}-panel-kinds`}>
                {(["A", "B", "C", "D"] as const).map((kk) => {
                  const ev = focus.evidence.filter((e) => e.kind === kk);
                  return <li key={kk}><div className="flex flex-wrap gap-2"><span style={{ color: KIND_COLOR[kk] }} className="w-44 font-semibold">{KIND_LABEL[kk]}</span>
                    <span className={STATE_COLOR[focus.kinds[kk]]}>{focus.kinds[kk]}</span></div>
                    {ev.map((e) => <div key={e.id} className="pl-3 text-[11px]" data-testid={`${prefix}-ev-${e.id}`}>
                      <button onClick={() => jump(e.knownAt, `r${focus.r.id}`)} className="text-[var(--cyan)] underline">#{e.id} {hms(e.knownAt)}</button>
                      {" · "}{e.long ? "Long" : "Short"} · {e.quality} · {e.revoked ? <span className="text-[var(--red)]">widerrufen {hms(e.revokedAt)}: {e.revokeReason}</span> : <span className="text-[var(--key)]">gültig</span>}
                      <div className="text-[var(--fg-dim)]">{e.source} — {e.detail}</div></div>)}</li>;
                })}
              </ul>
              <ol className="mt-2 max-h-[200px] space-y-0.5 overflow-y-auto border-t border-[var(--line)] pt-1 text-[11px]" data-testid={`${prefix}-panel-steps`}>
                {focus.steps.map((s, i) => <li key={i} className="flex gap-2"><span className="mono text-[var(--fg-faint)]">{hms(s.at)}</span><span className="text-[var(--fg)]">{s.text}</span></li>)}
              </ol>
            </> : <p className="text-[12px] text-[var(--fg-dim)]">Bis {new Date(now).toISOString().slice(11, 16)} UTC wurde keine Zone berührt.</p>}
          </Card>
          <Card title={`Footprint ${hm(bars[step]?.t)} (Bid × Ask, Raster ${grid} Pkt)`} testid={`${prefix}-fp`}>
            {fpRows.length === 0 ? <p className="text-[12px] text-[var(--fg-dim)]">Kein Footprint für diese Minute.</p> :
              <div className="max-h-[220px] overflow-y-auto"><table className="mono w-full text-[11px]"><tbody>
                {fpRows.map((r) => { const m = ha.find((h) => h.price === r[0]); return (
                  <tr key={r[0]} className={m ? "outline outline-1 outline-[var(--gold)]" : ""}>
                    <td className="pr-2 text-right" style={{ background: `rgba(240,86,106,${(0.5 * r[1]) / fpMax})` }}>{r[1]}</td>
                    <td className="px-2 text-center text-[var(--fg-dim)]">{r[0]}</td>
                    <td className="pl-2" style={{ background: `rgba(60,240,160,${(0.5 * r[2]) / fpMax})` }}>{r[2]}</td>
                    <td className="pl-2 text-[var(--gold)]">{m ? `HA ${m.side === "Buy" ? "Ask" : "Bid"} ≥ ${de(m.threshold)}` : ""}</td>
                  </tr>); })}
              </tbody></table></div>}
          </Card>
        </div>
      </div>
      <div className="grid gap-3 xl:grid-cols-3">
        <Card title={`Reaktionen bis jetzt (${k.reactions.length})`} testid={`${prefix}-list-reactions`}>
          <Table sticky head={["Berührung", "Richtung", "Zone", "Stand", "Bestätigungen"]}
            rows={k.reactions.slice().reverse().map((r) => [hm(r.r.touchAt), r.r.long ? "L" : "S", r.r.zoneTypes.join(", "), r.ended ? (END_LABEL[r.r.endReason ?? ""] ?? r.r.state) : r.state, r.votes.combo])}
            onRow={(i) => { const r = k.reactions.slice().reverse()[i]; jump(r.r.touchAt, `r${r.r.id}`); }} hi={k.reactions.slice().reverse().findIndex((r) => r.r.id === focus?.r.id)} />
        </Card>
        <Card title={`Bestätigungen bis jetzt (${k.evidence.length}; im Chart nur die einer Reaktion zugeordneten)`} testid={`${prefix}-list-evidence`}>
          <Table sticky head={["bekannt", "Art", "Richtung", "Preis", "Detail"]}
            rows={k.evidence.slice().reverse().map((e) => [hms(e.knownAt), <b key="k" style={{ color: KIND_COLOR[e.kind] }}>{e.kind}{e.revoked ? " ✗" : ""}</b>, e.long ? "L" : "S", e.price, <span key="d" className="text-[11px]">{e.detail}</span>])}
            onRow={(i) => { const e = k.evidence.slice().reverse()[i]; const r = k.reactions.find((x) => x.r.evidence.includes(e.id)); jump(e.knownAt, r ? `r${r.r.id}` : `e${e.id}`); }} />
        </Card>
        <Card title={`Signale und Trades bis jetzt (${k.signals.length})`} testid={`${prefix}-list-signals`}>
          <Table head={["Entscheidung", "Schwelle", "Richtung", "Kombination", "Ergebnis"]}
            rows={k.signals.map((s) => { const t = tr.find((x) => x.id === s.id); return [hms(s.decidedAt), s.threshold, s.long ? "Long" : "Short", s.combo,
              t && known(t.exitUtc) ? sgn(t.net) : t?.entryUtc && known(t.entryUtc) ? "läuft" : t ? "–" : "andere Schwelle"]; })}
            onRow={(i) => jump(k.signals[i].decidedAt, `s${k.signals[i].id}`)} />
        </Card>
      </div>
      {detail.unavailable.length > 0 && <p className="text-[11px] text-[var(--fg-dim)]">Nicht verfügbar: {detail.unavailable.join(" · ")}</p>}
    </div>
  );
}

// ------------------------------------------------------------------ Spur T: echte Ticks (eine Session), Vergleich mit Minutenschluss
function TickTab({ run, st, onState }: { run: CsRun; st: CsState; onState: On }) {
  const tt = run.ticks[0] ?? null;
  const [doc, setDoc] = useState<CsTickDoc | null>(null);
  useEffect(() => { if (!tt) return; const ac = new AbortController(); setDoc(null); cs1Api.ticks(run.runId, tt.day, tt.session, ac.signal).then(setDoc).catch(() => undefined); return () => ac.abort(); }, [run.runId, tt]);
  const fives = useMemo(() => {
    if (!doc) return [];
    const out: { t: string; close: string; open: number; high: number; low: number; closePx: number }[] = [];
    for (let i = 0; i < doc.bars.length; i += 5) {
      const g = doc.bars.slice(i, i + 5);
      out.push({ t: g[0].t, close: new Date(Date.parse(g[0].t) + 5 * 60_000).toISOString(), open: g[0].open, high: Math.max(...g.map((b) => b.high)), low: Math.min(...g.map((b) => b.low)), closePx: g[g.length - 1].close });
    }
    return out;
  }, [doc]);
  if (!tt) return <Card title="Spur T"><p className="text-[12px] text-[var(--fg-dim)]">Keine geeignete Tick-Session im Bestand.</p></Card>;
  const ex = run.config.exits.find((e) => e.key === run.config.mainExit);
  const stopPts = (ex?.stopTicks ?? run.config.counterCheck.stopTicks) * run.tickSize, tgtPts = ex?.targetTicks != null ? ex.targetTicks * run.tickSize : null;
  const trades: ChartTrade[] = (doc?.signals ?? []).filter((s) => s.variant === (st.v === "H3" ? "T3" : "T2")).map((s) => ({ id: s.signalId, long: s.long, entryUtc: s.fill != null ? s.decidedAt : null, entry: s.fill,
    stop: s.fill == null ? null : s.fill + (s.long ? -stopPts : stopPts), target: s.fill == null || tgtPts == null ? null : s.fill + (s.long ? tgtPts : -tgtPts), exitUtc: null, exit: null, net: s.net, exitReason: s.exitReason }));
  return (
    <div className="space-y-3">
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title={`Spur T · ${tt.day} ${tt.session} · Mitschnitt ${tt.captureId}`} testid="cs1-tick-summary">
          <ul className="space-y-1 text-[12px] text-[var(--fg)]">
            <li>{tt.trades.toLocaleString("de-DE")} Rohtrades · {tt.scale} · 4RxV eingeschwungen ab {hms(tt.rxSettledAt)} · {tt.rxBars} 4RxV-Kerzen</li>
            <li>{tt.reactions} Reaktionen · Bestätigungen {Object.entries(tt.evidence).map(([k, v]) => `${k} ${v}`).join(" · ")}</li>
            <li>Signale: {["T2", "T3", "T4"].map((v) => `${v} ${tt.signals.filter((s) => s.variant === v).length}`).join(" · ")} · netto (E2, 1 MNQ) T2 {money(tt.signals.filter((s) => s.variant === "T2").reduce((a, s) => a + (s.net ?? 0), 0))}
              · T3 {money(tt.signals.filter((s) => s.variant === "T3").reduce((a, s) => a + (s.net ?? 0), 0))}</li>
          </ul>
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">{tt.note} Eine Session ist keine Stichprobe: nur Mechanik-Nachweis, nicht mit H gepoolt.</p>
        </Card>
        <Card title="Gleiche Berührung: Minutenschluss (H) vs echte Ticks (T)" testid="cs1-tick-compare">
          <Table sticky head={["Berührung", "Richtung", "Zone", "H2", "T2", "2er", "H3", "T3", "3er"]}
            rows={tt.compare.map((c) => [hm(c.touch), c.long ? "L" : "S", c.zones, hms(c.h2At), hms(c.t2At), c.change2, hms(c.h3At), hms(c.t3At), c.change3])} />
        </Card>
      </div>
      <Card title="Signale Spur T (Einstieg am nächsten Rohtrade, Stop am auslösenden Trade)" testid="cs1-tick-signals">
        <Table head={["Variante", "Entscheidung", "Richtung", "Kombination", "durch C", "Fill", "netto", "Ausstieg", "Gegenprobe 40 / 50"]}
          rows={tt.signals.map((s) => [s.variant, hms(s.decidedAt), s.long ? "Long" : "Short", s.combo, s.byC ? "ja" : "nein", s.fill ?? "–", sgn(s.net), s.exitReason ?? s.skip ?? "–", `${s.probe["40"] ?? "–"} · ${s.probe["50"] ?? "–"}`])}
          onRow={(i) => onState({ step: null, sel: `s${tt.signals[i].signalId}` })} />
      </Card>
      {!doc ? <p className="text-[12px] text-[var(--fg-dim)]">Lade Tick-Replay …</p> :
        <ReplayCore prefix="cs1t" bars={doc.bars} detail={doc.doc} offset={doc.s0} fp={doc.fp} grid={doc.grid} fives={fives} trades={trades} st={st} onState={onState} rx={doc.rx}
          variantVotes={st.v === "H3" ? 3 : 2} />}
    </div>
  );
}

// ------------------------------------------------------------------ Prüfung: Referenz, Datenbestand, Hinweise
function CheckTab({ run }: { run: CsRun }) {
  return (
    <div className="space-y-3">
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Prüfungen" testid="cs1-checks">
          <ul className="space-y-1 text-[12px]">{run.checks.map((c, i) => <li key={i} className="flex gap-2"><span className={c.ok ? "text-[var(--key)]" : "text-[var(--red)]"}>{c.ok ? "✓" : "✗"}</span>
            <span className="text-[var(--fg)]">{c.name}</span><span className="mono ml-auto text-[var(--fg-dim)]">{c.actual}</span></li>)}</ul>
          <p className="mt-2 text-[12px] text-[var(--fg)]">Zeitraum {run.firstDay} – {run.lastDay} · {run.days} Börsentage · Config-Hash {run.configHash} · Daten-Hash {run.dataHash} · {run.seconds} s</p>
          <p className="text-[12px] text-[var(--fg-dim)]">Starts je Horizont: {Object.entries(run.startsPerH).map(([k, v]) => `${k}: ${v}`).join(" · ")} · ausgeschlossen (Datenlücke): {Object.entries(run.excludedPerH).map(([k, v]) => `${k}: ${v}`).join(" · ")}</p>
          <ul className="mt-2 list-disc pl-4 text-[11px] text-[var(--fg-dim)]">{run.notes.map((n, i) => <li key={i}>{n}</li>)}</ul>
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Regeln: docs/CONFLUENCE_SCALPER_V1_FREEZE.md (vor dem ersten PnL-Lauf festgelegt, Fehlerfixes dort in §9). Gebühr: {run.config.feeSource}.</p>
        </Card>
        <Card title="Datenbestand je Spur" testid="cs1-inventory">
          <Table sticky head={["Spur", "Tag", "Session", "Status", "Verwendung", "Minuten", "ohne Footprint", "Quelle"]}
            rows={run.inventory.filter((r) => r.track === "T" || r.status !== "nutzbar").map((r) => [r.track, r.day, r.session, r.status, r.use, r.minutes, r.missingFootprint, <span key="s" className="text-[11px]" title={r.note}>{r.source}</span>])} />
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Spur H: {run.inventory.filter((r) => r.track === "H" && r.status === "nutzbar").length} nutzbare Sessions (nur Abweichungen gelistet).</p>
        </Card>
      </div>
    </div>
  );
}

/** Vorlauf und Sprünge im Einzeltrade-Replay: Zeitpunkt mitten in einer Minute → die offene Minute baut sich nur bis dorthin auf. */
function LeadIn({ sigMs, setupMs, trade, onTime, prefix }: { sigMs: number | null; setupMs: number | null; trade: { entryUtc: string | null; exitUtc: string | null } | null;
  onTime: (ms: number) => void; prefix: string }) {
  if (sigMs == null && setupMs == null) return null;
  const b = "h-7 rounded border border-[var(--line-2)] px-2 text-[11px] text-[var(--fg)] hover:bg-[var(--panel-3)]";
  const j = (ms: number | null, label: string, id: string) => ms == null || !Number.isFinite(ms) ? null : <button key={id} className={b} onClick={() => onTime(ms)} data-testid={`${prefix}-lead-${id}`}>{label}</button>;
  return (
    <div className="flex flex-wrap items-center gap-1.5 text-[11px] text-[var(--fg-dim)]" data-testid={`${prefix}-leadin`}>
      <span>Vorlauf vor dem Signal:</span>
      {j(sigMs != null ? sigMs - 15_000 : null, "15 s", "15s")}{j(sigMs != null ? sigMs - 60_000 : null, "1 min", "1m")}{j(sigMs != null ? sigMs - 300_000 : null, "5 min", "5m")}
      {j(setupMs, "ab Setup (1 min vor Berührung)", "setup")}
      <span className="ml-2">Springen:</span>
      {j(sigMs, "→ Signal", "signal")}{j(trade?.entryUtc ? Date.parse(trade.entryUtc) : null, "→ Fill", "fill")}{j(trade?.exitUtc ? Date.parse(trade.exitUtc) : null, "→ Ausstieg", "exit")}
      {j(trade?.exitUtc ? Date.parse(trade.exitUtc) + 300_000 : null, "Nachlauf +5 min", "after")}
    </div>
  );
}
