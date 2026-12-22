// Kommandozentrale – gemeinsamer Marktdaten-Stream (SSE /api/cc/stream) für alle Charts.
// Empfang und Darstellung sind getrennt: Ereignisse aktualisieren nur das Modell und einen Versionszähler;
// Charts zeichnen per requestAnimationFrame, wenn sich die Version geändert hat. Jeder Trade wird verarbeitet.
// Backpressure/Konsistenz: Sequenzlücke oder „resync“ ⇒ Snapshot neu holen, zwischenzeitliche Ticks puffern.
import { useEffect, useState } from "react";
import { ccApi, type Bar, type MarketSnapshot, type Tick } from "@/lib/ccApi";
import { MinuteModel, RangeBuilder, RxvBuilder } from "./bars";
import { checkSeq } from "./levels";
import { RateWindow } from "./stale";

export type StreamStatus = "idle" | "connecting" | "live" | "resyncing" | "reconnecting" | "error";

export interface StreamInfo {
  status: StreamStatus;
  error: string | null;
  source: string | null;
  contract: string | null;
  day: string | null;
  last: number | null;
  lastTickMs: number | null;
  /** Empfangszeit (Wanduhr) des letzten Ticks */
  lastRecvMs: number | null;
  ticksPerSec: number;
  ticksTotal: number;
  /** ältester Tick, aus dem Range/4RxV berechnet wurden */
  tickHistoryFromMs: number | null;
  gaps: MarketSnapshot["gaps"];
  resyncs: number;
  seqGaps: number;
  connectedAt: number | null;
  /** Abgleich: vom Server geschlossene Kerzen / davon abweichend zur eigenen Tick-Berechnung */
  serverBars: number;
  barMismatches: number;
}

type Listener = () => void;

class MarketStream {
  minute = new MinuteModel();
  range = new RangeBuilder(8);
  rxv = new RxvBuilder(4);
  /** letzte Ticks für das Zeit-&-Umsatz-Band (neueste zuletzt) */
  tape: Tick[] = [];
  /** erhöht sich bei jeder Modelländerung */
  version = 0;
  /** erhöht sich bei jedem vollständigen Neuaufbau (Snapshot) */
  epoch = 0;
  info: StreamInfo = {
    status: "idle", error: null, source: null, contract: null, day: null, last: null, lastTickMs: null, lastRecvMs: null,
    ticksPerSec: 0, ticksTotal: 0, tickHistoryFromMs: null, gaps: [], resyncs: 0, seqGaps: 0, connectedAt: null, serverBars: 0, barMismatches: 0,
  };
  private es: EventSource | null = null;
  private refs = 0;
  private lastSeq: number | null = null;
  private pending: { seq: number; ticks: Tick[] }[] = [];
  private resyncing = false;
  private rate = new RateWindow(5000);
  private listeners = new Set<Listener>();
  private reconnectTimer: ReturnType<typeof setTimeout> | null = null;
  private lastMismatch = 0;

  subscribe(fn: Listener): () => void {
    this.listeners.add(fn);
    return () => this.listeners.delete(fn);
  }
  private emit() {
    this.version++;
    for (const l of this.listeners) l();
  }

  acquire(): () => void {
    this.refs++;
    if (this.refs === 1) this.connect();
    return () => {
      this.refs--;
      if (this.refs <= 0) this.disconnect();
    };
  }

  private connect() {
    this.disconnect(false);
    this.info = { ...this.info, status: this.info.connectedAt ? "reconnecting" : "connecting", error: null };
    this.emit();
    let es: EventSource;
    try {
      es = new EventSource(ccApi.streamUrl());
    } catch (e) {
      this.info = { ...this.info, status: "error", error: String(e) };
      this.emit();
      this.scheduleReconnect();
      return;
    }
    this.es = es;
    es.addEventListener("snapshot", (ev) => this.onSnapshot(JSON.parse((ev as MessageEvent).data) as MarketSnapshot));
    es.addEventListener("ticks", (ev) => this.onTicks(JSON.parse((ev as MessageEvent).data) as { seq: number; ticks: Tick[] }));
    es.addEventListener("bar", (ev) => this.onBar(JSON.parse((ev as MessageEvent).data) as Bar));
    es.addEventListener("resync", () => void this.resync("Server verlangt Neuabgleich"));
    es.onerror = () => {
      // EventSource verbindet selbst neu (retry); geschlossen ⇒ eigener Neuversuch.
      this.info = { ...this.info, status: "reconnecting", error: "Verbindung zum Stream unterbrochen" };
      this.emit();
      if (es.readyState === EventSource.CLOSED) this.scheduleReconnect();
    };
  }

  private scheduleReconnect() {
    if (this.reconnectTimer || this.refs <= 0) return;
    this.reconnectTimer = setTimeout(() => {
      this.reconnectTimer = null;
      if (this.refs > 0) this.connect();
    }, 3000);
  }

  private disconnect(resetStatus = true) {
    if (this.reconnectTimer) { clearTimeout(this.reconnectTimer); this.reconnectTimer = null; }
    if (this.es) { this.es.close(); this.es = null; }
    if (resetStatus) { this.info = { ...this.info, status: "idle" }; }
  }

  private reset(s: MarketSnapshot) {
    this.minute.reset(s.bars ?? [], s.forming ?? null);
    this.range = new RangeBuilder(8);
    this.rxv = new RxvBuilder(4);
    const ticks = s.ticks ?? [];
    this.range.ingest(ticks);
    this.rxv.ingest(ticks);
    this.tape = ticks.slice(-300);
    this.lastSeq = s.seq;
    this.lastMismatch = 0;
    this.epoch++;
    const last = ticks.length ? ticks[ticks.length - 1] : null;
    const lastBar = s.forming ?? (s.bars?.length ? s.bars[s.bars.length - 1] : null);
    this.info = {
      ...this.info,
      status: s.error ? "error" : "live",
      error: s.error ?? null,
      source: s.source,
      contract: s.contract,
      day: s.day,
      last: last ? last[1] : lastBar?.c ?? null,
      lastTickMs: last ? last[0] : null,
      tickHistoryFromMs: ticks.length ? ticks[0][0] : null,
      gaps: s.gaps ?? [],
      connectedAt: this.info.connectedAt ?? Date.now(),
    };
  }

  private onSnapshot(s: MarketSnapshot) {
    this.reset(s);
    this.resyncing = false;
    this.pending = [];
    this.emit();
  }

  private onTicks(msg: { seq: number; ticks: Tick[] }) {
    if (this.resyncing) { this.pending.push(msg); return; }
    const c = checkSeq(this.lastSeq, msg.seq);
    if (c === "duplicate") return;
    if (c === "gap") {
      this.info = { ...this.info, seqGaps: this.info.seqGaps + 1 };
      this.pending.push(msg);
      void this.resync(`Sequenzlücke (${this.lastSeq} → ${msg.seq})`);
      return;
    }
    this.apply(msg);
    this.emit();
  }

  private apply(msg: { seq: number; ticks: Tick[] }) {
    this.lastSeq = msg.seq;
    const t = msg.ticks;
    if (!t.length) return;
    this.minute.ingest(t);
    this.range.ingest(t);
    this.rxv.ingest(t);
    this.tape.push(...t);
    if (this.tape.length > 300) this.tape.splice(0, this.tape.length - 300);
    const now = Date.now();
    this.rate.add(now, t.length);
    const last = t[t.length - 1];
    this.info = {
      ...this.info,
      status: "live",
      error: null,
      last: last[1],
      lastTickMs: last[0],
      lastRecvMs: now,
      ticksPerSec: this.rate.rate(now),
      ticksTotal: this.info.ticksTotal + t.length,
    };
  }

  private onBar(b: Bar) {
    if (this.resyncing) return; // Snapshot bringt die Kerze ohnehin mit
    this.minute.applyServerBar(b);
    this.info = { ...this.info, serverBars: this.info.serverBars + 1, barMismatches: this.info.barMismatches + (this.minute.mismatches - this.lastMismatch) };
    this.lastMismatch = this.minute.mismatches;
    this.emit();
  }

  /** Snapshot neu holen; zwischenzeitlich empfangene Ticks nach dem Snapshot in Reihenfolge anwenden. */
  async resync(reason: string) {
    if (this.resyncing) return;
    this.resyncing = true;
    this.info = { ...this.info, status: "resyncing", error: reason, resyncs: this.info.resyncs + 1 };
    this.emit();
    try {
      const s = await ccApi.market(20000);
      this.reset(s);
      const later = this.pending.filter((m) => m.seq > s.seq).sort((a, b) => a.seq - b.seq);
      this.pending = [];
      this.resyncing = false;
      for (const m of later) {
        if (checkSeq(this.lastSeq, m.seq) === "ok") this.apply(m);
        else { void this.resync("Lücke nach Neuabgleich"); break; }
      }
      this.emit();
    } catch (e) {
      this.resyncing = false;
      this.info = { ...this.info, status: "error", error: `Neuabgleich fehlgeschlagen: ${e instanceof Error ? e.message : String(e)}` };
      this.emit();
      setTimeout(() => { if (this.refs > 0) void this.resync("erneuter Versuch"); }, 3000);
    }
  }

  /** Tickrate neu berechnen (ohne neue Ticks fällt sie auf 0). */
  refreshRate() {
    this.info = { ...this.info, ticksPerSec: this.rate.rate(Date.now()) };
  }
}

export const marketStream = new MarketStream();

/** Verbindet (referenzgezählt) und liefert Statusinformationen mit höchstens 4 Aktualisierungen/s. */
export function useMarketStream(): StreamInfo {
  const [info, setInfo] = useState<StreamInfo>(marketStream.info);
  useEffect(() => {
    const release = marketStream.acquire();
    let dirty = true;
    const unsub = marketStream.subscribe(() => { dirty = true; });
    const timer = setInterval(() => {
      marketStream.refreshRate();
      if (dirty || marketStream.info.status === "live") { dirty = false; setInfo({ ...marketStream.info }); }
    }, 250);
    return () => { clearInterval(timer); unsub(); release(); };
  }, []);
  return info;
}

// Nur Entwicklung: Zugriff für Browser-Prüfungen (Vergleich Client-Kerzen ↔ Server-Kerzen).
if (import.meta.env?.DEV && typeof window !== "undefined") (window as unknown as { __ccStream: MarketStream }).__ccStream = marketStream;
