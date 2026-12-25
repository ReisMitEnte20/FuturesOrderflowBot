# PULSE 24 – Regeln (Implementierung des Registers PULSE24-R1)

Name: **FOB · PULSE 24 · Adaptive Orderflow Scalper · DEMO**. Status: **Research/Shadow, kein belegter Edge** (siehe [PULSE24_RESULTS.md](PULSE24_RESULTS.md)).
Die verbindlichen Regeln stehen im [Register](PULSE24_REGISTER.md). Hier steht, wo und wie sie im Code umgesetzt sind.

## Code

| Teil | Datei | Aufgabe |
|---|---|---|
| Kalender | `src/TradingBot.Pulse24/CmeEquityCalendar.cs` + `config/calendars/cme-equity-holidays.json` | CME Globex in America/Chicago: Öffnung 17:00, Schluss 16:00, Wartung, Wochenende, Feiertage/Frühschlüsse 2023–2027 mit Quellen, Börsentag ≠ Kalendertag, Segmente, fail-closed außerhalb des Gültigkeitsbereichs |
| Signal-Kern | `src/TradingBot.Pulse24/Pulse24Core.cs` | S1–S6, kausal auf geschlossenen 1m-Bars, deterministisch; Status je Familie (Warm-up, Daten unzureichend, Markt zu, wartet, Setup aktiv, Signal, historisch) mit Begründung |
| Risiko-Gate | `src/TradingBot.Pulse24/Pulse24RiskGate.cs` | fail-closed: 1 Position, 5 Einstiege je Börsentag, Tagesverlustgrenze, Pause nach Verlust, Wiedereinstiegssperre, keine Einstiege 15 min vor Schluss; Tageszähler persistent (JSON) |
| Simulation | `src/TradingBot.Pulse24/Pulse24Simulator.cs`, `Pulse24Backtest.cs` | konservative Fills, Exits E1–E6, Management M0–M8, Zufallskontrolle K0 |
| Statistik | `src/TradingBot.Pulse24/Pulse24Stats.cs` | Kennzahlen, Tages-Block-Bootstrap, Monte Carlo, Holm |
| Konfiguration | `config/strategies/pulse24.json` → `config/instruments/mnq.example.json`, `config/fees/amp-rithmic-mnq.example.json` | Kosten, Tickwert, Risiko, primärer Exit, `orderPermission: false` |
| Lab | `src/TradingBot.Pulse24Lab/Program.cs` | `families --phase dev|val|ho`, `signals`, `tick`; Phasen- und Forward-Sperre |
| Datenexport | `research/pulse24/export_bars.py`, `data_audit.py` | Bars/Audit nur lokal nach `F:\FOB-Alpha\pulse24` |

Der Kern hat **keine** Projekt- oder Paketabhängigkeiten (per Test geprüft). Er kann deshalb unverändert in Backtest, Replay, Shadow und später im
ATAS-Adapter laufen: Der Adapter muss nur geschlossene 1m-Bars mit echtem Kauf-/Verkaufsvolumen liefern und `EmitFromUtc` beim Scharfschalten setzen.

## Familien (Kurzfassung)

| ID | Einstieg | Exit (primär) | Datenbedarf |
|---|---|---|---|
| S1 | Schluss über/unter 30-Bar-Extrem, Range ≥ 1,5·ATR15, Körper ≥ 60 %, RelVol ≥ 2 | 40/60 Ticks, 60 min | OHLCV |
| S2 | nach S1-Ereignis: Rücksetzer an EMA20, Schluss jenseits des Vorbar-Extrems (≤ 20 Bars) | 40/60, 60 min | OHLCV |
| S3 | \|Delta\| ≥ 2,5·Median(60) ohne Fortschritt am 60-Bar-Extrem → Gegenrichtung | 40/60, 60 min | **echte Aggressor-Daten** |
| S4 | Sweep ≥ 2 Ticks über Asien-/London-/NY-RTH-/Vortages-Extrem mit Schluss zurück → Gegenrichtung; Level einmal je Tag | 40/60, 60 min | OHLC |
| S5 | 17:00–08:30 CT: \|Bar-Bewegung\| ≥ 3·ATR60 und RelVol ≥ 3 → Gegenrichtung | 40/60, 60 min | OHLCV |
| S6 | Directional Change mit θ = 2·ATR60 → in Trendrichtung | Stop = Ziel = θ, 60 min | OHLC |

## Ausführungsannahmen (Simulation)

Einstieg Market zum Open des nächsten Bars plus 1 Tick. Stop Market mit 1 Tick (Gap → Open). Ziel Limit ohne Slippage, Fill erst bei
Durchhandeln um 1 Tick. Doppelberührung → Stop zuerst. Break-even/Trailing wirken erst ab dem nächsten Bar. Time-Exit und Flat-Zwang
5 min vor Handelsschluss zum Bar-Schluss minus 1 Tick. Gebühr 0,50 USD je Seite (Konfiguration).

## Shadow-Betrieb (vorgesehen, nicht gebaut)

Ohne Orders: Kern + Gate auf Live-Bars, Journal der Signale, Ablehnungen und virtuellen Trades. `orderPermission` bleibt `false`.
Forward-Daten ab 14.12.2026 werden ausschließlich so genutzt.
