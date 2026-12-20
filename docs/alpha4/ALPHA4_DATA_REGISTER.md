# ALPHA IV: Daten-Register

> **Nachtrag Phase 2 (20.12.2026):** Kaggle-NQ 1m (2022-12-26 bis 2025-12-11) ist auditiert: echte CME-Front-Month-Daten, rückwärts additiv rolladjustiert (Abstand zu Yahoo am Ende ca. 256 Punkte), Label = Bar-Ende, abgeschnitten am Tabellenlimit. Keine Duplikate oder OHLC-Fehler. Gegen Yahoo 1h stimmt der Schlusskurs in 84 % der Fälle auf 1 Tick genau. Nicht nutzbar für POC, Profil oder Footprint. Details in `ALPHA4_PHASE2_RESULTS.md` §3, Testbarkeit in `ALPHA4_TESTABILITY_MATRIX.md`.

Maschinenlesbar: `research/alpha4/data/registry.json`. Dort stehen je Datensatz id, Klasse, Pfad relativ zu
`F:/FOB-Alpha/alpha4`, Zeitraum, Zeilen, SHA256, DQ-Status, DQ-Befunde, `reserved_from` und die known_at-Regel.
DQ-Berichte je Datensatz liegen unter `F:\FOB-Alpha\alpha4\data\dq\<id>.json`, die Übersicht in `dq\summary.csv|md`.
Neu erzeugen mit `python run_dq.py`, danach `python make_register_table.py`.
Tests: `pytest research/alpha4/data/test_dq.py`.

**Reserviert ab Handelstag 2026-12-14** (Forward/OOS). Die Loader schließen diese Zeilen standardmäßig aus.
Betroffen sind die yfinance-Bars vom 14. und 15.12., die Cboe-/FRED-Werte vom 14.12. und die Event-Termine ab 14.12.

## Lade-API (`research/alpha4/data/loaders.py`)

```python
from loaders import load_daily, load_intraday, load_fred, load_events, as_of
nq  = load_daily("NQ=F")                    # Index = Schluss in UTC, Spalten date, ts_et, known_at_utc
mnq = load_intraday("MNQ=F", "1h")          # UTC-Bar-Start, known_at_utc = Bar-Ende
nq1 = load_intraday("NQ", "1m", source="kaggle")   # Klasse C, mit Herkunftsvorbehalt
vix = load_daily("VIX", source="cboe")
cpi = load_fred("CPIAUCSL", first_release=True)    # point-in-time-Erstwerte (ALFRED)
fomc = load_events("fomc")                  # Index = Veröffentlichung (UTC), Spalten date, time_et, time_source
x = as_of(nq, "2024-03-20 18:00Z")          # nur bis dahin bekannte Zeilen
nq.attrs["class"], nq.attrs["reserved_rows_excluded"]
```

## Wichtigste DQ-Befunde (Lauf 16.12.2026, 97 Datensätze)

Status gesamt: OK 17, WARN 75, FAIL 5. Alle FAILs kommen aus `ohlc_consistency` in Tagesdaten, also Bars mit
High < max(Open, Close) oder Low > min(Open, Close):
NQ=F 24 Bars (2000–2011), ES=F 10 (2002–2011), ZN=F 20 (2000–2025), ZB=F 10 (2000–2024), Cboe-VIX (v. a. 1992).
Fast alle WARNs sind erwartbare Strukturmerkmale (Vintage, Survivorship, Feiertage). Die echten Datenfehler stehen unten.

1. **Rolls (Yahoo-Endloskontrakte, unadjustiert).** Bei MNQ=F 1h gibt es 2024-09 bis 2025-12 je Quartal genau einen
   Bar-zu-Bar-Sprung von **1,0–1,4 %** in der Verfallswoche (Di–Do vor dem 3. Freitag, z. B. 17.09.2024 12:00 UTC,
   17.12.2024 18:00 UTC), meist mitten in der Session. Bei NQ=F 1h ist das nur 2025-09-16 und 2025-12-16 (je ca. 1 %)
   klar sichtbar. Ab 2026-03 zeigt keine der beiden Reihen einen Sprung über 0,35 %.
   Die Rollmechanik bei Yahoo ist also uneinheitlich und undokumentiert. Auf Tagesbasis (Residuum NQ=F minus ^NDX)
   sind die Rolls nicht von Rauschen zu trennen: 36 von 271 Ausreißern liegen nahe Rollterminen, 17 % aller Tage tun das.
   Folge: Renditen über Rolltage nicht verwenden oder selbst adjustieren.
2. **Fehlerhafte Yahoo-Bar:** 2026-10-30 19:00 UTC haben NQ=F/MNQ=F einen Open/High von 29 562 statt ca. 28 270
   (+4,6 %), ES=F +2,5 %, in allen Intraday-Intervallen; die 18:55-Bar fehlt. QQQ ist normal.
   Weitere Einzelspitzen: 2026-11-23 04:15 UTC (NQ/ES/MNQ), 2026-12-09 21:40 UTC (NQ/ES 1m).
   Dazu kommt `price_spikes` in den Kaggle-Daten: 24 Bars, meist 13:30 UTC = 08:30 ET, also Makro-Releases und damit
   vermutlich echt.
3. **Feiertage:** Yahoo-Tagesdaten haben für 142 verkürzte CME-Sessions an US-Feiertagen keine eigene Bar
   (`cme_holiday_sessions_absent`). Intraday 1h fehlen diese Tage ganz oder großteils (z. B. Labor Day 2026: 100 %,
   Thanksgiving-Freitag: 79 %). Kaggle-NQ hat Bars am Karfreitag 2023-04-07 (CME handelte wegen NFP verkürzt); der
   CMES-Kalender kennt das nicht. Echte Fehltage in NQ=F 1d: nur 2016-10-10 und 2016-11-11.
4. **Fehlende Minuten:** NQ=F 1m fehlt zu 7,1 %. Davon entfallen ca. 1 700 Minuten auf Thanksgiving und den Freitag
   danach, sonst sind es ca. 10 Minuten je Tag. Kaggle NQ 1m fehlt zu 0,17 % (nach Verschiebung auf Bar-Start).
5. **Zeitzonen/DST:** Kassa-Intraday (QQQ, SPY 1m–30m) beginnt in ET an allen Tagen um 09:30, im Sommer wie im
   Winter. Die Zeitzonen sind also korrekt. Kaggle (naive ET) hat 0 mehrdeutige Zeiten, weil die Umstellung sonntags
   02:00 bei geschlossener Börse liegt. Zu US/EU-Übergangswochen (London–NY 4 h) siehe `dst_divergence` in den
   Berichten, z. B. 2026-03-08 bis 03-29 und 2026-10-25 bis 11-01. Die v1-Fenster „London 08–11 UTC" sind fest in UTC.
6. **Tickgröße:** NQ=F 1d (0,28 % der Preise) und MNQ=F 1d (0,39 %) liegen nicht auf dem 0,25-Raster; das sind
   Yahoo-Rundungs- bzw. Settlement-Werte. 1h: NQ=F 2 Werte. Kaggle, v1-Kerzen und TickDB liegen zu 100 % auf dem Raster.
7. **Volumen:** Das Tagesvolumen am 14.12.2026 ist identisch mit dem vom 11.12. (NQ=F 747 288, ebenso bei MNQ/ES):
   Die jüngsten Yahoo-Volumina sind vorläufig bzw. kopiert. Weitere identische Paare gibt es z. B. an Thanksgiving 2023.
   Die letzte Tagesbar (15.12.) war beim Abruf noch nicht geschlossen; sie ist ohnehin reserviert.
8. **ETF/Komponenten:** Bei AAPL, AMZN, META, MSFT, NFLX und NVDA gibt es Tagessprünge über 25 % ohne Split-Eintrag,
   meist echte Kursereignisse (z. B. AAPL 29.09.2000). Adj Close ist rückwirkend neu berechnet und daher nicht point-in-time.
   Für alle Top-10-Komponenten gilt die Survivorship-Warnung.
9. **Makro:** Alle 24 fredgraph-Serien sind der aktuelle Vintage, also revidiert und nicht point-in-time.
   ALFRED-Erstwerte gibt es für PAYEMS (323 Releases, 3 reine Revisionen) und CPIAUCSL (323 Releases, 19 reine
   Revisionen), jeweils 2000 bis 2026.
10. **Events:** FOMC hat 241 Statements von 1997-03-25 bis 2026-12-09, davon 223 regulär und 18 außerplanmäßig/sonstige
    (u. a. Liquiditätsmitteilungen 2007/08 und die Strategie-Erklärung 22.08.2025).
    Uhrzeit **von der Statement-Seite: 96**; regelbasiert **unverifiziert: 136** (vor 2013 14:15, ab 2013 14:00);
    **unbekannt: 9** (außerplanmäßig, known_at = 23:59 ET).
    Vermutete Ausnahme (aus Vorwissen, **nicht per Abruf verifiziert**): An den Pressekonferenz-Terminen 2011–2012
    (Apr/Jun/Nov 2011, Jan/Apr/Jun/Sep/Dez 2012) kam das Statement wohl um 12:30 ET. In der Tabelle steht dort 14:15
    (`rule_pre2013_unverified`); vor Intraday-Nutzung prüfen.
    CPI: 323 Termine 2000-01-14 bis 2026-12-10; NFP: 323 Termine 2000-01-07 bis 2026-12-04 (311 an Freitagen).
    Uhrzeit 08:30 ET ist BLS-Standard und nicht je Termin verifiziert (bls.gov 403).
11. **Lokal:** TickDB 03.12.: 3 571 350 Trades, Seiten Buy/Sell vollständig, max. Lücke 4,3 s, 1 465 492 Trades mit
    gleichem (Zeit, Preis, Menge, Seite). Das kann echte Teilausführung oder ein Artefakt der Replay-Zeitauflösung sein,
    ungeklärt. v1-NY: 11 Tage mit 1–6 fehlenden Fensterminuten.

## Zusätzlich nutzbare Historie je Klasse (ehrlich)

| Klasse | vorher (lokal) | neu frei verfügbar | Grenzen |
|---|---|---|---|
| A MNQ-Trades | 1 Tag PARTIAL (03.12.2026) | **0** | keine freie Quelle; Databento/Polygon brauchen Key bzw. Kosten |
| B MNQ-Kerzen | 2026, ca. 231 Tage, nur Sessionfenster | MNQ=F **1d ab 05/2019 (ca. 7,6 J)**, **1h ab 25.07.2024 (ca. 2,4 J)**, 5–30m ab 06.10.2026, 1m ca. 29 Tage | Yahoo-Endloskontrakt, Rolls uneinheitlich, Feiertage fehlen |
| C NQ | – | NQ=F **1d ab 18.09.2000 (ca. 26 J)**, 1h ab 25.07.2024; **Kaggle NQ 1m 26.12.2022–11.12.2025 (ca. 3 J, inkl. Overnight)** | Kaggle: Herkunft undokumentiert, Rollmethode unklar |
| D Proxy | – | ^NDX 1d ab 1985, QQQ ab 1999, ES=F ab 2000, SPY ab 1993; Kassa 1h ab 19.01.2024; lokal MES-Ticks 12/2025–06/2026 (.scid, nicht kopiert) | kein MNQ-Backtest |
| E Makro | – | VIX ab 1990, FRED-Serien teils ab 1954; FOMC ab 1997; CPI/NFP-Termine und Erstwerte ab 2000 | keine Konsensschätzungen, keine Optionsdaten |

## Lokale Bestände ohne DQ-Lauf

- `A:\Projects\MARKET DATA\MESM26-CME.scid`: 2,16 GB, 53 926 894 Records, 2025-12-28 23:00 bis 2026-06-18 13:30 (Sierra-Chart-Ticks MES Jun26). Nur Header und erster/letzter Record gelesen, nicht kopiert.
- `F:\Sierrachart\Data`: 12 leere Dateien (nur Header).
- `F:\FOB-Alpha\data\v1\footprint1m`: 448 Dateien (30 MB), nicht geprüft.

## Datensätze (aus registry.json)

| id | Kl. | Pfad (rel. Research-Root) | Von | Bis | Zeilen | SHA256 (12) | DQ | Befunde |
|---|---|---|---|---|---|---|---|---|
| local_atas_tickdb_MNQZ6_2026-12-03 | A | `../../ATAS_Data/TickDB/MNQ/MNQZ6/2026/2026-12-03.parquet` | 2026-12-02 | 2026-12-03 | 3571350 | 0a6b4a95b863 | WARN | duplicate_trades, bbo, coverage |
| local_v1_MNQ_1m_London | B | `../data/v1/candles/MNQ_1m_London.csv` | 2026-01-02 | 2026-11-24 | 41040 | cefd3890697b | WARN | repeated_volume, generated_ticks |
| local_v1_MNQ_1m_NewYork | B | `../data/v1/candles/MNQ_1m_NewYork.csv` | 2026-01-02 | 2026-11-18 | 32976 | 79f5f4063188 | WARN | repeated_volume, window_minutes_vs_expected, generated_ticks |
| yf_MNQ_F_15m | B | `data/free/yfinance/15m/MNQ_F.parquet` | 2026-10-06 | 2026-12-15 | 4519 | c1327814a422 | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_MNQ_F_1d | B | `data/free/yfinance/1d/MNQ_F.parquet` | 2019-05-03 | 2026-12-15 | 1919 | 7116bc0d3210 | WARN | repeated_volume, tick_grid, bars_on_non_sessions, roll_jumps |
| yf_MNQ_F_1h | B | `data/free/yfinance/1h/MNQ_F.parquet` | 2024-07-25 | 2026-12-15 | 13767 | 5ccfa8020930 | WARN | price_spikes, tick_grid, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_MNQ_F_1m | B | `data/free/yfinance/1m/MNQ_F.parquet` | 2026-11-16 | 2026-12-15 | 26558 | 175428c205b2 | WARN | price_spikes, missing_bars |
| yf_MNQ_F_30m | B | `data/free/yfinance/30m/MNQ_F.parquet` | 2026-10-06 | 2026-12-15 | 2261 | 4bcb3ec980f1 | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_MNQ_F_5m | B | `data/free/yfinance/5m/MNQ_F.parquet` | 2026-10-06 | 2026-12-15 | 13485 | 4c59e48bc261 | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| kaggle_tgtanalytics_NQ_1m | C | `data/free/kaggle/tgtanalytics_nq_1m/NQ_1m_2022_2025.parquet` | 2022-12-26 | 2025-12-12 | 1048575 | 62e297f2e62a | WARN | price_spikes, bars_outside_session |
| yf_NQ_F_15m | C | `data/free/yfinance/15m/NQ_F.parquet` | 2026-10-06 | 2026-12-15 | 4521 | 424d6da6fd58 | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_NQ_F_1d | C | `data/free/yfinance/1d/NQ_F.parquet` | 2000-09-18 | 2026-12-15 | 6626 | d0b542119531 | FAIL | ohlc_consistency, repeated_volume, tick_grid, missing_trading_days, bars_on_non_sessions, roll_jumps |
| yf_NQ_F_1h | C | `data/free/yfinance/1h/NQ_F.parquet` | 2024-07-25 | 2026-12-15 | 13740 | 0edc6a56183f | WARN | price_spikes, tick_grid, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_NQ_F_1m | C | `data/free/yfinance/1m/NQ_F.parquet` | 2026-11-16 | 2026-12-15 | 26560 | 125eec81cbb6 | WARN | price_spikes, missing_bars, bars_in_cme_maintenance_17et |
| yf_NQ_F_30m | C | `data/free/yfinance/30m/NQ_F.parquet` | 2026-10-06 | 2026-12-15 | 2263 | 9b2e8375f18a | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_NQ_F_5m | C | `data/free/yfinance/5m/NQ_F.parquet` | 2026-10-06 | 2026-12-15 | 13487 | 31aba3d64009 | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_AAPL_1d | D | `data/free/yfinance/1d/AAPL.parquet` | 1980-12-12 | 2026-12-15 | 11595 | 0266b397d307 | WARN | unexplained_jumps_25pct, survivorship |
| yf_AMZN_1d | D | `data/free/yfinance/1d/AMZN.parquet` | 1997-05-15 | 2026-12-15 | 7443 | adf77fa092c7 | WARN | unexplained_jumps_25pct, survivorship |
| yf_AVGO_1d | D | `data/free/yfinance/1d/AVGO.parquet` | 2009-08-06 | 2026-12-15 | 4367 | 009df3b0c376 | WARN | survivorship |
| yf_COST_1d | D | `data/free/yfinance/1d/COST.parquet` | 1986-07-09 | 2026-12-15 | 10188 | 511b7ab6e263 | WARN | survivorship |
| yf_ES_F_15m | D | `data/free/yfinance/15m/ES_F.parquet` | 2026-10-06 | 2026-12-15 | 4522 | f0755ce00881 | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_ES_F_1d | D | `data/free/yfinance/1d/ES_F.parquet` | 2000-09-18 | 2026-12-15 | 6626 | c242de1e4293 | FAIL | ohlc_consistency, repeated_volume, tick_grid, missing_trading_days, bars_on_non_sessions, roll_jumps |
| yf_ES_F_1h | D | `data/free/yfinance/1h/ES_F.parquet` | 2024-07-25 | 2026-12-15 | 13741 | 3ccc590bed0b | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_ES_F_1m | D | `data/free/yfinance/1m/ES_F.parquet` | 2026-11-16 | 2026-12-15 | 26560 | 4253d1cb4274 | WARN | price_spikes, missing_bars, bars_in_cme_maintenance_17et |
| yf_ES_F_30m | D | `data/free/yfinance/30m/ES_F.parquet` | 2026-10-06 | 2026-12-15 | 2264 | 8f53fc9085ea | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_ES_F_5m | D | `data/free/yfinance/5m/ES_F.parquet` | 2026-10-06 | 2026-12-15 | 13488 | 23263099c5d6 | WARN | price_spikes, missing_bars, bars_outside_session, bars_in_cme_maintenance_17et |
| yf_GOOGL_1d | D | `data/free/yfinance/1d/GOOGL.parquet` | 2004-08-19 | 2026-12-15 | 5617 | fd98e64d476f | WARN | repeated_volume, survivorship |
| yf_IDX_GSPC_1d | D | `data/free/yfinance/1d/IDX_GSPC.parquet` | 1928-01-09 | 2026-12-15 | 24852 | ee55ee0cbd97 | WARN | repeated_volume |
| yf_IDX_NDX_1d | D | `data/free/yfinance/1d/IDX_NDX.parquet` | 1985-10-01 | 2026-12-15 | 10382 | 64cba3bead40 | WARN | repeated_volume |
| yf_IDX_RUT_1d | D | `data/free/yfinance/1d/IDX_RUT.parquet` | 1987-09-10 | 2026-12-15 | 9891 | bd9e0358fd4b | WARN | repeated_volume |
| yf_IWM_1d | D | `data/free/yfinance/1d/IWM.parquet` | 2000-05-26 | 2026-12-15 | 6678 | d7748c9d62ad | OK |  |
| yf_MES_F_1d | D | `data/free/yfinance/1d/MES_F.parquet` | 2019-05-03 | 2026-12-15 | 1919 | 577d211007ab | WARN | repeated_volume, tick_grid, bars_on_non_sessions, roll_jumps |
| yf_META_1d | D | `data/free/yfinance/1d/META.parquet` | 2012-05-18 | 2026-12-15 | 3665 | 902ee20fddcc | WARN | unexplained_jumps_25pct, survivorship |
| yf_MSFT_1d | D | `data/free/yfinance/1d/MSFT.parquet` | 1986-03-13 | 2026-12-15 | 10269 | a9c5e84bfab9 | WARN | unexplained_jumps_25pct, survivorship |
| yf_NFLX_1d | D | `data/free/yfinance/1d/NFLX.parquet` | 2002-05-23 | 2026-12-15 | 6181 | c87db9b879a7 | WARN | unexplained_jumps_25pct, survivorship |
| yf_NVDA_1d | D | `data/free/yfinance/1d/NVDA.parquet` | 1999-01-22 | 2026-12-15 | 7018 | 6d3c1fadb2df | WARN | unexplained_jumps_25pct, survivorship |
| yf_QQQ_15m | D | `data/free/yfinance/15m/QQQ.parquet` | 2026-09-22 | 2026-12-15 | 1542 | a63532eb87d1 | OK |  |
| yf_QQQ_1d | D | `data/free/yfinance/1d/QQQ.parquet` | 1999-03-10 | 2026-12-15 | 6986 | 97b5b31676e8 | OK |  |
| yf_QQQ_1h | D | `data/free/yfinance/1h/QQQ.parquet` | 2024-01-19 | 2026-12-15 | 5081 | 57086f0229f7 | OK |  |
| yf_QQQ_1m | D | `data/free/yfinance/1m/QQQ.parquet` | 2026-11-17 | 2026-12-15 | 7620 | eb5e813bfac8 | WARN | price_spikes |
| yf_QQQ_30m | D | `data/free/yfinance/30m/QQQ.parquet` | 2026-09-22 | 2026-12-15 | 772 | 740633e337a7 | OK |  |
| yf_QQQ_5m | D | `data/free/yfinance/5m/QQQ.parquet` | 2026-09-22 | 2026-12-15 | 4625 | fbf8e1844c50 | OK |  |
| yf_SMH_1d | D | `data/free/yfinance/1d/SMH.parquet` | 2000-06-05 | 2026-12-15 | 6673 | 3ba84eeb125b | OK |  |
| yf_SOXX_1d | D | `data/free/yfinance/1d/SOXX.parquet` | 2001-07-13 | 2026-12-15 | 6394 | 9f170c82a770 | WARN | price_spikes, repeated_volume |
| yf_SPY_15m | D | `data/free/yfinance/15m/SPY.parquet` | 2026-09-22 | 2026-12-15 | 1542 | 560b32440728 | OK |  |
| yf_SPY_1d | D | `data/free/yfinance/1d/SPY.parquet` | 1993-01-29 | 2026-12-15 | 8528 | 3ab3c8f90293 | OK |  |
| yf_SPY_1h | D | `data/free/yfinance/1h/SPY.parquet` | 2024-01-19 | 2026-12-15 | 5081 | 2e152ca6bb71 | OK |  |
| yf_SPY_1m | D | `data/free/yfinance/1m/SPY.parquet` | 2026-11-17 | 2026-12-15 | 7606 | 8dced425c1e9 | WARN | price_spikes |
| yf_SPY_30m | D | `data/free/yfinance/30m/SPY.parquet` | 2026-09-22 | 2026-12-15 | 771 | 59f7f42095ab | OK |  |
| yf_SPY_5m | D | `data/free/yfinance/5m/SPY.parquet` | 2026-09-22 | 2026-12-15 | 4623 | 20c5ed0df073 | OK |  |
| yf_TSLA_1d | D | `data/free/yfinance/1d/TSLA.parquet` | 2010-06-29 | 2026-12-15 | 4142 | f06f1f1b732b | WARN | survivorship |
| yf_XLK_1d | D | `data/free/yfinance/1d/XLK.parquet` | 1998-12-22 | 2026-12-15 | 7038 | 711694fe336a | OK |  |
| alfred_CPIAUCSL_first_release | E | `data/free/alfred/CPIAUCSL_first_release.parquet` | 2000-01-14 | 2026-12-10 | 342 | eaa2abc2c327 | OK |  |
| alfred_PAYEMS_first_release | E | `data/free/alfred/PAYEMS_first_release.parquet` | 2000-01-07 | 2026-12-04 | 326 | e6851a7bbbc4 | OK |  |
| cboe_VIX | E | `data/free/cboe/VIX.parquet` | 1990-01-02 | 2026-12-14 | 9337 | 9efb51f8bb5f | FAIL | ohlc_consistency, price_spikes, missing_trading_days, bars_on_non_sessions |
| cboe_VIX3M | E | `data/free/cboe/VIX3M.parquet` | 2009-09-18 | 2026-12-14 | 4336 | a5e5e92fc592 | OK |  |
| cboe_VIX9D | E | `data/free/cboe/VIX9D.parquet` | 2011-01-04 | 2026-12-14 | 4010 | 09ebcb6ef5c1 | OK |  |
| cboe_VVIX | E | `data/free/cboe/VVIX.parquet` | 2006-03-06 | 2026-12-14 | 5167 | a7ed443767e5 | WARN | missing_trading_days |
| cboe_VXN | E | `data/free/cboe/VXN.parquet` | 2009-09-14 | 2026-12-14 | 4342 | 3e2aa5ce98f1 | WARN | bars_on_non_sessions |
| events_cpi | E | `data/free/events/cpi.parquet` | 2000-01-14 | 2026-12-10 | 323 | 1baefd302dd6 | WARN | event_time_verification |
| events_fomc | E | `data/free/events/fomc.parquet` | 1997-03-25 | 2026-12-09 | 241 | e58aa3f673f2 | WARN | event_time_verification |
| events_nfp | E | `data/free/events/nfp.parquet` | 2000-01-07 | 2026-12-04 | 323 | c1554d2a4dc8 | WARN | event_time_verification |
| fred_CCSA | E | `data/free/fred/CCSA.parquet` | 1967-01-07 | 2026-11-28 | 3126 | 49b0a62d54d9 | WARN | vintage |
| fred_CPIAUCSL | E | `data/free/fred/CPIAUCSL.parquet` | 1947-01-01 | 2026-11-01 | 959 | 7c5949f72b14 | WARN | vintage |
| fred_DCOILWTICO | E | `data/free/fred/DCOILWTICO.parquet` | 1986-01-02 | 2026-12-08 | 10679 | 49ba33414d8c | WARN | vintage |
| fred_DFF | E | `data/free/fred/DFF.parquet` | 1954-07-01 | 2026-12-14 | 26465 | e41b88685729 | WARN | vintage |
| fred_DGS10 | E | `data/free/fred/DGS10.parquet` | 1962-01-02 | 2026-12-14 | 16945 | 1ec2ab6b814d | WARN | vintage |
| fred_DGS2 | E | `data/free/fred/DGS2.parquet` | 1976-06-01 | 2026-12-14 | 13185 | 7780d0b8f5c7 | WARN | vintage |
| fred_DGS3MO | E | `data/free/fred/DGS3MO.parquet` | 1981-09-01 | 2026-12-14 | 11815 | 6ce27a9969b3 | WARN | vintage |
| fred_DTWEXBGS | E | `data/free/fred/DTWEXBGS.parquet` | 2006-01-02 | 2026-12-11 | 5465 | 62519eafa5b5 | WARN | vintage |
| fred_ICSA | E | `data/free/fred/ICSA.parquet` | 1967-01-07 | 2026-12-05 | 3127 | 7dd8a5e93b57 | WARN | vintage |
| fred_NASDAQ100 | E | `data/free/fred/NASDAQ100.parquet` | 1986-01-02 | 2026-12-14 | 10681 | 0b2984ffbd3c | WARN | vintage |
| fred_NASDAQCOM | E | `data/free/fred/NASDAQCOM.parquet` | 1971-02-05 | 2026-12-14 | 14570 | f7d0658ac2ac | WARN | vintage |
| fred_NFCI | E | `data/free/fred/NFCI.parquet` | 1971-01-08 | 2026-12-04 | 2918 | 18e38f1f719e | WARN | vintage |
| fred_PAYEMS | E | `data/free/fred/PAYEMS.parquet` | 1939-01-01 | 2026-11-01 | 1055 | f1093a9c4d60 | WARN | vintage |
| fred_RRPONTSYD | E | `data/free/fred/RRPONTSYD.parquet` | 2003-02-07 | 2026-12-15 | 6223 | 04f1bd568cc0 | WARN | vintage |
| fred_SP500 | E | `data/free/fred/SP500.parquet` | 2016-12-16 | 2026-12-14 | 2607 | 29647d241c1e | WARN | vintage |
| fred_STLFSI4 | E | `data/free/fred/STLFSI4.parquet` | 1993-12-31 | 2026-12-04 | 1719 | efa21c14bfae | WARN | vintage |
| fred_T10Y2Y | E | `data/free/fred/T10Y2Y.parquet` | 1976-06-01 | 2026-12-15 | 13186 | d837fdacf1fe | WARN | vintage |
| fred_T10Y3M | E | `data/free/fred/T10Y3M.parquet` | 1982-01-04 | 2026-12-15 | 11727 | 87a611f6afc8 | WARN | vintage |
| fred_T10YIE | E | `data/free/fred/T10YIE.parquet` | 2003-01-02 | 2026-12-15 | 6249 | a43212d02612 | WARN | vintage |
| fred_UNRATE | E | `data/free/fred/UNRATE.parquet` | 1948-01-01 | 2026-11-01 | 947 | 028bb0900320 | WARN | vintage |
| fred_USEPUINDXD | E | `data/free/fred/USEPUINDXD.parquet` | 1985-01-01 | 2026-12-14 | 15323 | 0e3325b4c344 | WARN | vintage |
| fred_VIXCLS | E | `data/free/fred/VIXCLS.parquet` | 1990-01-02 | 2026-12-14 | 9640 | 29a0bface660 | WARN | vintage |
| fred_VXNCLS | E | `data/free/fred/VXNCLS.parquet` | 2001-02-02 | 2026-12-14 | 6747 | e8c478567643 | WARN | vintage |
| fred_WALCL | E | `data/free/fred/WALCL.parquet` | 2002-12-18 | 2026-12-09 | 1252 | 9d0b8559c34a | WARN | vintage |
| yf_DX_Y_NYB_1d | E | `data/free/yfinance/1d/DX_Y_NYB.parquet` | 1971-01-04 | 2026-12-15 | 14207 | 40d2b9ba730b | WARN | missing_trading_days, bars_on_non_sessions |
| yf_IDX_TNX_1d | E | `data/free/yfinance/1d/IDX_TNX.parquet` | 1962-01-02 | 2026-12-15 | 16227 | 01059bf01a14 | WARN | price_spikes, repeated_volume, missing_trading_days |
| yf_IDX_VIX_15m | E | `data/free/yfinance/15m/IDX_VIX.parquet` | 2026-09-23 | 2026-12-15 | 3085 | 990a6cc6bfed | WARN | price_spikes |
| yf_IDX_VIX_1d | E | `data/free/yfinance/1d/IDX_VIX.parquet` | 1990-01-02 | 2026-12-15 | 9310 | 36f71671ff2d | WARN | bars_on_non_sessions |
| yf_IDX_VIX_1h | E | `data/free/yfinance/1h/IDX_VIX.parquet` | 2024-02-28 | 2026-12-15 | 9989 | b07eaffc4e71 | WARN | price_spikes |
| yf_IDX_VIX_1m | E | `data/free/yfinance/1m/IDX_VIX.parquet` | 2026-11-17 | 2026-12-15 | 15815 | 82bde2fe8576 | WARN | price_spikes |
| yf_IDX_VIX_30m | E | `data/free/yfinance/30m/IDX_VIX.parquet` | 2026-09-23 | 2026-12-15 | 1602 | 2c0c8b8a2d84 | WARN | price_spikes |
| yf_IDX_VIX_5m | E | `data/free/yfinance/5m/IDX_VIX.parquet` | 2026-09-23 | 2026-12-15 | 9250 | 003f88be524f | WARN | price_spikes |
| yf_IDX_VXN_1d | E | `data/free/yfinance/1d/IDX_VXN.parquet` | 2001-01-23 | 2026-12-15 | 6513 | b0a446a05d03 | WARN | repeated_volume |
| yf_ZB_F_1d | E | `data/free/yfinance/1d/ZB_F.parquet` | 2000-09-21 | 2026-12-15 | 6594 | 95a01b5fece7 | FAIL | ohlc_consistency, repeated_volume, missing_trading_days, bars_on_non_sessions, roll_jumps |
| yf_ZN_F_1d | E | `data/free/yfinance/1d/ZN_F.parquet` | 2000-09-21 | 2026-12-15 | 6588 | 4436ca097d00 | FAIL | ohlc_consistency, repeated_volume, missing_trading_days, bars_on_non_sessions, roll_jumps |

