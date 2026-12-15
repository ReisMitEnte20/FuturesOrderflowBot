// ALPHA IV – Browser-Abnahme der /alpha-Ansichten im echten Chromium (Edge headless) über das DevTools-Protokoll.
// Nur Research-Ports (Standard: Vite 5900, Backend 5035, CDP 9334). Schreibt Screenshots + report.json nach OUT.
// Aufruf: node research/alpha4/tools/browser_check.mjs [OUT] [BASE]
import { writeFileSync, mkdirSync } from "node:fs";

const OUT = process.argv[2] ?? "F:/FOB-Alpha/alpha4/runs/browser";
const BASE = process.argv[3] ?? "http://127.0.0.1:5900";
const CDP = process.env.CDP ?? "http://127.0.0.1:9334";
mkdirSync(OUT, { recursive: true });

const WIDTHS = [1920, 1440, 1024, 820, 390];
const VIEWS = [
  { view: "a4command", tid: "a4-command", expect: "Robuste Kandidaten" },
  { view: "a4board", tid: "a4-board", expect: "H4-D05R" },
  { view: "a4money", tid: "a4-money", expect: "Evaluation bestanden" },
  { view: "a4money", tid: "a4-money", expect: "von 100", extra: "&prod=Pro_caps&slip=2&h=60&fee=0", name: "a4money_pro" },
  { view: "a4papers", tid: "a4-papers", expect: "Abstract gelesen" },
  { view: "a4papers", tid: "a4-papers", expect: "Seite", extra: "&pq=overnight&rev=true", name: "a4papers_search" },
  { view: "a4graveyard", tid: "a4-graveyard", expect: "H4-D01" },
];

const tgt = await (await fetch(`${CDP}/json/new?about:blank`, { method: "PUT" })).json();
const ws = new WebSocket(tgt.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener("open", r, { once: true }));
let id = 0; const pending = new Map(); const errors = [];
ws.addEventListener("message", (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); return; }
  if (m.method === "Runtime.exceptionThrown") errors.push(m.params.exceptionDetails?.exception?.description ?? m.params.exceptionDetails?.text);
  if (m.method === "Runtime.consoleAPICalled" && m.params.type === "error") errors.push(m.params.args.map((a) => a.value ?? a.description).join(" "));
  if (m.method === "Log.entryAdded" && m.params.entry.level === "error") errors.push(`${m.params.entry.text} ${m.params.entry.url ?? ""}`);
});
const send = (method, params = {}) => new Promise((res) => { const i = ++id; pending.set(i, res); ws.send(JSON.stringify({ id: i, method, params })); });
const ev = async (expression) => { const r = await send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true }); return r.result?.result?.value; };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
await send("Page.enable"); await send("Runtime.enable"); await send("Log.enable");

const report = [];
for (const w of WIDTHS) {
  await send("Emulation.setDeviceMetricsOverride", { width: w, height: w < 500 ? 844 : 1000, deviceScaleFactor: 1, mobile: w < 500 });
  for (const v of VIEWS) {
    errors.length = 0;
    await send("Page.navigate", { url: `${BASE}/alpha?view=${v.view}${v.extra ?? ""}` });
    let ok = false, txt = "";
    for (let i = 0; i < 60; i++) {
      await sleep(250);
      txt = (await ev(`(()=>{const e=document.querySelector('[data-testid="${v.tid}"]'); return e? e.innerText : ''})()`)) ?? "";
      if (txt.toLowerCase().includes(v.expect.toLowerCase()) && !txt.includes("werden geladen")) { ok = true; break; }
    }
    await sleep(300);
    const m = await ev(`(()=>({sw: document.documentElement.scrollWidth, cw: document.documentElement.clientWidth,
      wide: [...document.querySelectorAll('[data-testid="${v.tid}"] *')].filter(e=>{const r=e.getBoundingClientRect(); return r.right>document.documentElement.clientWidth+1 && !e.closest('.overflow-auto')}).length,
      // Element ragt rechts aus seinem Panel (die Seite selbst scrollt in einem overflow-auto-Container, daher zusätzlich je Panel prüfen)
      outPanel: [...document.querySelectorAll('[data-testid="${v.tid}"] .panel *')].filter(e=>{const p=e.closest('.panel'); const s=e.parentElement && e.parentElement.closest('.overflow-auto, .overflow-x-auto');
        if (s && p.contains(s)) return false; const r=e.getBoundingClientRect(), q=p.getBoundingClientRect(); return r.width>0 && r.right>q.right+1}).length,
      falseGreen: !!document.querySelector('[role=alert]') || /failed to fetch/i.test(document.body.innerText)}))()`);
    const name = `${v.name ?? v.view}_${w}`;
    const shot = await send("Page.captureScreenshot", { format: "png", captureBeyondViewport: false });
    writeFileSync(`${OUT}/${name}.png`, Buffer.from(shot.result.data, "base64"));
    report.push({ width: w, view: v.name ?? v.view, loaded: ok, pageOverflowX: m.sw > m.cw + 1, elementsBeyondViewport: m.wide, elementsOutOfPanel: m.outPanel, errorText: m.falseGreen, consoleErrors: [...errors] });
  }
}
writeFileSync(`${OUT}/report.json`, JSON.stringify(report, null, 1));
const bad = report.filter((r) => !r.loaded || r.pageOverflowX || r.elementsBeyondViewport || r.elementsOutOfPanel || r.errorText || r.consoleErrors.length);
console.log(JSON.stringify({ checks: report.length, failing: bad.length, bad }, null, 1));
await send("Target.closeTarget", { targetId: tgt.id }).catch(() => {});
ws.close();
process.exit(bad.length ? 1 : 0);
