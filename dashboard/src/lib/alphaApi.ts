// Client für das Research Lab (PROJECT ALPHA) – /api/alpha, nur GET, nur lesen. Keine Orders, keine Prozessstarts.
// Berichte (report.json/prereg.json) und Versuchsergebnisse kommen unverändert aus dem Forschungsordner (PascalCase-Schlüssel).
import { apiUrl } from "./apiBase.ts";
import type { LucidCount } from "./alphaFormat.ts";

export interface CountItem { key: string; count: number }
export interface StudyPrereg {
  Id: string; Title: string; Hypothesis: string; SearchSpace: string; MaxTrials: number; Budget: string; Abort: string; Selection: string; Validation: string;
  ArmsHash: string; Arms: number; RegisteredUtc: string; Engine: string; Signals: string; Data: string;
}
export interface StudyCandidate { Hash: string; Label: string; Group: string; Why: string }
export interface StudyReport {
  Id: string; Title: string; Prereg: StudyPrereg; Total: number; Done: number; Seconds: number; Verdict: string; Summary: string[];
  Sections: Record<string, any>; Candidates: StudyCandidate[]; CreatedUtc: string; DataVersion: string; Engine: string; Stopped: boolean;
}
export interface StudyInfo {
  id: string; title: string; expected: boolean; hasReport: boolean; hasPrereg: boolean; verdict: string | null; summary: string[]; total: number | null; done: number | null;
  createdUtc: string | null; candidates: number; registryStatus: string | null; registryTrials: number; stopped: boolean; prereg: StudyPrereg | null;
}
export interface StudyDetail { id: string; exists: boolean; hint: string | null; prereg: StudyPrereg | null; report: StudyReport | null }
export interface ReproCheck { Name: string; Expected: string; Actual: string; Ok: boolean; Note: string | null }
export interface Repro { CreatedUtc: string; DataVersion: string; Engine: string; Sessions: number; Days: number; Checks: ReproCheck[]; AllOk: boolean }
export interface BenchRow { Configs: number; Seconds: number; PerSecond: number; WithLucid: boolean; Threads: number }
export interface Bench { CreatedUtc: string; Cores: number; RamGb: number; Threads: number; Rows: BenchRow[]; Note: string }
export interface OptimizerStatus { study?: string; done?: number; total?: number; threads?: number; perSecond?: number; etaSeconds?: number | null; memoryMb?: number; freeGb?: number; updatedUtc?: string; [k: string]: unknown }
export interface RegistryInfo { exists: boolean; experiments: number; perStudy: CountItem[]; error: string | null }
export interface UnusedDay { session: string; day: string; reason: string | null; coverage: string | null }
export interface DataInfo {
  exists: boolean; hint: string | null; version: string | null; sessions: number; days: number; london: number; newYork: number; first: string | null; last: string | null;
  gapDays: string[]; unused: UnusedDay[]; footprintFiles: number; sourceNote: string | null; created: string | null; jobsSeen: number; duplicatesDropped: number;
  minCoverage: number | null; source: string; missing: string[];
}
export interface Overview {
  home: string; homeExists: boolean; hint: string | null; freeGb: number | null; repoRoot: string | null; repro: Repro | null; bench: Bench | null;
  status: OptimizerStatus | null; registry: RegistryInfo; studies: StudyInfo[]; data: DataInfo; notes: string[];
}
export interface Starter { name: string; exists: boolean; purpose: string }
export interface ControlInfo {
  exists: boolean; hint: string | null; status: OptimizerStatus | null; statusAgeSeconds: number | null; pauseRequested: boolean; stopRequested: boolean; freeGb: number | null;
  starters: Starter[]; commands: string[]; trialsPerStudy: CountItem[]; bench: Bench | null;
}
export interface ExperimentRow {
  hash: string; study: string; family: string; label: string; direction: string; sessions: string; contracts: number; slip: number; trades: number; net: number; pf: number | null;
  winRate: number; expectancy: number; maxDd: number; avgR: number; netLong: number; netShort: number; netNoBest5: number; netNoBestDay: number; pass30: number | null;
  pass60: number | null; lost60: number | null; fairPass60: number | null; fairN: number | null; payouts: number | null; lucid: string | null; positiveMonths: number | null;
  months: number | null; badge: "candidate" | "reference" | "trial"; candidateOf: string | null; hasFull: boolean;
}
export interface Facets { studies: string[]; families: string[]; directions: string[]; sessions: string[]; contracts: number[]; slips: number[]; lucid: string[] }
export interface ExperimentPage { exists: boolean; hint: string | null; total: number; page: number; pageSize: number; sort: string; desc: boolean; rows: ExperimentRow[]; facets: Facets }

export interface AlphaTrade {
  SignalId: number; Kind: string; Session: string; Day: string; Long: boolean; EntryUtc: string; ExitUtc: string; Entry: number; Stop: number; Target: number | null;
  Exit: number; ExitReason: string; Net: number; RPoints: number; Mfe: number; Mae: number; Ambiguous: boolean;
}
export interface AlphaAccount {
  Start: string; Fair60: boolean; ObservedTo: string; Status: Record<string, string>; PassDay: string | null; PassCal: number | null; LostDay: string | null; LostCal: number | null;
  BlockReason: string | null; ProfitEnd: number; BestDayEnd: number; Trades: number; Funded: string; FirstPayoutDay: string | null; PayoutTrader60: number;
}
export interface AlphaLucid {
  Product: string; Contracts: number; Counts: Record<string, Record<string, LucidCount>>; Accounts: AlphaAccount[]; FundedObservable: number; FundedPayout: number;
  FundedLostBefore: number; FundedUndecided: number; DecisiveDays: { Day: string; Count: number }[];
}
export interface AlphaResult {
  Hash: string; Spec: Record<string, any>; Label: string;
  Stats: { Trades: number; Net: number; Gross: number; Fees: number; ProfitFactor: number | null; WinRate: number; Expectancy: number; MaxDrawdown: number; AvgWin: number; AvgLoss: number; AvgRMultiple: number; Ambiguous: number; Days: number; TradeDays: number };
  Robust: { NetNoBest1: number; NetNoBest3: number; NetNoBest5: number; NetNoBest10: number; NetNoBestDay: number; PositiveMonths: number; Months: number; BestDay: string | null; BestDayNet: number; BestDayShare: number; [k: string]: unknown };
  Splits: { Key: string; Trades: number; Net: number; ProfitFactor: number | null; WinRate: number }[];
  Months: Record<string, number>; Candidates: number; Simulated: number; Skips: Record<string, number>; Blocks: Record<string, number>; Trades: AlphaTrade[]; Lucid: AlphaLucid | null; Ms: number;
}

export interface Paper {
  id: string; title: string; authors: string[]; year: number | null; doi: string | null; ssrnId: string | null; arxivId: string | null; url: string | null; venue: string | null;
  status: string | null; topics: string[]; sourceApi: string | null; citationCount: number | null; assessed: boolean; category: string | null;
}
export interface PaperPage {
  exists: boolean; hint: string | null; total: number; page: number; pageSize: number; rows: Paper[]; topics: CountItem[]; statuses: CountItem[]; categories: CountItem[];
  libraryCount: number; assessedCount: number;
}
export interface Mechanism {
  id: string; name: string; description: string | null; supportingPaperIds: string[]; contradictingPaperIds: string[]; testable: string; requiredData: string | null;
  hypothesis: string | null; priority: number | null; testStatus: string; inAlpha004: boolean;
}
export interface MechanismList { exists: boolean; hint: string | null; alpha004Report: boolean; rows: Mechanism[] }
export interface Assessment {
  id: string; title: string; read_scope?: string; instruments?: string; data_period?: string; data_frequency?: string; mechanism?: string; trading_rules?: string;
  original_results?: string | null; costs_considered?: boolean | null; weaknesses?: string; reproducibility?: string; mnq_relevance?: string; data_needed?: string;
  data_available_for_us?: boolean | string; similar_existing_strategy?: string | null; priority?: number; counterarguments?: string; category?: string;
}
export interface AssessmentDetail { exists: boolean; hint: string | null; assessment: Assessment | null; paper: Paper | null; mechanisms: Mechanism[] }
export interface StrategyRecord { id: string; family: string; version?: string; status: string; [k: string]: any }
export interface StrategiesInfo { exists: boolean; hint: string | null; strategies: StrategyRecord[] | null; gaps: Record<string, any> | null; statusCounts: CountItem[]; families: CountItem[] }
export interface PropFirm { file: string; exists: boolean; name: string | null; sourceUrl: string | null; sourceDate: string | null; rules: Record<string, any> | null }
export interface Option { key: string; label: string }
export interface SpecSchema {
  defaults: Record<string, any>; engine: string; simModel: string; strategies: Option[]; sessions: Option[]; directions: Option[]; stopKinds: Option[]; targetKinds: Option[];
  sizing: Option[]; lucid: Option[]; notes: string[];
}
export interface ForwardInfo { cutoff: string; exists: boolean; folder: string | null; files: number; note: string; rules: string[] }

// ALPHA2-PAIR-01 / CLAUDE-CASH-01 – Ergebnisdateien unverändert (PascalCase aus .NET-Records bzw. camelCase aus anonymen Objekten).
export interface PairOverview { exists: boolean; hint: string | null; result: any | null; cash: any | null; register: any | null }
export interface PairStartRow { start: string; fair60: boolean; status: string; passDay: string | null; net: number | null; bestDay: number | null; buffer: number | null }
export interface PairStarts { exists: boolean; hint: string | null; variant: string; slip: number; stress: string; horizon: number; rows: PairStartRow[] }
export interface PairTrade { signalId: number; day: string; session: string; kind: string; side: string; entryUtc: string; exitUtc: string; entry: number | null; stop: number | null; target: number | null; exit: number | null; exitReason: string; net1: number | null }
export interface PairAccount { exists: boolean; hint: string | null; variant: string; slip: number; start: string; detail: any | null; trades: PairTrade[]; chain: any | null }

// PROJECT ALPHA III – Ergebnisse (runs/ALPHA3-*), Entscheidungen P0–P5, 1m-Session mit Delta (nur Forschungshistorie).
export interface Alpha3Overview {
  exists: boolean; hint: string | null; xval: any | null; stats: any | null; mech: any | null; ml: any | null; adverse: any | null;
  robustness: Record<string, any>[]; daily: Record<string, any>[]; money: any | null; inventory: Record<string, any>[];
  /** getrennt beschriftete Blockstatistiken (ALPHA3-MONEY-BLOCKS-01) */ blocks?: any | null; /** ML-Diagnose (ALPHA3-ML-DIAG-01) */ mlDiag?: any | null;
}
export interface Alpha3Trade {
  variant: string; slip: number; signalId: number; day: string; session: string; kind: string; side: string; decision: string; reason: string | null;
  entryUtc: string | null; exitUtc: string | null; entry: number | null; stop: number | null; target: number | null; exit: number | null; exitReason: string | null; net1: number | null;
}
export interface Alpha3Bar { t: string; o: number; h: number; l: number; c: number; v: number; delta: number; lv: [number, number, number][] }
export interface Alpha3Session { exists: boolean; hint: string | null; day: string; session: string; source: string; bars: Alpha3Bar[]; trades: Alpha3Trade[] }

export interface Alpha4Section<T = Record<string, unknown>> { exists: boolean; hint: string | null; data: T | null }
export interface Alpha4PaperPage { exists: boolean; hint: string | null; total: number; page: number; pageSize: number; levels: Record<string, number> | null; rows: Record<string, unknown>[] }

const BASE = apiUrl("/api/alpha");
async function get<T>(path: string, what: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(`${BASE}${path}`, { signal });
  if (r.ok) return (await r.json()) as T;
  let msg = `${what}: HTTP ${r.status}`;
  try { const j = await r.json(); if (j?.error) msg = j.error; } catch { /* kein JSON */ }
  throw new Error(msg);
}

export const alphaApi = {
  overview: (s?: AbortSignal) => get<Overview>("/overview", "Übersicht", s),
  studies: (s?: AbortSignal) => get<StudyInfo[]>("/studies", "Studien", s),
  study: (id: string, s?: AbortSignal) => get<StudyDetail>(`/studies/${encodeURIComponent(id)}`, "Studie", s),
  control: (s?: AbortSignal) => get<ControlInfo>("/control", "Optimizer", s),
  experiments: (query: string, s?: AbortSignal) => get<ExperimentPage>(`/experiments?${query}`, "Leaderboard", s),
  experiment: (hash: string, s?: AbortSignal) => get<AlphaResult>(`/experiments/${encodeURIComponent(hash)}`, "Versuch", s),
  papers: (query: string, s?: AbortSignal) => get<PaperPage>(`/papers?${query}`, "Paper Library", s),
  assessment: (id: string, s?: AbortSignal) => get<AssessmentDetail>(`/papers/assessment?id=${encodeURIComponent(id)}`, "Bewertung", s),
  mechanisms: (s?: AbortSignal) => get<MechanismList>("/mechanisms", "Mechanismen", s),
  strategies: (s?: AbortSignal) => get<StrategiesInfo>("/strategies", "Strategien", s),
  propfirms: (s?: AbortSignal) => get<PropFirm[]>("/propfirms", "Lucid-Regeln", s),
  specSchema: (s?: AbortSignal) => get<SpecSchema>("/spec-schema", "Spec-Schema", s),
  dataQuality: (s?: AbortSignal) => get<DataInfo>("/data-quality", "Datenqualität", s),
  forward: (s?: AbortSignal) => get<ForwardInfo>("/forward", "Vorwärtstest", s),
  pair: (s?: AbortSignal) => get<PairOverview>("/pair", "Vergleich", s),
  alpha3: (s?: AbortSignal) => get<Alpha3Overview>("/alpha3", "ALPHA III", s),
  alpha3Trades: (variant: string, slip: number, s?: AbortSignal) => get<Alpha3Trade[]>(`/alpha3/trades?variant=${variant}&slip=${slip}`, "Trades", s),
  alpha3Session: (day: string, session: string, s?: AbortSignal) => get<Alpha3Session>(`/alpha3/session?day=${day}&session=${session}`, "Session", s),
  alpha4: <T = Record<string, unknown>>(section: "summary" | "board" | "graveyard" | "money", s?: AbortSignal) =>
    get<Alpha4Section<T>>(`/alpha4/${section}`, "ALPHA IV", s),
  alpha4Papers: (query: string, s?: AbortSignal) => get<Alpha4PaperPage>(`/alpha4/papers?${query}`, "Paper Library", s),
  pairStarts: (query: string, s?: AbortSignal) => get<PairStarts>(`/pair/starts?${query}`, "Starts", s),
  pairAccount: (query: string, s?: AbortSignal) => get<PairAccount>(`/pair/account?${query}`, "Konto", s),
};
