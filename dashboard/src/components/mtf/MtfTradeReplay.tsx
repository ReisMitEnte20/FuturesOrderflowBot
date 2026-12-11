// „Trade nachspielen“: lädt die ursprüngliche Ereignisfolge, die damaligen Einstellungen und genau diesen Trade (Server
// wiederholt den Lauf ab Sessionbeginn – Indikatoren haben am Fensterbeginn ihren damaligen Zustand). Standard: Pause 60 s
// vor dem Signal. Die Geschwindigkeit ändert nur die Darstellung; jede Anzeige stammt aus dem aufgezeichneten Zustand bei
// der Cursor-Position – beim Zurückspulen verschwinden spätere Marker, Ergebnisse und Informationen wieder.
import { useEffect, useMemo, useState } from "react";
import { TickReplayChart, type ReplayMarker, type ReplaySlot } from "@/components/research/TickReplayChart";
import { ReplayBar, TICK_SPEEDS } from "@/components/chartreplay/ReplayBar";
import { useReplayPlayer, gapJump, tickTrack } from "@/components/chartreplay/useReplayPlayer";
import { indexOfEvent, marketTime } from "@/lib/replayClock";
import { RangeUnavailable } from "@/components/chartreplay/replayParts";
import { mtfApi, visibleBars, stateAt, knownAt, type MtfReplayWindow, type MtfRunResult, type ViewKey, type DecisionTrace } from "@/lib/mtfApi";

const btn = "h-[28px] rounded-md border border-[var(--line-2)] px-2.5 text-xs text-[var(--fg)] disabled:opacity-40";
const btnOn = "h-[28px] rounded-md bg-[var(--key)] px-2.5 text-xs font-semibold text-black disabled:opacity-40";
const n = (v: number | null | undefined, d = 2) => (v == null ? "–" : Number(v).toLocaleString("de-DE", { maximumFractionDigits: d }));

export function MtfTradeReplay({ run, trade, onClose, onTrade }: { run: MtfRunResult; trade: number; onClose: () => void; onTrade: (t: number) => void }) {
  const [preroll, setPreroll] = useState(60);
  const [w, setW] = useState<MtfReplayWindow | null>(null);
  const [err, setErr] = useState<string | null>(null);
  // 4RxV (RangeXvBarBuilder, gegen native ATAS-Bars geprüft) braucht echte Einzeltrades: aus 1m-Kerzen generierte Ticks haben
  // keine echte Reihenfolge innerhalb der Minute – dort bleibt 4RxV aus, mit Grund (kein stiller grauer Knopf).
  const segs = run.dataCheck?.segments ?? [];
  const realTicks = segs.length > 0 && segs.every((s) => s.origin === "Echte Einzeltrades belegt");
  const rangeAllowed = run.request?.dataset === "synthetic" || realTicks;
  const rangeReason = rangeAllowed ? null : segs.some((s) => s.origin === "Generierte Replay-Ticks")
    ? "Dieser Lauf beruht auf aus 1m-Kerzen generierten Ticks – die Reihenfolge innerhalb der Minute ist erfunden, ein 4RxV-Verlauf wäre nicht echt."
    : "Die Herkunft der Ticks dieses Laufs ist nicht als echte Einzeltrades belegt.";
  const [view, setView] = useState<ViewKey>(rangeAllowed ? "rangeXV" : "1m");
  const t = run.trades[trade];

  useEffect(() => {
    const ac = new AbortController();
    setW(null); setErr(null);
    mtfApi.replay(run.runId, trade, preroll, 30, ac.signal).then(setW).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [run.runId, trade, preroll]);

  // Eine Einheit = ein Trade (Rohereignis); Uhr und Cursor aus EINEM aufsummierenden Player (lib/replayClock).
  const ids = useMemo(() => (w?.events ?? []).map((e) => e[0]), [w]);
  const times = useMemo(() => (w ? w.events.map((e) => Date.parse(e[1])) : null), [w]);
  const player = useReplayPlayer(times, 0);
  const idxOf = useMemo(() => new Map(ids.map((e, i) => [e, i])), [ids]);
  const seekEvent = (e: number) => player.seek(indexOfEvent(ids, e));

  if (err) return <div className="p-4 text-xs text-[var(--red)]" data-testid="mtf-replay-error">Trade nachspielen nicht möglich: {err} <button className={btn} onClick={onClose}>zurück</button></div>;
  if (!w) return (
    <div className="space-y-2 p-4">
      <div className="flex h-[440px] items-center justify-center rounded-lg border border-[var(--line)] bg-[var(--panel)] text-[13px] text-[var(--cyan)]" data-testid="mtf-replay-loading" role="status">
        <span className="animate-pulse">Lauf wird bis zu diesem Trade wiederholt …</span>
      </div>
      <ReplayBar unit="Trade" playing={false} atEnd={false} onPlay={() => {}} onPause={() => {}} onStep={() => {}} speeds={TICK_SPEEDS} speed={1} onSpeed={() => {}}
        pos={0} max={0} onSeek={() => {}} time="–" loading="Daten werden geladen – die Steuerung ist danach sofort bereit." />
    </div>
  );
  const cursor = w.events[player.idx]?.[0] ?? w.fromEvent;
  const ev = w.events[idxOf.get(cursor) ?? 0];
  const st = stateAt(w, cursor);
  const bars = visibleBars(w, view, cursor);
  const slots: ReplaySlot[] = bars.map((b) => ({
    label: `${view === "rangeXV" ? "R" : ""}${b.index}`, range: `${view} #${b.index} · ${b.status}`, status: b.status === "offen" ? "laufend" : "abgeschlossen",
    candle: { bucket: b.index, firstIdx: 0, lastIdx: 0, open: b.open, high: b.high, low: b.low, close: b.close, volume: b.volume, buyVolume: b.buy, sellVolume: b.sell, trades: 0 },
  }));
  const slotOfEvent = (e: number) => {
    const cl = (w.closedBars[view] ?? []).find((b) => b[9] <= e && e < b[10]);
    const idx = cl ? cl[0] : bars[bars.length - 1]?.index;
    return bars.findIndex((b) => b.index === idx);
  };
  const tracesKnown = knownAt(w.traces, cursor);
  const fills = knownAt(w.transitions, cursor);
  const markers: ReplayMarker[] = [];
  const sig = w.traces.find((x) => x.eventIndex === t.signalEvent);
  if (sig && cursor >= sig.eventIndex) markers.push({ kind: "signal", slot: slotOfEvent(sig.eventIndex), price: sig.price, side: t.side, label: `Signal #${sig.eventIndex}` });
  if (t.entryFillEvent != null && cursor >= t.entryFillEvent) markers.push({ kind: "entry", slot: slotOfEvent(t.entryFillEvent), price: t.entryPrice, side: t.side, label: `Einstieg ${t.entryPrice}` });
  if (t.exitFillEvent != null && cursor >= t.exitFillEvent) markers.push({ kind: "exit", slot: slotOfEvent(t.exitFillEvent), price: t.exitPrice, side: t.side, label: `Ausstieg ${t.exitPrice}` });
  const phase = t.signalEvent != null && cursor < t.signalEvent ? "vor dem Signal" : t.entryFillEvent != null && cursor < t.entryFillEvent ? "Signal gegeben, Order offen (Fill frühestens beim nächsten Ereignis)" : t.exitFillEvent != null && cursor < t.exitFillEvent ? "Position offen – Ergebnis noch unbekannt" : "Trade abgeschlossen";
  const jumps: [string, number | null][] = [["Vorlauf", w.fromEvent], ["Signal", t.signalEvent], ["Einstieg", t.entryFillEvent], ["Ausstieg", t.exitFillEvent]];

  return (
    <div className="mtf-fade space-y-2 p-4" data-testid="mtf-replay" data-cursor={cursor} data-clock={player.clock} data-view={view}
      data-state={JSON.stringify({ cursor, phase, markers: markers.map((m) => m.kind), bars: bars.length, open: bars[bars.length - 1]?.status, decisions: tracesKnown.length, fills: fills.length, reproduced: w.reproduced })}>
      <section className="rounded-lg border border-[var(--cyan)] bg-[var(--panel)] p-3 space-y-2">
        <div className="flex flex-wrap items-center gap-2 text-[11px]">
          <button className={btn} onClick={onClose}>← Ergebnis</button>
          <b className="text-[13px] text-[var(--fg)]">Trade #{t.index + 1} · {t.side} · {run.dataCheck?.label}</b>
          <span className="rounded border px-1.5 font-semibold" style={{ borderColor: "var(--gold)", color: "var(--gold)" }}>{run.runKind}</span>
          <span className={w.reproduced ? "text-[var(--key)]" : "text-[var(--red)]"} data-testid="mtf-reproduced">{w.reproduced ? "✓ Wiederholung identisch mit dem gespeicherten Lauf" : `✗ Abweichung: ${w.firstDifference}`}</span>
          <span className="ml-auto flex items-center gap-1">Vorlauf <input type="number" className="h-[26px] w-16 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-1" value={preroll} min={5} max={1800} onChange={(e) => setPreroll(Math.max(5, +e.target.value))} /> s
            <button className={btn} disabled={trade <= 0} onClick={() => onTrade(trade - 1)}>‹ Trade</button><button className={btn} disabled={trade >= run.trades.length - 1} onClick={() => onTrade(trade + 1)}>Trade ›</button></span>
        </div>
        <div className="flex flex-wrap items-center gap-1.5">
          {jumps.map(([l, e]) => <button key={l} className={btn} disabled={e == null} onClick={() => { if (e != null) seekEvent(e); }} data-testid={`mtf-jump-${l}`}>→ {l}</button>)}
          <span className="mx-1 h-4 w-px bg-[var(--line-2)]" />
          {(["rangeXV", "1m", "5m"] as ViewKey[]).map((v) => <button key={v} className={view === v ? btnOn : btn} onClick={() => setView(v)} data-testid={`mtf-view-${v}`}
            disabled={v === "rangeXV" && !rangeAllowed} title={v === "rangeXV" ? (rangeReason ?? "4RxV (RangeXvBarBuilder, gegen ATAS geprüft)") : undefined}>
            {v === "rangeXV" ? `4RxV${run.readiness?.[0]?.rangeScale ? ` · Scale ${run.readiness[0].rangeScale}` : ""}` : `${v}${run.contextScales?.[v] ? ` · Scale ${run.contextScales[v]}` : ""}`}</button>)}
          {rangeReason && <RangeUnavailable reason={rangeReason} testid="mtf-range-reason" />}
        </div>
        <div className="flex flex-wrap gap-3 text-[11px]">
          <span className="text-[var(--gold)]" data-testid="mtf-phase">{phase}</span>
          {view === "rangeXV" && <span className="text-[var(--fg-faint)]">{run.rangeSemantics}</span>}
        </div>
      </section>

      <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_360px]">
        <div className="space-y-2">
          <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2">
            <TickReplayChart slots={slots} currentSlot={bars.length && bars[bars.length - 1].status === "offen" ? bars.length - 1 : null} lastPrice={ev?.[2] ?? null} follow markers={markers} height={500} />
          </div>
          <ReplayBar unit="Trade" playing={player.playing} atEnd={player.atEnd} onPlay={player.play} onPause={player.pause} onStep={player.step}
            speeds={TICK_SPEEDS} speed={player.speed} onSpeed={player.setSpeed} pos={player.idx} max={w.events.length - 1} onSeek={player.seek}
            time={marketTime(player.clock)} posLabel={`Trade ${player.idx + 1}/${w.events.length} · #${cursor} · ${ev?.[2]} · Vol ${ev?.[3]} · ${ev?.[4] > 0 ? "Buy" : ev?.[4] < 0 ? "Sell" : "?"}`}
            track={tickTrack(run)}
            eventMode={{ on: player.eventMode, set: player.setEventMode }} gap={gapJump(times, player, "Trade")} probe={{ clock: player.clock, idx: player.idx }} />
        </div>
        <ThreeViews st={st} />
      </div>
      <DecisionPanel traces={tracesKnown} signalEvent={t.signalEvent} cursor={cursor} trade={t} />
    </div>
  );
}

function BarLine({ label, b }: { label: string; b: number[] | undefined }) {
  if (!b || !b.length) return <div><span className="text-[var(--fg-faint)]">{label}</span> –</div>;
  return <div className="font-mono"><span className="text-[var(--fg-faint)]">{label} #{b[0]} </span>O {b[1]} H {b[2]} L {b[3]} C {b[4]} · Vol {b[5]} · Δ {b[6] - b[7]}</div>;
}

function ThreeViews({ st }: { st: any[] | null }) {
  if (!st) return <div className="rounded-lg border border-[var(--line)] p-2 text-[11px]">kein Zustand</div>;
  return (
    <div className="space-y-1 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[11px]" data-testid="mtf-three-views">
      <b className="text-[var(--fg)]">Was der Bot bei Ereignis {st[0]} sah (offene Bars = bisherige Werte)</b>
      <BarLine label="5m offen" b={st[1]} /><BarLine label="1m offen" b={st[2]} /><BarLine label="Range-Modell offen" b={st[3]} />
      <div className="mt-1 grid grid-cols-2 gap-x-2 font-mono text-[var(--fg-dim)]">
        <span>VWAP {n(st[4])}</span><span>CVD {n(st[5], 0)}</span>
        <span>Vol-POC {n(st[6])}</span><span>VAH/VAL {n(st[7])} / {n(st[8])}</span>
        <span>TPO-POC {n(st[9])}</span><span>TPO VAH/VAL {n(st[10])} / {n(st[11])}</span>
        <span>Swing-Hoch {n(st[12])}{st[13] != null ? ` (bestätigt #${st[13]})` : ""}</span><span>Swing-Tief {n(st[14])}{st[15] != null ? ` (bestätigt #${st[15]})` : ""}</span>
      </div>
      <div className="text-[var(--fg-dim)]">Absorption: {st[16] ?? "keine Beobachtung"}</div>
      <div className="text-[10px] text-[var(--fg-faint)]">VWAP/CVD/Profile: von uns ab Sessionbeginn berechnet (keine ausgelesene ATAS-Linie). Sichtbar ≠ benutzt: welche Werte eine Regel auswertete, steht in der Entscheidung.</div>
    </div>
  );
}

function DecisionPanel({ traces, signalEvent, cursor, trade }: { traces: DecisionTrace[]; signalEvent: number | null; cursor: number; trade: MtfRunResult["trades"][number] }) {
  const last = traces[traces.length - 1];
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[11px]" data-testid="mtf-decisions">
      <b className="text-[12px] text-[var(--fg)]">Entscheidungen bis Ereignis {cursor} (gespeichert beim Entscheiden)</b>
      {signalEvent != null && cursor < signalEvent && <div className="text-[var(--fg-dim)]">Signal dieses Trades noch nicht erreicht – seine Gründe, Fills und das Ergebnis sind hier noch nicht bekannt.</div>}
      {!last ? <div className="text-[var(--fg-dim)]">Im Fenster noch keine Auswertung.</div> : (
        <div className="mt-1 space-y-1">
          <div className="text-[var(--fg)]">{last.kind} bei Ereignis {last.eventIndex} ({last.marketTime.slice(11, 23)} UTC): {last.summary}</div>
          <table className="w-full"><thead className="text-left text-[var(--fg-faint)]"><tr>{["Rolle", "Regel", "Sicht/Status", "Ist", "Soll", "Ergebnis"].map((h) => <th key={h} className="pr-2 font-normal">{h}</th>)}</tr></thead>
            <tbody>{last.checks.map((c) => <tr key={c.rule}><td className="pr-2">{c.role}</td><td className="pr-2">{c.rule}</td><td className="pr-2">{c.view} · {c.barStatus}</td><td className="pr-2 font-mono">{c.actual}</td><td className="pr-2">{c.expected}</td>
              <td className={c.result === "erfüllt" ? "text-[var(--key)]" : "text-[var(--red)]"}>{c.result}</td></tr>)}</tbody></table>
          <div className="text-[var(--fg-faint)]">Von der Regel benutzt: {last.contextUsed.join(" · ")}</div>
        </div>
      )}
      {trade.exitFillEvent != null && cursor >= trade.exitFillEvent && <div className="mt-1 text-[var(--fg-dim)]" data-testid="mtf-result-known">Ergebnis jetzt bekannt: Netto {n(trade.netPnL)} USD (Gebühren {n(trade.fees)}).</div>}
    </section>
  );
}
