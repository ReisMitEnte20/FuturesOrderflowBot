// Mehrere ATAS-Charts zur selben Marktzeit (nur lesend). Je Chart der zuletzt bekannte Stand (tm ≤ Zeitpunkt) – keine späteren
// Kerzen- oder Markerwerte. Bridge 4: nur dokumentierte Wege – je Ausgabe steht die Zugriffsart (Original / zweite Instanz /
// Nachbau / nur visuell). Ausgaben ohne Zugriff bleiben sichtbar in der Liste.
import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";
import { marketdataApi, type ChartAtTime, type ChartBarDetail, type ChartBarRef, type ChartsSnapshot, type InventoryIndicator } from "@/lib/marketdataApi";
import { ACTIVE_OUTPUTS, classifyChart, type Access } from "@/lib/atasActiveOutputs";

const n = (v: number | null | undefined, d = 2) => (v == null ? "–" : v.toLocaleString("de-DE", { maximumFractionDigits: d }));
const t = (iso: string | null | undefined) => (iso ? iso.slice(11, 23) : "–");

export function ChartsAtTime() {
  const [snap, setSnap] = useState<ChartsSnapshot | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [at, setAt] = useState("");
  const [frozen, setFrozen] = useState<string | null>(null);
  useEffect(() => {
    let stop = false;
    const load = () => marketdataApi.chartsSnapshot(frozen).then((x) => { if (!stop) { setSnap(x); setErr(null); } }).catch((e) => !stop && setErr(String(e?.message ?? e)));
    load();
    const h = window.setInterval(load, 1500);
    return () => { stop = true; clearInterval(h); };
  }, [frozen]);
  if (!snap && !err) return null;
  return (
    <section className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[11px] space-y-2" data-testid="charts-at-time" data-at={snap?.at ?? ""}>
      <div className="flex flex-wrap items-baseline gap-2">
        <b className="text-[13px] text-[var(--fg)]">Charts zur selben Marktzeit</b>
        <span className="font-mono text-[var(--fg)]" data-testid="cat-at">{snap?.at ? `${snap.at.slice(0, 10)} ${t(snap.at)} UTC` : "–"}</span>
        <span className="text-[var(--fg-faint)]">{snap?.atBasis}</span>
        <span className="ml-auto flex items-center gap-1">
          <input className="h-[26px] w-56 rounded border border-[var(--line-2)] bg-[var(--bg-2)] px-2 font-mono text-[var(--fg)]" placeholder="2026-11-27T08:15:00Z" value={at} onChange={(e) => setAt(e.target.value)} data-testid="cat-at-input" />
          <button className="h-[26px] rounded-md border border-[var(--line-2)] px-2 text-[var(--fg)]" onClick={() => setFrozen(at.trim() || null)} data-testid="cat-at-set">Marktzeit festhalten</button>
          <button className="h-[26px] rounded-md border border-[var(--line-2)] px-2 text-[var(--fg)]" onClick={() => { setFrozen(null); setAt(""); }} data-testid="cat-at-live">gemeinsamer Stand</button>
        </span>
      </div>
      {err && <p className="text-[var(--red)]">{err}</p>}
      {snap?.charts.some((c) => c.source.sourceKind === "test") && <div className="rounded border border-[#c77dff] px-2 py-1 font-semibold text-[#c77dff]" data-testid="cat-testdata">TESTDATEN – mindestens eine Quelle ist kein ATAS-Chart (source=test).</div>}
      {snap && snap.charts.length === 0 && <p className="text-[var(--gold)]" data-testid="cat-none">Keine Chart-Quelle verbunden – „OF Live Bridge (read-only)“ (Bridge 4) in MNQ 1m, 5m und 4RXV hinzufügen. Nichts wird ersetzt oder geschätzt.</p>}
      {snap && snap.charts.length > 0 && (
        <table className="w-full font-mono" data-testid="cat-sources"><thead className="text-left text-[var(--fg-faint)]"><tr>{["Quelle", "Chart", "verbunden", "Marktdaten-Quelle", "seq fehlend", "Doppelte Marktzeilen (nicht verbucht)", "zuletzt bekannt", "Kerzen", "Inventar"].map((h) => <th key={h} className="pr-2 font-normal">{h}</th>)}</tr></thead>
          <tbody>{snap.charts.map(({ source: s }) => (
            <tr key={s.sourceId} className="border-t border-[var(--line)]"><td className="pr-2">{s.sourceId}</td><td className="pr-2 text-[var(--fg)]">{s.chartKey}</td><td className="pr-2">{s.connected ? "ja" : `nein (${s.disconnectReason ?? ""})`}</td>
              <td className="pr-2">{s.isMarketSource ? "ja" : "–"}</td><td className={cn("pr-2", s.seqMissing && "text-[var(--red)]")}>{s.seqMissing}</td><td className="pr-2">{s.duplicateMarketLines}</td>
              <td className="pr-2">{t(s.lastKnownMarketTime)}</td><td className="pr-2">{s.bars}</td><td>{s.hasInventory ? "ja" : "nein"}</td></tr>))}</tbody></table>
      )}
      <div className="grid gap-2 xl:grid-cols-3">{snap?.charts.map((c) => <ChartColumn key={c.source.sourceId} c={c} at={frozen} />)}</div>
      <ul className="list-disc pl-4 text-[var(--fg-dim)]">{snap?.notes.map((x) => <li key={x}>{x}</li>)}</ul>
    </section>
  );
}

function inventoryList(c: ChartAtTime): { panel: number; ind: InventoryIndicator }[] {
  const out: { panel: number; ind: InventoryIndicator }[] = [];
  for (const p of c.inventory?.panels ?? []) for (const ind of p.indicators) if (!ind.self) out.push({ panel: p.i, ind });
  return out;
}

function ChartColumn({ c, at }: { c: ChartAtTime; at: string | null }) {
  const b = c.bar;
  const vals = new Map((c.values?.instances ?? []).map((x) => [x.id, x]));
  const inv = inventoryList(c);
  const objects = [...new Set((c.inventory?.panels ?? []).flatMap((p) => p.objects))];
  const twin = c.twins.rows.filter((r) => r.inst === "VWAP#2").slice(-1)[0];
  return (
    <div className="rounded-md border border-[var(--line)] bg-[var(--panel-3)] p-2 space-y-1.5" data-testid={`cat-chart-${c.source.chartKey}`}>
      <div className="flex flex-wrap items-baseline gap-2"><b className="text-[var(--fg)]">{c.source.chartKey}</b><span className="text-[var(--fg-faint)]">{c.note}</span></div>
      {b ? (
        <div className="grid grid-cols-3 gap-x-2 font-mono" data-testid="cat-bar">
          <span>Kerze {t(b.tStart)}</span><span>{b.closed ? "geschlossen" : "offen"}{b.history ? " · nachgesendet" : ""}</span><span>letzte Ausf. {t(b.tLast)}</span>
          <span>O {n(b.open)}</span><span>H {n(b.high)}</span><span>L {n(b.low)}</span>
          <span>C {n(b.close)}</span><span>Vol {n(b.volume, 0)}</span><span>Δ {n(b.delta, 0)}</span>
          <span>max Δ {n(b.maxDelta, 0)}</span><span>min Δ {n(b.minDelta, 0)}</span><span>Bid/Ask {n(b.bid, 0)}/{n(b.ask, 0)}</span>
          <span>Kerzen-VWAP {n(b.candleVwap)}</span><span>Footprint-Stufen {b.footprintLevels}</span><span>bekannt ab {t(b.tm)}</span>
        </div>
      ) : <div className="text-[var(--fg-dim)]">keine Kerze bekannt</div>}
      {b && b.footprint.length > 0 && (
        <details><summary className="cursor-pointer text-[var(--fg-dim)]">Footprint Bid × Ask je Preis ({b.footprint.length})</summary>
          <div className="max-h-[180px] overflow-y-auto font-mono">{b.footprint.map((l) => <div key={l.price}>{n(l.price)} · {n(l.bid, 0)} × {n(l.ask, 0)}</div>)}</div></details>
      )}
      <div className="space-y-1" data-testid="cat-instances">
        {inv.length === 0 && <div className="text-[var(--fg-faint)]">Inventar der Originalinstanzen: in Bridge 4 nicht gelesen (nur über undokumentierte Interna möglich).</div>}
        {inv.map(({ panel, ind }) => {
          const v = vals.get(ind.id);
          return (
            <div key={ind.id} className="border-t border-[var(--line)] pt-1" data-testid={`cat-inst-${ind.type.split(".").pop()}`}>
              <div className="text-[var(--fg)]">{ind.label || ind.type} <span className="text-[var(--fg-faint)]">· Panel {panel}</span></div>
              <div className="font-mono text-[var(--fg-dim)]">{ind.series.map((s, k) => {
                const x = Array.isArray(v?.v) ? v!.v[k] : undefined;
                const shown = x == null ? "–" : typeof x === "number" ? n(x, 4) : Array.isArray(x) ? `O${n(x[0])} H${n(x[1])} L${n(x[2])} C${n(x[3])}` : `${n(x.u)}/${n(x.l)}`;
                return <span key={k} className={cn("mr-3", !s.visible && "opacity-50")}>{s.name || `#${k}`}={shown}</span>;
              })}</div>
              {v?.probe && <details><summary className="cursor-pointer text-[var(--gold)]">private Felder (Rohwerte, Bedeutung ungeprüft)</summary><pre className="max-h-[160px] overflow-auto whitespace-pre-wrap text-[10px]">{JSON.stringify(v.probe, null, 1)}</pre></details>}
            </div>
          );
        })}
      </div>
      {c.markers.length > 0 && (
        <details open><summary className="cursor-pointer text-[var(--fg)]">Marker ({c.markers.length}) – erste Sichtung</summary>
          <div className="space-y-0.5 font-mono" data-testid="cat-markers">{c.markers.map((m) => (
            <div key={`${m.instance}-${m.field}-${m.markerBar}`} className="break-words border-t border-[var(--line)] pt-0.5">
              {m.instance.split("#")[0]} · Kerze {m.markerBar} · <span className={m.afterItsBar ? "text-[var(--gold)]" : ""}>{m.afterItsBar ? `nachträglich, sichtbar ab Kerze ${m.currentBarAtFirstSight}` : "in ihrer Kerze"}</span>
              {" "}· ab {t(m.firstTm)} · Rohwert {m.lastValue}{m.changes ? ` · ${m.changes} Änderung(en)` : ""}
            </div>))}</div></details>
      )}
      {objects.length > 0 && <div className="text-[var(--fg-faint)]">Panel-Objekte (kein Indikator): {objects.join(", ")}</div>}
      {twin && <div className="font-mono text-[var(--fg-dim)]">VWAP#2 (zweite Instanz) {n(twin.atas, 4)} · eigene Rechnung {n(twin.dashboard, 4)} · Δ {n(twin.difference, 6)}</div>}
      <ActiveOutputs c={c} />
      <BarPicker c={c} at={at} />
    </div>
  );
}

const ACCESS_CLS: Record<Access, string> = {
  Original: "text-[var(--green)]", "zweite Instanz": "text-[var(--cyan,#4cc9f0)]", Nachbau: "text-[var(--gold)]", "nur visuell": "text-[var(--fg-faint)]",
};

/** Aktive Ausgaben dieses Charts (Workspace 27.11. 06:13) mit Zugriffsart und Bot-Wert zur Marktzeit. */
function ActiveOutputs({ c }: { c: ChartAtTime }) {
  const cls = classifyChart(c.source.chartType, c.source.timeFrame);
  if (cls === "?") return <div className="text-[var(--gold)]">Chart nicht zugeordnet ({c.source.chartType} {c.source.timeFrame}) – keine Soll-Liste.</div>;
  return (
    <table className="w-full font-mono" data-testid={`cat-outputs-${cls}`}>
      <thead className="text-left text-[var(--fg-faint)]"><tr><th className="pr-2 font-normal">Ausgabe ({cls})</th><th className="pr-2 font-normal">Zugriff</th><th className="font-normal">Bot-Wert</th></tr></thead>
      <tbody>{ACTIVE_OUTPUTS[cls].map((o) => {
        const v = o.access === "nur visuell" ? "kein dokumentierter Zugriff" : o.botValue(c) ?? "–";
        return <tr key={o.output} className="border-t border-[var(--line)] align-top"><td className="pr-2 text-[var(--fg)]" title={o.instance}>{o.output}</td><td className={cn("pr-2 whitespace-nowrap", ACCESS_CLS[o.access])}>{o.access}</td><td className="break-all">{v}</td></tr>;
      })}</tbody>
    </table>
  );
}

/** Eine bestimmte Kerze wählen (z. B. eindeutig erkennbare 4RxV-Kerze) – Stand zur festgehaltenen Marktzeit, mit Footprint. */
function BarPicker({ c, at }: { c: ChartAtTime; at: string | null }) {
  const [bars, setBars] = useState<ChartBarRef[]>([]);
  const [sel, setSel] = useState<number | null>(null);
  const [d, setD] = useState<ChartBarDetail | null>(null);
  useEffect(() => { marketdataApi.chartBars(c.source.sourceId, 80).then(setBars).catch(() => setBars([])); }, [c.source.sourceId, c.bar?.seq]);
  useEffect(() => { if (sel != null) marketdataApi.chartBar(c.source.sourceId, sel, at).then(setD).catch(() => setD(null)); }, [sel, c.source.sourceId, at, c.bar?.seq]);
  const kerze = d?.values?.instances?.find((x) => x.id === "Kerze")?.v as Record<string, number> | undefined;
  return (
    <details data-testid="cat-barpicker"><summary className="cursor-pointer text-[var(--fg-dim)]">Bestimmte Kerze prüfen</summary>
      <select className="mt-1 w-full rounded border border-[var(--line-2)] bg-[var(--bg-2)] font-mono text-[var(--fg)]" value={sel ?? ""} onChange={(e) => setSel(e.target.value ? Number(e.target.value) : null)} data-testid="cat-bar-select">
        <option value="">– Kerze wählen –</option>
        {bars.map((b) => <option key={b.bar} value={b.bar}>#{b.bar} · {t(b.tStart)} · Δ {n(b.delta, 0)} · Vol {n(b.volume, 0)}{b.closed ? "" : " · offen"}</option>)}
      </select>
      {d?.bar && (
        <div className="mt-1 font-mono" data-testid="cat-bar-detail">
          <div>#{d.bar.bar} · {t(d.bar.tStart)}–{t(d.bar.tLast)} · {d.note}</div>
          <div>Δ {n(d.bar.delta, 0)} · max.Δ {n(d.bar.maxDelta, 0)} · min.Δ {n(d.bar.minDelta, 0)} · Vol {n(d.bar.volume, 0)} · O {n(d.bar.open)} H {n(d.bar.high)} L {n(d.bar.low)} C {n(d.bar.close)}</div>
          {kerze && <div>Max-Level Volumen {n(kerze.maxVolPrice)} ({n(kerze.maxVol, 0)}) · Max-Level Trades {n(kerze.maxTickPrice)} ({n(kerze.maxTicks, 0)})</div>}
          <div className="max-h-[220px] overflow-y-auto">{d.bar.footprint.map((l) => <div key={l.price}>{n(l.price)} · Bid {n(l.bid, 0)} × Ask {n(l.ask, 0)} · Δ {n(l.ask - l.bid, 0)}</div>)}</div>
        </div>
      )}
    </details>
  );
}
