// Data Center: lokale MNQ-Tickdatenbank. Standard = GENESIS (historische kontinuierliche MNQ-Ticks 2019–2026), umschaltbar auf die
// alte ATAS-Replay-Datenbank (?src=replay). Kalender je Jahr, Tagesdetail, Download-Fortschritt.
// Nur lesend: Downloads startet und stoppt der ATAS Session Collector. Keine Orders, keine Marktdaten über die API.
import { useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router";
import { cn } from "@/lib/utils";
import {
  fetchDataCenter, fetchDayManifest, monthGrid, yearsOf, fmtBytes, fmtInt, dayTooltip, statusMeta, completeDays,
  calendarClass, countClasses, CAL_META, CAL_ORDER, parseMinuteBars, sessionCoverage,
  type DcView, type DcDay, type CalClass, type MinuteBar, type DcSource,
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

function Cell({ iso, d, selected, onPick, forwardFrom }: { iso: string | null; d?: DcDay; selected: boolean; onPick: (iso: string) => void; forwardFrom?: string }) {
  if (!iso) return <div className="aspect-square" aria-hidden />;
  const cls: CalClass = calendarClass(d, iso, forwardFrom);
  const m = CAL_META[cls];
  const style: React.CSSProperties = { background: m.color, color: m.text };
  const tip = cls === "forward" ? `${iso} · ${m.label}` : `${dayTooltip(d, iso)} · ${m.label}`;
  return (
    <button
      type="button" title={tip} aria-label={tip} onClick={() => onPick(iso)} data-testid={`dc-cell-${iso}`} data-status={d?.status ?? "none"} data-class={cls}
      style={style}
      className={cn("aspect-square rounded-[3px] text-[10px] leading-none flex items-center justify-center mono transition-[outline]",
        m.outline && "border border-dashed border-[#b49cf0]",
        cls === "running" && "animate-pulse",
        selected ? "outline outline-2 outline-offset-1 outline-[var(--fg)]" : "hover:outline hover:outline-1 hover:outline-[var(--fg-dim)]")}
    >
      <span className="hidden sm:inline">{Number(iso.slice(8))}</span>
      <span className="sm:hidden">{m.glyph}</span>
    </button>
  );
}

function Legend({ by }: { by: Record<CalClass, number> }) {
  return (
    <ul className="flex flex-wrap gap-x-4 gap-y-1 text-[12px] text-[var(--fg-dim)]" aria-label="Legende">
      {CAL_ORDER.map((c) => {
        const m = CAL_META[c];
        return (
          <li key={c} className="flex items-center gap-1.5" data-testid={`dc-legend-${c}`}>
            <span className={cn("inline-flex h-4 w-4 items-center justify-center rounded-[3px] text-[10px]", m.outline && "border border-dashed border-[#b49cf0]")}
              style={{ background: m.color, color: m.text }}>{m.glyph}</span>
            {m.label} <span className="mono text-[var(--fg-faint)]">{by[c] ?? 0}</span>
          </li>
        );
      })}
    </ul>
  );
}

/** Abdeckung je Session als Balken (Text + Zahl, Farbe nie allein). */
function Coverage({ man }: { man: unknown }) {
  const rows = sessionCoverage(man);
  if (rows.every((r) => r.pct == null)) return <p className="text-[12px] text-[var(--fg-faint)]">Abdeckung je Session: im Manifest nicht enthalten (vor 22.12. erzeugt).</p>;
  return (
    <div className="space-y-1" aria-label="Abdeckung je Session" data-testid="dc-coverage">
      {rows.map((r) => (
        <div key={r.name} className="grid grid-cols-[72px_1fr_52px] items-center gap-2 text-[12px]">
          <span className="text-[var(--fg-dim)]">{r.name}</span>
          <div className="h-2 rounded-full bg-[var(--panel-3)] overflow-hidden">
            {r.pct != null && <div className="h-full rounded-full" style={{ width: `${Math.min(100, r.pct)}%`, background: r.pct >= 99 ? "#2fbf71" : r.pct >= 50 ? "#e0c326" : "#e5484d" }} />}
          </div>
          <span className="mono text-right">{r.pct == null ? "–" : `${String(r.pct).replace(".", ",")} %`}</span>
        </div>
      ))}
    </div>
  );
}

const hhmm = (t: number) => new Date(t * 60000).toISOString().slice(11, 16);

/** Minuten-Chart (Schlusskurs) + Volumen; Replay bewegt einen Cursor Minute für Minute durch dieselben Balken. */
function DayChartReplay({ bars }: { bars: MinuteBar[] }) {
  const [idx, setIdx] = useState(bars.length - 1);
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState(10);
  const timer = useRef<ReturnType<typeof setInterval> | null>(null);
  useEffect(() => { setIdx(bars.length - 1); setPlaying(false); }, [bars]);
  useEffect(() => {
    if (!playing) return;
    timer.current = setInterval(() => setIdx((i) => { if (i >= bars.length - 1) { setPlaying(false); return i; } return i + 1; }), Math.max(10, 1000 / speed));
    return () => { if (timer.current) clearInterval(timer.current); };
  }, [playing, speed, bars.length]);
  if (bars.length === 0) return <p className="text-[12px] text-[var(--fg-faint)]">Chart/Replay: keine Minutenbalken im Manifest (vor 22.12. erzeugt).</p>;
  const W = 600, H = 150, VH = 36;
  const lo = Math.min(...bars.map((b) => b.l)), hi = Math.max(...bars.map((b) => b.h));
  const vmax = Math.max(1, ...bars.map((b) => b.v));
  const x = (i: number) => (bars.length <= 1 ? 0 : (i / (bars.length - 1)) * W);
  const y = (p: number) => (hi === lo ? H / 2 : H - ((p - lo) / (hi - lo)) * (H - 8) - 4);
  const shown = bars.slice(0, idx + 1);
  const path = shown.map((b, i) => `${i ? "L" : "M"}${x(i).toFixed(1)},${y(b.c).toFixed(1)}`).join("");
  const cur = bars[idx];
  const cumDelta = shown.reduce((a, b) => a + b.d, 0);
  return (
    <div className="space-y-1" data-testid="dc-chart">
      <svg viewBox={`0 0 ${W} ${H + VH}`} className="w-full h-auto" role="img" aria-label={`Minuten-Schlusskurse ${hhmm(bars[0].t)}–${hhmm(bars[bars.length - 1].t)} UTC`}>
        <line x1="0" x2={W} y1={H} y2={H} stroke="var(--line)" strokeWidth="1" />
        {shown.map((b, i) => <rect key={b.t} x={x(i) - 0.4} y={H + VH - (b.v / vmax) * (VH - 2)} width="0.8" height={(b.v / vmax) * (VH - 2)} fill="var(--fg-faint)" />)}
        <path d={path} fill="none" stroke="#3b8eea" strokeWidth="2" strokeLinejoin="round" />
        <line x1={x(idx)} x2={x(idx)} y1="0" y2={H + VH} stroke="var(--fg-dim)" strokeWidth="1" strokeDasharray="3 3" />
        <text x="4" y="12" fontSize="11" fill="var(--fg-faint)">{hi}</text>
        <text x="4" y={H - 4} fontSize="11" fill="var(--fg-faint)">{lo}</text>
      </svg>
      <div className="flex flex-wrap items-center gap-2 text-[12px]">
        <button onClick={() => { if (idx >= bars.length - 1) setIdx(0); setPlaying((p) => !p); }} className="h-[24px] rounded border border-[var(--line-2)] px-2" data-testid="dc-replay-play">{playing ? "Pause" : "Replay ▶"}</button>
        <select value={speed} onChange={(e) => setSpeed(Number(e.target.value))} className="h-[24px] rounded border border-[var(--line-2)] bg-[var(--panel)] px-1" aria-label="Replay-Tempo">
          {[1, 10, 60, 300].map((v) => <option key={v} value={v}>{v} min/s</option>)}
        </select>
        <input type="range" min={0} max={bars.length - 1} value={idx} onChange={(e) => { setPlaying(false); setIdx(Number(e.target.value)); }} className="flex-1 min-w-[120px]" aria-label="Replay-Position" />
      </div>
      <div className="mono text-[12px] text-[var(--fg-dim)]" data-testid="dc-replay-state">
        {hhmm(cur.t)} UTC · C {cur.c} · H {cur.h} · L {cur.l} · Vol {fmtInt(cur.v)} · Δ {fmtInt(cur.d)} · kum. Δ {fmtInt(cumDelta)}
      </div>
    </div>
  );
}

function DayDetail({ d, iso, onClose, forwardFrom, source }: { d?: DcDay; iso: string; onClose: () => void; forwardFrom?: string; source: DcSource }) {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const [man, setMan] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    setMan(null); setErr(null);
    if (!d?.hasManifest || !d.contract) return;
    const ac = new AbortController();
    fetchDayManifest(iso, d.contract, ac.signal, source).then(setMan).catch((e) => { if (!ac.signal.aborted) setErr(String(e.message ?? e)); });
    return () => ac.abort();
  }, [iso, d?.contract, d?.hasManifest, source]);
  const m = d ? statusMeta(d.status) : null;
  const cls = CAL_META[calendarClass(d, iso, forwardFrom)];
  const bars = useMemo(() => parseMinuteBars(man), [man]);
  const row = (k: string, v: React.ReactNode) => (
    <div className="flex justify-between gap-3 border-b border-[var(--line)] py-1 text-[12px]"><span className="text-[var(--fg-faint)]">{k}</span><span className="mono text-right break-all">{v}</span></div>
  );
  return (
    <aside className="rounded-lg border border-[var(--line-2)] bg-[var(--panel-2)] p-3 space-y-2" data-testid="dc-detail" aria-label={`Tagesdetail ${iso}`}>
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-[14px] font-semibold">{iso}{d?.contract ? ` · ${d.contract}` : ""}</h3>
        <button onClick={onClose} className="text-[12px] text-[var(--fg-dim)] hover:text-[var(--fg)]" aria-label="Detail schließen">schließen</button>
      </div>
      <div className="inline-flex items-center gap-2 rounded px-2 py-0.5 text-[12px]" data-testid="dc-detail-class"
        style={{ background: cls.color === "transparent" ? "var(--panel-3)" : cls.color, color: cls.color === "transparent" ? cls.text : cls.text }}>
        <span>{cls.glyph}</span><span>{cls.label}</span>
      </div>
      {!d && <p className="text-[12px] text-[var(--fg-dim)]">{iso >= (forwardFrom ?? "2026-12-14")
        ? "Forward-Zeitraum: Daten liefert der Live-Recorder (D:\\FOB-Ticks), nicht die historische Datenbank."
        : "Für diesen Tag gibt es weder einen Plan noch Daten."}</p>}
      {d && m && (
        <>
          <div className="inline-flex items-center gap-2 rounded px-2 py-0.5 text-[12px]" style={{ background: m.color === "transparent" ? "var(--panel-3)" : m.color, color: m.color === "transparent" ? "var(--fg)" : m.text }}>
            <span>{m.glyph}</span><span>{m.label}</span>
          </div>
          {d.reasons.length > 0 && <ul className="list-disc pl-5 text-[12px] text-[var(--fg-dim)]">{d.reasons.map((r) => <li key={r}>{r}</li>)}</ul>}
          {d.lastError && <p className="text-[12px] text-[var(--red)]">Letzter Fehler: {d.lastError}</p>}
          <div>
            {row("Instrument / Kontrakt", `${man?.instrument ?? "MNQ"} / ${d.contract ?? "–"}`)}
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
          {man && (
            <div className="space-y-1">
              <h4 className="text-[12px] font-semibold text-[var(--fg-dim)]">Abdeckung je Session</h4>
              <Coverage man={man} />
            </div>
          )}
          {man && (
            <div data-testid="dc-quality">
              <h4 className="text-[12px] font-semibold text-[var(--fg-dim)]">Qualitätsprüfung</h4>
              {row("Echte Einzeltrades (keine generierten Ticks)", man.generatedTicks ? (man.generatedTicks.suspected ? `✕ Verdacht (${Math.round(man.generatedTicks.share * 100)} %)` : `✓ ${Math.round(man.generatedTicks.share * 1000) / 10} % Minuten auf :00`) : "– (nicht geprüft)")}
              {row("Aggressorseite", man.tradesWithoutAggressor != null ? (man.tradesWithoutAggressor === 0 ? "✓ alle Trades" : `✕ ${fmtInt(man.tradesWithoutAggressor)} ohne`) : "–")}
              {row("Recorder-Sequenz (verloren/doppelt)", man.recorderSequence ? `${man.recorderSequence.duplicates === 0 ? "✓" : "✕"} doppelt ${man.recorderSequence.duplicates} · Drops ${man.source?.recorderDrops ?? "?"}` : "–")}
              {row("Identische Nachbarzeilen (nicht entfernt)", fmtInt(man.identicalNeighbourRows ?? null))}
              {row("Preisraster / Zeitrückläufe", `${(man.qualityFlags ?? []).includes("price_off_tick_grid") ? "✕" : "✓"} · ${fmtInt(man.timeOrderViolations ?? null)}`)}
              {row("Parquet nach dem Schreiben geprüft", man.file?.contentSha256 ? "✓ Inhalts-Hash gleich" : "–")}
            </div>
          )}
          {man && (
            <div className="space-y-1">
              <h4 className="text-[12px] font-semibold text-[var(--fg-dim)]">Chart und Replay</h4>
              <DayChartReplay bars={bars} />
            </div>
          )}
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
  const source: DcSource = params.get("src") === "replay" ? "replay" : "genesis";

  useEffect(() => {
    let alive = true; const ac = new AbortController();
    setView(null);
    const load = () => fetchDataCenter(ac.signal, source).then((v) => { if (alive) { setView(v); setErr(null); } }).catch((e) => { if (alive && !ac.signal.aborted) setErr(String(e.message ?? e)); });
    load();
    const t = setInterval(load, 15000);
    return () => { alive = false; ac.abort(); clearInterval(t); };
  }, [source]);

  const byDay = useMemo(() => new Map((view?.days ?? []).map((d) => [d.day, d])), [view]);
  const years = useMemo(() => yearsOf(view?.days ?? [], thisYear), [view, thisYear]);
  const yearDays = (view?.days ?? []).filter((d) => d.day.startsWith(String(year)));
  const yearIsos = useMemo(() => Array.from({ length: 12 }, (_, mi) => monthGrid(year, mi).flat()).flat().filter((x): x is string => !!x), [year]);
  const classCount = useMemo(() => countClasses(view?.days ?? [], yearIsos, view?.forwardFrom), [view, yearIsos]);
  const set = (patch: Record<string, string | null>) => {
    const n = new URLSearchParams(params);
    for (const [k, v] of Object.entries(patch)) { if (v == null) n.delete(k); else n.set(k, v); }
    setParams(n, { replace: true });
  };
  const dl = view?.download ?? null;
  const dlText = !dl ? "kein Download-Zustand" : dl.paused ? "pausiert" : dl.running ? `läuft · ${dl.currentDay}` : "steht";

  return (
    <div className="space-y-3 p-3 sm:p-4" data-testid="datacenter">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <div className="cc-seg" role="tablist" aria-label="Datenbank">
            {([["genesis", "GENESIS · 2019–2026"], ["replay", "ATAS-Replay (alt)"]] as [DcSource, string][]).map(([k, label]) => (
              <button key={k} role="tab" aria-selected={source === k} data-testid={`dc-src-${k}`} onClick={() => set({ src: k === "genesis" ? null : k, day: null, year: null })}
                className={cn(source === k && "!bg-[rgba(47,211,198,0.12)] !text-[var(--fg)]")}>{label}</button>
            ))}
          </div>
        </div>
        <span className="text-[11px] text-[var(--fg-faint)]">{source === "genesis" ? "Kontinuierliche MNQ-Einzeltrades (Aggressorseite) → Parquet · Forschungsbasis · nur lesend" : "ATAS-Replay (Einzeltrades) → Parquet · nur lesend · Start/Stopp im Session Collector"}</span>
      </div>
      {err && <div className="rounded border border-[var(--red)] p-2 text-[12px] text-[var(--red)]">Backend nicht erreichbar: {err}</div>}
      {view && !view.configured && <div className="rounded border border-[var(--line-2)] p-3 text-[13px]">{view.note}</div>}
      {view?.configured && (
        <>
          <div className="grid grid-cols-2 gap-2 md:grid-cols-4 2xl:grid-cols-6">
            <Tile label="Tage mit Daten" value={fmtInt(completeDays(view) + (view.byStatus.PARTIAL ?? 0))} sub={`${fmtInt(completeDays(view))} vollständig · ${fmtInt(view.byStatus.PARTIAL ?? 0)} teilweise`} />
            <Tile label="Trades gesamt" value={fmtInt(view.totalTrades)} />
            <Tile label="Speicher belegt" value={fmtBytes(view.totalBytes)} sub={`Ziel frei ${fmtBytes(view.freeBytes)} · ATAS-Cache frei ${fmtBytes(view.cacheFreeBytes ?? null)}`} />
            {source === "genesis" ? (
              <>
                {/* Historische Datenbank ist fertig geladen: Zeitraum und offene Qualitätsfälle statt Download-Tempo. */}
                <Tile label="Zeitraum" value={view.days.length ? `${view.days[0].day.slice(0, 4)}–${view.days[view.days.length - 1].day.slice(0, 4)}` : "–"}
                  sub={view.days.length ? `${view.days[0].day} bis ${view.days[view.days.length - 1].day}` : undefined} />
                <Tile label="Nicht vollständig" value={fmtInt((view.byStatus.PARTIAL ?? 0) + (view.byStatus.MISSING ?? 0) + (view.byStatus.SOURCE_INVALID ?? 0))}
                  sub={`${fmtInt(view.byStatus.PARTIAL ?? 0)} teilweise · ${fmtInt(view.byStatus.MISSING ?? 0)} fehlt · ${fmtInt(view.byStatus.SOURCE_INVALID ?? 0)} ungültig`} />
                <Tile label="Forschungsbasis" value="nur vollständige Tage" sub="teilweise Tage werden in Studien ausgeschlossen" />
              </>
            ) : (
              <>
                <Tile label="Download" value={dlText} sub={dl?.paused ?? (dl?.updatedUtc ? `Stand ${dl.updatedUtc}` : undefined)} />
                <Tile label="Offene Tage" value={fmtInt(dl?.openDays ?? null)} sub={dl?.hoursRemaining != null ? `≈ ${String(dl.hoursRemaining).replace(".", ",")} h Restzeit` : "Restzeit nach dem ersten Tag"} />
                <Tile label="Tempo" value={dl?.secondsPerDayAvg != null ? `${Math.round(dl.secondsPerDayAvg / 60)} min/Tag` : "–"} sub="gemessen, vollständige Tage" />
              </>
            )}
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
            <Legend by={classCount} />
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
                        <Cell key={iso ?? `e${mi}-${i}`} iso={iso} d={iso ? byDay.get(iso) : undefined} selected={iso === picked} onPick={(x) => set({ day: x })} forwardFrom={view.forwardFrom} />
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
                        <td className="px-2 py-1">{statusMeta(d.status).glyph} {statusMeta(d.status).label}</td>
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
            {picked && <DayDetail iso={picked} d={byDay.get(picked)} onClose={() => set({ day: null })} forwardFrom={view.forwardFrom} source={source} />}
          </div>

          {dl && dl.lastEvents.length > 0 && (
            <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2 text-[12px]">
              <summary className="cursor-pointer text-[var(--fg-dim)]">Letzte Ereignisse des Download-Managers</summary>
              <ul className="mono mt-1 space-y-0.5">{dl.lastEvents.slice().reverse().map((e, i) => <li key={i}>{e.utc} · {e.kind} · {e.msg}</li>)}</ul>
            </details>
          )}
          <p className="text-[11px] text-[var(--fg-faint)]">Ordner: {view.root} ({view.rootSource}) · Replay-Daten sind historische Daten (bis {view.forwardFrom ? `vor ${view.forwardFrom}` : "Forward-Beginn"}); Forward-Tage gehören dem Live-Recorder.{view.stateDirs && view.stateDirs.length > 1 ? ` · Zustände: ${view.stateDirs.length}` : ""}</p>
        </>
      )}
    </div>
  );
}
