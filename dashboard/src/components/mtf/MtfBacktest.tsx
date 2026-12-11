// Multi-Timeframe-Lauf (5m / 1m / vorläufiges Range-Modell gleichzeitig), eingeordnet in die drei Backtesting-Ansichten:
//   Backtest   – MtfStart: Strategie → Daten → Sessions → Datenprüfung → „Backtest starten“.
//   Ergebnisse – MtfReportPage: Lauftyp, Kennzahlen, Datenprüfung, Journal mit Entscheidungsspur, Beinahe-Einstiege.
//   Replay     – MtfReplayPage: gespeicherte Ereignisse/Einstellungen genau dieses Trades (kein neuer Backtest).
// Range-Bars sind ein vorläufiges Modell, nicht ATAS-4RxV: auf Aufnahmen sperrt die Datenprüfung des Servers den Start.
import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";
import { mtfApi, type MtfDataCheck, type MtfRunRequest, type MtfRunResult, type DecisionTrace, type TickSessionInventory } from "@/lib/mtfApi";
import { MtfTradeReplay } from "./MtfTradeReplay";
import { MtfSetupReplay } from "./MtfSetupReplay";
import { SetupBacktestPanel } from "./SetupBacktestPanel";
import { PoiPullbackPanel } from "./PoiPullbackPanel";
import { MtfOverview } from "@/components/results/TickRunOverview";

const DEFAULT: MtfRunRequest = { dataset: "synthetic", seed: 7, minutes: 120, day: "2026-11-17", sessions: "NewYork", strategy: "mtf-funktionstest",
  oneMinuteDeltaMin: 20, rangePeriod: 4, demoWithGenerated: false, initialBalance: 10000, closeOutMinutes: 5 };
const money = (v: number | null | undefined) => v == null ? "–" : v.toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const pnl = (v: number) => (v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "");
const field = "h-[30px] rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-xs text-[var(--fg)]";
const btn = "h-[28px] rounded-md border border-[var(--line-2)] px-2.5 text-xs text-[var(--fg)] disabled:opacity-40";
const STATUS_COLOR: Record<string, string> = { ok: "var(--key)", nur_demonstration: "var(--gold)", blockiert: "var(--red)" };

/** Strategie-ID in der Strategieauswahl von „Backtest“. */
export const MTF_STRATEGY_ID = "mtf-funktionstest";
/** Multi-Timeframe-Strategien in der Strategieauswahl (alle laufen über denselben Host und dieselbe Tick-Engine). */
export const MTF_STRATEGIES = [
  { id: MTF_STRATEGY_ID, label: "MTF-Funktionstest (5m · 1m · Range-Modell, technisch)" },
  { id: "fehlausbruch-delta-v1", label: "Gescheiterter Ausbruch mit Delta-Bestätigung · Basis (Testmodell v1)" },
  { id: "fehlausbruch-delta-v1-hvn-ha", label: "Gescheiterter Ausbruch mit Delta-Bestätigung · Basis + HVN + Heavy Absorption (Testmodell v1)" },
  { id: "fehlausbruch-delta-v1-hvn", label: "Gescheiterter Ausbruch · Basis + nur HVN (Filteranalyse, nur Entwicklung)" },
  { id: "fehlausbruch-delta-v1-ha", label: "Gescheiterter Ausbruch · Basis + nur Heavy Absorption (Filteranalyse, nur Entwicklung)" },
];
const SETUP_IDS = ["fehlausbruch-delta-v1", "fehlausbruch-delta-v1-hvn-ha", "fehlausbruch-delta-v1-hvn", "fehlausbruch-delta-v1-ha"];
/** Echte Tick-Sessions: ATAS-Live-Rohstrom (Scale 1), derselbe Pfad wie Paper (Sessionplan, 8 h Vorlauf, London 4RxV Scale 2 / NY Scale 4). */
const TICK_SESSIONS: Partial<MtfRunRequest> = { dataset: "tick-sessions", day: "2026-12-03", toDay: "2026-12-03", sessions: "London", captureId: null, captureMarketSource: null,
  startCRefSource: null, rangeScale: null, m1Scale: null, m5Scale: null, scenario: null, slippageTicks: null };
const SCENARIOS = [["long-ziel", "Long mit Zielausstieg"], ["short-stop", "Short mit Stopausstieg"], ["filter-vergleich", "Filtervergleich HVN + Heavy Absorption (4 Kandidaten)"]];
/** Echter NY-Live-Mitschnitt 27.11. (Rohtrades Quelle 6, 4RxV-Start C aus Quelle 7, Scales wie im Workspace). */
const CAPTURE_27_11: Partial<MtfRunRequest> = { captureId: "20261127-143929", captureMarketSource: 6, startCRefSource: 7, rangeScale: 4, m1Scale: 4, m5Scale: 6, day: "2026-11-27", sessions: "NewYork" };

/** Backtest: Multi-Timeframe-Lauf konfigurieren und starten. Nach dem Start öffnet „Ergebnisse“ den gespeicherten Lauf. */
export function MtfStart({ onStarted, onLeave, initialStrategy = null }: { onStarted: (runId: string) => void; onLeave: () => void; initialStrategy?: string | null }) {
  // Setup-Strategien starten auf echten Tick-Sessions (synthetische Abnahmefälle bleiben unter „Daten“ wählbar).
  const [form, setForm] = useState<MtfRunRequest>(() => initialStrategy && SETUP_IDS.includes(initialStrategy)
    ? { ...DEFAULT, ...TICK_SESSIONS, strategy: initialStrategy } : DEFAULT);
  const [inv, setInv] = useState<TickSessionInventory | null>(null);
  useEffect(() => {
    if (form.dataset !== "tick-sessions" || inv) return;
    const ac = new AbortController();
    mtfApi.tickSessions(ac.signal).then(setInv).catch(() => undefined);
    return () => ac.abort();
  }, [form.dataset]); // eslint-disable-line react-hooks/exhaustive-deps
  const [check, setCheck] = useState<MtfDataCheck | null>(null);
  const [checkErr, setCheckErr] = useState<string | null>(null);
  const [running, setRunning] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const set = (p: Partial<MtfRunRequest>) => setForm((f) => ({ ...f, ...p }));

  useEffect(() => {
    const ac = new AbortController();
    setCheck(null); setCheckErr(null);
    const t = setTimeout(() => mtfApi.check(form, ac.signal).then(setCheck).catch((e) => !ac.signal.aborted && setCheckErr(String(e?.message ?? e))), 250);
    return () => { clearTimeout(t); ac.abort(); };
  }, [form.dataset, form.seed, form.minutes, form.day, form.sessions, form.strategy, form.oneMinuteDeltaMin, form.rangePeriod, form.scenario, form.captureId, form.toDay, form.slippageTicks]); // eslint-disable-line react-hooks/exhaustive-deps

  const start = async () => {
    setRunning(true); setErr(null);
    try { const r = await mtfApi.run(form); onStarted(r.runId); }
    catch (e: any) { setErr(String(e?.message ?? e)); }
    finally { setRunning(false); }
  };
  const blocked = !check?.runnable || (check?.requiresDemoFlag && !form.demoWithGenerated);

  return (
    <section className="mtf-fade rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 space-y-2" data-testid="mtf-start">
      <div className="flex flex-wrap items-end gap-2 text-[11px]">
        <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Strategie</span>
          <select className={field} value={form.strategy} onChange={(e) => (MTF_STRATEGIES.some((x) => x.id === e.target.value) ? set({ strategy: e.target.value }) : onLeave())} data-testid="mtf-strategy">
            {MTF_STRATEGIES.map((x) => <option key={x.id} value={x.id}>{x.label}</option>)}
            <option value="__andere">Andere Strategie …</option>
          </select></label>
        <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Daten</span>
          <select className={field} value={form.dataset} onChange={(e) => {
            const d = e.target.value as MtfRunRequest["dataset"];
            set(d === "tick-sessions" ? { ...TICK_SESSIONS, demoWithGenerated: false } : d === "atas-capture" ? { dataset: d, demoWithGenerated: false, ...CAPTURE_27_11 }
              : { dataset: d, demoWithGenerated: false, toDay: null, slippageTicks: null, captureId: null, captureMarketSource: null, startCRefSource: null, rangeScale: null, m1Scale: null, m5Scale: null, scenario: d === "synthetic-setup" ? form.scenario ?? "long-ziel" : null });
          }} data-testid="mtf-dataset">
            <option value="tick-sessions">Echte Tick-Sessions (ATAS live, Rohstrom)</option>
            <option value="synthetic">Synthetisch (Funktionstest)</option><option value="recording">ATAS-Aufnahme (Collections)</option>
            <option value="synthetic-setup">Synthetisch: Abnahmefälle (festgelegt)</option><option value="atas-capture">ATAS-Live-Mitschnitt 27.11. NY 14:44–14:55 UTC</option>
          </select></label>
        {form.dataset === "synthetic-setup" ? (
          <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Abnahmefall</span>
            <select className={field} value={form.scenario ?? "long-ziel"} onChange={(e) => set({ scenario: e.target.value })} data-testid="mtf-scenario">
              {SCENARIOS.map(([k, l]) => <option key={k} value={k}>{l}</option>)}
            </select></label>
        ) : form.dataset === "tick-sessions" ? <>
          <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Von</span><input className={field} type="date" value={form.day ?? ""} onChange={(e) => set({ day: e.target.value })} data-testid="mtf-day" /></label>
          <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Bis</span><input className={field} type="date" value={form.toDay ?? ""} onChange={(e) => set({ toDay: e.target.value })} data-testid="mtf-today" /></label>
          <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Sessions</span>
            <select className={field} value={form.sessions} onChange={(e) => set({ sessions: e.target.value as MtfRunRequest["sessions"] })} data-testid="mtf-sessions">
              <option value="London">London</option><option value="NewYork">New York</option><option value="both">London + New York</option>
            </select></label>
          <label className="flex flex-col gap-0.5" title="Kosten-Sensitivität: Slippage je Fill (Standard aus dem Gebührenprofil: 1 Tick)"><span className="text-[var(--fg-faint)]">Slippage je Fill</span>
            <select className={field} value={form.slippageTicks ?? ""} onChange={(e) => set({ slippageTicks: e.target.value === "" ? null : +e.target.value })} data-testid="mtf-slippage">
              <option value="">Gebührenprofil (1 Tick)</option><option value="2">2 Ticks (Sensitivität)</option>
            </select></label>
        </> : form.dataset === "atas-capture" ? (
          <span className="self-center text-[var(--fg-dim)]" data-testid="mtf-capture">Rohtrades Quelle 6 (Scale 1) · 4RxV Scale 4 mit Start C aus Quelle 7 · 1m Scale 4 · 5m Scale 6</span>
        ) : form.dataset === "synthetic" ? <>
          <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Seed</span><input className={cn(field, "w-20")} type="number" value={form.seed} onChange={(e) => set({ seed: +e.target.value })} data-testid="mtf-seed" /></label>
          <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Minuten</span><input className={cn(field, "w-20")} type="number" value={form.minutes} onChange={(e) => set({ minutes: +e.target.value })} /></label>
        </> : <>
          <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Handelstag</span><input className={field} type="date" value={form.day ?? ""} onChange={(e) => set({ day: e.target.value })} data-testid="mtf-day" /></label>
          <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Sessions</span>
            <select className={field} value={form.sessions} onChange={(e) => set({ sessions: e.target.value as MtfRunRequest["sessions"] })} data-testid="mtf-sessions">
              <option value="London">London</option><option value="NewYork">New York</option><option value="both">London + New York</option>
            </select></label>
        </>}
        <button className="h-[34px] rounded-md bg-grad-brand px-4 text-[13px] font-semibold text-[var(--bg)] disabled:opacity-40" onClick={start} disabled={running || !check || !!blocked} data-testid="mtf-start-btn"
          title={blocked && check ? check.blockers.join(" ") : undefined}>
          {running ? "Läuft … (Ereignisse werden verarbeitet)" : "Backtest starten"}</button>
      </div>
      <div className="flex flex-wrap gap-x-4 gap-y-1 rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2 text-[12px]" data-testid="run-basis">
        <span><span className="text-[var(--fg-dim)]">Rechnet auf </span><b className="text-[var(--fg)]">{form.dataset === "tick-sessions" || form.dataset === "atas-capture" ? "echten Ticks (Einzeltrades in Aufnahme-Reihenfolge)" : form.dataset === "recording" ? "ATAS-Aufnahme" : "synthetischen Ereignissen"}</b></span>
        <span><span className="text-[var(--fg-dim)]">Kosten </span><b className="text-[var(--fg)]">Gebühr je Seite aus dem Gebührenprofil · {form.slippageTicks == null ? "Slippage aus dem Profil" : `${form.slippageTicks} Ticks Slippage`}</b></span>
      </div>
      <details className="text-[11px]"><summary className="cursor-pointer text-[var(--fg-dim)]">Einstellungen</summary>
        <div className="mt-1 flex flex-wrap gap-2">
          <label className="flex items-center gap-1">1m-Delta-Schwelle <input className={cn(field, "w-20")} type="number" value={form.oneMinuteDeltaMin} onChange={(e) => set({ oneMinuteDeltaMin: +e.target.value })} /></label>
          <label className="flex items-center gap-1" title="Vorläufiges Range-Modell – nicht gegen ATAS-4RxV geprüft">Range-Modell: Periode <input className={cn(field, "w-16")} type="number" value={form.rangePeriod} onChange={(e) => set({ rangePeriod: +e.target.value })} /></label>
          <label className="flex items-center gap-1">Startkapital <input className={cn(field, "w-24")} type="number" value={form.initialBalance} onChange={(e) => set({ initialBalance: +e.target.value })} /></label>
        </div></details>
      {err && <p className="text-xs text-[var(--red)]">{err}</p>}
      {form.dataset === "tick-sessions" && <TickSessionList inv={inv} form={form} />}
      <DataCheckPanel check={check} err={checkErr} demo={form.demoWithGenerated} onDemo={(v) => set({ demoWithGenerated: v })} />
    </section>
  );
}

/** Welche Sessions der gewählte Zeitraum enthält – nur „geeignet“ (echte Tick-Reihenfolge, lückenlos) zählt im Ergebnis. */
function TickSessionList({ inv, form }: { inv: TickSessionInventory | null; form: MtfRunRequest }) {
  if (!inv) return <p className="text-[11px] text-[var(--fg-dim)]">Sessions der Mitschnitte werden geprüft …</p>;
  const keys = form.sessions === "both" ? ["London", "NewYork"] : [form.sessions];
  const rows = inv.sessions.filter((x) => keys.includes(x.key) && x.day >= (form.day ?? "") && x.day <= (form.toDay ?? form.day ?? ""));
  const ok = rows.filter((x) => x.status === "geeignet");
  return (
    <div className="rounded-md border border-[var(--line)] bg-[var(--bg-2)] p-2 text-[11px]" data-testid="mtf-tick-sessions">
      <b className="text-[var(--fg)]">{ok.length} geeignete Session{ok.length === 1 ? "" : "s"} im Zeitraum</b>
      <span className="ml-2 text-[var(--fg-dim)]">{inv.rule}</span>
      <ul className="mt-1 space-y-0.5">
        {rows.length === 0 && <li className="text-[var(--fg-dim)]">Keine aufgenommene Session in diesem Zeitraum.</li>}
        {rows.map((x) => (
          <li key={x.id + x.captureId + x.sourceFile} className="tabular-nums">
            <span className="font-semibold" style={{ color: x.status === "geeignet" ? "var(--key)" : "var(--fg-faint)" }}>{x.status}</span>
            {" · "}{x.label} {x.day} · {x.captureId}/{x.sourceFile} · {x.evidence}{x.status === "geeignet" ? "" : ` · ${x.use}`}
          </li>))}
      </ul>
    </div>
  );
}

/** Ergebnisse: gespeicherter Multi-Timeframe-Lauf mit Kennzahlen, Datenprüfung, Entscheidungsspur und Journal. */
export function MtfReportPage({ runId, trade, cand = null, onBack, onReplay, cmp = null, onCompare, onSetup }: { runId: string; trade: number | null; cand?: number | null; onBack: () => void; onReplay: (t: number) => void;
  cmp?: string | null; onCompare?: (runId: string, other: string | null) => void; onSetup?: (runId: string, kv: Record<string, string | null>) => void }) {
  const [run, setRun] = useState<MtfRunResult | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { setRun(null); setErr(null); mtfApi.get(runId).then(setRun).catch((e) => setErr(String(e?.message ?? e))); }, [runId]);
  return (
    <div className="space-y-3" data-testid="mtf-report-page">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="context-bar">
        <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]" data-testid="context-back">← Alle Ergebnisse</button>
        <span className="text-[14px] font-semibold text-[var(--fg)]" data-testid="context-title">{run ? `${run.strategy} · Multi-Timeframe · ${run.dataCheck?.label ?? ""}` : "Multi-Timeframe-Lauf"}</span>
      </div>
      {err && <p className="text-[12px] text-[var(--red)]">{err}</p>}
      {!run && !err && <p className="text-[12px] text-[var(--fg-dim)]">Lade …</p>}
      {run && run.status !== "Completed" && <p className="rounded-lg border border-[var(--red)] bg-[var(--panel)] p-3 text-[12px] text-[var(--red)]" data-testid="mtf-blocked">Lauf {run.status === "Blocked" ? "gesperrt" : run.status}: {run.error}</p>}
      {run && run.status === "Completed" && <MtfOverview run={run} />}
      {run && run.status === "Completed" && run.poiPullback && <PoiPullbackPanel run={run} cand={cand} onSetup={onSetup} />}
      {run && run.status === "Completed" && run.setup && <SetupBacktestPanel run={run} cmp={cmp} onReplay={onReplay} onCompare={onCompare} onSetup={onSetup} selected={{ trade, cand }} />}
      {run && run.status === "Completed" && <MtfReport run={run} selectedTrade={trade} onTrade={onReplay} />}
    </div>
  );
}

/** Replay: Trade-Rewind eines gespeicherten Multi-Timeframe-Laufs. */
export function MtfReplayPage({ runId, trade, onBack, onTrade }: { runId: string; trade: number | null; onBack: () => void; onTrade: (t: number) => void }) {
  const [run, setRun] = useState<MtfRunResult | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { setRun(null); setErr(null); mtfApi.get(runId).then(setRun).catch((e) => setErr(String(e?.message ?? e))); }, [runId]);
  if (err) return <p className="text-[12px] text-[var(--red)]">{err}</p>;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade …</p>;
  if (trade == null || !run.trades[trade]) return (
    <div className="space-y-2 text-[12px]"><p className="text-[var(--fg-dim)]">Kein Trade gewählt – im Ergebnis „Im Replay“ anklicken.</p>
      <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] text-[var(--cyan)]">← Zum Ergebnis</button></div>
  );
  // Setup-Backtest: derselbe Replay wie „Setup ansehen“, ergänzt um Fill, Stop/Ziel und Ausstieg dieses Trades.
  const pcase = run.poiPullback?.cases.find((c) => c.trade?.tradeIndex === trade);
  if (pcase) return (
    <div className="space-y-2" data-testid="mtf-setup-trade-replay">
      <div className="flex flex-wrap items-center gap-2 text-[11px]">
        <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] text-[var(--cyan)]" data-testid="replay-back-result">← Zurück zum Ergebnis</button>
        <b className="text-[13px] text-[var(--fg)]">Trade #{trade + 1} · Kandidat #{pcase.id} {pcase.direction} {pcase.situation} · {run.poiPullback!.variant} · {run.dataCheck?.label}</b>
        <span className="rounded border px-1.5 font-semibold" style={{ borderColor: "var(--gold)", color: "var(--gold)" }}>{run.runKind}</span>
      </div>
      <MtfSetupReplay key={`${run.runId}|${pcase.id}`} run={run} pick={{ id: pcase.id }} onJournal={onBack} />
    </div>
  );
  const cand = run.setup?.candidates.find((c) => c.trade?.tradeIndex === trade);
  if (cand) return (
    <div className="space-y-2" data-testid="mtf-setup-trade-replay">
      <div className="flex flex-wrap items-center gap-2 text-[11px]">
        <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] text-[var(--cyan)]">← Ergebnis</button>
        <b className="text-[13px] text-[var(--fg)]">Trade #{trade + 1} · Kandidat #{cand.id} {cand.direction} · {run.setup!.variant} · {run.dataCheck?.label}</b>
        <span className="rounded border px-1.5 font-semibold" style={{ borderColor: "var(--gold)", color: "var(--gold)" }}>{run.runKind}</span>
        <button className="h-[28px] rounded-md border border-[var(--line-2)] px-2.5 text-xs" disabled={trade <= 0} onClick={() => onTrade(trade - 1)}>‹ Trade</button>
        <button className="h-[28px] rounded-md border border-[var(--line-2)] px-2.5 text-xs" disabled={trade >= run.trades.length - 1} onClick={() => onTrade(trade + 1)}>Trade ›</button>
      </div>
      <MtfSetupReplay key={`${run.runId}|${cand.id}`} run={run} pick={{ id: cand.id }} onJournal={onBack} />
    </div>
  );
  return <MtfTradeReplay run={run} trade={trade} onClose={onBack} onTrade={onTrade} />;
}

/** Datenherkunft als eigenes Kennzeichen – getrennt von jeder Aussage über Synchronität. */
export const ORIGIN_COLOR: Record<string, string> = { "Echte Einzeltrades belegt": "var(--cyan)", "Generierte Replay-Ticks": "var(--gold)", "Herkunft unbekannt": "var(--fg-faint)" };
export function OriginChip({ origin, evidence }: { origin?: string; evidence?: string }) {
  const o = origin ?? "Herkunft unbekannt";
  return <span className="rounded border px-1 text-[10px] font-semibold" style={{ borderColor: ORIGIN_COLOR[o] ?? "var(--line-2)", color: ORIGIN_COLOR[o] ?? "var(--fg-dim)" }}
    title={evidence} data-testid="mtf-origin" data-origin={o}>{o}</span>;
}

/** Je Session: Herkunft UND (getrennt) ob 4RxV synchron war. Technisch synchron auf generierten Ticks ist kein Orderflow-Nachweis. */
export function ReadinessPanel({ run }: { run: MtfRunResult }) {
  const segs = run.dataCheck?.segments ?? [];
  const rd = run.readiness ?? [];
  if (rd.length === 0) return null;
  const t = (s: string | null) => (s ? new Date(s).toISOString().slice(11, 23) : "–");
  return (
    <div className="space-y-1 rounded-md border border-[var(--line)] bg-[var(--panel-3)] p-2 text-[11px]" data-testid="mtf-readiness">
      <b className="text-[var(--fg)]">Datenherkunft und 4RxV-Synchronität je Session</b>
      {rd.map((r, i) => {
        const seg = segs.find((s) => s.session === r.session) ?? segs[i];
        const generated = seg?.origin === "Generierte Replay-Ticks";
        const synced = r.rangeSettledAt != null;
        return (
          <div key={r.session + i} className="flex flex-wrap items-center gap-x-2 gap-y-0.5" data-testid={`mtf-readiness-${r.session}`} data-synced={synced}>
            <span className="text-[var(--fg)]">{r.session}</span>
            <OriginChip origin={seg?.origin} evidence={seg?.originEvidence} />
            <span className="rounded border px-1 text-[10px]" style={{ borderColor: synced ? "var(--key)" : "var(--red)", color: synced ? "var(--key)" : "var(--red)" }}>
              4RxV Scale {r.rangeScale}: {synced ? `synchron ab ${t(r.rangeSettledAt)} UTC` : "nicht synchron"}</span>
            <span className="text-[var(--fg-dim)]">erster verlässlicher Tick {r.firstReadyAt ? `${t(r.firstReadyAt)} UTC (Ereignis ${r.firstReadyEvent})` : "keiner"} · 1m ab {t(r.firstCompleteM1Close)} · 5m ab {t(r.firstCompleteM5Close)} · {r.blockedSignals} Einstiege gesperrt</span>
            {generated && synced && <span className="text-[var(--gold)]">technisch synchron auf generierten Ticks – kein Nachweis für echten historischen Orderflow</span>}
          </div>);
      })}
    </div>
  );
}

function DataCheckPanel({ check, err, demo, onDemo }: { check: MtfDataCheck | null; err: string | null; demo: boolean; onDemo: (v: boolean) => void }) {
  if (err) return <p className="text-xs text-[var(--red)]" data-testid="mtf-check-error">Datenprüfung: {err}</p>;
  if (!check) return <p className="text-[11px] text-[var(--fg-dim)]">Datenprüfung läuft …</p>;
  return (
    <div className="space-y-1.5 rounded-md border border-[var(--line)] bg-[var(--panel-3)] p-2 text-[11px]" data-testid="mtf-datacheck" data-runnable={check.runnable} data-demo={check.requiresDemoFlag}>
      <div className="flex flex-wrap items-center gap-2"><b className="text-[var(--fg)]">4 · Datenprüfung: {check.label}</b>
        <span style={{ color: check.runnable ? "var(--key)" : "var(--red)" }}>{check.runnable ? (check.requiresDemoFlag ? "nur als Demonstration startbar" : "startbar") : "nicht startbar"}</span></div>
      {check.blockers.map((b) => <div key={b} className="text-[var(--red)]">⚠ {b}</div>)}
      <ul className="space-y-0.5">{check.statements.map((s) => <li key={s.category + s.text}><span className="mr-1 rounded border border-[var(--line-2)] px-1 text-[10px] text-[var(--fg-faint)]">{s.category}</span>{s.text}</li>)}</ul>
      <div className="flex flex-wrap gap-x-4 gap-y-0.5">{check.requirements.map((r) => <span key={r.need} style={{ color: STATUS_COLOR[r.status] }}>{r.text}</span>)}</div>
      {check.segments.map((s) => <div key={s.id + s.session} className="flex flex-wrap items-center gap-1 text-[var(--fg-dim)]"><OriginChip origin={s.origin} evidence={s.originEvidence} /><span>{s.session} {s.day}: {s.recordingId ?? "synthetisch"} · {s.provenance} · {s.events.toLocaleString("de-DE")} Ereignisse{s.drops ? ` · ⚠ ${s.drops} Drops` : ""}{s.conflict ? ` · ⚠ ${s.conflict}` : ""}</span></div>)}
      {check.requiresDemoFlag && <label className="flex items-center gap-1.5 text-[var(--gold)]"><input type="checkbox" checked={demo} onChange={(e) => onDemo(e.target.checked)} data-testid="mtf-demo" />
        Ich starte ausdrücklich einen Demonstrationslauf auf generierten Replay-Ereignissen (bleibt im Bericht als solcher erkennbar).</label>}
    </div>
  );
}

export function MtfReport({ run, selectedTrade = null, onTrade }: { run: MtfRunResult; selectedTrade?: number | null; onTrade: (t: number) => void }) {
  const rejected = run.traces.filter((t) => t.kind === "kandidat_abgelehnt");
  const [sel, setSel] = useState<number | null>(selectedTrade);
  // Rückkehr aus dem Replay: dieselbe Journalzeile markiert und sichtbar.
  useEffect(() => {
    if (selectedTrade == null) return;
    const h = window.setTimeout(() => document.querySelector(`[data-testid="mtf-trade-${selectedTrade}"]`)?.scrollIntoView({ block: "center" }), 120);
    return () => clearTimeout(h);
  }, [selectedTrade, run.runId]);
  return (
    <div className="mtf-fade space-y-3" data-testid="mtf-report" data-run={run.runId}>
      <section className="rounded-lg border bg-[var(--panel)] p-3 space-y-2" style={{ borderColor: run.isDemonstration ? "var(--gold)" : "var(--line)" }}>
        <div className="flex flex-wrap items-center gap-2">
          <b className="text-[13px] text-[var(--fg)]">{run.strategy} · {run.dataCheck?.label}</b>
          <span className="rounded border px-1.5 text-[11px] font-semibold" style={{ borderColor: "var(--gold)", color: "var(--gold)" }} data-testid="mtf-runkind">{run.runKind}</span>
          <span className="text-[11px] text-[var(--fg-dim)]">Lauf {run.runId} · {run.createdUtc.slice(0, 19).replace("T", " ")} UTC · {run.trades.length} Trades · {run.events.toLocaleString("de-DE")} Ereignisse</span>
        </div>
        <ReadinessPanel run={run} />
        <div className="text-[10px] text-[var(--fg-faint)]">Brutto {money(run.grossPnL)} · Gebühren {money(run.fees)} ({money(run.feePerSide)} je Seite, Slippage {run.slippageTicks} Tick) · Position am Ende {run.finalPosition}{run.openValuation ? ` (offene Bewertung ${money(run.openValuation)}, nicht gebucht)` : ""} · Fingerabdruck {run.fingerprint}</div>
        <details className="text-[11px]"><summary className="cursor-pointer text-[var(--fg-dim)]">Datenqualität, Verarbeitungsreihenfolge, Parameter</summary>
          <div className="mt-1 space-y-1 text-[var(--fg-dim)]">
            {run.dataCheck?.statements.map((s) => <div key={s.text}><b>{s.category}:</b> {s.text}</div>)}
            <div><b>Reihenfolge:</b> {run.processingOrder}</div>
            <div><b>Parameter ({run.strategyVersion}):</b> {Object.entries(run.parameters).map(([k, v]) => `${k} = ${v}`).join(" · ")}</div>
            {run.notes.map((n) => <div key={n}>{n}</div>)}
          </div></details>
      </section>

      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[11px]" data-testid="mtf-journal">
        <b className="text-[12px] text-[var(--fg)]">Journal ({run.trades.length} Trades) – Erklärung aus der gespeicherten Entscheidungsspur</b>
        <div className="mt-1 max-h-[420px] overflow-y-auto">
          <table className="w-full font-mono"><thead className="sticky top-0 bg-[var(--panel)] text-left text-[var(--fg-faint)]"><tr>{["#", "Seite", "Einstieg", "Ausstieg", "Netto", "Signal → Fill (Ereignis)", ""].map((h) => <th key={h} className="pr-2 font-normal">{h}</th>)}</tr></thead>
            <tbody>{run.trades.map((t) => (
              <tr key={t.index} onClick={() => setSel(t.index === sel ? null : t.index)} className={cn("mtf-row cursor-pointer align-top", sel === t.index && "mtf-row-selected")} data-testid={`mtf-trade-${t.index}`} data-selected={sel === t.index}>
                <td className="pr-2">{t.index + 1}</td><td className="pr-2">{t.side}</td>
                <td className="pr-2">{t.entryTimeUtc.slice(11, 23)} @ {t.entryPrice}</td><td className="pr-2">{t.exitTimeUtc.slice(11, 23)} @ {t.exitPrice}</td>
                <td className={cn("pr-2", pnl(t.netPnL))}>{money(t.netPnL)}</td>
                <td className="pr-2">{t.signalEvent ?? "–"} → {t.entryFillEvent ?? "–"} · {t.exitSignalEvent ?? "–"} → {t.exitFillEvent ?? "–"}</td>
                <td><button className={cn(btn, "border-[var(--cyan)]")} disabled={t.signalEvent == null} title={t.signalEvent == null ? "damals nicht aufgezeichnet" : ""}
                  onClick={(e) => { e.stopPropagation(); onTrade(t.index); }} data-testid={`mtf-replay-${t.index}`}>Im Replay</button></td>
              </tr>))}</tbody></table>
        </div>
        {sel != null && run.trades[sel] && <div className="mt-2 rounded-md border border-[var(--cyan)] p-2 text-[var(--fg-dim)]" data-testid="mtf-explanation">{run.trades[sel].explanation}</div>}
      </section>

      <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[11px]" data-testid="mtf-rejected">
        <b className="text-[12px] text-[var(--fg)]">Beinahe-Einstiege ({rejected.length}) – Trigger erfüllt, abgelehnt mit dem tatsächlichen Grund</b>
        <div className="mt-1 max-h-[220px] overflow-y-auto space-y-0.5">{rejected.slice(0, 50).map((r) => <RejectedLine key={r.id} r={r} />)}</div>
      </section>
    </div>
  );
}

function RejectedLine({ r }: { r: DecisionTrace }) {
  return <div className="font-mono text-[var(--fg-dim)]">#{r.eventIndex} {r.marketTime.slice(11, 23)} · {r.checks.filter((c) => c.result !== "erfüllt").map((c) => `${c.rule}: ${c.result} (${c.actual} | Soll ${c.expected})`).join("; ")}</div>;
}
