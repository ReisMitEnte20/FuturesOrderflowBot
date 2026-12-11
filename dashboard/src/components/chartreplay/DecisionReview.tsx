// „Meine Entscheidung“: kompakte Bedienleiste für die blinde Beurteilung eines POI-Pullback-Falls im vorhandenen Replay.
// Bis zum Vergleich verrät nichts den Ausgang (der Aufrufer blendet Box, Begründung, Fill/Exit/PnL aus). Speicherung nur lokal.
import { useEffect, useState } from "react";
import { compareReview, loadReview, saveReview, EMPTY_REVIEW, VERDICTS, type BotCase, type Review, type Verdict } from "@/lib/ppReview";

export type MarkMode = "trigger" | "stop" | null;

export interface Decision {
  review: Review; revealed: boolean; botOn: boolean; mark: MarkMode;
  setVerdict: (v: Verdict) => void; setLevel: (price: number) => void; setMark: (m: MarkMode) => void; setBotOn: (b: boolean) => void;
  compare: () => void; reset: () => void;
}

/** Zustand je Lauf + Kandidat. revealed = Urteil gespeichert und verglichen (erst dann Ausgang sichtbar). */
export function useDecision(runId: string, caseId: number | null, onChange?: () => void): Decision {
  const [review, setReview] = useState<Review>(() => (caseId == null ? EMPTY_REVIEW : loadReview(runId, caseId)));
  const [botOn, setBotOn] = useState(false);
  const [mark, setMark] = useState<MarkMode>(null);
  useEffect(() => { setReview(caseId == null ? EMPTY_REVIEW : loadReview(runId, caseId)); setBotOn(false); setMark(null); }, [runId, caseId]);
  const put = (r: Review) => { setReview(r); if (caseId != null) saveReview(runId, caseId, r); onChange?.(); };
  return {
    review, revealed: review.savedAt != null, botOn, mark,
    setVerdict: (v) => put({ ...review, verdict: v }),
    setLevel: (p) => { if (mark === "trigger") put({ ...review, trigger: p }); else if (mark === "stop") put({ ...review, stop: p }); setMark(null); },
    setMark, setBotOn,
    compare: () => { if (review.verdict) put({ ...review, savedAt: new Date().toISOString() }); },
    reset: () => { put(EMPTY_REVIEW); setBotOn(false); },
  };
}

const b = "h-7 rounded border border-[var(--line-2)] px-2 text-[12px] text-[var(--fg)] disabled:opacity-40";
const on = "h-7 rounded bg-[var(--key)] px-2 text-[12px] font-semibold text-black";
const px = (v: number | null) => (v == null ? "–" : v.toLocaleString("de-DE", { maximumFractionDigits: 2 }));

export function DecisionBar({ d, bot, tick, testid = "decision" }: { d: Decision; bot: BotCase; tick: number; testid?: string }) {
  const { review: r } = d;
  const cmp = d.revealed ? compareReview(r, bot, tick) : null;
  return (
    <section className="space-y-2 rounded-lg border border-[var(--cyan)] bg-[var(--panel)] p-2 text-[12px]" data-testid={testid}
      data-review={JSON.stringify({ verdict: r.verdict, trigger: r.trigger, stop: r.stop, revealed: d.revealed, botOn: d.botOn, mark: d.mark })}>
      <div className="flex flex-wrap items-center gap-1.5">
        <b className="mr-1 text-[var(--cyan)]">Meine Entscheidung</b>
        <button className={!d.botOn && !d.revealed ? on : b} onClick={() => d.setBotOn(false)} disabled={d.revealed} data-testid={`${testid}-mein-blick`}>Mein Blick</button>
        <button className={d.botOn || d.revealed ? on : b} onClick={() => d.setBotOn(true)} data-testid={`${testid}-bot`}>Bot einblenden</button>
        <span className="mx-1 h-5 w-px bg-[var(--line-2)]" />
        {VERDICTS.map((v) => <button key={v} className={r.verdict === v ? on : b} onClick={() => d.setVerdict(v)} disabled={d.revealed} data-testid={`${testid}-v-${v.replace(/ /g, "-")}`}>{v}</button>)}
      </div>
      <div className="flex flex-wrap items-center gap-1.5">
        <button className={d.mark === "trigger" ? on : b} onClick={() => d.setMark(d.mark === "trigger" ? null : "trigger")} disabled={d.revealed} data-testid={`${testid}-mark-trigger`}>Trigger markieren{r.trigger != null ? `: ${px(r.trigger)}` : ""}</button>
        <button className={d.mark === "stop" ? on : b} onClick={() => d.setMark(d.mark === "stop" ? null : "stop")} disabled={d.revealed} data-testid={`${testid}-mark-stop`}>Stop markieren{r.stop != null ? `: ${px(r.stop)}` : ""}</button>
        {d.mark && <span className="text-[var(--gold)]">→ in den Chart klicken (Preis = Klickhöhe, auf Tick gerundet)</span>}
        <span className="ml-auto flex gap-1.5">
          {!d.revealed && <button className={b} onClick={d.compare} disabled={!r.verdict} title={r.verdict ? "" : "erst Long, Short, Auslassen oder nicht beurteilbar wählen"} data-testid={`${testid}-compare`}>Mit Bot vergleichen</button>}
          {(r.verdict || r.trigger != null || r.stop != null) && <button className={b} onClick={d.reset} data-testid={`${testid}-reset`}>Urteil löschen</button>}
        </span>
      </div>
      {!d.revealed && <p className="text-[11px] text-[var(--fg-dim)]" data-testid={`${testid}-status`}>{r.verdict ? `Entwurf: ${r.verdict} – noch nicht verglichen.` : "noch nicht bewertet"} Ausgang, PnL und Bot-Urteil bleiben bis zum Vergleich verborgen.</p>}
      {cmp && (
        <table className="w-full text-[11px]" data-testid={`${testid}-table`} data-agree={String(cmp.agree)}>
          <thead><tr className="text-[var(--fg-faint)]"><th className="text-left font-normal">Vergleich</th><th className="text-left font-normal">Ich</th><th className="text-left font-normal">Bot</th><th className="text-left font-normal">Abstand</th></tr></thead>
          <tbody>{cmp.rows.map((x) => <tr key={x.what} className="align-top"><td className="pr-2 text-[var(--fg-dim)]">{x.what}</td><td className="mono pr-2">{x.mine}</td><td className="pr-2">{x.bot}</td>
            <td className={`mono ${x.diff === "abweichend" ? "text-[var(--red)]" : x.diff === "gleich" ? "text-[var(--key)]" : ""}`}>{x.diff}</td></tr>)}</tbody>
        </table>
      )}
    </section>
  );
}
