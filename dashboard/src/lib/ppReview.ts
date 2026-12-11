// „Meine Entscheidung“ im POI-Pullback-Replay: eigenes Urteil (blind), lokal gespeichert, danach Vergleich mit dem Bot.
// Reine Logik (testbar). Nur localStorage dieses Browsers – keine Zugangsdaten, keine externen Dienste, keine Orders.
// Die Sichtprobe wird nach einer VORHER festgelegten Regel gezogen und liest dabei KEIN Ergebnis (PnL, Ausstieg, Gewinner).

export type Verdict = "Long" | "Short" | "Auslassen" | "nicht beurteilbar";
export const VERDICTS: Verdict[] = ["Long", "Short", "Auslassen", "nicht beurteilbar"];

export interface Review { verdict: Verdict | null; trigger: number | null; stop: number | null; savedAt: string | null }
export const EMPTY_REVIEW: Review = { verdict: null, trigger: null, stop: null, savedAt: null };

const PREFIX = "fob.pp.review.v1";
export const reviewKey = (runId: string, caseId: number) => `${PREFIX}|${runId}|${caseId}`;

type Store = Pick<Storage, "getItem" | "setItem" | "removeItem">;
const store = (): Store | null => (typeof localStorage !== "undefined" ? localStorage : null);

export function loadReview(runId: string, caseId: number, s: Store | null = store()): Review {
  try {
    const raw = s?.getItem(reviewKey(runId, caseId));
    if (!raw) return EMPTY_REVIEW;
    const p = JSON.parse(raw) as Partial<Review>;
    const num = (v: unknown) => (typeof v === "number" && Number.isFinite(v) ? v : null);
    return { verdict: VERDICTS.includes(p.verdict as Verdict) ? (p.verdict as Verdict) : null, trigger: num(p.trigger), stop: num(p.stop), savedAt: typeof p.savedAt === "string" ? p.savedAt : null };
  } catch { return EMPTY_REVIEW; }
}

export function saveReview(runId: string, caseId: number, r: Review, s: Store | null = store()): void {
  try { if (r.verdict == null && r.trigger == null && r.stop == null) s?.removeItem(reviewKey(runId, caseId)); else s?.setItem(reviewKey(runId, caseId), JSON.stringify(r)); } catch { /* privat: nur für diese Sitzung */ }
}

/** Was der Bot gespeichert hat (Hauptmodell-Entscheidung, Linien, Stop) – Felder wie im gespeicherten Kandidaten. */
export interface BotCase {
  direction: string; baseSignal: boolean; fullSignal: boolean; fullEvaluable: boolean; triggerLine: number | null; lastCounterHigh: number | null;
  stop: number | null; extreme: number; sentence: string; status: string;
}

export function botDecision(b: BotCase): { label: string; verdict: Verdict } {
  if (!b.baseSignal) return { label: `kein Einstieg – ${b.status} (${b.sentence})`, verdict: "Auslassen" };
  if (!b.fullEvaluable) return { label: `${b.direction}-Preisbruch, Hauptmodell nicht auswertbar`, verdict: "nicht beurteilbar" };
  return b.fullSignal ? { label: `${b.direction} (Hauptmodell ausgelöst)`, verdict: b.direction as Verdict } : { label: `${b.direction}-Preisbruch, vom Hauptmodell verworfen`, verdict: "Auslassen" };
}

export interface CompareRow { what: string; mine: string; bot: string; diff: string }

/** Abstand in Roh-Ticks (mein Level − Bot-Level), mit Vorzeichen; leer, wenn ein Wert fehlt. */
export function tickDiff(mine: number | null, bot: number | null, tick: number): number | null {
  if (mine == null || bot == null || !(tick > 0)) return null;
  return Math.round((mine - bot) / tick);
}

const px = (v: number | null) => (v == null ? "–" : v.toLocaleString("de-DE", { maximumFractionDigits: 2 }));
const td = (d: number | null) => (d == null ? "–" : `${d > 0 ? "+" : ""}${d} Ticks`);

export function compareReview(r: Review, b: BotCase, tick: number): { rows: CompareRow[]; agree: boolean | null } {
  const bd = botDecision(b);
  const L = b.direction === "Long";
  const outer = b.triggerLine, last = b.lastCounterHigh;
  const structStop = b.extreme + (L ? -tick : tick);
  const rows: CompareRow[] = [
    { what: "Urteil", mine: r.verdict ?? "noch nicht bewertet", bot: bd.label, diff: r.verdict == null || r.verdict === "nicht beurteilbar" ? "–" : r.verdict === bd.verdict ? "gleich" : "abweichend" },
    { what: "Trigger", mine: px(r.trigger), bot: `${px(outer)} (Gesamtfolge, steuerte den Lauf)`, diff: td(tickDiff(r.trigger, outer, tick)) },
    { what: "Trigger (Vergleich)", mine: px(r.trigger), bot: `${px(last)} (letzte Gegenkerze, nicht verwendet)`, diff: td(tickDiff(r.trigger, last, tick)) },
    { what: "Stop", mine: px(r.stop), bot: `${px(b.stop)} (Gegenkerzen-Extrem ${L ? "−" : "+"} 1 Tick)`, diff: td(tickDiff(r.stop, b.stop, tick)) },
    { what: "Stop (Vergleich)", mine: px(r.stop), bot: `${px(structStop)} (Reaktionsextrem inkl. Kontaktkerze, nicht verwendet)`, diff: td(tickDiff(r.stop, structStop, tick)) },
  ];
  return { rows, agree: r.verdict == null || r.verdict === "nicht beurteilbar" ? null : r.verdict === bd.verdict };
}

// ------------------------------------------------------------------------------------------------ Sichtprobe (vorab festgelegt)

export const SAMPLE_RULE = "Sichtprobe v1 (vor dem Ziehen festgelegt): nur auswertbare Preisbrüche; je Kategorie (angenommen · nur wegen Delta verworfen · "
  + "nur wegen Absorption verworfen) bis zu 4 Fälle, davon möglichst 2 Long und 2 Short; Reihenfolge innerhalb jeder Gruppe nach FNV-1a-Hash "
  + "„pp1-sichtprobe-v1|Kandidat“; höchstens ein Fall je Session (Tag + London/New York; kein Anlauf doppelt); #33081 und #33087 ausgeschlossen (bekannte Beispiele); "
  + "Abspielreihenfolge ebenfalls nach Hash. Ergebnisfelder (PnL, Ausstieg, Gewinner) werden nicht gelesen.";

export type SampleCat = "angenommen" | "nur Delta verworfen" | "nur Absorption verworfen";
export const SAMPLE_CATS: SampleCat[] = ["angenommen", "nur Delta verworfen", "nur Absorption verworfen"];

/** Nur die Felder, die die Auswahl lesen darf – bewusst ohne Ergebnis. */
export interface SampleRow { caseId: number; day: string; session: string; direction: string; fullEvaluable: boolean; fullSignal: boolean; deltaResult: string; absorptionResult: string }
export interface SampleItem { caseId: number; day: string; session: string; cat: SampleCat; direction: string }

export function fnv1a(s: string): number {
  let h = 0x811c9dc5;
  for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 0x01000193) >>> 0; }
  return h >>> 0;
}

export function catOf(r: SampleRow): SampleCat | null {
  if (!r.fullEvaluable) return null;
  if (r.fullSignal) return "angenommen";
  if (r.deltaResult !== "erfüllt" && r.absorptionResult === "erfüllt") return "nur Delta verworfen";
  if (r.deltaResult === "erfüllt" && r.absorptionResult !== "erfüllt") return "nur Absorption verworfen";
  return null;
}

export function pickSample(rows: SampleRow[], exclude: number[] = [33081, 33087], perCat = 4): { items: SampleItem[]; notes: string[] } {
  // Nur erlaubte Felder kopieren – so kann die Auswahl kein Ergebnis sehen.
  const pool = rows.map((r) => ({ caseId: r.caseId, day: r.day, session: r.session, direction: r.direction, cat: catOf(r) }))
    .filter((r) => r.cat != null && !exclude.includes(r.caseId)) as (SampleItem & { cat: SampleCat })[];
  const h = (id: number) => fnv1a(`pp1-sichtprobe-v1|${id}`);
  const usedDays = new Set<string>();
  const items: SampleItem[] = [];
  const notes: string[] = [];
  for (const cat of SAMPLE_CATS) {
    const got: SampleItem[] = [];
    const take = (dir: string | null, n: number) => {
      for (const r of pool.filter((x) => x.cat === cat && (dir == null || x.direction === dir)).sort((a, b) => h(a.caseId) - h(b.caseId) || a.caseId - b.caseId)) {
        if (got.length >= perCat || n <= 0) break;
        const day = `${r.day}|${r.session}`;
        if (usedDays.has(day) || got.some((g) => g.caseId === r.caseId)) continue;
        usedDays.add(day); got.push(r); n--;
      }
    };
    const half = Math.floor(perCat / 2);
    take("Long", half); take("Short", half);
    const longs = got.filter((g) => g.direction === "Long").length, shorts = got.length - longs;
    if (got.length < perCat) take(null, perCat - got.length);
    if (longs < half || shorts < half) notes.push(`${cat}: nur ${longs} Long / ${shorts} Short verfügbar – mit der anderen Richtung aufgefüllt.`);
    if (got.length < perCat) notes.push(`${cat}: nur ${got.length} von ${perCat} Fällen verfügbar.`);
    items.push(...got);
  }
  items.sort((a, b) => fnv1a(`order|${a.caseId}`) - fnv1a(`order|${b.caseId}`) || a.caseId - b.caseId);
  return { items, notes };
}
