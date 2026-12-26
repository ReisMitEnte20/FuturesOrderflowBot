# Studie 40 – Ergebnis (DEV, Walk-forward): Kontext-Modell über alle Orderflow- und POI-Ereignisse

Protokoll `STUDY40_PROTOKOLL.md` (STUDY40-v1, eingefroren 26.12.2026 05:55 UTC, Commit `067b33a9`), Lauf am 26.12.2026.

## Kurz

**Gate nicht bestanden, keine Haltedauer gewählt, VAL nicht geöffnet.** Das Kontext-Modell verliert in allen drei Haltedauern. Es schlägt den Zufalls-Benchmark nicht signifikant und ist in keinem Halbjahr stabil positiv.

- **Daten:** 878 DEV-Tage, 263.224 Ereignisse:
  - LEVEL 77.288, RECLAIM 49.145, ABSTOP 31.857, LAG 24.544, BURST 22.740, ABSORB 18.017
  - VWEXT 13.471, VWAPX 13.358, SMT 7.115, DIVERGE 3.391, IBX 2.298
- **Walk-forward** (Testhalbjahre 2022H1–2024H1, 1 MNQ + 1 MES, 0,50 USD je Seite, 1 Tick Slippage):

| Haltedauer | Trades | USD/Tag | Tages-t | MNQ | MES | Halbjahre > 0 | doppelte Kosten | Benchmark p |
|---|---|---|---|---|---|---|---|---|
| 5 min | 10.258 | −33,20 | −3,85 | −13.876 | −6.444 | 0 von 5 | −43.655 | 0,23 |
| 15 min | 12.244 | −44,68 | −3,77 | −11.715 | −16.032 | 0 von 5 | −58.094 | 0,30 |
| 30 min | 10.070 | −24,65 | −1,71 | −4.818 | −10.514 | 1 von 5 | −41.746 | 0,09 |

- **Lineares Vergleichsmodell (Ridge):** ebenfalls negativ, mit Tages-t −4,8 / −4,6 / −3,9. Das Boosting ist etwas weniger schlecht, aber nicht gut.
- **Register:**
  - 3 Modell-Läufe und 3 Ridge-Läufe (`development`).
  - Dazu 6 nachträgliche, beschreibende ABSORB-Prüfungen (siehe unten).
  - Stand: 127 Strategien, 213 Konfigurationen, 223 Läufe.

## Was das Modell gelernt hat

- **Wichtigste Merkmale** in allen Halbjahren: Lage zum Vortagesschluss, Gap, Uhrzeit, ATR/Preis, 60-s-Volumen, Wochentag. Die Merkmale sind über die Halbjahre stabil, aber es sind **Tagesmerkmale**.
- **Orderflow-Merkmale** (Delta, Kerzenextrem-Delta, Confluence) erscheinen kaum unter den ersten sechs.
- **Dezile:** Das Netto steigt im obersten Dezil leicht, ist aber nur bei 30 min knapp über null (+0,20 USD je Ereignis, ohne Positionsgrenze). Für einen Handel nach Kosten reicht die Rangfolge nicht.
- **Aufteilung:** Long und Short, CONT und REV, hohe und niedrige Volatilität sind alle negativ. Kein Teilbereich trägt.

## Brutto je Familie ohne Modell (Ticks in Ereignisrichtung, alle Ereignisse, ohne Positionsgrenze)

| Familie | 5 min | 15 min | 30 min |
|---|---|---|---|
| ABSORB | +1,86 | +3,82 | +2,35 |
| LAG | +2,83 | +1,44 | −1,02 |
| VWAPX | −0,53 | +2,49 | +2,10 |
| LEVEL | +0,35 | +1,30 | +1,04 |
| ABSTOP (Grünauer) | −0,39 | −0,32 | +0,40 |
| RECLAIM (gescheiterte Auktion) | −0,28 | −1,51 | −1,02 |
| SMT | −1,81 | −0,79 | +0,32 |

**Nachträgliche Prüfung von ABSORB** (beschreibend, auf schon benutzten DEV-Daten, im Register):

- Getestet wurde jedes ABSORB-Ereignis mit der Richtung, eine Position je Instrument.
- **MES:** brutto nur 0,2–0,8 Ticks je Trade gegen 2,8 Ticks Kosten; jedes Jahr negativ (t −6,7 / −4,7 / −2,6).
- **MNQ:** ebenfalls negativ.
- Die hohen Werte je Ereignis kommen aus gehäuften, überlappenden Ereignissen. Für eine Folgestudie reicht das nicht.

## Einordnung

- **Kontext allein schafft keinen Vorteil:** Die Kombination aus elf Ereignisfamilien, 13 POI-Arten und 76 Kontextmerkmalen bringt nach Kosten keinen Vorteil. Damit ist die Kernidee „Orderflow-Signal + Tageskontext" auf NQ/ES mit Marktorders und 100 ms Latenz im Walk-forward widerlegt. Das gilt jedenfalls in der hier gebauten, vorab festgelegten Form.
- **Grünauers Muster** (Delta oben positiv, Kerze rot, am 30-min-Hoch) hat brutto praktisch keine Richtung. Das stimmt mit Studie 34 überein (PF 0,72).
- **Die gescheiterte Auktion läuft eher nicht weiter:** Nach der Rückeroberung setzt sich der Ausbruch leicht fort. Das bleibt aber unter den Kosten.
- **Für einen Vorteil fehlt vermutlich eine andere Datenart oder Ausführung:**
  - Orderbuch/DOM, etwa für passive Füllungen und OFI.
  - Optionsdaten (Gamma).
  - Bessere Ausführung als Marktorder plus 1 Tick.
