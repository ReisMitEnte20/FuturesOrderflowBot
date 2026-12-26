// PROJECT NEXUS – Canvas-Charts: Kerzen/Footprint mit Delta, CVD, Profil, VWAP, POIs und 4RxV-Kerzen.
// Alle Charts teilen einen Zeit-Cursor (Maus) über Instrumente und Zeitebenen; gezeichnet wird nur die kausale Sicht.
import { useEffect, useMemo, useRef, useState, type PointerEvent as RPointerEvent, type RefObject } from "react";
import {
  candleHoverMs, candleLayout, drawCandlePanel, drawRangePanel, rangeHoverK, rangeLayout, rangeView, type TradeMark,
} from "./nexusDraw";
import { panelModel, rangeStateOf, rxIndexAtTime, type InstrumentFrame, type TfKey } from "@/lib/nexus/nexusView";

export interface SyncHover { ms: number | null; src: string | null }

/** Breite des Containers (ResizeObserver) und eine Canvas mit Geräte-Pixelverhältnis. */
function useCanvas(height: number) {
  const wrap = useRef<HTMLDivElement>(null);
  const canvas = useRef<HTMLCanvasElement>(null);
  const [width, setWidth] = useState(0);
  useEffect(() => {
    const el = wrap.current;
    if (!el) return;
    const ro = new ResizeObserver((es) => setWidth(Math.max(320, Math.floor(es[0].contentRect.width))));
    ro.observe(el);
    return () => ro.disconnect();
  }, []);
  const ctx = (): CanvasRenderingContext2D | null => {
    const c = canvas.current;
    if (!c || !width) return null;
    const dpr = window.devicePixelRatio || 1;
    const pw = Math.round(width * dpr), ph = Math.round(height * dpr);
    if (c.width !== pw || c.height !== ph) { c.width = pw; c.height = ph; c.style.width = `${width}px`; c.style.height = `${height}px`; }
    const g = c.getContext("2d");
    g?.setTransform(dpr, 0, 0, dpr, 0, 0);
    return g;
  };
  return { wrap, canvas, width, ctx };
}

/** Mausrad (Zoom) ohne Seiten-Scroll: nicht-passiver Listener. */
function useWheel(ref: RefObject<HTMLCanvasElement | null>, onWheel: (dy: number) => void) {
  const cb = useRef(onWheel);
  cb.current = onWheel;
  useEffect(() => {
    const el = ref.current;
    if (!el) return;
    const h = (e: WheelEvent) => { e.preventDefault(); cb.current(e.deltaY); };
    el.addEventListener("wheel", h, { passive: false });
    return () => el.removeEventListener("wheel", h);
  }, [ref]);
}

function usePan(slotPx: number, setBack: (f: (b: number) => number) => void) {
  const drag = useRef<{ x: number; acc: number } | null>(null);
  return {
    down: (e: RPointerEvent<HTMLCanvasElement>) => { drag.current = { x: e.clientX, acc: 0 }; e.currentTarget.setPointerCapture(e.pointerId); },
    up: () => { drag.current = null; },
    move: (e: RPointerEvent<HTMLCanvasElement>) => {
      const d = drag.current;
      if (!d || !(e.buttons & 1)) return false;
      d.acc += e.clientX - d.x; d.x = e.clientX;
      const n = Math.trunc(d.acc / Math.max(2, slotPx));
      if (n) { d.acc -= n * slotPx; setBack((b) => Math.max(0, b + n)); }
      return true;
    },
  };
}

export interface CandleChartOpts { footprint: boolean; vwap: boolean; profile: boolean; pois: boolean }

export function NexusCandleChart(p: {
  id: string; frame: InstrumentFrame; tf: TfKey; height: number; opts: CandleChartOpts; marks: TradeMark[];
  anchor: number | null; hover: SyncHover; onHover: (h: SyncHover) => void; label: string;
}) {
  const { wrap, canvas, width, ctx } = useCanvas(p.height);
  const [slotPx, setSlotPx] = useState(p.tf === "M1" ? 9 : p.tf === "D" ? 26 : 12);
  const [back, setBack] = useState(0);
  const [mouse, setMouse] = useState<{ x: number; y: number } | null>(null);
  useEffect(() => { setBack(0); }, [p.tf]);
  const saved = useRef<number | null>(null);          // Zoom vor dem Footprint, beim Ausschalten zurück
  useEffect(() => {
    if (p.opts.footprint) setSlotPx((s) => { saved.current = s; return Math.max(s, 74); });
    else if (saved.current != null) { const s = saved.current; saved.current = null; setSlotPx(s); }
  }, [p.opts.footprint]);
  useWheel(canvas, (dy) => setSlotPx((s) => Math.max(2, Math.min(160, s * (dy > 0 ? 0.88 : 1.14)))));
  const pan = usePan(slotPx, setBack);
  const lay = useMemo(() => candleLayout(width || 640, p.height, p.opts.profile), [width, p.height, p.opts.profile]);
  const pm = useMemo(() => {
    const slots = Math.max(4, Math.floor((lay.R - lay.L) / slotPx));
    const base = { slots, back, vwap: p.opts.vwap };
    const pm0 = panelModel(p.frame, p.tf, base);
    if (p.tf === "D" || !p.marks.length) return pm0;
    const a = pm0.bFirst * pm0.tfSec * 1000, b = (pm0.bEnd + 1) * pm0.tfSec * 1000, cur = p.frame.sv.cursorMs;
    const extra: number[] = [];
    for (const m of p.marks) {
      const from = m.entryMs ?? m.decisionMs ?? cur, to = m.exitMs ?? cur;
      if (to < a || from > b) continue;
      for (const v of [m.entryTicks, m.stopTicks, m.targetTicks, m.exitTicks]) if (v != null) extra.push(v);
    }
    return extra.length ? panelModel(p.frame, p.tf, { ...base, extraPrices: extra }) : pm0;
  }, [p.frame, p.tf, lay, slotPx, back, p.opts.vwap, p.marks]);
  useEffect(() => {
    const g = ctx();
    if (!g) return;
    const local = p.hover.src === p.id && mouse != null;
    drawCandlePanel(g, p.frame, pm, { ...p.opts, anchorUtcMs: p.anchor, marks: p.marks, hover: { ms: p.hover.ms, x: mouse?.x, y: mouse?.y, local } }, lay);
  });
  const rect = (e: RPointerEvent<HTMLCanvasElement>) => { const r = e.currentTarget.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; };
  return (
    <div ref={wrap} className="relative w-full">
      <canvas
        ref={canvas}
        role="img"
        aria-label={`${p.label}: Kerzen ${p.tf}, Delta, CVD${p.opts.profile ? ", Volumenprofil" : ""} bis zum Cursor`}
        className="block w-full cursor-crosshair touch-none select-none"
        style={{ height: p.height }}
        onPointerDown={pan.down}
        onPointerUp={pan.up}
        onPointerMove={(e) => {
          const m = rect(e);
          setMouse(m);
          if (pan.move(e)) return;
          p.onHover({ ms: candleHoverMs(pm, lay, m.x), src: p.id });
        }}
        onPointerLeave={() => { setMouse(null); p.onHover({ ms: null, src: null }); }}
        onDoubleClick={() => setBack(0)}
      />
      {back > 0 && (
        <button type="button" className="cc-btn absolute right-[70px] top-2 !h-6 !px-2 text-[11px]" onClick={() => setBack(0)}>
          Zum Cursor ({back} {back === 1 ? "Kerze" : "Kerzen"} zurück)
        </button>
      )}
    </div>
  );
}

export function NexusRangeChart(p: {
  id: string; frame: InstrumentFrame; scale: string; height: number; anchor: number | null; hover: SyncHover; onHover: (h: SyncHover) => void; label: string;
}) {
  const { wrap, canvas, width, ctx } = useCanvas(p.height);
  const [slotPx, setSlotPx] = useState(11);
  const [back, setBack] = useState(0);
  const [mouse, setMouse] = useState<{ x: number; y: number } | null>(null);
  useEffect(() => { setBack(0); }, [p.scale]);
  useWheel(canvas, (dy) => setSlotPx((s) => Math.max(3, Math.min(60, s * (dy > 0 ? 0.88 : 1.14)))));
  const pan = usePan(slotPx, setBack);
  const lay = useMemo(() => rangeLayout(width || 640, p.height), [width, p.height]);
  const rs = useMemo(() => rangeStateOf(p.frame.iv, p.scale), [p.frame, p.scale]);
  const rv = useMemo(() => (rs ? rangeView(rs, Math.max(4, Math.floor((lay.R - lay.L) / slotPx)), back) : null), [rs, lay, slotPx, back]);
  useEffect(() => {
    const g = ctx();
    if (!g || !rv || !rs) return;
    const local = p.hover.src === p.id && mouse != null;
    const hk = local && mouse ? rangeHoverK(rv, lay, mouse.x) : p.hover.ms != null ? rxIndexAtTime(rs, p.hover.ms) : null;
    drawRangePanel(g, rv, p.frame.iv.tickSize, p.anchor, hk, { ms: p.hover.ms, x: mouse?.x, y: mouse?.y, local }, lay,
      `4RxV · Skala ${p.scale} (R = ${4 * Number(p.scale)} Ticks)${rs.consistent ? "" : " · Laufzustand widersprüchlich"}`);
  });
  if (!rs) return <div className="px-3 py-2 text-[12px] text-[var(--fg-faint)]">4RxV-Skala {p.scale} nicht im Paket.</div>;
  const rect = (e: RPointerEvent<HTMLCanvasElement>) => { const r = e.currentTarget.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; };
  return (
    <div ref={wrap} className="relative w-full">
      <canvas
        ref={canvas}
        role="img"
        aria-label={`${p.label}: 4RxV-Kerzen Skala ${p.scale} bis zum Cursor`}
        className="block w-full cursor-crosshair touch-none select-none"
        style={{ height: p.height }}
        onPointerDown={pan.down}
        onPointerUp={pan.up}
        onPointerMove={(e) => {
          const m = rect(e);
          setMouse(m);
          if (pan.move(e) || !rv) return;
          const k = rangeHoverK(rv, lay, m.x);
          const bar = k == null ? null : rv.bars.find((b) => b.k === k);
          p.onHover({ ms: bar ? bar.t0 : null, src: p.id });
        }}
        onPointerLeave={() => { setMouse(null); p.onHover({ ms: null, src: null }); }}
        onDoubleClick={() => setBack(0)}
      />
      {back > 0 && (
        <button type="button" className="cc-btn absolute right-[70px] top-2 !h-6 !px-2 text-[11px]" onClick={() => setBack(0)}>
          Zum Cursor ({back} zurück)
        </button>
      )}
    </div>
  );
}
