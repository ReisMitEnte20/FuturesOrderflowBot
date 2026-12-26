// PROJECT NEXUS – Kausalitätsprüfung der LAB-Anzeige auf echten exportierten Sitzungspaketen (Präfix-Invarianz).
// Für jede Sitzung und viele Cursorstände T muss alles, was die Charts zeigen (Kerzen M1/M5/M15/H1/Tag inkl. Achsenbereich,
// Footprint, Delta, CVD, VWAP, Profil/Value Area, POIs, 4RxV abgeschlossen + laufend), gleich sein, egal ob es aus
//   (a) dem ganzen Lab-Fenster (bis Sitzungsende) am Cursor abgeschnitten,
//   (b) dem Server-Fenster [0, T) oder
//   (c) einer Kette von Blind-Fenstern (Anhängen in zufälligen Schritten bis T) berechnet wird.
// Liest nur die kleinen NEXUS-Pakete (keine Tickdatenbank). Ausgabe ohne Datum (nur opake Kennungen).
//
//   node scripts/nexusCausality.mjs [--root A:/FOB-Data/_state/nexus] [--id <16 hex>] [--points 24]
import fs from "node:fs";
import path from "node:path";
import zlib from "node:zlib";
import { applyWindow, prefixAt } from "../src/lib/nexus/nexusData.ts";
import { TF_KEYS, instrumentFrame, panelModel, footprintOf, rangeStateOf, rxBarAt, rxCount } from "../src/lib/nexus/nexusView.ts";
import { decodePackageInstrument, encodeWindow } from "./nexusWire.mjs";
import { isDeepStrictEqual } from "node:util";

const arg = (k, d) => { const i = process.argv.indexOf(k); return i > 0 ? process.argv[i + 1] : d; };
const ROOT = arg("--root", process.env.FOB_NEXUS_ROOT || "A:/FOB-Data/_state/nexus");
const ONLY = arg("--id", null);
const POINTS = Number(arg("--points", 24));

function rng(seed) { let x = seed >>> 0 || 1; return () => { x ^= x << 13; x >>>= 0; x ^= x >>> 17; x ^= x << 5; x >>>= 0; return x / 4294967296; }; }

function loadPackage(dir) {
  const meta = JSON.parse(fs.readFileSync(path.join(dir, "meta.json"), "utf8"));
  const context = JSON.parse(fs.readFileSync(path.join(dir, "context.json"), "utf8"));
  const instruments = {};
  for (const n of meta.instruments) {
    const raw = JSON.parse(zlib.gunzipSync(fs.readFileSync(path.join(dir, `${n}.json.gz`))).toString("utf8"));
    instruments[n] = decodePackageInstrument(raw, meta.scales);
  }
  return {
    id: meta.id, pool: meta.pool, sessionLenMs: meta.sessionLenS * 1000, rthOpenMs: meta.rthOpenS * 1000, rthCloseMs: meta.rthCloseS * 1000,
    orMinutes: 15, ibMinutes: 60, scales: meta.scales, instruments, context,
  };
}

/** Alles Sichtbare beim Cursor (wie tests/nexus.test.mjs → screen). */
function screen(session, T) {
  const sv = prefixAt(session, T), out = { cursor: sv.cursorMs };
  for (const name of sv.names) {
    const f = instrumentFrame(sv, name), p = f.profile;
    const o = { prof: p && { lo: p.lo, poc: p.poc, val: p.val, vah: p.vah, total: p.total, vol: Array.from(p.vol) }, pois: f.pois, tf: {}, rx: {} };
    for (const tf of TF_KEYS) {
      const pm = panelModel(f, tf, { slots: 60, back: 0, vwap: true });
      o.tf[tf] = { pm, fp: pm.candles.slice(-2).map((k) => (k.i0 >= 0 ? footprintOf(f.iv, k.i0, k.i1, 2) : null)) };
    }
    for (const sc of sv.scales) {
      const r = rangeStateOf(f.iv, String(sc)), n = rxCount(r);
      o.rx[sc] = { n, consistent: r.consistent, tail: [...Array(Math.min(n, 40)).keys()].map((i) => rxBarAt(r, n - 1 - i)) };
    }
    out[name] = o;
  }
  return out;
}

const sessionsDir = path.join(ROOT, "sessions");
if (!fs.existsSync(sessionsDir)) { console.log(`Kein NEXUS-Sitzungsordner unter ${ROOT} – nichts zu prüfen.`); process.exit(0); }
const ids = fs.readdirSync(sessionsDir).filter((d) => /^[0-9a-f]{16}$/.test(d) && (!ONLY || d === ONLY)).sort();
let checks = 0, bad = 0, inconsistent = 0;
const t0 = Date.now();
for (const id of ids) {
  const pkg = loadPackage(path.join(sessionsDir, id));
  const L = pkg.sessionLenMs, r = rng(parseInt(id.slice(0, 8), 16));
  const cursors = new Set([0, 1000, pkg.rthOpenMs - 1000, pkg.rthOpenMs, pkg.rthOpenMs + 1000, pkg.rthOpenMs + 15 * 60_000 + 1000, L - 1000, L]);
  while (cursors.size < POINTS + 8) cursors.add(Math.floor(r() * (L / 1000)) * 1000);
  const sorted = [...cursors].sort((a, b) => a - b);
  const full = applyWindow(null, encodeWindow(pkg, 0, L));
  // Blind-Kette: Fenster für Fenster bis zu jedem Prüfcursor anhängen
  let chain = null, at = 0;
  let sBad = 0;
  for (const T of sorted) {
    while (at < T) {
      const step = Math.min(T, at + 1000 * (1 + Math.floor(r() * 900)));
      chain = applyWindow(chain, encodeWindow(pkg, chain ? at : 0, step, {}, { mode: "blind", runId: "chk" }));
      at = step;
    }
    if (!chain) chain = applyWindow(null, encodeWindow(pkg, 0, 0, {}, { mode: "blind", runId: "chk" }));
    const a = screen(full, T), b = screen(applyWindow(null, encodeWindow(pkg, 0, T)), T), c = screen(chain, T);
    checks++;
    for (const n of Object.keys(a)) if (n !== "cursor") for (const sc of pkg.scales) if (!a[n].rx[sc].consistent) inconsistent++;
    if (!isDeepStrictEqual(a, b) || !isDeepStrictEqual(a, c)) { bad++; sBad++; console.log(`  ABWEICHUNG ${id} bei Cursor ${T} ms`); }
  }
  console.log(`${id} (${pkg.pool}): ${sorted.length} Cursorstände, ${sBad ? `${sBad} Abweichungen` : "präfix-invariant"}`);
}
console.log(`NEXUS-Kausalität: ${ids.length} Sitzungen, ${checks} Prüfungen, ${bad} Abweichungen, ${inconsistent} 4RxV-Widersprüche, ${((Date.now() - t0) / 1000).toFixed(1)} s`);
process.exit(bad || inconsistent ? 1 : 0);
