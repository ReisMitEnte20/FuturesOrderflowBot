# research/alpha/infocontent – Informationsgehalt vor Strategien

ALPHA-004 (Literatur-Mechanismen) und ALPHA-007 (Indikator-IC). Python 3.13, nur numpy/pandas/pyarrow, deterministisch
(feste Seeds). Liest den lokalen Research-Export (nur lesend), schreibt kleine JSON-Zusammenfassungen nach `--out`.
**Keine Marktdaten, Parquet- oder CSV-Ergebnisse ins Repo.**

| Datei | Zweck |
|---|---|
| `common.py` | Laden, Kosten aus `config/` + `strategy_params.json`, Minutenraster je Session, Holm/BH, Bootstrap, Fill-Simulator (reproduziert `candidates_br0_fee050_slip1` 180/180) |
| `features.py` | 46 kausale 1m-Merkmale (Katalog `CATALOG`) + Footprint-Helfer |
| `alpha004_spec.py` | eingefrorene Operationalisierung der Mechanismen (21 Tests, blockierte/nicht getestete Mechanismen) |
| `prereg004.py` / `prereg007.py` | schreiben die Vorregistrierung; bei erneutem Lauf wird der SpecHash geprüft (keine Änderung nach Registrierung) |
| `alpha004_mechanisms.py` | ALPHA-004 Tests → `ALPHA-004/report.json` |
| `alpha007_indicators.py` | ALPHA-007 Rank-IC, Holm/BH, Quintil-Spreads → `ALPHA-007/report.json` |
| `render_docs.py` | erzeugt `docs/alpha/INDICATOR_CATALOG.md` und `docs/alpha/ALPHA-004_MECHANISMS.md` aus den Reports |

```bash
EX=F:/FOB-Alpha/export-staging/ALPHA_RESEARCH_EXPORT
python prereg004.py --mechanisms ../papers/mechanisms.json --out F:/FOB-Alpha/runs     # zuerst
python prereg007.py --out F:/FOB-Alpha/runs                                              # zuerst
python alpha004_mechanisms.py --export $EX --out F:/FOB-Alpha/runs --mechanisms ../papers/mechanisms.json   # ~20 s
python alpha007_indicators.py --export $EX --out F:/FOB-Alpha/runs                       # ~20 s
python render_docs.py --out F:/FOB-Alpha/runs --docs ../../../docs/alpha
```

Regeln: Merkmal/Entscheidung am Schluss der Kerze t, Einstieg/Forward-Rendite ab Open t+1, nur innerhalb der Session;
Perzentile/Mediane nur aus früheren Sessions; Kosten 1 MNQ, 0,50 USD je Seite + 1 Tick je Seite (= 1,00 Punkt RT).
dev < 2026-09-01 ≤ test – beide sind bekannte Forschungshistorie.
