# DIAG34 – Läuft die Latenz in Studie 34 ab der richtigen Uhr? (Diagnose, vor dem Lauf eingefroren)

Auftrag: Anschlussauftrag v2 vom 26.12.2026, §3. Es handelt sich um eine Diagnose, nicht um eine neue Studie. S34
(eingefroren `0a1e95d6`, Ergebnis `d795d123`) bleibt unverändert und bleibt durchgefallen, egal wie die Diagnose ausgeht.

## Frage

S34 entscheidet im ES und handelt MNQ.

- `study34.nq_cands` wählt als Referenz `k = Tn.before(t_dec + 1)`, also den letzten MNQ-Trade mit Zeit ≤ ES-Entscheid.
  Für den bekannten Referenzpreis ist das richtig.
- `study14.execute` reicht `k` an `fastexec.run_signals` weiter.
- Dort setzt `f = max(k + 1, searchsorted(t, t[k] + 100 ms))` den Fill auf den ersten MNQ-Trade ab Referenzzeit + 100 ms.
- Liegt `t[k]` vor dem ES-Entscheid, kann der Fill früher liegen als ES-Entscheid + 100 ms.

Wie oft trifft das die 1.212 DEV-Trades von R2, und was ändert sich dadurch?

Abgrenzung: A2/F4 betrifft den letzten Print einer Zeitkerze statt ihres Schlusszeitpunkts. Das ist eine andere Frage und
wird hier nicht geprüft.

## Zeitbegriffe (getrennt)

| Begriff | Definition |
|---|---|
| Referenzzeit `t_ref` | `t[k]`, letzter MNQ-Trade mit Zeit ≤ ES-Entscheid. Referenzpreis `p[k]` (Stop-Abstand) bleibt unverändert. |
| Letzte benötigte Information `t_dec` | ES-Entscheid = Setup-Feld `t` (Übernahme im ES erkannt) |
| Orderzeit | `t_dec` |
| Früheste Fillzeit | `t_dec + 100 ms` (`study14.LAT_MS`) |
| Ausführung (korrigiert) | erster MNQ-Trade mit Index > `k` und Zeit ≥ `max(t_ref, t_dec) + 100 ms`. Gleiche Zeit zählt (`searchsorted left`). Preis 1 Tick nachteilig. |
| Ausführung (eingefroren) | erster MNQ-Trade mit Index > `k` und Zeit ≥ `t_ref + 100 ms` |

- Keine Rückdatierung, kein doppeltes Addieren der Latenz.
- Hat ein MNQ-Trade genau den Zeitstempel des ES-Entscheids, bleibt er Referenz (wie bisher). Eine Reihenfolge zwischen
  den Feeds wird nicht behauptet. Die Zahl solcher Gleichstände wird berichtet.

## Methode

1. **Artefaktzählung ohne Marktdaten.** Gespeicherte R2-Trades aus `study34/dev` werden über Seite, ES-Hoch, Sekunden und
   Delta mit ihren Setups verknüpft. Gemessen wird der Abstand des Fills zum ES-Entscheid. Mehrdeutige Zuordnungen werden
   gezählt, nicht geraten.
2. **Reproduktion.** MNQ-Tagesdateien nur für Tage mit gespeicherten Setups lesen, je Tag einzeln, über den Speicherwächter
   und nur im DEV-Block.
   - R2 läuft über den eingefrorenen Pfad (`study34.nq_cands`, `study14.execute`, `fastexec.run_signals`).
   - Wie in `study34.cmd_run` gilt `s14.DIST_MAX = 100`. Verwendet werden die gespeicherten Setups.
   - **Parität:** Jeder Trade muss feldgleich mit dem gespeicherten Ergebnis sein.
   - Stichprobe: Die Setups von 20 gleichmäßig verteilten Tagen werden aus den ES-Ticks neu berechnet. Der Vortag muss in
     DEV liegen, sonst wird der Tag übersprungen.
3. **Korrigierte Rechnung.** Identischer Pfad mit genau einer Änderung zur Laufzeit in einer Kopie von `run_signals`:
   `t[i] + lat` → `max(t[i], t_dec(i)) + lat`.
   - Die Ersetzung muss genau einmal greifen, sonst Abbruch.
   - `t_dec` je Index ist der Entscheid des ersten Kandidaten dieses Index. Das entspricht der bestehenden Regel
     „ein Signal je Index, das erste zählt“.
   - Die Zuordnung wird geprüft: `t[k] ≤ t_dec < t[k+1]`.
4. **Zweiter, einfacher sequenzieller Leser.** Eine Schleife ohne `searchsorted` bestimmt für jeden Trade den alten und den
   neuen Fill-Index unabhängig. Abweichungen werden gezählt.
5. **Vergleich**, abgeglichen über den Signalindex:
   - zu frühe Fills (Anzahl, Vorlauf p50/p95/Max in ms) und Alter der Referenz (`t_dec − t_ref`);
   - abweichende Fillpreise und geänderte Ausstiege (Grund, Zeit, Preis);
   - blockierte und zusätzliche Trades (Positionssperre verschiebt sich);
   - Netto-Differenz gesamt und je Tag, gepaart über dieselben Tage;
   - fünf Fälle mit anonymisierter Zeitlinie (relativ zum ES-Entscheid, ohne Datum): Minimum, Quartile und Maximum des
     Vorlaufs.

## Grenzen und Abbruch

- Nur DEV 2021-01-01..2024-06-30 und nur R2.
- Keine Schwellenänderung, keine weiteren Jahre, kein neues Gate.
- Korrigierte Zahlen sind eine **vorläufige Diagnose**, kein neuer Erfolg und keine neue Studie.
- **Register:** genau ein Eintrag mit Zweck `qa`. Strategie `S34-GRUENAUER-ES-FAILED-HIGH`, configId `R2|DIAG-LAT-v1`,
  Laufkennung = Lock-Version `DIAG34-v1`.
- Wird die Parität verfehlt, wird ab der ersten Abweichung erklärt, und die korrigierten Zahlen gelten ausdrücklich als
  vorläufig.
- Eingefrorene Dateien und Locks bleiben unverändert.
- Verwandte Aufrufer werden nur statisch auf denselben Pfad geprüft. Daraus folgt keine pauschale Ungültigkeit von S40/S41.
- **Speicherwächter:** Tagesdateien einzeln, Prüfpunkt je Tag (Wiederaufnahme), Pause unter 25 % freiem RAM, Abbruch unter
  15 % oder nach 120 s.

## Negativtests (in `test_diag34_latency.py`, müssen vor dem Lauf grün sein)

- **Synthetisch:** MNQ-Prints bei 0, 105 und 183 ms, ES-Entscheid bei 80 ms. Alte Regel 105 ms, neue Regel 183 ms.
- **Grenzfälle:**
  - gleicher Zeitstempel;
  - kein weiterer Print (kein Fill);
  - exakter Grenzprint bei `t_dec + 100 ms`;
  - mehrere ES-Signale auf demselben MNQ-Index (nur das erste zählt);
  - Positionssperre;
  - Flat-Zeit zwischen altem und neuem Fill (Kalenderende);
  - Lücke von 5 s.
- **Gleichwertigkeit:** Ohne Entscheidungszeiten liefert die Kopie exakt dieselben Trades wie der eingefrorene Pfad.
  Der Schleifenleser stimmt auf Zufallsdaten mit beiden Regeln überein.
- **Abbruch muss greifen:**
  - Tag außerhalb DEV;
  - anderer Ausstieg als R2;
  - Ersetzungsmuster fehlt oder kommt doppelt vor;
  - Entscheidungszeit passt nicht zum Index (vor `t[k]` oder ab `t[k+1]`).
