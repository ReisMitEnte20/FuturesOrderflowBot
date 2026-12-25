# GENESIS Studie 26 – Ergebnis DEV (durchgefallen)

Protokoll: [STUDY26_PROTOKOLL.md](STUDY26_PROTOKOLL.md) (eingefroren als STUDY26-v1, Commit `8f783809`). Forschung, nur lesen,
keine Orders. Reservierte Zeiträume wurden nicht gelesen. MNQ, 1 Kontrakt, Kosten aus `config/`.

## Kurzfassung

- **Durchgefallen in der Auswahl:** Auf DEV-A (2021–2022, 505 Tage) erreicht keine der 32 Konfigurationen
  trades ≥ 150 bei PF(S1G) ≥ 1,10. Alle 4 Familien scheiden aus; es gibt keine Bestätigung auf DEV-B.
- **Diagnose DEV-A gegen DEV-B (2023-01..2024-06, 381 Tage):** Die beiden Blöcke laufen gegeneinander.
  - Rangkorrelation Netto A↔B je Familie: ANY-ANY −0,74, ANY-TREND −0,94, CONF2-ANY −1,00.
  - Was auf A gut aussieht, ist auf B schlecht, und umgekehrt.
- **Nach Jahren** ist 2022 in allen Varianten negativ, 2023/2024 sind die Varianten mit 60-min-Haltedauer positiv. Jede Konfiguration
  hat mindestens ein negatives Jahr. Das ist Regime-Abhängigkeit bzw. Zufall, kein stabiler Vorteil.
- Register: 4 Familieneinträge (`STUDY26/*`, alle `pass: false`), Register-Läufe 118 → 122.

## Was getestet wurde

Kontext-Retest von außen (Vortag, Overnight, Vorwoche, VWAP, HVN 1 Tag/4 h/60/30/15 min, LVN) → Heavy Absorption in der Zone →
Live-Delta-Flip in den Folgekerzen a+1..a+3 (Min-Delta ≤ −Q, Delta ≥ F, 4RxV-Kerze grün; Short gespiegelt) → Markt +100 ms.
VPOC-Meidung immer an, Stop am Flip-Kerzen-Extrem − 4 Ticks.

Retest-Ereignisse über ganz DEV:

| Quelle | Ereignisse |
|---|---|
| H15 | 126.056 |
| H30 | 69.321 |
| LVN | 50.947 |
| H60 | 38.253 |
| PD | 17.745 |
| VWAP | 7.889 |
| ON | 5.435 |
| H240 | 4.910 |
| PW | 4.166 |
| H1440 | 842 |

## Auswahl auf DEV-A (S1G)

| Konfiguration | Trades | PF | Netto USD |
|---|---:|---:|---:|
| ANY·TREND·0.4·POS·R2 | 116 | 1,30 | +355,92 |
| ANY·TREND·0.6·Q25·R2 | 50 | 1,54 | +310,50 |
| ANY·TREND·0.4·Q25·R2 | 111 | 1,19 | +238,32 |
| CONF2·ANY·0.4·POS·R2 | 107 | 1,19 | +231,84 |
| CONF2·TREND·0.4·POS·R2 | 29 | 1,72 | +229,48 |
| … | | | |
| ANY·ANY·0.4·POS·R2 (meiste Trades) | 352 | 0,93 | −301,26 |
| ANY·ANY·0.4·POS·T60 | 345 | 0,73 | −1.500,10 |
| ANY·ANY·0.4·Q25·T60 (schlechteste) | 334 | 0,68 | −1.721,92 |

- Nur die 8 ANY-ANY-Varianten haben ≥ 150 Trades, und alle sind negativ.
- Mit Tagestrend (K02-Anteil ≥ 2/3) und Ziel 2R ist alles positiv, aber jede Variante liegt unter 150 Trades.

## Diagnose: DEV-A gegen DEV-B

Laut Protokoll ist diese Diagnose kein Gate. Sie zeigt aber, warum eine Auswahl auf A nicht trägt.

| Konfiguration | A Trades / PF / Netto | B Trades / PF / Netto |
|---|---|---|
| ANY·ANY·0.4·POS·T60 | 345 / 0,73 / −1.500 | 197 / 1,45 / +1.314 |
| ANY·ANY·0.4·POS·R2 | 352 / 0,93 / −301 | 200 / 0,96 / −90 |
| ANY·TREND·0.4·POS·R2 (A-Bester) | 116 / 1,30 / +356 | 57 / 0,84 / −132 |
| ANY·TREND·0.4·POS·T60 | 114 / 1,03 / +48 | 57 / 1,82 / +716 |
| CONF2·ANY·0.4·POS·T60 | 107 / 0,62 / −670 | 65 / 2,45 / +1.224 |
| CONF2·ANY·0.4·POS·R2 | 107 / 1,19 / +232 | 65 / 1,46 / +342 |

Nach Jahr und Richtung (S1G, Netto USD; zur Erklärung, nicht zur Auswahl):

| Konfiguration | 2021 L / S | 2022 L / S | 2023 L / S | 2024H1 L / S |
|---|---|---|---|---|
| ANY·ANY·0.4·POS·T60 | +135 / −347 | −750 / −538 | +577 / +204 | +208 / +324 |
| ANY·TREND·0.4·POS·R2 | +189 / +167 | −29 / +28 | −132 / +48 | +37 / −84 |
| ANY·TREND·0.4·POS·T60 | +72 / +228 | −142 / −111 | +384 / +316 | +100 / −84 |
| CONF2·ANY·0.4·POS·T60 | +188 / −274 | −184 / −400 | +216 / +152 | +326 / +530 |

Lesart:
- 2022 (Bärenmarkt, hohe Volatilität) zerstört jede Variante.
- 2023/24 tragen die 60-min-Varianten.
- Die Stichproben je Jahr und Seite sind klein (oft 10–90 Trades), PF-Sprünge dieser Größe sind bei solchen Mengen auch durch
  Zufall erklärbar.

## Konsequenz

- Studie 26 ist abgeschlossen und durchgefallen. Kein Parameter wird nachträglich geändert.
- Vor dem Erzeugen dieses Berichts wurde **Studie 27** eingefroren (STUDY27-v1, Commit `539b0063`). Sie basiert auf der
  DEV-A-Beobachtung „nur mit Trend“. Diese Diagnose lässt für Studie 27 wenig erwarten: Die T67+R2-Konfigurationen sind auf DEV-B
  negativ. Studie 27 läuft trotzdem unverändert nach ihrem Protokoll.
- Eine neue Hypothese aus dieser Diagnose („nur Trend-/Regime-Phasen wie 2023/24“) ließe sich auf DEV nicht mehr sauber bestätigen,
  denn DEV-B ist jetzt angesehen. Saubere Wege:
  1. ein anderer Markt (ES, Daten laden gerade), als echte Außenprobe,
  2. VAL 2H2024, nur mit ausdrücklicher Freigabe.
