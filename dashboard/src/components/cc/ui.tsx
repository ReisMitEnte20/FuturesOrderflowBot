// Kommandozentrale – kleine, gemeinsame Bausteine (Panel, Pill, Quelle, Veraltet-Hinweis, Zahlen mit Aufleuchten).
import { useEffect, useRef, useState, type ReactNode } from "react";
import { AlertTriangle, Info } from "lucide-react";
import { cn } from "@/lib/utils";
import type { Tone } from "@/lib/cc/status";
import { fmtAge } from "@/lib/cc/stale";

export const STRATEGY_COLORS: Record<string, string> = {
  br0: "var(--cc-s1)",
  "pulse-r5-guard-125": "var(--cc-s2)",
  "p1-short-shadow": "var(--cc-s3)",
  pulse24: "var(--cc-s4)",
};
/** Hex-Werte derselben Farben für Canvas/ECharts. */
export const STRATEGY_HEX: Record<string, string> = {
  br0: "#338ced",
  "pulse-r5-guard-125": "#e76624",
  "p1-short-shadow": "#00a888",
  pulse24: "#9887ef",
};
const FALLBACK_HEX = ["#338ced", "#e76624", "#00a888", "#9887ef"];
export function strategyHex(id: string, index = 0): string {
  return STRATEGY_HEX[id] ?? FALLBACK_HEX[index % FALLBACK_HEX.length];
}

export function Panel({ title, actions, children, className, bodyClassName, id }: { title?: ReactNode; actions?: ReactNode; children: ReactNode; className?: string; bodyClassName?: string; id?: string }) {
  return (
    <section className={cn("cc-panel flex flex-col", className)} id={id}>
      {(title || actions) && (
        <header className="cc-head">
          {typeof title === "string" ? <h2 className="cc-title">{title}</h2> : title}
          <div className="ml-auto flex items-center gap-2 min-w-0">{actions}</div>
        </header>
      )}
      <div className={cn("min-h-0 flex-1", bodyClassName)}>{children}</div>
    </section>
  );
}

export function Pill({ tone = "neutral", children, title, className }: { tone?: Tone; children: ReactNode; title?: string; className?: string }) {
  return <span title={title} className={cn("cc-pill", `cc-tone-${tone}`, className)}>{children}</span>;
}

/** Quelle einer Zahl – immer sichtbar, nie weggelassen. */
export function SourceTag({ source, className }: { source: string | null | undefined; className?: string }) {
  const s = source ?? "Quelle unbekannt";
  const tone: Tone = /shadow/i.test(s) ? "info" : /backtest/i.test(s) ? "muted" : /mock/i.test(s) ? "warn" : /sim/i.test(s) ? "ok" : "muted";
  const short = /shadow/i.test(s) ? "SHADOW" : /backtest/i.test(s) ? "BACKTEST" : /atas-sim|sim/i.test(s) ? "SIM-FILLS" : s.toUpperCase().slice(0, 14);
  return <span className={cn("cc-pill !h-[17px] !px-1.5 !text-[9.5px]", `cc-tone-${tone}`, className)} title={`Quelle: ${s}`}>{short}</span>;
}

export function Dot({ tone, pulse }: { tone: Tone; pulse?: boolean }) {
  if (pulse && tone === "ok") return <span className="cc-live-dot" aria-hidden />;
  const c = tone === "ok" ? "var(--cc-up)" : tone === "warn" ? "var(--cc-warn)" : tone === "error" ? "var(--cc-down)" : tone === "info" ? "var(--cc-info)" : tone === "armed" ? "var(--cc-armed)" : "var(--cc-muted)";
  return <span aria-hidden className="inline-block h-[7px] w-[7px] flex-shrink-0 rounded-full" style={{ background: c }} />;
}

/** Hinweis, wenn Daten fehlen oder veraltet sind – ausdrücklich statt stiller Leere. */
export function DataNotice({ kind, children, className }: { kind: "empty" | "stale" | "error" | "info"; children: ReactNode; className?: string }) {
  const Icon = kind === "info" || kind === "empty" ? Info : AlertTriangle;
  const tone = kind === "error" ? "text-[var(--cc-down)]" : kind === "stale" ? "text-[var(--cc-warn)]" : "text-[var(--cc-muted)]";
  return (
    <div className={cn("flex items-start gap-2 px-3 py-2.5 text-[12px] leading-snug", tone, className)} role={kind === "error" ? "alert" : undefined}>
      <Icon className="mt-[1px] h-3.5 w-3.5 flex-shrink-0" strokeWidth={2} />
      <div className="min-w-0">{children}</div>
    </div>
  );
}

/** Zahl, die beim Wechsel kurz in Richtung der Änderung aufleuchtet (zeigt immer den aktuellen Wert). */
export function FlashNum({ value, text, className }: { value: number | null | undefined; text: string; className?: string }) {
  const prev = useRef(value);
  const [cls, setCls] = useState("");
  const [k, setK] = useState(0);
  useEffect(() => {
    if (value != null && prev.current != null && value !== prev.current) {
      setCls(value > prev.current ? "cc-tick-up" : "cc-tick-down");
      setK((x) => x + 1);
    }
    prev.current = value;
  }, [value]);
  return <span key={k} className={cn("cc-num", cls, className)}>{text}</span>;
}

/** Element, das bei Änderung von `signal` einmal aufleuchtet. */
export function FlashOnChange({ signal, children, className }: { signal: unknown; children: ReactNode; className?: string }) {
  const first = useRef(true);
  const [k, setK] = useState(0);
  const last = useRef(signal);
  useEffect(() => {
    if (first.current) { first.current = false; last.current = signal; return; }
    if (last.current !== signal) { last.current = signal; setK((x) => x + 1); }
  }, [signal]);
  return <div key={k} className={cn(k > 0 && "cc-flash", className)}>{children}</div>;
}

/** Aktuelle Uhrzeit, alle intervalMs neu – für Altersangaben. */
export function useNow(intervalMs = 1000): number {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const t = setInterval(() => setNow(Date.now()), intervalMs);
    return () => clearInterval(t);
  }, [intervalMs]);
  return now;
}

/** Hinweiszeile für Abfragefehler/Veralten eines Remote-Zustands. */
export function RemoteState({ error, okAt, errAt, now, what, missingHint }: { error: string | null; okAt: number | null; errAt: number | null; now: number; what: string; missingHint?: string }) {
  if (error && !okAt && /^404\b/.test(error)) return <DataNotice kind="empty">{what}: Endpunkt wird vom Backend nicht angeboten (HTTP 404).{missingHint ? ` ${missingHint}` : ""}</DataNotice>;
  if (error && !okAt) return <DataNotice kind="error">{what}: Backend nicht erreichbar ({error}).</DataNotice>;
  if (error && okAt && errAt && errAt > okAt) return <DataNotice kind="stale">{what}: letzte Abfrage fehlgeschlagen – angezeigte Daten sind {fmtAge((now - okAt) / 1000)} alt.</DataNotice>;
  return null;
}

export function KV({ k, v, className, title }: { k: ReactNode; v: ReactNode; className?: string; title?: string }) {
  return (
    <div className={cn("flex items-baseline justify-between gap-3 py-[3px]", className)} title={title}>
      <span className="cc-label whitespace-nowrap">{k}</span>
      <span className="cc-num text-[12px] text-[var(--fg)] text-right truncate">{v}</span>
    </div>
  );
}

export function StrategySwatch({ id, index }: { id: string; index?: number }) {
  return <span aria-hidden className="inline-block h-2.5 w-[3px] flex-shrink-0 rounded-sm" style={{ background: strategyHex(id, index) }} />;
}

export function PnlText({ value, digits = 2, className }: { value: number | null | undefined; digits?: 0 | 2; className?: string }) {
  const cls = value == null ? "text-[var(--cc-muted)]" : value > 0 ? "cc-up" : value < 0 ? "cc-down" : "text-[var(--fg-dim)]";
  const sign = value == null ? "" : value < 0 ? "−" : value > 0 ? "+" : "";
  const txt = value == null ? "–" : `${sign}${Math.abs(value).toLocaleString("de-DE", { minimumFractionDigits: digits, maximumFractionDigits: digits })} $`;
  return <span className={cn("cc-num", cls, className)}>{txt}</span>;
}
