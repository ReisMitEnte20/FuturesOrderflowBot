// Forschung (GENESIS): Wo stehen wir auf dem Weg zu einer geeigneten Strategie? Eine Seite, alles beieinander:
// Urteil + Kennzahlen → Phasen (DEV → VAL → FINAL → Forward) → Studien mit jeder Variante → Kostenhülle → Datenbasis.
// Nur lesen. Alle Zahlen stammen aus dem Experiment-Register und den Berichten – nichts wird hier hochgerechnet.
import { useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";
import type * as echarts from "echarts";
import { CheckCircle2, ChevronDown, ChevronRight, CircleDashed, FileText, Lock, XCircle } from "lucide-react";
import { EChart } from "@/components/cc/perf";
import { DataNotice, Panel, Pill, PnlText } from "@/components/cc/ui";
import { cn } from "@/lib/utils";
import { fmtBytes, fmtInt } from "@/lib/dataCenterApi";
import {
  blockLine, fetchGenesis, headline, horizonSeries, minHold, SEGMENT_LABEL, sortExperiments, studyTitle, studyWhat, variantLabel, variantName, verdictOf, yearShare,
  type GenCost, type GenStudy, type GenView,
} from "@/lib/genesisApi";
import { GEN_SLUG_RE, replayHref, reportHref, slugOfExperiment } from "@/lib/genesisLedger";
import { GenesisReport, useLedgerIndex } from "@/components/results/GenesisReport";
import { CandidateCard } from "@/components/results/GenesisCandidates";
import { replayTradeHref, tradesApi } from "@/lib/genesisTrades";

const SERIES_COLOR: Record<string, string> = { RTH: "#338ced", NIGHT: "#e76624" }; // --cc-s1 / --cc-s2 (feste Reihenfolge, validiert)
const AXIS = { axisLine: { lineStyle: { color: "#22354f" } }, axisLabel: { color: "#7f95ad", fontFamily: "JetBrains Mono", fontSize: 10 }, splitLine: { lineStyle: { color: "rgba(34,53,79,0.45)" } } };
const fmtNum = (n: number | null | undefined, d = 2) => (n == null || !Number.isFinite(n) ? "–" : n.toLocaleString("de-DE", { minimumFractionDigits: d, maximumFractionDigits: d }));

function Kpi({ label, value, sub, tone }: { label: string; value: string; sub?: string; tone?: "ok" | "warn" }) {
  return (
    <div className="cc-panel min-w-0 px-3 py-2">
      <div className="cc-label truncate">{label}</div>
      <div className={cn("cc-num truncate text-[20px] font-semibold leading-tight", tone === "ok" ? "text-[var(--cc-up)]" : tone === "warn" ? "text-[var(--cc-warn)]" : "text-[var(--fg)]")}>{value}</div>
      {sub && <div className="truncate text-[11px] text-[var(--fg-dim)]">{sub}</div>}
    </div>
  );
}

/** Phasen der Forschung. DEV ist offen; VAL/FINAL werden je Kandidat genau einmal geöffnet, nur nach bestandenem DEV-Gate. */
function Phases({ v }: { v: GenView }) {
  const passed = v.survivors > 0;
  const steps = [
    { k: "Daten", d: `${fmtInt(v.coverage.completeDays)} vollständige Tage`, s: v.coverage.completeDays > 0 ? "done" : "open" },
    { k: "DEV", d: v.blocks.dev, s: passed ? "done" : "active" },
    { k: "VAL", d: v.blocks.val, s: passed ? "active" : "locked" },
    { k: "FINAL", d: v.blocks.final, s: "locked" },
    { k: "Forward", d: v.blocks.fwd, s: "locked" },
  ] as const;
  return (
    <ol className="grid grid-cols-2 gap-2 sm:grid-cols-5" aria-label="Forschungsphasen">
      {steps.map((st, i) => {
        const Icon = st.s === "done" ? CheckCircle2 : st.s === "active" ? CircleDashed : Lock;
        return (
          <li key={st.k} className={cn("cc-panel flex items-center gap-2 px-3 py-2", st.s === "active" && "ring-1 ring-[var(--cc-accent)]")}>
            <Icon className={cn("h-4 w-4 flex-shrink-0", st.s === "done" ? "text-[var(--cc-up)]" : st.s === "active" ? "text-[var(--cc-accent)]" : "text-[var(--cc-muted)]")} strokeWidth={2} />
            <div className="min-w-0">
              <div className="text-[12.5px] font-medium text-[var(--fg)]">{i + 1}. {st.k}</div>
              <div className="truncate text-[11px] text-[var(--fg-dim)]">{st.s === "locked" ? `gesperrt · ${st.d}` : st.d}</div>
            </div>
          </li>
        );
      })}
    </ol>
  );
}

function VerdictPill({ e }: { e: Parameters<typeof verdictOf>[0] }) {
  const v = verdictOf(e);
  if (v === "passed") return <Pill tone="ok"><CheckCircle2 className="h-3 w-3" />bestanden</Pill>;
  if (v === "failed") return <Pill tone="error"><XCircle className="h-3 w-3" />durchgefallen</Pill>;
  return <Pill tone="muted">Messung</Pill>;
}

function StudyRow({ s, open, onToggle, ledger, selected, onPick, replay }: { s: GenStudy; open: boolean; onToggle: () => void; ledger: Set<string>; selected: string | null; onPick: (slug: string) => void; replay?: { count: number | null; checkedOk: number | null } }) {
  const rows = useMemo(() => sortExperiments(s.experiments), [s.experiments]);
  const traded = s.experiments.filter((e) => e.trades != null || e.net != null).length;
  const [all, setAll] = useState(false);
  const LIMIT = 12;
  const shown = all ? rows : rows.slice(0, LIMIT);
  const withList = rows.filter((e) => { const k = slugOfExperiment(e); return k != null && ledger.has(k); }).length;
  return (
    <div className="border-b border-[var(--cc-line)] last:border-b-0" data-testid={`study-${s.study}`}>
      {replay && (
        <div className="flex flex-wrap items-center gap-2 px-3 pt-2 text-[11.5px]">
          <Link to={replayTradeHref(s.study)} className="rounded-md border border-[var(--cc-accent)] px-2 py-0.5 font-medium text-[var(--cc-accent)] hover:bg-[rgba(47,211,198,0.10)]" data-testid={`trade-replay-${s.study}`}>▶ Trades ansehen (Tick-Replay)</Link>
          <span className="text-[var(--cc-muted)]">{replay.count ?? "–"} Trades · {replay.checkedOk ?? "–"} unabhängig nachgerechnet</span>
        </div>
      )}
      <button onClick={onToggle} aria-expanded={open} className="flex w-full items-start gap-2 px-3 py-2.5 text-left hover:bg-[rgba(34,53,79,0.3)]">
        {open ? <ChevronDown className="mt-0.5 h-4 w-4 flex-shrink-0 text-[var(--cc-muted)]" /> : <ChevronRight className="mt-0.5 h-4 w-4 flex-shrink-0 text-[var(--cc-muted)]" />}
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-[13px] font-semibold text-[var(--fg)]">{studyTitle(s.study)}</span>
            {s.passed > 0 ? <Pill tone="ok">{s.passed} bestanden</Pill> : traded > 0 ? <Pill tone="error">0 von {traded} bestanden</Pill> : <Pill tone="muted">Messung</Pill>}
            <span className="cc-num text-[11px] text-[var(--cc-muted)]">{s.variants} Einträge · {s.trades > 0 ? fmtInt(s.trades) : "–"} Trades</span>
            {withList > 0 && <span className="rounded border border-[rgba(47,211,198,0.45)] px-1.5 text-[10.5px] text-[var(--cc-accent)]">{withList} mit Trade-Liste</span>}
          </div>
          <div className="mt-0.5 text-[11.5px] text-[var(--fg-dim)]">{studyWhat(s.study)}</div>
        </div>
        <div className="hidden flex-shrink-0 text-right sm:block">
          <div className="cc-label">bestes Netto (DEV)</div>
          <div className="text-[12px]">{s.bestNet != null ? <PnlText value={s.bestNet} /> : "–"}</div>
          {s.bestStrategy && <div className="cc-num text-[10.5px] text-[var(--cc-muted)]">{s.bestConfig && /^S\d{1,4}-/.test(s.bestStrategy) ? s.bestConfig : variantName(s.bestStrategy)}</div>}
        </div>
      </button>
      {open && (
        <div className="px-3 pb-3">
          <div className="overflow-x-auto">
            <table className="cc-table min-w-[700px]">
              <thead><tr><th>Variante</th><th className="num">Trades</th><th className="num">Netto</th><th className="num">PF</th><th className="num" title="t-Wert der Tagesergebnisse (Register)">t (Tag)</th><th className="num">p (Holm)</th><th>Zeitraum</th><th>Ergebnis</th><th aria-label="Details" /></tr></thead>
              <tbody>
                {shown.map((e, i) => {
                  const slug = slugOfExperiment(e);
                  const has = slug != null && ledger.has(slug);
                  const pick = () => { if (slug) onPick(slug); };
                  return (
                  <tr key={`${e.strategy}|${e.utc}|${i}`} className={cn("cc-row", has && "cursor-pointer hover:bg-[rgba(47,211,198,0.06)]", has && selected === slug && "bg-[rgba(47,211,198,0.12)]")} data-testid={has ? `variant-row-${slug}` : undefined}
                    tabIndex={has ? 0 : undefined} role={has ? "button" : undefined} title={has ? "Details öffnen: Kurve, Jahre, Trades, Replay" : "Für diese Zeile gibt es keine Trade-Liste (Prüfjahr, Messung oder Auswahl-Variante)"}
                    onClick={has ? pick : undefined} onKeyDown={has ? (ev) => ev.key === "Enter" && pick() : undefined}>
                    <td className={cn("cc-num whitespace-nowrap text-[12px]", has ? "text-[var(--fg)]" : "text-[var(--fg-dim)]")}>{variantLabel(e)}</td>
                    <td className="num cc-num">{fmtInt(e.trades)}</td>
                    <td className="num whitespace-nowrap">{e.net != null ? <PnlText value={e.net} /> : "–"}</td>
                    <td className="num cc-num">{fmtNum(e.pf)}</td>
                    <td className={cn("num cc-num", typeof e.result?.tDay === "number" && e.result.tDay <= -2 ? "text-[var(--cc-down)]" : typeof e.result?.tDay === "number" && e.result.tDay >= 2 ? "text-[var(--cc-up)]" : "")}>{typeof e.result?.tDay === "number" ? fmtNum(e.result.tDay, 2) : "–"}</td>
                    <td className="num cc-num">{fmtNum(e.pHolm, 3)}</td>
                    <td className="cc-num whitespace-nowrap text-[11px] text-[var(--fg-dim)]">{e.block ?? ""} {e.from && e.to ? `${e.from} – ${e.to}` : ""}</td>
                    <td><VerdictPill e={e} /></td>
                    <td className="text-right">{has
                      ? <span className="inline-flex items-center gap-0.5 whitespace-nowrap rounded-md border border-[var(--cc-accent)] px-1.5 py-0.5 text-[11px] font-medium text-[var(--cc-accent)]">Trades<ChevronRight className="h-3 w-3" /></span>
                      : <span className="text-[10.5px] text-[var(--cc-muted)]">–</span>}</td>
                  </tr>
                  );
                })}
              </tbody>
            </table>
            {rows.length > LIMIT && (
              <button className="cc-btn mt-2 !h-7 !px-3 text-[11.5px]" onClick={() => setAll((x) => !x)} data-testid={`variants-more-${s.study}`}>
                {all ? "Weniger anzeigen" : `Alle ${rows.length} Varianten anzeigen (${rows.length - LIMIT} weitere)`}
              </button>
            )}
          </div>
          <div className="mt-2 flex flex-wrap gap-3 text-[11px] text-[var(--fg-dim)]">
            {s.protocol && <span className="inline-flex items-center gap-1"><FileText className="h-3.5 w-3.5" />Protokoll: docs/genesis/{s.protocol}</span>}
            {s.resultDoc && <span className="inline-flex items-center gap-1"><FileText className="h-3.5 w-3.5" />Ergebnis: docs/genesis/{s.resultDoc}</span>}
            <span>Netto nach Gebühren und 1 Tick Slippage je Seite (M0). „bestanden“ = alle vorregistrierten Gates. t (Tag) = t-Wert der Tagesergebnisse; ab |t| ≥ 2 farbig.</span>
          </div>
        </div>
      )}
    </div>
  );
}

function costOption(c: GenCost): echarts.EChartsOption {
  const { horizons, segments } = horizonSeries(c);
  const line = blockLine(c);
  return {
    grid: { left: 58, right: 18, top: 34, bottom: 30 },
    legend: { top: 4, left: 0, textStyle: { color: "#b7c6d6", fontSize: 11 }, itemWidth: 14, itemHeight: 8, data: segments.map((s) => SEGMENT_LABEL[s.name] ?? s.name) },
    tooltip: {
      trigger: "axis", backgroundColor: "#0f1b2d", borderColor: "#22354f", textStyle: { color: "#e8eef5", fontSize: 11, fontFamily: "JetBrains Mono" },
      formatter: (ps: unknown) => {
        const arr = (Array.isArray(ps) ? ps : [ps]) as { dataIndex: number }[];
        const i = arr[0]?.dataIndex ?? 0;
        const rows = segments.map((s) => {
          const p = s.points[i];
          if (!p) return "";
          return `<div style="display:flex;gap:6px;align-items:center"><span style="width:8px;height:8px;border-radius:50%;background:${SERIES_COLOR[s.name] ?? "#888"}"></span>${s.name}: Ø ${fmtNum(p.mean, 1)} · Median ${fmtNum(p.median, 0)} · q90 ${fmtNum(p.q90, 0)} T ${p.blocked ? "· <b>gesperrt</b>" : ""}</div>`;
        }).join("");
        return `<div style="margin-bottom:3px">Horizont ${horizons[i]}</div>${rows}<div style="color:#7f95ad;margin-top:3px">Sperre unter ${fmtNum(line, 2)} T</div>`;
      },
    },
    xAxis: { type: "category", data: horizons, boundaryGap: false, ...AXIS, splitLine: { show: false } },
    yAxis: { type: "log", logBase: 10, min: 1, ...AXIS, axisLabel: { ...AXIS.axisLabel, formatter: "{value} T" } },
    series: segments.map((s, idx) => ({
      name: SEGMENT_LABEL[s.name] ?? s.name,
      type: "line",
      data: s.points.map((p) => (p ? { value: p.mean, symbol: p.blocked ? "emptyCircle" : "circle" } : null)),
      symbolSize: 8,
      lineStyle: { width: 2, color: SERIES_COLOR[s.name] },
      itemStyle: { color: SERIES_COLOR[s.name], borderColor: "#0b1524", borderWidth: 2 },
      emphasis: { focus: "series" },
      markLine: idx === 0 ? {
        silent: true, symbol: "none",
        lineStyle: { color: "#9fb0c2", type: "dashed", width: 1 },
        label: { formatter: `Kostensperre ${c.blockFactor}×C_RT = ${fmtNum(line, 1)} T`, color: "#b7c6d6", fontSize: 10, position: "insideEndTop" },
        data: [{ yAxis: line }],
      } : undefined,
    })),
  };
}

function CostPanel({ c }: { c: GenCost | null }) {
  const [asTable, setAsTable] = useState(false);
  if (!c) return <Panel title="Kostenhülle G01"><DataNotice kind="empty">Noch kein Studie-2-Bericht gefunden.</DataNotice></Panel>;
  const mh = minHold(c);
  const { horizons, segments } = horizonSeries(c);
  return (
    <Panel title="Kostenhülle G01 · wie weit läuft der Preis?" actions={<button className="cc-btn !h-6 !px-2 text-[11px]" onClick={() => setAsTable((x) => !x)} data-testid="cost-toggle">{asTable ? "Grafik" : "Tabelle"}</button>}>
      <div className="px-3 pt-2 text-[11.5px] text-[var(--fg-dim)]">
        Mittlere Preisbewegung |Δ Preis| in Ticks (log-Skala) nach zufälligen Zeitpunkten (DEV). Ein Horizont ist <b className="text-[var(--fg)]">gesperrt</b> (hohler Punkt), wenn die Bewegung kleiner als das {c.blockFactor}-Fache der Round-Turn-Kosten
        ({fmtNum(c.costRoundTurnTicks)} Ticks) ist – dort kann keine Strategie die Kosten verdienen.
      </div>
      {asTable ? (
        <div className="overflow-x-auto px-3 py-2">
          <table className="cc-table">
            <thead><tr><th>Horizont</th>{segments.map((s) => <th key={s.name} className="num">{s.name} Ø / Median</th>)}</tr></thead>
            <tbody>{horizons.map((h, i) => (
              <tr key={h} className="cc-row"><td className="cc-num">{h}</td>{segments.map((s) => { const p = s.points[i]; return <td key={s.name} className={cn("num cc-num", p?.blocked && "text-[var(--cc-warn)]")}>{p ? `${fmtNum(p.mean, 1)} / ${fmtNum(p.median, 0)}${p.blocked ? " · gesperrt" : ""}` : "–"}</td>; })}</tr>
            ))}</tbody>
          </table>
        </div>
      ) : (
        <EChart option={costOption(c)} className="h-[260px]" ariaLabel="Kostenhülle: mittlere Preisbewegung je Haltedauer, RTH und Nacht, mit Kostensperre" />
      )}
      <div className="flex flex-wrap gap-2 px-3 pb-3 text-[11.5px]">
        {Object.entries(mh).map(([seg, h]) => <Pill key={seg} tone="info">{seg}: Mindesthaltedauer {h ?? "–"}</Pill>)}
        <span className="text-[var(--cc-muted)]">Quelle: {c.source}</span>
      </div>
    </Panel>
  );
}

function CoveragePanel({ v }: { v: GenView }) {
  const c = v.coverage;
  return (
    <Panel title="Datenbasis · MNQ-Einzeltrades" actions={<Link to="/datacenter" className="text-[11px] text-[var(--cc-accent)] hover:underline">Kalender öffnen →</Link>}>
      {!c.configured ? <DataNotice kind="empty">GENESIS-Datenbank nicht gefunden.</DataNotice> : (
        <div className="px-3 py-2">
          <div className="mb-2 flex flex-wrap gap-x-4 gap-y-1 text-[11.5px] text-[var(--fg-dim)]">
            <span><b className="cc-num text-[var(--fg)]">{fmtInt(c.trades)}</b> Trades</span>
            <span><b className="cc-num text-[var(--fg)]">{fmtInt(c.completeDays)}</b> vollständige Tage</span>
            <span><b className="cc-num text-[var(--fg)]">{fmtBytes(c.bytes)}</b> Parquet</span>
          </div>
          <table className="w-full text-[11.5px]" data-testid="coverage-years">
            <thead className="text-[var(--cc-muted)]"><tr><th className="py-1 text-left font-normal">Jahr</th><th className="text-left font-normal">vollständig</th><th className="num font-normal">Tage</th><th className="num font-normal">teilw.</th><th className="num font-normal">Trades</th></tr></thead>
            <tbody>
              {c.years.map((y) => {
                const share = yearShare(y);
                return (
                  <tr key={y.year} className="border-t border-[var(--cc-line)]" title={`${y.year}: ${y.complete} vollständig, ${y.partial} teilweise, ${y.other} fehlend/ungültig, ${y.closed} Börse geschlossen`}>
                    <td className="cc-num py-1 pr-2">{y.year}</td>
                    <td className="w-[45%] pr-2">
                      <div className="h-[6px] w-full overflow-hidden rounded-full bg-[rgba(34,53,79,0.6)]" role="meter" aria-valuenow={Math.round(share * 100)} aria-valuemin={0} aria-valuemax={100} aria-label={`${y.year} vollständig`}>
                        <div className="h-full rounded-full bg-[var(--cc-accent)]" style={{ width: `${share * 100}%` }} />
                      </div>
                    </td>
                    <td className="num cc-num">{y.complete}</td>
                    <td className={cn("num cc-num", y.partial > 0 ? "text-[var(--cc-warn)]" : "text-[var(--cc-muted)]")}>{y.partial}</td>
                    <td className="num cc-num text-[var(--fg-dim)]">{fmtInt(y.trades)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
          <p className="mt-2 text-[10.5px] text-[var(--cc-muted)]">Nur Einzeltrades mit Aggressorseite. Kein Bid/Ask, kein Orderbuch – Strategien dürfen nichts davon voraussetzen.</p>
        </div>
      )}
    </Panel>
  );
}

export default function Forschung() {
  const [v, setV] = useState<GenView | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [params, setParams] = useSearchParams();
  // Ohne Auswahl ist die neueste Studie geöffnet; „-“ = bewusst alles zugeklappt.
  const studyParam = params.get("study");
  const navigate = useNavigate();
  const ledger = useLedgerIndex();
  const [replayable, setReplayable] = useState<Record<string, { count: number | null; checkedOk: number | null }>>({});
  useEffect(() => {
    const ac = new AbortController();
    tradesApi.studies(ac.signal).then((x) => setReplayable(Object.fromEntries(x.items.map((i) => [i.study, { count: i.count, checkedOk: i.checkedOk }])))).catch(() => { /* ohne Export kein Replay-Link */ });
    return () => ac.abort();
  }, []);
  const ledgerSlugs = useMemo(() => new Set((ledger.idx?.items ?? []).map((x) => x.slug)), [ledger.idx]);
  const gvRaw = params.get("gv");
  const gv = gvRaw && GEN_SLUG_RE.test(gvRaw) ? gvRaw : null;
  const setQ = (kv: Record<string, string | null>) => {
    const n = new URLSearchParams(params);
    for (const [k, x] of Object.entries(kv)) if (x == null) n.delete(k); else n.set(k, x);
    setParams(n);
  };

  useEffect(() => {
    let alive = true; const ac = new AbortController();
    const load = () => fetchGenesis(ac.signal).then((x) => { if (alive) { setV(x); setErr(null); } }).catch((e) => { if (alive && !ac.signal.aborted) setErr(String(e.message ?? e)); });
    load();
    const t = setInterval(load, 60_000);
    return () => { alive = false; ac.abort(); clearInterval(t); };
  }, []);


  if (err && !v) return <div className="p-3"><div className="cc-panel"><DataNotice kind="error">Forschungsstand nicht erreichbar: {err}</DataNotice></div></div>;
  if (!v) return <div className="flex h-[50vh] items-center justify-center font-mono text-sm text-[var(--fg-faint)]">Lade Forschungsstand…</div>;

  const h = headline(v);
  const studies = [...v.studies].reverse(); // neueste zuerst
  const openStudy = studyParam ?? studies[0]?.study ?? null;
  const toggle = (id: string) => {
    const n = new URLSearchParams(params);
    n.set("study", openStudy === id ? "-" : id);
    setParams(n, { replace: true });
  };
  const traded = v.studies.flatMap((s) => s.experiments).filter((e) => e.trades != null || e.net != null).length;
  return (
    <div className="flex flex-col gap-3 p-2 md:p-3" data-testid="forschung">
      <section className={cn("cc-panel flex flex-wrap items-center gap-3 px-3 py-2.5", h.tone === "ok" ? "border-[rgba(38,199,154,0.45)]" : "border-[rgba(245,158,59,0.4)]")} role="status">
        {h.tone === "ok" ? <CheckCircle2 className="h-5 w-5 text-[var(--cc-up)]" /> : <CircleDashed className="h-5 w-5 text-[var(--cc-warn)]" />}
        <div className="min-w-0 flex-1">
          <div className="text-[14px] font-semibold text-[var(--fg)]">{h.text}</div>
          <div className="text-[11.5px] text-[var(--fg-dim)]">Jede Hypothese wird vor dem Lauf eingefroren und nur auf DEV getestet. VAL und FINAL öffnen erst nach bestandenem Gate – einmalig. Orders gibt es nur in ATAS.</div>
        </div>
      </section>

      <div className="grid grid-cols-2 gap-2 md:grid-cols-3 xl:grid-cols-5">
        <Kpi label="Datenbasis" value={fmtInt(v.coverage.trades)} sub={`Trades · ${fmtInt(v.coverage.completeDays)} vollständige Tage`} />
        <Kpi label="Studien" value={fmtInt(v.studies.length)} sub={v.studies.map((s) => studyTitle(s.study)).join(" · ")} />
        <Kpi label="Getestete Varianten" value={fmtInt(traded)} sub={`${fmtInt(v.registerEntries)} Registereinträge`} />
        <Kpi label="Bestanden (DEV)" value={fmtInt(v.survivors)} sub="alle Gates inkl. Kontrolle & Holm" tone={v.survivors > 0 ? "ok" : "warn"} />
        <Kpi label="Kostensperre" value={v.cost ? `${fmtNum(blockLine(v.cost), 1)} T` : "–"} sub={v.cost ? `Ø-Bewegung nötig · C_RT ${fmtNum(v.cost.costRoundTurnTicks)} T` : "noch nicht gemessen"} />
      </div>

      <CandidateCard idx={ledger.idx} err={ledger.err} />

      <Phases v={v} />

      {gv && (
        <Panel title="Variante im Detail" actions={<span className="flex items-center gap-3 text-[11px]">
          <Link to={reportHref(gv)} className="text-[var(--cc-accent)] hover:underline" data-testid="gv-open-results">In Ergebnisse öffnen →</Link>
          <button className="cc-btn !h-6 !px-2" onClick={() => setQ({ gv: null, gcmp: null })} data-testid="gv-close">Schließen</button></span>}>
          <div className="p-3" data-testid="forschung-detail">
            <GenesisReport slug={gv} cmp={params.get("gcmp")} onSlug={(x) => setQ({ gv: x })} onCmp={(x) => setQ({ gcmp: x })} onReplay={(d, n) => navigate(replayHref(gv, d, n))} />
          </div>
        </Panel>
      )}

      <div className="flex flex-col gap-3">
        <Panel title="Studien & Varianten" actions={<span className="text-[10.5px] text-[var(--cc-muted)]">Studie öffnen → Variante anklicken für Details</span>}>
          {studies.length === 0 ? <DataNotice kind="empty">Register leer.</DataNotice> : studies.map((s) => <StudyRow key={s.study} s={s} replay={replayable[s.study]} open={openStudy === s.study} onToggle={() => toggle(s.study)} ledger={ledgerSlugs} selected={gv} onPick={(slug) => { setQ({ gv: slug, gcmp: null }); window.setTimeout(() => document.querySelector('[data-testid="forschung-detail"]')?.scrollIntoView({ behavior: "smooth", block: "start" }), 80); }} />)}
        </Panel>
        <div className="grid min-w-0 grid-cols-1 gap-3 lg:grid-cols-2">
          <CostPanel c={v.cost} />
          <CoveragePanel v={v} />
        </div>
      </div>
      {v.note && <DataNotice kind="info">{v.note}</DataNotice>}
    </div>
  );
}
