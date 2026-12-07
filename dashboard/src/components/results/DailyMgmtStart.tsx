// Backtest-Formular „Tagesmanagement & SELECTIVE TRADER V1“ (docs/DAILY_TRADE_MANAGEMENT_RULES.md): gleiche Signale/Fills wie Smart Orderflow V2,
// nur die Einstiegsentscheidung ändert sich (feste Regeln D0–D10 + ST1). Ein Start rechnet alles über alle 448 Sessions. Nur Simulation, keine Orders.
import { useEffect, useRef, useState } from "react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { dtmApi, type DtmRunSummary } from "@/lib/dtmApi";

export const DTM_STRATEGY = { id: "daily-trade-management", label: "Tagesmanagement & SELECTIVE TRADER V1 (auf Smart Orderflow V2)" };
const lbl = "mb-0.5 block text-[11px] text-[var(--fg-faint)]";

export function DailyMgmtStart({ strategySelect, onOpen }: { strategySelect: React.ReactNode; onOpen: (runId: string) => void }) {
  const [runs, setRuns] = useState<DtmRunSummary[] | null>(null);
  const [slip, setSlip] = useState(1);
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const lock = useRef(false);
  useEffect(() => { const ac = new AbortController(); dtmApi.runs(ac.signal).then(setRuns).catch(() => setRuns([])); return () => ac.abort(); }, []);
  const start = async () => {
    if (lock.current) return;
    lock.current = true; setBusy(true); setErr(null);
    try { onOpen((await dtmApi.start(slip)).runId); } catch (e) { setErr(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); lock.current = false; }
  };
  const seg = (on: boolean) => cn("flex-1 rounded-md text-[12px] transition-colors duration-150", on ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg)]");
  const last = runs?.[0] ?? null;
  return (
    <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,1fr)]" data-testid="dtm-start">
      <section aria-label="Neuer Backtest" className="space-y-2.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3">
        {strategySelect}
        <div className="grid grid-cols-2 gap-2 text-[12px]">
          <div><span className={lbl}>Umfang</span><div className="flex h-8 items-center rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2">alle 448 Sessions · 7 Konfigurationen × 12 Regeln</div></div>
          <div><span className={lbl}>Positionsgröße</span><div className="flex h-8 items-center rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2">1 MNQ · max. 1 Position</div></div>
        </div>
        <div><span className={lbl}>Slippage je Seite</span>
          <div className="flex h-8 gap-1" role="group" aria-label="Slippage">
            {[1, 2, 3].map((s) => <button key={s} onClick={() => setSlip(s)} aria-pressed={slip === s} className={seg(slip === s)}>{s} Tick</button>)}
          </div></div>
        {err && <p className="text-[12px] text-[var(--red)]" role="alert">{err}</p>}
        <div className="space-y-2 border-t border-[var(--line)] pt-2.5">
          <button onClick={start} disabled={busy} data-testid="bt-start" className="h-10 w-full rounded-md bg-grad-brand text-sm font-semibold text-[var(--bg)] disabled:opacity-50">
            {busy ? "Rechnet 448 Sessions, 84 Regel-Zellen, Bootstrap (ca. 10 min) …" : "Backtest starten"}</button>
          {last && <button onClick={() => onOpen(last.runId)} data-testid="dtm-open-last" className="h-9 w-full rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
            Letztes Ergebnis öffnen · {last.improves} von {last.comparisons} Vergleichen verbessern</button>}
        </div>
      </section>
      <section className="space-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[12px]" data-testid="dtm-rules-box">
        <h3 className="text-[14px] font-semibold text-[var(--fg)]">Feste Tagesregeln (vor dem Lauf festgelegt)</h3>
        <dl className="grid grid-cols-[52px_minmax(0,1fr)] gap-x-3 gap-y-0.5 text-[var(--fg)]">
          <dt className="text-[var(--fg-dim)]">D0</dt><dd>keine Begrenzung (NY POC V1 unverändert als Benchmark)</dd>
          <dt className="text-[var(--fg-dim)]">D1–D3</dt><dd>max. 2 / 3 Trades pro Tag · max. 2 pro Session</dd>
          <dt className="text-[var(--fg-dim)]">D4 / D8</dt><dd>Schluss nach 2 Gewinnern / 2 Verlusten in Folge</dd>
          <dt className="text-[var(--fg-dim)]">D5–D7</dt><dd>≥ 2 Trades und +2R · +2R · +3R → Schluss</dd>
          <dt className="text-[var(--fg-dim)]">D9 / D10</dt><dd>−2R → Schluss · Tageshoch ≥ +2R, dann 1R Rückgang → Schluss</dd>
          <dt className="text-[var(--fg-dim)]">ST1</dt><dd>SELECTIVE TRADER V1: max. 3/Tag, 2 Gewinner oder 2 Verluste in Folge → Schluss, ≥ 2 Trades und +2R → Schluss, −2R Tageslimit</dd>
          <dt className="text-[var(--fg-dim)]">1R</dt><dd>Median des geplanten Risikos der letzten 50 Signale vor dem Tag – innerhalb des Tages fest</dd>
        </dl>
        {runs && runs.length > 0 && (
          <div className="border-t border-[var(--line)] pt-2">
            <span className={lbl}>Gespeicherte Läufe</span>
            {runs.slice(0, 5).map((r) => (
              <button key={r.runId} onClick={() => onOpen(r.runId)} className="flex w-full items-center gap-2 rounded px-1.5 py-1 text-left hover:bg-[var(--panel-3)]">
                <span className="mono text-[var(--fg-dim)]">{r.createdUtc.slice(0, 16).replace("T", " ")}</span>
                <span>V1 {money(r.v1Net, 0)} → ST1 {money(r.v1St1Net, 0)}</span>
                <span className="ml-auto text-[var(--fg-dim)]">{r.improves}/{r.comparisons} verbessern</span>
              </button>
            ))}
          </div>
        )}
      </section>
    </div>
  );
}
