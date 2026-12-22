// Import v2 (Zusatzbewertung): abweichende Sessions sind sichtbar und begründet, v1 bleibt maßgeblich, Übergänge < 60 s sind keine Lücke.
import { test } from "node:test";
import assert from "node:assert/strict";
import { v2Row, v2Head } from "../src/lib/forwardV2.ts";

const file = (f, usedByV1) => ({ captureId: "20261221-055153", file: f, bridgeSessionId: "s", bytes: 1, sha256: "x".repeat(64), firstTradeUtc: null, lastTradeUtc: null,
  inWindow: 1, kept: 1, duplicatesRemoved: 0, unsorted: 0, broken: 0, truncatedTail: false, notLive: 0, firstInWindowUtc: null, lastInWindowUtc: null, usedByV1 });
const london = {
  session: "London", label: "London", day: "2026-12-21", startUtc: "2026-12-21T08:00:00Z", endUtc: "2026-12-21T11:00:00Z",
  v1Status: "unvollständig", v1Reason: "erst ab 08:39:37 UTC (Beginn 08:00 UTC)", v1Source: "20261221-055153/source-4.ndjson", v1Trades: 56769, v1Minutes: 141,
  v1Fingerprint: "179A4D47BB7616C5", v1Reproduced: true, v1ReproducedNote: "v1-Fingerabdruck reproduziert",
  v2Status: "vollständig", v2Reason: "lückenlos über 2 Datei(en)", v2Trades: 76193, v2Minutes: 180, expected: 180, coveragePct: 100, v2Fingerprint: "767A957A7CD7ED25",
  difference: "abweichend", why: "v1 wertet nur source-4 aus …", duplicates: 0, duplicatesBySeq: 0, duplicatesByContent: 0, conflicts: 0, unsorted: 0, broken: 0, notLive: 0,
  gaps: [], seams: [{ before: "a", after: "b", lastBeforeUtc: "2026-12-21T08:39:22.2646421Z", firstAfterUtc: "2026-12-21T08:39:37.9647775Z", seconds: 15.7, aboveGap: false }],
  overlaps: [], files: [file("source-1.ndjson", false), file("source-4.ndjson", true)],
};

test("abweichend: gelb markiert, Übergang 15,7 s ohne Lücke, v1-Datei gekennzeichnet", () => {
  const r = v2Row(london);
  assert.equal(r.diff, "abweichend"); assert.equal(r.tone, "diff");
  assert.equal(r.v1, "unvollständig"); assert.equal(r.v2, "vollständig");
  assert.equal(r.gaps, "keine > 60 s");
  assert.match(r.seams, /08:39:22→08:39:37 \(15,7 s\)/);
  assert.equal(r.files, "source-1.ndjson, source-4.ndjson (v1)");
  assert.match(r.title, /v1: erst ab 08:39:37/);
});

test("echte Lücke und leere Session werden benannt", () => {
  const g = v2Row({ ...london, difference: "gleich", v2Status: "unvollständig", gaps: [{ fromUtc: "2026-12-21T09:00:00Z", toUtc: "2026-12-21T09:02:00Z", seconds: 120, where: "innen" }] });
  assert.equal(g.tone, "same"); assert.equal(g.gaps, "innen 09:00:00–09:02:00 (120 s)");
  const e = v2Row({ ...london, difference: "gleich", v2Status: "keine Daten", files: [], seams: [], gaps: [{ fromUtc: "2026-12-21T08:00:00Z", toUtc: "2026-12-21T11:00:00Z", seconds: 10800, where: "leer" }] });
  assert.equal(e.gaps, "keine Trades"); assert.equal(e.files, "–");
});

test("v1 nicht reproduziert oder Konflikte → Warnung (rot)", () => {
  assert.equal(v2Row({ ...london, v1Reproduced: false }).tone, "warn");
  assert.equal(v2Row({ ...london, conflicts: 2 }).tone, "warn");
});

test("Kopfzeile: Register unverändert gelesen; fehlender Bericht → Warnung", () => {
  const rep = { version: "forward-ingest-v2.0", generatedUtc: "2026-12-22T19:40:00.0000000Z", rules: "", authority: "", captureRoot: "", ledgerPath: null,
    ledgerSha256Before: "a", ledgerSha256After: "a", registerUnchanged: true, freezeUtc: "", sessions: 12, same: 10, different: 2, rows: [], notes: [] };
  const h = v2Head(rep);
  assert.equal(h.tone, "ok"); assert.match(h.text, /12 Sessions, 2 abweichend/); assert.match(h.text, /Register nur gelesen/);
  assert.equal(v2Head({ ...rep, registerUnchanged: false }).tone, "warn");
  assert.equal(v2Head(null).tone, "warn");
});
