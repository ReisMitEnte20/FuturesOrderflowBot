// Kommandozentrale – Strategie-Übersicht: eine Zeile je Strategie, Klick öffnet die Detailseite.
import { useNavigate } from "react-router";
import { ChevronRight } from "lucide-react";
import type { StrategySummary } from "@/lib/ccApi";
import { displayStatus, MODE_META } from "@/lib/cc/status";
import { fmtAge } from "@/lib/cc/stale";
import { fmtInt, fmtPrice, fmtVersion } from "@/lib/cc/format";
import { cn } from "@/lib/utils";
import { ArmedBadge } from "./AlgorithmInspector";
import { Pill, PnlText, SourceTag, StrategySwatch } from "./ui";

export function ConditionMini({ s, stale }: { s: StrategySummary["conditionsSummary"]; stale?: boolean }) {
  if (!s) return <span className="text-[11px] text-[var(--cc-muted)]">–</span>;
  return (
    <span className={cn("flex items-center gap-2", stale && "opacity-50")} title={`${s.passed} von ${s.total} Pflichtbedingungen erfüllt (Zählung, keine Wahrscheinlichkeit)${stale ? " – Stand veraltet" : ""}`}>
      <span className="flex gap-[2px]">
        {Array.from({ length: s.total }, (_, i) => (
          <span key={i} className="h-[9px] w-[5px] rounded-[1px]" style={{ background: i < s.passed && !stale ? "var(--cc-up)" : "var(--cc-line-2)" }} />
        ))}
      </span>
      <span className="cc-num whitespace-nowrap text-[11.5px] text-[var(--fg-dim)]">{s.passed} von {s.total}</span>
    </span>
  );
}

export function PositionInline({ s }: { s: StrategySummary }) {
  const p = s.position;
  if (!p) return <span className="text-[var(--cc-muted)]">flat</span>;
  return (
    <span className="cc-num whitespace-nowrap">
      <span className={p.side === "Long" ? "cc-up" : "cc-down"}>{p.side === "Long" ? "LONG" : "SHORT"} {p.qty}</span>
      <span className="text-[var(--fg-dim)]"> @ {fmtPrice(p.avg)}</span>
    </span>
  );
}

export function StrategyTable({ strategies, selected, className }: { strategies: StrategySummary[]; selected?: string | null; className?: string }) {
  const nav = useNavigate();
  return (
    <div className={cn("overflow-x-auto", className)}>
      <table className="cc-table min-w-[1180px]" data-testid="strategy-table">
        <thead>
          <tr>
            <th>Strategie</th>
            <th>Modus</th>
            <th>Status</th>
            <th>Kurzgrund</th>
            <th>Orders</th>
            <th>Position</th>
            <th className="num whitespace-nowrap min-w-[150px]">Tages-PnL</th>
            <th className="num">Trades</th>
            <th className="min-w-[150px]">Pflichtbedingungen</th>
            <th className="num">Telemetrie</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {strategies.map((s) => {
            const st = displayStatus(s);
            return (
              <tr key={s.id} className={cn("cc-row cursor-pointer", selected === s.id && "cc-row-active")} onClick={() => nav(`/strategies/${encodeURIComponent(s.id)}`)} title="Detailseite öffnen">
                <td>
                  <div className="flex items-center gap-2">
                    <StrategySwatch id={s.id} />
                    <div className="min-w-0">
                      <div className="truncate font-medium text-[var(--fg)]">{s.name}</div>
                      <div className="max-w-[340px] truncate cc-num text-[10px] text-[var(--cc-muted)]" title={`${fmtVersion(s.version)} · ${s.instrument} · ${s.origin}`}>{fmtVersion(s.version)} · {s.instrument}</div>
                    </div>
                  </div>
                </td>
                <td><Pill tone={s.mode === "atas-sim" ? "neutral" : s.mode === "shadow" ? "info" : "muted"} title={MODE_META[s.mode].title}>{MODE_META[s.mode].short}</Pill></td>
                <td><Pill tone={st.tone}>{st.label}</Pill></td>
                <td className="max-w-[300px]"><span className="line-clamp-2 text-[11.5px] leading-snug text-[var(--fg-dim)]">{s.statusText}</span></td>
                <td><ArmedBadge s={s} /></td>
                <td><PositionInline s={s} /></td>
                <td className="num">
                  <div className="flex items-center justify-end gap-1.5">
                    <PnlText value={s.dayPnl} />
                    {s.dayPnl != null && <SourceTag source={s.dayPnlSource} />}
                  </div>
                </td>
                <td className="num cc-num">{fmtInt(s.tradesToday)}</td>
                <td><ConditionMini s={s.conditionsSummary} stale={s.stale} /></td>
                <td className={cn("num cc-num text-[11px]", s.stale ? "text-[var(--cc-warn)]" : "text-[var(--cc-muted)]")}>{s.telemetryAgeSeconds == null ? "–" : s.stale ? <span title={`Telemetrie veraltet seit ${fmtAge(s.telemetryAgeSeconds)}`}>⚠ {fmtAge(s.telemetryAgeSeconds)}</span> : fmtAge(s.telemetryAgeSeconds)}</td>
                <td><ChevronRight className="h-4 w-4 text-[var(--cc-muted)]" /></td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
