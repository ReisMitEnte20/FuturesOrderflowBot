// „Setup ansehen“: gespeicherte Entscheidungen des Setup-Beobachters (Regel „Gescheiterter Ausbruch mit Delta-Bestätigung“ V1)
// Tick für Tick. Der Server wiederholt den Lauf und liefert Ereignisse/Zustände; JEDE Aussage hier stammt aus gespeicherten Schritten
// (bekannt ab ihrem Ereignis) oder dem aufgezeichneten Zustand am Cursor – das Dashboard rechnet die Regel nicht nach.
// Beim Zurückspulen verschwinden spätere Marker, Level und Gründe wieder. Keine Orders, keine Fills, kein PnL.
import { useEffect, useMemo, useState } from "react";
import { TickReplayChart, type ReplayMarker, type ReplaySlot } from "@/components/research/TickReplayChart";
import { ReplayBar, TICK_SPEEDS } from "@/components/chartreplay/ReplayBar";
import { FootprintLadder } from "@/components/chartreplay/replayParts";
import { useReplayPlayer, gapJump, tickTrack } from "@/components/chartreplay/useReplayPlayer";
import { indexOfEvent, marketTime } from "@/lib/replayClock";
import { mtfApi, visibleBars, stateAt, type MtfReplayWindow, type MtfRunResult, type MtfRunIndexEntry, type SetupCandidate, type SetupLevel, type SetupStep, type ViewKey } from "@/lib/mtfApi";
import { ppAt, PP_STEP_COLOR, PP_STEP_LABEL } from "@/lib/ppBox";
import type { ReplayZone } from "@/components/research/TickReplayChart";
import { DecisionBar, useDecision } from "@/components/chartreplay/DecisionReview";
import type { BotCase } from "@/lib/ppReview";

/** Schritte, die vor dem eigenen Urteil bei „Bot einblenden“ sichtbar sein dürfen (ohne Filterurteil und Ausgang). */
const PRE_STEPS = new Set(["poi", "impuls", "gegen1", "gegen2", "gegen3", "absorption", "bruch"]);

const btn = "h-[28px] rounded-md border border-[var(--line-2)] px-2.5 text-xs text-[var(--fg)] disabled:opacity-40";
const btnOn = "h-[28px] rounded-md bg-[var(--key)] px-2.5 text-xs font-semibold text-black disabled:opacity-40";
const n = (v: number | null | undefined) => (v == null ? "–" : Number(v).toLocaleString("de-DE", { maximumFractionDigits: 4, useGrouping: false }));
const hms = (iso: string | null | undefined) => (iso ? new Date(iso).toISOString().slice(11, 23) : "–");
const hm = (iso: string | null | undefined) => (iso ? new Date(iso).toISOString().slice(11, 16) : "–");
const money = (v: number | null | undefined) => (v == null ? "–" : v.toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
const TRADE_KINDS = ["Signal", "Fill", "Stop erreicht", "Ziel erreicht", "Ausstieg"];
/** „im unteren/oberen Docht“ (Dativ) aus dem gespeicherten Wert „unterer/oberer Docht“. */
const imDocht = (w: string | null | undefined) => (w === "unterer Docht" ? "im unteren Docht" : w === "oberer Docht" ? "im oberen Docht" : `im ${w ?? "Docht"}`);
const STEP_COLOR: Record<string, string> = { Ausbruch: "#e8b54a", "1m-Bestätigung": "#22b8f0", "4RxV-Triggerkerze": "#b48cf2", Ende: "#f0506e", "Level gültig": "#e8b54a", "Level-Bilanz": "#9aa7b8",
  "HVN-Prüfung": "#5b8def", "HA-Marker": "#ff8c42", Filterurteil: "#5b8def", Signal: "#b48cf2", Fill: "#2fd08a", "Stop erreicht": "#f0506e", "Ziel erreicht": "#2fd08a", Ausstieg: "#9aa7b8" };

/** Auswahl: gespeicherte Beobachterläufe → Kandidaten, ohne Kandidat die gespeicherten Momente (Level gültig / Level-Bilanz). */
export function SetupObserverPage({ runId, sid, at, onPick, onBack, backLabel = "← Replay", review = false }: {
  runId: string | null; sid: number | null; at: string | null; onPick: (kv: Record<string, string | null>) => void; onBack: () => void; backLabel?: string; review?: boolean;
}) {
  const [runs, setRuns] = useState<MtfRunIndexEntry[] | null>(null);
  const [run, setRun] = useState<MtfRunResult | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { mtfApi.runs().then((r) => setRuns(r.filter((x) => (x.strategy.startsWith("Setup-Beobachter") || x.strategy.startsWith("Gescheiterter Ausbruch") || x.strategy.startsWith("POI-Pullback"))))).catch((e) => setErr(String(e?.message ?? e))); }, []);
  useEffect(() => { if (!runId && runs?.length) onPick({ setup: runs[0].runId, sid: null, sat: null }); }, [runId, runs]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { setRun(null); if (runId) mtfApi.get(runId).then(setRun).catch((e) => setErr(String(e?.message ?? e))); }, [runId]);

  if (err) return <p className="p-4 text-[12px] text-[var(--red)]">{err} <button className={btn} onClick={onBack}>zurück</button></p>;
  if (runs && runs.length === 0) return <p className="p-4 text-[12px] text-[var(--fg-dim)]">Noch kein Lauf des Setup-Beobachters gespeichert. <button className={btn} onClick={onBack}>zurück</button></p>;
  if (!run) return <p className="p-4 text-[12px] text-[var(--fg-dim)]">Lade Beobachterlauf …</p>;
  const pp = run.poiPullback ?? null;
  if (pp) return (
    <div className="space-y-2" data-testid="setup-observer">
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[11px] space-y-1.5">
        <div className="flex flex-wrap items-center gap-2">
          <button className={btn} onClick={onBack} data-testid="setup-back">{backLabel}</button>
          <b className="text-[13px] text-[var(--fg)]">Setup ansehen</b>
          <span className="text-[var(--fg-dim)]">{pp.rule} {pp.version} · {pp.variant} · echte Ticks (simulierte Fills, keine Live-Orders)</span>
          <select className="h-[28px] min-w-[300px] rounded border border-[var(--cyan)] bg-[var(--bg-2)] px-1 text-[11px]" value={sid != null ? String(sid) : ""} data-testid="setup-pick"
            onChange={(e) => onPick({ sid: e.target.value, sat: null })}>
            <option value="" disabled>{pp.cases.length} Kandidat(en) – wählen …</option>
            {pp.cases.map((c) => <option key={c.id} value={c.id}>{review ? `#${c.id} · Kontakt ${hm(c.contactBarStart)}` : <>#{c.id} {c.direction} {c.situation} · Kontakt {hm(c.contactBarStart)} · {c.zoneLabels.join(", ")} · {c.baseSignal ? (c.fullSignal ? "Signal Hauptmodell" : "nur Preisbruch") : `verfallen: ${c.endReason ?? ""}`.slice(0, 60)}</>}</option>)}
          </select>
          <button className={review ? btnOn : btn} onClick={() => onPick({ rv: review ? null : "1" })} data-testid="setup-review-toggle">Meine Entscheidung</button>
        </div>
        <div className="text-[var(--fg-dim)]">{run.dataCheck?.label} · 1m Scale {run.contextScales?.["1m"] ?? "–"}, 5m Scale {run.contextScales?.["5m"] ?? "–"} · Heavy Absorption: {pp.haSource}</div>
      </section>
      {sid != null && <MtfSetupReplay key={`${runId}|${sid}|${review}`} run={run} pick={{ id: sid }} onJournal={onBack} review={review} />}
    </div>
  );
  const rep = run.setup;
  if (!rep) return <p className="p-4 text-[12px] text-[var(--red)]">Dieser Lauf enthält keine Setup-Auswertung.</p>;
  const notes = rep.notes;
  const options: { key: string; label: string; kv: Record<string, string | null> }[] = [
    ...rep.candidates.map((c) => ({ key: `c${c.id}`, label: `#${c.id} ${c.direction} · Ausbruch ${hms(c.breakTime)} · Level ${n(c.level)} · ${c.status}`, kv: { sid: String(c.id), sat: null } })),
    ...(rep.candidates.length === 0 ? notes.filter((x) => x.kind !== "5m-Vorgeschichte fehlt").map((x) => ({ key: `n${x.event}${x.kind}`, label: `${hms(x.time)} · ${x.kind === "Level gültig" ? "Level gültig (erste Auswertung möglich)" : "Level-Bilanz (warum kein Ausbruch)"}`, kv: { sid: null, sat: x.time } })) : []),
  ];
  const selKey = sid != null ? `c${sid}` : at ? options.find((o) => o.kv.sat === at)?.key ?? "" : "";
  return (
    <div className="space-y-2" data-testid="setup-observer">
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[11px] space-y-1.5">
        <div className="flex flex-wrap items-center gap-2">
          <button className={btn} onClick={onBack} data-testid="setup-back">{backLabel}</button>
          <b className="text-[13px] text-[var(--fg)]">Setup ansehen</b>
          <span className="text-[var(--fg-dim)]">{rep.rule} · Version {rep.version} · {rep.variant === "Beobachter" || !rep.variant ? "Beobachter (keine Orders, keine Fills, kein PnL)" : `Backtest „${rep.variant}“ · Testmodell v1 (simulierte Fills, keine Live-Orders)`}</span>
          <select className="h-[28px] rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[11px]" value={runId ?? ""} onChange={(e) => onPick({ setup: e.target.value, sid: null, sat: null })} data-testid="setup-run">
            {(runs ?? []).map((r) => <option key={r.runId} value={r.runId}>{r.dataset ?? r.runId} · {r.createdUtc.slice(0, 16).replace("T", " ")}</option>)}
          </select>
          <select className="h-[28px] min-w-[300px] rounded border border-[var(--cyan)] bg-[var(--bg-2)] px-1 text-[11px]" value={selKey} data-testid="setup-pick"
            onChange={(e) => { const o = options.find((x) => x.key === e.target.value); if (o) onPick(o.kv); }}>
            <option value="" disabled>{rep.candidates.length ? `${rep.candidates.length} Kandidat(en) – wählen …` : "kein Kandidat – Moment wählen …"}</option>
            {options.map((o) => <option key={o.key} value={o.key}>{o.label}</option>)}
          </select>
        </div>
        <div className="text-[var(--fg-dim)]">{run.dataCheck?.label} · 4RxV: {rep.startC ?? "ohne Start C"} · 1m Scale {run.contextScales?.["1m"] ?? "–"}, 5m Scale {run.contextScales?.["5m"] ?? "–"}</div>
        {/* Übersicht nur in der Auswahl – im geöffneten Replay erscheint jeder Grund erst ab seinem Ereignis. */}
        {rep.candidates.length === 0 && sid == null && !at && (
          <div className="rounded border border-[var(--gold)] p-2 text-[var(--fg)]" data-testid="setup-none">
            <b>In diesem Lauf hat kein Kandidat begonnen.</b>
            <ul className="mt-1 list-disc pl-4 text-[var(--fg-dim)]">
              {notes.map((x) => <li key={`${x.event}${x.kind}`}><span className="font-mono">{hms(x.time)}</span> {x.text}</li>)}
            </ul>
          </div>
        )}
      </section>
      {(sid != null || at) && <MtfSetupReplay key={`${runId}|${sid}|${at}`} run={run} pick={sid != null ? { id: sid } : { at: at! }} onJournal={onBack} />}
    </div>
  );
}

type Layout = "alle" | ViewKey;
/** Marker unabhängig vom Chart: Ereignis (Zeitpunkt), optional Sicht + Bar, in der er entstand. */
interface Mark { event: number; price: number; kind: ReplayMarker["kind"]; label: string; side: string; color?: string; focus?: boolean; view?: string | null; bar?: number | null; only?: ViewKey }

/**
 * Setup-/Trade-Replay auf echten Ticks: EIN Player (eine Uhr, ein Cursor) für alle drei Charts. „Alle“ zeigt 4RxV groß, 1m und 5m
 * daneben und den 1m-Footprint; ein Chartwechsel ändert nur die Darstellung – Uhr, Position, Play/Pause bleiben.
 */
export function MtfSetupReplay({ run, pick, onJournal, review = false }: { run: MtfRunResult; pick: { id?: number; at?: string }; onJournal?: () => void; review?: boolean }) {
  const [w, setW] = useState<MtfReplayWindow | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [boxMsg, setBoxMsg] = useState<string | null>(null);
  const [layout, setLayout] = useState<Layout>(() => (typeof window !== "undefined" && window.innerWidth < 1280 ? "rangeXV" : "alle"));

  useEffect(() => {
    const ac = new AbortController();
    setW(null); setErr(null);
    mtfApi.setup(run.runId, pick, ac.signal).then(setW).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [run.runId, pick.id, pick.at]); // eslint-disable-line react-hooks/exhaustive-deps

  // Eine Einheit = ein Trade (Rohereignis). Uhr und Cursor kommen aus EINEM Player (lib/replayClock).
  const ids = useMemo(() => (w?.events ?? []).map((e) => e[0]), [w]);
  const times = useMemo(() => (w ? w.events.map((e) => Date.parse(e[1])) : null), [w]);
  // Prüfmodus: pausiert 20 s vor dem Preisbruch (genug linke Historie im Fenster ab 1 min vor dem Kontakt).
  const startIdx = useMemo(() => {
    if (!w) return 0;
    const bt = review && w.pullback?.breakTime ? Date.parse(w.pullback.breakTime) - 20_000 : null;
    if (bt != null) { let i = 0; for (let k = 0; k < w.events.length; k++) if (Date.parse(w.events[k][1]) <= bt) i = k; return i; }
    return indexOfEvent(ids, w.startEvent ?? w.fromEvent);
  }, [w, ids, review]);
  const d = useDecision(run.runId, review && run.poiPullback ? pick.id ?? null : null);
  const player = useReplayPlayer(times, startIdx);
  const idxOf = useMemo(() => new Map(ids.map((e, i) => [e, i])), [ids]);
  const seekEvent = (e: number) => player.seek(indexOfEvent(ids, e));

  if (err) return <div className="rounded-lg border border-[var(--red)] p-4 text-xs text-[var(--red)]" data-testid="setup-error">Replay nicht möglich: {err}</div>;
  if (!w) return (
    <div className="space-y-2">
      <div className="flex h-[480px] items-center justify-center rounded-lg border border-[var(--line)] bg-[var(--panel)] text-[13px] text-[var(--cyan)]" data-testid="setup-loading" role="status">
        <span className="animate-pulse">Lauf wird bis zu diesem Trade wiederholt …</span>
      </div>
      <ReplayBar unit="Trade" playing={false} atEnd={false} onPlay={() => {}} onPause={() => {}} onStep={() => {}} speeds={TICK_SPEEDS} speed={1} onSpeed={() => {}}
        pos={0} max={0} onSeek={() => {}} time="–" loading="Daten werden geladen – die Steuerung ist danach sofort bereit." />
    </div>
  );
  const cursor = w.events[player.idx]?.[0] ?? w.fromEvent;

  const c = w.setup ?? null;
  const pc = w.pullback ?? null;
  const pa0 = pc ? ppAt(pc, (x) => x.event != null && x.event <= cursor) : null;
  const rv = review && !!pc;
  const showBot = !rv || d.botOn || d.revealed;
  const showOutcome = !rv || d.revealed;
  // Vor dem eigenen Urteil: Bot-Schritte ohne Filterurteil; ohne „Bot einblenden“ gar keine Bot-Anzeige.
  const pa = pa0 && showBot ? (showOutcome ? pa0 : { ...pa0, steps: pa0.steps.filter((s) => PRE_STEPS.has(s.kind)),
    sentence: pa0.broke ? `${pc!.direction}-Preisbruch über ${n(pa0.line ?? pc!.triggerLine)} erkannt – Filterurteil und Ausgang erst nach deinem Vergleich.` : pa0.sentence }) : null;
  const tick = run.tickSize || 0.25;
  const dirn = c?.direction ?? pc?.direction ?? "";
  const ev = w.events[idxOf.get(cursor) ?? 0];
  const st = stateAt(w, cursor);

  // Scale je Chart aus dem gespeicherten Lauf (4RxV je Session, 1m/5m aus den Kontext-Einstellungen).
  const rd = run.readiness ?? [];
  const fromMs = Date.parse(w.fromUtc);
  const seg = rd.find((r) => r.session === (c?.session ?? pc?.session)) ?? rd.find((r) => fromMs >= Date.parse(r.segmentStart) && fromMs <= Date.parse(r.lastTick ?? r.segmentStart)) ?? rd[0];
  const scaleOf: Record<ViewKey, number | null> = { rangeXV: seg?.rangeScale ?? null, "1m": run.contextScales?.["1m"] ?? null, "5m": run.contextScales?.["5m"] ?? null };
  const viewLabel = (v: ViewKey) => `${v === "rangeXV" ? "4RxV" : v}${scaleOf[v] != null ? ` · Scale ${scaleOf[v]}` : ""}`;
  const settledMs = seg?.rangeSettledAt ? Date.parse(seg.rangeSettledAt) : null;

  // Nur, was bei `cursor` schon bekannt war.
  const steps = c ? c.steps.filter((s) => s.event <= cursor) : [];
  const notes = (w.setupNotes ?? []).filter((x) => x.event <= cursor);
  const levelsKnown = (w.levels ?? []).filter((l) => l.knownAtEvent <= cursor);
  const marks: Mark[] = [];
  for (const s of c ? steps : notes.filter((x) => x.kind === "Level-Bilanz")) {
    const price = s.kind === "Trigger" || s.kind === "Ausbruch" ? s.rawPrice : s.kind === "1m-Bestätigung" ? s.displayedPrice : s.level ?? (s.event >= w.fromEvent ? w.events[idxOf.get(s.event) ?? 0]?.[2] : null);
    if (price == null) continue;
    if (s.kind === "Trigger") marks.push({ event: s.event, view: s.view, bar: s.bar, kind: "signal", price, side: c!.direction, label: `Trigger ${n(s.rawPrice)}`, focus: true });
    else if (s.kind !== "4RxV-Kerze falsches Delta" && s.kind !== "4RxV nicht synchron") marks.push({ event: s.event, view: s.view, bar: s.bar, kind: "step", price, side: c?.direction ?? "", label: s.kind, color: STEP_COLOR[s.kind] });
  }
  const lines: { price: number; label: string; color: string; dashed?: boolean }[] = [];
  if (c) {
    if (cursor >= c.levelKnownAtEvent) lines.push({ price: c.level, label: `${c.direction}-Level ${n(c.level)} (5m ${hm(c.levelBarStart)}${cursor >= c.breakEvent ? ", fixiert" : ""})`, color: "#e8b54a", dashed: cursor < c.breakEvent });
    const tb = steps.find((s) => s.kind === "4RxV-Triggerkerze");
    if (tb && c.triggerLevel != null) lines.push({ price: c.triggerLevel, label: `Trigger ${c.direction === "Long" ? "über" : "unter"} ${n(c.triggerLevel)} (4RxV #${c.triggerBarIndex})`, color: "#b48cf2", dashed: true });
  } else {
    const l = levelsKnown[levelsKnown.length - 1];
    if (l) { lines.push({ price: l.low, label: `5m ${hm(l.start)} Tief ${n(l.low)} (Long-Level)`, color: "#e8b54a" }); lines.push({ price: l.high, label: `5m ${hm(l.start)} Hoch ${n(l.high)} (Short-Level)`, color: "#e8b54a" }); }
  }
  if (pc && pa) {
    for (const s of pa.steps) if (s.price != null && s.event != null)
      marks.push({ event: s.event, kind: s.kind === "signal" ? "signal" : "step", price: s.price, side: pc.direction, label: PP_STEP_LABEL[s.kind] ?? s.kind, color: PP_STEP_COLOR[s.kind], focus: s.kind === "signal" });
    if (pa.line != null && !pa.ended) lines.push({ price: pa.line, label: `Triggerlinie ${n(pa.line)} (höchstes ${pc.long ? "Hoch" : "Tief"} der Gegenkerzen)`, color: "#b48cf2", dashed: true });
    if (pa.lastHigh != null && pa.lastHigh !== pa.line && !pa.ended) lines.push({ price: pa.lastHigh, label: `letzte Gegenkerze ${n(pa.lastHigh)}`, color: "#ff8c42", dashed: true });
    if (pa.broke && pc.triggerLine != null) lines.push({ price: pc.triggerLine, label: `Triggerlinie ${n(pc.triggerLine)} · gebrochen ${hms(pc.breakTime)}`, color: "#b48cf2" });
  }
  // Filter (nur Filtervariante) und Trade (nur Backtest) – gespeicherte Werte, jeweils erst ab dem Ereignis sichtbar, ab dem der Bot sie kannte.
  const f = c?.filter ?? null, tr = c?.trade ?? (showOutcome ? pc?.trade : null) ?? null;
  const X = (kind: string, event: number, time: string, text: string, extraProps: Partial<SetupStep> = {}): SetupStep =>
    ({ kind, event, time, text, level: null, rawPrice: null, displayedPrice: null, view: null, bar: null, ...extraProps });
  const extra: SetupStep[] = [];
  if (f?.hvn) extra.push(X("HVN-Prüfung", f.hvn.event, f.hvn.time, `${f.hvn.text} Quelle: ${f.hvn.source}.`));
  if (f?.ha?.firstSeenEvent != null) extra.push(X("HA-Marker", f.ha.firstSeenEvent, f.ha.firstSeenTime!,
    `Heavy-Absorption-Marker ${imDocht(f.ha.wick)} bei ${n(f.ha.price)} (Wert ${n(f.ha.value)}, Schwelle ${n(Math.round((f.ha.threshold ?? 0) * 100) / 100)}). Quelle: ${f.ha.source}.`, { view: "1m", bar: c!.confirmBar1, displayedPrice: f.ha.price }));
  if (f?.decidedAtEvent != null) extra.push(X("Filterurteil", f.decidedAtEvent, f.decidedAt!, f.text));
  if (tr) {
    extra.push(X("Signal", tr.signalEvent, tr.signalTime, tr.status === "nicht eingestiegen" && tr.reason
      ? `Signal ${n(tr.signalRawPrice)} – kein Einstieg: ${tr.reason}` : `Signal: Triggertrade ${n(tr.signalRawPrice)} (noch kein Fill). Stop ${n(tr.stop)} = ${tr.stopBasis}.`));
    if (tr.entryEvent != null) extra.push(X("Fill", tr.entryEvent, tr.entryTime!, `Einstieg gefüllt bei ${n(tr.entryPrice)} (Ereignis #${tr.entryEvent}, Slippage enthalten). Stop ${n(tr.stop)} · Stopweite ${n(tr.r)} Pkt · Ziel ${pc ? "50 Ticks" : "2R"} ${n(tr.target)}.`));
    if (tr.exitTriggerEvent != null) extra.push(X(`${tr.exitKind} erreicht`, tr.exitTriggerEvent, tr.exitTriggerTime!,
      `Rohtrade ${n(tr.exitTriggerRawPrice)} erreicht ${tr.exitKind} ${n(tr.exitKind === "Stop" ? tr.stop : tr.target)} – Marktorder, Fill frühestens beim nächsten Ereignis.`));
    if (tr.exitEvent != null && tr.exitTime) extra.push(X("Ausstieg", tr.exitEvent, tr.exitTime,
      `Ausstieg gefüllt bei ${n(tr.exitPrice)} (${tr.exitKind}). Brutto ${money(tr.grossPnL)} USD · Gebühren ${money(tr.fees)} USD · netto ${money(tr.netPnL)} USD.`));
  }
  const extraKnown = extra.filter((x) => x.event <= cursor);
  if (f?.hvn?.zone && cursor >= f.hvn.event) {
    const z = f.hvn.zone;
    lines.push({ price: z.high, label: `HVN ${n(z.low)}–${n(z.high)} (Profil ${hm(z.profileStart)}–${hm(z.profileEnd)}${z.profileOpen ? ", laufend" : ""}) · Nachbau`, color: "#5b8def" }, { price: z.low, label: "", color: "#5b8def" });
  }
  const haStep = extra.find((x) => x.kind === "HA-Marker");
  if (haStep && f?.ha?.price != null && cursor >= haStep.event) marks.push({ event: haStep.event, view: "1m", bar: c!.confirmBar1, kind: "step", price: f.ha.price, side: c!.direction, label: `HA ${n(f.ha.value)}`, color: "#ff8c42" });
  // Signal (Rohpreis des Triggertrades) und Fill (inkl. Slippage) sind getrennte Marker; Stop/Ziel erst ab dem Fill, mit dem sie fixiert sind.
  if (tr?.entryEvent != null && cursor >= tr.entryEvent) {
    if (tr.entryPrice != null) marks.push({ event: tr.entryEvent, kind: "entry", price: tr.entryPrice, side: dirn, label: `Fill ${n(tr.entryPrice)}` });
    if (tr.stop != null) lines.push({ price: tr.stop, label: `Stop ${n(tr.stop)} (fixiert beim Fill)`, color: "#f0506e", dashed: true });
    if (tr.target != null) lines.push({ price: tr.target, label: `${pc ? "Ziel 50 Ticks" : "Ziel 2R"} ${n(tr.target)}`, color: "#2fd08a", dashed: true });
  }
  if (tr?.exitEvent != null && tr.exitPrice != null && cursor >= tr.exitEvent) marks.push({ event: tr.exitEvent, kind: "exit", price: tr.exitPrice, side: dirn, label: `Ausstieg ${n(tr.exitPrice)}` });

  // Heavy-Absorption-Marker des 1m-Nachbaus, die der Bot kannte – je erst ab ihrem Ereignis, nur im 1m-Chart (dort entstanden).
  const haKnown = (w.pullbackMarkers ?? []).filter((m) => m.knownEvent != null && m.knownEvent <= cursor);
  for (const m of haKnown) {
    const b1 = (w.closedBars["1m"] ?? []).find((b) => Date.parse(b[1] as unknown as string) === Date.parse(m.barStart));
    if (!b1) continue; // Kerze liegt vor dem Fenster – nicht an die laufende Kerze hängen
    marks.push({ event: m.knownEvent!, only: "1m", view: "1m", bar: b1[0], kind: "step", price: (m.price + m.rowTop) / 2, side: m.side === "Sell" ? "Long" : "Short",
      label: `HA ${m.side} ${n(m.volume)}`, color: m.side === "Sell" ? "#f0506e" : "#2fd08a" });
  }
  // Mein Blick: die bekannte POI-Zone (ab dem Kontakt) ohne Box, Richtung oder Bot-Linien.
  if (rv && !pa && pc && pa0?.visible) {
    lines.push({ price: pc.zoneUpper, label: `POI ${pc.zoneLabels.join(", ")} ${n(pc.zoneLower)}–${n(pc.zoneUpper)}`, color: "#e8b54a" });
    if (pc.zoneLower !== pc.zoneUpper) lines.push({ price: pc.zoneLower, label: "", color: "#e8b54a" });
  }
  if (rv && d.review.trigger != null) lines.push({ price: d.review.trigger, label: `Mein Trigger ${n(d.review.trigger)}`, color: "#22b8f0", dashed: true });
  if (rv && d.review.stop != null) lines.push({ price: d.review.stop, label: `Mein Stop ${n(d.review.stop)}`, color: "#22b8f0", dashed: true });

  // Ein Chart je Sicht – alle aus demselben Cursor.
  const chartFor = (v: ViewKey) => {
    const bars = visibleBars(w, v, cursor);
    const slots: ReplaySlot[] = bars.map((b) => ({
      label: `${v === "rangeXV" ? "R" : ""}${b.index}`, range: `${v === "rangeXV" ? "4RxV" : v} #${b.index} · ${b.status}`, status: b.status === "offen" ? "laufend" : "abgeschlossen",
      candle: { bucket: b.index, firstIdx: 0, lastIdx: 0, open: b.open, high: b.high, low: b.low, close: b.close, volume: b.volume, buyVolume: b.buy, sellVolume: b.sell, trades: 0 },
    }));
    const slotOfEvent = (e: number) => {
      const cl = (w.closedBars[v] ?? []).find((b) => b[9] <= e && e < b[10]);
      const idx = cl ? cl[0] : bars[bars.length - 1]?.index;
      return bars.findIndex((b) => b.index === idx);
    };
    const slotOf = (m: Mark) => {
      if (m.view === v && m.bar != null) { const i = bars.findIndex((b) => b.index === m.bar); if (i >= 0) return i; }
      return slotOfEvent(m.event);
    };
    const markers: ReplayMarker[] = [];
    for (const m of marks) { if (m.only && m.only !== v) continue; const slot = slotOf(m); if (slot >= 0) markers.push({ kind: m.kind, slot, price: m.price, side: m.side, label: m.label, color: m.color, focus: m.focus }); }
    const currentSlot = bars.length && bars[bars.length - 1].status === "offen" ? bars.length - 1 : null;
    // Gelbe Box: ab der ersten Kerze der Kontaktminute bis zum Cursor bzw. Kandidatenende; Höhe nur aus bereits sichtbaren Kerzen.
    const zones: ReplayZone[] = [];
    let box: { from: number; to: number } | null = null;
    if (pc && pa?.visible && bars.length) {
      const firstEv = w.events.find((e) => Date.parse(e[1]) >= Date.parse(pc.contactBarStart))?.[0] ?? w.fromEvent;
      let from = slotOfEvent(firstEv); if (from < 0) from = 0;
      let to = pa.ended && pc.endEvent != null ? slotOfEvent(pc.endEvent) : bars.length - 1; if (to < from) to = bars.length - 1;
      const inBox = bars.slice(from, to + 1);
      if (inBox.length) {
        const lo = Math.min(...inBox.map((b) => b.low), pc.zoneLower), hi = Math.max(...inBox.map((b) => b.high), pc.zoneUpper);
        zones.push({ fromSlot: from, toSlot: to, low: lo, high: hi, color: showOutcome && pc.fullSignal && pa.broke ? "#2fd08a" : "#f0c419", label: `#${pc.id} ${pc.direction} ${pc.situation}`, opacity: 0.16 });
        zones.push({ fromSlot: from, toSlot: to, low: pc.zoneLower, high: pc.zoneUpper, color: "#e8b54a", label: pc.zoneLabels.join(", "), opacity: 0.1 });
        box = { from, to };
      }
    }
    return { bars, slots, markers, currentSlot, zones, box };
  };
  const charts: Record<ViewKey, ReturnType<typeof chartFor>> = { rangeXV: chartFor("rangeXV"), "1m": chartFor("1m"), "5m": chartFor("5m") };

  // 1m-Footprint der laufenden 1m-Kerze aus den Rohtrades des Fensters (Raster = 1m-Scale). Beginnt die Kerze vor dem Fenster: als Teil markiert.
  const grid = (run.tickSize || 0.25) * (scaleOf["1m"] ?? 1);
  const m1Closed = (w.closedBars["1m"] ?? []).filter((b) => b[10] <= cursor);
  const m1First = m1Closed.length ? m1Closed[m1Closed.length - 1][10] : null;
  const fpComplete = m1First != null && m1First >= w.fromEvent;
  const fpFrom = fpComplete ? m1First! : w.fromEvent;
  const fpMap = new Map<number, { price: number; bid: number; ask: number; trades: number }>();
  for (const e of w.events) {
    if (e[0] < fpFrom || e[0] > cursor) continue;
    const p = Math.floor(e[2] / grid + 1e-9) * grid;
    let l = fpMap.get(p); if (!l) { l = { price: p, bid: 0, ask: 0, trades: 0 }; fpMap.set(p, l); }
    if (e[4] > 0) l.ask += e[3]; else if (e[4] < 0) l.bid += e[3];
    l.trades++;
  }
  const fpLevels = [...fpMap.values()].sort((a, b) => b.price - a.price);
  const m1Open = st?.[2] as number[] | undefined;
  const fpTitle = m1Open?.length ? `1m #${m1Open[0]} · Raster ${n(grid)}${fpComplete ? "" : " · erst ab Fensterbeginn"}` : "";

  const fSent = !f ? null : f.decidedAtEvent != null && cursor >= f.decidedAtEvent ? f.text
    : [f.hvn && cursor >= f.hvn.event ? f.hvn.text : null,
       f.ha?.firstSeenEvent != null && cursor >= f.ha.firstSeenEvent ? `Heavy-Absorption-Marker bei ${n(f.ha.price)} (Wert ${n(f.ha.value)}) seit ${hms(f.ha.firstSeenTime)} – Urteil beim 1m-Schluss.`
         : f.hvn && cursor >= f.hvn.event ? `Noch kein Heavy-Absorption-Marker ${imDocht(f.ha?.wick)}.` : null].filter(Boolean).join(" ") || null;
  const tSent = [...extraKnown].reverse().find((x) => TRADE_KINDS.includes(x.kind))?.text ?? null;
  const ppSteps = (list: { kind: string; event: number | null; time: string; text: string }[]) =>
    list.filter((s) => s.event != null).map((s) => X(PP_STEP_LABEL[s.kind] ?? s.kind, s.event!, s.time, s.text));
  const timeline = pc && pa ? [...ppSteps(pa.steps), ...extraKnown].sort((a, b) => a.event - b.event) : c ? [...steps, ...extraKnown].sort((a, b) => a.event - b.event) : notes;
  const stepJumps = (pc ? [...ppSteps(pc.steps), ...extra].sort((a, b) => a.event - b.event) : c ? [...c.steps, ...extra].sort((a, b) => a.event - b.event) : (w.setupNotes ?? [])).filter((s) => s.event >= w.fromEvent && s.event <= w.toEvent);
  const clockMs = player.clock;
  const rangeNote = settledMs == null ? "4RxV-Kette nicht eingeschwungen – Kerzen können von ATAS abweichen"
    : clockMs < settledMs ? `4RxV schwingt noch ein (ATAS-gleich ab ${hms(seg!.rangeSettledAt)} UTC)` : `ATAS-gleich seit ${hms(seg!.rangeSettledAt)} UTC (eingeschwungen)`;

  const chartBox = (v: ViewKey, height: number) => {
    const ch = charts[v];
    return (
      <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid={`setup-chart-${v}`} data-bars={ch.bars.length} data-open={ch.bars[ch.bars.length - 1]?.status === "offen"}>
        <div className="mb-1 flex flex-wrap items-baseline gap-x-2 text-[11px]">
          <b className="text-[12px] text-[var(--fg)]">{viewLabel(v)}</b>
          {v === "rangeXV" && <span className={settledMs != null && clockMs >= settledMs ? "text-[var(--fg-dim)]" : "text-[var(--gold)]"} data-testid="setup-range-settled">{rangeNote}</span>}
          {v !== "rangeXV" && ch.bars.length > 0 && <span className="text-[var(--fg-faint)]">Kontext · offene Kerze = bisherige Werte</span>}
        </div>
        <TickReplayChart slots={ch.slots} currentSlot={ch.currentSlot} lastPrice={ev?.[2] ?? null} follow markers={ch.markers} levels={lines} height={height} zones={ch.zones}
          onPriceClick={rv && d.mark ? (_s, p) => d.setLevel(Math.round(p / tick) * tick) : undefined}
          onSlotClick={(i) => {
            if (ch.box && pa && i >= ch.box.from && i <= ch.box.to) { setBoxMsg(pa.sentence); return; }
            if (onJournal && ch.markers.some((m) => m.slot === i && (m.kind === "entry" || m.kind === "exit"))) onJournal();
          }} />
      </div>
    );
  };
  const bar = (
    <ReplayBar unit="Trade" playing={player.playing} atEnd={player.atEnd} onPlay={player.play} onPause={player.pause} onStep={player.step}
      speeds={TICK_SPEEDS} speed={player.speed} onSpeed={player.setSpeed} pos={player.idx} max={w.events.length - 1} onSeek={player.seek}
      time={marketTime(player.clock)} posLabel={`Trade ${player.idx + 1}/${w.events.length} · ${n(ev?.[2])} · Vol ${ev?.[3]} · ${ev?.[4] > 0 ? "Buy" : ev?.[4] < 0 ? "Sell" : "?"}`}
      track={tickTrack(run)} eventMode={{ on: player.eventMode, set: player.setEventMode }} gap={gapJump(times, player, "Trade")} probe={{ clock: player.clock, idx: player.idx }} />
  );
  const sentence = (
    <section className="rounded-lg border border-[var(--gold)] bg-[var(--panel)] p-3 text-[13px] leading-snug text-[var(--fg)]" data-testid="setup-sentence">
      {rv && !pa ? <span data-testid="pp-sentence">Mein Blick: Bot ausgeblendet – Kurs, Footprint, Delta und Heavy-Absorption-Marker bis zum Cursor.</span>
        : pa ? <span data-testid="pp-sentence">{pa.sentence}</span> : c ? candidateSentence(c, steps, cursor, st) : levelSentence(levelsKnown, notes, st)}
      {pa && boxMsg && <div className="mt-1.5 rounded border border-[#f0c419] p-1.5 text-[12px]" data-testid="pp-box-sentence">Box: {boxMsg} <button className="ml-1 text-[var(--fg-dim)] underline" onClick={() => setBoxMsg(null)}>schließen</button></div>}
      {pc && pa?.broke && showOutcome && <div className="mt-1.5 border-t border-[var(--line)] pt-1.5 font-mono text-[11px]" data-testid="pp-trigger-facts">
        Bruch {hms(pc.breakTime)} (Ereignis #{pc.breakEvent}) bei {n(pc.breakPrice)} · Triggerlinie {n(pc.triggerLine)} = höchstes {pc.long ? "Hoch" : "Tief"} aller Gegenkerzen (letzte Gegenkerze {n(pc.lastCounterHigh)}) · letzte Gegenkerze Δ {n(pc.lastCounterDelta)} · Δ seit Schluss der letzten Gegenkerze bis einschließlich Bruchtrade (laufend, 4RxV) {n(pc.deltaAtBreak)} · Schwelle {n(pc.deltaRequired)} = 1,5 × Ø|Δ| {n(pc.deltaRef)} je 4RxV-Kerze (10 Kerzen bis zur letzten Gegenkerze) · Absorption {pc.absorptionResult}{pc.absorption ? ` (${pc.absorption.side} ${n(pc.absorption.volume)} bei ${n(pc.absorption.price)})` : ""} · Divergenz {pc.divergence == null ? "–" : pc.divergence ? "ja" : "nein"} (nur Protokoll)</div>}
      {fSent && <div className="mt-1.5 border-t border-[var(--line)] pt-1.5" data-testid="setup-filter-sentence">{fSent}</div>}
      {tSent && <div className="mt-1.5 border-t border-[var(--line)] pt-1.5" data-testid="setup-trade-sentence">{tSent}</div>}
    </section>
  );
  const trail = rv && !pa ? null : (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[11px]" data-testid="setup-steps">
      <b className="text-[var(--fg)]">{c ? `Schritte #${c.id} ${c.direction}` : pc ? `Schritte #${pc.id} ${pc.direction} (${pc.situation})` : "Hinweise der Regel"} bis Trade {cursor}</b>
      <span className="ml-1 text-[var(--fg-faint)]">· Klick springt zum Schritt; spätere Schritte sind bis dahin unbekannt</span>
      <ol className="mt-1 space-y-1">
        {timeline.map((s, i) => <li key={`${s.event}${s.kind}`} className="cursor-pointer border-l-2 pl-2 hover:bg-[var(--panel-3)]" style={{ borderColor: STEP_COLOR[s.kind] ?? "var(--line-2)" }}
          onClick={() => { if (s.event >= w.fromEvent) seekEvent(s.event); }} data-testid={`setup-step-${i}`} data-event={s.event}>
          <span className="font-mono text-[var(--fg-faint)]">#{s.event} {hms(s.time)}</span> <b>{s.kind}</b><div className="text-[var(--fg-dim)]">{s.text}</div></li>)}
      </ol>
    </section>
  );
  const fpBox = <FootprintLadder levels={fpLevels} title={fpTitle} partial={!!m1Open?.length} />;
  const views: [Layout, string][] = [["alle", "Alle Charts"], ["rangeXV", viewLabel("rangeXV")], ["1m", viewLabel("1m")], ["5m", viewLabel("5m")]];

  return (
    <div className="mtf-fade space-y-2" data-testid="setup-replay" data-cursor={cursor} data-clock={player.clock} data-layout={layout}
      data-state={JSON.stringify({ cursor, review: rv, showBot, showOutcome, ha: haKnown.map((m) => `${m.side} ${m.price}`), pp: pa ? { visible: pa.visible, steps: pa.steps.map((s) => s.kind), ended: pa.ended, broke: pa.broke, line: pa.line, box: charts.rangeXV.box, zones: charts.rangeXV.zones.length } : null, steps: steps.map((s) => s.kind), extra: extraKnown.map((x) => x.kind), notes: notes.map((x) => x.kind), lines: lines.map((l) => l.price),
        markers: charts.rangeXV.markers.map((m) => m.label), bars: charts.rangeXV.bars.length, bars1m: charts["1m"].bars.length, bars5m: charts["5m"].bars.length,
        rangeOpen: st?.[3]?.[0] ?? null, rangeClose: st?.[3]?.[4] ?? null, reproduced: w.reproduced })}>
      <div className="flex flex-wrap items-center gap-1.5 text-[11px]">
        <button className={btn} onClick={() => seekEvent(w.startEvent ?? w.fromEvent)} data-testid="setup-jump-start">⏮ Start</button>
        {showOutcome && stepJumps.map((s) => <button key={`${s.event}${s.kind}`} className={btn} disabled={s.event > cursor} title={s.event > cursor ? "noch nicht erreicht" : undefined}
          onClick={() => seekEvent(s.event)}>→ {s.event <= cursor ? s.kind : "…"}</button>)}
        <span className="ml-auto flex items-center gap-1.5">
          {views.map(([v, label]) => <button key={v} className={layout === v ? btnOn : btn} onClick={() => setLayout(v)} data-testid={`setup-view-${v}`}>{label}</button>)}
          <span className={w.reproduced ? "text-[var(--key)]" : "text-[var(--red)]"} data-testid="setup-reproduced" title={w.reproduced ? "Wiederholung = gespeicherter Lauf" : w.firstDifference ?? ""}>{w.reproduced ? "✓ reproduziert" : `✗ ${w.firstDifference}`}</span>
        </span>
      </div>

      {rv && pc && <DecisionBar d={d} bot={{ direction: pc.direction, baseSignal: pc.baseSignal, fullSignal: pc.fullSignal, fullEvaluable: pc.fullEvaluable, triggerLine: pc.triggerLine,
        lastCounterHigh: pc.lastCounterHigh, stop: pc.stop, extreme: pc.extreme, sentence: pc.sentence, status: pc.status } satisfies BotCase} tick={tick} testid="pp-decision" />}
      {layout === "alle" ? (
        <>
          <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_minmax(0,440px)]">
            <div className="space-y-2">{chartBox("rangeXV", 500)}{bar}</div>
            <div className="space-y-2">{chartBox("1m", 300)}{chartBox("5m", 250)}</div>
          </div>
          <div className="grid gap-2 xl:grid-cols-[260px_minmax(0,1fr)_minmax(0,1fr)]">
            {fpBox}
            <div className="space-y-2">{sentence}{f?.hvn && cursor >= f.hvn.event && f.hvn.rowSize != null && <HvnCompare h={f.hvn} />}</div>
            <div className="space-y-2">{trail}<OpenBars st={st} label={viewLabel} /></div>
          </div>
        </>
      ) : (
        <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_380px]">
          <div className="space-y-2">{chartBox(layout, 520)}{bar}</div>
          <div className="space-y-2">
            {sentence}
            {f?.hvn && cursor >= f.hvn.event && f.hvn.rowSize != null && <HvnCompare h={f.hvn} />}
            {layout === "1m" && fpBox}
            {trail}
            <OpenBars st={st} label={viewLabel} />
          </div>
        </div>
      )}
    </div>
  );
}

const delta = (b: number[] | undefined) => (b && b.length ? b[6] - b[7] : null);

function candidateSentence(c: SetupCandidate, steps: SetupStep[], cursor: number, st: any[] | null): string {
  const L = c.direction === "Long", over = L ? "über" : "unter";
  const last = steps[steps.length - 1];
  if (!last) return cursor < c.levelKnownAtEvent
    ? `${c.direction}: Die 5m-Kerze ${hm(c.levelBarStart)} läuft noch – ihr Level ist noch nicht bekannt.`
    : `${c.direction}: Level ${n(c.level)} (5m-Kerze ${hm(c.levelBarStart)}) gültig. Noch kein Trade ${L ? "unter" : "über"} ${n(c.level)}.`;
  switch (last.kind) {
    case "Ausbruch":
      return `${c.direction} wartet: Trade ${n(c.breakRawPrice)} hat ${n(c.level)} durchbrochen. Die 1m-Kerze ${hm(c.confirmBar1Start)} läuft noch (bisher Schluss ${n(st?.[2]?.[4])}). Es fehlt ihr Schluss strikt ${over} ${n(c.level)}.`;
    case "1m-Bestätigung": case "4RxV-Kerze falsches Delta": case "4RxV nicht synchron":
      return `${c.direction} wartet: 1m schloss wieder ${over} ${n(c.level)} (Schluss ${n(c.confirm1mClose)}). Die laufende 4RxV-Kerze hat Δ ${n(delta(st?.[3]))}. Es fehlt eine danach begonnene, abgeschlossene 4RxV-Kerze mit ${L ? "positivem" : "negativem"} Delta.`
        + (last.kind !== "1m-Bestätigung" ? ` Zuletzt: ${last.text}` : "");
    case "4RxV-Triggerkerze":
      return `${c.direction} wartet: 1m schloss wieder ${over} ${n(c.level)}. Die 4RxV-Kerze #${c.triggerBarIndex} hat Δ ${n(c.triggerBarDelta)}. Es fehlt ein Trade ${over} ${n(c.triggerLevel)}.`;
    default:
      return last.text;
  }
}

function levelSentence(levels: SetupLevel[], notes: SetupStep[], st: any[] | null): string {
  const l = levels[levels.length - 1];
  const lastBilanz = [...notes].reverse().find((x) => x.kind === "Level-Bilanz");
  if (!l) return notes.find((x) => x.kind === "5m-Vorgeschichte fehlt")?.text ?? "Noch kein gültiges 5m-Level.";
  const cur = st?.[1] as number[] | undefined;
  const now = `Kein Kandidat: Level der 5m-Kerze ${hm(l.start)} gilt seit ${hms(l.knownAt)} – Long bräuchte einen Trade unter ${n(l.low)}, Short über ${n(l.high)}.`
    + (cur && cur.length ? ` Die laufende 5m-Kerze reicht bisher von ${n(cur[3])} bis ${n(cur[2])} (5m-Chart).` : "");
  return lastBilanz && lastBilanz.event >= l.knownAtEvent ? `${lastBilanz.text} ${now}` : now;
}

/** HVN-Vergleich offenlegen: Rohpreis, gruppierte 1m-Zeile, gespeicherte Zonengrenzen (Zeilen) und ihr Rohpreisbereich, Regel und Grenz-Ticks. */
function HvnCompare({ h }: { h: NonNullable<NonNullable<SetupCandidate["filter"]>["hvn"]> }) {
  const z = h.zone ?? null;
  const zl = z?.low ?? (h.zoneRawLow ?? null), zh = z?.high ?? (h.zoneRawHigh != null && h.rowSize != null && h.instrumentTick != null ? h.zoneRawHigh - h.rowSize + h.instrumentTick : null);
  const rows: [string, string][] = [
    ["Rohpreis des Ausbruchstrades", n(h.rawPrice)],
    [`1m-Zeile (Raster ${n(h.rowSize)} = TickSize des Scale-4-Charts)`, `${n(h.priceLevel)} · umfasst roh ${n(h.rowRawLow)}–${n(h.rowRawHigh)}`],
    [z ? "HVN-Zone (gespeichert, Zeilen)" : "nächste aktive Zone (Zeilen)", zl != null && zh != null ? `${n(zl)}–${n(zh)} · roh ${n(h.zoneRawLow)}–${n(h.zoneRawHigh)}` : "–"],
    ["Vergleichsregel", h.rule ?? "–"],
    ["letzter eingeschlossener Roh-Tick oben", h.lastIncludedRawTop != null ? `${n(h.lastIncludedRawTop)} → in der Zone` : "–"],
    ["erster Roh-Tick darüber / darunter", h.firstRawAbove != null ? `${n(h.firstRawAbove)} (Zeile ${n(h.firstRawAbove)}) / ${n(h.firstRawBelow)} → außerhalb` : "–"],
    ["Profilverlauf des Originals", h.coverage ? `${h.historyCovered ? "abgedeckt" : "nicht abgedeckt"} – ${h.coverage}` : "bei „erfüllt“ nicht nötig"],
    ["Ergebnis", h.result],
  ];
  return (
    <section className="rounded-lg border border-[#5b8def] bg-[var(--panel)] p-2 text-[11px]" data-testid="setup-hvn-compare">
      <b className="text-[var(--fg)]">HVN-Vergleich · Nachbau, Zonengrenzen gegen ATAS ungeprüft</b>
      <table className="mt-1 w-full"><tbody>{rows.map(([k, v]) => <tr key={k} className="align-top"><td className="pr-2 text-[var(--fg-faint)]">{k}</td><td className="font-mono text-[var(--fg)]">{v}</td></tr>)}</tbody></table>
    </section>
  );
}

function OpenBars({ st, label }: { st: any[] | null; label: (v: ViewKey) => string }) {
  const row = (label: string, b: number[] | undefined) => !b || !b.length ? <div><span className="text-[var(--fg-faint)]">{label}</span> –</div>
    : <div className="font-mono"><span className="text-[var(--fg-faint)]">{label} #{b[0]} </span>O {n(b[1])} H {n(b[2])} L {n(b[3])} C {n(b[4])} · Vol {b[5]} · Δ {n(b[6] - b[7])}</div>;
  return (
    <section className="space-y-0.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[11px]" data-testid="setup-three-views">
      <b className="text-[var(--fg)]">So sah der Bot die drei Charts{st ? ` bei Trade ${st[0]}` : ""} (offene Kerzen = bisherige Werte)</b>
      {row(label("5m"), st?.[1])}{row(label("1m"), st?.[2])}{row(label("rangeXV"), st?.[3])}
    </section>
  );
}
