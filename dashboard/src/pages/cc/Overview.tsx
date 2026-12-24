// Cockpit (vorher „Overview“ + „Live Trading“, fast identische Seiten – jetzt eine). In 5 Sekunden soll klar sein, was passiert:
// oben Tageskennzahlen je Quelle, dann die gewählte Strategie (Chart in der Mitte, rechts Position + Inspector),
// darunter alle Strategien, Entscheidungs-Feed und Time & Sales. Nur Beobachtung – Bedienung ausschließlich in ATAS.
import { Navigate, useLocation } from "react-router";
import { AlgorithmInspector } from "@/components/cc/AlgorithmInspector";
import { DecisionFeed } from "@/components/cc/DecisionFeed";
import { LiveChart } from "@/components/cc/LiveChart";
import { PnlStrip, PositionCard } from "@/components/cc/PositionRisk";
import { StrategySwitcher, sessionText } from "@/components/cc/StrategySwitcher";
import { StrategyTable } from "@/components/cc/StrategyTable";
import { TimeAndSales } from "@/components/cc/TimeAndSales";
import { CandidateCardLoader } from "@/components/results/GenesisCandidates";
import { DataNotice, Panel, RemoteState, useNow } from "@/components/cc/ui";
import { useMarketStream } from "@/lib/cc/marketStream";
import { useOverview, useSelectedStrategy, useStrategyDetail } from "@/lib/cc/store";

export default function Overview() {
  const loc = useLocation();
  const p = new URLSearchParams(loc.search);
  // Frühere Startseite (Marktdaten) mit Parametern: alte Lesezeichen weiterleiten.
  if (p.has("tab") || p.has("day")) { p.set("sec", "recorder"); return <Navigate to={`/datacenter?${p}`} replace />; }
  return <Cockpit />;
}

function Cockpit() {
  const ov = useOverview();
  const now = useNow(1000);
  const [selected, select] = useSelectedStrategy();
  const detail = useStrategyDetail(selected);
  const info = useMarketStream();
  const strategies = ov.data?.strategies ?? [];
  const summary = strategies.find((s) => s.id === selected) ?? null;
  const position = detail.data?.position ?? summary?.position ?? null;

  return (
    <div className="flex flex-col gap-2 p-2 md:p-3" data-testid="cc-overview">
      <RemoteState error={ov.error} okAt={ov.okAt} errAt={ov.errAt} now={now} what="Übersicht" />
      {ov.data && (
        <div>
          <div className="mb-1 flex items-center gap-2 px-0.5">
            <span className="cc-title">Heute je Quelle</span>
            <span className="text-[10.5px] text-[var(--cc-muted)]">Sim-Fills, Shadow und Backtest werden nie zusammengerechnet</span>
          </div>
          <PnlStrip blocks={ov.data.pnl} />
        </div>
      )}

      <StrategySwitcher strategies={strategies} selected={selected} onSelect={select} />

      <div className="grid min-h-0 grid-cols-1 gap-2 xl:grid-cols-[minmax(0,1fr)_360px] 2xl:grid-cols-[minmax(0,1fr)_400px]">
        <LiveChart strategyId={selected} levels={detail.data?.levels ?? []} decisions={detail.data?.decisions} className="h-[460px] lg:h-[560px] 2xl:h-[640px]" compact={false} />
        <div className="flex min-h-0 flex-col gap-2 xl:h-[560px] 2xl:h-[640px]">
          <PositionCard position={position} strategyName={summary?.name} price={info.last} />
          <AlgorithmInspector summary={summary} detail={detail} price={info.last} sessionText={sessionText(ov.data)} className="min-h-[340px] flex-1" />
        </div>
      </div>

      <div className="grid grid-cols-1 gap-2 xl:grid-cols-[minmax(0,1fr)_360px] 2xl:grid-cols-[minmax(0,1fr)_400px_320px]">
        <Panel title="Strategien" actions={<span className="text-[10.5px] text-[var(--cc-muted)]">Zeile anklicken → Detailseite</span>}>
          {strategies.length ? <StrategyTable strategies={strategies} selected={selected} /> : <DataNotice kind={ov.error ? "error" : "empty"}>{ov.error ? "Keine Strategiedaten – Backend nicht erreichbar." : "Lade Strategien…"}</DataNotice>}
        </Panel>
        <DecisionFeed strategies={strategies} selected={selected} className="h-[340px]" />
        <TimeAndSales className="h-[340px] xl:col-span-2 2xl:col-span-1" />
      </div>

      {/* Forschung (historisch) – bewusst unter den Live-Bereichen, klar beschriftet. */}
      <CandidateCardLoader compact />
    </div>
  );
}
