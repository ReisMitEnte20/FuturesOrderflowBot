# PROJECT ALPHA IV – Executive Summary (2026-12-16)

> **Nachtrag Phase 2 (20.12.2026):** Phase 2 brachte keinen neuen robusten Kandidaten.
> - P1 ist korrigiert (86 Trades / 4.553 USD).
> - P0 und P1 halten 3 Ticks Slippage aus (P0 4.194, P1 4.421 USD).
> - OIP-P, die einzige mit freien Daten unabhängig prüfbare P0-Komponente, ist auf NQ 2023–2025 **nicht bestätigt**.
> - Charge 3 umfasste 12 Hypothesen-IDs; alle sind verworfen oder nicht robust.
> - Literatur: 2.060 Bewertungen, 108 Volltexte, 125 Mechanismen.
>
> Siehe `ALPHA4_PHASE2_RESULTS.md`.

## Ergebnis in einem Satz

ALPHA IV hat **keine neue MNQ-Strategie gefunden, die P0 schlägt oder sinnvoll ergänzt**. P0 bleibt Referenz. P0s eigene Evidenz ist nach Korrektur für die ca. 18.500 bereits verbrauchten Versuche aber schwach (Deflated Sharpe 0,048).

## Was gemacht wurde

| Bereich | Umfang |
|---|---|
| Literatur | ca. 51.800 eindeutige Einträge gefunden und automatisch gescreent. **389 Abstracts gelesen** (261 neu), **41 Volltexte abschnittsweise**, keine Stufe 5 oder höher. 68 Mechanismen extrahiert, 24 als implementierbar markiert |
| Daten (nur frei, nichts gekauft) | 97 Datensätze mit Qualitätsprüfung (17 OK, 75 WARN, 5 FAIL). Event-Termine FOMC/CPI/NFP. NQ 1m 2023–2025 (Kaggle, Herkunftsvorbehalt). Echte MNQ-Ticks: 1 Tag PARTIAL |
| Vorregistrierung | Charter, Validierungsprotokoll und Hypothesenregister. Jede Charge wurde **vor** dem Lauf eingetragen und für Charge 2/P separat committet |
| Experimente | 21 Hypothesen-IDs, 122 Konfigurationen (Budget 1.500). Charge 1: 12 Tageshypothesen 1999–2026 + Intraday-Momentum. Dazu FOMC, Charge 2 (3 Literatur-Mechanismen auf NQ 1m) und Charge P (2 P0-Filter) |
| Prüfung | Matched Controls, Holm, Block-Bootstrap, versiegelter Zeitraum (einmal geöffnet für H4-D05R), DSR, White RC, Hansen SPA, Kausalitätstests |
| Prop | eigener Lucid-Simulator. P0 exakt reproduziert (172 Trades / 4.386 USD; fair60 59/129 und 51/129). Regelvarianten für widersprüchliche Lucid-Angaben |
| Dashboard | `/alpha` → „ALPHA IV Lab“ mit 5 Ansichten. Nur lesend, Browser-Abnahme 35/35 in 5 Breiten |

## Befunde

1. **Alle registrierten Hypothesen sind verworfen**, außer H4-D05R (Umkehr nach großer Vortagsbewegung).
   - H4-D05R bestand die Validierung (p = 0,0006).
   - Auf den versiegelten Daten war es formal netto positiv, aber nicht robust: p = 0,33, ohne die besten 5 Trades −5.202 USD, MaxDD größer als das Kontolimit.
   - Es erreicht in keiner Lucid-Evaluation das Ziel. Mit P0 im selben Konto entstehen mehr FAILED-Konten.
   - Status: **EXPLORATORY**.
2. **Literatur-Effekte überleben MNQ-Kosten nicht.** Kalender, Momentum, Reversal und Opening-Effekte sind auf unabhängigen Daten nicht besser als Zufall bei gleicher Uhrzeit. Das deckt sich mit ALPHA I–III und mit mehreren vorregistrierten Negativstudien der Literatur.
3. **P0:**
   - Die Pass-Rate (59/129 bis Tag 60) beruht auf 9 Markttagen der beforschten 2026-Daten, ohne Holdout und ohne Forward-Beleg (0 Forward-Tage).
   - Geld je LucidFlex-Konto bis Tag 120: Median ca. 505 USD, Mittel 689 USD vor Gebühr.
   - LucidPro zahlt im Median nichts.
   - Bei 2 Ticks verlieren 17 von 87 Funded-Konten.
   - Der Median-Monat beträgt 0 USD. Für 180 und 365 Tage ist die Prognose **NICHT BELASTBAR SCHÄTZBAR**.
4. **Mikrostruktur** (Orderflow-Imbalance, VPIN, Absorption, das persönliche 4RxV-Muster) bleibt **WAITING_FOR_TICKS**. Echte MNQ-Ticks fehlen.

## Empfehlung

- Keine neue Handelslogik installieren.
- Keine bezahlten Evaluationen auf Basis dieser Zahlen kaufen, bevor Forward-Daten vorliegen.
- Zuerst den Forward-Shadow-Lauf für P0/P1 tatsächlich starten, dann echte Ticks beschaffen. Danach die offenen P0-nahen Mechanismen (Range-Ziel, Zeit-Exit, Value-Area-Rand) vorregistriert testen.
- Details: `ALPHA4_NEXT_STEPS.md`.

## Dokumente

- **Charter und Regeln:** `ALPHA4_RESEARCH_CHARTER.md`, `ALPHA4_VALIDATION_PROTOCOL.md`, `ALPHA4_HYPOTHESIS_REGISTER.md`
- **Daten:** `ALPHA4_DATA_SOURCES.md`, `ALPHA4_DATA_REGISTER.md`
- **Literatur:** `ALPHA4_LITERATURE_REVIEW.md`
- **Prop-Regeln:** `ALPHA4_PROP_RULES.md`
- **Strategien:** `ALPHA4_STRATEGY_REGISTRY.md`, `ALPHA4_REJECTED_STRATEGIES.md`, `WHAT_WE_ALREADY_TRIED.md`, `P0_REFERENCE_MAP.md`
- **Ergebnisse:** `ALPHA4_STATISTICAL_AUDIT.md`, `ALPHA4_EVALUATION_RESULTS.md`, `ALPHA4_FUNDED_RESULTS.md`, `ALPHA4_INCOME_FORECAST.md`
- **Replikation und Ausblick:** `ALPHA4_REPLICATION.md`, `ALPHA4_NEXT_STEPS.md`
