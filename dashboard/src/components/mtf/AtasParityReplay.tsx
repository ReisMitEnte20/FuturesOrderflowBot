// Replay → „ATAS-Abgleich“: Zeitpunkt oder Bar wählen und nebeneinander sehen, was ATAS zeigte, was die Strategie am
// Entscheidungspunkt erhielt und wie groß die Abweichung ist. Diagnose ohne Orders; Berichte liegen nicht in „Ergebnisse“.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { mtfApi, type ParityField, type ParityReport, type ParityRow } from "@/lib/mtfApi";

const VERDICT_CLS = (v: string) =>
  v.startsWith("für diesen Prüfumfang bestätigt") ? "text-[var(--green)]" : v.startsWith("abweichend") ? "text-[var(--red)]"
    : v.startsWith("nur angenähert") ? "text-[var(--gold)]" : "text-[var(--fg-dim)]";

export function AtasParityReplay({ reportId, pick, onReport, onPick, onBack }: {
  reportId: string | null; pick: string | null; onReport: (id: string | null) => void; onPick: (p: string | null) => void; onBack: () => void;
}) {
  const [reports, setReports] = useState<string[]>([]);
  const [captures, setCaptures] = useState<string[]>([]);
  const [checklist, setChecklist] = useState<ParityRow[]>([]);
  const [rep, setRep] = useState<ParityReport | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [cps, setCps] = useState("");
  useEffect(() => {
    mtfApi.parityReports().then(setReports).catch((e) => setErr(String(e.message ?? e)));
    mtfApi.parityCaptures().then(setCaptures).catch(() => setCaptures([]));
    mtfApi.parityChecklist().then(setChecklist).catch(() => setChecklist([]));
  }, []);
  useEffect(() => { if (reportId) mtfApi.parityReport(reportId).then(setRep).catch((e) => setErr(String(e.message ?? e))); else setRep(null); }, [reportId]);
  const run = async (cap: string) => {
    setBusy(true); setErr(null);
    try {
      const r = await mtfApi.parityRun(cap, cps.split(/[\s,;]+/).map((x) => x.trim()).filter(Boolean), null);
      setReports((x) => [r.id, ...x]); onReport(r.id);
    } catch (e) { setErr(String((e as Error).message ?? e)); } finally { setBusy(false); }
  };
  const rows = rep?.rows ?? checklist;
  return (
    <div className="space-y-3" data-testid="atas-parity">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2">
        <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]">← Replay</button>
        <span className="text-[14px] font-semibold text-[var(--fg)]">ATAS-Abgleich · Diagnose ohne Orders</span>
        <select className="ml-auto h-8 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]" value={reportId ?? ""}
          onChange={(e) => onReport(e.target.value || null)} data-testid="parity-report">
          <option value="">– Prüfliste ohne Mitschnitt –</option>
          {reports.map((r) => <option key={r} value={r}>{r}</option>)}
        </select>
      </div>
      {err && <p className="text-[12px] text-[var(--red)]">{err}</p>}
      <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[12px] space-y-2">
        <div className="flex flex-wrap items-center gap-2">
          <b className="text-[var(--fg)]">Abgleich starten</b>
          {captures.length === 0 && <span className="text-[var(--gold)]">Kein Referenzmitschnitt vorhanden – „OF Live Bridge (read-only)“ in MNQ 1m, 5m und 4RXV, dann ATAS-Replay laufen lassen.</span>}
          <input className="h-8 w-[28rem] rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-2 font-mono text-[var(--fg)]" placeholder="Zeitpunkte T (ISO, UTC), z. B. 2026-11-27T08:15:00Z"
            value={cps} onChange={(e) => setCps(e.target.value)} data-testid="parity-checkpoints" />
          {captures.map((c) => <button key={c} disabled={busy} onClick={() => run(c)} className="h-8 rounded-md border border-[var(--line-2)] px-3 text-[var(--fg)]" data-testid={`parity-run-${c}`}>{busy ? "läuft …" : `Mitschnitt ${c} prüfen`}</button>)}
        </div>
        {rep && (
          <ul className="list-disc pl-4 text-[var(--fg-dim)]" data-testid="parity-head">
            <li>Rohdatenstrom: {rep.stream ? `${rep.stream.trades} Trades aus Quelle ${rep.stream.marketSource} · Bridge-Drops ${rep.stream.seqMissing} · außer Reihenfolge ${rep.stream.outOfOrder} · Aggressor unbekannt ${rep.stream.unknownAggressor} · gleiche Zeitstempel ${rep.stream.sameTimestampGroups} Gruppen (max ${rep.stream.maxSameTimestamp}) · Auflösung ${rep.stream.timeResolution}` : "–"}</li>
            {rep.stream?.otherSourcesTradeCounts.map((x) => <li key={x}>{x}</li>)}
            <li>Reproduzierbarkeit: {rep.determinism}</li>
            <li>Lauf bis T: {rep.prefix}</li>
            <li>Sessiongrenze: {rep.sessionRule} · {rep.sessionBoundaryCheck}</li>
            {rep.barBuild.map((b) => <li key={b.chart}>Barbau {b.chart}: {b.nativeBars} native Bars, {b.consecutiveEqualFromStart} aufeinanderfolgend gleich, {b.equalTotal} gleich insgesamt · <span className={VERDICT_CLS(b.verdict)}>{b.verdict}</span>{b.firstDeviation ? ` · erste Abweichung: ${b.firstDeviation}` : ""}</li>)}
          </ul>
        )}
      </div>
      {rep && <Picker rep={rep} pick={pick} onPick={onPick} />}
      <div className="overflow-x-auto rounded-lg border border-[var(--line)] bg-[var(--panel)]">
        <table className="w-full text-[11px]" data-testid="parity-table">
          <thead className="text-left text-[var(--fg-faint)]"><tr>{["Chart", "Instanz/Ausgabe", "Referenzquelle", "Beispiel aus ATAS", "Wert am Strategieeingang", "geprüft", "erste oder größte Abweichung", "Urteil"].map((h) => <th key={h} className="px-2 py-1 font-normal">{h}</th>)}</tr></thead>
          <tbody>{rows.map((r, i) => (
            <tr key={i} className="border-t border-[var(--line)] align-top">
              <td className="px-2 py-1 whitespace-nowrap text-[var(--fg)]">{r.chart}</td>
              <td className="px-2 py-1"><div className="text-[var(--fg)]">{r.output}</div><div className="text-[var(--fg-faint)]">{r.instance} · {r.visibility}</div></td>
              <td className="px-2 py-1">{r.referenceSource}</td>
              <td className="px-2 py-1 font-mono break-all">{r.atasExample}</td>
              <td className="px-2 py-1 font-mono break-all">{r.botValue}</td>
              <td className="px-2 py-1 whitespace-nowrap">{r.checked}</td>
              <td className="px-2 py-1 break-all">{r.firstDeviation}</td>
              <td className={cn("px-2 py-1", VERDICT_CLS(r.verdict))}>{r.verdict}</td>
            </tr>))}</tbody>
        </table>
      </div>
    </div>
  );
}

/** Zeitpunkt oder Bar wählen → drei Spalten: ATAS | Strategie | Abweichung. */
function Picker({ rep, pick, onPick }: { rep: ParityReport; pick: string | null; onPick: (p: string | null) => void }) {
  const options = useMemo(() => [
    ...rep.checkpoints.map((c, i) => ({ key: `cp:${i}`, label: `${c.time} · ${c.chart} (ATAS ${c.atasKnown})`, fields: c.fields })),
    ...rep.bars.filter((b) => !b.equal).slice(0, 200).map((b) => ({ key: `bar:${b.chart}:${b.atasBar}`, label: `${b.chart} ATAS-Bar #${b.atasBar} ${b.start} – abweichend`, fields: b.fields })),
    ...rep.bars.filter((b) => b.equal).slice(-60).map((b) => ({ key: `bar:${b.chart}:${b.atasBar}`, label: `${b.chart} ATAS-Bar #${b.atasBar} ${b.start}`, fields: b.fields })),
  ], [rep]);
  const sel = options.find((o) => o.key === pick) ?? null;
  return (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[12px] space-y-2" data-testid="parity-picker">
      <select className="h-8 w-full rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-2 font-mono text-[var(--fg)]" value={pick ?? ""} onChange={(e) => onPick(e.target.value || null)} data-testid="parity-pick">
        <option value="">– Zeitpunkt oder Bar wählen ({options.length}) –</option>
        {options.map((o) => <option key={o.key} value={o.key}>{o.label}</option>)}
      </select>
      {sel && <Triple fields={sel.fields} />}
    </div>
  );
}

function Triple({ fields }: { fields: ParityField[] }) {
  return (
    <table className="w-full font-mono text-[11px]" data-testid="parity-triple">
      <thead className="text-left text-[var(--fg-faint)]"><tr><th className="pr-2 font-normal">Ausgabe</th><th className="pr-2 font-normal">Das zeigte ATAS</th><th className="pr-2 font-normal">Das erhielt die Strategie</th><th className="font-normal">Das ist die Abweichung</th></tr></thead>
      <tbody>{fields.map((f) => (
        <tr key={f.name} className="border-t border-[var(--line)] align-top">
          <td className="pr-2 text-[var(--fg)]">{f.name}</td><td className="pr-2 break-all">{f.atas}</td><td className="pr-2 break-all">{f.bot}</td>
          <td className={cn(f.equal ? "text-[var(--green)]" : "text-[var(--red)]")}>{f.equal ? (f.diff === "0" ? "keine" : f.diff) : f.diff}</td>
        </tr>))}</tbody>
    </table>
  );
}
