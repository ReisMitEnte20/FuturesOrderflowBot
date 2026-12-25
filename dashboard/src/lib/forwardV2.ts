// Forward-Import v2 (docs/FORWARD_INGEST_V2.md): Zusatzbewertung je Vorwärtssession über ALLE Aufnahmedateien.
// v1 (eingefrorenes Register) bleibt maßgeblich; diese Ansicht zeigt nur, wo v2 anders wertet und warum. Keine Orders.
import { apiUrl } from "./apiBase.ts";

export type V2Gap = { fromUtc: string; toUtc: string; seconds: number; where: string };
export type V2Seam = { before: string; after: string; lastBeforeUtc: string; firstAfterUtc: string; seconds: number; aboveGap: boolean };
export type V2Overlap = { a: string; b: string; fromUtc: string; toUtc: string; seconds: number };
export type V2File = { captureId: string; file: string; bridgeSessionId: string | null; bytes: number; sha256: string; firstTradeUtc: string | null; lastTradeUtc: string | null;
  inWindow: number; kept: number; duplicatesRemoved: number; unsorted: number; broken: number; truncatedTail: boolean; notLive: number;
  firstInWindowUtc: string | null; lastInWindowUtc: string | null; usedByV1: boolean };
export type V2Session = { session: string; label: string; day: string; startUtc: string; endUtc: string;
  v1Status: string; v1Reason: string | null; v1Source: string | null; v1Trades: number | null; v1Minutes: number | null; v1Fingerprint: string | null;
  v1Reproduced: boolean | null; v1ReproducedNote: string | null;
  v2Status: string; v2Reason: string; v2Trades: number; v2Minutes: number; expected: number; coveragePct: number; v2Fingerprint: string;
  difference: string; why: string; duplicates: number; duplicatesBySeq: number; duplicatesByContent: number; conflicts: number; unsorted: number; broken: number; notLive: number;
  gaps: V2Gap[]; seams: V2Seam[]; overlaps: V2Overlap[]; files: V2File[] };
export type V2Report = { version: string; generatedUtc: string; rules: string; authority: string; captureRoot: string; ledgerPath: string | null;
  ledgerSha256Before: string | null; ledgerSha256After: string | null; registerUnchanged: boolean; freezeUtc: string; sessions: number; same: number; different: number;
  rows: V2Session[]; notes: string[] };
export type V2Envelope = { exists: boolean; path: string; report: V2Report | null; hint: string | null };

async function j<T>(path: string, init?: RequestInit): Promise<T> {
  const r = await fetch(apiUrl(path), init);
  const body = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error((body as { error?: string }).error ?? `HTTP ${r.status}`);
  return body as T;
}

export const forwardV2Api = {
  compare: (signal?: AbortSignal) => j<V2Envelope>("/api/forward/v2/compare", { signal }),
  run: () => j<V2Envelope>("/api/forward/v2/run", { method: "POST" }),
};

const hms = (iso: string) => iso.slice(11, 19);
const num = (n: number) => n.toLocaleString("de-DE", { maximumFractionDigits: 1 });

export type V2Row = { key: string; day: string; session: string; v1: string; v2: string; diff: string; tone: "same" | "diff" | "warn";
  gaps: string; seams: string; files: string; why: string; title: string };

/** Anzeigezeile: v1/v2-Status, Unterschied (abweichend = gelb, nie grün), Lücken (> 60 s), Übergänge zwischen Dateien, Dateiliste. */
export function v2Row(s: V2Session): V2Row {
  const gaps = s.gaps.length === 0 ? "keine > 60 s"
    : s.gaps.map((g) => g.where === "leer" ? "keine Trades" : `${g.where} ${hms(g.fromUtc)}–${hms(g.toUtc)} (${num(g.seconds)} s)`).join(" · ");
  const seams = s.seams.map((x) => `${hms(x.lastBeforeUtc)}→${hms(x.firstAfterUtc)} (${num(x.seconds)} s${x.aboveGap ? ", Lücke" : ""})`).join(" · ");
  const files = s.files.length === 0 ? "–" : s.files.map((f) => `${f.file}${f.usedByV1 ? " (v1)" : ""}`).join(", ");
  const warn = s.v1Reproduced === false || s.conflicts > 0;
  const tone: V2Row["tone"] = warn ? "warn" : s.difference === "gleich" ? "same" : "diff";
  const extra = [
    s.duplicates ? `${s.duplicates} Duplikate entfernt` : "", s.conflicts ? `${s.conflicts} Konflikte (Duplikaterkennung unsicher)` : "",
    s.unsorted ? `${s.unsorted} unsortiert` : "", s.broken ? `${s.broken} unlesbar/abgeschnitten` : "", s.notLive ? `${s.notLive} nicht live` : "",
    s.v1ReproducedNote ?? "",
  ].filter(Boolean).join(" · ");
  return {
    key: `${s.day}|${s.session}`, day: s.day, session: s.label, v1: s.v1Status, v2: s.v2Status, diff: s.difference, tone, gaps, seams, files, why: s.why,
    title: [s.v1Reason ? `v1: ${s.v1Reason}` : "", `v2: ${s.v2Reason}`, extra].filter(Boolean).join("\n"),
  };
}

/** Kopfzeile: maßgeblich bleibt v1; Register unverändert gelesen? */
export function v2Head(r: V2Report | null): { tone: "ok" | "warn"; text: string } {
  if (!r) return { tone: "warn", text: "Import v2 noch nicht berechnet." };
  const reg = r.registerUnchanged ? "Register nur gelesen (unverändert)" : "Register änderte sich während der Berechnung – v1-Spalte evtl. veraltet";
  return { tone: r.registerUnchanged ? "ok" : "warn",
    text: `${r.version} · Stand ${r.generatedUtc.slice(8, 10)}.${r.generatedUtc.slice(5, 7)}. ${hms(r.generatedUtc)} UTC · ${r.sessions} Sessions, ${r.different} abweichend · ${reg}` };
}
