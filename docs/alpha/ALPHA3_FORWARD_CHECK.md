# ALPHA3 – Prüfung des Vorwärtstests (15.12.2026)

Stand: Branch `research/alpha2-pair`, Basis `34e62771`. Geprüft am 15.12.2026 gegen 00:35 UTC.
Das Vorwärtsregister `ALPHA3_FORWARD_REGISTER.md` und alle dort geschützten Dateien sind **unverändert**.
Ein Test prüft das: `ShadowStatusTests.ProtectedFiles_StillMatchFrozenRegister`.

## Die drei Antworten

1. **Läuft der Vergleich tatsächlich? – Nein.**
   - Seit dem Freeze (13.12.2026 16:00 UTC) wurde keine einzige Session aufgenommen. Der PC war am 14.12. von 03:24 bis 17:03 UTC aus. ATAS, Backend 5034 und Recorder liefen seitdem nicht.
   - Das B/R0-Ledger ist leer (`[]`). Seit seinem eigenen Freeze am 11.12. wurde keine Session eingelesen.
   - Der Shadow rechnet nur auf Abruf im Forschungs-Backend und braucht dafür `FOB_SHADOW_FORWARD_DIR`. Diese Variable ist nirgends dauerhaft gesetzt.
   - Ohne die Variable zeigt die registrierte Ansicht trotzdem „4/4 Kontrollen“ grün, sogar bei einem Pfad, den es nicht gibt (Lauf C unten).
2. **Welche vollständigen neuen Tage liegen vor? – Keiner.**
   - 14.12.: London und New York fehlen (Stufe „Aufnahme“).
   - 15.12.: Beide Sessions sind geplant. Der Tag kann nur Vorlauf sein, weil das NY-Profil vom 14.12. fehlt.
   - Frühester Kontostart ist der 16.12.2026. Voraussetzung: NY am 15.12. sowie London und NY am 16.12. werden vollständig in **MNQH7** aufgenommen.
   - Das Profil vom 11.12. stammt aus MNQZ6. Laut Rollkalender (`cme-equity-rolls.json`) ist MNQH7 ab 14.12. Frontmonat. Das alte Profil wird deshalb nicht übertragen.
3. **Was muss ich jetzt anklicken?**
   - Vor 08:00 UTC (09:00 Berlin): `START-TRADING-DEMO.cmd` starten. Es startet Backend 5034, Dashboard 5899 und ATAS und schaltet nie scharf. Den Demo-Chart mit OF Live Bridge offen lassen.
   - Nach jeder Session einlesen. London endet um 11:00 UTC, New York um 17:00 UTC, jeweils 5 Minuten abwarten. Dann `http://127.0.0.1:5899/backtesting?view=results&e60=e60-20261211-011303` öffnen → Abschnitt **Vorwärtstest** → **„Neue Sessions einlesen“**.
   - Nur dieser Knopf importiert. Einen automatischen Job gibt es nicht.

## 1. Datenfluss

| Glied | Befund |
|---|---|
| Aufnahme | Die OF Live Bridge schreibt `artifacts/atas-capture/*` im Demo-Worktree, solange ATAS und Backend 5034 laufen. Neueste Aufnahme: 07.12.2026 21:23 UTC. |
| Import | `ForwardIngest` (Forward.cs) läuft nur über den Dashboard-Knopf `fw-ingest`. Das Ergebnis landet in `forward/b-r0/ledger.json` und `sessions/{Session}_{Tag}.json.gz`. Liest **nicht** den Tick-Ordner des Recorders. |
| B/R0-Register (echt) | Demo-Worktree `FOB-atas-bridge`, `artifacts/strategy-research/forward/b-r0`: `ledger.json` = `[]`, kein `sessions/`, nur `probe/London_2026-12-03.json.gz` |
| Shadow-Quelle | `FOB_SHADOW_FORWARD_DIR`, sonst der eigene `FwdDir` = `artifacts/strategy-research/forward/b-r0` im Forschungs-Worktree `FOB-alpha`. Den gibt es nicht: ein leeres bzw. fehlendes Forschungsregister neben dem echten. |
| Prozess gegen Shell | Variable für Benutzer, Maschine und Shell leer. Sie war nur in einem früheren Hintergrundlauf gesetzt. |
| ShadowCompare | Läuft nur bei `GET /forward/shadow` im Forschungs-Backend (5035). Die Demo (5034) hat diesen Endpunkt nicht. Jeder GET hängt Kontotag-Entscheidungen an das **eigene** Shadow-Journal an. Das ist ein Schreiben beim Lesen, aber nie in das B/R0-Register. |
| Monatskontrakt | Die Aufnahmen nennen meist nur `MNQ`, den Monat nur vereinzelt (z. B. `MNQZ6`). Je Session ist das meist „nicht verifizierbar“. Die eingefrorene V1-Vortagsregel prüft den Kontrakt nicht. |

### Sessions seit dem Shadow-Freeze

| Tag | Session | Zustand | erwarteter Kontrakt | Aufnahme | Ledger | Sessionsdatei | NY-Vortagsprofil |
|---|---|---|---|---|---|---|---|
| 14.12. | London | Aufnahme fehlt | MNQH7 | keine | kein Eintrag | fehlt | – |
| 14.12. | New York | Aufnahme fehlt | MNQH7 | keine | kein Eintrag | fehlt | 11.12. NY = MNQZ6, Handelstag = MNQH7 → nicht übertragbar |
| 15.12. | London | geplant | MNQH7 | – | – | – | – |
| 15.12. | New York | geplant | MNQH7 | – | – | – | 14.12. NY fehlt |

Mögliche Zustände: laufende Session, Börse geschlossen, geplant, Aufnahme fehlt, Import fehlt, Session unvollständig, Sessionsdatei fehlt/unlesbar, Profil fehlt, Vorlauf,
vollständig ohne Signal, verworfen, gehandelt, Journalfehler, Konto unvollständig.

- **Eine Lücke ist nie ein Nulltag.**
- Vor dem Kontostart verschiebt eine fehlende Session nur den Start.
- Nach dem Kontostart beendet sie das Register. Ein Neustart braucht dann ein neues Register mit neuem Freeze.

### Journale

| Journal | Stand |
|---|---|
| Shadow-Journal (`alpha3-shadow/journal.ndjson`) | 0 Zeilen, Datei existiert nicht, keine letzte Zeile |
| Echte Simulator-Fills seit dem Freeze | keine (keine ATAS-Läufe seit 13.12.) |

Es gibt keine Forward- oder Demo-Trades seit dem Freeze. Es wurden auch keine erfunden.

### Reproduktion auf isolierter Kopie

- Kopie des echten Registers in einem privaten Arbeitsordner außerhalb des Repos (Hashes identisch).
- Backend auf 5035, Skript `runs.sh` (privat): je Prozess zwei Aufrufe, danach Neustart.
- Hashes ohne flüchtige Zeitstempel:

| Lauf | Konto | eindeutige Entscheidungen | Kontrollen | Status (normalisiert) | Journal |
|---|---|---|---|---|---|
| A (Aufruf 1, 2) | `8266733385ef2302` | `4f53cda18c2baa0c` | `40f9ee687345235b` | `97507b81df34cf44` | nicht vorhanden |
| B nach Neustart (Aufruf 1, 2) | `8266733385ef2302` | `4f53cda18c2baa0c` | `40f9ee687345235b` | `97507b81df34cf44` | nicht vorhanden |
| C ohne `FOB_SHADOW_FORWARD_DIR` | registrierte Ansicht: **4/4 ok** | `4f53cda18c2baa0c` | `f6ab6aba94832cb4` | neuer Status: **Quelle fehlt** | – |

- Quelle und echtes Register waren nach allen Läufen unverändert (SHA256-Liste verglichen).
- Der rohe Status unterschied sich zwischen A und B nur im Zeitstempel des Kontrollpunkts. Normalisierung (ohne `generatedUtc` und ISO-Zeiten) in `research/alpha/export/build_forward_check.py`; Tabelle `repro_hashes.csv` im Paket.

## 2. Schärfere Prüfungen (außerhalb des eingefrorenen Pfads)

`/api/backtest/ofv2/forward/shadow/status` (neu, `OrderflowV2Service.ShadowStatus.cs`) ruft `ShadowCompare` unverändert auf. Dann prüft es:

| Mangel in Shadow.cs (eingefroren) | Diagnose im Status |
|---|---|
| „Quelle nur lesend“ ist konstant `true` | Hash von Ledger und Dateiliste vor und nach dem Aufruf. Dazu: „Quelle vorhanden“ |
| P1 ⊆ P0 ist trivial (beide aus derselben Rohliste), bei 0 Signalen erst recht | „P1 genommene Longs = 0“ und „Rohkandidaten gleich“. Ohne Daten heißt das Ergebnis **keine Daten**, nicht ok. Dass P0 jeden P1-Trade nimmt, wird nicht verlangt (Beispiel #176 am 13.11.). |
| IOException beim Journal wird verschluckt | „Journal vollständig“ (erwartete gegen vorhandene Entscheidungen, Dubletten) und „Journal nur angehängt“ (Präfix-Hash am Kontrollpunkt). `ShadowDiag.AppendJournal` meldet Schreibfehler; er gehört zum Kernfix, ist **nicht aktiviert**. |
| keine Kontraktprüfung im NY-Vortagsprofil | Statuszeile je NY-Session mit erwartetem Kontrakt laut Rollkalender |

- „läuft“ (grün) gibt es nur mit gestartetem Konto, ohne Lücke und ohne fehlgeschlagene technische Prüfung.
- Fehlende Quelle, Schreibfehler und leere Daten ergeben nie „läuft“.
- Eine vollständige Session ohne Signal ist legitim.
- Tests: `ShadowStatusTests` (11).

### Bootstrap: was implementiert ist

- **Historisch** (`research/alpha/robust/alpha3_stats.py`, `block_bootstrap_diff`):
  - stationärer Bootstrap nach Politis/Romano, mittlere Blocklänge 5 Tage, zirkulär
  - B = 10 000, Seed 13122026
  - Konfidenzintervall aus Perzentilen
  - p **zweiseitig zentriert** = 2·min(P(b̄−m ≥ m), P(b̄−m ≤ m))
- **Vorwärts:** Das Register nennt einen „einseitigen Day-Block-Bootstrap, B = 10 000, Seed 13122026“.
  - Er ist **nirgends implementiert**.
  - Blocklänge und formale Nullhypothese sind im Register **nicht festgelegt**.
  - Der Vorschlag steht im Entwurf `ALPHA3_FORWARD_REGISTER_02_DRAFT.md`. Er wurde bei 0 Vorwärtstagen gewählt, also ohne Einfluss eines Ergebnisses. Er ist nicht aktiviert.

### Bewertungsregeln (unverändert)

- P0 bleibt Referenz, P1 handelt nur virtuell.
- Zwischenstand frühestens nach 20 Kontotagen und ≥ 10 P1-Trades. Entscheidung nach 120 Kontotagen.
- Kein automatischer Wechsel.

## 3. Ergebnisansicht

- **Command Center:** Datenstand oben (Status, vollständige Sessions, Kontotage, Trades P0/P1, letztes Einlesen, Journal, Sperrgrund, nächster Schritt).
  - Die Behauptung „läuft in ATAS“ ist entfernt.
  - „4/4“ heißt jetzt „Teilprüfung“ und ist nie grün.
  - Ohne Kontotag zeigen die Tageskacheln „–“ statt 0 USD.
- **Forward Test:** dieselbe Kopfzeile. Technische Prüfungen und Datenbereitschaft stehen getrennt.
  - Ablauf: Sessionstabelle → Tag (`fday`/`fsess` in der URL) → Journal des Tages → Replay.
  - Das Replay ist gesperrt, solange keine Sessionsdatei vorliegt; der Grund steht daneben.
  - Danach geht es zurück zur Sessionstabelle.
  - Die drei Quellen sind getrennt: echte Simulator-Fills (nur ATAS), Modell (diese Ansicht), historisches Beispiel (13.11. → Explorer).
- **Funded & Auszahlungen:** Blockauswertung `ALPHA3-MONEY-BLOCKS-01`, drei Perspektiven. Werte Flex, 1 Tick:

| Kennzahl | P0 | P1 |
|---|---|---|
| ab hypothetischem Funded-Start, gleiche 129 Starts: Block 1+2 ohne Zahlung | 135/258 | 148/258 |
| Median Block 1+2 | 0 | 0 |
| kumuliert bis Funded-Tag 60 (Median) | 698,62 | 933,52 |
| alle Starts, gepoolt | 628 Blöcke/166 Starts, Median 0 | 635 Blöcke/166 Starts, Median 654,08 |
| gewichteter Median (1/Blockzahl je Start), kein Median der Mediane | 0 | 0 |
| ab Eval-Kauf: erster Eingang, nur Konten mit Eingang | 108 von 165, Ø 117,76 Tage | 95 von 165, Ø 96,09 Tage |
| echte Zahlungen | keine Belege | keine Belege |

  - Alle übrigen Konten haben im Beobachtungsfenster keinen Eingang. Ein pauschaler Wert von 95 Tagen gilt nicht.
  - Bekannte Nullen nach Kontoverlust werden getrennt von „nach der Beobachtungsgrenze“ gezählt.
- **13.11.2026:** P1 − P0 = +167 USD (1 MNQ, 1 Tick). Davon entfallen +501 USD auf diesen Tag, ohne ihn sind es −334 USD.
  - Getrennt davon: Fair60-Bestehen mit 3 MNQ steht 59:61.
  - Bei 2 Ticks: +197 / +503 / −306.
- **Klicktest:** Edge headless über CDP mit 1440, 820 und 390 px Breite. Ablauf Start → Forward → Tag → Journal → Replay-Sperre → zurück → Browser-Zurück → historisches Replay 13.11. → Geld → Lab.
  - Alle Schritte sind ok, ohne Konsolenfehler und ohne horizontale Überbreite.
  - Bei 390 px nimmt die globale App-Seitenleiste etwa zwei Drittel der Breite ein. Sie ist bestehende Hauptnavigation und wurde nicht verändert.
  - Behoben: verschachtelte `<table>` in vier bestehenden Tabellen (React-Warnung).

## 4. Reproduzierbarkeit

- **K1–K5:** K4 hat den Primärtest verfehlt, deshalb wurde kein Netto berechnet. K1, K2, K3 und K5 sind negativ. Das Urteil bleibt VERWERFEN.
- **ML** (`research/alpha/ml/alpha3_ml_diag.py`, Lauf `ALPHA3-ML-DIAG-01`; das Original `alpha3_ml.py` und `ALPHA3-ML-01` sind unverändert):
  - Eingabematrix JSON gegen Parquet: 130 Zeilen, gleiche Reihenfolge, bitgleich, Labels identisch.
  - **Elastic Net, Export 2/+361 gegen Wiederholung 12/−66:**
    - Ursache: saga ohne `random_state` zieht aus dem globalen NumPy-Zufall, der Export lief ohne Seed.
    - Je `random_state` 0–19 entstehen fünf verschiedene Ergebnisse. 3 → 2/+361 (Exportwert); 0 und 7 → 12/−66; mit globalem Seed 13122026 zweimal 12/−66.
    - 0 ConvergenceWarnings. Eine von 93 Wahrscheinlichkeiten liegt innerhalb ±0,01 um 0,5.
  - Gradient Boosting: Dieser Lauf reproduziert den Export exakt (AUC 0,4679). Codex' abweichende AUC (0,4792) bei gleichem 28/−79 lässt sich ohne dessen Plattformangaben nicht klären.
  - Logit und Forest: überall identisch.
  - Versionen: Python 3.13.9, NumPy 2.3.5, scikit-learn 1.8.0, Threads 1.
  - **stop_pts:**
    - Das Original hängt vom Fill ab: Verschiebt man den Fill um 1 Punkt, ändert sich das Merkmal.
    - Korrigiert wird aus dem Signalpreis gerechnet; der Invarianztest ist bestanden.
    - Bei 136 von 172 Trades weicht der Fill vom Signal ab.
  - **Getrennte Korrekturen:** Embargo in Handelstagen statt Kalendertagen, Log-Loss-Basis aus der Trainingsrate, Stop aus dem Signal sowie alle drei zusammen.
    - Kein Modell schlägt in irgendeiner Variante das ungefilterte Ergebnis (+1668,5 USD, 1 MNQ, OOS).
    - Kein Training auf Vorwärtstagen.
- **Builds und Tests:** Ergebnisse stehen im Arbeitsbericht.
- **Nicht prüfbar, weil ATAS bzw. Daten fehlen:**
  - Import einer echten Vorwärtssession
  - Vorwärts-Replay mit Daten
  - Abgleich echter Demo-Fills
  - Kontraktnachweis je Session
