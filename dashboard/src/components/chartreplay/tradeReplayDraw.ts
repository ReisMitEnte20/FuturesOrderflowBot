// Zeichnet den GENESIS-Trade-Replay auf ein Canvas (reine Funktion, kein React). Zeitachse = echte Zeit (ET-Beschriftung),
// Preise in ganzen Ticks. Gezeichnet wird nur, was bis zum Cursor bekannt ist (außer „Zukunft zeigen“, dann blass).
// Nur Darstellung – alle Werte kommen aus dem Export bzw. aus lib/genesisTrades.ts.
import {
  bucketStepMs, etClock, knownAt, MIN_MS, niceStep, pxText, stopAt, timeStep,
  type Candle, type GtTrade, type HvnZoneT, type Period, type Profile, type ValueArea, type HvnZone,
} from "../../lib/genesisTrades.ts";

export const COL = {
  bg: "#071426", panel: "#0a1a30", grid: "rgba(29,54,84,0.55)", axis: "#1d3654", text: "#a9c3cf", faint: "#6b8399",
  up: "#3cf0a0", down: "#f0566a", gold: "#f0c35a", cyan: "#22b8f0", violet: "#a78bfa", white: "#eefcf6", zone: "240,195,90",
};
const FONT = "JetBrains Mono, ui-monospace, monospace";

export type ChartMode = "ticks" | "m1" | "m5";
export type StripData = { title: string; profile: Profile; va: ValueArea | null; zones: HvnZone[]; note: string };
export type DrawModel = {
  trade: GtTrade;
  candles: Candle[];                    // je nach Modus 1- oder 5-Minuten-Kerzen
  candleMs: number;                     // Kerzenlänge
  partial: Candle | null;               // laufende Kerze bis zum Cursor (nur aus vollständig bekannten Daten)
  mode: ChartMode;
  periods: Period[];                    // abgeschlossene Perioden mit Profil
  developing: Period | null;            // laufende Periode (Profil bis Cursor)
  zones: HvnZoneT[];                    // HVN-Zonen (scharf ab armedMs)
  strip: StripData | null;
  cursor: number; t0: number; t1: number; reveal: boolean;
  show: { profiles: boolean; zones: boolean; levels: boolean; bubbles?: boolean; st5?: boolean };
  priceRange: [number, number];
  hover: { x: number; y: number; lines: string[] } | null;
};

export type Layout = { W: number; H: number; L: number; R: number; T: number; B: number; dT: number; dB: number; sL: number; sR: number; aL: number };

export function layoutOf(W: number, H: number, strip: boolean): Layout {
  const axisW = 70, stripW = strip ? Math.min(150, Math.max(96, Math.round(W * 0.11))) : 0;
  const T = 22, timeH = 22, dH = Math.max(54, Math.round(H * 0.15));
  const aL = W - axisW, sR = aL - 6, sL = sR - stripW, R = strip ? sL - 8 : aL - 6;
  const dB = H - timeH, dT = dB - dH, B = dT - 10;
  return { W, H, L: 8, R, T, B, dT, dB, sL, sR, aL };
}

function lower(arr: ArrayLike<number>, x: number): number {
  let lo = 0, hi = arr.length;
  while (lo < hi) { const m = (lo + hi) >> 1; if (arr[m] < x) lo = m + 1; else hi = m; }
  return lo;
}

export function drawReplay(ctx: CanvasRenderingContext2D, m: DrawModel, lay: Layout): void {
  const { trade } = m, ex = trade.execution, ts = trade.tickSize;
  const limit = m.reveal ? Number.POSITIVE_INFINITY : m.cursor;
  const [pLo, pHi] = m.priceRange;
  const xOf = (ms: number) => lay.L + ((ms - m.t0) / (m.t1 - m.t0)) * (lay.R - lay.L);
  const yOf = (p: number) => lay.B - ((p - pLo) / (pHi - pLo)) * (lay.B - lay.T);
  const tickH = (lay.B - lay.T) / (pHi - pLo);
  const txt = (s: string, x: number, y: number, col: string = COL.text, size = 10, align: CanvasTextAlign = "left", base: CanvasTextBaseline = "middle") => {
    ctx.fillStyle = col; ctx.font = `${size}px ${FONT}`; ctx.textAlign = align; ctx.textBaseline = base; ctx.fillText(s, x, y);
  };
  const box = (s: string, x: number, y: number, bg: string, fg: string, align: CanvasTextAlign = "left", inPlot = false) => {
    ctx.font = `10px ${FONT}`; const w = ctx.measureText(s).width + 8;
    let bx = align === "right" ? x - w : align === "center" ? x - w / 2 : x;
    if (inPlot) bx = Math.max(lay.L + 2, Math.min(lay.R - w - 2, bx)); // Beschriftung bleibt im Chart lesbar
    ctx.fillStyle = bg; ctx.fillRect(bx, y - 8, w, 16); txt(s, bx + 4, y, fg, 10);
  };
  const dashLine = (x0: number, y0: number, x1: number, y1: number, col: string, w = 1, dash: number[] = [5, 4]) => {
    ctx.save(); ctx.strokeStyle = col; ctx.lineWidth = w; ctx.setLineDash(dash); ctx.beginPath(); ctx.moveTo(x0, y0); ctx.lineTo(x1, y1); ctx.stroke(); ctx.restore();
  };

  ctx.fillStyle = COL.bg; ctx.fillRect(0, 0, lay.W, lay.H);

  // Raster
  const stepPts = Math.max(ts, niceStep((pHi - pLo) * ts, Math.max(3, Math.round((lay.B - lay.T) / 60))));
  const stepT = Math.max(1, Math.round(stepPts / ts));
  ctx.strokeStyle = COL.grid; ctx.lineWidth = 1;
  for (let p = Math.ceil(pLo / stepT) * stepT; p <= pHi; p += stepT) { const y = Math.round(yOf(p)) + 0.5; ctx.beginPath(); ctx.moveTo(lay.L, y); ctx.lineTo(lay.R, y); ctx.stroke(); }
  const tStep = timeStep(m.t1 - m.t0, Math.max(2, Math.round((lay.R - lay.L) / 120)));
  for (let t = Math.ceil(m.t0 / tStep) * tStep; t <= m.t1; t += tStep) { const x = Math.round(xOf(t)) + 0.5; ctx.beginPath(); ctx.moveTo(x, lay.T); ctx.lineTo(x, lay.dB); ctx.stroke(); }

  ctx.save(); ctx.beginPath(); ctx.rect(lay.L, lay.T, lay.R - lay.L, lay.B - lay.T); ctx.clip();

  // Signalfenster
  for (const w of trade.windows) {
    if (w.fromMs > limit || w.toMs < m.t0 || w.fromMs > m.t1) continue;
    const a = xOf(w.fromMs), b = xOf(Math.min(w.toMs, limit));
    ctx.fillStyle = "rgba(34,184,240,0.05)"; ctx.fillRect(a, lay.T, Math.max(1, b - a), lay.B - lay.T);
  }

  // Vortages-HVN (Studie 23) bzw. POI-Zone (Studie 25, erst ab Gültigkeit fromMs) als Bänder
  for (const z of trade.zones ?? []) {
    if (!knownAt(z.fromMs, limit)) continue;
    const y0 = yOf(z.hi + 0.5), y1 = yOf(z.lo - 0.5), xa = z.fromMs == null ? lay.L : Math.max(lay.L, xOf(z.fromMs));
    if (xa >= lay.R) continue;
    ctx.fillStyle = "rgba(167,139,250,0.09)"; ctx.fillRect(xa, y0, lay.R - xa, y1 - y0);
    txt(z.label, lay.R - 4, y0 + 7, COL.violet, 9, "right");
  }

  // Periodenprofile („Berge“) je HVN-Periode
  const drawProfile = (p: Period, developing: boolean) => {
    const xa = xOf(p.startMs), xb = xOf(p.endMs), pw = xb - xa;
    if (pw < 26 || xb < lay.L || xa > lay.R || !p.profile.vol.length) return;
    let mx = 0; for (const v of p.profile.vol) if (v > mx) mx = v;
    if (mx <= 0) return;
    const zs = m.zones.filter((z) => z.key === p.key);
    const inZone = (q: number) => zs.find((z) => q >= z.a && q <= z.b);
    for (let k = 0; k < p.profile.vol.length; k++) {
      const v = p.profile.vol[k]; if (v <= 0) continue;
      const q = p.profile.lo + k, y0 = yOf(q + 0.5), h = Math.max(1, tickH - (tickH > 5 ? 1 : 0));
      if (y0 > lay.B || y0 + h < lay.T) continue;
      const z = developing ? undefined : inZone(q);
      ctx.fillStyle = z ? `rgba(${COL.zone},${z.poc ? 0.6 : 0.42})` : developing ? "rgba(127,149,173,0.16)" : "rgba(127,149,173,0.26)";
      ctx.fillRect(xa + 1, y0, (v / mx) * pw * 0.9, h);
    }
    if (developing) { ctx.strokeStyle = "rgba(127,149,173,0.35)"; ctx.setLineDash([3, 3]); ctx.strokeRect(xa + 0.5, lay.T + 0.5, pw - 1, lay.B - lay.T - 1); ctx.setLineDash([]); }
    else { ctx.strokeStyle = "rgba(127,149,173,0.18)"; ctx.beginPath(); ctx.moveTo(Math.round(xa) + 0.5, lay.T); ctx.lineTo(Math.round(xa) + 0.5, lay.B); ctx.stroke(); }
  };
  if (m.show.profiles) {
    for (const p of m.periods) if (p.complete && p.startMs <= limit) drawProfile(p, false);
    if (m.developing && !m.reveal) drawProfile(m.developing, true);
  }

  // HVN-Zonen: gestrichelt bis zur Scharfschaltung (+5 min), dann Band bis zur ersten Berührung
  if (m.show.zones) {
    for (const z of m.zones) {
      const pend = z.armedMs - 5 * MIN_MS;
      if (pend > limit) continue;
      const y0 = yOf(z.b + 0.5), y1 = yOf(z.a - 0.5);
      const armedVisible = z.armedMs <= limit;
      const xa = xOf(pend), xr = xOf(Math.min(z.armedMs, limit));
      ctx.strokeStyle = `rgba(${COL.zone},0.35)`; ctx.setLineDash([2, 3]); ctx.strokeRect(xa, y0, Math.max(1, xr - xa), y1 - y0); ctx.setLineDash([]);
      if (!armedVisible) continue;
      const touched = z.touchedMs != null && z.touchedMs <= limit;
      const endMs = touched ? z.touchedMs! : m.reveal ? m.t1 : m.cursor;
      const a = xOf(z.armedMs), b = xOf(endMs);
      if (b < lay.L || a > lay.R) continue;
      ctx.fillStyle = `rgba(${COL.zone},${z.poc ? 0.17 : 0.1})`; ctx.fillRect(a, y0, Math.max(1, b - a), y1 - y0);
      ctx.strokeStyle = `rgba(${COL.zone},0.6)`; ctx.beginPath(); ctx.moveTo(a, y0 + 0.5); ctx.lineTo(b, y0 + 0.5); ctx.moveTo(a, y1 - 0.5); ctx.lineTo(b, y1 - 0.5); ctx.stroke();
      if (touched) { const xm = xOf(z.touchedMs!), ym = (y0 + y1) / 2; ctx.strokeStyle = COL.gold; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.moveTo(xm - 4, ym - 4); ctx.lineTo(xm + 4, ym + 4); ctx.moveTo(xm + 4, ym - 4); ctx.lineTo(xm - 4, ym + 4); ctx.stroke(); ctx.lineWidth = 1; }
    }
  }

  // Level (mit fromMs erst ab dann, z. B. Overnight-Hoch/-Tief ab 09:30)
  const levelX0 = (lv: GtTrade["levels"][number]) => (lv.fromMs == null ? lay.L : Math.max(lay.L, xOf(lv.fromMs)));
  if (m.show.levels) for (const lv of trade.levels) {
    if (!knownAt(lv.fromMs, limit)) continue;
    const y = yOf(lv.px), x0 = levelX0(lv); if (y < lay.T || y > lay.B || x0 >= lay.R) continue;
    dashLine(x0, y, lay.R, y, "rgba(34,184,240,0.55)", 1, [6, 4]);
  }

  // SuperTrend 5 min (Studie 25): Band einer 5-min-Kerze gilt ab ihrem Ende bis zum Ende der nächsten
  if (m.show.st5 && trade.superTrend5) {
    const st = trade.superTrend5;
    for (let i = 0; i < st.length; i++) {
      const e = st[i];
      if (e.endMs > limit) break;
      if (e.band == null || e.dir === 0) continue;
      const to = Math.min(i + 1 < st.length ? st[i + 1].endMs : e.endMs + 5 * MIN_MS, m.reveal ? Number.POSITIVE_INFINITY : m.cursor, m.t1);
      if (to < m.t0 || e.endMs > m.t1) continue;
      const y = yOf(e.band);
      ctx.globalAlpha = e.endMs > m.cursor ? 0.3 : 0.85;
      dashLine(Math.max(lay.L, xOf(e.endMs)), y, xOf(to), y, e.dir > 0 ? "rgba(60,240,160,0.9)" : "rgba(240,86,106,0.9)", 1.6, []);
      ctx.globalAlpha = 1;
    }
  }

  // Preisdaten
  const future = (t: number) => t > m.cursor;
  const drawCandle = (c: Candle, alpha: number, width: number) => {
    const xc = xOf(c.t + m.candleMs / 2);
    if (xc < lay.L - width || xc > lay.R + width) return;
    const upBar = c.o != null && c.c != null ? c.c >= c.o : null;
    const col = upBar == null ? COL.faint : upBar ? COL.up : COL.down;
    ctx.globalAlpha = alpha; ctx.strokeStyle = col; ctx.fillStyle = col;
    ctx.beginPath(); ctx.moveTo(Math.round(xc) + 0.5, yOf(c.h + 0.5)); ctx.lineTo(Math.round(xc) + 0.5, yOf(c.l - 0.5)); ctx.stroke();
    if (c.o != null && c.c != null) {
      const y0 = yOf(Math.max(c.o, c.c) + 0.5), y1 = yOf(Math.min(c.o, c.c) - 0.5);
      if (upBar) { ctx.fillStyle = COL.bg; ctx.fillRect(xc - width / 2, y0, width, Math.max(1, y1 - y0)); ctx.strokeRect(xc - width / 2 + 0.5, y0 + 0.5, width - 1, Math.max(1, y1 - y0) - 1); }
      else ctx.fillRect(xc - width / 2, y0, width, Math.max(1, y1 - y0));
    }
    ctx.globalAlpha = 1;
  };
  const cw = Math.max(1, Math.min(11, (m.candleMs / (m.t1 - m.t0)) * (lay.R - lay.L) * 0.72));
  const tape = trade.tape;
  if (m.mode === "ticks") {
    for (const c of m.candles) if (c.t + m.candleMs > m.t0 && c.t < m.t1 && (c.t + m.candleMs <= limit || m.reveal)) drawCandle(c, 0.16, cw);
    const bt = tape.buckets, b0 = lower(bt.t, m.t0 - tape.startMs - 60_000), b1 = lower(bt.t, m.t1 - tape.startMs + 1);
    ctx.lineWidth = 1;
    for (let i = b0; i < b1; i++) {
      const at = tape.startMs + bt.t[i]; if (at > limit) break;
      const x = Math.round(xOf(at)) + 0.5; ctx.globalAlpha = future(at) ? 0.3 : 0.75;
      ctx.strokeStyle = bt.d[i] > 0 ? "rgba(60,240,160,0.7)" : bt.d[i] < 0 ? "rgba(240,86,106,0.7)" : COL.faint;
      ctx.beginPath(); ctx.moveTo(x, yOf(bt.h[i] + 0.4)); ctx.lineTo(x, yOf(bt.l[i] - 0.4)); ctx.stroke();
    }
    const tk = tape.ticks, i0 = lower(tk.t, m.t0 - tape.startMs), i1 = lower(tk.t, m.t1 - tape.startMs + 1);
    for (let i = i0; i < i1; i++) {
      const at = tape.startMs + tk.t[i]; if (at > limit) break;
      const r = Math.min(7, 1.6 + Math.sqrt(tk.v[i]) * 0.9);
      ctx.globalAlpha = future(at) ? 0.3 : 0.85; ctx.fillStyle = tk.s[i] > 0 ? COL.up : tk.s[i] < 0 ? COL.down : COL.faint;
      ctx.beginPath(); ctx.arc(xOf(at), yOf(tk.p[i]), r, 0, Math.PI * 2); ctx.fill();
    }
    ctx.globalAlpha = 1;
  } else {
    for (const c of m.candles) {
      if (c.t + m.candleMs <= m.t0 || c.t >= m.t1) continue;
      if (c.t + m.candleMs <= m.cursor) drawCandle(c, 1, cw);
      else if (m.reveal) drawCandle(c, 0.3, cw);
    }
    if (m.partial && !m.reveal) drawCandle(m.partial, 0.9, cw);
  }

  // Bubbles ≥ Blockschwelle (Studie 25), sichtbar ab ihrem Ende
  if (m.show.bubbles && trade.bubbles) {
    for (const [t, p, v, s] of trade.bubbles) {
      if (t > limit || t < m.t0 || t > m.t1) continue;
      const r = Math.max(3, Math.min(14, Math.sqrt(v) * 0.45));
      ctx.globalAlpha = t > m.cursor ? 0.25 : 0.55;
      ctx.fillStyle = s > 0 ? COL.up : COL.down; ctx.beginPath(); ctx.arc(xOf(t), yOf(p), r, 0, Math.PI * 2); ctx.fill();
      ctx.globalAlpha = t > m.cursor ? 0.4 : 0.9; ctx.strokeStyle = COL.white; ctx.lineWidth = 1; ctx.stroke();
      ctx.globalAlpha = 1;
    }
  }

  // Studie 25: R (Retest-Berührung) und A (Absorptions-Schluss) als Zeitmarken oben im Chart
  if (trade.setup) {
    for (const [lab, t, col] of [["R", trade.setup.retestMs, "#f08a4b"], ["A", trade.setup.absorptionMs, "#f0d35a"]] as const) {
      if (t > limit || t < m.t0 || t > m.t1) continue;
      const x = xOf(t);
      dashLine(x, lay.T + 14, x, lay.B, "rgba(240,195,90,0.35)", 1, [2, 4]);
      ctx.fillStyle = COL.bg; ctx.beginPath(); ctx.arc(x, lay.T + 8, 7, 0, Math.PI * 2); ctx.fill();
      ctx.strokeStyle = col; ctx.lineWidth = 1.5; ctx.stroke(); ctx.lineWidth = 1;
      txt(lab, x, lay.T + 8.5, col, 9, "center");
    }
  }

  // Level-Beschriftungen erst nach den Kursdaten, damit keine Kerze sie verdeckt
  if (m.show.levels) for (const lv of trade.levels) {
    if (!knownAt(lv.fromMs, limit)) continue;
    const y = yOf(lv.px), x0 = levelX0(lv); if (y < lay.T || y > lay.B || x0 >= lay.R) continue;
    box(`${lv.label} ${pxText(lv.px, ts)}`, x0 + 2, y, "rgba(7,20,38,0.85)", COL.cyan, "left", true);
  }

  // Trade: Entscheidung, Fill, Stoppverlauf, Ziel, Ausstieg
  const side = trade.side;
  if (ex.decisionTs <= limit) {
    const x = xOf(ex.decisionTs);
    dashLine(x, lay.T, x, lay.B, "rgba(240,195,90,0.7)", 1, [2, 3]);
    const y = yOf(ex.decisionPx); ctx.fillStyle = COL.gold; ctx.beginPath(); ctx.moveTo(x, y - 5); ctx.lineTo(x + 5, y); ctx.lineTo(x, y + 5); ctx.lineTo(x - 5, y); ctx.closePath(); ctx.fill();
  }
  if (ex.fillTs <= limit) {
    const xEnd = xOf(Math.min(ex.exitTs, m.reveal ? ex.exitTs : m.cursor));
    const xf = xOf(ex.fillTs), yf = yOf(ex.fillPx);
    dashLine(xf, yf, xEnd, yf, "rgba(34,184,240,0.85)", 1.2, [6, 3]);
    // Stoppverlauf (Stufen)
    ctx.save(); ctx.strokeStyle = COL.down; ctx.lineWidth = 1.6; ctx.setLineDash([5, 3]); ctx.beginPath();
    const path = ex.stopPath, endT = Math.min(ex.exitTs, limit);
    for (let i = 0; i < path.length; i++) {
      const [t, px] = path[i]; if (t > endT) break;
      const tNext = i + 1 < path.length ? Math.min(path[i + 1][0], endT) : endT;
      const y = yOf(px);
      if (i === 0) ctx.moveTo(xOf(t), y); else ctx.lineTo(xOf(t), y);
      ctx.lineTo(xOf(tNext), y);
    }
    ctx.stroke(); ctx.restore();
    for (let i = 1; i < path.length; i++) {
      const [t, px, lab] = path[i]; if (t > endT) break;
      const x = xOf(t), y = yOf(px); ctx.fillStyle = COL.down; ctx.beginPath(); ctx.arc(x, y, 3, 0, Math.PI * 2); ctx.fill();
      txt(lab === "Break-even" ? "BE" : lab, x + 5, y + (side > 0 ? 9 : -9), COL.down, 9);
    }
    if (ex.target != null) dashLine(xf, yOf(ex.target), xEnd, yOf(ex.target), "rgba(60,240,160,0.8)", 1.2, [6, 3]);
    ctx.fillStyle = COL.cyan; ctx.strokeStyle = COL.bg; ctx.lineWidth = 1.5; ctx.beginPath();
    if (side > 0) { ctx.moveTo(xf, yf - 1); ctx.lineTo(xf - 6, yf + 9); ctx.lineTo(xf + 6, yf + 9); } else { ctx.moveTo(xf, yf + 1); ctx.lineTo(xf - 6, yf - 9); ctx.lineTo(xf + 6, yf - 9); }
    ctx.closePath(); ctx.fill(); ctx.stroke(); ctx.lineWidth = 1;
    box(`Fill ${pxText(ex.fillPx, ts)}`, xf + 8, yf + (side > 0 ? 16 : -16), "rgba(7,20,38,0.9)", COL.cyan, "left", true);
  }
  if (ex.exitTs <= limit) {
    const x = xOf(ex.exitTs), y = yOf(ex.exitPx), col = ex.netS1 >= 0 ? COL.up : COL.down;
    ctx.fillStyle = col; ctx.strokeStyle = COL.white; ctx.lineWidth = 1.2; ctx.fillRect(x - 5, y - 5, 10, 10); ctx.strokeRect(x - 5, y - 5, 10, 10); ctx.lineWidth = 1;
    const lab = `Ausstieg ${pxText(ex.exitPx, ts)} · ${ex.netS1 >= 0 ? "+" : ""}${ex.netS1.toFixed(2)} $`;
    ctx.font = `10px ${FONT}`; const flip = x + 9 + ctx.measureText(lab).width + 8 > lay.R;
    box(lab, flip ? x - 9 : x + 9, y, "rgba(7,20,38,0.9)", col, flip ? "right" : "left", true);
  }
  ctx.restore(); // Ende Plot-Clip

  // Delta-Panel: je Kerze Delta (mit Min/Max-Docht, falls exportiert), im Tick-Modus Volumen je Pixelspalte
  ctx.fillStyle = "rgba(10,26,48,0.6)"; ctx.fillRect(lay.L, lay.dT, lay.R - lay.L, lay.dB - lay.dT);
  const mid = (lay.dT + lay.dB) / 2;
  ctx.strokeStyle = COL.axis; ctx.beginPath(); ctx.moveTo(lay.L, Math.round(mid) + 0.5); ctx.lineTo(lay.R, Math.round(mid) + 0.5); ctx.stroke();
  if (m.mode === "ticks") {
    const cols = Math.max(1, Math.floor(lay.R - lay.L)), buy = new Float64Array(cols), sell = new Float64Array(cols);
    const add = (at: number, b: number, s: number) => { const c = Math.floor(xOf(at) - lay.L); if (c >= 0 && c < cols) { buy[c] += b; sell[c] += s; } };
    const tk = tape.ticks; for (let i = lower(tk.t, m.t0 - tape.startMs); i < tk.t.length; i++) { const at = tape.startMs + tk.t[i]; if (at > Math.min(limit, m.t1)) break; if (tk.s[i] > 0) add(at, tk.v[i], 0); else add(at, 0, tk.v[i]); }
    const bt = tape.buckets; for (let i = lower(bt.t, m.t0 - tape.startMs); i < bt.t.length; i++) { const at = tape.startMs + bt.t[i]; if (at > Math.min(limit, m.t1)) break; add(at, (bt.v[i] + bt.d[i]) / 2, (bt.v[i] - bt.d[i]) / 2); }
    let mx = 1; for (let c = 0; c < cols; c++) mx = Math.max(mx, buy[c], sell[c]);
    const hh = (lay.dB - lay.dT) / 2 - 2;
    for (let c = 0; c < cols; c++) {
      if (buy[c] > 0) { ctx.fillStyle = "rgba(60,240,160,0.75)"; ctx.fillRect(lay.L + c, mid - (buy[c] / mx) * hh, 1, (buy[c] / mx) * hh); }
      if (sell[c] > 0) { ctx.fillStyle = "rgba(240,86,106,0.75)"; ctx.fillRect(lay.L + c, mid, 1, (sell[c] / mx) * hh); }
    }
    txt("Volumen je Pixel: Käufer oben, Verkäufer unten", lay.L + 4, lay.dT + 8, COL.faint, 9);
  } else {
    const vis = m.candles.filter((c) => c.t + m.candleMs > m.t0 && c.t < m.t1 && (c.t + m.candleMs <= m.cursor || m.reveal));
    if (m.partial && !m.reveal) vis.push(m.partial);
    let mx = 1; for (const c of vis) mx = Math.max(mx, Math.abs(c.d), Math.abs(c.dMin ?? 0), Math.abs(c.dMax ?? 0));
    const hh = (lay.dB - lay.dT) / 2 - 3, yD = (d: number) => mid - (d / mx) * hh;
    for (const c of vis) {
      const xc = xOf(c.t + m.candleMs / 2), col = c.d >= 0 ? COL.up : COL.down;
      ctx.globalAlpha = c.t + m.candleMs > m.cursor && m.reveal ? 0.3 : 1;
      if (c.dMin != null && c.dMax != null) { ctx.strokeStyle = col; ctx.beginPath(); ctx.moveTo(Math.round(xc) + 0.5, yD(c.dMax)); ctx.lineTo(Math.round(xc) + 0.5, yD(c.dMin)); ctx.stroke(); }
      ctx.fillStyle = col; const y0 = Math.min(mid, yD(c.d)), h = Math.max(1, Math.abs(yD(c.d) - mid)); ctx.fillRect(xc - cw / 2, y0, cw, h);
      ctx.globalAlpha = 1;
    }
    txt(vis.some((c) => c.dMin != null) ? "Delta je Kerze · Docht = Min/Max-Delta in der Kerze" : "Delta je Kerze", lay.L + 4, lay.dT + 8, COL.faint, 9);
  }

  // Profilstreifen rechts
  if (m.strip) {
    const s = m.strip, sw = lay.sR - lay.sL;
    ctx.fillStyle = "rgba(10,26,48,0.75)"; ctx.fillRect(lay.sL, lay.T, sw, lay.B - lay.T);
    let mx = 0; for (const v of s.profile.vol) if (v > mx) mx = v;
    ctx.save(); ctx.beginPath(); ctx.rect(lay.sL, lay.T, sw, lay.B - lay.T); ctx.clip();
    for (const [a, b, poc] of s.zones) { const y0 = yOf(b + 0.5), y1 = yOf(a - 0.5); ctx.fillStyle = `rgba(${COL.zone},${poc ? 0.2 : 0.12})`; ctx.fillRect(lay.sL, y0, sw, y1 - y0); }
    if (mx > 0) for (let k = 0; k < s.profile.vol.length; k++) {
      const v = s.profile.vol[k]; if (v <= 0) continue;
      const q = s.profile.lo + k, y0 = yOf(q + 0.5), h = Math.max(1, tickH - (tickH > 5 ? 1 : 0)), w = (v / mx) * (sw - 6);
      const wb = (s.profile.buy[k] / v) * w;
      ctx.fillStyle = "rgba(60,240,160,0.55)"; ctx.fillRect(lay.sL + 3, y0, wb, h);
      ctx.fillStyle = "rgba(240,86,106,0.55)"; ctx.fillRect(lay.sL + 3 + wb, y0, w - wb, h);
    }
    if (s.va) {
      dashLine(lay.sL, yOf(s.va.poc), lay.sR, yOf(s.va.poc), COL.gold, 1.4, []);
      dashLine(lay.sL, yOf(s.va.vah + 0.5), lay.sR, yOf(s.va.vah + 0.5), "rgba(51,140,237,0.9)", 1, [3, 3]);
      dashLine(lay.sL, yOf(s.va.val - 0.5), lay.sR, yOf(s.va.val - 0.5), "rgba(51,140,237,0.9)", 1, [3, 3]);
      txt("POC", lay.sR - 2, yOf(s.va.poc) - 6, COL.gold, 9, "right");
      txt("VAH", lay.sR - 2, yOf(s.va.vah + 0.5) - 6, "#6fa8f0", 9, "right");
      txt("VAL", lay.sR - 2, yOf(s.va.val - 0.5) + 7, "#6fa8f0", 9, "right");
    }
    ctx.restore();
    txt(s.title, lay.sL + 2, lay.T - 11, COL.text, 9.5);
    if (s.note) txt(s.note, lay.sL + 2, lay.B + 5, COL.faint, 8.5, "left", "top");
  }

  // Achsen
  ctx.fillStyle = COL.bg; ctx.fillRect(lay.aL, 0, lay.W - lay.aL, lay.H);
  for (let p = Math.ceil(pLo / stepT) * stepT; p <= pHi; p += stepT) { const y = yOf(p); if (y > lay.T + 4 && y < lay.B - 4) txt(pxText(p, ts), lay.aL + 6, y, COL.faint, 10); }
  for (let t = Math.ceil(m.t0 / tStep) * tStep; t <= m.t1; t += tStep) {
    const x = xOf(t); if (x < lay.L + 20 || x > lay.R - 20) continue;
    txt(etClock(t).slice(0, tStep >= MIN_MS ? 5 : 8), x, lay.dB + 11, COL.faint, 10, "center");
  }
  for (const w of trade.windows) {
    if (w.fromMs > limit || w.toMs < m.t0 || w.fromMs > m.t1) continue;
    txt(w.label, Math.max(lay.L + 2, xOf(w.fromMs) + 3), lay.T - 11, "rgba(34,184,240,0.85)", 9);
  }

  // Cursor + letzter Preis
  if (m.cursor >= m.t0 && m.cursor <= m.t1) {
    const x = Math.round(xOf(m.cursor)) + 0.5;
    ctx.strokeStyle = "rgba(238,252,246,0.55)"; ctx.beginPath(); ctx.moveTo(x, lay.T); ctx.lineTo(x, lay.dB); ctx.stroke();
    box(etClock(m.cursor, true), x, lay.dB + 11, "#1d3654", COL.white, "center");
  }
  const last = lastPrice(m);
  if (last != null) { const y = yOf(last); if (y > lay.T && y < lay.B) box(pxText(last, ts), lay.aL + 2, y, COL.cyan, "#020d1e"); }
  const stopNow = stopAt(ex, Math.min(m.cursor, ex.exitTs - 1));
  const edgeBox = (label: string, px: number, bg: string) => {
    const y = yOf(px);
    if (y > lay.T && y < lay.B) box(`${label} ${pxText(px, ts)}`, lay.aL + 2, y, bg, "#020d1e");
    else box(`${label} ${pxText(px, ts)} ${y <= lay.T ? "↑" : "↓"}`, lay.W - 2, y <= lay.T ? lay.T + 9 : lay.B - 9, bg, "#020d1e", "right"); // außerhalb: Randmarke, rechtsbündig
  };
  if (stopNow != null && m.cursor < ex.exitTs) edgeBox("Stop", stopNow, "rgba(240,86,106,0.9)");
  if (ex.target != null && m.cursor >= ex.fillTs && m.cursor < ex.exitTs) edgeBox("Ziel", ex.target, "rgba(60,240,160,0.9)");

  // Fadenkreuz + Tooltip
  if (m.hover && m.hover.x >= lay.L && m.hover.x <= lay.R && m.hover.y >= lay.T && m.hover.y <= lay.dB) {
    dashLine(m.hover.x, lay.T, m.hover.x, lay.dB, "rgba(169,195,207,0.35)", 1, [3, 3]);
    if (m.hover.y <= lay.B) {
      dashLine(lay.L, m.hover.y, lay.R, m.hover.y, "rgba(169,195,207,0.35)", 1, [3, 3]);
      const p = pLo + ((lay.B - m.hover.y) / (lay.B - lay.T)) * (pHi - pLo);
      box(pxText(Math.round(p), ts), lay.aL + 2, m.hover.y, "#2a4868", COL.white);
    }
    if (m.hover.lines.length) {
      ctx.font = `10px ${FONT}`;
      const w = Math.max(...m.hover.lines.map((l) => ctx.measureText(l).width)) + 12, h = m.hover.lines.length * 14 + 8;
      const bx = m.hover.x + 14 + w > lay.R ? m.hover.x - 14 - w : m.hover.x + 14, by = Math.max(lay.T, Math.min(m.hover.y - h / 2, lay.B - h));
      ctx.fillStyle = "rgba(10,26,48,0.95)"; ctx.strokeStyle = COL.axis; ctx.fillRect(bx, by, w, h); ctx.strokeRect(bx + 0.5, by + 0.5, w - 1, h - 1);
      m.hover.lines.forEach((l, i) => txt(l, bx + 6, by + 11 + i * 14, i === 0 ? COL.white : COL.text, 10));
    }
  }
}

/** Letzter bekannter Preis bis zum Cursor (Tape-Tick, sonst Kerzenschluss). */
export function lastPrice(m: DrawModel): number | null {
  const tp = m.trade.tape, rel = m.cursor - tp.startMs;
  if (rel >= 0 && m.cursor < tp.endMs) {
    const tk = tp.ticks, bt = tp.buckets;
    const i = lower(tk.t, rel + 1) - 1, j = lower(bt.t, rel + 1) - 1;
    const ti = i >= 0 ? tk.t[i] : -1, tj = j >= 0 ? bt.t[j] : -1;
    if (ti >= 0 || tj >= 0) return ti >= tj ? tk.p[i] : bt.c[j];
  }
  if (m.partial?.c != null) return m.partial.c;
  let best: Candle | null = null;
  for (const c of m.candles) if (c.t + m.candleMs <= m.cursor) best = c; else break;
  return best?.c ?? null;
}

/** Preisbereich der sichtbaren, bis zum Cursor bekannten Daten (plus Trade-Marken), mit Rand. */
export function fitRange(trade: GtTrade, candles: Candle[], candleMs: number, mode: ChartMode, t0: number, t1: number, limit: number): [number, number] | null {
  let lo = Infinity, hi = -Infinity;
  const take = (a: number, b: number) => { if (a < lo) lo = a; if (b > hi) hi = b; };
  for (const c of candles) if (c.t + candleMs > t0 && c.t < t1 && c.t + candleMs <= limit) take(c.l, c.h);
  if (mode === "ticks" || candles.length === 0) {
    const tp = trade.tape, tk = tp.ticks, bt = tp.buckets;
    for (let i = lower(tk.t, t0 - tp.startMs); i < tk.t.length; i++) { const at = tp.startMs + tk.t[i]; if (at > Math.min(t1, limit)) break; take(tk.p[i], tk.p[i]); }
    for (let i = lower(bt.t, t0 - tp.startMs); i < bt.t.length; i++) { const at = tp.startMs + bt.t[i]; if (at > Math.min(t1, limit)) break; take(bt.l[i], bt.h[i]); }
  }
  const ex = trade.execution;
  const inTrade = ex.fillTs <= limit && ex.fillTs <= t1 && Math.min(ex.exitTs, limit) >= t0;
  if (inTrade) take(ex.fillPx, ex.fillPx);
  if (!Number.isFinite(lo)) return null;
  if (inTrade) {
    // Stop/Ziel nur einbeziehen, wenn sie nahe am Kursgeschehen liegen; weit entfernte zeigt der Chart als Randmarke (↑/↓).
    const a = lo, b = hi, reach = Math.max(40, 1.5 * (b - a));
    const near = (p: number) => p >= a - reach && p <= b + reach;
    const s = stopAt(ex, Math.min(limit, ex.exitTs)); if (s != null && near(s)) take(s, s);
    if (ex.target != null && near(ex.target)) take(ex.target, ex.target);
  }
  const span = Math.max(12, hi - lo), pad = span * 0.08;
  return [lo - pad, lo + span + pad];
}

/** 5-Minuten-Kerzen aus 1-Minuten-Kerzen (ausgerichtet an Epochenminuten, also an ET-5-Minuten-Marken). */
export function aggregateCandles(c1: Candle[], minutes: number): Candle[] {
  const out: Candle[] = []; const step = minutes * MIN_MS;
  for (const c of c1) {
    const t = Math.floor(c.t / step) * step, last = out[out.length - 1];
    if (!last || last.t !== t) { out.push({ ...c, t, dMin: c.dMin, dMax: c.dMax }); continue; }
    const base = last.d;
    last.h = Math.max(last.h, c.h); last.l = Math.min(last.l, c.l); last.c = c.c; last.v += c.v; last.d += c.d;
    if (last.dMin != null && last.dMax != null && c.dMin != null && c.dMax != null) { last.dMin = Math.min(last.dMin, base + c.dMin); last.dMax = Math.max(last.dMax, base + c.dMax); }
    else { last.dMin = undefined; last.dMax = undefined; }
  }
  return out;
}

/** Laufende Kerze [Start, Cursor] nur aus vollen Tape-Ticks bzw. vollständig abgeschlossenen Buckets – sonst null. */
export function partialCandle(trade: GtTrade, startMs: number, cursor: number): Candle | null {
  const tp = trade.tape;
  if (startMs < tp.startMs || cursor >= tp.endMs || cursor <= startMs) return null;
  const tk = tp.ticks, bt = tp.buckets;
  const step = bucketStepMs(tp); // obere Schranke der Export-Bucketbreite (vorsichtig)
  type Ev = { t: number; o: number; h: number; l: number; c: number; v: number; d: number };
  const evs: Ev[] = [];
  for (let i = lower(tk.t, startMs - tp.startMs); i < tk.t.length; i++) { const at = tp.startMs + tk.t[i]; if (at > cursor) break; const p = tk.p[i]; evs.push({ t: at, o: p, h: p, l: p, c: p, v: tk.v[i], d: tk.s[i] * tk.v[i] }); }
  for (let i = lower(bt.t, startMs - tp.startMs - step); i < bt.t.length; i++) {
    const at = tp.startMs + bt.t[i]; if (at > cursor) break;
    if (at < startMs) { if (at + step > startMs) return null; continue; }     // Bucket überlappt den Kerzenbeginn → unbekannt
    if (at + step > cursor) return null;                                       // Bucket noch nicht abgeschlossen
    evs.push({ t: at, o: bt.o[i], h: bt.h[i], l: bt.l[i], c: bt.c[i], v: bt.v[i], d: bt.d[i] });
  }
  if (!evs.length) return null;
  evs.sort((a, b) => a.t - b.t);
  const c: Candle = { t: startMs, o: evs[0].o, h: -Infinity, l: Infinity, c: evs[evs.length - 1].c, v: 0, d: 0 };
  for (const e of evs) { c.h = Math.max(c.h, e.h); c.l = Math.min(c.l, e.l); c.v += e.v; c.d += e.d; }
  return c;
}

