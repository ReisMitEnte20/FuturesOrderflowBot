# Smart POI Orderflow Scalper — Regeln (vor dem ersten Lauf festgelegt)

**Festgelegt:** 2026-12-06, bevor ein Smart-POI-Trade berechnet wurde. Keine Änderung nach Sicht der Ergebnisse; jede Änderung = neue Version
mit neuem Lauf. **NY POC REACTION V1 bleibt unverändert** (eigener Code, nur Vergleich).

**Ablauf:** Marktkontext → Zone erkennen → Annäherung → Orderflow-Reaktion → Einstieg bestätigen → Risiko/Ausstieg → Verwaltung.

**Daten:** 448 bekannte Research-Sessions (London 08:00–11:00 UK, New York 09:30–12:00 ET, 02.01.–24.11.2026), 1m-OHLC + Original-1m-Footprint
(Bid/Ask je Rohpreis 0,25). Keine Tick-Reihenfolge. Alles wird am 1m-Schluss aus Daten bis zu diesem Schluss berechnet. Fehlt der Footprint einer
Minute, sind footprint-basierte Werte ab dort „nicht belegt“. **Fehlende Daten sind nie ein negatives Signal**, sondern „nicht auswertbar“.

**Code:** `Application/Strategies/Research/SmartPoi/*` (Engine, Zonen, Score, Bestätigungen, Strategien), `Backtesting/Ohlc/SmartPoiSimulator.cs`,
`DevDashboard/Services/Research/SmartPoiService.cs`, API `/api/backtest/smartpoi/*`. Nur Simulation.

Bezeichnungen für **Long**; Short spiegelbildlich (Hoch ↔ Tief, über ↔ unter, Bid ↔ Ask, Delta-Vorzeichen umgekehrt).

## 0. Grundgrößen

| Größe | Festlegung |
|---|---|
| Tick / Raster | 0,25 / 1,0 Punkt (Footprint gebündelt wie ATAS 1m Scale 4; Profile, HA, HVN) |
| ATRz(i) | Mittel der True Range der letzten min(14, i+1) geschlossenen Kerzen der Session (Kerze 0: Spanne) |
| ATR14(i) | wie ATRz, aber erst ab 14 Kerzen (sonst nicht belegt) |
| Delta / CVD | Ask − Bid je Kerze; CVD = Summe ab Sessionbeginn (**Reset je Session**) |
| Volumen-Mittel20 | Mittel Volumen der 20 Kerzen davor (braucht 20) |
| Richtungskerze | Schluss > Eröffnung und Schluss im oberen 30 % der Spanne |
| Swing | Tief/Hoch mit 2 Kerzen links und rechts strikt höher/tiefer; **bekannt erst am Schluss der 2. rechten Kerze** |
| 5m-Trend | abgeschlossene 5m-Kerzen (Raster :00/:05) der Session; aufwärts = letzter 5m-Schluss > 5m-Schluss 3 Kerzen davor **und** > Session-VWAP; braucht 4 abgeschlossene 5m-Kerzen |

## 1. POI-Familien und -Typen

Unabhängigkeit wird über **Familien** gezählt: Mitglieder derselben Familie sind keine unabhängige Bestätigung (z. B. POC + HVN desselben Profils).

| Familie | Typ | Regel | Bekannt ab |
|---|---|---|---|
| prev-london (Profil) | London-POC, -VAH, -VAL, -LVN, -Shelf | Profil der vorherigen London-Session (Footprint, VA 70 %) | deren Ende |
| prev-ny (Profil) | NY-POC, -VAH, -VAL, -LVN, -Shelf | Profil der vorherigen NY-Session | deren Ende |
| prev-extremes | prev London-Hoch/-Tief, prev NY-Hoch/-Tief | Extrem der vorherigen Session (**kein Vortageshoch**) | deren Ende |
| composite | Composite-POC, Composite-Node | Profil der letzten 5 Sessions desselben Fensters; Node = zusammenhängende Zeilen ≥ 70 % des Maximums, ≥ 2 Zeilen | Ende der letzten |
| dev-profile | Developing POC/VAH/VAL (dynamisch), HVN (Nachbau m30) | laufendes Session-Profil bis zur Vorkerze; HVN wie `HvnProfileModel`, ab Erscheinen bis Berührung | Schluss der Vorkerze / Erscheinen |
| structure | Swing-Hoch/-Tief, Equal Highs/Lows, Opening Range H/L, Failed Auction, Sweep-Extrem | siehe unten | jeweilige Bestätigung |
| vwap | Session-VWAP, ±1σ, ±2σ, AVWAP ab letztem bestätigtem Swing-Hoch/-Tief (dynamisch) | volumengewichtet aus Footprint | Schluss der Vorkerze |
| orderflow | HA-Zone, Delta-Reaktion, Volumen ohne Fortschritt | siehe unten | Schluss der Kerze |

- **Shelf:** im Profil (Raster 1,0) eine Stufe, an der das Mittel der 3 Zeilen darüber und darunter um Faktor ≥ 3 abweicht (beide Seiten ≥ 3 Zeilen) → Linie an der Stufe.
- **Equal Highs:** neues bestätigtes Swing-Hoch innerhalb max(2 Ticks, 0,1·ATRz) eines früheren, seither nicht per Schluss überschrittenen Swing-Hochs.
- **Opening Range:** Hoch/Tief der ersten 15 Kerzen der Session, bekannt am Schluss der 15. Kerze.
- **Failed Auction:** Kerze i ≥ 15 macht neues Session-Hoch und schließt im unteren 40 % ihrer Spanne → Linie am Hoch.
- **Sweep-Extrem:** Extrem einer Strategie-B-Sweepkerze → Linie.
- **HA-Zone:** Preiszeile jedes Heavy-Absorption-Markers (Nachbau im privaten Modul, 100 Kerzen, Faktor 2,0, nur Docht).
- **Delta-Reaktion:** |Delta| ≥ Mittel + 2σ der |Delta| der 30 Kerzen davor → Zeile mit dem höchsten Volumen dieser Kerze.
- **Volumen ohne Fortschritt:** Bestätigung 5 (unten) erfüllt und Spanne ≤ 0,6·ATRz → Zone = Spanne der Kerze.
- **Linie** = Preis ± 1 Tick; **Zeilenzone** = unterste Zeile bis oberste Zeile + Raster − 1 Tick. Dynamische Levels = Wert ± 2 Ticks.

**Nicht verfügbar (mit Grund):**

| Typ | Grund |
|---|---|
| Vortageshoch/-tief, Tagesprofil, Tages-VWAP | Keine vollständige Globex-Historie (nur London- und NY-Fenster aufgenommen). |
| Naked/Untested POC | Zwischen den Fenstern wird nicht aufgezeichnet: eine Berührung außerhalb der Aufnahme ist nicht ausschließbar. |
| 4RxV-Ausführung | Für die 448 Sessions keine echten Ticks (17.11. im ATAS-Replay generiert; echte Ticks nur 03.12., außerhalb der Basis). |

## 2. Zonenbildung (dauerhaft, ohne Rückwirkung)

- Neue statische POIs werden am Schluss ihrer Bekanntheit eingeordnet. Liegt ein POI innerhalb **Merge-Toleranz = max(2 Ticks, 0,25·ATRz)** einer
  aktiven Zone **und** bliebe die Zone ≤ **max(1 Punkt, 1,0·ATRz)** breit, wird er Mitglied (Zone wächst). Sonst neue Zone mit neuer ID.
- Statische POIs aus Vorsessions werden zum Sessionstart in Reihenfolge Preis aufsteigend eingeordnet; ATRz dafür = 2 Punkte (noch keine Kerze).
- Jede Zone: ID, Unter-/Oberkante, Mitte, Mitglieder (Typ, Familie, Entstehung), Entstehung, erste Verfügbarkeit (Kerzenindex), Berührungen,
  Reaktionen, Alter, Status, Invalidierungsgrund. **Jede Änderung ist ein Ereignis mit Kerzenindex** – der Zustand zu einem Zeitpunkt ergibt sich nur
  aus Ereignissen bis dahin.
- Dynamische Levels (VWAP, Bänder, AVWAP, Developing POC/VAH/VAL) sind keine dauerhaften Zonen; sie werden je Kerze als dynamische Zone
  (Wert der Vorkerze ± 2 Ticks) geprüft und als Konfluenz gezählt, wenn sie eine statische Zone überlappen.

**Status (am Schluss jeder Kerze, Zone vor der Kerze bekannt):**

| Status | Übergang |
|---|---|
| Neu | in dieser Kerze entstanden |
| Ungetestet | bekannt, noch nie berührt |
| Annäherung | Schluss innerhalb max(1 Punkt, 1·ATRz) der Zone, keine Überlappung |
| Berührt | Kerze überlappt die Zone (Seite = Lage des Vorkerzen-Schlusses) |
| Reaktion | binnen 5 Kerzen nach Berührung ein Schluss ≥ max(1 Punkt, 1·ATRz) jenseits der Kante auf der Ausgangsseite, bevor ein Schluss jenseits der Gegenkante; Stärke = max. Abstand / ATRz |
| Durchbrochen | Schluss ≥ 1 Tick jenseits der Gegenkante |
| Rücktest | nach Durchbruch erneute Überlappung |
| Invalidiert | zweiter Durchbruch oder ≥ 5 Berührungen (Grund gespeichert) |

## 3. POI-Qualitätsscore (Punkte, transparent)

Für Zone z und Richtung d am Schluss der Signalkerze:

| Baustein | Punkte |
|---|---|
| Konfluenz | +min(3, Anzahl unabhängiger Familien − 1) (inkl. überlappender dynamischer Levels) |
| Volumenkonzentration | +1, wenn ein Mitglied POC (prev/Composite/Developing), Composite-Node oder HVN ist |
| Frische | +1 bei erster Berührung; −1 ab der 3. Berührung |
| Alter | −1, wenn das älteste Mitglied > 1 Handelstag alt ist (Composite) |
| frühere Reaktion | +1, wenn eine frühere Reaktion dieser Zone Stärke ≥ 1,5 hatte |
| 5m-Kontext | +1 in Trendrichtung, −1 gegen den Trend, 0 ohne Trend/Daten |
| Raum | Abstand zur nächsten Gegenzone in Richtung d: +1 bei ≥ 3·ATRz (oder keine bekannt), −1 bei < 1·ATRz |
| Volatilität | −1, wenn ATR14 > 2 × Median der ATR14 der Session bisher (braucht 30 Kerzen) |

Bereich −4 … +8. Keine Wahrscheinlichkeiten. **Test (vorab):** Score-Klassen ≤ 0, 1, 2, 3, ≥ 4 auf allen unabhängigen Basissignalen (Ausstieg A).
Der Score wird **nur dann als Filter angenommen**, wenn (1) Spearman ρ(Score, Netto) > 0 mit einseitigem p < 0,05, (2) Score ≥ 3 im Mittel netto
positiv und besser als Score < 3, (3) Vorzeichen von (2) in London und New York gleich. Sonst verworfen (nur noch Anzeige).

## 4. Orderflow-Bestätigungen (am Schluss der Kerze i)

| # | Name | Regel (Long) | braucht / auswertbar ab |
|---|---|---|---|
| 1 | Heavy Absorption | HA-Marker „Sell“ (großes Bid im unteren Docht) in Kerze i, Preis in Zone ± 1 Raster; sichtbar und endgültig am Schluss | 100 Kerzen mit Footprint |
| 2 | Delta-Divergenz | Referenz = letztes bestätigtes Swing-Tief (Swingkerze ≥ i−30, Bestätigung ≤ i−1). Tief(i) < Referenzpreis **und** Delta(i) > Delta(Referenzkerze) **und** Delta(Referenzkerze) < 0 | Referenz vorhanden |
| 3 | CVD-Divergenz | gleiche Referenz; Tief(i) < Referenzpreis **und** CVD(i) > CVD(Referenzkerze) (Reset je Session) | Referenz vorhanden |
| 4 | Delta-Flip | Delta(i) > 0, Delta(i−1) < 0, |Delta(i)| ≥ 60. Perzentil der |Delta| der 30 Kerzen davor | 30 Kerzen |
| 5 | Volumen ohne Fortschritt | Volumen ≥ 1,5 × Mittel20, Bid ≥ 55 % des Volumens, Schluss − Eröffnung ≥ −0,25·Spanne, Spanne ≤ 1·ATRz (Messung, kein HA-Marker) | 20 Kerzen |
| 6 | Stacked Imbalance | ≥ 3 benachbarte Rohpreise mit Ask(p) ≥ 3 × Bid(p − 1 Tick) und Ask(p) ≥ 10 | Footprint |
| 7 | Exhaustion | Kerzen i−2..i: Tief jeweils ≤ Vortief, Bid-Volumen streng fallend, Spanne(i) < Spanne(i−2), Tief(i) ≥ Tief(i−1) − 1 Tick | 3 Kerzen |
| 8 | Volumenspitze | Volumen ≥ 2 × Mittel20 | 20 Kerzen |
| 9 | Momentum-Shift | Schluss(i) > Hoch der 2 Vorkerzen **und** Delta(i) > 0 | 2 Kerzen |

Keine künstliche Intrabar-Reihenfolge. Eine Bestätigung ohne nötige Daten ist „nicht auswertbar“ (nicht „nein“).

## 5. Strategien (Basis = Preisreaktion ohne Orderflow; Voll = Basis + Bestätigung)

Gemeinsam: Zone vor Kerze i bekannt und nicht invalidiert. Seite aus dem Vorkerzen-Schluss. Je Zone und Berührungsepisode höchstens ein Signal.
Long und Short derselben Strategie an derselben Kerze → kein Signal.

| | Basis (Long) | Voll = Basis + | Stop |
|---|---|---|---|
| **A Absorption Reversal** | Zone von oben berührt (Kerze i oder bis 2 Kerzen davor), Schluss(i) > Oberkante, Schluss > Eröffnung | Bestätigung 1 (HA) | tiefstes Tief seit erster Berührung − 1 Tick |
| **B Liquidity Sweep** | Zone enthält Liquidität (prev Tief, Swing-Tief, Equal Lows, OR-Tief); Tief(i) < Unterkante − 1 Tick, Schluss(i) > Unterkante | Bestätigung 2 (Delta-Divergenz) | Tief(i) − 1 Tick |
| **C Trend Pullback** | 5m-Trend aufwärts; Zone (inkl. dynamisch) von oben berührt; Schluss(i) > Hoch(i−1) | Bid(i) < Bid(i−1) **und** Delta(i) > 0 | min(Tief i, Tief i−1) − 1 Tick |
| **D Breakout Retest** | Kerze j schloss ≥ 1 Tick über der Zone; binnen 10 Kerzen Tief(i) ≤ Oberkante + 1 Tick, Schluss(i) > Oberkante | Volumen(j) ≥ 1,5 × Mittel20(j) **und** Delta(i) > 0 | Tief(i) − 1 Tick |
| **E LVN Acceleration** | LVN-Zone (prev/Composite-LVN); Schluss(i−1) ≤ Unterkante, Schluss(i) > Unterkante + 1 Tick; Richtungskerze; Raum zum nächsten HVN/POC über ≥ 2·ATRz | Delta(i) > 0 **und** |Delta(i)| ≥ 1,5 × Mittel |Delta| der 10 Kerzen davor | Tief(i) − 1 Tick |

**Indikator-Einzeltest (Phase 7):** je Strategie Basis + jeweils genau eine der Bestätigungen 1–9, plus „Basis + Score ≥ 3“. Alle Varianten werden
berichtet, auch schlechte. Vergleiche je Indikator nur auf Signalen, bei denen er auswertbar ist (gleiche Datenbasis).

## 6. Ausführung

| Punkt | Festlegung |
|---|---|
| Einstieg | Signal am 1m-Schluss, Market zum OPEN der nächsten 1m-Kerze ± Slippage; keine Einstiege ab Sessionende − 5 min |
| Risiko | R = |Fill − Stop|; R < 1 Punkt oder R > 25 Punkte → kein Trade |
| Größe | 1 MNQ, max. 1 Position je Konto, kein Nachkaufen, keine Martingale; Stops werden nie erweitert |
| Mehrdeutig | berührt eine Kerze Stop und Ziel: Stop zuerst (gezählt) |
| Konten | London, New York getrennt und beide auf einem Konto |
| Kosten | Gebühren und Slippage aus `config/`; Stress 1/2/3 Ticks je Fill; Brutto = ohne Gebühren und ohne Slippage |

**Ausstiegsmodelle (Haltedauer zählt ab der Einstiegskerze; Zeitausstieg zum Schluss der letzten erlaubten Kerze):**

| | Regel |
|---|---|
| A | Ziel 1,5 R, max. 3 Minuten |
| B | Ziel 2 R, max. 5 Minuten |
| C | Ziel = nahe Kante der nächsten bekannten Gegenzone (statisch) in Richtung; Abstand < 1 R oder keine → kein Trade; max. 5 Minuten |
| D | kein Ziel; ab erstem Schluss mit offenem Gewinn ≥ 1 R Stop = Tief der letzten geschlossenen Kerze − 1 Tick, nur enger, ab nächster Kerze; max. 5 Minuten |

## 7. Auswertung

Je Strategie × Variante × Ausstieg und Konto: Netto, Brutto, PF, Trefferquote, Trades je Session, Haltedauer, Erwartung, Ø R, MaxDD, Verlustserie,
Monate, MAE/MFE, Kostenstress 1/2/3 Ticks, ohne beste 5 Tage, Monte Carlo (10 000, Tagesblock, Seed 20261206), Halbjahre/Quartale,
Mehrfachtest (Holm, BH, Reality Check) über **alle** Zellen. POI-Reaktionen je Typ (erste und wiederholte Berührung). Kein Holdout behauptet.

## Ergebnis (nach dem Lauf)

Lauf `smartpoi-20261206-175916` (06.12.2026). Regeln oben unverändert. Ergebnis-Link:
`http://127.0.0.1:5899/backtesting?view=results&spoi=smartpoi-20261206-175916`. Bekannte Forschungsdaten, **kein unabhängiger Holdout**.

### Abdeckung
448 Sessions (London 228, New York 220), 02.01.–24.11.2026, Footprint in allen Sessions vorhanden. Vor-London-Profil in 447, Vor-NY-Profil in 446,
Composite in 438 Sessions verfügbar. 29 111 Zonen, 44 109 Basissignale (über A–E), 33 042 Berührungen. Kosten: 0,39 USD/Seite, 1 Tick Slippage, Close-Out 5 min.

### Nicht verfügbar (nicht erfunden)
- **4RxV:** keine echten Einzel-Ticks in der Basis → nicht berechnet.
- **Naked POC:** Lücken zwischen aufgezeichneten Sessions → ob ein POC „unberührt“ blieb, ist nicht feststellbar.
- **Globex-Tageslevels** (PDH/PDL/Settlement): keine vollständige Globex-Historie. Es gibt nur Vor-London/Vor-NY-Session-Hoch/Tief, ausdrücklich nicht als Tageslevel bezeichnet.

### Umsetzungsentscheidungen vor dem Lauf (Präzisierungen der Regeln)
POC/VAH/VAL als Zeilenzone (Zeile … Zeile + Raster − Tick); Composite-LVN ergänzt (Strategie E braucht ihn); Strategie C: Berührungsfenster Kerze i−1..i;
Strategie D: Ausbruch verlangt vorherigen Schluss ≤ Kante und eine Zone, die vor der Ausbruchskerze entstanden ist; mehrere Treffer → nächste Zone (Gleichstand: Id).

### Ergebnisse (gemeinsames Konto London + New York)
| Strategie | Basis A (Trades / Netto) | Voll A Netto | Komplett A Netto |
|---|---|---|---|
| A Absorption Reversal | 10 887 / −21 267 | −455 | +17 (29 Trades) |
| B Liquidity Sweep Reversal | 5 660 / −10 539 | −3 188 | +179 (126) |
| C Trend Pullback | 3 365 / −5 985 | −3 717 | −1 005 |
| D Breakout Retest | 8 111 / −21 043 | −1 737 | −661 |
| E LVN Acceleration | 517 / −884 | −416 | +47 (14) |

- 35 von 260 Zellen netto positiv – alle mit wenigen Trades. Beste Zelle **B-komplett-C**: 103 Trades, +491, PF 1,42 (London +3, NY +487); Stress 1/2/3 Ticks
  491/419/369; **ohne die 5 besten Tage −253**; MC-Verlustwahrscheinlichkeit (Tagesblock) 13,3 %; t 1,09, Roh-p 0,139, Holm 1, BH 1, Reality Check 0,9998.
- Ausstiege, Ø je Trade über alle Zellen (netto / brutto): A −2,09 / −0,47 · B −2,04 / −0,37 · C −1,71 / −0,08 · D −2,21 / −0,47. Kosten ≈ 1,66 je Trade.
  Die Basissignale liegen schon **vor** Kosten bei ≈ 0.
- Bestätigungen (Ablation, gleiche auswertbare Basis): keine macht eine Strategie robust positiv. Leichte Verbesserungen u. a. B7 Exhaustion (wenige Trades),
  B1, B3, B8. Fehlende Daten zählen nicht als „nein“.
- **Score-Test verworfen:** Spearman ρ 0,002 (p 0,357); Buckets ≤0…≥4 alle negativ (Ø −1,8 bis −2,5). Score bleibt nur Anzeige.
- POI-Arten: Reaktionsrate 20–30 %, keine Art mit belastbarem Vorteil. HVN Reaktion 30,4 % / Bruch 32,8 %; erste vs. wiederholte Berührung 26,3 % vs. 26,7 %.
  Positive Basis-Erwartung (≥ 100 Trades) nur vereinzelt: Developing VAL +3,90, Vor-London VAL +1,45, Vor-NY VAH +0,90.
- Bestes je Session (≥ 30 Trades): London D-c3-C (77 Trades, +313, PF 1,55); New York B-komplett-C (51, +487, PF 1,62). Beides Einzelergebnisse ohne Mehrfachtest-Bestand.
- NY POC V1 (+3 881, 142 Trades) bleibt unverändert. Ergänzungskandidat B-komplett-A: Tageskorrelation ≈ 0, gemeinsam 4 060 – zu wenige Trades, nicht signifikant.
- Konsistenz: 49 im Replay neu simulierte Trades stimmen mit dem Lauf überein (0 Abweichungen).

### Urteil
**Kein belastbarer Vorteil nach Kosten.** Die Preisreaktion an POIs ist vor Kosten ≈ 0. Orderflow-Filter reduzieren die Verluste, erzeugen aber keine Kante,
die den Mehrfachtest, die Prüfung ohne die besten Tage und die Kostenstress-Prüfung zusammen besteht. Keine Optimierung auf diesen 448 Sessions.
