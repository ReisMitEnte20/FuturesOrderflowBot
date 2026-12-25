// Kleine Bedienelemente des GENESIS-Trade-Replays (Segment-Umschalter, Schalter, Knopf-Stil). Nur Anzeige-Einstellungen, keine Orders.
import { cn } from "@/lib/utils";

export const btn = "h-7 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2 text-[11.5px] text-[var(--fg)] disabled:opacity-40 hover:border-[var(--cyan)]";
const seg = (on: boolean) => cn("h-7 px-2 text-[11.5px] border-r border-[var(--line-2)] last:border-r-0", on ? "bg-[rgba(34,184,240,0.16)] text-[var(--cyan)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]");

export function Seg<T extends string | number>({ value, options, onChange, label }: { value: T; options: { v: T; t: string }[]; onChange: (v: T) => void; label: string }) {
  return (
    <span className="flex items-center gap-1.5">
      <span className="text-[10.5px] uppercase tracking-wide text-[var(--fg-faint)]">{label}</span>
      <span className="inline-flex overflow-hidden rounded-md border border-[var(--line-2)] bg-[var(--bg-2)]" role="group" aria-label={label}>
        {options.map((o) => <button key={String(o.v)} className={seg(o.v === value)} aria-pressed={o.v === value} onClick={() => onChange(o.v)}>{o.t}</button>)}
      </span>
    </span>
  );
}

export function Toggle({ on, onChange, children }: { on: boolean; onChange: (v: boolean) => void; children: React.ReactNode }) {
  return (
    <label className={cn("flex h-7 cursor-pointer items-center gap-1.5 rounded-md border px-2 text-[11.5px]", on ? "border-[var(--cyan)] text-[var(--cyan)]" : "border-[var(--line-2)] text-[var(--fg-dim)]")}>
      <input type="checkbox" className="h-3 w-3 accent-[var(--cyan)]" checked={on} onChange={(e) => onChange(e.target.checked)} />{children}
    </label>
  );
}
