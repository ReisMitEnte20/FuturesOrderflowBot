# Studie 40 – Nachtrag: Hält eine POI-Zone, wenn der Tageskontext passt? (DEV, beschreibend)

Frage des Nutzers (26.12.2026): „Ist die POI-Zone wirklich valid, wenn wir heute bärisch sind?"

**Grundlage:**
- Die schon benutzte DEV-Tabelle von Studie 40: 878 Tage, 263.224 Ereignisse, 2021-01 bis 2024-06.
- Keine neuen Daten, keine Handelsregel, keine Auswahl.
- Im Register als `POSTHOC-CONTEXT-TABLE` eingetragen.

## Methode

- **LEVEL-Ereignis:** erste Berührung einer POI-Linie nach Annäherung, Einstieg 100 ms danach.
  - POI-Linien: PDH, PDL, PDC, ONH, ONL, Eröffnung, IBH, IBL, VWAP, Vortages-POC/VAH/VAL, Overnight-POC.
  - Gemessen wird brutto in Ticks in Annäherungsrichtung nach 5, 15 und 30 min: **+ = die Zone bricht, − = die Zone hält (Abprall).**
- **Kontext:** „mit" heißt, der Preis kommt in Richtung des Kontexts an die Zone. Kontexte: Tag seit Eröffnung, Vortagesschluss, VWAP-Seite, 30-min-Momentum, Partnermarkt.
  - **„Gegen Tag" ist also der Rücksetzer in eine Zone an einem Trendtag, genau die Frage.** Beispiel: Tag bärisch, Preis steigt an einen Widerstand. Der Abprall-Trade wäre Short, also mit dem Tag.
- Eine Position je Familie und Instrument. t aus Tagessummen. Kosten je Runde: MNQ 4 Ticks, MES 2,8 Ticks.

## Ergebnis

Alle POI-Arten zusammen, eine Position, brutto Ticks (MNQ / MES):

| Kontext | Seite | 5 min | 15 min | 30 min |
|---|---|---|---|---|
| Tag seit Eröffnung | mit | +0,50 / −0,03 | +2,14 / +0,09 | +3,07 / +0,86 |
| Tag seit Eröffnung | **gegen** | −0,11 / +0,13 | +1,72 / −0,12 | +1,14 / +0,45 |
| Vortagesschluss | mit | −1,73 / +0,08 | −1,28 / −0,44 | −3,17 / −0,01 |
| Vortagesschluss | gegen | +2,21 / +0,02 | +4,58 / +0,42 | +5,93 / +0,93 |

- **Die Zone hält im passenden Tageskontext nicht.**
  - Der Abprall-Trade beim Rücksetzer an einem Trendtag (Zeile „gegen", Vorzeichen umgedreht) bringt brutto MNQ −1,7 bis +0,1 Ticks und MES −0,45 bis +0,13 Ticks.
  - Nach Kosten verliert er klar.
  - Eher läuft der Rücksetzer leicht durch die Zone.
- **Gegen den Vortagesschluss laufen Berührungen eher weiter:** MNQ +4,6 Ticks nach 15 min (t 2,7), MES nur +0,4. Das liegt unter den Kosten.
- **VWAP-Seite, Partnermarkt und 30-min-Momentum ändern das Bild nicht.** Kontext verschiebt die Erwartung um höchstens 1–2 Ticks MES; die Kosten liegen bei 2,8.
- **Breite Suche, kaum Treffer:**
  - Geprüft wurden 678 Zellen: 24 Gruppen, 5 Kontexte, 2 Seiten, 3 Dauern, jeweils für beide Märkte.
  - Nur 9 Zellen sind in beiden Märkten gleichgerichtet mit |t| > 2, die meisten davon negativ (SMT).
  - Netto positiv in beiden Märkten ist genau eine Zelle: PDH-Bruch in Richtung des 30-min-Momentums, 30 min, MNQ +15,9 / MES +3,9 Ticks brutto. Bei 678 Zellen liegt das im Rahmen des Zufalls.
  - VAL hätte dafür etwa 105 Trades, der erwartete t läge bei etwa 0,5. VAL könnte die Zelle weder bestätigen noch verwerfen, deshalb kein VAL-Antrag.

## Einordnung

- „POI + passender Tageskontext" ist auf NQ/ES mit Marktorders keine Kante. Weder Abprall noch Bruch kommen über die Kosten, auch nicht im passenden Kontext.
- Das bestätigt Studie 30 (Kontext-Atlas), Studie 38 (Ereignisse 3–5-mal kleiner als die Kosten) und Studie 40 (Modell).
- Rohdaten: `A:/FOB-Data/_state/research/study40/dev` (nicht im Repo).
