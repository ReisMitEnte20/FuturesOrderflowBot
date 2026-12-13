# PROJECT ALPHA – Lokale Optimierungs-Engine (AlphaLab)

Läuft ohne Dashboard und ohne Claude-Sitzung, nur lokal, ohne Netzwerk, ohne Orders.

## Starten

| Starter (Repo-Wurzel) | Wirkung |
|---|---|
| `START-ALPHA-RESEARCH.cmd` | Build → `repro` (bricht bei Abweichung ab) → alle registrierten Studien |
| `START-ALPHA-OPTIMIZER.cmd` | breite Suche ALPHA-008 (Latin Hypercube, 10.000 Konfigurationen) |
| `PAUSE-ALPHA-RESEARCH.cmd` | setzt `control/PAUSE` – Studie hält nach dem aktuellen Block (200 Versuche) |
| `RESUME-ALPHA-RESEARCH.cmd` | entfernt PAUSE/STOP |

CLI: `dotnet run --project src/TradingBot.AlphaLab -c Release -- <repro|study <ID|all>|bench|export|status|pause|resume|stop> [--threads N] [--priority normal|below|idle] [--home DIR]`.

## Eigenschaften

- **Deduplizierung:** Versuchs-Id = SHA-256 aus Engineversion, Signalversion, Datenversion, Konfiguration (kanonisches JSON), Kosten und Simulationsmodell. Vorhandene Hashes werden geladen, nie neu gerechnet.
- **Checkpoints:** nach jedem Block in SQLite (`alpha.db`, WAL). STOP oder Absturz → derselbe Befehl setzt fort.
- **Status:** `control/status.json` (erledigt/gesamt, Versuche/s, Restzeit, Threads, Speicher, freier Platz).
- **Ressourcen:** Standard Kerne/2 Threads und Prozesspriorität „BelowNormal“; läuft ATAS (`OFT.Platform`), wird die Parallelität halbiert. Unter 10 GB frei → automatische Pause.
- **Speicherort:** `FOB_ALPHA_HOME` → `%APPDATA%\FOB\alpha-local.json` → `%USERPROFILE%\FOB-Alpha`. Auf diesem PC `F:\FOB-Alpha` (nicht C:, nicht D:\FOB-Ticks).
- **Sampler:** Gitter (ALPHA-001/-002/-003), Latin Hypercube und Zufall (`Optimizer.Lhs/RandomU`), Mehrziel-Auswahl über Pareto-Front (ALPHA-008).
  Noch nicht umgesetzt: Sobol, Bayes/Optuna, evolutionär – bei ~1.600 Versuchen/s (inkl. Speichern) ist der Raum der bestehenden Familien vollständig bzw. dicht abtastbar; adaptive Suche würde die Snooping-Gefahr nur erhöhen.
- **Registrierungspflicht:** jede Studie ist ein `StudyDef` mit Hypothese, Suchraum, Maximalzahl, Budget, Abbruch, Auswahlregel und Validierungsplan.

## Benchmark (24 logische Kerne, 12 Threads)

| Konfigurationen | Backtests/s |
|---|---|
| 100 | 7.212 |
| 1.000 | 11.846 |
| 10.000 | 9.895 |
| mit Lucid-Konten (165 Starts je Konfiguration) | 74 |
| ALPHA-008 inkl. Registry-Schreiben | ~1.600 |

## Neue Studie anlegen

1. In `src/TradingBot.AlphaLab/Studies.cs` (oder eigener Datei) einen `StudyDef` mit neuer ID definieren; in `Studies.All` eintragen.
2. Auswertung in `StudyAnalyses` schreiben – nur die registrierten Regeln, keine nachträglichen Schwellen.
3. `AlphaLab study <ID>` – der erste Lauf schreibt `prereg.json`; danach ist die Registrierung eingefroren.
