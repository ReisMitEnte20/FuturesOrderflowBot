# GENESIS Studie 8 – Vorregistrierung (Batch: Nicht-RTH-Sitzungen und strukturelle Flüsse, 1-Minuten-Cache)

**Status:** vorab registriert am 24.12.2026, **vor** jedem Ergebnis dieser Studie. Die Hypothesen wurden ausgewählt und die
Ereigniszahlen aus dem Kalender abgeschätzt, **ohne** DEV-Renditen anzusehen.

**Lock:** `STUDY8_PROTOKOLL.lock.json` mit SHA256 dieses Dokuments sowie von `research/genesis-engine/study8.py` und `test_study8.py`.

**Abgrenzung:**
- Parallel läuft Studie 7 (RTH-Fortsetzung/Trend). Studie 8 enthält **keine** RTH-Trend-/Fortsetzungsregel.
- Alle Einstiege liegen außerhalb 09:30–15:59 ET, mit Ausnahme der Entscheidung um 16:00 ET bei S03 (nach dem Kassaschluss).

## Mehrfachtest-Bilanz

- Vor Studie 8: **49** Konfigurationen im Experimentlog (PULSE/ORACLE, Studien 2–6).
- Studie 7: Zahl beim Einfrieren unbekannt. Konservativ angesetzt mit **12**, ersetzt durch die tatsächliche Zahl, falls Studie 7 beim
  Bericht schon geloggt ist (es gilt der größere Wert).
- Studie 8 fügt **6** hinzu (3 Primär, 3 Kontrast).
- Daraus folgt `N_global = max(49 + 12, Logstand beim Bericht) + 6`. Zusätzlich wird nachrichtlich `N_global + 18` berichtet
  (Vorauswahl aus Studie 5).

## 1. Kandidatenliste und Prüfung auf Teststärke bzw. Ausschluss (vor dem Lauf)

Regel aus dem Auftrag: Hypothesen, die auf DEV (846 handelbare Tage, 01/2021–06/2024) erwartbar **keine 200 Trades** erreichen, werden als
**unterpowert** erklärt und **nicht** getestet. Es gibt keine Anpassung, nur um auf die Zahl zu kommen.

| ID | Idee | Ereignisse auf DEV (Kalender, ohne Renditen) | Entscheidung |
|---|---|---|---|
| S01 | Tokio-Kassaeröffnung: Fluss der ersten Stunde → Fortsetzung bis zur London-Eröffnung | täglich, oberes Tertil ≈ 280 | **getestet** |
| S02 | London-Eröffnung: Fluss der ersten Stunde → Fortsetzung bis 08:30 ET | täglich, ≈ 280 | **getestet**, mit Pflicht-Abgrenzung zu M02 (§3) |
| S03 | Schlussfluss 15:50–16:00 ET (MOC-Imbalance-Phase) → Umkehr nach Kassaschluss bis Sitzungsende | täglich, ≈ 280 | **getestet** |
| C01 | Monatsend-Rebalancing (letzter Handelstag, 15:00–16:00 ET) | 42 | unterpowert, nicht getestet. Zudem nahe Turn-of-Month (M42, verworfen) |
| C02 | Quartalsend-Markierung (L4-M48) | 14 | unterpowert, nicht getestet |
| C03 | Opex-Freitag (Pinning; Ni/Pearson/Poteshman 2005) | 42 | unterpowert; Opex M45 schon getestet und verworfen |
| C04 | Montag nach Opex (Unpinning; Baltussen et al. Gamma) | 42 | unterpowert, nicht getestet |
| C05 | VIX-Verfall (Mittwoch) | 42 | unterpowert, nicht getestet |
| C06 | Roll-Woche (2. Woche vor Quartalsverfall) | 14 Wochen ≈ 70 Tage | unterpowert, nicht getestet |
| C07 | Vor-Feiertags-Drift (Ariel 1990; Lakonishok/Smidt 1988), Intraday-Einstieg | ≈ 30 | unterpowert; M43 schon getestet |
| C08 | Sonntag-Eröffnung (erste Stunde nach dem Wochenende) → Fortsetzung | ≈ 175 Wochen | unterpowert (< 200), nicht getestet |
| C09 | CME-Settlement-Viertelstunde 16:00–16:15 ET (15:00–15:15 CT) als eigene Fluss-Regel | täglich | **nicht getestet**: überschneidet sich mit S03 (gleiches Fenster nach dem Schluss). Es wird nur eine Hypothese je Mechanismus geprüft |
| C10 | Europa-Eröffnung: Spannenausbruch 03:00 ET → Fortsetzung | täglich | **ausgeschlossen**: ORB-Familie (Marx 2026) und London-Open (M02/M71) sind verworfen |

**Weitere Ausschlüsse:**
- Asien-Rendite-Momentum: M01-Familie.
- Nacht-Großorderfluss: Variante von OFN (Studie 5) und H08 (Studie 6).
- Europa-Vola-Überraschung: Variante von N03.
- Sitzungswechsel-Gap: Gap-Familie M04–M06.

**Folge:** In diesem Batch werden **3 Primärhypothesen** getestet, jede mit einem Rendite-Kontrast. Es wurden nicht mehr zulässige
und ausreichend starke Hypothesen gefunden; die Liste wird nicht künstlich aufgefüllt.

## 2. Gemeinsame Festlegungen (wie Studie 6, Engine `batch1m`)

| Punkt | Festlegung |
|---|---|
| Daten | 1m-Cache `A:/FOB-Data/_state/research/bars1m/` (886 DEV-Tage, `COMPLETE*`). Validierung und Ausführungsabgleich siehe Studie 6 |
| Zeitraum | **nur DEV** (`check_use(..., "development")`). VAL/FINAL geschlossen |
| Aufwärmen | 40 Tage. Schwellen expandierend aus gültigen Vortagen (mindestens 40) |
| Ausführung | `batch1m.simulate_one`: Entscheidung T sieht nur Balken mit Beginn < T; Einstieg = Eröffnung des ersten Balkens ≥ T ± Slippage; Stop ab Einstiegsbalken mit Gap-Fill; Zeitausstieg = Eröffnung des ersten Balkens ≥ Ausstiegszeit. **Flat = Sitzungsende − 1 min** (statt 15:59, weil S03 nach dem Kassaschluss handelt) |
| Kosten | aus `config/`, 1 MNQ. Primär S1 (1 Tick), Gate S2, Bericht S3 |
| Positionen | je Hypothese höchstens 1 je Tag |
| Ortszeiten | über `zoneinfo`: Tokio (Asia/Tokyo, keine Sommerzeit), London (Europe/London), New York. Verschiebungen durch Sommerzeit werden so automatisch richtig behandelt |
| Gültigkeit | Fenster mit Volumen < 100 Kontrakten werden nicht gewertet |

## 3. Hypothesen

`OI(A,B)` = (Kaufvolumen − Verkaufsvolumen) / Gesamtvolumen der Aggressoren in [A, B).
`r(A,B)` = letzter Preis vor B − letzter Preis vor A (Ticks).
Schwellen sind das obere Tertil `q⅔` der Beträge aus den Vortagen.

| ID | Mechanismus / Literatur | Regel |
|---|---|---|
| **S01** | Informierter Handel und Preisfindung an lokalen Kassaeröffnungen außerhalb der US-Zeit (Barclay/Hendershott 2003). Der Fluss der ersten Tokio-Stunde trägt Information, die bis Europa weiter eingepreist wird | TO = 09:00 Tokio (erste Tokio-Eröffnung nach Sitzungsbeginn). **Merkmal:** OI(TO, TO+60). **Ereignis:** \|OI\| ≥ q⅔. **Handel:** Richtung sign(OI), Entscheidung TO+60, Ausstieg 08:00 London des Handelstags. **Stop:** Katastrophen-Stop (2 × mittlere RTH-Spanne, 20 Vortage) |
| S01R | Kontrast (Rendite statt Fluss, M01-artig) | wie S01 mit r(TO, TO+60) statt OI |
| **S02** | Europa-Kassaeröffnung (LSE/Xetra 08:00 London): informierter europäischer Fluss in US-Index-Futures setzt sich bis zur US-Datenzeit fort (Barclay/Hendershott 2003). **Abgrenzung zu M02 (verworfen):** M02 = Vorzeichen der *Rendite* 08:00→08:30 UTC. S02 nutzt den *Aggressorfluss* der ersten London-Stunde in Ortszeit. Pflicht ist der Mechanismus-Test gegen den Rendite-Kontrast S02R (≈ M02); ohne diesen Nachweis gilt S02 nicht als bestanden | LO = 08:00 London. **Merkmal:** OI(LO, LO+60), \|OI\| ≥ q⅔. **Handel:** Richtung sign(OI), Entscheidung LO+60, Ausstieg 08:30 ET. Katastrophen-Stop |
| S02R | Kontrast (≈ M02, London-Rendite-Vorzeichen) | wie S02 mit r(LO, LO+60) |
| **S03** | Liquiditätsgetriebener Schlussdruck kehrt sich um (Bogousslavsky/Muravyev 2023, „Who trades at the close?“; L4-M89, dort wegen fehlender Auktionsdaten nicht testbar). Unser Stellvertreter ist der aggressive MNQ-Fluss 15:50–16:00 ET (Veröffentlichung der MOC-Imbalancen) | **Merkmal:** OI(15:50, 16:00), \|OI\| ≥ q⅔. **Handel:** Richtung −sign(OI), Entscheidung 16:00 ET, Ausstieg Sitzungsende − 1 min (normal 16:59 ET; an Tagen mit verkürzter Sitzung entfällt der Handel, wenn 16:00 ≥ Flat). **Stop:** `SD_60` (2 × mittlere \|60-min-Bewegung\| RTH, 20 Vortage, mindestens 8) |
| S03R | Kontrast (Rendite-Umkehr) | wie S03 mit r(15:50, 16:00) |

## 4. Kontrollen

- **(1) Zufallsrichtung:** 20 Seeds, gleiche Einstiege, gleicher Stop und Ausstieg.
- **(2) Zeit-Placebo mit gleicher Seite:** zufällige Entscheidungsminute im Placebo-Fenster, gleiche Seite, gleicher Stop, gleiche
  Haltedauer. Diese Kontrolle muss **geschlagen** werden.
  - Fenster: S01/S01R Sitzungsbeginn + 30 min bis + 6 h; S02/S02R Sitzungsbeginn + 2 h bis 08:00 London; S03/S03R 13:00–15:00 ET.
- **`p_ctrl`** = max(p_dir, p_time).
- **(3) Beta-Kontrolle („immer long, gleiche Zeit/Dauer“):**
  - An **jedem** gehandelten DEV-Tag wird ein Long-Trade zur Entscheidungszeit und mit dem Ausstieg der Hypothese simuliert
    (gleicher Stop, S1). Daraus ergibt sich das mittlere Brutto `g_L` (Ticks).
  - Beta-bereinigtes Netto je Strategietrade: `(Brutto_i − Seite_i · g_L) · Tickwert − Gebühren`.
  - Gate: Mittelwert > 0.
- **(4) Long/Short getrennt** (Bericht).
- **(5) Mechanismus:** Welch, einseitig, Netto je Trade Primär > Kontrast (S1).

## 5. Gate (je Primärhypothese S01, S02, S03)

- ≥ 200 Trades
- PF ≥ 1,10
- Erwartung > 0
- netto S2 > 0
- `p_ctrl` < 0,10, einschließlich des geschlagenen Zeit-Placebos mit gleicher Seite
- Holm ≤ 0,20 über die 3 Primären (Block-Bootstrap, 5-Tage-Blöcke, auf das Tagesnetto)
- Beta-bereinigte Erwartung > 0
- Mechanismus-p < 0,10
- **Kill:** netto negativ in ≥ 2 der 4 DEV-Jahre
- **Bericht:** Deflated Sharpe mit `N_global` und `N_global + 18`

## 6. Tests vor dem Einfrieren (`test_study8.py`)

- Ortszeiten über die Sommerzeitwechsel: Tokio 09:00 = 19:00 EST bzw. 20:00 EDT; London 08:00 in den Wochen, in denen die
  Sommerzeit-Umstellungen USA/UK auseinanderfallen
- **Präfix-Kausalität:** Merkmale aus auf T gekürzten Balken sind identisch
- Schwellen nur aus der Historie
- Signalrichtung je Hypothese
- Beta-Bereinigung gegen Handrechnung
- Exklusive Log-Sperre
- Tageslauf mit Kontrollen
- Mutationsprobe

## 7. Ablauf

1. Lauf über den Cache (Resource Guard, Tag für Tag).
2. Bericht, dann `--log`. Das Log wird nur angehängt, unter exklusiver Sperrdatei `EXPERIMENT_LOG.jsonl.lock` (O_CREAT|O_EXCL,
   Wiederholung), und direkt vorher neu gelesen.
3. Dann `STUDY8_ERGEBNIS_DEV.md`.
4. **Besteht eine Primärhypothese:** STOPP, kein VAL. Meldung an den Hauptstrang. Vor jeder VAL folgt eine tickgenaue Nachrechnung mit
   `fastexec`.
