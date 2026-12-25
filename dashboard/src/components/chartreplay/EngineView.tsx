// Engine-Ansicht im Dashboard: dieselbe Darstellung wie die Engine-GIFs (alle Kontextebenen, Tick für Tick, 4RxV mit live
// mitlaufendem Delta/Min/Max, Protokoll), dazu Maus (Rad = Zoom, Ziehen = Verschieben, Klick = Cursor, Doppelklick = Ansicht
// zurücksetzen), Abspielen im GIF-Tempo oder als exakte GIF-Bildfolge, Sprünge zu den Phasen und Ebenen-Schalter.
// Alles kausal bis zum Cursor. Forschung, nur lesen, keine Orders.
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { Pause, Play, RotateCcw, SkipBack, SkipForward } from "lucide-react";
import { cn } from "@/lib/utils";
import { MIN_MS, etClock, minuteCandles, profileAt } from "@/lib/genesisTrades";
import { rangeBarsAt } from "@/lib/rangeBarsReplay";
import {
  autoSpeed, candlesAt, defaultView, flipLive, followView, framePlan, panView, phases, vwapAt, zoomView, type EvTrade, type EvView, type Frame,
} from "@/lib/engineView";
import { drawEngineView, EV_A, EV_B, EV_H, EV_W, inRect, msOfX, type EvLayers } from "./engineViewDraw";
import { btn, Seg, Toggle } from "./genesisReplayControls";

type SpeedSel = "gif" | "auto" | "1" | "5" | "20" | "100";
const SPEEDS: { v: SpeedSel; t: string }[] = [
  { v: "gif", t: "wie GIF" }, { v: "auto", t: "Auto" }, { v: "1", t: "1×" }, { v: "5", t: "5×" }, { v: "20", t: "20×" }, { v: "100", t: "100×" },
];
type Props = { trade: EvTrade; title: string; summary: string[]; kiosk?: boolean };
type EvHook = { id: string; plan: () => Frame[]; grab: (ms: number) => Promise<string> };

export function EngineView({ trade, title, summary, kiosk = false }: Props) {
  const tr = trade, su = tr.setup;
  const ph = useMemo(() => phases(tr), [tr]);
  const bounds = useMemo(() => ({ start: tr.tape.startMs, end: tr.tape.endMs }), [tr]);
  const [cursor, setCursor] = useState(() => ph[0].ms);
  const cursorRef = useRef(cursor); cursorRef.current = cursor;
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState<SpeedSel>("auto");
  const [view, setView] = useState<EvView>(() => defaultView(tr));
  const [spanB, setSpanB] = useState(90_000);
  const [layers, setLayers] = useState<EvLayers>({ zones: true, levels: true, vwap: true, profile: true, bubbles: true });
  const [hover, setHover] = useState<{ x: number; y: number } | null>(null);
  const plan = useMemo(() => framePlan(tr), [tr]);
  const all = useMemo(() => minuteCandles(tr.fp), [tr]);
  const seek = useCallback((ms: number) => setCursor(Math.max(bounds.start, Math.min(bounds.end, Math.round(ms)))), [bounds]);

  // Abspielen: exakte GIF-Bildfolge (Halt an den Phasen, Flip Tick für Tick) oder kontinuierlich (Auto = Zeitlupe um den Flip)
  useEffect(() => {
    if (!playing) return;
    if (speed === "gif") {
      let i = plan.findIndex((f) => f.ms > cursorRef.current), to = 0;
      if (i < 0) { setPlaying(false); return; }
      const step = () => {
        if (i >= plan.length) { setPlaying(false); return; }
        const f = plan[i++]; seek(f.ms); to = window.setTimeout(step, f.dur);
      };
      step();
      return () => clearTimeout(to);
    }
    let raf = 0, last = performance.now();
    const loop = (now: number) => {
      const dt = Math.min(250, now - last); last = now;
      const c = cursorRef.current, f = speed === "auto" ? autoSpeed(tr, c) : Number(speed), n = c + dt * f;
      if (n >= bounds.end) { seek(bounds.end); setPlaying(false); return; }
      seek(n); raf = requestAnimationFrame(loop);
    };
    raf = requestAnimationFrame(loop);
    return () => cancelAnimationFrame(raf);
  }, [playing, speed, plan, tr, bounds.end, seek]);
  useEffect(() => { if (playing) setView((v) => followView(v, cursor)); }, [playing, cursor]);

  // Canvas (logisch 1280 × 820, auf die Breite skaliert; Kiosk = 1:1 für die GIF-Aufnahme)
  const wrapRef = useRef<HTMLDivElement | null>(null);
  const cvRef = useRef<HTMLCanvasElement | null>(null);
  const [width, setWidth] = useState(kiosk ? EV_W : 1100);
  useLayoutEffect(() => {
    if (kiosk) return;
    const el = wrapRef.current; if (!el) return;
    const ro = new ResizeObserver((es) => setWidth(Math.max(640, Math.floor(es[0].contentRect.width))));
    ro.observe(el); return () => ro.disconnect();
  }, [kiosk]);
  const scale = width / EV_W, height = Math.round(EV_H * scale);

  const candles = useMemo(() => candlesAt(tr, cursor, all), [tr, cursor, all]);
  const bars = useMemo(() => rangeBarsAt(tr, cursor), [tr, cursor]);
  const flip = useMemo(() => flipLive(tr, cursor), [tr, cursor]);
  const profile = useMemo(() => (tr.ctx && cursor > tr.ctx.rthStartMs ? profileAt(tr.fp, tr.tape, tr.ctx.rthStartMs, tr.ctx.rthEndMs, cursor) : null), [tr, cursor]);
  const vwap = vwapAt(tr, cursor);
  const pending = useRef<{ ms: number; resolve: (s: string) => void } | null>(null);
  useLayoutEffect(() => {
    const cv = cvRef.current; if (!cv) return;
    const dpr = kiosk ? 1 : window.devicePixelRatio || 1;
    const W = Math.round(width * dpr), H = Math.round(height * dpr);
    if (cv.width !== W || cv.height !== H) { cv.width = W; cv.height = H; }
    const c = cv.getContext("2d"); if (!c) return;
    c.setTransform(dpr * scale, 0, 0, dpr * scale, 0, 0);
    drawEngineView(c, { tr, ms: cursor, view, spanB, layers, hover, candles, bars, flip, profile, vwap, title, summary, kiosk });
    const p = pending.current;
    if (p && p.ms === cursor) { pending.current = null; p.resolve(cv.toDataURL("image/png")); }
  });

  // Aufnahme-Haken (nur Kiosk): Bildplan lesen, Cursor setzen und das gezeichnete Bild holen
  useEffect(() => {
    if (!kiosk) return;
    const w = window as unknown as { __ev?: EvHook };
    w.__ev = {
      id: tr.id, plan: () => plan,
      grab: (ms: number) => new Promise<string>((resolve) => {
        const t = Math.max(bounds.start, Math.min(bounds.end, Math.round(ms)));
        if (t === cursorRef.current && cvRef.current) { resolve(cvRef.current.toDataURL("image/png")); return; }
        pending.current = { ms: t, resolve }; setPlaying(false); setCursor(t);
      }),
    };
    return () => { delete w.__ev; };
  }, [kiosk, plan, tr, bounds]);

  // Maus
  const logical = (e: { clientX: number; clientY: number }) => {
    const r = cvRef.current!.getBoundingClientRect();
    return { x: ((e.clientX - r.left) / r.width) * EV_W, y: ((e.clientY - r.top) / r.height) * EV_H };
  };
  const drag = useRef<{ x: number; moved: boolean; view: EvView } | null>(null);
  useEffect(() => {
    const cv = cvRef.current; if (!cv || kiosk) return;
    const onWheel = (e: WheelEvent) => {
      const p = logical(e), f = e.deltaY > 0 ? 1.2 : 1 / 1.2;
      if (inRect(EV_A, p.x, p.y)) { e.preventDefault(); setView((v) => zoomView(v, msOfX(v, Math.max(EV_A.px0, Math.min(EV_A.px1, p.x))), f)); }
      else if (inRect(EV_B, p.x, p.y)) { e.preventDefault(); setSpanB((s) => Math.max(10_000, Math.min(20 * MIN_MS, Math.round(s * f)))); }
    };
    cv.addEventListener("wheel", onWheel, { passive: false });
    return () => cv.removeEventListener("wheel", onWheel);
  });
  const stepTick = (dir: number) => {
    const tk = tr.tape.ticks.t, rel = cursor - tr.tape.startMs;
    if (dir > 0) { const i = tk.findIndex((t) => t > rel); seek(i >= 0 && tk[i] - rel <= 5000 ? tr.tape.startMs + tk[i] : cursor + 1000); }
    else { let j = -1; for (let i = 0; i < tk.length && tk[i] < rel; i++) j = i; seek(j >= 0 && rel - tk[j] <= 5000 ? tr.tape.startMs + tk[j] : cursor - 1000); }
  };
  const jump = (ms: number) => { setPlaying(false); seek(ms); setView((v) => (ms >= v.from && ms <= v.to ? v : followView({ ...v, from: ms, to: ms + (v.to - v.from) }, ms))); };
  const watchFlip = () => { if (!su) return; seek(su.absorptionMs); setSpeed((s) => (s === "gif" ? s : "auto")); setPlaying(true); };

  const canvas = (
    <canvas ref={cvRef} style={{ width: `${width}px`, height: `${height}px`, display: "block", cursor: drag.current?.moved ? "grabbing" : "crosshair" }}
      role="img" aria-label={`Engine-Ansicht ${tr.study} ${tr.day}, Stand ${etClock(cursor)} ET`} data-testid="ev-canvas"
      onMouseMove={(e) => {
        const p = logical(e); setHover(p);
        const d = drag.current; if (!d) return;
        const dx = p.x - d.x; if (Math.abs(dx) > 3) d.moved = true;
        if (d.moved) setView(panView(d.view, (-dx * (d.view.to - d.view.from)) / (EV_A.px1 - EV_A.px0)));
      }}
      onMouseLeave={() => { setHover(null); drag.current = null; }}
      onMouseDown={(e) => { const p = logical(e); if (inRect(EV_A, p.x, p.y)) drag.current = { x: p.x, moved: false, view }; }}
      onMouseUp={(e) => {
        const d = drag.current, p = logical(e); drag.current = null;
        if (d && !d.moved && p.x >= EV_A.px0 && p.x <= EV_A.px1) { setPlaying(false); seek(msOfX(view, p.x)); }
      }}
      onDoubleClick={() => setView(defaultView(tr))} />
  );
  if (kiosk) return <div data-testid="engine-view-kiosk" style={{ width: EV_W }}>{canvas}</div>;

  return (
    <div className="space-y-2" data-testid="engine-view">
      <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-2 py-1.5" data-testid="ev-transport">
        <button className={btn} onClick={() => jump(bounds.start)} aria-label="Zum Anfang"><SkipBack className="h-3.5 w-3.5" /></button>
        <button className={btn} onClick={() => { setPlaying(false); stepTick(-1); }} title="Vorheriger Tick (←)">‹ Tick</button>
        <button className={cn(btn, "border-[var(--cyan)] text-[var(--cyan)]")} onClick={() => setPlaying((p) => !p)} aria-label={playing ? "Pause" : "Abspielen"} data-testid="ev-play">
          {playing ? <Pause className="h-3.5 w-3.5" /> : <Play className="h-3.5 w-3.5" />}
        </button>
        <button className={btn} onClick={() => { setPlaying(false); stepTick(1); }} title="Nächster Tick (→)">Tick ›</button>
        <button className={btn} onClick={() => jump(bounds.end)} aria-label="Zum Ende"><SkipForward className="h-3.5 w-3.5" /></button>
        <Seg label="Tempo" value={speed} onChange={setSpeed} options={SPEEDS} />
        <span className="mx-1 h-5 w-px bg-[var(--line-2)]" />
        {ph.filter((p) => p.key !== "start" && p.key !== "end").map((p) => (
          <button key={p.key} className={btn} onClick={() => jump(p.ms)} title={`${p.label} ${etClock(p.ms, true)} ET`}>{p.label}</button>
        ))}
        {su && <button className={cn(btn, "border-[var(--gold)] text-[var(--gold)]")} onClick={watchFlip} title="Ab Absorptionsschluss abspielen: Delta/Min/Max laufen Tick für Tick mit">Flip ansehen ▶</button>}
        <input type="range" className="min-w-[160px] flex-1 accent-[var(--cyan)]" min={bounds.start} max={bounds.end} step={100} value={cursor}
          onChange={(e) => { setPlaying(false); seek(Number(e.target.value)); }} aria-label="Replay-Position" />
        <span className="mono w-[104px] text-right text-[12px] text-[var(--fg)]">{etClock(cursor, true)}</span>
      </div>
      <div className="flex flex-wrap items-center gap-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-2 py-1.5">
        <span className="text-[10.5px] uppercase tracking-wide text-[var(--fg-faint)]">Ebenen</span>
        <Toggle on={layers.zones} onChange={(x) => setLayers({ ...layers, zones: x })}>Zonen (HVN/LVN/Setup)</Toggle>
        <Toggle on={layers.levels} onChange={(x) => setLayers({ ...layers, levels: x })}>Vortag/Overnight/Vorwoche</Toggle>
        <Toggle on={layers.vwap} onChange={(x) => setLayers({ ...layers, vwap: x })}>VWAP</Toggle>
        <Toggle on={layers.profile} onChange={(x) => setLayers({ ...layers, profile: x })}>RTH-Profil</Toggle>
        <Toggle on={layers.bubbles} onChange={(x) => setLayers({ ...layers, bubbles: x })}>Bubbles</Toggle>
        <button className={cn(btn, "ml-auto")} onClick={() => { setView(defaultView(tr)); setSpanB(90_000); }} title="Ansicht zurücksetzen (Doppelklick)">
          <RotateCcw className="mr-1 inline h-3.5 w-3.5" />Ansicht
        </button>
      </div>
      <div ref={wrapRef} className="overflow-hidden rounded-lg border border-[var(--line)] bg-[#191919]" tabIndex={0} data-testid="ev-chart"
        onKeyDown={(e) => {
          if (e.key === " ") { e.preventDefault(); setPlaying((p) => !p); }
          else if (e.key === "ArrowRight" || e.key === "ArrowLeft") {
            e.preventDefault(); setPlaying(false);
            if (e.shiftKey) seek(cursor + (e.key === "ArrowRight" ? 1 : -1) * MIN_MS); else stepTick(e.key === "ArrowRight" ? 1 : -1);
          }
        }}>
        {canvas}
      </div>
      <p className="text-[11px] text-[var(--fg-faint)]">
        Engine-Ansicht: genau die Bausteine der Studie, nur bis zum Cursor. Oben Rad = Zoom um die Maus, Ziehen = verschieben, Klick = Cursor dorthin,
        Doppelklick = zurücksetzen; unten links Rad = Länge des Tick-Fensters. „wie GIF“ spielt die Bildfolge der Engine-GIFs ab (Halt an Retest,
        Absorption, Entscheidung, Fill, Ausstieg; Flip Tick für Tick), „Auto“ läuft flüssig mit Zeitlupe um den Flip. Delta/Min/Max der laufenden
        4RxV-Kerze werden aus vollen Einzeltrades nachgerechnet; wo nur Zeit-Buckets exportiert sind, steht „–“.
      </p>
    </div>
  );
}
