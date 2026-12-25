# Data Engine – MNQ-Tickdatenbank aus ATAS-Replay

Research-only. Keine Orders, keine Broker-Anbindung. Lädt ganze CME-Globex-Handelstage per ATAS-Replay
(Einzeltrades, Modus „Ticks“) und speichert je Tag und Monatskontrakt eine geprüfte Parquet-Datei.

## Bausteine

| Datei | Aufgabe |
|---|---|
| `globex.py` | Handelstag = 18:00 ET Vortag bis 17:00 ET (UTC-Grenzen, Sommerzeit, Feiertage 2023–2027 ungeprüft), Front-Kontrakt aus `config/calendars/cme-equity-rolls.json` |
| `tickdb.py` | Aufnahme (`ticks.ndjson` des Recorders) → `MNQ/<Kontrakt>/<Jahr>/<Tag>.parquet` (ZSTD) + `.manifest.json` + `catalog.json` |
| `dlm.py` | Download-Manager: `plan`, `run`, `status`, `resume` |
| `api_import.py` | Tagesantwort der ATAS-API (`FobApiProbe`, CumulativeTradesRequest, ≤ 7 Tage je Abfrage) → Tick-Datenbank, Quelle `atas_api_cumulative` |
| `compare_ticks.py` | Tick-für-Tick-Vergleich zweier Quellen (API-ndjson, TickStore `jsonl.gz`, Parquet): Treffer, Preisversatz, Minuten-Volumen/Delta |
| `fake_probe.py`, `test_data_engine.py` | Test-Double und Tests (`python -I test_data_engine.py`) |
| `depth_reader.py`, `test_depth_reader.py` | Leser für die L2-Dateien des FOB Depth-Recorders (`fob-depth-1`, siehe `research/atas-depth-recorder/README.md`). Streamt, prüft CRC und baut das Orderbuch zu jedem Zeitpunkt nach (`book_at`, fail closed bei Lücken). Tests: `python -I test_depth_reader.py` |

Parquet-Felder: `timestamp_utc` (ns, Auflösung 100 ns), `trading_day`, `instrument`, `contract`, `price`, `price_ticks`,
`volume`, `aggressor_side`, `aggressor_source`, `bid`, `ask`, `trade_id`, `source_sequence`, `recorder_sequence`,
`data_source`, `replay_mode`, `replay_speed`, `quality_flags`. Nicht gelieferte Werte (bid/ask/trade_id) bleiben leer.
Keine Deduplizierung nach Zeit/Preis/Menge.

## Endloskontrakt (Continuous) – nur Research-Quelle

- Kennung `<Instrument>.CONT` (z. B. `MNQ.CONT`), Ablage `MNQ/MNQ.CONT/<Jahr>/…`, Manifest `contractKind: continuous`,
  Flag `continuous_contract`, `evidence.continuousFrontHint` (Monat aus dem ATAS-Namen, z. B. `#MNQH7@CME` → `MNQH7`).
- Quelle muss nachweislich Endlos sein (`#…@CME` oder reines Symbol `MNQ`); Monatsdaten werden nie als Endlos
  übernommen und umgekehrt (`ValueError`).
- **Eigene Datenbank:** `dlm.py` verweigert einen Endlos-Lauf in einer Datenbank mit Monatskontrakten und umgekehrt.
- Replay-Probe erhält `expectContract: "continuous"` (Gate in `ReplaySpeed.ContractGate`).
- Die Monatskontraktpflicht der handelnden ATAS-Strategien bleibt unverändert; Endlos-Daten dienen nur der Recherche,
  bis Rollverhalten, Preisanpassung, Aggressor und Volumen gegen Monatsaufnahmen geprüft sind (`compare_ticks.py`).

## Status je Tag

`COMPLETE` (Kontrakt + Datentyp belegt, Replay-Ende belegt, keine Drops, Randlücke ≤ 600 s, innere Lücke ≤ 1800 s) ·
`PARTIAL` · `DOWNLOADING` · `MISSING` · `CORRUPT` · `UNAVAILABLE` (kein Kontrakt laut Rollkalender) · `MARKET_CLOSED` · `UNVERIFIED`.

## Lauf

Bedienung über den ATAS Session Collector (ab 1.6.0, Leiste „Tick-Datenbank“) oder direkt:

```
python -I dlm.py plan   --config <tickdb-download.json>
python -I dlm.py run    --config <tickdb-download.json> [--max-days N]
python -I dlm.py status --config <tickdb-download.json>
python -I dlm.py resume --config <tickdb-download.json>     # Pause aufheben und fortsetzen
```

Verhalten: systematischer Fehler (falscher Kontrakt/Datentyp, Geschwindigkeit, Konfiguration) → sofort Pause;
vorübergehender Fehler → Wiederholung mit Wartezeit; derselbe Fehler an zwei Tagen hintereinander → Pause.
Stopp über `<stateDir>/STOP` (die Probe beendet den laufenden Tag kontrolliert). Ein Lauf je Zustandsordner (`run.lock`).
`liveGuard.blockedUtc` hält Live-Zeitfenster frei. `rawRetention`: `keep` | `ticks_only` | `parquet_only` – Rohdaten
einer **neuen** Aufnahme werden nur nach `COMPLETE` und bestandener Parquet-Gegenprüfung reduziert (Rohaufnahme ≈ 4 GB/Tag).

## Gemessen (Dezember 2026, ATAS 8.0.16, MNQZ6)

- 03.12.2026 08:00–08:05Z: Replay 1×/10×/100× und Ticks+L2 10× identisch zueinander und zum Live-Mitschnitt (9.221 Trades).
- 03.12.2026 ganzer Tag bei 100×: 3.571.350 Trades bis 21:34:43Z (Lauf extern beendet → `PARTIAL`), 26,1 MB Parquet
  (7,3 B/Trade), Wiedergabe 818 s. Gegen den Live-Mitschnitt 23:00–11:10Z: jeder Live-Trade enthalten, zusätzlich
  119.417 Trades in drei Aussetzern des Live-Mitschnitts; außerhalb davon ms-genau gleiche Reihenfolge.
