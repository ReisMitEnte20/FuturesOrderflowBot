# Arbeitsbericht 25.12.2026 (Nachmittag und Abend) — GENESIS, Branch `feature/project-genesis`

Alle Zahlen netto nach Kosten, 1 MNQ, Kosten und Tickwert aus `config/`. Keine Orders, nichts scharf geschaltet, kein Merge nach
main. Reservierte Zeiträume (ab 2. Halbjahr 2024) wurden nicht gelesen.

## Kurzfassung

- **Die Engine ist jetzt im Dashboard** (Abschnitt 1). Sie zeigt alles in einem Bild:
  - VWAP, Vortag, Overnight und Vorwoche;
  - HVN-Zonen (1 Tag, 4 h, 60, 30, 15 min), LVN und das RTH-Volumenprofil mit POC und Value Area;
  - darunter die Ticks und die 4RxV-Kerzen mit **Delta, Min-Delta und Max-Delta, live Tick für Tick**.
  - Mit der Maus zoomst und verschiebst du, ein Klick springt an eine Stelle.
  - Jeden Trade kannst du anklicken und wie ein GIF abspielen.
- **6 neue GIFs (55–60) und 4 Dashboard-Bilder (61–64)** liegen im Download-Ordner `GENESIS_GIFs_2026-12-25` und auf F:
  (Abschnitt 2). In allen GIFs ist der VWAP eingezeichnet: als Linie oder, wenn er außerhalb des Bildes liegt, als Randmarke mit
  Abstand in Ticks.
- **Strategiesuche: keine Strategie hat bestanden** (Abschnitt 3).
  - **Studie 26** baut deine Idee mit allen Werkzeugen gleichzeitig: Kontext-Retest an einer der Quellen → Heavy Absorption →
    Live-Delta-Flip → Einstieg. Sie fällt schon in der Auswahl durch (2021/22).
  - **Studie 27** prüft dieselbe Abfolge nur mit dem Tagestrend: 2023/24 −119 USD, PF 0,91, durchgefallen.
  - Ich habe die Regeln nicht nachträglich aufgeweicht, bis etwas „geht“. Das wäre Kurvenanpassung, und der Test auf neuen Daten
    würde es wieder zeigen.
  - Eine Variante (Trend, 60 min halten) sah auf 2023/24 gut aus (PF 1,81), auf 2021/22 aber flach. **Studie 28** hat sie
    unverändert auf 2019/2020 geprüft, mit Daten, die diese Logik nie gesehen hat: 72 Trades, PF 0,98, −15,86 USD,
    **durchgefallen** (Abschnitt 3d). Die Auffälligkeit war Zufall.
  - **Studie 29** hat den bisher besten Kandidaten, Studie 7 K02 (Entwicklungsdaten +6.510 USD, PF 1,18), zum ersten Mal auf
    neuen Daten geprüft: 2019/2020 mit 255 Trades, PF 0,73, **−3.976 USD**, jedes Quartal negativ. **Durchgefallen**
    (Abschnitt 3e).
  - **Damit gibt es keinen Kandidaten mehr**, der außerhalb seiner Entwicklungsdaten besteht. Das ist ernüchternd, aber besser
    jetzt auf historischen Daten als später mit echtem Geld.
- **ES-Download ist fertig:** 1.914 Tage vollständig, 52 mit Lücken (nutzbar mit Lückenmaske), 17 Markt geschlossen, 2 Quelle
  ungültig. Beide Download-Monitore laufen (Abschnitt 4).
- Der Rechner war knapp an Arbeitsspeicher; der Schutz hat einen Lauf einmal gestoppt (Abschnitt 5).

## 1. Engine-Ansicht im Dashboard

**Öffnen:** `http://127.0.0.1:5899/backtesting?view=replay&gtr=S26` → links einen Trade anklicken → oben „Ansicht: Engine“
(„Klassisch“ ist die alte Ansicht). Die Engine-Ansicht gibt es für Trades mit Kontext-Export, also Studie 26. Ältere Studien
zeigen weiter die klassische Ansicht.

**Was du siehst** (gleiches Bild wie in den GIFs):

| Bereich | Inhalt |
|---|---|
| Oben: Tageschart 1 min | VWAP-Linie (nur Vergangenheit; sekundengenau, wo exportiert, sonst je Minute) und eine Randmarke „↑/↓ VWAP x (±n Ticks)“, wenn er außerhalb liegt. Dazu Vortag/Overnight/Vorwoche Hoch, Tief und Schluss, HVN-Zonen 1 Tag/4 h/60/30/15 min (von 15/30/60 min nur die frischesten), LVN, RTH-Profil mit POC und Value Area. Markiert sind ① Retest, ② Absorption, ③ Flip, Stop, Ziel, Einstieg und Ausstieg. |
| Mitte: Ticks | Jeder Trade in der Farbe des Aggressors (Kauf/Verkauf). Große Bubbles erscheinen nur über der Schwelle. Dazu die Flip-Linie, Einstieg, Stop und Ausstieg. |
| Unten: 4RxV-Kerzen | Je Kerze Δ, Min-Δ und Max-Δ. Die laufende Kerze ist gestrichelt, ihre Werte ändern sich mit jedem Tick. Die Delta-Skala zeigt den Bereich Min…Max, die Schwelle −Q und den aktuellen Punkt. Kennzeichen: R+A/R/A/F, Zellen der Heavy Absorption. |
| Rechts | Stand, Abfolge mit Live-Häkchen: Min-Δ ≤ −Q, Δ ≥ F, Kerze grün (Short gespiegelt). Kontext: Quellen, Konfluenz, Trendanteil, VPOC-Abstand. Ausführung: laufender Gewinn/Verlust, Netto, Nachrechnung. „Nächste Level (Abstand in Ticks)“ und die Zusammenfassung der Regel. |

**So sieht der Live-Flip aus:** Während der Flip läuft, steht oben „TICK FÜR TICK“. Du siehst, wie das Min-Delta der laufenden
Kerze erst unter −Q fällt (Absorption und Druck gegen dich) und das Delta dann ins Plus dreht. Jedes Häkchen springt genau bei
dem Tick um, an dem die Regel erfüllt ist.
- Beispiel Bild 61 (07.01.2021, Long, 6 Ticks vor dem Einstieg): Min-Δ steht bei −46, die Schwelle −27 ist erreicht ✓. Die Kerze
  ist grün ✓, Max-Δ +132. Das Delta steht aber noch bei −18, die Regel verlangt mindestens +1. Erst wenn es dreht, kommt der
  Einstieg.

Alle Zahlen kommen aus dem exportierten Trade. Der Export rechnet jeden Trade zweimal (Engine und eigene Tick-Schleife) und
vergleicht mit dem gespeicherten Ergebnis. Nichts ist geschätzt oder erfunden.

**Bedienung:**
- **Maus:**
  - Mausrad oben: Zoom um den Mauszeiger (2 min bis 8 h);
  - Mausrad in der Mitte: Breite des Tick-Fensters (10 s bis 20 min);
  - Ziehen: verschieben; Klick: zu dieser Zeit springen; Doppelklick: Ansicht zurücksetzen.
- **Tasten:** Leertaste = Start/Pause, ←/→ = ein Tick, Umschalt+←/→ = eine Minute.
- **Knöpfe:**
  - „wie GIF“ spielt mit dem Tempo der GIFs ab; „Auto“ wird um den Einstieg herum langsam;
  - 1×/5×/20×/100× feste Geschwindigkeit;
  - Sprünge zu den Phasen, „Flip ansehen ▶“;
  - Ebenen ein/aus: Zonen, Vortag/Overnight/Vorwoche, VWAP, RTH-Profil, Bubbles.

**Daten im Dashboard:** 385 Trades aus Studie 26:
- 41 Pilot-Trades (Jan.–März 2021);
- die beiden Trend-Konfigurationen `ANY·TREND·0.4·POS·R2` und `…·T60` über die ganze Entwicklungszeit 2021 bis Juni 2024.

Neu in der Trade-Liste ist das Auswahlfeld **„Regel“**. Dieselben Einstiege stehen unter R2 und T60 (anderer Ausstieg). Ohne
Auswahl zählen sie doppelt in der Summe, darauf weist ein Hinweis über der Liste hin.

**Prüfung:** Dashboard-Tests 387/387 grün (neu: Test für den Regel-Filter), Produktions-Build und Typprüfung fehlerfrei. Kein C#-Code geändert. Keine Order-Knöpfe;
die Ansicht liest nur.

## 2. GIFs und Bilder zum Prüfen

Alle GIFs stammen aus dem Studie-26-Piloten (Konfiguration `ANY·ANY·0.4·POS·T60`, Jan.–März 2021). Sie zeigen, wie die Engine
arbeitet. **Die Konfiguration selbst ist durchgefallen**; die drei Gewinner sind kein Beleg für einen Vorteil. Ich habe bewusst
drei Gewinner und drei Verlierer gewählt.

| Nr. | Tag | Setup | Ergebnis | Worauf achten |
|---|---|---|---|---|
| 55 | 03.03.2021 | HVN 15 min, Short | Zeitausstieg 60 min, +291,12 USD | Absorption an der Zone, dann Flip nach unten |
| 56 | 07.01.2021 | VWAP-Retest, Long | Zeitausstieg, +173,62 USD | VWAP-Linie und Randmarke, Flip-Häkchen |
| 57 | 23.02.2021 | LVN, Long | Zeitausstieg, +148,62 USD | LVN-Band, Delta-Skala der laufenden Kerze |
| 58 | 06.01.2021 | HVN 60 + 30 + 15 min, Long | Stop, −20,38 USD | Konfluenz von drei Zonen hilft hier nicht |
| 59 | 15.03.2021 | Vortag + VWAP + HVN, Long | Stop, −15,88 USD | drei Quellen gleichzeitig, trotzdem Stop |
| 60 | 12.02.2021 | 4 Quellen, gegen den Trend, Short | Stop, −17,38 USD | gegen den Tagestrend, Anlass für Studie 27 |
| 61 | – | Dashboard, Engine, 6 Ticks vor dem Flip | – | Live-Häkchen noch offen |
| 62 | – | Dashboard, Engine, nach dem Ausstieg | – | Netto und Nachrechnung rechts |
| 63 | – | Dashboard, klassische Ansicht | – | zum Vergleich |
| 64 | 17.05.2023 | Dashboard, Engine, Trend-Trade mit Regel-Filter T60 | Zeitausstieg, +162,62 USD | 171 Trades nur dieser Regel, ohne Doppel |

`LIESMICH_Pruefanleitung.txt` im selben Ordner hat einen Abschnitt zu 55–64.

## 3. Strategiesuche

### 3a. Studie 26 — alle Werkzeuge gleichzeitig

- **Abfolge:**
  1. Retest von außen an einer Kontextquelle: Vortag, Overnight, Vorwoche, VWAP, HVN 1 Tag/4 h/60/30/15 min oder LVN.
  2. Heavy Absorption in der Zone.
  3. Live-Delta-Flip in den nächsten 1–3 Kerzen: Min-Δ ≤ −Q, dann Δ ≥ F, Kerze grün (Short gespiegelt).
  4. Einstieg Markt +100 ms.
- VPOC wird gemieden, der Stop liegt am Extrem der Flip-Kerze − 4 Ticks.
- 32 Konfigurationen in 4 Familien, vor dem ersten Lauf eingefroren (Commit `8f783809`).
- **Ergebnis:** Auf 2021/22 erreicht keine Konfiguration ≥ 150 Trades bei PF ≥ 1,10, damit **durchgefallen in der Auswahl.**
  - Beste: `ANY·TREND·0.4·POS·R2` mit 116 Trades, PF 1,30, +355,92 USD.
- **Diagnose:** 2021/22 und 2023/24 laufen gegeneinander.
  - Rangkorrelation je Familie: −0,74 / −0,94 / −1,00.
  - 2022 ist in allen Varianten negativ, 2023/24 sind die Varianten mit 60 min Haltedauer positiv.
  - Das ist Regime-Abhängigkeit, kein stabiler Vorteil.

### 3b. Studie 27 — dieselbe Abfolge nur mit dem Tagestrend

- **Hypothese:** Studie 26 verliert nur gegen den Trend.
  - Zusätzlicher Filter: Seit Handelsbeginn lag der Kurs mindestens 50 bzw. 67 % der Minuten auf der Trade-Seite des VWAP.
  - Ziele 1,5R/2R/3R.
  - 24 Konfigurationen, eingefroren in Commit `539b0063`.
- **Auswahl 2021/22:** `ANY·T50·0.4·POS·R3` mit 158 Trades, PF 1,29, +524,96 USD.
- **Test 2023 bis Juni 2024: 89 Trades, PF 0,91, −119,32 USD, 9 von 10 Kriterien verfehlt: durchgefallen.**
  - 2023: −141,46 USD; 1. Halbjahr 2024: +22,14 USD.
  - Alle 6 Varianten der Familie sind 2023/24 negativ.
- Prüfung der Wiederverwendung: An allen 886 Tagen ergeben die 4 mit Studie 26 identischen Konfigurationen exakt die gespeicherten
  Trades.

**Einordnung:**
- Studien 26 und 27 sind zusammen 56 Varianten der Idee „alle Kontextquellen + Heavy Absorption + Live-Delta-Flip“.
- Auf 2021/22 sieht vieles gut aus (Studie 27: alle 24 positiv), auf 2023/24 bricht es weg. Das gleiche Muster hatten die Studien
  21–25.
- Gezählte Tests bisher: 140, konservativ 170. Je mehr Varianten, desto höher die Hürde für einen echten Treffer.
- Der bisher beste Kandidat, Studie 7 K02, ist inzwischen auf neuen Daten durchgefallen (Abschnitt 3e).

### 3c. Trade-Export fürs Dashboard

- **344 neue Trades** aus 2 Konfigurationen über die ganze Entwicklungszeit.
  - Jeder Trade ist doppelt nachgerechnet (Engine neu und eigene Tick-Schleife): 344/344 identisch mit dem gespeicherten Lauf.
  - Mit dem Piloten sind es 385 Trades.

| Regel (S1G) | 2021/22 | 2023 bis Juni 2024 |
|---|---|---|
| `ANY·TREND·0.4·POS·R2` | 116 Trades, PF 1,30, +355,92 USD | 57 Trades, PF 0,84, −131,66 USD |
| `ANY·TREND·0.4·POS·T60` | 114 Trades, PF 1,03, +47,68 USD | 57 Trades, PF 1,81, +715,84 USD |

**Achtung, Falle:** T60 sieht auf 2023/24 gut aus.
- Auf 2021/22 war die Variante aber flach (PF 1,03); die Auswahlregel hat sie deshalb nicht gewählt.
- Sie jetzt nachträglich zu nehmen, wäre Rosinenpicken: 57 Trades, ausgesucht nach 170 gezählten Tests.
- Ohne Freigabe für die Validierungsdaten blieb nur der Block 2019/2020, den die Studie-26-Bausteine nie gerechnet hatten.
  Genau das hat Studie 28 gemacht (Abschnitt 3d).

### 3d. Studie 28 — Gegenprobe der 60-min-Regel auf 2019/2020

- **Aufbau:**
  - eine einzige Hypothese, die Regel unverändert aus Studie 26;
  - 418 vollständige Tage 2019/2020;
  - Gate vorab eingefroren und gepusht (Commit `9f076e91`), bevor irgendetwas lief.
- **Gleichheitsprüfung vorab:** 8 DEV-Tage, 6 Trades, alle identisch mit den gespeicherten Studie-26-Trades.
- **Ergebnis: 72 Trades, PF 0,98, −15,86 USD (S1G); mit 2 Ticks Slippage −116,66 USD. 8 von 10 Kriterien verfehlt:
  durchgefallen.**
  - 2019: +77,12 USD (26 Trades); 2020: −92,98 USD (46 Trades).
  - Timing-Placebo p 0,85: Derselbe Trade 1–30 min später verdient im Mittel mehr (+89 USD). Der Flip-Zeitpunkt bringt also
    nichts.
- Die R2-Variante (nur beschreibend) war 2019/2020 leicht positiv (+119 USD), 2023/24 aber negativ. Über alle Blöcke sind das
  rund 8 USD pro Monat, also bedeutungslos.
- **Folge:** Die Familie „Kontext + Heavy Absorption + Live-Delta-Flip“ ist mit 57 Varianten in drei Studien geschlossen. Es gibt
  keinen Antrag auf die Validierungsdaten.

### 3e. Studie 29 — der beste Kandidat K02 auf neuen Daten

- **K02:** „Trendtag-Pullback an den RTH-VWAP → halten bis 15:59“ aus Studie 7.
  - Entwicklungsdaten 2021 bis Juni 2024: 552 Trades, PF 1,18, +6.510 USD.
  - Das Gate hatte K02 damals knapp verfehlt; außerhalb dieser Daten war es nie geprüft.
- **Aufbau wie Studie 28:**
  - eine Hypothese, Regel unverändert;
  - eingefroren und gepusht vor jedem Lauf (Commit `5f47564c`);
  - 1-min-Cache für 2019/2020 neu gebaut (418 Tage, Balkensummen = Tick-Summen geprüft);
  - Gleichheitsprüfung vorab: 13 Trades, identisch mit Studie 7.
- **Ergebnis: 255 Trades, PF 0,73, −3.975,90 USD; mit 2 Ticks Slippage −4.180,40 USD. 9 von 11 Kriterien verfehlt:
  durchgefallen.**
  - 2019: −625,56 USD; 2020: −3.350,34 USD. Jedes der sechs Quartale ist negativ.
  - Die Zufallsrichtung schneidet in allen 20 Ziehungen besser ab. Die Richtung von K02 war 2019/2020 also aktiv falsch.
  - Größter Rückgang 4.205 USD.
- **Folge:** K02 ist verworfen. Sein Gewinn 2021–2023 war ein Regime-Effekt.
  - Studie 24 zeigte einen ähnlichen Vorzeichenwechsel beim Intraday-Momentum.
  - Ohne einen vorab bekannten Regime-Schalter ist so etwas nicht handelbar.

## 4. Daten und Download

- **ES ist komplett:** 1.985 geplante Tage.
  - 1.914 vollständig;
  - 52 mit Lücken, nutzbar mit Lückenmaske, wie von dir entschieden;
  - 17 Markt geschlossen;
  - 2 Quelle ungültig, u. a. 24.12.2019.
- **Ursache der Unterbrechung:** Trades außerhalb der Session haben den ganzen Lauf angehalten. Jetzt gilt das als Fehler nur für
  diesen einen Tag (Commit `05f49515`).
- **NQ:** 1.917 vollständig, 49 mit Lücken, 17 Markt geschlossen, 1 Quelle ungültig, 1 Tag ohne Trades von der Quelle (2026,
  reservierter Zeitraum, nicht angefasst).
- **Monitore:** ES `http://127.0.0.1:5912`, NQ `http://127.0.0.1:5911`.
  - Der ES-Monitor zeigt „GESTOPPT“ mit 9 offenen Tagen. Das sind Problemtage, die noch nicht als stabil bestätigt sind; der Lauf
    selbst ist fertig.
  - Ein neuer Versuch geht über „Starten“ im Monitor. Ich habe ihn nicht gestartet, weil du die Tage so nutzen wolltest.

## 5. Arbeitsspeicher

- Der Speicherschutz pausiert unter 25 % freiem Speicher (≈ 8,6 GB) und bricht unter 15 % ab. Den ersten Lauf von Studie 27 hat
  er bei 4,9 GB frei abgebrochen.
- **Große Verbraucher:** `aces.exe` (~4 GB), ATAS und viele doppelte Hilfsserver alter Claude-Code-Chats (zusammen ~3 GB).
- Ich habe nur meine eigenen Prozesse beendet (Browser für die GIFs, Backend, Vite). Danach lief der Rest in kleineren Teilen mit
  Tages-Checkpoints, ohne Datenverlust.
- **Tipp:** Alte Claude-Code-Chats und -Fenster schließen. Das gibt etwa 3 GB frei, und Tests laufen dann parallel schneller.

## 6. Nicht geschafft / offen

- Die **ABUB-GIFs** sind nicht gerendert. Die Daten für 4 Trades sind extrahiert und 10/10 nachgerechnet, das Rendern fehlt.
- **Engine-Ansicht für ältere Studien:** Dafür muss der Kontext (VWAP, Level, Zonen) für diese Trades nachexportiert werden.
- **ES als eigener Markt:** Die Tick-Parameter (Absorption, Delta-Schwellen, Stop-Abstände) müssen auf die Volatilität von ES
  skaliert werden. Erst dann ist ein ES-Test fair.
- **Validierung (2. Halbjahr 2024)** bleibt zu. Es gibt keinen Kandidaten: Die T60-Variante ist in Studie 28 durchgefallen, K02 in
  Studie 29.
- **Wie weiter?** Die Muster der letzten Studien sind eindeutig: Was in einem Zeitblock verdient, verliert im nächsten.
  - Sinnvoll wäre als Nächstes, Regime ausdrücklich zu messen (Volatilität, Trend- gegen Rücklauf-Tage) und erst dann Regeln
    je Regime vorab festzulegen.
  - Prüfen müsste man sie auf ES und auf neuen Daten.
  - Das ist eine neue Forschungsrichtung und braucht deine Entscheidung.

## 7. Commits (Branch `feature/project-genesis`)

| Commit | Inhalt |
|---|---|
| `05f49515` | Download: Trades außerhalb der Session sind ein Tagesfehler |
| `8f783809` | Studie 26 vorregistriert und eingefroren |
| `539b0063` | Studie 27 eingefroren vor dem ersten Ergebnislauf |
| `1a9188c7` | Dashboard: Engine-Ansicht für Research-Trades |
| `ed60f2e2` | Studie 26 Ergebnis, Trade-Exporter, Register |
| `add0e247` | Studie 27 Ergebnis, Register |
| `6da4ee28` | Dashboard: Regel-Filter in der Trade-Liste; Abendbericht |
| `9f076e91` | Studie 28 eingefroren vor jedem Lauf |
| `822bd032` | Studie 28 Ergebnis, Register, Bericht ergänzt |
| `5f47564c` | Studie 29 eingefroren vor jedem Lauf |
| (dieser Commit) | Studie 29 Ergebnis, Register, Bericht ergänzt |

## Sicherheit

- Keine Orders, nichts scharf geschaltet, kein ATAS-Neustart.
- Keine Änderung an PULSE, an eingefrorenen Referenzen oder an Live-Dateien.
- Keine reservierten Daten gelesen, kein Merge nach main.
- Keine Marktdaten, DLLs oder Kontodaten im Repository.
