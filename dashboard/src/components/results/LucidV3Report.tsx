// Bericht „LucidFlex Adaptive Trader V3“ (docs/LUCID_V3_FREEZE.md): Kopfzahlen, 21-Tage-Konto (Kalender, Equity + Verlustgrenzen), Regelvergleich D0–D5,
// entfernte/gesperrte Trades, Kombination A/B/C, Gründe je Fenster, Robustheit, Replay. Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { useEffect, useMemo, useState } from "react";
import type * as echarts from "echarts";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import type { L21Outcome, L21Replay } from "@/lib/l21Api";
import { replayAt } from "@/lib/l21Api";
import { lv3Api, headV3, ruleRows, reasonRows, aggV3, contV3, cfgKey, BASE_CFG, VARIANT_COLOR, BLOCK_LABEL_V3, REASON_LABEL,
  type V3Run, type V3Account, type V3Window } from "@/lib/lv3Api";
import { Card, Chip, Seg, Table, Tile } from "./LucidFlexReport";
import { Chart, C } from "./LucidTraderCharts";
import { AccountPanel, State, oneMinOption, fiveMinOption } from "./Lucid21Report";

export type V3Tab = "konto" | "regeln" | "trades" | "kombi" | "fenster" | "robust" | "replay" | "pruefung";
export const V3_TABS: { key: V3Tab; label: string }[] = [
  { key: "konto", label: "Konto · 21 Tage" }, { key: "regeln", label: "Tagessteuerung" }, { key: "trades", label: "Gesperrte Trades" }, { key: "kombi", label: "Kombination" },
  { key: "fenster", label: "Warum nicht schneller" }, { key: "robust", label: "Robustheit" }, { key: "replay", label: "Replay" }, { key: "pruefung", label: "Prüfung" },
];
export interface V3State { tab: V3Tab; combo: string; variant: string; qty: number; slip: number; wh: number; start: string | null; day: string | null; replay: string | null;
  step: number | null; nodelta: boolean }
type On = (x: Partial<V3State>) => void;
const pct = (n: number, d: number) => (d > 0 ? `${((100 * n) / d).toLocaleString("de-DE", { maximumFractionDigits: 1 })} %` : "–");
const nN = (n: number, d: number) => <span>{n}<span className="text-[var(--fg-faint)]"> / {d}</span></span>;
const sgn = (v: number) => <span className={v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : ""}>{v > 0 ? "+" : ""}{money(v)}</span>;
const de = (n: number | null | undefined, f = 1) => (n == null ? "–" : n.toLocaleString("de-DE", { maximumFractionDigits: f }));
const dm = (d: string) => d.slice(5).split("-").reverse().join(".");
const tip = { backgroundColor: C.panel, borderColor: C.line2, textStyle: { color: C.fg, fontSize: 11 } };
const ax = { color: C.axis, fontSize: 10, hideOverlap: true };

export function LucidV3Report({ runId, state, onState, onBack }: { runId: string; state: V3State; onState: On; onBack: () => void }) {
  const [run, setRun] = useState<V3Run | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { const ac = new AbortController(); lv3Api.run(runId, ac.signal).then(setRun).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId]);
  if (err) return <div className="space-y-2"><button onClick={onBack} className="text-[13px] text-[var(--key)]">← Alle Ergebnisse</button><p role="alert" className="text-[var(--red)]">{err}</p></div>;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Lauf …</p>;
  const st = state;
  const cfg = cfgKey(st.combo, st.variant);
  const hd = headV3(run, cfg, st.qty, st.slip), h0 = headV3(run, BASE_CFG, st.qty, st.slip);
  const robustN = run.robust.filter((r) => r.robust).length;
  return (
    <div className="space-y-3" data-testid="v3-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="v3-back">← Alle Ergebnisse</button>
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-[16px] font-semibold text-[var(--fg)]">LucidFlex Adaptive Trader V3 · Tagessteuerung × Kombination</h2>
        <Chip>{run.runId}</Chip>
        <span data-testid="v3-verdict" className={cn("rounded-full border px-2.5 py-0.5 text-[12px] font-semibold", robustN === 0 ? "border-[var(--red)] text-[var(--red)]" : "border-[var(--key)] text-[var(--key)]")}>
          {robustN === 0 ? "✗ keine robuste Verbesserung" : `✓ ${robustN} robust`}</span>
        <Chip tone="gold">nur Simulation · keine Live-Freigabe</Chip>
      </div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2" data-testid="v3-keybar">
        <Seg label="Kombination" value={st.combo} onChange={(v) => onState({ combo: v })} opts={run.config.combos.map((c) => ({ key: c.key, label: `${c.key} ${c.key === "A" ? "V1" : c.key === "B" ? "+OIP" : "+OIP Δ"}` }))} testid="v3-combo" />
        <Seg label="Tagessteuerung" value={st.variant} onChange={(v) => onState({ variant: v })} opts={run.config.variants.map((v) => ({ key: v.key, label: v.key }))} testid="v3-variant" />
        <Seg label="Größe" value={st.qty} onChange={(v) => onState({ qty: v })} opts={run.config.contracts.map((q) => ({ key: q, label: `${q} MNQ` }))} testid="v3-qty" />
        <Seg label="Slippage" value={st.slip} onChange={(v) => onState({ slip: v })} opts={run.config.slipTicks.map((s) => ({ key: s, label: `${s} Tick` }))} testid="v3-slip" />
        <span className="text-[12px] text-[var(--fg)]" data-testid="v3-cfg-label">{run.cfgs.find((c) => c.key === cfg)?.label}</span>
      </div>
      {hd && h0 && (
        <div className="grid grid-cols-2 gap-2 md:grid-cols-3 xl:grid-cols-6" data-testid="v3-top">
          <Tile label="3 Wochen · bestanden bis Tag 21" value={nN(hd.threeWeeks.passed, hd.threeWeeks.n)} cls={hd.threeWeeks.passed > 0 ? "text-[var(--key)]" : undefined} sub={<>A-D0: {h0.threeWeeks.passed}</>} />
          <Tile label="Monat · bestanden bis Tag 30" value={nN(hd.month.passed, hd.month.n)} cls={hd.month.passed > 0 ? "text-[var(--key)]" : undefined} sub={<>A-D0: {h0.month.passed}</>} />
          <Tile label="Kontoverluste (21 / 30 / 60)" value={`${hd.lost.h21} / ${hd.lost.h30} / ${hd.lost.h60}`} cls={hd.lost.h60 > 0 ? "text-[var(--red)]" : undefined} sub={<>A-D0: {h0.lost.h21} / {h0.lost.h30} / {h0.lost.h60}</>} />
          <Tile label="Ø Dauer bis Bestehen (≤ 60 Tage)" value={hd.avgDays == null ? "–" : `${de(hd.avgDays)} Tage`} sub={<>A-D0: {de(h0.avgDays)}</>} />
          <Tile label="Max. Drawdown im 21-Tage-Fenster" value={money(hd.maxDd)} sub={<>Ø {money(hd.meanDd)} · A-D0 {money(h0.maxDd)}</>} />
          <Tile label="Erste Auszahlung (≤ 60 Tage)" value={nN(hd.firstPayout.count, hd.firstPayout.n)} sub={<>Median {de(hd.firstPayout.medianDays)} Tage · Trader Ø {money(hd.firstPayout.traderMean)}</>} />
        </div>
      )}
      <div className="flex flex-wrap gap-1 border-b border-[var(--line)]" role="tablist">
        {V3_TABS.map((t) => (
          <button key={t.key} role="tab" aria-selected={st.tab === t.key} onClick={() => onState({ tab: t.key })} data-testid={`v3-tab-${t.key}`}
            className={cn("-mb-px border-b-2 px-3 py-1.5 text-[13px]", st.tab === t.key ? "border-[var(--cyan)] text-[var(--fg)]" : "border-transparent text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{t.label}</button>
        ))}
      </div>
      {st.tab === "konto" && <AccountTab run={run} cfg={cfg} st={st} onState={onState} />}
      {st.tab === "regeln" && <RulesTab run={run} st={st} onState={onState} />}
      {st.tab === "trades" && <TradesTab run={run} cfg={cfg} onState={onState} />}
      {st.tab === "kombi" && <ComboTab run={run} st={st} />}
      {st.tab === "fenster" && <WindowTab run={run} cfg={cfg} st={st} onState={onState} />}
      {st.tab === "robust" && <RobustTab run={run} cfg={cfg} />}
      {st.tab === "replay" && <ReplayTab run={run} cfg={cfg} st={st} onState={onState} />}
      {st.tab === "pruefung" && <CheckTab run={run} />}
    </div>
  );
}

// ------------------------------------------------------------------ Konto: Kalender + Equity + Verlustgrenzen, Basis | Auswahl
function AccountTab({ run, cfg, st, onState }: { run: V3Run; cfg: string; st: V3State; onState: On }) {
  const [outs, setOuts] = useState<L21Outcome[] | null>(null);
  useEffect(() => { const ac = new AbortController(); lv3Api.outcomes(run.runId, cfg, st.wh, ac.signal).then(setOuts).catch(() => setOuts([])); return () => ac.abort(); }, [run.runId, cfg, st.wh]);
  const starts = outs?.map((o) => o.start) ?? [];
  const passed = outs?.filter((o) => o.eval === "bestanden").map((o) => o.start) ?? [];
  const start = st.start && starts.includes(st.start) ? st.start : passed[0] ?? starts[0] ?? null;
  const left = cfg === BASE_CFG ? "A-ALT" : BASE_CFG;
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2">
        <label className="flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">Start
          <select value={start ?? ""} onChange={(e) => onState({ start: e.target.value, day: null })} data-testid="v3-start" className="h-7 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[var(--fg)]">
            {starts.map((s) => <option key={s} value={s}>{s}{passed.includes(s) ? " ✓" : ""}</option>)}</select></label>
        <Seg label="Kalender" value={st.wh} onChange={(v) => onState({ wh: v, start: null, day: null })} opts={[21, 30].map((h) => ({ key: h, label: `${h} Tage` }))} testid="v3-wh" />
        <span className="text-[11px] text-[var(--fg-dim)]">✓ = bestanden · ◆ Ergänzung · ■ gesperrt</span>
      </div>
      {start && <div className="grid gap-3 xl:grid-cols-2">
        <AccountCol run={run} cfg={left} start={start} st={st} onState={onState} />
        <AccountCol run={run} cfg={cfg} start={start} st={st} onState={onState} />
      </div>}
    </div>
  );
}

function AccountCol({ run, cfg, start, st, onState }: { run: V3Run; cfg: string; start: string; st: V3State; onState: On }) {
  const [acc, setAcc] = useState<V3Account | null>(null);
  useEffect(() => { const ac = new AbortController(); setAcc(null);
    lv3Api.account(run.runId, { cfg, start, qty: st.qty, slip: st.slip, h: st.wh }, ac.signal).then(setAcc).catch(() => undefined); return () => ac.abort(); }, [run.runId, cfg, start, st.qty, st.slip, st.wh]);
  const sk = (acc?.skipped ?? []).filter((s) => s.code !== "POSITION_OPEN");
  return (
    <div className="space-y-2">
      <AccountPanel acc={acc} profile={run.profile} id={cfg} prefix="v3" color={VARIANT_COLOR[cfg.split("-")[1]]} label={run.cfgs.find((c) => c.key === cfg)?.label ?? cfg}
        start={start} h={st.wh} day={st.day} onDay={(d) => onState({ day: d })} />
      {sk.length > 0 && <Card title={`Gesperrt in diesem Konto (${sk.length})`} testid={`v3-acc-skips-${cfg}`}>
        <Table head={["Tag", "Session", "Setup", "Sperre", "Netto 1 MNQ"]} rows={sk.map((s) => [dm(s.day), s.session, s.kind, BLOCK_LABEL_V3[s.code] ?? s.code, sgn(s.net1)])}
          onRow={(i) => onState({ tab: "replay", replay: `${sk[i].day}|${sk[i].session}`, step: null })} />
      </Card>}
    </div>
  );
}

// ------------------------------------------------------------------ Tagessteuerung D0–D5 + Effektzerlegung
function RulesTab({ run, st, onState }: { run: V3Run; st: V3State; onState: On }) {
  const rows = ruleRows(run, st.combo, st.qty, st.slip);
  const p1 = run.phase1;
  const opt: echarts.EChartsOption = {
    animation: false, tooltip: { ...tip, trigger: "axis" }, legend: { top: 0, textStyle: { color: C.dim, fontSize: 11 } }, grid: { left: 40, right: 12, top: 28, bottom: 24 },
    xAxis: { type: "category", data: rows.map((r) => r.variant.key), axisLabel: ax }, yAxis: { type: "value", axisLabel: ax, splitLine: { lineStyle: { color: C.grid } } },
    series: [
      { name: "Tag 21", type: "bar", data: rows.map((r) => r.passed21), itemStyle: { color: C.balance, borderRadius: [3, 3, 0, 0] } },
      { name: "Tag 30", type: "bar", data: rows.map((r) => r.passed30), itemStyle: { color: C.green, borderRadius: [3, 3, 0, 0] } },
      { name: "Tag 60", type: "bar", data: rows.map((r) => r.passed60), itemStyle: { color: C.gold, borderRadius: [3, 3, 0, 0] } },
    ],
  };
  return (
    <div className="space-y-3">
      <Card title={`Regelvergleich · Kombination ${st.combo} · Konten ${st.qty} MNQ · ${st.slip} Tick`} testid="v3-rules">
        <Table head={["Regel", "Trades", "Netto 1/2/3 Ticks", "Δ zu D0", "Max. DD", "Gewinn-/Verlusttage", "gesperrt G/V · Netto", "bestanden 21 / 30 / 60", "verloren 60", "MC 21 / 30", "p Holm", "robust"]}
          rows={rows.map((r) => [<span key="v"><b style={{ color: VARIANT_COLOR[r.variant.key] }}>{r.variant.key}</b> {r.variant.label}</span>, r.trades,
            <span key="n" className="mono">{r.net.map((x) => money(x)).join(" / ")}</span>, sgn(r.diff), money(r.maxDd), `${r.green} / ${r.red}`,
            `${r.blockedWin}/${r.blockedLoss} · ${money(r.blockedNet)}`, <span key="p" className="mono">{r.passed21} / {r.passed30} / {r.passed60}<span className="text-[var(--fg-faint)]"> von {r.n21}</span></span>,
            <span key="l" className={r.lost60 > 0 ? "text-[var(--red)]" : ""}>{r.lost60}</span>,
            r.mc21 == null ? "–" : `${de(r.mc21 * 100)} / ${de((r.mc30 ?? 0) * 100)} %`, r.pHolm == null ? "Basis" : de(r.pHolm, 3),
            r.robust == null ? "–" : r.robust ? <span key="r" className="text-[var(--key)]">✓</span> : <span key="r" className="text-[var(--red)]">✗</span>])}
          onRow={(i) => onState({ variant: rows[i].variant.key })} hi={rows.findIndex((r) => r.variant.key === st.variant)} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Fortlaufend 1 MNQ · Konten feste Starts · MC = Anteil von {run.config.monteCarlo.paths.toLocaleString("de-DE")} Block-Bootstrap-Pfaden · Zeile anklicken = Auswahl.</p>
      </Card>
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Bestandene Konten je Regel" testid="v3-rules-chart"><Chart option={opt} height={240} label="Bestandene Konten je Regel" /></Card>
        <Card title="Bisherige Steuerung zerlegt (V1, fortlaufend, 1 MNQ, 1 Tick)" testid="v3-effects">
          <Table head={["Regel", "Trades", "Netto", "Δ zu D0", "entfernt", "Max. DD"]} rows={p1.effects.map((e) => [<span key="k"><b style={{ color: VARIANT_COLOR[e.key] }}>{e.key}</b> {e.label}</span>, e.trades,
            money(e.net), sgn(e.diffToD0), `${e.removed} · ${money(e.removedNet)}`, money(e.maxDd)])} />
          <p className="mt-1 text-[12px] text-[var(--fg)]">Wechselwirkung D9 × Limit: {sgn(p1.interaction)} · Konto-Veto Tag 21: D0 {p1.vetoesD0}, ALT {p1.vetoesAlt}</p>
        </Card>
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Entfernte V1-Trades (Phase 1) + gesperrte Trades der Auswahl
function TradesTab({ run, cfg, onState }: { run: V3Run; cfg: string; onState: On }) {
  const p1 = run.phase1;
  const bl = run.blocked.filter((b) => b.cfg === cfg && b.code !== "POSITION_OPEN");
  const toReplay = (day: string, session: string) => onState({ tab: "replay", replay: `${day}|${session}`, step: null });
  return (
    <div className="space-y-3">
      <Card title={`Die ${p1.removed.length} V1-Trades, die die bisherige Steuerung entfernt hat`} testid="v3-removed"
        right={<span className="text-[12px]"><span className="text-[var(--key)]">{p1.winners} Gewinner {money(p1.winnersNet)}</span> · <span className="text-[var(--red)]">{p1.losers} Verlierer {money(p1.losersNet)}</span> · netto {sgn(p1.winnersNet + p1.losersNet)}</span>}>
        <Table sticky head={["Tag", "Session", "Regel", "Tag vorher", "Trades vorher", "Marktphase", "Ergebnis", "Ausstieg", "+DD"]}
          rows={p1.removed.map((r) => [dm(r.day), r.session, BLOCK_LABEL_V3[r.code] ?? r.code, sgn(r.dayNetBefore), r.tradesBefore, r.regime, sgn(r.net), r.exitReason, r.addDd > 0 ? money(r.addDd) : "–"])}
          onRow={(i) => toReplay(p1.removed[i].day, p1.removed[i].session)} />
      </Card>
      <Card title={`Gesperrt unter ${cfg} (fortlaufend, 1 MNQ) · ${bl.length}`} testid="v3-blocked">
        {bl.length === 0 ? <p className="text-[12px] text-[var(--fg-dim)]">Keine Tagesregel-Sperre.</p> :
          <Table sticky head={["Tag", "Session", "Setup", "Sperre", "Tag vorher", "Trades vorher", "Netto"]}
            rows={bl.map((b) => [dm(b.day), b.session, b.kind, BLOCK_LABEL_V3[b.code] ?? b.code, sgn(b.dayNetBefore), b.tradesBefore, sgn(b.net)])}
            onRow={(i) => toReplay(bl[i].day, bl[i].session)} />}
      </Card>
    </div>
  );
}

// ------------------------------------------------------------------ Kombination A/B/C: Gewinn-/Verlusttage, Signalhäufigkeit
function ComboTab({ run, st }: { run: V3Run; st: V3State }) {
  const v = st.variant;
  const rows = run.config.combos.map((c) => {
    const k = cfgKey(c.key, v); const ct = contV3(run, k)!; const a21 = aggV3(run, k, 21, st.qty, st.slip)!, a30 = aggV3(run, k, 30, st.qty, st.slip)!;
    return [<b key="c">{c.key} {c.label}</b>, ct.trades, ct.supplement, money(ct.net), money(ct.maxDd), `${ct.greenDays} / ${ct.redDays}`, ct.noSignalDays, `${a21.passed} / ${a30.passed}`];
  });
  const add = run.added.filter((a) => a.model.endsWith(`-${v}`));
  const months = Object.keys(run.frequency[0]?.perMonth ?? {});
  const colors = [C.fg, C.balance, C.gold];
  const opt: echarts.EChartsOption = {
    animation: false, tooltip: { ...tip, trigger: "axis" }, legend: { top: 0, textStyle: { color: C.dim, fontSize: 11 } }, grid: { left: 36, right: 12, top: 28, bottom: 24 },
    xAxis: { type: "category", data: months.map((m) => m.slice(5)), axisLabel: ax }, yAxis: { type: "value", axisLabel: ax, splitLine: { lineStyle: { color: C.grid } } },
    series: run.frequency.map((f, i) => ({ name: f.combo, type: "bar", data: months.map((m) => f.perMonth[m] ?? 0), itemStyle: { color: colors[i], borderRadius: [3, 3, 0, 0] } })),
  };
  return (
    <div className="space-y-3">
      <Card title={`Kombinationen unter ${v}`} testid="v3-combos">
        <Table head={["Kombination", "Trades", "Ergänzung", "Netto", "Max. DD", "Gewinn-/Verlusttage", "Tage ohne Signal", "bestanden 21 / 30"]} rows={rows} />
      </Card>
      <Card title="Neue Gewinntage oder verdrängte Gewinne? (gegen A, gleiche Regel)" testid="v3-added">
        <Table head={["Vergleich", "Δ Netto", "Ergänzung", "verdrängte V1", "neue Gewinntage", "neue Verlusttage", "verschobene Tage"]}
          rows={add.map((a) => [`${a.model} − ${a.base}`, sgn(a.netDiff), `${a.suppTrades} · ${money(a.suppNet)}`, `${a.displacedV1} · ${money(a.displacedV1Net)}`,
            <span key="g" className="text-[var(--key)]">{a.extraGreenDays} · {money(a.extraGreenNet)}</span>, <span key="r" className="text-[var(--red)]">{a.extraRedDays} · {money(a.extraRedNet)}</span>,
            `${a.shiftDays} · ${money(a.shiftNet)}`])} />
      </Card>
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Signale je Monat" testid="v3-freq"><Chart option={opt} height={220} label="Signale je Monat je Kombination" /></Card>
        <Card title="Signale je Börsentag">
          <Table head={["Kombination", "Kandidaten", "0", "1", "2", "3+", "London / NY"]} rows={run.frequency.map((f) => [f.combo, f.candidates, f.perDay["0"], f.perDay["1"], f.perDay["2"], f.perDay["3+"],
            `${f.perSession.London ?? 0} / ${f.perSession.NewYork ?? 0}`])} />
        </Card>
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Warum nicht schneller (Gründe je Fenster)
function WindowTab({ run, cfg, st, onState }: { run: V3Run; cfg: string; st: V3State; onState: On }) {
  const [wins, setWins] = useState<V3Window[] | null>(null);
  useEffect(() => { const ac = new AbortController(); setWins(null); lv3Api.windows(run.runId, cfg, st.wh, ac.signal).then(setWins).catch(() => setWins([])); return () => ac.abort(); }, [run.runId, cfg, st.wh]);
  const agg = run.reasons.find((r) => r.cfg === cfg && r.h === st.wh);
  const rr = agg ? reasonRows(agg) : [];
  const opt = useMemo<echarts.EChartsOption>(() => ({
    animation: false, tooltip: { ...tip, trigger: "axis" }, grid: { left: 190, right: 30, top: 6, bottom: 20 },
    xAxis: { type: "value", axisLabel: ax, splitLine: { lineStyle: { color: C.grid } } },
    yAxis: { type: "category", inverse: true, data: rr.map((r) => r.label), axisLabel: { ...ax, color: C.fg } },
    series: [{ name: "Fenster", type: "bar", data: rr.map((r) => ({ value: r.count, itemStyle: { color: r.key === "bestanden" ? C.green : r.key === "6" ? C.red : r.key === "8" ? C.gray : C.balance, borderRadius: [0, 3, 3, 0] } })),
      label: { show: true, position: "right", color: C.fg, fontSize: 10 } }],
  }), [agg]); // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2">
        <Seg label="Fenster" value={st.wh} onChange={(v) => onState({ wh: v })} opts={[21, 30].map((h) => ({ key: h, label: `${h} Tage` }))} testid="v3-wh2" />
        {agg && <span className="text-[12px] text-[var(--fg)]">Ø Signale {de(agg.meanSignals)} · Trades {de(agg.meanTrades)} · Gewinn-/Verlusttage {de(agg.meanGreen)} / {de(agg.meanRed)} · ohne Setup {de(agg.meanNoSetup)} ·
          Ø Gewinner {money(agg.meanAvgWin)} · Ø Verlierer {money(agg.meanAvgLoss)} · Ø Netto {money(agg.meanNet)} · Ø Abstand {money(agg.meanDistance)} · Erwartung/Signal {money(agg.expectancyPerSignal)}</span>}
      </div>
      <div className="grid gap-3 xl:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
        <Card title={`Hauptgrund je Fenster · ${cfg} · ${agg?.n ?? 0} Starts`} testid="v3-reasons">
          <Chart option={opt} height={260} label="Hauptgrund je Fenster" />
          <Table head={["Grund", "Hauptgrund", "trifft zu"]} rows={rr.map((r) => [r.label, r.key === "8" ? `${r.count} ausgeschl.` : `${r.count} (${pct(r.count, agg?.n ?? 0)})`, r.flagged])} />
        </Card>
        <Card title="Fenster (Klick = Konto)" testid="v3-windows">
          {!wins ? <p className="text-[12px] text-[var(--fg-dim)]">Lade …</p> :
            <Table sticky head={["Start", "Signale", "Trades", "G / V / leer", "Ø Gew.", "Ø Verl.", "bester Tag", "Cons.", "Netto", "Abstand", "Rest-DD", "Grund"]}
              rows={wins.map((w) => [dm(w.start), w.signals, w.trades, `${w.green} / ${w.red} / ${w.noSetup}`, money(w.avgWin), money(w.avgLoss), money(w.bestDay),
                w.consPct == null ? "–" : `${w.consPct.toLocaleString("de-DE")} %`, sgn(w.net), money(w.distance), money(w.remainingDd),
                <span key="g" className={w.reason === "bestanden" ? "text-[var(--key)]" : w.reason === "6" ? "text-[var(--red)]" : ""}>{REASON_LABEL[w.reason] ?? w.reason}</span>])}
              onRow={(i) => onState({ tab: "konto", start: wins[i].start, day: null })} />}
        </Card>
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Robustheit
function RobustTab({ run, cfg }: { run: V3Run; cfg: string }) {
  const keys = run.cfgs.map((c) => c.key);
  const months = Object.keys(contV3(run, BASE_CFG)?.months ?? {});
  const sel = [BASE_CFG, cfg].filter((x, i, a) => a.indexOf(x) === i);
  const rob = run.robust.find((r) => r.cfg === cfg);
  return (
    <div className="space-y-3">
      {rob && <Card title={`Vorab festgelegte Robustheit · ${cfg}`} testid="v3-robust-crit">
        <ul className="space-y-1 text-[12px]">{rob.criteria.map((c, i) => <li key={i} className="flex gap-2"><span className={c.ok ? "text-[var(--key)]" : "text-[var(--red)]"}>{c.ok ? "✓" : "✗"}</span>
          <span className="text-[var(--fg)]">{c.text}</span><span className="mono ml-auto text-[var(--fg-dim)]">{c.value}</span></li>)}</ul>
      </Card>}
      <Card title="Alle Konfigurationen · Monte Carlo, Test gegen A-D0, Stress, ohne beste Tage" testid="v3-robust">
        <Table sticky head={["Konfig.", "MC 21 T", "MC 30 T", "MC verloren", "Δ/Tag", "p", "p Holm", "Netto 1/2/3 Ticks", "ohne besten / 5 besten", "London / NY", "nicht überl. 21 / 30", "robust"]}
          rows={keys.map((k) => {
            const m21 = run.monteCarlo.find((m) => m.cfg === k && m.h === 21), m30 = run.monteCarlo.find((m) => m.cfg === k && m.h === 30);
            const t = run.tests.find((x) => x.cfg === k); const c = contV3(run, k)!;
            const no = (h: number) => run.nonOverlap.find((x) => x.cfg === k && x.h === h);
            return [<b key="k" className={k === cfg ? "text-[var(--cyan)]" : ""}>{k}</b>, m21 ? pct(m21.passed, m21.paths) : "–", m30 ? pct(m30.passed, m30.paths) : "–", `${(m21?.lost ?? 0) + (m30?.lost ?? 0)}`,
              t ? t.meanDiff.toLocaleString("de-DE") : "–", t ? de(t.p, 3) : "–", t ? de(t.pHolm, 3) : "–",
              <span key="n" className="mono">{run.config.slipTicks.map((s) => money(contV3(run, k, s)!.net)).join(" / ")}</span>, `${money(c.withoutBest1)} / ${money(c.withoutBest5)}`,
              `${money(c.netLondon)} / ${money(c.netNy)}`, `${no(21)?.passed ?? 0}/${no(21)?.n ?? 0} · ${no(30)?.passed ?? 0}/${no(30)?.n ?? 0}`,
              run.robust.find((r) => r.cfg === k)?.robust == null ? "Basis" : run.robust.find((r) => r.cfg === k)!.robust ? "✓" : "✗"];
          })} hi={keys.indexOf(cfg)} />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">MC: Blöcke zu {run.config.monteCarlo.blockDays} Börsentagen, Anteil der Pfade – keine Zukunftswahrscheinlichkeit. Test: gepaarter Block-Bootstrap der Tagesdifferenz, einseitig, Holm über 17 Vergleiche.</p>
      </Card>
      <Card title="Monate (fortlaufend, 1 MNQ, 1 Tick)" testid="v3-months">
        <Table head={["Monat", ...sel]} rows={months.map((mo) => [mo, ...sel.map((k) => { const v = contV3(run, k)?.months[mo]; return v == null ? "–" : sgn(v); })])} />
      </Card>
    </div>
  );
}

// ------------------------------------------------------------------ Replay (1m + Delta + VWAP, 5m), ohne Zukunft
function ReplayTab({ run, cfg, st, onState }: { run: V3Run; cfg: string; st: V3State; onState: On }) {
  const opts = useMemo(() => {
    const o: { key: string; label: string }[] = [];
    for (const r of run.phase1.removed) o.push({ key: `${r.day}|${r.session}`, label: `entfernt: ${r.day} ${r.session} · ${r.net >= 0 ? "+" : ""}${r.net}` });
    for (const b of run.blocked.filter((x) => x.cfg === cfg && x.code !== "POSITION_OPEN")) o.push({ key: `${b.day}|${b.session}`, label: `${cfg} gesperrt: ${b.day} ${b.session} · ${BLOCK_LABEL_V3[b.code] ?? b.code}` });
    return o.filter((x, i, a) => a.findIndex((y) => y.key === x.key) === i);
  }, [run, cfg]);
  const key = st.replay ?? opts[0]?.key ?? null;
  const [day, session] = key ? key.split("|") : [null, null];
  const [rp, setRp] = useState<L21Replay | null>(null);
  const [play, setPlay] = useState(false);
  useEffect(() => { if (!day || !session) return; const ac = new AbortController(); setRp(null); lv3Api.replay(run.runId, day, session, ac.signal).then(setRp).catch(() => undefined); return () => ac.abort(); }, [run.runId, day, session]);
  const last = rp ? rp.bars.length - 1 : 0;
  const step = st.step == null ? last : Math.min(st.step, last);
  useEffect(() => { if (!play || !rp) return; const t = setInterval(() => { onState({ step: Math.min(last, step + 1) }); if (step + 1 >= last) setPlay(false); }, 350); return () => clearInterval(t); }, [play, step, last, rp]); // eslint-disable-line react-hooks/exhaustive-deps
  const v = rp ? replayAt(rp, step, !st.nodelta) : null;
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2">
        <label className="flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">Session
          <select value={key ?? ""} onChange={(e) => onState({ replay: e.target.value, step: null })} data-testid="v3-replay-sel" className="h-7 max-w-[460px] rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[var(--fg)]">
            {key && !opts.some((o) => o.key === key) && <option value={key}>{key.replace("|", " ")}</option>}
            {opts.map((o) => <option key={o.key} value={o.key}>{o.label}</option>)}
          </select></label>
        <Seg label="Ergänzung" value={st.nodelta ? "p" : "d"} onChange={(x) => onState({ nodelta: x === "p" })} opts={[{ key: "d", label: "mit Delta" }, { key: "p", label: "ohne Delta" }]} testid="v3-replay-variant" />
      </div>
      {!rp || !v ? <p className="text-[12px] text-[var(--fg-dim)]">Lade Replay …</p> : <>
        <div className="flex flex-wrap items-center gap-2" data-testid="v3-replay-controls">
          <button onClick={() => onState({ step: Math.max(0, step - 1) })} className="h-7 rounded border border-[var(--line-2)] px-2 text-[12px]" aria-label="Eine Kerze zurück">◀</button>
          <button onClick={() => setPlay(!play)} className="h-7 rounded border border-[var(--cyan)] px-3 text-[12px] text-[var(--cyan)]">{play ? "Pause" : "Abspielen"}</button>
          <button onClick={() => onState({ step: Math.min(last, step + 1) })} className="h-7 rounded border border-[var(--line-2)] px-2 text-[12px]" aria-label="Eine Kerze vor">▶</button>
          <input type="range" min={0} max={last} value={step} onChange={(e) => onState({ step: Number(e.target.value) })} className="w-64" data-testid="v3-replay-step" aria-label="Kerze" />
          <span className="mono text-[12px] text-[var(--fg)]">{v.now?.slice(11, 16)} UTC · Kerze {step + 1}/{last + 1}</span>
        </div>
        <div className="grid gap-1 text-[12px] md:grid-cols-4" data-testid="v3-replay-state">
          <State k="Session" v={`${rp.day} ${rp.session}`} />
          <State k="Trades bis jetzt" v={v.trades.length ? rp.trades.filter((t) => v.trades.some((x) => x.id === t.id)).map((t) => `${t.kind} ${t.long ? "L" : "S"} ${t.net1 >= 0 ? "+" : ""}${t.net1}`).join(" · ") : "–"} />
          <State k="Eröffnungsrange" v={v.range ? `${rp.rangeLow} – ${rp.rangeHigh}` : "noch nicht bekannt"} />
          <State k="OIP-Signal" v={v.signal ? `${v.signal.long ? "Long" : "Short"} @ ${v.signal.refPrice}` : "–"} />
        </div>
        <Chart option={oneMinOption(rp, step, !st.nodelta)} height={380} label="1-Minuten-Kerzen mit VWAP, Delta, Trades" testid="v3-replay-1m" />
        <Chart option={fiveMinOption(rp, step)} height={200} label="5-Minuten-Kerzen" testid="v3-replay-5m" />
      </>}
    </div>
  );
}

// ------------------------------------------------------------------ Prüfung
function CheckTab({ run }: { run: V3Run }) {
  return (
    <div className="grid gap-3 xl:grid-cols-2">
      <Card title="Prüfungen" testid="v3-checks">
        <ul className="space-y-1 text-[12px]">{run.checks.map((c, i) => <li key={i} className="flex gap-2"><span className={c.ok ? "text-[var(--key)]" : "text-[var(--red)]"}>{c.ok ? "✓" : "✗"}</span>
          <span className="text-[var(--fg)]">{c.name}</span><span className="mono ml-auto text-[var(--fg-dim)]">{c.actual}</span></li>)}</ul>
      </Card>
      <Card title="Startfenster und Hinweise">
        <p className="text-[12px] text-[var(--fg)]">Starts je Horizont: {Object.entries(run.startsPerH).map(([k, v]) => `${k}: ${v}`).join(" · ")}</p>
        <p className="text-[12px] text-[var(--fg-dim)]">ausgeschlossen (Datenlücke): {Object.entries(run.excludedPerH).map(([k, v]) => `${k}: ${v}`).join(" · ")}</p>
        <ul className="mt-2 list-disc pl-4 text-[11px] text-[var(--fg-dim)]">{run.notes.map((n, i) => <li key={i}>{n}</li>)}</ul>
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Regeln: docs/LUCID_V3_FREEZE.md (vor dem Lauf festgelegt).</p>
      </Card>
    </div>
  );
}
