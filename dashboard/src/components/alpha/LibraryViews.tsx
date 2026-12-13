// Research Lab: Paper Library (Bibliothek, Bewertungen, Mechanismen) und Strategien (Inventar, Lücken, Baukasten). Nur lesen.
// Externe Links öffnen in einem neuen Tab; es werden keine Volltexte gezeigt. Der Baukasten erzeugt nur Text zum Kopieren.
import { Fragment, useMemo, useState } from "react";
import type { Go, Patch } from "@/pages/AlphaLab";
import { alphaApi, type Mechanism, type SpecSchema, type StrategyRecord } from "@/lib/alphaApi";
import {
  CATEGORY_NAMES, DEFAULT_FORM, PAPER_STATUS, STRATEGY_STATUS, buildSpec, num, paperLink, specLabel, specWarnings, usd,
  type SpecForm, type StopForm, type TargetForm,
} from "@/lib/alphaFormat";
import { Async, CopyBox, Empty, Field, KV, Kpi, Note, NumInput, PageHead, Pager, Panel, Seg, Select, Tag, Td, TextInput, Th, TableWrap, useAsync } from "./AlphaUi";

interface ViewProps { q: URLSearchParams; patch: Patch; go: Go }

// =================================================================================== 3 Paper Library

export function PapersView({ q, patch, go }: ViewProps) {
  const tab = (q.get("ptab") === "mech" ? "mech" : "lib") as "lib" | "mech";
  return (
    <>
      <PageHead title="Paper Library" sub="Literatur zu Intraday-Futures, Orderflow und Backtest-Methodik. Nur Metadaten und eigene Kurzbewertungen (auf Basis des Abstracts) – keine Volltexte. Links öffnen die Originalquelle in einem neuen Tab."
        right={<Seg value={tab} onChange={(v) => patch({ ptab: v === "lib" ? null : v })} options={[{ value: "lib", label: "Bibliothek" }, { value: "mech", label: "Mechanismen" }]} />} />
      {tab === "lib" ? <Library q={q} patch={patch} /> : <Mechanisms go={go} patch={patch} />}
    </>
  );
}

function Library({ q, patch }: { q: URLSearchParams; patch: Patch }) {
  const [text, setText] = useState(q.get("pq") ?? "");
  const f = { q: q.get("pq") ?? "", topic: q.get("ptopic") ?? "", status: q.get("pstatus") ?? "", category: q.get("pcat") ?? "", assessed: q.get("pass") ?? "",
    yearFrom: q.get("pyf") ?? "", sort: q.get("psort") ?? "year", page: Number(q.get("ppage") ?? "1") || 1 };
  const query = useMemo(() => {
    const p = new URLSearchParams();
    if (f.q) p.set("q", f.q); if (f.topic) p.set("topic", f.topic); if (f.status) p.set("status", f.status); if (f.category) p.set("category", f.category);
    if (f.assessed) p.set("assessed", f.assessed); if (f.yearFrom) p.set("yearFrom", f.yearFrom); p.set("sort", f.sort); p.set("page", String(f.page)); p.set("pageSize", "40");
    return p.toString();
  }, [f.q, f.topic, f.status, f.category, f.assessed, f.yearFrom, f.sort, f.page]);
  const st = useAsync((s) => alphaApi.papers(query, s), [query]);
  const sel = q.get("paper");
  const set = (kv: Record<string, string | null>) => patch({ ...kv, ppage: null });
  return (
    <Async state={st} what="Paper Library">
      {(d) => (
        <div className="space-y-3">
          {d.hint && <Note tone="warn">{d.hint}</Note>}
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <Kpi label="Einträge (nach Dublettenabgleich)" value={num(d.libraryCount)} />
            <Kpi label="bewertet" value={num(d.assessedCount)} sub="nur Abstract gelesen" />
            <Kpi label="Kategorien A / B / C / D / E" value={<span className="text-[15px]">{["A", "B", "C", "D", "E"].map((k) => d.categories.find((c) => c.key === k)?.count ?? 0).join(" / ")}</span>} />
            <Kpi label="Treffer der Suche" value={num(d.total)} />
          </div>
          <div className="flex flex-wrap items-end gap-2">
            <Field label="Suche (Titel, Autor, Venue, DOI)">
              <form onSubmit={(e) => { e.preventDefault(); set({ pq: text || null }); }}><TextInput value={text} onChange={setText} placeholder="z. B. order flow imbalance" className="w-64" ariaLabel="Suche" /></form>
            </Field>
            <Field label="Thema"><Select ariaLabel="Thema" value={f.topic} onChange={(v) => set({ ptopic: v || null })} options={[{ value: "", label: "alle Themen" }, ...d.topics.map((t) => ({ value: t.key, label: `${t.key.replace(/_/g, " ")} (${t.count})` }))]} /></Field>
            <Field label="Status"><Select ariaLabel="Status" value={f.status} onChange={(v) => set({ pstatus: v || null })} options={[{ value: "", label: "alle" }, ...d.statuses.map((t) => ({ value: t.key, label: `${PAPER_STATUS[t.key] ?? t.key} (${t.count})` }))]} /></Field>
            <Field label="Bewertung"><Select ariaLabel="Bewertung" value={f.category || (f.assessed === "true" ? "*" : f.assessed === "false" ? "-" : "")}
              onChange={(v) => set(v === "*" ? { pcat: null, pass: "true" } : v === "-" ? { pcat: null, pass: "false" } : { pcat: v || null, pass: null })}
              options={[{ value: "", label: "alle" }, { value: "*", label: "nur bewertete" }, { value: "-", label: "nur unbewertete" }, ...["A", "B", "C", "D", "E"].map((k) => ({ value: k, label: CATEGORY_NAMES[k] }))]} /></Field>
            <Field label="ab Jahr"><Select ariaLabel="ab Jahr" value={f.yearFrom} onChange={(v) => set({ pyf: v || null })} options={[{ value: "", label: "alle" }, ...["2020", "2015", "2010", "2000", "1990"].map((y) => ({ value: y, label: `ab ${y}` }))]} /></Field>
            <Field label="Sortierung"><Select ariaLabel="Sortierung" value={f.sort} onChange={(v) => set({ psort: v === "year" ? null : v })} options={[
              { value: "year", label: "Jahr (neu zuerst)" }, { value: "yearAsc", label: "Jahr (alt zuerst)" }, { value: "citations", label: "Zitationen" }, { value: "category", label: "Kategorie" }, { value: "title", label: "Titel" }]} /></Field>
          </div>
          <div className="grid gap-4 2xl:grid-cols-[1fr_440px]">
            <div className="min-w-0 space-y-2">
              <TableWrap maxH="62vh">
                <thead><tr><Th>Titel</Th><Th>Autoren</Th><Th right>Jahr</Th><Th>Venue</Th><Th>Status</Th><Th>Kat.</Th><Th>Themen</Th><Th>Link</Th></tr></thead>
                <tbody>{d.rows.map((p) => {
                  const href = paperLink(p);
                  return (
                    <tr key={p.id} onClick={() => patch({ paper: p.id })} className={`cursor-pointer ${sel === p.id ? "bg-[var(--panel-3)]" : "hover:bg-[rgba(14,33,57,0.6)]"}`}>
                      <Td className="max-w-[380px]">{p.title}</Td>
                      <Td className="max-w-[200px] text-[var(--fg-dim)]">{p.authors.slice(0, 3).join(", ")}{p.authors.length > 3 ? " u. a." : ""}</Td>
                      <Td right mono>{p.year ?? "–"}</Td>
                      <Td className="max-w-[160px] text-[var(--fg-dim)]">{p.venue ?? "–"}</Td>
                      <Td>{PAPER_STATUS[p.status ?? ""] ?? p.status ?? "–"}</Td>
                      <Td>{p.category ? <Tag tone={p.category === "A" ? "ok" : p.category === "B" ? "info" : "neutral"} title={CATEGORY_NAMES[p.category]}>{p.category}</Tag> : p.assessed ? <Tag>bew.</Tag> : "–"}</Td>
                      <Td className="max-w-[180px] text-[10.5px] text-[var(--fg-faint)]">{p.topics.map((t) => t.replace(/_/g, " ")).join(", ")}</Td>
                      <Td>{href ? <a href={href} target="_blank" rel="noopener noreferrer" onClick={(e) => e.stopPropagation()} className="whitespace-nowrap text-[var(--cyan)] hover:underline">öffnen ↗</a> : "–"}</Td>
                    </tr>
                  );
                })}</tbody>
              </TableWrap>
              <Pager page={d.page} pageSize={d.pageSize} total={d.total} onPage={(pg) => patch({ ppage: String(pg) })} />
            </div>
            <div className="min-w-0">{sel ? <AssessmentPanel id={sel} onClose={() => patch({ paper: null })} /> : <Empty title="Eintrag wählen">Eine Zeile anklicken zeigt Metadaten und – falls vorhanden – die Bewertung (Kategorie, Mechanismus, Regeln, Schwächen, MNQ-Relevanz).</Empty>}</div>
          </div>
        </div>
      )}
    </Async>
  );
}

function AssessmentPanel({ id, onClose }: { id: string; onClose: () => void }) {
  const st = useAsync((s) => alphaApi.assessment(id, s), [id]);
  return (
    <Async state={st} what="Bewertung">
      {(d) => {
        const a = d.assessment, p = d.paper;
        const href = p ? paperLink(p) : null;
        return (
          <Panel eyebrow={a?.category ? `Bewertung · ${CATEGORY_NAMES[a.category] ?? a.category}` : "Bibliothekseintrag"} title={p?.title ?? a?.title ?? id}
            right={<button onClick={onClose} className="text-[12px] text-[var(--fg-faint)] hover:text-[var(--fg)]" aria-label="schließen">✕</button>}>
            <div className="space-y-3">
              {p && <KV rows={[["Autoren", p.authors.join(", ")], ["Jahr / Venue", `${p.year ?? "–"} · ${p.venue ?? "–"}`], ["Quelle (API)", p.sourceApi], ["Zitationen", num(p.citationCount)],
                ["Kennung", <span className="font-mono">{p.id}</span>], ["Link", href ? <a href={href} target="_blank" rel="noopener noreferrer" className="text-[var(--cyan)] hover:underline">{href} ↗</a> : "–"]]} />}
              {d.hint && <Note tone="info">{d.hint}</Note>}
              {a && <KV rows={[
                ["Gelesen", a.read_scope], ["Instrumente", a.instruments], ["Daten", `${a.data_period ?? "–"} · ${a.data_frequency ?? "–"}`], ["Mechanismus", a.mechanism],
                ["Handelsregeln", a.trading_rules], ["Originalergebnis", a.original_results ?? "–"], ["Kosten berücksichtigt", a.costs_considered == null ? "unbekannt" : a.costs_considered ? "ja" : "nein"],
                ["Schwächen", a.weaknesses], ["Gegenargumente", a.counterarguments], ["Reproduzierbarkeit", a.reproducibility], ["MNQ-Relevanz", a.mnq_relevance],
                ["Benötigte Daten", a.data_needed], ["Bei uns verfügbar", a.data_available_for_us === true ? "ja" : a.data_available_for_us === false ? "nein" : String(a.data_available_for_us ?? "–")],
                ["Ähnliche Strategie bei uns", a.similar_existing_strategy ?? "–"], ["Priorität", a.priority != null ? `${a.priority} / 5` : "–"],
              ]} />}
              {d.mechanisms.length > 0 && (
                <div>
                  <p className="eyebrow mb-1">Zugeordnete Mechanismen</p>
                  <ul className="space-y-1 text-[12px]">{d.mechanisms.map((m) => <li key={m.id}><span className="font-mono text-[var(--fg-faint)]">{m.id}</span> {m.name} · <span className="text-[var(--fg-faint)]">{m.testStatus}</span></li>)}</ul>
                </div>
              )}
            </div>
          </Panel>
        );
      }}
    </Async>
  );
}

function testTone(m: Mechanism): "ok" | "info" | "neutral" | "warn" | "bad" {
  const t = m.testStatus.toLowerCase();
  if (t.includes("verworfen")) return "bad";
  if (t.includes("blocked")) return "warn";
  if (t.includes("bestätigt") || t.includes("bestanden")) return "ok";
  if (t.includes("hinweis")) return "info";
  return "neutral";
}

function Mechanisms({ go, patch }: { go: Go; patch: Patch }) {
  const st = useAsync((s) => alphaApi.mechanisms(s), []);
  const [open, setOpen] = useState<string | null>(null);
  return (
    <Async state={st} what="Mechanismen">
      {(d) => (
        <div className="space-y-3">
          {d.hint && <Note tone="warn">{d.hint}</Note>}
          <Note tone="info">
            {d.alpha004Report
              ? <>Testergebnisse der Mechanismen stehen im Bericht von ALPHA-004. <button className="text-[var(--cyan)] hover:underline" onClick={() => go("research", { study: "ALPHA-004" })}>ALPHA-004 öffnen →</button></>
              : "ALPHA-004 (Mechanismen-Tests) hat noch keinen Bericht – der Teststatus zeigt daher nur, ob ein Mechanismus mit unseren Daten testbar wäre."}
          </Note>
          <TableWrap maxH="68vh">
            <thead><tr><Th>ID</Th><Th>Mechanismus</Th><Th>mit unseren Daten testbar</Th><Th>Teststatus</Th><Th right>Priorität</Th><Th right>Belege + / −</Th></tr></thead>
            <tbody>{d.rows.map((m) => (
              <Fragment key={m.id}>
                <tr onClick={() => setOpen(open === m.id ? null : m.id)} className="cursor-pointer hover:bg-[rgba(14,33,57,0.6)]">
                  <Td mono>{m.id}</Td><Td>{m.name}</Td><Td>{m.testable}</Td><Td><Tag tone={testTone(m)}>{m.testStatus}</Tag></Td>
                  <Td right mono>{m.priority ?? "–"}</Td><Td right mono>{m.supportingPaperIds.length} / {m.contradictingPaperIds.length}</Td>
                </tr>
                {open === m.id && (
                  <tr><td colSpan={6} className="border-b border-[var(--line)] bg-[rgba(2,13,30,0.5)] px-3 py-2">
                    <KV rows={[["Beschreibung", m.description], ["Benötigte Daten", m.requiredData], ["MNQ-Hypothese", m.hypothesis],
                      ["Belegende Paper", <PaperLinks ids={m.supportingPaperIds} patch={patch} />], ["Widersprechende Paper", <PaperLinks ids={m.contradictingPaperIds} patch={patch} />]]} />
                    {m.inAlpha004 && <button className="mt-2 text-[12px] text-[var(--cyan)] hover:underline" onClick={() => go("research", { study: "ALPHA-004" })}>Ergebnis in ALPHA-004 →</button>}
                  </td></tr>
                )}
              </Fragment>
            ))}</tbody>
          </TableWrap>
        </div>
      )}
    </Async>
  );
}

function PaperLinks({ ids, patch }: { ids: string[]; patch: Patch }) {
  if (ids.length === 0) return <>–</>;
  return <span className="flex flex-wrap gap-1">{ids.map((id) => <button key={id} className="font-mono text-[11px] text-[var(--cyan)] hover:underline" onClick={() => patch({ ptab: null, paper: id, pq: null })}>{id}</button>)}</span>;
}

// =================================================================================== 4 Strategien

export function StrategiesView({ q, patch }: ViewProps) {
  const tab = (["inv", "gaps", "builder"].includes(q.get("stab") ?? "") ? q.get("stab") : "inv") as "inv" | "gaps" | "builder";
  return (
    <>
      <PageHead title="Strategien" sub="Inventar aller dokumentierten Strategievarianten (aus docs/*.md und config/*), die Lücken der bisherigen Forschung und ein Baukasten, der zeigt, welche AlphaSpec-Parameter es gibt."
        right={<Seg value={tab} onChange={(v) => patch({ stab: v === "inv" ? null : v, strat: null })} options={[{ value: "inv", label: "Inventar" }, { value: "gaps", label: "Lücken" }, { value: "builder", label: "Strategie-Baukasten" }]} />} />
      {tab === "builder" ? <Builder /> : <Inventory tab={tab} q={q} patch={patch} />}
    </>
  );
}

const STATUS_TONE: Record<string, "ok" | "info" | "bad" | "warn" | "neutral" | "violet"> = {
  reference: "violet", candidate: "ok", open: "info", rejected: "bad", blocked_by_data: "warn", no_trades: "neutral",
};

function Inventory({ tab, q, patch }: { tab: "inv" | "gaps"; q: URLSearchParams; patch: Patch }) {
  const st = useAsync((s) => alphaApi.strategies(s), []);
  const [status, setStatus] = useState("");
  const [family, setFamily] = useState("");
  const [text, setText] = useState("");
  const sel = q.get("strat");
  return (
    <Async state={st} what="Strategie-Inventar">
      {(d) => {
        if (!d.exists || !d.strategies) return <Note tone="warn">{d.hint ?? "Inventar nicht gefunden."}</Note>;
        if (tab === "gaps") return <Gaps gaps={d.gaps} strategies={d.strategies} />;
        const rows = d.strategies.filter((s) => (!status || s.status === status) && (!family || s.family === family)
          && (!text || `${s.id} ${s.family} ${s.version ?? ""} ${s.signal_definition ?? ""}`.toLowerCase().includes(text.toLowerCase())));
        const chosen = sel ? d.strategies.find((s) => s.id === sel) : null;
        return (
          <div className="space-y-3">
            <div className="grid grid-cols-3 gap-3 lg:grid-cols-6">
              {d.statusCounts.map((c) => (
                <button key={c.key} onClick={() => setStatus(status === c.key ? "" : c.key)} className={`panel px-3 py-2 text-left ${status === c.key ? "ring-1 ring-[var(--cyan)]" : ""}`}>
                  <p className="eyebrow">{STRATEGY_STATUS[c.key] ?? c.key}</p><p className="font-mono text-[18px] font-bold text-[var(--fg)]">{c.count}</p>
                </button>
              ))}
            </div>
            <div className="flex flex-wrap items-end gap-2">
              <Field label="Suche"><TextInput value={text} onChange={setText} placeholder="ID, Familie, Signal …" className="w-56" ariaLabel="Strategiesuche" /></Field>
              <Field label="Familie"><Select ariaLabel="Familie" value={family} onChange={setFamily} options={[{ value: "", label: `alle (${d.families.length})` }, ...d.families.map((f) => ({ value: f.key, label: `${f.key} (${f.count})` }))]} /></Field>
              <Field label="Status"><Select ariaLabel="Status" value={status} onChange={setStatus} options={[{ value: "", label: "alle" }, ...d.statusCounts.map((c) => ({ value: c.key, label: STRATEGY_STATUS[c.key] ?? c.key }))]} /></Field>
              <span className="pb-1.5 text-[11px] text-[var(--fg-faint)]">{rows.length} von {d.strategies.length} Varianten</span>
            </div>
            <div className="grid gap-4 2xl:grid-cols-[1fr_480px]">
              <TableWrap maxH="64vh">
                <thead><tr><Th>ID</Th><Th>Familie</Th><Th>Version</Th><Th>Status</Th><Th right>Trades</Th><Th right>Netto</Th><Th right>PF</Th><Th right>Max. DD</Th></tr></thead>
                <tbody>{rows.map((s) => (
                  <tr key={s.id} onClick={() => patch({ strat: s.id })} className={`cursor-pointer ${sel === s.id ? "bg-[var(--panel-3)]" : "hover:bg-[rgba(14,33,57,0.6)]"}`}>
                    <Td mono className="text-[11px]">{s.id}</Td><Td>{s.family}</Td><Td className="max-w-[200px] text-[var(--fg-dim)]">{s.version ?? "–"}</Td>
                    <Td><Tag tone={STATUS_TONE[s.status] ?? "neutral"}>{STRATEGY_STATUS[s.status] ?? s.status}</Tag></Td>
                    <Td right mono>{num(s.trades)}</Td><Td right mono>{usd(s.net_usd, 0)}</Td><Td right mono>{num(s.profit_factor, 2)}</Td><Td right mono>{usd(s.max_drawdown_usd, 0)}</Td>
                  </tr>
                ))}</tbody>
              </TableWrap>
              <div className="min-w-0">{chosen ? <StrategyDetail s={chosen} /> : <Empty title="Variante wählen">Eine Zeile zeigt Signaldefinition, Regeln, Stop/Ziel, Kosten, Robustheitsprüfungen und den Grund einer Verwerfung.</Empty>}</div>
            </div>
            <p className="text-[11px] text-[var(--fg-faint)]">Kennzahlen stammen aus den jeweiligen Dokumenten (unterschiedliche Kostenprofile und Zeiträume) – nicht direkt vergleichbar und keine Empfehlung.</p>
          </div>
        );
      }}
    </Async>
  );
}

function StrategyDetail({ s }: { s: StrategyRecord }) {
  const list = (v: unknown) => (Array.isArray(v) ? (v.length ? <ul className="list-disc pl-4">{v.map((x, i) => <li key={i}>{String(x)}</li>)}</ul> : "–") : v == null ? "–" : String(v));
  return (
    <Panel eyebrow={`${s.family} · ${STRATEGY_STATUS[s.status] ?? s.status}`} title={s.id}>
      <KV rows={[
        ["Version", s.version], ["Signal", s.signal_definition], ["Long", s.long_rules], ["Short", s.short_rules], ["Sessions", s.sessions], ["Daten", s.data_resolution],
        ["Stop", s.stop_loss], ["Ziel", s.take_profit], ["Größe", s.position_size], ["Einstieg", s.entry_model], ["Ausstieg", s.exit_model], ["Filter", s.filters ?? "–"],
        ["Kosten", s.cost_profile], ["Ergebnis", `${num(s.trades)} Trades · ${usd(s.net_usd, 2)} · PF ${num(s.profit_factor, 2)} · DD ${usd(s.max_drawdown_usd, 2)}`],
        ["Evaluation", s.eval_results ?? "–"], ["Funded", s.funded_results ?? "–"], ["Verworfen weil", s.rejection_reason ?? "–"],
        ["Robustheitsprüfungen", list(s.robustness_checks_done)], ["Stops getestet", list(s.stops_tested)], ["Ziele getestet", list(s.targets_tested)], ["Größen getestet", list(s.sizes_tested)],
        ["Datenqualität", s.data_quality_notes], ["Quellen", list(s.source_docs)], ["Notizen", s.notes ?? "–"],
      ]} />
    </Panel>
  );
}

function Gaps({ gaps, strategies }: { gaps: Record<string, any> | null; strategies: StrategyRecord[] }) {
  if (!gaps) return <Note tone="warn">research/alpha/inventory/gaps.json nicht gefunden.</Note>;
  const keys = Object.keys(gaps).filter((k) => !k.startsWith("_"));
  const total = strategies.length;
  return (
    <div className="space-y-3">
      {gaps._meta?.note && <Note tone="info">{gaps._meta.note}</Note>}
      <div className="grid gap-3 xl:grid-cols-2">
        {keys.map((k) => {
          const g = gaps[k] ?? {};
          const ids: string[] = Array.isArray(g.ids) ? g.ids : [];
          return (
            <Panel key={k} eyebrow={`${ids.length} von ${total} Varianten`} title={k.replace(/_/g, " ")}>
              <div className="mb-2 h-1.5 overflow-hidden rounded-full bg-[var(--panel-3)]"><div className="h-full bg-[var(--cyan)]" style={{ width: `${(ids.length / Math.max(1, total)) * 100}%` }} /></div>
              <p className="text-[12px] text-[var(--fg-dim)]">{g.explanation ?? "–"}</p>
              {ids.length > 0 && <details className="mt-2"><summary className="cursor-pointer text-[11px] text-[var(--fg-faint)]">IDs anzeigen</summary>
                <div className="mt-1 flex flex-wrap gap-1">{ids.map((id) => <Tag key={id}>{id}</Tag>)}</div></details>}
            </Panel>
          );
        })}
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Strategie-Baukasten (nur Text)

function StopEditor({ label, v, onChange, kinds }: { label: string; v: StopForm; onChange: (s: StopForm) => void; kinds: { key: string; label: string }[] }) {
  return (
    <Field label={label}>
      <div className="flex gap-1.5">
        <Select ariaLabel={label} value={v.kind} onChange={(k) => onChange({ kind: k as StopForm["kind"], value: k === "atr" ? (v.kind === "atr" ? v.value : 2) : k === "fixed" ? (v.kind === "fixed" ? v.value : 40) : 0 })}
          options={kinds.map((k) => ({ value: k.key, label: k.label }))} className="w-44 min-w-0" />
        {v.kind !== "structural" && <NumInput ariaLabel={`${label} Wert`} value={v.value} step={v.kind === "atr" ? 0.25 : 1} min={0} onChange={(x) => onChange({ ...v, value: x ?? 0 })} />}
      </div>
    </Field>
  );
}
function TargetEditor({ label, v, onChange, kinds }: { label: string; v: TargetForm; onChange: (s: TargetForm) => void; kinds: { key: string; label: string }[] }) {
  return (
    <Field label={label}>
      <div className="flex gap-1.5">
        <Select ariaLabel={label} value={v.kind} onChange={(k) => onChange({ kind: k as TargetForm["kind"], value: k === "r" ? (v.kind === "r" ? v.value : 2) : k === "fixed" ? (v.kind === "fixed" ? v.value : 80) : 0 })}
          options={kinds.map((k) => ({ value: k.key, label: k.label }))} className="w-44 min-w-0" />
        {v.kind !== "none" && <NumInput ariaLabel={`${label} Wert`} value={v.value} step={v.kind === "r" ? 0.25 : 1} min={0} onChange={(x) => onChange({ ...v, value: x ?? 0 })} />}
      </div>
    </Field>
  );
}

function csharpOf(spec: Record<string, unknown>): string {
  const lit = (v: unknown): string => {
    if (typeof v === "string") return `"${v}"`;
    if (typeof v === "number") return Number.isInteger(v) ? String(v) : `${v}m`;
    if (v && typeof v === "object" && "Kind" in v) {
      const o = v as { Kind: string; Value: number };
      return `new(${JSON.stringify(o.Kind)}, ${o.Value}m)`;
    }
    return String(v);
  };
  const decimals = new Set(["BreakEvenR", "RiskBudget"]);
  const lines = Object.entries(spec).filter(([k]) => k !== "Schema").map(([k, v]) => `    ${k} = ${decimals.has(k) && typeof v === "number" ? `${v}m` : lit(v)},`);
  return `// Versuchskonfiguration für eine registrierte Studie (src/TradingBot.AlphaLab/Studies.cs)\nnew AlphaSpec\n{\n${lines.join("\n")}\n}`;
}

function Builder() {
  const st = useAsync((s) => alphaApi.specSchema(s), []);
  const [f, setF] = useState<SpecForm>(DEFAULT_FORM);
  const set = <K extends keyof SpecForm>(k: K, v: SpecForm[K]) => setF((x) => ({ ...x, [k]: v }));
  return (
    <Async state={st} what="Spec-Schema">
      {(sc: SpecSchema) => {
        const spec = buildSpec(f);
        const json = JSON.stringify(spec, null, 2);
        const warns = specWarnings(f);
        const opt = (o: { key: string; label: string }[]) => o.map((x) => ({ value: x.key, label: x.label }));
        return (
          <div className="space-y-4">
            <Note tone="info">Der Baukasten rechnet nichts und startet nichts. Er zeigt die vorhandenen Parameter der Versuchskonfiguration (AlphaSpec, {String(sc.defaults.Schema ?? "alpha-spec-1")}) und erzeugt Text zum Kopieren.
              Ein neuer Versuch zählt nur, wenn er VOR dem Rechnen in einer registrierten Studie steht.</Note>
            <div className="grid gap-4 xl:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
              <Panel eyebrow="Parameter" title="Konfiguration">
                <div className="grid gap-3 md:grid-cols-2">
                  <Field label="Strategie (Signalfamilie)"><Select ariaLabel="Strategie" value={f.strategy} onChange={(v) => set("strategy", v)} options={opt(sc.strategies)} /></Field>
                  <Field label="Sessions"><Select ariaLabel="Sessions" value={f.sessions} onChange={(v) => set("sessions", v)} options={opt(sc.sessions)} /></Field>
                  <Field label="Richtung"><Select ariaLabel="Richtung" value={f.direction} onChange={(v) => set("direction", v)} options={opt(sc.directions)} /></Field>
                  <Field label="Stop/Ziel je Richtung">
                    <label className="flex h-8 items-center gap-2 text-[12px] text-[var(--fg)]"><input type="checkbox" checked={f.perDirection} onChange={(e) => set("perDirection", e.target.checked)} /> Long und Short getrennt</label>
                  </Field>
                  <StopEditor label="Stop (gemeinsam)" v={f.stop} onChange={(v) => set("stop", v)} kinds={sc.stopKinds} />
                  <TargetEditor label="Ziel (gemeinsam)" v={f.target} onChange={(v) => set("target", v)} kinds={sc.targetKinds} />
                  {f.perDirection && <>
                    <StopEditor label="Stop Long" v={f.stopLong} onChange={(v) => set("stopLong", v)} kinds={sc.stopKinds} />
                    <TargetEditor label="Ziel Long" v={f.targetLong} onChange={(v) => set("targetLong", v)} kinds={sc.targetKinds} />
                    <StopEditor label="Stop Short" v={f.stopShort} onChange={(v) => set("stopShort", v)} kinds={sc.stopKinds} />
                    <TargetEditor label="Ziel Short" v={f.targetShort} onChange={(v) => set("targetShort", v)} kinds={sc.targetKinds} />
                  </>}
                  <Field label="Break-even ab MFE (× R, leer = aus)"><div className="flex gap-1.5"><NumInput ariaLabel="Break-even R" value={f.breakEvenR} step={0.25} min={0} onChange={(v) => set("breakEvenR", v)} />
                    <NumInput ariaLabel="Break-even Offset Ticks" value={f.breakEvenOffsetTicks} step={1} onChange={(v) => set("breakEvenOffsetTicks", v ?? 0)} /><span className="self-center text-[11px]">Offset Ticks</span></div></Field>
                  <Field label="Zeitlimit (Minuten ab Einstieg, leer = aus)"><NumInput ariaLabel="Zeitlimit" value={f.timeLimitBars} min={1} onChange={(v) => set("timeLimitBars", v)} /></Field>
                  <Field label="Max. Trades je Tag (leer = unbegrenzt)"><NumInput ariaLabel="Max Trades je Tag" value={f.maxTradesPerDay} min={1} onChange={(v) => set("maxTradesPerDay", v)} /></Field>
                  <Field label="Kontrakte (MNQ)"><NumInput ariaLabel="Kontrakte" value={f.contracts} min={1} onChange={(v) => set("contracts", v ?? 1)} /></Field>
                  <Field label="Positionsgröße"><div className="flex gap-1.5"><Select ariaLabel="Sizing" value={f.sizing} onChange={(v) => set("sizing", v as SpecForm["sizing"])} options={opt(sc.sizing)} className="w-56" />
                    {f.sizing === "R1" && <NumInput ariaLabel="Risikobudget USD" value={f.riskBudget ?? 300} step={50} min={50} onChange={(v) => set("riskBudget", v)} />}</div></Field>
                  <Field label="Slippage (Ticks je Market-Fill)"><NumInput ariaLabel="Slippage" value={f.slipTicks} min={0} onChange={(v) => set("slipTicks", v ?? 1)} /></Field>
                  <Field label="Lucid-Produkt (Kontosimulation)"><Select ariaLabel="Lucid" value={f.lucid} onChange={(v) => set("lucid", v)} options={opt(sc.lucid)} /></Field>
                </div>
                <button className="mt-3 text-[11.5px] text-[var(--fg-faint)] hover:text-[var(--fg)]" onClick={() => setF(DEFAULT_FORM)}>auf Originalregel (B/R0, Strukturstop, 2R, 1 MNQ) zurücksetzen</button>
              </Panel>
              <div className="min-w-0 space-y-3">
                <Panel eyebrow="Vorschau" title={specLabel(f)}>
                  {warns.map((w, i) => <Note key={i} tone="warn" className="mb-2">{w}</Note>)}
                  <p className="mb-1 text-[11px] text-[var(--fg-faint)]">AlphaSpec als JSON (nur abweichende Werte + Pflichtfelder; Gebühren aus config/):</p>
                  <CopyBox text={json} />
                  <p className="mb-1 mt-3 text-[11px] text-[var(--fg-faint)]">Als C#-Ausdruck für eine Studiendefinition:</p>
                  <CopyBox text={csharpOf(spec)} />
                  <p className="mb-1 mt-3 text-[11px] text-[var(--fg-faint)]">Rechnen (außerhalb des Browsers, nach Registrierung in einer neuen Studie):</p>
                  <CopyBox text={"dotnet run --project src\\TradingBot.AlphaLab -c Release -- repro\ndotnet run --project src\\TradingBot.AlphaLab -c Release -- study <NEUE-STUDIEN-ID>"} />
                </Panel>
                <Panel eyebrow="Simulationsmodell" title={sc.engine}>
                  <p className="text-[12px] text-[var(--fg-dim)]">{sc.simModel}</p>
                  <ul className="mt-2 list-disc space-y-1 pl-5 text-[11.5px] text-[var(--fg-faint)]">{sc.notes.map((n, i) => <li key={i}>{n}</li>)}</ul>
                  <details className="mt-2"><summary className="cursor-pointer text-[11px] text-[var(--fg-faint)]">Standardwerte der Engine (AlphaSpec)</summary>
                    <pre className="mt-1 overflow-auto rounded-md bg-[rgba(2,13,30,0.7)] p-2 font-mono text-[11px] text-[var(--fg-dim)]">{JSON.stringify(sc.defaults, null, 2)}</pre></details>
                </Panel>
              </div>
            </div>
          </div>
        );
      }}
    </Async>
  );
}
