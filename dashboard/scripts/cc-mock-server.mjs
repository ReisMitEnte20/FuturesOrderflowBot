#!/usr/bin/env node
// Kommandozentrale – Mock-Backend NUR für die Frontend-Entwicklung (keine Abhängigkeiten).
//
// Liefert Fixture-JSON für /api/cc/* und spielt per SSE (/api/cc/stream) eine ECHTE Tickdatei zeitgerafft ab
// (Tick für Tick aus der Datei, nichts erfunden). Strategiezustände, Bedingungen, Positionen und Trades sind
// FIXTURES und als „Mock“ gekennzeichnet – sie stammen nicht aus den echten Strategien.
//
// Umgebungsvariablen (keine festen Pfade im Code):
//   CC_MOCK_TICKS   Pfad zu einer Tagesdatei (.jsonl.gz oder .jsonl, Zeilenformat TickLine: {"t":…,"p":…,"q":…,"a":"B|S|U"})
//   CC_MOCK_PORT    Port (Standard 5135)
//   CC_MOCK_SPEED   Zeitraffer der Marktzeit (Standard 1)
//   CC_MOCK_START   Start der Wiedergabe als UTC-Uhrzeit HH:MM (Standard 14:25)
//   CC_MOCK_STALE   1 = Telemetrie mit alten Zeitstempeln (Veraltet-Test)
//   CC_MOCK_NOTICKS 1 = Wiedergabe angehalten (keine neuen Ticks)
//   CC_MOCK_GAP_EVERY  n > 0 = jede n-te Tick-Nachricht überspringt eine Sequenznummer (Resync-Test)
// Laufzeit-Schalter: GET /__mock/set?speed=20&stale=1&noticks=0&gap=0
//
// Start:  node scripts/cc-mock-server.mjs     (Umgebungsvariablen vorher setzen)

import http from "node:http";
import fs from "node:fs";
import zlib from "node:zlib";
import readline from "node:readline";
import path from "node:path";

const PORT = Number(process.env.CC_MOCK_PORT || 5135);
const FILE = process.env.CC_MOCK_TICKS || "";
const cfg = {
  speed: Number(process.env.CC_MOCK_SPEED || 1),
  stale: process.env.CC_MOCK_STALE === "1",
  noticks: process.env.CC_MOCK_NOTICKS === "1",
  gapEvery: Number(process.env.CC_MOCK_GAP_EVERY || 0),
};
const START_HHMM = process.env.CC_MOCK_START || "14:25";
const TICK = 0.25, POINT_VALUE = 2; // MNQ – nur Mock, im echten Backend aus config/
const SOURCE_TAG = "Mock-Wiedergabe";

// ------------------------------------------------------------------ Tickdatei streamend laden (Typed Arrays, kein ReadAllText)
const CHUNK = 1 << 16;
const tape = { n: 0, t: [], p: [], q: [], a: [] };
function push(ms, p, q, a) {
  const j = tape.n % CHUNK;
  if (j === 0) { tape.t.push(new Float64Array(CHUNK)); tape.p.push(new Float64Array(CHUNK)); tape.q.push(new Int32Array(CHUNK)); tape.a.push(new Int8Array(CHUNK)); }
  const k = tape.t.length - 1;
  tape.t[k][j] = ms; tape.p[k][j] = p; tape.q[k][j] = q; tape.a[k][j] = a;
  tape.n++;
}
const T = (i) => tape.t[(i / CHUNK) | 0][i % CHUNK];
const P = (i) => tape.p[(i / CHUNK) | 0][i % CHUNK];
const Q = (i) => tape.q[(i / CHUNK) | 0][i % CHUNK];
const A = (i) => tape.a[(i / CHUNK) | 0][i % CHUNK];
const sideChar = (s) => (s > 0 ? "B" : s < 0 ? "S" : "U");
const tickAt = (i) => [T(i), P(i), Q(i), sideChar(A(i))];

let contract = null, day = null, loadError = null;
async function load() {
  if (!FILE) { loadError = "CC_MOCK_TICKS nicht gesetzt – keine Tickdatei, keine Marktdaten"; return; }
  if (!fs.existsSync(FILE)) { loadError = `Tickdatei nicht gefunden: ${FILE}`; return; }
  const base = path.basename(FILE);
  day = (base.match(/\d{4}-\d{2}-\d{2}/) || [null])[0];
  contract = (FILE.match(/MNQ[HMUZ]\d/i) || [null])[0];
  let input = fs.createReadStream(FILE);
  if (FILE.endsWith(".gz")) input = input.pipe(zlib.createGunzip());
  const rl = readline.createInterface({ input, crlfDelay: Infinity });
  let broken = 0, last = -Infinity;
  for await (const line of rl) {
    if (!line || line[0] !== "{") continue;
    let o;
    try { o = JSON.parse(line); } catch { broken++; continue; }
    const iso = String(o.t);
    const ms = Date.parse(iso.length > 24 ? iso.slice(0, 23) + "Z" : iso);
    if (!Number.isFinite(ms) || !(o.p > 0) || !(o.q > 0)) { broken++; continue; }
    if (ms < last) { broken++; continue; } // nur aufsteigend abspielen
    last = ms;
    push(ms, Number(o.p), Number(o.q), o.a === "B" ? 1 : o.a === "S" ? -1 : 0);
  }
  console.log(`[cc-mock] ${tape.n.toLocaleString("de-DE")} Ticks geladen aus ${base} (verworfen: ${broken})`);
}

// ------------------------------------------------------------------ Wiedergabe-Zustand
const st = {
  ptr: 0, seq: 0, msgs: 0,
  closed: [], forming: null,
  gaps: [],
  startMarketMs: 0, wallStart: 0, marketNow: 0,
  ended: false,
  profileOn: new Map(), // Overnight-Volumenprofil (vor 14:30 UTC)
  nyOpen: null, orHigh: null, orLow: null,
  vwapPV: 0, vwapV: 0,
  ticksWindow: [],
};
const clients = new Set();

function bucket(ms) { const s = Math.floor(ms / 1000); return s - (s % 60); }
function applyTick(b, i) {
  const p = P(i), q = Q(i), a = A(i);
  if (p > b.h) b.h = p; if (p < b.l) b.l = p; b.c = p; b.v += q;
  if (a !== 0) b.d = (b.d ?? 0) + a * q;
}
function nyStartMs(ms) { const d = new Date(ms); return Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate(), 14, 30); }

/** Verarbeitet Tick i serverseitig; gibt geschlossene Kerze zurück (oder null). */
function step(i) {
  const ms = T(i);
  if (i > 0 && ms - T(i - 1) > 60_000) st.gaps.push({ fromUtc: new Date(T(i - 1)).toISOString(), toUtc: new Date(ms).toISOString(), seconds: Math.round((ms - T(i - 1)) / 1000) });
  let closed = null;
  const s = bucket(ms);
  if (!st.forming || s > st.forming.t) {
    if (st.forming) { st.closed.push(st.forming); closed = st.forming; }
    st.forming = { t: s, o: P(i), h: P(i), l: P(i), c: P(i), v: 0, d: null };
  }
  applyTick(st.forming, i);
  const ny = nyStartMs(ms);
  if (ms < ny) st.profileOn.set(P(i), (st.profileOn.get(P(i)) || 0) + Q(i));
  else {
    if (st.nyOpen == null) st.nyOpen = P(i);
    if (ms < ny + 15 * 60_000) { st.orHigh = Math.max(st.orHigh ?? -Infinity, P(i)); st.orLow = Math.min(st.orLow ?? Infinity, P(i)); }
    st.vwapPV += P(i) * Q(i); st.vwapV += Q(i);
  }
  return closed;
}

function initReplay() {
  if (!tape.n) return;
  const d0 = new Date(T(tape.n - 1));
  const [hh, mm] = START_HHMM.split(":").map(Number);
  const target = Date.UTC(d0.getUTCFullYear(), d0.getUTCMonth(), d0.getUTCDate(), hh, mm);
  while (st.ptr < tape.n && T(st.ptr) < target) { step(st.ptr); st.ptr++; }
  st.startMarketMs = st.ptr < tape.n ? T(st.ptr) : T(tape.n - 1);
  st.wallStart = Date.now();
  st.marketNow = st.startMarketMs;
  console.log(`[cc-mock] Wiedergabe ab ${new Date(st.startMarketMs).toISOString()} · ${cfg.speed}× · Index ${st.ptr}`);
}

function sse(res, event, data) { res.write(`event: ${event}\ndata: ${JSON.stringify(data)}\n\n`); }
function broadcast(event, data) { for (const c of clients) sse(c, event, data); }

let lastLoop = Date.now();
function loop() {
  const now = Date.now();
  const dt = now - lastLoop; lastLoop = now;
  while (st.ticksWindow.length && st.ticksWindow[0].wall < now - 5000) st.ticksWindow.shift();
  if (!tape.n || st.ended) return;
  if (cfg.noticks) return;
  st.marketNow += dt * cfg.speed;
  const batch = [];
  const closedBars = [];
  while (st.ptr < tape.n && T(st.ptr) <= st.marketNow) {
    const c = step(st.ptr);
    if (c) closedBars.push(c);
    batch.push(tickAt(st.ptr));
    st.ptr++;
  }
  if (st.ptr >= tape.n) { st.ended = true; console.log("[cc-mock] Dateiende erreicht"); }
  if (batch.length) {
    st.msgs++;
    st.seq += cfg.gapEvery > 0 && st.msgs % cfg.gapEvery === 0 ? 2 : 1; // simulierte Sequenzlücke
    // Reihenfolge: Ticks, dann die dadurch geschlossenen Kerzen (Server maßgeblich)
    broadcast("ticks", { seq: st.seq, ticks: batch });
    for (const b of closedBars) broadcast("bar", b);
    st.ticksWindow.push({ wall: now, n: batch.length });
  }
  while (st.ticksWindow.length && st.ticksWindow[0].wall < now - 5000) st.ticksWindow.shift();
}
setInterval(loop, 100);
setInterval(() => { for (const c of clients) c.write(`: ping ${Date.now()}\n\n`); }, 5000);

function snapshot(maxTicks = 20000) {
  if (!tape.n) return { contract, day, seq: st.seq, bars: [], forming: null, ticks: [], source: SOURCE_TAG, gaps: [], error: loadError ?? "keine Ticks" };
  const from = Math.max(0, st.ptr - maxTicks);
  const ticks = [];
  for (let i = from; i < st.ptr; i++) ticks.push(tickAt(i));
  return {
    contract, day, seq: st.seq,
    bars: st.closed, forming: st.forming, ticks,
    source: `${SOURCE_TAG} · ${path.basename(FILE)} · ${cfg.speed}× · ${st.ended ? "Dateiende" : cfg.noticks ? "angehalten" : "läuft"}`,
    gaps: st.gaps, error: null,
  };
}

// ------------------------------------------------------------------ Abgeleitete Marktwerte (echt aus der Datei berechnet)
const lastPrice = () => (st.ptr > 0 ? P(st.ptr - 1) : null);
const lastTickMs = () => (st.ptr > 0 ? T(st.ptr - 1) : null);
function onPoc() { let best = null, v = -1; for (const [p, q] of st.profileOn) if (q > v) { v = q; best = p; } return best; }
const vwap = () => (st.vwapV ? Math.round((st.vwapPV / st.vwapV) / TICK) * TICK : null);
const iso = (ms) => (ms == null ? null : new Date(ms).toISOString());
const r2 = (x) => Math.round(x * 100) / 100;

// ------------------------------------------------------------------ Fixtures (Mock!)
const MOCK = "mock-fixture";
const telemetryAge = () => (cfg.stale ? 125 : 0.6 + (Date.now() % 900) / 1000);
const wallIso = (offsetSec = 0) => new Date(Date.now() - (cfg.stale ? 125_000 : 0) - offsetSec * 1000).toISOString();

const BASE = [
  { id: "br0", name: "B/R0 – NY-POC + Opening Pullback", version: "1.3.5", mode: "atas-sim", origin: "Claude (Referenz)" },
  { id: "pulse-r5-guard-125", name: "PULSE R5 Guard 125", version: "1.1.0", mode: "atas-sim", origin: "Codex" },
  { id: "p1-short-shadow", name: "P1 – Short Only Shadow", version: "0.4.0", mode: "shadow", origin: "Claude" },
  { id: "pulse24", name: "PULSE 24 (Research)", version: "0.9-research", mode: "research", origin: "Claude" },
];

function marketPhase(ms) {
  if (ms == null) return { name: "Unbekannt", phase: "Pause" };
  const ny = nyStartMs(ms);
  if (ms < ny - 6.5 * 3600_000) return { name: "Asien", phase: "läuft" };
  if (ms < ny) return { name: "London", phase: "läuft" };
  if (ms < ny + 6.5 * 3600_000 - 10 * 60_000) return { name: "New York", phase: "läuft" };
  if (ms < ny + 6.5 * 3600_000) return { name: "New York", phase: "Close-out" };
  return { name: "Spät", phase: "läuft" };
}

/** Mock-Position von PULSE R5: Einstieg zur festen Marktzeit 14:52 UTC (Short 3), Stop +40 T, Ziel −80 T – Ausgang aus echten Kursen. */
let posCache = { ptr: -1, val: null };
function pulsePosition() {
  if (posCache.ptr === st.ptr && posCache.val) return posCache.val;
  const val = pulsePositionCalc();
  posCache = { ptr: st.ptr, val };
  return val;
}
function pulsePositionCalc() {
  const ms = st.marketNow;
  const entryMs = nyStartMs(ms) + 22 * 60_000;
  if (ms < entryMs || st.ptr === 0) return { state: "waiting", entryMs };
  // Einstiegskurs = erster Tick ab entryMs
  let i = st.ptr - 1, idx = -1;
  // Binärsuche im bereits abgespielten Bereich
  let lo = 0, hi = st.ptr - 1;
  while (lo <= hi) { const m = (lo + hi) >> 1; if (T(m) >= entryMs) { idx = m; hi = m - 1; } else lo = m + 1; }
  if (idx < 0) return { state: "waiting", entryMs };
  const entry = P(idx), stop = entry + 40 * TICK, target = entry - 80 * TICK;
  for (i = idx; i < st.ptr; i++) {
    if (P(i) >= stop) return { state: "closed", entry, stop, target, exit: stop, entryMs: T(idx), exitMs: T(i), reason: "Stop" };
    if (P(i) <= target) return { state: "closed", entry, stop, target, exit: target, entryMs: T(idx), exitMs: T(i), reason: "Ziel" };
  }
  return { state: "open", entry, stop, target, entryMs: T(idx) };
}

function layersFor(b, extra) {
  const ageS = telemetryAge();
  const stale = ageS > 10;
  const u = (v) => (stale ? "unknown" : v);
  const L = (id, label, state, detail) => ({ id, label, state: u(state), detail: detail ?? null, source: `${MOCK} (${b.mode})`, ageSeconds: ageS });
  if (b.mode === "research") {
    return [L("atas.process", "ATAS-Prozess", "n/a", "Research – nicht in ATAS"), L("installed", "Installiert", "no"), L("loaded", "Geladen", "no"), L("started", "Gestartet", "no"),
      L("data.fresh", "Daten frisch", "n/a"), L("sim.confirmed", "Simulator bestätigt", "n/a"), L("armed", "Scharf", "no", "Research-Kandidat – nie scharf"),
      L("risk.allows", "Risiko erlaubt", "n/a"), L("session.allows", "Session erlaubt", "n/a"), L("signal", "Signal", "no"), L("order.sent", "Order gesendet", "no"), L("order.ack", "Order bestätigt", "no"), L("fill", "Fill", "no")];
  }
  const shadow = b.mode === "shadow";
  return [
    L("atas.process", "ATAS-Prozess", "yes", "ATAS.exe läuft (Mock)"),
    L("installed", "Installiert", "yes", `Adapter ${b.version}`),
    L("loaded", "Geladen", "yes"),
    L("started", "Gestartet", "yes"),
    L("data.fresh", "Daten frisch", cfg.noticks ? "no" : "yes", cfg.noticks ? "keine neuen Ticks" : null),
    L("sim.confirmed", "Simulator bestätigt", shadow ? "n/a" : "yes", shadow ? "Shadow sendet nie" : "Konto Sim (Mock)"),
    L("armed", "Scharf", shadow ? "no" : extra.armed ? "yes" : "no", shadow ? "Shadow – nie scharf" : extra.armed ? "in ATAS freigegeben (Mock)" : "in ATAS nicht freigegeben"),
    L("risk.allows", "Risiko erlaubt", "yes"),
    L("session.allows", "Session erlaubt", extra.session ? "yes" : "no"),
    L("signal", "Signal", extra.signal ? "yes" : "no"),
    L("order.sent", "Order gesendet", extra.order ? "yes" : "no"),
    L("order.ack", "Order bestätigt", extra.order ? "yes" : "no"),
    L("fill", "Fill", extra.fill ? "yes" : "no"),
  ];
}

function buildStrategies() {
  const price = lastPrice();
  const ms = st.marketNow;
  const ph = marketPhase(ms);
  const nySession = ph.name === "New York";
  const poc = onPoc(), vw = vwap();
  const ageS = telemetryAge();
  const stale = ageS > 10;
  const pos = pulsePosition();
  const t = iso(ms);
  const near = (lvl, n) => price != null && lvl != null && Math.abs(price - lvl) <= n * TICK;
  const dTicks = (lvl) => (price != null && lvl != null ? Math.round((price - lvl) / TICK) : null);

  // ---------- B/R0
  const orDone = ms >= nyStartMs(ms) + 15 * 60_000;
  const br0Cond = [
    { id: "session", name: "Session New York aktiv", state: nySession ? "PASSED" : "FAILED", actual: ph.name, expected: "New York", source: MOCK, required: true, timeUtc: t },
    { id: "data", name: "Marktdaten frisch", state: cfg.noticks ? "FAILED" : "PASSED", actual: cfg.noticks ? "keine Ticks" : "< 1 s", expected: "≤ 10 s", source: MOCK, required: true, timeUtc: t },
    { id: "poc", name: "Overnight-POC bestimmt", state: poc != null ? "PASSED" : "WAITING", actual: poc?.toFixed(2) ?? null, expected: "Volumenprofil vor 09:30 ET", source: `${MOCK} · aus Datei berechnet`, required: true, price: poc, timeUtc: t },
    { id: "or", name: "Eröffnungsspanne 09:30–09:45 ET abgeschlossen", state: orDone ? "PASSED" : nySession ? "WAITING" : "NOT_APPLICABLE", actual: st.orHigh != null ? `${st.orLow?.toFixed(2)} – ${st.orHigh?.toFixed(2)}` : null, expected: "15 min", source: MOCK, required: true, timeUtc: t },
    { id: "touch", name: "Pullback an POC (±4 Ticks)", state: !orDone ? "WAITING" : near(poc, 4) ? "PASSED" : "WAITING", actual: dTicks(poc) != null ? `${dTicks(poc)} T` : null, op: "≤", expected: "4 T", unit: "Ticks", source: MOCK, required: true, price: poc, timeUtc: t, next: "Kurs muss den POC berühren" },
    { id: "delta", name: "Delta-Bestätigung letzte 1m-Kerze", state: !orDone ? "UNKNOWN" : (st.closed.at(-1)?.d ?? 0) > 0 ? "PASSED" : "FAILED", actual: st.closed.at(-1)?.d != null ? String(st.closed.at(-1).d) : null, op: ">", expected: "0", source: MOCK, required: true, timeUtc: t },
    { id: "maxtrades", name: "Max. 2 Trades je Tag", state: "PASSED", actual: "0", expected: "≤ 2", source: MOCK, required: false, timeUtc: t },
  ];
  const br0Passed = br0Cond.filter((c) => c.required && c.state === "PASSED").length;
  const br0Total = br0Cond.filter((c) => c.required && c.state !== "NOT_APPLICABLE").length;
  const br0Status = stale ? "DATA_STALE" : !nySession ? "SESSION_CLOSED" : !orDone ? "WARMING_UP" : near(poc, 4) ? "WAITING_FOR_CONFIRMATION" : "WAITING_FOR_SETUP";

  // ---------- PULSE R5 Guard 125
  const pOpen = pos.state === "open";
  const pCond = [
    { id: "session", name: "Handelsfenster 09:35–11:30 ET", state: nySession ? "PASSED" : "FAILED", actual: ph.name, expected: "New York früh", source: MOCK, required: true, timeUtc: t },
    { id: "guard", name: "Guard 125: Tagesverlust < 125 $", state: "PASSED", actual: "0 $", op: "<", expected: "125 $", source: MOCK, required: true, timeUtc: t },
    { id: "rxv", name: "4RxV-Umkehr gegen VWAP", state: pOpen ? "PASSED" : pos.state === "closed" ? "EXPIRED" : "WAITING", actual: vw != null && price != null ? `${dTicks(vw)} T zum VWAP` : null, expected: "Umkehrkerze", source: MOCK, required: true, price: vw, timeUtc: t },
    { id: "pos", name: "Keine offene Position", state: pOpen ? "BLOCKED" : "PASSED", actual: pOpen ? "Short 3" : "flat", expected: "flat", source: MOCK, required: true, timeUtc: t },
  ];
  let pPosition = null;
  if (pOpen && price != null) {
    const risk = pos.stop - pos.entry;
    pPosition = { side: "Short", qty: 3, avg: pos.entry, stop: pos.stop, target: pos.target, last: price, unrealized: r2((pos.entry - price) * POINT_VALUE * 3), currentR: r2((pos.entry - price) / risk), stopOrder: "bestätigt", targetOrder: "gesendet", oco: "OCO aktiv (Mock)", source: "atas-sim" };
  }
  const pStatus = stale ? "DATA_STALE" : pOpen ? "MANAGING_POSITION" : pos.state === "closed" ? "COOLDOWN" : nySession ? "WAITING_FOR_SETUP" : "SESSION_CLOSED";
  const pClosedNet = pos.state === "closed" ? r2((pos.entry - pos.exit) * POINT_VALUE * 3 - 3 * 0.74 * 2) : 0;

  // ---------- P1 Short Shadow
  const p1Cond = [
    { id: "session", name: "Session London oder New York", state: ph.name === "London" || nySession ? "PASSED" : "FAILED", actual: ph.name, expected: "London/NY", source: MOCK, required: true, timeUtc: t },
    { id: "above", name: "Kurs über VWAP + 20 Ticks", state: vw != null && price != null ? (price - vw >= 20 * TICK ? "PASSED" : "WAITING") : "UNKNOWN", actual: vw != null && price != null ? `${dTicks(vw)} T` : null, op: "≥", expected: "20 T", source: MOCK, required: true, price: vw != null ? vw + 20 * TICK : null, timeUtc: t },
    { id: "absorb", name: "Absorption (Verkäufer > Käufer in Zone)", state: "UNKNOWN", actual: null, expected: "Aggressordaten je Preis", source: MOCK, reason: "Footprint im Mock nicht berechnet", required: true, timeUtc: t },
    { id: "short", name: "Nur Short", state: "NOT_APPLICABLE", source: MOCK, required: false, timeUtc: t },
  ];

  // ---------- PULSE 24 Research
  const p24Cond = [{ id: "research", name: "Research-Kandidat – nicht aktiv", state: "NOT_APPLICABLE", source: MOCK, required: false, reason: "Keine Live-Auswertung" }];

  const levels = [];
  const dayStart = iso(nyStartMs(ms) - 15.5 * 3600_000);
  if (poc != null) levels.push({ id: "br0-poc", label: "ON-POC", kind: "poc", category: "decision", price: poc, fromUtc: iso(nyStartMs(ms)), toUtc: null, strategyId: "br0" });
  if (poc != null) levels.push({ id: "br0-zone", label: "POC-Zone ±4T", kind: "zone", category: "decision", upper: poc + 4 * TICK, lower: poc - 4 * TICK, fromUtc: iso(nyStartMs(ms) + 15 * 60_000), toUtc: null, strategyId: "br0" });
  if (st.orHigh != null) {
    levels.push({ id: "br0-orh", label: "OR-Hoch", kind: "range", category: "analysis", price: st.orHigh, fromUtc: iso(nyStartMs(ms) + 15 * 60_000), toUtc: null, strategyId: "br0" });
    levels.push({ id: "br0-orl", label: "OR-Tief", kind: "range", category: "analysis", price: st.orLow, fromUtc: iso(nyStartMs(ms) + 15 * 60_000), toUtc: null, strategyId: "br0" });
  }
  if (vw != null) {
    levels.push({ id: "pr5-vwap", label: "VWAP", kind: "vwap", category: "decision", price: vw, fromUtc: iso(nyStartMs(ms)), toUtc: null, strategyId: "pulse-r5-guard-125" });
    levels.push({ id: "p1-trig", label: "VWAP+20T", kind: "trigger", category: "decision", price: vw + 20 * TICK, fromUtc: iso(nyStartMs(ms)), toUtc: null, strategyId: "p1-short-shadow" });
    levels.push({ id: "p1-vwap", label: "VWAP", kind: "vwap", category: "analysis", price: vw, fromUtc: iso(nyStartMs(ms)), toUtc: null, strategyId: "p1-short-shadow" });
  }
  if (pos.state !== "waiting") {
    const to = pos.state === "closed" ? iso(pos.exitMs) : null;
    levels.push({ id: "pr5-entry", label: "Entry", kind: "entry", category: pos.state === "open" ? "decision" : "history", price: pos.entry, fromUtc: iso(pos.entryMs), toUtc: to, strategyId: "pulse-r5-guard-125" });
    levels.push({ id: "pr5-stop", label: "Stop", kind: "stop", category: pos.state === "open" ? "decision" : "history", price: pos.stop, fromUtc: iso(pos.entryMs), toUtc: to, strategyId: "pulse-r5-guard-125" });
    levels.push({ id: "pr5-target", label: "Ziel", kind: "target", category: pos.state === "open" ? "decision" : "history", price: pos.target, fromUtc: iso(pos.entryMs), toUtc: to, strategyId: "pulse-r5-guard-125" });
  }
  void dayStart;

  const today = day ?? new Date().toISOString().slice(0, 10);
  const pTradesToday = pos.state === "closed" ? [{ id: "pr5-today-1", strategyId: "pulse-r5-guard-125", source: "atas-sim", day: today, session: "New York", side: "Short", qty: 3, signalUtc: iso(pos.entryMs - 400), entryUtc: iso(pos.entryMs), exitUtc: iso(pos.exitMs), signalPrice: pos.entry + TICK, expectedFill: pos.entry, entry: pos.entry, exit: pos.exit, stop: pos.stop, target: pos.target, fees: 4.44, gross: r2((pos.entry - pos.exit) * POINT_VALUE * 3), net: pClosedNet, r: r2((pos.entry - pos.exit) / (pos.stop - pos.entry)), exitReason: pos.reason, setup: "4RxV-Umkehr (Mock)", replayUrl: `/backtesting?view=replay&day=${today}`, dataKind: "ticks" }] : [];

  const common = (b) => ({ ...b, instrument: contract ?? "MNQ", stale, telemetryAgeSeconds: r2(ageS), detailUrl: `/strategies/${b.id}` });
  const out = [
    {
      ...common(BASE[0]), status: br0Status, statusText: nySession ? (orDone ? `Wartet auf Pullback an ON-POC (${dTicks(poc) ?? "?"} T entfernt)` : "Eröffnungsspanne läuft") : "außerhalb New York",
      orderCapable: !stale && false, layers: layersFor(BASE[0], { armed: false, session: nySession }), position: null, dayPnl: 0, dayPnlSource: "atas-sim (Mock)", tradesToday: 0,
      conditionsSummary: { passed: br0Passed, total: br0Total }, conditions: br0Cond,
      nextStep: !orDone ? "Eröffnungsspanne bis 09:45 ET abwarten" : near(poc, 4) ? "Delta-Bestätigung der nächsten 1m-Kerze" : `Kurs muss ${Math.abs(dTicks(poc) ?? 0)} Ticks bis ON-POC laufen`,
      whyNoEntry: br0Cond.filter((c) => c.required && c.state !== "PASSED" && c.state !== "NOT_APPLICABLE").map((c) => c.name).join(" · ") || null,
      risk: { source: "atas-sim (Mock)", dayTarget: 300, dayLossLimit: 250, riskPerTrade: 120, maxQty: 3, realized: 0, unrealized: 0, lossBudgetLeft: 250, tradesToday: 0, tradesLeft: 2, londonLeft: null, plannedRisk: 120, actualRiskAfterFill: null, stopTicks: 20, cooldownUntilUtc: null, nextAllowedUtc: null, locked: null, notes: ["Mock-Fixture – Werte nicht aus config/"] },
      trades: [], levels: levels.filter((l) => l.strategyId === "br0"),
    },
    {
      ...common(BASE[1]), status: pStatus, statusText: pOpen ? `Short 3 @ ${pos.entry.toFixed(2)} · ${pPosition?.currentR ?? "?"} R` : pos.state === "closed" ? `Trade beendet (${pos.reason}) · Cooldown` : "Wartet auf 4RxV-Umkehr am VWAP",
      orderCapable: !stale, layers: layersFor(BASE[1], { armed: true, session: nySession, signal: pos.state !== "waiting", order: pos.state !== "waiting", fill: pos.state !== "waiting" }),
      position: pPosition, dayPnl: pClosedNet, dayPnlSource: "atas-sim Fills (Mock)", tradesToday: pos.state === "waiting" ? 0 : 1,
      conditionsSummary: { passed: pCond.filter((c) => c.required && c.state === "PASSED").length, total: pCond.filter((c) => c.required && c.state !== "NOT_APPLICABLE").length }, conditions: pCond,
      nextStep: pOpen ? "Position läuft – Stop/Ziel als OCO in ATAS" : pos.state === "closed" ? "Cooldown 30 min" : "4RxV-Umkehrkerze nahe VWAP abwarten",
      whyNoEntry: pOpen ? "Position offen – kein weiterer Einstieg" : pos.state === "closed" ? "Cooldown nach Trade" : "Keine 4RxV-Umkehr am VWAP",
      risk: { source: "atas-sim (Mock)", dayTarget: 400, dayLossLimit: 125, riskPerTrade: 60, maxQty: 3, realized: pClosedNet, unrealized: pPosition?.unrealized ?? 0, lossBudgetLeft: r2(125 + Math.min(0, pClosedNet)), tradesToday: pos.state === "waiting" ? 0 : 1, tradesLeft: pos.state === "waiting" ? 3 : 2, londonLeft: null, plannedRisk: 60, actualRiskAfterFill: pOpen ? 60 : null, stopTicks: 40, cooldownUntilUtc: pos.state === "closed" ? iso(pos.exitMs + 30 * 60_000) : null, nextAllowedUtc: null, locked: null, notes: ["Guard 125: Tagesverlust-Sperre bei −125 $", "Mock-Fixture"] },
      trades: pTradesToday, levels: levels.filter((l) => l.strategyId === "pulse-r5-guard-125"),
    },
    {
      ...common(BASE[2]), status: stale ? "DATA_STALE" : "SHADOW", statusText: "Shadow: rechnet mit, sendet keine Orders",
      orderCapable: false, layers: layersFor(BASE[2], { session: true }), position: null, dayPnl: 0, dayPnlSource: "shadow (hypothetisch, Mock)", tradesToday: 0,
      conditionsSummary: { passed: p1Cond.filter((c) => c.required && c.state === "PASSED").length, total: p1Cond.filter((c) => c.required && c.state !== "NOT_APPLICABLE").length }, conditions: p1Cond,
      nextStep: "Kurs muss VWAP + 20 Ticks erreichen", whyNoEntry: "Absorption nicht messbar (Footprint fehlt im Mock)",
      risk: { source: "shadow (Mock)", dayTarget: null, dayLossLimit: 200, riskPerTrade: 80, maxQty: 2, realized: 0, unrealized: 0, lossBudgetLeft: 200, tradesToday: 0, tradesLeft: 3, londonLeft: 1, plannedRisk: 80, actualRiskAfterFill: null, stopTicks: 24, cooldownUntilUtc: null, nextAllowedUtc: null, locked: null, notes: ["Shadow – keine Orders", "Mock-Fixture"] },
      trades: [], levels: levels.filter((l) => l.strategyId === "p1-short-shadow"),
    },
    {
      ...common(BASE[3]), status: "RESEARCH_ONLY", statusText: "Research-Kandidat – keine Live-Auswertung", stale: false, telemetryAgeSeconds: null,
      orderCapable: false, layers: layersFor(BASE[3], {}), position: null, dayPnl: null, dayPnlSource: null, tradesToday: null,
      conditionsSummary: null, conditions: p24Cond, nextStep: null, whyNoEntry: "Research – nicht aktiviert", risk: null, trades: [], levels: [],
    },
  ];
  for (const s of out) {
    const dec = decisionsFor(s.id);
    s.lastDecision = dec.at(-1) ?? null;
    s.decisions = dec;
    s.logic = LOGIC[s.id];
    s.config = CONFIG[s.id];
    s.diagnostics = [
      { label: "Telemetrie-Alter", value: s.telemetryAgeSeconds == null ? "–" : `${s.telemetryAgeSeconds.toFixed(1)} s`, state: s.stale ? "warn" : "ok" },
      { label: "Quelle", value: "Mock-Backend (Fixture)", state: "warn" },
      { label: "Marktdaten", value: `${SOURCE_TAG}, ${tape.n.toLocaleString("de-DE")} Ticks`, state: tape.n ? "ok" : "error" },
      { label: "Gaps in Datei", value: String(st.gaps.length), state: st.gaps.length ? "warn" : "ok" },
    ];
  }
  return out;
}

const LOGIC = {
  br0: { summary: "MOCK-FIXTURE: Platzhaltertext. Die echte Logik liefert das Backend aus der Strategie-Telemetrie.", pois: ["Overnight-POC", "Eröffnungsspanne 09:30–09:45 ET"], long: "Pullback an POC mit positivem Delta (Mock)", short: "spiegelbildlich (Mock)", invalid: ["Kurs schließt 8 Ticks jenseits POC (Mock)"], sizing: "3 MNQ (Mock)", stop: "20 Ticks (Mock)", exit: "Ziel 2R oder 15:45 ET (Mock)", limits: ["max. 2 Trades/Tag (Mock)"], notes: ["Nur Mock – nicht die echte B/R0-Beschreibung"] },
  "pulse-r5-guard-125": { summary: "MOCK-FIXTURE: Platzhaltertext für PULSE R5 Guard 125 (Codex).", pois: ["VWAP"], long: "4RxV-Umkehr über VWAP (Mock)", short: "4RxV-Umkehr unter VWAP (Mock)", invalid: ["Tagesverlust ≥ 125 $ (Mock)"], sizing: "3 MNQ (Mock)", stop: "40 Ticks (Mock)", exit: "Ziel 80 Ticks (Mock)", limits: ["Guard 125 $ (Mock)"], notes: ["Nur Mock"] },
  "p1-short-shadow": { summary: "MOCK-FIXTURE: P1 rechnet nur mit (Shadow).", pois: ["VWAP + 20 Ticks"], long: "– (nur Short)", short: "Absorption über VWAP (Mock)", invalid: [], sizing: "2 MNQ (Mock)", stop: "24 Ticks (Mock)", exit: "VWAP (Mock)", limits: [], notes: ["Shadow sendet nie Orders"] },
  pulse24: { summary: "MOCK-FIXTURE: PULSE 24 ist ein Research-Kandidat.", pois: [], long: "–", short: "–", invalid: [], sizing: "–", stop: "–", exit: "–", limits: [], notes: ["Nicht aktiviert"] },
};
const CONFIG = {
  br0: { adapter: "1.3.5", instrument: "MNQ", qty: 3, stopTicks: 20, maxTradesPerDay: 2, session: "New York", _quelle: "Mock-Fixture" },
  "pulse-r5-guard-125": { adapter: "1.1.0", instrument: "MNQ", qty: 3, stopTicks: 40, targetTicks: 80, guardUsd: 125, chart: "4RxV", _quelle: "Mock-Fixture" },
  "p1-short-shadow": { mode: "shadow", qty: 2, stopTicks: 24, _quelle: "Mock-Fixture" },
  pulse24: { mode: "research", _quelle: "Mock-Fixture" },
};

// Entscheidungen (Mock): je Marktminute eine Wartemeldung (wird im Dashboard zusammengefasst) + Ereignisse.
function decisionsFor(id) {
  if (!tape.n || id === "pulse24") return [];
  const out = [];
  const ny = nyStartMs(st.marketNow);
  const from = Math.max(ny - 30 * 60_000, st.startMarketMs - 10 * 60_000);
  const pos = pulsePosition();
  // stabile Meldezeit je Marktzeit (gleiche Meldung = gleicher Schlüssel bei jeder Abfrage)
  const wallOffset = (mt) => new Date(st.wallStart + (mt - st.startMarketMs) / Math.max(0.01, cfg.speed) - (cfg.stale ? 125_000 : 0)).toISOString();
  for (let m = Math.ceil(from / 60_000) * 60_000; m <= st.marketNow; m += 60_000) {
    const ph = marketPhase(m);
    const text = id === "br0" ? (ph.name !== "New York" ? "Außerhalb New York – keine Bewertung" : m < ny + 15 * 60_000 ? "Eröffnungsspanne läuft" : "Wartet auf Pullback an ON-POC")
      : id === "p1-short-shadow" ? "Kein Short-Setup: Kurs unter VWAP + 20 T"
      : (pos.state === "open" && m >= pos.entryMs ? "Position läuft" : pos.state === "closed" && m >= pos.exitMs ? "Cooldown" : "Keine 4RxV-Umkehr am VWAP");
    out.push({ timeUtc: wallOffset(m), marketTimeUtc: iso(m), strategyId: id, kind: "setup", text, side: null, price: null, source: id === "p1-short-shadow" ? "shadow" : "atas-sim" });
    if (id === "br0" && m === ny) out.push({ timeUtc: wallOffset(m) , marketTimeUtc: iso(m), strategyId: id, kind: "session", text: "Session New York beginnt", source: "atas-sim" });
  }
  if (id === "pulse-r5-guard-125" && pos.state !== "waiting") {
    const e = pos.entryMs;
    out.push({ timeUtc: wallOffset(e - 400), marketTimeUtc: iso(e - 400), strategyId: id, kind: "signal", text: "4RxV-Umkehr unter VWAP – Short-Signal", side: "Short", price: pos.entry + TICK, source: "atas-sim" });
    out.push({ timeUtc: wallOffset(e - 300), marketTimeUtc: iso(e - 300), strategyId: id, kind: "risk", text: "Risiko freigegeben: 3 MNQ, 40 T Stop = 60 $", side: "Short", source: "atas-sim" });
    out.push({ timeUtc: wallOffset(e - 200), marketTimeUtc: iso(e - 200), strategyId: id, kind: "order", text: "Market-Order Short 3 gesendet (Sim)", side: "Short", source: "atas-sim" });
    out.push({ timeUtc: wallOffset(e), marketTimeUtc: iso(e), strategyId: id, kind: "fill", text: `Fill Short 3 @ ${pos.entry.toFixed(2)}`, side: "Short", price: pos.entry, source: "atas-sim" });
    out.push({ timeUtc: wallOffset(e + 300), marketTimeUtc: iso(e + 300), strategyId: id, kind: "order", text: "OCO Stop/Ziel gesendet; Stop bestätigt, Ziel unbestätigt", side: "Short", source: "atas-sim" });
    if (pos.state === "closed") out.push({ timeUtc: wallOffset(pos.exitMs), marketTimeUtc: iso(pos.exitMs), strategyId: id, kind: "exit", text: `Ausstieg ${pos.reason} @ ${pos.exit.toFixed(2)}`, side: "Short", price: pos.exit, source: "atas-sim" });
  }
  return out.sort((a, b) => Date.parse(a.timeUtc) - Date.parse(b.timeUtc));
}

function overview() {
  const strategies = buildStrategies();
  const ms = st.marketNow;
  const ph = marketPhase(tape.n ? ms : null);
  const lt = lastTickMs();
  const now = Date.now();
  const tickAgeMs = cfg.noticks || st.ended ? (cfg.noticks ? 30_000 + (now - st.wallStart) : 0) : Math.max(0, Math.round((st.marketNow - (lt ?? st.marketNow)) / Math.max(1, cfg.speed)));
  const tps = st.ticksWindow.reduce((s, x) => s + x.n, 0) / 5;
  const ageS = telemetryAge();
  const I = (id, label, state, value, detail, source, age = ageS) => ({ id, label, state, value, detail, ageSeconds: r2(age), source });
  const stale = cfg.stale;
  const ny = nyStartMs(ms);
  const sessionStart = ph.name === "New York" ? ny : ph.name === "London" ? ny - 6.5 * 3600_000 : null;
  return {
    generatedUtc: wallIso(),
    infra: [
      I("atas", "ATAS", stale ? "warn" : "ok", stale ? "keine Meldung" : "läuft", "ATAS-Prozess (Mock)", "mock: bridge heartbeat"),
      I("bridge", "Bridge", stale ? "error" : "ok", stale ? "veraltet" : "verbunden", "ATAS → Backend (Mock)", "mock: bridge"),
      I("recorder", "Recorder", tape.n ? "ok" : "error", tape.n ? `${(tape.n / 1e6).toFixed(2)} Mio. Ticks` : "keine Datei", FILE ? path.basename(FILE) : "CC_MOCK_TICKS fehlt", "mock: Tickdatei"),
      I("backend", "Backend", "ok", "Mock :" + PORT, "Mock-Server – kein echtes Backend", "mock", 0),
      I("simulator", "Simulator", stale ? "unknown" : "ok", stale ? "unbekannt" : "Sim-Konto", "Konto-ID wird nicht angezeigt", "mock: atas"),
      I("contract", "Kontrakt", contract ? "ok" : "warn", contract ?? "unbekannt", "aus Dateipfad", "mock: Tickdatei", 0),
      I("session", "Session", "ok", `${ph.name} · ${ph.phase}`, "nach Marktzeit der Wiedergabe", "mock: Kalender", 0),
      I("disk", "Datenträger", "ok", "frei", null, "mock", 0),
    ],
    session: { name: ph.name, phase: ph.phase, startUtc: iso(sessionStart), endUtc: ph.name === "New York" ? iso(ny + 6.5 * 3600_000) : ph.name === "London" ? iso(ny) : null, closeOutUtc: ph.name === "New York" ? iso(ny + 6.5 * 3600_000 - 10 * 60_000) : null, next: ph.name === "London" ? { name: "New York", startUtc: iso(ny) } : ph.name === "New York" ? { name: "Spät", startUtc: iso(ny + 6.5 * 3600_000) } : { name: "London", startUtc: iso(ny - 6.5 * 3600_000 + 86400_000) } },
    contract: { code: contract, source: "mock: Dateipfad" },
    market: { last: lastPrice(), lastTickUtc: iso(lt), tickAgeMs, ticksPerSecond: r2(tps), source: `${SOURCE_TAG} (${cfg.speed}×)` },
    bots: { total: 4, started: 3, armed: strategies.filter((s) => s.layers.find((l) => l.id === "armed")?.state === "yes").length, orderCapable: strategies.filter((s) => s.orderCapable).length },
    pnl: [
      { source: "atas-sim", strategyId: "br0", label: "B/R0 · Sim-Fills", realized: 0, unrealized: 0, trades: 0, winners: 0, losers: 0, dayTarget: 300, lossLimit: 250, lossBudgetLeft: 250, maxDrawdown: 0, openPositions: 0, openOrders: 0, asOfUtc: wallIso() },
      { source: "atas-sim", strategyId: "pulse-r5-guard-125", label: "PULSE R5 · Sim-Fills", realized: strategies[1].dayPnl, unrealized: strategies[1].position?.unrealized ?? 0, trades: strategies[1].tradesToday ?? 0, winners: (strategies[1].dayPnl ?? 0) > 0 ? 1 : 0, losers: (strategies[1].dayPnl ?? 0) < 0 ? 1 : 0, dayTarget: 400, lossLimit: 125, lossBudgetLeft: strategies[1].risk.lossBudgetLeft, maxDrawdown: null, openPositions: strategies[1].position ? 1 : 0, openOrders: strategies[1].position ? 2 : 0, asOfUtc: wallIso() },
      { source: "shadow", strategyId: "p1-short-shadow", label: "P1 · Shadow (hypothetisch)", realized: 0, unrealized: 0, trades: 0, winners: 0, losers: 0, dayTarget: null, lossLimit: 200, lossBudgetLeft: 200, maxDrawdown: 0, openPositions: 0, openOrders: 0, asOfUtc: wallIso() },
    ],
    strategies: strategies.map(toSummary),
  };
}
function toSummary(s) {
  const { logic, conditions, levels, risk, decisions, trades, config, diagnostics, nextStep, whyNoEntry, ...sum } = s;
  void logic; void conditions; void levels; void risk; void decisions; void trades; void config; void diagnostics; void nextStep; void whyNoEntry;
  return sum;
}

// ------------------------------------------------------------------ Vergleichs-Fixture (deterministisch, Mock)
function lcg(seed) { let s = seed >>> 0; return () => ((s = (s * 1664525 + 1013904223) >>> 0) / 4294967296); }
function tradingDaysBack(n, endDay) {
  const out = []; const d = new Date(`${endDay}T12:00:00Z`);
  while (out.length < n) { if (![0, 6].includes(d.getUTCDay())) out.unshift(d.toISOString().slice(0, 10)); d.setUTCDate(d.getUTCDate() - 1); }
  return out;
}
let compareCache = null;
function compare(from, to) {
  if (!compareCache) {
    const end = day ?? "2026-12-21";
    const all = tradingDaysBack(60, end);
    const mk = (id, name, source, dataKind, note, seed, perDay, winP, win, loss, sessions, sides, days) => {
      const rnd = lcg(seed); const trades = [];
      for (const d of days) {
        const n = Math.floor(rnd() * (perDay + 1));
        for (let k = 0; k < n; k++) {
          const sess = sessions[Math.floor(rnd() * sessions.length)];
          const side = sides[Math.floor(rnd() * sides.length)];
          const baseH = sess === "London" ? 8 : 14; const minute = 30 + Math.floor(rnd() * 150);
          const entryMs = Date.parse(`${d}T00:00:00Z`) + baseH * 3600_000 + minute * 60_000;
          const dur = 2 + Math.floor(rnd() * 40);
          const isWin = rnd() < winP;
          const gross = r2(isWin ? win * (0.6 + rnd() * 0.8) : -loss * (0.7 + rnd() * 0.4));
          const fees = 4.44;
          const entry = 21000 + Math.round(rnd() * 400) * TICK;
          const slip = Math.floor(rnd() * 3) * TICK;
          trades.push({ id: `${id}-${d}-${k}`, strategyId: id, source, day: d, session: sess, side, qty: 3,
            signalUtc: iso(entryMs - 500), entryUtc: iso(entryMs), exitUtc: iso(entryMs + dur * 60_000),
            expectedFill: entry, entry: side === "Long" ? entry + slip : entry - slip, fees, gross, net: r2(gross - fees), r: r2(gross / loss),
            exitReason: isWin ? "Ziel" : "Stop", setup: "Mock", replayUrl: `/backtesting?view=replay&day=${d}`, dataKind: source === "backtest" ? "m1" : "ticks" });
        }
      }
      return { id, name, source, dataKind, note, days, trades };
    };
    compareCache = [
      mk("br0", "B/R0 – NY-POC + Opening Pullback", "atas-sim", "ticks", "MOCK-FIXTURE · ATAS-Sim-Forward, 25 Handelstage (erzeugte Trades, nicht echt)", 11, 2, 0.52, 160, 120, ["New York"], ["Long", "Short"], all.slice(-25)),
      mk("pulse-r5-guard-125", "PULSE R5 Guard 125", "backtest", "m1", "MOCK-FIXTURE · Backtest auf Minutendaten, 60 Handelstage (erzeugte Trades, nicht echt)", 23, 3, 0.47, 150, 60, ["New York", "London"], ["Long", "Short"], all),
      mk("p1-short-shadow", "P1 – Short Only Shadow", "shadow", "ticks", "MOCK-FIXTURE · Shadow, 18 Handelstage (hypothetisch, erzeugte Trades)", 37, 2, 0.55, 90, 80, ["New York", "London"], ["Short"], all.slice(-18)),
    ];
  }
  const inRange = (d) => (!from || d >= from) && (!to || d <= to);
  return { generatedUtc: wallIso(), strategies: compareCache.map((s) => ({ ...s, days: s.days.filter(inRange), trades: s.trades.filter((t) => inRange(t.day)) })) };
}

// ------------------------------------------------------------------ HTTP
function json(res, code, body) {
  res.writeHead(code, { "Content-Type": "application/json; charset=utf-8", "Access-Control-Allow-Origin": "*", "Cache-Control": "no-store" });
  res.end(JSON.stringify(body));
}
const server = http.createServer((req, res) => {
  const url = new URL(req.url, `http://127.0.0.1:${PORT}`);
  const p = url.pathname;
  if (req.method === "OPTIONS") { res.writeHead(204, { "Access-Control-Allow-Origin": "*", "Access-Control-Allow-Headers": "*" }); return res.end(); }
  try {
    if (p === "/api/cc/overview") return json(res, 200, overview());
    if (p === "/api/cc/strategies") return json(res, 200, buildStrategies().map(toSummary));
    if (p.startsWith("/api/cc/strategies/")) {
      const id = decodeURIComponent(p.slice("/api/cc/strategies/".length));
      const s = buildStrategies().find((x) => x.id === id);
      return s ? json(res, 200, s) : json(res, 404, { error: `Strategie ${id} unbekannt` });
    }
    if (p === "/api/cc/feed") {
      const since = url.searchParams.get("since"), sid = url.searchParams.get("strategy");
      let all = BASE.flatMap((b) => decisionsFor(b.id));
      if (sid) all = all.filter((d) => d.strategyId === sid);
      if (since) all = all.filter((d) => d.timeUtc > since);
      all.sort((a, b) => Date.parse(a.timeUtc) - Date.parse(b.timeUtc));
      return json(res, 200, all.slice(-600));
    }
    if (p === "/api/cc/market") return json(res, 200, snapshot(Math.min(200000, Number(url.searchParams.get("ticks") || 20000))));
    if (p === "/api/cc/compare") return json(res, 200, compare(url.searchParams.get("from"), url.searchParams.get("to")));
    if (p === "/api/cc/stream") {
      res.writeHead(200, { "Content-Type": "text/event-stream", "Cache-Control": "no-store", Connection: "keep-alive", "Access-Control-Allow-Origin": "*" });
      res.write("retry: 2000\n\n");
      sse(res, "snapshot", snapshot(20000));
      clients.add(res);
      req.on("close", () => clients.delete(res));
      return;
    }
    if (p === "/__mock/set") {
      for (const k of ["speed", "gap"]) if (url.searchParams.has(k)) { const v = Number(url.searchParams.get(k)); if (k === "speed") cfg.speed = v; else cfg.gapEvery = v; }
      if (url.searchParams.has("stale")) cfg.stale = url.searchParams.get("stale") === "1";
      if (url.searchParams.has("noticks")) cfg.noticks = url.searchParams.get("noticks") === "1";
      if (url.searchParams.has("resync")) broadcast("resync", {});
      return json(res, 200, cfg);
    }
    return json(res, 404, { error: "Mock kennt diesen Endpunkt nicht", path: p });
  } catch (e) {
    console.error(e);
    return json(res, 500, { error: String(e?.message ?? e) });
  }
});

await load();
initReplay();
server.listen(PORT, "127.0.0.1", () => console.log(`[cc-mock] http://127.0.0.1:${PORT}  (${SOURCE_TAG}, nur Entwicklung) PID ${process.pid}`));
