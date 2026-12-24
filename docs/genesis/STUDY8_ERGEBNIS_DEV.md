# GENESIS Studie 8 – Ergebnis DEV (Nicht-RTH-Sitzungen und strukturelle Flüsse, 1-Minuten-Cache)

**Protokoll:** `STUDY8_PROTOKOLL.md`, eingefroren 2026-12-24T03:42:29Z (`STUDY8_PROTOKOLL.lock.json`, 50 Läufe beim Einfrieren,
Prüfung vor und nach dem Lauf: ok).

**Lauf:**
- DEV 2021-01-04..2024-06-28: 886 Cache-Tage, davon 40 Aufwärmtage und 846 Handelstage.
- Engine `batch1m` (Studie 6), Flat = Sitzungsende − 1 min.
- Bericht: `A:/FOB-Data/_state/research/study8/study8_report_DEV.json`.

**Experimentlog:** 59 → 65 Einträge. Angehängt unter Sperre `EXPERIMENT_LOG.jsonl.lock`, direkt vorher neu gelesen.

## Ergebnis: kein Überlebender

Alle drei Primärhypothesen und alle drei Kontraste sind **netto negativ**, in jeder Kostenstufe.

| ID | Trades | Trefferquote | PF | Erw./Trade (USD) | Netto S1 (USD) | Netto S2 (USD) | p_dir | p_time | Holm | Beta-bereinigte Erw. (USD) | Mechanismus-p | negative Jahre | Long / Short (USD) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| **S01** Tokio-Fluss | 312 | 45,2 % | 0,81 | −6,99 | **−2.181,86** | −2.493,86 | 0,95 | 1,00 | 1,00 | −6,20 | 0,17 | 4 | −1.116 / −1.066 |
| S01R Kontrast | 239 | 40,2 % | 0,70 | −16,18 | −3.866,42 | −4.105,42 | 0,85 | 1,00 | – | −15,72 | – | 4 | −167 / −3.699 |
| **S02** London-Fluss | 327 | 43,7 % | 0,82 | −7,44 | **−2.433,56** | −2.760,56 | 0,80 | 1,00 | 1,00 | −7,38 | 0,63 | 3 | −1.702 / −732 |
| S02R Kontrast (≈ M02) | 272 | 46,3 % | 0,92 | −4,11 | −1.117,16 | −1.389,16 | 0,80 | 1,00 | – | −4,02 | – | 3 | −308 / −809 |
| **S03** Schlussfluss-Umkehr | 307 | 41,0 % | 0,71 | −6,02 | **−1.848,46** | −2.149,96 | 0,85 | 0,95 | 1,00 | −5,32 | 0,45 | 2 | +137 / −1.986 |
| S03R Kontrast | 266 | 44,0 % | 0,72 | −6,56 | −1.744,98 | −2.005,98 | 0,85 | 0,10 | – | −6,00 | – | 4 | −171 / −1.574 |

**Gate je Primärhypothese:**
- Bestanden ist nur „≥ 200 Trades“ (312 / 327 / 307).
- Nicht bestanden sind alle übrigen Punkte: PF, Erwartung, S2, Kontrollen (Zufallsrichtung und Zeit-Placebo), Holm, Beta-bereinigte
  Erwartung und Mechanismus.
- Kill-Kriterium negative Jahre:

| Hypothese | negative Jahre | Kill (≥ 2) |
|---|---|---|
| S01 | 4 | ja |
| S02 | 3 | ja |
| S03 | 2 | ja |

**Mehrfachtest:**
- Holm über S01–S03: alle 1,00. Block-Bootstrap-p: 0,90 / 0,92 / 0,98.
- `N_global` = max(61, Logstand 59) + 6 = **67**. Inklusive Vorauswahl aus Studie 5: 85.
- Deflated Sharpe bei N = 67: S01 0,004; S02 0,003; S03 0,0004. Bei N = 85 praktisch gleich.
- Studie 7 hatte beim Bericht 9 Einträge geloggt. Der konservative Ansatz von 12 war also ausreichend.

## Einzelbefunde

**S01 Tokio-Eröffnungsfluss → bis London 08:00:**
- In allen 4 Jahren negativ (2021 −1.032, 2022 −824, 2023 −69, 2024-H1 −258 USD). Beide Seiten verlieren.
- Alle 312 Ausstiege sind Zeitausstiege. Der Katastrophen-Stop wurde nie ausgelöst.
- Ø |brutto| 131 Ticks, also große Bewegungen über 6–7 h ohne Richtungsinformation.
- Der Fluss ist zwar „besser“ als die Rendite (+9,18 USD je Trade, p 0,17), aber beide sind negativ.

**S02 London-Eröffnungsfluss → bis 08:30 ET:**
- Nur 2021 leicht positiv (+76 USD), danach negativ.
- Abgrenzung zu M02: Der Flusskontrast schlägt die Rendite **nicht** (−3,33 USD je Trade, p 0,63).
- Die M02-artige Rendite-Variante S02R verliert ebenfalls (PF 0,92). Das bestätigt die frühere Verwerfung von M02.

**S03 Schlussfluss 15:50–16:00 → Umkehr bis 16:59:**
- 2021/2022 leicht positiv (+118 / +99 USD), 2023/2024 klar negativ.
- Short-Seite PF 0,54. Die Umkehr gegen Kaufdruck am Schluss verliert gegen den Drift nach dem Kassaschluss.
- Long-Seite PF 1,07, nicht signifikant und als Teilmenge nachträglich, wird **nicht** verfolgt.

## Beobachtungen außerhalb der Hypothesen (nur beschreibend, keine neue Hypothese)

Die Beta-Kontrolle („immer long, gleiche Zeit, gleiche Dauer“, S1, an allen 846 bzw. 818 Tagen):

| Fenster | PF | Netto (USD) | Ø brutto (Ticks) |
|---|---|---|---|
| Tokio 1. Stunde → London 08:00 | 1,09 | +2.510 | +7,5 |
| London 09:00 → 08:30 ET | 0,93 | −2.693 | −4,8 |
| 16:00 → 16:59 ET | 1,18 | +2.574 | +7,9 |

- Das ist Marktdrift in bestimmten Tageszeiten und nicht Gegenstand dieser Studie.
- Die Overnight-Drift-Familie ist bereits verworfen (M71), und eine Long-only-Regel wäre nachträglich ausgewählt. Daraus wird
  **nichts** abgeleitet.
- Ebenso nur beschreibend: Das Zeit-Placebo mit gleicher Seite verdient bei S01/S02 im Mittel positiv (+2.862 / +10.704 USD je Seed).
  Das spiegelt dieselbe Nacht-Drift-Exposition in den Placebo-Fenstern wider.

## Nicht getestet (laut Protokoll unterpowert oder ausgeschlossen, vor dem Lauf festgelegt)

- **Unterpowert (< 200 Ereignisse auf DEV):**

| Kalender-Hypothese | Ereignisse |
|---|---|
| Monatsende | 42 |
| Quartalsende | 14 |
| Opex-Freitag | 42 |
| Montag nach Opex | 42 |
| VIX-Verfall | 42 |
| Roll-Woche | ≈ 70 |
| Vor-Feiertag | ≈ 30 |
| Sonntag-Eröffnung | ≈ 175 |

- **Settlement-Viertelstunde 16:00–16:15:** gleicher Mechanismus und gleiches Fenster wie S03.
- **Europa-03:00-Spannenausbruch:** ORB-Familie und M02/M71.

## Fazit

- Studie 8 liefert **keinen Kandidaten**. Keine VAL.
- Die Nicht-RTH-Eröffnungsflüsse (Tokio, London) und die Schlussfluss-Umkehr tragen auf MNQ 1m 2021–2024 nach Kosten keine Information
  über Richtung, die Drift oder Zufall schlägt.
- Kalender-Effekte sind mit einem Kontrakt und DEV-Länge nicht testbar.
