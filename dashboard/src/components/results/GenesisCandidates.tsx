// GENESIS-Kandidaten an mehreren Orten: Karte „Bester Forschungskandidat“ (Cockpit, Forschung, Ergebnisse) und die Übersicht aller
// Ledger-Varianten im Ergebnisse-Hub. Ehrlich beschriftet: Forschung auf historischen Daten, kein Live-/Paper-Ergebnis.
// C02 ist nach dem unabhängigen Test C02X geschlossen; der nächstbeste ist nur ein DEV-Nahkandidat (nicht bestätigt).
import { useMemo, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";
import { FlaskConical } from "lucide-react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { GEN_SLUG_RE, VERDICT_LABEL, candidateTone, monthYear, replayHref, reportHref, sortItems, type LedgerIndex, type LedgerItem } from "@/lib/genesisLedger";
import { GenesisReport, useLedgerIndex } from "./GenesisReport";

const TONE_CLS = { good: "border-[var(--cc-up)] text-[var(--cc-up)]", warn: "border-[var(--cc-warn)] text-[var(--cc-warn)]", bad: "border-[var(--cc-down)] text-[var(--cc-down)]", idle: "border-[var(--cc-line)] text-[var(--cc-muted)]" };

function Line({ it, label }: { it: LedgerItem; label: string }) {
  return (
    <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5 border-t border-[var(--cc-line)] pt-1.5">
      <div className="min-w-0">
        <div className="cc-label">{label}</div>
        <Link to={reportHref(it.slug)} className="text-[12.5px] font-medium text-[var(--fg)] hover:underline" data-testid={`cand-link-${it.slug}`}>{it.study} · {it.variant}</Link>
        <div className="truncate text-[11px] text-[var(--fg-dim)]" title={it.title}>{it.title}</div>
      </div>
      <div className="cc-num text-right text-[11.5px]">
        <div className={it.net >= 0 ? "text-[var(--cc-up)]" : "text-[var(--cc-down)]"}>{money(it.net, 0)}</div>
        <div className="text-[var(--fg-dim)]">{it.trades} Trades · PF {num(it.pf, 2)} · {it.block} {monthYear(it.from)}–{monthYear(it.to)}</div>
      </div>
    </div>
  );
}

/** Karte „Bester Forschungskandidat“. compact = Cockpit (eine Zeile pro Eintrag, ohne Erklärtext). */
export function CandidateCard({ idx, err, compact = false }: { idx: LedgerIndex | null; err?: string | null; compact?: boolean }) {
  const c = idx?.candidate ?? null;
  const tone = candidateTone(c);
  return (
    <section className="cc-panel px-3 py-2.5" data-testid="genesis-candidate">
      <div className="flex flex-wrap items-center gap-2">
        <FlaskConical className="h-4 w-4 text-[var(--cc-accent)]" strokeWidth={1.75} />
        <span className="cc-title">Bester Forschungskandidat</span>
        <span className="cc-pill cc-tone-info">Forschung · historische Daten · kein Live-/Paper-Ergebnis</span>
      </div>
      {!c ? (
        <p className="mt-1.5 text-[12px] text-[var(--fg-dim)]">{err ? `Forschungs-Ledger nicht erreichbar: ${err}` : idx && !idx.configured ? "Forschungs-Ledger nicht gefunden (lokal mit export_ledger.py erzeugen)." : idx ? "Kein Kandidat im Ledger." : "Lade …"}</p>
      ) : (
        <div className="mt-1.5 space-y-1.5">
          <div className={cn("rounded border px-2 py-1 text-[12.5px] font-semibold", TONE_CLS[tone])} data-testid="cand-status">{c.statusText}</div>
          <Line it={c.dev} label="Kandidat (DEV, Entwicklungsdaten)" />
          {c.oos && <Line it={c.oos} label={`Unabhängiger Test · ${VERDICT_LABEL[c.oos.verdict]}`} />}
          {c.next && <Line it={c.next} label={`${c.next.label} · Gate ${VERDICT_LABEL[c.next.verdict]}`} />}
          {!compact && <p className="text-[11px] text-[var(--fg-dim)]">Netto je Zeitraum, 1 MNQ-Kontrakt, nach Gebühren + 1 Tick Slippage je Seite. Ein Kandidat gilt erst nach bestandenem unabhängigem Test als bestätigt.</p>}
        </div>
      )}
    </section>
  );
}

/** Karte mit eigenem Laden (Cockpit). */
export function CandidateCardLoader({ compact }: { compact?: boolean }) {
  const { idx, err } = useLedgerIndex();
  return <CandidateCard idx={idx} err={err} compact={compact} />;
}

/** Ergebnisse-Hub → „Forschung (Kandidaten)“: alle Ledger-Varianten; Auswahl öffnet den vollständigen Bericht direkt hier. */
export function ResearchResults() {
  const { idx, err } = useLedgerIndex();
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const [sortNet, setSortNet] = useState(false);
  const gv = params.get("gv");
  const sel = gv && GEN_SLUG_RE.test(gv) ? gv : null;
  const items = useMemo(() => {
    const xs = sortItems(idx?.items ?? []);
    return sortNet ? [...xs].sort((a, b) => b.net - a.net) : xs;
  }, [idx, sortNet]);
  const set = (kv: Record<string, string | null>) => {
    const n = new URLSearchParams(params);
    for (const [k, v] of Object.entries(kv)) if (v == null) n.delete(k); else n.set(k, v);
    setParams(n);
  };
  if (sel) return (
    <div className="p-2 md:p-3" data-testid="research-results-detail">
      <GenesisReport slug={sel} cmp={params.get("gcmp")} onBack={() => set({ gv: null, gcmp: null })} onSlug={(x) => set({ gv: x })} onCmp={(x) => set({ gcmp: x })}
        onReplay={(d, n) => navigate(replayHref(sel, d, n))} />
    </div>
  );
  return (
    <div className="flex flex-col gap-3 p-2 md:p-3" data-testid="research-results">
      <CandidateCard idx={idx} err={err} />
      <section className="cc-panel">
        <div className="flex flex-wrap items-center gap-2 border-b border-[var(--cc-line)] px-3 py-2">
          <span className="cc-title">Alle Forschungsvarianten · {items.length}</span>
          <span className="text-[11px] text-[var(--fg-dim)]">Zeile anklicken → vollständiger Bericht mit Monte Carlo, Journal, Vergleich und Replay</span>
          <button className="cc-btn ml-auto !h-6 !px-2 text-[11px]" onClick={() => setSortNet((x) => !x)}>{sortNet ? "nach Studie sortieren" : "nach Netto sortieren"}</button>
        </div>
        <div className="overflow-x-auto">
          <table className="cc-table min-w-[760px]">
            <thead><tr><th>Variante</th><th>Zeitraum</th><th className="num">Trades</th><th className="num">Netto S1</th><th className="num">Netto S2</th><th className="num">PF</th><th className="num">Max. DD</th><th>Gate</th></tr></thead>
            <tbody>
              {items.map((it) => (
                <tr key={it.slug} className="cc-row cursor-pointer" tabIndex={0} role="button" onClick={() => set({ gv: it.slug })} onKeyDown={(e) => e.key === "Enter" && set({ gv: it.slug })} data-testid={`research-row-${it.slug}`}>
                  <td><div className="text-[12.5px] text-[var(--fg)]">{it.study} · {it.variant}{it.priority != null && <span className="cc-pill cc-tone-info ml-1.5">Priorität</span>}</div>
                    <div className="max-w-[360px] truncate text-[11px] text-[var(--fg-dim)]" title={it.title}>{it.title}</div></td>
                  <td className="cc-num text-[11px] text-[var(--fg-dim)]">{it.block} {monthYear(it.from)}–{monthYear(it.to)}</td>
                  <td className="num cc-num">{it.trades}</td>
                  <td className={cn("num cc-num", it.net >= 0 ? "text-[var(--cc-up)]" : "text-[var(--cc-down)]")}>{money(it.net, 0)}</td>
                  <td className={cn("num cc-num", (it.netS2 ?? 0) >= 0 ? "text-[var(--cc-up)]" : "text-[var(--cc-down)]")}>{it.netS2 == null ? "–" : money(it.netS2, 0)}</td>
                  <td className="num cc-num">{num(it.pf, 2)}</td>
                  <td className="num cc-num text-[var(--cc-warn)]">{money(-it.maxDrawdown, 0)}</td>
                  <td><span className={cn("cc-pill", it.verdict === "passed" ? "cc-tone-ok" : it.verdict === "failed" ? "cc-tone-error" : "cc-tone-warn")}>{VERDICT_LABEL[it.verdict]}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <p className="px-3 py-2 text-[11px] text-[var(--fg-dim)]">Quelle: Forschungs-Ledger (aus den Studienläufen exportiert, liegt lokal außerhalb des Repos). Netto je Zeitraum, 1 MNQ, nach Gebühren + 1 Tick (S1) bzw. 2 Ticks (S2) Slippage je Seite.</p>
      </section>
    </div>
  );
}
