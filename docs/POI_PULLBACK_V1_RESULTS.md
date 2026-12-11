# POI-Pullback V1 — Ergebnis (2026-12-10)

Regeln (vor dem Lauf festgelegt, danach nicht verändert): [POI_PULLBACK_V1_RULES.md](POI_PULLBACK_V1_RULES.md).
Handel: 1 MNQ, Stop 1 Tick jenseits des Rücksetzer-Extrems, Ziel 50 Ticks, Fees aus dem Profil, 1 Tick Slippage, Stresstest 2 Ticks.

## Pfad T — echte Ticks (London 03.12., 4RxV-Ausführung, 1m-Ort, 5m-Kontext)

Läufe: `mtf-20261210-012328-ticks-20261203-pp-basis` (nur Preisbruch), `…-012339-…-pp-voll` (Hauptmodell), `…-012350-…-pp-basis-slip2`, `…-012400-…-pp-voll-slip2`.

| Stufe | Anzahl |
|---|---|
| POI-Kontakte | 22 |
| Rücksetzer begonnen | 16 |
| Preisbrüche | 1 (#159) |
| Hauptmodell-Signale | 0 |

#159: „Long verworfen: Hoch 27407,75 gebrochen, keine wirksame Absorption.“ Das Delta erfüllte die Bedingung (130 ≥ 56,7), eine Divergenz wurde protokolliert.
Baseline: 1 Trade, −13,78 USD (bei 2 Ticks −14,78), Stop 23 Ticks. Die meisten Kandidaten verfallen auf 4RxV an der 4. Gegenkerze oder durch einen Strukturbruch.
Mit einer Session ist dieser Pfad nur ein Nachweis, dass die Mechanik funktioniert. Eine Statistik ist damit nicht möglich.

## Pfad M — 448 Sessions, 1m-Näherung (`pp1-20261210-012411`)

Trichter: 32.590 Kontakte → 20.170 Rücksetzer → davon verfallen:

| Verfallsgrund | Anzahl |
|---|---|
| Zone durchbrochen | 9.646 |
| 4. Gegenkerze | 2.795 |
| Strukturbruch | 12.966 |
| Zeit/Daten/Session | 264 |

Danach: 6.919 Preisbrüche → 618 mit Absorption, 2.351 mit starkem Deltaflip, 4.687 nicht auswertbar → **203 Hauptmodell-Signale**.

| Modell | Trades | W/L | Netto 1 Tick | Ø/Trade | Max DD | Netto 2 Ticks |
|---|---|---|---|---|---|---|
| Baseline – alle Preisbrüche | 6.614 | 3.571/3.043 | −14.725,92 | −2,23 | 14.930,32 | −21.339,92 |
| Baseline – nur auswertbare | 2.031 | 983/1.048 | −4.884,18 | −2,40 | 5.200,36 | −6.915,18 |
| Hauptmodell – dieselben Kandidaten | 189 | 101/88 | −1.190,92 | −6,30 | 1.319,84 | −1.379,92 |
| Baseline – Konto, max. 1 Position | 5.454 | 3.028/2.426 | −13.074,12 | −2,40 | 13.275,90 | −18.528,12 |
| Hauptmodell – Konto, max. 1 Position | 187 | 100/87 | −1.195,36 | −6,39 | 1.324,28 | −1.382,36 |

Das Hauptmodell verwirft 882 Gewinner und 960 Verlierer der auswertbaren Baseline.

**Woran es scheitert:** Schon die Baseline ist nach Kosten negativ. Der Stop am Rücksetzer-Extrem liegt im Median bei 65 Ticks, das Ziel bei 50 Ticks, sodass die Trefferquote die Kosten nicht trägt.
*Korrektur 2026-12-10 (Diagnose):* Die 65 Ticks sind der Median der **Baseline über alle 6.614 Trades**. Im Hauptmodell (189 Trades) liegt der Median bei **88 Ticks**.
Davon entfallen im Median 70 Ticks auf Stop bis Triggerlinie und 16 Ticks auf Linie bis Minuten-Fill. Siehe [POI_PULLBACK_V1_DIAGNOSE.md](POI_PULLBACK_V1_DIAGNOSE.md).
Absorption und Deltaflip verbessern das nicht: Ø pro Trade −6,30 statt −2,40 auf denselben Kandidaten.
Varianten wurden bewusst nicht ergänzt (Vorgabe: bei negativem Ergebnis keine ungefragten Varianten).

## Verlässlich vs. Annahme

- **Verlässlich:**
  - Tick-Reihenfolge, 4RxV-Bau, der Bruch ≥ 1 Tick, Gegenkerzen und Fill im Tick-Pfad.
  - 1m-OHLC/Footprint-Delta und Kosten aus dem Profil im Minutenpfad.
- **Annahme:**
  - Heavy Absorption ist ein Nachbau (Näherung).
  - Im Minutenpfad sind Bruch und Delta erst am Kerzenschluss bekannt; der Fill erfolgt am nächsten Open, und bei Stop und Ziel in derselben Minute zählt der Stop zuerst.
  - Die Footprint-Reihenfolge innerhalb der Minute ist generiert.

## Fehlende Daten

- 07.12. und die Screenshot-Zeitpunkte: Es gibt keine Tick-Aufnahme, der Mitschnitt beginnt um 21:23 UTC.
- Nur eine Tick-Session (London 03.12.).
- 4.687 Brüche sind nicht auswertbar: Heavy Absorption braucht 100 1m-Kerzen derselben Session.
- 12 Minuten ohne Footprint.
