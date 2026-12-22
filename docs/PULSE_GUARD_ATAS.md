# PULSE R5 Guard 125 – ATAS-Integration, Audit und Abgrenzung

Stand 22.12.2026. Quelle ist das Codex-Paket `PULSE-Guard125-ATAS-Sim-SDK8.zip` (SHA256 `E75E792F…DFC78`, 19 Dateien). Es liegt
unverändert unter `research/atas-pulse-guard/original-codex-1.0.0/`. Die technisch korrigierte Fassung **1.1.0** liegt im
Ordnerstamm (`Core/`, `Adapter/`, `Tests/`, `parity/`).

> **Nicht verwechseln:**
> - **PULSE R5 Guard 125** stammt von Codex: R5 „V“ aus PR #30 plus Guard-Sizing. Das ist diese Datei.
> - **PULSE 24** stammt von Claude: Familien S1–S6, Research, Tranche 1 ohne Edge (`docs/pulse24/`).
>
> Beide sind getrennte Versionen und werden getrennt geführt.

## Handelsregeln (unverändert gegenüber Codex 1.0.0)

- **Markt:** MNQ-Front-Monat laut CME-Rollkalender, M1. Entscheidung am Kerzenschluss, Signal höchstens 5 s alt.
- **Fenster:** London 08:00–10:55 UK, New York 09:30–11:55 ET, danach Close-out. Es gibt keine Asia-Regeln.
- **Level:** POC der NY-Session des vorigen Wochentags. Nötig sind 150 vollständige Minuten, und die Footprint-Summe muss dem
  Kerzenvolumen entsprechen.
- **Setups:**
  - A: Berührung und Rückeroberung der POC-Zone (±1 Tick).
  - B: Bruch mit Retest.
  - Bestätigung über den Schlusskurs. Orderflow-Zeichen sind nur Info; es gibt keinen Delta-Zwang.
- **Stop und Ziel:** Strukturstop 1 Tick jenseits des Extrems seit der Berührung. Ziel 2 R ab dem Durchschnittsfill, OCO.
- **Größe:** `min(5, floor(min(125, 250 + Netto) / ((Stopabstand + 6 Ticks Reserve) · 0,5 + 1 USD)))`. Der Adapter nimmt zusätzlich
  den ungünstigeren Wert aus Minuten-Open und letztem Trade. Kein Nachkauf.
- **Tagesgrenzen:** höchstens 10 Einstiege, davon 3 in London. Ab +350 oder −250 USD realisiert keine neuen Trades. Eine Position
  gleichzeitig. Pause bis zur übernächsten Minute nach einem Ausstieg.

Diese Strategie ist **keine** validierte Tick- oder 4RxV-Strategie. Grundlage ist eine Studie auf M1-Footprints (206 Tage, Januar bis
November 2026).

## Technisches Audit 1.0.0 → 1.1.0

Im Audit wurden Codex 1.0.0, PR #30 und die Studie in `research/pulse-r5` gegenübergestellt und die Adapterannahmen gegen echte
B/R0-Telemetrie aus ATAS geprüft. Korrigiert wurden **nur technische Fehler**; die Handelslogik ist unverändert.

| # | Prüfpunkt | Befund 1.0.0 | 1.1.0 |
|---|---|---|---|
| 1 | Anchor.cs/Levels.cs = PR #30 | zeichengleich | unverändert |
| 2 | Sizing = Studie „Account Guard“ (3+3 Ticks) | identisch | unverändert |
| 3 | Rolltag | Adapter handelte am Rolltag mit dem Profil des alten Kontrakts; die Studie handelt dort nicht (16.03.2026: +2 Trades) | POC am Rolltag = 0 (wie Studie) |
| 4 | Orderflow-Zeichen | LB/LA/HB/HA immer 0 → immer „0/3“ | aus Footprint (Bid/Ask je Preis) |
| 5 | Halt-Latch | `HaltReason` wurde in OnRejected/OnCanceled gesetzt und durch CloseAll überschrieben | `HaltAfter ??=` vor CloseAll |
| 6 | Kurze Datenstockung | entschärfte bis zum nächsten Tag (neu scharf schalten nötig) | weiche Sperre, Freigabe bleibt, Einstiege pausieren |
| 7 | Beobachtung ohne Freigabe | kein Journal | `observe/runs/<run>/events.jsonl` (Fenster, Signal, Entscheidung, scharf/entschärft) |
| 8 | Unklarer Vorlauf | `Restore()` ungenutzt → dauerhafter Fault | flach und ohne P5-Orders: Tagessperre und Datei umbenannt (nie gelöscht); sonst weiter gesperrt |
| 9 | Fault zurücksetzen | nie | beim bewussten Scharfschalten, wenn flach |
| 10 | Telemetrie | nur Kurzstatus | `status.json` Schema `pulse-guard-status/1`: Prüfungen, Bedingungen, Seiten, Limits, Position mit Schutzorder-Zuständen, Plan, Uhrabweichung |
| 11 | Ist-Risiko nach Fill | nicht protokolliert | Ereignis `risk-actual` |
| 12 | Begründungen der Größe | keine | `Risk.Why()` (Budget, Limit, Pause, Sperre) |
| 13 | Footprint ≠ Kerzenvolumen | still | Zähler `fpMismatch`, Ersatzweg |
| 14 | Testprojekt | net10 (lokal kein SDK 10) | net8 |
| 15 | Installer | ohne Sicherheitsabfrage | `-BuildOnly`, SHA256, Abbruch wenn frischer Status scharf/nicht flach, Hinweis bei laufendem ATAS |
| 16 | Sperrdatei | gemeinsam mit B/R0 (`order-instance-<sim-hash>.lock`) | unverändert → B/R0 und PULSE schließen sich pro Sim-Konto aus |
| 17 | Freigabe | Häkchen „Einstiege erlauben“ + Feld „Freigegebenes ATAS-Sim-Portfolio“ = Konto-ID | unverändert (nur bewusst in ATAS) |
| 18 | Signalalter | max. 5 s | unverändert |
| 19 | Close-out | Fensterende | unverändert |
| 20 | Kalender | eingebettetes `rolls.json`, zeitlich begrenzt | unverändert (ab Ablauf fail-closed) |

Weitere geprüfte und unverändert übernommene Punkte sind Ordersteuerung (Controller-Kopie von B/R0 mit Tag-Präfix „P5:“),
Gebührenmodell (1 USD Roundturn), Teilfills und OCO-Mengen-Nachführung. Die Rückrechnung von Netto aus eigenen Fills prüfen die
Kern-Checks 1–18 von Codex. Diese 18 Kernprüfungen **ersetzen keine echte ATAS-Abnahme**.

## Parität (Kern gegen Studie)

Geprüft mit `research/atas-pulse-guard/parity/`: Derselbe Kern wie im Adapter lief auf den Studienkerzen (74 016 M1-Zeilen, privat
unter `F:\FOB-Alpha\pulse-guard-parity`), mit kontengleicher Ein- und Ausstiegssimulation gegen `Guard-125-<slip>.json`.

| Kern | Slip 1 | Slip 2 | Slip 3 |
|---|---|---|---|
| Codex 1.0.0 | – | 107/107 identisch + **2 zusätzliche** Trades am Rolltag 16.03.2026 (−87,50 / −121,50) | – |
| 1.1.0 | 106/106 identisch | 107/107 identisch | 107/107 identisch |
| Netto (USD) | 4001,50 | 3449,50 | 3405,50 |
| Max. DD (USD) | 677 | 701 | 725 |

Die Studie wurde unabhängig reproduziert: Guard-125 bei 2 Ticks ergibt 107 Trades, 3449,50 USD netto, DD 701 USD, ohne die besten
5 Tage 1911,50 USD.

## Vergleich PULSE 24 (Claude) ↔ PULSE R5 Guard 125 (Codex)

| | PULSE 24 | PULSE R5 Guard 125 |
|---|---|---|
| Einstieg | sechs Familien S1–S6 (24h, verschiedene Ereignisse) | NY-Vortags-POC: Berührung/Rückeroberung bzw. Bruch/Retest, Schlusskurs |
| Ausstieg | familienspezifisch | Strukturstop, 2 R, Close-out am Fensterende |
| Größe | fest je Familie | 1–5 MNQ aus 125 USD Planrisiko, Restbudget, 6-Tick-Reserve |
| Häufigkeit | viele Signale (24h) | ≈ 0,5 Trades je Tag (107 in 206 Tagen) |
| Profitabilität | DEV: PF Portfolio 0,76, alle Familien netto negativ, Holm p = 1,0 → **keine Edge** | Studie: 3449,50 USD netto (2 Ticks), ohne Top-5-Tage 1911,50 |
| Drawdown | – (verworfen) | 701 USD (2 Ticks) |
| Slippage | modelliert | 1/2/3 Ticks gerechnet, Guard-Reserve 3+3 |
| Daten | NQ 1m 24h (Kaggle), Footprint-Klasse C | M1-Footprints London/NY Januar–November 2026 |
| Datenqualität | Pfad D ohne Orderflow | Footprint je Minute; Reihenfolge innerhalb der Minute unbekannt |
| ATAS | nicht vorhanden (Research) | Adapter 1.1.0 gebaut, Sim-Freigabe nur manuell |
| Status | `RESEARCH_ONLY` | `atas-sim` (nicht scharf) |

### Kennzahlen im Vergleich (Backtests, nicht direkt vergleichbar)

Unterschiedliche Datensätze, Zeiträume und Kostenmodelle. Die Werte stehen nebeneinander, sind aber **nicht addierbar und nicht
direkt vergleichbar**.

| Variante | Quelle / Zeitraum | Trades | Trades/Tag | Netto USD | PF | Trefferquote | Max. DD USD | Slippage im Modell |
|---|---|---:|---:|---:|---:|---:|---:|---|
| PULSE R5 Guard-125-1 | M1-Footprint 2026, 206 Tage | 106 | ≈ 0,51 | 4001,50 | 1,83 | 50,0 % | 677 | 1 Tick |
| **PULSE R5 Guard-125-2** (Referenz) | dito | 107 | 0,52 | 3449,50 | 1,67 | 48,6 % | 701 | 2 Ticks |
| PULSE R5 Guard-125-3 | dito | 107 | ≈ 0,52 | 3405,50 | 1,64 | – | 725 | 3 Ticks |
| PULSE R5 V-125-3-0-2 | dito | 106 | ≈ 0,51 | 3519,50 | 1,72 | – | 754 | 3/0/2 Ticks |
| PULSE R5 Guard-150-2 | dito, 150 USD Planrisiko | 109 | ≈ 0,53 | 4739,50 | 1,77 | – | 861 | 2 Ticks |
| PULSE 24 S1 | NQ 1m 24h, 2023–06/2024 (DEV) | 1811 | – | −3068,50 | 0,84 | – | – | 0,5–1 USD |
| PULSE 24 S2 | dito | 1357 | – | −3473,50 | 0,78 | – | – | dito |
| PULSE 24 S4 | dito | 1544 | – | −2387,00 | 0,87 | – | – | dito |
| PULSE 24 S5 | dito | 650 | – | −1832,50 | 0,77 | – | – | dito |
| PULSE 24 S6 | dito | 1911 | – | −3399,00 | 0,72 | – | – | dito |
| **PULSE 24 Portfolio** | dito | 1908 | 4,94 | −3660,50 | 0,76 | – | 3879 | dito |
| Referenz B/R0 (P0) | Tick-Backtest 2026, 448 Sessions | 172 | – | 4386 | – | – | – | 1 Tick |
| Referenz P1 Short Only | dito | 86 | – | 4553 | – | – | – | 1 Tick |

Guard-125-2 im Detail: 60 aktive Tage von 206, 52 London-Trades, Ø 2,25 MNQ, Ø Gewinner +165,9 USD, Ø Verlierer −94,1 USD,
größter Verlust −120 USD. Ohne die fünf besten Tage bleiben **1911,50 USD**. Der Ertrag hängt also stark an wenigen Tagen.

### Risikomanagement

| | PULSE 24 | PULSE R5 Guard 125 |
|---|---|---|
| Risiko je Trade | fest je Familie | 125 USD Planrisiko inkl. 6-Tick-Reserve und 1 USD Roundturn |
| Kontrakte | fest | 1–5 MNQ, aus Restbudget berechnet (`Risk.Size`) |
| Tagesverlust | 60 USD Tageslimit | −250 USD, danach gesperrt |
| Tagesziel | – | +350 USD, danach gesperrt |
| Trades je Tag | – | max. 10, davon max. 3 in London |
| Fenster | 24h | London 08:00–10:54, NY 09:30–11:54 Ortszeit, danach Close-out |
| Nach Datenlücke | – | kein Nachholen von Signalen (fail closed) |

**Grenzen:** Die R5-Studie wurde auf bereits verwendeten Tagen entwickelt. Sie ist kein Out-of-Sample-Beweis, und echte Sim-Fills
fehlen noch.
