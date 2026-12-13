# PROJECT ALPHA – Bedienung

## In 3 Schritten

1. **Forschung rechnen:** Doppelklick `START-ALPHA-RESEARCH.cmd` (Repo-Wurzel). Prüft zuerst, ob die Referenz exakt reproduziert wird, dann laufen alle Studien.
   Dauer: < 1 min für alle Studien außer der breiten Suche. Läuft auch, während ATAS aufnimmt (halbe Rechenleistung, niedrige Priorität).
2. **Breite Suche:** `START-ALPHA-OPTIMIZER.cmd`. Anhalten mit `PAUSE-ALPHA-RESEARCH.cmd`, weiter mit `RESUME-ALPHA-RESEARCH.cmd`. Abbrechen ist gefahrlos – Neustart setzt fort.
3. **Ansehen:** Dashboard starten (wie gewohnt Backend `:5034` + React `:5899`) und **Research Lab** öffnen: `http://127.0.0.1:5899/alpha`.

## Was die Bereiche zeigen

Übersicht (Reproduktion, Datenstand, Zahl der Versuche) · Forschung (Studien mit Registrierung und Urteil) · Paper Library · Strategien (Bestand, Baukasten) · Optimizer (Status) ·
Leaderboard (Rangliste ≠ Empfehlung) · Robustheit (Heatmaps, PBO, Reality Check) · Evaluation (Lucid-Größenleitern) · Funded (Geldprognose P5–P95) · Trade Explorer · Datenqualität · Vorwärtstest.
Details: [RESEARCH_LAB_DASHBOARD.md](RESEARCH_LAB_DASHBOARD.md).

## Ergebnisse lesen

- **verworfen** = mindestens ein vorher festgelegtes Kriterium verfehlt. **Forschungskandidat** = alle Kriterien erfüllt, aber statistisch nicht belastbar.
  **belastbar** = zusätzlich nach Korrektur für alle Versuche signifikant. **Handelsfreigabe** gibt es hier nicht.
- Zahlen sind Simulation auf 448 bekannten Sessions (kein Holdout), 1 MNQ, 0,50 USD je Seite, 1 Tick Slippage, falls nicht anders angegeben.
- Funded-Geld: ohne Evaluationsgebühr, ohne Steuern; mehrere Konten mit gleichen Signalen verlieren und gewinnen gleichzeitig.

## Für Codex/ChatGPT

`docs/CODEX_HANDOFF.md` (Projektstand) und das Research-Paket `D:\ALPHA_RESEARCH_EXPORT\` ([RESEARCH_EXPORT.md](RESEARCH_EXPORT.md)).
Das FULL-Paket enthält Marktdaten → nur lokal, bis die Weitergaberechte geklärt sind; das SHAREABLE-Paket enthält keine Rohdaten.

## Sicherheit

PROJECT ALPHA sendet keine Orders, verbindet sich mit keinem Broker, installiert nichts in ATAS und verändert B/R0 nicht.
