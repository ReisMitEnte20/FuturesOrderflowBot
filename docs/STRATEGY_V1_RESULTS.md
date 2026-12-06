# Strategie V1 – Ergebnisse auf echten Tick-Sessions (Entwicklung)

> Regel, Kosten und Datentrennung: [STRATEGY_V1_FREEZE.md](STRATEGY_V1_FREEZE.md) (vor den Läufen festgelegt, unverändert).
> Läufe vom 2026-12-04 04:24–04:28 UTC, Dataset `tick-sessions`, Pfad = Paper (`ExecutePaper` → `PaperSessionGate`).

## Daten

| Session | Aufnahme | Status | Verwendung |
|---|---|---|---|
| **London 03.12.2026** | 20261202-225508 / source-1 (MNQZ6, Scale 1, live) | **geeignet**: lückenlos 02:23:57–11:10:17 UTC, Vorlauf 336 min, 660.620 Trades | Entwicklung |
| London 04.12.2026 | 20261204-031839 / source-13 | Aufnahme läuft, Sessionfenster noch nicht erreicht | **Schlussprüfung** (zurückgehalten) |
| New York 27.11.2026 | 20261127-143929 / source-6 | teilweise (nur 14:44–14:55 UTC) | nicht gezählt |
| New York (alle) | – | keine Session mit Rohstrom | **fehlt** |
| 27.11. London, 30.11., Collections (470), Recorder-Fragmente | – | gruppiert / generiert / ≤ 7 min | nicht gezählt |

Doppelte Aufnahmen derselben Session werden im Inventar als „Doppel“ markiert und nicht gezählt.

## Kennzahlen (1 MNQ, Gebühren 0,78 je Trade, 1 Tick Slippage je Fill)

| Variante | Region | Tage | Trades | Netto | PF | Max. DD | Längste Verlustserie | Ø Netto/Trade | Lauf |
|---|---|---|---|---|---|---|---|---|---|
| Basis | London | 1 | 10 | **+149,20** | 2,02 | 50,28 | 1 | +14,92 | `mtf-20261204-042447-ticks-20261203-basis` |
| Basis | New York | 0 | – | – | – | – | – | – | keine geeignete Session |
| HVN + HA | London | 1 | 1 | +44,72 | – (kein Verlust) | 0 | 0 | +44,72 | `mtf-20261204-042456-ticks-20261203-filter` |
| nur HVN (Entw.) | London | 1 | 1 | +44,72 | – | 0 | 0 | +44,72 | `mtf-20261204-042545-ticks-20261203-hvn` |
| nur HA (Entw.) | London | 1 | 4 | −39,12 | 0,53 | 67,06 | 2 | −9,78 | `mtf-20261204-042635-ticks-20261203-ha` |

Gesamt = London (keine NY-Daten). Basis und HVN + HA sind identisch zu den früheren Start-C-Läufen (180631 / 180646) → Paper-Pfad rechnet gleich.

**Robustheit Basis:** ohne besten Trade (+93,72) +55,48; ohne die zwei besten (+93,72, +88,72) −33,24; das gesamte Ergebnis stammt von einem Tag.
**+1 Tick Slippage je Fill (2 Ticks):** Basis +144,70 (PF 1,96, DD 51,28); HVN + HA +45,22. Hinweis: Das Ziel (2R) wird ab tatsächlichem Fill berechnet –
ein schlechterer Fill verschiebt das Ziel mit; Verlierer kosten je 1 USD mehr, Gewinner bringen je 0,50 USD mehr.

## Kandidaten und Filter

37 Ausbrüche in der offenen Session → 14 per 1m bestätigt → 13 4RxV-Signale → 10 Trades (Basis).

| Variante | erfüllt | nicht erfüllt | nicht auswertbar (Vorgeschichte fehlt) | auswertbar von 14 bestätigten |
|---|---|---|---|---|
| HVN + HA | 1 | 10 | 3 | 11 |
| nur HVN | 2 | 0 | 12 | **2** |
| nur HA | 4 | 10 | 0 | 14 |

HVN ist praktisch nicht auswertbar: Der Nachbau braucht den Profilverlauf von 2.530 1m-Kerzen (geladener ATAS-Chart), der Mitschnitt deckt nur 350–500 ab.
„Erfüllt“ ist nur möglich, wenn der Preis in einer bereits bekannten Zone liegt.

Wirkung auf die 10 Basis-Trades (HVN + HA):

| | Trades | Netto |
|---|---|---|
| behalten | 1 | +44,72 |
| Verluste vermieden („nicht erfüllt“, HA) | 2 | −94,56 |
| Gewinne verpasst („nicht erfüllt“, HA) | 5 | +250,60 |
| nur wegen fehlender Daten weggefallen (HVN-Vorgeschichte) | 2 | −51,56 (beide Verlierer) |

„nur HA“ verändert zusätzlich einen Einstieg: Kandidat 91 (Short 10:42:31, −32,28) wird genommen, weil die Basis-Position #90 dort nicht offen ist.

## Entscheidung (nach der vorab festgelegten Regel)

- **Basis V1: als Nächstes unverändert auf Paper beobachten.** Erfüllt die Freeze-Kriterien (nach Kosten positiv, ohne besten Trade positiv, mit 2 Ticks positiv).
  Das ist **kein** Edge-Nachweis: 1 Session, 10 Trades, ohne die zwei besten Trades negativ, keine NY-Daten.
- **Filter-Auswahl: Daten reichen noch nicht** (< 30 Trades je Variante; HVN nicht auswertbar).

## Fehlende Datenarten

1. **New York mit Rohstrom:** ATAS-Live-Mitschnitt mit einem Chart in Tickgröße 0,25 (Scale 1), lückenlos ab ≥ 10 min (besser 8 h) vor 09:30 ET bis 11:55 ET.
2. **HVN-Vorgeschichte:** ≥ 2.530 1m-Kerzen (~42 h) lückenloser Rohstrom vor der Session – oder die HVN-Zonen direkt aus ATAS mitschreiben.
3. **Menge:** ≥ 30 Trades je Variante (Basis ≈ 3 weitere Sessions, HVN + HA bei ~1 Trade/Session ≈ 30 Sessions).

Vor Live mit echtem Geld (separate Entscheidung): Paper-Fills gegen das Fillmodell vergleichen; feste Positions-, Tagesverlust- und Abschaltgrenzen
(`research-sim` begrenzt den Tagesverlust nicht).
