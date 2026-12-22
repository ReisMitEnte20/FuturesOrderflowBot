// Kommandozentrale – Risk Management: Risikosicht je Strategie (aus RiskView), Quelle je Karte. Nur Anzeige.
import { PnlStrip, RiskCard } from "@/components/cc/PositionRisk";
import { DataNotice, RemoteState, useNow } from "@/components/cc/ui";
import { useOverview, useStrategyDetails } from "@/lib/cc/store";

export default function Risk() {
  const ov = useOverview();
  const now = useNow(1000);
  const strategies = (ov.data?.strategies ?? []).filter((s) => s.mode !== "research");
  const details = useStrategyDetails(strategies.map((s) => s.id));
  return (
    <div className="flex flex-col gap-2 p-2 md:p-3" data-testid="cc-risk">
      <RemoteState error={ov.error} okAt={ov.okAt} errAt={ov.errAt} now={now} what="Risiko" />
      {ov.data && <PnlStrip blocks={ov.data.pnl} />}
      {strategies.length === 0 && <div className="cc-panel"><DataNotice kind="empty">Keine aktiven Strategien.</DataNotice></div>}
      <div className="grid grid-cols-1 gap-2 xl:grid-cols-2 2xl:grid-cols-3">
        {strategies.map((s) => <RiskCard key={s.id} risk={details[s.id]?.data?.risk} title={s.name} />)}
      </div>
      <p className="px-1 text-[10.5px] text-[var(--cc-muted)]">Limits werden ausschließlich in ATAS/config/ durchgesetzt. Diese Seite zeigt die gemeldeten Werte; sie kann nichts freigeben oder sperren.</p>
    </div>
  );
}
