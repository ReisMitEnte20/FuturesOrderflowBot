# LIM – V1 Limit- gegen Market-Einstieg (Ergebnis)

- Register (vor dem Lauf, unverändert): [LUCID_LIMIT_REGISTER.md](LUCID_LIMIT_REGISTER.md)
- Lauf `lim-20261211-004427` (5,4 s, Artefakte gitignored; Register und Konfiguration im Laufordner eingefroren)
- Dashboard: `/backtesting?view=results&lim=lim-20261211-004427` (`&lims=2` für 2 Ticks)
- Nur Simulation, keine Orders.

**Entscheidung: Der Market-Einstieg bleibt.** Das Limit an der Triggerlinie verschlechtert das Ergebnis deutlich, bei 1 und bei 2 Ticks. Die Entscheidung hängt nicht von der Behandlung der mehrdeutigen Fill-Minute ab. Einen zweiten Versuch gibt es nicht.

## Kontrollen (alle ✓)

| Kontrolle | Ergebnis |
|---|---|
| Referenz Market, 1 MNQ, 1 Tick, 0,50 USD/Seite | 142 Trades / +3.849,50 USD |
| Referenz Market, 1 MNQ, 1 Tick, 0,39 USD/Seite (altes Profil) | 142 / +3.880,74 USD |
| Triggerlinie aus dem unveränderten V1-Detektor | 146 von 146 Signalen rekonstruiert, 0 Stop-Abweichungen |
| Lage der Triggerlinie | alle strikt zwischen Stop und Signalkurs |
| Market-Konten 3 MNQ = Eval30 A/R0 (30 Tage, 1 Tick) | 9 bestanden / 0 verloren / 0 blockiert von 165 |

## Dieselben 146 Ursprungssignale, je einzeln simuliert (1 MNQ)

Hauptregel: Ein Ziel in der Fill-Minute zählt nicht.

| | 1 Tick | 2 Ticks |
|---|---|---|
| gefüllt: Market / Limit | 146 / 107 | 146 / 107 |
| (1) beidseitig gefüllt: Netto Limit − Market | 107 · **+661,00** | 107 · +666,50 |
| davon gleicher Ausgang (nur Fill/Ziel anders) | 98 · −184,50 | 98 · −188,00 |
| davon Stop → Ziel durch verschobenes 2R-Ziel | 6 · +781,00 | 6 · +787,00 |
| davon Ziel → Stop | 0 | 0 |
| davon anderer Ausgangswechsel | 3 · +64,50 | 3 · +67,50 |
| (2) entgangene Gewinne (Limit ungefüllt, Market > 0) | 29 · **−4.162,50** | 28 · −4.104,50 |
| (3) vermiedene Verluste (Limit ungefüllt, Market ≤ 0) | 10 · +604,00 | 11 · +655,00 |
| Summe Market / Limit | 3.965,00 / 1.067,50 | 3.819,00 / 1.036,00 |
| **Nettoeffekt pro ursprünglichem Signal** | **−19,85 USD** | **−19,06 USD** |
| je gefülltem Trade: Market / Limit | 27,16 / 9,98 | 26,16 / 9,68 |
| mehrdeutige Fill-Minute | 2 | 2 |

Das 2R-Ziel verschiebt sich bei allen 107 beidseitig gefüllten Trades, weil das R kleiner wird. Dadurch erreichen 6 frühere Stops jetzt das Ziel. Bei gleichem Ausgang wird der Gewinn kleiner.

Die gefüllten Trades sehen also besser aus, als sie dem Konto nützen: Das Limit verpasst gerade die Signale, die sofort weiterlaufen. 29 der 39 ungefüllten Signale wären Gewinner gewesen.

## Chronologisch, höchstens eine Position (1 MNQ)

Ein wartendes Limit belegt den Platz.

| Variante | Trades | Netto 1 Tick | Netto 2 Ticks | PF (1 Tick) | max. Rückgang | verfallen |
|---|---|---|---|---|---|---|
| Market | 142 | **3.849,50** | 3.703,50 | 1,86 | 482,00 | 0 |
| Limit · Hauptregel | 103 | 940,50 | 910,00 | 1,35 | 447,00 | 39 |
| Limit · Gegenprobe | 103 | 926,00 | 895,50 | 1,34 | 447,00 | 39 |

## Konten 3 MNQ fest, identische Starts

Werte: bestanden / verloren / blockiert / offen.

| | bis Tag 14 (198 Starts) | bis Tag 30 (165 Starts) |
|---|---|---|
| Market | 0 / 0 / 0 / 198 | **9** / 0 / 0 / 156 |
| Limit (beide Behandlungen) | 0 / 0 / 0 / 198 | 0 / 0 / 0 / 165 |

Bei 1 und 2 Ticks sind die Kontowerte gleich.

## Grenzen

- **Minutenkerzen:** Die Reihenfolge innerhalb einer Minute ist unbekannt. Der Durchhandel um 1 Tick ist eine Modellannahme für die Warteschlange. Echte Fills an der Linie wären häufiger, aber genau dort ist die Adverse Selection am größten.
- **Daten:** Es sind dieselben Daten, auf denen V1 entworfen wurde. Geändert wurde nur der Einstieg; das ist kein Out-of-Sample-Test.
- **Gegenprobe:** Die Behandlung der Fill-Minute ändert das Netto nur um rund 15 USD.
