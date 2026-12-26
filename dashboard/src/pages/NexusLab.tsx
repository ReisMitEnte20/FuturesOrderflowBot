// PROJECT NEXUS – Research Lab: LAB (synchronisierte MNQ/ES-Charts, Entscheidungs-Feed des Strategiekerns) und
// BLIND REPLAY (Mensch vs. Algorithmus). Nur Forschung: keine Orders, keine Broker-Anbindung, keine Kontodaten.
import { useSearchParams } from "react-router";
import { NexusBlindView } from "@/components/nexus/NexusBlindView";
import { NexusLabView } from "@/components/nexus/NexusLabView";

type View = "lab" | "blind";
const VIEWS: { v: View; label: string; hint: string }[] = [
  { v: "lab", label: "Lab", hint: "Eine Sitzung, MNQ + ES synchron, streng kausal am Cursor" },
  { v: "blind", label: "Blind Replay", hint: "Mensch vs. Algorithmus – Datum verborgen, Aufdecken erst nach dem Ende" },
];

export default function NexusLab() {
  const [params, setParams] = useSearchParams();
  const view: View = params.get("view") === "blind" ? "blind" : "lab";
  const go = (v: View) => {
    const p = new URLSearchParams(params);
    p.set("view", v);
    if (v === "blind") p.delete("id");
    setParams(p, { replace: true });
  };
  return (
    <div className="flex min-w-0 flex-col gap-3 p-2 md:p-3">
      <header className="flex flex-wrap items-end gap-x-4 gap-y-2">
        <div>
          <h1 className="text-[18px] font-semibold text-[var(--fg)]">NEXUS Research Lab</h1>
          <p className="text-[12px] text-[var(--fg-dim)]">Nur Forschung · virtuell · keine Orders, keine Broker-Verbindung, keine Kontodaten</p>
        </div>
        <nav className="cc-seg ml-auto" aria-label="Ansicht">
          {VIEWS.map((x) => (
            <button key={x.v} type="button" aria-pressed={view === x.v} title={x.hint} onClick={() => go(x.v)}>{x.label}</button>
          ))}
        </nav>
      </header>
      {view === "lab" ? <NexusLabView /> : <NexusBlindView />}
    </div>
  );
}
