// Backtest-Formular NY POC REACTION V1: Strategie, Sessions, Zeitraum, Kostenmodell (aus config/), Risiko (1 MNQ fest oder Szenario), Start.
// Regeln eingefroren (docs/NY_POC_REACTION_V1.md) – hier nichts einstellbar, was die Signale ändert. Nur Simulation.
import { useEffect, useRef, useState } from "react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { NYPOC_SESSION_LABEL, nypocApi, type NyPocConfig, type NyPocRiskModel, type NyPocRunSummary, type NyPocSessions } from "@/lib/nypocApi";

export const NYPOC_STRATEGY = { id: "ny-poc-reaction-v1", label: "NY POC REACTION V1 (eingefroren)" };

const lbl = "mb-0.5 block text-[11px] text-[var(--fg-faint)]";
const box = "h-8 w-full rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]";

export function NyPocStart({ strategySelect, onOpen }: { strategySelect: React.ReactNode; onOpen: (runId: string) => void }) {
  const [cfg, setCfg] = useState<NyPocConfig | null>(null);
  const [runs, setRuns] = useState<NyPocRunSummary[] | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [sessions, setSessions] = useState<NyPocSessions>("Beide");
  const [from, setFrom] = useState(""), [to, setTo] = useState("");
  const [slip, setSlip] = useState(1);
  const [riskOn, setRiskOn] = useState(false);
  const [risk, setRisk] = useState({ riskPerTrade: "300", maxContracts: "5", dailyLossLimit: "1000", maxTradesPerDay: "10", drawdownLimit: "2000" });
  const [busy, setBusy] = useState(false);
  const lock = useRef(false);
  useEffect(() => {
    const ac = new AbortController();
    nypocApi.config(ac.signal).then((c) => { setCfg(c); setFrom(c.dataFrom); setTo(c.dataTo); setSlip(c.slippageTicks); }).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    nypocApi.runs(ac.signal).then(setRuns).catch(() => setRuns([]));
    return () => ac.abort();
  }, []);
  const n = (s: string) => (s.trim() === "" ? null : Number(s));
  const start = async () => {
    if (lock.current) return;
    lock.current = true; setBusy(true); setErr(null);
    try {
      const rm: NyPocRiskModel | null = riskOn ? { fixedContracts: 1, riskPerTrade: n(risk.riskPerTrade), maxContracts: n(risk.maxContracts) ?? 1, dailyLossLimit: n(risk.dailyLossLimit),
        maxTradesPerDay: n(risk.maxTradesPerDay), drawdownLimit: n(risk.drawdownLimit) } : null;
      // Gesamtzeitraum = kein Filter (nur dann rechnet der Lauf Rekonstruktion und Auswahlbias mit).
      const r = await nypocApi.start({ sessions, from: from && from !== cfg?.dataFrom ? from : null, to: to && to !== cfg?.dataTo ? to : null, slippageTicks: slip, risk: rm });
      onOpen(r.runId);
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)); }
    finally { setBusy(false); lock.current = false; }
  };
  const base = runs?.find((r) => !r.risk) ?? null;
  return (
    <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,1fr)]" data-testid="nypoc-start">
      <section aria-label="Neuer Backtest" className="space-y-2.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3">
        {strategySelect}
        <div><span className={lbl}>Sessions</span>
          <div className="flex h-8 gap-1" role="group" aria-label="Sessions" data-testid="nypoc-start-sessions">
            {(["London", "NewYork", "Beide"] as NyPocSessions[]).map((s) => (
              <button key={s} onClick={() => setSessions(s)} aria-pressed={sessions === s}
                className={cn("flex-1 rounded-md text-[12px] transition-colors", sessions === s ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg)]")}>{s === "Beide" ? "beide · ein Konto" : NYPOC_SESSION_LABEL[s]}</button>
            ))}
          </div></div>
        <div className="grid grid-cols-2 gap-2">
          <label><span className={lbl}>Von</span><input type="date" value={from} min={cfg?.dataFrom} max={cfg?.dataTo} onChange={(e) => setFrom(e.target.value)} className={box} data-testid="nypoc-from" /></label>
          <label><span className={lbl}>Bis</span><input type="date" value={to} min={cfg?.dataFrom} max={cfg?.dataTo} onChange={(e) => setTo(e.target.value)} className={box} data-testid="nypoc-to" /></label>
        </div>
        <div className="grid grid-cols-2 gap-2">
          <div><span className={lbl}>Gebühren je Seite</span><div className={cn(box, "flex items-center")} title="config/fees/amp-rithmic-mnq.example.json">{cfg ? `${money(cfg.feePerSide)} USD${cfg.feeIsExample ? " (Beispielprofil)" : ""}` : "…"}</div></div>
          <div><span className={lbl}>Slippage je Seite</span>
            <div className="flex h-8 gap-1" role="group" aria-label="Slippage">
              {[1, 2, 3].map((s) => <button key={s} onClick={() => setSlip(s)} aria-pressed={slip === s} className={cn("flex-1 rounded-md text-[12px]", slip === s ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg)]")}>{s} Tick</button>)}
            </div></div>
        </div>
        <div>
          <span className={lbl}>Risiko</span>
          <div className="flex h-8 gap-1" role="group" aria-label="Risiko">
            <button onClick={() => setRiskOn(false)} aria-pressed={!riskOn} className={cn("flex-1 rounded-md text-[12px]", !riskOn ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg)]")}>1 MNQ fest · Basis</button>
            <button onClick={() => setRiskOn(true)} aria-pressed={riskOn} data-testid="nypoc-risk-on" className={cn("flex-1 rounded-md text-[12px]", riskOn ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg)]")}>Szenario (Simulation)</button>
          </div>
          {riskOn && (
            <div className="fade-in mt-2 grid grid-cols-2 gap-2 sm:grid-cols-5" data-testid="nypoc-risk-form">
              {([["riskPerTrade", "Risiko/Trade USD"], ["maxContracts", "max. MNQ"], ["dailyLossLimit", "Tageslimit USD"], ["maxTradesPerDay", "max. Trades/Tag"], ["drawdownLimit", "DD-Abschaltung USD"]] as const).map(([k, l]) => (
                <label key={k}><span className={lbl}>{l}</span><input inputMode="decimal" value={risk[k]} onChange={(e) => setRisk({ ...risk, [k]: e.target.value })} className={box} /></label>
              ))}
              <p className="col-span-full text-[11px] text-[var(--fg-dim)]">Kontrakte = ⌊Risiko / geplantes Risiko⌋, gedeckelt · Tageslimit gilt für London + NY gemeinsam · keine Vergrößerung nach Verlusten. Startwerte: config/risk/funded-default.example.json (DD-Limit angenommen).</p>
            </div>
          )}
        </div>
        {err && <p className="text-[12px] text-[var(--red)]" role="alert">{err}</p>}
        <div className="space-y-2 border-t border-[var(--line)] pt-2.5">
          <button onClick={start} disabled={busy || !cfg} data-testid="bt-start" className="h-10 w-full rounded-md bg-grad-brand text-sm font-semibold text-[var(--bg)] disabled:opacity-50">
            {busy ? "Rechnet Lauf, Monte Carlo und Auswahlbias (ca. 30 s) …" : "Backtest starten"}</button>
          {base && <button onClick={() => onOpen(base.runId)} data-testid="nypoc-open-last" className="h-9 w-full rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
            Letztes Basis-Ergebnis öffnen · {money(base.net, 0)} USD · {base.trades} Trades</button>}
        </div>
      </section>
      <section className="space-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[12px]" data-testid="nypoc-rules">
        <div className="flex items-baseline justify-between"><h3 className="text-[14px] font-semibold text-[var(--fg)]">Regeln</h3><span className="text-[11px] text-[var(--gold)]">eingefroren {cfg?.frozenAt.split("-").reverse().join(".") ?? ""}</span></div>
        <dl className="grid grid-cols-[96px_minmax(0,1fr)] gap-x-3 gap-y-1 text-[var(--fg)]">
          <dt className="text-[var(--fg-dim)]">Level</dt><dd>POC des NY-Fensters 09:30–12:00 ET des Vortags (Rohraster 0,25, Gleichstand → tiefer) · ±1 Tick</dd>
          <dt className="text-[var(--fg-dim)]">Gültig</dt><dd>London + NY am Folgetag · ohne Vortagsprofil kein Level</dd>
          <dt className="text-[var(--fg-dim)]">Setup A</dt><dd>Rücksetzer mit Trend: Berührung → Rückeroberung → Schluss über deren Hoch</dd>
          <dt className="text-[var(--fg-dim)]">Setup B</dt><dd>Durchbruch → Rücktest hält → Schluss über Rücktest-Hoch</dd>
          <dt className="text-[var(--fg-dim)]">Einstieg</dt><dd>Open nächste 1m ± Slippage · keine Filter</dd>
          <dt className="text-[var(--fg-dim)]">SL / TP</dt><dd>struktureller Stop ∓ 1 Tick · Ziel 2R fest · Stop zuerst</dd>
          <dt className="text-[var(--fg-dim)]">Ende</dt><dd>Close-Out 5 min vor Sessionende</dd>
          <dt className="text-[var(--fg-dim)]">Daten</dt><dd>{cfg ? `${cfg.dataFrom.split("-").reverse().join(".")} – ${cfg.dataTo.split("-").reverse().join(".")}` : "…"} · 1m + Original-Footprint · Research-Historie, kein Holdout</dd>
        </dl>
        {runs && runs.length > 0 && (
          <div className="border-t border-[var(--line)] pt-2">
            <span className={lbl}>Gespeicherte Läufe</span>
            <div className="space-y-1">{runs.slice(0, 5).map((r) => (
              <button key={r.runId} onClick={() => onOpen(r.runId)} className="flex w-full items-center gap-2 rounded px-1.5 py-1 text-left hover:bg-[var(--panel-3)]">
                <span className="mono text-[var(--fg-dim)]">{r.createdUtc.slice(0, 16).replace("T", " ")}</span><span>{r.sessions}</span>{r.risk && <span className="text-[var(--gold)]">Szenario</span>}
                <span className={cn("mono ml-auto font-semibold", r.net >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{money(r.net, 0)}</span>
              </button>
            ))}</div>
          </div>
        )}
      </section>
    </div>
  );
}
