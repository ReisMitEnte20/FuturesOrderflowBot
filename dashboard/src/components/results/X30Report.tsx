// Variantenstudie X30 – eigener Tagesstopp, Ausstieg, Größe (docs/LUCID_X30_REGISTER.md). Antwort, Wirkung des Tagesstopps auf B/R2, vorab gewählte Variante in der
// Prüfung gegen A/R0 · B/R0 · B/R2, Bestenliste der Entwicklung, Mittel je Dimension. Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { useEffect, useState } from "react";
import { money } from "@/lib/backtestingApi";
import { x30Api, xRow, plbN, dimMean, REF_NAMES, type X30Run } from "@/lib/x30Api";
import { Card, Chip, Seg, Table } from "./LucidFlexReport";

export interface X30State { slip: number }
type On = (x: Partial<X30State>) => void;

export function X30Report({ runId, state, onState, onBack }: { runId: string; state: X30State; onState: On; onBack: () => void }) {
  const [run, setRun] = useState<X30Run | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { const ac = new AbortController(); x30Api.run(runId, ac.signal).then(setRun).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId]);
  if (err) return <p className="text-[12px] text-[var(--red)]">{err}</p>;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Variantenstudie …</p>;
  const slip = state.slip;
  const fin = (k: string, h: number) => xRow(run.final, k, slip, h, "Prüfung");
  const refs = ["A-E0-F3-D0", "B-E0-F3-D0", "B-E0-R450-D0", run.selected].filter((k, i, a) => a.indexOf(k) === i);
  const s12 = Math.min(slip, 2);
  return (
    <div className="space-y-3" data-testid="x30-report">
      <div className="flex flex-wrap items-center gap-2">
        <button onClick={onBack} className="text-[13px] text-[var(--key)]">← Alle Ergebnisse</button>
        <h2 className="text-[15px] font-semibold">Variantenstudie X30 · {run.variants} Varianten · LucidFlex 50K</h2>
        <Chip>{run.runId}</Chip><Chip tone="gold">nur Simulation · bekannte Daten</Chip>
        <span data-testid="x30-verdict"><Chip tone={run.candidate ? "gold" : undefined}>{run.verdict}</Chip></span>
        <span className="ml-auto" />
        <Seg label="Slippage" value={slip} onChange={(v) => onState({ slip: v })} testid="x30-slip"
          opts={[...run.config.slipTicks, run.config.stressSlip].map((s) => ({ key: s, label: s === 1 ? "1 Tick" : `${s} Ticks${s === run.config.stressSlip ? " (Stress)" : ""}` }))} />
      </div>

      <Card title="Antwort" testid="x30-answer"><ol className="list-decimal space-y-1 pl-5 text-[13px]">{run.sentences.map((s, i) => <li key={i}>{s}</li>)}</ol></Card>

      <Card title={`Eigener Tagesstopp bei B/R2 (V1 + OIP-P, ≤ 450 USD je Trade) · 30 Tage · ${s12} Tick${s12 > 1 ? "s" : ""}`} testid="x30-daystop">
        <Table head={["Tagesstopp", "alle Starts: bestanden / verloren / festgefahren", "Prüfung ab 01.08.", "größter Tagesverlust", "gesperrte Signale"]}
          rows={run.config.dayStops.map((d) => { const k = `B-E0-R450-D${d}`; const a = xRow(run.rows, k, s12, 30, "alle"); const t = xRow(run.rows, k, s12, 30, "Prüfung");
            return [d === 0 ? "keiner (bisher)" : `${d} USD`, plbN(a), plbN(t), a ? `${money(a.worstDay)} USD` : "–", a?.dayStopSkips ?? 0]; })} testid="x30-daystop-table" />
        <ul className="mt-1.5 space-y-0.5 text-[11.5px] text-[var(--fg-dim)]">{run.dayStopExample.map((x) => <li key={x}>{x}</li>)}</ul>
      </Card>

      <Card title={`Vorab gewählte Variante in der Prüfung (Start ab ${run.config.testStartsFrom}) · ${slip} Tick${slip > 1 ? "s" : ""} · bestanden / verloren / festgefahren`} testid="x30-final">
        <Table head={["Modell", ...run.config.horizons.map((h) => `${h} Tage`), "größter Tagesverlust", "Median Tage bis Pass (30 T.)"]}
          rows={refs.map((k) => { const r30 = fin(k, 30); return [k === run.selected ? <b key="s">Auswahl: {r30?.label}</b> : REF_NAMES[k] ?? k, ...run.config.horizons.map((h) => plbN(fin(k, h))),
            r30 ? `${money(r30.worstDay)} USD` : "–", r30?.medianPassCal?.toLocaleString("de-DE") ?? "–"]; })} testid="x30-final-table" />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Gleiche Starts für alle Zeilen ({run.testStarts30} bei 30 Tagen). Auswahl nur auf Fenstern bis {run.config.devEndsBy} ({run.devStarts30} Starts) – die Prüfung wurde dafür nicht angesehen.</p>
      </Card>

      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Bestenliste Entwicklung (Punktzahl = Pässe − 3 × verloren − festgefahren)" testid="x30-scores">
          <Table head={["#", "Variante", "Punkte", "Pässe", "verloren", "festgefahren", "größter Tag"]}
            rows={run.scores.slice(0, 10).map((s, i) => [i + 1, s.label, s.score, s.passed, s.lost, s.blocked, money(s.worstDay)])} testid="x30-scores-table" />
        </Card>
        <Card title={`Was bringt jede Stellschraube? Mittel über alle Varianten, alle Starts, 30 Tage, ${s12} Tick${s12 > 1 ? "s" : ""}`} testid="x30-dims">
          <Table head={["Stellschraube", "Ø bestanden", "Ø verloren", "Ø festgefahren"]}
            rows={[["E0", "Ausstieg: Ziel 2R"], ["E1", "Ausstieg: Trailing ab +1R"], ["E2", "Ausstieg: 2R max. 30 min"], ["F3", "Größe: 3 MNQ"], ["F5", "Größe: 5 MNQ"], ["R300", "Größe: ≤ 300 USD"],
              ["R450", "Größe: ≤ 450 USD"], ["R600", "Größe: ≤ 600 USD"], ["D0", "kein Tagesstopp"], ["D450", "Tagesstopp 450"], ["D600", "Tagesstopp 600"], ["D900", "Tagesstopp 900"]]
              .map(([t, l]) => { const m = dimMean(run.rows, t, s12, 30); return [l, m.passed, m.lost, m.blocked]; })} testid="x30-dims-table" />
        </Card>
      </div>

      <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[12px]" data-testid="x30-details">
        <summary className="cursor-pointer text-[var(--fg-dim)]">Details: Kontrollen, Erfolgskriterium, Grenzen</summary>
        <div className="mt-2 space-y-2">
          <Table head={["Prüfung", "erwartet", "Ergebnis", ""]} rows={run.checks.map((c) => [c.name, c.expected, c.actual, c.ok ? "✓" : "✗"])} />
          <Table head={["Erfolgskriterium (vorab)", "Wert", ""]} rows={run.criteria.map((c) => [c.text, c.value, c.ok ? "✓" : "✗"])} />
          {[...run.limits, ...run.notes].map((x) => <p key={x} className="text-[var(--fg-dim)]">{x}</p>)}
        </div>
      </details>
    </div>
  );
}
