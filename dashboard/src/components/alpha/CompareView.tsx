// VERGLEICH & AUSZAHLUNGEN (ALPHA2-PAIR-01 + CLAUDE-CASH-01) – nur lesen. Klickpfad: Zahl → Starts → Konto → Trade → Replay.
// Alle Werte sind Simulation auf Forschungshistorie (1m-Näherung). Keine Orders, keine Freigabe, keine Kaufempfehlung.
import { useState } from "react";
import { Link } from "react-router";
import type { Go, Patch } from "@/pages/AlphaLab";
import { alphaApi, type PairOverview } from "@/lib/alphaApi";
import { deDate, num, replayLinkFor, usd, utcTime } from "@/lib/alphaFormat";
import { Async, Kpi, Note, NumInput, PageHead, Panel, Seg, Signed, Tag, Td, Th, TableWrap, useAsync } from "./AlphaUi";

interface ViewProps { q: URLSearchParams; patch: Patch; go: Go }

const RULES: Record<string, string> = {
  P0: "B/R0 wie installiert: Opening-Pullback nur, solange heute noch kein V1-Trade lief",
  P1: "nur Short-Trades (Filter vor der Tagesregel)",
  P2: "nur Long-Trades (Filter vor der Tagesregel)",
  P3: "Tagesregel aus – nur eine offene Position sperrt",
  P4: "Sperre nach V1 nur in derselben Session",
  P5: "Sperre nach V1 nur für Pullbacks in derselben Richtung",
};
const STATUS: { key: string; label: string }[] = [
  { key: "passed", label: "bestanden" }, { key: "lost", label: "verloren" }, { key: "blocked", label: "Risiko-Sperre" }, { key: "open", label: "offen" }, { key: "missing", label: "keine Daten" },
];
const REASON: Record<string, string> = {
  direction: "Richtungsfilter", busy: "Position noch offen", v1_day: "Tagesregel nach V1", v1_session: "V1 in derselben Session", v1_side: "V1 in derselben Richtung",
  close_out: "Close-Out vor Sessionende", gap: "Datenlücke", invalid_stop: "Stop ungültig nach Gap", other: "anderer Grund",
};
const HZ = ["14", "21", "30", "45", "60", "90"] as const;

function verdictTone(v: string): "ok" | "warn" | "bad" | "neutral" { return v === "Beobachtungskandidat" ? "ok" : v === "unklar" ? "warn" : v === "verworfen" ? "bad" : "neutral"; }

export function CompareView({ q, patch }: ViewProps) {
  const st = useAsync((s) => alphaApi.pair(s), []);
  const slip = q.get("cslip") === "1" ? 1 : 2;
  const stress = (["base", "drop_nov13", "drop_three"].includes(q.get("cstress") ?? "") ? q.get("cstress") : "base")!;
  const h = (HZ as readonly string[]).includes(q.get("ch") ?? "") ? q.get("ch")! : "60";
  return (
    <>
      <PageHead title="Vergleich & Auszahlungen" sub="ALPHA2-PAIR-01: sechs Regelvarianten auf denselben Starttagen · CLAUDE-CASH-01: wann tatsächlich Geld ankommt." />
      <Note tone="warn" className="mb-3">
        <b>Simulation</b> auf mehrfach genutzter Forschungshistorie (Datenende 24.11.2026, New York bis 18.11.) mit 1-Minuten-Näherung. Überlappende Starts sind keine
        unabhängigen Versuche. Keine Handelsfreigabe, keine Kaufempfehlung, B/R0 bleibt unverändert.
      </Note>
      <Async state={st} what="Vergleich">
        {(d) => !d.exists ? <Note tone="warn">{d.hint}</Note> : (
          <div className="space-y-4">
            <div className="flex flex-wrap items-center gap-3">
              <Seg value={String(slip) as "1" | "2"} onChange={(v) => patch({ cslip: v === "2" ? null : v })} options={[{ value: "2", label: "2 Ticks (primär)" }, { value: "1", label: "1 Tick (Kontrolle)" }]} />
              <Seg value={stress} onChange={(v) => patch({ cstress: v === "base" ? null : v })} options={[{ value: "base", label: "alle Tage" }, { value: "drop_nov13", label: "ohne 13.11." }, { value: "drop_three", label: "ohne 25.06./31.07./20.10." }]} />
              <Seg value={h} onChange={(v) => patch({ ch: v === "60" ? null : v })} options={HZ.map((x) => ({ value: x, label: `Tag ${x}` }))} />
            </div>
            <Decision d={d} slip={slip} stress={stress} h={h} q={q} patch={patch} />
            {q.get("cv") && <Starts q={q} patch={patch} slip={slip} stress={stress} h={h} />}
            {q.get("cstart") && <Account q={q} patch={patch} slip={slip} />}
            <Cases d={d} slip={slip} />
            <Payouts d={d} slip={slip} />
          </div>
        )}
      </Async>
    </>
  );
}

function Decision({ d, slip, stress, h, q, patch }: { d: PairOverview; slip: number; stress: string; h: string; q: URLSearchParams; patch: Patch }) {
  const r = d.result;
  const refsOk = (r.refs as any[]).every((x) => x.Ok);
  const metric = (v: string) => (r.metrics as any[]).find((m) => m.variant === v && m.slip === slip && m.stress === stress)?.m;
  const count = (v: string) => (r.counts as any[]).find((c) => c.variant === v && c.slip === slip && c.stress === stress)?.h?.[h]?.fair60;
  const cmp = (v: string) => (r.compare as any[]).find((c) => c.variant === v && c.slip === slip && c.stress === stress)?.c;
  const verdict = (v: string) => (r.verdicts as any[]).find((x) => x.variant === v);
  return (
    <Panel eyebrow={`fair60 · 129 vollständig beobachtbare Starts · Tag ${h} · ${slip} Tick${slip === 2 ? "s" : ""}`} title="Welche Regel besteht öfter, ohne mehr Konten zu verlieren?"
      right={<Tag tone={refsOk ? "ok" : "bad"} title="P0 gegen Referenzbestand 20261213 Trade für Trade, V1 142 / 3.849,50, Konten 15/165 · 81/165 · 59/129">{refsOk ? "Referenz exakt reproduziert" : "Referenz abweichend – keine Rangliste"}</Tag>}>
      <TableWrap maxH="none">
        <thead><tr>
          <Th>Variante</Th><Th>Urteil (Register v1.1)</Th><Th>Regel</Th><Th right>Trades</Th><Th right>Netto 1 MNQ</Th>
          {STATUS.map((s) => <Th key={s.key} right>{s.label}</Th>)}
          <Th right title="gegenüber P0, fair60, Tag 60">neu / entfallen</Th><Th right title="Markttage mit anderen Trades als P0">Tage</Th>
        </tr></thead>
        <tbody>
          {["P0", "P1", "P2", "P3", "P4", "P5"].map((v) => {
            const m = metric(v), c = count(v), k = cmp(v), vd = verdict(v);
            const sel = q.get("cv") === v;
            return (
              <tr key={v} className={sel ? "bg-[rgba(34,184,240,0.06)]" : undefined}>
                <Td mono>{v}{vd?.exploratory && <span className="ml-1 text-[10px] text-[var(--fg-faint)]">explorativ</span>}</Td>
                <Td>{v === "P0" ? <Tag>Referenz</Tag> : vd ? <Tag tone={verdictTone(vd.verdict)} title={(vd.conditions as any[]).map((x) => `${x.ok ? "✔" : "✘"} ${x.name}: ${x.detail}`).join("\n")}>{vd.verdict}</Tag> : "–"}</Td>
                <Td className="min-w-[230px] max-w-[320px] text-[var(--fg-dim)]">{RULES[v]}</Td>
                <Td right>{num(m?.Trades)}</Td>
                <Td right><Signed v={m?.Net}>{usd(m?.Net, 0, true)}</Signed></Td>
                {STATUS.map((s) => (
                  <Td key={s.key} right>
                    {c ? <button className="font-mono underline decoration-dotted underline-offset-2 hover:text-[var(--cyan)]" data-testid={`pair-${v}-${s.key}`}
                      onClick={() => patch({ cv: v, cst: s.key, cstart: null })}>{num(c[s.key])}</button> : "–"}
                  </Td>
                ))}
                <Td right mono>{v === "P0" ? "–" : k ? `+${k.NewPass} / −${k.LostPass}` : "–"}</Td>
                <Td right mono>{v === "P0" ? "–" : num(k?.DiffDays?.length)}</Td>
              </tr>
            );
          })}
        </tbody>
      </TableWrap>
      <p className="mt-2 text-[11px] leading-relaxed text-[var(--fg-faint)]">
        Urteil nach der vorab registrierten Regel (Primärvergleich 2 Ticks, Kontrolle 1 Tick, Stresstests ohne 13.11. und ohne drei Tage); gilt für alle Tage, nicht für die gewählte Ansicht.
        Identische Trades: {(r.identical as string[]).join(" · ") || "keine"}. Zahl anklicken → Starts.
      </p>
    </Panel>
  );
}

function Starts({ q, patch, slip, stress, h }: { q: URLSearchParams; patch: Patch; slip: number; stress: string; h: string }) {
  const v = q.get("cv")!, status = q.get("cst");
  const query = new URLSearchParams({ variant: v, slip: String(slip), stress, horizon: h, ...(status ? { status } : {}) }).toString();
  const st = useAsync((s) => alphaApi.pairStarts(query, s), [query]);
  return (
    <Panel eyebrow={`${v} · ${slip} Tick${slip === 2 ? "s" : ""} · ${stress} · Tag ${h}`} title={`Starts: ${STATUS.find((s) => s.key === status)?.label ?? "alle"}`}
      right={<button className="text-[11px] text-[var(--fg-faint)] hover:text-[var(--fg)]" onClick={() => patch({ cv: null, cst: null, cstart: null })}>schließen ✕</button>}>
      <Async state={st} what="Starts">
        {(d) => !d.exists ? <Note tone="warn">{d.hint}</Note> : (
          <TableWrap maxH="40vh">
            <thead><tr><Th>Kaufdatum</Th><Th>fair60</Th><Th>Status</Th><Th>bestanden am</Th><Th right>Konto-Netto (3 MNQ)</Th><Th right>bester Tag</Th><Th right>Rest-Puffer</Th></tr></thead>
            <tbody>
              {d.rows.map((r) => (
                <tr key={r.start} className={q.get("cstart") === r.start ? "bg-[rgba(34,184,240,0.06)]" : undefined}>
                  <Td mono><button className="underline decoration-dotted underline-offset-2 hover:text-[var(--cyan)]" onClick={() => patch({ cstart: r.start })}>{deDate(r.start)}</button></Td>
                  <Td>{r.fair60 ? "ja" : "nein"}</Td>
                  <Td>{STATUS.find((s) => s.key === r.status)?.label ?? r.status}</Td>
                  <Td mono>{deDate(r.passDay)}</Td>
                  <Td right><Signed v={r.net}>{r.net == null ? "–" : usd(r.net, 2, true)}</Signed></Td>
                  <Td right>{r.bestDay == null ? "–" : usd(r.bestDay, 2)}</Td>
                  <Td right>{r.buffer == null ? "–" : usd(r.buffer, 2)}</Td>
                </tr>
              ))}
            </tbody>
          </TableWrap>
        )}
      </Async>
      <p className="mt-2 text-[11px] text-[var(--fg-faint)]">Beide Startsätze: fair60 (129, Tag 60 vollständig beobachtbar) und alle 165. „keine Daten“ heißt fehlend – nicht null.</p>
    </Panel>
  );
}

function Account({ q, patch, slip }: { q: URLSearchParams; patch: Patch; slip: number }) {
  const v = q.get("cv") ?? "P0", start = q.get("cstart")!;
  const query = new URLSearchParams({ variant: v, slip: String(slip), start }).toString();
  const st = useAsync((s) => alphaApi.pairAccount(query, s), [query]);
  return (
    <Panel eyebrow={`Konto · ${v} · ${slip} Tick${slip === 2 ? "s" : ""} · Flex 50K · 3 MNQ`} title={`Kauf am ${deDate(start)}`}
      right={<button className="text-[11px] text-[var(--fg-faint)] hover:text-[var(--fg)]" onClick={() => patch({ cstart: null })}>schließen ✕</button>}>
      <Async state={st} what="Konto">
        {(d) => {
          if (!d.exists) return <Note tone="warn">{d.hint}</Note>;
          const taken: any[] = d.detail?.Taken ?? [];
          const byId = new Map(d.trades.map((t) => [t.signalId, t]));
          let bal = 50000;
          const ch = d.chain;
          return (
            <div className="space-y-3">
              <p className="text-[12px] text-[var(--fg-dim)]">
                Evaluation bis {deDate(d.detail?.Until)} · {d.detail?.PassDay ? <>bestanden am <b>{deDate(d.detail.PassDay)}</b></> : d.detail?.LostDay ? <>verloren am <b>{deDate(d.detail.LostDay)}</b></> : "nicht bestanden im Fenster"}
              </p>
              <TableWrap maxH="40vh">
                <thead><tr><Th>Tag</Th><Th>Signal</Th><Th>Session</Th><Th>Richtung</Th><Th right>Einstieg</Th><Th right>Ausstieg</Th><Th>Grund</Th><Th right>Kontrakte</Th><Th right>Netto</Th><Th right>Kontostand</Th><Th>Replay</Th></tr></thead>
                <tbody>
                  {taken.map((t, i) => {
                    const x = byId.get(t.Id); bal += t.Net;
                    return (
                      <tr key={i}>
                        <Td mono>{deDate(t.Day)}</Td><Td mono>#{t.Id} {t.Kind}</Td><Td>{x?.session ?? "–"}</Td><Td>{x?.side === "long" ? "Long" : x?.side === "short" ? "Short" : "–"}</Td>
                        <Td right>{x ? `${utcTime(x.entryUtc)} · ${num(x.entry, 2)}` : "–"}</Td><Td right>{x ? `${utcTime(x.exitUtc)} · ${num(x.exit, 2)}` : "–"}</Td>
                        <Td>{x?.exitReason ?? "–"}</Td><Td right>{t.Qty}</Td><Td right><Signed v={t.Net}>{usd(t.Net, 2, true)}</Signed></Td><Td right>{usd(bal, 2)}</Td>
                        <Td>{x ? <Link className="text-[var(--cyan)] underline" to={replayLinkFor(t.Day, x.session)} data-testid="pair-replay">Replay</Link> : "–"}</Td>
                      </tr>
                    );
                  })}
                </tbody>
              </TableWrap>
              <p className="text-[11px] text-[var(--fg-faint)]">Zeiten UTC. Replay öffnet den Tag pausiert (1×); dort sind alle Kerzen des Tages sichtbar, nicht nur dieser Trade.</p>
              {ch && (
                <div className="rounded-lg border border-[var(--line)] p-3 text-[12px]">
                  <p className="eyebrow mb-1">Geldkette dieses Kaufs (bis Beobachtungsgrenze {deDate(ch.ObsLimit)})</p>
                  <p className="text-[var(--fg-dim)]">
                    Kauf {deDate(ch.Start)} → bestanden {deDate(ch.PassDay)} → Funded ab {deDate(ch.FundedStart)} → qualifizierende Tage {(ch.QualDays as string[]).map(deDate).join(", ") || "–"}
                  </p>
                  <ul className="mt-1 list-disc pl-5">
                    {(ch.Payouts as any[]).map((p) => <li key={p.No}>Auszahlung {p.No}: Antrag {deDate(p.Request)}, Eingang {deDate(p.Receipt)} (modelliert), {usd(p.Trader, 2)} an Trader</li>)}
                    {ch.Payouts.length === 0 && <li>keine Auszahlung bis zur Beobachtungsgrenze</li>}
                  </ul>
                  <p className="mt-1 text-[var(--fg-faint)]">{ch.EndState}</p>
                </div>
              )}
            </div>
          );
        }}
      </Async>
    </Panel>
  );
}

function Cases({ d, slip }: { d: PairOverview; slip: number }) {
  const rows = (d.result.cases as any[]).filter((c) => c.slip === slip);
  return (
    <Panel eyebrow="Kontrollfall" title="13.11.2026: V1 London Long #175, danach Pullback New York Short #176 (dazu 21.10.)">
      <TableWrap maxH="none">
        <thead><tr><Th>Variante</Th><Th>Tag</Th><Th>Signal</Th><Th>Entscheidung (UTC)</Th><Th>Ergebnis</Th><Th>Sperrgrund</Th><Th right>Netto 1 MNQ</Th></tr></thead>
        <tbody>
          {rows.map((c, i) => (
            <tr key={i}>
              <Td mono>{c.variant}</Td><Td mono>{deDate(c.Day)}</Td><Td mono>#{c.SignalId} {c.Kind} {c.Session} {c.Side === "long" ? "Long" : "Short"}</Td>
              <Td mono>{utcTime(c.decided)}{c.entryUtc ? ` → ${utcTime(c.entryUtc)}–${utcTime(c.exitUtc)}` : ""}</Td>
              <Td>{c.Decision === "taken" ? "genommen" : "abgelehnt"}</Td>
              <Td className="text-[var(--fg-dim)]">{c.Reason ? `${REASON[c.Reason] ?? c.Reason}${c.BlockingId != null ? ` (durch #${c.BlockingId})` : ""}` : "–"}</Td>
              <Td right>{c.net1 == null ? "–" : <Signed v={c.net1}>{usd(c.net1, 2, true)}</Signed>}</Td>
            </tr>
          ))}
        </tbody>
      </TableWrap>
      <p className="mt-2 text-[11px] text-[var(--fg-faint)]">
        Die Tagesregel greift erst nach einem tatsächlich ausgeführten V1; eine offene Position sperrt unabhängig davon („Position noch offen“).
        Getrennte Richtungskonten haben zusammen {(d.result.onlySplit as number[]).length > 0 ? `einen Trade mehr (#${(d.result.onlySplit as number[]).join(", #")})` : "gleich viele Trades"}: Im Short-Konto fehlt #175, also sperrt nichts #176.
      </p>
    </Panel>
  );
}

function Payouts({ d, slip }: { d: PairOverview; slip: number }) {
  const [price, setPrice] = useState<number | null>(null);
  if (!d.cash) return <Note tone="warn">Auszahlungsteil noch nicht gerechnet (AlphaLab cash).</Note>;
  const sc = (k: string) => (d.cash.scenarios as any[]).find((s) => s.key === k);
  const p0 = sc(`P0-Flex-${slip}T`), p1 = sc(`P1-Flex-${slip}T`), nd = sc(`P0-FlexNoDll-${slip}T`), dt = sc("P0-Flex-1T-drop_three");
  const list = [p0, p1, nd, ...(slip === 1 ? [dt] : [])].filter(Boolean);
  const mFull = (s: any, persp: string) => (s.months as any[]).find((m) => m.perspective === persp);
  return (
    <Panel eyebrow={`CLAUDE-CASH-01 · Flex 50K · 3 MNQ · ${slip} Tick${slip === 2 ? "s" : ""} · Eingang = Antrag + 2 Werktage (modelliert)`} title="Wann kommt Geld an?">
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        <Kpi label="„60 von 60“ (P0, 1 Tick) ist" value={`${sc("P0-Flex-1T").a003.uniquePaths} Pfade`} sub={`${sc("P0-Flex-1T").a003.withPayoutRequest} Konten, aber nur ${sc("P0-Flex-1T").a003.uniqueFundedStartDays} verschiedene Funded-Starttage; erste Anträge an ${sc("P0-Flex-1T").a003.uniqueFirstRequestDays} Tagen`} tone="warn" />
        <Kpi label="Kauf → erster Eingang (Median)" value={`${num(p0.firstPayment.medianDaysPurchaseToReceipt)} Tage`} sub={`Funded-Start → Eingang ${num(p0.firstPayment.medianDaysFundedToReceipt)} Tage · ${num(p0.firstPayment.n)} Konten mit Zahlung`} />
        <Kpi label="echter Monatsmedian ab Kauf" value={usd(mFull(p0, "ab Kauf")?.median, 0)} sub={`volle Kalendermonate, ${num(mFull(p0, "ab Kauf")?.accountMonths)} Kontomonate, ${num((mFull(p0, "ab Kauf")?.zeroShare ?? 0) * 100)} % ohne Eingang`} tone="bad" />
        <Kpi label="Monatsmedian ab Funded-Start" value={usd(mFull(p0, "ab Funded-Start")?.median, 0)} sub={`${num(mFull(p0, "ab Funded-Start")?.accountMonths)} Kontomonate · 1.400 USD/Monat ist nur Maßstab`} />
      </div>
      <TableWrap maxH="none">
        <thead><tr><Th>Szenario</Th><Th>Sicht</Th><Th>Tag 1–30</Th><Th>Tag 31–60</Th><Th>Tag 61–90</Th><Th>Tag 91–120</Th></tr></thead>
        <tbody>
          {list.flatMap((s) => ["ab Kauf", "ab Funded-Start"].map((persp) => (
            <tr key={s.key + persp}>
              <Td className="max-w-[280px]">{s.text}</Td><Td>{persp}</Td>
              {(s.bins as any[]).filter((b) => b.perspective === persp).map((b, i) => (
                <Td key={i} className="font-mono text-[11.5px]" title={`${b.known} bekannt · ${b.missing} fehlend · ${b.zero} ohne Eingang · Mittel ${usd(b.mean, 0)}`}>
                  {b.known === 0 ? "fehlend" : <>Median {usd(b.median, 0)} <span className="text-[var(--fg-faint)]">· {b.known}/{b.n} bekannt · {b.zero}× 0</span></>}
                </Td>
              ))}
            </tr>
          )))}
        </tbody>
      </TableWrap>
      <div className="mt-3 flex flex-wrap items-center gap-3 text-[12px]">
        <label className="text-[var(--fg-dim)]">Evaluationspreis (USD, eigene Eingabe – kein Preis hinterlegt):</label>
        <NumInput value={price} onChange={setPrice} min={0} ariaLabel="Evaluationspreis" />
        {list.map((s) => {
          const be = (s.breakEvenPrice as any[]).find((x) => x.h === 120);
          return (
            <span key={s.key} className="rounded border border-[var(--line)] px-2 py-1 font-mono text-[11.5px]" title={s.text}>
              {s.key}: max. kostendeckend {usd(be.maxPriceMean, 0)} (Mittel) / {usd(be.maxPriceMedian, 0)} (Median)
              {price != null && <> · Saldo Tag 120 <Signed v={be.maxPriceMean - price}>{usd(be.maxPriceMean - price, 0, true)}</Signed></>}
            </span>
          );
        })}
      </div>
      <p className="mt-2 text-[11px] leading-relaxed text-[var(--fg-faint)]">
        Historische Startfenster (ein Kauf je Börsentag, fester Startsatz je Horizont) und Funded-Konten sind getrennte Nenner; synthetische Monte-Carlo-Pfade (ALPHA-006) sind hier nicht enthalten.
        Fehlende Abschnitte zählen nicht als 0. Der alte Wert 504,90 USD ist der Median ab Kauf bis Tag 120 auf 87 Starts – ohne die drei Tage 25.06./31.07./20.10. ist er 0.
        Flex ohne DLL ergibt dieselben Pfade wie mit 1.200 USD DLL (die Grenze ändert bei 3 MNQ kein Ergebnis). Keine Aktivierungsgebühr, keine Steuern, keine Kaufempfehlung.
      </p>
    </Panel>
  );
}
