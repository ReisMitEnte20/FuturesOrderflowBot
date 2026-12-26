# Studie 38 – Ergebnis (DEV): Normierte Orderflow-Ereignisse auf NQ und ES

Protokoll `STUDY38_PROTOKOLL.md` (STUDY38-v1, eingefroren 26.12.2026 04:53 UTC, Commit `ac6f0953`), DEV-Lauf am 26.12.2026. Alle 878 gemeinsamen DEV-Tage wurden gerechnet. Die ersten 20 Tage sind Vorlauf.

## Kurz

**Kein Kandidat.** Die vorab festgelegte Auswahl auf DEV-A findet nichts. Laut Protokoll endet die Studie ohne Bestätigung und ohne Test, 2019/2020 bleiben unberührt.

- **Zulässig auf DEV-A** (mindestens 150 Trades, auf MNQ und MES jeweils positiv): **0 von 56**.
- **Gepoolt positiv auf DEV-A:** nur 2 von 56, beide nur durch MNQ getragen, ES jeweils negativ.

| Bester gepoolter Kandidat | Trades | USD je Tag | Tages-t | MNQ | MES |
|---|---|---|---|---|---|
| BURST · 30 min · mit Richtung | 3.667 | +6,31 | 0,49 | +4.535 | −1.577 |
| LAG · 30 min · mit Richtung | 2.123 | +2,40 | 0,28 | +2.545 | −1.544 |

- Die Gegenrichtung (REV) verliert deutlich, etwa BURST · 30 min −49 USD/Tag (t −3,8).
- **DEV-B, beschreibend nach der Auswahl:** Alle 56 Kandidaten sind negativ. Der beste liegt bei t −0,45.
- **Register:** Alle 56 Kandidaten sind mit ihrem DEV-A-Ergebnis protokolliert (`development`). Damit stehen dort 124 Strategien und 192 Läufe.

## Warum: Das Signal ist kleiner als die Kosten

**Brutto-Ticks je Trade** in Ereignisrichtung, ohne Slippage und Gebühr, über ganz DEV (beschreibend):

| Ereignis | Dauer | MNQ | MES | Lesart |
|---|---|---|---|---|
| SMT (Partner bestätigt nicht) | 2 min | −1,8 (t −2,1) | −0,6 (t −3,3) | leichte Umkehr |
| SMT | 5 min | −2,9 (t −2,2) | −0,7 (t −2,4) | leichte Umkehr |
| DIVERGE (Delta-Divergenz) | 2 min | −2,3 (t −1,3) | −0,9 (t −3,5) | leichte Umkehr |
| ABSORB (Absorption) | 5 min | −0,7 | +0,8 (t 2,7) | ES läuft mit den Aggressoren weiter, also nicht wie die Absorptionsthese erwartet |
| VWAPX | 15 min | +6,5 (t 2,1) | −0,1 | nur MNQ |
| **Kosten je Trade** | | **4,0** | **2,8** | 2 Ticks Slippage + 2 × 0,50 USD |

- **Messbar, aber zu klein:** Auf 2–5 Minuten steckt in den Ereignissen eine messbare Information von etwa 0,6–3 Ticks. Ein Handel mit Marktorder kostet aber 3–5-mal so viel.
- **Über 15–30 Minuten** liegt nur MNQ teils über den Kosten (VWAPX, BURST, LAG). Das wiederholt sich auf ES nicht und ist bei 112 Vergleichen nicht belastbar.
- **Normierte Schwellen** liefern genug Ereignisse: 0,8–8,9 je Tag und Instrument.
  - Am Mangel an Ereignissen lag es also nicht.
  - Auch 2019/2020 würden nun reichlich Trades liefern. Der Test wurde trotzdem nicht geöffnet, weil die Auswahl nichts ergab.

## Einordnung

- Studie 38 bestätigt mit breiter Familie und sauberer Normierung, was die Studien 17–33 einzeln zeigten. Absorption, Delta, Divergenz, VWAP und ES/NQ-Bestätigung tragen beim Scalping mit Marktorders nach Kosten keinen Vorteil.
- **Die eigentliche Grenze sind die Kosten, nicht die Signalsuche.** Hebel, die ehrlich bleiben:
  1. **Passive Ausführung** (Limit statt Markt) spart Slippage, braucht aber echte Orderbuchdaten für Warteschlange und Füllung. Der DOM-Rekorder sammelt sie erst ab jetzt.
  2. **Längere Haltedauer bei wenigen Trades:** Die Kosten sind dann klein gegen die Bewegung. Bisher am besten war S35 (DEV bestanden, 2019/2020 nicht).
  3. **Neue, unbenutzte Testdaten:** VAL (Freigabe nötig) oder Forward.
