// Smart Orderflow V2 Replay (docs/SMART_ORDERFLOW_V2_RULES.md): eine Uhr über geschlossene 1m-Kerzen, 5m-Chart synchron (nur geschlossene 5m-Kerzen).
// Gezeigt wird nur, was zur Marktzeit bekannt war: Zonen (Grenzen aus bekannten Mitgliedern), VWAP/σ, Developing POC/VAH/VAL, HVN/LVN, Swings ab Bestätigung,
// Heavy Absorption, Delta/CVD, Footprint, Regime je Kerze, Entscheidungsgrund, Orderflow-Merkmale, Einstieg, Stopverlauf, Ziel, Ausstieg. Nur lesen, keine Orders.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import type { NyPocTrade } from "@/lib/nypocApi";
import { stopPath } from "@/lib/scalpApi";
import { REGIME_COLOR, STRATEGY_LABEL, fivesClosedAt, ofv2Api, regimeSegments, zonesAt, type OfV2Bar, type OfV2Replay } from "@/lib/ofv2Api";
import { TickReplayChart, type ReplayMarker, type ReplayOverlay, type ReplaySlot, type ReplayZone } from "@/components/research/TickReplayChart";
import { FootprintLadder, tzFormats } from "./replayParts";
import { dtmApi, dtmStatusAt, type DtmDay } from "@/lib/dtmApi";
import { DtmStatusPanel } from "@/components/results/DailyMgmtCharts";
import { ReplayBar } from "./ReplayBar";
import { useReplayPlayer } from "./useReplayPlayer";
import { useReplayPrefs } from "@/lib/replayPrefs";
import { liveCandle, inferGrid, clockText } from "@/lib/candleAnim";

const MIN = 60_000;
const C = { blocked: "#f5e05a", vwap: "#b28be0", band: "#7c6aa8", dev: "#9fb4c8", stop: "#f0566a", target: "#3cf0a0", hvn: "#f0c35a", lvn: "#c08cff", p1: "#22b8f0", p2: "#8fd3ff", p3: "#8fa3b8", ha: "#ff8a5c", swing: "#eefcf6" };
type Layer = "zones" | "hvn" | "vwap" | "profile" | "structure" | "ha" | "trade" | "blocked";
const LAYERS: { key: Layer; label: string; color: string }[] = [
  { key: "zones", label: "POI-Zonen", color: C.p1 }, { key: "hvn", label: "HVN / LVN", color: C.hvn }, { key: "vwap", label: "VWAP ±σ", color: C.vwap },
  { key: "profile", label: "POC / VAH / VAL", color: C.dev }, { key: "structure", label: "Struktur", color: C.swing }, { key: "ha", label: "Heavy Absorption", color: C.ha },
  { key: "trade", label: "Entry / Stop / Ziel", color: C.target },
];
const BLOCKED_LAYER = { key: "blocked" as const, label: "Nicht genommene Einstiege (gestrichelt)", color: C.blocked };
const zoneColor = (z: { hvn: boolean; lvn: boolean; priority: number }) => (z.hvn ? C.hvn : z.lvn ? C.lvn : z.priority === 1 ? C.p1 : z.priority === 2 ? C.p2 : C.p3);

export function OrderflowV2Replay({ runId, config, signal, onBack, onSignal, dtm }: {
  runId: string; config: string; signal: number; onBack: () => void; onSignal: (id: number) => void;
  /** Optional: Tagesmanagement-Lauf und Regel → Statuspanel zur Uhr, nicht genommene Einstiege gestrichelt. */
  dtm?: { runId: string; rule: string } | null;
}) {
  const [r, setR] = useState<OfV2Replay | null>(null);
  const [list, setList] = useState<NyPocTrade[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const [pick, setPick] = useState<number | null>(null);
  const [layers, setLayers] = useState<Record<Layer, boolean>>({ zones: true, hvn: true, vwap: true, profile: false, structure: true, ha: true, trade: true, blocked: true });
  const [day, setDay] = useState<DtmDay | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setErr(null); setR(null); setPick(null);
    ofv2Api.replay(runId, config, signal, ac.signal).then(setR).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    ofv2Api.trades(runId, config, ac.signal).then((x) => setList([...x].sort((a, b) => a.entryUtc.localeCompare(b.entryUtc)))).catch(() => setList([]));
    return () => ac.abort();
  }, [runId, config, signal]);
  useEffect(() => {
    if (!dtm || !r) { setDay(null); return; }
    const ac = new AbortController();
    dtmApi.day(dtm.runId, config, dtm.rule, r.day, ac.signal).then(setDay).catch(() => !ac.signal.aborted && setDay(null));
    return () => ac.abort();
  }, [dtm?.runId, dtm?.rule, config, r?.day]); // eslint-disable-line react-hooks/exhaustive-deps

  const tz = r?.session === "London" ? "Europe/London" : "America/New_York";
  const f = tzFormats(tz);
  const hm = (ms: number) => f.hm.format(ms);
  const times = useMemo(() => (r ? r.bars.map((b) => Date.parse(b.t) + MIN) : null), [r]);
  const tr = r?.trade ?? null;
  const startIdx = useMemo(() => {
    if (!r) return 0;
    if (tr) { const end = Date.parse(tr.exitUtc) + 3 * MIN; const i = r.bars.findIndex((b) => Date.parse(b.t) + MIN >= end); return i < 0 ? r.bars.length - 1 : i; }
    return Math.min(r.bars.length - 1, r.signal.bar + 8);
  }, [r, tr]);
  const pl = useReplayPlayer(times, startIdx);
  // Offene Minute: nur Darstellung (lib/candleAnim) – Strategie, Marker, Kennzahlen bleiben an der letzten GESCHLOSSENEN Kerze.
  const { anim } = useReplayPrefs();
  const grid = useMemo(() => inferGrid(r?.bars ?? []), [r]);
  const live = useMemo(() => liveCandle(r?.bars ?? [], pl.idx, pl.clock, anim, grid), [r, pl.idx, pl.clock, anim, grid]);
  const idx = pl.idx;
  const clock = times ? times[idx] : 0;
  const slots = useMemo<ReplaySlot[]>(() => (r?.bars ?? []).map((b, i) => ({
    label: hm(Date.parse(b.t)), range: `${hm(Date.parse(b.t))}–${hm(Date.parse(b.t) + MIN)}`, candle: i <= idx ? toCandle(b, i) : live?.i === i ? { ...toCandle(b, i), ...live.ohlc, volume: 0, buyVolume: 0, sellVolume: 0, trades: 0 } : null,
    status: i <= idx ? "abgeschlossen" : live?.i === i ? "simuliert" : null,
  })), [r, idx, live]); // eslint-disable-line react-hooks/exhaustive-deps
  const nFive = r ? fivesClosedAt(r.fives, clock) : 0;
  const fiveSlots = useMemo<ReplaySlot[]>(() => (r?.fives ?? []).map((x, k) => ({
    label: hm(Date.parse(x.t)), range: `${hm(Date.parse(x.t))}–${hm(Date.parse(x.close))}`,
    candle: k < nFive ? { bucket: k, firstIdx: k, lastIdx: k, open: x.open, high: x.high, low: x.low, close: x.closePx, volume: x.volume ?? 0, buyVolume: 0, sellVolume: 0, trades: 0 } : null,
    status: k < nFive ? "abgeschlossen" : null,
  })), [r, nFive]); // eslint-disable-line react-hooks/exhaustive-deps
  const delta = useMemo(() => ({ delta: (r?.bars ?? []).map((b, i) => (i <= idx ? b.delta : null)), cvd: (r?.bars ?? []).map((b, i) => (i <= idx ? b.cvd : null)) }), [r, idx]);
  const known = useMemo(() => (r ? zonesAt(r.zones, idx) : []), [r, idx]);
  const segs = useMemo(() => (r ? regimeSegments(r.bars, idx) : []), [r, idx]);

  if (err) return <Shell onBack={onBack}><p className="text-[13px] text-[var(--red)]">{err}</p></Shell>;
  if (!r || !times) return <Shell onBack={onBack}><div className="h-[640px] animate-pulse rounded-lg bg-[var(--panel)]" /></Shell>;

  const sg = r.signal;
  const blockedHere = day ? day.blocked.filter((b) => b.session === r.session && b.kind !== "other") : [];
  const status = day ? dtmStatusAt(day, clock) : null;
  const meBlocked = day?.blocked.find((b) => b.id === sg.id) ?? null;
  const long = sg.long;
  const cur = r.bars[idx];
  const decided = sg.bar <= idx;
  const on = (l: Layer) => layers[l];
  const upto = <T,>(xs: (T | null)[]) => xs.map((v, i) => (i <= idx ? v : null));
  const barStarts = r.bars.map((b) => Date.parse(b.t));
  const slotOf = (iso: string) => Math.max(0, r.bars.findIndex((b) => Date.parse(b.t) <= Date.parse(iso) && Date.parse(iso) < Date.parse(b.t) + MIN));
  const fiveOf = (iso: string) => Math.max(0, r.fives.findIndex((x) => Date.parse(x.t) <= Date.parse(iso) && Date.parse(iso) < Date.parse(x.close)));
  const entryMs = tr ? Date.parse(tr.entryUtc) : 0, exitMs = tr ? Date.parse(tr.exitUtc) : 0;
  const entered = !!tr && entryMs < clock, exited = !!tr && exitMs <= clock;
  const near = [...known].sort((a, b) => Math.abs((a.knownLow + a.knownHigh) / 2 - cur.close) - Math.abs((b.knownLow + b.knownHigh) / 2 - cur.close)).slice(0, 7);
  const zones: ReplayZone[] = [
    ...(on("zones") ? near.filter((z) => !z.hvn && !z.lvn).map((z) => ({ fromSlot: Math.max(0, z.createdBar + 1), toSlot: idx, low: z.knownLow, high: Math.max(z.knownHigh, z.knownLow + r.tick), color: zoneColor(z), opacity: 0.12 })) : []),
    ...(on("hvn") ? known.filter((z) => z.hvn || z.lvn).map((z) => ({ fromSlot: Math.max(0, z.createdBar + 1), toSlot: idx, low: z.knownLow, high: z.knownHigh, color: zoneColor(z), opacity: 0.16, label: z.hvn ? "HVN" : "LVN" })) : []),
    ...(decided ? [{ fromSlot: Math.max(0, sg.bar - 3), toSlot: idx, low: sg.zone.low, high: Math.max(sg.zone.high, sg.zone.low + r.tick), color: C.target, opacity: 0.22, label: `Signalzone P${sg.zone.priority}` }] : []),
  ];
  const overlays: ReplayOverlay[] = [
    ...(on("vwap") ? [
      { name: "VWAP", color: C.vwap, data: upto(r.bars.map((b) => b.vwap)), width: 1.3, dashed: true },
      { name: "+1σ", color: C.band, data: upto(r.bars.map((b) => (b.vwap != null && b.sd ? b.vwap + b.sd : null))), width: 0.7, dashed: true },
      { name: "−1σ", color: C.band, data: upto(r.bars.map((b) => (b.vwap != null && b.sd ? b.vwap - b.sd : null))), width: 0.7, dashed: true },
    ] : []),
    ...(on("profile") ? [
      { name: "POC", color: C.dev, data: upto(r.bars.map((b) => b.devPoc)), width: 1.2, step: true },
      { name: "VAH", color: C.dev, data: upto(r.bars.map((b) => b.devVah)), width: 0.8, step: true, dashed: true },
      { name: "VAL", color: C.dev, data: upto(r.bars.map((b) => b.devVal)), width: 0.8, step: true, dashed: true },
    ] : []),
    ...(on("blocked") ? blockedHere.filter((b) => b.wouldBe && Date.parse(b.decidedAt) < clock).map((b) => {
      const w = b.wouldBe!, i0 = slotOf(w.entryUtc), i1 = Math.min(idx, slotOf(w.exitUtc));
      return { name: `nicht genommen #${b.id}`, color: C.blocked, width: 1.3, dashed: true,
        data: r.bars.map((_, i) => (i < i0 || i > i1 ? null : i1 === i0 ? w.entry : w.entry + ((w.exit - w.entry) * (i - i0)) / Math.max(1, slotOf(w.exitUtc) - i0))) };
    }) : []),
    ...(tr && entered && on("trade") ? [{ name: "Stop", color: C.stop, data: stopPath(barStarts, entryMs, exitMs - 1, tr.initialStop, r.stopChanges, idx), width: 1.6, step: true }] : []),
  ];
  const levels = [
    ...(tr && entered && on("trade") && tr.target != null ? [{ price: tr.target, label: `Ziel ${num(tr.target, 2)}`, color: C.target, dashed: true }] : []),
    ...(!tr && decided && on("trade") ? [{ price: sg.stop, label: `Stop wäre ${num(sg.stop, 2)}`, color: C.stop, dashed: true }] : []),
  ];
  const visSwings = r.swings.filter((w) => w.confirmBar <= idx).slice(-12);
  const markers: ReplayMarker[] = [
    ...(on("blocked") ? blockedHere.filter((b) => Date.parse(b.decidedAt) < clock).map((b) => ({ kind: "step" as const, color: C.blocked, slot: slotOf(b.decidedAt), price: b.wouldBe?.entry ?? cur.close,
      side: b.side, label: b.kind === "dtm" ? "Tagesmgmt." : "Pos. offen", focus: false })) : []),
    ...(on("ha") ? r.ha.filter((m) => m.bar <= idx).slice(-10).map((m) => ({ kind: "step" as const, color: C.ha, slot: m.bar, price: m.price, side: m.side === "Sell" ? "Long" : "Short", label: `HA ${num(m.volume, 0)}`, focus: false })) : []),
    ...(on("structure") ? visSwings.map((w) => ({ kind: "step" as const, color: C.swing, slot: w.bar, price: w.price, side: w.high ? "Short" : "Long", label: w.high ? "SH" : "SL", focus: false })) : []),
    ...(decided ? [{ kind: "signal" as const, slot: sg.bar, price: r.bars[sg.bar].close, side: long ? "Long" : "Short", label: `${sg.strategy} ${sg.variant}`, focus: true }] : []),
    ...(tr && entered && on("trade") ? [{ kind: "entry" as const, slot: slotOf(tr.entryUtc), price: tr.entry, side: tr.side, label: `Fill ${num(tr.entry, 2)}`, focus: true }] : []),
    ...(tr && exited && on("trade") ? [{ kind: "exit" as const, slot: slotOf(tr.exitUtc), price: tr.exit, side: tr.side, label: `${tr.exitReason} ${num(tr.exit, 2)}`, focus: true }] : []),
  ];
  const fiveMarkers: ReplayMarker[] = [
    ...(decided ? [{ kind: "signal" as const, slot: fiveOf(sg.decidedAt), price: sg.refPrice, side: long ? "Long" : "Short", label: sg.strategy, focus: true }] : []),
    ...(tr && entered && on("trade") ? [{ kind: "entry" as const, slot: fiveOf(tr.entryUtc), price: tr.entry, side: tr.side, label: "Fill", focus: true }] : []),
    ...(tr && exited && on("trade") ? [{ kind: "exit" as const, slot: fiveOf(tr.exitUtc), price: tr.exit, side: tr.side, label: tr.exitReason, focus: true }] : []),
  ];
  const fiveVwap = r.fives.map((x, k) => (k < nFive ? r.bars.find((b) => Date.parse(b.t) + MIN === Date.parse(x.close))?.vwap ?? null : null));
  const fpIdx = pick != null && pick <= idx ? pick : idx;
  const fpBar = r.bars[fpIdx];
  const fpLevels = fpBar?.rows ? [...fpBar.rows].map(([p, bid, ask]) => ({ price: p, bid, ask, trades: 0 })).sort((a, b) => b.price - a.price) : [];
  const seekTo = (bar: number) => pl.seek(Math.max(0, Math.min(times.length - 1, bar)));
  const pos = tr ? list.findIndex((t) => t.reactionId === tr.reactionId) : -1;
  const prev = pos > 0 ? list[pos - 1] : null, next = pos >= 0 && pos < list.length - 1 ? list[pos + 1] : null;
  const rg = r.regimes[idx];
  const res = (x: string) => (x === "ja" ? "text-[var(--key)]" : x === "nein" ? "text-[var(--fg-dim)]" : "text-[var(--gold)]");

  return (
    <Shell onBack={onBack}>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[13px]" data-testid="v2-replay-head">
        <b className={long ? "text-[var(--key)]" : "text-[var(--red)]"}>{long ? "Long" : "Short"}</b>
        <b className="text-[var(--fg)]">{STRATEGY_LABEL[sg.strategy] ?? sg.strategy} · {sg.variant}</b>
        <span className="text-[var(--fg-dim)]">{r.session === "NewYork" ? "New York" : "London"} {r.day.split("-").reverse().join(".")}</span>
        <span className="rounded-full px-2 py-0.5 text-[11px] font-semibold text-[var(--bg)]" style={{ background: REGIME_COLOR[sg.regime] }}>{sg.regime}</span>
        {tr && !exited ? <span className="text-[var(--fg-dim)]" data-testid="v2-result-pending">Ergebnis nach dem Ausstieg</span> : tr ? <span className="mono">{dtm && meBlocked ? <span className="font-sans text-[var(--fg-dim)]">ohne Tagesmanagement: </span> : null}{tr.exitReason} · <span className={tr.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(tr.net)}</span> · {num(((tr.exit - tr.entry) * (long ? 1 : -1)) / (tr.rPoints || 1), 2)} R</span>
          : <span className="text-[var(--fg-dim)]">nicht gehandelt in dieser Konfiguration</span>}
        {!r.consistent && <span className="text-[var(--gold)]">Neuberechnung weicht ab</span>}
        {dtm && meBlocked && decided && <span className="rounded-md border border-dashed border-[var(--gold)] px-2 py-0.5 text-[12px] text-[var(--gold)]" data-testid="dtm-me-blocked">Mit {dtm.rule} nicht genommen: {meBlocked.reason}</span>}
        <span className="ml-auto flex items-center gap-1.5">
          <button onClick={() => seekTo(sg.bar - 15)} className="h-7 rounded-md border border-[var(--cyan)] px-2.5 text-[12px] text-[var(--cyan)]" data-testid="v2-from-signal">⟲ 15 min vor Signal</button>
          {tr && <>
            <button disabled={!prev} onClick={() => prev && onSignal(prev.reactionId)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px] disabled:opacity-40" aria-label="vorheriger Trade">◀</button>
            <span className="mono text-[11px] text-[var(--fg-dim)]">{pos >= 0 ? `${pos + 1}/${list.length}` : ""}</span>
            <button disabled={!next} onClick={() => next && onSignal(next.reactionId)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px] disabled:opacity-40" aria-label="nächster Trade">▶</button>
          </>}
        </span>
      </div>

      <div className="flex flex-wrap items-center gap-1" role="group" aria-label="Overlays" data-testid="v2-layers">
        {[...LAYERS, ...(dtm ? [BLOCKED_LAYER] : [])].map((l) => (
          <button key={l.key} onClick={() => setLayers({ ...layers, [l.key]: !layers[l.key] })} aria-pressed={layers[l.key]}
            className={cn("flex h-7 items-center gap-1.5 rounded-md border px-2 text-[12px] transition-colors duration-150", layers[l.key] ? "border-[var(--line-2)] bg-[var(--panel-3)] text-[var(--fg)]" : "border-[var(--line)] text-[var(--fg-faint)]")}>
            <span aria-hidden className="inline-block h-2 w-2 rounded-sm" style={{ background: l.color, opacity: layers[l.key] ? 1 : 0.35 }} />{l.label}
          </button>))}
        <span className="ml-auto rounded-md border border-[var(--line)] px-2 py-1 text-[11px] text-[var(--fg-faint)]" title="Für die 448 Sessions gibt es keine echte Tradefolge – 4RxV wird nicht simuliert.">4RxV: keine echten Ticks</span>
      </div>

      <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_350px]">
        <div className="space-y-2">
          <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="v2-chart-1m">
            <div className="mb-1 flex items-center gap-2 text-[11px] text-[var(--fg-dim)]"><b className="text-[12px] text-[var(--fg)]">1m</b><span>Footprint · Delta · CVD</span></div>
            <div className="mb-1 flex h-1.5 overflow-hidden rounded-full bg-[var(--bg-2)]" aria-label="Regime je Kerze" data-testid="v2-regime-band">
              {segs.map((s, i) => <div key={i} title={s.regime} style={{ width: `${((s.to - s.from + 1) / r.bars.length) * 100}%`, background: REGIME_COLOR[s.regime] }} className="transition-all duration-300" />)}
            </div>
            <TickReplayChart slots={slots} currentSlot={live ? live.i : idx} lastPrice={live ? live.ohlc.close : cur.close} follow height={470} markers={markers} delta={delta} levels={levels} zones={zones} overlays={overlays}
              onSlotClick={(x) => setPick(x)} selectedSlot={pick} />
          </div>
          <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="v2-chart-5m">
            <div className="mb-1 flex items-center gap-2 text-[11px] text-[var(--fg-dim)]"><b className="text-[12px] text-[var(--fg)]">5m</b><span>{nFive} geschlossen · synchron zur 1m-Uhr</span></div>
            <TickReplayChart slots={fiveSlots} currentSlot={Math.max(0, nFive - 1)} lastPrice={nFive ? r.fives[nFive - 1].closePx : cur.close} follow height={210} markers={fiveMarkers}
              levels={levels} overlays={on("vwap") ? [{ name: "VWAP", color: C.vwap, data: fiveVwap, width: 1.2, dashed: true }] : []} />
          </div>
        </div>
        <div className="space-y-2">
          {dtm && (status ? <>
            <DtmStatusPanel status={status} maxTrades={day!.maxTrades} lossLimitR={day!.lossLimitR} phase={rg.regime} compact />
            {blockedHere.filter((b) => Date.parse(b.decidedAt) < clock).length > 0 && (
              <section className="rounded-lg border border-dashed border-[var(--gold)] bg-[var(--panel)] p-2 text-[11px]" data-testid="dtm-blocked-list">
                <div className="mb-0.5 font-semibold text-[var(--fg)]">Nicht genommene Einstiege ({dtm.rule})</div>
                <ul className="space-y-0.5">{blockedHere.filter((b) => Date.parse(b.decidedAt) < clock).map((b) => (
                  <li key={b.id} className="flex gap-2"><span className="mono w-[40px] shrink-0 text-[var(--fg-dim)]">{hm(Date.parse(b.decidedAt))}</span>
                    <span className="text-[var(--fg)]">{b.strategy} {b.side}</span><span className="text-[var(--fg-dim)]">{b.reason}{b.wouldBe && Date.parse(b.wouldBe.exitUtc) <= clock ? ` · wäre ${money(b.wouldBe.net)}` : ""}</span></li>))}</ul>
              </section>)}
          </> : <div className="h-[120px] animate-pulse rounded-lg bg-[var(--panel)]" />)}
          <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[12px]" data-testid="v2-context">
            <div className="mb-1 flex items-center gap-2"><b className="text-[var(--fg)]">Regime jetzt</b>
              <span className="rounded-full px-2 py-0.5 text-[11px] font-semibold text-[var(--bg)] transition-colors duration-300" style={{ background: REGIME_COLOR[rg.regime] }}>{rg.regime}</span></div>
            <div className="mono grid grid-cols-3 gap-x-2 gap-y-0.5 text-[11px] text-[var(--fg-dim)]">
              <span>Bull {rg.bullPoints}</span><span>Bär {rg.bearPoints}</span><span>Range {rg.rangePoints}</span>
              <span>Steig. {rg.slope ?? "–"}</span><span>Abst. {rg.dist ?? "–"}</span><span>Strukt. {rg.structure ?? "–"}</span>
              <span>relVol {rg.relVol ?? "n. a."}</span><span>relVolu. {rg.relVolume ?? "n. a."}</span><span>POC {rg.pocShift ?? "–"}</span>
            </div>
          </section>
          <section className={cn("rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[12px] transition-opacity duration-300", !decided && "opacity-40")} data-testid="v2-reason">
            <div className="mb-1 font-semibold text-[var(--fg)]">Entscheidungsgrund {decided ? `· ${hm(Date.parse(sg.decidedAt))}` : ""}</div>
            {decided ? <>
              <ul className="space-y-0.5">{r.facts.map((x) => <li key={x.name} className="flex gap-2"><span className="w-[112px] shrink-0 text-[var(--fg)]">{x.name}</span><span className={cn("w-[30px] shrink-0", res(x.result))}>{x.result}</span><span className="text-[var(--fg-dim)]">{x.text}</span></li>)}</ul>
              <div className="mt-1.5 text-[11px] text-[var(--fg-dim)]">Zone P{r.zone.priority} · {r.zone.sources.length} unabhängige Quelle(n): {r.zone.sources.join(", ")} · {r.zone.priorTouches} frühere Kontakte{r.zone.oppDistance != null ? ` · Gegenzone in ${num(r.zone.oppDistance, 2)} Pkt` : ""}</div>
              <div className="mt-1 text-[11px] text-[var(--fg-dim)]">Stop {num(sg.stop, 2)} · Ausstieg: {r.exitLabel}{r.stopChanges.length ? ` · ${r.stopChanges.length} Stopänderung(en)` : ""}</div>
            </> : <p className="text-[var(--fg-faint)]">wird am Schluss der Signalkerze sichtbar</p>}
          </section>
          <section className={cn("rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[12px] transition-opacity duration-300", !decided && "opacity-40")} data-testid="v2-orderflow">
            <div className="mb-1 font-semibold text-[var(--fg)]">Orderflow am Signal</div>
            {decided ? <ul className="space-y-0.5">{r.orderflow.map((x) => (
              <li key={x.key} className="flex gap-2" title={`${x.origin} · bekannt ab ${hm(Date.parse(x.knownAt))}`}><span className="w-[150px] shrink-0 text-[var(--fg)]">{x.name}</span><span className={cn("w-[30px] shrink-0", res(x.status))}>{x.status}</span><span className="truncate text-[var(--fg-dim)]">{x.value ?? ""}</span></li>))}</ul>
              : <p className="text-[var(--fg-faint)]">noch unbekannt</p>}
          </section>
          <FootprintLadder levels={fpLevels} title={fpBar ? `1m ${hm(Date.parse(fpBar.t))} · Footprint (Raster ${num(r.grid, 2)})` : ""} partial={false} />
        </div>
      </div>

      <ReplayBar unit="Kerze" playing={pl.playing} atEnd={pl.atEnd} onPlay={pl.play} onPause={pl.pause} onStep={pl.step}
        speed={pl.speed} onSpeed={pl.setSpeed} pos={idx} max={times.length - 1} onSeek={pl.seek}
        time={`${clockText(pl.clock, tz)} ${tz === "Europe/London" ? "London" : "New York"}`} posLabel={`1m-Kerze ${idx + 1}/${times.length} geschlossen${live ? ` · offene Minute ${Math.floor(live.frac * 60)} s` : ""}`} track="Nur OHLC · 1m-Kerzen (keine Tick-Reihenfolge)" candleToggle probe={{ clock: pl.clock, closed: pl.idx, live }} />
    </Shell>
  );
}

function toCandle(b: OfV2Bar, i: number) {
  const vol = b.volume ?? 0, d = b.delta ?? 0;
  return { bucket: i, firstIdx: i, lastIdx: i, open: b.open, high: b.high, low: b.low, close: b.close, volume: vol, buyVolume: (vol + d) / 2, sellVolume: (vol - d) / 2, trades: 0 };
}

function Shell({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-2" data-testid="v2-replay">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="v2-replay-back">← Zurück zum Journal</button>
      {children}
    </div>
  );
}
