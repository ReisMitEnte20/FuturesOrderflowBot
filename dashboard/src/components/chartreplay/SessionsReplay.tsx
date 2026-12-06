// Backtesting → „Replay“: einen Handelstag abspielen – London, New York oder beide auf EINER Marktuhr. Bei „Beide“ steht die
// Uhr am Ende von London kurz an der Grenze (sichtbarer Übergang) und springt dann ohne Wartezeit auf den ersten echten
// New-York-Tick; in der Pause gibt es keine Kerzen, Werte oder Fills. Ohne Lauf nur Markt; mit gespeichertem
// London+New-York-Lauf dessen GESPEICHERTE Fills – Play rechnet keine Strategie neu. Keine Orders.
//
// Player: unverändert useSessionsReplay (ein Tick-Speicher, eine Uhr). Charttyp 1 Min | 5 Min ist reine Darstellung: eine
// zweite Engine auf DEMSELBEN Speicher folgt exakt der Replay-Position (followPosition) – Uhr, Tick, Play/Pause, Tempo,
// gewählter Trade und erreichte Fills bleiben beim Wechsel erhalten. 4RxV ist hier aus: die Collection-Ticks sind aus
// 1m-Kerzen generiert (Grund + Direktlink zum echten Tick-Replay werden angezeigt). DOM/BBO werden nicht angeboten (die Aufnahmen enthalten nur Trades mit Aggressor).
import { useEffect, useMemo, useRef, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { TickReplayChart, type ReplayMarker, type ReplaySlot } from "@/components/research/TickReplayChart";
import { TickReplayEngine, candleStatus, type ReplayCandle, type TickStore } from "@/lib/tickReplay";
import { tickReplayApi, sessionId, type TickReplaySession, type TickReplayMeta } from "@/lib/tickReplayApi";
import { footprint, overlayEvents, overlayReached, isoUnits, type OverlayTrade } from "@/lib/chartReplay";
import { CHART_BUCKET_UNITS, followPosition, sessionDeltaCvd, slotTemplates, transitionText, vwap, segmentOfIndex, type ChartKind } from "@/lib/sessionReplay";
import { sessionsApi, type SessionRunResult, type SessionTrade } from "@/lib/sessionsApi";
import { deDay, type SessionChoice } from "@/lib/backtestingNav";
import { useSessionsReplay } from "./useSessionsReplay";
import { FootprintLadder, RANGE_NOTE, RangeUnavailable, Seg, ServiceDown, tzFormats, tzShortOf, UNITS_PER_SEC, isOffline } from "./replayParts";
import { RecordingProvenanceBanner } from "@/components/marktdaten/RecordingProvenanceBanner";

const SPEEDS = [1, 10, 100, 500];
/** Ein Journal-Trade öffnet so viele Sekunden VOR seinem Einstieg (Play oder „Tick ›“ führt über Einstieg und Ausstieg). */
const LEAD_SEC = 15;
const nf = new Intl.NumberFormat("de-DE");
const SESS: { key: SessionChoice; label: string }[] = [{ key: "london", label: "London" }, { key: "newyork", label: "New York" }, { key: "both", label: "Beide" }];
const sessKeys = (s: SessionChoice) => (s === "both" ? ["London", "NewYork"] : [s === "london" ? "London" : "NewYork"]);
const keyOf = (s: TickReplaySession) => s.session ?? "NewYork";
const short = (m?: TickReplayMeta) => (m?.session === "NewYork" ? "New York" : m?.session || m?.label || "?");
const SRC_KEY = (jobId: string) => `chartreplay:source:${jobId}`;
const readLs = (k: string) => { try { return localStorage.getItem(k); } catch { return null; } };
const writeLs = (k: string, v: string) => { try { localStorage.setItem(k, v); } catch { /* ohne Speicher weiter */ } };
const weekday = (d: string) => new Intl.DateTimeFormat("de-DE", { weekday: "short", timeZone: "UTC" }).format(Date.parse(d + "T12:00:00Z"));
const btn = "h-[30px] px-2.5 rounded-md border border-[var(--line-2)] text-[var(--fg)] text-xs disabled:opacity-40 hover:border-[var(--cyan)] transition-colors duration-150 motion-reduce:transition-none";
const btnOn = "h-[30px] min-w-[84px] px-3 rounded-md bg-grad-brand text-[var(--bg)] text-[13px] font-semibold disabled:opacity-40";

interface MarketState { state: "loading" | "ok" | "offline"; list: TickReplaySession[]; detail?: string; reason?: string | null }

export function SessionsReplay({ runId, day, sess, chart, trade, onParams, context }: {
  runId: string | null; day: string | null; sess: SessionChoice; chart: ChartKind; trade: number | null;
  onParams: (kv: Record<string, string | null>) => void;
  /** Kopfzeile bei einem Trade-Replay (Bericht → Journal → Trade): Kontext und „Zurück zum Bericht“. */
  context?: { onBack: () => void } | null;
}) {
  const [market, setMarket] = useState<MarketState>({ state: "loading", list: [] });
  const [retry, setRetry] = useState(0);
  const [run, setRun] = useState<SessionRunResult | null>(null);
  const [runErr, setRunErr] = useState<string | null>(null);
  const [picks, setPicks] = useState<Record<string, string>>({});
  const [reload, setReload] = useState(0);
  // Charttyp und Trade-Auswahl wirken SOFORT (auch während Play); die URL wird nur nachgeführt. Eine URL-Navigation läuft als
  // nachrangige Transition und würde von den Bild-für-Bild-Updates des laufenden Replays verzögert.
  const [chartSel, setChartSel] = useState<ChartKind>(chart);
  const [tradeSel, setTradeSel] = useState<number | null>(trade);
  useEffect(() => { setChartSel(chart); }, [chart]);
  useEffect(() => { setTradeSel(trade); }, [trade]);

  useEffect(() => {
    const ac = new AbortController();
    setMarket((m) => ({ ...m, state: "loading" }));
    tickReplayApi.sessions(ac.signal)
      .then((l) => setMarket({ state: "ok", list: l.sessions, reason: l.available ? null : l.reason }))
      .catch((e) => { if (!ac.signal.aborted) setMarket({ state: "offline", list: [], detail: String(e?.message ?? e) }); });
    return () => ac.abort();
  }, [retry]);
  useEffect(() => {
    setRun(null); setRunErr(null);
    if (!runId) return;
    const ac = new AbortController();
    sessionsApi.get(runId, ac.signal).then(setRun).catch((e) => { if (!ac.signal.aborted) setRunErr(String(e?.message ?? e)); });
    return () => ac.abort();
  }, [runId, retry]);

  const wanted = sessKeys(sess);
  const byDay = useMemo(() => {
    const m = new Map<string, TickReplaySession[]>();
    for (const s of market.list) m.set(s.day, [...(m.get(s.day) ?? []), s]);
    return m;
  }, [market.list]);
  const days = useMemo(() => {
    if (runId) return run ? [...new Set(run.segments.filter((s) => wanted.includes(s.session)).map((s) => s.day))].sort() : [];
    return [...byDay.entries()]
      .filter(([, l]) => wanted.every((w) => l.some((s) => keyOf(s) === w)) && (sess !== "both" || !l.some((s) => s.selection === "conflict")))
      .map(([d]) => d).sort();
  }, [runId, run, byDay, sess]); // eslint-disable-line react-hooks/exhaustive-deps
  const focusTrade = run && tradeSel != null ? run.trades.find((t) => t.index === tradeSel) ?? null : null;
  const fallbackDay = focusTrade?.day ?? (runId ? days[0] : days[days.length - 1]) ?? null;
  const curDay = day ?? fallbackDay;
  // Gewählten Tag in die URL übernehmen: Neuladen und Direktlinks landen am selben Ort.
  useEffect(() => { if (!day && fallbackDay) onParams({ day: fallbackDay }); }, [day, fallbackDay]); // eslint-disable-line react-hooks/exhaustive-deps
  const hasDay = !!curDay && days.includes(curDay);
  const prevDay = curDay ? [...days].reverse().find((d) => d < curDay) ?? null : null;
  const nextDay = curDay ? days.find((d) => d > curDay) ?? null : null;

  // Zu ladende Sessions des Tages (in Börsenreihenfolge). Mehrere Fassungen derselben Session: bewusst wählen lassen.
  let conflict: TickReplaySession[] | null = null;
  const ids: string[] = [];
  if (hasDay && curDay) {
    if (run) {
      ids.push(...run.segments.filter((s) => s.day === curDay && wanted.includes(s.session)).sort((a, b) => a.windowStartUtc.localeCompare(b.windowStartUtc)).map((s) => s.id));
    } else {
      const l = byDay.get(curDay) ?? [];
      const chosen: TickReplaySession[] = [];
      for (const w of wanted) {
        const c = l.filter((s) => keyOf(s) === w);
        if (c.length === 1 && c[0].selection !== "conflict") chosen.push(c[0]);
        else if (c.length) {
          const pick = c.find((s) => sessionId(s) === (picks[c[0].jobId] ?? readLs(SRC_KEY(c[0].jobId))));
          if (pick) chosen.push(pick); else conflict = c;
        }
      }
      if (!conflict) ids.push(...chosen.sort((a, b) => a.windowStartUtc.localeCompare(b.windowStartUtc)).map(sessionId));
    }
  }
  const effChart: ChartKind = chartSel === "range" ? "5m" : chartSel;
  const offline = market.state === "offline" || (!!runErr && isOffline(runErr));
  const dayOnly = !hasDay && curDay ? (byDay.get(curDay) ?? []) : [];

  return (
    <div className="flex flex-col gap-3" data-testid="replay">
      {context && run && (
        <div className="fade-in flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="replay-context">
          <button onClick={context.onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]" data-testid="back-to-report">← Zurück zum Bericht</button>
          <span className="text-[14px] font-semibold text-[var(--fg)]">{run.strategyName} · {run.symbol} · {deDay(curDay)}{focusTrade ? ` · Trade #${focusTrade.index + 1}` : ""}</span>
        </div>
      )}

      <section className="flex flex-wrap items-center gap-x-6 gap-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2" data-testid="replay-select">
        <div className="flex items-center gap-1.5">
          <span className="text-[11px] text-[var(--fg-faint)]">Datum</span>
          <button className={btn} disabled={!prevDay} onClick={() => onParams({ day: prevDay, trade: null })} title={prevDay ? `Vorheriger Tag mit Aufnahme: ${deDay(prevDay)}` : undefined} aria-label="Vorheriger Tag">◀</button>
          <input type="date" value={curDay ?? ""} onChange={(e) => e.target.value && onParams({ day: e.target.value, trade: null })} data-testid="replay-day"
            className="h-[30px] rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-xs text-[var(--fg)] mono" />
          <button className={btn} disabled={!nextDay} onClick={() => onParams({ day: nextDay, trade: null })} title={nextDay ? `Nächster Tag mit Aufnahme: ${deDay(nextDay)}` : undefined} aria-label="Nächster Tag">▶</button>
        </div>
        <Seg label="Session" value={sess} options={SESS} onChange={(v) => onParams({ sess: v, trade: v === "both" ? (tradeSel == null ? null : String(tradeSel)) : null })} testid="replay-sess" />
        <Seg label="Chart" value={effChart} testid="replay-chart" onChange={(v) => { setChartSel(v); onParams({ chart: v }); }}
          options={[{ key: "1m", label: "1 Min" }, { key: "5m", label: "5 Min" }, { key: "range", label: "4RxV", disabled: true, title: RANGE_NOTE }]} />
        <RangeUnavailable reason={RANGE_NOTE} testid="replay-range-reason" />
      </section>

      {offline ? (
        <ServiceDown detail={market.detail ?? runErr ?? ""} onRetry={() => setRetry((x) => x + 1)} />
      ) : runErr ? (
        <Notice tone="gold" testid="replay-run-missing" title="Gespeicherter Lauf nicht gefunden">
          Der Lauf „{runId}“ ist nicht (mehr) gespeichert. <button className="underline text-[var(--key)]" onClick={() => onParams({ srun: null, trade: null })}>Tag ohne Lauf abspielen</button>
        </Notice>
      ) : market.state === "loading" || (runId && !run) ? (
        <p className="text-[12px] text-[var(--fg-dim)]" data-testid="replay-loading-days">Lade Handelstage …</p>
      ) : !runId && market.list.length === 0 ? (
        <Notice tone="gold" testid="replay-no-data" title="Keine Aufnahmen gefunden">
          Im konfigurierten Datenordner liegen keine Session-Aufnahmen.{market.reason ? <details className="mt-1 text-[11px] text-[var(--fg-faint)]"><summary className="cursor-pointer">Details</summary>{market.reason}</details> : null}
        </Notice>
      ) : !hasDay && curDay ? (
        <Notice tone="neutral" testid="replay-no-recording" title={`Keine Aufnahme für ${weekday(curDay)}, ${deDay(curDay)}${sess === "both" ? " (London und New York)" : sess === "london" ? " (London)" : " (New York)"}`}>
          <div className="flex flex-wrap items-center gap-2">
            {runId && <span className="text-[var(--fg-dim)]">Dieser Lauf enthält diesen Tag nicht.</span>}
            {!runId && sess === "both" && dayOnly.length > 0 && (
              dayOnly.some((s) => keyOf(s) === "London")
                ? <button className={btn} onClick={() => onParams({ sess: "london" })}>Nur London ist vorhanden – London abspielen</button>
                : <button className={btn} onClick={() => onParams({ sess: "newyork" })}>Nur New York ist vorhanden – New York abspielen</button>
            )}
            {prevDay && <button className={btn} onClick={() => onParams({ day: prevDay, trade: null })} data-testid="replay-prev-day">← {weekday(prevDay)}, {deDay(prevDay)}</button>}
            {nextDay && <button className={btn} onClick={() => onParams({ day: nextDay, trade: null })} data-testid="replay-next-day">{weekday(nextDay)}, {deDay(nextDay)} →</button>}
          </div>
        </Notice>
      ) : conflict ? (
        <Notice tone="gold" testid="source-conflict" title="Mehrere Aufnahmen dieser Session – bitte eine wählen">
          <div className="space-y-1">
            {conflict.map((s) => {
              const c = s.candidates?.find((x) => x.id === sessionId(s));
              return (
                <label key={sessionId(s)} className="flex items-center gap-2">
                  <input type="radio" name="src" onChange={() => { setPicks((p) => ({ ...p, [s.jobId]: sessionId(s) })); writeLs(SRC_KEY(s.jobId), sessionId(s)); }} />
                  <span className="text-[var(--fg)]">{s.collection}</span>
                  <span className="text-[var(--fg-dim)]">Aufnahme {c?.recordingId ?? "?"} · {nf.format(s.rows)} Trades · Drops {c?.recorderDrops ?? "unbekannt"}</span>
                </label>
              );
            })}
          </div>
        </Notice>
      ) : null}

      {!offline && ids.length > 0 && (
        <ReplayPlayer key={`${ids.join("|")}:${reload}`} ids={ids} run={run} chart={effChart} trade={tradeSel}
          onTrade={(t) => { setTradeSel(t); onParams({ trade: t == null ? null : String(t) }); }} onRetry={() => setReload((x) => x + 1)} />
      )}
    </div>
  );
}

function Notice({ tone, title, testid, children }: { tone: "gold" | "neutral"; title: string; testid?: string; children?: React.ReactNode }) {
  return (
    <div role="status" className={cn("fade-in rounded-lg border bg-[var(--panel)] p-3 space-y-1.5 text-[12px]", tone === "gold" ? "border-[var(--gold)]" : "border-[var(--line-2)]")} data-testid={testid}>
      <b className="block text-[13px] text-[var(--fg)]">{title}</b>
      {children && <div className="text-[var(--fg-dim)]">{children}</div>}
    </div>
  );
}

function ReplayPlayer({ ids, run, chart, trade, onTrade, onRetry }: {
  ids: string[]; run: SessionRunResult | null; chart: ChartKind; trade: number | null; onTrade: (t: number | null) => void; onRetry: () => void;
}) {
  const r = useSessionsReplay(ids);
  const { layout: L, store: st, eng, clock, metas } = r;
  const [fpSlot, setFpSlot] = useState<number | null>(null);
  const [focusDone, setFocusDone] = useState<string | null>(null);
  const viewRef = useRef<{ store: TickStore; bucket: number; eng: TickReplayEngine } | null>(null);
  const rowRefs = useRef<Record<number, HTMLTableRowElement | null>>({});
  const segName = (k: number) => short(metas[k]);

  // ---------------- Darstellung im gewählten Raster (folgt der Replay-Position) ----------------
  const vb = chart === "1m" ? CHART_BUCKET_UNITS["1m"] : (L?.bucketUnits ?? CHART_BUCKET_UNITS["5m"]);
  useEffect(() => { setFpSlot(null); }, [vb]);
  let view: TickReplayEngine | null = null;
  if (L && st && eng) {
    if (vb === L.bucketUnits) view = eng;
    else {
      let v = viewRef.current;
      if (!v || v.store !== st || v.bucket !== vb) { v = { store: st, bucket: vb, eng: new TickReplayEngine(st, vb) }; viewRef.current = v; }
      followPosition(v.eng, eng.p);
      view = v.eng;
    }
  }
  const templates = useMemo(() => {
    if (!L || !metas.length) return [];
    return slotTemplates(L.segs, vb, (u, k) => tzFormats(metas[k]?.timezone || "UTC").hm.format(L.baseAnchorMs + u / 10_000),
      (k) => `Pause ${segName(k - 1)} → ${segName(k)} (übersprungen)`);
  }, [L, metas, vb]); // eslint-disable-line react-hooks/exhaustive-deps
  const bucketToSlot = useMemo(() => { const m = new Map<number, number>(); templates.forEach((t, i) => t.kind === "bucket" && m.set(t.bucket, i)); return m; }, [templates]);
  const byBucket = new Map<number, ReplayCandle>();
  if (view) for (const c of view.candles()) byBucket.set(c.bucket, c);
  const exhausted = !!st && !!eng && st.loaded >= st.total && eng.p >= st.total;
  const slots: ReplaySlot[] = templates.map((t) => {
    if (t.kind === "pause") return { label: t.label, range: t.range, candle: null, status: null };
    const c = byBucket.get(t.bucket) ?? null;
    const sg = L!.segs[t.seg];
    return { label: t.label, range: t.range, candle: c, status: c ? candleStatus(c, vb, clock, sg.startUnits, sg.endUnits, exhausted) : null };
  });
  const currentSlot = view?.cur ? bucketToSlot.get(view.cur.bucket) ?? null : null;
  const delta = sessionDeltaCvd(templates.map((t, i) => ({ seg: t.seg, candle: slots[i]?.candle ?? null })));
  const fpIndex = fpSlot ?? currentSlot;
  const fpCandle = fpIndex != null ? slots[fpIndex]?.candle ?? null : null;
  const fp = fpCandle && st ? footprint(st, fpCandle.firstIdx, fpCandle.lastIdx + 1) : [];

  // ---------------- Gespeicherte Fills des Laufs (nur gezeigte Sessions) ----------------
  const idsKey = ids.join("|");
  const shownTrades = useMemo(() => (run ? run.trades.filter((t) => ids.includes(t.segmentId)) : []), [run, idsKey]); // eslint-disable-line react-hooks/exhaustive-deps
  const events = useMemo(() => {
    if (!L) return [];
    const overlay: OverlayTrade[] = shownTrades.map((t) => ({
      index: t.index, side: t.side, qty: t.qty, entryIso: t.entryTimeUtc, entryMs: Date.parse(t.entryTimeUtc), entryPrice: t.entryPrice,
      exitIso: t.exitTimeUtc, exitMs: Date.parse(t.exitTimeUtc), exitPrice: t.exitPrice, exitReason: t.exitReason, signalIso: null,
    }));
    return overlayEvents(overlay, L.baseAnchorMs);
  }, [L, shownTrades]);
  const reached = events.map((e) => !!st && !!eng && overlayReached(e, st, eng.p));
  const markers: ReplayMarker[] = [];
  if (L) events.forEach((e, i) => {
    if (!reached[i] || e.price == null) return;
    const slot = bucketToSlot.get(Math.floor(e.units / vb));
    if (slot == null) return;
    markers.push({ kind: e.kind, slot, price: e.price, side: e.side, focus: run ? e.trade === trade : undefined,
      label: `${e.kind === "entry" ? "Einstieg" : "Ausstieg"} #${e.trade + 1} ${e.price}` });
  });
  const entryReached = (idx: number) => events.some((e, i) => e.trade === idx && e.kind === "entry" && reached[i]);
  const exitReached = (idx: number) => events.some((e, i) => e.trade === idx && e.kind === "exit" && reached[i]);
  const balanceNow = run ? run.startBalance + run.trades.filter((t) => (!ids.includes(t.segmentId)
    ? t.exitTimeUtc < (run.segments.find((s) => s.id === ids[0])?.windowStartUtc ?? "") : exitReached(t.index))).reduce((a, t) => a + t.netPnL, 0) : null;

  // Journal-Trade: einmal nach dem Laden kurz VOR den Einstieg springen (Einstieg und Ausstieg folgen beim Abspielen).
  const focusTrade = run && trade != null ? shownTrades.find((t) => t.index === trade) ?? null : null;
  const focusKey = focusTrade ? `${run!.runId}:${focusTrade.index}:${idsKey}` : null;
  useEffect(() => {
    if (!focusKey || !focusTrade || !L || !st || st.loaded < st.total || focusDone === focusKey) return;
    const u = isoUnits(focusTrade.entryTimeUtc, L.baseAnchorMs);
    const seg = L.segs[ids.indexOf(focusTrade.segmentId)];
    if (u == null || !seg) return;
    r.pause();
    r.seekTime(Math.max(seg.startUnits, u - LEAD_SEC * UNITS_PER_SEC));
    setFocusDone(focusKey);
  }, [focusKey, L, st?.loaded, st?.total]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { if (trade != null) rowRefs.current[trade]?.scrollIntoView({ block: "nearest" }); }, [trade, shownTrades.length]);

  // ---------------- Uhr, aktuelle Session, Übergang ----------------
  const k = L && eng ? segmentOfIndex(L.segs, Math.max(0, eng.p - 1)) : 0;
  const tz = metas[k]?.timezone || "UTC";
  const clockMs = L ? L.baseAnchorMs + clock / 10_000 : 0;
  const fmtClock = L ? `${tzFormats(tz).full.format(clockMs)}.${String(Math.floor(clock % UNITS_PER_SEC)).padStart(7, "0").slice(0, 3)} ${tzShortOf(tz, clockMs)}` : "–";
  const trans = r.holding ?? (r.inPause ? { from: r.inPause.from, to: r.inPause.to, lastTick: r.lastTick(r.inPause.from) ?? 0, firstTick: r.firstTick(r.inPause.to) ?? 0, atWall: 0 } : null);
  const transMsg = trans ? transitionText(segName(trans.from), segName(trans.to), (trans.firstTick - trans.lastTick) / 10_000) : null;
  const ready = !!(L && st && eng && view);
  const lastIdx = eng && eng.p > 0 ? eng.p - 1 : -1;
  const lastPrice = st && lastIdx >= 0 && !trans ? st.price[lastIdx] : null;
  const segTicks = (s: number) => (L && eng ? Math.max(0, Math.min(L.segs[s].count, eng.p - L.segs[s].firstIdx)) : 0);
  const sums = (cs: ReplayCandle[]) => cs.reduce((a, c) => ({ v: a.v + c.volume, d: a.d + c.buyVolume - c.sellVolume }), { v: 0, d: 0 });
  const stateAttr = ready ? JSON.stringify({
    p: eng!.p, total: st!.total, loaded: st!.loaded, clock, clockIso: new Date(clockMs).toISOString(), seg: k, segName: segName(k), atEnd: r.atEnd,
    playing: r.playing, speed: r.speed, hold: !!r.holding, pause: !!r.inPause, transition: transMsg, bucketMin: vb / CHART_BUCKET_UNITS["1m"],
    candles: view!.candles().length, viewSum: sums(view!.candles()), baseSum: sums(eng!.candles()), markers: markers.length,
    focus: focusTrade ? { trade: focusTrade.index, markers: markers.filter((m) => m.focus).map((m) => ({ kind: m.kind, price: m.price })) } : null,
    lastTickIso: st && lastIdx >= 0 && L ? new Date(L.baseAnchorMs + st.t[lastIdx] / 10_000).toISOString() : null,
  }) : "";

  return (
    <>
      {(r.load.phase === "prepare" || r.load.phase === "load") && (
        <div className="space-y-1" data-testid="replay-loading">
          <div className="text-[12px] text-[var(--fg-dim)]">{r.load.phase === "prepare" ? "Tag wird vorbereitet …" : `Lade Ticks ${nf.format(r.load.loaded)} / ${nf.format(r.load.total)}`}</div>
          <div className="h-1 w-full overflow-hidden rounded bg-[var(--panel-3)]"><div className="h-full bg-[var(--key)]" style={{ width: r.load.total ? `${(100 * r.load.loaded) / r.load.total}%` : "8%" }} /></div>
        </div>
      )}
      {r.load.phase === "error" && (isOffline(r.load.msg ?? "")
        ? <ServiceDown detail={r.load.msg ?? ""} onRetry={onRetry} />
        : (
          <div role="alert" className="rounded-lg border border-[var(--red)] bg-[var(--panel)] p-3 space-y-1.5 text-[12px]" data-testid="replay-load-error">
            <div className="flex items-center gap-3"><b className="text-[13px] text-[var(--fg)]">Aufnahme konnte nicht geladen werden</b>
              <button onClick={onRetry} className="ml-auto h-8 rounded-md bg-grad-brand px-3 text-[12px] font-semibold text-[var(--bg)]">Erneut versuchen</button></div>
            <details className="text-[11px] text-[var(--fg-faint)]"><summary className="cursor-pointer">Technische Details</summary><div className="mt-1 font-mono">{r.load.msg}</div></details>
          </div>
        ))}

      {ready && L && st && eng && (
        <section className="fade-in rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 space-y-2" data-testid="sessions-replay" data-replay-state={stateAttr}>
          <div className="grid gap-2 xl:grid-cols-[minmax(0,1fr)_260px]">
            <TickReplayChart slots={slots} currentSlot={currentSlot} lastPrice={lastPrice} follow markers={markers} delta={delta} height={560}
              onSlotClick={(i) => setFpSlot(templates[i]?.kind === "bucket" ? i : null)} selectedSlot={fpIndex} />
            <FootprintLadder levels={fp} title={fpIndex != null && slots[fpIndex] ? slots[fpIndex].range : ""} partial={fpIndex === currentSlot && !r.atEnd && !trans} />
          </div>

          {/* Feste Steuerleiste direkt unter dem Chart: Zurück | Play/Pause | ein Schritt (Trade) | Geschwindigkeit | Zeitleiste | Marktzeit. */}
          <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--line-2)] bg-[var(--bg-2)] px-2 py-1.5" data-testid="replay-bar">
            <button className={btn} onClick={r.reset} data-testid="ln-reset" title="Zum Anfang" aria-label="Zum Anfang">⏮</button>
            {r.playing ? <button className={cn(btnOn, "w-24")} onClick={r.pause} data-testid="ln-pause">❚❚ Pause</button>
              : <button className={cn(btnOn, "w-24")} onClick={r.play} disabled={r.atEnd} data-testid="ln-play">▶ Play</button>}
            <button className={btn} onClick={r.stepTick} disabled={eng.p >= st.total} data-testid="ln-step" title="Genau einen Trade weiter">▶| 1 Trade</button>
            <div className="flex rounded-md border border-[var(--line-2)] p-0.5" role="group" aria-label="Tempo">
              {SPEEDS.map((s) => (
                <button key={s} onClick={() => r.setSpeed(s)} data-testid={`ln-speed-${s}`} aria-pressed={r.speed === s}
                  className={cn("h-7 rounded px-2 text-[12px]", r.speed === s ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{s}×</button>
              ))}
            </div>
            <input type="range" className="min-w-[180px] flex-1 accent-[var(--key)]" min={L.segs[0].startUnits} max={L.segs[L.segs.length - 1].endUnits} step={1} value={clock} onChange={(e) => r.seekTime(Number(e.target.value))} data-testid="ln-slider" aria-label="Marktuhr" />
            <div className="flex items-baseline gap-2" data-testid="ln-clock">
              <span className="mono text-[14px] font-semibold tabular-nums text-[var(--fg)]">{fmtClock}</span>
              <span className="text-[12px] text-[var(--fg-dim)]">{trans ? "Pause" : segName(k)}</span>
              <span className="mono text-[11px] tabular-nums text-[var(--fg-dim)]">{nf.format(eng.p)} / {nf.format(st.total)} Trades</span>
            </div>
          </div>
          {transMsg && (
            <div className="fade-in rounded-md border border-[var(--gold)] bg-[rgba(240,195,90,0.08)] px-3 py-1.5 text-[13px] font-semibold text-[var(--gold)]" data-testid="ln-transition" data-phase={r.holding ? "hold" : "pause"}>
              ⏭ {transMsg}
            </div>
          )}
          {r.playing && r.waiting && <div className="text-[12px] text-[var(--gold)]">Wartet auf Nachladen – kein Trade wird übersprungen.</div>}

          <div className="flex flex-wrap gap-x-6 gap-y-1 text-[11px] text-[var(--fg-dim)]" data-testid="ln-stats">
            {L.segs.map((s, i) => {
              const n = segTicks(i);
              let cvd = 0; for (let j = 0; j < templates.length; j++) if (templates[j].seg === i && slots[j].candle) cvd += slots[j].candle!.buyVolume - slots[j].candle!.sellVolume;
              return (
                <span key={s.id} data-testid={`ln-seg-${i}`}>
                  <b className="text-[var(--fg)]">{segName(i)}</b>{" "}
                  {n > 0 ? <span className="mono">VWAP {num(vwap(st, s.firstIdx, s.firstIdx + n))} · CVD {nf.format(cvd)}</span> : "noch nicht begonnen"}
                  {" "}<span className="inline-block align-middle"><RecordingProvenanceBanner recordingId={metas[i]?.recordingId} compact /></span>
                </span>
              );
            })}
            {balanceNow != null && <span data-testid="ln-balance">Konto <b className="mono text-[var(--fg)]">{money(balanceNow)}</b></span>}
            {r.atEnd && <span data-testid="ln-end">Ende der letzten Session</span>}
          </div>
        </section>
      )}

      {run && ready && (
        <section className="grid gap-3 xl:grid-cols-[minmax(0,1fr)_340px]" data-testid="ln-replay-journal">
          <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 space-y-1.5 text-[11px]">
            <b className="text-[12px] text-[var(--fg)]">Journal · {shownTrades.length} Trades</b>
            <div className="max-h-[280px] overflow-y-auto">
              <table className="w-full font-mono">
                <thead className="sticky top-0 bg-[var(--panel)]"><tr className="text-left text-[var(--fg-faint)]">{["#", "Session", "Seite", "Einstieg", "Ausstieg", "Netto"].map((h) => <th key={h} className="pr-2 font-normal">{h}</th>)}</tr></thead>
                <tbody>{shownTrades.map((t) => {
                  const inR = entryReached(t.index), outR = exitReached(t.index);
                  return (
                    <tr key={t.index} ref={(el) => { rowRefs.current[t.index] = el; }} onClick={() => onTrade(t.index)} data-testid={`ln-rj-${t.index}`} aria-selected={t.index === trade}
                      className={cn("cursor-pointer hover:bg-[var(--panel-3)]", t.index === trade && "bg-[rgba(34,184,240,0.14)] ring-1 ring-inset ring-[var(--cyan)]", inR ? "text-[var(--fg)]" : "text-[var(--fg-faint)]")}>
                      <td className="pr-2">{t.index + 1}</td><td className="pr-2">{t.sessionLabel}</td><td className="pr-2">{t.side}</td>
                      <td className="pr-2">{inR ? `${t.entryTimeUtc.slice(11, 23)} @ ${num(t.entryPrice)}` : "—"}</td>
                      <td className="pr-2">{outR ? `${t.exitTimeUtc.slice(11, 23)} @ ${num(t.exitPrice)}` : "—"}</td>
                      <td className={cn("pr-2", outR && (t.netPnL >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"))}>{outR ? money(t.netPnL) : "—"}</td>
                    </tr>);
                })}</tbody>
              </table>
            </div>
          </div>
          <TradeCard t={focusTrade} run={run} entry={focusTrade ? entryReached(focusTrade.index) : false} exit={focusTrade ? exitReached(focusTrade.index) : false} />
        </section>
      )}

      {metas.length > 0 && (
        <details className="text-[11px] text-[var(--fg-faint)]" data-testid="replay-source">
          <summary className="cursor-pointer select-none">Datenquelle</summary>
          <ul className="mt-1 space-y-0.5">
            {metas.map((m) => <li key={m.id || m.jobId}>{short(m)} {m.day}: {m.collection} · Aufnahme {m.recordingId || "?"} · Kontrakt {m.contract || "?"} · {nf.format(m.count)} Ticks · Fenster {m.windowStartUtc.slice(11, 16)}–{m.windowEndUtc.slice(11, 16)} UTC</li>)}
            <li>Kerzen an echten Zeitgrenzen der Börsenzeit; Delta = Buy − Sell, CVD und VWAP starten je Session neu. Nur Trades mit Aggressor (kein DOM/BBO).</li>
          </ul>
        </details>
      )}
    </>
  );
}

/** Gewählter Journal-Trade: Werte erst, wenn die Marktuhr sie erreicht hat. Signalgrund/Parameter nur, wenn gespeichert. */
function TradeCard({ t, run, entry, exit }: { t: SessionTrade | null; run: SessionRunResult; entry: boolean; exit: boolean }) {
  if (!t) return (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[12px] text-[var(--fg-dim)]" data-testid="trade-card">Trade im Journal anklicken – das Replay springt kurz vor den Einstieg.</div>
  );
  const row = (k: string, v: React.ReactNode) => <div className="flex gap-2"><span className="w-[92px] shrink-0 text-[var(--fg-faint)]">{k}</span><span className="text-[var(--fg)]">{v}</span></div>;
  return (
    <div className="fade-in rounded-lg border border-[var(--cyan)] bg-[var(--panel)] p-3 space-y-1 text-[12px]" data-testid="trade-card" data-trade={t.index}>
      <b className="block text-[13px] text-[var(--fg)]">Trade #{t.index + 1} · {t.side} {t.qty} · {t.sessionLabel}</b>
      {row("Einstieg", entry ? <span className="mono">{t.entryTimeUtc.slice(11, 23)} UTC @ {num(t.entryPrice)}</span> : <span className="text-[var(--fg-dim)]">noch nicht erreicht</span>)}
      {row("Ausstieg", exit ? <span className="mono">{t.exitTimeUtc.slice(11, 23)} UTC @ {num(t.exitPrice)}</span> : <span className="text-[var(--fg-dim)]">noch nicht erreicht</span>)}
      {row("Netto", exit ? <span className={t.netPnL >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}>{money(t.netPnL)}</span> : "—")}
      {row("Signalgrund", t.entryCause ? t.entryCause : <span className="text-[var(--fg-dim)]">im Lauf nicht gespeichert</span>)}
      {row("Ausstiegsgrund", exit ? (t.exitCause || t.exitReason) : "—")}
      {row("Parameter", <span className="mono">Ticks/Bar {run.request.ticksPerBar} · Delta-Schwelle {run.request.deltaThreshold}</span>)}
    </div>
  );
}
