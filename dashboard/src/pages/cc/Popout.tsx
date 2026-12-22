// Kommandozentrale – schlanke Vollbildansichten für weitere Monitore (?popout=chart|inspector|feed|journal[&s=<id>]).
import { useSearchParams } from "react-router";
import { AlgorithmInspector } from "@/components/cc/AlgorithmInspector";
import { DecisionFeed } from "@/components/cc/DecisionFeed";
import { LiveChart } from "@/components/cc/LiveChart";
import { sessionText } from "@/components/cc/StrategySwitcher";
import { useMarketStream } from "@/lib/cc/marketStream";
import { useOverview, useSelectedStrategy, useStrategyDetail } from "@/lib/cc/store";
import { JournalView } from "./Journal";

export default function Popout({ kind }: { kind: string }) {
  const [q] = useSearchParams();
  const ov = useOverview();
  const [sel] = useSelectedStrategy();
  const id = q.get("s") || sel;
  const detail = useStrategyDetail(id);
  const info = useMarketStream();
  const strategies = ov.data?.strategies ?? [];
  const summary = strategies.find((s) => s.id === id) ?? null;
  return (
    <div className="flex h-full flex-col gap-1 p-1" data-testid={`popout-${kind}`}>
      {kind === "chart" && <LiveChart strategyId={id} levels={detail.data?.levels ?? []} decisions={detail.data?.decisions} className="min-h-0 flex-1" popout />}
      {kind === "inspector" && <AlgorithmInspector summary={summary} detail={detail} price={info.last} sessionText={sessionText(ov.data)} className="min-h-0 flex-1" popout />}
      {kind === "feed" && <DecisionFeed strategies={strategies} selected={id} className="min-h-0 flex-1" popout limit={500} />}
      {kind === "journal" && <JournalView compact />}
      {!["chart", "inspector", "feed", "journal"].includes(kind) && <p className="p-4 text-[var(--fg-dim)]">Unbekannte Pop-out-Ansicht „{kind}“. Möglich: chart, inspector, feed, journal.</p>}
    </div>
  );
}
