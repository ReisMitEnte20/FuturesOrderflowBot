# Datenherkunft und 4RxV-Start: Was sieht der Bot am selben Trade wie ATAS? (Stand 30.11.2026)

Alles nur lesend; Rohaufnahmen unverändert. Das Inventar liegt lokal unter `artifacts/data-audit/2026-11-30/herkunft_inventar.json` (gitignored).

## 1. Inventar London und New York (967 Recorder-Aufnahmen)

**Belege je Aufnahme, unabhängig voneinander:**
- **P:** von ATAS bestätigter Replay-Typ im Collector-Protokoll, über „Zugeordnete Instanz“ der Aufnahme zugeordnet.
- **L:** Live oder Replay, über `tRecv − tMarket` am ersten und letzten gelesenen Tick (≤ 5 s = live).
- **T:** Zeitmuster. Der erste Tick jeder Minute liegt auf :00.0000000, ≥ 95 % der Abstände sind gleich.

Preisraster, null Drops und Dateinamen zählen nicht als Beleg.

| Kategorie | Aufnahmen | Session-Tage London | Session-Tage New York | Beleg |
|---|---|---|---|---|
| aus Minutenkerzen generiert | 470 | 228 | 223 | 469× P + T, 1× P (nur 2 Minuten prüfbar, beide generiert) |
| echte Einzeltrades belegt | 216 | 1 (20.11., nur Fragmente) | 1 (20.11., nur Fragmente) | L (Live-Aufnahme). Durchgehend 20–40-s-Fragmente: 29 liegen im Sessionfenster (20.11. London: 20 Fragmente, 8,5 min; 20.11. NY: 9 Fragmente, 2,7 min), die übrigen am 18., 20. und 24.11. außerhalb |
| Herkunft unbekannt | 281 | – | – | 272 leer (keine Ticks: 252 vom 25.11., 12 vom 20.11., 7 vom 24.11., 1 vom 18.11.); 9 Replays ohne Typbeleg und ohne prüfbare Minute (18.11. 23:11 und 23:53, 20.11. 01:37, 16:36, 17:58, 18:40, 19:09, 24.11. 18:44 und 18:46) |

**Session-Tage:**
- London: 228 mit Aufnahme. 227 nur generiert; der 20.11. hat zusätzlich Live-Fragmente.
- New York: 223 generiert. Der 20.11. hat nur Live-Fragmente und eine unbekannte Aufnahme.
- Mehrere generierte Fassungen desselben Tages: NY 14, London 1.

**Recorder-Drops (getrennt geführt):** 20 Aufnahmen, alle generiert, alle New York:
- 04.02., 03.03., 25.03., 27.04., 21.05.
- 17.06. (2), 23.06., 24.06. (2), 25.06. (2), 29.06. (3)
- 08.07. (2), 09.07., 17.07.
- 19.11.

**Bridge-Mitschnitte (keine Recorder-Aufnahmen)**

Live, also echte Einzeltrades:

| Datum (UTC) | Abschnitt | Inhalt |
|---|---|---|
| 27.11. London | 07:29–10:12 | 1m Scale 2, 5m Scale 6; keine 0,25-Rohpreise |
| 27.11. New York | 14:44:29–14:55:02 | Scale 1 (roh), Scale 2 und Scale 4 mit offenen Zwischenständen |
| 27.11. New York | 15:47:39–16:54:53 | 4RxV Scale 4, 1m Scale 4, 5m Scale 6 |
| 30.11. | 17:04–17:22 | nach Sessionende, vom Test-Backend über die im Workspace gespeicherten Bridges mitgeschnitten |

Replays (generiert): 22./23.11. Asia und 25.11. London.

## 2. Drei Starts am selben Tick (27.11. NY live, Scale 4)

**Aufbau**
- **Bot-Eingang:** belegter Rohstrom, Quelle 6 (Scale 1, 114 688 Trades).
- **Referenz, getrennt davon:** native ATAS-Bars aus Quelle 7 (Scale 4), geschlossen mit Footprint, dazu 601 offene Zwischenstände (etwa 1/s, mit O/H/L/C, Volumen, Delta, Max/Min-Delta und Footprint).
- **Berechnung:** mit derselben Regel wie `RangeXvBarBuilder`, hier in Python nachgebildet. Der Startzustand B/C ist im C#-Builder noch nicht eingebaut.

**Übergabe (Reihenfolge)**
- Ein Zwischenstand enthält alle Rohtrades bis einschließlich `tLast`; der Bot verarbeitet ab dem ersten Trade danach.
- 180 der 601 Zwischenstände sind mitten in einer Gruppe gleicher Zeitstempel geschnitten. Dort würde „ab dem ersten Trade nach `tLast`“ Trades verlieren, „ab `tLast`“ würde doppelt zählen.
- Die Bridge-Reihenfolge (`seq`) hilft nicht: Trades bekommen ihre Nummer erst nach dem Zwischenstand, die Regel liegt in 597 von 597 Fällen daneben.
- **Regel ohne spätere Daten:** Übernommen wird nur ein Zwischenstand, dessen `tLast` im Rohstrom genau einen Trade hat (402 von 601). Sonst wartet der Bot auf den nächsten, etwa 1 s später. Es wird keine spätere Kerze zur Initialisierung benutzt.

**Beispiel (Starttick T0 = Trade 41164, 14:47:30.952, 26263,75)**
- Zwischenstand #13342: `tLast` 14:47:30.951, V 36, enthält die Rohtrades bis 41163.
- Kerze #13342 begann bei Trade 41129.
- Die nächste vollständig neu beobachtete Kerze #13343 beginnt bei Trade 41516 (14:47:32.401).

| Start | Grenzen stimmen ab | OHLC ab | Volumen / Delta ab | Bid×Ask je Stufe ab |
|---|---|---|---|---|
| A nur Trades ab T0 | nie im Mitschnitt (Kette schwingt bis 14:55 nicht ein) | nie | nie | nie |
| B drei Startwerte (Vorkerzen-Open, Richtung, laufendes Open) | **T0** (Trade 41164) | 41181 (zufällig, sobald H und L erreicht sind) | 41516 = nächste Kerze | 41516 = nächste Kerze |
| C voller Zwischenstand der offenen Kerze | **T0** | **T0** | **T0** | **T0** |

**Über 36 Startpunkte im ganzen Mitschnitt (jeder 10. eindeutige Zwischenstand)**
- **A:** Grenzen nur 9× überhaupt im Horizont, 1× sofort (Zufall).
- **B:** Grenzen 36/36 sofort; der Footprint ist 35/35 ab der nächsten Kerze vollständig (1 Fall endet mit dem Mitschnitt).
- **C:** 36/36 sofort in allen Feldern.

**Folgerung**
- Drei Zahlen reichen nur für die Bargrenzen.
- Die erste komplett neu beobachtete Kerze ist als Freigabe ausreichend und einfacher: ab da sind B und C identisch. Es fehlt nur der Rest der Startkerze.
- **Max/Min-Delta:** eigener Status. C bringt die ATAS-Werte mit, die bekannte Abweichung bei Nulldurchgang bleibt aber ungeklärt.
- **Indikatoren mit Vorgeschichte** (VWAP ab 23:00, Heavy Absorption über 100 Bars, HVN, Profile): eigener Status, unabhängig vom 4RxV-Start.

## 3. 17.11. und 27.11. nebeneinander (normaler Einstieg, Funktionstest-Strategie mit 4RxV)

| | 17.11. London | 17.11. New York | 27.11. New York (Live) |
|---|---|---|---|
| Datenherkunft | Generierte Replay-Ticks (Protokoll + Zeitmuster 56/56) | Generierte Replay-Ticks (Protokoll + 4/4) | Echte Einzeltrades belegt (Empfang − Marktzeit 0,1 s) |
| Fenster | 08:00–11:00, kein Vorlauf | 14:30–17:00, Pause davor ohne Trades | 14:44:29–14:55:02 |
| 4RxV | Scale 2: synchron ab 10:14:01.593 | Scale 4: nicht synchron | Scale 4: nicht synchron (Start A) |
| erster verlässlicher Tick | 10:14:05.884 (Ereignis 169 028) | keiner | keiner |
| 1m / 5m | ab 08:01 / 08:05 (Scale 4 / 6) | ab 14:31 / 14:35 | ab 14:46 / 14:50 (Rohpreis; kein 1m/5m-Chart in diesem Abschnitt) |
| gesperrte Einstiege | 663 | 4 217 | 24 |
| Bedeutung | technisch synchron auf generierten Ticks – **kein Nachweis echten Orderflows** | – | echte Trades, aber ohne Start B/C nicht synchron |

Dashboard: Backtesting → Ergebnisse → Lauf `mtf-20261130-173918-20261117` bzw. `mtf-20261130-174150-20261127`.
- Der Abschnitt „Datenherkunft und 4RxV-Synchronität je Session“ zeigt die Herkunft und, davon getrennt, die Synchronität.
- Auch die Datenprüfung im Backtest zeigt die Herkunft je Segment.

## 4. Änderungen in diesem Schritt

- **Herkunftsinventar** wird gelesen (`RecordingProvenanceService.Origin`). Bei Mitschnitten wird die Herkunft aus `r − t` und dem Zeitmuster erkannt (`MtfRunService.CaptureOrigin`).
- **Mitschnitt-Segmente** heißen jetzt „ATAS-Live“ bzw. „ATAS-Replay“. Ihre 1m-/5m-Scales stammen nur noch aus Charts, die zur selben Zeit liefen.
- **Bridge-Drops:** Drops vor dem ersten Heartbeat (Verbindungsaufbau, „offline_*“) zählen nicht mehr als Lücke im Strom.
- **Gespeicherte Läufe** behalten die Bereitschaft je Session; die Setter sind jetzt öffentlich, damit sie beim Laden erhalten bleibt.
- **Tests:** .NET 893/893, Dashboard 96/96.
