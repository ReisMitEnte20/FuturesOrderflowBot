// LIM – V1 Limit-Einstieg an der Triggerlinie gegen Market-Einstieg (docs/LUCID_LIMIT_REGISTER.md): Antwort, Zerlegung je Ursprungssignal, chronologischer Lauf
// mit höchstens einer Position, Konten 3 MNQ fest (14/30 Tage). Nur Anzeige gespeicherter Simulationswerte – keine Orders.
import { useEffect, useState } from "react";
import { money } from "@/lib/backtestingApi";
import { limApi, limPair, limSeq, limAcc, accText, signedUsd, MARKET, type LimRun } from "@/lib/limApi";
import { Card, Chip, Seg, Table } from "./LucidFlexReport";

export interface LimState { slip: number }
type On = (x: Partial<LimState>) => void;

export function LimReport({ runId, state, onState, onBack }: { runId: string; state: LimState; onState: On; onBack: () => void }) {
  const [run, setRun] = useState<LimRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { const ac = new AbortController(); limApi.run(runId, ac.signal).then(setRun).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId]);
  if (err) return <p className="text-[12px] text-[var(--red)]">{err}</p>;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Limit-Vergleich …</p>;
  const slip = state.slip;
  const pe = limPair(run, slip, "pessimistisch"), op = limPair(run, slip, "optimistisch");
  const pairRows: [string, (p: NonNullable<typeof pe>) => string | number][] = [
    ["Ursprungssignale", (p) => p.signals],
    ["Market gefüllt / Limit gefüllt", (p) => `${p.both + p.onlyMarket} / ${p.both + p.onlyLimit}`],
    ["(1) beidseitig gefüllt: Netto Limit − Market", (p) => `${p.both} · ${signedUsd(p.bothDiff)} USD`],
    ["   davon gleicher Ausgang (nur Fill/Ziel anders)", (p) => `${p.bothSameExit} · ${signedUsd(p.bothSameExitDiff)}`],
    ["   davon Stop → Ziel durch verschobenes 2R-Ziel", (p) => `${p.stopToTarget} · ${signedUsd(p.stopToTargetDiff)}`],
    ["   davon Ziel → Stop durch verschobenes 2R-Ziel", (p) => `${p.targetToStop} · ${signedUsd(p.targetToStopDiff)}`],
    ["   davon anderer Ausgangswechsel (z. B. Sessionschluss)", (p) => `${p.otherChange} · ${signedUsd(p.otherChangeDiff)}`],
    ["   2R-Ziel verschoben (Anzahl)", (p) => p.targetShifted],
    ["(2) entgangene Gewinne (Limit ungefüllt, Market > 0)", (p) => `${p.missedWins} · ${signedUsd(-p.missedWinsUsd)} USD`],
    ["(3) vermiedene Verluste (Limit ungefüllt, Market ≤ 0)", (p) => `${p.avoidedLosses} · ${signedUsd(-p.avoidedLossesUsd)} USD`],
    ["nur Limit gefüllt", (p) => `${p.onlyLimit} · ${signedUsd(p.onlyLimitUsd)}`],
    ["Summe Market / Summe Limit", (p) => `${money(p.marketTotal)} / ${money(p.limitTotal)}`],
    ["Nettoeffekt pro ursprünglichem Signal", (p) => `${signedUsd(p.perSignal)} USD`],
    ["je gefülltem Trade: Market / Limit", (p) => `${money(p.perFilledMarket)} / ${money(p.perFilledLimit)}`],
    ["mehrdeutige Fill-Minute (Ziel evtl. vor Fill)", (p) => p.fillBarAmbiguous],
  ];
  const seqs = [limSeq(run, "Market", slip, MARKET), limSeq(run, "Limit", slip, "pessimistisch"), limSeq(run, "Limit", slip, "optimistisch")];
  const accRows = [["Market", MARKET, "Market (bisher)"], ["Limit", "pessimistisch", "Limit · Hauptregel"], ["Limit", "optimistisch", "Limit · Gegenprobe"]] as const;
  return (
    <div className="space-y-3" data-testid="lim-report">
      <div className="flex flex-wrap items-center gap-2">
        <button onClick={onBack} className="text-[13px] text-[var(--key)]">← Alle Ergebnisse</button>
        <h2 className="text-[15px] font-semibold">V1 · Limit an der Triggerlinie gegen Market-Einstieg</h2>
        <Chip>{run.runId}</Chip><Chip tone="gold">nur Simulation · bekannte Daten</Chip>
        <span data-testid="lim-verdict"><Chip tone={run.limitWins ? "gold" : undefined}>{run.verdict}</Chip></span>
        <span className="ml-auto" />
        <Seg label="Slippage" value={slip} onChange={(v) => onState({ slip: v })} testid="lim-slip"
          opts={run.config.slipTicks.map((s) => ({ key: s, label: s === 1 ? "1 Tick" : `${s} Ticks` }))} />
      </div>

      <Card title="Antwort" testid="lim-answer"><ol className="list-decimal space-y-1 pl-5 text-[13px]">{run.sentences.map((s, i) => <li key={i}>{s}</li>)}</ol></Card>

      <Card title={`Dieselben Ursprungssignale, je einzeln simuliert · 1 MNQ · ${slip} Tick${slip > 1 ? "s" : ""}`} testid="lim-pairs">
        <Table head={["", "Hauptregel (Ziel in Fill-Minute zählt nicht)", "Gegenprobe (zählt)"]}
          rows={pe && op ? pairRows.map(([l, f]) => [l, f(pe), f(op)]) : []} testid="lim-pairs-table" />
        <p className="mt-1 text-[11px] text-[var(--fg-dim)]">Limit = Triggerlinie, aktiv ab Schluss der Triggerkerze, {run.config.validityMinutes} min gültig, Fill nur bei ≥ {run.config.throughTicks} Tick Durchhandel, ohne Slippage. Ziel = 2R ab eigenem Fill.</p>
      </Card>

      <div className="grid gap-3 xl:grid-cols-2">
        <Card title={`Chronologisch, höchstens eine Position · 1 MNQ · ${slip} Tick${slip > 1 ? "s" : ""}`} testid="lim-seq">
          <Table head={["Variante", "Trades", "Netto", "je Trade", "PF", "Trefferquote", "max. Rückgang", "London / NY", "verfallen"]}
            rows={seqs.filter((x) => x).map((x) => [x!.variant === "Market" ? "Market" : `Limit · ${x!.treatment === "pessimistisch" ? "Hauptregel" : "Gegenprobe"}`, x!.trades, money(x!.net),
              money(x!.perTrade), x!.pf ?? "–", `${x!.winRate.toLocaleString("de-DE")} %`, money(x!.maxDd), `${money(x!.netLondon)} / ${money(x!.netNy)}`, x!.expired])} testid="lim-seq-table" />
        </Card>
        <Card title={`Konten ${run.config.contracts} MNQ fest, identische Starts · ${slip} Tick${slip > 1 ? "s" : ""} · bestanden / verloren / blockiert / offen`} testid="lim-acc">
          <Table head={["Variante", ...run.config.horizons.map((h) => `bis Tag ${h}`)]}
            rows={accRows.map(([v, t, l]) => [l, ...run.config.horizons.map((h) => accText(limAcc(run, v, slip, t, h)))])} testid="lim-acc-table" />
        </Card>
      </div>

      <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[12px]" data-testid="lim-details">
        <summary className="cursor-pointer text-[var(--fg-dim)]">Details: Kontrollen, Entscheidungsregel, Grenzen</summary>
        <div className="mt-2 space-y-2">
          <Table head={["Prüfung", "erwartet", "Ergebnis", ""]} rows={run.checks.map((c) => [c.name, c.expected, c.actual, c.ok ? "✓" : "✗"])} />
          <Table head={["Bedingung (vorab)", "Wert", ""]} rows={run.criteria.map((c) => [c.text, c.value, c.ok ? "✓" : "✗"])} />
          {[...run.notes, ...run.limits].map((x) => <p key={x} className="text-[var(--fg-dim)]">{x}</p>)}
        </div>
      </details>
    </div>
  );
}
