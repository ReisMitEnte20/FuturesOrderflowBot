import { useCallback, useEffect, useRef, useState } from "react";
import { ArrowUp, BookOpen, Brain, PanelLeftClose, PanelLeftOpen, RefreshCw, Square, Trash2 } from "lucide-react";
import { useLlmChatStore } from "@/stores/llmChatStore";
import {
  contextSummary, contextTokens, fetchContextSources, fetchLlmStatus, statusLine, streamChat, toApiMessages, validContext,
  type ChatTurn, type ContextSource, type LlmStatus,
} from "@/lib/llmApi";

// Chat mit der LOKALEN KI (Qwen 3.5 über Backend /api/llm). Nur Text-Antworten: keine Tools, keine Orders, keine Signale.
const RAIL_BG = "bg-[rgba(6,20,40,0.78)] backdrop-blur";
const TOGGLE =
  "w-7 h-7 grid place-items-center rounded-md text-[var(--fg-faint)] hover:text-[var(--key)] hover:bg-[rgba(14,33,57,0.9)] transition-colors";
const DOT = { on: "dot-on", warn: "dot-warn", off: "dot-off" } as const;
/** Ab dieser Kontextgröße Hinweis aufs Kontextfenster des lokalen Servers (Ollama-Standard ist oft 4–8k Token). */
const CONTEXT_WARN_TOKENS = 6000;

export function ChatRail({ collapsed = false, onToggle }: { collapsed?: boolean; onToggle?: () => void }) {
  const turns = useLlmChatStore((s) => s.turns);
  const clear = useLlmChatStore((s) => s.clear);
  const [status, setStatus] = useState<LlmStatus | null>(null);
  const [statusError, setStatusError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [think, setThink] = useState(false);
  const [sources, setSources] = useState<ContextSource[]>([]);
  const ctxSel = useLlmChatStore((s) => s.context);
  const abortRef = useRef<AbortController | null>(null);
  const listRef = useRef<HTMLDivElement>(null);

  const refreshStatus = useCallback(async () => {
    try {
      setStatus(await fetchLlmStatus());
      setStatusError(null);
    } catch (e) {
      setStatusError(e instanceof Error ? e.message : String(e));
    }
  }, []);

  // Quellenliste liest Dateien im Backend: nur beim Start, beim Öffnen der Auswahl und beim manuellen Neu-Prüfen laden.
  const refreshSources = useCallback(() => {
    fetchContextSources().then(setSources).catch(() => setSources([]));
  }, []);

  useEffect(() => {
    refreshSources();
    void refreshStatus();
    const id = window.setInterval(() => void refreshStatus(), 30_000);
    return () => window.clearInterval(id);
  }, [refreshStatus]);

  // Neueste Nachricht sichtbar halten.
  useEffect(() => {
    const el = listRef.current;
    if (el) el.scrollTop = el.scrollHeight;
  }, [turns, collapsed]);

  const send = useCallback(
    async (text: string) => {
      const { add, update } = useLlmChatStore.getState();
      const context = validContext(sources, useLlmChatStore.getState().context);
      add({ role: "user", content: text, context });
      const history = toApiMessages(useLlmChatStore.getState().turns);
      const id = add({ role: "assistant", content: "", pending: true });
      const ctrl = new AbortController();
      abortRef.current = ctrl;
      setBusy(true);
      try {
        await streamChat(
          history,
          (e) => {
            if (e.error) update(id, () => ({ error: e.error }));
            else if (e.context) update(id, () => ({ contextInfo: e.context }));
            else update(id, (t) => ({
              content: t.content + (e.content ?? ""),
              reasoning: e.reasoning ? (t.reasoning ?? "") + e.reasoning : t.reasoning,
            }));
          },
          { signal: ctrl.signal, think, context },
        );
      } catch (e) {
        if (!ctrl.signal.aborted) update(id, () => ({ error: e instanceof Error ? e.message : String(e) }));
      } finally {
        update(id, (t) => ({
          pending: false,
          content: ctrl.signal.aborted && t.content ? `${t.content} …` : t.content,
          error: !t.error && !t.content.trim() ? (ctrl.signal.aborted ? "abgebrochen" : "keine Antwort erhalten") : t.error,
        }));
        abortRef.current = null;
        setBusy(false);
        void refreshStatus();
      }
    },
    [think, sources, refreshStatus],
  );

  const st = statusLine(status, statusError);

  // Eingeklappt: schmale Leiste mit Button zum Einblenden (Komponente bleibt gemountet → kein Nachrichtenverlust).
  if (collapsed) {
    return (
      <aside className={`w-9 flex-shrink-0 border-r border-[var(--line)] ${RAIL_BG} flex flex-col items-center`}>
        <button onClick={onToggle} title="KI-Chat einblenden" aria-label="KI-Chat einblenden" className={`mt-3.5 ${TOGGLE}`}>
          <PanelLeftOpen className="h-3.5 w-3.5" strokeWidth={1.75} />
        </button>
        <span className={`mt-3 dot ${DOT[st.tone]}`} title={st.text} />
        <span className="mt-3 eyebrow [writing-mode:vertical-rl] rotate-180 select-none">KI-Chat</span>
      </aside>
    );
  }

  return (
    <aside className={`w-80 flex-shrink-0 border-r border-[var(--line)] ${RAIL_BG} flex flex-col min-h-0`}>
      <div className="flex items-center justify-between pl-4 pr-3 h-14 border-b border-[var(--line)]">
        <div className="flex items-center gap-2 min-w-0">
          <span className={`dot ${DOT[st.tone]}`} />
          <div className="min-w-0">
            <div className="eyebrow">KI-Chat · lokal</div>
            <div className="text-[10px] font-mono text-[var(--fg-faint)] truncate" title={status?.error ?? statusError ?? status?.baseUrl ?? ""}>
              {st.text}
            </div>
          </div>
        </div>
        <div className="flex items-center gap-0.5">
          <button onClick={() => { void refreshStatus(); refreshSources(); }} title="Status neu prüfen" aria-label="Status neu prüfen" className={TOGGLE}>
            <RefreshCw className="h-3.5 w-3.5" strokeWidth={1.75} />
          </button>
          <button onClick={clear} disabled={busy || turns.length === 0} title="Verlauf leeren" aria-label="Verlauf leeren" className={`${TOGGLE} disabled:opacity-40`}>
            <Trash2 className="h-3.5 w-3.5" strokeWidth={1.75} />
          </button>
          {onToggle && (
            <button onClick={onToggle} title="KI-Chat einklappen" aria-label="KI-Chat einklappen" className={TOGGLE}>
              <PanelLeftClose className="h-3.5 w-3.5" strokeWidth={1.75} />
            </button>
          )}
        </div>
      </div>

      <div ref={listRef} className="flex-1 overflow-y-auto px-3 py-3 space-y-2.5">
        {turns.length === 0 && <EmptyHint tone={st.tone} status={status} />}
        {turns.map((t) => <Bubble key={t.id} turn={t} sources={sources} />)}
      </div>

      <AskBar onOpenContext={refreshSources} sources={sources} selected={ctxSel} busy={busy} think={think} onThink={setThink} onSend={send} onStop={() => abortRef.current?.abort()} />
    </aside>
  );
}

function EmptyHint({ tone, status }: { tone: "on" | "warn" | "off"; status: LlmStatus | null }) {
  return (
    <div className="rounded-xl border border-[var(--line)] bg-[rgba(14,33,57,0.45)] px-3 py-2.5 text-[12px] leading-relaxed text-[var(--fg-dim)]">
      {tone === "on" ? (
        <>Frag die lokale KI, z. B. „Welche ALPHA-Studie war am nächsten an einem Kandidaten?“ oder „Erkläre kumulatives Delta“.
          Unten rechts wählst du, welche Research-Ergebnisse als Kontext mitgehen.</>
      ) : (
        <>
          Die lokale KI ist nicht bereit. Starte deinen Server (z. B. <span className="font-mono">ollama serve</span> und{" "}
          <span className="font-mono">ollama pull {status?.model ?? "qwen3.5"}</span>) oder passe <span className="font-mono">LocalLlm</span> in
          den Backend-Einstellungen an.
          {status?.error && <div className="mt-1.5 font-mono text-[10px] text-[var(--fg-faint)] break-words">{status.error}</div>}
        </>
      )}
      <div className="mt-2 text-[10px] text-[var(--fg-faint)]">Nur Text-Antworten – keine Orders, keine Signale.</div>
    </div>
  );
}

function Bubble({ turn, sources }: { turn: ChatTurn; sources: ContextSource[] }) {
  const isUser = turn.role === "user";
  const ctx = isUser ? null : contextSummary(turn.contextInfo, sources);
  return (
    <div
      className={
        isUser
          ? "ml-6 rounded-xl rounded-br-sm border border-[rgba(60,240,160,0.3)] bg-[linear-gradient(180deg,rgba(60,240,160,0.12),rgba(34,184,240,0.06))] px-3 py-2 text-[var(--fg)]"
          : "mr-6 rounded-xl rounded-bl-sm border border-[var(--line)] bg-[rgba(14,33,57,0.65)] px-3 py-2 text-[var(--fg-dim)]"
      }
    >
      <div className={`eyebrow mb-1 ${isUser ? "text-[var(--key)]" : ""}`}>{isUser ? "Du" : "KI"}</div>
      {turn.reasoning && (
        <details className="mb-1.5">
          <summary className="cursor-pointer text-[10px] font-mono text-[var(--fg-faint)] hover:text-[var(--fg-dim)]">Denkweg</summary>
          <p className="mt-1 whitespace-pre-wrap text-[11px] leading-relaxed text-[var(--fg-faint)]">{turn.reasoning}</p>
        </details>
      )}
      {turn.content && <p className="whitespace-pre-wrap break-words text-[13px] leading-relaxed">{turn.content}</p>}
      {turn.pending && !turn.content && <p className="text-[12px] font-mono text-[var(--gold)] animate-pulse">denkt …</p>}
      {turn.error && <p className="text-[12px] text-[var(--red)] break-words">{turn.error}</p>}
      {ctx && (
        <div className="mt-1.5 flex items-start gap-1 text-[10px] font-mono text-[var(--fg-faint)]">
          <BookOpen className="h-3 w-3 mt-px flex-shrink-0" strokeWidth={1.75} /> <span>{ctx}</span>
        </div>
      )}
      <div className="mt-1 text-[9px] font-mono text-[var(--fg-faint)]">{new Date(turn.timestamp).toLocaleTimeString()}</div>
    </div>
  );
}

function AskBar({ onOpenContext, sources, selected, busy, think, onThink, onSend, onStop }: {
  onOpenContext: () => void; sources: ContextSource[]; selected: string[];
  busy: boolean; think: boolean; onThink: (v: boolean) => void; onSend: (text: string) => void; onStop: () => void;
}) {
  const [query, setQuery] = useState("");
  const [ctxOpen, setCtxOpen] = useState(false);
  const setContext = useLlmChatStore((s) => s.setContext);
  const active = validContext(sources, selected);
  const tokens = contextTokens(sources, selected);
  const toggle = (k: string) => setContext(selected.includes(k) ? selected.filter((x) => x !== k) : [...selected, k]);

  const submit = () => {
    const q = query.trim();
    if (!q || busy) return;
    onSend(q);
    setQuery("");
  };

  return (
    <div className="border-t border-[var(--line)] p-3">
      {ctxOpen && (
        <div className="mb-2 max-h-72 overflow-y-auto rounded-xl border border-[var(--line-2)] bg-[rgba(2,13,30,0.92)] p-2">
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
          <div className={`px-1 pt-1.5 text-[10px] font-mono ${tokens > CONTEXT_WARN_TOKENS ? "text-[var(--gold)]" : "text-[var(--fg-faint)]"}`}>
            zusammen ~{tokens.toLocaleString("de-DE")} Token
            {tokens > CONTEXT_WARN_TOKENS && " – Kontextfenster des KI-Servers prüfen (Ollama: OLLAMA_CONTEXT_LENGTH), sonst wird still abgeschnitten."}
          </div>
        </div>
      )}
      <form
        onSubmit={(e) => { e.preventDefault(); submit(); }}
        className="flex items-end gap-2 rounded-xl border border-[var(--line-2)] bg-[rgba(2,13,30,0.8)] pl-3 pr-1.5 py-1.5 transition-colors focus-within:border-[rgba(60,240,160,0.6)] focus-within:shadow-[0_0_18px_-8px_rgba(60,240,160,0.8)]"
      >
        <textarea
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); submit(); } }}
          rows={Math.min(5, Math.max(1, query.split("\n").length))}
          placeholder="Frage an die lokale KI …"
          aria-label="Frage an die lokale KI"
          className="flex-1 min-w-0 resize-none bg-transparent py-1.5 text-sm text-[var(--fg)] placeholder:text-[var(--fg-faint)] focus:outline-none"
        />
        {busy ? (
          <button type="button" onClick={onStop} title="Antwort abbrechen" aria-label="Antwort abbrechen"
            className="h-8 w-8 grid place-items-center rounded-lg border border-[var(--line-2)] text-[var(--red)] hover:bg-[rgba(240,86,106,0.12)] transition">
            <Square className="h-3.5 w-3.5" strokeWidth={2.5} />
          </button>
        ) : (
          <button type="submit" disabled={!query.trim()} title="Senden (Enter)" aria-label="Senden"
            className="h-8 w-8 grid place-items-center rounded-lg bg-grad-brand text-[var(--bg)] shadow-brand hover:brightness-110 transition disabled:opacity-40">
            <ArrowUp className="h-4 w-4" strokeWidth={2.5} />
          </button>
        )}
      </form>
      <div className="mt-2 flex items-center justify-between gap-2">
        <label className="flex items-center gap-1.5 text-[10px] font-mono text-[var(--fg-faint)] select-none cursor-pointer"
          title="Qwen-Denkmodus: gründlicher, aber langsamer">
          <input type="checkbox" checked={think} onChange={(e) => onThink(e.target.checked)} disabled={busy} className="accent-[var(--key)]" />
          <Brain className="h-3 w-3" strokeWidth={1.75} /> Denkmodus
        </label>
        <button type="button" onClick={() => { if (!ctxOpen) onOpenContext(); setCtxOpen((v) => !v); }} aria-expanded={ctxOpen}
          title="Research-Ergebnisse als Kontext mitschicken"
          className={`flex items-center gap-1 rounded-md px-1.5 py-0.5 text-[10px] font-mono transition-colors ${
            active.length ? "text-[var(--key)] hover:bg-[rgba(60,240,160,0.1)]" : "text-[var(--fg-faint)] hover:text-[var(--fg-dim)]"}`}>
          <BookOpen className="h-3 w-3" strokeWidth={1.75} />
          {active.length ? `Kontext: ${active.length} · ~${(tokens / 1000).toLocaleString("de-DE", { maximumFractionDigits: 1 })}k` : "Kontext: aus"}
        </button>
      </div>
    </div>
  );
}
