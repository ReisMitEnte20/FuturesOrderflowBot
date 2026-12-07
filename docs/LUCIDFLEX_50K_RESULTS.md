# LucidFlex 50K – Ergebnisse der historischen Challenge-Simulation


> **Nachtrag 2026-12-07 (Intelligent Trader V1):** Diese Zahlen sind 20/20 reproduziert. Die „unsicheren“ 55 Verluste bei A · 4 MNQ sind 2 Ereignisse (13.05. #6115, 15.07. #8988) mit **sicher** erlittenem offenen Verlust bei < 130 USD Puffer – keine Kerzenartefakte. B überstand sie, weil D9 vorher Verlusttrades ausließ. Details und neue Szenarien: [LUCIDFLEX_INTELLIGENT_TRADER.md](LUCIDFLEX_INTELLIGENT_TRADER.md).

Lauf `lucid-20261207-000539` (2026-12-07). Strategie: NY POC V1 aus dem V2-Standardlauf `ofv2-20261206-201634`. 231 Handelstage, 02.01.2026 – 24.11.2026.
Je Variante × Größe × Slippage × Modus gibt es 231 Startdaten mit je einem neuen 50K-Konto: 2 × 5 × 3 × 2 × 231 = **13.860 simulierte Konten**.
Kontrolle: A · 1 Tick = 142 Trades / 3.880,74 USD (= Benchmark V1). Gebühren: 0,39 USD/Seite (Beispielwert aus `config/fees`).
Regeln, Quellen und Annahmen: [LUCIDFLEX_50K_RULES.md](LUCIDFLEX_50K_RULES.md). Dashboard: `http://127.0.0.1:5899/backtesting?view=results&lf=lucid-20261207-000539`.

> **Die Startdaten überlappen und teilen dieselben Trades. Sie sind statistisch nicht unabhängig.**
> Die Zählungen beschreiben **diese eine Historie**. Sie sind **keine Wahrscheinlichkeit**, eine künftige Challenge zu bestehen.
> Größen 1–5 MNQ sind feste Forschungsszenarien, keine Empfehlung und keine übernommene Risikoeinstellung.

**Verlustprüfung:**
- „offen“ prüft DLL/MLL intraday mit dem größten offenen Verlust (MAE) je Trade. Das ist konservativ.
- „realisiert“ prüft nur geschlossene Trades.
- Lucid dokumentiert nicht, welche der beiden Varianten gilt.
- „unsicher“ bedeutet: Nur der offene Verlust löst die Verletzung aus.

## Ergebnistabellen

#### Slippage 1 Tick · Verlustprüfung „offen“

| Variante · Größe | bestanden | verloren (davon unsicher) | unvollständig | Ø HT bis Bestehen (Median) | Ø Kalendertage | Consistency verzögert / offen | Ø DLL-Treffer | Median min. Abstand MLL | Funded gestartet | Funded verloren | mit ≥ 1 Auszahlung | Ø Auszahlungen | Ø Trader-USD | 5 Auszahlungen |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| A · 1 MNQ | 128/231 | 0 (0) | 103 | 55,6 (58) | 155 | 0 / 0 | 0,0 | 1.463 | 128 | 0 | 0 | 0,0 | 0 | 0 |
| A · 2 MNQ | 162/231 | 0 (0) | 69 | 32,6 (33) | 90 | 0 / 38 | 0,0 | 991 | 162 | 40 | 140 | 1,4 | 1.133 | 0 |
| A · 3 MNQ | 184/231 | 0 (0) | 47 | 24,9 (21) | 72 | 117 / 23 | 0,0 | 905 | 184 | 16 | 162 | 2,2 | 2.318 | 0 |
| A · 4 MNQ | 151/231 | 55 (55) | 25 | 17,5 (15) | 48 | 72 / 6 | 0,1 | 835 | 151 | 11 | 109 | 1,8 | 2.231 | 0 |
| A · 5 MNQ | 119/231 | 89 (62) | 23 | 12,9 (12) | 34 | 48 / 13 | 0,3 | 687 | 119 | 8 | 90 | 1,8 | 2.448 | 0 |
| B · 1 MNQ | 129/231 | 0 (0) | 102 | 54,2 (58) | 152 | 0 / 0 | 0,0 | 1.548 | 129 | 0 | 0 | 0,0 | 0 | 0 |
| B · 2 MNQ | 162/231 | 0 (0) | 69 | 30,3 (31) | 86 | 0 / 38 | 0,0 | 1.192 | 162 | 10 | 142 | 1,7 | 1.376 | 0 |
| B · 3 MNQ | 184/231 | 0 (0) | 47 | 23,2 (21) | 69 | 100 / 23 | 0,0 | 1.049 | 184 | 1 | 162 | 2,5 | 2.612 | 0 |
| B · 4 MNQ | 206/231 | 0 (0) | 25 | 20,1 (18) | 59 | 117 / 6 | 0,0 | 903 | 206 | 9 | 171 | 2,5 | 3.060 | 0 |
| B · 5 MNQ | 153/231 | 53 (53) | 25 | 16,6 (14) | 49 | 83 / 13 | 0,1 | 709 | 153 | 24 | 113 | 1,9 | 2.683 | 0 |

#### Slippage 1 Tick · Verlustprüfung „realisiert“

| Variante · Größe | bestanden | verloren (davon unsicher) | unvollständig | Ø HT bis Bestehen (Median) | Ø Kalendertage | Consistency verzögert / offen | Ø DLL-Treffer | Median min. Abstand MLL | Funded gestartet | Funded verloren | mit ≥ 1 Auszahlung | Ø Auszahlungen | Ø Trader-USD | 5 Auszahlungen |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| A · 1 MNQ | 128/231 | 0 (0) | 103 | 55,6 (58) | 155 | 0 / 0 | 0,0 | 1.532 | 128 | 0 | 0 | 0,0 | 0 | 0 |
| A · 2 MNQ | 162/231 | 0 (0) | 69 | 32,6 (33) | 90 | 0 / 38 | 0,0 | 1.064 | 162 | 3 | 140 | 1,6 | 1.355 | 0 |
| A · 3 MNQ | 184/231 | 0 (0) | 47 | 24,9 (21) | 72 | 117 / 23 | 0,0 | 1.010 | 184 | 0 | 162 | 2,3 | 2.442 | 0 |
| A · 4 MNQ | 206/231 | 0 (0) | 25 | 21,5 (19) | 62 | 117 / 6 | 0,0 | 1.031 | 206 | 11 | 171 | 2,3 | 2.923 | 0 |
| A · 5 MNQ | 170/231 | 38 (0) | 23 | 18,4 (15) | 51 | 99 / 13 | 0,5 | 895 | 170 | 8 | 141 | 2,2 | 3.107 | 0 |
| B · 1 MNQ | 129/231 | 0 (0) | 102 | 54,2 (58) | 152 | 0 / 0 | 0,0 | 1.617 | 129 | 0 | 0 | 0,0 | 0 | 0 |
| B · 2 MNQ | 162/231 | 0 (0) | 69 | 30,3 (31) | 86 | 0 / 38 | 0,0 | 1.248 | 162 | 6 | 142 | 1,8 | 1.400 | 0 |
| B · 3 MNQ | 184/231 | 0 (0) | 47 | 23,2 (21) | 69 | 100 / 23 | 0,0 | 1.185 | 184 | 0 | 162 | 2,5 | 2.620 | 0 |
| B · 4 MNQ | 206/231 | 0 (0) | 25 | 20,1 (18) | 59 | 117 / 6 | 0,0 | 1.031 | 206 | 3 | 171 | 2,6 | 3.220 | 6 |
| B · 5 MNQ | 206/231 | 0 (0) | 25 | 19,5 (17.5) | 57 | 136 / 13 | 0,0 | 895 | 206 | 7 | 184 | 2,6 | 3.655 | 0 |

#### Slippage-Sensitivität (bestanden / verloren · Funded verloren)

| Variante · Größe | Modus | 1 Tick | 2 Tick | 3 Tick |
|---|---|---:|---:|---:|
| A · 1 MNQ | offen | 128 / 0 · 0 | 123 / 0 · 0 | 122 / 0 · 0 |
| A · 1 MNQ | realisiert | 128 / 0 · 0 | 123 / 0 · 0 | 122 / 0 · 0 |
| A · 2 MNQ | offen | 162 / 0 · 40 | 157 / 0 · 1 | 157 / 0 · 1 |
| A · 2 MNQ | realisiert | 162 / 0 · 3 | 157 / 0 · 0 | 157 / 0 · 0 |
| A · 3 MNQ | offen | 184 / 0 · 16 | 184 / 0 · 30 | 184 / 0 · 24 |
| A · 3 MNQ | realisiert | 184 / 0 · 0 | 184 / 0 · 30 | 184 / 0 · 24 |
| A · 4 MNQ | offen | 151 / 55 · 11 | 151 / 55 · 48 | 150 / 56 · 49 |
| A · 4 MNQ | realisiert | 206 / 0 · 11 | 206 / 0 · 27 | 161 / 45 · 33 |
| A · 5 MNQ | offen | 119 / 89 · 8 | 119 / 89 · 29 | 119 / 89 · 29 |
| A · 5 MNQ | realisiert | 170 / 38 · 8 | 145 / 63 · 16 | 145 / 63 · 24 |
| B · 1 MNQ | offen | 129 / 0 · 0 | 127 / 0 · 0 | 127 / 0 · 0 |
| B · 1 MNQ | realisiert | 129 / 0 · 0 | 127 / 0 · 0 | 127 / 0 · 0 |
| B · 2 MNQ | offen | 162 / 0 · 10 | 157 / 0 · 47 | 157 / 0 · 45 |
| B · 2 MNQ | realisiert | 162 / 0 · 6 | 157 / 0 · 11 | 157 / 0 · 10 |
| B · 3 MNQ | offen | 184 / 0 · 1 | 184 / 0 · 18 | 184 / 0 · 18 |
| B · 3 MNQ | realisiert | 184 / 0 · 0 | 184 / 0 · 18 | 184 / 0 · 18 |
| B · 4 MNQ | offen | 206 / 0 · 9 | 206 / 0 · 27 | 206 / 0 · 27 |
| B · 4 MNQ | realisiert | 206 / 0 · 3 | 206 / 0 · 8 | 206 / 0 · 8 |
| B · 5 MNQ | offen | 153 / 53 · 24 | 153 / 53 · 40 | 153 / 53 · 40 |
| B · 5 MNQ | realisiert | 206 / 0 · 7 | 206 / 0 · 11 | 206 / 0 · 11 |

#### Handelslisten (1 MNQ)

| Variante | Slippage | Trades | Netto USD | schlechtester Trade | größter offener Verlust (MAE) | schlechtester Tag | bester Tag | Stop+Ziel in einer Kerze |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| A | 1 | 142 | 3880.74 | -216.78 | −254.00 | -242.06 | 768.66 | 0 |
| A | 2 | 142 | 3734.74 | -217.78 | −254.50 | -244.06 | 771.66 | 0 |
| A | 3 | 142 | 3704.74 | -218.78 | −255.00 | -246.06 | 774.66 | 0 |
| B | 1 | 136 | 4040.42 | -216.78 | −254.00 | -226.06 | 768.66 | 0 |
| B | 2 | 136 | 3898.42 | -217.78 | −254.50 | -228.06 | 771.66 | 0 |
| B | 3 | 136 | 3872.42 | -218.78 | −255.00 | -230.06 | 774.66 | 0 |


Spalten:
- **HT** = Handelstage, also Tage mit mindestens einem Trade.
- **Consistency verzögert / offen** = das Ziel war erreicht, aber der beste Tag lag über 40 % des Gewinns. „Verzögert“ heißt, das Konto hat später trotzdem bestanden. „Offen“ heißt, das Datenende kam vorher.
- **Median min. Abstand MLL** = kleinster Abstand zwischen Tagestief und MLL während der Evaluation.
- **5 Auszahlungen** = das Konto ist an „Live“ übergeben. Das wird nicht weiter simuliert.

## Antworten auf die 10 Fragen

Alle Werte bei 1 Tick Slippage, sofern nicht anders genannt. Wo sich die Modi unterscheiden, steht „offen | realisiert“.

1. **Wie viele bestanden?**
   - A: 128 / 162 / 184 / 151 | 206 / 119 | 170 von 231 (1–5 MNQ).
   - B: 129 / 162 / 184 / 206 / 153 | 206.
2. **Wie viele verloren?**
   - 1–3 MNQ: 0 Evaluationen verloren.
   - A 4 MNQ: 55 | 0; alle 55 sind unsicher (nur offener Verlust).
   - A 5 MNQ: 89 | 38; 62 der 89 sind unsicher.
   - B 4 MNQ: 0.
   - B 5 MNQ: 53 | 0; alle unsicher.
3. **Wie viele blieben unvollständig?**
   - A: 103 / 69 / 47 / 25 / 23.
   - B: 102 / 69 / 47 / 25 / 25.
   - Ursache ist das Datenende vor dem Ziel. Je kleiner die Größe, desto früher liegen die betroffenen Startdaten (bei 4 MNQ ab Mitte Oktober).
4. **Durchschnittliche Zeit bis zum Bestehen?**
   - A: 55,6 / 32,6 / 24,9 / 17,5 | 21,5 / 12,9 | 18,4 Handelstage.
   - Kalendertage bei A: 155 / 90 / 72 / 48 | 62 / 34 | 51.
   - B liegt ähnlich.
   - Der schnellste Fall braucht 3 Handelstage (5 MNQ). Nicht darauf optimiert.
5. **Wie oft war Consistency das Hindernis?**
   - Bei 1 MNQ nie.
   - Bei 2 MNQ: 38 Konten blieben bis zum Datenende offen.
   - Bei 3 MNQ (A): 117 bestanden verzögert, 23 blieben offen. Das sind 140 von 231 Startdaten.
   - Bei 4–5 MNQ: 61–149 Fälle.
   - Consistency ist damit ab 3 MNQ der häufigste Grund, warum das Bestehen später kommt.
6. **Welche Risiken je Größe?**
   - Schlechtester Tag der Liste bei 1 MNQ: −242. Größter offener Verlust (MAE) eines Trades: −254 USD.
   - Beide skalieren linear mit der Größe: bei 4 MNQ ≈ −1.016 MAE, bei 5 MNQ ≈ −1.270. Damit erreicht ein einzelner Trade bei 5 MNQ die DLL von 1.200.
   - Median-Mindestabstand zur MLL (A, offen): 1.463 → 991 → 905 → 835 → 687 USD.
   - Hard Breaches in der Evaluation gibt es nur ab 4 MNQ, fast alle durch offene Verluste.
   - Im Funded-Konto ist der Puffer kleiner. Nach einer Auszahlung ist die MLL fest bei 50.100, der Kontostand liegt oft nur wenige hundert USD darüber.
7. **Wie oft waren Auszahlungen möglich?**
   - Bei 1 MNQ nie: 0 von 128 bzw. 129 Funded-Konten. Fünf Tage mit mindestens 150 und 50 % des Gewinns ≥ 500 werden nicht erreicht.
   - A: 2 MNQ 140/162, 3 MNQ 162/184, 4 MNQ 109/151 | 171/206, 5 MNQ 90/119 | 141/170.
   - Median bis zur ersten Auszahlung: 13–39 Funded-Tage.
   - Ø Trader-Auszahlung je Funded-Konto (90 %) bei A 3 MNQ: 2.318 | 2.442 USD.
8. **Wirkung von −2R (B gegenüber A)?**
   - Bei 1–3 MNQ praktisch keine Wirkung auf das Bestehen: 129 statt 128 bzw. gleich.
   - Bei 4 MNQ, Modus „offen“: 206 statt 151 bestanden, 0 statt 55 verloren.
   - Bei 5 MNQ, Modus „offen“: 153 statt 119 bestanden, 53 statt 89 verloren. Modus „realisiert“: 206 statt 170 bestanden, 0 statt 38 verloren.
   - Im Funded-Konto: weniger Verluste bei 2–3 MNQ (10 statt 40, 1 statt 16, jeweils offen), aber mehr bei 5 MNQ (24 statt 8, offen).
   - Netto der Handelsliste: B 4.040 statt A 3.881 USD (1 Tick).
   - Im Tagesmanagement-Lauf war D9 **nicht** signifikant besser. Die Wirkung hier ist pfadabhängig: Sie entsteht an wenigen schlechten Tagen, die viele überlappende Konten gemeinsam treffen.
9. **Wie viele überlebten Funded?** (nicht verloren = mit 5 Auszahlungen beendet oder beim Datenende noch aktiv)
   - A offen: 128/128, 122/162, 168/184, 140/151, 111/119.
   - A realisiert: 128/128, 159/162, 184/184, 195/206, 162/170.
   - B: 4 MNQ 197/206 | 203/206.
   - 5 Auszahlungen (Übergabe an Live) erreichte nur B · 4 MNQ realisiert, mit 6 Konten.
   - Die meisten Funded-Konten sind beim Datenende **unvollständig**. „Überlebt“ heißt hier nur: bis zum 24.11.2026 nicht verloren.
10. **Slippage-Sensitivität (1 → 2 → 3 Tick)?**
    - Das Bestehen der Evaluation ist robust. Beispiele: A 3 MNQ 184 → 184 → 184; A 1 MNQ 128 → 123 → 122.
    - Ausnahme: 4 MNQ realisiert, 0 → 0 → 45 verloren.
    - Das Funded-Überleben ist **deutlich empfindlich und springt**:
      - A 2 MNQ offen: 40 → 1 → 1 verloren.
      - A 3 MNQ: 16 | 0 → 30 | 30 → 24 | 24 verloren.
      - B 2 MNQ offen: 10 → 47 → 45 verloren.
    - Ursache: Ein paar Dollar weniger je Trade verschieben Auszahlungstage und damit den Abstand zur festen MLL von 50.100. Dann trifft derselbe schlechte Tag viele überlappende Konten oder verfehlt sie.
    - Diese Sprünge zeigen die fehlende Unabhängigkeit. Sie sind kein stabiler Effekt.

## Einordnung

- NY POC V1 hat in dieser Historie 3.881 USD netto bei 1 MNQ verdient. Mit 1 MNQ dauert die Challenge im Mittel ~56 Handelstage (~5 Monate), und Auszahlungen sind danach praktisch nicht erreichbar.
- Größere Größen verkürzen die Zeit. Sie erhöhen aber das Risiko, an offenen Verlusten zu scheitern, und machen die Consistency-Regel zum Bremser.
- Ob Lucid offene Verluste intraday gegen DLL/MLL prüft, ist die größte offene Regelfrage. Bei 4–5 MNQ entscheidet sie über 0 oder 55–89 verlorene Evaluationen.
- Variante B (−2R) wirkt nur bei großen Größen und nur über wenige Tage. Sie ist kein belegter Vorteil.
