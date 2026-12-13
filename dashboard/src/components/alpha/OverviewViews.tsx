// Research Lab: Übersicht, Forschung (Studien), Optimizer, Datenqualität, Vorwärtstest. Nur Anzeige.
import { useMemo } from "react";
import type { Go, Patch } from "@/pages/AlphaLab";
import { alphaApi, type StudyInfo, type StudyReport } from "@/lib/alphaApi";
import { ago, deDate, deDateTimeUtc, num, pct, groupName, CAT } from "@/lib/alphaFormat";
import { Async, CopyBox, EChart, Empty, KV, Kpi, Note, PageHead, Panel, Tag, Td, Th, TableWrap, useAsync, axisStyle, CHART } from "./AlphaUi";

interface ViewProps { q: URLSearchParams; patch: Patch; go: Go }

// =================================================================================== 1 Übersicht

export function OverviewView({ go }: ViewProps) {
  const st = useAsync((s) => alphaApi.overview(s), []);
  return (
    <>
      <PageHead title="Übersicht" sub="Stand des Forschungsprogramms PROJECT ALPHA: Reproduktion, Daten, Registry, Studien. Alles nur Simulation auf gespeicherter Forschungshistorie." />
      <Async state={st} what="Übersicht">
        {(o) => {
          const bestBench = o.bench?.Rows.filter((r) => !r.WithLucid).reduce((m, r) => Math.max(m, r.PerSecond), 0) ?? null;
          const lucidBench = o.bench?.Rows.find((r) => r.WithLucid)?.PerSecond ?? null;
          const withVerdict = o.studies.filter((s) => s.hasReport && s.verdict).length;
          const failed = o.repro?.Checks.filter((c) => !c.Ok).length ?? 0;
          return (
            <div className="space-y-4">
              {o.hint && <Note tone="warn">{o.hint}</Note>}
              <div className="space-y-1.5">
                {o.notes.map((n, i) => <Note key={i} tone={n.startsWith("REPRODUKTION") ? "danger" : i < 2 ? "warn" : "info"}>{n}</Note>)}
              </div>
              <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
                <Kpi label="Reproduktionsprüfung" tone={o.repro ? (o.repro.AllOk ? "ok" : "bad") : "neutral"}
                  value={o.repro ? (o.repro.AllOk ? "OK" : `${failed} Abweichung(en)`) : "–"}
                  sub={o.repro ? `${o.repro.Checks.length} Referenzwerte · ${deDateTimeUtc(o.repro.CreatedUtc)}` : "repro-latest.json fehlt"} />
                <Kpi label="Datenversion" value={<span className="text-[15px]">{o.data.version ?? o.repro?.DataVersion ?? "–"}</span>}
                  sub={o.repro ? `Engine ${o.repro.Engine}` : undefined} />
                <Kpi label="Sessions / Börsentage" value={`${num(o.data.sessions || o.repro?.Sessions || 0)} / ${num(o.data.days || o.repro?.Days || 0)}`}
                  sub={o.data.first ? `${deDate(o.data.first)} – ${deDate(o.data.last)} · London ${num(o.data.london)} · NY ${num(o.data.newYork)}` : undefined} />
                <Kpi label="Versuche in der Registry" value={num(o.registry.experiments)}
                  sub={o.registry.error ?? o.registry.perStudy.map((p) => `${p.key}: ${num(p.count)}`).join(" · ")} />
                <Kpi label="Studien mit Urteil" value={`${withVerdict} / ${o.studies.length}`}
                  sub={o.studies.some((s) => !s.hasReport) ? `ohne Bericht: ${o.studies.filter((s) => !s.hasReport).map((s) => s.id).join(", ")}` : "alle registrierten Studien haben einen Bericht"} />
                <Kpi label="Benchmark" value={bestBench ? `${num(bestBench)} /s` : "–"}
                  sub={o.bench ? `Backtests je Sekunde · mit Lucid-Konten ${num(lucidBench)} /s · ${o.bench.Threads} Threads` : "bench-latest.json fehlt"} />
                <Kpi label="Forschungsordner" value={<span className="text-[14px]">{o.home}</span>}
                  tone={o.homeExists ? (o.freeGb != null && o.freeGb < 10 ? "warn" : "neutral") : "bad"}
                  sub={o.homeExists ? `frei: ${o.freeGb != null ? `${num(o.freeGb, 1)} GB` : "unbekannt"}` : "nicht vorhanden"} />
                <Kpi label="Optimizer" value={o.status?.study ? `${o.status.study}` : "–"}
                  sub={o.status ? `${num(o.status.done ?? 0)} / ${num(o.status.total ?? 0)} · ${num(o.status.perSecond ?? 0, 1)} /s · ${deDateTimeUtc(o.status.updatedUtc)}` : "keine status.json"} />
              </div>

              <Panel eyebrow="Reproduktion" title="Referenzwerte mit der gemeinsamen Engine">
                {o.repro ? (
                  <TableWrap maxH="40vh">
                    <thead><tr><Th>Prüfung</Th><Th>erwartet</Th><Th>Alpha-Engine</Th><Th>Ergebnis</Th></tr></thead>
                    <tbody>{o.repro.Checks.map((c, i) => (
                      <tr key={i}><Td>{c.Name}</Td><Td mono>{c.Expected}</Td><Td mono>{c.Actual}</Td><Td>{c.Ok ? <Tag tone="ok">✓ OK</Tag> : <Tag tone="bad">✗ Abweichung</Tag>}</Td></tr>
                    ))}</tbody>
                  </TableWrap>
                ) : <Empty title="Keine Reproduktionsprüfung gefunden">runs\repro-latest.json fehlt. START-ALPHA-RESEARCH.cmd führt die Prüfung vor jeder Studie aus.</Empty>}
              </Panel>

              <Panel eyebrow="Studien" title="Registrierte Studien und Urteile" right={<button className="text-[12px] text-[var(--cyan)] hover:underline" onClick={() => go("research")}>alle Details →</button>}>
                <StudyList studies={o.studies} onPick={(id) => go("research", { study: id })} />
              </Panel>
            </div>
          );
        }}
      </Async>
    </>
  );
}

function studyTone(s: StudyInfo): "ok" | "warn" | "neutral" | "info" {
  if (!s.hasReport) return "neutral";
  if (s.stopped) return "warn";
  return s.candidates > 0 ? "info" : "ok";
}

function StudyList({ studies, onPick, selected }: { studies: StudyInfo[]; onPick: (id: string) => void; selected?: string | null }) {
  return (
    <div className="space-y-1.5">
      {studies.map((s) => (
        <button key={s.id} onClick={() => onPick(s.id)}
          className={`block w-full rounded-lg border px-3 py-2 text-left transition-colors ${selected === s.id ? "border-[var(--cyan)] bg-[var(--panel-2)]" : "border-[var(--line)] hover:border-[var(--line-2)] hover:bg-[rgba(14,33,57,0.5)]"}`}>
          <div className="flex flex-wrap items-center gap-2">
            <span className="font-mono text-[12px] text-[var(--fg)]">{s.id}</span>
            <Tag tone={studyTone(s)}>{s.hasReport ? (s.stopped ? "angehalten" : s.candidates > 0 ? `${s.candidates} Forschungskandidat(en)` : "abgeschlossen") : s.hasPrereg ? "registriert, Bericht fehlt" : "noch kein Bericht"}</Tag>
            {s.registryTrials > 0 && <span className="text-[10.5px] text-[var(--fg-faint)]">{num(s.registryTrials)} Versuche in der Registry</span>}
          </div>
          <p className="mt-0.5 text-[12px] text-[var(--fg-dim)]">{s.title}</p>
          {s.verdict && <p className="mt-0.5 text-[11.5px] text-[var(--fg-faint)]">Urteil: {s.verdict}</p>}
        </button>
      ))}
    </div>
  );
}

// =================================================================================== 2 Forschung

const STUDY_VIEW: Record<string, { view: Parameters<Go>[0]; label: string }> = {
  "ALPHA-001": { view: "robustness", label: "Long/Short-Tests in „Robustheit“" },
  "ALPHA-002": { view: "robustness", label: "Heatmaps, PBO, Reality Check in „Robustheit“" },
  "ALPHA-003": { view: "evaluation", label: "Größenleitern in „Evaluation“" },
  "ALPHA-006": { view: "funded", label: "Monte Carlo in „Funded“" },
};

export function ResearchView({ q, patch, go }: ViewProps) {
  const list = useAsync((s) => alphaApi.studies(s), []);
  const sel = q.get("study");
  return (
    <>
      <PageHead title="Forschung" sub="Jede Studie ist VOR dem Rechnen registriert (Hypothese, Suchraum, Höchstzahl der Versuche, Auswahlregel, Validierung). Das Urteil folgt ausschließlich dieser Regel." />
      <Async state={list} what="Studien">
        {(studies) => (
          <div className="grid gap-4 xl:grid-cols-[340px_1fr]">
            <div><StudyList studies={studies} selected={sel} onPick={(id) => patch({ study: id })} /></div>
            <div className="min-w-0">{sel ? <StudyDetailView id={sel} go={go} /> : <Empty title="Studie wählen">Links eine Studie anklicken, um Registrierung, Urteil, Zusammenfassung und Kandidaten zu sehen.</Empty>}</div>
          </div>
        )}
      </Async>
    </>
  );
}

function StudyDetailView({ id, go }: { id: string; go: Go }) {
  const st = useAsync((s) => alphaApi.study(id, s), [id]);
  return (
    <Async state={st} what={`Studie ${id}`}>
      {(d) => {
        const p = d.prereg ?? d.report?.Prereg ?? null;
        const r = d.report;
        const link = STUDY_VIEW[id];
        return (
          <div className="space-y-4">
            {d.hint && <Note tone="warn">{d.hint}</Note>}
            {r && (
              <Panel eyebrow={`${id} · Urteil`} title={r.Verdict} right={link && <button className="whitespace-nowrap text-[12px] text-[var(--cyan)] hover:underline" onClick={() => go(link.view)}>{link.label} →</button>}>
                <ul className="list-disc space-y-1 pl-5 text-[12px] text-[var(--fg-dim)]">{r.Summary.map((s, i) => <li key={i}>{s}</li>)}</ul>
                <p className="mt-2 text-[11px] text-[var(--fg-faint)]">
                  {num(r.Done)} / {num(r.Total)} Versuche · {num(r.Seconds, 1)} s · Bericht {deDateTimeUtc(r.CreatedUtc)} · Daten {r.DataVersion} · {r.Engine}{r.Stopped ? " · ANGEHALTEN" : ""}
                </p>
              </Panel>
            )}
            {p && (
              <Panel eyebrow="Registrierung (prereg)" title={p.Title}>
                <KV rows={[
                  ["Hypothese", p.Hypothesis], ["Suchraum", p.SearchSpace], ["Höchstzahl Versuche", p.Arms != null ? `${num(p.MaxTrials)} (registriert: ${num(p.Arms)} Arme)` : num(p.MaxTrials)],
                  ["Budget", p.Budget], ["Abbruch", p.Abort], ["Auswahlregel", p.Selection], ["Validierung", p.Validation],
                  ["Registriert", deDateTimeUtc(p.RegisteredUtc)], ["Arme-Hash", p.ArmsHash ? <span className="font-mono">{p.ArmsHash}</span> : null], ["Engine / Signale", [p.Engine, p.Signals].filter(Boolean).join(" · ") || null],
                  ["Datenversion", p.Data ? <span className="font-mono">{p.Data}</span> : null],
                ]} />
              </Panel>
            )}
            {r && r.Candidates.length > 0 && (
              <Panel eyebrow="Forschungskandidaten" title="Nach der registrierten Regel ausgewählt – keine Handelsfreigabe">
                <TableWrap maxH="40vh">
                  <thead><tr><Th>Gruppe</Th><Th>Konfiguration</Th><Th>Begründung</Th><Th>Trades</Th></tr></thead>
                  <tbody>{r.Candidates.map((c) => (
                    <tr key={c.Hash}><Td>{groupName(c.Group)}</Td><Td>{c.Label}<div className="font-mono text-[10.5px] text-[var(--fg-faint)]">{c.Hash}</div></Td>
                      <Td className="text-[var(--fg-dim)]">{c.Why}</Td>
                      <Td><button className="text-[12px] text-[var(--cyan)] hover:underline" onClick={() => go("trades", { hash: c.Hash })}>ansehen →</button></Td></tr>
                  ))}</tbody>
                </TableWrap>
              </Panel>
            )}
            {r && !link && <GenericSections report={r} />}
            {!r && !p && <Empty title={`${id}: noch nichts gerechnet`}>Sobald runs\{id}\report.json existiert, erscheint die Studie hier automatisch.</Empty>}
          </div>
        );
      }}
    </Async>
  );
}

/** Unbekannte Studien (z. B. ALPHA-004/-007/-008): Abschnitte generisch – Listen als Tabelle, Objekte als JSON. */
function GenericSections({ report }: { report: StudyReport }) {
  const keys = Object.keys(report.Sections ?? {});
  if (keys.length === 0) return null;
  return (
    <Panel eyebrow="Abschnitte des Berichts" title="Rohdaten der Auswertung (generische Darstellung)">
      <div className="space-y-4">
        {keys.map((k) => {
          const v = report.Sections[k];
          if (Array.isArray(v) && v.length > 0 && typeof v[0] === "object" && v[0] !== null && !Array.isArray(v[0])) {
            const cols = Object.keys(v[0]).filter((c) => typeof v[0][c] !== "object" || v[0][c] === null).slice(0, 14);
            return (
              <div key={k}>
                <p className="eyebrow mb-1">{k} · {num(v.length)} Zeilen{v.length > 300 ? " (erste 300)" : ""}</p>
                <TableWrap maxH="40vh">
                  <thead><tr>{cols.map((c) => <Th key={c}>{c}</Th>)}</tr></thead>
                  <tbody>{v.slice(0, 300).map((row: Record<string, unknown>, i: number) => (
                    <tr key={i}>{cols.map((c) => typeof row[c] === "string" && (row[c] as string).length > 60
                      ? <Td key={c} className="max-w-[280px]" title={row[c] as string}><span className="line-clamp-2">{row[c] as string}</span></Td>
                      : <Td key={c} mono={typeof row[c] === "number"} right={typeof row[c] === "number"}>{fmtCell(row[c])}</Td>)}</tr>
                  ))}</tbody>
                </TableWrap>
              </div>
            );
          }
          if (v !== null && typeof v === "object") {
            const text = JSON.stringify(v, null, 1);
            return <details key={k}><summary className="cursor-pointer text-[12px] text-[var(--fg-dim)]">{k} ({num(text.length / 1024, 0)} KB JSON)</summary><pre className="mt-1 max-h-80 overflow-auto rounded-md bg-[rgba(2,13,30,0.7)] p-2 font-mono text-[11px] text-[var(--fg-dim)]">{text.slice(0, 60000)}</pre></details>;
          }
          return <KV key={k} rows={[[k, fmtCell(v)]]} />;
        })}
      </div>
    </Panel>
  );
}
function fmtCell(v: unknown): string {
  if (v == null) return "–";
  if (typeof v === "number") return Number.isInteger(v) ? num(v) : num(v, 2);
  if (typeof v === "boolean") return v ? "ja" : "nein";
  return String(v);
}

// =================================================================================== 5 Optimizer

export function OptimizerView(_: ViewProps) {
  const st = useAsync((s) => alphaApi.control(s), []);
  return (
    <>
      <PageHead title="Optimizer" sub="Fortschritt der laufenden bzw. letzten Studie aus control\status.json. Gestartet, pausiert und fortgesetzt wird ausschließlich außerhalb des Browsers – hier stehen die Befehle nur als Text." />
      <Async state={st} what="Optimizer-Status">
        {(c) => {
          const s = c.status;
          const stale = c.statusAgeSeconds != null && c.statusAgeSeconds > 600;
          const done = s?.done ?? 0, total = s?.total ?? 0;
          const share = total > 0 ? done / total : 0;
          const trials = [...c.trialsPerStudy].sort((a, b) => a.key.localeCompare(b.key));
          return (
            <div className="space-y-4">
              {c.hint && <Note tone="info">{c.hint}</Note>}
              {c.pauseRequested && <Note tone="warn">PAUSE-Datei vorhanden: Die laufende Studie hält nach dem aktuellen Block an (RESUME-ALPHA-RESEARCH.cmd hebt die Pause auf).</Note>}
              {c.stopRequested && <Note tone="warn">STOP-Datei vorhanden: Die Studie beendet sich nach dem aktuellen Block sauber.</Note>}
              {s && (
                <Panel eyebrow="status.json" title={`${s.study ?? "Studie"} · ${num(done)} / ${num(total)} Versuche`}
                  right={<Tag tone={stale ? "neutral" : share >= 1 ? "ok" : "info"}>{share >= 1 ? "fertig" : stale ? "keine Aktualisierung" : "läuft"} · {ago(c.statusAgeSeconds)}</Tag>}>
                  <div className="h-2 overflow-hidden rounded-full bg-[var(--panel-3)]" role="progressbar" aria-valuenow={Math.round(share * 100)} aria-valuemin={0} aria-valuemax={100}>
                    <div className="h-full bg-grad-brand" style={{ width: `${Math.min(100, share * 100)}%` }} />
                  </div>
                  <div className="mt-3 grid grid-cols-2 gap-3 md:grid-cols-5">
                    <Kpi label="Fortschritt" value={pct(share * 100, 1)} />
                    <Kpi label="Tempo" value={`${num(s.perSecond ?? 0, 1)} /s`} sub={`${s.threads ?? "–"} Threads`} />
                    <Kpi label="Restzeit" value={s.etaSeconds != null ? (s.etaSeconds > 3600 ? `${num(s.etaSeconds / 3600, 1)} h` : `${num(s.etaSeconds / 60, 0)} min`) : "–"} />
                    <Kpi label="Speicher" value={`${num(s.memoryMb ?? 0)} MB`} />
                    <Kpi label="Frei (Forschungslaufwerk)" value={`${num(s.freeGb ?? c.freeGb ?? 0, 1)} GB`} sub={`Stand ${deDateTimeUtc(s.updatedUtc)}`} />
                  </div>
                  {stale && share < 1 && <p className="mt-2 text-[11.5px] text-[var(--fg-faint)]">Seit über 10 Minuten keine Aktualisierung – die Studie läuft vermutlich nicht mehr (angehalten oder beendet).</p>}
                </Panel>
              )}
              <div className="grid gap-4 xl:grid-cols-2">
                <Panel eyebrow="Starten / Pausieren / Fortsetzen" title="Starter im Repo-Wurzelordner (Doppelklick in Windows)">
                  <TableWrap maxH="none">
                    <thead><tr><Th>Datei</Th><Th>Zweck</Th><Th>vorhanden</Th></tr></thead>
                    <tbody>{c.starters.map((x) => (
                      <tr key={x.name}><Td mono>{x.name}</Td><Td className="text-[var(--fg-dim)]">{x.purpose}</Td><Td>{x.exists ? <Tag tone="ok">ja</Tag> : <Tag>fehlt</Tag>}</Td></tr>
                    ))}</tbody>
                  </TableWrap>
                  <p className="mb-1 mt-3 text-[11px] text-[var(--fg-faint)]">Gleichwertige Befehle (Repo-Wurzel, Konsole):</p>
                  <CopyBox text={c.commands.join("\n")} />
                </Panel>
                <Panel eyebrow="Versuche je Studie" title="Einträge in der Registry (alpha.db)">
                  {trials.length === 0 ? <Empty title="Registry leer oder nicht vorhanden" /> : (
                    <EChart ariaLabel="Versuche je Studie" height={Math.max(160, trials.length * 34 + 40)} option={{
                      grid: { left: 80, right: 60, top: 8, bottom: 24 },
                      tooltip: { ...CHART.tooltip, trigger: "axis", axisPointer: { type: "shadow" }, valueFormatter: (v: number) => num(v) },
                      xAxis: { type: "value", ...axisStyle, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => num(v) } },
                      yAxis: { type: "category", data: trials.map((t) => t.key), ...axisStyle, splitLine: { show: false } },
                      series: [{ type: "bar", data: trials.map((t) => t.count), barMaxWidth: 16, itemStyle: { color: CAT[0], borderRadius: [0, 4, 4, 0] },
                        label: { show: true, position: "right", color: CHART.dim, fontSize: 10, formatter: (p: { value: number }) => num(p.value) } }],
                    }} />
                  )}
                </Panel>
              </div>
              <Panel eyebrow="Benchmark" title="Backtests je Sekunde (bench-latest.json)">
                {c.bench ? (
                  <>
                    <TableWrap maxH="none">
                      <thead><tr><Th right>Konfigurationen</Th><Th right>Sekunden</Th><Th right>Backtests/s</Th><Th>mit Lucid-Konten</Th><Th right>Threads</Th></tr></thead>
                      <tbody>{c.bench.Rows.map((r, i) => (
                        <tr key={i}><Td right mono>{num(r.Configs)}</Td><Td right mono>{num(r.Seconds, 2)}</Td><Td right mono>{num(r.PerSecond, 1)}</Td><Td>{r.WithLucid ? "ja" : "nein"}</Td><Td right mono>{r.Threads}</Td></tr>
                      ))}</tbody>
                    </TableWrap>
                    <p className="mt-2 text-[11px] text-[var(--fg-faint)]">{c.bench.Note} · {c.bench.Cores} Kerne · {num(c.bench.RamGb, 1)} GB RAM · {deDateTimeUtc(c.bench.CreatedUtc)}</p>
                  </>
                ) : <Empty title="Kein Benchmark vorhanden">AlphaLab „bench“ schreibt runs\bench-latest.json.</Empty>}
              </Panel>
            </div>
          );
        }}
      </Async>
    </>
  );
}

// =================================================================================== 11 Datenqualität

export function DataView(_: ViewProps) {
  const st = useAsync((s) => alphaApi.dataQuality(s), []);
  return (
    <>
      <PageHead title="Datenqualität" sub="Grundlage jeder Studie: der eingefrorene Forschungsdatensatz data\v1. Was fehlt, steht hier ausdrücklich – nichts davon wird geschätzt oder erfunden." />
      <Async state={st} what="Datenqualität">
        {(d) => (
          <div className="space-y-4">
            {d.hint && <Note tone="warn">{d.hint}</Note>}
            <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
              <Kpi label="Sessions (genutzt)" value={num(d.sessions)} sub={`London ${num(d.london)} · New York ${num(d.newYork)}`} />
              <Kpi label="Börsentage" value={num(d.days)} sub={d.first ? `${deDate(d.first)} – ${deDate(d.last)}` : undefined} />
              <Kpi label="Datenversion" value={<span className="text-[15px]">{d.version ?? "–"}</span>} sub="SHA-256 über alle Datendateien (gekürzt)" />
              <Kpi label="1m-Footprint-Dateien" value={num(d.footprintFiles)} sub={d.minCoverage != null ? `Mindestabdeckung je Session ${pct(d.minCoverage * 100, 0)}` : undefined} />
            </div>
            <div className="grid gap-4 xl:grid-cols-2">
              <Panel eyebrow="Quelle" title={d.source}>
                <KV rows={[
                  ["Index erstellt", deDateTimeUtc(d.created)], ["Aufnahmejobs gesehen", num(d.jobsSeen)], ["Dubletten verworfen", num(d.duplicatesDropped)],
                  ["Hinweis der Quelle", d.sourceNote], ["Forschungsende", `${deDate("2026-11-24")} – danach nur Vorwärtsdaten`],
                ]} />
              </Panel>
              <Panel eyebrow="Was fehlt" title="Bewusst nicht vorhanden">
                <ul className="list-disc space-y-1 pl-5 text-[12px] text-[var(--fg-dim)]">{d.missing.map((m, i) => <li key={i}>{m}</li>)}</ul>
              </Panel>
            </div>
            <div className="grid gap-4 xl:grid-cols-2">
              <Panel eyebrow="Datenlücken" title={`${d.gapDays.length} vorab festgelegte Lückentage (config/propfirms/lucid-eval30.json)`}>
                {d.gapDays.length === 0 ? <Empty title="Keine Lückentage hinterlegt" /> : (
                  <div className="flex flex-wrap gap-1.5">{d.gapDays.map((g) => { const [day, sess] = g.split(" "); return <Tag key={g}>{deDate(day)} {sess === "NewYork" ? "New York" : sess}</Tag>; })}</div>
                )}
                <p className="mt-2 text-[11px] text-[var(--fg-faint)]">Kontoläufe der Lucid-Simulation enden am Tag vor der nächsten Lücke (keine Überbrückung).</p>
              </Panel>
              <Panel eyebrow="Nicht genutzte Sessions" title={`${d.unused.length} aussortiert`}>
                {d.unused.length === 0 ? <Empty title="Keine aussortierten Sessions" /> : (
                  <TableWrap maxH="30vh">
                    <thead><tr><Th>Tag</Th><Th>Session</Th><Th>Abdeckung</Th><Th>Grund</Th></tr></thead>
                    <tbody>{d.unused.map((u, i) => <tr key={i}><Td mono>{deDate(u.day)}</Td><Td>{u.session === "NewYork" ? "New York" : u.session}</Td><Td>{u.coverage ?? "–"}</Td><Td className="text-[var(--fg-dim)]">{u.reason ?? "–"}</Td></tr>)}</tbody>
                  </TableWrap>
                )}
              </Panel>
            </div>
          </div>
        )}
      </Async>
    </>
  );
}

// =================================================================================== 12 Vorwärtstest

export function ForwardView(_: ViewProps) {
  const st = useAsync((s) => alphaApi.forward(s), []);
  const ov = useAsync((s) => alphaApi.dataQuality(s), []);
  const lastResearch = useMemo(() => ov.data?.last ?? null, [ov.data]);
  return (
    <>
      <PageHead title="Vorwärtstest" sub="Neue Daten nach dem Ende der Forschungshistorie bleiben strikt getrennt. Sie dienen nur der späteren, unveränderten Prüfung vorab eingefrorener Kandidaten." />
      <Async state={st} what="Vorwärtsdaten">
        {(f) => (
          <div className="space-y-4">
            <Note tone="warn">Vorwärtsdaten (aufgenommen nach dem {deDate(f.cutoff)}) sind von jeder Optimierung, Auswahl und Kennzahl der Forschungsdaten ausgeschlossen.</Note>
            <div className="grid grid-cols-2 gap-3 lg:grid-cols-3">
              <Kpi label="Ende Forschungshistorie" value={deDate(f.cutoff)} sub={lastResearch ? `letzte genutzte Session im Datensatz: ${deDate(lastResearch)}` : undefined} />
              <Kpi label="Vorwärtsdaten vorhanden" value={f.exists ? "ja" : "nein"} tone={f.exists ? "ok" : "neutral"} sub={f.folder ?? "kein Ordner forward\\"} />
              <Kpi label="Dateien" value={num(f.files)} />
            </div>
            <Panel eyebrow="Status" title={f.exists ? "Vorwärtsdaten gefunden" : "Noch keine Vorwärtsdaten"}>
              <p className="text-[12px] text-[var(--fg-dim)]">{f.note}</p>
            </Panel>
            <Panel eyebrow="Regeln" title="Keine Vermischung mit Forschungsdaten">
              <ul className="list-disc space-y-1 pl-5 text-[12px] text-[var(--fg-dim)]">{f.rules.map((r, i) => <li key={i}>{r}</li>)}</ul>
            </Panel>
          </div>
        )}
      </Async>
    </>
  );
}

