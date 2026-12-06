# Strategie V1 eingefroren — „Gescheiterter Ausbruch mit Delta-Bestätigung“ (MNQ, London + New York)

> Festgelegt am **2026-12-04 05:20 MEZ, vor allen Läufen dieser Auswertung**. Danach wird an Regel, Parametern, Kosten und Datentrennung
> nichts geändert. Abweichungen nur als neue Version (V2) mit neuem Einfrierdokument.

## Version

| Feld | Wert |
|---|---|
| Strategie-ID | `fehlausbruch-delta-v1` (Basis) · `fehlausbruch-delta-v1-hvn-ha` (Basis + HVN + Heavy Absorption) |
| Nur Entwicklung (Filteranalyse) | `fehlausbruch-delta-v1-hvn` (nur HVN) · `fehlausbruch-delta-v1-ha` (nur Heavy Absorption) |
| Regel | `FailedBreakoutDeltaSetup` RuleVersion 1, Testmodell v1 (`SetupBacktestStrategy`) |
| Code-Stand | Branch `feature/atas-workspace-bridge`, HEAD `14f2abf8` + uncommittete Änderungen vom 04.12. |
| Ausführungspfad | Backtest und Paper identisch: `MtfRunService.ExecutePaper` → `PaperSessionGate` → `MultiTimeframeHost` → bestehende `BacktestEngine` |

## Regel (aus dem Code gelesen)

1. **Level (5m, Scale 6 = 1,5 Punkte):** letzte vollständig beobachtete, geschlossene 5m-Kerze. Long-Level = ihr Tief, Short-Level = ihr Hoch.
   Ein Ausbruch zählt erst ab dem ersten Trade nach dem bekannten Kerzenschluss; je Level und Richtung höchstens ein Kandidat.
2. **Ausbruch:** Rohtrade strikt unter dem Tief (Long-Kandidat) bzw. strikt über dem Hoch (Short).
3. **Rückkehrbestätigung (1m, Scale 4 = 1 Punkt):** Die 1m-Kerze, in der der Ausbruch lag, muss im 1m-Chart jenseits des Levels gehandelt haben und
   strikt wieder diesseits schließen (Long: Close > Level). Sonst Kandidat beendet.
4. **Triggerkerze (4RxV, Periode 4; London Scale 2, New York Scale 4):** erste danach BEGINNENDE, vollständig beobachtete 4RxV-Kerze einer
   eingeschwungenen Kette mit Delta > 0 (Long) bzw. < 0 (Short). Triggerlevel = ihr Hoch (Long) bzw. Tief (Short).
   Frist: 5 Marktminuten nach der 1m-Bestätigung, sonst verfallen.
5. **Signal:** erster Rohtrade nach dem Schluss der Triggerkerze strikt über (Long) / unter (Short) dem Triggerlevel.
6. **Einstieg:** Marktorder, Fill frühestens beim nächsten Trade (Fillmodell der Engine, Slippage s. u.). Höchstens eine Position.
7. **Stop:** Rohtief der bestätigenden 1m-Kerze − 1 Tick (Long) bzw. Rohhoch + 1 Tick (Short). Liegt der Stop beim möglichen Fill auf der falschen
   Seite oder ist R = 0, wird der Einstieg verworfen.
8. **Ziel:** 2R ab tatsächlichem Fill (R = |Fill − Stop|). Stop/Ziel werden auf Rohtrades geprüft, Ausstieg als Marktorder beim nächsten Trade.
9. **Filter (nur Variante HVN + HA):** HVN-Zone (Nachbau HVN Profile 1m, Profil 30 min) beim Ausbruch UND Heavy-Absorption-Marker im Docht der
   Ausbruchskerze, beim 1m-Schluss noch vorhanden. „Filter nicht erfüllt“ (Daten vollständig, Bedingung verfehlt) und „nicht auswertbar“
   (Vorgeschichte fehlt: HA < 100 1m-Kerzen, HVN-Profilverlauf nicht belegt) werden getrennt gezählt; beides verhindert den Einstieg.

## Sessions, Position, Kosten

| Feld | Wert |
|---|---|
| London | 08:00–11:00 Europe/London, 4RxV Scale 2 |
| New York | 09:30–12:00 America/New_York, 4RxV Scale 4 |
| Close-Out | 5 min vor Sessionende: keine neuen Einstiege, offene Position wird glattgestellt |
| Einstiegsfenster | Ausbruch UND Trigger in der offenen Session; Vorlauf baut nur Indikatoren auf (keine rückwirkenden Einstiege) |
| Vorlauf | bis 8 h vor Sessionbeginn aus derselben Aufnahme (wie Paper); Datenlücke > 60 s → Charts, Kandidaten, Filter neu |
| Position | 1 MNQ, höchstens eine offene Position |
| Gebühren | `config/fees/amp-rithmic-mnq.example.json`: 0,25 + 0,10 + 0,02 + 0,02 = **0,39 USD je Seite** (0,78 je Trade) |
| Slippage | 1 Tick je Fill (`estimatedSlippageTicks`); Sensitivität: 2 Ticks je Fill |
| Fillmodell | `BacktestExecutionAdapter` + `FillModel`: Marktorder füllt am nächsten Trade ± Slippage |
| Risiko | `config/risk/research-sim.example.json` (max. 1 Kontrakt; Tagesverlust nicht begrenzt – für Live NICHT ausreichend) |
| Startkapital | 10.000 USD (nur Bezugsgröße) |

## Datentrennung (vor dem Lauf festgelegt)

Geeignet für das Ergebnis sind nur Sessions mit **echter Tick-Reihenfolge**: ATAS-Live-Mitschnitt, Rohstrom Scale 1 (Tickgröße 0,25), Empfang −
Marktzeit ≤ 30 s, Session lückenlos (keine Lücke > 60 s) von Sessionbeginn bis Close-Out. Aus 1m-Kerzen generierte Ticks (Collections) und
gruppierte Ströme ohne Rohpreise zählen NICHT.

| Teil | Sessions | Zweck |
|---|---|---|
| Entwicklung | **London 03.12.2026** (bereits bekannt) | Basis, HVN + HA, nur HVN, nur HA, Slippage-Sensitivität |
| Schlussprüfung (zurückgehalten) | die nächsten NEU aufgenommenen geeigneten Sessions: **London 04.12.2026** (Aufnahme läuft) und die **erste New-York-Session** mit Rohstrom | einmalig, nur Basis und HVN + HA, unverändert; keine Optimierung |

Nicht gezählt: London 27.11. (nur 08:00–10:12, nur gruppierte Preise 0,5), New York 27.11. (nur 15:47–16:54 UTC, nur gruppierte Preise 1,0),
Mitschnitte 30.11. (außerhalb der Sessions), Recorder-Live-Fragmente (≤ 7 min), 470 Collections-Sessions (aus 1m-Kerzen generiert → nur Kerzenanalyse).

## Entscheidungsregel

- „Feste Version auf Paper beobachten“ nur, wenn eine Variante auf der Entwicklung nach Kosten positiv ist, nicht an einem einzigen Trade hängt
  und mit 2 Ticks Slippage je Fill nicht negativ wird.
- Eine Auswahl zwischen Varianten erst ab mindestens 30 Trades je Variante auf geeigneten Sessions; vorher gilt „Daten reichen für die Auswahl noch nicht“.
- Paper beobachtet ausschließlich die hier eingefrorene Version; nach Verlusten wird die Regel nicht geändert.
