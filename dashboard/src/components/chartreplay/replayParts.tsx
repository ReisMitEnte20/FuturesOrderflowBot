// Gemeinsame Bausteine des Replays: Zeitformatierer je Börsen-Zeitzone und die Footprint-Leiter der gewählten Kerze.
// (Bisher Teil von DayReplay.tsx; dorthin gibt es keinen eigenen Arbeitsbereich mehr.)
import { Link } from "react-router";
import { cn } from "@/lib/utils";
import type { footprint } from "@/lib/chartReplay";

/** Funktionierender 4RxV-Replay: echter Tick-Mitschnitt London 03.12. (RangeXvBarBuilder, Scale 2), Trade 8. */
export const REAL_4RXV_LINK = "/backtesting?view=replay&mrun=mtf-20261204-042447-ticks-20261203-basis&trade=7";
/** Grund am Charttyp „4RxV“, wenn die Daten keine echten Einzeltrades enthalten (Regel selbst ist gegen ATAS geprüft). */
export const RANGE_NOTE = "4RxV braucht echte Einzeltrades. Diese Daten sind aus 1m-Kerzen erzeugt (Reihenfolge innerhalb der Minute erfunden) – ein 4RxV-Verlauf daraus wäre nicht echt.";

/** Sichtbarer Grund + Direktlink statt eines kommentarlos grauen Knopfs. */
export function RangeUnavailable({ reason, testid = "range-unavailable" }: { reason: string; testid?: string }) {
  return (
    <div className="flex flex-wrap items-baseline gap-x-2 rounded-md border border-[var(--gold)] px-2 py-1 text-[12px]" data-testid={testid} role="note">
      <span className="text-[var(--gold)]">4RxV aus:</span><span className="text-[var(--fg)]">{reason}</span>
      <Link to={REAL_4RXV_LINK} className="text-[var(--key)] underline" data-testid={`${testid}-link`}>Echten 4RxV-Replay öffnen (London 03.12., echte Ticks) →</Link>
    </div>
  );
}

/** 100-ns-Einheiten je Sekunde. */
export const UNITS_PER_SEC = 10_000_000;

// Formatierer je Börsen-Zeitzone der Session (New York bzw. London), einmal erzeugt.
const fmtCache = new Map<string, { full: Intl.DateTimeFormat; hm: Intl.DateTimeFormat; tz: Intl.DateTimeFormat }>();
export function tzFormats(tz: string) {
  let f = fmtCache.get(tz);
  if (!f) {
    f = {
      full: new Intl.DateTimeFormat("de-DE", { timeZone: tz, hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23" }),
      hm: new Intl.DateTimeFormat("de-DE", { timeZone: tz, hour: "2-digit", minute: "2-digit", hourCycle: "h23" }),
      // Kürzel wie an der Börse üblich: London GMT/BST (en-GB), New York EST/EDT (en-US).
      tz: new Intl.DateTimeFormat(tz.startsWith("Europe/") ? "en-GB" : "en-US", { timeZone: tz, timeZoneName: "short" }),
    };
    fmtCache.set(tz, f);
  }
  return f;
}
export const tzShortOf = (tz: string, ms: number) => tzFormats(tz).tz.formatToParts(ms).find((p) => p.type === "timeZoneName")?.value ?? "";

const nf = new Intl.NumberFormat("de-DE");

/** Netzwerkfehler (Backend nicht gestartet/erreichbar) – im Unterschied zu einer Fehlermeldung des Servers. */
export const isOffline = (msg: string) => /Failed to fetch|NetworkError|Load failed|ERR_CONNECTION|ECONNREFUSED/i.test(msg);

/** Kompakter Umschalter (eine Auswahl aus wenigen Werten), z. B. Session oder Charttyp. */
export function Seg<T extends string>({ label, value, options, onChange, testid }: {
  label: string; value: T; options: { key: T; label: string; disabled?: boolean; title?: string }[]; onChange: (v: T) => void; testid?: string;
}) {
  return (
    <div className="flex items-center gap-2">
      <span className="text-[11px] text-[var(--fg-faint)]">{label}</span>
      <div role="radiogroup" aria-label={label} className="flex rounded-md border border-[var(--line-2)] p-0.5">
        {options.map((o) => (
          <button key={o.key} role="radio" aria-checked={value === o.key} disabled={o.disabled} title={o.title} data-testid={testid ? `${testid}-${o.key}` : undefined}
            onClick={() => value !== o.key && onChange(o.key)}
            className={cn("h-[26px] rounded px-3 text-[12px] transition-colors duration-150 motion-reduce:transition-none",
              value === o.key ? "bg-grad-brand font-semibold text-[var(--bg)]" : "text-[var(--fg-dim)] hover:text-[var(--fg)]",
              o.disabled && "cursor-not-allowed opacity-40 hover:text-[var(--fg-dim)]")}>
            {o.label}
          </button>
        ))}
      </div>
    </div>
  );
}

/** Datenservice (Backend) nicht erreichbar: kurze Meldung, „Erneut versuchen“, technische Details aufklappbar. */
export function ServiceDown({ detail, onRetry }: { detail: string; onRetry: () => void }) {
  return (
    <div role="alert" className="fade-in rounded-lg border border-[var(--gold)] bg-[var(--panel)] p-3 space-y-1.5" data-testid="service-down">
      <div className="flex flex-wrap items-center gap-3">
        <b className="text-[13px] text-[var(--fg)]">Datenservice nicht erreichbar</b>
        <span className="text-[12px] text-[var(--fg-dim)]">Das lokale Backend antwortet nicht. Starte es und versuche es erneut.</span>
        <button onClick={onRetry} className="ml-auto h-8 rounded-md bg-grad-brand px-3 text-[12px] font-semibold text-[var(--bg)]" data-testid="retry">Erneut versuchen</button>
      </div>
      <details className="text-[11px] text-[var(--fg-faint)]">
        <summary className="cursor-pointer select-none">Technische Details</summary>
        <div className="mt-1 space-y-0.5 font-mono">
          <div>{detail || "keine Antwort"}</div>
          <div>Start: dotnet run --project src\TradingBot.DevDashboard\TradingBot.DevDashboard.csproj --launch-profile http</div>
        </div>
      </details>
    </div>
  );
}

export function FootprintLadder({ levels, title, partial }: { levels: ReturnType<typeof footprint>; title: string; partial: boolean }) {
  const max = levels.reduce((a, l) => Math.max(a, l.bid, l.ask), 1);
  const bid = levels.reduce((a, l) => a + l.bid, 0), ask = levels.reduce((a, l) => a + l.ask, 0);
  return (
    <div className="rounded-md border border-[var(--line)] bg-[var(--panel-3)] p-2 text-[11px]" data-testid="dr-footprint">
      <div className="mb-1 flex items-baseline gap-2"><b className="text-[var(--fg)]">Footprint</b><span className="text-[var(--fg-faint)]">{title}{partial ? " · laufend" : ""}</span></div>
      {!levels.length ? <div className="text-[var(--fg-dim)]">keine Ticks</div> : (
        <div className="max-h-[470px] overflow-y-auto">
          <table className="w-full font-mono">
            <thead><tr className="text-[var(--fg-faint)]"><th className="text-right font-normal">Bid</th><th className="font-normal">Preis</th><th className="text-left font-normal">Ask</th><th className="text-right font-normal">Δ</th></tr></thead>
            <tbody>
              {levels.map((l) => (
                <tr key={l.price}>
                  <td className="relative text-right"><span className="absolute inset-y-0 right-0 bg-[rgba(240,86,106,0.30)]" style={{ width: `${(100 * l.bid) / max}%` }} /><span className="relative">{l.bid || ""}</span></td>
                  <td className="px-1 text-center text-[var(--fg)]">{l.price}</td>
                  <td className="relative text-left"><span className="absolute inset-y-0 left-0 bg-[rgba(60,240,160,0.28)]" style={{ width: `${(100 * l.ask) / max}%` }} /><span className="relative">{l.ask || ""}</span></td>
                  <td className={cn("text-right", l.ask - l.bid >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{l.ask - l.bid}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {levels.length > 0 && <div className="mt-1 text-[var(--fg-dim)]">Σ Bid {nf.format(bid)} · Σ Ask {nf.format(ask)} · Δ {nf.format(ask - bid)}</div>}
    </div>
  );
}
