// Kommandozentrale – kompakte Statusleiste (oben). Jedes Element nennt seine Quelle (Tooltip) und zeigt „veraltet“,
// wenn die Meldung älter als 10 s ist. Ohne Antwort des Backends wird nichts als „ok“ dargestellt.
import { Link } from "react-router";
import type { CcOverview, InfraItem } from "@/lib/ccApi";
import { useOverview } from "@/lib/cc/store";
import { fmtAge, isStaleAge } from "@/lib/cc/stale";
import { fmtHm } from "@/lib/cc/format";
import { healthTone, type Tone } from "@/lib/cc/status";
import { cn } from "@/lib/utils";
import { Dot, useNow } from "./ui";

interface Item { key: string; label: string; value: string; tone: Tone; tip: string; cls?: string; pulse?: boolean; strong?: boolean }

export function buildStatusItems(ov: CcOverview | null, okAt: number | null, error: string | null, now: number): Item[] {
  const fetchAge = okAt ? (now - okAt) / 1000 : null;
  const backendOk = fetchAge != null && fetchAge <= 6;
  const items: Item[] = [];
  items.push({
    key: "backend", label: "Backend", tone: backendOk ? "ok" : "error",
    value: backendOk ? "erreichbar" : okAt ? `weg seit ${fmtAge(fetchAge)}` : "nicht erreichbar",
    tip: `Backend /api/cc/overview\n${backendOk ? `letzte Antwort vor ${fmtAge(fetchAge)}` : error ?? "keine Antwort"}\nQuelle: Dashboard (eigene Abfrage)`,
  });
  if (!ov) return items;
  const ovStale = !backendOk;
  const infra = (id: string) => ov.infra.find((i) => i.id === id);
  const fromInfra = (i: InfraItem | undefined, label: string, cls?: string): Item => {
    if (!i) return { key: label, label, value: "keine Angabe", tone: "muted", tip: `${label}: vom Backend nicht gemeldet`, cls };
    const stale = ovStale || (i.ageSeconds != null && isStaleAge(i.ageSeconds));
    return {
      key: i.id, label: i.label || label, cls,
      value: stale ? `${i.value} (veraltet)` : i.value,
      tone: stale ? "warn" : healthTone(i.state),
      tip: `${i.label}: ${i.value}${i.detail ? `\n${i.detail}` : ""}\nQuelle: ${i.source}\nAlter: ${i.ageSeconds == null ? "unbekannt" : fmtAge(i.ageSeconds)}${stale ? "\n→ veraltet, Zustand nicht gesichert" : ""}`,
    };
  };
  const m = ov.market;
  const tickAge = m.tickAgeMs == null ? null : m.tickAgeMs / 1000;
  const live = !ovStale && tickAge != null && tickAge <= 3;
  items.push({
    key: "market", label: "Marktdaten", pulse: live,
    tone: ovStale ? "warn" : tickAge == null ? "muted" : tickAge <= 3 ? "ok" : tickAge <= 10 ? "warn" : "error",
    value: ovStale ? "unbekannt" : tickAge == null ? "keine Ticks" : tickAge <= 3 ? "live" : `keine Ticks seit ${fmtAge(tickAge)}`,
    tip: `Letzter Tick: ${m.lastTickUtc ?? "–"}\nQuelle: ${m.source}`,
  });
  items.push(fromInfra(infra("atas"), "ATAS", "hidden md:flex"));
  items.push(fromInfra(infra("simulator"), "Simulator", "hidden xl:flex"));
  items.push({ key: "contract", label: "Kontrakt", value: ov.contract.code ?? "unbekannt", tone: ov.contract.code ? "neutral" : "warn", tip: `Kontrakt: ${ov.contract.code ?? "unbekannt"}\nQuelle: ${ov.contract.source}`, cls: "hidden lg:flex" });
  const s = ov.session;
  items.push({
    key: "session", label: "Session", cls: "hidden md:flex", tone: s.phase === "läuft" ? "ok" : s.phase === "Close-out" ? "warn" : "muted",
    value: `${s.name} · ${s.phase}`,
    tip: `Session ${s.name} (${s.phase})${s.startUtc ? `\nBeginn ${fmtHm(s.startUtc)}` : ""}${s.endUtc ? ` · Ende ${fmtHm(s.endUtc)}` : ""}${s.closeOutUtc ? `\nClose-out ${fmtHm(s.closeOutUtc)}` : ""}${s.next ? `\nNächste: ${s.next.name} um ${fmtHm(s.next.startUtc)}` : ""}\nZeiten in Ortszeit`,
  });
  const b = ov.bots;
  items.push({
    key: "bots", label: "Bots", strong: b.orderCapable > 0 && !ovStale,
    tone: ovStale ? "warn" : b.orderCapable > 0 ? "armed" : "neutral",
    value: ovStale ? `${b.started}/${b.total} · Zustand unbekannt` : `${b.started}/${b.total} gestartet · ${b.orderCapable > 0 ? `${b.orderCapable} SCHARF` : "keiner scharf"}`,
    tip: `Gestartet: ${b.started} von ${b.total}\nScharf (Schicht armed): ${b.armed}\nDarf jetzt Orders senden: ${b.orderCapable}\nQuelle: /api/cc/overview`,
  });
  items.push({ key: "rate", label: "Tickrate", cls: "hidden lg:flex", tone: "neutral", value: m.ticksPerSecond == null || ovStale || tickAge == null || tickAge > 10 ? "–" : `${Math.round(m.ticksPerSecond)}/s`, tip: `Ticks pro Sekunde (Backend-Zählung); ohne frische Ticks nicht angezeigt\nQuelle: ${m.source}` });
  items.push({ key: "lasttick", label: "Letzter Tick", cls: "hidden lg:flex", tone: tickAge == null ? "muted" : tickAge <= 3 ? "neutral" : "warn", value: tickAge == null || ovStale ? "–" : `vor ${fmtAge(tickAge)}`, tip: `Alter des letzten Ticks laut Backend\nQuelle: ${m.source}` });
  items.push(fromInfra(infra("bridge"), "Bridge", "hidden xl:flex"));
  items.push(fromInfra(infra("recorder"), "Recorder", "hidden 2xl:flex"));
  return items;
}

export function StatusBar() {
  const ov = useOverview();
  const now = useNow(1000);
  const items = buildStatusItems(ov.data, ov.okAt, ov.error, now);
  return (
    <Link to="/health" className="flex min-w-0 flex-1 items-center gap-1 overflow-hidden [mask-image:linear-gradient(to_right,#000_calc(100%-28px),transparent)]" title="System Health öffnen – alle Systemzustände" data-testid="status-bar">
      {items.map((i) => (
        <span key={i.key} className={cn("flex h-[26px] flex-shrink-0 items-center gap-1.5 rounded-[4px] px-2 text-[11px] hover:bg-[rgba(34,53,79,0.4)]", i.strong && "bg-[var(--cc-armed)] text-[#1a0b05] hover:bg-[var(--cc-armed)]", i.cls)} title={i.tip}>
          {!i.strong && <Dot tone={i.tone} pulse={i.pulse} />}
          <span className={cn("whitespace-nowrap", i.strong ? "font-semibold" : "text-[var(--cc-muted)]")}>{i.label}</span>
          <span className={cn("cc-num whitespace-nowrap", i.strong ? "font-bold" : i.tone === "warn" ? "text-[var(--cc-warn)]" : i.tone === "error" ? "text-[var(--cc-down)]" : "text-[var(--fg)]")}>{i.value}</span>
        </span>
      ))}
    </Link>
  );
}
