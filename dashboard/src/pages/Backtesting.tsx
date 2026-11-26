// Hauptbereich „Backtesting“ – genau drei Ansichten:
//   Backtest   – einen Lauf starten (Strategie, Daten, Zeitraum; beim London+New-York-Lauf zusätzlich die Sessions).
//   Ergebnisse – gespeicherte Läufe (Berichte und Session-Läufe), Bericht mit Kennzahlen und Journal, Vergleich.
//   Replay     – einen Handelstag abspielen (auch ohne Backtest) oder einen gespeicherten Trade nachvollziehen.
// Die Expertenansicht (Holdout, klassische Läufe) gehört zu „Ergebnisse“. Alte Direktlinks schreibt lib/backtestingNav um.
// Simulation-only: keine Orders, keine Broker-Anbindung.
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useSearchParams } from "react-router";
import { cn } from "@/lib/utils";
import { backtestApi, type DataSourceDef, type InstrumentDef } from "@/lib/backtestApi";
import {
  backtestingApi, day, dt, money, num, pct,
  type BacktestingPreview, type BacktestingStartRequest, type CompareResult, type ReportRun, type ReportSummary, type StrategyDef,
} from "@/lib/backtestingApi";
import { checkCounts, groupChecks, isHoldout, paramSummary, plannedText, previewFacts, startDecision, testedPeriod, type CheckGroup } from "@/lib/backtestingStart";
import { captureReportScroll } from "@/lib/reportState";
import { MAIN_VIEWS, dePeriod, mainOf, normalizeBacktestingParams, replayLink, reportLink, type MainView, type SessionChoice, type View } from "@/lib/backtestingNav";
import type { ChartKind } from "@/lib/sessionReplay";
import { sessionsApi, type SessionPlan, type SessionRunIndexEntry, type SessionRunResult } from "@/lib/sessionsApi";
import { tickReplayApi } from "@/lib/tickReplayApi";
import { ReportView, StatusChip, stepLabel } from "@/components/backtesting/ReportView";
import { LineChart } from "@/components/backtesting/charts";
import { SessionsReplay } from "@/components/chartreplay/SessionsReplay";
import { SavedRunChart } from "@/components/chartreplay/SavedRunChart";
import { ServiceDown, isOffline } from "@/components/chartreplay/replayParts";
import { SessionPlanTable, SessionRunReport } from "@/components/sessions/SessionsBacktest";
import { Research } from "./Research";
import { MTF_STRATEGY_ID, MtfReportPage, MtfReplayPage, MtfStart } from "@/components/mtf/MtfBacktest";
import { mtfApi, type MtfRunIndexEntry } from "@/lib/mtfApi";

const isTerminal = (s: string) => s === "Completed" || s === "Failed" || s === "Cancelled";
const LAST_REPLAY_KEY = "backtesting:lastReplay";
const readLs = (k: string) => { try { return localStorage.getItem(k); } catch { return null; } };
const writeLs = (k: string, v: string) => { try { localStorage.setItem(k, v); } catch { /* ohne Speicher weiter */ } };
const SESSIONS_SOURCE = "sessions:london-newyork";
const SESSION_CHOICES: SessionChoice[] = ["london", "newyork", "both"];
const CHART_KINDS: ChartKind[] = ["1m", "5m", "range"];
type Patch = (kv: Record<string, string | null>, replace?: boolean) => void;

export function Backtesting({ defaultView = "backtest" }: { defaultView?: View }) {
  const [params, setParams] = useSearchParams();
  const norm = useMemo(() => normalizeBacktestingParams(params, defaultView), [params, defaultView]);
  // Alte Direktlinks (Chart & Replay, London + New York, Alle Läufe …) landen an ihrem neuen Ort – ohne neuen Verlaufseintrag.
  useEffect(() => { if (norm.changed) setParams(norm.params, { replace: true }); }, [norm]); // eslint-disable-line react-hooks/exhaustive-deps
  const view = norm.view;
  const q = norm.params;
  const go = useCallback((next: View, kv: Record<string, string | null> = {}) => {
    const p = new URLSearchParams({ view: next });
    for (const [k, v] of Object.entries(kv)) if (v != null && v !== "") p.set(k, v);
    setParams(p);
  }, [setParams]);
  const patch: Patch = useCallback((kv, replace = true) => {
    const p = new URLSearchParams(q);
    for (const [k, v] of Object.entries(kv)) { if (v == null || v === "") p.delete(k); else p.set(k, v); }
    setParams(p, { replace });
  }, [q, setParams]);
  // Freies Replay merken: der Tab „Replay“ führt zum zuletzt gespielten Tag zurück.
  const qs = q.toString();
  useEffect(() => {
    if (view === "replay" && !q.get("run") && !q.get("srun")) writeLs(LAST_REPLAY_KEY, JSON.stringify({ day: q.get("day"), sess: q.get("sess"), chart: q.get("chart") }));
  }, [view, qs]); // eslint-disable-line react-hooks/exhaustive-deps
  const openTab = (v: MainView) => {
    if (v === "replay") {
      let last: { day?: string | null; sess?: string | null; chart?: string | null } = {};
      try { last = JSON.parse(readLs(LAST_REPLAY_KEY) ?? "{}") ?? {}; } catch { /* leer */ }
      go("replay", { day: last.day ?? null, sess: last.sess ?? null, chart: last.chart ?? null });
      return;
    }
    go(v);
  };
  const active = mainOf(view);
  return (
    <div className="flex h-full min-h-0 flex-col">
      <div className="flex-shrink-0 border-b border-[var(--line)] bg-[var(--bg-2)] px-4 py-2">
        <nav role="tablist" aria-label="Backtesting" className="flex gap-1" data-testid="bt-main-nav">
          {MAIN_VIEWS.map((v) => (
            <button key={v.key} role="tab" aria-selected={active === v.key} data-testid={`bt-tab-${v.key}`} onClick={() => openTab(v.key)}
              className={cn("h-9 rounded-md px-5 text-[14px] transition-colors duration-150 motion-reduce:transition-none",
                active === v.key ? "bg-grad-brand font-semibold text-[var(--bg)]" : "text-[var(--fg-dim)] hover:bg-[var(--panel)] hover:text-[var(--fg)]")}>
              {v.label}
            </button>
          ))}
        </nav>
      </div>
      <div className="flex-1 min-h-0 overflow-y-auto">
        <div key={active} className="fade-in p-4">
          {view === "backtest" && (q.get("data") === "mtf"
            ? <MtfStart onStarted={(id) => go("results", { mrun: id })} onLeave={() => patch({ data: null })} />
            : <BacktestView sessions={q.get("data") === "sessions"} onSessions={(on) => patch({ data: on ? "sessions" : null })} onMtf={() => patch({ data: "mtf" })} />)}
          {view === "results" && <ResultsView q={q} go={go} patch={patch} />}
          {view === "research" && (
            <div className="space-y-3">
              <BackBar onBack={() => go("results")} label="← Alle Ergebnisse" title="Expertenansicht · Holdout und klassische Läufe" />
              <div className="-mx-4"><Research /></div>
            </div>
          )}
          {view === "replay" && <ReplayView q={q} patch={patch} />}
        </div>
      </div>
    </div>
  );
}

function BackBar({ onBack, label, title, children }: { onBack: () => void; label: string; title: React.ReactNode; children?: React.ReactNode }) {
  return (
    <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="context-bar">
      <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]" data-testid="context-back">{label}</button>
      <span className="text-[14px] font-semibold text-[var(--fg)]" data-testid="context-title">{title}</span>
      {children && <span className="ml-auto flex flex-wrap items-center gap-2">{children}</span>}
    </div>
  );
}

// =============================================================================================
// Replay
// =============================================================================================

function ReplayView({ q, patch }: { q: URLSearchParams; patch: Patch }) {
  const navigate = useNavigate();
  const run = q.get("run"), srun = q.get("srun"), mrun = q.get("mrun");
  const tradeRaw = q.get("trade");
  const trade = tradeRaw != null && /^\d+$/.test(tradeRaw) ? Number(tradeRaw) : null;
  if (mrun) {
    // Multi-Timeframe-Lauf: Trade-Rewind aus der gespeicherten Entscheidungsspur (Server wiederholt den Lauf, rechnet nichts neu).
    return <MtfReplayPage key={mrun} runId={mrun} trade={trade} onTrade={(t) => patch({ trade: String(t) })}
      onBack={() => navigate(reportLink("mrun", mrun, trade))} />;
  }
  if (run) {
    // Bericht (OHLC- bzw. Tick-Bar-Lauf): Kerze für Kerze in der eigenen Auflösung des Berichts.
    return <SavedRunChart key={run} runId={run} initialTrade={trade} onSelectTrade={(t) => patch({ trade: String(t) })}
      onBack={() => navigate(reportLink("run", run, trade))} />;
  }
  const sessRaw = q.get("sess") as SessionChoice | null;
  const chartRaw = q.get("chart") as ChartKind | null;
  return (
    <SessionsReplay runId={srun} day={q.get("day")} trade={trade}
      sess={sessRaw && SESSION_CHOICES.includes(sessRaw) ? sessRaw : "both"}
      chart={chartRaw && CHART_KINDS.includes(chartRaw) ? chartRaw : "5m"}
      onParams={(kv) => patch(kv)}
      context={srun ? { onBack: () => navigate(reportLink("srun", srun, trade)) } : null} />
  );
}

// =============================================================================================
// Ergebnisse
// =============================================================================================

function ResultsView({ q, go, patch }: { q: URLSearchParams; go: (v: View, kv?: Record<string, string | null>) => void; patch: Patch }) {
  const navigate = useNavigate();
  const run = q.get("run"), srun = q.get("srun"), mrun = q.get("mrun"), compare = q.get("compare");
  const tradeRaw = q.get("trade");
  const trade = tradeRaw != null && /^\d+$/.test(tradeRaw) ? Number(tradeRaw) : null;
  const back = () => go("results");
  if (compare) return <CompareView ids={compare.split(",").filter(Boolean)} onIds={(ids) => patch({ compare: ids.join(",") || null })} onBack={back} />;
  if (run) return (
    <ReportPage key={run} runId={run} trade={trade} onBack={back}
      onReplay={(t) => { captureReportScroll(`run:${run}`, t ?? null); if (t != null) patch({ trade: String(t) }); navigate(replayLink("run", run, { trade: t ?? null })); }}
      onHoldout={() => go("research", { run })} />
  );
  if (srun) return (
    <SessionReportPage key={srun} runId={srun} trade={trade} onBack={back}
      onReplay={(d, t) => { captureReportScroll(`srun:${srun}`, t ?? null); if (t != null) patch({ trade: String(t) }); navigate(replayLink("srun", srun, { trade: t ?? null, day: d ?? null })); }} />
  );
  if (mrun) return (
    <MtfReportPage key={mrun} runId={mrun} trade={trade} onBack={back}
      onReplay={(t) => { patch({ trade: String(t) }); navigate(replayLink("mrun", mrun, { trade: t })); }} />
  );
  return (
    <ResultsList onOpen={(r) => (r.kind === "session" ? go("results", { srun: r.id }) : r.kind === "mtf" ? go("results", { mrun: r.id }) : r.classic ? go("research", { run: r.id }) : go("results", { run: r.id }))}
      onCompare={(ids) => go("results", { compare: ids.join(",") })} />
  );
}

interface ResultRow {
  kind: "report" | "session" | "mtf"; id: string; created: string; period: string; strategy: string; instrument: string; instrumentNote?: string | null;
  sessions: string; net: number | null; status: string; classic: boolean; comparable: boolean; jobId?: string | null; steps?: string;
}

function ResultsList({ onOpen, onCompare }: { onOpen: (r: ResultRow) => void; onCompare: (ids: string[]) => void }) {
  const reports = useReports();
  const [sruns, setSruns] = useState<SessionRunIndexEntry[] | null>(null);
  const [sErr, setSErr] = useState<string | null>(null);
  const [mruns, setMruns] = useState<MtfRunIndexEntry[]>([]);
  useEffect(() => { mtfApi.runs().then(setMruns).catch(() => setMruns([])); }, []);
  const [sel, setSel] = useState<string[]>([]);
  const [progress, setProgress] = useState<Record<string, number | null>>({});
  const loadSessions = useCallback(() => sessionsApi.runs().then((l) => { setSruns(l); setSErr(null); }).catch((e) => setSErr(String(e?.message ?? e))), []);
  useEffect(() => { loadSessions(); }, [loadSessions]);
  const running = (reports.list ?? []).filter((r) => !isTerminal(r.status));
  const runningKey = running.map((r) => r.runId).join(",");
  // Liste nachladen: schnell, solange ein Auftrag läuft; sonst ruhig.
  useEffect(() => { const h = window.setInterval(reports.load, running.length > 0 ? 2000 : 15000); return () => clearInterval(h); }, [reports.load, running.length]);
  useEffect(() => {
    if (running.length === 0) return;
    let stop = false;
    const poll = () => Promise.all(running.filter((r) => r.jobId).map((r) => backtestingApi.job(r.jobId!).then((j) => [r.runId, j?.progress ?? null] as const).catch(() => [r.runId, null] as const)))
      .then((xs) => { if (!stop) setProgress(Object.fromEntries(xs)); });
    poll();
    const h = window.setInterval(poll, 1200);
    return () => { stop = true; clearInterval(h); };
  }, [runningKey]); // eslint-disable-line react-hooks/exhaustive-deps

  const rows: ResultRow[] = useMemo(() => {
    const out: ResultRow[] = [];
    for (const r of reports.list ?? []) out.push({
      kind: "report", id: r.runId, created: r.createdUtc, period: testedPeriod(r.fromUtc, r.toUtc, r.dataFrom, r.dataTo), strategy: r.strategyName,
      instrument: r.symbol, instrumentNote: r.instrumentNote, sessions: "–", net: fig(r, "net"), status: r.status, classic: r.profile !== "full",
      comparable: r.profile === "full" && r.status === "Completed", jobId: r.jobId, steps: `${r.stepsDone}/${r.stepsTotal}`,
    });
    for (const s of sruns ?? []) out.push({
      kind: "session", id: s.runId, created: s.createdUtc, period: dePeriod(s.from, s.to), strategy: s.strategyName, instrument: s.symbol ?? "–",
      sessions: s.sessions?.length ? s.sessions.join(" + ") : "London + New York", net: s.netPnL, status: s.status, classic: false, comparable: false,
    });
    for (const m of mruns) out.push({
      kind: "mtf", id: m.runId, created: m.createdUtc, period: m.dataset === "synthetic" ? "synthetisch" : "Aufnahme", strategy: `${m.strategy} · ${m.runKind}`,
      instrument: "–", sessions: "Multi-Timeframe", net: m.status === "Completed" ? m.netPnL : null, status: m.status, classic: false, comparable: false,
    });
    return out.sort((a, b) => b.created.localeCompare(a.created));
  }, [reports.list, sruns, mruns]);

  const offline = (!!reports.err && isOffline(reports.err)) && (!sErr || isOffline(sErr));
  if (offline) return <ServiceDown detail={reports.err ?? ""} onRetry={() => { reports.load(); loadSessions(); }} />;
  const loading = reports.list == null && !reports.err;
  const toggle = (id: string, on: boolean) => setSel((s) => (on ? [...s, id] : s.filter((x) => x !== id)));
  return (
    <section className="space-y-2" data-testid="results-list">
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-[14px] font-semibold text-[var(--fg)]">Gespeicherte Läufe{rows.length ? ` · ${rows.length}` : ""}</h2>
        <button disabled={sel.length < 2} onClick={() => onCompare(sel)} data-testid="compare-selected"
          title={sel.length < 2 ? "Zwei fertige Berichte ankreuzen" : undefined}
          className="ml-auto h-9 rounded-md bg-grad-brand px-4 text-[13px] font-semibold text-[var(--bg)] disabled:opacity-40">
          Vergleichen{sel.length ? ` (${sel.length})` : ""}
        </button>
      </div>
      {(reports.err && !isOffline(reports.err)) && <p className="text-[12px] text-[var(--gold)]">Berichte konnten nicht geladen werden: {reports.err}</p>}
      {sErr && !isOffline(sErr) && <p className="text-[12px] text-[var(--gold)]">Session-Läufe konnten nicht geladen werden: {sErr}</p>}
      {loading ? <p className="text-[12px] text-[var(--fg-dim)]">Lade …</p> : rows.length === 0 ? (
        <div className="rounded-lg border border-[var(--line-2)] bg-[var(--panel)] p-4 text-[13px] text-[var(--fg)]">Noch keine gespeicherten Läufe. Starte einen unter „Backtest“.</div>
      ) : (
        <div className="overflow-x-auto rounded-lg border border-[var(--line)] bg-[var(--panel)]">
          <table className="w-full text-[12px]">
            <thead>
              <tr className="text-left text-[11px] text-[var(--fg-faint)]">
                {["", "Datum", "Strategie", "Instrument", "Sessions", "Netto", "Status"].map((h, i) => <th key={i} className="px-3 py-2 font-normal">{h}</th>)}
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => {
                const live = r.kind === "report" && !isTerminal(r.status);
                const pr = progress[r.id];
                return (
                  <tr key={r.kind + r.id} tabIndex={0} role="button" onClick={() => onOpen(r)} onKeyDown={(e) => e.key === "Enter" && onOpen(r)} data-testid={`result-${r.id}`}
                    className="cursor-pointer border-t border-[var(--line)] transition-colors duration-150 hover:bg-[var(--bg-2)] focus:bg-[var(--bg-2)] focus:outline-none motion-reduce:transition-none">
                    <td className="w-8 px-3" onClick={(e) => e.stopPropagation()}>
                      {r.comparable && <input type="checkbox" aria-label={`${r.strategy} ${r.period} zum Vergleich auswählen`} checked={sel.includes(r.id)} onChange={(e) => toggle(r.id, e.target.checked)} />}
                    </td>
                    <td className="whitespace-nowrap px-3 py-2">
                      <div className="mono font-semibold text-[var(--fg)]">{r.period}</div>
                      <div className="mono text-[10px] text-[var(--fg-faint)]" title={r.id}>erstellt {dt(r.created)}</div>
                    </td>
                    <td className="px-3 text-[var(--fg)]">{r.strategy}{r.classic && <span className="ml-1 text-[11px] text-[var(--fg-faint)]">(klassisch)</span>}</td>
                    <td className={cn("px-3", r.instrumentNote ? "font-medium text-[var(--red)]" : "text-[var(--fg)]")} title={r.instrumentNote ?? undefined}>{r.instrument}{r.instrumentNote ? " ⚠" : ""}</td>
                    <td className="whitespace-nowrap px-3 text-[var(--fg)]">{r.sessions}</td>
                    <td className={cn("mono px-3", r.net == null ? "text-[var(--fg-faint)]" : r.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{money(r.net)}</td>
                    <td className="px-3" onClick={(e) => live && e.stopPropagation()}>
                      {live ? (
                        <div className="flex items-center gap-2">
                          <div className="h-1.5 w-24 rounded bg-[var(--panel-3)]" role="progressbar" aria-label="Fortschritt" aria-valuemin={0} aria-valuemax={100} aria-valuenow={pr != null ? Math.round(pr * 100) : undefined}>
                            <div className="h-1.5 rounded bg-grad-brand" style={{ width: `${Math.round((pr ?? 0) * 100)}%` }} />
                          </div>
                          <span className="mono text-[10px] text-[var(--cyan)]">{pr != null ? `${Math.round(pr * 100)} %` : r.steps}</span>
                          <button onClick={() => backtestingApi.cancel(r.id).catch(() => {}).then(reports.load)} className="rounded bg-[var(--red)] px-2 py-0.5 text-[11px] font-medium text-black">Abbrechen</button>
                        </div>
                      ) : <StatusChip status={r.status} />}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

function ReportPage({ runId, trade, onBack, onReplay, onHoldout }: {
  runId: string; trade: number | null; onBack: () => void; onReplay: (trade?: number) => void; onHoldout: () => void;
}) {
  const [run, setRun] = useState<ReportRun | null>(null);
  const [summary, setSummary] = useState<ReportSummary | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [retry, setRetry] = useState(0);
  const pollRef = useRef<number | null>(null);
  useEffect(() => {
    let stop = false;
    setErr(null);
    const tick = async () => {
      try {
        const res = await backtestingApi.report(runId);
        if (stop) return;
        if (!res.ok || !res.run) { setErr(res.error ?? "Bericht nicht gefunden."); return; }
        setRun(res.run);
        if (!isTerminal(res.run.status)) pollRef.current = window.setTimeout(tick, 900);
      } catch (e: any) { if (!stop) { setErr(String(e?.message ?? e)); pollRef.current = window.setTimeout(tick, 4000); } }
    };
    tick();
    backtestingApi.reports().then((l) => !stop && setSummary(l.find((r) => r.runId === runId) ?? null)).catch(() => {});
    return () => { stop = true; if (pollRef.current) clearTimeout(pollRef.current); };
  }, [runId, retry]);
  if (!run && err) return isOffline(err) ? <ServiceDown detail={err} onRetry={() => setRetry((x) => x + 1)} /> : (
    <div className="space-y-3"><BackBar onBack={onBack} label="← Alle Ergebnisse" title="Bericht nicht gefunden" /><p className="text-[12px] text-[var(--fg-dim)]">{err}</p></div>
  );
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Bericht …</p>;
  const cfg = run.config?.run;
  const prov = run.report?.provenance;
  const name = prov?.strategyName ?? summary?.strategyName ?? cfg?.strategy ?? "–";
  const symbol = prov?.symbol ?? cfg?.symbol ?? summary?.symbol ?? "–";
  const live = !isTerminal(run.status);
  const nTrades = run.report?.trades?.trades?.length ?? 0;
  return (
    <section className="space-y-3" data-testid="report-page" data-run={run.runId}>
      <BackBar onBack={onBack} label="← Alle Ergebnisse" title={name}>
        <StatusChip status={run.status} />
        {live && <button onClick={() => backtestingApi.cancel(run.runId).catch(() => {})} className="rounded bg-[var(--red)] px-2 py-0.5 text-[11px] font-medium text-black">Abbrechen</button>}
        {!live && nTrades > 0 && (
          <button onClick={() => onReplay()} data-testid="open-trades-chart" className="h-8 rounded-md bg-grad-brand px-3 text-[12px] font-semibold text-[var(--bg)]">Im Replay ansehen</button>
        )}
      </BackBar>
      {live && <p className="text-[12px] text-[var(--cyan)]">Läuft · {run.steps.filter((s) => !["Pending", "Running"].includes(s.status)).length}/{run.steps.length} Abschnitte fertig</p>}
      {run.statusReason && <p className="text-[12px] text-[var(--fg-dim)]">{run.statusReason}</p>}
      {summary?.instrumentNote ? <p className="text-[12px] text-[var(--red)]">{summary.instrumentNote}</p>
        : prov?.instrumentCheck ? <p className="text-[11px] text-[var(--fg-dim)]">Instrument: {prov.instrumentCheck}{prov.costModel ? ` · Punktwert ${money(prov.costModel.pointValue)} ${prov.costModel.currency} · Tickwert ${money(prov.costModel.tickValue)}` : ""}</p>
        : null}
      <details className="text-[11px] text-[var(--fg-faint)]">
        <summary className="cursor-pointer select-none">Technische Details</summary>
        <div className="mt-1 space-y-1">
          <div>Auftrag <span className="mono">{run.runId}</span> · gestartet {dt(run.createdUtc)} UTC{run.completedUtc ? ` · beendet ${dt(run.completedUtc)} UTC` : ""}
            {cfg && <> · Parameter {Object.entries(cfg.params ?? {}).map(([k, v]) => `${k}=${v}`).join(", ") || "—"} · Datensatz {cfg.dataSourceId}</>}</div>
          {!summary?.instrumentNote && !prov?.instrumentCheck && prov && <div>Instrument {prov.symbol}: Prüfung gegen den Datensatz ist in diesem älteren Bericht nicht hinterlegt.</div>}
          <div className="flex flex-wrap gap-1">
            {run.steps.map((s) => (
              <a key={s.key} href={`#sec-${s.key}`} className="flex items-center gap-1 rounded border border-[var(--line)] px-1.5 py-0.5 text-[10px] text-[var(--fg-dim)]" title={s.reason ?? ""}>
                {s.key === "oos" ? "06 Walk-forward-Testdaten" : s.key === "holdout" ? "Holdout (unbenutzt)" : stepLabel(s).split(" ").slice(0, 2).join(" ")} <StatusChip status={s.status} stepKey={s.key} />
              </a>
            ))}
          </div>
        </div>
      </details>
      <ReportView run={run} selectedTrade={trade} onOpenHoldout={onHoldout} onOpenChart={(t) => onReplay(t)} uiKey={`run:${run.runId}`}
        head={{ strategy: name, instrument: symbol, period: testedPeriod(cfg?.fromUtc, cfg?.toUtc, run.dataFrom ?? prov?.dataFrom, run.dataTo ?? prov?.dataTo) }} />
    </section>
  );
}

function SessionReportPage({ runId, trade, onBack, onReplay }: {
  runId: string; trade: number | null; onBack: () => void; onReplay: (day?: string, trade?: number) => void;
}) {
  const [run, setRun] = useState<SessionRunResult | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [retry, setRetry] = useState(0);
  useEffect(() => {
    const ac = new AbortController();
    setErr(null);
    sessionsApi.get(runId, ac.signal).then(setRun).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId, retry]);
  if (!run && err) return isOffline(err) ? <ServiceDown detail={err} onRetry={() => setRetry((x) => x + 1)} /> : (
    <div className="space-y-3"><BackBar onBack={onBack} label="← Alle Ergebnisse" title="Lauf nicht gefunden" /><p className="text-[12px] text-[var(--fg-dim)]">{err}</p></div>
  );
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Lauf …</p>;
  const sessions = [...new Set(run.segments.map((s) => s.label))].join(" + ") || "London + New York";
  return (
    <section className="space-y-3" data-testid="session-report-page" data-run={run.runId}>
      <BackBar onBack={onBack} label="← Alle Ergebnisse" title={<>{run.strategyName} · {run.symbol} · {dePeriod(run.request.from, run.request.to)} · {sessions}</>}>
        <StatusChip status={run.status} />
        {run.trades.length > 0 && <button onClick={() => onReplay()} data-testid="open-trades-chart" className="h-8 rounded-md bg-grad-brand px-3 text-[12px] font-semibold text-[var(--bg)]">Im Replay ansehen</button>}
      </BackBar>
      <SessionRunReport run={run} selectedTrade={trade} onOpenChart={(d, t) => onReplay(d, t)} uiKey={`srun:${run.runId}`} />
    </section>
  );
}

// =============================================================================================
// Backtest (Lauf starten)
// =============================================================================================

const intOrNull = (s: string) => { const v = parseInt(s, 10); return Number.isFinite(v) && s.trim() !== "" ? v : null; };
const numOrNull = (s: string) => { const v = parseFloat(s); return Number.isFinite(v) && s.trim() !== "" ? v : null; };

interface Form {
  strategy: string; params: Record<string, string>; symbol: string; dataSourceId: string; timeframeMinutes: number; fromUtc: string; toUtc: string;
  quantity: number; initialBalance: number; stopLossTicks: string; takeProfitTicks: string; slippageTicks: string; feePerSide: string; applyFees: boolean;
  holdoutShare: number; trainSessions: number; testSessions: number; seed: number; simulationIterations: number; minTrades: number; minTrainTrades: number;
  selectionMetric: string;
}

const DEFAULT_FORM: Form = {
  strategy: "movingaverage", params: { FastPeriod: "9", SlowPeriod: "21" }, symbol: "MES", dataSourceId: "", timeframeMinutes: 5,
  fromUtc: "2026-05-01T00:00", toUtc: "2026-06-12T00:00", quantity: 1, initialBalance: 10000, stopLossTicks: "", takeProfitTicks: "", slippageTicks: "",
  feePerSide: "", applyFees: true, holdoutShare: 0.2, trainSessions: 20, testSessions: 5, seed: 20261119, simulationIterations: 5000, minTrades: 30,
  minTrainTrades: 5, selectionMetric: "netprofit",
};

function toRequest(f: Form): BacktestingStartRequest {
  return {
    strategy: f.strategy, params: f.params, symbol: f.symbol, dataSourceId: f.dataSourceId, path: null, timeframeMinutes: f.timeframeMinutes,
    fromUtc: f.fromUtc.trim() ? `${f.fromUtc}:00Z` : null, toUtc: f.toUtc.trim() ? `${f.toUtc}:00Z` : null, maxRows: null,
    quantity: f.quantity, initialBalance: f.initialBalance, stopLossTicks: intOrNull(f.stopLossTicks), takeProfitTicks: intOrNull(f.takeProfitTicks),
    slippageTicks: numOrNull(f.slippageTicks), feePerSideOverride: numOrNull(f.feePerSide), applyFees: f.applyFees,
    holdoutShare: f.holdoutShare, trainSessions: f.trainSessions, testSessions: f.testSessions, seed: f.seed, simulationIterations: f.simulationIterations,
    minTrades: f.minTrades, minTrainTrades: f.minTrainTrades, selectionMetric: f.selectionMetric, benchmarkId: null, isDemo: false,
  };
}

/** Einstellungen des London+New-York-Laufs (bestehende Tick-Engine, DeltaFlow) – nur was dieser Lauf tatsächlich unterstützt. */
interface SessionForm { from: string; to: string; tpb: number; thr: number; bal: number; mdl: string; closeOut: number; fees: boolean; }

function BacktestView({ sessions, onSessions, onMtf }: { sessions: boolean; onSessions: (on: boolean) => void; onMtf: () => void }) {
  const navigate = useNavigate();
  const [strategies, setStrategies] = useState<StrategyDef[]>([]);
  const [sources, setSources] = useState<DataSourceDef[]>([]);
  const [instruments, setInstruments] = useState<InstrumentDef[]>([]);
  const [loadErr, setLoadErr] = useState<string | null>(null);
  const [retry, setRetry] = useState(0);
  const [form, setForm] = useState<Form>(DEFAULT_FORM);
  const [advanced, setAdvanced] = useState(false);
  const [showParams, setShowParams] = useState(false);
  const [preview, setPreview] = useState<BacktestingPreview | null>(null);
  const [previewing, setPreviewing] = useState(false);
  const [starting, setStarting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [sf, setSf] = useState<SessionForm>({ from: "", to: "", tpb: 500, thr: 30, bal: 10_000, mdl: "", closeOut: 5, fees: true });
  const [plan, setPlan] = useState<SessionPlan | null>(null);
  const [planErr, setPlanErr] = useState<string | null>(null);
  const startLock = useRef(false);
  const reports = useReports();
  const set = <K extends keyof Form>(k: K, v: Form[K]) => setForm((f) => ({ ...f, [k]: v }));

  useEffect(() => {
    const ac = new AbortController();
    setLoadErr(null);
    Promise.all([backtestingApi.strategies(ac.signal), backtestApi.dataSources(), backtestApi.instruments()])
      .then(([st, src, inst]) => {
        setStrategies(st); setSources(src); setInstruments(inst);
        const first = src.find((s) => s.available) ?? src[0];
        if (first) setForm((f) => {
          const id = f.dataSourceId || first.id;
          const known = src.find((s) => s.id === id)?.instrument;
          return { ...f, dataSourceId: id, symbol: known ?? inst.find((i) => i.symbol === f.symbol)?.symbol ?? inst[0]?.symbol ?? f.symbol };
        });
      })
      .catch((e) => !ac.signal.aborted && setLoadErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [retry]);

  const strategy = strategies.find((s) => s.id === form.strategy);
  const supportsSessions = (id: string) => strategies.find((s) => s.id === id)?.engine === "orderflow-ticks";
  const sessionMode = sessions && supportsSessions(form.strategy);
  // Direktlink auf den London+New-York-Lauf: die einzige Strategie, die er unterstützt, vorwählen.
  useEffect(() => {
    if (!sessions || !strategies.length || supportsSessions(form.strategy)) return;
    const s = strategies.find((x) => x.engine === "orderflow-ticks");
    if (s) chooseStrategy(s.id); else onSessions(false);
  }, [sessions, strategies.length]); // eslint-disable-line react-hooks/exhaustive-deps
  // Zeitraum vorbelegen: jüngster Tag mit London- UND New-York-Aufnahme (statt eines Tages ohne Daten).
  useEffect(() => {
    if (!sessionMode || sf.from) return;
    const ac = new AbortController();
    tickReplayApi.sessions(ac.signal).then((l) => {
      const by = new Map<string, Set<string>>();
      for (const s of l.sessions) by.set(s.day, (by.get(s.day) ?? new Set()).add(s.session ?? "NewYork"));
      const last = [...by.entries()].filter(([, k]) => k.has("London") && k.has("NewYork")).map(([d]) => d).sort().pop();
      const d = last ?? new Date(Date.now() - 86_400_000).toISOString().slice(0, 10);
      setSf((x) => (x.from ? x : { ...x, from: d, to: d }));
    }).catch(() => { if (!ac.signal.aborted) { const d = new Date(Date.now() - 86_400_000).toISOString().slice(0, 10); setSf((x) => (x.from ? x : { ...x, from: d, to: d })); } });
    return () => ac.abort();
  }, [sessionMode]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (!sessionMode || !sf.from || !sf.to) return;
    const ac = new AbortController();
    setPlanErr(null); setPlan(null);
    sessionsApi.plan(sf.from, sf.to, sf.closeOut, ac.signal).then(setPlan).catch((e) => { if (!ac.signal.aborted) setPlanErr(String(e?.message ?? e)); });
    return () => ac.abort();
  }, [sessionMode, sf.from, sf.to, sf.closeOut]);

  const request = useMemo(() => toRequest(form), [form]);
  const requestKey = useMemo(() => JSON.stringify(request), [request]);
  const [previewKey, setPreviewKey] = useState<string | null>(null);
  // Vorschau (Datenumfang, Kostenprofil, mögliche Prüfungen) — verzögert nach Änderungen. Eine verspätete Antwort zu einer
  // älteren Auswahl wird verworfen; Entscheidung und Start nutzen nur eine Vorschau, die GENAU zur aktuellen Auswahl gehört.
  useEffect(() => {
    if (!form.dataSourceId || sessionMode) return;
    const ac = new AbortController();
    const key = requestKey;
    const h = window.setTimeout(() => {
      setPreviewing(true);
      backtestingApi.preview(request, ac.signal)
        .then((p) => { if (!ac.signal.aborted) { setPreview(p); setPreviewKey(key); } })
        .catch((e) => { if (!ac.signal.aborted) { setPreview({ ok: false, error: String(e) } as BacktestingPreview); setPreviewKey(key); } })
        .finally(() => !ac.signal.aborted && setPreviewing(false));
    }, 500);
    return () => { clearTimeout(h); ac.abort(); };
  }, [request, requestKey, form.dataSourceId, sessionMode]);
  const freshPreview = previewKey === requestKey ? preview : null;

  function chooseStrategy(id: string) {
    if (id === MTF_STRATEGY_ID) { onMtf(); return; }
    const s = strategies.find((x) => x.id === id);
    setForm((f) => ({ ...f, strategy: id, params: Object.fromEntries((s?.params ?? []).map((p) => [p.key, p.default])) }));
    if (sessions && !supportsSessions(id)) onSessions(false);
  }
  const decision = startDecision(freshPreview);
  const anyRunning = (reports.list ?? []).some((r) => !isTerminal(r.status));
  const planReady = !!plan && plan.completeDays > 0;
  const canStart = sessionMode ? planReady && !starting : !starting && !anyRunning && (decision.kind === "ready" || decision.kind === "limited");

  const start = useCallback(async () => {
    if (startLock.current) return;            // Doppelklick: kein zweiter Auftrag (zusätzlich serverseitig abgesichert)
    startLock.current = true; setStarting(true); setError(null);
    try {
      if (sessionMode) {
        const r = await sessionsApi.run({ from: sf.from, to: sf.to, strategy: form.strategy, ticksPerBar: sf.tpb, deltaThreshold: sf.thr, initialBalance: sf.bal,
          applyFees: sf.fees, maxDailyLoss: sf.mdl.trim() ? Number(sf.mdl.replace(",", ".")) : null, closeOutMinutes: sf.closeOut });
        navigate(`/backtesting?view=results&srun=${encodeURIComponent(r.runId)}`);
      } else {
        const res = await backtestingApi.start(request);
        if (!res.ok || !res.run) { setError(res.error ?? "Start fehlgeschlagen."); return; }
        navigate(`/backtesting?view=results&run=${encodeURIComponent(res.run.runId)}`);
      }
    } catch (e) { setError(e instanceof Error ? e.message : String(e)); }
    finally { setStarting(false); window.setTimeout(() => { startLock.current = false; }, 400); }
  }, [sessionMode, sf, form.strategy, request, navigate]);

  if (loadErr && isOffline(loadErr)) return <ServiceDown detail={loadErr} onRetry={() => setRetry((x) => x + 1)} />;

  const sourceOptions = [
    ...sources.map((s) => ({ value: s.id, label: s.label + (s.available ? "" : " (nicht vorhanden)") })),
    ...(supportsSessions(form.strategy) ? [{ value: SESSIONS_SOURCE, label: "ATAS-Aufnahmen · London + New York" }] : []),
  ];
  const source = sources.find((s) => s.id === form.dataSourceId);
  const knownInstrument = source?.instrument ?? null;
  // Quellenwechsel: Datensatz und (bekanntes) Instrument in EINEM Schritt setzen — Vorschau und Start sehen nie eine Mischung.
  const chooseSource = (v: string) => {
    if (v === SESSIONS_SOURCE) { onSessions(true); return; }
    if (sessions) onSessions(false);
    const src = sources.find((s) => s.id === v);
    setForm((f) => ({
      ...f, dataSourceId: v, ...(src?.instrument ? { symbol: src.instrument } : {}),
      ...(v.startsWith("ticks-csv:") || v.startsWith("atas-collection:") || v.startsWith("synthetic:") ? { fromUtc: "", toUtc: "" } : {}),
    }));
  };
  const dataInstr = freshPreview?.dataInstrument;
  const adoptInstrument = dataInstr?.symbol && !dataInstr.ambiguous && dataInstr.symbol !== form.symbol && !knownInstrument ? dataInstr.symbol : null;
  const isTickStrategy = strategy?.engine === "orderflow-ticks";
  const setS = <K extends keyof SessionForm>(k: K, v: SessionForm[K]) => setSf((x) => ({ ...x, [k]: v }));

  return (
    <div className="space-y-3" data-testid="backtest-view">
      {error && <div className="rounded-lg border border-[var(--red)] bg-[var(--panel)] p-3 text-[12px] text-[var(--red)]" role="alert">{error}</div>}
      {anyRunning && !sessionMode && (
        <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--cyan)] bg-[var(--panel)] px-3 py-2 text-[12px]">
          <span className="text-[var(--fg)]">Ein Lauf rechnet gerade.</span>
          <button className="text-[var(--key)] underline" onClick={() => navigate("/backtesting?view=results")}>Fortschritt in „Ergebnisse“</button>
        </div>
      )}
      <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,1fr)]">
        <section aria-label="Neuer Backtest" className="self-start rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 space-y-2.5">
          <Field label="Strategie"><Select value={form.strategy} onChange={chooseStrategy} options={[...strategies.map((s) => ({ value: s.id, label: s.name })), { value: MTF_STRATEGY_ID, label: "MTF-Funktionstest (5m · 1m · Range-Modell, technisch)" }]} testid="bt-strategy" /></Field>
          <Field label="Daten"><Select value={sessionMode ? SESSIONS_SOURCE : form.dataSourceId} onChange={chooseSource} options={sourceOptions} testid="bt-data" /></Field>

          {sessionMode ? (
            <>
              <div className="grid grid-cols-2 gap-2">
                <Field label="Von"><Input type="date" value={sf.from} onChange={(v) => setS("from", v)} testid="ln-from" /></Field>
                <Field label="Bis"><Input type="date" value={sf.to} onChange={(v) => setS("to", v)} testid="ln-to" /></Field>
              </div>
              <div>
                <span className="mb-0.5 block text-[11px] text-[var(--fg-faint)]">Sessions</span>
                <div className="flex h-8 items-center gap-2 rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]" data-testid="ln-sessions"
                  title="Dieser Lauf rechnet immer London und New York eines Handelstags mit einem Konto; die Pause wird ohne Wartezeit übersprungen.">
                  London + New York
                </div>
              </div>
              <div className="grid grid-cols-2 gap-2">
                <Field label="Ticks je Bar"><Input type="number" value={String(sf.tpb)} onChange={(v) => setS("tpb", Number(v) || 0)} /></Field>
                <Field label="Delta-Schwelle"><Input type="number" value={String(sf.thr)} onChange={(v) => setS("thr", Number(v) || 0)} /></Field>
              </div>
              <button onClick={() => setAdvanced((a) => !a)} aria-expanded={advanced} className="text-[12px] text-[var(--key)]">{advanced ? "▾ Erweitert" : "▸ Erweitert"}</button>
              {advanced && (
                <div className="grid gap-2 border-t border-[var(--line)] pt-2 sm:grid-cols-2">
                  <Field label="Startkapital"><Input type="number" value={String(sf.bal)} onChange={(v) => setS("bal", Number(v) || 0)} /></Field>
                  <Field label="Tagesverlustlimit (USD, leer = Risikoprofil)"><Input value={sf.mdl} onChange={(v) => setS("mdl", v)} testid="ln-mdl" /></Field>
                  <Field label="Close-Out vor Sessionende (min)"><Input type="number" value={String(sf.closeOut)} onChange={(v) => setS("closeOut", Math.max(1, Math.min(60, Number(v) || 5)))} /></Field>
                  <Field label="Gebühren"><Select value={sf.fees ? "1" : "0"} onChange={(v) => setS("fees", v === "1")} options={[{ value: "1", label: "anwenden" }, { value: "0", label: "nein (brutto)" }]} /></Field>
                </div>
              )}
            </>
          ) : (
            <>
              <div className="grid grid-cols-2 gap-2">
                <Field label="Von (UTC)"><Input type="datetime-local" value={form.fromUtc} onChange={(v) => set("fromUtc", v)} /></Field>
                <Field label="Bis (UTC, exklusiv)"><Input type="datetime-local" value={form.toUtc} onChange={(v) => set("toUtc", v)} /></Field>
              </div>
              {!form.fromUtc && !form.toUtc && <p className="-mt-1 text-[11px] text-[var(--fg-dim)]">Ganzer Datensatz.</p>}
              {adoptInstrument && (
                <p className="-mt-1 text-[12px] text-[var(--gold)]">
                  Die Daten enthalten {adoptInstrument}, gewählt ist {form.symbol}.{" "}
                  <button onClick={() => set("symbol", adoptInstrument)} className="underline text-[var(--key)]">{adoptInstrument} übernehmen</button>
                </p>
              )}
              <div className="flex flex-wrap items-end gap-2">
                {knownInstrument ? (
                  <div className="w-[150px]">
                    <span className="mb-0.5 block text-[11px] text-[var(--fg-faint)]">Instrument</span>
                    <div data-testid="instrument-from-data" title={`Festgelegt durch den Datensatz: ${source?.instrumentBasis ?? ""}`}
                      className="flex h-8 items-center gap-1.5 rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2 text-xs">
                      <b className="text-[var(--fg)]">{knownInstrument}</b><span className="text-[var(--fg-faint)]">· aus Daten</span>
                    </div>
                  </div>
                ) : (
                  <div className="w-[96px]"><Field label="Instrument"><Select value={form.symbol} onChange={(v) => set("symbol", v)} options={(instruments.length ? instruments.map((i) => i.symbol) : [form.symbol]).map((s) => ({ value: s, label: s }))} /></Field></div>
                )}
                {!isTickStrategy && <div className="w-[96px]"><Field label="Kerzen (Min.)"><Input type="number" value={String(form.timeframeMinutes)} onChange={(v) => set("timeframeMinutes", parseInt(v, 10) || 5)} /></Field></div>}
                {strategy && (
                  <div className="min-w-0 flex-1">
                    <span className="mb-0.5 block text-[11px] text-[var(--fg-faint)]">Parameter</span>
                    <div className="flex h-8 items-center gap-2 rounded-md border border-[var(--line)] px-2 text-[12px]">
                      <span className="min-w-0 flex-1 truncate text-[var(--fg)]" title={paramSummary(strategy.params, form.params)}>{paramSummary(strategy.params, form.params)}</span>
                      {strategy.params.length > 0 && (
                        <button onClick={() => setShowParams((s) => !s)} aria-expanded={showParams} className="whitespace-nowrap text-[12px] text-[var(--key)]">{showParams ? "Fertig" : "Ändern"}</button>
                      )}
                    </div>
                  </div>
                )}
              </div>
              {strategy && showParams && (
                <div className="rounded-md border border-[var(--line)] p-2">
                  <p className="text-[12px] text-[var(--fg-dim)]">{strategy.description}</p>
                  <div className="mt-2 grid gap-2 sm:grid-cols-3">
                    {strategy.params.map((p) => (
                      <Field key={p.key} label={p.label}><Input value={form.params[p.key] ?? p.default} onChange={(v) => set("params", { ...form.params, [p.key]: v })} /></Field>
                    ))}
                  </div>
                </div>
              )}
              <button onClick={() => setAdvanced((a) => !a)} aria-expanded={advanced} className="text-[12px] text-[var(--key)]">{advanced ? "▾ Erweitert" : "▸ Erweitert"}</button>
              {advanced && (
                <div className="grid gap-2 sm:grid-cols-3 border-t border-[var(--line)] pt-2">
                  <Field label="Kontrakte"><Input type="number" value={String(form.quantity)} onChange={(v) => set("quantity", parseInt(v, 10) || 1)} /></Field>
                  <Field label="Startkapital"><Input type="number" value={String(form.initialBalance)} onChange={(v) => set("initialBalance", parseFloat(v) || 0)} /></Field>
                  <Field label="Stop (Ticks, leer=Profil)"><Input value={form.stopLossTicks} onChange={(v) => set("stopLossTicks", v)} /></Field>
                  <Field label="Ziel (Ticks, leer=Profil)"><Input value={form.takeProfitTicks} onChange={(v) => set("takeProfitTicks", v)} /></Field>
                  <Field label="Slippage (Ticks, leer=Profil)"><Input value={form.slippageTicks} onChange={(v) => set("slippageTicks", v)} /></Field>
                  <Field label="Gebühr/Seite (leer=Profil)"><Input value={form.feePerSide} onChange={(v) => set("feePerSide", v)} /></Field>
                  <Field label="Gebühren anwenden"><Select value={form.applyFees ? "1" : "0"} onChange={(v) => set("applyFees", v === "1")} options={[{ value: "1", label: "ja" }, { value: "0", label: "nein (brutto)" }]} /></Field>
                  <Field label="Holdout-Anteil (reserviert)"><Input type="number" value={String(form.holdoutShare)} onChange={(v) => set("holdoutShare", Math.min(0.5, Math.max(0, parseFloat(v) || 0)))} /></Field>
                  <Field label="Walk-forward Training (Sessions)"><Input type="number" value={String(form.trainSessions)} onChange={(v) => set("trainSessions", parseInt(v, 10) || 1)} /></Field>
                  <Field label="Walk-forward Test (Sessions)"><Input type="number" value={String(form.testSessions)} onChange={(v) => set("testSessions", parseInt(v, 10) || 1)} /></Field>
                  <Field label="Auswahlkriterium (Training)"><Select value={form.selectionMetric} onChange={(v) => set("selectionMetric", v)} options={["netprofit", "sharpe", "sortino", "calmar", "cagr"].map((m) => ({ value: m, label: m }))} /></Field>
                  <Field label="Mindesttrades je Training"><Input type="number" value={String(form.minTrainTrades)} onChange={(v) => set("minTrainTrades", parseInt(v, 10) || 0)} /></Field>
                  <Field label="Mindesttrades (Einordnung)"><Input type="number" value={String(form.minTrades)} onChange={(v) => set("minTrades", parseInt(v, 10) || 0)} /></Field>
                  <Field label="Simulationen je Verfahren"><Input type="number" value={String(form.simulationIterations)} onChange={(v) => set("simulationIterations", parseInt(v, 10) || 5000)} /></Field>
                  <Field label="Seed"><Input type="number" value={String(form.seed)} onChange={(v) => set("seed", parseInt(v, 10) || 0)} /></Field>
                </div>
              )}
            </>
          )}

          <div className="border-t border-[var(--line)] pt-2.5">
            <button onClick={start} disabled={!canStart} data-testid="bt-start"
              className="h-10 w-full rounded-md bg-grad-brand text-sm font-semibold text-[var(--bg)] disabled:cursor-not-allowed disabled:opacity-50">
              {starting ? "Läuft …" : "Backtest starten"}
            </button>
          </div>
        </section>

        {sessionMode
          ? <SessionStartCard plan={plan} planErr={planErr} closeOut={sf.closeOut} />
          : <StartDecisionCard preview={freshPreview} previewing={previewing || (preview != null && freshPreview == null)} decision={decision} strategy={strategy} form={form} />}
      </div>
    </div>
  );
}

function SessionStartCard({ plan, planErr, closeOut }: { plan: SessionPlan | null; planErr: string | null; closeOut: number }) {
  const kind = planErr ? "blocked" : !plan ? "loading" : plan.completeDays > 0 ? "ready" : "blocked";
  const title = planErr ? "Plan nicht ladbar" : !plan ? "Prüfe Aufnahmen …" : plan.completeDays > 0 ? "Startbereit" : "Kein vollständiger Handelstag im Zeitraum";
  return (
    <section aria-label="Startentscheidung" className="self-start rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 space-y-2.5" data-testid="ln-start-card">
      <h2 className="text-[13px] font-medium text-[var(--fg)]">Vor dem Start</h2>
      <div role="status" aria-live="polite" className={cn("flex items-center gap-2.5 rounded-md border px-3 py-2", DECISION_CLS[kind])}>
        <span aria-hidden className="flex h-6 w-6 items-center justify-center rounded-full border border-current text-[13px] font-bold">{DECISION_ICON[kind]}</span>
        <span className="text-[15px] font-semibold">{title}</span>
      </div>
      {planErr && <p className="text-[12px] text-[var(--fg-dim)]">{isOffline(planErr) ? "Datenservice nicht erreichbar." : planErr}</p>}
      {plan && (
        <ul className="space-y-1 text-[12px] text-[var(--fg)]">
          <li>• {plan.completeDays === 1 ? "1 vollständiger Handelstag" : `${plan.completeDays} vollständige Handelstage`}{plan.excludedDays ? ` · ${plan.excludedDays} ausgelassen` : ""}</li>
          <li>• London und New York mit einem Konto, Pause ohne Wartezeit übersprungen</li>
          <li>• Close-Out {closeOut} min vor Sessionende</li>
        </ul>
      )}
      {plan && plan.days.length > 0 && (
        <details className="border-t border-[var(--line)] pt-2 text-[12px]">
          <summary className="cursor-pointer select-none text-[var(--key)]">Tage anzeigen</summary>
          <div className="mt-2"><SessionPlanTable plan={plan} /></div>
        </details>
      )}
    </section>
  );
}

const DECISION_CLS: Record<string, string> = {
  ready: "border-[var(--key)] text-[var(--key)]",
  limited: "border-[var(--gold)] text-[var(--gold)]",
  blocked: "border-[var(--red)] text-[var(--red)]",
  loading: "border-[var(--line-2)] text-[var(--fg-dim)]",
};
const DECISION_ICON: Record<string, string> = { ready: "✓", limited: "!", blocked: "✕", loading: "…" };
const CHECK_CLS: Record<string, string> = {
  possible: "bg-[rgba(60,240,160,0.15)] text-[var(--key)]",
  partial: "bg-[rgba(240,195,90,0.15)] text-[var(--gold)]",
  insufficient: "bg-[rgba(240,195,90,0.15)] text-[var(--gold)]",
  reserved: "bg-[rgba(155,140,255,0.15)] text-[var(--purple)]",
  notApplicable: "bg-[var(--panel-3)] text-[var(--fg-dim)]",
};

function StartDecisionCard({ preview, previewing, decision, strategy, form }: {
  preview: BacktestingPreview | null; previewing: boolean; decision: ReturnType<typeof startDecision>; strategy?: StrategyDef; form: Form;
}) {
  const [showChecks, setShowChecks] = useState(false);
  const groups = preview?.ok ? groupChecks(preview.checks ?? []) : [];
  const counts = preview?.ok ? checkCounts(preview.checks ?? []) : null;
  const facts = preview?.ok && preview.canStart ? previewFacts(preview, form.params.TicksPerBar, form.applyFees) : [];
  return (
    <section aria-label="Startentscheidung" className="self-start rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 space-y-2.5 lg:row-span-2">
      <div className="flex items-center gap-2">
        <h2 className="text-[13px] font-medium text-[var(--fg)]">Vor dem Start</h2>
        {previewing && <span className="text-[10px] text-[var(--cyan)] animate-pulse">wird aktualisiert …</span>}
      </div>
      <div role="status" aria-live="polite" className={cn("flex items-center gap-2.5 rounded-md border px-3 py-2", DECISION_CLS[decision.kind])}>
        <span aria-hidden className="flex h-6 w-6 items-center justify-center rounded-full border border-current text-[13px] font-bold">{DECISION_ICON[decision.kind]}</span>
        <span className="text-[15px] font-semibold">{decision.title}</span>
      </div>
      {decision.missing.length > 0 && (
        <div className="space-y-1">
          <div className="text-[11px] font-medium text-[var(--fg)]">Es fehlt:</div>
          <ul className="space-y-1">
            {decision.missing.map((m) => (
              <li key={m.label} className="rounded-md border border-[var(--red)] px-2 py-1 text-[11px]">
                <b className="text-[var(--red)]">{m.label}</b> <span className="text-[var(--fg-dim)]">— {m.detail}</span>
              </li>
            ))}
          </ul>
          <p className="text-[10px] text-[var(--fg-faint)]">Es wird nichts geschätzt oder ersetzt. Wähle einen passenden Datensatz.</p>
        </div>
      )}
      {facts.length > 0 && (
        <ul className="space-y-1 text-[12px] text-[var(--fg)]">
          {facts.map((f) => <li key={f} className="flex gap-2"><span aria-hidden className="text-[var(--fg-faint)]">•</span><span>{f}</span></li>)}
        </ul>
      )}
      {preview?.ok && preview.canStart && (
        <p className="text-[10px] text-[var(--fg-faint)]">
          Daten {day(preview.from)} – {day(preview.to)} UTC · {num(preview.bars, 0)} {preview.engine === "orderflow-ticks" ? "Tick-Bars" : "Kerzen"}
          {preview.holdoutSessions > 0 && <> · Holdout ab {day(preview.holdoutFrom)} wird im normalen Lauf nicht ausgewertet</>}
          {preview.feeIsExample && <> · Beispielprofil, keine echten Broker-Kosten</>}
        </p>
      )}
      {decision.limited.length > 0 && (
        <div className="space-y-1">
          <div className="text-[11px] font-medium text-[var(--fg)]">Nur eingeschränkt auswertbar (zu wenig Historie):</div>
          <ul className="space-y-0.5">
            {decision.limited.map((l) => (
              <li key={l.label} className="text-[11px]"><span className="text-[var(--gold)]">{l.label}</span> <span className="text-[var(--fg-faint)]">— {l.detail}</span></li>
            ))}
          </ul>
        </div>
      )}
      {preview?.ok && (
        <div className="border-t border-[var(--line)] pt-2">
          <button onClick={() => setShowChecks((s) => !s)} aria-expanded={showChecks} className="text-[11px] text-[var(--key)]">
            {preview.canStart ? (showChecks ? "▾ Geplante Prüfungen ausblenden" : "▸ Geplante Prüfungen anzeigen")
              : (showChecks ? "▾ Datenanforderungen ausblenden" : "▸ Datenanforderungen anzeigen")}
          </button>
          {counts && counts.total > 0 && (
            <span className="ml-2 text-[10px] text-[var(--fg-faint)]">
              {counts.planned} von {counts.total} geplant{counts.limited > 0 ? ` · ${counts.limited} eingeschränkt` : ""}{counts.notApplicable > 0 ? ` · ${counts.notApplicable} nicht anwendbar` : ""}
              {counts.holdoutReserved ? " · finaler Holdout reserviert (keine Prüfung dieses Laufs)" : ""}
            </span>
          )}
          {showChecks && (
            <div className="mt-2 space-y-2">
              {strategy?.dataRequirements && strategy.dataRequirements.length > 0 && (
                <div className="rounded-md border border-[var(--line)] p-2 text-[11px]">
                  <div className="mb-0.5 font-medium text-[var(--fg)]">Datenanforderungen „{strategy.name}“
                    <span className="ml-2 rounded bg-[var(--panel-3)] px-1 text-[9px] text-[var(--fg-dim)]">{strategy.engine === "orderflow-ticks" ? "Tick-Orderflow-Pfad" : "OHLC-Kerzen-Engine"}</span>
                  </div>
                  <ul className="space-y-0.5" aria-label="Prüfung der Datenanforderungen">
                    {(preview.requirements ?? []).map((r) => (
                      <li key={r.requirement} className="flex items-start gap-2">
                        <span className={cn("mt-0.5 rounded px-1 text-[9px] whitespace-nowrap", r.met ? CHECK_CLS.possible : "bg-[rgba(240,86,106,0.18)] text-[var(--red)]")}>{r.met ? "erfüllt" : "fehlt"}</span>
                        <span className="text-[var(--fg)]">{r.requirement}</span><span className="text-[var(--fg-faint)]">— {r.detail}</span>
                      </li>
                    ))}
                  </ul>
                </div>
              )}
              {preview.canStart && preview.signalData && (
                <div className="text-[11px] text-[var(--fg-dim)]"><b className="text-[var(--fg)]">Signal:</b> {preview.signalData} · <b className="text-[var(--fg)]">Ausführung:</b> {preview.executionData}</div>
              )}
              {preview.canStart && (
                <div className="text-[11px] text-[var(--fg-dim)]">
                  <b className="text-[var(--fg)]">Umfang:</b> {preview.engine === "orderflow-ticks" ? `${preview.candidates} Delta-Schwellen im Walk-forward-Raster` : `${preview.candidates} Walk-forward-Kandidaten · ca. ${num(preview.estimatedEngineRuns, 0)} Engine-Läufe auf denselben, einmal geladenen Kerzen`}
                  {preview.costs && <> · {money(preview.costs.feeRoundTrip)} Round-Turn · Tick {num(preview.costs.tickSize, 4)} = {money(preview.costs.tickValue)}</>}
                </div>
              )}
              <ul className="space-y-0.5" aria-label="Geplante Prüfungen">
                {groups.map((g) => <CheckLine key={g.key} g={g} />)}
              </ul>
            </div>
          )}
        </div>
      )}
    </section>
  );
}

function CheckLine({ g }: { g: CheckGroup }) {
  return (
    <li className="text-[11px]">
      <div className="flex items-start gap-2">
        <span className={cn("mt-0.5 rounded px-1 text-[9px] whitespace-nowrap", CHECK_CLS[g.status] ?? CHECK_CLS.notApplicable)}>{plannedText(g.status)}</span>
        <span className="text-[var(--fg)]">{isHoldout(g) ? "Finaler Holdout – unbenutzt (keine Prüfung dieses Laufs)" : g.label}</span>
        {g.reason && <span className="text-[var(--fg-faint)]">— {g.reason}</span>}
      </div>
      {g.items && (
        <ul className="ml-[68px] mt-0.5 space-y-0.5">
          {g.items.map((i) => (
            <li key={i.key} className="flex items-start gap-2 text-[10px]">
              <span className={cn("rounded px-1 text-[9px] whitespace-nowrap", CHECK_CLS[i.status])}>{plannedText(i.status)}</span>
              <span className="text-[var(--fg-dim)]">{i.label.replace(/^06 Walk-forward-Testdaten:\s*/, "")}</span>
              {i.reason && <span className="text-[var(--fg-faint)]">— {i.reason}</span>}
            </li>
          ))}
        </ul>
      )}
    </li>
  );
}

// =============================================================================================
// Gespeicherte Läufe laden
// =============================================================================================

function useReports() {
  const [list, setList] = useState<ReportSummary[] | null>(null);
  const [err, setErr] = useState<string | null>(null);
  // Erfolg löscht einen früheren Fehler (z. B. „Datenservice nicht erreichbar“ → „Erneut versuchen“ → wieder da).
  const load = useCallback(() => backtestingApi.reports().then((l) => { setList(l); setErr(null); }).catch((e) => setErr(String(e?.message ?? e))), []);
  useEffect(() => { load(); }, [load]);
  return { list, err, load };
}

function fig(r: ReportSummary, key: string) { return r.figures.find((f) => f.key === key)?.value ?? null; }

// =============================================================================================
// Vergleich (Ergebnisse → zwei oder mehr Berichte ankreuzen → „Vergleichen“)
// =============================================================================================

function CompareView({ ids, onIds, onBack }: { ids: string[]; onIds: (ids: string[]) => void; onBack: () => void }) {
  const { list } = useReports();
  const [res, setRes] = useState<CompareResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const key = ids.join(",");
  useEffect(() => {
    if (ids.length < 2) { setRes(null); return; }
    let stop = false;
    setBusy(true); setErr(null);
    backtestingApi.compare(ids).then((r) => !stop && setRes(r)).catch((e) => !stop && setErr(String(e?.message ?? e))).finally(() => !stop && setBusy(false));
    return () => { stop = true; };
  }, [key]); // eslint-disable-line react-hooks/exhaustive-deps
  const full = (list ?? []).filter((r) => r.profile === "full" && r.status === "Completed");
  const chosen = ids.map((id) => full.find((r) => r.runId === id)).filter(Boolean) as ReportSummary[];
  return (
    <div className="space-y-3" data-testid="compare-view">
      <BackBar onBack={onBack} label="← Alle Ergebnisse" title={`Vergleich · ${ids.length} Berichte`} />
      {chosen.length > 0 && (
        <ul className="flex flex-wrap gap-2 text-[12px]">
          {chosen.map((r) => <li key={r.runId} className="rounded-md border border-[var(--line-2)] bg-[var(--panel)] px-2 py-1 text-[var(--fg)]">{r.strategyName} · {r.symbol} · {testedPeriod(r.fromUtc, r.toUtc, r.dataFrom, r.dataTo)}</li>)}
        </ul>
      )}
      <details className="text-[12px]">
        <summary className="cursor-pointer select-none text-[var(--key)]">Auswahl ändern</summary>
        <div className="mt-2 grid gap-1 md:grid-cols-2">
          {full.map((r) => (
            <label key={r.runId} className={cn("flex items-center gap-2 rounded border px-2 py-1 text-[12px]", ids.includes(r.runId) ? "border-[var(--cyan)]" : "border-[var(--line)]")}>
              <input type="checkbox" checked={ids.includes(r.runId)} onChange={(e) => onIds(e.target.checked ? [...ids, r.runId] : ids.filter((x) => x !== r.runId))} />
              <span className="text-[var(--fg)]">{r.strategyName}</span>
              <span className="text-[var(--fg-faint)]">{Object.entries(r.parameters).map(([k, v]) => `${k}=${v}`).join(", ")}</span>
              <span className="ml-auto mono text-[var(--fg-faint)]">{testedPeriod(r.fromUtc, r.toUtc, r.dataFrom, r.dataTo)}</span>
            </label>
          ))}
        </div>
      </details>
      {ids.length < 2 && <p className="text-[12px] text-[var(--fg-dim)]">Mindestens zwei fertige Berichte auswählen.</p>}
      {busy && <p className="text-[12px] text-[var(--fg-dim)]">Vergleiche …</p>}
      {err && (isOffline(err) ? <ServiceDown detail={err} onRetry={() => onIds([...ids])} /> : <p className="text-[12px] text-[var(--red)]">{err}</p>)}
      {res && !res.ok && <p className="text-[12px] text-[var(--red)]">{res.error}</p>}
      {res && res.ok && <CompareResultView res={res} />}
    </div>
  );
}

function CompareResultView({ res }: { res: CompareResult }) {
  const curveRows = res.rows.slice(0, 2);
  return (
    <div className="space-y-3">
      <div className={cn("rounded-lg border p-3 text-[11px] space-y-1", res.fair ? "border-[var(--key)] bg-[var(--panel)]" : "border-[var(--gold)] bg-[var(--panel)]")}>
        <div className="text-[12px] font-medium text-[var(--fg)]">{res.fair ? "Faire, gemeinsame Basis" : "Keine vollständig faire gemeinsame Basis"} — {res.basis} ({res.commonSessions.length} Sessions)</div>
        {res.problems.map((p, i) => <div key={i} className="text-[var(--gold)]">⚠ {p}</div>)}
        <div className="text-[var(--fg-dim)]">{res.conditions.join(" · ")}</div>
        <div className="text-[var(--fg-faint)]">Keine neue Simulation: Engine-Läufe vor dem Vergleich {res.engineRunsBefore}, danach {res.engineRunsAfter}.</div>
      </div>
      {res.findings.length > 0 && <ul className="list-disc pl-4 text-[12px] text-[var(--fg)]">{res.findings.map((f, i) => <li key={i}>{f}</li>)}</ul>}
      {res.commonSessions.length > 0 && <>
        <div className="grid gap-3 xl:grid-cols-3">
          <CmpTable title="Rendite (gemeinsame Sessions)" rows={res.rows} cols={[
            ["Netto", (r) => money(r.net)], ["Trades", (r) => r.trades], ["Netto je Session", (r) => money(r.netPerSession ?? null)], ["Erwartung je Trade", (r) => money(r.expectancyPerTrade ?? null)],
          ]} />
          <CmpTable title="Risiko (gemeinsame Sessions)" rows={res.rows} cols={[
            ["Max. Drawdown", (r) => money(r.maxDrawdown)], ["Schlechteste Session", (r) => money(r.worstSession)], ["Streuung je Session", (r) => money(r.sessionStdDev ?? null)], ["Netto / Max. DD", (r) => num(r.netToDrawdown ?? null)],
          ]} />
          <CmpTable title="Stabilität (gemeinsame Sessions)" rows={res.rows} cols={[
            ["Sessions positiv", (r) => pct(r.positiveSessionShare ?? null, 0)], ["Anteil beste Session", (r) => pct(r.bestSessionShare ?? null, 0)], ["Sessions", (r) => r.sessions],
          ]} />
        </div>
        <LineChart ariaLabel="Kumuliertes Netto auf den gemeinsamen OOS-Sessions" timeAxis={false} zeroLine
          series={curveRows.map((r, i) => ({ name: r.label, x: r.equity.map((_, k) => k + 1), y: r.equity, color: i === 0 ? "#22b8f0" : "#f0c35a", dashed: i === 1 }))} />
        {res.rows.length > 2 && <p className="text-[10px] text-[var(--fg-faint)]">Diagramm zeigt die ersten zwei Berichte; alle Werte stehen in den Tabellen.</p>}
      </>}
      <CmpTable title="Zur Einordnung: eigene Berichtswerte (NICHT gemeinsame Basis — unterschiedliche Zeiträume möglich)" rows={res.rows} cols={[
        ["Netto Basislauf", (r) => money(r.ownBaseNet ?? null)], ["Max. DD Basislauf", (r) => money(r.ownBaseDrawdown ?? null)], ["Simulation P95-DD", (r) => money(r.ownSimP95Drawdown ?? null)],
      ]} />
    </div>
  );
}

function CmpTable({ title, rows, cols }: { title: string; rows: CompareResult["rows"]; cols: [string, (r: CompareResult["rows"][number]) => React.ReactNode][] }) {
  return (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 overflow-x-auto">
      <div className="mb-1 text-[12px] font-medium text-[var(--fg)]">{title}</div>
      <table className="w-full text-[11px] mono">
        <thead><tr className="text-left text-[var(--fg-faint)]"><th className="pr-2 font-normal">Bericht</th>{cols.map(([h]) => <th key={h} className="pr-2 font-normal">{h}</th>)}</tr></thead>
        <tbody>{rows.map((r) => <tr key={r.runId} className="border-t border-[var(--line)]"><td className="pr-2 py-1 font-sans text-[var(--fg)]">{r.label}</td>{cols.map(([h, f]) => <td key={h} className="pr-2">{f(r)}</td>)}</tr>)}</tbody>
      </table>
    </div>
  );
}

// ---- kleine Formular-Bausteine ----
function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return <label className="block"><span className="mb-0.5 block text-[11px] text-[var(--fg-faint)]">{label}</span>{children}</label>;
}
function Input({ value, onChange, type = "text", testid }: { value: string; onChange: (v: string) => void; type?: string; testid?: string }) {
  return <input type={type} value={value} onChange={(e) => onChange(e.target.value)} data-testid={testid} className="h-8 w-full rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-xs text-[var(--fg)] mono" />;
}
function Select({ value, onChange, options, testid }: { value: string; onChange: (v: string) => void; options: { value: string; label: string }[]; testid?: string }) {
  return (
    <select value={value} onChange={(e) => onChange(e.target.value)} data-testid={testid} className="h-8 w-full rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-xs text-[var(--fg)]">
      {options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
    </select>
  );
}
