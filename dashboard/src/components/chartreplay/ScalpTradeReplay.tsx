// Replay eines Scalper-Trades (docs/SCALPER_RULES.md): eine Uhr über geschlossene 1m-Kerzen. Gezeigt wird nur, was zur Marktzeit bekannt war:
// Delta/CVD/VWAP/ATR/Volumen-Mittel/HA-Schwelle je Kerze (Original-Footprint), HA-Marker, HVN-Zonen ab Erscheinen, LVN des Vortags-NY,
// Signal-Level, Einstieg, Stop (inkl. Stopänderungen ab Gültigkeit), Ziel und Ausstieg. Keine Tickreihenfolge in der Minute. Nur lesen, keine Orders.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import type { NyPocTrade } from "@/lib/nypocApi";
import { scalpApi, stopPath, type ScalpBar, type ScalpBars, type ScalpPlanId, type ScalpTradeView } from "@/lib/scalpApi";
import { TickReplayChart, type ReplayMarker, type ReplayOverlay, type ReplaySlot, type ReplayZone } from "@/components/research/TickReplayChart";
import { FootprintLadder, tzFormats } from "./replayParts";
import { ReplayBar } from "./ReplayBar";
import { useReplayPlayer } from "./useReplayPlayer";
import { useReplayPrefs } from "@/lib/replayPrefs";
import { liveCandle, inferGrid, clockText } from "@/lib/candleAnim";
import { exitShort } from "@/components/results/ScalpReport";

const MIN = 60_000;
const VWAP = "#b28be0", STOP = "#f0566a", TARGET = "#3cf0a0", LEVEL = "#22b8f0", HVN = "#f0c35a", LVN = "#c08cff", HA = "#ff8a5c";

interface Step { key: string; kind: string; at: number; text: string; result: string | null; value?: number | null; threshold?: number | null; bad?: boolean }

export function ScalpTradeReplay({ runId, variant, plan, rid, onBack, onTrade }: {
  runId: string; variant: string; plan: ScalpPlanId; rid: number; onBack: () => void; onTrade: (rid: number) => void;
}) {
  const [tv, setTv] = useState<ScalpTradeView | null>(null);
  const [bars, setBars] = useState<ScalpBars | null>(null);
  const [list, setList] = useState<NyPocTrade[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const [pick, setPick] = useState<number | null>(null);
  const [stepSel, setStepSel] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setErr(null); setTv(null); setBars(null);
    scalpApi.trade(runId, variant, plan, rid, ac.signal).then((t) => { setTv(t); return scalpApi.bars(t.trade.session, t.trade.day, ac.signal).then(setBars); })
      .catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    scalpApi.trades(runId, variant, plan, ac.signal).then((r) => setList([...r].sort((a, b) => a.entryUtc.localeCompare(b.entryUtc)))).catch(() => setList([]));
    return () => ac.abort();
  }, [runId, variant, plan, rid]);

  const tr = tv?.trade ?? null;
  const sg = tv?.signal ?? null;
  const tz = tr?.session === "London" ? "Europe/London" : "America/New_York";
  const tzName = tz === "Europe/London" ? "London" : "New York";
  const f = tzFormats(tz);
  const hm = (ms: number) => f.hm.format(ms);
  const full = (ms: number) => f.full.format(ms);
  const times = useMemo(() => (bars ? bars.bars.map((b) => Date.parse(b.t) + MIN) : null), [bars]);
  const startIdx = useMemo(() => {
    if (!bars || !tr) return 0;
    const end = Date.parse(tr.exitUtc) + 3 * MIN;
    const i = bars.bars.findIndex((b) => Date.parse(b.t) + MIN >= end);
    return i < 0 ? bars.bars.length - 1 : i;
  }, [bars, tr]);
  const pl = useReplayPlayer(times, startIdx);
  // Offene Minute: nur Darstellung (lib/candleAnim) – Strategie, Marker, Kennzahlen bleiben an der letzten GESCHLOSSENEN Kerze.
  const { anim } = useReplayPrefs();
  const grid = useMemo(() => inferGrid(bars?.bars ?? []), [bars]);
  const live = useMemo(() => liveCandle(bars?.bars ?? [], pl.idx, pl.clock, anim, grid), [bars, pl.idx, pl.clock, anim, grid]);
  const clock = times ? times[pl.idx] : 0;
  const slots1 = useMemo<ReplaySlot[]>(() => (bars?.bars ?? []).map((b, i) => ({
    label: hm(Date.parse(b.t)), range: `${hm(Date.parse(b.t))}–${hm(Date.parse(b.t) + MIN)}`,
    candle: i <= pl.idx ? toCandle(b, i) : live?.i === i ? { ...toCandle(b, i), ...live.ohlc, volume: 0, buyVolume: 0, sellVolume: 0, trades: 0 } : null,
    status: i <= pl.idx ? "abgeschlossen" : live?.i === i ? "simuliert" : null,
  })), [bars, pl.idx, live]); // eslint-disable-line react-hooks/exhaustive-deps
  const delta1 = useMemo(() => ({
    delta: (bars?.bars ?? []).map((b, i) => (i <= pl.idx ? b.delta : null)),
    cvd: (bars?.bars ?? []).map((b, i) => (i <= pl.idx ? b.cvd : null)),
  }), [bars, pl.idx]);

  if (err) return <Shell onBack={onBack}><p className="text-[13px] text-[var(--red)]">{err}</p></Shell>;
  if (!tv || !tr || !bars || !times) return <Shell onBack={onBack}><div className="h-[560px] animate-pulse rounded-lg bg-[var(--panel)]" /></Shell>;

  const long = tr.side === "Long";
  const known = (ms: number) => ms <= clock;
  const slotOf = (iso: string) => Math.max(0, bars.bars.findIndex((b) => Date.parse(b.t) <= Date.parse(iso) && Date.parse(iso) < Date.parse(b.t) + MIN));
  const entryMs = Date.parse(tr.entryUtc), exitMs = Date.parse(tr.exitUtc);
  const decidedMs = sg ? Date.parse(sg.decidedAt) : entryMs;
  const sigIdx = sg ? slotOf(sg.signalBarOpen) : Math.max(0, slotOf(tr.entryUtc) - 1);
  const decided = known(decidedMs), entered = known(entryMs), exited = known(exitMs);
  const barStarts = bars.bars.map((b) => Date.parse(b.t));

  const stops = stopPath(barStarts, entryMs, exitMs - 1, tr.initialStop, tv.stopChanges, pl.idx);
  const overlays: ReplayOverlay[] = [
    { name: "VWAP", color: VWAP, data: bars.bars.map((b, i) => (i <= pl.idx ? b.vwap : null)), width: 1.2, dashed: true },
    ...(entered ? [{ name: "Stop", color: STOP, data: stops, width: 1.6, step: true }] : []),
  ];
  const levels = [
    ...(entered && tr.target != null ? [{ price: tr.target, label: `Ziel ${num(tv.rMultiple, 1)} R ${num(tr.target, 2)}`, color: TARGET, dashed: true }] : []),
  ];
  const zones: ReplayZone[] = [
    ...bars.lvn.map((z) => ({ fromSlot: 0, low: z.low, high: z.high + 0.25, color: LVN, label: "LVN" })),
    ...bars.hvn.filter((z) => z.activeFrom <= pl.idx).map((z) => ({ fromSlot: z.activeFrom, toSlot: Math.min(z.activeTo, pl.idx), low: z.low, high: z.high + 0.25, color: HVN })),
    ...(sg && decided ? sg.levels.filter((l) => l.kind !== "hvn" && l.kind !== "lvn" && Date.parse(l.knownAt) <= clock)
      .map((l) => ({ fromSlot: Math.max(0, slotOf(l.knownAt) - (l.kind === "range" ? 5 : 1)), toSlot: sigIdx, low: l.low, high: Math.max(l.high, l.low + 0.25), color: LEVEL })) : []),
  ];
  const haKnown = bars.ha.filter((m) => m.bar <= pl.idx);
  const markers: ReplayMarker[] = [
    ...haKnown.slice(-12).map((m) => ({ kind: "step" as const, color: HA, slot: m.bar, price: m.price, side: m.side === "Sell" ? "Long" : "Short", label: `HA ${m.side === "Sell" ? "Bid" : "Ask"} ${num(m.volume, 0)}`, focus: m.bar === sigIdx ? true : false })),
    ...(decided ? [{ kind: "signal" as const, slot: sigIdx, price: bars.bars[sigIdx].close, side: tr.side, label: `Signal ${shortV(tv.originLabel)}`, focus: true }] : []),
    ...(entered ? [{ kind: "entry" as const, slot: slotOf(tr.entryUtc), price: tr.entry, side: tr.side, label: `Fill ${num(tr.entry, 2)}`, focus: true }] : []),
    ...(exited ? [{ kind: "exit" as const, slot: slotOf(tr.exitUtc), price: tr.exit, side: tr.side, label: `${exitShort(tr.exitReason)} ${num(tr.exit, 2)}`, focus: true }] : []),
  ];
  const fpIdx = pick != null && pick <= pl.idx ? pick : pl.idx;
  const fpBar = bars.bars[fpIdx];
  const fpLevels = fpBar?.rows ? [...fpBar.rows].map(([p, bid, ask]) => ({ price: p, bid, ask, trades: 0 })).sort((a, b) => b.price - a.price) : [];

  const facts = sg?.facts ?? [];
  const trig: Step[] = [
    ...facts.filter((x) => x.kind === "Auslöser").map((x, i) => ({ key: `t${i}`, kind: x.name, at: decidedMs, text: x.text, result: x.result, value: x.value, threshold: x.threshold })),
    { key: "entry", kind: "Einstieg", at: entryMs, result: null, value: tr.entry,
      text: `Fill ${num(tr.entry, 2)} = Open der nächsten 1m-Kerze ${long ? "+" : "−"} ${num(tv.slippage, 0)} Tick. Stop ${num(tr.initialStop, 2)} (Signalkerze ${long ? "Tief − 1 Tick" : "Hoch + 1 Tick"}), R = ${num(tr.rPoints, 2)} Pkt${tr.target != null ? `, Ziel ${num(tr.target, 2)} (${num(tv.rMultiple, 1)} R)` : ", kein festes Ziel"}. Plan: ${tv.planLabel}.` },
    ...tv.stopChanges.map((c, i) => ({ key: `s${i}`, kind: "Stop", at: Date.parse(c.at), result: `${num(c.from, 2)} → ${num(c.to, 2)}`, value: c.to, text: c.text })),
    { key: "exit", kind: "Ausstieg", at: exitMs, result: `${exitShort(tr.exitReason)} ${money(tr.net)}`, bad: tr.net < 0, value: tr.exit,
      text: `${exitLong(tr.exitReason)}${tr.ambiguous ? " (Kerze berührte Stop und Ziel – Stop gewertet)" : ""} bei ${num(tr.exit, 2)} · Netto ${money(tr.net)} (Gebühren ${money(tr.fees)}) · MAE ${num(tr.maePoints, 2)} / MFE ${num(tr.mfePoints, 2)} Pkt.` },
  ];
  const ctx: Step[] = facts.filter((x) => x.kind === "Kontext").map((x, i) => ({ key: `c${i}`, kind: x.name, at: decidedMs, text: x.text, result: x.result, value: x.value, threshold: x.threshold }));
  const all = [...trig, ...ctx];
  const sel = all.find((s) => s.key === stepSel && s.at <= clock) ?? null;
  const seekTo = (at: number) => { const i = times.findIndex((t) => t >= at); pl.seek(i < 0 ? times.length - 1 : i); };
  const pos = list.findIndex((t) => t.reactionId === rid);
  const prev = pos > 0 ? list[pos - 1] : null, next = pos >= 0 && pos < list.length - 1 ? list[pos + 1] : null;
  const cur = bars.bars[pl.idx];

  return (
    <Shell onBack={onBack}>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[13px]" data-testid="scalp-replay-head">
        <b className={long ? "text-[var(--key)]" : "text-[var(--red)]"}>{tr.side}</b>
        <b className="text-[var(--fg)]">{tv.originLabel ?? tr.setup} · {tr.session === "NewYork" ? "New York" : "London"} {tr.day.split("-").reverse().join(".")}</b>
        {tv.variant === "combo" && <span className="text-[var(--fg-dim)]">im Kombi-Scalper</span>}
        <span className="text-[var(--fg-dim)]">{tv.planLabel}</span>
        <span className="mono">{exitShort(tr.exitReason)} · <span className={tr.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(tr.net)}</span> · {num(((tr.exit - tr.entry) * (long ? 1 : -1)) / (tr.rPoints || 1), 2)} R</span>
        {!tv.consistent && <span className="text-[var(--gold)]" title="Neuberechnung des Einzeltrades weicht vom gespeicherten Trade ab">Neuberechnung weicht ab</span>}
        <span className="ml-auto flex items-center gap-1.5">
          <button onClick={() => seekTo(decidedMs - 15 * MIN)} className="h-7 rounded-md border border-[var(--cyan)] px-2.5 text-[12px] text-[var(--cyan)]" data-testid="scalp-from-signal">▶ 15 min vor Signal</button>
          <button disabled={!prev} onClick={() => prev && onTrade(prev.reactionId)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px] text-[var(--fg)] disabled:opacity-40" aria-label="vorheriger Trade">◀</button>
          <span className="mono text-[11px] text-[var(--fg-dim)]">{pos >= 0 ? `${pos + 1}/${list.length}` : ""}</span>
          <button disabled={!next} onClick={() => next && onTrade(next.reactionId)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px] text-[var(--fg)] disabled:opacity-40" aria-label="nächster Trade">▶</button>
        </span>
      </div>

      <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_340px]">
        <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="scalp-1m">
          <div className="mb-1 flex flex-wrap items-baseline gap-x-3 text-[12px]"><b className="text-[var(--fg)]">1m</b>
            <span style={{ color: VWAP }}>┄ VWAP</span><span style={{ color: STOP }}>— Stop</span><span style={{ color: TARGET }}>┄ Ziel</span>
            <span style={{ color: LEVEL }}>■ Signal-Level</span><span style={{ color: HVN }}>■ HVN (Nachbau)</span><span style={{ color: LVN }}>■ LVN Vortag-NY</span><span style={{ color: HA }}>● Heavy Absorption</span></div>
          <TickReplayChart slots={slots1} currentSlot={live ? live.i : pl.idx} lastPrice={live ? live.ohlc.close : cur?.close ?? null} follow height={540}
            markers={markers} delta={delta1} levels={levels} zones={zones} overlays={overlays} onSlotClick={(s) => setPick(s)} selectedSlot={pick} />
        </div>
        <div className="space-y-2">
          <Readout bar={cur} label={cur ? `Stand ${hm(Date.parse(cur.t) + MIN)} ${tzName} (Schluss der 1m-Kerze)` : ""} sig={pl.idx === sigIdx} />
          <FootprintLadder levels={fpLevels} title={fpBar ? `1m ${hm(Date.parse(fpBar.t))} · Footprint (Raster ${num(bars.grid, 2)})` : ""} partial={false} />
        </div>
      </div>

      <ReplayBar unit="Kerze" playing={pl.playing} atEnd={pl.atEnd} onPlay={pl.play} onPause={pl.pause} onStep={pl.step}
        speed={pl.speed} onSpeed={pl.setSpeed} pos={pl.idx} max={times.length - 1} onSeek={pl.seek}
        time={`${clockText(pl.clock, tz)} ${tzName}`} posLabel={`1m-Kerze ${pl.idx + 1}/${times.length} geschlossen${live ? ` · offene Minute ${Math.floor(live.frac * 60)} s` : ""}`} track="Nur OHLC · 1m-Kerzen (keine Tick-Reihenfolge)" candleToggle probe={{ clock: pl.clock, closed: pl.idx, live }} />

      <div className="grid gap-2 xl:grid-cols-2">
        <Trail title={`Auslöser · Regeln ${shortV(tv.originLabel)}`} steps={trig} clock={clock} sel={sel} onPick={(s) => { setStepSel(s.key); seekTo(s.at); }} testid="scalp-trigger" accent="var(--cyan)" />
        <Trail title="Kontext am Signal · nie Bedingung" steps={ctx} clock={clock} sel={sel} onPick={(s) => { setStepSel(s.key); seekTo(s.at); }} testid="scalp-context" accent="var(--fg-faint)" />
      </div>
      {sel && (
        <div className="fade-in rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] p-2 text-[13px]" data-testid="scalp-step-detail">
          <div className="text-[12px] text-[var(--fg-dim)]">{full(sel.at)} {tzName}{sel.threshold != null && <> · Schwelle <span className="mono text-[var(--fg)]">{num(sel.threshold, 2)}</span></>}
            {sel.value != null && <> · Wert <span className="mono text-[var(--fg)]">{num(sel.value, 2)}</span></>}</div>
          <p className="mt-0.5 text-[var(--fg)]">{sel.text}</p>
        </div>
      )}
      <p className="text-[11px] text-[var(--fg-dim)]">{bars.note} HVN-Zonen: eigener Nachbau, gegen ATAS nicht geprüft. Heavy Absorption ab Kerze 100 der Session auswertbar.</p>
    </Shell>
  );
}

/** Werte der aktuellen (geschlossenen) Kerze – genau das, was der Scalper an diesem Schluss kannte. */
function Readout({ bar, label, sig }: { bar: ScalpBar | undefined; label: string; sig: boolean }) {
  if (!bar) return null;
  const rows: [string, React.ReactNode][] = [
    ["Delta", <span className={bar.delta == null ? "" : bar.delta > 0 ? "text-[var(--key)]" : bar.delta < 0 ? "text-[var(--red)]" : ""}>{num(bar.delta, 0)}</span>],
    ["CVD Session", num(bar.cvd, 0)], ["Volumen", num(bar.volume, 0)], ["Ø Volumen 10 davor", num(bar.volMean10, 1)],
    ["VWAP Session", num(bar.vwap, 2)], ["ATR 14", num(bar.atr, 2)],
    ["HA-Schwelle", bar.haEvaluable ? num(bar.haThreshold, 1) : "nicht auswertbar (< 100 Kerzen)"],
    ["OHLC", `${num(bar.open, 2)} / ${num(bar.high, 2)} / ${num(bar.low, 2)} / ${num(bar.close, 2)}`],
  ];
  return (
    <div className={cn("rounded-lg border bg-[var(--panel)] p-2", sig ? "border-[var(--gold)]" : "border-[var(--line)]")} data-testid="scalp-readout">
      <div className="mb-1 text-[12px]"><b className="text-[var(--fg)]">Bekannte Werte</b> <span className="text-[var(--fg-dim)]">{label}</span>{sig && <span className="ml-1 text-[var(--gold)]">· Signalkerze</span>}</div>
      <table className="w-full text-[12px]"><tbody>{rows.map(([k, v]) => <tr key={k} className="border-t border-[var(--line)]"><td className="py-0.5 text-[var(--fg-dim)]">{k}</td><td className="mono text-right text-[var(--fg)]">{v}</td></tr>)}</tbody></table>
    </div>
  );
}

function Trail({ title, steps, clock, sel, onPick, testid, accent }: { title: string; steps: Step[]; clock: number; sel: Step | null; onPick: (s: Step) => void; testid: string; accent: string }) {
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid={testid} style={{ borderTopColor: accent, borderTopWidth: 2 }}>
      <h3 className="mb-1.5 text-[12px] font-semibold text-[var(--fg)]">{title}</h3>
      <ol className="space-y-1">
        {steps.map((s) => {
          const k = s.at <= clock;
          const bad = s.bad || s.result === "nicht erfüllt" || s.result === "gegen Richtung", na = s.result === "nicht auswertbar";
          return (
            <li key={s.key}>
              <button onClick={() => onPick(s)} data-known={k}
                className={cn("flex w-full items-baseline gap-2 rounded px-1.5 py-0.5 text-left text-[12px] transition-colors hover:bg-[var(--panel-3)]",
                  sel?.key === s.key && "bg-[var(--panel-3)] ring-1 ring-[var(--cyan)]", !k && "opacity-45")}>
                <span className="w-[120px] shrink-0 text-[var(--fg)]">{s.kind}</span>
                <span className={cn("w-[96px] shrink-0", !k ? "text-[var(--fg-faint)]" : bad ? "text-[var(--red)]" : na ? "text-[var(--gold)]" : s.result ? "text-[var(--key)]" : "text-[var(--fg-dim)]")}>{k ? s.result ?? "" : "noch unbekannt"}</span>
                <span className="truncate text-[var(--fg-dim)]">{k ? s.text : ""}</span>
              </button>
            </li>
          );
        })}
      </ol>
    </section>
  );
}

const shortV = (l: string | null | undefined) => (l ? l.split(" ")[0] : "");
const exitLong = (r: string) => ({ TakeProfit: "Ziel erreicht", StopLoss: "Stop ausgelöst", SessionClose: "Close-Out vor Sessionende", BreakEven: "Break-even-Stop ausgelöst",
  TrailingStop: "Nachgezogener Stop ausgelöst", TimeExit: "Zeitausstieg nach 10 Kerzen", EndOfData: "Datenende" } as Record<string, string>)[r] ?? r;

function toCandle(b: ScalpBar, i: number) {
  const vol = b.volume ?? 0, d = b.delta ?? 0;
  return { bucket: i, firstIdx: i, lastIdx: i, open: b.open, high: b.high, low: b.low, close: b.close, volume: vol, buyVolume: (vol + d) / 2, sellVolume: (vol - d) / 2, trades: 0 };
}

function Shell({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-2" data-testid="scalp-trade-replay">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="scalp-replay-back">← Zurück zum Ergebnis</button>
      {children}
    </div>
  );
}
