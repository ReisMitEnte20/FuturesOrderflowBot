// Eingebettete Minuten-Replays der Berichte (Lucid21, LucidFlex V3, …): dieselbe Uhr (useReplayPlayer) und dieselbe Leiste (ReplayBar)
// wie die Einzeltrade-Player. Cursor = letzte geschlossene 1m-Kerze (Strategie-/Wissensstand), die Marktuhr läuft stetig durch die
// offene Minute; deren Kerze ist nur Darstellung (lib/candleAnim). Ausdrückliche Sprünge landen im Link (step), Abspielen nicht je Minute.
import { useMemo } from "react";
import { useReplayPlayer, type ReplayPlayer } from "./useReplayPlayer";
import type { ReplayBarProps } from "./ReplayBar";
import { useReplayPrefs } from "@/lib/replayPrefs";
import { clockText, inferGrid, liveCandle, type Ohlc } from "@/lib/candleAnim";

export interface MinuteReplay {
  pl: ReplayPlayer; step: number; last: number; go: (i: number) => void;
  live: { i: number; ohlc: Ohlc; frac: number } | null;
  barProps: ReplayBarProps;
}

export function useMinuteReplay(bars: readonly (Ohlc & { t: string })[], urlStep: number | null, defaultStep: number, setUrlStep: (s: number) => void,
  track = "Nur OHLC · 1m-Kerzen (keine Tick-Reihenfolge)"): MinuteReplay {
  const last = Math.max(0, bars.length - 1);
  const key = bars.length ? `${bars[0].t}|${bars.length}|${bars[bars.length - 1].t}` : "";
  const closes = useMemo(() => (bars.length ? bars.map((b) => Date.parse(b.t) + 60_000) : null), [key]); // eslint-disable-line react-hooks/exhaustive-deps
  const pl = useReplayPlayer(closes, urlStep == null ? defaultStep : Math.min(urlStep, last));
  const step = Math.min(pl.idx, last);
  const go = (i: number) => { const j = Math.max(0, Math.min(last, i)); setUrlStep(j); pl.seek(j); };
  const { anim } = useReplayPrefs();
  const grid = useMemo(() => inferGrid(bars), [key]); // eslint-disable-line react-hooks/exhaustive-deps
  const live = liveCandle(bars, step, pl.clock, anim, grid);
  const barProps: ReplayBarProps = {
    unit: "Kerze", playing: pl.playing, atEnd: pl.atEnd, onPlay: pl.play, onPause: pl.pause,
    onStep: (d) => { if (d < 0 && closes && pl.clock > closes[step]) pl.step(-1); else go(step + d); },
    speed: pl.speed, onSpeed: pl.setSpeed, pos: step, max: last, onSeek: go, onStart: () => go(0),
    time: `${clockText(pl.clock, "UTC")} UTC`,
    posLabel: `Kerze ${step + 1}/${last + 1} geschlossen${live ? ` · offene Minute ${Math.floor(live.frac * 60)} s` : ""}`,
    track, candleToggle: true, probe: { clock: pl.clock, closed: step, live },
  };
  return { pl, step, last, go, live, barProps };
}
