// Paper-Modus im Menüpunkt „Live“: Paper starten/stoppen, aktueller Grund direkt über dem Chart, offene Position, Journal mit
// „Im Replay öffnen“. Paper = ausschließlich lokale simulierte Fills (bestehende Backtest-Engine); KEINE Order-/Broker-/Flatten-Knöpfe.
import { useEffect, useMemo, useRef, useState } from "react";
import { useNavigate } from "react-router";
import { cn } from "@/lib/utils";
import { TickReplayChart, type ReplayMarker } from "@/components/research/TickReplayChart";
import { candlesToSlots } from "@/lib/marketdataApi";
import {
  paperApi, isActive, slotOf, lineColor, usd, px, berlin, VARIANT_LABEL,
  type PaperStatus, type PaperVariant,
} from "@/lib/paperApi";

const TONE: Record<string, string> = {
  neutral: "border-[var(--line-2)] text-[var(--fg)]",
  wait: "border-[var(--cyan)]/50 text-[var(--fg)]",
  active: "border-emerald-400/70 text-emerald-100",
  warn: "border-amber-400/70 text-amber-100",
  error: "border-rose-500/70 text-rose-100",
};

export function PaperPanel() {
  const [s, setS] = useState<PaperStatus | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [variant, setVariant] = useState<PaperVariant>("basis");
  const navigate = useNavigate();
  const alive = useRef(true);

  useEffect(() => {
    alive.current = true;
    let t: ReturnType<typeof setTimeout> | undefined;
    const tick = async () => {
      try { const st = await paperApi.state(); if (alive.current) { setS(st); setErr(null); } }
      catch (e) { if (alive.current) setErr(`Backend nicht erreichbar: ${(e as Error).message}`); }
      if (alive.current) t = setTimeout(tick, 700);
    };
    tick();
    return () => { alive.current = false; if (t) clearTimeout(t); };
  }, []);

  const active = isActive(s);
  const start = async () => { setBusy(true); try { setS(await paperApi.start(variant)); setErr(null); } catch (e) { setErr((e as Error).message); } finally { setBusy(false); } };
  const stop = async () => { setBusy(true); try { setS(await paperApi.stop()); setErr(null); } catch (e) { setErr((e as Error).message); } finally { setBusy(false); } };

  const candles = s?.candles ?? [];
  const slots = useMemo(() => candlesToSlots(candles as never, "Europe/Berlin"), [candles]);
  const markers: ReplayMarker[] = useMemo(() => (s?.markers ?? []).flatMap((m) => {
    const slot = slotOf(candles, m.timeUtc);
    return slot == null ? [] : [{ kind: m.kind, slot, price: m.price, side: m.side, label: m.label }];
  }), [s?.markers, candles]);
  const levels = (s?.lines ?? []).map((l) => ({ price: l.price, label: l.label, color: lineColor(l.kind), dashed: l.kind === "level" || l.kind === "trigger" }));
  const pos = s?.position ?? null;

  return (
    <section className="space-y-2 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] p-3" data-testid="paper-panel" data-phase={s?.phase ?? "loading"}>
      {/* Bedienung */}
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-[13px] font-semibold text-[var(--fg)]">Paper</span>
        <span className="text-[11px] text-[var(--fg-faint)]">Gescheiterter Ausbruch mit Delta-Bestätigung · 5m Level · 1m Bestätigung · 4RxV Einstieg</span>
        <div className="ml-auto flex items-center gap-2">
          <div className="flex rounded-md border border-[var(--line-2)] p-0.5" role="radiogroup" aria-label="Variante">
            {(["basis", "filter"] as PaperVariant[]).map((v) => (
              <button key={v} role="radio" aria-checked={variant === v} disabled={active} data-testid={`paper-variant-${v}`} onClick={() => setVariant(v)}
                className={cn("h-[26px] rounded px-3 text-[12px] disabled:opacity-50", variant === v ? "bg-[var(--line-2)] font-semibold text-[var(--fg)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>
                {VARIANT_LABEL[v]}
              </button>
            ))}
          </div>
          <button onClick={start} disabled={busy || active} data-testid="paper-start"
            className="h-8 rounded-md bg-grad-brand px-4 text-[13px] font-semibold text-[var(--bg)] disabled:opacity-40">Paper starten</button>
          <button onClick={stop} disabled={busy || !active || s?.phase === "stopping"} data-testid="paper-stop"
            className="h-8 rounded-md border border-[var(--line-2)] px-4 text-[13px] text-[var(--fg)] disabled:opacity-40">Paper stoppen</button>
        </div>
      </div>

      {/* Der eine Satz: was der Bot gerade tut */}
      <div className={cn("rounded-md border-l-4 border bg-[var(--bg)]/40 px-3 py-2 text-[14px] leading-snug", TONE[s?.tone ?? "neutral"])} data-testid="paper-reason" aria-live="polite">
        {err ?? s?.reason ?? "Lade Paper-Zustand …"}
      </div>

      {/* Zustandszeile */}
      {s && <div className="flex flex-wrap gap-x-4 gap-y-1 text-[11.5px] text-[var(--fg-dim)]" data-testid="paper-facts">
        <span>Zustand <b className="text-[var(--fg)]">{PHASE[s.phase] ?? s.phase}</b>{s.variant ? ` · ${s.variant}` : ""}</span>
        <span>Feed <b className={cn(s.feed.state === "ok" ? "text-emerald-300" : s.feed.state === "catchup" ? "text-[var(--cyan)]" : "text-amber-300")}>{s.feed.text}</b></span>
        {s.sessionText && <span>Session <b className="text-[var(--fg)]">{s.sessionText}</b>{s.rangeScale ? ` · 4RxV Scale ${s.rangeScale}` : ""}</span>}
        {s.marketTimeUtc && <span>Marktzeit {berlin(s.marketTimeUtc)} · {px(s.lastPrice)}</span>}
        {s.runId && <span>Konto {usd(s.balance - s.startBalance).replace(" USD", "")} USD · {s.tradesClosed} Trades</span>}
        <span>Neue Einstiege <b className={s.entriesAllowed ? "text-emerald-300" : "text-amber-300"}>{s.entriesAllowed ? "möglich" : "gesperrt"}</b></span>
      </div>}

      {/* Offene Position */}
      {pos && <div className="grid grid-cols-2 gap-2 rounded-md border border-emerald-400/40 bg-emerald-500/5 p-2 text-[12.5px] sm:grid-cols-6" data-testid="paper-position">
        <Fact k="Richtung" v={`${pos.side} ${pos.quantity}`} />
        <Fact k="Einstieg" v={`${px(pos.entryPrice)} · ${berlin(pos.entryTimeUtc)}`} />
        <Fact k="Stop" v={px(pos.stop)} tone="text-rose-300" />
        <Fact k="Ziel" v={px(pos.target)} tone="text-emerald-300" />
        <Fact k="Letzter Preis" v={px(pos.lastPrice)} />
        <Fact k="Paper-PnL" v={`${usd(pos.unrealizedGross)} brutto · ${usd(pos.unrealizedNetEstimate)} netto`} tone={pos.unrealizedGross >= 0 ? "text-emerald-300" : "text-rose-300"} />
      </div>}

      {/* Chart: 1m-Kerzen des Paper-Laufs (gleiche Builder wie Backtest), Level/Trigger/Stop/Ziel, Signal/Einstieg/Ausstieg */}
      {s?.runId && (slots.length > 0
        ? <TickReplayChart slots={slots} currentSlot={slots.length - 1} lastPrice={s.lastPrice} follow markers={markers} levels={levels} height={380} />
        : <div className="flex h-[120px] items-center justify-center text-[12px] text-[var(--fg-dim)]" data-testid="paper-no-candles">noch keine Kerze – es wurde noch kein Live-Trade verarbeitet (nichts wird erfunden)</div>)}

      {/* Journal */}
      {s?.runId && <div data-testid="paper-journal">
        <div className="mb-1 text-[12px] font-semibold text-[var(--fg)]">Journal · abgeschlossene Paper-Trades</div>
        {s.journal.length === 0 ? <div className="text-[12px] text-[var(--fg-dim)]">Noch kein abgeschlossener Trade.</div> : (
          <table className="w-full text-[12px]">
            <thead className="text-left text-[var(--fg-faint)]"><tr>
              <th className="py-1">#</th><th>Richtung</th><th>Signal</th><th>Einstieg</th><th>Stop / Ziel</th><th>Ausstieg</th><th className="text-right">Netto</th><th />
            </tr></thead>
            <tbody>{s.journal.slice().reverse().map((j) => (
              <tr key={j.index} className="border-t border-[var(--line-2)]" data-testid="paper-journal-row">
                <td className="py-1">{j.index}{j.candidateId ? <span className="text-[var(--fg-faint)]"> · K{j.candidateId}</span> : null}</td>
                <td>{j.side}</td>
                <td>{berlin(j.signalTimeUtc)}</td>
                <td>{px(j.entryPrice)} · {berlin(j.entryTimeUtc)}</td>
                <td>{px(j.stop)} / {px(j.target)}</td>
                <td>{j.exitKind} {px(j.exitPrice)} · {berlin(j.exitTimeUtc)}</td>
                <td className={cn("text-right font-semibold", j.netPnL >= 0 ? "text-emerald-300" : "text-rose-300")}>{usd(j.netPnL)}</td>
                <td className="pl-2 text-right">
                  {j.replayUrl
                    ? <button onClick={() => navigate(j.replayUrl!)} data-testid="paper-open-replay" title={j.replayNote}
                        className="h-7 rounded-md border border-[var(--cyan)] px-2 text-[11.5px] font-semibold text-[var(--cyan)]">Im Replay öffnen</button>
                    : <span className="text-[11px] text-[var(--fg-faint)]" title={j.replayNote}>{j.reproduced === false ? "Replay weicht ab" : "Replay wird vorbereitet …"}</span>}
                </td>
              </tr>))}
            </tbody>
          </table>)}
      </div>}

      {/* Letzte Kandidaten und Vorfälle (Entscheidungen werden vollständig in decisions.ndjson gespeichert) */}
      {s?.runId && (s.candidates.length > 0 || s.incidents.length > 0) && <details className="text-[11.5px] text-[var(--fg-dim)]">
        <summary className="cursor-pointer select-none">Kandidaten seit Paper-Start ({s.candidates.length}) · Vorfälle ({s.incidents.length}) · {s.decisions} gespeicherte Entscheidungen</summary>
        <ul className="mt-1 space-y-0.5">
          {s.candidates.map((c) => <li key={c.id}>K{c.id} {c.direction} · Ausbruch {berlin(c.breakTimeUtc)} am Level {px(c.level)} · <b className="text-[var(--fg)]">{c.stage}</b>{c.result ? ` – ${c.result}` : ""}</li>)}
          {s.incidents.map((x, i) => <li key={`i${i}`} className="text-amber-200/80">{x}</li>)}
        </ul>
      </details>}

      <div className="text-[10.5px] text-[var(--fg-faint)]">{s?.safety ?? "Paper: nur lokale simulierte Fills, kein Broker."}{s?.runId ? ` · Lauf ${s.runId}` : ""}</div>
    </section>
  );
}

const PHASE: Record<string, string> = { idle: "bereit", catchup: "Vorlauf", running: "läuft", stopping: "stoppt", stopped: "gestoppt", error: "Fehler" };

function Fact({ k, v, tone }: { k: string; v: string; tone?: string }) {
  return <div><div className="text-[10.5px] uppercase tracking-wide text-[var(--fg-faint)]">{k}</div><div className={cn("font-semibold text-[var(--fg)]", tone)}>{v}</div></div>;
}
