# NEXUS-Kern (NEXUS-CORE-1.0) – Protokoll (vor dem ersten Ergebnis eingefroren)

Code: `research/nexus/nexus_core.py`, Tests: `research/nexus/test_nexus_core.py` (20 Tests, nur synthetische Daten).
Lock: `docs/nexus/locks/NEXUS_KERN.lock.json`. Änderungen nur als neue Version mit eigenem Lock und Registereintrag.

## 1. Zweck und Architektur

Hierarchische Strategiearchitektur mit fünf Ebenen. Jede Ebene hat genau eine Aufgabe, ihr Zusatznutzen wird per Ablation gemessen.
Keine Kombinationssuche.

| Ebene | Aufgabe | Regel (fest) | Ökonomische Begründung |
|---|---|---|---|
| L1 Kontext | ganze Tage auslassen | Q = (ON-Spanne + Spanne 09:30–10:00) / Median derselben Größe der 20 Vortage; Q < 0,8 oder unbekannt → kein Handel | Kosten sind fix in Ticks, die nötige Vorhersagekraft ist ≈ Kosten/σ (M1-Ergebnis, Literatur T1 „Größen-Gate“). An ruhigen Tagen sind gültige Strukturstops klein im Verhältnis zu den Kosten. |
| L2 Tagesrichtung | Richtung festlegen | +1, wenn zwei M15-Schlüsse ab 10:00 über dem Hoch der Eröffnungsspanne liegen und der Preis über dem RTH-VWAP ist; −1 spiegelbildlich. Bewertet zu Setup-Beginn (N1: Ende des Impulses, N2: M15-Raster vor dem Bruch); zum Triggerzeitpunkt darf der Zustand nicht entgegengesetzt sein | Handel nur in angenommener Tagesrichtung (Literatur T2 „Tagestyp“). Bewertung zu Setup-Beginn, weil die Gegenbewegung selbst den Zustand vorübergehend aufhebt. |
| L3 Setup N1 | Impuls mit langsamem Pullback | lokales Extrem (letzte 24 M5 = 2 h); Impuls ≥ 0,20 × D20 in ≤ 6 M5-Kerzen; Pullback 30–62 % des Impulses, Dauer ≥ 1,5 × Impulsdauer, kein neues Extrem, Pullback-Extrem jenseits des Impulsstarts ausgeschlossen | Ein Impuls mit einseitiger Aggression bedeutet Informationsankunft. Ein langsamer Pullback mit geringer Beteiligung ist Liquiditätsbewegung ohne neue Information (Literatur T3). 0,20 × D20 entspricht ≈ 1,2 σ einer 30-min-Bewegung (D20 ≈ 1,6 σ Tag, σ30 ≈ σTag/√13). |
| L3 Setup N2 | gescheiterte Gegenbewegung | jüngster bestätigter M15-Swing gegen die Richtung (ab 10:00); Bruch um ≥ 4 Ticks, Extrem ≤ 0,25 × D20; Rückeroberung (erster M1-Schluss jenseits des Swings) binnen 15 min | Gegenpositionen hinter dem Swing geraten unter Druck. Ihr Ausstieg verstärkt die Fortsetzung (gescheiterte Auktion an dynamischer Struktur). |
| L4 Timing/Orderflow | Einstieg bestätigen | N1: Impuls-Delta/Volumen ≥ 0,05; Pullback-Delta/Volumen ≥ −0,02; Pullback-Volumenrate ≤ 0,8 × Impulsrate; Trigger-M1 schließt jenseits des Vorkerzen-Extrems mit Delta in Richtung. N2: Rückeroberungs-M1 mit Delta in Richtung | Orderflow nur als Timing- und Ausschlussfilter (M1: Delta wirkt gleichzeitig, kaum vorhersagend). |
| L5 Veto | Ausschluss | ES auf falscher Seite des ES-RTH-VWAP; Überdehnung (Preis − VWAP) × Richtung > 0,5 × D20; nächstes Niveau (PDH/PDL/ONH/ONL/pVAH/pVAL/pPOC) näher als 1,5 × Stopabstand | ES nur als langsamer Zustandsfilter, nicht als Timer (M1: kein ES-Vorlauf). Kein Hinterherlaufen, ausreichend Raum bis zum Ziel. |

Ausführung und Risiko (Direktive 08, §10):
- MNQ, 1 Kontrakt, EXEC-V2.1: Fill streng nach Entscheidung + 100 ms Latenz, Stop zum schlechtesten Preis eines gleichzeitigen Bursts.
- Schlupf 1 Tick je Seite. Gebühr 0,50 USD je Seite und Tickwert kommen aus `config/`.
- Stop strukturell: N1 4 Ticks hinter dem Pullback-Extrem, N2 4 Ticks hinter dem Bruch-Extrem.
- Stopabstand 12 Ticks bis min(0,35 × D20, Planrisiko 125 USD). Passt er nicht, wird das Signal verworfen; der Stop wird nie verkleinert.
- Ziel 2R ab tatsächlichem Fill, maximale Haltedauer 120 min.
- Entscheidungen nur an M1-Schlüssen von 10:00 bis 15:00 ET, flat um 15:55 ET.
- RiskManager: 1 Position, ≤ 10 Trades/Tag, Tagesverlust 250 USD (ein Trade nur, wenn das Risiko in den Rest des Tages passt), Tagesgewinnstopp 350 USD.
- Kein Martingale, kein Nachkaufen, keine automatische Risikoerhöhung, keine Exit-Optimierung.

Kontext nur aus Vortagen:
- D20 = mittlere RTH-Spanne der 20 Vortage.
- Q-Median aus 20 Vortagen.
- PD-Niveaus und Vortags-Value-Area nur, wenn `rollguard.same_contract`.
- ON-Niveaus aus derselben Sitzung vor 09:30.

## 2. Neuheitsprüfung gegen Studien 2–41

Ehrliche Einordnung. Eine Korrektur gilt nicht als neuer unabhängiger Erfolg.

| Element | nächste frühere Arbeit | Unterschied | Einordnung |
|---|---|---|---|
| N1 | S7 K02 Trendtag-VWAP-Pullback (knapp gescheitert); L4-M38 VA-Ausbruch + flacher Pullback (verworfen) | Beteiligungsasymmetrie Impuls vs. Pullback (Delta, Volumenrate); Langsamkeitskriterium; Strukturstop am Pullback-Extrem; Ebenen L1/L2/L5; Ausführung EXEC-V2.1 | verwandt mit K02; neu sind Asymmetrie und Langsamkeit |
| N2 | S40 RECLAIM (gescheiterte Auktion an statischen Niveaus, 5–30 min, gescheitert); L4-M09 trendkonforme Fehlausbrüche (OFFEN) | dynamische M15-Swings statt statischer Niveaus, nur in L2-Richtung, 120 min, Strukturstop am Bruch-Extrem | Umsetzung von L4-M09; mit RECLAIM verwandt |
| L1 | S7 K05/K09, L4-M26 Kompression (verworfen) | kein Einstiegssignal, nur Tagesausschluss (Größen-Gate) | neu als Gate |
| L4 | Absorption/Aufwand-Ergebnis (S3/S5/S6) als Einstieg gescheitert | Orderflow nur als Bestätigung/Ausschluss | Rollentausch, kein eigenes Signal |
| L5 ES | S21/S30–S33 ES als Partner gescheitert; M1: kein ES-Vorlauf | nur Zustandsveto (VWAP-Seite) | keine Timing-Behauptung |

Lehren aus `WHY_STRATEGIES_FAILED.md`, die in dieses Design eingehen:
- 70 % der früheren Varianten lagen schon vor Kosten bei brutto ≤ 0. Daraus folgt: Die Richtung kommt aus Struktur und Tageskontext, nicht aus Orderflow.
- Selektion statt Edge: Der Profitfaktor fiel von 1,62 im Training auf 0,79 im OOS. Daraus folgt: ein Primärtest, keine Parametersuche.
- Die Ergebnisse hingen an wenigen Einzeltagen. Daraus folgt das Gate „ohne 10 beste Tage“ sowie die Kontrollen Zufallsrichtung und Kostenstress.

## 3. Hypothese, Test, Gate

- **Primärtest (einziger):** KOMBI-FULL (N1-FULL ∪ N2-FULL, eine Position gemeinsam).
  - H0: mittlerer Netto-Tages-PnL ≤ 0.
  - Einseitiger Tages-Block-Bootstrap (5000 Ziehungen, alle DEV-Tage inklusive Tagen ohne Trade), α = 0,05.
- **DEV-Gate** (alle Bedingungen müssen gelten):
  1. p < 0,05
  2. Profitfaktor netto ≥ 1,15
  3. netto > 0 in DEV-A (2021–2022) und in DEV-B (2023–2024H1)
  4. mindestens 2 der Jahre 2021/2022/2023 positiv
  5. netto > 0 ohne die 10 besten Tage
  6. Zufallsrichtung (20 Seeds, gleiche Zeiten und Stopabstände): Anteil der Seeds mit Netto ≥ echtem Netto < 0,05
  7. Kostenstress (2× Gebühr, 2 Ticks Schlupf je Seite) netto > 0
  8. Latenz 500 ms netto > 0
  9. mindestens 100 Trades, sonst UNTERPOWERT
- **Urteil:** DEV-GATE BESTANDEN / VERWORFEN / UNTERPOWERT.
  - Bei BESTANDEN bleibt VAL geschlossen, bis Astra freigibt.
  - Bei VERWORFEN: keine Nachjustierung auf DEV; eine neue Version zählt als neuer Versuch.
- **Sekundär (beschreibend, keine Freigabe):**
  - N1-FULL und N2-FULL einzeln (Holm über 2).
  - Ablationen FULL − noL1/noL2/noOF/noL5 für KOMBI, N1 und N2 (gepaarte Tagesdifferenzen, Bootstrap-KI).
  - Zeit-Placebo (+30–90 min, gleiche Richtung).
  - Ausstiegsgründe und ausgelassene Tage.
- **Registrierte Konfigurationen:** 15, nämlich 10 Setup-Konfigurationen und 5 KOMBI-Konfigurationen. Davon ist 1 Primärtest.

## 4. Teststärke (Power)

Die Frequenz wurde vor dem Einfrieren geschätzt: nur Signalanzahl, keine Ausführung, keine PnL, Zweck qa, Y2019 und Y2020 H2.

| Konfiguration | Signale/Tag |
|---|---|
| N1-FULL | ≈ 0,02 |
| N2-FULL | ≈ 0,09–0,13 |
| KOMBI-FULL | ≈ 0,11–0,15 |

Das ergibt etwa 95–130 Trades auf 852 DEV-Tagen.

Bei σR ≈ 1,2 (Stop −1R, Ziel +2R) liegt die nachweisbare Mindestwirkung (t = 2) bei
- etwa 0,24R für N = 100,
- etwa 0,21R für N = 130.

Realistische Kanten von 0,05–0,10R sind auf DEV allein **nicht** nachweisbar. Ein nicht signifikantes Ergebnis heißt „nicht belegt“, nicht „widerlegt“. Das Gate-Urteil für diese Version bleibt trotzdem bindend.

## 5. Änderungen vor dem Einfrieren (v0 → v1, nur aufgrund der Signalanzahl)

| Änderung | Grund |
|---|---|
| N1 nutzt das lokale 2-h-Extrem statt des RTH-Extrems | Frequenz |
| Impulsschwelle 0,25 → 0,20 × D20 | Begründung über σ, siehe Abschnitt 1 |
| L2 wird zu Setup-Beginn bewertet, zum Trigger darf der Zustand nicht entgegengesetzt sein | vorher widersprach die Gegenbewegung selbst der Richtung |
| Primärtest KOMBI-FULL statt zwei Einzeltests | Teststärke, kein Mehrfachtest |
| Mindeststichprobe 100 Trades | Teststärke |
| `blockIfRiskExceedsDailyRoom = true` | Tagesverlustgrenze hart (fail-closed) |

PnL wurde in keinem Schritt betrachtet.

## 6. Daten, Register, Kausalität

- DEV 2021-01-01 bis 2024-06-30, regulär gehandelte Tage mit MNQ und ES. Aufwärmtage ab 2020-11 dienen nur als Kontext.
- `check_use` (development, DEV) und `verify_freeze` laufen vor jedem Lauf. Jeder Bericht wird mit `log_experiment` eingetragen.
- VAL, FINAL, CMP und FWD sind geschlossen.
- Tagesdateien werden einzeln über `ResearchGuard` gelesen (Checkpoint je Tag).
- Kausalität ist per Test geprüft:
  - Präfix-Invarianz über 20 Tagesvarianten × 5 Schnittzeiten × 13 Konfigurationen (Signale bis T sind identisch, wenn die Ticks nach T abgeschnitten werden);
  - Fill liegt streng nach der Entscheidung plus Latenz;
  - Kerzen werden erst ab ihrem Rasterende verwendet.
- Das Entscheidungsprotokoll fürs Dashboard (Schema `nexus-decisions-1`) enthält nur Werte, die der Kern berechnet hat.
