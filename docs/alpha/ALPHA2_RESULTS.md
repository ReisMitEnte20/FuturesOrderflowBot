# PROJECT ALPHA II · Ergebnisse Team CLAUDE (ALPHA2-PAIR-01, CLAUDE-CASH-01)

Stand 2026-12-13. Branch `research/alpha2-pair` (nicht gemergt, nicht gepusht). Nur Simulation auf mehrfach genutzter Forschungshistorie
(448 Sessions, 02.01.–24.11.2026, Datenversion a43d6e8dba26ad30, 1m-Näherung). Keine Freigabe, keine Kaufempfehlung. B/R0 bleibt unverändert.
Register: [ALPHA2_PAIR_REGISTER.md](ALPHA2_PAIR_REGISTER.md) (v1 vor jedem Lauf, v1.1 strengere Lesart der Unklar-Schwelle).
Privates Paket: `<Exportordner>/ALPHA2_PAIR_CLAUDE.zip` (nie ins Repo). Dashboard: `/alpha?view=compare`.

## Entscheidung

**Keine Variante ist Beobachtungskandidat. B/R0 (P0) bleibt.** P1 „nur Short“ erfüllt alle harten Bedingungen, ist aber nach Registerregel v1.1 **unklar**:
Bei 1 Tick besteht P1 nur 2 Starts mehr (61 vs. 59, dabei 16 neu bestanden und 14 verloren). Bei 2 Ticks sind es 10 mehr (61 vs. 51).
Die Richtungswahl ist zudem eine Eigenschaft dieses Jahres: Ab September bringt P0 bei 1 Tick mehr als P1 (2.159 vs. 1.808 USD).
P2 bis P5 sind verworfen. P4 und P5 sind identisch und unterscheiden sich von P0 nur am 13.11.

## Belege

- **Referenz exakt:** P0 172 / 4.386 USD (1 Tick), 172 / 4.232 USD (2 Ticks), V1 142 / 3.849,50. Abgleich Trade für Trade (Signal, Reihenfolge, Zeiten, Preise, Grund, Stop, Ziel, Kosten, Netto)
  gegen den Referenzbestand 20261213 und die gespeicherten e30-Kandidaten. Konten 15/165 (Tag 30), 81/165 und 59/129 (Tag 60).
- **fair60 Tag 60, bestanden (2 Ticks / 1 Tick):** P0 51/59 · P1 61/61 · P2 0/0 · P3 49/55 · P4 51/59 · P5 51/59. Verluste überall 0. Risiko-Sperren: P0 4/1, P1 0/0, P2 14/14.
- **Stress (2 Ticks):** ohne 13.11. P1 61 vs. P0 51; ohne 25.06./31.07./20.10. P1 42 vs. P0 20.
- **Kontrollfall 13.11.:** #175 V1 London Long 09:32–09:56 UTC (−34 USD), danach #176 OIP-P NY Short, Entscheidung 14:56 UTC.
  P0 sperrt #176 per Tagesregel (durch #175); P1 nimmt #176, weil #175 dort per Richtungsfilter fehlt (+467 USD); P3–P5 nehmen beide.
  Einziger weiterer Tag mit Tagessperre: 21.10. (#152 nach #151, gleiche Session und Richtung; Einstieg 07:27 = Ausstieg von #151).
  Darum P1 + P2 = 86 + 87 = 173 statt 172.
- **Literatur:** sechs neue Mechanismen mit Gegenstudien ([ALPHA2_LITERATURE.md](ALPHA2_LITERATURE.md)). Gewählt und vorregistriert: Montagmorgen-Effekt.
  Ergebnis **nicht bestätigt** (D −30,98 Punkte, p 0,876), unabhängig nachgerechnet.

## Auszahlungen (Details `report_cash.md` im Paket)

- „60 von 60“ = 60 Modellkonten nach bestandener Evaluation, aber nur **7 verschiedene Funded-Pfade**. Die ersten Anträge fallen auf 6 Tage, 40 davon auf den 19.08.
- 56/61 im alten Geldmodell zählt Eingänge statt Anträge (5 Eingänge am 20.10. liegen hinter dem Stichtag) und rechnet die Evaluation bis zur Grenze statt bis Tag 90 (+1 Konto).
- 504,90 USD = Median historischer Kaufdaten bis Tag 120 (87 Starts). ALPHA-006 MC = 0 auf synthetischen Pfaden; ohne die drei Stresstage historisch ebenfalls 0.
- Echter Monatsmedian (volle Kalendermonate) ab Kauf **0 USD**, ab Funded-Start 531,90 USD (P0, 1 Tick). Kauf → erster Eingang im Median 97,5 Tage.
- Flex ohne DLL = gleiche Ergebnisse. Kein Preis angenommen. Maximal kostendeckend bis Tag 120: 637,86 (Mittel) / 504,90 USD (Median) bei P0, 1 Tick.

## Lücken

- Partnerpaket (Python/Codex) lag nicht vor, darum kein Abgleich.
- Pro-LucidScale-DLL-Basis offen; Flex-Consistency-Add-on nicht simuliert.
- Überlappende Starts sind keine unabhängigen Versuche. Kein Holdout. Datenende 24.11.
- Die Dashboard-Breite unter ca. 700 px begrenzt die bestehende App-Seitenleiste.
