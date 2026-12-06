// Gespeicherte Strategiesuche (z. B. 448 Session-Tage an 231 Kalendertagen): Konfiguration × Session, Entwicklung vs. Schluss,
// Equity der gewählten Zelle, Robustheit. Nur gespeicherte Ergebnisse; Monte Carlo auf Knopfdruck aus den gespeicherten Trades.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { equitySeries, tradeFigures } from "@/lib/runView";
import { robustnessApi, type SearchCellView, type SearchRunView, type SearchTrade } from "@/lib/robustnessApi";
import { EquityPanel, HBars, HoldoutTimeline, KpiPanel, MonteCarloContent, OverviewGrid, RobustnessPanel, useMonteCarlo, type PeriodStyle, type RobustTab } from "./RunResults";

const DEV = "Entwicklung", FINAL = "Schluss";
const SESSIONS: { key: string; label: string }[] = [{ key: "London", label: "London" }, { key: "NewYork", label: "New York" }, { key: "Gesamt", label: "beide" }];
const PERIOD_STYLES: PeriodStyle[] = [{ key: DEV, label: "Entwicklung", color: "#22b8f0" }, { key: FINAL, label: "Schluss (zurückgehalten)", color: "#f0c35a" }];
const tone = (v: number | null | undefined) => (v == null ? "" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "");

export function SearchReportPage({ runId, onBack }: { runId: string; onBack: () => void }) {
  const [view, setView] = useState<SearchRunView | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [config, setConfig] = useState<string | null>(null);
  const [session, setSession] = useState("Gesamt");
  useEffect(() => {
    const ac = new AbortController();
    robustnessApi.searchRun(runId, ac.signal).then((v) => {
      setView(v);
      setConfig(v.summary.devBestConfig || v.cells[0]?.configId || null);
    }).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId]);
  const s = view?.summary;
  const slip = s?.slippageTicks ?? 1;
  const cell = (cfg: string, sess: string, period: string, sl = slip): { net: number; trades: number; pf: number | null } | null => {
    const xs = (view?.cells ?? []).filter((c) => c.configId === cfg && c.period === period && c.slippageTicks === sl && (sess === "Gesamt" || c.session === sess));
    if (!xs.length) return null;
    return { net: xs.reduce((a, c) => a + c.figures.net, 0), trades: xs.reduce((a, c) => a + c.figures.trades, 0), pf: xs.length === 1 ? xs[0].figures.profitFactor : null };
  };
  const configs = useMemo(() => {
    const m = new Map<string, SearchCellView>();
    for (const c of view?.cells ?? []) if (!m.has(c.configId)) m.set(c.configId, c);
    return [...m.values()];
  }, [view]);

  const [trades, setTrades] = useState<{ dev: SearchTrade[]; fin: SearchTrade[] } | null>(null);
  const [tErr, setTErr] = useState<string | null>(null);
  useEffect(() => {
    if (!config) return;
    const ac = new AbortController();
    setTrades(null); setTErr(null);
    Promise.all([DEV, FINAL].map((p) => robustnessApi.searchTrades(runId, config, session, p, slip, ac.signal)))
      .then(([dev, fin]) => setTrades({ dev, fin })).catch((e) => !ac.signal.aborted && setTErr(String(e?.message ?? e)));
    return () => ac.abort();
  }, [runId, config, session, slip]);
  const closed = useMemo(() => !trades ? [] : [
    ...trades.dev.map((t) => ({ t: Date.parse(t.exitUtc), net: t.net, period: DEV })),
    ...trades.fin.map((t) => ({ t: Date.parse(t.exitUtc), net: t.net, period: FINAL })),
  ], [trades]);
  const series = useMemo(() => equitySeries(closed), [closed]);
  const fig = useMemo(() => tradeFigures(closed), [closed]);
  const mc = useMonteCarlo(config ? { kind: "search", runId, config, session, period: DEV } : null);

  if (err) return <div className="space-y-2"><Back onBack={onBack} title="Strategiesuche" /><p className="text-[13px] text-[var(--red)]">{err}</p></div>;
  if (!view || !s) return <p className="text-[13px] text-[var(--fg-dim)]">Lade Strategiesuche …</p>;
  const cfgLabel = configs.find((c) => c.configId === config)?.label ?? config ?? "–";
  const sessLabel = SESSIONS.find((x) => x.key === session)?.label ?? session;
  const days = Object.values(s.daysPerSessionPeriod).reduce((a, b) => a + b, 0);
  const pr = (p: string) => (s.periods[p] ?? "").split(" – ");
  const devNet = cell(config ?? "", session, DEV), finNet = cell(config ?? "", session, FINAL);

  const tabs: RobustTab[] = [
    { key: "mc", status: mc.res ? "result" : "compute", content: <MonteCarloContent mc={mc} trades={trades?.dev.length ?? devNet?.trades ?? 0} scope="Nur Entwicklungszeitraum – Schluss nicht verwendet" refWhat="Entwicklung" /> },
    { key: "wf", status: "unavailable", reason: "Die Strategiesuche ist mit festem Split Entwicklung → Schluss gelaufen; rollierende Testfenster wurden für sie nicht gerechnet (Walk-forward gibt es im Projekt nur im Backtest-Bericht)." },
    { key: "holdout", status: "result", content: (
      <div className="space-y-3">
        {pr(DEV)[0] && pr(FINAL)[1] && <HoldoutTimeline from={Date.parse(pr(DEV)[0])} devTo={Date.parse(pr(DEV)[1])} holdFrom={Date.parse(pr(FINAL)[0])} holdTo={Date.parse(pr(FINAL)[1])}
          devLabel={`Entwicklung ${s.periods[DEV]}`} holdLabel={`Schluss ${s.periods[FINAL]} – erst nach Einfrieren gerechnet`} />}
        <HBars testid="holdout-bars" title={`${cfgLabel} · ${sessLabel}: Entwicklung vs. Schluss`} rows={[
          { label: "Entwicklung", value: devNet?.net ?? null, sub: devNet ? `${devNet.trades} Trades` : undefined, color: PERIOD_STYLES[0].color },
          { label: "Schluss (zurückgehalten)", value: finNet?.net ?? null, sub: finNet ? `${finNet.trades} Trades` : undefined, color: PERIOD_STYLES[1].color },
        ]} />
      </div>) },
    { key: "cost", status: "result", content: (
      <div className="grid gap-4 lg:grid-cols-2" data-testid="cost-view">
        {[DEV, FINAL].map((p) => {
          const slips = [...new Set(view.cells.map((c) => c.slippageTicks))].sort((a, b) => a - b);
          return <HBars key={p} testid={`cost-${p}`} title={`${p}: Netto bei höherer Slippage`} rows={slips.map((sl) => {
            const c = cell(config ?? "", session, p, sl);
            return { label: `${num(sl, 1)} Tick Slippage je Fill${sl === slip ? " (Basis)" : ""}`, value: c?.net ?? null, sub: c ? `${c.trades} Trades` : undefined };
          })} />;
        })}
      </div>) },
  ];

  return (
    <section className="space-y-3" data-testid="search-report" data-run={runId}>
      <Back onBack={onBack} title={<>Strategiesuche · {s.configs} Konfigurationen · {days} Session-Tage · {s.periods[DEV]?.split(" – ")[0]} – {s.periods[FINAL]?.split(" – ")[1]}</>} />
      <div className="flex flex-wrap gap-x-5 gap-y-1 text-[12px] text-[var(--fg)]">
        <span>1m-Kerzen (keine Tick-Reihenfolge)</span><span>Kosten {money(s.feePerSide)} je Seite · {num(slip, 1)} Tick Slippage</span>
        <span>Favorit: {s.favorite ?? "keiner"}</span>
      </div>
      <SearchTable configs={configs} cell={cell} config={config} session={session} onPick={(c, ss) => { setConfig(c); setSession(ss); }} />
      <div className="text-[14px] font-semibold text-[var(--fg)]" data-testid="search-selected">{cfgLabel} · {sessLabel}</div>
      {tErr && <p className="text-[13px] text-[var(--red)]">{tErr}</p>}
      <OverviewGrid chart={!trades && !tErr ? <div className="flex h-[380px] items-center justify-center text-[13px] text-[var(--fg-dim)]">Lade Trades …</div>
        : <EquityPanel series={series} periods={PERIOD_STYLES} />}
        kpis={<KpiPanel f={fig} netLabel="Netto nach Kosten (beide Zeiträume)" extra={[
          { label: "Netto Entwicklung", value: devNet ? money(devNet.net) : "–" }, { label: "Netto Schluss", value: finNet ? money(finNet.net) : "–" },
          { label: "Sharpe / Sortino / Calmar", value: "nicht berechnet", hint: "nur im Backtest-Bericht" },
        ]} />} />
      <RobustnessPanel tabs={tabs} initial="holdout" />
      <p className="text-[12px] text-[var(--fg-dim)]">Replay je Trade gibt es für die Strategiesuche nicht: ihre Trades stammen aus 1m-Kerzen der ATAS-Collections, nicht aus einem gespeicherten Lauf mit Kerzen- oder Tickspur.</p>
    </section>
  );
}

function Back({ onBack, title }: { onBack: () => void; title: React.ReactNode }) {
  return (
    <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="context-bar">
      <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]" data-testid="context-back">← Alle Ergebnisse</button>
      <span className="text-[14px] font-semibold text-[var(--fg)]" data-testid="context-title">{title}</span>
    </div>
  );
}

function SearchTable({ configs, cell, config, session, onPick }: {
  configs: SearchCellView[]; cell: (cfg: string, sess: string, period: string) => { net: number; trades: number; pf: number | null } | null;
  config: string | null; session: string; onPick: (config: string, session: string) => void;
}) {
  return (
    <div className="overflow-x-auto rounded-lg border border-[var(--line)] bg-[var(--panel)]">
      <table className="w-full text-[12px]" data-testid="search-table">
        <thead>
          <tr className="text-left text-[11px] text-[var(--fg-dim)]">
            <th className="px-3 py-2 font-normal">Konfiguration</th>
            {SESSIONS.map((ss) => <th key={ss.key} colSpan={2} className="border-l border-[var(--line)] px-3 py-2 text-center font-normal">{ss.label}</th>)}
          </tr>
          <tr className="text-left text-[11px] text-[var(--fg-dim)]">
            <th />
            {SESSIONS.map((ss) => [DEV, FINAL].map((p) => <th key={ss.key + p} className={cn("px-3 pb-1 text-right font-normal", p === DEV && "border-l border-[var(--line)]")}>{p === DEV ? "Entwicklung" : "Schluss"}</th>))}
          </tr>
        </thead>
        <tbody>
          {configs.map((c) => (
            <tr key={c.configId} className="border-t border-[var(--line)]">
              <td className="whitespace-nowrap px-3 py-1.5 text-[var(--fg)]">{c.label}</td>
              {SESSIONS.map((ss) => [DEV, FINAL].map((p) => {
                const v = cell(c.configId, ss.key, p);
                const on = config === c.configId && session === ss.key;
                return (
                  <td key={ss.key + p} className={cn("px-1 py-1 text-right", p === DEV && "border-l border-[var(--line)]")}>
                    <button onClick={() => onPick(c.configId, ss.key)} data-testid={`search-cell-${c.configId}-${ss.key}-${p}`}
                      className={cn("mono w-full rounded px-2 py-1 text-right hover:bg-[var(--bg-2)]", on && "bg-[var(--panel-3)] ring-1 ring-[var(--cyan)]", tone(v?.net))}>
                      {v ? money(v.net, 0) : "–"}<span className="ml-1 text-[10px] text-[var(--fg-dim)]">{v ? `${v.trades}` : ""}</span>
                    </button>
                  </td>
                );
              }))}
            </tr>
          ))}
        </tbody>
      </table>
      <div className="px-3 py-1.5 text-[11px] text-[var(--fg-dim)]">Netto nach Kosten (USD) · klein: Trades · Zelle anklicken für Kurve und Robustheit</div>
    </div>
  );
}
