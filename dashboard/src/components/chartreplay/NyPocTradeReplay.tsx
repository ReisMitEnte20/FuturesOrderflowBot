// Replay eines Trades von NY POC REACTION V1: eine Uhr (geschlossene 1m-Kerzen). Level = POC des NY-Fensters vom Vortag (bekannt vor der Session),
// Vortagsprofil (POC/VAH/VAL/LVN), Berührung, Struktur (bestätigte Swings), Reaktionskerze, Signal, Fill, SL, TP, Ausstieg. Entscheidungsspur
// getrennt: Auslöser (Regeln von V1) | Kontext (nur gezeigt, nie Bedingung). Alles erscheint erst zu seiner Marktzeit. Nur lesen, keine Orders.
import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { poiApi, type PoiBar, type PoiBars } from "@/lib/poiApi";
import { nypocApi, structureLabels, swings, type NyPocProfile, type NyPocTrade, type NyPocTradeView } from "@/lib/nypocApi";
import { TickReplayChart, type ReplayMarker, type ReplayOverlay, type ReplaySlot, type ReplayZone } from "@/components/research/TickReplayChart";
import { FootprintLadder, REAL_4RXV_LINK, tzFormats } from "./replayParts";
import { ReplayBar } from "./ReplayBar";
import { useReplayPlayer } from "./useReplayPlayer";
import { useReplayPrefs } from "@/lib/replayPrefs";
import { liveCandle, inferGrid, clockText } from "@/lib/candleAnim";

const MIN = 60_000;
const POC = "#22b8f0", VA = "#6b8399", LVN = "#c08cff", VWAP = "#b28be0", STOP = "#f0566a", TARGET = "#3cf0a0", RX = "#f0c35a", SWING = "#a9c3cf";
/** Schritte, die V1 entscheiden (Regeln). Alles andere aus der Detektor-Spur ist Kontext. */
const TRIGGER_KINDS = new Set(["Level", "Annäherung", "Berührung", "Rückeroberung", "Durchbruch", "Rücktest", "Trigger", "Signal"]);

interface Step { key: string; kind: string; at: number; text: string; result: string | null; value?: number | null; threshold?: number | null }

export function NyPocTradeReplay({ runId, rid, onBack, onTrade }: { runId: string; rid: number; onBack: () => void; onTrade: (rid: number) => void }) {
  const [tv, setTv] = useState<NyPocTradeView | null>(null);
  const [bars, setBars] = useState<PoiBars | null>(null);
  const [list, setList] = useState<NyPocTrade[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const [pick, setPick] = useState<number | null>(null);
  const [stepSel, setStepSel] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setErr(null); setTv(null); setBars(null);
    nypocApi.trade(runId, rid, ac.signal).then((t) => { setTv(t); return poiApi.bars(t.reaction.session, t.reaction.day, ac.signal).then(setBars); })
      .catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    nypocApi.run(runId, ac.signal).then((r) => setList([...r.trades].sort((a, b) => a.entryUtc.localeCompare(b.entryUtc)))).catch(() => setList([]));
    return () => ac.abort();
  }, [runId, rid]);

  const rx = tv?.reaction;
  const tr = tv?.trade ?? null;
  const tz = rx?.session === "London" ? "Europe/London" : "America/New_York";
  const tzName = tz === "Europe/London" ? "London" : "New York";
  const f = tzFormats(tz);
  const hm = (ms: number) => f.hm.format(ms);
  const full = (ms: number) => f.full.format(ms);
  const times = useMemo(() => (bars ? bars.bars.map((b) => Date.parse(b.t) + MIN) : null), [bars]);
  // Start: Trade vollständig sichtbar (Uhr kurz nach dem Ausstieg); „ab Berührung“ spult zurück.
  const startIdx = useMemo(() => {
    if (!bars || !rx) return 0;
    const end = tr ? Date.parse(tr.exitUtc) + 3 * MIN : Date.parse(rx.decidedAt) + 5 * MIN;
    const i = bars.bars.findIndex((b) => Date.parse(b.t) + MIN >= end);
    return i < 0 ? bars.bars.length - 1 : i;
  }, [bars, rx, tr]);
  const pl = useReplayPlayer(times, startIdx);
  // Offene Minute: nur Darstellung (lib/candleAnim) – Strategie, Marker, Kennzahlen bleiben an der letzten GESCHLOSSENEN Kerze.
  const { anim } = useReplayPrefs();
  const grid = useMemo(() => inferGrid(bars?.bars ?? []), [bars]);
  const live = useMemo(() => liveCandle(bars?.bars ?? [], pl.idx, pl.clock, anim, grid), [bars, pl.idx, pl.clock, anim, grid]);
  const clock = times ? times[pl.idx] : 0;
  const sw = useMemo(() => structureLabels(swings(bars?.bars ?? [], 2)), [bars]);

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
  if (!tv || !rx || !bars || !times) return <Shell onBack={onBack}><div className="h-[560px] animate-pulse rounded-lg bg-[var(--panel)]" /></Shell>;

  const prof = tv.profile;
  const hit = rx.hits.find((h) => h.type === "ny-poc") ?? rx.hits[0];
  const long = rx.direction === "Long";
  const known = (ms: number) => ms <= clock;
  const slotOf = (iso: string) => Math.max(0, bars.bars.findIndex((b) => Date.parse(b.t) <= Date.parse(iso) && Date.parse(iso) < Date.parse(b.t) + MIN));
  const slot5Of = (ms: number) => Math.max(0, five.findIndex((g) => g.start <= ms && ms < g.start + 5 * MIN));
  const sigIdx = slotOf(rx.signalBarOpen);
  const touchAt = Date.parse(hit.firstEventUtc);
  const touchIdx = slotOf(hit.firstEventUtc);
  const decided = known(Date.parse(rx.decidedAt));
  const entered = !!tr && known(Date.parse(tr.entryUtc)), exited = !!tr && known(Date.parse(tr.exitUtc));

  const levels = [
    { price: hit.price, label: `prev NY-POC ${num(hit.price, 2)}`, color: POC },
    ...(prof?.vah != null ? [{ price: prof.vah, label: "VAH", color: VA, dashed: true }] : []),
    ...(prof?.val != null ? [{ price: prof.val, label: "VAL", color: VA, dashed: true }] : []),
    ...(entered && tr ? [{ price: tr.initialStop, label: `SL ${num(tr.initialStop, 2)}`, color: STOP, dashed: true }] : []),
    ...(entered && tr?.target != null ? [{ price: tr.target, label: `TP 2R ${num(tr.target, 2)}`, color: TARGET, dashed: true }] : []),
  ];
  const zones: ReplayZone[] = [
    ...(prof?.lvn ?? []).map((z) => ({ fromSlot: 0, low: z.low, high: z.high + 0.25, color: LVN })),
    ...(decided ? [{ fromSlot: sigIdx, toSlot: sigIdx, low: rx.barLow, high: rx.barHigh, color: RX }] : []),
  ];
  const overlays: ReplayOverlay[] = [{ name: "VWAP", color: VWAP, data: bars.bars.map((b, i) => (i <= pl.idx ? b.vwap : null)), width: 1.2, dashed: true }];
  const swingsKnown = sw.filter((s) => s.knownIdx <= pl.idx);
  const markers1: ReplayMarker[] = [
    ...swingsKnown.map((s, i) => ({ kind: "step" as const, color: SWING, slot: s.idx, price: s.price, side: rx.direction, label: s.label, focus: i >= swingsKnown.length - 4 ? undefined : false })),
    ...(known(touchAt + MIN) ? [{ kind: "step" as const, color: POC, slot: touchIdx, price: hit.price, side: rx.direction, label: "Berührung", focus: true }] : []),
    ...(decided ? [{ kind: "signal" as const, slot: sigIdx, price: rx.barClose, side: rx.direction, label: `Signal ${num(rx.barClose, 2)}`, focus: true }] : []),
    ...(entered && tr ? [{ kind: "entry" as const, slot: slotOf(tr.entryUtc), price: tr.entry, side: rx.direction, label: `Fill ${num(tr.entry, 2)}`, focus: true }] : []),
    ...(exited && tr ? [{ kind: "exit" as const, slot: slotOf(tr.exitUtc), price: tr.exit, side: rx.direction, label: `${exitShort(tr.exitReason)} ${num(tr.exit, 2)}`, focus: true }] : []),
  ];
  const markers5: ReplayMarker[] = [
    ...(entered && tr ? [{ kind: "entry" as const, slot: slot5Of(Date.parse(tr.entryUtc)), price: tr.entry, side: rx.direction, label: "Fill" }] : []),
    ...(exited && tr ? [{ kind: "exit" as const, slot: slot5Of(Date.parse(tr.exitUtc)), price: tr.exit, side: rx.direction, label: "Exit" }] : []),
  ];
  const fpIdx = pick != null && pick <= pl.idx ? pick : pl.idx;
  const fpBar = bars.bars[fpIdx];
  const fpLevels = fpBar ? [...fpBar.rows].map(([p, bid, ask]) => ({ price: p, bid, ask, trades: 0 })).sort((a, b) => b.price - a.price) : [];

  // Entscheidungsspur – Auslöser (V1-Regeln) und Kontext getrennt.
  const steps = rx.steps.map((s, i) => ({ key: `s${i}`, kind: s.kind, at: Date.parse(s.time), text: s.text, result: s.result, value: s.value, threshold: s.threshold }));
  const trig: Step[] = [
    ...steps.filter((s) => TRIGGER_KINDS.has(s.kind)),
    ...(tr ? [
      { key: "entry", kind: "Einstieg", at: Date.parse(tr.entryUtc), result: null, value: tr.entry,
        text: `Fill ${num(tr.entry, 2)} = Open der nächsten 1m-Kerze ${long ? "+" : "−"} ${num(tv.slippage, 0)} Tick. SL ${num(tr.initialStop, 2)} (struktureller Ungültigkeitspunkt), R = ${num(tr.rPoints, 2)} Pkt, TP ${num(tr.target, 2)} (${num(tv.rMultiple, 0)}R). Geplantes Risiko ${money(tr.plannedRisk)} USD.` },
      { key: "exit", kind: "Ausstieg", at: Date.parse(tr.exitUtc), result: null, value: tr.exit,
        text: `${exitLong(tr.exitReason)}${tr.ambiguous ? " (Kerze berührte SL und TP – SL gewertet)" : ""} bei ${num(tr.exit, 2)} · Netto ${money(tr.net)} · MAE ${num(tr.maePoints, 2)} / MFE ${num(tr.mfePoints, 2)} Pkt.` },
    ] : []),
  ];
  const sigBar = bars.bars[sigIdx];
  const lastStruct = [...sw].filter((s) => s.knownIdx <= sigIdx).slice(-2);
  const lvnNear = (prof?.lvn ?? []).find((z) => hit.price >= z.low - 5 && hit.price <= z.high + 5);
  const ctx: Step[] = [
    ...steps.filter((s) => !TRIGGER_KINDS.has(s.kind)),
    { key: "cvd", kind: "CVD", at: Date.parse(rx.decidedAt), result: sigBar ? ((long ? sigBar.cvd > 0 : sigBar.cvd < 0) ? "in Richtung" : "gegen Richtung") : null, value: sigBar?.cvd ?? null,
      text: sigBar ? `Session-CVD am Schluss der Triggerkerze ${num(sigBar.cvd, 0)} (aus Original-1m-Footprint).` : "kein Footprint" },
    { key: "struct", kind: "Struktur", at: Date.parse(rx.decidedAt), result: lastStruct.map((s) => s.label).join(" · ") || "–",
      text: lastStruct.length ? `Letzte bestätigte Swings vor dem Signal (je 2 Kerzen links/rechts): ${lastStruct.map((s) => `${s.label} ${num(s.price, 2)} (${hm(Date.parse(bars.bars[s.idx].t))})`).join(", ")}.` : "Noch kein bestätigter Swing in der Session." },
    { key: "lvn", kind: "LVN", at: prof?.endUtc ? Date.parse(prof.endUtc) : touchAt, result: lvnNear ? "nahe" : prof?.lvn.length ? "nicht nahe" : "keine",
      text: prof ? (prof.lvn.length ? `LVN im Vortagsprofil (Raster ${num(prof.grid, 2)}): ${prof.lvn.map((z) => `${num(z.low, 0)}–${num(z.high, 0)}`).join(", ")}${lvnNear ? " – eine liegt innerhalb 5 Pkt um den POC." : "."}` : "Vortagsprofil ohne LVN nach Regel (≤ 25 % Spitze, ≥ 2 Zeilen, Volumen ober- und unterhalb).") : "Kein Vortagsprofil." },
    { key: "hvn", kind: "HVN", at: touchAt, result: "nicht gezeigt", text: "HVN-Zonen werden nicht eingeblendet: der laufende HVN-Nachbau ist nicht gegen ATAS geprüft (in V1 ohnehin nicht handelbar)." },
  ];
  const all = [...trig, ...ctx];
  const sel = all.find((s) => s.key === stepSel && s.at <= clock) ?? null;
  const seekTo = (at: number) => { const i = times.findIndex((t) => t >= at); pl.seek(i < 0 ? times.length - 1 : i); };
  const pos = list.findIndex((t) => t.reactionId === rid);
  const prev = pos > 0 ? list[pos - 1] : null, next = pos >= 0 && pos < list.length - 1 ? list[pos + 1] : null;

  return (
    <Shell onBack={onBack}>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[13px]" data-testid="nypoc-replay-head">
        <b className={long ? "text-[var(--key)]" : "text-[var(--red)]"}>{rx.direction}</b>
        <b className="text-[var(--fg)]">Setup {rx.setup} {rx.setup === "A" ? "Rücksetzer" : "Durchbruch"} · {rx.session === "NewYork" ? "New York" : "London"} {rx.day.split("-").reverse().join(".")}</b>
        <span className="text-[var(--fg-dim)]">prev NY-POC {num(hit.price, 2)}{prof ? ` · NY ${prof.day.split("-").reverse().join(".")}` : ""}</span>
        {tr ? <span className="mono">{exitShort(tr.exitReason)} · <span className={tr.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(tr.net)}</span> · {num(((tr.exit - tr.entry) * (long ? 1 : -1)) / (tr.rPoints || 1), 2)} R</span>
          : <span className="text-[var(--gold)]">kein Trade: {tv.skip ?? "–"}</span>}
        {tv.riskTrade && <span className="mono text-[var(--gold)]">Szenario {tv.riskTrade.qty} MNQ · {money(tv.riskTrade.net)}</span>}
        <span className="ml-auto flex items-center gap-1.5">
          <button onClick={() => seekTo(touchAt - 5 * MIN)} className="h-7 rounded-md border border-[var(--cyan)] px-2.5 text-[12px] text-[var(--cyan)]" data-testid="nypoc-from-touch">▶ ab Berührung</button>
          <button disabled={!prev} onClick={() => prev && onTrade(prev.reactionId)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px] text-[var(--fg)] disabled:opacity-40" aria-label="vorheriger Trade">◀</button>
          <span className="mono text-[11px] text-[var(--fg-dim)]">{pos >= 0 ? `${pos + 1}/${list.length}` : ""}</span>
          <button disabled={!next} onClick={() => next && onTrade(next.reactionId)} className="h-7 rounded-md border border-[var(--line-2)] px-2 text-[12px] text-[var(--fg)] disabled:opacity-40" aria-label="nächster Trade">▶</button>
        </span>
      </div>

      <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_380px]">
        <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="nypoc-1m">
          <div className="mb-1 flex flex-wrap items-baseline gap-x-3 text-[12px]"><b className="text-[var(--fg)]">1m</b>
            <span style={{ color: POC }}>— prev NY-POC</span><span style={{ color: VA }}>┄ VAH/VAL</span><span style={{ color: LVN }}>■ LVN</span>
            <span style={{ color: VWAP }}>┄ VWAP</span><span style={{ color: RX }}>■ Triggerkerze</span><span style={{ color: SWING }}>● Swings</span></div>
          <TickReplayChart slots={slots1} currentSlot={live ? live.i : pl.idx} lastPrice={live ? live.ohlc.close : bars.bars[pl.idx]?.close ?? null} follow height={520}
            markers={markers1} delta={delta1} levels={levels} zones={zones} overlays={overlays} onSlotClick={(s) => setPick(s)} selectedSlot={pick} />
        </div>
        <div className="space-y-2">
          <ProfilePanel prof={prof} price={bars.bars[pl.idx]?.close ?? null} tr={entered ? tr : null} />
          <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="nypoc-5m">
            <div className="mb-1 text-[12px]"><b className="text-[var(--fg)]">5m</b> <span className="text-[var(--fg-dim)]">aus geschlossenen 1m-Kerzen</span></div>
            <TickReplayChart slots={slots5} currentSlot={slot5Of(clock - 1)} lastPrice={bars.bars[pl.idx]?.close ?? null} follow height={200}
              markers={markers5} levels={[{ price: hit.price, label: "POC", color: POC }]} />
          </div>
        </div>
      </div>

      <ReplayBar unit="Kerze" playing={pl.playing} atEnd={pl.atEnd} onPlay={pl.play} onPause={pl.pause} onStep={pl.step}
        speed={pl.speed} onSpeed={pl.setSpeed} pos={pl.idx} max={times.length - 1} onSeek={pl.seek}
        time={`${clockText(pl.clock, tz)} ${tzName}`} posLabel={`1m-Kerze ${pl.idx + 1}/${times.length} geschlossen${live ? ` · offene Minute ${Math.floor(live.frac * 60)} s` : ""}`} track="Nur OHLC · 1m-Kerzen (keine Tick-Reihenfolge)" candleToggle probe={{ clock: pl.clock, closed: pl.idx, live }} />

      <div className="grid gap-2 xl:grid-cols-[minmax(0,1.2fr)_minmax(0,1fr)_320px]">
        <Trail title="Auslöser · V1-Regeln" steps={trig} clock={clock} sel={sel} onPick={(s) => { setStepSel(s.key); seekTo(s.at); }} testid="nypoc-trigger" accent="var(--cyan)" />
        <Trail title="Kontext · nie Bedingung" steps={ctx} clock={clock} sel={sel} onPick={(s) => { setStepSel(s.key); seekTo(s.at); }} testid="nypoc-context" accent="var(--fg-faint)" />
        <div className="space-y-2">
          <div className="rounded-lg border border-dashed border-[var(--gold)] bg-[var(--panel)] p-2 text-[12px]" data-testid="nypoc-4rxv" data-available="false">
            <b className="text-[var(--fg)]">4RxV · nicht verfügbar</b>
            <p className="mt-0.5 text-[var(--fg-dim)]">Historie hat Footprint je Minute, aber keine Trade-Reihenfolge. Echte Ticks (London 03.12.) haben kein NY-POC-Level – NY-Profil 02.12. fehlt.</p>
            <Link to={REAL_4RXV_LINK} className="text-[var(--key)] underline">Echte Ticks 4RxV / 1m / 5m →</Link>
          </div>
          <FootprintLadder levels={fpLevels} title={fpBar ? `1m ${hm(Date.parse(fpBar.t))} · Footprint` : ""} partial={false} />
        </div>
      </div>
      {sel && (
        <div className="fade-in rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] p-2 text-[13px]" data-testid="nypoc-step-detail">
          <div className="text-[12px] text-[var(--fg-dim)]">{full(sel.at)} {tzName}{sel.threshold != null && <> · Schwelle <span className="mono text-[var(--fg)]">{num(sel.threshold, 2)}</span></>}
            {sel.value != null && <> · Wert <span className="mono text-[var(--fg)]">{num(sel.value, 2)}</span></>}</div>
          <p className="mt-0.5 text-[var(--fg)]">{sel.text}</p>
        </div>
      )}
    </Shell>
  );
}

function Trail({ title, steps, clock, sel, onPick, testid, accent }: { title: string; steps: Step[]; clock: number; sel: Step | null; onPick: (s: Step) => void; testid: string; accent: string }) {
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid={testid} style={{ borderTopColor: accent, borderTopWidth: 2 }}>
      <h3 className="mb-1.5 text-[12px] font-semibold text-[var(--fg)]">{title}</h3>
      <ol className="space-y-1">
        {steps.map((s) => {
          const k = s.at <= clock;
          const bad = s.result === "nicht erfüllt" || s.result === "gegen Richtung", na = s.result === "nicht auswertbar" || s.result === "nicht gezeigt";
          return (
            <li key={s.key}>
              <button onClick={() => onPick(s)} data-known={k}
                className={cn("flex w-full items-baseline gap-2 rounded px-1.5 py-0.5 text-left text-[12px] transition-colors hover:bg-[var(--panel-3)]",
                  sel?.key === s.key && "bg-[var(--panel-3)] ring-1 ring-[var(--cyan)]", !k && "opacity-45")}>
                <span className="w-[92px] shrink-0 text-[var(--fg)]">{s.kind}</span>
                <span className={cn("truncate", !k ? "text-[var(--fg-faint)]" : bad ? "text-[var(--red)]" : na ? "text-[var(--gold)]" : s.result ? "text-[var(--key)]" : "text-[var(--fg-dim)]")}>
                  {k ? s.result ?? short(s.text) : "noch unbekannt"}</span>
              </button>
            </li>
          );
        })}
      </ol>
    </section>
  );
}

/** Vortagsprofil (NY-Fenster, Raster 1 Pkt) als Balken: POC, Value Area, LVN; aktueller Preis und SL/TP ab dem Fill. */
function ProfilePanel({ prof, price, tr }: { prof: NyPocProfile | null; price: number | null; tr: NyPocTrade | null }) {
  if (!prof) return <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[12px] text-[var(--fg-dim)]">Kein Vortagsprofil.</div>;
  const rows = prof.rows;
  const lo = rows[0]?.[0] ?? 0, hi = rows[rows.length - 1]?.[0] ?? 1;
  const vmax = Math.max(1, ...rows.map((r) => r[1]));
  const H = 260, W = 360, L = 52;
  const y = (p: number) => Math.min(H - 4, Math.max(4, H - 6 - ((p - lo) / Math.max(1, hi - lo)) * (H - 12)));
  const rh = Math.max(1, (H - 12) / Math.max(1, rows.length));
  const inLvn = (p: number) => prof.lvn.some((z) => p >= z.low && p <= z.high);
  const lines: [number | null | undefined, string, string][] = [[prof.poc, "POC", POC], [prof.vah, "VAH", VA], [prof.val, "VAL", VA], [price, "jetzt", "#eefcf6"],
    ...(tr ? [[tr.initialStop, "SL", STOP], [tr.target, "TP", TARGET]] as [number | null, string, string][] : [])];
  return (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="nypoc-profile">
      <div className="mb-1 text-[12px]"><b className="text-[var(--fg)]">Vortagsprofil NY {prof.day.split("-").reverse().join(".")}</b> <span className="text-[var(--fg-dim)]">09:30–12:00 ET · {num(prof.total, 0)} Kontrakte</span></div>
      <svg viewBox={`0 0 ${W} ${H}`} className="w-full" role="img" aria-label="Volumenprofil des vorherigen NY-Fensters">
        {rows.map(([p, v]) => (
          <rect key={p} x={L} y={y(p) - rh / 2} width={((W - L - 4) * v) / vmax} height={Math.max(0.8, rh - 0.4)}
            fill={p === prof.poc || (prof.poc != null && Math.floor(prof.poc) === p) ? POC : inLvn(p) ? LVN : prof.val != null && prof.vah != null && p >= Math.floor(prof.val) && p <= prof.vah ? "rgba(34,184,240,0.45)" : "rgba(169,195,207,0.28)"} />
        ))}
        {lines.filter(([p]) => p != null).map(([p, l, c]) => (
          <g key={l}><line x1={L} x2={W} y1={y(p!)} y2={y(p!)} stroke={c} strokeWidth={1} strokeDasharray={l === "POC" ? undefined : "3 3"} />
            <text x={L - 4} y={y(p!) + 3} textAnchor="end" fontSize={9} fill={c}>{l} {num(p!, 0)}</text></g>
        ))}
      </svg>
    </div>
  );
}

const exitShort = (r: string) => (r === "TakeProfit" ? "TP" : r === "StopLoss" ? "SL" : "Close");
const exitLong = (r: string) => (r === "TakeProfit" ? "Ziel 2R erreicht" : r === "StopLoss" ? "Stop ausgelöst" : "Close-Out vor Sessionende");
const short = (t: string) => (t.length > 70 ? `${t.slice(0, 68)}…` : t);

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
    <div className="space-y-2" data-testid="nypoc-trade-replay">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="nypoc-replay-back">← Zurück zum Ergebnis</button>
      {children}
    </div>
  );
}
