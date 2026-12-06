// Backtest-Formular „Fehlausbruch – Orderflow am 1m-Schluss“: kompakt (Strategie, Datenquelle, Zeitraum, Session), auswertbare
// Session-Tage je Variante aus dem Inventar, eine Zeile Charttypen/Kosten, Einstellungen eingeklappt. Start öffnet das neue Ergebnis.
import { useEffect, useRef, useState } from "react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { ofvApi, type DataInventory, type OfRunSummary, type OfSession } from "@/lib/ofvApi";

export const OFV_STRATEGY = { id: "ofv-fehlausbruch-1m", label: "Fehlausbruch – Orderflow am 1m-Schluss (448 Session-Tage)" };

export function OrderflowVariantStart({ strategySelect, onOpen }: { strategySelect: React.ReactNode; onOpen: (runId: string, session: OfSession) => void }) {
  const [inv, setInv] = useState<DataInventory | null>(null);
  const [runs, setRuns] = useState<OfRunSummary[] | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [session, setSession] = useState<OfSession>("Beide");
  const [adv, setAdv] = useState(false);
  const [busy, setBusy] = useState(false);
  const lock = useRef(false);
  useEffect(() => {
    const ac = new AbortController();
    ofvApi.inventory(ac.signal).then(setInv).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    ofvApi.runs(ac.signal).then(setRuns).catch(() => setRuns([]));
    return () => ac.abort();
  }, []);
  const last = runs?.[0] ?? null;
  const [fee, setFee] = useState<number | null>(null);
  useEffect(() => { if (last) ofvApi.run(last.runId).then((r) => setFee(r.feePerSide)).catch(() => setFee(null)); }, [last?.runId]); // eslint-disable-line react-hooks/exhaustive-deps
  const start = async () => {
    if (lock.current) return;
    lock.current = true; setBusy(true); setErr(null);
    try { const r = await ofvApi.start(); onOpen(r.runId, session); }
    catch (e) { setErr(e instanceof Error ? e.message : String(e)); }
    finally { setBusy(false); lock.current = false; }
  };
  const days = session === "London" ? inv?.london : session === "NewYork" ? inv?.newYork : inv?.sessions;
  return (
    <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,1fr)]" data-testid="ofv-start">
      <section aria-label="Neuer Backtest" className="space-y-2.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3">
        {strategySelect}
        <div><span className="mb-0.5 block text-[11px] text-[var(--fg-faint)]">Daten</span>
          <div className="flex h-8 items-center rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]">ATAS-Collections · 1m-Kerzen + Original-1m-Footprint</div></div>
        <div className="grid grid-cols-2 gap-2">
          <div><span className="mb-0.5 block text-[11px] text-[var(--fg-faint)]">Zeitraum</span>
            <div className="flex h-8 items-center rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]" title="Alle Session-Tage des Datenbestands (London bis 24.11., New York bis 18.11.)">02.01.–24.11.2026</div></div>
          <div><span className="mb-0.5 block text-[11px] text-[var(--fg-faint)]">Session</span>
            <div className="flex h-8 gap-1" role="group" aria-label="Session" data-testid="ofv-start-session">
              {(["London", "NewYork", "Beide"] as OfSession[]).map((s) => (
                <button key={s} onClick={() => setSession(s)} aria-pressed={session === s}
                  className={cn("flex-1 rounded-md text-[12px]", session === s ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg)]")}>{s === "NewYork" ? "New York" : s === "Beide" ? "beide" : s}</button>
              ))}
            </div></div>
        </div>
        <div className="rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-3 py-2 text-[12px] text-[var(--fg)]" data-testid="run-basis">
          Rechnet auf <b>5m Level · 1m Bestätigung + Footprint</b> · Entscheidung am 1m-Schluss, Einstieg Open der nächsten 1m-Kerze · Kosten <b>{fee != null ? `${money(fee)} USD je Seite` : "Gebührenprofil MNQ"} · 1 Tick Slippage</b> (Stress 2 Ticks; Werte aus config/fees)
        </div>
        <button onClick={() => setAdv((a) => !a)} aria-expanded={adv} className="text-[12px] text-[var(--key)]">{adv ? "▾ Einstellungen" : "▸ Einstellungen"}</button>
        {adv && (
          <ul className="list-disc space-y-0.5 border-t border-[var(--line)] pl-5 pt-2 text-[12px] text-[var(--fg)]">
            <li>Stop: Extrem der Signalkerze ∓ 1 Tick · Ziel 2R ab Fill · Stop vor Ziel bei mehrdeutiger Kerze</li>
            <li>1 MNQ, höchstens eine Position · Close-Out 5 min vor Sessionende (config/sessions)</li>
            <li>Levels: letztes geschlossenes 5m-Level und 15-min-Opening-Range (V3-Vergleich) · je 5 Varianten, vorab festgelegt (docs/ORDERFLOW_1M_VARIANTS.md)</li>
          </ul>
        )}
        {err && <p className="text-[12px] text-[var(--red)]" role="alert">{err}</p>}
        <div className="space-y-2 border-t border-[var(--line)] pt-2.5">
          <button onClick={start} disabled={busy} data-testid="bt-start" className="h-10 w-full rounded-md bg-grad-brand text-sm font-semibold text-[var(--bg)] disabled:opacity-50">
            {busy ? "Rechnet alle Varianten (ca. 2 Minuten) …" : "Backtest starten"}</button>
          {last && <button onClick={() => onOpen(last.runId, session)} data-testid="ofv-open-last" className="h-9 w-full rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
            Gespeichertes Ergebnis mit denselben Regeln öffnen ({last.createdUtc.slice(0, 16).replace("T", " ")} UTC)</button>}
        </div>
      </section>
      <section className="space-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="ofv-inventory">
        <h3 className="text-[14px] font-semibold text-[var(--fg)]">Auswertbare Session-Tage je Variante</h3>
        {!inv ? <p className="text-[12px] text-[var(--fg-dim)]">{err ? "Datenbestand nicht geladen." : "Lade Datenbestand …"}</p> : (
          <>
            <table className="w-full text-[13px]"><tbody>
              {inv.perVariant.map((v) => {
                const n = session === "Beide" ? v.usable : v.usable === inv.sessions ? (session === "London" ? inv.london : inv.newYork) : 0;
                return (
                  <tr key={v.kind} className="border-t border-[var(--line)] first:border-t-0">
                    <td className="py-1.5 pr-2 text-[var(--fg)]">{v.kind}</td>
                    <td className={cn("mono whitespace-nowrap pr-2 font-semibold", n === 0 ? "text-[var(--gold)]" : "text-[var(--fg)]")}>{n} von {days}</td>
                    <td className="text-[12px] text-[var(--fg-dim)]">{v.note}</td>
                  </tr>
                );
              })}
            </tbody></table>
            <p className="text-[12px] text-[var(--fg-dim)]">Quelle: {inv.source} · Herleitung: {inv.doc}. 1m-Footprint je Preis gegen ATAS-Serverhistorie geprüft (5m: 275 von 276 Bars identisch).</p>
          </>
        )}
      </section>
    </div>
  );
}
