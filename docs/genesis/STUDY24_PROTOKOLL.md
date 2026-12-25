# Studie 24 — Intraday-Momentum der letzten halben Stunde (Retest von L4-M01 auf MNQ-Tickdaten)

Vorab registriert und vor dem ersten Lauf eingefroren (`STUDY24_PROTOKOLL.lock.json`, Version STUDY24-v1).
Runner: `research/genesis-engine/study24.py`, Tests: `test_study24.py`.

## Einordnung: Retest, kein neuer Mechanismus

- **Familie:** L4-M01 „Market Intraday Momentum“ = ALPHA-004 M23 „End-of-Day-Momentum“ = ALPHA IV H4-I01.
  - ALPHA-004: M23 **blockiert** (Daten endeten 12:00 NY). `docs/alpha4/WHAT_WE_ALREADY_TRIED.md` nennt EOD-Momentum unter „Was nur
    mit besseren Daten neu prüfbar ist (einzige legitime ‚Neu‘-Kandidaten)“: voller RTH-Tag.
  - ALPHA IV H4-I01 (`research/alpha4/experiments/i01_run.py`): **verworfen**. QQQ-1h (Klasse D, ≈ 2 Jahre, Prädiktor erste
    Sitzungs**stunde** bzw. Vortagesschluss → 10:30; Holm 0,47) und NQ=F-1h (Klasse C, Handel 15:00–16:00, Vorzeichen umgekehrt).
  - Schwächen dieses Tests: Stundenbalken trennen weder die erste noch die letzte halbe Stunde; ETF-Ersatz statt MNQ; kurze
    Stichprobe; keine tickgenaue Ausführung mit Kosten.
- **Prior negativ:** Studie 13 (`STUDY13_LITERATUR.md`) hat bewusst keinen Batch dieser Familie gestartet: ALPHA IV verworfen,
  Zusammenbruch des Kurzfrist-Trends auf Kleintick-Futures (Kurth/Eisler/Rej/Bouchaud 2026), Industrie-Notizen seit 2021,
  Rauschband-Familie durch C02X geschlossen. Das gilt weiter. **Die Erwartung ist gering.**
- **Warum trotzdem:** Es ist der meistzitierte Intraday-Effekt auf Indexebene, und unsere Daten erfüllen jetzt genau die
  Retest-Bedingung (MNQ-Ticks, voller RTH-Tag, exakte Halbstunden, tickgenaue Ausführung mit Kosten). Ein sauberes Negativ schließt
  die Familie auf guten Daten. Entscheidung des Hauptstrangs; der Nutzer hat eigenständige Tests freigegeben und ausdrücklich
  gewünscht, frühere Ansätze mit dem neuen Wissen erneut zu prüfen.
- **Register:** Zählt als Retest der Familie. Die ALPHA-IV-Konfigurationen (4 auf QQQ plus NQ-Replikation) gehören zur Familie;
  die Auswahl innerhalb der Studie deckt die Zufallsregel-Kontrolle über alle 72 Varianten je Fold ab.

## Literatur (Klasse B, nicht aus DEV abgeleitet)

- Gao, Han, Li, Zhou (2018): „Market intraday momentum“, Journal of Financial Economics 129(2). Die Rendite der ersten halben Stunde
  (Vortagesschluss → 10:00) und die der vorletzten halben Stunde (15:00–15:30) sagen die letzte halbe Stunde (15:30–16:00) voraus;
  stärker an Tagen hoher Volatilität.
- Baltussen, Da, Lammers, Martens (2021): „Hedging demand and market intraday momentum“, Journal of Financial Economics 142(1).
  Über 60 Futures; Mechanismus: Gamma-Absicherung der Händler, Fluss in Tagesrichtung zum Schluss.
- Zhang/Hua (2024, Risks 12(11)): Effekte zuletzt schwächer.

## Daten

- MNQ, kontinuierliche Tick-DB, nur Tage mit geprüftem Manifest (`xmarket.good_days`). Genutzt werden nur Zeit und Preis der Trades.
- DEV 2021-01-01..2024-06-30. Robustheit 2019-05-06..2019-12-31 (Registerblock Y2019 robustness) und 2020 (Y2020 stress).
- Vorlauf je Teilstück: 21 Handelstage davor (nur für Vortagesschluss und |r1|-Historie, keine Trades).
- Keine reservierten Daten (VAL 2H2024, FINAL 2025, CMP 2026, FWD).

## Definitionen (Zeiten ET)

- **p(h:m)** = Preis des letzten MNQ-Trades mit Zeit ≤ h:m:00.
- **Vortagesschluss C₋₁** = p(16:00) des vorherigen Handelstags laut Kalender. Fehlt dieser Tag in den geprüften Tagen, gibt es
  keinen Handel.
- **Renditen:**
  - r1 = ln(p(10:00) / C₋₁): erste halbe Stunde inklusive Overnight, wie Gao et al.;
  - r1rth = ln(p(10:00) / p(09:30)): nur die erste RTH-halbe Stunde;
  - r12 = ln(p(15:30) / p(15:00)): vorletzte halbe Stunde.
- **Signale** (Vorzeichen 0 → kein Handel):
  - R1 = sign(r1);
  - R12 = sign(r12);
  - R1R12 = sign(r1), nur wenn sign(r1) = sign(r12) ≠ 0;
  - R1RTH = sign(r1rth).

## Ausführung

- **Informationsstand:** alle Trades ≤ 15:30:00. Entscheidungstrade = erster Trade danach. Marktorder 100 ms später (erster Trade
  ≥ t_k + 100 ms und nach k), 1 Tick Slippage. Zwischen der letzten genutzten Information und dem Fill liegen also ≥ 100 ms.
- **Stop:** 100 bzw. 400 Ticks ab Fill (400 ≈ ohne Stop, literaturnah). Kein Ziel, kein Break-even, kein Trailing.
- **Flat 15:59:** erster Trade ≥ 15:59, zu Trade − 1 Tick. Positionsmanager `study23.manage` (fastexec-Regeln).
- Verkürzte Handelstage (Flat vor 15:59) und Tage ohne Vortagesschluss: kein Handel.
- 1 MNQ, höchstens 1 Trade je Tag und Grundeinstellung.
- **Kosten:** `batch1m._cost()` (Werte aus der Konfiguration). Primär S1G = S1 + 0,8 Tick Gutschrift je Runde (G26), Stress S1.
- **Kontrolle:** Gegenrichtung, gleicher Stopabstand ab Fill, gleicher Ausstieg.

## Merkmale und Varianten

- **hv:** |r1| ≥ Median |r1| der bis zu 20 vorherigen Tage (mindestens 10 Werte, sonst falsch). Nach Gao et al. ist der Effekt an
  Tagen hoher Volatilität stärker.
- **day_f:** Seite · (p(15:30) − p(09:30)) > 0, also Signal in Richtung der RTH-Tagesbewegung bis 15:30 (Nähe zum Gamma-Kanal nach
  Baltussen et al.).
- **Varianten:**
  - Grundeinstellungen: 4 Signale × 2 Stops = 8;
  - Filter: keiner, ein oder zwei Literale = 9;
  - zusammen **72 Varianten je Fold**.

## Auswertung und Gate (wie Studie 23)

- **DEV-Walk-Forward:** Folds 2021→2022, 2021–22→2023, 2021–23→2024H1.
  - **Zulässig** im Training: ≥ 50 Trades je Trainingsjahr, PF(S1G) ≥ 1,10, Netto > 0.
  - **Auswahl:** höchstes t der Tagessummen.
- **Gate DEV:**
  - Trades ≥ 100;
  - PF(S1G) ≥ 1,15;
  - S1 > 0;
  - jedes OOS-Jahr > 0;
  - Bootstrap p < 0,05;
  - Zufallsregel p < 0,10;
  - Zufallsrichtung p < 0,10.
- **Robustheit 2019/2020:** Die im dritten Fold gewählte Regel wird unverändert auf 2019-05-06..2020-12-31 angewendet. Gate:
  - Netto S1G > 0;
  - Netto S1 > 0;
  - PF ≥ 1,10;
  - Trades ≥ 40.
- **Beschreibend:** R1|SL400 ohne Filter (literaturnah) in der Robustheit; alle 8 Grundeinstellungen ohne Filter auf DEV und
  2019/2020.
- **Bestanden heißt:** DEV-Gate **und** Robustheits-Gate erfüllt. Erst dann käme ein eigenes Protokoll für VAL 2H2024, nur mit
  Freigabe des Nutzers.

## Teststärke

- Ein Trade je Tag, etwa 630 OOS-Tage.
- Ein echter Effekt mit Jahres-Sharpe 1 ergibt t ≈ 1,6 und PF ≈ 1,17. Er besteht den Bootstrap (p < 0,05) also nur knapp, in etwa
  der Hälfte der Fälle.
- Die Studie kann einen schwachen echten Effekt verpassen. Ein Bestehen hieße einen deutlich stärkeren Effekt.

## Grenzen

- Retest einer verworfenen Familie. DEV ist durch 23 Studien verbraucht; ein Bestehen wäre nur ein schwacher Kandidat.
- Reines Preis-/Zeitsignal, kein Orderflow.
- Keine Orders, kein Scharfschalten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests (7):**
  - Anzahl Varianten;
  - Renditen und Seiten;
  - hv nur aus Vortagen;
  - Momentum-Tag: Fill ≥ 15:30 + 100 ms, Ausstieg flat_time, Netto > 0, Kontrolle < 0, Merkmalsbits;
  - r12 gegen r1 (Umkehrtag);
  - Stop 100;
  - ohne Vortagesschluss kein Handel.
- **Synthetischer Report** (ein Muster in R1R12|SL400 bei hv eingepflanzt):
  - Plant: in allen 3 Folds R1R12|SL400 gewählt (Fold 1 ohne Filter, Folds 2/3 mit hv); DEV-Gate bestanden; 362 Trades;
    Zufallsregel p 0,003, Zufallsrichtung p 0,000, Bootstrap p 0,0002.
  - Rauschen, Seed 1: Netto −566, Zufallsregel p 0,81, fällt durch.
  - Rauschen, Seed 2: Netto +953, Zufallsregel p 0,19, Zufallsrichtung p 0,22, Bootstrap p 0,13, fällt durch.
- **Probelauf** 2021-01-04..2021-02-05, 25 Tage, nur Anzahlen (keine Ergebnisse angesehen):
  - etwa 0,5 s pro Tag; 6–8 Ereignisse pro Tag;
  - MLK-Tag 2021-01-18 (verkürzt) korrekt ohne Ereignis;
  - Anzahlen: R1 48, R12 48, R1RTH 48, R1R12 22; hv 92 / nicht hv 74.
- **Register:** keine frühere GENESIS-Studie dieser Familie; Vorgänger ist ALPHA IV H4-I01 (siehe Einordnung).
