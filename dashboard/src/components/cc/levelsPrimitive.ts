// Kommandozentrale – Chart-Overlay für Strategie-Level (Linien/Zonen) als lightweight-charts-Primitive.
// Kein Lookahead: Level mit fromUtc/toUtc werden nur in ihrem Zeitraum gezeichnet; ein Level, das nach der letzten
// Kerze beginnt, wird nicht gezeichnet. Zonen leuchten auf, wenn der Markt nahe ist.
import type { IPrimitivePaneRenderer, IPrimitivePaneView, ISeriesApi, ISeriesPrimitive, ISeriesPrimitiveAxisView, IChartApi, Logical, SeriesAttachedParameter, SeriesType, Time } from "lightweight-charts";
import type { ChartLevel } from "@/lib/ccApi";
import { isNear, levelSpanMs } from "@/lib/cc/levels";

type Target = Parameters<IPrimitivePaneRenderer["draw"]>[0];

export const LEVEL_COLORS: Record<ChartLevel["kind"], string> = {
  poc: "#f0c35a",
  zone: "#2fd3c6",
  trigger: "#38b6f0",
  entry: "#e8eef5",
  stop: "#f0566a",
  target: "#26c79a",
  range: "#7f95ad",
  vwap: "#b6a8f5",
  level: "#9fb2c6",
  exit: "#e8eef5",
  invalidation: "#f59e3b",
};

export interface TimeIndex {
  /** Kerzenstart in ms je Index (aufsteigend) */
  startMs: number[];
  /** Kerzenende (ms, exklusiv) der letzten Kerze */
  endMs: number | null;
}

export class LevelsPrimitive implements ISeriesPrimitive<Time> {
  private chart: IChartApi | null = null;
  private series: ISeriesApi<SeriesType> | null = null;
  private request: (() => void) | null = null;
  levels: ChartLevel[] = [];
  price: number | null = null;
  index: TimeIndex = { startMs: [], endMs: null };
  /** vertikale Markierung (Sprung aus dem Feed) */
  marker: { ms: number; until: number } | null = null;

  attached(p: SeriesAttachedParameter<Time, SeriesType>) {
    this.chart = p.chart as IChartApi;
    this.series = p.series as ISeriesApi<SeriesType>;
    this.request = p.requestUpdate;
  }
  detached() { this.chart = null; this.series = null; this.request = null; }
  update() { this.request?.(); }

  /** Marktzeit → logischer Index (mit Anteil innerhalb der Kerze). */
  logicalOf(ms: number): number | null {
    const s = this.index.startMs;
    if (!s.length) return null;
    if (ms < s[0]) return -0.5;
    let lo = 0, hi = s.length - 1;
    while (lo < hi) { const m = (lo + hi + 1) >> 1; if (s[m] <= ms) lo = m; else hi = m - 1; }
    const next = lo + 1 < s.length ? s[lo + 1] : this.index.endMs ?? s[lo] + 60_000;
    const frac = next > s[lo] ? Math.min(1, (ms - s[lo]) / (next - s[lo])) : 0;
    return lo + frac - 0.5;
  }

  private xOf(ms: number): number | null {
    const l = this.logicalOf(ms);
    if (l == null || !this.chart) return null;
    return this.chart.timeScale().logicalToCoordinate(l as Logical);
  }

  paneViews(): readonly IPrimitivePaneView[] {
    return [{ zOrder: () => "normal", renderer: () => ({ draw: (t: Target) => this.draw(t) }) }];
  }

  priceAxisViews(): readonly ISeriesPrimitiveAxisView[] {
    const s = this.series;
    if (!s) return [];
    const lastMs = this.index.startMs.length ? this.index.startMs[this.index.startMs.length - 1] : null;
    const out: ISeriesPrimitiveAxisView[] = [];
    for (const l of this.levels) {
      if (l.category !== "decision" || l.price == null || lastMs == null) continue;
      const { from, to } = levelSpanMs(l);
      if ((from != null && from > (this.index.endMs ?? lastMs)) || (to != null && to < lastMs)) continue;
      const y = s.priceToCoordinate(l.price);
      if (y == null) continue;
      const color = LEVEL_COLORS[l.kind] ?? "#9fb2c6";
      out.push({ coordinate: () => y, text: () => l.price!.toFixed(2).replace(".", ","), textColor: () => "#07111f", backColor: () => color, visible: () => true, tickVisible: () => true });
    }
    return out;
  }

  private draw(target: Target) {
    const s = this.series, c = this.chart;
    if (!s || !c || !this.index.startMs.length) return;
    const lastStart = this.index.startMs[this.index.startMs.length - 1];
    const dataEnd = this.index.endMs ?? lastStart;
    target.useBitmapCoordinateSpace(({ context: ctx, bitmapSize, horizontalPixelRatio: hr, verticalPixelRatio: vr }) => {
      ctx.save();
      ctx.font = `${Math.round(10 * vr)}px "JetBrains Mono", monospace`;
      ctx.textBaseline = "middle";
      const W = bitmapSize.width;
      for (const l of this.levels) {
        const { from, to } = levelSpanMs(l);
        if (from != null && from > dataEnd) continue; // beginnt erst nach den vorhandenen Daten → kein Lookahead
        const x0 = from == null ? 0 : Math.max(0, (this.xOf(from) ?? 0) * hr);
        const x1 = to == null ? W : Math.min(W, (this.xOf(to) ?? W / hr) * hr);
        if (x1 <= x0) continue;
        const color = LEVEL_COLORS[l.kind] ?? "#9fb2c6";
        const near = to == null && isNear(l, this.price, l.kind === "zone" ? 4 : 6);
        const alpha = l.category === "history" ? 0.45 : l.category === "analysis" ? 0.75 : 1;
        ctx.globalAlpha = alpha;
        let labelY: number | null = null;
        if (l.upper != null && l.lower != null) {
          const ya = s.priceToCoordinate(l.upper), yb = s.priceToCoordinate(l.lower);
          if (ya == null || yb == null) continue;
          const top = Math.min(ya, yb) * vr, h = Math.max(1, Math.abs(yb - ya) * vr);
          ctx.fillStyle = hexA(color, near ? 0.2 : 0.09);
          ctx.fillRect(x0, top, x1 - x0, h);
          ctx.strokeStyle = hexA(color, near ? 0.9 : 0.45);
          ctx.lineWidth = Math.max(1, Math.round(hr));
          ctx.setLineDash([]);
          ctx.strokeRect(x0 + 0.5, top + 0.5, x1 - x0 - 1, h - 1);
          labelY = top + Math.min(h / 2, 9 * vr);
        } else if (l.price != null) {
          const y = s.priceToCoordinate(l.price);
          if (y == null) continue;
          const yy = Math.round(y * vr) + 0.5;
          ctx.strokeStyle = color;
          ctx.lineWidth = Math.max(1, Math.round((near ? 2 : 1) * hr));
          ctx.setLineDash(l.category === "decision" ? [] : l.category === "analysis" ? [5 * hr, 4 * hr] : [2 * hr, 3 * hr]);
          ctx.beginPath(); ctx.moveTo(x0, yy); ctx.lineTo(x1, yy); ctx.stroke();
          labelY = yy;
        }
        if (labelY != null) {
          const text = l.label;
          const tw = ctx.measureText(text).width, pad = 4 * hr, bh = 14 * vr;
          const lx = Math.max(x0 + 2 * hr, x1 - tw - pad * 2 - 6 * hr);
          ctx.setLineDash([]);
          ctx.fillStyle = "rgba(9, 18, 31, 0.88)";
          ctx.fillRect(lx, labelY - bh / 2, tw + pad * 2, bh);
          ctx.fillStyle = color;
          ctx.fillText(text, lx + pad, labelY + 0.5);
        }
      }
      if (this.marker && Date.now() < this.marker.until) {
        const x = this.xOf(this.marker.ms);
        if (x != null) {
          ctx.globalAlpha = 0.9;
          ctx.strokeStyle = "#2fd3c6";
          ctx.lineWidth = Math.max(1, Math.round(hr));
          ctx.setLineDash([3 * hr, 3 * hr]);
          ctx.beginPath(); ctx.moveTo(Math.round(x * hr) + 0.5, 0); ctx.lineTo(Math.round(x * hr) + 0.5, bitmapSize.height); ctx.stroke();
        }
      }
      ctx.restore();
    });
  }
}

function hexA(hex: string, a: number): string {
  const n = parseInt(hex.slice(1), 16);
  return `rgba(${(n >> 16) & 255}, ${(n >> 8) & 255}, ${n & 255}, ${a})`;
}
