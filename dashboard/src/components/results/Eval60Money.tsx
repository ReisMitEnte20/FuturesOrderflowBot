// Geld-Prognose im Eval60-Bericht (docs/LUCID_MONEY_REGISTER.md): EIN LucidFlex-50K-Konto je Start, Eval → Funded → Auszahlungen.
// Zwei Schalter (Perspektive, Stichtag), drei große Zahlen, Tabelle A/B, 1.400-USD-Prüfung, Beispiele, Empfindlichkeit, Vorwärtstest.
// Klick auf eine Zahl → Startdaten → Kontoverlauf. Alle Zahlungseingänge sind MODELLIERT. Nur Anzeige – keine Orders, keine Kontoverbindung.
import { useEffect, useMemo, useState } from "react";
import { cn } from "@/lib/utils";
import {
  moneyApi, moneyKey, accsOf, aggregate, personal, rowHeadline, usd, deDate, series, moneyStory, monthsOf, fixedFundedH, MIN_ROBUST, HORIZONS,
  type MoneyRun, type MoneyAccountView, type Persp, type Agg, type MoneyAcc,
} from "@/lib/moneyApi";
import { Card, Chip, Seg, Table } from "./LucidFlexReport";

export interface MoneyState {
  id: string | null; p: Persp; h: number; m: string; s: number; v: "base" | "stress"; set: "alle" | "fest"; price: number | null; paid: boolean; cell: string | null; acc: string | null;
}
type On = (x: Partial<MoneyState>) => void;

const CELLS: Record<string, { label: string; pick: (a: Agg) => string[] }> = {
  known: { label: "auswertbare Starts", pick: (a) => a.known_ },
  eval: { label: "noch Eval", pick: (a) => a.evalRunning },
  fnp: { label: "Funded ohne Auszahlung", pick: (a) => a.fundedNoPay },
  paid: { label: "mindestens eine Auszahlung", pick: (a) => a.paid },
  lost: { label: "endgültig verloren", pick: (a) => a.lost },
  zero: { label: "ohne Zahlung bis Stichtag", pick: (a) => a.noPayment },
  nodata: { label: "Daten fehlen (ausgeschlossen)", pick: (a) => a.excluded },
  pending: { label: "beantragt, am Stichtag noch nicht angekommen", pick: (a) => a.pending },
  top: { label: "Konten, die den Mittelwert heben", pick: (a) => a.top.map((t) => t.start) },
};

function Num({ n, onClick, testid, active }: { n: number; onClick: () => void; testid: string; active?: boolean }) {
  if (n === 0) return <span className="mono text-[var(--fg-dim)]" data-testid={testid}>0</span>;
  return <button onClick={onClick} data-testid={testid} className={cn("mono rounded px-1 underline decoration-dotted underline-offset-2 hover:text-[var(--key)]", active && "bg-[var(--panel-3)] text-[var(--key)]")}>{n}</button>;
}

function Big({ label, value, sub, onClick, testid }: { label: string; value: string; sub?: React.ReactNode; onClick?: () => void; testid: string }) {
  const body = <><div className="text-[12px] text-[var(--fg-dim)]">{label}</div><div className="mono mt-1 text-[26px] font-semibold leading-tight text-[var(--fg)]">{value}</div>{sub && <div className="mt-1 text-[12px] text-[var(--fg-dim)]">{sub}</div>}</>;
  return onClick
    ? <button onClick={onClick} data-testid={testid} className="rounded-lg border border-[var(--line-2)] bg-[var(--panel-2)] p-3 text-left hover:border-[var(--key)]">{body}</button>
    : <div data-testid={testid} className="rounded-lg border border-[var(--line-2)] bg-[var(--panel-2)] p-3">{body}</div>;
}

export function MoneyForecast({ e60RunId, state, onState }: { e60RunId: string; state: MoneyState; onState: On }) {
  const [run, setRun] = useState<MoneyRun | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [none, setNone] = useState(false);
  useEffect(() => {
    const ac = new AbortController();
    (async () => {
      let id = state.id;
      if (!id) {
        const hit = (await moneyApi.runs(ac.signal)).find((r) => r.sourceRun === e60RunId);
        if (!hit) { setNone(true); return; }
        id = hit.runId;
      }
      setRun(await moneyApi.run(id, ac.signal));
    })().catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); });
    return () => ac.abort();
  }, [state.id, e60RunId]);
  if (err) return <p role="alert" className="text-[var(--red)]">{err}</p>;
  if (none) return null;
  if (!run) return <p className="text-[12px] text-[var(--fg-dim)]">Lade Geld-Prognose …</p>;
  return <MoneyBody run={run} st={state} on={onState} />;
}

function MoneyBody({ run, st, on }: { run: MoneyRun; st: MoneyState; on: On }) {
  const cf = run.config;
  const model = st.m === cf.compare ? cf.compare : cf.primary;
  const key = moneyKey(model, st.s, st.v);
  const accs = useMemo(() => accsOf(run, key, st.p, st.set), [run, key, st.p, st.set]);
  const rows = useMemo(() => HORIZONS.map((h) => aggregate(accs, st.p, h)), [accs, st.p]);
  const cur = rows.find((r) => r.h === st.h) ?? rows[1];
  const price = st.paid || st.p === "funded" ? null : st.price;
  const pers = personal(cur.median, price);
  const meanPers = personal(cur.mean, price);
  const robust = cur.known >= MIN_ROBUST;
  const [ch, cc] = (st.cell ?? "").split(":");
  const picked = st.cell ? rows.find((r) => String(r.h) === ch) : undefined;
  const pickedStarts = picked && CELLS[cc] ? CELLS[cc].pick(picked) : [];
  const amountOf = (s: string) => { const a = accs.find((x) => x.start === s); const c = a ? (st.p === "eval" ? a.fromEval[ch] : a.fromFunded?.[ch]) : null; return c?.known ? c.received : null; };
  const models = [cf.primary, cf.compare];
  const label = (m: string) => (m === "B-R0" ? "B/R0 · NY-POC + Eröffnungs-Pullback · 3 MNQ fest" : "A/R0 · NY-POC · 3 MNQ fest");
  const fixedH = st.p === "eval" ? 120 : fixedFundedH(run, key);
  const link = (s: string) => on({ acc: s });
  return (
    <section className="space-y-3 rounded-xl border border-[var(--key)]/40 p-3" data-testid="mny">
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-[16px] font-semibold text-[var(--fg)]" data-testid="mny-title">Geld-Prognose · ein LucidFlex-50K-Konto</h2>
        <Chip>{run.runId}</Chip><Chip tone="gold">alle Zahlungen modelliert · Rückschau 2026 · keine Erfolgswahrscheinlichkeit</Chip>
      </div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2" data-testid="mny-keybar">
        <Seg label="" value={st.p} onChange={(v) => on({ p: v, cell: null })} testid="mny-p" opts={[{ key: "eval", label: "Ich starte mit der Eval" }, { key: "funded", label: "Ich bin schon Funded" }]} />
        <Seg label="" value={st.h} onChange={(v) => on({ h: v, cell: null })} testid="mny-h" opts={HORIZONS.map((h) => ({ key: h, label: `${h} Tage` }))} />
      </div>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 text-[12px]">
        <Seg label="Strategie" value={model} onChange={(v) => on({ m: v, cell: null, acc: null })} testid="mny-m" opts={models.map((m) => ({ key: m, label: m === cf.primary ? "B/R0 (Haupt)" : "A/R0 (Vergleich)" }))} />
        <Seg label="Slippage" value={st.s} onChange={(v) => on({ s: v, cell: null, acc: null })} testid="mny-s" opts={cf.slipTicks.map((s) => ({ key: s, label: `${s} Tick${s > 1 ? "s" : ""}` }))} />
        <Seg label="Markttage" value={st.v} onChange={(v) => on({ v, cell: null, acc: null })} testid="mny-v" opts={[{ key: "base", label: "alle" }, { key: "stress", label: `Stress: ohne ${cf.stressDays.map((d) => d.slice(8, 10) + "." + d.slice(5, 7) + ".").join(", ")}` }]} />
        <Seg label="Starts" value={st.set} onChange={(v) => on({ set: v, cell: null })} testid="mny-set" opts={[{ key: "alle", label: "alle beobachtbaren" }, { key: "fest", label: `feste Menge (bis Tag ${fixedH} beobachtbar)` }]} />
        {st.p === "eval" && <label className="flex items-center gap-1.5">
          <span className="text-[11px] text-[var(--fg-faint)]">Kaufpreis Eval (USD)</span>
          <input type="number" min={0} step={1} value={st.price ?? ""} placeholder="unbekannt" data-testid="mny-price" onChange={(e) => on({ price: e.target.value === "" ? null : Math.max(0, Number(e.target.value)) })}
            className="mono w-24 rounded border border-[var(--line-2)] bg-[var(--panel-2)] px-1.5 py-0.5 text-[var(--fg)]" />
          <Seg label="" value={st.paid ? "ja" : "nein"} onChange={(v) => on({ paid: v === "ja" })} testid="mny-paid" opts={[{ key: "nein", label: "Gesamtergebnis inkl. Kaufpreis" }, { key: "ja", label: "schon bezahlt: ab heute zufließend" }]} />
        </label>}
      </div>
      <p className="text-[12px] text-[var(--fg-dim)]" data-testid="mny-model">{label(model)} · {st.s} Tick{st.s > 1 ? "s" : ""} je Fill · {st.v === "stress" ? "Stresstest ohne die drei entscheidenden Markttage (Eval und Funded neu gerechnet)" : "alle Markttage"} ·{" "}
        {st.p === "eval" ? `ab Eval-Start, ${run.starts} Starts ${deDate(run.firstDay)}–${deDate(run.lastDay)}` : "bedingt: nur Konten, die Funded wurden, gezählt ab dem ersten Funded-Handelstag – keine Erwartung für einen Eval-Kauf heute"}</p>

      <div className="grid gap-2 md:grid-cols-3" data-testid="mny-big">
        <Big testid="mny-big-median" label="Bis dahin bei dir angekommen – modellierter Median" value={robust ? usd(cur.median) : "nicht belastbar"}
          sub={<>Tag {st.h} · {cur.known} beobachtbare Starts · Mittelwert {usd(cur.mean)} · mittlere 50 % {usd(cur.p25)} bis {usd(cur.p75)}</>}
          onClick={() => on({ cell: `${st.h}:${cur.median === 0 ? "top" : "known"}` })} />
        <Big testid="mny-big-zero" label={`Noch keine Auszahlung – ${cur.noPayment.length} von ${cur.known} beobachtbaren Starts`} value={cur.known ? `${Math.round((100 * cur.noPayment.length) / cur.known)} %` : "–"}
          sub={<>{cur.excluded.length} Starts ohne Daten bis Tag {st.h} ausgeschlossen (nicht als 0 gezählt){cur.pending.length > 0 && <> · {cur.pending.length} beantragt, aber noch nicht angekommen</>}</>}
          onClick={() => on({ cell: `${st.h}:zero` })} />
        <Big testid="mny-big-net" label="Persönlicher Cashflow nach Gebühren" value={!robust ? "nicht belastbar" : pers.gesamt != null ? usd(pers.gesamt) : st.p === "funded" || st.paid ? usd(pers.ab) : `${usd(pers.ab)} − Preis`}
          sub={st.p === "funded" ? "Eval-Kaufpreis schon bezahlt (versunken); keine Aktivierungs-, laufenden oder Auszahlungsgebühren belegt" : st.paid ? "Kaufpreis schon bezahlt: ab heute noch zufließend (Median)"
            : price == null ? <>Median {pers.formula}. Kaufpreis ist auf den offiziellen Seiten nicht genannt – oben eintragen. Mittelwert {meanPers.formula}.</> : <>Median {pers.formula}; Mittelwert {usd(meanPers.gesamt!)}</>} />
      </div>

      {st.cell && picked && CELLS[cc] && (
        <Card title={`Tag ${ch} · ${CELLS[cc].label}: ${pickedStarts.length} Starts`} right={<button onClick={() => on({ cell: null })} className="text-[12px] text-[var(--key)]">schließen</button>} testid="mny-starts">
          <div className="flex flex-wrap gap-1">
            {pickedStarts.length === 0 && <span className="text-[12px] text-[var(--fg-dim)]">keine</span>}
            {pickedStarts.map((s) => { const v = amountOf(s); return (
              <button key={s} onClick={() => link(s)} data-testid={`mny-start-${s}`} className={cn("mono rounded border px-1.5 py-0.5 text-[11.5px]", st.acc === s ? "border-[var(--key)] text-[var(--key)]" : "border-[var(--line-2)] text-[var(--fg)]")}>
                {deDate(s)}{v != null && v > 0 ? ` · ${usd(v)}` : ""}</button>); })}
          </div>
        </Card>
      )}

      {st.acc && <MoneyAccount runId={run.runId} k={key} start={st.acc} h={st.h} p={st.p} price={st.p === "eval" && !st.paid ? st.price : null} onClose={() => on({ acc: null })} />}

      <Card title={st.p === "eval" ? `Tabelle A · Ich starte heute mit einer Eval · ${rowHeadline(cur, st.h)}` : `Tabelle B · Ich bin bereits Funded (bedingt) · ${rowHeadline(cur, st.h)}`} testid="mny-table">
        {cur.median === 0 && cur.top.length > 0 && <p className="mb-1 text-[12px] text-[var(--fg)]" data-testid="mny-top">Diese {cur.top.length} Konten heben den Mittelwert (zusammen {Math.round(cur.topShare * 100)} % der Summe):{" "}
          {cur.top.map((t, i) => <span key={t.start}>{i > 0 && ", "}<button className="mono text-[var(--key)] underline" onClick={() => link(t.start)}>{deDate(t.start)} {usd(t.received)}</button></span>)}</p>}
        <Table testid="mny-rows" hi={HORIZONS.indexOf(st.h as 30)}
          head={st.p === "eval"
            ? ["Stichtag", "auswertbare Starts", "noch Eval", "Funded ohne Auszahlung", "mind. eine Auszahlung", "endgültig verloren", "ohne Zahlung bis Stichtag", "Daten fehlen", "Median ausgezahlt", "mittlere 50 %", "Ø Netto-Cashflow"]
            : ["ab Funded-Start", "auswertbare Konten", "Funded ohne Auszahlung", "mind. eine Auszahlung", "endgültig verloren", "ohne Zahlung", "Daten fehlen", "Median ausgezahlt", "mittlere 50 %", "Ø 1. / 2. / weitere", "Median Tage bis 1. Antrag / Eingang", "verschiedene Funded-Starttage"]}
          rows={rows.map((r) => {
            const c = (k: string, n: number) => <Num n={n} testid={`mny-c-${r.h}-${k}`} active={st.cell === `${r.h}:${k}`} onClick={() => on({ cell: `${r.h}:${k}` })} />;
            const weak = r.known < MIN_ROBUST;
            const med = weak ? <span className="text-[var(--gold)]">nicht belastbar ({r.known})</span> : usd(r.median);
            const iqr = weak ? "–" : `${usd(r.p25)} – ${usd(r.p75)}`;
            const fr = run.rows.find((x) => x.key === key && x.perspective === "funded" && x.set === "alle" && x.h === r.h);
            return st.p === "eval"
              ? [`Tag ${r.h}`, c("known", r.known), c("eval", r.evalRunning.length), c("fnp", r.fundedNoPay.length), c("paid", r.paid.length), c("lost", r.lost.length), c("zero", r.noPayment.length), c("nodata", r.excluded.length), med, iqr,
                  weak ? "–" : st.paid ? usd(r.mean) : st.price != null ? usd(r.mean - st.price) : `${usd(r.mean)} − Preis`]
              : [`Tag ${r.h}`, c("known", r.known), c("fnp", r.fundedNoPay.length), c("paid", r.paid.length), c("lost", r.lost.length), c("zero", r.noPayment.length), c("nodata", r.excluded.length), med, iqr,
                  weak ? "–" : `${usd(r.meanFirst)} / ${usd(r.meanSecond)} / ${usd(r.meanFurther)}`,
                  st.set === "alle" && fr?.medianDaysToFirstRequest != null ? `${fr.medianDaysToFirstRequest} / ${fr.medianDaysToFirstReceipt} Tage (${fr.withFirst} Konten)` : "–", r.known ? r.distinctFunded : "–"];
          })} />
        <p className="mt-1 text-[11.5px] text-[var(--fg-dim)]">Gezählt wird, was bis zum Stichtag bei dir angekommen ist (Antrag + {cf.receiptBusinessDays} Werktage, Split 90 %). Beobachtete Konten ohne Zahlung = 0; fehlende Zukunft = ausgeschlossen, nicht 0; früher Verlust = bekanntes Ergebnis. Die Zeilen überlappen (Tag 120 enthält Tag 60) – nicht addieren.
          {st.set === "alle" ? " Die Startmenge schrumpft mit dem Stichtag; „feste Menge“ zeigt dieselben Konten in jeder Zeile." : ` Feste Menge: nur Starts, die bis Tag ${fixedH} beobachtbar sind.`}</p>
      </Card>

      <Target run={run} k={key} p={st.p} price={st.p === "eval" && !st.paid ? st.price : null} onPick={link} />

      <div className="grid gap-3 xl:grid-cols-2">
        <Card title="Drei Beispielkonten · Regel: nächstliegend an P25 / Median / P75 der bis Tag 90 angekommenen Summe (B/R0, 1 Tick, ab Eval-Start)" testid="mny-examples">
          <Table head={["", "Start", "bestanden", "1. mögliche Auszahlung", "Zahlungen an dich", "Gebühren", "Netto", "Ende", ""]}
            rows={run.examples.map((e) => {
              const tot = e.acc.payouts.reduce((s, p) => s + p.trader, 0);
              return [e.role + ` (${usd(e.quantile)})`, deDate(e.acc.start), deDate(e.acc.passDay), e.firstRequest ? `${deDate(e.firstRequest)} → ${deDate(e.firstReceipt)}` : "–",
                e.acc.payouts.length ? e.acc.payouts.map((p) => usd(p.trader)).join(" + ") + ` = ${usd(Math.round(tot * 100) / 100)}` : "0 USD",
                st.price != null ? `Eval ${usd(st.price)}` : "Eval-Preis (unbekannt)", st.price != null ? usd(Math.round((tot - st.price) * 100) / 100) : `${usd(Math.round(tot * 100) / 100)} − Preis`, e.acc.endState,
                <button key="l" className="text-[var(--key)] underline" data-testid={`mny-ex-${e.role}`} onClick={() => on({ m: cf.primary, s: 1, v: "base", p: "eval", acc: e.acc.start })}>Kontopfad</button>];
            })} />
          {(() => { const a90 = aggregate(run.accounts[moneyKey(cf.primary, 1, "base")] ?? [], "eval", 90); const z = new Set(a90.noPayment); return (
            <p className="mt-1 text-[11.5px] text-[var(--fg-dim)]" data-testid="mny-ex-note">Bis Tag 90 ist der Median 0 USD: „schwach“ und „typisch“ sind Konten ohne Zahlung (früheste Starts; ein schon gezeigtes Konto wird übersprungen).
              Die {a90.noPayment.length} Nullkonten an Tag 90 sind {a90.evalRunning.filter((x) => z.has(x)).length}× noch in der Eval und {a90.fundedNoPay.filter((x) => z.has(x)).length}× Funded ohne Zahlung. Ob ein gezeigtes Konto knapp über der Verlustgrenze festhängt und welche Zahlungen nach Tag 90 kamen, zeigt der Kontopfad.</p>); })()}
        </Card>
        <Sensitivity run={run} model={model} />
      </div>

      <Forward run={run} />
      <Rules run={run} />
    </section>
  );
}

function Target({ run, k, p, price, onPick }: { run: MoneyRun; k: string; p: Persp; price: number | null; onPick: (s: string) => void }) {
  const cf = run.config;
  const ms = monthsOf(run, k, p);
  const ca = run.consecAny.find((x) => x.key === k && x.perspective === p);
  const cs = run.consec.filter((x) => x.key === k && x.perspective === p);
  return (
    <Card title={`${usd(cf.target)} im Monat? · ${p === "eval" ? "ab Eval-Start" : "ab Funded-Start"} · nicht überlappende 30-Tage-Blöcke, Nullmonate zählen mit`} testid="mny-target">
      <Table testid="mny-months" head={["Block", "beobachtbar", "(a) Ø Handels-PnL", "(b) Ø entnehmbar (beantragt)", "(c) Ø an dich nach Split", "(d) Ø netto nach Gebühren", `≥ ${usd(cf.target)} bei dir (c)`, `≥ ${usd(cf.target)} Handels-PnL (a)`, "mit irgendeiner Zahlung"]}
        rows={ms.map((m) => {
          const weak = m.known < MIN_ROBUST;
          const net = p === "eval" && m.k === 1 ? (price != null ? usd(Math.round((m.avgReceived - price) * 100) / 100) : `${usd(m.avgReceived)} − Preis`) : usd(m.avgReceived);
          return [`Tag ${(m.k - 1) * cf.segmentDays + 1}–${m.k * cf.segmentDays}`, weak ? <span key="w" className="text-[var(--gold)]">{m.known} · nicht belastbar</span> : m.known,
            weak ? "–" : usd(m.avgPnl), weak ? "–" : usd(m.avgRequested), weak ? "–" : usd(m.avgReceived), weak ? "–" : net,
            weak ? "–" : `${m.hit} von ${m.known}`, weak ? "–" : `${m.hitPnl} von ${m.known}`, weak ? "–" : `${m.withAny} von ${m.known}`];
        })} />
      <p className="mt-1.5 text-[13px] text-[var(--fg)]" data-testid="mny-consec">Zwei aufeinanderfolgende Blöcke mit mindestens {usd(cf.target)} bei dir: <b className="mono">{ca?.hit ?? 0} von {ca?.known ?? 0}</b> beobachtbaren Konten
        {cs.length > 0 && <span className="text-[var(--fg-dim)]"> ({cs.map((c) => `Block ${c.k}+${c.k + 1}: ${c.hit} von ${c.known}`).join(" · ")})</span>}
        {ca && ca.starts.length > 0 && <> – {ca.starts.map((s) => <button key={s} className="mono mx-0.5 text-[var(--key)] underline" onClick={() => onPick(s)}>{deDate(s)}</button>)}</>}.</p>
      <p className="mt-1 text-[11.5px] text-[var(--fg-dim)]">(d) zieht den Eval-Kaufpreis einmal im ersten Block ab (ab Eval-Start); Aktivierungs-, laufende und Auszahlungsgebühren sind nicht belegt und mit 0 angesetzt. Handelsgebühren stecken schon in (a).</p>
    </Card>
  );
}

function Sensitivity({ run, model }: { run: MoneyRun; model: string }) {
  const cf = run.config;
  const variants = cf.slipTicks.flatMap((s) => (["base", "stress"] as const).map((v) => ({ s, v, key: moneyKey(model, s, v) })));
  return (
    <Card title={`Empfindlichkeit · ${model === "B-R0" ? "B/R0" : "A/R0"} · ab Eval-Start, alle beobachtbaren Starts`} testid="mny-sens">
      <Table head={["Variante", "Tag 60: Median · Ø · ohne Zahlung", "Tag 90", "Tag 120", "Auszahlungstage (verschiedene)", "Pass-Tage"]}
        rows={variants.map(({ s, v, key }) => {
          const acc = run.accounts[key] ?? [];
          const cell = (h: number) => { const a = aggregate(acc, "eval", h); return a.known < MIN_ROBUST ? `nicht belastbar (${a.known})` : `${usd(a.median)} · ${usd(a.mean)} · ${a.noPayment.length}/${a.known}`; };
          const d = run.payDays.find((x) => x.key === key);
          return [`${s} Tick${s > 1 ? "s" : ""}${v === "stress" ? " · Stress" : ""}`, cell(60), cell(90), cell(120),
            d ? `${d.distinctRequestDays} Tage für ${d.payouts} Anträge (größter ${deDate(d.topRequestDays[0]?.day)}: ${d.topRequestDays[0]?.count ?? 0})` : "–", d ? `${d.distinctPassDays}` : "–"];
        })} />
      <p className="mt-1 text-[11.5px] text-[var(--fg-dim)]">Stress: an {cf.stressDays.map(deDate).join(", ")} kein Trade, Eval und Funded komplett neu gerechnet. Historische Häufigkeiten aus überlappenden Startterminen – wenige verschiedene Markttage tragen alle Auszahlungen. Keine Monte-Carlo-Rechnung.</p>
    </Card>
  );
}

function Forward({ run }: { run: MoneyRun }) {
  const f = run.forward;
  return (
    <Card title={`Echter Vorwärtstest · ${f.newSessions} neue Sessions · ${f.trades} Trades · Freeze ${f.freezeUtc.slice(0, 10)}`} testid="mny-forward">
      <p className="text-[12px] text-[var(--fg)]">Forschungsdaten: {f.researchSessions} Sessions bis NY {deDate(f.lastResearchNy)} / London {deDate(f.lastResearchLondon)}. Jede Session steht genau einmal im Register; erneutes Einlesen ändert bestehende Einträge nicht.</p>
      <Table testid="mny-forward-table" head={["Session", "Tag", "Klasse", "Status", "Grund"]} rows={f.entries.map((e) => [e.session === "?" ? "–" : e.session, deDate(e.day), e.class, e.status, e.reason])} />
      <p className="mt-1.5 text-[12px] text-[var(--fg)]">Nächste Aufnahme (lokal, ATAS läuft weiter, keine Orders):</p>
      <pre className="mt-1 whitespace-pre-wrap rounded bg-[var(--panel-2)] p-2 text-[11.5px] text-[var(--fg)]" data-testid="mny-nextcall">{f.nextCall}</pre>
    </Card>
  );
}

function Rules({ run }: { run: MoneyRun }) {
  const cf = run.config;
  return (
    <details className="rounded-lg border border-[var(--line)] bg-[var(--panel)] px-3 py-2 text-[12px]" data-testid="mny-rules">
      <summary className="cursor-pointer text-[var(--fg)]">Gebühren, Regeln, Quellen, Kontrollen</summary>
      <div className="mt-2 space-y-2">
        <Table head={["Annahme", "Wert"]} rows={[
          ["Eval-Kaufpreis", cf.evalPriceUsd != null ? usd(cf.evalPriceUsd) : `nicht dokumentiert – ${cf.evalPriceNote}`],
          ["Aktivierung / laufend / Auszahlung", "keine Aktivierungsgebühr (belegt); laufende und Auszahlungsgebühren nicht dokumentiert → 0"],
          ["Split", "90 % an dich, einmal angewendet"], ["Entnahmeregel", cf.payoutRule], ["Zahlungseingang", `Antrag + ${cf.receiptBusinessDays} Werktage (modelliert)`],
          ["Handelskosten", `${usd(run.feePerSide)} je Seite + Slippage, schon im Trade-Netto`], ["Tagesverlustgrenze (Vertrag)", cf.contractualDll],
          ["Persönlicher Tagesstopp", cf.personalDayStop != null ? usd(cf.personalDayStop) : "keiner"], ["Strategie", run.strategyVersion],
          ["Eingabe-Fingerabdruck", Object.entries(run.fingerprint).map(([k, v]) => `${k.split("/").pop()} ${v}`).join(" · ")],
        ]} />
        <Table head={["Regel", "Quelle (abgerufen)", "Zitat"]} rows={cf.sources.map((s) => [s.topic, <a key="u" href={s.url} target="_blank" rel="noreferrer" className="text-[var(--key)] underline">{s.url.replace(/^https?:\/\//, "").slice(0, 48)} ({s.retrieved})</a>, s.quote])} />
        <ul className="list-disc space-y-0.5 pl-5">{cf.alternatives.map((a) => <li key={a}>{a}</li>)}</ul>
        <Table head={["Kontrolle gegen E60", "erwartet", "Ergebnis", ""]} rows={run.checks.map((x) => [x.name, x.expected, x.actual, x.ok ? "✓" : "✗"])} testid="mny-checks" />
        {[...run.notes, ...run.limits].map((x) => <p key={x} className="text-[var(--fg-dim)]">{x}</p>)}
      </div>
    </details>
  );
}

function MoneyAccount({ runId, k, start, h, p, price, onClose }: { runId: string; k: string; start: string; h: number; p: Persp; price: number | null; onClose: () => void }) {
  const [v, setV] = useState<MoneyAccountView | null>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { setV(null); setErr(null); const ac = new AbortController(); moneyApi.account(runId, k, start, ac.signal).then(setV).catch((e) => { if (!ac.signal.aborted) setErr(String(e?.message ?? e)); }); return () => ac.abort(); }, [runId, k, start]);
  const cut = v ? (p === "eval" ? v.acc.fromEval[String(h)] : v.acc.fromFunded?.[String(h)]) : null;
  return (
    <Card title={`Kontopfad · Start ${deDate(start)} · ${k.replace(/\|/g, " · ")}`} right={<button onClick={onClose} className="text-[12px] text-[var(--key)]">schließen</button>} testid="mny-account">
      {err && <p role="alert" className="text-[var(--red)]">{err}</p>}
      {!v && !err && <p className="text-[12px] text-[var(--fg-dim)]">Lade Konto …</p>}
      {v && <>
        <p className="text-[13px] text-[var(--fg)]" data-testid="mny-story">{moneyStory(v.acc)}</p>
        {(() => { const l = v.days[v.days.length - 1]; return l && !v.acc.passDay && !v.acc.evalLostDay && l.balance - l.mll < 150
          ? <p className="mt-1 text-[12px] text-[var(--gold)]" data-testid="mny-stuck">Praktisch handlungsunfähig: Kontostand {usd(l.balance)} nur {usd(Math.round((l.balance - l.mll) * 100) / 100)} über der Verlustgrenze – jeder weitere Trade ist risikogesperrt. Nicht verloren, aber ohne Reset kein Geld.</p> : null; })()}
        {cut && <p className="mt-1 text-[12px] text-[var(--fg)]" data-testid="mny-cut">Stichtag Tag {h} ({deDate(cut.cut)}, {p === "eval" ? "ab Eval-Start" : "ab Funded-Start"}): {cut.known
          ? <>{cut.state}; bei dir angekommen <b className="mono">{usd(cut.received)}</b>{cut.pending > 0 && <> · beantragt, noch unterwegs {usd(cut.pending)} an dich (nicht gezählt)</>}{price != null && <> · netto inkl. Kaufpreis {usd(Math.round((cut.received - price) * 100) / 100)}</>}</>
          : <span className="text-[var(--gold)]">Daten fehlen – nicht beobachtbar ({v.acc.obsWhy})</span>}</p>}
        <Timeline v={v} />
        <Chart v={v} cutDay={cut?.cut ?? v.day120} />
        <Table sticky testid="mny-account-days" head={["Datum", "Phase", "Trades", "Tages-PnL", "Kontostand", "Verlustgrenze", "Auszahlung (brutto)", "bei dir kumuliert", "Ereignis"]}
          rows={v.days.map((d) => [deDate(d.day), d.phase === "Evaluation" ? "Eval" : d.phase, d.trades, d.trades ? usd(d.dayPnl) : "–", usd(d.balance), usd(d.mll), d.paidGross ? usd(d.paidGross) : "", d.traderCum ? usd(d.traderCum) : "",
            <span key="e" className={cn(d.paidGross > 0 && "text-[var(--key)]")}>{d.day === v.day30 ? "Tag 30 · " : d.day === v.day60 ? "Tag 60 · " : d.day === v.day90 ? "Tag 90 · " : d.day === v.day120 ? "Tag 120 · " : ""}{d.event ?? ""}</span>])} />
      </>}
    </Card>
  );
}

const HATCH = "repeating-linear-gradient(135deg, var(--line-2) 0 3px, transparent 3px 6px)";
const t = (d: string) => Date.parse(d + "T00:00:00Z");

function Timeline({ v }: { v: MoneyAccountView }) {
  const a: MoneyAcc = v.acc;
  const t0 = t(a.start), t1 = Math.max(t(v.day120), t(a.obsLimit)) + 86400000, span = t1 - t0;
  const x = (d: string) => `${(100 * (t(d) - t0)) / span}%`;
  const w = (a1: string, b1: string) => `${Math.max(0.4, (100 * (t(b1) - t(a1) + 86400000)) / span)}%`;
  const evalEnd = a.passDay ?? a.evalLostDay ?? a.obsLimit;
  return (
    <div className="mt-2" data-testid="mny-timeline">
      <div className="relative h-7 w-full rounded bg-[var(--panel-2)]">
        <div className="absolute top-1 h-5 rounded-sm" style={{ left: x(a.start), width: w(a.start, evalEnd), background: "var(--blue)" }} title={`Eval ${deDate(a.start)}–${deDate(evalEnd)}`} />
        {a.fundedStart && <div className="absolute top-1 h-5 rounded-sm" style={{ left: x(a.fundedStart), width: w(a.fundedStart, a.fundedLostDay ?? a.obsLimit), background: "var(--key)", opacity: 0.55 }} title={`Funded ab ${deDate(a.fundedStart)}`} />}
        {t(a.obsLimit) < t1 - 86400000 && <div className="absolute top-0 h-7" style={{ left: x(a.obsLimit), right: 0, background: HATCH }} title={`keine Beobachtung nach ${deDate(a.obsLimit)}`} />}
        {a.payouts.map((p) => <div key={p.no} className="absolute top-0 h-7 w-[3px] bg-[var(--gold)]" style={{ left: x(p.receipt) }} title={`Auszahlung ${p.no}: ${usd(p.trader)} am ${deDate(p.receipt)}`} />)}
        {[30, 60, 90, 120].map((h, i) => { const d = [v.day30, v.day60, v.day90, v.day120][i]; return <div key={h} className="absolute -bottom-4 text-[10px] text-[var(--fg-faint)]" style={{ left: x(d) }}>T{h}</div>; })}
      </div>
      <div className="mt-5 flex flex-wrap gap-3 text-[11.5px] text-[var(--fg)]">
        <span><i className="mr-1 inline-block h-2.5 w-2.5 rounded-sm align-middle" style={{ background: "var(--blue)" }} />Eval</span>
        <span><i className="mr-1 inline-block h-2.5 w-2.5 rounded-sm align-middle" style={{ background: "var(--key)", opacity: 0.55 }} />Funded</span>
        <span><i className="mr-1 inline-block h-2.5 w-[3px] align-middle" style={{ background: "var(--gold)" }} />Zahlungseingang (modelliert)</span>
        <span><i className="mr-1 inline-block h-2.5 w-4 align-middle" style={{ background: HATCH }} />keine Beobachtung</span>
      </div>
    </div>
  );
}

/** Zwei Panels mit gemeinsamer Zeitachse (keine zweite y-Achse): Kontostand oben, bei dir kumuliert unten. Schraffur = keine Beobachtung. */
function Chart({ v, cutDay }: { v: MoneyAccountView; cutDay: string }) {
  const [hover, setHover] = useState<number | null>(null);
  const s = series(v, cutDay > v.day120 ? cutDay : v.day120);
  if (s.pts.length === 0) return null;
  const W = 1200, H = 130, L = 64, R = 8, T = 8;
  const t0 = t(v.start), t1 = t(s.gapTo ?? s.pts[s.pts.length - 1].day), span = Math.max(86400000, t1 - t0);
  const X = (d: string) => L + ((W - L - R) * (t(d) - t0)) / span;
  const panel = (vals: number[], color: string, title: string, fmt: (n: number) => string, testid: string, step: boolean) => {
    const lo = Math.min(...vals), hi = Math.max(...vals), pad = (hi - lo) * 0.08 || 50, y0 = lo - pad, y1 = hi + pad;
    const Y = (n: number) => T + (H - T - 16) * (1 - (n - y0) / (y1 - y0));
    const d = s.pts.map((p, i) => { const xx = X(p.day), yy = Y(vals[i]); return i === 0 ? `M${xx},${yy}` : step ? `H${xx}V${yy}` : `L${xx},${yy}`; }).join("");
    const hp = hover != null ? s.pts[hover] : null;
    return (
      <div><p className="text-[12px] text-[var(--fg)]"><i className="mr-1.5 inline-block h-[2px] w-4 align-middle" style={{ background: color }} />{title}</p>
      <svg viewBox={`0 0 ${W} ${H}`} className="w-full" role="img" aria-label={title} data-testid={testid}
        onMouseMove={(e) => { const r = (e.currentTarget as SVGSVGElement).getBoundingClientRect(); const px = ((e.clientX - r.left) / r.width) * W; let bi = 0, bd = Infinity; s.pts.forEach((p, i) => { const dd = Math.abs(X(p.day) - px); if (dd < bd) { bd = dd; bi = i; } }); setHover(bi); }}
        onMouseLeave={() => setHover(null)}>
        <defs><pattern id={`hatch-${testid}`} width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><line x1="0" y1="0" x2="0" y2="6" stroke="var(--line-2)" strokeWidth="2" /></pattern></defs>
        {(hi === lo ? [hi] : [y0 + pad, y1 - pad]).map((n, i) => <g key={i}><line x1={L} x2={W - R} y1={Y(n)} y2={Y(n)} stroke="var(--line)" strokeWidth="1" /><text x={L - 4} y={Y(n) + 3} fontSize="10" textAnchor="end" fill="var(--fg-dim)">{fmt(n)}</text></g>)}
        {s.gapFrom && <g><rect x={X(s.gapFrom)} y={T} width={Math.max(0, X(s.gapTo!) - X(s.gapFrom))} height={H - T - 16} fill={`url(#hatch-${testid})`} /><text x={X(s.gapFrom) + 4} y={H - 20} fontSize="10" fill="var(--fg-dim)">keine Beobachtung</text></g>}
        {v.acc.fundedStart && <line x1={X(v.acc.fundedStart)} x2={X(v.acc.fundedStart)} y1={T} y2={H - 16} stroke="var(--line-2)" strokeDasharray="3 3" />}
        <path d={d} fill="none" stroke={color} strokeWidth="2" strokeLinejoin="round" />
        {hp && <g><line x1={X(hp.day)} x2={X(hp.day)} y1={T} y2={H - 16} stroke="var(--fg-dim)" strokeWidth="1" /><circle cx={X(hp.day)} cy={Y(vals[hover!])} r="4" fill={color} stroke="var(--panel)" strokeWidth="2" />
          <text x={Math.min(X(hp.day) + 6, W - 150)} y={T + 22} fontSize="11" fill="var(--fg)">{deDate(hp.day)} · {fmt(vals[hover!])}</text></g>}
        <text x={L} y={H - 3} fontSize="10" fill="var(--fg-dim)">{deDate(v.start)}</text>
        <text x={W - R} y={H - 3} fontSize="10" textAnchor="end" fill="var(--fg-dim)">{deDate(s.gapTo ?? s.pts[s.pts.length - 1].day)}</text>
      </svg></div>
    );
  };
  const k = (n: number) => `${(n / 1000).toLocaleString("de-DE", { maximumFractionDigits: 1 })}k`;
  return (
    <div className="mt-2 space-y-1" data-testid="mny-chart">
      {panel(s.pts.map((p) => p.balance), "var(--blue)", "Kontostand (Eval, dann neues Funded-Konto) – sinkt nach jeder Auszahlung", k, "mny-chart-balance", false)}
      {panel(s.pts.map((p) => p.trader), "var(--key)", "bei dir angekommen, kumuliert (modelliert, nach Split)", (n) => usd(Math.round(n)), "mny-chart-trader", true)}
    </div>
  );
}
