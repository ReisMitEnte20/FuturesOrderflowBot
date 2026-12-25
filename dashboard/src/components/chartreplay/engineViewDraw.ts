// Engine-Ansicht: Zeichnen wie in den Engine-GIFs (1280 × 820 logisch, skaliert). Oben der Tag mit allen Kontextebenen
// (Kerzen, VWAP live, Vortag/Overnight/Vorwoche, HVN 15/30/60/240/1440, LVN, Setup-Zone, laufendes RTH-Profil mit POC/VA),
// unten links Tick für Tick mit Bubbles, unten Mitte die 4RxV-Kerzen mit live mitlaufendem Delta/Min/Max und Delta-Uhr,
// rechts das Protokoll (Abfolge live geprüft, Kontext, Ausführung, Nachrechnung). Alles nur bis zum Cursor. Nur lesen.
import { etClock, MIN_MS, pxText, valueArea, type Candle, type ProfileAt } from "../../lib/genesisTrades.ts";
import { type BarsAt } from "../../lib/rangeBarsReplay.ts";
import { KIND_COLOR, KIND_NAME, signedDe, vwapLine, type EvTrade, type EvView, type FlipLive } from "../../lib/engineView.ts";

export const EV_W = 1280, EV_H = 820;
export const EV_A = { x0: 20, y0: 80, x1: 890, y1: 380, px0: 74, px1: 796, py0: 104, py1: 356, pf0: 800, pf1: 884 };
export const EV_B = { x0: 20, y0: 388, x1: 450, y1: 764, px0: 70, px1: 444, py0: 412, py1: 738 };
export const EV_C = { x0: 460, y0: 388, x1: 890, y1: 764, px0: 506, px1: 884, py0: 412, py1: 616 };
const BG = "#191919", PANEL = "#202020", GRID = "#2c2c2c", TXT = "#efefef", TXT2 = "#9c9c9c", UP = "#0aac23", DN = "#eb6263";
const BLUE = "#338ced", ORANGE = "#e76624", VIOLET = "#9887ef", GOLD = "#d6a531";
const SANS = "Segoe UI, system-ui, sans-serif", MONO = "Consolas, 'JetBrains Mono', monospace";

export type EvLayers = { zones: boolean; levels: boolean; vwap: boolean; profile: boolean; bubbles: boolean };
export type EvModel = {
  tr: EvTrade; ms: number; view: EvView; spanB: number; layers: EvLayers; hover: { x: number; y: number } | null;
  candles: Candle[]; bars: BarsAt; flip: FlipLive | null; profile: ProfileAt | null; vwap: number | null;
  title: string; summary: string[]; kiosk: boolean;
};

export const xOfMs = (v: EvView, ms: number) => EV_A.px0 + ((ms - v.from) / Math.max(1, v.to - v.from)) * (EV_A.px1 - EV_A.px0);
export const msOfX = (v: EvView, x: number) => v.from + ((x - EV_A.px0) / (EV_A.px1 - EV_A.px0)) * (v.to - v.from);
export const inRect = (r: { x0: number; y0: number; x1: number; y1: number }, x: number, y: number) => x >= r.x0 && x <= r.x1 && y >= r.y0 && y <= r.y1;

export function drawEngineView(c: CanvasRenderingContext2D, m: EvModel) {
  const { tr, ms } = m, ts = tr.tickSize, side = tr.side, ex = tr.execution, su = tr.setup;
  const px = (t: number) => pxText(t, ts);
  const font = (sz: number, bold = false, mono = false) => { c.font = `${bold ? "600 " : ""}${sz}px ${mono ? MONO : SANS}`; };
  const T = (x: number, y: number, s: string, col = TXT, sz = 11, bold = false, align: CanvasTextAlign = "left", mono = false) => {
    font(sz, bold, mono); c.fillStyle = col; c.textAlign = align; c.textBaseline = "top"; c.fillText(s, x, y);
  };
  const TB = (x: number, y: number, s: string, col = TXT, sz = 10, bold = true, align: CanvasTextAlign = "left") => {
    font(sz, bold); const w = c.measureText(s).width, x0 = align === "right" ? x - w : align === "center" ? x - w / 2 : x;
    c.fillStyle = "rgba(25,25,25,0.86)"; c.fillRect(x0 - 3, y - 2, w + 6, sz + 5); T(x, y, s, col, sz, bold, align);
  };
  const line = (pts: [number, number][], col: string, w = 1, dash: number[] = []) => {
    if (pts.length < 2) return; c.strokeStyle = col; c.lineWidth = w; c.setLineDash(dash); c.beginPath();
    pts.forEach(([x, y], i) => (i ? c.lineTo(x, y) : c.moveTo(x, y))); c.stroke(); c.setLineDash([]);
  };
  const rect = (x0: number, y0: number, x1: number, y1: number, fill: string) => { c.fillStyle = fill; c.fillRect(Math.min(x0, x1), Math.min(y0, y1), Math.abs(x1 - x0), Math.abs(y1 - y0)); };
  const clip = (r: { px0: number; py0: number; px1: number; py1: number }, f: () => void) => {
    c.save(); c.beginPath(); c.rect(r.px0, r.py0 - 2, r.px1 - r.px0, r.py1 - r.py0 + 4); c.clip(); f(); c.restore();
  };
  const known = (t: number | null | undefined) => t != null && t <= ms;

  rect(0, 0, EV_W, EV_H, BG);
  // ---------------------------------------------------------------- Kopf
  T(20, 10, m.title, TXT, 19, true);
  T(20, 38, "Abfolge (vorab eingefroren): Retest einer Kontextzone von außen → Heavy Absorption genau dort → in der Folgekerze dreht das",
    TXT2, 11.5);
  T(20, 56, "laufende Delta vom Min-Delta ins Plus und die 4RxV-Kerze wird grün → Markt +100 ms · Stop unter dem Flip-Tief · Kosten aus config/",
    TXT2, 11.5);
  const tickMode = m.flip != null && (m.flip.state === "laeuft" || m.flip.state === "ausgeloest");
  T(1266, 14, `${tickMode ? "TICK FÜR TICK · " : ""}Stand ${etClock(ms, true)} ET`, tickMode ? ORANGE : TXT2, 12, true, "right");

  // ---------------------------------------------------------------- Panel A: Tag mit allen Kontextebenen
  const A = EV_A, v = m.view;
  rect(A.x0, A.y0, A.x1, A.y1, PANEL);
  T(A.x0 + 8, A.y0 + 4, "1-min-Kerzen · VWAP (orange) · Vortag/Overnight/Vorwoche · HVN 15/30/60/240/1440 · LVN · RTH-Profil", TXT, 12, true);
  const vis = m.candles.filter((k) => k.t + MIN_MS > v.from && k.t < v.to);
  const pr: number[] = [];
  vis.forEach((k) => { pr.push(k.h, k.l); });
  if (su && known(su.retestMs)) pr.push(su.zone.lo, su.zone.hi);
  if (known(ex.fillTs)) pr.push(ex.fillPx, ex.stop0, ...(ex.target != null ? [ex.target] : []));
  if (known(ex.exitTs)) pr.push(ex.exitPx);
  let lo = Math.min(...pr), hi = Math.max(...pr);
  if (!isFinite(lo)) { lo = ex.decisionPx - 40; hi = ex.decisionPx + 40; }
  const pad = Math.max(6, (hi - lo) * 0.08); lo -= pad; hi += pad;
  const ay = (p: number) => A.py1 - ((p - lo) / (hi - lo)) * (A.py1 - A.py0);
  // Raster
  const stepP = niceTicks(hi - lo, 6);
  font(9);
  for (let p = Math.ceil(lo / stepP) * stepP; p <= hi; p += stepP) { line([[A.px0, ay(p)], [A.px1, ay(p)]], GRID); T(A.px0 - 5, ay(p) - 6, px(p), TXT2, 9, false, "right"); }
  const stepT = timeTick(v.to - v.from);
  for (let t = Math.ceil(v.from / stepT) * stepT; t <= v.to; t += stepT) {
    const x = xOfMs(v, t); line([[x, A.py1], [x, A.py1 + 4]], TXT2); T(x, A.py1 + 6, etClock(t).slice(0, 5), TXT2, 9, false, "center");
  }
  clip(A, () => {
    // Entscheidungsfenster
    for (const w of tr.windows) rect(Math.max(A.px0, xOfMs(v, w.fromMs)), A.py0, Math.min(A.px1, xOfMs(v, w.toMs)), A.py1, "#232323");
    // Zonen (erst ab Bekanntwerden, bis Verbrauch bzw. Cursor)
    const labY: number[] = [];
    if (m.layers.zones) for (const z of freshZones(tr, ms)) {
      const from = z.fromMs ?? v.from; if (from > ms) continue;
      const to = Math.min(z.toMs ?? ms, ms), col = KIND_COLOR[z.kind ?? "SETUP"] ?? GOLD, setupZ = z.kind === "SETUP";
      const x0 = Math.max(A.px0, xOfMs(v, from)), x1 = Math.min(A.px1, xOfMs(v, to));
      if (x1 <= x0) continue;
      c.globalAlpha = setupZ ? 0.28 : 0.11; rect(x0, ay(z.hi + 0.5), x1, ay(z.lo - 0.5), col); c.globalAlpha = 1;
      if (setupZ) { c.strokeStyle = col; c.lineWidth = 1.2; c.strokeRect(x0, ay(z.hi + 0.5), x1 - x0, ay(z.lo - 0.5) - ay(z.hi + 0.5)); }
      const ly = ay(z.hi + 0.5) - 11;
      if (ay(z.hi) > A.py0 + 4 && ay(z.lo) < A.py1 && (setupZ || labY.every((q) => Math.abs(q - ly) > 10))) { T(x0 + 3, ly, z.label, col, 8.5, setupZ); labY.push(ly); }
    }
    // Level
    if (m.layers.levels) for (const L of tr.levels) {
      if (L.fromMs != null && L.fromMs > ms) continue;
      const col = KIND_COLOR[L.kind ?? "PD"] ?? GOLD, y = ay(L.px);
      if (y < A.py0 || y > A.py1) continue;
      line([[A.px0, y], [A.px1, y]], col, 1, [6, 4]); TB(A.px1 - 4, y - 12, `${L.label} ${px(L.px)}`, col, 8.5, true, "right");
    }
    // Kerzen
    const span = v.to - v.from, cw = Math.max(1, Math.min(9, ((A.px1 - A.px0) * MIN_MS) / span * 0.36));
    for (const k of vis) {
      const x = xOfMs(v, k.t + MIN_MS / 2), o = k.o ?? k.c ?? k.l, cl = k.c ?? k.o ?? k.h, col = cl >= o ? UP : DN;
      line([[x, ay(k.h)], [x, ay(k.l)]], col, 1); rect(x - cw, ay(o), x + cw, ay(cl) + (o === cl ? 1 : 0), col);
    }
    // VWAP
    if (m.layers.vwap) line(vwapLine(tr, v.from, v.to, ms).map(([t, p]) => [xOfMs(v, t), ay(p)] as [number, number]), ORANGE, 1.6);
    // Phasen-Marken
    const mark = (t: number, lab: string, col: string, row: number) => {
      if (!known(t) || t < v.from || t > v.to) return; const x = xOfMs(v, t);
      line([[x, A.py0], [x, A.py1]], col, 1, [3, 4]); TB(x + 3, A.py0 + 2 + row * 14, lab, col, 9.5);
    };
    if (su) { mark(su.retestMs, `① Retest ${etClock(su.retestMs)}`, VIOLET, 0); mark(su.absorptionMs, `② Absorption ${etClock(su.absorptionMs)}`, GOLD, 1); }
    mark(ex.decisionTs, `③ Flip ${etClock(ex.decisionTs)}`, side > 0 ? UP : DN, 2);
    // Ausführung
    if (known(ex.fillTs)) {
      const xf = xOfMs(v, ex.fillTs), xe = xOfMs(v, Math.min(ms, ex.exitTs));
      line([[xf, ay(ex.stop0)], [xe, ay(ex.stop0)]], DN, 1.3, [4, 3]); TB(xf + 4, ay(ex.stop0) + (side > 0 ? 3 : -15), `Stop ${px(ex.stop0)}`, DN, 9);
      if (ex.target != null) { line([[xf, ay(ex.target)], [xe, ay(ex.target)]], UP, 1.3, [4, 3]); TB(xf + 4, ay(ex.target) - 13, `Ziel ${px(ex.target)}`, UP, 9); }
      const y = ay(ex.fillPx), s = 7; c.fillStyle = BLUE; c.beginPath(); c.moveTo(xf, y); c.lineTo(xf - s, y + side * s * 1.4); c.lineTo(xf + s, y + side * s * 1.4); c.fill();
    }
    if (known(ex.exitTs)) { const x = xOfMs(v, ex.exitTs), y = ay(ex.exitPx); line([[x - 5, y - 5], [x + 5, y + 5]], TXT, 2); line([[x - 5, y + 5], [x + 5, y - 5]], TXT, 2); }
    // Cursor
    const xc = xOfMs(v, ms); if (xc >= A.px0 && xc <= A.px1) line([[xc, A.py0], [xc, A.py1]], "#d0d0d0", 1);
  });
  // Level außerhalb des Bildes: Randmarke
  if (m.layers.levels) {
    let up = 0, dn = 0;
    for (const L of tr.levels) {
      if (L.fromMs != null && L.fromMs > ms) continue; const y = ay(L.px), col = KIND_COLOR[L.kind ?? "PD"] ?? GOLD;
      if (y < A.py0 && up < 3) { TB(A.px1 - 4, A.py0 + 2 + 13 * up++, `↑ ${L.label} ${px(L.px)}`, col, 8.5, false, "right"); }
      else if (y > A.py1 && dn < 3) { TB(A.px1 - 4, A.py1 - 14 - 13 * dn++, `↓ ${L.label} ${px(L.px)}`, col, 8.5, false, "right"); }
    }
  }
  // VWAP außerhalb des Bildes: Randmarke mit Abstand
  if (m.layers.vwap && m.vwap != null && (ay(m.vwap) < A.py0 || ay(m.vwap) > A.py1)) {
    const up = ay(m.vwap) < A.py0, d = Math.round(m.vwap - (lastPrice(tr, ms) ?? m.vwap));
    TB(A.px0 + 4, up ? A.py0 + 2 : A.py1 - 14, `${up ? "↑" : "↓"} VWAP ${px(Math.round(m.vwap))} (${signedDe(d)} Ticks)`, ORANGE, 9.5);
  }
  // RTH-Profil (laufend) mit POC und Value Area
  if (m.layers.profile && m.profile && m.profile.profile.vol.length) {
    const pf = m.profile.profile, va = valueArea(pf.lo, pf.vol), mx = Math.max(...pf.vol);
    rect(A.pf0, A.py0, A.pf1, A.py1, "#1c1c1c");
    for (let i = 0; i < pf.vol.length; i++) {
      const p = pf.lo + i, y = ay(p); if (y < A.py0 || y > A.py1 || !pf.vol[i]) continue;
      const w = (pf.vol[i] / mx) * (A.pf1 - A.pf0 - 4), inVa = va && p >= va.val && p <= va.vah;
      rect(A.pf0 + 2, y - 0.6, A.pf0 + 2 + w, y + 0.6, va && p === va.poc ? ORANGE : inVa ? "#5d6b7a" : "#3d434a");
    }
    if (va) { const y = ay(va.poc); if (y >= A.py0 && y <= A.py1) TB(A.pf1 - 2, y - 12, `POC ${px(va.poc)}`, ORANGE, 8.5, true, "right"); }
    T(A.pf0 + 2, A.py0 - 14, "RTH-Profil", TXT2, 8.5);
  }
  // Hover
  if (m.hover && inRect({ x0: A.px0, y0: A.py0, x1: A.px1, y1: A.py1 }, m.hover.x, m.hover.y)) {
    const hx = m.hover.x, hy = m.hover.y, hp = lo + ((A.py1 - hy) / (A.py1 - A.py0)) * (hi - lo), ht = msOfX(v, hx);
    line([[hx, A.py0], [hx, A.py1]], "#666", 1, [2, 3]); line([[A.px0, hy], [A.px1, hy]], "#666", 1, [2, 3]);
    const k = vis.find((q) => ht >= q.t && ht < q.t + MIN_MS);
    const s = k ? `${etClock(k.t).slice(0, 5)} O ${px(k.o ?? 0)} H ${px(k.h)} T ${px(k.l)} S ${px(k.c ?? 0)} Δ ${signedDe(k.d)}${k.dMin != null ? ` (Min ${signedDe(k.dMin)} / Max ${signedDe(k.dMax ?? 0)})` : ""}` : etClock(ht);
    TB(Math.min(hx + 8, A.px1 - 330), Math.max(A.py0 + 2, hy - 18), `${s} · ${px(Math.round(hp))}`, TXT, 9.5, false);
  }

  // ---------------------------------------------------------------- Panel B: Tick für Tick
  const B = EV_B; rect(B.x0, B.y0, B.x1, B.y1, PANEL);
  const b0 = ms - m.spanB, b1 = ms + m.spanB * 0.12;
  T(B.x0 + 8, B.y0 + 4, `Tick für Tick (${Math.round(m.spanB / 1000)} s) · Bubbles ≥ ${Math.round(tr.ctx?.bubbleThr ?? 0)} Kontrakte`, TXT, 12, true);
  const tk = tr.tape.ticks, st = tr.tape.startMs, idx: number[] = [];
  for (let i = 0; i < tk.t.length; i++) { const t = st + tk.t[i]; if (t < b0) continue; if (t > ms) break; idx.push(i); }
  const bk = tr.tape.buckets, bIdx: number[] = [];
  for (let i = 0; i < bk.t.length; i++) { const t = st + bk.t[i]; if (t >= b0 && t <= ms) bIdx.push(i); }
  const bp: number[] = [...idx.map((i) => tk.p[i]), ...bIdx.flatMap((i) => [bk.h[i], bk.l[i]])];
  const zoneNear = su != null && known(su.retestMs) && ms <= ex.fillTs + 60_000;   // Zone nur rund um den Einstieg im Preisbereich
  if (su && zoneNear) bp.push(su.zone.lo, su.zone.hi);
  if (known(ex.fillTs) && ms - ex.fillTs < m.spanB * 1.5) bp.push(ex.fillPx);
  let blo = Math.min(...bp), bhi = Math.max(...bp);
  if (!isFinite(blo)) { blo = ex.decisionPx - 10; bhi = ex.decisionPx + 10; }
  const bpad = Math.max(3, (bhi - blo) * 0.12); blo -= bpad; bhi += bpad;
  const bx = (t: number) => B.px0 + ((t - b0) / (b1 - b0)) * (B.px1 - B.px0), by = (p: number) => B.py1 - ((p - blo) / (bhi - blo)) * (B.py1 - B.py0);
  const sp = niceTicks(bhi - blo, 5);
  for (let p = Math.ceil(blo / sp) * sp; p <= bhi; p += sp) { line([[B.px0, by(p)], [B.px1, by(p)]], GRID); T(B.px0 - 5, by(p) - 6, px(p), TXT2, 8.5, false, "right"); }
  const tsB = timeTick(b1 - b0, 5);
  for (let t = Math.ceil(b0 / tsB) * tsB; t <= b1; t += tsB) { const x = bx(t); line([[x, B.py1], [x, B.py1 + 4]], TXT2); T(x, B.py1 + 6, etClock(t), TXT2, 8.5, false, "center"); }
  clip(B, () => {
    if (su && known(su.retestMs)) { c.globalAlpha = 0.2; rect(B.px0, by(su.zone.hi + 0.5), B.px1, by(su.zone.lo - 0.5), VIOLET); c.globalAlpha = 1; }
    if (m.layers.vwap) line(vwapLine(tr, b0, b1, ms).map(([t, p]) => [bx(t), by(p)] as [number, number]), ORANGE, 1.3);
    for (const i of bIdx) { const x = bx(st + bk.t[i]); line([[x, by(bk.h[i])], [x, by(bk.l[i])]], "#6b6b6b", 2); }
    line(idx.map((i) => [bx(st + tk.t[i]), by(tk.p[i])] as [number, number]), "#4a4a4a", 1);
    for (const i of idx) {
      const r = Math.min(4, 1.4 + Math.sqrt(tk.v[i]) * 0.35);
      c.fillStyle = tk.s[i] > 0 ? UP : tk.s[i] < 0 ? DN : TXT2; c.beginPath(); c.arc(bx(st + tk.t[i]), by(tk.p[i]), r, 0, 6.283); c.fill();
    }
    if (m.layers.bubbles) for (const [t, p, vol, s] of tr.bubbles ?? []) {
      if (t < b0 || t > ms) continue; const r = Math.min(22, 4 + Math.sqrt(vol) * 0.9), x = bx(t), y = by(p);
      c.strokeStyle = s > 0 ? UP : DN; c.lineWidth = 2; c.globalAlpha = 0.9; c.beginPath(); c.arc(x, y, r, 0, 6.283); c.stroke();
      c.globalAlpha = 0.18; c.fillStyle = s > 0 ? UP : DN; c.fill(); c.globalAlpha = 1; TB(x + r + 2, y - 6, `${vol}`, s > 0 ? UP : DN, 8.5);
    }
    if (known(ex.decisionTs) && ex.decisionTs >= b0) { const x = bx(ex.decisionTs); line([[x, B.py0], [x, B.py1]], side > 0 ? UP : DN, 1.4); TB(x - 3, B.py0 + 2, `Flip ${etClock(ex.decisionTs, true)}`, side > 0 ? UP : DN, 9, true, "right"); }
    if (known(ex.fillTs) && ex.fillTs >= b0) { const y = by(ex.fillPx); line([[B.px0, y], [B.px1, y]], BLUE, 1.2); TB(B.px0 + 4, y + (side > 0 ? -16 : 3), `Fill ${px(ex.fillPx)} = Trade ${px(ex.fillTradePx)} + 1 Tick (+${Math.round(ex.latencyMs)} ms)`, BLUE, 9); }
    if (known(ex.fillTs) && !known(ex.exitTs)) { const y = by(ex.stop0); if (y > B.py0 && y < B.py1) { line([[B.px0, y], [B.px1, y]], DN, 1.2, [4, 3]); TB(B.px0 + 4, y + 3, `Stop ${px(ex.stop0)}`, DN, 9); } }
    if (known(ex.exitTs) && ex.exitTs >= b0) { const x = bx(ex.exitTs), y = by(ex.exitPx); line([[x - 6, y - 6], [x + 6, y + 6]], TXT, 2); line([[x - 6, y + 6], [x + 6, y - 6]], TXT, 2); TB(x - 8, y + 8, `Ausstieg ${px(ex.exitPx)}`, TXT, 9, true, "right"); }
    line([[bx(ms), B.py0], [bx(ms), B.py1]], "#d0d0d0", 1);
  });
  if (bIdx.length) T(B.px1, B.y1 - 16, "graue Balken = Zeit-Buckets (Ticks dort nicht einzeln exportiert)", TXT2, 8.5, false, "right");

  // ---------------------------------------------------------------- Panel C: 4RxV mit Delta/Min/Max live
  const C = EV_C; rect(C.x0, C.y0, C.x1, C.y1, PANEL);
  T(C.x0 + 8, C.y0 + 4, "4RxV-Kerzen (R 16 Ticks) · Delta / Min / Max live", TXT, 12, true);
  const bars = m.bars.bars.filter((q) => !q.future), cur = m.bars.cur, nS = 13, first = Math.max(0, cur - nS + 3);
  const shown = bars.filter((q) => q.k >= first && q.k <= cur);
  const cpr: number[] = []; shown.forEach((q) => cpr.push(q.h, q.l));
  if (su && zoneNear) cpr.push(su.zone.lo, su.zone.hi);
  if (known(ex.fillTs) && !known(ex.exitTs)) cpr.push(ex.stop0);
  let clo = Math.min(...cpr), chi = Math.max(...cpr);
  if (!isFinite(clo)) { clo = ex.decisionPx - 20; chi = ex.decisionPx + 20; }
  const cpad = Math.max(4, (chi - clo) * 0.08); clo -= cpad; chi += cpad;
  const slotW = (C.px1 - C.px0) / nS, cx = (k: number) => C.px0 + (k - first + 0.5) * slotW, cy = (p: number) => C.py1 - ((p - clo) / (chi - clo)) * (C.py1 - C.py0);
  const cs = niceTicks(chi - clo, 5);
  for (let p = Math.ceil(clo / cs) * cs; p <= chi; p += cs) { line([[C.px0, cy(p)], [C.px1, cy(p)]], GRID); T(C.px0 - 5, cy(p) - 6, px(p), TXT2, 8.5, false, "right"); }
  clip(C, () => {
    if (su && known(su.retestMs)) { c.globalAlpha = 0.2; rect(C.px0, cy(su.zone.hi + 0.5), C.px1, cy(su.zone.lo - 0.5), VIOLET); c.globalAlpha = 1; }
    if (known(ex.fillTs) && !known(ex.exitTs)) line([[C.px0, cy(ex.stop0)], [C.px1, cy(ex.stop0)]], DN, 1.2, [4, 3]);
    for (const q of shown) {
      const x = cx(q.k), w = slotW * 0.32, col = q.c >= q.o ? UP : DN, live = q.k === cur && !q.closed;
      line([[x, cy(q.h)], [x, cy(q.l)]], col, 1.2); rect(x - w, cy(q.o), x + w, cy(q.c) + (q.o === q.c ? 1.5 : 0), col);
      if (live) { c.strokeStyle = TXT; c.lineWidth = 1; c.setLineDash([2, 2]); c.strokeRect(x - w - 3, cy(q.h) - 3, 2 * w + 6, cy(q.l) - cy(q.h) + 6); c.setLineDash([]); }
      if (su) {
        const ra = q.b === su.j && q.b === su.a && known(su.absorptionMs);
        const tag = ra ? "R+A" : q.b === su.j ? "R" : q.b === su.a && known(su.absorptionMs) ? "A" : q.b === su.g && known(ex.decisionTs) ? "F" : "";
        if (tag) TB(x, C.py0 + 2, tag, tag === "R" ? VIOLET : tag === "F" ? (side > 0 ? UP : DN) : GOLD, 10, true, "center");
        if (q.b === su.a && (q.closed || q.k < cur)) {
          const rbq = tr.rangeBars?.[q.k];
          for (const [cp, cv, cs_] of rbq?.haCells ?? []) {
            if (cs_ !== side) continue; const y = cy(cp);
            rect(x + w + 2, y - 3, x + w + 8, y + 3, GOLD); TB(x + w + 10, y - 6, `${cv}`, GOLD, 8.5);
          }
        }
      }
    }
    if (su && known(ex.decisionTs)) {
      const gq = shown.find((q) => q.b === su.g);
      if (gq) { c.fillStyle = side > 0 ? UP : DN; c.beginPath(); c.arc(cx(gq.k), cy(ex.decisionPx), 4.5, 0, 6.283); c.fill(); }
    }
  });
  // Tabelle Δ / Min / Max je Kerze
  const rows: [string, (q: (typeof shown)[number]) => number | null][] = [["Δ", (q) => q.delta], ["Min", (q) => q.dMin], ["Max", (q) => q.dMax]];
  rows.forEach(([lab, f], r) => {
    const y = C.py1 + 8 + r * 15; T(C.px0 - 6, y, lab, TXT2, 9.5, true, "right");
    for (const q of shown) {
      const val = f(q), live = q.k === cur && !q.closed;
      T(cx(q.k), y, val == null ? "–" : signedDe(val), val == null ? TXT2 : val > 0 ? UP : val < 0 ? DN : TXT2, live ? 10 : 9, live, "center", true);
    }
  });
  // Delta-Uhr der laufenden Kerze
  const fl = m.flip, curBar = shown.find((q) => q.k === cur);
  const gy = C.py1 + 62, gx0 = C.px0 + 4, gx1 = C.px1 - 4;
  if (curBar && curBar.dMin != null && curBar.dMax != null) {
    const M = Math.max(Math.abs(curBar.dMin), Math.abs(curBar.dMax), fl?.qf ?? 0, 10) * 1.15;
    const gx = (d: number) => gx0 + ((d + M) / (2 * M)) * (gx1 - gx0);
    rect(gx0, gy + 8, gx1, gy + 12, "#2a2a2a");
    rect(gx(curBar.dMin), gy + 6, gx(curBar.dMax), gy + 14, "#555");
    line([[gx(0), gy + 2], [gx(0), gy + 20]], TXT2, 1);
    if (fl && fl.state !== "vor" && fl.state !== "danach") {
      const qx = gx(side > 0 ? -fl.qf : fl.qf), lx = gx(side > 0 ? fl.level : -fl.level);
      line([[qx, gy], [qx, gy + 22]], GOLD, 1.5, [3, 2]); T(qx, gy + 23, side > 0 ? `−Q ${Math.round(fl.qf)}` : `+Q ${Math.round(fl.qf)}`, GOLD, 8.5, false, "center");
      line([[lx, gy], [lx, gy + 22]], side > 0 ? UP : DN, 1.2, [2, 2]);
    }
    c.fillStyle = curBar.delta >= 0 ? UP : DN; c.beginPath(); c.arc(gx(curBar.delta), gy + 10, 5, 0, 6.283); c.fill();
    T(gx0, gy - 12, `Delta-Uhr Kerze #${curBar.b}: Min ${signedDe(curBar.dMin)} · Max ${signedDe(curBar.dMax)} · jetzt ${signedDe(curBar.delta)}`, TXT, 9.5, true);
  } else if (curBar) T(gx0, gy - 12, `Kerze #${curBar.b}: Verlauf aus Zeit-Buckets – Min/Max nicht einzeln bekannt`, TXT2, 9.5);

  // ---------------------------------------------------------------- rechte Spalte: Protokoll
  const R0 = 910; rect(900, 80, 1266, 806, PANEL);
  let y = 88;
  const head = (s: string) => { y += 4; T(R0, y, s, TXT, 12, true); y += 19; };
  const row = (s: string, col = TXT, bold = false) => { T(R0, y, s, col, 10, bold, "left", true); y += 15; };
  const ok = (b: boolean) => (b ? "✓" : "·");
  const vw = m.vwap, last = lastPrice(tr, ms), poc = m.profile ? valueArea(m.profile.profile.lo, m.profile.profile.vol)?.poc ?? null : null;
  head(`Stand ${etClock(ms, true)} ET (nur bis hier)`);
  row(`Preis ${last == null ? "–" : px(last)} · VWAP ${vw == null ? "–" : px(Math.round(vw))}`);
  row(`RTH-POC ${poc == null ? "–" : px(poc)}${poc != null && last != null ? ` (${Math.abs(last - poc)} Ticks)` : ""}`);
  if (curBar) row(`4RxV #${curBar.b}: Δ ${signedDe(curBar.delta)}  Min ${curBar.dMin == null ? "–" : signedDe(curBar.dMin)}  Max ${curBar.dMax == null ? "–" : signedDe(curBar.dMax)}`, curBar.delta >= 0 ? UP : DN, true);
  head("Abfolge (live geprüft)");
  if (su) {
    const rOk = known(su.retestMs), aOk = known(su.absorptionMs);
    row(`${ok(rOk)} ① Retest ${KIND_NAME[su.zone.kind] ?? su.zone.kind} ${px(su.zone.lo)}–${px(su.zone.hi)}`, rOk ? VIOLET : TXT2);
    if (rOk) row(`     von ${side > 0 ? "oben" : "unten"} um ${etClock(su.retestMs)}`, TXT2);
    row(`${ok(aOk)} ② Heavy Absorption ${aOk ? `${su.cell[1]} @ ${px(su.cell[0])}` : "…"}`, aOk ? GOLD : TXT2);
    if (aOk) row(`     Zelle ≥ ${Math.round(su.thr)} (Mittel + 3σ, mind. 100)`, TXT2);
    const f = fl, live = f && (f.state === "laeuft" || f.state === "ausgeloest"), done = known(ex.decisionTs);
    row(`${ok(done)} ③ Live-Delta-Flip ${done ? etClock(ex.decisionTs, true) : f?.state === "laeuft" ? `(Kerze #${f.b} läuft)` : "…"}`, done ? (side > 0 ? UP : DN) : TXT2);
    if (live && f) {
      row(`     ${ok(f.okMin)} ${side > 0 ? "Min" : "Max"}-Δ ${signedDe(side > 0 ? f.xmin : f.xmax)} ${side > 0 ? "≤" : "≥"} ${side > 0 ? "−" : "+"}${Math.round(f.qf)}`, f.okMin ? TXT : TXT2);
      row(`     ${ok(f.okDelta)} Δ ${signedDe(f.x)} ${side > 0 ? "≥ +" : "≤ −"}${f.level}`, f.okDelta ? TXT : TXT2);
      row(`     ${ok(f.okGreen)} Kerze ${side > 0 ? "grün" : "rot"} (Raster ${side > 0 ? ">" : "<"} Open)`, f.okGreen ? TXT : TXT2);
    } else if (done && su.flip) {
      row(`     ${side > 0 ? "Min" : "Max"}-Δ ${signedDe(su.flip.xmin)} → Δ ${signedDe(su.flip.xk)} (Q ${Math.round(su.flip.qf)})`, TXT2);
    }
    if (done) row(`→ ${side > 0 ? "LONG" : "SHORT"} Markt +100 ms`, side > 0 ? UP : DN, true);
  }
  head("Kontext (alle Quellen gleichzeitig)");
  const kinds = su?.zone.kinds ?? tr.ctx?.kinds ?? [];
  row(`Quellen am Setup: ${kinds.map((k) => KIND_NAME[k] ?? k).join(", ") || "–"}`);
  row(`Konfluenz ${kinds.length} · ${kinds.length >= 2 ? "≥ 2 ✓" : "einzeln"}`, kinds.length >= 2 ? TXT : TXT2);
  if (su?.share) row(`Trendtag ${Math.round((side > 0 ? su.share.above : su.share.below) * 100)} % ${side > 0 ? "über" : "unter"} VWAP (${su.share.minutes} min)`, TXT2);
  if (su?.poc != null) row(`VPOC-Abstand ${Math.abs(ex.decisionPx - su.poc)} Ticks (> 8 nötig) ✓`, TXT2);
  head("Ausführung (Engine = eigene Nachrechnung)");
  if (known(ex.fillTs)) {
    row(`Fill ${etClock(ex.fillTs, true)}: ${px(ex.fillTradePx)} → ${px(ex.fillPx)}`, BLUE);
    row(`Stop ${px(ex.stop0)} (${Math.abs(ex.fillPx - ex.stop0)} Ticks) · ${ex.target != null ? `Ziel ${px(ex.target)}` : "Zeitausstieg 60 min"}`, DN);
  } else row("noch keine Position", TXT2);
  if (known(ex.fillTs) && !known(ex.exitTs) && last != null) {
    const pl = side * (last - ex.fillPx); row(`offen ${signedDe(pl)} Ticks (${money(pl * tr.tickValue)} brutto)`, pl >= 0 ? UP : DN, true);
  }
  if (known(ex.exitTs)) {
    row(`Ausstieg ${etClock(ex.exitTs, true)} ${REASON[ex.reason] ?? ex.reason}: ${px(ex.exitPx)}`);
    row(`Brutto ${signedDe(ex.gross)} Ticks · Gebühren 2 × ${tr.feePerSide.toFixed(2).replace(".", ",")}`, TXT2);
    T(R0, y + 2, `Netto ${money(ex.netS1G)} (S1G) · ${money(ex.netS1)} (S1)`, ex.netS1G >= 0 ? UP : DN, 14, true); y += 26;
    const chk = tr.check, all = Object.entries(chk).filter(([k]) => k !== "ok");
    row(`Nachrechnung: ${chk.ok ? "identisch ✓" : "ABWEICHUNG"} (${all.filter(([, b]) => b).length}/${all.length})`, chk.ok ? UP : DN, true);
  }
  // Nächste Kontext-Level zum aktuellen Preis (alle bis jetzt bekannten Quellen)
  if (last != null && y < 600) {
    head("Nächste Level (Abstand in Ticks)");
    const near: { s: string; d: number; col: string }[] = [];
    for (const L of tr.levels) if (L.fromMs == null || L.fromMs <= ms) near.push({ s: L.label, d: L.px - last, col: KIND_COLOR[L.kind ?? "PD"] ?? GOLD });
    for (const z of freshZones(tr, ms)) {
      if (z.kind === "SETUP") continue;
      const d = last > z.hi ? z.hi - last : last < z.lo ? z.lo - last : 0;
      near.push({ s: `${z.label} ${px(z.lo)}–${px(z.hi)}`, d, col: KIND_COLOR[z.kind ?? "H15"] ?? GOLD });
    }
    if (vw != null) near.push({ s: "VWAP", d: Math.round(vw - last), col: ORANGE });
    if (poc != null) near.push({ s: "RTH-POC", d: poc - last, col: ORANGE });
    const seen = new Set<string>(), perKind = new Map<string, number>();
    const kindOf = (s: string) => s.replace(/ [\d.,–]+$/, "");
    near.sort((a, b) => Math.abs(a.d) - Math.abs(b.d))
      .filter((n) => { const k = kindOf(n.s), c = perKind.get(k) ?? 0; if (seen.has(n.s) || c >= 2) return false; seen.add(n.s); perKind.set(k, c + 1); return true; })
      .slice(0, Math.max(2, Math.floor((690 - y) / 15)))
      .forEach((n) => row(`${signedDe(n.d).padStart(6)}  ${n.s}`, n.col));
  }
  // Gesamtbild
  let yb = Math.max(y + 8, 706);
  line([[R0, yb], [1256, yb]], GRID); yb += 6;
  m.summary.slice(0, 6).forEach((s, i) => { T(R0, yb, s, i === 0 ? TXT : TXT2, i === 0 ? 10 : 9.5, i === 0); yb += 15; });
  // Legende
  T(20, 772, "Kerzen grün/rot · orange = VWAP · violett = Setup-Zone · gold = Absorption · blau = Fill · rot gestrichelt = Stop · X = Ausstieg",
    TXT2, 9.5);
  T(20, 789, m.kiosk ? "Forschung, nur lesen · Ausschnitt bewusst gemischt (Gewinner/Verlierer), nicht repräsentativ" :
    "Maus: Rad = Zoom · Ziehen = verschieben · Doppelklick = zurücksetzen · Rad im Tick-Panel = Tick-Fenster · Leertaste = Play/Pause · ←/→ = Tick", TXT2, 9.5);
}

/** Zonen zum Stand ms: Setup-Zone immer; HVN 15/30/60 nur die jüngsten (4/3/2) je Periode, damit der Chart lesbar bleibt;
 *  HVN 4 h/1 Tag/LVN/Sonstige solange gültig. Nur bereits bekannte Zonen (fromMs ≤ ms), verbrauchte (toMs < ms) nicht. */
export type EvZone = { label: string; lo: number; hi: number; fromMs?: number; toMs?: number; kind?: string };
export function freshZones(tr: Pick<EvTrade, "zones">, ms: number): EvZone[] {
  const KEEP: Record<string, number> = { H15: 4, H30: 3, H60: 2 };
  const live = ((tr.zones ?? []) as EvZone[]).filter((z) => (z.fromMs ?? 0) <= ms && (z.toMs == null || z.toMs >= ms));
  const out: EvZone[] = [];
  for (const z of live) {
    const keep = z.kind ? KEEP[z.kind] : undefined;
    if (keep == null) { out.push(z); continue; }
    const newer = live.filter((q) => q.kind === z.kind && (q.fromMs ?? 0) > (z.fromMs ?? 0)).length;
    if (newer < keep) out.push(z);
  }
  return out;
}

const REASON: Record<string, string> = { stop: "Stop", target: "Ziel", time_exit: "Zeit 60 min", flat_time: "flat 15:59", protect_invalid_stop: "Schutz" };
const money = (x: number) => `${x >= 0 ? "+" : "−"}${Math.abs(x).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })} USD`;

export function lastPrice(tr: EvTrade, ms: number): number | null {
  const tk = tr.tape.ticks, rel = ms - tr.tape.startMs; let p: number | null = null;
  for (let i = 0; i < tk.t.length; i++) { if (tk.t[i] > rel) break; p = tk.p[i]; }
  const bk = tr.tape.buckets; let pb: number | null = null, tb = -Infinity, tt = -Infinity;
  for (let i = 0; i < bk.t.length; i++) { if (bk.t[i] > rel) break; pb = bk.c[i]; tb = bk.t[i]; }
  for (let i = 0; i < tk.t.length; i++) { if (tk.t[i] > rel) break; tt = tk.t[i]; }
  return tb > tt ? pb : p;
}

export function niceTicks(span: number, n: number): number {
  const raw = Math.max(1, span / n), p = Math.pow(10, Math.floor(Math.log10(raw))), f = raw / p;
  return Math.max(1, (f < 1.5 ? 1 : f < 3.5 ? 2 : f < 7.5 ? 5 : 10) * p);
}

export function timeTick(span: number, n = 8): number {
  const st = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200].map((s) => s * 1000);
  return st.find((s) => s >= span / n) ?? 7200_000;
}
