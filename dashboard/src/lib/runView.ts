// Einheitliche Sicht auf gespeicherte Läufe für „Ergebnisse“: Equity und zeitgleicher Drawdown aus geschlossenen Trades, Kennzahlen
// aus denselben Trades. Nur Umrechnung gespeicherter Werte – keine Simulation, keine geschätzten Werte (fehlt etwas: null).

export interface ClosedTrade { t: number; net: number; fees?: number | null; period?: string | null }
export interface EquitySeries { t: number[]; equity: number[]; drawdown: number[]; period: (string | null)[] }

/** Kumuliertes Netto je geschlossenem Trade (Start 0) und Abstand zum bisherigen Hoch (≤ 0), zeitlich sortiert. */
export function equitySeries(trades: readonly ClosedTrade[]): EquitySeries {
  const xs = [...trades].filter((x) => Number.isFinite(x.t) && Number.isFinite(x.net)).sort((a, b) => a.t - b.t);
  const out: EquitySeries = { t: [], equity: [], drawdown: [], period: [] };
  let eq = 0, peak = 0;
  for (const x of xs) {
    eq += x.net; if (eq > peak) peak = eq;
    out.t.push(x.t); out.equity.push(round2(eq)); out.drawdown.push(round2(eq - peak)); out.period.push(x.period ?? null);
  }
  return out;
}

export interface TradeFigures {
  trades: number; net: number; fees: number | null; grossProfit: number; grossLoss: number; profitFactor: number | null; winRate: number | null;
  expectancy: number | null; avgWin: number | null; avgLoss: number | null; maxDrawdown: number; longestWinStreak: number; longestLossStreak: number;
  best: number | null; worst: number | null;
}

export function tradeFigures(trades: readonly ClosedTrade[]): TradeFigures {
  const xs = [...trades].sort((a, b) => a.t - b.t);
  const wins = xs.filter((x) => x.net > 0), losses = xs.filter((x) => x.net < 0);
  const gp = wins.reduce((a, x) => a + x.net, 0), gl = -losses.reduce((a, x) => a + x.net, 0);
  const net = xs.reduce((a, x) => a + x.net, 0);
  const feesKnown = xs.length > 0 && xs.every((x) => x.fees != null);
  let w = 0, l = 0, bw = 0, bl = 0;
  for (const x of xs) {
    if (x.net > 0) { w++; l = 0; } else if (x.net < 0) { l++; w = 0; } else { w = 0; l = 0; }
    bw = Math.max(bw, w); bl = Math.max(bl, l);
  }
  const dd = equitySeries(xs).drawdown;
  return {
    trades: xs.length, net: round2(net), fees: feesKnown ? round2(xs.reduce((a, x) => a + (x.fees ?? 0), 0)) : null,
    grossProfit: round2(gp), grossLoss: round2(gl), profitFactor: gl > 0 ? gp / gl : null,
    winRate: xs.length ? wins.length / xs.length : null, expectancy: xs.length ? net / xs.length : null,
    avgWin: wins.length ? gp / wins.length : null, avgLoss: losses.length ? -gl / losses.length : null,
    maxDrawdown: dd.length ? -Math.min(0, ...dd) : 0, longestWinStreak: bw, longestLossStreak: bl,
    best: xs.length ? Math.max(...xs.map((x) => x.net)) : null, worst: xs.length ? Math.min(...xs.map((x) => x.net)) : null,
  };
}

function round2(v: number) { return Math.round(v * 100) / 100; }

/** Robustheitszustand je Prüfung: Ergebnis da, berechenbar, für diesen Lauf nicht möglich, im Projekt nicht implementiert. */
export type RobustStatus = "result" | "compute" | "unavailable" | "missing";
export const ROBUST_LABEL: Record<RobustStatus, string> = {
  result: "Ergebnis vorhanden", compute: "berechenbar", unavailable: "für diesen Lauf nicht möglich", missing: "nicht implementiert",
};
