// Demo-Bot (B/R0 in ATAS): drei Bereiche – Jetzt | Trades | Ergebnisse. Nur LESEN: keine Order-, Start- oder Glattstell-Knöpfe im Dashboard
// (Bedienung ausschließlich in ATAS). Klartext statt Fachkürzel, wenige Farben.
import { useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { cn } from "@/lib/utils";
import {
  demoApi, nowTone, chartLine, quoteLine, tickLine, cfRow, cfBest, CF_VARIANTS, eventsAt, tickIndexAt, barsAt, protectionAt, modelProtectionAt, replayStart, payoutHeadline,
  checkSummary, CHECK_MARK, GATE_MARK, gateProgress, STEP_MARK, SETUP_TONE, pocDistance, activeTriggers, type DemoDayTrace, type DemoTraceSession, type PropGateStatus, type GateState, FILL_DEMO, FILL_MODEL, LUCID_SIM, type DemoControl, type CheckState, type DemoNow, type DemoTrade, type DemoReplay, type Tone, type TickDbView, type CfRun,
} from "@/lib/demoApi";
import { minuteIndex, candlesAt, fullCandles, forwardApi, type FwdView } from "@/lib/forwardApi";
import { moneyApi, type MoneyRun, type Persp } from "@/lib/moneyApi";
import { TickReplayChart, type ReplayMarker, type ReplaySlot } from "@/components/research/TickReplayChart";

type Area = "jetzt" | "trades" | "ergebnisse";
const AREAS: { key: Area; label: string }[] = [{ key: "jetzt", label: "Jetzt" }, { key: "trades", label: "Trades" }, { key: "ergebnisse", label: "Ergebnisse" }];
const MONEY_RUN = "mny-20261211-015000", E60_RUN = "e60-20261211-011303", CF_RUN = "cfl-20261212-235836";
const usd = (x: number | null | undefined) => (x == null ? "–" : `${x < 0 ? "−" : ""}${Math.abs(x).toLocaleString("de-DE", { maximumFractionDigits: 2 })} USD`);
const pts = (x: number | null | undefined) => (x == null ? "–" : x.toLocaleString("de-DE", { maximumFractionDigits: 2 }));
const NY = new Intl.DateTimeFormat("de-DE", { timeZone: "America/New_York", hour: "2-digit", minute: "2-digit", second: "2-digit" });
const DAYF = new Intl.DateTimeFormat("de-DE", { timeZone: "Europe/Berlin", day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });

const TONE: Record<Tone, string> = {
  ok: "border-[#3cf0a0] text-[#3cf0a0]",
  wait: "border-[#22b8f0] text-[#22b8f0]",
  warn: "border-[#f0c35a] text-[#f0c35a]",
  stop: "border-[#f0566a] text-[#f0566a]",
  off: "border-[var(--line)] text-[var(--fg-dim)]",
};

export function DemoBot() {
  const [q, setQ] = useSearchParams();
  const area = (q.get("a") as Area) || "jetzt";
  const go = (kv: Record<string, string | null>) => { const n = new URLSearchParams(q); for (const [k, v] of Object.entries(kv)) v == null ? n.delete(k) : n.set(k, v); setQ(n); };
  return (
    <div className="mx-auto max-w-[1400px] space-y-4 p-4" data-testid="demo-bot">
      <header className="flex flex-wrap items-center gap-3">
        <h1 className="text-xl font-semibold text-[var(--fg)]">Demo-Bot · NY-POC + Eröffnungs-Pullback</h1>
        <span className="text-[12px] text-[var(--fg-dim)]">nur Anzeige – bedient wird in ATAS</span>
        <Link className="chip text-[var(--fg)]" to="/alpha?sec=pulse24">PULSE 24 · 4RxV &amp; Simulation ↗</Link>
        <nav className="ml-auto flex gap-1">
          {AREAS.map((a) => (
            <button key={a.key} onClick={() => go({ a: a.key, run: null, sig: null, h: null })} data-testid={`area-${a.key}`}
              className={cn("rounded-md px-4 py-1.5 text-[14px]", area === a.key ? "bg-[var(--bg-2)] text-[var(--fg)] border border-[var(--line)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{a.label}</button>
          ))}
        </nav>
      </header>
      {area === "jetzt" && <Now />}
      {area === "trades" && <Trades q={q} go={go} />}
      {area === "ergebnisse" && <Results q={q} go={go} />}
    </div>
  );
}

// ------------------------------------------------------------------ Jetzt
function Now() {
  const [n, setN] = useState<DemoNow | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ticks, setTicks] = useState<TickDbView | null>(null);
  const [fwd, setFwd] = useState<FwdView | null>(null);
  const [ctl, setCtl] = useState<DemoControl | null>(null);
  const [gate, setGate] = useState<PropGateStatus | null>(null);
  useEffect(() => {
    let alive = true;
    const load = () => {
      demoApi.now().then((x) => { if (alive) { setN(x); setErr(null); } }).catch((e) => alive && setErr(String(e?.message ?? e)));
      demoApi.control().then((x) => alive && setCtl(x)).catch(() => {});
    };
    const slow = () => {
      demoApi.ticks().then((x) => alive && setTicks(x)).catch(() => {});
      forwardApi.view().then((x) => alive && setFwd(x)).catch(() => {});
      demoApi.gates().then((x) => alive && setGate(x)).catch(() => {});
    };
    load(); slow();
    const id = setInterval(load, 5000), id2 = setInterval(slow, 30000);
    return () => { alive = false; clearInterval(id); clearInterval(id2); };
  }, []);
  if (err) return <Box><p className="text-[#f0566a]">Backend nicht erreichbar: {err}</p></Box>;
  if (!n) return <Box><p className="text-[var(--fg-dim)]">Lade …</p></Box>;
  const t = nowTone(n);
  return (
    <div className="space-y-4">
      {ctl && <ControlCenter c={ctl} />}
      <section className={cn("rounded-xl border-2 bg-[var(--panel)] p-5", TONE[t.tone])} data-testid="now-status">
        <div className="text-[13px] font-semibold tracking-wide">{t.word}</div>
        <div className="mt-1 text-2xl font-semibold text-[var(--fg)]">{n.headline}</div>
        <div className="mt-2 text-[15px] text-[var(--fg)]">{n.why}</div>
      </section>
      <DayTrace />
      <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
        <Fact label="Konto" value={n.account ?? "kein Konto gemeldet"} sub="gehashte Simulator-Kennung (keine Kontonummer)" />
        <Fact label="Modus" value={n.mode ?? "unbekannt"} sub={n.armed ? "scharf geschaltet" : "nicht scharf (Standard)"} />
        <Fact label="Datenfeed" value={n.feedText} sub={n.lastTradeMarketUtc ? `letzter Trade ${DAYF.format(Date.parse(n.lastTradeMarketUtc))}` : undefined}
          cls={n.feed === "lebt" ? "text-[#22b8f0]" : n.feed === "ruhig" ? "text-[var(--fg)]" : "text-[#f0c35a]"} />
        <Fact label="Position" value={n.position ? `${n.position.side} ${n.position.qty} MNQ @ ${pts(n.position.avg)}` : "keine"}
          sub={n.position ? `Stop ${pts(n.position.stop)} · Ziel ${pts(n.position.target)}` : undefined} />
        <Fact label="Strategie / Chart" value={chartLine(n.chart).text} testid="chart-check"
          sub={n.chart ? `Chart-Tick ${n.chart.chartTick ?? "?"} · Kontrakt-Tick ${n.chart.physicalTick ?? "?"} · ${n.chart.chartType ?? "?"} ${n.chart.timeFrame ?? "?"}` : "Prüfung: MNQ, 1 Minute, Scale 1"}
          cls={chartLine(n.chart).ok === false ? "text-[#f0566a]" : chartLine(n.chart).ok ? "text-[var(--fg)]" : "text-[var(--fg-dim)]"} />
        <Fact label="Geld / Brief (Simulator)" testid="quote" value={quoteLine(n.quote, n.adapterVersion).text} sub={quoteLine(n.quote, n.adapterVersion).sub}
          cls={quoteLine(n.quote, n.adapterVersion).ok === true ? "text-[var(--fg)]" : quoteLine(n.quote, n.adapterVersion).ok === false ? "text-[#f0c35a]" : "text-[var(--fg-dim)]"} />
        <Fact label="Heute" testid="today" value={n.today ? (n.today.closedTrades ? usd(n.today.netUsd) : "kein abgeschlossener Demo-Trade") : "–"}
          sub={n.today ? `${n.today.signals} Signal(e) · ${n.today.sent} gesendet · ${n.today.blocked} gesperrt · ${n.today.closedTrades} abgeschlossen (nach Gebühren)` : undefined} />
      </div>
      <AccountAndData ticks={ticks} fwd={fwd} />
      {gate && <GateT g={gate} />}
      {n.blockers.length > 0 && (
        <Box title="Warum keine Orders gesendet würden">
          <ul className="list-disc space-y-1 pl-5 text-[14px] text-[var(--fg)]">{n.blockers.map((b) => <li key={b}>{b}</li>)}</ul>
        </Box>
      )}
      <Box title="Installation und Dienste">
        <div className="grid gap-2 text-[14px] text-[var(--fg)] md:grid-cols-2">
          <div>ATAS-Strategie: {n.install.installed ? <>installiert, Version {n.install.version ?? "?"}+{n.install.git ?? "?"}</> : <span className="text-[#f0c35a]">nicht installiert</span>}</div>
          <div>Strategie-Ordner: <span className="mono text-[12px]">{n.install.strategiesDir}</span></div>
          <div>Journal: <span className="mono text-[12px]">{n.journalRoot}</span></div>
          <div>Status vom Adapter: {n.statusAgeText ?? "noch nie"}</div>
          <div className="md:col-span-2 text-[var(--fg-dim)]">Gleichzeitig laufen müssen: ATAS mit dem Chart (MNQ, 1 Minute) und der Strategie „FOB · NY-POC + Eröffnungs-Pullback · DEMO“ – für diese Ansicht zusätzlich das Backend (:5034) und das Dashboard (:5899). Die „OF Live Bridge (read-only)“ wird nicht gebraucht und bleibt lesend.</div>
        </div>
      </Box>
    </div>
  );
}

// ------------------------------------------------------------------ Tagesprotokoll (auch ohne Trade nachvollziehbar)
const UTC_HM = new Intl.DateTimeFormat("de-DE", { timeZone: "UTC", hour: "2-digit", minute: "2-digit" });
const hmBoth = (iso: string) => `${UTC_HM.format(Date.parse(iso))} UTC (${DAYF.format(Date.parse(iso))})`;
function DayTrace() {
  const [day, setDay] = useState<string>("");
  const [t, setT] = useState<DemoDayTrace | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    let alive = true;
    const load = () => demoApi.day(day || undefined).then((x) => { if (alive) { setT(x); setErr(null); } }).catch((e) => alive && setErr(String(e?.message ?? e)));
    load();
    const id = setInterval(load, 30000);
    return () => { alive = false; clearInterval(id); };
  }, [day]);
  if (err) return <Box title="Tagesprotokoll"><p className="text-[13px] text-[#f0c35a]">Tagesprotokoll nicht verfügbar: {err}</p></Box>;
  if (!t) return <Box title="Tagesprotokoll"><p className="text-[var(--fg-dim)]">Lade …</p></Box>;
  const trig = activeTriggers(t);
  const cur = t.sessions.find((x) => x.phase === "läuft") ?? t.sessions.find((x) => x.phase === "geplant") ?? t.sessions[t.sessions.length - 1];
  const dist = cur ? pocDistance(cur) : null;
  return (
    <section className="space-y-3 rounded-xl border border-[var(--line)] bg-[var(--panel)] p-5" data-testid="day-trace">
      <div className="flex flex-wrap items-baseline gap-3">
        <h2 className="text-[16px] font-semibold text-[var(--fg)]">Tagesprotokoll {t.day}</h2>
        <span className="text-[12px] text-[var(--fg-dim)]">{t.source}{t.contract ? ` · ${t.contract}` : ""}</span>
        <label className="ml-auto text-[12px] text-[var(--fg-dim)]">Tag <input type="date" value={day || t.day} onChange={(e) => setDay(e.target.value)} data-testid="trace-day"
          className="ml-1 rounded border border-[var(--line)] bg-[var(--bg-2)] px-2 py-0.5 text-[var(--fg)]" /></label>
      </div>
      <div className="grid gap-3 md:grid-cols-3">
        <Fact label="Nächstes Mal handeln darf der Bot" value={t.nextTrade} sub={t.nextTradeDetail} testid="trace-next" />
        <Fact label="NY-POC (Vortagsprofil)" testid="trace-poc"
          value={cur?.pocLower != null ? `${pts(cur.pocLower)} – ${pts(cur.pocUpper)}` : "kein NY-POC"}
          sub={cur?.pocLower != null ? `${cur.pocProfile ?? ""}${dist != null ? ` · letzter Kurs ${pts(cur.lastClose)} = ${dist === 0 ? "in der Zone" : `${pts(Math.abs(dist))} Punkte ${dist > 0 ? "darüber" : "darunter"}`}` : ""}` : cur?.pocMissing ?? undefined} />
        <Fact label="Aktuell relevante Triggerpreise" testid="trace-triggers"
          value={trig.length ? trig.slice(0, 3).map((g) => `${g.kind} ${g.label} ${pts(g.price)}`).join(" · ") : "keine offenen Trigger"}
          sub={trig.length ? trig.slice(0, 3).map((g) => `${g.label}: ${g.dist == null ? "" : `${pts(Math.abs(g.dist))} Pkt. ${g.dist > 0 ? "über" : "unter"} dem Kurs – `}${g.text}`).join(" | ") : "Session beendet oder Setups bereits entschieden"} />
      </div>
      <div className="grid gap-3 xl:grid-cols-2">{t.sessions.map((s) => <TraceSession key={s.key} s={s} />)}</div>
      <ul className="list-disc pl-5 text-[12px] text-[var(--fg-dim)]">{t.notes.map((n) => <li key={n}>{n}</li>)}</ul>
    </section>
  );
}

function TraceSession({ s }: { s: DemoTraceSession }) {
  return (
    <div className="rounded-lg border border-[var(--line)] p-4" data-testid="trace-session" data-session={s.key}>
      <div className="flex flex-wrap items-baseline gap-2">
        <span className="text-[15px] font-semibold text-[var(--fg)]">{s.label}</span>
        <span className="text-[12px] text-[var(--fg-dim)]">{s.phase} · {UTC_HM.format(Date.parse(s.startUtc))}–{UTC_HM.format(Date.parse(s.endUtc))} UTC · Close-out {hmBoth(s.closeOutUtc)}</span>
      </div>
      <div className="mt-1 text-[12px] text-[var(--fg-dim)]">Daten: {s.coverage}{s.high != null ? ` · Hoch ${pts(s.high)} · Tief ${pts(s.low)} · zuletzt ${pts(s.lastClose)}` : ""}</div>
      <p className="mt-2 text-[14px] text-[var(--fg)]" data-testid="trace-verdict">{s.verdict}</p>
      {s.setups.map((st) => (
        <div key={st.kind} className="mt-3" data-testid="trace-setup" data-kind={st.kind}>
          <div className="flex items-baseline gap-2">
            <span className={cn("rounded border px-1.5 text-[11px] font-semibold", TONE[SETUP_TONE[st.state]])}>{st.state.toUpperCase()}</span>
            <span className="text-[14px] font-medium text-[var(--fg)]">{st.kind} · {st.name}</span>
          </div>
          <ol className="mt-1 space-y-0.5 text-[13px]">
            {st.steps.map((x, i) => (
              <li key={i} className="flex gap-2">
                <span className={cn("w-4 shrink-0 text-center font-semibold", TONE[STEP_MARK[x.state].tone].split(" ")[1])} title={x.state}>{STEP_MARK[x.state].sym}</span>
                <span className="text-[var(--fg)]"><b className="font-medium">{x.label}</b> <span className="text-[var(--fg-dim)]">({x.state})</span> – {x.text}</span>
              </li>
            ))}
          </ol>
          {st.triggers.length > 0 && (
            <div className="mt-1 text-[12px] text-[#22b8f0]">Trigger: {st.triggers.map((g) => `${g.label} ${pts(g.price)}`).join(" · ")}</div>
          )}
        </div>
      ))}
      {s.decisions.length > 0 && (
        <div className="mt-3 text-[13px] text-[var(--fg)]">Entscheidungen im Journal:
          <ul className="list-disc pl-5">{s.decisions.map((d) => <li key={d.time + d.kind}>{hmBoth(d.time)} · {d.kind} {d.side} → {d.decision}{d.text ? ` – ${d.text}` : ""}</li>)}</ul>
        </div>
      )}
      {s.recomputed.length > 0 && <div className="mt-2 text-[12px] text-[var(--fg-dim)]">Nachrechnung: {s.recomputed.join(" · ")}</div>}
    </div>
  );
}

// ------------------------------------------------------------------ Trades
function Trades({ q, go }: { q: URLSearchParams; go: (kv: Record<string, string | null>) => void }) {
  const history = q.get("hist") === "1";
  const [rows, setRows] = useState<DemoTrade[] | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    setRows(null);
    demoApi.trades(history, ac.signal).then(setRows).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [history]);
  const run = q.get("run"), sig = q.get("sig");
  const days = useMemo(() => Array.from(new Set((rows ?? []).map((r) => r.day))), [rows]);
  if (run && sig) return <TradeReplay run={run} sig={sig} history={history} onBack={() => go({ run: null, sig: null })} />;
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-2">
        <button onClick={() => go({ hist: null })} className={cn("rounded-md px-3 py-1 text-[13px]", !history ? "bg-[var(--bg-2)] border border-[var(--line)] text-[var(--fg)]" : "text-[var(--fg-dim)]")}>ATAS-Demo-Journal</button>
        <button onClick={() => go({ hist: "1" })} data-testid="hist-toggle" className={cn("rounded-md px-3 py-1 text-[13px]", history ? "bg-[var(--bg-2)] border border-[#f0c35a] text-[#f0c35a]" : "text-[var(--fg-dim)]")}>Historisches Beispiel (gekennzeichnet)</button>
      </div>
      {history && <p className="rounded-md border border-[#f0c35a] px-3 py-2 text-[14px] text-[#f0c35a]">HISTORISCH: Live-Engine und Shadow-Modell auf gespeicherten Daten. Keine Order, kein ATAS-Demo-Fill – nur Signal und Modell-Fill.</p>}
      {err && <p className="text-[#f0566a]">{err}</p>}
      {rows && rows.length === 0 && !history && (
        <Box><p className="text-[15px] text-[var(--fg)]">Noch kein ATAS-Demo-Trade im Journal. Sobald der Bot in ATAS scharf ist und ein Signal kommt, erscheint es hier mit Demo-Fill, Modell-Fill und „Abspielen“.</p></Box>
      )}
      {days.map((d) => (
        <Box key={d} title={d}>
          <table className="w-full text-[13px]">
            <thead className="text-left text-[var(--fg-dim)]"><tr>
              <th className="py-1">Zeit (NY)</th><th>Signal</th><th>Entscheidung</th><th title="Signalpreis am 1m-Schluss → erwarteter Fill (Brief/Geld oder Rückfall Signalpreis)">Signal → erwartet</th><th>{FILL_DEMO}</th><th>{FILL_MODEL}</th><th>Ergebnis Demo</th><th>Ergebnis Modell</th><th />
            </tr></thead>
            <tbody>
              {rows!.filter((r) => r.day === d).map((r) => (
                <tr key={r.runId + r.signalId} className="border-t border-[var(--line)] text-[var(--fg)]" data-testid="trade-row">
                  <td className="py-1.5 mono">{NY.format(Date.parse(r.decidedAt))}</td>
                  <td>{r.technicalTest ? <span className="mr-1 rounded border border-[#f0c35a] px-1 text-[11px] text-[#f0c35a]" data-testid="tech-badge">TECHNISCHER TEST · zählt nicht</span> : null}{r.technicalTest ? "" : r.kind} {r.side} · {r.session}{r.contract ? ` · ${r.contract}` : ""}</td>
                  <td className="max-w-[260px]">{r.decision}{r.blockers[0] ? <div className="text-[11px] text-[var(--fg-dim)]">{r.blockers[0]}</div> : null}</td>
                  <td className="mono" data-testid="expected">{pts(r.ref)}{r.expectedFill != null ? ` → ${pts(r.expectedFill)}` : ""}{r.expectedSource ? <div className="text-[11px] text-[var(--fg-dim)]">{r.expectedSource}</div> : r.decision === "gesendet" ? <div className="text-[11px] text-[var(--fg-dim)]">erwarteter Fill vor 1.3.5 nicht protokolliert</div> : null}</td>
                  <td className="mono">{r.demoEntry != null ? `${pts(r.demoEntry)} → ${pts(r.demoExit)}` : "–"}</td>
                  <td className="mono">{r.modelEntry != null ? `${pts(r.modelEntry)} → ${pts(r.modelExit)}` : r.modelSkip ?? "–"}</td>
                  <td className="mono">{r.demoNetUsd != null ? usd(r.demoNetUsd) : "–"}{r.demoExitReason ? <div className="text-[11px] text-[var(--fg-dim)]">{r.demoExitReason}</div> : null}</td>
                  <td className="mono">{r.modelNetUsd != null ? usd(r.modelNetUsd) : "–"}{r.modelExitReason ? <div className="text-[11px] text-[var(--fg-dim)]">{r.modelExitReason}</div> : null}</td>
                  <td><button onClick={() => go({ run: r.runId, sig: r.signalId })} className="rounded-md border border-[var(--line)] px-3 py-1 text-[13px] hover:border-[#22b8f0]" data-testid="play">Abspielen</button></td>
                </tr>
              ))}
            </tbody>
          </table>
        </Box>
      ))}
    </div>
  );
}

// ------------------------------------------------------------------ Replay eines Journal-Trades
function TradeReplay({ run, sig, history, onBack }: { run: string; sig: string; history: boolean; onBack: () => void }) {
  const [r, setR] = useState<DemoReplay | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [clock, setClock] = useState(0);
  const [playing, setPlaying] = useState(false);
  const last = useRef<number | null>(null);
  useEffect(() => {
    const ac = new AbortController();
    demoApi.replay(run, sig, history, ac.signal).then((x) => { setR(x); setClock(replayStart(x)); setPlaying(false); }).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [run, sig, history]);
  // 1× = Marktzeit läuft wie die Uhr
  useEffect(() => {
    if (!playing || !r) return;
    let raf = 0;
    const step = (ts: number) => {
      const dt = last.current == null ? 0 : ts - last.current;
      last.current = ts;
      setClock((c) => { const n = Math.min(r.endMs, c + dt); if (n >= r.endMs) setPlaying(false); return n; });
      raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
    return () => { cancelAnimationFrame(raf); last.current = null; };
  }, [playing, r]);
  const mi = useMemo(() => (r ? minuteIndex(r.ticks) : []), [r]);
  const full = useMemo(() => (r ? fullCandles(r.ticks, mi) : []), [r, mi]);
  if (err) return <Box><p className="text-[#f0566a]">{err}</p><Back onBack={onBack} /></Box>;
  if (!r) return <Box><p className="text-[var(--fg-dim)]">Lade Replay …</p></Box>;
  const t0 = r.startMs - (r.startMs % 60_000);
  const nSlots = Math.max(1, Math.ceil((r.endMs - t0) / 60_000));
  const idx = tickIndexAt(r.ticks, clock);
  const candles = r.resolution === "ticks" ? candlesAt(r.ticks, mi, idx, full) : barsAt(r.bars, clock).map((b) => ({ t: Date.parse(b.t), o: b.o, h: b.h, l: b.l, c: b.c, v: b.v, partial: false }));
  const bySlot = new Map(candles.map((c) => [Math.floor((c.t - t0) / 60_000), c]));
  const slots: ReplaySlot[] = Array.from({ length: nSlots }, (_, i) => {
    const c = bySlot.get(i), ts = t0 + i * 60_000;
    return { label: NY.format(ts).slice(0, 5), range: NY.format(ts).slice(0, 5), status: c ? (c.partial ? "laufend" : "abgeschlossen") : null,
      candle: c ? { bucket: i, firstIdx: i, lastIdx: i, open: c.o, high: c.h, low: c.l, close: c.c, volume: c.v, buyVolume: 0, sellVolume: 0, trades: 0 } : null };
  });
  const seen = eventsAt(r.events, clock);
  const prot = protectionAt(r.events, clock);
  const mprot = modelProtectionAt(r.events, clock);
  const markers: ReplayMarker[] = seen.filter((e) => e.px != null && ["signal", "history-signal", "fill", "model-fill", "model-exit"].includes(e.type)).map((e) => ({
    kind: e.type.includes("signal") ? "signal" : e.type === "model-exit" || (e.type === "fill" && e.label.includes("Ausstieg")) ? "exit" : "entry",
    slot: Math.floor((e.t - t0) / 60_000), price: e.px!, side: e.side ?? "", label: e.type === "model-fill" || e.type === "model-exit" ? FILL_MODEL : e.type === "fill" ? FILL_DEMO : "Signal",
  }));
  const levels = [
    ...(prot.stop != null ? [{ price: prot.stop, label: "Stop", color: "#f0566a", dashed: true }] : []),
    ...(prot.target != null ? [{ price: prot.target, label: "Ziel", color: "#3cf0a0", dashed: true }] : []),
    ...(mprot.stop != null ? [{ price: mprot.stop, label: "Modell-Stop", color: "#8a9bb0", dashed: true }] : []),
    ...(mprot.target != null ? [{ price: mprot.target, label: "Modell-Ziel", color: "#8a9bb0", dashed: true }] : []),
  ];
  const lastPrice = candles.length ? candles[candles.length - 1].c : null;
  const jump = (ms: number) => { setPlaying(false); setClock(Math.max(r.startMs, Math.min(r.endMs, ms))); };
  const stepTick = (d: number) => {
    if (r.resolution === "ticks") { const k = Math.max(0, Math.min(r.ticks.length - 1, idx + d)); jump(r.ticks[k].t); } else jump(clock + d * 60_000);
  };
  const tr = r.trade;
  return (
    <div className="space-y-3" data-testid="trade-replay">
      <div className="flex flex-wrap items-center gap-2">
        <Back onBack={onBack} />
        <span className="text-[15px] font-semibold text-[var(--fg)]">{tr.kind} {tr.side} · {tr.session} · {tr.day}{tr.contract ? ` · ${tr.contract}` : ""}</span>
        <span className={cn("rounded px-2 py-0.5 text-[12px]", tr.decision.startsWith("HISTORISCH") ? "border border-[#f0c35a] text-[#f0c35a]" : "border border-[var(--line)] text-[var(--fg-dim)]")}>{tr.decision}</span>
      </div>
      <p className={cn("text-[13px]", r.resolution === "ticks" ? "text-[var(--fg-dim)]" : "text-[#f0c35a]")} data-testid="resolution">{r.resolutionText}</p>
      <div className="flex flex-wrap items-center gap-2 text-[13px]">
        <button onClick={() => stepTick(-1)} className="rounded border border-[var(--line)] px-2 py-1">◀ {r.resolution === "ticks" ? "Tick" : "Minute"}</button>
        <button onClick={() => setPlaying((p) => !p)} className="rounded border border-[#22b8f0] px-3 py-1 text-[#22b8f0]" data-testid="playpause">{playing ? "Pause" : "Abspielen 1×"}</button>
        <button onClick={() => stepTick(1)} className="rounded border border-[var(--line)] px-2 py-1">{r.resolution === "ticks" ? "Tick" : "Minute"} ▶</button>
        <button onClick={() => jump(Date.parse(tr.decidedAt))} className="rounded border border-[var(--line)] px-2 py-1">zum Signal</button>
        <button onClick={onBack} className="rounded border border-[var(--line)] px-2 py-1">zurück zur Journalzeile</button>
        <span className="mono ml-auto text-[var(--fg)]">{NY.format(clock)} New York</span>
      </div>
      <TickReplayChart slots={slots} currentSlot={Math.floor((clock - t0) / 60_000)} lastPrice={lastPrice} follow={false} markers={markers} levels={levels} height={460} />
      <div className="grid gap-3 lg:grid-cols-2">
        <Box title="Ablauf bis zur Uhr">
          <ol className="space-y-1 text-[13px] text-[var(--fg)]">
            {seen.map((e, i) => <li key={i}><span className="mono text-[var(--fg-dim)]">{NY.format(e.t)}</span> {e.label}</li>)}
            {seen.length === 0 && <li className="text-[var(--fg-dim)]">noch nichts – das Signal kommt um {NY.format(Date.parse(tr.decidedAt))}</li>}
          </ol>
        </Box>
        <Box title="Drei Namen, nie vermischt">
          <ul className="space-y-1 text-[13px] text-[var(--fg)]">
            <li><b>{FILL_DEMO}</b>: vom ATAS-Simulator bestätigt {tr.demoEntry != null ? `– ${pts(tr.demoEntry)} → ${pts(tr.demoExit)}, ${usd(tr.demoNetUsd)}` : "– keiner"}</li>
            <li><b>{FILL_MODEL}</b>: Rechenmodell (nächste Minute ± 1 Tick) {tr.modelEntry != null ? `– ${pts(tr.modelEntry)} → ${pts(tr.modelExit)}, ${usd(tr.modelNetUsd)}` : `– ${tr.modelSkip ?? "keiner"}`}</li>
            <li><b>{LUCID_SIM}</b>: Kontoregeln auf die Trades gerechnet – siehe „Ergebnisse“</li>
            <li className="text-[var(--fg-dim)]">Gebühren: {tr.demoFeeSource ?? "Annahme aus config/fees"} · Daten: {r.dataRef}</li>
          </ul>
        </Box>
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Ergebnisse
type Pick = "demo" | "backtest" | "eval" | "funded" | "cashflow";
const PICKS: { key: Pick; label: string }[] = [
  { key: "demo", label: "Demo seit Start" }, { key: "backtest", label: "Historischer Backtest" }, { key: "eval", label: "Eval" }, { key: "funded", label: "Bereits funded" }, { key: "cashflow", label: "Funded-Auszahlungen A/B/C" },
];
function Results({ q, go }: { q: URLSearchParams; go: (kv: Record<string, string | null>) => void }) {
  const pick = (q.get("r") as Pick) || "demo";
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap gap-1">
        {PICKS.map((p) => (
          <button key={p.key} onClick={() => go({ r: p.key })} data-testid={`pick-${p.key}`}
            className={cn("rounded-md px-3 py-1 text-[14px]", pick === p.key ? "bg-[var(--bg-2)] border border-[var(--line)] text-[var(--fg)]" : "text-[var(--fg-dim)]")}>{p.label}</button>
        ))}
      </div>
      {pick === "demo" ? <DemoResults /> : pick === "cashflow" ? <CashflowResults q={q} go={go} /> : <MoneyResults pick={pick} q={q} go={go} />}
    </div>
  );
}

function DemoResults() {
  const [rows, setRows] = useState<DemoTrade[] | null>(null);
  useEffect(() => { demoApi.trades(false).then(setRows).catch(() => setRows([])); }, []);
  if (!rows) return <Box><p className="text-[var(--fg-dim)]">Lade …</p></Box>;
  const filled = rows.filter((r) => r.demoQty > 0 && !r.technicalTest);
  const net = filled.reduce((s, r) => s + (r.demoNetUsd ?? 0), 0), model = filled.reduce((s, r) => s + (r.modelNetUsd ?? 0), 0);
  return (
    <div className="space-y-3">
      <div className="grid gap-3 md:grid-cols-4">
        <Fact label="Signale im Journal" value={String(rows.length)} />
        <Fact label="Demo-Trades (gefüllt)" value={String(filled.length)} />
        <Fact label={`Summe ${FILL_DEMO}`} value={filled.length ? usd(net) : "–"} sub="nach Gebühren" />
        <Fact label={`Summe ${FILL_MODEL}`} value={filled.length ? usd(model) : "–"} sub="gleiche Signale, Modellpreise" />
      </div>
      <Box title={LUCID_SIM}>
        <p className="text-[14px] text-[var(--fg)]">{filled.length === 0 ? "Noch kein ATAS-Demo-Trade – es gibt nichts auf ein Lucid-Konto zu rechnen. Der Vorwärtstest (gleiches Signal-Modell, simuliertes LucidFlex-Konto) läuft getrennt weiter." : `${filled.length} Demo-Trades. Kontoregeln werden auf die Demo-Fills gerechnet, nicht auf Modellpreise.`}</p>
        <Link className="mt-2 inline-block text-[13px] text-[#22b8f0]" to={`/backtesting?view=results&e60=${E60_RUN}`}>Vorwärtstest und Eval60 öffnen</Link>
      </Box>
    </div>
  );
}

function MoneyResults({ pick, q, go }: { pick: Exclude<Pick, "demo" | "cashflow">; q: URLSearchParams; go: (kv: Record<string, string | null>) => void }) {
  const [run, setRun] = useState<MoneyRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { moneyApi.run(MONEY_RUN).then(setRun).catch((e) => setErr(String(e?.message ?? e))); }, []);
  if (err) return <Box><p className="text-[#f0566a]">{err}</p></Box>;
  if (!run) return <Box><p className="text-[var(--fg-dim)]">Lade …</p></Box>;
  const key = "B-R0|1|base";
  const persp: Persp = pick === "funded" ? "funded" : "eval";
  const h = Number(q.get("h") ?? "60");
  const hs = [30, 60, 90, 120];
  const heads = hs.map((x) => payoutHeadline(run, key, persp, x));
  const cur = heads.find((x) => x.h === h) ?? heads[1];
  const row = run.rows.find((r) => r.key === key && r.perspective === persp && r.set === "alle" && r.h === cur.h);
  const days = run.payDays.find((d) => d.key === key);
  return (
    <div className="space-y-3">
      {pick === "backtest" && (
        <Box title="Historischer Backtest B/R0 (3 MNQ, 1 Tick Slippage)">
          <p className="text-[14px] text-[var(--fg)]">{run.strategyVersion}</p>
          <p className="mt-1 text-[13px] text-[var(--fg-dim)]">Basis: {run.days} Handelstage {run.firstDay} bis {run.lastDay}. Die Strategie wurde auf genau diesen Daten entwickelt – Rückschau, keine Erfolgswahrscheinlichkeit.</p>
          <div className="mt-2 flex flex-wrap gap-3 text-[13px]">
            <Link className="text-[#22b8f0]" to={`/backtesting?view=results&e60=${E60_RUN}`}>Eval60-Bericht (alle Konten, Replay je Trade)</Link>
          </div>
        </Box>
      )}
      <div className="flex flex-wrap items-center gap-1 text-[13px]">
        <span className="text-[var(--fg-dim)]">{persp === "eval" ? "ab Eval-Start" : "ab Funded-Start"}, Tag</span>
        {hs.map((x) => <button key={x} onClick={() => go({ h: String(x) })} className={cn("rounded px-2 py-0.5", cur.h === x ? "border border-[var(--line)] text-[var(--fg)]" : "text-[var(--fg-dim)]")}>{x}</button>)}
      </div>
      <section className="rounded-xl border border-[var(--line)] bg-[var(--panel)] p-5" data-testid="payout-headline">
        <div className="text-[13px] text-[var(--fg-dim)]">Zuerst: Wer bekam Geld?</div>
        <div className="mt-1 text-2xl font-semibold text-[var(--fg)]">{cur.withMoney} von {cur.known} Konten bekamen bis Tag {cur.h} eine Auszahlung – zusammen {usd(cur.total)}</div>
        <div className="mt-2 text-[14px] text-[var(--fg)]">{cur.zero} Konten mit 0 USD · {cur.unknown} Konten unbekannt (Daten reichen nicht bis Tag {cur.h} – nicht als 0 gezählt){cur.median != null ? ` · Median je Konto ${usd(cur.median)}` : ""}</div>
        <div className="mt-2 text-[12px] text-[var(--fg-dim)]">Datenbasis: {cur.basis}. Überlappende Konten ≠ unabhängige Fälle: alle Auszahlungsanträge des Laufs fallen auf nur {days?.distinctRequestDays ?? "?"} verschiedene Markttage.</div>
      </section>
      <div className="grid gap-3 md:grid-cols-4">
        {heads.map((x) => <Fact key={x.h} label={`Tag ${x.h}`} value={`${x.withMoney} / ${x.known}`} sub={`zusammen ${usd(x.total)} · unbekannt ${x.unknown}`} />)}
      </div>
      {row && (
        <Box title="Verteilung je Konto (bekannte Konten)">
          <p className="text-[14px] text-[var(--fg)]">Median {usd(row.median)} · mittlere Hälfte {usd(row.p25)} bis {usd(row.p75)} · Mittelwert {usd(row.mean)}. Noch Eval: {row.evalRunning} · funded ohne Zahlung: {row.fundedNoPay} · verloren: {row.lost}.</p>
          <p className="mt-1 text-[12px] text-[var(--fg-dim)]">Alle Zahlungen sind modelliert (heutige LucidFlex-Regeln auf historische Kurse), Auszahlungsregel: {run.config.payoutRule}</p>
        </Box>
      )}
      <Link className="text-[13px] text-[#22b8f0]" to={`/backtesting?view=results&e60=${E60_RUN}`}>Ausführlicher Geldbericht (Eval60 → Geld)</Link>
    </div>
  );
}

// ------------------------------------------------------------------ Konto und Daten (Vorwärtstest, Restpuffer, Tick-Datenbank)
function AccountAndData({ ticks, fwd }: { ticks: TickDbView | null; fwd: FwdView | null }) {
  const tl = tickLine(ticks);
  const a = fwd?.primary;
  const started = !!fwd?.accountStart && !!a;
  const evalText = !fwd ? "–" : !started ? "noch nicht gestartet" : a!.phase === "Evaluation" ? (a!.toPass != null ? `noch ${usd(a!.toPass)} bis zum Pass` : a!.status) : `${a!.phase} · ${a!.status}`;
  return (
    <div className="grid gap-3 md:grid-cols-3" data-testid="account-data">
      <Fact label="Eval-Fortschritt (Vorwärtstest, simuliertes LucidFlex-Konto)" value={evalText} testid="eval-progress"
        sub={fwd ? `${fwd.complete} vollständige Session(s) · ${fwd.missing} fehlend · ${fwd.tradeCount} Trade(s)${started ? ` · Netto ${usd(a!.netAfterCosts)}` : ""}` : "Backend fragt den Vorwärtstest ab"} />
      <Fact label="Restpuffer bis Max Loss" value={started ? usd(a!.buffer) : "–"} testid="risk-buffer"
        sub={started ? `Kontostand ${usd(a!.balance)}${a!.receivedTrader ? ` · ausgezahlt ${usd(a!.receivedTrader)}` : ""}` : "erst mit Kontostart"}
        cls={started && a!.buffer < 500 ? "text-[#f0566a]" : undefined} />
      <Fact label="Tick-Datenbank (Nasdaq, lokal)" value={tl.text} sub={tl.sub} testid="tick-db"
        cls={tl.tone === "warn" ? "text-[#f0c35a]" : tl.tone === "ok" ? "text-[var(--fg)]" : "text-[var(--fg-dim)]"} />
    </div>
  );
}

// ------------------------------------------------------------------ Funded-Auszahlungen A/B/C (Lauf cfl-…)
const HS = [30, 60, 90, 120];
function CashflowResults({ q, go }: { q: URLSearchParams; go: (kv: Record<string, string | null>) => void }) {
  const [run, setRun] = useState<CfRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { demoApi.cashflow(CF_RUN).then(setRun).catch((e) => setErr(String(e?.message ?? e))); }, []);
  if (err) return <Box><p className="text-[#f0566a]">{err}</p></Box>;
  if (!run) return <Box><p className="text-[var(--fg-dim)]">Lade …</p></Box>;
  const slip = Number(q.get("slip") ?? "1"), set = q.get("set") ?? "jeder-tag", interp = q.get("fi") ?? "gesamt", v = q.get("v") ?? "C";
  const h = Number(q.get("h") ?? "120");
  const flex = HS.map((x) => cfRow(run, "Flex", v, slip, set, x, interp)?.mean ?? 0), pro = HS.map((x) => cfRow(run, "Pro", v, slip, set, x)?.mean ?? 0);
  const bf = cfBest(run, "Flex", slip, set, h, interp), bp = cfBest(run, "Pro", slip, set, h);
  const Tog = ({ k, val, label }: { k: string; val: string; label: string }) => (
    <button onClick={() => go({ [k]: val })} className={cn("rounded px-2 py-0.5", (q.get(k) ?? { slip: "1", set: "jeder-tag", fi: "gesamt", v: "C", h: "120" }[k]) === val ? "border border-[var(--line)] text-[var(--fg)]" : "text-[var(--fg-dim)]")}>{label}</button>
  );
  const rows = (["Flex", "Pro"] as const).flatMap((p) => ["A", "B", "C"].map((x) => ({ p, x, r: cfRow(run, p, x, slip, set, h, interp) })));
  const u0 = (x: number | null | undefined) => (x == null ? "–" : `${Math.round(x).toLocaleString("de-DE")} USD`);
  const buf = (m: number | null, n: number | null) => (m == null ? "–" : `${Math.round(m).toLocaleString("de-DE")} (min. ${Math.round(n ?? 0).toLocaleString("de-DE")})`);
  return (
    <div className="space-y-3" data-testid="cashflow">
      <section className="rounded-xl border border-[var(--line)] bg-[var(--panel)] p-5">
        <div className="text-[13px] text-[var(--fg-dim)]">Meiste Auszahlung je funded Konto bis Tag {h} (Mittelwert bekannter Konten, {slip} Tick Slippage)</div>
        <div className="mt-1 text-2xl font-semibold text-[var(--fg)]">Flex: {bf ? `${bf.variants.join(" = ")} · ${usd(bf.mean)}` : "–"} · Pro: {bp ? `${bp.variants.join(" = ")} · ${usd(bp.mean)}` : "–"}</div>
        <div className="mt-2 text-[12px] text-[var(--fg-dim)]">Modellierte Auszahlungen (heutige Lucid-Regeln auf historische Kurse, B/R0, 3 MNQ). Überlappende Startdaten sind keine unabhängigen Fälle. Unterschiede unter 50 USD gelten als gleich.</div>
      </section>
      <div className="flex flex-wrap items-center gap-1 text-[13px]">
        <span className="text-[var(--fg-dim)]">Variante</span>{["A", "B", "C"].map((x) => <Tog key={x} k="v" val={x} label={CF_VARIANTS[x]} />)}
        <span className="ml-3 text-[var(--fg-dim)]">Slippage</span><Tog k="slip" val="1" label="1 Tick" /><Tog k="slip" val="2" label="2 Ticks" />
        <span className="ml-3 text-[var(--fg-dim)]">Flex-Regel 2. Auszahlung</span><Tog k="fi" val="gesamt" label="50 % des Gesamtgewinns" /><Tog k="fi" val="zyklus" label="50 % des Zyklusgewinns" />
        <span className="ml-3 text-[var(--fg-dim)]">Starts</span><Tog k="set" val="jeder-tag" label="jeder Tag (231)" /><Tog k="set" val="geldlauf" label="Geldlauf (15)" />
      </div>
      <Box title={`Auszahlung je Konto bis Tag 30/60/90/120 – Variante ${v}`}>
        <GroupBars groups={HS.map((x) => `Tag ${x}`)} series={[{ name: "LucidFlex", color: "#22b8f0", values: flex }, { name: "LucidPro", color: "#f0c35a", values: pro }]} />
      </Box>
      <div className="flex flex-wrap items-center gap-1 text-[13px]"><span className="text-[var(--fg-dim)]">Tabelle für Tag</span>{HS.map((x) => <Tog key={x} k="h" val={String(x)} label={String(x)} />)}</div>
      <div className="overflow-x-auto rounded-lg border border-[var(--line)]">
        <table className="w-full text-[13px]" data-testid="cashflow-table">
          <thead className="bg-[var(--bg-2)] text-left text-[12px] text-[var(--fg-dim)]">
            <tr><th className="px-3 py-2">Plan</th><th>Variante</th><th>je Konto (Mittel)</th><th>Konten bekannt</th><th>≥ 1 / 2 / 3 Auszahlungen</th><th>verloren nach 1. Auszahlung</th><th>noch aktiv</th><th>Restpuffer nach 1. Auszahlung (USD)</th><th>nach 2. (USD)</th></tr>
          </thead>
          <tbody>
            {rows.map(({ p, x, r }) => (
              <tr key={p + x} className="border-t border-[var(--line)] text-[var(--fg)]">
                <td className="px-3 py-1.5">{p}</td><td title={CF_VARIANTS[x]}>{x}</td><td className="mono whitespace-nowrap">{r ? u0(r.mean) : "–"}</td><td>{r ? `${r.known} von ${r.starts}` : "–"}</td>
                <td>{r ? `${r.req1} / ${r.req2} / ${r.req3}` : "–"}</td><td>{r?.lostAfterFirst ?? "–"}</td><td>{r?.alive ?? "–"}</td>
                <td className="mono whitespace-nowrap">{r ? buf(r.buf1Med, r.buf1Min) : "–"}</td><td className="mono whitespace-nowrap pr-3">{r ? buf(r.buf2Med, r.buf2Min) : "–"}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="text-[12px] text-[var(--fg-dim)]">Restpuffer = Abstand zur Max-Loss-Grenze direkt nach der Auszahlung (Median, in Klammern der kleinste Wert). Bericht: docs/LUCID_CASHFLOW_RESULTS.md · Lauf {run.runId}.</p>
    </div>
  );
}

/** Gruppierte Säulen (höchstens 2 Reihen, feste Farbe je Reihe, Legende, Wert über jeder Säule, Hover-Titel). */
function GroupBars({ groups, series }: { groups: string[]; series: { name: string; color: string; values: number[] }[] }) {
  const W = 720, H = 200, L = 8, R = 8, T = 18, B = 22;
  const max = Math.max(1, ...series.flatMap((s) => s.values));
  const gw = (W - L - R) / groups.length, bw = Math.min(56, (gw - 24) / series.length);
  const y = (v: number) => T + (1 - v / max) * (H - T - B);
  return (
    <div>
      <svg viewBox={`0 0 ${W} ${H}`} className="w-full" role="img" aria-label={series.map((s) => s.name).join(" und ") + " je Horizont"}>
        <line x1={L} x2={W - R} y1={H - B} y2={H - B} stroke="#6b8399" strokeWidth={1} />
        {groups.map((g, gi) => {
          const x0 = L + gi * gw + (gw - series.length * bw - (series.length - 1) * 2) / 2;
          return (
            <g key={g}>
              {series.map((s, si) => {
                const v = s.values[gi] ?? 0, x = x0 + si * (bw + 2), top = y(v), h = Math.max(0, H - B - top);
                return (
                  <g key={s.name}>
                    <title>{`${s.name}, ${g}: ${usd(v)}`}</title>
                    <path d={h > 4 ? `M${x},${H - B} V${top + 4} Q${x},${top} ${x + 4},${top} H${x + bw - 4} Q${x + bw},${top} ${x + bw},${top + 4} V${H - B} Z` : `M${x},${H - B} V${top} H${x + bw} V${H - B} Z`} fill={s.color} />
                    <text x={x + bw / 2} y={top - 4} textAnchor="middle" fontSize={10} fill="#eefcf6">{Math.round(v).toLocaleString("de-DE")}</text>
                  </g>
                );
              })}
              <text x={L + gi * gw + gw / 2} y={H - 6} textAnchor="middle" fontSize={11} fill="#a9c3cf">{g}</text>
            </g>
          );
        })}
      </svg>
      <div className="mt-1 flex gap-4 text-[12px] text-[var(--fg-dim)]">
        {series.map((s) => <span key={s.name} className="inline-flex items-center gap-1"><span className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: s.color }} />{s.name} (USD je Konto)</span>)}
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Kontrollzentrale
const CHECK_CLS: Record<CheckState, string> = {
  ok: "border-[#3cf0a0] text-[#3cf0a0]", warn: "border-[#f0c35a] text-[#f0c35a]", bad: "border-[#f0566a] text-[#f0566a]", info: "border-[var(--line)] text-[var(--fg-dim)]",
};
/** 18 Punkte, serverseitig geprüft. Jede Zeile: Zeichen + Wort (nie nur Farbe), Wert, bei Bedarf die konkrete Handlung. Keine Knöpfe – bedient wird in ATAS. */
function ControlCenter({ c }: { c: DemoControl }) {
  const s = checkSummary(c.checks);
  const tone: Tone = c.overall === "ok" ? "ok" : c.overall === "warn" ? "warn" : "stop";
  return (
    <section className={cn("rounded-xl border-2 bg-[var(--panel)] p-5", TONE[tone])} data-testid="control-center">
      <div className="flex flex-wrap items-baseline gap-3">
        <div className="text-[13px] font-semibold tracking-wide">KONTROLLZENTRALE</div>
        <div className="text-2xl font-semibold text-[var(--fg)]" data-testid="control-headline">{c.headline}</div>
        <div className="ml-auto text-[12px] text-[var(--fg-dim)]">{s.ok} ok · {s.warn} prüfen · {s.bad} fehlt</div>
      </div>
      <div className="mt-2 text-[15px] text-[var(--fg)]" data-testid="no-entry">Warum gerade kein Einstieg: {c.noEntryReason}</div>
      {s.first?.hint && <div className="mt-2 rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2 text-[14px] text-[var(--fg)]"><b>Nächster Schritt:</b> {s.first.hint}</div>}
      <table className="mt-3 w-full text-[13px]">
        <tbody>
          {c.checks.map((x) => (
            <tr key={x.key} className="border-t border-[var(--line)] align-top" data-testid={`check-${x.key}`} data-state={x.state}>
              <td className="w-[92px] py-1.5"><span className={cn("inline-flex min-w-[84px] items-center gap-1 rounded border px-1.5 text-[11px] font-semibold", CHECK_CLS[x.state])}>{CHECK_MARK[x.state].sym} {CHECK_MARK[x.state].word}</span></td>
              <td className="w-[230px] py-1.5 font-semibold text-[var(--fg)]">{x.label}</td>
              <td className="py-1.5 text-[var(--fg)]">{x.value}{x.hint && x.state !== "ok" ? <div className="mt-0.5 text-[12px] text-[#f0c35a]">→ {x.hint}</div> : null}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="mt-2 text-[11px] text-[var(--fg-dim)]">Tick-Ordner: <span className="mono">{c.ticksRoot}</span> ({c.ticksRootSource}) · Scharfschalten, Stoppen und Glattstellen nur in ATAS.</div>
    </section>
  );
}

// ------------------------------------------------------------------ Weg zur ersten Lucid-Evaluation (Gate T)
const GATE_CLS: Record<GateState, string> = { ok: "border-[#3cf0a0] text-[#3cf0a0]", offen: "border-[var(--line)] text-[var(--fg-dim)]", verletzt: "border-[#f0566a] text-[#f0566a]" };
/** Nur lesen. Schwellen vorregistriert; „bestanden“ schaltet nichts frei – die Freigabe eines Eval-Kontos trifft der Nutzer. */
function GateT({ g }: { g: PropGateStatus }) {
  const p = gateProgress(g);
  const tone: Tone = g.overall === "bestanden" ? "ok" : g.overall === "verletzt" ? "stop" : "wait";
  return (
    <section className={cn("rounded-xl border-2 bg-[var(--panel)] p-5", TONE[tone])} data-testid="gate-t" data-state={g.overall}>
      <div className="flex flex-wrap items-baseline gap-3">
        <div className="text-[13px] font-semibold tracking-wide">WEG ZUR ERSTEN LUCID-EVALUATION · GATE T</div>
        <div className="text-xl font-semibold text-[var(--fg)]">{g.headline}</div>
        <div className="ml-auto text-[12px] text-[var(--fg-dim)]">{p.ok} / {p.total} erfüllt · Forward ab {g.forwardStart}</div>
      </div>
      <table className="mt-3 w-full text-[13px]">
        <tbody>
          {g.checks.map((x) => (
            <tr key={x.key} className="border-t border-[var(--line)] align-top" data-testid={`gate-${x.key}`} data-state={x.state}>
              <td className="w-[104px] py-1.5"><span className={cn("inline-flex min-w-[96px] items-center gap-1 rounded border px-1.5 text-[11px] font-semibold", GATE_CLS[x.state])}>{GATE_MARK[x.state].sym} {GATE_MARK[x.state].word}</span></td>
              <td className="w-[260px] py-1.5 font-semibold text-[var(--fg)]">{x.key} · {x.label}</td>
              <td className="py-1.5 text-[var(--fg)]">{x.value}<div className="text-[12px] text-[var(--fg-dim)]">{x.rule}</div>
                {x.state === "verletzt" && x.details.length > 0 && <ul className="mt-0.5 list-disc pl-4 text-[12px] text-[#f0566a]">{x.details.slice(0, 5).map((d) => <li key={d}>{d}</li>)}</ul>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="mt-2 text-[11px] text-[var(--fg-dim)]">{g.note} Danach folgen Gate R (Konto-Wächter) und Gate S (Statistik ≥ 40 Handelstage).</div>
    </section>
  );
}

// ------------------------------------------------------------------ kleine Bausteine
function Box({ title, children }: { title?: string; children: React.ReactNode }) {
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-4">
      {title && <h3 className="mb-2 text-[14px] font-semibold text-[var(--fg)]">{title}</h3>}
      {children}
    </section>
  );
}
function Fact({ label, value, sub, cls, testid }: { label: string; value: string; sub?: string; cls?: string; testid?: string }) {
  return (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--bg-2)] px-4 py-3" data-testid={testid}>
      <div className="text-[12px] text-[var(--fg-dim)]">{label}</div>
      <div className={cn("mt-0.5 text-[16px] font-semibold", cls ?? "text-[var(--fg)]")}>{value}</div>
      {sub && <div className="mt-0.5 text-[12px] text-[var(--fg-dim)]">{sub}</div>}
    </div>
  );
}
function Back({ onBack }: { onBack: () => void }) {
  return <button onClick={onBack} className="rounded border border-[var(--line)] px-2 py-1 text-[13px] text-[var(--fg)]">← Journal</button>;
}
