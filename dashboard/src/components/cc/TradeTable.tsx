// Kommandozentrale – Trade-Tabelle (Journal, Strategie-Detail). Quelle je Zeile sichtbar, Replay-Link je Trade.
import { Link } from "react-router";
import { PlayCircle } from "lucide-react";
import type { TradeRow } from "@/lib/ccApi";
import { slippageTicks, tradeNet } from "@/lib/cc/metrics";
import { fmtDay, fmtHm, fmtPrice, fmtR } from "@/lib/cc/format";
import { cn } from "@/lib/utils";
import { PnlText, SourceTag, StrategySwatch } from "./ui";

export { replayTarget as replayHref } from "@/lib/cc/replay";
import { replayTarget as replayHref } from "@/lib/cc/replay";

export function TradeTable({ trades, names, showStrategy = true, className, maxRows = 500 }: { trades: TradeRow[]; names?: Record<string, string>; showStrategy?: boolean; className?: string; maxRows?: number }) {
  const rows = trades.slice(0, maxRows);
  return (
    <div className={cn("overflow-auto", className)}>
      <table className="cc-table min-w-[1100px]" data-testid="trade-table">
        <thead>
          <tr>
            <th>Tag</th>
            {showStrategy && <th>Strategie</th>}
            <th>Quelle</th>
            <th>Session</th>
            <th>Seite</th>
            <th className="num">Menge</th>
            <th className="num">Einstieg</th>
            <th className="num">Ausstieg</th>
            <th className="num">Stop / Ziel</th>
            <th className="num" title="Slippage gegenüber erwartetem Fill, positiv = ungünstig">Slip.</th>
            <th className="num">Gebühren</th>
            <th className="num">Netto</th>
            <th className="num">R</th>
            <th>Grund</th>
            <th>Replay</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((t) => {
            const net = tradeNet(t);
            const slip = slippageTicks(t);
            return (
              <tr key={`${t.strategyId}:${t.id}`} className="cc-row">
                <td className="cc-num whitespace-nowrap text-[11.5px]">{fmtDay(t.day)} <span className="text-[var(--cc-muted)]">{fmtHm(t.entryUtc)}</span></td>
                {showStrategy && (
                  <td><span className="flex items-center gap-1.5"><StrategySwatch id={t.strategyId} /><span className="max-w-[160px] truncate">{names?.[t.strategyId] ?? t.strategyId}</span></span></td>
                )}
                <td><SourceTag source={t.source} /></td>
                <td className="text-[11.5px] text-[var(--fg-dim)]">{t.session ?? "–"}</td>
                <td className={t.side === "Long" ? "cc-up" : "cc-down"}>{t.side}</td>
                <td className="num cc-num">{t.qty}</td>
                <td className="num cc-num">{fmtPrice(t.entry)}</td>
                <td className="num cc-num">{fmtPrice(t.exit)} <span className="text-[10px] text-[var(--cc-muted)]">{fmtHm(t.exitUtc)}</span></td>
                <td className="num cc-num text-[11px] text-[var(--fg-dim)]">{fmtPrice(t.stop)} / {fmtPrice(t.target)}</td>
                <td className={cn("num cc-num", slip != null && slip > 0 ? "cc-warn" : "text-[var(--fg-dim)]")}>{slip == null ? "–" : `${slip.toLocaleString("de-DE")} T`}</td>
                <td className="num cc-num text-[var(--fg-dim)]">{t.fees == null ? "–" : t.fees.toLocaleString("de-DE", { minimumFractionDigits: 2 })}</td>
                <td className="num"><PnlText value={net} /></td>
                <td className="num cc-num">{fmtR(t.r)}</td>
                <td className="max-w-[160px] truncate text-[11.5px] text-[var(--fg-dim)]" title={t.setup ?? undefined}>{t.exitReason ?? "–"}</td>
                <td>
                  <Link to={replayHref(t)} className="inline-flex items-center gap-1 whitespace-nowrap text-[11.5px] text-[var(--cc-accent)] hover:underline" title={t.dataKind === "m1" ? "Für diesen Trade liegen nur Minutendaten vor" : "Replay öffnen"}>
                    <PlayCircle className="h-3.5 w-3.5" /> Replay
                  </Link>
                  {t.dataKind === "m1" && <span className="ml-1 text-[10px] text-[var(--cc-warn)]">nur Minutendaten</span>}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
      {trades.length > maxRows && <div className="px-3 py-2 text-[11px] text-[var(--cc-muted)]">{trades.length - maxRows} weitere Trades ausgeblendet – Filter eingrenzen.</div>}
    </div>
  );
}
