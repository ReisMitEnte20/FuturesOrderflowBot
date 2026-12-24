// Hub „Daten“: woher die Zahlen kommen. Historische Tickdatenbank (GENESIS), Live-Aufzeichnung aus ATAS, Rithmic-Kerzen.
// Vorher drei verstreute Menüpunkte (Data Center, Tick Recorder, Rithmic-Kerzen unter „Weitere“).
import { lazy } from "react";
import { CandlestickChart, ChartColumn, Database } from "lucide-react";
import { Hub, type HubTab } from "@/components/layout/HubTabs";
import { HUB_TABS } from "@/lib/navModel";

const DataCenter = lazy(() => import("@/pages/DataCenter").then((m) => ({ default: m.DataCenter })));
const Marktdaten = lazy(() => import("@/pages/Marktdaten").then((m) => ({ default: m.Marktdaten })));
const MarketData = lazy(() => import("@/pages/MarketData").then((m) => ({ default: m.MarketData })));

const TABS: HubTab[] = [
  { id: "tickdb", label: "Tickdatenbank", icon: Database, hint: "Historische MNQ-Ticks: Kalender, Qualität je Tag, Download-Fortschritt", render: () => <DataCenter /> },
  { id: "recorder", label: "Live & Aufzeichnung", icon: CandlestickChart, hint: "ATAS → Bridge → Backend: Live-Markt und aufgezeichnete Tage", render: () => <Marktdaten /> },
  { id: "rithmic", label: "Rithmic-Kerzen", icon: ChartColumn, hint: "Kerzen aus der Rithmic-Marktdatenquelle (Login nur Marktdaten, keine Orders)", render: () => <MarketData /> },
];

export default function DataHub() {
  return <Hub tabs={TABS} ids={HUB_TABS["/datacenter"]} testId="hub-data" />;
}
