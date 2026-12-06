# NY POC REACTION V1 — eingefrorene Regeln

**Eingefroren:** 2026-12-06, **vor** dem ersten eigenständigen Lauf und vor jeder Auswertung neuer Daten.
**Herkunft:** Kandidat `ny-poc` aus dem Research-Lauf `poi-20261204-185534` (Regeln: [POI_MOMENTUM_RULES.md](POI_MOMENTUM_RULES.md)).
**Code:** `src/TradingBot.Application/Strategies/Research/NyPocReactionV1.cs` (Signale), `PoiTradeSimulator` (Ausführung),
`NyPocV1Service` (Lauf), API `/api/backtest/nypoc/*`. Research/Simulation — keine Orders, kein Broker, kein Paper.

Die Regeln werden **nicht** verändert. Jede Abweichung = neue Version (V2) mit eigenem Freeze und neuen, ungesehenen Daten.

## 1. Level: POC des vorherigen aufgenommenen NY-Fensters

| Punkt | Festlegung |
|---|---|
| Name | **prev NY-POC** = POC des **aufgenommenen NY-Fensters 09:30–12:00 ET** — *nicht* der ganzen US-Session (RTH bis 16:00) |
| Quelldatum | NY-Session des **vorherigen Wochentags** (Sa/So übersprungen). Fehlt diese Session oder ihr Footprint: **kein Level, kein Rückgriff** auf ältere Tage |
| Profil | Volumen je Preis aus dem Original-1m-Footprint (Bid+Ask je Preis) über alle Minuten des Fensters |
| Raster | Rohraster 0,25 (1 Tick MNQ), keine Zusammenfassung |
| Gleichstand | mehrere Preise mit maximalem Volumen → **tieferer Preis** |
| Value Area | 70 % (nur Kontext: VAH/VAL im Replay, nicht handelbar) |
| Bekannt ab | Ende des Quellfensters (12:00 ET des Vortags) — vor jeder Session, in der es benutzt wird |
| Gültig für | London-Session Tag D (08:00–11:00 UK) und NY-Session Tag D (09:30–12:00 ET); danach verfällt es |
| Linie | Berührungstoleranz ±1 Tick: U⁻ = POC − 0,25, U⁺ = POC + 0,25 |

Kein nachträgliches Verschieben, kein Level aus der laufenden Session, keine rückwirkenden Levels.

## 2. Setups (1m, Entscheidung nur am 1m-Schluss; Long, Short spiegelbildlich)

**Setup A – Rücksetzer mit dem Trend**
- Annäherung: 3 Schlüsse vor der Berührung über U⁺; in den 30 Kerzen davor (min. 3) kein Schluss unter U⁻; letzte abgeschlossene 5m-Kerze schloss über U⁺.
- Berührung: Tief ≤ U⁺. Rückeroberung: Berührungskerze oder eine der 2 folgenden schließt über U⁺.
- Trigger: erste Kerze binnen 5 nach der Rückeroberung, die über deren Hoch schließt.
- Ablauf: keine Rückeroberung bis +2 · kein Trigger bis +5 · Schluss unter U⁻ · Close-Out.
- Ungültigkeitspunkt: tiefstes Tief Berührung…Trigger − 1 Tick.

**Setup B – Durchbruch und Fortsetzung**
- Annäherung: 3 Schlüsse vor der Ausbruchskerze nicht über U⁺; in den 15 davor mindestens ein Schluss unter U⁻; letzte 5m-Kerze nicht über U⁺.
- Durchbruch: Schluss über U⁺. Rücktest: erste Kerze binnen 10 mit Tief ≤ U⁺; bis zum Trigger kein Schluss unter U⁻.
- Trigger: erste Kerze binnen 5 nach dem ersten Rücktest, die über dem Hoch der letzten Rücktestkerze schließt.
- Ungültigkeitspunkt: tiefstes Tief ab erstem Rücktest bis Trigger − 1 Tick.

A und B schließen sich aus. Nach Abschluss kann das Level erneut eine Reaktion bilden (mehrere Trades je Session möglich).
Long und Short am selben 1m-Schluss → „widersprüchlich“, kein Trade.

**Bestätigung = Trigger.** Variante „preis“: keine Zusatzfilter. Delta, Volumen, VWAP-Lage, Richtungskerze und Heavy Absorption
werden gemessen und im Replay gezeigt, sind aber **Kontext, nie Auslöser**. VWAP und HVN sind in V1 **keine** handelbaren Levels.

## 3. Ausführung

| Punkt | Festlegung |
|---|---|
| Einstieg | Market zum OPEN der nächsten 1m-Kerze ± 1 Tick Slippage (adverse); keine Einstiege ab Sessionende − 5 min |
| Stop (SL) | Ungültigkeitspunkt; Stop-Market: Fill am Stop ∓ Slippage, bei Gap am OPEN ∓ Slippage. Liegt der Stop nach Gap nicht auf der Verlustseite: kein Trade |
| Ziel (TP) | **fest 2R** ab Fill (R = |Fill − Stop|), Limit: genau am Ziel bzw. bei günstigem Gap am OPEN. **Kein Trailing** |
| Beides in einer Kerze | Stop zuerst (konservativ) |
| Session-Close | offene Position zum Close-Out 5 min vor Sessionende (Fill am Schluss ∓ Slippage) |
| Größe | 1 MNQ, **max. 1 Position**; Signale während offener Position werden verworfen (kein Stapeln) |
| Konto | London und NY je eigenes Konto **und** kombiniert auf einem Konto (ein gemeinsamer Positionsslot) |
| Kosten | Gebühren aus `config/fees/amp-rithmic-mnq.example.json` (je Seite), Slippage `estimatedSlippageTicks`, TickValue aus `config/instruments/mnq.example.json` — nichts hart codiert |

## 4. Risikomodell (konfigurierbar, nur Simulation)

Basis ist immer 1 MNQ fest. Szenarien (getrennt ausgewiesen): fester USD-Risikobetrag je Trade → Kontrakte = floor(Budget / geplantes Risiko),
gedeckelt durch Max-Kontrakte (passt nicht einmal 1 MNQ: kein Trade); Tagesverlustlimit (gemeinsam für London + NY desselben Tags);
max. Trades pro Tag; Drawdown-Limit → Abschaltung bis Laufende. **Keine Vergrößerung nach Verlusten, keine Martingale-Logik.**

## 5. Abgrenzung zur Research-Zahl (+4.117 / 146 Trades)

Die Research-Zahl stammt aus der **paarweisen** Zählung (jeder POI-Treffer unabhängig, Überlappungen erlaubt) im Lauf mit allen POIs.
V1 ist eigenständig: nur der NY-POC wird beobachtet, ein Positionsslot, Stop nur vom NY-POC-Treffer selbst. Unterschiede siehe Abschnitt
„Ergebnis“ (Rekonstruktion im Bericht).

## 6. Datenstand beim Freeze

- Historie: 448 Sessions (London 228, NY 220), 02.01.–24.11.2026 — **Research-Historie, kein Holdout** (dieselben Daten, auf denen `ny-poc`
  aus ~370 Kombinationen ausgewählt wurde).
- Neue Sessions nach dem Freeze werden **getrennt** ausgewiesen. Stand Freeze: keine auswertbare neue Session (NY-Profil des Vortags fehlt
  bzw. ohne Footprint) — siehe Bericht „Frische Daten“.

## Ergebnis (nach dem Lauf)

Lauf `nypoc-20261206-060156` (2026-12-06, nach dem Freeze; Regeln oben unverändert). Bericht:
`:5899/backtesting?view=results&nypoc=nypoc-20261206-060156` (Tabs Übersicht | Monte Carlo | Robustheit | Journal).

**Basis 1 MNQ, max. 1 Position, London + NY auf einem Konto, 1 Tick, 0,39 USD/Seite (Beispielprofil):**
426 von 448 Sessions auswertbar (22 ohne NY-Vortagssession). 146 Reaktionen, alle bestätigt → **142 Trades, Netto +3 880,74**,
PF 1,87, Trefferquote 47,2 % (67/75), Erwartung +27,33/Trade, Ø R +0,31, MaxDD 476,44 (13.03.→05.05.), Intraday-DD 537,90,
DD-Dauer 67 Handelstage, Zeit unter Wasser 62 %, Verlustserie max. 7. Exits TP 57 · SL 73 · Close 12. Bester Trade +464,22 (rid 54),
schlechtester −216,78 (rid 133).

**Rekonstruktion +4 117 → +3 881:** 146/146 Reaktionen identisch (0 nur Forschung, 0 nur V1). −120,00 durch einen Trade, dessen Stop in der
Forschung vom gebündelten London-Level kam (V1: nur NY-POC-Stop) → +3 997,12 paarweise. −116,38 durch 4 Signale, die in eine offene Position
fielen (Forschung zählte überlappend) → +3 880,74 ausführbar. 28 Forschungs-Trades (+762,66) trafen zusätzlich andere POIs und wurden dort
doppelt gezählt; für V1 irrelevant, weil nur der NY-POC beobachtet wird.

**Teilgruppen (nur Analyse, keine Auswahl):** London 59 / +716 · New York 83 / +3 165 · Long 71 / +784 · Short 71 / +3 097 ·
Setup A 46 / +1 036 · Setup B 96 / +2 845.

**Robustheit:** Slippage 1/2/3 Ticks +3 881 / +3 735 / +3 705 (2R ab Fill: schlechterer Fill vergrößert R, erreichte Ziele gewinnen etwas).
Ohne beste 1/3/5/10 Tage +3 112 / +2 355 / +1 839 / +713. Alle 11 Monate positiv (Apr +38, Mai +80 knapp); H1 +915 (PF 1,41), H2 +2 966
(PF 2,31). Ruhige Sessions (unteres Drittel Spanne, ex post) −63. Monte Carlo (10 000, Seed 20261206): Tages-Block-Bootstrap Netto P5 +1 591,
Median +3 832, Verlust-W. 0,11 %, MaxDD Median 530 / P95 1 001 / P99 1 295.

**Auswahlbias:** 1 628 Zellen mit ≥ 30 Trades aus dem Quelllauf; Kandidat Rang 1, t = 2,97, p roh 0,0015 – nach Bonferroni/Holm 1,0,
BH q 0,89, Reality Check p 0,74; bei reinem Zufall erreicht die beste Zelle P95 t = 4,94. 66 Zellen mit p < 0,05 bei 81 erwarteten.
**Die Historie belegt keinen Edge nach Mehrfachtest-Korrektur.** Positive Kennzahlen sind Auswahl-plus-Stichprobe; Bestätigung nur auf
neuen Sessions.

**Risiko-Szenario (Simulation, `nypoc-20261206-060341`):** 300 USD/Trade, max. 5 MNQ, Tageslimit 1 000 (London + NY), max. 10 Trades/Tag,
DD-Abschaltung 2 000 (angenommen): 142 Trades, +12 225,66, MaxDD 1 616,16, kein Limit ausgelöst, 23 Trades über Plan (Σ 88).

**Neue Daten:** keine auswertbare Session nach dem Freeze (London 27.11., London/NY 02.12., London 03.12.: NY-Vortagsprofil ohne Footprint).
