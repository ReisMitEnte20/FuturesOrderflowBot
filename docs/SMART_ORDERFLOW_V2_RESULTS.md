# Smart Orderflow V2 – Adaptive POI Trader · Ergebnis (2026-12-06)

Regeln, Parameter, Versuchsplan (22 Konfigurationen) und Auswahlkriterien wurden **vor dem ersten Lauf** in
[SMART_ORDERFLOW_V2_RULES.md](SMART_ORDERFLOW_V2_RULES.md) festgelegt und danach nicht verändert (keine nachträgliche Parametersuche).

- **Lauf:** `ofv2-20261206-201634` – alle 448 Sessions (228 London, 220 New York), 02.01.–24.11.2026, 1 MNQ, max. 1 Position, Gebühren 0,39 USD/Seite (Beispielprofil aus `config/`), 1 Tick Slippage je Fill.
  Dashboard: `http://127.0.0.1:5899/backtesting?view=results&v2=ofv2-20261206-201634`
- **Daten:** lokale 1m-Kerzen + 1m-Original-Footprint (0 fehlende Footprint-Minuten), 0 € neue Daten. 14 956 Signale, 29 111 Zonen.
- **Kein Holdout:** Dieselben 448 Sessions wurden schon für ≥ 1 943 frühere Zellen benutzt (POI-Momentum 1 628, Smart POI 260, Scalper 35, Fehlausbruch 20).
- **V1-Gegenprobe:** S1 NY POC mit dem Original-Simulator und dem neuen V2-Simulator: **identisch**, 142 Trades, +3 880,74 USD.
- **Nicht verfügbar:** 4RxV-Ausführung (keine echten Ticks → nicht simuliert); Vortageshoch/-tief und Globex-Tagesprofil (nur London-/NY-Fenster aufgezeichnet).
  Heavy Absorption/HVN kamen aus dem lokal vorhandenen privaten Modul (`A:\Projects\FOB-private`). Ohne Modul gelten sie als „n. a.“, nie als „nein“.

## Ergebnistabelle (gemeinsames Konto London + NY, Primärausstieg, sequenziell)

Spalten:

- **1/2/3 T:** Netto bei 1, 2 oder 3 Ticks Slippage je Fill.
- **−5 / −10 Tage:** Netto ohne die 5 bzw. 10 besten Handelstage.
- **MC-Verlust:** Verlustwahrscheinlichkeit im Block-Bootstrap über Handelstage, 10 000 Läufe.
- **Drittel:** Netto je Zeitdrittel.
- **Holm:** Holm-korrigierter p-Wert über die 22 Konfigurationen.
- **ok:** alle 7 Kriterien erfüllt.

| # | Konfiguration | Trades | Brutto | Netto (1 T) | 2 T | 3 T | PF | Max. DD | Erw./Trade | −5 Tage | −10 Tage | MC-Verlust | Drittel | Holm | ok |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|:-:|
| 1 | S1 NY POC (= V1) | 142 | 4 519 | **3 881** | 3 735 | 3 705 | 1,87 | 476 | 27,3 | 1 839 | 713 | 0,2 % | 547 / 1 208 / 2 125 | 0,048 | ✓ |
| 2 | S1 NY VAH | 145 | −42 | −214 | −691 | −758 | 0,96 | 936 | −1,5 | −1 660 | −2 308 | 58 % | −335 / −129 / 249 | 1 | – |
| 3 | S1 NY VAL | 149 | −71 | −373 | −438 | −600 | 0,94 | 1 810 | −2,5 | −1 882 | −2 806 | 61 % | 1 035 / −934 / −473 | 1 | – |
| 4 | S1 London POC | 118 | −834 | −980 | −1 143 | −1 199 | 0,82 | 1 702 | −8,3 | −2 470 | −3 204 | 80 % | −577 / −304 / −98 | 1 | – |
| 5 | S1 London VAH | 122 | −1 363 | −1 564 | −1 670 | −1 723 | 0,71 | 1 923 | −12,8 | −2 309 | −2 839 | 95 % | 57 / −1 018 / −604 | 1 | – |
| 6 | S1 London VAL | 106 | −759 | −886 | −930 | −974 | 0,80 | 1 276 | −8,4 | −2 176 | −2 769 | 80 % | −82 / −6 / −797 | 1 | – |
| 7 | S2 Absorption Trap voll | 195 | −38 | −438 | −583 | −660 | 0,81 | 501 | −2,2 | −896 | −1 181 | 88 % | −157 / 33 / −314 | 1 | – |
| 8 | S2 nur HA | 445 | −74 | −864 | −1 258 | −1 601 | 0,84 | 1 174 | −1,9 | −1 506 | −1 925 | 92 % | −56 / 31 / −840 | 1 | – |
| 9 | S2 nur Divergenz | 1 688 | 1 032 | −1 705 | −3 156 | −4 379 | 0,92 | 2 045 | −1,0 | −2 742 | −3 483 | 92 % | −1 078 / −62 / −566 | 1 | – |
| 10 | S3 Trend Continuation alle | 1 000 | 188 | −1 456 | −2 239 | −2 566 | 0,93 | 2 146 | −1,5 | −2 491 | −3 228 | 86 % | −375 / −633 / −448 | 1 | – |
| 11 | S3 VWAP | 308 | −681 | −1 222 | −1 355 | −1 323 | 0,81 | 1 539 | −4,0 | −1 947 | −2 406 | 95 % | −75 / −702 / −445 | 1 | – |
| 12 | S3 HVN | 503 | −234 | −1 232 | −1 742 | −2 029 | 0,88 | 1 525 | −2,5 | −2 011 | −2 645 | 90 % | −262 / −276 / −693 | 1 | – |
| 13 | S3 Ausbruch-Retest | 641 | 1 430 | 547 | −259 | −544 | 1,04 | 735 | 0,8 | −356 | −1 099 | 31 % | 74 / −40 / 513 | 1 | – |
| 14 | S4 Breakout Acceptance voll | 384 | −835 | −1 386 | −1 652 | −2 006 | 0,78 | 1 534 | −3,6 | −2 120 | −2 598 | 97 % | −724 / −362 / −300 | 1 | – |
| 15 | S4 ohne Volumen | 2 371 | −1 175 | −4 713 | −6 531 | −8 978 | 0,88 | 4 996 | −2,0 | −6 782 | −7 861 | 99 % | −2 494 / −837 / −1 383 | 1 | – |
| 16 | S4 ohne Delta | 393 | −702 | −1 267 | −1 540 | −1 902 | 0,80 | 1 530 | −3,2 | −1 981 | −2 488 | 96 % | −738 / −362 / −166 | 1 | – |
| 17 | S1 V1 nur Seitwärts | 19 | −24 | −46 | −53 | −60 | 0,93 | 300 | −2,4 | −633 | −432 | 55 % | −37 / −110 / 102 | 1 | – |
| 18 | S2 voll nur Seitwärts | 29 | 180 | 1 | −69 | −36 | 1,00 | 122 | 0,1 | −286 | −330 | 52 % | −60 / 18 / 44 | 1 | – |
| 19 | S3 nur Trend in Richtung | 325 | −617 | −1 200 | −1 367 | −1 407 | 0,83 | 1 334 | −3,7 | −1 996 | −2 535 | 94 % | −810 / 166 / −556 | 1 | – |
| 20 | S4 nur Trend/Vol.-Ausbruch | 133 | −116 | −318 | −406 | −609 | 0,87 | 490 | −2,4 | −924 | −1 267 | 77 % | −179 / −165 / 26 | 1 | – |
| 21 | **Router** (Regime → Strategie) | 473 | −328 | **−1 237** | −1 522 | −1 717 | 0,87 | 1 460 | −2,6 | −2 179 | −2 885 | 90 % | −861 / 26 / −402 | 1 | – |
| 22 | **Portfolio ohne Regime** (1+7+10+14) | 1 508 | 4 286 | **1 619** | 244 | −476 | 1,06 | 1 755 | 1,1 | −534 | −1 797 | 22 % | −230 / 266 / 1 582 | 1 | – |

Mehrfachtest:

- Bonferroni über die Gesamthistorie (1 965 Zellen) ergibt für **jede** Konfiguration p = 1,00.
- Bootstrap-Reality-Check der besten Zelle (V1): p = 0,053.

## Die 10 Antworten

1. **Ist main sicher?**
   - Ja. `main` steht unverändert auf `25d67114`, gesichert mit dem Tag `checkpoint/pre-smart-orderflow-v2` und einem Backup in `A:\Projects\FOB-backups\2026-12-06-pre-smart-orderflow-v2`.
   - V2 liegt nur auf `feature/smart-orderflow-v2`. Kein Merge nach `main`, kein Push.

2. **Beste Strategie?**
   - Weiterhin **NY POC Reaction V1** (+3 881 USD, PF 1,87, DD 476). Sie ist die einzige Konfiguration, die alle sieben Kriterien erfüllt. Da sie auf denselben Daten gefunden wurde, ist das kein neuer Nachweis.
   - Unter den neuen Strategien ist **keine** überzeugend. Am nächsten kommt S3 Ausbruch-Retest: +547 bei 1 Tick, aber −259 bei 2 Ticks, ohne die 5 besten Tage −356, Holm 1.

3. **Warum?**
   - S2, S3 und S4 haben **brutto kaum Vorteil**. Router brutto −328, S4 brutto negativ, S3 brutto +188 bei 1 000 Trades (0,19 USD je Trade).
   - Gebühren und 1 Tick Slippage fressen das vollständig auf. Mehr Bedingungen (Orderflow, Zonenqualität) reduzieren die Trade-Zahl, verbessern die Erwartung aber nicht.
   - Der Vorteil von V1 hängt an genau einem Level (Vortags-NY-POC). Die übrigen Profil-Level sind alle negativ, die London-Level deutlich.

4. **In welchen Regimes?**
   - Die Regime-Hypothese ist **widerlegt**.
   - 54 % aller Minuten fallen in „Unklarer Markt“. Dort liegen 80 der 142 V1-Trades mit +2 761 USD.
   - Mit dem Regime-Filter schrumpft V1 auf 19 Trades / −46. Die herausgefilterten V1-Trades bringen +4 043.
   - Router −1 237 statt Portfolio +1 619.
   - Beschreibend, also nicht handelbar: S3 verdient nur im Regime „Seitwärts“ (+1 033), verliert aber gerade im Trend, für den die Strategie gedacht ist.

5. **Welche POIs bringen Mehrwert?**
   - Nur der **Vortags-NY-POC**: S1 Quelle „vor-ny“ +2 060, „vor-london“ −3 975.
   - Beschreibend auffällig:
     - Bei S1 und S2 sind Zonen mit ≥ 3 unabhängigen Quellen besser als Einzelquellen (S1: +3,46 vs. −3,39 USD je Trade; S2: +2,39 vs. −5,36).
     - Bei S3 und S4 ist kein solches Muster zu sehen.
   - Beides wurde nachträglich festgestellt und wäre erst auf neuen Daten zu prüfen.

6. **Welche Indikatoren sind überflüssig?**
   - **Exhaustion** und **Aggressiv ohne Fortschritt** lösen praktisch nie aus (0–4 Fälle).
   - **Heavy Absorption** ist bei S1 und S3 kaum vorhanden (0 bzw. 2 Fälle mit „ja“).
   - **HVN in der Zone** ist bei S1, S3 und S4 neutral bis negativ.
   - **Delta- und CVD-Divergenz** sind bei S1 negativ.
   - S2 nur HA und S2 nur Divergenz sind beide negativ. Die volle S2 ist nicht besser.
   - Beschreibend auffällig: Bei V1-Trades gehen Momentum-Shift (+41,8 vs. −1,2 USD je Trade) und Stacked Imbalance (+45,4 vs. +6,7) mit besseren Trades einher. Das beruht auf nur 146 Trades und wurde nachträglich festgestellt. Es ist eine Hypothese, kein Filter.

7. **Welcher Ausstieg verbessert?**
   - Bei identischen Einstiegen bringt für V1 das **strukturelle Trailing** +4 524 statt +3 997 (unabhängig) bzw. +4 423 statt +3 881 (sequenziell). Der Drawdown steigt dabei auf 890 statt 476.
   - T10 hat den besten PF (2,11), aber weniger Netto.
   - Kein Ausstieg macht eine negative Strategie belastbar positiv. Bestwert ist S3 Ausbruch-Retest mit T10: +571 bei PF 1,05.
   - Der Ausstieg an der Gegenzone ist bei S1 schlecht: Nur 26 von 146 Signalen haben ≥ 1R Raum.
   - Kennzahlen bei V1:
     - Ø MFE 2,36 R.
     - 1R wird bei 60 % der Trades erreicht, 2R bei 40 %, nach im Median 5 bzw. 10 Minuten.
     - Trailing kostet 3 Gewinner und verhindert 5 Verluste.
   - Ergebnis: Trailing für V1 ist eine Hypothese für neue Daten, keine Änderung an V1.

8. **Reales Verlustrisiko?**
   - Historisch, mit 1 MNQ:
     - V1 hat einen maximalen Drawdown von 476 USD.
     - Die Verlustwahrscheinlichkeit im Monte Carlo (Block-Bootstrap) liegt bei 0,2 %. Sie gilt aber nur innerhalb dieser Stichprobe.
   - Konzentration:
     - Die besten 10 % der Tage liefern 71 % des V1-Gewinns.
     - Ohne die 10 besten Tage bleiben +713 USD.
   - Das echte Risiko ist der **Selektionsbias**:
     - Bonferroni über die Historie ergibt p = 1,0.
     - Der Reality-Check ergibt p = 0,053.
   - Ein Vorteil auf neuen Daten ist **nicht** belegt.
   - Die Beispiel-Risikomodelle sind ausdrücklich nicht Ihre Einstellungen:
     - Beispiel A (V1): +5 179 bei DD 821, maximal 3 MNQ.
     - Beispiel B mit ATR-Stop (V1): +1 612 bei DD 652. Der ATR-Stop ist also schlechter als der Strukturstop.

9. **Portfolio vs. V1?**
   - V1 allein ist in jeder Hinsicht besser als das Portfolio.
   - Portfolio: +1 619 bei DD 1 755 und 1 508 Trades, nicht robust (2 Ticks +244, 3 Ticks −476). Sein Gewinn stammt fast ganz aus den V1-Trades (Tageskorrelation 0,71).
   - Router: −1 237.

10. **Was funktioniert nicht?**
    - S2 Absorption Trap in allen 3 Varianten.
    - S3 in 3 von 4 Varianten; Ausbruch-Retest ist nur bei 1 Tick positiv.
    - S4 in allen 3 Varianten.
    - Alle Regime-Filter und der Router.
    - Alle London-Profil-Level sowie NY VAH/VAL.
    - Der ATR-Stop im Vergleich zum Strukturstop.
    - Ein Ausstieg an der Gegenzone bei S1.

## Sensitivität (beschreibend)

- **S2 Swing-Toleranz 0,15 / 0,35:** −474 / −464 (Basis −438).
- **S3 Pullback-Fenster 2 / 4 Kerzen:** −1 644 / −1 691 (Basis −1 456).
- **S4:**
  - Volumenfaktor 1,25 / 1,75: −1 779 / −1 275.
  - Raum 1,0 / 2,0 R: −1 656 / −1 086 (Basis −1 386).
- **Router:**
  - Regime-Steigung 0,10 / 0,20: −1 640 / −966.
  - relVol 1,5 / 2,1: −914 / −884 (Basis −1 237).

Keine Nachbarvariante wird positiv. Das Ergebnis hängt also nicht an einem unglücklich gewählten Parameter.

## Replay-Beispiele (alle neu berechnet und gegen den gespeicherten Trade geprüft: konsistent)

Basis: `http://127.0.0.1:5899/backtesting?view=replay&v2=ofv2-20261206-201634&v2tab=journal`, dann:

- V1 bester Trade 25.06. NY +464: `&v2c=s1-ny-poc&v2s=8161`
- V1 schlechtester Trade 06.11. NY −217, Seitwärtsmarkt: `&v2c=s1-ny-poc&v2s=14241`
- S2 voll Gewinner 31.03. NY +141, unklarer Markt: `&v2c=s2-voll&v2s=4125`
- S2 voll Verlierer 01.10. London −44, Volatilitätsausbruch: `&v2c=s2-voll&v2s=12585`
- S3 Ausbruch-Retest Gewinner 09.11. London +99, bullischer Trend: `&v2c=s3-retest&v2s=14298`
- S4 voll Gewinner 04.06. London +158, bärischer Trend: `&v2c=s4-voll&v2s=7118`

## Während der Arbeit gefundene und behobene Fehler

- **Look-ahead in der Zonenbeschreibung:** `V2Zone.InvalidatedAt` zeigte den späteren Ungültigkeitszeitpunkt bereits am Signal.
  - Gefunden hat ihn der Präfix-Invarianztest. Behoben vor dem ersten Lauf.
  - Der Wert wird jetzt nur gesetzt, wenn er vor der Signalkerze liegt; sonst steht dort der Regeltext.
- **Doppelte Signal-IDs in der Sensitivitätsrechnung:** Der erste Lauf brach ab. Jetzt laufen die IDs je Variante fortlaufend.
- **Beispiel B (ATR-Stop):** Der ATR-Wert wurde nicht an die Simulation weitergereicht, jedes Signal war gesperrt. Behoben und neu gerechnet. Die Primärkennzahlen blieben unverändert.

## Grenzen

- **Kerzengenauigkeit:** Die Fills sind auf die 1m-Kerze genau. Berühren innerhalb einer Kerze sowohl Stop als auch Ziel, zählt der Stop. Eine Tick-Reihenfolge gibt es nicht.
- **Drawdown:** Er ergibt sich aus geschlossenen Trades und den Extremen der Kerzen.
- **Unabhängige Auswertungen:** Ausstiegs-, POI- und Indikatorauswertung simulieren jedes Signal einzeln, ohne Positionssperre. Primärkennzahlen sind sequenziell mit max. 1 Position.
- **R-Grenzen:** S2–S4 überspringen Signale mit R > 25 Punkten (Router: 253 Fälle).

## Nächster sinnvoller Schritt

Keine weitere Optimierung auf diesen 448 Sessions. Wenn es weitergeht:

- V1 unverändert auf **neuen** Sessions validieren, also auf Daten nach dem 24.11.2026.
- Die drei nachträglich gefundenen Hypothesen erst dort prüfen, vorab neu festgelegt:
  1. V1 mit strukturellem Trailing.
  2. V1 nur mit Momentum-Shift oder Stacked Imbalance.
  3. Zonen mit ≥ 3 unabhängigen Quellen.
