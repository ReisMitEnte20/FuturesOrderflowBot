# Handoff — Aktueller Projektstand

> Stand: **2026-12-26, abends** (oberster Abschnitt). Historische Phasen siehe unten.

## Direktive 08 PROJECT NEXUS (mit Korrektur: keine NQ-Beschaffung)

**Ort:**
- Worktree `A:\Projects\FOB-nexus`, Branch `feature/project-nexus`.
- Sicherungsbranch `backup/genesis-vor-nexus-20261226` = `0a90f260`.
- Kein Merge nach main.

**Ergebnisse (alle Dateien in `docs/nexus/`):**
- **Engine:**
  - EXEC-V2.0/2.1: Fill streng nach Entscheidungszeit + Latenz, Zeit-/Flat-Ausstieg mit Latenz, Burst-Stop.
  - MTF-V1.0: kausale Kerzen, präfix-invariant.
  - Fehler D1–D13 siehe `ENGINE_CAPABILITIES.md`.
- **NQ-Audit:** keine NQ-Ticks in der DB; alle Tick-Studien nutzten MNQ (`NQ_DATA_AUDIT.md`).
- **M1 ES/MNQ** (852 DEV-Tage, beschreibend):
  - kein ES-Vorlauf; MNQ führt minimal bei 1–15 s;
  - Orderflow wirkt nur gleichzeitig (`MARKT_ES_MNQ_ERGEBNIS.md`).
- **NEXUS-CORE-1.0** (eingefroren, `locks/NEXUS_KERN.lock.json`):
  - 5 Ebenen (Größen-Gate, Tagesrichtung, N1/N2, Orderflow als Timing, Veto).
  - Primärtest KOMBI-FULL: 140 Trades, +1.313 USD, PF 1,51, p = 0,024.
  - **VERWORFEN**: ohne die 10 besten Tage −195,50 USD.
  - Stress beschreibend: Schlupf 5 Ticks +993, Latenz unkritisch (`NEXUS_KERN_ERGEBNIS.md`).
- **Diagnose** (`WHY_STRATEGIES_FAILED.md`): 70 % der Varianten schon brutto ≤ 0; Selektion statt Edge.
- **Literatur** (`NEXUS_LITERATURE.md`): 56 Quellen.
- **Register und Bericht:** `NEXUS_RESEARCH_REGISTER.md`, `ASTRA_NEXUS_REPORT.md` (35 Antworten).
- **Experimentregister:** 243 Zeilen: M1, 15 × CORE1, CORE1-STRESS.

**Tests (am 26.12. geprüft):**
- Python nexus: 91 Tests grün (Kern 20, Stress 3, Diagnose 25, EXEC 8 + 3, MTF 7, M1 12, Sitzungsexport 13).
- `python -I -m unittest discover -s research/nexus -p "test_*.py"`
- `dotnet build -c Release`: 0 Fehler. `dotnet test -c Release`: 1533/1533, davon 20 NEXUS-Tests.
- `dashboard`: `npm test` 404/404, `npm run build` ok. `package-lock.json` unverändert.

**Dashboard „NEXUS Research Lab“ + Blind Replay** (`NEXUS_DASHBOARD.md`, `BLIND_REPLAY.md`):
- Route `/nexus` und `/nexus?view=blind`. API `/api/research/nexus/*`, rein lesend und virtuell.
- 8 Sitzungen exportiert (2 Lab, 6 Blind) nach `A:\FOB-Data\_state\nexus\sessions`.
- Entscheidungsprotokolle des Kerns unter `...\nexus\decisions` (Blind-Sitzungen nach ID benannt).
- Stand 26.12. abends:
  - Der API-Host auf :5034 läuft aus `FOB-nexus`.
  - Die NEXUS-Oberfläche läuft auf :5900. Auf :5899 läuft weiter das GENESIS-Dashboard; es wurde nicht gestoppt, weil unklar ist, wer es gestartet hat.

**Offen:** Entscheidung über den Pull Request (kein Merge durch Claude). Weitere Blind-Sitzungen exportieren (Ziel 50).

**Nächster Schritt:** Entscheidung durch Astra (Bericht, Antwort 35). VAL bleibt geschlossen.

## Direktive 06 (Orderbuch-Replay) – abgeschlossen ohne Lauf, pausiert durch Direktive 08

- **Installiert:**
  - FobDepthRecorder 1.0.0 (SHA-256 `7B0829EF…2CE2ED`, 21/21 C#-Tests) im ATAS-Indikatorordner.
  - Er hängt an **keinem** Chart, es gibt keine Tiefendaten.
  - Sicherung des ATAS-Zustands vor der Installation unter `D:\FOB-Forward\backup\install-20261226-120908-depth\`: 133 Dateien mit SHA-256-Manifest.
- **ATAS:**
  - Am 26.12. regulär neu gestartet (8.0.16.385). Das angebotene Update 8.0.16.387 wurde **nicht** eingespielt.
  - PULSE: gestoppt, nicht scharf. Tick-Recorder im Modus `live`.
  - Der Wiedergabemodus im Arbeitsbereich BOT wurde vom Nutzer geöffnet und bleibt unberührt.
- **Kein Replay-Test gelaufen:** Direktive 08 pausiert die historische Orderbuchbeschaffung vollständig. Keine Käufe, keine kostenpflichtigen Feeds, kein L2-Replay-Download.
- **QA-Bereich:** `docs/genesis/register/DOM_QA_BEREICH.json` steht auf `pausiert_unbenutzt`. Nutzung erst nach neuer Freigabe.
- **ATAS-Doku, lokal per Binärsuche in 8.0.16.385 bestätigt:**
  - `IMarketDepthHistoryProvider.GetMarketDepthHistoryAsync`:
    - liefert Level-Änderungen, frühestens im 1-s-Raster, nur mit dxFeed ORCS;
    - laut offizieller Warnung driftet ein daraus nachgebautes Buch und kreuzt sich irgendwann.
  - `IOnlineDataProvider.GetMarketDepthSnapshotsAsync` liefert nur Endzustände und ist ratenbegrenzt.
  - Die Connector-API deckt nur Live-Daten ab.

## Anschlussauftrag v2: S34-Latenzuhr, Orderbuch offline, Grünauer-Abgleich – `feature/project-genesis`

- **Kontrollwerte (§2):**
  - Beim Referenzstand `7c772e92` stimmen alle Registerzahlen mit Astras Angaben: 225 Zeilen (DEV 209, Y2019 8, Y2020 8),
    127 Strategien, 215 Kombinationen, 133 configIds.
  - Zeilen 68 und 84 (S9/Q03, S12/X07) enthalten `pHolm: NaN`.
    - Ein strenger JSON-Leser lehnt sie ab. Sie zählen trotzdem mit, der Wert gilt als unbekannt.
    - In einer Testkopie wurde eine kaputte Zeile als ungültig gemeldet, die übrigen Zahlen blieben gleich.
  - Aktuell: 226 Zeilen (DEV 210), 127 Strategien, 216 Kombinationen, 134 configIds.
- **DIAG34** (Freeze `cdcc16a8`, Ergebnis `df79a4c3`, `docs/genesis/DIAG34_LATENZ_ERGEBNIS.md`):
  - 457 von 1.212 S34-Füllungen lagen vor ES-Entscheidung + 100 ms (37,7 %; Vorlauf Median 35,7 ms, höchstens 99,9 ms).
  - Korrigiert: netto −6.123,50 → −6.078,50 USD (+45). Das Urteil über S34 bleibt.
  - Gleichheit geprüft: 466/466 Tage; ein zweiter, sequenzieller Leser kommt auf dieselben 1.212 Füllungen.
  - Statische Prüfung: Die anderen Studien auf demselben Ausführungspfad sind alle schon als durchgefallen erfasst. Gemessen wurde
    nur S34.
- **Orderbuch offline** (`3e81a632`, `docs/genesis/DOM_HISTORIE_MACHBARKEIT.md`):
  - Prüfer `depth_check.py` und Replay-QA `depth_replay_eval.py`, 36 Tests, eingefroren als DOMQA-v1.
  - Der Recorder ist weiterhin nicht installiert und nie gelaufen. Ältester belegter Tag: keiner.
  - `GetMarketDepthSnapshotsAsync` liefert laut Doku nur Endzustände je Zeitraum, keine Folge von Änderungen.
- **Grünauer** (`docs/genesis/GRUENAUER_AUSWERTUNG_2026-12-26.md`; Rohdaten und ID-Zuordnung nur lokal):
  - 853 Beiträge ergeben 190 eindeutige Situationen (DEV 119). Das Ergebnis ist bei 141 unbekannt; eine Trefferquote lässt sich
    nicht ableiten.
  - Ohne Beleg: Reihenfolge mehrerer Footprint-Zellen (0), ES-Ereignis als NQ-Ausstieg (kein Textbeleg), Stillstand mit Dauer (0).
  - Alles vorab Messbare ist schon getestet: S17/S25/S26, S16/S30/S40, S40 RECLAIM, S21/S32/S34/S41, S37/S22/S23.
  - London: keine vollständige Regel, Urteil „nicht spezifiziert“. „04:10 ET“ steht in keinem Text; es war eine Inferenz aus
    gesperrten FWD-Bildern.
  - **Keine neue Studie, kein Lauf.**
- **Dashboard (nur geprüft):**
  - 226 Registerzeilen, 0 bestanden, 40 Studiengruppen, 54 Ledger.
  - Ohne Forschungs-Ledger: S2–S4, S12, S14–S33 (S25/S26 nur Sonderexporte), S38/S39 (ohne Kandidaten), PULSE, ORACLE.
  - Befund, nicht behoben: `GenesisResearchService` macht aus NaN korrekt null, überspringt aber eine wirklich kaputte
    Registerzeile stillschweigend.
- **Neue NQ/ES-Daten:** Im Katalog gibt es nichts nach 2026-12-11. Wo die Dateien liegen, ist weiter unbekannt.
- **Aufgeräumt:** Das Edge-Fenster der Instagram-Erfassung (eigener Prozess, Debug-Port 9333) ist geschlossen. Die Anmeldung
  bleibt im lokalen Profil `A:\FOB-Data\_state\ig-session\`.
- **Register:** 127 Strategien, 216 Konfigurationen, 226 Läufe.
- **Offen (Nutzer):**
  1. Orderbuch-Test freigeben: Installation und ATAS-Neustart in einem ruhigen Fenster, dann ein Replay-Tag mit eigenem QA-Bereich.
  2. Pfad der „neuen NQ/ES-Daten“ nennen.
  3. `roll_scan_partial.json` löschen?
  4. C#-Backtests auf 0,50 umstellen?
- **Nächster Schritt:** Ohne Freigabe keine neue Marktauswertung. Mit Freigabe: Orderbuch-Testtag nach
  `DOM_HISTORIE_MACHBARKEIT.md` §5.

## POI-Haltequote, Grünauer mit Login, historisches Orderbuch, Seite „Forschung“ repariert – `feature/project-genesis`

- **POI-Frage (Nutzer-Korrektur 09:35):** Gemeint war, ob eine POI-Zone *generell* hält, nicht nur an bärischen Tagen.
  - Antwort im Nachtrag `STUDY40_NACHTRAG_POI_KONTEXT.md`, Abschnitt „Hält eine POI-Zone generell?“ (`5152ce1d`).
  - Methode: symmetrischer erster Durchgang ±N Ticks binnen 30 min gegen Zufallszeitpunkte.
  - Ergebnis: Zonen halten zu ~50 %, genau wie Zufall (MNQ 50,2/50,1/49,2 % gegen 49,6/49,6/49,4 %). Bester Typ ist der Vortages-POC mit 52–53 %.
  - Ein Abpraller bräuchte bei Ziel = Stop etwa 56 % (8 Punkte, MNQ). Register: `POSTHOC-POI-HOLDRATE`.
- **Grünauer mit Login:**
  - Der Nutzer hat sich selbst in einem getrennten Edge-Profil angemeldet (`A:\FOB-Data\_state\ig-session\`, nicht im Repo). Kein Passwort gesehen, keine Cookie-Werte gelesen.
  - REST-Endpunkte antworten auch eingeloggt mit 404. Funktioniert hat passives Scrollen des Profils und Mitlesen der eigenen GraphQL-Antworten der Seite über CDP.
  - **758 von 925 Beiträgen** (689 mit Text) liegen lokal unter `A:/FOB-Data/_state/research/gruenauer/`. Danach lädt Instagram nichts mehr nach.
  - Rohdaten bleiben lokal. Auswertung: siehe nächster Eintrag, sobald fertig.
- **Historisches Orderbuch:**
  - Möglich ist nur ATAS Market Replay im Modus „Ticks und Orderbuch“ zusammen mit dem gebauten, nicht installierten `research/atas-depth-recorder`. Der schreibt nach `<Kontrakt>_replay` und markiert nie als echt.
  - Wie weit die Historie reicht, ist unbekannt (lizenzabhängig; Forum: höchstens 1 Tag je Replay).
  - Was es gibt, fällt fast sicher in die gesperrten Blöcke CMP/FWD. Für DOM-Forschung bräuchte es eine eigene Aufteilung als neue Registerversion.
  - **Wartet auf Freigabe:** Installation plus ATAS-Neustart (Samstag, Markt zu) und ein Replay-Testtag, um die Reichweite zu messen.
- **Seite „Forschung“ repariert** (`f2a396ff`; Nutzer: „kann null interagieren, sehe keine Trades“):
  - **Ursache:** Ab S34 teilen alle Varianten einen Strategienamen, der Slug ignorierte die configId. Für S34–S41 gab es keine Trade-Ledger, und die Registerfelder heißen anders (`n`, `netUsd`, `meanDayUsd`×`days`).
  - **Neu – Export:** `research/genesis-engine/export_ledger_s34.py` liest nur die gespeicherten Tagesergebnisse.
    - Es schreibt 10 Ledger: S34, S35, S36, S37, S40 WF-300/900/1800 und S41 z2.0/2.5/3.0.
    - Trades und Netto stimmen exakt mit dem Register.
    - Jeder Trade trägt sein Instrument (MNQ/MES/Spread).
    - 40 fehlende MNQ-Balkentage wurden für das Replay ergänzt.
  - **Neu – Seite:** configId als Variantenname, t(Tag)-Spalte, Trades-Schaltfläche, Studien in voller Breite. Das Journal hat eine Instrument-Spalte, und MES-/Spread-Trades bekommen kein Replay auf MNQ-Balken.
  - **Korrektur:** Die Kopfzeile meldete fälschlich „1 Kandidat bestanden → Validierung“. Das war S35, dessen Test 2019/2020 durchfiel. Ein DEV-Pass mit durchgefallenem Prüfblock zählt nicht mehr, „Bestanden (DEV)“ zeigt jetzt 0.
  - **Tests:** npm 388/388, Vite-Build grün, dotnet 1.513/1.513.
- **Übergabe-Paket** für eine neue Claude-Instanz: `F:\GENESIS_Claude_Uebergabe_2026-12-26\`.
  - Enthält `00_GIGAPROMPT.md`, `01_KERN` (Lesereihenfolge), alle 310 MDs und alle MDs in einer Datei.
  - Liegt nicht im Repo, Datenschutz geprüft.
- **Register:** 127 Strategien, 215 Konfigurationen, 225 Läufe.
- **Offen (Nutzer):**
  1. Orderbuch-Replay-Test freigeben.
  2. Klären, wo die „neuen NQ/ES-Daten“ liegen.
  3. `roll_scan_partial.json` löschen?
  4. C#-Backtests auf 0,50 umstellen?

## Studien 40–41 (Kontext-Modell, NQ–ES-Spread), POI-Kontext-Nachtrag, Grünauer vollständig – `feature/project-genesis`

- **Nutzerauftrag 06:20:**
  - VAL 2024-07-01..2024-12-31 ist freigegeben.
  - Alle Indikatoren im Kontext nutzen, bis zum Durchbruch weiterarbeiten.
  - Ein GIGA-Prompt (Prompt-Generator) gilt nur als Ergänzung.
  - **Übernommen:** Zufalls-Benchmark, doppelte Kosten, Vortages-Volumenprofil und Overnight-POC, gescheiterte Auktion, VWAP 2σ, Volumen je Uhrzeit, NQ/ES-Relativstärke, Dezile, Ridge-Vergleich, Paarhandel.
  - **Gestrichen:** erneute Audits, NQ-Mini-Gebühren, Swing/Overnight, Zusatzdateien, OFI/Microprice (keine Buchdaten), Purging.
- **Studie 40** (frozen `067b33a9`, Ergebnis `STUDY40_ERGEBNIS_DEV.md`): Gradient Boosting über 11 Ereignisfamilien, 13 POI-Arten und 76 Merkmale, Walk-forward 2022H1–2024H1.
  - Gate in allen Haltedauern durchgefallen: 5/15/30 min mit −33/−45/−25 USD/Tag, t −3,9/−3,8/−1,7, Benchmark p 0,23/0,30/0,09. Ridge ebenfalls negativ.
  - Gelernt werden Tagesmerkmale, kaum Orderflow.
- **Nachtrag POI-Kontext** (`STUDY40_NACHTRAG_POI_KONTEXT.md`, beschreibend): Eine POI-Zone hält im passenden Tageskontext **nicht** besser.
  - Der Abprall beim Rücksetzer an einem Trendtag bringt brutto ≤ +0,1 Ticks.
  - Von 678 Zellen ist nur eine in beiden Märkten netto positiv, das liegt im Rahmen des Zufalls.
- **Studie 41** (frozen `2ab1a8f1`, v2 `dfc5d623`, Ergebnis `STUDY41_ERGEBNIS_DEV.md`): NQ–ES-Spread mit beiden Beinen.
  - −42,87 USD/Tag, t −17,6.
  - Die Rückkehr ist real (83 % am Ziel), bringt aber brutto < 1 Tick je Bein gegen etwa 15 USD Kosten.
- **VAL ungenutzt:** Kein Kandidat hat das DEV-Gate bestanden. Die Freigabe bleibt bestehen.
- **Grünauer:** Agent hat alles öffentlich Erreichbare gesichtet: nur 6 von 925 Instagram-Beiträgen ohne Login, dazu YouTube und PDFs.
  - Ablauf: Tageskontext → Ort (Vortages-/Tageshoch) → Kaufaggression → absorbiert („Delta oben positiv, Kerze rot") → NQ short → Ziel ES-POC.
  - Getestet in S34 und S40 (ABSTOP): ohne Brutto-Vorteil. Seine Beispieltage 14.–21.12. liegen im gesperrten FWD-Block.
- **Register:** 127 Strategien, 214 Konfigurationen, 224 Läufe.
- **Daten:** Kein neuer NQ/ES-Ordner in `A:/FOB-Data` gefunden. Letzte Katalog-Änderung 25.12. 18:54, Ende des ES-Downloads.
- **Nächster Schritt (Nutzerentscheidung):** Mit Trades plus Aggressor und Marktorders ist der testbare Raum ausgeschöpft (Mechanismus-Inventar und S30–S41). Hebel sind nur noch:
  1. DOM-Rekorder installieren (Freigabe und ATAS-Neustart ohne laufende Aufnahme), damit passive Ausführung und OFI ehrlich prüfbar werden.
  2. Klären, wo die „neuen NQ/ES-Daten" liegen.
  3. `roll_scan_partial.json` löschen?

## Gebühr 0,50, schneller Wächter, Studien 34–39 (Grünauer, Noise-Area, letzte halbe Stunde, ORB, Ereignis-Bibliothek, News 08:30) – `feature/project-genesis`

- **Gebühr (Nutzerentscheidung):** neue Studien rechnen 0,50 USD je Seite.
  - Quelle `config/propfirms/lucidflex-21d.json` (`feePerSideUsd`), MES gleich angenommen.
  - `config/fees/*.example.json` bleibt unverändert, damit eingefrorene Studien (0,39) und C#-Tests reproduzierbar bleiben. Eine neue Datei in `config/fees/` würde der C#-FeeProfileProvider automatisch laden.
  - Offen: Sollen auch die C#-Dashboard-Backtests auf 0,50 umgestellt werden?
- **Speicherwächter** (`e1a277cd`, Tests 76/76):
  - Tote `procs`-Einträge wandern nach `procs/_archiv` (beim sauberen Ende und beim Start). 285 archiviert, `check()` jetzt ohne die 2–3 s Wartezeit.
  - `roll_scan_DEV.json` gelöscht (freigegeben).
  - Offen: `A:/FOB-Data/_state/roll_scan_partial.json` (54 Daten im reservierten Zeitraum) löschen? Nutzer fragen.
- **Vorprüfungen (DEV, nur beschreibend):**
  - IB-Richtung nach 10:30 trägt an gerichteten Tagen nicht mehr als an anderen (+0,05/+0,02 ATR). Deshalb wurde sie nicht getestet.
  - Rücksetzer-Ereignisse bringen der S26-Abfolge kaum Setups. Der Engpass ist Absorption plus Flip.
- **Grünauer-Recherche** (öffentliche Instagram-Embed-Seiten, kein Login):
  - Er liest den ES und handelt den NQ (Absorption am Tageshoch über dem Vortageshoch, dann Short), 09:38–10:10 ET.
  - Algo-Bot-Reel: Werbetrichter, kein Beleg.
- **Studie 34** (frozen `0a1e95d6`, Ergebnis `d795d123`), Grünauer-Kernsetup mechanisch (ES-Hoch über Vortageshoch, Stillstand, Übernahme → MNQ dagegen):
  - DEV-Gate klar durchgefallen: 1.212 Trades, Netto-R −0,25, Tages-t −5,8.
  - Schon brutto negativ: Solche Ausbrüche laufen eher weiter. Test nicht geöffnet.
- **Studie 35** (frozen `526a5e9d`, Ergebnis `6edead89`), Noise-Area-Momentum (Zarattini/Aziz/Barbon 2024) auf 1 MNQ + 1 MES:
  - **DEV-Gate bestanden:** +21,91 USD/Tag, t 2,23, beide Hälften und beide Märkte positiv. Unabhängige Nachrechnung 294/294 identisch.
  - **Test 2019/2020 nicht bestanden:** +5,96 USD/Tag, t 0,49.
  - Größter Rückgang 2,3–2,8k schon bei 1 + 1 Kontrakten. Für die Lucid-50k-Regeln ungeeignet.
- **Studie 36** (frozen `eac419a4`, Ergebnis `cc446720`), Momentum der letzten halben Stunde (Vorzeichen Vortagesschluss → 15:30, Handel 15:30 → flat):
  - DEV-Gate durchgefallen: −3,64 USD/Tag, t −0,80; DEV-B −11,20; MNQ −248, MES −2.718.
  - Große Tagesbewegungen schneiden am schlechtesten ab, also umgekehrt zur Literatur. Test nicht geöffnet.
- **Studie 37** (frozen `23c613b1`, Ergebnis `3068c185`), 5-Minuten-Opening-Range-Breakout (Seite = Farbe der ersten 5-min-Kerze, Stop am anderen Kerzenende, Ziel 10R):
  - DEV-Gate durchgefallen: +3,69 USD/Tag, t 0,46; DEV-A +14,51, DEV-B −10,56; Netto-R je Trade +0,004; 78 % ausgestoppt.
  - Test nicht geöffnet.
- **Studie 38** (frozen `ac6f0953`, Ergebnis `STUDY38_ERGEBNIS_DEV.md`), normierte Orderflow-Ereignisse NQ+ES (Punkt 2 der Nutzerentscheidung):
  - 7 Familien (BURST, ABSORB, DIVERGE, SMT, LAG, IBX, VWAPX), Schwellen = Median der letzten 20 Tage. Dazu 4 Haltedauern, mit oder gegen die Richtung, also 56 Kandidaten.
  - Auswahl nur auf DEV-A: 0 zulässig, bester t 0,49. Kein Kandidat, keine Bestätigung, kein Test. DEV-B beschreibend: alle 56 negativ.
  - Kern: Auf 2–5 min tragen die Ereignisse messbar 0,6–3 Ticks (SMT/Divergenz leichte Umkehr). Die Kosten liegen bei 4 Ticks MNQ und 2,8 Ticks MES. Das Signal ist also 3–5-mal kleiner als die Kosten.
- **Studie 39** (frozen `99cb8c0f`, Ergebnis `STUDY39_ERGEBNIS_DEV.md`), News-Schock 08:30 ET. Schock = erste Minute ≥ 3 × Median der letzten 20 Tage, etwa einer pro Woche je Instrument:
  - 16 Kandidaten, Auswahl auf DEV-A: bester CONF · 30 min · mit dem Schock, t 1,34 (Schwelle 2,0). Kein Kandidat, kein Test.
  - DEV-B beschreibend: Das Muster kehrt sich um. Die Fortsetzung 2021–22 war ein Regime-Effekt der Inflationsjahre.
- **Dashboard** (`959d113f`): Register-Einträge „S34-…“ bis „S39-…“ werden jetzt als STUDY34 bis STUDY39 gruppiert und mit Protokoll und Ergebnis verknüpft. Tests 1.506/1.506.
- **Kein Kandidat, kein VAL-Antrag.** Register: 125 Strategien, 208 Läufe (davon 56 aus S38 und 16 aus S39).
  - Y2019/Y2020 wurden insgesamt schon für 8 Hypothesen genutzt (C02, S22B, S23, S24, S25, S28, S29, S35). Weitere Tests dort brauchen eine Mehrfachtest-Korrektur.
- **Nächster Schritt** (Nutzerentscheidung):
  - Beim Scalping sind die Kosten die Grenze (S38). Bei großen Bewegungen fehlt eine stabile Richtung über die Regime (S39).
  - Ehrliche Hebel:
    1. DOM-Rekorder installieren (gebaut, nicht installiert; braucht Freigabe und einen ATAS-Neustart ohne laufende Aufnahme). Nur damit lässt sich passive Ausführung ehrlich prüfen.
    2. Forward-Daten.
    3. VAL nur mit Freigabe.
  - Jeder weitere Test auf 2019/2020 schwächt dessen Aussagekraft.

## Backtest-Audit, Kontext-Atlas NQ+ES, Regime-Atlas – Studien 30–33 (Nacht 25./26.12.2026) – `feature/project-genesis`

- **Bericht:** `docs/genesis/ARBEITSBERICHT_2026-12-26_NACHT.md`. Die Berichtsmappe liegt lokal auf F: (`GENESIS_Bericht_2026-12-26`, nicht im Repo).
- **Audit:** `AUDIT_2026-12-26_A1_AUSFUEHRUNG.md` und `AUDIT_2026-12-26_A2_METHODE.md`.
  - A1: 1.192 Trades aus Rohticks exakt nachgerechnet. Leicht optimistisch um etwa 0,35–0,65 USD je Trade. Gründe: Gebühr in config 0,39 statt 0,50 laut Doku, S1G-Gutschrift auf alle Ausstiege, Stop nicht zum schlechtesten Sweep-Preis. `roll_scan_DEV.json` enthält Roll-Termine aus reservierten Zeiträumen, der Scan sollte begrenzt werden.
  - A2: kein Look-ahead, kein Leck. Gescheitert sind die Kandidaten an Auswahl aus etwa 90.950 DEV-Auswertungen, zu wenig Teststärke und Regimewechsel.
  - VAL, FINAL, CMP und FWD wurden nie geöffnet. Das Register steht bei 130 Läufen.
- **Studie 30** (frozen `235be2c2`, Ergebnis `1706ed8d`), Kontext-Atlas aus 37 Merkmalen NQ+ES auf S26-Setups, DEV:
  - Daten: 886/886 Tage gleich mit S26, 554 Setups.
  - Kein Merkmal mit |t| ≥ 1 in beiden Hälften × beiden Ausstiegen; Permutationsvergleich: von Zufall nicht unterscheidbar.
  - Die Nutzerkritik (GIF 59/60) stimmt in DEV-A und kehrt sich in DEV-B um.
- **Studie 31** (frozen `26b74546`): mechanische Ableitung ergibt K = 0, also keine Regel und kein Lauf. 2019/2020 wurden nicht erneut benutzt.
- **Studie 32** (frozen `bb098e14`, ES-Agent; Ergebnis `STUDY32_ERGEBNIS_DEV.md`), S26-Abfolge auf ES 2RxV mit NQ als Partner, DEV:
  - Portprüfung 8/8 exakt; 882/882 ES-Tage; 201 Setups (NQ 554).
  - Basis negativ: R2 −0,17/−0,25 R, T60 +0,04/−0,31 R.
  - Kein Merkmal mit derselben Richtung auf NQ und ES (0 von 37, Zufall erwartet 1,1–1,3). Gegenprüfung durch die Hauptsitzung bestanden (Tests 9/9, Freeze, Port-SHA, Kosten, eigene Permutation).
- **Studie 33** (frozen `8da76d8a`, Ergebnis `2099d7fd`), Regime-Atlas:
  - Verteilung: Trendtage 48/40 %, Rücklauftage 12/10 %, Rangetage 40/50 %.
  - Orakel: an Trendtagen „mit Tagesrichtung“ stark (+0,56/+1,81 R T60), „gegen“ stark negativ. Rücklauftage verlieren in beide Richtungen.
  - IB-Effizienz bis 10:30 kündigt Trendtage mäßig, aber stabil an.
  - Die Setup-Trendmerkmale erkennen die Tagesrichtung zu 80–90 %. Die Bewegung ist dann aber großteils schon gelaufen.
  - Gegenprüfung mit eigenem Code bestanden: 80 Zufallstage exakt gleich (Typ, Maße, ATR20 kausal); O2/O3 Zelle für Zelle identisch.
- **GIFs/Bilder:** 59b/60b (Schlussbild „Kontext-Prüfung“) liegen in `Downloads/GENESIS_GIFs_2026-12-25` und auf F:; dazu Atlas-Diagramme S30/S32 und das Regime-Diagramm S33 auf F:.
- **Kein Kandidat, kein VAL-Antrag.**
- **Nächster Schritt** (braucht Nutzerentscheidung):
  - mehr Ereignisse schaffen: normierte Schwellen für 2019/2020, breitere Setup-Familie; NQ+ES poolen nur mit Vorsicht (S32: ES bringt wenig Ereignisse, Merkmale wirken nicht gleich)
  - dann genau eine vorab festgelegte Hypothese testen, mit Teststärke-Rechnung; Kandidat „früh in Trendrichtung an Tagen mit gerichteter erster Stunde“
  - die echte Gebühr je Seite in config klären
- **Betrieb:**
  - Der Speicherwächter pausiert unter 8,57 GB frei (25 %). Ein Spiel (~6 GB) und doppelte MCP-Server alter Chats (~3 GB) drückten den Speicher.
  - `check()` kostet etwa 3 s je Aufruf, weil `procs/` 283 Dateien hat. Aufräumen nur mit Freigabe.
  - Das Dashboard wurde nachts vorübergehend gestoppt und am Ende wieder gestartet (:5034/:5899).

## Engine-Ansicht im Dashboard, Studien 26–29 durchgefallen (auch K02), ES-Download fertig (2026-12-25, ~20:00 MEZ) – `feature/project-genesis`

- **Bericht:** `docs/genesis/ARBEITSBERICHT_2026-12-25_ABEND.md`; Berichtsmappe lokal auf F: (nicht im Repo).
- **Dashboard – Engine-Ansicht** (`EngineView.tsx`, `engineViewDraw.ts`, `lib/engineView.ts`, Commit `1a9188c7`):
  - gleiches Bild wie die Engine-GIFs: VWAP, Vortag/Overnight/Vorwoche, HVN 1 Tag/4 h/60/30/15 min, LVN, RTH-Profil, Ticks und
    4RxV mit Δ/Min-Δ/Max-Δ live;
  - Maus (Zoom/Pan/Klick), Tasten, Abspielen „wie GIF“/Auto;
  - Umschalter „Ansicht: Engine | Klassisch“; nur für Trades mit `ctx`-Export (Studie 26).
  - Neu: Auswahlfeld „Regel“ in der Trade-Liste. Gleiche Einstiege unter mehreren Regeln werden erkannt (`hasSharedEntries`,
    `mixedNote`), statt sie doppelt zu summieren.
  - Prüfung: tsc 0, npm test 387/387, Build OK.
- **Trade-Export Studie 26** (`research/genesis-engine/export_s26.py`): 385 Trades unter `A:/FOB-Data/_state/research/trades/S26`,
  385/385 nachgerechnet.
  - 41 Pilot-Trades plus `ANY|TREND|0.4|POS|R2` (173) und `…|T60` (171) über DEV.
- **Studie 26** (Commit `8f783809`, Ergebnis `ed60f2e2`): in der DEV-A-Auswahl durchgefallen; A/B laufen gegeneinander
  (Rang −0,74/−0,94/−1,00).
- **Studie 27** (Commit `539b0063`, Ergebnis `add0e247`): Auswahl `ANY|T50|0.4|POS|R3`. DEV-B: 89 Trades, PF 0,91, −119,32 USD,
  9/10 Kriterien verfehlt.
  - Gleichheit mit den S26-Trades an allen 886 Tagen belegt.
- **Mehrfachtests:** N bekannt 140, konservativ 170.
- **Falle:** `ANY|TREND|0.4|POS|T60` sah auf DEV-B gut aus (57 Trades, PF 1,81), war auf DEV-A aber flach (PF 1,03).
- **Studie 28** (frozen `9f076e91`, `study28.py`) hat genau diese Regel unverändert auf Y2019/Y2020 geprüft (418 Tage).
  - Vorab bestand die Gleichheitsprüfung gegen S26: 8 DEV-Tage, 6 Trades identisch.
  - Ergebnis: 72 Trades, PF 0,98, −15,86 USD S1G, 8/10 Kriterien verfehlt, **durchgefallen**.
  - Register 126 → 128. Die Familie S26/27/28 ist geschlossen; kein VAL-Antrag.
- **Studie 29** (frozen `5f47564c`, `study29.py`): erste Prüfung des besten Kandidaten Studie 7 K02 außerhalb von DEV, auf
  Y2019/Y2020.
  - Eigener 1-min-Cache unter `A:/FOB-Data/_state/research/bars1m_y2019_2020`: 418 Tage, 12 PARTIAL ausgelassen.
  - Gleichheitsprüfung gegen S7 bestanden: 13 Trades identisch.
  - Ergebnis: 255 Trades, PF 0,73, −3.975,90 USD (S1), jedes Quartal negativ, pDir 1,00, 9/11 Kriterien verfehlt,
    **durchgefallen**.
  - Register 128 → 130. **Kein Kandidat übrig.**
  - Vorschlag (braucht Nutzerentscheidung): Regime explizit messen, dann Regeln je Regime vorab festlegen; Prüfung auf ES und
    neuen Daten.
- **ES-Download fertig:** 1.914 vollständig, 52 PARTIAL, 17 geschlossen, 2 SOURCE_INVALID.
  - Fix `05f49515`: Trades außerhalb der Session sind ein Tagesfehler, kein Pausengrund.
  - Monitore: ES :5912, NQ :5911.
- **RAM:** resource_guard hat S27 einmal abgebrochen (4,9 GB frei). Ursachen: aces ~4 GB und doppelte MCP-Server alter Chats ~3 GB.
- **Offen:** ABUB-GIFs rendern (Extraktion 10/10 geprüft); Engine-Kontext für ältere Studien; ES-Parameter skalieren. VAL bleibt
  zu (kein Kandidat).

## PARTIAL-Tage mit Lückenmaske, Literatur, Studie 25 im Dashboard-Replay (2026-12-25, ~10:40 MEZ) – `feature/project-genesis`

- **Nutzerentscheidung:** PARTIAL-Tage bleiben wie sie sind und werden bei MNQ und ES trotzdem genutzt; nur die Ausfallzeiten werden
  umgangen.
  - Umgesetzt in `research/genesis-engine/gapmask.py` (Commit `9bc414b3`, 12 Tests).
  - Nutzbar sind COMPLETE* und PARTIAL nur mit Lückengründen, sonst fail closed.
  - Gesperrt wird jede gelistete Lücke plus 5 min danach.
  - Offene Position bei Lückenbeginn: schlechtester Ausstieg.
  - Bei MNQ und ES werden die Lücken vereinigt. Lesegrenze ist das Ende von DEV.
  - Gilt nur für neue Protokolle; eingefrorene Studien bleiben unverändert.
  - DEV: MNQ 886 → 902, ES 882 → 902, gemeinsam 878 → 902 Tage.
- **Analyse** (`docs/genesis/PARTIAL_TAGE_ANALYSE_2026-12-25.md`, Werkzeug `research/data-engine/partial_review.py`):
  - An 12 DEV-Tagen ist die Lücke in MNQ und ES sekundengleich; eine CME-Meldung gibt es nicht. Ursache ist also die ATAS-Quelle,
    keine Handelspause.
  - Lücken häufen sich leicht in hektischen Phasen, einen festen Zusammenhang gibt es nicht.
  - Nebenbefund: Auch COMPLETE-Tage haben außerhalb der Kernzeit Lücken von 2–30 min; die Maske sperrt sie mit.
- **ES-PARTIAL-Tage:** Der laufende Voll-Download lädt sie automatisch ein zweites Mal (dlm: PARTIAL → redo, alte Datei gesichert,
  identisch → `apiStable`). Ergebnis nach dem Lauf prüfen.
- **Literatur-Recherche** (`docs/genesis/LITERATUR_HYPOTHESEN_2026-12-25.md`):
  - Kaum neue testbare Kandidaten. Der beste, Drift-Burst-Fade nach Abwärts-Bursts, hat nur 10–25 Ereignisse pro Jahr und ist der
    dritte Anlauf auf denselben Mechanismus.
  - Mikrostruktur-Effekte unter 1 s sind für uns nicht erreichbar.
  - Teststärke: Die Testart für Literatur-Kandidaten muss der Nutzer entscheiden.
  - Realistische Gebühren von 0,75–1,10 USD je Seite ergeben Kosten von etwa 5–6,4 Ticks je Rundreise.
- **Tests:** genesis-engine 327/327, data-engine 97/97.
- **Dashboard:** Studie 25 im Trade-Replay mit 4RxV-Panel (`RangeBarsPanel`, `rangeBarsReplay.ts`, 16 Tests).
  - Export `export_trades.py s25`: 665 Trades, **665/665 unabhängig nachgerechnet**; etwa 815 MB unter
    `A:/FOB-Data/_state/research/trades/STUDY25`.
  - Feste Kostenwerte im Exporter entfernt; alles kommt aus `config/`.
  - Prüfung: tsc 0, npm test 376/376, Build OK; Sichtprüfung per Headless-Edge.
  - Kontroll-GIF 34 und Standbilder 35/36 liegen im Download-Ordner.

## Studien 25 und 21 durchgefallen, Kontroll-GIFs, Trade-Replay, DOM-Rekorder gebaut (2026-12-25, ~09:45 MEZ) – `feature/project-genesis`

- **Studie 25** (Nutzer-Kritik am S23-GIF vom 12.01.2021): strenge Abfolge Retest → Heavy Absorption in der POI-Zone (± 4 Ticks) →
  Aggression auf 4RxV, dazu 1 min (Bubbles) und 5 min (SuperTrend), HVN 15/30/60, Min-/Max-Delta je Kerze, Trailing an Struktur (X1) bzw.
  Orderflow-Zone (X2), Ziel 2R (X3), ALL/NY/LN.
  - Eingefroren STUDY25-v1 vor dem Lauf; Register 115–117.
  - **Durchgefallen:** OOS 74 Trades, −212 USD, PF 0,88, p 0,66; 2019/2020 −72 USD.
  - Beschreibend: Grundeinstellung ohne Filter +1.959 USD in DEV (p 0,076), aber in NY schlagen Placebo-Zonen die echten. Details:
    `docs/genesis/STUDY25_ERGEBNIS.md`.
- **6 Kontroll-GIFs** Studie 25 (Download-Ordner `GENESIS_GIFs_2026-12-25`, Dateien 40–45). Jeder Trade ist unabhängig nachgerechnet,
  zusätzlich ist das Signal aus dem rekonstruierten Tageszustand neu erzeugt. Werkzeuge `gif25_*` liegen nur im Scratchpad.
- **Dashboard:** GENESIS-Trade-Replay (Backend `/api/research/genesis/trade-replay`, React `GenesisTradeReplay`) und `bestNet` nur aus
  DEV-Einträgen (Audit).
- **DOM-Rekorder** (`research/atas-depth-recorder`, Leser `research/data-engine/depth_reader.py`): gebaut und getestet, **nicht
  installiert.** Die Installation braucht die Freigabe des Nutzers und einen ATAS-Neustart.
- **ES-Daten:** DEV-Fenster fertig (911 Tage komplett, 21 PARTIAL, davon 5 Feiertage; 1 SOURCE_INVALID am 2021-04-16). Der volle Bereich
  2019-05-06..2026-12-11 lädt automatisch (`run-full.log`).
- **Studie 21 (NQ/ES, Divergenz + SMT): durchgefallen.** Automatisch gestartet um 09:17 (878/886 gemeinsame DEV-Tage), Register 118
  (**118 Einträge**).
  - OOS 406 Trades, −3.442 USD, PF 0,72, p 0,97.
  - SMT in allen 16 Varianten negativ; DIV nur 4 von 96 positiv.
  - Familie „zweiter Markt im Minutentakt“ geschlossen. `docs/genesis/STUDY21_ERGEBNIS_DEV.md`.
- **Review Studie 25** (unabhängiger Agent): kein Blick in die Zukunft, kleine Protokollabweichungen ohne Einfluss auf das Urteil (siehe
  `ARBEITSBERICHT_2026-12-25.md`, Abschnitt 7a).
  - `rollguard.py` öffnete Manifeste reservierter Zeiträume. Jetzt liest es nur bis zum DEV-Ende; bis dahin rechnet es nachweislich
    identisch, mit neuem Test.
- **Nächste Schritte:**
  1. DOM-Rekorder nur mit Freigabe installieren (ATAS-Neustart ohne laufende Aufnahme).
  2. Forward-Daten ab 14.12.2026 für Ideen, die nur nachträglich auf DEV gefunden wurden.
  3. GEX/OMM nur mit gekauften Daten (Freigabe).

## Studie 24 Intraday-Momentum: durchgefallen (2026-12-25, ~05:50 MEZ) – `feature/project-genesis`

- **Studie 24** ist ein ausdrücklicher Retest von L4-M01 / ALPHA-004 M23 / ALPHA IV H4-I01 auf MNQ-Ticks (Gao et al. 2018: erste
  halbe Stunde sagt die letzte voraus).
  - Vorab eingefroren und committet (`06b1380f`, STUDY24-v1). Register 112–114, jetzt **114 Einträge**.
  - Ergebnis: **durchgefallen.** OOS 184 Trades, +933 USD, PF 1,17; 2023 −458 und 2024 H1 −177; Bootstrap p 0,22,
    Zufallsrichtung p 0,19.
  - Die Auswahl war in allen Folds R12/SL400/!hv&day_f. In 2019/2020 +740, aber 2019 negativ; der Gewinn stammt nur aus 2020.
  - Dokument: `docs/genesis/STUDY24_ERGEBNIS.md`.
- **Beschreibend:**
  - Das Literatursignal R1 ist auf MNQ 2021–24 in jedem Jahr negativ (−7.126 USD, PF 0,75), 2020 dagegen positiv.
  - Das Vorzeichen kippt mit dem Regime. Das passt zum Gamma-Kanal (Baltussen et al.), ohne Gamma-Daten aber nicht nutzbar.
  - Die Gegenrichtung ist nachträglich gefunden, schrumpft 2023/24 und verliert 2019/2020: kein Kandidat.
- **Familie Intraday-Momentum bleibt verworfen.** Empfehlung: Die Studie-13-Kandidaten A1/A2 nicht starten.
- **Nutzerfrage „OMM“:** Am ehesten sind Options Market Maker gemeint (Dealer-Gamma/GEX als Regime-Schalter).
  - Eine kostenlose, rechtlich saubere Tageshistorie gibt es nicht: Die SqueezeMetrics-AGB verbieten den systematischen Abruf
    zum Aufbau einer Datenbank; der Gratis-Zugang von FlashAlpha hat keine Historie.
  - Möglich nur mit gekauften Daten, und dafür braucht es die Freigabe des Nutzers.
  - Quelle des Begriffs beim Nutzer erfragt (vermutlich das zweite Reel, das wegen der Login-Sperre ungelesen ist).

## Studie 21 eingefroren, Trailing-Check 17/20, Dashboard-Fix (2026-12-25, ~05:30 MEZ) – `feature/project-genesis`

- **Studie 21 (NQ/ES-Divergenz + SMT)** eingefroren als STUDY21-v1 (`123019da`, Register-Stand 109 beim Einfrieren).
  - Vorher behoben: Der Fill konnte Millisekunden nach der letzten ES-Information liegen. Jetzt gilt Fill ≥ Minutenschluss +
    100 ms; dazu ein neuer Test, an dem der alte Code nachweislich scheitert.
  - ES-Datenprüfung OK: Aggressor 100 %, Minutenrenditen NQ/ES gleichzeitig 0,87–0,96, versetzt ≈ 0.
  - Probelauf (nur Anzahlen): 36–217 Ereignisse je Tag, ungefähr 2 s je Tag.
  - **Lauf startet automatisch** über `A:/FOB-Data/_state/research/study21/chain21.sh`:
    - Auslöser: Ende des ES-DEV-Downloads, erkennbar daran, dass `run-full.log` angelegt wird;
    - Abdeckungsprüfung: mindestens 95 % der Tage und 20 Aufwärmtage;
    - danach 3 Teile und `report` ohne `--log`;
    - noch offen: Ergebnis prüfen, `report --log`, `STUDY21_ERGEBNIS_DEV.md` schreiben.
- **Trailing-Check 17/20** (beschreibend, Register 110/111, `docs/genesis/TRAIL1720_ERGEBNIS.md`):
  - kein Ausstieg macht die Einstiege profitabel;
  - Standard-Einstellung Studie 17: Original −3.133, Break-even −1.412, Break-even + Rücksetzer −3.954 USD;
  - Studie 20 bei allen Ausstiegen negativ.
- **Dashboard:** Studien mit Buchstaben-Suffix (z. B. 22B) und benannte Checks (TRAIL1720) zeigen jetzt Protokoll und Ergebnis
  an (`GenesisResearchService.Docs`, neuer Test).
  - `dotnet build` hatte 0 Fehler, `dotnet test` 1.470/1.470 bestanden.
  - Backend :5034 neu gestartet.

## Studie 23 + ES-Download läuft (2026-12-25, ~05:00 MEZ) – `feature/project-genesis`

- **ATAS wieder aktiv (Nutzer hat das Abo erneuert):** Der ES-Endloskontrakt ist im Chart, FobApiProbe meldet Instrument `ES`.
  - Ein-Tag-Test 2026-12-11: COMPLETE_SINGLE_SOURCE.
  - DEV-Fenster 2020-11-20..2024-06-30 lädt (neueste zuerst, ~15 s/Tag; Log `A:/FOB-Data/_state/genesis-es/run-dev.log`).
  - Danach lädt `chain_full.sh` automatisch den vollen Bereich 2019-05-06..2026-12-11: Original-Konfiguration aus
    `dm-es.full.json.bak`, Log `run-full.log`.
  - Fortschritt: Download-Monitor auf http://127.0.0.1:5911.
- **Studie 23** (ORB mit korrigiertem Retest, harten Filtern und Trailing-Stop; Anlass: Nutzer-Kritik an den Studie-22-GIFs):
  - Ergebnis: **durchgefallen.** OOS 150 Trades, +863 USD, PF 1,13; 2022 und 2024 H1 negativ; p 0,27–0,44.
  - 2019/2020: Auswahl −1.418 USD, Standardvariante −430 USD.
  - Dokument `docs/genesis/STUDY23_ERGEBNIS.md`, Register 107–109 (jetzt 109 Einträge).
  - Beschreibend: Halten bis 15:59 schlägt jedes Trailing in DEV. Trailing schneidet die wenigen großen Trendtage ab.
  - Die ORB-Familie bleibt geschlossen.
- **Trade-GIFs v2** (Tick-Modus, gefilterte Bubbles und Delta, HVN, Stop-Verlauf): 3 Trades der Standardvariante, unabhängig
  nachgerechnet und identisch. Werkzeuge `gif23_extract.py` (venv) und `gif23_render.py` (System-Python) nur im Scratchpad, nie
  committen.
- **Dashboards laufen** (in dieser Sitzung neu gestartet): Backend :5034 (`Artifacts__Root` = Hauptrepo-artifacts), Vite :5899,
  Download-Monitor :5911.
- **Nächste Schritte:**
  1. Sobald das ES-DEV-Fenster fertig ist (geschätzt ~08:30 MEZ): `xmarket.common_days('MNQ','ES',...)` prüfen, dann Studie 21:
     Probelauf (nur Anzahlen) → Protokoll ergänzen → einfrieren → Lauf → Bericht.
  2. Zugesagt: beschreibender Trailing-Check auf den Einstiegen der Studien 17/20. Nur beschreibend, kein Gate.

## Studien 22/22B NY-ORB + Trade-GIF (2026-12-25, ~04:30 MEZ) – `feature/project-genesis`

- **ATAS-Abo abgelaufen (Nutzer, 25.12.):** kein ATAS mehr. ES-Download über FobApiProbe und Studie 21 sind damit blockiert.
  Recorder, Bridge und Forward laufen ebenfalls nicht. Studie 21 bleibt Entwurf (`dc65d629`).
- **Studie 22** (ORB 15/30 min + OR-Volumenprofil + gefilterter Orderflow + Tages-Trend; Nutzerwunsch nach Video und Screenshots):
  - Ergebnis: Walk-Forward durchgefallen, OOS 157 Trades, +857 USD, PF 1,07, p 0,37–0,54
    (`docs/genesis/STUDY22_ERGEBNIS_DEV.md`, Register 104).
  - Beschreibend: Einfaches ORB ohne Filter mit VA-Stop und R2/EOD war in DEV in allen Jahren positiv. Filter, AGR und PT-Ziele
    haben geschadet.
- **Studie 22B** (dieselben Regeln ohne Filter, 24 feste Varianten, Test auf Y2019/Y2020, die ORB nie gesehen hat):
  - Hauptvariante OR15/RET/S_VA/R2: −876 USD, PF 0,93; nur 12/24 Varianten positiv; Rangfolge gegenüber DEV vertauscht
    (`docs/genesis/STUDY22B_ERGEBNIS.md`, Register 105/106).
  - Die **ORB-Familie ist geschlossen**. VAL bleibt zu.
- **Engine-Prüfung per GIF:** 3 Trades Tick für Tick unabhängig nachgerechnet. Fill-Index/-Preis, Stop, Exit-Index/-Preis,
  Grund und Netto sind identisch mit fastexec.
  - Werkzeuge: `gif22_extract.py` (venv) und `gif22_render.py` (System-Python mit PIL); dazu die GIFs.
  - Alles nur im Scratchpad, nie committen (marktdatenabgeleitet).
- **Nächster Schritt:** braucht eine Entscheidung des Nutzers. Ohne ATAS gibt es keine neuen Daten; DEV ist durch 22 Studien
  verbraucht. Optionen:
  - ES/NQ-Daten aus einer anderen, kostenlosen Quelle;
  - Paper-Forward ohne ATAS (Datenquelle offen);
  - VAL nur für einen echten Kandidaten (derzeit keiner).
- Dashboard-Backend (:5034) und Vite (:5899) laufen nicht mehr: Das Backend endete in der Nacht mit Exit-Code 4.
  Neustart nach Bedarf (Befehle siehe CLAUDE.md).

## Studie 20 + ES-Vorbereitung (2026-12-24, ~21:45 MEZ) – `feature/project-genesis`

- **Studie 20** (früher Einstieg sobald das Kerzen-Delta kippt, Zeit-Ausstieg T15, Tagestrend day_f; Nutzer-Idee nach den Beispiel-Charts):
  durchgefallen, OOS 129 Trades, −274 USD, PF 0,87 (`docs/genesis/STUDY20_ERGEBNIS_DEV.md`, Register 103).
  Brutto je Trade nach Slippage −2,1 bis −2,6 Ticks wie Studie 17 → vor Slippage ~0 Ticks: Absorptions-Setup ohne Richtung.
- **ES (S&P) für MNQ-Kontext:** Download-Konfiguration `A:/FOB-Data/_state/genesis-es/dm-es.json` (außerhalb Repo, Plan 1.968 Tage).
  **Blocker:** In ATAS muss ein Chart des ES-Endloskontrakts mit FobApiProbe offen sein (Nutzer-Schritt, nicht freigegeben).
  Lesebaustein `research/genesis-engine/xmarket.py` (+5 Tests): gemeinsame Tage, Raster ohne Vorgriff, Divergenz, SMT.
- **Studie 21 (Entwurf, `dc65d629`):** NQ/ES-Divergenz-Rückkehr (Mesfin 2026) + SMT, 28 Grundeinstellungen × 4 Ausstiege,
  1.008 Varianten je Fold; 6 Unit-Tests + synthetischer End-to-End-Test grün. Noch NICHT eingefroren (erst nach ES-Probelauf).
- **Ablauf ES (25.12., Nutzer-Schritt zuerst):**
  1. Nutzer: in ATAS Chart des ES-Endloskontrakts öffnen (wie `#MNQH7`), Indikator FobApiProbe darauflegen (bereits installiert).
  2. Ein-Tag-Test: `python -I research/data-engine/dlm.py run --config A:/FOB-Data/_state/genesis-es/dm-es.json --max-days 1`
     → Instrumentname in `api_probe_*.json` prüfen (muss `ES` sein, sonst `apiInstrument` anpassen), Manifest-Status COMPLETE*.
  3. Voller Lauf (~1.968 Tage, ~16 h), danach `xmarket.common_days('MNQ','ES',...)` prüfen.
  4. Studie 21: Probelauf (nur Anzahlen) → Protokoll ergänzen → einfrieren → Lauf → Bericht.
- Beispiel-Charts (chart17.py/draw17.py) nur im Scratchpad, nie committen (Marktdaten-Ableitungen).

## Studie 19 POI-Durchbruch: durchgefallen (OOS −649 USD, PF 0,51; alle Kombis ohne Filter PF 0,58–0,86; `docs/genesis/STUDY19_ERGEBNIS_DEV.md`, Register 102) (2026-12-24, ~18:45 MEZ)

## Studie 18 Limit am POI: keine zulässige Variante, alle Kombis PF 0,31–0,56; Limit-Fill bei Durchhandeln stark adversely selected, an echten POIs stärker als an Schatten-Levels (`docs/genesis/STUDY18_ERGEBNIS_DEV.md`, Register 101) (2026-12-24, ~18:00 MEZ)

## Studie 17 POI→Absorption→Aggression (Nutzer-Strategie): durchgefallen, OOS −880 USD, PF 0,73; Standard R20 jedes Jahr negativ (`docs/genesis/STUDY17_ERGEBNIS_DEV.md`, Register 100) (2026-12-24, ~17:00 MEZ)

## Studien 15/16: Orderflow im Kontext, kein Überlebender (2026-12-24, ~16:00 MEZ) – `feature/project-genesis`

- **Studie 15** (`3b784b2b`): 1.216 Konfigurationen.
  - Getestet: Zone × Absorption × Bubble, Zonen-Überlappung, Ausbruch/Retest mit großer Order, Haltedauer bis 60 Minuten.
  - 5 Kandidaten aus DEV-A, alle auf DEV-B durchgefallen.
  - Am besten war ABUB (HVN1440 + Absorption + Bubble): DEV-B +496 USD, PF 1,35. Durchgefallen an 2024H1 negativ, pDir 0,35 und Holm.
- **Studie 16** (`f46d25c9`): Walk-Forward-Regelsuche über 17 Kontext-Merkmale an 81.820 Zonenereignissen.
  - OOS 289 Trades, +204 USD, PF 1,08, p 0,30; durchgefallen.
- Details: `docs/genesis/STUDY15_ERGEBNIS_DEV.md`, `docs/genesis/STUDY16_ERGEBNIS_DEV.md`. Register: 99 Einträge.

## Studie 14 Orderflow-Scalping-Suche: kein Überlebender (2026-12-24, ~15:00 MEZ) – `feature/project-genesis`

- 996 Einstellungen über 6 Familien getestet: Heavy Absorption fade, Delta-Bubbles (Momentum und Pullback), Breakout auf Zeit-/Range-Bars, Volume-Profile-Level (Vortag/Vorwoche VA/POC, überlappende LVN), HVN-Nachbau.
- Auswahl auf DEV-A 2021–22, Bestätigung auf DEV-B 2023–24H1. Vorher eingefroren (`a0b38880`).
- Nur `LVL|PDVA|BREAK|12|T15` kam durch die Auswahl (A: +1.127 USD, PF 1,47). Auf B durchgefallen: PF 0,95, −85 USD; S2 −300 USD.
- Absorption-Fade ist in allen 432 Einstellungen auf A und B negativ.
- Details: `docs/genesis/STUDY14_ERGEBNIS_DEV.md`. Register: 91 Einträge.
- Indikator-DLLs (FuturesFlow Heavy Absorption, HVN) und IL-Dumps liegen nur im lokalen Scratchpad, nie committen.

## Vormittag 24.12.: C02X durchgefallen, Studien 12/13, Kostenmodell G26, Dashboard verknüpft (2026-12-24, ~10:30 MEZ) – `feature/project-genesis`

- **C02X** (`282dc1ca`): C02 unverändert mit Flat 15:59 auf 2019/2020, vorher eingefroren (`24dbe435`, Freigabe des Nutzers). **Nicht bestanden:**
  - K2 Bootstrap p 0,136; K4 2019 PF 0,74; K6 Zufallsrichtung p 0,15.
  - Insgesamt 347 Trades, +1.837 USD, PF 1,16.
  - Die Noise-Band-Familie ist geschlossen, die Reserve 2019/2020 verbraucht.
- **Studie 12, Scalping** (`02a352ad`): 8 Hypothesen über 60 s–5 min, tickgenau, keine bestanden.
  - X03 (Sprung ohne Nachricht → Umkehr) trägt echte Information, aber nur etwa 2 Ticks brutto.
- **Studie 13** (`aa95739d`): Literatur-Scout, kein Batch; nur 2 teilweise neue Mechanismen, beide aus der Momentum-Familie.
- **G26 Kostenmodell** (`G26_KOSTENMODELL.md`): fastexec S1 ist gemessen etwa 0,4–0,5 Ticks je Seite zu teuer.
  - Realistisch sind C_RT ≈ 2,53 Ticks in RTH bzw. 2,80 in der Nacht, statt 3,56.
  - Empfehlung für künftige Protokolle: vorab S1 + 0,4 Ticks Gutschrift je Seite festlegen; S1 bleibt Stresstest.
  - Bid/Ask aus der Live-Bridge taugt nicht als Fill-Wahrheit (ausgedünnt).
  - Nachträgliche Sensitivität nur beschreibend; das Ergebnis von Studie 12 ändert sich nicht.
- **Dashboard** (`25761ebb`):
  - Research-Ledger liegen in `A:/FOB-Data/_state/research/ledger/` (44 Varianten).
  - GENESIS-Berichte in Ergebnisse: Monte Carlo, Kostenstress, Gate-Tabelle, Journal, Vergleich.
  - Detail je Variante in Forschung, Ledger-Trades im Replay, Kandidatenkarte im Cockpit.
- **Wichtig zum Backend:** Aus dem Worktree mit Env `Artifacts__Root=A:\Projects\FuturesOrderflowBot\artifacts` starten. Sonst fehlen die alten Backtest-Berichte (23) und der Monte-Carlo-Cache.
- **Register:** 85 Einträge. **Tests:** dotnet 1469/1469, npm 346/346, Python 191/191 (venv unittest).
- **Stand der Forschung:**
  - Auf DEV sind alle testbaren Mechanismen aus Inventar und Literatur geprüft, kein Überlebender.
  - Scalping mit Marktorders ist auch mit realistischen Kosten zu dünn.
  - Für Limit-Scalping fehlen L2/Queue-Daten.
  - Nächste Hebel (Entscheidung des Nutzers): bessere Daten (MBO/L2-Historie oder Options-Gamma, kostenpflichtig), Forward-Aufnahmen mit DOM sammeln, andere Instrumente.

## Forschungsnacht: Studien 5 bis 11, Kandidat C02 „Noise-Band“ wartet auf Freigabe (2026-12-24, ~07:00 MEZ) – `feature/project-genesis` @ b8f5a79d

- **Studien 5–11**, alle auf DEV, vorregistriert und vor dem Lauf eingefroren. Kein DEV-Gate bestanden, VAL/FINAL/2019/2020 unberührt.
  - Studie 5: Vola-Überraschung H4-N03; Orderfluss in der ersten Stunde und über Nacht.
  - Studie 6: 1m-Cache und Batch-Runner, 11 Hypothesen.
  - Studie 7: Trend-/Fortsetzungsfamilie mit Beta-, Symmetrie- und Timing-Kontrolle.
  - Studie 8: Sitzungen außerhalb RTH.
  - Studie 9: Volumenprofil.
  - Studie 10: Walk-Forward-Logit, OOS schlechter als Label-Permutation.
  - Studie 11: Abdeckungs-Sweep mit `MECHANISMUS_INVENTAR.md` (187 Einträge).
- **Register:** 75 Einträge, 74 Konfigurationen; konservativ N ≈ 104.
- **Infrastruktur:**
  - 1m-Bar-Cache, nur DEV: `A:/FOB-Data/_state/research/bars1m/`, gegen Ticks 8/8 exakt validiert.
  - Profil-Cache: `profile1d/`.
  - `batch1m.py`: ein Batch braucht etwa 6 min statt über 2 h.
- **Wichtigster Befund:** Auf 30–60 min setzt MNQ eher fort, als dass er umkehrt. Fast alle knappen Kandidaten leben von der Tagesrichtung.
- **Kandidat C02 „Noise-Band“** (Zarattini/Aziz/Barbon 2024; Studie 11):
  - DEV 739 Trades, PF 1,40, alle Jahre positiv, Beta-Überschuss p 0,001, Holm 0,001.
  - Gescheitert ist er nur am alten Timing-Placebo, das nicht kausal ist: 88,5 % von dessen Gewinn kommen aus Einstiegen vor dem Signal.
  - Unabhängiges Audit `STUDY11_C02_AUDIT.md`:
    - kein Leck;
    - tickgenau identisch;
    - faire Placebo-Variante (a″) mit p < 0,05;
    - Abweichung gefunden: Flat um 16:59 statt 15:59; mit 15:59 sind es +12.146 USD bei PF 1,36.
  - Schwächen: Die 10 besten Tage bringen etwa 45 % des Gewinns; DSR nur 0,14–0,19.
- **Offene Entscheidung des Nutzers:**
  - `STUDY_C02X_PROTOKOLL_ENTWURF.md` sieht vor, C02 unverändert (Flat 15:59) auf den reservierten Blöcken 2019/2020 zu testen, die dabei einmalig verbraucht werden.
  - Teststärke: etwa 68 % bei echtem Effekt, 21 % bei halbem Effekt, 2 % Fehlalarm.
  - Vergleich und Empfehlung: `STUDY_X_VERGLEICH.md`.
  - Nicht ausgeführt.
- **Tests:** pytest `research/genesis-engine` 152/152, npm 337/337, Build OK.
- **Nächster Schritt:**
  - Bei Freigabe: Lock einfrieren → `build_bars_x` → `study_c02x` → Log → Ergebnis.
  - Erst bei Bestehen folgen VAL 2H2024 (einmalig), dann FINAL 2025 (einmalig), dann Forward/Lucid im Simulator; jeweils mit eigener Freigabe.

## Dashboard neu gegliedert, Studien 2 bis 4 auf DEV ohne Überlebende (2026-12-24) – `feature/project-genesis`

- **Dashboard** (`181d971f`):
  - Die Navigation hat jetzt 9 Punkte in 3 Gruppen (`dashboard/src/lib/navModel.ts`):
    - Trading: Cockpit, Strategien, Ergebnisse;
    - Forschung: Forschung, Backtesting, Replay, Archiv;
    - System: Daten, System.
  - Doppelte Seiten sind zusammengelegt. Hubs mit Reitern über `?sec=` gibt es für Ergebnisse, Daten, System und Archiv. Alte URLs leiten weiter.
  - LiveTrading, Signals, Pipeline und TradingDesk sind entfernt; das Cockpit hat LiveTrading übernommen.
  - Neue Seite `/forschung` (`pages/Forschung.tsx`, API `/api/research/genesis`, `GenesisResearchService.cs`). Sie zeigt:
    - Urteil und Phasen (Daten, DEV, VAL, FINAL, Forward);
    - Studien mit ihren Varianten aus `EXPERIMENT_LOG.jsonl`;
    - die Kostenhülle mit der Kostensperre;
    - die Abdeckung je Jahr.
  - Das Datencenter liest standardmäßig die GENESIS-Tick-DB; `?src=replay` zeigt den alten ATAS-Replay-Stand.
- **Research:** Alle Studien wurden vorab registriert und vor dem Lauf eingefroren. VAL und FINAL wurden nicht geöffnet.
  - Studie 2 (G01/G05/G08): kein Überlebender. Mindesthaltedauer RTH 30 s, NIGHT 1 min.
  - Studie 3 (G11/G20): kein Überlebender; alle Primärvarianten sind netto negativ.
  - Studie 4 (G06 S/R-Gedächtnis, Limit-Einstieg mit konservativem Trade-through-Fill) ist ebenfalls durchgefallen:
    - 129.635 Trades, PF 0,45, netto −254 k USD bei 1 Tick Slippage.
    - Kein Gedächtniseffekt: Abprallrate etwa 26 %, egal wie oft das Level vorher gehalten hat; echte Level schneiden schlechter ab als Placebo-Level.
    - Ergebnis in `docs/genesis/STUDY4_ERGEBNIS_DEV.md`.
  - Insgesamt 32 getestete Konfigurationen, Register 33 Einträge. Der dominierende Faktor sind die Round-Turn-Kosten von etwa 3,56 Ticks.
- **Tests:** npm 337/337, Build OK, dotnet 1459/1459 (Stand `181d971f`), pytest Studien 2 bis 4: 25/25.
- **Nächster Schritt:** Eine neue Hypothese nur mit eigener Vorregistrierung. Wegen der Kostenhülle sind nur Horizonte ab etwa 1 min und Signale mit größerer Bewegung pro Trade realistisch. Keine Nachoptimierung der gescheiterten Varianten. VAL/FINAL bleiben gesperrt, bis eine Variante den DEV-Gate besteht.


## GENESIS – Download komplett, gelbe Tage geprüft (2026-12-23, ~22:30Z) – `feature/project-genesis` @ 01191144

- **Download 2019-05 bis 2026-12 komplett:** 1.985 Werktage, davon 1.917 komplett (`COMPLETE_SINGLE_SOURCE`).
  Übrig sind 49 PARTIAL, 17 Markt geschlossen, 1 MISSING und 1 SOURCE_INVALID.
- **Regel „dünner Markt“** (`1b0d3fec`, neuer Status `COMPLETE_THIN_MARKET`):
  - Ein PARTIAL-Tag wird nur umgestuft, wenn alle drei Bedingungen gelten:
    - er hat nur Lücken in der NY-Kernzeit;
    - er wurde zweimal identisch geladen;
    - jede Lücke erwartet höchstens 3 Trades bei der Rate der 30 Minuten davor.
  - Research (P1/ORACLE) nutzt diesen Status nicht.
  - Trockenlauf auf allen 49 PARTIAL-Tagen: **keiner erfüllt die Regel**, deshalb wurde kein Manifest geändert. Selbst auf den Feiertagen von 2019/2020 wären pro Lücke 5–12 Ereignisse zu erwarten gewesen. Die 12 Tage von 2019/2020 wurden ein zweites Mal geladen und bleiben PARTIAL.
- **Preissprünge** (`01191144`, `evidence.jumpReview`):
  - Im Rollfenster gilt ein Tag nur dann als freigegeben, wenn jeder Sprung exakt (Zeit und Größe) mit Begründung geprüft wurde.
  - Alle 5 CONTRACT_UNCERTAIN-Tage sind echte Marktereignisse und jetzt `COMPLETE_SINGLE_SOURCE`:
    - 2020-03-16 und 03-18: Ende einer Limit-Down-Sperre zur Kassa-Eröffnung, dazu der MWCB-Stopp.
    - 2026-10-14, 11-23 und 12-09: Wiedereröffnung nach exakten 5- bzw. 15-Sekunden-Pausen (Velocity-Logic), kein bleibender Versatz.
  - Für die 2026-Tage gilt `rollWindow` jetzt aus dem Kalender (False); beim Download deckte der Kalender sie noch nicht ab.
  - Die alten Manifeste und `download_state` sind gesichert in `A:\FOB-Data\_state\genesis\manifest_history\20261223T222356Z_jump_review`.
  - Keiner dieser Tage liegt in DEV, P1 und ORACLE bleiben also unverändert.
- **Unverändert:**
  - 2021-04-16 bleibt SOURCE_INVALID; die Rohdatei bleibt erhalten.
  - 2026-03-30 bleibt MISSING: Die Quelle liefert zweimal 0 Trades, die Nachbartage sind lückenlos. Nachholen nur über einen ATAS-Export.
- **Hardware** (1.696 Proben, 08:17–22:25Z):
  - RAM: max 88,5 % belegt, min 3,9 GB frei (bei gleichzeitigem Spiel). Auslagerung: max 0,64 GB von 20 GB auf D:.
  - CPU: max 67 %, Mittel 9 %. Frei mindestens: A: 384 GB, C: 20,8 GB, D: 109 GB, F: 117 GB.
  - Tick-DB lesen: 41 ms pro Tag, 23 Mio. Trades/s.
  - Empfehlung: Auslagerungsdatei unverändert lassen. Der Engpass ist RAM bei Parallelbetrieb mit dem Spiel, nicht die Auslagerungsdatei.
  - Sampler gestoppt.
- **Berichte fertig (24.12.):**
  - `docs/genesis/GENESIS_ABSCHLUSSBERICHT_2026-12-24.md` (42 Fragen)
  - `docs/genesis/ASTRA_BERICHT_DIREKTIVE05_2026-12-24.md` (14 Fragen)
- **Audit-Paket:** `D:\ALPHA_RESEARCH_EXPORT\PROJECT_GENESIS_AUDIT.zip`
  - 62 Dateien, SHA256 `1803a9b6…`; Prüfsummen geprüft, Leckprüfung sauber, keine Rohdaten.
- **Tests (24.12.):** Python 136/136 OK, Lucid V2 (C#) 37/37 OK.
- **Nächste Schritte:**
  1. 4RxV Stufe 2, sobald der Nutzer exportiert hat.
  2. Neue Hypothese (z. B. Fade/Gegenrichtung) erst registrieren, dann P1 auf DEV. VAL und FINAL sind unberührt.
  3. Lucid-Fragen Q1–Q15 klären und echte Gebühren hinterlegen.

## GENESIS – P1-DEV abgeschlossen + ORACLE 1.0 ausgewertet (2026-12-23, ~22:10Z) – `feature/project-genesis` @ 0e77c2bb+

- **Download:** DEV 2021–06/2024 vollständig. 2 Fixes in `dlm.py`:
  - `fb3f97f6`: Ein einzelner Tag mit ungültigen Quelldaten bekommt `SOURCE_INVALID`, statt die ganze Warteschlange anzuhalten. Auslöser 2021-04-16: 24 Trades mit Menge 0.
  - `17c6df21`: Ein hängendes Probe-Ergebnis wird aus der fertigen `.tmp` gerettet. Auslöser 2021-02-22: Windows blockierte das Umbenennen.
  - Der Download läuft weiter mit 2020/2019 (PID vom Neustart in `A:\FOB-Data\_state\genesis\chain.log`).
- **Rollprüfung DEV** (`A:\FOB-Data\_state\research\roll_scan_DEV.json`): Ab M22 ist der Wechsel eindeutig (am CME-Rolltag oder +1 Tag). 2021 bis Anfang 2022 gibt es wegen der Nullzinsen keinen erkennbaren Sprung.
- **P1-DEV:** Keine der 19 Varianten besteht, siehe `docs/genesis/PULSE_P1_ERGEBNIS_DEV.md`.
  - Die Aufwärmphase wurde vor der Ergebnisansicht auf 21 Tage korrigiert (`0e77c2bb`). Danach sind Parallel- und Einzellauf bitgleich (45/45 Tage).
  - P2–P4 entfallen. Experimentlog: 19 Einträge.
- **ORACLE 1.0** (Astra): Urteil „kein sichtbarer Zusatznutzen“.
  - Flip 14,9 % gegen Kontrolle 19,8 % bei +50 vor −25; Differenz −4,9 pp, Intervall [−9,3; −0,5]; S1 −5,2 pp.
  - Unabhängige Nachrechnung: 1.241/1.241 Paare identisch.
  - Ablage außerhalb des Repos: `A:\FOB-Research\ORACLE-1.0\` (Prüfplan und Lock in `claude\`, Paket in `ergebnis\`). Lokaler Lauf: `A:\FOB-Data\_state\research\oracle-20261223-221141`.
- **Nächste Schritte:**
  1. Download 2019/2020 abwarten, dann Hardwarebericht (`hw_sampler.py --summary`) und Requalify.
  2. 30.03.2026 erneut prüfen.
  3. Astra-Bericht mit den 14 Fragen (Direktive 05 §13).
  4. Audit-Zip und Abschlussbericht mit den 42 Antworten.
- **Neue Hypothesen** nur mit eigener Registrierung vor dem Ergebnis. P1 ist abgeschlossen, keine Nachoptimierung auf DEV.

## GENESIS – Direktive 05: Tick-Engine, PULSE v1.0 eingefroren, P1-Läufer (2026-12-23, ~09:30Z) – `feature/project-genesis` @ 9d5e1178

- **Tick-Engine** (`tickengine.py`): on_tick/bar/session/order/fill/position. Signal-, Order- und Fillzeit sind getrennt.
  - Stop-Anker 6, Zielmodelle 5. Ein Strukturstop bleibt bei schlechterem Fill stehen.
  - Größe vor dem Auftrag mit Reserve; Überschreitung wird berichtet, nicht nachträglich angepasst.
  - `fastexec.py` ist vektorisiert und gleich der Tick-Engine. Geprüft mit 80 Seeds, auf echten DEV-Tagen 530 Trades ohne
    Abweichung, und mit `verify_trades` ohne Fehler.
- **PULSE GLOBAL v1.0** eingefroren (Spezifikation + JSON + Lock, 07:38Z, 0 Läufe davor).
  - Signale in `pulse_signals.py`: 19 P1-Hypothesen.
  - Kausal geprüft durch Prefix- und Zukunftsstörungstests sowie Mutationstests. Erkannt wurden: D3/D4-Globalquantil, Pivot zu
    früh, Kerze vor Bruchtrade, ONH vor 08:30, ABSORB-Referenz mit Zukunft.
- **P1-Läufer** `pulse_p1.py` mit Protokoll `docs/genesis/PULSE_P1_PROTOKOLL.md`, festgelegt vor jedem Ergebnis.
  - Zufallskontrolle mit 20 Seeds, Slippage 1/2/3/5, Latenz 50–500, REACH, BE+30.
  - Block-Bootstrap, Holm/BH, DSR.
  - PARTIAL-Tage gesondert; kausaler Rolltag (ATAS wechselt am CME-Rolltag oder 1 Tag später).
  - Laufzeit ~3,5 s/Tag/Worker. Regime-Engine `regime.py` (kausal, Mutationstest).
- **Lucid V2** (`LucidTraderEngineV2.cs`, 37 Tests, `docs/genesis/LUCID_ENGINE_V2.md`). Eingefrorene Dateien unverändert.
- **4RxV Stufe 2**: lesender Exporter `research/atas-rangexv-export/` gebaut, **nicht installiert**. Anleitung im README;
  die Installation macht nur der Nutzer, wenn ATAS ohnehin zu ist.
- **Hardware-Sampler** `research/data-engine/hw_sampler.py` läuft versteckt (PID 18668, Stopp per Datei
  `A:\FOB-Data\_state\research\hw\STOP`).
- **Tests**: genesis 63 OK, unter 3 Hash-Seeds.
  - Ein Testfehler kam von `hash()`-Zufall; behoben mit stabilem Seed.
  - Fehler meinerseits: zweimal vor der Testprüfung committet (`7776eb8d`, `da8a84b4`); beide Male per Folgecommit behoben.
- **Nächster Schritt**:
  1. Sobald DEV (2021–06/2024) geladen ist: `roll_scan`, dann `python -I pulse_p1.py run --workers 4` und `report --log`.
  2. Danach P2–P4 nur für Überlebende.
  3. Hardwarebericht, 30.03.2026, requalify, Astra-Bericht mit den 14 Fragen.

## GENESIS – Direktive 04: Stabilität, Register, Engines (2026-12-23, ~07:20Z) – `feature/project-genesis` @ afe688ee+

- **Absturz 07:21 MEZ (selbst verursacht)**: DuckDB-Fensterabfrage über die ganze Tick-DB. Keine Datenverluste (131 Tage verifiziert).
  Regel: nur tageweise über `research/data-engine/resource_guard.py` (60 % RAM-Budget, Pause < 25 % frei, DuckDB-Limit, Checkpoints).
- **Download**: dlm PID 9120 (Lauf 2022–2026), danach startet `A:\FOB-Data\_state\genesis\chain_2019_2021.ps1` (PID 13944) den Lauf
  ab 2019-05-06 (dm.json `from` geändert). Stand 08:18 MEZ: 340/1.985 Tage, 662,5 Mio. Trades, 13 s/Tag.
  19 Problemtage (15 PARTIAL mit NY-Lücken 60–674 s, gehäuft Jan–Mär 2026; 3 CONTRACT_UNCERTAIN → requalify; 30.03.2026 MISSING → neu prüfen).
- **Research Command Center**: `download_monitor.py` auf http://127.0.0.1:5911 (Handelstage vs. Schließtage, Kompression 33×, CPU/RAM/IO, Register).
- **Neu in `research/genesis-engine/`**: `rangexv.py` (Parität ~51k Kerzen), `features.py` (kausal), `risk.py` (fail-closed),
  `backtest.py` (tickgenau, Kosten aus config/), `verify_trades.py` (unabhängige Nachrechnung), Register v1.0 eingefroren
  (`docs/genesis/GENESIS_RESEARCH_REGISTER.md` + Lock). Tests: genesis 24/24, data-engine 63/63.
- **Bericht**: `docs/genesis/ASTRA_BERICHT_DIREKTIVE04_2026-12-23.md`. Offen: Astra-Freigaben (PULSE-Schwellen/Triggerlinie,
  ATAS-Export für Parität Stufe 2, 8 Lucid-Codeänderungen), nach Download: 30.03.2026, requalify, roll_scan, 10k-Scan 2019–2021, Regime-Engine.

## GENESIS – Kalender 2022/2023 + maximale API-Historie (2026-12-23, ~05:45Z) – `feature/project-genesis`

- **Kalender 2022 ergänzt, 2023 bestätigt:** `calendar_check.py` misst die Handelszeiten an allen Sondertagen aus API-Ticks:
  49/49 PASS (Halt 13:00 ET, 25.11.2022 13:15 ET, Karfreitag 2022 + 26.12.2022 ohne einen Trade, Karfreitag 2023 bis 09:15 ET).
  CME-Webseiten/Archiv-Abruf durch Auto-Modus blockiert → offizielle Quellen nur über den Kalender-Agenten/Suchauszüge.
- **Rolls H19–Z22** (offizielle CME-Tabelle): `research/data-engine/cme-equity-rolls-history.json`, nur Daten-Engine; produktiver
  Rollkalender unverändert. `roll_scan.py` misst den tatsächlichen ATAS-Wechsel je Roll (nach Abschluss der Downloads laufen lassen).
- **Max. Historie:** API liefert MNQ ab Starttag 06.05.2019 (03.05.2019: 0 Trades = vor MNQ-Einführung). Stichproben 2019–2022 sauber
  (Seite 100 %, keine Zeitrückläufe, byte-genau rekonstruierbar), bis ~Mitte 2022 nur ms-Auflösung. Belege: `A:\FOB-Data\raw-audit\genesis-probes`.
- **Warteschlange:** Warteprozess `A:\FOB-Data\_state\genesis\chain_2022_2023.ps1` startet nach dem Ende des Laufs 2024–2026
  automatisch 2023→2022 (nicht bei STOP-Datei oder Pause); Protokoll `chain.log`. 2019–2021: nur Stichproben, kein Download freigegeben.

## PROJECT GENESIS – historische Tickdatenbank (2026-12-23, ~05:15Z) – Branch `feature/project-genesis` @ 69e1549a

- **Pipeline (neu, geprüft):** `research/data-engine/tickdb2.py` (Format `fob-tickdb-2`, 2,7 Byte/Trade), gestufter Import
  RAW_DOWNLOADING → … → RAW_RETIRED mit Vergleich je Trade, kanonischer SHA-256, byte-genauer Rekonstruktion der Rohdatei und
  verifiziertem Backup; Rohdateien nur aus dem eigenen Staging gelöscht. `storage_guard.py` (Reserven, Junctions, Hochrechnung),
  Q1–Q15 je Tag im Manifest. Behebt: API-Modus übersprang Rohdaten-Prüfung/-Aufbewahrung. Tests: 44/44 (`python -m unittest test_data_engine`).
- **Ablage:** Primär `A:\FOB-Data\TickDB-Continuous`, Backup `D:\FOB-Data-Backup\TickDB-Continuous` (anderes physisches Laufwerk),
  Audit-Rohproben `A:\FOB-Data\raw-audit`. Alte DB `F:\ATAS_Data\TickDB-Continuous` (v1, 3 Tage) unverändert.
- **Phase A bestanden** (12 Tage, 2022–2026): alle Tage Primär + Backup bit-genau. 28.11.2025 = CME-Ausfall (kein Datenfehler),
  05.01.2026 PARTIAL (reproduzierbare Serverlücke 235 s). ATAS-Endloskontrakt rollt Z5→H6 erst zur Sitzung 16.12.2025 (+253 Pkt).
- **Läuft:** Jahre 2026→2024 (`A:\FOB-Data\_state\genesis\dm.json`), Log `run.log`, Stopp per Datei `STOP` im selben Ordner.
  Wartet automatisch, solange eine Demo-Strategie scharf/gestartet ist oder eine Position/Order offen ist.
- **Offen:** 2022/2023 erst nach Kalenderprüfung (`docs/genesis/calendar/`); Recorder-Fix 21.12 (`docs/genesis/FORENSIC_…`);
  4RxV-Sessionreset (`docs/genesis/RANGEXV_SPEC.md`); Rollsprung-Scan über Tagesgrenzen; Research-Register vor Strategie-Ergebnissen.

## Historische Ticks über die ATAS-API geklärt (2026-12-23, ~04:30Z) – Branch `feature/pulse-command-center` @ 78ab6fa5+docs

- **Ergebnis:** Endloskontrakt `#MNQH7` (API-Instrument `MNQ`) liefert echte Einzeltrades mit Aggressor bis mind. Juni 2022,
  ohne Replay, in der Live-Instanz. Nicht rückwärts angepasst; Roll Z6→H7 am 14.12 (= CME-Rollkalender). Tick-für-Tick
  identisch mit MNQZ6-Replay (03.12) und Recorder-Live (23.12), Zeitstempel ±ms. Details: `docs/PULSE_GLOBAL_DATA_READINESS.md` §7.
- **Installiert:** Recorder 1.3.3 (Lücke vor erstem Live-Trade; Nacht 22./23.12 nachgeholt, belegt), API-Probe 1.2.0
  (Aufträge per Datei). Sicherungen in `D:\FOB-AppData\backups\`.
- **Download-Manager:** `"source": "api"` → eigene DB `F:\ATAS_Data\TickDB-Continuous`; Test 05.–07.01.2026: PARTIAL/COMPLETE/COMPLETE,
  ≈ 30 s je Tag. Neue Regel: Lücke > 60 s in NY-Kernzeit = PARTIAL. Fix: PARTIAL-Tage wurden nie ersetzt.
- **Tests:** Data Engine 35/35, C# 1415/1415 (Stand 49f647db).
- **Offen:** Jahreslauf nur nach Freigabe; Rollkalender vor 03/2023; Data Center für Endlos-DB; Rohdateien-Aufbewahrung;
  Recorder-Burst-Verlust 21.12 (4.193 Trades) prüfen; PULSE starten/scharf nur durch Nutzer.

## Endloskontrakt als Research-Quelle, API-Reichweite, Verbindungsabbruch (2026-12-23, ~00:40Z) – Branch `feature/pulse-command-center` @ 39de90eb

- **MNQH6 liefert keine Daten (abgelaufen)** → historische Beschaffung über den MNQ-Endloskontrakt (ATAS `#MNQH7@CME`).
- **Gebaut (a3bb61ed, 39de90eb):** `FobApiProbe` 1.1.0 (alte Kurzfenster), Tick-Qualität im Manifest, Demo-Schutz im
  Download-Manager, Jahreskalender im Data Center; `MNQ.CONT` als eigene Kennung (Ordner, `contractKind: continuous`,
  Monatshinweis), keine Vermischung in beide Richtungen, Endlos-Lauf nur in eigener Datenbank (`dlm.check_root_separation`);
  `api_import.py` (API-Tag → Tick-Datenbank), `compare_ticks.py` (Tick-für-Tick-Vergleich). Tests: Data Engine 31/31,
  C# 1413/1413, npm 323/323 (Stand a3bb61ed).
- **Gemessen auf MNQH7 (API):** 7 Tage = maximale Abfragelänge (8-Tage-Abfrage auf genau 7 Tage gekürzt, 13,2 Mio. Ticks
  in 18,5 s). Kurzfenster 8–60 Tage zurück liefern echte Ticks mit Aggressor; ≥ 120 Tage 0 (MNQH7 damals noch nicht gehandelt).
- **Recorder 1.3.2:** 16./17./18./21./22.12 MNQH7 vollständig, keine Lücken (22.12-Lücke geschlossen).
- **Offen:** API-Probe auf dem MNQ-Endlos-Chart (Plan `5m`, Tage 90…1460, RefWindows Dez + Stichproben 2022–2026 +
  ganzer Tag 05.01.2026) → Reichweite je Jahr, Rollmonat/Preisanpassung, Vergleich gegen MNQZ6 03.12 (Replay-Parquet,
  unabhängig) und MNQH7 (16.–18.12 stammen selbst aus der API → kein unabhängiger Nachweis). Zweite ATAS-Instanz nicht
  getestet (eine aktive Sitzung je Konto, eine Rithmic-Anmeldung).
- **Störung:** Rithmic-Verbindung in ATAS seit 22:29:38Z getrennt (Timeout, kein Auto-Reconnect) → keine Live-Ticks ab
  23:00Z, PULSE ohne Daten. Nutzer muss in ATAS neu verbinden; Recorder holt die Lücke laut Design nach (noch nicht belegt).
- **PULSE:** 1.1.1 geladen auf MNQH7, gestartet = nein, scharf = nein; Ordersperre frei. Start/Scharfschalten nur durch Nutzer.
- **Nächster Schritt:** nach Neuverbindung Endlos-Probe laufen lassen, `compare_ticks.py` + `api_import.py` auswerten,
  Phase-5-Bericht (12 Fragen). Kein Jahresdownload, keine Orders.

## Recorder 1.3.2, Datenlage PULSE GLOBAL, C:→D: (2026-12-22, ~21:45Z) – Branch `feature/pulse-command-center`

- **Recorder 1.3.2 installiert**, während ATAS geschlossen war. Hash 3096559D…, Backup von 1.3.1 in
  `D:\FOB-Forward\backup\install-20261222-221645-recorder`.
  - Neu: `HistoryTradingDays` (Standard 5) und `LiveGapSeconds` (Standard 120).
  - **Offen:** Prüfung nach dem ATAS-Neustart (Version im Status, Lückenschluss seit 21:16Z, Watchdog). PULSE muss danach von Hand
    neu scharf geschaltet werden.
- **Datenlage:** siehe `docs/PULSE_GLOBAL_DATA_READINESS.md`.
  - Die 7 Tage sind eine API-Grenze (`CumulativeTradesRequest`, 168 h). Replay liefert echte Trades mindestens ab 02.01.2026
    (Beleg: ATAS-Cache).
  - Inventur 02.01.–22.12.: 252 Handelstage, davon **2 vollständig, 5 teilweise, 245 fehlen**. Skript
    `research/tick-inventory/tick_inventory.py`, Tabelle in `D:\FOB-Forward\reports\tick-inventory-20261222`.
  - Kein Jahresdownload gestartet.
  - Vor dem Jahreslauf zu klären: (a) Monatskontrakt vs. Endloskontrakt im Replay → Probetag 05.01.2026 nach Freigabe;
    (e) Recorder nicht auf den Replay-Chart legen, sonst wird `recorder-status.json` überschrieben.
- **C:→D:** Junctions für `%APPDATA%\ATAS\Cache_v2`, `%APPDATA%\FOB`, `.nuget\packages` und `%LOCALAPPDATA%\NuGet`, Ziel `D:\FOB-AppData\…`.
  - C: hatte 4,2 GB frei, jetzt 25,0 GB.
  - Tests: C# 1412/1412 (auch der vorher am Platz gescheiterte DemoControl-Test), Data Engine 19/19.

## Installation und Deployment (2026-12-22, ~20:30Z) – PR #31, Branch `feature/pulse-command-center` @ 7eab9287

- **Gerettete Recorder-Ticks:**
  - Die gelöschte, aber noch offene Live-Datei (`D:\$Extend\$Deleted\…`) wurde vor dem Schließen von ATAS über ein eigenes
    Lese-Handle gesichert (`research/atas-tick-recorder/tools`).
  - Ablage: `D:\FOB-Forward\backup\rescue-20261222-205752\` (rescued-latest.jsonl + Bridge-Kopie source-1).
  - Vergleich mit der Bridge, 18:14:42–20:14:08Z: 266.186 Ticks **exakt gleich** (ms, Preis, Menge, Seite), 121 Minuten ohne
    Abweichung.
  - Die Bridge hat zusätzlich Ticks bis 20:14:21,6Z.
  - Der Tick-Ordner ist unverändert: Die Tagesdatei 22.12. endet weiter bei 18:14:56,669Z. Die Übernahme der geretteten Ticks ist
    noch offen.
- **ATAS** wurde um 20:14:29Z regulär geschlossen (Arbeitsbereich gespeichert). Vorher geprüft: flach, keine Orders, B/R0 gestoppt
  und nicht scharf, PULSE nicht gestartet.
- **Installiert** (Hashes = Repo-Build):
  - Recorder 1.3.1 (F275732E…)
  - B/R0 1.3.6 (341E5253…, Ladeprüfung 21/21)
  - PULSE 1.1.0 (A79B7D4F…, 28/28)
- **Deployment:**
  - Backend (:5034 / Bridge :5036) und Dashboard (:5899) laufen aus `A:\Projects\FOB-command-center` mit
    `Artifacts__Root=A:\Projects\FOB-prop-ready\artifacts` (zentrales Register; P1 läuft).
  - Start: `A:\Projects\FOB-command-center\START-TRADING-DEMO.cmd`.
- **Tests:** C# 1409/1409 (5 Läufe grün; ein einmaliger, nicht reproduzierbarer Fehlschlag im ersten Lauf, Test unbekannt), npm 320/320, Build ok.
- **Nach dem ATAS-Neustart geprüft** (Start 20:27:04Z, Recorder 1.3.1):
  - **Nachladen aus der ATAS-Historie, verglichen mit der Bridge (18:14:42–20:14:21,6Z):**
    - Anzahl: 266.661 gegen 266.660 Ticks.
    - Je Minute gleich in Preis, Menge und Seite: 100 %. Auf die Sekunde gleich: 99,996 %.
    - Die Historie hat ms-Zeitstempel mit Versatz um ca. 1 ms (Median 0, p99 0,8 ms).
    - Damit ist der Inhalt vollständig wiederhergestellt; die Zeitstempel sind nicht bit-identisch.
  - **20:14:29–20:27:04Z (ATAS geschlossen):** über die Historie nachgeladen, jede Minute mit Ticks. Meta: keine Lücken,
    0 Konflikte. Ohne unabhängige Referenz.
  - **Übergang Historie → live:**
    - Die Live-Datei beginnt bei 20:27:29,6, die Historie endet bei 20:27:37.
    - Die Überlappung ist dedupliziert (181 Duplikate, 0 Konflikte).
    - Die Live-Datei bleibt nach dem Zusammenführen bestehen und wächst (Fix 1.3.1 bestätigt).
  - **Watchdog:** alle sechs Stufen ok (Datei sichtbar, lesbar, +130 KB/min, Dashboard aktuell).
  - **Ergebnis:** Tagesdatei 22.12.: 2.336.233 Ticks, Abdeckung London 100 %, NY 91,8 %. Die Rettungsdatei wird für den
    Bestand nicht gebraucht und bleibt als Sicherung liegen.
- **Fixes nach der Live-Prüfung** (649e640d):
  - PULSE-Tagesverlust: Das Vorzeichen war falsch (`DayLoss` ist bereits −250). Folge: Anzeige „Tagesverlustgrenze erreicht“
    bei 0 USD und Restbudget −250.
  - MarketHub lädt die Tagesdatei nach dem Nachladen neu.
  - Das laufende Backend hat diese Fixes noch nicht: Neustart offen (kurze Pause im Bridge-Mitschnitt, nur außerhalb der Sessions).
- **Uhr:** Der Marktdaten-Hub meldet ein Tick-Alter von ca. −5 s. Die PC-Uhr geht vermutlich ca. 5 s gegenüber der Börsenzeit
  nach; das ist ungeprüft. Betrifft STALE-Grenzen (10 s); Windows-Zeitsync prüfen.

## Command Center + PULSE R5 Guard 125 (2026-12-22, ~19:15Z) – Branch `feature/pulse-command-center`

- **Worktree und Sicherung:** Worktree `A:\Projects\FOB-command-center`, Basis `feature/prop-readiness` 6abbe937. Sicherungsbranch
  `backup/vor-command-center-20261222`.
- **Merges:** main (LLM, PR #28/#29), PR #30 (Codex PulseLab) und PULSE 24 (Claude, Research ohne Edge).
- **PULSE R5 Guard 125 (Codex):**
  - Original unverändert archiviert, technisch korrigiert zu **1.1.0** (Handelslogik unverändert).
  - Parität zur Studie 107/107 (Slippage 2 Ticks) bzw. 106 und 107 (1 und 3 Ticks).
  - DLL gebaut (`Install.ps1 -BuildOnly`), **nicht installiert**.
  - Doku: `docs/PULSE_GUARD_ATAS.md`, `PULSE_INSTALLATION.md`, `PULSE_TEST_RESULTS.md`.
- **Command Center (Backend):**
  - Gemeinsame Marktdaten `MarketHub` (Recorder-Tagesdatei + Live-Teile, SSE).
  - `PulseGuardShadow` (ATAS-Kern verlinkt, nur Modell).
  - `/api/cc/*` read-only.
  - Doku: `docs/COMMAND_CENTER.md`, `docs/STRATEGY_TELEMETRY.md`.
- **Forward-Import v2 (Zusatzbewertung):**
  - Register unverändert; v1 bleibt maßgeblich.
  - 21.12. London und NY wären mit v2 vollständig (Übergänge 15,7 s und 38,4 s).
  - Doku: `docs/FORWARD_INGEST_V2.md`.
- **Kritisch – Recorder 1.3.0 verliert Live-Ticks nach jedem ATAS-Start:**
  - Ursache: Nach dem Nachladen führt der Recorder auch den laufenden Tag zusammen. `TickDayMerger` löscht dabei die offene
    Live-Datei, denn der Schreiber öffnet mit `FileShare.Delete`, und unter Windows verschwindet der Name sofort.
  - Folge: Seit 22.12. ~18:15Z schreibt der Recorder in eine gelöschte Datei; der Teilordner ist leer, `live.written` steigt trotzdem.
  - Fix: Recorder **1.3.1** (`InUse`-Prüfung, Regressionstest), gebaut, **nicht installiert**.
  - Installation: ATAS schließen, `research\atas-tick-recorder\out\FobTickRecorder.dll` nach `%APPDATA%\ATAS\Indicators` kopieren.
    Das Nachladen beim nächsten Start holt die Lücke über die ATAS-Historie nach (168 h).
  - Ohne Installation gilt: ATAS vor London **nicht neu starten**. Sonst trifft der Fehler den ganzen Handelstag.
- **B/R0-Adapter 1.3.6** (gebaut, nicht installiert):
  - Eine abgelehnte oder extern entfernte Schutzorder lässt den Bot jetzt gesperrt (Halt-Latch).
  - Vorher war nach dem Glattstellen ein neuer Einstieg möglich.
  - Konfiguration byte-gleich zur installierten 1.3.5.
- **Startskript:** warnt vor Recorder 1.3.0, prüft den PULSE-Build und zeigt den Zustand der Kommandozentrale. Es schaltet weiterhin
  **nie** scharf.
- **Tests:** C# 1402/1402.
- **Offen:**
  - Frontend-Redesign (Agent, Worktree `A:\Projects\FOB-cc-frontend`) prüfen und mergen.
  - npm test/build und Browser-Screenshots.
  - PR öffnen.
  - Installationen (Recorder 1.3.1, B/R0 1.3.6, PULSE 1.1.0) nur nach Freigabe und bei geschlossenem bzw. flachem ATAS.
  - P1-Shadow im Worktree ohne Referenzlauf (`artifacts` fehlen dort) – im Hauptbetrieb (prop-ready) vorhanden.

## Abnahme Tag 2 – Wartungsfenster (2026-12-22, ~18:30Z)

- **22.12. London und NY fehlen vollständig.** ATAS lief nur 03:50–03:54Z, Recorder- und Bridge-Abdeckung 0 %, kein Demo-Handel. Um 18:00:41Z wurde der Rechner neu gestartet. Doku: `%APPDATA%\FOB\recorder-restart-snapshots\LUECKEN-2026-12-22.md`.
- **Adapter 1.3.5 installiert** bei geschlossenem ATAS, flach (`install.ps1 -AdapterOnly`).
  - SHA identisch zum Build.
  - Sicherungen: `atas-demo-install-backups\20261222-190508-v1.3.4` und `%APPDATA%\FOB\rollback\adapter-1.3.4\`.
  - Wirksam beim nächsten ATAS-Start. Rollback: Dateien aus der Sicherung zurückkopieren.
- **Backend und Dashboard neu gestartet** (`start-trading-demo.ps1 -NoAtas`). Auto-Import aktiv, Mitschnitte unter `D:\FOB-Forward\atas-capture`; die Aufnahmen vom 21.12. sind dorthin kopiert, SHA geprüft.
- **Erster Auto-Import:**
  - London und NY 21.12. „neu“, aber **unvollständig** (ab 08:39:37 bzw. 14:55:19). Ursache: Die Bridge begann bei Neustarts eine neue Datei, und der eingefrorene Import nimmt je Session nur eine Quelle.
  - Register: 0 vollständig, 2 unvollständig, 16 fehlend. Konto nicht gestartet, P1-Shadow 0 Sessions. Backup nach `D:\FOB-Forward\backup`.
- **Kontostart frühestens 24.12.:** NY 23.12. vollständig als Vortagsprofil, dann London und NY 24.12. vollständig. Dafür ATAS mit Bridge und Recorder vor 07:30Z starten und **während der Sessions nicht neu starten** (auch keine Chart- oder Strategie-Neustarts).
- **Gate T:** T1 jetzt mit Sessionabdeckung ≥ 95 %. 21.12. zählt nicht (London 81 %, NY 98 %).
- **Neu im Dashboard** (Klicktest im echten Browser, 1440 und 390 px): Tagesprotokoll `/api/demo/day`, Kachel „Geld / Brief“ mit Alter, Spalte „Signal → erwartet“. Diagnose: `docs/DEMO_DIAGNOSE_2026-12-21.md`.
- **Tests:** C# 1355/1355, npm 275/275, `npm run build` OK.
- **Nicht von Claude** (Herkunft unklar, unverändert gelassen): `config/propfirms/lucid-guard.json` (neu), `docs/alpha4/ALPHA4_PHASE2_RESULTS.md` (geändert).
- **PULSE 24:** Agent im Worktree `A:\Projects\FOB-pulse24` (`feature/pulse24-multistrategy`, Vorregistrierung 79d42707), nur Shadow, läuft weiter.

## Praktische Abnahme, Tag 1 (2026-12-21, ~09:30Z)

- **Testtrade nicht ausgeführt.** Zwei Versuche wurden abgelehnt:
  - 08:23Z: „Strategie in ATAS nicht gestartet“.
  - 09:09Z: „kein Briefkurs (Ask) vom Simulator“. Ursache: `Security.BestAskPrice` bleibt in ATAS 8 im Sim auf 0.
- **Strategie seit 09:09Z scharf** (London), flat, bisher kein Signal.
- **Fix gebaut, noch nicht installiert:** Adapter **1.3.5**.
  - Er führt Geld- und Briefkurs zusätzlich aus `OnBestBidAskChanged` mit.
  - Nur Kurse, die höchstens 30 s alt sind, sonst null (fail-closed).
  - Build mit 0 Warnungen, Ladetest OK.
  - Installation per `install.ps1 -AdapterOnly` und Reload über das Statusleisten-Symbol. Erst wenn flat und nach London oder mit Freigabe. Der Reload schaltet die Strategie unscharf, danach neu scharf schalten und den Testtrade wiederholen.
- **Gate T (T1):** Die Scharfschaltung durch den Testtrade zählt nicht mehr als „scharfer Tag“ (`PropGateService.TechWindows`, Test ergänzt).
- **Forward-Register:**
  - Zentraler Ort: dieses Worktree, `artifacts/strategy-research/forward/b-r0`. Der Marker liegt in `%APPDATA%\FOB\forward-register.json`.
  - Neue Aufnahmen auf `D:\FOB-Forward\atas-capture`, Backups append-only auf `D:\FOB-Forward\backup`.
  - Automatischer Import 10 min nach Sessionende: `ForwardAutoIngestService`, `GET/POST /api/backtest/ofv2/forward/auto`, Dashboard-Zeile `fw-auto`. Details: `docs/FORWARD_OPERATIONS.md`.
  - **Aktiv erst nach dem Neustart des Backends** (Mittagsfenster 11:05–14:20Z). Das laufende Backend ist noch der alte Stand.
- **Bekannte Adapter-Risiken** (Lib, Installation braucht einen ATAS-Neustart):
  - Ein Reject oder Fremd-Storno einer Schutzorder setzt nur `HaltReason` und keinen dauerhaften Halt. Nach Flat würde der Bot weiter handeln.
  - Close-out storniert Stop und Ziel vor der Market-X-Order.
  - Die X-Order wird nach der Bot-Position bemessen, nicht nach der Plattform-Position. Bei manuellem Schließen kann das eine Gegenposition eröffnen.
  - Fix vorbereiten. Installation nach NY-Schluss mit Lücken-Doku.
- **Tests:** C# 1348/1348 und `npm test` 273/273 vor dem Adapter-Fix; PropGate und ForwardAuto 10/10.

## ATAS-Simulator-Einrichtung: Adapter 1.3.2 → 1.3.4, Strategie läuft unscharf (2026-12-21, früh)

- **Ort:** wie unten (`feature/prop-readiness`, Worktree `A:\Projects\FOB-prop-ready`), **nicht committet**.
- **1.3.2:** „Hinzufügen“ war grau. Ursache: ATAS lädt Strategien als Byte-Array, `Assembly.Location` ist leer. Fix: Lib-Ordner-Fallback auf `%APPDATA%`.
- **1.3.3/1.3.4:** In ATAS 8.0.16 setzt die Plattform `ChartStrategy.Connector` nie, und „ATAS Sim“ (`OFT.Sbe.SbeConnector`) meldet keine `AccountKind`. Bis 1.3.2 waren Simulator, Verbindung und Stop-Orders deshalb nie bestätigt.
  - Jetzt: Besitzer-Connector des Portfolios per Typ-Suche.
  - Die Suche geht durch die Sammel-Fassade `PlatformTradingCore` zum `IConnectorsManager.Connectors`. Von mehreren Haltern zählt der spezifischste; bei Gleichstand gibt es keinen Besitzer und damit eine Sperre.
  - Kontoart „Simulator“ nur bei Emulations-Connector ohne Broker-FCM/IB. Keine Namensheuristik.
  - Diagnose `account.owners` enthält nur Typnamen und Portfolio-Anzahlen.
- **Laufzeit geprüft (ATAS 8.0.16.385):**
  - Konto = Simulator über SbeConnector, verbunden, Stop-Orders ja.
  - Freigegebenes Sim-Portfolio exakt gesetzt (Hash `sim-04d0b2280d`).
  - Strategie gestartet, **nicht scharf**.
  - Chart MNQH7/M1/Scale 1 ok, NY-Profil ok (Chart-Historie „Tage“ 1 → 3).
- **Neuladen ohne Neustart:** Nur wenn eine geänderte Strategie-DLL vorliegt, erscheint unten rechts in der Statusleiste ein Chart-Symbol neben der Lizenz-Info. UIA sieht es nicht. Ein Klick lädt die Strategien neu, ohne Lücke in der Tickaufnahme; danach muss die Strategie neu gestartet werden.
  - Ein ATAS-Neustart war deshalb vermeidbar. Er kostete 52 s Ticks.
  - Alle Lücken stehen in `%APPDATA%\FOB\recorder-restart-snapshots\LUECKEN-2026-12-21.md`.
- **Dashboard:** `/demo` zeigt Kontoart und Herkunft korrekt (vorher „Kontoart unbekannt“ bzw. „ATAS meldet“).
- **Tests:** dotnet AtasDemo+DevDashboard 334/334. Ladeprüfung (wie ATAS, .NET 10) 21/21 Konto-Fälle. Voller Testlauf und npm-Tests stehen vor dem Commit noch aus.
- **Offen:**
  - P1-Shadow wertet im Backend dieses Worktrees nicht aus: Referenzlauf `e60-20261211-011303` und Vorwärts-Ledger fehlen hier. Rohdaten (Bridge-Mitschnitt, Tick-Recorder) laufen.
  - Wo das Vorwärtsregister geführt wird, muss der Nutzer entscheiden.
- **Nächster Schritt:** Nutzer löst den technischen Testtrade selbst aus und schaltet danach selbst scharf. Danach Commit (nach Freigabe).

## Prop-Readiness: Weg zur ersten Lucid-Evaluation (2026-12-20, abends)

- **Ort:** Branch `feature/prop-readiness` (von main 5471c9ad), Worktree `A:\Projects\FOB-prop-ready`. Nicht gepusht.
  - Lokal committet ist nur die Vorregistrierung `6abbe937` (`docs/PROP_READINESS_GATES.md`, Gates T/R/S). Sie wurde vor Ansicht der Demo-Ergebnisse festgelegt.
  - Alles Weitere ist **nicht committet**.
- **Wichtigster Befund:** Die ATAS-Strategie (1.3.1) ist installiert, lief aber seit dem 14.12. **nie auf einem Chart**.
  - Das Journal enthält keinen Live-Lauf, nur einen historischen vom 13.11.
  - Damit steht Gate T bei 0/10 scharfen Tagen und 0/8 Trades. Die Forward-Uhr startet erst, wenn die Strategie im **ATAS-Simulator-Portfolio** läuft; die Lucid/Rithmic-Verbindung liefert dabei nur die Daten.
- **Neu (nur lesen bzw. nicht angeschlossen):**
  - `PropGateService` + `GET /api/demo/gates`: wertet Gate T1–T8 aus dem Demo-Journal aus. Gezählt werden nur Läufe ab 14.12, technische und historische Läufe nicht.
    - Umsetzung der vorregistrierten Kriterien:
      - T1: Tage mit Gate-Ereignis „Orders erlaubt“.
      - T3: Stop+Ziel ≤ 5 s nach dem Einstiegs-Fill.
      - T4: Ausstieg spätestens Sessionende + 2 min (laut config/sessions), am selben Tag.
      - T5: Front-Kontrakt laut CME-Rollkalender.
      - T6: Modell-Fill oder begründeter Skip.
      - T7: |ATAS-Einstieg − Modell-Einstieg| ≤ 2 Ticks im Mittel.
      - T8: keine Halts ohne Grund und keine abgelehnten Orders.
  - Dashboard `/demo`: neue Kachel „Weg zur ersten Lucid-Evaluation · Gate T“.
  - Bobby (lokale KI) bekommt vier neue nur-lesende Kontextquellen: `prop-gate-t`, `demo-control`, `demo-trades` (ohne technische Tests) und `prop-gates`. Darin stehen keine Kontokennungen.
  - `LucidAccountGuard` (Gate R1–R7) + `config/propfirms/lucid-guard.json`: eine reine Prüffunktion.
    - Prüft MLL (EOD-Trailing mit Lock), eigenen Tagesstopp 600, Lucid-DLL, max. 3 MNQ, kein Pyramidisieren, keine Einstiege nach 15:30 ET, Glattstellung ab 15:40 ET, Kill-Switch, freigegebenes Konto. Consistency gibt nur eine Warnung aus.
    - **An keine Order angeschlossen.** Anschluss und Freigabe eines Eval-Kontos brauchen eine ausdrückliche Nutzerfreigabe.
  - Null-Edge-Kontrolle (`research/alpha4/experiments/null_edge.py`, 300 Wiederholungen mit Zufallsrichtung und P0-Geometrie):
    - Zufall besteht 5,3 von 129 Fenstern im Mittel (p95 30, max 52). P0 besteht 59/129, p = 0,003.
    - Geometrie allein besteht also nicht. Die Prüfung ist aber in-sample (P0 wurde auf 2026 ausgewählt) und damit keine unabhängige Bestätigung.
- **Tests:** dotnet 1331/1331, npm 269/269, Prod-Build ok.
- **Nächster Schritt (Nutzer, in ATAS):** Chart MNQH7 · 1 Minute · Scale 1 öffnen, die Strategie „FOB · NY-POC + Eröffnungs-Pullback · DEMO“ darauf starten, das ATAS-**Simulator**-Portfolio wählen und freigeben, dann scharf schalten. Danach `/demo` prüfen.

> Stand: **2026-12-22** (oberster Abschnitt). Historische Phasen siehe unten.

## PROJECT PULSE 24 – Tranche 1 (2026-12-22)

- **Ort:** Worktree `A:\Projects\FOB-pulse24`, Branch `feature/pulse24-multistrategy` (Basis `origin/main` 5471c9ad; lokales `main` ist veraltet). Nicht gepusht, nicht gemergt.
- **Ergebnis: kein Edge.** Register PULSE24-R1 (vor dem Lauf committet): 5 testbare Familien S1/S2/S4/S5/S6 auf NQ 1m 24h (Kaggle, Klasse D),
  DEV 03.01.2023–28.06.2024 (386 Börsentage). Alle Familien schon **brutto** negativ (−0,55 … −1,82 USD/Trade), netto −1.833 … −3.474 USD, PF 0,72–0,87,
  Holm-p 1,0. **VAL und Holdout bleiben versiegelt** (Lab erzwingt die Sperre). S3 (Absorption, echter Orderflow) nicht testbar: nur 1 echter Forschungs-Ticktag (03.12.).
  BE +30 und Trailing machen keine Familie positiv. Details `docs/pulse24/PULSE24_RESULTS.md`.
- **Gebaut:** `src/TradingBot.Pulse24` (abhängigkeitsfreier kausaler Kern S1–S6, CME-Kalender America/Chicago mit Feiertagen 2023–2027 + Quellen,
  fail-closed Gate mit persistentem Tageszähler, konservative Simulation, Statistik), `src/TradingBot.Pulse24Lab` (Phasen-/Forward-Sperre),
  `config/strategies/pulse24.json`, `config/calendars/cme-equity-holidays.json`, `research/pulse24/{data_audit,export_bars}.py`.
- **Daten-Audit:** Klasse A 0 Forschungstage (18.12. vollständig, aber Forward-Reserve), B 1 Tag (03.12., PARTIAL), C 448 Sessions (vorbelastet), D 767 NQ-Tage 24h.
- **Tests:** `dotnet test` 1338/1338 (davon 21 neu `Pulse24Tests`), Build 0 Fehler (11 vorbestehende Warnungen, keine aus PULSE 24). Kein npm-Lauf (kein Frontend geändert).
- **Nicht in Tranche 1:** Multi-Strategy-Umbau, ATAS-Strategie, Dashboard (nur Entwurf `docs/pulse24/MULTI_STRATEGY_ARCHITECTURE.md`). Keine ATAS-Interaktion, keine Orders.
- **Nächster Schritt:** echte MNQ-Tick-Historie (ATAS-Replay-Jahreslauf, Nutzerentscheidung) für S3/Orderflow; PULSE-24-Shadow ohne Orders auf Forward-Daten;
  Live-Decision-Dashboard (Ports 5134/5999).

## PROJECT ALPHA IV – Phase 2: Research Completion (2026-12-20)

- **Ort:** Branch `research/alpha4-autonomous-quant` im Worktree `A:\Projects\FOB-alpha4`. Nicht nach main gemergt. Der Push des Branches ist freigegeben.
- **Ergebnis: kein neuer robuster Kandidat.** Details stehen in `docs/alpha4/ALPHA4_PHASE2_RESULTS.md`.
  - P1 korrigiert: 86 Trades / 4.553 USD, chronologisch neu simuliert. Die ALPHA-IV-Angabe 85 / 4.086 war aus P0 gefiltert.
  - Neu simuliert mit 1/2/3 Ticks: P0 4.386 / 4.232 / 4.194 USD, P1 4.553 / 4.429 / 4.421 USD.
  - Kaggle-NQ-1m auditiert. Unabhängig prüfbar ist damit nur OIP-P, und **H4-O01 hat OIP-P nicht bestätigt**.
  - Charge 3 (E01–E04, N01–N07): alles verworfen oder nicht robust.
  - Funded ab tatsächlichem Start: NICHT BELASTBAR.
  - Literatur: 2.060 Bewertungen, 108 Volltexte, 125 Mechanismen.
- **Tests:** dotnet 1270/1270, npm 258/258, tsc ok, pytest 58/58.
- **Offen:**
  - Forward-Prüfung erst nach Freeze-Ende.
  - Hindsight: Die Warteschlange (291 Einträge) ist vollständig übertragen und per Recall-Stichprobe bestätigt.
  - V1 ist nur mit kostenpflichtigen historischen Footprint-Daten unabhängig prüfbar.

## PROJECT ALPHA IV – Autonomes Quant-Research (2026-12-16)

- **Ort:**
  - Worktree `A:\Projects\FOB-alpha4`, Branch `research/alpha4-autonomous-quant` (aus `research/alpha2-pair` + Merge `feature/data-engine-v2`).
  - Forschungsordner `F:\FOB-Alpha\alpha4`.
  - Nicht nach main gemergt.
- **Ergebnis: nichts Besseres als P0 gefunden.**
  - 21 Hypothesen-IDs mit 122 Konfigurationen, alle vorregistriert: Charge 1 (Tagesdaten 1999–2026), H4-D03 FOMC, Charge 2 (NQ 1m 2023–2025, unabhängig von 2026), Charge P (P0-Filter).
  - Alle sind verworfen außer H4-D05R. Dieser ist EXPLORATORY: versiegelt formal Netto > 0, aber p = 0,33, ohne die besten 5 Trades negativ und für die Prop-Evaluation untauglich.
  - Portfolio P0 + D05R ist schlechter.
- **P0:**
  - Python-Reproduktion exakt (172 / 4.386; fair60 59/129 bei 1 Tick, 51/129 bei 2 Ticks).
  - DSR mit Altlast (N ≈ 18.600) **0,048**; Pässe auf nur 9 Markttagen.
  - Geld: Median 505 USD je Flex-Konto bis Tag 120 (vor Gebühr). Pro zahlt bis Tag 120 im Median 0. Bei 2 Ticks gehen 17/87 Flex-Funded-Konten verloren. 180/365 Tage NICHT BELASTBAR.
- **Dokumente:**
  - `docs/alpha4/*`: Charter, Protokoll, Register, Daten, Prop-Regeln, Audit, Ergebnisse, Prognose, Replikation, nächste Schritte.
  - `research/alpha4/ALPHA4_RESEARCH_STATE.json`.
- **Dashboard:**
  - `/alpha` → Bereich „ALPHA IV Lab“ (Command, Leaderboard, Geld, Paper Library, Friedhof), API `/api/alpha/alpha4/*`.
  - Research-Instanz über `START-ALPHA4-DASHBOARD.cmd` auf den Ports 5035/5037/5900; geschützte Ports 5034/5036/5899 bleiben unberührt.
- **Tests:**
  - dotnet 1269/1269 (voll, vor den letzten C#-Hinweistexten); danach Alpha4/Execution/Architektur gezielt 38/38.
  - npm 258/258, tsc ok, Vite-Build ok.
  - Python 55/55.
  - Browser 35/35 bei 1920/1440/1024/820/390.
- **Behoben:**
  - Hansen-SPA-Rezentrierung in `research/alpha4/stats/robust.py`.
  - Der Export schreibt kein NaN mehr ins JSON.
  - Der Charge-P-Horizont rechnet in Kalendertagen wie die Referenz.
- **Pakete:** `D:\ALPHA_RESEARCH_EXPORT\ALPHA4_AUDIT_SHAREABLE.zip` und `ALPHA4_REPLICATION_LOCAL.zip`, beide durch Entpacken, Privatscan und pytest verifiziert.
- **Nächster Schritt** (siehe `docs/alpha4/ALPHA4_NEXT_STEPS.md`):
  - Forward-Shadow-Lauf P0/P1 tatsächlich starten (0 auswertbare Forward-Tage).
  - Echte MNQ-Ticks für die Mikrostruktur-Mechanismen beschaffen.

## ALPHA III – Prüfung des Vorwärtstests (2026-12-15)

- **Branch und Commits:** `research/alpha2-pair`, Commits f14be2be … 8c663183. Nicht gemergt, nicht gepusht. Register 01 und seine geschützten Dateien sind unverändert (Test).
- **Befund** (`docs/alpha/ALPHA3_FORWARD_CHECK.md`):
  - Der Vergleich läuft **nicht**.
  - Seit dem Freeze (13.12., 16:00 UTC) wurde keine Session aufgenommen; der PC war am 14.12. aus. Das B/R0-Ledger ist leer.
  - Die Shadow-Quelle hängt an der nicht gesetzten Variable `FOB_SHADOW_FORWARD_DIR`. Die registrierten Kontrollen „4/4“ sind auch ohne Quelle grün.
  - Frühester Kontostart: 16.12. in MNQH7. Das 11.12.-Profil stammt aus MNQZ6 und ist nicht übertragbar.
- **Nächster Klick:**
  - Vor 08:00 UTC `START-TRADING-DEMO.cmd` starten.
  - Nach jeder Session im Dashboard 5899: `/backtesting?view=results&e60=e60-20261211-011303` → Vorwärtstest → „Neue Sessions einlesen“.
- **Neu:**
  - API `GET /api/backtest/ofv2/forward/shadow/status` und `/forward/shadow/session` (`OrderflowV2Service.ShadowStatus.cs`).
  - Dashboard: Datenstand oben (Command Center und Forward Test); Sessions → Tag → Journal → Replay → zurück.
  - Blockauswertung `ALPHA3-MONEY-BLOCKS-01` und ML-Diagnose `ALPHA3-ML-DIAG-01`.
  - Entwurf `docs/alpha/ALPHA3_FORWARD_REGISTER_02_DRAFT.md`: Kernfixes F1–F7 und Bootstrap-Festlegung. **Nicht aktiv.**
- **Tests:**
  - dotnet: Build mit 0 Fehlern; 1261 von 1262 Tests grün. Der eine Fehler (DemoControlTests) entsteht nur durch zu wenig Platz auf C: (1 GB); mit TEMP auf F: ist er grün.
  - npm 249/249, tsc ok, Vite-Build ok.
  - Klicktest (Edge headless, CDP) bei 1440, 820 und 390 px: alle Schritte ok.
- **Offen:**
  - Echte Vorwärtssessions aufnehmen.
  - Freigabe des Entwurfs 02 entscheidet der Nutzer.
  - C: hat sehr wenig Platz. Der Tick-Ordner liegt auf D: und ist nicht betroffen.

## PROJECT ALPHA III – Abgleich, Geld, P1-Shadow, Terminal (2026-12-13, abends)

- **Branch:** `research/alpha2-pair` (Worktree `A:\Projects\FOB-alpha`), Commits c82168ba … 0777039a. **Nicht gemergt, nicht gepusht.**
- **Ergebnis** (`docs/alpha/ALPHA3_RESULTS.md`):
  - Claude = Codex: decisions 2160/2160; accounts nur dokumentierte Definitionen D1/D2; 0 Fehler.
  - Monatsmedian ab Eval = 0 USD bei P0 und P1.
  - P1 nur historisch leicht vorn (im Rauschen, Juli-abhängig) → SHADOW-TEST.
  - P2–P5 und K1–K5 verworfen. ML und 4RxV: DATEN FEHLEN.
- **Vorwärtsregister** `docs/alpha/ALPHA3_FORWARD_REGISTER.md` (ALPHA3-SHADOW-01, Freeze 13.12.2026 16:00 UTC):
  - P1 nur virtuell, `orderPermission false`.
  - Checkpoints bei 20 und 60 Kontotagen, Entscheidung nach 120.
  - API `GET /api/backtest/ofv2/forward/shadow`; Journal append-only nur im eigenen Worktree.
- **Dashboard „Research Terminal“** (`/alpha`, 8 Bereiche): Command Center, Strategievergleich, Evaluation, Funded & Auszahlungen, Forward Test,
  Trade Explorer (Replay pausiert vor dem Signal, 1×, 1m/5m, Delta, Footprint), Research Lab, Datenqualität.
  API `/api/alpha/alpha3`, `/alpha3/trades`, `/alpha3/session`. Screenshots `F:\FOB-Alpha\alpha3\screens`.
- **Paket:** `D:\ALPHA_RESEARCH_EXPORT\ALPHA3_PAIR_CLAUDE.zip` (59 Dateien, Prüfsumme in `.sha256`, privat).
  Builder `research/alpha/export/build_alpha3_package.py`.
- **Tests:**
  - dotnet 1251/1251; Build ok.
  - Clean Clone mit `FobNoPrivate=true`: Build ok, Tests 1244 + 5 übersprungen. 1 Fehler nur durch zu wenig Platz auf C: (4,8 GB < 5 GB Recorder-Schwelle); mit TEMP auf F: grün.
  - npm 249/249, tsc ok, Vite-Build ok.
- **Offen:**
  - C: hat kaum Platz.
  - Recorder hat noch keinen vollständigen Ticktag (`D:\FOB-Ticks` leer).
  - Klickpfade im Terminal nur per URL und Unit-Tests geprüft (kein interaktiver Browser).
  - Merge-Entscheidung liegt beim Nutzer.
- **Nächster Schritt:** Vorwärtstest laufen lassen, Checkpoint nach 20 Kontotagen (mindestens 10 P1-Trades). Recorder für vollständige Ticktage starten.

## PROJECT ALPHA II – Doppelprüfung P0–P5 + Auszahlungen (2026-12-13, nachmittags)

- **Branch:** `research/alpha2-pair` im Worktree `A:\Projects\FOB-alpha`, Basis 0686e527. **Nicht gemergt, nicht gepusht** (Auftrag: kein Merge/Push auf main).
- **Ergebnis:** keine Variante Beobachtungskandidat, B/R0 bleibt. P1 „nur Short“ ist unklar (1 Tick +2 Starts, 2 Ticks +10). Details `docs/alpha/ALPHA2_RESULTS.md`.
- **Referenz exakt** (Trade für Trade, 1/2 Ticks, Konten 15/165 · 81/165 · 59/129). Neue Forschungsschalter `SupplementScope`/`ExcludeDays`; Standard unverändert.
- **CLI:** `AlphaLab pair` und `AlphaLab cash` (`--home <Forschungsordner>`). Ausgabe nur privat (`export-staging/ALPHA2_PAIR_CLAUDE`, `runs/ALPHA2-PAIR-01`, `runs/CLAUDE-CASH-01`).
- **Dashboard:** `/alpha?view=compare` (Vergleich & Auszahlungen, nur lesen, Drilldown bis Replay pausiert bei 1×); API `/api/alpha/pair*`.
- **Export-Fix:** Manifest und Prüfsummen werden je Paket berechnet; neue Pakete `_r2` auf D:, alte unverändert; `--verify`.
- **Paket:** `D:\ALPHA_RESEARCH_EXPORT\ALPHA2_PAIR_CLAUDE.zip` (privat, nie ins Repo). Partnerpaket fehlte, darum kein Abgleich.
- **Tests:** dotnet 1243/1243, öffentlicher Build ok, npm 242/242, Vite-Build ok. Browser per Edge-Headless-Screenshots (1440 und 820 px), weil die Browser-Tools fehlten.
- **Offen:** Abgleich mit dem Partnerpaket; Merge-Entscheidung des Nutzers; Pro-Scale-DLL-Basis; schmale Ansicht unter ca. 700 px (App-Seitenleiste).
- **Nächster Schritt:** Partnerergebnis gegen `decisions.csv`/`accounts.csv` prüfen (erste abweichende Entscheidung isolieren), danach Merge-Freigabe einholen.

## Lokale KI (Qwen 3.5) – API `/api/llm` (2026-12-18)

- **Was:** OpenAI-kompatibler Client im API-Host (`Services/Llm/LocalLlmService.cs`), für Ollama/LM Studio/llama.cpp/vLLM. Endpunkte `GET /api/llm/status`,
  `POST /api/llm/chat`, `POST /api/llm/chat/stream` (SSE). Qwen-Denktext getrennt (`reasoning`). Konfiguration `LocalLlm` in `appsettings.json`. Doku `docs/LOCAL_LLM.md`.
- **Grenzen:** nur Text, keine Tools, keine Execution-Referenz; nur Loopback (außer `AllowRemoteHost=true`).
- **Tests:** 19 neue Tests grün; Ende-zu-Ende gegen einen Fake-Server geprüft (nicht gegen ein echtes Qwen-Modell). Volle Suite unter Linux: 1221 grün, 20 rot (vorbestehend, Windows-Pfade).
- **Chat im Dashboard:** Die bisherige Platzhalter-Spalte `ChatRail` ist jetzt der KI-Chat (Streaming, Denkweg, Abbrechen, Statusampel). Im Browser gegen einen Fake-Server geprüft (Antwort + Offline-Fall).
- **Research-Kontext:** `LlmContextService` hängt gewählte Ergebnisse (ALPHA-Ergebnisse, Funded, Strategiekatalog, Lücken, Studienstatus live, Handoff, letzte Session-/MTF-Läufe) an den System-Prompt; Auswahl im Chat („Kontext“). Im Browser mit Repo-Dokumenten geprüft; Studienstatus live und gespeicherte Läufe hier nicht vorhanden, also nicht mit echten Daten geprüft.
- **Einzelne Läufe als Kontext:** Backtesting-Berichte, London+NY- und MTF-/Paper-Läufe einzeln wählbar (`run:<art>:<id>`), als verdichtetes JSON (`JsonDigest`). Im Browser nur mit einem künstlichen MTF-Lauf geprüft; Backtesting-Berichte und Session-Läufe nur per Unit-Test.
- **Trade-Statistik je Lauf:** `LlmTradeStats` rechnet aus ALLEN Trades (Kennzahlen, Serien, Drawdown, Tage, Aufteilung nach Seite/Session/Exit-Grund/Monat/Wochentag/Stunde, beste/schlechteste 5); ersetzt die Trade-Stichprobe im Kontext. Per Handbeispiel-Test und mit künstlichem MTF-Lauf über die API geprüft.
- **OOS-Statistik je Lauf:** `LlmOosStats` für Backtesting-Berichte (Varianten, OOS vs. Basis auf gleichen Sessions, Parameterstabilität, Folds; Primärvariante mit Trade-Statistik aus allen OOS-Trades und Vergleich zur Entwicklung). `JsonDigest.Fit` liefert jetzt immer gültiges JSON. Nur per Unit-Test geprüft (kein echter Bericht hier).
- **Offen:** Test mit echtem Qwen-Modell (Kontextfenster des Servers groß genug einstellen); echte Backtesting-Berichte/Session-Läufe als Kontext prüfen (Größe der OOS-Statistik bei vielen Folds). `tradingStore.sessionMessages` wird nicht mehr genutzt (stehen gelassen).

## PROJECT ALPHA – Forschungsplattform + Research Lab (2026-12-13, morgens)

- **Was:** gemeinsame Engine `src/TradingBot.Alpha` (Signale aus Br0Core, Ausführung, Tagessteuerung, Kennzahlen, Lucid-Konten wie E60), CLI `src/TradingBot.AlphaLab`
  (repro/study/bench/export/status/pause/resume/stop), SQLite-Registry mit Hash-Deduplizierung, vorab registrierte Studien (eingefroren per `prereg.json`),
  Research Lab im Dashboard (`/alpha`, API `/api/alpha`, nur lesend), Starter `START-ALPHA-RESEARCH.cmd`, `START-ALPHA-OPTIMIZER.cmd`, `PAUSE-/RESUME-ALPHA-RESEARCH.cmd`.
- **Forschungsdaten nur lokal:** `F:\FOB-Alpha` (über `%APPDATA%\FOB\alpha-local.json`); Research-Paket für Codex auf `D:\ALPHA_RESEARCH_EXPORT\` (FULL nur lokal, SHAREABLE ohne Rohdaten).
- **Reproduktion:** alle Referenzwerte exakt (V1 142/3.849,50; B-R0 Flex 3 MNQ fair60 59/129, alle 81/165); Python-Reimplementierung Trade für Trade identisch.
- **Ergebnisse:** keine Variante belastbar besser als B/R0. ALPHA-001 Short stärker, nach Holm nicht signifikant · ALPHA-002 Kandidat 3× ATR/2,5R praktisch gleich ·
  ALPHA-003 V1 5 MNQ Flex ≈ B/R0 3 MNQ · ALPHA-004 0 von 37 Literatur-Mechanismen bestätigt · ALPHA-006 Funded-Median bis Tag 120 1.935 USD (B/R0 Flex), Monate ≥ 1.400 USD 16,7 % ·
  ALPHA-007 0 von 270 Indikator-Tests nach Holm · ALPHA-008 10.003 Versuche, kein Kandidat (Reality Check p 0,079). Details `docs/alpha/EVALUATION_RESULTS.md`.
- **Lucid-Regeln** am 13.12. offiziell geprüft (`docs/alpha/FUNDED_RESULTS.md`); offen: Basis der LucidPro-Scale-DLL.
- **Unverändert:** B/R0, ATAS-Adapter, Recorder, Referenzberichte.
- **Tests:** dotnet 1228/1228, npm 242/242, Vite-Build ok; Browser-Prüfung aller 12 Research-Lab-Ansichten auf Testports 5035/5900.
- **Offen:** ML (Phase 9), Hansen SPA, rollierende WFA, Bayes/evolutionäre Suche; persönliche Orderflow-Strategie blockiert (echte Ticks nötig); Datenlizenz vor Weitergabe des FULL-Pakets klären.
- **Nächster Schritt:** Vorwärtsdaten sammeln und eine registrierte Bestätigungsstudie B/R0 Strukturstop/2R vs. ATR ~2,5× / 2,5–3R auf Daten nach 24.11.2026.
- Codex-Einstieg: `docs/CODEX_HANDOFF.md`; Überblick `docs/alpha/PROJECT_ALPHA.md`.
## Data Engine V2: ATAS-Replay repariert, Tickdatenbank, Data Center (2026-12-15, Branch `feature/data-engine-v2`)

- **Ursache 100×-Fehler (bewiesen):** In ATAS 8.0.16 hat der Geschwindigkeitsknopf keinen Namen mehr (Wert im inneren
  TextBlock, Menü nur per echtem Klick) → alte Probe las „?“ (rc=8). Zusätzlich spielte der Collector am 15.12. den
  Endloskontrakt `#MNQH7` ohne Kontraktprüfung (0 Daten).
- **Probe 1.6.0:** Geschwindigkeit, Replay-Datenmodus/Auto-Wiederholung, Kontrakt-/Datentyp-Gate vor Play, Datenbankmodus.
  Geprüft 03.12.2026 08:00–08:05Z MNQZ6: 1×/10×/100× Ticks und 10× Ticks+L2 identisch zum Live-Mitschnitt (9.221 Trades).
  Ticks+L2: ATAS bietet höchstens 10× an.
- **Ganzer Tag 03.12.2026 (MNQZ6, 100×):** 3.571.350 Trades bis 21:34:43Z, dann wurde ATAS manuell geschlossen →
  `PARTIAL`. Parquet 26,1 MB unter `<TickDB>/MNQ/MNQZ6/2026/`. Gegen Live-Mitschnitt: Replay enthält alle Live-Trades
  plus 119.417 Trades aus drei Aussetzern des Live-Mitschnitts.
- **Neu:** `research/data-engine/` (globex, tickdb, dlm + 19 Tests), Rollkalender bis H23 (berechnet, ungeprüft),
  Collector 1.6.0 mit Leiste „Tick-Datenbank“, Dashboard `/datacenter` + `/api/datacenter` (nur lesend),
  schmale Bildschirme im Layout. `research/atas-api-probe/` gebaut, **nicht** in ATAS ausgeführt.
- **Tests:** dotnet 1222/1222, npm 238/238, tsc + Vite-Build ok, Python 19/19, Probe-Regress bestanden.
- **Offen:** Instrumentwechsel im Chart per Automatisierung gesperrt (Knopf `IsEnabled=False`) → andere Kontrakte
  (H6/M6/U6) brauchen manuelles Umstellen; zweiter Tag + Stopp/Fortsetzen live (Phase G); API-Probe live;
  Jahreslauf konfiguriert (`%LOCALAPPDATA%\AtasSessionCollector\tickdb-download.json`), **nicht gestartet**.

## Korrektur nach externer Prüfung: CME-Rollkalender + Testtrade-Abbruchpfade (2026-12-13, nachts)

- **CME-Rolltermin:** Die 8-Tage-Regel (Rolltermin Do 10.12.) war falsch. Laut CME-Tabelle ist der Rolltermin **Mo 14.12.2026**.
  - Neu: `config/calendars/cme-equity-rolls.json` mit allen Quartalen 2026/2027 (Montag vor dem dritten Freitag, Feiertage geprüft). Das ist die einzige Quelle.
  - Startskript, Adapter (`rolls.json` im FOB-Demo-lib), Recorder (eingebettete Ressource) und Dashboard lesen dieselbe Datei. `rollDaysBeforeExpiry` ist entfernt.
  - Nach dem letzten Eintrag (Rolltermin Z27 am 13.12.2027) ist fail-closed: keine Signale, bis der Kalender ergänzt ist.
  - Die Datei liegt nicht in `config/instruments`, weil der Instrument-Loader dort jede JSON als Profil liest.
  - Geprüft: Dez 2026 laut Nutzerprüfung der CME-Tabelle. Die übrigen Zeilen sind berechnet und mit Sekundärquellen abgeglichen. Die CME-Seite selbst war automatisiert nicht lesbar (403). Die letzten Handelstage M26 (18.06.) und M27 (17.06., Juneteenth) sind nicht gegen die CME geprüft; für die Front-Bestimmung zählt nur der Rolltermin.
- **Technischer Testtrade:** Alle Abbruchpfade liegen jetzt zentral in `DemoTechGuard.Run` (finally → entschärfen). Erfasst sind: kein Ask, Ausnahmen, Ablehnung durch den Controller, gesperrtes Gate, abgelehntes Scharfschalten, bereits laufender Test.
  - Ein laufender Test endet bei Flat, Halted (Order-Ablehnung) oder nach 15 Minuten.
  - Entschärfen storniert keine Schutzorders.
  - Neue Regressionstests in `TechTestGuardTests`: echter Order-Controller, Stop und Ziel bleiben nach dem Timeout bestehen.
- **Versionen:** Adapter 1.3.1, Recorder 1.3.0.
- **Tests:** dotnet 1218/1218, öffentlicher Build 1213 (+4 übersprungen), npm 233/0, Vite-Build ok.

## Kontraktwechsel MNQZ6 → MNQH7 abgesichert, Testtrade entschärft sich (2026-12-13, spät)

- **Befund vorher:** Die Chart-Prüfung ließ jedes Instrument zu, das mit „MNQ“ beginnt, also auch den Endloskontrakt. Laut ATAS-Cache wurde der Endloskontrakt zuletzt am 07./08.12. benutzt. Eine gespeicherte Bot-Position wurde nur nach Simulator zugeordnet, nicht nach Kontrakt. Der Recorder legte Ordner nach Instrumentname an.
- **Jetzt (Adapter 1.3.0, Recorder 1.2.0):**
  - `FuturesContract` (TickStore): Monatskontrakt, Verfall, Front-Monat. *(Die damalige Rollregel `rollDaysBeforeExpiry` ist ersetzt, siehe oben.)*
  - `ChartGate`: sperrt den Endloskontrakt, einen Nicht-Front-Kontrakt und Instrument ≠ Order-Kontrakt.
  - Engine an genau einen Kontrakt gebunden: kein Profil-Übertrag, bei Wechsel Sperre und Entschärfen.
  - `Restore` übernimmt keine Position eines anderen Kontrakts.
  - Recorder: Ordner je Monatskontrakt, Endloskontrakt nach `_endlos`.
  - Dashboard: Kontrakt-, Profil- und Recorder-Prüfung je Kontrakt. Trade-Zeile und Replay zeigen den Kontrakt.
  - Technischer Testtrade: schaltet sich für den Test selbst scharf. Danach ist die Strategie immer NICHT scharf (`DemoTechGuard`).
- **Hinweis (überholt):** Der hier genannte Rolltermin 10.12.2026 war falsch. Richtig ist Mo 14.12.2026, siehe oben.
- **Tests:** dotnet 1205/1205 (+8).
- **Nicht in ATAS bestätigt:** wie ATAS `Security.Code` und `InstrumentInfo.Instrument` für Monats- und Endloskontrakt tatsächlich meldet. Der Cache-Ordner `MNQZ6@CME` spricht für „MNQZ6“. Meldet ATAS etwas anderes, sperrt der Bot mit dem gemeldeten Namen in der Kontrollzentrale.

## Demo-Inbetriebnahme: Ein-Klick-Start, gemeinsamer Tick-Ordner, Kontrollzentrale (2026-12-13, abends)

- **`START-TRADING-DEMO.cmd`** (Repo-Hauptordner) → `scripts/start-trading-demo.ps1`:
  - startet Backend, Dashboard und ATAS nur, wenn sie noch nicht laufen (Port-Prüfung, Besitzer-Prüfung für :5899)
  - legt den Tick-Ordner fest, prüft die Versionen, öffnet `/demo`
  - **schaltet nie scharf**
  - Probelauf: `-DryRun`
- **Gemeinsamer Tick-Ordner** `TickRoot.Resolve` (TickStore). Recorder und `TickDbService` lösen ihn gleich auf: Einstellung → `FOB_TICKS` → `%APPDATA%\FOB\fob-local.json` → `%USERPROFILE%\FOB-Ticks`.
  - Auf diesem PC: **`D:\FOB-Ticks`** (231 GB frei).
  - Ein abweichender Recorder-Ordner wird rot angezeigt.
- **Speicherschutz** `TickSpace`: unter 20 GB Warnung, unter 5 GB pausiert der Recorder (wieder ab 6 GB), die Lücke bleibt sichtbar. Nie löschen.
- **Recorder 1.1.0:**
  - Status enthält `rootSource` und `space`.
  - „Historie nachladen“ steht standardmäßig auf 2: der letzte vollständige Tag + heute.
- **Adapter 1.2.0:**
  - Status enthält `account` (Gate-Prüfung), `session` (aktuelle/nächste Session, NY-Vortagsprofil aus `Br0LiveEngine.Facts`) und `tradesReceived`.
  - Neue Aktion **„Technischer Testtrade“**:
    - nur bei freiem Gate
    - Art `TECH-TEST`, im Dashboard getrennt
    - nie in Heute oder Statistik, B/R0-Tagesregel unberührt
- **Kontrollzentrale** `GET /api/demo/control` (`DemoControlService`) oben auf `/demo`: 18 Punkte mit deutscher Handlungsanweisung und „Warum gerade kein Einstieg“.
- **Tests:** dotnet 1197/1197 (+8); npm 233/233.
- **Bestätigt in ATAS:** noch nichts (So 13.12., Markt zu, ATAS geschlossen). Programmiert und getestet ist es nur gegen Testdaten.
- **Nächster Schritt (Mo 14.12.):**
  1. `START-TRADING-DEMO.cmd` starten
  2. Kontrollzentrale auf „Alles bereit“ bringen
  3. Recorder: Feed-Tiefe (`maxDepthHours`) und Freitag komplett prüfen
  4. bewusst scharf schalten, dann den technischen Testtrade fahren (Abnahme-Checkliste in `docs/ATAS_DEMO_STRATEGY.md`)
  5. erst danach B/R0 laufen lassen

## Demo-Härtung, Funded-Cashflow, Tick-Recorder, neue Mechanismen, Dashboard (2026-12-13)

- **ATAS-Demo-Adapter 1.1.0** (`docs/ATAS_DEMO_STRATEGY.md`, Abschnitt 2b):
  - Kern und Orders nutzen die physische Tickgröße aus `config/instruments`, nie `InstrumentInfo.TickSize` (das ist der gruppierte Chart-Tick).
  - Neue Sperren `ChartGate`: Instrument, Kontrakt-Tick, Tickwert, Chart-Scale ≠ 1, Zeitrahmen ≠ M1.
  - Sperrdatei statt Mutex (zweite Instanz). Überfüllung wird per `:R`-Market korrigiert, danach gesperrt. Auto-Wiederaufnahme nach Neustart.
  - Das Dashboard zeigt „Strategie / Chart“ und „Heute“.
  - **Weiter ohne eine einzige Demo-Order bzw. -Fill.**
- **Lucid Funded-Cashflow:**
  - Varianten A/B/C, Flex (beide Auslegungen der 2. Auszahlung) und Pro.
  - Doku: `docs/LUCID_CASHFLOW_REGISTER.md` und `docs/LUCID_CASHFLOW_RESULTS.md`. Lauf `cfl-20261212-235836` (lokal), Kontrolle 148/148.
  - Ergebnis: Flex → C, Pro → A. Die Mehrheit bekommt in den ersten 30 Tagen 0 USD.
- **Tick-Datenbank:**
  - Kern `src/TradingBot.TickStore` (11 Tests) und ATAS-Indikator `research/atas-tick-recorder` („FOB Tick-Recorder (nur lesend)“).
  - Live über `OnNewTrade`, Historie über `RequestForCumulativeTrades` (Einzelticks). Wiederaufnahme, Duplikate, Lücken, Abdeckung Asien/London/NY/Spät, Speicherübersicht.
  - API `GET /api/demo/ticks`.
  - **Gebaut, noch nie in ATAS gelaufen.** Freier Platz auf C: nur etwa 5 GB → Speicherordner im Indikator auf ein anderes Laufwerk setzen.
- **Neue Mechanismen M1–M3:**
  - Vorregistriert in `docs/AMT_IDEAS_REGISTER.md`, Ergebnisse in `docs/AMT_IDEAS_RESULTS.md`, Lauf `e60-20261213-001741` (lokal).
  - Alle verworfen: M1 ohne Trade (Stops > 25 Punkte), M2 und M3 negativ. **B/R0 bleibt.**
- **Dashboard `/demo`:**
  - Kacheln Eval-Fortschritt (Vorwärtstest), Restpuffer bis Max Loss, Tick-Datenbank.
  - Unter Ergebnisse die Ansicht „Funded-Auszahlungen A/B/C“ (Säulen Flex/Pro, Tabelle mit Restpuffer).
- **Tests:** dotnet 1189/1189; öffentlich 1184 + 4 übersprungen; npm 232/232; Prod-Build grün.
- **Nächster Schritt (Mo 14.12.):**
  1. ATAS mit ATAS Sim starten, MNQ 1 Minute **Scale 1**, Strategie 1.1.0 laut Kurzfassung, „Chart passt“ prüfen, scharf schalten.
  2. Parallel den Tick-Recorder auf einem eigenen MNQ-Chart starten und den Status `feed` (Historientiefe) ablesen.

## ATAS-Demo-Strategie B/R0 + Demo-Bot-Dashboard (2026-12-11)

- **Gemeinsamer Kern:**
  - `Br0Core` (Application) und `src/TradingBot.AtasDemo` (neu): `Br0LiveEngine`, `DemoGate`/`DemoArming`, `DemoOrderController`, `DemoJournal`, `Br0ShadowModel`.
  - Parität über 448 Sessions: Referenz 180 = Kern 180 = Live-Klasse 180. Kausal: 74 016 Präfixe, 0 Abweichungen (`/api/backtest/ofv2/br0/parity?causal=true&live=true`).
- **ATAS-Adapter:**
  - Quelle `research/atas-demo-strategy/` (ChartStrategy „FOB · NY-POC + Eröffnungs-Pullback · DEMO“ 1.0.0). Build, Install und Uninstall per Skript; gebaut gegen ATAS 8.0.16; Ladetest ok.
  - Sendet nur bei `AccountKind == Simulator` und freigegebenem Portfolio. Nach dem Start ist der Adapter aus.
  - Doku und Ein-Bildschirm-Anleitung: `docs/ATAS_DEMO_STRATEGY.md`.
- **Journal:**
  - `%APPDATA%\FOB\atas-demo`, gelesen vom Backend `/api/demo/{now,trades,replay}`.
  - Dashboard `/demo`: Jetzt / Trades / Ergebnisse, Replay pausiert 1×. Keine Order-Knöpfe.
  - Historisches Beispiel `historisch-newyork-2026-11-13`, gekennzeichnet.
- **Nicht nachgewiesen:** ATAS-Demo-Order und bestätigter Demo-Fill. ATAS lief nicht. Es gibt 0 Demo-Trades.
- **Weitere Doku:**
  - `docs/LUCID_FLEX_VS_PRO.md`: Regelmatrix, Beispiel 504,90 ✓, zwei Szenarien für die 2. Auszahlung.
  - `docs/NASDAQ_FULLDAY_TICKS.md`: Inventur; kein voller MNQ-Ticktag in offenem Format.
  - `docs/EVAL_SEARCH_2026-12-11.md`: Suche nicht ausgeführt → B/R0 bleibt.
- **Tests:** dotnet 1157/1157; öffentlich (`-p:FobNoPrivate=true`) 1152 + 4 übersprungen; npm 230/230; Build grün.
- **Nächster Schritt:** ATAS mit ATAS Sim starten, Strategie laut Anleitung hinzufügen, freigeben, scharf schalten. Ersten echten Demo-Trade im Journal und Replay prüfen.

## Vorwärtstest B/R0 – ein Konto auf neuen MNQ-Sessions (2026-12-11)

- **Eingefroren** vor der ersten neuen Session: `config/propfirms/lucid-forward.json`, Freeze 2026-12-11T02:30Z, B/R0 aus `e60-20261211-011303` unverändert. Primär 1 Tick, Stress 2 Ticks getrennt. DLL 1.200 USD als „im Modell angesetzte Tagesgrenze“. Regeln: `docs/LUCID_FORWARD_REGISTER.md`.
- **Stand:** 0 neue Sessions (seit dem Freeze ist noch keine Session beendet). 0 Trades. Konto noch nicht gestartet. Die einzige Live-Aufnahme mit echten Ticks (London 03.12.) liegt vor dem Freeze und dient nur als Übung im Replay.
- **Kontostart:** erster Tag mit London + New York vollständig und NY-Vortagsprofil vollständig. Frühestens Mo 14.12., wenn NY Fr 11.12. als Vorlauf vollständig aufgenommen wird.
- **Neu:**
  - `OrderflowV2Service.Forward.cs`; Footprint-Override in `OrderflowV2Service.cs`
  - Endpunkte `/api/backtest/ofv2/forward{,/ingest,/recorder,/session,/decisions}`
  - `dashboard/src/lib/forwardApi.ts`, `ForwardSection.tsx` (oben im Eval60-Bericht, URL `fws/fwp/fwc`)
  - Register `artifacts/strategy-research/forward/b-r0/{ledger.json,decisions.ndjson,sessions/}`
  - Tests `ForwardTests.cs` (8), `dashboard/tests/forward.test.mjs` (7)
- **Geprüft:**
  - Referenz-Hashes unverändert; Vorwärtspfad = Referenzkandidaten.
  - Isoliert: Konto ab 16.11., vier Trades wie `cands.1.json`, netto 97,50 USD; erneutes Einlesen lässt Register und Konto byte-gleich.
  - Browser: pausiert 1×, Kerze wächst, Zurückspulen 90 → 36 Kerzen, keine Order-Knöpfe, keine Konsolenfehler.
  - dotnet 1134/1134, npm 225/225, Build grün.
- **Nächster Schritt:** einen neuen Handelstag sauber mitschneiden (Backend + ATAS-Bridge, MNQ 1m Scale 1), danach „Neue Sessions einlesen“. **Keine neue Strategiesuche.**

## Geld-Prognose – ein LucidFlex-50K-Konto, Eval → Funded → Auszahlungen (2026-12-11) — gleicher Branch auf `47fccd9b`, **nicht committet**

- **Kontrolle gegen E60:** alle Werte gleich: B/R0 81/59, A/R0 60/40, B-Übergänge 66/0/1/69/14. Browser- und Serverrechnung stimmen in 64 von 64 Zeilen überein.
- **B/R0, 1 Tick, ab Eval-Start**, Beträge an dich nach Split, vor Eval-Kaufpreis:

  | Tag | Median | Mittelwert | ohne Zahlung |
  |---|---|---|---|
  | 60 | 0 | 35 | 120 von 129 |
  | 90 | 0 | 178 | 77 von 109 |
  | 120 | 504,90 | 638 | 29 von 87 |

- **Funded (bedingt):** 30 / 60 / 90 Tage Median 504,90 / 504,90 / 1.330. Die Konten stammen aber aus nur 15 verschiedenen Funded-Starttagen.
- **1.400 USD:** Zwei Blöcke in Folge erreichte kein Konto (0 von 129 ab Eval-Start, 0 von 61 ab Funded).
- **Stresstest** (ohne 25.06., 31.07., 20.10.): Bis Tag 90 zahlt kein Konto aus.
- **Vorwärtstest:** 0 echte Tage.
- **Neu:**
  - `docs/LUCID_MONEY_REGISTER.md`, `docs/LUCID_MONEY_RESULTS.md`, `config/propfirms/lucid-money.json`, `OrderflowV2Service.Money.cs`
  - Endpunkte `/api/backtest/ofv2/money/{run,runs,runs/{id},runs/{id}/account}`
  - `dashboard/src/lib/moneyApi.ts`, `Eval60Money.tsx` (im Eval60-Bericht oben, URL-Parameter `mny*`)
  - Forward-Register `artifacts/strategy-research/forward/ledger.json`
  - Tests `MoneyTests.cs` (6), `dashboard/tests/money.test.mjs` (7)
- **Prüfstand:** dotnet 1126/1126, npm 218/218, `npm run build` grün. Browser-Klickpfad geprüft: Zahl → Startdaten → Kontopfad mit Grafik und Schraffur, Direktlinks, Kaufpreis-Feld. Keine Konsolenfehler, keine Order-Knöpfe. Lauf `mny-20261211-015000`.
- **Offen:**
  - Eval-Listenpreis nicht belegbar (lucidtrading.com 403).
  - Rundung der 90 % (± 1 Cent) unbekannt.
  - Engine-Tageszeile zeigt am Auszahlungstag PnL nach Entnahme (im Money-Pfad korrigiert, in alten Berichten nicht).
- **Nächster Schritt:** NY 14.12. + London/NY 15.12. mit `capture-session.ps1` aufnehmen, extrahieren, Money-Lauf wiederholen.

## E60 – dieselben Konten bis Tag 60 + Idee „Rauschband“ (2026-12-11) — gleicher Branch auf `47fccd9b`, **nicht committet**

- **Kontrolle:** alle 12 Läufe reproduzieren `e30-20261210-192233` an Tag 30 je Start (A/R0 9/156, B/R0 15/150, 0/0).
- **B/R0, 1 Tick:** Von den 150 an Tag 30 offenen Konten 66 bis Tag 60 bestanden, 0 verloren, 1 zuletzt risikoblockiert, 69 offen, 14 Daten fehlen.
  Bis Tag 60 sind 81 von 165 bestanden (2 Ticks: 73), auf fair60 59 von 129 (51). Die 66 hängen an 3 entscheidenden Tagen (20.10., 31.07., 25.06.).
  Beste bestehende 60-Tage-Referenz bleibt B/R0. R1/R2 sind bis Tag 30 schneller, kosten bis Tag 60 aber +53/54 blockierte Konten und bei 2 Ticks 33–39 verlorene.
- **Rauschband (Zarattini/Aziz/Barbon 2024, NY bis 11:55):** allein +10,82 / +9,82 USD je Signal, schlägt beide Kontrollen. Ohne die 3 besten Tage negativ → Gate verfehlt.
  Auf dem Konto: B/R0+NA 86 statt 81 Pässe, aber 37 statt 0 verlorene Konten → **verworfen**. Gamma: mit unserem Bestand nicht prüfbar.
- Neu: `docs/LUCID_E60_REGISTER.md`, `docs/LUCID_E60_RESULTS.md`, `config/propfirms/lucid-e60.json`, `lucid-na.json`,
  `NoiseArea.cs` (Application, offline), `OrderflowV2Service.Eval60.cs`, `.Noise.cs`, Endpunkte `/api/backtest/ofv2/e60/{run,na/run,runs,runs/{id},runs/{id}/account}`,
  `dashboard/src/lib/e60Api.ts`, `Eval60Report.tsx` (Route `?view=results&e60=<id>&e60m=&e60s=&e60h=&e60v=&e60p=&e60a=`, Link aus Eval30 „Dieselben Konten bis Tag 60 →“),
  Tests `Eval60Tests.cs` (3), `NoiseAreaTests.cs` (8), `dashboard/tests/e60.test.mjs` (6).
- Prüfstand: dotnet 1120/1120, npm 211/211, `npm run build` grün. Browser-Klickpfad geprüft: Eval30 → Tag 60 → „nach Tag 30 bestanden“ → Start → Kontoverlauf,
  dazu ein Konto mit Datenende, Toggles und Direktlink. Keine Konsolenfehler, keine Order-Knöpfe. Lauf `e60-20261211-011303`.
- Nächster Schritt: frische MNQ-Sessions nach dem 24.11. aufzeichnen, NY 19.–24.11. nachladen, dann B/R0 unverändert vorwärts beobachten.

## LIM – V1 Limit- gegen Market-Einstieg (2026-12-11) — gleicher Branch auf `47fccd9b`, **nicht committet**

- **Ergebnis: Market bleibt.** Limit an der Triggerlinie (5 min, ≥ 1 Tick Durchhandel) füllt 107 von 146 Signalen; 29 der 39 ungefüllten wären Gewinner (−4.162,50).
  Pro Ursprungssignal −19,85 USD (1 Tick) / −19,06 (2 Ticks); chronologisch 940,50 vs. 3.849,50; Konten 3 MNQ 30 Tage 0 vs. 9 bestanden. Unabhängig von der Fill-Minuten-Behandlung.
- Neu: `docs/LUCID_LIMIT_REGISTER.md` (vor dem Lauf), `docs/LUCID_LIMIT_RESULTS.md`, `config/propfirms/lucid-limit.json`, `OrderflowV2Simulator.SimulateLimit` (Market-Pfad bitgleich über gemeinsamen Kern),
  `PoiReaction.TriggerLine` (nur zusätzliches Feld), `OrderflowV2Service.Limit.cs`, Endpunkte `/api/backtest/ofv2/lim/*`, `dashboard/src/lib/limApi.ts`, `LimReport.tsx` (Route `?view=results&lim=<id>&lims=2`),
  Tests `LimitEntryTests.cs` (7), `dashboard/tests/lim.test.mjs` (3).
- Prüfstand: dotnet 1109/1109, npm 205/205, `npm run build` grün; Browser ohne Konsolenfehler/Order-Knöpfe. Lauf `lim-20261211-004427`.
- Nächster Schritt: kein zweiter Limit-Versuch (Register). Offene Hebel: mehr unabhängige Trades (London/ES), mehr Historie.

## X30 – eigener Tagesstopp + 120 Varianten (2026-12-10, nachts) — gleicher Branch auf `47fccd9b`, **nicht committet**

- **Neu:** `LtRisk.DayStopUsd` in `LucidTraderEngine` (Größe vor dem Einstieg so verkleinern, dass ein voller Stop den Tag nicht unter −Tagesstopp bringt; sonst `PERSONAL_DAY_STOP`).
  B/R2 mit Tagesstopp 600: 48/0/28 (1 Tick), 34/0/28 (2 Ticks) statt 47/0/42 bzw. 39/18/25; größter Tag −605 statt −1.195.
- **Ergebnis: kein Kandidat.** Vorab gewählt A-E0-R450-D600; Prüfung ab 01.08.: 19 Pässe bei 1 Tick, aber 7 bei 2 Ticks (B/R0 13). 14-Tage-Pässe instabil.
- Eval30-Ergebnisseite: sechs Klartext-Karten mit Balken (bestanden/offen/festgefahren/verloren), alte Tabelle unter „Experten“.
- Neu: `docs/LUCID_X30_REGISTER.md`, `docs/LUCID_X30_RESULTS.md`, `config/propfirms/lucid-x30.json`, `OrderflowV2Service.X30.cs`, Endpunkte `/api/backtest/ofv2/x30/*`,
  `dashboard/src/lib/x30Api.ts`, `X30Report.tsx` (Route `?view=results&x30=<id>&x30s=1|2`), Tests `X30Tests.cs` (4), `dashboard/tests/x30.test.mjs` (4).
- Prüfstand: dotnet 1102/1102, npm 202/202, `npm run build` grün; Browser ohne Konsolenfehler/Order-Knöpfe. Lauf `x30-20261210-225100`.
- Nächster Schritt: Tagesstopp 600 als Standard für budgetierte Modelle erwägen (Nutzerentscheidung); für mehr Edge neue Daten nach 24.11. sammeln.

## H14 – neues Marktverhalten für LucidFlex 50K in 14 Tagen (2026-12-10, spät) — gleicher Branch auf `47fccd9b`, **nicht committet**

- **Ergebnis: kein Kandidat – Stopp.** Vier vorab registrierte Ideen (H1 Preisfortschritt je Delta, H2 Akzeptanz außerhalb der Vortages-Value-Area, H3 Kompression + gehaltener
  Rücktest, H4 gescheiterter Gegenimpuls; je a/b + Preis-Kontrolle c = 12 Konfigurationen) – im monatlichen Walk-Forward (April–November) in 0 von 8 Monaten freigegeben.
  In 14 Kalendertagen bestehen **auch V1 und B/R0 0 von 155** Starts; 21 Tage: 2 bzw. 11; 30 Tage: 9 bzw. 15 (je 0 verloren/blockiert).
- Kontrollpunkte reproduziert (142/3.849,50; 9/165; 15/165; Median fehlt 2.406,75; 2 Tage); 28.608 Signale ohne Zukunftswissen nachgeprüft.
- Neu: `docs/LUCID_H14_REGISTER.md` (vor dem Lauf), `docs/LUCID_H14_RESULTS.md`, `config/propfirms/lucid-h14.json`,
  `src/TradingBot.Application/Strategies/Research/MarketBehaviorH14.cs` (Detektor), `src/TradingBot.DevDashboard/Services/Research/OrderflowV2Service.H14.cs` (Lauf),
  Endpunkte `/api/backtest/ofv2/h14/*` in `Program.cs`, `dashboard/src/lib/h14Api.ts`, `dashboard/src/components/results/H14Report.tsx` (Route `?view=results&h14=<id>`, Ergebnisliste),
  Tests `tests/TradingBot.Tests/Research/H14Tests.cs` (9), `dashboard/tests/h14.test.mjs` (4).
- Prüfstand: dotnet 1098/1098, npm 198/198, `npm run build` grün; Browser-Klickweg ohne Konsolenfehler/Order-Knöpfe.
- Lauf: `h14-20261210-222615` (Artefakte gitignored). Nächster sinnvoller Schritt: keine weitere Signalsuche auf denselben Daten; erst neue Daten (nach 24.11.) sammeln.

## Eval30 – Lucid 50K, 30 Kalendertage, 6 Kombinationen (2026-12-10, abends) — Branch `feature/lucidflex-intelligent-trader` auf `47fccd9b`, **nicht committet**

- **Freeze vor dem Lauf:** [LUCID_EVAL30_FREEZE.md](LUCID_EVAL30_FREEZE.md); Konfiguration `config/propfirms/lucid-eval30.json`.
  - Neues Profil `config/propfirms/lucidpro-50k.json` (offizielle Pro-Artikel, gelesen 2026-12-10).
  - Kombinationen: A = V1, B = V1 + OIP-P; jeweils R0 = 3 MNQ, R1 = 300 USD, R2 = 450 USD.
- **Ergebnis:** [LUCID_EVAL30_RESULTS.md](LUCID_EVAL30_RESULTS.md), Lauf `e30-20261210-192233`. Der erste Lauf `e30-20261210-191749` hat identische Kennzahlen.
  - Kontrollen ✓: 142 / 3.880,74 · 3.849,50 · Parität · 3 MNQ = 11.548,50.
  - Flex bis Tag 30 (165 Starts): A/R0 9 · B/R0 15 · B/R2 47, aber 42 blockiert bzw. bei 2 Ticks 18 verloren · A/R2 40 mit 17 Verlusten am 08.10.
  - Kandidat nach der vorab festgelegten Regel: **B/R0** (+6 Pässe, 0 zusätzliche Verluste bei 1 und 2 Ticks). Die zusätzlichen Pässe hängen zu 100 % am 20.10. und 31.07.
  - Auszahlungen für A/R0 und B/R0 nicht beurteilbar (Datenende).
- **Code:**
  - `LucidTraderEngine`:
    - `LtRisk.SizeOnDecision` (Stopweite ab Signalkurs, Puffer strikt);
    - `LtSkip.Reason`;
    - `LtResult.EvalFinalBalance`;
    - Pro-DLL (LucidScale) und Pro-Auszahlung.
  - `PropFirmProfile` erhält Init-Felder für Pro. Ohne diese Felder ist das Verhalten unverändert; der Flex-Pfad bleibt identisch.
  - Service `OrderflowV2Service.Eval30.cs`; API `/api/backtest/ofv2/e30/{run,runs,runs/{id},…/outcomes,…/account}`.
  - Dashboard `Eval30Report.tsx` + `lib/e30Api.ts`:
    - Einstieg im Lucid-Start und in der Ergebnisliste;
    - Nav-Keys `e30,e30p,e30s,e30m`;
    - Kalender über das vorhandene `AccountPanel`.
- **Tests:**
  - dotnet 1089/1089 (neu `Eval30Tests.cs`, 7; V3-Test vergleicht `LtSkip` jetzt mit Grund);
  - npm 194/194 (neu `e30.test.mjs`, 5);
  - `tsc` und `npm run build` grün;
  - Headless-Klickweg (Start → Bericht → Tagklick → A/R2 → 2 Ticks → Pro → Direktlink → Liste) ohne Konsolenfehler, keine Order-Knöpfe.
- **Offen:**
  - Commit nur nach Freigabe.
  - Neue Daten nach dem 24.11. sind nötig, um B/R0 außerhalb von zwei Markttagen zu sehen und Auszahlungen zu beurteilen.
  - Lucid-Support: zählen offene Verluste intraday? Pro-Pufferformel?

## POI-Pullback V1 · Diagnose + „Meine Entscheidung“ (2026-12-10, später) — gleicher Branch, **nicht committet**

- **Befund:** [POI_PULLBACK_V1_DIAGNOSE.md](POI_PULLBACK_V1_DIAGNOSE.md).
  - PP1 testet eine 1m-Näherung: Minuten-Gegenkerzen, Delta der ganzen Bruchminute, 1m-Heavy-Absorption.
  - Nicht getestet sind Antons 4RxV-Gegenkerzen und seine 4RxV-Blase.
  - Kein Signal geändert, keine neue Lauf-ID.
  - Die 65-Tick-Median gehört zur Baseline aller Trades (Hauptmodell 88); im Ergebnisbericht korrigiert.
- **Code:**
  - `PoiPullbackMinute` liefert jetzt `Markers` und `ZonesAfter`.
  - `PpSession` wiederholt eine Session beim Abruf und prüft sie gegen die gespeicherten Kandidaten.
  - `MtfReplayWindow.PullbackMarkers`.
  - `lib/ppReview.ts` (Urteil, Vergleich, Sichtprobe v1) und `chartreplay/DecisionReview.tsx`.
  - Prüfmodus in `PoiPullbackReport.tsx` und `MtfSetupReplay.tsx`.
  - `Chart.onPrice`, `ReplayBar.anim` (lokale Kerzenanzeige).
  - Nav-Keys `pp1rv`, `pp1pr`, `rv`.
- **Tests:**
  - dotnet 1082/1082 (+1 Minutenpfad-Zonen/Marker).
  - npm 189/189 (+5 `ppReview.test.mjs`); `tsc -b` ✓; Build ✓.
  - CDP-Klickweg Journal → Meine Entscheidung → markieren → Bot → zurückspulen → Vergleich → Sichtprobe 12 Fälle → Journal; Tick #159 blind, Ereignis 505336/505337: 0 Konsolenfehler.
- **Offen:** Antons Urteile zur Sichtprobe (bisher „noch nicht bewertet“); Commit nur nach Freigabe.

## POI-Pullback V1 + Replay-Reparatur (2026-12-10) — Branch `feature/lucidflex-intelligent-trader` auf `47fccd9b`, **nicht committet**

- **Regeln/Ergebnis:** [POI_PULLBACK_V1_RULES.md](POI_PULLBACK_V1_RULES.md), [POI_PULLBACK_V1_RESULTS.md](POI_PULLBACK_V1_RESULTS.md).
  - Tick-Läufe `mtf-20261210-0123*-pp-*` (London 03.12.): 1 Bruch, 0 Hauptmodell-Signale.
  - Minutenlauf `pp1-20261210-012411` (448 Sessions): Baseline −14.726 USD, Hauptmodell 189 Trades −1.191 USD → kein Vorteil.
- **Code:**
  - Kern und Pfade: gemeinsamer Kern `PoiPullbackEngine`, Tick-Pfad `PoiPullbackMtfStrategy` (IGatedSetupStrategy), Minutenpfad `PoiPullbackMinute`.
  - Berichte: `Services/Mtf/PoiPullbackReport.cs`, `OrderflowV2Service.PoiPullback.cs`.
  - API: `/api/backtest/ofv2/pp1/*`.
- **Dashboard:**
  - Panels: `PoiPullbackPanel` (MTF-Bericht), `PoiPullbackReport.tsx` (Ergebnisse, Minuten-Replay mit wachsenden Boxen).
  - `lib/ppBox.ts`; Nav-Keys `pp1,pp1tab,pp1f,pp1c,pp1d`.
  - Das Replay startet je Seitenaufruf bei 1× (`replayPrefs` lädt das Tempo nicht mehr aus localStorage).
- **Tests:** dotnet 1081/1081 (neu `PoiPullbackTests.cs`, 10); npm 184/184 (neu `ppBox.test.mjs`, 4); `tsc -b` ✓; `npm run build` ✓.
  - CDP-Abnahme (Tick und Minute): 10 s ≈ 10 Marktsekunden, Pause hält, Einzelschritt = 1 Trade, Rücksprung zur Journalzeile.
- **Offen:**
  - Commit nur nach Freigabe (explizite Dateiliste).
  - Weitere Tick-Sessions nötig.
  - Keine Varianten ohne Auftrag.

## MNQ Orderflow Confluence Scalper V1 (2026-12-07) — Branch `feature/lucidflex-intelligent-trader` auf `47fccd9b`, **nicht committet**

- **Regeln vor dem Lauf:** [CONFLUENCE_SCALPER_V1_FREEZE.md](CONFLUENCE_SCALPER_V1_FREEZE.md), Config `config/strategies/confluence-scalper-v1.json` (v1.0.1; §9: Fehlerfix Spur T – C feuerte je Rohtrade neu).
- **Ergebnis:** [CONFLUENCE_SCALPER_V1_RESULTS.md](CONFLUENCE_SCALPER_V1_RESULTS.md), Lauf `cs1-20261207-052127` (Referenzprüfung NY POC V1 142 / 3.849,50 ✓).
  - Kein Vorteil nach Kosten: H2 597 Signale, E2 −991 USD/1 MNQ, alle Exits negativ, Holm-p = 1; H3 nur 7 Signale.
  - Konten Tag 21 (183 Starts): 10 MNQ 0 bestanden / 69 festgefahren; 25 MNQ 7 / 167. Verlustgrenze wegen Pre-Entry-Veto nie gerissen → Kennzahl „festgefahren“.
  - Spur T nur 1 Session (London 03.12.) → Mechanik-Nachweis für C, keine Statistik.
- **Code:** `Application/Strategies/Research/Confluence/ConfluenceScalperV1.cs` (Zustandsautomat A/B/C/D, Stimmen mit A/D-Zusammenlegung),
  `Backtesting/Ohlc/ConfluenceExitSim.cs` (Exits, Gegenprobe), Service `OrderflowV2Service.Confluence.cs`, API `/api/backtest/ofv2/cs1/{run,runs,runs/{id},…/journal,…/outcomes,…/account,…/session,…/ticks}`.
- **Dashboard:** `ConfluenceReport.tsx` + `lib/cs1Api.ts`; Startbox im Lucid-Start, Ergebnisliste; Nav-Keys `cs1,cs1tab,cs1v,cs1x,cs1q,cs1h,cs1d,cs1t,cs1r,cs1s,cs1g,cs1k,cs1m,cs1n,cs1c`.
  Replay ohne Zukunft (1m+5m, Footprint, A/B/C/D-Panel, Tempo, Rücksprung zur Journalzeile), Spur T mit 4RxV. CDP-Klickweg geprüft, 0 Konsolenfehler, keine Order-Buttons.
- **Tests:** dotnet 1071/1071 (neu `ConfluenceScalperTests.cs`, 18); npm test 171/171 (neu `cs1.test.mjs`, 7); `npm run build` ✓.
- **Offen:** Commit nur nach Freigabe (explizite Dateiliste). Kein Engine-Test für den T-Fix (nur über Neulauf geprüft). Mehr Tick-Sessions nötig, bevor C statistisch bewertbar ist.

## LucidFlex Adaptive Trader V3 (2026-12-07) — Branch `feature/lucidflex-intelligent-trader`, lokal committet (nicht gepusht)

- **Regeln vor dem Lauf:** [LUCID_V3_FREEZE.md](LUCID_V3_FREEZE.md).
  - D0–D5: Gewinnstopp nach ≥ 2 Trades und +2R / +1,5R bzw. +2R ohne Tradezahl; ALT = bisherige Steuerung.
  - Kombinationen A/B/C; R_Tag aus V1-Signalen; nur realisierte Tagesergebnisse.
  - Gründe je Fenster mit fester Priorität; Monte Carlo im Block-Bootstrap; Holm-Korrektur; Kriterien für „robust“.
  - Konfiguration `config/propfirms/lucidflex-v3.json`.
- **Ergebnis:** [LUCID_V3_RESULTS.md](LUCID_V3_RESULTS.md), Lauf `lv3-20261207-043012`.
  - Prüfungen ✓: A-D0 = 142 / 3.849,50; A-ALT = 111 / 3.340,50.
  - Das Pauschallimit kostete −594 USD; D9 allein +161 USD.
  - **Keine robuste Verbesserung:** alle Holm-p = 1,0.
  - Engpass: zu wenige Signale (180/183 Fenster). Kein Konto verloren.
  - Bestanden Tag 21: A-D0 2/183, C-D5 9, B-D5 10.
- **Code:**
  - `LtDayControl` (Gewinnstopp `PROFIT_STOP`, `SupplementOnlyBeforeV1` schaltbar, Positionsstatus wird je Tag zurückgesetzt);
  - `LucidTraderEngine` (`LtResult.Skips`);
  - neu `Backtesting/PropFirm/LucidV3Analytics.cs` (Gründe, Block-Pfade, Bootstrap-p, Holm, MaxDD);
  - Service `OrderflowV2Service.LucidV3.cs`; L21-Replay nach `ReplayCore` ausgelagert;
  - API `/api/backtest/ofv2/v3/{run,runs,runs/{id},…/outcomes,…/windows,…/account,…/replay}`.
- **Dashboard:**
  - `LucidV3Report.tsx` + `lib/lv3Api.ts`;
  - `AccountPanel`, Replay-Charts aus `Lucid21Report.tsx` exportiert;
  - Einstieg: Box im Lucid-Start und Ergebnisliste;
  - Nav-Keys `lv3,lv3tab,lv3c,lv3v,lv3q,lv3p,lv3w,lv3d,lv3t,lv3r,lv3s,lv3x`.
- **Tests:**
  - dotnet 1053/1053 (neu `LucidV3Tests.cs`, 11);
  - npm 164/164 (neu `lv3.test.mjs`, 5);
  - `npm run build` grün;
  - Browser-Klickweg ohne Konsolenfehler, keine Order-Knöpfe; der 21-Tage-Bericht funktioniert weiter.
- **Offen:**
  - Commit nur nach Freigabe.
  - Nächster Schritt laut Daten: mehr unabhängige Signale bzw. neue Daten (Holdout), nicht weitere Tagesregeln.

## LucidFlex 50K – 21 Kalendertage, Ergänzung OIP (2026-12-07) — lokal committet als `a5c5ae28` (nicht gepusht)

- **Regeln vor dem Lauf:** [LUCID_21D_FREEZE.md](LUCID_21D_FREEZE.md) (OIP = erster Pullback nach 5m-Impuls aus der 15-min-Range, mit/ohne Delta;
  Modelle M1–M4; gemeinsame Tagessteuerung max. 2 Einstiege, D9, V1 zuerst, Ergänzung nur ohne V1; Konto-Veto; feste Startfenster).
  Konfiguration `config/propfirms/lucidflex-21d.json` (Gebühr 0,50 USD/Seite, Datenlücken).
- **Ergebnis:** [LUCID_21D_RESULTS.md](LUCID_21D_RESULTS.md), Lauf `l21-20261207-031238` (9 s). **Ziel verfehlt:** Tag 21 M4 0/183 = M1 0/183,
  M3 4/183, keine Kontoverluste; M4 +388 USD fortlaufend, aber DD 604,50 > 486,50. OIP-D nur 13 Signale, Plus fast nur November.
  Altprüfung 142 / 3.880,74 und 3.849,50 (0,50) ✓. Kein Ausführungsexport des echten 3-Tage-Passes im Projekt (CSV-Format im Ergebnisdokument).
- **Code:** `Application/Strategies/Research/OpeningImpulsePullback.cs`; `Backtesting/PropFirm/LtDayControl.cs`; `LucidTraderEngine.cs` (optionale
  Steuerung `LtConfig.Control`, `LtTrade.Kind/DecisionRiskPoints`, `LtResult.Taken/Vetoes/GapOverruns/Blocks` – ohne Steuerung unverändert);
  Service `OrderflowV2Service.Lucid21.cs`; API `/api/backtest/ofv2/l21/{run,runs,runs/{id},…/outcomes,…/account,…/replay}`.
  Dashboard `Lucid21Report.tsx` + `lib/l21Api.ts` (Einstieg im Lucid-Start + Ergebnisliste; Nav-Keys `l21,l21tab,l21h,l21q,l21p,l21m,l21d,l21t,l21r,l21s,l21x`).
- **Tests:** dotnet 1042/1042 (neu `Lucid21Tests.cs`, 12); npm 159/159 (neu `l21.test.mjs`, 5); `npm run build` grün. Browser-Klickweg ohne Konsolenfehler,
  keine Order-Knöpfe.
- **Offen:** Commit nur nach Freigabe. Keine weiteren OIP-Varianten (Freeze). Für den Abgleich mit dem echten 3-Tage-Pass Fill-CSV des Nutzers nötig.

## LucidFlex Intelligent Trader V1 (2026-12-07) — Branch `feature/lucidflex-intelligent-trader` (von `aa80ea8e`), lokal committet, **nicht gepusht**

- **Git vorher:**
  - DTM `9e35764e` und LucidFlex `aa80ea8e` lokal committet; `main` per Fast-Forward auf `aa80ea8e`.
  - Tag `checkpoint/lucidflex-simulator-v1`.
  - Backup `A:\Projects\FOB-backups\2026-12-07-pre-lucidflex-commits`.
  - Nichts gepusht.
- **Doku:**
  - [LUCIDFLEX_INTELLIGENT_TRADER.md](LUCIDFLEX_INTELLIGENT_TRADER.md): Bausteine, Audit, Regeln neu geprüft, Ergebnisse, 13 Antworten, Tabellen.
  - Szenarien vorab in `config/propfirms/lucidflex-intelligent-trader.json`.
- **Code:**
  - `Backtesting/PropFirm/LucidTraderEngine.cs`:
    - Evaluation/Funded mit Statusmodell und Ereignisprotokoll;
    - Bestehen nach jedem Trade;
    - offene Verluste sicher/höchstens/realisiert;
    - Consistency C0–C4, Risiko R0–R4, Auszahlung P0–P3.
  - `OrderflowV2Simulator.cs`: neue Felder `OpenLossSurePoints/OpenLossMaxPoints` (Trades unverändert).
  - Service `OrderflowV2Service.LucidTrader.cs`; API `/api/backtest/ofv2/trader/{run,runs,runs/{id},…/sims,…/account}`.
  - Dashboard `LucidTrader{Report,Charts,Start}.tsx` + `lib/traderApi.ts`:
    - Tabs Konto · Zeit bis Bestehen · Auszahlungen · Risiko · Konto-Replay · Audit · Verzögerung · Vergleich · Regeln;
    - Nav-Keys `lt,lttab,lts,ltm,ltd,ltp,lte,ltx`.
  - Tests: `LucidTraderTests.cs` (11), `dashboard/tests/trader.test.mjs` (8).
- **Lauf `ltr-20261207-010658` (15,5 s):**
  - Reproduktion des Altlaufs 20/20; Engine-Parität 0 Abweichungen.
  - 55 Verluste A · 4 MNQ = 2 Ereignisse (#6115 am 13.05., #8988 am 15.07.) mit **sicherem** offenen Verlust bei < 130 USD Puffer. B überlebt durch D9-Auslassungen davor.
  - Alte MAE enthielt den Teil der Ausstiegskerze hinter dem Stop: korrigiert.
  - ≤ 14 Kalendertage praktisch nie (max. 9 / 223 Starts).
- **Stand:**
  - `dotnet build` 0 Warnungen/Fehler; `dotnet test` 1030/1030; öffentlich 1025 + 4 übersprungen.
  - `npm test` 154/154, `tsc -b` ok, `npm run build` ok.
  - Headless-Klickweg durch alle Tabs inkl. Replay (Sprünge, Play, Chart-Replay-Link) ohne Konsolenfehler, keine Order-Buttons.
- **Offen / nächster Schritt:**
  - Lucid-Support: zählen offene Verluste intraday gegen DLL/MLL?
  - Echte Kommissionen und Kaufpreise in config eintragen.
  - Out-of-Sample-Zeitraum.
  - Verspätete Einstiege sind nicht simuliert.
  - Kein Push ohne Freigabe.

## LucidFlex 50K – Challenge-/Funded-Simulation (2026-12-07) — gleicher Branch `feature/daily-trade-management`, **nicht committet** (Freigabe ausstehend)

- **Regeln mit Quellen, Lücken, Annahmen:** [LUCIDFLEX_50K_RULES.md](LUCIDFLEX_50K_RULES.md) · **Ergebnis + 10 Antworten:** [LUCIDFLEX_50K_RESULTS.md](LUCIDFLEX_50K_RESULTS.md).
- **Code:**
  - Profil `config/propfirms/lucidflex-50k.json`.
  - Simulator `Backtesting/PropFirm/LucidFlexSimulator.cs`: EOD-Trailing, Lock 50.100, DLL soft, MLL hard, Consistency 40 %, 3 Tage, Funded-Auszahlungen/Scaling, max. 5 Auszahlungen; Modi „offen“ (MAE) und „realisiert“.
  - Service `OrderflowV2Service.Lucid.cs`; API `/api/backtest/ofv2/lucid/{run,runs,runs/{id},…/sims,…/account}`.
  - Dashboard: `lib/lucidApi.ts`, `results/LucidFlex{Report,Charts,Start}.tsx` (Überblick · Startdaten-Raster · Konto mit Tagesregler, Kacheln und Equity-Kurve · Regeln). Nav-Keys `lf,lftab,lfv,lfz,lfp,lfm,lfd`.
  - Tests: `LucidFlexTests.cs` (7), `dashboard/tests/lucid.test.mjs` (7).
- **Lauf `lucid-20261207-000539`:** 13.860 Konten, Kontrolle A · 1 Tick = 142 / 3.880,74.
  - Ergebnisse A 1–5 MNQ (1 Tick): bestanden 128 / 162 / 184 / 151 | 206 / 119 | 170 („offen | realisiert“).
  - Verlorene Evaluationen gibt es nur ab 4 MNQ, fast alle nur durch offene Verluste (unsicher).
  - Consistency bremst ab 3 MNQ.
  - Bei 1 MNQ gibt es keine Auszahlung.
  - Das Funded-Überleben reagiert stark und sprunghaft auf Slippage.
  - Die Startdaten überlappen; die Zahlen sind **keine Erfolgswahrscheinlichkeit**.
- **Offene Regelfragen (Lucid-Doku):** DLL-Betrag (1.200 = Nutzerkonfiguration), offene Verluste gegen DLL/MLL, DLL-Reset, Handelstag-Definition, 50 % „Gewinn“ vs. „Kontostand“, 5 vs. 6 Auszahlungen, 4:45 vs. 3:45 PM.
- **Stand:**
  - `dotnet build` 0 Fehler; `dotnet test` 1019/1019; öffentlich 1014 + 4 übersprungen.
  - `npm test` 146/146, `tsc -b` ok, `npm run build` ok.
  - Headless-Klickweg (Liste → Überblick → Startdaten → Konto → Kurvenklick → Regeln → Formular) ohne Konsolenfehler; keine Order-Buttons.
- **Nächster Schritt:**
  - Commit nach Freigabe.
  - Klären (Lucid-Support), ob DLL/MLL offene Verluste intraday prüfen. Das entscheidet bei 4–5 MNQ über 0 oder 55–89 verlorene Evaluationen.

## Tagesmanagement & SELECTIVE TRADER V1 (2026-12-07) — Branch `feature/daily-trade-management` (von `d30e3aa3`), **nicht committet** (Freigabe ausstehend)

- **Regeln vor dem Lauf:** [DAILY_TRADE_MANAGEMENT_RULES.md](DAILY_TRADE_MANAGEMENT_RULES.md) · **Ergebnis + 9 Antworten:** [DAILY_TRADE_MANAGEMENT_RESULTS.md](DAILY_TRADE_MANAGEMENT_RESULTS.md).
- **Code:**
  - Engine: `Backtesting/Ohlc/DailyTradeManagement.cs` (ALLOW/WAIT/REDUCED_RISK/STOP_SESSION/STOP_DAY mit Grund; Tagesstopp bis zum nächsten Handelstag; Presets D0–D10 + ST1).
  - `OrderflowV2Simulator.RunSequential(…, dtm)` – ohne Engine unverändert (Test). `MarketRegimeV2.cs` (Zerlegung „unklar“, V2-Zustände, nur aus früheren Kerzen).
  - Service: `OrderflowV2Service.Daily.cs`; API `/api/backtest/ofv2/daily/{run,runs,runs/{id},…/trades,…/day}`.
  - Dashboard: `lib/dtmApi.ts`, `results/DailyMgmt{Report,Charts,Start}.tsx`, Replay-Panel in `OrderflowV2Replay.tsx` (Status zur Uhr, nicht genommene Einstiege gestrichelt). Nav-Keys `dtm,dtab,dc,dr,dday`.
  - Tests: `DailyTradeManagementTests.cs` (13), `dashboard/tests/dtm.test.mjs` (5).
- **Lauf `dtm-20261206-233916`:** D0 = V1 142 / +3 880,74, Signale = V2-Standardlauf. **Kein Vorteil:** 0/77 Regel-Vergleiche signifikant (kleinstes Holm-p 0,246).
  ST1 auf V1: −7,84 USD, MaxDD −93. ST1 auf Portfolio: −1 662. V1 handelt Ø 0,61/Tag (153 Tage ohne Trade) – Regeln greifen kaum. Kein Merkmal stabil (keine A+-Stufe).
- **Stand:** `dotnet build` 0 Fehler; `dotnet test` 1012/1012; öffentlich 1007 + 4 übersprungen. Dashboard `npm test` 139/139, `tsc -b` ok, `npm run build` ok. Headless-Klickweg (alle Tabs, Tag mit Uhr, Replay mit Panel, zurück, Formular) ohne Konsolenfehler.
- **Nächster Schritt:** Commit nach Freigabe. Portfolio-D7/D5 (+3R bzw. ≥ 2 Trades und +2R) nur als vorab festgelegte Hypothese auf neuen Sessions prüfen – nicht auf diesen 448 Sessions weiter optimieren.

## Smart Orderflow V2 – Adaptive POI Trader (2026-12-06) — Branch `feature/smart-orderflow-v2` (von `main` @ 25d67114), lokal committet, nicht in main

- **Regeln vor dem Lauf:** [SMART_ORDERFLOW_V2_RULES.md](SMART_ORDERFLOW_V2_RULES.md) · **Ergebnis + 10 Antworten:** [SMART_ORDERFLOW_V2_RESULTS.md](SMART_ORDERFLOW_V2_RESULTS.md).
- **Code:**
  - Engines: `Application/Strategies/Research/OrderflowV2/{MarketRegimeEngine,OrderflowV2Engine}.cs` (Regime nur aus geschlossenen 5m-Kerzen; Zonen P1–P3 mit Quellen/Metadaten; 11 Orderflow-Merkmale mit Status ja/nein/n. a.; S2–S4).
  - Simulator: `Backtesting/Ohlc/OrderflowV2Simulator.cs` (9 Ausstiege, RiskEngine-Simulation).
  - Service: `DevDashboard/Services/Research/OrderflowV2Service.cs` (22 Konfigurationen, Robustheit, Replay).
  - API: `/api/backtest/ofv2/{config,run,runs,runs/{id},…/trades,…/journal,…/replay}`.
  - Dashboard: `lib/ofv2Api.ts`, `results/OrderflowV2{Report,Start}.tsx`, `chartreplay/OrderflowV2Replay.tsx` (1m + synchroner 5m-Chart, Overlays, Regime-Band, Kontext, Steuerung). Nav-Keys `v2,v2tab,v2c,v2acc,v2k,v2s`.
  - Tests: `OrderflowV2Tests.cs` (12, inkl. Präfix-Invarianz), `dashboard/tests/ofv2.test.mjs` (6).
- **Lauf `ofv2-20261206-201634`** (`:5899/backtesting?view=results&v2=ofv2-20261206-201634`):
  - V1-Gegenprobe identisch (142 / +3 880,74).
  - **Keine neue Konfiguration überzeugt.** Nur V1 erfüllt alle Kriterien (Holm 0,048; Historien-Bonferroni 1,0).
  - Router −1 237; Portfolio +1 619 (DD 1 755, schlechter als V1).
  - Regime-Filter zerstört V1 (54 % der Minuten „unklar“, dort +2 761).
  - S2/S3/S4 brutto ≈ 0, netto negativ.
  - Trailing für V1 +4 423 (DD 890) – nur Hypothese.
- **Fehler gefunden/behoben:** Look-ahead `InvalidatedAt` (per Präfix-Test, vor dem ersten Lauf); doppelte Sensitivitäts-IDs; ATR fehlte für das Risikobeispiel B.
- **Stand:**
  - `dotnet build` 0 Fehler. `dotnet test` 999/999; öffentlich (`-p:FobNoPrivate=true`) 994 + 4 übersprungen.
  - Dashboard: `npm test` 134/134, `tsc -b` ok, `npm run build` ok.
  - Headless-Chromium-Klickweg: Bericht alle 8 Tabs, Journal → Replay, Schritt/Play/Pause/Speed/Overlays/nächster Trade/zurück, Formular. Keine Konsolenfehler.
- **Nächster Schritt:** Nichts weiter auf diesen 448 Sessions optimieren. V1 auf neuen Sessions (nach 24.11.2026) validieren; Trailing, Momentum/Imbalance und ≥ 3 Quellen erst dort als vorab festgelegte Hypothesen prüfen. Kein Merge nach main und kein Push ohne Freigabe.

## Projektstand gesichert, Lizenztrennung, PaperDemo-Race behoben (2026-12-06) — Commits auf `feature/atas-workspace-bridge`, danach lokal in `main`

- **Backup vor den Commits:** `A:\Projects\FOB-backups\2026-12-06-pre-smart-orderflow-v2` (Bundle aller Refs, Arbeitsbaum-Archiv, Patch, Laufergebnisse,
  Bundle des privaten Moduls). Rohaufnahmen `artifacts/atas-capture` (5,5 GB) und Tick-Cache bewusst nicht kopiert.
- **PRs #22–#25:** alle vier Heads (`dcfe2ebe`, `5a7cb2fe`, `b7ac0741`, `407abe2b`) sind über die Merges `743323cf`/`b111e067` genau einmal enthalten;
  auf GitHub weiterhin offen (nicht geschlossen, kein Push).
- **Lizenz:** Heavy-Absorption-/HVN-Nachbau (Regeln aus statischer IL-Prüfung zweier FuturesFlow-DLLs, eine verschleiert – kein Clean-Room),
  der undokumentierte Bridge-Teil (`OrderFlowLiveBridge.Inventory.cs`, private Felder) und der DLL-Regelabschnitt aus `ATAS_PARITY.md` liegen jetzt
  im **privaten lokalen Modul `A:\Projects\FOB-private`** (eigenes Git ohne Remote). Im Repo: Fassaden `HeavyAbsorptionRule`/`HvnProfileModel`
  + `AtasTwins`-Registrierung; `TradingBot.Application.csproj` bindet das Modul ein, wenn vorhanden. Ohne Modul: „fehlt“ mit Grund, 4 Tests übersprungen
  (`[TwinFact]`), Wächter-Test `AtasTwinsTests`. Öffentlicher Build prüfbar mit `dotnet build -p:FobNoPrivate=true`.
- **Konto-IDs:** echte Connector-/Konto-ID im Masking-Selbsttest von `research/atas-replay-probe/Program.cs` durch synthetische Werte ersetzt
  (die alten Werte stehen seit `4202de2e` in der öffentlichen Historie – keine Historienumschreibung).
- **PaperDemo-Race:** `StartDemoAsync` reserviert den Start atomar unter `_sync`, aktive Session = `Completion` nicht abgeschlossen; Regressionstests
  (16 parallele Starts → eine Session; Neustart nach Stop). Gegenprobe: alter Code fällt im Paralleltest durch.

## Smart POI Orderflow Scalper – Zonen, Bestätigungen B1–B9, Strategien A–E, Replay (2026-12-06) — Branch `feature/atas-workspace-bridge` @ 14f2abf8, uncommittet

- **Regeln vor dem Lauf + Ergebnis:** [SMART_POI_RULES.md](SMART_POI_RULES.md). NY POC V1 unverändert (nur als Benchmark gelesen).
- **Code:** `Application/Strategies/Research/SmartPoi/{SmartPoiModels,SmartPoiEngine}.cs` (Zonen mit stabilen IDs/Status aus Ereignissen, keine Rückwirkung,
  Präfix-Invarianz getestet), `Backtesting/Ohlc/SmartPoiSimulator.cs` (Ausstiege A–D, Stop zuerst bei mehrdeutiger Kerze), `DevDashboard/Services/Research/SmartPoiService.cs`,
  API `/api/backtest/smartpoi/{config,run,runs,runs/{id},…/trades,…/skips,…/candidates,…/journal,…/trade,session}`. Dashboard: `lib/smartPoiApi.ts`,
  `results/SmartPoiReport.tsx` (Überblick mit Antworten 1–8, alle 260 Varianten, Detail, Indikatoren, POI & Score, Robustheit, Journal),
  `chartreplay/SmartPoiReplay.tsx` (Zonen-Overlays mit Schaltern, Zonen-Klick → Details, Zurückspulen blendet später Bekanntes aus), `TickReplayChart` (`onPriceClick`),
  Nav-Keys `spoi,sptab,sps,spv,spx,spacc,spk,spc`. Tests: `tests/.../Research/SmartPoiTests.cs` (9), `dashboard/tests/smartpoi.test.mjs` (5).
- **Lauf `smartpoi-20261206-175916`** (`:5899/backtesting?view=results&spoi=smartpoi-20261206-175916`): **kein belastbarer Vorteil.** Alle Basis-Zellen negativ
  (Basis brutto ≈ 0), 35/260 Zellen positiv mit wenigen Trades. Beste B-komplett-C +491 (103 Trades), ohne 5 beste Tage −253, Holm 1. Score-Test verworfen (ρ 0,002).
  Nicht verfügbar: 4RxV, Naked POC, Globex-Tageslevels.
- **Stand:** `dotnet build` 0/0; `dotnet test` 982/983 – `PaperDemoServiceTests.Double_start_returns_same_running_session` fällt in beiden vollen Läufen,
  einzeln 3× grün. Ursache (vorbestehend, Datei unverändert): `PaperDemoService.StartDemoAsync` prüft nur `IsRunning/Paused`, die der Replay-Loop asynchron setzt → Doppelstart unter Last; `npm test` 128/128; `npm run build` ok. Headless-Sichtprüfung aller Tabs + Replay. Nicht committet.
- **Nächster Schritt:** Keine Optimierung auf diesen Sessions. Wenn weiter, nur eine neu festgelegte Hypothese (z. B. Developing-VAL/Vor-Session-VAL-Reaktion)
  auf **neuen** Sessions prüfen; V1 auf neuen Sessions validieren. PaperDemo-Doppelstart-Race beheben (Startzustand synchron unter `_sync` merken) – nach Freigabe.

## MNQ Orderflow Scalper – S1–S6 + Kombi, 5 Management-Pläne, Vergleich mit V1 (2026-12-06) — Branch `feature/atas-workspace-bridge` @ 14f2abf8, uncommittet

- **Regeln vor dem Lauf:** [SCALPER_RULES.md](SCALPER_RULES.md). Ergebnis steht im Abschnitt „nach dem Lauf“. Der im Auftrag genannte Ordner `MNQ-Scalper`
  (`CLAUDE_START.txt`/`README.md`) wurde auf C:, A:, D: und E: nicht gefunden. Umgesetzt sind die sechs im Auftrag genannten Varianten. V1 bleibt unverändert und wird nur gelesen.
- **Code:** `Application/Strategies/Research/ScalpDetector.cs` (nutzt `HeavyAbsorptionRule`, `HvnProfileModel`, `PoiCatalog.Lvn`),
  `Backtesting/Ohlc/ScalpTradeSimulator.cs` (fixed/be/struct/atr/time, Fills über `OhlcFillRules`), `DevDashboard/Services/Research/ScalperService.cs`,
  API `/api/backtest/scalp/{config,run,runs,runs/{id},runs/{id}/trades,runs/{id}/trade,bars}`. Dashboard: `lib/scalpApi.ts`, `results/ScalpReport.tsx`,
  `chartreplay/ScalpTradeReplay.tsx`, Verdrahtung in `pages/Backtesting.tsx` und `lib/backtestingNav.ts` (`scalp`, `stab`, `svar`, `splan`, `sacc`). Tests:
  `tests/.../Research/ScalperTests.cs` (12, inkl. „Signale hängen nicht von späteren Kerzen ab“) und `dashboard/tests/scalp.test.mjs` (4).
- **Lauf `scalp-20261206-162621`** (448 Sessions; Link `:5899/backtesting?view=results&scalp=scalp-20261206-162621`): **alle Varianten verlieren.**
  Kombi: 3 765 Trades (8,4 je Session), −7 917, PF 0,87. S6: −4 069. S2: −3 419. S3: −1 037. S5: −634. S4: −147. S1: −8 (nur 26 Trades, Absorptionsschwelle zu streng).
  Vor Kosten ist das Ergebnis je Trade ≈ 0 oder negativ. Alle 35 Management-Zellen sind netto negativ, Holm/BH/Reality Check = 1. V1 im Vergleich: +3 881.
- **Stand:** `dotnet build` 0 Fehler/0 Warnungen, `dotnet test` 974/974, `npm test` 123/123, `npm run build` ok. Headless-Edge-Sichtprüfung von Vergleich,
  Variante, Management und Replay. Nicht committet.
- **Nächster Schritt:** Keine Scalper-Optimierung auf diesen 448 Sessions. Falls gewünscht, eine neue Version mit neu festgelegten Regeln anlegen (z. B. S1-Absorption
  relativ zur Kerzenbreite) und als zusätzlichen Mehrfachtest ausweisen. Sinnvoller: V1 auf neuen Sessions prüfen.

## NY POC REACTION V1 – eigenständig, eingefroren, voll ausgewertet (2026-12-06) — Branch `feature/atas-workspace-bridge` @ 14f2abf8, uncommittet

- **Regeln eingefroren vor dem Lauf:** [NY_POC_REACTION_V1.md](NY_POC_REACTION_V1.md) (Level = POC des NY-Fensters 09:30–12:00 ET des Vortags,
  Setup A/B, 2R fest, 1 MNQ, max. 1 Position). Ergebnis als Abschnitt „nach dem Lauf“.
- **Code:** `Application/Strategies/Research/NyPocReactionV1.cs`; `PoiReactionDetector(dynamicLevels:false)`; `PoiTradeSimulator`: `PoiRiskModel`
  (fester USD-Risiko, Max-Kontrakte, gemeinsames Tageslimit, max. Trades/Tag, DD-Abschaltung) + MAE; `DevDashboard/Services/Research/NyPocAnalytics.cs`
  (Kennzahlen, MC Permutation/Bootstrap/Tagesblock, Mehrfachtests), `NyPocV1Service.cs`, API `/api/backtest/nypoc/*`.
  Dashboard: `lib/nypocApi.ts`, `results/NyPocStart.tsx`, `results/NyPocReport.tsx`, `results/nypocCharts.tsx`, `chartreplay/NyPocTradeReplay.tsx`.
  **Fix:** `backtestingNav.ts` KEEP enthielt `poi`/`rid`/`plan` nicht – POI-Bericht-Links fielen auf die Liste zurück; jetzt mit Test.
- **Lauf `nypoc-20261206-060156`:** 142 Trades, +3 880,74, PF 1,87, WR 47,2 %, MaxDD 476. Rekonstruktion +4 117 → +3 997 (1 fremder Stop) → +3 881
  (4 Überlappungen). Mehrfachtests: Bonferroni/Holm 1,0, BH 0,89, Reality Check 0,74 → kein belegter Edge. Szenario `nypoc-20261206-060341`.
- **Stand:** `dotnet build` 0 Fehler, `dotnet test` 962/962, `npm test` 119/119, `npm run build` ok. Sichtprüfung per Headless-Edge-Screenshots
  (Übersicht, MC, Robustheit, Replay rid 54/133, Start). Nicht committet.
- **Nächster Schritt:** V1 unverändert nur auf neuen Sessions mit vollständigem NY-Vortags-Footprint prüfen (getrennt ausweisen); keine Optimierung.

## Momentum am Preislevel (POI) – Katalog, Setup A/B, Momentum-Varianten, 2R vs. Trailing, Positionsgröße (2026-12-06) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Regeln vorab:** [POI_MOMENTUM_RULES.md](POI_MOMENTUM_RULES.md) (Abschnitte 1–6), Ergebnis als Abschnitt 7 „nach dem Lauf“ angehängt.
- **Code:** `Application/Strategies/Research/PoiMomentum.cs` (PoiCatalog, PoiReactionDetector), `Backtesting/Ohlc/PoiTradeSimulator.cs`
  (2R | Trailing, paarweise/sequenziell, Positionsgröße + gemeinsames Tageslimit), `OhlcFillRules.cs` (Fill-Regeln jetzt mit der Engine geteilt),
  `DevDashboard/Services/Research/PoiMomentumService.cs` + `/api/backtest/poi-momentum/*`. Dashboard: `lib/poiApi.ts`,
  `results/PoiMomentumReport.tsx`, `chartreplay/PoiTradeReplay.tsx`, `TickReplayChart` (optionale `overlays`/`zones`, rückwärtskompatibel).
- **Lauf `poi-20261204-185534`** (448 Sessions, bekannte Historie, kein Holdout): Link `:5899/backtesting?view=results&poi=poi-20261204-185534`.
  Preisreaktion paarweise 2R −5 727 (2 626 Trades), Trailing −6 883. Einziger POI-Typ mit deutlichem Plus: `ny-poc` 146 / +4 117 (+1 Tick +3 971),
  Mehrfachvergleich beachten. Momentum (Kerze + Delta) je Trade schlechter; nur „+ Volumen“ knapp positiv (+0,65/Trade, +1 Tick negativ).
  Trailing: London besser, NY schlechter; 102 Gewinner → Verlust. Vortag-Typen gesperrt (kein Globex-Tag), Supertrend nicht verfügbar.
- **Stand:** `dotnet build` 0 Fehler/0 Warnungen, `dotnet test` 953/953, `npm test` 115/115, `npx tsc` ok, `npm run build` ok.
  Browser-Sichtprüfung **nicht** erfolgt (kein Browser in der Sitzung); API und Vite-Module geprüft. Nicht committet.
- **Nächster Schritt:** `ny-poc` als einzelnen Kandidaten fixieren und nur auf neuen Mitschnitten (ab 05.12.) prüfen; Vortag-Levels erst mit Globex-Daten.

## Kandidat or15-preis fixiert, Ausreißer-Check, Prüfung auf ungenutzten Tagen (2026-12-04, nachts) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Kandidat:** „15-min-Opening-Range · Preisregel allein“ (`or15-preis`) aus `ofv-20261204-174125`, Regeln fixiert in
  [OR15_FRESH_DAYS_FREEZE.md](OR15_FRESH_DAYS_FREEZE.md). Direktlink `:5899/backtesting?view=results&ofv=ofv-20261204-174125&var=or15-preis&osess=Beide`.
- **448 (in-sample):** +608,50 aus 300 Trades, hängt an Ausreißertagen: ohne die 3 besten Tage in London, New York und Beide jeweils negativ
  (Beide −146,04). NY trägt +446,44, davon +266,44 an einem Tag (05.08.).
- **Ungenutzte Tage:** `research/strategy-search/extract_fresh_candles.py` → `artifacts/strategy-research/candles-fresh` (1m-Chart-Historie der
  ATAS-Mitschnitte, Rohpreise). Geeignet nur London 27.11., London 02.12., NY 02.12. Lauf `ofv-20261204-182141-ungenutzt`:
  2 Trades, −30,06 (beide Stop nach 1 min). Ohne Aussagekraft.
- **Code:** `OfDataSet` + `POST /api/backtest/orderflow-variants/run?dataset=ungenutzt` (feste Liste, sonst 400); Listenzeile mit Zeitraum/Datensatz;
  Kerzen-Replay zeichnet bei 15-min-Range Hoch und Tief, Schrittkette nennt die Levelart.
- **Stand:** `dotnet build` 0 Fehler, `dotnet test` 944/944, Dashboard `npm test` 112/112, `npm run build` ok. Nicht committet.
- **Nächster Schritt:** mehr ungenutzte Tage erst durch neue Mitschnitte (ab 05.12.) – vorher keine Aussage über diesen Kandidaten.

## Orderflow am 1m-Schluss, Datenbestand 448 Sessions, 4RxV im Tick-Replay (2026-12-04, spät) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Datenbestand:** `research/data-audit/session_inventory.py` → `artifacts/data-audit/2026-12-04/session_inventory.json`, Doku
  [SESSION_DATA_INVENTORY.md](SESSION_DATA_INVENTORY.md). 448 Session-Tage: Kerzen 448, belegter 1m-Orderflow (Bid/Ask je Preis und Minute) 448,
  echter 4RxV-Intrabarverlauf 0 (Ticks aus 1m-Kerzen generiert); 8 Tage zusätzlich mit 5m-Serverhistorie, London 20.11. mit 1 Live-Minute.
  `GET /api/backtest/data-inventory`, Tabelle im Backtest-Formular („X von 448 auswertbar“ je Variante).
- **Variantenlauf „Fehlausbruch – Orderflow am 1m-Schluss“:** Regeln vorab in [ORDERFLOW_1M_VARIANTS.md](ORDERFLOW_1M_VARIANTS.md) (Ergebnis dort angehängt).
  `OrderflowFailedBreakoutCandleStrategy` (Application/Strategies/Research), `OrderflowVariantService` + `/api/backtest/orderflow-variants/*`,
  Footprint-Export `research/strategy-search/extract_footprint.py` → `artifacts/strategy-research/footprint1m` (lokal). Lauf `ofv-20261204-174125`:
  10 Varianten × London/NY/Beide × 1/2 Ticks. Kein Favorit; Filter verbessern Netto nur in London auf der verlierenden 5m-Basis, je Trade schlechter.
- **Ergebnisse-Seite:** Kopf, KPI-Zeile (Netto | Max. DD | PF | Trades), Equity mit Drawdown (Entwicklung), Variantenvergleich mit Ergebnisklassen,
  Wirkung je Filter (vermiedene Verluste / verpasste Gewinne / unbekannt / zusätzlich → Journal → Replay), Robustheit (MC, Kostenstress; WF/Holdout mit Grund).
- **Replay:** Kerzen-Trades → `CandleTradeReplay` (1m-Footprint + 5m + Entscheidungskette; 4RxV mit Grund + Link). Echte Tick-Läufe → `MtfSetupReplay`
  jetzt mit „Alle Charts“ (4RxV Scale 2 groß, 1m Scale 4, 5m Scale 6, 1m-Footprint, eine Uhr), klickbarer Kette, Fill-Marker → Journalzeile.
  Grauer Range-Knopf: im Tages-Replay (Collection = generierte Ticks), in OHLC-Berichten und in `MtfTradeReplay` auf generierten Ticks jetzt sichtbarer Grund
  + Direktlink auf den echten 4RxV-Replay (`mtf-20261204-042447-ticks-20261203-basis`, Trade 8). `MtfTradeReplay` erlaubt 4RxV bei belegten Einzeltrades.
- Geprüft: .NET Build 0 Warnungen, 944/944; Dashboard 112/112, tsc ok, `npm run build` ok. Browser: Pfad Ergebnisse → Lauf → Journal → Im Replay → 4RxV,
  Play (offene 4RxV-Kerze #2560 → #2564), Pause, 1 Tick, Chartwechsel ohne Uhr-Reset, Rücksprung vor den Einstieg (Fill verschwindet), Zurück markiert Zeile.
- Offen: Walk-forward/Holdout für den Variantenlauf nicht implementiert; HVN „nicht erfüllt“ auf Session-Daten nicht belegbar; mehr echte Tick-Sessions (NY).

## Backtesting-Dashboard überarbeitet: Replay-Play, Ergebnisse + Robustheit (2026-12-04, abends) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Ein Startweg:** `A:\Projects\FOB-atas-bridge\start-dashboard.cmd` → API :5034 + UI :5899 aus diesem Ordner (startet nichts doppelt),
  öffnet `http://127.0.0.1:5899/backtesting?view=results`. Das Skript im Hauptrepo (`FuturesOrderflowBot`, älterer Stand) nicht parallel starten.
- **Play-Fehler (Tick-Replay):** Die Uhr wurde je 100-ms-Takt aus dem aktuellen Trade neu berechnet (`Zeit(Trade) + 100 ms × Tempo`), nicht aufsummiert.
  War der Abstand zum nächsten Trade größer, blieb der Cursor stehen (Lauf `…-basis`, 1×: 50285 → 50285 nach 3 s; 15,5 % der Abstände > 100 ms).
  Neu: `lib/replayClock.ts` (summierende Marktuhr, Stopp am Ende) + `useReplayPlayer` + `ReplayBar` (feste Leiste unter dem Chart).
  Gilt für Setup-, Trade- und Kerzen-Replay; im freien Tages-Replay sitzt die Leiste jetzt ebenfalls unter dem Chart.
- **Ergebnisse:** Liste Strategie | Zeitraum | Session | Daten | Trades | Netto (inkl. Strategiesuche `search-…`, 448 Session-Tage).
  Je Lauf: Equity + Drawdown auf gleicher Zeitachse, 4 Kernzahlen + „Alle Kennzahlen“, darunter **Robustheit** (Monte Carlo | Walk-forward | Holdout |
  Kostenstress) mit Status: Ergebnis / berechenbar / nicht möglich + Grund / nicht implementiert. Berichte: Werte aus dem gespeicherten Bericht.
  Tick-/Session-Läufe und Strategiesuche: Monte Carlo per „Berechnen“ auf gespeicherten Netto-Trades (`RobustnessService`,
  `/api/backtest/robustness/montecarlo`, Ablage `artifacts/robustness`). Kostenstress Tick-Lauf = Lauf mit gleicher Anfrage und anderer Slippage.
  „Zurück“ aus dem Replay markiert dieselbe Journal-/Kandidatenzeile.
- **Backtest:** Zeile „Rechnet auf … · Kosten …“ (aus Vorschau/Gebührenprofil), „Erweitert“ heißt jetzt „Einstellungen“.
- Geprüft: .NET 944/944 (1 Lauf mit flackerndem `PaperDemoServiceTests.Double_start_returns_same_running_session`, einzeln 3× grün), Dashboard 112/112,
  tsc ok, `npm run build` ok. Browser (Playwright): Play/Pause/Schritt, Ein-/Ausstiegsmarker, Zurückspulen, Ende, Rücksprung.
- Offen: erstes Laden großer Sierra-Kerzen für den Kerzen-Replay ~80 s (danach Cache); Walk-forward/Holdout für Tick-Läufe nicht implementiert.

## Strategiesuche V2: A/B/C auf Kerzenhistorie + Tick-Paarvergleich (2026-12-04) — Branch `feature/atas-workspace-bridge`, uncommittet

- Freeze vor dem Lauf: [STRATEGY_RESEARCH_V2_FREEZE.md](STRATEGY_RESEARCH_V2_FREEZE.md). Ergebnisse: [STRATEGY_RESEARCH_V2_RESULTS.md](STRATEGY_RESEARCH_V2_RESULTS.md).
- Neu: `research/strategy-search/extract_candles.py` erzeugt 1m-Kerzen je Session-Tag aus den ATAS-Collections, nur lokal unter
  `artifacts/strategy-research/candles`. Außerdem `SessionCandleSetupStrategy` + `CandleStrategyCatalog` (Application/Strategies/Research,
  Varianten A/B/C mit je 1R/2R), `StrategySearchService` + `POST /api/backtest/strategy-search/run` (bestehende `OhlcBacktestEngine`),
  Tick-Variante `fehlausbruch-v1-ohne-orderflow` (dieselben Kandidaten, Signal beim 1m-Schluss).
- Ergebnis: 448 Session-Tage (London 228, NY 220). **Keine Variante erfüllt die Auswahlregel, also kein Favorit.** Am knappsten war C-1R NY:
  Entwicklung +1875,86 (PF 1,08), Schluss −549,50. Tick-Paarvergleich (nur London 03.12.): 4RxV +2,30 $/Trade auf 10 Paaren, 4 besser / 6 schlechter, damit kein Beleg.
- Der Schlusszeitraum 01.09.–24.11.2026 ist verbraucht. Nächster Schritt: mehr Tick-Sessions mit Rohstrom (vor allem NY), neue Ideen nur mit neuem Freeze.
- Geprüft: .NET 944/944, Dashboard 102/102.

## Strategieauswertung V1 auf echten Tick-Sessions (2026-12-04, 05:30 UTC) — Branch `feature/atas-workspace-bridge`, uncommittet

- Eingefroren vor den Läufen: [STRATEGY_V1_FREEZE.md](STRATEGY_V1_FREEZE.md). Ergebnisse: [STRATEGY_V1_RESULTS.md](STRATEGY_V1_RESULTS.md).
- Neu: Dataset `tick-sessions` (Backtest = Paper-Pfad, 8 h Vorlauf, Sessionplan je Auswahl), `TickSessionInventory` + `GET /api/backtest/mtf/tick-sessions`
  (geeignet = Live-Rohstrom Scale 1, lückenlos Sessionbeginn–Close-Out, Vorlauf ≥ 10 min; Doppelaufnahmen zählen einmal),
  Varianten `-hvn` / `-ha` (nur Entwicklung), `slippageTicks` für die Sensitivität. UI: Backtest → Strategie → Daten „Echte Tick-Sessions“ → Von/Bis/Sessions → Start.
- Ergebnis: nur **London 03.12.** geeignet (Entwicklung). Basis 10 Trades **+149,20** (PF 2,02, DD 50,28; 2 Ticks: +144,70; ohne besten Trade +55,48);
  HVN + HA 1 Trade +44,72. HVN fast nie auswertbar (braucht 2.530 1m-Kerzen Profilverlauf). Keine NY-Session mit Rohstrom.
- Entscheidung: Basis V1 unverändert auf Paper beobachten; Filterauswahl: Daten reichen noch nicht.
- Nächster Schritt: nach 11:10 UTC London 04.12. (Schlussprüfung) einmalig mit Basis und HVN + HA rechnen; NY-Session mit Rohstrom aufnehmen.
- Geprüft: .NET 938/938, Dashboard 102/102, tsc ok, Replay der drei Beispielfälle `reproduced: true`.

## Erster benutzbarer Paper-Modus (2026-12-04, früh) — Branch `feature/atas-workspace-bridge`, uncommittet

- Bedienweg: Marktdaten → Tab „Live“ → Panel „Paper“: Variante „Basis“ / „Basis + HVN + Heavy Absorption“ → „Paper starten“ / „Paper stoppen“.
  Darüber der eine Satz zum aktuellen Grund (Warte auf 5m-Bruch / 1m-Schluss / 4RxV-Delta / Trigger, Sessionpause, Datensperre, Feed fehlt …),
  offene Position (Richtung, Einstieg, Stop, Ziel, Paper-PnL), 1m-Chart mit Level/Trigger/Stop/Ziel, Journal mit „Im Replay öffnen“
  (`/backtesting?view=replay&setup=<runId>&sid=<Kandidat>` → bestehende Setup-Replay-Ansicht, Cursor 15 s vor dem Trigger).
- Technik: `PaperService` (DevDashboard/Services/Paper) liest den laufenden ATAS-Mitschnitt (`artifacts/atas-capture/<neuester>`, MNQ-Rohchart
  Scale 1) nur lesend nach (Aufnahme bleibt ungestört), nimmt nur Live-Trades (Empfang − Marktzeit ≤ 30 s), schreibt jeden verarbeiteten Trade
  nach `artifacts/paper-runs/<runId>/ticks.ndjson` und gibt ihn an die BESTEHENDE `BacktestEngine` (BacktestExecutionAdapter + FillModel,
  RiskManager, OrderManager; kein Broker). Regel/Chart-Builder wie Backtest (`SetupBacktestStrategy`, `MultiTimeframeHost`).
  `PaperSessionGate` (Application): Sessionplan London 08–11 (Scale 2) / New York 09:30–12 (Scale 4), Close-Out 5 min → Glattstellung,
  Pause → keine Einstiege, Datenlücke > 60 s → neues Segment, „Paper stoppen“ marktzeitbasiert (Wiederholung identisch).
  Entscheidungen (Kandidaten, Entscheidungsspuren mit damals bekannten Bars, Vorfälle) in `decisions.ndjson`. Ergebnis als `mtf-paper-…` in
  `artifacts/mtf-runs`; nach jedem geschlossenen Trade Zwischenstand per Wiederholung (Abgleich → „reproduziert“).
- Geprüft 04.12. ~04:58 MEZ (Test-Backend :5035, Mitschnitt 20261204-031839): Vorlauf ~68.500 Trades, danach live; Zustand „Sessionpause –
  nächste Session London ab 09:00“; Stopp speichert Lauf; Setup-Replay über die Mitschrift `reproduced: true`. Noch KEIN Paper-Trade erlebt.
- Tests .NET 930/930 (neu `PaperSessionGateTests` 7), Dashboard 102/102 (neu `paper.test.mjs`).
- Offen: erster echter Paper-Trade in London/New York; Paper braucht einen laufenden Mitschnitt (Bridge → Backend mit Listener 5036);
  HVN-Filter im Paper meist „nicht auswertbar“ (2530 1m-Kerzen Vorgeschichte fehlen) → Filtervariante handelt dann bewusst nicht.

## London 03.12. abgeschlossen, Lückentest, fehlende 1m-Bridge (2026-12-03, abends) — Branch `feature/atas-workspace-bridge`, uncommittet

- 13 Trigger → 10 Trades: die 3 ohne Fill (#96, #114, #115) = „Position offen“, belegt durch Journal-Trade #5 bzw. #10. Ergebnisse-Ansicht zeigt das
  je Kandidat; Vergleich trennt „Filterregel nicht erfüllt“ (10, alle HA) von „Daten reichen für ein Urteil nicht“ (3, alle HVN-Vorgeschichte).
- Lücken: `DataGaps.Split` (Application/MarketState) teilt bei > 60 s (genau 60 s nicht); Art je Lücke: CME-Pause / Feed-Ausfall (belegt über
  `artifacts/atas-capture-feed/<id>.json` aus `research/atas-live-bridge/feed_outages.py`) / unbelegt. Neue Tests `DataGapTests` (7).
  London neu gerechnet (mtf-20261203-180631/-180646): Lauf-Fingerabdrücke identisch zu -160450/-160511.
- „UNKNOWN“: Der Bridge auf „MNQ 1m Chart“ (Scale 4) fehlt im gespeicherten Workspace (Backup 02.12. 16:52 noch vorhanden, 03.12. nicht mehr).
  Die UNKNOWN-Verbindungen = eine vom Chart getrennte Bridge-Instanz, deren Sender weiterlief (gleiche sessionId, 612 Offline-Trades, dann keine).
  Neu: `check_sources.py` (+ Selbsttest), in `capture-session.ps1` ~3 min nach Start und alle 15 min; meldet fehlende/stumme/abweichende Quellen.
- Nächster Schritt: In ATAS „MNQ 1m Chart“ → „OF Live Bridge (read-only)“ ergänzen, dann neue Session aufnehmen. Kein weiterer Mitschnitt vorhanden.
- Tests .NET 923/923, Dashboard 99/99.

## Erster echter London-Vergleich 03.12. (2026-12-03) — Branch `feature/atas-workspace-bridge`, uncommittet

- Mitschnitt `20261202-225508`: Rohquelle MNQZ6 M1 Scale 1 (902.417 Trades, 00:00:00–12:10:17 MEZ), 4RxV Scale 2, 5m Scale 6; 1m Scale 4 FEHLTE
  (zwei Bridge-Instanzen „UNKNOWN“ ohne Trades). Drei Rithmic-Ausfälle laut ATAS-Log 02:16–03:23 MEZ → Mitschnitt in Abschnitte geteilt; London in Abschnitt 4.
- Code: Abschnitte an Datenlücken > 60 s, `EvaluateFromUtc` (Testfenster, Vorlauf nur Aufbau), Start C im Abschnitt des Fensters, Kontrakt MNQ+Monatscode.
- London 09:00–12:00 MEZ: Basis 38 Kandidaten / 13 Trigger / 10 Trades / 7,80 Gebühren / +149,20 netto; Filter 1 erfüllt / 10 nicht erfüllt / 3 n. a. /
  1 Trade / 0,78 / +44,72. Läufe mtf-20261203-160450 (Basis), -160511 (Filter). Tests .NET 916/916, Dashboard 96/96.

## London-Mitschnitt 03.12. läuft an, HVN-Abdeckungsregel (2026-12-02, 19:45 UTC) — Branch `feature/atas-workspace-bridge`, uncommittet

- `capture-session.ps1 -Session London -Date 2026-12-03 -FromGlobexOpen` gestartet (wartet bis 22:55 UTC, Empfänger :5035/5036 bis 11:10 UTC).
  Während des Mitschnitts im Worktree NICHT bauen/testen (DLL-Sperren). Test-Backend :5035 vorher beendet; :5899/:5034 unberührt.
- HVN „nicht erfüllt“ nur bei belegter Abdeckung (≥ 2530 Kerzen ODER 1m-Chart-Historie bei Verbindung ≥ Footprint-Beginn); `CaptureSource.ConnectedUtc/HistStartUtc`.
- Offen: ATAS starten, MNQ-Chart Scale 1 + Bridge (nicht speichern); nach Aufnahme Prüfung + Basis/Filter-Lauf. Tests .NET 916/916.

## Fall #11 geklärt, keine geeignete echte Session, Mitschnitt-Skript (2026-12-02, spät) — Branch `feature/atas-workspace-bridge`, uncommittet

- HVN rechnet in 1,0-Zeilen des Scale-4-Charts (`InstrumentInfo.TickSize` = 1, IL belegt); Vergleich war korrekt, Zahlen unverändert. Replay zeigt
  Rohpreis/Zeile/Zonen-Rohbereich/Regel/Grenz-Ticks; Grenztest (19796,75 drin, 19797,00 draußen). Tests .NET 914/914, Dashboard 96/96.
- Neue Mitschnitte seit 30.11.: nur Fragmente ohne Rohquelle/4RxV Scale 4 → kein Vergleich auf echter Session. Bridge-Hist-Kerzen ohne Footprint.
- `research/atas-live-bridge/capture-session.ps1` (Startbefehl) + `check_capture.py` (Prüfung). Nächster Schritt: Mitschnitt London 03.12. mit
  zusätzlichem MNQ-Chart Scale 1 + Bridge; Entscheidung des Nutzers zur HVN-Vorgeschichte (2530 Bars vs. ATAS-Ladebereich 1 Tag).

## Technischer Backtest V1 + Filter HVN/Heavy Absorption (2026-12-02, abends) — Branch `feature/atas-workspace-bridge`, uncommittet

- `SetupBacktestStrategy` (`fehlausbruch-delta-v1`, `…-hvn-ha`) auf derselben Regelinstanz wie der Beobachter; Testmodell v1 (1 MNQ, Stop 1 Rohtick
  jenseits Rohtief/-hoch der Bestätigungskerze, Ziel 2R vom Fill, Marktorder beim nächsten Ereignis); `FillGuard` in Engine/Adapter (optional).
- `HvnHaFilter`: C#-Nachbauten auf 1m (HA „Nachbau, bestätigt“, HVN „Nachbau, ungeprüft“); DLL-Hashes = Uploads; keine Originalausgaben aufgezeichnet.
- Synthetische Abnahme: Long/Short-Handrechnung 10/10 Felder gleich; Filtervergleich Basis 4 Trades ↔ Filter 1 (A n. a., C durch HA, D durch HVN).
  27.11. NY: beide Varianten 0/0/0, Bericht → Level-Bilanz 14:55. Bericht `docs/SETUP_BACKTEST_2026-12-02.md`. Tests .NET 912/912, Dashboard 96/96.
- Nächster Schritt: HVN-Zonengrenzen gegen ATAS prüfen (Bridge-Export der Zonen) und längere Live-Aufnahme (≥ 2530 1m-Kerzen Vorgeschichte).

## Setup-Beobachter „Gescheiterter Ausbruch mit Delta-Bestätigung“ V1 (2026-12-02) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Regel (eine C#-Implementierung):** `src/TradingBot.Application/MarketState/Setups/FailedBreakoutDeltaSetup.cs` + `SetupObserverStrategy`
  (`setup-beobachter`, erzeugt nie ein Signal). Level = Tief/Hoch der letzten abgeschlossenen, vollständigen 5m-Kerze (Scale 6), 1m-Bestätigung
  (Scale 4) strikt zurück, 4RxV-Kerze (Session-Scale) nach der Bestätigung mit passendem Delta, Trigger = erster Rohtrade strikt jenseits (Signal,
  kein Fill). Frist 5 Marktminuten, Datenlücke/Sessionende/unsynchrone Kette beenden mit Grund; Level-Bilanz („warum kein Ausbruch“) je Level.
- **Lauf:** `MtfRunRequest` `M1Scale`/`M5Scale`/`StartCRefSource`; Start C im echten Lauf (`RangeXvStartC.Plan` → `MultiTimeframeHost.ScheduleRangeResume`).
  Endpunkt `GET /api/backtest/mtf/runs/{id}/setup?id=|at=`. Dashboard: Replay → „Setup ansehen“ (`MtfSetupReplay.tsx`).
- **27.11. NY (Quelle 6 roh, 7 Start C, 4RxV Scale 4):** kein Kandidat. Erstes Level ab 14:50:00.003 (5m 14:45: Tief 26224,5 / Hoch 26364), Kurs
  bis 14:55:00.011 nur 26259,25–26353,25; zweites Level (14:50: 26259/26352) bis Datenende 14:55:02.683 nur 26308,5–26321,5.
- **Tests:** .NET 908/908 (10 synthetische Setup-Tests: Long/Short-Trigger, Berührung, Schluss auf Level, Sessionende, Lücke, Präfix, Frist,
  Ereignisreihenfolge, Vorgeschichte), Dashboard 96/96.
- **Nächster Schritt:** fachliche Entscheidung zum Level (siehe Abschlussbericht), danach längere Live-Aufnahme mit 5m-Vorgeschichte; Stop/Ziel/Fill später.

## 4RxV-Start C im C#-Pfad + Replay-Nachweis 27.11. (2026-11-30) — Branch `feature/atas-workspace-bridge`, uncommittet

- `RangeXvBarBuilder.ResumeInBar` / `MultiTimeframeHost.ResumeRange`: offene Kerze einmal aus ATAS, danach nur Rohtrades. Übergabe zur Laufzeit über
  Empfangszeit + gepufferte Rohtrades + kumuliertes Volumen (`RangeXvStartC`). Referenz 41164: nutzbar ab Trade 41164, 4/4 ATAS-Meldungen gleich.
  588/602 Zwischenstände zur Laufzeit eindeutig (166 im Zeitstempel geschnitten), 14 mehrdeutig → gesperrt; 37 Starts 574/574 gleich.
- Dashboard: Backtesting → Replay → „4RxV-Start C (27.11. NY, Diagnose)“. Bericht `docs/START_C_2026-11-30.md`. Tests .NET 898/898, Dashboard 96/96.
- Nächster Schritt: Heavy Absorption (erste Sichtung) mit unabhängiger ATAS-Referenz.

## Datenherkunft inventarisiert, 4RxV-Start A/B/C gemessen, Herkunft im Dashboard (2026-11-30) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Inventar (967 Aufnahmen):** 470 generiert (London 228 / NY 223 Session-Tage), 216 echte Live-Fragmente (nur 20.11. im Sessionfenster, 8,5 + 2,7 min),
  281 unbekannt (272 leer). 20 Aufnahmen mit Drops (alle NY, generiert). Bericht `docs/DATA_ORIGIN_AND_START_2026-11-30.md`.
- **Start 27.11. NY Scale 4:** A (Kaltstart) nie synchron; B (3 Zahlen) Grenzen sofort, Footprint ab nächster Kerze; C (Zwischenstand) sofort alles.
  Übergaberegel: nur Zwischenstand mit eindeutigem `tLast` (402/601); `seq` ist dafür unbrauchbar.
- **Code:** Herkunft je Segment (`DataOrigin`, Inventar + `CaptureOrigin`), Dashboard „Datenherkunft und 4RxV-Synchronität je Session“, Bridge-Drops vor
  Verbindungsaufbau nicht als Lücke. Tests .NET 893/893, Dashboard 96/96.
- **Nächster Schritt:** Start C im C#-Builder (`ResumeInBar`) und vollständige Live-Session London/NY mit Bridge (4RxV-Zwischenstände).

## Datenbereitschaft 17.11. geprüft, Einstiegssperre und 1m/5m-Scale (2026-11-30) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Befund 17.11.:** Recorder-Charts Scale 1 → Preise roh 0,25 (nicht gruppiert); Ticks im ATAS-Replay „CandlesAndGeneratedBestPrices“
  generiert (gleichmäßig 60/N s je Minute). 4RxV London (Scale 2) erst ab 10:14:05.884 belegbar, NY (Scale 4) gar nicht. Bericht:
  `docs/DATA_READINESS_2026-11-17.md`.
- **Code:** `TimeBarBuilder` mit Scale-Raster (Sessionplan `contextChartScales` 1m 4 / 5m 6; Fix: Open einer Zeitkerze war Rohpreis),
  `MultiTimeframeHost` sperrt Einstiege bis 4RxV eingeschwungen + vollständige Kerzen (`SegmentReadiness`, Spur „gesperrt_unbelegt“),
  `POST /api/backtest/mtf/readiness`.
- **Tests:** .NET 890/890.
- **Nächster Schritt:** 4RxV-Kettenzustand zum Sessionbeginn je Tag exportieren (kurzer Replay mit Bridge) und prüfen, ob Replay-Chart-Zustand
  = normaler ATAS-Chart.

## 4RxV-Regel je Scale abgeleitet und im Bot umgesetzt (2026-11-27) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Regel:** Preis = Rohpreis abgerundet auf 0,25 × Scale; R = 4 Stufen; Grenzen Open+R / Open der Vorkerze−R (gespiegelt); Close = Grenze,
  High/Low bis Bruchpreis, Bruchtrade eröffnet neue Kerze. Details und Belege: `docs/ATAS_PARITY.md` (Abschnitt 4RxV).
- **Code:** `RangeXvBarBuilder` (Scale, Gruppierung, Einschwingen `Settled`, `ResumeAfter`), `MultiTimeframeHost` (Ketten je Scale, Sicht je
  Session), Sessionplan `rangeXvScale` (London 2, NewYork 4), `RangeXvParity` + `GET /api/backtest/mtf/parity/range-xv`.
  `VerifiedAgainstAtas = true`; Aufnahmen mit 4RxV laufen wieder, Entscheidungen erst nach Einschwingen ATAS-gleich.
- **Belege:** London-Replay 25.11. (Scale 1/2/4: 2 753/861/263 Bars gleich), Live-NY 27.11. (3 156/910/224) inkl. offener Zwischenstände.
- **Tests:** .NET 888/888. Dashboard unverändert.
- **Offen:** Max/Min-Delta bei Nulldurchgang; Scale-4-Einschwingen bis > 1 h → NY-Aufnahmen mit Vorlauf; ATAS-1m/5m gruppieren ebenfalls
  nach Scale (Bot rechnet 1m/5m roh); Bridge im Workspace teils doppelt angehängt (Workspace am 27.11. 15:15 vom Nutzer gespeichert).
- **Nächster Schritt:** Aufnahmen für NY mit ≥ 2 h Vorlauf; Max/Min-Delta-Regel klären.

## Erster echter ATAS-Replay-Abgleich (2026-11-27) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Installation:** Bridge 4 installiert (SHA-256 `50F99B01…`); ATAS-Indikatoren neu geladen; je genau eine Instanz in MNQ 1m, 5m und 4RXV
  (Workspace nicht gespeichert).
- **Replay:** 22.11. 23:00 bis 23.11. 01:45:39 UTC, pausiert. Mitschnitt `artifacts/atas-capture/20261127-102433`, Bericht
  `artifacts/atas-parity/20261127-102433-105230.json`.
- **Ergebnis:** siehe [ATAS_PARITY.md](ATAS_PARITY.md), Abschnitt „Ergebnis Replay-Abgleich“.
- **Probe-Werkzeug:** `research/atas-replay-probe`, neue Befehle `add-bridge` (je Chart, genau einmal) und `transport`; `setdate` findet den Datumsdialog jetzt global.
- **Tests:** `dotnet test` 884/884, `npm test` 96/96.
- **Offen:**
  - 4RxV-Regel aus den nativen Bars ableiten;
  - Min.Delta-Sonderfall bei 0;
  - Profilquelle (Server);
  - Nachbau von Super Trend und Delta-Punkten;
  - live (echte Ticks) wiederholen.

## ATAS-Parität am Strategieeingang (2026-11-27) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Details:** [ATAS_PARITY.md](ATAS_PARITY.md).
- **Weg A:** Jede Bridge-Zeile wird je Chart in `artifacts/atas-capture/` mitgeschrieben (gitignored).
- **Weg B:** Der Mitschnitt wird als **ein** Marktstrom über `MtfRunService` (Dataset `atas-capture`) mit dem Beobachter `atas-parity-observer` verarbeitet; keine Orders.
- **Prüfung:** Reproduzierbarkeit, Lauf bis T, Kerzen- und Footprint-Vergleich, 4RxV-Barbau, Zeitpunkte T. Die Berichte liegen in `artifacts/atas-parity/`, nicht in „Ergebnisse“.
- **Nachbauten (eigener Code):**
  - Heavy Absorption und HVN (Regeln und Implementierung seit 06.12.2026 im privaten Modul `FOB-private`, Lizenzlage ungeklärt).
  - Kerzen-VWAP und Kerzen-CVD wie ATAS, Vortag, Profil m15/Woche, gelbe Zelle.
  - Am Bar: Max/Min-Delta und Trades je Stufe.
- **UI:** Replay → „ATAS-Abgleich (Diagnose)“.
- **Tests:** `dotnet test` 884/884, `npm test` 96/96, Dashboard-Build ok.
- **Offen:**
  - Referenzmitschnitt: Bridge in 1m, 5m und 4RXV, ATAS-Replay laufen lassen.
  - Nachbau von Super Trend und Delta-Punkten.
  - Prüfen, ob die Lizenz die öffentliche Veröffentlichung der HA- und HVN-Nachbauten erlaubt.

## Bridge 4: nur dokumentierte Wege, bereit für den Replay-Test (2026-11-27) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Bridge 4** (Standard-Build): Kerzen/Footprint (Original), zweite Instanzen (öffentliche Datenreihen), Nachbau (Profil, Vortag).
  - Der Bridge-3-Teil (undokumentiert, private Felder) ist nur mit `build.ps1 -Undocumented` enthalten.
  - Die DLL wurde auf diese Bezeichner geprüft und enthält keinen davon: `ChartCore`, `_bigTrades`, `_c1`.
- **Workspace 06:13 neu ausgewertet:**
  - „Volume Profile & TPO“ ist in allen drei MNQ-Charts als `MarketProfiliesSettings` gespeichert:
    - 4RXV m15 mit Value Area
    - 1m m15, ausgeblendet
    - 5m wöchentlich mit vPOC und VAH/VAL. Daher stammen VAH und vPOC im 5m-Screenshot.
  - Die gelben Footprint-Zellen sind das Max-Level der Cluster-Einstellung (1m/5m nach Volumen, 4RXV nach Trades), nicht Imbalance Ratio.
- **Backend:** eine bestimmte Kerze je Chart zur Marktzeit (`/live/charts/{quelle}/bars/{bar}`); Marker aus öffentlichen Datenreihen.
- **Dashboard:** Je Chart die Liste der aktiven Ausgaben mit Zugriffsart und Bot-Wert, dazu „Bestimmte Kerze prüfen“.
- **Tests:** `dotnet test` 877/877, `npm test` 96/96, Build ok.
- **Offen:** DLL installieren, Bridge in 1m/5m/4RXV, Abnahme im Market Replay (je Ausgabe ATAS-Wert gegen Bot-Wert).

## Gleichzeitig: drei MNQ-Charts + Originalinstanzen (2026-11-27) — Branch `feature/atas-workspace-bridge`, uncommittet

- **Befund:** [ATAS_WORKSPACE_INVENTORY.md](ATAS_WORKSPACE_INVENTORY.md). 30 bekannte MNQ-Instanzen, davon **0 gemessen**.
  - Der Dialog „Hinzugefügt (10)“ gehört zum 4RXV-Chart und enthält dort zusätzlich „Volume Profile & TPO“ (nicht gespeichert).
  - „Volume Profile & TPO“ ist ein Plattform-Modul, kein Indikator-Objekt.
- **Bridge 3:** Inventar und Originalwerte der übrigen Instanzen (nicht dokumentierter Lesezugriff), private Felder für Heavy
  Absorption, HVN und OFK, `tm`, `chartKey`. Gegen ATAS 8.0.15.306 gebaut, **nicht installiert**: Das Kopieren in den
  ATAS-Ordner wurde abgelehnt.
- **Backend:**
  - `ChartSourceRegistry`: mehrere Quellen, eine Marktquelle je Instrument, Schnappschuss zur Marktzeit (`/api/marketdata/live/charts/snapshot`).
  - `AtasLiveListener` nimmt jetzt mehrere Verbindungen an.
- **Dashboard:** Marktdaten → Live → „Charts zur selben Marktzeit“.
- **Tests:** `dotnet test` 874/874, `npm test` 96/96, Build ok; Durchlauf mit drei Testquellen.
- **Offen:** DLL installieren, Bridge in 1m/5m/4RXV, Abnahme im Market Replay, Bedeutung der privaten Felder (HA/HVN) am
  sichtbaren Marker festlegen, Zugriff auf „Volume Profile & TPO“.

## ATAS-Bestandsaufnahme + erster Datenweg VWAP/Delta (2026-11-27) — Branch `feature/atas-workspace-bridge` (auf `integrate/backtesting-three-views`), uncommittet

- **Bestandsaufnahme** (nur lesend): [ATAS_WORKSPACE_INVENTORY.md](ATAS_WORKSPACE_INVENTORY.md).
  - ATAS 8.0.15.306, Workspace „Trading321“, live über Rithmic.
  - MNQZ6: 1m (Footprint), 5m und rangeXV 4.
  - Sessionvorlage Id 7 (Definition unbekannt), UTC+1.
  - Live-Bridge nicht installiert; heute ist nichts numerisch angebunden.
- **Bridge 2:** zweite Instanzen `VWAP#2` und `CVD#2` mit den Workspace-Einstellungen (ATAS rechnet sie selbst),
  `ns`/`hist`/`reset`, Sessionhistorie beim Verbinden. Gegen ATAS gebaut, **nicht in ATAS installiert**.
- **Backend:** `IndicatorTwinCompare`. Es rechnet eigene Werte aus denselben Kerzen ab dem ATAS-Sessionbeginn und meldet die
  erste Abweichung mit seq und Marktzeit. Dazu kommen Abgleichpunkte (`/api/marketdata/live/indicator-checkpoint`, lokal
  `artifacts/live-compare`).
- **Dashboard:** Marktdaten → Live → „Indikatorabgleich ATAS ↔ Dashboard“.
- **Tests:** `dotnet test` 866/866, `npm test` 96/96, Build ok. Durchlauf mit TESTDATEN: Differenz 0 bis zur eingespielten
  Abweichung, die dann als erste Abweichung erscheint.
- **Offen:**
  - echter ATAS-Wertevergleich (dafür muss die Bridge im MNQ-1m-Chart laufen),
  - Definition der Sessionvorlage 7,
  - weitere Charts (5m, 4RXV),
  - mehrere gleichzeitige Bridge-Quellen (das Backend nimmt heute nur eine Quelle an),
  - 4RxV-Referenzexport.

## Integration in die drei Ansichten (2026-11-26) — Branch `integrate/backtesting-three-views` (lokal, nicht gepusht)

**Basis:** `feature/backtesting-cleanup` (`3b9c9493` Cleanup, `3f31888b` Bericht).

**Aufbau des Branches:**
- **Merge #25** (`407abe2b`, Cache-Fix).
- **Merge #24** (`b7ac0741`); das enthält #22 und #23, nichts doppelt übernommen.
- **Eigener Commit:** 4RxV-Sperre.
- Kein Merge in `main`. Offene PRs bleiben offen.

**Navigation:**
- Weiterhin eine Leiste **Backtest | Ergebnisse | Replay**.
- #24s Aufgaben- und Unterreihe sowie die Berichtstabs wurden **nicht** übernommen.

**Funktionen aus #24, eingeordnet:**
- **Backtest:** Strategie „MTF-Funktionstest“ (`data=mtf`), Lauf konfigurieren und starten.
- **Ergebnisse:**
  - MTF-Läufe stehen in der Liste; `mrun` öffnet sie mit Kennzahlen, Datenprüfung, Entscheidungsspur, Journal und
    Beinahe-Einstiegen.
  - Im Bericht sind „Kennzahlen kompakt“ (Profit Factor, Sharpe, Sortino, Calmar, Kurven) und „Ergebnis je Session“ neue
    Abschnitte.
- **Replay:** `mrun` + `trade` öffnet den Trade-Rewind mit Markern zur passenden Zeit.
- **Altlinks:** `?view=mtf…` werden umgeschrieben.

**Aus #23 und #25 erhalten:**
- Herkunftsbanner (#23).
- `DayReplay` und `useTickReplay` für Marktdaten → Aufzeichnung.
- Cache-Fix (#25).

**4RxV:**
- `RangeXvBarBuilder.VerifiedAgainstAtas = false`.
- Die Datenprüfung sperrt Strategien, die `rangeXV` brauchen, auf Aufnahmen und nennt den Grund.
- Synthetischer Funktionstest:
  - Er bleibt lauffähig.
  - Die Bars heißen dort „Range-Modell (vorläufig)“, nicht „4RxV“.
- Im Replay der Aufnahmen bleibt Range gesperrt.
- Benötigter Referenzexport: siehe [MTF_BACKTEST.md](MTF_BACKTEST.md#4rxv).

**Geprüft im Browser** (Produktionsbuild, Chromium):
- **London + New York über den Startknopf.**
  - Isoliertes Backend mit zwei synthetischen Aufnahmen vom 17.11.2026; eigener Datenordner, `artifacts/` im Worktree.
  - Ein Klick ergibt genau einen Lauf mit beiden Sessions: London 3, New York 4 Trades.
  - Übergang: Konto flach, 10.066,16 → 10.066,16; 0 Trades in der Pause.
  - Lauf unter Ergebnisse sichtbar und im Replay geöffnet.
  - Wechsel 1 Min/5 Min bei gleicher Uhr; der gespeicherte Lauf bleibt identisch.
  - Haupt-Ergebnisliste unverändert: 5 Session-Läufe, 23 Berichte.
- **Verlusttrade-Rückweg mit vorhandenem Bericht** (nur lesend):
  - Filter „Nur Verlusttrades“, Replay bei 17:10 vor dem Einstieg.
  - Zurück: gleicher Filter, gleiche Zeile, 0 px Abweichung.
- **MTF-Weg in den drei Ansichten:** auf Aufnahme gesperrt, synthetisch Start → Ergebnis → Replay → zurück.

**Tests auf dem integrierten Stand:**
- `dotnet test` 857/857.
- `npm test` 96/96.
- `npm run build` ok.

**Offen:**
- 4RxV-Referenzexport fehlt.
- Für MTF-Läufe sind keine Robustheitsprüfungen angebunden.
- Pytest des Audit-Skripts (#22) nicht ausgeführt.
- Push, Review und Merge-Reihenfolge brauchen deine Freigabe.

## Bericht bedienbar + 4RxV-Bestandsaufnahme (2026-11-26) — Branch `feature/backtesting-cleanup`, Commit über `3b9c9493` (lokal)

- **Berichtskopf:** Strategie, Instrument, Zeitraum, Sessions; Netto nach Kosten, max. Drawdown, Trades (bei Berichten zusätzlich
  Netto auf Walk-forward-Testdaten). Jeder Wert nennt seine Basis („Entwicklung · ohne Holdout“, „Walk-forward-OOS“, „gesamter Zeitraum“).
  Werte 1:1 aus der gespeicherten Übersicht – keine Kennzahlenberechnung geändert.
- **„Zum Journal“** im Kopf, im Journal **„Nur Verlusttrades (n)“**; „Im Replay“ öffnet kurz vor dem Einstieg (Berichte: 3 Kerzen,
  Session-Läufe: 15 s). Zurück (Knopf oder Browser) stellt Filter, markierte Zeile und Scrollposition wieder her (`lib/reportState.ts`, sessionStorage).
- **„Zum Abschnitt“** (Auswahlliste) ersetzt die Chip-Reihe; Übersicht und große Detailtabellen (06, 07, 08, 09) starten eingeklappt. Keine neue Tab-Reihe.
- **Fix:** Bericht-Replay startete bei langsam ladenden Kerzen bei Kerze 1 statt vor dem Einstieg (`SavedRunChart`).
- **Nachweis:** zwei gespeicherte Berichte vorher (Commit `3b9c9493`) / nachher vollständig ausgelesen: 8.732 bzw. 1.527 Zahlen, keine fehlt;
  Journal-Start lag 10.788 px tief, „Zum Journal“ jetzt im ersten Bildschirm. Klickweg im Browser geprüft (Abweichung beim Zurück 0 px).
- **Startknopf:** synthetischer Lauf (DeltaFlow, „SYNTHETISCH: MNQ-Ticks, 1 Handelstag“) gegen ein isoliertes Zweit-Backend (:5035, eigener
  artifacts-Ordner, leere Aufnahme-Ordner) – Lauf startet, landet im Bericht; Haupt-Berichtsliste unverändert (23).
- **4RxV:** Die Aufnahmen enthalten **keine** rangeXV-Bars. `bars.ndjson` = abgeschlossene 5-Minuten-Kerzen (Abstand immer 300 s, je Bar
  genau ein Eintrag, `cbAtFlush = bar + 2`); meta.json hat kein Chart-/Period-Feld (Recorder `proto-2c-sharedroot`). Range bleibt gesperrt.
  Nötig: eine kurze lesende Aufnahme bzw. ein CSV-Export des 4RxV-Charts für 17.11. London ab 08:00 UTC (≥ 200 Bars).
- **PRs:** #25 und #22/#23 lassen sich mit dem Cleanup kombinieren (Probe-Branch lokal `probe/kombi-pr22-23-25-cleanup`; `DayReplay` bleibt
  dort für Marktdaten → Aufzeichnung): `dotnet test` 846/846, `npm test` 89/89. #24 kollidiert in `Backtesting.tsx` (zweite Aufgaben-/Unterreihe)
  und `ReportView.tsx` (Berichts-Tabs) – vor dem Merge auf die drei Ansichten bringen, MTF-Funktionen (Lauf, Trade-Rewind) dabei erhalten.
- **Tests:** `npm test` 88/88, `npm run build` ok; `dotnet test` (Cleanup-Commit) 832/832.

## Backtesting aufgeräumt (2026-11-26) — Branch `feature/backtesting-cleanup` (von `main` b8890bc2), lokaler Commit, nicht gepusht

Backtesting hat genau drei Hauptansichten: **Backtest | Ergebnisse | Replay** (eine Tab-Leiste, kein zweiter Reiter-Satz).

- **Backtest:** Strategie, Daten, Zeitraum. Der London+New-York-Lauf ist als Datenquelle „ATAS-Aufnahmen · London + New York“
  wählbar (nur bei DeltaFlow; bestehende Engine `/api/backtest/sessions/run`), dann nur seine Einstellungen. Eine Aktion: „Backtest starten“.
- **Ergebnisse:** eine Liste für Berichte und Session-Läufe (Datum, Strategie, Instrument, Sessions, Netto, Status). Klick → Bericht
  mit Kennzahlen und Journal (alle 12 Abschnitte unverändert). Zwei fertige Berichte ankreuzen → „Vergleichen“. Expertenansicht (Holdout,
  klassische Läufe) unter Ergebnisse.
- **Replay:** Datum, Session **London | New York | Beide**, Chart **1 Min | 5 Min | Range**. Player unverändert `useSessionsReplay`;
  1 Min ist eine zweite Engine auf demselben Tick-Speicher (`followPosition`). **Range gesperrt:** die ATAS-Regel „rangeXV Period 4“ ist
  nicht belegt.
- **Trade nachvollziehen:** Journal → „Im Replay“ öffnet 15 s vor dem Einstieg (Session-Läufe, Tick für Tick) bzw. 3 Kerzen vor der
  Einstiegskerze (Berichte, nur deren eigene Auflösung). „Zurück zum Bericht“ markiert dieselbe Journalzeile.
- **Entfernt (UI):** Chart & Replay mit Orderflow-Lauf-Dateien und Schnelltest, `DayReplay`, `useTickReplay`, `pages/Backtest.tsx`,
  `ResearchWorkspace`, `TickReplayPanel` und deren nur dort genutzte Bausteine. Bibliotheken (`lib/workspace`, `tradeReplay`, `chartReplay`) und
  alle gespeicherten Läufe/Daten bleiben. Alte Links werden in `lib/backtestingNav.ts` umgeschrieben.
- **Backend:** `SessionRunIndexEntry` + `Symbol`, `Sessions` (nur lesend).
- **Geprüft:**
  - Tests: `dotnet test` 832/832, `npm test` 86/86, `npm run build` ok.
  - Browser-Abnahme A–D am laufenden Dashboard (17.11.): Chartwechsel bei gleichem Tick, Volumen und Delta gleich; Übergang
    London → New York; Trade #6 Einstieg/Ausstieg; Offline- und Kein-Tag-Meldung.
  - Screenshots lokal unter `artifacts/ui-review/2026-11-26/` (nicht im Repo).
- **Offen:** 4RxV-Regel (ATAS-Einstellung bzw. Referenzbars nötig); Konflikt mit PR #24 (Backtesting-Tab) beim späteren Zusammenführen.
- **Nächster Schritt:** Review und Commit-Freigabe; danach PR #24 auf die neue Struktur bringen.

## Multi-Timeframe-Backtest + Trade-Rewind + Backtesting-Tab (2026-11-26) — Branch `feature/mtf-replay-backtest` (auf PR #23)

- **Strategie-Sichten:** Die Strategie sieht 5m, 1m und rangeXV (vorläufig, Period 4) gleichzeitig aus einer Ereignisfolge
  (`Application/MarketState`). Das läuft über die bestehende Engine; die Entscheidungsspur wird beim Entscheiden gespeichert.
- **Rewind:** Er wiederholt deterministisch ab Sessionbeginn. Details: [MTF_BACKTEST.md](MTF_BACKTEST.md).
- **Backtesting-Tab:**
  - drei Aufgaben (Lauf starten / Ergebnis ansehen / Trade nachspielen),
  - Bericht mit Kernkennzahlen und drei Ansichten plus „Alle Abschnitte“,
  - Inventar in [BACKTEST_REPORT_INVENTORY.md](BACKTEST_REPORT_INVENTORY.md).
- **Vorher/Nachher-Abgleich:** OHLC-, Tick- und London+NY-Bericht zeigen dieselben Werte.
- **Offen:**
  - Die rangeXV-Gleichheit mit ATAS ist unbestätigt.
  - Für MTF-Läufe sind keine Robustheitsprüfungen angebunden.

## Marktdaten Live | Aufzeichnung + ATAS-Live-Bridge (2026-11-25) — Branch `feature/marktdaten-atas-live` (auf `feature/data-quality-audit`)

- **Startseite** `/` = Marktdaten (Live | Aufzeichnung), ohne Orders, Strategie oder Training.
  - Der Paper-Desk liegt unter `/desk`, Rithmic unter `/market`.
  - Bestehende Direktlinks funktionieren weiter. Details: [MARKTDATEN.md](MARKTDATEN.md).
- **Live:** ATAS-Indikator `research/atas-live-bridge` (nur lesend, TCP 127.0.0.1:5036) → `Services/Live/AtasLiveFeed` →
  `/api/marketdata/live/state`.
  - Herkunft und Wertzustände je Wert.
  - Buch wird bei Trennung verworfen; Neuaufbau aus Snapshot.
  - Zähler für empfangen, verarbeitet und verworfen.
  - Vergleich ATAS-Chartkerze ↔ Dashboard.
- **Aufzeichnung:** `DayReplay` ohne Lauf, mit Herkunftsbanner aus dem Audit („ATAS-Minutenhistorie · Tickfolge im Replay
  generiert“). Ereignisse werden nicht als Börsentrades beschriftet.
- **Offen:** Die Bridge-DLL ist gebaut, aber nicht in ATAS installiert; die Live-Abnahme mit echtem MNQ-Feed fehlt.

## Datenqualität / Herkunft der Aufnahmen (2026-11-25) — Branch `feature/data-quality-audit`

- **Werkzeug:** `research/data-bridge/atas_data_audit.py` (nur lesend; Tests synthetisch).
  - Erzeugt lokal eine Tabelle je Handelstag × Session × Aufnahme.
  - Bewertet die Stufen A (Trades/Delta/VWAP), B (+Tape), C (+historisches BBO) und D (+historisches DOM).
  - Details: `research/data-bridge/README.md`.
- **Befund zur Herkunft:**
  - Die Collector-Läufe nutzen den ATAS-Replay-Typ `CandlesAndGeneratedBestPrices`. ATAS lädt dabei nur 1-Minuten-Kerzen.
  - Die Tick-Zeitstempel liegen je Minute exakt gleichverteilt (60 s / n). Ablauf, Zeit und Einzelgröße innerhalb der
    Minute sind also generiert.
  - BBO und DOM sind generiert; das DOM hat nur 1 Level je Seite.
  - Damit sind nur Minutenaggregate belastbar. Strategien auf N-Tick-Bars (z. B. DeltaFlow mit 500 Ticks) testen einen
    generierten Ablauf und sind kein Edge-Nachweis.
- **Ergebnisse:** Zahlen und Tabelle liegen nur lokal unter `artifacts/data-audit/` (gitignored).

## London + New York (2026-11-25) — PR #21 (Draft), Branch `feature/london-newyork-combined` (von `main` 666783d6)

Gemeinsamer Modus für Backtesting und Chart & Replay: ein Start, eine Strategieinstanz, ein Konto. Der Lauf geht über die bestehende
Tick-Engine durch London und New York und dann durch den Datumsbereich. Die Pause wird ohne Wartezeit übersprungen.
Details, Regeln und Grenzen: [LONDON_NEW_YORK.md](LONDON_NEW_YORK.md).

- **Neu:**
  - `Application/Sessions/TradingSessionSchedule.cs`: Sommerzeit-Plan und `StateAt` für Paper später.
  - `Application/Sessions/SessionGateStrategy.cs`: Reset, Close-Out, Sessiongrenzen-Guard `BeforeTick`.
  - `DevDashboard/Services/Sessions/SessionPlanService.cs` und `SessionRunService.cs`.
  - `config/sessions/london-newyork.example.json`.
  - Frontend `SessionsBacktest.tsx`, `SessionsReplay.tsx`, `useSessionsReplay.ts`, `lib/sessionReplay.ts`, `lib/sessionsApi.ts`.
  - Tests: `tests/.../Sessions/*` (16) und `dashboard/tests/sessionReplay.test.mjs` (6).
- **Geändert:**
  - Importer akzeptiert London.
  - `TickReplayService`: mehrere Datenordner, Sessions laut Plan, Kontrakt im Cache-Kopf `TRPL-3`. Alte Caches werden einmalig neu aufgebaut.
  - Bar-Aggregator `ISessionAware`.
  - DayReplay mit Sessionwahl und Zeitzone je Session.
- **Echte Abnahme:**
  - 17.11. (1,88 Mio. Ticks): Sprung 10:59:59.612 → 14:30:00.000 (3 h 30 min), Konto 9.878,86 vor = nach, 0 Trades im Sprung.
  - 17.–18.11. am Stück: 3 Übergänge ohne PnL.
  - Tageslimit 100 USD: London erreicht es um 09:47 → New York 0 Trades.
- **Sessiongrenze (Korrektur):**
  - Offene Position oder Order ohne ausführbaren Tick vor Sessionende → der Lauf stoppt als „unvollständig – Position vor
    Sessionende nicht glattstellbar“, und zwar VOR dem ersten Tick der nächsten Session.
  - Engine: optionaler `TickGuard`, Status `Stopped`.
  - Kein Fill nach der Pause. Der Bericht trennt letzten Preis, offene Bewertung und realisiertes Ergebnis.
  - Regressionstest: Ein anderer erster NY-Preis ändert das London-Ergebnis nicht.
- **Journal:**
  - Signal-, Order- und Fill-IDs, Ein-/Ausstiegsgründe, ID-Prüfung.
  - „Kontraktidentität ungeprüft“ bei „unknown“.
- **Nachrechnung 17.11.:** Das unabhängige Skript aus den Original-Ticks bestätigt alle 667 Trades ohne Abweichung und das
  Endkonto 1.325,74 (siehe LONDON_NEW_YORK.md).

## Mehrstrategie-Vergleich + Holdout-Härtung (2026-09-30) — uncommittet, Branch `feature/unified-research`, wartet auf Commit-Freigabe

Aufbauend auf dem Unified-Research-Umbau; **kein Commit/Push/Merge**, Rithmic deaktiviert.

- **Referenzstrategie (neu):** `DonchianBreakoutStrategy` (deterministischer OHLC-Kanalausbruch, Param `Channel`), registriert als `donchian`, klar als Referenz gekennzeichnet — keine Edge-Behauptung.
- **Gepaarter Vergleich:** `PairedBootstrap` (TradingBot.Quant) — ein Index-/Blockpfad je Replikation auf alle Reihen; pro Reihe Verteilungen + gepaarte Differenzen; ordnungsinvariant (Paare nach Name kanonisiert), seed-reproduzierbar. `ResearchComparisonBuilder` rekonstruiert OOS-Reihen aus `WalkForward.OosT/OosStartT/OosEquity`, richtet **intervallgleich** aus (gleicher Start UND gleiches Ende; kein stiller Null-Fill) und ruft den gepaarten Bootstrap.
- **Mehrfamilien-Kampagne:** `ResearchOrchestrator.StartCampaignAsync/GetCampaignAsync/ListCampaignsAsync` — je Familie eigene eindeutige Kampagne (kein geteiltes Budget), Gruppen-Mehrfachstartschutz über `GroupKey`; Endpunkte unter `/api/quant/research/campaign`.
- **Holdout-Härtung (Befund A / Gruppen):**
  - **Gruppensperre** (`ResearchGroupStore`, atomar): der EINE finale Holdout einer Vergleichsgruppe bindet genau eine Familie + Kandidat; keine zweite (auch parallele) Auswertung, kein Kandidatenwechsel; überlebt Neustart. Endpunkt `POST /api/quant/research/campaign/{groupId}/holdout/evaluate`.
  - **Kein Umgehen:** der rohe `/campaigns/{id}/holdout/evaluate`-Endpunkt lehnt gruppengebundene Kampagnen mit `GROUP_GOVERNED` ab.
  - **Gruppenübergreifende Wiederverwendung (neu):** `QuantApiService.EvaluateHoldoutAsync` prüft vor der finalen Reservierung — unter prozessweiter Sperre (`_holdoutReserveGate`, atomar gegen parallele Starts) — ob **derselbe Datenbestand** (SHA-256-Fingerabdruck der Kerzen+Symbol+TF+Quelle) mit **überlappendem Holdout-Zeitfenster** in einer ANDEREN Kampagne bereits reserviert/ausgewertet ist; wenn ja → `HOLDOUT_REUSE`. **Identität = Fingerabdruck + Zeitfenster, NICHT Pfad/Gruppen-Id** → neue IDs umgehen die Prüfung nicht. Gespeicherte Ergebnisse bleiben lesbar.
  - **Abgedeckter Schutzbereich (bewusst begrenzt):** nur im DIESEM persistenten Register bekannte Reservierungen/Auswertungen; keine Aussage über unbekannte externe Experimente, keine Erkennung reiner „Offenlegung" außerhalb einer gespeicherten Holdout-Reservierung/-Auswertung; ohne Fingerabdruck wird nicht geblockt.
- **Kleine Stichprobe:** Vergleich weist echte gemeinsame Periodenzahl, Zeitraum, Frequenz, Blocklänge und Simulationszahl direkt aus; unter der Konvention `MinComparisonObservations` (Default 20, konfigurierbar) → `Sufficient=false`, **kein Sieger / keine Erfolgswahrscheinlichkeit**, „Links > Rechts" als n. b. markiert. Trennung technische Berechenbarkeit vs. fachliche Belastbarkeit.
- **Interval-Anker:** `WalkForwardRunner` führt `OutOfSampleStartTimes` (Startanker je OOS-Punkt: Fold-Start bzw. vorheriges Ende), gemappt nach `QuantWalkForwardResponse.OosStartT`.
- **Teststand:** **.NET 682/682 grün** (u. a. `PairedBootstrapTests`, `ResearchComparisonBuilderTests`, Gruppensperre + zwei Wiederverwendungs-Integrationstests über den echten Service-Pfad: parallel → genau eine Auswertung/gesperrt nach Neustart; neue Gruppe auf demselben Holdout → `HOLDOUT_REUSE`). Frontend `tsc + vite build` grün; Browser-Abnahme 1440×720+ (Vergleichstabelle, gemeinsame OOS-Equity, gepaarte Differenzen, Stichproben-Banner, Gruppen-Governance-Guard). **Kein echter Holdout verbraucht.**
- **Neue Dateien:** `Application/Strategies/DonchianBreakoutStrategy.cs`, `Quant/MonteCarlo/PairedBootstrap.cs`, `Services/Quant/ResearchComparisonBuilder.cs`, `Services/Quant/ResearchGroupStore.cs`, Tests `PairedBootstrapTests.cs`, `DonchianBreakoutStrategyTests.cs`, `ResearchComparisonBuilderTests.cs`. **Geändert:** `WalkForwardRunner.cs`, `QuantApiModels.cs`, `QuantApiService.cs`, `ResearchModels.cs`, `ResearchOrchestrator.cs`, `BacktestApiService.cs`, `Program.cs`, `SierraOrderFlowBarBuilderTests.cs`, `ResearchOrchestratorTests.cs`, `dashboard/src/lib/quantApi.ts`, `dashboard/src/pages/Research.tsx`.

## Unified-Research-Umbau (2026-09-29) — uncommittet, Branch `feature/unified-research`

**Ziel:** Die Research-Oberfläche zu EINER zentralen, automatisch arbeitenden Seite umgebaut (keine Methoden-Tabs mehr): einmal konfigurieren → „Research starten" → alle passenden Prüfungen laufen automatisch und erscheinen untereinander/nebeneinander.

- **Branch:** `feature/unified-research` von `origin/main` (`5b24c4af`). **Kein Commit/Push/Merge** (auf Nutzerfreigabe wartend). PR #7 ist bereits in `main` gemergt; dieser Ausbau baut darauf auf.
- **Backend-Ablaufsteuerung (neu):** `ResearchOrchestrator` + `ResearchRunStore` (persistiert unter `artifacts/quant/registry/research/<id>.json`, gitignoriert). Ein Lauf = eindeutige Run-Id + eingefrorene Konfiguration; Schrittkette Daten/Backtest/Benchmark → Walk-forward → Robustheit → Monte Carlo → Overfitting → Holdout-Vorbereitung, jeder Schritt mit dauerhaftem Status (Pending/Running/Completed/NotComputable/Failed/Cancelled/Skipped). Endpunkte: `POST /api/quant/research/start`, `GET /api/quant/research/{id}`, `GET /api/quant/research?campaignId=`, `POST /api/quant/research/{id}/cancel`.
- **Walk-forward läuft genau einmal je Lauf:** `OverfittingAsync` wurde in `ComputeOverfittingFromWalkForwardAsync(wf, …)` aufgeteilt; der Orchestrator reicht das vorhandene WF-Ergebnis hinein → **keine doppelten Trials, kein doppeltes Budget** (per Test belegt: Trials == Kandidaten).
- **Monte-Carlo-Pfade:** `MonteCarloEngine` zeichnet jetzt (bei `RecordedPaths>0`) Band (P5/Median/P95 aus ALLEN Läufen) + eine begrenzte Auswahl echter Kapitalpfade auf; neues animiertes Fächerchart im Frontend (Play/Pause/„Vollständig anzeigen", Darstellungsgrenze gekennzeichnet, Band als simulierter Bereich beschriftet).
- **Holdout:** wird vom Lauf nur VORBEREITET (Kandidat + Auswahlgrund + reservierter Zeitraum), **nie automatisch verbraucht**. Auswertung erst nach ausdrücklicher Bestätigung über den bestehenden geschützten Pfad (`/holdout/evaluate`, Confirm-Pflicht). Effektive SL/TP werden eingefroren.
- **Neustart-Ehrlichkeit:** ein als „Running" gespeicherter Lauf, den der aktuelle Prozess nicht kennt, wird beim Laden als unterbrochen (Cancelled) dargestellt — kein heimliches Wiederholen.
- **Geänderte/neue Dateien:** Backend — `MonteCarlo/MonteCarloEngine.cs`, `Services/Quant/QuantApiService.cs`, `QuantApiModels.cs`, `ResearchModels.cs` (neu), `ResearchRunStore.cs` (neu), `ResearchOrchestrator.cs` (neu), `Program.cs`. Frontend — `dashboard/src/lib/quantApi.ts`, `dashboard/src/pages/Research.tsx` (neu geschrieben). Tests — `tests/…/DevDashboard/ResearchOrchestratorTests.cs` (neu, 7 Tests).
- **Teststand:** **.NET 659/659** grün (zweimal, deterministisch; Orchestrator-Tests serialisiert), `dotnet build` 0 Fehler. **Frontend 14/14** (`node --test`), `tsc + vite build` erfolgreich.
- **Browser-Abnahme:** Demo-Kampagne `demo-abnahme-*` mit Sierra-Daten über die neue Seite: alle Blöcke auf EINER Seite (Übersicht, Backtest-Kerzen mit Trade-Navigation, Walk-forward, Robustheit, Monte-Carlo-Fächer, Overfitting, Benchmark „nicht berechenbar" sichtbar übersprungen, Register), Holdout-Bestätigungs-Gating → Ergebnis (Completed, Netto −29,84), 0 Konsolenfehler. **Kein echter Forschungs-Holdout verbraucht.**
- **Grenzen:** Sierra-Datensatz kurz (~882 5-Min-Bars) → kleine WF-Fenster nötig; PBO/DSR mit wenigen Kandidaten teils nicht/kaum belastbar (wird ausgewiesen). MC-Fächer zeigt max. 60 Pfade (Kennzahlen/Band aus allen). Ein Prozessausfall mitten im Lauf hinterlässt einen als unterbrochen markierten Lauf (bewusst kein Auto-Resume).

## Projektstand

- **Repository:** https://github.com/ReisMitEnte20/FuturesOrderflowBot.git · lokal `A:\Projects\FuturesOrderflowBot`
- **Branch:** `integrate/dashboard-backtest`, HEAD `c026d0aa`, gepusht (**kein Merge nach `main`** ohne Nutzerfreigabe)
- **`main`:** remote **`6c9cc5f1`** — **PR #6 wurde gemergt**, die OHLC-Engine und das chartzentrierte React-Dashboard sind damit in `main`. Lokales `main` (`a18599f7`) ist **veraltet** und sollte vor weiterer Arbeit aktualisiert werden.
- **Offener PR:** **#7** https://github.com/ReisMitEnte20/FuturesOrderflowBot/pull/7 (Quant-Research-Plattform, kein Draft, base `main`, MERGEABLE/CLEAN, keine CI-Checks — das Repo hat keine `.github/workflows`)
- **Commits des Quant-Ausbaus (2026-09-27, gepusht):**
  - `606bc938` feat(quant): Quant-Research-Bibliothek (neues Projekt `TradingBot.Quant`)
  - `9558adc5` test(quant): unabhängige Referenzwerte, Nullfälle und Randfälle
  - `ad70f39d` feat(devdashboard): Quant-API mit Fortschritt, Abbruch, Laufzeitgrenze
  - `e7035e97` feat(dashboard): Research-Bereich `/research`
  - `c026d0aa` docs(quant): Methoden, Konventionen, Grenzen und Handoff
- **Frühere Commits auf dem Branch (inzwischen über PR #6 in `main`):**
  - `4f3c059f` feat(dashboard): chartzentrierte Backtest-Seite mit Bar-Replay und Trade-Navigation
  - `03ac0461` feat(devdashboard): OHLC-Kerzen ohne Strategielauf laden (`/api/backtest/candles`)
  - `a8f053e2` feat(backtesting): SL/TP je Trade und Mark-to-Market je Bar
  - `a10581b5` docs(claude): Arbeitsablauf pro Prompt (Hindsight + CodeMunch)
  - `00a85e1d` / `de2d8fee` / `f938cc6c` OHLC-Engine, Backend-API, erste React-Backtest-Seite · `559f48cb` Merge `origin/dashboard` (Kollege)
  - `54adb9e1` docs(handoff): Übergabe React-Dashboard
  - `c32ab819` feat(backtesting): Gap-Stop-Slippage (Long Open−Slip, Short Open+Slip; TP/Limit unverändert) + unabhängige Referenztests `OhlcEngineReferenceCasesTests.cs`
  - `32e56457` docs(handoff): diese Datei (fachliche OHLC-Prüfrunde)

## Review-Fix-Runde PR #7 (2026-09-28) — uncommittet, wartet auf Freigabe

Sieben Code-Review-Befunde zu PR #7 (Basis `7ca36f58`) geprüft. **Alle sieben bestätigt und behoben.**
Kein Commit/Push/Merge in dieser Runde. Build grün, **.NET 599/599** (vorher 581; +18 Regressionstests),
Frontend **10/10**, `tsc`/Produktionsbuild sauber. Backend+React gestartet, Research und
Backtest/Trade-Navigation im Browser geprüft (0 Konsolenfehler); Pipeline zusätzlich per API end-to-end
belegt.

1. **Erste Periodenrendite** (`ReturnSeriesBuilder`): Nach Aggregation ging die Bewegung vom Startkapital
   zum ersten Periodenschluss verloren. Neu: expliziter **zeitbasierter** Startanker (`QuantEquityCurve.StartTime`
   aus den Engine-Metadaten) — **nicht** über Kapitalgleichheit (derselbe Wert kann nach Trades erneut auftreten).
   Erste Teilperiode wird ausgewiesen (`FirstPeriodFromStartCapital` + Hinweis). Sichtbar: Analyze zeigt nun
   **5 statt 4** Renditeperioden. Tests: `First_aggregated_period_is_measured_from_the_start_capital`,
   `First_period_is_not_dropped_just_because_it_ends_at_the_start_capital` (Round-Turn endet bei Startkapital →
   Rendite 0 bleibt erhalten), `Bar_frequency_keeps_the_first_bar_as_baseline`, `Daily_aggregation_via_builder_...`.
2. **Versuchsbudget & unveränderliche Historie** (`QuantApiService`, `JsonExperimentStore`): Kampagne wird gegen
   gesperrte Angaben geprüft (`CAMPAIGN_LOCKED_MISMATCH`); Versuche werden **vor** der Ausführung **atomar**
   reserviert (`ReserveTrialsAsync`, Budget alles-oder-nichts, parallel-sicher); eindeutige Run-Id ⇒ abgeschlossene
   Ergebnisse werden nicht überschrieben; Abbruch/Failed dauerhaft erfasst; Registerfehler sichtbar gemeldet.
   Per API belegt: Re-Run ⇒ 8 Versuche, zwei Run-Ids; Auswahlkriterium-Änderung ⇒ Ablehnung.
3. **Warmup ohne Wirkung** (`WarmupGuardStrategy`, neu): Dekorator reicht jede Kerze an die Strategie weiter
   (Indikator-Anlauf mit verfügbaren Daten), sperrt aber die **Ausführung** während des Warmups. Nachweis mit
   früh signalisierender Teststrategie (Engine: Entry Bar 1 ohne Warmup → Bar 4 mit Warmup 3).
4. **Doppelte OOS-Perioden** (`WalkForwardPlanner`): Bei `StepBars < TestBars` überlappen Testfenster; die
   Aufteilung wird jetzt nachvollziehbar **abgelehnt** (kein Doppelzählen, keine rückwärts laufenden Zeitstempel).
5. **Teilkerzen-Flags auf Teilausschnitten** (`BacktestApiService.RunEngine`): Leading/Trailing-Flags werden nur
   noch übernommen, wenn der Ausschnitt am echten Datenanfang/-ende anliegt; innenliegende Fenster behalten ihre
   vollständigen Randkerzen. Tests am `Data.EvaluatedBars`/`*PartialExcluded`.
6. **PBO-Zeitausrichtung & DSR-Grundlage** (`CandidateMatrixAligner`, neu; `QuantApiService`): Matrix wird je Fold
   **zeitstempelbasiert** (Schnittmenge) statt positional gekürzt; vorzeitige Abbrüche fallen sichtbar weg. DSR
   nutzt die **volle Kampagnenhistorie** aus dem Register; effektive Versuchszahl wird nur reduziert, wenn die
   Korrelationsbasis vollständig vorliegt, sonst konservativ. Per API belegt: „DSR-Versuchsgrundlage: 4 von 4 …
   der Kampagne …".
7. **Holdout-Schutz** (`JsonExperimentStore`, Endpoint `POST /api/quant/campaigns/{id}/holdout/consume`):
   Prüfen+Reservieren atomar unter einer Sperre (TOCTOU behoben, auch in `AddTrialAsync`); Verbrauch ist
   **einmalig** und an Kandidat/Konfiguration **gebunden**; kein „Nachsehen ohne Verbrauch". **Ehrliche Grenze:**
   der technische Schutz besteht aus reserviertem Holdout-Zeitraum + Leakage-Guard + einmaligem Verbrauch-Flag —
   keine umfassende organisatorische Garantie. Per API belegt: zweiter Verbrauch ⇒ `HOLDOUT_CONSUMED`.

Offene Punkte dieser Runde: Freigabe für Commit/Push von PR #7 steht aus; lokales `main` (`a18599f7`) weiter
veraltet ggü. `origin/main` (`6c9cc5f1`); Hindsight-Sync des Fix-Stands ausstehend (siehe unten).

## Nachprüfungsrunde PR #7 (2026-09-28, Team-Workspace-Übernahme) — uncommittet, wartet auf Freigabe

Übernahme vom bisherigen privaten Claude in den Team-Workspace. Repo, Branch `integrate/dashboard-backtest`,
HEAD `7ca36f58` und der uncommittete Working Tree (15 geändert + 4 neu) wurden gegen Git, Code und Tests
abgeglichen — deckungsgleich mit dem oben gemeldeten Fix-Stand. Kein Commit/Push/Merge. Drei offene
Nachprüfpunkte (A/B/C) bearbeitet:

**A. PBO — bei vorzeitigem Abbruch NICHT stillschweigend verkürzen (Code geändert):**
Bestätigt, dass die Zeitstempel-Schnittmenge des `CandidateMatrixAligner` bei einem vorzeitig abbrechenden
Kandidaten (Kapital ≤ 0 ⇒ `ReturnSeriesBuilder.ToReturnSeries` bricht die Reihe ab) die betroffenen Perioden
aus ALLEN Reihen entfernt. Der vorherige Stand berechnete PBO danach dennoch auf der gekürzten Basis (nur ein
Hinweis). **Neu:** `CandidateMatrixAligner.AlignByCommonTimestamps` liefert zusätzlich die Zahl verworfener
Perioden; neue Politik `CandidateMatrixAligner.PboBlockedReason(droppedPeriods, candidateErrors)`;
`QuantApiService.RebuildCandidateMatrixAsync` erfasst je Kandidat/Fold Abbrüche (Kapital ≤ 0) UND Fehler
(try/catch), `OverfittingAsync` meldet PBO dann **nachvollziehbar als nicht berechenbar** (`PboUnavailableReason`)
statt auf verkürzter Basis zu rechnen. PSR/DSR-Verhalten unverändert. Regressionstests in
`QuantValidationTests.cs`: `..._reports_dropped_periods...` (dropped=1) sowie drei `Pbo_is_(computable|blocked)_...`.

**B. Holdout — Reservierung vs. echte Auswertung (verifiziert; Grenze bleibt offen):**
`ConsumeHoldoutAsync` (Store + Service) prüft und reserviert atomar unter einer Sperre, ist einmalig und
parallel-sicher — getestet (`Parallel_holdout_consumption_succeeds_exactly_once` ⇒ genau 1 Erfolg;
`Holdout_consumption_is_one_shot_and_bound_to_a_reference`; Leakage-Guard). **Ehrliche, weiterhin OFFENE
Grenze:** Der Endpoint `POST /api/quant/campaigns/{id}/holdout/consume` setzt nur das gebundene
Reservierungs-Flag; es gibt **keine an diese Reservierung gebundene finale Holdout-Metrikberechnung**. „Zwingend
durch die Reservierung laufende Auswertung" ist damit technisch nicht gegeben, weil es (bewusst, kein neues
Feature ohne Auftrag) keinen Berechnungspfad gibt. Kein umfassender Schutz behauptet.

**C. Research-UI-Rücksprung — nicht reproduzierbar:**
Code geprüft (`Research.tsx`, `router.tsx`, `Layout.tsx`): Tab ist lokaler `useState`, keine `<form>`, kein
`navigate`/`window.location` bei Interaktion. Browser-Abnahme am laufenden Dev-Server (Prod-Build zusätzlich
grün): Direktnavigation `/research`, Tabwechsel (u. a. Overfitting hin/zurück), Job-Start bis Ergebnis
(**PBO 41,4 %**, 9 Kandidaten, 70/70 Kombinationen), Weg-/Rücknavigation `/backtest`↔`/research` — alles stabil,
kein Rücksprung, kein Tab-Reset, **0 Konsolenfehler**. Der frühere Effekt war vermutlich ein transientes
Vite-HMR-Artefakt (Windows) einer langlaufenden Dev-Session. Kein Codeänderungsbedarf.

Teststand dieser Runde: `dotnet build TradingBot.sln` grün; **.NET 602/602** (vorher 599; +3 PBO-Regressionstests);
Frontend **10/10** (`node --test`); `tsc -b && vite build` erfolgreich. Backend `:5034` und React `:5899` frisch
gestartet und geprüft. Working Tree unverändert im Dateiumfang (nur Inhalte in bereits geänderten/neuen Dateien:
`CandidateMatrixAligner.cs`, `QuantApiService.cs`, `QuantValidationTests.cs`).

## Finaler Holdout-Auswertungspfad implementiert (2026-09-29) — uncommittet, wartet auf Freigabe

Der zuvor als OFFEN gekennzeichnete finale Holdout-Auswertungspfad ist jetzt umgesetzt (Scope streng auf
diesen Pfad begrenzt, keine neuen Quant-Verfahren). **Kein Commit/Push/Merge** (Freigabe steht aus).

- **Dauerhafter Zustand + Zustandsmaschine:** neues Modell `HoldoutEvaluationRecord` (Registry) mit
  `HoldoutEvaluationStatus` Reserved→Running→Completed/Failed/Cancelled, eingefrorener Konfiguration
  (`HoldoutFrozenConfig`: Kampagne, Kandidat/Trial-Referenz, Strategie+Parameter, Instrument/Timeframe/
  Kapital/Menge/SL/TP, Kostenschnappschuss, Datenfingerabdruck, exakte Holdout-Grenzen, Warmup,
  Codeversion), Kennzahlen, Equity, Drawdown, Trade-Journal, Hinweise, Fehler-/Abbruchgrund.
- **Store (`IExperimentStore`/`JsonExperimentStore`):** `ReserveHoldoutEvaluationAsync` (atomar unter einer
  Sperre: prüft „nicht verbraucht", setzt den Verbrauch-Flag der Kampagne gebunden an die eingefrorene
  Konfiguration UND schreibt den Reserved-Satz), `GetHoldoutEvaluationAsync`, `UpdateHoldoutEvaluationAsync`
  (setzt den Verbrauch nie zurück). Persistiert unter `artifacts/quant/holdout/<campaignId>.json`
  (gitignoriert) → **neustartsicher**. Der frühere `store.ConsumeHoldoutAsync` bleibt inkl. seiner Tests.
- **Service (`QuantApiService`):** `EvaluateHoldoutAsync` friert die Konfiguration ein, validiert VOR der
  Reservierung (Confirm, Kandidat vorhanden, Strategie/Parameter vollständig, Datenfingerabdruck == gesperrter
  Kampagnen-Datenbezug, Holdout-Fenster in den Daten lokalisierbar, Kandidat gehört zur Kampagne), reserviert
  atomar und startet den Lauf als `QuantJobManager`-Job (Fortschritt/Abbruch/Laufzeitgrenze). Wiederholter/
  paralleler Request ⇒ vorhandener Zustand, KEIN neuer Lauf. `RunHoldoutEvaluationAsync` bewertet
  ausschließlich den Holdout-Zeitraum, nutzt Warmup nur aus früheren Daten (WarmupGuard blockt Trades im
  Warmup, keine Warmup-Perioden in den Kennzahlen), speichert Ergebnis dauerhaft; Fehler/Abbruch ⇒
  Failed/Cancelled, **keine automatische Freigabe**. `GetHoldoutAsync` liefert Available/Reserved/Running/
  Completed/Failed/Cancelled/ConsumedNoResult/NoHoldout (Alt-Verbrauch ohne Ergebnis wird ausdrücklich
  angezeigt, nicht zurückgesetzt).
- **Endpunkte:** `GET /api/quant/campaigns/{id}/holdout`, `POST …/holdout/evaluate`. Der frühere reine
  `POST …/holdout/consume` ist **deaktiviert** (`HOLDOUT_CONSUME_DISABLED`) → kein zweiter, widersprüchlicher
  Verbrauchspfad. Holdout-Ergebnisse werden als SEPARATER Satz geführt (kein Trial) → gelangen NICHT in
  Trainingsauswahl, PBO-Kandidatenmatrix oder DSR-Versuchsgrundlage.
- **Dashboard (`/research` → Tab „Holdout"):** Kampagnen-/Kandidatenauswahl, reservierter Zeitraum,
  ausdrückliche Verbrauchs-Bestätigung vor der Erstauswertung, Fortschritt/Status, dauerhaft abrufbares
  Ergebnis mit Equity-/Drawdown-Chart (wiederverwendet) und Trade-Journal, deutlich von Training/OOS
  getrennt; nach Reservierung/Verbrauch keine erneute Startmöglichkeit (Backend erzwingt das unabhängig).

**Tests:** neue `HoldoutEvaluationTests` (8) — echter Servicepfad mit deterministischen synthetischen
OHLC-Daten bis zum gespeicherten Ergebnis (unabhängige Gegenrechnung NetProfit == Σ Trade-NetPnL), zwei
parallele Starts ⇒ genau ein Lauf, Wiederholung/Reload nach „Neustart" ⇒ keine Neuberechnung, Fehlschlag
nach Reservierung ⇒ dauerhaft, keine Freigabe, abweichender Datenfingerabdruck/Kandidat/Confirm ⇒ Ablehnung,
kein Look-ahead/keine Vermischung, Holdout bleibt aus dem Versuchsregister. **.NET 617/617 grün**
(609→617), Frontend **10/10**, `tsc + vite build` erfolgreich, `dotnet build` 0 Fehler.

**Browser-Abnahme (synthetische Demo-Kampagne `holdout-ui-demo`, Sierra-Daten):** Kandidatenwahl →
Bestätigung → Auswertung → Ergebnis (Completed, Net −314,36, Max-DD 314,36, 12 Trades, 176 Holdout-Bars,
Warmup 50), Equity/Drawdown-Chart + Journal gerendert, **0 Konsolenfehler**; nach Verbrauch keine
Start-Controls mehr; erneuter Request ⇒ AlreadyExisted (kein neuer Lauf); alter Consume-Endpunkt
abgelehnt; Trial-Register unverändert (nur `walkforward`).

**Verbleibende Grenzen:** Der Live-Fortschritt nutzt den In-Memory-`QuantJobManager`; nach einem Neustart
mitten im Lauf bleibt ein Satz im Zustand `Running` (bewusst KEINE automatische Freigabe/Wiederholung) —
maßgeblich ist der dauerhaft gespeicherte Satz. Die Browser-Abnahme lief mit einer synthetischen
Demo-Kampagne (kein echter Forschungs-Holdout verbraucht). Datenquelle der Auswertung muss dem gesperrten
Kampagnen-Datenbezug entsprechen (per Fingerabdruck erzwungen).

## Aktuelle Nutzerentscheidung (Vorrang vor älteren Notizen)

- **Tick-Replay-Weiterentwicklung pausiert.** Priorität: **OHLCV-Backtesting im React-Dashboard `dashboard/`**, bestehende Engine-Funktionen wiederverwenden.
- Die chartzentrierte Backtest-Oberfläche wurde vom Nutzer geprüft und für diesen Arbeitsschritt **freigegeben**.
- **Nächster Schritt:** fachliche Prüfung der OHLC-Backtests (keine Strategieoptimierung ohne Auftrag).
- Keine echten Orders, keine Broker-/Marktdaten-Calls; **Rithmic bleibt deaktiviert** (`Rithmic:Enabled=false`, `/api/rithmic/connect` → 503).

## Vorhanden

- **OHLC-Engine** `src/TradingBot.Backtesting/Ohlc/` (Execution-frei): bar-basiert, deterministisch; Trades mit `StopLossPrice`/`TakeProfitPrice`; Equity je Bar realisiert, `OpenPnL` nur als Mark-to-Market-Anzeige.
- **Backend-API** (DevDashboard, `http://localhost:5034/api/backtest`): `strategies`, `instruments`, `data-sources` (mit Standard-Ausschnitt), `POST candles` (nur Kerzen, Von/Bis), `POST run` (Backtest + CostProfile).
- **React-Backtest-Seite** (`http://127.0.0.1:5899/backtest`): großer Chart im ersten Bildschirm, Werkzeugleiste, einklappbare Einstellungen, Journal neben dem Chart, Übersicht vs. Bar-Replay (ohne Zukunftsdaten), Trade-Navigation mit Entry/Exit + SL/TP, Auswertung in Tabs. Session-Spalte auf `/backtest` standardmäßig eingeklappt.
- Datenquelle lokal: Sierra-Tickdatei `A:\Projects\MARKET DATA\MESM26-CME.txt` → einmalige Aggregation echter Zeitkerzen aus **Last**-Preisen (High/Low der Datei sind Ask/Bid, nicht Handelsextreme). Standard-Ausschnitt ab 2026-06-12 13:30 UTC, 1,5 Mio. Rohzeilen ≈ 884 5-Min-Bars (~2 s).

## Ausführungsannahmen (OHLC-Engine)

- Kein Look-ahead: Signal am Bar-Schluss → Ausführung am OPEN des Folge-Bars.
- Gap-Fills nach Ordertyp: Stop → Market zum OPEN mit nachteiliger Slippage (Long Open − Slip, Short Open + Slip); Take-Profit = Limit, Preisverbesserung zum OPEN, nie schlechter als die Grenze (keine adverse Slippage auf Limit).
- SL und TP in derselben Kerze → konservativ Stop-Loss, als mehrdeutig markiert.
- **Simulationsannahme „OppositeSignal vor Schutzorder am OPEN":** ein am Vorabend erzeugtes Gegensignal wird am nächsten OPEN vor den intrabar-Schutzorders ausgeführt. Das ist eine gesetzte, deterministische Modellkonvention. Sie ist für die geprüften Fälle preisneutral — namentlich, wenn Gegensignal und ein am selben OPEN greifender Gap-Stop dieselbe Position schließen (beide füllen am OPEN ± Slippage). Das gilt **nicht pauschal** für jede Schutzorder-/Gap-Konstellation (z. B. Stop, der erst intrabar griffe) — dort ist die Priorisierung eine bewusste Modellwahl mit möglichem Ergebnisunterschied. Folge in beiden Fällen: jede Position wird genau EINMAL geschlossen; beim Drehen werden Entry/SL/TP der neuen Position neu gesetzt (keine Alt-Order-Leiche).
- Slippage nur im Fill-Preis von Market-Orders (kein Doppelabzug); Gebühren aus Profilen.
- Offene Position am Datenende → Zwangsschluss `EndOfData`. Unvollständige Randkerzen standardmäßig ausgeschlossen.

## Teststand (dem geprüften Stand zugeordnet)

Committeter Stand `5a36d952` (Engine/Dashboard): **.NET 477/477**, `npm test` 6/6.
Mit dem uncommitteten Quant-Ausbau (2026-09-27): **.NET 581/581 grün**, `npm test` **10/10 grün**,
`tsc --noEmit` fehlerfrei, `dotnet build TradingBot.sln` erfolgreich.

- **.NET:** 477/477 grün (`dotnet test tests/TradingBot.Tests/TradingBot.Tests.csproj`), Stand 2026-09-26 inkl. Gap-Stop-Slippage + Referenzfälle
- **React:** Build `tsc -b && vite build` erfolgreich; `npm test` (node --test) 6/6 grün
- **Browser-Abnahme** nach vollem Reload bei 1366×768 und 1920×1080: alle Schritte bestanden, 0 Konsolenfehler (Chart sofort sichtbar, echte Kerzen ohne Strategielauf, Replay vor/zurück/Play/Reset/Regler, Backtest 51 Trades = API, Trade-Auswahl Entry/Exit/SL/TP = API, Replay-Kennzahlen = Engine)

### Fachliche OHLC-Prüfung (2026-09-26)

- **Unabhängige Referenzfälle** (MES-artige Werte, Sollwerte HAND berechnet) in `OhlcEngineReferenceCasesTests.cs`: Long/Short inkl. PointValue×Menge/Gebühren/Slippage, Stop-Gap (beide Richtungen, jetzt mit Slippage), TP-Limit-Gap, SL&TP in einer Kerze, Entry+Exit in einer Kerze, OppositeSignal-Vorrang + Einmal-Schließung, Aggregat-Abstimmung mit separater Nachrechnung.
- **Referenzlauf MES 2026-06-12→06-17** (884 Bars, 51 Trades) unabhängig gegengerechnet: 0 Abweichungen je Trade (Entry/SL/TP/Exit/Gross/Fees/Net); Σ Net = NetProfit = **−524,78**; Initial+Net = FinalEquity **9475,22**; Gebühren 39,78 = 51×0,78; Slippage nicht doppelt; **Max-Drawdown 536,22**; PF 0,5659; realisiert vs. offen (MtM) sauber getrennt. API = Journal = CSV.
- **Gap-Stop-Slippage-Fix** ändert diesen Lauf NICHT (0 Gap-Stops im Fenster) — NetPnL/Drawdown unverändert; Wirkung durch RC4/RC4S getestet.
- **Trade #6 ExitBar = 90** (nicht 98): EntryBar 83 = Fr 2026-06-12 20:25, dann 6 Freitags-Bars (84–89 bis 20:55), Wochenend-Lücke (keine leeren Bars), ExitBar 90 = So 2026-06-14 22:00 (Globex-Reopen, TP-Gap). Der Sierra-Ladepfad ist für eine Anfrage ohne „Bis" seit `00a85e1d` unverändert (`BuildFileFrom(..., toUtc: null)`), die Bar-Indizes also identisch; das frühere „Bar 98" war ein Formulierungsfehler im Prosatext (die Daten/Automatikprüfung zeigten durchgehend 90).
- **.NET: 477/477 grün** (inkl. der neuen Referenzfälle). Kein Fehler nachgewiesen außer der bewusst umgesetzten Gap-Stop-Slippage-Erweiterung.

## Quant-Research-Plattform (2026-09-27, uncommittet)

Details und Methodenfestlegungen: **`docs/QUANT_RESEARCH.md`**.

- **Neues Projekt `src/TradingBot.Quant`** (referenziert Domain/Core/Backtesting, **nicht** Execution):
  Renditereihen + Kapitalbasen (realisiert vs. gesamt inkl. Mark-to-Market abzüglich Glattstellungskosten),
  Datenqualitätsprüfung, persistentes Versuchs-/Kampagnenregister mit Datenfingerabdruck (SHA-256),
  Kennzahlen mit Methode/Eingaben/Grenzen, Benchmarkadapter mit Beta/Alpha/IR samt Standardfehlern,
  Walk-forward (rollend/verankert) mit Purging/Embargo/Warmup/Holdout, Monte Carlo (Permutation,
  Moving-Block-, stationärer Bootstrap, gemeinsames Resampling), Stresstests, PBO über CSCV, PSR, DSR,
  Paper-Einträge sowie getrennte Generator-/Evaluator-Schnittstellen.
- **Backend-API** `http://localhost:5034/api/quant`: `status`, `benchmarks`, `analyze`,
  `jobs/{walkforward|montecarlo|robustness|overfitting}` (Fortschritt, Abbruch, Laufzeitgrenze 10 min),
  `campaigns`, `trials`, `papers`.
- **React-Seite** `http://127.0.0.1:5899/research` mit den Bereichen Übersicht · Benchmark ·
  Walk-forward · Monte Carlo · Robustheit · Overfitting · Experimente. Session-Spalte dort (wie auf
  `/backtest`) standardmäßig eingeklappt.
- **Ablage:** Register unter `artifacts/quant/` (gitignoriert), Benchmark-CSV unter
  `data/benchmarks/` (gitignoriert, README vorhanden).
- **Querprüfung gegen die verifizierte Engine:** realisierter Max-Drawdown **536,22** und
  Netto-PnL **−524,78** des Referenzlaufs werden über die neue Auswertungsschicht exakt reproduziert.
- **Erzwungene Regeln:** Kampagne (Budget, Suchraum, Kriterium) wird VOR der Suche gespeichert und
  gesperrt; Holdout ist gegen Leakage geschützt und nach einmaliger Auswertung verbraucht;
  Holdout-Kennzahlen erreichen den Generator nicht; negative/fehlgeschlagene/verworfene Versuche
  bleiben erfasst.

## Grenzen / offene Punkte

- Nur SMA-Crossover als Referenz-/Teststrategie (keine Edge); Kostenprofile nur `*.example.json`.
- **Datenbestand zu kurz für belastbare Quant-Aussagen:** der lokale Ausschnitt umfasst ~5 Tage
  (884 5-Min-Bars). Auf Tagesbasis entstehen dadurch 4 Renditeperioden — die Plattform meldet das
  und rechnet nichts schön, aber Sharpe/CAGR/PBO sind damit nicht belastbar.
- **Kein Benchmark hinterlegt:** ohne Datei in `data/benchmarks/` gibt es keinen S&P-500-Vergleich —
  es wird bewusst keine Ersatzkurve erzeugt.
- **SPA/Reality Check und CPCV** sind bewusst noch nicht implementiert (eigene Bausteine).
- Effektive Versuchszahl für DSR wird heuristisch aus Kandidatenkorrelationen geschätzt — als
  Annahme gekennzeichnet, nicht Teil der PSR/DSR-Originalquellen.
- Replay-Wert „Offen (MtM)“ ist brutto ohne Exit-Kosten; Wochenend-Lücken werden auf der Kategorie-Zeitachse gestaucht.
- Gap-Stop nimmt über den Open hinaus genau 1 konfigurierte Slippage-Distanz an (keine tiefenabhängige Modellierung).
- Orderflow-Features (Footprint, Delta, Imbalance) mit reinem OHLC bewusst nicht verfügbar.
- Push/Merge nach `main` offen (Freigabe nötig).
- Vite-Dev-Server kann unter Windows Dateiänderungen verpassen → bei Zweifel neu starten.

## Hindsight / CodeMunch

- **Hindsight (2026-09-26):** Die Prüfrunden-Übergabe ist in der Bank `FuturesOrderflowBot` gespeichert — Dokument **`4b94247d-ccf5-4163-bac0-849a4ba6b22a`** (context `project-handoff-current`, `state: valid`). Dieses Dokument entstand VOR den Commits und nennt daher noch „uncommitted / HEAD 54adb9e1".
- **AUSSTEHENDE Hindsight-Synchronisierung:** Das Nachtragen der Commit-Hashes (c32ab819, 32e56457, 4c928eb2; HEAD 4c928eb2) in Hindsight scheiterte am 2026-09-26 an einem Kontingentfehler (HTTP 429, Tageslimit). Keine Retry-Schleife. Maßgeblich sind bis dahin diese Datei und die Git-Historie; die Hashes bei nächster Gelegenheit in Hindsight nachtragen. Frühere Übergaben: 2026-09-26 02:00 (`4b94247d…`), 2026-09-25 (`fe88dde9…`).
- **Hindsight (2026-09-26, später am Tag):** Übergabe nach dem Push gespeichert — Dokument **`1aba4910-6788-40f9-b396-7c466a086cc5`** (Branch gepusht, Draft-PR #6, Teststand 477).
- **Hindsight (2026-09-27, erster Versuch):** Das Speichern meldete HTTP 429, hat aber **teilweise** funktioniert — Dokument **`f63ee306-db35-48a3-8cbc-5b58e236ae62`** existiert und beschreibt den Quant-Ausbau als *uncommittet*. Diese Angabe ist seit den Commits **überholt**.
- **AUSSTEHENDE Hindsight-Synchronisierung (2026-09-27):** Das Nachtragen von **Commit-Hashes, PR #7 und dem gemergten PR #6 / neuen `origin/main`** scheiterte erneut an HTTP 429 (Tageslimit der Gemini-Free-Tier-Extraktion). **Keine Retry-Schleife.** Maßgeblich sind bis dahin diese Datei, `docs/QUANT_RESEARCH.md` und die Git-Historie; bei nächster Gelegenheit in Hindsight nachtragen.
- **AUSSTEHENDE Hindsight-Synchronisierung (2026-09-28):** Das Speichern der **Review-Fix-Runde zu PR #7** (sieben behobene Befunde) scheiterte erneut an HTTP 429 (Tageslimit der Gemini-Free-Tier-Extraktion, Limit 20/Tag). **Keine Retry-Schleife.** Maßgeblich sind bis dahin diese Datei und `docs/QUANT_RESEARCH.md`; bei nächster Gelegenheit nachtragen.
- **AUSSTEHENDE Hindsight-Synchronisierung (2026-09-28, Nachprüfungsrunde / Team-Workspace):** Recall der Bank `FuturesOrderflowBot` gelang (letzter Schreibstand dort 2026-09-26; die Fix-Runde 2026-09-27/28 fehlt weiterhin — Hindsight ist also veraltet, wie erwartet). Der kompakte `sync_retain` der Nachprüfungsrunde scheiterte erneut an **HTTP 429** (Gemini Free-Tier, 20/Tag). **Speicherversuch, NICHT bestätigt.** Keine Retry-Schleife. Maßgeblich bleiben diese Datei, `docs/QUANT_RESEARCH.md` und die Git-Historie.
- **Speicherstatus-Prüfung (2026-09-28, ausdrücklicher Nachtrag): Speicherung fehlgeschlagen; bei anschließender Lesekontrolle keine neue Übergabe abrufbar. Interne Teilverarbeitung nicht abschließend nachgewiesen.** `list_documents` zeigt unverändert 15 Dokumente, neuestes `a229ed0d` (2026-09-26 22:09, event 2026-09-27, committeter PR-#7-Stand, 581 Tests). Weder die Fix-Runde noch die Nachprüfungsrunde sind als Dokument abrufbar; auch nach dem erneut fehlgeschlagenen `sync_retain` ist keine neue Übergabe/keine neue memory_unit lesbar. Ob serverintern eine Teilverarbeitung stattfand, lässt sich von außen nicht abschließend belegen — „keine neuen Dokumente sichtbar" beweist das nicht. Der Fehler betrifft die Gemini-Fakten-Extraktion. Fehlerdetails laut API-Antwort: Anbieter Google `generativelanguage.googleapis.com`, Modell `gemini-3.8-flash`, Metrik `generate_content_free_tier_requests` / quotaId `GenerateRequestsPerDayPerProjectPerModel-FreeTier`, quotaValue **20** (pro Tag/Projekt/Modell, Free-Tier, location „global"); `RetryInfo.retryDelay` ~13 s = generischer Backoff-Hinweis, **kein** bestätigter Tages-Reset. Konkrete Ursache laut Meldung: das Free-Tier-Tageslimit der Gemini-Anbindung ist erreicht — Quota/Abrechnung des verwendeten Google-Projekts prüfen. Keine Anbieter-/Modell-/Key-/Billing-Änderungen vorgenommen. Nachtragen nach Quota-Reset.
- **CodeMunch (2026-09-28, Nachprüfungsrunde):** `jcodemunch_guide` + `resolve_repo` genutzt; nach den Änderungen `index_folder` neu aufgebaut: **409 Dateien, 6118 Symbole** (vorher 405/6037) — `CandidateMatrixAligner`, `WarmupGuardStrategy` und die neuen Tests sind jetzt enthalten.
- **CodeMunch (2026-09-28):** Session-Statistik gelesen (persistiert 3139 gesparte Tokens, 15 Task-Runs). Der Index vom 2026-09-27 ist maßgeblich; die neuen Dateien (`WarmupGuardStrategy`, `CandidateMatrixAligner`) sind noch nicht indiziert (Re-Index bei nächster Gelegenheit).
- **CodeMunch-Index** am 2026-09-27 per `index_folder` neu aufgebaut: **405 Dateien, 6037 Symbole** (vorher 363/4964) — `TradingBot.Quant` und die Research-Seite sind jetzt enthalten.

## Betrieb (lokal, Simulation-only)

```bash
dotnet run --project src/TradingBot.DevDashboard/TradingBot.DevDashboard.csproj --launch-profile http   # Backend :5034
npm --prefix dashboard run dev                                                                          # React :5899
```

## Was auf keinen Fall geändert werden darf

- Keine Broker-API / Live-Execution ohne explizite Freigabe; keine Secrets committen.
- Strategy erzeugt nur `TradeSignal`; RiskManager fail-closed ohne Execution-Referenz; Dashboard/Research referenzieren `TradingBot.Execution` nicht (per Test abgesichert).
- Kein Fake-Orderflow; keine erfundenen Kurse/Trades; keine hardcoded Fees/TickValues.
- Keine Order-/Buy-/Sell-Buttons im Dashboard; keine Roh-Marktdaten committen.

## Historie (abgeschlossen)

Phasen 1–12C (Core, MarketData, Tick-Backtest, Exit-aware Risk, Paper Trading, Strategy Framework, Orderflow-Template, Data Import, Research Analytics), Research Dashboard, Sierra-Streaming-Import, Tick→OrderFlow-Aggregation und Blazor-Replay-Visualizer (Tick-/Intrabar-Replay, jetzt pausiert).

## Nächster Prompt für eine neue Session

> Lies CLAUDE.md, diese Datei und `docs/QUANT_RESEARCH.md`. Prüfe Branch, HEAD und Working Tree.
> Der Quant-Ausbau (Projekt `TradingBot.Quant`, `/api/quant`, Seite `/research`) ist uncommittet und
> wartet auf Freigabe. Danach sinnvoll: längere Datenhistorie bereitstellen, echte Kostenprofile
> hinterlegen, S&P-500-Total-Return-CSV nach `data/benchmarks/` legen; erst dann SPA/Reality Check
> und CPCV als eigene Bausteine. Kein Push/Merge ohne Freigabe, Rithmic bleibt deaktiviert.
