# Entscheidungsvorlage 12:00 – Was machen wir mit den Reserve-Daten 2019/2020?

*(Aktualisiert nach Studie 11 und dem Audit von C02. Die frühere Fassung verglich nur N03X und K02X und empfahl „aufheben“.)*

**Kurz:** Die Daten von Mai 2019 bis Dezember 2020 sind noch unberührt. Man kann sie **genau einmal** für einen Nachtest benutzen.
Es gibt drei Kandidaten:

| Kandidat | Idee | Stand in DEV |
|---|---|---|
| **N03** | starke erste Handelsstunde → bis Schluss halten | knapp gescheitert |
| **K02** | an Trendtagen den Rücksetzer an den VWAP handeln | knapp gescheitert |
| **C02 „Rauschband“** (Studie 11) | Ausbruch aus dem für die Uhrzeit üblichen Schwankungsband → mitgehen, bis der Preis unter Band/VWAP zurückfällt, spätestens bis Schluss | besteht **alle** DEV-Prüfungen außer dem alten Timing-Placebo, und das Audit zeigt, dass dieses Placebo hier unfair ist |

## Vergleich

| | N03X | K02X | **C02X** | Daten aufheben |
|---|---|---|---|---|
| Erwartete Trades 2019/20 | ≈ 85 | ≈ 248 | **≈ 330** | – |
| Bestehenschance, **wenn die Strategie wirklich funktioniert** | ≈ 22 % | ≈ 15 % | **≈ 68 %** | – |
| Bestehenschance **realistisch** (Effekt halb so groß wie in DEV) | ≈ 9 % | ≈ 4 % | **≈ 21 %** | – |
| Risiko „besteht, obwohl nichts dran ist“ | ≈ 4 % | ≈ 0,5 % | **≈ 2 %** | – |
| Stand in DEV | Kontrolle verfehlt, long-lastig, 166 Trades | Zufallsrichtung, Holm und Beta verfehlt | +12.146 USD, PF 1,36 (Schluss 15:59); alle 4 Jahre und beide Seiten positiv; Holm 0,001; Beta p 0,001; faire Timing-Kontrolle 0/20 | – |
| Verbrauch der Reserve | Trend-/Fortsetzungsfamilie | dieselbe Familie | dieselbe Familie | nein |

**Woher die Zahlen kommen:**
- Simulation aus den DEV-Daten 2021–2024, 400 Durchläufe, mit allen festen Bestehensregeln der Entwürfe.
- Bei C02X schon mit Schluss 15:59 und mit der fairen Timing-Kontrolle gerechnet.
- Skripte: `power_x.py` (N03X, K02X) und `power_c02x.py` (C02X).

**Alle drei gehören zur selben Familie** (eine Tagesbewegung fortsetzen). Wer einen testet, hat die Reserve praktisch auch für die
anderen verbraucht. Es kommt also nur **einer** in Frage, oder keiner.

## Was das Audit ergeben hat (unabhängige Prüfung von C02, `STUDY11_C02_AUDIT.md`)

- **Kein Datenleck.** Die Regel benutzt nur Informationen, die zum Entscheidungszeitpunkt vorliegen. Abgesichert ist das mit 6 gezielt
  eingebauten Fehlern, die alle erkannt wurden.
- **Tickgenau = Balken:** alle 739 Trades auf den Cent gleich (0,00 USD Abweichung).
- **Das alte Timing-Placebo ist für diese Regel unfair:** 88,5 % seines Gewinns kommen aus Einstiegen *vor* dem Signal, mit einer
  Richtung, die man dann noch nicht kennen kann.
- **Die faire Timing-Kontrolle (a″):** gleiche Richtung, zufällig *später* einsteigen, gleich lange bis Schluss halten. Sie schlägt das
  echte Signal in **0 von 20** Fällen. Der Zeitpunkt des Signals trägt also Information.
- Eine erste Variante der fairen Kontrolle, (a), ist in die Gegenrichtung verzerrt und wird **nicht** verwendet. Grund: Die Regel
  steigt bei Rücksetzern aus, ein späterer Einstieg kauft dadurch im Mittel schlechter.
- **Gefundene Abweichung:** Im Code von Studie 11 lief der Tagesschluss bis 16:59 statt wie vorgeschrieben bis 15:59. C02X nutzt
  15:59, wie es im Protokoll und im Paper steht.
  - Das ist eine Korrektur, keine Optimierung: Mit 15:59 ist das DEV-Ergebnis sogar etwas **schlechter** (+12.146 statt +13.618).
- **Vorbehalte:**
  - Der Deflated Sharpe ist nur 0,19.
  - Knapp die Hälfte des Gewinns stammt aus den 10 besten Tagen.
  - Die Short-Seite ist schwächer.
  - DEV haben schon viele Studien gesehen.

  Deshalb braucht es den Test auf neuen Daten.

## Passt das zur früheren Empfehlung „aufheben“?

Früher stand hier: **„Daten aufheben – die Reserve ist am wertvollsten für den ersten Kandidaten, der das DEV-Gate vollständig
besteht.“** Für N03 und K02 bleibt das richtig: Beide bestehen das DEV-Gate klar nicht, und ihre Tests wären zu schwach (4–9 %
realistisch).

**C02 ist der Kandidat, für den wir die Reserve aufgehoben haben, mit einem ehrlichen Vorbehalt:**
- C02 besteht jede inhaltliche DEV-Prüfung:
  - Gewinn nach Kosten;
  - jedes Jahr positiv;
  - Long und Short positiv;
  - besser als jede Zufallsrichtung;
  - besser als „immer long“;
  - Mehrfachtest-Korrektur.
- Gescheitert ist C02 nur am alten Timing-Placebo, und das Audit belegt, dass dieses Placebo hier mit Zukunftswissen arbeitet.
- **Der Vorbehalt:**
  - Die faire Ersatzkontrolle (a″) wurde **nach** dem Ergebnis formuliert.
  - Streng genommen hat C02 das DEV-Gate also nicht vollständig bestanden.
  - Darum gilt (a″) nur auf unberührten Daten und wird im Mehrfachtest mitgezählt.
  - Genau diese Klärung leistet C02X.

## Empfehlung: **C02X auf 2019/2020 laufen lassen, wenn der Nutzer zustimmt**

- **C02X statt N03X oder K02X.**
  - Etwa 3- bis 5-mal mehr Teststärke: ≈ 68 % bei echtem Effekt, ≈ 21 % bei halbem.
  - Sehr kleines Fehlalarm-Risiko (≈ 2 %).
  - Der einzige Kandidat, der in DEV fast alles besteht und unabhängig geprüft ist.
- **Nur einer.** N03X und K02X entfallen, weil C02X die Reserve für diese Familie verbraucht.
- **Die Audit-Bedingungen sind erfüllt:**
  - kein Leck;
  - Abweichung tickgenau gegen Balken 0,00 USD, Grenze 1 USD;
  - faire Timing-Kontrolle in DEV 0/20, also p < 0,05.
- **Was ein Bestehen bedeutet:** noch **kein** Handel. Danach kommen, jeweils nur mit eurer Freigabe:
  1. VAL 2H2024, einmal;
  2. FINAL 2025, einmal;
  3. Forward bzw. Lucid nur im Simulator.
- **Was Durchfallen bedeutet:** Die Rauschband-/Trendfamilie wird geschlossen. Keine Varianten, auch nicht „Schluss 16:59“ oder „halten
  bis Schluss“.

**Nichts davon wurde ausgeführt:** kein Lauf auf 2019/2020, kein Lock, kein Cache-Bau, keine Änderung am Register.

**Grundlage:**
- Entwürfe: `STUDY_N03X_PROTOKOLL_ENTWURF.md`, `STUDY_K02X_PROTOKOLL_ENTWURF.md`, `STUDY_C02X_PROTOKOLL_ENTWURF.md`
- Audit: `STUDY11_C02_AUDIT.md`
- DEV-Ergebnisse: `STUDY5_ERGEBNIS_DEV.md`, `STUDY7_ERGEBNIS_DEV.md`, `STUDY11_ERGEBNIS_DEV.md`
