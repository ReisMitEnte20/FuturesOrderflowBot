# PULSE GLOBAL v1.0 – P1-Durchführungsprotokoll (vor jedem Ergebnis festgelegt)

Ergänzt die eingefrorene Spezifikation `PULSE_GLOBAL_RESEARCH_SPEC_v1.md` dort, wo sie Durchführungsdetails offen lässt.
Es ändert keine Signal-, Risiko- oder Gate-Regel. Festgelegt am 2026-12-23, bevor ein P1-Ergebnis existierte
(Experimentprotokoll: 0 PULSE-Läufe). Umsetzung: `research/genesis-engine/pulse_p1.py`.

## 1. Datenbasis

- Zeitraum DEV 2021-01-01 … 2024-06-30. Zugriff `check_use(DEV, "development")`. Jeder Lauf kommt ins Experimentprotokoll.
- Bewertet werden nur Tage mit Status `COMPLETE_SINGLE_SOURCE` bzw. `COMPLETE`.
- Gesondert berichtet und nicht bewertet werden `PARTIAL`, `CONTRACT_UNCERTAIN`, `MISSING` und Tage ohne Manifest.
  Fehlende Trades werden nicht aufgefüllt.
- **Historie über ausgeschlossene Tage hinweg:** Ein ausgeschlossener Tag mit Daten aktualisiert die Vortagsreferenzen.
  Das betrifft die Level und die Referenzverteilungen. Das entspricht dem Live-Betrieb, in dem ein Aufnahmeloch ebenfalls
  in die Referenz eingeht. Ein Tag ohne Daten wird übersprungen.
- **Ausgeschlossene Tage mit Daten werden simuliert, aber nicht bewertet.** Sie gehen weder ins Gate noch in die Statistik.
  Der Bericht nennt sie gesondert (Spezifikation §7):
  - Anzahl;
  - Lücken laut Manifest;
  - Netto M0 je Variante;
  - Netto „mit und ohne“ diese Tage.
- **Rolltag:** Am Rolltag gelten nur Intraday-POIs (`roll_day=True`). Ein Tag ist Rolltag, wenn mindestens eines gilt
  (konservativ, alle drei Bedingungen):
  - Der CME-Rollkalender wechselt den Front-Kontrakt gegenüber dem Vortag.
  - Das Manifest meldet einen Preissprung.
  - Im Rollfenster (−3 … +6 Kalendertage um den CME-Termin) ist die Eröffnung ≥ 100 Punkte vom Vortagsschluss entfernt.
    Das ist beim ersten Trade des Tages bekannt, also kausal.
  - Grund (roll_scan 2024–2026): Der ATAS-Endloskontrakt wechselt am CME-Rolltag oder **einen Tag später**, zum Beispiel
    am 17.12.2024 statt am 16.12. Mit dem Kalender allein würden am Folgetag Vortagslevel des alten Kontrakts benutzt.
- **Parallelisierung:** DEV wird in Abschnitte geteilt. Jeder Abschnitt beginnt mit 20 Aufwärmtagen aus DEV, außer dem
  ersten Abschnitt. An Aufwärmtagen wird nur die Historie gebildet, ohne Signale oder Bewertung.
  - Alle Referenzen der Historie sind auf 20 Tage begrenzt.
  - Der FLOW-Speicher (λ = 0,9999 je Trade) ist nach einem Tag praktisch vergessen.
  - Das Ergebnis ist deshalb gleich dem eines rein sequenziellen Laufs. Das wird per Stichprobe geprüft.
  - **Korrektur der Umsetzung, 23.12.2026, vor jeder Ergebnisansicht:** Die Stichprobe an der Abschnittsgrenze
    30.09.2022 (Einzellauf ab 05.08.2022) zeigte, dass der erste Aufwärmtag den FLOW-Speicher kalt startet und seine
    |U|-Referenzen 20 Tage in der FLOW-Schwelle bleiben. Ab Tag 21 war der Einzellauf bitgleich, am Tag 20 nicht.
    Die Aufwärmphase beträgt deshalb **21 Tage** (Historienlänge + 1). Der erste Lauf mit 20 Tagen wurde verworfen,
    ohne Ergebnisse anzusehen, und neu gerechnet. Am Prüfverfahren und an den Regeln ändert sich nichts.
  - Der erste DEV-Abschnitt beginnt ohne Vorlauf, es werden keine Y2020-Daten benutzt. IMPULSE und FLOW sind dort erst nach
    10 Referenztagen aktiv.

## 2. Ausführung

- Ausführer `fastexec.run_signals`, gleiche Regeln wie `tickengine.run_day` (Äquivalenztest).
  - Markt-Einstieg.
  - Latenz: Primär 100 ms.
  - Slippage: Primär 1 Tick bei Ein- und Ausstieg.
  - Ziele nur bei Durchhandeln um +1 Tick.
- Risiko wie JSON `risk`; ein `RiskManager` je Variante und Tag.
  - Größe vor dem Auftrag mit 2 Ticks Reserve.
  - Überschreitung wird berichtet, nicht nachträglich angepasst (KEEP).
- Kosten aus `config/fees/amp-rithmic-mnq.example.json` und `config/instruments/mnq.example.json`.
- Konfigurationen je Variante:

| Name | Slippage | Latenz | Management |
|---|---|---|---|
| M0 | 1 | 100 | Referenz (Strukturstop, 2R) |
| S2, S3, S5 | 2, 3, 5 | 100 | M0 |
| L50, L250, L500 | 1 | 50, 250, 500 | M0 |
| REACH | 1 | 100 | ohne Ziel, nur Strukturstop / Time-Exit / Flat (für die Erreichungsquoten) |
| BE30D | 1 | 100 | M0 + BE bei +30 Ticks (beschreibend, kein Hypothesentest) |

- REACH und BE30D laufen **je M0-Trade einzeln** mit demselben Signal und frischem Tagesrisiko. Damit sind die Trades
  gepaart und hängen nicht davon ab, ob sich Positionen überlappen.
- Erreichungsquote +X Ticks vor dem ursprünglichen Stop: aus REACH. Ein Trade zählt, wenn seine MFE ≥ X ist, bevor
  Stop, Time-Exit oder Flat-Zeit greifen. X = 10/20/30/40/50/60/80/100.
- BE+30-Wirkung: Vergleich der Trades aus M0 und BE30D mit gleichem Signal.
  - Vorzeitig beendete spätere Gewinner: M0-Gewinner, die in BE30D beim BE-Stop schließen.
  - Verhinderte Verluste: M0-Verlierer, die in BE30D beim BE-Stop schließen.
  - Nettoeffekt nach Kosten.

## 3. Zufallskontrolle (je Variante, 20 Seeds 1…20)

- Für jeden ausgeführten M0-Trade der Variante gibt es einen Zufallseinstieg.
  - Gleicher Tag und gleiches Segment: S2 vor 09:30 ET, S4 ab 09:30 ET bis zur letzten Einstiegszeit.
  - Gleichverteilt über die Trades des Segments.
  - Gleiche Richtung, gleicher Stopabstand vom Fill in Ticks, gleiches Zielmodell 2R, gleiche Haltedauergrenze.
  - Gleiche Ausführung und gleiches Risiko wie M0.
- Der Zufallsgenerator ist `numpy.random.default_rng([seed, JJJJMMTT, Variantennummer])`.
- Gepaarter Vergleich: Tagesreihe Variante minus Mittel der 20 Kontrollreihen, Tages-Block-Bootstrap wie unten.

## 4. Statistik

- Tagesreihe: Nettosumme je bewertetem DEV-Tag, 0 an Tagen ohne Trade.
- Block-Bootstrap: zirkulär, Blocklänge 5 Handelstage, 5.000 Wiederholungen, Seed 1.
  - Einseitiger p-Wert für Mittelwert > 0.
  - p = (1 + #{m*_zentriert ≥ m}) / (B + 1), wobei m* aus der um den Mittelwert zentrierten Reihe gezogen wird.
- Holm-Bonferroni über die 19 P1-Hypothesen (mittlerer Tagesnettowert > 0). BH-q wird berichtet.
- Deflated Sharpe nach Bailey/López de Prado:
  - Tages-Sharpe, Anzahl Versuche 19, Varianz der 19 Tages-Sharpes, Schiefe und Kurtosis der Tagesreihe.
- PF = Summe Nettogewinne / |Summe Nettoverluste| je Trade.
- Erwartungswert = Mittel des Nettos je Trade.
- Drawdown auf der kumulierten Tagesreihe.
- „Ohne beste Tage“: ohne die 5 besten Tage.
- Gate P1 exakt nach JSON `gates.P1`:
  - Netto bei S2 > 0.
  - Kontrolle gepaart p < 0,10.
  - Holm-p ≤ 0,20.

## 5. Regime (für die Aufteilung in P1 und den Filter in P4; Umsetzung `regime.py`)

- Grundlage sind Minutenkerzen ab Sessionbeginn.
  - Eine Entscheidung in Minute m nutzt nur vollständige Minuten < m.
  - Minuten ohne Trade übernehmen den letzten Schluss.
- TREND/RANGE: Effizienzquote über 60 Minuten aus Minutenschlüssen.
- COMPRESSION/EXPANSION: ATR 15 / ATR 120 aus der True Range der Minutenkerzen.
- HIGH/LOW VOLATILITY: Spanne der letzten 60 Minuten gegen dieselbe Session-Minute der 20 Vortage (Q80/Q20).
  - Nötig sind mindestens 10 Referenztage, sonst `NA`.
- HIGH/LOW ACTIVITY: Trades der letzten 15 Minuten / Median derselben Session-Minute der Vortage (1,5 / 0,67).
- `NOT_HIGH_VOL` gilt bei MID_VOL oder LOW_VOL.
- Zuordnung (JSON `mapping`) als UND-Verknüpfung: Alle genannten Labels müssen zur Signalminute vorliegen.
  Beispiel RETEST: TREND **und** EXPANSION.
- P4 vergleicht gefiltert gegen ungefiltert gepaart je Tag: Tagesnetto gefiltert minus ungefiltert, Block-Bootstrap,
  p < 0,10.
