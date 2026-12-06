# Datenbestand der 448 Session-Tage – was ist original, was berechnet, was fehlt

Stand 2026-12-04. Maschinenlesbar: `artifacts/data-audit/2026-12-04/session_inventory.json` (je Session Aufnahme, Herkunft, Ströme,
Kategorie je Datenart) und `artifacts/data-audit/2026-12-04/footprint_vs_serverhistorie.json` (Prüfung gegen ATAS-Originale).
Erzeugt mit `research/data-audit/session_inventory.py` und `verify_footprint_history.py` (nur lesend, streamend).

## Umfang und Zuordnung (keine Doppelzählung)

- Grundlage ist die Jobauswahl der Kerzenextraktion (`artifacts/strategy-research/candles/days.json`): je Session und Tag genau ein
  Collection-Job (sauber vor unsauber, dann Collection-Name). 455 Jobs gesehen, 5 Doppelaufnahmen verworfen, 450 Session-Tage.
- **448 genutzt**: London 228 (02.01.–24.11.), New York 220 (02.01.–18.11.), 231 Kalendertage. Zwei NY-Tage sind nicht genutzt:
  20.02. (87 % der Minuten) und 19.03. (79 %).
- Zuordnung Aufnahme ↔ Collection über `collection_manifest.json` (`jobs[*].recordingId`, `recordingDir`) und `run_protocol.txt`
  („Schreibpfad … Recordings\MNQ_…“). Alle 448 Aufnahmeordner gefunden (London- bzw. NY-Ordner, teils als `.zst` archiviert).
- Die vier NY-Konflikttage des Tick-Replays (02.01., 05.01., 06.01., 20.07.: zwei drop-freie Aufnahmen) sind in der Kerzenauswahl
  auf genau eine Aufnahme festgelegt – sie werden nicht doppelt gezählt.

## Herkunft

Alle 448 Sessions: **ATAS-Replay „CandlesAndGeneratedBestPrices“** – Ticks, die ATAS beim Abspielen aus Minuten-Clusterdaten erzeugt.
Belege:

| Prüfung | Ergebnis |
|---|---|
| Replay-Typ im Collector-Protokoll | `CandlesAndGeneratedBestPrices` |
| Erster Tick jeder Minute exakt auf `:00.0000000` | 74 000 von 74 016 Minuten → Generierungseinheit ist die Minute |
| Aggressor je Trade | in allen 448 Sessions 0 Trades ohne Buy/Sell → jede Zeile hat Bid- oder Ask-Seite |
| 5m-Footprint je Preis gegen ATAS-Serverhistorie (Live-Aufnahmen, beim Chart-Laden geschrieben) | **275 / 276 Bars identisch** (Bid und Ask je Preisstufe, Volumen, Delta); OHLC 276 / 276 |
| Min-/Max-Delta Serverhistorie vs. Replay | 0 / 35 gleich → Reihenfolge innerhalb der Minute ist erfunden |

Die einzige Footprint-Abweichung: London 17.11. 08:00 (Replay +366 Kontrakte gegenüber der Historie, 6 752 vs. 6 386); ungeklärt, offen.
Überprüfbar sind nur die 8 Sessions, die ein Serverhistorie-Schnappschuss abdeckt (London 17.–24.11., NY 17./18.11.).

**Schluss:** Bid/Ask-Volumen je Preisstufe einer Minute stammen aus den Originaldaten; nur ihre Reihenfolge innerhalb der Minute ist
erzeugt. Direkt belegt ist die Gleichheit auf 5m-Ebene; dass sie auch je Minute gilt, folgt aus der Generierung je Minute (nicht aus einem
1m-Originalvergleich – eine 1m-Serverhistorie liegt nicht vor).

## Datenarten je Session (alle 448 gleich, sofern nicht anders genannt)

| Datenart | Kategorie | Bemerkung |
|---|---|---|
| 1m-OHLC, Volumen | aus belegten Originaldaten berechnet | 5m-OHLC 276/276 gleich Serverhistorie |
| 1m-Schlussdelta, Bid/Ask-Summen | aus belegten Originaldaten berechnet | Ask (Aggressor Buy) − Bid (Sell) |
| 1m-Footprint Bid×Ask je Preis | aus belegten Originaldaten berechnet | Auflösung 1 Tick (0,25), roh Scale 1; Chartzeilen 1m Scale 4 (1,00) durch Gruppieren |
| CVD (Reset je Session), VWAP, POC/VAH/VAL, HVN-Zonen | aus belegten Originaldaten berechnet | nur auf 1m-Schlüssen; Historie nur ab Sessionbeginn |
| Heavy Absorption | aus belegten Originaldaten berechnet | Regel `HeavyAbsorptionRule` auf geschlossenen 1m-Footprints; erst ab der 100. 1m-Kerze der Session (Lookback 100) |
| Max-/Min-Delta 1m | **fehlt** | Replaywerte sind erfunden; nicht aus dem Schlussdelta abgeleitet |
| Max-/Min-Delta 5m | Originalwert in 8 Sessions | nur wo ein Serverhistorie-Schnappschuss das Fenster abdeckt; sonst fehlt |
| Native Indikator-Ausgaben | **fehlt** | in Collections/Aufnahmen nicht gespeichert |
| Native 4RxV-Kerzen | **fehlt** | Recorder lief auf dem 5m-Chart |
| 4RxV-Intrabarverlauf | nur näherungsweise rekonstruierbar | aus generierten Ticks baubar, Pfad innerhalb der Minute erfunden → nicht für Einstiege verwendet |
| Echte Tradefolge | **fehlt** | Ausnahme London 20.11.: 1 von 180 Minuten live mitgeschnitten (bedeutungslos) |
| Historie / Lücken | nur Sessionfenster | kein Vorlauf vor Sessionbeginn; fehlende Minuten je Session im JSON (`fehlendeMinuten`) |

**HVN:** Die Regel „nicht erfüllt“ braucht ≥ 2 530 lückenlose 1m-Kerzen (MaxBarsBack 2 500 + Profil 30) oder den belegten Chartbeginn.
Mit Session-Daten ist das nie erreicht → HVN liefert hier nur „erfüllt“ oder „nicht auswertbar“, nie „nicht erfüllt“.
Der HVN-Nachbau ist keine unabhängige Originalausgabe (Zonengrenzen gegen ATAS ungeprüft).

## Ergebnis in einem Satz

Von 448 Session-Tagen: **448 auf Kerzen**, **448 mit belegtem 1m-Orderflow** (Schlussdelta, Footprint je Preis; Max/Min-Delta fehlt),
**0 mit echtem 4RxV-Intrabarverlauf** (einziger geeigneter Tick-Mitschnitt: London 03.12., außerhalb der 448).
