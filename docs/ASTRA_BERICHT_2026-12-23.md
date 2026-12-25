# Bericht für Astra – Command Center, Live-Aufnahme und historische Tickdaten (Stand 23.12.2026, ~04:45 UTC)

Branch `feature/pulse-command-center` (PR #31, offen, **nicht** gemergt), letzter Commit `307faa1f`.
„Belegt“ = mit Datei, Log, Messung oder Test nachgewiesen. „Offen“ = nicht geprüft oder nicht entschieden.
Es wurden keine Orders ausgelöst, keine Strategie scharf geschaltet, keine Handelsregel geändert, kein Jahresdownload gestartet.

---

## 1. Kurzfassung

1. **Historische Ticks sind lösbar – ohne Replay.** Der ATAS-Endloskontrakt `#MNQH7` liefert über die offizielle
   Indikator-API (`RequestForCumulativeTrades`) echte Einzeltrades mit Aggressorseite, belegt bis **08.06.2022**.
   Die Abfrage läuft in der normalen ATAS-Sitzung; Live-Aufnahme und Demo-Strategien werden nicht berührt.
2. **Die Daten sind echt:** Tick für Tick identisch mit unseren unabhängigen Quellen (ATAS-Replay-Aufnahme MNQZ6 vom 03.12,
   Recorder-Live-Mitschnitt vom 23.12) – gleiche Trades, gleiche Reihenfolge, Preis, Menge, Seite; Zeitstempel ±ms.
3. **Grenzen:** nur Trades (Time & Sales), **kein Orderbuch / keine Bid-Ask-Historie**; Endloskontrakt **nicht
   preisangepasst** (Sprung am Roll); ältere Daten mit Millisekunden-Auflösung; einzelne Server-Lücken.
4. **Automatik steht:** Download-Manager mit API-Modus, eigene Endlos-Datenbank, Test mit 3 echten Tagen erfolgreich,
   ≈ 30 s pro Handelstag. Jahreslauf wartet auf Freigabe.
5. **Live-Aufnahme:** Recorder 1.3.3 behebt eine Lücke, die 1.3.2 nach einem Verbindungsabbruch nicht erkannte;
   die betroffene Nacht 22./23.12 ist nachweislich nachgeholt.
6. **Demo-Betrieb:** PULSE 1.1.1 ist installiert und handelsbereit, aber **gestoppt und nicht scharf** – Start und
   Scharfschalten erfolgen nur durch den Nutzer in ATAS.

---

## 2. Repo, Tests, Installationen

| Bereich | Stand |
|---|---|
| Branch / PR | `feature/pulse-command-center`, PR #31 offen; 109 Commits über `main`; kein Merge nach `main` |
| Tests | C# 1415/1415 (Stand `49f647db`), Data Engine (Python) 35/35, Dashboard npm 323/323 + tsc + Build (Stand `a3bb61ed`, seither unverändert) |
| ATAS | 8.0.16, .NET 10; Indikatoren/Strategien als DLL in `%APPDATA%\ATAS\…` (Installation nur bei geschlossenem ATAS) |

Installiert in ATAS (alle Vorversionen gesichert, u. a. `D:\FOB-AppData\backups\`):

| Komponente | Version | Wesentliche Änderung |
|---|---|---|
| FOB Tick-Recorder | **1.3.3** | Lückenerkennung ab Startzeitpunkt; offener Tag plant fehlenden Anfang nach (siehe §4) |
| FOB API-Probe | **1.2.0** | Aufträge per Datei, Instrument-genaue Annahme, Wiederholung leerer Antworten |
| B/R0 Demo-Adapter | 1.3.6 | abgelehnter/entfernter Schutz hält den Bot an |
| PULSE R5 Guard 125 | 1.1.1 | Portfolio-Connector korrekt aufgelöst (Scharfschalten war unter 8.0.16 unmöglich) |

---

## 3. Command Center und Demo-Strategien

- **Command Center** (React `/research` + .NET-API `:5034`): Multi-Strategie-Übersicht, Recorder-Watchdog (6 Stufen),
  Inspector mit Handelsplan, Data Center mit Jahreskalender (Grün/Gelb/Rot/Grau/Blau/Dunkelgrau, Tagesdetail mit
  Chart-Wiedergabe, Session-Abdeckung, Qualitätsblock). Read-only, keine Order-Buttons, keine Referenz auf `TradingBot.Execution`.
- **PULSE (R5 Guard 125):** 1.1.1 auf MNQH7 geladen, Status „Strategie nicht gestartet“, nicht scharf, Position flach.
  Gemeinsame Ordersperre (B/R0 ↔ PULSE, je Simulator-Portfolio) ist frei. Handelsfenster unverändert (London ab ~08:00 UTC).
- **B/R0:** in der aktuellen ATAS-Sitzung nicht aktiv (letzter Status 22.12, 20:55 UTC). Es handelt nie mehr als eine
  Strategie gleichzeitig auf demselben Portfolio.
- Handelnde Strategien bleiben **auf dem Monatskontrakt** (`MNQH7`, ohne `#`). Der Endloskontrakt ist nur Research-Quelle.

---

## 4. Live-Aufnahme (Recorder)

- **Vorfall 22./23.12:** Rithmic-Verbindung in ATAS um 22:29:38 UTC per Timeout getrennt, kein automatisches
  Wiederverbinden; Neuverbindung durch den Nutzer gegen 03:35 UTC. Recorder 1.3.2 war um 22:22 UTC (Tagespause)
  gestartet und erhielt vor dem Abbruch keinen Live-Trade → seine Lückenerkennung hatte keinen Bezugspunkt, die Lücke
  23:00–03:35 UTC blieb unbemerkt. Ein bloßer Neustart hätte sie ebenfalls nicht geschlossen (offener Tag ohne Tagesdatei).
- **Fix 1.3.3 (belegt):** Bezugspunkt = Startzeit des Nachladens; beim Start wird für einen offenen Tag der fehlende
  Anfang vor dem ersten gespeicherten Trade nachgeladen. Nach Installation: Lücke in 30 s geschlossen, Tagesdatei
  23.12 ab 23:00:00 UTC ohne Lücken, Aggressor bei allen Trades.
- **Bestand MNQH7** (`D:\FOB-Ticks\MNQH7`): 16., 17., 18., 21., 22.12 vollständig ohne Lücken; 23.12 laufend.
  Hinweis: 16.–18.12 stammen aus dem API-Nachladen des Recorders, nicht aus Live-Mitschnitt.
- **Neuer Befund (offen):** Im TickStore-Tag 21.12 fehlen 4.193 Trades (≈ 1,1 % Volumen) in einem Burst
  14:54:53–14:55:02 UTC, den die API vollständig enthält. Der Live-Weg kann in Spitzen Trades verlieren, ohne dass die
  120-s-Lückenregel anschlägt. Vorschlag: nächtlicher Abgleich Live-Tag ↔ API mit Reparatur.

---

## 5. Speicher (C: entlastet)

Per Junction verschoben (Pfade für alle Programme unverändert, Inhalte per Byte- bzw. SHA-256-Vergleich geprüft):
ATAS-Cache (18,9 GB), `%APPDATA%\FOB`, NuGet-Pakete und -Caches → `D:\FOB-AppData\…`. C: von 4,2 GB auf 25 GB frei.
Aktuell frei: D: 185 GB, F: 110 GB (88 % belegt).

---

## 6. Historische Tickdaten – Ergebnis der Untersuchung

### 6.1 Weg

Ursprünglicher Plan war ATAS-Replay je Tag (Monatskontrakt, 100×). Das scheiterte an MNQH6 (abgelaufen, keine Daten);
Replay wirkt außerdem auf das ganze ATAS-Fenster. Ergebnis der Prüfung: Die **Indikator-API** reicht – ohne Replay,
ohne zweite ATAS-Instanz (die wäre riskant: eine aktive Sitzung je ATAS-Konto, eine Rithmic-Anmeldung).

Werkzeug: `FOB API-Probe` 1.2.0 auf einem Chart `#MNQH7` (API-Instrument `MNQ`). Aufträge als JSON in
`D:\FOB-Ticks\_api_probe\requests`, Ergebnisse in `…\results`. Hintergrund: ATAS übernahm geänderte
Indikator-Einstellungen vor dem Start der Probe nicht zuverlässig – Steuerung per Datei ist deshalb robuster.

### 6.2 Reichweite (belegt)

| Fenster (10 min, 15:00 UTC) | Trades | ohne Aggressor |
|---|---:|---:|
| 08.06.2022 | 21.143 | 0 |
| 07.06.2023 | 18.794 | 0 |
| 21.12.2023 | 48.876 | 0 |
| 15.03.2024 | 27.172 | 0 |
| 05.06.2024 | 26.403 | 0 |
| 23.12.2024 | 58.077 | 0 |
| 04.06.2025 | 20.407 | 0 |
| 23.12.2025 | 45.308 | 0 |
| 03.06.2026 | 40.871 | 0 |

- 7 Tage sind die **maximale Länge einer Anfrage** (ATAS kürzt), nicht die Tiefe der Historie.
- Monatskontrakte über die API liefern nur, solange der Kontrakt gehandelt wurde; abgelaufene (MNQH6) nichts.
- Aggressor stammt bei 100 % der Trades direkt aus dem Einzeltick von ATAS (kein Ersatzwert).
- Plausibilität: Preis 08.06.2022 ≈ 12.715, 23.12.2024 ≈ 21.578.
- Vor Juni 2022: **nicht geprüft**.

### 6.3 Roll und Preisanpassung (belegt)

- Der Endloskontrakt ist **nicht rückwärts angepasst**: bis Fr 11.12.2026 lagen MNQZ6-Rohpreise darunter, ab Mo 14.12
  MNQH7 (14.12: 54.033 Trades, identisch mit der MNQH7-API).
- Abstand Endlos ↔ MNQH7 vor dem Roll 270–330 Punkte (Kalenderspread, zum Verfall hin kleiner).
- Rolltag nach ATAS-Volumen = Rolltag im eigenen CME-Rollkalender (14.12).
- Konsequenz: Am Roll springt der Preis um den Spread. Backtests müssen je Tag den Monat kennen und am Roll trennen.

### 6.4 Vergleich Tick für Tick

| Vergleich | Ergebnis |
|---|---|
| 03.12 14:30–15:00 ↔ MNQZ6 aus ATAS-Replay (unabhängig) | 357.661 = 357.661 Trades, gleiche Folge Preis/Menge/Seite, Volumen und Delta in 30/30 Minuten gleich; 99,995 % in derselben Sekunde |
| 23.12 03:48:30–03:55 ↔ Recorder-Live (unabhängig) | 4.891 = 4.891, gleiche Folge, 100 % in derselben Sekunde |
| 18.12 ↔ TickStore | identisch (TickStore stammt selbst aus der API → kein unabhängiger Nachweis) |
| 21.12 14:30–15:00 ↔ TickStore | TickStore fehlen 4.193 Trades im Burst (siehe §4) |

### 6.5 Qualität

- Wiederholte Abrufe desselben Tages sind byte-gleich (4× 103.973.763 Bytes für 05.01.2026).
- Erster Abruf alter Daten kann 0 liefern (23.11: erst 0, danach 106.498) → Wiederholungen eingebaut.
- Echte Server-Lücke: 05.01.2026, 235 s ohne Trade ab 14:42:53 UTC (09:42 ET), reproduzierbar.
  Neue Regel: Lücke > 60 s in der NY-Kernzeit (09:30–16:00 ET) → Tag `PARTIAL`.

### 6.6 Probetag und Kurztest

| Tag | Status | Trades | Volumen | Abdeckung Asien/London/NY/Spät | Zeit |
|---|---|---:|---:|---|---:|
| 05.01.2026 | PARTIAL (235-s-Lücke) | 1.148.773 | 1.333.487 | 100 / 100 / 99,2 / 100 | 27 s |
| 06.01.2026 | COMPLETE | 1.189.697 | – | – | 31 s |
| 07.01.2026 | COMPLETE | 1.213.312 | – | – | 29 s |

Parquet 05.01.2026: 7,9 MB, Gegenprüfung per Prüfsumme bestanden.

---

## 7. Data Engine / Download-Manager

- **Endlos-Kennzeichnung:** `MNQ.CONT`, Manifest `contractKind: continuous`, Flag `continuous_contract`, Monatshinweis.
  Keine Vermischung in beide Richtungen; Endlos-Lauf nur in eigener Datenbank `F:\ATAS_Data\TickDB-Continuous`
  (Konfiguration wird sonst abgelehnt).
- **`dlm.py` `"source": "api"`:** je Handelstag (Globex 18:00–17:00 ET) ein Auftrag → Ergebnis abwarten →
  Übernahme (`api_import.py`) → Parquet + Manifest + Qualitätsprüfung. Nicht angenommene Aufträge werden zurückgezogen.
- Vorhanden aus dem Replay-Weg und weiter gültig: Warteschlange, Pause/Fortsetzen, STOP-Datei, Wiederaufnahme nach
  Absturz, fertige Tage überspringen, Wiederholungen mit Wartezeit, Pause bei systematischem Fehler, Feiertage/
  Kurztage/Sommerzeit, Speicherwächter, Demo-Schutz (offene Position → kein Start/Warten), Forward-Grenze 14.12.2026.
- **Behobener Fehler:** Tage mit Status PARTIAL/CORRUPT/UNVERIFIED wurden beim Wiederholen nie ersetzt.
- Werkzeuge: `compare_ticks.py` (Tick-für-Tick-Vergleich), `tick_inventory.py` (Tagesübersicht).

---

## 8. Antworten auf die 12 Fragen (Phase 5)

| # | Frage | Antwort |
|---|---|---|
| 1 | Probetag vollständig? | 05.01.2026 PARTIAL – nur wegen einer 235-s-Server-Lücke um 09:42 ET; sonst vollständig. 06./07.01 COMPLETE. |
| 2 | Abgelaufene Kontrakte ladbar? | Als Monatskontrakt nein. Über den Endloskontrakt ja (echte Trades des damaligen Frontmonats, unangepasst). |
| 3 | Reale Historientiefe? | Belegt bis 08.06.2022; davor ungeprüft. |
| 4 | Dauer je Tag? | ≈ 30 s (API 6–10 s, Import ≈ 20 s); sehr aktive Tage länger. |
| 5 | Dauer 2026? | ≈ 240 Handelstage → ca. 2–4 h. |
| 6 | Dauer 3 Jahre? | ca. 6–12 h. |
| 7 | Speicher? | Parquet ≈ 8 MB/Tag (≈ 2–5 GB/Jahr); Rohdateien ≈ 105 MB/Tag (≈ 25 GB/Jahr), bleiben ohne Freigabe liegen. |
| 8 | Nachtautomatik? | Ja, Download-Manager im API-Modus, mit echtem 3-Tage-Lauf belegt. |
| 9 | Demo parallel möglich? | Ja (kein Replay, Demo-Schutz aktiv); empfohlen trotzdem außerhalb der Handelsfenster. |
| 10 | Grenzen? | Kein Orderbuch, ms-Zeitstempel bei Altdaten, einzelne Server-Lücken, erste Abrufe teils leer, Roll-Sprung. |
| 11 | Was fehlt für echte 4RxV-Backtests? | Der Jahreslauf; Rollkalender vor März 2023 (Monatszuordnung 2022); Roll-Behandlung im Backtest. |
| 12 | Voraussetzungen PULSE GLOBAL? | Freigegebener Download 2024–2026 mit Qualitätsbericht, danach Session-Auswertung (Asien/London/NY/Spät); Forward-Daten ab 14.12 bleiben getrennt. |

---

## 9. Offene Punkte und Risiken

| Punkt | Bedeutung |
|---|---|
| Jahreslauf | wartet auf Freigabe (Vorschlag: nachts, 2026 → 2025 → 2024) |
| Orderbuch-Historie | per API nicht verfügbar; Liquiditäts-/DOM-Strategien nur mit Forward-Daten testbar |
| Rollkalender vor 03/2023 | fehlt; nötig für saubere Monatszuordnung 2022 |
| Data Center | zeigt die Endlos-Datenbank noch nicht (eigene Wurzel) |
| Rohdateien | ≈ 105 MB/Tag; Aufbewahrungsregel braucht Entscheidung (keine automatische Löschung) |
| Recorder-Burstverlust | 21.12: 1,1 % Volumen in 10 s fehlen im Live-Weg; Abgleich mit API vorgeschlagen |
| Rithmic-Abbruch | ATAS verbindet nicht selbst neu; nächtliche Abbrüche brauchen Nutzer-Eingriff (Recorder holt danach nach) |
| Backups | Markt- und Forschungsdaten nur lokal (A:, D:, F:), keine unabhängige Sicherung nachgewiesen |

---

## 10. Entscheidungen für den Nutzer / nächste Schritte

1. Freigabe Jahreslauf 2026 (02.01.–11.12.) über die API in `F:\ATAS_Data\TickDB-Continuous`, danach 2025 und 2024.
2. Aufbewahrung der Rohdateien nach bestandener Parquet-Gegenprüfung (behalten vs. entfernen).
3. Rollkalender bis 2022 ergänzen; Roll-Trennung im Backtest festlegen (je Tag Monat, kein Rückwärts-Adjust).
4. Data Center um die Endlos-Datenbank erweitern (Jahreskalender, Qualitätsbericht).
5. Recorder: nächtlicher Abgleich Live ↔ API (Burstverluste reparieren).
6. Merge von PR #31 nach `main` nur nach separater Freigabe.

---

## 11. Eingehaltene Grenzen

Ausschließlich ATAS-Simulator; keine Orders, keine Testorder, keine Echtgeld-/Prop-/Lucid-Orders; kein automatisches
Scharfschalten; keine Änderung von Handelsregeln oder Parametern (B/R0, PULSE); keine Broker-/Netzwerkaufrufe aus
dem Projektcode; Dashboard read-only; keine Marktdaten, DLLs, Journale, Konto-IDs oder Schlüssel im Repo; keine
Marktdaten gelöscht (bei der Verschiebung nach D: nur die alten C:-Kopien nach bestandener Prüfung entfernt, dazu ein eigenes Temp-Profil); kein Force-Push, kein Merge nach `main`.
