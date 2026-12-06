// Feste Steuerleiste direkt unter dem Replay-Chart: Zurück | Play/Pause | ein Schritt weiter | Geschwindigkeit | Zeitleiste | Marktzeit.
// Eine Einheit ist beim Tick-Lauf ein Trade, beim OHLC-Lauf eine Kerze. Kein stummer Button: Ladezustand und Sperrgrund stehen in der Leiste.
import { cn } from "@/lib/utils";

export interface ReplayBarProps {
  unit: "Trade" | "Kerze";
  playing: boolean; atEnd: boolean;
  onPlay: () => void; onPause: () => void; onStep: (d: number) => void;
  speeds: { value: number; label: string }[]; speed: number; onSpeed: (s: number) => void;
  pos: number; max: number; onSeek: (pos: number) => void;
  time: string; posLabel?: string;
  /** Daten werden noch geladen – Steuerung gesperrt, mit sichtbarem Grund. */
  loading?: string | null;
  /** Steuerung nicht möglich (z. B. Datenquelle fehlt) – kurzer Grund. */
  blocked?: string | null;
}

const btn = "h-9 min-w-9 rounded-md border border-[var(--line-2)] px-3 text-[13px] text-[var(--fg)] transition-colors duration-100 hover:bg-[var(--panel-3)] disabled:cursor-not-allowed disabled:opacity-40 motion-reduce:transition-none";

export function ReplayBar(p: ReplayBarProps) {
  const off = !!p.loading || !!p.blocked || p.max <= 0;
  return (
    <div className="flex flex-wrap items-center gap-2 rounded-lg border border-[var(--line-2)] bg-[var(--bg-2)] px-2 py-1.5" data-testid="replay-bar"
      data-playing={p.playing} data-pos={p.pos} data-at-end={p.atEnd}>
      <button className={btn} disabled={off || p.pos <= 0} onClick={() => p.onStep(-1)} data-testid="replay-back" title={`1 ${p.unit} zurück`} aria-label={`1 ${p.unit} zurück`}>◀</button>
      {p.playing
        ? <button className={cn(btn, "w-24 border-[var(--key)] bg-[var(--key)] font-semibold text-black hover:bg-[var(--key)]")} onClick={p.onPause} data-testid="replay-pause">❚❚ Pause</button>
        : <button className={cn(btn, "w-24 border-[var(--key)] bg-[var(--key)] font-semibold text-black hover:bg-[var(--key)]")} disabled={off || p.atEnd} onClick={p.onPlay} data-testid="replay-play"
            title={p.atEnd ? "Ende erreicht" : undefined}>▶ Play</button>}
      <button className={btn} disabled={off || p.atEnd} onClick={() => p.onStep(1)} data-testid="replay-step" title={`1 ${p.unit} weiter`} aria-label={`1 ${p.unit} weiter`}>▶|</button>
      <div className="flex rounded-md border border-[var(--line-2)] p-0.5" role="group" aria-label="Geschwindigkeit">
        {p.speeds.map((s) => (
          <button key={s.value} onClick={() => p.onSpeed(s.value)} aria-pressed={p.speed === s.value} data-testid={`replay-speed-${s.value}`}
            className={cn("h-7 rounded px-2 text-[12px]", p.speed === s.value ? "bg-[var(--panel-3)] font-semibold text-[var(--fg)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]")}>{s.label}</button>
        ))}
      </div>
      <input type="range" min={0} max={Math.max(0, p.max)} value={Math.min(p.pos, Math.max(0, p.max))} disabled={off}
        onChange={(e) => p.onSeek(Number(e.target.value))} className="min-w-[180px] flex-1 accent-[var(--key)]" aria-label="Zeitleiste" data-testid="replay-slider" />
      <span className="mono whitespace-nowrap text-[13px] tabular-nums text-[var(--fg)]" data-testid="replay-time">{p.time}</span>
      {p.posLabel && <span className="mono whitespace-nowrap text-[11px] tabular-nums text-[var(--fg-dim)]" data-testid="replay-pos">{p.posLabel}</span>}
      {p.loading && <span className="w-full text-[12px] text-[var(--cyan)]" role="status" data-testid="replay-loading">{p.loading}</span>}
      {p.blocked && <span className="w-full text-[12px] text-[var(--gold)]" role="alert" data-testid="replay-blocked">{p.blocked}</span>}
      {p.atEnd && !p.loading && !p.blocked && <span className="text-[11px] text-[var(--fg-dim)]" data-testid="replay-end">Ende erreicht</span>}
    </div>
  );
}

/** Echtzeit-Vielfache für Tick-Läufe (Marktzeit je Sekunde Wandzeit). */
export const TICK_SPEEDS = [{ value: 1, label: "1×" }, { value: 5, label: "5×" }, { value: 25, label: "25×" }, { value: 100, label: "100×" }];
