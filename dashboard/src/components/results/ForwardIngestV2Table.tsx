// Import v2 (Zusatzbewertung): je Vorwärtssession v1-Status (eingefrorenes Register, maßgeblich) neben der v2-Bewertung über alle
// Aufnahmedateien. Nur Anzeige + Neuberechnung der v2-Datei; das Register wird nie verändert. Keine Orders.
import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";
import { forwardV2Api, v2Head, v2Row, type V2Envelope } from "@/lib/forwardV2";

const btn = "h-7 rounded border border-[var(--line-2)] px-2 text-[12px] text-[var(--fg)] disabled:opacity-40";
const dDE = (iso: string) => `${iso.slice(8, 10)}.${iso.slice(5, 7)}.`;

export function ForwardIngestV2Table() {
  const [env, setEnv] = useState<V2Envelope | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [all, setAll] = useState(false);
  useEffect(() => {
    const ac = new AbortController();
    forwardV2Api.compare(ac.signal).then(setEnv).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); });
    return () => ac.abort();
  }, []);
  const run = () => { setBusy(true); setErr(null); forwardV2Api.run().then(setEnv).catch((e) => setErr(String(e?.message ?? e))).finally(() => setBusy(false)); };

  const rep = env?.report ?? null;
  const head = v2Head(rep);
  const rows = (rep?.rows ?? []).map(v2Row);
  const shown = all ? rows : rows.filter((r) => r.diff !== "gleich" || r.v2 !== "keine Daten");
  return (
    <div className="space-y-1 rounded border border-[var(--line)] p-2" data-testid="fw-v2">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="text-[13px] font-semibold text-[var(--fg)]">Import v2 (Zusatzbewertung)</h3>
        <span className="text-[11px] text-[var(--gold)]" data-testid="fw-v2-authority">maßgeblich bleibt v1 (eingefrorenes Register) – v2 ändert weder Register noch Konto</span>
        <span className={cn("text-[11px]", head.tone === "ok" ? "text-[var(--fg-dim)]" : "text-[var(--gold)]")} data-testid="fw-v2-head">{env && !rep ? env.hint : head.text}</span>
        <label className="ml-auto flex items-center gap-1 text-[11px] text-[var(--fg-dim)]"><input type="checkbox" checked={all} onChange={(e) => setAll(e.target.checked)} />auch Sessions ohne Daten</label>
        <button className={btn} onClick={run} disabled={busy} data-testid="fw-v2-run" title="Rechnet v2 neu und schreibt nur forward-ingest-v2.json (nur lokal)">{busy ? "rechnet …" : "v2 neu berechnen"}</button>
      </div>
      {err && <p className="text-[11px] text-[var(--red)]" data-testid="fw-v2-err">Import v2: {err}</p>}
      {rep && (
        <div className="max-h-[220px] overflow-auto">
          <table className="w-full text-[12px]" data-testid="fw-v2-table">
            <thead className="sticky top-0 bg-[var(--panel)] text-[11px] text-[var(--fg-faint)]"><tr>
              <th className="text-left font-normal">Tag</th><th className="text-left font-normal">Session</th><th className="text-left font-normal">v1 (maßgeblich)</th>
              <th className="text-left font-normal">v2</th><th className="text-left font-normal">Unterschied</th><th className="text-left font-normal">Lücken</th>
              <th className="text-left font-normal">Übergänge</th><th className="text-left font-normal">Dateien</th></tr></thead>
            <tbody>
              {shown.length === 0 && <tr><td colSpan={8} className="py-1 text-[var(--fg-dim)]">keine Session mit Daten seit dem Freeze</td></tr>}
              {shown.map((r) => (
                <tr key={r.key} className="border-t border-[var(--line)] align-top" data-testid="fw-v2-row" data-diff={r.diff} title={r.title}>
                  <td className="mono pr-2">{dDE(r.day)}</td><td className="pr-2">{r.session}</td>
                  <td className="pr-2">{r.v1}</td><td className="pr-2">{r.v2}</td>
                  <td className={cn("pr-2", r.tone === "diff" && "text-[var(--gold)]", r.tone === "warn" && "text-[var(--red)]")} title={r.why}>{r.diff}</td>
                  <td className="pr-2">{r.gaps}</td><td className="pr-2 text-[var(--fg-dim)]">{r.seams || "–"}</td><td className="text-[var(--fg-dim)]">{r.files}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {rep && rows.some((r) => r.diff === "abweichend") && (
        <p className="text-[11px] text-[var(--fg-dim)]" data-testid="fw-v2-why">
          {rows.filter((r) => r.diff === "abweichend").map((r) => `${dDE(r.day)} ${r.session}: ${r.why}`).join(" · ")}
        </p>
      )}
    </div>
  );
}
