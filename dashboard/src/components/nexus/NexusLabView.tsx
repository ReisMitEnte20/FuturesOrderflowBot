// PROJECT NEXUS – LAB: eine Sitzung, MNQ + ES synchron, Abspielen 1×…1000×, streng kausale Anzeige am Cursor,
// Entscheidungs-Feed und Trades ausschließlich aus dem Entscheidungsprotokoll des Strategiekerns. Nur lesen.
import { useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router";
import { DataNotice, Panel, Pill } from "@/components/cc/ui";
import { applyWindow, prefixAt, type Session } from "@/lib/nexus/nexusData";
import { botTradesAt, feedAt, instrumentFrame, TF_SEC, type DecisionLogClient, type InstrumentFrame } from "@/lib/nexus/nexusView";
import { jumpTargets, labTick, nextBoundary, prevBoundary } from "@/lib/nexus/nexusPlay";
import { labDecisions, labSessions, labWindow, type LabSessions } from "@/lib/nexus/nexusApi";
import { ChartControls, DEFAULT_SETTINGS, NexusChartGrid, type ChartSettings } from "./NexusChartGrid";
import { BotTradesTable, clockText, DecisionFeed, NexusPlayBar } from "./NexusParts";
import type { TradeMark } from "./nexusDraw";

const errText = (e: unknown) => (e instanceof Error ? e.message : String(e));

export function NexusLabView() {
  const [params, setParams] = useSearchParams();
  const [list, setList] = useState<LabSessions | null>(null);
  const [listErr, setListErr] = useState<string | null>(null);
  const [session, setSession] = useState<Session | null>(null);
  const [log, setLog] = useState<DecisionLogClient | null>(null);
  const [loadErr, setLoadErr] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [cursor, setCursor] = useState(0);
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState(10);
  const [s, setS] = useState<ChartSettings>(DEFAULT_SETTINGS);
  const id = params.get("id") ?? list?.items.find((i) => i.source === "lab")?.id ?? list?.items[0]?.id ?? null;

  useEffect(() => { labSessions().then(setList, (e) => setListErr(errText(e))); }, []);

  useEffect(() => {
    if (!id) return;
    let dead = false;
    setLoading(true); setLoadErr(null); setPlaying(false); setLog(null);
    Promise.all([
      labWindow(id),
      labDecisions(id).catch((e): DecisionLogClient => ({ available: false, invalid: true, reason: `Entscheidungsprotokoll nicht lesbar: ${errText(e)}`, errors: [] })),
    ])
      .then(([w, d]) => {
        if (dead) return;
        const ss = applyWindow(null, w);
        setSession(ss); setLog(d); setCursor(Math.max(0, ss.rthOpenMs - 30 * 60_000));
      })
      .catch((e) => { if (!dead) { setSession(null); setLoadErr(errText(e)); } })
      .finally(() => { if (!dead) setLoading(false); });
    return () => { dead = true; };
  }, [id]);

  // Abspielen: der Browser bewegt den Cursor (volle Sekunden), höchstens ~30 Bilder je Sekunde
  const cur = useRef(cursor);
  cur.current = cursor;
  const jump = useRef<number | null>(null);          // Sprung/Schritt während des Abspielens
  useEffect(() => {
    if (!playing || !session) return;
    let raf = 0, acc = 0, last = performance.now(), painted = 0;
    const end = session.sessionLenMs;
    let pos = cur.current;
    jump.current = null;
    const frame = (now: number) => {
      if (jump.current != null) { pos = jump.current; jump.current = null; acc = 0; }
      const r = labTick(pos, acc, now - last, speed, end);
      last = now; acc = r.acc; pos = r.cursorMs;
      if (r.ended || now - painted >= 33) { painted = now; if (pos !== cur.current) setCursor(pos); }
      if (r.ended) { setPlaying(false); return; }
      raf = requestAnimationFrame(frame);
    };
    raf = requestAnimationFrame(frame);
    const onVis = () => { last = performance.now(); };
    document.addEventListener("visibilitychange", onVis);
    return () => { cancelAnimationFrame(raf); document.removeEventListener("visibilitychange", onVis); };
  }, [playing, speed, session]);

  const sv = useMemo(() => (session ? prefixAt(session, cursor) : null), [session, cursor]);
  const frames = useMemo(() => {
    const out: Record<string, InstrumentFrame> = {};
    if (sv) for (const n of sv.names) out[n] = instrumentFrame(sv, n);
    return out;
  }, [sv]);
  const T = sv?.cursorMs ?? 0;
  const feed = useMemo(() => (log?.available && log.events ? feedAt(log.events, T) : null), [log, T]);
  const bot = useMemo(() => (log?.available && log.trades ? botTradesAt(log.trades, T) : []), [log, T]);
  const marks = useMemo(() => {
    const tick = session?.instruments.MNQ?.tickSize ?? 0.25;
    const tk = (px: number | null) => (px == null ? null : Math.round(px / tick));
    const m: TradeMark[] = bot.map((t) => ({
      who: "bot", side: t.side, decisionMs: t.tDec, entryMs: t.entryT, entryTicks: tk(t.entryPx), stopTicks: tk(t.stopPx),
      targetTicks: tk(t.targetPx), exitMs: t.exitT, exitTicks: tk(t.exitPx),
    }));
    return { MNQ: m } as Record<string, TradeMark[]>;
  }, [bot, session]);

  const L = session?.sessionLenMs ?? 0;
  const clamp = (ms: number) => Math.max(0, Math.min(L, Math.floor(ms / 1000) * 1000));
  const moveTo = (ms: number) => { const t = clamp(ms); jump.current = t; setCursor(t); };
  const tfSec = s.tf === "D" ? 3600 : TF_SEC[s.tf];
  const item = list?.items.find((i) => i.id === id) ?? null;
  const ct = session ? clockText(T, session.anchorUtcMs, session.rthOpenMs) : { clock: "–", sub: "" };

  if (listErr) return <DataNotice kind="error">{listErr}</DataNotice>;
  if (list && !list.configured) return <DataNotice kind="error">NEXUS-Datenordner nicht gefunden (Quelle: {list.rootSource ?? "keine"}). Sitzungen mit research/nexus/session_export.py exportieren.</DataNotice>;
  if (list && list.items.length === 0)
    return <DataNotice kind="empty">Noch keine Lab-Sitzung exportiert: research/nexus/session_export.py pick --pool lab --n 1 --seed &lt;Zahl&gt; (Python aus A:/FOB-Data/venv, mit -I).</DataNotice>;

  return (
    <div className="flex min-w-0 flex-col gap-3">
      <div className="cc-panel flex flex-wrap items-center gap-x-4 gap-y-2 px-3 py-2">
        <label className="flex items-center gap-2 text-[11px] text-[var(--fg-faint)]">
          Sitzung
          <select
            className="h-8 max-w-[340px] rounded-[5px] border border-[var(--cc-line-2)] bg-[var(--cc-surface-2)] px-1.5 text-[12px] text-[var(--fg)]"
            value={id ?? ""}
            onChange={(e) => { const p = new URLSearchParams(params); p.set("id", e.target.value); setParams(p, { replace: true }); }}
            aria-label="Sitzung wählen"
          >
            {list?.items.map((i) => (
              <option key={i.id} value={i.id}>
                {i.day} · {i.weekday} · {i.source === "lab" ? "Lab" : "Blind, aufgedeckt"}{i.hasDecisions ? " · Protokoll" : ""}
              </option>
            ))}
          </select>
        </label>
        {item && <Pill tone={item.dev ? "info" : "warn"}>{item.dev ? "DEV" : "nicht DEV"}</Pill>}
        {item && <Pill tone={item.hasDecisions ? "ok" : "muted"}>{item.hasDecisions ? "Entscheidungsprotokoll" : "ohne Protokoll"}</Pill>}
        <span className="text-[11px] text-[var(--fg-faint)]">Anzeige streng kausal: nur Trades vor dem Cursor, laufende Kerzen nur aus Trades vor dem Cursor.</span>
      </div>
      {session && <div className="cc-panel px-3 py-2"><ChartControls s={s} set={setS} scales={session.scales} /></div>}
      <NexusPlayBar
        mode="lab" cursorMs={T} sessionLenMs={L} playing={playing} speed={speed}
        onPlay={() => { if (T >= L) moveTo(0); setPlaying(true); }} onPause={() => setPlaying(false)} onSpeed={setSpeed}
        onStep={(ms) => moveTo(T + ms)}
        onCandle={(d) => moveTo(d > 0 ? nextBoundary(T, tfSec) : prevBoundary(T, tfSec))}
        onJump={moveTo} onStart={() => moveTo(0)}
        jumps={session ? jumpTargets(session) : []} clock={ct.clock} sub={ct.sub}
        busy={loading ? "Sitzung wird geladen …" : null} disabled={!session ? (loadErr ? "Sitzung nicht geladen" : "Keine Sitzung") : null}
      />
      {loadErr && <DataNotice kind="error">{loadErr}</DataNotice>}
      {session && sv && (
        <NexusChartGrid frames={frames} names={sv.names} s={s} anchor={session.anchorUtcMs} marks={marks} />
      )}
      {session && (
        <div className="grid min-w-0 grid-cols-1 gap-3 min-[1400px]:grid-cols-2">
          <Panel title="Entscheidungs-Feed · Strategiekern" actions={<span className="text-[10.5px] text-[var(--fg-faint)]">nur Einträge vor dem Cursor</span>}>
            <DecisionFeed log={log} feed={feed} anchor={session.anchorUtcMs} cursorMs={T} sessionLenMs={L} />
          </Panel>
          <Panel title="Bot-Trades · virtuell" actions={<span className="text-[10.5px] text-[var(--fg-faint)]">Kosten laut Protokoll</span>}>
            {log?.available ? <BotTradesTable trades={bot} anchor={session.anchorUtcMs} /> : <DecisionFeed log={log} feed={null} anchor={null} cursorMs={T} sessionLenMs={L} />}
          </Panel>
        </div>
      )}
    </div>
  );
}
