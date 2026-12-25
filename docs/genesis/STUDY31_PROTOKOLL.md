# GENESIS Studie 31 – Kontext-Score aus dem Atlas, Gegenprobe auf 2019/2020 (Protokoll)

**Eingefroren, bevor das Ergebnis von Studie 30 bekannt war.** Studie 30 lief beim Einfrieren noch. Die Auswahl der Merkmale ist eine feste Rechenregel auf dem S30-Bericht (`study31.derive_spec`). Nach dem Ergebnis wird von Hand nichts mehr gewählt.

## Regel-Ableitung (fest)

1. **Kandidat:** Ein Merkmal aus Studie 30 (Hauptvariante 0.4|POS) wird Kandidat, wenn alle drei Bedingungen gelten:
   - Die Spanne (mittleres R der obersten minus der untersten Klasse) hat in DEV-A und DEV-B für **beide** Ausstiege (R2, T60) dasselbe Vorzeichen.
   - Die Extremklassen sind in beiden Hälften dieselben.
   - min(Vorzeichen × t) ≥ **1,0** über alle vier Kombinationen (Hälfte × Ausstieg).
2. **Je Gruppe verwandter Merkmale bleibt nur das stärkste** (größtes min t). Die Gruppen:
   - Ausdehnung (`ext`, `ext_R`)
   - Timer (`t_wait`, `nbars`)
   - Hindernis (`room*`, `vwap_front_R`)
   - Konfluenz (`stack_w`, `stack_n`, `n_src`)
   - Flip (`dmin_rel`, `flip_rel`)
   - Trend (`trend`, `share_al`)
   - ES-VWAP (`es_vwap_al`, `es_share_al`)
   - SMT (`smt30_al`, `smt15_al`)
   - alle übrigen Merkmale je für sich
3. **Günstige Klasse** = die Extremklasse mit dem höheren mittleren R.
4. **Score** = Zahl der getroffenen günstigen Klassen, gleiche Gewichte. Gleiche Gewichte sind außerhalb der Stichprobe erfahrungsgemäß robuster als geschätzte Gewichte.
   - **Mindestscore** = aufgerundet K/2 (Mehrheit der K Merkmale).
   - **K = 0:** keine Regel und kein Lauf. Das Ergebnis heißt dann „kein Kontextmerkmal trägt in beiden Hälften“.
5. **Klassen wie in Studie 30.** Die Terzilgrenzen kommen aus DEV-A, kategoriale Werte bleiben, wie sie sind.
   - Vorab festgelegte Abweichung: Bei `room`, `room_R`, `room_mid_R`, `room_strong_R` und `vwap_front_R` gilt Unendlich als Klasse T3. Unendlich heißt: kein Level bzw. kein VWAP vor dem Einstieg. In Studie 30 fiel Unendlich in die Klasse NA.

## Test

- **Daten:** Registerblöcke Y2019 (06.05.–31.12.2019, robustness) und Y2020 (stress), 418 vollständige MNQ-Tage. Die ES-Merkmale stehen auf NA an Tagen, an denen ES nicht COMPLETE ist.
- **Neu für diese Blöcke:** Studie 30 hat die Blöcke nicht gelesen. Die Blöcke wurden schon sieben Mal für andere Regeln genutzt (C02X, 22B, 23, 24, 25, 28, 29).
- **Teile und Vorlauf exakt wie Studie 28** (4 Teile, bis zu 20 Vorlauftage aus dem Block).
- **Handel:**
  - Kandidaten: Setups der Studie 26 in der Variante 0.4|POS, mit VPOC-Meidung und Stopabstand 4–60 Ticks, und Score ≥ Mindestscore.
  - **Hauptausstieg T60**, R2 nur beschreibend.
  - Ausführung über `study14.execute`: Markt 100 ms nach der Entscheidung, höchstens 15 Trades am Tag, keine Überlappung. Gerechnet wird S1 und S2, Kosten aus `config/`.
- **Gate = `study28.gate`** (dieselben 10 Kriterien wie in Studie 28):
  - mindestens 50 Trades
  - PF (S1G) ≥ 1,10
  - Erwartung (S1G) > 0
  - Netto S1 > 0
  - Zufallsrichtung p < 0,10
  - Timing-Placebo p < 0,10
  - Block-Bootstrap p ≤ 0,20
  - kein negatives Jahr
  - Beta-Überschuss > 0 mit p < 0,10
  - Short nicht signifikant negativ

  Zusätzlich muss die S28-Gleichheitsprüfung an **jedem** Blocktag stimmen. Sonst ist das Ergebnis ungültig.
- **Gleichheitsprüfungen:**
  - **Vor dem Lauf** (fail closed): An den ersten 8 DEV-Tagen müssen Merkmale und Einzelergebnisse aus der S31-Rechnung exakt den gespeicherten S30-Zeilen entsprechen.
  - **An jedem Blocktag:** Die S28-Hauptregel wird neu gerechnet und muss exakt die gespeicherten S28-Trades ergeben.
- **Nur beschreibend:** Der Score wird zusätzlich auf DEV angewendet (in-sample, je Setup einzeln, ohne Tagesgrenze). Das ist kein Beleg.

## Danach

- **Bestanden:** Nur dann geht ein Antrag an den Nutzer, VAL (2. Halbjahr 2024) einmal zu öffnen. Das entscheidet der Nutzer, nicht der Agent.
- **Durchgefallen:** Die Regel wird verworfen.

Mehrfachtest-Angaben im Bericht:

- In Studie 30 wurden 37 Merkmale angesehen.
- Die Registerzahl steht im Bericht.
- Die Blöcke Y2019/Y2020 werden hier zum achten Mal genutzt.
