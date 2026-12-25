# Studie 21 — NQ und ES zusammen: Divergenz-Rückkehr und SMT, Ausführung in MNQ (Walk-Forward)

**Status: EINGEFROREN** am 25.12.2026 (`STUDY21_PROTOKOLL.lock.json`, Version STUDY21-v1), nach dem Probelauf mit echten
ES-Daten und vor dem ersten Lauf. Änderungen nur noch als neue Version.

Vor dem Einfrieren wurden ES-Dateien gelesen:
- Strukturprüfung an 3 Tagen;
- Probelauf an 30 Tagen (2024-01-29..2024-03-11), nur Anzahlen und Laufzeit, keine Ergebnisse angesehen.

Runner: `research/genesis-engine/study21.py`, Tests: `test_study21.py`, Datenzugriff: `xmarket.py`.

**Auftrag des Nutzers vom 24.12.2026:** S&P 500 (ES) für die Richtung nutzen und im Nasdaq ausführen, wie es der Trader macht, den der Nutzer auf Instagram gesehen hat.

## Daten

- MNQ.CONT und ES.CONT aus der lokalen Tick-DB, beide mit Aggressor.
- ES wird mit derselben Pipeline geladen (`dlm.py` mit FobApiProbe; Konfiguration außerhalb des Repos).
- Es zählen nur Tage, die in **beiden** Märkten den Status COMPLETE* haben (`xmarket.common_days`).
- Es wird immer nur ein Tag je Instrument geladen.

## Signale

Raster: 1 Minute von 09:30 bis 16:00 ET. Entscheidungen fallen nur im Fenster 09:35–15:45 am Minutenschluss.

- **Informationsstand:** alle Trades beider Märkte mit Zeit ≤ Minutenende.
- **Entscheidungstrade:** der erste MNQ-Trade nach dem Minutenende.
- **Ausführung:** Marktorder 100 ms später per fastexec, Kosten S1. Zwischen der letzten genutzten ES-Information und dem Fill
  liegen damit immer mindestens 100 ms.
- **Vor dem Einfrieren geändert (25.12.):** Der Entwurf nahm den letzten MNQ-Trade vor dem Minutenende. Dann konnte der Fill
  schon wenige Millisekunden nach der letzten ES-Information liegen. Bei zwei Märkten ist das unrealistisch günstig.
  Abgesichert durch `test_latency_after_minute_close`; der alte Code fällt dort nachweislich durch.

1. **DIV, Divergenz-Rückkehr** nach Mesfin 2026 (Klasse B, aus der Literatur, nicht aus DEV):
   - Signal: D = ln-Rendite(NQ) − b · ln-Rendite(ES) über `look` ∈ {30, 60} Minuten.
   - Varianten für b:
     - **roh:** b = 1;
     - **beta:** b = OLS-Beta ohne Konstante aus den 1-Minuten-Renditen der 20 vorherigen gemeinsamen Tage. Mindestens 10 Tage, sonst kein Signal.
   - Auslöser: erstes Überschreiten von |D| ≥ thr ∈ {0,2 %; 0,3 %; 0,4 %}. Erst wenn |D| wieder unter thr fällt, kann erneut ausgelöst werden. Ein Auslöser außerhalb des Fensters wird nicht nachgeholt.
   - Richtung gegen die Abweichung: Ist NQ zu stark, wird MNQ geshortet.
   - Stop fest: 40 oder 80 Ticks.
2. **SMT** (Smart Money Technique, Praxis):
   - Genau einer der beiden Märkte macht in Minute i ein neues Hoch des Fensters, der andere nicht → MNQ Short. Bei Tiefs → Long. Beides zugleich → kein Signal.
   - Fenster: seit 09:30 („S“) oder die vorherigen 60 Minuten („W60“).
   - Bestätigung: keine, oder das NQ-Minutendelta zeigt in Trade-Richtung („dlt“).
   - Stop: 1 Tick hinter dem NQ-Extrem seit 09:30. Er muss 4–60 Ticks entfernt sein, sonst kein Trade.
3. **Ausstiege:** R1, R2 (je maximal 30 Minuten), T30 oder T60 (Zeit-Ausstieg, Stop bleibt).

**Grundeinstellungen:** 24 DIV + 4 SMT = 28. Mit 4 Ausstiegen sind das 112 Kombinationen.

## Kontext-Merkmale (2)

- **open90:** Entscheidung vor 11:00 ET.
- **day_f:** MNQ steht seit 09:30 bereits in Trade-Richtung (Tagestrend).

Filter: keiner, ein Literal oder zwei Literale = 9. Insgesamt **1.008 Varianten je Fold**, deutlich weniger als in den Studien 17 und 20.

## Walk-Forward und Gate

Unverändert wie in Studie 17. Den Code der Auswertung habe ich übernommen und nur die Namen angepasst.

- **Folds:** 2021 → 2022, 2021–2022 → 2023, 2021–2023 → 2024H1. Höchstens eine offene Position.
- **Zulässig:** Trades ≥ 50 je Trainingsjahr, PF(S1G) ≥ 1,10, Netto > 0. Ausgewählt wird die höchste t-Statistik.
- **Gate:** Trades ≥ 100; PF(S1G) ≥ 1,15; Netto S1 > 0; jedes OOS-Jahr > 0.
- **Prüfungen:** Bootstrap p < 0,05; Zufallsregel p < 0,10; Zufallsrichtung p < 0,10; Beta-Überschuss > 0 mit p < 0,10.
- **Beschreibend:** DIV, 60 Minuten, 0,3 %, roh, 40 Ticks, T60, ohne Filter, je Jahr berichtet. Das ist die Mesfin-nahe Einstellung.

## Grenzen

- DEV 2021–2024H1 ist für MNQ stark genutzt. Diese **Signalfamilie** (zweiter Markt) wurde aber nie auf DEV angesehen.
- Ein Bestehen macht sie zum Kandidaten für VAL 2H2024. VAL zu öffnen braucht die Freigabe des Nutzers.
- Keine Orders, kein Scharfschalten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests (7), alle grün:**
  - Raster und Regeln;
  - Minuten-Hoch/-Tief ohne Vorgriff;
  - DIV-Auslöser mit Neu-Armierung, ohne Nachholen;
  - SMT: Divergenz, beide neu → nichts, Delta-Bestätigung;
  - Beta-Schätzung;
  - Durchlauf eines künstlichen Tages über fastexec: NQ steigt bei flachem ES → nur DIV-Short, ohne Vortage nur „roh“;
  - **neu:** Latenz nach dem Minutenschluss. Fill ≥ Minutenschluss + 100 ms, auch wenn der letzte MNQ-Trade 200 ms vor dem
    Minutenschluss liegt.
- **Synthetischer End-to-End-Test der Auswertung** (nach der Änderung wiederholt):
  - Das eingebaute Muster (DIV, 30 Minuten, 0,2 %, beta, 80 Ticks, T60) wird gewählt und besteht das Gate
    (Bootstrap p 0,003, Zufallsregel p 0,003).
  - Rauschen fällt durch (p 0,99 / 0,92).
- **ES-Datenprüfung** (25.12., 104 vollständige ES-Tage zu diesem Zeitpunkt; der Feiertag 19.02.2024 ist PARTIAL):
  - jeder Trade hat eine Aggressor-Seite, die Zeitstempel sind sortiert, die Preise plausibel;
  - die 1-Minuten-Renditen NQ/ES korrelieren gleichzeitig zu 0,87–0,96, um eine Minute versetzt ≈ 0 (−0,08 bis −0,03).
    Es gibt also keinen Zeitversatz zwischen den Quellen.
- **Probelauf mit ES-Daten** (nur Anzahlen und Laufzeit; Stand vor der Latenz-Änderung, die die Anzahl der Auslöser nicht
  berührt):
  - 20 Aufwärmtage, dann 10 Tage 2024-02-27..2024-03-11;
  - 36–217 Ereignisse je Tag über alle 28 Grundeinstellungen;
  - Summen: DIV-beta 186, DIV-roh 254, SMT-S 351, SMT-W60 465;
  - Beta NQ/ES 1,22–1,27, ungefähr 2 s je Tag.

## Lauf

- **Start:** erst, wenn das ES-DEV-Fenster geladen ist (2020-11-20..2024-06-30, einschließlich 20 Aufwärmtagen für Beta).
- **Stichprobe:** nur gemeinsame COMPLETE*-Tage. Ihre Zahl wird im Ergebnis neben der Zahl der MNQ-DEV-Tage berichtet.
- **Durchführung:** 3 Teile parallel über die Ressourcenwache, Tag für Tag.
- **Danach:** `study21.py report`, dann `report --log`.
