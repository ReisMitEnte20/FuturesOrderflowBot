// Indikatorabgleich ATAS ↔ Dashboard (nur lesend). ATAS-Wert = gleich konfigurierte ZWEITE Instanz im selben Chart (die
// Originalinstanz ist über die API nicht lesbar); Dashboard-Wert = eigene Rechnung aus denselben Kerzen ab dem ATAS-Sessionbeginn.
// Abgleichpunkte werden im pausierten ATAS-Replay festgehalten; der Wert der Originalinstanz kann nur von Hand abgelesen werden.
import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";
import { marketdataApi, type TwinCompareReport, type TwinCompareRow } from "@/lib/marketdataApi";

const n6 = (v: number | null | undefined) => (v == null ? "–" : v.toLocaleString("de-DE", { maximumFractionDigits: 6 }));
const t = (iso: string) => (iso ? iso.slice(11, 19) : "–");

export function IndicatorCompare() {
  const [r, setR] = useState<TwinCompareReport | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [label, setLabel] = useState("");
  const [reading, setReading] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    let stop = false;
    const load = () => marketdataApi.indicatorCompare(60).then((x) => { if (!stop) { setR(x); setErr(null); } }).catch((e) => !stop && setErr(String(e?.message ?? e)));
    load();
    const h = window.setInterval(load, 1500);
    return () => { stop = true; clearInterval(h); };
  }, []);
  const hold = async () => {
    setBusy(true);
    try { await marketdataApi.indicatorCheckpoint(label || "Abgleichpunkt", reading || null); setLabel(""); setReading(""); }
    catch (e: any) { setErr(String(e?.message ?? e)); } finally { setBusy(false); }
  };
  const latest = (inst: string): TwinCompareRow | undefined => { const xs = r?.rows.filter((x) => x.inst === inst) ?? []; return xs[xs.length - 1]; };

  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[11px] space-y-2" data-testid="indicator-compare" data-segment={r?.segment ?? ""}>
      <div className="flex flex-wrap items-baseline gap-2">
        <b className="text-[13px] text-[var(--fg)]">Indikatorabgleich ATAS ↔ Dashboard</b>
        <span className="text-[var(--fg-faint)]">{r?.chart || "kein Chart verbunden"} · Segment {r?.segment ?? "–"}</span>
      </div>
      {err && <p className="text-[var(--red)]">{err}</p>}
      {r && r.instances.length === 0 && <p className="text-[var(--gold)]" data-testid="ic-no-bridge2">Keine zweite Instanz gemeldet – „OF Live Bridge 2“ ist nicht verbunden. Kein Wert wird ersetzt oder geschätzt.</p>}
      {r?.instances.map((i) => {
        const row = latest(i.id);
        return (
          <div key={i.id} className="rounded-md border border-[var(--line)] bg-[var(--panel-3)] p-2" data-testid={`ic-inst-${i.id}`}>
            <div className="flex flex-wrap items-baseline gap-2">
              <b className="text-[var(--fg)]">{i.id}</b>
              <span className={i.classification.startsWith("gleich") ? "text-[var(--key)]" : i.classification.startsWith("TESTDATEN") ? "font-semibold text-[#c77dff]" : "text-[var(--red)]"}>{i.classification}</span>
              <span className="text-[var(--fg-faint)]">{i.source}</span>
            </div>
            <div className="mt-1 grid grid-cols-3 gap-2 font-mono sm:grid-cols-6" data-testid={`ic-latest-${i.id}`}>
              <div><div className="text-[var(--fg-faint)]">Kerze</div>{row ? `${t(row.tStart)} · ${row.closed ? "geschlossen" : "offen"}` : "–"}</div>
              <div><div className="text-[var(--fg-faint)]">ATAS (2. Instanz)</div>{n6(row?.atas)}</div>
              <div><div className="text-[var(--fg-faint)]">Dashboard</div>{n6(row?.dashboard)}</div>
              <div><div className="text-[var(--fg-faint)]">Differenz</div><span className={row?.difference ? "text-[var(--red)]" : ""}>{n6(row?.difference)}</span></div>
              <div className="col-span-2"><div className="text-[var(--fg-faint)]">Basis</div><span className="font-sans">{row?.basis ?? "–"}</span></div>
            </div>
            <details className="mt-1"><summary className="cursor-pointer text-[var(--fg-dim)]">Einstellungen gewünscht ↔ wirksam ({i.settings.filter((s) => s.matches).length}/{i.settings.length} gleich{i.failed.length ? `, ${i.failed.length} nicht gesetzt` : ""})</summary>
              <div className="mt-1 font-mono">{i.settings.map((s) => <span key={s.key} className={cn("mr-3", !s.matches && "text-[var(--red)]")}>{s.key}={s.wanted}{s.matches ? "" : ` (wirksam ${s.effective})`}</span>)}</div>
              {i.failed.map((f) => <div key={f} className="text-[var(--red)]">{f}</div>)}
              <div className="text-[var(--fg-dim)]">Dashboard: {i.dashboardMethod}</div>
            </details>
          </div>
        );
      })}
      {r && r.firstDeviations.length > 0 && (
        <div className="rounded-md border border-[var(--red)] p-2" data-testid="ic-first-deviation">
          <b className="text-[var(--red)]">Erste Abweichung</b>
          {r.firstDeviations.map((d) => <div key={d.inst} className="font-mono">{d.inst} · seq {d.seq} · Kerze {d.tStart} ({d.closed ? "geschlossen" : "offen"}) · ATAS {n6(d.atas)} · Dashboard {n6(d.dashboard)} · Differenz {n6(d.difference)}</div>)}
        </div>
      )}
      <div className="flex flex-wrap items-end gap-2" data-testid="ic-checkpoint-form">
        <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Abgleichpunkt (im pausierten Replay)</span>
          <input className="h-[28px] w-56 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[var(--fg)]" value={label} onChange={(e) => setLabel(e.target.value)} placeholder="z. B. P1 laufende Kerze" data-testid="ic-label" /></label>
        <label className="flex flex-col gap-0.5"><span className="text-[var(--fg-faint)]">Originalinstanz, im Chart abgelesen (optional)</span>
          <input className="h-[28px] w-40 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[var(--fg)]" value={reading} onChange={(e) => setReading(e.target.value)} placeholder="nur im Bild sichtbar" data-testid="ic-reading" /></label>
        <button className="h-[28px] rounded-md bg-grad-brand px-3 font-semibold text-[var(--bg)] disabled:opacity-40" disabled={busy || !r || r.instances.length === 0} onClick={hold} data-testid="ic-hold">Abgleichpunkt festhalten</button>
      </div>
      {r && r.checkpoints.length > 0 && (
        <table className="w-full font-mono" data-testid="ic-checkpoints"><thead className="text-left text-[var(--fg-faint)]"><tr>{["Punkt", "Marktzeit", "seq", "Instanz", "Kerze", "ATAS (2.)", "Dashboard", "Differenz", "Original (abgelesen)"].map((h) => <th key={h} className="pr-2 font-normal">{h}</th>)}</tr></thead>
          <tbody>{r.checkpoints.flatMap((c, ci) => c.latest.map((x) => (
            <tr key={`${ci}-${x.inst}`} className="border-t border-[var(--line)]"><td className="pr-2">{c.label}</td><td className="pr-2">{c.lastMarketTime?.slice(11, 23) ?? "–"}</td><td className="pr-2">{c.lastSeq}</td><td className="pr-2">{x.inst}</td>
              <td className="pr-2">{t(x.tStart)} {x.closed ? "geschl." : "offen"}</td><td className="pr-2">{n6(x.atas)}</td><td className="pr-2">{n6(x.dashboard)}</td><td className="pr-2">{n6(x.difference)}</td><td>{c.originalReading ?? "–"}</td></tr>)))}</tbody></table>
      )}
      <ul className="list-disc pl-4 text-[var(--fg-dim)]">{r?.notes.map((x) => <li key={x}>{x}</li>)}</ul>
    </section>
  );
}
