// RESEARCH LAB (PROJECT ALPHA) – nur lesend. Dreizehn Ansichten über ?view=…; Auswahl (Studie, Versuch, Paper …) steht in der URL.
// Keine Start-/Stopp-Knöpfe, keine Orders, keine Live-Steuerung: Befehle erscheinen nur als Text zum Kopieren.
import { useCallback } from "react";
import { useSearchParams } from "react-router";
import { FlaskRound } from "lucide-react";
import { cn } from "@/lib/utils";
import { ALPHA_VIEWS, normalizeAlphaView, type AlphaView } from "@/lib/alphaFormat";
import { OverviewView, ResearchView, OptimizerView, DataView, ForwardView } from "@/components/alpha/OverviewViews";
import { PapersView, StrategiesView } from "@/components/alpha/LibraryViews";
import { LeaderboardView, RobustnessView, EvaluationView, FundedView, TradesView } from "@/components/alpha/ResultViews";
import { CompareView } from "@/components/alpha/CompareView";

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
  return (
    <div className="flex min-h-full flex-col lg:flex-row">
      <nav className="w-full flex-shrink-0 border-b border-[var(--line)] bg-[rgba(4,16,34,0.55)] px-2 py-3 lg:w-52 lg:border-b-0 lg:border-r lg:py-4" aria-label="Research Lab">
        <div className="mb-3 flex items-center gap-2 px-3">
          <FlaskRound className="h-4 w-4 text-[var(--key)]" strokeWidth={1.75} />
          <div>
            <p className="display text-[13px] leading-none text-[var(--fg)]">Research Lab</p>
            <p className="mt-0.5 text-[10px] text-[var(--fg-faint)]">PROJECT ALPHA · nur lesen</p>
          </div>
        </div>
        <ul className="flex gap-1 overflow-x-auto lg:block lg:space-y-0.5">
          {ALPHA_VIEWS.map((v, i) => (
            <li key={v.key} className="flex-shrink-0">
              <button onClick={() => go(v.key)} aria-current={v.key === view ? "page" : undefined}
                className={cn("w-full rounded-lg px-3 py-1.5 text-left transition-colors",
                  v.key === view ? "bg-[linear-gradient(90deg,rgba(60,240,160,0.14),rgba(34,184,240,0.04)_70%,transparent)] text-[var(--fg)]" : "text-[var(--fg-dim)] hover:bg-[rgba(14,33,57,0.7)] hover:text-[var(--fg)]")}>
                <span className="block text-[12.5px]"><span className="mr-1.5 font-mono text-[10px] text-[var(--fg-faint)]">{String(i + 1).padStart(2, "0")}</span>{v.label}</span>
                <span className="hidden pl-[22px] text-[10px] text-[var(--fg-faint)] lg:block">{v.hint}</span>
              </button>
            </li>
          ))}
        </ul>
        <p className="mt-4 hidden px-3 text-[10px] leading-relaxed text-[var(--fg-faint)] lg:block">
          Simulation auf Forschungshistorie. Keine Strategie ist zum Handel freigegeben; Rangfolgen sind keine Empfehlung.
        </p>
      </nav>
      <div className="min-w-0 flex-1 px-3 py-4 sm:px-6 sm:py-5" data-testid={`alpha-view-${view}`}>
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
