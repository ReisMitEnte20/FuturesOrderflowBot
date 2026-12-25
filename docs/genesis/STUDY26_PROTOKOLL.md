# Studie 26 — Alles im Kontext: Level-Konfluenz → Heavy Absorption → Live-Delta-Flip + Kerzen-Flip → Momentum

Vorab registriert. Eingefroren vor dem ersten Ergebnislauf (`STUDY26_PROTOKOLL.lock.json` mit Protokoll, Runner und Tests).
Änderungen nur als neue Version.

## Einordnung

- **Anlass (Nutzer, 2026-12-25 abends):** „Alle Tools gleichzeitig“ (HVN, POIs, VWAP, Volumenprofil, LVN …) in einer Engine. Und
  Min/Max-Delta *live* lesen: Das Delta steht z. B. bei −320 (Min-Delta), dann springt das Max-Delta auf +20, das laufende Delta wird
  positiv, und gleichzeitig dreht die Range-Kerze. Mit Absorption davor ist das das Zeichen für Momentum.
- **Neu gegenüber Studie 25** (Retest → Absorption → Aggressionskerze, Einstieg am Kerzenschluss): Der Auslöser ist der Delta-Flip
  **innerhalb** der Kerze, Tick für Tick. Eingestiegen wird am ersten Trade, an dem alle Bedingungen gelten, nicht erst am
  Kerzenschluss. Dazu kommen zehn Kontextquellen gleichzeitig mit Konfluenzzählung, VPOC-Meidung und ein Trendtag-Filter wie in
  Studie 7 K02 (dem bisher besten Kandidaten).
- **Klasse A** (Nutzer-These, nicht aus DEV abgeleitet). DEV ist durch 25 Studien verbraucht; ein Bestehen wäre ein schwacher Kandidat
  und bräuchte die reservierten Blöcke erst nach ausdrücklicher Freigabe.
- **Kalibrierung vor dem Einfrieren (nur Anzahlen, DEV-A Feb 2021, keine Ergebnisse angesehen):** Nach 3462 Retests im Fenster blieben
  35 eindeutige Absorptionen. Mit einem Min-Delta-Quantil von 0,6/0,8 kamen nur 6 bzw. 3 Flips zustande; der Stop unter der
  Absorptionskerze lag im Median bei 62 Ticks. Deshalb gilt das Quantilraster {0,4; 0,6}, und der Stop liegt unter dem Tief der
  Flip-Kerze (Median 38 Ticks, alle ≤ 60).

## Daten

- MNQ, kontinuierliche Tick-DB, Tage mit 1-min-Cache (`batch1m.cache_days`). Genutzt werden Zeit, Preis, Menge und Aggressorseite.
  Kein Bid/Ask, kein Orderbuch.
- DEV 2021-01-01..2024-06-30; Auswahl nur auf DEV-A (2021–2022), Gate auf DEV-B (2023–2024 H1). Vorlauf je Teilstück 20 Handelstage.
- Keine reservierten Daten (VAL 2H2024, FINAL 2025, CMP 2026, FWD). Gelesen wird nur tageweise über den Resource-Guard.

## Chartansichten und Kontext (alle aus demselben Tickstrom, kausal)

- **4RxV** (wie Studie 25, `study25.RBars`): R = 16 Ticks auf dem 1-Punkt-Raster. Je Kerze Delta, Min-/Max-Delta (laufendes Delta nach
  jedem Trade), Footprint-Zellen und Heavy-Absorption-Zellen (Mittelwert + 3σ der Zellen der letzten 100 Kerzen, mindestens 100 Kontrakte).
- **Kontextquellen (Zonen in Ticks):**
  - **PD:** Vortag RTH Hoch/Tief/Schluss/VAH/VAL ± 4 (Studie 25, fail-closed bei Kalender-/Kontraktwechsel)
  - **ON:** Overnight Hoch/Tief ± 4, ab 09:30
  - **PW:** Vorwoche VAH/VAL/POC ± 4 (`study14.Hist14`)
  - **VWAP:** RTH-VWAP ab 09:30, Zone = VWAP beim Retest ± 4
  - **H1440 / H240:** HVN-Zonen über Tage (`study14.HvnState`, Schwelle 80 bzw. 70, verbraucht bei Berührung)
  - **H60 / H30 / H15:** HVN-Perioden des Tages (Studie 25)
  - **LVN:** `study14.touches_lvn` (0,15; 12)
- **Volumenprofil:** Laufender RTH-POC von 09:30 bis zum Entscheidungstrade.
- **Trendtag:** Anteil der abgeschlossenen RTH-Minuten mit Schluss über (unter) dem VWAP, wie Studie 7 K02.

## Strenge Abfolge (Long; Short gespiegelt)

1. **Retest von außen.** Statische Zonen werden wie in Studie 25 behandelt: scharf, wenn eine Kerze ganz ≥ 8 Ticks jenseits liegt;
   Retest ist die erste spätere Kerze mit Tief ≤ Oberkante; Level-Zonen sind erst nach ≥ 40 Ticks Abstand wieder scharf.
   - **VWAP:** dieselbe Logik gegen den VWAP nach dem letzten Trade jeder Kerze.
   - **H240/H1440/LVN:** die Berührungskerze aus `study14`.
2. **Heavy Absorption genau in der Zone** in a ∈ {j, j+1, j+2}, mit der Semantik von `study25.sequence`:
   - Bid-Zelle im unteren Docht in der Zone ± 4;
   - Delta − MinDelta ≥ 0,5 · |MinDelta|;
   - Schluss ≥ Unterkante − 4.
3. **Live-Delta-Flip** in einer Kerze g ∈ {a+1, a+2, a+3}. Entscheidung am **ersten Trade k**, an dem alle Bedingungen gelten:
   - Das laufende Min-Delta der Kerze ist ≤ −Q. Q ist das Quantil q von |Min-Delta| der 100 vorherigen 4RxV-Kerzen (mindestens 20,
     mit Übertrag vom Vortag).
   - Das laufende Delta ist ≥ F (das Max-Delta ist ins Plus gesprungen).
   - Die Kerze ist grün: Rasterpreis > Open.
   - Das Fenster 09:35–15:45 ET gilt.
   - **Ungültig**, sobald ein Trade das Tief der Absorptionskerze um ≥ 4 Ticks unterschreitet. Eine nicht abgeschlossene Kerze ohne
     Flip beendet die Abfolge.
4. **Gleiche Entscheidung** (k, Seite) aus mehreren Quellen zählt einmal. Die Quellen werden als Bitmaske vereinigt (Konfluenz =
   Anzahl der Quellen).
5. **VPOC-Meidung (immer an):** kein Einstieg, wenn der laufende RTH-POC ≤ 8 Ticks vom Preis bei k entfernt ist.

## Ausführung (unverändert `study14.execute` / `fastexec`)

- Markt 100 ms nach k, Fill am ersten Trade danach.
  - S1: 1 Tick Slippage je Seite
  - S1G (primär): S1 + 0,4 Tick Gutschrift je Seite (G26)
  - S2: 2 Ticks Slippage
  - Gebühren und Tickwert aus `config/`
- **Stop:** Tief der Flip-Kerze bis k minus 4 Ticks (STRUCTURAL_ABSOLUTE). Abstand 4..60 Ticks, sonst kein Trade.
- **Ausstiege:** T60 (Zeitausstieg 60 min nach Fill) oder R2 (Ziel 2R, maximal 30 min). Flat 15:59 ET.
- Höchstens 15 Trades je Tag, eine Position zur Zeit.

## Raster (32 Konfigurationen, 4 Familien × 8)

| Dimension | Werte |
|---|---|
| Quelle (Familie) | ANY (jede Quelle) · CONF2 (≥ 2 Quellen) |
| Trend (Familie) | ANY · TREND (Trendtag-Anteil ≥ 2/3 auf der Handelsseite, mindestens 30 RTH-Minuten) |
| q (Min-Delta-Quantil) | 0,4 · 0,6 |
| F (Flip-Niveau) | POS (≥ +1) · Q25 (≥ ⌈0,25 · Q⌉) |
| Ausstieg | T60 · R2 |

## Auswahl, Gate, Kontrollen (wie Studie 15)

- **Auswahl je Familie nur auf DEV-A (S1G):** trades ≥ 150 und PF ≥ 1,10, höchster Nettogewinn. Erfüllt keine Konfiguration das,
  scheidet die Familie aus.
- **Gate auf DEV-B für die Auswahl:**
  - trades ≥ 100
  - PF(S1G) ≥ 1,10
  - Erwartung(S1G) > 0
  - Netto S1 > 0
  - Zufallsrichtung p < 0,10 und kausales Timing-Placebo p < 0,10
  - Holm über die 4 Familien ≤ 0,20 (Block-Bootstrap)
  - kein negatives Jahr
  - Beta-Überschuss > 0 mit p < 0,10
  - Short nicht signifikant negativ
  - Berichtet werden zusätzlich DSR (Anzahl bekannter Versuche aus dem Register + 32) und S2
- **Überanpassungsdiagnose:** alle 32 Konfigurationen auf DEV-A und DEV-B mit Rangkorrelation.
- **Ergebnis** wird unabhängig vom Ausgang berichtet und im Experiment-Register protokolliert (`report --log`).

## Nachvollziehbarkeit

Ausgewählte Trades werden für das Dashboard-Replay und die GIFs exportiert, mit allen Kontextebenen, Range-Kerzen mit live
mitlaufendem Delta/Min/Max und Bubbles. Jeder exportierte Trade wird aus den Rohticks unabhängig nachgerechnet (Fill, Stop, Ausstieg,
Netto) und mit dem Lauf verglichen.
