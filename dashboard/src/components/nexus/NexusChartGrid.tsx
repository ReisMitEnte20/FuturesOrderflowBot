// PROJECT NEXUS – gemeinsames Chart-Raster für Lab und Blind Replay: je Instrument (MNQ | ES) Hauptzeitebene, optionale zweite
// Zeitebene und 4RxV-Kerzen. Ein gemeinsamer Zeit-Cursor (Maus) über alle Charts; Filter stehen in einer Zeile darüber.
import { useMemo, useState } from "react";
import { Panel } from "@/components/cc/ui";
import { frameCandles, TF_KEYS, TF_LABEL, type InstrumentFrame, type TfKey } from "@/lib/nexus/nexusView";
import { NexusCandleChart, NexusRangeChart, type CandleChartOpts, type SyncHover } from "./NexusCharts";
import { CandleTable, NexusLegend, Seg, Toggle } from "./NexusParts";
import type { TradeMark } from "./nexusDraw";

export interface ChartSettings { tf: TfKey; tf2: TfKey | "aus"; scale: string; opts: CandleChartOpts; table: boolean }

export const DEFAULT_SETTINGS: ChartSettings = { tf: "M1", tf2: "M15", scale: "4", opts: { footprint: false, vwap: true, profile: true, pois: true }, table: false };

export function ChartControls({ s, set, scales }: { s: ChartSettings; set: (s: ChartSettings) => void; scales: number[] }) {
  const tfOpts = TF_KEYS.map((k) => ({ v: k, label: TF_LABEL[k] }));
  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
      <label className="flex items-center gap-2 text-[11px] text-[var(--fg-faint)]">Zeitebene <Seg label="Hauptzeitebene" value={s.tf} options={tfOpts} onChange={(tf) => set({ ...s, tf })} /></label>
      <label className="flex items-center gap-2 text-[11px] text-[var(--fg-faint)]">Zweite <Seg label="Zweite Zeitebene" value={s.tf2} options={[{ v: "aus" as const, label: "aus" }, ...tfOpts]} onChange={(tf2) => set({ ...s, tf2 })} /></label>
      <label className="flex items-center gap-2 text-[11px] text-[var(--fg-faint)]">4RxV <Seg label="4RxV-Skala" value={s.scale} options={scales.map((x) => ({ v: String(x), label: `Skala ${x}` }))} onChange={(scale) => set({ ...s, scale })} /></label>
      <Toggle on={s.opts.footprint} onChange={(v) => set({ ...s, opts: { ...s.opts, footprint: v } })}>Footprint</Toggle>
      <Toggle on={s.opts.vwap} onChange={(v) => set({ ...s, opts: { ...s.opts, vwap: v } })}>VWAP</Toggle>
      <Toggle on={s.opts.profile} onChange={(v) => set({ ...s, opts: { ...s.opts, profile: v } })}>Volumenprofil</Toggle>
      <Toggle on={s.opts.pois} onChange={(v) => set({ ...s, opts: { ...s.opts, pois: v } })}>POIs</Toggle>
      <Toggle on={s.table} onChange={(v) => set({ ...s, table: v })}>Tabelle</Toggle>
    </div>
  );
}

export function NexusChartGrid({ frames, names, s, anchor, marks, compact }: {
  frames: Record<string, InstrumentFrame>; names: string[]; s: ChartSettings; anchor: number | null;
  marks: Record<string, TradeMark[]>; compact?: boolean;
}) {
  const [hover, setHover] = useState<SyncHover>({ ms: null, src: null });
  const who = useMemo(() => [...new Set(Object.values(marks).flat().map((m) => m.who))], [marks]);
  const h1 = compact ? 380 : 430, h2 = compact ? 240 : 270, h3 = compact ? 200 : 230;
  return (
    <div className="flex min-w-0 flex-col gap-2">
      <NexusLegend vwap={s.opts.vwap} marks={who} />
      <div className="grid min-w-0 grid-cols-1 gap-3 min-[1400px]:grid-cols-2">
        {names.map((n) => {
          const f = frames[n];
          if (!f) return null;
          const m = marks[n] ?? [];
          return (
            <Panel key={n} title={`${n} · ${TF_LABEL[s.tf]}`} actions={<span className="cc-num text-[10.5px] text-[var(--fg-faint)]">Tick {f.iv.tickSize}</span>} bodyClassName="flex flex-col gap-1 p-1">
              <NexusCandleChart id={`${n}-main`} frame={f} tf={s.tf} height={h1} opts={s.opts} marks={m} anchor={anchor} hover={hover} onHover={setHover} label={n} />
              {s.tf2 !== "aus" && (
                <NexusCandleChart id={`${n}-tf2`} frame={f} tf={s.tf2} height={h2} opts={{ ...s.opts, footprint: false }} marks={m} anchor={anchor} hover={hover} onHover={setHover}
                  label={`${n} ${TF_LABEL[s.tf2]}`} />
              )}
              <NexusRangeChart id={`${n}-rx`} frame={f} scale={s.scale} height={h3} anchor={anchor} hover={hover} onHover={setHover} label={n} />
              {s.table && <CandleTable candles={frameCandles(f, s.tf)} tick={f.iv.tickSize} anchor={anchor} title={`${n} ${TF_LABEL[s.tf]} – letzte Kerzen bis zum Cursor`} />}
            </Panel>
          );
        })}
      </div>
    </div>
  );
}
