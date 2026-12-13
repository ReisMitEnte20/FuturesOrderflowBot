// PROJECT ALPHA III – Research Terminal (nur lesen). Command Center, P0 gegen P1, Geld, Forward-Shadow, Trade Explorer mit Replay,
// Prüfungen und Tickdaten. Historische Forschung (Jan.–Nov. 2026) und Vorwärtsdaten werden nie gemischt. Keine Orders, keine Steuerung.
import { useEffect, useMemo, useRef, useState } from "react";
import type { Go, Patch } from "@/pages/AlphaLab";
import { alphaApi, type Alpha3Overview, type Alpha3Session, type Alpha3Trade } from "@/lib/alphaApi";
import { forwardApi, type ShadowView as ShadowData, type ShadowSide } from "@/lib/forwardApi";
import { deDate, num, pct, pval, usd, utcTime } from "@/lib/alphaFormat";
import { equityCurve, monthly, inPeriod, PERIODS, replayStartIndex, STRAT_COLOR, to5m, visibleMarks, type DayRow, type Period } from "@/lib/alpha3Format";
import { REPLAY_SPEEDS } from "@/lib/replayPrefs";
import { Async, CHART, EChart, Note, PageHead, Panel, Seg, Signed, Tag, Td, Th, TableWrap, axisStyle, legendStyle, useAsync } from "./AlphaUi";

interface ViewProps { q: URLSearchParams; patch: Patch; go: Go }
const STRATS = ["P0", "P1"] as const;
const LABEL: Record<string, string> = { P0: "P0 – B/R0 Demo", P1: "P1 – Short-only Shadow" };
const HIST = "Historische Simulation 02.01.–24.11.2026 (Forschungshistorie, kein Holdout)";
const yNum = { ...axisStyle, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => num(v) } };

function BigNum({ label, value, sub, tone, onClick, testid }: { label: React.ReactNode; value: React.ReactNode; sub?: React.ReactNode; tone?: "ok" | "warn" | "bad" | "neutral"; onClick?: () => void; testid?: string }) {
  const color = tone === "ok" ? "text-[var(--key)]" : tone === "warn" ? "text-[var(--gold)]" : tone === "bad" ? "text-[var(--red)]" : "text-[var(--fg)]";
  const body = (
    <>
      <p className="eyebrow">{label}</p>
      <p className={`mt-1 font-mono text-[26px] font-bold leading-none tabular-nums ${color}`}>{value}</p>
      {sub && <div className="mt-1 text-[11px] text-[var(--fg-faint)]">{sub}</div>}
    </>
  );
  return onClick
    ? <button onClick={onClick} data-testid={testid} className="panel w-full px-4 py-3 text-left transition-colors hover:border-[var(--cyan)]">{body}</button>
    : <div className="panel px-4 py-3" data-testid={testid}>{body}</div>;
}

function StratDot({ s }: { s: string }) {
  return <span className="mr-1.5 inline-block h-2.5 w-2.5 rounded-full align-middle" style={{ background: STRAT_COLOR[s] }} aria-hidden />;
}

function verdictTone(v: string): "ok" | "warn" | "bad" | "info" | "neutral" {
  return v === "BEHALTEN" ? "ok" : v === "SHADOW-TEST" ? "info" : v === "VERWERFEN" ? "bad" : v === "DATEN FEHLEN" || v === "UNKLAR" ? "warn" : "neutral";
}
const VERDICTS: { key: string; label: string; v: string; why: string }[] = [
  { key: "P0", label: "P0 – B/R0", v: "BEHALTEN", why: "Demo läuft unverändert; kein Vorteil nach Suchraumkorrektur, aber auch keine bessere Alternative" },
  { key: "P1", label: "P1 – nur Short", v: "SHADOW-TEST", why: "historisch leicht vorn, im Rauschen (+0,85 USD/Tag, KI −8,7…+9,7); hängt an Mai–Juli" },
  { key: "P2", label: "P2 – nur Long", v: "VERWERFEN", why: "0 Bestehen, 14 Sperren" },
  { key: "P3", label: "P3 – Tagesregel aus", v: "VERWERFEN", why: "weniger Bestehen als P0" },
  { key: "P4/P5", label: "P4/P5 – Sperre gelockert", v: "VERWERFEN", why: "identisch mit P0 bei Bestehen, kein eigener Nutzen" },
  { key: "K1-K5", label: "K1–K5 neue Mechanismen", v: "VERWERFEN", why: "alle fünf vorab registrierten Tests verfehlt" },
  { key: "ML", label: "Meta-Labeling (ML)", v: "DATEN FEHLEN", why: "AUC 0,44–0,47; 5,7 Fälle je Merkmal" },
  { key: "4RxV", label: "4RxV / Heavy Absorption", v: "DATEN FEHLEN", why: "kein vollständiger echter Ticktag vorhanden" },
];

// ================================================================ Command Center

export function CommandCenter({ go }: ViewProps) {
  const a3 = useAsync((s) => alphaApi.alpha3(s), []);
  const sh = useAsync((s) => forwardApi.shadow(s), []);
  return (
    <>
      <PageHead title="Command Center" sub="Was läuft, wie steht es heute, wie viel Abstand bleibt – P0 und P1 nebeneinander." />
      <Panel eyebrow="Jetzt" title="Was läuft" className="mb-3">
        <div className="grid gap-2 sm:grid-cols-2">
          <div className="rounded-lg border border-[var(--line-2)] px-3 py-2" data-testid="cc-running-p0">
            <p className="text-[13px] text-[var(--fg)]"><StratDot s="P0" /><b>P0 – B/R0 Demo</b> <Tag tone="ok">läuft in ATAS (Simulator)</Tag></p>
            <p className="mt-1 text-[11px] text-[var(--fg-faint)]">Bedienung nur in ATAS. Hier: virtuelle Nachrechnung auf denselben Sessions.</p>
          </div>
          <div className="rounded-lg border border-[var(--line-2)] px-3 py-2" data-testid="cc-running-p1">
            <p className="text-[13px] text-[var(--fg)]"><StratDot s="P1" /><b>P1 – Short-only Shadow</b> <Tag tone="info">nur virtuell</Tag></p>
            <p className="mt-1 text-[11px] text-[var(--fg-faint)]">Keine Orderberechtigung, keine Kontoverbindung, kein Eingriff in ATAS.</p>
          </div>
        </div>
      </Panel>
      <Async state={sh} what="Vorwärts-Shadow">{(v) => <ShadowKpis v={v} go={go} />}</Async>
      <Async state={a3} what="ALPHA III">{(d) => d.exists ? <HistoryKpis d={d} go={go} /> : <Note tone="warn">{d.hint}</Note>}</Async>
      <Panel eyebrow="Urteil ALPHA III" title="Je Strategie" className="mt-3">
        <div className="grid gap-2 sm:grid-cols-2 xl:grid-cols-4" data-testid="cc-verdicts">
          {VERDICTS.map((x) => (
            <div key={x.key} className="rounded-lg border border-[var(--line-2)] px-3 py-2">
              <div className="flex items-center justify-between gap-2"><span className="text-[12.5px] text-[var(--fg)]">{x.label}</span><Tag tone={verdictTone(x.v)}>{x.v}</Tag></div>
              <p className="mt-1 text-[11px] text-[var(--fg-faint)]">{x.why}</p>
            </div>
          ))}
        </div>
      </Panel>
    </>
  );
}

function sideToday(s: ShadowSide, today: string) {
  return s.primary.days.find((d) => d.day === today)?.dayPnl ?? 0;
}

function ShadowKpis({ v, go }: { v: ShadowData; go: Go }) {
  const today = new Date().toISOString().slice(0, 10);
  const freezeDay = v.config.freezeUtc.slice(0, 10);
  const started = v.accountStart != null;
  return (
    <Panel eyebrow={`Vorwärts ab Freeze ${deDate(freezeDay)} · ${v.config.id}`} title="Heute und seit Freeze (virtuell, 3 MNQ, 1 Tick)" className="mb-3"
      right={<Tag tone={v.checks.every((c) => c.ok) ? "ok" : "bad"}>{v.checks.filter((c) => c.ok).length}/{v.checks.length} Kontrollen</Tag>}>
      {!started && <Note tone="info" className="mb-2">Noch kein Kontotag: Das Konto startet am ersten Tag nach dem Freeze, an dem London und New York vollständig aufgenommen sind. Abgeschlossene Vorwärtssessions in der Quelle: <b>{v.completeSessions}</b>.</Note>}
      <div className="grid gap-2 sm:grid-cols-2 xl:grid-cols-4">
        {v.sides.map((s) => (
          <BigNum key={s.strategy} testid={`cc-today-${s.strategy}`} label={<><StratDot s={s.strategy} />{s.label} · heute</>}
            value={usd(sideToday(s, today), 0, true)} tone={sideToday(s, today) > 0 ? "ok" : sideToday(s, today) < 0 ? "bad" : "neutral"}
            sub={`seit Freeze ${usd(s.primary.netAfterCosts, 0, true)} · ${s.taken} Trades`} onClick={() => go("shadow")} />
        ))}
        {v.sides.map((s) => (
          <BigNum key={`b${s.strategy}`} testid={`cc-buffer-${s.strategy}`} label={`${s.strategy} Restabstand zur MLL`} value={usd(s.primary.buffer)}
            sub={s.primary.toPass != null ? `bis Bestehen ${usd(s.primary.toPass)} · ${s.primary.phase}` : s.primary.phase} onClick={() => go("shadow")} />
        ))}
      </div>
      <div className="mt-2 grid gap-2 sm:grid-cols-3">
        <BigNum label="Auszahlung (virtuell)" value={usd(Math.max(...v.sides.map((s) => s.primary.payableNow)))} sub="heute zulässig, größeres Konto · echte Zahlungen nur mit Beleg" />
        <BigNum label="Kontotage" value={num(v.accountDays.length)} sub={v.incompleteFrom ? `unvollständig ab ${deDate(v.incompleteFrom)}` : started ? `seit ${deDate(v.accountStart)}` : "noch nicht gestartet"} />
        <BigNum label="Neue Daten" value={num(v.completeSessions)} sub="abgeschlossene Vorwärtssessions im B/R0-Register (nur lesend)" />
      </div>
    </Panel>
  );
}

function HistoryKpis({ d, go }: { d: Alpha3Overview; go: Go }) {
  const rob = (id: string) => d.robustness.find((r) => r.id === id);
  const b = d.stats?.bootstrap_P1_minus_P0?.["1"];
  const ev = (k: string) => d.money?.scenarios?.find((s: any) => s.key === k);
  const evalMed = (k: string, h: number) => ev(k)?.eval?.horizons?.find((x: any) => x.h === h)?.receivedTrader?.median;
  const fundedBlock = (k: string) => ev(k)?.funded?.blocks30?.received?.median;
  return (
    <Panel eyebrow={HIST} title="P0 gegen P1 – Forschungshistorie" right={<button onClick={() => go("p0p1")} className="text-[12px] text-[var(--cyan)] hover:underline">Vergleich öffnen →</button>}>
      <div className="grid gap-2 sm:grid-cols-2 xl:grid-cols-4">
        {STRATS.map((s) => (
          <BigNum key={s} testid={`cc-pass-${s}`} label={<><StratDot s={s} />{s} Bestehen bis Tag 60</>}
            value={`${rob(`${s}|1|base|ref`)?.fair_pass60 ?? "–"} / 129`} sub={`ohne alle 5 Schlüsseltage: ${rob(`${s}|1|drop_all5|ref`)?.fair_pass60 ?? "–"}`}
            onClick={() => go("p0p1", { cs: s })} />
        ))}
        <BigNum label="P1 − P0 je Tag (1 MNQ)" value={usd(b?.mean_usd_day, 2, true)} sub={b ? `95 %-KI ${num(b.ci95[0], 1)} … ${num(b.ci95[1], 1)} → im Rauschen` : ""} tone="warn" onClick={() => go("lab3")} />
        <BigNum label="Hansen SPA (ganzer Suchraum)" value={pval(d.stats?.family_A_all_trials_vs_zero?.p_hansen_spa)} sub={`DSR P0 ${num(d.stats?.dsr?.P0_1?.dsr, 2)} · P1 ${num(d.stats?.dsr?.P1_1?.dsr, 2)}`} tone="bad" onClick={() => go("lab3")} />
      </div>
      <div className="mt-2 grid gap-2 sm:grid-cols-2 xl:grid-cols-4">
        {STRATS.map((s) => (
          <BigNum key={`m${s}`} testid={`cc-money-${s}`} label={`${s} Eingang bis Tag 60 ab Eval (Median)`} value={usd(evalMed(`${s}-Flex-1T`, 60))}
            sub={`je 30-Tage-Block ab Funded: Median ${usd(fundedBlock(`${s}-Flex-1T`))}`} onClick={() => go("money", { ms: `${s}-Flex-1T` })} />
        ))}
        <BigNum label="Claude = Codex?" value={d.xval?.decisions?.classes?.IDENTISCH === 2160 ? "ja" : "prüfen"} tone="ok"
          sub={`2160/2160 Entscheidungen · ${num(d.xval?.accounts?.classes?.["ANDERE DEFINITION"])} Kontozeilen andere Definition`} onClick={() => go("lab3")} />
        <BigNum label="Einstieg +1 Minute" value={`${rob("P0|1|base|delay1")?.fair_lost60 ?? "–"} verloren`} tone="bad" sub="P0, 129 Starts: Verzögerung ist das größte Ausführungsrisiko" onClick={() => go("lab3")} />
      </div>
    </Panel>
  );
}

// ================================================================ P0 gegen P1 (historisch)

export function P0P1View({ q, patch, go }: ViewProps) {
  const a3 = useAsync((s) => alphaApi.alpha3(s), []);
  const slip = q.get("cslip") === "2" ? 2 : 1;
  const qty = q.get("cq") === "3" ? 3 : 1;
  const tr0 = useAsync((s) => alphaApi.alpha3Trades("P0", slip, s), [slip]);
  const tr1 = useAsync((s) => alphaApi.alpha3Trades("P1", slip, s), [slip]);
  return (
    <>
      <PageHead title="P0 gegen P1" sub={HIST} right={
        <div className="flex gap-2">
          <Seg value={String(slip)} onChange={(v) => patch({ cslip: v === "1" ? null : v })} options={[{ value: "1", label: "1 Tick" }, { value: "2", label: "2 Ticks" }]} />
          <Seg value={String(qty)} onChange={(v) => patch({ cq: v === "1" ? null : v })} options={[{ value: "1", label: "1 MNQ" }, { value: "3", label: "3 MNQ" }]} />
        </div>} />
      <Async state={a3} what="Tagesergebnisse">{(d) => <CompareCharts d={d} slip={slip} qty={qty} go={go} />}</Async>
      {tr0.data && tr1.data && <TradeStats t0={tr0.data} t1={tr1.data} qty={qty} slip={slip} go={go} />}
    </>
  );
}

function CompareCharts({ d, slip, qty, go }: { d: Alpha3Overview; slip: number; qty: number; go: Go }) {
  const rows = d.daily as DayRow[];
  const curves = STRATS.map((s) => ({ s, c: equityCurve(rows, `${s}_${slip}`, qty) }));
  const days = rows.map((r) => r.day);
  const eqOpt = useMemo(() => ({
    grid: { left: 56, right: 16, top: 28, bottom: 28 }, legend: { ...legendStyle, data: STRATS.map((s) => LABEL[s]) },
    tooltip: { ...CHART.tooltip, trigger: "axis", valueFormatter: (v: number) => usd(v) },
    xAxis: { type: "category", data: days, ...axisStyle }, yAxis: { type: "value", ...axisStyle, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => num(v) } },
    series: curves.map(({ s, c }) => ({ name: LABEL[s], type: "line", showSymbol: false, lineStyle: { width: 2, color: STRAT_COLOR[s] }, itemStyle: { color: STRAT_COLOR[s] }, data: c.map((x) => x.equity) })),
  }), [rows, slip, qty]);
  const ddOpt = useMemo(() => ({
    grid: { left: 56, right: 16, top: 28, bottom: 28 }, legend: { ...legendStyle, data: STRATS.map((s) => LABEL[s]) },
    tooltip: { ...CHART.tooltip, trigger: "axis", valueFormatter: (v: number) => usd(v) },
    xAxis: { type: "category", data: days, ...axisStyle }, yAxis: { type: "value", ...yNum, max: 0 },
    series: curves.map(({ s, c }) => ({ name: LABEL[s], type: "line", showSymbol: false, lineStyle: { width: 2, color: STRAT_COLOR[s] }, itemStyle: { color: STRAT_COLOR[s] }, data: c.map((x) => x.dd) })),
  }), [rows, slip, qty]);
  const months = STRATS.map((s) => monthly(rows, `${s}_${slip}`, qty));
  const fin = curves.map(({ s, c }) => ({ s, net: c[c.length - 1]?.equity ?? 0, dd: Math.min(...c.map((x) => x.dd)) }));
  return (
    <>
      <div className="mb-3 grid gap-2 sm:grid-cols-2 xl:grid-cols-4">
        {fin.map((f) => <BigNum key={f.s} label={<><StratDot s={f.s} />{f.s} Netto nach Kosten</>} value={usd(f.net, 0, true)} tone={f.net > 0 ? "ok" : "bad"} onClick={() => go("explorer", { ev: f.s, es: String(slip) })} />)}
        {fin.map((f) => <BigNum key={`d${f.s}`} label={`${f.s} größter Drawdown`} value={usd(f.dd)} tone="warn" />)}
      </div>
      <Panel eyebrow="Equity (überlagert)" title={`Kumuliert, ${qty} MNQ, ${slip} Tick${slip > 1 ? "s" : ""}`} className="mb-3"><EChart option={eqOpt} height={260} ariaLabel="Equity P0 und P1" /></Panel>
      <Panel eyebrow="Drawdown (überlagert)" title="Abstand zum bisherigen Hoch" className="mb-3"><EChart option={ddOpt} height={180} ariaLabel="Drawdown P0 und P1" /></Panel>
      <Panel eyebrow="Monatskalender" title="Netto je Monat (Klick → Trades des Monats)" className="mb-3">
        <TableWrap maxH="40vh">
          <table className="w-full text-[12px]" data-testid="p0p1-calendar">
            <thead><tr><Th>Monat</Th>{STRATS.map((s) => <Th key={s} right><StratDot s={s} />{s}</Th>)}<Th right>P1 − P0</Th></tr></thead>
            <tbody>{months[0].map((m, i) => {
              const m1 = months[1][i];
              return (
                <tr key={m.month} className="border-t border-[var(--line)]">
                  <Td mono>{m.month}</Td>
                  {[m, m1].map((x, k) => <Td key={k} right mono><button className="hover:underline" onClick={() => go("explorer", { ev: STRATS[k], es: String(slip), em: m.month })}><Signed v={x.net}>{usd(x.net, 0, true)}</Signed></button></Td>)}
                  <Td right mono><Signed v={m1.net - m.net}>{usd(m1.net - m.net, 0, true)}</Signed></Td>
                </tr>
              );
            })}</tbody>
          </table>
        </TableWrap>
      </Panel>
    </>
  );
}

function stats(t: Alpha3Trade[], qty: number) {
  const tk = t.filter((x) => x.decision === "taken" && x.net1 != null);
  const net = tk.map((x) => (x.net1 ?? 0) * qty);
  const sum = (a: number[]) => a.reduce((p, c) => p + c, 0);
  const by = (f: (x: Alpha3Trade) => boolean) => { const a = tk.filter(f).map((x) => (x.net1 ?? 0) * qty); return { n: a.length, net: sum(a), win: a.length ? a.filter((v) => v > 0).length / a.length : 0 }; };
  const hold = tk.map((x) => (Date.parse(x.exitUtc!) - Date.parse(x.entryUtc!)) / 60000).sort((a, b) => a - b);
  let streak = 0, worst = 0; for (const v of net) { streak = v < 0 ? streak + 1 : 0; worst = Math.max(worst, streak); }
  const sorted = [...tk].sort((a, b) => (a.net1 ?? 0) - (b.net1 ?? 0));
  const months = new Set(tk.map((x) => x.day.slice(0, 7))).size;
  return { n: tk.length, net: sum(net), win: tk.length ? net.filter((v) => v > 0).length / tk.length : 0, long: by((x) => x.side === "long"), short: by((x) => x.side === "short"),
    london: by((x) => x.session === "London"), ny: by((x) => x.session === "NewYork"), holdMed: hold.length ? hold[Math.floor(hold.length / 2)] : 0, worstStreak: worst,
    best: sorted.slice(-3).reverse(), worst: sorted.slice(0, 3), perMonth: months ? tk.length / months : 0, nets: net,
    rejected: t.filter((x) => x.decision !== "taken").length };
}

function TradeStats({ t0, t1, qty, slip, go }: { t0: Alpha3Trade[]; t1: Alpha3Trade[]; qty: number; slip: number; go: Go }) {
  const st = { P0: stats(t0, qty), P1: stats(t1, qty) } as const;
  const open = (s: string, kv: Record<string, string> = {}) => go("explorer", { ev: s, es: String(slip), ...kv });
  const row = (label: string, f: (x: ReturnType<typeof stats>) => React.ReactNode, kv?: (s: string) => Record<string, string>) => (
    <tr className="border-t border-[var(--line)]"><Td>{label}</Td>{STRATS.map((s) => <Td key={s} right mono>{kv ? <button className="hover:underline" onClick={() => open(s, kv(s))}>{f(st[s])}</button> : f(st[s])}</Td>)}</tr>
  );
  const bins = Array.from({ length: 16 }, (_, i) => -150 * qty + i * 25 * qty);
  const hist = (nets: number[]) => bins.map((b) => nets.filter((v) => v >= b && v < b + 25 * qty).length);
  const distOpt = {
    grid: { left: 40, right: 12, top: 28, bottom: 28 }, legend: { ...legendStyle, data: STRATS.map((s) => LABEL[s]) }, tooltip: { ...CHART.tooltip, trigger: "axis" },
    xAxis: { type: "category", data: bins.map((b) => num(b)), ...axisStyle }, yAxis: { type: "value", ...yNum },
    series: STRATS.map((s) => ({ name: LABEL[s], type: "bar", barGap: "10%", itemStyle: { color: STRAT_COLOR[s], borderRadius: [4, 4, 0, 0] }, data: hist(st[s].nets) })),
  };
  return (
    <div className="grid gap-3 xl:grid-cols-2">
      <Panel eyebrow="Kennzahlen (Klick → Trades)" title="Long/Short, London/NY, Häufigkeit">
        <table className="w-full text-[12px]" data-testid="p0p1-stats">
          <thead><tr><Th>Kennzahl</Th>{STRATS.map((s) => <Th key={s} right><StratDot s={s} />{s}</Th>)}</tr></thead>
          <tbody>
            {row("Trades", (x) => num(x.n), () => ({}))}
            {row("Netto", (x) => usd(x.net, 0, true))}
            {row("Trefferquote", (x) => pct(x.win, 0, true))}
            {row("Long: Trades / Netto", (x) => `${x.long.n} / ${usd(x.long.net, 0, true)}`, () => ({ eside: "long" }))}
            {row("Short: Trades / Netto", (x) => `${x.short.n} / ${usd(x.short.net, 0, true)}`, () => ({ eside: "short" }))}
            {row("London: Trades / Netto", (x) => `${x.london.n} / ${usd(x.london.net, 0, true)}`, () => ({ esess: "London" }))}
            {row("New York: Trades / Netto", (x) => `${x.ny.n} / ${usd(x.ny.net, 0, true)}`, () => ({ esess: "NewYork" }))}
            {row("Trades je Monat", (x) => num(x.perMonth, 1))}
            {row("Haltedauer Median", (x) => `${num(x.holdMed)} min`)}
            {row("längste Verlustserie", (x) => `${x.worstStreak} Trades`)}
            {row("nicht genommene Signale", (x) => num(x.rejected), () => ({ edec: "skipped" }))}
          </tbody>
        </table>
        <p className="mt-2 text-[11px] text-[var(--fg-faint)]">Kosten sind enthalten: 0,50 USD je Seite und Kontrakt plus {slip} Tick Slippage je Fill.</p>
      </Panel>
      <Panel eyebrow="Verteilung" title={`Netto je Trade (${qty} MNQ)`}><EChart option={distOpt} height={240} ariaLabel="Verteilung Netto je Trade" /></Panel>
      <Panel eyebrow="Beste und schlechteste Trades" title="Klick → Replay" className="xl:col-span-2">
        <div className="grid gap-3 sm:grid-cols-2">
          {STRATS.map((s) => (
            <table key={s} className="w-full text-[12px]"><thead><tr><Th><StratDot s={s} />{s}</Th><Th>Session</Th><Th>Richtung</Th><Th right>Netto</Th></tr></thead>
              <tbody>{[...st[s].best, ...st[s].worst].map((x) => (
                <tr key={x.signalId} className="border-t border-[var(--line)]"><Td><button className="text-[var(--cyan)] hover:underline" onClick={() => open(s, { sig: String(x.signalId) })}>{deDate(x.day)}</button></Td>
                  <Td>{x.session}</Td><Td>{x.side}</Td><Td right mono><Signed v={x.net1}>{usd((x.net1 ?? 0) * qty, 0, true)}</Signed></Td></tr>
              ))}</tbody></table>
          ))}
        </div>
      </Panel>
    </div>
  );
}

// ================================================================ Geld (ALPHA3-MONEY-01)

const LAYERS: { key: string; label: string }[] = [
  { key: "trading", label: "Handelsgewinn" }, { key: "balance", label: "Kontostand" }, { key: "payable", label: "auszahlbar" }, { key: "requested", label: "beantragt" },
  { key: "receivedGross", label: "Eingang brutto" }, { key: "receivedTrader", label: "nach Split" },
];

export function MoneyView({ q, patch }: ViewProps) {
  const a3 = useAsync((s) => alphaApi.alpha3(s), []);
  const key = q.get("ms") ?? "P0-Flex-1T";
  const persp = (["eval", "funded", "fundedFair60"].includes(q.get("mp") ?? "") ? q.get("mp") : "eval")!;
  return (
    <>
      <PageHead title="Funded & Auszahlungen" sub="Was kommt tatsächlich an? Sieben Ebenen getrennt · modellierte Eingänge, keine echten Zahlungen." />
      <Async state={a3} what="Geld">{(d) => {
        const sc: any[] = d.money?.scenarios ?? [];
        const s = sc.find((x) => x.key === key) ?? sc[0];
        if (!s) return <Note tone="warn">ALPHA3-MONEY-01 fehlt.</Note>;
        const p = s[persp];
        const pairKey = (k: string) => (k.startsWith("P0") ? k.replace("P0", "P1") : k.replace("P1", "P0"));
        const other = sc.find((x) => x.key === pairKey(s.key));
        const chartOpt = {
          grid: { left: 56, right: 16, top: 28, bottom: 28 }, legend: { ...legendStyle }, tooltip: { ...CHART.tooltip, trigger: "axis", valueFormatter: (v: number) => usd(v) },
          xAxis: { type: "category", data: p.horizons.map((h: any) => `Tag ${h.h}`), ...axisStyle }, yAxis: { type: "value", ...yNum },
          series: [s, other].filter(Boolean).map((x: any) => {
            const st = x.key.slice(0, 2);
            return { name: `${st} Median nach Split`, type: "bar", itemStyle: { color: STRAT_COLOR[st], borderRadius: [4, 4, 0, 0] },
              data: x[persp].horizons.map((h: any) => (h.observable ? h.receivedTrader?.median ?? 0 : null)) };
          }),
        };
        return (
          <>
            <div className="mb-3 flex flex-wrap gap-2">
              <select aria-label="Szenario" className="h-8 rounded-md border border-[var(--line-2)] bg-[var(--panel)] px-2 text-[12px]" value={s.key} onChange={(e) => patch({ ms: e.target.value })}>
                {sc.map((x) => <option key={x.key} value={x.key}>{x.text}</option>)}
              </select>
              <Seg value={persp} onChange={(v) => patch({ mp: v === "eval" ? null : v })} options={[{ value: "eval", label: "ab Eval-Kauf" }, { value: "funded", label: "ab Funded-Start" }, { value: "fundedFair60", label: "Funded, faire 60 T" }]} />
            </div>
            <div className="mb-3 grid gap-2 sm:grid-cols-2 xl:grid-cols-4">
              <BigNum label="Median je 30-Tage-Block" value={usd(p.blocks30?.received?.median)} tone={(p.blocks30?.received?.median ?? 0) > 0 ? "ok" : "warn"} sub={`ohne Eingang: ${pct(p.blocks30?.zeroShare, 0, true)} der Blöcke`} />
              <BigNum label="Median bis Tag 60" value={usd(p.horizons.find((h: any) => h.h === 60)?.receivedTrader?.median)} sub={`ohne Auszahlung: ${pct(p.horizons.find((h: any) => h.h === 60)?.shareNoPayout, 0, true)}`} />
              <BigNum label="1. Auszahlung (Median)" value={`${num(p.paymentTimes?.[0]?.days?.median)} Tage`} sub={`${p.paymentTimes?.[0]?.accountsWithPayment ?? 0} von ${p.paymentTimes?.[0]?.of ?? 0} Konten`} />
              <BigNum label="Verschiedene Funded-Verläufe" value={num(p.uniqueFundedPaths)} tone="warn" sub={`${p.accounts} überlappende Starts – keine unabhängigen Stichproben`} />
            </div>
            <Panel eyebrow="P0 und P1 im selben Szenariotyp" title="Median nach Split je Horizont" className="mb-3"><EChart option={chartOpt} height={220} ariaLabel="Median-Eingang je Horizont" /></Panel>
            <Panel eyebrow="Sieben Ebenen" title="Median je Stichtag (nicht beobachtbar ≠ 0)">
              <TableWrap>
                <table className="w-full text-[12px]" data-testid="money-layers">
                  <thead><tr><Th>Tag</Th><Th right>beobachtbar</Th>{LAYERS.map((l) => <Th key={l.key} right>{l.label}</Th>)}<Th right>P5 / P95 nach Split</Th><Th right>ohne Auszahlung</Th><Th right>verloren</Th></tr></thead>
                  <tbody>{p.horizons.map((h: any) => (
                    <tr key={h.h} className="border-t border-[var(--line)]"><Td mono>{h.h}</Td><Td right mono>{h.observable || "nicht beobachtbar"}</Td>
                      {LAYERS.map((l) => <Td key={l.key} right mono>{h.observable ? usd(h[l.key]?.median) : "–"}</Td>)}
                      <Td right mono>{h.observable ? `${num(h.receivedTrader?.p5)} / ${num(h.receivedTrader?.p95)}` : "–"}</Td>
                      <Td right mono>{h.observable ? pct(h.shareNoPayout, 0, true) : "–"}</Td><Td right mono>{h.observable ? pct(h.shareLost, 0, true) : "–"}</Td></tr>
                  ))}</tbody>
                </table>
              </TableWrap>
              <p className="mt-2 text-[11px] text-[var(--fg-faint)]">Ebene 7 „Netto nach Kosten“ fehlt: Lucid veröffentlicht die Preise nicht prüfbar. Break-even-Preise stehen in money.json. Details: docs/alpha/ALPHA3_MONEY.md.</p>
            </Panel>
          </>
        );
      }}</Async>
    </>
  );
}

// ================================================================ Forward: P0 | P1 Shadow

export function ShadowCompareView({ q, patch, go }: ViewProps) {
  const sh = useAsync((s) => forwardApi.shadow(s), []);
  const period = (PERIODS.some((p) => p.value === q.get("fp")) ? q.get("fp") : "freeze") as Period;
  return (
    <>
      <PageHead title="Forward Test: P0 | P1" sub="Nur Vorwärtsdaten ab dem Freeze, beide virtuell auf denselben Sessions. Historische Forschung erscheint hier nie."
        right={<Seg value={period} onChange={(v) => patch({ fp: v === "freeze" ? null : v })} options={PERIODS} />} />
      <Async state={sh} what="Shadow">{(v) => <ShadowBody v={v} period={period} go={go} />}</Async>
    </>
  );
}

function ShadowBody({ v, period, go }: { v: ShadowData; period: Period; go: Go }) {
  const today = new Date().toISOString().slice(0, 10);
  const freezeDay = v.config.freezeUtc.slice(0, 10);
  const daysIn = v.accountDays.filter((d) => inPeriod(d, period, today, freezeDay));
  const axis = v.accountDays;
  const opt = {
    grid: { left: 56, right: 16, top: 28, bottom: 28 }, legend: { ...legendStyle, data: v.sides.map((s) => s.label) }, tooltip: { ...CHART.tooltip, trigger: "axis", valueFormatter: (x: number) => usd(x) },
    xAxis: { type: "category", data: axis, ...axisStyle }, yAxis: { type: "value", ...yNum },
    series: v.sides.map((s) => ({ name: s.label, type: "line", showSymbol: true, symbolSize: 8, lineStyle: { width: 2, color: STRAT_COLOR[s.strategy] }, itemStyle: { color: STRAT_COLOR[s.strategy] },
      data: axis.map((d) => s.primary.days.find((x) => x.day === d)?.balance ?? null) })),
  };
  return (
    <>
      <div className="mb-3 grid gap-3 lg:grid-cols-2" data-testid="shadow-sides">
        {v.sides.map((s) => {
          const net = s.primary.days.filter((d) => daysIn.includes(d.day)).reduce((p, c) => p + c.dayPnl, 0);
          return (
            <Panel key={s.strategy} eyebrow={s.strategy === "P1" ? "nur virtuell · keine Orderberechtigung" : "Nachrechnung der Demo-Strategie"} title={<><StratDot s={s.strategy} />{s.label}</>}>
              <div className="grid grid-cols-2 gap-2">
                <BigNum label={`Netto (${PERIODS.find((p) => p.value === period)?.label})`} value={usd(net, 0, true)} tone={net > 0 ? "ok" : net < 0 ? "bad" : "neutral"} />
                <BigNum label="Kontostand" value={usd(s.primary.balance)} sub={s.primary.phase} />
                <BigNum label="Restabstand MLL" value={usd(s.primary.buffer)} />
                <BigNum label="Trades / Signale" value={`${s.taken} / ${s.signals}`} sub={`abgelehnt ${s.rejectedByRules} · Richtung verworfen ${s.droppedByDirection} · entgangen ${usd(s.missedNet, 0, true)}`} />
              </div>
              <p className="mt-2 text-[11px] text-[var(--fg-faint)]">Stress 2 Ticks: {usd(s.stress.netAfterCosts, 0, true)} · Status {s.primary.status}</p>
            </Panel>
          );
        })}
      </div>
      <Panel eyebrow="Gemeinsame Zeitachse" title="Kontostand je Kontotag" className="mb-3">
        {axis.length === 0 ? <Note tone="info">Noch keine Kontotage seit dem Freeze ({deDate(freezeDay)}). Die erste mögliche Session ist London am Montag; danach erscheinen hier beide Kurven auf derselben Achse.</Note>
          : <EChart option={opt} height={220} ariaLabel="Kontostand P0 und P1 vorwärts" />}
      </Panel>
      <Panel eyebrow="Journal" title="Jede Entscheidung (beide Strategien)" className="mb-3">
        {v.signals.length === 0 ? <p className="text-[12px] text-[var(--fg-faint)]">Noch keine Signale nach dem Freeze.</p> : (
          <TableWrap>
            <table className="w-full text-[12px]" data-testid="shadow-journal">
              <thead><tr><Th>Strategie</Th><Th>Tag</Th><Th>Session</Th><Th>Zeit</Th><Th>Richtung</Th><Th>Entscheidung</Th><Th right>Stop (Pkt)</Th><Th right>MAE/MFE (R)</Th><Th right>Netto</Th><Th right>entgangen</Th></tr></thead>
              <tbody>{v.signals.filter((x) => inPeriod(x.day, period, today, freezeDay)).map((x) => (
                <tr key={`${x.strategy}-${x.kind}-${x.id}`} className="border-t border-[var(--line)]"><Td><StratDot s={x.strategy} />{x.strategy}</Td><Td>{deDate(x.day)}</Td><Td>{x.session}</Td><Td mono>{utcTime(x.decidedAt)}</Td>
                  <Td>{x.long ? "Long" : "Short"}</Td><Td>{x.decision}</Td><Td right mono>{num(x.stopPts, 2)}</Td><Td right mono>{x.maeR != null ? `${num(x.maeR, 2)} / ${num(x.mfeR, 2)}` : "–"}</Td>
                  <Td right mono><Signed v={x.net}>{usd(x.net, 0, true)}</Signed></Td><Td right mono>{usd(x.missedNet, 0, true)}</Td></tr>
              ))}</tbody>
            </table>
          </TableWrap>
        )}
      </Panel>
      <Panel eyebrow="Kontrollen und Register" title={`${v.config.id} · Config ${v.configSha256.slice(0, 12)}…`}>
        <ul className="space-y-1 text-[12px]">{v.checks.map((c) => <li key={c.name}><Tag tone={c.ok ? "ok" : "bad"}>{c.ok ? "ok" : "Fehler"}</Tag> {c.name}: {c.actual}</li>)}</ul>
        <ul className="mt-2 list-disc pl-5 text-[11px] text-[var(--fg-faint)]">{v.notes.map((n) => <li key={n}>{n}</li>)}</ul>
        <button className="mt-2 text-[12px] text-[var(--cyan)] hover:underline" onClick={() => go("forward")}>Vorwärts-Datenordner (ALPHA) →</button>
      </Panel>
    </>
  );
}

// ================================================================ Trade Explorer (P0/P1) + Replay

export function ExplorerView({ q, patch }: ViewProps) {
  const v = q.get("ev") === "P1" ? "P1" : "P0";
  const slip = q.get("es") === "2" ? 2 : 1;
  const tr = useAsync((s) => alphaApi.alpha3Trades(v, slip, s), [v, slip]);
  const sig = q.get("sig");
  return (
    <>
      <PageHead title="Trade Explorer" sub={`${HIST} · jede Zahl führt hierher, jeder Trade ins Replay.`} right={
        <div className="flex gap-2">
          <Seg value={v} onChange={(x) => patch({ ev: x === "P0" ? null : x, sig: null })} options={[{ value: "P0", label: "P0" }, { value: "P1", label: "P1" }]} />
          <Seg value={String(slip)} onChange={(x) => patch({ es: x === "1" ? null : x, sig: null })} options={[{ value: "1", label: "1 Tick" }, { value: "2", label: "2 Ticks" }]} />
        </div>} />
      <Async state={tr} what="Trades">{(rows) => {
        const sel = sig ? rows.find((r) => String(r.signalId) === sig) : null;
        const f = rows.filter((r) => (q.get("edec") ? (q.get("edec") === "skipped" ? r.decision !== "taken" : r.decision === q.get("edec")) : r.decision === "taken")
          && (!q.get("em") || r.day.startsWith(q.get("em")!)) && (!q.get("eside") || r.side === q.get("eside")) && (!q.get("esess") || r.session === q.get("esess")));
        const filters = ["em", "eside", "esess", "edec"].filter((k) => q.get(k));
        return (
          <>
            {sel && <TradeReplay key={`${v}-${slip}-${sel.signalId}`} t={sel} onClose={() => patch({ sig: null })} />}
            <Panel eyebrow={`${LABEL[v]} · ${f.length} Zeilen`} title="Trades" right={filters.length > 0 && <button className="text-[12px] text-[var(--cyan)] hover:underline" onClick={() => patch({ em: null, eside: null, esess: null, edec: null })}>Filter löschen ({filters.map((k) => q.get(k)).join(", ")})</button>}>
              <TableWrap>
                <table className="w-full text-[12px]" data-testid="explorer-table">
                  <thead><tr><Th>#</Th><Th>Tag</Th><Th>Session</Th><Th>Typ</Th><Th>Richtung</Th><Th>Entscheidung</Th><Th right>Einstieg</Th><Th right>Stop</Th><Th right>Ziel</Th><Th right>Ausstieg</Th><Th>Grund</Th><Th right>Netto 1 MNQ</Th><Th /></tr></thead>
                  <tbody>{f.map((r) => (
                    <tr key={r.signalId} className={`border-t border-[var(--line)] ${String(r.signalId) === sig ? "bg-[rgba(34,184,240,0.08)]" : ""}`}>
                      <Td mono>{r.signalId}</Td><Td>{deDate(r.day)}</Td><Td>{r.session}</Td><Td>{r.kind}</Td><Td>{r.side}</Td><Td>{r.decision === "taken" ? "genommen" : r.reason ?? r.decision}</Td>
                      <Td right mono>{num(r.entry, 2)}</Td><Td right mono>{num(r.stop, 2)}</Td><Td right mono>{num(r.target, 2)}</Td><Td right mono>{num(r.exit, 2)}</Td><Td>{r.exitReason ?? "–"}</Td>
                      <Td right mono><Signed v={r.net1}>{usd(r.net1, 2, true)}</Signed></Td>
                      <Td>{r.decision === "taken" ? <button data-testid="explorer-replay" className="text-[var(--cyan)] hover:underline" onClick={() => patch({ sig: String(r.signalId) })}>Replay</button> : null}</Td>
                    </tr>
                  ))}</tbody>
                </table>
              </TableWrap>
            </Panel>
          </>
        );
      }}</Async>
    </>
  );
}

function TradeReplay({ t, onClose }: { t: Alpha3Trade; onClose: () => void }) {
  const st = useAsync<Alpha3Session>((s) => alphaApi.alpha3Session(t.day, t.session, s), [t.day, t.session]);
  return (
    <Panel eyebrow={`Replay · ${t.variant} #${t.signalId} · ${deDate(t.day)} ${t.session}`} title={`${t.side === "long" ? "Long" : "Short"} ${t.kind} · ${t.exitReason ?? ""}`} className="mb-3"
      right={<button onClick={onClose} className="text-[12px] text-[var(--fg-dim)] hover:text-[var(--fg)]">Schließen ✕</button>}>
      <Async state={st} what="Session">{(d) => d.exists ? <ReplayBody d={d} t={t} /> : <Note tone="warn">{d.hint}</Note>}</Async>
    </Panel>
  );
}

function ReplayBody({ d, t }: { d: Alpha3Session; t: Alpha3Trade }) {
  const start = useMemo(() => replayStartIndex(d.bars, t.entryUtc), [d.bars, t.entryUtc]);
  const [cursor, setCursor] = useState(start);
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState<number>(1);
  const [tf, setTf] = useState<"1m" | "5m">("1m");
  const timer = useRef<number | null>(null);
  useEffect(() => {
    if (!playing) return;
    timer.current = window.setInterval(() => setCursor((c) => (c >= d.bars.length ? c : c + 1)), 60_000 / speed);   // 1× = Echtzeit (eine 1m-Kerze je Minute)
    return () => { if (timer.current) window.clearInterval(timer.current); };
  }, [playing, speed, d.bars.length]);
  useEffect(() => { if (cursor >= d.bars.length) setPlaying(false); }, [cursor, d.bars.length]);
  const vis = d.bars.slice(0, cursor);
  const marks = visibleMarks(d.bars, cursor, t);
  const bars = tf === "1m" ? vis : to5m(vis);
  const lines: any[] = [];
  if (marks.signal) lines.push({ name: "Signal", xAxis: utcTime(new Date(Date.parse(t.entryUtc!) - 60_000).toISOString()), lineStyle: { color: CHART.dim, type: "dashed" } });
  const priceLines: any[] = [];
  if (marks.entry && t.entry != null) priceLines.push({ name: "Einstieg", yAxis: t.entry, lineStyle: { color: "#eefcf6" } });
  if (marks.entry && t.stop != null) priceLines.push({ name: "Stop", yAxis: t.stop, lineStyle: { color: "#f0566a", type: "dashed" } });
  if (marks.entry && t.target != null) priceLines.push({ name: "Ziel", yAxis: t.target, lineStyle: { color: "#3cf0a0", type: "dashed" } });
  if (marks.exit && t.exit != null) priceLines.push({ name: "Ausstieg", yAxis: t.exit, lineStyle: { color: "#f0c35a" } });
  const opt = {
    grid: [{ left: 64, right: 16, top: 12, height: "62%" }, { left: 64, right: 16, top: "78%", height: "16%" }],
    tooltip: { ...CHART.tooltip, trigger: "axis" },
    xAxis: [{ type: "category", data: bars.map((b) => utcTime(b.t)), ...axisStyle }, { type: "category", gridIndex: 1, data: bars.map((b) => utcTime(b.t)), ...axisStyle, axisLabel: { show: false } }],
    yAxis: [{ type: "value", scale: true, ...yNum }, { type: "value", gridIndex: 1, ...axisStyle, axisLabel: { ...axisStyle.axisLabel, formatter: (v: number) => num(v) } }],
    series: [
      { type: "candlestick", data: bars.map((b) => [b.o, b.c, b.l, b.h]), itemStyle: { color: "#3cf0a0", color0: "#f0566a", borderColor: "#3cf0a0", borderColor0: "#f0566a" },
        markLine: { symbol: "none", label: { color: CHART.dim, fontSize: 10, formatter: "{b}" }, data: [...priceLines, ...lines] } },
      { type: "bar", xAxisIndex: 1, yAxisIndex: 1, name: "Delta", data: bars.map((b) => ({ value: b.delta, itemStyle: { color: b.delta >= 0 ? "#3cf0a0" : "#f0566a" } })) },
    ],
  };
  const last = vis[vis.length - 1];
  return (
    <>
      <div className="mb-2 flex flex-wrap items-center gap-2 text-[12px]">
        <button data-testid="replay-play" onClick={() => setPlaying((p) => !p)} className="h-8 rounded-md border border-[var(--cyan)] px-3 font-semibold text-[var(--cyan)]">{playing ? "Pause" : "Abspielen"}</button>
        <button onClick={() => setCursor((c) => Math.min(d.bars.length, c + 1))} className="h-8 rounded-md border border-[var(--line-2)] px-3">+1 Kerze</button>
        <button onClick={() => { setCursor(start); setPlaying(false); }} className="h-8 rounded-md border border-[var(--line-2)] px-3">Zum Start (vor dem Signal)</button>
        <select aria-label="Geschwindigkeit" value={speed} onChange={(e) => setSpeed(Number(e.target.value))} className="h-8 rounded-md border border-[var(--line-2)] bg-[var(--panel)] px-2">
          {REPLAY_SPEEDS.map((s) => <option key={s} value={s}>{num(s, 2)}×</option>)}
        </select>
        <Seg value={tf} onChange={(x) => setTf(x as "1m" | "5m")} options={[{ value: "1m", label: "1m" }, { value: "5m", label: "5m" }]} />
        <span className="ml-auto font-mono text-[var(--fg-dim)]" data-testid="replay-clock">{last ? `${utcTime(last.t)} UTC · Kerze ${cursor}/${d.bars.length}` : "–"} · {playing ? `läuft ${num(speed, 2)}×` : "pausiert"}</span>
      </div>
      <div className="grid gap-3 xl:grid-cols-[1fr_220px]">
        <EChart option={opt} height={380} ariaLabel="Trade-Replay 1m mit Delta" />
        <Footprint bar={last} />
      </div>
      <div className="mt-2 grid gap-2 text-[11px] text-[var(--fg-faint)] sm:grid-cols-2">
        <p>Linien erscheinen erst ab ihrem Zeitpunkt: Signal nach Schluss der Signalkerze, Einstieg/Stop/Ziel ab dem Fill, Ausstieg nach der Ausstiegskerze. Keine Zukunftsinformation.</p>
        <p><b>4RxV: nicht verfügbar</b> – für die Forschungshistorie gibt es keine echten Ticks, nur Bid/Ask je Preis und Minute. Quelle: {d.source}. POI (V1-Level) ist im Ergebnis nicht gespeichert und wird nicht erfunden.</p>
      </div>
    </>
  );
}

function Footprint({ bar }: { bar: Alpha3Session["bars"][number] | undefined }) {
  if (!bar) return <div className="panel p-2 text-[11px] text-[var(--fg-faint)]">Footprint: noch keine Kerze sichtbar</div>;
  const lv = [...bar.lv].sort((a, b) => b[0] - a[0]);
  const max = Math.max(1, ...lv.map((x) => Math.max(x[1], x[2])));
  return (
    <div className="panel max-h-[380px] overflow-auto p-2" data-testid="replay-footprint">
      <p className="eyebrow mb-1">Footprint {utcTime(bar.t)} · Bid × Ask</p>
      <table className="w-full font-mono text-[10.5px]"><tbody>{lv.map((x) => (
        <tr key={x[0]}><td className="pr-1 text-right" style={{ background: `rgba(240,86,106,${(x[1] / max) * 0.5})` }}>{x[1]}</td>
          <td className="px-1 text-center text-[var(--fg-dim)]">{num(x[0], 2)}</td>
          <td className="pl-1" style={{ background: `rgba(60,240,160,${(x[2] / max) * 0.5})` }}>{x[2]}</td></tr>
      ))}</tbody></table>
      <p className="mt-1 text-[10px] text-[var(--fg-faint)]">Delta {num(bar.delta)} · Volumen {num(bar.v)}</p>
    </div>
  );
}

// ================================================================ Research Lab: ALPHA III Prüfungen

export function Lab3View({ go }: ViewProps) {
  const a3 = useAsync((s) => alphaApi.alpha3(s), []);
  return (
    <>
      <PageHead title="ALPHA III Prüfungen" sub="Kreuzvalidierung, Robustheit über den ganzen Suchraum, neue Mechanismen, Machine Learning." />
      <Async state={a3} what="ALPHA III">{(d) => {
        const x = d.xval; const s = d.stats; const rob = (id: string) => d.robustness.find((r) => r.id === id);
        const stresses = ["base", "drop_0625", "drop_0715", "drop_0731", "drop_1020", "drop_1113", "drop_three", "drop_all5"];
        return (
          <div className="grid gap-3 xl:grid-cols-2">
            <Panel eyebrow="Claude gegen Codex" title="Klassenmatrix">
              <table className="w-full text-[12px]" data-testid="lab-xval"><thead><tr><Th>Vergleich</Th><Th right>identisch</Th><Th right>andere Definition</Th><Th right>Fehler</Th><Th right>nicht vergleichbar</Th></tr></thead>
                <tbody>{["decisions", "accounts", "funded_same_starts", "extra_july"].map((k) => (
                  <tr key={k} className="border-t border-[var(--line)]"><Td>{k}</Td><Td right mono>{num(x?.[k]?.classes?.IDENTISCH ?? 0)}</Td><Td right mono>{num(x?.[k]?.classes?.["ANDERE DEFINITION"] ?? 0)}</Td>
                    <Td right mono>{num(x?.[k]?.classes?.IMPLEMENTIERUNGSFEHLER ?? 0)}</Td><Td right mono>{num(x?.[k]?.classes?.["NICHT VERGLEICHBAR"] ?? 0)}</Td></tr>
                ))}</tbody></table>
            </Panel>
            <Panel eyebrow="Suchraum" title="Mehrfachtests">
              <table className="w-full text-[12px]"><tbody>
                <tr><Td>Hansen SPA, 15 406 Versuche</Td><Td right mono>p = {pval(s?.family_A_all_trials_vs_zero?.p_hansen_spa)}</Td></tr>
                <tr className="border-t border-[var(--line)]"><Td>White RC</Td><Td right mono>p = {pval(s?.family_A_all_trials_vs_zero?.p_white_rc)}</Td></tr>
                <tr className="border-t border-[var(--line)]"><Td>P1–P5 gegen P0 (SPA)</Td><Td right mono>p = {pval(s?.family_B_vs_P0?.["1"]?.p_hansen_spa)}</Td></tr>
                <tr className="border-t border-[var(--line)]"><Td>DSR P0 / P1</Td><Td right mono>{num(s?.dsr?.P0_1?.dsr, 2)} / {num(s?.dsr?.P1_1?.dsr, 2)}</Td></tr>
                <tr className="border-t border-[var(--line)]"><Td>PBO ganzer Suchraum / P0–P5</Td><Td right mono>{num(s?.pbo_all_trials?.pbo, 2)} / {num(s?.pbo_family_P0_P5_2T?.pbo, 2)}</Td></tr>
                <tr className="border-t border-[var(--line)]"><Td>Walk-forward / immer P0 / immer P1</Td><Td right mono>{usd(s?.walk_forward?.[0]?.wf_total)} / {usd(s?.walk_forward?.[0]?.always_p0)} / {usd(s?.walk_forward?.[0]?.always_p1)}</Td></tr>
              </tbody></table>
            </Panel>
            <Panel eyebrow="Schlüsseltage (volle Neusimulation)" title="Bestehen bis Tag 60 von 129 (1 Tick)">
              <table className="w-full text-[12px]" data-testid="lab-stress"><thead><tr><Th>Stress</Th><Th right><StratDot s="P0" />P0</Th><Th right><StratDot s="P1" />P1</Th><Th right>verloren P0 / P1</Th></tr></thead>
                <tbody>{stresses.map((k) => (
                  <tr key={k} className="border-t border-[var(--line)]"><Td>{k}</Td><Td right mono>{rob(`P0|1|${k}|ref`)?.fair_pass60}</Td><Td right mono>{rob(`P1|1|${k}|ref`)?.fair_pass60}</Td>
                    <Td right mono>{rob(`P0|1|${k}|ref`)?.fair_lost60} / {rob(`P1|1|${k}|ref`)?.fair_lost60}</Td></tr>
                ))}</tbody></table>
            </Panel>
            <Panel eyebrow="Ausführung" title="Verzögerung, Slippage, Gebühren (1 Tick)">
              <table className="w-full text-[12px]"><thead><tr><Th>Stress</Th><Th right>P0 Bestehen / verloren</Th><Th right>P1 Bestehen / verloren</Th></tr></thead>
                <tbody>{[["base|ref", "Basis", 1], ["base|delay1", "+1 min", 1], ["base|delay2", "+2 min", 1], ["base|delay3", "+3 min", 1], ["base|slip0", "0 Ticks", 0], ["base|slip4", "4 Ticks", 4], ["base|fee1.50", "Gebühr 1,50", 1]].map(([k, l, sl]) => (
                  <tr key={String(k)} className="border-t border-[var(--line)]"><Td>{l}</Td>
                    <Td right mono>{rob(`P0|${sl}|${k}`)?.fair_pass60} / {rob(`P0|${sl}|${k}`)?.fair_lost60}</Td><Td right mono>{rob(`P1|${sl}|${k}`)?.fair_pass60} / {rob(`P1|${sl}|${k}`)?.fair_lost60}</Td></tr>
                ))}</tbody></table>
            </Panel>
            <Panel eyebrow="Neue Mechanismen (vorab registriert)" title="K1–K5">
              <table className="w-full text-[12px]" data-testid="lab-mech"><thead><tr><Th>Test</Th><Th right>t</Th><Th right>p Holm</Th><Th>Urteil</Th></tr></thead>
                <tbody>{Object.entries(d.mech?.tests ?? {}).map(([k, m]: [string, any]) => (
                  <tr key={k} className="border-t border-[var(--line)]"><Td>{k} · {m.stat}</Td><Td right mono>{num(m.t, 2)}</Td><Td right mono>{pval(m.p_holm)}</Td><Td><Tag tone={m.verdict === "verworfen" ? "bad" : "ok"}>{m.verdict}</Tag></Td></tr>
                ))}</tbody></table>
            </Panel>
            <Panel eyebrow="Machine Learning (Meta-Labeling P0)" title={`${d.ml?.trades ?? "–"} Trades · ${num(d.ml?.data_need?.events_per_feature, 1)} Fälle je Merkmal`}>
              <table className="w-full text-[12px]"><thead><tr><Th>Modell</Th><Th right>AUC</Th><Th right>genommen</Th><Th right>Differenz Netto</Th></tr></thead>
                <tbody>{Object.entries(d.ml?.models ?? {}).map(([k, m]: [string, any]) => (
                  <tr key={k} className="border-t border-[var(--line)]"><Td>{k}</Td><Td right mono>{num(m.auc, 2)}</Td><Td right mono>{m.taken}/{m.test_trades}</Td><Td right mono><Signed v={m.diff_usd_1c}>{usd(m.diff_usd_1c, 0, true)}</Signed></Td></tr>
                ))}</tbody></table>
              <button className="mt-2 text-[12px] text-[var(--cyan)] hover:underline" onClick={() => go("research")}>Frühere Studien →</button>
            </Panel>
          </div>
        );
      }}</Async>
    </>
  );
}

// ================================================================ Datenqualität: Tickdaten

export function Data3View() {
  const a3 = useAsync((s) => alphaApi.alpha3(s), []);
  return (
    <>
      <PageHead title="Tickdaten" sub="Welche Tage sind echt, welche generiert, welche vollständig? Quelle: Inventur ALPHA III (nur lesend)." />
      <Async state={a3} what="Inventur">{(d) => {
        const inv = d.inventory;
        if (inv.length === 0) return <Note tone="warn">data_inventory.csv fehlt (alpha3/data_inventory.csv im Forschungsordner).</Note>;
        const gen = inv.filter((r) => String(r.source).startsWith("GENERIERT"));
        const real = inv.filter((r) => String(r.source).startsWith("ECHT"));
        const complete = inv.filter((r) => String(r.complete_session).startsWith("ja"));
        const reserved = inv.filter((r) => /RESERVIERT/.test(String(r.note)));
        return (
          <>
            <div className="mb-3 grid gap-2 sm:grid-cols-2 xl:grid-cols-4">
              <BigNum label="generierte Sessions" value={num(gen.length)} tone="warn" sub="Reihenfolge in der Minute erfunden – kein 4RxV" />
              <BigNum label="echte Tick-Zeilen" value={num(real.length)} sub="Bridge/Recorder, Teilfenster" />
              <BigNum label="vollständige CME-Tage" value={num(complete.length)} tone={complete.length ? "ok" : "bad"} sub="inkl. Overnight" />
              <BigNum label="reserviert ab Freeze" value={num(reserved.length)} sub="nie für Optimierung" />
            </div>
            <Panel eyebrow="Inventur" title={`${inv.length} Zeilen`}>
              <TableWrap>
                <table className="w-full text-[12px]" data-testid="data3-table">
                  <thead><tr><Th>Tag</Th><Th>Kontrakt</Th><Th>Quelle</Th><Th right>Ticks</Th><Th>fehlende Stunden</Th><Th>vollständig</Th><Th>4RxV</Th><Th>Absorption</Th><Th>HVN</Th></tr></thead>
                  <tbody>{inv.map((r, i) => (
                    <tr key={i} className="border-t border-[var(--line)]"><Td mono>{String(r.day)}</Td><Td>{String(r.contract)}</Td><Td>{String(r.source)}</Td><Td right mono>{num(Number(r.ticks))}</Td>
                      <Td>{String(r.missing_hours)}</Td><Td>{String(r.complete_session)}</Td><Td>{String(r.ok_4rxv)}</Td><Td>{String(r.ok_absorption)}</Td><Td>{String(r.ok_hvn)}</Td></tr>
                  ))}</tbody>
                </table>
              </TableWrap>
            </Panel>
          </>
        );
      }}</Async>
    </>
  );
}

