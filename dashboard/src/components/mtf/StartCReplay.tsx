// Replay → „4RxV-Start C“: offene 4RxV-Kerze einmal aus einem ATAS-Zwischenstand übernehmen, danach rechnet der Bot (echter RangeXvBarBuilder)
// nur mit den folgenden Rohtrades. Tick für Tick: ATAS | Wert am Strategieeingang | Differenz. ATAS-Werte nur dort, wo ATAS eine Meldung geliefert hat.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { mtfApi, type StartCBar, type StartCReport, type StartCTick } from "@/lib/mtfApi";
import { OriginChip } from "./MtfBacktest";

const hms = (s: string | null | undefined) => (s ? new Date(s).toISOString().slice(11, 23) : "–");
const btn = "h-7 rounded-md border border-[var(--line-2)] px-2 text-[11px] text-[var(--fg)] disabled:opacity-40";

export function StartCReplay({ capture, at, tick, onTick, onBack }: {
  capture: string; at: string; tick: number | null; onTick: (t: number) => void; onBack: () => void;
}) {
  const [rep, setRep] = useState<StartCReport | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { setRep(null); setErr(null); mtfApi.startC(capture, 6, 7, 4, at).then(setRep).catch((e) => setErr(String(e?.message ?? e))); }, [capture, at]);
  const ticks = rep?.ticks ?? [];
  const idx = useMemo(() => { const i = ticks.findIndex((t) => t.trade === tick); return i >= 0 ? i : 0; }, [ticks, tick]);
  const cur = ticks[idx];
  if (err) return <p className="text-[12px] text-[var(--red)]">{err}</p>;
  if (!rep) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Start C … (echter Builder, Mitschnitt {capture})</p>;
  const h = rep.handover;
  const go = (i: number) => ticks[Math.max(0, Math.min(ticks.length - 1, i))] && onTick(ticks[Math.max(0, Math.min(ticks.length - 1, i))].trade);
  const nextAtas = ticks.slice(idx + 1).find((t) => t.atas);
  return (
    <div className="space-y-3 text-[12px]" data-testid="startc">
      <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2">
        <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]">← Replay</button>
        <b className="text-[14px] text-[var(--fg)]">4RxV-Start C · MNQ Range XV 4 · Scale {rep.scale} · Mitschnitt {rep.captureId}</b>
        <span className="text-[var(--fg-faint)]">Diagnose ohne Orders · Rohstrom Quelle {rep.rawSource}, ATAS-Referenz Quelle {rep.refSource}</span>
      </div>

      {/* Drei getrennte Aussagen */}
      <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="startc-claims">
        <span className="text-[var(--fg-faint)]">Trades:</span><OriginChip origin={rep.origin} evidence={rep.originEvidence} />
        <span className="text-[var(--fg-faint)]">4RxV:</span>
        <span className="rounded border px-1 text-[10px]" style={{ borderColor: rep.blocked ? "var(--red)" : "var(--key)", color: rep.blocked ? "var(--red)" : "var(--key)" }} data-testid="startc-sync">
          {rep.blocked || !h?.resolved ? "nicht synchron (Einstieg gesperrt)" : `synchron per Start C ab Trade ${h.usableFromTrade}`}</span>
        <span className="text-[var(--fg-faint)]">Indikatoren:</span>
        <span className="rounded border border-[var(--line-2)] px-1 text-[10px] text-[var(--fg-dim)]" data-testid="startc-indicators">nicht bestätigt – Heavy Absorption, HVN, VWAP, Max/Min-Delta sind eigene Prüfungen</span>
      </div>

      {h && (
        <div className="space-y-1 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="startc-handover">
          <b className="text-[var(--fg)]">Übergabe (einmalig, ohne späteres Wissen)</b>
          <div className="grid gap-x-6 gap-y-0.5 font-mono text-[11px] sm:grid-cols-2">
            <div>ATAS-Zustand: Kerze #{h.snapshotBar}, Zwischenstand seq {h.snapshotSeq}</div>
            <div>Marktzeit des ATAS-Zustands (letzter enthaltener Trade): <b>{hms(h.atasMarketTime)}</b></div>
            <div>Kerzenbeginn {hms(h.atasBarStart)} = Rohtrade {h.barStartTrade}</div>
            <div>Zwischenstand empfangen spätestens {hms(h.snapshotReceivedUtc)} · Vorkerze #{h.prevBar} (Open {h.prevOpen}, {h.prevDirection > 0 ? "aufwärts" : "abwärts"}) empfangen {hms(h.prevReceivedUtc)}</div>
            <div>Schnitt: enthält Rohtrades bis <b>{h.cutAfterTrade}</b>; Bot verarbeitet ab <b>{h.firstBotTrade}</b></div>
            <div>Zeitstempelgruppe komplett ab Trade {h.groupCompleteAtTrade} · {h.resolution}</div>
            <div className="text-[var(--key)]">Strategie durfte den Zustand verwenden ab Trade <b>{h.usableFromTrade}</b> (Empfang {hms(h.usableFromReceivedUtc)}); {h.bufferedTrades} gepufferte Rohtrades je genau einmal verarbeitet</div>
          </div>
          <ul className="text-[11px] text-[var(--fg-dim)]">{rep.checks.map((c) => <li key={c} className={c.startsWith("GESPERRT") ? "text-[var(--red)]" : ""}>{c}</li>)}</ul>
          {rep.skipped.length > 0 && <details className="text-[11px] text-[var(--fg-dim)]"><summary>übersprungene Zwischenstände ({rep.skipped.length})</summary>{rep.skipped.map((s) => <div key={s}>{s}</div>)}</details>}
        </div>
      )}

      {cur && (
        <div className="space-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3" data-testid="startc-tick" data-trade={cur.trade}>
          <div className="flex flex-wrap items-center gap-2">
            {[["Übergabe", rep.momentHandover], ["Mitte derselben Kerze", rep.momentMiddle], ["nächste Kerze eröffnet", rep.momentNextOpen]].map(([l, t]) => (
              <button key={String(l)} disabled={t == null} onClick={() => t != null && onTick(Number(t))} className={cn(btn, cur.trade === t && "border-[var(--cyan)] text-[var(--cyan)]")}
                data-testid={`startc-moment-${String(l).split(" ")[0]}`}>{l} {t != null ? `(${t})` : ""}</button>))}
            <span className="mx-2 h-5 w-px bg-[var(--line-2)]" />
            <button className={btn} onClick={() => go(idx - 1)} disabled={idx === 0} data-testid="startc-prev">◀ Tick</button>
            <button className={btn} onClick={() => go(idx + 1)} disabled={idx >= ticks.length - 1} data-testid="startc-next">Tick ▶</button>
            <button className={btn} onClick={() => nextAtas && onTick(nextAtas.trade)} disabled={!nextAtas}>nächste ATAS-Meldung ▶</button>
            <span className="font-mono text-[var(--fg)]">Trade {cur.trade} · {hms(cur.marketTime)} · {cur.side} {cur.volume} @ {cur.rawPrice} → Stufe {cur.price}</span>
            <span className={cur.usableByStrategy ? "text-[var(--key)]" : "text-[var(--gold)]"}>{cur.usableByStrategy ? "am Strategieeingang verfügbar" : "noch nicht verwendbar"}</span>
            <span className="text-[var(--fg-faint)]">empfangen {hms(cur.receivedUtc)}</span>
          </div>
          <Compare tick={cur} />
        </div>
      )}

      <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[11px] text-[var(--fg-dim)]" data-testid="startc-summary">
        <div>ATAS-Meldungen in diesem Ausschnitt verglichen: <b className="text-[var(--fg)]">{rep.atasEqual}/{rep.atasCompared} gleich</b> · erste Abweichung: <b className="text-[var(--fg)]">{rep.firstDeviation ?? "keine"}</b></div>
        <div>Lauf bis zum Prüfzeitpunkt: {rep.prefixCheck ?? "–"}</div>
        {rep.notes.map((n) => <div key={n}>{n}</div>)}
      </div>
    </div>
  );
}

function Compare({ tick }: { tick: StartCTick }) {
  const atas = tick.atas;
  const bot = atas?.source.startsWith("geschlossene") ? tick.botClosed : tick.bot;
  const rows: [string, (b: StartCBar) => string][] = [
    ["Kerzenbeginn (Zeit / Rohtrade)", (b) => `${hms(b.start)} / ${b.startTrade ?? "–"}`], ["Open", (b) => String(b.open)], ["High", (b) => String(b.high)],
    ["Low", (b) => String(b.low)], ["Close", (b) => String(b.close)], ["Volumen", (b) => String(b.volume)], ["Delta", (b) => String(b.delta)],
  ];
  const levels = useMemo(() => {
    const m = new Map<number, { a?: [number, number]; b?: [number, number] }>();
    atas?.footprint.forEach((l) => m.set(l.p, { ...m.get(l.p), a: [l.b, l.a] }));
    bot?.footprint.forEach((l) => m.set(l.p, { ...m.get(l.p), b: [l.b, l.a] }));
    return [...m.entries()].sort((x, y) => y[0] - x[0]);
  }, [atas, bot]);
  return (
    <div className="grid gap-3 lg:grid-cols-[1fr_1fr]">
      <table className="w-full font-mono text-[11px]" data-testid="startc-bar">
        <thead className="text-left text-[var(--fg-faint)]"><tr><th className="font-normal">{atas ? atas.source : "keine ATAS-Meldung an diesem Tick"}</th><th className="font-normal">Das zeigte ATAS</th><th className="font-normal">Wert am Strategieeingang</th><th className="font-normal">Differenz</th></tr></thead>
        <tbody>{rows.map(([k, f]) => {
          const a = atas ? f(atas) : "–", b = bot ? f(bot) : "–"; const same = !atas || a === b;
          return <tr key={k} className="border-t border-[var(--line)]"><td className="pr-2 text-[var(--fg-dim)]">{k}</td><td className="pr-2">{a}</td><td className="pr-2">{b}</td>
            <td className={atas ? (same ? "text-[var(--green)]" : "text-[var(--red)]") : "text-[var(--fg-faint)]"}>{atas ? (same ? "keine" : "abweichend") : "nicht vergleichbar"}</td></tr>;
        })}</tbody>
        {tick.botClosed && <tfoot><tr><td colSpan={4} className="pt-1 text-[var(--cyan)]">Dieser Trade schließt die Bot-Kerze und eröffnet die nächste (Open {tick.bot.open}, Volumen {tick.bot.volume}, Delta {tick.bot.delta}).</td></tr></tfoot>}
      </table>
      <table className="w-full font-mono text-[11px]" data-testid="startc-footprint">
        <thead className="text-left text-[var(--fg-faint)]"><tr><th className="font-normal">Preisstufe</th><th className="font-normal">ATAS Bid×Ask</th><th className="font-normal">Bot Bid×Ask</th><th className="font-normal">Differenz</th></tr></thead>
        <tbody>{levels.map(([p, v]) => {
          const a = v.a ? `${v.a[0]}×${v.a[1]}` : atas ? "0×0" : "–", b = v.b ? `${v.b[0]}×${v.b[1]}` : "0×0"; const same = !atas || a === b;
          return <tr key={p} className="border-t border-[var(--line)]"><td className="pr-2">{p}</td><td className="pr-2">{a}</td><td className="pr-2">{b}</td>
            <td className={atas ? (same ? "text-[var(--green)]" : "text-[var(--red)]") : "text-[var(--fg-faint)]"}>{atas ? (same ? "keine" : "abweichend") : "–"}</td></tr>;
        })}</tbody>
      </table>
    </div>
  );
}
