# GENESIS Studie 12 – Ergebnis DEV (Scalping 1–5 min, tickgenau)

**Ergebnis: kein Überlebender.** Keine der 8 Scalp-Hypothesen besteht das Gate. Keine VAL, keine Nachoptimierung.

- Protokoll: `STUDY12_PROTOKOLL.md`, Literatur: `STUDY12_LITERATUR.md`.
- Lock v1: eingefroren 2026-12-24T08:20:44Z, 75 Läufe beim Einfrieren.
- Lock v2: eingefroren 2026-12-24T08:29:59Z. v2 ist **nur** eine Laufzeitänderung in `execute` (Präfix-Ausführung), Protokoll
  Abschnitt 7. Die Gleichheit ist per Test abgesichert, und eine Stichprobe von 5 mit v1 gerechneten Tagen ergab mit v2 identische
  S1/S2/Kontrollen (5/5).
- DEV 2021-01-04..2024-06-28: 886 Tagesdateien tickgenau, davon 866 gehandelt (20 Aufwärmtage).
- Ausführung: fastexec, Markt, Latenz 100 ms, S1/S2. Je Tagesdatei durch den Resource-Guard, keine Abbrüche.
- Bericht (lokal): `A:/FOB-Data/_state/research/study12/study12_report_DEV.json`
- Log: 8 Einträge `STUDY12/X01–X08` (`S12-M0`) unter der Sperrdatei angehängt, **77 → 85**.

## Gate-Tabelle (S1, USD)

C_RT = 3,56 Ticks.

| | Trades (Tr./Tag) | Netto S1 / S2 | PF | Ø Brutto (Ticks) | Gebühren / \|Brutto\| | p_dir | p_time kausal | Beta-Überschuss (p) | Long / Short | neg. Jahre | Holm |
|---|---|---|---|---|---|---|---|---|---|---|---|
| X01 08:30-Nachrichtensprung | 253 (0,29) | −428 / −863 | 0,90 | −1,8 | 86 % | 0,45 | 0,75 | +404 (0,29) | +454 / −882 (sig. neg.) | 3 | 1,00 |
| X02 10:00-Nachrichtensprung | **12** (0,01) | +337 / +327 | 4,51 | +57,7 | 3 % | 0,00 | 0,00 | +421 (0,02) | +128 / +209 | 1 | 0,22 |
| X03 Sprung ohne Nachricht → Umkehr | 2.187 (2,53) | **+498** / −1.630 | 1,02 | **+2,0** | 77 % | **0,00** | **0,00** | **+4.163 (0,02)** | −1.065 / +1.563 | 2 | 1,00 |
| X04 Stop-Lauf Vortages-Extrem | 22 (0,03) | −78 / −92 | 0,41 | −5,5 | – | 0,45 | 0,95 | −27 | −41 / −36 | 4 | 1,00 |
| X05 Stop-Lauf ON-Extrem | 23 (0,03) | −60 / −100 | 0,54 | −3,7 | – | 0,20 | 0,55 | −5 | +8 / −68 | 4 | 1,00 |
| X06 Groß-Print | 2.554 (2,95) | −4.543 / −7.443 | 0,70 | −2,0 | 78 % | 0,35 | 0,50 | +503 (0,24) | −1.786 / −2.757 | 4 | 1,00 |
| X07 Imbalance-Burst 60 s | **0** | – | – | – | – | – | – | – | – | – | – |
| X08 Mikro-Kaskade 3 s | 2.586 (2,99) | −5.883 / −8.614 | 0,57 | −3,0 | 52 % | 0,85 | 1,00 | −1.451 (1,00) | −2.773 / −3.110 | 4 | 1,00 |

- DSR ist bei allen ≈ 0 (N = 83 / 113).
- Ausstiegsgründe:
  - X06: 2.073 von 2.554 durch Stop;
  - X08: 2.169 von 2.586 durch Stop;
  - X03: 918 Stops, 1.269 Zeitausstiege;
  - X01: 126 Stops, 127 Zeitausstiege.

## Was die Daten zeigen

1. **X03 (Umkehr nach Sprung ohne Nachricht) ist der einzige Befund mit Information.**
   - Richtung und Zeitpunkt schlagen beide Kontrollen deutlich (p_dir = p_time = 0,00). Der Beta-Überschuss ist +4.163 (p 0,02).
   - Der **Bruttovorteil ist aber nur ≈ 2,0 Ticks je Trade**, bei Kosten von 3,56 Ticks (Markt, S1). Netto S1 bleibt knapp positiv
     (+498, PF 1,02), S2 kippt auf −1.630.
   - Jahre: −855 / +2.591 / −1.324 / +86. Das passt zur Literatur (Xiao/Yin/Zhao 2020: Umkehr nach Sprüngen ohne Nachricht), ist aber
     **zu klein für Markt-Ausführung**.
2. **X02 (10:00-Nachricht):** PF 4,5, alle Kontrollen klar, aber nur **12 Trades**.
   - Der Burst-Proxy (≥ 4 × Trades/min der 10 min davor) greift um 10:00 selten, weil die Basis 09:50–10:00 schon sehr aktiv ist.
   - Nicht auswertbar. Ein Kalender mit den tatsächlichen 10:00-Veröffentlichungen wäre die Voraussetzung für einen echten Test.
3. **Fortsetzungs-Scalps nach Mikro-Ereignissen verlieren deutlich** (X06 Groß-Print, X08 3-s-Kaskade).
   - Trefferquote 15–17 %; der Stop von 10–12 Ticks wird meist erreicht, die Bewegung kehrt um.
   - Ein Einstieg nach dem Ereignis mit 100 ms Latenz kauft das Ende des Impulses.
   - Das deckt sich mit PULSE IMPULSE (verworfen) und den Befunden zu Drift-Bursts.
4. **X01 (08:30, 5 min Fortsetzung)** ist netto negativ; die Short-Seite ist signifikant negativ. Mit S6 H04 (Umkehr über 55 min,
   ebenfalls kein Überlebender) gibt es um 08:30 weder in die eine noch in die andere Richtung einen handelbaren Vorteil.
5. **X04/X05 (Stop-Lauf an Vortages- bzw. ON-Extrem):** Die Bedingung „erster Bruch mit Volumen-Burst im Fenster“ trat nur 22- bzw.
   23-mal ein, beide netto negativ.
6. **X07: 0 Ereignisse, ein Definitionsproblem, offen benannt.**
   - Die Kombination „60-s-Volumen ≥ Tages-q99“ und „|Imbalance| ≥ 0,5“ und „≥ 8 Ticks in Imbalance-Richtung“ kommt im MNQ nicht vor.
     Fenster mit sehr hohem Volumen sind zweiseitig.
   - Wird nicht nachgebessert. Eine neue Version wäre eine neue Vorregistrierung.

## Was die Kostenstruktur unmöglich macht

- **Rechnung:** Mit Markt ein/aus kostet ein Trade 3,56 Ticks (S1) bzw. 5,56 Ticks (S2).
  - Bei 1–5 min Haltedauer brauchen wir einen Brutto-Erwartungswert von mindestens etwa 4–6 Ticks je Trade.
  - Das beste gemessene Ereignis mit vielen Trades (X03) liefert 2,0 Ticks, alle anderen ≤ 0.
- **Gebührenanteil:** Die Gebühren allein (0,39 USD je Seite = 1,56 Ticks je Round-Trip) verbrauchen bei X03 77 % des Bruttos,
  ohne Slippage.
  - Selbst ein Limit-Einstieg ohne jede Slippage ließe bei X03 nur ≈ 0,5 Ticks übrig.
  - Limit-Fills sind zudem nachweislich adversen selektiert (Studie 4, DeLise 2024). Ohne Bid/Ask- und Queue-Daten ist das nicht
    ehrlich modellierbar.
- **Folgerung:** Auf MNQ mit diesen Kosten und nur Trade-Daten ist ein Scalp mit 1–5 min Haltedauer nur über **seltene Ereignisse mit
  großer Bewegung** denkbar.
  - Die einzigen Kandidaten dieser Art (Makro-Veröffentlichungen) liefern ohne Veröffentlichungskalender zu wenige Ereignisse (X02)
    oder keinen Vorteil (X01).
  - Häufige Mikro-Ereignisse (X03, X06, X08) haben entweder zu kleine oder negative Bruttovorteile.
- **Was einen echten Fortschritt bräuchte (Entscheidung beim Nutzer):**
  - (a) Ein Makro-Kalender (08:30/10:00 mit Ereignistyp), um X01/X02 und Pre-Release-Drift sauber zu testen.
  - (b) Bid/Ask- bzw. L1-Daten für ehrliche Limit- und Queue-Modelle, die die Kosten von X03 senken könnten.
  - (c) Größere Haltedauer (≥ 30 min). Dort liegen C02 und die Trendbefunde; das ist aber kein Scalping mehr.

## Mehrfachtest

- Batch 8, Holm über 8. N_bekannt = 75 + 8 = **83**, N_konservativ = **113** (aus dem Log beim Auswerten, inklusive bis dahin
  geloggter Einträge der parallelen Studie).
- Log nach dem Eintrag: 85 Einträge.
