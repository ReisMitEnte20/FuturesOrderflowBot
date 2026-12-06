// Backtest-Formular Smart Orderflow V2 (docs/SMART_ORDERFLOW_V2_RULES.md): Konfiguration, Version (eingefroren), Instrument, Zeitraum, Sessions, Datenquelle,
// Positionsgröße/Risikomodell, Kosten (aus config/), Trade-Management. Ein Start rechnet IMMER alle 22 vorab festgelegten Konfigurationen; die Auswahl hier
// ergibt zusätzlich eine eigene Zelle (Ausstieg/Risiko) – sie ändert weder Signale noch Primärkennzahlen. Nur Simulation, keine Orders.
import { useEffect, useRef, useState } from "react";
import { cn } from "@/lib/utils";
import { money } from "@/lib/backtestingApi";
import { ofv2Api, type OfV2Config, type OfV2RunSummary } from "@/lib/ofv2Api";

export const OFV2_STRATEGY = { id: "smart-orderflow-v2", label: "Smart Orderflow V2 – Adaptive POI Trader" };

const lbl = "mb-0.5 block text-[11px] text-[var(--fg-faint)]";
const box = "h-8 w-full rounded-md border border-[var(--line)] bg-[var(--bg-2)] px-2 text-[12px] text-[var(--fg)]";
type Sess = "Beide" | "London" | "NewYork";
type Risk = "1" | "2" | "beispiel-a" | "beispiel-b";
const RISKS: { key: Risk; label: string; note: string }[] = [
  { key: "1", label: "1 MNQ fest", note: "Hauptvergleich – alle Primärkennzahlen" },
  { key: "2", label: "2 MNQ fest", note: "lineare Skalierung, gleiche Signale" },
  { key: "beispiel-a", label: "Beispiel A", note: "150 USD/Trade, max. 3 MNQ, Tageslimit 300, DD-Limit 1 500, Pause nach 3 Verlusten – Beispiel, nicht Ihre Einstellung" },
  { key: "beispiel-b", label: "Beispiel B", note: "ATR-Stop 1,5 × ATR14, 100 USD/Trade, max. 2 MNQ, Tageslimit 200 – Beispiel, nicht Ihre Einstellung" },
];

export function OrderflowV2Start({ strategySelect, onOpen }: { strategySelect: React.ReactNode; onOpen: (runId: string) => void }) {
  const [cfg, setCfg] = useState<OfV2Config | null>(null);
  const [runs, setRuns] = useState<OfV2RunSummary[] | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [config, setConfig] = useState("router");
  const [sessions, setSessions] = useState<Sess>("Beide");
  const [from, setFrom] = useState(""), [to, setTo] = useState("");
  const [slip, setSlip] = useState(1);
  const [risk, setRisk] = useState<Risk>("1");
  const [exit, setExit] = useState("");
  const [busy, setBusy] = useState(false);
  const lock = useRef(false);
  useEffect(() => {
    const ac = new AbortController();
    ofv2Api.config(ac.signal).then((c) => { setCfg(c); setSlip(c.slippageTicks); }).catch((e) => !ac.signal.aborted && setErr(String(e?.message ?? e)));
    ofv2Api.runs(ac.signal).then(setRuns).catch(() => setRuns([]));
    return () => ac.abort();
  }, []);
  const start = async () => {
    if (lock.current) return;
    lock.current = true; setBusy(true); setErr(null);
    try {
      const fixed = risk === "1" || risk === "2";
      const r = await ofv2Api.start({
        sessions: sessions === "Beide" ? null : sessions, from: from || null, to: to || null, slippageTicks: slip, config,
        exit: exit || null, risk: fixed ? null : risk, contracts: fixed ? Number(risk) : null,
      });
      onOpen(r.runId);
    } catch (e) { setErr(e instanceof Error ? e.message : String(e)); }
    finally { setBusy(false); lock.current = false; }
  };
  const std = runs?.find((r) => r.standard) ?? null;
  const groups = cfg ? [...new Set(cfg.configs.map((c) => c.group))] : [];
  const seg = (on: boolean) => cn("flex-1 rounded-md text-[12px] transition-colors duration-150", on ? "bg-grad-brand font-semibold text-[var(--bg)]" : "border border-[var(--line-2)] text-[var(--fg)]");
  return (
    <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,1fr)]" data-testid="ofv2-start">
      <section aria-label="Neuer Backtest" className="space-y-2.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3">
        {strategySelect}
        <div className="grid grid-cols-[minmax(0,1fr)_150px_110px] gap-2">
          <label><span className={lbl}>Konfiguration (eigene Zelle)</span>
            <select value={config} onChange={(e) => setConfig(e.target.value)} className={box} data-testid="ofv2-config">
              {groups.map((g) => <optgroup key={g} label={g}>{cfg!.configs.filter((c) => c.group === g).map((c) => <option key={c.id} value={c.id}>{c.no}. {c.label}</option>)}</optgroup>)}
            </select></label>
          <div><span className={lbl}>Version</span><div className={cn(box, "flex items-center")} title={cfg?.rulesDoc}>eingefroren {cfg?.frozenAt.split("-").reverse().join(".") ?? "…"}</div></div>
          <div><span className={lbl}>Instrument</span><div className={cn(box, "flex items-center")}>{cfg?.instrument ?? "MNQ"}</div></div>
        </div>
        <div><span className={lbl}>Sessions</span>
          <div className="flex h-8 gap-1" role="group" aria-label="Sessions" data-testid="ofv2-sessions">
            {(["London", "NewYork", "Beide"] as Sess[]).map((s) => <button key={s} onClick={() => setSessions(s)} aria-pressed={sessions === s} className={seg(sessions === s)}>{s === "Beide" ? "beide · ein Konto" : s === "NewYork" ? "New York" : "London"}</button>)}
          </div></div>
        <div className="grid grid-cols-2 gap-2">
          <label><span className={lbl}>Von (leer = alle 448 Sessions)</span><input type="date" value={from} onChange={(e) => setFrom(e.target.value)} className={box} data-testid="ofv2-from" /></label>
          <label><span className={lbl}>Bis</span><input type="date" value={to} onChange={(e) => setTo(e.target.value)} className={box} data-testid="ofv2-to" /></label>
        </div>
        <div><span className={lbl}>Datenquelle</span>
          <div className="flex h-8 gap-1" role="group" aria-label="Datenquelle">
            <button aria-pressed className={seg(true)}>1m-Kerzen + 1m-Footprint (lokal)</button>
            <button disabled title="Für die 448 Sessions liegen keine echten Ticks vor" className="flex-1 rounded-md border border-[var(--line)] text-[12px] text-[var(--fg-faint)]">4RxV – nur mit echten Ticks</button>
          </div></div>
        <div><span className={lbl}>Positionsgröße / Risikomodell</span>
          <div className="flex h-8 gap-1" role="group" aria-label="Risiko" data-testid="ofv2-risk">
            {RISKS.map((x) => <button key={x.key} onClick={() => setRisk(x.key)} aria-pressed={risk === x.key} className={seg(risk === x.key)}>{x.label}</button>)}
          </div>
          <p className="mt-1 text-[11px] text-[var(--fg-dim)]">{RISKS.find((x) => x.key === risk)!.note}</p></div>
        <div className="grid grid-cols-2 gap-2">
          <div><span className={lbl}>Gebühren je Seite</span><div className={cn(box, "flex items-center")} title="aus config/fees">{cfg ? `${money(cfg.feePerSide)} USD${cfg.feeIsExample ? " (Beispielprofil)" : ""}` : "…"}</div></div>
          <div><span className={lbl}>Slippage je Seite</span>
            <div className="flex h-8 gap-1" role="group" aria-label="Slippage">
              {[1, 2, 3].map((s) => <button key={s} onClick={() => setSlip(s)} aria-pressed={slip === s} className={seg(slip === s)}>{s} Tick</button>)}
            </div></div>
        </div>
        <label className="block"><span className={lbl}>Trade-Management (eigene Zelle)</span>
          <select value={exit} onChange={(e) => setExit(e.target.value)} className={box} data-testid="ofv2-exit">
            <option value="">Primärausstieg je Strategie (S1/S3: V1 · S2/S4: Gegenzone)</option>
            {(cfg?.exits ?? []).filter((x) => x.id !== "Free").map((x) => <option key={x.id} value={x.id}>{x.label}</option>)}
          </select></label>
        {err && <p className="text-[12px] text-[var(--red)]" role="alert">{err}</p>}
        <div className="space-y-2 border-t border-[var(--line)] pt-2.5">
          <button onClick={start} disabled={busy || !cfg || cfg.running} data-testid="bt-start" className="h-10 w-full rounded-md bg-grad-brand text-sm font-semibold text-[var(--bg)] disabled:opacity-50">
            {busy || cfg?.running ? "Rechnet 448 Sessions, 22 Konfigurationen, Monte Carlo (ca. 5 min) …" : "Backtest starten"}</button>
          {std && <button onClick={() => onOpen(std.runId)} data-testid="ofv2-open-last" className="h-9 w-full rounded-md border border-[var(--cyan)] text-[13px] text-[var(--cyan)]">
            Letztes Standard-Ergebnis öffnen · {std.convincing} von 22 überzeugend</button>}
        </div>
      </section>
      <section className="space-y-2 rounded-lg border border-[var(--line)] bg-[var(--panel)] p-3 text-[12px]" data-testid="ofv2-rules">
        <div className="flex items-baseline justify-between"><h3 className="text-[14px] font-semibold text-[var(--fg)]">Regeln (vor dem ersten Lauf festgelegt)</h3><span className="text-[11px] text-[var(--gold)]">{cfg?.rulesDoc ?? ""}</span></div>
        <dl className="grid grid-cols-[96px_minmax(0,1fr)] gap-x-3 gap-y-1 text-[var(--fg)]">
          <dt className="text-[var(--fg-dim)]">Regime</dt><dd>nur geschlossene 5m-Kerzen: Struktur, VWAP-Steigung/-Abstand, ATR rel., POC-Verschiebung, Volumen rel., Opening Range</dd>
          <dt className="text-[var(--fg-dim)]">Zonen</dt><dd>P1 Vorsession-POC/VAH/VAL · P2 HVN/LVN, VWAP ±σ, OR · P3 Swings, gleiche Hochs/Tiefs, Absorption, Retest</dd>
          <dt className="text-[var(--fg-dim)]">S1</dt><dd>NY POC Reaction V1 unverändert + übrige Vorsession-Level</dd>
          <dt className="text-[var(--fg-dim)]">S2</dt><dd>Absorption Trap (voll / nur HA / nur Divergenz)</dd>
          <dt className="text-[var(--fg-dim)]">S3 / S4</dt><dd>Trend Continuation · Breakout Acceptance</dd>
          <dt className="text-[var(--fg-dim)]">Router</dt><dd>Trend → S3/S4 · Seitwärts → S2/S1 · Ausbruch → S4 · unklar → kein Einstieg (Hypothese, gegen „ohne Regime“ geprüft)</dd>
          <dt className="text-[var(--fg-dim)]">Fills</dt><dd>Signal am 1m-Schluss, Open nächste 1m ± Slippage, Stop zuerst · max. 1 Position</dd>
          <dt className="text-[var(--fg-dim)]">Daten</dt><dd>02.01.–24.11.2026 · bekannte Research-Historie, kein Holdout</dd>
        </dl>
        {runs && runs.length > 0 && (
          <div className="border-t border-[var(--line)] pt-2">
            <span className={lbl}>Gespeicherte Läufe</span>
            <div className="space-y-1">{runs.slice(0, 5).map((r) => (
              <button key={r.runId} onClick={() => onOpen(r.runId)} className="flex w-full items-center gap-2 rounded px-1.5 py-1 text-left hover:bg-[var(--panel-3)]">
                <span className="mono text-[var(--fg-dim)]">{r.createdUtc.slice(0, 16).replace("T", " ")}</span><span>{r.standard ? "Standard" : r.period}</span>
                <span className="text-[var(--fg-dim)]">beste: {r.best}</span>
                <span className={cn("mono ml-auto font-semibold", r.bestNet >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{money(r.bestNet, 0)}</span>
              </button>
            ))}</div>
          </div>
        )}
      </section>
    </div>
  );
}
