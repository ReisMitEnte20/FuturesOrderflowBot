// E60 – dieselben LucidFlex-50K-Konten bis Tag 60 (docs/LUCID_E60_REGISTER.md). Oben die vier Antworten, dann „Status am Stichtag“ und direkt darunter
// „So ging es ab Tag 30 weiter“; Klick → Startdaten → echter Kontoverlauf. Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import {
  e60Api, e60Row, e60Trans, e60Accs, statusParts, afterDay30, transitionSentence, speedCost, accountStory, calText, deDate,
  S_PASSED, S_LOST, S_BLOCKED, S_OPEN, S_NODATA, type E60Run, type E60AccountView,
} from "@/lib/e60Api";
import { Card, Chip, Seg, Table } from "./LucidFlexReport";
import { MoneyForecast, type MoneyState } from "./Eval60Money";
import { ForwardSection, type FwState } from "./ForwardSection";

export interface E60State { model: string; slip: number; h: number; view: string; part: string | null; acc: string | null }
type On = (x: Partial<E60State>) => void;

const COLOR: Record<string, string> = { [S_PASSED]: "var(--key)", [S_LOST]: "var(--red)", [S_BLOCKED]: "var(--gold)", [S_OPEN]: "var(--line-2)" };
const NODATA_BG = "repeating-linear-gradient(135deg, var(--line-2) 0 3px, transparent 3px 6px)";
const bg = (k: string) => (k === S_NODATA ? NODATA_BG : COLOR[k]);

function Bar({ parts, testid, onPick, picked }: { parts: { key: string; label: string; n: number; of: number }[]; testid: string; onPick?: (k: string) => void; picked?: string | null }) {
  const of = parts[0]?.of ?? 0;
  return (
    <div data-testid={testid}>
      <div className="flex h-4 w-full gap-[2px] overflow-hidden rounded" role="img" aria-label={parts.map((p) => `${p.label} ${p.n} von ${p.of}`).join(", ")}>
        {parts.filter((p) => p.n > 0).map((p) => <div key={p.key} title={`${p.label}: ${p.n} von ${p.of}`} style={{ width: `${(100 * p.n) / Math.max(1, of)}%`, background: bg(p.key) }} />)}
      </div>
      <div className="mt-1.5 flex flex-wrap gap-x-2 gap-y-1 text-[12px]">
        {parts.map((p) => {
          const body = <><span className="mr-1 inline-block h-2.5 w-2.5 rounded-sm align-middle" style={{ background: bg(p.key) }} />{p.label} <b className="mono">{p.n}</b><span className="text-[var(--fg-dim)]"> von {p.of}</span></>;
          return onPick && p.n > 0
            ? <button key={p.key} onClick={() => onPick(p.key)} data-testid={`${testid}-${p.key}`} aria-pressed={picked === p.key}
                className={cn("rounded-md border px-2 py-0.5 text-[var(--fg)]", picked === p.key ? "border-[var(--key)] bg-[var(--panel-3)]" : "border-[var(--line-2)] hover:border-[var(--key)]")}>{body}</button>
            : <span key={p.key} className="px-2 py-0.5 text-[var(--fg)]" data-testid={`${testid}-${p.key}`}>{body}</span>;
        })}
      </div>
    </div>
  );
}

export function Eval60Report({ runId, state, onState, onBack, money, onMoney, fw, onFw }: { runId: string; state: E60State; onState: On; onBack: () => void; money: MoneyState; onMoney: (x: Partial<MoneyState>) => void;
  fw: FwState; onFw: (x: Partial<FwState>) => void }) {
  const [run, setRun] = useState<E60Run | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { const ac = new AbortController(); e60Api.run(runId, ac.signal).then(setRun).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId]);
  if (err) return <div className="space-y-2"><button onClick={onBack} className="text-[13px] text-[var(--key)]">← Alle Ergebnisse</button><p role="alert" className="text-[var(--red)]">{err}</p></div>;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade 60-Tage-Lauf …</p>;
  const st = state;
  const model = run.models.find((m) => m.key === st.model) ?? run.models.find((m) => m.key === "B-R0")!;
  const c = e60Row(run, model.key, st.slip, st.view, st.h);
  const c30 = e60Row(run, model.key, st.slip, st.view, 30), c60 = e60Row(run, model.key, st.slip, st.view, 60);
  const accs = e60Accs(run, model.key, st.slip, st.view);
  const after = afterDay30(accs, Math.max(30, st.h));
  const tr = e60Trans(run, model.key, st.slip, st.view);
  const sp = speedCost(run, model.key, st.slip, st.view, st.h);
  const ext = run.extras.find((x) => x.model === model.key && x.slip === st.slip && x.view === st.view && x.h === st.h);
  const ref = run.models.find((m) => m.key === run.config.reference);
  const pickedPart = after.find((p) => p.key === st.part);
  const r0 = sp.find((x) => x.key.endsWith("-R0"));
  const fastest = sp.filter((x) => !x.key.endsWith("-R0"));
  const fund = run.funded.find((f) => f.model === model.key && f.slip === st.slip);
  const ex = run.accounts[`${model.key}|${st.slip}`]?.find((a) => a.status["30"] === S_OPEN && a.status["60"] === S_NODATA && (st.view === "alle" || a.fair60));
  return (
    <div className="space-y-3" data-testid="e60-report">
      <button onClick={onBack} className="text-[13px] text-[var(--key)]" data-testid="e60-back">← Alle Ergebnisse</button>
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-[16px] font-semibold text-[var(--fg)]" data-testid="e60-title">{model.label}</h2>
        <span className="text-[13px] text-[var(--fg-dim)]">· LucidFlex 50K · dieselben Konten bis Tag 60 fortgeführt</span>
        <Chip>{run.runId}</Chip><Chip>Quelle {run.sourceRun}</Chip><Chip tone="gold">nur Simulation · Forschungshistorie · keine Erfolgswahrscheinlichkeit</Chip>
      </div>
      <ForwardSection state={fw} onState={onFw} />
      <MoneyForecast e60RunId={run.runId} state={money} onState={onMoney} />

      <h2 className="pt-1 text-[14px] font-semibold text-[var(--fg)]">Eval60 · Status der Konten bis Tag 60</h2>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2" data-testid="e60-keybar">
        <Seg label="Modell" value={model.key} onChange={(v) => onState({ model: v, part: null, acc: null })} testid="e60-model"
          opts={run.models.map((m) => ({ key: m.key, label: m.label + (m.extra ? " (neue Idee)" : "") }))} />
      </div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2">
        <Seg label="Stichtag" value={st.h} onChange={(v) => onState({ h: v })} testid="e60-h" opts={run.config.stichtage.map((h) => ({ key: h, label: `${h} Tage` }))} />
        <Seg label="Slippage je Fill" value={st.slip} onChange={(v) => onState({ slip: v, acc: null })} testid="e60-slip"
          opts={run.config.slipTicks.map((s) => ({ key: s, label: s === 1 ? "1 Tick" : `${s} Ticks` }))} />
        <Seg label="Starts" value={st.view} onChange={(v) => onState({ view: v, part: null, acc: null })} testid="e60-view"
          opts={[{ key: "alle", label: `alle ${run.starts30}` }, { key: "fair60", label: `fair 60 Tage: ${run.fair60}` }]} />
      </div>

      <Card title="Die Antworten" testid="e60-answers">
        <ol className="list-decimal space-y-1.5 pl-5 text-[13px] text-[var(--fg)]">
          <li data-testid="e60-a1">Bis Tag 30 bestanden <b className="mono">{c30?.passed ?? "–"} von {c30?.n ?? "–"}</b>, bis Tag 60 <b className="mono">{c60?.passed ?? "–"} von {c60?.n ?? "–"}</b>
            {c60 && c60.noData > 0 && <span className="text-[var(--fg-dim)]"> ({c60.noData} ohne Daten bis Tag 60)</span>}.</li>
          <li data-testid="e60-a2">{transitionSentence(tr)}</li>
          <li data-testid="e60-a3">{fastest.length === 0 || !r0?.c ? "Kein Tempo-Vergleich für dieses Modell." : <>Mehr Tempo (gleiche Signale, Budget statt fester 3 MNQ) bringt bis Tag {st.h}{" "}
            {fastest.map((f, i) => <span key={f.key}>{i > 0 && "; "}<b>{f.label.split("· ")[1] ?? f.key}</b>: {f.dPass >= 0 ? "+" : ""}{f.dPass} Pässe, {f.dLost >= 0 ? "+" : ""}{f.dLost} verloren, {f.dBlocked >= 0 ? "+" : ""}{f.dBlocked} blockiert</span>)}
            {" "}(gegenüber {r0.c.passed} / {r0.c.lost} / {r0.c.blocked} bei 3 MNQ fest).</>}</li>
          <li data-testid="e60-a4">{!ext ? `Referenz ist ${ref?.label ?? run.config.reference} selbst.` : ext.addPass === 0 ? `Keine zusätzlichen Pässe gegenüber ${ref?.label}.`
            : <>{ext.addPass} zusätzliche Pässe gegenüber {ref?.label} hängen an <b>{ext.distinctDays} verschiedenen Markttagen</b>
              {ext.topDays[0] && <> (größter: {deDate(ext.topDays[0].day)} mit {ext.topDays[0].count})</>}; {ext.lostPass} bisherige Pässe gehen verloren.</>}</li>
        </ol>
      </Card>

      <Card title={`Status am Stichtag · Tag ${st.h} · ${st.slip} Tick${st.slip > 1 ? "s" : ""} · ${st.view === "alle" ? "alle Starts" : "fair 60 Tage"}`} testid="e60-status">
        <Bar parts={statusParts(c)} testid="e60-status-bar" />
      </Card>

      <Card title={`So ging es ab Tag 30 weiter · die ${after[0]?.of ?? 0} an Tag 30 offenen Konten, Stand Tag ${Math.max(30, st.h)}`} testid="e60-after">
        <Bar parts={after} testid="e60-after-bar" picked={st.part} onPick={(k) => onState({ part: st.part === k ? null : k, acc: null })} />
        {tr && <Table head={["Abschnitt", "bestanden", "verloren", "zuletzt risikoblockiert", "Daten fehlen ab hier"]} testid="e60-after-table"
          rows={[["Tag 31–45", tr.passed3145, tr.lost3145, tr.blocked3145, tr.noData45], ["Tag 46–60", tr.passed4660, tr.lost4660, tr.blocked4660, tr.noData4660]]} />}
        {pickedPart && (
          <div className="mt-2" data-testid="e60-starts">
            <p className="text-[12px] text-[var(--fg-dim)]">{pickedPart.label}: {pickedPart.n} von {pickedPart.of} Starts – Startdatum anklicken für den echten Kontoverlauf.</p>
            <div className="mt-1 flex flex-wrap gap-1">
              {pickedPart.starts.map((s) => <button key={s} onClick={() => onState({ acc: s })} data-testid={`e60-start-${s}`}
                className={cn("mono rounded border px-1.5 py-0.5 text-[11.5px]", st.acc === s ? "border-[var(--key)] text-[var(--key)]" : "border-[var(--line-2)] text-[var(--fg)]")}>{deDate(s)}</button>)}
            </div>
          </div>
        )}
        {ex && !st.acc && <p className="mt-2 text-[11.5px] text-[var(--fg-dim)]">Beispiel ohne Daten bis Tag 60:{" "}
          <button className="text-[var(--key)] underline" onClick={() => onState({ acc: ex.start })} data-testid="e60-nodata-example">Start {deDate(ex.start)}</button> ({ex.obsLimit}).</p>}
      </Card>

      {st.acc && <AccountPath runId={run.runId} model={model.key} slip={st.slip} start={st.acc} onClose={() => onState({ acc: null })} />}

      <div className="grid gap-3 xl:grid-cols-2">
        <Card title={`Was kostet mehr Tempo? · Tag ${st.h}`} testid="e60-speed">
          <Table head={["Größe", "bestanden", "verloren", "zuletzt risikoblockiert", "offen", "Daten fehlen"]}
            rows={sp.map((x) => [x.label.split("· ")[1] ?? x.key, x.c ? `${x.c.passed} von ${x.c.n}` : "–", x.c?.lost ?? "–", x.c?.blocked ?? "–", x.c?.open ?? "–", x.c?.noData ?? "–"])} />
        </Card>
        <Card title="Danach: Funded (nur Pässe bis Tag 60)" testid="e60-funded">
          {fund ? <p className="text-[13px]">Von {fund.passed60} Pässen haben {fund.observable} genug spätere Daten. Davon erreichen <b>{fund.payout}</b> eine erste erlaubte Auszahlung,{" "}
            {fund.lostBefore} gehen vorher verloren, {fund.undecided} bleiben unentschieden; {fund.notObservable} sind nicht lang genug beobachtbar.
            <span className="block text-[11.5px] text-[var(--fg-dim)]">Kein Monatseinkommen: überlappende Konten auf Forschungshistorie, keine unabhängigen Versuche.</span></p> : <p>–</p>}
        </Card>
      </div>

      {run.study && <NaCard run={run} slip={st.slip} />}

      <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[12px]" data-testid="e60-details">
        <summary className="cursor-pointer text-[var(--fg-dim)]">Definitionen, Kontrollen, Grenzen</summary>
        <div className="mt-2 space-y-2">
          <ul className="list-disc space-y-0.5 pl-5">{run.definitions.map((d) => <li key={d}>{d}</li>)}</ul>
          <Table head={["Prüfung", "erwartet", "Ergebnis", ""]} rows={run.checks.map((x) => [x.name, x.expected, x.actual, x.ok ? "✓" : "✗"])} testid="e60-checks" />
          {[...run.notes, ...run.limits].map((x) => <p key={x} className="text-[var(--fg-dim)]">{x}</p>)}
        </div>
      </details>
    </div>
  );
}

function AccountPath({ runId, model, slip, start, onClose }: { runId: string; model: string; slip: number; start: string; onClose: () => void }) {
  const [v, setV] = useState<E60AccountView | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { setV(null); setErr(null); const ac = new AbortController(); e60Api.account(runId, model, slip, start, ac.signal).then(setV).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId, model, slip, start]);
  return (
    <Card title={`Echter Kontoverlauf · Start ${deDate(start)}`} right={<button onClick={onClose} className="text-[12px] text-[var(--key)]">schließen</button>} testid="e60-account">
      {err && <p role="alert" className="text-[var(--red)]">{err}</p>}
      {!v && !err && <p className="text-[12px] text-[var(--fg-dim)]">Lade Konto …</p>}
      {v && <>
        <p className="text-[13px] text-[var(--fg)]" data-testid="e60-story">{accountStory(v.acc)}</p>
        <p className="mt-1 text-[11.5px] text-[var(--fg-dim)]">{v.label} · {slip} Tick · Tag 30 = {deDate(v.day30)}, Tag 60 = {deDate(v.day60)} · beobachtet bis {deDate(v.acc.observedTo)}</p>
        <Table sticky testid="e60-account-days" head={["Datum", "Kalendertag", "Trades", "Tages-PnL", "Gewinn", "bester Tag", "nötig (Consistency)", "Abstand Verlustgrenze", "Ereignis"]}
          rows={v.days.map((d) => [deDate(d.day), calText(start, d.day).split(" (")[0], d.trades || (d.skipped ? `0 (${d.skipped} gesperrt)` : 0), d.trades ? money(d.dayPnl) : "–",
            money(d.profit), money(d.bestDay), money(d.required), money(d.balance - d.mll),
            <span key="e" className={cn(d.day === v.acc.passDay && "text-[var(--key)]", d.breach && "text-[var(--red)]")}>{d.day === v.day30 ? "Tag 30 · " : ""}{d.event ?? d.skipReason ?? ""}</span>])} />
      </>}
    </Card>
  );
}

function NaCard({ run, slip }: { run: E60Run; slip: number }) {
  const s = run.study!;
  const st = s.stage1.filter((x) => x.slip === slip);
  const name: Record<string, string> = { NA: "Rauschband (Idee)", K1: "K1 Ausbruch ohne Tageszeit-Profil", K2: "K2 Richtung 09:30→10:00" };
  const refKey = s.config?.reference ?? "B-R0";
  const refLabel = run.models.find((m) => m.key === refKey)?.label ?? refKey;
  const pairs = s.pairs.filter((p) => p.slip === slip && p.view === "alle" && p.model.endsWith(`vs ${refKey}`));
  return (
    <Card title={`Neue Idee: Rauschband (Zarattini/Aziz/Barbon 2024, bis 12:00 gekappt) · ${slip} Tick${slip > 1 ? "s" : ""}`} testid="e60-na"
      right={<span data-testid="e60-na-decision"><Chip tone={s.accepted ? "gold" : undefined}>Entscheidung: {s.decision}</Chip></span>}>
      <Table head={["Variante (1 MNQ, nach Kosten)", "Signale", "Netto", "je Signal", "ohne 3 beste Tage", "an Tagen ohne V1", "vor / ab 01.08.", "Monate im Plus"]} testid="e60-na-stage1"
        rows={st.map((x) => [name[x.variant] ?? x.variant, x.signals, money(x.net), money(x.netPerSignal), money(x.netWithoutTop), `${money(x.netNonV1Days)} (${x.nonV1Days} Tage)`,
          `${money(x.netBefore)} / ${money(x.netFrom)}`, `${x.monthsPositive} von ${Object.keys(x.months).length}`])} />
      <Table head={["Vorab-Bedingung Stufe 1", "Ergebnis", ""]} rows={s.gate1.filter((g) => g.name.includes(`(${slip} Tick)`)).map((g) => [g.name, g.actual, g.ok ? "✓" : "✗"])} testid="e60-na-gate" />
      <Table head={[`Gemeinsames Konto (3 MNQ) gegen ${refLabel} · Tag`, "Pässe vorher → nachher", "verloren", "zuletzt risikoblockiert", "neu bestanden", "bisherige Pässe verloren", "Markttage"]} testid="e60-na-pairs"
        rows={pairs.map((p) => [`${p.model.split(" vs")[0]} · ${p.h}`, `${p.passRef} → ${p.passNew}`, `${p.lostRef} → ${p.lostNew}`, `${p.blockedRef} → ${p.blockedNew}`, `+${p.addPass}`, `−${p.lostPass}`, p.distinctDays])} />
      <p className="mt-1 text-[11.5px] text-[var(--fg-dim)]">{s.without.filter((w) => w.slip === slip).map((w) => `${w.model} ohne NA-Trades an ${w.removedDays.map(deDate).join(", ")}: ${w.pass60} Pässe bis Tag 60 (${refLabel}: ${w.passRef60}), ${w.lost60} verloren.`).join(" ")}</p>
    </Card>
  );
}
