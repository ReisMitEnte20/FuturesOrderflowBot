// Replay eines Trades aus „Momentum am Preislevel“: EINE Uhr (geschlossene 1m-Kerzen). POI-Zone ab „bekannt ab“, Session-VWAP, Signal, Fill,
// Initialstop und jede Stopänderung erscheinen erst zu ihrer Marktzeit – beim Zurückspulen verschwinden spätere Stoplinien wieder, weil alles
// aus der Uhr abgeleitet wird. Exit-Plan umschaltbar (2R | Trailing, gleicher Einstieg). Nur lesen, keine Orders.
import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { POI_PLAN_LABEL, knownStop, poiApi, stopSeries, type PoiBar, type PoiBars, type PoiPlan, type PoiTradeView } from "@/lib/poiApi";
import { TickReplayChart, type ReplayMarker, type ReplayOverlay, type ReplaySlot, type ReplayZone } from "@/components/research/TickReplayChart";
import { FootprintLadder, REAL_4RXV_LINK, Seg, tzFormats } from "./replayParts";
import { ReplayBar } from "./ReplayBar";
import { useReplayPlayer } from "./useReplayPlayer";
import { useReplayPrefs } from "@/lib/replayPrefs";
import { liveCandle, inferGrid, clockText } from "@/lib/candleAnim";

const MIN = 60_000;
const ZONE = "#22b8f0", VWAP = "#c08cff", STOP = "#f0566a", TARGET = "#3cf0a0";

interface ChainStep { key: string; kind: string; at: number; view: string; text: string; threshold: number | null; value: number | null; result: string | null; stop?: boolean }

export function PoiTradeReplay({ runId, rid, plan, onPlan, onBack }: { runId: string; rid: number; plan: PoiPlan; onPlan: (p: PoiPlan) => void; onBack: () => void }) {
  const [tv, setTv] = useState<PoiTradeView | null>(null);
  const [bars, setBars] = useState<PoiBars | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [pick, setPick] = useState<number | null>(null);
  const [stepSel, setStepSel] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setErr(null); setTv(null); setBars(null);
    poiApi.trade(runId, rid, ac.signal).then((t) => {
      setTv(t);
      return poiApi.bars(t.reaction.session, t.reaction.day, ac.signal).then(setBars);
    }).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId, rid]);

  const rx = tv?.reaction;
  const tz = rx?.session === "London" ? "Europe/London" : "America/New_York";
  const tzName = tz === "Europe/London" ? "London" : "New York";
  const f = tzFormats(tz);
  const hm = (ms: number) => f.hm.format(ms);
  const full = (ms: number) => f.full.format(ms);
  const times = useMemo(() => (bars ? bars.bars.map((b) => Date.parse(b.t) + MIN) : null), [bars]);
  const startIdx = useMemo(() => {
    if (!bars || !rx) return 0;
    const first = Math.min(...rx.hits.map((h) => Date.parse(h.firstEventUtc)), Date.parse(rx.signalBarOpen) - 10 * MIN) - 5 * MIN;
    return Math.max(0, bars.bars.findIndex((b) => Date.parse(b.t) + MIN >= first));
  }, [bars, rx]);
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
  const five = useMemo(() => {
    const out: { start: number; bars: { b: PoiBar; i: number }[] }[] = [];
    (bars?.bars ?? []).forEach((b, i) => {
      const t = Date.parse(b.t), s = t - (t % (5 * MIN));
      if (!out.length || out[out.length - 1].start !== s) out.push({ start: s, bars: [] });
      out[out.length - 1].bars.push({ b, i });
    });
    return out;
  }, [bars]);
  const slots5 = useMemo<ReplaySlot[]>(() => five.map((g, k) => {
    const done = g.bars.filter((x) => x.i <= pl.idx);
    return { label: hm(g.start), range: `${hm(g.start)}–${hm(g.start + 5 * MIN)}`, candle: done.length ? merge(done.map((x) => x.b), k) : null,
      status: !done.length ? null : done.length === g.bars.length && done.length === 5 ? "abgeschlossen" : "laufend" };
  }), [five, pl.idx]); // eslint-disable-line react-hooks/exhaustive-deps
  const delta1 = useMemo(() => ({
    delta: (bars?.bars ?? []).map((b, i) => (i <= pl.idx ? b.delta : null)),
    cvd: (bars?.bars ?? []).map((b, i) => (i <= pl.idx ? b.cvd : null)),
  }), [bars, pl.idx]);

  if (err) return <Shell onBack={onBack}><p className="text-[13px] text-[var(--red)]">{err}</p></Shell>;
  if (!tv || !rx || !bars || !times) return <Shell onBack={onBack}><p className="text-[13px] text-[var(--fg-dim)]">Lade Trade und 1m-Footprints …</p></Shell>;

  const tr = plan === "fix2r" ? tv.fix2r : tv.trailing;
  const alt = plan === "fix2r" ? tv.trailing : tv.fix2r;
  const known = (iso: string) => Date.parse(iso) <= clock;
  const slotOf = (iso: string) => Math.max(0, bars.bars.findIndex((b) => Date.parse(b.t) <= Date.parse(iso) && Date.parse(iso) < Date.parse(b.t) + MIN));
  const slot5Of = (ms: number) => Math.max(0, five.findIndex((g) => g.start <= ms && ms < g.start + 5 * MIN));
  const firstSlot = (iso: string) => { const i = bars.bars.findIndex((b) => Date.parse(b.t) >= Date.parse(iso)); return i < 0 ? 0 : i; };
  const decided = known(rx.decidedAt);
  const entered = !!tr && known(tr.entryUtc), exited = !!tr && known(tr.exitUtc);
  const long = rx.direction === "Long";

  // POI: Zone (Fläche) bzw. Linie erst ab „bekannt ab“.
  const zones: ReplayZone[] = rx.hits.filter((h) => h.isZone && known(h.knownAt)).map((h) => ({
    fromSlot: firstSlot(h.knownAt), low: h.lower, high: h.upper, color: ZONE, label: `${h.label} ${num(h.lower, 2)}–${num(h.upper, 2)}`,
  }));
  const levels = [
    ...rx.hits.filter((h) => !h.isZone && h.type !== "vwap" && known(h.knownAt)).map((h) => ({ price: h.price, label: `${h.label} ${num(h.price, 2)}`, color: ZONE })),
    ...(entered && tr && tr.target != null ? [{ price: tr.target, label: `Ziel 2R ${num(tr.target, 2)}`, color: TARGET, dashed: true }] : []),
  ];
  // Stop-Treppe: je geschlossener Kerze ab dem Fill der zu Kerzenbeginn gültige Stop; nach der Uhr nichts.
  const stopLine = stopSeries(tr, bars.bars.map((b) => Date.parse(b.t)), pl.idx);
  // Bereits berechnete, aber erst ab der nächsten Kerze gültige Änderung: als gestrichelte Vorschau, sobald bekannt.
  const pending = tr?.stopChanges.find((c) => known(c.at) && !known(new Date(Date.parse(c.effectiveFrom) + MIN).toISOString()) && !exited);
  const overlays: ReplayOverlay[] = [
    { name: "VWAP", color: VWAP, data: bars.bars.map((b, i) => (i <= pl.idx ? b.vwap : null)), width: 1.3 },
    { name: "Stop", color: STOP, data: stopLine, step: true, width: 2 },
  ];
  if (pending) levels.push({ price: pending.to, label: `neuer Stop ${num(pending.to, 2)} gilt ab ${hm(Date.parse(pending.effectiveFrom))}`, color: STOP, dashed: true });
  const initialKnown = entered && tr ? [{ price: tr.initialStop, label: `Initialstop ${num(tr.initialStop, 2)}`, color: STOP, dashed: true }] : [];
  const sigIdx = slotOf(rx.signalBarOpen);
  const visibleChanges = (tr?.stopChanges ?? []).filter((c) => known(c.at));
  const markers1: ReplayMarker[] = [
    ...(decided ? [{ kind: "signal" as const, slot: sigIdx, price: rx.barClose, side: rx.direction, label: `Signal ${num(rx.barClose, 2)}`, focus: true }] : []),
    ...(entered && tr ? [{ kind: "entry" as const, slot: slotOf(tr.entryUtc), price: tr.entry, side: rx.direction, label: `Fill ${num(tr.entry, 2)}`, focus: true }] : []),
    ...visibleChanges.map((c) => ({ kind: "step" as const, color: STOP, slot: slotOf(c.swingBar), price: c.swingPrice, side: rx.direction, label: `Swing ${num(c.swingPrice, 2)}` })),
    ...(exited && tr ? [{ kind: "exit" as const, slot: slotOf(tr.exitUtc), price: tr.exit, side: rx.direction, label: `Ausstieg ${num(tr.exit, 2)}`, focus: true }] : []),
  ];
  const markers5: ReplayMarker[] = [
    ...(entered && tr ? [{ kind: "entry" as const, slot: slot5Of(Date.parse(tr.entryUtc)), price: tr.entry, side: rx.direction, label: "Fill" }] : []),
    ...(exited && tr ? [{ kind: "exit" as const, slot: slot5Of(Date.parse(tr.exitUtc)), price: tr.exit, side: rx.direction, label: "Ausstieg" }] : []),
  ];
  const fpIdx = pick != null && pick <= pl.idx ? pick : pl.idx;
  const fpBar = bars.bars[fpIdx];
  const fpLevels = fpBar ? [...fpBar.rows].map(([p, bid, ask]) => ({ price: p, bid, ask, trades: 0 })).sort((a, b) => b.price - a.price) : [];

  // Entscheidungsspur: Level → Reaktion → Merkmale → Signal → Fill → jede Stopänderung → Ausstieg.
  const chain: ChainStep[] = [
    ...rx.steps.map((s, i) => ({ key: `s${i}`, kind: s.kind, at: Date.parse(s.time), view: s.view, text: s.text, threshold: s.threshold, value: s.value, result: s.result })),
    ...(tr ? [{ key: "entry", kind: "Einstieg", at: Date.parse(tr.entryUtc), view: "1m", threshold: null, value: tr.entry, result: null,
      text: `Fill ${num(tr.entry, 2)} = Open der nächsten 1m-Kerze ${long ? "+" : "−"} ${num(tv.slippage, 0)} Tick Slippage (Signal ${num(rx.barClose, 2)}). Initialstop ${num(tr.initialStop, 2)} = struktureller Ungültigkeitspunkt, R = ${num(tr.rPoints, 2)} Punkte`
        + (tr.target != null ? `, Ziel ${num(tr.target, 2)} (${num(tv.rMultiple, 0)}R).` : ". Kein Ziel – Trailing ab +1R.") + ` Geplantes Risiko ${money(tr.plannedRisk)} USD (1 MNQ, inkl. Kostenpuffer).` }] : []),
    ...(tr?.trailActiveUtc ? [{ key: "trail", kind: "Trailing aktiv", at: Date.parse(tr.trailActiveUtc), view: "1m", threshold: tr.rPoints, value: null, result: null,
      text: `${hm(Date.parse(tr.trailActiveUtc))} – offener Gewinn ≥ 1R (${num(tr.rPoints, 2)} Punkte) am Kerzenschluss. Ab jetzt zieht der Stop hinter jedes bestätigte ${long ? "höhere Tief" : "tiefere Hoch"} − 1 Tick, nur enger.` }] : []),
    ...(tr?.stopChanges ?? []).map((c, i) => ({ key: `c${i}`, kind: `Stop ${num(c.to, 2)}`, at: Date.parse(c.at), view: "1m", threshold: null, value: c.to, result: null, stop: true,
      text: `${hm(Date.parse(c.at))} – ${long ? "höheres Tief" : "tieferes Hoch"} bestätigt (Swing ${num(c.swingPrice, 2)} der 1m-Kerze ${hm(Date.parse(c.swingBar))}, zwei Kerzen danach ${long ? "nicht tiefer" : "nicht höher"}) – Stop von ${num(c.from, 2)} auf ${num(c.to, 2)}, gültig ab ${hm(Date.parse(c.effectiveFrom))}.` })),
    ...(tr ? [{ key: "exit", kind: "Ausstieg", at: Date.parse(tr.exitUtc), view: "1m", threshold: null, value: tr.exit, result: null,
      text: `${tr.exitReason}${tr.ambiguous ? " (Kerze berührte Stop und Ziel – Stop gewertet)" : ""} bei ${num(tr.exit, 2)} · Netto nach Kosten ${money(tr.net)} · größter offener Gewinn ${num(tr.mfePoints, 2)} Punkte`
        + (tr.net < 0 && -tr.net > tr.plannedRisk ? ` · Verlust ${money(-tr.net)} > geplant ${money(tr.plannedRisk)} (Gap/Slippage)` : "") + "." }] : []),
  ];
  const sel = chain.find((s) => s.key === stepSel && s.at <= clock) ?? null;
  const seekTo = (at: number) => { const i = times.findIndex((t) => t >= at); pl.seek(i < 0 ? times.length - 1 : i); };
  const curStop = knownStop(tr, clock);

  return (
    <Shell onBack={onBack}>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[13px]" data-testid="poi-replay-head">
        <b className="text-[var(--fg)]">{rx.direction} · Setup {rx.setup} {rx.setup === "A" ? "Rücksetzer" : "Durchbruch"} · {rx.session === "NewYork" ? "New York" : "London"} {rx.day.split("-").reverse().join(".")}</b>
        <span className="text-[var(--fg-dim)]">{rx.hits.map((h) => h.label).join(" + ")}</span>
        {tv.fix2r && tv.trailing && <span className="mono">2R <span className={tv.fix2r.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(tv.fix2r.net)}</span>
          {" · "}Trailing <span className={tv.trailing.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(tv.trailing.net)}</span></span>}
        {curStop != null && <span className="mono" data-testid="poi-cur-stop">Stop jetzt {num(curStop, 2)}</span>}
        <div className="ml-auto"><Seg label="Exit" value={plan} onChange={onPlan} testid="poi-replay-plan"
          options={[{ key: "fix2r", label: "2R-Ziel" }, { key: "trailing", label: "Trailing" }]} /></div>
      </div>

      <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_400px]">
        <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="poi-1m">
          <div className="mb-1 flex flex-wrap items-baseline gap-x-3 text-[12px]"><b className="text-[var(--fg)]">1m · Reaktion, Einstieg, Stopführung</b>
            <span style={{ color: ZONE }}>■ POI</span><span style={{ color: VWAP }}>— Session-VWAP</span><span style={{ color: STOP }}>— Stop (gilt je Kerze)</span>
            <span className="text-[var(--fg-dim)]">{POI_PLAN_LABEL[plan]}</span></div>
          <TickReplayChart slots={slots1} currentSlot={live ? live.i : pl.idx} lastPrice={live ? live.ohlc.close : bars.bars[pl.idx]?.close ?? null} follow height={500}
            markers={markers1} delta={delta1} levels={[...levels, ...initialKnown]} zones={zones} overlays={overlays} onSlotClick={(s) => setPick(s)} selectedSlot={pick} />
        </div>
        <div className="space-y-2">
          <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="poi-5m">
            <div className="mb-1 text-[12px]"><b className="text-[var(--fg)]">5m · Kontext</b> <span className="text-[var(--fg-dim)]">laufende 5m-Kerze aus geschlossenen 1m-Kerzen</span></div>
            <TickReplayChart slots={slots5} currentSlot={slot5Of(clock - 1)} lastPrice={bars.bars[pl.idx]?.close ?? null} follow height={240}
              markers={markers5} levels={rx.hits.filter((h) => h.type !== "vwap" && known(h.knownAt)).map((h) => ({ price: h.price, label: h.type, color: ZONE }))} />
          </div>
          <div className="rounded-lg border border-[var(--gold)] bg-[var(--panel)] p-2 text-[12px]" data-testid="poi-4rxv" data-available="false">
            <b className="text-[var(--fg)]">4RxV · für diesen Tag nicht verfügbar</b>
            <p className="mt-0.5 text-[var(--fg)]">Die 448 Sessions haben Original-Footprint je Minute, aber keine echte Trade-Reihenfolge – ein 4RxV-Verlauf wäre erfunden. Signal deshalb am 1m-Schluss.</p>
            <Link to={REAL_4RXV_LINK} className="text-[var(--key)] underline">Echte Ticks: 4RxV / 1m / 5m (London 03.12.) →</Link>
          </div>
          <FootprintLadder levels={fpLevels} title={fpBar ? `1m ${hm(Date.parse(fpBar.t))} · original je Preis` : ""} partial={false} />
        </div>
      </div>

      <ReplayBar unit="Kerze" playing={pl.playing} atEnd={pl.atEnd} onPlay={pl.play} onPause={pl.pause} onStep={pl.step}
        speed={pl.speed} onSpeed={pl.setSpeed} pos={pl.idx} max={times.length - 1} onSeek={pl.seek}
        time={`${clockText(pl.clock, tz)} ${tzName}`} posLabel={`1m-Kerze ${pl.idx + 1}/${times.length} geschlossen${live ? ` · offene Minute ${Math.floor(live.frac * 60)} s` : ""}`} track="Nur OHLC · 1m-Kerzen (keine Tick-Reihenfolge)" candleToggle probe={{ clock: pl.clock, closed: pl.idx, live }} />

      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="poi-trail">
        <h3 className="mb-2 text-[14px] font-semibold text-[var(--fg)]">Warum dieses Level, diese Richtung, dieser Einstieg – und wie der Stop geführt wurde</h3>
        <ol className="flex flex-wrap items-center gap-1.5 text-[13px]">
          {chain.map((s, i) => {
            const isKnown = s.at <= clock;
            return (
              <li key={s.key} className="flex items-center gap-1.5">
                {i > 0 && <span className="text-[var(--fg-faint)]" aria-hidden>→</span>}
                <button onClick={() => { setStepSel(s.key); seekTo(s.at); }} data-testid={`poi-step-${s.key}`} data-known={isKnown}
                  className={cn("rounded-md border px-2.5 py-1", isKnown ? "border-[var(--line-2)] text-[var(--fg)]" : "border-dashed border-[var(--line)] text-[var(--fg-faint)]",
                    s.stop && isKnown && "border-[var(--red)]", sel?.key === s.key && isKnown && "border-[var(--cyan)] bg-[var(--panel-3)]",
                    isKnown && s.result === "nicht erfüllt" && "text-[var(--red)]", isKnown && s.result === "nicht auswertbar" && "text-[var(--gold)]")}>
                  {isKnown || !s.stop ? s.kind : "Stopänderung"}{isKnown && s.result ? ` · ${s.result}` : ""}
                </button>
              </li>
            );
          })}
        </ol>
        {sel ? (
          <div className="mt-2 rounded-md border border-[var(--line)] bg-[var(--bg-2)] p-2 text-[13px]" data-testid="poi-step-detail">
            <div className="text-[12px] text-[var(--fg-dim)]">{full(sel.at)} {tzName} · Chart {sel.view}
              {sel.threshold != null && <> · Schwelle <span className="mono text-[var(--fg)]">{num(sel.threshold, 2)}</span></>}
              {sel.value != null && <> · Wert <span className="mono text-[var(--fg)]">{num(sel.value, 2)}</span></>}</div>
            <p className="mt-0.5 text-[var(--fg)]">{sel.text}</p>
          </div>
        ) : <p className="mt-2 text-[12px] text-[var(--fg-dim)]">Schritt anklicken: springt zur Marktzeit und zeigt Schwelle und Wert. Gestrichelt = nach der aktuellen Uhr, noch unbekannt.</p>}
        <div className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-[12px] text-[var(--fg-dim)]">
          {tv.variants.map((v) => <span key={v.id}>{v.label}: <span className={v.result === "ja" ? "text-[var(--key)]" : v.result === "nein" ? "text-[var(--red)]" : "text-[var(--gold)]"}>{v.result}</span></span>)}
        </div>
        {rx.hits.length > 0 && <p className="mt-1 text-[12px] text-[var(--fg-dim)]">Level-Herkunft: {rx.hits.map((h) => `${h.label} – ${h.profile} · ${h.origin} · bekannt ab ${full(Date.parse(h.knownAt))}`).join(" | ")}</p>}
        {!tr && <p className="mt-2 text-[12px] text-[var(--gold)]">Kein Trade für diesen Exit-Plan (z. B. Close-Out oder Stop nach Gap auf der falschen Seite).</p>}
        {alt && tr && <p className="mt-1 text-[12px] text-[var(--fg-dim)]">Gleicher Einstieg mit {plan === "fix2r" ? "Trailing" : "2R-Ziel"}: {alt.exitReason} bei {num(alt.exit, 2)}, Netto {money(alt.net)}.</p>}
      </section>
    </Shell>
  );
}

function toCandle(b: PoiBar, i: number) {
  const buy = (b.volume + b.delta) / 2, sell = (b.volume - b.delta) / 2;
  return { bucket: i, firstIdx: i, lastIdx: i, open: b.open, high: b.high, low: b.low, close: b.close, volume: b.volume, buyVolume: buy, sellVolume: sell, trades: 0 };
}
function merge(xs: PoiBar[], k: number) {
  const vol = xs.reduce((a, b) => a + b.volume, 0), d = xs.reduce((a, b) => a + b.delta, 0);
  return { bucket: k, firstIdx: k, lastIdx: k, open: xs[0].open, high: Math.max(...xs.map((b) => b.high)), low: Math.min(...xs.map((b) => b.low)), close: xs[xs.length - 1].close,
    volume: vol, buyVolume: (vol + d) / 2, sellVolume: (vol - d) / 2, trades: 0 };
}

function Shell({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-2" data-testid="poi-trade-replay">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="poi-replay-back">← Zurück zum Ergebnis</button>
      {children}
    </div>
  );
}
