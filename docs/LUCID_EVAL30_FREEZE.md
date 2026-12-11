# Eval30 – sechs Kombinationen für die Lucid-50K-Evaluation (Freeze)

Festgelegt am **2026-12-10 vor dem ersten Ergebnislauf**. Konfiguration: [`config/propfirms/lucid-eval30.json`](../config/propfirms/lucid-eval30.json),
Profile [`lucidflex-50k.json`](../config/propfirms/lucidflex-50k.json) (primär) und [`lucidpro-50k.json`](../config/propfirms/lucidpro-50k.json) (separater Vergleich).
Danach keine siebte Kombination, keine Schwellen-, Budget- oder Größensuche. Nur Simulation auf den 448 bekannten Sessions
(Entwicklungsdaten, kein Holdout). Keine Orders, keine Live-Empfehlung, keine Kaufempfehlung.

## Frage

Welche der sechs Kombinationen besteht auf denselben 30-Kalendertage-Startfenstern häufiger als **A/R0 (NY POC V1, 3 MNQ fest)**, und wie viele
Fenster gehen dabei zusätzlich verloren oder bleiben handlungsunfähig? Primär LucidFlex 50K (Ziel 3.000, Consistency 40 %, DLL 1.200 an).
Sekundär LucidPro 50K, getrennt ausgewiesen.

## 1. Signale (unverändert wiederverwendet)

| Signal | Inhalt |
|---|---|
| **A** | NY POC REACTION V1 (`s1-ny-poc` des V2-Standardlaufs, [NY_POC_REACTION_V1.md](NY_POC_REACTION_V1.md)): Vortagsprofil des aufgezeichneten NY-Fensters, Setups A/B, struktureller Stop, Ziel 2R bis Close-Out. Kein neuer Filter. |
| **B** | A plus die vorhandene Ergänzung **OIP-P** (Opening-Impulse-Pullback ohne Delta, [LUCID_21D_FREEZE.md](LUCID_21D_FREEZE.md) Abschnitt 2, Regeln 1–6, 8, 9) – genau dieser Code (`OpeningImpulsePullback`), keine neuen Schwellen. Vorhandene Kombinationsregel: Ergänzung nur, solange am Kontotag noch kein V1-Einstieg ausgeführt wurde; bei gleichem Zeitpunkt V1 zuerst. |

Kandidaten werden je einzeln mit dem vorhandenen `OrderflowV2Simulator` simuliert (Fill nächstes Open ± Slippage, Stop Market, Ziel Limit,
Stop zuerst bei Stop+Ziel in derselben Minute, Close-Out 5 min vor Sessionende).

## 2. Risikomodelle

| Risiko | Regel |
|---|---|
| **R0** | fest 3 MNQ (Referenz) |
| **R1** | Kontrakte = abrunden(300 USD / Risiko je Kontrakt) |
| **R2** | Kontrakte = abrunden(450 USD / Risiko je Kontrakt) |

- Risiko je Kontrakt (zum **Entscheidungszeitpunkt** bekannt): |Signalkurs − Stop| in Roh-Ticks × 0,50 USD + 2 × Gebühr (0,50) + 2 × **geplante** Slippage (1 Tick = 0,50 USD).
  Signalkurs = Schluss der Signalkerze. Der Fill (nächstes Open) ist bei der Größenwahl noch nicht bekannt.
- Obergrenzen für alle Modelle: höchstens **30 MNQ** und das Produktlimit (Evaluation 40 Micros; Flex-Funded-Scaling 20/30/40; Pro 40).
- Verlustpuffer = Kontostand − max(MLL, DLL-Grenze des Tages). R1/R2: Kontrakte so weit reduzieren, dass Kontrakte × Risiko je Kontrakt
  **unter** dem Puffer bleibt. R0: 3 MNQ; reicht der Puffer nicht, wird der Trade ausgelassen (Konto-Veto, gleiche Grenze).
- Passt nicht einmal 1 Kontrakt in Budget oder Puffer → auslassen, Grund gespeichert. Kein Mindestzwang.
- **Kostenstress** (2 Ticks je Fill): dieselbe Größenformel mit der geplanten 1-Tick-Slippage – kein späteres Wissen; nur die Fills verschlechtern sich.
- Eine Position gleichzeitig (ein späteres Signal während offener Position verfällt), kein Nachkaufen, keine Größenerhöhung nach Verlusten,
  kein Aufholtrade, **keine** Begrenzung der Einstiege je Tag, kein D9, kein Gewinnstopp, keine Consistency-Bremse. Gleiche Priorität für alle sechs.

## 3. Konto

| | LucidFlex 50K (primär) | LucidPro 50K (separat) |
|---|---|---|
| Ziel | 3.000 | 3.000 |
| Consistency Evaluation | 40 %: Gewinn ≥ max(3.000; bester Tag / 0,40) | keine |
| Mindesttage | 3 Handelstage | 1 Handelstag |
| MLL | 2.000 EOD-Trailing: Start 48.000, höchster **Tagesschluss** − 2.000, fest 50.100 ab Tagesschluss ≥ 52.100 | gleich |
| DLL | 1.200 an (deine Einstellung), Soft Breach: Rest des Tages gesperrt | 1.200 an; Funded ab Tagesschluss-Hoch ≥ 52.100: max(1.200; 60 % des höchsten Tagesschluss-Gewinns) |
| Funded-Auszahlung | 5 Tage ≥ 150 USD im Zyklus, Zyklus-Netto > 0, 50 % des Gewinns, max. 2.000, min. 500 | Zyklusgewinn ≥ 500, bester Tag ≤ 40 % des Zyklusgewinns, Kontostand − 52.100 ≥ 500; Betrag min(2.000 bzw. ab 2. Auszahlung 2.500; Kontostand − 52.100) |
| Funded-Größe | Scaling 20/30/40 Micros | 40 Micros |

- Das Intraday-Hoch hebt die MLL nie an; verletzt wird sie intraday. DLL-Treffer = Tagessperre, MLL-Treffer = Konto verloren. Das persönliche
  Budget R1/R2 ist eine dritte, getrennte Größe. In der Evaluation wird keine Auszahlung gebucht.
- Offener Verlust: **Hauptwert „offen (sicher)“** (Kerzen vollständig in der Position, bei Stop der realisierte Ausstieg).
- **Unklare Intrabar-Reihenfolge:** je Fenster zusätzlich **günstigster** Ausgang (nur realisierte Verluste, und Stop+Ziel in derselben Minute
  → Ziel zuerst) und **ungünstigster** Ausgang (Extrem der Ausstiegskerze zählt, Stop zuerst). Weichen sie voneinander ab, ist das Fenster
  „unsicher“ und beide Ausgänge werden gezeigt; kein sicherer Pass wird behauptet.

## 4. Startfenster

- Starts = jeder Börsentag mit Daten. Tag 1 = Starttag; Tag 30 = Start + 29 Kalendertage. Wochenenden, Feiertage und Tage ohne Signal zählen als Zeit.
- **Vollständig beobachtbar:** Start + 29 ≤ letzter Datentag und keine Datenlücke im Fenster (Liste in der Konfiguration; fehlende Aufzeichnung ≠ kein Signal).
  Nicht beobachtbare Starts werden mit Grund getrennt gezählt. Die Startliste hängt nicht vom Ergebnis ab und ist für alle 6 × 2 × 2 Läufe identisch.
- Jedes Konto läuft vom Start bis bestanden, verloren oder Tag 30. „Bestanden bis Tag 7/14/21“ wird aus demselben 30-Tage-Lauf abgelesen.
- Überlappende Fenster sind keine unabhängigen Challenges; Anteile sind keine Wahrscheinlichkeiten.

## 5. Messung je Produkt × Modell × Slippage

- vollständig beobachtbare Starts; bestanden bis Tag 7 / 14 / 21 / 30; bis Tag 30 verloren / offen und handelbar / **durch die Risikoregel blockiert**;
- **blockiert** = am Tag 30 offen, und der letzte Kandidat des Fensters wurde wegen Budget, Puffer oder Konto-Veto ausgelassen;
- Median der Kalendertage bis Pass **unter den bestandenen Fenstern**; Netto nach Kosten je Fenster (Median), Max. Drawdown je Fenster (Median/Max),
  Tage mit DLL-Sperre; Flex: Fenster, in denen das Gewinnziel erreicht war, aber Consistency fehlte; unsichere Fenster (Spanne).
- **Paarung gegen A/R0** je Start: zusätzlich bestanden · vorher bestanden, jetzt verloren · vorher offen, jetzt verloren · weiterhin offen (plus Restfälle).
  Für zusätzliche Pässe: entscheidender Markttag = Tag mit dem höchsten Tagesgewinn im Fenster; die drei häufigsten Tage und ihr Anteil werden gezeigt.
- **Funded (nur bestandene Starts, ausschließlich spätere Daten):** neues Konto ab dem nächsten Börsentag, Beobachtung **60 Kalendertage**.
  Fenster nicht vollständig in den Daten oder mit Datenlücke → „nicht lang genug beobachtet“ (unabhängig vom Ausgang).
  Sonst: erste regelkonforme Auszahlung erreicht / vorher verloren / noch offen. Keine Auszahlung aus offenem Gewinn.
- **Kontrolle:** V1 alt (1 MNQ, 0,39 USD/Seite, 1 Tick, ohne Konto) = 142 Trades / +3.880,74 USD exakt; mit 0,50 USD/Seite +3.849,50.
  Alte Läufe werden nicht überschrieben (neuer Ordner `lucid-eval30-runs`).

## 6. Vorab festgelegte Auswahl

**Kandidat für weitere Beobachtung** = die Kombination mit den meisten bestandenen Fenstern bis Tag 30 (Flex, 1 Tick, offen sicher), die
(a) mindestens einen Pass mehr als A/R0 hat und (b) bei **1 und 2 Ticks** nicht mehr verlorene + blockierte Fenster als A/R0 hat.
Gleichstand → das kleinere Risiko (R0 vor R1 vor R2, A vor B). Erfüllt keine Kombination (a) und (b): **kein Kandidat**, stattdessen wird
der Zielkonflikt (zusätzliche Pässe gegen zusätzliche Verluste) gezeigt. Die aggressivste Größe wird nicht automatisch Sieger.

## 7. Quellen (offizielle Lucid-Hilfeartikel, gelesen 2026-12-10)

| Produkt | Artikel (Stand laut Seite) |
|---|---|
| Flex | Evaluation 12945790 (19.10.2026) · Drawdown 12945815 (26.08.2026) · Funded 12945795 (13.10.2026) · Payouts 12945796 (28.07.2026) · Consistency 12945805 (19.10.2026) · Scaling 12945808 (06.05.2026) · Customization 16226050 (20.10.2026) |
| Pro | Evaluation 12890029 (26.08.2026) · Drawdown 12890136 (26.08.2026) · DLL 12890122 (26.07.2026) · Funded 12890069 (26.08.2026) · Consistency 12890109 (26.08.2026) · Payouts 12890092 (21.10.2026) · Customization 16226068 (ohne Datum) |

Alle unter `https://support.lucidtrading.com/en/articles/`. Offen bzw. Annahme: Flex-DLL-Betrag (1.200 = deine Einstellung), ob offene Verluste
intraday gegen DLL/MLL zählen (darum Spanne), Pro-Puffer (Tabelle 52.100, Formeltext widersprüchlich → Tabellenwert), Pro-Mindesttage
(„in one trading day“ → 1), Pro-Anzahl Auszahlungen bis Live (nicht dokumentiert, für die erste Auszahlung unerheblich), Pro-LucidScale-DLL bezogen
auf den höchsten Tagesschluss-Gewinn.
