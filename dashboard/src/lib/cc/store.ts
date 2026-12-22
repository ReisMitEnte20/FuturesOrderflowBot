// Kommandozentrale – gemeinsamer Datenzustand (Polling mit Referenzzählung). Nur lesend: keine schreibenden Endpunkte.
// Fehler werden ausdrücklich gehalten (error + okAt), letzte gültige Daten bleiben sichtbar, aber als veraltet erkennbar.
import { useEffect } from "react";
import { create } from "zustand";
import { ccApi, type CcOverview, type CompareResponse, type Decision, type StrategyDetail } from "@/lib/ccApi";
import { mergeDecisions } from "./feed";

export interface Remote<T> {
  data: T | null;
  error: string | null;
  /** Zeitpunkt (ms) der letzten erfolgreichen Antwort */
  okAt: number | null;
  /** Zeitpunkt (ms) des letzten Fehlers */
  errAt: number | null;
}
const empty = <T,>(): Remote<T> => ({ data: null, error: null, okAt: null, errAt: null });

const SEL_KEY = "cc.selectedStrategy";

interface CcState {
  overview: Remote<CcOverview>;
  details: Record<string, Remote<StrategyDetail>>;
  feed: Remote<Decision[]>;
  compare: Remote<CompareResponse> & { key: string | null };
  selected: string | null;
  /** Sprungziel im Chart (Marktzeit ms) – gesetzt vom Feed */
  jump: { ms: number; at: number } | null;
  select: (id: string) => void;
  jumpTo: (ms: number) => void;
}

export const useCc = create<CcState>((set) => ({
  overview: empty(),
  details: {},
  feed: empty(),
  compare: { ...empty<CompareResponse>(), key: null },
  selected: typeof localStorage !== "undefined" ? localStorage.getItem(SEL_KEY) : null,
  jump: null,
  select: (id) => {
    try { localStorage.setItem(SEL_KEY, id); } catch { /* ohne Speicher weiter */ }
    set({ selected: id });
  },
  jumpTo: (ms) => set({ jump: { ms, at: Date.now() } }),
}));

const errText = (e: unknown) => (e instanceof Error ? e.message : String(e));

// ------------------------------------------------------------------ Polling mit Referenzzählung
type Poller = { refs: number; timer: ReturnType<typeof setInterval> | null; run: () => Promise<void>; every: number };
const pollers = new Map<string, Poller>();

function acquire(key: string, every: number, run: () => Promise<void>): () => void {
  let p = pollers.get(key);
  if (!p) {
    p = { refs: 0, timer: null, run, every };
    pollers.set(key, p);
  }
  p.refs++;
  if (p.refs === 1) {
    void p.run();
    p.timer = setInterval(() => { if (typeof document === "undefined" || !document.hidden) void p!.run(); }, every);
  }
  return () => {
    const q = pollers.get(key);
    if (!q) return;
    q.refs--;
    if (q.refs <= 0) {
      if (q.timer) clearInterval(q.timer);
      pollers.delete(key);
    }
  };
}

async function loadOverview() {
  try {
    const data = await ccApi.overview();
    useCc.setState((s) => ({ overview: { ...s.overview, data, error: null, okAt: Date.now() } }));
  } catch (e) {
    useCc.setState((s) => ({ overview: { ...s.overview, data: ageOverview(s.overview.data, s.overview.okAt), error: errText(e), errAt: Date.now() } }));
  }
}

/** Ohne frische Antwort darf nichts als aktiv/scharf erscheinen: ab 10 s ohne Antwort gelten alle Strategien als veraltet. */
export function markStale<T extends { stale: boolean; telemetryAgeSeconds: number | null; orderCapable: boolean; status: string }>(s: T, okAt: number | null, now = Date.now()): T {
  if (okAt == null || now - okAt <= STALE_MS || s.status === "RESEARCH_ONLY") return s;
  const extra = (now - okAt) / 1000;
  return { ...s, stale: true, orderCapable: false, telemetryAgeSeconds: (s.telemetryAgeSeconds ?? 0) + extra };
}
const STALE_MS = 10_000;
function ageOverview(d: CcOverview | null, okAt: number | null): CcOverview | null {
  if (!d || okAt == null || Date.now() - okAt <= STALE_MS) return d;
  return { ...d, strategies: d.strategies.map((x) => markStale(x, okAt)) };
}

async function loadDetail(id: string) {
  try {
    const data = await ccApi.strategy(id);
    useCc.setState((s) => ({ details: { ...s.details, [id]: { ...(s.details[id] ?? empty()), data, error: null, okAt: Date.now() } } }));
  } catch (e) {
    useCc.setState((s) => {
      const cur = s.details[id] ?? empty<StrategyDetail>();
      return { details: { ...s.details, [id]: { ...cur, data: cur.data ? markStale(cur.data, cur.okAt) : null, error: errText(e), errAt: Date.now() } } };
    });
  }
}

async function loadFeed() {
  try {
    const incoming = await ccApi.feed();
    useCc.setState((s) => ({ feed: { ...s.feed, data: mergeDecisions(s.feed.data ?? [], incoming, 1500), error: null, okAt: Date.now() } }));
  } catch (e) {
    useCc.setState((s) => ({ feed: { ...s.feed, error: errText(e), errAt: Date.now() } }));
  }
}

/** Übersicht (Status, Infrastruktur, PnL-Blöcke, Strategien) – alle 2 s. */
export function useOverview(): Remote<CcOverview> {
  useEffect(() => acquire("overview", 2000, loadOverview), []);
  return useCc((s) => s.overview);
}

/** Detail einer Strategie (Bedingungen, Levels, Risiko, Trades) – alle 2 s. */
export function useStrategyDetail(id: string | null | undefined): Remote<StrategyDetail> {
  useEffect(() => (id ? acquire(`detail:${id}`, 2000, () => loadDetail(id)) : undefined), [id]);
  return useCc((s) => (id ? s.details[id] : undefined)) ?? EMPTY_DETAIL;
}
const EMPTY_DETAIL: Remote<StrategyDetail> = empty();

/** Entscheidungs-Feed – alle 3 s, zusammengeführt ohne Duplikate. */
export function useFeed(): Remote<Decision[]> {
  useEffect(() => acquire("feed", 3000, loadFeed), []);
  return useCc((s) => s.feed);
}

/** Vergleichsdaten (Trades je Strategie) – einmalig je Zeitraum, danach alle 60 s. */
export function useCompare(from?: string | null, to?: string | null): Remote<CompareResponse> {
  const key = `${from ?? ""}|${to ?? ""}`;
  useEffect(
    () =>
      acquire(`compare:${key}`, 60_000, async () => {
        try {
          const data = await ccApi.compare(from ?? undefined, to ?? undefined);
          useCc.setState({ compare: { data, error: null, okAt: Date.now(), errAt: null, key } });
        } catch (e) {
          useCc.setState((s) => ({ compare: { ...s.compare, error: errText(e), errAt: Date.now(), key } }));
        }
      }),
    [key, from, to],
  );
  return useCc((s) => s.compare);
}

/** Gewählte Strategie; fällt auf die erste orderfähige bzw. erste Strategie zurück. */
export function useSelectedStrategy(): [string | null, (id: string) => void] {
  const ov = useCc((s) => s.overview.data);
  const selected = useCc((s) => s.selected);
  const select = useCc((s) => s.select);
  const ids = ov?.strategies.map((s) => s.id) ?? [];
  const valid = selected && (ids.length === 0 || ids.includes(selected)) ? selected : ov?.strategies.find((s) => s.mode === "atas-sim")?.id ?? ids[0] ?? null;
  return [valid, select];
}

/** Details mehrerer Strategien (z. B. Journal: heutige Trades aller Strategien). */
export function useStrategyDetails(ids: string[]): Record<string, Remote<StrategyDetail>> {
  const key = ids.join(",");
  useEffect(() => {
    const rel = key ? key.split(",").map((id) => acquire(`detail:${id}`, 2000, () => loadDetail(id))) : [];
    return () => rel.forEach((r) => r());
  }, [key]);
  return useCc((s) => s.details);
}
