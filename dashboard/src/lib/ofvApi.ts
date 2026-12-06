// Client für „Fehlausbruch – Orderflow am 1m-Schluss“ (/api/backtest/orderflow-variants) und den Datenbestand (/api/backtest/data-inventory).
// Regeln: docs/ORDERFLOW_1M_VARIANTS.md · Daten: docs/SESSION_DATA_INVENTORY.md. Nur Simulation – keine Orders.
import { apiUrl } from "./apiBase.ts";
import type { SearchFigures } from "./robustnessApi.ts";

export interface DataInventory {
  source: string; doc: string; sessions: number; london: number; newYork: number; candles: number; orderflow1m: number; real4RxV: number; serverHistory5m: number;
  perVariant: { kind: string; usable: number; note: string }[];
}
export interface OfOutcomes { candidates: number; confirmed: number; rejected: number; dataMissing: number; positionOpen: number; closeOut: number; executed: number; }
export interface OfCellView { session: OfSession; slippageTicks: number; figures: SearchFigures; outcomes: OfOutcomes; }
export type OfSession = "London" | "NewYork" | "Beide";
export interface OfVariantView { id: string; level: string; filter: string; label: string; cells: OfCellView[]; }
export interface OfComparison {
  variantId: string; baseId: string; session: OfSession; netDiff: number; baseTrades: number; filterTrades: number;
  avoidedLosses: number; avoidedLossNet: number; missedWins: number; missedWinNet: number; unknown: number; unknownBaseNet: number; extraTrades: number; extraNet: number;
}
export interface OfRunView {
  runId: string; createdUtc: string; rulesDoc: string; inventoryDoc: string; dataNote: string; sessions: number; london: number; newYork: number;
  feePerSide: number; baseSlippage: number; rMultiple: number; control: string[]; notes: string[]; dataSet?: string | null;
  variants: OfVariantView[]; comparisons: OfComparison[]; levels: { level: string; candidates: number; openingRangeIncomplete: number; skippedBothDirections: number }[];
}
export interface OfRunSummary { runId: string; createdUtc: string; sessions: number; variants: { id: string; label: string; trades: number; net: number }[]; dataSet?: string | null; period?: string | null; }
export interface OfTrade {
  index: number; candidateId: number; session: string; day: string; side: string; entryUtc: string; entry: number; exitUtc: string; exit: number;
  stop: number; target: number; net: number; exitReason: string; ambiguous: boolean;
}
export type OfGroup = "avoided" | "missed" | "unknown" | "extra";
export interface OfJournal { variant: string; session: string; slippage: number; group?: OfGroup; fromVariant?: string; trades: OfTrade[]; }
export interface OfStep { kind: string; time: string; view: string; text: string; threshold: number | null; value: number | null; result: string | null; }
export interface OfCandidate {
  id: number; sessionId: string; session: string; day: string; direction: string; levelKind: string; level: number; levelFrom: string; levelKnownAt: string;
  signalBarOpen: string; decidedAt: string; barOpen: number; barHigh: number; barLow: number; barClose: number; stop: number; sessionBars: number;
  deltaResult: string; delta: number | null; hvnResult: string; hvnPriceRow: number | null; hvnZoneLow: number | null; hvnZoneHigh: number | null;
  haResult: string; haThreshold: number | null; haPrice: number | null; haValue: number | null; steps: OfStep[];
}
export interface OfCandidateView {
  variant: string; label: string; candidate: OfCandidate; outcome: string; steps: OfStep[]; trade: OfTrade | null;
  /** Variante, aus der der Trade stammt (bei Vergleichsgruppen die Basis). */
  tradeVariant: string; tradeLabel: string; rMultiple: number; slippage: number;
}
export interface OfBar { t: string; open: number; high: number; low: number; close: number; volume: number; delta: number; cvd: number; rows: [number, number, number][]; }
export interface OfBars { session: string; day: string; grid: number; rawTick: number; note: string; bars: OfBar[]; }

const BASE = apiUrl("/api/backtest/orderflow-variants");

async function body<T>(r: Response, what: string): Promise<T> {
  if (!r.ok) {
    let msg = `${what}: HTTP ${r.status}`;
    try { const j = await r.json(); if (j?.error) msg = `${what}: ${j.error}`; } catch { /* kein JSON */ }
    throw new Error(msg);
  }
  return (await r.json()) as T;
}

export const OUTCOME_LABEL: Record<string, string> = {
  "ausgeführt": "tatsächlich ausgeführt", "bestätigt": "Signal bestätigt", "verworfen": "fachlich verworfen", "daten-fehlen": "Daten fehlen",
  "position-offen": "Position bereits offen", "close-out": "Close-Out-Fenster",
};
export const SESSION_LABEL: Record<OfSession, string> = { London: "London", NewYork: "New York", Beide: "London + New York" };

export const ofvApi = {
  inventory: (signal?: AbortSignal) => fetch(apiUrl("/api/backtest/data-inventory"), { signal }).then((r) => body<DataInventory>(r, "Datenbestand")),
  runs: (signal?: AbortSignal) => fetch(`${BASE}/runs`, { signal }).then((r) => body<OfRunSummary[]>(r, "Variantenläufe")),
  run: (id: string, signal?: AbortSignal) => fetch(`${BASE}/runs/${encodeURIComponent(id)}`, { signal }).then((r) => body<OfRunView>(r, "Variantenlauf")),
  start: () => fetch(`${BASE}/run`, { method: "POST" }).then((r) => body<{ runId: string }>(r, "Start")),
  journal: (id: string, variant: string, session: string, group?: OfGroup | null, signal?: AbortSignal) => {
    const p = new URLSearchParams({ variant, session });
    if (group) p.set("group", group);
    return fetch(`${BASE}/runs/${encodeURIComponent(id)}/journal?${p}`, { signal }).then((r) => body<OfJournal>(r, "Journal"));
  },
  candidate: (id: string, variant: string, cid: number, tradeVariant?: string | null, signal?: AbortSignal) =>
    fetch(`${BASE}/runs/${encodeURIComponent(id)}/candidate?${new URLSearchParams({ variant, cid: String(cid), ...(tradeVariant ? { tv: tradeVariant } : {}) })}`, { signal })
      .then((r) => body<OfCandidateView>(r, "Kandidat")),
  bars: (session: string, day: string, signal?: AbortSignal) =>
    fetch(`${BASE}/bars?${new URLSearchParams({ session, day })}`, { signal }).then((r) => body<OfBars>(r, "1m-Kerzen")),
};

/** Zelle einer Variante für Session und Slippage (null = nicht vorhanden, nie 0). */
export const cellOf = (v: OfVariantView | undefined, session: OfSession, slip: number) => v?.cells.find((c) => c.session === session && c.slippageTicks === slip) ?? null;
