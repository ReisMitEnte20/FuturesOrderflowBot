import { Suspense, lazy, type ComponentType } from "react";
import { createBrowserRouter, Navigate } from "react-router";
import { Layout } from "@/components/layout/Layout";

const TradingDesk = lazy(() => import("@/pages/TradingDesk").then((m) => ({ default: m.TradingDesk })));
const Signals = lazy(() => import("@/pages/Signals").then((m) => ({ default: m.Signals })));
const Backtesting = lazy(() => import("@/pages/Backtesting").then((m) => ({ default: m.Backtesting })));
// Bisherige /research-Links bleiben gültig: Bereich „Backtesting“, Expertenansicht (Holdout, klassische Läufe) unter „Ergebnisse“.
const ResearchLegacy = lazy(() => import("@/pages/Backtesting").then((m) => ({ default: () => <m.Backtesting defaultView="research" /> })));
const MarketData = lazy(() => import("@/pages/MarketData").then((m) => ({ default: m.MarketData })));
// Hauptweg „Marktdaten → Live | Aufzeichnung“ (Startansicht, ohne Orders/Strategie/Training).
const Marktdaten = lazy(() => import("@/pages/Marktdaten").then((m) => ({ default: m.Marktdaten })));
const Pipeline = lazy(() => import("@/pages/Pipeline").then((m) => ({ default: m.Pipeline })));
const PulseLab = lazy(() => import("@/pages/PulseLab"));
const DemoBot = lazy(() => import("@/pages/DemoBot").then((m) => ({ default: m.DemoBot })));
// Research Lab (PROJECT ALPHA): nur lesen, Unteransichten über ?view=.
const AlphaLab = lazy(() => import("@/pages/AlphaLab").then((m) => ({ default: m.AlphaLab })));
const DataCenter = lazy(() => import("@/pages/DataCenter").then((m) => ({ default: m.DataCenter })));
const Settings = lazy(() => import("@/pages/Settings").then((m) => ({ default: m.default })));

function PageLoader() {
  return (
    <div className="flex h-[60vh] items-center justify-center text-[var(--fg-faint)] mono text-sm">
      Loading…
    </div>
  );
}

function wrap(Component: ComponentType) {
  return (
    <Suspense fallback={<PageLoader />}>
      <Component />
    </Suspense>
  );
}

export const router = createBrowserRouter([
  {
    element: <Layout />,
    children: [
      { path: "/", element: wrap(Marktdaten) },
      { path: "/marktdaten", element: wrap(Marktdaten) },
      // Bisherige Startseite (Positionen/Orders der Paper-Simulation) bleibt erreichbar, aber nicht mehr als Startansicht.
      { path: "/desk", element: wrap(TradingDesk) },
      { path: "/signals", element: wrap(Signals) },
      // Bisheriger Hauptmenüpunkt „Chart-Backtest“: jetzt Backtesting → Backtest.
      { path: "/backtest", element: <Navigate to="/backtesting?view=backtest" replace /> },
      { path: "/backtesting", element: wrap(Backtesting) },
      { path: "/research", element: wrap(ResearchLegacy) },
      { path: "/market", element: wrap(MarketData) },
      { path: "/pipeline", element: wrap(Pipeline) },
      // Demo-Bot (B/R0 in ATAS): Jetzt | Trades | Ergebnisse – nur Anzeige, Bedienung in ATAS.
      { path: "/demo", element: wrap(DemoBot) },
      { path: "/pulse", element: wrap(PulseLab) },
      { path: "/alpha", element: wrap(AlphaLab) },
      // Data Center: lokale MNQ-Tickdatenbank (Kalender, Tagesdetail, Download-Fortschritt) – nur lesend.
      { path: "/datacenter", element: wrap(DataCenter) },
      { path: "/settings", element: wrap(Settings) },
    ],
  },
]);