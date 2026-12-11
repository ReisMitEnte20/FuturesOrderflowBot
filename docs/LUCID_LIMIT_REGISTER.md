# LIM – V1 mit Limit-Einstieg gegen V1 mit Market-Einstieg (Register, vor dem Lauf)

Festgelegt am 2026-12-11, **vor dem ersten Lauf**. Nach dem Lauf wird hier nichts geändert; es gibt keinen zweiten Versuch mit einem günstigeren Limit.
Konfiguration: `config/propfirms/lucid-limit.json`. Nur Simulation auf gespeicherten 1m-Footprint-Daten – keine Orders, keine Broker-Verbindung, kein Paper-Start.

## Genau eine Änderung

Verglichen wird nur der **Einstieg**. Gleich bleiben:
- die Signale (V1 = „s1-ny-poc“ aus dem V2-Standardlauf, London und New York),
- Stop (Signal-Stop), Ziel 2R ab dem eigenen Fill, Close-Out und Sessionregeln,
- Kosten: Gebühr 0,50 USD je Seite aus `config/propfirms/lucid-eval30.json`.

Keine neuen Indikatoren, keine Größenoptimierung.

## Referenz (muss vor dem Vergleich stimmen)

Market-Einstieg, 1 MNQ, 1 Tick, Sequenzlauf mit höchstens einer Position:
- Gebühr 0,39 USD je Seite: 142 Trades / +3.880,74 USD (altes Profil);
- Gebühr 0,50 USD je Seite: **142 Trades / +3.849,50 USD** (aktuelles Profil).

Weicht das ab, wird nicht verglichen.

## Market-Einstieg (bisher, unverändert)

Signal am Schluss der Triggerkerze → Market zum Open der nächsten Kerze ± Slippage.

## Limit-Einstieg (neu)

- **„Am Level“ meint die Triggerlinie, nicht den NY-POC.** Die Triggerlinie ist die Linie, über (unter) der die Triggerkerze geschlossen hat:
  - Setup A: Hoch (Tief) der Rückeroberungskerze;
  - Setup B: Hoch (Tief) der letzten Rücktestkerze.

  Sie liegt immer zwischen Stop und Signalkurs. Der NY-POC liegt oft schon am Stop; ein Fill dort hätte ein fast verschwindendes R.
- **Limitpreis:**
  - Long: Buy-Limit genau auf der Triggerlinie T;
  - Short: Sell-Limit genau auf der Triggerlinie T;
  - auf das Tickraster gerundet.
- **Frühester Aktivierungszeitpunkt:** Schluss der Triggerkerze (Entscheidungszeit). Es zählen nur Kerzen ab der nächsten Minute.
- **Gültigkeit:** genau **5 Minuten** (die 5 Kerzen nach dem Signal). Unabhängig davon endet das Limit mit dem Close-Out: Kerzen ab Close-Out füllen nicht. Danach wird es gelöscht.
- **Fill-Regel (Modellannahme auf Minutenkerzen):**
  - Eine bloße Berührung reicht nicht; nötig ist mindestens **1 Tick Durchhandel**: Tief ≤ T − 1 Tick (Long) bzw. Hoch ≥ T + 1 Tick (Short).
  - Fill zum Limitpreis T, ohne Slippage.
  - Öffnet die Fill-Kerze bereits ≥ 1 Tick jenseits von T, gilt der Open als Fill. Das ist dieselbe Preisverbesserung wie bei der bestehenden Ziel-Limit-Regel.
- **Stop und Ziel:**
  - Stop = Signal-Stop.
  - Ziel = Fill ± 2 × |Fill − Stop|. Das Ziel verschiebt sich also mit dem Fill und wird getrennt ausgewiesen.
  - Ein Stop, der nach einem Gap nicht auf der Verlustseite des Fills liegt, ergibt keinen Trade, wie beim Market-Einstieg.
- **Mehrdeutige Fill-Minute:**
  - Fill im Inneren einer Kerze: der Stop in derselben Kerze ist sicher nach dem Fill, denn alle Kurse jenseits von T liegen nach dem Fill. Das Erreichen des Ziels kann dagegen vor dem Fill gelegen haben.
  - **Hauptregel (pessimistisch):** In der Fill-Kerze zählt nur der Stop, das Ziel nicht.
  - **Gegenprobe (optimistisch):** Das Ziel zählt auch in der Fill-Kerze, bei Stop und Ziel gilt der Stop zuerst.
  - Diese Fälle werden gekennzeichnet. Berichtet wird, ob die Entscheidung von der Behandlung abhängt.

## Slippage-Stress (1 und 2 Ticks)

Slippagepflichtig sind:
- Market-Einstieg,
- Stop-Ausstiege,
- Ausstiege zum Sessionschluss.

Keine Slippage tragen:
- Limit-Einstieg,
- Ziel-Limit (unverändert).

## Auswertung

1. **Je Ursprungssignal (unabhängig simuliert, 1 MNQ):**
   - beidseitig gefüllt: Nettoveränderung Limit − Market, davon Fälle mit anderem Ausgang (Stop ↔ Ziel) durch das verschobene 2R-Ziel;
   - nur Market gefüllt: entgangene Gewinne (Market-Trade > 0) und vermiedene Verluste (Market-Trade < 0);
   - nur Limit gefüllt.
   - Nettoeffekt **pro ursprünglichem Signal** (Summe ÷ Zahl der Signale), nicht nur pro gefülltem Trade.
2. **Chronologisch mit höchstens einer offenen Position** für beide Varianten. Ein wartendes Limit belegt den Platz von der Entscheidung bis zum Fill oder Verfall. Neue Signale in dieser Zeit verfallen, wie bei einer offenen Position.
3. **Konten, 3 MNQ fest, identische Starts** (LucidFlex 50K, wie Eval30 A/R0):
   - Eingabe sind die chronologischen Trade-Listen aus Punkt 2;
   - bis Tag 14 und 30: bestanden, verloren, blockiert, offen;
   - bei 1 und 2 Ticks.

## Entscheidung (vorab)

Der Limit-Einstieg ersetzt den Market-Einstieg nur, wenn **bei 1 und bei 2 Ticks** alle drei Bedingungen erfüllt sind:
- **a)** chronologisches Netto (1 MNQ) höher als Market;
- **b)** Konten 30 Tage: mehr bestanden **und** nicht mehr verloren + blockiert;
- **c)** Konten 14 Tage: nicht weniger bestanden **und** nicht mehr verloren + blockiert.

Maßgeblich ist die Hauptregel (pessimistisch). Verschönert das Limit nur den Durchschnitt der gefüllten Trades, ohne das Konto zu verbessern, bleibt der Market-Einstieg.
