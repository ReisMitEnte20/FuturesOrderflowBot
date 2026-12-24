# GENESIS Studie 9 – Vorregistrierung (Market-/Volume-Profile-Familie, RTH, 5 Hypothesen)

**Status:** vorab registriert am 24.12.2026, **vor** jedem DEV-Ergebnis dieser Studie. Auf DEV wurde für diese Studie nichts gerechnet
außer dem Profil-Cache. Der Cache ist reine Aggregation ohne Renditen (Volumen je Preis-Tick und Sitzungsteil).

**Lock:** `STUDY9_PROTOKOLL.lock.json` mit SHA256 dieses Dokuments sowie `research/genesis-engine/profile1d.py`, `study9.py` und
`test_study9.py`. Die genutzten Module `bars1m.py`, `batch1m.py` (Lock Studie 6) und `study7.py` (Lock Studie 7) bleiben unverändert.

**Mehrfachtest:**
- N_bekannt = Konfigurationen im Log vor Studie 9 (beim Einfrieren 64 Konfigurationen in 65 Einträgen) + 5.
- N_konservativ = N_bekannt + 12 (parallele Studie, Umfang unbekannt) + 18 (Vorauswahl Studie 5).
- Der Bericht liest das Log beim Auswerten neu. Was bis dahin von anderen Studien eingetragen wurde, zählt mit.

## Warum nur 5 Hypothesen (statt 6–10)

Der Auftrag nennt 6–10 Hypothesen. Nach dem Abgleich mit Register, Doku und Hindsight sind nur **5** Profil-Konzepte übrig, die weder
verworfen noch durch K01/K02, Marx-ORB/Gap oder M04–M06 abgedeckt sind. Lieber 5 ehrliche Hypothesen als Füllmaterial, das schon
Verworfenes umetikettiert.

### Ausgeschlossen (bereits getestet oder verworfen)

| Konzept | Quelle | Status |
|---|---|---|
| POC-Wanderung / Value-Shift | `docs/AMT_IDEAS_REGISTER.md` M3; ALPHA3-Taxonomie (F34) | negativ |
| LVN / Single-Print-Magnet / Liquidity-Void | `WHAT_WE_ALREADY_TRIED.md` M25, `spoi-*` (LVN), Scalp-S5 | verworfen (M25 p 0,87) |
| VA-Rand-Rejection Richtung POC | L4-M37 = H4-E04 (`ALPHA4_HYPOTHESIS_REGISTER.md`), Hindsight 20.12. | REJECTED (PF 0,98) |
| Akzeptanz außerhalb der VA (intraday) | H14 (`LUCID_H14_REGISTER.md`) | verworfen |
| Opening Drive / IB-Breakout | OIP, OR15, M17 (ALPHA3-Taxonomie Kl. C), K01 (Studie 7) | getestet |
| Overnight-Inventar / ON-Range | M04/M06, Vermeidungsliste des Hauptstrangs | ausgeschlossen |
| POI-Reaktionen an Vortages-POC/VAH/VAL/HVN | POI-Momentum (1.628 Konfigurationen, Daten 2026), NY-POC V1 = B/R0 | getestet bzw. Produktivbasis |
| VWAP-Pullback | K02 (Studie 7) | getestet |
| VA-Ausbruch flacher Pullback + Zeit-Exit | L4-M38 (OPEN, aber P0-spezifisch, ORB-nah) | nicht aufgenommen |

### Externe Vorbelastung (offengelegt)

Hindsight verweist auf **Febo 2026** (NQ, 16 Jahre, vorregistriert): „Value-Area-Re-Entry netto negativ (−0,093 R)“, Regeln nicht
besser als Placebo. Q01 (80-%-Regel) ist eine Variante des VA-Re-Entry. Q01 wurde im Projekt nie getestet und bleibt deshalb im
Batch. Der Prior ist aber **negativ**, und Q01 zählt voll im Mehrfachtest mit.

## 0. Gemeinsame Festlegungen

Ausführung wie Studie 6/7 (`batch1m.simulate_one`):
- Cache `bars1m`, nur DEV 2021-01-01..2024-06-30, `check_use("development")`; 40 Tage Aufwärmen.
- `SD_60` und Katastrophen-Stop aus den 20 Vortagen (`study7.sd_roll`).
- Einstieg an der Eröffnung des ersten Balkens ≥ T, Stop ab Einstiegsbalken.
- Ziel nur bei Durchhandeln (Ziel + 1 Tick), ohne Slippage. Fallen Stop und Ziel in denselben Balken, gilt der Stop.
- Zeitausstieg bzw. Flat 15:59. Gebühren aus `config/`. S1 = 1 Tick primär, S2 = 2 Ticks für das Gate, S3 nur Bericht.
- Eine Position je Hypothese, höchstens 3 Trades je Tag (per Gate geprüft).

## 1. Profil-Cache `profile1d` (Definitionen, vor jedem Ergebnis fixiert)

- **Quelle:** Tick-DB `MNQ.CONT`, nur Manifest-Status `COMPLETE_SINGLE_SOURCE`/`COMPLETE`. Je Tagesdatei einzeln, durch den
  Resource-Guard, gedrosselt. Ablage außerhalb des Repos: `A:/FOB-Data/_state/research/profile1d/`.
- **Sitzungsteile** (Globex-Sitzung des Handelstags):
  - ON = Sitzungsbeginn..09:30 ET;
  - RTH = 09:30..min(16:00, Sitzungsende);
  - POST = Rest bis Sitzungsende.
- **Je Preis-Tick:** Volumen gesamt, Kauf (Aggressor +1), Verkauf (Aggressor −1), TPO.
  - TPO = Anzahl der 30-min-Perioden ab 09:30 mit mindestens einem Trade auf diesem Preis; nur RTH.
  - Bid/Ask-Spalten werden nicht verwendet.
- **POC:** Preis mit dem größten Volumen. Bei Gleichstand gilt der Preis näher an der Mitte der Spanne, danach der tiefere.
- **Value Area 70 %** (CBOT-Standardverfahren, Steidlmayer/Dalton):
  1. Start am POC, dichtes Tick-Raster; nicht gehandelte Preise zählen mit 0.
  2. Je Schritt die zwei Ticks über der VA mit den zwei Ticks unter der VA vergleichen (am Rand nur die vorhandenen).
  3. Die größere Seite wird angefügt, bei Gleichstand die obere.
  4. Wiederholen, bis die VA ≥ 70 % des Volumens enthält.
- **Poor High** (fehlender Exzess, Dalton): TPO(Hoch) ≥ 2 **und** TPO(Hoch − 1 Tick) ≥ 2, also kein Einzelabdruck am Extrem.
  Poor Low gespiegelt. Nur RTH.
- **Validierung vor dem Lauf** (`profile1d.py validate --days 8`, mindestens 5 Tage), Vergleich gegen Roh-Ticks:
  - Volumensumme = Ticks = Manifest; Kauf/Verkauf = Manifest;
  - RTH-Volumen je Preis = Ticks;
  - RTH-Volumen = 1m-Cache;
  - POC ist das Maximum; die VA enthält den POC und ≥ 70 %.
- **Kausalität:** Vortage nutzen ihre vollständigen Profile. Vom laufenden Tag zählen nur die ON-Preise (vor 09:30 abgeschlossen).
  Die laufende RTH stammt nur aus 1m-Balken mit Beginn < T.
- **Profil-Kette:** bis zu 5 unmittelbar vorhergehende Handelstage, lückenlos. Fehlt ein Tag im Cache, wird die Kette geleert.

## 2. Hypothesen (Parameter ex ante, kein Raster)

| ID | Mechanismus / Literatur | Regel |
|---|---|---|
| **Q01** | **80-%-Regel** (Dalton/Jones/Dalton, *Mind over Markets*, Kap. Value Area; Steidlmayer): Eröffnung außerhalb des Vortageswerts, Rückkehr in den Wert wird angenommen → Wanderung durch die ganze VA | Eröffnung (Open des 09:30-Balkens) > Vortages-VAH (bzw. < VAL). Zwei aufeinanderfolgende 30-min-Periodenschlüsse (Close des letzten Balkens vor der Periodengrenze) liegen in [VAL, VAH]. Entscheidung am Ende der zweiten Periode, frühestens 10:30, spätestens 14:00, nur das erste Auftreten. **Short** (bzw. Long). Ziel = Abstand zum gegenüberliegenden VA-Rand − 1 Tick (≥ 8, sonst kein Trade). Stop `SD_60`, Ausstieg Flat |
| **Q02** | **Naked POC als Magnet** (Dalton, *Markets in Profile*: unberührte Referenzen werden aufgesucht; „virgin POC“) | Naked = RTH-POC eines der ≤ 5 Vortage, der danach nicht gehandelt wurde: eigenes POST, alle späteren Sitzungsteile, heutiges ON, heutige RTH-Balken vor T. T ∈ {10:30, 12:00, 13:30}: nächstgelegener naked POC mit 8 ≤ Abstand d ≤ `SD_60` → in Richtung POC. Ziel max(4, d − 2), Stop d, Haltedauer 60 min |
| **Q03** | **Poor High/Low wird repariert** (Dalton, *Markets in Profile*: unvollständige Auktion ohne Exzess wird später nachgeholt) | Vortag mit Poor High (bzw. Low), unrepariert: Hoch noch nicht wieder erreicht in Vortages-POST, heutigem ON und heutiger RTH vor 10:00. Um 10:00 mit 8 ≤ d ≤ `SD_60` zum Extrem → Richtung Extrem. Bei zwei Kandidaten gilt der nähere (bei gleichem Abstand kein Trade). Ziel max(4, d − 2), Stop d, Ausstieg Flat |
| **Q04** | **Wertbeziehung zweier Tage** (Dalton, *Mind over Markets*, „Value-Area Relationships“: höherer Wert ohne Überlappung = Initiativ-Käufer) + Akzeptanz | Vortages-VAL > VAH des Tages davor → aufwärts (gespiegelt abwärts). Um 10:00 Preis > Vortages-VAH (bzw. < VAL) → Fortsetzung bis Flat, Katastrophen-Stop |
| **Q05** | **Ausbruch aus Mehrtages-Balance** (Steidlmayer; Dalton, *Markets in Profile*: Balance → Ungleichgewicht, „bracket breakout“) | Die VAs der letzten 3 Tage schneiden sich, und (max VAH − min VAL) ≤ 1,5 × mittlere VA-Breite → Balance [BL, BH]. 5-min-Raster 10:05–14:00. Erster Preis ≥ BH + 2 mit RTH-Hoch vorher < BH + 2 und 5-min-Delta > 0 → **Long** (gespiegelt Short); je Seite einmal. Stop = Abstand zu BH − 2 (mindestens 8), Ausstieg Flat |

### Abgrenzung zu K01, K02, Marx-ORB/Gap und M04–M06

- **Q01 vs. M37/H14:** M37 handelt die Ablehnung am VA-Rand Richtung POC (intraday, Rand-Berührung). H14 handelt die Akzeptanz
  außerhalb. Q01 verlangt eine **Eröffnung außerhalb** und zwei volle Perioden **in** der VA, Ziel ist der gegenüberliegende Rand.
  Ein anderes Ereignis, aber dieselbe Familie wie Febo (VA-Re-Entry, siehe oben).
- **Q01/Q04 vs. Marx-Gap:** Marx handelt Gap-Größe und -Richtung gegenüber dem Vortagesschluss. Q01/Q04 beziehen sich auf die **VA**
  (Volumenverteilung), nicht auf den Schluss. Q01 ist eine Rückkehr, keine Gap-Fortsetzung.
- **Q04 vs. TSMOM (M10) / amt-m3:** Die Wertverlagerung über zwei ganze Tage ist mit Tagesmomentum verwandt. Offengelegt; die
  Beta-/Drift-Kontrolle ist dafür Pflicht.
- **Q05 vs. ORB (M08), K04 und M38:** ORB bricht die Eröffnungsspanne, K04 das Vortages-Hoch/-Tief mit Volumenfilter. Q05 bricht
  eine **Dreitages-Wertzone** und verlangt vorherige Balance. Bleibt Ausbruchs-Familie.
- **Q02/Q03 vs. K01/K02:** Q02/Q03 sind Ziel-/Magnet-Logiken an historischen Profil-Referenzen. Weder IB-Erweiterung (K01) noch
  VWAP (K02).
- **M04–M06:** Kein Konzept nutzt das Overnight-Inventar als Signal. Heutiges ON dient nur als „wurde der Preis berührt?“
  (Q02/Q03).

## 3. Kontrollen (wie Studie 7)

1. **Zufallsrichtung** (20 Seeds, gleiche Einstiege/Stops/Ziele/Ausstiege) → `p_dir`.
2. **Timing-Placebo** (20 Seeds; gleiche Seite, Stop, Ziel und Haltedauer bzw. Flat; zufällige Minute) → `p_time`. Fenster (ET):
   Q01 10:00–14:00, Q02 10:30–13:30, Q03 10:00–13:00, Q04 10:00–13:00, Q05 10:05–14:00.
3. **Drift/Beta:** Netto je Trade minus „immer long zur selben Uhrzeit, gleiche Haltedauer, gleiche Kosten, ohne Stop“. Die Basislinie
   ist das Mittel über alle gehandelten DEV-Tage (`study7.baseline_long`). Block-Bootstrap der Tagesreihe des Überschusses → `p_beta`.
4. **Seiten-Symmetrie:** Long/Short getrennt, `p_short_neg` (einseitig, Normalapproximation).

## 4. Gate (je Hypothese, alle Punkte Pflicht)

- **Wie Studie 2:**
  - ≥ 200 Trades;
  - PF ≥ 1,10 (S1);
  - Erwartung > 0;
  - Netto S2 > 0;
  - `p_dir` < 0,10;
  - Holm-p ≤ 0,20 über die 5 Hypothesen;
  - Kill bei ≥ 2 negativen DEV-Jahren.
- **(a)** Überschuss über die Basislinie > 0 **und** `p_beta` < 0,10.
- **(b)** Short-Seite nicht signifikant negativ: Verstoß, wenn Netto_short < 0 und `p_short_neg` < 0,10.
- **(c)** `p_time` < 0,10.
- **Häufigkeit:** höchstens 3 Trades je Tag.
- **Nur berichtet:** Deflated Sharpe mit N_bekannt und N_konservativ; je Jahr, je Seite, Ausstiegsgründe.

## 5. Tests vor dem Einfrieren (`test_study9.py`, nur synthetische Daten)

- **Value Area per Handrechnung:** Paar-Schritt, POC-Gleichstand, Rasterlücken.
- **`build_profile` gegen Ticks:** Volumen, Kauf, je Preis, TPO; Poor High positiv **und** negativ konstruiert.
- **Naked-POC-Logik:** eigenes POST, spätere Tage, heutiges ON.
- **Präfix-Kausalität aller Merkmale:** Balken ab T fehlen oder sind verändert.
- **Q01 und Q05 per Handfall**, jeweils mit Negativfall.
- **Historie nur aus Vortagen.**
- **Kontrollen:** 20 Seeds, ≤ 3 Trades/Tag.
- **Mutationsprobe**, alle müssen erkannt werden:
  - Lookahead im Preis;
  - VA-Einzelschritt statt Paar;
  - POC-Gleichstand oben;
  - Naked POC ignoriert ON;
  - Poor High nur über das Extrem definiert;
  - Historien-Leck.

## 6. Ablauf

1. Profil-Cache bauen (reine Aggregation, vor dem Einfrieren gestartet), dann einfrieren.
2. `profile1d.py validate --days 8`.
3. `study9.py run` (verweigert ohne gültigen Lock), dann `report`, dann `report --log`. Das Log wird unter der exklusiven Sperrdatei
   `EXPERIMENT_LOG.jsonl.lock` ergänzt und unmittelbar davor neu gelesen.
4. `STUDY9_ERGEBNIS_DEV.md` wird auch bei negativem Ergebnis geschrieben.
5. **Besteht eine Hypothese:** Stopp, keine VAL, Meldung an den Hauptstrang zur tickgenauen Nachrechnung.
6. **Besteht nichts:** Dokumentieren, keine Nachoptimierung.
