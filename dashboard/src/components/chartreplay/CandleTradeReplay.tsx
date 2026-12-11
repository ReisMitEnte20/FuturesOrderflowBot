// „Trade in allen Charts ansehen“ für Läufe „Orderflow am 1m-Schluss“: EINE Uhr (geschlossene 1m-Kerzen), ein Play, ein Trade.
// 1m-Chart mit Delta/CVD, 5m-Kontext und Original-1m-Footprint; Level, 1m-Bestätigung, Signal, Fill und Ausstieg erscheinen erst zu
// ihrer Marktzeit. Stop und Ziel erst ab dem Fill. 4RxV gibt es für diese Daten nicht (Grund + Link). Nur lesen, keine Orders.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { ofvApi, OUTCOME_LABEL, type OfBar, type OfBars, type OfCandidateView, type OfStep } from "@/lib/ofvApi";
import { TickReplayChart, type ReplayMarker, type ReplaySlot } from "@/components/research/TickReplayChart";
import { Link } from "react-router";
import { FootprintLadder, REAL_4RXV_LINK, Seg, tzFormats } from "./replayParts";
import { ReplayBar } from "./ReplayBar";
import { useReplayPlayer } from "./useReplayPlayer";
import { useReplayPrefs } from "@/lib/replayPrefs";
import { liveCandle, inferGrid, clockText } from "@/lib/candleAnim";

const MIN = 60_000;
type Layout = "alle" | "1m" | "5m";

export function CandleTradeReplay({ runId, variant, tradeVariant, cid, onBack, onJournal }: {
  runId: string; variant: string; tradeVariant?: string | null; cid: number; onBack: () => void; onJournal: () => void;
}) {
  const [cv, setCv] = useState<OfCandidateView | null>(null);
  const [bars, setBars] = useState<OfBars | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [layout, setLayout] = useState<Layout>(() => (typeof window !== "undefined" && window.innerWidth < 1280 ? "1m" : "alle"));
  const [pick, setPick] = useState<number | null>(null);
  const [stepSel, setStepSel] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setErr(null); setCv(null); setBars(null);
    ofvApi.candidate(runId, variant, cid, tradeVariant, ac.signal).then((c) => {
      setCv(c);
      return ofvApi.bars(c.candidate.session, c.candidate.day, ac.signal).then(setBars);
    }).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId, variant, tradeVariant, cid]);

  const tz = cv?.candidate.session === "London" ? "Europe/London" : "America/New_York";
  const f = tzFormats(tz);
  const hm = (ms: number) => f.hm.format(ms);
  const full = (ms: number) => f.full.format(ms);
  const times = useMemo(() => (bars ? bars.bars.map((b) => Date.parse(b.t) + MIN) : null), [bars]);
  const c = cv?.candidate;
  const startIdx = useMemo(() => {
    if (!bars || !c) return 0;
    const from = Math.min(Date.parse(c.levelKnownAt), Date.parse(c.signalBarOpen) - 8 * MIN) - 2 * MIN;
    const i = bars.bars.findIndex((b) => Date.parse(b.t) + MIN >= from);
    return Math.max(0, i);
  }, [bars, c]);
  const pl = useReplayPlayer(times, startIdx);
  // Offene Minute: nur Darstellung (lib/candleAnim) – Strategie, Marker, Kennzahlen bleiben an der letzten GESCHLOSSENEN Kerze.
  const { anim } = useReplayPrefs();
  const pxGrid = useMemo(() => inferGrid(bars?.bars ?? []), [bars]);
  const live = useMemo(() => liveCandle(bars?.bars ?? [], pl.idx, pl.clock, anim, pxGrid), [bars, pl.idx, pl.clock, anim, pxGrid]);
  const clock = times ? times[pl.idx] : 0;   // Marktzeit = Schluss der zuletzt geschlossenen 1m-Kerze

  // ---- 1m- und 5m-Slots: nur geschlossene Kerzen; künftige Intervalle leer ----
  const slots1 = useMemo<ReplaySlot[]>(() => (bars?.bars ?? []).map((b, i) => ({
    label: hm(Date.parse(b.t)), range: `${hm(Date.parse(b.t))}–${hm(Date.parse(b.t) + MIN)}`,
    candle: i <= pl.idx ? toCandle(b, i) : live?.i === i ? { ...toCandle(b, i), ...live.ohlc, volume: 0, buyVolume: 0, sellVolume: 0, trades: 0 } : null,
    status: i <= pl.idx ? "abgeschlossen" : live?.i === i ? "simuliert" : null,
  })), [bars, pl.idx, live]); // eslint-disable-line react-hooks/exhaustive-deps
  const five = useMemo(() => {
    const out: { start: number; bars: { b: OfBar; i: number }[] }[] = [];
    (bars?.bars ?? []).forEach((b, i) => {
      const t = Date.parse(b.t), s = t - (t % (5 * MIN));
      if (!out.length || out[out.length - 1].start !== s) out.push({ start: s, bars: [] });
      out[out.length - 1].bars.push({ b, i });
    });
    return out;
  }, [bars]);
  const slots5 = useMemo<ReplaySlot[]>(() => five.map((g, k) => {
    const done = g.bars.filter((x) => x.i <= pl.idx);
    const complete = done.length === g.bars.length && done.length === 5;
    return {
      label: hm(g.start), range: `${hm(g.start)}–${hm(g.start + 5 * MIN)}`,
      candle: done.length ? merge(done.map((x) => x.b), k) : null,
      status: !done.length ? null : complete ? "abgeschlossen" : "laufend",
    };
  }), [five, pl.idx]); // eslint-disable-line react-hooks/exhaustive-deps
  const delta1 = useMemo(() => ({
    delta: (bars?.bars ?? []).map((b, i) => (i <= pl.idx ? b.delta : null)),
    cvd: (bars?.bars ?? []).map((b, i) => (i <= pl.idx ? b.cvd : null)),
  }), [bars, pl.idx]);

  if (err) return <Shell onBack={onBack}><p className="text-[13px] text-[var(--red)]">{err}</p></Shell>;
  if (!cv || !c || !bars || !times) return <Shell onBack={onBack}><p className="text-[13px] text-[var(--fg-dim)]">Lade Trade und 1m-Footprints …</p></Shell>;

  const tr = cv.trade;
  const known = (iso: string) => Date.parse(iso) <= clock;
  const slotOf = (iso: string) => Math.max(0, bars.bars.findIndex((b) => Date.parse(b.t) <= Date.parse(iso) && Date.parse(iso) < Date.parse(b.t) + MIN));
  const slot5Of = (iso: string) => Math.max(0, five.findIndex((g) => g.start <= Date.parse(iso) && Date.parse(iso) < g.start + 5 * MIN));
  const sigIdx = slotOf(c.signalBarOpen);
  const levelKnown = known(c.levelKnownAt), decided = known(c.decidedAt);
  const entered = !!tr && known(tr.entryUtc), exited = !!tr && known(tr.exitUtc);
  const grid = bars.grid;
  const row = (p: number) => Math.floor(p / grid) * grid;

  // Opening-Range (Level aus 15 Minuten): beide Grenzen aus denselben 1m-Kerzen [levelFrom, levelKnownAt) – erst ab ihrem Schluss sichtbar.
  const orFrom = Date.parse(c.levelFrom), orTo = Date.parse(c.levelKnownAt);
  const orBars = orTo - orFrom === 15 * MIN ? bars.bars.filter((b) => Date.parse(b.t) >= orFrom && Date.parse(b.t) < orTo) : [];
  const orRange = orBars.length === 15 ? { high: Math.max(...orBars.map((b) => b.high)), low: Math.min(...orBars.map((b) => b.low)) } : null;
  const levels = [
    ...(levelKnown && orRange ? [
      { price: orRange.high, label: `Eröffnungsrange ${hm(orFrom)}–${hm(orTo)} Hoch ${num(orRange.high, 2)}${c.level === orRange.high ? " (Level)" : ""}`, color: "#22b8f0" },
      { price: orRange.low, label: `Eröffnungsrange Tief ${num(orRange.low, 2)}${c.level === orRange.low ? " (Level)" : ""}`, color: "#22b8f0" },
    ] : levelKnown ? [{ price: c.level, label: `${c.levelKind} ${num(c.level, 2)}`, color: "#22b8f0" }] : []),
    ...(entered && tr ? [{ price: tr.stop, label: `Stop ${num(tr.stop, 2)}`, color: "#f0566a", dashed: true }, { price: tr.target, label: `Ziel ${num(tr.target, 2)}`, color: "#3cf0a0", dashed: true }] : []),
  ];
  const markers1: ReplayMarker[] = [
    ...(decided ? [{ kind: "signal" as const, slot: sigIdx, price: c.barClose, side: c.direction, label: `Signal ${num(c.barClose, 2)}`, focus: true }] : []),
    ...(entered && tr ? [{ kind: "entry" as const, slot: slotOf(tr.entryUtc), price: tr.entry, side: c.direction, label: `Fill ${num(tr.entry, 2)}`, focus: true }] : []),
    ...(exited && tr ? [{ kind: "exit" as const, slot: slotOf(tr.exitUtc), price: tr.exit, side: c.direction, label: `Ausstieg ${num(tr.exit, 2)}`, focus: true }] : []),
  ];
  const markers5: ReplayMarker[] = [
    ...(entered && tr ? [{ kind: "entry" as const, slot: slot5Of(tr.entryUtc), price: tr.entry, side: c.direction, label: "Fill" }] : []),
    ...(exited && tr ? [{ kind: "exit" as const, slot: slot5Of(tr.exitUtc), price: tr.exit, side: c.direction, label: "Ausstieg" }] : []),
  ];
  const fpIdx = pick != null && pick <= pl.idx ? pick : pl.idx;
  const fpBar = bars.bars[fpIdx];
  const fpLevels = fpBar ? [...fpBar.rows].map(([p, bid, ask]) => ({ price: p, bid, ask, trades: 0 })).sort((a, b) => b.price - a.price) : [];

  // Entscheidungskette: nur Bedingungen dieser Variante; Schritte nach der Uhr bleiben ohne Inhalt.
  const chain: (OfStep & { at: number })[] = [
    ...cv.steps.map((s) => ({ ...s, at: Date.parse(s.time) })),
    ...(tr ? [{ kind: "Einstieg", time: tr.entryUtc, view: "1m", text: `Fill ${num(tr.entry, 2)} = Open der nächsten 1m-Kerze ${c.direction === "Long" ? "+" : "−"} ${num(cv.slippage, 0)} Tick Slippage (Signal ${num(c.barClose, 2)}, Chartzeile ${num(row(c.barClose), 2)}). Stop ${num(tr.stop, 2)}, Ziel ${num(tr.target, 2)} (${num(cv.rMultiple, 0)}R) ab jetzt fest.`, threshold: null, value: tr.entry, result: null, at: Date.parse(tr.entryUtc) }] : []),
    ...(tr ? [{ kind: "Ausstieg", time: tr.exitUtc, view: "1m", text: `${tr.exitReason}${tr.ambiguous ? " (Kerze berührte Stop und Ziel – Stop gewertet)" : ""} bei ${num(tr.exit, 2)} · Netto nach Kosten ${money(tr.net)}.`, threshold: null, value: tr.exit, result: null, at: Date.parse(tr.exitUtc) }] : []),
  ];
  const sel = chain.find((s) => s.kind === stepSel && s.at <= clock) ?? null;
  const seekTo = (at: number) => { const i = times.findIndex((t) => t >= at); pl.seek(i < 0 ? times.length - 1 : i); };

  const big = (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="ctr-1m">
      <div className="mb-1 flex items-baseline gap-2 text-[12px]"><b className="text-[var(--fg)]">1m · Bestätigung und Footprint</b><span className="text-[var(--fg-dim)]">Zeilen 1m Scale {num(grid / bars.rawTick, 0)} = {num(grid, 2)} Punkte · Delta/CVD am 1m-Schluss</span></div>
      <TickReplayChart slots={slots1} currentSlot={live ? live.i : pl.idx} lastPrice={live ? live.ohlc.close : bars.bars[pl.idx]?.close ?? null} follow height={layout === "alle" ? 470 : 560}
        markers={markers1} delta={delta1} levels={levels} onSlotClick={(s) => setPick(s)} selectedSlot={pick} />
    </div>
  );
  const ctx5 = (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="ctr-5m">
      <div className="mb-1 text-[12px]"><b className="text-[var(--fg)]">5m · Kontext und Level</b> <span className="text-[var(--fg-dim)]">laufende 5m-Kerze aus geschlossenen 1m-Kerzen</span></div>
      <TickReplayChart slots={slots5} currentSlot={slot5Of(new Date(clock - 1).toISOString())} lastPrice={bars.bars[pl.idx]?.close ?? null} follow height={layout === "5m" ? 560 : 250}
        markers={markers5} levels={levelKnown ? [{ price: c.level, label: c.levelKind, color: "#22b8f0" }] : []} />
    </div>
  );
  const rx = (
    <div className="rounded-lg border border-[var(--gold)] bg-[var(--panel)] p-3 text-[13px]" data-testid="ctr-4rxv" data-available="false">
      <b className="text-[var(--fg)]">4RxV · für diesen Lauf nicht verfügbar</b>
      <p className="mt-1 text-[var(--fg)]">Die 448 Sessions enthalten Ticks, die ATAS aus 1m-Kerzen erzeugt hat. Bid/Ask je Preis und Minute sind original, die Reihenfolge innerhalb der Minute nicht –
        ein 4RxV-Verlauf daraus wäre erfunden. Deshalb entscheidet diese Variante am 1m-Schluss.</p>
      <Link to={REAL_4RXV_LINK} className="mt-1 inline-block text-[var(--key)] underline" data-testid="ctr-4rxv-link">Echten 4RxV-Replay öffnen (Tick-Mitschnitt London 03.12., Trade 8) →</Link>
    </div>
  );

  return (
    <Shell onBack={onBack}>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[13px]" data-testid="ctr-head">
        <b className="text-[var(--fg)]">{c.direction} · {c.session === "NewYork" ? "New York" : "London"} {c.day.split("-").reverse().join(".")}</b>
        <span className="text-[var(--fg-dim)]">{cv.label}</span>
        <span className={cn("rounded px-2 py-0.5 text-[12px]", cv.outcome === "ausgeführt" ? "bg-[var(--panel-3)] text-[var(--key)]" : "bg-[var(--panel-3)] text-[var(--gold)]")}>{OUTCOME_LABEL[cv.outcome] ?? cv.outcome}</span>
        {tr && <span className="mono">Netto <span className={tr.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(tr.net)}</span></span>}
        {tr && cv.tradeVariant !== cv.variant && <span className="text-[12px] text-[var(--gold)]" data-testid="ctr-trade-from">Trade der Basis ({cv.tradeLabel}) – diese Variante hätte ihn nicht genommen</span>}
        <button onClick={onJournal} className="text-[12px] text-[var(--key)] underline" data-testid="ctr-journal">Im Journal markieren</button>
        <div className="ml-auto"><Seg label="Ansicht" value={layout} onChange={setLayout} testid="ctr-layout"
          options={[{ key: "alle", label: "Alle Charts" }, { key: "1m", label: "nur 1m" }, { key: "5m", label: "nur 5m" }]} /></div>
      </div>

      {layout === "alle" ? (
        <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_420px]">
          <div className="space-y-2">{big}</div>
          <div className="space-y-2">{rx}{ctx5}<FootprintLadder levels={fpLevels} title={fpBar ? `1m ${hm(Date.parse(fpBar.t))} · original je Preis` : ""} partial={false} /></div>
        </div>
      ) : layout === "1m" ? big : ctx5}

      <ReplayBar unit="Kerze" playing={pl.playing} atEnd={pl.atEnd} onPlay={pl.play} onPause={pl.pause} onStep={pl.step}
        speed={pl.speed} onSpeed={pl.setSpeed} pos={pl.idx} max={times.length - 1} onSeek={pl.seek}
        time={`${clockText(pl.clock, tz)} ${tz === "Europe/London" ? "London" : "New York"}`} posLabel={`1m-Kerze ${pl.idx + 1}/${times.length} geschlossen${live ? ` · offene Minute ${Math.floor(live.frac * 60)} s` : ""}`} track="Nur OHLC · 1m-Kerzen (keine Tick-Reihenfolge)" candleToggle probe={{ clock: pl.clock, closed: pl.idx, live }} />

      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="ctr-trail">
        <h3 className="mb-2 text-[14px] font-semibold text-[var(--fg)]">Warum eingestiegen, warum ausgestiegen</h3>
        <ol className="flex flex-wrap items-center gap-1.5 text-[13px]">
          {chain.map((s, i) => {
            const isKnown = s.at <= clock;
            return (
              <li key={`${s.kind}-${i}`} className="flex items-center gap-1.5">
                {i > 0 && <span className="text-[var(--fg-faint)]" aria-hidden>→</span>}
                <button onClick={() => { setStepSel(s.kind); seekTo(s.at); }} data-testid={`ctr-step-${i}`} data-known={isKnown}
                  className={cn("rounded-md border px-2.5 py-1", isKnown ? "border-[var(--line-2)] text-[var(--fg)]" : "border-dashed border-[var(--line)] text-[var(--fg-faint)]",
                    sel?.kind === s.kind && isKnown && "border-[var(--cyan)] bg-[var(--panel-3)]",
                    isKnown && s.result === "nicht erfüllt" && "text-[var(--red)]", isKnown && s.result === "nicht auswertbar" && "text-[var(--gold)]")}>
                  {stepLabel(s, c.levelKind)}{isKnown && s.result ? ` · ${s.result}` : ""}
                </button>
              </li>
            );
          })}
        </ol>
        {sel ? (
          <div className="mt-2 rounded-md border border-[var(--line)] bg-[var(--bg-2)] p-2 text-[13px]" data-testid="ctr-step-detail">
            <div className="text-[12px] text-[var(--fg-dim)]">{full(sel.at)} {tz === "Europe/London" ? "London" : "New York"} · Chart {sel.view}
              {sel.threshold != null && <> · Schwelle <span className="mono text-[var(--fg)]">{num(sel.threshold, 2)}</span></>}
              {sel.value != null && <> · gemessen <span className="mono text-[var(--fg)]">{num(sel.value, 2)}</span></>}</div>
            <p className="mt-0.5 text-[var(--fg)]">{sel.text}</p>
          </div>
        ) : <p className="mt-2 text-[12px] text-[var(--fg-dim)]">Schritt anklicken: springt zur Marktzeit und zeigt Schwelle und Messwert. Gestrichelte Schritte liegen nach der aktuellen Uhr und sind noch unbekannt.</p>}
        {!tr && <p className="mt-2 text-[12px] text-[var(--gold)]">Kein Trade in dieser Variante ({OUTCOME_LABEL[cv.outcome] ?? cv.outcome}) – es gibt keinen Fill.</p>}
      </section>
    </Shell>
  );
}

function stepLabel(s: OfStep, levelKind?: string): string {
  switch (s.kind) {
    case "Level": return levelKind || (s.view === "5m" ? "5m-Level" : "Level");
    case "1m-Bestätigung": return "1m schließt zurück";
    case "Delta": return "Delta";
    case "HVN": return "HVN";
    case "Heavy Absorption": return "Heavy Absorption";
    default: return s.kind;
  }
}

function toCandle(b: OfBar, i: number) {
  const buy = (b.volume + b.delta) / 2, sell = (b.volume - b.delta) / 2;
  return { bucket: i, firstIdx: i, lastIdx: i, open: b.open, high: b.high, low: b.low, close: b.close, volume: b.volume, buyVolume: buy, sellVolume: sell, trades: 0 };
}
function merge(xs: OfBar[], k: number) {
  const vol = xs.reduce((a, b) => a + b.volume, 0), d = xs.reduce((a, b) => a + b.delta, 0);
  return { bucket: k, firstIdx: k, lastIdx: k, open: xs[0].open, high: Math.max(...xs.map((b) => b.high)), low: Math.min(...xs.map((b) => b.low)), close: xs[xs.length - 1].close,
    volume: vol, buyVolume: (vol + d) / 2, sellVolume: (vol - d) / 2, trades: 0 };
}

function Shell({ onBack, children }: { onBack: () => void; children: React.ReactNode }) {
  return (
    <div className="space-y-2" data-testid="candle-trade-replay">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="ctr-back">← Zurück zum Ergebnis</button>
      {children}
    </div>
  );
}
