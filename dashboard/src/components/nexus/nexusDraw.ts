// PROJECT NEXUS – Canvas-Zeichnung der Kerzen-/Footprint-Panels und der 4RxV-Panels. Zeichnet nur, was das Panel-Modell
// (aus der kausalen Sicht) liefert; Trades/Marker kommen bereits am Cursor gefiltert herein.
import {
  compact, footprintOf, pxText, rxBarAt, rxCount, timeLabel,
  type Candle, type InstrumentFrame, type PanelModel, type Poi, type Profile, type RangeState, type RxBar,
} from "../../lib/nexus/nexusView.ts";

export const NX = {
  bg: "#071426", grid: "rgba(29,54,84,0.55)", axis: "#1d3654", text: "#a9c3cf", faint: "#6b8399", white: "#eefcf6",
  up: "#3cf0a0", down: "#f0566a", vwap: "#d28e05", vwapRth: "#e24d8b", cvd: "#c9d7e0", bot: "#9887ef", user: "#338ced",
  now: "rgba(238,252,246,0.38)", cross: "rgba(238,252,246,0.6)", rth: "rgba(240,195,90,0.10)",
};
const FONT = "JetBrains Mono, ui-monospace, monospace";

/** Trade-Markierung (Bot oder Mensch), bereits kausal gefiltert. Preise in Ticks, Zeiten in ms ab Sitzungsbeginn. */
export interface TradeMark {
  who: "bot" | "user"; side: 1 | -1;
  decisionMs: number | null; entryMs: number | null; entryTicks: number | null;
  stopTicks: number | null; targetTicks: number | null; exitMs: number | null; exitTicks: number | null;
}

export interface Hover { ms: number | null; x?: number; y?: number; local?: boolean }

const txt = (ctx: CanvasRenderingContext2D, s: string, x: number, y: number, col: string, size = 10, align: CanvasTextAlign = "left", base: CanvasTextBaseline = "middle", bold = false) => {
  ctx.fillStyle = col; ctx.font = `${bold ? "600 " : ""}${size}px ${FONT}`; ctx.textAlign = align; ctx.textBaseline = base; ctx.fillText(s, x, y);
};
/** Kurztext mit Hintergrund (bleibt über Kerzen lesbar). */
const tag = (ctx: CanvasRenderingContext2D, s: string, x: number, y: number) => {
  ctx.font = `9px ${FONT}`;
  ctx.fillStyle = "rgba(7,20,38,0.85)"; ctx.fillRect(x - 2, y - 6, ctx.measureText(s).width + 4, 12);
  txt(ctx, s, x, y, NX.faint, 9);
};
const hline = (ctx: CanvasRenderingContext2D, x0: number, x1: number, y: number, col: string, w = 1, dash: number[] = []) => {
  ctx.save(); ctx.strokeStyle = col; ctx.lineWidth = w; ctx.setLineDash(dash); ctx.beginPath();
  ctx.moveTo(x0, Math.round(y) + 0.5); ctx.lineTo(x1, Math.round(y) + 0.5); ctx.stroke(); ctx.restore();
};
const vline = (ctx: CanvasRenderingContext2D, x: number, y0: number, y1: number, col: string, w = 1, dash: number[] = []) => {
  ctx.save(); ctx.strokeStyle = col; ctx.lineWidth = w; ctx.setLineDash(dash); ctx.beginPath();
  ctx.moveTo(Math.round(x) + 0.5, y0); ctx.lineTo(Math.round(x) + 0.5, y1); ctx.stroke(); ctx.restore();
};
function tipBox(ctx: CanvasRenderingContext2D, lines: string[], x: number, y: number, W: number, H: number) {
  ctx.font = `10.5px ${FONT}`;
  const w = Math.max(...lines.map((l) => ctx.measureText(l).width)) + 14, h = lines.length * 14 + 8;
  let bx = x + 14, by = y + 10;
  if (bx + w > W - 4) bx = x - w - 14;
  if (by + h > H - 4) by = H - h - 4;
  bx = Math.max(4, bx); by = Math.max(4, by);
  ctx.fillStyle = "rgba(7,20,38,0.94)"; ctx.strokeStyle = NX.axis; ctx.lineWidth = 1;
  ctx.fillRect(bx, by, w, h); ctx.strokeRect(bx + 0.5, by + 0.5, w - 1, h - 1);
  lines.forEach((l, i) => txt(ctx, l, bx + 7, by + 11 + i * 14, i === 0 ? NX.white : NX.text, 10.5));
}

/** „Schöne“ Schrittweite in Ticks für ca. `n` Linien. */
function niceStep(spanTicks: number, n: number): number {
  const raw = Math.max(1, spanTicks / n), p = 10 ** Math.floor(Math.log10(raw));
  for (const m of [1, 2, 2.5, 4, 5, 10]) if (m * p >= raw) return Math.max(1, Math.round(m * p));
  return Math.round(10 * p);
}
const NICE_BUCKETS = [1, 2, 3, 4, 5, 6, 10, 12, 15, 20, 30, 45, 60, 90, 120, 180, 240, 360, 720, 1440];

// ------------------------------------------------------------------------------------------------ Kerzen-Panel

export interface CandleLayout { W: number; H: number; L: number; R: number; pL: number; axisX: number; T: number; pB: number; dT: number; dB: number; cT: number; cB: number; xB: number }

export function candleLayout(W: number, H: number, profile: boolean): CandleLayout {
  const axisX = W - 64, profW = profile ? Math.min(96, Math.max(48, W * 0.13)) : 0;
  const L = 6, R = axisX - (profile ? profW + 6 : 4), T = 6, xB = H - 18;
  const avail = xB - T - 12;
  const pB = T + Math.round(avail * 0.64), dT = pB + 6, dB = dT + Math.round(avail * 0.15), cT = dB + 6, cB = xB;
  return { W, H, L, R, pL: R + 6, axisX, T, pB, dT, dB, cT, cB, xB };
}

export interface CandleDrawOpts {
  footprint: boolean; vwap: boolean; profile: boolean; pois: boolean;
  anchorUtcMs: number | null; marks: TradeMark[]; hover: Hover; title?: string;
}

/** Zeilenhöhe (Ticks) für den Footprint, damit eine Zeile mindestens `minPx` hoch ist. */
export function footprintRowTicks(pxPerTick: number, minPx: number): number {
  for (const r of [1, 2, 4, 5, 8, 10, 16, 20, 25, 40, 50, 100, 200, 400]) if (r * pxPerTick >= minPx) return r;
  return 800;
}

export function drawCandlePanel(ctx: CanvasRenderingContext2D, f: InstrumentFrame, pm: PanelModel, o: CandleDrawOpts, lay: CandleLayout): void {
  const { W, H, L, R, T, pB, dT, dB, cT, cB, xB, axisX } = lay;
  const sv = f.sv, tick = f.iv.tickSize, isDay = pm.tf === "D";
  ctx.fillStyle = NX.bg; ctx.fillRect(0, 0, W, H);
  const slotW = (R - L) / pm.slots;
  const xb = (b: number) => L + (b - pm.bFirst + 0.5) * slotW;
  const xt = (ms: number) => L + ((ms / 1000) / pm.tfSec - pm.bFirst) * slotW;          // Zeit → x (Intraday)
  // Pane-Rahmen
  for (const b of [pB, dB]) hline(ctx, L, axisX, b, NX.axis);
  if (pm.yLo == null || pm.yHi == null) {
    txt(ctx, "Noch kein Kurs bis zum Cursor bekannt", (L + R) / 2, (T + pB) / 2, NX.faint, 11, "center");
    drawTimeAxis(ctx, pm, lay, o.anchorUtcMs, slotW);
    return;
  }
  const yLo = pm.yLo, yHi = pm.yHi;
  const y = (p: number) => pB - ((p - yLo) / (yHi - yLo)) * (pB - T);
  const pxPerTick = (pB - T) / (yHi - yLo);
  // RTH-Hinterlegung und Sitzungsgrenzen (Intraday)
  let rthX: number | null = null;
  if (!isDay) {
    const xo = xt(sv.rthOpenMs), xc = xt(sv.rthCloseMs);
    const a = Math.max(L, xo), b = Math.min(R, xc);
    if (b > a) { ctx.fillStyle = NX.rth; ctx.fillRect(a, T, b - a, pB - T); }
    if (xo >= L && xo <= R) rthX = xo;
  }
  // Preisraster + Achse
  const step = niceStep(yHi - yLo, 6);
  ctx.save(); ctx.beginPath(); ctx.rect(0, T, W, pB - T); ctx.clip();
  for (let p = Math.ceil(yLo / step) * step; p <= yHi; p += step) {
    hline(ctx, L, axisX, y(p), NX.grid);
    txt(ctx, pxText(p, tick), axisX + 4, y(p), NX.faint, 10);
  }
  ctx.restore();
  vline(ctx, axisX, T, cB, NX.axis);
  // Volumenprofil (Sitzung bis Cursor) rechts
  if (o.profile && f.profile) drawProfile(ctx, f.profile, lay, y, pxPerTick);
  // POI-Linien (Beschriftungen erst über den Kerzen, zusammen mit den VWAP-Namen)
  const edge: EdgeLabels = { items: [], above: null, below: null };
  if (o.pois && !isDay) poiLines(ctx, f.pois, lay, y, yLo, yHi, tick, edge);
  // Kerzen / Footprint
  ctx.save(); ctx.beginPath(); ctx.rect(L, T, R - L, pB - T); ctx.clip();
  const showFp = o.footprint && !isDay && slotW >= 28;
  const numbers = slotW >= 70;
  const rowTicks = showFp ? footprintRowTicks(pxPerTick, numbers ? 12 : 4) : 1;
  for (const k of pm.candles) {
    const xc = xb(k.b);
    if (showFp && k.i0 >= 0) drawFootprint(ctx, f, k, xc, slotW, y, rowTicks, numbers);
    else drawCandle(ctx, k, xc, Math.max(1, Math.min(18, slotW * 0.62)), y);
  }
  // VWAP
  if (o.vwap && !isDay) {
    for (const [key, col, label] of [["vwap", NX.vwap, "VWAP Sitzung"], ["vwapRth", NX.vwapRth, "VWAP RTH"]] as const) {
      ctx.save(); ctx.strokeStyle = col; ctx.lineWidth = 1.6; ctx.lineJoin = "round"; ctx.beginPath();
      let pen = false, last: number | null = null;
      for (const k of pm.candles) {
        const v = k[key];
        if (v == null) { pen = false; continue; }
        const px = xb(k.b), py = y(v);
        if (pen) ctx.lineTo(px, py); else { ctx.moveTo(px, py); pen = true; }
        if (px >= L && px <= R) last = v;
      }
      ctx.stroke(); ctx.restore();
      // Name + Wert am rechten Rand (Textfarbe; die Linienfarbe trägt die Zuordnung, siehe Legende)
      if (last != null && y(last) >= T && y(last) <= pB) edge.items.push({ py: y(last), text: `${label} ${pxText(Math.round(last), tick)}` });
    }
  }
  drawEdgeLabels(ctx, edge, lay, rthX);
  // Trades (Entscheidungs-Strich unter dem ▲-Hinweis, falls einer da ist)
  if (!isDay) for (const m of o.marks) drawMark(ctx, m, xt, y, sv.cursorMs, edge.above ? T + 16 : T);
  ctx.restore();
  if (showFp) tag(ctx, `Footprint · Zeile ${rowTicks} Tick${rowTicks > 1 ? "s" : ""} · Bid | Ask`, L + 4, T + 8);
  else if (o.footprint && !isDay) tag(ctx, "Footprint: heranzoomen (Mausrad)", L + 4, T + 8);
  // Delta je Kerze
  const dMid = (dT + dB) / 2, dH = (dB - dT) / 2 - 2;
  hline(ctx, L, R, dMid, NX.axis);
  txt(ctx, "Δ", axisX + 4, dT + 7, NX.faint, 10);
  if (pm.dMax > 0) txt(ctx, compact(pm.dMax), axisX + 4, dT + 19, NX.faint, 9);
  for (const k of pm.candles) {
    const h = (k.d / Math.max(1, pm.dMax)) * dH, w = Math.max(1, Math.min(14, slotW * 0.62));
    ctx.fillStyle = k.d >= 0 ? NX.up : NX.down; ctx.globalAlpha = k.forming ? 0.55 : 0.85;
    ctx.fillRect(xb(k.b) - w / 2, h >= 0 ? dMid - h : dMid, w, Math.max(1, Math.abs(h)));
    ctx.globalAlpha = 1;
  }
  // CVD
  txt(ctx, "CVD", axisX + 4, cT + 7, NX.faint, 10);
  if (isDay) txt(ctx, "CVD nur intraday", (L + R) / 2, (cT + cB) / 2, NX.faint, 10, "center");
  else if (pm.candles.length) {
    const lo = Math.min(pm.cvdLo, 0), hi = Math.max(pm.cvdHi, 0), span = Math.max(1, hi - lo);
    const yc = (v: number) => cB - 3 - ((v - lo) / span) * (cB - cT - 6);
    hline(ctx, L, R, yc(0), NX.axis, 1);
    txt(ctx, compact(pm.cvdHi), axisX + 4, cT + 19, NX.faint, 9);
    ctx.save(); ctx.strokeStyle = NX.cvd; ctx.lineWidth = 1.6; ctx.lineJoin = "round"; ctx.beginPath();
    pm.candles.forEach((k, i) => { if (k.cvd == null) return; const px = xb(k.b), py = yc(k.cvd); if (i) ctx.lineTo(px, py); else ctx.moveTo(px, py); });
    ctx.stroke(); ctx.restore();
  }
  drawTimeAxis(ctx, pm, lay, o.anchorUtcMs, slotW);
  // Cursor („jetzt“) und synchronisierter Zeit-Cursor
  if (!isDay) {
    const xn = xt(sv.cursorMs);
    if (xn >= L && xn <= R) vline(ctx, xn, T, xB, NX.now, 1, [3, 3]);
  }
  const hv = o.hover;
  if (hv.ms != null && !isDay) {
    const xh = xt(hv.ms);
    if (xh >= L && xh <= R) vline(ctx, xh, T, xB, NX.cross);
  }
  if (hv.local && hv.y != null && hv.y >= T && hv.y <= pB) {
    hline(ctx, L, axisX, hv.y, NX.cross, 1, [2, 3]);
    const p = yLo + ((pB - hv.y) / (pB - T)) * (yHi - yLo);
    ctx.fillStyle = "#14273f"; ctx.fillRect(axisX + 1, hv.y - 8, 63, 16);
    txt(ctx, pxText(Math.round(p), tick), axisX + 4, hv.y, NX.white, 10);
  }
  // Tooltip (nur im Panel unter der Maus)
  if (hv.local && hv.x != null && hv.x >= L && hv.x <= R) {
    const b = pm.bFirst + Math.floor((hv.x - L) / slotW);
    const k = pm.candles.find((c) => c.b === b);
    if (k) {
      const head = isDay ? `${k.label ?? ""}${k.forming ? " (läuft)" : ""}` : `${timeLabel(k.t0 * 1000, o.anchorUtcMs)}${k.forming ? " · läuft" : ""}`;
      const lines = [head, `O ${pxText(k.o, tick)}  H ${pxText(k.h, tick)}`, `L ${pxText(k.l, tick)}  C ${pxText(k.c, tick)}`,
        `Vol ${compact(k.v)}   Δ ${compact(k.d)}`];
      if (k.cvd != null) lines.push(`CVD ${compact(k.cvd)}`);
      if (k.vwap != null) lines.push(`VWAP ${pxText(Math.round(k.vwap), tick)}${k.vwapRth != null ? `  RTH ${pxText(Math.round(k.vwapRth), tick)}` : ""}`);
      tipBox(ctx, lines, hv.x, hv.y ?? T, W, H);
    }
  }
  if (o.title) tag(ctx, o.title, L + 4, pB - 9);
}

function drawTimeAxis(ctx: CanvasRenderingContext2D, pm: PanelModel, lay: CandleLayout, anchor: number | null, slotW: number) {
  const { L, R, xB, H } = lay;
  hline(ctx, L, lay.axisX, xB, NX.axis);
  if (pm.tf === "D") {
    for (const k of pm.candles) {
      const x = L + (k.b - pm.bFirst + 0.5) * slotW;
      if (slotW >= 34 || k.label === "Heute") txt(ctx, k.label ?? "", x, (xB + H) / 2, NX.faint, 9.5, "center");
    }
    return;
  }
  const minutes = pm.tfSec / 60;
  const need = Math.ceil(78 / Math.max(1, slotW));
  const stepMin = NICE_BUCKETS.find((m) => m >= need * minutes && m % minutes === 0) ?? 1440;
  const stepB = Math.max(1, Math.round(stepMin / minutes));
  for (let b = Math.ceil(pm.bFirst / stepB) * stepB; b <= pm.bEnd; b += stepB) {
    if (b < 0) continue;
    const x = L + (b - pm.bFirst + 0.5) * slotW;
    if (x < L + 20 || x > R - 10) continue;
    vline(ctx, x, xB, xB + 4, NX.axis);
    txt(ctx, timeLabel(b * pm.tfSec * 1000, anchor), x, (xB + H) / 2 + 1, NX.faint, 9.5, "center");
  }
}

function drawCandle(ctx: CanvasRenderingContext2D, k: Candle, xc: number, w: number, y: (p: number) => number) {
  const up = k.c >= k.o, col = up ? NX.up : NX.down;
  ctx.globalAlpha = k.forming ? 0.62 : 1;
  ctx.strokeStyle = col; ctx.fillStyle = col; ctx.lineWidth = 1;
  vline(ctx, xc, y(k.h), y(k.l), col);
  const yt = y(Math.max(k.o, k.c)), yb = Math.max(y(Math.min(k.o, k.c)), yt + 1.5);
  if (up) { ctx.fillStyle = NX.bg; ctx.fillRect(xc - w / 2, yt, w, yb - yt); ctx.strokeStyle = col; ctx.strokeRect(xc - w / 2 + 0.5, yt + 0.5, Math.max(1, w - 1), Math.max(1, yb - yt - 1)); }
  else ctx.fillRect(xc - w / 2, yt, w, yb - yt);
  ctx.globalAlpha = 1;
}

function drawFootprint(ctx: CanvasRenderingContext2D, f: InstrumentFrame, k: Candle, xc: number, slotW: number, y: (p: number) => number, rowTicks: number, numbers: boolean) {
  const fp = footprintOf(f.iv, k.i0, k.i1, rowTicks);
  const hw = slotW * 0.46 - 3, x0 = xc - hw;
  ctx.globalAlpha = k.forming ? 0.7 : 1;
  // OHLC als schmale Kerze links
  const col = k.c >= k.o ? NX.up : NX.down;
  vline(ctx, x0 - 2, y(k.h + 0.5), y(k.l - 0.5), col, 1);
  ctx.fillStyle = col; ctx.fillRect(x0 - 3.5, Math.min(y(k.o), y(k.c)), 3, Math.max(1, Math.abs(y(k.o) - y(k.c))));
  for (const r of fp.rows) {
    const yt = y(r.p + rowTicks - 0.5), yb = y(r.p - 0.5), h = Math.max(1, yb - yt - 1);
    const wb = (r.b / Math.max(1, fp.max)) * (hw - 2), wa = (r.a / Math.max(1, fp.max)) * (hw - 2);
    ctx.fillStyle = "rgba(240,86,106,0.55)"; ctx.fillRect(xc - 1 - wb, yt, wb, h);
    ctx.fillStyle = "rgba(60,240,160,0.5)"; ctx.fillRect(xc + 1, yt, wa, h);
    if (fp.poc === r.p) { ctx.strokeStyle = NX.white; ctx.lineWidth = 1; ctx.strokeRect(xc - hw + 0.5, yt + 0.5, 2 * hw - 1, Math.max(1, h - 1)); }
    if (numbers && yb - yt >= 11) {
      txt(ctx, compact(r.b), xc - 4, (yt + yb) / 2, NX.white, 9, "right");
      txt(ctx, compact(r.a), xc + 4, (yt + yb) / 2, NX.white, 9, "left");
    }
  }
  vline(ctx, xc, y(k.h + 0.5), y(k.l - 0.5), "rgba(169,195,207,0.25)");
  ctx.globalAlpha = 1;
}

function drawProfile(ctx: CanvasRenderingContext2D, p: Profile, lay: CandleLayout, y: (p: number) => number, pxPerTick: number) {
  const { pL, axisX, T, pB } = lay, w = axisX - pL - 4;
  const agg = Math.max(1, Math.ceil(2 / Math.max(0.01, pxPerTick)));     // mind. ~2 px je Zeile
  ctx.save(); ctx.beginPath(); ctx.rect(pL, T, axisX - pL, pB - T); ctx.clip();
  let mx = 0;
  const rows: [number, number, boolean][] = [];
  for (let i = 0; i < p.vol.length; i += agg) {
    let v = 0;
    for (let j = i; j < Math.min(p.vol.length, i + agg); j++) v += p.vol[j];
    const price = p.lo + i, inVa = price + agg - 1 >= p.val && price <= p.vah;
    rows.push([price, v, inVa]); mx = Math.max(mx, v);
  }
  for (const [price, v, inVa] of rows) {
    if (!v) continue;
    const yt = y(price + agg - 0.5), yb = y(price - 0.5);
    ctx.fillStyle = inVa ? "rgba(169,195,207,0.36)" : "rgba(169,195,207,0.16)";
    ctx.fillRect(pL, yt, (v / mx) * w, Math.max(1, yb - yt - (agg > 1 || pxPerTick > 4 ? 1 : 0)));
  }
  hline(ctx, pL, axisX, y(p.poc), NX.text, 1, [4, 3]);
  ctx.restore();
  txt(ctx, "POC", pL + 2, Math.max(T + 6, Math.min(pB - 6, y(p.poc) - 7)), NX.text, 9);
}

const POI_DASH: Record<string, number[]> = { prior: [6, 4], on: [2, 3], or: [8, 3, 2, 3], ib: [8, 3, 2, 3] };

/** Beschriftungen am rechten Rand des Preisbereichs (POIs + VWAP-Namen) und ▲/▼-Hinweise auf POIs außerhalb der Achse. */
interface EdgeLabels { items: { py: number; text: string }[]; above: string | null; below: string | null }

function poiLines(ctx: CanvasRenderingContext2D, pois: Poi[], lay: CandleLayout, y: (p: number) => number, yLo: number, yHi: number, tick: number, edge: EdgeLabels) {
  const { L, R } = lay;
  const name = (p: Poi) => `${p.label}${p.running ? " (läuft)" : ""} ${pxText(p.price, tick)}`;
  const hint = (ps: Poi[]) => (ps.length ? `${ps.slice(0, 3).map(name).join(" · ")}${ps.length > 3 ? " …" : ""}` : null);
  edge.above = hint(pois.filter((p) => p.price > yHi));
  edge.below = hint(pois.filter((p) => p.price < yLo));
  for (const p of pois) {
    if (p.price < yLo || p.price > yHi) continue;
    const py = y(p.price);
    hline(ctx, L, R, py, "rgba(169,195,207,0.55)", 1.2, POI_DASH[p.group] ?? [6, 4]);
    edge.items.push({ py, text: name(p) });
  }
}

function drawEdgeLabels(ctx: CanvasRenderingContext2D, edge: EdgeLabels, lay: CandleLayout, rthX: number | null) {
  const { L, R, T, pB } = lay;
  ctx.font = `9px ${FONT}`;
  // Beschriftungen, die sich überlappen würden, werden zu einer gemeinsamen Zeile zusammengefasst (Linien bleiben einzeln)
  const groups: { py: number; texts: string[] }[] = [];
  for (const it of [...edge.items].sort((a, b) => a.py - b.py)) {
    const g = groups[groups.length - 1];
    if (g && it.py - g.py < 12) g.texts.push(it.text); else groups.push({ py: it.py, texts: [it.text] });
  }
  for (const g of groups) {
    const label = g.texts.join(" · ");
    const w = ctx.measureText(label).width + 6;
    ctx.fillStyle = "rgba(7,20,38,0.85)"; ctx.fillRect(Math.max(L, R - w - 2), g.py - 6, Math.min(w, R - L), 12);
    txt(ctx, label, R - 5, g.py, NX.text, 9, "right");
  }
  let hintLeft = R;
  if (edge.above) {
    const s = `▲ ${edge.above}`;
    ctx.font = `9px ${FONT}`; hintLeft = R - 4 - ctx.measureText(s).width;
    txt(ctx, s, R - 4, T + 8, NX.faint, 9, "right");
  }
  if (edge.below) txt(ctx, `▼ ${edge.below}`, R - 4, pB - 8, NX.faint, 9, "right");
  if (rthX != null) {
    ctx.font = `9px ${FONT}`;
    const clash = rthX + 3 + ctx.measureText("RTH").width > hintLeft - 6;
    txt(ctx, "RTH", rthX + 3, clash ? T + 20 : T + 8, NX.faint, 9);
  }
}

function drawMark(ctx: CanvasRenderingContext2D, m: TradeMark, xt: (ms: number) => number, y: (p: number) => number, cursorMs: number, top: number) {
  const col = m.who === "bot" ? NX.bot : NX.user;
  const xFrom = xt(m.entryMs ?? m.decisionMs ?? cursorMs), xTo = xt(m.exitMs ?? cursorMs);
  if (m.stopTicks != null) hline(ctx, xFrom, Math.max(xFrom + 2, xTo), y(m.stopTicks), NX.down, 1.2, [5, 3]);
  if (m.targetTicks != null) hline(ctx, xFrom, Math.max(xFrom + 2, xTo), y(m.targetTicks), NX.up, 1.2, [5, 3]);
  if (m.decisionMs != null) {
    const xd = xt(m.decisionMs);
    vline(ctx, xd, top, top + 10, col, 2);
    txt(ctx, m.who === "bot" ? "B" : "M", xd + 3, top + 6, NX.white, 9, "left", "middle", true);
  }
  if (m.entryMs != null && m.entryTicks != null) {
    const xe = xt(m.entryMs), ye = y(m.entryTicks), s = 6;
    ctx.fillStyle = col; ctx.strokeStyle = NX.bg; ctx.lineWidth = 2; ctx.beginPath();
    if (m.side > 0) { ctx.moveTo(xe, ye - 1); ctx.lineTo(xe - s, ye + s + 3); ctx.lineTo(xe + s, ye + s + 3); }
    else { ctx.moveTo(xe, ye + 1); ctx.lineTo(xe - s, ye - s - 3); ctx.lineTo(xe + s, ye - s - 3); }
    ctx.closePath(); ctx.stroke(); ctx.fill();
  }
  if (m.exitMs != null && m.exitTicks != null) {
    const xx = xt(m.exitMs), yx = y(m.exitTicks);
    ctx.strokeStyle = NX.bg; ctx.lineWidth = 4; ctx.beginPath(); ctx.moveTo(xx - 5, yx - 5); ctx.lineTo(xx + 5, yx + 5); ctx.moveTo(xx + 5, yx - 5); ctx.lineTo(xx - 5, yx + 5); ctx.stroke();
    ctx.strokeStyle = col; ctx.lineWidth = 2; ctx.stroke();
    if (m.entryMs != null && m.entryTicks != null) {
      ctx.save(); ctx.strokeStyle = col; ctx.globalAlpha = 0.6; ctx.setLineDash([2, 3]); ctx.lineWidth = 1; ctx.beginPath();
      ctx.moveTo(xt(m.entryMs), y(m.entryTicks)); ctx.lineTo(xx, yx); ctx.stroke(); ctx.restore();
    }
  }
}

/** Zeit (ms) unter der Maus in einem Kerzen-Panel (Intraday), sonst null. */
export function candleHoverMs(pm: PanelModel, lay: CandleLayout, x: number): number | null {
  if (pm.tf === "D" || x < lay.L || x > lay.R) return null;
  const slotW = (lay.R - lay.L) / pm.slots;
  const b = pm.bFirst + (x - lay.L) / slotW;
  const ms = Math.floor(b * pm.tfSec) * 1000;
  return ms >= 0 ? ms : null;
}

// ------------------------------------------------------------------------------------------------ 4RxV-Panel

export interface RangeLayout { W: number; H: number; L: number; R: number; T: number; pB: number; dT: number; dB: number; xB: number }
export function rangeLayout(W: number, H: number): RangeLayout {
  const R = W - 64, T = 6, xB = H - 18, avail = xB - T - 6;
  const pB = T + Math.round(avail * 0.74);
  return { W, H, L: 6, R, T, pB, dT: pB + 6, dB: xB, xB };
}

export interface RangeView { kFirst: number; kEnd: number; slots: number; bars: RxBar[]; yLo: number | null; yHi: number | null; dAbs: number }

/** Sichtfenster der 4RxV-Kerzen (nur bekannte Kerzen; Autoskalierung nur aus ihnen). */
export function rangeView(r: RangeState, slots: number, back: number): RangeView {
  const n = rxCount(r), s = Math.max(1, Math.floor(slots));
  const kEnd = n - 1 - Math.max(0, Math.floor(back)), kFirst = kEnd - s + 1;
  const bars: RxBar[] = [];
  for (let k = Math.max(0, kFirst); k <= kEnd; k++) { const b = rxBarAt(r, k); if (b) bars.push(b); }
  let lo = Infinity, hi = -Infinity, dAbs = 0;
  for (const b of bars) { lo = Math.min(lo, b.l); hi = Math.max(hi, b.h); dAbs = Math.max(dAbs, Math.abs(b.dn), Math.abs(b.dx), Math.abs(b.d)); }
  const pad = bars.length ? Math.max(2, (hi - lo) * 0.06) : 0;
  return { kFirst, kEnd, slots: s, bars, yLo: bars.length ? lo - pad : null, yHi: bars.length ? hi + pad : null, dAbs };
}

export function drawRangePanel(ctx: CanvasRenderingContext2D, rv: RangeView, tick: number, anchor: number | null, hoverK: number | null, hover: Hover, lay: RangeLayout, label: string): void {
  const { W, H, L, R, T, pB, dT, dB, xB } = lay;
  ctx.fillStyle = NX.bg; ctx.fillRect(0, 0, W, H);
  hline(ctx, L, R, pB, NX.axis); vline(ctx, R, T, xB, NX.axis); hline(ctx, L, R, xB, NX.axis);
  if (rv.yLo == null || rv.yHi == null) { txt(ctx, "Noch keine 4RxV-Kerze bekannt", (L + R) / 2, (T + pB) / 2, NX.faint, 11, "center"); return; }
  const yLo = rv.yLo, yHi = rv.yHi, slotW = (R - L) / rv.slots;
  const x = (k: number) => L + (k - rv.kFirst + 0.5) * slotW;
  const y = (p: number) => pB - ((p - yLo) / (yHi - yLo)) * (pB - T);
  const step = niceStep(yHi - yLo, 5);
  for (let p = Math.ceil(yLo / step) * step; p <= yHi; p += step) { hline(ctx, L, R, y(p), NX.grid); txt(ctx, pxText(p, tick), R + 4, y(p), NX.faint, 10); }
  if (hoverK != null && hoverK >= rv.kFirst && hoverK <= rv.kEnd) { ctx.fillStyle = "rgba(238,252,246,0.07)"; ctx.fillRect(x(hoverK) - slotW / 2, T, slotW, xB - T); }
  const w = Math.max(1, Math.min(14, slotW * 0.62));
  const dMid = (dT + dB) / 2, dH = (dB - dT) / 2 - 2;
  hline(ctx, L, R, dMid, NX.axis);
  for (const b of rv.bars) {
    drawCandle(ctx, { b: b.k, t0: b.t0, i0: -1, i1: -1, o: b.o, h: b.h, l: b.l, c: b.c, v: b.v, d: b.d, cvd: null, vwap: null, vwapRth: null, forming: b.forming }, x(b.k), w, y);
    if (b.forming) txt(ctx, "läuft", x(b.k), Math.max(T + 6, y(b.h) - 8), NX.faint, 8.5, "center");
    const sc = (v: number) => dMid - (v / Math.max(1, rv.dAbs)) * dH;
    vline(ctx, x(b.k), sc(b.dx), sc(b.dn), "rgba(169,195,207,0.45)");
    ctx.fillStyle = b.d >= 0 ? NX.up : NX.down; ctx.globalAlpha = b.forming ? 0.55 : 0.85;
    const yy = sc(b.d); ctx.fillRect(x(b.k) - w / 2, Math.min(yy, dMid), w, Math.max(1, Math.abs(yy - dMid)));
    ctx.globalAlpha = 1;
  }
  txt(ctx, "Δ", R + 4, dT + 7, NX.faint, 10);
  // Zeitachse: Startzeit der Kerzen
  const every = Math.max(1, Math.ceil(90 / slotW));
  for (const b of rv.bars) if (b.k % every === 0) txt(ctx, timeLabel(b.t0, anchor), x(b.k), (xB + H) / 2 + 1, NX.faint, 9.5, "center");
  tag(ctx, label, L + 4, T + 8);
  if (hover.local && hover.x != null && hover.x >= L && hover.x <= R) {
    const k = rv.kFirst + Math.floor((hover.x - L) / slotW);
    const b = rv.bars.find((q) => q.k === k);
    if (b) tipBox(ctx, [`Kerze ${b.k + 1}${b.forming ? " · läuft" : ""}`, `ab ${timeLabel(b.t0, anchor, true)}${b.t1 != null ? ` bis ${timeLabel(b.t1, anchor, true)}` : ""}`,
      `O ${pxText(b.o, tick)}  H ${pxText(b.h, tick)}`, `L ${pxText(b.l, tick)}  C ${pxText(b.c, tick)}`, `Vol ${compact(b.v)}  Δ ${compact(b.d)} (${compact(b.dn)}…${compact(b.dx)})`],
    hover.x, hover.y ?? T, W, H);
  }
}

/** Kerzenindex unter der Maus im 4RxV-Panel. */
export function rangeHoverK(rv: RangeView, lay: RangeLayout, x: number): number | null {
  if (x < lay.L || x > lay.R) return null;
  return rv.kFirst + Math.floor((x - lay.L) / ((lay.R - lay.L) / rv.slots));
}
