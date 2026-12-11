// Feste Steuerleiste direkt unter dem Replay-Chart – EINE Leiste für alle Einzeltrade-Player:
// Anfang · zurück · Play/Pause · vor · 1× · Tempo · Marktzeit (ms) · Fortschritt, dazu Spur-/Anzeige-Badge.
// Eine Einheit ist beim Tick-Lauf ein Trade, beim OHLC-Lauf eine Kerze. Leertaste = Play/Pause, ←/→ = Schritt (nicht in Eingabefeldern).
// Kein stummer Button: Ladezustand und Sperrgrund stehen in der Leiste.
import { useEffect, useRef, type ReactNode } from "react";
import { cn } from "@/lib/utils";
import { REPLAY_SPEEDS, speedLabel, useReplayPrefs } from "@/lib/replayPrefs";
import { ANIM_BADGE, CONFIRMED_BADGE } from "@/lib/candleAnim";

export interface ReplayBarProps {
  unit: "Trade" | "Kerze";
  playing: boolean; atEnd: boolean;
  onPlay: () => void; onPause: () => void; onStep: (d: number) => void;
  /** Veraltet – Tempo kommt aus der gemeinsamen Liste (0,25× … 300×); wird nur noch zur Abwärtskompatibilität angenommen. */
  speeds?: { value: number; label: string }[];
  speed: number; onSpeed: (s: number) => void;
  pos: number; max: number; onSeek: (pos: number) => void;
  time: string; posLabel?: string;
  /** Daten werden noch geladen – Steuerung gesperrt, mit sichtbarem Grund. */
  loading?: string | null;
  /** Steuerung nicht möglich (z. B. Datenquelle fehlt) – kurzer Grund. */
  blocked?: string | null;
  /** Sprung an den Anfang des geladenen Fensters (Standard: Position 0). */
  onStart?: () => void;
  /** Gespielte Spur (z. B. „Echte Ticks · Rithmic-Mitschnitt“ oder „Nur OHLC · 1m“) – immer sichtbar. */
  track?: string;
  /** Nur OHLC: Umschalter „Kerze animieren · simuliert“ / „Nur bestätigte Kerzen“ anzeigen. */
  candleToggle?: boolean;
  /** Optional: Kerzenanzeige nur für diesen Player (z. B. Prüfmodus startet mit „Nur bestätigte Kerzen“), ohne die gemeinsame Einstellung zu ändern. */
  anim?: { mode: "animiert" | "bestaetigt"; set: (m: "animiert" | "bestaetigt") => void } | null;
  /** Lange Lücke bis zum nächsten Eintrag: ausdrücklicher Sprung (z. B. „Zum nächsten Trade · Lücke 42 s“). */
  gap?: { label: string; onJump: () => void } | null;
  /** Optionaler langsamer Ereignismodus (Tick-Läufe). */
  eventMode?: { on: boolean; set: (on: boolean) => void } | null;
  /** Zusätzliche Schritte (z. B. Kerzenschritt im Tick-Lauf). */
  extra?: ReactNode;
  /** Prüfwert für Browser-Abnahme (data-probe): z. B. Uhr, geschlossene Kerze, offene Kerze. Keine Anzeige. */
  probe?: unknown;
}

const btn = "h-9 min-w-9 rounded-md border border-[var(--line-2)] px-3 text-[13px] text-[var(--fg)] transition-colors duration-100 hover:bg-[var(--panel-3)] disabled:cursor-not-allowed disabled:opacity-40 motion-reduce:transition-none";

const typing = (t: EventTarget | null) => {
  const el = t as HTMLElement | null;
  if (!el) return false;
  const tag = el.tagName;
  return tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || el.isContentEditable;
};

export function ReplayBar(p: ReplayBarProps) {
  const off = !!p.loading || !!p.blocked || p.max <= 0;
  const prefs = useReplayPrefs();
  const ref = useRef(p);
  ref.current = p;
  // Tastatur: nur die zuletzt eingehängte Leiste reagiert (eine Leiste je Ansicht).
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const q = ref.current;
      if (typing(e.target) || e.ctrlKey || e.metaKey || e.altKey || q.loading || q.blocked || q.max <= 0) return;
      if (e.key === " " || e.code === "Space") { e.preventDefault(); if (q.playing) q.onPause(); else if (!q.atEnd) q.onPlay(); }
      else if (e.key === "ArrowRight") { e.preventDefault(); q.onStep(1); }
      else if (e.key === "ArrowLeft") { e.preventDefault(); q.onStep(-1); }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);
  const pct = p.max > 0 ? Math.round((Math.min(p.pos, p.max) / p.max) * 1000) / 10 : 0;
  return (
    <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--line-2)] bg-[var(--bg-2)] px-2 py-1.5" data-testid="replay-bar"
      data-playing={p.playing} data-pos={p.pos} data-at-end={p.atEnd} data-speed={p.speed} data-probe={p.probe === undefined ? undefined : JSON.stringify(p.probe)}>
      <button className={btn} disabled={off || p.pos <= 0} onClick={() => (p.onStart ? p.onStart() : p.onSeek(0))} data-testid="replay-start" title="Anfang" aria-label="Anfang">⏮</button>
      <button className={btn} disabled={off} onClick={() => p.onStep(-1)} data-testid="replay-back" title={`1 ${p.unit} zurück (←)`} aria-label={`1 ${p.unit} zurück`}>◀</button>
      {p.playing
        ? <button className={cn(btn, "w-24 border-[var(--key)] bg-[var(--key)] font-semibold text-black hover:bg-[var(--key)]")} onClick={p.onPause} data-testid="replay-pause" title="Pause (Leertaste)">❚❚ Pause</button>
        : <button className={cn(btn, "w-24 border-[var(--key)] bg-[var(--key)] font-semibold text-black hover:bg-[var(--key)]")} disabled={off || p.atEnd} onClick={p.onPlay} data-testid="replay-play"
            title={p.atEnd ? "Ende erreicht" : "Play (Leertaste)"}>▶ Play</button>}
      <button className={btn} disabled={off || p.atEnd} onClick={() => p.onStep(1)} data-testid="replay-step" title={`1 ${p.unit} weiter (→)`} aria-label={`1 ${p.unit} weiter`}>▶|</button>
      <button onClick={() => p.onSpeed(1)} aria-pressed={p.speed === 1} data-testid="replay-speed-1" title="Echtzeit: 1 Marktsekunde je Sekunde"
        className={cn(btn, "px-2 font-semibold", p.speed === 1 ? "border-[var(--cyan)] text-[var(--cyan)]" : "")}>1×</button>
      <label className="flex items-center gap-1 text-[12px] text-[var(--fg-dim)]">Tempo
        <select value={p.speed} onChange={(e) => p.onSpeed(Number(e.target.value))} data-testid="replay-speed" aria-label="Tempo"
          className="h-9 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-1 text-[13px] text-[var(--fg)]">
          {REPLAY_SPEEDS.map((s) => <option key={s} value={s}>{speedLabel(s)}</option>)}
        </select>
      </label>
      {p.eventMode && <button onClick={() => p.eventMode!.set(!p.eventMode!.on)} aria-pressed={p.eventMode.on} data-testid="replay-event-mode"
        title="Langsamer Ereignismodus: jeder Trade einzeln, unabhängig von der Marktzeit" className={cn(btn, "px-2 text-[12px]", p.eventMode.on ? "border-[var(--gold)] text-[var(--gold)]" : "")}>Ereignis-Takt</button>}
      {p.extra}
      <input type="range" min={0} max={Math.max(0, p.max)} value={Math.min(p.pos, Math.max(0, p.max))} disabled={off}
        onChange={(e) => p.onSeek(Number(e.target.value))} className="min-w-[160px] flex-1 accent-[var(--key)]" aria-label="Zeitleiste" data-testid="replay-slider" />
      <span className="mono whitespace-nowrap text-[13px] tabular-nums text-[var(--fg)]" data-testid="replay-time">{p.time}</span>
      <span className="mono whitespace-nowrap text-[11px] tabular-nums text-[var(--fg-dim)]" data-testid="replay-progress">{pct.toLocaleString("de-DE")} %</span>
      {p.posLabel && <span className="mono whitespace-nowrap text-[11px] tabular-nums text-[var(--fg-dim)]" data-testid="replay-pos">{p.posLabel}</span>}
      <div className="flex w-full flex-wrap items-center gap-2 text-[11px]">
        {p.track && <span className="rounded border border-[var(--line-2)] px-1.5 py-0.5 text-[var(--fg)]" data-testid="replay-track">Spur: {p.track}</span>}
        {p.candleToggle && (() => { const am = p.anim?.mode ?? prefs.anim; const setAm = p.anim?.set ?? prefs.setAnim; return <>
          <span className="rounded px-1.5 py-0.5 font-semibold" data-testid="replay-anim-badge"
            style={{ border: `1px solid ${am === "animiert" ? "var(--gold)" : "var(--line-2)"}`, color: am === "animiert" ? "var(--gold)" : "var(--fg-dim)" }}
            title={am === "animiert" ? "Offene Minute: schematischer Pfad Open → Extrem → Extrem → Close (Reihenfolge aus der Bar-ID). Kein echter Kursverlauf; Volumen/Delta erst bei Schluss. Strategie, Fills und Kennzahlen nutzen das nie." : "Kerzen erscheinen erst bei ihrem Schluss."}>
            {am === "animiert" ? ANIM_BADGE : CONFIRMED_BADGE}</span>
          <div className="flex rounded-md border border-[var(--line-2)] p-0.5" role="group" aria-label="Kerzenanzeige">
            {([["animiert", "Kerze animieren · simuliert"], ["bestaetigt", "Nur bestätigte Kerzen"]] as const).map(([k, l]) => (
              <button key={k} onClick={() => setAm(k)} aria-pressed={am === k} data-testid={`replay-anim-${k}`}
                className={cn("h-6 rounded px-2", am === k ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{l}</button>))}
          </div>
        </>; })()}
        {p.gap && <button onClick={p.gap.onJump} className="h-6 rounded border border-[var(--cyan)] px-2 text-[var(--cyan)]" data-testid="replay-gap-jump">{p.gap.label}</button>}
      </div>
      {p.loading && <span className="w-full text-[12px] text-[var(--cyan)]" role="status" data-testid="replay-loading">{p.loading}</span>}
      {p.blocked && <span className="w-full text-[12px] text-[var(--gold)]" role="alert" data-testid="replay-blocked">{p.blocked}</span>}
      {p.atEnd && !p.loading && !p.blocked && <span className="text-[11px] text-[var(--fg-dim)]" data-testid="replay-end">Ende erreicht</span>}
    </div>
  );
}

/** Gemeinsame Tempoliste (Marktzeit je Wandsekunde) – für alle Einzeltrade-Player gleich. */
export const TICK_SPEEDS = REPLAY_SPEEDS.map((s) => ({ value: s, label: speedLabel(s) }));
