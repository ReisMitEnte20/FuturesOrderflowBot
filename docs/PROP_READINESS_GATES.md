# Prop-Readiness: Go/No-Go vom ATAS-Simulator zur ersten Lucid-Evaluation

**Registriert am 20.12.2026, bevor Demo-Ergebnisse ab dem 14.12.2026 angesehen wurden.** Spätere Änderungen nur als datierter Nachtrag. Dieses Dokument erteilt **keine** Handelsfreigabe. Jede Order an ein Lucid-Konto braucht zusätzlich die ausdrückliche Freigabe des Nutzers für genau dieses Konto.

## Ausgangslage
- Strategie: P0 = B/R0 (NY-POC-Reaktion V1 + Eröffnungs-Pullback OIP-P), 3 MNQ, Strukturstop, Ziel 2R, unverändert eingefroren. Sie läuft als ATAS-Strategie „FOB · NY-POC + Eröffnungs-Pullback · DEMO“ nur auf dem ATAS-Simulator.
- Research-Stand (ALPHA IV Phase 2): P0 ist **nicht unabhängig bestätigt**, OIP-P auf NQ 2023–2025 nicht bestätigt. Die erste Evaluation ist deshalb ein **bezahltes Experiment** mit festem Budget, kein erwarteter Gewinn.
- Lucid erlaubt Automatisierung, HFT und Microscalping sind verboten (Hilfeartikel 11404728). P0 handelt höchstens wenige Trades am Tag mit Minutenhaltedauer.

## Gate T – technische Reife (Voraussetzung für die erste Evaluation)
Gemessen nur auf B/R0-Trades im ATAS-Simulator ab dem 14.12.2026. TECH-TEST-Trades zählen nicht.

Alle Punkte müssen erfüllt sein:

| # | Kriterium | Schwelle |
|---|---|---|
| T1 | Handelstage mit laufender, scharfer Strategie (Kontrollzentrale „scharf“, Echtzeitdaten) | ≥ 10 |
| T2 | B/R0-Trades insgesamt | ≥ 8 |
| T3 | Jeder Einstieg hatte **sofort** Stop und Ziel im Markt (Journal: Schutzorder bestätigt) | 100 % |
| T4 | Kein Trade über den Close-out hinaus offen, kein Overnight | 0 Verstöße |
| T5 | Keine Orders auf fremden Kontrakt, Endlos- oder Vormonatskontrakt | 0 |
| T6 | Signal-Parität: jedes Signal des Schattenmodells (gleiche Daten) wurde gehandelt oder mit dokumentiertem Sperrgrund ausgelassen | 100 % erklärt |
| T7 | Mittlere Einstiegs-Slippage ATAS-Fill gegen Modell-Fill | ≤ 2 Ticks |
| T8 | Unerklärte Abbrüche, Ausnahmen oder Neustarts mit offener Position | 0 |

**Präzisierung T1 (21.12.2026, vor dem ersten gezählten Forward-Tag, Schwelle unverändert ≥ 10):**
- Ein Tag zählt nur, wenn **jede** geplante Session (London, New York) von Sessionbeginn bis Close-out zu **≥ 95 %** orderfähig überwacht war.
- Orderfähig heißt: Gate-Ereignis „Orders erlaubt“, gültig bis zum nächsten Sperr-, Stopp-, Laufende- oder Halt-Ereignis.
- Zeitfenster technischer Tests zählen nicht.
- Eine vollständige Tick- oder Bridge-Aufnahme allein ist keine überwachte Session. Daten verfügbar, Strategie geladen, gestartet, scharf und orderfähig sind getrennte Zustände.
- Das Dashboard zeigt je Tag den Anteil pro Session und die Lücken ohne Orderfähigkeit.
- Anlass: 21.12. London nur zu 81 % orderfähig (Lücken u. a. 08:00:00–08:23:50 und 08:39:24–08:46:52), NY 104 s ohne Orderfähigkeit durch einen ATAS-Neustart (98 %).

Gate T sagt **nichts** über die Rentabilität. Es prüft nur, ob die Kette Signal → Order → Schutz → Ausstieg → Journal zuverlässig arbeitet.

## Gate R – Kontoschutz (muss vor der ersten Eval-Order eingebaut und getestet sein)
Ein fail-closed Kontowächter vor dem Order-Controller. Er blockiert neue Einstiege, wenn:

| # | Regel | Wert (Lucid Flex 50K, 3 MNQ) |
|---|---|---|
| R1 | Abstand Kontostand zum Max Loss Limit (EOD-Trailing 2.000) minus geplantes Risiko des Trades inkl. 2 Ticks Slippage und Gebühren | muss > 0 bleiben, sonst kein Einstieg |
| R2 | eigenes Tagesverlustlimit (weicher als Lucid) | Tagesverlust ≥ 600 USD → keine neuen Einstiege bis zur nächsten Session |
| R3 | Kontraktlimit | höchstens 3 MNQ, keine Pyramidisierung |
| R4 | Flat-Zeit | keine Einstiege nach dem Session-Close-out; Position spätestens 15:40 ET flach (vor Lucid 15:45/16:45) |
| R5 | Kontofreigabe | nur ein ausdrücklich freigegebenes Eval-Konto (Kennung lokal konfiguriert, nie im Repo) |
| R6 | Not-Aus | ein Schalter, der alle neuen Einstiege sperrt; Schutzorders bleiben aktiv |
| R7 | Konsistenzhinweis (Flex 40 %) | nur Warnung im Dashboard, keine Handelsänderung |

## Gate S – statistische Forward-Prüfung (Voraussetzung für mehr als eine Evaluation)
Gemessen auf allen B/R0-Forward-Trades (Simulator und Eval zusammen, gleiche Regeln), frühestens nach 40 Handelstagen ab dem 14.12.2026.

| # | Kriterium | Schwelle |
|---|---|---|
| S1 | Trades | ≥ 30 |
| S2 | Netto nach Gebühren und echten Fills, 1 MNQ | > 0 |
| S3 | Netto ohne die besten 3 Tage | > 0 |
| S4 | Max Drawdown bei 3 MNQ | < 1.500 USD |
| S5 | Netto je Trade gegen die Rückrechnung 2026 (P0: ca. 25 USD je Trade und MNQ bei 1 Tick) | ≥ 40 % davon |

- Alle S1–S5 erfüllt: weitere Evaluationen erlaubt, höchstens eine neue je 20 Handelstage.
- S2 oder S4 verfehlt: **Stopp**, keine weiteren Evaluationen. Rückkehr in die Forschung.
- Sonst: weiter mit höchstens einer laufenden Evaluation, Neubewertung nach weiteren 20 Handelstagen.

## Budget
- Höchstens **eine** laufende Evaluation, bis Gate S entschieden ist.
- Höchstens **zwei** bezahlte Evaluationen insgesamt vor der Gate-S-Entscheidung. Danach ohne Gate S keine weitere.

## Rolle der lokalen KI („Bobby“)
- Bobby liest Journal, Kontrollzentrale, Gate-Status und Research-Ergebnisse. Er erklärt, fasst zusammen und warnt.
- Bobby erzeugt **keine** Signale, setzt keine Orders und ändert keine Einstellungen. Die Entscheidung über einen Trade trifft nur die eingefrorene Strategie, die Freigabe nur der Mensch.
- Begründung: Ein Sprachmodell ist nicht reproduzierbar backtestbar. Jede Handelsentscheidung muss vorher testbar und hinterher nachvollziehbar sein.
