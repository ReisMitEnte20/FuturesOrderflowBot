// Hub „Ergebnisse“: alles, was aus echten Sim-/Shadow-Fills entstanden ist – Vergleich, Journal, Positionen & Risiko.
// Vorher drei eigene Menüpunkte (Performance, Trade Journal, Risk) plus „Positions“; Inhalte unverändert, nur gebündelt.
import { lazy } from "react";
import { BookOpenText, LineChart, ShieldAlert } from "lucide-react";
import { Hub, type HubTab } from "@/components/layout/HubTabs";
import { HUB_TABS } from "@/lib/navModel";

const Performance = lazy(() => import("@/pages/cc/Performance"));
const Journal = lazy(() => import("@/pages/cc/Journal"));
const Positions = lazy(() => import("@/pages/cc/Positions"));
const Risk = lazy(() => import("@/pages/cc/Risk"));

const TABS: HubTab[] = [
  { id: "performance", label: "Performance", icon: LineChart, hint: "Strategien im Vergleich – Kennzahlen aus den Trades, Quellen getrennt", render: () => <Performance /> },
  { id: "journal", label: "Journal", icon: BookOpenText, hint: "Jeder Trade mit Grund, Ausstieg und Replay", render: () => <Journal /> },
  { id: "risk", label: "Positionen & Risiko", icon: ShieldAlert, hint: "Offene Positionen, Schutzorders und Limits je Strategie (nur Anzeige)", render: () => <><Positions /><Risk embedded /></> },
];

export default function ResultsHub() {
  return <Hub tabs={TABS} ids={HUB_TABS["/performance"]} testId="hub-results" />;
}
