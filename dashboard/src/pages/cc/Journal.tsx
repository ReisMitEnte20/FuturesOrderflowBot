// Kommandozentrale – Trade Journal: alle Strategien, Quelle je Zeile, Filter, Replay-Link je Trade.
// Quelle: /api/cc/compare (Historie) + heutige Trades aus /api/cc/strategies/{id}; Duplikate (gleiche id) einmal.
import { useMemo, useState } from "react";
import type { TradeRow } from "@/lib/ccApi";
import { TradeTable } from "@/components/cc/TradeTable";
import { DataNotice, Panel, PnlText, RemoteState, StrategySwatch, useNow } from "@/components/cc/ui";
import { filterDays, periodBounds, PERIODS, sessionGroup, sortTrades, tradeNet, tradingDayEt, type Period } from "@/lib/cc/metrics";
import { useCompare, useOverview, useStrategyDetails } from "@/lib/cc/store";
import { cn } from "@/lib/utils";

type Src = TradeRow["source"] | "alle";

export function JournalView({ compact }: { compact?: boolean }) {
  const cmp = useCompare();
  const ov = useOverview();
  const now = useNow(5000);
  const ids = (ov.data?.strategies ?? []).map((s) => s.id);
  const details = useStrategyDetails(ids);
  const [period, setPeriod] = useState<Period>("30d");
  const [src, setSrc] = useState<Src>("alle");
  const [side, setSide] = useState<"alle" | "Long" | "Short">("alle");
  const [sess, setSess] = useState<"alle" | "London" | "New York">("alle");
  const [res, setRes] = useState<"alle" | "win" | "loss">("alle");
  const [hidden, setHidden] = useState<Set<string>>(new Set());
  const [q, setQ] = useState("");
  const today = tradingDayEt(now);

  const names = useMemo(() => {
    const m: Record<string, string> = {};
    for (const s of ov.data?.strategies ?? []) m[s.id] = s.name;
    for (const s of cmp.data?.strategies ?? []) m[s.id] ??= s.name;
    return m;
  }, [ov.data, cmp.data]);

  const all = useMemo(() => {
    const map = new Map<string, TradeRow>();
    for (const s of cmp.data?.strategies ?? []) for (const t of s.trades) map.set(`${t.strategyId}:${t.id}`, t);
    for (const id of ids) for (const t of details[id]?.data?.trades ?? []) map.set(`${t.strategyId}:${t.id}`, t);
    return sortTrades([...map.values()]).reverse();
  }, [cmp.data, details, ids]);

  const rows = useMemo(() => {
    const ql = q.trim().toLowerCase();
    return filterDays(all, periodBounds(period, today)).filter((t) =>
      (src === "alle" || t.source === src) && (side === "alle" || t.side === side) && (sess === "alle" || sessionGroup(t.session) === sess) &&
      !hidden.has(t.strategyId) &&
      (res === "alle" || (res === "win" ? (tradeNet(t) ?? 0) > 0 : (tradeNet(t) ?? 0) < 0)) &&
      (!ql || `${t.setup ?? ""} ${t.exitReason ?? ""} ${t.id}`.toLowerCase().includes(ql)));
  }, [all, period, today, src, side, sess, res, hidden, q]);

  // Summen nur je Quelle (nie über Quellen hinweg)
  const bySource = useMemo(() => {
    const m = new Map<string, { n: number; net: number }>();
    for (const t of rows) { const c = m.get(t.source) ?? { n: 0, net: 0 }; c.n++; c.net += tradeNet(t) ?? 0; m.set(t.source, c); }
    return [...m.entries()];
  }, [rows]);
  const strategyIds = [...new Set([...ids, ...(cmp.data?.strategies ?? []).map((s) => s.id)])];

  return (
    <div className={cn("flex min-h-0 flex-col gap-2", compact ? "h-full p-2" : "p-2 md:p-3")} data-testid="cc-journal">
      <div className="cc-panel flex flex-wrap items-center gap-2 px-3 py-2">
        <div className="cc-seg">{PERIODS.filter((p) => p.id !== "range").map((p) => <button key={p.id} aria-pressed={period === p.id} onClick={() => setPeriod(p.id)}>{p.label}</button>)}</div>
        <div className="cc-seg">{(["alle", "atas-sim", "shadow", "backtest"] as Src[]).map((s) => <button key={s} aria-pressed={src === s} onClick={() => setSrc(s)}>{s === "alle" ? "Alle Quellen" : s === "atas-sim" ? "Sim-Fills" : s === "shadow" ? "Shadow" : "Backtest"}</button>)}</div>
        <div className="cc-seg">{(["alle", "Long", "Short"] as const).map((s) => <button key={s} aria-pressed={side === s} onClick={() => setSide(s)}>{s === "alle" ? "L+S" : s}</button>)}</div>
        <div className="cc-seg">{(["alle", "London", "New York"] as const).map((s) => <button key={s} aria-pressed={sess === s} onClick={() => setSess(s)}>{s === "alle" ? "Sessions" : s}</button>)}</div>
        <div className="cc-seg">{(["alle", "win", "loss"] as const).map((s) => <button key={s} aria-pressed={res === s} onClick={() => setRes(s)}>{s === "alle" ? "Ergebnis" : s === "win" ? "Gewinner" : "Verlierer"}</button>)}</div>
        <input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Setup / Grund suchen" className="cc-btn !h-6 w-[170px] !px-2 text-[12px] placeholder:text-[var(--cc-muted)]" />
        <div className="flex flex-wrap gap-1">
          {strategyIds.map((id, i) => (
            <button key={id} className={cn("cc-btn !h-6", hidden.has(id) && "opacity-45")} aria-pressed={!hidden.has(id)} onClick={() => setHidden((h) => { const n = new Set(h); if (n.has(id)) n.delete(id); else n.add(id); return n; })}>
              <StrategySwatch id={id} index={i} />{(names[id] ?? id).split(" – ")[0]}
            </button>
          ))}
        </div>
      </div>
      <RemoteState error={cmp.error} okAt={cmp.okAt} errAt={cmp.errAt} now={now} what="Journal-Historie (/api/cc/compare)" missingHint="Angezeigt werden nur die Trades, die die Strategie-Details heute melden." />
      <Panel
        className="min-h-0 flex-1"
        title={`Trades (${rows.length})`}
        actions={<div className="flex flex-wrap items-center gap-3 text-[11px] text-[var(--cc-muted)]">{bySource.map(([s, v]) => <span key={s}>{s}: {v.n} · <PnlText value={Math.round(v.net * 100) / 100} /></span>)}</div>}
        bodyClassName="flex flex-col"
      >
        {rows.length === 0 ? <DataNotice kind="empty">{cmp.data || cmp.error ? "Keine Trades für diese Filter." : "Lade Trades…"}</DataNotice> : <TradeTable trades={rows} names={names} className="min-h-0 flex-1" />}
      </Panel>
    </div>
  );
}

export default function Journal() {
  return <JournalView />;
}
