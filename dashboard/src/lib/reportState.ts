// Bedienzustand eines geöffneten Berichts (Journalfilter, ausgewählte Zeile, Scrollposition), damit „Zurück zum Bericht“
// bzw. Browser-Zurück aus dem Replay genau dort weitermacht. Nur Anzeige-Zustand je Browser-Tab – keine Kennzahl.

export type JournalFilter = "all" | "loss" | "win" | "amb";

/** Ein Trade passt zum Journalfilter (Netto nach Kosten; „mehrdeutig“ = Stop und Ziel in derselben Kerze). */
export function journalFilterMatch(f: JournalFilter, net: number, ambiguous = false): boolean {
  return f === "all" || (f === "loss" ? net < 0 : f === "win" ? net > 0 : ambiguous);
}

/** Wofür eine Kennzahl steht – direkt am Wert sichtbar (Entwicklung, Walk-forward-OOS oder gesamter Zeitraum). */
export function scopeOf(basis: string | null | undefined): { short: string; kind: "dev" | "oos" | "all" | "sim" | "other" } {
  const b = (basis ?? "").toLowerCase();
  if (/walk-forward|\boos\b/.test(b)) return { short: "Walk-forward-OOS", kind: "oos" };
  if (b.startsWith("simulation")) return { short: "Simulation", kind: "sim" };
  if (/entwicklungsbereich/.test(b)) return { short: "Entwicklung · ohne Holdout", kind: "dev" };
  if (/kein holdout|alle trade/.test(b)) return { short: "gesamter Zeitraum", kind: "all" };
  return { short: basis ?? "", kind: "other" };
}

export interface ReportUi {
  filter?: JournalFilter;
  /** Sessionfilter im Journal der London/New-York-Läufe. */
  sess?: string;
  /** Einmal-Wiederherstellung nach der Rückkehr aus dem Replay. */
  anchorTrade?: number | null; anchorTop?: number | null; scrollTop?: number | null; journalScrollTop?: number | null;
}

const KEY = (k: string) => `backtesting:report:${k}`;

export function readReportUi(k: string): ReportUi {
  try { return JSON.parse(sessionStorage.getItem(KEY(k)) ?? "{}") ?? {}; } catch { return {}; }
}

export function writeReportUi(k: string, patch: Partial<ReportUi>): void {
  try { sessionStorage.setItem(KEY(k), JSON.stringify({ ...readReportUi(k), ...patch })); } catch { /* privates Fenster: ohne Erinnerung */ }
}

/** Nächster scrollender Vorfahre (die Backtesting-Ansicht scrollt in einem eigenen Container, nicht im Dokument). */
export function scrollParent(el: Element | null): HTMLElement {
  let e = el?.parentElement ?? null;
  while (e && !(e.scrollHeight > e.clientHeight && /auto|scroll/.test(getComputedStyle(e).overflowY))) e = e.parentElement;
  return (e ?? document.scrollingElement ?? document.documentElement) as HTMLElement;
}

const rowOf = (trade: number) => document.querySelector<HTMLElement>(`[data-journal-scroll] [data-trade-row="${trade}"]`);

/** Vor dem Wechsel ins Replay: Lage der gewählten Zeile im sichtbaren Bereich und beide Scrollstände merken. */
export function captureReportScroll(k: string, trade: number | null): void {
  const root = document.querySelector("[data-report-root]");
  if (!root) return;
  const sc = scrollParent(root);
  const journal = document.querySelector<HTMLElement>("[data-journal-scroll]");
  const row = trade != null ? rowOf(trade) : null;
  writeReportUi(k, {
    scrollTop: sc.scrollTop, journalScrollTop: journal?.scrollTop ?? null,
    anchorTrade: row ? trade : null, anchorTop: row ? row.getBoundingClientRect().top - sc.getBoundingClientRect().top : null,
  });
}

/** Nach der Rückkehr: Journal-Scrollstand setzen, dann die gewählte Zeile an dieselbe Bildschirmstelle bringen
 *  (unabhängig davon, ob darüber inzwischen etwas auf- oder zugeklappt ist). Gibt false zurück, wenn nichts gemerkt war. */
export function restoreReportScroll(k: string): boolean {
  const s = readReportUi(k);
  if (s.scrollTop == null && s.anchorTop == null) return false;
  const root = document.querySelector("[data-report-root]");
  if (!root) return false;
  const sc = scrollParent(root);
  const journal = document.querySelector<HTMLElement>("[data-journal-scroll]");
  if (journal && s.journalScrollTop != null) journal.scrollTop = s.journalScrollTop;
  const row = s.anchorTrade != null ? rowOf(s.anchorTrade) : null;
  if (row && s.anchorTop != null) sc.scrollTop += row.getBoundingClientRect().top - sc.getBoundingClientRect().top - s.anchorTop;
  else if (s.scrollTop != null) sc.scrollTop = s.scrollTop;
  return true;
}

export function clearReportScroll(k: string): void {
  writeReportUi(k, { scrollTop: null, journalScrollTop: null, anchorTrade: null, anchorTop: null });
}
