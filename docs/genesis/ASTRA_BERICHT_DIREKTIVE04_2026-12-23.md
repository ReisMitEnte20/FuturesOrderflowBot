# PROJECT GENESIS – Bericht für Astra zu Direktive 04

**Stand:** 23.12.2026, ca. 08:20 MEZ · **Branch:** `feature/project-genesis` (gepusht, kein Merge nach main)
**Bezug:** Direktive 04 „System Stability, Research Freeze & Parallel Development“, §8 (14 Fragen)

Statusbegriffe: **BELEGT** = mit Daten oder Test nachgewiesen · **TEILWEISE** · **OFFEN** · **NICHT BELEGBAR** = mit unseren
Mitteln nicht prüfbar. Alle Zahlen stammen aus der Statusdatei des Downloads und aus den Tages-Manifesten. Es gibt keine
geschätzten Fortschrittsanzeigen; Hochrechnungen sind als solche markiert.

Keine Orders, keine Änderung an PULSE, am Forward-Test oder an Konten. ATAS wurde nicht neu gestartet. Es wurden keine
Marktdaten veröffentlicht.

---

## Antworten auf die 14 Fragen

**1. Wie viele Tage sind fertig?** — BELEGT

- 340 von 1.985 geplanten Wochentagen (06.05.2019 – 11.12.2026), davon 17 Schließtage der Börse.
- Echte Handelstage: 1.968. Ein Schließtag zählt als erledigt, nicht als fehlend.
- Die 1.290 Tage aus dem letzten Bericht waren **alle Wochentage** 2022 – 11.12.2026: 1.231 regulär, 48 verkürzt, 11 geschlossen.
- Je Jahr:

| Jahr | geplant | fertig | Problem | noch nicht dran |
|---|---|---|---|---|
| 2026 | 247 | 231 | 16 | 0 |
| 2025 | 261 | 99 | 3 | 159 |
| 2022–2024 | 782 | 10 (Prüftage) | 0 | 772 |
| 2019–2021 | 695 | 0 | 0 | 695 |

**2. Wie viele Ticks?** — BELEGT

- 662,5 Mio. Einzeltrades mit Aggressor-Seite (0,66 Mrd.).
- **Hochrechnung** für die volle Historie: ca. 2,5–3,5 Mrd. Trades.

**3. Wie viel Speicher ist belegt?** — BELEGT

| Ort | belegt | frei |
|---|---|---|
| Datenbank A: | 1,92 GB | 394 GB |
| Backup D: | 1,92 GB (bit-gleich) | 172 GB |
| Staging | 0,30 GB | – |

- Kompression laut 342 Manifesten: 61,0 GB Quelldaten werden zu 1,83 GB Parquet (Faktor 33×). Das sind ca. 2,8 Byte je Trade.
- **Hochrechnung:** volle Historie ca. 8–10 GB je Kopie.

**4. Wann ist der Download fertig?** — TEILWEISE (Hochrechnung)

- Tempo: Median 13 s pro Tag; offen sind 1.644 Tage. Der Monitor rechnet daraus ca. 6 h Restzeit, also Ende gegen 14–15 Uhr MEZ.
- Ablauf:
  - Zuerst läuft der aktuelle Lauf 2025 → 2022 fertig.
  - Danach startet ein Folgeskript automatisch den Lauf bis zurück zum 06.05.2019.
  - Das Folgeskript startet **nicht**, wenn eine Pause, eine Stopp-Datei oder ein anderer aktiver Lauf vorliegt.
- Die Kalenderprüfung 2019–2021 ist bestanden: 74/74 und 4/4 Fenster (Frage 5 im letzten Bericht).

**5. Welche Tage sind problematisch?** — BELEGT (19 Tage)

- **15 × PARTIAL:** je eine oder zwei Lücken über 60 s in der New-York-Kernzeit.
  - Länge 60–674 s.
  - Gehäuft von Januar bis März 2026 (12 Tage). Dazu 30.09., 17.12. und 22.12.2025.
  - Größte Lücken: 20.01.2026 mit 674 s, 02.04.2026 mit 427 s, 05.01. und 19.01.2026 mit je 235 s.
  - Ob die Börse in diesen Lücken wirklich gehandelt hat, ist **NICHT BELEGBAR**. Wir haben keine zweite Quelle für diese
    Zeitpunkte.
  - Die Tage bleiben gekennzeichnet und werden nicht aufgefüllt.
- **3 × CONTRACT_UNCERTAIN:** 14.10., 23.11. und 09.12.2026.
  - Grund: Preissprünge von mindestens 400 Ticks.
  - Sie wurden nach einer alten Regel markiert und liegen außerhalb eines Rollfensters.
  - Neue Einstufung nach dem Download (requalify).
- **1 × MISSING:** 30.03.2026, siehe Frage 7.

**6. Gibt es weitere 10.000-Trades-Defekte?** — BELEGT für 2022–2026

- Scan über 273 Tage: **0 Treffer** für alle drei Muster.
  - k × 10.000 Trades vor einer Pause
  - volle Stunde früh beendet
  - Neubeginn zur vollen Stunde
- Der Scan lief speicherschonend, tageweise unter dem Resource Guard.
- Für 2019–2021 läuft der Scan nach dem Download. Den Prüfregeln ist das Muster bereits bekannt (`sourceCapHours` macht einen
  Tag PARTIAL).
- Fall 24.12.2020:
  - Kleinere Fenster (30/15/5/1 min) liefern **keine** zusätzlichen Trades; das Fenster 10:30–10:31 ET hat 0 Trades.
  - Die Anfragegröße ist damit als Ursache ausgeschlossen. Es ist eine Grenze im Archiv der Quelle.
  - Ihre Bemerkung gilt: Eine gleiche Wiederholung beweist nicht, dass die Börse weniger gehandelt hat. Die Wahrheit der
    Börse ist **NICHT BELEGBAR**.
  - Der ATAS-Cache wurde nicht angefasst.

**7. Was ist mit dem 30.03.2026?** — OFFEN

- Status MISSING: ein Versuch mit 0 Trades im Fenster.
- Die Anfrage wurde genau zur Absturzzeit (07:21:24) von ATAS übernommen. Danach blieb sie verwaist liegen (Datei `.taken`).
- Ein echter Börsenausfall an diesem Montag ist nicht bekannt; ich halte einen Folgefehler des Absturzes für wahrscheinlich.
  Das ist eine Vermutung, nicht belegt.
- Neue Prüfung nach dem Ende des Downloads wie angewiesen: eine Einzelabfrage und kleine Fenster.

**8. Ist der Resource Guard aktiv?** — BELEGT

- Hardware:
  - Ryzen 9 5900X (12 Kerne / 24 Threads), 31,9 GB RAM.
  - NVMe A: (Daten), HDD D: (Backup und **Auslagerungsdatei**).
  - Die Auslagerungsdatei auf der HDD erklärt das harte Einfrieren beim Absturz.
- Grenzen:
  - Forschung höchstens 60 % RAM (19,1 GB).
  - Pause unter 25 % freiem RAM, harter Abbruch unter 15 %.
  - Höchstens 4 Worker × 2 Threads.
  - DuckDB mit Speichergrenze, eigenem Temp-Ordner und höchstens 20 GB Temp.
  - Niedrige CPU- und IO-Priorität.
  - Tageweise Verarbeitung mit Checkpoint.
  - Stopp-Datei je Prozess; Abbruch nur eigener Prozesse.
- Der Guard verweigert das Lesen einer Tagesdatei, die das Prozessbudget sprengen würde.
- Genutzt von: 10k-Scan, 4RxV-Parität, Backtest (`run_period`).
- Tests: 8 Guard-Tests.
- Seit dem Absturz gilt eine feste Regel: keine Abfrage über die ganze Datenbank.
- **Neu im Dashboard:** CPU, RAM, Auslagerung, Disk-IO, Guard-Zustand und die angemeldeten Forschungsprozesse (Frage 14).

**9. Ist die 4RxV-Engine fertig?** — BELEGT für Stufe 1

- Python-Engine nach RANGEXV_SPEC R1–R14, mit Session-Reset.
- Vergleich mit nativen ATAS-Kerzen:
  - ca. 51.000 historische Kerzen in 6 Sessions, Scale 2 und 4, identisch in o/h/l/c/v/bid/ask/delta/ticks.
  - Alle Abweichungen gehen auf Trades zurück, die **auf der ATAS-Seite fehlen**:
    - 30.11.: eine Lücke von ca. 50 s;
    - Ausfälle des Live-Feeds.
- Offen:
  - 02.12.: 5 Trades weniger in einer Kerze; noch unerklärt.
  - Stufe 2 (Sommerzeit, Feiertage, Rolltage) braucht einen ATAS-Export. Den mache ich nur mit Ihrer Freigabe.

**10. Ist der Tick-Backtest fertig?** — BELEGT als Engine; noch **keine Strategieergebnisse**

- Ablauf Trade für Trade:
  - Die Kerze gilt erst mit dem Bruchtrade als bekannt.
  - Einstieg beim **nächsten** Trade, Slippage gegen uns.
  - Stop vor Ziel; bei Lücken Füllung zum schlechteren Tradepreis.
  - Limit-Ziel nur, wenn der Preis es um mindestens 1 Tick überschreitet (keine Queue-Annahme).
  - Sessionende = letzter Trade.
  - Trailing nur in Gewinnrichtung.
- Kosten: Gebühren je Seite, Slippage und Tickwert ausschließlich aus `config/`.
- Kausale adaptive Features, z. B.:
  - Delta-z, relative Aggressor-Intensität, Absorptionseffizienz, Preiswirkung je Kontrakt;
  - Tageszeitprofil nur aus Vortagen;
  - Erschöpfung und Pullback-Tiefe.
- Fail-closed Portfolio-Risikomanager: global höchstens eine Position, Risiko je Trade, Tagesverlust-Spielraum, Abstand zum
  Trailing-Drawdown, Handelsfenster.
- Negative Kontrolle `RandomEntry` mit identischen Ausstiegsregeln.
- Tests: 24 Engine-Tests, darunter:
  - Kausalität: Features hängen nicht von späteren Kerzen ab;
  - Fail-closed-Fälle;
  - Füllungen und Kosten;
  - das Register verbietet Optimierung außerhalb von DEV.
- Wie angewiesen keine Parameteroptimierung, solange Download und Datenprüfung laufen.

**11. Ist das Register eingefroren?** — BELEGT

- `GENESIS_RESEARCH_REGISTER.md` v1.0 mit Lock-Datei (SHA-256, Zeilenenden normalisiert). Status: eingefroren, unverändert.
- Ihre Blöcke sind umgesetzt:

| Block | Zeitraum | Rolle |
|---|---|---|
| 2019 | ab 06.05.2019 | Liquidität |
| 2020 | 2020 | Krise |
| DEV | 2021 – 30.06.2024 | Entwicklung |
| VAL | 2. Hj. 2024 | Validierung |
| FINAL | 2025 | einmalig |
| CMP | 2026 – 11.12.2026 | Vergleich |
| FWD | ab 14.12.2026 | Forward |

- Durchsetzung im Code: `check_use` lehnt verbotene Zwecke ab. FINAL ist nur einmal zu öffnen, jeder Lauf wird protokolliert.
- Bisher protokolliert: 0 Strategien, 0 Läufe.
- Zusätzlich zu Ihrer Einschätzung „FINAL reserviert, aber nicht unberührt“:
  - **Auch VAL ist berührt.** 07–10/2024 lagen in der Entwicklung von Charge 2/N (bis 02.10.2024). O01 hat Jahresergebnisse 2024/2025
    gezeigt, I01 Stunden-Touches 2024-07 bis 2026.
  - **2022** wurde auf Tagesebene geöffnet: D05R, versiegelte Öffnung am 15.12.2026.
  - Alles steht im Kontaminationsbuch des Registers.

**12. Welche Literatur ist am interessantesten?** — BELEGT als Ranking (192 Quellen)

1. **G02 Absorption:** extreme Aggressor-Imbalance ohne Preisfortschritt. Quelle: Patzelt & Bouchaud 2018 (Preise sind bei extremer
   Imbalance „gepinnt“). Passt direkt zu unseren Daten.
2. **G07:** temporäre Impact-Komponente großer aggressiver Sweeps.
3. **G05:** Umkehr nach Extrem-Minuten, zerlegt nach Orderfluss.

- Danach: G08 tägliche Imbalance-Umkehr, G11 Hawkes-Endogenität, G03 überraschender vs. vorhersagbarer Fluss.
- Ehrliche Einschränkung: Ohne Orderbuch sehen wir nur die **Wirkung** von Absorption, nicht die stehende Liquidität.
- Ca. 28 Mechanismen sind mit unseren Daten **nicht umsetzbar** und verworfen.

**13. Wie weit ist PULSE GLOBAL?** — TEILWEISE

- Spezifikation v0.1 (**Entwurf, nicht eingefroren**):
  - IMPULSE, RETEST, ABSORB, SWEEP, FLOW sowie G01–G07.
  - Je 11 Felder: Bedingungen, Einstieg, Invalidierung, Stop, Ziel, Break-even, Trailing, Risiko, Negativkontrolle,
    Forschungsbudget, Ablehnungskriterien.
  - Budget: 206 Konfigurationen, Obergrenze 220.
  - Ablehnung u. a. bei weniger als 200 Trades, PF unter 1,10, DSR unter 0,95, SPA p ≥ 0,10 oder PBO über 0,5.
- **Ihre Entscheidung nötig vor dem Einfrieren:**
  - die Schwellenwerte;
  - die Triggerlinien-Definition (eine Annahme aus POI_PULLBACK_V1, nicht gegen Ihre Screenshots geprüft).
- Korrigiert: Der Entwurf behauptete, der Rollkalender vor 03/2023 fehle. Die Rolls H19–Z22 liegen nach CME-Regel vor; der
  Abgleich mit den Preissprüngen folgt nach dem Download.

**14. Was kann unabhängig geprüft werden?** — BELEGT

| Was | Womit prüfbar |
|---|---|
| Datentreue | je Tag Manifest mit SHA-256 von Datei, Inhalt und Quelle; Roh-Rundlauf bit-identisch; Backup bit-gleich |
| 4RxV | `rangexv_parity.py` gegen beliebige ATAS-Captures |
| Backtest | `verify_trades.py`: rechnet aus Trade-Log und Tickdaten neu nach, ob jede Füllung belegt ist (Einstiegstrade, Stop/Ziel-Trade, Sessionende) und ob das Netto-PnL aus Preisen und Kostenkonfiguration stimmt |
| Register | Lock-Prüfung; Experiment-Log |
| Dashboard | „Research Command Center“ unter http://127.0.0.1:5911 |

- Zu `verify_trades.py`: Es nutzt einen eigenen Rechenweg ohne Code aus der Engine. Ein Test baut absichtlich falsche Trades
  ein; sie werden erkannt.
- Das Dashboard zeigt:
  - Trades in Mrd.; Handelstage gegen Schließtage; offene und problematische Tage;
  - vollständige Jahre; Kompression;
  - CPU/RAM/IO und Forschungsprozesse;
  - Registerstatus und Anzahl getesteter Strategien und Konfigurationen;
  - die aktuelle Phase, nur aus echtem Zustand abgeleitet.

---

## Weitere Ergebnisse aus Direktive 04

- **Kalender 2019–2021 im Code:**
  - Feiertage; tägliche Pause 16:15–16:30 ET bis zur Session 25.06.2021;
  - COVID-Marktstopps 2020 als bekannte Ereignisse (keine Datenlücke);
  - Karfreitag 2021 verkürzt.
- **Lucid v2-Konfigurationen** (neue Dateien, die eingefrorenen bleiben unverändert):
  - A1 und A2 umgesetzt, A7 teilweise.
  - 8 Punkte brauchen Codeänderungen an der eingefrorenen `LucidTraderEngine`. **Dafür brauche ich Ihre Freigabe.**
- **Tests:** Data Engine 63/63, Genesis Engine 24/24. `dotnet build` ohne Fehler; Lucid-Tests 29/29 (letzter Lauf).

## Was ich von Ihnen brauche

1. Schwellenwerte und Triggerlinie für PULSE GLOBAL, danach Einfrieren der Spezifikation.
2. Freigabe für einen ATAS-Export zur 4RxV-Parität Stufe 2 (Sommerzeit, Feiertage, Rolltage).
3. Freigabe für die 8 Lucid-Codeänderungen.
4. Empfehlung: Auslagerungsdatei von der HDD D: auf die NVMe A: verlegen (Windows-Einstellung, Ihre Entscheidung).

## Nächste Schritte (laufen automatisch weiter)

1. Download abschließen, danach 2019–2021.
2. Danach: 30.03.2026 neu prüfen, requalify (Rollfenster), Roll-Scan und 10k-Scan 2019–2021.
3. Danach: Prüfung der PARTIAL-Tage 2020 (Limit-Phasen), Marktstruktur-Analyse und Regime-Engine.
4. Zum Schluss der Gesamtbericht über die volle Historie.

Commits dieser Runde: `5a904be6`, `eba38bb7`, `ea44abdc`, `afe688ee` (dazu die Spezifikationskorrektur in diesem Commit).
