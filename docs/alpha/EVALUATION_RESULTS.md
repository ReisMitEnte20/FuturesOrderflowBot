# PROJECT ALPHA – Ergebnisse der Studien

Stand 2026-12-13 · Datenversion `a43d6e8dba26ad30` (448 MNQ-Sessions, 02.01.–24.11.2026) · Engine `alpha-engine-1` · 1 MNQ, 0,50 USD je Seite, 1 Tick Slippage, falls nicht anders genannt.
Alle Studien sind vor dem Lauf registriert (`<FOB_ALPHA_HOME>/runs/<ID>/prereg.json`); der Runner verweigert Läufe mit geänderter Registrierung.
**Kein Ergebnis ist eine Handelsfreigabe.** Beide Hälften (bis 31.08. / ab 01.09.) sind Forschungshistorie, kein Holdout.

## Reproduktion (Pflicht vor jeder Forschung)

`AlphaLab repro` → **alle Referenzwerte exakt**: Kandidaten V1 146 / OIP-P 34 (Slippage 1 und 2) Trade für Trade = Lauf e30-20261210-192233;
V1 142 Trades / 3.880,74 USD (0,39 USD/Seite) bzw. 3.849,50 (0,50), PF 1,87/1,86; B-R0 Flex 3 MNQ Tag 30 15/165, Tag 60 81/165, fair60 59/129 und
A-R0 je Start identisch mit e60-20261211-011303. Unabhängige Python-Reimplementierung (Research-Export) Trade für Trade identisch.

## ALPHA-001 – Richtungsasymmetrie (54 Versuche)

| Familie (beide Sessions) | beidseitig | nur Long | nur Short |
|---|---|---|---|
| NY POC V1 | 142 / 3.849,50 | 71 / 768,50 | 71 / 3.081,00 |
| OIP-P | 34 / 852,00 | 17 / −544,50 | 17 / 1.396,50 |
| B/R0 | 172 / 4.386,00 | 87 / 300,00 | 86 / 4.553,00 |

Short verdient in allen Familien mehr, aber der Long/Short-Unterschied ist nach Holm in **0 von 9** Tests signifikant (kleinstes Holm-p 0,09).
**Kein richtungsspezifischer Kandidat** (u. a. ist keine Ein-Richtungs-Variante in beiden Hälften robust besser als beidseitig).

## ALPHA-002 – Stop-/Ziel-Fläche (5.415 Versuche)

600 Zellen je Gruppe (Stop strukturell/fest 12–200 Ticks/ATR × 0,5–3 · Ziel 0,5–5R/fest 20–300 Ticks/ohne), 9 Gruppen, Auswahl nur im Training über stabile Nachbarschaften.

| Gruppe | Anteil positiver Zellen | PBO | Reality Check p | Ergebnis |
|---|---|---|---|---|
| V1 beidseitig | 68 % | 0,23 | 0,069 | verworfen (Prüfhälfte nicht besser als Strukturstop/2R) |
| V1 Short | 74 % | 0,28 | 0,066 | verworfen |
| B/R0 beidseitig | 59 % | 0,13 | 0,064 | **Forschungskandidat** 3× ATR14 / 2,5R – nicht belastbar |
| B/R0 Short | 72 % | 0,14 | 0,033 | verworfen (Prüfhälfte nicht besser) |
| OIP-P alle, B/R0 Long | 5–38 % | 0,23–0,65 | 0,13–0,50 | keine stabile Region |

Kandidat 3× ATR14 / 2,5R: 130 Trades / 4.432 USD vs. 4.386 (Training schlechter: 1.831,50 vs. 2.227), Prüfhälfte 2.600,50 vs. 2.159, 2 Ticks 4.290, Gebühr +50 % 4.367,
Deflated Sharpe ≈ 0 → **praktisch keine Verbesserung**. Diagnose der Referenz: 53,5 % Stop-outs, mittleres MFE 1,32R vs. realisiert 0,26R; Gewinner-MAE P50 0,42R / P90 0,84R
→ der Strukturstop ist nicht zu weit.

## ALPHA-003 – Positionsgröße für Lucid (252 Versuche)

Primärkennzahl: bestanden − verloren bis Tag 60 im fair60-Satz (129 Starts), Referenz je Gruppe R0 3 MNQ. Vorbedingung (1-MNQ-Netto > 0 bei 1 und 2 Ticks) für V1 und B/R0 erfüllt.

| Gruppe | gewählt | Score | Referenz 3 MNQ | Ergebnis |
|---|---|---|---|---|
| V1 · Flex (DLL 1.200) | 5 MNQ | 60 | 40 | Forschungskandidat |
| V1 · Flex ohne DLL | 5 MNQ | 64 | 40 | Forschungskandidat |
| V1 · Pro | 4 MNQ | 79 | 52 | Forschungskandidat |
| B/R0 · Flex | R1 500 USD | 68 | 59 | verworfen (2. Hälfte 40 vs. 45) |
| B/R0 · Flex ohne DLL | R1 500 USD | 68 | 59 | verworfen (2. Hälfte) |
| B/R0 · Pro | 15 MNQ | 80 | 63 | verworfen (2 Ticks, 2. Hälfte, Nachbarn) |

Einordnung: Die V1-Kandidaten schlagen **V1 mit 3 MNQ**, aber V1 5 MNQ Flex (60) ist praktisch gleich der installierten B/R0 3 MNQ Flex (59).
Die Leitern sind stark gezackt (z. B. V1 Flex 4/5/6/8 MNQ: 56/60/54/39) – 165 überlappende Starts, nicht überlappend nur ~8 unabhängige Fälle.
Verluste bis Tag 60 sind fast immer 0, weil das Konto-Veto zu riskante Einstiege sperrt; Größe kostet daher vor allem Bestehensgeschwindigkeit bzw. erzeugt Sperren, nicht Verluste.
Bei Flex 3 MNQ ändert die DLL 1.200 nichts (identische Zahlen); erst ab ~6 MNQ wirkt sie.

## ALPHA-006 – Funded-/Geldprognose → [FUNDED_RESULTS.md](FUNDED_RESULTS.md)

## ALPHA-008 – Breite Suche (10.003 Versuche, Latin Hypercube)

Raum: Familie × Session × Richtung × Stop (strukturell/fest/ATR) × Ziel (R/fest/ohne) × Break-even × Zeitlimit × Tageslimit.
6.978 von 10.000 Konfigurationen haben positives Gesamtnetto (die Signale tragen fast jede Ausführung) – das ist **kein** Beleg für eine bessere Variante.
Registrierte Auswahl (Pareto im Training, höchstes Netto/MaxDD): B/R0 nur Short · fest 133 Ticks · Ziel 3,2R · BE 0,75R · max. 1 Trade/Tag – Training 2.068 USD bei DD 142,
**Prüfhälfte nur 179 USD** (Referenz 2.159) → verworfen. Familie: Reality Check p 0,079, PBO 0,18, Deflated Sharpe 0,07 → **kein Kandidat**.

Beobachtung (nicht ausgewählt, nur Hypothese für den Vorwärtstest): die netto-stärksten Versuche sind fast alle B/R0 mit **ATR-Stop 2,2–2,75×** und Ziel 2–5R
(≈ 5.600–6.150 USD vs. 4.386, beide Hälften positiv). Das deckt sich mit dem ALPHA-002-Kandidaten (3× ATR / 2,5R). Ohne neue Daten bleibt es Data Snooping-verdächtig.

## ALPHA-004 – Literatur-Mechanismen (37 Mechanismen, 21 Familientests)

Regeln und Kriterien aus `mechanisms.json` vor jeder Rechnung registriert (Hash-geprüft). Ergebnis: **0 bestätigt** · 2 Hinweise (nur roh) · 16 verworfen ·
12 blockiert durch Daten (Kalender, Optionen, Orderbuch, ETF, Ganztag) · 7 nicht testbar (verweisen nur auf frühere Studien).
Stärkster Hinweis: Turn-of-Month, NY-Vormittag +76,5 Punkte ggü. übrigen Tagen (n = 39 vs. 181), p roh 0,031, Holm 0,64, gleiches Vorzeichen in beiden Hälften.
Mehrere Mechanismen zeigen deutlich die **Gegenrichtung** (z. B. VPIN-Spitzenquintil → kleinere statt größere 30-min-Range). DSR für B/R0 bei N = 15.826 Versuchen: 0,05.
Details: [ALPHA-004_MECHANISMS.md](ALPHA-004_MECHANISMS.md).

## ALPHA-007 – Indikator-Informationsgehalt (270 Tests)

46 kausale Merkmale × 3 Horizonte (5/15/30 min) × 2 Sessions, Rang-IC mit Tages-Block-Bootstrap: 12 Tests roh p < 0,05 (Zufall ≈ 14), **0 nach BH, 0 nach Holm**.
Größte |IC| ≈ 0,05 (Volatilität/Impact, London, 30 min). Orderflow-Merkmale (Delta, CVD, Stacked Imbalances, Absorption) |IC| ≈ 0,01–0,02 – nach Kosten nicht handelbar.
Details: [INDICATOR_CATALOG.md](INDICATOR_CATALOG.md).

## Gesamtbild

- Keine Variante ist nach den registrierten Regeln **belastbar besser als B/R0**.
- Shorts sind auffällig stärker, aber nach Korrektur nicht signifikant.
- Größere Positionen beschleunigen das Bestehen bei V1; bei B/R0 nicht robust.
- Weder Literatur-Mechanismen noch 46 Indikatoren liefern auf 1m-Daten der zwei Sessions einen Informationsgehalt, der die Korrektur übersteht.
- Nächster echter Erkenntnisgewinn kommt nur aus **neuen, ungesehenen Daten** (Vorwärtstest, Ganztags-Ticks).
