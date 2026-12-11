// H14 – neues Marktverhalten für LucidFlex 50K in 14 Kalendertagen (docs/LUCID_H14_REGISTER.md). Kopftabelle A/R0 · B/R0 · beste neue Idee,
// Stufe A (Signal gegen Kontrolle, Walk-Forward), Replay für Gewinner / Verlierer / abgelehnten Einstieg. Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { h14Api, headModels, rowOf14, plb, wfActive, linkKey, type H14Run } from "@/lib/h14Api";
import { replayAt, type L21Replay } from "@/lib/l21Api";
import { Card, Chip, Seg, Table } from "./LucidFlexReport";
import { Chart } from "./LucidTraderCharts";
import { State, oneMinOption, fiveMinOption } from "./Lucid21Report";
import { useMinuteReplay } from "@/components/chartreplay/useMinuteReplay";
import { ReplayBar } from "@/components/chartreplay/ReplayBar";

export interface H14State { slip: number; replay: string | null; step: number | null }
type On = (x: Partial<H14State>) => void;

export function H14Report({ runId, state, onState, onBack }: { runId: string; state: H14State; onState: On; onBack: () => void }) {
  const [run, setRun] = useState<H14Run | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { const ac = new AbortController(); h14Api.run(runId, ac.signal).then(setRun).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId]);
  if (err) return <p className="text-[12px] text-[var(--neg)]">{err}</p>;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade H14 …</p>;
  const slip = state.slip;
  const models = headModels(run);
  const hs = [7, 14, 21, 30];
  const r14 = (m: string) => rowOf14(run, m, slip, 14);
  return (
    <div className="space-y-3" data-testid="h14-report">
      <div className="flex flex-wrap items-center gap-2">
        <button onClick={onBack} className="h-7 rounded border border-[var(--line-2)] px-2 text-[12px]">← Ergebnisse</button>
        <h2 className="text-[15px] font-semibold">H14 · neues Marktverhalten · LucidFlex 50K</h2>
        <Chip>{run.runId}</Chip><Chip>nur Simulation</Chip>
        <span data-testid="h14-verdict"><Chip tone={run.candidate ? "gold" : undefined}>{run.verdict}</Chip></span>
        <span className="ml-auto" />
        <Seg label="Slippage" value={String(slip)} onChange={(x) => onState({ slip: Number(x) })} opts={run.config.slipTicks.map((s) => ({ key: String(s), label: `${s} Tick${s > 1 ? "s" : ""}${s === 3 ? " (Stress)" : ""}` }))} testid="h14-slip" />
      </div>

      <Card title="Antwort" testid="h14-answer">
        <ol className="list-decimal space-y-1 pl-5 text-[13px]">{run.sentences.map((s, i) => <li key={i}>{s}</li>)}</ol>
      </Card>

      <Card title={`Konten ab ${run.config.evalStart} · bestanden · verloren · blockiert · 3 MNQ · ${slip} Tick`} testid="h14-head">
        <Table head={["Modell", ...hs.map((h) => `${h} Tage`), "Starts 14 T.", "+ ggü. A / B (14 T.)", "Median fehlt (14 T., offen)", "Median Netto (14 T.)"]}
          rows={models.map((m) => { const r = r14(m)!; return [
            r.label, ...hs.map((h) => plb(rowOf14(run, m, slip, h))), `${r.n} (+${r.notObservable} n. beob.)`,
            m.startsWith("A-") ? "–" : `+${r.extraVsA}/−${r.droppedVsA} · +${r.extraVsB}/−${r.droppedVsB}`, r.gapMedian == null ? "–" : money(r.gapMedian), money(r.netMedian)]; })} testid="h14-head-table" />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Gleiche vollständig beobachtbare Starts je Horizont für alle Modelle. „Fehlt“ = max(3.000; bester Tag ÷ 40 %) − Netto. Größenmodelle S1/S2 unter Details.</p>
      </Card>

      <Card title="Stufe A · 1 MNQ · April–November · gegen Preis-/Zeit-Kontrolle" testid="h14-stage-a">
        <Table head={["Konfiguration", "Trades", "Tage", "Netto", "PF", "je Trade", "ohne 3 beste Tage", "London / NY", "Walk-Forward frei"]}
          rows={run.fixed.filter((s) => s.slip === Math.min(slip, 2)).map((s) => [s.key, s.trades, s.days, money(s.net), s.pf ?? "–", money(s.perTrade), money(s.netNoBest),
            `${money(s.bySession["London"] ?? 0)} / ${money(s.bySession["NewYork"] ?? 0)}`, s.key.endsWith("a") ? wfActive(run, s.key.slice(0, 2)) : ""])} testid="h14-fixed" />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">a = Basis, b = Alternative, c = Kontrolle ohne Orderflow. „Walk-Forward frei“ = Monate, in denen die Idee nach den Daten davor zugelassen war.</p>
      </Card>

      <Replay run={run} state={state} onState={onState} />

      <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[12px]" data-testid="h14-details">
        <summary className="cursor-pointer text-[var(--fg-dim)]">Details: Prüfungen, Auswahlregel, Größenmodelle, Grenzen</summary>
        <div className="mt-2 space-y-2">
          <Table head={["Prüfung", "erwartet", "Ergebnis", ""]} rows={run.checks.map((c) => [c.name, c.expected, c.actual, c.ok ? "✓" : "✗"])} testid="h14-checks" />
          <Table head={["Auswahlregel", "Wert", ""]} rows={run.selection.map((c) => [c.text, c.value, c.ok ? "✓" : "✗"])} testid="h14-selection" />
          <Table head={["Größenmodell", ...hs.map((h) => `${h} Tage`)]} rows={[...new Set(run.sizeRows.map((r) => r.model))].map((m) =>
            [run.sizeRows.find((r) => r.model === m)!.label, ...hs.map((h) => plb(rowOf14(run, m, slip, h)))])} testid="h14-sizes" />
          {[...run.removal, ...run.pairs.map((p) => `Paar ${p.kind}: ${p.text}`), ...run.limits, ...run.notes].map((x, i) => <p key={i} className="text-[var(--fg-dim)]">{x}</p>)}
        </div>
      </details>
    </div>
  );
}

function Replay({ run, state, onState }: { run: H14Run; state: H14State; onState: On }) {
  const key = state.replay ?? (run.links[0] ? linkKey(run.links[0]) : null);
  const [day, session] = key ? key.split("|") : [null, null];
  const [rp, setRp] = useState<L21Replay | null>(null);
  useEffect(() => { if (!day || !session) return; const ac = new AbortController(); setRp(null); h14Api.replay(run.runId, day, session, ac.signal).then(setRp).catch(() => undefined); return () => ac.abort(); }, [run.runId, day, session]);
  const last = rp ? rp.bars.length - 1 : 0;
  const mr = useMinuteReplay(rp?.bars ?? [], state.step, last, (s) => onState({ step: s }));
  const v = rp ? replayAt(rp, mr.step, true) : null;
  return (
    <Card title="Replay · 1m-Kerzen + 1m-Footprint-Delta (Minutensumme, keine Tickreihenfolge)" testid="h14-replay">
      <div className="mb-2 flex flex-wrap gap-2">
        {run.links.map((l) => (
          <button key={l.kind} onClick={() => onState({ replay: linkKey(l), step: null })} title={l.text} data-testid={`h14-link-${l.kind}`}
            className={cn("rounded border px-2 py-1 text-left text-[12px]", key === linkKey(l) ? "border-[var(--acc)]" : "border-[var(--line-2)]")}>
            <b>{l.kind}</b> · {l.day} {l.session}<br /><span className="text-[11px] text-[var(--fg-dim)]">{l.text}</span>
          </button>))}
      </div>
      {!rp || !v ? <p className="text-[12px] text-[var(--fg-dim)]">{key ? "Lade Replay …" : "Kein Replay-Beispiel vorhanden."}</p> : <>
        <div className="grid gap-1 text-[12px] md:grid-cols-3">
          <State k="Session" v={`${rp.day} ${rp.session}`} />
          <State k="Zeit" v={`${v.now?.slice(11, 16)} UTC · Kerze ${mr.step + 1}/${last + 1} geschlossen`} />
          <State k="Trades bis jetzt" v={v.trades.length ? rp.trades.filter((t) => v.trades.some((x) => x.id === t.id)).map((t) => `${t.kind} ${t.long ? "L" : "S"} ${t.net1 >= 0 ? "+" : ""}${t.net1}`).join(" · ") : "–"} />
        </div>
        <Chart option={oneMinOption(rp, mr.step, true, mr.live)} height={360} label="1-Minuten-Kerzen mit VWAP, Delta, Trades" testid="h14-replay-1m" />
        <ReplayBar {...mr.barProps} />
        <Chart option={fiveMinOption(rp, mr.step)} height={180} label="5-Minuten-Kerzen" testid="h14-replay-5m" />
      </>}
    </Card>
  );
}
