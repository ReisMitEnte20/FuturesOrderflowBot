# PULSE R5 Guard 125 – Installation (nur ATAS-Simulator)

**Nie** auf Echtgeld-, Lucid- oder Prop-Konten. Kein automatisches Scharfschalten. Eine Testorder nur nach separater ausdrücklicher
Freigabe.

## Bauen und prüfen (verändert ATAS nicht)

```
powershell -NoProfile -ExecutionPolicy Bypass -File research\atas-pulse-guard\Install.ps1 -BuildOnly
```

Das Skript erledigt Folgendes:

- Es kompiliert gegen die installierten ATAS-Bibliotheken.
- Es führt die 28 Kern-Checks aus: 18 von Codex und 10 neue in 1.1.0.
- Es prüft Byte-Load und Konstruktor.
- Es gibt den SHA256 aus. Stand Commit `354c278f`: `A79B7D4F21D53BBDC3C7A8B5878236654B6D5CB81DB1B31C1126C0FEA8BFA1B8`.

## Installieren (erst nach Freigabe)

Voraussetzungen:

- B/R0 und PULSE sind flach und ohne offene Orders.
- PULSE ist nicht scharf. Das Skript bricht ab, wenn ein frischer Status `armed` oder eine Phase ≠ Flat zeigt.

```
powershell -NoProfile -ExecutionPolicy Bypass -File research\atas-pulse-guard\Install.ps1
```

Die bisherige DLL (Codex 1.0.0) wird gesichert. Aktiv wird die neue Fassung erst nach dem Neuladen der Strategien bzw. einem
ATAS-Neustart. **Nicht neu laden, solange eine Position offen ist.**

## Einrichten in ATAS

1. Chart: MNQ-Front (z. B. MNQH7), M1, mindestens 5 Tage Historie.
2. Chart-Strategien → „FOB · PULSE R5 Guard 125 · SIM“ hinzufügen und das ATAS-Sim-Portfolio wählen.
3. Im Feld „Freigegebenes ATAS-Sim-Portfolio“ dieselbe Kennung eintragen. Starten.
4. Den Status prüfen, entweder in der Kommandozentrale unter `/api/cc/strategies/pulse-r5-guard-125` oder in
   `%APPDATA%\FOB\pulse-guard\status.json`. Erwartet wird:
   - `started=true`
   - richtiger Kontrakt
   - frischer Tick
   - Simulator-Kennung vorhanden
   - kein Blocker
5. **Scharf schalten nur bewusst** über „Einstiege erlauben“. Das Häkchen springt zurück; maßgeblich ist der frische Status
   `armed=true`.

## Getrennt halten

B/R0 und PULSE bleiben getrennt wählbar. Beide nutzen dieselbe Sperrdatei je Sim-Konto
(`%APPDATA%\FOB\atas-demo\order-instance-<sim-hash>.lock`), deshalb kann pro Konto nur **eine** von beiden Orders senden. Wer beide
parallel beobachten will, lässt eine von beiden nicht scharf oder nutzt ein zweites Sim-Portfolio.

## Entfernen

Voraussetzung: flach und ohne Orders.

1. Strategie vom Chart entfernen.
2. ATAS schließen.
3. Nur `FobPulseGuard.dll` aus `%APPDATA%\ATAS\Strategies` entfernen. Die B/R0-DLL nicht anfassen.
