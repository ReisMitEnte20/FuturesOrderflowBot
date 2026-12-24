# Entscheidungsvorlage 12:00 – Was machen wir mit den Reserve-Daten 2019/2020?

**Kurz:** Es gibt zwei Kandidaten. Beide sind in DEV knapp gescheitert: **N03** (starke erste Handelsstunde → bis Schluss halten) und
**K02** (an Trendtagen den Rücksetzer an den VWAP kaufen bzw. verkaufen).

Die Daten von Mai 2019 bis Dezember 2020 sind noch unberührt. Man kann sie **genau einmal** für einen solchen Nachtest benutzen.

## Die vier Möglichkeiten

| | A: nur N03X | B: nur K02X | C: beide | **D: Daten aufheben** |
|---|---|---|---|---|
| Erwartete Trades in 2019/20 | ≈ 85 | ≈ 248 | 85 + 248 | – |
| Chance zu bestehen, **wenn die Strategie wirklich funktioniert** | ≈ 22 % | ≈ 15 % | ≈ 33 % (mindestens eine) | – |
| Chance zu bestehen, **realistisch** (Effekt halb so groß wie in DEV) | ≈ 9 % | ≈ 4 % | ≈ 12 % | – |
| Risiko „besteht, obwohl nichts dran ist“ | ≈ 4 % | ≈ 0,5 % | ≈ 4 % | – |
| Verbrauch der Reserve-Daten | ja, für die Familie „Fortsetzung bis Schluss“ | ja, dieselbe Familie | ja, dieselbe Familie | nein |

**Woher die Zahlen kommen:**
- Simulation aus den DEV-Daten 2021–2024, 400 Durchläufe, mit genau den festen Bestehensregeln der Entwürfe: Gewinn, Kosten, „besser
  als immer long“, Short-Seite, Zufallsrichtung, bei K02 zusätzlich das Zeit-Placebo.
- Bei N03X ergibt die Simulation 85 statt der im Entwurf geschätzten 78 Trades; die Gesamtchance ist 22 %. Im Entwurf stand ≈ 38 % nur
  für das Bootstrap-Kriterium.

**Was die Zahlen bedeuten:**
- **Beide Tests sind schwach.** Selbst wenn eine Strategie echt ist, fällt sie meistens trotzdem durch.
  - Bei N03 liegt das an zu wenigen Trades.
  - Bei K02 liegt es am Test gegen die Zufallsrichtung: Die Trades laufen bis Handelsschluss, die Tagesschwankung überdeckt den
    kleinen Vorteil.
- Ein **Bestehen** wäre ein ernstes Signal, vor allem bei K02.
- Ein **Durchfallen** sagt fast nichts, würde die Familie aber per Regel endgültig schließen **und** die Reserve verbrauchen.
- **N03 und K02 sind verwandt.** Beide setzen eine Tagesbewegung bis Schluss fort. Wer einen testet, hat die Reserve praktisch auch für
  den anderen verbraucht.
- Beide sind in DEV schon an Kontrollen gescheitert:
  - N03 am Mechanismus und an der Long-Lastigkeit.
  - K02 an Zufallsrichtung, Holm und Beta.

## Empfehlung: **D – Daten aufheben**

1. Die Chance, mit einem dieser Kandidaten etwas Echtes zu bestätigen, liegt realistisch bei **4–12 %**. Dafür verbrauchen wir die
   einzige saubere Reserve vor VAL/FINAL.
2. Die Reserve ist am wertvollsten für den **ersten Kandidaten, der das DEV-Gate vollständig besteht**. Dann ist sie ein günstiger
   Zwischen-Test, bevor VAL 2H2024 und FINAL 2025 angefasst werden, die nur einmal benutzbar sind.
3. Durchfallen hier würde zwei Ideen schließen, ohne dass wir wirklich etwas gelernt hätten.

**Falls ihr trotzdem testen wollt:**
- **B (K02X)**, weil es das kleinste Fehlalarm-Risiko hat (≈ 0,5 %) und ein Bestehen am meisten bedeuten würde.
- N03X hat zwar die etwas höhere Trefferchance, aber auch ein 8-mal höheres Fehlalarm-Risiko und nur ≈ 85 Trades.
- **C (beide)** nur, wenn ihr die Familie „Fortsetzung bis Schluss“ ohnehin abschließen wollt.

**Nichts davon wurde ausgeführt.** Es gibt keinen Lauf, keinen Lock, keinen Cache-Bau und keine Änderung am Register.

**Grundlage:**
- `STUDY_N03X_PROTOKOLL_ENTWURF.md`
- `STUDY_K02X_PROTOKOLL_ENTWURF.md`
- `STUDY5_ERGEBNIS_DEV.md`
- `STUDY7_ERGEBNIS_DEV.md`
