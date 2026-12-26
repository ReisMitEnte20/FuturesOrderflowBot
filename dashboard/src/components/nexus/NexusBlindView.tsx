// PROJECT NEXUS – BLIND REPLAY „Mensch vs. Algorithmus“: zufällige DEV-Sitzung, Datum/Wochentag verborgen, Sitzungsuhr,
// optionaler Preisversatz. Der Server liefert nur Daten bis zum gewährten Cursor; jede Entscheidung wird sofort serverseitig
// gespeichert (Hashkette) und ist unveränderlich, sobald der Cursor weiterläuft. Aufdecken erst nach dem Ende.
// Virtuell: keine Orders, keine Broker-Verbindung, keine Kontodaten. Der Bot sieht die Entscheidungen des Menschen nie.
import { useEffect, useMemo, useRef, useState } from "react";
import { Link } from "react-router";
import { DataNotice, KV, Panel, Pill, PnlText } from "@/components/cc/ui";
import { cn } from "@/lib/utils";
import { applyWindow, NexusDataError, prefixAt, type Session } from "@/lib/nexus/nexusData";
import { hms, instrumentFrame, pxText, TF_SEC, type InstrumentFrame } from "@/lib/nexus/nexusView";
import { blindStep, jumpTargets, nextBoundary } from "@/lib/nexus/nexusPlay";
import {
  blindAdvance, blindDecide, blindFinish, blindReveal, blindStart, blindStatus, blindWindow,
  type BlindStatus, type BlindTrade, type BlindWindowHead, type DecideRequest, type Reveal,
} from "@/lib/nexus/nexusApi";
import { ChartControls, DEFAULT_SETTINGS, NexusChartGrid, type ChartSettings } from "./NexusChartGrid";
import { clockText, NexusPlayBar, NO_DECISIONS, reasonText } from "./NexusParts";
import type { TradeMark } from "./nexusDraw";

const errText = (e: unknown) => (e instanceof Error ? e.message : String(e));
type Action = DecideRequest["action"];
const ACTIONS: { v: Action; label: string }[] = [
  { v: "long", label: "Long (virtuell)" }, { v: "short", label: "Short (virtuell)" }, { v: "skip", label: "Kein Trade (Skip)" }, { v: "exit", label: "Ausstieg (virtuell)" },
];
const ACTION_TEXT: Record<string, string> = { long: "Long", short: "Short", skip: "Kein Trade", exit: "Ausstieg" };
interface Form { action: Action; stop: string; target: string; reason: string; confidence: number | null; replacesSeq: number | null }
const EMPTY_FORM: Form = { action: "long", stop: "", target: "", reason: "", confidence: null, replacesSeq: null };
const fmt2 = (x: number | null | undefined) => (x == null ? "–" : x.toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
const num = (s: string) => { const t = s.trim().replace(/\s/g, "").replace(",", "."); return t === "" ? null : Number(t); };

export function NexusBlindView() {
  const [status, setStatus] = useState<BlindStatus | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [note, setNote] = useState<string | null>(null);
  const [session, setSession] = useState<Session | null>(null);
  const [head, setHead] = useState<BlindWindowHead | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState(5);
  const [reveal, setReveal] = useState<Reveal | null>(null);
  const [offsetOn, setOffsetOn] = useState(true);
  const [startAt, setStartAt] = useState<"preRth" | "session">("preRth");
  const [form, setForm] = useState<Form>(EMPTY_FORM);
  const [s, setS] = useState<ChartSettings>(DEFAULT_SETTINGS);
  const sessionRef = useRef<Session | null>(null);
  sessionRef.current = session;
  const inflight = useRef(false);

  const refreshStatus = () => blindStatus().then((x) => { setStatus(x); setErr(null); }, (e) => setErr(errText(e)));
  useEffect(() => { void refreshStatus(); }, []);

  const take = (w: unknown, prev: Session | null) => {
    const ss = applyWindow(prev, w);
    const h = { ...(w as Record<string, unknown>) };
    delete h.instruments; delete h.context;              // Marktdaten stecken in der Sitzung, nicht im Kopf
    setSession(ss);
    setHead(h as unknown as BlindWindowHead);
  };

  const run = async (label: string, f: () => Promise<void>) => {
    setBusy(label); setErr(null);
    try { await f(); } catch (e) { setErr(errText(e)); setPlaying(false); } finally { setBusy(null); }
  };

  const start = () => run("Sitzung wird gezogen …", async () => {
    setReveal(null); setForm(EMPTY_FORM); setNote(null);
    take(await blindStart(offsetOn, startAt), null);
    void refreshStatus();
  });
  const resume = (runId: string) => run("Sitzung wird geladen …", async () => { setReveal(null); take(await blindWindow(runId), null); });

  /** Server bewegt den Cursor (nur vorwärts); angezeigt wird ausschließlich der gewährte Stand. */
  const advance = async (req: { byMs?: number; toMs?: number }): Promise<boolean> => {
    const runId = head?.runId;
    if (!runId || inflight.current) return false;
    inflight.current = true;
    try {
      const w = await blindAdvance(runId, req);
      try { take(w, sessionRef.current); }
      catch (e) {
        if (!(e instanceof NexusDataError)) throw e;
        take(await blindWindow(runId), null);                 // Lücke/Widerspruch: alles bis zum Cursor neu laden
      }
      return true;
    } catch (e) { setErr(errText(e)); setPlaying(false); return false; }
    finally { inflight.current = false; }
  };
  const advanceRef = useRef(advance);
  advanceRef.current = advance;

  const active = head?.status === "active";
  useEffect(() => {
    if (!playing || !active) return;
    let acc = 0, timer = 0, dead = false;
    const tick = async () => {
      if (dead) return;
      const st = blindStep(speed, acc);
      acc = st.acc;
      if (st.byMs > 0 && !(await advanceRef.current({ byMs: st.byMs }))) return;
      if (!dead) timer = window.setTimeout(tick, st.intervalMs);
    };
    timer = window.setTimeout(tick, 0);
    return () => { dead = true; window.clearTimeout(timer); };
  }, [playing, speed, active, head?.runId]);
  useEffect(() => { if (head?.ended) setPlaying(false); }, [head?.ended]);

  const T = session?.cursorMs ?? 0;
  const sv = useMemo(() => (session ? prefixAt(session, session.cursorMs) : null), [session]);
  const frames = useMemo(() => {
    const out: Record<string, InstrumentFrame> = {};
    if (sv) for (const n of sv.names) out[n] = instrumentFrame(sv, n);
    return out;
  }, [sv]);
  const tick = session?.instruments.MNQ?.tickSize ?? 0.25;
  const marks = useMemo(() => {
    const tk = (px: number | null | undefined) => (px == null ? null : Math.round(px / tick));
    const m: TradeMark[] = (head?.position.trades ?? []).map((t) => ({
      who: "user", side: t.side, decisionMs: t.decisionMs, entryMs: t.entryMs, entryTicks: tk(t.entryPx), stopTicks: tk(t.stopPx),
      targetTicks: tk(t.targetPx), exitMs: t.exitMs, exitTicks: tk(t.exitPx),
    }));
    return { MNQ: m } as Record<string, TradeMark[]>;
  }, [head, tick]);
  const lastPx = useMemo(() => {
    const iv = sv?.instruments.MNQ;
    return iv && iv.sec.len ? iv.sec.c.c[iv.sec.len - 1] * tick : null;
  }, [sv, tick]);

  const submit = () => {
    if (!head) return;
    const a = form.action, stop = num(form.stop), target = num(form.target);
    const onGrid = (x: number) => Math.abs(x / tick - Math.round(x / tick)) < 1e-9;
    if (a === "long" || a === "short") {
      if (stop == null || !Number.isFinite(stop)) return setErr("Stopp angeben (Preis).");
      if (!onGrid(stop) || (target != null && !onGrid(target))) return setErr(`Preise müssen auf dem Tickraster (${tick}) liegen.`);
      if (lastPx != null && (a === "long" ? stop >= lastPx : stop <= lastPx)) return setErr(a === "long" ? "Long: Stopp muss unter dem letzten Kurs liegen." : "Short: Stopp muss über dem letzten Kurs liegen.");
      if (target != null && lastPx != null && (a === "long" ? target <= lastPx : target >= lastPx)) return setErr(a === "long" ? "Long: Ziel muss über dem letzten Kurs liegen." : "Short: Ziel muss unter dem letzten Kurs liegen.");
    }
    if (a !== "exit" && form.confidence == null) return setErr("Sicherheit (1–5) wählen.");
    setPlaying(false);
    void run("Entscheidung wird gespeichert …", async () => {
      const r = await blindDecide(head.runId, {
        action: a, stopPx: a === "long" || a === "short" ? stop : null, targetPx: a === "long" || a === "short" ? target : null,
        reason: form.reason.trim(), confidence: form.confidence, replacesSeq: form.replacesSeq,
      });
      setHead((h) => (h ? { ...h, position: r.position, decisions: r.decisions } : h));
      setForm({ ...EMPTY_FORM, action: a === "long" || a === "short" ? "exit" : "long" });
      setNote(`Gespeichert: Entscheidung Nr. ${r.seq} bei Sitzungsuhr ${hms(r.cursorMs)} (Hash ${r.hash.slice(0, 12)}…).`);
    });
  };

  const finish = () => {
    if (!head) return;
    const early = !head.ended;
    if (early && !window.confirm("Sitzung vorzeitig beenden? Danach sind keine Entscheidungen mehr möglich.")) return;
    setPlaying(false);
    void run("Sitzung wird beendet …", async () => {
      const r = await blindFinish(head.runId);
      setHead((h) => (h ? { ...h, status: r.status, progress: r.progress } : h));
      void refreshStatus();
    });
  };
  const doReveal = () => head && run("Wird aufgedeckt …", async () => { setReveal(await blindReveal(head.runId)); void refreshStatus(); });

  const L = session?.sessionLenMs ?? 0;
  const tfSec = s.tf === "D" ? 3600 : TF_SEC[s.tf];
  const ct = session ? clockText(T, null, session.rthOpenMs) : { clock: "–", sub: "" };
  const progress = head?.progress ?? status?.progress ?? null;
  const pos = head?.position;

  return (
    <div className="flex min-w-0 flex-col gap-3">
      <div className="cc-panel flex flex-wrap items-center gap-x-4 gap-y-2 px-3 py-2">
        <span className="text-[12px] text-[var(--fg)]">Mensch vs. Algorithmus</span>
        {progress && <Pill tone={progress.finished >= progress.target ? "ok" : "info"}>{progress.finished}/{progress.target} Sitzungen{progress.early ? ` · ${progress.early} vorzeitig` : ""}</Pill>}
        {status && <span className="cc-num text-[11px] text-[var(--fg-faint)]">Pool {status.available} von {status.poolSize} ungespielt · Block DEV {status.devBlock ?? "?"}</span>}
        <span className="text-[11px] text-[var(--fg-faint)]">Virtuell – keine Orders, keine Broker-Verbindung. Datum und Wochentag bleiben bis zum Aufdecken verborgen.</span>
      </div>
      {err && <DataNotice kind="error">{err}</DataNotice>}
      {status && !status.configured && <DataNotice kind="error">NEXUS-Datenordner nicht konfiguriert.</DataNotice>}
      {status && !status.costsOk && <DataNotice kind="error">Kosten nicht konfiguriert: {status.costsError ?? "config/nexus/nexus.json fehlt"} – Blind Replay gesperrt.</DataNotice>}

      {!head && (
        <Panel title="Neue Blind-Sitzung">
          <div className="flex flex-wrap items-center gap-4 px-3 py-3">
            <label className="inline-flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">
              <input type="checkbox" className="accent-[var(--cc-accent)]" checked={offsetOn} onChange={(e) => setOffsetOn(e.target.checked)} />
              Zufälliger Preisversatz (Tickraster bleibt)
            </label>
            <label className="flex items-center gap-2 text-[12px] text-[var(--fg-dim)]">
              Start
              <select className="h-8 rounded-[5px] border border-[var(--cc-line-2)] bg-[var(--cc-surface-2)] px-1.5 text-[12px] text-[var(--fg)]" value={startAt} onChange={(e) => setStartAt(e.target.value as "preRth" | "session")}>
                <option value="preRth">60 min vor RTH-Eröffnung</option>
                <option value="session">Sitzungsbeginn (Globex)</option>
              </select>
            </label>
            {status?.active ? (
              <button type="button" className="cc-btn !h-8 !text-[var(--fg)]" onClick={() => resume(status.active!.runId)} disabled={!!busy}>
                Laufende Sitzung fortsetzen (Sitzungsuhr {hms(status.active.cursorMs)})
              </button>
            ) : (
              <button type="button" className="cc-btn !h-8 !text-[var(--fg)]" onClick={start} disabled={!!busy || !status?.costsOk || !status?.available}>
                Zufällige DEV-Sitzung starten
              </button>
            )}
            {status && status.available === 0 && !status.active && <span className="text-[11px] text-[var(--cc-warn)]">Keine ungespielte Sitzung im Pool – weitere DEV-Sitzungen exportieren.</span>}
            {busy && <span className="text-[11px] text-[var(--cc-warn)]">{busy}</span>}
          </div>
          {status && status.runs.length > 0 && (
            <RunList status={status} busy={!!busy} onReveal={(runId) => run("Wird aufgedeckt …", async () => { setReveal(await blindReveal(runId)); void refreshStatus(); })} />
          )}
        </Panel>
      )}

      {head && session && (
        <>
          <div className="cc-panel px-3 py-2"><ChartControls s={s} set={setS} scales={session.scales} /></div>
          <NexusPlayBar
            mode="blind" cursorMs={T} sessionLenMs={L} playing={playing} speed={speed}
            onPlay={() => setPlaying(true)} onPause={() => setPlaying(false)} onSpeed={setSpeed}
            onStep={(ms) => { if (ms > 0) void advance({ byMs: ms }); }}
            onCandle={(d) => { if (d > 0) void advance({ toMs: nextBoundary(T, tfSec) }); }}
            onJump={(ms) => { if (ms > T) void advance({ toMs: ms }); }}
            jumps={jumpTargets(session)} clock={ct.clock} sub={`${ct.sub}${head.priceOffset ? " · Preise versetzt" : ""}`}
            busy={busy} disabled={!active ? "Sitzung beendet" : null}
          />
          <div className="grid min-w-0 grid-cols-1 gap-3 min-[1700px]:grid-cols-[minmax(0,1fr)_380px]">
            <NexusChartGrid frames={frames} names={session.names} s={s} anchor={null} marks={marks} compact />
            <div className="flex min-w-0 flex-col gap-3">
              {active ? (
                <Panel title="Entscheidung markieren (virtuell)">
                  <div className="flex flex-col gap-2 px-3 py-3" onFocus={() => setPlaying(false)}>
                    <div className="text-[11px] text-[var(--fg-faint)]">
                      Sitzungsuhr {hms(T)} · letzter Kurs MNQ {lastPx == null ? "–" : pxText(Math.round(lastPx / tick), tick)}. Abspielen pausiert, solange du hier entscheidest.
                    </div>
                    <div className="flex flex-wrap gap-1.5" role="radiogroup" aria-label="Entscheidung">
                      {ACTIONS.map((a) => (
                        <button key={a.v} type="button" role="radio" aria-checked={form.action === a.v}
                          className={cn("cc-btn !h-7", form.action === a.v && "!border-[var(--cc-accent)] !text-[var(--fg)]")}
                          onClick={() => setForm({ ...form, action: a.v })}>{a.label}</button>
                      ))}
                    </div>
                    {(form.action === "long" || form.action === "short") && (
                      <div className="grid grid-cols-2 gap-2">
                        <label className="flex flex-col gap-1 text-[11px] text-[var(--fg-faint)]">Stopp (Preis)
                          <input inputMode="decimal" className="h-8 rounded-[5px] border border-[var(--cc-line-2)] bg-[var(--cc-surface-2)] px-2 text-[12px] text-[var(--fg)]" value={form.stop} onChange={(e) => setForm({ ...form, stop: e.target.value })} />
                        </label>
                        <label className="flex flex-col gap-1 text-[11px] text-[var(--fg-faint)]">Ziel (optional)
                          <input inputMode="decimal" className="h-8 rounded-[5px] border border-[var(--cc-line-2)] bg-[var(--cc-surface-2)] px-2 text-[12px] text-[var(--fg)]" value={form.target} onChange={(e) => setForm({ ...form, target: e.target.value })} />
                        </label>
                      </div>
                    )}
                    <label className="flex flex-col gap-1 text-[11px] text-[var(--fg-faint)]">Begründung
                      <textarea rows={3} maxLength={1000} className="rounded-[5px] border border-[var(--cc-line-2)] bg-[var(--cc-surface-2)] px-2 py-1 text-[12px] text-[var(--fg)]" value={form.reason} onChange={(e) => setForm({ ...form, reason: e.target.value })} />
                    </label>
                    {form.action !== "exit" && (
                      <div className="flex items-center gap-1.5 text-[11px] text-[var(--fg-faint)]" role="radiogroup" aria-label="Sicherheit">
                        Sicherheit
                        {[1, 2, 3, 4, 5].map((c) => (
                          <button key={c} type="button" role="radio" aria-checked={form.confidence === c}
                            className={cn("cc-btn !h-7 !w-7 !justify-center !px-0", form.confidence === c && "!border-[var(--cc-accent)] !text-[var(--fg)]")}
                            onClick={() => setForm({ ...form, confidence: c })}>{c}</button>
                        ))}
                      </div>
                    )}
                    {form.replacesSeq != null && (
                      <div className="text-[11px] text-[var(--cc-warn)]">Ersetzt Entscheidung Nr. {form.replacesSeq} (nur solange der Cursor steht). <button type="button" className="underline" onClick={() => setForm({ ...form, replacesSeq: null })}>abbrechen</button></div>
                    )}
                    <button type="button" className="cc-btn !h-8 justify-center !text-[var(--fg)]" onClick={submit} disabled={!!busy}>Entscheidung markieren (virtuell)</button>
                    {note && <div className="text-[11px] text-[var(--cc-up)]">{note}</div>}
                  </div>
                </Panel>
              ) : (
                <Panel title="Sitzung beendet">
                  <div className="flex flex-col gap-2 px-3 py-3">
                    {!reveal && <button type="button" className="cc-btn !h-8 justify-center !text-[var(--fg)]" onClick={doReveal} disabled={!!busy}>Aufdecken: Datum, Bot-Vergleich, Kosten</button>}
                    <button type="button" className="cc-btn !h-8 justify-center" onClick={() => { setHead(null); setSession(null); setReveal(null); void refreshStatus(); }}>Zurück / nächste Sitzung</button>
                  </div>
                </Panel>
              )}
              <Panel title="Virtuelle Position">
                <div className="px-3 py-2">
                  <KV k="Status" v={pos?.open ? (pos.openState === "pending" ? "Einstieg in der nächsten Sekunde" : "offen") : "flach"} />
                  <KV k="Offen (Ticks)" v={pos?.openTicks == null ? "–" : `${pos.openTicks > 0 ? "+" : ""}${pos.openTicks}`} />
                  <KV k="Realisiert netto" v={<PnlText value={pos?.realizedNetUsd ?? 0} />} />
                  <div className="mt-1 text-[10.5px] text-[var(--fg-faint)]">Einstieg zur nächsten Sekunde nach der Entscheidung, Slippage und Gebühren aus config/nexus.</div>
                </div>
                {pos && pos.trades.length > 0 && <UserTrades trades={pos.trades} />}
              </Panel>
              <Panel title="Deine Entscheidungen" actions={<span className="text-[10.5px] text-[var(--fg-faint)]">gespeichert, Hashkette</span>}>
                {head.decisions.length === 0 ? <DataNotice kind="empty">Noch keine Entscheidung markiert.</DataNotice> : (
                  <div className="max-h-[260px] overflow-auto">
                    <table className="cc-table">
                      <thead><tr><th>Nr.</th><th>Uhr</th><th>Aktion</th><th className="num">Stopp</th><th className="num">Ziel</th><th className="num">Sich.</th><th>Status</th></tr></thead>
                      <tbody>
                        {head.decisions.slice().reverse().map((d) => (
                          <tr key={d.seq} className="cc-row" title={d.reason || undefined}>
                            <td className="cc-num text-[11px]">{d.seq}</td>
                            <td className="cc-num text-[11px]">{hms(d.cursorMs)}</td>
                            <td className="text-[11px]">{ACTION_TEXT[d.action] ?? d.action}</td>
                            <td className="num cc-num text-[11px]">{fmt2(d.stopPx)}</td>
                            <td className="num cc-num text-[11px]">{fmt2(d.targetPx)}</td>
                            <td className="num cc-num text-[11px]">{d.confidence ?? "–"}</td>
                            <td className="text-[11px]">
                              {d.replaced ? <span className="text-[var(--fg-faint)]">ersetzt</span> : d.editable ? (
                                <button type="button" className="underline text-[var(--cc-accent)]" onClick={() => setForm({
                                  action: d.action, stop: d.stopPx == null ? "" : String(d.stopPx), target: d.targetPx == null ? "" : String(d.targetPx),
                                  reason: d.reason, confidence: d.confidence, replacesSeq: d.seq,
                                })}>ersetzen</button>
                              ) : <span className="text-[var(--fg-faint)]">fest</span>}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
                {active && (
                  <div className="px-3 py-2">
                    <button type="button" className="cc-btn !h-7" onClick={finish} disabled={!!busy}>{head.ended ? "Sitzung abschließen" : "Sitzung vorzeitig beenden"}</button>
                  </div>
                )}
              </Panel>
            </div>
          </div>
        </>
      )}
      {reveal && <RevealPanel r={reveal} />}
    </div>
  );
}

function RunList({ status, busy, onReveal }: { status: BlindStatus; busy: boolean; onReveal: (runId: string) => void }) {
  return (
    <div className="max-h-[220px] overflow-auto border-t border-[var(--cc-line)]">
      <table className="cc-table">
        <thead><tr><th>Lauf</th><th>Status</th><th className="num">Entscheidungen</th><th>Sitzung</th></tr></thead>
        <tbody>
          {status.runs.map((r) => (
            <tr key={r.runId} className="cc-row">
              <td className="cc-num text-[11px]">{r.runId.slice(0, 8)}</td>
              <td className="text-[11px]">{r.status === "finished" ? `beendet${r.early ? " (vorzeitig)" : ""}` : r.status}</td>
              <td className="num cc-num text-[11px]">{r.decisions}</td>
              <td className="text-[11px]">
                {r.day ? <Link className="underline text-[var(--cc-accent)]" to={`/nexus?view=lab&id=${r.sessionId}`}>{r.day} · {r.weekday} (im Lab)</Link>
                  : r.status === "finished" ? <button type="button" className="underline text-[var(--cc-accent)] disabled:opacity-40" disabled={busy} onClick={() => onReveal(r.runId)}>verborgen – aufdecken</button>
                  : <span className="text-[var(--fg-faint)]">verborgen</span>}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function UserTrades({ trades, showTrue }: { trades: BlindTrade[]; showTrue?: boolean }) {
  const px = (shown: number | null, tru: number | null | undefined) => (showTrue && tru != null ? `${fmt2(shown)} → ${fmt2(tru)}` : fmt2(shown));
  return (
    <div className="max-h-[260px] overflow-auto">
      <table className="cc-table">
        <thead><tr><th>Nr.</th><th>Seite</th><th className="num">Einstieg</th><th className="num">Stopp</th><th className="num">Ziel</th><th className="num">Ausstieg</th><th>Grund</th><th className="num">Netto</th></tr></thead>
        <tbody>
          {trades.map((t) => (
            <tr key={t.seq} className="cc-row" title={t.reason || undefined}>
              <td className="cc-num text-[11px]">{t.seq}</td>
              <td className={cn("text-[11px]", t.side > 0 ? "cc-up" : "cc-down")}>{t.side > 0 ? "▲ Long" : "▼ Short"}</td>
              <td className="num cc-num text-[11px]">{t.entryMs == null ? "wartet" : px(t.entryPx, t.entryPxTrue)}</td>
              <td className="num cc-num text-[11px]">{px(t.stopPx, t.stopPxTrue)}</td>
              <td className="num cc-num text-[11px]">{px(t.targetPx, t.targetPxTrue)}</td>
              <td className="num cc-num text-[11px]">{t.exitMs == null ? (t.state === "open" ? "offen" : "–") : px(t.exitPx, t.exitPxTrue)}</td>
              <td className="text-[11px]">{reasonText(t.exitReason)}</td>
              <td className="num"><PnlText value={t.netUsd ?? null} /></td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

const pair = (shown: number | null | undefined, tru: number | null | undefined) => (tru != null && tru !== shown ? `${fmt2(shown)} → ${fmt2(tru)}` : fmt2(shown));

function RevealPanel({ r }: { r: Reveal }) {
  const c = r.comparison, bot = r.bot;
  const off = r.priceOffset.enabled ? Object.entries(r.priceOffset.points).map(([k, v]) => `${k} ${v >= 0 ? "+" : ""}${fmt2(v)} Pkt`).join(" · ") : "kein Versatz";
  return (
    <Panel title={`Aufgedeckt: ${r.day} · ${r.weekday}`} actions={<Link className="cc-btn !h-7" to={`/nexus?view=lab&id=${r.sessionId}`}>Im Lab ansehen</Link>}>
      <div className="grid grid-cols-1 gap-3 p-3 xl:grid-cols-3">
        <div>
          <div className="cc-title mb-1">Rahmen</div>
          <KV k="Preisversatz" v={off} />
          <KV k="Gebühr je Seite" v={`${fmt2(r.costs.feePerSideUsd)} $`} />
          <KV k="Slippage je Ausführung" v={`${r.costs.slippageTicksPerSide} Tick`} />
          <KV k="Tickwert" v={`${fmt2(r.costs.tickValue)} $`} />
          <KV k="Kontrakte" v={r.costs.contracts} />
          <KV k="Beendet" v={r.early ? `vorzeitig bei ${hms(r.finishedCursorMs)}` : "am Sitzungsende"} />
          <KV k="Hashkette" v={r.chain.ok ? `ok · ${r.chain.records} Einträge · ${r.chain.lastHash.slice(0, 12)}…` : `FEHLER: ${r.chain.error ?? "?"}`} />
          <KV k="Fortschritt" v={`${r.progress.finished}/${r.progress.target} Sitzungen`} />
        </div>
        <div>
          <div className="cc-title mb-1">Mensch vs. Bot (netto nach Kosten)</div>
          <KV k="Mensch netto" v={<PnlText value={r.user.netUsd} />} />
          <KV k="Entscheidungen / Skips" v={`${r.user.decisions} / ${r.user.skips}`} />
          {bot.available ? <KV k={`Bot netto (${bot.strategy ?? "Strategiekern"})`} v={<PnlText value={bot.netUsd ?? 0} />} /> : <DataNotice kind={bot.invalid ? "error" : "empty"} className="!px-0">{bot.invalid ? bot.reason : NO_DECISIONS}</DataNotice>}
          {c.available && (
            <>
              <KV k="Differenz (Mensch − Bot)" v={<PnlText value={c.netDiffUsd ?? 0} />} />
              <KV k="Verpasste Gewinne" v={<PnlText value={c.missedGainsUsd ?? 0} />} title="Gewinn-Trades des Bots, in denen der Mensch keine Position hatte" />
              <KV k="Vermiedene Verluste" v={<PnlText value={c.avoidedLossesUsd ?? 0} />} title="Verlust-Trades des Bots, in denen der Mensch keine Position hatte" />
              {bot.skipped?.dayFilter && <KV k="Bot-Tagesfilter" v={bot.skipped.reason ?? "ja"} />}
            </>
          )}
          {c.note && <div className="mt-1 text-[10.5px] text-[var(--fg-faint)]">{c.note}</div>}
        </div>
        <div>
          <div className="cc-title mb-1">Timing und Stopps (gleiche Richtung, ±{c.matchWindowMinutes ?? 30} min)</div>
          {c.available && c.pairs && c.pairs.length > 0 ? (
            <table className="cc-table">
              <thead><tr><th>Bot</th><th className="num">Einstieg Δ s</th><th className="num">Δ Ticks</th><th className="num">Stopp M/B</th><th className="num">Netto M/B</th></tr></thead>
              <tbody>
                {c.pairs.map((p) => (
                  <tr key={`${p.botIndex}-${p.userSeq}`} className="cc-row">
                    <td className="cc-num text-[11px]">#{p.botIndex + 1}</td>
                    <td className="num cc-num text-[11px]">{p.entryDeltaS > 0 ? "+" : ""}{p.entryDeltaS.toLocaleString("de-DE")}</td>
                    <td className="num cc-num text-[11px]">{p.entryDeltaTicks > 0 ? "+" : ""}{p.entryDeltaTicks}</td>
                    <td className="num cc-num text-[11px]">{p.stopDistUserTicks}/{p.stopDistBotTicks}</td>
                    <td className="num cc-num text-[11px]">{fmt2(p.netUserUsd)}/{fmt2(p.netBotUsd)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          ) : <DataNotice kind="empty" className="!px-0">{c.available ? "Keine gemeinsamen Trades (gleiche Richtung im Zeitfenster)." : c.reason ?? NO_DECISIONS}</DataNotice>}
          {c.available && <div className="mt-1 text-[10.5px] text-[var(--fg-faint)]">Nur Bot: {c.botOnly?.length ?? 0} · nur Mensch: {c.userOnly?.length ?? 0}. Δ Ticks &gt; 0 = Mensch ungünstiger eingestiegen.</div>}
        </div>
      </div>
      {r.user.trades.length > 0 && (
        <div className="border-t border-[var(--cc-line)]">
          <div className="cc-title px-3 pt-2">Deine Trades (angezeigt → echt)</div>
          <UserTrades trades={r.user.trades} showTrue />
        </div>
      )}
      {bot.available && bot.trades && bot.trades.length > 0 && (
        <div className="border-t border-[var(--cc-line)] px-3 py-2">
          <div className="cc-title mb-1">Bot-Trades (angezeigt → echt)</div>
          <table className="cc-table">
            <thead><tr><th>Seite</th><th className="num">Einstieg</th><th className="num">Stopp</th><th className="num">Ziel</th><th className="num">Ausstieg</th><th>Grund</th><th className="num">Gebühren</th><th className="num">Netto</th></tr></thead>
            <tbody>
              {bot.trades.map((t, i) => (
                <tr key={i} className="cc-row">
                  <td className={cn("text-[11px]", t.side > 0 ? "cc-up" : "cc-down")}>{t.side > 0 ? "▲ Long" : "▼ Short"}</td>
                  <td className="num cc-num text-[11px]">{pair(t.entryPx, t.entryPxTrue)}</td>
                  <td className="num cc-num text-[11px]">{pair(t.stopPx, t.stopPxTrue)}</td>
                  <td className="num cc-num text-[11px]">{pair(t.targetPx, t.targetPxTrue)}</td>
                  <td className="num cc-num text-[11px]">{pair(t.exitPx, t.exitPxTrue)}</td>
                  <td className="text-[11px]">{reasonText(t.reason)}</td>
                  <td className="num cc-num text-[11px]">{fmt2(t.feesUsd)} $</td>
                  <td className="num"><PnlText value={t.netUsd} /></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Panel>
  );
}
