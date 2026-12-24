// Hub „Archiv“: frühere Forschungsoberflächen (PROJECT ALPHA, PULSE-24-Labor). Laufende Forschung steht unter „Forschung“.
import { lazy } from "react";
import { Activity, FlaskRound } from "lucide-react";
import { Hub, type HubTab } from "@/components/layout/HubTabs";
import { HUB_TABS } from "@/lib/navModel";

const AlphaLab = lazy(() => import("@/pages/AlphaLab").then((m) => ({ default: m.AlphaLab })));
const PulseLab = lazy(() => import("@/pages/PulseLab"));

const TABS: HubTab[] = [
  { id: "alpha", label: "Project Alpha", icon: FlaskRound, hint: "Research Terminal: Studien, Leaderboard, Forward-Test (nur lesen)", render: () => <AlphaLab /> },
  { id: "pulse24", label: "PULSE-24-Labor", icon: Activity, hint: "4RxV-Tick-Chart und Simulation (eigenes Fenster im Dashboard)", render: () => <div className="h-[calc(100vh-88px)]"><PulseLab /></div> },
];

export default function ArchiveHub() {
  return <Hub tabs={TABS} ids={HUB_TABS["/alpha"]} testId="hub-archive" />;
}
