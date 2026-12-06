// Ergebnisse eines Setup-Backtests („Gescheiterter Ausbruch mit Delta-Bestätigung“, Testmodell v1): Variante, verwendete Profilwerte,
// Kennzahlen je Variante, Handrechnung (synthetisch, vor dem Lauf festgelegt) neben dem Engine-Journal, Kandidaten mit Filterurteil und
// Trade sowie der Vergleich „Basis“ ↔ „Basis + HVN + Heavy Absorption“. Alle Werte stammen aus dem gespeicherten Lauf (keine Neuberechnung).
import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";
import { filterCategory, mtfApi, noFillReason, type MtfRunIndexEntry, type MtfRunResult, type SetupCandidate } from "@/lib/mtfApi";

const btn = "h-[26px] rounded-md border border-[var(--line-2)] px-2 text-[11px] text-[var(--fg)] disabled:opacity-40";
const n = (v: number | null | undefined, d = 4) => (v == null ? "–" : Number(v).toLocaleString("de-DE", { maximumFractionDigits: d, useGrouping: false }));
const money = (v: number | null | undefined) => (v == null ? "–" : v.toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
const hms = (iso: string | null | undefined) => (iso ? new Date(iso).toISOString().slice(11, 23) : "–");
const dhms = (iso: string | null | undefined) => (iso ? new Date(iso).toISOString().slice(5, 23).replace("T", " ") : "–");
const VERDICT_COLOR: Record<string, string> = { "erfüllt": "var(--key)", "Filter nicht erfüllt": "var(--red)", "nicht auswertbar": "var(--gold)",
  "zugelassen": "var(--key)", "Filterregel nicht erfüllt": "var(--red)", "Daten reichen für ein Urteil nicht": "var(--gold)" };
const RULE = "Gescheiterter Ausbruch mit Delta-Bestätigung";

/** Welcher Filter hat die Entscheidung gegenüber der Basis verändert (aus dem gespeicherten Urteil abgelesen). */
export function changedBy(c: SetupCandidate): string {
  const f = c.filter; if (!f) return "–";
  if (f.result === "erfüllt") return "keiner (zugelassen)";
  const failed = [f.hvn?.result === "Filter nicht erfüllt" && "HVN", f.ha?.result === "Filter nicht erfüllt" && "Heavy Absorption"].filter(Boolean) as string[];
  if (f.result === "Filter nicht erfüllt") return failed.join(" + ");
  const missing = [f.hvn?.result === "nicht auswertbar" && "HVN-Vorgeschichte", f.ha?.result === "nicht auswertbar" && "HA-Vorgeschichte"].filter(Boolean) as string[];
  return f.result === "nicht auswertbar" ? `nicht auswertbar (${missing.join(", ")})` : f.result;
}

export function SetupBacktestPanel({ run, cmp, onReplay, onCompare, onSetup, selected }: {
  run: MtfRunResult; cmp: string | null; onReplay: (t: number) => void; selected?: { trade?: number | null; cand?: number | null };
  onCompare?: (runId: string, other: string | null) => void; onSetup?: (runId: string, kv: Record<string, string | null>) => void;
}) {
  const rep = run.setup!;
  const [runs, setRuns] = useState<MtfRunIndexEntry[]>([]);
  const [other, setOther] = useState<MtfRunResult | null>(null);
  const isSel = (c: SetupCandidate) => (selected?.cand != null && c.id === selected.cand) || (selected?.trade != null && c.trade?.tradeIndex === selected.trade);
  const [all, setAll] = useState(() => rep.candidates.some((c) => isSel(c) && c.triggerEvent == null && c.confirmEvent == null));
  useEffect(() => { mtfApi.runs().then(setRuns).catch(() => setRuns([])); }, []);
  useEffect(() => { setOther(null); if (cmp) mtfApi.get(cmp).then(setOther).catch(() => setOther(null)); }, [cmp]);
  // Rückkehr aus dem Replay: derselbe Kandidat markiert und sichtbar (Journalzeile des Trades zuerst, sonst der Kandidat).
  const selId = rep.candidates.find(isSel)?.id;
  useEffect(() => {
    if (selId == null) return;
    const h = window.setTimeout(() => document.querySelector(`[data-testid="setup-cand-${selId}"]`)?.scrollIntoView({ block: "center" }), 150);
    return () => clearTimeout(h);
  }, [selId, run.runId]);
  const counterpart = runs.find((r) => r.runId !== run.runId && r.strategy.startsWith(RULE) && r.strategy !== run.strategy && r.dataset === run.dataCheck?.label);
  const tickValue = run.tickSize * run.pointValue;
  // Testfenster: Kandidaten mit Ausbruch davor gehören zum Vorlauf (Indikatoraufbau) und werden nicht gezählt.
  const inWin = (c: SetupCandidate) => (!rep.windowFrom || c.breakTime >= rep.windowFrom) && (!rep.windowTo || c.breakTime < rep.windowTo);
  const cands = rep.candidates.filter(inWin);
  const relevant = cands.filter((c) => c.triggerEvent != null || c.confirmEvent != null);
  const shown = all ? cands : relevant;
  const bilanz = rep.notes.filter((x) => x.kind === "Level-Bilanz");
  // Trigger → Trades: jedes Signal im Fenster entweder mit Journal-Trade oder mit belegtem Grund (sonst „unbekannt“).
  const trig = cands.filter((c) => c.triggerEvent != null);
  const filled = trig.filter((c) => c.trade?.tradeIndex != null);
  const unfilled = trig.filter((c) => c.trade?.tradeIndex == null).map((c) => ({ c, r: noFillReason(c.trade, run.trades) }));
  const byReason = unfilled.reduce<Record<string, number>>((a, { r }) => { const k = r.known ? (r.blockedBy != null ? "Position offen" : r.reason.split(":")[0]) : "unbekannt"; a[k] = (a[k] ?? 0) + 1; return a; }, {});

  return (
    <section className="mtf-fade space-y-2 rounded-lg border border-[var(--cyan)] bg-[var(--panel)] p-3 text-[11px]" data-testid="setup-backtest" data-variant={rep.variant}>
      <div className="flex flex-wrap items-center gap-2">
        <b className="text-[13px] text-[var(--fg)]">{rep.rule} · Regel {rep.version} · Variante „{rep.variant}“</b>
        {onCompare && (cmp
          ? <button className={btn} onClick={() => onCompare(run.runId, null)}>Vergleich schließen</button>
          : counterpart && <button className={cn(btn, "border-[var(--cyan)] text-[var(--cyan)]")} onClick={() => onCompare(run.runId, counterpart.runId)} data-testid="setup-compare-open">
            Mit „{counterpart.strategy.split(" · ").slice(1).join(" · ")}“ vergleichen</button>)}
      </div>
      {rep.windowFrom && <div className="text-[var(--fg)]" data-testid="setup-window"><b>Testfenster:</b> {dhms(rep.windowFrom)} – {dhms(rep.windowTo)} UTC · davor Vorlauf nur zum Indikatoraufbau (keine Einstiege, nicht gezählt) · 4RxV: {rep.startC ?? "–"}</div>}
      <div className="text-[var(--fg-dim)]" data-testid="setup-testmodel"><b className="text-[var(--fg)]">Testmodell v1 (Annahme, nicht optimiert):</b> {rep.testModel}</div>
      <div className="text-[var(--fg-dim)]" data-testid="setup-profile"><b className="text-[var(--fg)]">Verwendete Profilwerte:</b> {run.symbol} · Tick {n(run.tickSize)} = {money(tickValue)} USD · Punktwert {money(run.pointValue)} USD ·
        Gebühr {money(run.feePerSide)} USD je Seite ({money(2 * run.feePerSide)} je Round Turn) · Slippage {n(run.slippageTicks)} Tick je Fill ({money(run.slippageTicks * tickValue)} USD)</div>

      <div className="flex flex-wrap gap-1.5" data-testid="setup-counts">
        {rep.counts.map((c) => <div key={c.label} className="rounded-md border border-[var(--line)] bg-[var(--panel-3)] px-2 py-1" title={c.note ?? undefined}>
          <div className="text-[var(--fg-faint)]">{c.label}</div><div className="font-mono text-[14px] text-[var(--fg)]">{c.count}</div></div>)}
      </div>

      {rep.handCalc.length > 0 && (
        <div className="rounded-md border border-[var(--line)] p-2" data-testid="setup-handcalc">
          <b className="text-[var(--fg)]">Handrechnung (vor dem Lauf festgelegt) ↔ Engine-Journal · {rep.handCalc[0].case}</b>
          <table className="mt-1 w-full font-mono"><thead className="text-left text-[var(--fg-faint)]"><tr><th className="pr-2 font-normal">Feld</th><th className="pr-2 font-normal">Handrechnung</th><th className="pr-2 font-normal">Engine</th><th className="font-normal"></th></tr></thead>
            <tbody>{rep.handCalc.map((r) => <tr key={r.field} data-equal={r.equal}><td className="pr-2">{r.field}</td><td className="pr-2">{r.expected}</td><td className="pr-2">{r.engine}</td>
              <td style={{ color: r.equal ? "var(--key)" : "var(--red)" }}>{r.equal ? "✓ gleich" : "✗ abweichend"}</td></tr>)}</tbody></table>
          {rep.handCalcText && <div className="mt-1 text-[var(--fg-dim)]">Rechenweg: {rep.handCalcText}</div>}
        </div>)}
      {rep.expectedVerdicts.length > 0 && <div className="text-[var(--fg-dim)]" data-testid="setup-expected"><b className="text-[var(--fg)]">Vor dem Lauf festgelegt:</b> {rep.expectedVerdicts.join(" · ")}</div>}

      {trig.length > 0 && <div className="text-[var(--fg)]" data-testid="setup-trigger-summary"><b>{trig.length} Trigger → {filled.length} Trades</b>
        {unfilled.length > 0 && <> + {unfilled.length} ohne Fill ({Object.entries(byReason).map(([k, v]) => `${k}: ${v}`).join(", ")})</>}</div>}
      {cands.length === 0 ? (
        <div className="rounded-md border border-[var(--gold)] p-2 text-[var(--fg)]" data-testid="setup-zero">
          <b>0 Kandidaten · 0 Trades · 0 Gebühren.</b> Das ist für diesen Datensatz das erwartete Ergebnis (geprüfter Beobachter: kein Ausbruch eines gültigen 5m-Levels).
          <div className="mt-1 flex flex-wrap gap-1.5">{bilanz.map((b) => onSetup && (
            <button key={b.event} className={cn(btn, "border-[var(--cyan)] text-[var(--cyan)]")} onClick={() => onSetup(run.runId, { sat: b.time, sid: null })} data-testid="setup-bilanz-link">
              → Level-Bilanz {hms(b.time)} UTC ansehen</button>))}</div>
          <ul className="mt-1 list-disc pl-4 text-[var(--fg-dim)]">{bilanz.map((b) => <li key={b.event}>{b.text}</li>)}</ul>
        </div>
      ) : (
        <div>
          <div className="flex items-center gap-2"><b className="text-[var(--fg)]">Kandidaten ({shown.length}{all ? "" : ` von ${cands.length}, nur mit 1m-Bestätigung`})</b>
            <label className="flex items-center gap-1 text-[var(--fg-dim)]"><input type="checkbox" checked={all} onChange={(e) => setAll(e.target.checked)} /> alle zeigen</label></div>
          <div className="max-h-[360px] overflow-y-auto">
            <table className="w-full font-mono"><thead className="sticky top-0 bg-[var(--panel)] text-left text-[var(--fg-faint)]"><tr>
              {["#", "Richtung", "Ausbruch", "Trigger", "Level", "Regel", ...(rep.variant !== "Basis" ? ["Filter"] : []), "Trade", "Netto", ""].map((h) => <th key={h} className="pr-2 font-normal">{h}</th>)}</tr></thead>
              <tbody>{shown.map((c) => (
                <tr key={c.id} className={cn("mtf-row align-top", isSel(c) && "mtf-row-selected")} data-testid={`setup-cand-${c.id}`} data-selected={isSel(c)}>
                  <td className="pr-2">{c.id}</td><td className="pr-2">{c.direction}</td><td className="pr-2">{dhms(c.breakTime)}</td><td className="pr-2">{c.triggerTime ? hms(c.triggerTime) : "–"}</td><td className="pr-2">{n(c.level)}</td>
                  <td className="pr-2">{c.triggerEvent != null ? "Trigger" : c.status}{c.endReason && c.triggerEvent == null ? <div className="max-w-[260px] whitespace-normal text-[var(--fg-faint)]">{c.endReason}</div> : null}</td>
                  {rep.variant !== "Basis" && <td className="pr-2" style={{ color: VERDICT_COLOR[c.filter?.result ?? ""] }}>{c.filter?.result ?? "–"}</td>}
                  <td className="pr-2">{c.trade ? (c.trade.tradeIndex != null ? `#${c.trade.tradeIndex + 1} ${c.trade.exitKind ?? ""}` : c.trade.status) : "–"}
                    {c.trade?.reason && <div className="max-w-[320px] whitespace-normal text-[var(--fg-faint)]">{noFillReason(c.trade, run.trades).reason}</div>}</td>
                  <td className="pr-2">{money(c.trade?.netPnL)}</td>
                  <td><button className={cn(btn, "border-[var(--cyan)]")} data-testid={`setup-cand-replay-${c.id}`}
                    onClick={() => (c.trade?.tradeIndex != null ? onReplay(c.trade.tradeIndex) : onSetup?.(run.runId, { sid: String(c.id), sat: null }))}>Im Replay</button></td>
                </tr>))}</tbody></table>
          </div>
        </div>)}

      {cmp && other?.setup && <CompareTable a={run} b={other} onSetup={onSetup} />}
      {cmp && !other && <div className="text-[var(--fg-dim)]">Vergleichslauf wird geladen …</div>}
    </section>
  );
}

function CompareTable({ a, b, onSetup }: { a: MtfRunResult; b: MtfRunResult; onSetup?: (runId: string, kv: Record<string, string | null>) => void }) {
  const [base, filt] = a.setup!.variant === "Basis" ? [a, b] : [b, a];
  const same = base.setup!.fingerprint === filt.setup!.fingerprint;
  const w = filt.setup!;
  const rows = filt.setup!.candidates.filter((c) => (!w.windowFrom || c.breakTime >= w.windowFrom) && (!w.windowTo || c.breakTime < w.windowTo)).filter((c) => c.triggerEvent != null || c.filter?.result === "erfüllt" || c.filter?.result === "Filter nicht erfüllt" || c.filter?.result === "nicht auswertbar");
  const bTrade = (id: number) => base.setup!.candidates.find((c) => c.id === id)?.trade;
  const cat = (label: string) => rows.filter((c) => filterCategory(c.filter) === label);
  const per = (list: SetupCandidate[], key: "hvn" | "ha", res: string) => list.filter((c) => c.filter?.[key]?.result === res).length;
  const notMet = cat("Filterregel nicht erfüllt"), noData = cat("Daten reichen für ein Urteil nicht");
  return (
    <div className="rounded-md border border-[var(--cyan)] p-2" data-testid="setup-compare">
      <b className="text-[var(--fg)]">Vergleich auf demselben Tradestrom: „Basis“ ({base.runId}) ↔ „Basis + HVN + Heavy Absorption“ ({filt.runId})</b>
      <div className={same ? "text-[var(--key)]" : "text-[var(--red)]"} data-testid="setup-compare-same">
        {same ? `✓ Basiskandidaten identisch (Fingerabdruck der Regelschritte ${base.setup!.fingerprint})` : "✗ Basiskandidaten weichen ab – Vergleich nicht zulässig"}</div>
      <div className="mt-1 flex flex-wrap gap-3 text-[var(--fg-dim)]">
        <span>Basis: {base.trades.length} Trades · netto {money(base.netPnL)} USD</span>
        <span>Mit Filtern: {filt.trades.length} Trades · netto {money(filt.netPnL)} USD</span>
        {filt.setup!.counts.filter((c) => ["Filter erfüllt", "Filter nicht erfüllt", "nicht auswertbar"].includes(c.label)).map((c) => <span key={c.label}>{c.label}: {c.count}</span>)}
      </div>
      <div className="mt-1 flex flex-wrap gap-3" data-testid="setup-compare-split">
        <span style={{ color: VERDICT_COLOR["Filterregel nicht erfüllt"] }}>Filterregel nicht erfüllt: {notMet.length} (HVN {per(notMet, "hvn", "Filter nicht erfüllt")} · Heavy Absorption {per(notMet, "ha", "Filter nicht erfüllt")})</span>
        <span style={{ color: VERDICT_COLOR["Daten reichen für ein Urteil nicht"] }}>Daten reichen für ein Urteil nicht: {noData.length} (HVN-Vorgeschichte {per(noData, "hvn", "nicht auswertbar")} · HA-Vorgeschichte {per(noData, "ha", "nicht auswertbar")})</span>
        <span className="text-[var(--fg-faint)]">UND-Verknüpfung: ein belegtes „nicht erfüllt“ entscheidet, auch wenn der andere Filter nicht auswertbar war.</span>
      </div>
      <table className="mt-1 w-full font-mono"><thead className="text-left text-[var(--fg-faint)]"><tr>
        {["#", "Richtung", "Ausbruch", "Trigger", "HVN", "Heavy Absorption", "Art", "Basis", "Mit Filtern", "Entscheidung verändert durch", ""].map((h) => <th key={h} className="pr-2 font-normal">{h}</th>)}</tr></thead>
        <tbody>{rows.map((c) => {
          const bt = bTrade(c.id), ft = c.trade;
          const bTxt = bt ? (bt.tradeIndex != null ? `Trade #${bt.tradeIndex + 1} · ${money(bt.netPnL)}` : `kein Einstieg: ${noFillReason(bt, base.trades).reason}`) : "kein Signal";
          const k = filterCategory(c.filter);
          const fTxt = ft ? (ft.tradeIndex != null ? `Trade #${ft.tradeIndex + 1} · ${money(ft.netPnL)}` : "kein Einstieg") : "kein Signal";
          return (
            <tr key={c.id} className="align-top" data-testid={`setup-compare-${c.id}`}>
              <td className="pr-2">{c.id}</td><td className="pr-2">{c.direction}</td><td className="pr-2">{dhms(c.breakTime)}</td><td className="pr-2">{c.triggerTime ? hms(c.triggerTime) : "–"}</td>
              <td className="pr-2" style={{ color: VERDICT_COLOR[c.filter?.hvn?.result ?? ""] }}>{c.filter?.hvn?.result ?? "–"}</td>
              <td className="pr-2" style={{ color: VERDICT_COLOR[c.filter?.ha?.result ?? ""] }}>{c.filter?.ha?.result ?? "–"}</td>
              <td className="pr-2" style={{ color: VERDICT_COLOR[k] }} data-testid={`setup-compare-kind-${c.id}`}>{k}</td>
              <td className="max-w-[280px] whitespace-normal pr-2">{bTxt}</td><td className="pr-2">{fTxt}</td><td className="pr-2">{changedBy(c)}</td>
              <td className="whitespace-nowrap">{onSetup && <>
                <button className={cn(btn, "border-[var(--cyan)]")} onClick={() => onSetup(filt.runId, { sid: String(c.id), sat: null })} data-testid={`setup-compare-replay-${c.id}`}>Replay Filter</button>{" "}
                <button className={btn} onClick={() => onSetup(base.runId, { sid: String(c.id), sat: null })} data-testid={`setup-compare-replay-base-${c.id}`}>Replay Basis</button></>}</td>
            </tr>);
        })}</tbody></table>
    </div>
  );
}
