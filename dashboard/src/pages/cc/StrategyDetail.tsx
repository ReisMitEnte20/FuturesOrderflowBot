// Kommandozentrale – Strategie-Detailseite mit Tabs. Nur Anzeige; die Logik-Texte stammen unverändert aus der Telemetrie.
import { useMemo, type ReactNode } from "react";
import { Link, useParams, useSearchParams } from "react-router";
import { ArrowLeft, PlayCircle } from "lucide-react";
import { AlgorithmInspector, ArmedBadge } from "@/components/cc/AlgorithmInspector";
import { LiveChart } from "@/components/cc/LiveChart";
import { PositionCard, RiskCard } from "@/components/cc/PositionRisk";
import { DayCalendar, EquityCompare, HourHeatmap, MetricsCompare, RDistChart, type PerfGroup } from "@/components/cc/perf";
import { sessionText } from "@/components/cc/StrategySwitcher";
import { PositionInline } from "@/components/cc/StrategyTable";
import { replayHref, TradeTable } from "@/components/cc/TradeTable";
import { DataNotice, Panel, Pill, PnlText, SourceTag, StrategySwatch, useNow } from "@/components/cc/ui";
import { useMarketStream } from "@/lib/cc/marketStream";
import { computeMetrics } from "@/lib/cc/metrics";
import { displayStatus, layerState, MODE_META } from "@/lib/cc/status";
import { useCompare, useOverview, useStrategyDetail } from "@/lib/cc/store";
import { fmtAge } from "@/lib/cc/stale";
import { fmtDay, fmtInt, fmtTime, fmtVersion } from "@/lib/cc/format";
import { cn } from "@/lib/utils";

const TABS = [
  { id: "live", label: "Live" },
  { id: "logic", label: "Logic" },
  { id: "trades", label: "Trades" },
  { id: "performance", label: "Performance" },
  { id: "risk", label: "Risk" },
  { id: "replay", label: "Replay" },
  { id: "backtests", label: "Backtests" },
  { id: "settings", label: "Settings" },
  { id: "diagnostics", label: "Diagnostics" },
] as const;
type TabId = (typeof TABS)[number]["id"];

export default function StrategyDetailPage() {
  const { id = "" } = useParams();
  const [q, setQ] = useSearchParams();
  const tab = (q.get("tab") as TabId) || "live";
  const ov = useOverview();
  const detail = useStrategyDetail(id);
  const info = useMarketStream();
  const now = useNow(1000);
  const summary = ov.data?.strategies.find((s) => s.id === id) ?? null;
  const s = detail.data ?? summary;

  if (!s) {
    return (
      <div className="p-3">
        <Link to="/strategies" className="cc-btn mb-2"><ArrowLeft className="h-3.5 w-3.5" /> Strategien</Link>
        <div className="cc-panel">{detail.error ? <DataNotice kind="error">Strategie „{id}“ nicht abrufbar: {detail.error}</DataNotice> : <DataNotice kind="empty">Lade „{id}“…</DataNotice>}</div>
      </div>
    );
  }
  const st = displayStatus(s);
  const loaded = layerState(s.layers, "loaded"), proc = layerState(s.layers, "atas.process");
  const conn = s.mode === "research" ? "nicht in ATAS (Research)"
    : s.mode === "shadow" ? "kein ATAS (Shadow-Auswertung)"
    : loaded === "yes" && proc === "yes" ? "in ATAS geladen"
    : loaded === "no" ? "nicht geladen"
    : s.stale ? "unbekannt (Telemetrie veraltet)" : "unbekannt";

  return (
    <div className="flex flex-col gap-2 p-2 md:p-3" data-testid="cc-strategy-detail">
      {/* Kopf */}
      <div className="cc-panel px-3 py-2.5">
        <div className="flex flex-wrap items-center gap-2">
          <Link to="/strategies" className="rounded p-1 text-[var(--cc-muted)] hover:text-[var(--fg)]" aria-label="zurück"><ArrowLeft className="h-4 w-4" /></Link>
          <StrategySwatch id={s.id} />
          <h2 className="display text-[17px] text-[var(--fg)]">{s.name}</h2>
          <span className="cc-num text-[11px] text-[var(--cc-muted)]">{fmtVersion(s.version)} · {s.instrument} · {s.origin}</span>
          <Pill tone={s.mode === "shadow" ? "info" : s.mode === "research" ? "muted" : "neutral"} title={MODE_META[s.mode].title}>{MODE_META[s.mode].label}</Pill>
          <Pill tone={st.tone}>{st.label}</Pill>
          <ArmedBadge s={s} />
        </div>
        <div className="mt-2 grid grid-cols-2 gap-x-6 gap-y-2 sm:grid-cols-3 xl:grid-cols-6">
          <Stat k="Verbindung" v={conn} />
          <Stat k="Letzte Entscheidung" v={s.lastDecision ? `${fmtTime(s.lastDecision.marketTimeUtc ?? s.lastDecision.timeUtc)} · ${s.lastDecision.text}` : "–"} />
          <Stat k="Position" v={<PositionInline s={s} />} />
          <Stat k="Trades heute" v={fmtInt(s.tradesToday)} />
          <Stat k="Tages-PnL" v={<span className="flex items-center gap-1.5"><PnlText value={s.dayPnl} />{s.dayPnl != null && <SourceTag source={s.dayPnlSource} />}</span>} />
          <Stat k="Telemetrie" v={<span className={s.stale ? "cc-warn" : ""}>{s.telemetryAgeSeconds == null ? "–" : `${s.stale ? "veraltet seit " : "vor "}${fmtAge(s.telemetryAgeSeconds)}`}</span>} />
        </div>
        <p className="mt-1.5 text-[12px] text-[var(--fg-dim)]">{s.statusText}</p>
      </div>

      {/* Tabs */}
      <nav className="flex gap-0.5 overflow-x-auto border-b border-[var(--cc-line)]" role="tablist">
        {TABS.map((t) => (
          <button key={t.id} role="tab" aria-selected={tab === t.id} onClick={() => { const n = new URLSearchParams(q); n.set("tab", t.id); setQ(n, { replace: true }); }}
            className={cn("-mb-px whitespace-nowrap border-b-2 px-3 py-1.5 text-[12.5px]", tab === t.id ? "border-[var(--cc-accent)] text-[var(--fg)]" : "border-transparent text-[var(--fg-dim)] hover:text-[var(--fg)]")}>
            {t.label}
          </button>
        ))}
      </nav>

      {tab === "live" && (
        <div className="grid grid-cols-1 gap-2 xl:h-[max(600px,calc(100vh-250px))] xl:grid-cols-[minmax(0,1fr)_380px]">
          <LiveChart strategyId={s.id} levels={detail.data?.levels ?? []} decisions={detail.data?.decisions} className="h-[520px] xl:h-auto" />
          <div className="flex min-h-0 flex-col gap-2">
            <PositionCard position={detail.data?.position ?? s.position} price={info.last} />
            <AlgorithmInspector summary={summary} detail={detail} price={info.last} sessionText={sessionText(ov.data)} className="min-h-[360px] flex-1" />
          </div>
        </div>
      )}
      {tab === "logic" && <LogicTab detail={detail.data} />}
      {tab === "trades" && (
        <Panel title={`Trades heute (${detail.data?.trades.length ?? 0})`} actions={<Link to="/performance?sec=journal" className="text-[11.5px] text-[var(--cc-accent)] hover:underline">alle im Journal →</Link>}>
          {detail.data?.trades.length ? <TradeTable trades={detail.data.trades} showStrategy={false} /> : <DataNotice kind="empty">Heute keine Trades gemeldet.</DataNotice>}
        </Panel>
      )}
      {tab === "performance" && <PerfTab id={s.id} />}
      {tab === "risk" && <RiskCard risk={detail.data?.risk} title={`Risiko · ${s.name}`} />}
      {tab === "replay" && <ReplayTab id={s.id} />}
      {tab === "backtests" && <BacktestsTab id={s.id} />}
      {tab === "settings" && (
        <Panel title="Konfiguration (nur Anzeige)" actions={<span className="text-[10.5px] text-[var(--cc-muted)]">Änderungen ausschließlich in ATAS / config/</span>}>
          {detail.data?.config && Object.keys(detail.data.config).length ? (
            <table className="cc-table"><tbody>
              {Object.entries(detail.data.config).map(([k, v]) => (
                <tr key={k}><td className="cc-num w-[260px] text-[var(--fg-dim)]">{k}</td><td className="cc-num text-[var(--fg)]">{typeof v === "object" ? JSON.stringify(v) : String(v)}</td></tr>
              ))}
            </tbody></table>
          ) : <DataNotice kind="empty">Keine Konfiguration gemeldet.</DataNotice>}
        </Panel>
      )}
      {tab === "diagnostics" && (
        <div className="grid grid-cols-1 gap-2 xl:grid-cols-2">
          <Panel title="Technische Schichten">
            <table className="cc-table"><tbody>
              {s.layers.map((l) => (
                <tr key={l.id}>
                  <td className="text-[var(--fg-dim)]">{l.label}</td>
                  <td><Pill tone={l.state === "yes" ? (l.id === "armed" ? "armed" : "ok") : l.state === "no" ? "neutral" : l.state === "n/a" ? "muted" : "warn"}>{l.state === "yes" ? "ja" : l.state === "no" ? "nein" : l.state === "n/a" ? "n/a" : "unbekannt"}</Pill></td>
                  <td className="text-[11px] text-[var(--cc-muted)]">{l.detail ?? ""}</td>
                  <td className="cc-num text-[10.5px] text-[var(--cc-muted)]" title={`Quelle: ${l.source}`}>{l.ageSeconds != null ? fmtAge(l.ageSeconds) : ""}</td>
                </tr>
              ))}
            </tbody></table>
          </Panel>
          <Panel title="Diagnose">
            {detail.data?.diagnostics.length ? (
              <table className="cc-table"><tbody>
                {detail.data.diagnostics.map((x, i) => (
                  <tr key={i}><td className="text-[var(--fg-dim)]">{x.label}</td><td className={cn("cc-num", x.state === "warn" ? "cc-warn" : x.state === "error" ? "cc-down" : "text-[var(--fg)]")}>{x.value}</td></tr>
                ))}
              </tbody></table>
            ) : <DataNotice kind="empty">Keine Diagnosewerte.</DataNotice>}
            <div className="border-t border-[var(--cc-line)] px-3 py-2 text-[11px] text-[var(--cc-muted)]">Detailabfrage: {detail.okAt ? `vor ${fmtAge((now - detail.okAt) / 1000)}` : "noch keine Antwort"}{detail.error ? ` · Fehler: ${detail.error}` : ""}</div>
          </Panel>
        </div>
      )}
    </div>
  );
}

function LogicTab({ detail }: { detail: { logic: { summary: string; pois: string[]; long: string; short: string; invalid: string[]; sizing: string; stop: string; exit: string; limits: string[]; notes: string[] } } | null }) {
  if (!detail?.logic) return <div className="cc-panel"><DataNotice kind="empty">Keine Logikbeschreibung gemeldet.</DataNotice></div>;
  const L = detail.logic;
  const list = (xs: string[]) => (xs.length ? <ul className="space-y-0.5">{xs.map((x, i) => <li key={i}>· {x}</li>)}</ul> : <span className="text-[var(--cc-muted)]">–</span>);
  return (
    <div className="cc-panel px-4 py-3 text-[13px] leading-relaxed text-[var(--fg)]" data-testid="logic-tab">
      <p className="text-[var(--fg-dim)]">{L.summary}</p>
      <div className="mt-3 grid grid-cols-1 gap-x-8 gap-y-3 md:grid-cols-2">
        <Sec t="Points of Interest">{list(L.pois)}</Sec>
        <Sec t="Positionsgröße">{L.sizing}</Sec>
        <Sec t="Long">{L.long}</Sec>
        <Sec t="Short">{L.short}</Sec>
        <Sec t="Stop">{L.stop}</Sec>
        <Sec t="Ausstieg">{L.exit}</Sec>
        <Sec t="Ungültig wenn">{list(L.invalid)}</Sec>
        <Sec t="Limits">{list(L.limits)}</Sec>
      </div>
      {L.notes.length > 0 && <div className="mt-3 border-t border-[var(--cc-line)] pt-2 text-[12px] text-[var(--cc-muted)]">{list(L.notes)}</div>}
      <p className="mt-3 text-[10.5px] text-[var(--cc-muted)]">Text unverändert aus der Strategie-Telemetrie (Feld logic) – das Dashboard ergänzt nichts.</p>
    </div>
  );
}
function Stat({ k, v }: { k: string; v: ReactNode }) {
  return <div className="min-w-0"><div className="cc-label">{k}</div><div className="cc-num truncate text-[12.5px] text-[var(--fg)]">{v}</div></div>;
}
function Sec({ t, children }: { t: string; children: ReactNode }) {
  return <div><div className="cc-title mb-0.5">{t}</div><div className="text-[12.5px]">{children}</div></div>;
}

function usePerfGroup(id: string): { group: PerfGroup | null; error: string | null; loaded: boolean } {
  const cmp = useCompare();
  const group = useMemo(() => {
    const all = cmp.data?.strategies ?? [];
    const i = all.findIndex((x) => x.id === id);
    if (i < 0) return null;
    const s = all[i];
    return { ...s, index: i, metrics: computeMetrics(s.trades) };
  }, [cmp.data, id]);
  return { group, error: cmp.error, loaded: !!cmp.data };
}

function PerfTab({ id }: { id: string }) {
  const { group, error, loaded } = usePerfGroup(id);
  if (!group) return <div className="cc-panel">{error ? <DataNotice kind={/^404\b/.test(error) ? "empty" : "error"}>{/^404\b/.test(error) ? "Performance-Historie: /api/cc/compare wird vom Backend nicht angeboten (HTTP 404). Keine Ersatzwerte." : `Performance-Historie nicht abrufbar: ${error}`}</DataNotice> : <DataNotice kind="empty">{loaded ? "Für diese Strategie liefert /api/cc/compare keine Trades." : "Lade…"}</DataNotice>}</div>;
  return (
    <div className="flex flex-col gap-2">
      <Panel title="Kennzahlen" actions={<Link to="/performance" className="text-[11.5px] text-[var(--cc-accent)] hover:underline">Vergleich aller Strategien →</Link>}><MetricsCompare groups={[group]} /></Panel>
      <div className="grid grid-cols-1 gap-2 xl:grid-cols-2">
        <Panel title="Equity"><EquityCompare groups={[group]} mode="equity" /></Panel>
        <Panel title="Drawdown"><EquityCompare groups={[group]} mode="drawdown" /></Panel>
        <Panel title="Tageskalender"><DayCalendar group={group} /></Panel>
        <Panel title="Wochentag × Stunde"><HourHeatmap trades={group.trades} /></Panel>
      </div>
      <Panel title="R-Verteilung"><RDistChart groups={[group]} /></Panel>
    </div>
  );
}

function ReplayTab({ id }: { id: string }) {
  const { group } = usePerfGroup(id);
  const detail = useStrategyDetail(id);
  const trades = [...(detail.data?.trades ?? []), ...(group?.trades ?? [])].slice(0, 40);
  return (
    <Panel title="Replay" actions={<Link to="/backtesting?view=replay" className="text-[11.5px] text-[var(--cc-accent)] hover:underline">Replay-Ansicht öffnen →</Link>}>
      <p className="px-3 pt-2 text-[12px] text-[var(--fg-dim)]">Synchronisiertes Replay läuft in der bestehenden Replay-Ansicht (Backtesting → Replay). Je Trade:</p>
      {trades.length ? (
        <ul className="divide-y divide-[var(--cc-line)] px-3 py-1">
          {trades.map((t) => (
            <li key={t.id} className="flex items-center gap-3 py-1.5 text-[12px]">
              <span className="cc-num w-20 text-[var(--fg-dim)]">{fmtDay(t.day)}</span>
              <span className={t.side === "Long" ? "cc-up" : "cc-down"}>{t.side}</span>
              <SourceTag source={t.source} />
              <PnlText value={t.net ?? null} />
              <Link to={replayHref(t)} className="ml-auto inline-flex items-center gap-1 text-[var(--cc-accent)] hover:underline"><PlayCircle className="h-3.5 w-3.5" /> Replay</Link>
              {t.dataKind === "m1" && <span className="text-[10.5px] text-[var(--cc-warn)]">nur Minutendaten</span>}
            </li>
          ))}
        </ul>
      ) : <DataNotice kind="empty">Keine Trades mit Replay-Bezug.</DataNotice>}
    </Panel>
  );
}

function BacktestsTab({ id }: { id: string }) {
  const { group } = usePerfGroup(id);
  return (
    <Panel title="Backtests">
      <div className="space-y-2 px-3 py-2.5 text-[12.5px] text-[var(--fg-dim)]">
        {group?.source === "backtest" ? <p>Vergleichsstichprobe: <span className="text-[var(--fg)]">{group.note}</span> ({group.trades.length} Trades, {group.days.length} Tage).</p> : <p>Für diese Strategie liefert die Vergleichsschnittstelle keine Backtest-Stichprobe{group ? ` (Quelle: ${group.source})` : ""}.</p>}
        <p>Gespeicherte Backtest-Läufe, Holdout und Robustheit: <Link to="/backtesting?view=results" className="text-[var(--cc-accent)] hover:underline">Backtesting → Ergebnisse</Link>. PULSE-Studien: <Link to="/forschung" className="text-[var(--cc-accent)] hover:underline">Forschung</Link>.</p>
      </div>
    </Panel>
  );
}
