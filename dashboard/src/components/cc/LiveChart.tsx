// Kommandozentrale – Live-Chart aus echten Ticks (gemeinsamer SSE-Stream).
// Empfang (marketStream) und Zeichnen sind getrennt: gezeichnet wird per requestAnimationFrame nur bei neuer Modellversion,
// bei hoher Tickrate werden mehrere Nachrichten in einem Bild zusammengefasst – berechnet wird jeder Trade.
import { useEffect, useMemo, useRef, useState } from "react";
import { Link } from "react-router";
import {
  CandlestickSeries, ColorType, CrosshairMode, HistogramSeries, LineSeries, LineStyle, createChart, createSeriesMarkers,
  type IChartApi, type ISeriesApi, type ISeriesMarkersPluginApi, type Logical, type SeriesMarker, type Time, type UTCTimestamp,
} from "lightweight-charts";
import { Expand, ExternalLink, Minimize, Undo2 } from "lucide-react";
import type { ChartLevel, Decision } from "@/lib/ccApi";
import { aggregateBars, TIMEFRAMES, tfSeconds, type CBar, type TimeframeId } from "@/lib/cc/bars";
import { selectLevels, type LevelCategory } from "@/lib/cc/levels";
import { marketStream, useMarketStream, type StreamInfo } from "@/lib/cc/marketStream";
import { fmtAge } from "@/lib/cc/stale";
import { fmtInt, fmtPrice, fmtTime } from "@/lib/cc/format";
import { useCc } from "@/lib/cc/store";
import { cn } from "@/lib/utils";
import { LevelsPrimitive } from "./levelsPrimitive";
import { FlashNum, useNow } from "./ui";

const UP = "#26c79a", DOWN = "#f0566a";
const TF_KEY = "cc.chart.tf", CAT_KEY = "cc.chart.cats";

function barsFor(tf: TimeframeId): CBar[] {
  if (tf === "range") return marketStream.range.bars;
  if (tf === "4rxv") return marketStream.rxv.bars;
  const all = marketStream.minute.all();
  const s = tfSeconds(tf)!;
  return s === 60 ? all : aggregateBars(all, s);
}

const hm = new Intl.DateTimeFormat("de-DE", { hour: "2-digit", minute: "2-digit" });
const hms = new Intl.DateTimeFormat("de-DE", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
const dm = new Intl.DateTimeFormat("de-DE", { day: "2-digit", month: "2-digit" });

interface SyncState { epoch: number; tf: TimeframeId; len: number; firstT: number | null; times: number[]; startMs: number[]; real: Map<number, number>; cd: number[] }

export interface LiveChartProps {
  strategyId: string | null;
  levels: ChartLevel[];
  decisions?: Decision[];
  className?: string;
  /** schlanke Kopfzeile (Übersicht) */
  compact?: boolean;
  popout?: boolean;
}

export function LiveChart({ strategyId, levels, decisions, className, compact, popout }: LiveChartProps) {
  const info = useMarketStream();
  const wrapRef = useRef<HTMLDivElement>(null);
  const hostRef = useRef<HTMLDivElement>(null);
  const chartRef = useRef<IChartApi | null>(null);
  const seriesRef = useRef<{ candle: ISeriesApi<"Candlestick">; vol: ISeriesApi<"Histogram">; delta: ISeriesApi<"Histogram">; cd: ISeriesApi<"Line">; markers: ISeriesMarkersPluginApi<Time> } | null>(null);
  const primRef = useRef<LevelsPrimitive | null>(null);
  const syncRef = useRef<SyncState>({ epoch: -1, tf: "1m", len: 0, firstT: null, times: [], startMs: [], real: new Map(), cd: [] });
  const [tf, setTf] = useState<TimeframeId>(() => (localStorage.getItem(TF_KEY) as TimeframeId) || "1m");
  const [cats, setCats] = useState<Set<LevelCategory>>(() => {
    try { const v = JSON.parse(localStorage.getItem(CAT_KEY) ?? "null"); if (Array.isArray(v)) return new Set(v); } catch { /* Standard */ }
    return new Set<LevelCategory>(["decision"]);
  });
  const [following, setFollowing] = useState(true);
  const [hover, setHover] = useState<CBar | null>(null);
  const [lastBar, setLastBar] = useState<CBar | null>(null);
  const [barCount, setBarCount] = useState(0);
  const [fullscreen, setFullscreen] = useState(false);
  const [paneTops, setPaneTops] = useState<number[]>([]);
  const tfRef = useRef(tf);
  tfRef.current = tf;
  const decRef = useRef(decisions);
  decRef.current = decisions;
  const sidRef = useRef(strategyId);
  sidRef.current = strategyId;
  const jump = useCc((s) => s.jump);

  const shown = useMemo(() => selectLevels(levels, strategyId, cats), [levels, strategyId, cats]);

  // ---------------------------------------------------------------- Chart anlegen (einmal)
  useEffect(() => {
    const host = hostRef.current!;
    const real = () => syncRef.current.real;
    const toMs = (t: Time) => real().get(t as number) ?? (t as number) * 1000;
    const chart = createChart(host, {
      autoSize: true,
      layout: { background: { type: ColorType.Solid, color: "transparent" }, textColor: "#8ea3b8", fontFamily: "JetBrains Mono, monospace", fontSize: 10.5, attributionLogo: false, panes: { separatorColor: "#18273d", separatorHoverColor: "#22354f", enableResize: true } },
      grid: { vertLines: { color: "rgba(34, 53, 79, 0.35)" }, horzLines: { color: "rgba(34, 53, 79, 0.35)" } },
      crosshair: { mode: CrosshairMode.Normal, vertLine: { color: "#4a6380", labelBackgroundColor: "#22354f", style: LineStyle.Dashed }, horzLine: { color: "#4a6380", labelBackgroundColor: "#22354f", style: LineStyle.Dashed } },
      rightPriceScale: { borderColor: "#18273d", scaleMargins: { top: 0.08, bottom: 0.08 } },
      timeScale: {
        borderColor: "#18273d", rightOffset: 6, barSpacing: 7, minBarSpacing: 0.5, timeVisible: true, secondsVisible: false, shiftVisibleRangeOnNewBar: true,
        tickMarkFormatter: (t: Time, type: number) => { const ms = toMs(t); return type <= 2 ? dm.format(ms) : type === 4 ? hms.format(ms) : hm.format(ms); },
      },
      localization: { locale: "de-DE", timeFormatter: (t: Time) => `${dm.format(toMs(t))} ${hms.format(toMs(t))}` },
    });
    const candle = chart.addSeries(CandlestickSeries, { upColor: UP, downColor: DOWN, wickUpColor: UP, wickDownColor: DOWN, borderVisible: false, priceFormat: { type: "custom", minMove: 0.25, formatter: (p: number) => p.toFixed(2).replace(".", ",") }, priceLineColor: "#4a6380", priceLineStyle: LineStyle.Dotted });
    const vol = chart.addSeries(HistogramSeries, { priceScaleId: "vol", priceFormat: { type: "volume" }, lastValueVisible: false, priceLineVisible: false });
    chart.priceScale("vol").applyOptions({ scaleMargins: { top: 0.82, bottom: 0 } });
    const intFmt = { type: "custom" as const, minMove: 1, formatter: (v: number) => Math.round(v).toLocaleString("de-DE") };
    const delta = chart.addSeries(HistogramSeries, { priceFormat: intFmt, lastValueVisible: true, priceLineVisible: false, base: 0 }, 1);
    const cd = chart.addSeries(LineSeries, { color: "#2fd3c6", lineWidth: 1, priceFormat: intFmt, lastValueVisible: true, priceLineVisible: false, crosshairMarkerRadius: 3 }, 2);
    const markers = createSeriesMarkers(candle, []);
    const prim = new LevelsPrimitive();
    candle.attachPrimitive(prim);
    chartRef.current = chart;
    seriesRef.current = { candle, vol, delta, cd, markers };
    primRef.current = prim;

    const layoutPanes = () => {
      const panes = chart.panes();
      // Verhältnis Preis : Delta : kum. Delta
      if (panes[0]) panes[0].setStretchFactor(6);
      if (panes[1]) panes[1].setStretchFactor(1.3);
      if (panes[2]) panes[2].setStretchFactor(1);
      requestAnimationFrame(() => {
        const tops: number[] = [];
        let y = 0;
        for (const p of chart.panes()) { tops.push(y); y += p.getHeight() + 1; }
        setPaneTops(tops);
      });
    };
    layoutPanes();
    const ro = new ResizeObserver(() => layoutPanes());
    ro.observe(host);

    chart.timeScale().subscribeVisibleLogicalRangeChange((r) => {
      if (!r) return;
      const len = syncRef.current.len;
      setFollowing(r.to >= len - 2);
    });
    chart.subscribeCrosshairMove((p) => {
      if (p.logical == null || p.point == null) { setHover(null); return; }
      const bars = barsFor(tfRef.current);
      const i = Math.round(p.logical as number);
      setHover(i >= 0 && i < bars.length ? { ...bars[i] } : null);
    });

    // ---------------------------------------------------------------- Zeichnen per rAF
    let raf = 0, lastVersion = -1, lastLevelsDraw = 0;
    const frame = () => {
      raf = requestAnimationFrame(frame);
      const now = performance.now();
      if (marketStream.version !== lastVersion) {
        lastVersion = marketStream.version;
        sync();
      } else if (now - lastLevelsDraw > 1000) {
        lastLevelsDraw = now;
        prim.update(); // Sprungmarkierung ausblenden
      }
    };
    raf = requestAnimationFrame(frame);

    return () => {
      cancelAnimationFrame(raf);
      ro.disconnect();
      chart.remove();
      chartRef.current = null;
      seriesRef.current = null;
      primRef.current = null;
      syncRef.current = { epoch: -1, tf: "1m", len: 0, firstT: null, times: [], startMs: [], real: new Map(), cd: [] };
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // ---------------------------------------------------------------- Daten → Serien
  function point(b: CBar, t: number, cdv: number) {
    const time = t as UTCTimestamp;
    return {
      candle: { time, open: b.o, high: b.h, low: b.l, close: b.c },
      vol: { time, value: b.v, color: b.c >= b.o ? "rgba(38, 199, 154, 0.28)" : "rgba(240, 86, 106, 0.28)" },
      delta: b.d == null ? { time } : { time, value: b.d, color: b.d >= 0 ? "rgba(38, 199, 154, 0.75)" : "rgba(240, 86, 106, 0.75)" },
      cd: { time, value: cdv },
    };
  }

  function sync() {
    const S = seriesRef.current, prim = primRef.current;
    if (!S || !prim) return;
    const st = syncRef.current;
    const curTf = tfRef.current;
    const bars = barsFor(curTf);
    const full = st.epoch !== marketStream.epoch || st.tf !== curTf || bars.length < st.len || (bars.length > 0 && st.firstT !== bars[0].t) || st.len === 0;
    if (full) {
      const times: number[] = [], startMs: number[] = [], cdArr: number[] = [];
      const real = new Map<number, number>();
      let prev = -Infinity, cum = 0;
      const C = [], V = [], D = [], L = [];
      for (const b of bars) {
        const t = Math.max(b.t, prev + 1);
        prev = t;
        times.push(t); startMs.push(b.t * 1000); real.set(t, b.t * 1000);
        if (b.d != null) cum += b.d;
        cdArr.push(cum);
        const p = point(b, t, cum);
        C.push(p.candle); V.push(p.vol); D.push(p.delta); L.push(p.cd);
      }
      S.candle.setData(C); S.vol.setData(V); S.delta.setData(D); S.cd.setData(L);
      Object.assign(st, { epoch: marketStream.epoch, tf: curTf, len: bars.length, firstT: bars[0]?.t ?? null, times, startMs, real, cd: cdArr });
    } else {
      const from = Math.max(0, st.len - 2);
      for (let i = from; i < bars.length; i++) {
        const b = bars[i];
        let t = st.times[i];
        if (t == null) {
          t = Math.max(b.t, (st.times[i - 1] ?? -Infinity) + 1);
          st.times[i] = t; st.startMs[i] = b.t * 1000; st.real.set(t, b.t * 1000);
        }
        const cum = (i > 0 ? st.cd[i - 1] : 0) + (b.d ?? 0);
        st.cd[i] = cum;
        const p = point(b, t, cum);
        const hist = i < bars.length - 1 && i < st.len - 1;
        S.candle.update(p.candle, hist); S.vol.update(p.vol, hist); S.delta.update(p.delta, hist); S.cd.update(p.cd, hist);
      }
      st.len = bars.length;
    }
    const last = bars[bars.length - 1];
    const tfS = tfSeconds(curTf);
    prim.index = { startMs: st.startMs, endMs: last ? (tfS ? (last.t + tfS) * 1000 : last.e ?? last.t * 1000) : null };
    prim.price = marketStream.info.last;
    prim.update();
    setLastBar(last ? { ...last } : null);
    setBarCount(bars.length);
    if (full) updateMarkers();
  }

  // Marker für Fills/Ausstiege (nur gewählte Strategie, nur Zeitpunkte innerhalb der Daten)
  function updateMarkers() {
    const S = seriesRef.current, st = syncRef.current;
    if (!S) return;
    const list: SeriesMarker<Time>[] = [];
    const decs = decRef.current, sid = sidRef.current;
    if (decs && st.startMs.length) {
      for (const d of decs) {
        if (sid && d.strategyId !== sid) continue;
        if (d.kind !== "fill" && d.kind !== "exit") continue;
        const ms = Date.parse(d.marketTimeUtc ?? "");
        if (!Number.isFinite(ms) || ms < st.startMs[0]) continue;
        let lo = 0, hi = st.startMs.length - 1;
        while (lo < hi) { const m = (lo + hi + 1) >> 1; if (st.startMs[m] <= ms) lo = m; else hi = m - 1; }
        const isBuy = (d.kind === "fill" && d.side === "Long") || (d.kind === "exit" && d.side === "Short");
        list.push({ time: st.times[lo] as UTCTimestamp, position: isBuy ? "belowBar" : "aboveBar", shape: isBuy ? "arrowUp" : "arrowDown", color: d.kind === "exit" ? "#e8eef5" : isBuy ? UP : DOWN, text: d.kind === "fill" ? `${d.side === "Long" ? "Kauf" : "Verkauf"} ${d.price != null ? fmtPrice(d.price) : ""}` : "Exit", size: 1 });
      }
    }
    list.sort((a, b) => (a.time as number) - (b.time as number));
    S.markers.setMarkers(list);
  }

  // Levels / Zeitrahmen / Marker anwenden
  useEffect(() => { if (primRef.current) { primRef.current.levels = shown; primRef.current.update(); } }, [shown]);
  useEffect(() => { updateMarkers(); /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [decisions, strategyId, barCount > 0, tf]);
  useEffect(() => {
    localStorage.setItem(TF_KEY, tf);
    sync();
    chartRef.current?.timeScale().scrollToRealTime();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [tf]);
  useEffect(() => { localStorage.setItem(CAT_KEY, JSON.stringify([...cats])); }, [cats]);

  // Sprung aus dem Feed: Ausschnitt um die Marktzeit, kurze Markierung
  useEffect(() => {
    if (!jump || !chartRef.current || !primRef.current) return;
    const l = primRef.current.logicalOf(jump.ms);
    if (l == null) return;
    primRef.current.marker = { ms: jump.ms, until: Date.now() + 8000 };
    chartRef.current.timeScale().setVisibleLogicalRange({ from: (l - 45) as Logical, to: (l + 25) as Logical });
    primRef.current.update();
  }, [jump]);

  useEffect(() => {
    const onFs = () => setFullscreen(document.fullscreenElement === wrapRef.current);
    document.addEventListener("fullscreenchange", onFs);
    return () => document.removeEventListener("fullscreenchange", onFs);
  }, []);

  const toggleFs = () => {
    if (document.fullscreenElement) void document.exitFullscreen();
    else void wrapRef.current?.requestFullscreen?.();
  };
  const backToMarket = () => { chartRef.current?.timeScale().scrollToRealTime(); setFollowing(true); };
  const toggleCat = (c: LevelCategory) => setCats((s) => { const n = new Set(s); if (n.has(c)) n.delete(c); else n.add(c); return n; });

  const show = hover ?? lastBar;
  const tfMeta = TIMEFRAMES.find((x) => x.id === tf)!;
  const tickOnly = tf === "range" || tf === "4rxv";

  return (
    <div ref={wrapRef} className={cn("cc-panel flex min-h-0 flex-col bg-[var(--cc-bg)]", className)} data-testid="live-chart">
      <header className="cc-head flex-wrap gap-y-1 py-1">
        <StreamBadge info={info} />
        <span className="cc-num text-[12px] text-[var(--fg-dim)]">{info.contract ?? "–"}</span>
        <FlashNum value={info.last} text={fmtPrice(info.last)} className="text-[15px] font-semibold text-[var(--fg)]" />
        <div className="cc-seg ml-1" role="group" aria-label="Zeiteinheit">
          {TIMEFRAMES.map((x) => (
            <button key={x.id} aria-pressed={tf === x.id} title={x.title} onClick={() => setTf(x.id)}>{x.label}</button>
          ))}
        </div>
        {!compact && (
          <div className="cc-seg" role="group" aria-label="Overlays">
            {(["decision", "analysis", "history"] as LevelCategory[]).map((c) => (
              <button key={c} aria-pressed={cats.has(c)} onClick={() => toggleCat(c)} title={c === "decision" ? "Entscheidungsrelevante Level der gewählten Strategie" : c === "analysis" ? "Analyse-Level (optional)" : "Vergangene Level (Historie)"}>
                {c === "decision" ? "Entscheidung" : c === "analysis" ? "Analyse" : "Historie"}
              </button>
            ))}
          </div>
        )}
        <div className="ml-auto flex items-center gap-1.5">
          {!following && (
            <button className="cc-btn !h-6 text-[var(--cc-accent)]" onClick={backToMarket} title="Auto-Follow wieder einschalten">
              <Undo2 className="h-3.5 w-3.5" /> zurück zum Markt
            </button>
          )}
          {!popout && (
            <Link className="cc-btn !h-6 !px-2" to={`/live?popout=chart${strategyId ? `&s=${encodeURIComponent(strategyId)}` : ""}`} target="_blank" title="Chart in eigenem Fenster (z. B. zweiter Monitor)">
              <ExternalLink className="h-3.5 w-3.5" />
            </Link>
          )}
          <button className="cc-btn !h-6 !px-2" onClick={toggleFs} title={fullscreen ? "Vollbild verlassen" : "Vollbild"}>
            {fullscreen ? <Minimize className="h-3.5 w-3.5" /> : <Expand className="h-3.5 w-3.5" />}
          </button>
        </div>
      </header>

      <div className="relative min-h-0 flex-1">
        <div ref={hostRef} className="absolute inset-0" />
        {/* OHLC-Legende der Kerze unter dem Fadenkreuz (sonst laufende Kerze) */}
        <div className="pointer-events-none absolute left-2 right-[84px] top-1.5 z-10 flex flex-wrap items-center gap-x-3 gap-y-0.5 text-[10.5px] cc-num text-[var(--fg-dim)]">
          {show ? (
            <>
              <span className="text-[var(--cc-muted)]">{hover ? fmtTime(show.t * 1000) : tickOnly ? "laufend" : "laufende Kerze"}</span>
              <span>O <b className="font-normal text-[var(--fg)]">{fmtPrice(show.o)}</b></span>
              <span>H <b className="font-normal text-[var(--fg)]">{fmtPrice(show.h)}</b></span>
              <span>L <b className="font-normal text-[var(--fg)]">{fmtPrice(show.l)}</b></span>
              <span>C <b className={cn("font-normal", show.c >= show.o ? "cc-up" : "cc-down")}>{fmtPrice(show.c)}</b></span>
              <span>Vol <b className="font-normal text-[var(--fg)]">{fmtInt(show.v)}</b></span>
              <span>Δ <b className={cn("font-normal", show.d == null ? "text-[var(--cc-muted)]" : show.d >= 0 ? "cc-up" : "cc-down")}>{show.d == null ? "unbekannt" : fmtInt(show.d)}</b></span>
              {(show.u ?? 0) > 0 && <span className="text-[var(--cc-warn)]" title="Menge ohne Aggressorseite – nicht im Delta enthalten">ohne Seite {fmtInt(show.u)}</span>}
              {tf === "4rxv" && show.settled === false && <span className="text-[var(--cc-warn)]">Warm-up</span>}
            </>
          ) : null}
        </div>
        {paneTops[1] != null && <span className="pointer-events-none absolute left-2 z-10 cc-title !text-[9.5px] !text-[var(--cc-muted)]" style={{ top: paneTops[1] + 3 }}>Delta je Kerze</span>}
        {paneTops[2] != null && <span className="pointer-events-none absolute left-2 z-10 cc-title !text-[9.5px] !text-[var(--cc-muted)]" style={{ top: paneTops[2] + 3 }}>Kumuliertes Delta</span>}
        <ChartEmpty info={info} bars={barCount} />
      </div>

      <footer className="flex flex-wrap items-center gap-x-3 gap-y-0.5 border-t border-[var(--cc-line)] px-3 py-1 text-[10.5px] text-[var(--cc-muted)]">
        <span title="Herkunft der Marktdaten">Quelle: <span className="text-[var(--fg-dim)]">{info.source ?? "–"}</span></span>
        <span>{tfMeta.title}</span>
        {tickOnly && info.tickHistoryFromMs != null && <span className="text-[var(--cc-warn)]">berechnet aus Ticks ab {fmtTime(info.tickHistoryFromMs)} (Snapshot + Stream)</span>}
        {info.gaps.length > 0 && <span className="text-[var(--cc-warn)]">{info.gaps.length} Datenlücke(n) &gt; 60 s</span>}
        <span className="ml-auto">Ortszeit · {shown.length} Overlay(s)</span>
      </footer>
    </div>
  );
}

function StreamBadge({ info }: { info: StreamInfo }) {
  const now = useNow(500);
  const age = info.lastRecvMs ? (now - info.lastRecvMs) / 1000 : null;
  let tone: "ok" | "warn" | "error" | "muted" = "muted", text = "verbinde…";
  if (info.status === "live") {
    if (age == null) { tone = "warn"; text = info.lastTickMs ? `keine neuen Ticks · letzter ${fmtTime(info.lastTickMs)}` : "keine Ticks"; }
    else if (age <= 3) { tone = "ok"; text = "LIVE"; }
    else { tone = "warn"; text = `keine Ticks seit ${fmtAge(age)}`; }
  } else if (info.status === "resyncing") { tone = "warn"; text = "Neuabgleich…"; }
  else if (info.status === "reconnecting") { tone = "error"; text = "getrennt – verbinde neu"; }
  else if (info.status === "error") { tone = "error"; text = "Fehler"; }
  return (
    <span className={cn("cc-pill", `cc-tone-${tone}`)} title={`${info.error ?? ""}${info.resyncs ? ` · Neuabgleiche: ${info.resyncs}` : ""}`.trim() || "Marktdaten-Stream"} data-testid="stream-badge">
      {tone === "ok" ? <span className="cc-live-dot" /> : <span className="inline-block h-[7px] w-[7px] rounded-full" style={{ background: tone === "warn" ? "var(--cc-warn)" : tone === "error" ? "var(--cc-down)" : "var(--cc-muted)" }} />}
      {text}
      {info.status === "live" && info.ticksPerSec > 0 && <span className="text-[var(--fg-dim)]">· {Math.round(info.ticksPerSec)}/s</span>}
    </span>
  );
}

function ChartEmpty({ info, bars }: { info: StreamInfo; bars: number }) {
  if (bars > 0) return null;
  const msg = info.status === "error" ? `Keine Marktdaten: ${info.error ?? "Fehler"}` : info.status === "reconnecting" ? "Stream nicht erreichbar – neuer Versuch läuft…" : info.status === "live" ? "Keine Kerzen im Snapshot (noch keine Ticks)" : "Verbinde mit dem Marktdaten-Stream…";
  return (
    <div className="absolute inset-0 z-20 flex items-center justify-center">
      <div className="cc-panel px-4 py-3 text-[12px] text-[var(--fg-dim)]">{msg}<div className="mt-1 text-[10.5px] text-[var(--cc-muted)]">Endpunkt: /api/cc/stream</div></div>
    </div>
  );
}
