// Research Lab: Leaderboard, Robustheit (ALPHA-002/-001), Evaluation (ALPHA-003), Funded (ALPHA-006), Trade Explorer. Nur Anzeige.
// Rangfolgen sind keine Empfehlung; Kandidaten sind Forschungsbefunde nach registrierter Regel, keine Handelsfreigabe.
import { useMemo, useState } from "react";
import { Link } from "react-router";
import type { Go, Patch } from "@/pages/AlphaLab";
import { alphaApi, type AlphaResult, type ExperimentRow, type StudyReport } from "@/lib/alphaApi";
import {
  BADGE_LABEL, CAT, COUNT_VIEWS, DEFAULT_LEADERBOARD, DIRECTION_COLOR, DIRECTION_NAMES, DIVERGING, LUCID_NAMES, PRODUCT_DASH, SESSION_NAMES, SLIP_DASH, VIEW_COLOR,
  countRows, deDate, divergingColor, familyColor, familyName, groupName, leaderboardQuery, num, pct, pval, replayLinkFor, usd, utcTime,
  type LeaderboardState,
} from "@/lib/alphaFormat";
import {
  Async, CHART, EChart, Empty, Field, KV, Kpi, Note, PageHead, Pager, Panel, Seg, Select, Signed, Tag, Td, TextInput, Th, TableWrap, axisStyle, legendStyle, useAsync,
} from "./AlphaUi";

interface ViewProps { q: URLSearchParams; patch: Patch; go: Go }

const RANK_NOTE = "Rangfolge ≠ Empfehlung. Die Liste sortiert alle gespeicherten Versuche nach einer Kennzahl – je mehr Versuche, desto sicherer steht der Zufall oben. Bewertet wird nur nach der registrierten Regel der jeweiligen Studie (siehe Robustheit: PBO, Reality Check, Deflated Sharpe).";

// =================================================================================== 6 Leaderboard

const LB_KEYS = ["study", "family", "direction", "sessions", "contracts", "slip", "lucid", "minTrades", "q", "sort"] as const;
function readLb(q: URLSearchParams): LeaderboardState {
  const s: LeaderboardState = { ...DEFAULT_LEADERBOARD };
  for (const k of LB_KEYS) { const v = q.get(`lb_${k}`); if (v != null) (s as unknown as Record<string, string>)[k] = v === "*" ? "" : v; }
  s.desc = q.get("lb_desc") !== "0";
  s.page = Number(q.get("lb_page") ?? "1") || 1;
  return s;
}

export function LeaderboardView({ q, patch, go }: ViewProps) {
  const s = readLb(q);
  const query = leaderboardQuery(s);
  const st = useAsync((sig) => alphaApi.experiments(query, sig), [query]);
  const [text, setText] = useState(s.q);
  const setF = (k: (typeof LB_KEYS)[number], v: string) => {
    const def = (DEFAULT_LEADERBOARD as unknown as Record<string, string>)[k];
    patch({ [`lb_${k}`]: v === def ? null : v === "" ? "*" : v, lb_page: null });
  };
  const onSort = (k: string) => patch(k === s.sort ? { lb_desc: s.desc ? "0" : null, lb_page: null } : { lb_sort: k === "net" ? null : k, lb_desc: null, lb_page: null });
  const sortProps = { sort: s.sort, desc: s.desc, onSort };
  return (
    <>
      <PageHead title="Leaderboard" sub="Alle Versuche der Registry, standardmäßig nach Netto (USD, nach Gebühren und Slippage) bei 1 MNQ, 1 Tick Slippage und mindestens 30 Trades." />
      <Note tone="warn" className="mb-3"><b>{RANK_NOTE.split(".")[0]}.</b>{RANK_NOTE.slice(RANK_NOTE.indexOf(".") + 1)}</Note>
      <Async state={st} what="Leaderboard">
        {(d) => {
          const f = d.facets;
          const all = (label = "alle") => ({ value: "", label });
          return (
            <div className="space-y-3">
              {d.hint && <Note tone="warn">{d.hint}</Note>}
              <div className="flex flex-wrap items-end gap-2">
                <Field label="Studie"><Select ariaLabel="Studie" value={s.study} onChange={(v) => setF("study", v)} options={[all(), ...f.studies.map((x) => ({ value: x, label: x }))]} /></Field>
                <Field label="Familie"><Select ariaLabel="Familie" value={s.family} onChange={(v) => setF("family", v)} options={[all(), ...f.families.map((x) => ({ value: x, label: familyName(x) }))]} /></Field>
                <Field label="Richtung"><Select ariaLabel="Richtung" value={s.direction} onChange={(v) => setF("direction", v)} options={[all(), ...f.directions.map((x) => ({ value: x, label: DIRECTION_NAMES[x] ?? x }))]} /></Field>
                <Field label="Sessions"><Select ariaLabel="Sessions" value={s.sessions} onChange={(v) => setF("sessions", v)} options={[all(), ...f.sessions.map((x) => ({ value: x, label: SESSION_NAMES[x] ?? x }))]} /></Field>
                <Field label="Kontrakte"><Select ariaLabel="Kontrakte" value={s.contracts} onChange={(v) => setF("contracts", v)} options={[all(), ...f.contracts.map((x) => ({ value: String(x), label: `${x} MNQ` }))]} /></Field>
                <Field label="Slippage"><Select ariaLabel="Slippage" value={s.slip} onChange={(v) => setF("slip", v)} options={[all(), ...f.slips.map((x) => ({ value: String(x), label: `${x} Tick` }))]} /></Field>
                <Field label="Lucid"><Select ariaLabel="Lucid" value={s.lucid} onChange={(v) => setF("lucid", v)} options={[all(), { value: "none", label: "ohne Kontosimulation" }, ...f.lucid.map((x) => ({ value: x, label: LUCID_NAMES[x] ?? x }))]} /></Field>
                <Field label="min. Trades"><Select ariaLabel="min. Trades" value={s.minTrades} onChange={(v) => setF("minTrades", v)} options={[all("keine Grenze"), ...["10", "30", "50", "100"].map((x) => ({ value: x, label: `≥ ${x}` }))]} /></Field>
                <Field label="Suche (Etikett/Hash)"><form onSubmit={(e) => { e.preventDefault(); setF("q", text); }}><TextInput ariaLabel="Suche" value={text} onChange={setText} placeholder="z. B. ATR14" className="w-44" /></form></Field>
              </div>
              <TableWrap maxH="64vh">
                <thead><tr>
                  <Th right>#</Th><Th>Typ</Th><Th sortKey="label" {...sortProps}>Konfiguration</Th><Th sortKey="study" {...sortProps}>Studie</Th>
                  <Th right sortKey="trades" {...sortProps}>Trades</Th><Th right sortKey="net" {...sortProps}>Netto</Th><Th right sortKey="pf" {...sortProps}>PF</Th>
                  <Th right sortKey="winrate" {...sortProps}>Trefferq.</Th><Th right sortKey="maxdd" {...sortProps}>Max. DD</Th><Th right sortKey="avgr" {...sortProps}>Ø R</Th>
                  <Th right sortKey="nobest5" {...sortProps} title="Netto ohne die 5 besten Trades">ohne beste 5</Th><Th right title="positive Monate / Monate (aus dem vollständigen Ergebnis)">pos. Monate</Th>
                  <Th right sortKey="fairpass60" {...sortProps} title="Lucid: bestanden bis Tag 60 (fair60)">Lucid fair60</Th><Th>Trades</Th>
                </tr></thead>
                <tbody>{d.rows.map((r, i) => <LbRow key={r.hash} r={r} rank={(d.page - 1) * d.pageSize + i + 1} onTrades={() => go("trades", { hash: r.hash })} />)}</tbody>
              </TableWrap>
              {d.rows.length === 0 && <Empty title="Keine Versuche für diese Filter" />}
              <Pager page={d.page} pageSize={d.pageSize} total={d.total} onPage={(p) => patch({ lb_page: p === 1 ? null : String(p) })} />
            </div>
          );
        }}
      </Async>
    </>
  );
}

function LbRow({ r, rank, onTrades }: { r: ExperimentRow; rank: number; onTrades: () => void }) {
  const tone = r.badge === "candidate" ? "ok" : r.badge === "reference" ? "violet" : "neutral";
  return (
    <tr className="hover:bg-[rgba(14,33,57,0.6)]">
      <Td right mono className="text-[var(--fg-faint)]">{rank}</Td>
      <Td><Tag tone={tone} title={r.candidateOf ?? (r.badge === "reference" ? "Originalregel: Strukturstop, Ziel 2R, beide Sessions/Richtungen" : "gewöhnlicher Versuch der Suchfamilie")}>{BADGE_LABEL[r.badge]}</Tag></Td>
      <Td className="max-w-[420px]">
        <span className="mr-1 inline-block h-2 w-2 rounded-sm align-middle" style={{ background: familyColor(r.family) }} aria-hidden />
        {r.label}
        <div className="font-mono text-[10px] text-[var(--fg-faint)]">{r.hash} · {r.slip} Tick{r.candidateOf ? ` · Kandidat ${r.candidateOf}` : ""}</div>
      </Td>
      <Td mono className="whitespace-nowrap text-[11px]">{r.study}</Td>
      <Td right mono>{num(r.trades)}</Td>
      <Td right mono><Signed v={r.net}>{num(r.net, 0)}</Signed></Td>
      <Td right mono>{num(r.pf, 2)}</Td>
      <Td right mono>{pct(r.winRate, 1)}</Td>
      <Td right mono>{num(r.maxDd, 0)}</Td>
      <Td right mono>{num(r.avgR, 2)}</Td>
      <Td right mono><Signed v={r.netNoBest5}>{num(r.netNoBest5, 0)}</Signed></Td>
      <Td right mono>{r.positiveMonths != null ? `${r.positiveMonths} / ${r.months}` : "–"}</Td>
      <Td right mono>{r.fairPass60 != null ? `${r.fairPass60} / ${r.fairN}` : "–"}</Td>
      <Td>{r.hasFull ? <button onClick={onTrades} className="whitespace-nowrap text-[12px] text-[var(--cyan)] hover:underline">ansehen →</button> : <span className="text-[11px] text-[var(--fg-faint)]">nur Kennzahlen</span>}</Td>
    </tr>
  );
}

// =================================================================================== 7 Robustheit

const stopLabel = (kind: string, v: number) => (kind === "fixed" ? `${num(v)} T` : kind === "atr" ? `${num(v, 2, 0)}× ATR` : "Struktur");
const targetLabel = (kind: string, v: number) => (kind === "fixed" ? `${num(v)} T` : kind === "none" ? "ohne" : `${num(v, 2, 0)} R`);

export function RobustnessView({ q, patch }: ViewProps) {
  const s2 = useAsync((s) => alphaApi.study("ALPHA-002", s), []);
  const s1 = useAsync((s) => alphaApi.study("ALPHA-001", s), []);
  return (
    <>
      <PageHead title="Robustheit" sub="ALPHA-002: Stop-/Ziel-Fläche je Familie und Richtung mit Bewertung der GESAMTEN Suchfamilie (PBO, White Reality Check, Deflated Sharpe) und Kostenstress. ALPHA-001: Long/Short-Asymmetrie mit Permutationstest und Holm-Korrektur." />
      <div className="space-y-5">
        <Async state={s2} what="ALPHA-002">
          {(d) => (d.report ? <Alpha002 r={d.report} q={q} patch={patch} /> : <Note tone="warn">{d.hint ?? "ALPHA-002 hat noch keinen Bericht."}</Note>)}
        </Async>
        <Async state={s1} what="ALPHA-001">
          {(d) => (d.report ? <Alpha001 r={d.report} /> : <Note tone="warn">{d.hint ?? "ALPHA-001 hat noch keinen Bericht."}</Note>)}
        </Async>
      </div>
    </>
  );
}

function Alpha002({ r, q, patch }: { r: StudyReport; q: URLSearchParams; patch: Patch }) {
  const groups: any[] = r.Sections.groups ?? [];
  const heat: Record<string, Record<string, any>> = r.Sections.heat ?? {};
  const group = q.get("rg") && heat[q.get("rg")!] ? q.get("rg")! : groups[0]?.group ?? Object.keys(heat)[0];
  const subs = Object.keys(heat[group] ?? {});
  const sub = q.get("rs") && subs.includes(q.get("rs")!) ? q.get("rs")! : subs.find((x) => x.startsWith("ATR")) ?? subs[0];
  const metric = (["net", "dev", "test"].includes(q.get("rm") ?? "") ? q.get("rm") : "test") as "net" | "dev" | "test";
  const surface = heat[group]?.[sub];
  const g = groups.find((x) => x.group === group);
  return (
    <div className="space-y-4">
      <Panel eyebrow="ALPHA-002 · Urteil" title={r.Verdict}>
        <ul className="list-disc space-y-1 pl-5 text-[12px] text-[var(--fg-dim)]">{r.Summary.map((x, i) => <li key={i}>{x}</li>)}</ul>
      </Panel>
      <Panel eyebrow="Ganze Suchfamilie je Gruppe" title="PBO · Reality Check · Deflated Sharpe">
        <TableWrap maxH="none">
          <thead><tr><Th>Gruppe</Th><Th right>Zellen</Th><Th right>positiv</Th><Th right title="Probability of Backtest Overfitting (CSCV)">PBO</Th><Th right title="White Reality Check, p-Wert">Reality Check p</Th>
            <Th right title="Deflated Sharpe Ratio (Wahrscheinlichkeit)">DSR</Th><Th right>Basis Netto</Th><Th right>Basis Prüfhälfte</Th><Th>gewählte Zelle</Th><Th>Urteil</Th></tr></thead>
          <tbody>{groups.map((x) => (
            <tr key={x.group} onClick={() => patch({ rg: x.group })} className={`cursor-pointer ${x.group === group ? "bg-[var(--panel-3)]" : "hover:bg-[rgba(14,33,57,0.6)]"}`}>
              <Td>{groupName(x.group)}</Td><Td right mono>{num(x.cells)}</Td><Td right mono>{pct(x.positiveCellsPct, 1)}</Td>
              <Td right mono>{x.pbo != null ? num(x.pbo, 2) : "–"}</Td><Td right mono>{pval(x.realityCheckP)}</Td><Td right mono>{pval(x.deflatedSharpe)}</Td>
              <Td right mono><Signed v={x.baseline?.net}>{num(x.baseline?.net, 0)}</Signed></Td><Td right mono><Signed v={x.baseline?.test}>{num(x.baseline?.test, 0)}</Signed></Td>
              <Td className="text-[11.5px]">{x.selected ? `${x.selected.stop} · ${x.selected.target}` : "–"}</Td>
              <Td>{x.selected?.candidate ? <Tag tone="ok">Forschungskandidat</Tag> : <span className="text-[11.5px] text-[var(--fg-dim)]">{x.verdict}</span>}</Td>
            </tr>
          ))}</tbody>
        </TableWrap>
        <p className="mt-2 text-[11px] text-[var(--fg-faint)]">PBO &lt; 0,5 und Reality-Check-p &lt; 0,05 wären nötig, um „nicht nur Zufall der Suche“ zu belegen. Zeile anklicken = Gruppe für die Heatmap wählen.</p>
      </Panel>

      <Panel eyebrow={`Heatmap · ${groupName(group)}`} title={sub}
        right={<div className="flex flex-wrap gap-2">
          <Select ariaLabel="Fläche" value={sub} onChange={(v) => patch({ rs: v })} options={subs.map((x) => ({ value: x, label: x }))} />
          <Seg value={metric} onChange={(v) => patch({ rm: v === "test" ? null : v })} options={[{ value: "test", label: "Prüfhälfte" }, { value: "dev", label: "Entwicklung" }, { value: "net", label: "gesamt" }]} />
        </div>}>
        {surface ? <Heatmap surface={surface} metric={metric} /> : <Empty title="Keine Flächendaten" />}
        <p className="mt-1 text-[11px] text-[var(--fg-faint)]">Netto in USD bei 1 MNQ, 1 Tick. Rot = Verlust, Grau = 0, Blau = Gewinn (symmetrische Skala). Prüfhälfte = Trades ab 01.09. (nicht für die Auswahl verwendet); umrandet = nach Regel zulässige Zelle.</p>
      </Panel>

      {g && (
        <div className="grid gap-4 xl:grid-cols-2">
          <Panel eyebrow="Gewählte Zelle · Kostenstress" title={g.selected ? g.selected.label : "keine stabile Region"}>
            {g.selected ? (
              <>
                <TableWrap maxH="none">
                  <thead><tr><Th>Szenario</Th><Th right>Netto (USD)</Th></tr></thead>
                  <tbody>
                    {[["1 Tick, Gebühr laut config", g.selected.net], ["2 Ticks Slippage", g.selected.slip2], ["3 Ticks Slippage", g.selected.slip3], ["Gebühr + 50 %", g.selected.fee150],
                      ["ohne beste 5 Trades", g.selected.noBest5], ["Entwicklungshälfte", g.selected.dev], ["Prüfhälfte", g.selected.test]].map(([k, v]) => (
                      <tr key={k as string}><Td>{k as string}</Td><Td right mono><Signed v={v as number}>{num(v as number, 0)}</Signed></Td></tr>
                    ))}
                  </tbody>
                </TableWrap>
                <p className="mt-2 text-[11px] text-[var(--fg-faint)]">{num(g.selected.trades)} Trades · PF {num(g.selected.pf, 2)} · Max. DD {usd(g.selected.maxDd)} · Median Nachbarschaft (Entwicklung) {usd(g.selected.neighborhoodMedianDev)}</p>
                <div className="mt-2 flex flex-wrap gap-1.5">{(g.selected.criteria ?? []).map((c: any) => <Tag key={c.name} tone={c.ok ? "ok" : "bad"}>{c.ok ? "✓" : "✗"} {c.name}</Tag>)}</div>
              </>
            ) : <p className="text-[12px] text-[var(--fg-dim)]">{g.verdict}</p>}
          </Panel>
          <Panel eyebrow="Diagnose der Ausgangslage" title="Strukturstop / 2R">
            <KV rows={[
              ["Ausgestoppt", pct(g.stopOutPct, 1)], ["Ø MFE", `${num(g.avgMfeR, 2)} R`], ["Ø realisiert", `${num(g.avgRealizedR, 2)} R`], ["Zurückgegeben", `${num(g.giveBackR, 2)} R`],
              ["MAE der Gewinner P50 / P90", `${num(g.winnerMaeP50R, 2)} R / ${num(g.winnerMaeP90R, 2)} R`], ["Strukturstop P50 / P90", `${num(g.structStopPointsP50, 2)} / ${num(g.structStopPointsP90, 2)} Punkte`],
              ["Beste Zelle gesamt (nur Info)", g.bestFull ? `${g.bestFull.label} · ${usd(g.bestFull.net)} (Prüfhälfte ${usd(g.bestFull.test)})` : "–"],
              ["PBO", g.pbo != null ? `${num(g.pbo, 3)} (${num(g.pboSplits)} Aufteilungen)` : "–"],
            ]} />
          </Panel>
        </div>
      )}
    </div>
  );
}

function Heatmap({ surface, metric }: { surface: any; metric: "net" | "dev" | "test" }) {
  const option = useMemo(() => {
    const stops: number[] = surface.stops ?? [], targets: number[] = surface.targets ?? [];
    const cells: any[] = surface.cells ?? [];
    const maxAbs = Math.max(1, ...cells.map((c) => Math.abs(c[metric] ?? 0)));
    const data = cells.map((c) => ({
      value: [targets.indexOf(c.t), stops.indexOf(c.s), c[metric]], cell: c,
      itemStyle: { color: divergingColor(c[metric], maxAbs), borderColor: c.eligible ? "#eefcf6" : CHART.panel, borderWidth: c.eligible ? 1.5 : 2 },
    }));
    return {
      grid: { left: 70, right: 16, top: 10, bottom: 62 },
      tooltip: {
        ...CHART.tooltip,
        formatter: (p: any) => {
          const c = p.data.cell;
          return `<b>Stop ${stopLabel(surface.stopKind, c.s)} · Ziel ${targetLabel(surface.targetKind, c.t)}</b><br/>gesamt ${usd(c.net)}<br/>Entwicklung ${usd(c.dev)}<br/>Prüfhälfte ${usd(c.test)}<br/>${num(c.n)} Trades · PF ${num(c.pf, 2)} · ausgestoppt ${pct(c.stopShare, 1)}<br/>${c.eligible ? "nach Regel zulässig" : "nicht zulässig"}`;
        },
      },
      xAxis: { type: "category", name: "Ziel", nameLocation: "middle", nameGap: 26, nameTextStyle: { color: CHART.axis, fontSize: 10 }, data: targets.map((t) => targetLabel(surface.targetKind, t)), ...axisStyle, splitLine: { show: false } },
      yAxis: { type: "category", name: "Stop", nameTextStyle: { color: CHART.axis, fontSize: 10 }, data: stops.map((s) => stopLabel(surface.stopKind, s)), ...axisStyle, splitLine: { show: false } },
      visualMap: {
        type: "continuous", min: -maxAbs, max: maxAbs, calculable: false, orient: "horizontal", left: "center", bottom: 0, itemHeight: 160, itemWidth: 10,
        inRange: { color: [DIVERGING.neg, DIVERGING.mid, DIVERGING.pos] }, textStyle: { color: CHART.axis, fontSize: 10 }, formatter: (v: number) => num(v, 0), dimension: 2, show: true,
        text: ["Gewinn", "Verlust"],
      },
      series: [{ type: "heatmap", data, emphasis: { itemStyle: { borderColor: "#eefcf6", borderWidth: 2 } } }],
    };
  }, [surface, metric]);
  const rows = (surface.stops ?? []).length;
  return <EChart ariaLabel="Heatmap Stop × Ziel" option={option} height={Math.min(560, Math.max(220, rows * 24 + 90))} />;
}

function Alpha001({ r }: { r: StudyReport }) {
  const tests: any[] = r.Sections.tests ?? [];
  const checks: any[] = r.Sections.checks ?? [];
  const curves: Record<string, Record<string, [string, number][]>> = r.Sections.curves ?? {};
  return (
    <div className="space-y-4">
      <Panel eyebrow="ALPHA-001 · Urteil" title={r.Verdict}>
        <ul className="list-disc space-y-1 pl-5 text-[12px] text-[var(--fg-dim)]">{r.Summary.map((x, i) => <li key={i}>{x}</li>)}</ul>
      </Panel>
      <Panel eyebrow="Long vs. Short" title="Permutationstest je Familie × Session (Netto je Trade), Holm über alle Tests">
        <TableWrap maxH="none">
          <thead><tr><Th>Familie · Session</Th><Th right>Long n</Th><Th right>Long Ø/Trade</Th><Th right>Short n</Th><Th right>Short Ø/Trade</Th><Th right>p roh</Th><Th right>p Holm</Th><Th>Ergebnis</Th></tr></thead>
          <tbody>{tests.map((t) => {
            const [fam, sess] = String(t.group).split("|");
            return (
              <tr key={t.group}><Td>{familyName(fam)} · {SESSION_NAMES[sess] ?? sess}</Td><Td right mono>{t.longN}</Td><Td right mono><Signed v={t.longMean}>{num(t.longMean, 2)}</Signed></Td>
                <Td right mono>{t.shortN}</Td><Td right mono><Signed v={t.shortMean}>{num(t.shortMean, 2)}</Signed></Td><Td right mono>{pval(t.p)}</Td><Td right mono>{pval(t.pHolm)}</Td>
                <Td>{t.pHolm != null && t.pHolm < 0.05 ? <Tag tone="info">signifikant</Tag> : <Tag>nicht signifikant</Tag>}</Td></tr>
            );
          })}</tbody>
        </TableWrap>
      </Panel>
      <div className="grid gap-4 xl:grid-cols-3">
        {Object.keys(curves).map((fam) => (
          <Panel key={fam} eyebrow="kumuliertes Netto (1 MNQ, 1 Tick, beide Sessions)" title={familyName(fam)}>
            <EChart ariaLabel={`Kumuliertes Netto ${familyName(fam)}`} height={220} option={{
              grid: { left: 52, right: 12, top: 26, bottom: 24 }, legend: { ...legendStyle, data: ["both", "long", "short"].filter((k) => curves[fam][k]).map((k) => DIRECTION_NAMES[k]) },
              tooltip: { ...CHART.tooltip, trigger: "axis", valueFormatter: (v: number) => usd(v) },
              xAxis: { type: "time", ...axisStyle, splitLine: { show: false }, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => { const d = new Date(v); return `${String(d.getUTCDate()).padStart(2, "0")}.${String(d.getUTCMonth() + 1).padStart(2, "0")}.`; } } },
              yAxis: { type: "value", ...axisStyle, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => num(v) } },
              series: ["both", "long", "short"].filter((k) => curves[fam][k]).map((k) => ({
                name: DIRECTION_NAMES[k], type: "line", step: "end", symbol: "none", data: curves[fam][k], lineStyle: { width: 1.5, color: DIRECTION_COLOR[k] }, itemStyle: { color: DIRECTION_COLOR[k] },
              })),
            }} />
          </Panel>
        ))}
      </div>
      <Panel eyebrow="Richtungsspezifische Kandidatenprüfung" title="Alle registrierten Kriterien müssen erfüllt sein">
        <TableWrap maxH="50vh">
          <thead><tr><Th>Gruppe</Th><Th>Richtung</Th><Th>Kriterien</Th><Th>Ergebnis</Th></tr></thead>
          <tbody>{checks.map((c) => (
            <tr key={c.hash}><Td>{groupName(c.group)}</Td><Td>{DIRECTION_NAMES[c.direction] ?? c.direction}</Td>
              <Td><div className="flex flex-wrap gap-1">{(c.criteria ?? []).map((k: any) => <Tag key={k.name} tone={k.ok ? "ok" : "bad"}>{k.ok ? "✓" : "✗"} {k.name}</Tag>)}</div></Td>
              <Td>{c.passed ? <Tag tone="ok">Kandidat</Tag> : <Tag>verworfen</Tag>}</Td></tr>
          ))}</tbody>
        </TableWrap>
      </Panel>
    </div>
  );
}

// =================================================================================== 8 Evaluation

export function EvaluationView({ q, patch }: ViewProps) {
  const s3 = useAsync((s) => alphaApi.study("ALPHA-003", s), []);
  const pf = useAsync((s) => alphaApi.propfirms(s), []);
  return (
    <>
      <PageHead title="Evaluation" sub="ALPHA-003: Positionsgröße für Lucid-Evaluationen (erst nach bestandener Erwartungswertprüfung). Score = bestanden − verloren bis Tag 60 in der fairen Startmenge (fair60), je Familie × Produkt, bei 1 und 2 Ticks Slippage." />
      <div className="space-y-4">
        <Async state={s3} what="ALPHA-003">{(d) => (d.report ? <Alpha003 r={d.report} q={q} patch={patch} /> : <Note tone="warn">{d.hint ?? "ALPHA-003 hat noch keinen Bericht."}</Note>)}</Async>
        <Panel eyebrow="Geprüfte Regeln" title="Lucid-Produkte (aus config/propfirms, mit Quelle und Abrufdatum)">
          <Async state={pf} what="Lucid-Regeln">
            {(list) => (
              <div className="grid gap-4 xl:grid-cols-2">
                {list.map((p) => p.rules ? (
                  <div key={p.file} className="rounded-lg border border-[var(--line)] p-3">
                    <p className="display text-[13px] text-[var(--fg)]">{p.name}</p>
                    <p className="mb-2 text-[11px] text-[var(--fg-faint)]">Quelle: {p.sourceUrl ? <a className="text-[var(--cyan)] hover:underline" href={p.sourceUrl} target="_blank" rel="noopener noreferrer">{p.sourceUrl} ↗</a> : "–"} · abgerufen {deDate(p.sourceDate)}</p>
                    <KV rows={[
                      ["Startkapital", usd(p.rules.startBalance)], ["Gewinnziel", usd(p.rules.profitTarget)], ["Max. Verlust (MLL)", usd(p.rules.maxLossLimit)],
                      ["Tagesverlustgrenze", p.rules.dailyLossLimit ? usd(p.rules.dailyLossLimit) : "keine"], ["Konsistenz", pct(p.rules.consistencyPct, 0, true)],
                      ["Min. Handelstage", num(p.rules.minTradingDays)], ["Max. Micros (Eval)", num(p.rules.maxMicrosEval)], ["Gewinnanteil", pct(p.rules.profitSplit, 0, true)],
                      ["Auszahlung min. / max.", `${usd(p.rules.minPayout)} / ${usd(p.rules.maxPayout)}`], ["Datei", <span className="font-mono">config/propfirms/{p.file}</span>],
                    ]} />
                    {p.rules.note && <p className="mt-2 text-[11px] text-[var(--fg-faint)]">{p.rules.note}</p>}
                  </div>
                ) : <Note key={p.file} tone="warn">config/propfirms/{p.file} nicht gefunden.</Note>)}
              </div>
            )}
          </Async>
        </Panel>
      </div>
    </>
  );
}

function Alpha003({ r, q, patch }: { r: StudyReport; q: URLSearchParams; patch: Patch }) {
  const groups: any[] = r.Sections.groups ?? [];
  const table: any[] = r.Sections.table ?? [];
  const group = groups.find((g) => g.group === q.get("eg"))?.group ?? groups[0]?.group;
  const g = groups.find((x) => x.group === group);
  const sizes: string[] = (g?.ladder ?? []).map((l: any) => l.size);
  const size = q.get("es") && sizes.includes(q.get("es")!) ? q.get("es")! : g?.chosen ?? sizes[0];
  const slip = q.get("eslip") === "2" ? 2 : 1;
  const row = table.find((t) => t.group === group && t.size === size && t.slip === slip);
  const [fam] = String(group ?? "").split("|");
  return (
    <div className="space-y-4">
      <Panel eyebrow="ALPHA-003 · Urteil" title={r.Verdict}>
        <ul className="list-disc space-y-1 pl-5 text-[12px] text-[var(--fg-dim)]">{r.Summary.map((x, i) => <li key={i}>{x}</li>)}</ul>
      </Panel>
      <Panel eyebrow="Je Familie × Produkt" title="Gewählte Größe nach Regel und Prüfungen">
        <TableWrap maxH="none">
          <thead><tr><Th>Gruppe</Th><Th>gewählt</Th><Th right>Score</Th><Th right>Referenz</Th><Th>Prüfungen</Th><Th>Ergebnis</Th></tr></thead>
          <tbody>{groups.map((x) => (
            <tr key={x.group} onClick={() => patch({ eg: x.group, es: null })} className={`cursor-pointer ${x.group === group ? "bg-[var(--panel-3)]" : "hover:bg-[rgba(14,33,57,0.6)]"}`}>
              <Td>{groupName(x.group)}</Td><Td mono>{x.chosen}</Td><Td right mono>{num(x.chosenScore)}</Td><Td right mono>{num(x.refScore)}</Td>
              <Td><div className="flex flex-wrap gap-1">{(x.checks ?? []).map((c: any) => <Tag key={c.name} tone={c.ok ? "ok" : "bad"} title={c.detail}>{c.ok ? "✓" : "✗"} {c.name}</Tag>)}</div></Td>
              <Td>{x.candidate ? <Tag tone="ok">Forschungskandidat</Tag> : <Tag>kein Kandidat</Tag>}</Td>
            </tr>
          ))}</tbody>
        </TableWrap>
      </Panel>
      {g && (
        <Panel eyebrow={`Größenleiter · ${groupName(group)}`} title="Score (bestanden − verloren bis Tag 60, fair60) je Größe">
          <EChart ariaLabel="Größenleiter" height={260} option={{
            grid: { left: 48, right: 16, top: 28, bottom: 40 }, legend: { ...legendStyle, data: ["1 Tick", "2 Ticks"] },
            tooltip: { ...CHART.tooltip, trigger: "axis" },
            xAxis: { type: "category", data: sizes, ...axisStyle, splitLine: { show: false }, axisLabel: { ...axisStyle.axisLabel, rotate: sizes.length > 12 ? 40 : 0 } },
            yAxis: { type: "value", ...axisStyle },
            series: [
              { name: "1 Tick", type: "line", data: g.ladder.map((l: any) => l.score1), symbolSize: 6, lineStyle: { width: 1.5, color: familyColor(fam), type: SLIP_DASH[1] }, itemStyle: { color: familyColor(fam) },
                markPoint: { symbol: "pin", symbolSize: 34, data: [{ coord: [g.chosen, g.ladder.find((l: any) => l.size === g.chosen)?.score1 ?? 0], value: "gew." }], label: { fontSize: 9, color: "#020d1e" }, itemStyle: { color: "#eefcf6" } } },
              { name: "2 Ticks", type: "line", data: g.ladder.map((l: any) => l.score2), symbolSize: 6, lineStyle: { width: 1.5, color: familyColor(fam), type: SLIP_DASH[2] }, itemStyle: { color: familyColor(fam) } },
            ],
          }} />
          <TableWrap maxH="30vh">
            <thead><tr><Th>Größe</Th><Th right>Score 1 Tick</Th><Th right>Score 2 Ticks</Th><Th right>bestanden 60</Th><Th right>verloren 60</Th><Th right>Funded beobachtbar</Th><Th right>mit Auszahlung</Th></tr></thead>
            <tbody>{g.ladder.map((l: any) => (
              <tr key={l.size} onClick={() => patch({ es: l.size })} className={`cursor-pointer ${l.size === size ? "bg-[var(--panel-3)]" : "hover:bg-[rgba(14,33,57,0.6)]"}`}>
                <Td mono>{l.size}{l.size === g.chosen ? " ◂ gewählt" : ""}</Td><Td right mono>{num(l.score1)}</Td><Td right mono>{num(l.score2)}</Td><Td right mono>{num(l.pass60)}</Td>
                <Td right mono>{num(l.lost60)}</Td><Td right mono>{num(l.fObs)}</Td><Td right mono>{num(l.pay)}</Td>
              </tr>
            ))}</tbody>
          </TableWrap>
          <p className="mt-1 text-[11px] text-[var(--fg-faint)]">Zeile anklicken = Größe für die Kontozählung unten wählen. R0:n = n MNQ fest · R1:x = x USD Risiko je Trade.</p>
        </Panel>
      )}
      <Panel eyebrow="Kontozählung je Stichtag" title={row ? row.label : "Versuch wählen"}
        right={<Seg value={String(slip) as "1" | "2"} onChange={(v) => patch({ eslip: v === "1" ? null : v })} options={[{ value: "1", label: "1 Tick" }, { value: "2", label: "2 Ticks" }]} />}>
        {row ? <AccountCounts hash={row.hash} /> : <Empty title="Für diese Auswahl gibt es keinen Versuch" />}
      </Panel>
    </div>
  );
}

function AccountCounts({ hash }: { hash: string }) {
  const st = useAsync((s) => alphaApi.experiment(hash, s), [hash]);
  return (
    <Async state={st} what="Versuch">
      {(x) => {
        const l = x.Lucid;
        if (!l) return <Note tone="info">Dieser Versuch hat keine Lucid-Kontosimulation.</Note>;
        return (
          <div className="space-y-3">
            <p className="text-[11.5px] text-[var(--fg-faint)]">{LUCID_NAMES[l.Product] ?? l.Product} · {l.Contracts} MNQ · Hash <span className="font-mono">{x.Hash}</span> · Funded beobachtbar {l.FundedObservable}, davon mit Auszahlung {l.FundedPayout}, verloren vor Auszahlung {l.FundedLostBefore}, offen {l.FundedUndecided}</p>
            <EChart ariaLabel="Bestanden je Stichtag" height={240} option={{
              grid: { left: 44, right: 16, top: 28, bottom: 28 }, legend: { ...legendStyle, data: COUNT_VIEWS.map((v) => v) },
              tooltip: { ...CHART.tooltip, trigger: "axis", valueFormatter: (v: number) => pct(v, 1) },
              xAxis: { type: "category", data: countRows(l.Counts, "alle").map((r) => `Tag ${r.h}`), ...axisStyle, splitLine: { show: false } },
              yAxis: { type: "value", max: 100, ...axisStyle, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => `${v} %` } },
              series: COUNT_VIEWS.map((v) => ({
                name: v, type: "line", symbolSize: 6, data: countRows(l.Counts, v).map((r) => (r.c && r.c.N > 0 ? (r.c.Passed / r.c.N) * 100 : null)),
                lineStyle: { width: 1.5, color: VIEW_COLOR[v] }, itemStyle: { color: VIEW_COLOR[v] },
              })),
            }} />
            <div className="grid gap-3 2xl:grid-cols-3">
              {COUNT_VIEWS.map((v) => (
                <div key={v}>
                  <p className="eyebrow mb-1">{v === "alle" ? "alle beobachteten Starts" : v === "fair60" ? "fair60 (vollständig vergleichbar)" : "nicht überlappend (jeder 30. Tag)"}</p>
                  <TableWrap maxH="none">
                    <thead><tr><Th>Stichtag</Th><Th right>Starts</Th><Th right>bestanden</Th><Th right>verloren</Th><Th right>blockiert</Th><Th right>offen</Th><Th right>Daten fehlen</Th></tr></thead>
                    <tbody>{countRows(l.Counts, v).map(({ h, c }) => (
                      <tr key={h}><Td mono>Tag {h}</Td><Td right mono>{c?.N ?? "–"}</Td><Td right mono>{c?.Passed ?? "–"}</Td><Td right mono>{c?.Lost ?? "–"}</Td>
                        <Td right mono>{c?.Blocked ?? "–"}</Td><Td right mono>{c?.Open ?? "–"}</Td><Td right mono>{c?.NoData ?? "–"}</Td></tr>
                    ))}</tbody>
                  </TableWrap>
                </div>
              ))}
            </div>
            <p className="text-[11px] text-[var(--fg-faint)]">Bestanden in % der Starts der jeweiligen Perspektive. Starts überlappen in „alle“ und „fair60“ stark (gleiche Handelstage) – „nicht überlappend“ ist klein, aber unabhängiger.</p>
          </div>
        );
      }}
    </Async>
  );
}

// =================================================================================== 9 Funded

const HZ = ["30", "60", "90", "120"] as const;
const productOf = (model: string) => (model.includes("flexnodll") ? "FlexNoDll" : model.includes("pro") ? "Pro" : "Flex");
const familyOf = (model: string) => model.split("-")[0];
/** Kurzname für Legenden: Klammerzusatz entfällt (steht in den Tabellen). */
const shortModel = (name: string) => name.replace(/\s*\([^)]*\)\s*$/, "");

export function FundedView({ q, patch }: ViewProps) {
  const s6 = useAsync((s) => alphaApi.study("ALPHA-006", s), []);
  const slip = q.get("fslip") === "2" ? 2 : 1;
  const hz = (HZ as readonly string[]).includes(q.get("fh") ?? "") ? q.get("fh")! : "120";
  return (
    <>
      <PageHead title="Funded" sub="ALPHA-006: Monte Carlo über ganze historische Handelstage (stationärer Block-Bootstrap) für fest vorgegebene Modelle. Beschreibend – keine Auswahl, keine Freigabe." />
      <Note tone="danger" className="mb-3">
        <b>Wichtig:</b> Die Evaluationsgebühr ist NICHT abgezogen. Die Pfade sind aus der Forschungshistorie gebootstrappt – das ist optimistisch (dieselben Tage, auf denen die Regeln entstanden sind).
        1.400 USD/Monat ist nur ein Forschungsziel, keine Handelsfreigabe und keine Prognose eines Einkommens.
      </Note>
      <Async state={s6} what="ALPHA-006">
        {(d) => {
          if (!d.report) return <Note tone="warn">{d.hint ?? "ALPHA-006 hat noch keinen Bericht."}</Note>;
          const r = d.report;
          const models: any[] = (r.Sections.models ?? []).filter((m: any) => m.slip === slip);
          return (
            <div className="space-y-4">
              <Panel eyebrow="ALPHA-006 · Zusammenfassung" title={r.Verdict}>
                <ul className="list-disc space-y-1 pl-5 text-[12px] text-[var(--fg-dim)]">{r.Summary.map((x, i) => <li key={i}>{x}</li>)}</ul>
                <p className="mt-2 text-[11px] text-[var(--fg-faint)]">Pool: {num(r.Sections.poolDays)} historische Handelstage · synthetische Pfade je {num(r.Sections.syntheticBusinessDays)} Handelstage · {num(models[0]?.paths ?? 0)} Pfade je Modell</p>
              </Panel>
              <div className="flex flex-wrap items-center gap-3">
                <Seg value={String(slip) as "1" | "2"} onChange={(v) => patch({ fslip: v === "1" ? null : v })} options={[{ value: "1", label: "1 Tick" }, { value: "2", label: "2 Ticks" }]} />
                <span className="text-[11px] text-[var(--fg-faint)]">Farbe = Familie (B/R0 violett, NY POC V1 cyan) · Linienart = Produkt (Flex durchgezogen, Flex ohne DLL gestrichelt, Pro gepunktet)</span>
              </div>
              <div className="grid gap-4 xl:grid-cols-2">
                {(["passedPct", "lostPct"] as const).map((k) => (
                  <Panel key={k} eyebrow="Evaluation (ab Kauf)" title={k === "passedPct" ? "bestanden bis Tag X (%)" : "verloren bis Tag X (%)"}>
                    <EChart ariaLabel={k} height={300} option={{
                      grid: { left: 44, right: 16, top: 12, bottom: 84 }, legend: { ...legendStyle, top: undefined, right: undefined, bottom: 0, left: 0, data: models.map((m) => shortModel(m.name)) },
                      tooltip: { ...CHART.tooltip, trigger: "axis", valueFormatter: (v: number) => pct(v, 1) },
                      xAxis: { type: "category", data: HZ.map((h) => `Tag ${h}`), ...axisStyle, splitLine: { show: false } },
                      yAxis: { type: "value", ...axisStyle, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => `${v} %` } },
                      series: models.map((m) => ({ name: shortModel(m.name), type: "line", symbolSize: 6, data: HZ.map((h) => m.evaluation?.[h]?.[k] ?? null),
                        lineStyle: { width: 1.5, color: familyColor(familyOf(m.model)), type: PRODUCT_DASH[productOf(m.model)] }, itemStyle: { color: familyColor(familyOf(m.model)) } })),
                    }} />
                  </Panel>
                ))}
              </div>
              <Panel eyebrow="Evaluation" title="Bestanden / verloren je Horizont (Monte Carlo) und historisch fair60">
                <TableWrap maxH="none">
                  <thead><tr><Th>Modell</Th>{HZ.map((h) => <Th key={h} right>Tag {h} best. / verl.</Th>)}<Th right>historisch fair60</Th><Th right>erste Auszahlung P50 (Kalendertag)</Th></tr></thead>
                  <tbody>{models.map((m) => (
                    <tr key={m.model}><Td><Swatch model={m.model} />{m.name}</Td>
                      {HZ.map((h) => <Td key={h} right mono>{pct(m.evaluation?.[h]?.passedPct, 1)} / {pct(m.evaluation?.[h]?.lostPct, 1)}</Td>)}
                      <Td right mono>{m.historicalFair60Pass60} / {m.historicalFair60N}</Td><Td right mono>{num(m.firstPayoutCalDay?.p50)}</Td></tr>
                  ))}</tbody>
                </TableWrap>
              </Panel>
              <Panel eyebrow="Trader-Auszahlung (USD, Perzentile)" title={`bis Tag ${hz}`}
                right={<Seg value={hz as (typeof HZ)[number]} onChange={(v) => patch({ fh: v === "120" ? null : v })} options={HZ.map((h) => ({ value: h, label: `Tag ${h}` }))} />}>
                <TableWrap maxH="none">
                  <thead><tr><Th>Modell</Th><Th>Sicht</Th><Th right>P5</Th><Th right>P25</Th><Th right>P50</Th><Th right>P75</Th><Th right>P95</Th><Th right>Mittel</Th><Th right>&gt; 0</Th></tr></thead>
                  <tbody>{models.flatMap((m) => [["ab Kauf", m.evaluation?.[hz]?.traderPayout], ["ab Funded-Start", m.funded?.[hz]?.traderPayout]].map(([label, p]: any) => (
                    <tr key={m.model + label}><Td>{label === "ab Kauf" ? <><Swatch model={m.model} />{m.name}</> : ""}</Td><Td className="text-[var(--fg-dim)]">{label}</Td>
                      {["p5", "p25", "p50", "p75", "p95", "mean"].map((k) => <Td key={k} right mono>{num(p?.[k], 0)}</Td>)}<Td right mono>{pct(p?.pPositive, 1)}</Td></tr>
                  )))}</tbody>
                </TableWrap>
              </Panel>
              <Panel eyebrow="Funded-Monate" title="Anteil der Monate über der Schwelle (Trader-Auszahlung)">
                <TableWrap maxH="none">
                  <thead><tr><Th>Modell</Th><Th right>Monate</Th><Th right>≥ 500</Th><Th right>≥ 1.000</Th><Th right>≥ 1.400</Th><Th right>≥ 2.000</Th><Th right>Monat P50</Th><Th right>Monat P95</Th></tr></thead>
                  <tbody>{models.map((m) => (
                    <tr key={m.model}><Td><Swatch model={m.model} />{m.name}</Td><Td right mono>{num(m.fundedMonths?.n)}</Td>
                      {["500", "1000", "1400", "2000"].map((t) => <Td key={t} right mono>{pct(m.fundedMonths?.overPct?.[t], 1)}</Td>)}
                      <Td right mono>{num(m.fundedMonths?.payout?.p50, 0)}</Td><Td right mono>{num(m.fundedMonths?.payout?.p95, 0)}</Td></tr>
                  ))}</tbody>
                </TableWrap>
              </Panel>
            </div>
          );
        }}
      </Async>
    </>
  );
}

function Swatch({ model }: { model: string }) {
  const dash = PRODUCT_DASH[productOf(model)];
  return <span aria-hidden className="mr-1.5 inline-block w-4 align-middle" style={{ borderTop: `2px ${dash} ${familyColor(familyOf(model))}` }} />;
}

// =================================================================================== 10 Trade Explorer

export function TradesView({ q, patch }: ViewProps) {
  const hash = q.get("hash");
  const [text, setText] = useState(hash ?? "");
  return (
    <>
      <PageHead title="Trade Explorer" sub="Alle Trades eines Versuchs aus der Registry (vollständiges Ergebnis). Je Trade führt ein Link ins bestehende Replay (Backtesting → Replay) für Tag und Session." />
      <form className="mb-3 flex flex-wrap items-end gap-2" onSubmit={(e) => { e.preventDefault(); patch({ hash: text.trim() || null }); }}>
        <Field label="Versuchs-Hash (20 Zeichen)"><TextInput ariaLabel="Versuchs-Hash" value={text} onChange={setText} placeholder="z. B. 5260a8fb8353c46bfc86" className="w-72 font-mono" /></Field>
        <button className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] text-[var(--cyan)]">anzeigen</button>
      </form>
      {hash ? <TradeExplorer key={hash} hash={hash} q={q} patch={patch} /> : <TopPicks onPick={(h) => { setText(h); patch({ hash: h }); }} />}
    </>
  );
}

function TopPicks({ onPick }: { onPick: (h: string) => void }) {
  const st = useAsync((s) => alphaApi.experiments("contracts=1&slip=1&minTrades=30&sort=net&desc=true&pageSize=12&lucid=none", s), []);
  return (
    <Panel eyebrow="Schnellwahl" title="Versuche mit 1 MNQ ohne Kontosimulation, nach Netto (nur zum Öffnen – keine Empfehlung)">
      <Async state={st} what="Versuche">
        {(d) => d.rows.length === 0 ? <Empty title="Keine Versuche in der Registry">{d.hint}</Empty> : (
          <TableWrap maxH="none">
            <thead><tr><Th>Konfiguration</Th><Th>Studie</Th><Th right>Trades</Th><Th right>Netto</Th><Th /></tr></thead>
            <tbody>{d.rows.map((r) => (
              <tr key={r.hash} className="hover:bg-[rgba(14,33,57,0.6)]"><Td>{r.label}<div className="font-mono text-[10px] text-[var(--fg-faint)]">{r.hash}</div></Td><Td mono>{r.study}</Td>
                <Td right mono>{num(r.trades)}</Td><Td right mono><Signed v={r.net}>{num(r.net, 0)}</Signed></Td>
                <Td><button className="text-[12px] text-[var(--cyan)] hover:underline" onClick={() => onPick(r.hash)}>öffnen →</button></Td></tr>
            ))}</tbody>
          </TableWrap>
        )}
      </Async>
    </Panel>
  );
}

const EXIT_NAMES: Record<string, string> = { StopLoss: "Stop", TakeProfit: "Ziel", SessionClose: "Session-Ende", TimeExit: "Zeitlimit", BreakEven: "Break-even", TrailingStop: "Nachzieh-Stop", EndOfData: "Datenende", OppositeSignal: "Gegensignal" };

function TradeExplorer({ hash, q, patch }: { hash: string; q: URLSearchParams; patch: Patch }) {
  const st = useAsync((s) => alphaApi.experiment(hash, s), [hash]);
  const f = { sess: q.get("tsess") ?? "", kind: q.get("tkind") ?? "", dir: q.get("tdir") ?? "", reason: q.get("treason") ?? "", out: q.get("tout") ?? "", day: q.get("tday") ?? "" };
  return (
    <Async state={st} what="Versuch">
      {(x: AlphaResult) => {
        const kinds = [...new Set(x.Trades.map((t) => t.Kind))];
        const reasons = [...new Set(x.Trades.map((t) => t.ExitReason))];
        const rows = x.Trades.filter((t) => (!f.sess || t.Session === f.sess) && (!f.kind || t.Kind === f.kind) && (!f.dir || (f.dir === "long") === t.Long)
          && (!f.reason || t.ExitReason === f.reason) && (!f.out || (f.out === "win" ? t.Net > 0 : t.Net <= 0)) && (!f.day || t.Day.includes(f.day)));
        let cum = 0;
        const curve = x.Trades.map((t) => { cum += t.Net; return [t.ExitUtc, Math.round(cum * 100) / 100] as [string, number]; });
        const months = Object.entries(x.Months ?? {}).sort(([a], [b]) => a.localeCompare(b));
        const maxM = Math.max(1, ...months.map(([, v]) => Math.abs(v)));
        const sumNet = rows.reduce((a, t) => a + t.Net, 0);
        return (
          <div className="space-y-4">
            <Panel eyebrow={`Versuch ${x.Hash}`} title={x.Label}>
              <div className="grid grid-cols-2 gap-3 md:grid-cols-4 xl:grid-cols-8">
                <Kpi label="Trades" value={num(x.Stats.Trades)} sub={`${num(x.Stats.TradeDays)} Handelstage`} />
                <Kpi label="Netto" value={num(x.Stats.Net, 0)} tone={x.Stats.Net > 0 ? "ok" : "bad"} sub="USD nach Kosten" />
                <Kpi label="PF" value={num(x.Stats.ProfitFactor, 2)} />
                <Kpi label="Trefferquote" value={pct(x.Stats.WinRate, 1)} />
                <Kpi label="Max. DD" value={num(x.Stats.MaxDrawdown, 0)} sub="USD" />
                <Kpi label="Ø R" value={num(x.Stats.AvgRMultiple, 2)} />
                <Kpi label="ohne beste 5" value={num(x.Robust.NetNoBest5, 0)} tone={x.Robust.NetNoBest5 > 0 ? "ok" : "bad"} />
                <Kpi label="pos. Monate" value={`${x.Robust.PositiveMonths} / ${x.Robust.Months}`} />
              </div>
              <p className="mt-2 text-[11px] text-[var(--fg-faint)]">Gebühren {usd(x.Stats.Fees, 2)} · mehrdeutige Kerzen {x.Stats.Ambiguous} (Stop vor Ziel gewertet) · Signale {x.Candidates}, simuliert {x.Simulated}
                {Object.keys(x.Blocks ?? {}).length > 0 ? ` · blockiert: ${Object.entries(x.Blocks).map(([k, v]) => `${k} ${v}`).join(", ")}` : ""}</p>
            </Panel>
            <div className="grid gap-4 xl:grid-cols-[2fr_1fr]">
              <Panel eyebrow="Kumuliertes Netto" title="Alle Trades in zeitlicher Folge (USD)">
                <EChart ariaLabel="Kumuliertes Netto" height={230} option={{
                  grid: { left: 56, right: 12, top: 10, bottom: 24 }, tooltip: { ...CHART.tooltip, trigger: "axis", valueFormatter: (v: number) => usd(v, 2) },
                  xAxis: { type: "time", ...axisStyle, splitLine: { show: false }, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => { const d = new Date(v); return `${String(d.getUTCDate()).padStart(2, "0")}.${String(d.getUTCMonth() + 1).padStart(2, "0")}.`; } } },
                  yAxis: { type: "value", ...axisStyle, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => num(v) } },
                  series: [{ type: "line", step: "end", symbol: "none", data: curve, lineStyle: { width: 1.5, color: CAT[0] }, areaStyle: { color: "rgba(26,163,220,0.08)" } }],
                }} />
              </Panel>
              <Panel eyebrow="Monate" title="Netto je Monat (USD)">
                <EChart ariaLabel="Netto je Monat" height={230} option={{
                  grid: { left: 52, right: 8, top: 10, bottom: 24 }, tooltip: { ...CHART.tooltip, trigger: "axis", axisPointer: { type: "shadow" }, valueFormatter: (v: number) => usd(v, 2) },
                  xAxis: { type: "category", data: months.map(([m]) => `${m.slice(5)}/${m.slice(2, 4)}`), ...axisStyle, splitLine: { show: false } },
                  yAxis: { type: "value", ...axisStyle, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => num(v) } },
                  series: [{ type: "bar", barMaxWidth: 18, data: months.map(([, v]) => ({ value: v, itemStyle: { color: v >= 0 ? divergingColor(maxM, maxM) : divergingColor(-maxM, maxM), borderRadius: v >= 0 ? [4, 4, 0, 0] : [0, 0, 4, 4] } })) }],
                }} />
              </Panel>
            </div>
            <Panel eyebrow="Trades" title={`${rows.length} von ${x.Trades.length} Trades · Summe ${usd(sumNet, 2, true)}`}>
              <div className="mb-2 flex flex-wrap items-end gap-2">
                <Field label="Session"><Select ariaLabel="Session" value={f.sess} onChange={(v) => patch({ tsess: v || null })} options={[{ value: "", label: "alle" }, { value: "London", label: "London" }, { value: "NewYork", label: "New York" }]} /></Field>
                <Field label="Setup"><Select ariaLabel="Setup" value={f.kind} onChange={(v) => patch({ tkind: v || null })} options={[{ value: "", label: "alle" }, ...kinds.map((k) => ({ value: k, label: k }))]} /></Field>
                <Field label="Richtung"><Select ariaLabel="Richtung" value={f.dir} onChange={(v) => patch({ tdir: v || null })} options={[{ value: "", label: "Long + Short" }, { value: "long", label: "Long" }, { value: "short", label: "Short" }]} /></Field>
                <Field label="Ausstieg"><Select ariaLabel="Ausstieg" value={f.reason} onChange={(v) => patch({ treason: v || null })} options={[{ value: "", label: "alle" }, ...reasons.map((k) => ({ value: k, label: EXIT_NAMES[k] ?? k }))]} /></Field>
                <Field label="Ergebnis"><Select ariaLabel="Ergebnis" value={f.out} onChange={(v) => patch({ tout: v || null })} options={[{ value: "", label: "alle" }, { value: "win", label: "Gewinner" }, { value: "loss", label: "Verlierer/±0" }]} /></Field>
                <Field label="Tag enthält (JJJJ-MM)"><TextInput ariaLabel="Tag" value={f.day} onChange={(v) => patch({ tday: v || null })} placeholder="2026-07" className="w-28" /></Field>
              </div>
              <TableWrap maxH="60vh">
                <thead><tr><Th right>#</Th><Th>Tag</Th><Th>Session</Th><Th>Setup</Th><Th>Richtung</Th><Th right>Einstieg (UTC)</Th><Th right>Ausstieg (UTC)</Th><Th right>Einstieg</Th><Th right>Stop</Th>
                  <Th right>Ziel</Th><Th right>Ausstieg</Th><Th>Grund</Th><Th right>Netto</Th><Th right>R</Th><Th right>MFE</Th><Th right>MAE</Th><Th>Replay</Th></tr></thead>
                <tbody>{rows.map((t, i) => {
                  const risk = Math.abs(t.Entry - t.Stop);
                  const r = t.RPoints > 0 ? ((t.Long ? t.Exit - t.Entry : t.Entry - t.Exit) / t.RPoints) : risk > 0 ? (t.Long ? t.Exit - t.Entry : t.Entry - t.Exit) / risk : null;
                  return (
                    <tr key={`${t.SignalId}-${i}`} className="hover:bg-[rgba(14,33,57,0.6)]">
                      <Td right mono className="text-[var(--fg-faint)]">{t.SignalId}</Td><Td mono>{deDate(t.Day)}</Td><Td className="whitespace-nowrap">{t.Session === "NewYork" ? "New York" : t.Session}</Td><Td>{t.Kind}</Td>
                      <Td>{t.Long ? "Long" : "Short"}</Td><Td right mono>{utcTime(t.EntryUtc)}</Td><Td right mono>{utcTime(t.ExitUtc)}</Td><Td right mono>{num(t.Entry, 2)}</Td><Td right mono>{num(t.Stop, 2)}</Td>
                      <Td right mono>{num(t.Target, 2)}</Td><Td right mono>{num(t.Exit, 2)}</Td><Td className="whitespace-nowrap">{EXIT_NAMES[t.ExitReason] ?? t.ExitReason}{t.Ambiguous ? " ⚠" : ""}</Td>
                      <Td right mono><Signed v={t.Net}>{num(t.Net, 2)}</Signed></Td><Td right mono>{num(r, 2)}</Td><Td right mono>{num(t.Mfe, 2)}</Td><Td right mono>{num(t.Mae, 2)}</Td>
                      <Td><Link to={replayLinkFor(t.Day, t.Session)} className="whitespace-nowrap text-[12px] text-[var(--cyan)] hover:underline" title="Öffnet Backtesting → Replay für diesen Tag und diese Session (1m). Der Alpha-Trade selbst wird dort nicht eingezeichnet.">Tag ansehen →</Link></Td>
                    </tr>
                  );
                })}</tbody>
              </TableWrap>
              <p className="mt-2 text-[11px] text-[var(--fg-faint)]">Preise in Indexpunkten, MFE/MAE in Punkten, R = Ergebnis je Kontrakt in Vielfachen des Anfangsrisikos (|Einstieg − Stop|). „Tag ansehen“ öffnet das bestehende Replay (Backtesting → Replay) für Tag + Session;
                dort laufen die aufgenommenen Kerzen – Einstieg und Ausstieg dieses Alpha-Versuchs werden nicht eingezeichnet (Uhrzeiten oben in UTC).</p>
            </Panel>
          </div>
        );
      }}
    </Async>
  );
}
