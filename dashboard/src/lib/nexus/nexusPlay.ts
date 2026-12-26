// PROJECT NEXUS – Abspiellogik ohne React (node --test). Cursor immer in vollen Sekunden.
// Lab: der Browser bewegt den Cursor selbst (vor und zurück). Blind: nur der Server bewegt ihn (vorwärts); der Browser fragt in
// Takten an und zeigt ausschließlich den gewährten Stand.

export const SPEEDS = [1, 2, 5, 10, 30, 60, 100, 300, 1000] as const;
export const speedText = (s: number) => `${s}×`;

/** Höchstens so viel Wandzeit je Bild (Tab im Hintergrund zählt nicht als Marktzeit). */
export const MAX_WALL_STEP_MS = 250;

/** Lab: Cursor nach `wallMs` Wandzeit bei Tempo `speed`. `acc` = angesammelter Rest (ms Marktzeit unter einer Sekunde). */
export function labTick(cursorMs: number, acc: number, wallMs: number, speed: number, endMs: number): { cursorMs: number; acc: number; ended: boolean } {
  const total = acc + Math.min(Math.max(0, wallMs), MAX_WALL_STEP_MS) * speed;
  const whole = Math.floor(total / 1000) * 1000;
  const next = Math.min(endMs, cursorMs + whole);
  return { cursorMs: next, acc: next >= endMs ? 0 : total - whole, ended: next >= endMs };
}

/**
 * Blind: Takt der Server-Anfragen. Bis 4× eine Sekunde je Anfrage (Intervall 1000/Tempo), darüber alle 250 ms ein Sprung um die
 * angesammelten ganzen Sekunden. Rückgabe: Intervall, Schritt (ms, 0 = diesmal nichts anfragen) und neuer Rest.
 */
export function blindStep(speed: number, acc: number): { intervalMs: number; byMs: number; acc: number } {
  if (speed <= 4) return { intervalMs: Math.round(1000 / Math.max(1, speed)), byMs: 1000, acc: 0 };
  const total = acc + (speed * 250) / 1000;
  const whole = Math.floor(total);
  return { intervalMs: 250, byMs: whole * 1000, acc: total - whole };
}

/** Sprungziele (ms ab Sitzungsbeginn). Blind: nur Ziele nach dem Cursor sind zulässig (der Server bewegt nie zurück). */
export function jumpTargets(s: { sessionLenMs: number; rthOpenMs: number; rthCloseMs: number; orMinutes: number; ibMinutes: number }): { key: string; label: string; ms: number }[] {
  const o = s.rthOpenMs;
  const list = [
    { key: "start", label: "Sitzungsbeginn", ms: 0 },
    { key: "pre60", label: "RTH −60 min", ms: o - 3_600_000 },
    { key: "pre15", label: "RTH −15 min", ms: o - 900_000 },
    { key: "open", label: "RTH-Eröffnung", ms: o },
    { key: "or", label: `Ende Opening Range (${s.orMinutes} min)`, ms: o + s.orMinutes * 60_000 },
    { key: "ib", label: `Ende Initial Balance (${s.ibMinutes} min)`, ms: o + s.ibMinutes * 60_000 },
    { key: "mid", label: "RTH +3 h", ms: o + 3 * 3_600_000 },
    { key: "close", label: "RTH-Schluss", ms: s.rthCloseMs },
    { key: "end", label: "Sitzungsende", ms: s.sessionLenMs },
  ];
  return list.filter((x) => x.ms >= 0 && x.ms <= s.sessionLenMs);
}

/** Nächste Kerzengrenze nach dem Cursor (Schritt „+1 Kerze“). */
export const nextBoundary = (cursorMs: number, tfSec: number) => (Math.floor(cursorMs / 1000 / tfSec) + 1) * tfSec * 1000;
/** Vorige Kerzengrenze vor dem Cursor (nur Lab). */
export const prevBoundary = (cursorMs: number, tfSec: number) => Math.max(0, (Math.ceil(cursorMs / 1000 / tfSec) - 1) * tfSec * 1000);
