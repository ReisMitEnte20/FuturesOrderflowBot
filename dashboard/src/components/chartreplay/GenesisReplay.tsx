// Replay einer GENESIS-Forschungsvariante: 1m-Kerzen des Handelstags (aus dem lokalen Bar-Cache, über das Backend nur gelesen) mit den
// Ledger-Trades dieses Tages – Einstieg/Ausstieg zur Marktzeit und zum Füllpreis der Studie. Delta/CVD aus denselben Minutenbalken.
// Forschung, nur lesen, keine Orders.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import { money, num } from "@/lib/backtestingApi";
import { ledgerApi, neighbourDays, onMnqChart, replayMarks, sourceTag, tradeDays, unitNote, windowRows, etHm, type DayBars } from "@/lib/genesisLedger";
import { TickReplayChart, type ReplayMarker, type ReplaySlot, type ReplayZone } from "@/components/research/TickReplayChart";
import { useVariant } from "@/components/results/GenesisReport";

export function GenesisReplay({ slug, day, n, onBack, onPick }: {
  slug: string; day: string | null; n: number | null; onBack: () => void; onPick: (day: string, n: number | null) => void;
}) {
  const v = useVariant(slug);
  const all = useMemo(() => v.data?.trades ?? [], [v.data]);
  const trades = useMemo(() => all.filter(onMnqChart), [all]); // MES-/Spread-Trades passen nicht auf den MNQ-Chart
  const hidden = all.length - trades.length;
  const days = useMemo(() => tradeDays(trades), [trades]);
  const cur = day ?? (n != null ? trades.find((t) => t.n === n)?.day : null) ?? days[0] ?? null;
  const dayTrades = useMemo(() => trades.filter((t) => t.day === cur), [trades, cur]);
  const [bars, setBars] = useState<{ day: string; data: DayBars | null; err: string | null } | null>(null);
  useEffect(() => {
    if (!cur) return;
    const ac = new AbortController();
    setBars(null);
    ledgerApi.bars(cur, ac.signal).then((data) => setBars({ day: cur, data, err: null })).catch((e) => !ac.signal.aborted && setBars({ day: cur, data: null, err: String(e?.message ?? e) }));
    return () => ac.abort();
  }, [cur]);
  const rows = useMemo(() => (bars?.data ? windowRows(bars.data.rows, dayTrades, 60) : []), [bars, dayTrades]);
  const slots: ReplaySlot[] = useMemo(() => rows.map((r) => ({
    label: etHm(r[0]), range: `${etHm(r[0])}–${etHm(r[0] + 60)} ET`, status: "abgeschlossen",
    candle: { bucket: 0, firstIdx: 0, lastIdx: 0, open: r[1], high: r[2], low: r[3], close: r[4], volume: r[5], buyVolume: (r[5] + r[6]) / 2, sellVolume: (r[5] - r[6]) / 2, trades: 0 },
  })), [rows]);
  const delta = useMemo(() => {
    let c = 0;
    return rows.length ? { delta: rows.map((r) => r[6]), cvd: rows.map((r) => (c += r[6])) } : null;
  }, [rows]);
  const marks = useMemo(() => replayMarks(rows, dayTrades), [rows, dayTrades]);
  const focusN = n != null && dayTrades.some((t) => t.n === n) ? n : dayTrades[0]?.n ?? null;
  const markers: ReplayMarker[] = useMemo(() => marks.flatMap((m) => {
    const out: ReplayMarker[] = [];
    const focus = focusN == null ? undefined : m.n === focusN;
    if (m.entrySlot != null && m.entry != null) out.push({ kind: "entry", slot: m.entrySlot, price: m.entry, side: m.side, label: `#${m.n} ${m.side} ${num(m.entry, 2)}`, focus });
    if (m.exitSlot != null && m.exit != null) out.push({ kind: "exit", slot: m.exitSlot, price: m.exit, side: m.side, label: `#${m.n} Ausstieg ${num(m.exit, 2)} · ${money(m.net)}`, focus });
    return out;
  }), [marks, focusN]);
  // Haltebereich als Zone – bei Studien ohne gespeicherte Preise (Studie 5) die einzige Markierung (keine erfundenen Preise).
  const zones: ReplayZone[] = useMemo(() => marks.filter((m) => m.entrySlot != null).map((m) => {
    const a = m.entrySlot!, b = m.exitSlot ?? rows.length - 1;
    const seg = rows.slice(a, b + 1);
    return { fromSlot: a, toSlot: b, low: Math.min(...seg.map((r) => r[3])), high: Math.max(...seg.map((r) => r[2])),
      color: m.net >= 0 ? "#3cf0a0" : "#f0566a", opacity: m.n === focusN ? 0.1 : 0.04 };
  }), [marks, rows, focusN]);
  const nb = cur ? neighbourDays(days, cur) : { prev: null, next: null };
  const noPrices = dayTrades.length > 0 && dayTrades.every((t) => t.entry == null);
  const m = v.data?.detail.meta;
  const btn = "h-8 rounded-md border border-[var(--line-2)] bg-[var(--bg-2)] px-2.5 text-[12px] text-[var(--fg)] disabled:opacity-40";

  return (
    <section className="space-y-3" data-testid="genesis-replay">
      <div className="flex flex-wrap items-center gap-3 rounded-lg border border-[var(--line-2)] bg-[var(--panel)] px-3 py-2" data-testid="context-bar">
        <button onClick={onBack} className="h-8 rounded-md border border-[var(--cyan)] px-3 text-[12px] font-medium text-[var(--cyan)]" data-testid="context-back">← Bericht</button>
        <span className="text-[14px] font-semibold text-[var(--fg)]">{m ? `${m.study} · ${m.variant} — ${m.title}` : slug}</span>
        {m && <span className="rounded border border-[var(--cyan)] px-1.5 py-0.5 text-[11px] font-semibold text-[var(--cyan)]">{sourceTag(m)}</span>}
        <span className="ml-auto flex flex-wrap items-center gap-2">
          <button className={btn} disabled={!nb.prev} onClick={() => nb.prev && onPick(nb.prev, null)} data-testid="gen-prev-day">‹ Tag</button>
          <select className={btn} value={cur ?? ""} onChange={(e) => onPick(e.target.value, null)} aria-label="Handelstag" data-testid="gen-day">
            {cur && !days.includes(cur) && <option value={cur}>{cur} (kein Trade)</option>}
            {days.map((d) => <option key={d} value={d}>{d}</option>)}
          </select>
          <button className={btn} disabled={!nb.next} onClick={() => nb.next && onPick(nb.next, null)} data-testid="gen-next-day">Tag ›</button>
        </span>
      </div>
      {v.loading && <p className="text-[13px] text-[var(--fg-dim)]">Lade Trades …</p>}
      {v.err && <p className="text-[13px] text-[var(--gold)]">Forschungsvariante nicht verfügbar: {v.err}</p>}
      {m && <p className="text-[12px] text-[var(--fg-dim)]">{unitNote(m)}. Kerzen: 1 Minute, Zeit New York (ET). Ein-/Ausstieg = Füllpreis der Studie inkl. 1 Tick Slippage.</p>}
      <div className="grid gap-3 xl:grid-cols-[minmax(0,1fr)_340px]">
        <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="gen-replay-chart">
          {!bars ? <p className="p-3 text-[13px] text-[var(--fg-dim)]">{cur ? "Lade Minutenbalken …" : "Kein Handelstag."}</p>
            : bars.err ? <p className="p-3 text-[13px] text-[var(--gold)]">Minutenbalken für {bars.day} nicht verfügbar: {bars.err}</p>
            : <TickReplayChart slots={slots} currentSlot={null} lastPrice={null} follow={false} height={520} markers={markers} zones={zones} delta={delta}
                selectedSlot={marks.find((x) => x.n === focusN)?.entrySlot ?? null} />}
          {noPrices && <p className="px-2 text-[11px] text-[var(--gold)]">Für diese Studie sind keine Füllpreise gespeichert – markiert ist nur der Haltezeitraum.</p>}
          {hidden > 0 && <p className="px-2 text-[11px] text-[var(--fg-dim)]">{hidden} MES-/Spread-Trades sind hier ausgeblendet – der Chart zeigt MNQ-Balken. Sie stehen vollständig im Trade-Journal.</p>}
        </div>
        <div className="rounded-lg border border-[var(--line)] bg-[var(--panel)] p-2" data-testid="gen-replay-trades">
          <div className="mb-1 text-[13px] font-semibold text-[var(--fg)]">Trades am {cur ?? "–"} · {dayTrades.length}</div>
          {dayTrades.map((t) => (
            <button key={t.n} onClick={() => onPick(t.day, t.n)} data-testid="gen-replay-trade"
              className={cn("block w-full rounded border px-2 py-1.5 text-left text-[12px]", t.n === focusN ? "border-[var(--cyan)] bg-[var(--bg-2)]" : "border-transparent hover:bg-[var(--bg-2)]")}>
              <div className="flex justify-between"><span className={t.side === "Long" ? "text-[var(--key)]" : "text-[var(--red)]"}>#{t.n} {t.side}</span>
                <span className={cn("mono", t.netUsd >= 0 ? "text-[var(--key)]" : "text-[var(--red)]")}>{money(t.netUsd)}</span></div>
              <div className="mono text-[11px] text-[var(--fg-dim)]">{t.entryEt?.slice(11, 16)} → {t.exitEt?.slice(11, 16)} ET · {t.entry == null ? "Preis –" : `${num(t.entry, 2)} → ${num(t.exit, 2)}`} · {t.grossTicks} Ticks · {t.exitReason}</div>
            </button>
          ))}
          {dayTrades.length === 0 && <p className="text-[12px] text-[var(--fg-dim)]">An diesem Tag kein Trade.</p>}
        </div>
      </div>
    </section>
  );
}
