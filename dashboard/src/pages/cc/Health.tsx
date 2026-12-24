// Kommandozentrale – System Health: jede Komponente mit Zustand, Quelle, Alter und Erklärung
// „Was funktioniert nicht / warum / was anklicken“. Eigene Prüfungen des Dashboards (Backend, Stream) sind gekennzeichnet.
import { Link } from "react-router";
import { useEffect, useState } from "react";
import { ccApi, type InfraItem, type RecorderWatch, type WatchState } from "@/lib/ccApi";
import { DataNotice, Dot, Panel, RemoteState, useNow } from "@/components/cc/ui";
import { LayerMatrix } from "./Strategies";
import { useMarketStream } from "@/lib/cc/marketStream";
import { useOverview } from "@/lib/cc/store";
import { fmtAge, isStaleAge } from "@/lib/cc/stale";
import { fmtTime } from "@/lib/cc/format";
import { healthTone, type Tone } from "@/lib/cc/status";
import { API_ROOT } from "@/lib/apiBase";

const HELP: Record<string, { why: string; fix: string; to?: string; toLabel?: string }> = {
  atas: { why: "ATAS läuft nicht oder die Strategie sendet keinen Heartbeat.", fix: "ATAS starten, Chart MNQ öffnen, Strategie laden.", to: "/system?sec=atas", toLabel: "ATAS & Demo-Bot" },
  bridge: { why: "Die Bridge zwischen ATAS-Strategie und Backend meldet sich nicht.", fix: "Strategie in ATAS neu laden; Backend-Log prüfen.", to: "/system?sec=atas", toLabel: "ATAS & Demo-Bot" },
  recorder: { why: "Der Tick-Recorder schreibt keine neuen Ticks.", fix: "Aufzeichnung und Tagesdateien prüfen.", to: "/datacenter?sec=recorder", toLabel: "Live & Aufzeichnung" },
  backend: { why: "Das .NET-Backend antwortet nicht.", fix: `Backend starten (API-Host ${API_ROOT}).` },
  simulator: { why: "Das Konto ist nicht als Simulator bestätigt.", fix: "In ATAS das Simulator-Konto wählen – Live-Konten sind nicht zulässig.", to: "/system?sec=atas", toLabel: "ATAS & Demo-Bot" },
  contract: { why: "Der aktive Kontrakt ist unbekannt (Roll?).", fix: "Kontrakt und Tagesdateien im Data Center prüfen.", to: "/datacenter", toLabel: "Data Center" },
  session: { why: "Außerhalb der Handelszeiten werden keine Signale erwartet.", fix: "Keine Aktion nötig." },
  disk: { why: "Wenig Speicherplatz gefährdet die Aufzeichnung.", fix: "Speicher freigeben.", to: "/datacenter", toLabel: "Data Center" },
};

interface Row { id: string; label: string; tone: Tone; value: string; detail?: string | null; source: string; age: string; help?: (typeof HELP)[string]; own?: boolean }

export default function Health() {
  const ov = useOverview();
  const info = useMarketStream();
  const now = useNow(1000);
  const fetchAge = ov.okAt ? (now - ov.okAt) / 1000 : null;
  const backendOk = fetchAge != null && fetchAge <= 6;
  const rows: Row[] = [];
  rows.push({ id: "own-backend", own: true, label: "Backend-Abfrage", tone: backendOk ? "ok" : "error", value: backendOk ? "antwortet" : ov.okAt ? `keine Antwort seit ${fmtAge(fetchAge)}` : "keine Antwort", detail: ov.error, source: `Dashboard → ${API_ROOT}/api/cc/overview`, age: fetchAge == null ? "–" : fmtAge(fetchAge), help: backendOk ? undefined : HELP.backend });
  const recvAge = info.lastRecvMs ? (now - info.lastRecvMs) / 1000 : null;
  const streamTone: Tone = info.status === "live" ? (recvAge != null && recvAge <= 3 ? "ok" : "warn") : info.status === "resyncing" ? "warn" : info.status === "idle" ? "muted" : "error";
  rows.push({ id: "own-stream", own: true, label: "Marktdaten-Stream", tone: streamTone, value: info.status === "live" ? (recvAge == null ? (info.lastTickMs ? `verbunden · keine neuen Ticks, letzter ${fmtTime(info.lastTickMs)}` : "verbunden, noch keine Ticks") : recvAge <= 3 ? `live · ${Math.round(info.ticksPerSec)} Ticks/s` : `keine Ticks seit ${fmtAge(recvAge)}`) : info.status, detail: `${info.source ?? "–"}${info.resyncs ? ` · Neuabgleiche: ${info.resyncs} (Sequenzlücken: ${info.seqGaps})` : ""} · Kerzenabgleich: ${info.serverBars} geprüft, ${info.barMismatches} abweichend${info.error ? ` · ${info.error}` : ""}`, source: "Dashboard → /api/cc/stream (SSE)", age: recvAge == null ? "–" : fmtAge(recvAge), help: streamTone === "ok" ? undefined : { why: info.status === "live" ? "Der Stream ist verbunden, aber es kommen keine Trades (Markt geschlossen oder Datenquelle steht)." : "Der Stream ist nicht verbunden.", fix: "Backend und Recorder prüfen.", to: "/datacenter?sec=recorder", toLabel: "Live & Aufzeichnung" } });
  for (const i of ov.data?.infra ?? []) rows.push(infraRow(i, !backendOk));

  const bad = rows.filter((r) => r.tone === "error" || r.tone === "warn");
  return (
    <div className="flex flex-col gap-2 p-2 md:p-3" data-testid="cc-health">
      <RemoteState error={ov.error} okAt={ov.okAt} errAt={ov.errAt} now={now} what="System Health" />
      <div className={`cc-panel flex items-center gap-3 px-3 py-2.5 ${bad.length ? "border-[rgba(245,158,59,0.45)]" : "border-[rgba(38,199,154,0.35)]"}`}>
        <Dot tone={bad.length ? (bad.some((b) => b.tone === "error") ? "error" : "warn") : "ok"} />
        <span className="text-[13px] text-[var(--fg)]">{bad.length ? `${bad.length} Komponente(n) brauchen Aufmerksamkeit: ${bad.map((b) => b.label).join(", ")}` : "Alle gemeldeten Komponenten in Ordnung."}</span>
      </div>
      <Panel title="Komponenten">
        <div className="overflow-x-auto">
          <table className="cc-table min-w-[960px]" data-testid="health-table">
            <thead><tr><th>Komponente</th><th>Zustand</th><th>Was funktioniert nicht / warum</th><th>Was anklicken / tun</th><th>Quelle</th><th className="num">Alter</th></tr></thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.id} className="cc-row align-top">
                  <td className="whitespace-nowrap"><span className="flex items-center gap-2"><Dot tone={r.tone} />{r.label}{r.own && <span className="text-[9.5px] text-[var(--cc-muted)]">eigene Prüfung</span>}</span></td>
                  <td className={r.tone === "error" ? "cc-down" : r.tone === "warn" ? "cc-warn" : "text-[var(--fg)]"}>{r.value}{r.detail && <div className="text-[10.5px] text-[var(--cc-muted)]">{r.detail}</div>}</td>
                  <td className="max-w-[300px] text-[12px] text-[var(--fg-dim)]">{r.tone === "ok" || r.tone === "neutral" ? <span className="text-[var(--cc-muted)]">–</span> : r.help?.why ?? "Keine Erklärung hinterlegt."}</td>
                  <td className="max-w-[300px] text-[12px]">{r.tone === "ok" || r.tone === "neutral" ? <span className="text-[var(--cc-muted)]">–</span> : <>{r.help?.fix ?? "–"}{r.help?.to && <> <Link to={r.help.to} className="text-[var(--cc-accent)] hover:underline">{r.help.toLabel} →</Link></>}</>}</td>
                  <td className="max-w-[220px] text-[10.5px] text-[var(--cc-muted)]">{r.source}</td>
                  <td className="num cc-num text-[11px] text-[var(--cc-muted)]">{r.age}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Panel>
      <RecorderWatchdogPanel now={now} />
      <div className="grid grid-cols-1 gap-2 xl:grid-cols-[minmax(0,1fr)_380px]">
        <Panel title="Strategien · technische Schichten">{ov.data?.strategies.length ? <LayerMatrix strategies={ov.data.strategies} /> : <DataNotice kind="empty">–</DataNotice>}</Panel>
        <Panel title="Datenlücken (aktueller Tag)">
          {info.gaps.length === 0 ? <DataNotice kind="info">Keine Lücken &gt; 60 s im Snapshot gemeldet.</DataNotice> : (
            <ul className="divide-y divide-[var(--cc-line)] px-3 py-1 text-[12px]">
              {info.gaps.slice(-30).map((g, i) => <li key={i} className="flex justify-between py-1"><span className="cc-num">{fmtTime(g.fromUtc)} – {fmtTime(g.toUtc)}</span><span className="cc-num cc-warn">{fmtAge(g.seconds)}</span></li>)}
            </ul>
          )}
        </Panel>
      </div>
    </div>
  );
}

function infraRow(i: InfraItem, ovStale: boolean): Row {
  const stale = ovStale || (i.ageSeconds != null && isStaleAge(i.ageSeconds));
  const tone: Tone = stale ? "warn" : healthTone(i.state);
  return { id: i.id, label: i.label, tone, value: stale ? `${i.value} (veraltet)` : i.value, detail: i.detail, source: i.source, age: i.ageSeconds == null ? "unbekannt" : fmtAge(i.ageSeconds), help: HELP[i.id] ?? (stale ? { why: "Meldung veraltet – Zustand nicht gesichert.", fix: "Backend/Bridge prüfen." } : undefined) };
}

const WATCH_TONE: Record<WatchState, Tone> = { ok: "ok", warn: "warn", error: "error", unknown: "muted", idle: "muted" };
const WATCH_TEXT: Record<WatchState, string> = { ok: "belegt", warn: "unklar", error: "Fehler", unknown: "unbekannt", idle: "Markt ruhig" };

/** Recorder-Watchdog: sechs getrennte Stufen. Nur „belegt“, wenn die Datei sichtbar, lesbar und wachsend ist – nie allein wegen eines Zählers. */
function RecorderWatchdogPanel({ now }: { now: number }) {
  const [w, setW] = useState<RecorderWatch | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [at, setAt] = useState<number | null>(null);
  useEffect(() => {
    let alive = true;
    const load = () => ccApi.recorder().then((v) => { if (alive) { setW(v); setErr(null); setAt(Date.now()); } }, (e: unknown) => { if (alive) setErr(String(e)); });
    load();
    const id = window.setInterval(load, 5000);
    return () => { alive = false; window.clearInterval(id); };
  }, []);
  const age = at ? (now - at) / 1000 : null;
  const stale = age == null || age > 15;
  const overall: WatchState = !w || stale ? "unknown" : w.overall;
  return (
    <Panel title={<span className="flex items-center gap-2">Recorder-Watchdog <span className="text-[10px] text-[var(--cc-muted)]">6 Stufen · alle 5 s</span></span>} id="recorder-watchdog">
      <div className="flex flex-col gap-2 p-3" data-testid="recorder-watchdog">
        {err && <DataNotice kind="error">Watchdog nicht erreichbar: {err}</DataNotice>}
        <div className={`flex items-center gap-2 text-[13px] ${overall === "error" ? "cc-down" : overall === "ok" ? "text-[var(--cc-up)]" : "text-[var(--fg)]"}`}>
          <Dot tone={WATCH_TONE[overall]} pulse={overall === "error"} />
          <span>{w ? (stale ? `veraltet (${fmtAge(age)}) – ${w.headline}` : w.headline) : "lädt …"}</span>
        </div>
        {w && (
          <ol className="grid grid-cols-1 gap-1.5 md:grid-cols-2 xl:grid-cols-3">
            {w.levels.map((l) => {
              const st: WatchState = stale ? "unknown" : l.state;
              return (
                <li key={l.id} className="cc-panel flex flex-col gap-0.5 px-2.5 py-2" title={l.evidence}>
                  <span className="flex items-center gap-2 text-[12px] text-[var(--fg)]"><span className="cc-num text-[var(--cc-muted)]">{l.n}</span><Dot tone={WATCH_TONE[st]} />{l.label}
                    <span className={`ml-auto text-[10.5px] ${st === "error" ? "cc-down" : st === "warn" ? "cc-warn" : "text-[var(--cc-muted)]"}`}>{WATCH_TEXT[st]}</span></span>
                  <span className="text-[11px] text-[var(--fg-dim)]">{l.value}</span>
                  <span className="text-[10px] text-[var(--cc-muted)]">Nachweis: {l.evidence}</span>
                </li>
              );
            })}
          </ol>
        )}
        {w && <div className="text-[10.5px] text-[var(--cc-muted)]">Recorder {w.recorderVersion ?? "?"} · {w.contract ?? "?"} · Datei {w.liveFilePath ?? w.liveFile ?? "–"} · {w.rules[0]}</div>}
        {w && <BackfillAndDays w={w} />}
      </div>
    </Panel>
  );
}

/** Nachladen aus der ATAS-Historie + Bestand je Handelstag. Lücken werden gezeigt, nie geglättet. */
function BackfillAndDays({ w }: { w: RecorderWatch }) {
  const b = w.backfill;
  const days = w.days ?? [];
  const pct = (x?: number | null) => (x == null ? "–" : `${x.toLocaleString("de-DE", { maximumFractionDigits: 1 })} %`);
  return (
    <div className="mt-2 space-y-2" data-testid="recorder-days">
      <div className="text-[11.5px] text-[var(--fg-dim)]">
        <span className="cc-label mr-2">Nachladen</span>
        {b == null ? (
          <span className="text-[var(--cc-muted)]">vom Recorder nicht gemeldet</span>
        ) : (
          <>
            {b.pending || b.planned ? <span className="cc-warn">läuft: {b.pending ?? 0} offen, {b.planned ?? 0} geplant</span> : <span className="cc-up">nichts offen</span>}
            {" · "}beim Start {b.historyTradingDays != null ? `${b.historyTradingDays} Handelstage` : "Standard"}
            {" · "}Live-Lücken {b.liveGapSeconds ? `automatisch ab ${b.liveGapSeconds} s` : b.liveGapSeconds === 0 ? "aus" : "erst ab Recorder 1.3.2"}
            {b.liveGaps ? ` · ${b.liveGaps} nachgeladen (zuletzt ${b.lastLiveGap ?? "?"})` : ""}
          </>
        )}
      </div>
      {days.length > 0 && (
        <div className="overflow-x-auto">
          <table className="cc-table min-w-[640px]">
            <thead>
              <tr><th>Handelstag</th><th>Status</th><th className="num">Ticks</th><th className="num">Lücken</th><th className="num">London</th><th className="num">New York</th><th className="num">offene Teile</th></tr>
            </thead>
            <tbody>
              {days.map((d) => (
                <tr key={d.day}>
                  <td className="cc-num">{d.day}</td>
                  <td>{d.status}</td>
                  <td className="num cc-num">{d.count.toLocaleString("de-DE")}</td>
                  <td className={`num cc-num ${d.gaps > 0 ? "cc-warn" : "cc-up"}`}>{d.gaps > 0 ? `${d.gaps} · ${d.gapMinutes.toLocaleString("de-DE")} min` : "keine"}</td>
                  <td className="num cc-num">{pct(d.london)}</td>
                  <td className="num cc-num">{pct(d.newYork)}</td>
                  <td className="num cc-num">{d.openParts}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
