// Kommandozentrale – Replay-Ziel eines Trades (rein, Node-getestet).
import type { TradeRow } from "../ccApi.ts";

/** Replay-Ziel im Dashboard. replayUrl kann eine Daten-API sein (z. B. /api/demo/replay?run=&sig=) – dann auf die
 *  passende Dashboard-Ansicht abbilden, nie direkt auf die API navigieren. */
export function replayTarget(t: Pick<TradeRow, "replayUrl" | "day">): string {
  const u = t.replayUrl;
  if (u && u.startsWith("/api/demo/replay")) {
    const q = new URLSearchParams(u.split("?")[1] ?? "");
    const n = new URLSearchParams({ a: "trades" });
    if (q.get("run")) n.set("run", q.get("run")!);
    if (q.get("sig")) n.set("sig", q.get("sig")!);
    return `/demo?${n}`;
  }
  if (u && u.startsWith("/") && !u.startsWith("/api/")) return u;
  return `/backtesting?view=replay&day=${t.day}`;
}
