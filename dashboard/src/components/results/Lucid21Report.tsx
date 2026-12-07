// Bericht „LucidFlex 50K – 21 Kalendertage“ (docs/LUCID_21D_FREEZE.md): V1 gegen V1 + Ergänzung OIP auf festen Startfenstern.
// Kopfzeile bestanden/verloren/offen/Auszahlung, Vergleichstabelle, Entscheidung, Konto (3-Wochen-Kalender + Kurve, V1 | Kombination nebeneinander),
// fortlaufende Strategie, Übergänge, Replay 1m/5m ohne Zukunft. Nur Anzeige gespeicherter Simulationswerte – keine Orders, keine Live-Steuerung.
import { useEffect, useMemo, useState } from "react";
import type * as echarts from "echarts";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import type { TrDay } from "@/lib/traderApi";
import { l21Api, aggOf21, modeRange, calendar21, dayInfo, replayAt, MODEL_COLOR, BLOCK_LABEL,
  type L21Run, type L21Account, type L21Outcome, type L21Replay } from "@/lib/l21Api";
import { Card, Chip, Seg, Table, Tile } from "./LucidFlexReport";
import { Chart, C, equityOption } from "./LucidTraderCharts";

export type L21Tab = "konto" | "vergleich" | "fortlaufend" | "uebergaenge" | "replay" | "pruefung";
export const L21_TABS: { key: L21Tab; label: string }[] = [
  { key: "konto", label: "Konto · 3 Wochen" }, { key: "vergleich", label: "Vergleich" }, { key: "fortlaufend", label: "Fortlaufend" },
  { key: "uebergaenge", label: "Übergänge je Start" }, { key: "replay", label: "Replay" }, { key: "pruefung", label: "Prüfung & Regeln" },
];
export interface L21State { tab: L21Tab; h: number; qty: number; slip: number; model: string; start: string | null; day: string | null; replay: string | null; step: number | null; nodelta: boolean }
type On = (x: Partial<L21State>) => void;
const H_OPTS = [21, 14, 30, 7, 3];
const pct = (n: number, d: number) => (d > 0 ? `${((100 * n) / d).toLocaleString("de-DE", { maximumFractionDigits: 1 })} %` : "–");
const nN = (n: number, d: number) => <span>{n}<span className="text-[var(--fg-faint)]"> / {d}</span></span>;
const sgn = (v: number) => <span className={v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : ""}>{v > 0 ? "+" : ""}{money(v)}</span>;
const dm = (d: string) => d.slice(5).split("-").reverse().join(".");

export function Lucid21Report({ runId, state, onState, onBack }: { runId: string; state: L21State; onState: On; onBack: () => void }) {
  const [run, setRun] = useState<L21Run | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { const ac = new AbortController(); l21Api.run(runId, ac.signal).then(setRun).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId]);
  if (err) return <div className="space-y-2"><button onClick={onBack} className="text-[13px] text-[var(--key)]">← Alle Ergebnisse</button><p role="alert" className="text-[var(--red)]">{err}</p></div>;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Lauf …</p>;
  const st = state;
  const a1 = aggOf21(run, "M1", st.h, st.qty, st.slip), a4 = aggOf21(run, "M4", st.h, st.qty, st.slip);
  return (
    <div className="space-y-3" data-testid="l21-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="l21-back">← Alle Ergebnisse</button>
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-[16px] font-semibold text-[var(--fg)]">LucidFlex 50K – 21 Kalendertage · V1 + Ergänzung „Erster Pullback nach Eröffnungsimpuls“</h2>
        <Chip>{run.runId}</Chip><Chip>Signale {run.sourceRun}</Chip>
        <span data-testid="l21-verdict" className={cn("rounded-full border px-2.5 py-0.5 text-[12px] font-semibold", run.verdict === "Ziel verfehlt" ? "border-[var(--red)] text-[var(--red)]" : "border-[var(--key)] text-[var(--key)]")}>
          {run.verdict === "Ziel verfehlt" ? "✗" : "✓"} {run.verdict}</span>
        <Chip tone="gold">nur Simulation · keine Live-Freigabe</Chip>
      </div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2" data-testid="l21-keybar">
        <Seg label="Stichtag" value={st.h} onChange={(v) => onState({ h: v, start: null, day: null })} opts={H_OPTS.map((h) => ({ key: h, label: `Tag ${h}` }))} testid="l21-h" />
        <Seg label="Größe" value={st.qty} onChange={(v) => onState({ qty: v })} opts={run.config.contracts.map((q) => ({ key: q, label: `${q} MNQ` }))} testid="l21-qty" />
        <Seg label="Slippage" value={st.slip} onChange={(v) => onState({ slip: v })} opts={run.config.slipTicks.map((s) => ({ key: s, label: `${s} Tick` }))} testid="l21-slip" />
      </div>
      {a1 && a4 && (
        <div className="grid grid-cols-2 gap-2 md:grid-cols-4" data-testid="l21-top">
          <Tile label={`Bestanden bis Tag ${st.h} · Kombination (M4)`} value={nN(a4.passed, a4.n)} cls="text-[var(--key)]" sub={<>V1 allein (M1): {a1.passed} / {a1.n}</>} />
          <Tile label="Verloren (Evaluation)" value={nN(a4.lost, a4.n)} cls={a4.lost > 0 ? "text-[var(--red)]" : undefined} sub={<>V1: {a1.lost} / {a1.n}</>} />
          <Tile label="Offen am Stichtag" value={nN(a4.open, a4.n)} sub={<>V1: {a1.open} / {a1.n}</>} />
          <Tile label="Auszahlung möglich" value={nN(a4.payout, a4.n)} sub={<>V1: {a1.payout} / {a1.n} · Funded verloren M4 {a4.fundedLost}</>} />
        </div>
      )}
      <p className="text-[11px] text-[var(--fg-dim)]">Feste Startfenster: {a1?.n ?? "–"} vollständig beobachtbare Starts für Tag {st.h} (alle Modelle gleich). Überlappende Fenster – keine Zukunftswahrscheinlichkeit.</p>
      <div className="flex flex-wrap gap-1 border-b border-[var(--line)]" role="tablist">
        {L21_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={st.tab === t.key} onClick={() => onState({ tab: t.key })} data-testid={`l21-tab-${t.key}`}
            className={cn("-mb-px border-b-2 px-3 py-1.5 text-[13px]", st.tab === t.key ? "border-[var(--cyan)] text-[var(--fg)]" : "border-transparent text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </div>
      {st.tab === "konto" && <AccountTab run={run} st={st} onState={onState} />}
      {st.tab === "vergleich" && <CompareTab run={run} st={st} />}
      {st.tab === "fortlaufend" && <ContTab run={run} />}
      {st.tab === "uebergaenge" && <TransTab run={run} st={st} onState={onState} />}
      {st.tab === "replay" && <ReplayTab run={run} st={st} onState={onState} />}
      {st.tab === "pruefung" && <CheckTab run={run} onState={onState} />}
    </div>
  );
}

// ------------------------------------------------------------------ Vergleich + Entscheidung
function CompareTab({ run, st }: { run: L21Run; st: L21State }) {
  const rows = run.models.map((m) => {
    const a = aggOf21(run, m.key, st.h, st.qty, st.slip)!; const r = modeRange(run, m.key, st.h, st.qty);
    return [<span key="m"><b style={{ color: MODEL_COLOR[m.key] }}>{m.key}</b> {m.label}</span>, `${a.passed} / ${a.n}`, pct(a.passed, a.n), `${a.lost}`, `${a.open}`, `${a.fundedLost}`, `${a.payout}`,
      a.medianPassCal ?? "–", r ? `${r.passed.min}–${r.passed.max} / ${r.lost.min}–${r.lost.max}` : "–", `${a.vetoes} / ${a.gapOverruns}`];
  });
  const same = aggOf21(run, "M1", -21, st.qty, st.slip) ? run.models.map((m) => { const a = aggOf21(run, m.key, -21, st.qty, st.slip)!; const b = aggOf21(run, m.key, 30, st.qty, st.slip)!;
    return [m.key, `${a.passed} / ${a.n}`, `${b.passed} / ${b.n}`, `${a.lost} → ${b.lost}`]; }) : [];
  return (
    <div className="space-y-3">
      <Card title={`Modelle bei gleicher Tagessteuerung · Tag ${st.h} · ${st.qty} MNQ · ${st.slip} Tick · offen (sicher)`} testid="l21-compare">
        <Table head={["Modell", "bestanden", "Anteil", "verloren", "offen", "Funded verloren", "Auszahlung möglich", "Median Tage", "Spanne bestanden / verloren (Modi)", "Veto / Gap"]} rows={rows} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Spanne = „nur realisiert“ bis „offen (höchstens)“ (nicht dokumentierte Intrabar-Fälle, nur 1 Tick gerechnet). Veto = Einstieg abgelehnt, weil das Stoprisiko
          den Abstand zu DLL/MLL erreicht; Gap = Risiko ab echtem Fill überschritt den Abstand.</p>
      </Card>
      <Card title="Tag 21 gegen Tag 30 auf denselben 30-Tage-Starts" testid="l21-same30">
        <Table head={["Modell", "bestanden Tag 21", "bestanden Tag 30", "verloren 21 → 30"]} rows={same} />
      </Card>
      <Card title="Vorab festgelegte Entscheidung (3 MNQ, 1 Tick, Tag 21; Netto/Drawdown fortlaufend 1 MNQ)" testid="l21-decision">
        <ul className="space-y-1 text-[12px]">
          {run.decision.map((d, i) => <li key={i} className="flex gap-2"><span className={d.ok ? "text-[var(--key)]" : "text-[var(--red)]"}>{d.ok ? "✓" : "✗"}</span><span className="text-[var(--fg)]">{d.text}</span>
            <span className="mono ml-auto text-[var(--fg-dim)]">{d.value}</span></li>)}
        </ul>
        <p className="mt-2 text-[12px] font-semibold text-[var(--fg)]">{run.verdict}: <span className="font-normal text-[var(--fg-dim)]">{run.verdictText}</span></p>
      </Card>
    </div>
  );
}

// ------------------------------------------------------------------ Konto: 3-Wochen-Kalender, Kurve, V1 | Kombination
function AccountTab({ run, st, onState }: { run: L21Run; st: L21State; onState: On }) {
  const [outs, setOuts] = useState<L21Outcome[] | null>(null);
  useEffect(() => { const ac = new AbortController(); l21Api.outcomes(run.runId, "M4", ac.signal).then(setOuts).catch(() => setOuts([])); return () => ac.abort(); }, [run.runId]);
  const starts = outs?.map((o) => o.start) ?? [];
  const start = st.start && starts.includes(st.start) ? st.start : (run.examples.find((e) => e.kind.includes("hilfreich"))?.start && starts.includes(run.examples.find((e) => e.kind.includes("hilfreich"))!.start)
    ? run.examples.find((e) => e.kind.includes("hilfreich"))!.start : starts[0] ?? null);
  const right = st.model === "M1" ? "M4" : st.model;
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2">
        <label className="flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">Start
          <select value={start ?? ""} onChange={(e) => onState({ start: e.target.value, day: null })} data-testid="l21-start" className="h-7 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[var(--fg)]">
            {starts.map((s) => <option key={s} value={s}>{s}</option>)}</select></label>
        <Seg label="Vergleich rechts" value={right} onChange={(v) => onState({ model: v })} opts={["M4", "M3", "M2"].map((k) => ({ key: k, label: k }))} testid="l21-right" />
        <span className="text-[11px] text-[var(--fg-dim)]">Kalender zeigt Starttag bis Tag {st.h} (Start + {st.h - 1}). Tag anklicken = Tagesangaben.</span>
      </div>
      {start && <div className="grid gap-3 xl:grid-cols-2">
        <AccountCol run={run} model="M1" start={start} st={st} onState={onState} />
        <AccountCol run={run} model={right} start={start} st={st} onState={onState} />
      </div>}
    </div>
  );
}

function AccountCol({ run, model, start, st, onState }: { run: L21Run; model: string; start: string; st: L21State; onState: On }) {
  const [acc, setAcc] = useState<L21Account | null>(null);
  useEffect(() => { const ac = new AbortController(); setAcc(null);
    l21Api.account(run.runId, { model, start, qty: st.qty, slip: st.slip, h: st.h }, ac.signal).then(setAcc).catch(() => undefined); return () => ac.abort(); }, [run.runId, model, start, st.qty, st.slip, st.h]);
  const label = run.models.find((m) => m.key === model)?.label ?? model;
  return <AccountPanel acc={acc} profile={run.profile} id={model} prefix="l21" color={MODEL_COLOR[model]} label={label} start={start} h={st.h} day={st.day} onDay={(d) => onState({ day: d })} />;
}

/** Konto als Kalender (Start bis Tag h), Tagesangaben, Kurve mit Verlustgrenzen – gemeinsam für 21 Tage und V3. */
export function AccountPanel({ acc, profile, id, prefix, color, label, start, h, day, onDay }: { acc: L21Account | null; profile: L21Run["profile"]; id: string; prefix: string;
  color?: string; label: string; start: string; h: number; day: string | null; onDay: (d: string) => void }) {
  const days = (acc?.result.days ?? []) as unknown as TrDay[];
  const opt = useMemo(() => (acc ? equityOption(profile, days, days.length, null) : null), [acc]); // eslint-disable-line react-hooks/exhaustive-deps
  const cells = calendar21(start, h);
  const weeks = Math.max(...cells.map((c) => c.week)) + 1;
  const sel = day && cells.some((c) => c.day === day) ? day : null;
  const info = acc && sel ? dayInfo(acc, sel) : null;
  return (
    <Card title={<span><b style={{ color }}>{id}</b> {label}</span>} testid={`${prefix}-acc-${id}`}
      right={acc && <span className="text-[12px]">Evaluation: <b className={acc.result.evalStatus === "bestanden" ? "text-[var(--key)]" : acc.result.evalStatus === "verloren" ? "text-[var(--red)]" : "text-[var(--fg)]"}>
        {acc.result.evalStatus === "unvollständig" ? "offen" : acc.result.evalStatus}</b>{acc.result.passDay ? ` am ${dm(acc.result.passDay)}` : ""}</span>}>
      {!acc ? <p className="text-[12px] text-[var(--fg-dim)]">Lade Konto …</p> : <>
        <div className="grid grid-cols-7 gap-1 text-[11px]" role="grid" aria-label={`Kalender ab Start bis Tag ${h}`}>
          {["Mo", "Di", "Mi", "Do", "Fr", "Sa", "So"].map((d) => <div key={d} className="text-center text-[var(--fg-faint)]">{d}</div>)}
          {Array.from({ length: weeks * 7 }, (_, i) => {
            const c = cells.find((x) => x.week * 7 + x.dow === i);
            if (!c) return <div key={i} />;
            const d = dayInfo(acc, c.day);
            const tone = d.dayPnl == null ? "border-[var(--line)] text-[var(--fg-faint)]" : !d.traded ? "border-[var(--line-2)] text-[var(--fg-dim)]"
              : d.dayPnl > 0 ? "border-[var(--key)] text-[var(--key)]" : "border-[var(--red)] text-[var(--red)]";
            const sup = acc.result.taken.some((t) => t.day === c.day && t.kind !== "V1");
            const blocked = (acc.result.events ?? []).some((e) => e.day === c.day && e.kind === "Übersprungen");
            return (
              <button key={i} onClick={() => onDay(c.day)} data-testid={`${prefix}-cal-${id}-${c.day}`} aria-pressed={sel === c.day}
                className={cn("flex h-12 flex-col items-start rounded border px-1 py-0.5 text-left", tone, sel === c.day && "ring-1 ring-[var(--cyan)]")}>
                <span className="text-[10px] text-[var(--fg-dim)]">{dm(c.day)}{sup && <span className="ml-0.5 text-[var(--cyan)]" title="Ergänzungstrade">◆</span>}
                  {blocked && <span className="ml-0.5 text-[var(--gold)]" title="Signal gesperrt">■</span>}</span>
                <span className="mono text-[11px] font-semibold">{d.dayPnl == null ? "–" : d.traded ? `${d.dayPnl > 0 ? "+" : ""}${Math.round(d.dayPnl)}` : "0"}</span>
                {d.status === "EVALUATION_PASSED" && <span className="text-[9px] text-[var(--key)]">bestanden</span>}
              </button>
            );
          })}
        </div>
        {info && (
          <dl className="mt-2 grid grid-cols-[130px_minmax(0,1fr)] gap-x-2 gap-y-0.5 rounded border border-[var(--line)] bg-[var(--bg-2)] p-2 text-[12px]" data-testid={`${prefix}-day-${id}`}>
            <dt className="text-[var(--fg-dim)]">Tag</dt><dd className="mono">{info.day}{info.status ? ` · ${info.status}` : " · kein Handelstag / keine Session"}</dd>
            <dt className="text-[var(--fg-dim)]">Tages-PnL</dt><dd className="mono">{info.dayPnl == null ? "–" : sgn(info.dayPnl)}</dd>
            <dt className="text-[var(--fg-dim)]">Rest bis Bestehen</dt><dd className="mono">{info.remaining == null ? "–" : money(info.remaining)}</dd>
            <dt className="text-[var(--fg-dim)]">Bester Tag · Consistency</dt><dd className="mono">{info.best == null ? "–" : money(info.best)} · {info.consistency == null ? "–" : `${info.consistency.toLocaleString("de-DE")} %`}</dd>
            <dt className="text-[var(--fg-dim)]">Setups</dt><dd>{info.setups.length ? info.setups.join(" · ") : "kein Einstieg"}</dd>
            <dt className="text-[var(--fg-dim)]">Sperrgrund</dt><dd className="text-[var(--gold)]">{info.block ?? "–"}</dd>
          </dl>
        )}
        {opt && <Chart option={opt as echarts.EChartsOption} height={240} label={`Kontoverlauf ${id}`} testid={`${prefix}-curve-${id}`} />}
        <p className="text-[11px] text-[var(--fg-dim)]">{acc.result.taken.filter((t) => t.phase === "Evaluation").length} Einstiege ({acc.result.taken.filter((t) => t.kind !== "V1").length} Ergänzung) · Veto {acc.result.vetoes} ·
          Gap-Überschreitung {acc.result.gapOverruns} · Stichtag {acc.cutoff}</p>
      </>}
    </Card>
  );
}

// ------------------------------------------------------------------ Fortlaufend + Mehrwert
function ContTab({ run }: { run: L21Run }) {
  const rows = run.continuous.map((c) => [<span key="m"><b style={{ color: MODEL_COLOR[c.model] }}>{c.model}</b> · {c.slip} Tick</span>, c.trades, c.supplement, sgn(c.net), c.pf ?? "–",
    `${c.winRate.toLocaleString("de-DE")} %`, money(c.maxDd), c.lossStreak, c.activeDays, `${c.greenDays} / ${c.redDays}`, c.noSignalDays, sgn(c.netLondon), sgn(c.netNy), sgn(c.netWithoutBest5),
    Object.entries(c.blocks).map(([k, v]) => `${BLOCK_LABEL[k] ?? k} ${v}`).join(" · ") || "–"]);
  const add = run.added.map((a) => [`${a.model} − ${a.base} · ${a.slip} Tick`, sgn(a.netDiff), `${a.suppTrades} / ${money(a.suppNet)}`, `${a.displacedV1} / ${money(a.displacedV1Net)}`,
    `${a.extraGreenDays} / ${money(a.extraGreenNet)}`, `${a.extraRedDays} / ${money(a.extraRedNet)}`, `${a.shiftDays} / ${money(a.shiftNet)}`, `${a.v1FreeSuppDays} von ${a.v1FreeDays} / ${money(a.v1FreeSuppNet)}`]);
  return (
    <div className="space-y-3">
      <Card title="Fortlaufende Strategie (gleiche Tagessteuerung, ohne Kontoregeln, 1 MNQ, Gebühr 0,50 USD/Seite)" testid="l21-cont">
        <Table head={["Modell", "Trades", "Ergänzung", "Netto", "PF", "Trefferquote", "Max. DD", "Verlustserie", "aktive Tage", "Gewinn-/Verlusttage", "Tage ohne Signal", "London", "New York", "ohne 5 beste Tage", "Sperren"]} rows={rows} />
      </Card>
      <Card title="Mehrwert der Ergänzung (fortlaufend)" testid="l21-added">
        <Table head={["Vergleich", "Netto-Differenz", "Ergänzung Trades / Netto", "verdrängte V1 / Netto", "zusätzliche Gewinntage", "zusätzliche Verlusttage", "verschobene Tage / Δ", "V1-freie Tage mit Ergänzung (Rückblick)"]} rows={add} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">V1-freie Tage sind nur rückblickend bekannt; die Steuerung entscheidet morgens nie mit diesem Wissen.</p>
      </Card>
      <Card title="Monate (1 Tick)">
        <Table head={["Monat", ...run.models.map((m) => m.key)]} rows={Object.keys(run.continuous[0]?.months ?? {}).map((mo) => [mo, ...run.models.map((m) => {
          const c = run.continuous.find((x) => x.model === m.key && x.slip === 1); return c?.months[mo] != null ? sgn(c.months[mo]) : "–"; })])} />
      </Card>
    </div>
  );
}

// ------------------------------------------------------------------ Übergänge
function TransTab({ run, st, onState }: { run: L21Run; st: L21State; onState: On }) {
  const l = run.transitions.filter((t) => t.h === st.h || (st.h === 21 && t.h === -21));
  return (
    <Card title={`Übergänge je Start (3 MNQ, 1 Tick, offen sicher) · Tag ${st.h}`} testid="l21-trans">
      <Table head={["Vergleich", "Starts", "neu bestanden", "Bestehen verpasst", "neu verloren", "Verlust verhindert", "unverändert", "versch. Handelstage dahinter"]}
        rows={l.map((t) => [`${t.model} gegen ${t.base}${t.h === -21 ? " (30-Tage-Starts)" : ""}`, t.n, t.newlyPassed, t.passMissed, t.newlyLost, t.lossPrevented, t.unchanged, t.distinctDays])} />
      <div className="mt-2 space-y-1 text-[12px]">
        {l.filter((t) => t.h > 0).flatMap((t) => [["neu bestanden", t.newlyPassedStarts], ["Bestehen verpasst", t.passMissedStarts], ["neu verloren", t.newlyLostStarts]].filter(([, s]) => (s as string[]).length > 0)
          .map(([k, s]) => (
            <div key={`${t.model}${t.base}${k}`} className="flex flex-wrap items-center gap-1"><span className="text-[var(--fg-dim)]">{t.model}/{t.base} {k as string}:</span>
              {(s as string[]).slice(0, 12).map((d) => <button key={d} onClick={() => onState({ tab: "konto", start: d, model: t.model === "M1" ? "M4" : t.model })} className="mono rounded border border-[var(--line-2)] px-1 text-[var(--cyan)]">{d}</button>)}
            </div>)))}
      </div>
      <p className="mt-2 text-[11px] text-[var(--fg-dim)]">Überlappende Fenster teilen dieselben Handelstage – die letzte Spalte zeigt, auf wie vielen verschiedenen Tagen die Unterschiede tatsächlich beruhen.</p>
    </Card>
  );
}

// ------------------------------------------------------------------ Replay (1m + 5m synchron, ohne Zukunft)
function ReplayTab({ run, st, onState }: { run: L21Run; st: L21State; onState: On }) {
  const sigs = run.sessions.filter((s) => s.priceSignal);
  const key = st.replay ?? (run.examples[0] ? `${run.examples[0].day}|${run.examples[0].session}` : sigs[0] ? `${sigs[0].day}|${sigs[0].session}` : null);
  const [day, session] = key ? key.split("|") : [null, null];
  const [rp, setRp] = useState<L21Replay | null>(null);
  const [play, setPlay] = useState(false);
  useEffect(() => { if (!day || !session) return; const ac = new AbortController(); setRp(null); l21Api.replay(run.runId, day, session, ac.signal).then(setRp).catch(() => undefined); return () => ac.abort(); }, [run.runId, day, session]);
  const last = rp ? rp.bars.length - 1 : 0;
  const step = st.step == null ? last : Math.min(st.step, last);
  useEffect(() => { if (!play || !rp) return; const t = setInterval(() => { onState({ step: Math.min(last, step + 1) }); if (step + 1 >= last) setPlay(false); }, 350); return () => clearInterval(t); }, [play, step, last, rp]); // eslint-disable-line react-hooks/exhaustive-deps
  const v = rp ? replayAt(rp, step, !st.nodelta) : null;
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2">
        <label className="flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">Session
          <select value={key ?? ""} onChange={(e) => onState({ replay: e.target.value, step: null })} data-testid="l21-replay-sel" className="h-7 max-w-[420px] rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[var(--fg)]">
            {run.examples.filter((e) => e.day).map((e) => <option key={`ex${e.kind}`} value={`${e.day}|${e.session}`}>{`${e.kind}: ${e.day} ${e.session}`}</option>)}
            {sigs.map((s) => <option key={`${s.day}${s.session}`} value={`${s.day}|${s.session}`}>{`${s.day} ${s.session} · ${s.long ? "Long" : "Short"} · ${s.deltaSignal ? "mit Delta" : "nur Preis"}`}</option>)}
          </select></label>
        <Seg label="Signal" value={st.nodelta ? "p" : "d"} onChange={(x) => onState({ nodelta: x === "p" })} opts={[{ key: "d", label: "mit Delta (OIP-D)" }, { key: "p", label: "ohne Delta (OIP-P)" }]} testid="l21-replay-variant" />
      </div>
      {run.examples.find((e) => `${e.day}|${e.session}` === key) && <p className="text-[12px] text-[var(--fg-dim)]">{run.examples.find((e) => `${e.day}|${e.session}` === key)!.text}</p>}
      {!rp || !v ? <p className="text-[12px] text-[var(--fg-dim)]">Lade Replay …</p> : <>
        <div className="flex flex-wrap items-center gap-2" data-testid="l21-replay-controls">
          <button onClick={() => onState({ step: Math.max(0, step - 1) })} className="h-7 rounded border border-[var(--line-2)] px-2 text-[12px]" aria-label="Eine Kerze zurück">◀</button>
          <button onClick={() => setPlay(!play)} className="h-7 rounded border border-[var(--cyan)] px-3 text-[12px] text-[var(--cyan)]">{play ? "Pause" : "Abspielen"}</button>
          <button onClick={() => onState({ step: Math.min(last, step + 1) })} className="h-7 rounded border border-[var(--line-2)] px-2 text-[12px]" aria-label="Eine Kerze vor">▶</button>
          <input type="range" min={0} max={last} value={step} onChange={(e) => onState({ step: Number(e.target.value) })} className="w-64" data-testid="l21-replay-step" aria-label="Kerze" />
          <span className="mono text-[12px] text-[var(--fg)]">{v.now?.slice(11, 16)} UTC · Kerze {step + 1}/{last + 1}</span>
        </div>
        <div className="grid gap-1 text-[12px] md:grid-cols-5" data-testid="l21-replay-state">
          <State k="Eröffnungsrange" v={v.range ? `${rp.rangeLow} – ${rp.rangeHigh}` : "noch nicht bekannt"} />
          <State k="Aktivierung (5m)" v={v.activation ? `${rp.long ? "Long" : "Short"} ${v.activation.slice(11, 16)}` : "–"} />
          <State k="Pullback" v={v.pullback ? v.pullback.slice(11, 16) : "–"} />
          <State k="Bestätigung" v={v.confirm ? v.confirm.slice(11, 16) : "–"} />
          <State k="Signal" v={v.signal ? `${v.signal.long ? "Long" : "Short"} @ ${v.signal.refPrice} · Stop ${v.signal.stop}` : (step >= last ? (st.nodelta ? rp.priceBlock : rp.deltaBlock) ?? "–" : "–")} />
        </div>
        <Chart option={oneMinOption(rp, step, !st.nodelta)} height={380} label="1-Minuten-Kerzen mit VWAP, Range, Signal" testid="l21-replay-1m" />
        <Chart option={fiveMinOption(rp, step)} height={200} label="5-Minuten-Kerzen" testid="l21-replay-5m" />
      </>}
    </div>
  );
}
export function State({ k, v }: { k: string; v: string }) {
  return <div className="rounded border border-[var(--line)] bg-[var(--bg-2)] px-2 py-1"><div className="text-[10px] text-[var(--fg-dim)]">{k}</div><div className="mono text-[var(--fg)]">{v}</div></div>;
}

const hm = (t: string) => t.slice(11, 16);
/** Noch nicht bekannte Kerze: leerer Platzhalter (ECharts-Kerzen vertragen kein null). */
const HIDDEN = ["-", "-", "-", "-"];
const tip = { backgroundColor: C.panel, borderColor: C.line2, textStyle: { color: C.fg, fontSize: 11 } };
const ax = { color: C.axis, fontSize: 10, hideOverlap: true };
/** 1m-Kerzen, VWAP, Delta (eigenes Raster), Range/Signal/Fill/Stop/Ziel – nur bis zum Schluss der aktuellen Kerze. */
export function oneMinOption(r: L21Replay, step: number, withDelta: boolean): echarts.EChartsOption {
  const v = replayAt(r, step, withDelta);
  const n = v.bars.length;
  const x = r.bars.map((b) => hm(b.t));
  const cut = <T,>(f: (i: number) => T) => r.bars.map((_, i) => (i < n ? f(i) : null));
  const lines: object[] = [];
  if (v.range && r.rangeHigh != null && r.rangeLow != null)
    lines.push({ name: "Range-Hoch", yAxis: r.rangeHigh, lineStyle: { color: C.gold, type: "dashed" } }, { name: "Range-Tief", yAxis: r.rangeLow, lineStyle: { color: C.gold, type: "dashed" } });
  const tr = r.trades.filter((t) => v.trades.some((k) => k.id === t.id));
  for (const t of tr) {
    lines.push({ name: `${t.kind} Stop`, yAxis: t.stop, lineStyle: { color: C.red, type: "solid", width: 1 } });
    if (t.target != null) lines.push({ name: `${t.kind} Ziel`, yAxis: t.target, lineStyle: { color: C.green, type: "solid", width: 1 } });
  }
  const pts: object[] = [];
  const idx = (t: string | null) => (t ? r.bars.findIndex((b) => b.t === t) : -1);
  if (v.activation) pts.push({ name: "Impuls", coord: [idx(v.activation), r.bars[idx(v.activation)].close], itemStyle: { color: C.gold }, value: "5m" });
  if (v.pullback) pts.push({ name: "Pullback", coord: [idx(v.pullback), r.long ? r.bars[idx(v.pullback)].low : r.bars[idx(v.pullback)].high], itemStyle: { color: C.violet }, value: "P" });
  if (v.signal && v.confirm) pts.push({ name: "Signal", coord: [idx(v.confirm), v.signal.refPrice], itemStyle: { color: C.balance }, value: "S" });
  for (const t of tr) {
    const ei = r.bars.findIndex((b) => b.t === t.entryUtc);
    if (ei >= 0) pts.push({ name: `Fill ${t.kind}`, coord: [ei, t.entry], itemStyle: { color: C.fg }, value: "F" });
    const k = v.trades.find((q) => q.id === t.id);
    if (k?.exited) { const xi = r.bars.findIndex((b) => b.t >= t.exitUtc); pts.push({ name: `Ausstieg ${t.exitReason}`, coord: [xi >= 0 ? xi - 1 : n - 1, t.exit], itemStyle: { color: t.net1 >= 0 ? C.green : C.red }, value: "X" }); }
  }
  return {
    animation: false, tooltip: { ...tip, trigger: "axis" }, axisPointer: { link: [{ xAxisIndex: "all" }] },
    grid: [{ left: 64, right: 16, top: 10, height: 250 }, { left: 64, right: 16, top: 280, height: 70 }],
    xAxis: [{ type: "category", data: x, axisLabel: ax, gridIndex: 0 }, { type: "category", data: x, axisLabel: ax, gridIndex: 1 }],
    yAxis: [{ scale: true, axisLabel: ax, splitLine: { lineStyle: { color: C.grid } }, gridIndex: 0 }, { scale: true, axisLabel: ax, splitLine: { show: false }, gridIndex: 1 }],
    series: [
      { name: "1m", type: "candlestick", data: r.bars.map((b, i) => (i < n ? [b.open, b.close, b.low, b.high] : HIDDEN)) as never,
        itemStyle: { color: C.green, color0: C.red, borderColor: C.green, borderColor0: C.red },
        markLine: { symbol: "none", silent: true, label: { color: C.dim, fontSize: 9, formatter: "{b}", position: "insideEndTop" }, data: lines as never },
        markPoint: { symbol: "pin", symbolSize: 30, label: { fontSize: 9, color: "#08111d", formatter: "{c}" }, data: pts as never } },
      { name: "VWAP", type: "line", data: cut((i) => r.bars[i].vwap), showSymbol: false, lineStyle: { color: C.balance, width: 1.5 }, connectNulls: false },
      { name: "Delta", type: "bar", xAxisIndex: 1, yAxisIndex: 1, data: cut((i) => (r.bars[i].delta == null ? null : { value: r.bars[i].delta, itemStyle: { color: (r.bars[i].delta ?? 0) >= 0 ? C.green : C.red } })) as never },
    ],
  };
}
export function fiveMinOption(r: L21Replay, step: number): echarts.EChartsOption {
  const now = replayAt(r, step).now ?? "";
  const known = r.fives.map((f) => f.close <= now);
  return {
    animation: false, tooltip: { ...tip, trigger: "axis" }, grid: { left: 64, right: 16, top: 10, bottom: 24 },
    xAxis: { type: "category", data: r.fives.map((f) => hm(f.t)), axisLabel: ax }, yAxis: { scale: true, axisLabel: ax, splitLine: { lineStyle: { color: C.grid } } },
    series: [{ name: "5m (nur abgeschlossene)", type: "candlestick", data: r.fives.map((f, i) => (known[i] ? [f.open, f.closePx, f.low, f.high] : HIDDEN)) as never,
      itemStyle: { color: C.green, color0: C.red, borderColor: C.green, borderColor0: C.red },
      markLine: { symbol: "none", silent: true, label: { color: C.dim, fontSize: 9, formatter: "{b}" },
        data: (r.rangeKnownAt && r.rangeKnownAt <= now && r.rangeHigh != null ? [{ name: "Range-Hoch", yAxis: r.rangeHigh }, { name: "Range-Tief", yAxis: r.rangeLow }] : []) as never,
        lineStyle: { color: C.gold, type: "dashed" } } }],
  };
}

// ------------------------------------------------------------------ Prüfung & Regeln
function CheckTab({ run, onState }: { run: L21Run; onState: On }) {
  return (
    <div className="grid gap-3 xl:grid-cols-2">
      <Card title="Prüfungen" testid="l21-checks">
        <ul className="space-y-1 text-[12px]">{run.checks.map((c, i) => <li key={i} className="flex gap-2"><span className={c.ok ? "text-[var(--key)]" : "text-[var(--red)]"}>{c.ok ? "✓" : "✗"}</span>
          <span className="text-[var(--fg)]">{c.name}</span><span className="mono ml-auto text-[var(--fg-dim)]">{c.actual}</span></li>)}</ul>
      </Card>
      <Card title="Abdeckung OIP (448 Sessions)" testid="l21-coverage">
        <Table head={["Kennzahl", "Anzahl"]} rows={Object.entries(run.coverage).map(([k, v]) => [k, v])} />
      </Card>
      <Card title="Warum kein Signal (Preisregel)"><Table head={["Grund", "Sessions"]} rows={Object.entries(run.priceBlocks).sort((a, b) => b[1] - a[1]).map(([k, v]) => [k, v])} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Delta verwirft zusätzlich: {Object.entries(run.deltaBlocks).map(([k, v]) => `${k} ${v}`).join(" · ") || "–"}</p></Card>
      <Card title="Startfenster und Beispiele">
        <p className="text-[12px] text-[var(--fg)]">Starts je Stichtag: {Object.entries(run.startsPerH).map(([k, v]) => `${k}: ${v}`).join(" · ")}</p>
        <ul className="mt-1 space-y-1 text-[12px]">{run.examples.map((e, i) => <li key={i}><button onClick={() => onState({ tab: "replay", replay: `${e.day}|${e.session}`, step: null })} className="text-left text-[var(--cyan)]">{e.kind}: {e.text}</button></li>)}</ul>
        <ul className="mt-2 list-disc pl-4 text-[11px] text-[var(--fg-dim)]">{run.notes.map((n, i) => <li key={i}>{n}</li>)}</ul>
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Nicht überlappende 21-Tage-Fenster: {run.nonOverlap.map((w) => `${dm(w.start)}: ${Object.entries(w.eval).filter(([, s]) => s === "bestanden").map(([k]) => k).join("/") || "keins"}`).join(" · ")}</p>
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Regeln: docs/LUCID_21D_FREEZE.md (vor dem Lauf festgelegt).</p>
      </Card>
    </div>
  );
}
