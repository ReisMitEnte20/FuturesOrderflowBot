// Kommandozentrale – Position, Schutzorders, Risiko und Tages-PnL je Quelle.
// Regeln: Sim-Fills, Shadow und Backtest werden nie zusammengerechnet; eine geplante Schutzorder ist nie „bestätigt“.
import type { PnlBlock, PositionView, RiskView } from "@/lib/ccApi";
import { ladder, rewardRisk, ticksBetween } from "@/lib/cc/position";
import { protectiveMeta } from "@/lib/cc/status";
import { fmtAge } from "@/lib/cc/stale";
import { fmtInt, fmtPrice, fmtR, fmtTicks, fmtTime, fmtUsd } from "@/lib/cc/format";
import { cn } from "@/lib/utils";
import { DataNotice, KV, Pill, PnlText, SourceTag, StrategySwatch, useNow } from "./ui";

// ---------------------------------------------------------------- Tages-PnL je Quelle
export function PnlStrip({ blocks, className }: { blocks: PnlBlock[]; className?: string }) {
  const now = useNow(1000);
  if (!blocks.length) return <div className={cn("cc-panel", className)}><DataNotice kind="empty">Keine Tageskennzahlen vom Backend.</DataNotice></div>;
  return (
    <div className={cn("grid gap-2", className)} style={{ gridTemplateColumns: `repeat(auto-fit, minmax(250px, 1fr))` }} data-testid="pnl-strip">
      {blocks.map((b) => {
        const age = (now - Date.parse(b.asOfUtc)) / 1000;
        const budgetPct = b.lossLimit && b.lossBudgetLeft != null ? Math.max(0, Math.min(1, b.lossBudgetLeft / b.lossLimit)) : null;
        const targetPct = b.dayTarget && b.realized != null ? Math.max(0, Math.min(1, b.realized / b.dayTarget)) : null;
        return (
          <div key={`${b.strategyId}:${b.source}`} className="cc-panel px-3 py-2">
            <div className="flex items-center gap-2">
              <StrategySwatch id={b.strategyId} />
              <span className="truncate text-[12px] text-[var(--fg-dim)]">{b.label}</span>
              <SourceTag source={b.source} className="ml-auto" />
            </div>
            <div className="mt-1 flex items-baseline gap-3">
              <PnlText value={b.realized} className="text-[20px] font-semibold leading-tight" />
              <span className="text-[11px] text-[var(--cc-muted)]">realisiert</span>
              <span className="ml-auto text-right">
                <PnlText value={b.unrealized} className="text-[12.5px]" />
                <span className="block text-[10px] text-[var(--cc-muted)]">offen</span>
              </span>
            </div>
            <div className="mt-1.5 grid grid-cols-3 gap-2 text-[11px]">
              <span className="text-[var(--cc-muted)]">Trades <b className="cc-num font-normal text-[var(--fg)]">{b.trades}</b> <span className="cc-num">({b.winners}/{b.losers})</span></span>
              <span className="text-[var(--cc-muted)]">Pos. <b className="cc-num font-normal text-[var(--fg)]">{b.openPositions}</b> · Ord. <b className="cc-num font-normal text-[var(--fg)]">{b.openOrders}</b></span>
              <span className={cn("text-right", age > 10 ? "text-[var(--cc-warn)]" : "text-[var(--cc-muted)]")}>{age > 10 ? `veraltet ${fmtAge(age)}` : `Stand ${fmtTime(b.asOfUtc)}`}</span>
            </div>
            {(budgetPct != null || targetPct != null) && (
              <div className="mt-1.5 grid grid-cols-2 gap-3">
                {budgetPct != null && <Meter label="Verlustbudget" value={budgetPct} text={`${fmtUsd(b.lossBudgetLeft, { digits: 0 })} / ${fmtUsd(b.lossLimit, { digits: 0 })}`} tone={budgetPct < 0.3 ? "error" : budgetPct < 0.6 ? "warn" : "ok"} />}
                {targetPct != null && <Meter label="Tagesziel" value={targetPct} text={`${fmtUsd(b.realized, { digits: 0 })} / ${fmtUsd(b.dayTarget, { digits: 0 })}`} tone="info" />}
              </div>
            )}
          </div>
        );
      })}
    </div>
  );
}

function Meter({ label, value, text, tone }: { label: string; value: number; text: string; tone: "ok" | "warn" | "error" | "info" }) {
  const c = tone === "ok" ? "var(--cc-up)" : tone === "warn" ? "var(--cc-warn)" : tone === "error" ? "var(--cc-down)" : "var(--cc-info)";
  return (
    <div title={`${label}: ${text}`}>
      <div className="flex justify-between text-[10px] text-[var(--cc-muted)]"><span>{label}</span><span className="cc-num">{text}</span></div>
      <div className="mt-[3px] h-[4px] rounded-[1px] bg-[var(--cc-surface-3)]"><div className="h-full rounded-[1px]" style={{ width: `${value * 100}%`, background: c }} /></div>
    </div>
  );
}

// ---------------------------------------------------------------- Position
export function PositionCard({ position, strategyName, price, className }: { position: PositionView | null | undefined; strategyName?: string; price?: number | null; className?: string }) {
  if (!position) {
    return (
      <div className={cn("cc-panel", className)}>
        <header className="cc-head"><h2 className="cc-title">Position</h2>{strategyName && <span className="ml-auto truncate text-[11px] text-[var(--cc-muted)]">{strategyName}</span>}</header>
        <div className="px-3 py-4 text-[13px] text-[var(--fg-dim)]">Keine offene Position <span className="text-[var(--cc-muted)]">(flat)</span></div>
      </div>
    );
  }
  const p = position;
  const cur = price ?? p.last ?? null;
  const lad = ladder(p.stop, p.avg, p.target, cur);
  const long = p.side === "Long";
  const stopM = protectiveMeta(p.stopOrder), tgtM = protectiveMeta(p.targetOrder);
  const stopT = Math.abs(ticksBetween(p.avg, p.stop)), tgtT = Math.abs(ticksBetween(p.target, p.avg));
  return (
    <div className={cn("cc-panel", className)} data-testid="position-card">
      <header className="cc-head">
        <h2 className="cc-title">Position</h2>
        <SourceTag source={p.source} />
        {strategyName && <span className="ml-auto truncate text-[11px] text-[var(--cc-muted)]">{strategyName}</span>}
      </header>
      <div className="px-3 py-2.5">
        <div className="flex items-baseline gap-3">
          <span className={cn("cc-num text-[20px] font-bold tracking-wide", long ? "cc-up" : "cc-down")}>{long ? "LONG" : "SHORT"} · {p.qty} MNQ</span>
          <span className="ml-auto text-right">
            <PnlText value={p.unrealized} className="text-[17px] font-semibold" />
            <span className="block text-[10px] text-[var(--cc-muted)]">unrealisiert · {fmtR(p.currentR)}</span>
          </span>
        </div>
        <div className="mt-2 grid grid-cols-4 gap-2 text-[11px]">
          <Px k="Entry" v={p.avg} />
          <Px k="Aktuell" v={cur} />
          <Px k="Stop" v={p.stop} cls="cc-down" sub={`${stopT} T`} />
          <Px k="Target" v={p.target} cls="cc-up" sub={`${tgtT} T`} />
        </div>
        {/* Leiste Stop – Entry – Target */}
        <div className="mt-3" aria-label="Lage zwischen Stop und Target">
          <div className="relative h-[8px] rounded-[2px]" style={{ background: `linear-gradient(90deg, rgba(240,86,106,0.55) 0%, rgba(240,86,106,0.18) ${lad.entry * 100}%, rgba(38,199,154,0.18) ${lad.entry * 100}%, rgba(38,199,154,0.55) 100%)` }}>
            <span className="absolute top-[-3px] h-[14px] w-[2px] bg-[var(--fg)]" style={{ left: `calc(${lad.entry * 100}% - 1px)` }} title="Entry" />
            {lad.current != null && (
              <span className="absolute top-[-5px] h-[18px] w-[3px] rounded-sm bg-[var(--cc-accent)] shadow-[0_0_0_2px_var(--cc-bg)]" style={{ left: `calc(${Math.max(0, Math.min(1, lad.current)) * 100}% - 1.5px)` }} title={`Aktuell ${fmtPrice(cur)}`} />
            )}
          </div>
          <div className="mt-1 flex justify-between text-[10px] text-[var(--cc-muted)]"><span>Stop</span><span>Entry</span><span>Target · CRV {rewardRisk(p.side, p.avg, p.stop, p.target)?.toLocaleString("de-DE") ?? "–"}</span></div>
          {!lad.valid && <DataNotice kind="stale" className="px-0">Entry liegt nicht zwischen Stop und Target – Werte prüfen.</DataNotice>}
        </div>
        {/* Schutzorders – geplant ≠ bestätigt */}
        <div className="mt-2.5 grid grid-cols-2 gap-2 border-t border-[var(--cc-line)] pt-2 text-[11.5px]">
          <div className="flex items-center justify-between gap-2"><span className="text-[var(--cc-muted)]">Stop-Order</span><Pill tone={stopM.tone}>{stopM.label}</Pill></div>
          <div className="flex items-center justify-between gap-2"><span className="text-[var(--cc-muted)]">Target-Order</span><Pill tone={tgtM.tone}>{tgtM.label}</Pill></div>
          <div className="col-span-2 text-[11px] text-[var(--cc-muted)]">OCO: <span className="text-[var(--fg-dim)]">{p.oco ?? "keine Angabe"}</span></div>
        </div>
      </div>
    </div>
  );
}

function Px({ k, v, cls, sub }: { k: string; v: number | null | undefined; cls?: string; sub?: string }) {
  return (
    <div className="rounded-[4px] border border-[var(--cc-line)] bg-[var(--cc-surface)] px-2 py-1">
      <div className="text-[10px] text-[var(--cc-muted)]">{k}</div>
      <div className={cn("cc-num text-[13px] text-[var(--fg)]", cls)}>{fmtPrice(v)}</div>
      {sub && <div className="cc-num text-[10px] text-[var(--cc-muted)]">{sub}</div>}
    </div>
  );
}

// ---------------------------------------------------------------- Risiko
export function RiskCard({ risk, title = "Risiko", className }: { risk: RiskView | null | undefined; title?: string; className?: string }) {
  if (!risk) return <div className={cn("cc-panel", className)}><header className="cc-head"><h2 className="cc-title">{title}</h2></header><DataNotice kind="empty">Keine Risikodaten (Strategie meldet kein RiskView).</DataNotice></div>;
  const r = risk;
  const budget = r.dayLossLimit && r.lossBudgetLeft != null ? Math.max(0, Math.min(1, r.lossBudgetLeft / r.dayLossLimit)) : null;
  return (
    <div className={cn("cc-panel", className)} data-testid="risk-card">
      <header className="cc-head"><h2 className="cc-title">{title}</h2><SourceTag source={r.source} className="ml-auto" /></header>
      <div className="px-3 py-2">
        {r.locked && <DataNotice kind="error" className="mb-1 px-0">Gesperrt: {r.locked}</DataNotice>}
        {budget != null && (
          <div className="mb-2">
            <div className="flex justify-between text-[11px]"><span className="text-[var(--cc-muted)]">Verbleibendes Verlustbudget</span><span className="cc-num text-[var(--fg)]">{fmtUsd(r.lossBudgetLeft)} von {fmtUsd(r.dayLossLimit)}</span></div>
            <div className="mt-1 h-[6px] rounded-[2px] bg-[var(--cc-surface-3)]"><div className="h-full rounded-[2px]" style={{ width: `${budget * 100}%`, background: budget < 0.3 ? "var(--cc-down)" : budget < 0.6 ? "var(--cc-warn)" : "var(--cc-up)" }} /></div>
          </div>
        )}
        <div className="grid grid-cols-1 gap-x-6 sm:grid-cols-2">
          <KV k="Realisiert" v={<PnlText value={r.realized} />} />
          <KV k="Unrealisiert" v={<PnlText value={r.unrealized} />} />
          <KV k="Tagesziel" v={fmtUsd(r.dayTarget)} />
          <KV k="Tagesverlustlimit" v={fmtUsd(r.dayLossLimit)} />
          <KV k="Risiko je Trade" v={fmtUsd(r.riskPerTrade)} />
          <KV k="Max. Kontrakte" v={fmtInt(r.maxQty)} />
          <KV k="Trades heute / verbleibend" v={`${fmtInt(r.tradesToday)} / ${fmtInt(r.tradesLeft)}`} />
          <KV k="London verbleibend" v={fmtInt(r.londonLeft)} />
          <KV k="Geplantes Risiko" v={fmtUsd(r.plannedRisk)} />
          <KV k="Risiko nach Fill" v={r.actualRiskAfterFill == null ? "– (kein Fill)" : fmtUsd(r.actualRiskAfterFill)} />
          <KV k="Stop" v={r.stopTicks == null ? "–" : fmtTicks(r.stopTicks).replace("+", "")} />
          <KV k="Cooldown bis" v={r.cooldownUntilUtc ? fmtTime(r.cooldownUntilUtc) : "–"} />
          <KV k="Nächster Einstieg erlaubt" v={r.nextAllowedUtc ? fmtTime(r.nextAllowedUtc) : "–"} />
        </div>
        {r.notes.length > 0 && (
          <ul className="mt-2 space-y-0.5 border-t border-[var(--cc-line)] pt-1.5 text-[11px] text-[var(--cc-muted)]">
            {r.notes.map((n, i) => <li key={i}>· {n}</li>)}
          </ul>
        )}
      </div>
    </div>
  );
}
