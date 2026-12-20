# ALPHA IV – Verworfene Strategien (Friedhof)

> **Nachtrag Phase 2 (20.12.2026):** Neu verworfen (Charge 3):
> - H4-E01 60 Kerzen, H4-E02 Range-Ziel, H4-E03 HAR-Sizing, H4-E04 VA-Rand → POC (178 Trades, −200 USD bei 2 T).
> - H4-N01 Overnight-Drift Europa, H4-N02 Spät-Session-Umkehr, H4-N04 Efficiency Ratio, H4-N05 Halbstunden-Persistenz.
> - H4-N06 HMM-Regime und H4-N07 Cross-Asset: p klein, aber Mittel unter 2× Round-Trip.
> - H4-N03 Vola-Überraschung: nicht bestanden, n = 70 < 100; Retest mit längerer 1m-Historie sinnvoll.
> - H4-O01: OIP-P auf Kaggle-NQ 2023–2025 nicht bestätigt.
>
> Siehe `ALPHA4_PHASE2_RESULTS.md` §5.

Jede Zeile ist eine vorregistrierte Hypothese mit dem Grund ihrer Ablehnung. Die Spalte „Retest“ sagt, ob neue Daten (nicht neue Parameter) einen erneuten Test rechtfertigen.
Frühere Phasen (ALPHA I–III, 43 Einträge, ≈ 18.500 Konfigurationen): `WHAT_WE_ALREADY_TRIED.md`.
Live-Ansicht: Dashboard `/alpha?view=a4graveyard`.

| ID | Grund | Retest sinnvoll? |
|---|---|---|
| H4-D01 Monatswechsel | Entwicklung 1999–2016: Ereignismittel nicht besser als Matched Controls (Holm 1,0); Effekt in QQQ nach Kosten nicht vorhanden | nein |
| H4-D02 Vor-Feiertag | Holm 0,61; Mittel ≈ 0 USD/Tag | nein |
| H4-D03 FOMC-Tag Long | Vorzeichen wie Lucca/Moench, aber schwach: +6,77 USD/Tag bei n = 141, Holm 0,096; ohne beste 5 Tage negativ | nur mit Intraday-Zeitfenster vor dem Statement (Statement-Uhrzeit vor 2013 unverifiziert) |
| H4-D04a Gap Fade | Holm 1,0 | nein |
| H4-D04b Gap Follow | Holm 1,0 | nein |
| H4-D05 Große Sitzungsbewegung | Validierung nicht bestanden. Grund war ein Defekt der alten Auswahlregel (kleinste Stichprobe gewählt); Nachfolger H4-D05R (EXPLORATORY) | – |
| H4-D06 TSMOM gegen Dauer-Long | Entwicklung bestanden, Validierung 2017–2021 negativ (−2,60 USD/Tag gegenüber Dauer-Long) | nein |
| H4-D07 Long nach VIX-Spitze | Validierung knapp verfehlt (p_boot 0,051), Entwicklungshälften uneinheitlich | ja, mit VXN/VIX1D-Intraday (Klasse E) – als neue Hypothese |
| H4-D08 Intraday-Short-Bias | Dauer-Short RTH −0,51 USD/Tag: Die Drift ist intraday praktisch null | nein |
| H4-D09 Wochentag | Holm 1,0 | nein |
| H4-D10 Verfallstag | Holm 0,18 | nein |
| H4-D11 Narrow-Range-Ausbruch | Holm 1,0 | nein |
| H4-I01 Intraday-Momentum | QQQ 1h Holm 0,47; NQ-Replikation mit umgekehrtem Vorzeichen | nein (deckt sich mit der MNQ-Falsifikationsstudie in der Literatur, L4-M59) |
| H4-C01 London-Open-Vorzeichen | NQ 1m 2023–2024: alle 4 Konfigurationen schlechter oder gleich den Kontrollen (p ≥ 0,50) | nein |
| H4-C02 Short-only Opening-Reversal | p ≥ 0,54; nach Aufwärtseröffnung verliert der Short (brutto −5,4 Punkte), der Long-Spiegel ebenso → eher Fortsetzung | Fortsetzung wäre eine neue Hypothese (nicht registriert) |
| H4-C03 Erholung nach Abwärtsstoß | p ≥ 0,50; bestes Mittel −0,93 USD/Trade | nein |
| H4-P01 P0 ohne Event-Tage | 25 entfernte Trades (< 30), davon 13 Gewinner; P0-Netto −1.052 USD | nein |
| H4-P02 P0-Tagesstopp | Netto −586 (nach 1 Verlust) bzw. −140 USD (nach 2); Pass-Rate sinkt | nein |

**Muster:** Die Literatur-Effekte (Kalender, Momentum, Reversal) verschwinden auf Indexdaten nach MNQ-Kosten oder sind nicht stärker als Zufall bei gleicher Uhrzeit. Das bestätigt den Befund aus ALPHA I–III.
