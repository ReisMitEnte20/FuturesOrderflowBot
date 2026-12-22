// Kommandozentrale – Live Decision Feed: echte Entscheidungen der Strategien (/api/cc/feed).
// Gleiche aufeinanderfolgende Meldungen sind zusammengefasst (×n). Klick springt im Chart zur Marktzeit.
import { useMemo, useState } from "react";
import { Link } from "react-router";
import { ExternalLink } from "lucide-react";
import type { Decision, StrategySummary } from "@/lib/ccApi";
import { collapseFeed, DECISION_KIND_LABEL } from "@/lib/cc/feed";
import { fmtPrice, fmtTime } from "@/lib/cc/format";
import { useCc, useFeed } from "@/lib/cc/store";
import { cn } from "@/lib/utils";
import { DataNotice, RemoteState, StrategySwatch, useNow } from "./ui";

const KIND_TONE: Partial<Record<Decision["kind"], string>> = {
  signal: "text-[var(--cc-accent)]",
  order: "text-[var(--cc-info)]",
  fill: "text-[var(--cc-up)]",
  exit: "text-[var(--fg)]",
  risk: "text-[var(--cc-warn)]",
  block: "text-[var(--cc-down)]",
};

export function DecisionFeed({ strategies, selected, className, limit = 200, popout }: { strategies: StrategySummary[]; selected: string | null; className?: string; limit?: number; popout?: boolean }) {
  const feed = useFeed();
  const now = useNow(2000);
  const jumpTo = useCc((s) => s.jumpTo);
  const [onlySel, setOnlySel] = useState(false);
  const names = useMemo(() => Object.fromEntries(strategies.map((s) => [s.id, s.name.split(" – ")[0].split(" (")[0]])), [strategies]);
  const items = useMemo(() => {
    const raw = (feed.data ?? []).filter((d) => !onlySel || d.strategyId === selected);
    return collapseFeed(raw).slice(0, limit);
  }, [feed.data, onlySel, selected, limit]);

  return (
    <section className={cn("cc-panel flex min-h-0 flex-col", className)} data-testid="decision-feed">
      <header className="cc-head">
        <h2 className="cc-title">Live Decision Feed</h2>
        <div className="ml-auto flex items-center gap-1.5">
          <div className="cc-seg">
            <button aria-pressed={!onlySel} onClick={() => setOnlySel(false)}>Alle</button>
            <button aria-pressed={onlySel} onClick={() => setOnlySel(true)} disabled={!selected}>Gewählte</button>
          </div>
          {!popout && <Link className="cc-btn !h-6 !px-2" to="/live?popout=feed" target="_blank" title="Feed in eigenem Fenster"><ExternalLink className="h-3.5 w-3.5" /></Link>}
        </div>
      </header>
      <RemoteState error={feed.error} okAt={feed.okAt} errAt={feed.errAt} now={now} what="Feed" />
      <div className="min-h-0 flex-1 overflow-y-auto">
        {feed.okAt && items.length === 0 && <DataNotice kind="empty">Noch keine Entscheidungen gemeldet.</DataNotice>}
        <ul>
          {items.map((d) => {
            const target = d.marketTimeUtc ?? d.timeUtc;
            return (
              <li key={d.key}>
                <button
                  className="cc-row grid w-full grid-cols-[62px_1fr] gap-x-2 border-b border-[rgba(24,39,61,0.6)] px-3 py-[5px] text-left"
                  onClick={() => jumpTo(Date.parse(target))}
                  title={`Im Chart zu ${fmtTime(target)} springen · Quelle: ${d.source}${d.count && d.count > 1 ? ` · ${d.count}× zwischen ${fmtTime(d.firstUtc)} und ${fmtTime(d.timeUtc)}` : ""}`}
                >
                  <span className="cc-num pt-[1px] text-[11px] text-[var(--cc-muted)]">{fmtTime(target)}</span>
                  <span className="min-w-0">
                    <span className="flex items-center gap-1.5 text-[10.5px]">
                      <StrategySwatch id={d.strategyId} />
                      <span className="truncate text-[var(--fg-dim)]">{names[d.strategyId] ?? d.strategyId}</span>
                      <span className={cn("cc-num uppercase tracking-wider", KIND_TONE[d.kind] ?? "text-[var(--cc-muted)]")}>{DECISION_KIND_LABEL[d.kind] ?? d.kind}</span>
                      {d.side && <span className={d.side === "Long" ? "cc-up" : "cc-down"}>{d.side}</span>}
                      {(d.count ?? 1) > 1 && <span className="cc-num ml-auto rounded bg-[var(--cc-surface-3)] px-1 text-[10px] text-[var(--fg-dim)]">×{d.count}</span>}
                    </span>
                    <span className="block truncate text-[12px] leading-snug text-[var(--fg)]">
                      {d.text}
                      {d.price != null && <span className="cc-num ml-1.5 text-[var(--fg-dim)]">@ {fmtPrice(d.price)}</span>}
                    </span>
                  </span>
                </button>
              </li>
            );
          })}
        </ul>
      </div>
    </section>
  );
}
