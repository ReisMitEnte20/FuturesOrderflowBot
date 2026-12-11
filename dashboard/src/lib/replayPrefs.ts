// Gemeinsame Bedien-Einstellungen aller Einzeltrade-Player: Tempo und Kerzenanzeige bleiben beim Wechsel von Chart, Ansicht oder
// Trade innerhalb der Seite erhalten (eine Quelle). Jeder Seitenaufruf bzw. Direktlink startet bei 1× (Echtzeit); nur die
// Kerzenanzeige wird lokal gespeichert (Kerze animiert ist Standard – nur dort wirksam, wo keine feineren Daten existieren).
import { useSyncExternalStore } from "react";
import type { CandleAnimMode } from "./candleAnim";

export const REPLAY_SPEEDS = [0.25, 0.5, 1, 2, 5, 10, 30, 60, 120, 300] as const;
export const speedLabel = (s: number) => `${s.toLocaleString("de-DE")}×`;

const KEY = "fob.replay.prefs.v1";
interface Prefs { speed: number; anim: CandleAnimMode }
const DEFAULTS: Prefs = { speed: 1, anim: "animiert" };

function load(): Prefs {
  try {
    const raw = typeof localStorage !== "undefined" ? localStorage.getItem(KEY) : null;
    if (!raw) return DEFAULTS;
    const p = JSON.parse(raw) as Partial<Prefs>;
    return {
      speed: DEFAULTS.speed, // bewusst nicht aus dem Speicher: ein geöffnetes Replay beginnt immer bei 1×
      anim: p.anim === "bestaetigt" ? "bestaetigt" : "animiert",
    };
  } catch { return DEFAULTS; }
}

let state: Prefs = load();
const subs = new Set<() => void>();
function set(p: Partial<Prefs>) {
  state = { ...state, ...p };
  try { localStorage.setItem(KEY, JSON.stringify(state)); } catch { /* privat/ohne Speicher: nur für diese Sitzung */ }
  subs.forEach((f) => f());
}

export const replayPrefs = { get: () => state, setSpeed: (speed: number) => set({ speed }), setAnim: (anim: CandleAnimMode) => set({ anim }) };

export function useReplayPrefs(): Prefs & { setSpeed: (s: number) => void; setAnim: (a: CandleAnimMode) => void } {
  const p = useSyncExternalStore((f) => { subs.add(f); return () => subs.delete(f); }, () => state, () => state);
  return { ...p, setSpeed: replayPrefs.setSpeed, setAnim: replayPrefs.setAnim };
}
