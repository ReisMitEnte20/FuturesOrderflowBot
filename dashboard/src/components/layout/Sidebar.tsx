import { Link, useLocation } from "react-router";
import { cn } from "@/lib/utils";
import { useTradingStore } from "@/stores/tradingStore";
import {
  Activity, BookOpenText, Bot, CandlestickChart, ChartColumn, ChevronsLeft, ChevronsRight, Database, FlaskConical, FlaskRound,
  Gauge, HeartPulse, History, Layers, LayoutDashboard, LineChart, Radio, Settings, ShieldAlert, Telescope, Wallet, Workflow, X, Zap,
  type LucideIcon,
} from "lucide-react";

// Kommandozentrale: Navigation in vier Gruppen. Alle bisherigen Routen bleiben erreichbar (Gruppe „Weitere“).
interface NavDef { to: string; icon: LucideIcon; label: string; match: (path: string, q: URLSearchParams) => boolean }
const is = (p: string) => (path: string) => path === p;
export const NAV_GROUPS: { title: string; items: NavDef[] }[] = [
  {
    title: "Command Center",
    items: [
      { to: "/", icon: LayoutDashboard, label: "Overview", match: is("/") },
      { to: "/live", icon: Radio, label: "Live Trading", match: is("/live") },
      { to: "/strategies", icon: Layers, label: "Strategies", match: (p) => p === "/strategies" || p.startsWith("/strategies/") },
      { to: "/positions", icon: Wallet, label: "Positions", match: is("/positions") },
    ],
  },
  {
    title: "Analytics",
    items: [
      { to: "/journal", icon: BookOpenText, label: "Trade Journal", match: is("/journal") },
      { to: "/performance", icon: LineChart, label: "Performance", match: is("/performance") },
      { to: "/risk", icon: ShieldAlert, label: "Risk Management", match: is("/risk") },
      { to: "/backtesting?view=replay", icon: History, label: "Replay", match: (p, q) => p === "/backtesting" && q.get("view") === "replay" },
    ],
  },
  {
    title: "Research",
    items: [
      { to: "/backtesting", icon: FlaskConical, label: "Backtesting", match: (p, q) => (p === "/backtesting" && q.get("view") !== "replay") || p === "/research" || p === "/backtest" },
      { to: "/pulse", icon: Activity, label: "Strategy Lab", match: is("/pulse") },
      { to: "/alpha", icon: FlaskRound, label: "Project Alpha", match: (p, q) => p === "/alpha" && q.get("view") !== "forward" },
      { to: "/alpha?view=forward", icon: Telescope, label: "Forward Testing", match: (p, q) => p === "/alpha" && q.get("view") === "forward" },
    ],
  },
  {
    title: "Infrastructure",
    items: [
      { to: "/datacenter", icon: Database, label: "Data Center", match: is("/datacenter") },
      { to: "/demo", icon: Bot, label: "ATAS Connection", match: is("/demo") },
      { to: "/marktdaten", icon: CandlestickChart, label: "Tick Recorder", match: is("/marktdaten") },
      { to: "/health", icon: HeartPulse, label: "System Health", match: is("/health") },
      { to: "/settings", icon: Settings, label: "Settings", match: is("/settings") },
    ],
  },
  {
    title: "Weitere",
    items: [
      { to: "/signals", icon: Zap, label: "Signals", match: is("/signals") },
      { to: "/pipeline", icon: Workflow, label: "Pipeline", match: is("/pipeline") },
      { to: "/desk", icon: Gauge, label: "Paper-Desk", match: is("/desk") },
      { to: "/market", icon: ChartColumn, label: "Rithmic-Kerzen", match: is("/market") },
    ],
  },
];

/** Seitentitel aus der Navigation (für die Kopfzeile). */
export function navLabel(path: string, q: URLSearchParams): string | null {
  for (const g of NAV_GROUPS) for (const i of g.items) if (i.match(path, q)) return i.label;
  return null;
}

function NavItem({ item, active, collapsed, onNavigate }: { item: NavDef; active: boolean; collapsed: boolean; onNavigate?: () => void }) {
  const Icon = item.icon;
  return (
    <Link
      to={item.to}
      onClick={onNavigate}
      aria-current={active ? "page" : undefined}
      title={item.label}
      aria-label={item.label}
      className={cn(
        "group relative flex h-[30px] items-center gap-2.5 rounded-[5px] text-[12.5px] transition-colors",
        collapsed ? "justify-center px-0" : "px-2.5",
        active ? "bg-[rgba(47,211,198,0.09)] font-medium text-[var(--fg)]" : "text-[var(--fg-dim)] hover:bg-[rgba(34,53,79,0.45)] hover:text-[var(--fg)]",
      )}
    >
      <span className={cn("absolute bottom-[6px] left-0 top-[6px] w-[2px] rounded-full bg-[var(--cc-accent)] transition-opacity", active ? "opacity-100" : "opacity-0")} />
      <Icon className={cn("h-[15px] w-[15px] flex-shrink-0", active ? "text-[var(--cc-accent)]" : "text-[var(--cc-muted)] group-hover:text-[var(--fg-dim)]")} strokeWidth={1.75} />
      {!collapsed && <span className="truncate">{item.label}</span>}
    </Link>
  );
}

export function Sidebar({ collapsed, onToggle, mobileOpen, onClose }: { collapsed: boolean; onToggle: () => void; mobileOpen: boolean; onClose: () => void }) {
  const location = useLocation();
  const q = new URLSearchParams(location.search);
  const connectionStatus = useTradingStore((s) => s.connectionStatus);
  const dot = connectionStatus === "connected" ? "dot-on" : connectionStatus === "connecting" ? "dot-warn animate-pulse" : "dot-off";
  // Auf dem Smartphone immer ausgeklappt (als Schublade), am Desktop einklappbar (Zustand gemerkt).
  const narrow = collapsed && !mobileOpen;

  return (
    <>
      {mobileOpen && <div className="fixed inset-0 z-40 bg-black/50 md:hidden" onClick={onClose} aria-hidden />}
      <aside
        className={cn(
          "z-50 flex flex-shrink-0 flex-col border-r border-[var(--cc-line)] bg-[rgba(6,14,26,0.97)]",
          "fixed inset-y-0 left-0 w-[232px] transition-transform md:static md:translate-x-0",
          mobileOpen ? "translate-x-0" : "-translate-x-full",
          narrow ? "md:w-[52px]" : "md:w-[212px]",
        )}
        aria-label="Navigation"
        data-testid="sidebar"
      >
        <div className={cn("flex h-11 flex-shrink-0 items-center gap-2 border-b border-[var(--cc-line)]", narrow ? "justify-center px-0" : "px-3")}>
          <Link to="/" className="flex min-w-0 items-center gap-2" onClick={onClose}>
            <img src="/logo-icon.png" alt="" className="h-7 w-7 flex-shrink-0 rounded-[5px] ring-1 ring-[rgba(60,240,160,0.3)]" />
            {!narrow && <span className="brand-wordmark truncate text-[12.5px] leading-none">FutureOrderFlowBot</span>}
          </Link>
          <button className="ml-auto rounded p-1 text-[var(--cc-muted)] hover:text-[var(--fg)] md:hidden" onClick={onClose} aria-label="Navigation schließen"><X className="h-4 w-4" /></button>
        </div>

        <nav className="flex-1 overflow-y-auto px-1.5 py-2">
          {NAV_GROUPS.map((g) => (
            <div key={g.title} className="mb-2">
              {narrow ? <div className="mx-2 my-1.5 h-px bg-[var(--cc-line)]" /> : <p className="px-2.5 pb-1 pt-1.5 font-mono text-[9.5px] uppercase tracking-[0.14em] text-[var(--cc-muted)]">{g.title}</p>}
              <div className="space-y-[1px]">
                {g.items.map((item) => <NavItem key={item.to} item={item} active={item.match(location.pathname, q)} collapsed={narrow} onNavigate={onClose} />)}
              </div>
            </div>
          ))}
        </nav>

        <div className={cn("flex flex-shrink-0 items-center gap-2 border-t border-[var(--cc-line)] py-2", narrow ? "flex-col px-0" : "px-3")}>
          <span className={cn("dot", dot)} title={`Rithmic-Kerzenquelle: ${connectionStatus} (nicht ATAS)`} />
          {!narrow && <span className="eyebrow truncate" title="Verbindungsstatus der Rithmic-Kerzenquelle (nicht ATAS)">Rithmic: {connectionStatus}</span>}
          <button onClick={onToggle} className={cn("hidden rounded p-1 text-[var(--cc-muted)] hover:text-[var(--fg)] md:block", !narrow && "ml-auto")} title={collapsed ? "Navigation ausklappen" : "Navigation einklappen"} aria-label={collapsed ? "Navigation ausklappen" : "Navigation einklappen"}>
            {collapsed ? <ChevronsRight className="h-4 w-4" /> : <ChevronsLeft className="h-4 w-4" />}
          </button>
        </div>
      </aside>
    </>
  );
}
