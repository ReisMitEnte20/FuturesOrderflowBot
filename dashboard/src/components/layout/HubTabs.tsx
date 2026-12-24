// Hub: mehrere zusammengehörige Ansichten unter EINEM Navigationspunkt, umgeschaltet über eine Registerleiste.
// Der aktive Reiter steht in der URL (?sec=…), damit Links, Zurück-Taste und Lesezeichen funktionieren. „sec“ statt „tab“,
// weil eingebettete Seiten eigene Parameter nutzen (Marktdaten: ?tab/?day, Research Lab: ?view). Nur der aktive Reiter wird
// gerendert (kein Polling im Hintergrund). Ein Reiterwechsel verwirft die Parameter des vorherigen Reiters.
import { Suspense, type ReactNode } from "react";
import { Link, Navigate, useLocation, useSearchParams } from "react-router";
import type { LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";
import { activeHubTab, hubHref, redirectTarget, HUB_PARAM } from "@/lib/navModel";

export interface HubTab {
  id: string;
  label: string;
  icon?: LucideIcon;
  /** Ein Satz: wofür dieser Reiter da ist (rechts in der Leiste). */
  hint?: string;
  render: () => ReactNode;
}

export { activeHubTab, hubHref, redirectTarget, HUB_PARAM } from "@/lib/navModel";

function Loading() {
  return <div className="flex h-[40vh] items-center justify-center font-mono text-sm text-[var(--fg-faint)]">Lade…</div>;
}

export function Hub({ tabs: all, ids: order, testId, aside }: { tabs: HubTab[]; ids?: readonly string[]; testId?: string; aside?: ReactNode }) {
  const { pathname } = useLocation();
  const [params] = useSearchParams();
  // Reihenfolge/Gültigkeit aus dem Navigationsmodell (lib/navModel.ts HUB_TABS), damit Weiterleitungen und Reiter nie auseinanderlaufen.
  const tabs = order ? order.map((id) => all.find((t) => t.id === id)).filter((t): t is HubTab => !!t) : all;
  const ids = tabs.map((t) => t.id);
  const active = activeHubTab(ids, params.get(HUB_PARAM));
  const tab = tabs.find((t) => t.id === active)!;
  return (
    <div className="flex min-h-full flex-col" data-testid={testId} data-sec={active}>
      <div className="sticky top-0 z-20 flex min-h-[40px] flex-wrap items-center gap-x-3 gap-y-1 border-b border-[var(--cc-line)] bg-[rgba(7,17,31,0.94)] px-2 py-1 backdrop-blur md:px-3" role="tablist" aria-label="Bereiche">
        {tabs.map((t) => {
          const on = t.id === active;
          const Icon = t.icon;
          return (
            <Link key={t.id} to={hubHref(pathname, ids, t.id)} role="tab" aria-selected={on} data-testid={`hub-tab-${t.id}`} title={t.hint}
              className={cn("relative flex h-[30px] items-center gap-1.5 rounded-[5px] px-2.5 text-[12.5px] transition-colors",
                on ? "bg-[rgba(47,211,198,0.10)] font-medium text-[var(--fg)]" : "text-[var(--fg-dim)] hover:bg-[rgba(34,53,79,0.45)] hover:text-[var(--fg)]")}>
              {Icon && <Icon className={cn("h-[14px] w-[14px]", on ? "text-[var(--cc-accent)]" : "text-[var(--cc-muted)]")} strokeWidth={1.75} />}
              {t.label}
              <span className={cn("absolute inset-x-2 -bottom-[5px] h-[2px] rounded-full bg-[var(--cc-accent)] transition-opacity", on ? "opacity-100" : "opacity-0")} />
            </Link>
          );
        })}
        {tab.hint && <span className="ml-auto hidden truncate text-[11px] text-[var(--cc-muted)] lg:block">{tab.hint}</span>}
        {aside}
      </div>
      <div className="min-h-0 flex-1" key={active}>
        <Suspense fallback={<Loading />}>{tab.render()}</Suspense>
      </div>
    </div>
  );
}

/** Alte Route → neuer Ort. Vorhandene Query-Parameter bleiben erhalten (z. B. Marktdaten ?tab/?day), `set` ergänzt/überschreibt. */
export function Redirect({ to, set = {} }: { to: string; set?: Record<string, string> }) {
  const { search } = useLocation();
  return <Navigate to={redirectTarget(to, search, set)} replace />;
}
