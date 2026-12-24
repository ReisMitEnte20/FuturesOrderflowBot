// Hub „System“: Zustand aller Komponenten, ATAS-Verbindung/Demo-Bot und Einstellungen an einem Ort.
import { lazy } from "react";
import { Bot, HeartPulse, Settings as SettingsIcon } from "lucide-react";
import { Hub, type HubTab } from "@/components/layout/HubTabs";
import { HUB_TABS } from "@/lib/navModel";

const Health = lazy(() => import("@/pages/cc/Health"));
const DemoBot = lazy(() => import("@/pages/DemoBot").then((m) => ({ default: m.DemoBot })));
const Settings = lazy(() => import("@/pages/Settings").then((m) => ({ default: m.default })));

const TABS: HubTab[] = [
  { id: "health", label: "Zustand", icon: HeartPulse, hint: "Alle Systemprüfungen mit Ursache und nächstem Schritt", render: () => <Health /> },
  { id: "atas", label: "ATAS & Demo-Bot", icon: Bot, hint: "Verbindung, Trades und Ergebnisse der Demo-Strategie – Bedienung nur in ATAS", render: () => <DemoBot /> },
  { id: "settings", label: "Einstellungen", icon: SettingsIcon, hint: "Konfiguration (nur lesen) und Rithmic-Marktdaten-Login", render: () => <Settings /> },
];

export default function SystemHub() {
  return <Hub tabs={TABS} ids={HUB_TABS["/system"]} testId="hub-system" />;
}
