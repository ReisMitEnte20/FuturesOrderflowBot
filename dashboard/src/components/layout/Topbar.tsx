import { useEffect, useState } from "react";
import { useLocation } from "react-router";
import { Menu, ShieldCheck } from "lucide-react";
import { useTradingStore } from "@/stores/tradingStore";
import { RithmicLoginModal } from "@/components/trading/RithmicLoginModal";
import { Button } from "@/components/common/Button";
import { StatusBar } from "@/components/cc/StatusBar";
import { RITHMIC_API } from "@/lib/apiBase";
import { navLabel } from "./Sidebar";

const API_BASE = RITHMIC_API;

// /status ist ein rein LOKALER Snapshot des eigenen Backends (kein Rithmic-Netzwerkzugriff). Er wird beim Laden
// und periodisch abgefragt, damit die Anzeige den echten Backend-Zustand zeigt (z. B. nach Reload/ForcedLogout).
const STATUS_POLL_MS = 10_000;

// Seiten, auf denen die Rithmic-Kerzenquelle (Marktdaten-Login, keine Orders) bedient wird.
const RITHMIC_PAGES = new Set(["/market", "/desk", "/settings"]);

const TITLES: Record<string, string> = {
  "/": "Overview",
  "/marktdaten": "Tick Recorder",
  "/desk": "Paper-Desk",
  "/signals": "Signals",
  "/research": "Backtesting",
  "/market": "Rithmic-Kerzen",
  "/pipeline": "Pipeline",
};

export function Topbar({ onMenu }: { onMenu?: () => void }) {
  const { pathname, search } = useLocation();
  const title = navLabel(pathname, new URLSearchParams(search)) ?? TITLES[pathname] ?? (pathname.startsWith("/strategies/") ? "Strategie" : "FutureOrderFlowBot");
  const [loginOpen, setLoginOpen] = useState(false);
  const connectionStatus = useTradingStore((s) => s.connectionStatus);
  const userId = useTradingStore((s) => s.rithmicCredentials?.userId);
  const setConnectionStatus = useTradingStore((s) => s.setConnectionStatus);
  const setCredentials = useTradingStore((s) => s.setRithmicCredentials);

  useEffect(() => {
    loadStatus();
    const timer = setInterval(loadStatus, STATUS_POLL_MS);
    return () => clearInterval(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const loadStatus = async () => {
    try {
      const response = await fetch(`${API_BASE}/status`);
      if (!response.ok) return;
      const result = await response.json();
      const store = useTradingStore.getState();
      if (store.connectionStatus === "connecting") return; // laufenden Login nicht überschreiben
      if (result.isConnected) {
        setConnectionStatus("connected");
        if (result.username && store.rithmicCredentials?.userId !== result.username) {
          setCredentials({ userId: result.username, system: result.systemName ?? "", gateway: store.rithmicCredentials?.gateway ?? "" });
        }
      } else {
        setConnectionStatus(result.lastError ? "error" : "disconnected");
      }
    } catch {
      // Backend nicht erreichbar – Anzeige unverändert lassen.
    }
  };

  const handleDisconnect = async () => {
    try {
      await fetch(`${API_BASE}/disconnect`, { method: "POST" });
      setConnectionStatus("disconnected");
      setCredentials(null);
    } catch {
      // Ignore
    }
  };

  return (
    <header className="relative z-20 flex h-11 flex-shrink-0 items-center gap-2 border-b border-[var(--cc-line)] bg-[rgba(6,14,26,0.94)] px-2 md:px-3" data-testid="topbar">
      <button className="rounded p-1.5 text-[var(--fg-dim)] hover:text-[var(--fg)] md:hidden" onClick={onMenu} aria-label="Navigation öffnen"><Menu className="h-4 w-4" /></button>
      <h1 className="display mr-1 flex-shrink-0 whitespace-nowrap text-[14px] leading-none text-[var(--fg)]">{title}</h1>
      <span className="mx-1 hidden h-5 w-px flex-shrink-0 bg-[var(--cc-line)] sm:block" />
      <StatusBar />

      <div className="flex flex-shrink-0 items-center gap-2">
        <span
          title="Research / Simulation only – keine Live-Execution, keine Order-Übermittlung aus dem Dashboard"
          className="hidden items-center gap-1.5 rounded-[4px] border border-[rgba(56,182,240,0.35)] bg-[rgba(56,182,240,0.07)] px-2 py-[3px] font-mono text-[9.5px] uppercase tracking-[0.12em] text-[var(--cc-info)] lg:inline-flex"
        >
          <ShieldCheck className="h-3 w-3" strokeWidth={2} />
          Read-only · Sim
        </span>
        {RITHMIC_PAGES.has(pathname) && (
          <StatusIndicator status={connectionStatus} userId={userId} onConnectClick={() => setLoginOpen(true)} onDisconnect={handleDisconnect} />
        )}
      </div>

      <RithmicLoginModal open={loginOpen} onClose={() => setLoginOpen(false)} />
    </header>
  );
}

function StatusIndicator({ status, userId, onConnectClick, onDisconnect }: { status: string; userId?: string; onConnectClick: () => void; onDisconnect: () => void }) {
  const dotColor = status === "connected" ? "dot-on" : status === "connecting" ? "dot-warn animate-pulse" : status === "error" ? "dot-off" : "";
  return (
    <div className="flex items-center gap-2 rounded-[5px] border border-[var(--line-2)] bg-[rgba(14,33,57,0.8)] py-[2px] pl-2 pr-[2px]" title="Rithmic-Kerzenquelle (Marktdaten, keine Orders)">
      <span className={`dot ${dotColor}`} />
      <span className="font-mono text-[10px] uppercase tracking-[0.12em] text-[var(--fg-dim)]">Rithmic {status}</span>
      {userId && <span className="font-mono text-[10px] text-[var(--fg-dim)]">{userId}</span>}
      {status === "connected" ? (
        <Button variant="default" size="sm" onClick={onDisconnect} className="ml-1 px-3">Disconnect</Button>
      ) : (
        <Button variant="primary" size="sm" onClick={onConnectClick} className="ml-1 px-3">Connect</Button>
      )}
    </div>
  );
}
