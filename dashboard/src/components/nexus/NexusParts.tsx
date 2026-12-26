// PROJECT NEXUS – Bausteine: Abspielleiste, Entscheidungs-Feed (nur aus dem Protokoll des Strategiekerns), Bot-Trades,
// Tabellenansicht der Kerzen, Legende. Keine Order-Knöpfe, keine Live-Steuerung.
import { useEffect, useRef, type ReactNode } from "react";
import { FastForward, Pause, Play, SkipBack, StepBack, StepForward } from "lucide-react";
import { cn } from "@/lib/utils";
import { DataNotice, Pill, PnlText } from "@/components/cc/ui";
import { SPEEDS, speedText } from "@/lib/nexus/nexusPlay";
import {
  LEVEL_LABEL, compact, hms, pxText, timeLabel, type BotTradeView, type Candle, type DecisionLogClient, type FeedState, type Level,
} from "@/lib/nexus/nexusView";
import { NX } from "./nexusDraw";

export const NO_DECISIONS = "Keine Entscheidungsdaten des Strategiekerns für diese Sitzung";

const typing = (t: EventTarget | null) => {
  const el = t as HTMLElement | null;
  return !!el && (el.tagName === "INPUT" || el.tagName === "TEXTAREA" || el.tagName === "SELECT" || el.tagName === "BUTTON" || el.isContentEditable);
};

const selCls = "h-8 rounded-[5px] border border-[var(--cc-line-2)] bg-[var(--cc-surface-2)] px-1.5 text-[12px] text-[var(--fg)]";

export function NexusPlayBar(p: {
  mode: "lab" | "blind"; cursorMs: number; sessionLenMs: number; playing: boolean; speed: number;
  onPlay: () => void; onPause: () => void; onSpeed: (s: number) => void;
  onStep: (ms: number) => void; onCandle: (dir: 1 | -1) => void; onJump: (ms: number) => void; onStart?: () => void;
  jumps: { key: string; label: string; ms: number }[]; clock: string; sub?: string; busy?: string | null; disabled?: string | null;
}) {
  const ref = useRef(p);
  ref.current = p;
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const q = ref.current;
      if (typing(e.target) || e.ctrlKey || e.metaKey || e.altKey || q.disabled) return;
      if (e.code === "Space") { e.preventDefault(); if (q.playing) q.onPause(); else q.onPlay(); }
      else if (e.key === "ArrowRight") { e.preventDefault(); if (e.shiftKey) q.onCandle(1); else q.onStep(1000); }
      else if (e.key === "ArrowLeft" && q.mode === "lab") { e.preventDefault(); if (e.shiftKey) q.onCandle(-1); else q.onStep(-1000); }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);
  const off = !!p.disabled;
  const atEnd = p.cursorMs >= p.sessionLenMs;
  const btn = "cc-btn !h-8 disabled:cursor-not-allowed disabled:opacity-40";
  return (
    <div className="cc-panel flex flex-wrap items-center gap-2 px-3 py-2" aria-label="Abspielsteuerung">
      {p.mode === "lab" && (
        <button type="button" className={btn} onClick={p.onStart} disabled={off} title="An den Sitzungsbeginn" aria-label="An den Sitzungsbeginn"><SkipBack className="h-3.5 w-3.5" /></button>
      )}
      {p.mode === "lab" && (
        <button type="button" className={btn} onClick={() => p.onCandle(-1)} disabled={off} title="Eine Kerze zurück (Umschalt + ←)" aria-label="Eine Kerze zurück"><StepBack className="h-3.5 w-3.5" /></button>
      )}
      {p.playing ? (
        <button type="button" className={cn(btn, "!text-[var(--fg)]")} onClick={p.onPause} disabled={off} title="Pause (Leertaste)"><Pause className="h-3.5 w-3.5" /> Pause</button>
      ) : (
        <button type="button" className={cn(btn, "!text-[var(--fg)]")} onClick={p.onPlay} disabled={off || atEnd} title="Abspielen (Leertaste)"><Play className="h-3.5 w-3.5" /> Abspielen</button>
      )}
      <button type="button" className={btn} onClick={() => p.onStep(1000)} disabled={off || atEnd} title="Eine Sekunde vor (→)">+1 s</button>
      <button type="button" className={btn} onClick={() => p.onStep(60_000)} disabled={off || atEnd}>+1 min</button>
      <button type="button" className={btn} onClick={() => p.onCandle(1)} disabled={off || atEnd} title="Bis zur nächsten Kerzengrenze (Umschalt + →)"><StepForward className="h-3.5 w-3.5" /> Kerze</button>
      <label className="flex items-center gap-1.5 text-[11px] text-[var(--fg-faint)]">
        <FastForward className="h-3.5 w-3.5" aria-hidden />
        <select className={selCls} value={p.speed} onChange={(e) => p.onSpeed(Number(e.target.value))} aria-label="Tempo">
          {SPEEDS.map((s) => <option key={s} value={s}>{speedText(s)}</option>)}
        </select>
      </label>
      <select
        className={selCls}
        value=""
        onChange={(e) => { if (e.target.value !== "") p.onJump(Number(e.target.value)); }}
        aria-label="Springen"
        disabled={off}
      >
        <option value="">{p.mode === "blind" ? "Vorspringen zu …" : "Springen zu …"}</option>
        {p.jumps.map((j) => (
          <option key={j.key} value={j.ms} disabled={p.mode === "blind" && j.ms <= p.cursorMs}>{j.label}</option>
        ))}
      </select>
      <div className="ml-auto flex min-w-0 items-center gap-3">
        {p.busy && <span className="text-[11px] text-[var(--cc-warn)]">{p.busy}</span>}
        {p.disabled && <span className="text-[11px] text-[var(--fg-faint)]">{p.disabled}</span>}
        <div className="text-right">
          <div className="cc-num text-[15px] font-semibold text-[var(--fg)]">{p.clock}</div>
          {p.sub && <div className="cc-num text-[10.5px] text-[var(--fg-faint)]">{p.sub}</div>}
        </div>
      </div>
      {p.mode === "lab" ? (
        <input
          type="range" className="w-full accent-[var(--cc-accent)]" min={0} max={p.sessionLenMs / 1000} step={1} value={Math.floor(p.cursorMs / 1000)}
          onChange={(e) => p.onJump(Number(e.target.value) * 1000)} aria-label="Cursor in der Sitzung" disabled={off}
        />
      ) : (
        <div className="h-1.5 w-full overflow-hidden rounded bg-[var(--cc-surface-3)]" role="progressbar" aria-label="Fortschritt der Sitzung"
          aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round((100 * p.cursorMs) / Math.max(1, p.sessionLenMs))}>
          <div className="h-full bg-[var(--cc-accent)]" style={{ width: `${Math.min(100, (100 * p.cursorMs) / Math.max(1, p.sessionLenMs))}%` }} />
        </div>
      )}
    </div>
  );
}

/** Legende der Linien und Marker (Identität nie nur über Farbe: Linienschlüssel + Text). */
export function NexusLegend({ vwap, marks }: { vwap: boolean; marks: ("bot" | "user")[] }) {
  const Key = ({ col, dash, label }: { col: string; dash?: boolean; label: string }) => (
    <span className="inline-flex items-center gap-1.5">
      <svg width="16" height="6" aria-hidden><line x1="0" y1="3" x2="16" y2="3" stroke={col} strokeWidth="2" strokeDasharray={dash ? "4 3" : undefined} /></svg>
      {label}
    </span>
  );
  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-[11px] text-[var(--fg-dim)]">
      {vwap && <Key col={NX.vwap} label="VWAP Sitzung" />}
      {vwap && <Key col={NX.vwapRth} label="VWAP RTH" />}
      <Key col={NX.cvd} label="CVD" />
      <Key col="rgba(169,195,207,0.7)" dash label="POI (Name + Preis am Linienende)" />
      {marks.includes("bot") && <Key col={NX.bot} label="Bot (B = Entscheidung, ▲▼ Einstieg, ✕ Ausstieg)" />}
      {marks.includes("user") && <Key col={NX.user} label="Mensch (M = Entscheidung)" />}
      {marks.length > 0 && <Key col={NX.down} dash label="Stopp" />}
      {marks.length > 0 && <Key col={NX.up} dash label="Ziel" />}
    </div>
  );
}

const fmtVal = (v: unknown, unit: string | null) => {
  if (v == null) return "–";
  if (typeof v === "boolean") return v ? "ja" : "nein";
  if (typeof v === "number") return `${v.toLocaleString("de-DE", { maximumFractionDigits: 4 })}${unit ? ` ${unit}` : ""}`;
  return `${String(v)}${unit ? ` ${unit}` : ""}`;
};

/** Entscheidungs-Feed: ausschließlich Einträge aus dem Entscheidungsprotokoll, nur bis zum Cursor. */
export function DecisionFeed({ log, feed, anchor, cursorMs, sessionLenMs }: { log: DecisionLogClient | null; feed: FeedState | null; anchor: number | null; cursorMs: number; sessionLenMs: number }) {
  if (!log) return <DataNotice kind="info">Entscheidungsprotokoll wird geladen …</DataNotice>;
  if (!log.available) {
    if (log.invalid)
      return (
        <DataNotice kind="error">
          {log.reason ?? "Entscheidungsprotokoll abgelehnt"}
          {log.errors?.length ? <ul className="mt-1 list-disc pl-4">{log.errors.slice(0, 6).map((e) => <li key={e}>{e}</li>)}</ul> : null}
        </DataNotice>
      );
    return <DataNotice kind="empty">{NO_DECISIONS}</DataNotice>;
  }
  const sk = log.skipped;
  return (
    <div className="min-w-0">
      <div className="flex flex-wrap items-center gap-2 px-3 py-2 text-[11px] text-[var(--fg-dim)]">
        <Pill tone="info">{log.strategy ?? "Strategiekern"}</Pill>
        {log.version && <span className="cc-num">v{log.version}</span>}
        <span className="cc-num text-[var(--fg-faint)]">{feed?.known ?? 0}/{feed?.total ?? 0} Ereignisse bis zum Cursor</span>
      </div>
      {cursorMs >= sessionLenMs && sk && (
        <div className="px-3 pb-2 text-[11px] text-[var(--fg-dim)]">
          Tagesfilter: {sk.dayFilter ? `ja – ${sk.reason ?? "ohne Grund"}` : "nein"} <span className="text-[var(--fg-faint)]">(ohne Zeitstempel, daher erst am Sitzungsende gezeigt)</span>
        </div>
      )}
      {!feed || feed.rows.length === 0 ? (
        <DataNotice kind="empty">Bis zum Cursor noch kein Eintrag des Strategiekerns.</DataNotice>
      ) : (
        <div className="max-h-[420px] overflow-auto">
          <table className="cc-table">
            <thead>
              <tr><th>Ebene</th><th>Merkmal</th><th className="num">Wert</th><th>Schwelle</th><th>Erfüllt</th><th>Aktualisiert</th><th>Quelle</th></tr>
            </thead>
            <tbody>
              {feed.rows.map((e) => (
                <tr key={`${e.level}|${e.key}`} className="cc-row">
                  <td className="text-[11px] text-[var(--fg-faint)]">{LEVEL_LABEL[e.level as Level] ?? e.level}</td>
                  <td className="text-[12px] text-[var(--fg)]">{e.label}</td>
                  <td className="num cc-num text-[12px] text-[var(--fg)]">{fmtVal(e.value, e.unit)}</td>
                  <td className="cc-num text-[11px] text-[var(--fg-dim)]">{e.threshold ?? "–"}</td>
                  <td className="text-[11px]">{e.met == null ? <span className="text-[var(--fg-faint)]">–</span> : e.met ? <span className="cc-up">✓ ja</span> : <span className="cc-down">✕ nein</span>}</td>
                  <td className="cc-num text-[11px] text-[var(--fg-dim)]" title={`Ereigniszeit ${timeLabel(e.t, anchor, true)}`}>{timeLabel(e.updated, anchor, true)}</td>
                  <td className="text-[11px] text-[var(--fg-faint)]">{e.source}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

const REASON: Record<string, string> = { stop: "Stopp", target: "Ziel", time: "Zeit", flat: "Glattstellung", session_end: "Sitzungsende", exit: "Ausstieg (markiert)", manuell: "Ausstieg (markiert)" };
export const reasonText = (r: string | null | undefined) => (r ? REASON[r] ?? r : "–");
const fmt2 = (x: number | null | undefined) => (x == null ? "–" : x.toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 }));

export function BotTradesTable({ trades, anchor }: { trades: BotTradeView[]; anchor: number | null }) {
  if (!trades.length) return <DataNotice kind="empty">Bis zum Cursor kein Trade des Strategiekerns.</DataNotice>;
  const net = trades.reduce((a, t) => a + (t.netUsd ?? 0), 0);
  return (
    <div className="max-h-[300px] overflow-auto">
      <table className="cc-table">
        <thead>
          <tr><th>Entscheidung</th><th>Seite</th><th className="num">Einstieg</th><th className="num">Stopp</th><th className="num">Ziel</th><th className="num">Ausstieg</th><th>Grund</th><th className="num">Gebühren</th><th className="num">Slippage</th><th className="num">Netto</th></tr>
        </thead>
        <tbody>
          {trades.map((t) => (
            <tr key={t.i} className="cc-row">
              <td className="cc-num text-[11px]">{timeLabel(t.tDec, anchor, true)}</td>
              <td className={cn("text-[11px] font-medium", t.side > 0 ? "cc-up" : "cc-down")}>{t.side > 0 ? "▲ Long" : "▼ Short"}</td>
              <td className="num cc-num text-[11px]">{t.entryT != null ? <span title={timeLabel(t.entryT, anchor, true)}>{fmt2(t.entryPx)}</span> : <span className="text-[var(--fg-faint)]">wartet</span>}</td>
              <td className="num cc-num text-[11px]">{fmt2(t.stopPx)}</td>
              <td className="num cc-num text-[11px]">{fmt2(t.targetPx)}</td>
              <td className="num cc-num text-[11px]">{t.exitT != null ? <span title={timeLabel(t.exitT, anchor, true)}>{fmt2(t.exitPx)}</span> : <span className="text-[var(--fg-faint)]">{t.state === "offen" ? "offen" : "–"}</span>}</td>
              <td className="text-[11px]">{reasonText(t.reason)}</td>
              <td className="num cc-num text-[11px]">{t.feesUsd == null ? "–" : `${fmt2(t.feesUsd)} $`}</td>
              <td className="num cc-num text-[11px]">{t.slippageTicks == null ? "–" : `${t.slippageTicks} T`}</td>
              <td className="num"><PnlText value={t.netUsd} /></td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr><td colSpan={9} className="text-right text-[11px] text-[var(--fg-faint)]">Netto abgeschlossener Trades bis zum Cursor (laut Protokoll)</td><td className="num"><PnlText value={net} /></td></tr>
        </tfoot>
      </table>
    </div>
  );
}

/** Tabellenansicht (Zugänglichkeit): die letzten bekannten Kerzen der Zeitebene. */
export function CandleTable({ candles, tick, anchor, title }: { candles: Candle[]; tick: number; anchor: number | null; title: string }) {
  const rows = candles.slice(-30).reverse();
  return (
    <div className="max-h-[320px] overflow-auto">
      <table className="cc-table" aria-label={title}>
        <thead><tr><th>Zeit</th><th className="num">Eröffnung</th><th className="num">Hoch</th><th className="num">Tief</th><th className="num">Schluss</th><th className="num">Volumen</th><th className="num">Delta</th><th className="num">CVD</th><th className="num">VWAP</th></tr></thead>
        <tbody>
          {rows.map((k) => (
            <tr key={k.b} className="cc-row">
              <td className="cc-num text-[11px]">{k.label ?? timeLabel(k.t0 * 1000, anchor)}{k.forming ? " · läuft" : ""}</td>
              <td className="num cc-num text-[11px]">{pxText(k.o, tick)}</td>
              <td className="num cc-num text-[11px]">{pxText(k.h, tick)}</td>
              <td className="num cc-num text-[11px]">{pxText(k.l, tick)}</td>
              <td className="num cc-num text-[11px]">{pxText(k.c, tick)}</td>
              <td className="num cc-num text-[11px]">{compact(k.v)}</td>
              <td className="num cc-num text-[11px]">{compact(k.d)}</td>
              <td className="num cc-num text-[11px]">{k.cvd == null ? "–" : compact(k.cvd)}</td>
              <td className="num cc-num text-[11px]">{k.vwap == null ? "–" : pxText(Math.round(k.vwap), tick)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function Seg<T extends string>({ value, options, onChange, label }: { value: T; options: { v: T; label: string }[]; onChange: (v: T) => void; label: string }) {
  return (
    <div className="cc-seg" role="group" aria-label={label}>
      {options.map((o) => <button key={o.v} type="button" aria-pressed={value === o.v} onClick={() => onChange(o.v)}>{o.label}</button>)}
    </div>
  );
}

export function Toggle({ on, onChange, children }: { on: boolean; onChange: (v: boolean) => void; children: ReactNode }) {
  return (
    <label className="inline-flex cursor-pointer items-center gap-1.5 text-[11.5px] text-[var(--fg-dim)]">
      <input type="checkbox" className="accent-[var(--cc-accent)]" checked={on} onChange={(e) => onChange(e.target.checked)} />
      {children}
    </label>
  );
}

/** Uhrzeile: Lab mit New-York-Zeit, Blind nur Sitzungsuhr (kein Datum, keine Uhrzeit). */
export function clockText(cursorMs: number, anchor: number | null, rthOpenMs: number): { clock: string; sub: string } {
  const rel = cursorMs - rthOpenMs;
  return {
    clock: anchor != null ? `${timeLabel(cursorMs, anchor, true)} ET` : `Sitzungsuhr ${hms(cursorMs)}`,
    sub: `RTH ${rel >= 0 ? "+" : ""}${hms(rel)}${anchor != null ? ` · Sitzung ${hms(cursorMs)}` : ""}`,
  };
}
