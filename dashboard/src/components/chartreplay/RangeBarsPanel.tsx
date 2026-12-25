// 4RxV-Panel des GENESIS-Trade-Replays (Studie 25): Einstiegschart nach Kerzenindex mit Zone, HA-Zellen, R/A/G, Fill,
// Stop-Treppe und Ausstieg sowie die Kerzenstatistik der Setup-Kerzen wie die ATAS-Cluster-Statistik. Alles kausal zum
// Replay-Cursor (außer „Zukunft zeigen“). Forschung, nur lesen, keine Orders.
import { useLayoutEffect, useMemo, useRef, useState } from "react";
import { cn } from "@/lib/utils";
import { etClock, pxText, type GtTrade } from "@/lib/genesisTrades";
import {
  barInfoLines, holdRange, rangeBarsAt, rxPriceRange, setupStats, STAT_ROWS, statText, visibleWindow, type HeldRange, type StatCol,
} from "@/lib/rangeBarsReplay";
import { drawRangeBars, rxLayoutOf, rxSlotAtX, RX_COL } from "./rangeBarsDraw";
import { Seg, Toggle } from "./genesisReplayControls";

const SLOT_OPTS = [40, 60, 90, 120];
const TAG_COL: Record<string, string> = { R: RX_COL.orange, A: RX_COL.yellow, "R+A": RX_COL.yellow, G: RX_COL.blue };
const TAG_BG: Record<string, string> = { R: "rgba(240,138,75,0.13)", A: "rgba(240,211,90,0.12)", "R+A": "rgba(240,211,90,0.12)", G: "rgba(78,164,245,0.14)" };

export function RangeBarsPanel({ trade, cursor, reveal }: { trade: GtTrade; cursor: number; reveal: boolean }) {
  const [slots, setSlots] = useState(60);
  const [show, setShow] = useState({ swings: trade.setup?.exit === "X1", trail: true });
  const [hover, setHover] = useState<{ x: number; y: number } | null>(null);
  const at = useMemo(() => rangeBarsAt(trade, cursor, reveal), [trade, cursor, reveal]);
  const win = visibleWindow(Math.max(0, at.cur), slots);
  const vis = useMemo(() => at.bars.filter((b) => b.k >= win.first && b.k < win.first + win.slots), [at, win.first, win.slots]);
  const stats = useMemo(() => setupStats(trade, cursor, reveal), [trade, cursor, reveal]);

  // Preisbereich mit Hysterese, kausal (rückwärts neu; ohne bekannte Preise keine Preisachse)
  const rangeRef = useRef<HeldRange | null>(null);
  const key = `${trade.id}|${slots}|${reveal}`;
  const priceRange = holdRange(rangeRef.current, key, rxPriceRange(trade, vis, cursor, reveal), cursor);
  rangeRef.current = priceRange ? { key, r: priceRange, t: cursor } : null;

  const wrapRef = useRef<HTMLDivElement | null>(null);
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const [width, setWidth] = useState(900);
  useLayoutEffect(() => {
    const el = wrapRef.current; if (!el) return;
    const ro = new ResizeObserver((es) => setWidth(Math.max(480, Math.floor(es[0].contentRect.width))));
    ro.observe(el); return () => ro.disconnect();
  }, []);
  const height = Math.round(Math.min(520, Math.max(360, width * 0.4)));
  const lay = useMemo(() => rxLayoutOf(width, height), [width, height]);
  const hoverLines = useMemo(() => {
    if (!hover || hover.x < lay.L || hover.x > lay.R || hover.y < lay.T || hover.y > lay.dB) return [];
    const k = rxSlotAtX(lay, win.first, win.slots, hover.x);
    const st = at.bars.find((b) => b.k === k);
    return st ? barInfoLines(trade, st) : [];
  }, [hover, lay, win.first, win.slots, at, trade]);
  useLayoutEffect(() => {
    const cv = canvasRef.current; if (!cv) return;
    const dpr = window.devicePixelRatio || 1;
    if (cv.width !== Math.round(width * dpr) || cv.height !== Math.round(height * dpr)) { cv.width = Math.round(width * dpr); cv.height = Math.round(height * dpr); }
    const ctx = cv.getContext("2d"); if (!ctx) return;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    drawRangeBars(ctx, { trade, cursor, reveal, at, first: win.first, slots: win.slots, priceRange, show, hover: hover ? { ...hover, lines: hoverLines } : null }, lay);
  });
  const local = (e: React.MouseEvent) => { const r = (e.target as HTMLElement).getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; };
  const su = trade.setup;

  return (
    <div className="space-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="gtr-rangebars">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
        <span className="text-[12.5px] font-semibold text-[var(--fg)]">4RxV-Einstiegschart</span>
        <Seg label="Kerzen" value={slots} onChange={setSlots} options={SLOT_OPTS.map((x) => ({ v: x, t: String(x) }))} />
        <Toggle on={show.swings} onChange={(x) => setShow({ ...show, swings: x })}>Swings (X1)</Toggle>
        {(trade.execution.trailReq?.length ?? 0) > 0 && <Toggle on={show.trail} onChange={(x) => setShow({ ...show, trail: x })}>Trail-Anforderungen</Toggle>}
        {su && <span className="text-[11px] text-[var(--fg-dim)]">Zone {su.zone.kind} {pxText(su.zone.lo, trade.tickSize)}–{pxText(su.zone.hi, trade.tickSize)}{su.zone.fromMs != null ? ` gültig ab ${etClock(su.zone.fromMs)} ET` : ""}</span>}
      </div>
      <div ref={wrapRef}>
        <canvas ref={canvasRef} style={{ width: `${width}px`, height: `${height}px`, display: "block", cursor: "crosshair" }}
          role="img" aria-label={`4RxV-Kerzen ${trade.day}, Stand ${etClock(cursor)} ET`} data-testid="gtr-rangebars-canvas"
          onMouseMove={(e) => setHover(local(e))} onMouseLeave={() => setHover(null)} />
      </div>
      <p className="text-[10.5px] leading-relaxed text-[var(--fg-faint)]">
        <span style={{ color: RX_COL.up }}>hohl = steigend</span> · <span style={{ color: RX_COL.down }}>gefüllt = fallend</span> ·
        <span style={{ color: RX_COL.up }}> A grün = Bid unten absorbiert (Long)</span> · <span style={{ color: RX_COL.down }}>A rot = Ask oben absorbiert (Short)</span> ·
        <span style={{ color: RX_COL.orange }}> R Retest (Berührung)</span> · <span style={{ color: RX_COL.yellow }}>A Absorption (Kerzenschluss)</span> ·
        <span style={{ color: RX_COL.blue }}> G Aggression = Entscheidung</span> · <span style={{ color: RX_COL.down }}>Stop-Treppe</span>
        {(trade.execution.trailReq?.length ?? 0) > 0 && <> · <span style={{ color: RX_COL.down }}>◇ Trail-Anforderung (je neuer Kandidat; greift erst nach Auslösen des Break-even – frühere Anforderungen dann nachträglich –, frühestens 100 ms nach der Anforderung, nur Verbesserungen)</span></>}
        {" "}· Swings: rot = letztes bestätigtes Swing-Hoch, grün = Swing-Tief (je Kerze der Stand beim Schluss der Vorkerze).
        Delta-Zeile: Balken = Delta je Kerze, Docht = Min/Max-Delta, gelbe Striche = ±Q80 |Δ| der 100 Vorkerzen, Zahl bei |Δ| ≥ Q80.
        Die laufende Kerze wird aus den Tape-Trades bis zum Cursor auf dem 4-Tick-Raster gebaut; HA-Zellen, Schluss und Statistik erst mit dem brechenden Trade.
      </p>
      {stats.length > 0 && <StatsTable stats={stats} tickSize={trade.tickSize} />}
    </div>
  );
}

function StatsTable({ stats, tickSize }: { stats: StatCol[]; tickSize: number }) {
  return (
    <div className="overflow-x-auto" data-testid="gtr-rangebars-stats">
      <div className="mb-1 flex flex-wrap items-baseline justify-between gap-2">
        <span className="text-[12px] font-semibold text-[var(--fg)]">Kerzenstatistik 4RxV (wie ATAS-Cluster-Statistik) · Setup-Kerzen R − 3 bis G + 4</span>
        <span className="text-[10.5px] text-[var(--fg-faint)]">Werte erst ab Kerzenschluss · fett = |Δ| ≥ Q80 in Trade-Richtung · HA-Zelle: A-Spalte = Zelle der Engine, sonst größte in Zone ± 4 Ticks (+n = weitere)</span>
      </div>
      <table className="w-full min-w-[640px] table-fixed border-collapse text-[11px]">
        <thead>
          <tr>
            <th className="w-[124px] py-0.5 pr-2 text-left font-normal text-[var(--fg-faint)]">Kerze</th>
            {stats.map((c) => (
              <th key={c.k} className={cn("mono py-0.5 text-center font-semibold", c.future && "opacity-40")} style={{ color: c.tag ? TAG_COL[c.tag] : "var(--fg-dim)", background: c.tag ? TAG_BG[c.tag] : undefined }}>{c.label}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {STAT_ROWS.map((name, r) => (
            <tr key={name} className="border-t border-[var(--line)]">
              <td className="py-0.5 pr-2 text-[var(--fg-dim)]">{name}</td>
              {stats.map((c) => {
                const s = statText(c, r, tickSize);
                const col = !c.known ? "var(--fg-faint)" : r === 1 && c.delta != null ? (c.delta > 0 ? RX_COL.up : c.delta < 0 ? RX_COL.down : "var(--fg)") : r === 2 || r === 3 ? "var(--fg-dim)" : "var(--fg)";
                return (
                  <td key={c.k} className={cn("mono py-0.5 text-center", r === 1 && c.aggr && "font-bold", c.future && "opacity-40")} style={{ color: col, background: c.tag ? TAG_BG[c.tag] : undefined }}
                    title={c.future ? "nach dem Cursor („Zukunft zeigen“)" : undefined}>{s}</td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
