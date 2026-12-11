// Bericht „Eval30“ (docs/LUCID_EVAL30_FREEZE.md): sechs Kombinationen auf identischen 30-Kalendertage-Fenstern. Oben LucidFlex 50K (dein Konto), Pro umschaltbar;
// eine Tabelle der sechs Modelle mit Paarung gegen A/R0, daneben zwei Kalender (bestanden | verloren/blockiert), Funded/Auszahlung, Kontrolle und Regeln.
// Nur Anzeige gespeicherter Simulationswerte – keine Orders, keine Live-Steuerung.
import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { e30Api, rowOf30, pairOf30, modelName, modelLabel, rangeText, concentration, plainModel, outcomeParts, type E30Run } from "@/lib/e30Api";
import type { L21Account } from "@/lib/l21Api";
import { e60Api, type E60RunSummary } from "@/lib/e60Api";
import { Card, Chip, Seg, Table } from "./LucidFlexReport";
import { AccountPanel } from "./Lucid21Report";

export interface E30State { product: string; slip: number; model: string }
type On = (x: Partial<E30State>) => void;
const sgn = (v: number) => <span className={v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : ""}>{v > 0 ? "+" : ""}{money(v)}</span>;
const dm = (d: string) => d.slice(5).split("-").reverse().join(".");

export function Eval30Report({ runId, state, onState, onBack, onOpen60 }: { runId: string; state: E30State; onState: On; onBack: () => void; onOpen60?: (id: string) => void }) {
  const [run, setRun] = useState<E30Run | null>(null);
  const [e60, setE60] = useState<E60RunSummary | null>(null);
  useEffect(() => { e60Api.runs().then((l) => setE60(l.find((x) => x.sourceRun === runId) ?? null)).catch(() => setE60(null)); }, [runId]);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { const ac = new AbortController(); e30Api.run(runId, ac.signal).then(setRun).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId]);
  if (err) return <div className="space-y-2"><button onClick={onBack} className="text-[13px] text-[var(--key)]">← Alle Ergebnisse</button><p role="alert" className="text-[var(--red)]">{err}</p></div>;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Lauf …</p>;
  const st = state;
  const ans = run.answers.find((a) => a.product === st.product);
  const base = rowOf30(run, st.product, "A-R0", st.slip);
  const prof = run.profiles[st.product];
  return (
    <div className="space-y-3" data-testid="e30-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="e30-back">← Alle Ergebnisse</button>
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-[16px] font-semibold text-[var(--fg)]">Eval30 · Lucid 50K · 30 Kalendertage · 6 vorab festgelegte Kombinationen</h2>
        <Chip>{run.runId}</Chip><Chip>Freeze {run.config.frozenAt.slice(0, 10)}</Chip><Chip tone="gold">nur Simulation · Entwicklungsdaten · keine Live-Empfehlung</Chip>
        {e60 && onOpen60 && <button onClick={() => onOpen60(e60.runId)} data-testid="e30-to-e60" className="ml-auto rounded-md border border-[var(--key)] px-2.5 py-1 text-[12px] text-[var(--key)]">Dieselben Konten bis Tag 60 →</button>}
      </div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2" data-testid="e30-keybar">
        <Seg label="Konto" value={st.product} onChange={(v) => onState({ product: v })} testid="e30-product"
          opts={[{ key: "Flex", label: "LucidFlex 50K · mein Konto" }, { key: "Pro", label: "LucidPro 50K · Vergleich" }]} />
        <Seg label="Slippage je Fill" value={st.slip} onChange={(v) => onState({ slip: v })} testid="e30-slip"
          opts={run.config.slipTicks.map((s) => ({ key: s, label: s === 1 ? "1 Tick" : `${s} Ticks (Stress)` }))} />
        <span className="text-[11px] text-[var(--fg-dim)]">{run.observable} vollständig beobachtbare Starts von {run.possibleStarts} · {run.firstDay} – {run.lastDay}</span>
      </div>
      {ans && (
        <Card testid="e30-answer" title={st.product === "Flex" ? "Antwort (dein LucidFlex-Konto)" : "Antwort (LucidPro, separater Vergleich – keine Kaufempfehlung)"}>
          <p className="text-[13px] text-[var(--fg)]">{ans.text}</p>
          <p className={cn("mt-1 text-[12px]", ans.candidate ? "text-[var(--key)]" : "text-[var(--gold)]")} data-testid="e30-candidate">{ans.conflict}</p>
        </Card>
      )}
      <ModelCards run={run} st={st} onState={onState} />
      <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="e30-expert">
        <summary className="cursor-pointer text-[12px] text-[var(--fg-dim)]">Alle Kennzahlen als Tabelle (für Details)</summary>
        <div className="mt-2"><ModelTable run={run} st={st} onState={onState} /></div>
      </details>
      <Calendars run={run} st={st} />
      <PayoutTable run={run} st={st} />
      <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[12px]" data-testid="e30-checks">
        <summary className="cursor-pointer text-[13px] font-semibold text-[var(--fg)]">Kontrolle, Einschränkungen und Regeln</summary>
        <ul className="mt-2 space-y-0.5">
          {run.checks.map((c) => <li key={c.name}><span className={c.ok ? "text-[var(--key)]" : "text-[var(--red)]"}>{c.ok ? "✓" : "✗"}</span> {c.name}: erwartet {c.expected} · ist {c.actual}</li>)}
        </ul>
        <ul className="mt-2 list-disc space-y-0.5 pl-4 text-[var(--fg-dim)]">{run.limitations.concat(run.notes).map((l) => <li key={l}>{l}</li>)}</ul>
        {prof && <p className="mt-2 text-[var(--fg-dim)]"><b className="text-[var(--fg)]">{prof.name}</b> · {prof.note} · Quelle: {prof.source}</p>}
        {base && <p className="mt-1 text-[var(--fg-dim)]">Abweichung zur fortlaufenden Rechnung (142 Trades, 3 MNQ = 11.548,50 USD nach 0,50 USD Gebühr): in den Fenstern zählen nur die Trades bis
          bestanden/Tag 30, eine Position gleichzeitig (Signale verfallen), Konto-Veto/DLL und Stopp nach Bestehen. A/R0 Sperrgründe über alle Fenster:{" "}
          {Object.entries(base.skipCodes).map(([k, v]) => `${k} ${v}`).join(" · ") || "keine"}.</p>}
      </details>
    </div>
  );
}

const PART_COLOR: Record<string, string> = { pass: "var(--key)", open: "var(--line-2)", blocked: "var(--gold)", lost: "var(--red)" };

/** Sechs Karten in Klartext: was die Kombination tut, Balken der 30-Tage-Ergebnisse, drei kurze Sätze. Klick → Kalender. */
function ModelCards({ run, st, onState }: { run: E30Run; st: E30State; onState: On }) {
  return (
    <Card title={`Die sechs Kombinationen in Klartext · ${st.product === "Flex" ? "LucidFlex 50K" : "LucidPro 50K"} · ${st.slip} Tick${st.slip > 1 ? "s" : ""} Slippage`} testid="e30-cards">
      <p className="mb-2 text-[12px] text-[var(--fg-dim)]">
        Jede Karte simuliert {run.observable} neue 50K-Konten – eins pro Starttag – und zählt nach 30 Kalendertagen:{" "}
        <b className="text-[var(--fg)]">bestanden</b> (Ziel 3.000 USD mit Consistency erreicht) · <b className="text-[var(--fg)]">noch offen</b> (weder bestanden noch verloren) ·{" "}
        <b className="text-[var(--fg)]">festgefahren</b> (offen, aber so nah an der Verlustgrenze, dass nicht einmal 1 MNQ mehr passt) · <b className="text-[var(--fg)]">verloren</b> (Max Loss Limit verletzt).
        Die Starts überlappen sich – das sind keine {run.observable} unabhängigen Versuche.
      </p>
      <div className="grid gap-2 md:grid-cols-2 xl:grid-cols-3">
        {run.config.models.map((m) => {
          const r = rowOf30(run, st.product, m.key, st.slip)!;
          const parts = outcomeParts(r);
          const pct = (n: number) => `${Math.round((100 * n) / Math.max(1, r.n))} %`;
          return (
            <button key={m.key} onClick={() => onState({ model: m.key })} data-testid={`e30-card-${m.key}`}
              className={cn("rounded-lg border bg-[var(--bg-2)] p-2.5 text-left", st.model === m.key ? "border-[var(--key)]" : "border-[var(--line)]")}>
              <div className="flex items-baseline gap-2"><b className="text-[14px] text-[var(--fg)]">{modelName(m.key)}</b><span className="text-[11px] text-[var(--fg-dim)]">{modelLabel(m)}</span></div>
              <p className="mt-0.5 text-[11.5px] text-[var(--fg-dim)]">{plainModel(m)}</p>
              <div className="mt-2 flex h-3 w-full gap-[2px] overflow-hidden rounded" aria-label="Ergebnisse nach 30 Tagen">
                {parts.filter((x) => x.n > 0).map((x) => <div key={x.key} title={`${x.label}: ${x.n} (${pct(x.n)})`} style={{ width: `${(100 * x.n) / Math.max(1, r.n)}%`, background: PART_COLOR[x.key] }} />)}
              </div>
              <div className="mt-1 flex flex-wrap gap-x-3 text-[11.5px] text-[var(--fg)]">
                {parts.map((x) => <span key={x.key}><span className="mr-1 inline-block h-2 w-2 rounded-sm align-middle" style={{ background: PART_COLOR[x.key] }} />{x.label} <b>{x.n}</b></span>)}
              </div>
              <ul className="mt-1.5 space-y-0.5 text-[11.5px] text-[var(--fg-dim)]">
                <li>{r.passBy["30"] > 0 ? `Wenn bestanden, dann im Median nach ${r.medianPassCal?.toLocaleString("de-DE")} Tagen (bis Tag 14: ${r.passBy["14"]}).` : "Kein Konto innerhalb von 30 Tagen bestanden."}</li>
                <li>Typischer Monat: {r.netMedian >= 0 ? "+" : ""}{money(r.netMedian)} USD; schlimmster Rückgang im Median {money(r.maxDdMedian)}, maximal {money(r.maxDdMax)} USD.</li>
                <li>{r.lost > 0 ? `${r.lost} Konten verloren – meist durch zu große Position kurz vor der Verlustgrenze.` : r.blocked > 0 ? `${r.blocked} Konten festgefahren – Puffer aufgebraucht, aber nicht verloren.` : "Kein Konto verloren oder festgefahren."}</li>
              </ul>
            </button>
          );
        })}
      </div>
      <p className="mt-1.5 text-[11px] text-[var(--fg-dim)]">Karte anklicken → Beispielkalender darunter. „Max. 450 USD je Trade“ begrenzt nur das geplante Risiko eines Trades, nicht den Tag – deshalb gab es Tage bis −1.200 USD. Eigener Tagesstopp: siehe Variantenstudie X30.</p>
    </Card>
  );
}

function ModelTable({ run, st, onState }: { run: E30Run; st: E30State; onState: On }) {
  const ms = run.config.models;
  const flex = st.product === "Flex";
  const rows = ms.map((m) => {
    const r = rowOf30(run, st.product, m.key, st.slip)!; const p = pairOf30(run, st.product, m.key, st.slip);
    const c = p ? concentration(p) : null;
    return [
      <span key="m" className="whitespace-nowrap" title={modelLabel(m)}><b>{modelName(m.key)}</b> <span className="text-[11px] text-[var(--fg-dim)]">{modelLabel(m)}</span></span>,
      r.n, r.passBy["7"], r.passBy["14"], r.passBy["21"],
      <b key="p" className="text-[var(--key)]">{rangeText(r.passBy["30"], r.passWorst, r.passBest)}</b>,
      <span key="l" className={r.lost > 0 ? "text-[var(--red)]" : undefined}>{rangeText(r.lost, r.lostWorst, r.lostBest)}</span>,
      r.openTradable, <span key="b" className={r.blocked > 0 ? "text-[var(--gold)]" : undefined}>{r.blocked}</span>,
      r.medianPassCal == null ? "–" : r.medianPassCal.toLocaleString("de-DE"),
      sgn(r.netMedian), `${money(r.maxDdMedian)} / ${money(r.maxDdMax)}`, r.dllDays, ...(flex ? [r.targetNoConsistency] : []),
      r.medianQty == null ? "–" : `${r.medianQty.toLocaleString("de-DE")} / ${r.maxQty}`,
      p ? <span key="pp" className="whitespace-nowrap">+{p.addPass} · <span className={p.addLost > 0 ? "text-[var(--red)]" : ""}>{p.addLost}</span> · <span className={p.addBlocked > 0 ? "text-[var(--gold)]" : ""}>{p.addBlocked}</span></span> : "Referenz",
      c ? <span key="c" title={c.text} className={cn("whitespace-nowrap", c.strong ? "text-[var(--gold)]" : "text-[var(--fg-dim)]")}>{c.short}</span> : "–",
    ];
  });
  const head = ["Kombination", "Starts", "≤T7", "≤T14", "≤T21", "≤T30", "verloren", "offen", "blockiert", "Tage bis Pass¹", "Netto/Fenster²",
    "Max-DD² / max", "DLL-Tage", ...(flex ? ["Ziel ohne Consistency"] : []), "MNQ² / max", "vs A/R0: +Pass · +verl. · +block.", "Ballung +Pässe (Top 3)"];
  return (
    <Card title={`Sechs Kombinationen · ${st.product === "Flex" ? "LucidFlex 50K" : "LucidPro 50K"} · ${st.slip} Tick${st.slip > 1 ? "s" : ""}`} testid="e30-table">
      <Table head={head} rows={rows} onRow={(i) => onState({ model: ms[i].key })} hi={ms.findIndex((m) => m.key === st.model)} testid="e30-models" />
      <p className="mt-1.5 text-[11px] text-[var(--fg-dim)]">¹ Median nur unter den bestandenen Fenstern · ² Median je Fenster. Bestanden nach den Produktregeln; „blockiert“ = am Tag 30 offen und das letzte Signal passte nicht mehr in Budget oder Verlustpuffer.
        Klammern = Spanne bei unklarer Intrabar-Reihenfolge (nur wenn abweichend). Überlappende Fenster sind keine unabhängigen Challenges. Zeile anklicken → Kalender darunter.</p>
    </Card>
  );
}

function Calendars({ run, st }: { run: E30Run; st: E30State }) {
  const r = rowOf30(run, st.product, st.model, st.slip);
  const [pass, setPass] = useState<L21Account | null>(null);
  const [fail, setFail] = useState<L21Account | null>(null);
  const [d1, setD1] = useState<string | null>(null); const [d2, setD2] = useState<string | null>(null);
  useEffect(() => {
    setPass(null); setFail(null); setD1(null); setD2(null);
    const ac = new AbortController();
    if (r?.examplePass) e30Api.account(run.runId, { product: st.product, model: st.model, start: r.examplePass, slip: st.slip }, ac.signal).then(setPass).catch(() => undefined);
    if (r?.exampleFail) e30Api.account(run.runId, { product: st.product, model: st.model, start: r.exampleFail, slip: st.slip }, ac.signal).then(setFail).catch(() => undefined);
    return () => ac.abort();
  }, [run.runId, st.product, st.model, st.slip, r?.examplePass, r?.exampleFail]);
  if (!r) return null;
  const prof = run.profiles[st.product];
  return (
    <div className="space-y-3" data-testid="e30-calendars">
      <p className="text-[12px] text-[var(--fg-dim)]"><b className="text-[var(--fg)]">{modelName(st.model)}</b> · erstes bestandenes und erstes verlorenes bzw. blockiertes Fenster (chronologisch, vorab festgelegt) · nur Evaluation bis Tag 30.</p>
      <div className="grid items-start gap-3 lg:grid-cols-2">
      {r.examplePass ? <AccountPanel acc={pass} profile={prof} id="bestanden" prefix="e30" color="var(--key)" label={`Start ${dm(r.examplePass)} · bis Tag 30`} start={r.examplePass} h={30} day={d1} onDay={setD1} />
        : <Card title="bestanden"><p className="text-[12px] text-[var(--fg-dim)]">Kein Fenster bis Tag 30 bestanden.</p></Card>}
      {r.exampleFail ? <AccountPanel acc={fail} profile={prof} id={r.exampleFailKind ?? "verloren"} prefix="e30" color={r.exampleFailKind === "verloren" ? "var(--red)" : "var(--gold)"}
        label={`Start ${dm(r.exampleFail)} · bis Tag 30`} start={r.exampleFail} h={30} day={d2} onDay={setD2} />
        : <Card title="verloren / blockiert"><p className="text-[12px] text-[var(--fg-dim)]">Kein Fenster verloren oder blockiert.</p></Card>}
      </div>
    </div>
  );
}

function PayoutTable({ run, st }: { run: E30Run; st: E30State }) {
  const rows = run.config.models.map((m) => {
    const r = rowOf30(run, st.product, m.key, st.slip)!;
    const passed = r.passBy["30"];
    return [<b key="m">{modelName(m.key)}</b>, passed, r.fundedObservable, <span key="a" className="text-[var(--key)]">{r.payoutReached}</span>,
      <span key="l" className={r.fundedLostBefore > 0 ? "text-[var(--red)]" : undefined}>{r.fundedLostBefore}</span>, r.fundedOpen, r.fundedNotObserved,
      r.fundedObservable === 0 ? <span key="v" className="text-[var(--gold)]">Auszahlungen nicht beurteilbar</span> : r.fundedObservable < 5 ? "zu wenige Fenster" : "beobachtet"];
  });
  return (
    <Card title={`Funded danach (nur spätere Daten, ${run.config.fundedObsDays} Kalendertage ab dem nächsten Börsentag)`} testid="e30-payout">
      <Table head={["Kombination", "bestanden", "beobachtbar", "erste Auszahlung erreicht", "vorher verloren", "noch offen", "nicht lang genug beobachtet", "Urteil"]} rows={rows} />
      <p className="mt-1.5 text-[11px] text-[var(--fg-dim)]">Keine Auszahlung aus offenem Gewinn; Produktregeln je Konto. Viele bestandene Fenster überlappen und teilen denselben Auszahlungstag.</p>
    </Card>
  );
}
