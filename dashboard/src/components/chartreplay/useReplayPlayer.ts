// EIN Player für alle Einzeltrade-Replays: Play/Pause/Schritt/Sprung über EINE aufsummierende Marktuhr (lib/replayClock).
// Marktzeit = verstrichene monotone Wandzeit (performance.now) × Tempo, mit Bruchteilen. Tick-Läufe: times = Rohtrades (Cursor = Zeit + Position,
// gleiche Zeitstempel bleiben einzelne Schritte). OHLC-Läufe: times = Kerzenschlüsse (Cursor = letzte geschlossene Kerze, die Uhr läuft
// stetig durch die offene Kerze). Tempo kommt aus den gemeinsamen Einstellungen (lib/replayPrefs) – Erststart pausiert, 1×.
// Tempowechsel schließt das laufende Segment mit dem alten Tempo ab; ein Hintergrund-Tab pausiert ohne Sprung bei der Rückkehr.
// Die angezeigte Uhr wird höchstens alle 50 ms neu gezeichnet (gebündelte Frames; kein Ereignis geht verloren: Zustand = Cursor).
import { useCallback, useEffect, useRef, useState } from "react";
import { lastAtOrBefore, playTick, stepBy } from "@/lib/replayClock";
import { useReplayPrefs } from "@/lib/replayPrefs";

export interface ReplayPlayer {
  idx: number; clock: number; playing: boolean; speed: number; atEnd: boolean;
  play: () => void; pause: () => void; step: (d: number) => void; seek: (idx: number) => void; setSpeed: (s: number) => void;
  /** Uhr frei auf eine Marktzeit setzen (Cursor = letzter Eintrag ≤ Zeit; nie vor den ersten Eintrag). */
  seekTime: (ms: number) => void;
  /** Langsamer Ereignismodus (getrennt von Echtzeit): je Wandsekunde 2 × Tempo Einträge, jeder genau einmal. */
  eventMode: boolean; setEventMode: (on: boolean) => void;
}

/** Ereignismodus: Einträge je Wandsekunde bei 1×. */
export const EVENT_MODE_RATE = 2;

export function useReplayPlayer(times: readonly number[] | null, startIdx: number, startClock?: number | null): ReplayPlayer {
  const prefs = useReplayPrefs();
  const [idx, setIdx] = useState(0);
  const [clock, setClock] = useState(0);
  const [playing, setPlaying] = useState(false);
  const [eventMode, setEventModeState] = useState(false);
  const idxRef = useRef(0), clockRef = useRef(0), speedRef = useRef(prefs.speed), evAcc = useRef(0), eventModeRef = useRef(false);
  const lastWall = useRef<number | null>(null), lastPaint = useRef(0), raf = useRef<number | null>(null), playingRef = useRef(false);
  playingRef.current = playing;
  speedRef.current = prefs.speed;
  eventModeRef.current = eventMode;

  const apply = useCallback((i: number, c: number) => {
    idxRef.current = i; clockRef.current = c; setIdx(i); setClock(c);
  }, []);

  // Neue Ereignisfolge (anderer Trade/Kandidat): an den Startpunkt, angehalten. Kein Timer des alten Trades läuft weiter.
  useEffect(() => {
    setPlaying(false);
    if (!times || times.length === 0) { apply(0, 0); return; }
    const i = Math.max(0, Math.min(times.length - 1, startIdx));
    const c = startClock != null && Number.isFinite(startClock) ? Math.max(times[0], Math.min(times[times.length - 1], startClock)) : times[i];
    apply(c === times[i] ? i : Math.max(0, lastAtOrBefore(times, c)), c);
  }, [times, startIdx, startClock, apply]);

  // Ein Schritt bis `now` mit dem bis dahin gültigen Tempo.
  const advance = useCallback((now: number): boolean => {
    if (!times || !times.length) return true;
    const prev = lastWall.current ?? now;
    lastWall.current = now;
    const dt = now - prev;
    if (eventModeRef.current) {
      evAcc.current += (Math.min(dt, 250) / 1000) * EVENT_MODE_RATE * speedRef.current;
      const n = Math.floor(evAcc.current);
      if (n > 0) {
        evAcc.current -= n;
        const s = stepBy(times, idxRef.current, n);
        idxRef.current = s.idx; clockRef.current = s.clock; setIdx(s.idx);
      }
      return idxRef.current >= times.length - 1;
    }
    const r = playTick(times, { idx: idxRef.current, clock: clockRef.current }, dt, speedRef.current);
    clockRef.current = r.clock;
    if (r.idx !== idxRef.current) { idxRef.current = r.idx; setIdx(r.idx); }
    return r.ended;
  }, [times]);

  useEffect(() => {
    if (!playing || !times || times.length === 0) return;
    lastWall.current = null; evAcc.current = 0;
    const frame = (now: number) => {
      const ended = advance(now);
      if (ended || now - lastPaint.current >= 50) { lastPaint.current = now; setClock(clockRef.current); }
      if (ended) { raf.current = null; setPlaying(false); return; }
      raf.current = requestAnimationFrame(frame);
    };
    // Hintergrund-Tab: die Abwesenheit zählt nicht als Marktzeit (kein Sprung bei der Rückkehr).
    const onVis = () => { lastWall.current = null; };
    document.addEventListener("visibilitychange", onVis);
    raf.current = requestAnimationFrame(frame);
    return () => { document.removeEventListener("visibilitychange", onVis); if (raf.current != null) cancelAnimationFrame(raf.current); raf.current = null; };
  }, [playing, times, advance]);

  const lastT = times && times.length ? times[times.length - 1] : null;
  const atEnd = lastT != null && idx >= times!.length - 1 && clock >= lastT;
  return {
    idx, clock, playing, speed: prefs.speed, atEnd, eventMode,
    play: () => { if (times && times.length && clockRef.current < times[times.length - 1]) setPlaying(true); },
    pause: () => { setPlaying(false); setClock(clockRef.current); },
    // Genau eine Einheit; steht die Uhr zwischen zwei Einträgen, führt „zurück“ erst auf den aktuellen Eintrag.
    step: (d) => {
      if (!times?.length) return;
      setPlaying(false);
      if (d < 0 && clockRef.current > times[idxRef.current]) { apply(idxRef.current, times[idxRef.current]); return; }
      const s = stepBy(times, idxRef.current, d); apply(s.idx, s.clock);
    },
    seek: (i) => { if (!times?.length) return; setPlaying(false); const s = stepBy(times, i, 0); apply(s.idx, s.clock); },
    seekTime: (ms) => {
      if (!times?.length) return;
      setPlaying(false);
      const c = Math.max(times[0], Math.min(times[times.length - 1], ms));
      apply(Math.max(0, lastAtOrBefore(times, c)), c);
    },
    setSpeed: (s) => {
      if (playingRef.current && lastWall.current != null) advance(performance.now());
      speedRef.current = s;
      prefs.setSpeed(s);
    },
    setEventMode: (on) => { lastWall.current = null; evAcc.current = 0; setEventModeState(on); },
  };
}

/** Lange Pause bis zum nächsten Eintrag (Tick-Lauf): ausdrücklicher Sprung statt stillem Überspringen. Ab 5 s Marktzeit. */
export function gapJump(times: readonly number[] | null, p: ReplayPlayer, unit: string, minMs = 5_000): { label: string; onJump: () => void } | null {
  if (!times || p.idx >= times.length - 1) return null;
  const toNext = times[p.idx + 1] - p.clock, span = times[p.idx + 1] - times[p.idx];
  if (span < minMs || toNext <= 0) return null;
  const s = (ms: number) => (ms >= 120_000 ? `${Math.round(ms / 60_000)} min` : `${Math.round(ms / 1000)} s`);
  return { label: `Zum nächsten ${unit} · in ${s(toNext)} (keine Trades für ${s(span)}: ruhiger Markt oder Datenlücke)`, onJump: () => p.step(1) };
}

/** Gespielte Spur eines Tick-Laufs aus der Datenprüfung des Laufs – nie geraten. */
export function tickTrack(run: { dataCheck?: { segments?: { origin?: string }[] } | null }): string {
  const segs = run.dataCheck?.segments ?? [];
  if (segs.length && segs.every((s) => s.origin === "Echte Einzeltrades belegt")) return "Echte Ticks · Einzeltrades mit Aggressor (Mitschnitt)";
  if (segs.some((s) => s.origin === "Generierte Replay-Ticks")) return "Generierte Replay-Ticks aus 1m-Kerzen – Reihenfolge innerhalb der Minute erfunden";
  return "Ticks · Herkunft nicht belegt";
}
