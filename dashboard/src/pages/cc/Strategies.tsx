// Kommandozentrale – Strategien: Übersichtstabelle + technische Schichten je Strategie (Matrix).
import type { Layer, StrategySummary } from "@/lib/ccApi";
import { StrategyTable } from "@/components/cc/StrategyTable";
import { DataNotice, Panel, RemoteState, StrategySwatch, useNow } from "@/components/cc/ui";
import { useOverview } from "@/lib/cc/store";
import { fmtAge } from "@/lib/cc/stale";
import { cn } from "@/lib/utils";

const LAYER_ORDER: Layer["id"][] = ["atas.process", "installed", "loaded", "started", "data.fresh", "sim.confirmed", "armed", "risk.allows", "session.allows", "signal", "order.sent", "order.ack", "fill"];

const LAYER_FALLBACK: Record<string, string> = {
  "atas.process": "ATAS läuft", installed: "Installiert", loaded: "Geladen", started: "Gestartet", "data.fresh": "Daten frisch",
  "sim.confirmed": "Simulator bestätigt", armed: "Scharf", "risk.allows": "Risiko erlaubt", "session.allows": "Session erlaubt",
  signal: "Signal", "order.sent": "Order gesendet", "order.ack": "Order bestätigt", fill: "Fill",
};

export function LayerMatrix({ strategies }: { strategies: StrategySummary[] }) {
  const label = (id: string) => strategies.flatMap((s) => s.layers).find((l) => l.id === id)?.label ?? LAYER_FALLBACK[id] ?? id;
  return (
    <div className="overflow-x-auto">
      <table className="cc-table min-w-[980px]" data-testid="layer-matrix">
        <thead>
          <tr>
            <th>Strategie</th>
            {LAYER_ORDER.map((id) => <th key={id} className="!text-center !normal-case !tracking-normal !text-[10.5px]">{label(id)}</th>)}
          </tr>
        </thead>
        <tbody>
          {strategies.map((s) => (
            <tr key={s.id} className="cc-row">
              <td><span className="flex items-center gap-2"><StrategySwatch id={s.id} /><span className="truncate">{s.name}</span></span></td>
              {LAYER_ORDER.map((id) => {
                const l = s.layers.find((x) => x.id === id);
                if (!l) return <td key={id} className="text-center text-[10.5px] text-[var(--cc-muted)] opacity-60" title="Von dieser Strategie nicht gemeldet">·</td>;
                const st = l.state;
                return (
                  <td key={id} className="text-center" title={`${l.label}: ${st}${l.detail ? `\n${l.detail}` : ""}\nQuelle: ${l.source}${l.ageSeconds != null ? `\nAlter: ${fmtAge(l.ageSeconds)}` : ""}`}>
                    <span className={cn("cc-num inline-block min-w-[34px] rounded-[3px] px-1 py-[1px] text-[10.5px]",
                      st === "yes" ? (id === "armed" ? "bg-[var(--cc-armed)] font-bold text-[#1a0b05]" : "bg-[rgba(38,199,154,0.14)] text-[var(--cc-up)]") :
                      st === "no" ? "bg-[rgba(127,149,173,0.12)] text-[var(--fg-dim)]" :
                      st === "n/a" ? "text-[var(--cc-muted)]" : "bg-[rgba(245,158,59,0.12)] text-[var(--cc-warn)]")}>
                      {st === "yes" ? "ja" : st === "no" ? "nein" : st === "n/a" ? "–" : "?"}
                    </span>
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
      <p className="px-3 py-2 text-[10.5px] text-[var(--cc-muted)]">Schichten sind strikt getrennt: „gestartet“ heißt nicht „scharf“, „Order gesendet“ heißt nicht „bestätigt“. „?“ = gemeldet, aber unbekannt (z. B. Telemetrie veraltet) · „·“ = von der Strategie nicht gemeldet.</p>
    </div>
  );
}

export default function Strategies() {
  const ov = useOverview();
  const now = useNow(1000);
  const strategies = ov.data?.strategies ?? [];
  return (
    <div className="flex flex-col gap-2 p-2 md:p-3" data-testid="cc-strategies">
      <RemoteState error={ov.error} okAt={ov.okAt} errAt={ov.errAt} now={now} what="Strategien" />
      <Panel title="Strategien" actions={<span className="text-[10.5px] text-[var(--cc-muted)]">Zeile anklicken → Detailseite</span>}>
        {strategies.length ? <StrategyTable strategies={strategies} /> : <DataNotice kind="empty">Keine Strategien gemeldet.</DataNotice>}
      </Panel>
      <Panel title="Technische Schichten">
        {strategies.length ? <LayerMatrix strategies={strategies} /> : <DataNotice kind="empty">–</DataNotice>}
      </Panel>
    </div>
  );
}
