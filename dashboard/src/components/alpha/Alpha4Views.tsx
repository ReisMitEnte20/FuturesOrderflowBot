// PROJECT ALPHA IV – Research Lab (nur lesen). Command Center, Leaderboard, Geld (Lucid-Varianten), Paper Library, Friedhof.
// Datenquelle: F:\FOB-Alpha\alpha4\dashboard\*.json über /api/alpha/alpha4/*. Keine Orders, keine Steuerung, kein Fake-Grün.
import { useEffect, useMemo, useState } from "react";
import type { Go, Patch } from "@/pages/AlphaLab";
import { alphaApi } from "@/lib/alphaApi";
import { num, pct, usd } from "@/lib/alphaFormat";
import {
  accessLabel, authorsShort, binSeries, combos, familyText, HORIZONS, pickMoney, per100, PRODUCTS, statusLabel, statusTone,
  type MoneyRow,
} from "@/lib/alpha4Format";
import {
  Async, CHART, EChart, Empty, Field, KV, Kpi, Note, PageHead, Pager, Panel, Seg, Select, Signed, Tag, Td, Th, TableWrap, TextInput,
  axisStyle, useAsync,
} from "./AlphaUi";

interface ViewProps { q: URLSearchParams; patch: Patch; go: Go }
type Row = Record<string, unknown>;

const s = (v: unknown): string => (v == null ? "" : String(v));
const n = (v: unknown): number | null => (typeof v === "number" && Number.isFinite(v) ? v : null);

function StatusTag({ status }: { status: unknown }) {
  const st = s(status) || null;
  return <Tag tone={statusTone(st)} title={st ?? undefined}>{statusLabel(st)}</Tag>;
}

function Missing({ hint }: { hint: string | null }) {
  return (
    <Empty title="Noch keine ALPHA-IV-Daten exportiert">
      {hint ?? "research/alpha4/export/dashboard_export.py ausführen (schreibt nach F:\\FOB-Alpha\\alpha4\\dashboard)."}
    </Empty>
  );
}

const SCOPE_NOTE = (
  <Note tone="info">
    Reine Forschungsansicht. Datenklassen: A echt/live · B echte Historie · C abgeleitet · D frei/proxy (QQQ/NDX) · E Literatur/Metadaten · F synthetisch/generiert.
    Daten ab Handelstag 14.12.2026 sind für Forward-Prüfung reserviert und fließen nicht in Suche/Optimierung ein.
  </Note>
);

// ---------------------------------------------------------------- Command Center

interface Summary {
  generated_utc?: string; reference?: string; strongest_new?: string; papers_found?: number; abstracts_read?: number; fulltexts_read?: number;
  mechanisms?: number | null; registry?: { configs?: number; by_stage?: Record<string, number>; hypotheses?: number; sealed_openings?: { h: string; at: string }[] };
  data?: { datasets?: number; by_class?: Record<string, number> }; tickdb?: { days?: number; by_status?: Record<string, number> };
  strategies_implemented?: number; rejected_alpha4?: number; robust_candidates?: number; pending_ticks?: string;
}

export function Alpha4Command({ go }: ViewProps) {
  const st = useAsync((sig) => alphaApi.alpha4<Summary>("summary", sig), []);
  return (
    <div className="space-y-4" data-testid="a4-command">
      <PageHead title="ALPHA IV · Command Center" sub="Autonomes Quant-Research für MNQ – unabhängig von P0, mit negativem Ergebnis als zulässigem Ausgang." />
      <Async state={st} what="ALPHA IV">
        {(sec) => {
          if (!sec.exists || !sec.data) return <Missing hint={sec.hint} />;
          const d = sec.data;
          const robust = d.robust_candidates ?? 0;
          const classes = d.data?.by_class ?? {};
          return (
            <>
              <Note tone={robust > 0 ? "ok" : "warn"}>
                <b>Stärkster neuer Kandidat:</b> {d.strongest_new ?? "–"}. Referenz bleibt {d.reference ?? "P0"}.
              </Note>
              <div className="grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-6">
                <Kpi label="Robuste Kandidaten" value={num(robust)} tone={robust > 0 ? "ok" : "neutral"} sub="nach Validierung + Versiegelung" />
                <Kpi label="Verworfen (ALPHA IV)" value={num(d.rejected_alpha4)} tone={d.rejected_alpha4 ? "bad" : "neutral"} sub="mit Begründung im Friedhof" />
                <Kpi label="Strategien implementiert" value={num(d.strategies_implemented)} />
                <Kpi label="Konfigurationen" value={num(d.registry?.configs)} sub={`${num(d.registry?.hypotheses)} Hypothesen`} />
                <Kpi label="Versiegelt geöffnet" value={num(d.registry?.sealed_openings?.length ?? 0)} sub={(d.registry?.sealed_openings ?? []).map((o) => o.h).join(", ") || "keine"} />
                <Kpi label="Tickdaten (TickDB)" value={num(d.tickdb?.days)} sub={Object.entries(d.tickdb?.by_status ?? {}).map(([k, v]) => `${k} ${v}`).join(" · ") || "keine"} tone="neutral" />
              </div>
              <div className="grid gap-4 lg:grid-cols-2">
                <Panel eyebrow="Literatur" title="Zugriffstiefe – gefunden ≠ gelesen">
                  <KV rows={[
                    ["Titel gefunden", num(d.papers_found)],
                    ["Abstracts gelesen", num(d.abstracts_read)],
                    ["Volltexte gelesen", num(d.fulltexts_read)],
                    ["Mechanismen extrahiert", d.mechanisms == null ? <span className="text-[var(--fg-faint)]">noch nicht ausgewertet</span> : num(d.mechanisms)],
                  ]} />
                  <button onClick={() => go("a4papers")} className="mt-3 text-[11.5px] text-[var(--cyan)] hover:underline">Paper Library öffnen ›</button>
                </Panel>
                <Panel eyebrow="Daten" title={`${num(d.data?.datasets)} Datensätze nach Klasse`}>
                  <div className="flex flex-wrap gap-2">
                    {["A", "B", "C", "D", "E", "F"].map((c) => (
                      <Tag key={c} tone={classes[c] ? "info" : "neutral"}>Klasse {c}: {num(classes[c] ?? 0)}</Tag>
                    ))}
                  </div>
                  <p className="mt-3 text-[11.5px] text-[var(--fg-faint)]">{d.pending_ticks}</p>
                </Panel>
                <Panel eyebrow="Experimente" title="Registry nach Stufe">
                  <KV rows={Object.entries(d.registry?.by_stage ?? {}).map(([k, v]) => [k, num(v)] as [string, string])} />
                </Panel>
                <Panel eyebrow="Navigation" title="Weiter">
                  <div className="flex flex-wrap gap-2">
                    <button onClick={() => go("a4board")} className="rounded-md border border-[var(--line-2)] px-2.5 py-1 text-[11.5px] text-[var(--fg)] hover:border-[var(--cyan)]">Leaderboard</button>
                    <button onClick={() => go("a4money")} className="rounded-md border border-[var(--line-2)] px-2.5 py-1 text-[11.5px] text-[var(--fg)] hover:border-[var(--cyan)]">Geld / Lucid</button>
                    <button onClick={() => go("a4graveyard")} className="rounded-md border border-[var(--line-2)] px-2.5 py-1 text-[11.5px] text-[var(--fg)] hover:border-[var(--cyan)]">Friedhof</button>
                  </div>
                  <p className="mt-3 font-mono text-[11px] text-[var(--fg-faint)]">Export: {d.generated_utc ?? "–"}</p>
                </Panel>
              </div>
              {SCOPE_NOTE}
            </>
          );
        }}
      </Async>
    </div>
  );
}

// ---------------------------------------------------------------- Leaderboard

export function Alpha4Board(_: ViewProps) {
  const st = useAsync((sig) => alphaApi.alpha4<{ rows: Row[] }>("board", sig), []);
  return (
    <div className="space-y-4" data-testid="a4-board">
      <PageHead title="ALPHA IV · Leaderboard" sub="Referenz P0/P1 neben neuen Kandidaten. Sortiert nach Status, nicht nach Rendite – ein hoher Netto-Wert ohne Robustheit ist kein Kandidat." />
      <Async state={st} what="Leaderboard">
        {(sec) => {
          const rows = sec.data?.rows ?? [];
          if (!sec.exists || !rows.length) return <Missing hint={sec.hint} />;
          return (
            <>
              <TableWrap maxH="70vh">
                <thead><tr>
                  <Th>ID</Th><Th>Name / Mechanismus</Th><Th>Klasse</Th><Th>Status</Th><Th right>Trades</Th><Th right>Netto 2 Ticks</Th>
                  <Th right title="Bestanden bis Tag 30 / 60 (Starts)">Pass 30 / 60</Th><Th right>FAILED 60</Th><Th>Anmerkung</Th>
                </tr></thead>
                <tbody>
                  {rows.map((r) => {
                    const net = n(r.net_2t) ?? n(r.net_2t_sealed);
                    const trades = n(r.trades) ?? n(r.trades_sealed) ?? n(r.trades_val);
                    return (
                      <tr key={s(r.id)} data-testid={`a4-board-${s(r.id)}`}>
                        <Td mono>{s(r.id)}</Td>
                        <Td><div className="text-[var(--fg)]">{s(r.name)}</div>{r.mechanism ? <div className="text-[11px] text-[var(--fg-faint)]">{s(r.mechanism)}</div> : null}</Td>
                        <Td mono>{s(r.data_class) || "–"}</Td>
                        <Td><StatusTag status={r.status} /></Td>
                        <Td right>{num(trades)}</Td>
                        <Td right><Signed v={net}>{usd(net, 0, true)}</Signed>{r.net_2t_sealed != null ? <div className="text-[10px] text-[var(--fg-faint)]">versiegelt, 1 MNQ</div> : null}</Td>
                        <Td right mono>{s(r.pass30) || "–"} / {s(r.pass60) || "–"}</Td>
                        <Td right>{num(n(r.failed60))}</Td>
                        <Td className="max-w-[420px] text-[11.5px] text-[var(--fg-dim)]">{s(r.note ?? r.reason) || "–"}</Td>
                      </tr>
                    );
                  })}
                </tbody>
              </TableWrap>
              <Note tone="warn">P0/P1 beruhen auf 2026-Sessions (Klasse B/F, generierte Ticks), die intensiv beforscht wurden – es gibt dafür keinen Holdout. Pass-Quoten sind deshalb optimistisch.</Note>
              {SCOPE_NOTE}
            </>
          );
        }}
      </Async>
    </div>
  );
}

// ---------------------------------------------------------------- Geld

interface MoneyData { note?: string; not_modelable?: Record<string, string>; rows: MoneyRow[] }
const FEES = ["0", "50", "100", "150", "200", "250"];

export function Alpha4Money({ q, patch }: ViewProps) {
  const st = useAsync((sig) => alphaApi.alpha4<MoneyData>("money", sig), []);
  const product = q.get("prod") ?? "Flex_total";
  const slip = Number(q.get("slip") ?? "1");
  const horizon = Number(q.get("h") ?? "120");
  const fee = q.get("fee") ?? "150";
  return (
    <div className="space-y-4" data-testid="a4-money">
      <PageHead title="ALPHA IV · Geld (Evaluation → Funded → Auszahlung)" sub="Pro Startdatum simuliert, mit Lucid-Regelvarianten. Alle Werte je Konto in USD vor Steuern; Gebühr der Evaluation als hypothetische Sensitivität." />
      <Async state={st} what="Geldsimulation">
        {(sec) => {
          const data = sec.data;
          if (!sec.exists || !data?.rows?.length) return <Missing hint={sec.hint} />;
          const all = combos(data.rows);
          const combo = q.get("combo") && all.includes(q.get("combo")!) ? q.get("combo")! : all.includes("EVAL P0x3->FUNDED P0x3") ? "EVAL P0x3->FUNDED P0x3" : all[0];
          const row = pickMoney(data.rows, product, slip, horizon, combo);
          return (
            <>
              <div className="panel flex flex-wrap items-end gap-3 px-4 py-3">
                <Field label="Produkt / Regelvariante" className="w-full min-w-0 sm:w-auto"><Select ariaLabel="Produkt" value={product} onChange={(v) => patch({ prod: v })} options={PRODUCTS} className="w-full sm:w-auto sm:min-w-[260px]" /></Field>
                <Field label="Kombination" className="w-full min-w-0 sm:w-auto"><Select ariaLabel="Kombination" value={combo} onChange={(v) => patch({ combo: v })} options={all.map((c) => ({ value: c, label: c.replace("->", " → ") }))} className="w-full sm:w-auto" /></Field>
                <Field label="Slippage je Seite"><Seg value={String(slip)} onChange={(v) => patch({ slip: v })} options={[{ value: "1", label: "1 Tick" }, { value: "2", label: "2 Ticks" }, { value: "3", label: "3 Ticks" }]} /></Field>
                <Field label="Horizont ab Kauf"><Seg value={String(horizon)} onChange={(v) => patch({ h: v })} options={HORIZONS.map((h) => ({ value: String(h), label: `${h} T` }))} /></Field>
                <Field label="Hypoth. Eval-Gebühr" className="max-w-full"><div className="max-w-full overflow-x-auto"><Seg value={fee} onChange={(v) => patch({ fee: v })} options={FEES.map((f) => ({ value: f, label: `$${f}` }))} /></div></Field>
              </div>
              {!row ? <Empty title="Für diese Auswahl gibt es keine Zeile" /> : <MoneyDetail row={row} fee={fee} />}
              <Panel eyebrow="Nicht modellierbar" title="Längere Horizonte">
                <KV rows={Object.entries(data.not_modelable ?? {}).map(([k, v]) => [`${k} Tage`, v] as [string, string])} />
              </Panel>
              {data.note && <details className="panel px-4 py-3 text-[11.5px] text-[var(--fg-dim)]"><summary className="cursor-pointer text-[var(--fg)]">Methodik</summary><pre className="mt-2 whitespace-pre-wrap font-mono text-[11px]">{data.note}</pre></details>}
            </>
          );
        }}
      </Async>
    </div>
  );
}

function MoneyDetail({ row, fee }: { row: MoneyRow; fee: string }) {
  const paid = row.n - row.no_payout;
  const net = row.net_after_fee?.[fee] ?? null;
  const neg = row.neg_share?.[fee];
  const bins = binSeries(row.monthly_A?.bins);
  const option = useMemo(() => ({
    grid: { left: 44, right: 12, top: 16, bottom: 40 },
    tooltip: { ...CHART.tooltip, trigger: "axis", axisPointer: { type: "shadow" }, valueFormatter: (v: number) => `${num(v)} Monate` },
    xAxis: { type: "category", data: bins.map((b) => b.label), ...axisStyle, splitLine: { show: false }, name: "USD je Monat", nameLocation: "middle", nameGap: 26, nameTextStyle: { color: CHART.axis, fontSize: 10 } },
    yAxis: { type: "value", ...axisStyle, minInterval: 1 },
    series: [{ type: "bar", data: bins.map((b) => b.count), barMaxWidth: 28, itemStyle: { color: "#22b8f0", borderRadius: [4, 4, 0, 0] } }],
  }), [bins]);
  const small = row.n < 30;
  return (
    <>
      {small && <Note tone="warn">Nur {row.n} Startfenster – Prozentangaben sind grob.</Note>}
      <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
        <Kpi label="Evaluation bestanden" value={per100(row.passed, row.n)} sub={`${num(row.passed)} von ${num(row.n)} Starts · ${num(row.distinct_pass_days)} verschiedene Pass-Tage`} tone="neutral" />
        <Kpi label="Mind. eine Auszahlung" value={per100(paid, row.n)} sub={`${num(paid)} von ${num(row.n)} · ${num(row.distinct_payout_days)} verschiedene Auszahl-Tage`} tone="neutral" />
        <Kpi label="Funded verloren" value={per100(row.funded_failed, row.n)} sub={`${num(row.funded_failed)} von ${num(row.n)}`} tone={row.funded_failed ? "bad" : "neutral"} />
        <Kpi label={`Netto nach $${fee} Gebühr (Mittel)`} value={<Signed v={net}>{usd(net, 0, true)}</Signed>} sub={neg == null ? "–" : `${pct(neg, 0, true)} der Pfade negativ`} />
      </div>
      <div className="grid gap-4 lg:grid-cols-2">
        <Panel eyebrow={`Auszahlungen bis Tag ${row.horizon}`} title="Verteilung je Konto (vor Gebühr)">
          {row.cash ? (
            <KV rows={[
              ["Median", usd(row.cash.median)], ["Mittelwert", usd(row.cash.mean)],
              ["5 % / 25 %", `${usd(row.cash.p5)} / ${usd(row.cash.p25)}`], ["75 % / 95 %", `${usd(row.cash.p75)} / ${usd(row.cash.p95)}`],
              ["Erste Auszahlung (Median)", row.first_payout ? usd(row.first_payout.median) : "keine"],
            ]} />
          ) : <Empty title="Keine Verteilung" />}
          <p className="mt-2 text-[11px] text-[var(--fg-faint)]">Median = typischer Start; Mittelwert wird von wenigen guten Pfaden getragen.</p>
        </Panel>
        <Panel eyebrow="Monate ab Kauf (Perspektive A)" title={`Auszahlung je Monat · ${num(row.monthly_A?.cells)} Konto-Monate`}>
          <EChart option={option} height={220} ariaLabel="Häufigkeit der Monats-Auszahlungen nach Betragsklasse, Nullmonate eingeschlossen" />
          <p className="mt-1 text-[11px] text-[var(--fg-faint)]">Nullmonate sind enthalten. Median-Monat: {usd(row.monthly_A?.median_month)} · ab Funded-Start (C): {usd(row.monthly_C?.median_month)} bei {num(row.monthly_C?.n_paths)} Pfaden.</p>
        </Panel>
      </div>
      <Panel eyebrow="Sensitivität" title="Hypothetische Evaluationsgebühr (Preise offiziell nicht einsehbar)">
        <TableWrap maxH="40vh">
          <thead><tr><Th>Gebühr</Th><Th right>Netto Mittel je Konto</Th><Th right>Anteil negativ</Th></tr></thead>
          <tbody>
            {FEES.map((f) => (
              <tr key={f} className={f === fee ? "bg-[var(--panel-2)]" : undefined}>
                <Td mono>${f}</Td>
                <Td right><Signed v={row.net_after_fee?.[f] ?? null}>{usd(row.net_after_fee?.[f] ?? null, 0, true)}</Signed></Td>
                <Td right>{row.neg_share?.[f] == null ? "–" : pct(row.neg_share[f], 0, true)}</Td>
              </tr>
            ))}
          </tbody>
        </TableWrap>
      </Panel>
    </>
  );
}

// ---------------------------------------------------------------- Paper Library

export function Alpha4Papers({ q, patch }: ViewProps) {
  const text = q.get("pq") ?? "";
  const [draft, setDraft] = useState(text);
  useEffect(() => setDraft(text), [text]);
  useEffect(() => {
    if (draft === text) return;
    const t = setTimeout(() => patch({ pq: draft || null, pp: null }), 350);
    return () => clearTimeout(t);
  }, [draft, text, patch]);
  const reviewed = q.get("rev") ?? "";
  const minAccess = q.get("acc") ?? "";
  const sort = q.get("sort") ?? "relevance";
  const page = Math.max(1, Number(q.get("pp") ?? "1") || 1);
  const query = useMemo(() => {
    const p = new URLSearchParams({ page: String(page), pageSize: "50", sort });
    if (text) p.set("q", text);
    if (reviewed) p.set("reviewed", reviewed);
    if (minAccess) p.set("minAccess", minAccess);
    return p.toString();
  }, [text, reviewed, minAccess, sort, page]);
  const st = useAsync((sig) => alphaApi.alpha4Papers(query, sig), [query]);
  return (
    <div className="space-y-4" data-testid="a4-papers">
      <PageHead title="ALPHA IV · Paper Library" sub="Gefundene Titel sind nicht gelesen. Die Zugriffstiefe sagt, was tatsächlich gelesen bzw. umgesetzt wurde. Keine Volltexte gespeichert." />
      <div className="panel flex flex-wrap items-end gap-3 px-4 py-3">
        <Field label="Suche (Titel, Autoren, Mechanismus)"><TextInput ariaLabel="Paper-Suche" value={draft} onChange={setDraft} placeholder="z. B. overnight, momentum" className="w-64" /></Field>
        <Field label="Gesichtet">
          <Select ariaLabel="Gesichtet" value={reviewed} onChange={(v) => patch({ rev: v || null, pp: null })} options={[{ value: "", label: "alle" }, { value: "true", label: "nur gesichtet" }, { value: "false", label: "nur ungesichtet" }]} />
        </Field>
        <Field label="Mindest-Zugriffstiefe">
          <Select ariaLabel="Zugriffstiefe" value={minAccess} onChange={(v) => patch({ acc: v || null, pp: null })}
            options={[{ value: "", label: "alle" }, ...[2, 3, 4, 5, 6, 7, 8].map((a) => ({ value: String(a), label: `≥ ${a} ${accessLabel(a)}` }))]} />
        </Field>
        <Field label="Sortierung">
          <Seg value={sort} onChange={(v) => patch({ sort: v === "relevance" ? null : v, pp: null })} options={[{ value: "relevance", label: "Relevanz" }, { value: "year", label: "Jahr" }, { value: "access", label: "Tiefe" }]} />
        </Field>
      </div>
      <Async state={st} what="Literatur">
        {(pg) => {
          if (!pg.exists) return <Missing hint={pg.hint} />;
          return (
            <>
              {pg.levels && (
                <div className="flex flex-wrap gap-2">
                  {Object.entries(pg.levels).filter(([, v]) => v > 0).map(([k, v]) => (
                    <Tag key={k} tone={Number(k) >= 4 ? "info" : "neutral"}>{k} · {accessLabel(Number(k))}: {num(v)}</Tag>
                  ))}
                </div>
              )}
              {pg.rows.length === 0 ? <Empty title="Keine Treffer für diese Filter" /> : (
                <TableWrap maxH="62vh">
                  <thead><tr><Th>Titel</Th><Th>Autoren</Th><Th right>Jahr</Th><Th>Tiefe</Th><Th>Mechanismus / Befund</Th><Th>MNQ-Relevanz</Th></tr></thead>
                  <tbody>
                    {pg.rows.map((r, i) => {
                      const doi = s(r.id).startsWith("10.") ? `https://doi.org/${s(r.id)}` : s(r.url);
                      return (
                        <tr key={`${s(r.id)}-${i}`}>
                          <Td className="max-w-[380px]">
                            {doi ? <a href={doi} target="_blank" rel="noreferrer noopener" className="text-[var(--fg)] hover:text-[var(--cyan)] hover:underline">{s(r.title)}</a> : <span className="text-[var(--fg)]">{s(r.title)}</span>}
                            {familyText(r.family) && <div className="text-[10.5px] text-[var(--fg-faint)]">{familyText(r.family)}</div>}
                          </Td>
                          <Td className="text-[11.5px] text-[var(--fg-dim)]">{authorsShort(r.authors)}</Td>
                          <Td right>{s(r.year) || "–"}</Td>
                          <Td><Tag tone={(n(r.access) ?? 0) >= 4 ? "info" : "neutral"}>{accessLabel(n(r.access))}</Tag></Td>
                          <Td className="max-w-[420px] text-[11.5px] text-[var(--fg-dim)]">
                            {r.mechanism ? <div className="text-[var(--fg)]">{s(r.mechanism)}</div> : null}
                            {r.summary ? <div>{s(r.summary)}</div> : null}
                            {!r.mechanism && !r.summary ? "–" : null}
                          </Td>
                          <Td className="text-[11.5px]">{s(r.mnq) || "–"}{r.status ? <div className="text-[10.5px] text-[var(--fg-faint)]">{s(r.status)}</div> : null}</Td>
                        </tr>
                      );
                    })}
                  </tbody>
                </TableWrap>
              )}
              <Pager page={pg.page} pageSize={pg.pageSize} total={pg.total} onPage={(p) => patch({ pp: p <= 1 ? null : String(p) })} />
            </>
          );
        }}
      </Async>
    </div>
  );
}

// ---------------------------------------------------------------- Friedhof

export function Alpha4Graveyard({ q, patch }: ViewProps) {
  const st = useAsync((sig) => alphaApi.alpha4<{ rows: Row[] }>("graveyard", sig), []);
  const src = q.get("src") ?? "all";
  return (
    <div className="space-y-4" data-testid="a4-graveyard">
      <PageHead title="ALPHA IV · Friedhof" sub="Alles, was verworfen wurde – aus ALPHA IV und aus früheren Projektphasen – mit Grund. Verhindert, dass dieselbe Idee unbemerkt erneut optimiert wird." />
      <Async state={st} what="Friedhof">
        {(sec) => {
          const rows = sec.data?.rows ?? [];
          if (!sec.exists || !rows.length) return <Missing hint={sec.hint} />;
          const isA4 = (r: Row) => s(r.id).startsWith("H4-");
          const shown = rows.filter((r) => (src === "a4" ? isA4(r) : src === "prior" ? !isA4(r) : true));
          return (
            <>
              <Seg value={src} onChange={(v) => patch({ src: v === "all" ? null : v })} options={[
                { value: "all", label: `alle (${rows.length})` },
                { value: "a4", label: `ALPHA IV (${rows.filter(isA4).length})` },
                { value: "prior", label: `früher (${rows.filter((r) => !isA4(r)).length})` },
              ]} />
              <TableWrap maxH="68vh">
                <thead><tr><Th>ID</Th><Th>Name</Th><Th>Klasse</Th><Th>Status</Th><Th right>Konfig.</Th><Th>Bester Entwicklungswert</Th><Th>Grund / Ergebnis</Th><Th>Retest sinnvoll?</Th></tr></thead>
                <tbody>
                  {shown.map((r) => {
                    const retest = r.retest as { value?: boolean; reason?: string } | undefined;
                    const best = n(r.best_dev_mean_1t);
                    return (
                      <tr key={s(r.id)}>
                        <Td mono>{s(r.id)}</Td>
                        <Td className="max-w-[260px]">{s(r.name)}{r.family ? <div className="text-[10.5px] text-[var(--fg-faint)]">{s(r.family)}</div> : null}</Td>
                        <Td mono>{s(r.data_class) || "–"}</Td>
                        <Td><StatusTag status={r.status} /></Td>
                        <Td right>{num(n(r.configs))}</Td>
                        <Td className="text-[11.5px]">
                          {best != null ? <><Signed v={best}>{usd(best, 2, true)}</Signed> / Trade · n={num(n(r.best_dev_n))}</>
                            : n(r.net_usd) != null ? <><Signed v={n(r.net_usd)}>{usd(n(r.net_usd), 2, true)}</Signed> gesamt · {num(n(r.trades))} Trades</> : "–"}
                          {r.best_dev_params ? <div className="font-mono text-[10.5px] text-[var(--fg-faint)]">{JSON.stringify(r.best_dev_params)}</div> : null}
                        </Td>
                        <Td className="max-w-[380px] text-[11.5px] text-[var(--fg-dim)]">{s(r.reason) || "–"}{r.result ? <div className="text-[var(--fg-faint)]">{s(r.result)}</div> : null}</Td>
                        <Td className="max-w-[240px] text-[11.5px]">{retest == null ? "–" : <><Tag tone={retest.value ? "warn" : "neutral"}>{retest.value ? "ja" : "nein"}</Tag> <span className="text-[var(--fg-faint)]">{retest.reason}</span></>}</Td>
                      </tr>
                    );
                  })}
                </tbody>
              </TableWrap>
              <p className="text-[11px] text-[var(--fg-faint)]">p-Werte und Kriterien: docs/alpha4/ALPHA4_VALIDATION_PROTOCOL.md</p>
            </>
          );
        }}
      </Async>
    </div>
  );
}
