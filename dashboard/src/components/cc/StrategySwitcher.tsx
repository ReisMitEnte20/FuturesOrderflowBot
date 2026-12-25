// Kommandozentrale – Auswahl der beobachteten Strategie (bestimmt Chart-Overlays und Inspector).
import type { CcOverview, StrategySummary } from "@/lib/ccApi";
import { displayStatus, armedDisplay } from "@/lib/cc/status";
import { fmtEt } from "@/lib/cc/format";
import { cn } from "@/lib/utils";
import { Dot, StrategySwatch } from "./ui";

export function StrategySwitcher({ strategies, selected, onSelect, className }: { strategies: StrategySummary[]; selected: string | null; onSelect: (id: string) => void; className?: string }) {
  if (!strategies.length) return null;
  return (
    <div className={cn("flex gap-1 overflow-x-auto", className)} role="tablist" aria-label="Strategie wählen" data-testid="strategy-switcher">
      {strategies.map((s) => {
        const st = displayStatus(s);
        const armed = armedDisplay(s) === "scharf";
        const active = s.id === selected;
        return (
          <button
            key={s.id}
            role="tab"
            aria-selected={active}
            onClick={() => onSelect(s.id)}
            title={`${s.name} – ${st.label}${armed ? " – SCHARF" : ""}`}
            className={cn(
              "flex h-[30px] flex-shrink-0 items-center gap-2 rounded-[5px] border px-2.5 text-[12px] transition-colors",
              active ? "border-[rgba(47,211,198,0.5)] bg-[rgba(47,211,198,0.08)] text-[var(--fg)]" : "border-[var(--cc-line)] bg-[var(--cc-surface)] text-[var(--fg-dim)] hover:text-[var(--fg)]",
            )}
          >
            <StrategySwatch id={s.id} />
            <span className="max-w-[220px] truncate">{s.name}</span>
            <Dot tone={st.tone === "armed" ? "armed" : st.tone} />
            <span className="cc-num hidden text-[10.5px] text-[var(--cc-muted)] xl:inline">{st.label}</span>
            {armed && <span className="cc-pill cc-tone-armed !h-[16px] !px-1 !text-[9px]">SCHARF</span>}
          </button>
        );
      })}
    </div>
  );
}

export function sessionText(ov: CcOverview | null): string {
  if (!ov) return "–";
  const s = ov.session;
  const next = s.next ? ` · nächste ${s.next.name} ${fmtEt(s.next.startUtc)}` : "";
  return `${s.name} (${s.phase})${next}`;
}
