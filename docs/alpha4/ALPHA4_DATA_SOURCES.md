# ALPHA IV: Datenquellen (Stand 15./16.12.2026)

> **Nachtrag Phase 2 (20.12.2026):** Kaggle-NQ-Audit (Herkunft, Rolladjustierung, Zeitkonvention, Qualität) steht in `ALPHA4_PHASE2_RESULTS.md` §3. Es wurden keine neuen Quellen beschafft und keine kostenpflichtigen Daten genutzt.

Geprüft wurde jede Quelle mit einem eigenen kleinen Testabruf, nicht anhand der Doku. Die Rohergebnisse liegen in
`F:\FOB-Alpha\alpha4\data\free\probe_sources.json` und `free\yfinance\probe.json`.
Code: `research/alpha4/data/` (`fetch_*.py`, `probe_sources.py`, `inventory_local.py`, `dq.py`, `loaders.py`, `run_dq.py`).
Daten liegen nur unter `F:\FOB-Alpha\alpha4\data\` und nie im Repo.

**Reserviert:** Alle Daten ab Handelstag **2026-12-14** sind Forward bzw. Out-of-Sample. Jedes Manifest trägt
`reserved_from=2026-12-14`. Alle Loader schließen diese Zeilen standardmäßig aus (`include_reserved=False`).
Das gilt für alle Datensätze, nicht nur für MNQ/NQ: Gleichzeitige Proxy-Daten würden sonst Forward-Information verraten.

## Datenklassen

| Klasse | Inhalt |
|---|---|
| A | echte MNQ-Einzeltrades |
| B | MNQ-Minutenkerzen |
| C | NQ-Daten |
| D | ETF- oder Index-Proxy |
| E | Makro und Kontext |
| F | synthetisch |

> **Ein QQQ-Backtest ist kein MNQ-Backtest.** Kassa-ETF und Index handeln nur 09:30–16:00 ET, ohne Overnight und ohne
> Rolls. Sie haben andere Kosten (Spread in Cent statt 0,25 Punkte × 2 USD) und Dividenden. Bei QQQ und SPY kommt das
> Tracking des ETF dazu. Ergebnisse aus Klasse D/E gelten für MNQ höchstens als Hypothese, nie als Beleg.
> Auch NQ (Klasse C) ist nicht MNQ: Kontraktgröße und Gebühren unterscheiden sich, ebenso die Liquidität in Randzeiten.

## Ergebnis je Quelle

| Quelle | Getestet (HTTP) | Erreichte Historie und Auflösung | Klasse | Lizenz / Bedingungen | Status |
|---|---|---|---|---|---|
| **yfinance** (Yahoo, inoffiziell) | ok | **1d:** NQ=F/ES=F ab 18.09.2000, MNQ=F/MES=F ab 03.05.2019, ZN/ZB ab 21.09.2000, ^NDX ab 1985, ^GSPC ab 1928, ^VIX ab 1990, ^VXN ab 2001, ^TNX ab 1962, DX-Y.NYB ab 1971, ^RUT ab 1987, QQQ ab 1999, SPY ab 1993, Komponenten ab IPO bzw. Yahoo-Start. **1h:** Futures ab 25.07.2024, Kassa ab 19.01.2024. **30m/15m/5m:** Futures ab 06.10.2026, Kassa ab 22.09.2026. **1m:** nur die letzten ca. 29–30 Tage; ältere 1m-Anfragen werden mit „must be within the last 30 days" abgelehnt (getestet) | NQ=F C, MNQ=F B, ES/MES/ETF/Index D, VIX/TNX/DXY/ZN/ZB E | Yahoo-ToS https://legal.yahoo.com/us/en/yahoo/terms/otos/index.html: nur persönliche Nutzung, keine Weitergabe | **geladen**: 29 × 1d, 6 Symbole × 5 Intraday-Intervalle |
| **FRED** fredgraph.csv (ohne Key) | ok, mit Python requests; mit curl/schannel Verbindungsabbruch | Volle Historie je Serie, z. B. DGS10 ab 1962, DFF ab 1954, VIXCLS ab 1990. NASDAQ100 und SP500 nur ca. 10 Jahre (Lizenz) | E | https://fred.stlouisfed.org/legal/ ; Copyright-Serien: Cboe (VIX/VXN), S&P DJI (SP500), Nasdaq (NASDAQ100/COM) | **geladen**: 24 Serien |
| FRED API (api.stlouisfed.org) | 400 „api_key is not set" | – | E | Key nötig, **nicht registriert** | nicht genutzt |
| **ALFRED** alfredgraph.csv je Vintage | ok (ein Vintage je Abruf, Crawl-delay 2 s eingehalten) | PAYEMS- und CPIAUCSL-Erstwerte seit 2000 (point-in-time) | E | wie FRED | **geladen**: Erstveröffentlichungen PAYEMS und CPIAUCSL |
| **Cboe** VIX Historical CSV (cdn-api.cboe.com) | ok (307 → cdn-api) | VIX ab 1990, VXN ab 2009-09, VIX9D ab 2011, VIX3M ab 2009-09, VVIX ab 2006, je OHLC täglich | E | Cboe Website Terms https://www.cboe.com/about/legal/website-terms-of-use/ (keine Weitergabe) | **geladen** |
| **federalreserve.gov** FOMC-Kalender und Statement-Seiten | ok (kein robots.txt, 1 s Pause) | Statement-Termine ab 1997 (1994–96 ohne verlinkte Statements), Uhrzeit von der Seite, wo sie dort steht | E | gemeinfrei (US-Regierungswerk) | **geladen**: `events/fomc.parquet` |
| federalreserve.gov `json/calendar.json` | ok | nur aktueller Kalender (Reden, Minutes, FOMC) | E | gemeinfrei | nur geprüft |
| **BLS** (bls.gov Terminkalender) | **403 Access Denied** (Bot-Sperre) | – | E | – | nicht umgangen. **Ersatz:** CPI-/NFP-Termine aus ALFRED-Vintage-Daten (Vintage mit neuer Beobachtung = Release-Tag) |
| BLS Public API v1 (ohne Key) | ok | Datenwerte (max. 10 Jahre je Abfrage, 25 Abfragen/Tag), **keine** Termine | E | gemeinfrei | nur geprüft |
| FRED Release-Kalender (HTML) | ok | Release-Termine je Jahr als HTML | E | wie FRED | nur geprüft (Ersatz ALFRED reicht) |
| **Stooq** (stooq.com/q/d/l) | HTTP 200, aber **JavaScript-Proof-of-Work-Bot-Prüfung** statt CSV | – | – | – | **nicht umgangen**, nicht genutzt. Der frühere „200"-Test sah nur den Statuscode |
| pandas-datareader 0.10 | FRED ok; `stooq` meldet „not implemented" (NotImplementedError) | wie FRED | E | – | nur geprüft |
| Nasdaq Data Link (CHRIS/CME_NQ1) | 403 (Bot-Seite) | – | – | Key bzw. Konto nötig; CHRIS ist eingestellt | nicht genutzt |
| Alpha Vantage | 200, Demo-Key liefert nur Hinweis | – | – | Key nötig, **nicht registriert** | nicht genutzt |
| Twelve Data | 200 mit Demo-Key (QQQ täglich) | Demo-Beispiel | D | Key nötig für eigene Abfragen, **nicht registriert** | nicht genutzt |
| FMP | 401 Invalid API KEY | – | – | Key nötig, **nicht registriert** | nicht genutzt |
| Polygon/Massive | 401 „API Key was not provided" | – | – | Key nötig, **nicht registriert** | nicht genutzt |
| Databento | 401 auth failed | – | (A/B/C wäre möglich) | Key nötig, kostenpflichtig (Startguthaben nur mit Konto) | nicht genutzt |
| QuantConnect Open Data | Seite 200 | Daten nur in der QC-Cloud bzw. Download gegen QCC; Konto nötig | – | QC Terms | nicht genutzt |
| **Kaggle** `tgtanalytics/nq-futures-1min-bar-2022-2025` | Liste und Download ohne Login: 200 | **NQ 1m, 26.12.2022 – 11.12.2025** (1 048 575 Zeilen, RTH+ETH, ET) | **C mit Vorbehalt** | Uploader-Angabe **CC0**. Herkunft der Daten undokumentiert, Rechtslage daher ungeklärt: nur intern, nicht weitergeben | **geladen** (19 MB ZIP) |
| Kaggle `youneseloiarm/nasdaq-cme-future-nq` | 200 | NQ mehrere Zeitrahmen | – | CC0-Angabe, laut Beschreibung „obtained from TradingView". TradingView verbietet die Weitergabe, CC0 ist daher unglaubwürdig | **bewusst nicht geladen** |
| Kaggle `tzamrik/...` (NQ RTH 1m) | 200 | Ableitung aus dem tgtanalytics-Datensatz | – | Apache-2.0 | nicht geladen (Duplikat) |
| Hugging Face (Suche futures/nasdaq/options) | 200 | NQ/MNQ-Datensätze nur ohne Lizenzangabe oder als Krypto/China-Futures; Options: nur `marilux-data/spy-options-eod-chains-sample` (license:other) | – | meist ohne Lizenz | nicht genutzt |
| Optionsdaten (Gamma) | Cboe DataShop 200 (kostenpflichtig) | keine freie historische Optionskette mit klarer Lizenz gefunden | – | – | **Lücke** |

## Lokale Bestände (nur gelesen, nichts kopiert)

| Bestand | Befund | Klasse |
|---|---|---|
| `F:\FOB-Alpha\data\v1\candles` | MNQ 1m London (41 040 Zeilen) und NY (32 976 Zeilen), 2026-01-02 bis 2026-11-24 (NY bis 18.11.); 450 Sessions in `days.json`. Aus ATAS `CandlesAndGeneratedBestPrices`: 1m-OHLCV echt, Tickreihenfolge erfunden, kein Overnight | B |
| `F:\FOB-Alpha\data\v1\footprint1m` | 448 Session-Dateien `.json.gz` plus index (30 MB) | B (Footprint je Minute, Reihenfolge erfunden) |
| `F:\ATAS_Data\TickDB` | 1 Tag MNQZ6 2026-12-03, 3 571 350 Trades, Status PARTIAL (letzter Trade 25 min vor Sessionende), Aggressor Buy/Sell vorhanden, `TradesAndGeneratedBestPrices` (Bid/Ask generiert) | A (1 Tag) |
| `D:\FOB-Ticks` | leer | – |
| Sierra Chart (`.scid`/`.dly`) | 13 Dateien. `F:\Sierrachart\Data`: 12 Dateien mit 56–58 Byte, also nur Header und leer (ES/MES/NQ/MNQ/YM 2025–26). **`A:\Projects\MARKET DATA\MESM26-CME.scid`: 2,16 GB, 53,9 Mio. Tick-Records, 28.12.2025 bis 18.06.2026** (MES, nicht MNQ; Bid-/Ask-Volumen je Record) | D (MES-Ticks), nicht kopiert |

## Was die freien Daten können und was nicht

- **Rolls:** Die Yahoo-Endloskontrakte NQ=F/MNQ=F/ES=F sind **nicht** back-adjusted.
  MNQ=F 1h zeigt 2024-09 bis 2025-12 je Quartal einen Sprung von ca. 1–1,4 % in der Verfallswoche (Di–Do vor dem
  3. Freitag). Ab 2026-03 ist kein Sprung über 0,35 % sichtbar. Die Mechanik ist also uneinheitlich, Details in
  `ALPHA4_DATA_REGISTER.md`. Für Backtests eigene Roll-Adjustierung nötig.
- **Feiertage:** Yahoo führt die verkürzten CME-Sessions an US-Feiertagen (MLK, Presidents, Memorial, Juneteenth,
  Labor, Thanksgiving) **nicht** als eigene Tagesbar. Intraday fehlen sie ganz oder teilweise.
- **Zeitzonen und Sommerzeit:** yfinance-Intraday wird in UTC gespeichert, dazu `ts_et`. Kassa-5m/15m/30m/1m beginnen
  in ET jeden Tag um 09:30 (geprüft). In den US/EU-Übergangswochen beträgt London–NY 4 statt 5 h. Feste UTC-Fenster wie
  London 08–11 UTC verschieben sich dann relativ zur NY-Eröffnung.
- **Kaggle NQ 1m:** Das Label ist vermutlich das **Bar-Ende** (erster Bar 18:01). Naive ET-Zeiten sind an der
  Herbst-Umstellung mehrdeutig. Die Datei endet am 11.12.2025 abends am Excel-Limit von 1 048 576 Zeilen.
- **Makro:** fredgraph liefert den **aktuellen Vintage**, also revidierte Werte und nicht point-in-time. Für PAYEMS
  und CPI deshalb die ALFRED-Erstwerte verwenden (`load_fred(..., first_release=True)`).
- **Konsensschätzungen fehlen** (Surprise nicht berechenbar). Ebenso fehlen historische Optionsdaten und echte
  MNQ-Ticks über mehr als 1 Tag.
- **Survivorship:** Die Top-10-Nasdaq-Komponenten sind nach dem heutigen Gewicht gewählt, ohne historische
  Indexzugehörigkeit.

## known_at-Regeln (in `dq.KNOWN_AT_RULES`, Loader-Spalte `known_at_utc`)

| Regel | Anwendung |
|---|---|
| `bar_end` | Intraday-Bars mit Start-Label: bekannt bei ts + Intervall. Kaggle konservativ: Label + 1 min |
| `futures_daily_close` | CME-Tagesbar: Bar-Datum 17:00 ET |
| `cash_daily_close` | Kassa/ETF/Index: Bar-Datum 16:00 ET (Adj Close ist nie point-in-time) |
| `vol_index_close` | VIX/VXN/Cboe: Bar-Datum 16:15 ET |
| `fred_next_bday` | FRED-Tageswerte: nächster US-Geschäftstag 17:00 ET (konservativ) |
| `dff_next_bday` | EFFR: nächster Geschäftstag 09:00 ET |
| `same_day_1315` | RRP: selber Tag 13:15 ET |
| `weekly_claims` | ICSA/CCSA: Donnerstag nach Wochenende (Sa) 08:30 ET |
| `weekly_h10` | DTWEXBGS: Montag nach der Woche 16:15 ET |
| `weekly_nfci` | NFCI: Mittwoch nach Freitag-Label 08:30 ET |
| `weekly_h41` | WALCL: Donnerstag 16:30 ET |
| `weekly_stlfsi` | STLFSI4: Donnerstag 10:00 ET (Näherung) |
| `monthly_release` | CPI/PAYEMS/UNRATE: Release-Tag aus der Event-Tabelle 08:30 ET, ohne Treffer +45 Tage |
| `event_time` | Events: Index = Veröffentlichung; unbekannte Uhrzeit wird auf 23:59 ET gesetzt |
