// Startseite „LucidFlex Intelligent Trader V1“ (docs/LUCIDFLEX_INTELLIGENT_TRADER.md): vorab festgelegte Szenarien (Risiko R0–R4, Consistency C0–C4,
// Auszahlung P0–P3) auf unveränderten NY-POC-V1-Signalen. Ein Start rechnet Audit, Szenarien, Stress und Monte Carlo. Nur Simulation.
import { useEffect, useRef, useState } from "react";
import { traderApi, type TrRunSummary } from "@/lib/traderApi";
import { l21Api, type L21RunSummary } from "@/lib/l21Api";
import { e30Api, type E30RunSummary } from "@/lib/e30Api";
import { lv3Api, type V3RunSummary } from "@/lib/lv3Api";
import { cs1Api, type CsRunSummary } from "@/lib/cs1Api";

export const TRADER_STRATEGY = { id: "lucidflex-trader", label: "LucidFlex Intelligent Trader V1 – Evaluation/Funded (NY POC V1)" };
const lbl = "mb-0.5 block text-[11px] text-[var(--fg-faint)]";
const box = "flex h-8 items-center rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2";

export function LucidTraderStart({ strategySelect, onOpen, onOpen21, onOpenE30, onOpenV3, onOpenCs }: { strategySelect: React.ReactNode; onOpen: (runId: string) => void; onOpen21?: (runId: string) => void;
  onOpenE30?: (runId: string) => void;
  onOpenV3?: (runId: string) => void; onOpenCs?: (runId: string) => void }) {
  const [runs, setRuns] = useState<TrRunSummary[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const lock = useRef(false);
  useEffect(() => { const ac = new AbortController(); traderApi.runs(ac.signal).then(setRuns).catch(() => setRuns([])); return () => ac.abort(); }, []);
  const [runs21, setRuns21] = useState<L21RunSummary[] | null>(null);
  useEffect(() => { const ac = new AbortController(); l21Api.runs(ac.signal).then(setRuns21).catch(() => setRuns21([])); return () => ac.abort(); }, []);
  const [runsE30, setRunsE30] = useState<E30RunSummary[] | null>(null);
  useEffect(() => { const ac = new AbortController(); e30Api.runs(ac.signal).then(setRunsE30).catch(() => setRunsE30([])); return () => ac.abort(); }, []);
  const startE30 = async () => {
    if (lock.current || !onOpenE30) return;
    lock.current = true; setBusy(true); setErr(null);
    try { onOpenE30((await e30Api.start()).runId); } catch (e) { setErr(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); lock.current = false; }
  };
  const [runsV3, setRunsV3] = useState<V3RunSummary[] | null>(null);
  useEffect(() => { const ac = new AbortController(); lv3Api.runs(ac.signal).then(setRunsV3).catch(() => setRunsV3([])); return () => ac.abort(); }, []);
  const [runsCs, setRunsCs] = useState<CsRunSummary[] | null>(null);
  useEffect(() => { const ac = new AbortController(); cs1Api.runs(ac.signal).then(setRunsCs).catch(() => setRunsCs([])); return () => ac.abort(); }, []);
  const startCs = async () => {
    if (lock.current || !onOpenCs) return;
    lock.current = true; setBusy(true); setErr(null);
    try { onOpenCs((await cs1Api.start()).runId); } catch (e) { setErr(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); lock.current = false; }
  };
  const startV3 = async () => {
    if (lock.current || !onOpenV3) return;
    lock.current = true; setBusy(true); setErr(null);
    try { onOpenV3((await lv3Api.start()).runId); } catch (e) { setErr(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); lock.current = false; }
  };
  const start21 = async () => {
    if (lock.current || !onOpen21) return;
    lock.current = true; setBusy(true); setErr(null);
    try { onOpen21((await l21Api.start()).runId); } catch (e) { setErr(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); lock.current = false; }
  };
  const start = async () => {
    if (lock.current) return;
    lock.current = true; setBusy(true); setErr(null);
    try { onOpen((await traderApi.start()).runId); } catch (e) { setErr(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); lock.current = false; }
  };
  const last = runs?.[0] ?? null;
  return (
    <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,1fr)]" data-testid="lt-start">
      <section aria-label="Neue Simulation" className="space-y-2.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3">
        {strategySelect}
        <div className="grid grid-cols-2 gap-2 text-[12px]">
          <div><span className={lbl}>Szenarien (vorab festgelegt)</span><div className={box}>config/propfirms/lucidflex-intelligent-trader.json</div></div>
          <div><span className={lbl}>Signale</span><div className={box}>NY POC V1 unverändert · A / B (D9) / S (ST1)</div></div>
          <div><span className={lbl}>Risiko · Consistency · Auszahlung</span><div className={box}>R0–R4 · C0–C4 · P0–P3</div></div>
          <div><span className={lbl}>Offene Verluste</span><div className={box}>sicher · höchstens · nur realisiert</div></div>
        </div>
        <p className="text-[11px] text-[var(--fg-dim)]">Jedes historische Startdatum bekommt ein neues 50K-Konto (Evaluation → Funded → Auszahlungen). Zusätzlich: Reproduktion des alten Laufs, Audit,
          ein durchgehendes Konto, Stresstests und 10.000 Monte-Carlo-Pfade je Methode.</p>
        {err && <p className="text-[12px] text-[var(--red)]" role="alert">{err}</p>}
        <div className="space-y-2 border-t border-[var(--line)] pt-2.5">
          <button onClick={start} disabled={busy} data-testid="bt-start" className="h-10 w-full rounded-md bg-grad-brand text-sm font-semibold text-[var(--bg)] disabled:opacity-50">
            {busy ? "Simuliert …" : "Simulation starten"}</button>
          {last && <button onClick={() => onOpen(last.runId)} data-testid="lt-open-last" className="h-9 w-full rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
            Letztes Ergebnis öffnen · {last.scenarios} Szenarien · {last.simulations.toLocaleString("de-DE")} Konten</button>}
        </div>
        {onOpenE30 && (
          <div className="space-y-2 border-t border-[var(--line)] pt-2.5" data-testid="e30-start-box">
            <p className="text-[12px] text-[var(--fg)]"><b>Eval30</b> · 30 Kalendertage, LucidFlex 50K (Pro separat): V1 / V1 + OIP-P × 3 MNQ / 300 / 450 USD Risiko je Trade,
              identische Startfenster, Regeln vorab in docs/LUCID_EVAL30_FREEZE.md.</p>
            <div className="flex gap-2">
              <button onClick={startE30} disabled={busy} data-testid="e30-run" className="h-9 flex-1 rounded-md border border-[var(--line-2)] text-[13px] text-[var(--fg)] disabled:opacity-50">Eval30-Lauf starten</button>
              {runsE30?.[0] && <button onClick={() => onOpenE30(runsE30[0].runId)} data-testid="e30-open-last" className="h-9 flex-1 rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
                Eval30 öffnen · {runsE30[0].headline}</button>}
            </div>
          </div>
        )}
        {onOpen21 && (
          <div className="space-y-2 border-t border-[var(--line)] pt-2.5" data-testid="l21-start-box">
            <p className="text-[12px] text-[var(--fg)]"><b>21 Kalendertage</b> · V1 gegen V1 + Ergänzung „Erster Pullback nach Eröffnungsimpuls“ (mit/ohne Delta), feste Startfenster,
              Regeln vorab in docs/LUCID_21D_FREEZE.md.</p>
            <div className="flex gap-2">
              <button onClick={start21} disabled={busy} data-testid="l21-run" className="h-9 flex-1 rounded-md border border-[var(--line-2)] text-[13px] text-[var(--fg)] disabled:opacity-50">21-Tage-Lauf starten</button>
              {runs21?.[0] && <button onClick={() => onOpen21(runs21[0].runId)} data-testid="l21-open-last" className="h-9 flex-1 rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
                21-Tage-Ergebnis öffnen · {runs21[0].verdict}</button>}
            </div>
          </div>
        )}
        {onOpenCs && (
          <div className="space-y-2 border-t border-[var(--line)] pt-2.5" data-testid="cs1-start-box">
            <p className="text-[12px] text-[var(--fg)]"><b>Orderflow Confluence Scalper V1</b> · ein Einstieg nach 2 bzw. 3 unabhängigen Bestätigungen (A Absorption, B Divergenz,
              C 4RxV, D ohne Fortschritt), Stop 40 / Ziel 40–60 Ticks, Konten 10–30 MNQ (nur Evaluation). Regeln vorab in docs/CONFLUENCE_SCALPER_V1_FREEZE.md.</p>
            <div className="flex flex-wrap gap-2">
              <button onClick={startCs} disabled={busy} data-testid="cs1-run" className="h-9 flex-1 rounded-md border border-[var(--line-2)] text-[13px] text-[var(--fg)] disabled:opacity-50">Scalper-Lauf starten</button>
              {runsCs?.[0] && <button onClick={() => onOpenCs(runsCs[0].runId)} data-testid="cs1-open-last" className="h-9 flex-1 rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
                Scalper-Ergebnis öffnen · v{runsCs[0].version} · H2 E2 {runsCs[0].netH2E2.toLocaleString("de-DE")} USD (1 MNQ)</button>}
            </div>
          </div>
        )}
        {onOpenV3 && (
          <div className="space-y-2 border-t border-[var(--line)] pt-2.5" data-testid="v3-start-box">
            <p className="text-[12px] text-[var(--fg)]"><b>Adaptive Trader V3</b> · Tagessteuerung D0–D5 (Gewinnstopp statt Pauschallimit) × V1 / +OIP / +OIP Δ, Konten 3–60 Tage,
              Robustheit. Regeln vorab in docs/LUCID_V3_FREEZE.md.</p>
            <div className="flex gap-2">
              <button onClick={startV3} disabled={busy} data-testid="v3-run" className="h-9 flex-1 rounded-md border border-[var(--line-2)] text-[13px] text-[var(--fg)] disabled:opacity-50">V3-Lauf starten</button>
              {runsV3?.[0] && <button onClick={() => onOpenV3(runsV3[0].runId)} data-testid="v3-open-last" className="h-9 flex-1 rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
                V3-Ergebnis öffnen · {runsV3[0].robust === 0 ? "keine robuste Verbesserung" : `${runsV3[0].robust} robust`}</button>}
            </div>
          </div>
        )}
      </section>
      <section className="space-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[12px]" data-testid="lt-rules-box">
        <h3 className="text-[14px] font-semibold text-[var(--fg)]">Evaluation Mode · Funded Mode</h3>
        <dl className="grid grid-cols-[120px_minmax(0,1fr)] gap-x-3 gap-y-0.5 text-[var(--fg)]">
          <dt className="text-[var(--fg-dim)]">Gleiche Signale</dt><dd>beide Modi nutzen dieselbe Signal-Engine; nur Risiko-/Tagesregeln unterscheiden sich</dd>
          <dt className="text-[var(--fg-dim)]">Bestehen</dt><dd>nach jedem Trade geprüft · danach keine neuen Trades · Ziel ohne Consistency ist kein Bestehen</dd>
          <dt className="text-[var(--fg-dim)]">14 Tage</dt><dd>nur Bewertungsziel – kein Erzwingen, kein Nachjagen, keine Größenerhöhung</dd>
          <dt className="text-[var(--fg-dim)]">Größe</dt><dd>kein Martingale, kein Nachkaufen, keine automatische Maximalgröße; Trade entfällt, wenn 1 Kontrakt das Budget übersteigt</dd>
          <dt className="text-[var(--fg-dim)]">Unklar</dt><dd className="text-[var(--gold)]">offene Verluste gegen DLL/MLL, DLL-Reset, Handelstag – als getrennte Szenarien gerechnet</dd>
        </dl>
        {runs && runs.length > 0 && (
          <div className="border-t border-[var(--line)] pt-2">
            <span className={lbl}>Gespeicherte Läufe</span>
            {runs.slice(0, 5).map((r) => (
              <button key={r.runId} onClick={() => onOpen(r.runId)} className="flex w-full items-center gap-2 rounded px-1.5 py-1 text-left hover:bg-[var(--panel-3)]">
                <span className="mono text-[var(--fg-dim)]">{r.createdUtc.slice(0, 16).replace("T", " ")}</span>
                <span>{r.simulations.toLocaleString("de-DE")} Konten</span>
                <span className="ml-auto text-[var(--fg-dim)]">{r.mcPaths.toLocaleString("de-DE")} MC-Pfade</span>
              </button>
            ))}
          </div>
        )}
      </section>
    </div>
  );
}
