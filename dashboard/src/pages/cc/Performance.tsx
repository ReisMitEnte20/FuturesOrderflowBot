// Kommandozentrale – Performance-Vergleich (B/R0 vs. PULSE R5 Guard 125 vs. P1 Shadow).
// Kennzahlen werden clientseitig aus den Trades berechnet (src/lib/cc/metrics.ts). Jede Strategie behält ihre Quelle;
// unterschiedliche Stichproben/Quellen werden ausgewiesen. „Gleiche Tage“ beschränkt alle auf gemeinsam beobachtete Tage.
import { useMemo, useState } from "react";
import { AlertTriangle } from "lucide-react";
import { DayCalendar, EquityCompare, HourHeatmap, MetricsCompare, RDistChart, type PerfGroup } from "@/components/cc/perf";
import { DataNotice, Panel, RemoteState, StrategySwatch, useNow } from "@/components/cc/ui";
import { commonDays, computeMetrics, filterDays, periodBounds, PERIODS, tradingDayEt, type Period } from "@/lib/cc/metrics";
import { useCompare } from "@/lib/cc/store";
import { cn } from "@/lib/utils";

export default function Performance() {
  const cmp = useCompare();
  const now = useNow(5000);
  const [period, setPeriod] = useState<Period>("all");
  const [range, setRange] = useState<{ from?: string; to?: string }>({});
  const [same, setSame] = useState(false);
  const [hidden, setHidden] = useState<Set<string>>(new Set());
  const [focus, setFocus] = useState<string | null>(null);
  const today = tradingDayEt(now);

  const groups: PerfGroup[] = useMemo(() => {
    const src = cmp.data?.strategies ?? [];
    const b = periodBounds(period, today, range);
    let gs = src.map((s, index) => ({ ...s, index, days: s.days.filter((d) => (!b.from || d >= b.from) && (!b.to || d <= b.to)), trades: filterDays(s.trades, b) }));
    gs = gs.filter((g) => !hidden.has(g.id));
    if (same) {
      const common = commonDays(gs.map((g) => g.days));
      gs = gs.map((g) => ({ ...g, days: g.days.filter((d) => common.has(d)), trades: g.trades.filter((t) => common.has(t.day)) }));
    }
    return gs.map((g) => ({ ...g, metrics: computeMetrics(g.trades) }));
  }, [cmp.data, period, range, same, hidden, today]);

  const all = cmp.data?.strategies ?? [];
  const sources = new Set(groups.map((g) => g.source));
  const kinds = new Set(groups.map((g) => g.dataKind));
  const focusGroup = groups.find((g) => g.id === focus) ?? groups[0] ?? null;

  return (
    <div className="flex flex-col gap-2 p-2 md:p-3" data-testid="cc-performance">
      {/* Filterzeile */}
      <div className="cc-panel flex flex-wrap items-center gap-2 px-3 py-2">
        <div className="cc-seg" role="group" aria-label="Zeitraum">
          {PERIODS.map((p) => <button key={p.id} aria-pressed={period === p.id} onClick={() => setPeriod(p.id)}>{p.label}</button>)}
        </div>
        {period === "range" && (
          <span className="flex items-center gap-1 text-[11px] text-[var(--cc-muted)]">
            <input type="date" className="cc-btn !h-6 !px-1.5" value={range.from ?? ""} onChange={(e) => setRange((r) => ({ ...r, from: e.target.value || undefined }))} aria-label="von" />
            –
            <input type="date" className="cc-btn !h-6 !px-1.5" value={range.to ?? ""} onChange={(e) => setRange((r) => ({ ...r, to: e.target.value || undefined }))} aria-label="bis" />
          </span>
        )}
        <label className="flex cursor-pointer items-center gap-1.5 text-[12px] text-[var(--fg-dim)]" title="Nur Tage, an denen alle sichtbaren Strategien beobachtet wurden">
          <input type="checkbox" checked={same} onChange={(e) => setSame(e.target.checked)} /> gleiche Tage
        </label>
        <span className="mx-1 h-5 w-px bg-[var(--cc-line)]" />
        {all.map((s, i) => (
          <button key={s.id} className={cn("cc-btn !h-6", hidden.has(s.id) && "opacity-45")} onClick={() => setHidden((h) => { const n = new Set(h); if (n.has(s.id)) n.delete(s.id); else n.add(s.id); return n; })} aria-pressed={!hidden.has(s.id)} title="ein-/ausblenden">
            <StrategySwatch id={s.id} index={i} /> {s.name.split(" – ")[0]}
          </button>
        ))}
        <span className="ml-auto text-[10.5px] text-[var(--cc-muted)]">Handelstag heute: {today}</span>
      </div>

      <RemoteState error={cmp.error} okAt={cmp.okAt} errAt={cmp.errAt} now={now} what="Vergleichsdaten (/api/cc/compare)" missingHint="Ohne diesen Endpunkt gibt es keinen Strategievergleich – es werden keine Ersatzwerte berechnet." />
      {!cmp.data && !cmp.error && <DataNotice kind="empty">Lade Vergleichsdaten…</DataNotice>}

      {(sources.size > 1 || kinds.size > 1) && groups.length > 1 && (
        <div className="cc-panel flex items-start gap-2 border-[rgba(245,158,59,0.4)] px-3 py-2 text-[12px] text-[var(--cc-warn)]">
          <AlertTriangle className="mt-[2px] h-3.5 w-3.5 flex-shrink-0" />
          <span>Unterschiedliche Quellen ({[...sources].join(", ")}) und Datenarten ({[...kinds].join(", ")}): Die Kennzahlen stehen nebeneinander, sind aber nicht direkt vergleichbar und werden nie addiert. Stichproben siehe letzte Tabellenzeile.</span>
        </div>
      )}

      {groups.length > 0 && (
        <>
          <Panel title="Kennzahlen">
            <MetricsCompare groups={groups} />
          </Panel>
          <div className="grid grid-cols-1 gap-2 xl:grid-cols-2">
            <Panel title="Equity (kumuliertes Netto je Strategie)"><EquityCompare groups={groups} mode="equity" /></Panel>
            <Panel title="Drawdown je Strategie"><EquityCompare groups={groups} mode="drawdown" /></Panel>
          </div>
          <div className="grid grid-cols-1 gap-2 xl:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
            <Panel
              title="Tageskalender · Heatmap"
              actions={
                <div className="cc-seg">
                  {groups.map((g) => <button key={g.id} aria-pressed={focusGroup?.id === g.id} onClick={() => setFocus(g.id)}>{g.name.split(" – ")[0]}</button>)}
                </div>
              }
            >
              {focusGroup && (
                <div className="grid grid-cols-1 lg:grid-cols-2">
                  <DayCalendar group={focusGroup} />
                  <HourHeatmap trades={focusGroup.trades} />
                </div>
              )}
            </Panel>
            <Panel title="R-Verteilung (Klassen à 0,5 R)"><RDistChart groups={groups} /></Panel>
          </div>
        </>
      )}
    </div>
  );
}
