# Fehlausbruch – Orderflow am 1m-Schluss: Regel und Variantenliste (vor dem ersten Lauf festgelegt)

Stand 2026-12-04, vor dem ersten Lauf geschrieben. Datenbasis und Kategorien: [SESSION_DATA_INVENTORY.md](SESSION_DATA_INVENTORY.md).
Kein beliebiger Sweep: genau die unten genannten 2 Levels × 5 Varianten, jeweils mit 1 und 2 Tick Slippage.

## Warum „am 1m-Schluss“

In allen 448 Sessions sind Bid/Ask je Preisstufe und Minute original, die Reihenfolge innerhalb der Minute ist aber erfunden.
Deshalb fällt jede Entscheidung erst am Schluss einer 1m-Kerze und nutzt nur bis dahin Bekanntes. Ein 4RxV-Trigger, Max-/Min-Delta und
„Marker erscheint während der Kerze“ sind mit diesen Daten nicht belegbar und werden nicht verwendet. Der Fill kommt frühestens mit dem
nächsten handelbaren Ereignis, also zum Open der nächsten 1m-Kerze. Die Engine ist dieselbe wie in Strategiesuche V2
(`OhlcBacktestEngine`, `SessionCandleSetupStrategy`), mit gleichen Kosten und gleichen Ausstiegen.

## Gemeinsame Regeln (alle Varianten identisch)

- Sessions: London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York (`config/sessions/london-newyork.example.json`).
  Close-Out 5 min vor Sessionende; ab dann keine Einstiege, offene Position am Schluss der Close-Out-Kerze glatt.
- Datenbestand: 448 Session-Tage (London 228, NY 220), 02.01.–24.11.2026; jede Variante läuft auf allen 448.
- 1 MNQ, höchstens eine Position; neue Signale nur ohne offene Position.
- Kosten: `config/fees/amp-rithmic-mnq.example.json` (0,39 USD je Seite); Slippage 1 Tick je Market-Fill, Stresslauf 2 Ticks.
- Einstieg: Open der nächsten 1m-Kerze ± Slippage. Stop: Extrem der Signalkerze ∓ 1 Tick. Ziel: 2R ab Fill.
- Gibt eine Kerze Stop und Ziel her, gilt der Stop (konservativ, wie V2).
- Jan.–Nov. ist **kein** neuer unabhängiger Schlusszeitraum: September bis November wurden in V2 schon geöffnet.

## Levels (Kontext, 5m-Chart)

| Level | Definition | bekannt ab |
|---|---|---|
| **5m-Level** (Basis, Regel `fehlausbruch-delta-v1`) | Hoch/Tief der zuletzt geschlossenen, vollständigen 5m-Kerze der Session; wird bei jedem 5m-Schluss ersetzt | Schluss dieser 5m-Kerze |
| **15-min-Opening-Range** (V3-Vergleich) | Hoch/Tief der ersten 15 Sessionminuten (3 vollständige 5m-Kerzen); fest für die Session | Schluss der 15. Minute |

Je Level und Richtung genau ein Kandidat: die erste danach beginnende 1m-Kerze, die das Level durchbricht.
Der V3-Vergleich war nicht gespeichert (weder Repo noch Hindsight) und wird hier zum ersten Mal gerechnet.

## Signal (Bestätigung, 1m-Chart)

Long: Tief der 1m-Kerze < Level-Tief **und** Schluss > Level-Tief. Short spiegelbildlich am Level-Hoch.
Bricht eine Kerze beide Seiten und schließt innerhalb: kein Signal (gezählt).

## Filter (1m-Chart, Entscheidung am Schluss der Signalkerze)

| Filter | Wert, Quelle, Zeitpunkt | erfüllt | Daten fehlen |
|---|---|---|---|
| **Delta** | Schlussdelta der Signalkerze = Ask − Bid aller Trades der Minute (1m-Footprint) | Long > 0, Short < 0 | Footprint der Minute fehlt |
| **HVN** | `HvnProfileModel` (30-min-Profil, 70 %/80 %, Zeilen 1m Scale 4 = 1,00) aus den 1m-Kerzen **vor** der Signalkerze, nur Session | Preisstufe des ersten Trades jenseits des Levels (Long: Level − 1 Tick, auf die Zeile abgerundet) liegt in einer aktiven, unberührten Zone | keine Zone getroffen: „nicht erfüllt“ braucht ≥ 2 530 lückenlose 1m-Kerzen → mit Sessiondaten nie belegt, also „nicht auswertbar“ |
| **Heavy Absorption** | `HeavyAbsorptionRule` (Nachbau im privaten Modul; Einstellungen Lookback 100, Faktor 2,0, nur Docht) auf der geschlossenen Signalkerze und den 99 vorangehenden 1m-Kerzen der Session | Marker im Docht in Signalrichtung (Long: unterer Docht, Short: oberer) am 1m-Schluss | weniger als 100 1m-Kerzen der Session vorhanden |

Abweichung zur Tick-Regel, offen genannt: Die Tick-Regel verlangt, dass der HA-Marker nach dem Durchbruch **erscheint** und beim Schluss noch
da ist. Das Erscheinen ist innerhalb der Minute nicht belegbar; hier zählt nur der Zustand am 1m-Schluss. Berührungen von HVN-Zonen
innerhalb der Signalkerze werden aus demselben Grund nicht berücksichtigt (Zonenstand vor der Signalkerze).

## Varianten (je Level)

1. **Preisregel allein** (für das 5m-Level identisch mit V2 „A Fehlausbruch · Ziel 2R“ → Kontrolle, dass dieselben Trades entstehen)
2. **+ Delta**
3. **+ HVN**
4. **+ Heavy Absorption**
5. **Kombination** Delta + HVN + Heavy Absorption (alle erfüllt)

„Daten fehlen“ lässt keinen Einstieg zu; das wird getrennt gezählt, nie als „nicht erfüllt“.

## Ausweis

Je Kandidat eine Kategorie: Signal bestätigt · fachlich verworfen · Daten fehlen · Position bereits offen (oder Close-Out-Fenster) ·
tatsächlich ausgeführt. Jeder Filter wird gegen die Preisregel **desselben Levels** auf denselben Kandidaten verglichen: mehr oder
weniger Netto, zugelassene Trades, vermiedene Verluste, verpasste Gewinne, unbekannte Fälle. Kennzahlen getrennt für London, NY und
beide: Netto nach Kosten, Trades, PF, Max. Drawdown, Erwartungswert je Trade, Kostenstress (2 Ticks).

## Ergebnis des ersten Laufs (nach dem Lauf ergänzt) — `ofv-20261204-174125`

448 Session-Tage (London 228, New York 220), alle Varianten mit denselben Kosten (Gebühr je Seite aus `config/`, Slippage 1 Tick; Stress 2 Ticks),
Ziel 2R. Netto nach Kosten, USD. Kontrolle: `l5-preis` ist mit V2 „A Fehlausbruch · Ziel 2R“ in London und New York identisch.
**Der ganze Zeitraum ist Entwicklung** – Jan–Nov ist kein unabhängiger Schlusszeitraum mehr (siehe V2).

| Variante | London: Trades / Netto | New York: Trades / Netto | Beide: Netto · PF · je Trade |
|---|---|---|---|
| 5m-Level · Preisregel | 2851 / −3816,78 | 2317 / −352,76 | −4169,54 · 0,95 · −0,81 |
| + Delta | 868 / −1644,04 | 646 / −894,38 | −2538,42 · 0,92 · −1,68 |
| + HVN | 489 / −1385,92 | 233 / −1083,24 | −2469,16 · 0,77 · −3,42 |
| + Heavy Absorption | 357 / −569,46 | 254 / −474,12 | −1043,58 · 0,88 · −1,71 |
| Kombination | 3 / −92,34 | 3 / +40,66 | −51,68 (6 Trades) |
| 15-min-Opening-Range (V3) · Preisregel | 173 / +162,06 | 127 / +446,44 | +608,50 · 1,11 · +2,03 (2 Ticks: +404,00) |
| + Delta | 24 / −220,72 | 22 / −362,16 | −582,88 · 0,61 |
| + HVN | 1 / +24,22 | 0 / 0 | +24,22 (1 Trade) |
| + Heavy Absorption | 9 / −23,52 | 5 / −67,90 | −91,42 |
| Kombination | 0 | 0 | 0 |

Lesart:
- 5m-Level, London: Alle drei Filter heben das Netto (Delta +2172,74, HVN +2430,86, HA +3247,32), aber nur, weil sie Trades aus einer verlierenden Basis
  streichen; je Trade wird jede Variante schlechter (−1,34 → −1,60 bis −2,83).
- 5m-Level, New York: Jeder Einzelfilter senkt das Netto (Delta −541,62, HVN −730,48, HA −121,36).
- 15-min-Opening-Range: Jeder Filter senkt das Netto gegenüber der Preisregel (London und New York).
- HVN ist auf diesen Daten fast nie widerlegbar: „nicht erfüllt“ bräuchte 2530 1m-Kerzen Profilverlauf, die Session-Daten liefern nur erfüllt / nicht auswertbar.
- Kein Favorit. Die Varianten sind im Dashboard unter Ergebnisse → „Fehlausbruch – Orderflow am 1m-Schluss“ mit Journal und Replay je Trade abrufbar.
