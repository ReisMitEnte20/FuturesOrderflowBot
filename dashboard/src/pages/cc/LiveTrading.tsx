// Kommandozentrale – Live Trading: Arbeitsfläche für eine Strategie. Chart füllt die Höhe, rechts Position,
// Inspector und Feed. Nur Beobachtung – Bedienung (Start/Stop/Scharf) ausschließlich in ATAS.
import { AlgorithmInspector } from "@/components/cc/AlgorithmInspector";
import { DecisionFeed } from "@/components/cc/DecisionFeed";
import { LiveChart } from "@/components/cc/LiveChart";
import { PositionCard } from "@/components/cc/PositionRisk";
import { StrategySwitcher, sessionText } from "@/components/cc/StrategySwitcher";
import { RemoteState, useNow } from "@/components/cc/ui";
import { TimeAndSales } from "@/components/cc/TimeAndSales";
import { useMarketStream } from "@/lib/cc/marketStream";
import { useOverview, useSelectedStrategy, useStrategyDetail } from "@/lib/cc/store";

export default function LiveTrading() {
  const ov = useOverview();
  const now = useNow(1000);
  const [selected, select] = useSelectedStrategy();
  const detail = useStrategyDetail(selected);
  const info = useMarketStream();
  const strategies = ov.data?.strategies ?? [];
  const summary = strategies.find((s) => s.id === selected) ?? null;
  const position = detail.data?.position ?? summary?.position ?? null;

  return (
    <div className="flex min-h-[640px] flex-col gap-2 p-2 md:p-3 lg:h-full" data-testid="cc-live">
      <RemoteState error={ov.error} okAt={ov.okAt} errAt={ov.errAt} now={now} what="Übersicht" />
      <StrategySwitcher strategies={strategies} selected={selected} onSelect={select} />
      <div className="grid grid-cols-1 gap-2 lg:min-h-0 lg:flex-1 lg:grid-cols-[minmax(0,1fr)_340px] 2xl:grid-cols-[minmax(0,1fr)_380px_340px]">
        <div className="flex min-h-[420px] min-w-0 flex-col gap-2">
          <LiveChart strategyId={selected} levels={detail.data?.levels ?? []} decisions={detail.data?.decisions} className="min-h-[420px] flex-1" />
        </div>
        <div className="flex min-h-0 flex-col gap-2">
          <PositionCard position={position} strategyName={summary?.name} price={info.last} />
          <AlgorithmInspector summary={summary} detail={detail} price={info.last} sessionText={sessionText(ov.data)} className="min-h-[360px] flex-1" />
        </div>
        <div className="flex min-h-0 flex-col gap-2 lg:col-span-2 2xl:col-span-1">
          <DecisionFeed strategies={strategies} selected={selected} className="min-h-[280px] flex-1" />
          <TimeAndSales className="h-[260px]" />
        </div>
      </div>
    </div>
  );
}
