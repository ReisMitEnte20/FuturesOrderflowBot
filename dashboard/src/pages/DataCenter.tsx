// Data Center: lokale MNQ-Tickdatenbank (ATAS-Replay → Parquet). Kalender je Jahr, Tagesdetail, Download-Fortschritt.
// Nur lesend: Downloads startet und stoppt der ATAS Session Collector. Keine Orders, keine Marktdaten über die API.
import { useEffect, useMemo, useState } from "react";
import { useSearchParams } from "react-router";
import { cn } from "@/lib/utils";
import {
  fetchDataCenter, fetchDayManifest, monthGrid, yearsOf, fmtBytes, fmtInt, dayTooltip, STATUS_META, STATUS_ORDER,
  type DcView, type DcDay, type DayStatus,
} from "@/lib/dataCenterApi";

const MONTHS = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];
const WD = ["Mo", "Di", "Mi", "Do", "Fr"];

function Tile({ label, value, sub }: { label: string; value: string; sub?: string }) {
  return (
    <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 min-w-0">
      <div className="text-[11px] text-[var(--fg-faint)] truncate">{label}</div>
      <div className="text-[18px] font-semibold text-[var(--fg)] mono truncate">{value}</div>
      {sub && <div className="text-[11px] text-[var(--fg-dim)] truncate">{sub}</div>}
    </div>
  );
}

function Cell({ iso, d, selected, onPick }: { iso: string | null; d?: DcDay; selected: boolean; onPick: (iso: string) => void }) {
  if (!iso) return <div className="aspect-square" aria-hidden />;
  const st: DayStatus | null = d?.status ?? null;
  const m = st ? STATUS_META[st] : null;
  const style: React.CSSProperties = m ? { background: m.color, color: m.text } : {};
  if (m?.pattern === "hatch") style.backgroundImage = "repeating-linear-gradient(45deg, rgba(138,160,184,.28) 0 2px, transparent 2px 6px)";
  return (
    <button
      type="button" title={dayTooltip(d, iso)} aria-label={dayTooltip(d, iso)} onClick={() => onPick(iso)} data-testid={`dc-cell-${iso}`} data-status={st ?? "none"}
      style={style}
      className={cn("aspect-square rounded-[3px] text-[10px] leading-none flex items-center justify-center mono transition-[outline]",
        !m && "border border-dashed border-[var(--line)] text-[var(--fg-faint)]",
        m?.pattern === "outline" && "border border-dashed border-[#8aa0b8]",
        st === "DOWNLOADING" && "animate-pulse",
        selected ? "outline outline-2 outline-offset-1 outline-[var(--fg)]" : "hover:outline hover:outline-1 hover:outline-[var(--fg-dim)]")}
    >
      <span className="hidden sm:inline">{Number(iso.slice(8))}</span>
      <span className="sm:hidden">{m?.glyph ?? ""}</span>
    </button>
  );
}

function Legend({ by }: { by: Record<string, number> }) {
  return (
    <ul className="flex flex-wrap gap-x-4 gap-y-1 text-[12px] text-[var(--fg-dim)]" aria-label="Legende">
      {STATUS_ORDER.map((s) => {
        const m = STATUS_META[s];
        return (
          <li key={s} className="flex items-center gap-1.5">
            <span className={cn("inline-flex h-4 w-4 items-center justify-center rounded-[3px] text-[10px]", m.pattern === "outline" && "border border-dashed border-[#8aa0b8]")}
              style={{ background: m.color, color: m.text, backgroundImage: m.pattern === "hatch" ? "repeating-linear-gradient(45deg, rgba(138,160,184,.28) 0 2px, transparent 2px 6px)" : undefined }}>
              {m.glyph}
            </span>
            {m.label} <span className="mono text-[var(--fg-faint)]">{by[s] ?? 0}</span>
          </li>
        );
      })}
    </ul>
  );
}

function DayDetail({ d, iso, onClose }: { d?: DcDay; iso: string; onClose: () => void }) {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const [man, setMan] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    setMan(null); setErr(null);
    if (!d?.hasManifest || !d.contract) return;
    const ac = new AbortController();
    fetchDayManifest(iso, d.contract, ac.signal).then(setMan).catch((e) => { if (!ac.signal.aborted) setErr(String(e.message ?? e)); });
    return () => ac.abort();
  }, [iso, d?.contract, d?.hasManifest]);
  const m = d ? STATUS_META[d.status] : null;
  const row = (k: string, v: React.ReactNode) => (
    <div className="flex justify-between gap-3 border-b border-[var(--line)] py-1 text-[12px]"><span className="text-[var(--fg-faint)]">{k}</span><span className="mono text-right break-all">{v}</span></div>
  );
  return (
    <aside className="rounded-lg border border-[var(--line-2)] bg-[var(--panel-2)] p-3 space-y-2" data-testid="dc-detail" aria-label={`Tagesdetail ${iso}`}>
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-[14px] font-semibold">{iso}{d?.contract ? ` · ${d.contract}` : ""}</h3>
        <button onClick={onClose} className="text-[12px] text-[var(--fg-dim)] hover:text-[var(--fg)]" aria-label="Detail schließen">schließen</button>
      </div>
      {!d && <p className="text-[12px] text-[var(--fg-dim)]">Für diesen Tag gibt es weder einen Plan noch Daten.</p>}
      {d && m && (
        <>
          <div className="inline-flex items-center gap-2 rounded px-2 py-0.5 text-[12px]" style={{ background: m.color === "transparent" ? "var(--panel-3)" : m.color, color: m.color === "transparent" ? "var(--fg)" : m.text }}>
            <span>{m.glyph}</span><span>{m.label}</span>
          </div>
          {d.reasons.length > 0 && <ul className="list-disc pl-5 text-[12px] text-[var(--fg-dim)]">{d.reasons.map((r) => <li key={r}>{r}</li>)}</ul>}
          {d.lastError && <p className="text-[12px] text-[var(--red)]">Letzter Fehler: {d.lastError}</p>}
          <div>
            {row("Sitzung", d.kind ?? man?.session?.kind ?? "–")}
            {man?.session && row("Fenster (UTC)", `${man.session.startUtc} → ${man.session.endUtc}`)}
            {row("Trades", fmtInt(d.trades))}
            {row("Volumen", fmtInt(man?.volume ?? d.volume))}
            {man && row("Käufer / Verkäufer", `${fmtInt(man.buyVolume)} / ${fmtInt(man.sellVolume)}`)}
            {row("Delta", fmtInt(man?.delta ?? d.delta))}
            {man?.ohlc && row("O / H / L / C", `${man.ohlc.open} / ${man.ohlc.high} / ${man.ohlc.low} / ${man.ohlc.close}`)}
            {row("Erster / letzter Trade", `${d.firstTradeUtc ?? "–"} / ${d.lastTradeUtc ?? "–"}`)}
            {row("Größte Lücke", d.maxGapSeconds != null ? `${d.maxGapSeconds} s` : "–")}
            {man && row("Lücken > 2 min", fmtInt(man.gapsOver120sCount))}
            {row("Quelle", [d.source, man?.source?.replayMode, d.speed, man?.source?.atasDataType].filter(Boolean).join(" · ") || "–")}
            {man?.source && row("Aufnahme / Drops", `${man.source.recording} / ${man.source.recorderDrops ?? "?"}`)}
            {man?.evidence && row("Kontrakt / Datentyp belegt", `${man.evidence.contractVerified ? "ja" : "nein"} / ${man.evidence.dataTypeVerified ? "ja" : "nein"}`)}
            {row("Datei", d.bytes != null ? fmtBytes(d.bytes) : "–")}
            {man?.file && row("SHA-256 (Datei)", man.file.sha256.slice(0, 16) + "…")}
            {man?.file && row("SHA-256 (Inhalt)", man.file.contentSha256.slice(0, 16) + "…")}
          </div>
          {man?.gapsOver120s?.length > 0 && (
            <details className="text-[12px]"><summary className="cursor-pointer text-[var(--fg-dim)]">Lücken anzeigen</summary>
              <ul className="mono">{man.gapsOver120s.slice(0, 50).map((g: { fromUtc: string; seconds: number }) => <li key={g.fromUtc}>{g.fromUtc} · {g.seconds} s</li>)}</ul>
            </details>
          )}
          {err && <p className="text-[12px] text-[var(--red)]">{err}</p>}
        </>
      )}
    </aside>
  );
}

export function DataCenter() {
  const [params, setParams] = useSearchParams();
  const [view, setView] = useState<DcView | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [asTable, setAsTable] = useState(false);
  const thisYear = new Date().getUTCFullYear();
  const year = Number(params.get("year") ?? thisYear);
  const picked = params.get("day");

  useEffect(() => {
    let alive = true; const ac = new AbortController();
    const load = () => fetchDataCenter(ac.signal).then((v) => { if (alive) { setView(v); setErr(null); } }).catch((e) => { if (alive && !ac.signal.aborted) setErr(String(e.message ?? e)); });
    load();
    const t = setInterval(load, 15000);
    return () => { alive = false; ac.abort(); clearInterval(t); };
  }, []);

  const byDay = useMemo(() => new Map((view?.days ?? []).map((d) => [d.day, d])), [view]);
  const years = useMemo(() => yearsOf(view?.days ?? [], thisYear), [view, thisYear]);
  const yearDays = (view?.days ?? []).filter((d) => d.day.startsWith(String(year)));
  const set = (patch: Record<string, string | null>) => {
    const n = new URLSearchParams(params);
    for (const [k, v] of Object.entries(patch)) { if (v == null) n.delete(k); else n.set(k, v); }
    setParams(n, { replace: true });
  };
  const dl = view?.download ?? null;
  const dlText = !dl ? "kein Download-Zustand" : dl.paused ? "pausiert" : dl.running ? `läuft · ${dl.currentDay}` : "steht";

  return (
    <div className="space-y-3 p-3 sm:p-4" data-testid="datacenter">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <h1 className="text-[18px] font-semibold">Data Center · MNQ-Tickdatenbank</h1>
        <span className="text-[11px] text-[var(--fg-faint)]">ATAS-Replay (Einzeltrades) → Parquet · nur lesend · Start/Stopp im Session Collector</span>
      </div>
      {err && <div className="rounded border border-[var(--red)] p-2 text-[12px] text-[var(--red)]">Backend nicht erreichbar: {err}</div>}
      {view && !view.configured && <div className="rounded border border-[var(--line-2)] p-3 text-[13px]">{view.note}</div>}
      {view?.configured && (
        <>
          <div className="grid grid-cols-2 gap-2 md:grid-cols-4 2xl:grid-cols-6">
            <Tile label="Tage mit Daten" value={fmtInt((view.byStatus.COMPLETE ?? 0) + (view.byStatus.PARTIAL ?? 0))} sub={`${fmtInt(view.byStatus.COMPLETE ?? 0)} vollständig`} />
            <Tile label="Trades gesamt" value={fmtInt(view.totalTrades)} />
            <Tile label="Speicher belegt" value={fmtBytes(view.totalBytes)} sub={`frei ${fmtBytes(view.freeBytes)}`} />
            <Tile label="Download" value={dlText} sub={dl?.paused ?? (dl?.updatedUtc ? `Stand ${dl.updatedUtc}` : undefined)} />
            <Tile label="Offene Tage" value={fmtInt(dl?.openDays ?? null)} sub={dl?.hoursRemaining != null ? `≈ ${String(dl.hoursRemaining).replace(".", ",")} h Restzeit` : "Restzeit nach dem ersten Tag"} />
            <Tile label="Tempo" value={dl?.secondsPerDayAvg != null ? `${Math.round(dl.secondsPerDayAvg / 60)} min/Tag` : "–"} sub="gemessen, vollständige Tage" />
          </div>
          {dl?.paused && <div className="rounded border border-[#e0a526] bg-[rgba(224,165,38,.08)] p-2 text-[12px]" role="status">⏸ Lauf pausiert: {dl.paused}</div>}
          {view.note && <div className="text-[12px] text-[var(--fg-dim)]">{view.note}</div>}

          <div className="flex flex-wrap items-center gap-2">
            <div className="flex rounded-md border border-[var(--line-2)] p-0.5" role="tablist" aria-label="Jahr">
              {years.map((y) => (
                <button key={y} role="tab" aria-selected={y === year} onClick={() => set({ year: String(y), day: null })}
                  className={cn("h-[26px] rounded px-3 text-[12px]", y === year ? "bg-grad-brand font-semibold text-[var(--bg)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{y}</button>
              ))}
            </div>
            <button onClick={() => setAsTable((v) => !v)} className="h-[26px] rounded border border-[var(--line-2)] px-3 text-[12px] text-[var(--fg-dim)] hover:text-[var(--fg)]" data-testid="dc-toggle-table">
              {asTable ? "Kalender" : "Tabelle"}
            </button>
            <Legend by={view.byStatus} />
          </div>

          <div className={cn("grid gap-3", picked ? "lg:grid-cols-[1fr_340px]" : "")}>
            {!asTable ? (
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3 2xl:grid-cols-4" data-testid="dc-calendar">
                {MONTHS.map((name, mi) => (
                  <section key={name} className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" aria-label={`${name} ${year}`}>
                    <h2 className="mb-1 text-[12px] font-semibold text-[var(--fg-dim)]">{name}</h2>
                    <div className="grid grid-cols-5 gap-1 text-center text-[10px] text-[var(--fg-faint)]">{WD.map((w) => <div key={w}>{w}</div>)}</div>
                    <div className="mt-1 grid grid-cols-5 gap-1">
                      {monthGrid(year, mi).flat().map((iso, i) => (
                        <Cell key={iso ?? `e${mi}-${i}`} iso={iso} d={iso ? byDay.get(iso) : undefined} selected={iso === picked} onPick={(x) => set({ day: x })} />
                      ))}
                    </div>
                  </section>
                ))}
              </div>
            ) : (
              <div className="overflow-x-auto rounded-lg border border-[var(--line)]" data-testid="dc-table">
                <table className="w-full text-[12px]">
                  <thead className="text-[var(--fg-faint)]"><tr className="text-left">
                    {["Tag", "Kontrakt", "Status", "Trades", "Delta", "Größte Lücke", "Datei", "Grund"].map((h) => <th key={h} className="px-2 py-1 font-normal">{h}</th>)}
                  </tr></thead>
                  <tbody>
                    {yearDays.slice().reverse().map((d) => (
                      <tr key={d.day} className="border-t border-[var(--line)] hover:bg-[var(--panel-2)] cursor-pointer" onClick={() => set({ day: d.day })}>
                        <td className="px-2 py-1 mono">{d.day}</td><td className="px-2 py-1 mono">{d.contract ?? "–"}</td>
                        <td className="px-2 py-1">{STATUS_META[d.status].glyph} {STATUS_META[d.status].label}</td>
                        <td className="px-2 py-1 mono text-right">{fmtInt(d.trades)}</td><td className="px-2 py-1 mono text-right">{fmtInt(d.delta)}</td>
                        <td className="px-2 py-1 mono text-right">{d.maxGapSeconds != null ? `${d.maxGapSeconds} s` : "–"}</td>
                        <td className="px-2 py-1 mono text-right">{fmtBytes(d.bytes)}</td>
                        <td className="px-2 py-1 text-[var(--fg-dim)]">{d.lastError ?? d.reasons[0] ?? ""}</td>
                      </tr>
                    ))}
                    {yearDays.length === 0 && <tr><td colSpan={8} className="px-2 py-3 text-[var(--fg-dim)]">Keine Tage in {year}.</td></tr>}
                  </tbody>
                </table>
              </div>
            )}
            {picked && <DayDetail iso={picked} d={byDay.get(picked)} onClose={() => set({ day: null })} />}
          </div>

          {dl && dl.lastEvents.length > 0 && (
            <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[12px]">
              <summary className="cursor-pointer text-[var(--fg-dim)]">Letzte Ereignisse des Download-Managers</summary>
              <ul className="mono mt-1 space-y-0.5">{dl.lastEvents.slice().reverse().map((e, i) => <li key={i}>{e.utc} · {e.kind} · {e.msg}</li>)}</ul>
            </details>
          )}
          <p className="text-[11px] text-[var(--fg-faint)]">Ordner: {view.root} ({view.rootSource}) · Replay-Daten sind historische Daten, keine Forward-Daten.</p>
        </>
      )}
    </div>
  );
}
