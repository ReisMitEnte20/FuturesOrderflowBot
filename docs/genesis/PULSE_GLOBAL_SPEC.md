# PULSE GLOBAL – Vorregistrierung der Strategiemodule (Spezifikation vor jeder Datenauswertung)

**Status: ENTWURF v0.1 vom 23.12.2026. Noch NICHT eingefroren.** Eingefroren wird dieses Dokument versioniert zusammen mit
dem GENESIS-Forschungsregister durch Astra, **vor** dem ersten Strategieergebnis. Danach sind Änderungen nur als datierter
Nachtrag am Ende zulässig. Die Regeln oben bleiben dann unverändert.

- **Keine Ergebnisse.** Dieses Dokument enthält keine Kennzahl, keinen Backtest und keine Leistungsbehauptung. Es wurde
  kein Code auf Marktdaten ausgeführt.
- **Nur Research und Simulation.** Keine Orders, keine Broker-Anbindung, keine Änderung laufender Strategien
  (P0/B-R0, P1, PULSE 1.1.x, PULSE R5). Strategien erzeugen nur `TradeSignal`.
- **Grundlagen** (gelesen, nicht geändert):
  - `docs/genesis/RANGEXV_SPEC.md` (4RxV mit Session-Reset R13)
  - `docs/genesis/literature/GENESIS_LITERATURE_SCAN.md` (G01–G25)
  - `docs/genesis/LUCID_RULES_2026-12-23.md`
  - `docs/pulse24/PULSE24_REGISTER.md` und `docs/pulse24/PULSE24_RULES.md`
  - `docs/POI_PULLBACK_V1_RULES.md` (Triggerlinie, Delta beim Bruch)
  - `docs/SMART_POI_RULES.md` (POI-Familien)
  - `docs/PULSE_GLOBAL_DATA_READINESS.md`

Alle Regeln sind für **Long** beschrieben. Short ist spiegelbildlich: Hoch ↔ Tief, über ↔ unter, Vorzeichen von Delta und
Aggressor umgekehrt, d = +1 ↔ d = −1.

---

## 0. Datenlage und verbindlicher Forschungssplit

### 0.1 Was die Daten enthalten und was nicht

| Vorhanden | Nicht vorhanden |
|---|---|
| MNQ-Einzeltrades 06.05.2019 bis 12/2026 (Endloskontrakt `MNQ.CONT`, **nicht** rückwärts angepasst) | Bid/Ask-Quotes |
| je Trade: Zeitstempel, Preis, Größe, Aggressor-Seite, Feed-Reihenfolge | Orderbuch / DOM / L2, Market-by-Order |
| | Teilnehmer-IDs |

**Folgen für alle Regeln:**
- Jedes Merkmal wird **kausal aus Trades** berechnet oder aus Bars, die aus diesen Trades gebaut sind.
- Fehlt eine Größe, gilt `InsufficientData`. Es wird nichts erfunden: kein Spread, keine Queue, keine Iceberg-Erkennung.
- Bis Mitte 2022 haben die Zeitstempel nur Millisekunden-Auflösung. Ausführungs-Cluster (§1.2) sind dort gröber.
  Deshalb wird die Stabilität 2021 gegen 2022+ getrennt berichtet.

### 0.2 Verbindlicher Split (eingefroren von Astra, Direktive 04)

| Zeitraum | Rolle | Zugriff in diesem Programm |
|---|---|---|
| 06.05.2019–31.12.2019 | Liquiditäts- und Robustheitstest | erst nach bestandener Validierung, nur unveränderte Konfigurationen (§8.3) |
| 01.01.2020–31.12.2020 | Krisen-Stresstest | wie 2019 |
| 01.01.2021–30.06.2024 | **Entwicklung (DEV)** | einziger Zeitraum für Parameterwahl innerhalb des Rasters |
| 01.07.2024–31.12.2024 | **Validierung (VAL)** | genau eine Konfiguration je Modul, unverändert, einmalig |
| 01.01.2025–31.12.2025 | reservierter finaler Tickdaten-Test | einmalig, siehe §8.3. Kennzeichnung: **„reserviert, nicht unberührt“** |
| 01.01.2026–11.12.2026 | nur Vergleich mit bisherigen Ergebnissen (P0/P1/PULSE R5) | keine Auswahl, keine Parameterwahl |
| ab 14.12.2026 | Forward-Reservierung | nur Shadow, keine Forschung |

**Vorbelastung (ehrlich):**
- **2025** wurde auf NQ-Minutenbasis für OIP-P untersucht (ALPHA4 Phase 2). ALPHA4 Charge 2 / Gruppe O haben 2023–2025 auf
  1m-Ebene berührt. Auf Tick-Ebene ist 2025 unberührt, insgesamt aber **nicht** unberührt.
- **2023 bis 06/2024** (Teil von DEV) lagen schon in PULSE24 DEV (NQ 1m). Für die Entwicklung ist das zulässig. Diese Daten
  dürfen nie als Holdout bezeichnet werden.
- Die Zeitaufteilung im Literaturscan (§3 dort) ist ein **überholter Vorschlag**. Für alle G-Tests in §7 gilt der Split oben.

### 0.3 Datenqualität (vor jeder Auswertung festgelegt)

- **Ausschluss je Börsentag:** Es zählen nur Tage mit QA-Status `COMPLETE`. Bei `PARTIAL`, einer Lücke > 60 s in der
  NY-Kernzeit oder einem offenen Datendefekt (z. B. das Muster „exakt 10.000 Trades je Stunde“) gilt:
  - Ausgewertet wird **bis zum ersten Defekt**, danach ist der Tag gesperrt.
  - Die 4RxV-Kette ist ab dem Defekt unsicher (RANGEXV §4).
  - Es wird nichts aufgefüllt.
- **Rolltage:** Der Endloskontrakt springt am Roll um den Kalenderspread.
  - Preislevels aus dem alten Kontrakt (P1–P3 in §1.4) sind am ersten Börsentag des neuen Kontrakts ungültig.
  - Kein Merkmal mit Preisdifferenzen über die Rollgrenze hinweg.
  - Der Rollkalender kommt aus `config/calendars/cme-equity-rolls.json` (ab 03/2023) und für H19–Z22 aus
    `research/data-engine/cme-equity-rolls-history.json` (`globex.HISTORY_ROLLS`). Die historischen Rolltage folgen der
    CME-Regel und sind gegen die Preissprünge im Endloskontrakt zu prüfen (roll_scan), bevor DEV ausgewertet wird.
- **Kalender:** Feiertage, Frühschlüsse und Schließtage aus `config/calendars/`. Für 2019–2021 gelten zusätzlich:
  - die tägliche 16:15-Pause bis Juni 2021;
  - COVID-Stopps und Limit-Down-Phasen 2020 als bekannte Marktereignisse.
  Ein geschlossener Börsentag ist **kein** fehlender Tag.

---

## 1. Architektur und gemeinsame Komponenten

```
Trades (Feed-Reihenfolge) ─► K1 Daten/Kalender/QA ─► K2 4RxV-Ketten (Scale 2 und 4, Session-Anker)
                                    │                         │
                                    ▼                         ▼
                           K3 kausale adaptive Merkmale ◄─────┘
                                    │
           ┌────────────────────────┼─────────────────────────────┐
           ▼                        ▼                             ▼
   K4 POI-Katalog         K5 Impuls/Pullback/Trigger      K6 Regimefilter (fest)
           └───────────► Module: IMPULSE · RETEST · ABSORB · SWEEP · FLOW ◄─┘
                                    │  nur TradeSignal
                                    ▼
                   K7 RiskManager (fail-closed Gatekeeper, Lucid-Regeln)
                                    │  RiskDecision.Approved
                                    ▼
                   K8 Kostenmodell + konservative Tick-Simulation (Fills)
                                    │
                                    ▼
                   Forschungsregister (jede Konfiguration, append-only)
```

**Grundsätze:**
- **Module** erzeugen ausschließlich `TradeSignal` mit diesen Feldern: Modul-ID, Konfig-ID, Richtung, Signal-Trade-Index,
  Signalzeit, Referenzpreis, Stoppreis, Ziel bzw. Exitprofil, BE-/Trailing-Profil, Begründung.
- **Kein Modul** kennt Konto, Position oder Ausführung.
- Der **RiskManager** entscheidet fail-closed:
  - Fehlt eine Eingabe oder ist ein Zustand unbekannt, wird abgelehnt.
  - Jede Ablehnung wird mit Grund protokolliert.
- **Kosten**, Tickwert und Gebühren kommen nur aus `config/`. Diese Spezifikation enthält keine Gebühren- oder
  Slippage-Zahlen als Regel.

### 1.1 Notation

| Symbol | Bedeutung |
|---|---|
| τ | Instrument-Tick (aus `config/instruments/mnq.example.json`) |
| i | Trade-Index in Feed-Reihenfolge; t_i Zeit, p_i Preis, q_i Größe, ε_i ∈ {+1 Käufer-Aggressor, −1 Verkäufer-Aggressor} |
| S, G, R | 4RxV-Scale; Raster G = τ·S; Spanne R = 4·G (RANGEXV §2) |
| b | geschlossene 4RxV-Kerze: O_b, H_b, L_b, C_b, V_b = Σq, δ_b = Σ ε·q, n_b Trades, t^s_b Start, t^e_b Zeit des Bruchtrades, dir_b = sign(C_b − O_b) |
| d | Handelsrichtung, +1 Long / −1 Short |
| Börsentag | beginnt 17:00 CT des Vortags (CME), endet mit der Tagespause |
| Bucket β(t) | 30-min-Bucket der CT-Uhrzeit von t |
| Q_X(x, t) | adaptiver Quantilrang von x, siehe §1.3 |
| M_δ(b) | (1/10)·Σ_{j=b−9..b} \|δ_j\| über die letzten 10 geschlossenen Kerzen derselben Kette und Session |
| r | geplantes Risiko je Trade in Ticks: \|Fill-Referenz − Stoppreis\| / τ |
| c_rt | Round-Trip-Kosten in Ticks aus dem Kostenmodell (Gebühr + Basis-Slippage), aufgerundet |

### 1.2 K1 – Daten, Kalender, Ereigniszeit

- **Reihenfolge:** Trades werden strikt in Feed-Reihenfolge (`recorder_sequence` bzw. `source_sequence`) verarbeitet.
  Gleiche Zeitstempel werden nie umsortiert.
- **Aggressor-Ereignis (Ausführungs-Cluster):** eine maximale Folge aufeinanderfolgender Trades mit gleichem Zeitstempel
  und gleicher Seite. Kennwerte: q_e = Σq, ε_e, Startpreis, Endpreis, k_e = Zahl verschiedener Preisstufen.
  Diese Größe wird für G02, G07 und SWEEP benutzt.
- **Segmente (CT, wie PULSE24):**

  | Segment | Zeit (CT) |
  |---|---|
  | Globex-Eröffnung | 17:00–18:00 |
  | Asien | 18:00–02:00 |
  | London/EU | 02:00–07:00 |
  | US-Premarket | 07:00–08:30 |
  | NY-Open | 08:30–09:30 |
  | Midday | 09:30–13:00 |
  | Nachmittag | 13:00–14:30 |
  | Close | 14:30–15:00 |
  | Post-Close | 15:00–16:00 |

  Ergebnisse werden **je Segment berichtet**. Eine Einschränkung auf Segmente ist **kein** Rasterparameter: keine
  nachträgliche Auswahl guter Uhrzeiten.

### 1.3 K3 – kausale adaptive Merkmale (Normierung)

- **Referenzmenge:** Für ein Merkmal X ist Ref_X(t) die Menge aller Werte von X, die in demselben Bucket β(t) an den letzten
  20 abgeschlossenen `COMPLETE`-Börsentagen vor dem Börsentag von t angefallen sind. Bei Kerzenmerkmalen gilt dabei
  dieselbe Scale.
- **Quantilrang:** Q_X(x, t) = Anteil der Werte in Ref_X(t), die ≤ x sind.
- **Mindestmenge:** Liegen weniger als 10 Börsentage in der Referenz, gilt `InsufficientData` und es gibt kein Signal.
- **Warm-up über Splitgrenzen:**
  - Die Referenz darf Tage aus dem vorherigen Splitabschnitt enthalten (z. B. 06/2024 für VAL).
  - Diese Tage dienen **nur** der Normierung. Sie werden nie für Renditen oder für die Parameterwahl genutzt.
  - Die ersten 20 Börsentage ab dem 06.05.2019 sind reiner Warm-up.
- **Kausalität:**
  - Ein Merkmal zur Zeit des Trades i nutzt nur Trades ≤ i.
  - Kerzenmerkmale nutzen nur geschlossene Kerzen. Eine Kerze b ist erst mit ihrem Bruchtrade bekannt. Dieser Trade gehört
    nach RANGEXV R10 schon zur nächsten Kerze.
- **Pflicht-Kausalitätstest (je Modul, vor DEV):**
  - Alle Trades nach Index i werden zufällig verändert.
  - Signale bis einschließlich i müssen dabei bitgleich bleiben.

### 1.4 K4 – POI-Katalog (nur vor t bekannte Level)

| ID | Level | bekannt ab |
|---|---|---|
| P1 | Hoch/Tief des vorherigen Börsentags | Ende des Vortags |
| P2 | Hoch/Tief des letzten abgeschlossenen Segments Asien, London/EU und NY-RTH (08:30–15:00 CT) | Segmentende |
| P3 | POC/VAH/VAL (70 %) des Volumenprofils der vorherigen NY-RTH, Raster τ | Ende der NY-RTH |
| P4 | Session-VWAP des laufenden Börsentags | Stand der letzten geschlossenen Kerze |
| P5 | bestätigte 4RxV-Swing-Extreme des laufenden Börsentags: H_b > H der 3 Kerzen davor und danach | Schluss der 3. Kerze danach |
| P6 | RTH-Eröffnungspreis (08:30 CT) | 08:30 CT |

- **Zone** Z(ℓ) = [ℓ − 2τ, ℓ + 2τ]. Überlappende Zonen werden zu einem Kandidaten zusammengefasst.
- **POI-Kontakt Long** an Level ℓ: Kerze b mit L_b ≤ ℓ + 2τ, H_b ≥ ℓ − 2τ und C_{b−1} > ℓ + 2τ (Annäherung von oben).
- **Rolltag:** Am ersten Börsentag eines neuen Kontrakts gelten nur P4–P6.
- Die Zonenbreite (2τ) und der Katalog sind **fest**. Sie sind keine Rasterparameter.

### 1.5 K2/K5 – 4RxV, Impuls, Pullback, Trigger, Delta-Flip, Absorption

**4RxV (K2):**
- Builder exakt nach RANGEXV §3.1:
  - R1–R13;
  - Anker = erster Trade des ATAS-Sessionbeginns;
  - erste **zwei** Kerzen ±R;
  - kein Reset bei Lücken innerhalb der Session (R14).
- Der heutige C#-Builder bildet R13 nicht ab. Er ist für PULSE GLOBAL erst nach der Korrektur (Aufgabe 6A) zulässig.
- **Scale je Segment (fest, aus dem Sessionplan des Nutzers):** S = 2 von 17:00 bis 08:30 CT, S = 4 von 08:30 bis 16:00 CT.
  - Beide Ketten laufen ab demselben Anker.
  - Ein Modul liest im jeweiligen Segment die Kette dieses Segments.
  - Ein Setup, das über 08:30 CT hinweg reicht, verfällt.
- **Paritätsvorbehalt:**
  - Scale 4 ab Session-Anker ist noch nicht gegen ATAS getestet (RANGEXV §9.1).
  - Bis zur Abnahme nach RANGEXV §8.4 heißen alle Ergebnisse **„4RxV-Nachbau, ATAS-Parität offen“**.
- **Signalsperre:** Es gibt kein Signal, solange in der aktuellen Session weniger als 10 Kerzen der relevanten Kette
  geschlossen sind. Grund: M_δ braucht 10 Kerzen, und R13 betrifft die ersten zwei Kerzen.

**Impuls I (Richtung d):**
- **Definition:** maximale Folge aufeinanderfolgender geschlossener Kerzen b_s … b_e mit dir_b = d, ohne Gegenkerze.
- **Kennwerte:**
  - Länge L = e − s + 1
  - Amplitude A = d·(C_e − O_s)/τ in Ticks
  - Dauer T = t^e_e − t^s_s in Sekunden
  - Geschwindigkeit v = A/T
  - Flussanteil φ = Σδ_b / ΣV_b über s…e
- **POI-Abgang:** Die erste Impulskerze b_s oder ihre direkte Vorkerze hat einen POI-Kontakt (§1.4), der vor t^s_s bekannt
  war und zu d passt (Long: Unterstützung von oben berührt).
- **Qualifikation:** L ≥ L_min, Q_v(v, t) ≥ q_v, d·φ > 0, POI-Abgang erfüllt.
- **Impulsende:** die erste geschlossene Kerze mit dir = −d.

**Pullback und Triggerlinie (nach Impulsende):**
- **Gegenkerzen:** c_1 … c_n (dir = −d). Sie werden ab Impulsende gezählt und müssen nicht direkt aufeinander folgen.
  Zulässig ist n ∈ {1, 2, 3}. Die 4. Gegenkerze macht das Setup ungültig.
- **Pullback-Extrem:** S_pb = tiefstes Rohtief aller Trades vom Impulsende bis jetzt.
- **Impulshoch:** H_I = höchstes Rohhoch des Impulses.
- **Retracement:** ρ = (H_I − S_pb) / (H_I − L_{b_s}).
- **Triggerlinie Λ:** höchstes Rohhoch der bisherigen Gegenkerzenfolge. Das ist die Annahme aus POI_PULLBACK_V1 §3,
  unverändert übernommen.
- **Triggerbruch:** der erste Roh-Trade mit p_i ≥ Λ + τ. Eine bloße Berührung reicht nicht.

**Delta-Flip (zum Triggerzeitpunkt):**
- **Pullback-Delta:** Δ_pb = Σ δ über alle geschlossenen Gegenkerzen. Bedingung: d·Δ_pb < 0, d. h. der Fluss lief während
  des Pullbacks gegen d.
- **Flip-Delta:** Δ_flip = Σ ε_i·q_i vom ersten Trade nach dem Schluss der letzten Gegenkerze bis **einschließlich** des
  Bruchtrades. Gemessen wird laufend, nicht das spätere Kerzendelta.
- **Bedingung:** d·Δ_flip > 0 und |Δ_flip| ≥ k_Δ · M_δ(letzte Gegenkerze).

**Absorption (Trades-only-Definition nach G02, Patzelt/Bouchaud):**
- **Fenster:** W = alle Aggressor-Ereignisse vom Impulsende bis vor den Bruchtrade.
- **Kennwerte:** Für jedes gleitende Teilfenster aus N aufeinanderfolgenden Ereignissen in W:
  - E_N = (1/N)·Σ ε_e
  - R_N = (Endpreis − Startpreis)/τ
- **Absorption gilt als vorhanden**, wenn ein solches Teilfenster folgende Bedingungen erfüllt:
  - −d·E_N ≥ e*, mit e* = q_abs-Quantil von |E_N| in Ref(t). Die Aggression lief also gegen d.
  - d·R_N ≥ −1. Der Preis kam in Richtung der Aggression höchstens 1 Tick voran.
  - Das tiefste Rohtief des Teilfensters liegt in [S_pb, S_pb + 2τ]. Die Absorption fand also am Pullback-Extrem statt.
- **Datenvorbehalt:** Ein Orderbuch ist nicht vorhanden. Gemessen wird also nur „Aggression ohne Fortschritt“, keine
  sichtbare Limit-Liquidität.

### 1.6 K6 – Regimefilter (fest, nicht optimiert)

Für alle Module gilt derselbe feste Filter RF1. Er ist **kein** Rasterparameter.

| Regel | Bedingung |
|---|---|
| Volatilitätsextrem | keine Einstiege, wenn Q_RV60(RV60, t) > 0,99. RV60 = Hoch − Tief aller Trades der letzten 60 min in Ticks |
| Dünner Markt | keine Einstiege, wenn Q_N60(Trades der letzten 60 min) < 0,01 |
| Makro-Fenster | 08:30–08:35 und 10:00–10:05 ET an Release-Tagen gesperrt, **nur wenn** G21 den Effekt bestätigt **und** ein Release-Kalender in `config/` liegt. Sonst aus, mit Sensitivität berichtet |
| Bekannte Ereignistage | Limit-Down-, Handelsstopp- und Ausfallphasen aus dem Kalender: gesperrt bis 30 min nach Wiederaufnahme |

Die Variante ohne Filter (RF0) wird nur für die je Modul ausgewählte Konfiguration als **Sensitivität** berichtet. Sie ist
nie wählbar.

### 1.7 K7 – Risikoschicht (RiskManager, fail-closed)

Diese Regeln gelten für alle Module gleich und sind keine Rasterparameter.

| Regel | Wert |
|---|---|
| Größe in der Forschung | 1 MNQ. Größenwahl erst später über G10/Lucid-Simulation (Aufgabe H) |
| Positionen | max. 1 global, über alle Module. Kein Pyramidisieren, kein Nachkauf, kein Martingale, kein Hedging (Lucid R-HEDGE) |
| Risiko je Trade | r ≥ r_min = max(8, 2·c_rt) Ticks (Mikroscalping-Schutz) und r ≤ r_max. r_max kommt aus der Risiko-Konfiguration, Forschungsstandard 60 Ticks. Außerhalb dieser Grenzen wird abgelehnt, nicht angepasst |
| Tagesstopp | Sobald realisierter plus offener Tagesverlust ≥ D_stop: keine neuen Einstiege bis zum nächsten Börsentag. D_stop = min(3·r_max Ticks × Tickwert aus `config/`, 50 % der DLL-Variante) |
| Einstiege je Börsentag | max. 6 je Modul im Einzeltest, max. 10 im Portfolio |
| Pause | 10 min nach jedem Verlusttrade |
| Wiedereinstieg | gleiches Modul und gleiche Richtung frühestens nach 3 geschlossenen Kerzen der Kette. Ein Setup ergibt höchstens einen Einstieg |
| Zeiten (Lucid-kompatibel, primär S8b) | Einstiege ab 17:00 CT (nach Signalsperre) bis 14:25 CT. Flat-Zwang 14:40 CT (15:40 ET). An Frühschlusstagen keine Einstiege 15 min vor und flat 5 min vor dem Kalender-Schluss. Kein Halten über die Tagespause oder das Wochenende |
| Lucid-Rahmen (Simulation, Stufe §8.4) | MLL 2.000 EOD-Trailing, Lock 52.100/50.100. DLL-Varianten Pro 1.200, Flex Off oder 1.200. Offene PnL zählt (S5a). Strengere Lesarten zuerst (S1b, S2a, S3a, S4a, S8b). Alle Werte aus `config/propfirms/lucid*-50k.json` bzw. LUCID_RULES §4, nie hartkodiert |
| Mikroscalping | Anteil des Bruttogewinns aus Trades mit Haltedauer ≤ 5 s wird je Konfiguration gemessen (Verwerfung siehe §8.2) |
| Inaktivität | Jede Lücke ≥ 25 Kalendertage ohne Trade wird je Konfiguration ausgewiesen (Lucid: 30 Tage) |
| Portfolio-Priorität (erst ab Aufgabe H) | gleichzeitige Signale: zeitlich erstes gewinnt; bei Gleichstand ABSORB > RETEST > SWEEP > IMPULSE > FLOW |

### 1.8 K8 – Kostenmodell und Simulation

- **Kosten:**
  - Gebühren aus `config/fees/amp-rithmic-mnq.example.json` (bzw. einer Lucid-Kommissionsdatei), Tickwert aus
    `config/instruments/mnq.example.json`.
  - Slippage je Market-Fill aus der Kostenkonfiguration: Basis (Projektstandard bisher 1 Tick) und Stress (2 und 3 Ticks).
  - Alle Kennzahlen werden **netto** berichtet.
- **Einstieg:** Market. Fill = Preis des ersten Trades mit Zeitstempel > t_signal + λ, verschlechtert um die Slippage.
  λ ist die Latenz aus der Konfiguration. Sensitivität mit 2·λ.
- **Stop:** Stop-Market. Er löst beim ersten Trade mit p ≤ Stoppreis aus (Long). Fill = Preis dieses Trades minus Slippage.
  Bei einem Gap wird also zum ersten Trade jenseits des Stops gefüllt.
- **Ziel:** Limit. Es gilt nur als gefüllt, wenn ein Trade das Ziel um mindestens 1 τ durchhandelt. Keine Slippage.
- **Time-Exit / Flat-Zwang:** Market am ersten Trade nach dem Zeitpunkt, plus Slippage.
- **BE und Trailing** wirken ab dem Trade **nach** dem auslösenden Trade, nie rückwirkend.
- **Kostenhülle G01 als Gate:**
  - Ein Modul darf nur Haltedauern nutzen, die G01 (§7.1) nicht gesperrt hat.
  - Liegt das Haltedauerprofil eines Moduls überwiegend in gesperrten Horizonten, wird das Modul vor DEV gestoppt.
    Das gilt als Ergebnis, nicht als Fehler.

### 1.9 Gemeinsame Exit- und Management-Profile

| Profil | Regel |
|---|---|
| E-Z15 | Ziel = Fill + 1,5·r Ticks |
| E-Z25 | Ziel = Fill + 2,5·r Ticks |
| E-T | kein festes Ziel. Ab MFE ≥ 1,5·r wird der Stop nach jeder geschlossenen Kerze der Kette auf die Umkehrgrenze der offenen Kerze − τ nachgezogen. Diese Grenze ist (für dir = +1) Oprev − R nach RANGEXV R2, der Stop wird nur verbessert |
| BE-0 | kein Break-even |
| BE-1 | ab MFE ≥ 1,0·r: Stop auf Fill + c_rt Ticks (kostenneutraler BE) |
| Time-Exit | max. 60 min Haltedauer (FLOW: modulspezifisch h). Flat-Zwang nach §1.7 |

---

## 2. Modul PULSE IMPULSE – Impuls aus einem POI, Einstieg ohne Pullback

**Hypothese:** Ein schneller, flussgestützter 4RxV-Impuls, der an einem POI beginnt, setzt sich nach der Qualifikation
mindestens um 1,5·r fort.

**Literaturvorbehalt:** Reines Delta-/CVD-Momentum sollte scheitern (Lillo/Farmer 2004, G03). IMPULSE ist deshalb an G03
gekoppelt, siehe Verwerfungskriterien.

| Feld | Festlegung |
|---|---|
| **Exakte mathematische Bedingungen** | Impuls I nach §1.5 mit L ≥ L_min, Q_v(v, t) ≥ q_v, d·φ > 0, POI-Abgang (P1–P6). Die Signalbedingung wird am Bruchtrade ausgewertet, der die L_min-te Impulskerze schließt, also zum frühesten Zeitpunkt, an dem die Kerze bekannt ist. **Raster:** L_min ∈ {3, 5}, q_v ∈ {0,80; 0,90} |
| **Eintrittsbedingungen** | Signal am genannten Bruchtrade, Richtung d. Fill nach §1.8. RF1 frei, RiskManager genehmigt, Signalsperre aufgehoben |
| **Ungültigkeitsbedingungen** | Gegenkerze vor Erreichen von L_min. Der POI-Kontakt liegt mehr als 3 Kerzen vor b_s. Datenlücke > 60 s im Impuls. Session- oder Scale-Wechsel (08:30 CT) im Impuls. Rolltag ohne gültiges Level. r außerhalb [r_min, r_max]. Zweites Signal desselben Impulses (z. B. bei L = 6 nach L_min = 5) |
| **Stop** | Umkehrgrenze der beim Fill offenen Kerze − τ: Long Oprev − R − τ nach RANGEXV R2. Ein Unterschreiten bestätigt die erste Gegenkerze |
| **Ziel** | Exitprofil E ∈ {E-Z15, E-Z25, E-T} (§1.9), Time-Exit 60 min |
| **Break-even** | BE ∈ {BE-0, BE-1} |
| **Trailing** | nur im Profil E-T |
| **Risikomanagement** | §1.7 vollständig: 1 MNQ, r-Grenzen, Tagesstopp D_stop, max. 6 Einstiege/Tag, 10 min Pause nach Verlust, Lucid-Zeiten (Flat 14:40 CT), Lucid-Simulation erst in Stufe §8.4 |
| **Negative Kontrolle** | (1) Zufallseinstieg: je Börsentag und Segment gleiche Einstiegszahl, zufälliger Trade-Zeitpunkt im Segment, Richtung wie das echte Signal, gleiches r, gleiche Exits. 200 feste Seeds (1…200). (2) Gemischte Vorzeichen: ε innerhalb von 10-min-Blöcken permutiert (Preise und Volumen bleiben), φ und Q_v neu berechnet. (3) Platzebo-POI: alle Level um +8τ verschoben |
| **Forschungsbudget** | 2 × 2 × 3 × 2 = **24 Konfigurationen** auf DEV |
| **Verwerfungskriterien** | §8.2 vollständig. Zusätzlich: Ist das Netto mit gemischten Vorzeichen ≥ 80 % des echten Nettos, gilt der Flussanteil als wertlos und IMPULSE als reines Preis-Momentum (Dublette verworfener ALPHA-Ausbruchsfamilien). Dann **verworfen**. Liefert das Platzebo-POI ≥ 80 % des Nettos, ist der POI-Bezug wertlos. Das wird protokolliert, ist aber allein kein Verwerfungsgrund |

---

## 3. Modul PULSE RETEST – POI → Impuls → Pullback → Delta-Flip → Triggerbruch

**Hypothese:** Das Setup des Nutzers **ohne** Absorptionsbedingung. Nach einem qualifizierten POI-Impuls und einem
flachen Pullback mit Gegenfluss zeigt ein Delta-Flip beim Bruch der Triggerlinie die Fortsetzung an.

RETEST ist zugleich die **Vergleichsbasis für ABSORB**: gleiche Kandidaten, gleicher Bruch.

| Feld | Festlegung |
|---|---|
| **Exakte mathematische Bedingungen** | Impuls nach §1.5 mit L ≥ L_min, Q_v ≥ 0,80 (fest), d·φ > 0, POI-Abgang. Pullback mit n ∈ {1, 2, 3} Gegenkerzen, ρ ≤ ρ_max, d·Δ_pb < 0. Triggerbruch p_i ≥ Λ + τ. Delta-Flip d·Δ_flip > 0 und \|Δ_flip\| ≥ k_Δ·M_δ. **Raster:** L_min ∈ {3, 5}, ρ_max ∈ {0,50; 0,75}, k_Δ ∈ {1,0; 1,5} |
| **Eintrittsbedingungen** | Signal am Bruchtrade, wenn alle Bedingungen zu diesem Trade erfüllt sind. Fehlt der Flip am **ersten** Bruchtrade, verfällt das Setup. Es gibt keinen zweiten Anlauf. Fill nach §1.8 |
| **Ungültigkeitsbedingungen** | 4. Gegenkerze. Strukturbruch: ein Trade < L_{b_s} (Impulsursprung). ρ > ρ_max. Mehr als 15 min vom Impulsende bis zum Bruch. Datenlücke > 60 s. Scale- oder Sessionwechsel. Flip nicht erfüllt am ersten Bruchtrade. r außerhalb [r_min, r_max] |
| **Stop** | S_pb − τ (Pullback-Extrem minus 1 Tick, wie POI_PULLBACK_V1 §5) |
| **Ziel** | E ∈ {E-Z15, E-Z25, E-T}, Time-Exit 60 min |
| **Break-even** | BE ∈ {BE-0, BE-1} |
| **Trailing** | nur im Profil E-T |
| **Risikomanagement** | §1.7 vollständig |
| **Negative Kontrolle** | (1) Zufallseinstieg wie IMPULSE, 200 Seeds. (2) Gemischte Vorzeichen (10-min-Blöcke): Δ_pb, Δ_flip und φ neu berechnet. Damit wird geprüft, ob der Delta-Flip etwas beiträgt. (3) Zeitversatz: gleiche Einstiege verschoben auf den Schluss der 3. Kerze nach dem Bruch, identische Exits mit gleichem r. (4) Basislinie ohne Flip: gleicher Bruch mit k_Δ = 0 und ohne Bedingung an Δ_pb. Sie wird im Register geführt und zählt mit (siehe Budget) |
| **Forschungsbudget** | 2 × 2 × 2 × 3 × 2 = **48 Konfigurationen**. Die Basislinie ohne Flip läuft nur mit den 4 Strukturkombinationen (L_min × ρ_max), Exit E-Z15, BE-0. Diese 4 zählen im Budget mit: **52** gesamt |
| **Verwerfungskriterien** | §8.2 vollständig. Zusätzlich: Die gewählte Konfiguration muss ihre Basislinie ohne Flip (gleiches L_min, ρ_max, Exit) netto übertreffen, gestützt durch einen gepaarten Tages-Block-Bootstrap mit einseitig p < 0,10 auf DEV. Sonst trägt der Delta-Flip nichts bei: Der Delta-Flip gilt als widerlegt. RETEST wird als Preis-Setup geführt und nur dann weiter verfolgt, wenn es auch ohne Flip alle Kriterien erfüllt |

---

## 4. Modul PULSE ABSORB – vollständiges Nutzer-Setup mit Absorption

**Hypothese:** POI → Impuls → Pullback → **Absorption am Pullback-Extrem** → Delta-Flip → Triggerbruch. Die
Absorptionsbedingung verbessert die Fortsetzungsqualität gegenüber RETEST.

| Feld | Festlegung |
|---|---|
| **Exakte mathematische Bedingungen** | Wie RETEST mit festen Strukturparametern L_min = 3 und ρ_max = 0,75 (vorab festgelegt, keine Übernahme aus RETEST-Ergebnissen). Zusätzlich Absorption nach §1.5. **Raster:** N ∈ {50, 100} Aggressor-Ereignisse, q_abs ∈ {0,95; 0,975}, k_Δ ∈ {1,0; 1,5} |
| **Eintrittsbedingungen** | Signal am ersten Bruchtrade p_i ≥ Λ + τ, wenn bis **vor** diesem Trade eine Absorption in W festgestellt wurde und der Delta-Flip am Bruchtrade erfüllt ist. Ein Setup ergibt einen Anlauf |
| **Ungültigkeitsbedingungen** | Alle aus RETEST. Zusätzlich: W enthält weniger als N Ereignisse, dann `InsufficientData`. Ein neues Rohtief < S_pb − 2τ nach der Absorption: Die Absorption war nicht wirksam, das Setup verfällt |
| **Stop** | S_pb − τ |
| **Ziel** | E ∈ {E-Z15, E-Z25, E-T}, Time-Exit 60 min |
| **Break-even** | BE ∈ {BE-0, BE-1} |
| **Trailing** | nur im Profil E-T |
| **Risikomanagement** | §1.7 vollständig |
| **Negative Kontrolle** | (1) Zufallseinstieg wie oben, 200 Seeds. (2) Gemischte Vorzeichen (10-min-Blöcke): Die Absorption wird neu bestimmt. (3) **Gepaarte Kontrolle:** RETEST-Kandidaten mit L_min = 3, ρ_max = 0,75, gleichem k_Δ und Exit, aber **ohne** Absorption, und davon diejenigen, bei denen \|E_N\| im Mittelquantil (q40–q60) lag. Das ist die Basislinie aus G02. (4) Zeitgespiegelte Vorzeichenserie innerhalb des Tages |
| **Forschungsbudget** | 2 × 2 × 2 × 3 × 2 = **48 Konfigurationen** auf DEV |
| **Verwerfungskriterien** | §8.2 vollständig. Zusätzlich: Netto je Trade der gewählten Konfiguration minus Netto je Trade der gepaarten Kontrolle (3) > 0, gepaarter Tages-Block-Bootstrap einseitig p < 0,10 auf DEV. Sonst trägt die Absorption nichts bei: ABSORB ist **verworfen**, auch wenn das Netto positiv ist (dann liegt der Effekt in RETEST) |

---

## 5. Modul PULSE SWEEP – Liquiditäts-Sweep über ein Level mit Rückkehr

**Hypothese:** Ein aggressiver Durchstoß über ein bekanntes Extrem (P1/P2) mit großem Ausführungs-Cluster hat eine
temporäre Impact-Komponente (G07, Frino et al. 2007). Kehrt der Preis zurück und dreht das Delta, folgt eine Umkehr.

| Feld | Festlegung |
|---|---|
| **Exakte mathematische Bedingungen** | Level ℓ ∈ {P1, P2} (Extrema). Ein Level wird je Börsentag einmal verbraucht. **Short-Fall** (Long spiegelbildlich am Tief): (a) Ein Trade p_i > ℓ eröffnet das Sweep-Fenster bei t_0. (b) Überschießen: Peak P = max p seit t_0 ≥ ℓ + s·τ. (c) Großer Cluster: Seit t_0 gibt es ein Käufer-Aggressor-Ereignis mit Q_q(q_e, t) ≥ q_c oder k_e ≥ 3 Preisstufen. (d) Rückkehr: ein Trade p_j ≤ ℓ − τ mit t_j − t_0 ≤ W_ret. (e) Delta-Flip: Σ ε·q vom Trade am Peak bis einschließlich j < 0 und \|·\| ≥ 1,0·M_δ (fest). **Raster:** s ∈ {2, 4}, q_c ∈ {0,99; 0,999}, W_ret ∈ {2 min, 5 min} |
| **Eintrittsbedingungen** | Signal am Trade j, wenn (a)–(e) erfüllt sind, Richtung −1. Fill nach §1.8 |
| **Ungültigkeitsbedingungen** | W_ret abgelaufen ohne Rückkehr: Level verbraucht, kein Signal. Datenlücke > 60 s im Fenster. Level aus dem alten Kontrakt am Rolltag. Vor t_0 hat am selben Börsentag schon eine Kerze der Kette über ℓ geschlossen: Das Level gilt als akzeptiert, es gibt keinen Sweep. r außerhalb [r_min, r_max] |
| **Stop** | P + τ (über dem Sweep-Peak) |
| **Ziel** | E ∈ {E-Z15, E-Z25, E-T}, Time-Exit 60 min |
| **Break-even** | BE ∈ {BE-0, BE-1} |
| **Trailing** | nur im Profil E-T |
| **Risikomanagement** | §1.7 vollständig |
| **Negative Kontrolle** | (1) Zufallseinstieg, 200 Seeds. (2) Platzebo-Level: Alle Level um ±8τ verschoben, gleiche Regeln. (3) Cluster mittlerer Größe (Q_q in q40–q60) statt großer Cluster. Das ist die Basislinie aus G07. (4) Gemischte Vorzeichen für Bedingung (e) |
| **Forschungsbudget** | 2 × 2 × 2 × 3 × 2 = **48 Konfigurationen** auf DEV |
| **Verwerfungskriterien** | §8.2 vollständig. Zusätzlich: echtes Netto > Netto der Platzebo-Level (2) **und** > Netto der Mittel-Cluster (3), jeweils gepaart mit p < 0,10. Liefert (2) ≥ 80 % des Nettos, ist es kein Level-Effekt. Verworfen wird auch, wenn der Effekt auf DEV-Jahresblöcken nicht stabil ist (Lesmond 2024: Größenklassen-Signale brechen strukturell). Überschneidung: PULSE24 S4 (1m, Kaggle) war ohne Fluss und ohne Cluster-Bedingung und wurde verworfen. SWEEP ist **nur** mit nachweisbarem Zusatznutzen von (c) und (e) neu |

---

## 6. Modul PULSE FLOW – Überraschungsfluss (Falsifikationsmodul)

**Hypothese:** Nur der **nicht vorhersagbare** Teil des Aggressorflusses (Überraschung) bewegt den Preis. Extreme
Überraschung mit gleichgerichteter 4RxV-Kerze setzt sich kurzfristig fort.

**Literaturerwartung:** schwach bis null bei unserer Latenz (G03, G16). FLOW hat deshalb das kleinste Budget und gilt
ausdrücklich als Falsifikationstest.

| Feld | Festlegung |
|---|---|
| **Exakte mathematische Bedingungen** | **Vorzeichenmodell (kausal, rollierend):** logit P(ε_i = +1) = β_0 + Σ_{k=1..5} β_k·ε_{i−k} + β_6·mean(ε_{i−6..i−100}) + β_7·mean(ε_{i−101..i−1000}). Es wird auf den 60 vorherigen `COMPLETE`-Börsentagen geschätzt und monatlich neu geschätzt, nie mit Daten ≥ Schätzmonat. ε̂_i = 2·P̂ − 1. **Überraschungsfluss:** U_w(i) = Σ_{j: t_i − w < t_j ≤ t_i} q_j·(ε_j − ε̂_j). **Signal:** Q_U(d·U_w, t) ≥ q_s, d·(p_i − p_{Start des Fensters}) > 0, und die zuletzt geschlossene Kerze hat dir = d. **Raster:** w ∈ {60 s, 300 s}, q_s ∈ {0,975; 0,995}, h ∈ {5 min, 15 min} |
| **Eintrittsbedingungen** | Signal am ersten Trade, an dem alle Bedingungen erfüllt sind. Danach Sperre, bis Q_U wieder < 0,5 fällt (ein Ereignis, ein Einstieg). Fill nach §1.8 |
| **Ungültigkeitsbedingungen** | Weniger als 1.000 Vorgängertrades in der Session. Vorzeichenmodell nicht schätzbar (< 60 Tage Historie, z. B. Anfang 2019). Datenlücke > 60 s im Fenster w. r außerhalb [r_min, r_max] |
| **Stop** | Umkehrgrenze der offenen Kerze − τ (wie IMPULSE) |
| **Ziel** | kein festes Ziel. Primärer Exit ist der Time-Exit nach h |
| **Break-even** | keiner (BE-0 fest) |
| **Trailing** | keines |
| **Risikomanagement** | §1.7 vollständig |
| **Negative Kontrolle** | (1) Zufallseinstieg, 200 Seeds, gleiche Haltedauer h. (2) **Vorhergesagter statt überraschender Fluss:** gleiche Regel mit Σ q·ε̂ statt U_w. Laut Literatur muss das null ergeben. Ist dieser Teil positiv, wird die Pipeline auf Look-ahead geprüft. (3) Gemischte Vorzeichen (10-min-Blöcke) |
| **Forschungsbudget** | 2 × 2 × 2 = **8 Konfigurationen** auf DEV |
| **Verwerfungskriterien** | §8.2 vollständig. Zusätzlich: Ergibt G03 (§7.3), dass die Überraschung auch kontemporär keine Preiswirkung > 0,25 Tick je Standardabweichung hat, ist FLOW **vor** DEV gestoppt. Ist die Kontrolle (2) netto ≥ 0, wird FLOW bis zur Klärung ausgesetzt (Verdacht auf Pipelinefehler) |

---

## 7. Zusätzliche Mechanismen aus dem GENESIS-Masterauftrag (G01–G07)

Diese Tests sind **Mechanismus-Tests**, keine Strategien. Wo eine „handelbare Variante“ genannt ist, gilt für sie die
Risikoschicht §1.7 und das Kostenmodell §1.8. Grundlage sind die Prüfvorschläge im Literaturscan §4.1. Abweichend davon gilt
der Split aus §0.2.

**Reihenfolge:** G01 und G03 laufen **zuerst** auf DEV, vor jedem Modul.
- G01 sperrt Haltedauern für alle Module.
- G03 entscheidet über FLOW und über die Deutung jedes Delta-Merkmals.

### 7.1 G01 – Kosten-/Machbarkeitshülle (Gate)

| Feld | Festlegung |
|---|---|
| Exakte mathematische Bedingungen | Für h ∈ {10 s, 30 s, 1, 2, 5, 15, 60 min} je Segment: Verteilung von \|p(t+h) − p(t)\|/τ an zufälligen Trade-Zeitpunkten. Roll-Spread s_Roll = 2·√(−cov(Δp_t, Δp_{t−1})), sofern cov < 0. Stop-Slippage = Abstand Stopniveau ↔ erster Trade jenseits davon, gemessen an simulierten Stopniveaus. Omniszienter Gewinn je Trade: Richtung ex post bekannt, nur Market, volle Kosten |
| Eintrittsbedingungen | keine (Messung) |
| Ungültigkeitsbedingungen | Tage nicht `COMPLETE`, Rolltage |
| Stop / Ziel / Break-even / Trailing | nicht anwendbar (Messung). Für die Break-even-Trefferquote werden die Exitprofile E-Z15 und E-Z25 mit r ∈ {r_min, 20, 40} Ticks unterstellt |
| Risikomanagement | nicht anwendbar |
| Negative Kontrolle | zeitlich gemischte Renditen (Blockpermutation 10 min) |
| Forschungsbudget | 0 Strategie-Konfigurationen. Das Messraster wird im Register protokolliert |
| Verwerfungskriterien | Horizont h wird für alle Module **gesperrt**, wenn (a) die nötige Break-even-Trefferquote bei E-Z15 > 60 % liegt **oder** (b) der omnisziente Gewinn je Trade < 3·c_rt ist |

### 7.2 G02 – Absorption (Imbalance-Sättigung ohne Preisfortschritt)

| Feld | Festlegung |
|---|---|
| Exakte mathematische Bedingungen | E_N und R_N wie §1.5, aber ortsunabhängig über alle Ereignisse. Ereignis: \|E_N\| ≥ Quantil q97,5 (Ref(t)) und \|R_N\| ≤ 1. **Primär H2a (Umkehr):** Rendite der nächsten N Ereignisse hat das Vorzeichen −sign(E_N), mit N = 100. Sekundär N ∈ {50, 200}. **H2b (Ausbruch nach Ende der Absorption)** wird vorab registriert und getrennt gezählt |
| Eintrittsbedingungen | handelbare Variante: Einstieg −sign(E_N) am ersten Trade nach dem Ereignis |
| Ungültigkeitsbedingungen | weniger als N Ereignisse seit Sessionbeginn, Datenlücke > 60 s im Fenster |
| Stop | handelbare Variante: Extrem des Ereignisfensters ∓ 2τ |
| Ziel | Variante A: Time-Exit nach N Ereignissen. Variante B: E-Z15 |
| Break-even | BE-0 |
| Trailing | keines |
| Risikomanagement | §1.7 |
| Negative Kontrolle | Basislinie: Ereignisse mit \|R_N\| ≤ 1, aber \|E_N\| in q40–q60. Gemischte Vorzeichen (10-min-Blöcke). Zeitgespiegelte Serie |
| Forschungsbudget | 4 Tests (H2a mit N = 50/100/200, H2b mit N = 100) + 2 handelbare Varianten = **6** |
| Verwerfungskriterien | mittlere Vorwärtsrendite < 1 Tick **oder** das 95-%-KI der Trefferquote enthält die Break-even-Quote **oder** Vorzeichenwechsel zwischen den DEV-Blöcken 2021–2022 und 2023–06/2024. Ist G02 verworfen, darf ABSORB trotzdem laufen (andere Ortsbedingung), das Ergebnis wird aber als gemeinsam getestet verbucht |

### 7.3 G03 – CVD-Falsifikation (Überraschung gegen vorhersagbaren Fluss)

| Feld | Festlegung |
|---|---|
| Exakte mathematische Bedingungen | Vorzeichenmodell wie FLOW (§6). Fluss je Minute m zerlegt in F^pred_m = Σ q·ε̂ und F^surp_m = Σ q·(ε − ε̂). Regressionen der Vorwärtsrendite r_{m→m+h} (Ticks) auf beide Teile, h ∈ {30 s, 1 min, 5 min}, sowie kontemporär r_m auf F^surp_m. Standardfehler mit Tages-Clustern |
| Eintrittsbedingungen | keine (Test). Es gibt keine handelbare Variante, FLOW ist die handelbare Form |
| Ungültigkeitsbedingungen | Minuten mit weniger als 20 Trades, Tage nicht `COMPLETE` |
| Stop / Ziel / Break-even / Trailing | nicht anwendbar |
| Risikomanagement | nicht anwendbar |
| Negative Kontrolle | rohe CVD-Änderung je Minute als Basislinie; gemischte Vorzeichen |
| Forschungsbudget | 3 Tests (je h) = **3** |
| Verwerfungskriterien | **„CVD-/Delta-Momentum widerlegt“**, wenn die Steigung von F^pred auf die Vorwärtsrendite auf DEV nicht Holm-signifikant ist **oder** < 0,25 Tick je Standardabweichung beträgt. Folge: Kein Modul darf rohes CVD als Richtungssignal verwenden. Delta-Flip und Absorption bleiben zulässig, weil sie Fluss **gegen** Preis bzw. Fluss beim Bruch messen. Ihr Beitrag muss aber über die Kontrollen in §3/§4 belegt werden |

### 7.4 G04 – verzögerte Imbalance mit Kontrolle der aktuellen

| Feld | Festlegung |
|---|---|
| Exakte mathematische Bedingungen | OI_t = Σ ε·q im Intervall t, geteilt durch das Mittel von Σq im gleichen Bucket über 20 Tage. Intervall Δ ∈ {1 min, 5 min}. Regressionen: r_{t+1} ~ OI_t und r_t ~ OI_{t−1} + OI_t |
| Eintrittsbedingungen | handelbare Regel: am Intervallende Richtung sign(OI_t), wenn Q_\|OI\| ≥ 0,90 |
| Ungültigkeitsbedingungen | Intervall mit Datenlücke, Rolltag |
| Stop | Umkehrgrenze der offenen Kerze − τ |
| Ziel | Time-Exit 5 min |
| Break-even / Trailing | keine |
| Risikomanagement | §1.7 |
| Negative Kontrolle | OI über Tage gleicher Uhrzeit permutiert. Basislinie: AR(1) der Renditen |
| Forschungsbudget | 2 Intervalle × (Regression + Regel) = **4** |
| Verwerfungskriterien | OOS-R² ≤ 0 (rollierend auf DEV, Jahr für Jahr) **und** handelbare Regel netto ≤ 0. Erwartung: Null. G04 ist die Gegenprobe zu G02 |

### 7.5 G05 – Umkehr nach Extrem-Minuten, zerlegt nach Orderfluss

| Feld | Festlegung |
|---|---|
| Exakte mathematische Bedingungen | 1-min-Rendite r_m (Ticks, Trade-Preis) mit Q_r(r_m) ≤ 0,001 oder ≥ 0,999 je Bucket. Zerlegung: **Inventar-Fall**, wenn signiertes Volumen der Minute gleichgerichtet mit Q ≥ 0,90; sonst **Überreaktions-Fall**. Primär: Umkehr in der Folgeminute im Überreaktions-Fall |
| Eintrittsbedingungen | handelbare Variante: Gegenrichtung am ersten Trade der Folgeminute |
| Ungültigkeitsbedingungen | Minute enthält einen Sessionstart, eine Datenlücke oder ein gesperrtes Ereignisfenster (§1.6) |
| Stop | Extrem der Extrem-Minute ± 2τ |
| Ziel | Time-Exit 3 min (primär). Sekundäre Horizonte 1/5 min nur als Test |
| Break-even / Trailing | keine |
| Risikomanagement | §1.7 |
| Negative Kontrolle | Platzebo-Ereignisse bei q50-Bewegungen. Ereignisse aus gemischten Minuten. **Bounce-Kontrolle:** Wiederholung mit aggressor-impliziertem Mid nach G15. Verschwindet der Effekt dort, ist er ein Bounce-Artefakt |
| Forschungsbudget | 3 Horizonte + 1 handelbare Variante = **4** |
| Verwerfungskriterien | mittlere Umkehr < 2 Ticks + c_rt **oder** Effekt nur beim Trade-Preis, nicht beim Mid. Ergebnis zusätzlich in ALPHA L4-M14 eintragen |

### 7.6 G06 – Support/Resistance mit Gedächtnis

| Feld | Festlegung |
|---|---|
| Exakte mathematische Bedingungen | Lokale Extrema der Trade-Preisreihe auf Skalen σ ∈ {45, 60, 90, 180 s}. Ein Extremum ist bestätigt, wenn σ lang kein Trade jenseits davon liegt. Level ± τ. b_prev = Zahl früherer Abpraller am Level. Abprall = Umkehr ≥ 2 Ticks vor Durchbruch ≥ 2 Ticks. Größe: p(Abprall \| b_prev) |
| Eintrittsbedingungen | handelbare Variante: beim Berühren eines Levels mit b_prev ≥ 1 in Abprallrichtung |
| Ungültigkeitsbedingungen | Level älter als der laufende Börsentag, Rolltag, Datenlücke |
| Stop | 2 Ticks hinter dem Level |
| Ziel | 4 Ticks (Garzarelli-Testform). r liegt damit unter r_min, deshalb nur als Mechanismus-Test, **nicht** Lucid-tauglich |
| Break-even / Trailing | keine |
| Risikomanagement | §1.7 außer r_min (ausdrücklich ausgenommen, nur Test) |
| Negative Kontrolle | exakte Garzarelli-Kontrolle auf gemischten Renditen. Platzebo-Level um +k Ticks verschoben |
| Forschungsbudget | 4 Skalen + 1 handelbare Variante = **5** |
| Verwerfungskriterien | p(Abprall) − p_shuffle < 3 Prozentpunkte **oder** handelbare Variante netto ≤ 0. Ein positiver Befund wird nur als POI-Quelle (P5-Erweiterung) für einen **neuen** Registereintrag genutzt, nie nachträglich in laufende Module übernommen |

### 7.7 G07 – großer aggressiver Sweep: temporäre Komponente

| Feld | Festlegung |
|---|---|
| Exakte mathematische Bedingungen | Ausführungs-Cluster e mit Q_q(q_e) ≥ 0,999 oder k_e ≥ 2. Pfad der Rendite −1 … +10 min um das Cluster. Primär: Rendite von +1 bis +5 min gegen die Clusterrichtung. Temporärer Anteil = Rückgang ab der Spitze innerhalb von 5 min |
| Eintrittsbedingungen | handelbare Variante: Gegenrichtung 1 min nach dem Cluster |
| Ungültigkeitsbedingungen | Cluster in den ersten 10 Kerzen der Session, Datenlücke, gesperrtes Ereignisfenster |
| Stop | Clusterspitze + 2τ |
| Ziel | Time-Exit 5 min |
| Break-even / Trailing | keine |
| Risikomanagement | §1.7 |
| Negative Kontrolle | Zufallszeitpunkte mit gleicher realisierter Volatilität. Cluster mittlerer Größe (q40–q60) |
| Forschungsbudget | Primärtest + 2 Schwellen-Sensitivitäten (q99, q99,99) + 1 handelbare Variante = **4** |
| Verwerfungskriterien | temporärer Anteil < 1 Tick oder < c_rt. Vorzeichen oder Größe instabil über die DEV-Jahresblöcke. Fällt G07 durch, verliert SWEEP seine theoretische Begründung. SWEEP läuft trotzdem, das Ergebnis wird aber mit dem Hinweis „Mechanismus nicht belegt“ berichtet |

---

## 8. Forschungsprotokoll (für alle Module und Mechanismen)

### 8.1 Was eine getestete Konfiguration ist

- **Definition:** Eine Konfiguration ist ein eindeutiges Tupel aus Modul bzw. Mechanismus, Versionsstand der Regeln,
  Einstiegsparametern, Exitprofil, BE-Profil, Regimefilter und Kostenstufe „Basis“.
- **Konfig-ID** = Hash dieses Tupels.
- **Getestet ist eine Konfiguration**, sobald für sie auf irgendeinem Datenabschnitt eine PnL- oder Renditekennzahl
  berechnet wurde. Das gilt auch, wenn der Lauf abgebrochen, unvollständig, fehlerhaft oder nur „zur Diagnose“ war.
- **Nicht als neue Konfiguration** zählen die vorab festgelegten Robustheitsläufe derselben Konfiguration:
  - Kostenstress 2/3 Ticks, Latenz 2·λ, RF0-Sensitivität;
  - Kontrollen, Bootstrap, ohne beste Tage.
  Sie werden im Register unter derselben Konfig-ID protokolliert.
- **Reine Zählungen ohne Ergebnisbezug** zählen nicht, werden aber protokolliert. Beispiele: Signalanzahl je Segment,
  Ablehnungsgründe, Paritätsprüfungen.
- **Bugfix-Läufe:**
  - Gleiche Konfig-ID mit Versionssuffix. Beide Läufe bleiben im Register.
  - Nur zulässig, wenn der Fix keine Regel dieses Dokuments ändert und die Begründung vor dem neuen Lauf eingetragen ist.
  - Ändert ein Fix eine Regel, entsteht eine neue Konfiguration. Sie zählt gegen das Budget.

### 8.2 Verwerfungskriterien für alle Module (DEV, netto, Kostenstufe Basis)

Eine Konfiguration **besteht DEV** nur, wenn **alle** Punkte erfüllt sind:

1. **Stichprobe:** n ≥ 200 Trades auf DEV. Bei weniger Trades gilt sie als „nicht auswertbar“, zählt aber im Budget.
2. **Netto:** Netto > 0 bei Basiskosten **und** Netto > 0 bei 2 Ticks Stress-Slippage.
3. **Effektgröße:** Netto je Trade ≥ 0,10·r **und** ≥ 1 Tickwert. Profit Factor ≥ 1,10.
4. **Stabilität:**
   - Netto > 0 in mindestens 3 der 4 DEV-Blöcke (2021, 2022, 2023, 01–06/2024);
   - kein Block mit PF < 0,85;
   - Netto > 0 in mindestens 4 der 7 DEV-Halbjahre;
   - 2021 (ms-Zeitstempel) und 2022+ werden getrennt ausgewiesen.
5. **Drawdown:** maximaler Drawdown (geschlossene Trades, 1 MNQ) ≤ 20·r_median. Netto / MaxDD ≥ 1,0 über DEV.
6. **Konzentration:** Netto ohne die 5 besten Börsentage > 0.
7. **Negative Kontrolle:**
   - Netto > 95-%-Quantil der Zufallseinstiegs-Verteilung (200 Seeds);
   - modulspezifische Zusatzkontrollen aus §2–§6 bestanden.
8. **Mehrfachtests:** Deflated Sharpe Ratio (§8.5) ≥ 0,95 mit N = Zahl **aller** bis dahin im Register getesteten
   Konfigurationen.
9. **Lucid-Eignung:**
   - Anteil des Bruttogewinns aus Trades ≤ 5 s Haltedauer ≤ 30 % (Lucid-Grenze 50 %, mit Sicherheitsabstand);
   - Flat-Zeiten nie verletzt (Simulationsprüfung).

**Auswahl für VAL (vorab festgelegt):**
- Je Modul höchstens **eine** Konfiguration: die mit der höchsten DSR unter den DEV-Bestehern.
- Bei Gleichstand gilt der kleinere MaxDD, danach weniger Parameter abseits der ersten Rasterstufe.
- Besteht keine Konfiguration DEV, ist das Modul **verworfen**. VAL bleibt für dieses Modul versiegelt.

**Validierung 01.07.–31.12.2024** (unverändert, einmalig). Das Modul besteht VAL nur, wenn alle Punkte erfüllt sind:
- n ≥ 30;
- Netto > 0 bei Basis und ≥ 0 bei 2 Ticks;
- PF ≥ 1,05;
- Tages-Block-Bootstrap (B = 5.000, mittlere Blocklänge 5 Tage) einseitig p < 0,05, **Holm über alle Module, die VAL
  betreten**;
- Netto > 95-%-Quantil der Zufallskontrolle;
- MaxDD ≤ 1,5 × (DEV-MaxDD, auf die Länge von VAL skaliert, √-Zeit-Regel).

Es gibt keine Anpassung nach VAL. Das Ergebnis wird immer berichtet.

### 8.3 Reihenfolge der Datenöffnung

| Stufe | Bedingung | Inhalt |
|---|---|---|
| 0 | Register und dieses Dokument eingefroren, Daten-QA abgeschlossen, 4RxV-Builder mit R13 getestet, Kausalitätstest bestanden | G01, G03 auf DEV |
| 1 | Stufe 0 erledigt | G02, G04–G07 und alle Module auf DEV, innerhalb des Budgets |
| 2 | ≥ 1 Modul besteht DEV | VAL 07–12/2024, je Modul eine Konfiguration |
| 3 | Modul besteht VAL | 2019 (Liquidität) und 2020 (Krise), unverändert. **Verworfen**, wenn PF < 0,90 in 2019 oder 2020, wenn der MaxDD in 2020 > 2 × DEV-MaxDD pro Jahr beträgt, oder wenn der Tagesstopp in 2020 an > 15 % der Tage greift. Ein Lucid-MLL-Bruch wird berichtet |
| 4 | Modul besteht Stufe 3 | **2025 einmalig**, unverändert, Kennzeichnung „reserviert, nicht unberührt“. Holm über alle Module in Stufe 4. Ergebnis wird berichtet, egal wie es ausfällt. Danach ist 2025 für dieses Programm verbraucht |
| 5 | – | 2026-01-01 bis 11.12.: nur Vergleich mit P0/P1/PULSE R5, keine Auswahl |
| 6 | Freigabe durch Nutzer/Astra | Forward ab 14.12.2026 nur Shadow, ohne Orders |

Wird eine Stufe nicht bestanden, bleiben alle späteren Stufen für dieses Modul versiegelt. Es gibt **keine
Ergebnisoptimierung auf reservierten Daten** (2019, 2020, VAL, 2025, 2026, Forward).

### 8.4 Lucid-Stufe (nach VAL, vor 2025)

- **Simulation:** Für jedes Modul, das VAL besteht, wird die Lucid-Simulation mit den Tagesrenditen aus DEV+VAL gerechnet
  (Monte Carlo mit Tagesblöcken).
  - Varianten nach LUCID_RULES §3, strengste zuerst.
  - G10-Formel als unabhängige Gegenrechnung. Weichen Formel und Monte Carlo um > 1 Prozentpunkt ab, wird zuerst der
    Fehler gesucht.
- **Verwerfung als Lucid-Kandidat:** wenn der Erwartungswert je Evaluationskonto nach Gebühren ≤ dem einer
  Null-Edge-Strategie mit gleicher Trade-Frequenz ist (G10-Kontrolle).
- Ein Modul kann als Forschungsbefund gültig bleiben und trotzdem für Lucid ungeeignet sein. Beides wird getrennt berichtet.

### 8.5 Kontrolle von Mehrfachtests

- **Deflated Sharpe Ratio** (Bailey/López de Prado 2014):
  - Grundlage sind tägliche Nettorenditen.
  - Schiefe und Wölbung werden geschätzt.
  - N = alle im Register getesteten Konfigurationen dieses Programms (kumulativ, inklusive verworfener und nicht
    auswertbarer).
  - **Sensitivität:** N inklusive der dokumentierten Projekt-Vorbelastung (≥ 18.530 Konfigurationen früherer Programme auf
    anderen Daten). Sie wird berichtet, ist aber kein Kriterium.
- **White Reality Check / Hansen SPA:**
  - Über alle Konfigurationen eines Moduls und zusätzlich über alle Konfigurationen des Programms.
  - Stationärer Bootstrap mit Börsentag-Blöcken (mittlere Länge 5, B = 5.000).
  - Benchmark: Nullrendite netto.
  - Ein Modul gilt nur dann als DEV-Befund, wenn der SPA-p-Wert über **seine** Konfigurationen < 0,10 ist.
    Andernfalls ist die beste Konfiguration mit Zufall vereinbar und wird verworfen.
- **Holm:**
  - über die Primärtests der Mechanismen G02–G07 (eine Primärspezifikation je ID);
  - über die Module in VAL und in Stufe 4.
- **PBO (CSCV, 16 Teilblöcke)** je Modul auf DEV. Wird berichtet. Bei PBO > 0,5 wird das Modul verworfen.

### 8.6 Forschungsbudget (Obergrenze)

| Bereich | Konfigurationen auf DEV |
|---|---:|
| PULSE IMPULSE | 24 |
| PULSE RETEST (inkl. 4 Basislinien) | 52 |
| PULSE ABSORB | 48 |
| PULSE SWEEP | 48 |
| PULSE FLOW | 8 |
| G01 | 0 |
| G02 | 6 |
| G03 | 3 |
| G04 | 4 |
| G05 | 4 |
| G06 | 5 |
| G07 | 4 |
| **Summe geplant** | **206** |
| **Obergrenze gesamt** | **≤ 220** |

- Die Reserve von 14 Konfigurationen darf nur über einen datierten Nachtrag mit Freigabe durch Astra genutzt werden.
- Jede Reserve-Konfiguration zählt voll in N (DSR, SPA).
- Ist das Budget erschöpft, werden **keine** weiteren Konfigurationen gerechnet, auch nicht „zur Diagnose“.
- Keine umfangreiche Parameteroptimierung vor Abschluss von Download und Datenprüfung (Direktive 04 §5).

### 8.7 Pflichtprotokoll im Forschungsregister

Jede Konfiguration bekommt **einen** append-only Eintrag. Er wird vor dem Lauf angelegt und nach dem Lauf ergänzt:

- **Kennung:** Konfig-ID, Modul, Regelversion (Commit-Hash dieses Dokuments), Parametertupel.
- **Lauf:** Datenabschnitt (Split-Rolle, Datum von/bis), Daten-Snapshot (Katalog-Hash der TickDB, Liste der ausgeschlossenen
  Tage mit Grund), Kostenkonfiguration (Datei + Hash), Code-Commit, Seeds, Start- und Endzeit.
- **Ergebnisse:** n, Netto, PF, Netto/Trade in r und USD, MaxDD, Kennzahlen je Block und Segment, alle Kontrollen,
  DSR mit dem verwendeten N, SPA-p, Status.
- **Status-Werte:** `geplant` | `läuft` | `nicht auswertbar` | `verworfen` | `DEV bestanden` | `VAL bestanden` |
  `Stufe 3 bestanden` | `Final getestet` | `abgebrochen`.
- **Begründung bei Verwerfung:** Nummer des verletzten Kriteriums.
- **Ablage:**
  - Das Register liegt im GENESIS-Forschungsregister. Der Pfad wird beim Einfrieren festgelegt.
  - Ergebnisdateien liegen lokal in den Artefaktordnern.
  - **Keine Marktdaten im Repo.**

### 8.8 Reproduzierbarkeit und unabhängige Nachrechnung

- **Speicherschonend:** Alle Läufe verarbeiten tageweise, streamend und unter dem Research Resource Guard. Kein Laden
  ganzer Jahre.
- **Unabhängige Nachrechnung (Aufgabe I):**
  - Für jede Konfiguration, die DEV besteht, berechnet eine unabhängige Python-Implementierung Signale und Trades nach.
  - Umfang: Signale aller DEV-Tage, mindestens 20 zufällig gezogene Börsentage vollständig.
  - Signale und Fill-Preise müssen bitgleich sein. Jede Abweichung muss erklärt sein, bevor VAL geöffnet wird.
- **4RxV-Parität:** Ergebnisse gelten erst nach der Abnahme nach RANGEXV §8.4 als „ATAS-gleich“.

---

## 9. Grenzen dieser Spezifikation

- **Triggerlinie:** Die Definition (höchstes Rohhoch der Gegenkerzenfolge) ist eine Annahme aus POI_PULLBACK_V1. Sie ist
  nicht gegen Screenshots des Nutzers geprüft.
- **Absorption:** Sie ist hier nur „Aggression ohne Fortschritt“ aus Trades. Sichtbare Limit-Liquidität ist ohne Orderbuch
  nicht messbar.
- **Scale 4 ab Session-Anker** ist gegen ATAS unbewiesen. Ebenso unbewiesen sind Sommerzeit-Anker und Feiertags-Sessions
  (RANGEXV §9).
- **2019–2021:**
  - Rolltage vor 03/2023 stammen aus der CME-Regel (H19–Z22), ihr Abgleich mit den Preissprüngen steht noch aus;
  - ms-Zeitstempel bis Mitte 2022;
  - tägliche 16:15-Pause bis 06/2021.
  Das betrifft POI-Gültigkeit und Cluster-Definition.
- **Projektgeschichte:** Mehrere frühere Familien mit ähnlicher Idee wurden auf anderen Daten verworfen: PULSE24 S1–S6,
  POI-Pullback V1, Smart POI, Scalper. Die Basisrate erfolgreicher Intraday-Orderflow-Strategien ist laut Literatur niedrig.
  Ein negatives Ergebnis ist ein gültiges Ergebnis.

---

## Nachträge

(keine – Dokument noch nicht eingefroren)
