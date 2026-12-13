# ALPHA_RESEARCH_EXPORT – FuturesOrderflowBot (MNQ)

Portables Forschungspaket für einen unabhängigen zweiten Researcher. Zuerst `LICENSE_NOTICE.md`, dann `project/CODEX_HANDOFF.md` lesen.

| Ordner/Datei | Inhalt |
|---|---|
| `manifest.json` | Datenversion, Engine-Version, Zeilenzahlen, Lizenzhinweis |
| `data/` | Sessions (Metadaten + Qualität + NY-POC-Level); nur FULL: 1m-OHLCV + Bid/Ask/Delta, Footprint-Preislevel, Volumenprofile |
| `reference/` | 180 Signale, Kandidaten, Trades von V1 und B/R0, Lucid-Konten, Strategieparameter, Originalläufe, ALPHA-Studien |
| `config/` | Instrument, Gebühren, Prop-Firm-Profile (LucidFlex/LucidPro), Sessionplan, CME-Rollkalender |
| `python/` | `fob_alpha_data.py` (Import), `reference_run.py` (unabhängiger Abgleich mit der C#-Engine), `examples.py` |
| `project/` | Projektübergabe, Forschungsinventar (120 Varianten), Forschungslücken |
| `DATA_DICTIONARY.md` | alle Felder, Einheiten, Zeitstempel, Preisraster, Fillmodell |
| `REPRODUCE.md` | exakte Reproduktion (Python und C#) |
| `CHECKSUMS.sha256` | SHA-256 aller Dateien |

Schnellstart: `pip install pandas pyarrow && cd python && python reference_run.py --root ..`
