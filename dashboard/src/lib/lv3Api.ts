// LucidFlex Adaptive Trader V3 (docs/LUCID_V3_FREEZE.md): Typen, API und reine Hilfsfunktionen (Kopfzahlen, Regelvergleich, Gründe).
// Nur Anzeige gespeicherter Simulationswerte – keine Orders, keine Live-Steuerung.
import { apiUrl } from "./apiBase.ts";
import type { LucidProfile } from "./lucidApi.ts";
import type { L21Account, L21Added, L21Outcome, L21Replay } from "./l21Api.ts";

export interface V3Variant { key: string; label: string; maxEntries: number | null; dayLossR: number | null; profitStopR: number | null; profitStopMinTrades: number; supplementOnlyBeforeV1: boolean }
export interface V3Combo { key: string; label: string; kinds: string[] }
export interface V3Removed { id: number; kind: string; day: string; session: string; entryUtc: string; long: boolean; code: string; reason: string; net: number; exitReason: string;
  dayNetBefore: number; tradesBefore: number; regime: string; addDd: number }
export interface V3Effect { key: string; label: string; trades: number; net: number; diffToD0: number; removed: number; removedNet: number; added: number; addedNet: number; maxDd: number;
  greenDays: number; redDays: number }
export interface V3Phase1 { removed: V3Removed[]; added: V3Removed[]; effects: V3Effect[]; interaction: number; codes: Record<string, number>; winners: number; winnersNet: number;
  losers: number; losersNet: number; vetoesD0: number; vetoesAlt: number; ddD0: number; ddAlt: number }
export interface V3Cont { cfg: string; slip: number; trades: number; supplement: number; net: number; pf: number | null; winRate: number; maxDd: number; lossStreak: number; activeDays: number;
  greenDays: number; redDays: number; noSignalDays: number; netLondon: number; netNy: number; withoutBest1: number; withoutBest5: number; months: Record<string, number>;
  blocks: Record<string, number>; blockedWin: number; blockedLoss: number; blockedNet: number }
export interface V3Blocked { cfg: string; id: number; kind: string; day: string; session: string; entryUtc: string; code: string; reason: string; net: number; dayNetBefore: number; tradesBefore: number }
export interface V3Agg { cfg: string; qty: number; slip: number; mode: string; h: number; n: number; passed: number; lost: number; open: number; fundedLost: number; payouts: number;
  medianPassCal: number | null; meanPassCal: number | null; medianFirstPayCal: number | null; traderMean: number; meanNet: number; maxDd: number; meanMaxDd: number; vetoes: number;
  gapOverruns: number; dllHits: number }
export interface V3Trans { cfg: string; h: number; n: number; newlyPassed: number; passMissed: number; newlyLost: number; lossPrevented: number; newlyPassedStarts: string[]; passMissedStarts: string[] }
export interface V3Window { start: string; end: string; exchDays: number; signals: number; trades: number; green: number; red: number; noSetup: number; avgWin: number; avgLoss: number;
  bestDay: number; consPct: number | null; net: number; required: number; distance: number; remainingDd: number; status: string; reason: string; flags: string[]; costs: number;
  blockedNet: number; blocked: number }
export interface V3ReasonAgg { cfg: string; h: number; n: number; primary: Record<string, number>; flags: Record<string, number>; missingData: number; meanSignals: number; meanTrades: number;
  meanGreen: number; meanRed: number; meanNoSetup: number; meanNet: number; meanDistance: number; meanAvgWin: number; meanAvgLoss: number; expectancyPerSignal: number }
export interface V3Mc { cfg: string; h: number; len: number; paths: number; passed: number; lost: number; open: number; medianPassDay: number | null }
export interface V3Test { cfg: string; meanDiff: number; totalDiff: number; p: number; pHolm: number; significant: boolean }
export interface V3NonOverlap { cfg: string; h: number; n: number; passed: number; lost: number; starts: string[] }
export interface V3Robust { cfg: string; criteria: { text: string; value: string; ok: boolean }[]; robust: boolean }
export interface V3Freq { combo: string; candidates: number; perDay: Record<string, number>; perMonth: Record<string, number>; perKind: Record<string, number>; perSession: Record<string, number> }
export interface V3CfgInfo { key: string; combo: string; variant: string; label: string }
export interface V3Run {
  runId: string; createdUtc: string; sourceRun: string;
  config: { feePerSideUsd: number; contracts: number[]; slipTicks: number[]; horizons: number[]; mainHorizon: number; monthHorizon: number; variants: V3Variant[]; combos: V3Combo[];
    monteCarlo: { paths: number; blockDays: number; seed: number }; bootstrap: { resamples: number; blockDays: number; alpha: number }; robust: { maxDdFactor: number } };
  profile: LucidProfile; tickSize: number; pointValue: number; days: number; firstDay: string; lastDay: string; cfgs: V3CfgInfo[];
  checks: { name: string; expected: string; actual: string; ok: boolean }[]; startsPerH: Record<string, number>; excludedPerH: Record<string, number>; phase1: V3Phase1;
  continuous: V3Cont[]; added: L21Added[]; blocked: V3Blocked[]; aggregates: V3Agg[]; transitions: V3Trans[]; reasons: V3ReasonAgg[]; monteCarlo: V3Mc[]; tests: V3Test[];
  nonOverlap: V3NonOverlap[]; robust: V3Robust[]; frequency: V3Freq[]; notes: string[]; seconds: number;
}
export interface V3RunSummary { runId: string; createdUtc: string; sourceRun: string; robust: number }
export type V3Account = L21Account & { skipped: { id: number; kind: string; day: string; session: string; entryUtc: string; long: boolean; net1: number; code: string }[] };

const base = () => apiUrl("/api/backtest/ofv2/v3");
async function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  const r = await fetch(url, { signal });
  if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
  return r.json() as Promise<T>;
}
const enc = encodeURIComponent;
export interface V3AccountKey { cfg: string; start: string; qty?: number; slip?: number; mode?: string; h?: number }
/** Kontoabfrage: Standardwerte (3 MNQ, 1 Tick, offen sicher, 21 Tage) weggelassen. */
export function accountQueryV3(k: V3AccountKey): string {
  const p = new URLSearchParams({ cfg: k.cfg, start: k.start });
  if (k.qty != null && k.qty !== 3) p.set("qty", String(k.qty));
  if (k.slip != null && k.slip !== 1) p.set("slip", String(k.slip));
  if (k.mode && k.mode !== "OpenSure") p.set("mode", k.mode);
  if (k.h != null && k.h !== 21) p.set("h", String(k.h));
  return p.toString();
}
export const lv3Api = {
  runs: (signal?: AbortSignal) => getJson<V3RunSummary[]>(`${base()}/runs`, signal),
  run: (id: string, signal?: AbortSignal) => getJson<V3Run>(`${base()}/runs/${enc(id)}`, signal),
  outcomes: (id: string, cfg: string, h: number, signal?: AbortSignal) => getJson<L21Outcome[]>(`${base()}/runs/${enc(id)}/outcomes?cfg=${enc(cfg)}&h=${h}`, signal),
  windows: (id: string, cfg: string, h: number, signal?: AbortSignal) => getJson<V3Window[]>(`${base()}/runs/${enc(id)}/windows?cfg=${enc(cfg)}&h=${h}`, signal),
  account: (id: string, k: V3AccountKey, signal?: AbortSignal) => getJson<V3Account>(`${base()}/runs/${enc(id)}/account?${accountQueryV3(k)}`, signal),
  replay: (id: string, day: string, session: string, signal?: AbortSignal) => getJson<L21Replay>(`${base()}/runs/${enc(id)}/replay?day=${enc(day)}&session=${enc(session)}`, signal),
  start: async (): Promise<{ runId: string }> => {
    const r = await fetch(`${base()}/run`, { method: "POST" });
    if (!r.ok) throw new Error((await r.json().catch(() => null))?.error ?? `HTTP ${r.status}`);
    return r.json();
  },
};

export const cfgKey = (combo: string, variant: string) => `${combo}-${variant}`;
export const BASE_CFG = "A-D0";
export const aggV3 = (run: V3Run, cfg: string, h: number, qty = 3, slip = 1, mode = "OpenSure") =>
  run.aggregates.find((a) => a.cfg === cfg && a.h === h && a.qty === qty && a.slip === slip && a.mode === mode) ?? null;
export const contV3 = (run: V3Run, cfg: string, slip = 1) => run.continuous.find((c) => c.cfg === cfg && c.slip === slip) ?? null;
export const mcV3 = (run: V3Run, cfg: string, h: number) => run.monteCarlo.find((m) => m.cfg === cfg && m.h === h) ?? null;

export interface V3Head { threeWeeks: { passed: number; n: number }; month: { passed: number; n: number }; lost: { h21: number; h30: number; h60: number }; avgDays: number | null;
  maxDd: number; meanDd: number; firstPayout: { count: number; n: number; medianDays: number | null; traderMean: number } }
/** Kopfzahlen einer Konfiguration: 3 Wochen (Tag 21), Monat (Tag 30), Kontoverluste, Ø Dauer bis Bestehen (Tag 60), Max. DD im 21-Tage-Fenster, erste Auszahlung (Tag 60). */
export function headV3(run: V3Run, cfg: string, qty = 3, slip = 1): V3Head | null {
  const a21 = aggV3(run, cfg, run.config.mainHorizon, qty, slip), a30 = aggV3(run, cfg, run.config.monthHorizon, qty, slip), a60 = aggV3(run, cfg, 60, qty, slip);
  if (!a21 || !a30 || !a60) return null;
  return {
    threeWeeks: { passed: a21.passed, n: a21.n }, month: { passed: a30.passed, n: a30.n }, lost: { h21: a21.lost, h30: a30.lost, h60: a60.lost },
    avgDays: a60.meanPassCal, maxDd: a21.maxDd, meanDd: a21.meanMaxDd,
    firstPayout: { count: a60.payouts, n: a60.n, medianDays: a60.medianFirstPayCal, traderMean: a60.traderMean },
  };
}

export interface RuleRow { cfg: string; variant: V3Variant; trades: number; net: number[]; diff: number; maxDd: number; green: number; red: number; blockedWin: number; blockedLoss: number;
  blockedNet: number; passed21: number; passed30: number; passed60: number; lost60: number; n21: number; mc21: number | null; mc30: number | null; pHolm: number | null; robust: boolean | null }
/** Regelvergleich D0–D5 (+ALT) einer Kombination: fortlaufend (1 MNQ) und Konten (qty, slip). Differenz gegen die eigene D0-Zeile. */
export function ruleRows(run: V3Run, combo: string, qty = 3, slip = 1): RuleRow[] {
  const d0 = contV3(run, cfgKey(combo, "D0"), 1);
  return run.config.variants.map((v) => {
    const k = cfgKey(combo, v.key);
    const c = contV3(run, k, 1)!;
    const a = (h: number) => aggV3(run, k, h, qty, slip);
    const mc = (h: number) => { const m = mcV3(run, k, h); return m ? m.passed / m.paths : null; };
    return {
      cfg: k, variant: v, trades: c.trades, net: run.config.slipTicks.map((s) => contV3(run, k, s)?.net ?? 0), diff: d0 ? Math.round((c.net - d0.net) * 100) / 100 : 0, maxDd: c.maxDd,
      green: c.greenDays, red: c.redDays, blockedWin: c.blockedWin, blockedLoss: c.blockedLoss, blockedNet: c.blockedNet,
      passed21: a(21)?.passed ?? 0, passed30: a(30)?.passed ?? 0, passed60: a(60)?.passed ?? 0, lost60: a(60)?.lost ?? 0, n21: a(21)?.n ?? 0,
      mc21: mc(run.config.mainHorizon), mc30: mc(run.config.monthHorizon), pHolm: run.tests.find((t) => t.cfg === k)?.pHolm ?? null,
      robust: run.robust.find((r) => r.cfg === k)?.robust ?? null,
    };
  });
}

export const REASON_ORDER = ["bestanden", "6", "7", "4", "5", "1", "2", "3"] as const;
export const REASON_LABEL: Record<string, string> = {
  bestanden: "bestanden", "1": "(1) zu wenige Signale", "2": "(2) zu wenige Gewinntage", "3": "(3) Erwartung zu niedrig", "4": "(4) Kosten zu hoch",
  "5": "(5) Tage zu früh beendet", "6": "(6) Verluste zu groß", "7": "(7) Consistency blockiert", "8": "(8) fehlende Daten",
};
/** Hauptgründe einer Konfiguration als Zeilen (Anzahl, Anteil), fehlende Daten getrennt. */
export function reasonRows(r: V3ReasonAgg): { key: string; label: string; count: number; share: number; flagged: number }[] {
  const rows = REASON_ORDER.map((k) => ({ key: k, label: REASON_LABEL[k], count: r.primary[k] ?? 0, share: r.n > 0 ? (r.primary[k] ?? 0) / r.n : 0, flagged: r.flags[k] ?? 0 }));
  return [...rows, { key: "8", label: REASON_LABEL["8"], count: r.missingData, share: 0, flagged: r.missingData }];
}

export const VARIANT_COLOR: Record<string, string> = { D0: "#eefcf6", D1: "#22b8f0", D2: "#f0566a", D3: "#3cf0a0", D4: "#2dd4bf", D5: "#f0b429", ALT: "#8fa3b8" };
export const BLOCK_LABEL_V3: Record<string, string> = { POSITION_OPEN: "Position offen", MAX_ENTRIES: "max. 2 Einstiege", D9_STOP: "D9 (−2R)", PROFIT_STOP: "Gewinnstopp",
  SUPPLEMENT_AFTER_V1: "Ergänzung nach V1", ACCOUNT_VETO: "Konto-Veto", FREED: "erst durch Sperre möglich" };
