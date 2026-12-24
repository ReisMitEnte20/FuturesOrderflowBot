import { Suspense, lazy, useEffect, useState } from "react";
import { Outlet, useLocation, useSearchParams } from "react-router";
import { Topbar } from "./Topbar";
import { Sidebar } from "./Sidebar";
import { ChatRail } from "./ChatRail";
import { MarketBackdrop } from "@/components/brand/MarketBackdrop";

const PopoutView = lazy(() => import("@/pages/cc/Popout"));
const NAV_KEY = "cc.nav.collapsed";

export function Layout() {
  const { pathname } = useLocation();
  const [params] = useSearchParams();
  const popout = params.get("popout");
  // Auf den chartlastigen Seiten braucht die Auswertung die Breite: Session-Spalte (Bobby) dort standardmäßig eingeklappt.
  // Manuelles Umschalten gilt je Bereich für die Sitzung.
  const area = pathname.startsWith("/backtest")
    ? "backtest"
    : pathname.startsWith("/research")
    ? "research"
    : pathname.startsWith("/pulse")
    ? "pulse"
    : pathname.startsWith("/alpha")
    ? "alpha"
    : pathname.startsWith("/forschung")
    ? "forschung"
    : ["/", "/strategies", "/performance", "/system", "/datacenter"].some((p) => pathname === p || (p !== "/" && pathname.startsWith(p + "/")))
    ? "cc"
    : "default";
  const [chatPref, setChatPref] = useState<Record<string, boolean>>({});
  // Schmale Bildschirme (< 1024 px): Session-Spalte standardmäßig eingeklappt, sonst bleibt für den Inhalt kein Platz.
  const [narrow] = useState(() => typeof window !== "undefined" && window.matchMedia?.("(max-width: 1023px)").matches);
  const chatOpen = chatPref[area] ?? (area === "default" && !narrow);
  const [navCollapsed, setNavCollapsed] = useState(() => localStorage.getItem(NAV_KEY) === "1");
  const [mobileNav, setMobileNav] = useState(false);
  useEffect(() => { localStorage.setItem(NAV_KEY, navCollapsed ? "1" : "0"); }, [navCollapsed]);
  useEffect(() => { setMobileNav(false); }, [pathname]);

  // Pop-out (?popout=chart|inspector|feed|journal): schlanke Vollbildansicht, z. B. für einen zweiten Monitor.
  if (popout) {
    return (
      <div className="h-screen bg-[var(--cc-bg)]">
        <Suspense fallback={null}><PopoutView kind={popout} /></Suspense>
      </div>
    );
  }

  return (
    // Kein eigener Hintergrund: Raster und Leuchten des <body> bleiben wie im Banner sichtbar.
    <div className="flex h-screen">
      <Sidebar collapsed={navCollapsed} onToggle={() => setNavCollapsed((c) => !c)} mobileOpen={mobileNav} onClose={() => setMobileNav(false)} />
      <div className="hidden sm:flex">
        <ChatRail collapsed={!chatOpen} onToggle={() => setChatPref((p) => ({ ...p, [area]: !chatOpen }))} />
      </div>

      <div className="relative flex min-w-0 flex-1 flex-col">
        {/* Dekoratives Banner-Motiv hinter dem Inhalt (keine Daten). Nicht auf den dichten Arbeitsflächen. */}
        {area === "default" && (
          <MarketBackdrop className="absolute inset-x-0 bottom-0 h-[42%] w-full opacity-50" />
        )}

        <Topbar onMenu={() => setMobileNav(true)} />

        <main className="relative z-10 min-h-0 flex-1 overflow-auto">
          <Outlet />
        </main>
      </div>
    </div>
  );
}
