# Research Lab (PROJECT ALPHA) – Dashboard

Read-only Oberfläche für die Alpha-Forschung. Keine Order-, Start- oder Stop-Knöpfe; Startbefehle
erscheinen nur als kopierbarer Text. Alle Zahlen stammen aus Forschungshistorie und sind **keine**
Handelsfreigabe.

## Route

React: `/alpha?view=<ansicht>` (Sidebar „Research Lab“).

| view | Inhalt |
|---|---|
| `overview` | Reproduktion, Datenversion, Registry, Studien, Benchmark, Research-Home, Optimizer |
| `research` | Studienliste + Detail (Prereg, Urteil, Kandidaten, generische Sections) |
| `papers` | Paper Library (Filter, Bewertungen) + Mechanismen (Status aus ALPHA-004) |
| `strategies` | Inventar, Lücken, Strategie-Baukasten (erzeugt AlphaSpec-JSON/C#/CLI-Text) |
| `optimizer` | status.json, PAUSE/STOP-Flags, Starter-.cmd und Befehle als Text |
| `leaderboard` | Registry-Rangliste (sortier-/filterbar, Badges Kandidat/Originalregel/Versuch) |
| `robustness` | ALPHA-002 (PBO, Reality Check, DSR, Heatmap, Kostenstress), ALPHA-001 |
| `evaluation` | ALPHA-003 Lucid-Größenleiter, Kontenzählungen, Lucid-Regeln mit Quelle |
| `funded` | ALPHA-006 Monte Carlo (bestanden/verloren, Auszahlungs-Perzentile) |
| `trades` | Trade Explorer eines Versuchs (Hash), Link auf Replay-Tag |
| `data` | Datenqualität (Sessions, Tage, Lücken, Footprint-Dateien) |
| `forward` | Vorwärtstest (getrennt von Forschung; leer, solange keine Daten) |

Zustand (Filter, Tabs, Seite) liegt in der URL.

## API (DevDashboard, nur GET, Gruppe `/api/alpha`)

`/overview`, `/studies`, `/studies/{id}`, `/control`,
`/experiments` (study, family, direction, sessions, contracts, slip, lucid, minTrades, q, sort, desc,
page, pageSize), `/experiments/{hash}` (volles Ergebnis-JSON),
`/papers` (q, topic, status, category, assessed, yearFrom, yearTo, sort, page, pageSize),
`/papers/assessment?id=`, `/mechanisms`, `/strategies`, `/propfirms`, `/spec-schema`,
`/data-quality`, `/forward`.

Service: `src/TradingBot.DevDashboard/Services/Alpha/AlphaLabService.cs`. Research-Home über
`AlphaHome.Resolve()`. `alpha.db` wird nur lesend geöffnet (`Mode=ReadOnly`). Fehlt das Home oder
eine Datei, gibt es eine leere, gültige Antwort mit deutschem Hinweis; IO-/DB-Fehler ergeben 503 mit
Meldung, nie 500.

## Bekannte Grenzen

- Der Replay-Link öffnet Tag und Session, zeichnet den Alpha-Trade aber nicht ein.
- Positive Monate stehen nur im vollen Ergebnis und werden pro Seite gelesen; danach kann nicht
  sortiert werden.
- ALPHA-004/007/008 haben keine eigene Ansicht und erscheinen generisch unter „Forschung“.
- Der Baukasten erzeugt Text; AlphaLab hat keinen Einzel-Spec-Befehl.
