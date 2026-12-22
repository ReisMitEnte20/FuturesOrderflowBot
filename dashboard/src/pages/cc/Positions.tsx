// Kommandozentrale – Positionen aller Strategien (Sim und Shadow getrennt gekennzeichnet). Nur Anzeige, keine Bedienelemente.
import { Link } from "react-router";
import { PositionCard } from "@/components/cc/PositionRisk";
import { DataNotice, Panel, Pill, PnlText, RemoteState, SourceTag, StrategySwatch, useNow } from "@/components/cc/ui";
import { useMarketStream } from "@/lib/cc/marketStream";
import { useOverview } from "@/lib/cc/store";
import { displayStatus, MODE_META, protectiveMeta } from "@/lib/cc/status";
import { fmtPrice, fmtR } from "@/lib/cc/format";

export default function Positions() {
  const ov = useOverview();
  const now = useNow(1000);
  const info = useMarketStream();
  const strategies = ov.data?.strategies ?? [];
  const open = strategies.filter((s) => s.position);
  return (
    <div className="flex flex-col gap-2 p-2 md:p-3" data-testid="cc-positions">
      <RemoteState error={ov.error} okAt={ov.okAt} errAt={ov.errAt} now={now} what="Positionen" />
      {open.length > 0 ? (
        <div className="grid grid-cols-1 gap-2 lg:grid-cols-2 2xl:grid-cols-3">
          {open.map((s) => <PositionCard key={s.id} position={s.position} strategyName={s.name} price={info.last} />)}
        </div>
      ) : (
        <div className="cc-panel"><DataNotice kind="empty">{ov.data ? "Keine offenen Positionen – alle Strategien sind flat." : "Lade…"}</DataNotice></div>
      )}
      <Panel title="Alle Strategien">
        <div className="overflow-x-auto">
          <table className="cc-table min-w-[900px]">
            <thead><tr><th>Strategie</th><th>Modus</th><th>Status</th><th>Position</th><th className="num">Entry</th><th className="num">Stop</th><th className="num">Target</th><th className="num">Unrealisiert</th><th className="num">R</th><th>Stop-Order</th><th>Target-Order</th><th>Quelle</th></tr></thead>
            <tbody>
              {strategies.map((s) => {
                const p = s.position;
                const st = displayStatus(s);
                return (
                  <tr key={s.id} className="cc-row">
                    <td><Link to={`/strategies/${encodeURIComponent(s.id)}`} className="flex items-center gap-2 hover:text-[var(--cc-accent)]"><StrategySwatch id={s.id} />{s.name}</Link></td>
                    <td className="text-[11.5px] text-[var(--fg-dim)]">{MODE_META[s.mode].label}</td>
                    <td><Pill tone={st.tone}>{st.label}</Pill></td>
                    <td className={p ? (p.side === "Long" ? "cc-up cc-num" : "cc-down cc-num") : "text-[var(--cc-muted)]"}>{p ? `${p.side.toUpperCase()} ${p.qty}` : "flat"}</td>
                    <td className="num cc-num">{fmtPrice(p?.avg)}</td>
                    <td className="num cc-num">{fmtPrice(p?.stop)}</td>
                    <td className="num cc-num">{fmtPrice(p?.target)}</td>
                    <td className="num"><PnlText value={p?.unrealized ?? null} /></td>
                    <td className="num cc-num">{fmtR(p?.currentR)}</td>
                    <td>{p ? <Pill tone={protectiveMeta(p.stopOrder).tone}>{protectiveMeta(p.stopOrder).label}</Pill> : "–"}</td>
                    <td>{p ? <Pill tone={protectiveMeta(p.targetOrder).tone}>{protectiveMeta(p.targetOrder).label}</Pill> : "–"}</td>
                    <td>{p ? <SourceTag source={p.source} /> : "–"}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <p className="px-3 py-2 text-[10.5px] text-[var(--cc-muted)]">Eine nur geplante oder gesendete Schutzorder ist nicht bestätigt. Positionen werden ausschließlich in ATAS geführt und geschlossen.</p>
      </Panel>
    </div>
  );
}
