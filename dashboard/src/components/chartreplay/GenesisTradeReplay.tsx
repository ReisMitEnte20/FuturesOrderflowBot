// GENESIS-Trade-Replay: jeder exportierte Forschungs-Trade Tick für Tick – Kerzen/Ticks, Delta mit Min/Max, Volumenprofile je
// HVN-Periode („Berge“) mit Zonen, Level, Signalfenster, Entscheidung → Fill → Stoppverlauf → Ausstieg und die unabhängige
// Nachrechnung. Studie 25 zusätzlich: 4RxV-Panel nach Kerzenindex mit Kerzenstatistik der Setup-Kerzen (RangeBarsPanel).
// Alles nur aus Daten bis zum Cursor (kein Lookahead), außer „Zukunft zeigen“. Forschung, nur lesen, keine Orders.
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { CheckCircle2, Pause, Play, SkipBack, SkipForward, XCircle } from "lucide-react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import {
  CAT_LABEL, CHECK_LABEL, HVN_TFS, HVN_THRS, MIN_MS, REASON_LABEL, etClock, filterTrades, hvnState, hvnZones, hasSharedEntries, indexBlocks, indexCats, indexRules, indexSessions,
  isWfGe, minuteCandles, mixedNote, neighbours, periodKey, periodStart, profileAt, pxText, ruleLabel, stopAt, touchPartial, tradesApi, valueArea,
  type Candle, type GtIndex, type GtTrade, type IndexFilter, type Period,
} from "@/lib/genesisTrades";
import { replayStart } from "@/lib/rangeBarsReplay";
import { aggregateCandles, drawReplay, fitRange, lastPrice, layoutOf, partialCandle, type ChartMode, type DrawModel, type StripData } from "./tradeReplayDraw";
import { btn, Seg, Toggle } from "./genesisReplayControls";
import { RangeBarsPanel } from "./RangeBarsPanel";
import { EngineView } from "./EngineView";
import { ruleSummary, type EvTrade } from "@/lib/engineView";

type Props = { study: string; id: string | null; onBack: () => void; onPick: (id: string) => void };
type ModeSel = "auto" | ChartMode;
type StripKind = "period" | "rth" | "session" | "off";
const SPEEDS = [1, 4, 16, 64, 256];
const ZOOMS: { k: string; label: string; ms: number | null }[] = [
  { k: "trade", label: "Trade", ms: null }, { k: "1", label: "1 min", ms: MIN_MS }, { k: "5", label: "5 min", ms: 5 * MIN_MS },
  { k: "15", label: "15 min", ms: 15 * MIN_MS }, { k: "60", label: "1 h", ms: 60 * MIN_MS }, { k: "rth", label: "RTH", ms: 390 * MIN_MS },
];

export function GenesisTradeReplay({ study, id, onBack, onPick }: Props) {
  const [idx, setIdx] = useState<GtIndex | null>(null);
  const [idxErr, setIdxErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController(); setIdx(null); setIdxErr(null);
    tradesApi.index(study, ac.signal).then(setIdx).catch((e) => !ac.signal.aborted && setIdxErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [study]);
  const [filter, setFilter] = useState<IndexFilter>({ block: "all", result: "all" });
  const rows = useMemo(() => (idx ? filterTrades(idx.trades, filter) : []), [idx, filter]);
  const curId = id ?? rows[0]?.id ?? null;
  const nb = neighbours(rows, curId);

  const [trade, setTrade] = useState<GtTrade | null>(null);
  const [tErr, setTErr] = useState<string | null>(null);
  // Engine-Ansicht (wie die Engine-GIFs) für Exporte mit Kontextdaten (Studie 26 ff.), sonst die klassische Ansicht.
  const kiosk = useMemo(() => new URLSearchParams(window.location.search).get("kiosk") === "1", []);
  const [engine, setEngine] = useState(true);
  const hasEngine = trade != null && (trade as EvTrade).ctx != null && trade.setup != null && (trade.rangeBars?.length ?? 0) > 0;
  const evTitle = trade ? `${idx?.title?.split(" - ")[0] ?? trade.study} · ${trade.day} · ${trade.side > 0 ? "LONG" : "SHORT"} · ${trade.rule.replace(/^S\d+\|/, "").split("|").join(" ")}` : "";
  const evSummary = useMemo(() => (trade && idx ? ruleSummary(idx.trades, trade.rule, trade.id) : []), [trade, idx]);
  useEffect(() => {
    if (!curId) return;
    const ac = new AbortController(); setTrade(null); setTErr(null);
    tradesApi.trade(study, curId, ac.signal).then(setTrade).catch((e) => !ac.signal.aborted && setTErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [study, curId]);

  if (kiosk && trade && hasEngine) return <EngineView key={trade.id} trade={trade as EvTrade} title={evTitle} summary={evSummary} kiosk />;
  return (
    <section className="space-y-3" data-testid="genesis-trade-replay">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="context-bar">
        <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]" data-testid="context-back">← Forschung</button>
        <span className="text-[14px] font-semibold text-[var(--fg)]">{idx?.title ?? study} · Trade-Replay</span>
        <span className="rounded border border-[var(--cyan)] px-1.5 py-0.5 text-[11px] font-semibold text-[var(--cyan)]">Forschung · nur lesen</span>
        <span className="ml-auto flex items-center gap-2">
          {hasEngine && <Seg label="Ansicht" value={engine ? "engine" : "classic"} onChange={(v) => setEngine(v === "engine")}
            options={[{ v: "engine", t: "Engine" }, { v: "classic", t: "Klassisch" }]} />}
          <button className={btn} disabled={!nb.prev} onClick={() => nb.prev && onPick(nb.prev)} data-testid="gtr-prev">‹ Trade</button>
          <button className={btn} disabled={!nb.next} onClick={() => nb.next && onPick(nb.next)} data-testid="gtr-next">Trade ›</button>
        </span>
      </div>
      {idxErr && <p className="text-[13px] text-[var(--gold)]">Trades nicht verfügbar: {idxErr}</p>}
      {idx && <p className="text-[12px] text-[var(--fg-dim)]">{idx.note} {idx.checkedOk} von {idx.count} Trades unabhängig nachgerechnet und identisch. Preise MNQ, Zeit New York (ET), 1 Kontrakt.</p>}
      <div className="grid gap-3 xl:grid-cols-[230px_minmax(0,1fr)]">
        <TradeList idx={idx} rows={rows} filter={filter} setFilter={setFilter} selected={curId} onPick={onPick} />
        <div className="min-w-0 space-y-3">
          {tErr && <p className="text-[13px] text-[var(--gold)]">Trade nicht verfügbar: {tErr}</p>}
          {!trade && !tErr && <p className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-4 text-[13px] text-[var(--fg-dim)]">{curId ? "Lade Trade …" : "Kein Trade ausgewählt."}</p>}
          {trade && (hasEngine && engine
            ? <EngineView key={trade.id} trade={trade as EvTrade} title={evTitle} summary={evSummary} />
            : <ReplayStage key={trade.id} trade={trade} />)}
        </div>
      </div>
    </section>
  );
}

function TradeList({ idx, rows, filter, setFilter, selected, onPick }: {
  idx: GtIndex | null; rows: GtIndex["trades"]; filter: IndexFilter; setFilter: (f: IndexFilter) => void; selected: string | null; onPick: (id: string) => void;
}) {
  const blocks = idx ? indexBlocks(idx.trades) : [];
  const sessions = idx ? indexSessions(idx.trades) : [];
  const cats = idx ? indexCats(idx.trades) : [];
  const rules = idx && !isWfGe(idx.trades) && hasSharedEntries(idx.trades) ? indexRules(idx.trades) : [];
  const mixed = idx ? mixedNote(idx.trades, rows, filter) : null;
  const sum = rows.reduce((a, r) => a + r.netS1, 0);
  const blockOpts = blocks.map((b) => <option key={b} value={b}>{b}</option>);
  const sel = "h-7 w-full rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-1.5 text-[11.5px] text-[var(--fg)]";
  useEffect(() => { document.querySelector(`[data-trade-id="${selected}"]`)?.scrollIntoView({ block: "nearest" }); }, [selected]);
  return (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="gtr-list">
      <div className="mb-2 grid grid-cols-2 gap-1.5">
        <select className={sel} value={filter.block} onChange={(e) => setFilter({ ...filter, block: e.target.value })} aria-label="Block">
          <option value="all">Alle Blöcke</option>
          {cats.length > 1 ? (<>
            <optgroup label="Kategorie">{cats.map((c) => <option key={c} value={`cat:${c}`}>{CAT_LABEL[c] ?? c}</option>)}</optgroup>
            <optgroup label="Block">{blockOpts}</optgroup>
          </>) : blockOpts}
        </select>
        <select className={sel} value={filter.result} onChange={(e) => setFilter({ ...filter, result: e.target.value as IndexFilter["result"] })} aria-label="Ergebnis">
          <option value="all">Alle</option><option value="win">Gewinner</option><option value="loss">Verlierer</option>
        </select>
        {rules.length > 1 && (
          <select className={cn(sel, "col-span-2")} value={filter.rule ?? "all"} onChange={(e) => setFilter({ ...filter, rule: e.target.value })} aria-label="Regel" data-testid="gtr-rule">
            <option value="all">Alle Regeln</option>{rules.map((r) => <option key={r} value={r}>{ruleLabel(r)}</option>)}
          </select>
        )}
        {sessions.length > 0 && (
          <select className={cn(sel, "col-span-2")} value={filter.sess ?? "all"} onChange={(e) => setFilter({ ...filter, sess: e.target.value })} aria-label="Session">
            <option value="all">Alle Sessions</option>{sessions.map((s) => <option key={s} value={s}>{s}</option>)}
          </select>
        )}
      </div>
      <div className="mb-1 flex justify-between text-[11px] text-[var(--fg-dim)]"><span>{rows.length} Trades</span><span className={cn("mono", sum >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>Σ {money(sum)} $ (S1)</span></div>
      {mixed && (
        <div className="mb-1 text-[10.5px] leading-snug text-[var(--gold)]" data-testid="gtr-mixed">
          {mixed}
        </div>
      )}
      <div className="max-h-[680px] overflow-y-auto pr-1">
        {rows.map((r) => (
          <button key={r.id} data-trade-id={r.id} onClick={() => onPick(r.id)} data-testid="gtr-row"
            className={cn("mb-0.5 block w-full rounded border px-2 py-1 text-left", r.id === selected ? "border-[var(--cyan)] bg-[var(--bg-2)]" : "border-transparent hover:bg-[var(--bg-2)]")}>
            <div className="flex items-center justify-between text-[12px]">
              <span className="mono text-[var(--fg)]">{r.day}</span>
              <span className={cn("mono", r.netS1 >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{money(r.netS1)}</span>
            </div>
            <div className="flex items-center justify-between gap-1 text-[10.5px] text-[var(--fg-dim)]">
              <span className={cn("whitespace-nowrap", r.side > 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{r.side > 0 ? "▲ Long" : "▼ Short"}</span>
              {r.sess && <span className="whitespace-nowrap" title="Session-Block, Entscheidung (ET)">{r.sess}{r.decisionMs != null ? ` ${etClock(r.decisionMs).slice(0, 5)}` : ""}</span>}
              <span className="min-w-0 truncate" title={REASON_LABEL[r.reason] ?? r.reason}>{REASON_LABEL[r.reason] ?? r.reason}</span>
              <span title="unabhängig nachgerechnet">{r.checkOk ? "✓" : "✗"}</span>
            </div>
          </button>
        ))}
      </div>
    </div>
  );
}

function ReplayStage({ trade }: { trade: GtTrade }) {
  const ex = trade.execution;
  const rthStart = trade.overview.t0, rthEnd = trade.overview.t0 + 390 * MIN_MS;
  const start = useMemo(() => replayStart(trade), [trade]);
  // Studie 25: Asien-/London-Setups liegen vor 09:30 → dann startet der Replay mit ETH, sonst wäre der Cursor auf RTH begrenzt.
  // Ältere Studien unverändert (ETH aus, Cursor frühestens 09:30).
  const ethInit = trade.rangeBars != null && start.cursor < rthStart;
  const [eth, setEth] = useState(ethInit);
  const bounds = useMemo(() => ({ start: eth ? trade.fp.t0Ms : rthStart, end: rthEnd }), [eth, trade, rthStart, rthEnd]);
  const [cursor, setCursor] = useState(() => Math.max(ethInit ? trade.fp.t0Ms : rthStart, start.cursor));
  useEffect(() => { setCursor((c) => Math.max(bounds.start, Math.min(bounds.end, c))); }, [bounds]);
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState(4);
  const [modeSel, setModeSel] = useState<ModeSel>("auto");
  const tradeSpan = start.span;
  const [view, setView] = useState<{ span: number; end: number; follow: boolean; zoom: string }>(() => ({ span: start.span, end: start.end, follow: false, zoom: "trade" }));
  const [tf, setTf] = useState(30);
  const [thr, setThr] = useState(70);
  const [stripKind, setStripKind] = useState<StripKind>("period");
  const [show, setShow] = useState({ profiles: true, zones: true, levels: true, bubbles: true, st5: true });
  const [reveal, setReveal] = useState(false);
  const [hover, setHover] = useState<{ x: number; y: number } | null>(null);
  const su = trade.setup;

  // Wiedergabe
  useEffect(() => {
    if (!playing) return;
    let raf = 0, last = performance.now();
    const step = (now: number) => {
      const dt = Math.min(250, now - last); last = now;
      setCursor((c) => { const n = c + dt * speed; if (n >= bounds.end) { setPlaying(false); return bounds.end; } return n; });
      raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf);
  }, [playing, speed, bounds.end]);

  const seek = useCallback((ms: number) => setCursor(Math.max(bounds.start, Math.min(bounds.end, Math.round(ms)))), [bounds]);
  // Festes Fenster: läuft der Cursor beim Abspielen hinaus, wird weitergeblättert (Cursor danach bei 30 %).
  useEffect(() => {
    if (!playing || view.follow) return;
    if (cursor > view.end || cursor < view.end - view.span) setView((v) => ({ ...v, end: cursor + v.span * 0.7 }));
  }, [playing, cursor, view]);
  const t1 = view.follow ? cursor + view.span * 0.3 : view.end;
  const t0 = t1 - view.span;
  const mode: ChartMode = modeSel !== "auto" ? modeSel : view.span <= 20 * MIN_MS ? "ticks" : view.span <= 8 * 60 * MIN_MS ? "m1" : "m5";
  const c1 = useMemo(() => minuteCandles(trade.fp), [trade]);
  const c5 = useMemo(() => aggregateCandles(c1, 5), [c1]);
  const candles = mode === "m5" ? c5 : c1;
  const candleMs = mode === "m5" ? 5 * MIN_MS : MIN_MS;
  const minuteEdge = Math.floor(cursor / MIN_MS) * MIN_MS;
  const partial = useMemo<Candle | null>(() => {
    if (mode === "ticks") return null;
    const pm = partialCandle(trade, minuteEdge, cursor);
    if (mode === "m1") return pm;
    const s5 = Math.floor(cursor / (5 * MIN_MS)) * 5 * MIN_MS;
    const done = c1.filter((c) => c.t >= s5 && c.t + MIN_MS <= minuteEdge);
    const parts = pm ? [...done, pm] : done;
    if (!parts.length) return null;
    const agg = aggregateCandles(parts, 5)[0];
    return { ...agg, t: s5 };
  }, [mode, trade, minuteEdge, cursor, c1]);

  const edge = reveal ? rthEnd + MIN_MS : minuteEdge;
  const hv = useMemo(() => hvnState(trade.fp, trade.tape, tf, [thr], edge), [trade, tf, thr, edge]);
  const zones = useMemo(() => (reveal ? hv.zones : touchPartial(hv, trade.tape, cursor)), [reveal, hv, trade, cursor]);
  const developing = useMemo<Period | null>(() => {
    const k = periodKey(cursor, tf), a = periodStart(k, tf), b = periodStart(k + 1, tf);
    const pa = profileAt(trade.fp, trade.tape, a, b, cursor);
    return pa.profile.vol.length ? { key: k, startMs: a, endMs: b, profile: pa.profile, complete: false } : null;
  }, [trade, tf, cursor]);
  const strip = useMemo<StripData | null>(() => {
    if (stripKind === "off") return null;
    const [a, b, title] = stripKind === "period" ? [periodStart(periodKey(cursor, tf), tf), periodStart(periodKey(cursor, tf) + 1, tf), `${tf >= 60 ? `${tf / 60} h` : `${tf} min`}-Periode`]
      : stripKind === "rth" ? [rthStart, rthEnd, "RTH-Profil ab 09:30"] : [trade.fp.t0Ms, rthEnd, "Session ab 18:00 Vortag"];
    const pa = profileAt(trade.fp, trade.tape, a, b, reveal ? rthEnd + MIN_MS : cursor);
    const va = valueArea(pa.profile.lo, pa.profile.vol);
    return { title, profile: pa.profile, va, zones: pa.profile.vol.length ? hvnZones(pa.profile.lo, pa.profile.vol, thr) : [],
      note: pa.partialKnown ? `bis ${etClock(Math.min(cursor, b), true)}` : `bis ${etClock(pa.minutesUntil)} · Minute läuft` };
  }, [stripKind, cursor, tf, thr, trade, reveal, rthStart, rthEnd]);

  // Preisbereich mit Hysterese (kein Springen bei jedem Tick)
  const rangeRef = useRef<{ key: string; r: [number, number] } | null>(null);
  const rangeKey = `${trade.id}|${view.zoom}|${mode}|${Math.round(view.span)}`;
  const target = fitRange(trade, candles, candleMs, mode, t0, t1, reveal ? Number.POSITIVE_INFINITY : cursor);
  let priceRange: [number, number] = rangeRef.current?.r ?? target ?? [ex.fillPx - 20, ex.fillPx + 20];
  if (target) {
    const prev = rangeRef.current;
    if (!prev || prev.key !== rangeKey) priceRange = target;
    else {
      const [a, b] = prev.r, [ta, tb] = target;
      priceRange = ta >= a && tb <= b && b - a <= 1.9 * (tb - ta) ? prev.r : target;
    }
  }
  rangeRef.current = { key: rangeKey, r: priceRange };

  // Canvas
  const wrapRef = useRef<HTMLDivElement | null>(null);
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const [width, setWidth] = useState(900);
  useLayoutEffect(() => {
    const el = wrapRef.current; if (!el) return;
    const ro = new ResizeObserver((es) => setWidth(Math.max(480, Math.floor(es[0].contentRect.width))));
    ro.observe(el); return () => ro.disconnect();
  }, []);
  const height = Math.round(Math.min(640, Math.max(440, width * 0.52)));
  const lay = useMemo(() => layoutOf(width, height, stripKind !== "off"), [width, height, stripKind]);
  const hoverLines = useMemo(() => {
    if (!hover || hover.x < lay.L || hover.x > lay.R) return [];
    const ms = t0 + ((hover.x - lay.L) / (lay.R - lay.L)) * (t1 - t0);
    const limit = reveal ? Number.POSITIVE_INFINITY : cursor;
    const list = mode === "m5" ? c5 : c1, step = mode === "m5" ? 5 * MIN_MS : MIN_MS;
    const c = list.find((x) => ms >= x.t && ms < x.t + step);
    const out = [`${etClock(ms, mode === "ticks")} ET`];
    if (c && c.t + step <= limit) {
      out.push(`O ${c.o == null ? "–" : pxText(c.o, trade.tickSize)}  H ${pxText(c.h, trade.tickSize)}  L ${pxText(c.l, trade.tickSize)}  C ${c.c == null ? "–" : pxText(c.c, trade.tickSize)}`);
      out.push(`Vol ${c.v.toLocaleString("de-DE")}  Δ ${c.d > 0 ? "+" : ""}${c.d.toLocaleString("de-DE")}${c.dMin != null ? `  min ${c.dMin}  max +${c.dMax}` : ""}`);
    } else if (ms > limit) out.push("nach dem Cursor – noch unbekannt");
    return out;
  }, [hover, lay, t0, t1, reveal, cursor, mode, c1, c5, trade]);
  useLayoutEffect(() => {
    const cv = canvasRef.current; if (!cv) return;
    const dpr = window.devicePixelRatio || 1;
    if (cv.width !== Math.round(width * dpr) || cv.height !== Math.round(height * dpr)) { cv.width = Math.round(width * dpr); cv.height = Math.round(height * dpr); }
    const ctx = cv.getContext("2d"); if (!ctx) return;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    const model: DrawModel = { trade, candles, candleMs, partial, mode, periods: hv.periods, developing, zones, strip, cursor, t0, t1, reveal, show, priceRange,
      hover: hover ? { ...hover, lines: hoverLines } : null };
    drawReplay(ctx, model, lay);
  });

  // Maus: Klick/Ziehen = Cursor setzen, Rad = Zoom um die Mausposition
  const drag = useRef(false);
  const msAt = (x: number) => t0 + ((x - lay.L) / (lay.R - lay.L)) * (t1 - t0);
  const local = (e: React.MouseEvent) => { const r = (e.target as HTMLElement).getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; };
  useEffect(() => {
    const cv = canvasRef.current; if (!cv) return;
    const onWheel = (e: WheelEvent) => {
      e.preventDefault();
      const r = cv.getBoundingClientRect(), x = e.clientX - r.left;
      setView((v) => {
        const vt1 = v.follow ? cursor + v.span * 0.3 : v.end, vt0 = vt1 - v.span;
        const tm = vt0 + ((x - lay.L) / (lay.R - lay.L)) * v.span, f = e.deltaY > 0 ? 1.25 : 0.8;
        const span = Math.max(20_000, Math.min(24 * 60 * MIN_MS, v.span * f));
        return { span, end: tm + (vt1 - tm) * (span / v.span), follow: false, zoom: "custom" };
      });
    };
    cv.addEventListener("wheel", onWheel, { passive: false });
    return () => cv.removeEventListener("wheel", onWheel);
  }, [cursor, lay]);

  const pos = cursor < ex.fillTs ? null : cursor < ex.exitTs ? "open" : "closed";
  const last = lastPrice({ trade, candles, candleMs, partial, mode, periods: [], developing: null, zones: [], strip: null, cursor, t0, t1, reveal, show, priceRange, hover: null });
  const unreal = pos === "open" && last != null ? trade.side * (last - ex.fillPx) : null;
  const jump = (ms: number) => {
    setPlaying(false); seek(ms);
    setView((v) => (v.follow || (ms >= v.end - v.span && ms <= v.end) ? v : { ...v, end: ms + v.span * 0.7 }));
  };
  const setZoom = (k: string) => {
    const z = ZOOMS.find((x) => x.k === k)!;
    if (k === "rth") setView({ span: rthEnd - rthStart + 10 * MIN_MS, end: rthEnd + 5 * MIN_MS, follow: false, zoom: k });
    else if (k === "trade") setView({ span: tradeSpan, end: start.end, follow: false, zoom: k });
    else setView({ span: z.ms ?? tradeSpan, end: ex.exitTs + 3 * MIN_MS, follow: true, zoom: k });
  };

  return (
    <div className="grid gap-3 min-[1800px]:grid-cols-[minmax(0,1fr)_330px]">
      <div className="min-w-0 space-y-2">
        <div className="flex flex-wrap items-center gap-x-3 gap-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-2 py-1.5">
          <Seg label="Chart" value={modeSel} onChange={setModeSel} options={[{ v: "auto", t: "Auto" }, { v: "ticks", t: "Ticks" }, { v: "m1", t: "1 min" }, { v: "m5", t: "5 min" }]} />
          <Seg label="Zoom" value={view.zoom} onChange={setZoom} options={ZOOMS.map((z) => ({ v: z.k, t: z.label }))} />
          <button className={cn(btn, view.follow && "border-[var(--cyan)] text-[var(--cyan)]")} onClick={() => setView((v) => ({ ...v, follow: !v.follow, end: v.follow ? t1 : v.end }))} aria-pressed={view.follow}>Folgen</button>
          <Seg label="HVN-Periode" value={tf} onChange={setTf} options={HVN_TFS.map((x) => ({ v: x, t: x >= 60 ? `${x / 60} h` : `${x} m` }))} />
          <Seg label="Schwelle" value={thr} onChange={setThr} options={HVN_THRS.map((x) => ({ v: x, t: `${x} %` }))} />
          <Seg label="Profil rechts" value={stripKind} onChange={setStripKind} options={[{ v: "period", t: "Periode" }, { v: "rth", t: "RTH" }, { v: "session", t: "Session" }, { v: "off", t: "aus" }]} />
          <span className="flex flex-wrap items-center gap-1.5">
            <Toggle on={show.profiles} onChange={(x) => setShow({ ...show, profiles: x })}>Berge</Toggle>
            <Toggle on={show.zones} onChange={(x) => setShow({ ...show, zones: x })}>HVN-Zonen</Toggle>
            <Toggle on={show.levels} onChange={(x) => setShow({ ...show, levels: x })}>Level</Toggle>
            {trade.bubbles && <Toggle on={show.bubbles} onChange={(x) => setShow({ ...show, bubbles: x })}>Bubbles</Toggle>}
            {trade.superTrend5 && <Toggle on={show.st5} onChange={(x) => setShow({ ...show, st5: x })}>SuperTrend 5</Toggle>}
            <Toggle on={eth} onChange={setEth}>ETH</Toggle>
            <Toggle on={reveal} onChange={setReveal}>Zukunft zeigen</Toggle>
          </span>
        </div>
        <div ref={wrapRef} className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-1" tabIndex={0} data-testid="gtr-chart"
          onKeyDown={(e) => {
            if (e.key === " ") { e.preventDefault(); setPlaying((p) => !p); }
            else if (e.key === "ArrowRight" || e.key === "ArrowLeft") { e.preventDefault(); seek(cursor + (e.key === "ArrowRight" ? 1 : -1) * (e.shiftKey ? MIN_MS : 1000)); }
          }}>
          <canvas ref={canvasRef} style={{ width: `${width}px`, height: `${height}px`, display: "block", cursor: "crosshair" }}
            role="img" aria-label={`Replay ${trade.study} ${trade.day}, Cursor ${etClock(cursor)} ET`}
            onMouseMove={(e) => { const p = local(e); setHover(p); if (drag.current) seek(msAt(p.x)); }}
            onMouseLeave={() => { setHover(null); drag.current = false; }}
            onMouseDown={(e) => { const p = local(e); if (p.x >= lay.L && p.x <= lay.R) { drag.current = true; setPlaying(false); seek(msAt(p.x)); } }}
            onMouseUp={() => { drag.current = false; }} />
        </div>
        <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-2 py-1.5" data-testid="gtr-transport">
          <button className={btn} onClick={() => jump(bounds.start)} aria-label="Zum Anfang"><SkipBack className="h-3.5 w-3.5" /></button>
          <button className={btn} onClick={() => jump(cursor - MIN_MS)}>−1 min</button>
          <button className={cn(btn, "border-[var(--cyan)] text-[var(--cyan)]")} onClick={() => setPlaying((p) => !p)} aria-label={playing ? "Pause" : "Abspielen"} data-testid="gtr-play">
            {playing ? <Pause className="h-3.5 w-3.5" /> : <Play className="h-3.5 w-3.5" />}
          </button>
          <button className={btn} onClick={() => jump(cursor + MIN_MS)}>+1 min</button>
          <button className={btn} onClick={() => jump(bounds.end)} aria-label="Zum Ende"><SkipForward className="h-3.5 w-3.5" /></button>
          <select className={btn} value={speed} onChange={(e) => setSpeed(Number(e.target.value))} aria-label="Tempo">{SPEEDS.map((s) => <option key={s} value={s}>{s}× Echtzeit</option>)}</select>
          <span className="mx-1 h-5 w-px bg-[var(--line-2)]" />
          {su && <>
            <button className={btn} onClick={() => jump(start.cursor)} title="Beginn der Kerze R − 3">Setup</button>
            <button className={btn} onClick={() => jump(su.retestMs)} title="Erste Berührung der Zone in der Retest-Kerze">Retest</button>
            <button className={btn} onClick={() => jump(su.absorptionMs)} title="Schluss der Absorptionskerze">Absorption</button>
          </>}
          {/* Studie 25: Entscheidung = Schluss der Aggressionskerze G (brechender Trade) → genau dorthin, damit G abgeschlossen zu sehen ist;
              ältere Studien wie bisher 1 ms vor dem Signal-Tick. */}
          <button className={btn} onClick={() => jump(su ? ex.decisionTs : ex.decisionTs - 1)}
            title={su ? "Schluss der Aggressionskerze G = Entscheidung (Fill frühestens 100 ms später)" : "1 ms vor dem Signal-Tick"}>Entscheidung</button>
          <button className={btn} onClick={() => jump(ex.fillTs)}>Fill</button>
          <button className={btn} onClick={() => jump(ex.exitTs)}>Ausstieg</button>
          <input type="range" className="min-w-[160px] flex-1 accent-[var(--cyan)]" min={bounds.start} max={bounds.end} step={1000} value={Math.round(cursor)}
            onChange={(e) => { setPlaying(false); seek(Number(e.target.value)); }} aria-label="Replay-Position" />
          <span className="mono w-[104px] text-right text-[12px] text-[var(--fg)]">{etClock(cursor, true)}</span>
        </div>
        {trade.rangeBars && trade.rangeBars.length > 0 && <RangeBarsPanel trade={trade} cursor={cursor} reveal={reveal} />}
        <p className="text-[11px] text-[var(--fg-faint)]">
          Leertaste = Play/Pause · ←/→ = 1 s (mit Umschalt 1 min) · Klick/Ziehen = Position · Mausrad = Zoom. Ticks: volle Einzeltrades um Entscheidung,
          Fill und Ausstieg, sonst Zeit-Buckets. HVN wie im Studien-Indikator: Perioden an vollen UTC-Minuten, Zonen ab Periodenende + 5 min scharf,
          verbraucht bei der ersten Berührung; Zonen aus Vortagen sind nicht enthalten.
          {trade.rangeBars && " Studie 25: POI-Zone ab ihrer Gültigkeit, Overnight-Level erst ab 09:30, Bubbles ab ihrem Ende, SuperTrend-5-Band ab dem Ende der 5-min-Kerze; R/A oben im Chart = Retest-Berührung / Absorptions-Schluss."}
        </p>
      </div>
      <InfoPanel trade={trade} cursor={cursor} pos={pos} unreal={unreal} jump={jump} />
    </div>
  );
}

function InfoPanel({ trade, cursor, pos, unreal, jump }: { trade: GtTrade; cursor: number; pos: "open" | "closed" | null; unreal: number | null; jump: (ms: number) => void }) {
  const ex = trade.execution, ts = trade.tickSize;
  const stopNow = stopAt(ex, Math.min(cursor, ex.exitTs - 1));
  const su = trade.setup;
  const steps: { t: number; label: string; detail: string }[] = [
    ...(su ? [
      { t: su.zone.fromMs ?? su.retestMs, label: `Zone ${su.zone.kind} gültig`, detail: `${pxText(su.zone.lo, ts)} – ${pxText(su.zone.hi, ts)}` },
      { t: su.retestMs, label: "R · Retest (Berührung)", detail: `Kerze ${su.j} · ${trade.side > 0 ? "von oben" : "von unten"} in die Zone` },
      { t: su.absorptionMs, label: "A · Absorption (Kerzenschluss)", detail: `Kerze ${su.a} · HA ${su.cell[1]} @ ${pxText(su.cell[0], ts)}` },
    ] : []),
    { t: ex.decisionTs, label: su ? "G · Aggression = Entscheidung" : "Entscheidung", detail: su ? `Kerze ${su.g} · Δ ${su.dg > 0 ? "+" : ""}${su.dg} (Q80 |Δ| ${Math.round(su.dq)}) · ${pxText(ex.decisionPx, ts)}` : `${pxText(ex.decisionPx, ts)} · Signal am Tick` },
    { t: ex.fillTs, label: "Fill (Marktorder)", detail: `${pxText(ex.fillPx, ts)} · Druck ${pxText(ex.fillTradePx, ts)} ${ex.fillPx >= ex.fillTradePx ? "+" : "−"} ${Math.abs(ex.fillPx - ex.fillTradePx)} Tick · ${ex.latencyMs} ms` },
    ...ex.stopPath.map(([t, px, lab]) => ({ t, label: lab === "Start" ? "Stop gesetzt" : `Stop → ${lab}`, detail: pxText(px, ts) })),
    ...(ex.target != null ? [{ t: ex.fillTs, label: "Ziel", detail: pxText(ex.target, ts) }] : []),
    { t: ex.exitTs, label: `Ausstieg · ${REASON_LABEL[ex.reason] ?? ex.reason}`, detail: `${pxText(ex.exitPx, ts)} · Druck ${pxText(ex.exitTradePx, ts)}` },
  ];
  const card = "rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2.5";
  return (
    <div className="grid items-start gap-2 text-[12px] md:grid-cols-2 xl:grid-cols-3 min-[1800px]:grid-cols-1" data-testid="gtr-info">
      <div className={card}>
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-[14px] font-semibold text-[var(--fg)]">{trade.day}</span>
          <span className={cn("rounded px-1.5 py-0.5 text-[11px] font-semibold", trade.side > 0 ? "bg-[rgba(60,240,160,0.14)] text-[var(--key)]" : "bg-[rgba(240,86,106,0.14)] text-[var(--red)]")}>{trade.side > 0 ? "Long" : "Short"}</span>
          <span className="text-[11px] text-[var(--fg-dim)]">{trade.block}</span>
        </div>
        <div className="mono mt-1 break-all text-[10.5px] text-[var(--fg-faint)]">{trade.rule}</div>
        <div className="mt-2 grid grid-cols-3 gap-2">
          <div><div className="text-[10px] uppercase text-[var(--fg-faint)]">Netto S1</div><div className={cn("mono text-[15px] font-semibold", ex.netS1 >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{money(ex.netS1)} $</div></div>
          <div><div className="text-[10px] uppercase text-[var(--fg-faint)]">Brutto</div><div className="mono text-[15px] text-[var(--fg)]">{ex.gross > 0 ? "+" : ""}{ex.gross} T</div></div>
          <div><div className="text-[10px] uppercase text-[var(--fg-faint)]">Grund</div><div className="text-[13px] text-[var(--fg)]">{REASON_LABEL[ex.reason] ?? ex.reason}</div></div>
        </div>
        <div className="mt-2 rounded border border-[var(--line-2)] px-2 py-1.5 text-[11.5px]">
          {pos == null && <span className="text-[var(--fg-dim)]">Am Cursor noch keine Position.</span>}
          {pos === "open" && <span className="text-[var(--fg)]">{trade.side > 0 ? "Long" : "Short"} offen · {unreal == null ? "–" : `${unreal > 0 ? "+" : ""}${unreal} Ticks (${money(unreal * trade.tickValue)} $ brutto)`}{stopNow != null && ` · Stop ${pxText(stopNow, ts)}`}</span>}
          {pos === "closed" && <span className="text-[var(--fg-dim)]">Position geschlossen.</span>}
        </div>
      </div>
      <div className={card}>
        <div className="mb-1 text-[12.5px] font-semibold text-[var(--fg)]">Ablauf</div>
        {steps.map((s, i) => (
          <button key={i} onClick={() => jump(s.t)} className={cn("flex w-full items-start gap-2 rounded px-1 py-1 text-left hover:bg-[var(--bg-2)]", cursor >= s.t ? "text-[var(--fg)]" : "text-[var(--fg-faint)]")}>
            <span className="mono w-[86px] flex-shrink-0 text-[11px]">{etClock(s.t, true)}</span>
            <span className="min-w-0"><span className="block text-[11.5px]">{s.label}</span><span className="mono block text-[10.5px] text-[var(--fg-dim)]">{s.detail}</span></span>
          </button>
        ))}
      </div>
      <div className={card}>
        <div className="mb-1 text-[12.5px] font-semibold text-[var(--fg)]">Signal (Stand der Entscheidung)</div>
        <table className="w-full text-[11.5px]"><tbody>
          {trade.signal.map((r, i) => (
            <tr key={i} className="border-b border-[var(--line)] last:border-b-0">
              <td className="py-0.5 pr-2 text-[var(--fg-dim)]">{String(r[0])}</td>
              <td className="mono py-0.5 text-right text-[var(--fg)]">{typeof r[1] === "boolean" ? (r[1] ? "ja" : "nein") : r[1] == null ? "–" : String(r[1]).replace(".", ",")}{r[2] ? ` ${r[2]}` : ""}</td>
            </tr>
          ))}
        </tbody></table>
      </div>
      <div className={card}>
        <div className="mb-1 text-[12.5px] font-semibold text-[var(--fg)]">Unabhängige Nachrechnung</div>
        {Object.entries(trade.check).map(([k, ok]) => (
          <div key={k} className="flex items-center gap-1.5 py-0.5">
            {ok ? <CheckCircle2 className="h-3.5 w-3.5 text-[var(--key)]" /> : <XCircle className="h-3.5 w-3.5 text-[var(--red)]" />}
            <span className={cn(k === "ok" && "font-semibold")}>{CHECK_LABEL[k] ?? k}</span>
          </div>
        ))}
        <div className="mt-1 text-[10.5px] text-[var(--fg-faint)]">Eigene Tick-Schleife ohne Engine-Code: Fill {etClock(trade.own.fillTs, true)} @ {pxText(trade.own.fillPx, ts)}, Ausstieg {etClock(trade.own.exitTs, true)} @ {pxText(trade.own.exitPx, ts)}, Netto {money(trade.own.netS1)} $.</div>
      </div>
      <div className={cn(card, "text-[10.5px] text-[var(--fg-faint)]")}>
        Kosten: {money(trade.feePerSide)} $ Gebühr je Seite (Beispielwerte aus config/fees), Tickwert {money(trade.tickValue)} $, Einstieg und Stop mit 1 Tick Slippage (S1).
        {trade.creditTicksRT > 0
          ? <> S1G = S1 + {String(trade.creditTicksRT).replace(".", ",")} Tick Gutschrift je Round-Turn: {money(ex.netS1G)} $.</>
          : <> Keine Gutschrift (S1G = S1).</>}
        {" "}Realistische Gebühren liegen höher (Audit 2026-12-25).
      </div>
    </div>
  );
}
