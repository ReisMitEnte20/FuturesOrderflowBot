import { Suspense, lazy, type ComponentType } from "react";
import { createBrowserRouter, Navigate } from "react-router";
import { Layout } from "@/components/layout/Layout";
import { Redirect } from "@/components/layout/HubTabs";
import { LEGACY_REDIRECTS } from "@/lib/navModel";

// Zehn Navigationspunkte (siehe Sidebar.tsx). Zusammengehöriges liegt in Hubs mit Reitern (?sec=…).
const Backtesting = lazy(() => import("@/pages/Backtesting").then((m) => ({ default: m.Backtesting })));
// Bisherige /research-Links bleiben gültig: Bereich „Backtesting“, Expertenansicht (Holdout, klassische Läufe) unter „Ergebnisse“.
const ResearchLegacy = lazy(() => import("@/pages/Backtesting").then((m) => ({ default: () => <m.Backtesting defaultView="research" /> })));
const Forschung = lazy(() => import("@/pages/Forschung"));
const NexusLab = lazy(() => import("@/pages/NexusLab"));
const CcOverview = lazy(() => import("@/pages/cc/Overview"));
const CcStrategies = lazy(() => import("@/pages/cc/Strategies"));
const CcStrategyDetail = lazy(() => import("@/pages/cc/StrategyDetail"));
const ResultsHub = lazy(() => import("@/pages/hubs/ResultsHub"));
const DataHub = lazy(() => import("@/pages/hubs/DataHub"));
const SystemHub = lazy(() => import("@/pages/hubs/SystemHub"));
const ArchiveHub = lazy(() => import("@/pages/hubs/ArchiveHub"));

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
      { path: "/", element: wrap(CcOverview) },
      { path: "/strategies", element: wrap(CcStrategies) },
      { path: "/strategies/:id", element: wrap(CcStrategyDetail) },
      { path: "/performance", element: wrap(ResultsHub) },
      { path: "/forschung", element: wrap(Forschung) },
      { path: "/nexus", element: wrap(NexusLab) },
      // Bisheriger Hauptmenüpunkt „Chart-Backtest“: jetzt Backtesting → Backtest.
      { path: "/backtest", element: <Navigate to="/backtesting?view=backtest" replace /> },
      { path: "/backtesting", element: wrap(Backtesting) },
      { path: "/research", element: wrap(ResearchLegacy) },
      { path: "/alpha", element: wrap(ArchiveHub) },
      { path: "/datacenter", element: wrap(DataHub) },
      { path: "/system", element: wrap(SystemHub) },
      ...LEGACY_REDIRECTS.map((r) => ({ path: r.path, element: <Redirect to={r.to} set={r.set} /> })),
      { path: "*", element: <Navigate to="/" replace /> },
    ],
  },
]);
