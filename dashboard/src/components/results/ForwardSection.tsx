// „Vorwärtstest seit …“ im Eval60-Bericht: EIN simuliertes LucidFlex-50K-Konto B/R0 auf neuen MNQ-Sessions nach dem Freeze (docs/LUCID_FORWARD_REGISTER.md).
// Oben ohne Scrollen: Sessions, Signale/Trades, Konto, Geld, Stichtage. Darunter Tagesliste mit Replay und „Meine Entscheidung“.
// Nur Simulation – keine Orders, keine Broker-Verbindung, keine Live-Controls. Echte Bankzahlungen erscheinen nur mit Zahlungsbeleg (derzeit keine).
import { useEffect, useMemo, useRef, useState } from "react";
import { cn } from "@/lib/utils";
import { useReplayPlayer } from "@/components/chartreplay/useReplayPlayer";
import {
  forwardApi, candlesAt, fullCandles, minuteIndex, visibleBot, visibleMarks, catsOf, cutText, liveVerdict, gap, sameOpportunity, firstMarks, amendmentsOf, autoLine,
  CATS, VERDICTS, K_FORWARD, K_MISSING, K_PRERUN, K_PENDING, K_AFTERGAP,
  type FwdView, type FwdReplay, type FwdRecorder, type LiveState, type FwdVerdict, type FwdDecision, type Cat, type ForwardAutoStatus,
} from "@/lib/forwardApi";
import { Chip } from "./LucidFlexReport";
import { ForwardIngestV2Table } from "./ForwardIngestV2Table";

export interface FwState { sess: string | null; probe: boolean; cat: string | null }
type OnFw = (x: Partial<FwState>) => void;

const usd = (n: number | null | undefined) => (n == null ? "–" : `${n < 0 ? "−" : ""}${Math.abs(n).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })} USD`);
const dDE = (iso: string | null) => (iso ? `${iso.slice(8, 10)}.${iso.slice(5, 7)}.${iso.slice(0, 4)}` : "–");
const hms = (ms: number) => new Date(ms).toISOString().slice(11, 19);
const sessLabel = (k: string) => (k === "NewYork" ? "New York" : k);
const btn = "h-7 rounded border border-[var(--line-2)] px-2 text-[12px] text-[var(--fg)] disabled:opacity-40";
const on = "h-7 rounded bg-[var(--key)] px-2 text-[12px] font-semibold text-black";

function Tile({ title, children, testid, tone }: { title: string; children: React.ReactNode; testid: string; tone?: "warn" }) {
  return (
    <div className={cn("rounded-lg border bg-[var(--panel)] px-3 py-2", tone === "warn" ? "border-[var(--gold)]" : "border-[var(--line)]")} data-testid={testid}>
      <div className="text-[11px] text-[var(--fg-dim)]">{title}</div>
      <div className="mt-0.5 space-y-0.5 text-[12px] text-[var(--fg)]">{children}</div>
    </div>
  );
}

function LiveBadge() {
  const [live, setLive] = useState<LiveState | null>(null);
  const [rec, setRec] = useState<FwdRecorder | null>(null);
  const [now, setNow] = useState(Date.now());
  useEffect(() => {
    let stop = false;
    const tick = () => {
      forwardApi.live().then((x) => !stop && setLive(x)).catch(() => !stop && setLive(null));
      forwardApi.recorder().then((x) => !stop && setRec(x)).catch(() => !stop && setRec(null));
      setNow(Date.now());
    };
    tick(); const id = window.setInterval(tick, 5000);
    return () => { stop = true; window.clearInterval(id); };
  }, []);
  const v = liveVerdict(live, now);
  const writing = rec?.ageSeconds != null && rec.ageSeconds < 30;
  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-[12px]" data-testid="fw-live" data-ok={String(v.ok)} data-writing={String(writing)}>
      <span className={cn("inline-flex items-center gap-1.5 font-semibold", v.ok ? "text-[var(--key)]" : "text-[var(--gold)]")}>
        <span aria-hidden className={cn("inline-block h-2 w-2 rounded-full", v.ok ? "bg-[var(--key)]" : "bg-[var(--gold)]")} />Empfang: {v.text}
      </span>
      <span className={writing ? "text-[var(--key)]" : "text-[var(--fg-dim)]"} data-testid="fw-recorder">
        Recorder: {rec?.file ? `${rec.captureId}/${rec.file} · ${(rec.bytes / 1e6).toLocaleString("de-DE", { maximumFractionDigits: 1 })} MB · ${rec.note}` : rec?.note ?? "–"}
      </span>
      <AutoIngestLine />
    </div>
  );
}

/** Automatischer Import (nur lesen): zentrales Register?, letzter und nächster Lauf. Kein Schalter – ein-/ausgeschaltet wird nur über die Festlegung. */
function AutoIngestLine() {
  const [a, setA] = useState<ForwardAutoStatus | null>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    let stop = false;
    const tick = () => forwardApi.auto().then((x) => { if (!stop) { setA(x); setFailed(false); } }).catch(() => !stop && setFailed(true));
    tick(); const id = window.setInterval(tick, 30000);
    return () => { stop = true; window.clearInterval(id); };
  }, []);
  const l = !a && !failed ? { tone: "warn" as const, text: "Automatischer Import: lade Status …" } : autoLine(failed ? null : a);
  return (
    <span className={cn("basis-full", l.tone === "ok" ? "text-[var(--key)]" : l.tone === "bad" ? "text-[var(--red)]" : "text-[var(--gold)]")} data-testid="fw-auto" data-tone={l.tone}
      title={a ? `Register: ${a.registerDir}\nMitschnitte: ${a.captureRoot}\nSicherung: ${a.backupDir ?? "keine"}\nProtokoll: ${a.logPath}` : undefined}>
      {l.text}
    </span>
  );
}

export function ForwardSection({ state, onState }: { state: FwState; onState: OnFw }) {
  const [view, setView] = useState<FwdView | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [ingest, setIngest] = useState<string[] | null>(null);
  const load = (ac?: AbortController) => forwardApi.view(ac?.signal).then(setView).catch((e) => { if (!ac?.signal.aborted) setErr(String(e?.message ?? e)); });
  useEffect(() => { const ac = new AbortController(); load(ac); return () => ac.abort(); }, []);
  const runIngest = () => { setBusy(true); forwardApi.ingest().then((r) => { setView(r.view); setIngest(r.results); }).catch((e) => setErr(String(e?.message ?? e))).finally(() => setBusy(false)); };

  if (err) return <section className="rounded-lg border border-[var(--red)] p-2 text-[12px] text-[var(--red)]" role="alert" data-testid="fw-error">Vorwärtstest: {err}</section>;
  if (!view) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Vorwärtstest …</p>;
  const p = view.primary, s = view.stress, cf = view.config;
  const since = view.accountStart ?? cf.freezeUtc.slice(0, 10);
  const checksOk = view.checks.every((c) => c.ok);
  const rows = [...view.sessions].reverse();
  const cat = state.cat as Cat | null;
  const shown = cat ? rows.filter((r) => r.kind === K_FORWARD && catsOf(r.compare).includes(cat)) : rows;
  const catCount = (c: Cat) => rows.filter((r) => r.kind === K_FORWARD && catsOf(r.compare).includes(c)).length;
  const sel = state.sess?.split("|");
  const preMissing = view.sessions.filter((r) => r.kind === K_MISSING && (!view.accountStart || r.day < view.accountStart)).length;

  return (
    <section className="space-y-2 rounded-lg border border-[var(--cyan)] p-2" data-testid="fw-section">
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-[15px] font-semibold text-[var(--fg)]" data-testid="fw-title">Vorwärtstest seit {dDE(since)}</h2>
        <span className="text-[12px] text-[var(--fg-dim)]">{view.accountStart ? "· ein Konto, fortlaufend" : `· Freeze ${dDE(cf.freezeUtc.slice(0, 10))}, Konto noch nicht gestartet`}</span>
        <Chip title={view.strategyVersion}>B/R0 eingefroren</Chip><Chip title={cf.dllLabel}>DLL im Modell</Chip>
        <Chip tone="gold">nur Simulation · keine Orders</Chip>
        <span className={cn("text-[11px]", checksOk ? "text-[var(--key)]" : "text-[var(--red)]")} data-testid="fw-checks" title={view.checks.map((c) => `${c.ok ? "✓" : "✗"} ${c.name}: ${c.actual}`).join("\n")}>
          {checksOk ? `✓ ${view.checks.length} Prüfungen (Referenz unverändert, Pfad = Referenz)` : `✗ ${view.checks.filter((c) => !c.ok).length} Prüfung(en) fehlgeschlagen`}
        </span>
        <button className={cn(btn, "ml-auto")} onClick={runIngest} disabled={busy} data-testid="fw-ingest">{busy ? "lese ein …" : "Neue Sessions einlesen"}</button>
      </div>
      <LiveBadge />
      {ingest && <p className="text-[11px] text-[var(--fg-dim)]" data-testid="fw-ingest-result">Einlesen: {ingest.length ? ingest.join(" · ") : "0 neue Sessions (keine beendete Session nach dem Freeze im Mitschnitt)"}</p>}

      <div className="grid grid-cols-1 gap-2 md:grid-cols-4">
        <Tile title="Sessions seit Freeze" testid="fw-t-sessions" tone={view.missing - preMissing > 0 ? "warn" : undefined}>
          <div><b className="mono">{view.complete}</b> vollständig im Konto · <b className={cn("mono", view.missing && "text-[var(--gold)]")}>{view.missing}</b> fehlen</div>
          <div className="text-[11px] text-[var(--fg-dim)]">Vorlauf {view.prerun} · laufend/geplant {view.pending}
            {preMissing > 0 ? ` · davon fehlend vor Kontostart ${preMissing} (ohne Folgen fürs Konto)` : ""}{p.incompleteFrom ? ` · Konto unvollständig ab ${dDE(p.incompleteFrom)}` : ""}</div>
        </Tile>
        <Tile title="Signale · simulierte Trades" testid="fw-t-trades">
          <div><b className="mono">{view.signalCount}</b> Signale · <b className="mono">{view.tradeCount}</b> Trades</div>
          <div className="text-[11px] text-[var(--fg-dim)]">nur Kontotage; 3 MNQ fest, Market, 1 Tick Slippage</div>
        </Tile>
        <Tile title={`Konto · ${p.status} · ${p.phase}`} testid="fw-t-account">
          <div>Netto nach Kosten <b className="mono">{p.start ? usd(p.netAfterCosts) : "–"}</b></div>
          <div>Verlustpuffer <b className="mono">{usd(p.buffer)}</b></div>
          <div title={p.toPassNote ?? ""}>bis Bestehen <b className="mono">{p.toPass == null ? (p.phase === "Evaluation" ? "–" : "bestanden") : usd(p.toPass)}</b></div>
        </Tile>
        <Tile title="Geld (Modell)" testid="fw-t-money">
          <div>im Modell auszahlbar <b className="mono">{usd(p.payableNow)}</b></div>
          <div>modellierter Eingang <b className="mono">{usd(p.receivedTrader)}</b>{p.pendingTrader ? <span className="text-[var(--fg-dim)]"> · unterwegs {usd(p.pendingTrader)}</span> : null}</div>
          <div className="text-[11px] text-[var(--fg-dim)]">echte Bankzahlungen: keine belegt</div>
        </Tile>
      </div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-[12px]" data-testid="fw-cuts">
        <span className="text-[var(--fg-dim)]">ab Kontostart:</span>
        {p.cuts.map((c) => (
          <span key={c.h} data-testid={`fw-cut-${c.h}`} data-state={c.state}>
            <b>{c.h} Tage</b>{c.cut !== "–" ? ` (${dDE(c.cut)})` : ""}: <span className={c.state === "erreicht" ? "mono" : "text-[var(--fg-dim)]"}>{cutText(c, usd)}</span>
          </span>
        ))}
        <span className="text-[11px] text-[var(--fg-dim)]" data-testid="fw-stress">Stress 2 Ticks (nur Vergleich): Netto {s.start ? usd(s.netAfterCosts) : "–"} · Puffer {usd(s.buffer)} · {s.phase}</span>
      </div>
      <p className="text-[11px] text-[var(--fg-dim)]">Historische Prognose (darunter), dieser neue simulierte Vorwärtsverlauf und echte Zahlungen sind getrennt. {view.nextCall}</p>

      <div className="flex flex-wrap items-center gap-1.5 text-[12px]" data-testid="fw-cats">
        <button className={!cat ? on : btn} onClick={() => onState({ cat: null })}>alle Sessions</button>
        {CATS.map((c) => <button key={c} className={cat === c ? on : btn} onClick={() => onState({ cat: c })} data-testid={`fw-cat-${c.replace(/ /g, "-")}`}>{c} ({catCount(c)})</button>)}
      </div>
      <div className="max-h-[260px] overflow-auto">
        <table className="w-full text-[12px]" data-testid="fw-days">
          <thead className="sticky top-0 bg-[var(--panel)] text-[11px] text-[var(--fg-faint)]"><tr>
            <th className="text-left font-normal">Tag</th><th className="text-left font-normal">Session</th><th className="text-left font-normal">Status</th>
            <th className="text-right font-normal">Signale</th><th className="text-right font-normal">Trades</th><th className="text-right font-normal">Netto</th>
            <th className="pl-3 text-left font-normal">Bot ↔ ich</th><th /></tr></thead>
          <tbody>
            {shown.length === 0 && <tr><td colSpan={8} className="py-1 text-[var(--fg-dim)]">{cat ? `keine Session in „${cat}“` : "noch keine Session seit dem Freeze"}</td></tr>}
            {shown.map((r) => {
              const key = `${r.day}|${r.session}`, hasTicks = view.ledger.some((l) => l.session === r.session && l.day === r.day && l.status === "vollständig");
              return (
                <tr key={key} className={cn("border-t border-[var(--line)] align-top", state.sess === key && !state.probe && "bg-[var(--line)]")} data-testid="fw-day" data-kind={r.kind}>
                  <td className="mono pr-2">{dDE(r.day)}</td><td className="pr-2">{sessLabel(r.session)}</td>
                  <td className={cn("pr-2", (r.kind === K_MISSING || r.kind === K_AFTERGAP) && "text-[var(--gold)]")} title={r.reason + (r.v1Why ? ` · ${r.v1Why}` : "")}>
                    {r.kind}{r.kind === K_MISSING ? ` – ${r.reason}` : ""}</td>
                  <td className="mono text-right">{r.kind === K_PENDING ? "" : r.signals}</td><td className="mono text-right">{r.kind === K_FORWARD ? r.trades : ""}</td>
                  <td className="mono text-right">{r.kind === K_FORWARD ? usd(r.net) : ""}</td>
                  <td className="pl-3">{r.kind === K_FORWARD || r.kind === K_PRERUN ? r.compare : ""}</td>
                  <td className="text-right">{hasTicks && <button className="text-[var(--key)]" onClick={() => onState({ sess: key, probe: false })} data-testid="fw-replay-link">Replay</button>}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {view.probes.length > 0 && (
        <div className="flex flex-wrap items-center gap-1.5 text-[11px] text-[var(--fg-dim)]" data-testid="fw-probes">
          Übung (vor dem Freeze aufgenommen, zählt nicht):
          {view.probes.map((x) => <button key={x.session + x.day} className="text-[var(--key)]" onClick={() => onState({ sess: `${x.day}|${x.session}`, probe: true })} data-testid="fw-probe-link">
            {sessLabel(x.session)} {dDE(x.day)}</button>)}
        </div>
      )}
      <ForwardIngestV2Table />
      {sel && <ForwardReplay day={sel[0]} session={sel[1]} probe={state.probe} view={view} onClose={() => onState({ sess: null, probe: false })} onSaved={() => load()} />}
      <p className="text-[11px] text-[var(--fg-faint)]">{cf.match.rule} · Kategorien: {[K_FORWARD, K_PRERUN, K_MISSING].join(" / ")}.</p>
    </section>
  );
}

// ------------------------------------------------------------------ Replay mit „Meine Entscheidung“

const W = 900, H = 300, PADR = 64;

function ForwardReplay({ day, session, probe, view, onClose, onSaved }: { day: string; session: string; probe: boolean; view: FwdView; onClose: () => void; onSaved: () => void }) {
  const [rp, setRp] = useState<FwdReplay | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ac = new AbortController(); setRp(null); setErr(null);
    forwardApi.session(session, day, probe, ac.signal).then(setRp).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); });
    return () => ac.abort();
  }, [day, session, probe]);
  const ticks = rp?.ticks ?? null;
  const times = useMemo(() => (ticks ? ticks.map((t) => t.t) : null), [ticks]);
  const mi = useMemo(() => (ticks ? minuteIndex(ticks) : []), [ticks]);
  const full = useMemo(() => (ticks ? fullCandles(ticks, mi) : []), [ticks, mi]);
  const pl = useReplayPlayer(times, 0);
  const setSpeedRef = useRef(pl.setSpeed); setSpeedRef.current = pl.setSpeed;
  useEffect(() => { if (times) setSpeedRef.current(1); }, [times]);   // echtes Tick-Replay startet angehalten mit 1×
  const seen = useRef(0);
  const [botOn, setBotOn] = useState(false);
  const botEver = useRef(false);
  const [verdict, setVerdict] = useState<FwdVerdict | null>(null);
  const [trigger, setTrigger] = useState<number | null>(null);
  const [stop, setStop] = useState<number | null>(null);
  const [reason, setReason] = useState("");
  const [mark, setMark] = useState<"trigger" | "stop" | null>(null);
  const [amends, setAmends] = useState<string | null>(null);
  const [saved, setSaved] = useState<FwdDecision[]>([]);
  const [msg, setMsg] = useState<string | null>(null);
  useEffect(() => { setSaved(rp?.decisions ?? []); botEver.current = false; setBotOn(false); seen.current = 0; }, [rp]);
  if (pl.clock > seen.current) seen.current = pl.clock;
  if (botOn) botEver.current = true;

  if (err) return <p role="alert" className="text-[12px] text-[var(--red)]">{err}</p>;
  if (!rp) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Tick-Replay {sessLabel(session)} {dDE(day)} …</p>;
  if (!rp.tickData || !ticks?.length) return <p className="text-[12px] text-[var(--fg-dim)]">{rp.note ?? "Keine Tickdaten."} <button className="text-[var(--key)]" onClick={onClose}>schließen</button></p>;

  const tick = 0.25, clock = pl.clock;
  const candles = candlesAt(ticks, mi, pl.idx, full);
  const bot = visibleBot(rp.signals, clock, botOn);
  const marks = visibleMarks(saved, clock);
  // Achsen NUR aus Sichtbarem – der spätere Verlauf verrät sich nicht über die Skala.
  const lvls = [...candles.flatMap((c) => [c.h, c.l]), ...marks.flatMap((m) => [m.trigger, m.stop].filter((x): x is number => x != null)), ...(trigger != null ? [trigger] : []), ...(stop != null ? [stop] : [])];
  const lo = Math.min(...lvls) - 4 * tick, hi = Math.max(...lvls) + 4 * tick;
  const t0 = Date.parse(rp.startUtc), t1 = Date.parse(rp.endUtc);
  const X = (t: number) => ((t - t0) / (t1 - t0)) * (W - PADR);
  const Y = (p: number) => H - ((p - lo) / (hi - lo || 1)) * H;
  const cw = Math.max(1.5, ((W - PADR) / ((t1 - t0) / 60_000)) * 0.7);
  const onChart = (e: React.MouseEvent<SVGSVGElement>) => {
    if (!mark) return;
    const r = e.currentTarget.getBoundingClientRect();
    const y = ((e.clientY - r.top) / r.height) * H;
    const price = Math.round((lo + ((H - y) / H) * (hi - lo)) / tick) * tick;
    if (mark === "trigger") setTrigger(price); else setStop(price);
    setMark(null);
  };
  const save = () => {
    if (!verdict) return;
    forwardApi.decide({ session, day, marketTime: new Date(clock).toISOString(), mode: null, verdict, trigger, stop, reason: reason || null,
      amends, botVisible: botEver.current, seenUntil: new Date(seen.current).toISOString(), probe, source: `Tick-Replay ${rp.source}` })
      .then((d) => { setSaved((x) => [...x, d]); setVerdict(null); setTrigger(null); setStop(null); setReason(""); setAmends(null); setMsg(`gespeichert: ${d.verdict} um ${hms(Date.parse(d.marketTime))} UTC · ${d.mode}`); if (!probe) onSaved(); })
      .catch((e) => setMsg(String(e?.message ?? e)));
  };
  const firsts = firstMarks(saved);
  const pct = ((clock - ticks[0].t) / (ticks[ticks.length - 1].t - ticks[0].t)) * 1000;

  return (
    <div className="space-y-2 rounded-lg border border-[var(--line-2)] p-2" data-testid="fw-replay" data-probe={String(probe)} data-clock={clock} data-candles={candles.length}
      data-bot={bot.length} data-fills={bot.filter((b) => b.showEntry).length}>
      <div className="flex flex-wrap items-center gap-2 text-[12px]">
        <b className="text-[var(--fg)]">{sessLabel(session)} {dDE(day)}</b>
        {probe && <Chip tone="gold">Übung – zählt nicht</Chip>}
        <span className="text-[var(--fg-dim)]">{rp.source} · {ticks.length.toLocaleString("de-DE")} echte Trades</span>
        {rp.note && <span className="text-[11px] text-[var(--gold)]">{rp.note}</span>}
        <button className={cn(btn, "ml-auto")} onClick={onClose}>schließen</button>
      </div>
      <div className="flex flex-wrap items-center gap-1.5 text-[12px]" data-testid="fw-player">
        <button className={btn} onClick={() => pl.step(-1)} data-testid="fw-back">◀ Trade</button>
        {pl.playing ? <button className={on} onClick={pl.pause} data-testid="fw-pause">Pause</button> : <button className={btn} onClick={pl.play} data-testid="fw-play">Play</button>}
        <button className={btn} onClick={() => pl.step(1)} data-testid="fw-fwd">Trade ▶</button>
        {[1, 5, 20, 60].map((x) => <button key={x} className={pl.speed === x ? on : btn} onClick={() => pl.setSpeed(x)} data-testid={`fw-speed-${x}`}>{x}×</button>)}
        <input type="range" min={0} max={1000} value={Math.round(pct)} className="mx-2 w-48" aria-label="Zeit"
          onChange={(e) => pl.seekTime(ticks[0].t + (Number(e.target.value) / 1000) * (ticks[ticks.length - 1].t - ticks[0].t))} data-testid="fw-seek" />
        <span className="mono" data-testid="fw-clock">{hms(clock)} UTC</span>
        <span className="mono text-[var(--fg-dim)]">letzter Preis {candles.length ? candles[candles.length - 1].c.toLocaleString("de-DE") : "–"}</span>
      </div>
      <svg viewBox={`0 0 ${W} ${H}`} className={cn("w-full rounded bg-[var(--bg,transparent)]", mark && "cursor-crosshair")} onClick={onChart} data-testid="fw-chart">
        {[0, 0.25, 0.5, 0.75, 1].map((f) => { const pr = lo + f * (hi - lo); return <g key={f}><line x1={0} x2={W - PADR} y1={Y(pr)} y2={Y(pr)} stroke="var(--line)" strokeWidth={0.5} />
          <text x={W - PADR + 4} y={Y(pr) + 3} fontSize={10} fill="var(--fg-dim)">{(Math.round(pr / tick) * tick).toFixed(2)}</text></g>; })}
        {candles.map((c) => { const up = c.c >= c.o, col = up ? "var(--key)" : "var(--red)", x = X(c.t + 30_000);
          return <g key={c.t} opacity={c.partial ? 0.75 : 1}><line x1={x} x2={x} y1={Y(c.h)} y2={Y(c.l)} stroke={col} strokeWidth={1} />
            <rect x={x - cw / 2} width={cw} y={Y(Math.max(c.o, c.c))} height={Math.max(1, Math.abs(Y(c.o) - Y(c.c)))} fill={col} /></g>; })}
        {marks.map((m) => m.trigger != null && <g key={m.id}><line x1={0} x2={W - PADR} y1={Y(m.trigger)} y2={Y(m.trigger)} stroke="var(--cyan)" strokeDasharray="4 3" strokeWidth={1} />
          <text x={X(Date.parse(m.marketTime))} y={Y(m.trigger) - 3} fontSize={10} fill="var(--cyan)">ich {m.verdict}{m.amends ? " (Nachtrag)" : ""}</text></g>)}
        {trigger != null && <line x1={0} x2={W - PADR} y1={Y(trigger)} y2={Y(trigger)} stroke="var(--cyan)" strokeWidth={1.5} />}
        {stop != null && <line x1={0} x2={W - PADR} y1={Y(stop)} y2={Y(stop)} stroke="var(--gold)" strokeWidth={1.5} />}
        {bot.map((b) => { const x = X(Date.parse(b.decidedAt)); return <g key={b.id}>
          <path d={b.long ? `M${x},${Y(b.refPrice) + 4} l-5,9 h10 z` : `M${x},${Y(b.refPrice) - 4} l-5,-9 h10 z`} fill="var(--gold)" />
          <text x={x + 6} y={Y(b.refPrice) + (b.long ? 14 : -8)} fontSize={10} fill="var(--gold)">Bot {b.kind} {b.long ? "Long" : "Short"}</text>
          {b.showEntry && b.entry != null && <circle cx={X(Date.parse(b.entryUtc!))} cy={Y(b.entry)} r={3.5} fill="none" stroke="var(--gold)" strokeWidth={1.5} />}
          {b.showExit && b.exit != null && <rect x={X(Date.parse(b.exitUtc!)) - 3} y={Y(b.exit) - 3} width={6} height={6} fill="var(--gold)" />}
        </g>; })}
        <line x1={X(clock)} x2={X(clock)} y1={0} y2={H} stroke="var(--fg-faint)" strokeWidth={0.5} />
      </svg>

      <section className="space-y-1.5 rounded-lg border border-[var(--cyan)] bg-[var(--panel)] p-2 text-[12px]" data-testid="fw-decision">
        <div className="flex flex-wrap items-center gap-1.5">
          <b className="mr-1 text-[var(--cyan)]">Meine Entscheidung</b>
          <button className={!botOn ? on : btn} onClick={() => setBotOn(false)} data-testid="fw-mein-blick">Mein Blick</button>
          <button className={botOn ? on : btn} onClick={() => setBotOn(true)} data-testid="fw-bot">Bot einblenden</button>
          <span className="mx-1 h-5 w-px bg-[var(--line-2)]" />
          {VERDICTS.map((v) => <button key={v} className={verdict === v ? on : btn} onClick={() => setVerdict(v)} data-testid={`fw-v-${v}`}>{v}</button>)}
          <button className={mark === "trigger" ? on : btn} onClick={() => setMark(mark === "trigger" ? null : "trigger")} data-testid="fw-mark-trigger">Trigger{trigger != null ? `: ${trigger.toFixed(2)}` : " markieren"}</button>
          <button className={mark === "stop" ? on : btn} onClick={() => setMark(mark === "stop" ? null : "stop")} data-testid="fw-mark-stop">Stop{stop != null ? `: ${stop.toFixed(2)}` : " markieren"}</button>
          <input value={reason} onChange={(e) => setReason(e.target.value)} maxLength={200} placeholder="kurzer Grund (optional)" className="h-7 w-48 rounded border border-[var(--line-2)] bg-transparent px-2" data-testid="fw-reason" />
          <button className={btn} onClick={save} disabled={!verdict || (verdict !== "Auslassen" && trigger == null)} data-testid="fw-save"
            title={!verdict ? "erst Long, Short oder Auslassen wählen" : verdict !== "Auslassen" && trigger == null ? "Trigger im Chart markieren" : ""}>
            {amends ? "Nachtrag speichern" : `Markierung bei ${hms(clock)} UTC speichern`}</button>
        </div>
        {mark && <p className="text-[var(--gold)]">→ in den Chart klicken (Preis = Klickhöhe, auf 0,25 gerundet)</p>}
        <p className="text-[11px] text-[var(--fg-dim)]" data-testid="fw-mode-hint">
          {botEver.current || seen.current > clock + 59_000 ? "Achtung: Bot war sichtbar oder das Replay lief schon weiter – die Markierung wird als „Ausgang schon bekannt“ gespeichert."
            : "Blind: Bot ausgeblendet, nichts nach der Uhr gesehen. Die erste Markierung bleibt; Änderungen nur als Nachtrag."}
          {msg ? ` · ${msg}` : ""}
        </p>
        {firsts.length === 0 ? <p className="text-[11px] text-[var(--fg-dim)]" data-testid="fw-not-rated">nicht bewertet (keine Markierung – das heißt nicht „kein Setup“)</p> : (
          <table className="w-full text-[11px]" data-testid="fw-marks">
            <thead className="text-[var(--fg-faint)]"><tr><th className="text-left font-normal">Meine Markierung</th><th className="text-left font-normal">Art</th>
              <th className="text-left font-normal">nächstes Bot-Signal (Abstand)</th><th /></tr></thead>
            <tbody>{firsts.map((m) => {
              const visible = Date.parse(m.marketTime) <= clock;
              const near = rp.signals.filter((s) => s.session === m.session && s.day === m.day).map((s) => ({ s, g: gap(s, m, tick) })).sort((a, b) => Math.abs(a.g.minutes) - Math.abs(b.g.minutes))[0];
              const am = amendmentsOf(saved, m.id);
              return <tr key={m.id} className="align-top" data-testid="fw-mark-row">
                <td className="mono pr-2">{visible ? `${hms(Date.parse(m.marketTime))} ${m.verdict}${m.trigger != null ? ` @ ${m.trigger.toFixed(2)}` : ""}${m.stop != null ? ` / Stop ${m.stop.toFixed(2)}` : ""}` : "später in der Session (vorspulen)"}
                  {am.length > 0 && <div className="text-[var(--fg-dim)]">Nachtrag: {am.map((a) => `${a.verdict}${a.trigger != null ? ` @ ${a.trigger.toFixed(2)}` : ""} (erfasst ${a.capturedUtc.slice(0, 16).replace("T", " ")})`).join("; ")}</div>}</td>
                <td className="pr-2">{m.mode}{m.reason ? ` · ${m.reason}` : ""}</td>
                <td className="pr-2">{!botOn ? "erst mit „Bot einblenden“" : near && Date.parse(near.s.decidedAt) <= clock
                  ? `${near.s.kind} ${near.s.long ? "Long" : "Short"} @ ${near.s.refPrice.toFixed(2)} · ${near.g.minutes > 0 ? "+" : ""}${near.g.minutes} min · ${near.g.ticks == null ? "–" : `${near.g.ticks > 0 ? "+" : ""}${near.g.ticks} Ticks`} · ${sameOpportunity(near.s, m, view.config.match, tick) ? "dieselbe Gelegenheit" : near.g.sameDir ? "andere Gelegenheit" : "Gegenrichtung"}`
                  : "kein Bot-Signal bis zur Uhr"}</td>
                <td><button className="text-[var(--key)]" onClick={() => { setAmends(m.id); setVerdict(m.verdict); }} data-testid="fw-amend">Nachtrag</button></td>
              </tr>;
            })}</tbody>
          </table>
        )}
      </section>
    </div>
  );
}
