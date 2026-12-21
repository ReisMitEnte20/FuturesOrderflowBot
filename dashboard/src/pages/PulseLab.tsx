import { API_ROOT } from "@/lib/apiBase";

// Isolate the recorder canvas and its large in-memory buffers from the React
// render loop. The child releases its buffers and stops polling on unmount.
export default function PulseLab() {
  const params = new URLSearchParams({ api: API_ROOT });
  return (
    <iframe
      title="PULSE 24 · MNQ-Simulation und Tick-Chart"
      className="block h-full min-h-[480px] w-full border-0"
      src={`/pulse24/index.html?${params}`}
    />
  );
}
