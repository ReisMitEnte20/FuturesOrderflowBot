// Startseite „LucidFlex 50K“ (docs/LUCIDFLEX_50K_RULES.md): historische Challenge-/Funded-Simulation auf NY POC V1 (Varianten A/B, 1–5 MNQ,
// Slippage 1–3 Tick, offener/realisierter Verlust). Ein Start rechnet alle Kombinationen. Nur Simulation – keine Orders, keine Verbindung zu Lucid.
import { useEffect, useRef, useState } from "react";
import { lucidApi, type LucidRunSummary } from "@/lib/lucidApi";

export const LUCID_STRATEGY = { id: "lucidflex-50k", label: "LucidFlex 50K – Challenge-Simulation (NY POC V1)" };
const lbl = "mb-0.5 block text-[11px] text-[var(--fg-faint)]";
const box = "flex h-8 items-center rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2";

export function LucidFlexStart({ strategySelect, onOpen }: { strategySelect: React.ReactNode; onOpen: (runId: string) => void }) {
  const [runs, setRuns] = useState<LucidRunSummary[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const lock = useRef(false);
  useEffect(() => { const ac = new AbortController(); lucidApi.runs(ac.signal).then(setRuns).catch(() => setRuns([])); return () => ac.abort(); }, []);
  const start = async () => {
    if (lock.current) return;
    lock.current = true; setBusy(true); setErr(null);
    try { onOpen((await lucidApi.start()).runId); } catch (e) { setErr(e instanceof Error ? e.message : String(e)); } finally { setBusy(false); lock.current = false; }
  };
  const last = runs?.[0] ?? null;
  return (
    <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,1fr)]" data-testid="lf-start">
      <section aria-label="Neue Simulation" className="space-y-2.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3">
        {strategySelect}
        <div className="grid grid-cols-2 gap-2 text-[12px]">
          <div><span className={lbl}>Profil</span><div className={box}>config/propfirms/lucidflex-50k.json</div></div>
          <div><span className={lbl}>Strategie</span><div className={box}>NY POC V1 (A) · V1 + −2R Tageslimit (B)</div></div>
          <div><span className={lbl}>Größen (Forschungsszenarien)</span><div className={box}>1 · 2 · 3 · 4 · 5 MNQ – fest, kein Aufstocken</div></div>
          <div><span className={lbl}>Slippage je Seite · Verlustprüfung</span><div className={box}>1 · 2 · 3 Tick · offen (MAE) und realisiert</div></div>
        </div>
        <p className="text-[11px] text-[var(--fg-dim)]">Jedes der 231 historischen Startdaten bekommt ein neues 50K-Konto und läuft chronologisch bis bestanden, verloren oder Datenende;
          nach dem Bestehen folgt ein neues Funded-Konto bis verloren, 5 Auszahlungen oder Datenende.</p>
        {err && <p className="text-[12px] text-[var(--red)]" role="alert">{err}</p>}
        <div className="space-y-2 border-t border-[var(--line)] pt-2.5">
          <button onClick={start} disabled={busy} data-testid="bt-start" className="h-10 w-full rounded-md bg-grad-brand text-sm font-semibold text-[var(--bg)] disabled:opacity-50">
            {busy ? "Simuliert 13.860 Konten …" : "Simulation starten"}</button>
          {last && <button onClick={() => onOpen(last.runId)} data-testid="lf-open-last" className="h-9 w-full rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
            Letztes Ergebnis öffnen · A 1 MNQ: {last.passedA1} von {last.startsA1} Startdaten bestanden</button>}
        </div>
      </section>
      <section className="space-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[12px]" data-testid="lf-rules-box">
        <h3 className="text-[14px] font-semibold text-[var(--fg)]">LucidFlex 50K – geprüfte Regeln (Lucid-Hilfeartikel)</h3>
        <dl className="grid grid-cols-[120px_minmax(0,1fr)] gap-x-3 gap-y-0.5 text-[var(--fg)]">
          <dt className="text-[var(--fg-dim)]">Ziel</dt><dd>+3.000 (53.000) · mind. 3 Handelstage</dd>
          <dt className="text-[var(--fg-dim)]">Max Loss Limit</dt><dd>2.000 EOD-Trailing (Tagesschluss, nicht intraday) · fest bei 50.100 · Hard Breach</dd>
          <dt className="text-[var(--fg-dim)]">Daily Loss Limit</dt><dd>1.200 (deine Einstellung) · Soft Breach – Rest des Tages gesperrt</dd>
          <dt className="text-[var(--fg-dim)]">Consistency</dt><dd>40 % (nur Evaluation): erforderlich = max(3.000; bester Tag / 0,4)</dd>
          <dt className="text-[var(--fg-dim)]">Funded</dt><dd>5 Tage ≥ 150 · min. 500 · 50 % Gewinn bis 2.000 · 90/10 · max. 5 Auszahlungen</dd>
          <dt className="text-[var(--fg-dim)]">Unklar</dt><dd className="text-[var(--gold)]">offene Verluste gegen DLL/MLL, DLL-Reset, Handelstag-Definition – als Annahme in beiden Varianten gerechnet</dd>
        </dl>
        {runs && runs.length > 0 && (
          <div className="border-t border-[var(--line)] pt-2">
            <span className={lbl}>Gespeicherte Läufe</span>
            {runs.slice(0, 5).map((r) => (
              <button key={r.runId} onClick={() => onOpen(r.runId)} className="flex w-full items-center gap-2 rounded px-1.5 py-1 text-left hover:bg-[var(--panel-3)]">
                <span className="mono text-[var(--fg-dim)]">{r.createdUtc.slice(0, 16).replace("T", " ")}</span>
                <span>{r.simulations.toLocaleString("de-DE")} Konten</span>
                <span className="ml-auto text-[var(--fg-dim)]">A/B 1 MNQ: {r.passedA1} / {r.passedB1} von {r.startsA1}</span>
              </button>
            ))}
          </div>
        )}
      </section>
    </div>
  );
}
