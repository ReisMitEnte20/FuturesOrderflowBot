# Studie 22 — Ergebnis DEV (NY-ORB + Volumenprofil + gefilterter Orderflow + Tages-Trend)

Protokoll: `STUDY22_PROTOKOLL.md` (eingefroren STUDY22-v1, Register-Eintrag 104). Lauf am 25.12.2026, 886 DEV-Tage, 4 Teile parallel.
Rohbericht (lokal, nicht im Repo): `A:/FOB-Data/_state/research/study22/study22_report_DEV.json`.

## Ergebnis: Gate nicht bestanden

| Fold (Test) | Schutzlevel k (OR15 med/q30) | gewählt (Training) | Training t / Trades / PF | OOS Trades | OOS Netto S1G | OOS PF |
|---|---|---|---|---|---|---|
| 2022 | 1,0 / 0,75 | OR15·BRK·S_VA·R2·!pdva&!nrw | 2,08 / 56 / 1,94 | 47 | −431 | 0,93 |
| 2023 | 1,0 / 0,75 | OR15·RET·S_VA·EOD·!pdva | 2,58 / 136 / 1,82 | 74 | +1.026 | 1,20 |
| 2024H1 | 1,0 / 0,75 | OR15·RET·S_VA·EOD·!pdva | 2,62 / 210 / 1,63 | 36 | +263 | 1,13 |

- **OOS gesamt:** 157 Trades, **+857 USD S1G** (+795 S1), PF 1,065.
- **Risiko:** maximaler Drawdown 2.022 USD; ohne die 5 besten Tage −1.958 USD.
- **Zufalls-p:** Bootstrap 0,37, Zufallsregel 0,54, Zufallsrichtung 0,48.
- **Beta-Überschuss:** −7.693 USD (p 1,0).
- **Durchgefallen:** PF ≥ 1,15, jedes Jahr > 0, alle p-Werte, Beta-Überschuss.

## Was die beschreibende Tabelle zeigt (alle 48 Basen ohne Filter, ganze DEV)

| Variante (ohne Filter) | Trades | 2021 | 2022 | 2023 | 2024H1 | Summe |
|---|---|---|---|---|---|---|
| OR15·RET·S_VA·EOD | 529 | +836 | +5.932 | +4.902 | −499 | +11.170 |
| OR15·BRK·S_VA·EOD | 875 | +2.215 | +5.393 | +3.026 | −558 | +10.078 |
| **OR15·RET·S_VA·R2** | 529 | **+1.896** | **+2.798** | **+3.795** | **+1.193** | **+9.682** |
| OR30·RET·S_VA·EOD | 487 | +748 | +4.845 | +3.040 | −221 | +8.412 |
| OR30·BRK·S_VA·EOD | 824 | +732 | +4.081 | +2.656 | +200 | +7.668 |
| OR30·RET·S_VA·R2 | 487 | +617 | +3.259 | +3.382 | +93 | +7.351 |
| OR30·BRK·S_VA·R2 | 824 | +662 | +3.249 | +1.822 | +1.365 | +7.098 |
| … | | | | | | |
| OR15·AGR·S_VA·PTq30 | 520 | −1.640 | −2.883 | −130 | −825 | −5.477 |

1. **Einfaches ORB funktioniert beschreibend; die Zusätze nicht.** Mit weitem Stop (VA des OR-Profils) und langem Halten (R2/EOD)
   sind viele Varianten in allen Jahren positiv.
   - Beide Seiten tragen bei: OR15·RET·S_VA·R2 hat Long +4.773, Short +4.909 USD. Shorts liefern vor allem 2022, Longs 2023.
     Es ist also kein reiner Aufwärtsdrift.
   - Kennzahlen dieser Variante: Trefferquote 45 %, Median-Stop 272 Ticks (≈ 136 USD je MNQ), maximaler Drawdown 2.506 USD je MNQ.
2. **Die Kontextfilter schaden.** Tages-Trend (dtrend), Vortags-Value-Area (pdva) und enge Range (nrw) machen das Ergebnis eher
   schlechter. Die Walk-Forward-Auswahl griff deshalb zu Filterkombinationen, die im Training zufällig gut waren.
3. **Die AGR-Bestätigung (gefilterte Aggression beim Bruch) ist die schwächste Einstiegsart.** Sie wählt Brüche, die schon weit
   gelaufen sind; der Einstieg liegt spät und der Stop weit weg.
4. **Die Schutzlevel-Ziele (PT) sind schlechter als R2/EOD.**
   - Die Ausdehnung nach dem Bruch ist rechtsschief. Im Median läuft OR15 1,25 Ranges über die Kante hinaus, das
     90-%-Quantil liegt bei 3,2 Ranges.
   - Feste Ziele schneiden genau die großen Trendtage ab, von denen ORB lebt.
5. **Ein enger Stop am POC ist schlechter als der weite VA-Stop.** Der Preis pendelt nach dem Bruch oft zurück in die OR.

**Vorsicht:** Diese Tabelle ist nachträglich über 48 Varianten gelesen und deshalb kein Beleg. Sie ist der Anlass für
**Studie 22B**: dieselben Regeln ohne Filter, fest vorab, auf 2019/2020, die ORB nie gesehen hat.

## Prüfung der Engine (GIF)

Für die Hauptvariante wurden zwei DEV-Trades Tick für Tick nachgerechnet: der erste mit Ziel-Ausstieg (2021-01-04) und der
erste mit Stop-Ausstieg (2021-01-11). Zusätzlich lief ein PT-Beispiel (2021-01-04).

Der Weg der Prüfung (`gif22_extract`, nur lokal):
- erster Trade ≥ 100 ms nach der Entscheidung;
- Fill + 1 Tick;
- Stop = Strukturpreis ∓ 1 Tick;
- erster Trade auf oder hinter dem Stop, bzw. ≥ 1 Tick durch das Ziel;
- Netto = Ticks × Tickwert − 2 × Gebühr.

**Fill-Index, Fill-Preis, Stop, Exit-Index, Exit-Preis, Grund und Netto sind in allen drei Fällen identisch mit fastexec.**

Die GIFs zeigen den Chart Bild für Bild nur mit Daten bis zum jeweiligen Zeitpunkt, also ohne Blick in die Zukunft:
- Kerzen mit gefiltertem Delta;
- gefilterte Bubbles;
- OR-Kasten mit Profil;
- 60-Minuten-Profile;
- Vortageslinien (PDH/PDL/PDC/PD-VA);
- Footprint der Signalminute mit diagonalen Bid×Ask-Imbalances.

Die GIFs sind marktdatenabgeleitet und werden nicht ins Repo gelegt.
