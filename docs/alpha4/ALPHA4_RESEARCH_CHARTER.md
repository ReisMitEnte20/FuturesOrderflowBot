# ALPHA IV – Research Charter (vorregistriert 2026-12-15, vor dem ersten Ergebnislauf)

Branch `research/alpha4-autonomous-quant`. Research-only: keine Orders, keine Broker, keine Änderung an Demo, ATAS-Strategie, Recorder oder Download-Manager.
Änderungen an diesem Dokument nach dem ersten Ergebnislauf nur als datierter Nachtrag am Ende, nie rückwirkend.

## 1. Primäre Fragen

1. Gibt es einen **neuen, vom P0-Mechanismus unabhängigen** Ertragsmechanismus für MNQ, der nach realistischen Kosten positiv ist?
2. Verbessert ein solcher Mechanismus – allein oder zusammen mit P0 über **dasselbe Konto** – die LucidFlex-/LucidPro-Evaluation: mehr Pässe, weniger Kontoverluste, kürzere Dauer?
3. Welche monatlichen Nettoauszahlungen sind über Evaluation und Funded zusammen **empirisch plausibel**, mit Verteilung und Nullmonaten?

Referenz bleibt **P0 = B/R0**: NY-POC Reaction V1 + Opening Impulse Pullback ohne Deltafilter, bestehende Tagessteuerung, Market-Einstieg, Strukturstop, festes 2R-Ziel, 3 MNQ in der Evaluation, max. eine offene Position.
P1 (Short-only) bleibt virtueller Shadow-Kandidat (Register ALPHA3-SHADOW-01) und wird hier nicht umgewidmet.

## 2. Primäre Kennzahlen

| Ebene | Primär | Sekundär |
|---|---|---|
| Trade | Netto-Erwartung je Trade in USD nach Gebühren und 1 Tick Slippage je Seite | Netto bei 2/3 Ticks, Profit Factor, Trefferquote, Ø-R, MFE/MAE |
| Tag/Konto | Netto-PnL je Handelstag inkl. Nulltage, Max. Drawdown (geschlossen, EOD) | Tagesverteilung, schlechteste Tage, Abhängigkeit von besten Tagen |
| Evaluation | Anteil PASSED je Horizont (14/30/60 Kalendertage) mit Nenner, FAILED, ACTIVE, RISK_BLOCKED, INSUFFICIENT_DATA, RULE_UNCERTAIN | Dauer bis Pass, Zahl unterschiedlicher entscheidender Markttage, nicht überlappende Startfenster |
| Funded/Cashflow | Modellierter Zahlungseingang je Kalendermonat (Nullmonate enthalten), Median und P5–P95 | Zeit bis 1./2. Auszahlung, Anteil ohne Auszahlung, Anteil negativer Netto-Cashflow |

Keine Kennzahl wird allein entschieden; die Entscheidungsregel steht im Validierungsprotokoll.

## 3. Kostenmodell (Standard und Stress)

- **Gebühren:** 0,50 USD je Seite und MNQ (Standard, wie V1-Referenz). Sensitivität 0,39 USD (Summe aus `config/fees/amp-rithmic-mnq.example.json`) und 0,62 USD. Tickgröße/Tickwert aus `config/instruments/mnq.example.json` (0,25 / 0,50 USD).
- **Slippage:** in Ticks **je Seite**. Sie gilt für Market-Einstiege, Stop-Ausstiege und Market-/Zeit-Ausstiege. Limit-Ziele werden nur gefüllt, wenn der Markt das Ziel um mindestens 1 Tick durchhandelt; dann ohne Slippage. Berechnet werden 0 (theoretische Obergrenze), 1 (Standard), 2, 3, 4 und 5 Ticks (Stress).
- **Gap- und Sessionrisiko:** Positionen, die über ein Sessionende laufen würden, werden zum letzten verfügbaren Preis der Session zzgl. Slippage geschlossen. Über Nacht wird nichts gehalten, außer die Hypothese verlangt es ausdrücklich; dann gilt der Eröffnungspreis plus Slippage.
- **Kerzen-Unentscheidbarkeit:** Liegen Stop und Ziel in derselben Kerze, ist der Hauptfall „Stop zuerst“ (konservativ). Die Gegenrechnung „Ziel zuerst“ wird ausgewiesen, die Zahl solcher Fälle ebenfalls. Bei echten Ticks wird ereignisgenau simuliert.
- Ein Signal wird frühestens zum **Eröffnungspreis der nächsten Kerze** nach Signalabschluss ausgeführt (bei Ticks: erster Trade nach dem Signalzeitpunkt).

## 4. Datenbasis und Kennzeichnung

Jede Auswertung trägt ihre Datenklasse; Klassen werden nie stillschweigend gemischt.

| Klasse | Inhalt | Rolle in ALPHA IV |
|---|---|---|
| A | echte MNQ-Einzeltrades (Data Engine V2 TickDB, Bridge-Mitschnitte) | Mikrostruktur, 4RxV, persönliches Muster. Derzeit 1 Tag (03.12., PARTIAL) → fast alles WAITING_FOR_TICKS |
| B | MNQ-Minutenkerzen | 2026er Sessionfenster (London 08–11 UTC, NY-Fenster). **Bereits intensiv beforscht**, nie Holdout |
| C | NQ-Daten (Futures, frei) | Tages- und Stundenhistorie |
| D | ETF-/Index-Proxy (QQQ, NDX, SPY …) | lange Tageshistorie für Tagesfrequenz-Hypothesen; ein QQQ-Test ist kein MNQ-Test |
| E | Makro/Kontext (FRED, Termine, VIX/VXN) | Filter und Ereignisse, nur mit known_at |
| F | generierte/synthetische Daten | die 448/450 ATAS-„generated“-Sessions (Minuten-Bid/Ask-Volumen original, Reihenfolge in der Minute erfunden) |

**Reserviert:** Alle MNQ/NQ-Daten ab Handelstag 2026-12-14 sind Forward-Daten (Freeze 13.12.2026). Sie werden für Suche, Optimierung und Auswahl nicht verwendet.

## 5. Arbeitsweise (Stufen A–G)

A Mechanismus (Gegenseite, Friktion, Persistenz) → B falsifizierbare Hypothese mit Ablehnungskriterium → C Event Study gegen passende Zufallskontrollen → D einfachste Regel → E Kosten und Ausführung → F Robustheit → G Prop-Firm-Simulation.
Eine Hypothese erreicht Stufe D nur, wenn die Event Study in den **Entwicklungsdaten** das vorab genannte Kriterium erfüllt.

## 6. Grenzen und Ehrlichkeit

- Literatur wird nach Zugriffstiefe 1–9 gezählt. Automatisches Abstract-Screening zählt nicht als „gelesen“.
- Hindsight ist die semantische Schicht, die lokale Datenbank (`F:\FOB-Alpha\alpha4`) die verbindliche Quelle. Fehlgeschlagene Hindsight-Speicherungen bleiben in einer Warteschlange und werden nicht als gespeichert gemeldet.
- Ergebnisse auf Klasse B/F sind höchstens explorativ. „Vorwärtsvalidiert“ darf nur heißen, was nach Freeze auf Forward-Daten bestätigt wurde.
- Kein Merge nach main, kein Push nach main und keine Installation von Handelslogik ohne separate Freigabe.
