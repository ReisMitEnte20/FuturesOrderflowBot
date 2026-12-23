# CME-Kalender-Verifikation (PROJECT GENESIS)

Stand: 2026-12-23 · Status: **VORSCHLAG**. Keine produktive Datei wurde verändert.
Geprüft wurden `research/data-engine/globex.py` (Feiertagstabelle) und `config/calendars/cme-equity-rolls.json`.

Neue Dateien:

- `docs/genesis/calendar/cme-equity-rolls.proposed.json`: Rollkalender H19–Z28 mit Quelle je Eintrag
- `docs/genesis/calendar/cme-globex-calendar.proposed.json`: Globex-Kalender 2022–2027 für Equity-Futures, Sommerzeit-Umstellungen USA/EU und bekannte Störungen
- `docs/genesis/calendar/CALENDAR_VERIFICATION.md`: dieser Bericht

## 1. Zugang zu den Quellen und Grenzen

- `cmegroup.com` hat automatisierte Abrufe mit **HTTP 403** abgelehnt oder ist in einen **Timeout** gelaufen (geprüft 2026-12-23). Das betraf direkte Abrufe und das Fetch-Werkzeug gleichermaßen.
- Offizielle CME-Texte habe ich deshalb über **Snapshots des Internet Archive** gelesen. Die Original-URL bleibt jeweils gleich, der Zeitstempel steht in der JSON-Quelle. Abrufdatum aller Quellen: 2026-12-23.
- Ab der Mitte der Recherche hat der Auto-Modus-Klassifizierer der Sitzung **weitere Archiv-Downloads blockiert**. Die übrigen CME-Dokumente für 2024–2027 kenne ich daher nur als **Suchmaschinen-Auszug** (Status `OFFICIAL_EXCERPT`) oder gar nicht. Für diese Fälle habe ich nichts geraten, sondern sie als `SECONDARY` oder `UNVERIFIED` markiert.
- Einträge mit dem Status `SECONDARY` stammen überwiegend aus der vorhandenen Repo-Datei `config/calendars/cme-equity-holidays.json` (DTN IQFeed, Ironbeam, AMP). Ich habe sie **nicht erneut geprüft**.

Verifikationsstufen, die in beiden JSON-Dateien verwendet werden:

| Status | Bedeutung |
|---|---|
| `VERIFIED_OFFICIAL` | Offizielles Dokument im Volltext gelesen, ggf. über einen Archiv-Snapshot |
| `OFFICIAL_EXCERPT` | Offizielle CME-Quelle, aber nur als Suchauszug gesehen |
| `OFFICIAL_DATE_ONLY` | Offizielles Dokument belegt den Feiertag, aber nicht die Equity-Zeiten |
| `SECONDARY` | Nur Broker- oder Datenanbieter-Quelle |
| `UNVERIFIED` | Nur aus einer Regel abgeleitet, oder die Quellen widersprechen sich |

## 2. Zählung

| Bereich | VERIFIED_OFFICIAL | OFFICIAL_EXCERPT | OFFICIAL_DATE_ONLY | SECONDARY | UNVERIFIED | Summe |
|---|---|---|---|---|---|---|
| Rollkalender (H19–Z28) | 39 | 0 | 0 | 0 | 1 (M27 lastTradeDate) | 40 |
| Feiertage 2022–2027 | 10 | 6 | 2 | 35 | 20 | 73 |
| Sommerzeit USA/EU 2022–2027 | 12 | 0 | 0 | 0 | 0 | 12 |

Die 10 offiziell gelesenen Feiertagseinträge sind:

- 2023: Memorial Day, Juneteenth, 3. Juli, 4. Juli, Labor Day, Thanksgiving, Tag nach Thanksgiving und 25.12.
- 2024-01-01
- 2025-01-09 (Trauertag für Jimmy Carter)

## 3. Rollkalender

### 3.1 Konvention: zwei Epochen

Die offizielle CME-Seite „Equity Index Roll Dates“ (https://www.cmegroup.com/trading/equity-index/rolldates.html) zeigt zwei unterschiedliche Regeln.

| Epoche | Wortlaut der CME | Ergebnis | Belegt durch |
|---|---|---|---|
| **bis H22** | „the trading floor convention is to roll the expiring quarterly futures contract month **eight calendar days before the contract expires**“ | **Donnerstag** vor dem Verfallsfreitag der Vorwoche | Snapshots 2019-12-07, 2022-01-06, 2022-06-09 |
| **ab M22** | „Equity products roll date is the **Monday prior to the third Friday** of the expiration month.“ | **Montag** der Verfallswoche | Snapshots 2022-06-10, 2022-08-17, 2023-05-29, 2023-12-12, 2025-01-18, 2026-12-06 |

- **Der Wechsel geschah während des Juni-Rolls 2022.** Im Snapshot vom 2022-06-09 (05:54 UTC) stand für M22 der Rolltermin 6/9/22. Ab dem Snapshot vom 2022-06-10 (06:08 UTC) stand dort 6/13/22. U22 und Z22 wurden von 9/8 auf 9/12 bzw. von 12/8 auf 12/12 umgestellt.
- **Verfall:** Letzter Handelstag ist der dritte Freitag. Ist er kein Börsentag, gilt der vorherige Börsentag. Offiziell belegt ist das für M26: Verfall am **Do 18.06.2026**.
- **Handelsende** des auslaufenden Kontrakts: 08:30 CT = 09:30 ET.
  - Belegt nur durch einen Auszug aus dem CME-Dokument `emini-nasdaq-100-futures-options.pdf` und durch MarketsWiki als Sekundärquelle.
  - Das CME-Rulebook, Kapitel 359, war nicht abrufbar.
- **Grenze der Aussage:** Bei NQ/MNQ werden beide Kontrakte parallel gehandelt. Der CME-Rolltermin ist eine Konvention für den Lead-Month und kein Listing-Ereignis. Der ATAS-Endloskontrakt kann eine eigene Rollregel verwenden.

### 3.2 Abweichungen gegenüber `config/calendars/cme-equity-rolls.json`

| # | Punkt | Bestehende Datei | Offizieller Befund | Folge |
|---|---|---|---|---|
| R1 | Alle Rolltermine H23–Z27 | „berechnet (Konvention), nicht gegen CME-Tabelle geprüft“ | **Alle 20 Rolltermine stimmen** mit der offiziellen CME-Tabelle überein | Der Status kann auf „offiziell“ angehoben werden. Am Inhalt ändert sich nichts. |
| R2 | Regeltext und Rückwärtserweiterung | „Montag vor dem dritten Freitag“ gilt pauschal | Die Regel gilt **erst ab M22**. Davor galt die 8-Tage-Regel: H22 = **Do 2022-03-10**, nicht Mo 2022-03-14. | Wer naiv nach 2022 zurückrechnet, rollt H22 zwei Handelstage zu spät. Die Hindsight-Notiz „8-Tage-Rollregel war falsch“ stimmt nur für Rolls ab Juni 2022. |
| R3 | M26 lastTradeDate 2026-06-18 | „nicht gegen die CME-Tabelle geprüft“ | Offiziell bestätigt (CME-Tabelle: 6/18) | Keine |
| R4 | **M27 lastTradeDate** | 2027-06-17 (Annahme wegen Juneteenth) | Die CME-Rolltabelle nennt **6/18/2027**. Der CME-Feiertagskalender behandelt den **Fr 18.06.2027** jedoch als beobachteten Juneteenth (Settlement am Do 17.06.). | **Die offiziellen Quellen widersprechen sich, daher UNVERIFIED.** Die Annahme 17.06. ist plausibel (Präzedenzfall M26), muss aber vor Juni 2027 gegen CME geprüft werden. Der Rolltermin 14.06. ist davon nicht betroffen. |
| R5 | Untergrenze | Vor dem 13.03.2023 ist kein Front-Kontrakt bestimmbar | Durch H19–Z22 behoben | Der Vorschlag deckt 2019–2028 ab. |
| R6 | Z26-Roll am Mo 2026-12-14 | Ist eingetragen | Offiziell bestätigt. Deckt sich mit dem Roll Z6→H7 am 14.12.2026, der in den Daten beobachtet wurde. | Keine |

## 4. Feiertagskalender: Vergleich mit `globex.py` (HOLIDAYS, 2023–2027)

Abgleich per Skript für jedes Datum, und zwar Art (CLOSED/EARLY) und Schlusszeit in ET. **Jede Differenz:**

| # | Datum | globex.py | Vorschlag | Status | Bewertung |
|---|---|---|---|---|---|
| D1 | **2023-04-07** Karfreitag | `CLOSED` | **Kurzsitzung bis 08:15 CT = 09:15 ET**, kein Settlement. Die Sitzung läuft von Do 17:00 CT bis Fr 08:15 CT. | OFFICIAL_EXCERPT | **Fehler in globex.py.** Ticks von Do 18:00 bis Fr 09:15 ET sind echte Handelsdaten, würden aber wegen `CLOSED` (Session ohne Start/Ende) keiner gültigen Sitzung zugeordnet. CME-Auszug: „EQUITIES TRADE DATE: FRI 7 APR 08:15 (CLOSED)“ und „Equities are open for an abbreviated session on April 7th but will not be settled“. |
| D2 | **2026-04-03** Karfreitag | `CLOSED` | **Kurzsitzung**, kein Settlement. Schlusszeit 08:15 CT = 09:15 ET nur sekundär belegt. | OFFICIAL_EXCERPT (Status), SECONDARY (Zeit) | **Fehler in globex.py**, gleiche Ursache wie D1 (Arbeitsmarktbericht am Karfreitag) |
| D3 | **2022, ganzes Jahr** | fehlt (`HOLIDAY_TABLE_RANGE` beginnt 2023-01-01) | 10 Einträge, darunter 2022-04-15 und 2022-12-26 als FULL_CLOSURE | 1× OFFICIAL_DATE_ONLY, 9× UNVERIFIED | **Lücke.** Der Download 2022 würde alle Feiertage als REGULAR behandeln (nur mit Hinweis „ausserhalb der Feiertagstabelle“). |
| D4 | 2027-12-23 (Do) | kein Eintrag (regulär) | Möglicher Early Close 12:15 CT = 13:15 ET | UNVERIFIED | Offen. Die Repo-Datei `cme-equity-holidays.json` führt diesen Tag ebenfalls unbestätigt. |

**Ohne Abweichung** (Art und ET-Zeit stimmen; Belegstufe siehe JSON):

- Alle übrigen 60 Einträge 2023–2027
- 2025-01-09 (09:30 ET), **offiziell bestätigt**: „U.S. equity markets will be open until 8:30 a.m. CT on January 9“
  - Settlement wurde vom 08.01. übernommen. Der 09.01. war trotzdem Clearing-Geschäftstag (Advisory 25-012).
  - Wiedereröffnung um 17:00 CT für das Trade Date 10.01.

### 4.1 Unterschiede in der Modellierung (kein Datumsfehler, aber relevant)

| # | Thema | globex.py | CME-Definition | Bedeutung |
|---|---|---|---|---|
| M1 | Feiertags-Halt (MLK, Presidents, Memorial, Juneteenth, 4. Juli, Labor Day, Thanksgiving) | Eigener Handelstag D mit `EARLY` 13:00 ET | Der Feiertag hat **kein eigenes Trade Date und kein Settlement**. Die Sitzung ab 17:00 CT des Vortags und die Sitzung ab 17:00 CT des Feiertags gehören beide zum **nächsten Geschäftstag**. Offiziell belegt durch die 2023-PDFs, z. B. „TRADE DATE: TUES 30 MAY“ für So/Mo/Di. | Für Tick-Segmentierung unschädlich. Tagesbalken, Tages-ATR, Settlement-Abgleiche und Session-Statistiken weichen aber von CME-Tagen ab. Thanksgiving: CME-Trade-Date Fr umfasst Mi 17:00 CT bis Fr 12:15 CT. |
| M2 | Freitags-Feiertage mit Halt (2025-07-04, 2026-06-19, 2026-07-03, 2027-06-18) | `EARLY` 13:00 ET | Halt um 12:00 CT, **keine** Wiedereröffnung vor So 17:00 CT | Stimmt mit globex.py überein. Bitte nur beachten, dass danach keine Sitzung folgt. |
| M3 | Docstring `CLOSED: … Karfreitag` | Karfreitag gilt pauschal als geschlossen | Karfreitag mit Arbeitsmarktbericht (2021, 2023, 2026) bringt eine Kurzsitzung | Docstring und Logik anpassen (siehe D1, D2) |
| M4 | 2025-11-27/28 CME-Ausfall | nicht modelliert | Globex-Halt ab Abend 27.11. bis ca. 08:30 CT / 09:30 ET am 28.11. Beleg: CME-Sprecher laut Fortune, sekundär. | Als Datenlücke führen. `cme-equity-holidays.json` hat bereits `knownDataGaps`. |
| M5 | `HOLIDAY_TABLE_VERIFIED = False` (global) | Ein Flag für die ganze Tabelle | Der Vorschlag führt den Status je Tag | Erlaubt fail-closed-Entscheidungen auf Tagesebene |

### 4.2 Widerspruch innerhalb des Repos

`config/calendars/cme-equity-holidays.json` führt 2023-04-07 und 2026-04-03 bereits korrekt als Kurzsitzung (08:15 CT). `globex.py` führt beide als `CLOSED`. Die beiden Repo-Quellen sind also untereinander inkonsistent.

## 5. Sommerzeit (offizielle Regeln)

- **USA:** 15 U.S.C. § 260a (https://www.law.cornell.edu/uscode/text/15/260a, direkt gelesen). Beginn 02:00 Ortszeit am 2. Sonntag im März, Ende 02:00 am 1. Sonntag im November.
- **EU:** Richtlinie 2000/84/EG, Art. 2/3 (https://eur-lex.europa.eu/legal-content/EN/TXT/?uri=CELEX:32000L0084, direkt gelesen). Beginn 01:00 GMT am letzten Sonntag im März, Ende 01:00 GMT am letzten Sonntag im Oktober.
- Die Daten unten habe ich aus diesen Regeln berechnet und mit der tz-Datenbank (`zoneinfo`) gegengeprüft.

| Jahr | USA Beginn | USA Ende | EU Beginn | EU Ende | ET–MEZ nur 5 h |
|---|---|---|---|---|---|
| 2022 | 13.03. | 06.11. | 27.03. | 30.10. | 13.–26.03., 30.10.–05.11. |
| 2023 | 12.03. | 05.11. | 26.03. | 29.10. | 12.–25.03., 29.10.–04.11. |
| 2024 | 10.03. | 03.11. | 31.03. | 27.10. | 10.–30.03., 27.10.–02.11. |
| 2025 | 09.03. | 02.11. | 30.03. | 26.10. | 09.–29.03., 26.10.–01.11. |
| 2026 | 08.03. | 01.11. | 29.03. | 25.10. | 08.–28.03., 25.10.–31.10. |
| 2027 | 14.03. | 07.11. | 28.03. | 31.10. | 14.–27.03., 31.10.–06.11. |

- CT und ET wechseln gleichzeitig, daher gilt ganzjährig ET = CT + 1 h.
- In den markierten Wochen beginnt die London-Session (in ET gerechnet) eine Stunde später bzw. früher als sonst.

## 6. Quellen (alle abgerufen am 2026-12-23)

**Offiziell, im Volltext gelesen (über Internet-Archive-Snapshot):**

- CME Equity Index Roll Dates: https://www.cmegroup.com/trading/equity-index/rolldates.html
  - Snapshots: 20191207162155, 20220106215031, 20220521021911, 20220608202116, 20220609055445, 20220610060819, 20220613013931, 20220614152318, 20220817040258, 20230529072749, 20231212093229, 20250118100133, 20261206150232
  - Abrufbar unter `https://web.archive.org/web/<Zeitstempel>/<URL>`
- CME Holiday Schedules 2023:
  - https://www.cmegroup.com/trading-hours/files/memorial-day-2023.pdf
  - https://www.cmegroup.com/trading-hours/files/juneteenth-2023.pdf
  - https://www.cmegroup.com/trading-hours/files/4th-of-july-2023.pdf
  - https://www.cmegroup.com/trading-hours/files/labor-day-2023.pdf
  - https://www.cmegroup.com/trading-hours/files/thanksgiving-day-2023.pdf
  - https://www.cmegroup.com/trading-hours/files/christmas-day-2023.pdf
  - https://www.cmegroup.com/trading-hours/files/new-years-day-2024.pdf
- CME-Pressemitteilung zum Trauertag 09.01.2025 (veröffentlicht am 30.12.2024): https://www.cmegroup.com/media-room/press-releases/2025/12/30/cme_group_announcestradinghoursforusnationaldayofmourningtohonor.html
- CME Clearing Advisory 25-012: https://cmegroup.com/content/dam/cmegroup/notices/clearing/2025/01/chadv25-012.pdf
- CME Clearing Advisories, jeweils nur Feiertagsdatum:
  - https://www.cmegroup.com/tools-information/holiday-calendar/files/2022-mlk-day-advisory.pdf
  - https://cmegroup.com/tools-information/holiday-calendar/files/2025/2025-juneteenth-clearing-advisory.pdf

**Offiziell, nur als Suchauszug gesehen:**

- https://www.cmegroup.com/files/good-friday.pdf
- https://www.cmegroup.com/tools-information/holiday-calendar/files/2023-good-friday-advisory.pdf
- https://www.cmegroup.com/tools-information/holiday-calendar/files/2026/2026-good-friday-clearing-advisory.pdf
- https://www.cmegroup.com/tools-information/holiday-calendar/files/2026/christmas-holiday-settlement-times-2026.pdf
- https://www.cmegroup.com/tools-information/holiday-calendar/files/2027/juneteenth-day-settlement-times-2027.pdf
- https://www.cmegroup.com/tools-information/holiday-calendar/files/2027/2027-juneteenth-clearing-advisory.pdf
- https://www.cmegroup.com/trading-hours.html
- https://www.cmegroup.com/trading/equity-index/files/emini-nasdaq-100-futures-options.pdf

**Offiziell, nicht lesbar:**

- https://www.cmegroup.com/trading-hours/files/day-of-mourning-january-9-2024.pdf (Archivkopie defekt)
- https://www.cmegroup.com/content/dam/cmegroup/rulebook/CME/IV/350/359/359.pdf (Timeout)

**Gesetze (direkt gelesen):**

- 15 U.S.C. § 260a
- Richtlinie 2000/84/EG

**Sekundär:**

- Repo-Datei `config/calendars/cme-equity-holidays.json` und deren Quellen
- https://pipback.com/tools/cme-holiday-schedule
- https://www.ampfutures.com/news/holiday-trading-schedule-independence-day
- https://fortune.com/2025/11/28/cme-group-data-centre-problem-markets-blackout-issue/
- https://marketswiki.com/wiki/CME_Group_NASDAQ-100

## 7. Offene Fragen

1. **Equity-Zeiten 2022 und 2024–2026 (SECONDARY/UNVERIFIED):** Die offiziellen CME-Holiday-Schedules lassen sich manuell im Browser oder über das Internet Archive holen. Für das Archiv ist eine Freigabe nötig, weil der Auto-Modus weitere Downloads blockiert hat.
2. **M22 effektiver Roll:** CME hat die Tabelle am bzw. nach dem 9.6.2022 von 6/9 auf 6/13 geändert. Der echte Liquiditätswechsel MNQM2→MNQU2 muss aus den Tickdaten bestimmt werden (Volumen-Crossover).
3. **M27 Verfall:** 17.06. oder 18.06.2027 (siehe R4)?
4. **2027-06-18:** Wie sind Halt-Zeit und Trade-Date-Zuordnung? Zwei Suchauszüge widersprechen sich: „Globex holiday 17–18 June“ und „trade date Mon 21 June“.
5. **Noch nicht belegte Tage**, vermutlich regulär oder mit unklarem Early Close: 2022-12-23, 2026-07-02, 2027-07-02, 2027-12-23, 2026-12-31, 2027-12-31.
6. **Karfreitag 2026:** offizielle Schlusszeit (08:15 CT bisher nur sekundär).
7. **CME-Ausfall 27./28.11.2025:** Beginn und Ende per Tickdaten exakt bestimmen.
8. **Falls 2019–2021 genutzt werden:**
   - Bis Handelstag 25.06.2021 galt eine tägliche Pause von 15:15 bis 15:30 CT. Die Repo-Datei nennt die CFTC-Einreichung als Beleg; hier nicht erneut geprüft.
   - Für 2019–2021 enthält der Vorschlag nur Rolltermine, keine Feiertage.
9. **ATAS-Endloskontrakt:** Welche Rollregel verwendet er? Ein Abgleich gegen Abschnitt 3 ist nötig, bevor historische Downloads als kontinuierliche Reihe gelten.
