// Bericht „POI-Pullback mit Absorption und Momentum V1“ – Minutenpfad über alle Sessions mit 1m + Footprint (docs/POI_PULLBACK_V1_RULES.md).
// Übersicht (Trichter, Vergleich Baseline/Hauptmodell, fehlende Daten), Journal, Replay mit gelben Boxen (wachsen nur bis zum Cursor).
// Gemeinsame Replay-Uhr (useReplayPlayer/ReplayBar) – kein eigener Player. Nur Anzeige gespeicherter Simulationswerte, keine Orders.
import { useEffect, useMemo, useRef, useState } from "react";
import type * as echarts from "echarts";
import { money } from "@/lib/backtestingApi";
import { pp1Api, type PpmRun, type PpmRow, type PpmSessionDoc } from "@/lib/pp1Api";
import { ppAt, PP_STEP_COLOR, PP_STEP_LABEL } from "@/lib/ppBox";
import type { PpCase } from "@/lib/mtfApi";
import { Card, Table } from "./LucidFlexReport";
import { Chart, C } from "./LucidTraderCharts";
import { ReplayBar } from "@/components/chartreplay/ReplayBar";
import { useReplayPlayer } from "@/components/chartreplay/useReplayPlayer";
import { useReplayPrefs } from "@/lib/replayPrefs";
import { liveCandle, inferGrid, clockText, type CandleAnimMode } from "@/lib/candleAnim";
import { pickSample, loadReview, SAMPLE_RULE, type BotCase } from "@/lib/ppReview";
import { DecisionBar, useDecision } from "@/components/chartreplay/DecisionReview";

export type PpTab = "uebersicht" | "journal" | "replay";
export type PpFilter = "haupt" | "verworfen" | "basis" | "aehnlich";
/** rv = „Meine Entscheidung“ (blinde Beurteilung), pr = Sichtprobe nacheinander. */
export interface PpState { tab: PpTab; f: PpFilter; c: number | null; d: string | null; rv?: boolean; pr?: boolean }
type On = (x: Partial<PpState>) => void;

const tip = { backgroundColor: C.panel, borderColor: C.line2, textStyle: { color: C.fg, fontSize: 11 } };
const ax = { color: C.axis, fontSize: 10, hideOverlap: true };
const HIDDEN = ["-", "-", "-", "-"];
const hm = (t: string | null | undefined) => (t ? new Date(t).toISOString().slice(11, 16) : "–");
const hms = (t: string | null | undefined) => (t ? new Date(t).toISOString().slice(11, 19) : "–");
const de = (v: number | null | undefined) => (v == null ? "–" : v.toLocaleString("de-DE", { maximumFractionDigits: 2 }));
const sgn = (v: number | null | undefined) => (v == null ? <span>–</span> : <span className={v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : ""}>{v > 0 ? "+" : ""}{money(v)}</span>);
const btn = "h-7 rounded border border-[var(--line-2)] px-2 text-[12px] text-[var(--fg)]";
const btnOn = "h-7 rounded bg-[var(--key)] px-2 text-[12px] font-semibold text-black";
/** Minutenpfad: „Delta beim Bruch“ ist das Delta der GANZEN Bruchminute, erst am Schluss bekannt – so beschriften. */
export const minuteText = (t: string) => t.replace(/Delta beim Bruch/g, "Δ der Bruchminute (ganze Minute, am Schluss)").replace(/, erforderlich /g, ", Schwelle ");
const FILTERS: { key: PpFilter; label: string }[] = [
  { key: "haupt", label: "Hauptmodell-Signale" }, { key: "verworfen", label: "Preisbruch, vom Hauptmodell verworfen" }, { key: "basis", label: "alle Preisbrüche" }, { key: "aehnlich", label: "ähnliche Nicht-Trades (verfallen)" },
];

export function PoiPullbackReport({ runId, state, onState, onBack }: { runId: string; state: PpState; onState: On; onBack: () => void }) {
  const [run, setRun] = useState<PpmRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { const ac = new AbortController(); pp1Api.get(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e))); return () => ac.abort(); }, [runId]);
  return (
    <div className="space-y-3" data-testid="pp1-report">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2">
        <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]">← Alle Ergebnisse</button>
        <span className="text-[14px] font-semibold text-[var(--fg)]">POI-Pullback V1 · Minutenpfad · {run ? `${run.sessions} Sessions` : "…"}</span>
        <span className="ml-auto flex gap-1.5">
          {(["uebersicht", "journal", "replay"] as PpTab[]).map((t) => <button key={t} className={state.tab === t ? btnOn : btn} onClick={() => onState({ tab: t })} data-testid={`pp1-tab-${t}`}>
            {t === "uebersicht" ? "Übersicht" : t === "journal" ? "Journal" : "Replay"}</button>)}
        </span>
      </div>
      {err && <p className="text-[12px] text-[var(--red)]">{err}</p>}
      {!run ? (!err && <p className="text-[12px] text-[var(--fg-dim)]">Lade …</p>)
        : state.tab === "uebersicht" ? <Overview run={run} />
        : state.tab === "journal" ? <Journal run={run} st={state} onState={onState} />
        : <ReplayTab run={run} st={state} onState={onState} />}
    </div>
  );
}

function Overview({ run }: { run: PpmRun }) {
  return (
    <div className="space-y-3" data-testid="pp1-overview">
      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Trichter (alle Sessions, Minutenpfad)" testid="pp1-funnel">
          <Table head={["Stufe", "Anzahl", "Hinweis"]} rows={run.funnel.map((f) => [f.step, <b key="c" className="mono">{f.count.toLocaleString("de-DE")}</b>, <span key="n" className="text-[11px] text-[var(--fg-dim)]">{f.note}</span>])} />
        </Card>
        <Card title="Vergleich auf identischen Kandidaten · 1 MNQ · Ziel 50 Ticks" testid="pp1-compare">
          <Table head={["Modell", "Trades", "+ / −", "Netto (1 Tick)", "Ø je Trade", "Max DD", "Netto (2 Ticks)"]}
            rows={run.comparison.map((c) => [c.model, c.trades, `${c.wins} / ${c.losses}`, sgn(c.net1), sgn(c.avgPerTrade), money(c.maxDrawdown), sgn(c.net2)])} />
          <p className="mt-2 text-[11px] text-[var(--fg-dim)]">Vom Hauptmodell aussortiert (auswertbare Brüche): {run.droppedWinners.length} Gewinner, {run.droppedLosers.length} Verlierer · Gebühren {de(run.feePerSide)} USD/Seite ({run.feeSource})</p>
        </Card>
      </div>
      <Card title="Modell und Annahmen" testid="pp1-model">
        <p className="text-[12px] text-[var(--fg)]">{run.model}</p>
        <p className="mt-1 text-[12px] text-[var(--gold)]">{run.assumption}</p>
        <ul className="mt-2 list-disc pl-4 text-[11px] text-[var(--fg-dim)]">{run.missing.map((m) => <li key={m}>{m}</li>)}</ul>
      </Card>
    </div>
  );
}

function rowsOf(run: PpmRun, f: PpFilter): PpmRow[] {
  if (f === "haupt") return run.breaks.filter((r) => r.fullSignal);
  if (f === "verworfen") return run.breaks.filter((r) => r.fullEvaluable && !r.fullSignal);
  if (f === "aehnlich") return run.nearMisses;
  return run.breaks;
}

function Journal({ run, st, onState }: { run: PpmRun; st: PpState; onState: On }) {
  const list = rowsOf(run, st.f);
  const shown = list.slice(0, 600);
  const hit = st.c != null ? shown.findIndex((r) => r.caseId === st.c) : -1;
  const ref = useRef<HTMLDivElement | null>(null);
  useEffect(() => { ref.current?.querySelector("[data-jrow='hit']")?.scrollIntoView({ block: "center" }); }, [hit]);
  return (
    <Card title={`Journal · ${list.length} Zeile(n)${list.length > shown.length ? ` (erste ${shown.length})` : ""}`} testid="pp1-journal"
      right={<select value={st.f} onChange={(e) => onState({ f: e.target.value as PpFilter, c: null })} className="h-7 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[12px]" data-testid="pp1-filter">
        {FILTERS.map((f) => <option key={f.key} value={f.key}>{f.label}</option>)}</select>}>
      <div ref={ref}>
        <Table sticky head={["Tag", "Session", "Richtung", "Zone", "Kontakt", "Bruchminute (Schluss)", "Δ Bruchminute / Schwelle", "Absorption", "Stop (Ticks)", "Ausstieg", "Netto", "Satz"]}
          rows={shown.map((r, i) => [i === hit ? <span key="d" data-jrow="hit">▶ {r.day}</span> : r.day, r.session, `${r.direction} ${r.situation}`, r.zones, hm(r.contactAt), hm(r.breakAt),
            r.breakAt ? `${de(r.deltaAtBreak)} / ${de(r.deltaRequired)}` : "–", r.absorptionResult || "–", r.stopTicks == null ? "–" : de(r.stopTicks), r.exitKind ?? r.skip ?? "–", sgn(r.net1),
            <span key="s" className="text-[11px] text-[var(--fg-dim)]">{minuteText(r.sentence)}</span>])}
          onRow={(i) => { const r = shown[i]; onState({ tab: "replay", c: r.caseId, d: `${r.day}|${r.session}`, pr: false }); }} hi={hit} />
      </div>
    </Card>
  );
}

function ReplayTab({ run, st, onState }: { run: PpmRun; st: PpState; onState: On }) {
  // Sichtprobe: vorab festgelegte, reproduzierbare Auswahl ohne Blick auf Ergebnisse (lib/ppReview SAMPLE_RULE).
  const sample = useMemo(() => pickSample(run.breaks), [run]);
  const [, bump] = useState(0);
  const pr = !!st.pr;
  const rv = pr || !!st.rv;
  const sIdx = pr ? Math.max(0, sample.items.findIndex((x) => x.caseId === st.c)) : -1;
  const cur = pr ? sample.items[sIdx] ?? null : null;
  const caseId = pr ? cur?.caseId ?? null : st.c;
  const first = run.breaks.find((r) => r.fullSignal) ?? run.breaks[0];
  const key = pr ? (cur ? `${cur.day}|${cur.session}` : null) : st.d ?? (first ? `${first.day}|${first.session}` : null);
  const [day, session] = key ? key.split("|") : [null, null];
  const [doc, setDoc] = useState<PpmSessionDoc | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { if (!day || !session) return; const ac = new AbortController(); setDoc(null); setErr(null);
    pp1Api.session(run.runId, day, session, ac.signal).then(setDoc).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [run.runId, day, session]);
  if (!key) return <p className="text-[12px] text-[var(--fg-dim)]">Kein Preisbruch im Lauf.</p>;
  const goSample = (i: number) => { const x = sample.items[(i + sample.items.length) % sample.items.length]; if (x) onState({ c: x.caseId, d: `${x.day}|${x.session}`, pr: true }); };
  const rated = (id: number) => loadReview(run.runId, id).savedAt != null;
  return (
    <div className="space-y-2">
      <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[12px]">
        <button onClick={() => onState({ tab: "journal", pr: false })} className="h-7 rounded border border-[var(--cyan)] px-2 text-[12px] text-[var(--cyan)]" data-testid="pp1-back-journal">← Zurück zum Ergebnis (Journalzeile)</button>
        <b className="text-[var(--fg)]">{day} · {session}</b>
        {caseId != null && <span className="text-[var(--fg-dim)]">Kandidat #{caseId}</span>}
        <span className="ml-auto flex gap-1.5">
          {!pr && <button className={rv ? btnOn : btn} onClick={() => onState({ rv: !rv })} data-testid="pp1-review-toggle">Meine Entscheidung</button>}
          <button className={pr ? btnOn : btn} onClick={() => (pr ? onState({ pr: false, rv: true }) : goSample(0))} data-testid="pp1-sample-toggle">Blinde Sichtprobe</button>
        </span>
      </div>
      {pr && (
        <div className="flex flex-wrap items-center gap-1.5 rounded-lg border border-[var(--cyan)] bg-[var(--panel)] px-3 py-2 text-[12px]" data-testid="pp1-sample">
          <b className="text-[var(--cyan)]">Sichtprobe · Situation {sIdx + 1}/{sample.items.length}</b>
          <button className={btn} onClick={() => goSample(sIdx - 1)} data-testid="pp1-sample-prev">← vorige</button>
          <button className={btn} onClick={() => goSample(sIdx + 1)} data-testid="pp1-sample-next">Nächste Situation →</button>
          <span className="flex flex-wrap gap-1">
            {sample.items.map((x, i) => { const ok = rated(x.caseId); return (
              <button key={x.caseId} onClick={() => goSample(i)} title={ok ? `bewertet · Bot-Kategorie: ${x.cat}` : "noch nicht bewertet"} data-testid={`pp1-sample-${i}`} data-rated={ok}
                className={`h-6 min-w-6 rounded border px-1 text-[11px] ${i === sIdx ? "border-[var(--cyan)] text-[var(--cyan)]" : "border-[var(--line-2)] text-[var(--fg-dim)]"}`}>{i + 1}{ok ? " ✓" : ""}</button>); })}
          </span>
          <details className="w-full text-[11px] text-[var(--fg-dim)]"><summary className="cursor-pointer">Auswahlregel und Hinweis</summary>
            <p>{SAMPLE_RULE}</p>
            <p className="text-[var(--gold)]">Diese bewusst gemischte Stichprobe prüft die Übereinstimmung mit deinem Chartverständnis – nicht Trefferquote oder Rendite. Urteile triffst nur du; ohne Urteil steht „noch nicht bewertet“.</p>
            {sample.notes.map((n) => <p key={n}>{n}</p>)}
          </details>
        </div>
      )}
      {err && <p role="alert" className="text-[var(--red)]">{err}</p>}
      {!doc ? (!err && <p className="text-[12px] text-[var(--fg-dim)]">Lade Replay …</p>)
        : <PpMinuteReplay key={`${key}|${caseId}|${rv}`} runId={run.runId} tick={run.tickSize} doc={doc} caseId={caseId} review={rv} onChange={() => bump((x) => x + 1)} />}
    </div>
  );
}

const SELL = "#f0506e", BUY = "#2fd08a", MINE = "#22b8f0";
/** Schritte, die vor dem eigenen Urteil bei „Bot einblenden“ sichtbar sein dürfen (ohne Filterurteil und Ausgang). */
const PRE_STEPS = new Set(["poi", "impuls", "gegen1", "gegen2", "gegen3", "absorption", "bruch"]);

function PpMinuteReplay({ runId, tick, doc, caseId, review, onChange }: { runId: string; tick: number; doc: PpmSessionDoc; caseId: number | null; review: boolean; onChange?: () => void }) {
  const bars = doc.bars;
  const last = Math.max(0, bars.length - 1);
  const closes = useMemo(() => bars.map((b) => Date.parse(b.t) + 60_000), [bars]);
  const idxStart = (iso: string) => Math.max(0, bars.findIndex((b) => Date.parse(b.t) >= Date.parse(iso)));
  const idxClose = (ms: number) => { const i = closes.findIndex((c) => c >= ms); return i < 0 ? last : i; };
  const sel = caseId != null ? doc.cases.find((c) => c.id === caseId) ?? null : null;
  const row = sel ? doc.rows.find((r) => r.caseId === sel.id) ?? null : null;
  const d = useDecision(runId, review ? caseId : null, onChange);
  const showBot = !review || d.botOn || d.revealed;
  const showOutcome = !review || d.revealed;
  // Normal: pausiert eine Minute vor der Kontaktkerze. Prüfmodus: kurz vor dem Preisbruch (Beginn der Bruchminute), linke Historie sichtbar.
  const setupMs = sel ? (review && sel.breakTime ? Date.parse(sel.breakTime) - 60_000 : Date.parse(sel.contactBarStart) - 60_000) : null;
  const startIdx = sel ? (review && sel.breakTime ? Math.max(0, idxClose(Date.parse(sel.breakTime) - 60_000)) : Math.max(0, idxStart(sel.contactBarStart) - 2)) : 0;
  const pl = useReplayPlayer(closes, startIdx, setupMs != null && closes.length && setupMs > closes[0] ? setupMs : null);
  const step = Math.min(pl.idx, last);
  const n = step + 1;
  const now = closes[step] ?? 0;
  const prefs = useReplayPrefs();
  // Prüfmodus: standardmäßig nur abgeschlossene Kerzen (eigene Einstellung dieses Players; die gemeinsame bleibt unverändert).
  const [amLocal, setAmLocal] = useState<CandleAnimMode>("bestaetigt");
  const anim: CandleAnimMode = review ? amLocal : prefs.anim;
  const pxGrid = useMemo(() => inferGrid(bars), [bars]);
  const live = liveCandle(bars, step, pl.clock, anim, pxGrid);
  const [boxMsg, setBoxMsg] = useState<string | null>(null);
  const known = (x: { time: string }) => Date.parse(x.time) <= now;
  const boxes = doc.cases.map((c) => ({ c, at: ppAt(c, known) })).filter(({ c, at }) => at.visible && (c.id === sel?.id || !at.ended || Date.parse(c.endTime!) >= now - 600_000))
    .sort((a, b) => (a.c.id === sel?.id ? -1 : b.c.id === sel?.id ? 1 : b.c.id - a.c.id));
  const shownBoxes = review ? (showBot ? boxes.filter((b) => b.c.id === sel?.id) : []) : boxes;
  const boxRange = (c: PpCase, ended: boolean) => {
    const from = idxStart(c.contactBarStart);
    const to = ended && c.endTime ? Math.min(step, idxClose(Date.parse(c.endTime))) : step;
    const vis = bars.slice(from, to + 1);
    if (!vis.length) return null;
    return { from, to, lo: Math.min(...vis.map((b) => b.low), c.zoneLower), hi: Math.max(...vis.map((b) => b.high), c.zoneUpper) };
  };
  const selAt = sel ? ppAt(sel, known) : null;
  const selSteps = selAt ? (showOutcome ? selAt.steps : selAt.steps.filter((s) => PRE_STEPS.has(s.kind))) : [];
  const fillKnown = showOutcome && row?.entryAt != null && pl.clock >= Date.parse(row.entryAt);
  const exitKnown = showOutcome && row?.exitAt != null && now >= Date.parse(row.exitAt);
  // „Mein Blick“: bis zum Cursor bekannte Zonen (Stand nach dem letzten Schluss) und Heavy-Absorption-Marker (bekannt am 1m-Schluss).
  const zonesNow = review ? (doc.zones?.[step] ?? []) : [];
  const lastClose = bars[step]?.close ?? 0;
  const zonesNear = zonesNow.filter((z) => Math.abs((z.lower + z.upper) / 2 - lastClose) <= 60);
  const marksNow = review ? (doc.markers ?? []).filter((m) => Date.parse(m.knownAt) <= now) : [];
  const preSentence = !selAt ? "" : !selAt.visible ? "Noch kein POI-Kontakt bekannt."
    : selAt.broke ? `${sel!.direction}-Preisbruch über die Triggerlinie ${de(selAt.line ?? sel!.triggerLine)} erkannt – Filterurteil und Ausgang erst nach deinem Vergleich.`
    : selAt.sentence;
  const sentence = !selAt ? "" : showOutcome ? minuteText(selAt.sentence) : preSentence;
  const option = useMemo<echarts.EChartsOption>(() => {
    const x = bars.map((b) => hm(b.t));
    const areas: object[] = [];
    for (const z of zonesNear) areas.push([{ name: z.label, xAxis: 0, yAxis: z.lower, itemStyle: { color: "rgba(232,181,74,0.07)", borderColor: "rgba(232,181,74,0.35)", borderWidth: 1 }, label: { show: true, position: "insideLeft", color: C.dim, fontSize: 9, formatter: z.label } }, { xAxis: last, yAxis: z.upper }]);
    for (const { c, at } of shownBoxes) {
      const r = boxRange(c, at.ended);
      if (!r) continue;
      const isSel = c.id === sel?.id;
      const green = showOutcome && c.fullSignal && at.broke;
      areas.push([{ name: `#${c.id}`, xAxis: r.from, yAxis: r.lo, itemStyle: { color: isSel ? "rgba(240,196,25,0.20)" : "rgba(240,196,25,0.08)", borderColor: green ? C.green : "#f0c419", borderWidth: isSel ? 2 : 1 } }, { xAxis: r.to, yAxis: r.hi }]);
      if (isSel && !review) areas.push([{ xAxis: r.from, yAxis: c.zoneLower, itemStyle: { color: "rgba(232,181,74,0.12)", borderWidth: 0 } }, { xAxis: r.to, yAxis: c.zoneUpper }]);
    }
    const pts: object[] = [];
    const lines: object[] = [];
    for (const m of marksNow) {
      const i = idxStart(m.barStart);
      pts.push({ name: `HA ${m.side}`, coord: [i, (m.price + m.rowTop) / 2], value: m.volume, symbol: "circle", symbolSize: 16, itemStyle: { color: m.side === "Sell" ? SELL : BUY, opacity: 0.85 },
        label: { color: "#fff", fontSize: 8, formatter: "{c}" } });
    }
    if (sel && selAt && showBot) {
      for (const s of selSteps) if (s.price != null) pts.push({ name: PP_STEP_LABEL[s.kind] ?? s.kind, coord: [idxClose(Date.parse(s.time)), s.price], value: PP_STEP_LABEL[s.kind] ?? s.kind,
        itemStyle: { color: PP_STEP_COLOR[s.kind] ?? C.gray }, symbolSize: s.kind === "signal" || s.kind === "verworfen" ? 34 : 26 });
      if (selAt.line != null && !selAt.broke && !selAt.ended) lines.push({ name: `Triggerlinie ${selAt.line}`, yAxis: selAt.line, lineStyle: { color: C.violet, type: "dashed" } });
      if (selAt.broke && review && selAt.line != null) lines.push({ name: `Triggerlinie ${selAt.line} (gebrochen)`, yAxis: selAt.line, lineStyle: { color: C.violet } });
      if (selAt.lastHigh != null && selAt.lastHigh !== selAt.line && (!selAt.ended || review)) lines.push({ name: `letzte Gegenkerze ${selAt.lastHigh}`, yAxis: selAt.lastHigh, lineStyle: { color: "#ff8c42", type: "dotted" } });
      if (row && fillKnown && row.entry != null) {
        pts.push({ name: "Fill", coord: [idxStart(row.entryAt!), row.entry], value: "Fill", itemStyle: { color: C.balance }, symbolSize: 30 });
        if (!exitKnown) {
          if (row.stop != null) lines.push({ name: `Stop ${row.stop}`, yAxis: row.stop, lineStyle: { color: C.red } });
          if (row.target != null) lines.push({ name: `Ziel ${row.target}`, yAxis: row.target, lineStyle: { color: C.green } });
        }
      }
      if (row && exitKnown && row.exit != null) pts.push({ name: `Ausstieg ${row.exitKind}`, coord: [idxClose(Date.parse(row.exitAt!)), row.exit], value: "X", itemStyle: { color: (row.net1 ?? 0) >= 0 ? C.green : C.red }, symbolSize: 28 });
    }
    if (review && d.review.trigger != null) lines.push({ name: `Mein Trigger ${d.review.trigger}`, yAxis: d.review.trigger, lineStyle: { color: MINE, type: "dashed", width: 2 } });
    if (review && d.review.stop != null) lines.push({ name: `Mein Stop ${d.review.stop}`, yAxis: d.review.stop, lineStyle: { color: MINE, type: "dotted", width: 2 } });
    const z0 = review ? Math.max(0, startIdx - 45) : Math.max(0, startIdx - 30), z1 = review ? Math.min(last, startIdx + 12) : Math.min(last, startIdx + 45);
    return {
      animation: false, tooltip: { ...tip, trigger: "axis" }, axisPointer: { link: [{ xAxisIndex: "all" }] },
      grid: [{ left: 64, right: 16, top: 10, height: review ? 380 : 300 }, { left: 64, right: 16, top: review ? 410 : 330, height: 70 }],
      xAxis: [{ type: "category", data: x, axisLabel: ax, gridIndex: 0 }, { type: "category", data: x, axisLabel: ax, gridIndex: 1 }],
      yAxis: [{ scale: true, axisLabel: ax, splitLine: { lineStyle: { color: C.grid } }, gridIndex: 0 }, { scale: true, axisLabel: ax, splitLine: { show: false }, gridIndex: 1 }],
      dataZoom: [{ type: "inside", xAxisIndex: [0, 1], startValue: z0, endValue: z1 }],
      series: [
        { name: "1m", type: "candlestick", data: bars.map((b, i) => (i < n ? [b.open, b.close, b.low, b.high]
            : live?.i === i ? { value: [live.ohlc.open, live.ohlc.close, live.ohlc.low, live.ohlc.high], itemStyle: { borderColor: C.gold, borderColor0: C.gold, borderWidth: 2 } } : HIDDEN)) as never,
          itemStyle: { color: C.green, color0: C.red, borderColor: C.green, borderColor0: C.red },
          markArea: { silent: true, label: { show: false }, data: areas as never },
          markLine: { symbol: "none", silent: true, label: { color: C.dim, fontSize: 9, formatter: "{b}", position: "insideEndTop" }, data: lines as never },
          markPoint: { symbol: "pin", label: { fontSize: 8, color: "#08111d", formatter: "{c}" }, data: pts as never } },
        { name: "VWAP", type: "line", data: bars.map((b, i) => (i < n ? b.vwap : null)), showSymbol: false, lineStyle: { color: C.balance, width: 1.2 } },
        { name: "Delta", type: "bar", xAxisIndex: 1, yAxisIndex: 1, data: bars.map((b, i) => (i < n && b.delta != null ? { value: b.delta, itemStyle: { color: b.delta >= 0 ? C.green : C.red } } : null)) as never },
      ],
    };
  }, [bars, n, now, sel?.id, fillKnown, exitKnown, live?.i, live?.ohlc.high, live?.ohlc.low, live?.ohlc.close, showBot, showOutcome, d.review.trigger, d.review.stop, review]); // eslint-disable-line react-hooks/exhaustive-deps
  const onBar = (i: number) => {
    if (review && !d.revealed) return;
    const hit = boxes.map(({ c, at }) => ({ c, at, r: boxRange(c, at.ended) })).filter((b) => b.r && i >= b.r.from && i <= b.r.to)
      .sort((a, b) => (a.c.id === sel?.id ? -1 : b.c.id === sel?.id ? 1 : 0))[0];
    setBoxMsg(hit ? `#${hit.c.id}: ${minuteText(hit.at.sentence)}` : null);
  };
  const go = (i: number) => pl.seek(Math.max(0, Math.min(last, i)));
  const jumpTime = (iso: string | null) => { if (iso) pl.seekTime(Date.parse(iso)); };
  const bot: BotCase | null = sel ? { direction: sel.direction, baseSignal: sel.baseSignal, fullSignal: sel.fullSignal, fullEvaluable: sel.fullEvaluable, triggerLine: sel.triggerLine,
    lastCounterHigh: sel.lastCounterHigh, stop: sel.stop, extreme: sel.extreme, sentence: minuteText(sel.sentence), status: sel.status } : null;
  const title = !sel ? "Kein Kandidat gewählt" : showBot ? `#${sel.id} ${sel.direction} · Situation ${sel.situation} · ${sel.zoneLabels.join(", ")}` : `#${sel.id} · Bot ausgeblendet`;
  return (
    <div className="space-y-2" data-testid="pp1-replay" data-step={step} data-clock={pl.clock} data-review={review}
      data-state={JSON.stringify({ step, boxes: shownBoxes.map((b) => b.c.id), sel: selAt ? { visible: selAt.visible, steps: selSteps.map((s) => s.kind), broke: selAt.broke, ended: selAt.ended } : null, fill: fillKnown, exit: exitKnown,
        showBot, showOutcome, marks: marksNow.length, zones: zonesNear.length, anim, reproduced: doc.reproduced ?? null })}>
      {review && sel && bot && <DecisionBar d={d} bot={bot} tick={tick} testid="pp1-decision" />}
      <div className={review ? "space-y-2" : "grid gap-3 xl:grid-cols-[minmax(0,3fr)_minmax(0,1.3fr)]"}>
        <div className="space-y-2">
          <div className="flex flex-wrap items-center gap-2 text-[11px]" data-testid="pp1-mode">
            <span className="rounded border border-[var(--gold)] px-1.5 text-[var(--gold)]">{anim === "animiert" ? "Kerze animieren · simuliert" : "Nur abgeschlossene Kerzen"}</span>
            <span className="text-[var(--fg-dim)]">Chartdaten: 1m-OHLC + Footprint aus ATAS-Replay (keine Ticks) · Fillmodell: Signal am Kerzenschluss, Fill am nächsten Open, Stop/Ziel auf OHLC (Stop zuerst)</span>
            {review && doc.reproduced != null && <span className={doc.reproduced ? "text-[var(--key)]" : "text-[var(--red)]"} data-testid="pp1-reproduced">{doc.reproduced ? "✓ Marker/Zonen aus reproduzierter Session" : `✗ ${doc.reproNote}`}</span>}
          </div>
          <div className="relative">
            {review && <span className="pointer-events-none absolute left-[70px] top-1 z-10 rounded border border-[var(--gold)] bg-[var(--bg-2)] px-1.5 py-0.5 text-[11px] font-semibold text-[var(--gold)]" data-testid="pp1-minute-note">
              Minutenschluss bekannt · Intrabar-Delta unbekannt{anim === "animiert" ? " · animierte Minute ist erfunden, kein Beleg" : ""}</span>}
            <Chart option={option} height={review ? 490 : 410} label="1-Minuten-Kerzen mit gelben POI-Pullback-Boxen" testid="pp1-chart" onClick={onBar}
              onPrice={review && d.mark ? (_i, p) => d.setLevel(Math.round(p / tick) * tick) : undefined} />
          </div>
          <ReplayBar unit="Kerze" playing={pl.playing} atEnd={pl.atEnd} onPlay={pl.play} onPause={pl.pause} onStep={(dd) => { if (dd < 0 && pl.clock > closes[step]) pl.step(-1); else go(step + dd); }}
            speed={pl.speed} onSpeed={pl.setSpeed} pos={step} max={last} onSeek={go} onStart={() => go(0)}
            time={`${clockText(pl.clock, "UTC")} UTC`} posLabel={`Minute ${step + 1}/${last + 1} geschlossen${live ? ` · offene Minute ${Math.floor(live.frac * 60)} s` : ""}`}
            track="Nur OHLC · 1m-Footprint aus ATAS-Replay (Reihenfolge in der Minute generiert)" candleToggle anim={review ? { mode: amLocal, set: setAmLocal } : null} probe={{ clock: pl.clock, closed: step, live }} />
          {sel && <div className="flex flex-wrap gap-1.5 text-[11px]">
            {review && sel.breakTime && <button className={btn} onClick={() => jumpTime(new Date(Date.parse(sel.breakTime!) - 60_000).toISOString())} data-testid="pp1-jump-review">→ Start (vor dem Preisbruch)</button>}
            <button className={btn} onClick={() => jumpTime(new Date(Date.parse(sel.contactBarStart) - 60_000).toISOString())} data-testid="pp1-jump-setup">→ 1 min vor Kontakt</button>
            {!review && sel.breakTime && <button className={btn} onClick={() => jumpTime(new Date(Date.parse(sel.breakTime!) - 61_000).toISOString())} data-testid="pp1-jump-prebreak">→ vor dem Bruch</button>}
            {showOutcome && sel.breakTime && <button className={btn} onClick={() => jumpTime(sel.breakTime)} data-testid="pp1-jump-break">→ Bruch/Signal</button>}
            {showOutcome && row?.exitAt && <button className={btn} onClick={() => jumpTime(row.exitAt)} data-testid="pp1-jump-exit">→ Ausstieg</button>}
          </div>}
        </div>
        <div className={review ? "grid gap-2 xl:grid-cols-2" : "space-y-2"}>
          {(!review || showBot) && <Card title={title} testid="pp1-panel">
            {selAt && <>
              <p className="text-[13px] text-[var(--fg)]" data-testid="pp1-sentence">{sentence}</p>
              {selAt.broke && sel && showOutcome && <p className="mono mt-1 text-[11px]" data-testid="pp1-trigger-facts">Bruch am Schluss der Minute {hm(new Date(Date.parse(sel.breakTime!) - 60_000).toISOString())} (bekannt {hms(sel.breakTime)}) · Linie {de(sel.triggerLine)} = höchstes {sel.long ? "Hoch" : "Tief"} aller Gegenkerzen (letzte Gegenkerze {de(sel.lastCounterHigh)}) · Δ letzte Gegenkerze {de(sel.lastCounterDelta)} · Δ der Bruchminute (ganze Minute, am Schluss) {de(sel.deltaAtBreak)} · Schwelle {de(sel.deltaRequired)} = 1,5 × Ø|Δ| {de(sel.deltaRef)} der 10 Minuten bis zur letzten Gegenkerze (gleiche Einheit: Kontrakte je 1m-Kerze) · Absorption {sel.absorptionResult}{sel.absorption ? ` (${sel.absorption.side} ${de(sel.absorption.volume)} bei ${de(sel.absorption.price)}, 1m ${hm(sel.absorption.barStart)})` : ""} · Divergenz {sel.divergence == null ? "–" : sel.divergence ? "ja" : "nein"} · Stop {de(sel.stop)} (Gegenkerzen-Extrem; Reaktionsextrem {de(sel.extreme)})</p>}
              {row && fillKnown && <p className="mt-1 text-[11px] text-[var(--fg-dim)]" data-testid="pp1-trade">Fill {de(row.entry)} am Open {hm(row.entryAt)} · Stop {de(row.stop)} ({de(row.stopTicks)} Ticks) · Ziel {de(row.target)}{exitKnown ? ` · Ausstieg ${row.exitKind} ${de(row.exit)} · netto ` : ""}{exitKnown && sgn(row.net1)}</p>}
              {showOutcome && row && row.entryAt == null && row.skip && selAt.broke && <p className="mt-1 text-[11px] text-[var(--gold)]" data-testid="pp1-skip">Kein simulierter Trade: {row.skip} – dieser Bruch zählt in keiner Trade-Kohorte.</p>}
              <ol className="mt-2 max-h-[220px] space-y-0.5 overflow-y-auto border-t border-[var(--line)] pt-1 text-[11px]" data-testid="pp1-steps">
                {selSteps.map((s, i) => <li key={i} className="flex gap-2"><span className="mono text-[var(--fg-faint)]">{hms(s.time)}</span><b style={{ color: PP_STEP_COLOR[s.kind] }}>{PP_STEP_LABEL[s.kind] ?? s.kind}</b>
                  <span>{s.kind === "bruch" && !showOutcome ? `Bruch über ${de(selAt.line ?? sel?.triggerLine)} – Filterwerte nach dem Vergleich` : minuteText(s.text)}</span></li>)}
              </ol>
            </>}
          </Card>}
          {review && <Card title="Mein Blick · bis zum Cursor bekannt" testid="pp1-myview">
            <p className="text-[11px] text-[var(--fg-dim)]">Kurs, VWAP, Delta je abgeschlossener Minute, Zonen (Stand nach dem letzten Minutenschluss, ±60 Punkte) und Heavy-Absorption-Marker des 1m-Nachbaus
              (<span style={{ color: SELL }}>● Sell</span> / <span style={{ color: BUY }}>● Buy</span>, Zahl = Volumen, bekannt erst am Minutenschluss). Deine 4RxV-Blase kann davon abweichen – anderer Chart, andere Kerzen.</p>
            <p className="mono mt-1 text-[11px]">Marker bekannt: {marksNow.length} · Zonen in Reichweite: {zonesNear.map((z) => z.label).join(", ") || "–"}</p>
          </Card>}
          {boxMsg && <Card title="Box" testid="pp1-box-sentence"><p className="text-[12px]">{boxMsg}</p></Card>}
          {!review && <Card title={`Boxen bis ${new Date(now).toISOString().slice(11, 16)} UTC`} testid="pp1-boxes">
            <Table head={["#", "Richtung", "Kontakt", "Stand"]} rows={boxes.map(({ c, at }) => [c.id === sel?.id ? `▶ ${c.id}` : c.id, `${c.direction} ${c.situation}`, hm(c.contactBarStart), <span key="s" className="text-[11px]">{minuteText(at.sentence)}</span>])}
              onRow={(i) => { const b = boxes[i]; setBoxMsg(`#${b.c.id}: ${minuteText(b.at.sentence)}`); }} />
          </Card>}
        </div>
      </div>
    </div>
  );
}
