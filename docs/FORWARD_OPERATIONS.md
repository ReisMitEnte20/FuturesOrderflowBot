# Vorwärtsregister – Betrieb (P0 B/R0 + P1 Shadow)

Regeln und Freeze stehen unverändert in [LUCID_FORWARD_REGISTER.md](LUCID_FORWARD_REGISTER.md) (B/R0, Freeze 11.12.2026) und
[alpha/ALPHA3_FORWARD_REGISTER.md](alpha/ALPHA3_FORWARD_REGISTER.md) (P1-Shadow, Freeze 13.12.2026). Diese Datei beschreibt nur den **Betrieb**:
wo die Daten liegen, wie sie automatisch eingelesen werden und was bei einem Umzug zu tun ist.
Nur Simulation: keine Orders, keine Broker-Verbindung, kein Eingriff in ATAS.

## 1. Zentraler Speicherort (Festlegung 21.12.2026)

| Was | Wo | Warum |
|---|---|---|
| B/R0-Register (`ledger.json`, `sessions/*.json.gz`, Tapes, `decisions.ndjson`) | `A:\Projects\FOB-prop-ready\artifacts\strategy-research\forward\b-r0` | Der eingefrorene Code (`OrderflowV2Service.Forward.cs`) legt das Register relativ zum Repo des Backends an. Dieses Backend empfängt die Bridge (Port 5036), die ATAS-Demo-Strategie ist von hier installiert. |
| P1-Shadow-Journal (nur anhängen) | `…\forward\alpha3-shadow\journal.ndjson` (gleiches Repo) | `Shadow.cs` liest **dieselben** abgeschlossenen Sessions wie P0 (Standard: eigenes Register). Es gibt keine zweite Datenquelle. |
| Bridge-Mitschnitte (Rohstrom) | `D:\FOB-Forward\atas-capture` | Je nach Marktphase 30–800 MB pro Stunde. A: hatte am 21.12. nur 19 GB frei, D: 229 GB. Es ist derselbe Rohstrom wie zuvor, nur in einem anderen Verzeichnis. |
| Sicherung (nur anhängen) | `D:\FOB-Forward\backup` | Schutz gegen Verlust des Worktrees: `git worktree remove` löscht auch ignorierte `artifacts/`. |
| Referenzlauf | `…\artifacts\strategy-research\lucid-eval60-runs\e60-20261211-011303` (+ `e30-20261210-192233`, `mny-20261211-015000`, `candles`, `footprint1m`) | Am 21.12. aus FOB-alpha kopiert, nichts überschrieben. Die SHA-256-Werte sind gegen `lucid-forward.json` geprüft. |
| Festlegung | `%APPDATA%\FOB\forward-register.json` (`registerDir`, `captureRoot`, `backupDir`) | Maschinenlokal, nicht im Repo. Nur das Backend, dessen Register dort steht, importiert automatisch. So wird genau EIN Register gespeist. |

Gefundene Altbestände bleiben unverändert:
- `FOB-atas-bridge\…\forward\b-r0\ledger.json` ist leer (`[]`, Stand 11.12.).
- Es gibt nur eine Übungsprobe vom 03.12.
- Mitschnitte vom 27.11. bis 07.12. liegen vor dem Freeze und sind keine Vorwärtstage.
- Vom 08.12. bis 20.12. gibt es keinen Live-Mitschnitt. Diese Sessions bleiben „Daten fehlen“.
- Der Tick-Recorder (`D:\FOB-Ticks`) hat den 18.12. nur **nachträglich** per Hist-Abruf. Das ist kein Live-Mitschnitt und zählt deshalb nie als Vorwärtstag.

## 2. Automatischer Import

- **Hintergrunddienst** `ForwardAutoIngestService` im Backend. Er läuft beim Backend-Start (nach 90 s) und dann jeweils 10 min nach Ende jeder London- und New-York-Session.
- **Ein Durchlauf:**
  1. Der unveränderte, eingefrorene `ForwardIngest` liest ein. Jede Session wird genau einmal abgeschlossen; derselbe Datenstand ergibt „unverändert“, ein anderer „abgelehnt“. Sessions vor dem Freeze werden nie eingelesen.
  2. Danach rechnet `ShadowCompare` P1 nach (Journal nur anhängen).
  3. Zum Schluss folgt die Sicherung.
- **Protokoll** (nur anhängen): `…\forward\auto-ingest.ndjson`. Status: `GET /api/backtest/ofv2/forward/auto`. Einen sofortigen Durchlauf startet `POST /api/backtest/ofv2/forward/auto/run`. Der Knopf „Neue Sessions einlesen“ bleibt.
- **Dashboard:** Ergebnisse → Eval60 → „Vorwärtstest seit …“. Die Zeile unter „Empfang/Recorder“ zeigt „Automatischer Import aktiv – zuletzt …: n neu · n unverändert · n abgelehnt · nächster …“ oder „aus – Grund“.
- **Lücken bleiben sichtbar:**
  - Fehlt eine Session oder ist sie unvollständig, erscheint sie als „Daten fehlen“ bzw. „unvollständig“. Sie wird nie zum Nulltag.
  - Vor dem Kontostart verschiebt eine Lücke nur den Start.
  - In der Shadow-Diagnose zeigt jede Session ihre erste fehlende Stufe: Aufnahme, Import, Vollständigkeit, Profil, Konto oder Journal.

## 3. Täglicher Ablauf

1. Vor London (spätestens 08:50 Berlin): `START-TRADING-DEMO.cmd`. Das Skript startet Backend, Dashboard und ATAS und schaltet nie scharf. Der Demo-Chart mit der „OF Live Bridge“ muss offen bleiben.
2. Das Backend während der Sessions **nicht** neu starten (London 09:00–12:00, New York 15:30–18:00 Berlin, Winterzeit). Jeder Neustart ist eine Lücke im Mitschnitt.
3. Nichts weiter: Der Import läuft automatisch nach jedem Sessionende.

## 4. Umzug des Registers (nur außerhalb von Sessions)

1. Backend stoppen.
2. Diese Ordner kopieren, ohne Ziele zu überschreiben: `artifacts\strategy-research\forward\` und den Referenzlauf aus Abschnitt 1.
3. `registerDir` in `forward-register.json` auf den neuen Ort setzen. `captureRoot` bleibt auf D:.
4. Neues Backend starten. Die Dashboard-Zeile muss „aktiv“ zeigen, `/forward/shadow/status` die Prüfung „Quelle vorhanden“ ok.

Für Forschungs-Worktrees gilt: nur lesend, `FOB_SHADOW_FORWARD_DIR` auf das zentrale Register setzen. Dort importiert nichts automatisch.

## 5. Grenzen

- **Line-Endings der Referenz-Konfiguration:** Die Prüfung von `config/propfirms/lucidflex-50k.json` vergleicht die rohen Bytes (LF wie beim Freeze). In FOB-prop-ready wurde die Datei am 21.12. auf LF zurückgesetzt; der Inhalt ist gleich, die Git-Objekt-ID unverändert. Ein erneutes Auschecken mit `core.autocrlf=true` macht daraus wieder CRLF. Dann meldet die Ansicht „Referenz unverändert … ✗“. Dauerhaft lösen würde das ein `.gitattributes`-Eintrag; der braucht deine Freigabe.
- **Speicherplatz auf C:** ATAS und das Demo-Journal schreiben nach C:; dort waren am 21.12. nur 7 GB frei. Bitte selbst im Blick behalten.
