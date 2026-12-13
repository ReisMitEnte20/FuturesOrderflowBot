// Bausteine des Research Labs: Panels, Hinweise, Tabellen, Auswahlfelder, Kopierfeld und ein schlanker echarts-Wrapper.
// Stil wie die übrigen Seiten (panel/eyebrow/display, CSS-Variablen, dunkles Theme). Nur Anzeige – keine Aktionen mit Wirkung.
import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import * as echarts from "echarts";
import { cn } from "@/lib/utils";

// ---------------------------------------------------------------- Daten laden

export function useAsync<T>(fn: (signal: AbortSignal) => Promise<T>, deps: unknown[]) {
  const [state, setState] = useState<{ data: T | null; error: string | null; loading: boolean }>({ data: null, error: null, loading: true });
  const [tick, setTick] = useState(0);
  useEffect(() => {
    const ac = new AbortController();
    setState((s) => ({ ...s, loading: true, error: null }));
    fn(ac.signal)
      .then((data) => { if (!ac.signal.aborted) setState({ data, error: null, loading: false }); })
      .catch((e: unknown) => { if (!ac.signal.aborted) setState({ data: null, error: e instanceof Error ? e.message : String(e), loading: false }); });
    return () => ac.abort();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [...deps, tick]);
  const reload = useCallback(() => setTick((t) => t + 1), []);
  return { ...state, reload };
}

// ---------------------------------------------------------------- Layout

export function Panel({ title, eyebrow, right, children, className }: { title?: ReactNode; eyebrow?: string; right?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section className={cn("panel px-4 py-3.5", className)}>
      {(title || eyebrow || right) && (
        <header className="mb-3 flex items-start justify-between gap-3">
          <div>
            {eyebrow && <p className="eyebrow">{eyebrow}</p>}
            {title && <h3 className="display text-[14px] text-[var(--fg)] leading-snug">{title}</h3>}
          </div>
          {right}
        </header>
      )}
      {children}
    </section>
  );
}

export function PageHead({ title, sub, right }: { title: string; sub?: ReactNode; right?: ReactNode }) {
  return (
    <div className="mb-4 flex flex-wrap items-end justify-between gap-3">
      <div>
        <h2 className="display text-[18px] text-[var(--fg)]">{title}</h2>
        {sub && <p className="mt-0.5 max-w-3xl text-[12px] text-[var(--fg-dim)]">{sub}</p>}
      </div>
      {right}
    </div>
  );
}

const NOTE_TONE = {
  info: "border-[rgba(34,184,240,0.35)] bg-[rgba(34,184,240,0.08)] text-[var(--fg-dim)]",
  warn: "border-[rgba(240,195,90,0.4)] bg-[rgba(240,195,90,0.08)] text-[var(--fg-dim)]",
  danger: "border-[rgba(240,86,106,0.45)] bg-[rgba(240,86,106,0.08)] text-[var(--fg)]",
  ok: "border-[rgba(60,240,160,0.35)] bg-[rgba(60,240,160,0.07)] text-[var(--fg-dim)]",
} as const;
const NOTE_ICON = { info: "ℹ", warn: "⚠", danger: "⛔", ok: "✓" } as const;

export function Note({ tone = "info", children, className }: { tone?: keyof typeof NOTE_TONE; children: ReactNode; className?: string }) {
  return (
    <div className={cn("flex gap-2 rounded-lg border px-3 py-2 text-[12px] leading-relaxed", NOTE_TONE[tone], className)} role={tone === "danger" ? "alert" : undefined}>
      <span aria-hidden className="mt-px font-mono">{NOTE_ICON[tone]}</span>
      <div className="min-w-0">{children}</div>
    </div>
  );
}

export function Loading({ what = "Daten" }: { what?: string }) {
  return <div className="py-10 text-center font-mono text-[12px] text-[var(--fg-faint)]">{what} werden geladen …</div>;
}

export function ErrorBox({ error, onRetry }: { error: string; onRetry?: () => void }) {
  return (
    <Note tone="danger">
      <p>{error}</p>
      <p className="mt-1 text-[11px] text-[var(--fg-faint)]">Läuft das Backend (DevDashboard-API)? Die Adresse kommt aus VITE_API_URL.</p>
      {onRetry && <button onClick={onRetry} className="mt-1.5 rounded-md border border-[var(--line-2)] px-2 py-0.5 text-[11px] text-[var(--fg)] hover:border-[var(--cyan)]">Erneut laden</button>}
    </Note>
  );
}

export function Empty({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="rounded-lg border border-dashed border-[var(--line-2)] px-4 py-8 text-center">
      <p className="display text-[13px] text-[var(--fg)]">{title}</p>
      {children && <div className="mx-auto mt-1 max-w-xl text-[12px] text-[var(--fg-faint)]">{children}</div>}
    </div>
  );
}

/** Lädt-/Fehler-/Inhaltszustand in einem. */
export function Async<T>({ state, what, children }: { state: { data: T | null; error: string | null; loading: boolean; reload: () => void }; what?: string; children: (d: T) => ReactNode }) {
  if (state.error) return <ErrorBox error={state.error} onRetry={state.reload} />;
  if (state.loading && state.data == null) return <Loading what={what} />;
  if (state.data == null) return <Loading what={what} />;
  return <>{children(state.data)}</>;
}

export function Kpi({ label, value, sub, tone }: { label: string; value: ReactNode; sub?: ReactNode; tone?: "ok" | "warn" | "bad" | "neutral" }) {
  const color = tone === "ok" ? "text-[var(--key)]" : tone === "warn" ? "text-[var(--gold)]" : tone === "bad" ? "text-[var(--red)]" : "text-[var(--fg)]";
  return (
    <div className="panel overflow-hidden px-4 py-3">
      <p className="eyebrow">{label}</p>
      <p className={cn("mt-1 font-mono text-[20px] font-bold leading-tight tabular-nums", color)}>{value}</p>
      {sub && <div className="mt-0.5 text-[11px] text-[var(--fg-faint)]">{sub}</div>}
    </div>
  );
}

export function KV({ rows, className }: { rows: [ReactNode, ReactNode][]; className?: string }) {
  return (
    <dl className={cn("grid grid-cols-[minmax(120px,max-content)_1fr] gap-x-4 gap-y-1.5 text-[12px]", className)}>
      {rows.map(([k, v], i) => (
        <div key={i} className="contents">
          <dt className="text-[var(--fg-faint)]">{k}</dt>
          <dd className="min-w-0 break-words text-[var(--fg)]">{v ?? "–"}</dd>
        </div>
      ))}
    </dl>
  );
}

export function Tag({ children, tone = "neutral", title }: { children: ReactNode; tone?: "ok" | "warn" | "bad" | "info" | "neutral" | "violet"; title?: string }) {
  const map = {
    ok: "border-[rgba(60,240,160,0.35)] bg-[rgba(60,240,160,0.1)] text-[var(--key)]",
    warn: "border-[rgba(240,195,90,0.35)] bg-[rgba(240,195,90,0.1)] text-[var(--gold)]",
    bad: "border-[rgba(240,86,106,0.35)] bg-[rgba(240,86,106,0.1)] text-[var(--red)]",
    info: "border-[rgba(34,184,240,0.35)] bg-[rgba(34,184,240,0.1)] text-[var(--cyan)]",
    violet: "border-[rgba(155,140,255,0.35)] bg-[rgba(155,140,255,0.1)] text-[var(--purple)]",
    neutral: "border-[var(--line-2)] bg-[var(--panel-2)] text-[var(--fg-dim)]",
  };
  return <span title={title} className={cn("inline-flex items-center whitespace-nowrap rounded-md border px-1.5 py-px text-[10.5px]", map[tone])}>{children}</span>;
}

// ---------------------------------------------------------------- Eingaben

export function Field({ label, children, className }: { label: string; children: ReactNode; className?: string }) {
  return (
    <label className={cn("flex flex-col gap-1 text-[11px] text-[var(--fg-faint)]", className)}>
      <span>{label}</span>
      {children}
    </label>
  );
}
const INPUT = "h-8 rounded-md border border-[var(--line-2)] bg-[var(--panel-2)] px-2 text-[12px] text-[var(--fg)] outline-none focus:border-[var(--cyan)]";

export function Select({ value, onChange, options, className, ariaLabel }: { value: string; onChange: (v: string) => void; options: { value: string; label: string }[]; className?: string; ariaLabel?: string }) {
  return (
    <select aria-label={ariaLabel} value={value} onChange={(e) => onChange(e.target.value)} className={cn(INPUT, className)}>
      {options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
    </select>
  );
}
export function TextInput({ value, onChange, placeholder, className, ariaLabel }: { value: string; onChange: (v: string) => void; placeholder?: string; className?: string; ariaLabel?: string }) {
  return <input aria-label={ariaLabel} value={value} onChange={(e) => onChange(e.target.value)} placeholder={placeholder} className={cn(INPUT, className)} />;
}
export function NumInput({ value, onChange, step = 1, min, className, ariaLabel }: { value: number | null; onChange: (v: number | null) => void; step?: number; min?: number; className?: string; ariaLabel?: string }) {
  return (
    <input aria-label={ariaLabel} type="number" step={step} min={min} value={value ?? ""} className={cn(INPUT, "w-24", className)}
      onChange={(e) => onChange(e.target.value === "" ? null : Number(e.target.value))} />
  );
}

export function Seg<T extends string>({ value, onChange, options }: { value: T; onChange: (v: T) => void; options: { value: T; label: string }[] }) {
  return (
    <div className="inline-flex rounded-md border border-[var(--line-2)] p-0.5" role="tablist">
      {options.map((o) => (
        <button key={o.value} role="tab" aria-selected={o.value === value} onClick={() => onChange(o.value)}
          className={cn("rounded px-2.5 py-1 text-[11.5px]", o.value === value ? "bg-[var(--panel-3)] text-[var(--fg)]" : "text-[var(--fg-faint)] hover:text-[var(--fg)]")}>
          {o.label}
        </button>
      ))}
    </div>
  );
}

export function Pager({ page, pageSize, total, onPage }: { page: number; pageSize: number; total: number; onPage: (p: number) => void }) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  const btn = "h-7 rounded-md border border-[var(--line-2)] px-2 text-[11px] text-[var(--fg)] disabled:opacity-40";
  return (
    <div className="flex items-center gap-2 text-[11px] text-[var(--fg-faint)]">
      <button className={btn} disabled={page <= 1} onClick={() => onPage(page - 1)}>‹ zurück</button>
      <span className="font-mono">Seite {page.toLocaleString("de-DE")} / {pages.toLocaleString("de-DE")} · {total.toLocaleString("de-DE")} Einträge</span>
      <button className={btn} disabled={page >= pages} onClick={() => onPage(page + 1)}>weiter ›</button>
    </div>
  );
}

export function CopyBox({ text, label = "Kopieren" }: { text: string; label?: string }) {
  const [done, setDone] = useState(false);
  const copy = () => {
    navigator.clipboard?.writeText(text).then(() => { setDone(true); setTimeout(() => setDone(false), 1500); }).catch(() => setDone(false));
  };
  return (
    <div className="relative">
      <pre className="max-h-[360px] overflow-auto rounded-lg border border-[var(--line-2)] bg-[rgba(2,13,30,0.7)] p-3 pr-20 font-mono text-[11.5px] leading-relaxed text-[var(--mint)] whitespace-pre-wrap break-words">{text}</pre>
      <button onClick={copy} className="absolute right-2 top-2 rounded-md border border-[var(--line-2)] bg-[var(--panel-2)] px-2 py-0.5 text-[11px] text-[var(--fg)] hover:border-[var(--cyan)]">
        {done ? "kopiert ✓" : label}
      </button>
    </div>
  );
}

// ---------------------------------------------------------------- Tabellen

export function Th({ children, right, sortKey, sort, desc, onSort, title, className }: {
  children?: ReactNode; right?: boolean; sortKey?: string; sort?: string; desc?: boolean; onSort?: (k: string) => void; title?: string; className?: string;
}) {
  const active = sortKey != null && sortKey === sort;
  return (
    <th title={title} className={cn("sticky top-0 z-[1] whitespace-nowrap border-b border-[var(--line-2)] bg-[var(--panel)] px-2 py-1.5 text-[10.5px] font-medium uppercase tracking-wide text-[var(--fg-faint)]", right ? "text-right" : "text-left", className)}>
      {sortKey && onSort ? (
        <button onClick={() => onSort(sortKey)} className={cn("uppercase tracking-wide hover:text-[var(--fg)]", active && "text-[var(--cyan)]")}>
          {children}{active ? (desc ? " ↓" : " ↑") : ""}
        </button>
      ) : children}
    </th>
  );
}
export function Td({ children, right, mono, className, title }: { children: ReactNode; right?: boolean; mono?: boolean; className?: string; title?: string }) {
  return <td title={title} className={cn("border-b border-[var(--line)] px-2 py-1.5 align-top text-[12px]", right && "text-right tabular-nums whitespace-nowrap", mono && "font-mono", className)}>{children}</td>;
}
export function TableWrap({ children, maxH = "60vh" }: { children: ReactNode; maxH?: string }) {
  return <div className="overflow-auto rounded-lg border border-[var(--line)]" style={{ maxHeight: maxH }}><table className="w-full border-collapse">{children}</table></div>;
}
/** Betrag farbig nur als Zeichen (Text bleibt in Text-Tinten; Vorzeichen trägt die Information). */
export function Signed({ v, children }: { v: number | null | undefined; children: ReactNode }) {
  return <span className={cn(v == null ? "text-[var(--fg-faint)]" : v > 0 ? "text-[var(--key)]" : v < 0 ? "text-[var(--red)]" : "text-[var(--fg-dim)]")}>{children}</span>;
}

// ---------------------------------------------------------------- echarts

export const CHART = {
  grid: "#14273f", axis: "#6b8399", fg: "#eefcf6", dim: "#a9c3cf", panel: "#0a1a30", line2: "#1d3654",
  tooltip: { backgroundColor: "#0a1a30", borderColor: "#1d3654", textStyle: { color: "#eefcf6", fontSize: 11 }, confine: true },
};
export const axisStyle = {
  axisLine: { lineStyle: { color: CHART.grid } }, axisTick: { show: false },
  axisLabel: { color: CHART.axis, fontSize: 10, hideOverlap: true }, splitLine: { lineStyle: { color: CHART.grid, opacity: 0.6 } },
};
export const legendStyle = { top: 0, right: 0, icon: "roundRect", itemWidth: 10, itemHeight: 3, textStyle: { color: CHART.dim, fontSize: 11 } };

export function EChart({ option, height = 260, className, ariaLabel }: { option: Record<string, unknown>; height?: number; className?: string; ariaLabel: string }) {
  const ref = useRef<HTMLDivElement | null>(null);
  const chart = useRef<echarts.ECharts | null>(null);
  useEffect(() => {
    if (!ref.current) return;
    const c = chart.current ?? echarts.init(ref.current, undefined, { renderer: "canvas" });
    chart.current = c;
    c.setOption({ animation: false, textStyle: { fontFamily: "Inter, ui-sans-serif, system-ui" }, ...option }, { notMerge: true });
    const ro = new ResizeObserver(() => c.resize());
    ro.observe(ref.current);
    return () => ro.disconnect();
  }, [option]);
  useEffect(() => () => { chart.current?.dispose(); chart.current = null; }, []);
  return <div ref={ref} role="img" aria-label={ariaLabel} className={className} style={{ height, width: "100%" }} />;
}
