# Technischer Backtest „Gescheiterter Ausbruch mit Delta-Bestätigung“ V1 + Filter HVN / Heavy Absorption (Stand 02.12.2026)

Regel V1 bleibt unverändert. Ein unberührtes 5m-Level wird beim nächsten 5m-Schluss ersetzt; ein durchbrochenes bleibt für den laufenden
Kandidaten fixiert. Eine Regelinstanz (`FailedBreakoutDeltaSetup`) dient Beobachter und Backtest. Keine Live-Orders, keine Optimierung.

## Testmodell v1 (Annahme, keine optimierte Handelsregel)

- **Größe:** 1 MNQ, höchstens eine offene Position.
- **Signal und Einstieg:** Signal = Triggertrade. Einstieg als Marktorder frühestens beim nächsten Ereignis (Fillmodell der Tick-Engine).
- **Stop:** 1 Rohtick unter dem tiefsten (Long) bzw. über dem höchsten (Short) tatsächlich gehandelten Rohpreis der bestätigenden 1m-Kerze.
  Gruppierte Charttiefs/-hochs werden nicht verwendet.
- **Ziel:** 2R, R = |tatsächlicher Fill − Stop|.
- **Ausführung von Stop/Ziel:** Prüfung auf Rohtrades (Long: ≤ Stop / ≥ Ziel). Ausstieg als Marktorder beim nächsten Ereignis.
- **Einstieg verwerfen:** wenn der Stop beim möglichen Fill auf der falschen Seite liegt oder R = 0. Neuer optionaler `FillGuard` in Engine
  und Adapter; ohne Wächter ändert sich nichts.
- **Session-Close:** unverändert (SessionGate).
- **Profilwerte MNQ:** Tick 0,25 = 0,50 USD; Gebühr 0,39 USD je Seite; Slippage 1 Tick je Fill. Der Bericht zeigt die Werte des Laufs.

## Abnahme

| Fall | Handrechnung (vorher festgelegt) | Engine | |
|---|---|---|---|
| Long → Ziel (synthetisch) | Signal #13 20110,50 · Fill #14 20111,25 · Stop 20100,75 · R 10,50 · Ziel 20132,25 · Ausstieg #17 20132,75 · brutto 43,00 · Gebühren 0,78 · netto 42,22 | identisch (10/10 Felder) | ✓ |
| Short → Stop (synthetisch) | Signal #13 20095,75 · Fill #14 20094,75 · Stop 20108,25 · R 13,50 · Ausstieg #17 20109,25 · brutto −29,00 · netto −29,78 | identisch (10/10 Felder) | ✓ |
| Fill auf dem Stop (R = 0) | Einstieg verworfen mit Grund | identisch | ✓ |
| NY live 27.11. 14:44–14:55 (Basis und Filter) | 0 Kandidaten · 0 Trades · 0 Gebühren | 0 · 0 · 0; Bericht führt zur Level-Bilanz 14:55:00.011 | ✓ |

## Filter HVN + Heavy Absorption (Variante „Basis + HVN + Heavy Absorption“)

**Originale**
- Lokale DLLs per SHA-256 = deine Uploads:
  - HVN: `3b4514869c…d7b3`
  - Heavy Absorption: `121e261434…3f829`
- Aktiv auf MNQ 1m (Workspace „Trading321“, nur lesend geprüft):
  - Heavy Absorption: Lookback 100, 2,0σ, nur Docht, Volumenfilter aus.
  - HVN: m30, 70 %/80 %, min. 5 Ticks, Lücke 3, Berührung nach 5 Bars, 2500 Bars.
- Weitere Instanzen: MNQ 5m (HVN h1), 4RxV (HVN m15), ES-Charts.

**Datenquelle offline:** Kein Mitschnitt enthält aufgezeichnete Originalausgaben. Deshalb laufen die C#-Nachbauten auf dem 1m-Chart:
- Heavy Absorption: „Nachbau, bestätigt“ (8/8 Marker gegen ATAS, Replay 22.11.).
- HVN: „Nachbau, ungeprüft“ (Zonengrenzen nicht tick-genau gegen ATAS geprüft).

Die DLLs bleiben in ATAS. Es wurde nichts übernommen.

**Feste Regel**
- **HVN:** Die 1m-Preisstufe des Ausbruchstrades liegt in einer aktiven, unberührten Zone, die vor diesem Trade angezeigt war (Grenzen
  eingeschlossen). Gespeichert werden Profilzeitraum, Unter-/Oberkante und Zeitpunkt.
- **Heavy Absorption:** Long – nach dem Durchbruch erscheint in derselben 1m-Kerze ein Marker unter dem Kerzenkörper. Er muss beim
  bestätigenden Schluss noch vorhanden sein. Short spiegelbildlich. Geprüft wird die Lage zum Körper, nicht Farbe oder Name.
  Gespeichert werden erste Sichtung, Preis, Wert, Schwelle und der Zustand beim Schluss.
- **Urteil:**
  - Ein Filter verfehlt bei vollständigen Daten → „Filter nicht erfüllt“.
  - Es fehlt Vorgeschichte (HVN: 2530 1m-Kerzen; HA: 100) → „nicht auswertbar“.
  - Beide Fälle werden getrennt gezählt.

**Synthetischer Vergleich** (Datensatz „Filtervergleich“, identische Basiskandidaten, Fingerabdruck `2D32618564223E7D`):

| Kandidat | Basis | Mit Filtern | verändert durch |
|---|---|---|---|
| #1 (A, 12.01. 01:00) | Trade, +71,22 | kein Einstieg | nicht auswertbar (HVN- und HA-Vorgeschichte) |
| #8 (B, 13.01. 19:25) | Trade, +87,22 | Trade, +87,22 | – (Zone 19993–19997 + Marker 19997/Wert 42) |
| #11 (C, 13.01. 20:05) | Trade, +68,22 | kein Einstieg | Heavy Absorption (Zone erfüllt, kein Marker) |
| #14 (D, 13.01. 20:45) | Trade, +75,22 | kein Einstieg | HVN (Marker vorhanden, keine Zone) |

- **Basis:** 15 Kandidaten, 4 Trigger, 4 Trades.
- **Mit Filtern:** 1 erfüllt, 2 nicht erfüllt, 1 nicht auswertbar, 1 Trade.

Kein weiterer echter Ausschnitt ist geeignet:
- Die Aufnahme für den 20.11. besteht aus generierten Replay-Ticks.
- Die echten Live-Fragmente sind zu kurz für 100 1m-Kerzen und haben keinen 4RxV-Startzustand.

## Klickweg

Backtest → Strategie „Gescheiterter Ausbruch … · Basis“ oder „… · Basis + HVN + Heavy Absorption“ → Daten → Start → Ergebnisse → „Im Replay“.

- **Replay:** startet 15 s vor dem Signal und zeigt der Reihe nach Level, 1m-Bestätigung, 4RxV-Trigger, Fill, Stop/Ziel und Ausstieg.
- **Filtervariante:** zusätzlich HVN-Zone, HA-Marker und „Zugelassen/Verworfen/Nicht auswertbar, weil …“.
- **Zurückspulen:** blendet alles Spätere aus.

**Tests:** .NET 912/912 (davon neu: 4 Backtest-/Filtertests, plus 10 Regeltests aus dem Beobachter), Dashboard 96/96.

## Nachtrag 02.12. abends: Fall #11 und Suche nach einer echten Session

**Fall #11 (HVN-Grenze).** Das HVN-Original nimmt sein Raster aus `InstrumentInfo.TickSize` (IL: `OnInitialize`/`OnCalculate` → Feld `_c2`)
und bildet die Profilstufen als `Floor(Low/_c2)·_c2 … Floor(High/_c2)·_c2` mit `GetPriceVolumeInfo` je Stufe. Im MNQ-1m-Chart mit Scale 4
meldet dieselbe Eigenschaft 1 (Bridge-hello `tickSize: 1`). Daraus folgt:
- Die Zonengrenzen sind **1,0-Zeilen des Charts**. Die Zone 19792–19796 deckt roh 19792,00–19796,75 ab.
- Der Rohpreis 19796,75 fällt in die Zeile 19796 (Floor-Gruppierung) und liegt damit in der Zone. Der erste Tick darüber, 19797,00, liegt außerhalb (Zeile 19797).
- Die Vergleichsregel war bereits richtig, es ist keine Korrektur nötig. Die Kandidatenzahlen sind unverändert (Basis 15/4/4 → 4 Trades;
  Filter 1 erfüllt / 2 nicht erfüllt / 1 nicht auswertbar → 1 Trade; Fingerabdruck `2D32618564223E7D`).
- Das Replay zeigt jetzt Rohpreis, Zeile, Zonengrenzen als Zeilen und als Rohpreisbereich, die Regel und die Grenz-Ticks. Ein Test sichert die Grenze ab.
- **Beleglage:** Heavy Absorption „8/8 Marker im geprüften Replay-Ausschnitt“. HVN „Zonengrenzen gegen ATAS ungeprüft“.

**Neue Live-Mitschnitte seit dem Inventar (30.11. 18:33).** Nur `artifacts/atas-capture` dieses Worktrees, keine neuen Recorder-Aufnahmen.

| Mitschnitt | Inhalt | geeignet? |
|---|---|---|
| 20261130-173721, -173918, -174142, -174244 | nur Heartbeats, keine Trades | nein |
| 20261130-174526 | 30.11. 17:48–18:23 UTC (35 min); 1m Scale 4, 5m Scale 6, 4RxV Scale 2; keine Drops nach Verbindung | nein: keine Rohquelle (Preise gruppiert), 4RxV nicht Scale 4, keine vollständige Session |
| 20261130-192153 | 30.11. 19:21–19:28 UTC (7 min) | nein: dieselben Gründe |

Weitere Befunde:
- Beim Andocken schickt die Bridge historische Kerzen ab Session-Beginn (23:00 UTC), aber **ohne Footprint**. Die Vorgeschichte für HA und HVN muss deshalb live mitgeschnitten werden.
- Einzeltrades auf dem 0,25-Raster liefert nur ein Chart mit Scale 1.

**Mitschnitt für eine Session (nur lesend):** `research/atas-live-bridge/capture-session.ps1`, Prüfung mit `research/atas-live-bridge/check_capture.py`.
- Bei einem Mitschnitt ab S sind die Felder auswertbar:
  - 5m-Level: ab der ersten vollständigen 5m-Kerze.
  - Heavy Absorption: ab der 100. vollständigen 1m-Kerze.
  - „HVN erfüllt“: Zonen aus Profilen, die nach S beginnen.
  - „HVN nicht erfüllt“: nach der geltenden Regel erst ab 2530 vollständigen 1m-Kerzen. Innerhalb einer Session bleibt dieser Fall daher „nicht auswertbar“.
- Offene Frage zur HVN-Vorgeschichte: Der ATAS-1m-Chart lädt nur 1 Tag (ab 23:00 UTC), siehe Abschlussbericht.

## HVN-Regel präzisiert und London-Mitschnitt 03.12. (Stand 02.12. 19:45 UTC)

**HVN-Regel**
- **„Erfüllt“:** Eine aus vollständig mitgeschnittenen Kerzen rekonstruierte Zone war zum Zeitpunkt aktiv und enthält die Preisstufe des Ausbruchs.
- **„Nicht erfüllt“:** Nur wenn der gesamte für das Original relevante Profilverlauf nachweislich mit Footprint abgedeckt ist. Dafür gibt es zwei Wege:
  - ≥ 2530 vollständige 1m-Kerzen, oder
  - (Mitschnitt) der ATAS-1m-Chart hatte zum Zeitpunkt T keine Kerze vor dem Footprint-Beginn.
- **Sonst:** „nicht auswertbar“. Die 2530 Kerzen wurden nicht pauschal verkürzt.

**Beleg (statische Analyse der DLL):** `OnCalculate(0)` leert den Profilspeicher. Danach baut das Original alle Profile aus `GetCandle(bar)` und `GetPriceVolumeInfo` neu auf. Es nutzt keine anderen Quellen (Datei, Netz oder Profilserver). Zonen werden also beim Laden aus den geladenen Kerzen **neu berechnet**, nicht aus einem früheren Stand weitergeführt.

Welche Kerzen geladen sind, belegt jeder Mitschnitt: Die Bridge schickt bei jeder Verbindung (`hello.startedUtc`) die geladene Chart-Historie mit (`hist`-Kerzen, ohne Footprint). Ein Chart, der vor 23:00 UTC geladen wurde, führt die Kerzen des Vortags weiter. Beispiel 30.11.: 1m-Chart geladen ab 29.11. 23:00, Footprint erst ab 19:21. Dort bleibt ein fehlender Treffer „nicht auswertbar“.

**Datenbeginn eines Mitschnitts:** die Verbindungszeit der Rohquelle, wenn sie vor dem ersten Trade liegt. Bei Globex-Eröffnung gilt die 23:00-Kerze damit als vollständig.

Tests: .NET 916/916.
