# Studie 22B — ORB-Basis ohne Filter: Robustheit 2019, Stress 2020 (keine Auswahl)

Vorab registriert und vor dem ersten Lauf eingefroren (`STUDY22B_PROTOKOLL.lock.json`, Version STUDY22B-v1).
Runner: `research/genesis-engine/study22b.py`, Tests: `test_study22b.py`. Die Tageslogik kommt unverändert aus `study22.py`
(eingefroren, STUDY22-v1).

## Warum diese Studie

Studie 22 (DEV 2021–2024H1) ist durchgefallen. Die Walk-Forward-Auswahl mit Kontextfiltern brachte OOS +857 USD bei PF 1,07;
2022 war negativ, und die Zufalls-p-Werte lagen bei 0,48–0,54.

Die beschreibende Tabelle derselben Studie zeigte etwas anderes. Das **einfache ORB ohne Filter** mit weitem Stop (S_VA) und
langem Halten (R2/EOD) war in vielen Varianten in allen vier DEV-Jahren positiv, auf beiden Seiten. Beispiel
OR15/RET/S_VA/R2: +1.896 / +2.798 / +3.795 / +1.193 USD, 529 Trades, maximaler Drawdown 2.506 USD je MNQ.

Das fiel erst **nach** Sichtung von DEV auf. Deshalb wird es hier auf Daten geprüft, die ORB nie gesehen hat: Registerblock
Y2019 (Zweck `robustness`) und Y2020 (Zweck `stress`). Diese Blöcke sind für die C02-Familie (C02X) verbraucht, für ORB aber
unbenutzt. VAL 2H2024 bleibt verschlossen; sie wird nur mit ausdrücklicher Freigabe des Nutzers geöffnet.

## Festgelegt vor dem Lauf

- **Daten:** MNQ 2019-05-06 bis 2020-12-31. Die ersten 20 Handelstage dienen nur dem Aufwärmen (Kontext braucht 20 Vortage).
- **Regeln:** wie Studie 22 (OR15/OR30; BRK/AGR/RET; S_POC/S_VA; Rauschfilter aus Vortagen), aber **ohne Kontextfilter**.
- **Ausstiege:** nur R2 und EOD. Die PT-Ziele bleiben weg, weil sie ein Training brauchen.
- **Varianten:** 12 Grundeinstellungen × 2 Ausstiege = 24. Alle werden berichtet; es wird nicht ausgewählt.
- **Hauptvariante (vorab):** **OR15 / RET / S_VA / R2**. Regel: die Variante ohne Filter mit dem höchsten DEV-Netto unter
  denen, die in allen 4 DEV-Jahren positiv waren.
- **Ausführung und Kosten:** wie Studie 22. fastexec, 100 ms Latenz, 1 Tick Slippage je Seite, 1 MNQ; S1G primär, S1 als Stresstest.

## Gate (Hauptvariante)

- Trades ≥ 60;
- Netto S1G > 0 und Netto S1 > 0;
- PF(S1G) ≥ 1,10;
- 2019 (Teiljahr) > 0 **und** 2020 > 0;
- Zufallsrichtung p < 0,10 (2.000 Durchläufe, Gegenrichtung je Trade mit gleichem Stop/Ziel);
- Block-Bootstrap der Tages-PnL p < 0,10;
- **Familie:** mindestens 15 der 24 Varianten mit Netto S1G > 0.

**Besteht:** Das ORB-Basis-Muster gilt als Kandidat. Nächster Schritt wäre ein eigenes, eingefrorenes Protokoll für VAL 2H2024
(nur mit Freigabe des Nutzers), danach Paper-Forward. **Fällt durch:** Die ORB-Familie gilt auf MNQ als nicht belegt.

## Grenzen

- **Kein frischer Test für die Familie:** Die 24 Varianten wurden nach Sichtung von DEV festgelegt; nur Y2019/Y2020 sind für
  ORB frisch. 2020 (COVID) ist ein Ausnahmejahr und liegt deshalb im Block „Stress“.
- **Großer Stop:** Der Stop an der Value Area ist weit (DEV-Median etwa 270 Ticks ≈ 135 USD je MNQ). Für ein Prop-Konto mit
  2.000 USD Trailing-Drawdown ist das mit mehreren Kontrakten kaum tragbar. Das wird im Ergebnis bewertet.
- Keine Orders, kein Scharfschalten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests (3):** 24 Varianten, Hauptvariante enthalten, Blockzwecke; Kennzahlen (S1G-Gutschrift, Jahre, Drawdown);
  synthetischer Report (eingepflanzte Hauptvariante besteht, Rauschen fällt durch).
- **Tageslogik:** unverändert aus Studie 22 (9 Tests, synthetischer Handelstag, Probelauf). Sie ist dort eingefroren und auf
  886 DEV-Tagen gelaufen.
