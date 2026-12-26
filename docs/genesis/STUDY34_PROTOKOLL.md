# Studie 34 – Grünauer-Kernsetup: gescheitertes Hoch über dem Vortageshoch im ES, Handel im NQ (eine Hypothese)

Version STUDY34-v1. Eingefroren vor dem ersten Lauf, zusammen mit `research/genesis-engine/study34.py` und `test_study34.py`.

## Anlass

- Der Nutzer will Grünauers Handelsweise testen und NQ und ES zusammen nutzen.
- Grünauers eigene Beschreibungen (öffentliche Instagram-Texte, 14.–21.12.2026):
  - Er liest den **ES** und handelt den **NQ**: „Im ES … am aktuellen Tageshoch die Kaufaggression absorbiert … im Nasdaq genutzt.“
  - Ort: neues Tageshoch **über dem Vortageshoch**, meist kurz nach Kassaeröffnung (09:38–10:10 ET).
  - Danach Short, Ziel etwa der ES-POC, Stopp über dem Hoch, Haltedauer 0,5–3 min.
- Studie 33 hat zuvor gezeigt, dass die IB-Richtungsidee keine Restbewegung nach 10:30 trägt. Sie wird nicht getestet.

## Abgrenzung

- **Genau eine Hypothese (H34)**, ein Hauptausstieg (R2), ein DEV-Gate, ein einmaliger Test.
- DEV 01.01.2021–30.06.2024 (Hälften DEV-A 2021–2022, DEV-B 01.01.2023–30.06.2024).
- Test nur bei bestandenem Gate, genau einmal: Y2019 (06.05.–31.12.2019, Zweck `robustness`) und Y2020 (Zweck `stress`).
- VAL, FINAL, CMP und FWD bleiben zu. Kein Antrag auf VAL in dieser Studie.
- Keine Orders, keine Live-Anbindung. Nur Forschung.

## Hypothese H34

> Macht ES zwischen 09:35 und 10:30 ET ein neues RTH-Tageshoch über dem RTH-Vortageshoch und scheitert es dort, bringt ein MNQ-Short im Mittel ein **positives Netto-R** nach 0,50 USD Gebühr je Seite und 1 Tick Slippage je Seite. Gespiegelt am Tief unter dem Vortagestief (Long).

„Scheitert“ heißt (alle Abstände in ES-Ticks):

1. **Versuch:** Ein ES-Trade setzt ein neues RTH-Hoch H (Hoch seit 09:30) mit H > Vortageshoch. Zeit in [09:35, 10:30). Ein weiterer Versuch zählt erst, wenn sein Hoch mehr als 2 Ticks über dem letzten Versuch liegt.
2. **Absorption (Stillstand):** In den 60 s ab dem Versuch handelt kein Trade über H + 2. Die Käufer schaffen also keinen Fortschritt.
3. **Übernahme:** Im Fenster [t + 60 s, t + 180 s) ist der erste Trade mit Preis ≤ Fensterhoch − 4 **und** negativem Aggressor-Delta seit dem Versuch die Entscheidung.
4. **Ungültig**, sobald vor der Entscheidung ein Trade über H + 2 liegt (Ausbruch).

Die Entscheidung nutzt nur Trades bis zum Entscheidungstrade.

**Vortageshoch/-tief:** RTH 09:30–16:00 des vorherigen Handelstags (Kalender `study7`), nur im selben ES-Kontrakt (`rollguard`). Sonst kein Handel an diesem Tag (fail closed).

## Ausführung (NQ)

- **Einstieg:** MNQ am letzten NQ-Trade bis zur ES-Entscheidung. Die Ausführung übernimmt `study14.execute` (Tick-Engine, 100 ms Latenz, 1 Tick Slippage je Seite, 1 Kontrakt, Glattstellung zum Sessionende).
- **Stop:** 4 Ticks hinter dem NQ-RTH-Extrem bis zur Entscheidung (Short: Hoch + 4).
  - Stopabstand 4–100 NQ-Ticks (100 = 25 Punkte, Grünauers größte sichtbare Stopps).
  - Dafür wird `study14.DIST_MAX` **nur im Prozess** auf 100 gesetzt. Kein Kandidat außerhalb dieser Spanne.
- **Hauptausstieg R2:** Ziel 2R, höchstens 30 min (`study14`).
- **Beschreibend:** R1, T5 (5 min), T60 (60 min).
- **Höchstens eine Position:** Alle Kandidaten eines Tages laufen nacheinander. Ein Kandidat während einer offenen Position verfällt, höchstens 15 Trades je Tag (`study14`).
- **Kosten:**
  - Gebühr 0,50 USD je Seite und Kontrakt aus `config/propfirms/lucidflex-21d.json` (`feePerSideUsd`, Quelle Lucid Support).
  - Tickwert MNQ aus `config/instruments/mnq.example.json`.
  - Frühere Studien bleiben unverändert bei 0,39 USD. Die Reproduzierbarkeit bleibt also erhalten.

## Messgröße und Gate

**Netto-R je Trade** = Netto-USD / (Stopabstand in Ticks × Tickwert).

**Tages-t:** Netto-R je Kalendertag summiert (nur Tage mit Trade), dann t = Mittel / (Standardabweichung / √Tage). Trades desselben Tages hängen zusammen, deshalb zählt der Tag.

**DEV-Gate H34** (alle Bedingungen müssen gelten, Hauptausstieg R2):

1. mindestens 100 Trades in DEV;
2. mittleres Netto-R > 0 in DEV-A **und** in DEV-B;
3. Tages-t über DEV ≥ 2,0.

**Test** (nur bei bestandenem Gate, einmal, gepoolt Y2019 + Y2020): Er besteht bei mittlerem Netto-R > 0 **und** Tages-t ≥ 1,65. Jahre, Seiten und Ausstiege werden nur beschrieben.

Das Gate wird mit Ergebnis im Forschungsregister protokolliert (`development`). Der Test wird je Block protokolliert (`robustness` / `stress`), auch bei Misserfolg.

## Beschreibend (kein Gate, keine Auswahl)

- Short gegen Long. Grünauer handelt fast nur Short.
- Je Jahr.
- Ausstiege R1, T5, T60.
- Kaufvolumen am Hoch im 60-s-Fenster (Aggressor-Käufe bei Preis ≥ H − 2), in Terzilen mit Grenzen aus DEV-A.

## Machbarkeit vor dem Einfrieren (nur Ereigniszahlen, keine Ergebnisse)

- Gezählt wurde DEV 01–06/2022 (124 Tage, 118 mit Vortagesextrem).
- **Erster Entwurf** mit Volumenschwelle (Kaufvolumen am Hoch ≥ P90 der Minuten-Kaufvolumina der 20 Vortage): 0 Setups.
  - Auch relativ zu allen Versuchen lag das Volumen am Hoch bei gescheiterten Hochs fast nie über dem Median: 0,7 % von 268.
  - Hohes Volumen am Hoch geht meist mit einem echten Ausbruch einher.
  - Die Absorption wird deshalb über den Stillstand gemessen. Das Volumen wird nur beschrieben.
- **Endfassung:** 2,46 Setups je Tag, an 70 von 118 Tagen mindestens eins, 48 % Short.
- Kein Trade und kein Ergebnis wurde vor dem Einfrieren berechnet.

## Grenzen

- Grünauers Footprint-Lesart (große Zahlen in einzelnen Zellen) wird nicht nachgebaut, nur Ort, Stillstand und Übernahme. Seine Ausstiege (ES-POC) werden durch R2 ersetzt.
- Sechs öffentliche Tage eines Kursanbieters, kein geprüftes Konto. Die Hypothese beruht auf seiner Beschreibung, nicht auf seinem Erfolg.
- ES-Daten liegen erst ab 06.05.2019 vor. Der Test umfasst daher 2019 nur ab Mai.
