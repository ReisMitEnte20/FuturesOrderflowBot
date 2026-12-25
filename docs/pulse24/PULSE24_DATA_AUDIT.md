# PULSE 24 – Data Audit (Phase 3)

Stand 2026-12-21. Nur lesend, große Dateien streamend. Skript: `research/pulse24/data_audit.py`
(Ausgabe privat nach `F:\FOB-Alpha\pulse24\audit\data_audit.{json,md}`, nie ins Repo).
Forward-reservierte Daten (MNQ/NQ ab Handelstag 2026-12-14) wurden **nur über Metadaten/Dateigrößen** erfasst, nicht inhaltlich ausgewertet.

## Datenklassen (strikt getrennt)

| Klasse | Bedeutung | Forschungstage (vor 14.12.2026) | reserviert (ab 14.12.) |
|---|---|---:|---:|
| **A** | live Einzeltrades (FOB Tick-Recorder, OF-Live-Bridge) | **0** | 1 vollständiger Tag (18.12.), 1 laufender (21.12.) |
| **B** | historische echte Einzeltrades (ATAS-Replay Tick-Modus) | **1** (03.12.2026, PARTIAL 98 %) | – |
| **C** | echte 1m-Kerzen mit Footprint (Bid/Ask-Volumen je Preis und Minute; Intra-Minuten-Reihenfolge generiert) | 450 Sessions (London 228, NY 222; 448 nutzbar) – nur London 08–11 UTC und NY 09:30–12:00 ET | – |
| **D** | OHLC(V)-Minuten | NQ 1m 24h: 767 CME-Handelstage (734 mit ≥ 1.300 Minuten), 27.12.2022–11.12.2025 | – |
| **E** | generierte Ticks | NY 26.–30.10.2026 (4,75 Mio. generierte Ticks, 500-Tick-Bars) – **nie als Beweis** | – |

**Echte Ticktage für die Forschung: 1** (MNQZ6, 03.12.2026). Ein 24h-Orderflow-Backtest über viele Tage ist damit **nicht möglich**.

## Tabelle (MNQ und NQ getrennt)

| Datum | Kontrakt | Klasse | Beginn (UTC) | Ende (UTC) | echte Ticks | Aggressor | Bid/Ask | L2 | Lücken | Qualität | Forschung |
|---|---|---|---|---|---:|---|---|---|---|---|---|
| 2026-12-03 | MNQZ6 | B | 02.12. 23:00:00 | 03.12. 21:34:43 | 3.571.350 | 100 % (ATAS-Richtung) | nein (Spalten leer; Quelle „GeneratedBestPrices“) | nein | max. 4,3 s, 0 > 30 s; letzte 25 min fehlen | PARTIAL; 1.431.747 direkt aufeinanderfolgende identische (Zeit, Preis, Menge, Seite) – Teilausführungen oder Replay-Auflösung, ungeklärt | **ja** |
| 2026-12-18 | MNQH7 | A | 17.12. 23:00:00 | 18.12. 21:59:59 | 2.809.744 | 100 % | nein (nur Trades) | nein | 0; Abdeckung Asien/London/NY/Spät je 100 % | complete, 0 Duplikate | **nein (Forward)** |
| 2026-12-21 | MNQH7 | A | 20.12. 23:00:00 | (laufend) | 370.384 gemergt + 67 MB Teildateien | 100 % | nein | nein | – | laufend | **nein (Forward)** |
| 2026-12-21 | MNQH7 | A (Live-Bridge, prop-ready) | 04:29 / 05:51 | – | nicht geöffnet | ? | ? | ? | – | 2 Mitschnitte, 0,06 + 1,50 GB | **nein (Forward)** |
| 2026-01-02 … 2026-11-24 | MNQ Front (H6/M6/U6/Z6) | C | Sessionfenster | – | 0 | Bid/Ask-Volumen je Minute und Preis | nein | nein | NY: 11 Tage mit 1–6 fehlenden Minuten | 450 Sessions, 448 Footprint-Dateien; Entwicklung **und** Schlusshälfte verbraucht (N ≥ 18.530) | ja, aber vorbelastet |
| 2022-12-27 … 2025-12-11 | NQ Front, rückwärts additiv rolladjustiert | D | 26.12.2022 23:01 | 12.12.2025 01:52 | 0 | nein | nein | nein | Median 1.380 Minuten je Handelstag; 33 Tage < 1.300 (Feiertage, Ausfälle) | Kaggle (tgtanalytics), abgeschnitten am Tabellenlimit 1.048.575 Zeilen; ALPHA IV Phase 2 auditiert; für andere Hypothesen genutzt | **ja (Hauptpfad 24h)** |

Verteilung der echten Trades am 03.12.2026 nach CME-Segment (CT): Asien 740.531 · London/EU 487.885 · US-Premarket 188.149 · NY-RTH 2.120.159 · Post-Close 34.626.

## Weitere Bestände (geprüft, nicht nutzbar oder nicht relevant)

- `F:\ATAS_Data\ATAS_Data Collection(ALL)`: Jahreslauf 24h 2026 (Collector, 15.12.) mit 0 Trades abgebrochen (Probe rc=8). 36 Aufnahmen vom 15.12. enthalten nur `meta.json`.
- `F:\ATAS_Data\ATAS_Data Collection(London)\Recordings`: 458 Rohaufnahmen der 448 Sessions (Klasse C/E, generierte Intra-Minuten-Reihenfolge).
- `F:\ATAS_Data\Collections`: NY 26.–28.10. (Klasse E).
- NQ-Kurzreihen (yfinance 1m/5m/1h) und MNQ=F 1h ab 07/2024: Yahoo-Endloskontrakt mit uneinheitlichen Rolls, Feiertage fehlen (ALPHA IV DQ). Für PULSE 24 nicht genutzt, weil Pfad D (Kaggle) 24h-1m mit besserer DQ liefert.
- MES-Ticks Sierra (`A:\Projects\MARKET DATA\MESM26-CME.scid`, 12/2025–06/2026): anderes Instrument, nicht kopiert, nicht genutzt.
- Recorder-Feed-Tiefe laut `recorder-status.json`: 168 h. Historische MNQ-Ticks vor dem 14.12. sind über den Live-Feed nicht mehr beziehbar. Ein ATAS-Replay-Jahreslauf (Data Engine V2) ist konfiguriert, aber nicht gelaufen.

## Kostenlose legale Quellen (nur geprüft, nichts bezogen)

| Quelle | Inhalt | Ergebnis |
|---|---|---|
| ATAS-Replay (eigene Lizenz) | echte Einzeltrades je Tag, ca. 16 min/Tag bei 100× | **beste Option**: rund 1 Woche für 1 Jahr, braucht ATAS-Zeitfenster außerhalb des Live-Betriebs → Nutzerentscheidung |
| FOB Tick-Recorder (live) | Klasse A ab 14.12. | läuft; wird zur Forward-Validierung, nicht zur Entwicklung |
| Yahoo/yfinance, Kaggle | OHLCV | genutzt (D) |
| Databento, Polygon, CME DataMine | Ticks/L1/L2 | kostenpflichtig → nicht genutzt |

## Folgen für PULSE 24

1. Hauptforschung auf **Klasse D (NQ 1m 24h)**: nur Preis-/Volumen-Familien (S1, S2, S4, S5, S6).
2. Orderflow-Familie S3 und alle Aggressor-Merkmale: **nicht testbar**, nur Funktionsprüfung am 03.12. und Shadow auf Live-Daten.
3. Klasse-C-Sessions bleiben P0/P1 vorbehalten (vorbelastet). Für PULSE 24 werden sie in Tranche 1 nicht für Entscheidungen genutzt.
4. Forward-Tage (A) ab 14.12. nur für Funktionsprüfungen, klar gekennzeichnet.
