import { useEffect, useRef } from "react";
import * as echarts from "echarts";
import type { CandleStatus, ReplayCandle } from "@/lib/tickReplay";

// Kerzen-Chart des Tick-Replays. Zeigt ausschliesslich den von der Engine gelieferten Zustand zur Replay-Position:
// abgeschlossene Kerzen, die laufende Kerze (goldener Rand) und die Preislinie des letzten Trades. Kuenftige
// Intervalle bleiben leer. KEINE Animation zwischen Zustaenden (animation: false) – jede Aktualisierung ist exakt.

// Farben aus den Marken-Tokens (dashboard/src/index.css): key, red, gold, cyan.
const UP = "#3cf0a0", DOWN = "#f0566a", RUN = "#f0c35a", LINE = "#22b8f0";
const AXIS = "#1d3654", SPLIT = "#14273f", FAINT = "#6b8399", MONO = "JetBrains Mono, ui-monospace, monospace";

export interface ReplaySlot {
  /** Beschriftung des Intervallstarts in der Session-Zeitzone, z. B. "09:35". */
  label: string;
  /** Intervall in Session-Zeit, z. B. "09:35–09:40". */
  range: string;
  candle: ReplayCandle | null;
  status: CandleStatus | null;
}

/** Marker eines Journal-Trades – der Aufrufer uebergibt NUR bereits eingetretene Ereignisse. */
export interface ReplayMarker {
  kind: "signal" | "entry" | "exit" | "step";
  /** Nur bei kind "step": Farbe des Punkts. */
  color?: string;
  slot: number;
  price: number;
  side: string;
  label: string;
  /** Gewählter Journal-Trade: größer und beschriftet (false = gedämpft, ohne Beschriftung; undefined = bisheriges Verhalten). */
  focus?: boolean;
}

interface Props {
  slots: ReplaySlot[];
  currentSlot: number | null;
  lastPrice: number | null;
  follow: boolean;
  height?: number;
  markers?: ReplayMarker[];
  /** Optional: Delta (Buy − Sell) je Intervall und CVD – zusaetzliches Panel unter dem Volumen (gleiche Achse). */
  delta?: { delta: (number | null)[]; cvd: (number | null)[] } | null;
  /** Optional: Klick auf ein Intervall (z. B. Footprint dieser Kerze anzeigen). */
  onSlotClick?: (slot: number) => void;
  /** Optional: hervorgehobenes Intervall (Footprint-Auswahl). */
  selectedSlot?: number | null;
  /** Optional: waagerechte Level (z. B. fixiertes 5m-Level, Triggerlevel) – der Aufrufer übergibt NUR bereits bekannte. */
  levels?: { price: number; label: string; color: string; dashed?: boolean }[];
  /** Optional: Linien je Intervall im Kerzenpanel (z. B. VWAP, Stop-Treppe) – null = an dieser Stelle (noch) keine Linie. */
  overlays?: ReplayOverlay[];
  /** Optional: Preiszonen als Fläche ab einem Intervall (z. B. POI-Zone ab „bekannt ab“) – nur bereits bekannte übergeben. */
  zones?: ReplayZone[];
  /** Optional: Klick mit Preis (z. B. Zone unter dem Mauszeiger auswählen). */
  onPriceClick?: (slot: number, price: number) => void;
}

export interface ReplayOverlay { name: string; color: string; data: (number | null)[]; dashed?: boolean; step?: boolean; width?: number }
export interface ReplayZone { fromSlot: number; toSlot?: number; low: number; high: number; color: string; label?: string; opacity?: number }

const markerPoint = (k: ReplayMarker) => {
  const long = k.side === "Long";
  const style = k.kind === "step"
    ? { symbol: "circle", symbolSize: 10, color: k.color ?? RUN, labelPos: "right" }
    : k.kind === "signal"
    ? { symbol: "diamond", symbolSize: 13, color: RUN, labelPos: "left" }
    : k.kind === "entry"
      ? { symbol: "triangle", symbolSize: 13, color: long ? UP : DOWN, labelPos: long ? "bottom" : "top", rotate: long ? 0 : 180 }
      : { symbol: "rect", symbolSize: 10, color: "#7fc4b4", labelPos: "right" };
  const dim = k.focus === false;
  return {
    name: k.kind, coord: [k.slot, k.price], value: k.label, symbol: style.symbol,
    symbolSize: dim ? Math.round(style.symbolSize * 0.6) : k.focus ? style.symbolSize + 5 : style.symbolSize,
    symbolRotate: (style as any).rotate ?? 0,
    itemStyle: { color: style.color, borderColor: k.focus ? "#eefcf6" : "#0a0a0a", borderWidth: k.focus ? 2 : 1, opacity: dim ? 0.55 : 1 },
    label: { show: !dim, position: style.labelPos, formatter: k.label, color: style.color, fontSize: k.focus ? 11 : 10, fontWeight: k.focus ? "bold" : "normal", fontFamily: MONO },
  };
};

const statusText: Record<CandleStatus, string> = {
  abgeschlossen: "abgeschlossen",
  laufend: "laufend (bis Replay-Position)",
  "rand-unvollstaendig": "Randkerze – Intervall nur teilweise im Aufnahmefenster",
  simuliert: "offen · Kerze animiert · simuliert (Pfad schematisch, kein echter Kursverlauf)",
};

export function TickReplayChart({ slots, currentSlot, lastPrice, follow, height = 440, markers = [], delta = null, onSlotClick, selectedSlot = null, levels = [], overlays = [], zones = [], onPriceClick }: Props) {
  const withDelta = !!delta;
  const clickRef = useRef(onSlotClick);
  clickRef.current = onSlotClick;
  const priceRef = useRef(onPriceClick);
  priceRef.current = onPriceClick;
  const el = useRef<HTMLDivElement | null>(null);
  const chart = useRef<echarts.ECharts | null>(null);
  const zoom = useRef<{ start: number; end: number } | null>(null);
  const slotsRef = useRef(slots);
  slotsRef.current = slots;
  const labelsKey = slots.map((s) => s.label).join("|");
  const overlayKey = overlays.map((o) => `${o.name}:${o.color}:${o.dashed ? 1 : 0}:${o.step ? 1 : 0}`).join("|");

  useEffect(() => {
    if (!el.current) return;
    const c = echarts.init(el.current);
    chart.current = c;
    const onResize = () => c.resize();
    window.addEventListener("resize", onResize);
    c.getZr().on("click", (e: any) => {
      if (!clickRef.current && !priceRef.current) return;
      const pt = [e.offsetX, e.offsetY];
      if (!c.containPixel({ gridIndex: 0 }, pt)) return;
      const v = c.convertFromPixel({ xAxisIndex: 0 }, pt) as any;
      const i = Array.isArray(v) ? v[0] : v;
      if (typeof i !== "number" || i < 0 || i >= slotsRef.current.length) return;
      clickRef.current?.(Math.round(i));
      const y = c.convertFromPixel({ yAxisIndex: 0 }, pt) as any;
      const price = Array.isArray(y) ? y[1] ?? y[0] : y;
      if (priceRef.current && typeof price === "number") priceRef.current(Math.round(i), price);
    });
    c.on("datazoom", () => {
      const dz = (c.getOption() as any).dataZoom?.[0];
      const n = slotsRef.current.length;
      if (!dz || n === 0) return;
      const start = dz.startValue ?? Math.round(((dz.start ?? 0) / 100) * (n - 1));
      const end = dz.endValue ?? Math.round(((dz.end ?? 100) / 100) * (n - 1));
      zoom.current = { start, end };
    });
    return () => { window.removeEventListener("resize", onResize); c.dispose(); chart.current = null; };
  }, []);

  // Struktur (Achsen, Zoom) nur bei neuer Session/Intervallliste – Zoom/Pan des Nutzers bleibt sonst erhalten.
  useEffect(() => {
    const c = chart.current;
    if (!c) return;
    const labels = slots.map((s) => s.label);
    const axisLabel = { color: FAINT, fontSize: 10, fontFamily: MONO };
    const grid = { left: 64, right: 72 };
    zoom.current = null;
    const axes = withDelta ? [0, 1, 2] : [0, 1];
    const xa = (gridIndex: number, show: boolean) => ({ type: "category", data: labels, gridIndex, boundaryGap: true, axisLabel: show ? axisLabel : { show: false }, axisLine: { lineStyle: { color: AXIS } } });
    c.setOption({
      animation: false,
      backgroundColor: "transparent",
      grid: withDelta
        ? [{ ...grid, top: 16, height: "50%" }, { ...grid, top: "60%", height: "12%" }, { ...grid, top: "76%", height: "14%" }]
        : [{ ...grid, top: 16, height: "62%" }, { ...grid, top: "74%", height: "16%" }],
      xAxis: withDelta ? [xa(0, false), xa(1, false), xa(2, true)] : [xa(0, false), xa(1, true)],
      yAxis: [
        { scale: true, gridIndex: 0, position: "right", axisLabel, splitLine: { lineStyle: { color: SPLIT } } },
        { scale: true, gridIndex: 1, position: "right", splitNumber: 2, axisLabel: { ...axisLabel, fontSize: 9 }, splitLine: { show: false } },
        ...(withDelta ? [
          { scale: true, gridIndex: 2, position: "right", splitNumber: 2, axisLabel: { ...axisLabel, fontSize: 9 }, splitLine: { show: false }, name: "Δ", nameTextStyle: { color: FAINT, fontSize: 9 } },
          { scale: true, gridIndex: 2, position: "left", splitNumber: 2, axisLabel: { ...axisLabel, fontSize: 9, color: LINE }, splitLine: { show: false }, name: "CVD", nameTextStyle: { color: LINE, fontSize: 9 } },
        ] : []),
      ],
      dataZoom: [
        { type: "inside", xAxisIndex: axes },
        { type: "slider", xAxisIndex: axes, height: 14, bottom: 2, borderColor: AXIS, textStyle: { color: FAINT }, fillerColor: "rgba(34,184,240,0.12)", handleStyle: { color: "#22b8f0", borderColor: "#22b8f0" }, dataBackground: { lineStyle: { color: AXIS }, areaStyle: { color: SPLIT } } },
      ],
      tooltip: {
        trigger: "axis", axisPointer: { type: "cross", lineStyle: { color: "#2a4868" }, crossStyle: { color: "#2a4868" }, label: { backgroundColor: AXIS } }, backgroundColor: "#0a1a30", borderColor: AXIS,
        textStyle: { color: "#eefcf6", fontSize: 11, fontFamily: MONO },
        formatter: (params: any) => {
          const i = Array.isArray(params) ? params[0]?.dataIndex : params?.dataIndex;
          const s = slotsRef.current[i];
          if (!s) return "";
          if (!s.candle) return `${s.range}<br/>noch keine Trades bis zur Replay-Position`;
          const k = s.candle;
          const head = `${s.range} · ${s.status ? statusText[s.status] : ""}<br/>O ${k.open} · H ${k.high} · L ${k.low} · C ${k.close}`;
          if (s.status === "simuliert") return `${head}<br/>Volumen, Delta und Footprint dieser Minute erst bei Kerzenschluss`;
          return `${head}<br/>Vol ${k.volume} (Buy ${k.buyVolume} / Sell ${k.sellVolume}) · ${k.trades} Trades`;
        },
      },
      series: [
        { type: "candlestick", xAxisIndex: 0, yAxisIndex: 0, data: [] }, { type: "bar", xAxisIndex: 1, yAxisIndex: 1, data: [] },
        ...(withDelta ? [
          { type: "bar", name: "Delta", xAxisIndex: 2, yAxisIndex: 2, data: [] },
          { type: "line", name: "CVD", xAxisIndex: 2, yAxisIndex: 3, data: [], symbol: "none", lineStyle: { color: LINE, width: 1.2 }, connectNulls: false },
        ] : []),
        ...overlays.map((o) => ({ type: "line", name: o.name, xAxisIndex: 0, yAxisIndex: 0, data: [], symbol: "none", silent: true, connectNulls: false,
          step: o.step ? "end" : false, lineStyle: { color: o.color, width: o.width ?? 1.5, type: o.dashed ? "dashed" : "solid" } })),
      ],
    }, { notMerge: true });
  }, [labelsKey, withDelta, overlayKey]); // eslint-disable-line react-hooks/exhaustive-deps

  // Daten: gebuendelt (hoechstens einmal je Frame vom Aufrufer) – nur Serien, Zoom bleibt.
  useEffect(() => {
    const c = chart.current;
    if (!c) return;
    const candles = slots.map((s) => {
      if (!s.candle) return "-";
      const k = s.candle;
      const up = k.close >= k.open;
      const running = s.status === "laufend" || s.status === "simuliert";
      const edge = s.status === "rand-unvollstaendig";
      return {
        value: [k.open, k.close, k.low, k.high],
        itemStyle: {
          color: up ? UP : DOWN, color0: up ? UP : DOWN,
          borderColor: running ? RUN : up ? UP : DOWN, borderColor0: running ? RUN : up ? UP : DOWN,
          borderWidth: running ? 2 : 1, opacity: edge ? 0.45 : 1,
        },
      };
    });
    const vols = slots.map((s) => {
      if (!s.candle || s.status === "simuliert") return "-";
      const k = s.candle;
      const col = s.status === "laufend" ? RUN : k.close >= k.open ? UP : DOWN;
      return { value: k.volume, itemStyle: { color: col, opacity: s.status === "laufend" ? 0.8 : 0.55 } };
    });
    c.setOption({
      series: [
        {
          data: candles,
          markLine: {
            symbol: "none", silent: true, animation: false,
            data: [
              ...(lastPrice == null ? [] : [{ yAxis: lastPrice, lineStyle: { color: LINE, type: "dashed", width: 1 },
                label: { position: "end", color: "#020d1e", backgroundColor: LINE, padding: [2, 4], formatter: () => String(lastPrice) } }]),
              ...levels.map((l) => ({ yAxis: l.price, lineStyle: { color: l.color, type: l.dashed ? "dashed" : "solid", width: 1.5 },
                label: { position: "insideStartTop", color: l.color, fontSize: 10, fontFamily: MONO, formatter: () => l.label } })),
            ],
          },
          // Immer vollstaendig ersetzen (auch leer): Wechsel des Trades oder Zuruecksprung hinterlaesst keine alten Marker.
          markPoint: { silent: true, animation: false, data: markers.map(markerPoint) },
          markArea: {
            silent: true,
            data: [
              ...zones.map((z) => [
                { xAxis: z.fromSlot, yAxis: z.low, itemStyle: { color: z.color, opacity: z.opacity ?? 0.16, borderColor: z.color, borderWidth: 1 },
                  label: z.label ? { show: true, position: "insideTopLeft", color: z.color, fontSize: 10, fontFamily: MONO, formatter: () => z.label! } : { show: false } },
                { xAxis: Math.min(slots.length - 1, z.toSlot ?? slots.length - 1), yAxis: z.high },
              ]),
              ...(selectedSlot == null || !slots[selectedSlot] ? [] : [[
                { xAxis: selectedSlot, itemStyle: { color: "rgba(34,184,240,0.10)", borderColor: "rgba(34,184,240,0.6)", borderWidth: 1 } }, { xAxis: selectedSlot },
              ]]),
            ],
          },
        },
        { data: vols },
        ...(delta ? [
          { data: delta.delta.map((d) => (d == null ? "-" : { value: d, itemStyle: { color: d >= 0 ? UP : DOWN, opacity: 0.75 } })) },
          { data: delta.cvd.map((v) => (v == null ? "-" : v)) },
        ] : []),
        ...overlays.map((o) => ({ data: o.data.map((v) => (v == null ? "-" : v)) })),
      ],
    }, { lazyUpdate: true });

    // Optional dem aktuellen Preis folgen: laufende Kerze im (gezoomten) Sichtbereich halten.
    if (follow && currentSlot != null && zoom.current) {
      const { start, end } = zoom.current;
      const span = Math.max(1, end - start);
      if (currentSlot > end || currentSlot < start) {
        const ns = Math.max(0, Math.min(slots.length - 1 - span, currentSlot - span + 1));
        zoom.current = { start: ns, end: ns + span };
        c.dispatchAction({ type: "dataZoom", startValue: ns, endValue: ns + span });
      }
    }
  });

  return <div ref={el} style={{ height }} className="w-full" />;
}
