// Smart POI Replay (docs/SMART_POI_RULES.md): eine Uhr über geschlossene 1m-Kerzen einer Session. Gezeigt wird nur, was zur Marktzeit bekannt war:
// Zonen (Zustand nur aus Ereignissen bis zur Uhr), VWAP/Bänder, AVWAP, Developing-Profil, Swings (ab Bestätigung), HA-Marker, Delta-/CVD-Divergenzen,
// Footprint, Einstieg, Stop (inkl. Änderungen ab Gültigkeit), Ziel, Ausstieg und die Entscheidung (gehandelt oder abgelehnt mit Grund). Nur lesen, keine Orders.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import type { NyPocTrade } from "@/lib/nypocApi";
import { stopPath } from "@/lib/scalpApi";
import {
  CONF_NAMES, knownAt, nearZones, parseKey, smartPoiApi, zoneUnder,
  type SpBar, type SpCandidate, type SpJournalRow, type SpSession, type SpTradeView, type SpZoneState,
} from "@/lib/smartPoiApi";
import { TickReplayChart, type ReplayMarker, type ReplayOverlay, type ReplaySlot, type ReplayZone } from "@/components/research/TickReplayChart";
import { FootprintLadder, tzFormats } from "./replayParts";
import { ReplayBar } from "./ReplayBar";
import { useReplayPlayer } from "./useReplayPlayer";
import { useReplayPrefs } from "@/lib/replayPrefs";
import { liveCandle, inferGrid, clockText } from "@/lib/candleAnim";

const MIN = 60_000;
const C = {
  vwap: "#b28be0", band: "#7c6aa8", avwap: "#e86fb0", dev: "#9fb4c8", stop: "#f0566a", target: "#3cf0a0", hvn: "#f0c35a", lvn: "#c08cff", profile: "#22b8f0",
  structure: "#8fa3b8", orderflow: "#ff8a5c", ha: "#ff8a5c", divL: "#3cf0a0", divS: "#f0566a", swing: "#eefcf6",
};
type Layer = "zones" | "vwap" | "avwap" | "dev" | "swings" | "ha" | "div" | "trade" | "allZones";
const LAYERS: { key: Layer; label: string; color: string }[] = [
  { key: "zones", label: "Zonen", color: C.hvn }, { key: "vwap", label: "VWAP ±σ", color: C.vwap }, { key: "avwap", label: "AVWAP", color: C.avwap },
  { key: "dev", label: "Dev. POC/VAH/VAL", color: C.dev }, { key: "swings", label: "Swings", color: C.swing }, { key: "ha", label: "Heavy Absorption", color: C.ha },
  { key: "div", label: "Delta/CVD-Divergenz", color: C.divL }, { key: "trade", label: "Entry/Stop/Ziel", color: C.target }, { key: "allZones", label: "alle Zonen", color: C.structure },
];

/** Farbe einer Zone nach ihrem stärksten Mitglied (feste Zuordnung, folgt der Art, nie dem Rang). */
export function zoneColor(z: Pick<SpZoneState, "members">): string {
  const t = z.members.map((m) => m.type);
  if (t.some((x) => x === "hvn" || x === "composite-node")) return C.hvn;
  if (t.some((x) => x.endsWith("-lvn"))) return C.lvn;
  if (t.some((x) => /-(poc|vah|val|shelf)$/.test(x))) return C.profile;
  if (t.some((x) => x.startsWith("ha-") || x === "delta-reaction" || x === "vol-no-progress")) return C.orderflow;
  return C.structure;
}
const zoneName = (z: SpZoneState) => {
  const labels = Array.from(new Set(z.members.map((m) => m.label.replace(/ [\d.,–]+.*$/, ""))));
  return labels.slice(0, 2).join(" + ") + (labels.length > 2 ? ` +${labels.length - 2}` : "");
};

export function SmartPoiReplay({ runId, strategy, variant, exit, rid, ckey, onBack, onTrade }: {
  runId: string; strategy: string; variant: string; exit: string; rid: number | null; ckey: string | null; onBack: () => void; onTrade: (rid: number) => void;
}) {
  const [tv, setTv] = useState<SpTradeView | null>(null);
  const [jr, setJr] = useState<SpJournalRow | null>(null);
  const [s, setS] = useState<SpSession | null>(null);
  const [list, setList] = useState<NyPocTrade[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const [pick, setPick] = useState<number | null>(null);
  const [zoneSel, setZoneSel] = useState<string | null>(null);
  const [layers, setLayers] = useState<Record<Layer, boolean>>({ zones: true, vwap: true, avwap: false, dev: false, swings: true, ha: true, div: true, trade: true, allZones: false });
  const key = rid != null ? null : ckey;
  useEffect(() => {
    const ac = new AbortController();
    setErr(null); setTv(null); setS(null); setJr(null); setZoneSel(null);
    const load = async () => {
      if (rid != null) {
        const t = await smartPoiApi.trade(runId, strategy, variant, exit, rid, ac.signal);
        setTv(t);
        setS(await smartPoiApi.session(t.trade.session, t.trade.day, ac.signal));
        smartPoiApi.journal(runId, strategy, variant, exit, { key: t.candidate.key, limit: 1 }, ac.signal).then((j) => setJr(j.rows[0] ?? null)).catch(() => {});
      } else if (key) {
        const k = parseKey(key);
        if (!k) throw new Error("Unbekanntes Signal.");
        setS(await smartPoiApi.session(k.session, k.day, ac.signal));
        smartPoiApi.journal(runId, strategy, variant, exit, { key, limit: 1 }, ac.signal).then((j) => setJr(j.rows[0] ?? null)).catch(() => {});
      }
    };
    load().catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    smartPoiApi.trades(runId, strategy, variant, exit, ac.signal).then((r) => setList([...r].sort((a, b) => a.entryUtc.localeCompare(b.entryUtc)))).catch(() => setList([]));
    return () => ac.abort();
  }, [runId, strategy, variant, exit, rid, key]);

  const tr = tv?.trade ?? null;
  const candKey = tv?.candidate.key ?? key;
  const cand: SpCandidate | null = useMemo(() => s?.candidates.find((c) => c.key === candKey) ?? null, [s, candKey]);
  const tz = s?.session === "London" ? "Europe/London" : "America/New_York";
  const tzName = tz === "Europe/London" ? "London" : "New York";
  const f = tzFormats(tz);
  const hm = (ms: number) => f.hm.format(ms);
  const times = useMemo(() => (s ? s.bars.map((b) => Date.parse(b.t) + MIN) : null), [s]);
  const startIdx = useMemo(() => {
    if (!s) return 0;
    if (tr) { const end = Date.parse(tr.exitUtc) + 3 * MIN; const i = s.bars.findIndex((b) => Date.parse(b.t) + MIN >= end); return i < 0 ? s.bars.length - 1 : i; }
    return Math.min(s.bars.length - 1, (cand?.bar ?? 0) + 6);
  }, [s, tr, cand]);
  const pl = useReplayPlayer(times, startIdx);
  // Offene Minute: nur Darstellung (lib/candleAnim) – Strategie, Marker, Kennzahlen bleiben an der letzten GESCHLOSSENEN Kerze.
  const { anim } = useReplayPrefs();
  const grid = useMemo(() => inferGrid(s?.bars ?? []), [s]);
  const live = useMemo(() => liveCandle(s?.bars ?? [], pl.idx, pl.clock, anim, grid), [s, pl.idx, pl.clock, anim, grid]);
  const idx = pl.idx;
  const clock = times ? times[idx] : 0;
  const slots = useMemo<ReplaySlot[]>(() => (s?.bars ?? []).map((b, i) => ({
    label: hm(Date.parse(b.t)), range: `${hm(Date.parse(b.t))}–${hm(Date.parse(b.t) + MIN)}`,
    candle: i <= idx ? toCandle(b, i) : live?.i === i ? { ...toCandle(b, i), ...live.ohlc, volume: 0, buyVolume: 0, sellVolume: 0, trades: 0 } : null,
    status: i <= idx ? "abgeschlossen" : live?.i === i ? "simuliert" : null,
  })), [s, idx, live]); // eslint-disable-line react-hooks/exhaustive-deps
  const delta = useMemo(() => ({ delta: (s?.bars ?? []).map((b, i) => (i <= idx ? b.delta : null)), cvd: (s?.bars ?? []).map((b, i) => (i <= idx ? b.cvd : null)) }), [s, idx]);
  const known = useMemo(() => (s ? knownAt(s, idx) : null), [s, idx]);

  if (err) return <Shell onBack={onBack}><p className="text-[13px] text-[var(--red)]">{err}</p></Shell>;
  if (!s || !times || !known || (rid != null && !tv)) return <Shell onBack={onBack}><div className="h-[560px] animate-pulse rounded-lg bg-[var(--panel)]" /></Shell>;

  const cur = s.bars[idx];
  const price = cur.close;
  const shown = layers.allZones ? known.zones.filter((z) => !z.invalid) : nearZones(known.zones, price, 6);
  const selZone = known.zones.find((z) => z.id === zoneSel) ?? null;
  const decided = cand ? cand.bar <= idx : false;
  const sigZone = cand && decided ? known.zones.find((z) => z.id === cand.zoneId) ?? null : null;
  const zoneList = [...shown];
  for (const z of [sigZone, selZone]) if (z && !zoneList.some((x) => x.id === z.id)) zoneList.push(z);
  const slotOf = (iso: string) => Math.max(0, s.bars.findIndex((b) => Date.parse(b.t) <= Date.parse(iso) && Date.parse(iso) < Date.parse(b.t) + MIN));
  const entryMs = tr ? Date.parse(tr.entryUtc) : 0, exitMs = tr ? Date.parse(tr.exitUtc) : 0;
  const entered = !!tr && entryMs < clock, exited = !!tr && exitMs <= clock;
  const barStarts = s.bars.map((b) => Date.parse(b.t));
  const on = (l: Layer) => layers[l];
  const upto = <T,>(xs: (T | null)[]) => xs.map((v, i) => (i <= idx ? v : null));

  const zones: ReplayZone[] = on("zones") ? zoneList.map((z) => ({
    fromSlot: Math.max(0, z.createdBar + 1), toSlot: idx, low: z.low, high: Math.max(z.high, z.low + 0.25), color: zoneColor(z),
    opacity: z.id === zoneSel ? 0.34 : 0.13, label: z.id === zoneSel || (cand && decided && z.id === cand.zoneId) ? `${z.id} ${zoneName(z)}` : undefined,
  })) : [];
  if (cand && decided && cand.dynamic) zones.push({ fromSlot: Math.max(0, cand.bar - 1), toSlot: cand.bar, low: cand.zoneLow, high: cand.zoneHigh, color: C.vwap, opacity: 0.3, label: cand.types[0] });
  const overlays: ReplayOverlay[] = [
    ...(on("vwap") ? [
      { name: "VWAP", color: C.vwap, data: upto(s.bars.map((b) => b.vwap)), width: 1.3, dashed: true },
      { name: "+1σ", color: C.band, data: upto(s.bars.map((b) => (b.vwap != null && b.sd ? b.vwap + b.sd : null))), width: 0.8, dashed: true },
      { name: "−1σ", color: C.band, data: upto(s.bars.map((b) => (b.vwap != null && b.sd ? b.vwap - b.sd : null))), width: 0.8, dashed: true },
      { name: "+2σ", color: C.band, data: upto(s.bars.map((b) => (b.vwap != null && b.sd ? b.vwap + 2 * b.sd : null))), width: 0.6, dashed: true },
      { name: "−2σ", color: C.band, data: upto(s.bars.map((b) => (b.vwap != null && b.sd ? b.vwap - 2 * b.sd : null))), width: 0.6, dashed: true },
    ] : []),
    ...(on("avwap") ? [
      { name: "AVWAP Hoch", color: C.avwap, data: upto(s.bars.map((b) => b.avwapHigh)), width: 1 },
      { name: "AVWAP Tief", color: C.avwap, data: upto(s.bars.map((b) => b.avwapLow)), width: 1, dashed: true },
    ] : []),
    ...(on("dev") ? [
      { name: "Dev POC", color: C.dev, data: upto(s.bars.map((b) => b.devPoc)), width: 1.2, step: true },
      { name: "Dev VAH", color: C.dev, data: upto(s.bars.map((b) => b.devVah)), width: 0.8, step: true, dashed: true },
      { name: "Dev VAL", color: C.dev, data: upto(s.bars.map((b) => b.devVal)), width: 0.8, step: true, dashed: true },
    ] : []),
    ...(tr && entered && on("trade") ? [{ name: "Stop", color: C.stop, data: stopPath(barStarts, entryMs, exitMs - 1, tr.initialStop, tv!.stopChanges, idx), width: 1.6, step: true }] : []),
  ];
  const levels = [
    ...(tr && entered && on("trade") && tr.target != null ? [{ price: tr.target, label: `Ziel ${num(tr.target, 2)}`, color: C.target, dashed: true }] : []),
    ...(!tr && cand && decided && on("trade") ? [{ price: cand.stop, label: `Stop wäre ${num(cand.stop, 2)}`, color: C.stop, dashed: true }] : []),
  ];
  const markers: ReplayMarker[] = [
    ...(on("ha") ? known.ha.slice(-12).map((m) => ({ kind: "step" as const, color: C.ha, slot: m.bar, price: m.price, side: m.side === "Sell" ? "Long" : "Short", label: `HA ${m.side === "Sell" ? "Bid" : "Ask"} ${num(m.volume, 0)}`, focus: false })) : []),
    ...(on("div") ? known.divergences.slice(-10).map((d) => ({ kind: "step" as const, color: d.side === "Long" ? C.divL : C.divS, slot: d.bar, price: d.side === "Long" ? s.bars[d.bar].low : s.bars[d.bar].high, side: d.side, label: `${d.kind === "delta" ? "Δ" : "CVD"}-Div`, focus: false })) : []),
    ...(on("swings") ? known.swings.slice(-14).map((w) => ({ kind: "step" as const, color: C.swing, slot: w.bar, price: w.price, side: w.high ? "Short" : "Long", label: w.high ? "SH" : "SL", focus: false })) : []),
    ...(cand && decided ? [{ kind: "signal" as const, slot: cand.bar, price: s.bars[cand.bar].close, side: cand.side, label: `Signal ${cand.strategy}${jr && jr.decision !== "gehandelt" ? ` · ${jr.decision}` : ""}`, focus: true }] : []),
    ...(tr && entered && on("trade") ? [{ kind: "entry" as const, slot: slotOf(tr.entryUtc), price: tr.entry, side: tr.side, label: `Fill ${num(tr.entry, 2)}`, focus: true }] : []),
    ...(tr && exited && on("trade") ? [{ kind: "exit" as const, slot: slotOf(tr.exitUtc), price: tr.exit, side: tr.side, label: `${tr.exitReason} ${num(tr.exit, 2)}`, focus: true }] : []),
  ];
  const fpIdx = pick != null && pick <= idx ? pick : idx;
  const fpBar = s.bars[fpIdx];
  const fpLevels = fpBar?.rows ? [...fpBar.rows].map(([p, bid, ask]) => ({ price: p, bid, ask, trades: 0 })).sort((a, b) => b.price - a.price) : [];
  const seekTo = (bar: number) => pl.seek(Math.max(0, Math.min(times.length - 1, bar)));
  const pos = tr ? list.findIndex((t) => t.reactionId === tr.reactionId) : -1;
  const prev = pos > 0 ? list[pos - 1] : null, next = pos >= 0 && pos < list.length - 1 ? list[pos + 1] : null;
  const long = (tr?.side ?? cand?.side) === "Long";

  return (
    <Shell onBack={onBack}>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[13px]" data-testid="sp-replay-head">
        <b className={long ? "text-[var(--key)]" : "text-[var(--red)]"}>{tr?.side ?? cand?.side ?? ""}</b>
        <b className="text-[var(--fg)]">Strategie {strategy} · {s.session === "NewYork" ? "New York" : "London"} {s.day.split("-").reverse().join(".")}</b>
        <span className="text-[var(--fg-dim)]">Variante {variant} · Ausstieg {exit}</span>
        {tr ? <span className="mono">{tr.exitReason} · <span className={tr.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(tr.net)}</span> · {num(((tr.exit - tr.entry) * (long ? 1 : -1)) / (tr.rPoints || 1), 2)} R</span>
          : jr ? <span className={cn("mono", jr.decision === "abgelehnt" ? "text-[var(--gold)]" : "text-[var(--fg-dim)]")}>{jr.decision}: {jr.reason}{jr.whatIf?.traded ? <> · wäre <span className={jr.whatIf.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(jr.whatIf.net)}</span> ({jr.whatIf.reason})</> : jr.whatIf ? ` · wäre: ${jr.whatIf.reason}` : ""}</span> : null}
        {tv && !tv.consistent && <span className="text-[var(--gold)]">Neuberechnung weicht ab</span>}
        <span className="ml-auto flex items-center gap-1.5">
          {cand && <button onClick={() => seekTo(cand.bar - 15)} className="h-7 rounded-md border border-[var(--cyan)] px-2.5 text-[12px] text-[var(--cyan)]" data-testid="sp-from-signal">▶ 15 min vor Signal</button>}
          {tr && <>
            <button disabled={!prev} onClick={() => prev && onTrade(prev.reactionId)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px] disabled:opacity-40" aria-label="vorheriger Trade">◀</button>
            <span className="mono text-[11px] text-[var(--fg-dim)]">{pos >= 0 ? `${pos + 1}/${list.length}` : ""}</span>
            <button disabled={!next} onClick={() => next && onTrade(next.reactionId)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px] disabled:opacity-40" aria-label="nächster Trade">▶</button>
          </>}
        </span>
      </div>

      <div className="flex flex-wrap gap-1" role="group" aria-label="Overlays" data-testid="sp-layers">
        {LAYERS.map((l) => (
          <button key={l.key} onClick={() => setLayers({ ...layers, [l.key]: !layers[l.key] })} aria-pressed={layers[l.key]}
            className={cn("flex h-7 items-center gap-1.5 rounded-md border px-2 text-[12px] transition-colors duration-150", layers[l.key] ? "border-[var(--line-2)] bg-[var(--panel-3)] text-[var(--fg)]" : "border-[var(--line)] text-[var(--fg-faint)]")}>
            <span aria-hidden className="inline-block h-2 w-2 rounded-sm" style={{ background: l.color, opacity: layers[l.key] ? 1 : 0.35 }} />{l.label}
          </button>))}
      </div>

      <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_360px]">
        <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="sp-chart">
          <div className="mb-1 flex flex-wrap items-baseline gap-x-3 text-[11px] text-[var(--fg-dim)]">
            <b className="text-[12px] text-[var(--fg)]">1m</b>
            <span style={{ color: C.hvn }}>■ HVN/Node</span><span style={{ color: C.lvn }}>■ LVN</span><span style={{ color: C.profile }}>■ POC/VAH/VAL/Shelf</span>
            <span style={{ color: C.structure }}>■ Struktur</span><span style={{ color: C.orderflow }}>■ Orderflow-Zone</span>
            <span>{layers.allZones ? `${zoneList.length} aktive Zonen` : `${zoneList.length} nächste von ${known.zones.filter((z) => !z.invalid).length} aktiven Zonen`} · Klick auf eine Zone → Details</span>
          </div>
          <TickReplayChart slots={slots} currentSlot={live ? live.i : idx} lastPrice={live ? live.ohlc.close : price} follow height={540} markers={markers} delta={delta} levels={levels} zones={zones} overlays={overlays}
            onSlotClick={(x) => setPick(x)} selectedSlot={pick}
            onPriceClick={(slot, p) => { const z = zoneUnder(zoneList, slot, p); if (z) setZoneSel(z.id); }} />
        </div>
        <div className="space-y-2">
          <ZonePanel zones={zoneList} sel={selZone} onSel={setZoneSel} price={price} cand={cand && decided ? cand : null} jr={decided ? jr : null} bars={s.bars} hm={hm} />
          <FootprintLadder levels={fpLevels} title={fpBar ? `1m ${hm(Date.parse(fpBar.t))} · Footprint (Raster ${num(s.grid, 2)})` : ""} partial={false} />
        </div>
      </div>

      <ReplayBar unit="Kerze" playing={pl.playing} atEnd={pl.atEnd} onPlay={pl.play} onPause={pl.pause} onStep={pl.step}
        speed={pl.speed} onSpeed={pl.setSpeed} pos={idx} max={times.length - 1} onSeek={pl.seek}
        time={`${clockText(pl.clock, tz)} ${tzName}`} posLabel={`1m-Kerze ${idx + 1}/${times.length} geschlossen${live ? ` · offene Minute ${Math.floor(live.frac * 60)} s` : ""}`} track="Nur OHLC · 1m-Kerzen (keine Tick-Reihenfolge)" candleToggle probe={{ clock: pl.clock, closed: pl.idx, live }} />

      {cand && <Decision cand={cand} decided={decided} jr={jr} tv={tv} hm={hm} onSeek={seekTo} onZone={(id) => setZoneSel(id)} />}
      <p className="text-[11px] text-[var(--fg-dim)]">{s.note} {s.unavailable.length > 0 ? `Nicht verfügbar in dieser Session: ${s.unavailable.join(" ")}` : ""}</p>
    </Shell>
  );
}

function ZonePanel({ zones, sel, onSel, price, cand, jr, bars, hm }: {
  zones: SpZoneState[]; sel: SpZoneState | null; onSel: (id: string | null) => void; price: number; cand: SpCandidate | null; jr: SpJournalRow | null; bars: SpBar[]; hm: (ms: number) => string;
}) {
  const at = (bar: number) => (bar < 0 ? "vor Sessionbeginn" : `${hm(Date.parse(bars[bar].t) + MIN)}`);
  return (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="sp-zones">
      <div className="mb-1 text-[12px] font-semibold text-[var(--fg)]">Zonen nahe am Preis <span className="mono font-normal text-[var(--fg-dim)]">{num(price, 2)}</span></div>
      <ul className="space-y-0.5">
        {zones.map((z) => (
          <li key={z.id}>
            <button onClick={() => onSel(sel?.id === z.id ? null : z.id)} className={cn("flex w-full items-baseline gap-2 rounded px-1.5 py-0.5 text-left text-[12px] transition-colors hover:bg-[var(--panel-3)]", sel?.id === z.id && "bg-[var(--panel-3)] ring-1 ring-[var(--cyan)]")}>
              <span aria-hidden className="inline-block h-2.5 w-2.5 shrink-0 rounded-sm" style={{ background: zoneColor(z) }} />
              <span className="mono w-[132px] shrink-0 text-[var(--fg)]">{num(z.low, 2)}–{num(z.high, 2)}</span>
              <span className="truncate text-[var(--fg-dim)]">{zoneName(z)}</span>
              <span className="ml-auto shrink-0 text-[11px] text-[var(--fg-faint)]">{z.status}</span>
            </button>
          </li>))}
      </ul>
      {sel && (
        <div className="fade-in mt-2 space-y-1 border-t border-[var(--line)] pt-2 text-[12px]" data-testid="sp-zone-detail">
          <div className="flex items-baseline gap-2"><b className="text-[var(--fg)]">{sel.id}</b><span className="mono text-[var(--fg)]">{num(sel.low, 2)}–{num(sel.high, 2)}</span><span className="text-[var(--fg-dim)]">{sel.status}{sel.invalid ? ` · ${sel.invalidReason}` : ""}</span></div>
          <div className="text-[var(--fg-dim)]">bekannt ab {at(sel.createdBar)} · {sel.touches} Berührung(en) · {sel.reactions.length} Reaktion(en){sel.reactions.length ? ` (stärkste ${num(Math.max(...sel.reactions.map((r) => r.strength)), 2)} × ATR)` : ""}</div>
          <ul className="space-y-0.5">{sel.members.map((m, i) => <li key={i} className="text-[var(--fg)]">• {m.label} <span className="text-[var(--fg-faint)]">({m.family}, ab {at(m.knownBar)})</span></li>)}</ul>
          <details className="text-[11px] text-[var(--fg-dim)]"><summary className="cursor-pointer">Ereignisse bis jetzt ({sel.events.length})</summary>
            <ol className="mt-1 max-h-[160px] space-y-0.5 overflow-auto">{sel.events.map((e, i) => <li key={i}><span className="mono">{at(e.bar)}</span> {e.kind}: {e.text}</li>)}</ol></details>
          {cand && cand.zoneId === sel.id && (
            <div className="rounded border border-[var(--line-2)] bg-[var(--bg-2)] p-1.5">
              Signal {cand.strategy} {cand.side} · Score <b>{cand.score}</b> · {cand.touchNumber}. Berührung ·{" "}
              {jr ? <span className={jr.decision === "gehandelt" ? "text-[var(--key)]" : "text-[var(--gold)]"}>{jr.decision}{jr.reason ? `: ${jr.reason}` : ""}</span> : "Entscheidung lädt …"}
            </div>)}
        </div>
      )}
    </div>
  );
}

function Decision({ cand, decided, jr, tv, hm, onSeek, onZone }: {
  cand: SpCandidate; decided: boolean; jr: SpJournalRow | null; tv: SpTradeView | null; hm: (ms: number) => string; onSeek: (bar: number) => void; onZone: (id: string) => void;
}) {
  const base = cand.facts.filter((f) => !/^B\d/.test(f.name));
  const conf = cand.facts.filter((f) => /^B\d/.test(f.name));
  const res = (r: string) => (r === "ja" ? "text-[var(--key)]" : r === "nein" ? "text-[var(--red)]" : "text-[var(--gold)]");
  return (
    <div className={cn("grid gap-2 xl:grid-cols-3 transition-opacity duration-300", !decided && "opacity-40")} data-testid="sp-decision">
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" style={{ borderTopColor: "var(--cyan)", borderTopWidth: 2 }}>
        <h3 className="mb-1 text-[12px] font-semibold text-[var(--fg)]">Basis (Preisreaktion) · {decided ? `entschieden ${hm(Date.parse(cand.decidedAt))}` : "noch unbekannt"}</h3>
        {decided ? <ul className="space-y-0.5 text-[12px]">
          <li><button className="text-[var(--cyan)] hover:underline" onClick={() => { onZone(cand.zoneId); onSeek(cand.bar); }}>{cand.dynamic ? cand.types[0] : cand.zoneId}</button> <span className="mono text-[var(--fg)]">{num(cand.zoneLow, 2)}–{num(cand.zoneHigh, 2)}</span> <span className="text-[var(--fg-dim)]">{cand.types.slice(0, 4).join(", ")}</span></li>
          {base.map((x) => <li key={x.name}><span className="text-[var(--fg)]">{x.name}</span> <span className="text-[var(--fg-dim)]">{x.text}</span></li>)}
          <li><span className="text-[var(--fg)]">Stop</span> <span className="mono">{num(cand.stop, 2)}</span>{cand.targetC != null && <> · Gegenzone <span className="mono">{num(cand.targetC, 2)}</span></>}</li>
          <li><span className="text-[var(--fg)]">Vorgesehene Bestätigung</span> <span className={res(cand.full == null ? "n. a." : cand.full ? "ja" : "nein")}>{cand.full == null ? "nicht auswertbar" : cand.full ? "ja" : "nein"}</span> <span className="text-[var(--fg-dim)]">{cand.fullText}</span></li>
        </ul> : <p className="text-[12px] text-[var(--fg-faint)]">Wird am Schluss der Signalkerze sichtbar.</p>}
      </section>
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" style={{ borderTopColor: "var(--gold)", borderTopWidth: 2 }}>
        <h3 className="mb-1 text-[12px] font-semibold text-[var(--fg)]">Orderflow-Bestätigungen B1–B9</h3>
        {decided ? <ul className="space-y-0.5 text-[12px]">{conf.map((x, i) => (
          <li key={x.name} className="flex gap-2"><span className="w-[150px] shrink-0 text-[var(--fg)]">{`B${i + 1} ${CONF_NAMES[i]}`}</span><span className={cn("w-[34px] shrink-0", res(x.result))}>{x.result}</span><span className="truncate text-[var(--fg-dim)]" title={x.text}>{x.text}</span></li>))}</ul>
          : <p className="text-[12px] text-[var(--fg-faint)]">noch unbekannt</p>}
      </section>
      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" style={{ borderTopColor: "var(--key)", borderTopWidth: 2 }}>
        <h3 className="mb-1 text-[12px] font-semibold text-[var(--fg)]">POI-Score {decided ? cand.score : ""} · Entscheidung</h3>
        {decided ? <>
          <ul className="space-y-0.5 text-[12px]">{cand.scoreParts.map((p) => <li key={p.name} className="flex gap-2"><span className="w-[130px] shrink-0 text-[var(--fg)]">{p.name}</span><span className={cn("mono w-[24px] shrink-0 text-right", p.points > 0 ? "text-[var(--key)]" : p.points < 0 ? "text-[var(--red)]" : "text-[var(--fg-dim)]")}>{p.points > 0 ? `+${p.points}` : p.points}</span><span className="truncate text-[var(--fg-dim)]" title={p.text}>{p.text}</span></li>)}</ul>
          <div className="mt-2 rounded border border-[var(--line-2)] bg-[var(--bg-2)] p-1.5 text-[12px]">
            {jr ? <><b className={jr.decision === "gehandelt" ? "text-[var(--key)]" : "text-[var(--gold)]"}>{jr.decision}</b>{jr.reason ? ` – ${jr.reason}` : ""}
              {tv && <> · Fill {num(tv.trade.entry, 2)}, R {num(tv.trade.rPoints, 2)} Pkt, {tv.exitLabel}{tv.stopChanges.length ? `, ${tv.stopChanges.length} Stopänderung(en)` : ""}</>}
              {jr.decision !== "gehandelt" && jr.whatIf && <> · Einzelsimulation: {jr.whatIf.traded ? <span className={jr.whatIf.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(jr.whatIf.net)} ({jr.whatIf.reason})</span> : jr.whatIf.reason}</>}</> : "Entscheidung lädt …"}
          </div>
          {tv && tv.stopChanges.length > 0 && <ul className="mt-1 space-y-0.5 text-[11px] text-[var(--fg-dim)]">{tv.stopChanges.map((c, i) => <li key={i}>{c.text}</li>)}</ul>}
        </> : <p className="text-[12px] text-[var(--fg-faint)]">noch unbekannt</p>}
      </section>
    </div>
  );
}

function toCandle(b: SpBar, i: number) {
  const vol = b.volume ?? 0, d = b.delta ?? 0;
  return { bucket: i, firstIdx: i, lastIdx: i, open: b.open, high: b.high, low: b.low, close: b.close, volume: vol, buyVolume: (vol + d) / 2, sellVolume: (vol - d) / 2, trades: 0 };
}

function Shell({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-2" data-testid="sp-replay">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="sp-replay-back">← Zurück zum Ergebnis</button>
      {children}
    </div>
  );
}
