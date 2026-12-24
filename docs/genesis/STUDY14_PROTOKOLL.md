# GENESIS Studie 14 – Vorregistrierung (Orderflow-Scalping mit Einstellungs-Suche)

**Status:** vorab registriert am 24.12.2026, **vor** jedem DEV-Ergebnis dieser Studie. Vorher lief nur ein Probelauf auf 3 Tagen (Jan/Feb 2021) für
Laufzeit und Fehlerfreiheit. Ausgegeben wurden nur Kandidaten- und Trade-**Anzahlen**, keine Gewinne. Danach wurde nur das Tageslimit von
8 auf 15 Trades erhöht, damit häufige Signale nicht nur den Vormittag handeln.

**Lock:** `STUDY14_PROTOKOLL.lock.json` mit SHA256 dieses Dokuments, `research/genesis-engine/study14.py` und `test_study14.py`.
Ausführung über `fastexec.py`/`tickengine.py` (unverändert, eingefroren).

**Anlass:** Der Nutzer möchte die Orderflow-Werkzeuge testen, mit denen er manuell scalpt, und dabei mit den Einstellungen spielen:
- die zwei FuturesFlow.io-Indikatoren seines Kollegen, **Heavy Absorption** und **HVN Profile** (vom Kollegen zur Analyse freigegeben);
- Range-Kerzen, Delta-Bubbles (große Marktorders), Momentum nach großen Orders mit Rücksetzer, Ausbrüche;
- Volumenprofile: Vortag und Vorwoche mit VAH/VAL/VPOC, außerdem 5-Minuten-Profile, deren überlappende LVNs Zonen bilden.

Richtung bei Absorption: **gegen** den absorbierten Aggressor (Nutzerentscheidung „A“).

## 0. Ehrliche Einstellungs-Suche: Auswahl und Bestätigung getrennt

„Mit Einstellungen spielen“ ist nur ehrlich, wenn die Auswahl nicht auf denselben Daten bestätigt wird. Darum gilt:
- **DEV-A = 2021-01-01 … 2022-12-31: Auswahl.** Je Familie wird **genau eine** Konfiguration gewählt: höchstes S1-Netto unter
  Trades ≥ 150 und PF ≥ 1,10. Erfüllt keine Konfiguration das, scheidet die Familie aus.
- **DEV-B = 2023-01-01 … 2024-06-30: Bestätigung** nur der 6 gewählten Konfigurationen (eine je Familie), mit Gate (Abschnitt 4).
- Phase 1 rechnet alle Konfigurationen über ganz DEV. DEV-B-Zahlen anderer Konfigurationen werden nur als **Überanpassungs-Diagnose**
  berichtet (Top-10 aus DEV-A mit ihrem DEV-B-Ergebnis, Rangkorrelation A gegen B). Sie werden **nie** zur Auswahl verwendet.
- Reservierte Blöcke (VAL 2H2024, FINAL 2025, CMP 2026, FWD) bleiben unberührt.

## 1. Daten und Ausführung

- Tick-DB `MNQ.CONT`, DEV-Tage mit 1m-Cache, `check_use("development")`, je Tagesdatei über den Resource-Guard.
  Genutzt werden nur Zeit, Preis, Volumen und Aggressorseite. Kein Bid/Ask, kein Orderbuch.
- **Footprint-Zelle** = Volumen je Preis und Aggressorseite in einer Kerze. Kaufaggressor heißt „Ask“, Verkaufsaggressor „Bid“,
  genau wie in ATAS.
- **Kerzentypen:**
  - T1, T3, T5: Zeitkerzen ab Sitzungsbeginn.
  - R10, R20, R40: Range-Kerzen in Ticks. Eine neue Kerze beginnt, sobald max(H, x) − min(L, x) > R; der brechende Trade eröffnet sie.
- **Entscheidung:**
  - Zeitkerze: beim letzten Trade der Kerze.
  - Range-Kerze: beim brechenden Trade.
  - Ereignisse: beim auslösenden Trade.
- **Fill:** erster Trade ≥ Entscheidung + 100 ms, ± Slippage. S1 = 1 Tick je Seite (primär), S2 = 2 Ticks (Gate).
  Gebühren und Tickwert kommen aus `config/`.
- **Ausstiege:**
  - R1/R2: Ziel = 1 bzw. 2 × tatsächliches Risiko ab Fill; Stop wie Familie; spätestens nach 30 min.
  - T3/T5/T10/T15: nur Stop und Zeitausstieg nach 3/5/10/15 min.
  - Flat-Zwang 15:59 ET.
- **Entscheidungsfenster** 09:35–15:45 ET.
- **Je Konfiguration:** eine Position zugleich, höchstens **15 Trades je Tag** (die ersten 15).
- **Stopabstand** muss am Entscheidungspreis zwischen 4 und 60 Ticks liegen, sonst verfällt das Signal.
- **Kontext über Tage** wird nur aus Vortagen gebildet: Bubble-Quantile, Vortages- und Vorwochenprofil, ABS-Rollfenster, HVN-Zonen.
  Jeder Rechenteil hat 20 Tage Aufwärmphase ohne Handel.
- **Parallelisierung:** DEV-Tage in N zusammenhängende Teile. Jeder Teil baut seinen Kontext in 20 vorangehenden Tagen auf.

## 2. Familien und Raster (vollständig, 996 Konfigurationen)

### ABS – Heavy Absorption (FuturesFlow.io, Logik aus der DLL gelesen), 432 Konfigurationen

- **Schwelle** je Kerze = Mittelwert + k × Standardabweichung (Grundgesamtheit) aller Footprint-Zellen der letzten L Kerzen
  einschließlich der aktuellen. Ask- und Bid-Zellen > 0 zählen je einzeln. Das Fenster läuft über Tagesgrenzen, wie im ATAS-Chart.
- **Großer Kauf:** Ask-Zellen ≥ Schwelle im oberen Docht (Preis > max(O, C)). Ist Mindestvolumen mv > 0 gesetzt, muss ihre Summe ≥ mv sein.
  **Großer Verkauf:** analog mit Bid-Zellen im unteren Docht (Preis < min(O, C)).
- **Signal:** Großer Kauf (und kein großer Verkauf in derselben Kerze) → **Short**, Stop = Kerzenhoch + 1 Tick.
  Großer Verkauf → **Long**, Stop = Kerzentief − 1.
- **Raster:** Kerzentyp ∈ {T1, T3, T5, R10, R20, R40} × L ∈ {50, 100, 200} × k ∈ {1,5; 2; 2,5; 3} × mv ∈ {0, 100}
  × Ausstieg ∈ {R1, R2, T10}.
- Die Indikator-Standardwerte sind L = 100, k = 2, Docht-Pflicht an, mv aus.

### HVN – HVN Profile (FuturesFlow.io, Logik aus der IL rekonstruiert), 288 Konfigurationen

- **Profil je Periode** (Zeitrahmen tf, Minuten ab Mitternacht UTC; D1 = UTC-Kalendertag): Volumen je Preis.
- **Spitzen:** lokale Maxima mit Volumen ≥ Schwelle th % des Profil-Maximums; der POC ist immer eine Spitze.
- **Cluster:** Jede Spitze wächst über gehandelte Preise mit ≥ 80 % ihres Volumens.
  - Schmalere Cluster als 5 Ticks werden auf 5 aufgefüllt; der ungerade Rest kommt unten dazu.
  - Cluster mit Lücke ≤ 3 Ticks werden zusammengelegt.
  - SmoothingPasses = 0.
- **Scharf:** ab Periodenende + 5 min (TouchGraceBars 5 auf 1m).
- **Beruehrung:** Die erste Berührung (Preis im Bereich [bot, top]) verbraucht die Zone, wie im Indikator. Ein Signal entsteht nur, wenn:
  - der Trade davor außerhalb der Zone lag (Anlaufseite bestimmbar), und
  - die Berührung im Entscheidungsfenster liegt.
- **Abweichung vom Indikator:** Zonen verfallen nach 5 Sitzungen (Rechenbegrenzung).
- **Raster:** tf ∈ {30, 60, 240, 1440} × th ∈ {60, 70, 80} × Modus × s ∈ {2, 6} × Ausstieg ∈ {R1, R2, T15}.

### LVL – Volumenprofil-Niveaus, 192 Konfigurationen

- **PDVA:** VAH und VAL (70 %) des Vortages-RTH-Profils (09:30–16:00 ET).
- **PDPOC:** dessen VPOC.
- **PWVA / PWPOC:** dasselbe für die letzte abgeschlossene ISO-Woche (RTH-Tage summiert).
- **Berührung fester Niveaus:** nur die erste je Niveau und Tag im Fenster, nachdem der Preis im Fenster ≥ 8 Ticks entfernt war.
- **LVNx_N (x ∈ {15, 30} %, N ∈ {12, 36}):** 5-Minuten-Profile der Sitzung.
  - LVN = Preis strikt innerhalb des Profilbereichs (Spanne ≥ 8 Ticks) mit Volumen ≤ x % des Profil-Maximums.
  - **Zone** = Preis, der in ≥ 2 der letzten N abgeschlossenen 5-Minuten-Profile LVN ist („zwei LVNs überlappen“).
  - Je 5-Minuten-Abschnitt zählen nur Zonen, die zu Abschnittsbeginn 8–40 Ticks vom Preis entfernt sind.
  - Erste Berührung; je Tag nur einmal je Zone und nicht innerhalb ± 4 Ticks einer schon berührten Zone.
- **Raster:** Niveau-Satz (8) × Modus × s ∈ {6, 12} × Ausstieg ∈ {R1, R2, T15}.

### Modi für HVN und LVL

Die Anlaufseite f ist +1, wenn der Preis von oben kommt. Nahe Kante: die zuerst berührte; ferne Kante: die gegenüberliegende.
Bei LVL sind beide Kanten das Niveau selbst.
- **FADE:** Einstieg bei der Berührung in Richtung f, Stop = ferne Kante ∓ s.
- **FADE_ABS:** Innerhalb von 180 s ab der Berührung braucht es ein ABS-Signal (T1, L = 100, k = 2, mv = 0) in Richtung f, auf einer
  1m-Kerze, die die Zone überlappt. Einstieg bei dessen Entscheidung, Stop = ferne Kante ∓ s.
- **FADE_DELTA:** Die 1m-Kerze der Berührung muss auf der Anlaufseite schließen und ein Delta in Richtung f haben. Einstieg am
  Kerzenende, Stop = ferne Kante ∓ s.
- **BREAK:** Innerhalb von 300 s (LVL) bzw. 900 s (HVN) handelt der Preis 4 (LVL) bzw. 2 (HVN) Ticks jenseits der fernen Kante.
  Das muss geschehen, bevor er sich 8 Ticks auf die Anlaufseite zurückzieht. Dann Einstieg **gegen** f (Fortsetzung),
  Stop = nahe Kante ± s.

### BUBM / BUBP – Delta-Bubbles (große Marktorders), je 18 Konfigurationen

- **Bubble** = aufeinanderfolgende Trades mit gleichem Zeitstempel und gleicher Aggressorseite (eine Marktorder) mit Größe
  ≥ max(20, Q). Q = Mittel der RTH-Tagesquantile q der 20 Vortage, q ∈ {99,9 %; 99,97 %; 99,99 %}.
- **BUBM (Momentum):** Einstieg in Aggressorrichtung beim letzten Trade der Order. Fester Stop d ∈ {8, 16} Ticks ab Fill.
  Ausstieg ∈ {R1, R2, T3}.
- **BUBP (Rücksetzer, dann weiter):** Innerhalb von 180 s nach der Bubble passiert Folgendes:
  - Der Preis setzt ≥ r Ticks (r ∈ {4, 8}) gegen das bisherige Extrem in Bubble-Richtung zurück.
  - Danach steigt er 2 Ticks über das Rücksetzer-Tief (Wiederaufnahme): Einstieg in Bubble-Richtung.
  - Stop = Rücksetzer-Extrem ∓ 1.
  - Abbruch, wenn der Preis vorher ≥ 2r Ticks gegen den Bubble-Preis läuft.
  - Ausstieg ∈ {R1, R2, T5}.

### BRK – Ausbruch aus Kompression mit Delta, 48 Konfigurationen

- **Kasten:** Hoch und Tief der letzten N Kerzen. Kompression: Kastenhöhe ≤ 3 × mittlere Kerzenspanne der letzten 50 Kerzen.
- **Ausbruch:** Schluss über dem Kasten mit Kerzen-Delta ≥ k × mittleres |Delta| (50 Kerzen) → Long, Stop = Kastentief − 1.
  Spiegelbildlich für Short.
- **Raster:** Kerzentyp ∈ {T1, T5, R10, R20} × N ∈ {6, 12} × k ∈ {1,5; 2,5} × Ausstieg ∈ {R1, R2, T10}.

## 3. Mehrfachtests

- Rastergröße 996. Bisherige Register-Einträge: 85.
- **DSR** mit N_known = bisherige Konfigurationen + 996 und N_cons = N_known + 30.
- **Holm** über die 6 Familien (Block-Bootstrap auf DEV-B-Tagesnetto).
- **Register:** ein Eintrag je Familie (gewählte Konfiguration) mit der Rastergröße der Familie.

## 4. Gate auf DEV-B (alle Punkte erforderlich)

| Kriterium | Schwelle |
|---|---|
| Trades | ≥ 100 |
| PF (S1) | ≥ 1,10 |
| Erwartungswert (S1) | > 0 |
| Netto S2 | > 0 |
| Zufallsrichtung (20 Seeds, gleicher Entscheidungstrade, fester Stopabstand = tatsächlicher) | p < 0,10 |
| Kausales Timing-Placebo (gleiche Seite, Entscheidung +60…1800 s) | p < 0,10 |
| Holm (6 Familien) | ≤ 0,20 |
| Kein negatives Jahr (2023, 2024H1) | 0 negative |
| Beta: Überschuss gegen Immer-Long gleicher Dauer > 0 | p < 0,10 |
| Symmetrie: Short-Seite nicht signifikant negativ | p ≥ 0,10 oder Netto ≥ 0 |

- **Nur Beschreibung, kein Gate:** G26-Kostengutschrift (+0,4 Tick je Seite) nachträglich, Überanpassungs-Diagnose, Monatsbild.
- Ein bestandener Kandidat wäre **kein** Echtgeld-Kandidat. Er wäre nur ein Kandidat für den reservierten VAL-Block, und dessen Öffnung
  braucht die Freigabe des Nutzers.

## 5. Ablauf

1. Tests grün, Lock erzeugen (`freeze_files`), Commit.
2. `run --chunk k --chunks 4` (4 Prozesse, Resource-Guard).
3. `select` (nur DEV-A) → `selected.json`.
4. `confirm --chunk k --chunks 4` (DEV-B: S2 und Kontrollen für die 6 gewählten).
5. `report --log`.

Abweichungen werden als neue Version mit Begründung dokumentiert.
