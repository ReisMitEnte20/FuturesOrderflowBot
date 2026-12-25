// Kommandozentrale – Algorithm Inspector: was die gewählte Strategie gerade sieht, worauf sie wartet und warum.
// Funktioniert vollständig ohne KI. „X von Y Pflichtbedingungen erfüllt“ ist eine Zählung, keine Wahrscheinlichkeit.
import type { ReactNode } from "react";
import { Link } from "react-router";
import { ArrowRight, CircleHelp, ExternalLink } from "lucide-react";
import type { Condition, StrategyDetail, StrategySummary } from "@/lib/ccApi";
import { armedDisplay, conditionMeta, displayStatus, effectiveCondition, layerState, MODE_META, requiredSummary, summaryText } from "@/lib/cc/status";
import { distanceTicks, isNear } from "@/lib/cc/levels";
import { fmtAge, isStaleAge } from "@/lib/cc/stale";
import { fmtInt, fmtPrice, fmtTicks, fmtTime, fmtUsd, fmtVersion } from "@/lib/cc/format";
import type { Remote } from "@/lib/cc/store";
import { LEVEL_COLORS } from "./levelsPrimitive";
import { DataNotice, FlashOnChange, Pill, StrategySwatch, useNow } from "./ui";
import { cn } from "@/lib/utils";

export function ArmedBadge({ s }: { s: Pick<StrategySummary, "mode" | "stale" | "orderCapable" | "layers"> }) {
  const a = armedDisplay(s);
  if (a === "scharf") return <Pill tone="armed" title="Diese Strategie darf JETZT Simulator-Orders senden (Freigabe in ATAS)">● SCHARF · SIM</Pill>;
  if (a === "unbekannt") return <Pill tone="warn" title="Telemetrie veraltet oder unbekannt – Scharf-Zustand nicht feststellbar">Scharf: unbekannt</Pill>;
  return <Pill tone="muted" title="Sendet keine Orders">nicht scharf</Pill>;
}

export function AlgorithmInspector({ summary, detail, price, sessionText, className, popout }: {
  summary: StrategySummary | null;
  detail: Remote<StrategyDetail>;
  price: number | null;
  sessionText?: string;
  className?: string;
  popout?: boolean;
}) {
  const now = useNow(1000);
  const d = detail.data;
  const s = d ?? summary;
  if (!s) {
    return (
      <section className={cn("cc-panel", className)}>
        <header className="cc-head"><h2 className="cc-title">Algorithm Inspector</h2></header>
        {detail.error ? <DataNotice kind="error">Strategie-Details nicht abrufbar: {detail.error}</DataNotice> : <DataNotice kind="empty">Keine Strategie gewählt oder keine Daten vom Backend.</DataNotice>}
      </section>
    );
  }
  const st = displayStatus(s);
  const conds = (d?.conditions ?? []).map((c) => effectiveCondition(c, s.stale, now));
  const shownConds = conds.map((c) => ({ ...c, state: c.shownState }));
  const req = d ? requiredSummary(shownConds) : null;
  const viaShadow = conds.filter((c) => c.viaShadow).length;
  const fetchAge = detail.okAt ? (now - detail.okAt) / 1000 : null;
  const fetchStale = isStaleAge(fetchAge);
  const decisionLevels = (d?.levels ?? []).filter((l) => l.category === "decision" && !l.toUtc);
  const sessionAllows = layerState(s.layers, "session.allows"), riskAllows = layerState(s.layers, "risk.allows");
  const tradeOk = s.mode === "research" ? null : sessionAllows === "yes" && riskAllows === "yes" && !s.stale;

  return (
    <section className={cn("cc-panel flex min-h-0 flex-col", className)} data-testid="inspector">
      <header className="cc-head">
        <h2 className="cc-title">Algorithm Inspector</h2>
        <div className="ml-auto flex items-center gap-1.5">
          {!popout && (
            <Link className="cc-btn !h-6 !px-2" to={`/live?popout=inspector&s=${encodeURIComponent(s.id)}`} target="_blank" title="Inspector in eigenem Fenster"><ExternalLink className="h-3.5 w-3.5" /></Link>
          )}
        </div>
      </header>
      <div className="min-h-0 flex-1 overflow-y-auto">
        {/* Kopf: Strategie, Modus, Status, Scharf */}
        <div className="border-b border-[var(--cc-line)] px-3 py-2.5">
          <div className="flex items-center gap-2">
            <StrategySwatch id={s.id} />
            <Link to={`/strategies/${encodeURIComponent(s.id)}`} className="truncate text-[13.5px] font-semibold text-[var(--fg)] hover:text-[var(--cc-accent)]">{s.name}</Link>
          </div>
          <div className="mt-0.5 truncate pl-[14px] cc-num text-[10.5px] text-[var(--cc-muted)]" title={`${fmtVersion(s.version)} · ${s.origin}`}>{fmtVersion(s.version)}</div>
          <div className="mt-1.5 flex flex-wrap items-center gap-1.5">
            <Pill tone={s.mode === "atas-sim" ? "neutral" : s.mode === "shadow" ? "info" : "muted"} title={MODE_META[s.mode].title}>{MODE_META[s.mode].short}</Pill>
            <FlashOnChange signal={s.status} className="rounded"><Pill tone={st.tone}>{st.label}</Pill></FlashOnChange>
            <ArmedBadge s={s} />
          </div>
          <p className="mt-1.5 text-[12px] leading-snug text-[var(--fg-dim)]">{s.statusText}</p>
        </div>

        {(s.stale || fetchStale) && s.mode !== "research" && (
          <DataNotice kind="stale" className="border-b border-[var(--cc-line)]">
            {s.stale ? `Telemetrie veraltet (${fmtAge(s.telemetryAgeSeconds)}) – angezeigte Zustände sind nicht aktuell.` : `Detailabfrage ${detail.okAt ? `veraltet seit ${fmtAge(fetchAge)}` : "noch ohne Antwort"}${detail.error ? ` (${detail.error})` : ""}.`}
          </DataNotice>
        )}

        {/* Lage */}
        <div className="grid grid-cols-2 gap-x-4 gap-y-1 border-b border-[var(--cc-line)] px-3 py-2 text-[12px]">
          <Cell k="Marktpreis" v={<span className="cc-num text-[13px] text-[var(--fg)]">{fmtPrice(price)}</span>} />
          <Cell k="Handelsfreigabe" v={tradeOk == null ? <span className="text-[var(--cc-muted)]">nicht relevant</span> : tradeOk ? <span className="cc-up">erteilt</span> : <span className="cc-warn">gesperrt</span>} title={`Session: ${sessionAllows} · Risiko: ${riskAllows}`} />
          <Cell k="Session" v={sessionText ?? "–"} className="col-span-2" />
          <Cell k="Letzte Entscheidung" v={s.lastDecision ? <span title={s.lastDecision.text}>{fmtTime(s.lastDecision.marketTimeUtc ?? s.lastDecision.timeUtc)} · {s.lastDecision.text}</span> : "–"} className="col-span-2" />
        </div>

        {/* Relevante Level */}
        {decisionLevels.length > 0 && (
          <div className="border-b border-[var(--cc-line)] px-3 py-2">
            <div className="cc-label mb-1">Relevante Level</div>
            {decisionLevels.map((l) => {
              const dist = price != null ? distanceTicks(l, price) : null;
              const near = isNear(l, price, 8);
              return (
                <div key={l.id} className={cn("flex items-center gap-2 rounded px-1 py-[2px] text-[12px]", near && "bg-[rgba(47,211,198,0.07)]")}>
                  <span className="inline-block h-[2px] w-3 flex-shrink-0" style={{ background: LEVEL_COLORS[l.kind] }} />
                  <span className="truncate text-[var(--fg-dim)]">{l.label}</span>
                  <span className="cc-num ml-auto text-[var(--fg)]">{l.upper != null && l.lower != null ? `${fmtPrice(l.lower)}–${fmtPrice(l.upper)}` : fmtPrice(l.price)}</span>
                  <span className={cn("cc-num w-14 text-right", near ? "text-[var(--cc-accent)]" : "text-[var(--cc-muted)]")} title="Abstand Marktpreis → Level in Ticks">{dist === 0 ? "in Zone" : fmtTicks(dist)}</span>
                </div>
              );
            })}
          </div>
        )}

        {/* Handelsplan – nur Werte, die der Strategiekern liefert */}
        {d && s.mode !== "research" && <TradePlan detail={d} />}

        {/* Bedingungen */}
        <div className="px-3 py-2">
          <div className="flex items-center gap-2">
            <span className="cc-label">Bedingungen</span>
            <span className={cn("ml-auto text-[12px]", s.stale ? "text-[var(--cc-warn)]" : "text-[var(--fg)]")} data-testid="cond-summary">{req ? req.text : summaryText(s.conditionsSummary)}{s.stale && s.mode !== "research" ? (viaShadow > 0 ? " (nur Shadow-Auswertung aktuell)" : " (Stand veraltet)") : ""}</span>
          </div>
          {req && req.total > 0 && <RequiredBar conds={shownConds} />}
          {!d && !detail.error && <DataNotice kind="empty" className="px-0">Lade Bedingungen…</DataNotice>}
          {d && conds.length === 0 && <DataNotice kind="empty" className="px-0">Die Strategie meldet keine Bedingungen.</DataNotice>}
          <ul className="mt-1.5 space-y-[1px]">
            {conds.map((c) => <ConditionRow key={c.id} c={c} shown={c.shownState} viaShadow={c.viaShadow} telemetryStale={s.stale} />)}
          </ul>
        </div>

        {/* Nächster Schritt / Warum kein Einstieg */}
        {(d?.nextStep || d?.whyNoEntry) && (
          <div className="space-y-2 border-t border-[var(--cc-line)] px-3 py-2.5">
            {d?.nextStep && (
              <div>
                <div className="cc-label flex items-center gap-1"><ArrowRight className="h-3 w-3" /> Nächste Bedingung</div>
                <p className="mt-0.5 text-[12.5px] leading-snug text-[var(--fg)]">{d.nextStep}</p>
              </div>
            )}
            {d?.whyNoEntry && (
              <div>
                <div className="cc-label flex items-center gap-1"><CircleHelp className="h-3 w-3" /> Warum kein Einstieg?</div>
                <p className="mt-0.5 text-[12.5px] leading-snug text-[var(--cc-warn)]">{d.whyNoEntry}</p>
              </div>
            )}
          </div>
        )}
      </div>
    </section>
  );
}

/**
 * Handelsplan: Einstieg/Kontrakte/Stop/Ziel. Bei offener Position die echten Werte, sonst nur die vom Kern
 * gemeldeten Trigger. Kontraktzahl und Stop entstehen erst mit dem Signal – dann steht hier „erst beim Signal“.
 */
function TradePlan({ detail }: { detail: StrategyDetail }) {
  const pos = detail.position;
  const lv = detail.levels.filter((l) => l.category === "decision");
  const triggers = lv.filter((l) => l.kind === "trigger" && l.price != null);
  const invalid = lv.filter((l) => l.kind === "invalidation" && l.price != null);
  const r = detail.risk;
  const cap = r ? [r.maxQty != null ? `max. ${fmtInt(r.maxQty)} Kontrakte` : null, r.riskPerTrade != null ? `Risiko ≤ ${fmtUsd(r.riskPerTrade)}` : null].filter(Boolean).join(" · ") : "";
  const row = (k: string, v: ReactNode, tone?: string) => (
    <div className="flex items-baseline gap-2 text-[12px]">
      <span className="w-[86px] flex-shrink-0 text-[var(--cc-muted)]">{k}</span>
      <span className={cn("min-w-0 cc-num", tone ?? "text-[var(--fg)]")}>{v}</span>
    </div>
  );
  return (
    <div className="space-y-[3px] border-b border-[var(--cc-line)] px-3 py-2" data-testid="trade-plan">
      <div className="cc-label mb-1">Handelsplan {pos ? "(offene Position)" : "(kein Signal)"}</div>
      {pos ? (
        <>
          {row("Einstieg", `${pos.side} ${fmtPrice(pos.avg)}`)}
          {row("Kontrakte", fmtInt(pos.qty))}
          {row("Stop", fmtPrice(pos.stop), "cc-down")}
          {row("Ziel", fmtPrice(pos.target), "cc-up")}
        </>
      ) : (
        <>
          {row("Einstieg", triggers.length ? triggers.map((t) => `${t.label} ${fmtPrice(t.price)}`).join(" · ") : <span className="text-[var(--cc-muted)]">kein aktiver Trigger</span>)}
          {invalid.length > 0 && row("Verworfen", invalid.map((t) => `${t.label} ${fmtPrice(t.price)}`).join(" · "), "text-[var(--cc-warn)]")}
          {row("Kontrakte", <span className="text-[var(--cc-muted)]">erst beim Signal berechenbar{cap ? ` (${cap})` : ""}</span>)}
          {row("Stop / Ziel", <span className="text-[var(--cc-muted)]">erst beim Signal (Regel siehe Tab „Logic“)</span>)}
        </>
      )}
      {r?.lossBudgetLeft != null && row("Verlustbudget", `${fmtUsd(r.lossBudgetLeft)} übrig`, r.lossBudgetLeft <= 0 ? "cc-down" : undefined)}
    </div>
  );
}

function Cell({ k, v, title, className }: { k: string; v: ReactNode; title?: string; className?: string }) {
  return (
    <div className={cn("min-w-0", className)} title={title}>
      <div className="cc-label">{k}</div>
      <div className="truncate text-[12px] text-[var(--fg)]">{v}</div>
    </div>
  );
}

/** Ein Segment je Pflichtbedingung, gefärbt nach Zustand – zeigt Zustände, keinen Prozentwert. */
function RequiredBar({ conds }: { conds: Condition[] }) {
  const req = conds.filter((c) => c.required && c.state !== "NOT_APPLICABLE");
  return (
    <div className="mt-1.5 flex gap-[3px]" aria-hidden>
      {req.map((c) => {
        const m = conditionMeta(c.state);
        const bg = m.tone === "ok" ? "var(--cc-up)" : m.tone === "warn" ? "var(--cc-warn)" : m.tone === "error" ? "var(--cc-down)" : "var(--cc-line-2)";
        return <span key={c.id} className="h-[5px] flex-1 rounded-[1px]" style={{ background: bg, opacity: m.tone === "muted" ? 0.6 : 0.9 }} title={`${c.name}: ${m.label}`} />;
      })}
    </div>
  );
}

function ConditionRow({ c, shown, viaShadow, telemetryStale }: { c: Condition; shown: Condition["state"]; viaShadow: boolean; telemetryStale: boolean }) {
  const m = conditionMeta(shown);
  const stale = telemetryStale && !viaShadow;
  const color = m.tone === "ok" ? "var(--cc-up)" : m.tone === "warn" ? "var(--cc-warn)" : m.tone === "error" ? "var(--cc-down)" : "var(--cc-muted)";
  const tip = [`Zustand: ${m.label}${stale ? " (Telemetrie veraltet)" : ""}`, `Quelle: ${c.source}`, c.timeUtc ? `Zeit: ${fmtTime(c.timeUtc)}` : null, c.reason ? `Grund: ${c.reason}` : null, c.next ? `Nächster Schritt: ${c.next}` : null].filter(Boolean).join("\n");
  return (
    <li>
      <FlashOnChange signal={shown} className="rounded">
        <div className="flex items-start gap-2 rounded px-1 py-[4px] text-[12px]" title={tip} data-state={shown}>
          <span className="cc-num mt-[1px] w-3.5 flex-shrink-0 text-center font-bold" style={{ color }} aria-label={m.label}>{m.symbol}</span>
          <div className="min-w-0 flex-1">
            <div className={cn("leading-snug", c.state === "NOT_APPLICABLE" ? "text-[var(--cc-muted)]" : "text-[var(--fg)]")}>
              {c.name}
              {!c.required && <span className="ml-1.5 text-[10px] text-[var(--cc-muted)]">optional</span>}
              {viaShadow && <span className="ml-1.5 text-[10px] text-[var(--cc-info)]" title="Vom Backend selbst aus Recorder-Ticks berechnet (Shadow), nicht von ATAS gemeldet">Shadow</span>}
            </div>
            {(c.actual != null || c.expected != null) && (
              <div className="cc-num mt-[1px] text-[10.5px] text-[var(--cc-muted)]">
                ist <span className="text-[var(--fg-dim)]">{c.actual ?? "–"}</span>
                {c.expected != null && <> · soll {c.op && !String(c.expected).trimStart().startsWith(c.op) ? `${c.op} ` : ""}<span className="text-[var(--fg-dim)]">{c.expected}</span></>}
              </div>
            )}
            {c.reason && c.state !== "PASSED" && c.reason.trim() !== String(c.actual ?? "").trim() && <div className="mt-[1px] text-[10.5px] text-[var(--cc-muted)]">{c.reason}</div>}
          </div>
          <span className="text-[10px] whitespace-nowrap" style={{ color }}>{m.label}</span>
        </div>
      </FlashOnChange>
    </li>
  );
}
