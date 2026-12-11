// POI-Pullback V1 auf echten Ticks: Trichter, Vergleich Baseline vs. Hauptmodell (gespeicherte Werte) und Kandidaten mit Replay-Link.
import type { MtfRunResult } from "@/lib/mtfApi";

const btn = "h-[24px] rounded border border-[var(--cyan)] px-2 text-[11px] text-[var(--cyan)]";
const hms = (iso: string | null | undefined) => (iso ? new Date(iso).toISOString().slice(11, 19) : "–");
const money = (v: number | null | undefined) => (v == null ? "–" : v.toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 }));

export function PoiPullbackPanel({ run, cand, onSetup }: { run: MtfRunResult; cand: number | null; onSetup?: (runId: string, kv: Record<string, string | null>) => void }) {
  const p = run.poiPullback!;
  const open = (id: number) => onSetup?.(run.runId, { sid: String(id), sat: null });
  return (
    <section className="space-y-3 rounded-lg border border-[var(--gold)] bg-[var(--panel)] p-3 text-[12px]" data-testid="pp-panel">
      <div><b className="text-[13px] text-[var(--fg)]">{p.rule} {p.version} · {p.variant}</b>
        <div className="text-[11px] text-[var(--fg-dim)]">{p.testModel}</div></div>
      <div className="grid gap-3 xl:grid-cols-2">
        <table className="w-full text-[11px]" data-testid="pp-funnel"><tbody>
          {p.funnel.map((f) => <tr key={f.step}><td className="pr-2 text-[var(--fg)]">{f.step}</td><td className="mono pr-2 text-right font-semibold">{f.count}</td><td className="text-[var(--fg-faint)]">{f.note}</td></tr>)}
        </tbody></table>
        <table className="w-full text-[11px]" data-testid="pp-compare">
          <thead><tr className="text-[var(--fg-faint)]"><th className="text-left">Modell</th><th>Trades</th><th>+/−</th><th>Netto 1 Tick</th><th>Ø</th><th>Max DD</th><th>Netto 2 Ticks</th></tr></thead>
          <tbody>{p.comparison.map((c) => <tr key={c.model}><td className="pr-2">{c.model}</td><td className="mono text-right">{c.trades}</td><td className="mono text-right">{c.wins}/{c.losses}</td>
            <td className={`mono text-right ${c.netPnL >= 0 ? "text-[var(--key)]" : "text-[var(--red)]"}`}>{money(c.netPnL)}</td><td className="mono text-right">{money(c.avgPerTrade)}</td>
            <td className="mono text-right">{money(c.maxDrawdown)}</td><td className="mono text-right">{c.model.includes("Konto") ? "–" : money(c.netPnLSlip2)}</td></tr>)}</tbody>
        </table>
      </div>
      {(p.droppedWinners.length > 0 || p.droppedLosers.length > 0) && <div className="text-[11px]" data-testid="pp-dropped">
        <b>Vom Hauptmodell aussortiert:</b> Gewinner {p.droppedWinners.length}, Verlierer {p.droppedLosers.length}
        <ul className="list-disc pl-4 text-[var(--fg-dim)]">{[...p.droppedWinners, ...p.droppedLosers].map((x) => <li key={x}>{x}</li>)}</ul></div>}
      <ul className="list-disc pl-4 text-[11px] text-[var(--fg-dim)]" data-testid="pp-missing">{p.missing.map((m) => <li key={m}>{m}</li>)}</ul>
      <div className="max-h-[320px] overflow-y-auto">
        <table className="w-full text-[11px]" data-testid="pp-cases">
          <thead className="sticky top-0 bg-[var(--panel)] text-[var(--fg-faint)]"><tr><th>#</th><th>Richtung</th><th>Kontakt</th><th>Zone</th><th>Gegenkerzen</th><th>Ergebnis</th><th></th></tr></thead>
          <tbody>{p.cases.map((c) => <tr key={c.id} className={c.id === cand ? "bg-[var(--panel-3)]" : ""} data-testid={`pp-case-${c.id}`}>
            <td className="mono">{c.id === cand ? "▶ " : ""}{c.id}</td><td>{c.direction} {c.situation}</td><td className="mono">{hms(c.contactBarStart)}</td><td>{c.zoneLabels.join(", ")}</td>
            <td className="mono text-center">{c.counters.length}</td><td className="text-[var(--fg-dim)]">{c.sentence}</td>
            <td><button className={btn} onClick={() => open(c.id)} data-testid={`pp-open-${c.id}`}>Replay</button></td></tr>)}</tbody>
        </table>
      </div>
    </section>
  );
}
