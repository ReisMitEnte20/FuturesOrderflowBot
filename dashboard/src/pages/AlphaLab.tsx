// RESEARCH TERMINAL (PROJECT ALPHA) – nur lesend. Acht Bereiche, darin Unteransichten über ?view=…; Auswahl (Studie, Versuch, Trade …) steht in der URL.
// Keine Start-/Stopp-Knöpfe, keine Orders, keine Live-Steuerung: Befehle erscheinen nur als Text zum Kopieren.
import { useCallback } from "react";
import { useSearchParams } from "react-router";
import { FlaskRound } from "lucide-react";
import { cn } from "@/lib/utils";
import { normalizeAlphaView, type AlphaView } from "@/lib/alphaFormat";
import { AREAS, SUBVIEW_LABEL, areaOf } from "@/lib/alpha3Format";
import { CommandCenter, P0P1View, MoneyView, ShadowCompareView, ExplorerView, Lab3View, Data3View } from "@/components/alpha/Alpha3Views";
import { OverviewView, ResearchView, OptimizerView, DataView, ForwardView } from "@/components/alpha/OverviewViews";
import { PapersView, StrategiesView } from "@/components/alpha/LibraryViews";
import { LeaderboardView, RobustnessView, EvaluationView, FundedView, TradesView } from "@/components/alpha/ResultViews";
import { CompareView } from "@/components/alpha/CompareView";
import { Alpha4Command, Alpha4Board, Alpha4Money, Alpha4Papers, Alpha4Graveyard } from "@/components/alpha/Alpha4Views";

export type Patch = (kv: Record<string, string | null>) => void;
export type Go = (view: AlphaView, kv?: Record<string, string | null>) => void;

export function AlphaLab() {
  const [params, setParams] = useSearchParams();
  const view = normalizeAlphaView(params.get("view"));

  const patch: Patch = useCallback((kv) => {
    setParams((prev) => {
      const p = new URLSearchParams(prev);
      for (const [k, v] of Object.entries(kv)) { if (v == null || v === "") p.delete(k); else p.set(k, v); }
      return p;
    });
  }, [setParams]);
  const go: Go = useCallback((v, kv = {}) => {
    const p = new URLSearchParams({ view: v });
    for (const [k, val] of Object.entries(kv)) if (val != null && val !== "") p.set(k, val);
    setParams(p);
  }, [setParams]);

  const props = { q: params, patch, go };
  const area = areaOf(view);
  return (
    <div className="flex min-h-full flex-col lg:flex-row">
      <nav className="w-full flex-shrink-0 border-b border-[var(--line)] bg-[rgba(4,16,34,0.55)] px-2 py-3 lg:w-52 lg:border-b-0 lg:border-r lg:py-4" aria-label="Research Lab">
        <div className="mb-3 flex items-center gap-2 px-3">
          <FlaskRound className="h-4 w-4 text-[var(--key)]" strokeWidth={1.75} />
          <div>
            <p className="display text-[13px] leading-none text-[var(--fg)]">Research Terminal</p>
            <p className="mt-0.5 text-[10px] text-[var(--fg-faint)]">PROJECT ALPHA · nur lesen</p>
          </div>
        </div>
        <ul className="flex gap-1 overflow-x-auto lg:block lg:space-y-0.5">
          {AREAS.map((a, i) => (
            <li key={a.key} className="flex-shrink-0">
              <button onClick={() => go(a.views[0])} aria-current={a.key === area.key ? "page" : undefined} data-testid={`area-${a.key}`}
                className={cn("w-full rounded-lg px-3 py-1.5 text-left transition-colors",
                  a.key === area.key ? "bg-[linear-gradient(90deg,rgba(60,240,160,0.14),rgba(34,184,240,0.04)_70%,transparent)] text-[var(--fg)]" : "text-[var(--fg-dim)] hover:bg-[rgba(14,33,57,0.7)] hover:text-[var(--fg)]")}>
                <span className="block text-[12.5px]"><span className="mr-1.5 font-mono text-[10px] text-[var(--fg-faint)]">{String(i + 1).padStart(2, "0")}</span>{a.label}</span>
                <span className="hidden pl-[22px] text-[10px] text-[var(--fg-faint)] lg:block">{a.hint}</span>
              </button>
            </li>
          ))}
        </ul>
        <p className="mt-4 hidden px-3 text-[10px] leading-relaxed text-[var(--fg-faint)] lg:block">
          Simulation auf Forschungshistorie. Keine Strategie ist zum Handel freigegeben; Rangfolgen sind keine Empfehlung.
        </p>
      </nav>
      <div className="min-w-0 flex-1 px-3 py-4 sm:px-6 sm:py-5" data-testid={`alpha-view-${view}`}>
        {area.views.length > 1 && (
          <div className="mb-3 flex flex-wrap gap-1" role="tablist" aria-label={area.label}>
            {area.views.map((v) => (
              <button key={v} role="tab" aria-selected={v === view} onClick={() => go(v)} data-testid={`sub-${v}`}
                className={cn("h-7 rounded-md border px-2.5 text-[12px]", v === view ? "border-[var(--cyan)] text-[var(--fg)]" : "border-[var(--line-2)] text-[var(--fg-dim)] hover:text-[var(--fg)]")}>
                {SUBVIEW_LABEL[v] ?? v}
              </button>
            ))}
          </div>
        )}
        {view === "command" && <CommandCenter {...props} />}
        {view === "a4command" && <Alpha4Command {...props} />}
        {view === "a4board" && <Alpha4Board {...props} />}
        {view === "a4money" && <Alpha4Money {...props} />}
        {view === "a4papers" && <Alpha4Papers {...props} />}
        {view === "a4graveyard" && <Alpha4Graveyard {...props} />}
        {view === "p0p1" && <P0P1View {...props} />}
        {view === "money" && <MoneyView {...props} />}
        {view === "shadow" && <ShadowCompareView {...props} />}
        {view === "explorer" && <ExplorerView {...props} />}
        {view === "lab3" && <Lab3View {...props} />}
        {view === "data3" && <Data3View />}
        {view === "overview" && <OverviewView {...props} />}
        {view === "research" && <ResearchView {...props} />}
        {view === "papers" && <PapersView {...props} />}
        {view === "strategies" && <StrategiesView {...props} />}
        {view === "optimizer" && <OptimizerView {...props} />}
        {view === "leaderboard" && <LeaderboardView {...props} />}
        {view === "robustness" && <RobustnessView {...props} />}
        {view === "evaluation" && <EvaluationView {...props} />}
        {view === "funded" && <FundedView {...props} />}
        {view === "compare" && <CompareView {...props} />}
        {view === "trades" && <TradesView {...props} />}
        {view === "data" && <DataView {...props} />}
        {view === "forward" && <ForwardView {...props} />}
      </div>
    </div>
  );
}
