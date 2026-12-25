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
import { MTF_STRATEGIES, MtfReportPage, MtfReplayPage, MtfStart } from "@/components/mtf/MtfBacktest";
import { AtasParityReplay } from "@/components/mtf/AtasParityReplay";
import { StartCReplay } from "@/components/mtf/StartCReplay";
import { SetupObserverPage } from "@/components/mtf/MtfSetupReplay";
import { mtfApi, type MtfRunIndexEntry } from "@/lib/mtfApi";
import { ClassicOverview } from "@/components/results/ClassicOverview";
import { SessionOverview } from "@/components/results/TickRunOverview";
import { SearchReportPage } from "@/components/results/SearchReport";
import { GenesisReport } from "@/components/results/GenesisReport";
import { GenesisReplay } from "@/components/chartreplay/GenesisReplay";
import { GenesisTradeReplay } from "@/components/chartreplay/GenesisTradeReplay";
import { GT_ID_RE, GT_STUDY_RE } from "@/lib/genesisTrades";
import { GEN_SLUG_RE, ledgerApi, sourceTag, VERDICT_LABEL, type LedgerItem } from "@/lib/genesisLedger";
import { robustnessApi, type SearchRunSummary } from "@/lib/robustnessApi";
import { OrderflowVariantReport, type OfReportState } from "@/components/results/OrderflowVariantReport";
import { OFV_STRATEGY, OrderflowVariantStart } from "@/components/results/OrderflowVariantStart";
import { CandleTradeReplay } from "@/components/chartreplay/CandleTradeReplay";
import { ofvApi, type OfGroup, type OfRunSummary, type OfSession } from "@/lib/ofvApi";
import { PoiMomentumReport, type PoiReportState } from "@/components/results/PoiMomentumReport";
import { PoiTradeReplay } from "@/components/chartreplay/PoiTradeReplay";
import { poiApi, type PoiMode, type PoiPlan, type PoiRunSummary, type PoiSession } from "@/lib/poiApi";
import { NYPOC_STRATEGY, NyPocStart } from "@/components/results/NyPocStart";
import { NYPOC_TABS, NyPocReport, type NyPocTab } from "@/components/results/NyPocReport";
import { NyPocTradeReplay } from "@/components/chartreplay/NyPocTradeReplay";
import { nypocApi, type NyPocRunSummary } from "@/lib/nypocApi";
import { SCALP_TABS, ScalpReport, type ScalpState, type ScalpTab } from "@/components/results/ScalpReport";
import { ScalpTradeReplay } from "@/components/chartreplay/ScalpTradeReplay";
import { SP_KINDS, SP_TABS, SmartPoiReport, type SpKind, type SpState, type SpTab } from "@/components/results/SmartPoiReport";
import { SmartPoiReplay } from "@/components/chartreplay/SmartPoiReplay";
import { OrderflowV2Report, V2_TABS, type V2Kind, type V2State, type V2Tab } from "@/components/results/OrderflowV2Report";
import { OrderflowV2Replay } from "@/components/chartreplay/OrderflowV2Replay";
import { OFV2_STRATEGY, OrderflowV2Start } from "@/components/results/OrderflowV2Start";
import { ofv2Api, type OfV2AccountKey, type OfV2RunSummary } from "@/lib/ofv2Api";
import { DailyMgmtReport, DTM_TABS, type DtmState, type DtmTab } from "@/components/results/DailyMgmtReport";
import { DTM_STRATEGY, DailyMgmtStart } from "@/components/results/DailyMgmtStart";
import { LUCID_STRATEGY, LucidFlexStart } from "@/components/results/LucidFlexStart";
import { TRADER_STRATEGY, LucidTraderStart } from "@/components/results/LucidTraderStart";
import { LT_TABS, LucidTraderReport, type LtState, type LtTab } from "@/components/results/LucidTraderReport";
import { L21_TABS, Lucid21Report, type L21State, type L21Tab } from "@/components/results/Lucid21Report";
import { l21Api, type L21RunSummary } from "@/lib/l21Api";
import { Eval30Report, type E30State } from "@/components/results/Eval30Report";
import { H14Report, type H14State } from "@/components/results/H14Report";
import { X30Report, type X30State } from "@/components/results/X30Report";
import { x30Api, type X30RunSummary } from "@/lib/x30Api";
import { LimReport, type LimState } from "@/components/results/LimReport";
import { limApi, type LimRunSummary } from "@/lib/limApi";
import { Eval60Report, type E60State } from "@/components/results/Eval60Report";
import type { MoneyState } from "@/components/results/Eval60Money";
import type { FwState } from "@/components/results/ForwardSection";
import { e60Api, type E60RunSummary } from "@/lib/e60Api";
import { h14Api, type H14RunSummary } from "@/lib/h14Api";
import { e30Api, type E30RunSummary } from "@/lib/e30Api";
import { LucidV3Report, V3_TABS, type V3State, type V3Tab } from "@/components/results/LucidV3Report";
import { lv3Api, type V3RunSummary } from "@/lib/lv3Api";
import { ConfluenceReport, CS_TABS, type CsState, type CsTab, type CsJFilter } from "@/components/results/ConfluenceReport";
import { cs1Api, type CsRunSummary } from "@/lib/cs1Api";
import { PoiPullbackReport, type PpState, type PpTab, type PpFilter } from "@/components/results/PoiPullbackReport";
import { pp1Api, type PpmRunSummary } from "@/lib/pp1Api";
import { traderApi, type TrRunSummary } from "@/lib/traderApi";
import { LF_TABS, LucidFlexReport, type LfState, type LfTab } from "@/components/results/LucidFlexReport";
import { lucidApi, type LucidRunSummary } from "@/lib/lucidApi";
import { dtmApi, type DtmRunSummary } from "@/lib/dtmApi";
import { SP_EXITS, SP_STRATEGIES, smartPoiApi, type SpAccountKey, type SpExitId, type SpRunSummary } from "@/lib/smartPoiApi";
import { SCALP_PLANS, scalpApi, type ScalpAccountKey, type ScalpPlanId, type ScalpRunSummary } from "@/lib/scalpApi";

/** Zeitraum/Datenart eines Tick-Laufs aus seinem Datensatz-Etikett („Echte Tick-Sessions 2026-12-03–2026-12-03 · London · …“). */
function mtfPeriod(label: string | null): { period: string; sessions: string; data: string } {
  const l = label ?? "";
  const m = l.match(/(\d{4}-\d{2}-\d{2})[–-](\d{4}-\d{2}-\d{2})/);
  const period = m ? (m[1] === m[2] ? m[1] : `${m[1]} – ${m[2]}`) : l === "synthetic" ? "synthetisch" : l.startsWith("Paper") ? "Paper" : "Aufnahme";
  const sessions = /London/.test(l) && /New ?York|NY/.test(l) ? "London + New York" : /London/.test(l) ? "London" : /New ?York|NY/.test(l) ? "New York" : "–";
  const data = /Tick/.test(l) ? "echte Ticks" : l === "synthetic" ? "synthetisch" : l.startsWith("Paper") ? "Paper" : "Ticks";
  return { period, sessions, data };
}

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
    if (view === "replay" && !q.get("run") && !q.get("srun") && !q.get("gen") && !q.get("gtr")) writeLs(LAST_REPLAY_KEY, JSON.stringify({ day: q.get("day"), sess: q.get("sess"), chart: q.get("chart") }));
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
          {view === "backtest" && (q.get("data") === "ofv"
            ? <OrderflowVariantStart onOpen={(id, s) => go("results", { ofv: id, osess: s })}
                strategySelect={<Field label="Strategie"><Select value={OFV_STRATEGY.id} onChange={(v) => patch({ data: dataOf(v) })} testid="bt-strategy"
                  options={TOP_STRATEGIES} /></Field>} />
            : q.get("data") === "nypoc"
            ? <NyPocStart onOpen={(id) => go("results", { nypoc: id })}
                strategySelect={<Field label="Strategie"><Select value={NYPOC_STRATEGY.id} onChange={(v) => patch({ data: dataOf(v) })} testid="bt-strategy" options={TOP_STRATEGIES} /></Field>} />
            : q.get("data") === "ofv2"
            ? <OrderflowV2Start onOpen={(id) => go("results", { v2: id })}
                strategySelect={<Field label="Strategie"><Select value={OFV2_STRATEGY.id} onChange={(v) => patch({ data: dataOf(v) })} testid="bt-strategy" options={TOP_STRATEGIES} /></Field>} />
            : q.get("data") === "dtm"
            ? <DailyMgmtStart onOpen={(id) => go("results", { dtm: id })}
                strategySelect={<Field label="Strategie"><Select value={DTM_STRATEGY.id} onChange={(v) => patch({ data: dataOf(v) })} testid="bt-strategy" options={TOP_STRATEGIES} /></Field>} />
            : q.get("data") === "lucid"
            ? <LucidFlexStart onOpen={(id) => go("results", { lf: id })}
                strategySelect={<Field label="Strategie"><Select value={LUCID_STRATEGY.id} onChange={(v) => patch({ data: dataOf(v) })} testid="bt-strategy" options={TOP_STRATEGIES} /></Field>} />
            : q.get("data") === "ltr"
            ? <LucidTraderStart onOpen={(id) => go("results", { lt: id })} onOpen21={(id) => go("results", { l21: id })} onOpenE30={(id) => go("results", { e30: id })} onOpenV3={(id) => go("results", { lv3: id })} onOpenCs={(id) => go("results", { cs1: id })}
                strategySelect={<Field label="Strategie"><Select value={TRADER_STRATEGY.id} onChange={(v) => patch({ data: dataOf(v) })} testid="bt-strategy" options={TOP_STRATEGIES} /></Field>} />
            : q.get("data") === "mtf"
            ? <MtfStart initialStrategy={q.get("ms")} onStarted={(id) => go("results", { mrun: id })} onLeave={() => patch({ data: null, ms: null })} />
            : <BacktestView sessions={q.get("data") === "sessions"} onSessions={(on) => patch({ data: on ? "sessions" : null })} onMtf={(id) => patch({ data: "mtf", ms: id ?? null })} onOfv={() => patch({ data: "ofv" })} onNyPoc={() => patch({ data: "nypoc" })} onOfv2={() => patch({ data: "ofv2" })} onDtm={() => patch({ data: "dtm" })} onLucid={() => patch({ data: "lucid" })} onTrader={() => patch({ data: "ltr" })} />)}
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
  const gtr = q.get("gtr");
  if (gtr && GT_STUDY_RE.test(gtr)) {
    // GENESIS-Trade-Replay (exportierte Forschungs-Trades, Tick für Tick). „Zurück“ führt zur Forschungsseite derselben Studie.
    const gtid = q.get("gtid");
    return <GenesisTradeReplay study={gtr} id={gtid && GT_ID_RE.test(gtid) ? gtid : null}
      onBack={() => navigate(`/forschung?study=${encodeURIComponent(gtr)}`)} onPick={(id) => patch({ gtid: id })} />;
  }
  const gen = q.get("gen");
  if (gen && GEN_SLUG_RE.test(gen)) {
    const gday = q.get("gday"), gt = q.get("gt");
    const backTo = () => { const p = new URLSearchParams(q); p.set("view", "results"); p.delete("gday"); p.delete("gt"); navigate(`/backtesting?${p}`); };
    return <GenesisReplay slug={gen} day={gday && /^\d{4}-\d{2}-\d{2}$/.test(gday) ? gday : null} n={gt && /^\d+$/.test(gt) ? Number(gt) : null}
      onBack={backTo} onPick={(d, n) => patch({ gday: d, gt: n == null ? null : String(n) })} />;
  }
  const run = q.get("run"), srun = q.get("srun"), mrun = q.get("mrun");
  const tradeRaw = q.get("trade");
  const trade = tradeRaw != null && /^\d+$/.test(tradeRaw) ? Number(tradeRaw) : null;
  const spoi = q.get("spoi"), sprid = q.get("rid"), spc = q.get("spc");
  if (spoi && ((sprid && /^\d+$/.test(sprid)) || spc)) {
    // Smart POI: Trade (rid) oder abgelehntes/verworfenes Signal (spc). „Zurück“ führt zum selben Bericht.
    const backTo = () => { const p = new URLSearchParams(q); p.set("view", "results"); navigate(`/backtesting?${p}`); };
    const sp = spParams(q);
    return <SmartPoiReplay key={`${spoi}-${sp.strategy}-${sp.variant}-${sp.exit}-${sprid}-${spc}`} runId={spoi} strategy={sp.strategy} variant={sp.variant} exit={sp.exit}
      rid={sprid && /^\d+$/.test(sprid) ? Number(sprid) : null} ckey={spc} onBack={backTo} onTrade={(r) => patch({ rid: String(r), spc: null })} />;
  }
  const v2 = q.get("v2"), v2s = q.get("v2s");
  if (v2 && v2s && /^\d+$/.test(v2s)) {
    // Smart Orderflow V2: Signal/Trade einer Konfiguration. „Zurück“ führt zum selben Bericht (Tab, Konfiguration, Filter).
    const backTo = () => { const p = new URLSearchParams(q); p.set("view", "results"); navigate(`/backtesting?${p}`); };
    const st = v2Params(q);
    const dtm = q.get("dtm");
    return <OrderflowV2Replay key={`${v2}-${st.config}-${v2s}-${dtm ?? ""}`} runId={v2} config={st.config} signal={Number(v2s)} onBack={backTo} onSignal={(id) => patch({ v2s: String(id) })}
      dtm={dtm && /^dtm-[0-9-]+$/.test(dtm) ? { runId: dtm, rule: q.get("dr") && /^(D\d{1,2}|ST1)$/.test(q.get("dr")!) ? q.get("dr")! : "ST1" } : null} />;
  }
  const scalp = q.get("scalp"), srid = q.get("rid");
  if (scalp && srid && /^\d+$/.test(srid)) {
    // Trade des MNQ Orderflow Scalpers: „Zurück“ führt zum selben Bericht (Tab, Variante, Plan).
    const backTo = () => { const p = new URLSearchParams(q); p.set("view", "results"); navigate(`/backtesting?${p}`); };
    const plan = (SCALP_PLANS.some((x) => x.id === q.get("splan")) ? q.get("splan") : "fixed") as ScalpPlanId;
    return <ScalpTradeReplay key={`${scalp}-${q.get("svar")}-${plan}-${srid}`} runId={scalp} variant={q.get("svar") ?? "combo"} plan={plan} rid={Number(srid)} onBack={backTo} onTrade={(r) => patch({ rid: String(r) })} />;
  }
  const nypoc = q.get("nypoc"), nrid = q.get("rid");
  if (nypoc && nrid && /^\d+$/.test(nrid)) {
    // Trade von NY POC REACTION V1: „Zurück“ führt zum selben Bericht und Tab.
    const backTo = () => { const p = new URLSearchParams(q); p.set("view", "results"); navigate(`/backtesting?${p}`); };
    return <NyPocTradeReplay key={`${nypoc}-${nrid}`} runId={nypoc} rid={Number(nrid)} onBack={backTo} onTrade={(r) => patch({ rid: String(r) })} />;
  }
  const poi = q.get("poi"), prid = q.get("rid");
  if (poi && prid && /^\d+$/.test(prid)) {
    // Trade aus „Momentum am Preislevel“: Zone, VWAP, Einstieg, Initialstop und Stopänderungen auf einer Uhr; „Zurück“ stellt die Auswahl wieder her.
    const backTo = () => { const p = new URLSearchParams(q); p.set("view", "results"); p.delete("plan"); navigate(`/backtesting?${p}`); };
    const plan: PoiPlan = q.get("plan") === "fix2r" ? "fix2r" : "trailing";
    return <PoiTradeReplay key={`${poi}-${prid}`} runId={poi} rid={Number(prid)} plan={plan} onPlan={(p) => patch({ plan: p })} onBack={backTo} />;
  }
  const ofv = q.get("ofv"), ocid = q.get("cid");
  if (ofv && ocid && /^\d+$/.test(ocid)) {
    // Trade eines Variantenlaufs (Orderflow am 1m-Schluss) in allen Charts; „Zurück“ stellt Variante, Session, Gruppe und Zeile wieder her.
    const backTo = () => navigate(`/backtesting?${new URLSearchParams({ view: "results", ofv, var: q.get("back") ?? q.get("var") ?? "l5-preis", osess: q.get("osess") ?? "Beide",
      ...(q.get("grp") ? { grp: q.get("grp")! } : {}), cid: ocid })}`);
    return <CandleTradeReplay key={`${ofv}-${q.get("var")}-${ocid}`} runId={ofv} variant={q.get("var") ?? "l5-preis"} tradeVariant={q.get("tv")} cid={Number(ocid)} onBack={backTo} onJournal={backTo} />;
  }
  const startc = q.get("startc");
  if (startc) {
    // 4RxV-Start C: offene Kerze einmal aus ATAS, danach nur Rohtrades; Tick für Tick ATAS | Strategieeingang | Differenz (Diagnose, keine Orders).
    const sct = q.get("sct");
    return <StartCReplay capture={startc} at={q.get("scat") ?? "2026-11-27T14:47:30Z"} tick={sct && /^\d+$/.test(sct) ? Number(sct) : null}
      onTick={(t) => patch({ sct: String(t) })} onBack={() => patch({ startc: null, scat: null, sct: null })} />;
  }
  const setup = q.get("setup");
  if (setup != null) {
    // Setup-Beobachter: gespeicherte Regel-Entscheidungen Tick für Tick (read-only, keine Orders, keine Fills).
    const sid = q.get("sid");
    return <SetupObserverPage runId={setup === "list" ? null : setup} sid={sid && /^\d+$/.test(sid) ? Number(sid) : null} at={q.get("sat")} review={q.get("rv") === "1"}
      backLabel={q.get("back") ? "← Zum Ergebnis" : undefined} onPick={(kv) => patch(kv)} onBack={() => {
        // Aus „Ergebnisse“ geöffnet: zurück zum Lauf und zur selben Kandidatenzeile; sonst zum freien Replay.
        const from = q.get("back");
        if (from) navigate(`/backtesting?${new URLSearchParams({ view: "results", mrun: from, ...(sid ? { cand: sid } : {}) })}`);
        else patch({ setup: null, sid: null, sat: null });
      }} />;
  }
  const parity = q.get("parity");
  if (parity != null) {
    // ATAS-Abgleich: „Das zeigte ATAS | Das erhielt die Strategie | Das ist die Abweichung“ (Diagnose, keine Orders).
    return <AtasParityReplay reportId={parity === "list" ? null : parity} pick={q.get("pt")}
      onReport={(id) => patch({ parity: id ?? "list", pt: null })} onPick={(p) => patch({ pt: p })} onBack={() => patch({ parity: null, pt: null })} />;
  }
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
    <div className="space-y-2">
    <details className="group flex justify-end text-[12px]" data-testid="replay-diagnose">
      <summary className="ml-auto w-fit cursor-pointer select-none list-none rounded-md border border-[var(--line-2)] px-3 py-1 text-[var(--fg-dim)] hover:text-[var(--fg)]">Weitere Ansichten ▾</summary>
      <div className="mt-1 flex justify-end gap-2"><button onClick={() => patch({ setup: "list" })} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-semibold text-[var(--cyan)]" data-testid="open-setup">Setup ansehen</button><button onClick={() => patch({ startc: "20261127-143929", scat: "2026-11-27T14:47:30Z", sct: "41164" })} className="h-8 rounded-md border border-[var(--line-2)] px-3 text-[12px] text-[var(--fg)]" data-testid="open-startc">4RxV-Start C (27.11. NY, Diagnose)</button><button onClick={() => patch({ parity: "list" })} className="h-8 rounded-md border border-[var(--line-2)] px-3 text-[12px] text-[var(--fg)]" data-testid="open-atas-parity">ATAS-Abgleich (Diagnose)</button></div>
    </details>
    <SessionsReplay runId={srun} day={q.get("day")} trade={trade}
      sess={sessRaw && SESSION_CHOICES.includes(sessRaw) ? sessRaw : "both"}
      chart={chartRaw && CHART_KINDS.includes(chartRaw) ? chartRaw : "5m"}
      onParams={(kv) => patch(kv)}
      context={srun ? { onBack: () => navigate(reportLink("srun", srun, trade)) } : null} />
    </div>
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
  const search = q.get("search");
  if (search) return <SearchReportPage key={search} runId={search} onBack={back} />;
  const gen = q.get("gen");
  if (gen && GEN_SLUG_RE.test(gen)) {
    // GENESIS-Forschungsvariante (Ledger) als vollständiger Bericht; Replay springt auf denselben Tag/Trade.
    const gcmp = q.get("gcmp");
    return <GenesisReport slug={gen} cmp={gcmp && GEN_SLUG_RE.test(gcmp) ? gcmp : null} onBack={back}
      onSlug={(x) => patch({ gen: x, gcmp: q.get("gcmp") === x ? null : q.get("gcmp") })} onCmp={(x) => patch({ gcmp: x })}
      onReplay={(d, n) => go("replay", { gen, gday: d, gt: String(n), gcmp: null })} />;
  }
  const lt = q.get("lt");
  if (lt && /^ltr-[0-9-]+$/.test(lt)) {
    const st = ltParams(q);
    return <LucidTraderReport key={lt} runId={lt} state={st} onBack={back}
      onChartReplay={(src, id) => { const p = new URLSearchParams(q); p.set("view", "replay"); p.set("v2", src); p.set("v2c", "s1-ny-poc"); p.set("v2s", String(id)); navigate(`/backtesting?${p}`); }}
      onState={(x) => patch({ ...(x.tab ? { lttab: x.tab === "account" ? null : x.tab } : {}), ...(x.scenario ? { lts: x.scenario === "A-R0-3" ? null : x.scenario } : {}),
        ...(x.mode ? { ltm: x.mode === "OpenSure" ? null : x.mode } : {}), ...(x.start !== undefined ? { ltd: x.start } : {}), ...(x.payout ? { ltp: x.payout === "P0" ? null : x.payout } : {}),
        ...(x.step !== undefined ? { lte: x.step == null ? null : String(x.step) } : {}), ...(x.x !== undefined ? { ltx: x.x || null } : {}) })} />;
  }
  const pp1 = q.get("pp1");
  if (pp1 && /^pp1-[0-9-]+$/.test(pp1)) {
    return <PoiPullbackReport key={pp1} runId={pp1} state={ppParams(q)} onBack={back}
      onState={(x) => patch({ ...(x.tab ? { pp1tab: x.tab === "uebersicht" ? null : x.tab } : {}), ...(x.f ? { pp1f: x.f === "haupt" ? null : x.f } : {}),
        ...(x.c !== undefined ? { pp1c: x.c == null ? null : String(x.c) } : {}), ...(x.d !== undefined ? { pp1d: x.d } : {}),
        ...(x.rv !== undefined ? { pp1rv: x.rv ? "1" : null } : {}), ...(x.pr !== undefined ? { pp1pr: x.pr ? "1" : null } : {}) })} />;
  }
  const cs1 = q.get("cs1");
  if (cs1 && /^cs1-[0-9-]+$/.test(cs1)) {
    return <ConfluenceReport key={cs1} runId={cs1} state={csParams(q)} onBack={back}
      onState={(x) => patch({ ...(x.tab ? { cs1tab: x.tab === "konto" ? null : x.tab } : {}), ...(x.v ? { cs1v: x.v === "H2" ? null : x.v } : {}),
        ...(x.x ? { cs1x: x.x === "E2" ? null : x.x } : {}), ...(x.q != null ? { cs1q: x.q === 10 ? null : String(x.q) } : {}), ...(x.h != null ? { cs1h: x.h === 21 ? null : String(x.h) } : {}),
        ...(x.start !== undefined ? { cs1d: x.start } : {}), ...(x.day !== undefined ? { cs1t: x.day } : {}), ...(x.replay !== undefined ? { cs1r: x.replay } : {}),
        ...(x.step !== undefined ? { cs1s: x.step == null ? null : String(x.step) } : {}), ...(x.sel !== undefined ? { cs1g: x.sel } : {}),
        ...(x.jf ? { cs1k: x.jf === "alle" ? null : x.jf } : {}), ...(x.minute != null ? { cs1m: x.minute === 10 ? null : String(x.minute) } : {}),
        ...(x.js ? { cs1n: x.js === "alle" ? null : x.js } : {}), ...(x.jc ? { cs1c: x.jc === "alle" ? null : x.jc } : {}) })} />;
  }
  const lv3 = q.get("lv3");
  if (lv3 && /^lv3-[0-9-]+$/.test(lv3)) {
    return <LucidV3Report key={lv3} runId={lv3} state={lv3Params(q)} onBack={back}
      onState={(x) => patch({ ...(x.tab ? { lv3tab: x.tab === "konto" ? null : x.tab } : {}), ...(x.combo ? { lv3c: x.combo === "A" ? null : x.combo } : {}),
        ...(x.variant ? { lv3v: x.variant === "D0" ? null : x.variant } : {}), ...(x.qty != null ? { lv3q: x.qty === 3 ? null : String(x.qty) } : {}),
        ...(x.slip != null ? { lv3p: x.slip === 1 ? null : String(x.slip) } : {}), ...(x.wh != null ? { lv3w: x.wh === 21 ? null : String(x.wh) } : {}),
        ...(x.start !== undefined ? { lv3d: x.start } : {}), ...(x.day !== undefined ? { lv3t: x.day } : {}), ...(x.replay !== undefined ? { lv3r: x.replay } : {}),
        ...(x.step !== undefined ? { lv3s: x.step == null ? null : String(x.step) } : {}), ...(x.nodelta !== undefined ? { lv3x: x.nodelta ? "p" : null } : {}) })} />;
  }
  const e60 = q.get("e60");
  if (e60 && /^e60-[0-9-]+$/.test(e60)) {
    return <Eval60Report key={e60} runId={e60} state={e60Params(q)} onBack={back}
      onState={(x) => patch({ ...(x.model ? { e60m: x.model === "B-R0" ? null : x.model } : {}), ...(x.slip != null ? { e60s: x.slip === 1 ? null : String(x.slip) } : {}),
        ...(x.h != null ? { e60h: x.h === 60 ? null : String(x.h) } : {}), ...(x.view ? { e60v: x.view === "alle" ? null : x.view } : {}),
        ...(x.part !== undefined ? { e60p: x.part } : {}), ...(x.acc !== undefined ? { e60a: x.acc } : {}) })}
      money={moneyParams(q)} onMoney={(x) => patch(moneyPatch(x))} fw={fwParams(q)} onFw={(x) => patch(fwPatch(x))} />;
  }
  const lim = q.get("lim");
  if (lim && /^lim-[0-9-]+$/.test(lim)) {
    return <LimReport key={lim} runId={lim} state={limParams(q)} onBack={back} onState={(x) => patch({ ...(x.slip != null ? { lims: x.slip === 1 ? null : String(x.slip) } : {}) })} />;
  }
  const x30 = q.get("x30");
  if (x30 && /^x30-[0-9-]+$/.test(x30)) {
    return <X30Report key={x30} runId={x30} state={x30Params(q)} onBack={back} onState={(x) => patch({ ...(x.slip != null ? { x30s: x.slip === 1 ? null : String(x.slip) } : {}) })} />;
  }
  const h14 = q.get("h14");
  if (h14 && /^h14-[0-9-]+$/.test(h14)) {
    return <H14Report key={h14} runId={h14} state={h14Params(q)} onBack={back}
      onState={(x) => patch({ ...(x.slip != null ? { h14s: x.slip === 1 ? null : String(x.slip) } : {}), ...(x.replay !== undefined ? { h14r: x.replay } : {}),
        ...(x.step !== undefined ? { h14st: x.step == null ? null : String(x.step) } : {}) })} />;
  }
  const e30 = q.get("e30");
  if (e30 && /^e30-[0-9-]+$/.test(e30)) {
    return <Eval30Report key={e30} runId={e30} state={e30Params(q)} onBack={back} onOpen60={(id) => go("results", { e60: id })}
      onState={(x) => patch({ ...(x.product ? { e30p: x.product === "Flex" ? null : x.product } : {}), ...(x.slip != null ? { e30s: x.slip === 1 ? null : String(x.slip) } : {}),
        ...(x.model ? { e30m: x.model === "B-R0" ? null : x.model } : {}) })} />;
  }
  const l21 = q.get("l21");
  if (l21 && /^l21-[0-9-]+$/.test(l21)) {
    return <Lucid21Report key={l21} runId={l21} state={l21Params(q)} onBack={back}
      onState={(x) => patch({ ...(x.tab ? { l21tab: x.tab === "konto" ? null : x.tab } : {}), ...(x.h != null ? { l21h: x.h === 21 ? null : String(x.h) } : {}),
        ...(x.qty != null ? { l21q: x.qty === 3 ? null : String(x.qty) } : {}), ...(x.slip != null ? { l21p: x.slip === 1 ? null : String(x.slip) } : {}),
        ...(x.model ? { l21m: x.model === "M4" ? null : x.model } : {}), ...(x.start !== undefined ? { l21d: x.start } : {}), ...(x.day !== undefined ? { l21t: x.day } : {}),
        ...(x.replay !== undefined ? { l21r: x.replay } : {}), ...(x.step !== undefined ? { l21s: x.step == null ? null : String(x.step) } : {}), ...(x.nodelta !== undefined ? { l21x: x.nodelta ? "p" : null } : {}) })} />;
  }
  const lf = q.get("lf");
  if (lf && /^lucid-[0-9-]+$/.test(lf)) {
    const st = lfParams(q);
    return <LucidFlexReport key={lf} runId={lf} state={st} onBack={back}
      onState={(x) => patch({ ...(x.tab ? { lftab: x.tab === "overview" ? null : x.tab } : {}), ...(x.variant ? { lfv: x.variant === "A" ? null : x.variant } : {}),
        ...(x.micros ? { lfz: String(x.micros) } : {}), ...(x.slip ? { lfp: x.slip === 1 ? null : String(x.slip) } : {}), ...(x.mode ? { lfm: x.mode === "offen" ? null : x.mode } : {}),
        ...(x.start !== undefined ? { lfd: x.start } : {}) })} />;
  }
  const dtm = q.get("dtm");
  if (dtm) {
    const st = dtmParams(q);
    return <DailyMgmtReport key={dtm} runId={dtm} state={st} onBack={back}
      onState={(x) => patch({ ...(x.tab ? { dtab: x.tab === "overview" ? null : x.tab } : {}), ...(x.config ? { dc: x.config === "s1-ny-poc" ? null : x.config } : {}),
        ...(x.rule ? { dr: x.rule === "ST1" ? null : x.rule } : {}), ...(x.day !== undefined ? { dday: x.day } : {}), v2: null, v2s: null, v2c: null })}
      onReplay={(src, config, signal) => { const p = new URLSearchParams(q); p.set("view", "replay"); p.set("v2", src); p.set("v2c", config); p.set("v2s", String(signal)); p.set("dr", st.rule); navigate(`/backtesting?${p}`); }} />;
  }
  const v2 = q.get("v2");
  if (v2) {
    const st = v2Params(q);
    return <OrderflowV2Report key={v2} runId={v2} state={st} onBack={back}
      onState={(x) => patch({ ...(x.tab ? { v2tab: x.tab === "overview" ? null : x.tab } : {}), ...(x.config ? { v2c: x.config === "router" ? null : x.config } : {}),
        ...(x.account ? { v2acc: x.account === "Beide" ? null : x.account } : {}), ...(x.kind ? { v2k: x.kind === "all" ? null : x.kind } : {}), v2s: null })}
      onReplay={(config, signal) => { const p = new URLSearchParams(q); p.set("view", "replay"); if (config === "router") p.delete("v2c"); else p.set("v2c", config); p.set("v2s", String(signal)); navigate(`/backtesting?${p}`); }} />;
  }
  const spoi = q.get("spoi");
  if (spoi) {
    const st = spParams(q);
    const toReplay = (s: string, v: string, x: string, kv: Record<string, string>) => {
      const p = new URLSearchParams(q); p.set("view", "replay"); p.set("sps", s); p.set("spv", v); p.set("spx", x); p.delete("rid"); p.delete("spc");
      for (const [k, val] of Object.entries(kv)) p.set(k, val);
      navigate(`/backtesting?${p}`);
    };
    return <SmartPoiReport key={spoi} runId={spoi} state={st} onBack={back}
      onState={(x) => patch({ ...(x.tab ? { sptab: x.tab === "overview" ? null : x.tab } : {}), ...(x.strategy ? { sps: x.strategy } : {}), ...(x.variant ? { spv: x.variant } : {}),
        ...(x.exit ? { spx: x.exit } : {}), ...(x.account ? { spacc: x.account === "Beide" ? null : x.account } : {}), ...(x.kind ? { spk: x.kind === "all" ? null : x.kind } : {}), rid: null, spc: null })}
      onTrade={(s, v, x, rid) => toReplay(s, v, x, { rid: String(rid) })} onCandidate={(s, v, x, key) => toReplay(s, v, x, { spc: key })} />;
  }
  const scalp = q.get("scalp");
  if (scalp) {
    const st: ScalpState = {
      tab: (SCALP_TABS.some((t) => t.key === q.get("stab")) ? q.get("stab") : "compare") as ScalpTab, variant: q.get("svar") ?? "combo",
      plan: (SCALP_PLANS.some((x) => x.id === q.get("splan")) ? q.get("splan") : "fixed") as ScalpPlanId,
      account: (["Beide", "London", "NewYork"].includes(q.get("sacc") ?? "") ? q.get("sacc") : "Beide") as ScalpAccountKey,
    };
    return <ScalpReport key={scalp} runId={scalp} state={st} onBack={back}
      onState={(x) => patch({ ...(x.tab ? { stab: x.tab === "compare" ? null : x.tab } : {}), ...(x.variant ? { svar: x.variant } : {}), ...(x.plan ? { splan: x.plan === "fixed" ? null : x.plan } : {}), ...(x.account ? { sacc: x.account === "Beide" ? null : x.account } : {}), rid: null })}
      onReplay={(v, pl, rid) => { const p = new URLSearchParams(q); p.set("view", "replay"); p.set("svar", v); if (pl === "fixed") p.delete("splan"); else p.set("splan", pl); p.set("rid", String(rid)); navigate(`/backtesting?${p}`); }} />;
  }
  const nypoc = q.get("nypoc");
  if (nypoc) {
    const tab = (NYPOC_TABS.some((t) => t.key === q.get("ntab")) ? q.get("ntab") : "overview") as NyPocTab;
    return <NyPocReport key={nypoc} runId={nypoc} tab={tab} onTab={(t) => patch({ ntab: t === "overview" ? null : t, rid: null })} onBack={back}
      onOpenRun={(id) => go("results", { nypoc: id })}
      onReplay={(rid) => { const p = new URLSearchParams(q); p.set("view", "replay"); p.set("rid", String(rid)); navigate(`/backtesting?${p}`); }} />;
  }
  const poi = q.get("poi");
  if (poi) {
    const pick = <T extends string>(v: string | null, ok: readonly T[], d: T) => (ok.includes(v as T) ? (v as T) : d);
    const ids = (q.get("ids") ?? "").split(",").filter((x) => /^\d+$/.test(x)).map(Number);
    const st: PoiReportState = {
      variant: q.get("pvar") ?? "preis", plan: pick<PoiPlan>(q.get("pplan"), ["fix2r", "trailing"], "fix2r"), mode: pick<PoiMode>(q.get("pmode"), ["paarweise", "realistisch"], "paarweise"),
      session: pick<PoiSession>(q.get("psess"), ["Beide", "London", "NewYork"], "Beide"), setup: pick(q.get("psetup"), ["alle", "A", "B"], "alle"), poi: q.get("ppoi") ?? "alle",
      rid: /^\d+$/.test(q.get("rid") ?? "") ? Number(q.get("rid")) : null, ids: ids.length ? ids : null, idsLabel: q.get("idsl"),
    };
    const key: Record<keyof PoiReportState, string> = { variant: "pvar", plan: "pplan", mode: "pmode", session: "psess", setup: "psetup", poi: "ppoi", rid: "rid", ids: "ids", idsLabel: "idsl" };
    return <PoiMomentumReport key={poi} runId={poi} state={st} onBack={back} onOpenRun={(id) => go("results", { poi: id })}
      onState={(s) => patch(Object.fromEntries(Object.entries(s).map(([k, v]) => [key[k as keyof PoiReportState], v == null ? null : Array.isArray(v) ? v.join(",") : String(v)])))}
      onReplay={(rid, plan) => {
        captureReportScroll(`poi:${poi}`, rid);
        const p = new URLSearchParams(q); p.set("view", "replay"); p.set("rid", String(rid)); p.set("plan", plan);
        navigate(`/backtesting?${p}`);
      }} />;
  }
  const ofv = q.get("ofv");
  if (ofv) {
    const st: OfReportState = { variant: q.get("var") ?? "l5-preis", session: (["London", "NewYork", "Beide"].includes(q.get("osess") ?? "") ? q.get("osess") : "Beide") as OfSession,
      group: (["avoided", "missed", "unknown", "extra"].includes(q.get("grp") ?? "") ? q.get("grp") : null) as OfGroup | null, cid: /^\d+$/.test(q.get("cid") ?? "") ? Number(q.get("cid")) : null };
    return <OrderflowVariantReport key={ofv} runId={ofv} state={st} onBack={back}
      onState={(s) => patch({ ...(s.variant !== undefined ? { var: s.variant } : {}), ...(s.session !== undefined ? { osess: s.session } : {}),
        ...(s.group !== undefined ? { grp: s.group } : {}), ...(s.cid !== undefined ? { cid: s.cid == null ? null : String(s.cid) } : {}) })}
      onReplay={(variant, cid, tv) => {
        // Zustand der Ergebnisseite (Variante, Session, Gruppe, gewählte Zeile) festhalten, dann das Replay öffnen.
        captureReportScroll(`ofv:${ofv}`, cid);
        navigate(`/backtesting?${new URLSearchParams({ view: "replay", ofv, var: variant, cid: String(cid), back: st.variant, osess: st.session, ...(st.group ? { grp: st.group } : {}), ...(tv ? { tv } : {}) })}`);
      }} />;
  }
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
    <MtfReportPage key={mrun} runId={mrun} trade={trade} cand={/^\d+$/.test(q.get("cand") ?? "") ? Number(q.get("cand")) : null} onBack={back} cmp={q.get("cmp")} onCompare={(a, b) => patch({ mrun: a, cmp: b, trade: null })}
      onSetup={(id, kv) => navigate(`/backtesting?${new URLSearchParams({ view: "replay", setup: id, back: mrun, ...Object.fromEntries(Object.entries(kv).filter(([, v]) => v != null)) as Record<string, string> })}`)}
      onReplay={(t) => { patch({ trade: String(t) }); navigate(replayLink("mrun", mrun, { trade: t })); }} />
  );
  return (
    <ResultsList onOpen={(r) => (r.kind === "gen" ? go("results", { gen: r.id }) : r.kind === "cs1" ? go("results", { cs1: r.id }) : r.kind === "pp1" ? go("results", { pp1: r.id }) : r.kind === "lv3" ? go("results", { lv3: r.id }) : r.kind === "e30" ? go("results", { e30: r.id }) : r.kind === "h14" ? go("results", { h14: r.id }) : r.kind === "x30" ? go("results", { x30: r.id }) : r.kind === "lim" ? go("results", { lim: r.id }) : r.kind === "e60" ? go("results", { e60: r.id }) : r.kind === "l21" ? go("results", { l21: r.id }) : r.kind === "ltr" ? go("results", { lt: r.id }) : r.kind === "lucid" ? go("results", { lf: r.id }) : r.kind === "dtm" ? go("results", { dtm: r.id }) : r.kind === "ofv2" ? go("results", { v2: r.id }) : r.kind === "spoi" ? go("results", { spoi: r.id }) : r.kind === "scalp" ? go("results", { scalp: r.id }) : r.kind === "nypoc" ? go("results", { nypoc: r.id }) : r.kind === "poi" ? go("results", { poi: r.id }) : r.kind === "ofv" ? go("results", { ofv: r.id }) : r.kind === "session" ? go("results", { srun: r.id }) : r.kind === "mtf" ? go("results", { mrun: r.id }) : r.kind === "search" ? go("results", { search: r.id }) : r.classic ? go("research", { run: r.id }) : go("results", { run: r.id }))}
      onCompare={(ids) => go("results", { compare: ids.join(",") })} />
  );
}

interface ResultRow {
  kind: "gen" | "report" | "session" | "mtf" | "search" | "ofv" | "poi" | "nypoc" | "scalp" | "spoi" | "ofv2" | "dtm" | "lucid" | "ltr" | "l21" | "e30" | "h14" | "x30" | "lim" | "e60" | "lv3" | "cs1" | "pp1"; id: string; created: string; period: string; strategy: string; instrument: string; instrumentNote?: string | null;
  sessions: string; data: string; trades: number | null; net: number | null; netNote?: string; kindNote?: string; status: string; classic: boolean; comparable: boolean; jobId?: string | null; steps?: string;
}

function ResultsList({ onOpen, onCompare }: { onOpen: (r: ResultRow) => void; onCompare: (ids: string[]) => void }) {
  const reports = useReports();
  const [sruns, setSruns] = useState<SessionRunIndexEntry[] | null>(null);
  const [sErr, setSErr] = useState<string | null>(null);
  const [mruns, setMruns] = useState<MtfRunIndexEntry[]>([]);
  useEffect(() => { mtfApi.runs().then(setMruns).catch(() => setMruns([])); }, []);
  const [searches, setSearches] = useState<SearchRunSummary[]>([]);
  useEffect(() => { robustnessApi.searchRuns().then(setSearches).catch(() => setSearches([])); }, []);
  const [ofvs, setOfvs] = useState<OfRunSummary[]>([]);
  useEffect(() => { ofvApi.runs().then(setOfvs).catch(() => setOfvs([])); }, []);
  const [pois, setPois] = useState<PoiRunSummary[]>([]);
  useEffect(() => { poiApi.runs().then(setPois).catch(() => setPois([])); }, []);
  const [nypocs, setNypocs] = useState<NyPocRunSummary[]>([]);
  useEffect(() => { nypocApi.runs().then(setNypocs).catch(() => setNypocs([])); }, []);
  const [scalps, setScalps] = useState<ScalpRunSummary[]>([]);
  useEffect(() => { scalpApi.runs().then(setScalps).catch(() => setScalps([])); }, []);
  const [spois, setSpois] = useState<SpRunSummary[]>([]);
  useEffect(() => { smartPoiApi.runs().then(setSpois).catch(() => setSpois([])); }, []);
  const [v2s, setV2s] = useState<OfV2RunSummary[]>([]);
  useEffect(() => { ofv2Api.runs().then(setV2s).catch(() => setV2s([])); }, []);
  const [dtms, setDtms] = useState<DtmRunSummary[]>([]);
  useEffect(() => { dtmApi.runs().then(setDtms).catch(() => setDtms([])); }, []);
  const [lucids, setLucids] = useState<LucidRunSummary[]>([]);
  useEffect(() => { lucidApi.runs().then(setLucids).catch(() => setLucids([])); }, []);
  const [traders, setTraders] = useState<TrRunSummary[]>([]);
  useEffect(() => { traderApi.runs().then(setTraders).catch(() => setTraders([])); }, []);
  const [e30s, setE30s] = useState<E30RunSummary[]>([]);
  useEffect(() => { e30Api.runs().then(setE30s).catch(() => setE30s([])); }, []);
  const [x30s, setX30s] = useState<X30RunSummary[]>([]);
  useEffect(() => { x30Api.runs().then(setX30s).catch(() => setX30s([])); }, []);
  const [lims, setLims] = useState<LimRunSummary[]>([]);
  const [e60s, setE60s] = useState<E60RunSummary[]>([]);
  useEffect(() => { e60Api.runs().then(setE60s).catch(() => setE60s([])); }, []);
  useEffect(() => { limApi.runs().then(setLims).catch(() => setLims([])); }, []);
  const [h14s, setH14s] = useState<H14RunSummary[]>([]);
  useEffect(() => { h14Api.runs().then(setH14s).catch(() => setH14s([])); }, []);
  const [l21s, setL21s] = useState<L21RunSummary[]>([]);
  useEffect(() => { l21Api.runs().then(setL21s).catch(() => setL21s([])); }, []);
  const [lv3s, setLv3s] = useState<V3RunSummary[]>([]);
  useEffect(() => { lv3Api.runs().then(setLv3s).catch(() => setLv3s([])); }, []);
  const [css, setCss] = useState<CsRunSummary[]>([]);
  useEffect(() => { cs1Api.runs().then(setCss).catch(() => setCss([])); }, []);
  const [pps, setPps] = useState<PpmRunSummary[]>([]);
  useEffect(() => { pp1Api.runs().then(setPps).catch(() => setPps([])); }, []);
  const [gens, setGens] = useState<{ items: LedgerItem[]; at: string }>({ items: [], at: "" });
  useEffect(() => { ledgerApi.index().then((x) => setGens({ items: x.items ?? [], at: x.generatedUtc ?? "" })).catch(() => setGens({ items: [], at: "" })); }, []);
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
      instrument: r.symbol, instrumentNote: r.instrumentNote, sessions: "–", data: r.profile === "full" ? "Bericht" : "Bericht (klassisch)", trades: fig(r, "trades"),
      net: fig(r, "net"), status: r.status, classic: r.profile !== "full",
      comparable: r.profile === "full" && r.status === "Completed", jobId: r.jobId, steps: `${r.stepsDone}/${r.stepsTotal}`,
    });
    for (const s of sruns ?? []) out.push({
      kind: "session", id: s.runId, created: s.createdUtc, period: dePeriod(s.from, s.to), strategy: s.strategyName, instrument: s.symbol ?? "–",
      sessions: s.sessions?.length ? s.sessions.join(" + ") : "London + New York", data: "Ticks (Aufnahmen)", trades: s.trades, net: s.netPnL, status: s.status, classic: false, comparable: false,
    });
    for (const m of mruns) out.push({
      kind: "mtf", id: m.runId, created: m.createdUtc, ...mtfPeriod(m.dataset), strategy: m.strategy, kindNote: m.runKind,
      instrument: "–", trades: m.status === "Completed" ? m.trades : null, net: m.status === "Completed" ? m.netPnL : null, status: m.status, classic: false, comparable: false,
    });
    for (const x of searches) {
      const days = Object.values(x.daysPerSessionPeriod).reduce((a, b) => a + b, 0);
      out.push({
        kind: "search", id: x.runId, created: x.createdUtc, period: `${(x.periods["Entwicklung"] ?? "").split(" – ")[0]} – ${(x.periods["Schluss"] ?? "").split(" – ")[1] ?? ""}`,
        strategy: `Strategiesuche · ${x.configs} Konfigurationen`, instrument: "–", sessions: "London + New York", data: `1m-Kerzen · ${days} Session-Tage`,
        trades: x.devTrades, net: null, netNote: x.favorite ? `Favorit ${x.favorite}` : "kein Favorit", status: "Completed", classic: false, comparable: false,
      });
    }
    for (const o of ofvs) {
      // Lauf auf anderem Datensatz (z. B. ungenutzte Tage): ohne Footprint, geprüft wird die 15-min-Preisregel.
      const base = o.variants.find((v) => v.id === (o.dataSet ? "or15-preis" : "l5-preis"));
      out.push({
        kind: "ofv", id: o.runId, created: o.createdUtc, period: o.period ?? "02.01.2026 – 24.11.2026",
        strategy: `Fehlausbruch – Orderflow am 1m-Schluss · ${o.variants.length} Varianten${o.dataSet ? ` · ${o.dataSet}` : ""}`,
        instrument: "MNQ", sessions: "London + New York", data: o.dataSet ? `1m-Kerzen ohne Footprint · ${o.sessions} Session-Tage` : `1m-Kerzen + 1m-Footprint · ${o.sessions} Session-Tage`,
        trades: base?.trades ?? null, net: base?.net ?? null, kindNote: "Variantenvergleich", netNote: o.dataSet ? "15-min-Range, nur Preis" : "Basis 5m-Level", status: "Completed", classic: false, comparable: false,
      });
    }
    for (const p of pois) out.push({
      kind: "poi", id: p.runId, created: p.createdUtc, period: p.period, strategy: "Momentum am Preislevel · POI-Katalog, Setup A/B, 5 Varianten, 2R | Trailing",
      instrument: "MNQ", sessions: "London + New York", data: `1m-Kerzen + 1m-Footprint · ${p.sessions} Session-Tage`, trades: p.trades, net: p.net,
      kindNote: "Variantenvergleich", netNote: "POI + Preisreaktion, 2R, max. 1 Position", status: "Completed", classic: false, comparable: false,
    });
    for (const n of nypocs) out.push({
      kind: "nypoc", id: n.runId, created: n.createdUtc, period: n.period, strategy: `NY POC REACTION V1${n.risk ? " · Risiko-Szenario (Simulation)" : ""}`,
      instrument: "MNQ", sessions: n.sessions === "Beide" ? "London + New York" : n.sessions === "NewYork" ? "New York" : n.sessions, data: "1m-Kerzen + 1m-Footprint",
      trades: n.trades, net: n.net, kindNote: "eingefroren", netNote: n.risk ? "Szenario" : "1 MNQ, max. 1 Position", status: "Completed", classic: false, comparable: false,
    });
    for (const x of scalps) out.push({
      kind: "scalp", id: x.runId, created: x.createdUtc, period: x.period, strategy: `MNQ Orderflow Scalper · ${x.variants} Varianten (S1–S6 + Kombi) · 5 Management-Pläne`,
      instrument: "MNQ", sessions: "London + New York", data: "1m-Kerzen + 1m-Footprint · 448 Sessions", trades: x.comboTrades, net: x.comboNet,
      kindNote: "Variantenvergleich", netNote: "Kombi-Scalper, 1,5 R, max. 1 Position", status: "Completed", classic: false, comparable: false,
    });
    for (const x of spois) out.push({
      kind: "spoi", id: x.runId, created: x.createdUtc, period: x.period, strategy: `Smart POI Orderflow Scalper · 5 Strategien × 13 Varianten × 4 Ausstiege`,
      instrument: "MNQ", sessions: "London + New York", data: "1m-Kerzen + 1m-Footprint · 448 Sessions", trades: x.candidates, net: x.bestNet,
      kindNote: "Variantenvergleich", netNote: `beste Zelle ${x.best} · Trades = Basissignale`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of v2s) out.push({
      kind: "ofv2", id: x.runId, created: x.createdUtc, period: x.period, strategy: "Smart Orderflow V2 – Adaptive POI Trader · 22 Konfigurationen (S1–S4, Regime, Router)",
      instrument: "MNQ", sessions: "London + New York", data: "1m-Kerzen + 1m-Footprint · 448 Sessions", trades: x.signals, net: x.bestNet,
      kindNote: x.standard ? "Standardlauf" : "Auswahl", netNote: `beste Zelle ${x.best} · ${x.convincing}/22 überzeugend · Trades = Signale`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of dtms) out.push({
      kind: "dtm", id: x.runId, created: x.createdUtc, period: "alle 448 Sessions", strategy: "Tagesmanagement & SELECTIVE TRADER V1 · 7 Konfigurationen × 12 Tagesregeln",
      instrument: "MNQ", sessions: "London + New York", data: `Signale aus V2-Lauf ${x.sourceRun}`, trades: null, net: x.v1St1Net,
      kindNote: "Regelvergleich", netNote: `NY POC V1 mit ST1 (ohne: ${Math.round(x.v1Net)} USD) · ${x.improves}/${x.comparisons} verbessern`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of lucids) out.push({
      kind: "lucid", id: x.runId, created: x.createdUtc, period: "231 Startdaten", strategy: "LucidFlex 50K – Challenge-/Funded-Simulation · NY POC V1 (A) und V1 + −2R (B) · 1–5 MNQ",
      instrument: "MNQ", sessions: "New York", data: `Trades aus V2-Lauf ${x.sourceRun}`, trades: null, net: null,
      kindNote: "Prop-Firm-Simulation", netNote: `${x.simulations.toLocaleString("de-DE")} Konten · A 1 MNQ ${x.passedA1}/${x.startsA1} bestanden · keine Erfolgswahrscheinlichkeit`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of traders) out.push({
      kind: "ltr", id: x.runId, created: x.createdUtc, period: "231 Startdaten", strategy: "LucidFlex Intelligent Trader V1 · Evaluation/Funded · Risiko R0–R4 · Consistency C0–C4 · Auszahlung P0–P3",
      instrument: "MNQ", sessions: "New York", data: `Trades aus V2-Lauf ${x.sourceRun}`, trades: null, net: null,
      kindNote: "Prop-Firm-Simulation", netNote: `${x.scenarios} Szenarien · ${x.simulations.toLocaleString("de-DE")} Konten · ${x.mcPaths.toLocaleString("de-DE")} MC-Pfade · keine Erfolgswahrscheinlichkeit`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of e60s) out.push({
      kind: "e60", id: x.runId, created: x.createdUtc, period: "dieselben Eval30-Konten bis Tag 60 (14/30/45/60 Kalendertage)", strategy: "Eval60 · LucidFlex 50K · V1 / V1 + OIP-P × 3 MNQ / 300 / 450 USD fortgeführt",
      instrument: "MNQ", sessions: "London + New York", data: `Kandidaten aus Eval30-Lauf ${x.sourceRun}`, trades: null, net: null,
      kindNote: "Prop-Firm-Simulation", netNote: `${x.headline.slice(0, 160)} · keine Erfolgswahrscheinlichkeit`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of lims) out.push({
      kind: "lim", id: x.runId, created: x.createdUtc, period: "alle V1-Signale, London + New York", strategy: "LIM · V1 Limit-Einstieg an der Triggerlinie gegen Market-Einstieg · 1 MNQ + Konten 3 MNQ",
      instrument: "MNQ", sessions: "London + New York", data: "Signale aus dem V2-Standardlauf", trades: null, net: null,
      kindNote: "Ausführungsvergleich + Prop-Firm-Simulation", netNote: `${x.verdict} · keine Erfolgswahrscheinlichkeit`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of x30s) out.push({
      kind: "x30", id: x.runId, created: x.createdUtc, period: "Entwicklung bis 31.07., Prüfung ab 01.08., 14/21/30 Kalendertage", strategy: "X30 · LucidFlex 50K · 120 Varianten: Signal × Ausstieg × Größe × eigener Tagesstopp",
      instrument: "MNQ", sessions: "London + New York", data: "Signale aus dem V2-Standardlauf", trades: null, net: null,
      kindNote: "Prop-Firm-Simulation", netNote: `${x.verdict} · keine Erfolgswahrscheinlichkeit`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of h14s) out.push({
      kind: "h14", id: x.runId, created: x.createdUtc, period: "Walk-Forward April–November, 7/14/21/30 Kalendertage", strategy: "H14 · LucidFlex 50K · vier neue Marktverhalten gegen V1 und V1 + OIP-P · 3 MNQ",
      instrument: "MNQ", sessions: "London + New York", data: "1m-Kerzen + 1m-Footprint", trades: null, net: null,
      kindNote: "Strategieforschung + Prop-Firm-Simulation", netNote: `${x.verdict} · keine Erfolgswahrscheinlichkeit`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of e30s) out.push({
      kind: "e30", id: x.runId, created: x.createdUtc, period: "feste 30-Kalendertage-Startfenster", strategy: "Eval30 · Lucid 50K (Flex + Pro) · V1 / V1 + OIP-P × 3 MNQ / 300 / 450 USD · 6 Kombinationen",
      instrument: "MNQ", sessions: "London + New York", data: "Signale aus dem V2-Standardlauf", trades: null, net: null,
      kindNote: "Prop-Firm-Simulation", netNote: `Flex: ${x.headline} · keine Erfolgswahrscheinlichkeit`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of l21s) out.push({
      kind: "l21", id: x.runId, created: x.createdUtc, period: "feste 21-Tage-Startfenster", strategy: "LucidFlex 50K – 21 Kalendertage · V1 + Ergänzung „Erster Pullback nach Eröffnungsimpuls“ · 4 Modelle",
      instrument: "MNQ", sessions: "London + New York", data: `Signale aus V2-Lauf ${x.sourceRun}`, trades: null, net: null,
      kindNote: "Prop-Firm-Simulation", netNote: `Entscheidung: ${x.verdict} · keine Erfolgswahrscheinlichkeit`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of lv3s) out.push({
      kind: "lv3", id: x.runId, created: x.createdUtc, period: "feste Startfenster 3–60 Tage", strategy: "LucidFlex Adaptive Trader V3 · Tagessteuerung D0–D5 × V1 / +OIP / +OIP Δ",
      instrument: "MNQ", sessions: "London + New York", data: `Signale aus V2-Lauf ${x.sourceRun}`, trades: null, net: null,
      kindNote: "Prop-Firm-Simulation", netNote: `${x.robust === 0 ? "keine robuste Verbesserung" : `${x.robust} robust`} · keine Erfolgswahrscheinlichkeit`, status: "Completed", classic: false, comparable: false,
    });
    for (const x of css) out.push({
      kind: "cs1", id: x.runId, created: x.createdUtc, period: "alle Börsentage · feste Startfenster 3–60 Tage", strategy: `MNQ Orderflow Confluence Scalper V1 (v${x.version}) · ein Einstieg, 10–30 MNQ`,
      instrument: "MNQ", sessions: "London + New York", data: "1m-Footprint (Spur H) + eine Tick-Session (Spur T)", trades: x.signalsH2, net: x.netH2E2,
      kindNote: "Forschung + Prop-Firm-Simulation", netNote: "H2 · E2 · 1 MNQ isoliert, nach Kosten", status: "Completed", classic: false, comparable: false,
    });
    for (const x of pps) out.push({
      kind: "pp1", id: x.runId, created: x.createdUtc, period: `${x.sessions} Sessions (1m + Footprint)`, strategy: "POI-Pullback mit Absorption und Momentum V1 · Minutenpfad (Näherung)",
      instrument: "MNQ", sessions: "London + New York", data: "1m-Kerzen + ATAS-Replay-Footprint", trades: x.fullSignals, net: x.netFull,
      kindNote: "Forschung", netNote: `Hauptmodell unabhängig, 1 MNQ nach Kosten · Baseline ${x.breaks} Brüche, netto ${x.netBaseline.toLocaleString("de-DE", { maximumFractionDigits: 2 })} USD`, status: "Completed", classic: false, comparable: false,
    });
    out.sort((a, b) => b.created.localeCompare(a.created));
    // GENESIS-Forschung (Priorität + unabhängiger Test) oben, klar als Forschung gekennzeichnet – keine Live-/Paper-Ergebnisse.
    const gRows: ResultRow[] = gens.items.filter((g) => g.priority != null || g.block !== "DEV").sort((a, b) => (a.priority ?? 99) - (b.priority ?? 99)).map((g) => ({
      kind: "gen", id: g.slug, created: gens.at, period: `${g.from ?? "–"} – ${g.to ?? "–"}`, strategy: `${g.study} · ${g.variant} — ${g.title}`, instrument: "MNQ",
      sessions: "RTH (New York)", data: "1m-Balken (Forschung)", trades: g.trades, net: g.net,
      kindNote: `${sourceTag(g)} · Gate ${VERDICT_LABEL[g.verdict]}`, status: "Completed", classic: false, comparable: false,
    }));
    return [...gRows, ...out];
  }, [reports.list, sruns, mruns, searches, ofvs, pois, nypocs, scalps, spois, v2s, dtms, lucids, traders, e30s, h14s, x30s, lims, e60s, l21s, lv3s, css, pps, gens]);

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
                {["", "Strategie", "Zeitraum", "Session", "Daten", "Trades", "Netto", "Status"].map((h, i) => <th key={i} className={cn("px-3 py-2 font-normal", (h === "Trades" || h === "Netto") && "text-right")}>{h}</th>)}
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
                    <td className="px-3 py-2">
                      <div className="font-medium text-[var(--fg)]">{r.strategy}</div>
                      <div className="mono text-[10px] text-[var(--fg-dim)]" title={r.id}>{dt(r.created)} UTC{r.kindNote && <span> · {r.kindNote}</span>}{r.instrument !== "–" && <span className={r.instrumentNote ? "text-[var(--red)]" : undefined} title={r.instrumentNote ?? undefined}> · {r.instrument}{r.instrumentNote ? " ⚠" : ""}</span>}</div>
                    </td>
                    <td className="mono whitespace-nowrap px-3 text-[var(--fg)]">{r.period}</td>
                    <td className="whitespace-nowrap px-3 text-[var(--fg)]">{r.sessions}</td>
                    <td className="whitespace-nowrap px-3 text-[var(--fg)]">{r.data}</td>
                    <td className="mono px-3 text-right text-[var(--fg)]">{r.trades == null ? "–" : num(r.trades, 0)}</td>
                    <td className={cn("mono whitespace-nowrap px-3 text-right", r.net == null ? "text-[var(--fg-dim)]" : r.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{r.net == null ? (r.netNote ?? "–") : money(r.net)}</td>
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
      {!live && run.report && <ClassicOverview run={run} onHoldout={onHoldout} />}
      {!live && run.report && <h3 className="pt-2 text-[15px] font-semibold text-[var(--fg)]">Vollständiger Bericht</h3>}
      <ReportView run={run} selectedTrade={trade} onOpenHoldout={onHoldout} onOpenChart={(t) => onReplay(t)} uiKey={`run:${run.runId}`} headTiles={live || !run.report}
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
      <SessionOverview run={run} />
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

function BacktestView({ sessions, onSessions, onMtf, onOfv, onNyPoc, onOfv2, onDtm, onLucid, onTrader }: { sessions: boolean; onSessions: (on: boolean) => void; onMtf: (id?: string) => void; onOfv: () => void; onNyPoc: () => void; onOfv2: () => void; onDtm: () => void; onLucid: () => void; onTrader: () => void }) {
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
    if (id === OFV_STRATEGY.id) { onOfv(); return; }
    if (id === NYPOC_STRATEGY.id) { onNyPoc(); return; }
    if (id === OFV2_STRATEGY.id) { onOfv2(); return; }
    if (id === DTM_STRATEGY.id) { onDtm(); return; }
    if (id === LUCID_STRATEGY.id) { onLucid(); return; }
    if (id === TRADER_STRATEGY.id) { onTrader(); return; }
    if (MTF_STRATEGIES.some((s) => s.id === id)) { onMtf(id); return; }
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
          <Field label="Strategie"><Select value={form.strategy} onChange={chooseStrategy} options={[{ value: OFV2_STRATEGY.id, label: OFV2_STRATEGY.label }, { value: DTM_STRATEGY.id, label: DTM_STRATEGY.label }, { value: LUCID_STRATEGY.id, label: LUCID_STRATEGY.label }, { value: TRADER_STRATEGY.id, label: TRADER_STRATEGY.label }, { value: NYPOC_STRATEGY.id, label: NYPOC_STRATEGY.label }, { value: OFV_STRATEGY.id, label: OFV_STRATEGY.label }, ...strategies.map((s) => ({ value: s.id, label: s.name })), ...MTF_STRATEGIES.map((s) => ({ value: s.id, label: s.label }))]} testid="bt-strategy" /></Field>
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
              <button onClick={() => setAdvanced((a) => !a)} aria-expanded={advanced} className="text-[12px] text-[var(--key)]">{advanced ? "▾ Einstellungen" : "▸ Einstellungen"}</button>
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
              <RunBasis kind={isTickStrategy ? "Ticks" : `Kerzen (${form.timeframeMinutes} Min.)`} costs={freshPreview?.costs ?? null} detail={freshPreview?.ok ? freshPreview.signalData : null} />
              <button onClick={() => setAdvanced((a) => !a)} aria-expanded={advanced} className="text-[12px] text-[var(--key)]">{advanced ? "▾ Einstellungen" : "▸ Einstellungen"}</button>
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

/** Worauf der Lauf rechnet und mit welchen Kosten (aus dem Gebührenprofil in config/, nichts hier festgelegt). */
function RunBasis({ kind, costs, detail }: { kind: string; costs: BacktestingPreview["costs"]; detail?: string | null }) {
  return (
    <div className="flex flex-wrap gap-x-4 gap-y-1 rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2 text-[12px]" data-testid="run-basis">
      <span><span className="text-[var(--fg-dim)]">Rechnet auf </span><b className="text-[var(--fg)]">{kind}</b>{detail ? <span className="text-[var(--fg-dim)]"> · {detail}</span> : null}</span>
      <span><span className="text-[var(--fg-dim)]">Kosten </span>{costs
        ? <b className="text-[var(--fg)]">{costs.applyFees ? `${money(costs.feePerSide)} ${costs.currency} je Seite` : "ohne Gebühren"} · {num(costs.slippageTicks, 2)} Tick Slippage{costs.feeIsExample ? " (Beispielwert)" : ""}</b>
        : <span className="text-[var(--fg-dim)]">werden mit der Vorschau geladen …</span>}</span>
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

/** Smart-POI-Zustand aus der URL (ungültige Werte → Standard). */
function spParams(q: URLSearchParams): SpState {
  const pick = <T extends string>(v: string | null, ok: readonly string[], d: T) => (v && ok.includes(v) ? v : d) as T;
  return {
    tab: pick<SpTab>(q.get("sptab"), SP_TABS.map((t) => t.key), "overview"),
    strategy: pick(q.get("sps"), SP_STRATEGIES, "A"),
    variant: pick(q.get("spv"), ["basis", "voll", "komplett", "score3", "c1", "c2", "c3", "c4", "c5", "c6", "c7", "c8", "c9"], "basis"),
    exit: pick<SpExitId>(q.get("spx"), SP_EXITS, "A"),
    account: pick<SpAccountKey>(q.get("spacc"), ["Beide", "London", "NewYork"], "Beide"),
    kind: pick<SpKind>(q.get("spk"), SP_KINDS.map((k) => k.key), "all"),
  };
}

/** Smart-Orderflow-V2-Zustand aus der URL (ungültige Werte → Standard; Konfiguration wird erst im Bericht gegen die Liste geprüft). */
function v2Params(q: URLSearchParams): V2State {
  const pick = <T extends string>(v: string | null, ok: readonly string[], d: T) => (v && ok.includes(v) ? v : d) as T;
  const c = q.get("v2c");
  return {
    tab: pick<V2Tab>(q.get("v2tab"), V2_TABS.map((t) => t.key), "overview"),
    config: c && /^[a-z0-9-]{2,40}$/.test(c) ? c : "router",
    account: pick<OfV2AccountKey>(q.get("v2acc"), ["Beide", "London", "NewYork"], "Beide"),
    kind: pick<V2Kind>(q.get("v2k"), ["all", "traded", "filtered", "priority", "skipped"], "all"),
  };
}

/** Tagesmanagement-Zustand aus der URL (ungültige Werte → Standard; Konfiguration/Regel werden im Bericht gegen den Lauf geprüft). */
function dtmParams(q: URLSearchParams): DtmState {
  const tab = q.get("dtab"), c = q.get("dc"), r = q.get("dr"), d = q.get("dday");
  return {
    tab: (DTM_TABS.some((t) => t.key === tab) ? tab : "overview") as DtmTab,
    config: c && /^[a-z0-9-]{2,40}$/.test(c) ? c : "s1-ny-poc",
    rule: r && /^(D\d{1,2}|ST1)$/.test(r) ? r : "ST1",
    day: d && /^\d{4}-\d{2}-\d{2}$/.test(d) ? d : null,
  };
}

/** POI-Pullback-Zustand aus der URL (ungültige Werte → Standard: Übersicht, Hauptmodell-Signale). */
function ppParams(q: URLSearchParams): PpState {
  const t = q.get("pp1tab"), f = q.get("pp1f"), c = q.get("pp1c"), d = q.get("pp1d");
  return {
    tab: (["journal", "replay"].includes(t ?? "") ? t : "uebersicht") as PpTab, f: (["verworfen", "basis", "aehnlich"].includes(f ?? "") ? f : "haupt") as PpFilter,
    c: c && /^\d+$/.test(c) ? Number(c) : null, d: d && /^\d{4}-\d{2}-\d{2}\|(London|NewYork)$/.test(d) ? d : null,
    rv: q.get("pp1rv") === "1", pr: q.get("pp1pr") === "1",
  };
}

/** Scalper-Zustand aus der URL (ungültige Werte → Standard: Konto, H2, E2, 10 MNQ, Tag 21). */
function csParams(q: URLSearchParams): CsState {
  const t = q.get("cs1tab"), v = q.get("cs1v"), x = q.get("cs1x"), qq = q.get("cs1q"), h = q.get("cs1h"), d = q.get("cs1d"), dd = q.get("cs1t"), r = q.get("cs1r"), s = q.get("cs1s"),
    g = q.get("cs1g"), k = q.get("cs1k"), m = q.get("cs1m"), n = q.get("cs1n"), c = q.get("cs1c");
  const day = (y: string | null) => (y && /^\d{4}-\d{2}-\d{2}$/.test(y) ? y : null);
  return {
    tab: (CS_TABS.some((y) => y.key === t) ? t : "konto") as CsTab, v: v === "H3" ? "H3" : "H2", x: x && /^E[1-5]$/.test(x) ? x : "E2",
    q: qq && ["1", "3", "15", "20", "25", "30"].includes(qq) ? Number(qq) : 10, h: h && ["3", "7", "14", "30", "45", "60"].includes(h) ? Number(h) : 21, start: day(d), day: day(dd),
    replay: r && /^\d{4}-\d{2}-\d{2}\|(London|NewYork)$/.test(r) ? r : null, step: s && /^\d+$/.test(s) ? Number(s) : null, sel: g && /^[rse]\d+$/.test(g) ? g : null,
    jf: (k && ["gewinner", "verlierer", "mehrdeutig", "ohne"].includes(k) ? k : "alle") as CsJFilter, minute: m && ["1", "3", "5"].includes(m) ? Number(m) : 10,
    js: n === "London" || n === "NewYork" ? n : "alle", jc: c && /^[ABCD/+]{1,9}$/.test(c) ? c : "alle",
  };
}

/** V3-Zustand aus der URL (ungültige Werte → Standard: Konto, A, D0, 3 MNQ, 1 Tick, 21 Tage). */
function lv3Params(q: URLSearchParams): V3State {
  const t = q.get("lv3tab"), c = q.get("lv3c"), v = q.get("lv3v"), qq = q.get("lv3q"), p = q.get("lv3p"), w = q.get("lv3w"), d = q.get("lv3d"), dd = q.get("lv3t"), r = q.get("lv3r"), s = q.get("lv3s");
  const day = (x: string | null) => (x && /^\d{4}-\d{2}-\d{2}$/.test(x) ? x : null);
  return {
    tab: (V3_TABS.some((y) => y.key === t) ? t : "konto") as V3Tab, combo: c === "B" || c === "C" ? c : "A", variant: v && /^(D[0-5]|ALT)$/.test(v) ? v : "D0",
    qty: qq === "1" ? 1 : 3, slip: p === "2" || p === "3" ? Number(p) : 1, wh: w === "30" ? 30 : 21, start: day(d), day: day(dd),
    replay: r && /^\d{4}-\d{2}-\d{2}\|(London|NewYork)$/.test(r) ? r : null, step: s && /^\d+$/.test(s) ? Number(s) : null, nodelta: q.get("lv3x") === "p",
  };
}

/** LIM-Zustand aus der URL (Standard: 1 Tick). */
function limParams(q: URLSearchParams): LimState {
  return { slip: q.get("lims") === "2" ? 2 : 1 };
}

/** X30-Zustand aus der URL (Standard: 1 Tick). */
function x30Params(q: URLSearchParams): X30State {
  const s = q.get("x30s");
  return { slip: s === "2" ? 2 : s === "3" ? 3 : 1 };
}

function h14Params(q: URLSearchParams): H14State {
  const s = q.get("h14s"), r = q.get("h14r"), st = q.get("h14st");
  return { slip: s === "2" ? 2 : s === "3" ? 3 : 1, replay: r && /^\d{4}-\d{2}-\d{2}\|(London|NewYork)$/.test(r) ? r : null, step: st && /^\d+$/.test(st) ? Number(st) : null };
}

function moneyParams(q: URLSearchParams): MoneyState {
  const id = q.get("mny"), p = q.get("mnyp"), h = q.get("mnyh"), m = q.get("mnym"), s = q.get("mnys"), v = q.get("mnyv"), f = q.get("mnyf"), x = q.get("mnyx"), b = q.get("mnyb"), c = q.get("mnyc"), a = q.get("mnya");
  return { id: id && /^mny-[0-9-]+$/.test(id) ? id : null, p: p === "funded" ? "funded" : "eval", h: h && /^(30|90|120)$/.test(h) ? Number(h) : 60, m: m === "A-R0" ? "A-R0" : "B-R0",
    s: s === "2" ? 2 : 1, v: v === "stress" ? "stress" : "base", set: f === "fest" ? "fest" : "alle", price: x && /^\d{1,5}(\.\d{1,2})?$/.test(x) ? Number(x) : null, paid: b === "1",
    cell: c && /^(30|60|90|120):[a-z]+$/.test(c) ? c : null, acc: a && /^\d{4}-\d{2}-\d{2}$/.test(a) ? a : null };
}

function fwParams(q: URLSearchParams): FwState {
  const s = q.get("fws"), c = q.get("fwc");
  return { sess: s && /^\d{4}-\d{2}-\d{2}\|(London|NewYork)$/.test(s) ? s : null, probe: q.get("fwp") === "1",
    cat: c && ["Bot und ich", "nur Bot", "nur ich", "nicht bewertet"].includes(c) ? c : null };
}

function fwPatch(x: Partial<FwState>): Record<string, string | null> {
  const o: Record<string, string | null> = {};
  if (x.sess !== undefined) o.fws = x.sess;
  if (x.probe !== undefined) o.fwp = x.probe ? "1" : null;
  if (x.cat !== undefined) o.fwc = x.cat;
  return o;
}

function moneyPatch(x: Partial<MoneyState>): Record<string, string | null> {
  const o: Record<string, string | null> = {};
  if (x.id !== undefined) o.mny = x.id;
  if (x.p) o.mnyp = x.p === "eval" ? null : x.p;
  if (x.h != null) o.mnyh = x.h === 60 ? null : String(x.h);
  if (x.m) o.mnym = x.m === "B-R0" ? null : x.m;
  if (x.s != null) o.mnys = x.s === 1 ? null : String(x.s);
  if (x.v) o.mnyv = x.v === "base" ? null : x.v;
  if (x.set) o.mnyf = x.set === "alle" ? null : x.set;
  if (x.price !== undefined) o.mnyx = x.price == null ? null : String(x.price);
  if (x.paid !== undefined) o.mnyb = x.paid ? "1" : null;
  if (x.cell !== undefined) o.mnyc = x.cell;
  if (x.acc !== undefined) o.mnya = x.acc;
  return o;
}

function e60Params(q: URLSearchParams): E60State {
  const m = q.get("e60m"), s = q.get("e60s"), h = q.get("e60h"), v = q.get("e60v"), p = q.get("e60p"), a = q.get("e60a");
  const parts = ["bestanden", "verloren", "zuletzt risikoblockiert", "offen", "Daten fehlen"];
  return { model: m && /^[AB]-R[012](\+NA)?$/.test(m) ? m : "B-R0", slip: s === "2" ? 2 : 1, h: h && /^(14|30|45)$/.test(h) ? Number(h) : 60, view: v === "fair60" ? "fair60" : "alle",
    part: p && parts.includes(p) ? p : null, acc: a && /^\d{4}-\d{2}-\d{2}$/.test(a) ? a : null };
}

function e30Params(q: URLSearchParams): E30State {
  const p = q.get("e30p"), s = q.get("e30s"), m = q.get("e30m");
  return { product: p === "Pro" ? "Pro" : "Flex", slip: s === "2" ? 2 : 1, model: m && /^[AB]-R[012]$/.test(m) ? m : "B-R0" };
}

/** 21-Tage-Zustand aus der URL (ungültige Werte → Standard: Konto, Tag 21, 3 MNQ, 1 Tick, M4). */
function l21Params(q: URLSearchParams): L21State {
  const t = q.get("l21tab"), h = q.get("l21h"), qq = q.get("l21q"), p = q.get("l21p"), m = q.get("l21m"), d = q.get("l21d"), dd = q.get("l21t"), r = q.get("l21r"), s = q.get("l21s");
  const day = (x: string | null) => (x && /^\d{4}-\d{2}-\d{2}$/.test(x) ? x : null);
  return {
    tab: (L21_TABS.some((y) => y.key === t) ? t : "konto") as L21Tab,
    h: h && /^(3|7|14|21|30)$/.test(h) ? Number(h) : 21, qty: qq === "1" ? 1 : 3, slip: p === "2" || p === "3" ? Number(p) : 1,
    model: m === "M2" || m === "M3" ? m : "M4", start: day(d), day: day(dd), replay: r && /^\d{4}-\d{2}-\d{2}\|(London|NewYork)$/.test(r) ? r : null,
    step: s && /^\d+$/.test(s) ? Number(s) : null, nodelta: q.get("l21x") === "p",
  };
}

/** Intelligent-Trader-Zustand aus der URL (Szenario/Modus werden im Bericht gegen den Lauf geprüft). */
function ltParams(q: URLSearchParams): LtState {
  const t = q.get("lttab"), s = q.get("lts"), m = q.get("ltm"), d = q.get("ltd"), pp = q.get("ltp"), e = q.get("lte"), x = q.get("ltx");
  return {
    tab: (LT_TABS.some((y) => y.key === t) ? t : "account") as LtTab,
    scenario: s && /^[A-Z]-R\d-\d+(-C\d)?$/.test(s) ? s : "A-R0-3",
    mode: m === "OpenMax" || m === "Realized" ? m : "OpenSure",
    start: d && /^\d{4}-\d{2}-\d{2}$/.test(d) ? d : null,
    payout: pp && /^P[0-3]$/.test(pp) ? pp : "P0",
    step: e && /^\d+$/.test(e) ? Number(e) : null,
    x: x === "single" || x === "rebuy" ? x : "",
  };
}

/** LucidFlex-Zustand aus der URL (ungültige Werte → Standard; Größe/Slippage werden im Bericht gegen den Lauf geprüft). */
function lfParams(q: URLSearchParams): LfState {
  const t = q.get("lftab"), v = q.get("lfv"), z = q.get("lfz"), sl = q.get("lfp"), m = q.get("lfm"), d = q.get("lfd");
  return {
    tab: (LF_TABS.some((x) => x.key === t) ? t : "overview") as LfTab,
    variant: v === "B" ? "B" : "A",
    micros: z && /^[1-9]$/.test(z) ? Number(z) : 3,
    slip: sl && /^[1-9]$/.test(sl) ? Number(sl) : 1,
    mode: m === "realisiert" ? "realisiert" : "offen",
    start: d && /^\d{4}-\d{2}-\d{2}$/.test(d) ? d : null,
  };
}

/** Strategieauswahl der Sonderformulare (eigener Startweg je Strategie). */
const TOP_STRATEGIES = [
  { value: OFV2_STRATEGY.id, label: OFV2_STRATEGY.label }, { value: NYPOC_STRATEGY.id, label: NYPOC_STRATEGY.label },
  { value: OFV_STRATEGY.id, label: OFV_STRATEGY.label }, { value: DTM_STRATEGY.id, label: DTM_STRATEGY.label }, { value: LUCID_STRATEGY.id, label: LUCID_STRATEGY.label }, { value: TRADER_STRATEGY.id, label: TRADER_STRATEGY.label }, { value: "", label: "Andere Strategie …" },
];
const dataOf = (v: string) => (v === TRADER_STRATEGY.id ? "ltr" : v === LUCID_STRATEGY.id ? "lucid" : v === DTM_STRATEGY.id ? "dtm" : v === OFV2_STRATEGY.id ? "ofv2" : v === NYPOC_STRATEGY.id ? "nypoc" : v === OFV_STRATEGY.id ? "ofv" : null);
