# GENESIS Studie 30 – Kontext-Atlas NQ + ES (Protokoll, vor dem Lauf eingefroren)

**Art:** beschreibend / Entwicklung, **nur DEV** (2021-01-01 … 2024-06-30). **Kein Gate, keine Auswahl einer Regel.**
Reservierte Blöcke (VAL, FINAL, CMP, FWD) bleiben zu. Y2019/Y2020 werden in dieser Studie nicht gelesen.

## Anlass

Rückmeldung des Nutzers zu den Verlust-GIFs 59 und 60 der Studie 26 (2026-12-25):

- **Bild 59** (2021-03-15, Long am Vortagesschluss): Der Flip kam zu spät, der Move war schon gelaufen. Der Einstieg lag weit über der Zone.
- **Bild 60** (2021-02-12, Short an der HVN-60-Zone): Der VWAP lag wenige Ticks vor dem Ziel. Ein starkes Level im Weg kostet zusätzlichen Aufwand.
- Allgemein:
  - Es braucht mehr Konfluenz, und die Bausteine sind nicht gleich gewichtet (Absorption zählt mehr als der Delta-Flip).
  - Regime (Trend- gegen Rücklauftage, Volatilität) muss gemessen werden.
  - ES soll gleichzeitig mitgelesen werden: 1 min, 5 min, Range-Chart (NQ 4RxV, ES 2RxV).

## Frage

Welche Kontextbausteine trennen bei den Setups der Studie-26-Abfolge (Retest einer Kontextzone von außen → Heavy Absorption genau dort → Live-Delta-Flip) gute von schlechten Setups? Und zwar so, dass der Unterschied **in beiden DEV-Hälften** (DEV-A 2021–2022, DEV-B 2023–06/2024) und **für beide Ausstiege** dieselbe Richtung hat.

## Setups (unverändert)

- Quelle: `study26.process_day` (eingefroren, STUDY26-v1). Alle vier Varianten (Quantil 0,4/0,6 × Flip POS/Q25). Hauptauswertung **0.4|POS** (die Variante der GIFs).
- Lauf in denselben 4 Teilen mit denselben 20 Aufwärmtagen wie der S26-Lauf. **Jeder Tag** wird gegen die gespeicherten S26-Setups geprüft (k, Seite, Art, Zone, Strukturpreis, Quellen-Bits). Abweichende Tage werden im Bericht genannt.
- Population der Auswertung wie S26 ANY|ANY vor Tageslimit und Überlappung:
  - Stopabstand 4–60 Ticks;
  - kein Einstieg ≤ 8 Ticks vom laufenden RTH-POC;
  - beide Ausstiege ausgeführt.

## Ergebnis je Setup (einzeln)

- **R2:** Ziel 2R, maximal 30 min. **T60:** Zeitausstieg nach 60 min. Stop jeweils 4 Ticks hinter dem Strukturpreis, genau wie Studie 26 (`study14.execute`).
- Kosten: S1 (1 Tick Slippage), Gebühr und Tickwert aus `config/`, Markt 100 ms nach der Entscheidung.
- Keine Tagesgrenze und keine Überlappungsregel: Jedes Setup zählt für sich. Das ist eine Ereignis-Messung, kein Handelsergebnis.
- Zusätzlich MFE/MAE 30 und 60 min ab Fill (in Ticks).

## Merkmale (kausal zum Entscheidungstrade k)

Es zählen nur Trades ≤ k bzw. abgeschlossene Minuten und Kerzen vor k.

| Gruppe | Merkmal | Definition |
|---|---|---|
| Ausdehnung/Timer | `ext`, `ext_R` | Abstand Einstiegspreis → Zonenkante in Handelsrichtung (Ticks; in R = / Stopabstand) |
| | `risk` | Stopabstand Einstiegspreis → Stop in Ticks (S26: Strukturpreis ± 4 Ticks) |
| | `t_wait`, `nbars` | Sekunden seit Beginn der Retest-Kerze; 4RxV-Kerzen zwischen Retest und Flip |
| | `vwap_ext_atr` | Seite × (Preis − RTH-VWAP) / 1-min-ATR(15) |
| | `day_move_atr` | Seite × (Preis − RTH-Eröffnung) / ATR20 (Tagesspannen der 20 Vortage) |
| Hindernis | `room`, `room_R` | nächstes Level/Band in Handelsrichtung (> 2 Ticks vor dem Einstieg), alle Arten |
| | `room_mid_R` | nur Gewicht ≥ 1 (zusätzlich Vorwoche, HVN 240/60) |
| | `room_strong_R` | nur Gewicht ≥ 1,5 (VWAP, Vortag, Overnight, POC, HVN 1440) |
| | `vwap_front_R` | VWAP vor dem Einstieg: Abstand in R (∞, wenn der VWAP hinter dem Einstieg liegt) |
| Konfluenz | `stack_w`, `stack_n` | gewichtete Zahl verschiedener Level-Arten in [Zone − 8, Zone + 8] |
| | `n_src` | Zahl der S26-Quellen mit Retest am selben Setup |
| Stärke | `cvol_rel` | Volumen der Absorptionszelle / Schwelle (max(rollende Schwelle, 100)) |
| | `dmin_rel`, `flip_rel` | \|Min-Delta\| bzw. Seite × Flip-Delta / Quantil Q |
| Trend/Zeitrahmen | `trend`, `share_al` | S26-Trendflag; Anteil RTH-Minuten auf der Handelsseite des VWAP |
| | `st5_al` | 5-min-SuperTrend 14/1,7 × Seite |
| | `er60`, `atr_ratio` | Effizienzquote 60 min; ATR(15)/ATR(120) der 1-min-Kerzen |
| Regime | `pd_range_rel`, `on_range_rel` | Vortages- bzw. Overnight-Spanne / ATR20 |
| | `ib_al` | nach 10:30: Initial Balance in Handelsrichtung gebrochen +1, dagegen −1, beides/keins 0 |
| | `tod` | Minuten seit 09:30 |
| ES gleichzeitig | `es_vwap_al`, `es_share_al`, `es_er60` | ES-Preis gegen ES-VWAP × Seite; ES-Trendanteil; ES-Effizienzquote |
| | `rs30_al` | Seite × (Log-Rendite NQ − ES) der letzten 30 min (Basispunkte) |
| | `smt30_al`, `smt15_al` | SMT-Divergenz in den letzten 5 Minuten (Long: Tiefs, Short: Hochs), Fenster 30 bzw. 15 min |
| | `es_rb_al`, `es_rb_ext_rel` | letzte abgeschlossene ES-2RxV-Kerze (R = 8 ES-Ticks): Delta-Richtung × Seite; Druck gegen die Seite / Quantil 0,8 der 100 Vorkerzen |
| | `es_flow_al` | ES-Delta der letzten 2 Minuten × Seite / Median \|Minuten-Delta\| der Session |
| | `es_at_lvl` | ES ≤ 4 Ticks an einem eigenen Level (Vortag H/T/S/VAH/VAL, Overnight H/T, ES-VWAP) |

Level-Gewichte (vorab fest, nach Nutzer-Priorität):

- 2,0: VWAP, Vortag Hoch/Tief
- 1,5: Vortag Schluss, VAH/VAL, Overnight, laufender POC, HVN 1440
- 1,0: Vorwoche, HVN 240/60
- 0,5: HVN 30/15

ES zählt nur an Tagen, die in **beiden** Märkten COMPLETE sind. Sonst stehen die ES-Merkmale auf NA.

## Auswertung (vorab festgelegt)

1. **Klassen je Merkmal:**
   - Stetige Merkmale werden in Terzile geteilt. Die Grenzen kommen **nur aus DEV-A** und werden unverändert auf DEV-B angewendet.
   - Kategoriale Merkmale behalten ihre Werte. Fehlende Werte bilden die Klasse NA.
2. **Je Klasse und Hälfte:** n, mittleres R, Netto, PF und Trefferquote, für R2 und T60.
3. **Spanne:** mittleres R der obersten minus der untersten Klasse (Welch-t), je Hälfte und Ausstieg.
4. **Markierung „gleiche Richtung“:** Die Spanne hat in DEV-A und DEV-B für **beide** Ausstiege dasselbe Vorzeichen.
5. **Alle Merkmale werden berichtet**, auch die ohne Wirkung.

## Was danach kommt (Bindung)

- Studie 30 wählt **keine** Regel. Eine Score-Regel (Studie 31) wird **erst nach** diesem Bericht in einem eigenen Protokoll eingefroren. Ihr Test läuft **nur auf Daten, die Studie 30 nicht gelesen hat**: Y2019/Y2020 als Robustheits-/Stressblock, eventuell ES als zweites Handelsinstrument.
- Jedes hier betrachtete Merkmal zählt für Studie 31 als „angesehen“ (Mehrfachtest-Zählung): 37 Merkmale.

## Grenzen (vorab benannt)

- Absolute Parameter von S26/S25 bleiben, wie sie sind: Absorptions-Mindestvolumen 100 Kontrakte je Zelle, Zonenpuffer 4 Ticks, Stop-Grenzen 4–60 Ticks. MNQ hatte 2019 etwa ein Fünftel des Volumens von 2021–24 (Manifest-Audit). Diese Parameter wirken dort anders.
- ES-Tagesdateien stammen aus derselben Pipeline (ATAS-API, verlustfrei geprüft). Rollenprüfung für ES über `rollguard` (Instrument ES).
- Ereignisse überlappen sich zeitlich. Die t-Werte sind darum optimistisch. Maßgeblich ist die gleiche Richtung in beiden Hälften, nicht ein einzelner t-Wert.
