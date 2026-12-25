// Zeichnet das 4RxV-Panel des GENESIS-Trade-Replays (Studie 25) auf ein Canvas (reine Funktion, kein React).
// x-Achse = Kerzenindex (nicht Zeit), Preise in ganzen Ticks. Gezeichnet wird nur der Stand bis zum Cursor (außer „Zukunft
// zeigen“, dann blass): begonnene Kerzen, laufende Kerze aus dem Tape, HA-Zellen erst ab Kerzenschluss, R/A/G erst ab ihrem
// Zeitpunkt, Zone ab Gültigkeit. Alle Werte kommen aus dem Export bzw. aus lib/rangeBarsReplay.ts.
import { etClock, pxText, REASON_LABEL, stopAt, type GtTrade } from "../../lib/genesisTrades.ts";
import { barIndex, closedAt, signed, slotAt, type BarsAt, type BarState } from "../../lib/rangeBarsReplay.ts";

export const RX_COL = {
  bg: "#071426", grid: "rgba(29,54,84,0.55)", axis: "#1d3654", text: "#a9c3cf", faint: "#6b8399", white: "#eefcf6",
  up: "#3cf0a0", down: "#f0566a", orange: "#f08a4b", zone: "240,138,75", yellow: "#f0d35a", blue: "#4ea4f5", violet: "#a78bfa",
};
const FONT = "JetBrains Mono, ui-monospace, monospace";

export type RxLayout = { W: number; H: number; L: number; R: number; T: number; B: number; dT: number; dB: number; aL: number };

export function rxLayoutOf(W: number, H: number): RxLayout {
  const axisW = 70, T = 22, timeH = 18, dH = Math.max(48, Math.round(H * 0.17));
  const aL = W - axisW, R = aL - 6, dB = H - timeH, dT = dB - dH, B = dT - 8;
  return { W, H, L: 8, R, T, B, dT, dB, aL };
}

export type RxModel = {
  trade: GtTrade;
  cursor: number;
  reveal: boolean;
  at: BarsAt;                           // Kerzenstand zum Cursor (rangeBarsAt)
  first: number;                        // erster sichtbarer Kerzenindex
  slots: number;                        // Anzahl Kerzenplätze
  priceRange: [number, number] | null;  // null = noch kein Preis bis zum Cursor bekannt → keine Preisachse
  show: { swings: boolean; trail: boolean };
  hover: { x: number; y: number; lines: string[] } | null;
};

/** Kerzenindex unter der Mausposition x (kann außerhalb der Daten liegen). */
export const rxSlotAtX = (lay: RxLayout, first: number, slots: number, x: number) => first + Math.floor(((x - lay.L) / (lay.R - lay.L)) * slots);

/** Preis-Rasterschritt in Ticks (höchstens ~10 Linien). */
export function rxPriceStep(span: number): number {
  for (const s of [4, 8, 16, 20, 40, 80, 100, 200, 400, 800, 1600, 4000]) if (span / s <= 10) return s;
  return 8000;
}

export function drawRangeBars(ctx: CanvasRenderingContext2D, m: RxModel, lay: RxLayout): void {
  const { trade } = m, ex = trade.execution, ts = trade.tickSize, rb = trade.rangeBars ?? [], su = trade.setup, side = trade.side;
  const limit = m.reveal ? Number.POSITIVE_INFINITY : m.cursor;
  const blank = m.priceRange == null, [pLo, pHi] = m.priceRange ?? [0, 1];
  const bw = (lay.R - lay.L) / m.slots;
  const xs = (s: number) => lay.L + (s - m.first + 0.5) * bw;
  const xt = (ms: number) => xs(slotAt(rb, ms, limit));
  const yOf = (p: number) => lay.B - ((p - pLo) / (pHi - pLo)) * (lay.B - lay.T);
  const last = m.first + m.slots - 1;
  const inView = (k: number) => k >= m.first && k <= last;
  const txt = (s: string, x: number, y: number, col: string = RX_COL.text, size = 10, align: CanvasTextAlign = "left", base: CanvasTextBaseline = "middle", bold = false) => {
    ctx.fillStyle = col; ctx.font = `${bold ? "bold " : ""}${size}px ${FONT}`; ctx.textAlign = align; ctx.textBaseline = base; ctx.fillText(s, x, y);
  };
  const box = (s: string, x: number, y: number, fg: string, align: CanvasTextAlign = "left") => {
    ctx.font = `10px ${FONT}`; const w = ctx.measureText(s).width + 8;
    let bx = align === "right" ? x - w : align === "center" ? x - w / 2 : x;
    bx = Math.max(lay.L + 2, Math.min(lay.R - w - 2, bx));
    ctx.fillStyle = "rgba(7,20,38,0.9)"; ctx.fillRect(bx, y - 8, w, 16); txt(s, bx + 4, y, fg, 10);
  };
  const line = (pts: [number, number][], col: string, w = 1, dash: number[] = []) => {
    if (pts.length < 2) return;
    ctx.save(); ctx.strokeStyle = col; ctx.lineWidth = w; ctx.setLineDash(dash); ctx.beginPath();
    pts.forEach(([x, y], i) => (i ? ctx.lineTo(x, y) : ctx.moveTo(x, y))); ctx.stroke(); ctx.restore();
  };
  const byK = (k: number): BarState | undefined => { const b = m.at.bars[k]; return b && b.k === k ? b : m.at.bars.find((x) => x.k === k); };

  ctx.fillStyle = RX_COL.bg; ctx.fillRect(0, 0, lay.W, lay.H);

  // Preisraster
  const step = rxPriceStep(pHi - pLo);
  ctx.strokeStyle = RX_COL.grid; ctx.lineWidth = 1;
  if (!blank) for (let p = Math.ceil(pLo / step) * step; p <= pHi; p += step) { const y = Math.round(yOf(p)) + 0.5; ctx.beginPath(); ctx.moveTo(lay.L, y); ctx.lineTo(lay.R, y); ctx.stroke(); }

  ctx.save(); ctx.beginPath(); ctx.rect(lay.L, lay.T, lay.R - lay.L, lay.B - lay.T); ctx.clip();

  // POI-Zone ab Gültigkeit
  let zoneLabel: { x: number; y: number; s: string } | null = null;
  if (su && (su.zone.fromMs == null || su.zone.fromMs <= limit)) {
    const y0 = yOf(su.zone.hi), y1 = yOf(su.zone.lo);
    const xa = su.zone.fromMs == null ? lay.L : Math.max(lay.L, xt(su.zone.fromMs) - bw * 0.05);
    ctx.fillStyle = `rgba(${RX_COL.zone},0.2)`; ctx.fillRect(xa, y0, lay.R - xa, Math.max(2, y1 - y0));
    ctx.strokeStyle = `rgba(${RX_COL.zone},0.55)`; ctx.beginPath(); ctx.moveTo(xa, Math.round(y0) + 0.5); ctx.lineTo(lay.R, Math.round(y0) + 0.5);
    ctx.moveTo(xa, Math.round(y1) + 0.5); ctx.lineTo(lay.R, Math.round(y1) + 0.5); ctx.stroke();
    zoneLabel = { x: lay.R - 4, y: y0 - 9, s: `POI ${su.zone.kind} ${pxText(su.zone.lo, ts)}–${pxText(su.zone.hi, ts)}${su.zone.kinds.length > 1 ? ` (${su.zone.kinds.join("/")})` : ""}` };
  }

  // Swing-Level für X1: über Kerze k gilt der beim Schluss von k−1 bestätigte Stand (Bruch-Referenz)
  if (m.show.swings) {
    for (let k = Math.max(1, m.first); k <= last && k < rb.length; k++) {
      const prev = rb[k - 1];
      if (!(m.reveal || closedAt(prev, m.cursor))) continue;
      const fut = !closedAt(prev, m.cursor);
      const xa = xs(k) - bw / 2, xb = xs(k) + bw / 2;
      ctx.globalAlpha = fut ? 0.3 : 0.8;
      if (prev.sh != null) line([[xa, yOf(prev.sh)], [xb, yOf(prev.sh)]], "rgba(240,86,106,0.75)", 1, [2, 2]);
      if (prev.sl != null) line([[xa, yOf(prev.sl)], [xb, yOf(prev.sl)]], "rgba(60,240,160,0.75)", 1, [2, 2]);
      ctx.globalAlpha = 1;
    }
  }

  // Kerzen
  const cw = Math.max(1.5, Math.min(14, bw * 0.68));
  const drawBar = (b: BarState, alpha: number) => {
    const xc = xs(b.k), col = b.c >= b.o ? RX_COL.up : RX_COL.down;
    ctx.globalAlpha = alpha; ctx.strokeStyle = col; ctx.fillStyle = col; ctx.lineWidth = 1.1;
    ctx.beginPath(); ctx.moveTo(Math.round(xc) + 0.5, yOf(b.h)); ctx.lineTo(Math.round(xc) + 0.5, yOf(b.l)); ctx.stroke();
    const yt = yOf(Math.max(b.o, b.c)), yb = Math.max(yOf(Math.min(b.o, b.c)), yt + 1.5);
    if (b.c >= b.o) { ctx.fillStyle = RX_COL.bg; ctx.fillRect(xc - cw / 2, yt, cw, yb - yt); ctx.strokeRect(xc - cw / 2 + 0.5, yt + 0.5, cw - 1, Math.max(1, yb - yt - 1)); }
    else ctx.fillRect(xc - cw / 2, yt, cw, yb - yt);
    ctx.lineWidth = 1; ctx.globalAlpha = 1;
  };
  const drawHa = (b: BarState, alpha: number) => {
    const bar = rb[b.k]; if (!bar) return;
    const sz = Math.max(5, Math.min(11, bw * 0.85)), xc = xs(b.k);
    ctx.globalAlpha = alpha;
    for (const [p, , s] of bar.haCells) {
      const y = yOf(p), col = s > 0 ? RX_COL.up : RX_COL.down;
      ctx.fillStyle = RX_COL.bg; ctx.fillRect(xc - sz / 2, y - sz / 2, sz, sz);
      ctx.strokeStyle = col; ctx.lineWidth = 1.4; ctx.strokeRect(xc - sz / 2, y - sz / 2, sz, sz); ctx.lineWidth = 1;
      if (sz >= 8) txt("A", xc, y + 0.5, col, 7.5, "center", "middle", true);
    }
    ctx.globalAlpha = 1;
  };
  for (const b of m.at.bars) {
    if (!inView(b.k)) continue;
    if (b.ghost) { drawBar(b.ghost, 0.22); drawHa(b.ghost, 0.25); }
    if (b.future) { drawBar(b, 0.25); drawHa(b, 0.25); continue; }
    drawBar(b, b.closed ? 1 : 0.9);
    if (b.closed) drawHa(b, 1);
    else if (!b.exact) txt("≈", xs(b.k), yOf(b.h) - 8, RX_COL.faint, 10, "center");
  }

  // R / A / G (ab ihrem Zeitpunkt)
  if (su) {
    const marks: [string, number, number, string][] = [["R", su.j, su.retestMs, RX_COL.orange], ["A", su.a, su.absorptionMs, RX_COL.yellow], ["G", su.g, su.decisionMs, RX_COL.blue]];
    for (const [lab, b, t, col] of marks) {
      const k = barIndex(trade, b), st = k >= 0 ? byK(k) : undefined;
      if (!st || !inView(k) || t > limit) continue;
      const below = (side > 0) !== (lab === "R" && su.j === su.a);
      const y = below ? yOf(st.l) + 14 : yOf(st.h) - 14, xc = xs(k);
      ctx.globalAlpha = t > m.cursor ? 0.35 : 1;
      ctx.fillStyle = RX_COL.bg; ctx.beginPath(); ctx.arc(xc, y, 7, 0, Math.PI * 2); ctx.fill();
      ctx.strokeStyle = col; ctx.lineWidth = 1.6; ctx.stroke(); ctx.lineWidth = 1;
      txt(lab, xc, y + 0.5, col, 9, "center", "middle", true);
      ctx.globalAlpha = 1;
    }
  }

  // Entscheidung, Fill, Stop-Treppe, Ziel, Trail-Anforderungen, Ausstieg (Zeit → Kerzenplatz)
  if (ex.decisionTs <= limit) { const x = xt(ex.decisionTs); line([[x, lay.T], [x, lay.B]], "rgba(78,164,245,0.75)", 1, [3, 3]); }
  if (ex.fillTs <= limit) {
    const endT = Math.min(ex.exitTs, limit), xf = xt(ex.fillTs), xe = xt(endT), yf = yOf(ex.fillPx);
    line([[xf, yf], [xe, yf]], RX_COL.blue, 2);
    ctx.fillStyle = RX_COL.blue; ctx.beginPath();
    if (side > 0) { ctx.moveTo(xf, yf + 4); ctx.lineTo(xf - 5, yf + 13); ctx.lineTo(xf + 5, yf + 13); } else { ctx.moveTo(xf, yf - 4); ctx.lineTo(xf - 5, yf - 13); ctx.lineTo(xf + 5, yf - 13); }
    ctx.closePath(); ctx.fill();
    box(`${side > 0 ? "Long" : "Short"} ${pxText(ex.fillPx, ts)}`, xf - 8, yf + (side > 0 ? 22 : -22), RX_COL.blue, "right");
    const pts: [number, number][] = [];
    let prev: number | null = null;
    for (const [t, px] of ex.stopPath) {
      if (t > endT) break;
      const x = xt(t);
      if (prev != null) pts.push([x, yOf(prev)]);
      pts.push([x, yOf(px)]); prev = px;
    }
    if (prev != null) pts.push([xe, yOf(prev)]);
    line(pts, RX_COL.down, 2);
    if (ex.target != null) line([[xf, yOf(ex.target)], [xe, yOf(ex.target)]], RX_COL.violet, 1.6, [6, 3]);
    let lastReq: number | null = null;
    if (m.show.trail) for (const [t, px] of ex.trailReq ?? []) {
      if (t > endT) break;
      if (px === lastReq) continue;                    // gleicher Kandidat wie zuvor: nur die erste Anforderung markieren
      lastReq = px;
      const x = xt(t), y = yOf(px);
      ctx.strokeStyle = "rgba(240,86,106,0.9)"; ctx.lineWidth = 1.2; ctx.beginPath(); ctx.moveTo(x, y - 4); ctx.lineTo(x + 4, y); ctx.lineTo(x, y + 4); ctx.lineTo(x - 4, y); ctx.closePath(); ctx.stroke(); ctx.lineWidth = 1;
    }
    if (m.cursor < ex.exitTs && !m.reveal) {
      const s = stopAt(ex, m.cursor), lab = ex.stopPath.filter(([t]) => t <= m.cursor).pop()?.[2];
      if (s != null) box(`Stop ${pxText(s, ts)}${lab === "Break-even" ? " (BE)" : lab && lab !== "Start" ? ` (${lab})` : ""}`, xe + 6, yOf(s), RX_COL.down);
      if (ex.target != null) box(`Ziel ${pxText(ex.target, ts)}`, xe + 6, yOf(ex.target), RX_COL.violet);
    }
  }
  if (ex.exitTs <= limit) {
    const x = xt(ex.exitTs), y = yOf(ex.exitPx), col = ex.netS1 >= 0 ? RX_COL.up : RX_COL.down;
    ctx.globalAlpha = ex.exitTs > m.cursor ? 0.4 : 1;
    line([[x - 6, y - 6], [x + 6, y + 6]], RX_COL.white, 2.2); line([[x - 6, y + 6], [x + 6, y - 6]], RX_COL.white, 2.2);
    const lab = `Ausstieg ${REASON_LABEL[ex.reason] ?? ex.reason} ${ex.netS1 >= 0 ? "+" : ""}${ex.netS1.toFixed(2).replace(".", ",")} $`;
    ctx.font = `10px ${FONT}`;
    const right = x + 10 + ctx.measureText(lab).width + 8 > lay.R;
    box(lab, right ? x - 10 : x + 10, y + (side > 0 ? -16 : 16), col, right ? "right" : "left");
    ctx.globalAlpha = 1;
  }
  if (!m.reveal && m.at.cur >= 0) { const x = Math.round(xt(m.cursor)) + 0.5; line([[x, lay.T], [x, lay.dB]], "rgba(238,252,246,0.35)", 1); }
  if (zoneLabel) { ctx.font = `bold 9.5px ${FONT}`; const w = ctx.measureText(zoneLabel.s).width + 8; ctx.fillStyle = "rgba(7,20,38,0.85)"; ctx.fillRect(zoneLabel.x - w, zoneLabel.y - 7, w, 14); txt(zoneLabel.s, zoneLabel.x - 4, zoneLabel.y, RX_COL.orange, 9.5, "right", "middle", true); }
  ctx.restore(); // Ende Plot-Clip

  // Delta je Kerze: Balken = Delta, Docht = Min/Max-Delta, Striche = ±Q80 |Δ| (ab Schluss); Zahl bei |Δ| ≥ Q80
  ctx.fillStyle = "rgba(10,26,48,0.6)"; ctx.fillRect(lay.L, lay.dT, lay.R - lay.L, lay.dB - lay.dT);
  const mid = (lay.dT + lay.dB) / 2;
  ctx.strokeStyle = RX_COL.axis; ctx.beginPath(); ctx.moveTo(lay.L, Math.round(mid) + 0.5); ctx.lineTo(lay.R, Math.round(mid) + 0.5); ctx.stroke();
  const visBars = m.at.bars.filter((b) => inView(b.k));
  let mx = 1;
  for (const b of visBars) mx = Math.max(mx, Math.abs(b.delta), Math.abs(b.dMin ?? 0), Math.abs(b.dMax ?? 0), b.closed ? rb[b.k]?.qd ?? 0 : 0);
  const hh = (lay.dB - lay.dT) / 2 - 3, yD = (d: number) => mid - (d / mx) * hh;
  const labelEnd = { top: Number.NEGATIVE_INFINITY, bottom: Number.NEGATIVE_INFINITY };   // keine überlappenden Delta-Zahlen
  for (const b of visBars) {
    const xc = xs(b.k), col = b.delta >= 0 ? RX_COL.up : RX_COL.down, bar = rb[b.k];
    ctx.globalAlpha = b.future ? 0.25 : b.closed ? 1 : 0.75;
    if (b.dMin != null && b.dMax != null) { ctx.strokeStyle = col; ctx.beginPath(); ctx.moveTo(Math.round(xc) + 0.5, yD(b.dMax)); ctx.lineTo(Math.round(xc) + 0.5, yD(b.dMin)); ctx.stroke(); }
    ctx.fillStyle = col; const y0 = Math.min(mid, yD(b.delta)); ctx.fillRect(xc - cw / 2, y0, cw, Math.max(1, Math.abs(yD(b.delta) - mid)));
    if ((b.closed || b.future) && bar?.qd != null) {
      ctx.strokeStyle = "rgba(240,211,90,0.8)"; ctx.beginPath();
      ctx.moveTo(xc - cw / 2 - 1, Math.round(yD(bar.qd)) + 0.5); ctx.lineTo(xc + cw / 2 + 1, Math.round(yD(bar.qd)) + 0.5);
      ctx.moveTo(xc - cw / 2 - 1, Math.round(yD(-bar.qd)) + 0.5); ctx.lineTo(xc + cw / 2 + 1, Math.round(yD(-bar.qd)) + 0.5); ctx.stroke();
      if (Math.abs(b.delta) >= bar.qd) {
        const s = signed(b.delta), row = b.delta > 0 ? "top" : "bottom";
        ctx.font = `bold 8px ${FONT}`; const w = ctx.measureText(s).width;
        if (xc - w / 2 > labelEnd[row] + 3) { txt(s, xc, row === "top" ? lay.dT + 7 : lay.dB - 6, col, 8, "center", "middle", true); labelEnd[row] = xc + w / 2; }
      }
    }
    ctx.globalAlpha = 1;
  }
  // Achsen: Preise rechts, Kerzenbeginn unten
  ctx.fillStyle = RX_COL.bg; ctx.fillRect(lay.aL, 0, lay.W - lay.aL, lay.H);
  if (!blank) for (let p = Math.ceil(pLo / step) * step; p <= pHi; p += step) { const y = yOf(p); if (y > lay.T + 4 && y < lay.B - 4) txt(pxText(p, ts), lay.aL + 6, y, RX_COL.faint, 10); }
  if (visBars.length) txt(`Δ ±${Math.round(mx).toLocaleString("de-DE")}`, lay.aL + 6, mid, RX_COL.faint, 9.5);   // Delta-Zeile: Skala (Erklärung in der Legende)
  const every = Math.max(1, Math.ceil(64 / bw));
  for (const b of visBars) {
    if (b.k % every !== 0 || b.future) continue;
    const bar = rb[b.k]; if (!bar) continue;
    const x = xs(b.k); if (x < lay.L + 16 || x > lay.R - 16) continue;
    txt(etClock(bar.t0Ms).slice(0, 5), x, lay.dB + 10, RX_COL.faint, 9.5, "center");
  }
  txt("4RxV · Scale 4 · R = 16 Ticks · x = Kerzenindex (nicht Zeit)", lay.L + 2, 11, RX_COL.text, 10, "left", "middle", true);
  const state = m.at.cur < 0 ? `Kerzen ab ${rb.length ? etClock(rb[0].t0Ms) : "–"} ET`
    : m.at.afterLast ? "Ende des exportierten Kerzenfensters"
    : (() => { const c = m.at.bars[m.at.cur]; return c && !c.closed ? (c.exact ? "laufende Kerze aus vollen Ticks" : "laufende Kerze ≈ (aus Zeit-Buckets)") : ""; })();
  if (state) txt(state, lay.R, 11, RX_COL.faint, 9.5, "right");

  // Fadenkreuz + Tooltip
  if (m.hover && m.hover.x >= lay.L && m.hover.x <= lay.R && m.hover.y >= lay.T && m.hover.y <= lay.dB) {
    line([[m.hover.x, lay.T], [m.hover.x, lay.dB]], "rgba(169,195,207,0.35)", 1, [3, 3]);
    if (m.hover.y <= lay.B && !blank) {
      line([[lay.L, m.hover.y], [lay.R, m.hover.y]], "rgba(169,195,207,0.35)", 1, [3, 3]);
      const p = pLo + ((lay.B - m.hover.y) / (lay.B - lay.T)) * (pHi - pLo);
      ctx.font = `10px ${FONT}`; const s = pxText(Math.round(p), ts), w = ctx.measureText(s).width + 8;
      ctx.fillStyle = "#2a4868"; ctx.fillRect(lay.aL + 2, m.hover.y - 8, w, 16); txt(s, lay.aL + 6, m.hover.y, RX_COL.white, 10);
    }
    if (m.hover.lines.length) {
      ctx.font = `10px ${FONT}`;
      const w = Math.max(...m.hover.lines.map((l) => ctx.measureText(l).width)) + 12, h = m.hover.lines.length * 14 + 8;
      const bx = m.hover.x + 14 + w > lay.R ? Math.max(lay.L, m.hover.x - 14 - w) : m.hover.x + 14, by = Math.max(lay.T, Math.min(m.hover.y - h / 2, lay.dB - h));
      ctx.fillStyle = "rgba(10,26,48,0.95)"; ctx.strokeStyle = RX_COL.axis; ctx.fillRect(bx, by, w, h); ctx.strokeRect(bx + 0.5, by + 0.5, w - 1, h - 1);
      m.hover.lines.forEach((l, i) => txt(l, bx + 6, by + 11 + i * 14, i === 0 ? RX_COL.white : RX_COL.text, 10));
    }
  }
}
