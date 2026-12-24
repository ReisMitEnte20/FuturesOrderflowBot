# GENESIS Studie 6 – Ergebnis DEV (Batch: 11 Hypothesen auf dem 1-Minuten-Cache)

**Ergebnis: keine Hypothese besteht das Gate.** VAL/FINAL bleiben geschlossen. Es gibt keine Nachoptimierung.

## Ablauf und Belege

| Schritt | Stand |
|---|---|
| Protokoll | `STUDY6_PROTOKOLL.md`, eingefroren am 2026-12-24T03:07:10Z (`STUDY6_PROTOKOLL.lock.json`), 33 Experimentlog-Einträge beim Einfrieren. `verify_freeze` nach dem Lauf: unverändert |
| Tests | `test_batch1m.py` 9/9. Alle 8 Mutanten werden erkannt: Lookahead, Fill im Entscheidungsbalken, Gebühr 0, Stopprüfung vor dem Einstieg, Ziel vor Stop, Stop ohne Gap, Slippage-Vorzeichen, Historien-Leck |
| 1m-Cache | 886 DEV-Tage (nur `COMPLETE*`) in `A:/FOB-Data/_state/research/bars1m/`, außerhalb des Repos. Je Tag ein Manifest mit Quell-SHA256, Bytes, Trades, Volumen und Build-Version `bars1m-1` |
| Cache-Validierung | 8/8 Tage stimmen exakt mit den Roh-Ticks und dem Manifest überein (Volumen, Kauf-/Verkaufsvolumen, Trades, OHLC) und haben 0 Abweichungen in je 50 zufälligen Minuten (`study6/bars1m_validation.json`) |
| Ausführungsabgleich | Balken gegen `fastexec` an 120 Zufallstrades (6 Tage): mittlere \|Δ\| **0,07 USD** je Trade, Median 0, Maximum 5,50 USD; Ausstiegsgrund und Fill zu 100 % gleich (`study6/execcheck.json`) |
| Lauf | 886 Tage, davon 846 gehandelt (40 Tage Aufwärmen); Laufzeit etwa 6 min für alle 11 Hypothesen mit allen Kontrollen. Studie 4 brauchte über 2 h für eine Hypothese |
| Bericht | `A:/FOB-Data/_state/research/study6/study6_report_DEV.json`; Experimentlog `STUDY6/H01…H11` (Log jetzt 50 Einträge) |

## Gate-Tabelle

S1 = 1 Tick Slippage je Seite, S2 = 2 Ticks.

| ID | Hypothese | Trades | PF | Netto S1 | Netto S2 | p_dir | p_time | Holm | neg. Jahre | Gate |
|---|---|---|---|---|---|---|---|---|---|---|
| H01 | CGW hohes Volumen → Umkehr 30 min | 1033 | 0,91 | −3.843 | −4.921 | 0,45 | 0,00 | 1,00 | 4 | ✗ |
| H02 | CGW niedriges Volumen → Fortsetzung 30 min | 157 | 1,61 | +1.817 | +1.668 | 0,00 | 0,25 | 0,25 | 1 | ✗ (Trades < 200, p_ctrl 0,25, Holm 0,25) |
| H03 | Signierte Semivarianz → Umkehr bis 15:59 | 561 | 0,75 | −11.211 | −11.771 | 1,00 | 0,00 | 1,00 | 3 | ✗ |
| H04 | 08:30-Reaktion → Umkehr | 404 | 0,80 | −2.335 | −2.716 | 1,00 | 0,15 | 1,00 | 3 | ✗ |
| H05 | 10:00-Reaktion → Umkehr | 356 | 1,11 | +1.317 | +672 | 0,10 | 0,00 | 1,00 | 1 | ✗ (p_ctrl 0,10, Holm 1,0) |
| H06 | Fehlausbruch ON-Hoch/-Tief mit Gegenfluss | 471 | 1,01 | +80 | −374 | 0,45 | 0,00 | 1,00 | 2 | ✗ |
| H07 | Neues RTH-Extrem gegen Stundendelta | 569 | 0,87 | −3.172 | −3.746 | 0,95 | 0,00 | 1,00 | 3 | ✗ |
| H08 | Großorder-Imbalance → Fortsetzung 60 min | 779 | 1,07 | +1.777 | +825 | 0,05 | 1,00 | 1,00 | 1 | ✗ |
| H09 | Trade-Intensitäts-Burst → Fortsetzung | 11 | 2,52 | +139 | +128 | 0,10 | 0,55 | 1,00 | 1 | ✗ (11 Trades) |
| H10 | Vormittag Preis gegen Fluss → Flussrichtung | 108 | 0,88 | −1.089 | −1.196 | 0,65 | 0,15 | 1,00 | 2 | ✗ |
| H11 | Drift-Burst → Umkehr 60 min | 255 | 0,70 | −3.397 | −3.633 | 0,95 | 0,00 | 1,00 | 4 | ✗ |

**Mehrfachtest:**
- Holm über alle 11 Hypothesen.
- Deflated Sharpe mit N = 49 (32 vor Studie 5, +6 aus Studie 5, +11 aus Studie 6) und mit N = 67 (zusätzlich die Vorauswahl aus Studie 5).
- Der beste DSR-Wert ist H02 mit **0,11 (N = 49) bzw. 0,08 (N = 67)**. Alle anderen liegen ≤ 0,011.
- Bei so vielen Versuchen ist also **kein** Sharpe von der Zufallserwartung unterscheidbar.

## Einordnung (ohne Nachoptimierung)

- **H02, der knappste Fall**, ist nicht bestanden:
  - 157 Trades, PF 1,61, +1.817 USD bei S1, 3 von 4 Jahren positiv; 2024-H1 −146 bei 15 Trades.
  - Das Zeit-Placebo mit gleicher Seite zu zufälliger Zeit verdient im Mittel **+1.275 USD**.
  - Der Großteil des Ergebnisses kommt also aus der Wahl der Seite (Tagesrichtung) und nicht aus dem Zeitpunkt. Das ist nahe an der verworfenen Intraday-Momentum-Familie (M01).
  - Holm 0,25 und DSR 0,11 sind beide nicht ausreichend.
  - Eine gesenkte Volumenschwelle, um auf 200 Trades zu kommen, wäre Nachoptimierung. Sie wird **nicht** gerechnet.
- **H08 und H05** sind leicht positiv, aber zufällig:
  - H08: Netto +1.777, PF 1,07. Das Zeit-Placebo mit gleicher Seite verdient mit +7.584 deutlich mehr (p_time 1,0); das Timing schadet.
  - H05: PF 1,11, p_dir 0,10, Bootstrap-p 0,22, Holm 1,0.
- **Umkehr-Hypothesen sind durchweg negativ** (H01, H03, H04, H07, H11). Auf 30–60-min- bzw. Nachmittagsskala setzt sich der MNQ eher fort, als dass er umkehrt.
- **Eigenschaft des Zeit-Placebos:**
  - Bei Umkehr-Hypothesen ist die Seite gegen den Intraday-Trend gerichtet. Ein Placebo-Einstieg vor dem Signal fängt den Trend mit ein und verliert deshalb stärker; p_time liegt dann nahe 0.
  - Darum gilt `p_ctrl = max(p_dir, p_time)`; die Zufallsrichtung ist bei Umkehrregeln die bindende Kontrolle.
  - Das war im Protokoll so vorab festgelegt.

## Bilanz

- Die Studien 2–6 und PULSE/ORACLE ergeben **49 Konfigurationen im Experimentlog ohne Überlebende**.
- Der 1m-Cache macht künftige Batch-Studien etwa 20-mal schneller.
- Jede weitere Hypothese erhöht N weiter. Die DSR-Hürde steigt entsprechend.
