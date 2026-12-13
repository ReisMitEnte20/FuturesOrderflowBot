# DATA_DICTIONARY – ALPHA_RESEARCH_EXPORT

Instrument **MNQ** (Micro E-mini Nasdaq-100, CME). Preise in **Indexpunkten**. Tick = **0,25** Punkte, Punktwert = **2,00 USD**,
Tickwert = **0,50 USD** (aus `config/instruments/mnq.example.json`). Alle Zeitstempel **UTC** (ISO-8601, Parquet: tz-aware `timestamp[ns, UTC]`).
Eine 1m-Kerze mit `t_open_utc = 14:30` deckt 14:30:00–14:30:59; ihr Schluss ist 14:31:00.

## Sessions (Börsenzeit, sommerzeitrichtig in UTC umgerechnet)

| Session | Lokal | Zeitzone | Close-out |
|---|---|---|---|
| London | 08:00–11:00 | Europe/London | 5 min vor Ende (10:55): keine neuen Einstiege, offene Position wird zum Schluss der Kerze glattgestellt |
| NewYork | 09:30–12:00 | America/New_York | 11:55 New York |

Zeitraum 2026-01-02 bis 2026-11-24: 448 Sessions (London 228, New York 220), 231 Börsentage. Keine Ganztagsdaten, keine Tickreihenfolge.

## data/sessions.parquet – eine Zeile je Session

| Feld | Einheit | Bedeutung |
|---|---|---|
| session_id | – | `London:2026-03-02` / `NewYork:2026-03-02` |
| session, day | – | Schlüssel und Kalendertag (UTC-Datum = Börsentag) |
| start_utc, end_utc, close_out_utc | UTC | Sessionfenster und Close-out-Grenze |
| bars | Anzahl | 1m-Kerzen im Fenster |
| prev_weekday | Datum | Vortag (Wochentag) für das NY-Vortagsprofil |
| ny_poc_lower, ny_poc_upper | Punkte | Zone des Volumen-POC der New-York-Session des Vortags (Raster 4 Ticks = 1 Punkt), die V1 handelt; leer = kein Level |
| ny_poc_source, ny_poc_missing | Text | Profilquelle bzw. Grund ohne Level (z. B. Vortags-Session fehlt) |
| data_gap_day | 0/1 | vorab festgelegte Datenlücke (Konten über diesen Tag sind nicht beobachtbar) |
| clean, coverage, drops | – | Aufnahmequalität (ohne Drops, Abdeckung, verworfene Pakete) |
| minutes_recorded, minutes_expected | Minuten | Abdeckung der Aufnahme |
| used, reason | – | im Forschungsdatensatz verwendet / Grund des Ausschlusses |
| recording_id | – | Kennung der ATAS-Aufnahme (keine Konto- oder Personendaten) |

## data/bars_1m.parquet – 1m-Kerzen (nur Vollpaket)

| Feld | Einheit | Bedeutung |
|---|---|---|
| open, high, low, close | Punkte | OHLC der Minute (Quelle der Engine: `candles/MNQ_1m_<Session>.csv`) |
| volume | Kontrakte | Minutenvolumen der Kerzendatei |
| fp_volume | Kontrakte | Volumen laut Footprint der Minute |
| fp_ask_volume / fp_bid_volume | Kontrakte | am Ask (Käufer-Aggressor) / am Bid (Verkäufer-Aggressor) gehandelt |
| fp_delta | Kontrakte | `fp_ask_volume − fp_bid_volume` (Minutendelta, kein laufendes Intraminuten-Delta) |
| fp_trades | Anzahl | Anzahl Trades der Minute |

## data/footprint_levels.parquet – Footprint je Minute und Preis (nur Vollpaket)

`session_id, t_open_utc, price, bid_volume, ask_volume, trades` – Rohpreisraster 0,25 Punkte. Summe über `price` je Minute = `fp_*` in bars_1m.

## data/volume_profiles.parquet – Sessionprofil (nur Vollpaket)

`session_id, price, bid_volume, ask_volume, trades, volume, delta` – Summe aller Minuten der Session je Rohpreis. Der V1-POC entsteht daraus nach
Gruppierung auf ein 4-Tick-Raster (siehe `reference/strategy_params.json`, `zone_grid_ticks`).

## reference/ – Signale, Trades, Konten (beide Pakete; CSV und Parquet identisch)

**signals_reference** – alle 180 Setup-Kandidaten (146 V1, 34 OIP-P), positionsunabhängig.
`signal_id, kind (V1 | OIP-P), session, day, long (1/0), decided_at_utc (Schluss der Signalkerze), ref_price (Schlusskurs der Signalkerze),
struct_stop (struktureller Stop, Punkte), atr14 (ATR 14 × 1m bis zur Signalkerze, Punkte), reason`.

**candidates_br0_fee050_slip{1,2}** – jedes Signal einzeln ausgeführt (1 MNQ, 0,50 USD je Seite, 1 bzw. 2 Ticks Slippage), vor der Positionslogik.
**trades_v1_fee039_slip1 / trades_v1_fee050_slip1 / trades_br0_fee050_slip{1,2}** – nach der Tagessteuerung tatsächlich gehandelte Trades.

| Feld | Einheit | Bedeutung |
|---|---|---|
| entry_utc | UTC | Open der Kerze nach dem Signal (= decided_at) |
| entry | Punkte | Fill = Open ± Slippage (Long +, Short −) |
| stop, target | Punkte | Initialstop (auf Tick gerundet) und Ziel = Fill ± 2 × \|Fill − Stop\| |
| exit, exit_utc, exit_reason | – | StopLoss / TakeProfit / SessionClose / EndOfData |
| net_usd_1c, fees_usd_1c | USD | Netto und Gebühren für 1 Kontrakt (Slippage steckt in den Fills) |
| r_points | Punkte | \|Fill − Stop\| |
| mfe_points, mae_points | Punkte | größte günstige / ungünstige Bewegung (inkl. Ausstiegskerze) |
| open_sure_points / open_max_points | Punkte | sicher erlittener / höchstens möglicher offener Verlust (für Kontoregeln) |
| ambiguous | 0/1 | Stop und Ziel in derselben 1m-Kerze – konservativ Stop angenommen |

**lucid_accounts_flex_3mnq** – LucidFlex 50K, 3 MNQ fest, 1 Tick, Modelle `B-R0` und `A-R0` (= NY POC V1): Status je Start an Tag
7/14/21/30/45/60/90 (`bestanden`, `verloren`, `zuletzt risikoblockiert`, `offen`, `Daten fehlen`), Bestehens-/Verlusttag, Funded-Ergebnis.
`fair60 = 1` = Start, dessen 60-Tage-Fenster lückenlos in den Daten liegt.

**historical_runs/** – gespeicherte Originalläufe (Eval30, Eval60, NY POC V1) unverändert. **alpha_studies/** – ALPHA-001/002, Reproduktion, Benchmark.

## Fill- und Kostenmodell (für jede eigene Rechnung verbindlich)

1. Signal am Schluss einer 1m-Kerze → Market zum **Open der nächsten Kerze ± Slippage** (Standard 1 Tick).
2. Stop-Order: Gap über den Stop → Open ∓ Slippage, sonst Stop ∓ Slippage. Ziel (Limit): Gap → Open, sonst genau am Ziel.
3. Stop und Ziel in derselben Kerze → **Stop zuerst** (mehrdeutig, `ambiguous = 1`).
4. Gebühren `0,50 USD je Seite und Kontrakt` (Lucid-Profil; `0,39` = ursprüngliches Brokerprofil).
5. Höchstens **eine Position**; Signale während einer offenen Position verfallen. B/R0: OIP-P nur, solange am Tag noch kein V1-Einstieg erfolgte.
