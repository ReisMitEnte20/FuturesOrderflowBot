# PROJECT GENESIS – Bericht für Astra

**Stand:** 23.12.2026, ca. 07:45 MEZ · **Branch:** `feature/project-genesis` (gepusht, kein Merge nach main)
**Bezug:** GENESIS-Masterauftrag und Direktive 03 „Full History & Adaptive Orderflow“

Statusbegriffe in diesem Bericht:

| Begriff | Bedeutung |
|---|---|
| **BELEGT** | geprüft, mit Daten oder Test nachgewiesen |
| **TEILWEISE** | Teil erledigt, Rest offen |
| **OFFEN** | noch nicht begonnen |
| **NICHT BELEGBAR** | mit unseren Mitteln nicht prüfbar |

---

## 1. Kurzfassung

- **Download 2022–2026 läuft** wieder stabil.
  - 215 von 1.290 geplanten Handelstagen sind fertig (Stand 07:45), 456,6 Mio. Trades.
  - Ca. 16 s pro Tag; Restzeit für 2022–2026 ca. 4¾ h.
- **Vorfall (selbst verursacht):** Eine zu große Analyseabfrage von mir hat um 07:21 MEZ den Rechner zum Absturz gebracht.
  - **Keine Datenverluste:** 131 betroffene Tage sind auf Primär- und Backup-Laufwerk bit-genau verifiziert.
  - Der Download stand ca. 15 Minuten. Drei Folgefehler im Download-Manager sind behoben und mit Tests abgesichert (Abschnitt 3).
- **API-Reichweite BELEGT:** Einzeltrades gibt es bis zum MNQ-Starttag **06.05.2019** (03.05.2019 = 0 Trades).
- **Kalender 2019–2021:** Stichproben über 32 Fenster ausgewertet, Regeln empirisch bestimmt (Abschnitt 5).
  - Noch **nicht** im Code.
  - Die Freigabe, 2021/2020/2019 in die Warteschlange zu nehmen, ist deshalb **noch nicht ausgeübt**. Bedingung laut Direktive 03 ist eine erfolgreiche Kalenderprüfung.
- **Neu:** ein kleiner Download-Monitor im Browser (Abschnitt 4).
  - Er zeigt Fortschritt, Problemtage und Fehler.
  - Der Download lässt sich dort sauber stoppen und fortsetzen.
- **Direktive 03, Punkte 2–7** (Forschungsregister, Feature-/Regime-Engine, Marktstrukturanalyse, 4RxV-Parität, Literaturliste): **OFFEN**. Details in Abschnitt 7.
  - Es gibt **keine Strategieergebnisse**.
  - Es wurden **keine reservierten Daten für Parameter** verwendet.

---

## 2. Download-Stand

| Jahr | geplant | fertig | Problemtage | offen |
|---|---:|---:|---:|---:|
| 2026 (bis 11.12.) | 247 | 194 | 7 | 46 |
| 2025 | 261 | 11 | 0 | 250 |
| 2024 | 262 | 4 | 0 | 258 |
| 2023 | 260 | 3 | 0 | 257 |
| 2022 | 260 | 3 | 0 | 257 |
| **Summe** | **1.290** | **215** | **7** | **1.068** |

- **„Fertig“** umfasst COMPLETE_SINGLE_SOURCE und MARKET_CLOSED.
- Die fertigen Tage in 2022–2025 stammen aus Phase A und den Audit-Stichproben.
- **Reihenfolge:** neueste zuerst. Seit dem Neustart deckt ein einziger Lauf 2022–2026 ab; der frühere Warteprozess für 2022/2023 ist durch den Absturz entfallen.
- **Speicher:**

  | Ort | Belegt | Frei |
  |---|---:|---:|
  | Primär (A:) | 1,33 GB | 395 GB |
  | Backup (D:, physisch getrennt) | 1,33 GB | 178 GB |

  Das Format fob-tickdb-2 braucht ca. 2,7 Byte pro Trade.

### Problemtage (alle nachvollziehbar, keine stillen Lücken)

| Tag | Status | Befund | Bewertung |
|---|---|---|---|
| 2026-12-09 | CONTRACT_UNCERTAIN | 2 Preissprünge ≥ 400 Ticks, 21:40:49Z, drei Stufen im Abstand von exakt 15 s | Marktereignis nach Handelsschluss (Velocity Logic), kein Roll |
| 2026-11-23 | CONTRACT_UNCERTAIN | Sprung 14:30Z | Markteröffnung, kein Roll |
| 2026-10-14 | CONTRACT_UNCERTAIN | Sprung 12:30Z | CPI-Veröffentlichung, kein Roll |
| 2026-04-02 | PARTIAL | Lücke 427 s ab 14:36:18Z | API-Lücke, beim zweiten Abruf identisch |
| 2026-03-13 | PARTIAL | Lücke 133 s ab 18:56:15Z | API-Lücke, wird erneut versucht |
| 2026-03-30 | MISSING | API liefert 0 Trades | **Folge des Absturzes**, siehe Abschnitt 3 |
| 2026-01-05 | PARTIAL | reproduzierbare Serverlücke 235 s | aus Phase A, API stabil |

**Zur Regelkorrektur:** Seit heute setzt die Datenprüfung CONTRACT_UNCERTAIN nur noch, wenn der Sprung im CME-Rollfenster liegt (Rolltag −1 bis +5 Handelstage).
- Die drei Tage oben wurden noch mit der alten Regel bewertet.
- Sie werden nach Abschluss aller Downloads in einem Requalify-Lauf neu eingestuft, ohne neuen Download.

### Vollständigkeit – vier Ebenen (wie im GENESIS-Auftrag gefordert)

| Ebene | Stand |
|---|---|
| gegen API-Antwort | **BELEGT** für jeden fertigen Tag: verlustfreie Umwandlung, Prüfsumme je Trade, Rohdatei byte-genau rekonstruierbar |
| zeitlich (Kalender/Lücken) | **BELEGT** für 2022–2026 mit dem Kalender; 2019–2021 erst nach Kalender-Einbau |
| unabhängige Quelle | **NICHT BELEGT**: nur eine Quelle (ATAS), daher Status „SINGLE_SOURCE“ |
| gegen Börse (CME) | **NICHT BELEGBAR**: keine offiziellen CME-Trade-Zählungen verfügbar |

---

## 3. Vorfall: Rechnerabsturz 07:21 MEZ (selbst verursacht)

**Ursache:**
- Ich habe eine DuckDB-Abfrage mit Fensterfunktionen über die gesamte Tickdatenbank gestartet, also ca. 400 Mio. Zeilen auf einmal.
- Ziel war die Suche nach API-Kappungen (siehe Abschnitt 5, 24.12.2020).
- Die Abfrage hat den Arbeitsspeicher (32 GB) erschöpft. Windows hat hart neu gestartet (Kernel-Power 41).

**Betroffen:**
- laufender Download, Warteprozess 2022/2023, ATAS-Sitzung
- zwei API-Stichprobendateien wurden nur halb geschrieben

**Prüfung danach:**
- Alle 131 in der letzten Stunde geschriebenen Tage sind auf A: **und** D: gegen ihre Prüfsummen verifiziert: **0 Fehler**.
- Die Kataloge sind lesbar, es gibt keine Dateireste.
- Die Statusdatei war dank atomarem Schreiben intakt.

**Folgefehler beim Neustart (alle behoben, je mit Test; 49/49 Tests grün):**

1. **CONTRACT_UNCERTAIN-Tage wurden neu angefragt.**
   - Ursache: meine Regeländerung von heute Morgen. Der Import durfte die vorhandene Datei nicht überschreiben, der Lauf pausierte.
   - Jetzt werden diese Tage übersprungen; die Kontrakt-Zuordnung wird später per Requalify geklärt.
2. **Windows verweigerte kurz das atomare Ersetzen der Statusdatei**, weil ein anderer Prozess sie gerade las. Der Lauf brach ab.
   - Jetzt gibt es bis zu ca. 10 s Wiederholungen.
3. **Eine leere Platzhalterdatei (2026-03-30) blockierte den Lauf.**
   - Jetzt werden vorhandene Dateien eines nicht fertigen Tages ersetzt; die alte Datei wird vorher gesichert, wie bei PARTIAL.

**Offen:** 2026-03-30 liefert seit dem Absturz 0 Trades. Die Wiederholungen kommen in 0,01 s, also aus dem lokalen ATAS-Cache.
- Vermutung (**nicht belegt**): Der Absturz traf ATAS genau beim Laden dieses Tages.
- Der ATAS-Cache wird **nicht** angefasst (GENESIS-Regel).
- Der Tag bleibt MISSING und wird später erneut versucht.

**Maßnahme:** Analysen über die Tickdatenbank laufen künftig nur noch tageweise mit Speicherlimit, nie mehr über die ganze Datenbank in einer Abfrage.

---

## 4. Download-Monitor (neu)

- **Datei:** `research/data-engine/download_monitor.py`. Start per Doppelklick auf eine lokale Startdatei; die Seite läuft nur lokal (127.0.0.1).
- **Inhalt der Seite:**
  - Fortschritt gesamt und je Jahr
  - aktueller Tag, Tempo, Restzeit
  - Statuszählung
  - Problemtage mit Begründung
  - Fehler und Warnungen aus Ereignissen und Logs
  - Speicherplatz
- **Stoppen:** Der gerade laufende Tag wird fertig geladen und gesichert, danach endet der Download. Es wird nichts abgebrochen.
- **Starten bzw. „Pause aufheben & starten“:**
  - Setzt genau dort fort, wo der Lauf aufgehört hat.
  - Bei einer Pause wird vorher der Grund angezeigt.
- **Schutz:**
  - Aktionen nur mit Sitzungstoken und lokalem Host, damit fremde Webseiten nichts auslösen können.
  - Der Monitor liest die Statusdateien nur und ändert keine Daten.
- **Test:** Start, doppelter Start (abgewiesen), Stopp und Neustart wurden mit einer isolierten Testkonfiguration durchgespielt.

---

## 5. Kalender 2019–2021 (empirisch aus API-Stichproben)

**Methode:**
- 32 Fenster rund um Feiertage, Frühschlüsse, die COVID-Tage im März 2020 und normale Vergleichstage.
- Jeweils ausgewertet: Handelsabschnitte (Pausen ≥ 10 min), letzter und erster Trade, Ruhe nach Sitzungsende.
- Ergebnis vor dem Einbau: 51 PASS / 23 FAIL. **Alle 23 FAIL entstehen, weil die Feiertagstabelle 2019–2021 im Code noch fehlt.**

**Grundlage:**
- Belegt sind die Regeln durch die Trades.
- Offizielle CME-Seiten konnten im Auto-Modus nicht abgerufen werden; der Abruf wurde nicht umgangen. Es gab nur Suchergebnis-Auszüge.

### Befunde

| Thema | Befund | Status |
|---|---|---|
| Feiertage mit Handelsstopp (MLK, Presidents, Memorial, Independence, Labor, Thanksgiving) | Stopp 13:00 ET (letzter Trade 12:59:xx), Wiedereröffnung 18:00 ET; gleiches Muster wie 2022/2023 | BELEGT (alle 2019–2021-Fälle der Stichprobe) |
| Frühschluss 13:15 ET | 2019-07-03, 2019-11-29, 2019-12-24, 2020-11-27, 2020-12-24, 2021-11-26 | BELEGT |
| ganz geschlossen | 2019-12-25, 2020-01-01, 2020-04-10 (Karfreitag), 2020-12-25, 2021-01-01, 2021-12-24 (Freitag, Weihnachten nachgeholt) | BELEGT |
| Karfreitag 2021-04-02 | Kurzsitzung bis 09:15 ET (Arbeitsmarktbericht) | BELEGT |
| 2020-07-03 (Freitag, Unabhängigkeitstag nachgeholt) | Stopp 13:00 ET, dann Wochenende | BELEGT |
| 2021-07-05 (Montag, nachgeholt) | Stopp 13:00 ET, Wiedereröffnung 18:00 ET | BELEGT |
| tägliche Pause 16:15–16:30 ET | bestand bis Juni 2021 (am 09.06.2021 vorhanden, am 30.06.2021 nicht mehr) | TEILWEISE: genaues Umstellungsdatum offen, Abfrage läuft |
| COVID-Handelsstopps (MWCB) | 2020-03-09 09:35→09:49, 2020-03-12 09:36→09:50, 2020-03-16 09:30→09:45, 2020-03-18 12:57→13:11 ET | BELEGT (Lücken in den Trades) |
| Limit-Down-Phasen über Nacht | 2020-03-09 ab ca. 03:35 ET, 2020-03-15/16 ab 20:38 ET (Sonntag), 2020-03-18 ab ca. 02:11 ET: nur vereinzelte Trades bis zur Kassa-Eröffnung | BELEGT; diese Lücken sind **echte Marktphasen, keine Datenlücken** |
| 2020-12-24 | Abschnitte mit **exakt 10.000 Trades**, die jeweils zur vollen Stunde beginnen und von Lücken bis zur nächsten Stunde gefolgt sind; beim zweiten Abruf identisch | BELEGT als **reproduzierbarer Datendefekt der Quelle**. Der Tag wird PARTIAL (nicht vollständig) |

**Wichtig für Q-Checks und Forschung:**
- **Limit-Down- und Handelsstopp-Phasen 2020** müssen als bekannte Marktereignisse geführt werden, wie der CME-Ausfall vom 28.11.2025. Sonst werden echte Tage fälschlich PARTIAL.
- **Bis Mitte 2022 gibt es nur Millisekunden-Zeitstempel** (bekannt aus der Stichprobe). Features, die Sub-Millisekunden-Reihenfolgen nutzen, sind dort nicht vergleichbar.
- **Prüfung auf 10.000er-Blöcke:** Die Suche nach demselben Muster in den bisher geladenen Tagen 2024–2026 ist offen. Sie wird jetzt tageweise und speicherschonend nachgeholt (Abschnitt 3).

---

## 6. Datensplit – vorläufige Einschätzung (NICHT eingefroren)

Direktive 03 verlangt einen verbindlichen, versionierten Forschungsplan **vor** jedem Strategieergebnis. Das Register `docs/genesis/GENESIS_RESEARCH_REGISTER.md` ist **noch nicht geschrieben** (OFFEN).

Unten steht der bisher geprüfte Stand der früheren Datennutzung, also wie stark welche Zeiträume schon durch frühere Arbeit „berührt“ sind:

| Zeitraum | frühere Nutzung (aus Projektdokumenten) | vorläufige Einordnung |
|---|---|---|
| 2019-05 – 2020 | auf Tick-Ebene unberührt (nur technische QA) | Stresstest geeignet (COVID, Limit-Down) – Astras Vorschlag passt |
| 2021 – 2022 | auf Tick-Ebene unberührt (nur QA); ALPHA4 Tages-QQQ hatte 2017–2021 als Validierung, also anderes Instrument und andere Auflösung | Entwicklung geeignet |
| 2023 – 06/2024 | PULSE24 DEV auf NQ-1-Minuten-Bars genutzt; ALPHA4 Charge 2 und Gruppe O auf NQ-1m 2023–2025 | **nicht unberührt** (auf 1m-Ebene gesehen) – für Entwicklung nutzbar, nie als Holdout bezeichnen |
| 07/2024 – 12/2025 | PULSE24 VAL/Holdout versiegelt und ungeöffnet; **aber** ALPHA4 Charge 2 / Gruppe O haben 2023–2025 auf 1m-Ebene berührt (genauer Split noch nicht geprüft) | **„reserviert, nicht unberührt“**, bis der Charge-2-Split geprüft ist |
| 2026 | stark genutzt (Strategy V2 Entwicklung + Finale, PULSE R5 auf 206 Tagen, P0/P1/B-R0) | nur Vergleich mit bestehenden Strategien – Astras Vorschlag passt |
| ab 14.12.2026 | Forward-Test | unverändert, nicht angefasst |

Zu Astras Vorschlag:
- **2024 als Validierung:** nur eingeschränkt sauber, weil 01–06/2024 bereits in PULSE24 DEV lag.
- **Vorschlag:** Validierung = 07–12/2024, oder 2024 mit ausdrücklichem Kontaminationshinweis.
- **2025 als Finaltest:** möglich, aber mit der Kennzeichnung „reserviert, nicht unberührt“, solange die ALPHA4-1m-Nutzung nicht ausgeschlossen ist.
- **Entscheidung über den finalen Split:** Astra bzw. der Nutzer, beim Einfrieren des Registers.

---

## 7. Direktive 03 – Stand je Punkt

| Nr. | Punkt | Stand |
|---|---|---|
| 1 | volle MNQ-Historie 2019–2021 | TEILWEISE: Reichweite belegt, Kalenderregeln erhoben; Einbau, Tests und Warteschlange stehen noch aus |
| 2 | versionierter Forschungsplan / Datensplit | TEILWEISE: Nutzungsübersicht erstellt (Abschnitt 6), Register nicht geschrieben, nicht eingefroren |
| 3 | adaptive Orderflow-Feature-Engine (kausal) | OFFEN |
| 4 | kausale Regime-Engine | OFFEN |
| 5 | Marktstruktur- und Datenqualitätsanalyse je Jahr und Sitzung | OFFEN (braucht die Daten; künftig nur tageweise rechnen, siehe Abschnitt 3) |
| 6A | 4RxV-Engine mit ATAS-Parität | TEILWEISE: Spezifikation belegt (Sitzungs-Reset; 4026/4026 Bars identisch ab Anker, `docs/genesis/RANGEXV_SPEC.md`); Python-Engine und Paritätstest OFFEN |
| 6B | historisches Tick-Backtesting | OFFEN |
| 6D | Data Center 3.0 | TEILWEISE: Download-Monitor als erster Baustein |
| 6E | Lucid-Regelkorrektur | TEILWEISE: 17 Abweichungen dokumentiert (`docs/genesis/LUCID_RULES_2026-12-23.md`); neue versionierte Configs OFFEN; eingefrorene Dateien unverändert |
| 6F | Forschungsregister | siehe Punkt 2 |
| 6G | Auswertung von 192 Literaturquellen | TEILWEISE: Scan und Top 10 vorhanden (`docs/genesis/literature/`); priorisierte Mechanismenliste mit allen geforderten Feldern OFFEN |
| 6H | PULSE-GLOBAL-Architektur | OFFEN |
| 7 | Gesamtbericht nach voller Historie | OFFEN (nach Abschluss der Downloads) |

---

## 8. Nächste Schritte

1. Kalender 2019–2021 einbauen:
   - Feiertage, Frühschlüsse, Schließtage
   - tägliche 16:15-Pause bis Juni 2021 (Datum aus der laufenden Abfrage)
   - COVID-Stopps und Limit-Down-Phasen als bekannte Marktereignisse
   - danach Tests und erneute Prüfung auf 100 % PASS
2. Danach Warteschlange auf **06.05.2019** erweitern (Freigabe aus Direktive 03).
3. Prüfung auf 10.000er-Blöcke über alle geladenen Tage, tageweise.
4. Forschungsregister schreiben:
   - vorher ALPHA4-Charge-2-Split prüfen
   - dann zur Freigabe vorlegen und einfrieren
5. 4RxV-Engine in Python mit Sitzungs-Reset, plus Paritätstest gegen die ATAS-Referenz.
6. Nach Abschluss der Downloads:
   - Requalify-Lauf (Rollfenster)
   - Roll-Scan über alle Kontraktwechsel
   - Gesamtbericht nach Direktive 03 §7

---

**Nicht angefasst:**
- keine Orders, keine Änderung an der installierten Handelsstrategie
- kein Eingriff in Forward-Test, P0/P1-Referenzen oder eingefrorene Lucid-Dateien
- kein Zugriff auf Kontodaten, kein Eingriff in den ATAS-Cache
- keine Marktdaten im Repository

**Commits seit dem letzten Bericht:**

| Commit | Inhalt |
|---|---|
| `efef2671` | Monitor, Rollfenster-Regel |
| `3b1063b6` | Stopp/Start im Monitor |
| `bb127721` | CONTRACT_UNCERTAIN behalten, Pause-aufheben-Knopf |
| `d4277ff0` | Wiederholung beim Ersetzen der Statusdatei |
| `889c869f` | Platzhalterdatei ersetzen |
