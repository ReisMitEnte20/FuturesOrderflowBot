# GENESIS Studie 12 – Vorregistrierung (Scalping 1–5 min, tickgenau, 8 Hypothesen)

**Status:** vorab registriert am 24.12.2026, **vor** jedem DEV-Ergebnis dieser Studie. Auf DEV wurde für diese Studie nichts gerechnet,
auch keine Ereigniszählung.

**Lock:** `STUDY12_PROTOKOLL.lock.json` mit SHA256 dieses Dokuments, `STUDY12_LITERATUR.md`, `research/genesis-engine/study12.py` und
`test_study12.py`. Ausführung über `fastexec.py`/`tickengine.py` (unverändert, Gleichheit mit der Tick-Engine per Test abgesichert).

## 0. Ausgangslage und was die Kosten erzwingen

- **Kosten:** C_RT ≈ 3,56 Ticks (Markt ein und aus, S1 = 1 Tick Slippage je Seite, Gebühr aus `config/`).
- **Break-even:** Ein symmetrischer Scalp mit Ziel = Stop = 12 Ticks braucht eine Trefferquote > (12 + 3,56) / 24 ≈ 65 %.
  Bei 10–30 s Haltedauer ist die mittlere Bewegung < 3 × C_RT (G01).
- **Folgerung:**
  - **Nur seltene, starke Ereignisse** mit Haltedauer 1–5 min und großer Bewegung je Trade.
  - **Nur Markt-Ausführung:** Limit-Einstiege mit Trade-Through-Regel sind adverser Selektion ausgesetzt (Studie 4, DeLise 2024). Mit
    Queue-Annahmen bräuchte es Bid/Ask, das wir nicht erfinden. Begründung in `STUDY12_LITERATUR.md` Abschnitt 1.
  - Kein Ziel (Take-Profit): nur fester Stop und Zeitausstieg. Damit gibt es keine Annahme über Limit-Fills.
- **Bericht je Hypothese:** Trades/Tag, Gebührenanteil (Gebühren / |Brutto|) und mittlere |Bruttobewegung| in Ticks gegen C_RT.

## 1. Daten und Ausführung

- **Ticks:** Tick-DB `MNQ.CONT`, nur DEV-Tage mit 1m-Cache (Status COMPLETE*), `check_use("development")`.
  - **Je Tagesdatei** durch den Resource-Guard gelesen (Spalten Zeit, Preis, Volumen, Aggressorseite); Checkpoint je Tag.
  - Kein Bid/Ask, kein Orderbuch.
  - Kein 5s/10s-Cache: Die Ereignisse brauchen Trade-Auflösung, und die Laufzeit je Tag ist mit `fastexec` tragbar.
- **Signal** beim Ereignistrade i; es nutzt nur Trades ≤ i.
  - **Fill** am ersten Trade ≥ t_i + 100 ms (Latenz wie PULSE-Spezifikation) zum Preis ± Slippage (S1 = 1, S2 = 2 Ticks).
  - Fester Stop ab Fill; Zeitausstieg am ersten Trade ≥ Fill + Haltedauer; Flat 15:59 ET.
- **Je Hypothese:** eine Position zugleich (Ereignisse während einer Position verfallen), höchstens 3 Trades je Tag (die ersten 3).
- **Historie:** Schwellen aus den 20 vorhergehenden Cache-Tagen (`Hist12`), Update **nach** dem Tag. Das Vortages-RTH-Hoch/-Tief gilt
  nur, wenn der vorige Cache-Tag der unmittelbare Vorhandelstag ist. Die ersten 20 Tage sind Aufwärmphase.

## 2. Hypothesen (alle Parameter ex ante festgelegt, kein Raster)

| ID | Mechanismus / Literatur | Regel |
|---|---|---|
| **X01** | Nachrichtensprünge setzen sich fort (Xiao/Yin/Zhao 2020; Andersen et al. 2003) | Trades in [08:30:00, 08:31:00) ≥ 4 × mittlere Trades je Minute in [08:20, 08:30), als Veröffentlichungs-Proxy ohne Kalender. J = letzter Preis vor 08:31 − letzter Preis vor 08:30, \|J\| ≥ 12 Ticks. Signal beim letzten Trade vor 08:31 in Richtung J; Stop = clip(\|J\|, 12, 80); Haltedauer 5 min |
| **X02** | dasselbe um 10:00 ET | wie X01 mit 10:00 und Basis 09:50–10:00 |
| **X03** | Sprünge **ohne** Nachricht kehren um (Xiao/Yin/Zhao 2020; Drift-Bursts kehren um, arXiv 2601.08974) | RTH 10:15–15:30 ohne 14:00–14:30. R30 = Preis − letzter Preis ≤ t − 30 s. Ereignis (Beginn der Bedingung): \|R30\| ≥ 6 × M30. M30 = Mittel der Tagesmediane von \|R30\| (30-s-Raster RTH) der 20 Vortage. **Gegenrichtung**; Stop = clip(\|R30\|, 12, 80); 5 min |
| **X04** | Stop-Kaskade an Marken mit Stop-Häufung (Osler 2005) | Erster RTH-Trade ≥ Vortages-RTH-Hoch + 2 (bzw. ≤ Tief − 2). Dieser erste Bruch muss in 09:45–15:30 liegen, mit Volumen-Burst: Volumen der letzten 30 s ≥ 3 × mittleres 30-s-Volumen der 9,5 min davor. Fortsetzung; Stop 12; 3 min |
| **X05** | dasselbe am Overnight-Hoch/-Tief (Sitzungsbeginn bis 09:30) | erster RTH-Bruch in 09:35–11:30, sonst wie X04 |
| **X06** | Einzelner Groß-Print trägt Information (Chan/Fong 2000; Kyle 1985) | RTH 09:45–15:30, Tradegröße ≥ max(30, q99,99 der RTH-Tradegrößen der 20 Vortage, gemittelt). Aggressorrichtung; Stop 12; 2 min |
| **X07** | Persistente Imbalance und Gamma-Fluss (Chordia/Roll/Subrahmanyam; Boehmer/Wu; Baltussen et al. 2021) | Gleitendes 60-s-Fenster in RTH 09:45–15:30. Volumen ≥ QV60 (Mittel der Tages-q99 nicht überlappender 60-s-Volumina der 20 Vortage), \|Kauf − Verkauf\| / Volumen ≥ 0,5 und Preisänderung im Fenster in Imbalance-Richtung ≥ 8 Ticks (Beginn der Bedingung). Fortsetzung; Stop 12; 2 min |
| **X08** | Mikro-Kaskade, Stop-/Liquidationskette (Osler 2005; Intensitäts-Bursts arXiv 2408.06519) | RTH 09:35–15:30. Preisänderung in 3 s ≥ 10 Ticks, ≥ 80 % des Fenstervolumens aggressiv in Bewegungsrichtung (Beginn der Bedingung). Fortsetzung; Stop 10; 60 s |

### Abgrenzung zu Verworfenem und Getestetem

- **X01/X02 vs. Studie 6 H04/H05** (08:30/10:00-Reaktion → Umkehr über 30–55 min, 1m): Hier wird die **Fortsetzung** über 5 min
  tickgenau geprüft, mit Burst-Proxy und Sprungschwelle.
  - Das H04/H05-Ergebnis war beim Schreiben bekannt (weiches Leck, offengelegt).
  - Event-Tage als Risikofilter (H4-P01, M22, G21) sind ein anderes Konzept.
- **X03 vs. S6 H11 / S2 G05 / L4-M14** (Drift-Burst bzw. Extrem-Minuten → Umkehr 30–60 min auf 1m): X03 erkennt auf 30 s, hält 5 min und
  schließt Nachrichtenfenster aus. Es bleibt dieselbe Familie, nahe am Getesteten, offengelegt.
- **X04 vs. Studie 7 K04** (Vortages-Hoch-Bruch, 5-min-Raster, q80-Volumen, bis Flat): X04 steigt tickgenau beim Bruch ein und hält
  3 min (Kaskade, keine Tagesfortsetzung).
- **X05 vs. S6 H06 / Studie 11 C03** (Fehlausbruch am ON-Extrem → Umkehr 60 min): X05 ist die **Fortsetzung** beim Bruch, 3 min.
- **X06 vs. S6 H08** (Großorder-Imbalance ≥ 10 Lots über 60 min): X06 ist ein Einzel-Print-Ereignis mit hoher Schwelle, 2 min.
- **X07 vs. PULSE IMPULSE** (Fluss aus einem POI, q_v 0,80, Pullback-Stop, 2R-Ziel) **und S6 H09** (Intensitäts-z ≥ 2,5, 30 min):
  X07 hat keinen POI, eine q99-Volumenschwelle, keinen Pullback und 2 min Haltedauer. Nah an IMPULSE, offengelegt.
- **X08 vs. PULSE SWEEP** (Umkehr nach Durchstoß): X08 handelt die **Fortsetzung** auf 3-s-Skala, 60 s.
- **Nicht aufgenommen** (siehe Literatur Abschnitt 6): runde Zahlen, VPIN, Absorption, Sweep-Umkehr, L1-OFI, Pre-Release-Drift,
  FOMC-Minuten (zu wenige Ereignisse), Limit-Scalps.

## 3. Kontrollen

1. **Zufallsrichtung** (20 Seeds): gleicher Ereignistrade, Stop und Haltedauer, zufällige Seite → `p_dir`.
2. **Kausales Timing-Placebo** (20 Seeds): gleiche Seite, Stop und Haltedauer. Entscheidung zu einer zufälligen Zeit 60..1800 s
   **nach** dem Ereignis (letzter Trade ≤ T + U), nur vor Flat → `p_time`.
   - Nie vor dem Ereignis; das ist die Lehre aus dem C02-Audit.
   - Die Haltedauer ist fest, also gibt es keine Stoppzeit-Verzerrung.
3. **Drift/Beta:** Netto minus „immer long zur selben Sitzungsminute, Haltedauer aufgerundet auf Minuten, gleiche Kosten“, Mittel über
   alle gehandelten Tage (Raster = erster Trade ≥ jeder Sitzungsminute). Block-Bootstrap des Tagesüberschusses → `p_beta`.
4. **Seiten-Symmetrie:** Long/Short getrennt, `p_short_neg`.

## 4. Gate (je Hypothese, alle Punkte Pflicht, wie Studie 7)

- ≥ 200 Trades.
- PF ≥ 1,10 (S1).
- Erwartung > 0.
- Netto S2 > 0.
- `p_dir` < 0,10.
- Holm-p ≤ 0,20 über 8.
- Kill bei ≥ 2 negativen DEV-Jahren.
- **(a)** Beta-Überschuss > 0 **und** `p_beta` < 0,10.
- **(b)** Short nicht signifikant negativ.
- **(c)** `p_time` (kausal) < 0,10.
- Höchstens 3 Trades je Tag.
- **Bericht:** DSR mit N_bekannt und N_konservativ.
  - N_bekannt = geloggte Konfigurationen vor Studie 12, beim Auswerten aus dem Log gelesen (beim Einfrieren 75 Einträge;
    eine parallel laufende C02X zählt mit, sobald sie geloggt ist) + 8.
  - N_konservativ = N_bekannt + 12 + 18.

## 5. Tests vor dem Einfrieren (`test_study12.py`, nur synthetische Ticks)

- **Eingespielte Ereignisse** werden je Hypothese mit richtiger Seite erkannt. X01 entscheidet am letzten Trade vor 08:31.
- **Präfix-Kausalität** aller Ereignisse: Trades nach i fehlen oder sind verändert (Preis, Volumen, Seite).
- **Historie:** 20 Vortage; Vortages-Hoch nur bei lückenlosem Vortag.
- **Ausführung:** Fill = erster Trade ≥ t_i + 100 ms plus Slippage; höchstens 3 Trades je Tag.
- **Kontrollen:** Das Timing-Placebo entscheidet nur ≥ 60 s nach dem Ereignis; 20 Seeds.
- **Mutationsprobe**, alle müssen erkannt werden:
  - Lookahead in R30;
  - Vortages-Hoch = heutiges Hoch;
  - Placebo vor dem Ereignis;
  - Historie ohne Vortagsprüfung;
  - Nachrichtenentscheidung erst nach der Minute.

## 6. Ablauf

1. Einfrieren.
2. `study12.py run` (verweigert ohne gültigen Lock, Wiederaufnahme per Checkpoint), dann `report`, dann `report --log`. Das Log wird
   unter der Sperrdatei ergänzt und unmittelbar davor neu gelesen.
3. `STUDY12_ERGEBNIS_DEV.md`, auch bei negativem Ergebnis, mit der Kostenanalyse: Was macht die Kostenstruktur unmöglich?
4. **Besteht eine Hypothese:** Stopp, keine VAL, Meldung.
5. **Besteht keine:** keine Nachoptimierung.

## 7. Änderung v2 (24.12.2026, während des Laufs, nur Laufzeit)

**Anlass:**
- Nach 491 von 886 Tagen stieg die Laufzeit auf etwa 25 s je Tag.
- Ursache: `execute` simulierte **alle** Kandidaten eines Tages (bei X07/X08 an volatilen Tagen Tausende Beginn-Ereignisse) und kürzte
  erst danach auf 3 Trades.

**Änderung (nur `execute`):**
- Die Signalliste wird in wachsenden Präfixen (32, 128, 512, …) an `fastexec` gegeben, bis 3 Trades vorliegen.
- `fastexec` verarbeitet Signale streng sequenziell (ein Signal hängt nur von früheren Trades ab). Die ersten 3 Trades eines Präfixes
  sind deshalb **identisch** mit den ersten 3 Trades der vollen Liste.

**Absicherung:**
- Neuer Test `check_prefix_execution_equal` (900 Kandidaten, Vergleich mit der vollen Liste).
- Stichprobe: bereits gerechnete Tage werden mit v2 neu gerechnet und gegen v1 verglichen (Ergebnis im Ergebnisdokument).

**Keine inhaltliche Änderung:** Hypothesen, Parameter, Kontrollen und Gate bleiben unverändert. Die 491 mit v1 gerechneten Tage
bleiben gültig.

**Lock:**
- Neu: `STUDY12_PROTOKOLL.v2.lock.json`.
- `STUDY12_PROTOKOLL.lock.json` (v1) bleibt als Nachweis erhalten; er verifiziert die geänderten Dateien nicht mehr, das ist so
  beabsichtigt.
