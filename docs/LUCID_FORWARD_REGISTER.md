# Vorwärtstest B/R0 – Register (eingefroren vor der ersten neuen Session)

Konfiguration: `config/propfirms/lucid-forward.json` · Code: `OrderflowV2Service.Forward.cs` · Ansicht: Eval60-Bericht → „Vorwärtstest seit …“.
Nur Simulation: keine Orders, keine Broker-Verbindung, keine Käufe, kein Eingriff in laufende ATAS-Aufnahmen.

## 1. Eingefroren

| Punkt | Festlegung |
|---|---|
| Freeze | 11.12.2026, `freezeUtc` 2026-12-11T02:30:00Z – vor der ersten neuen Session (London 11.12. beginnt 08:00 UTC) |
| Strategie | B/R0 aus `e60-20261211-011303` („NY-POC + Eröffnungs-Pullback · 3 MNQ fest“): Kandidaten V1 (`s1-ny-poc`, NY-POC des vorherigen Wochentags 09:30–12:00 America/New_York) + OIP-P ohne Delta |
| Ausführung | Market-Einstieg, 3 MNQ fest, Stops/Ziele/Signalpriorität/Sessionzeiten/Tagessteuerung unverändert aus dem gespeicherten Lauf (Eval30-Engine, eine Position, Zusatzsignale nur vor dem ersten V1-Trade) |
| Kosten | Gebühr 0,50 USD je Seite und MNQ (Eval30-Konfiguration), Tick 0,25, Punktwert 2 USD |
| Slippage | **primär 1 Tick je Fill**; 2 Ticks nur als getrennter Stressvergleich (kein zweites Erfolgsergebnis) |
| Tagesgrenze | 1.200 USD – „im Modell angesetzte Tagesgrenze“; für dein konkretes Konto nicht belegt |
| Nicht dabei | kein Rauschband, kein Limit-Einstieg, kein zusätzlicher Tagesstopp, keine neuen Parameter |
| Referenzen | `mny-20261211-015000/summary.json`, `e60-…/summary.json`, `e60-…/cands.1.json`, `lucidflex-50k.json` – SHA-256 in der Konfiguration; die Ansicht prüft bei jedem Abruf, dass sie unverändert sind |

## 2. Ein Konto, ein Pfad

- EIN simuliertes LucidFlex-50K-Konto. Start am ersten Handelstag nach dem Freeze, an dem **London und New York vollständig** sind **und** das NY-Vortagsprofil (09:30–12:00 ET des vorherigen Wochentags) vollständig vorliegt.
- Danach fortlaufend: kein Neustart, keine überlappenden Starts, kein Reset nach Verlust. Kontostand, bester Tag, Consistency und Verlustpuffer laufen über die Tage weiter.
- Das Konto wird bei jedem Abruf aus den abgeschlossenen Sessions neu gerechnet (deterministisch). Deshalb kann erneutes Einlesen keinen Trade doppelt zählen.
- Stichtage 14/30/45/60 Kalendertage ab Kontostart; ein zukünftiger Stichtag heißt „noch nicht erreicht“, nie 0 USD.
- Historische Prognose (`mny-…`), neuer simulierter Vorwärtsverlauf und echte Bankzahlungen bleiben getrennt. Echte Auszahlungen erscheinen nur mit Zahlungsbeleg (derzeit: keine).

## 3. Daten und die drei Session-Fälle

Quelle: ATAS-Live-Mitschnitt (`artifacts/atas-capture/…`, Rohstrom Scale 1, Tick 0,25), geprüft mit der vorhandenen `TickSessionInventory` (live, kein Nachimport). Aus den Einzeltrades entstehen 1m-Kerzen und Footprint (Bid = Verkäufer-Aggressor, Ask = Käufer-Aggressor). Minuten ohne Trade bleiben leer.

Vollständig heißt: erster Trade ≤ Beginn + 60 s, letzter ≥ Ende − 60 s, keine Lücke > 60 s im gesamten Fenster (V1 braucht das volle NY-Profil – kein Ersatzlevel). OIP-P braucht im bestehenden Code keinen NY-POC; ein Tag ohne auswertbares V1 macht das Konto trotzdem unvollständig.

| Fall | Anzeige | Wirkung |
|---|---|---|
| Session vollständig beobachtet (mit oder ohne Signal) | **Vorwärtssession** | zählt als Kontotag (ohne Signal = echter Tag ohne Trade) |
| Vollständig, aber vor Kontostart (Profilaufbau) | **Vorlauf** | kein Kontotag |
| Daten fehlen / Feed abgebrochen / Lücke | **Daten fehlen** | nie ein künstlicher Nulltag; ab Kontostart ist das Konto **ab diesem Tag unvollständig** und rechnet nicht weiter |
| Session läuft noch / noch nicht begonnen | noch nicht beendet | weder fehlend noch Nulltag |
| 25.12., 01.01. | Börse geschlossen | übersprungen |

Jede Session wird **genau einmal** abgeschlossen (`artifacts/strategy-research/forward/b-r0/ledger.json`, mit Fingerabdruck der Trades). Erneutes Einlesen mit gleichen Daten ergibt „unverändert“, mit anderen Daten „abgelehnt“ – der erste Abschluss bleibt. Sessions vor dem Freeze sind nie Vorwärtstage, auch nicht nachträglich importiert; sie stehen nur als „Übung – zählt nicht“ im Replay.

## 4. Meine Entscheidung gegen den Bot

- Im Replay (echte Ticks, Start angehalten mit 1×, laufende Kerze wächst Trade für Trade) markierst du Long/Short/Auslassen, Triggerpreis, Stop und optional einen kurzen Grund. Die Markierung gilt für die Marktzeit der Replay-Uhr.
- Gespeichert werden Marktzeit, Erfassungszeit und Datenquelle (`forward/b-r0/decisions.ndjson`, nur anhängen). Die erste Markierung bleibt; spätere Änderungen sind **Nachträge**.
- Der Modus wird aus Fakten bestimmt, nicht aus einer Angabe:
  - „während der Session markiert“, wenn die Erfassung im Sessionfenster liegt, höchstens 5 Minuten nach der Marktzeit;
  - „Ausgang schon bekannt“, wenn der Bot eingeblendet war oder das Replay schon über die Stelle hinaus lief;
  - sonst „später im blinden Replay markiert“.
- Bot-Signale, Fills und Netto erscheinen nur mit „Bot einblenden“ und nur bis zur Replay-Uhr. Beim Zurückspulen verschwinden spätere Fills und Entscheidungen.
- **Dieselbe Gelegenheit**: Session und Richtung gleich, höchstens 15 Minuten Zeitabstand und höchstens 40 Roh-Ticks (10 Punkte) zwischen Trigger und Signalpreis. Angezeigt werden Richtung, Zeitabstand und Preisabstand in Roh-Ticks.
- Kategorien je Session: „Bot und ich“, „nur Bot“, „nur ich“, „nicht bewertet“. Eine Session ohne Markierung ist **nicht bewertet**, nicht „kein Setup“. Freie Markierungen ohne Bot-Signal sind möglich („nur ich“).
- Es werden nie Entscheidungen in deinem Namen gesetzt.

## 5. Ablauf je Handelstag

1. Backend starten: `dotnet run --project src\TradingBot.DevDashboard\TradingBot.DevDashboard.csproj --launch-profile http`. Es empfängt die Bridge auf 127.0.0.1:5036 und schreibt nach `artifacts/atas-capture/<Zeitstempel>/source-N.ndjson`.
2. In ATAS an einen **MNQ-1m-Chart mit Scale 1** (Tickgröße 0,25) den Indikator „OF Live Bridge (read-only)“ hängen und ab 10 Minuten vor Sessionbeginn verbunden lassen. Sessions: London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York.
3. Kontrolle im Dashboard (`/backtesting?view=results&e60=e60-20261211-011303`): Die Empfangszeile zeigt grün „echte MNQ-Daten: letzter Trade vor N s“, und der Recorder meldet „schreibt gerade“ mit wachsender MB-Zahl.
4. Nach Sessionende auf „Neue Sessions einlesen“ klicken (oder `POST /api/backtest/ofv2/forward/ingest`).

`research\atas-live-bridge\capture-session.ps1` startet ein eigenes Backend auf 5035/5036. Es geht nur, solange das Dashboard-Backend nicht läuft, weil der Port 5036 sonst belegt ist.

## 6. Prüfungen (Stand Einrichtung)

- Der Vorwärtspfad reproduziert die Referenzkandidaten (V1 + OIP-P) der letzten drei Forschungstage identisch (bei jedem Abruf).
- Isolierter Durchlauf mit den Forschungstagen 16.–18.11. als „neue“ Sessions:
  - Konto startet am 16.11.;
  - vier V1-Trades wie in `cands.1.json`, netto 97,50 USD (Stress 91,50 USD);
  - laufender Tag = „noch nicht beendet“; Stichtage in der Zukunft = „noch nicht erreicht“.
- Isolierter Durchlauf mit der Übungsaufnahme London 03.12.: Sie wird einmal abgeschlossen; erneutes Einlesen meldet „unverändert“, Register und Konto sind byte-gleich.
- Unit-Tests: `ForwardTests` (C#) und `dashboard/tests/forward.test.mjs`.
