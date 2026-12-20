# ALPHA IV – Testbarkeitsmatrix: bestehende Strategien × freie historische Daten (Stand 20.12.2026)

Regel: Eine Komponente gilt nur dann als prüfbar, wenn jede Eingangsgröße aus den Daten **ohne Erfindung** entsteht. Ein POC oder ein Volumenprofil aus OHLC-Kerzen ist erfunden und daher unzulässig.

Datenquellen:
- K = Kaggle-NQ 1m 2023–2025 (rolladjustiert, Label = Bar-Ende)
- Y = Yahoo-Tagesdaten (NQ=F, QQQ, ZN, DXY, SMH … ab 1999/2000)
- F = eigener MNQ-Footprint 2026 (nur 2026, bereits beforscht)
- T = Tickdaten (praktisch nicht vorhanden)

| Strategie / Komponente | benötigte Eingaben | K | Y | F | Status |
|---|---|---|---|---|---|
| OIP-P (Eröffnungsimpuls-Pullback, P0-Teil) | 1m OHLC, Volumen, Session-VWAP | **ja** (Kerzen-VWAP = Footprint-VWAP, Parität 34/34 Signale 2026) | nein | ja | **H4-O01 geprüft: NICHT BESTÄTIGT** |
| V1 NY-POC-Reaktion (P0-Teil) | echtes Volume-at-Price-Profil der Vortags-NY-Session | nein | nein | ja | nur 2026 (B/F) |
| P0 = V1 + OIP-P, P1 Short-only | wie oben | nein | nein | ja | nur 2026; Slippage 1–3 T gerechnet |
| B/R0-Familie, POC-Momentum | Footprint-POC/VA | nein | nein | ja | nur 2026 |
| Value-Area-Rand → POC (H4-E04) | Vortags-VA/POC aus Footprint | nein | nein | ja | auf F geprüft: REJECTED |
| 4RxV, Absorption, Delta-Divergenz | Bid/Ask-Volumen, Aggressor | nein | nein | teilweise | WAITING_FOR_TICKS |
| Mikrostruktur L4-M24–M36 (OFI, Queue, Hawkes, VPIN …) | L1/L2, Ticks | nein | nein | nein | WAITING_FOR_TICKS |
| Zeit-Exit, Range-Ziel, HAR-Sizing für P0 | P0-Trades + Kerzen | – | – | ja | E01–E03 geprüft: nicht robust / REJECTED |
| Kerzen-/Zeitregeln (Charge 2, N01–N05) | 1m OHLC | ja | – | – | geprüft: alle REJECTED (N03: n zu klein) |
| Tagesregeln (Charge 1, N06, N07) | Tageskerzen | – | ja | – | geprüft: alle REJECTED; D05R explorativ |

Konsequenz: Eine unabhängige Bestätigung von P0 ist mit freien Daten **nicht möglich**. Prüfbar ist nur der OIP-P-Anteil, und dieser hat die Prüfung auf 2023–2025 nicht bestanden. Für V1 bräuchte es historische Footprint- oder Tickdaten. Die wären kostenpflichtig und sind deshalb nicht beschafft.
