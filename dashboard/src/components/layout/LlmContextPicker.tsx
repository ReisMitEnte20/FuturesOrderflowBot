import { useEffect, useState } from "react";
import { Search, X } from "lucide-react";
import { useLlmChatStore } from "@/stores/llmChatStore";
import {
  contextLabel, fetchRuns, isRunKey, RUN_KINDS, shortDate, type ContextSource, type RunInfo,
} from "@/lib/llmApi";

/** Ab dieser Kontextgröße Hinweis aufs Kontextfenster des lokalen Servers (Ollama-Standard ist oft 4–8k Token). */
export const CONTEXT_WARN_TOKENS = 6000;

// Auswahl des Research-Kontexts für die lokale KI: feste Quellen + einzelne gespeicherte Läufe. Nur lesen.
export function LlmContextPicker({ sources, selected, busy, tokens, exact }: {
  sources: ContextSource[]; selected: string[]; busy: boolean; tokens: number; exact: boolean;
}) {
  const setContext = useLlmChatStore((s) => s.setContext);
  const runTitles = useLlmChatStore((s) => s.runTitles);
  const rememberRun = useLlmChatStore((s) => s.rememberRun);
  const toggle = (k: string) => setContext(selected.includes(k) ? selected.filter((x) => x !== k) : [...selected, k]);
  const selectedRuns = selected.filter(isRunKey);

  return (
    <div className="mb-2 max-h-[26rem] overflow-y-auto rounded-xl border border-[var(--line-2)] bg-[rgba(2,13,30,0.92)] p-2">
      <div className="eyebrow px-1 pb-1.5">Research-Kontext für die KI</div>
      {sources.length === 0 && <div className="px-1 text-[11px] text-[var(--fg-faint)]">Keine Quellen (Backend nicht erreichbar?).</div>}
      {sources.map((s) => (
        <label key={s.key} title={s.note ?? s.description}
          className={`flex items-start gap-2 rounded-lg px-1.5 py-1 ${s.available ? "cursor-pointer hover:bg-[rgba(14,33,57,0.8)]" : "opacity-45 cursor-not-allowed"}`}>
          <input type="checkbox" className="mt-0.5 accent-[var(--key)]" disabled={!s.available || busy}
            checked={s.available && selected.includes(s.key)} onChange={() => toggle(s.key)} />
          <span className="min-w-0 flex-1">
            <span className="block text-[12px] text-[var(--fg)] leading-tight">{s.label}</span>
            <span className="block text-[10px] text-[var(--fg-faint)] leading-snug">
              {s.available ? `~${s.approxTokens.toLocaleString("de-DE")} Token` : "nicht verfügbar"}{s.note ? ` · ${s.note}` : ""} · {s.description}
            </span>
          </span>
        </label>
      ))}

      <div className="eyebrow px-1 pt-3 pb-1.5">Einzelne Läufe</div>
      {selectedRuns.length > 0 && (
        <div className="flex flex-wrap gap-1 px-1 pb-1.5">
          {selectedRuns.map((k) => (
            <span key={k} className="inline-flex max-w-full items-center gap-1 rounded-md border border-[rgba(60,240,160,0.35)] bg-[rgba(60,240,160,0.08)] px-1.5 py-0.5 text-[10px] text-[var(--key)]">
              <span className="truncate">{contextLabel(k, sources, runTitles)}</span>
              <button type="button" disabled={busy} onClick={() => toggle(k)} aria-label="Lauf entfernen" title="entfernen" className="hover:text-[var(--fg)]">
                <X className="h-3 w-3" strokeWidth={2} />
              </button>
            </span>
          ))}
        </div>
      )}
      <RunList selected={selected} busy={busy} onToggle={(r) => { rememberRun(r.key, `${r.kindLabel}: ${r.title} (${shortDate(r.createdUtc)})`); toggle(r.key); }} />

      <div className={`px-1 pt-2 text-[10px] font-mono ${tokens > CONTEXT_WARN_TOKENS ? "text-[var(--gold)]" : "text-[var(--fg-faint)]"}`}>
        zusammen ~{tokens.toLocaleString("de-DE")} Token{exact ? "" : " (geschätzt)"}
        {tokens > CONTEXT_WARN_TOKENS && " – Kontextfenster des KI-Servers prüfen (Ollama: OLLAMA_CONTEXT_LENGTH), sonst wird still abgeschnitten."}
      </div>
    </div>
  );
}

function RunList({ selected, busy, onToggle }: { selected: string[]; busy: boolean; onToggle: (r: RunInfo) => void }) {
  const [kind, setKind] = useState("");
  const [q, setQ] = useState("");
  const [runs, setRuns] = useState<RunInfo[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  // Liste laden: beim Öffnen sofort, bei Sucheingabe leicht verzögert.
  useEffect(() => {
    const ctrl = new AbortController();
    const t = window.setTimeout(() => {
      fetchRuns(kind, q, 40, ctrl.signal)
        .then((r) => { setRuns(r); setError(null); })
        .catch((e) => { if (!ctrl.signal.aborted) setError(e instanceof Error ? e.message : String(e)); });
    }, q ? 300 : 0);
    return () => { ctrl.abort(); window.clearTimeout(t); };
  }, [kind, q]);

  return (
    <div className="px-1">
      <div className="flex flex-wrap gap-1 pb-1.5">
        {RUN_KINDS.map((k) => (
          <button key={k.key} type="button" onClick={() => setKind(k.key)}
            className={`rounded-md px-1.5 py-0.5 text-[10px] font-mono transition-colors ${
              kind === k.key ? "bg-[rgba(60,240,160,0.14)] text-[var(--key)]" : "text-[var(--fg-faint)] hover:text-[var(--fg-dim)]"}`}>
            {k.label}
          </button>
        ))}
      </div>
      <div className="mb-1.5 flex items-center gap-1.5 rounded-lg border border-[var(--line)] bg-[rgba(14,33,57,0.5)] px-2 py-1">
        <Search className="h-3 w-3 text-[var(--fg-faint)]" strokeWidth={1.75} />
        <input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Strategie, ID, Symbol …" aria-label="Läufe durchsuchen"
          className="min-w-0 flex-1 bg-transparent text-[11px] text-[var(--fg)] placeholder:text-[var(--fg-faint)] focus:outline-none" />
      </div>
      {error && <div className="text-[10px] text-[var(--red)]">Läufe nicht ladbar: {error}</div>}
      {runs === null && !error && <div className="text-[10px] font-mono text-[var(--fg-faint)]">lade …</div>}
      {runs?.length === 0 && <div className="text-[10px] text-[var(--fg-faint)]">Keine gespeicherten Läufe{q ? " zur Suche" : ""}.</div>}
      {runs?.map((r) => (
        <label key={r.key} title={`${r.kindLabel} ${r.id}`}
          className="flex items-start gap-2 rounded-lg px-1 py-1 cursor-pointer hover:bg-[rgba(14,33,57,0.8)]">
          <input type="checkbox" className="mt-0.5 accent-[var(--key)]" disabled={busy} checked={selected.includes(r.key)} onChange={() => onToggle(r)} />
          <span className="min-w-0 flex-1">
            <span className="block truncate text-[12px] text-[var(--fg)] leading-tight">{r.title}</span>
            <span className="block text-[10px] text-[var(--fg-faint)] leading-snug">
              {r.kindLabel} · {shortDate(r.createdUtc)}{r.summary ? ` · ${r.summary}` : ""}
            </span>
          </span>
        </label>
      ))}
    </div>
  );
}
