// POI-Pullback V1: was von einem gespeicherten Kandidaten am Cursor bereits bekannt war (gelbe Box, Schritte, Triggerlinie, Satz).
// Rein darstellend – die Regel wird hier NICHT nachgerechnet. Beim Zurückspulen verschwindet alles Spätere wieder.
import type { PpCase, PpStep, PpCounter } from "./mtfApi";

export interface PpAt {
  /** Kontakt bekannt → Box sichtbar. */
  visible: boolean;
  steps: PpStep[];
  counters: PpCounter[];
  /** Triggerlinie (höchstes Rohhoch aller bisher bekannten Gegenkerzen) und Hoch der letzten Gegenkerze. */
  line: number | null;
  lastHigh: number | null;
  ended: boolean;
  broke: boolean;
  /** Ein kurzer Satz zum Stand am Cursor. */
  sentence: string;
}

const px = (v: number) => v.toLocaleString("de-DE", { maximumFractionDigits: 2 });

/** known(step) entscheidet, ob ein gespeicherter Zeitpunkt am Cursor schon bekannt war (Tick-Pfad: Ereignis ≤ Cursor; Minutenpfad: Zeit ≤ Uhr). */
export function ppAt(c: PpCase, known: (x: { event: number | null; time: string }) => boolean): PpAt {
  const visible = known({ event: c.contactEvent, time: c.contactKnownAt });
  const steps = visible ? c.steps.filter((s) => known(s)) : [];
  const counters = visible ? c.counters.filter((x) => known({ event: x.event, time: x.end })) : [];
  const L = c.direction === "Long";
  const line = counters.length ? (L ? Math.max(...counters.map((x) => x.rawHigh)) : Math.min(...counters.map((x) => x.rawLow))) : null;
  const lastHigh = counters.length ? (L ? counters[counters.length - 1].rawHigh : counters[counters.length - 1].rawLow) : null;
  const ended = c.endTime != null && known({ event: c.endEvent, time: c.endTime });
  const broke = c.breakTime != null && known({ event: c.breakEvent, time: c.breakTime });
  let sentence: string;
  if (!visible) sentence = "Noch kein POI-Kontakt bekannt.";
  else if (ended) sentence = c.sentence;
  else {
    const last = steps[steps.length - 1];
    sentence = `${c.direction} läuft (${c.situation}): ${last?.text ?? "Kontakt"}` + (line != null ? ` – wartet auf einen Trade ${L ? "über" : "unter"} ${px(line)} ${L ? "+" : "−"} 1 Tick.` : " – wartet auf Gegenkerzen.");
  }
  return { visible, steps, counters, line, lastHigh, ended, broke, sentence };
}

export const PP_STEP_COLOR: Record<string, string> = {
  poi: "#e8b54a", impuls: "#9aa7b8", gegen1: "#ff8c42", gegen2: "#ff8c42", gegen3: "#ff8c42", absorption: "#22b8f0", bruch: "#b48cf2",
  signal: "#2fd08a", verworfen: "#f0506e", verfallen: "#9aa7b8",
};
export const PP_STEP_LABEL: Record<string, string> = {
  poi: "POI", impuls: "Impuls", gegen1: "Gegen 1", gegen2: "Gegen 2", gegen3: "Gegen 3", absorption: "Absorption", bruch: "Bruch", signal: "Signal", verworfen: "verworfen", verfallen: "verfallen",
};
