# PROJECT GENESIS – Abschlussbericht für Nutzer und Astra

**Stand:** 24.12.2026 · **Branch:** `feature/project-genesis` (gepusht, kein Merge nach main)
**Bezug:** GENESIS-Masterauftrag §32 (42 Fragen), Direktiven 03–05

Nur Research und Simulation. Es wurden keine Orders gesendet, nichts scharfgeschaltet, keine installierte Strategie und keine eingefrorene Referenz verändert.

## Statusbegriffe

| Begriff | Bedeutung |
|---|---|
| IMPLEMENTIERT | Code vorhanden |
| MIT TESTDATEN GEPRÜFT | mit synthetischen Daten / Unit-Tests geprüft |
| MIT ECHTEN DATEN GEPRÜFT | auf echten MNQ-Ticks geprüft |
| HISTORISCH POSITIV | auf DEV-Daten netto positiv |
| OUT-OF-SAMPLE BESTÄTIGT | auf VAL/FINAL bestätigt |
| FORWARD BESTÄTIGT | im Forward-Zeitraum bestätigt |
| NICHT BESTÄTIGT | geprüft, Ergebnis negativ oder nicht belastbar |
| DATEN FEHLEN | nicht prüfbar mit vorhandenen Daten oder Ergebnissen |

## Kurzfassung

- **Daten: fertig und belastbar.**
  - 2,11 Mrd. echte MNQ-Einzeltrades vom 06.05.2019 bis 11.12.2026.
  - 1.917 vollständige Handelstage.
  - Jede Tagesdatei ist Trade für Trade gegen die Rohdaten geprüft und doppelt gespeichert (A: und D:).
- **Strategie: kein Erfolg.**
  - Alle 19 vorab registrierten PULSE-GLOBAL-Varianten sind nach Kosten negativ (PF 0,77–0,86) und schlagen keine Zufallskontrolle.
  - Astras ORACLE-Ereignisstudie zeigt keinen Zusatznutzen; der Effekt ist sogar leicht negativ.
- **Folge für Lucid:** Ohne eine Strategie, die P1 besteht, gibt es nichts Sinnvolles durch die Lucid-Simulation zu schicken. Die Fragen 30–38 bleiben deshalb ehrlich unbeantwortet; ich habe keine Zahlen erfunden.
- **Die Testdaten sind unberührt.** VAL (2. Halbjahr 2024) und FINAL (2025) wurden nicht für Ergebnisse geöffnet und stehen für eine neue Hypothese weiter sauber zur Verfügung.

---

## A. Daten (Fragen 1–13)

**1. Wie viele echte MNQ-Einzeltrades besitzen wir?**
**2.113.078.906 Trades** (alle Tage mit Datei, inkl. PARTIAL) – MIT ECHTEN DATEN GEPRÜFT.

| Jahr | Trades (Mio.) | vollständig | PARTIAL | sonstiges |
|---|---:|---:|---:|---|
| 2019 (ab 06.05.) | 24,5 | 163 | 8 | – |
| 2020 | 150,7 | 255 | 4 | – |
| 2021 | 196,8 | 257 | 1 | 2021-04-16 SOURCE_INVALID |
| 2022 | 313,8 | 248 | 10 | – |
| 2023 | 232,4 | 254 | 4 | – |
| 2024 | 294,9 | 255 | 4 | – |
| 2025 | 361,1 | 252 | 6 | – |
| 2026 (bis 11.12.) | 538,8 | 233 | 12 | 2026-03-30 MISSING |

**2. Wie viele vollständige Handelstage?**
**1.917** (`COMPLETE_SINGLE_SOURCE`), dazu 49 PARTIAL, 1 MISSING, 1 SOURCE_INVALID und 17 Tage mit geschlossener Börse – MIT ECHTEN DATEN GEPRÜFT.
- „Vollständig“ heißt: eine Quelle, Lücken nur in bekannten Börsenpausen, Kontrakt plausibel.
- Eine zweite, unabhängige Quelle gibt es nicht (Prüfpunkt Q11 = NOT_AVAILABLE).

**3. Wie weit reicht die verfügbare Historie zurück?**
Bis zum **06.05.2019**, dem MNQ-Starttag; am 03.05.2019 gibt es 0 Trades – MIT ECHTEN DATEN GEPRÜFT.

**4. Wie viele Gigabyte wurden heruntergeladen?**
**191,2 GB** Rohdaten (NDJSON der ATAS-API).

**5. Wie viele Gigabyte bleiben nach Kompression?**
**5,51 GB** Parquet-Daten (5,95 GB inkl. Manifeste und Katalog), dazu dieselbe Menge als Backup auf D:.

**6. Wie viele Gigabyte haben wir eingespart?**
**185,6 GB**, Faktor **34,7**.

**7. Wie viel Speicher ist noch frei?** (Stand 24.12.)

| Laufwerk | frei |
|---|---:|
| A: | 364 GB |
| D: | 133 GB |
| F: | 110 GB |
| C: | 23 GB |

**8. Sind die Daten nachweislich verlustfrei komprimiert?**
**Ja**, MIT ECHTEN DATEN GEPRÜFT.
- Alle 1.967 Tagesdateien: `perTradeEqual` und `rawRoundTripIdentical` = wahr.
- Der Rückweg Parquet → Rohformat ergibt die Rohdatei Byte für Byte.
- Das Backup auf D: ist gleich groß und wird beim Neubewerten mitgeprüft.

**9. Welche Tage fehlen oder sind verdächtig?** (Details in `inventar/` im Audit-Paket)
- **49 PARTIAL:**
  - Lücken > 60 s in der New-York-Kernzeit (die meisten nur 60–250 s), dazu drei innere Lücken (2020-12-24, 2024-12-05, 2025-02-10) und ein später Start (2023-03-27).
  - Zweites Laden ergab identische Lücken; es sind Lücken der Quelle.
  - Die Regel „dünner Markt“ (`COMPLETE_THIN_MARKET`) trifft auf keinen dieser Tage zu: Selbst an Feiertagen wären in jeder Lücke 5–12 Ereignisse zu erwarten gewesen.
- **2026-03-30 MISSING:** Die Quelle liefert zweimal 0 Trades; die Nachbartage sind lückenlos.
- **2021-04-16 SOURCE_INVALID:** 24 Trades mit Menge 0 zur Eröffnung. Die Rohdatei ist dauerhaft aufbewahrt.
- **5 Preissprünge** (2020-03-16, 2020-03-18, 2026-10-14, 2026-11-23, 2026-12-09):
  - Jeder Sprung wurde einzeln geprüft: Es sind echte Marktereignisse (Limit-Down-Eröffnung, Velocity-Logic-Pausen).
  - Die Tage sind deshalb freigegeben; die Sprünge bleiben im Manifest dokumentiert.

**10. Funktioniert der automatische Download zuverlässig?**
**Ja, nach drei Korrekturen** – MIT ECHTEN DATEN GEPRÜFT (1.985 Werktage verarbeitet).
- Korrigiert:
  - ein Quellfehler an einem einzelnen Tag hielt die ganze Warteschlange an (`fb3f97f6`);
  - Windows blockierte das Umbenennen eines fertigen Ergebnisses (`17c6df21`, Rettung aus `.tmp`);
  - drei Folgefehler nach dem Absturz vom 23.12.
- Jede Korrektur ist mit einem Test abgesichert.

**11. Funktioniert die Wiederaufnahme nach einem Absturz?**
**Ja** – MIT ECHTEN DATEN GEPRÜFT.
- Nach dem selbst verursachten Rechnerabsturz am 23.12. um 07:21 MEZ lief der Download weiter.
- 131 betroffene Tage sind auf A: und D: bitgenau verifiziert, 0 Fehler.
- Der Status wird atomar geschrieben; halbfertige Ergebnisse werden nur mit vollständigem Nachweis übernommen.

**12. Ist die 4RxV-Engine mit ATAS identisch?**
**Stufe 1: ja** für alle Kerzen mit identischen Trades – MIT ECHTEN DATEN GEPRÜFT.
- Verglichen wurden rund 51.000 historische Kerzen aus 6 Sessions, Scale 2 und 4, mit 100 % Übereinstimmung.
- Jede Abweichung lag an fehlenden Trades auf ATAS-Seite.
- **Stufe 2 fehlt** (≥ 20 Tage je Scale, Sommerzeit, Feiertage, Rolltage). Dafür braucht es einen neuen Export aus ATAS durch den Nutzer – DATEN FEHLEN.

**13. Welche neuen Orderflow-Informationen sind messbar?**
- **Pro Trade vorhanden:**
  - Zeitstempel, Preis, Menge, Aggressorseite.
  - Die drei ATAS-Seitenfelder sind auf allen DEV-Tagen identisch; es gibt keine Trades ohne Seite.
- **Daraus ableitbar:**
  - Delta und kumulatives Delta;
  - Ausführungs-Cluster (gleicher Zeitstempel, gleiche Seite, Zahl der Preisstufen);
  - Sweeps, Absorption-Proxies, Druck-Ungleichgewichte (ORACLE);
  - 4RxV-Kerzen mit Bid/Ask-Volumen.
- **Nicht vorhanden:** Bid/Ask-Kurse zum Trade (die Spalten sind leer), DOM, MBO, Orderbuch. Nichts davon wurde erfunden.

---

## B. Strategien (Fragen 14–29)

Die Grundlage aller Antworten ist P1 auf DEV (01.01.2021–30.06.2024, 886 Tage).
- Primärkonfiguration: 1 Tick Slippage, 100 ms Latenz, Strukturstop, Ziel 2R vom tatsächlichen Fill, 100 USD Risiko, 1–5 MNQ.
- Kosten aus `config/fees/amp-rithmic-mnq.example.json`: 0,39 USD pro Seite und Kontrakt. Das sind Beispielwerte, keine Werte aus einer Brokerabrechnung.
- Bericht: `docs/genesis/PULSE_P1_ERGEBNIS_DEV.md`.

**14. Welche Strategiefamilien wurden untersucht?**
- **PULSE GLOBAL v1.0**, 5 Familien:
  - RETEST (12 Varianten)
  - ABSORB (4)
  - IMPULSE (1)
  - SWEEP (1)
  - FLOW (1)
- Dazu **ORACLE 1.0** (Astra), eine Ereignisstudie zu Druck-Flips, keine Handelsstrategie.

Status: MIT ECHTEN DATEN GEPRÜFT, NICHT BESTÄTIGT.

**15. Wie viele Konfigurationen wurden tatsächlich getestet?**
- **19 registrierte Varianten.** Jede lief zusätzlich mit:
  - Slippage 2/3/5;
  - Latenz 50/250/500 ms;
  - BE+30, REACH;
  - einer Zufallskontrolle mit 20 Seeds.
- ORACLE: eine Primäranalyse und zwei Sensitivitäten.
- Experimentlog: 21 Einträge (19 P1 + 2 ORACLE).
- Es gab keine nicht protokollierten Läufe. Der erste P1-Lauf (Aufwärmphase 20) wurde vor jeder Ergebnisansicht verworfen und ist dokumentiert.

**16. Welche Strategien sind nach Gebühren profitabel?**
**Keine.** Netto −14.000 bis −62.600 USD über 3,5 Jahre – NICHT BESTÄTIGT.

**17. Welche bleiben bei 2, 3 und 5 Ticks Slippage profitabel?**
**Keine.** Alle sind schon bei 1 Tick negativ; mit mehr Slippage wird es schlechter (bei 5 Ticks −28.000 bis −150.000 USD).

**18. Welche bleiben ohne die besten Handelstage profitabel?**
**Keine.** Ohne die 5 besten Tage sind alle 19 noch stärker negativ.

**19. Welche funktionieren in Asien?**
**20. Welche funktionieren in London?**
- P1 berichtet die Nacht als einen Block (Scale-2-Kette, 17:00–08:30 CT: Globex-Eröffnung, Asien, London, US-Premarket).
- **In diesem Block ist keine der 19 Varianten positiv.**
- Eine getrennte Auswertung Asien gegen London wurde nicht vorab registriert. Sie jetzt nachzuschieben wäre Datenschnüffelei – DATEN FEHLEN.

**21. Welche funktionieren in New York?**
- Im NY-Block (Scale 4, 08:30–16:00 CT) sind 18 von 19 Varianten negativ.
- FLOW/P liegt dort bei +704 USD aus 151 Trades (PF 1,10).
- Das ist eine nachträglich betrachtete Teilmenge, statistisch bedeutungslos, und die Variante verliert insgesamt 57.800 USD – NICHT BESTÄTIGT.

**22. Welche funktionieren ganztägig?** **Keine.**

**23. Wie viele Trades pro Woche entstehen?**
Je Variante **6,9 (SWEEP) bis 38,8 (FLOW)**.

**24. Was ist die beste Stop-Regel?**
**25. Was ist die beste Ziel-Regel?**
- Nicht bestimmbar: Unter durchweg verlustbringenden Varianten die „beste“ Regel zu küren, wäre Überanpassung.
- Die eingefrorene Regel (Strukturstop, 2R vom Fill) ist korrekt umgesetzt und geprüft: Der Stop bleibt bei schlechterem Fill an der Struktur.
- Eine überlegene Regel ist NICHT BESTÄTIGT.

**26. Hilft Break-even ab 30 Ticks?**
**Nein.**
- Je nach Variante ändert sich das Ergebnis um −4.384 bis +900 USD; keine Variante wird gerettet.
- 34–55 % der Trades erreichen +30 Ticks vor dem Stop.

Status: MIT ECHTEN DATEN GEPRÜFT, NICHT BESTÄTIGT.

**27. Hilft ein Trailing Stop?**
Nicht getestet. Trailing gehört zu P2 (Management), und P2 entfällt laut Protokoll ohne einen P1-Überlebenden – DATEN FEHLEN.

**28. Welche Positionsgröße ist robust?**
- Keine: Bei negativer Erwartung verliert jede Größe.
- Getestet wurden 100 USD festes Risiko und 1–5 MNQ, mit Überschreitungsprüfung vor dem Auftrag.

**29. Wie hoch ist der maximale Drawdown?**
- Je Variante **15.035 USD (SWEEP/P) bis 63.020 USD (ABSORB/A0)** bei 100 USD Risiko pro Trade über 3,5 Jahre.
- Das ist praktisch der gesamte Verlust; es gab keine Erholung.

---

## C. Lucid und Auszahlung (Fragen 30–38)

**Fragen 30–38 (LucidFlex, LucidPro, Pass-Wahrscheinlichkeit nach 14/30/60 Tagen, Auszahlungen, 1.400 USD pro Monat, Monate ohne Auszahlung):**
**Keine Zahlen, bewusst nicht berechnet** – DATEN FEHLEN.
- Die Lucid-Simulation ist **IMPLEMENTIERT und MIT TESTDATEN GEPRÜFT**:
  - LucidTraderEngine V2 mit 37 Regressionstests;
  - die eingefrorenen V1-Dateien sind byte-identisch.
- Laut Protokoll läuft sie nur mit einer Strategie, die P1 besteht. Eine Strategie mit −10 USD pro Trade durch die Simulation zu schicken, ergäbe nur „verliert fast immer“ und keine verwertbare Zahl.
- Dazu sind 15 Lucid-Regelfragen offen (Q1–Q15 in `LUCID_RULES_2026-12-23.md`). Q1, Q3, Q4 und Q14 müssen als Szenario gewählt werden; die Engine setzt dafür keinen Standard.

---

## D. Bewertung und nächste Schritte (Fragen 39–42)

**39. Gibt es eine Strategie, die PULSE R5 robust schlägt?**
**Nein.**
- Keine untersuchte Strategie ist überhaupt positiv.
- R5 selbst wurde in GENESIS nicht auf der Tick-Datenbank nachgerechnet. R5 ist explorativ auf 1m/Footprint 2026 entstanden und läuft unverändert im Demo-Forward-Test.

**40. Welche Strategie würdest du als Nächstes im Shadow testen?**
- **Keine aus P1.** Keine hat sich qualifiziert, und ein Shadow-Test ohne historischen Nachweis wäre Zeitverschwendung.
- R5 läuft unverändert im Demo weiter.

**41. Was fehlt noch für einen echten unabhängigen Nachweis?**
1. Eine Hypothese, die P1 übersteht.
2. Eine zweite, unabhängige Datenquelle (heute nur ATAS-API).
3. 4RxV-Parität Stufe 2.
4. Klärung der 15 Lucid-Regelfragen beim Support.
5. Echte Gebühren aus einer Brokerabrechnung statt Beispielwerten.
6. Ein unabhängiger Nachrechner auch für P1, so wie bei ORACLE (dort 1.241/1.241 Paare identisch).

**42. Welche fünf nächsten Arbeiten haben den größten Nutzen?**
1. **Neue Hypothese gezielt aus den Befunden ableiten und vor jedem Ergebnis registrieren.**
   - P1 zeigt leichte adverse Selektion bei Einstieg nach dem Impuls.
   - ORACLE zeigt, dass Druck-Flips das Ziel seltener erreichen als die Kontrollen.
   - Eine Gegen- oder Fade-Hypothese wäre ehrlich testbar, weil VAL/FINAL unberührt sind.
2. **Unabhängige Nachrechnung von P1** durch Astra in Python, mit `p1_report.json` und dem Experimentlog aus dem Audit-Paket.
3. **4RxV-Stufe 2**, sobald der Nutzer einen ATAS-Referenzexport erstellt hat.
4. **Fehlende Lücken prüfen:**
   - mit einer zweiten Quelle, sofern kostenlos und zulässig;
   - 2026-03-30 über einen ATAS-Export.
5. **Lucid-Regelfragen Q1–Q15 klären und echte Gebühren hinterlegen.** Dann ist die Simulation sofort einsatzbereit, sobald eine Strategie P1 besteht.

---

## Selbstkritik und Vorfälle

- **Rechnerabsturz am 23.12. um 07:21 MEZ:** Eine zu große Abfrage über die ganze Datenbank hat ihn verursacht. Es gab keinen Datenverlust. Solche Abfragen sind seither verboten; gescannt wird nur noch tageweise.
- **Zweimal vor der Testprüfung committet** (`7776eb8d`, `da8a84b4`); beide Male per Folgecommit behoben. Seitdem wird nur committet, wenn die Testausgabe „OK“ zeigt.
- **CMP-Block berührt:** Ein Tempotest der Tick-Engine lief auf dem CMP-Tag 2026-03-03. Es war nur eine technische Zeitmessung, PnL wurde nicht angesehen.
- **P1-Aufwärmphase:** Sie wurde von 20 auf 21 Tage korrigiert, und zwar vor der ersten Ergebnisansicht. Der alte Lauf ist ungelesen archiviert.
- **Falsche Restzeit:** Ich hatte für den Download einmal eine Restzeit von ≈ 25 min genannt; die Angabe war falsch und wurde korrigiert.
