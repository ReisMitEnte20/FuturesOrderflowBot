// Player für gespeicherte Ereignisfolgen: Play/Pause/Schritt/Sprung über EINE aufsummierende Marktuhr (lib/replayClock).
// Cursor (Index) ändert sich sofort; die angezeigte Uhr wird höchstens alle 50 ms neu gezeichnet.
import { useCallback, useEffect, useRef, useState } from "react";
import { playTick, stepBy } from "@/lib/replayClock";

export interface ReplayPlayer {
  idx: number; clock: number; playing: boolean; speed: number; atEnd: boolean;
  play: () => void; pause: () => void; step: (d: number) => void; seek: (idx: number) => void; setSpeed: (s: number) => void;
}

export function useReplayPlayer(times: readonly number[] | null, startIdx: number, initialSpeed = 1): ReplayPlayer {
  const [idx, setIdx] = useState(0);
  const [clock, setClock] = useState(0);
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeedState] = useState(initialSpeed);
  const idxRef = useRef(0), clockRef = useRef(0), speedRef = useRef(initialSpeed);
  const lastWall = useRef<number | null>(null), lastPaint = useRef(0), raf = useRef<number | null>(null);
  speedRef.current = speed;

  const apply = useCallback((i: number, c: number) => {
    idxRef.current = i; clockRef.current = c; setIdx(i); setClock(c);
  }, []);

  // Neue Ereignisfolge (anderer Trade/Kandidat): an den Startpunkt, angehalten.
  useEffect(() => {
    setPlaying(false);
    if (!times || times.length === 0) { apply(0, 0); return; }
    const i = Math.max(0, Math.min(times.length - 1, startIdx));
    apply(i, times[i]);
  }, [times, startIdx, apply]);

  useEffect(() => {
    if (!playing || !times || times.length === 0) return;
    lastWall.current = null;
    const frame = (now: number) => {
      const prev = lastWall.current ?? now;
      lastWall.current = now;
      const r = playTick(times, { idx: idxRef.current, clock: clockRef.current }, now - prev, speedRef.current);
      clockRef.current = r.clock;
      if (r.idx !== idxRef.current) { idxRef.current = r.idx; setIdx(r.idx); }
      if (r.ended || now - lastPaint.current >= 50) { lastPaint.current = now; setClock(r.clock); }
      if (r.ended) { raf.current = null; setPlaying(false); return; }
      raf.current = requestAnimationFrame(frame);
    };
    raf.current = requestAnimationFrame(frame);
    return () => { if (raf.current != null) cancelAnimationFrame(raf.current); raf.current = null; };
  }, [playing, times]);

  const last = times ? times.length - 1 : -1;
  const atEnd = last >= 0 && idx >= last;
  return {
    idx, clock, playing, speed, atEnd,
    play: () => { if (times && times.length && idxRef.current < times.length - 1) setPlaying(true); },
    pause: () => { setPlaying(false); setClock(clockRef.current); },
    step: (d) => { if (!times?.length) return; setPlaying(false); const s = stepBy(times, idxRef.current, d); apply(s.idx, s.clock); },
    seek: (i) => { if (!times?.length) return; setPlaying(false); const s = stepBy(times, i, 0); apply(s.idx, s.clock); },
    setSpeed: setSpeedState,
  };
}
