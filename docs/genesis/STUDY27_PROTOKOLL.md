# GENESIS Studie 27 – Studie 26 nur mit dem Tagestrend (vorab eingefroren)

Forschung, nur lesen. Keine Orders, kein Scharfschalten. Reservierte Zeiträume (VAL 2H2024, FINAL 2025, CMP 2026, FWD ≥ 2026-12-14)
werden nicht gelesen. Kosten und Tickwert kommen aus `config/`.

## Herkunft (ehrlich)

- Studie 26 (eingefroren als STUDY26-v1) hat die Auswahl auf DEV-A **nicht bestanden**: Keine Konfiguration hatte dort mindestens
  150 Trades bei PF ≥ 1,10.
- Beobachtung auf DEV-A (das ist der Explorationsblock):
  - Alle 8 Konfigurationen ohne Trendfilter (ANY-ANY) waren negativ, PF 0,63–0,93.
  - Mit Tagestrend (K02-Anteil ≥ 2/3) und Ziel 2R war alles positiv. Die beste Einstellung hatte aber nur 116 Trades
    (PF 1,30).
  - Ziel 2R war in jeder Trend-Konfiguration besser als der Zeitausstieg 60 min.
- **DEV-B von Studie 26 wurde vor dem Einfrieren dieser Studie nicht angesehen**: Der S26-Bericht wurde noch nicht erzeugt.
- Vor dem Einfrieren nur Anzahlen geprüft: S26-Setups auf DEV-A mit Trendanteil ≥ 50 % / 55 % / 60 % / 2/3 / 75 % sind
  174 / 163 / 147 / 129 / 104 (Flip 0.4|POS). Dabei wurden keine Ergebnisse (Netto/PF) dieser neuen Schwellen angesehen.

## Hypothese

Die Abfolge aus Studie 26 bleibt unverändert: Retest einer Kontextzone von außen → Heavy Absorption dort → Live-Delta-Flip mit
grüner/roter 4RxV-Kerze. Sie hat nur **mit dem Tagestrend** einen Vorteil. Der Tagestrend ist der Anteil der abgeschlossenen
RTH-Minuten mit Schluss auf der Handelsseite des RTH-VWAP, gezählt bis zur Entscheidung und mit mindestens 30 Minuten.

## Daten und Bausteine

- Setups: aus Studie 26 Phase 1 (`study26/days/*.pkl`), erzeugt vom eingefrorenen `study26.py`.
  - Enthalten sind: Kontext-Retest aller Quellen (PD, ON, PW, VWAP, HVN 1440/240/60/30/15, LVN), Absorption, Live-Flip,
    Flip-Kerzen-Extrem, Trendanteil.
  - Der Lauf prüft je Tag die Locks von Studie 26/14/15.
- Je Tag werden die Ticks neu geladen und daraus berechnet:
  - VPOC-Meidung (laufender RTH-POC ≤ 8 Ticks → kein Einstieg),
  - Stop (Flip-Kerzen-Extrem − 4 Ticks, Abstand 4..60),
  - Ausführung (fastexec: Markt 100 ms nach der Entscheidung, Slip 1, höchstens 15 Trades/Tag, flat 15:59).
- **Gleichheitsprüfung:** Die 4 Konfigurationen, die es schon in Studie 26 gab (T67 + R2), müssen je Tag exakt die
  gespeicherten S26-Trades ergeben. Sonst bricht der Lauf ab (fail closed).

## Grid (24 Konfigurationen, 4 Familien)

| Achse | Werte |
|---|---|
| Quelle | ANY · CONF2 (≥ 2 Kontextquellen am Setup) |
| Trend (Familie) | T50 (≥ 50 %) · T67 (≥ 2/3) |
| Flip | 0.4 POS · 0.4 Q25 |
| Ausstieg | R15 (Ziel 1,5R) · R2 (Ziel 2R) · R3 (Ziel 3R), jeweils max. 30 min |

Familien: ANY-T50, ANY-T67, CONF2-T50, CONF2-T67.

## Auswahl, Gate, Kontrollen (unverändert wie Studie 15/26)

- **Auswahl je Familie nur auf DEV-A (2021-01-01..2022-12-31, S1G):** trades ≥ 150 und PF ≥ 1,10, höchster Nettogewinn. Erfüllt
  keine Konfiguration das, scheidet die Familie aus.
- **Gate auf DEV-B (2023-01-01..2024-06-30) für die Auswahl:**
  - trades ≥ 100
  - PF(S1G) ≥ 1,10
  - Erwartung(S1G) > 0
  - Netto S1 > 0
  - Zufallsrichtung p < 0,10
  - kausales Timing-Placebo p < 0,10
  - Holm über die 4 Familien ≤ 0,20
  - kein negatives Jahr
  - Beta-Überschuss > 0 mit p < 0,10
  - Short nicht signifikant negativ
- **Mehrfachtests:** Die 24 Konfigurationen kommen zu allen vorher protokollierten hinzu (Deflated Sharpe mit N bekannt und
  N + 30).
- **Bestanden heißt nur:** Die Studie ist auf DEV ein Kandidat für die nächste Stufe (VAL nur mit ausdrücklicher Freigabe). Es
  ist keine Handelsfreigabe.

## Ablauf

1. `python -m study27 run --chunk k --chunks 4` → alle 24 Konfigurationen S1 auf DEV, mit Gleichheitsprüfung gegen Studie 26.
2. `python -m study27 select` → Auswahl auf DEV-A.
3. `python -m study27 confirm --chunk k --chunks 4` → S1/S2/Kontrollen der Auswahl auf DEV-B.
4. `python -m study27 report --log` → Gate, Diagnose (DEV-A gegen DEV-B), Register.

Das Ergebnis wird wie es ist berichtet, auch negativ.
