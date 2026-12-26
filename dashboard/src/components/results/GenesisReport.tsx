// Ergebnisse → GENESIS-Forschungsvariante als vollständiger Bericht: Equity mit Drawdown, Kernzahlen, Robustheit (Monte Carlo auf
// den Ledger-Trades, Kostenstress S1/S2, unabhängiger Block), Gate-Prüfung, Jahre/Seiten, Tage, Trade-Journal mit Replay-Sprung,
// Vergleich mit einer zweiten Variante. Nur lesen: Quelle sind die aus den Studien exportierten Ledger-Dateien (export_ledger.py).
// Forschung, kein Live-/Paper-Ergebnis – das steht sichtbar im Kopf.
import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import * as echarts from "echarts";
import { cn } from "@/lib/utils";
import { money, num, pct } from "@/lib/backtestingApi";
import { equitySeries, tradeFigures } from "@/lib/runView";
import {
  VERDICT_LABEL, candidateTone, gateRows, ledgerApi, monthYear, onMnqChart, replayHref, sortItems, sourceTag, toClosed, unitNote,
  type LedgerDetail, type LedgerIndex, type LedgerItem, type LedgerMetrics, type LedgerTrade,
} from "@/lib/genesisLedger";
import { EquityPanel, HBars, KpiPanel, MonteCarloContent, OverviewGrid, RobustnessPanel, useMonteCarlo, type RobustTab } from "./RunResults";

const C = { key: "#3cf0a0", red: "#f0566a", cyan: "#22b8f0", gold: "#f0c35a", grid: "#14273f", axis: "#6b8399", fg: "#eefcf6", dim: "#a9c3cf", panel: "#0a1a30" };
const tone = (v: number | null | undefined) => (v == null ? "text-[var(--fg)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg)]");
const VERDICT_CLS: Record<LedgerItem["verdict"], string> = {
  passed: "border-[var(--key)] text-[var(--key)]", failed: "border-[var(--red)] text-[var(--red)]",
  diagnostic: "border-[var(--gold)] text-[var(--gold)]", unknown: "border-[var(--line-2)] text-[var(--fg-dim)]",
};
const CONTROL_LABEL: Record<string, string> = {
  pDir: "Zufallsrichtung p", pTime: "Zeit-Placebo p", pBoot: "Block-Bootstrap p", pHolm: "Holm-korrigiert p", pMech: "Mechanismus p",
  betaExcess: "Beta-Überschuss (USD)", betaP: "Beta p", pShortNegative: "Short signifikant negativ p", negYears: "Negative Jahre",
  dirMeanNet: "Ø Netto Zufallsrichtung (USD)", timeMeanNet: "Ø Netto Zeit-Placebo (USD)", pBootTick: "Bootstrap tickgenau p",
};

export interface Loaded { detail: LedgerDetail; trades: LedgerTrade[] }
export function useVariant(slug: string | null) {
  const [s, setS] = useState<{ data: Loaded | null; err: string | null; loading: boolean }>({ data: null, err: null, loading: !!slug });
  useEffect(() => {
    if (!slug) { setS({ data: null, err: null, loading: false }); return; }
    const ac = new AbortController();
    setS({ data: null, err: null, loading: true });
    Promise.all([ledgerApi.variant(slug, ac.signal), ledgerApi.trades(slug, { take: 5000 }, ac.signal)])
      .then(([detail, page]) => setS({ data: { detail, trades: page.items }, err: null, loading: false }))
      .catch((e) => !ac.signal.aborted && setS({ data: null, err: String(e?.message ?? e), loading: false }));
    return () => ac.abort();
  }, [slug]);
  return s;
}
export function useLedgerIndex() {
  const [s, setS] = useState<{ idx: LedgerIndex | null; err: string | null }>({ idx: null, err: null });
  useEffect(() => {
    const ac = new AbortController();
    ledgerApi.index(ac.signal).then((idx) => setS({ idx, err: null })).catch((e) => !ac.signal.aborted && setS({ idx: null, err: String(e?.message ?? e) }));
    return () => ac.abort();
  }, []);
  return s;
}

export function VariantSelect({ items, value, onChange, testid, allowNone }: { items: LedgerItem[]; value: string | null; onChange: (v: string | null) => void; testid: string; allowNone?: string }) {
  const groups = useMemo(() => {
    const m = new Map<string, LedgerItem[]>();
    for (const it of sortItems(items)) { const g = it.priority != null ? "Kandidaten (Priorität)" : it.study; m.set(g, [...(m.get(g) ?? []), it]); }
    return [...m.entries()];
  }, [items]);
  return (
    <select value={value ?? ""} onChange={(e) => onChange(e.target.value || null)} data-testid={testid}
      className="h-8 max-w-[420px] rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]">
      {allowNone && <option value="">{allowNone}</option>}
      {groups.map(([g, xs]) => (
        <optgroup key={g} label={g}>
          {xs.map((x) => <option key={g + x.slug} value={x.slug}>{x.study} · {x.variant} – {money(x.net, 0)} · {x.trades} Trades · {VERDICT_LABEL[x.verdict]}</option>)}
        </optgroup>
      ))}
    </select>
  );
}

export function GenesisReport({ slug, cmp, onBack, onSlug, onCmp, onReplay }: {
  slug: string; cmp: string | null; onBack?: () => void; onSlug: (s: string) => void; onCmp: (s: string | null) => void; onReplay: (day: string, n: number) => void;
}) {
  const { idx, err: idxErr } = useLedgerIndex();
  const main = useVariant(slug);
  const other = useVariant(cmp && cmp !== slug ? cmp : null);
  const closed = useMemo(() => toClosed(main.data?.trades ?? []), [main.data]);
  const series = useMemo(() => equitySeries(closed), [closed]);
  const fig = useMemo(() => tradeFigures(closed), [closed]);
  const mc = useMonteCarlo(main.data ? { kind: "genesis", runId: slug } : null);

  const head = (
    <div className="flex flex-wrap items-center gap-2" data-testid="gen-head">
      {onBack && <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]">← Liste</button>}
      {idx?.items?.length ? <VariantSelect items={idx.items} value={slug} onChange={(v) => v && onSlug(v)} testid="gen-variant" /> : null}
      {idx?.items?.length ? <>
        <span className="text-[12px] text-[var(--fg-dim)]">vergleichen mit</span>
        <VariantSelect items={idx.items.filter((x) => x.slug !== slug)} value={cmp} onChange={onCmp} testid="gen-compare" allowNone="– kein Vergleich –" />
      </> : null}
    </div>
  );
  if (main.loading) return <section className="space-y-3">{head}<p className="text-[13px] text-[var(--fg-dim)]">Lade Forschungsvariante …</p></section>;
  if (main.err || !main.data) return (
    <section className="space-y-3">{head}
      <div className="rounded-lg border border-[var(--gold)] bg-[var(--panel)] p-3 text-[13px] text-[var(--fg)]" data-testid="gen-error">
        Forschungsvariante nicht verfügbar: {main.err ?? "keine Daten"}. {idxErr ? `(${idxErr})` : ""}
        <div className="mt-1 text-[12px] text-[var(--fg-dim)]">Die Ledger-Dateien entstehen lokal mit <span className="mono">research/genesis-engine/export_ledger.py all</span> und liegen außerhalb des Repos.</div>
      </div>
    </section>
  );
  const { detail, trades } = main.data;
  const m = detail.meta, sum = detail.summary;
  const cand = idx?.candidate ?? null;
  const c02Family = !!cand && [cand.slug, cand.oos?.slug, "STUDY11__C02"].includes(slug);
  const isNext = !!cand?.next && cand.next.slug === slug;

  // grossUsd ist nach Slippage (Füllpreise); vor Slippage = grossUsd + slippageUsd.
  const grossBefore = trades.reduce((a, t) => a + t.grossUsd + t.slippageUsd, 0);
  const robust: RobustTab[] = [
    { key: "mc", status: mc.res ? "result" : "compute",
      content: <MonteCarloContent mc={mc} trades={trades.length} scope={`Forschung ${m.study} · ${m.variant} · ${m.block}`} refWhat="Forschungsergebnis" /> },
    { key: "cost", status: "result", content: (
      <div className="space-y-2">
        <HBars testid="gen-cost" rows={[
          { label: "Brutto (ohne Gebühren und Slippage)", value: round2(grossBefore) },
          { label: "S1 · Gebühren + 1 Tick Slippage je Seite", value: sum.net, sub: "Grundannahme" },
          { label: "S2 · Gebühren + 2 Ticks Slippage je Seite", value: sum.netS2, missing: "nicht in allen Trades gespeichert" },
        ]} />
        <p className="text-[12px] text-[var(--fg-dim)]">Gebühren {money(sum.fees)} gesamt ({money(m.feePerSide ?? null)} je Seite aus config/fees). Slippage-Annahme S1: {m.costs.S1}.</p>
      </div>) },
    { key: "wf", status: "unavailable",
      reason: "Im Studienprotokoll nicht vorgesehen – die Studie wertet ein festes Entwicklungsfenster aus. Die Aufteilung nach Jahren steht unten; ein unabhängiger Zeitraum unter „Holdout“." },
    holdoutTab(detail, slug, cand),
  ];

  return (
    <section className="space-y-3" data-testid="genesis-report">
      {head}
      <div className="rounded-lg border border-[var(--line-2)] bg-[var(--panel)] p-3">
        <div className="flex flex-wrap items-center gap-2">
          <span className="rounded border border-[var(--cyan)] px-1.5 py-0.5 text-[11px] font-semibold text-[var(--cyan)]" data-testid="gen-source">{sourceTag(m)}</span>
          <span className={cn("rounded border px-1.5 py-0.5 text-[11px] font-semibold", VERDICT_CLS[m.verdict])} data-testid="gen-verdict">Gate: {VERDICT_LABEL[m.verdict]}</span>
          {!m.inRegister && <span className="rounded border border-[var(--gold)] px-1.5 py-0.5 text-[11px] text-[var(--gold)]">nicht im Register</span>}
        </div>
        <h2 className="mt-1.5 text-[16px] font-semibold text-[var(--fg)]" data-testid="gen-title">{m.study} · {m.variant} — {m.title}</h2>
        <p className="mt-0.5 text-[12px] text-[var(--fg)]" data-testid="gen-unit">{unitNote(m)}.</p>
        <p className="text-[11px] text-[var(--fg-dim)]">Ausführung: {m.execution} · erster Trade {m.tradedFrom ?? "–"} · {num(detail.curve.tradeDays, 0)} Handelstage mit Trade · Protokoll <span className="mono">{m.protocol}</span> · Ergebnis <span className="mono">{m.result}</span></p>
        {m.note && <p className="mt-1 text-[12px] text-[var(--gold)]">{m.note}</p>}
        {c02Family && cand && (
          <p className={cn("mt-1.5 rounded border px-2 py-1 text-[12px] font-semibold", candidateTone(cand) === "bad" ? "border-[var(--red)] text-[var(--red)]" : "border-[var(--gold)] text-[var(--gold)]")} data-testid="gen-candidate-status">
            {cand.statusText}{cand.oos ? ` · unabhängiger Test ${cand.oos.block}: ${cand.oos.trades} Trades, ${money(cand.oos.net)}, PF ${num(cand.oos.pf, 2)}` : ""}
          </p>
        )}
        {isNext && cand?.next && <p className="mt-1.5 rounded border border-[var(--gold)] px-2 py-1 text-[12px] font-semibold text-[var(--gold)]">{cand.next.label}: DEV-Gate {VERDICT_LABEL[cand.next.verdict]}, kein unabhängiger Test gelaufen.</p>}
      </div>

      <OverviewGrid
        chart={<EquityPanel series={series} />}
        kpis={<KpiPanel f={fig} netLabel="Netto nach Kosten (S1)" extra={[
          { label: "Netto S2 (2 Ticks je Seite)", value: sum.netS2 == null ? "–" : money(sum.netS2) },
          { label: "Max. Drawdown auf Tagesbasis", value: money(-detail.curve.maxDrawdown), hint: "Rückgang der Tagesschluss-Equity; die große Zahl oben zählt jeden einzelnen Trade" },
          { label: "Ø Ticks je Trade (nach Slippage)", value: num(sum.avgTicks, 1) },
          { label: "Ø Haltedauer", value: sum.avgHoldMin == null ? "–" : `${num(sum.avgHoldMin, 0)} Min.` },
          { label: "Anteil der 10 besten Tage am Netto", value: detail.curve.top10Share == null ? "–" : pct(detail.curve.top10Share), hint: "Wie stark hängt das Ergebnis an wenigen Tagen?" },
          { label: "Netto ohne die 10 besten Tage", value: money(detail.curve.netWithoutTop10) },
        ]} />} />

      {cmp && cmp !== slug && <CompareBlock a={main.data} b={other.data} bErr={other.err} bLoading={other.loading} />}

      <RobustnessPanel tabs={robust} initial="mc" />

      <div className="grid gap-3 xl:grid-cols-2">
        <Panel title="Gate-Prüfung laut Studienbericht" testid="gen-gate">
          {gateRows(detail.gate).length === 0 ? <p className="text-[12px] text-[var(--fg-dim)]">Für diese Variante ist im Bericht kein Gate hinterlegt{m.inRegister ? "" : " (Diagnose außerhalb des Registers)"}.</p> : (
            <table className="w-full text-[12px]"><tbody>
              {gateRows(detail.gate).map((g) => (
                <tr key={g.key} className="border-t border-[var(--line)]">
                  <td className={cn("w-8 py-1 text-center text-[14px] font-bold", g.ok ? "text-[var(--key)]" : "text-[var(--red)]")} aria-label={g.ok ? "erfüllt" : "nicht erfüllt"}>{g.ok ? "✓" : "✗"}</td>
                  <td className="py-1 text-[var(--fg)]" title={g.key}>{g.label}</td>
                </tr>
              ))}
            </tbody></table>
          )}
          <Controls c={detail.controls} />
        </Panel>
        <Panel title="Nach Jahr" testid="gen-years">
          <MetricsTable rows={Object.entries(detail.byYear)} first="Jahr" />
          <div className="mt-2"><HBars rows={Object.entries(detail.byYear).map(([y, x]) => ({ label: y, value: x.net, sub: `${x.trades} Trades` }))} /></div>
        </Panel>
        <Panel title="Long / Short" testid="gen-sides">
          <MetricsTable rows={Object.entries(detail.bySide)} first="Seite" />
          <div className="mt-2 text-[12px] text-[var(--fg-dim)]">Ausstiegsgründe: {Object.entries(detail.exitReasons).map(([k, v]) => `${k} ${v}`).join(" · ") || "–"}</div>
        </Panel>
        <Panel title="Beste und schlechteste Tage" testid="gen-days">
          <div className="grid grid-cols-2 gap-3 text-[12px]">
            {([["Beste", detail.curve.bestDays], ["Schlechteste", detail.curve.worstDays]] as const).map(([h, xs]) => (
              <div key={h}><div className="mb-1 text-[var(--fg-dim)]">{h}</div>
                {xs.map((d) => (
                  <a key={d.day} href={replayHref(slug, d.day)} onClick={(e) => { e.preventDefault(); onReplay(d.day, trades.find((t) => t.day === d.day)?.n ?? 1); }}
                    className="flex justify-between border-t border-[var(--line)] py-0.5 hover:bg-[var(--bg-2)]">
                    <span className="mono text-[var(--cyan)]">{d.day}</span><span className={cn("mono", tone(d.net))}>{money(d.net)}</span>
                  </a>
                ))}
              </div>
            ))}
          </div>
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Tag anklicken → Replay mit den Trades dieses Tages.</p>
        </Panel>
      </div>

      <Journal trades={trades} onReplay={onReplay} />
    </section>
  );
}

function holdoutTab(d: LedgerDetail, slug: string, cand: LedgerIndex["candidate"]): RobustTab {
  const br = d.meta.blockResults;
  if (br && Object.keys(br).length) return {
    key: "holdout", status: "result", content: (
      <div className="space-y-2">
        <p className="text-[12px] text-[var(--fg)]">Dieser Lauf <b>ist</b> der unabhängige Test ({d.meta.block}, {monthYear(d.meta.from)}–{monthYear(d.meta.to)}): einmalig, Regeln unverändert. Urteil: <b>{VERDICT_LABEL[d.meta.verdict]}</b>.</p>
        <HBars testid="gen-blocks" rows={Object.entries(br).map(([k, v]) => ({ label: k, value: v.net, sub: `${v.trades ?? "–"} Trades · PF ${num(v.pf, 2)}` }))} />
      </div>) };
  if (cand?.oos && (slug === cand.slug || slug === "STUDY11__C02")) return {
    key: "holdout", status: "result", content: (
      <div className="space-y-1 text-[12px] text-[var(--fg)]">
        <p><b>{cand.statusText}.</b> Unabhängiger Test {cand.oos.block} ({monthYear(cand.oos.from)}–{monthYear(cand.oos.to)}): {cand.oos.trades} Trades, netto {money(cand.oos.net)}, S2 {money(cand.oos.netS2)}, PF {num(cand.oos.pf, 2)}, max. DD {money(-cand.oos.maxDrawdown)}.</p>
        <p className="text-[var(--fg-dim)]">Vollständiger Bericht: Variante „{cand.oos.study} · {cand.oos.variant}“ oben auswählen.</p>
      </div>) };
  return { key: "holdout", status: "unavailable", reason: "Für diese Variante gibt es keinen unabhängigen Test (2019/2020 oder Holdout) – nur das Entwicklungsfenster." };
}

function Panel({ title, testid, children }: { title: string; testid?: string; children: ReactNode }) {
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid={testid}>
      <h3 className="mb-2 text-[14px] font-semibold text-[var(--fg)]">{title}</h3>{children}
    </section>
  );
}

function Controls({ c }: { c: Record<string, unknown> | null }) {
  if (!c) return null;
  const rows = Object.entries(c).filter(([, v]) => typeof v === "number" || typeof v === "boolean");
  if (!rows.length) return null;
  return (
    <dl className="mt-2 grid grid-cols-1 gap-x-4 gap-y-0.5 text-[12px] sm:grid-cols-2" data-testid="gen-controls">
      {rows.map(([k, v]) => (
        <div key={k} className="flex justify-between gap-2 border-t border-[var(--line)] pt-0.5">
          <dt className="text-[var(--fg-dim)]" title={k}>{CONTROL_LABEL[k] ?? k}</dt>
          <dd className="mono text-[var(--fg)]">{typeof v === "number" ? num(v, Math.abs(v) < 10 ? 3 : 0) : v ? "ja" : "nein"}</dd>
        </div>
      ))}
    </dl>
  );
}

function MetricsTable({ rows, first }: { rows: [string, LedgerMetrics][]; first: string }) {
  return (
    <div className="overflow-x-auto"><table className="w-full text-[12px]">
      <thead><tr className="text-left text-[11px] text-[var(--fg-faint)]">
        {[first, "Trades", "Netto S1", "Netto S2", "PF", "Treffer", "Ø Trade"].map((h, i) => <th key={h} className={cn("px-2 py-1 font-normal", i > 0 && "text-right")}>{h}</th>)}
      </tr></thead>
      <tbody>{rows.map(([k, x]) => (
        <tr key={k} className="border-t border-[var(--line)]">
          <td className="px-2 py-1 text-[var(--fg)]">{k}</td>
          <td className="mono px-2 text-right text-[var(--fg)]">{x.trades}</td>
          <td className={cn("mono px-2 text-right", tone(x.net))}>{money(x.net)}</td>
          <td className={cn("mono px-2 text-right", tone(x.netS2))}>{x.netS2 == null ? "–" : money(x.netS2)}</td>
          <td className={cn("mono px-2 text-right", x.pf == null ? "" : x.pf >= 1 ? "text-[var(--key)]" : "text-[var(--red)]")}>{num(x.pf, 2)}</td>
          <td className="mono px-2 text-right text-[var(--fg)]">{pct(x.winRate)}</td>
          <td className={cn("mono px-2 text-right", tone(x.expectancy))}>{money(x.expectancy)}</td>
        </tr>
      ))}</tbody>
    </table></div>
  );
}

function CompareBlock({ a, b, bErr, bLoading }: { a: Loaded; b: Loaded | null; bErr: string | null; bLoading: boolean }) {
  const ref = useRef<HTMLDivElement | null>(null);
  const sa = useMemo(() => equitySeries(toClosed(a.trades)), [a]);
  const sb = useMemo(() => (b ? equitySeries(toClosed(b.trades)) : null), [b]);
  useEffect(() => {
    if (!ref.current || !sb) return;
    const chart = echarts.init(ref.current);
    const name = (d: LedgerDetail) => `${d.meta.study} · ${d.meta.variant}`;
    chart.setOption({
      backgroundColor: "transparent", animation: false,
      legend: { top: 0, textStyle: { color: C.fg, fontSize: 12 } },
      tooltip: { trigger: "axis", backgroundColor: C.panel, borderColor: C.grid, textStyle: { color: C.fg, fontSize: 12 },
        valueFormatter: (v: unknown) => (typeof v === "number" ? money(v) : String(v)) },
      grid: { left: 64, right: 16, top: 28, bottom: 28 },
      xAxis: { type: "time", axisLine: { lineStyle: { color: C.axis } }, axisLabel: { color: C.dim, fontSize: 11 } },
      yAxis: { type: "value", name: "kumuliertes Netto (USD)", nameTextStyle: { color: C.dim, fontSize: 11 }, axisLabel: { color: C.dim, fontSize: 11 }, splitLine: { lineStyle: { color: C.grid } } },
      series: [
        { name: name(a.detail), type: "line", showSymbol: false, lineStyle: { width: 2, color: C.key }, itemStyle: { color: C.key }, data: sa.t.map((t, i) => [t, sa.equity[i]]) },
        { name: name(b!.detail), type: "line", showSymbol: false, lineStyle: { width: 2, color: C.cyan }, itemStyle: { color: C.cyan }, data: sb.t.map((t, i) => [t, sb.equity[i]]) },
      ],
    });
    const ro = new ResizeObserver(() => chart.resize()); ro.observe(ref.current);
    return () => { ro.disconnect(); chart.dispose(); };
  }, [a, b, sa, sb]);
  if (bLoading) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Vergleichsvariante …</p>;
  if (bErr || !b) return <p className="text-[12px] text-[var(--gold)]">Vergleich nicht möglich: {bErr ?? "keine Daten"}</p>;
  const row = (label: string, f: (d: LedgerDetail) => ReactNode) => (
    <tr key={label} className="border-t border-[var(--line)]"><td className="px-2 py-1 text-[var(--fg-dim)]">{label}</td>
      <td className="mono px-2 text-right text-[var(--fg)]">{f(a.detail)}</td><td className="mono px-2 text-right text-[var(--fg)]">{f(b.detail)}</td></tr>
  );
  return (
    <section className="grid gap-3 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] p-3 xl:grid-cols-[minmax(0,1fr)_380px]" data-testid="gen-compare-block">
      <div>
        <h3 className="text-[14px] font-semibold text-[var(--fg)]">Vergleich – kumuliertes Netto nach Kosten (S1)</h3>
        <p className="text-[11px] text-[var(--fg-dim)]">Gleiche Einheit (USD, 1 MNQ). Achtung: Zeiträume können sich unterscheiden – siehe Tabelle.</p>
        <div ref={ref} style={{ height: 300 }} role="img" aria-label="Kumuliertes Netto beider Varianten" />
      </div>
      <table className="w-full self-start text-[12px]">
        <thead><tr className="text-[11px] text-[var(--fg-faint)]"><th /><th className="px-2 text-right font-normal">{a.detail.meta.variant}</th><th className="px-2 text-right font-normal">{b.detail.meta.variant}</th></tr></thead>
        <tbody>
          {row("Zeitraum", (d) => `${monthYear(d.meta.from)}–${monthYear(d.meta.to)}`)}
          {row("Trades", (d) => d.summary.trades)}
          {row("Netto S1", (d) => money(d.summary.net))}
          {row("Netto S2", (d) => (d.summary.netS2 == null ? "–" : money(d.summary.netS2)))}
          {row("Profit Factor", (d) => num(d.summary.pf, 2))}
          {row("Max. Drawdown", (d) => money(-d.curve.maxDrawdown))}
          {row("Trefferquote", (d) => pct(d.summary.winRate))}
          {row("Gate", (d) => VERDICT_LABEL[d.meta.verdict])}
        </tbody>
      </table>
    </section>
  );
}

const PAGE = 50;
function Journal({ trades, onReplay }: { trades: LedgerTrade[]; onReplay: (day: string, n: number) => void }) {
  const [side, setSide] = useState<"" | "Long" | "Short">("");
  const [res, setRes] = useState<"" | "win" | "loss">("");
  const [year, setYear] = useState("");
  const [page, setPage] = useState(0);
  const years = useMemo(() => [...new Set(trades.map((t) => t.day.slice(0, 4)))].sort(), [trades]);
  const rows = useMemo(() => trades.filter((t) => (!side || t.side === side) && (!res || (res === "win" ? t.netUsd > 0 : t.netUsd <= 0)) && (!year || t.day.startsWith(year))), [trades, side, res, year]);
  useEffect(() => setPage(0), [side, res, year]);
  const pages = Math.max(1, Math.ceil(rows.length / PAGE));
  const view = rows.slice(page * PAGE, page * PAGE + PAGE);
  const sel = "h-8 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]";
  const multi = useMemo(() => trades.some((t) => !onMnqChart(t)), [trades]);
  const heads = ["#", "Tag", "Seite", ...(multi ? ["Instrument"] : []), "Einstieg (ET)", "Ausstieg (ET)", "Einstieg", "Ausstieg", "Ticks", "Netto S1", "Grund", "Halten", ""];
  const right = new Set(["Einstieg", "Ausstieg", "Ticks", "Netto S1"]);
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="gen-journal">
      <div className="mb-2 flex flex-wrap items-center gap-2">
        <h3 className="text-[14px] font-semibold text-[var(--fg)]">Trade-Journal · {num(rows.length, 0)} von {num(trades.length, 0)}</h3>
        <select className={sel} value={side} onChange={(e) => setSide(e.target.value as typeof side)} aria-label="Seite"><option value="">Long + Short</option><option>Long</option><option>Short</option></select>
        <select className={sel} value={res} onChange={(e) => setRes(e.target.value as typeof res)} aria-label="Ergebnis"><option value="">Gewinner + Verlierer</option><option value="win">nur Gewinner</option><option value="loss">nur Verlierer</option></select>
        <select className={sel} value={year} onChange={(e) => setYear(e.target.value)} aria-label="Jahr"><option value="">alle Jahre</option>{years.map((y) => <option key={y}>{y}</option>)}</select>
        <span className="ml-auto flex items-center gap-1 text-[12px] text-[var(--fg-dim)]">
          <button className={sel} disabled={page === 0} onClick={() => setPage((p) => p - 1)}>‹</button>
          Seite {page + 1}/{pages}
          <button className={sel} disabled={page >= pages - 1} onClick={() => setPage((p) => p + 1)}>›</button>
        </span>
      </div>
      <div className="overflow-x-auto"><table className="w-full text-[12px]">
        <thead><tr className="text-left text-[11px] text-[var(--fg-faint)]">
          {heads.map((h, i) => <th key={i} className={cn("px-2 py-1 font-normal", right.has(h) && "text-right")}>{h}</th>)}
        </tr></thead>
        <tbody>{view.map((t) => (
          <tr key={t.n} className="border-t border-[var(--line)] hover:bg-[var(--bg-2)]" data-testid="gen-trade-row">
            <td className="mono px-2 py-1 text-[var(--fg-dim)]">{t.n}</td>
            <td className="mono px-2 text-[var(--fg)]">{t.day}</td>
            <td className={cn("px-2", t.side === "Long" ? "text-[var(--key)]" : "text-[var(--red)]")}>{t.side}</td>
            {multi && <td className="mono px-2 text-[var(--fg-dim)]" title={t.segment ?? undefined}>{t.instrument ?? "MNQ"}</td>}
            <td className="mono px-2 text-[var(--fg)]">{t.entryEt?.slice(11, 16) ?? "–"}</td>
            <td className="mono px-2 text-[var(--fg)]">{t.exitEt?.slice(11, 16) ?? "–"}</td>
            <td className="mono px-2 text-right text-[var(--fg)]">{t.entry == null ? "–" : num(t.entry, 2)}</td>
            <td className="mono px-2 text-right text-[var(--fg)]">{t.exit == null ? "–" : num(t.exit, 2)}</td>
            <td className={cn("mono px-2 text-right", tone(t.grossTicks))}>{t.grossTicks}</td>
            <td className={cn("mono px-2 text-right", tone(t.netUsd))}>{money(t.netUsd)}</td>
            <td className="px-2 text-[var(--fg-dim)]">{t.exitReason}</td>
            <td className="mono px-2 text-[var(--fg-dim)]">{num(t.holdMin, 0)}′</td>
            <td className="px-2">{onMnqChart(t)
              ? <button onClick={() => onReplay(t.day, t.n)} className="rounded border border-[var(--cyan)] px-2 py-0.5 text-[11px] text-[var(--cyan)]" data-testid="gen-trade-replay">Replay</button>
              : <span className="text-[11px] text-[var(--fg-faint)]" title="Replay zeigt MNQ-Balken – für MES-/Spread-Trades gibt es keinen passenden Chart">kein Chart</span>}</td>
          </tr>
        ))}</tbody>
      </table></div>
      <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Einstieg/Ausstieg = Füllpreise der Studie inklusive 1 Tick Slippage je Seite; Ticks = Differenz dieser Füllpreise; Netto S1 zusätzlich nach Gebühren.{multi && " Spread-Trades (Studie 41): Ticks = NQ-Bein je Kontrakt, Netto = beide Beine; Details im Tooltip der Instrument-Spalte."}</p>
    </section>
  );
}

function round2(v: number) { return Math.round(v * 100) / 100; }
