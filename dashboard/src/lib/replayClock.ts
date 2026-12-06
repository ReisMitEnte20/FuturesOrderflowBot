// Wiedergabeuhr für gespeicherte Ereignisfolgen (Tick-Läufe: ein Eintrag = ein Trade).
// Die Marktuhr läuft `speed`-fach zur Wandzeit und SUMMIERT sich auf; der Cursor ist der letzte Eintrag mit Zeit ≤ Uhr.
// (Früher wurde die Uhr bei jedem Timer-Tick aus der Zeit des aktuellen Eintrags neu berechnet – war der Abstand zum
// nächsten Trade größer als ein Tick-Intervall, blieb der Cursor für immer stehen.)

/** Größter Index i mit times[i] ≤ t; −1, wenn t vor dem ersten Eintrag liegt. `times` ist aufsteigend sortiert. */
export function lastAtOrBefore(times: readonly number[], t: number): number {
  let lo = 0, hi = times.length - 1, ans = -1;
  while (lo <= hi) {
    const mid = (lo + hi) >> 1;
    if (times[mid] <= t) { ans = mid; lo = mid + 1; } else hi = mid - 1;
  }
  return ans;
}

export interface ClockState { idx: number; clock: number; }
export interface ClockTick extends ClockState { ended: boolean; }

/** Längster berücksichtigter Wandzeitschritt (Tab im Hintergrund, Debugger): kein Sprung über ganze Minuten. */
export const MAX_WALL_STEP_MS = 250;

/** Ein Abspielschritt: Uhr um wallMs·speed weiter, Cursor nie rückwärts; am letzten Eintrag hält die Wiedergabe an. */
export function playTick(times: readonly number[], s: ClockState, wallMs: number, speed: number): ClockTick {
  const last = times.length - 1;
  if (last < 0) return { idx: 0, clock: s.clock, ended: true };
  const clock = s.clock + Math.max(0, Math.min(wallMs, MAX_WALL_STEP_MS)) * speed;
  const idx = Math.max(s.idx, lastAtOrBefore(times, clock));
  if (idx >= last) return { idx: last, clock: times[last], ended: true };
  return { idx, clock, ended: false };
}

/** Genau eine Einheit vor (d = +1) oder zurück (d = −1); die Uhr springt auf die Zeit des neuen Eintrags. */
export function stepBy(times: readonly number[], idx: number, d: number): ClockState {
  const i = Math.max(0, Math.min(times.length - 1, idx + d));
  return { idx: i, clock: times[i] ?? 0 };
}

/** Index eines gespeicherten Ereignisses (Ereignisnummer → Position); unbekannte Nummer: nächstkleinere Position. */
export function indexOfEvent(eventIds: readonly number[], eventId: number): number {
  return Math.max(0, lastAtOrBefore(eventIds, eventId));
}

/** Marktzeit „hh:mm:ss.mmm UTC“. */
export function marketTime(ms: number | null | undefined, withMs = true): string {
  if (ms == null || !Number.isFinite(ms)) return "–";
  const s = new Date(ms).toISOString();
  return `${s.slice(0, 10)} ${s.slice(11, withMs ? 23 : 19)} UTC`;
}
