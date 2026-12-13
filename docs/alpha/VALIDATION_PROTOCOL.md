# PROJECT ALPHA – Validierungsprotokoll

Verbindlich für jede Studie. Umsetzung: `src/TradingBot.Alpha/AlphaStats.cs`, `src/TradingBot.AlphaLab/StudyRunner.cs`, `StudyAnalyses.cs`.

## 1. Vor dem Lauf

1. **Reproduktion grün** (`AlphaLab repro`): Die gemeinsame Engine reproduziert V1/B/R0/Lucid-Referenzen exakt. Sonst keine Forschung.
2. **Registrierung** (`runs/<ID>/prereg.json`): Hypothese/H0, Suchraum, Maximalzahl Versuche, Budget, Abbruchkriterien, Auswahlregel, Validierungsplan, Hash aller Arme, Daten-/Engine-/Signalversion.
   Ändert sich danach Hypothese, Suchraum, Auswahl, Validierung, Arme oder Daten, **verweigert der Runner den Lauf** → neue Studie mit neuer ID.
3. Jede Variante ist ein Versuch und landet in der Registry (`alpha.db`), auch verworfene und Kostenstress-Läufe („Extra-Versuche“).

## 2. Simulation

- 1m-OHLC + Footprint; Entscheidung am Kerzenschluss, Fill am nächsten Open ± Slippage; Stop vor Ziel in mehrdeutigen Kerzen; Close-out 5 min vor Sessionende.
- Richtungs-/Session-/Familienfilter **vor** der Positionslogik (eine weggelassene Position gibt spätere Signale frei) – kein nachträgliches Herausfiltern.
- Kosten aus `config/` (MNQ 0,50 USD je Seite Lucid; Slippage 1 Tick Standard, Stress 2/3 Ticks und Gebühr +50 %).
- Lucid-Konten wie E60: ergebnisunabhängige Starts (30 Tage lückenlos beobachtbar), fair60 = 60 Tage beobachtbar, „nicht überlappend“ = jeder 30. Kalendertag.

## 3. Daten-Trennung

- Training = bis 31.08.2026, Prüfung = ab 01.09.2026. **Beide sind Forschungshistorie** (V1/OIP-P wurden auf allen 448 Sessions entworfen) – die Prüfhälfte ist eine Plausibilitätskontrolle, kein Holdout.
- **Neue Vorwärtsdaten (nach 24.11.2026) sind von jeder Optimierung ausgeschlossen** und werden nur für vorab registrierte Bestätigungstests genutzt.
- Kein Ersatz durch ES/MES/NQ-Daten.

## 4. Statistik (über die gesamte Suchfamilie)

| Methode | Einsatz |
|---|---|
| Permutationstest (10.000) + **Holm** (FWER) und **Benjamini-Hochberg** (FDR) | Mehrfachtests (ALPHA-001, ALPHA-004/007) |
| **PBO** per CSCV (10 Monatsblöcke, 252 Aufteilungen) | Überanpassung der Auswahl (ALPHA-002, -008) |
| **White Reality Check** (stationärer Block-Bootstrap der Tagesreihen, L = 5) | Ist der beste Versuch besser als Zufall, gegeben alle Versuche? |
| **Deflated Sharpe** (N = Zahl der Versuche) | Sharpe-Inflation durch Suche |
| Nachbarschaftsstabilität, ±1 Stufe, Leave-best-out (ohne beste 1/3/5/10 Trades, ohne besten Tag/Monat) | Einzelspitzen erkennen |
| Kostenstress (2/3 Ticks, Gebühr +50 %) | Ausführungsrobustheit |
| Block-Bootstrap ganzer Handelstage | Konten-/Geldverteilungen (ALPHA-006) |

Noch nicht umgesetzt: Hansen SPA, Walk-Forward mit rollierender Neuoptimierung, Purged/Embargo-CV (für ML), ±10/20 %-Parameterstörung als eigener Test.

## 5. Bewertungsstufen

- **verworfen** – mindestens ein registriertes Kriterium verfehlt.
- **Forschungskandidat** – alle registrierten Kriterien erfüllt, aber Familientest (Reality Check) nicht signifikant.
- **statistisch belastbar** – zusätzlich Reality Check p < 0,05 über die ganze Suche.
- **Handelsfreigabe** – gibt es in PROJECT ALPHA nicht. Nur der Nutzer entscheidet, nach einem bestandenen Vorwärtstest auf neuen Daten.
