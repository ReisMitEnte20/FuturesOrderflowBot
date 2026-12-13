# Research-Export (ALPHA_RESEARCH_EXPORT)

Portables Paket, damit ein unabhängiger zweiter Researcher (ChatGPT/Codex, Mensch) ohne C#-Build mit denselben Daten und Referenzergebnissen arbeiten kann.
**Das Paket enthält Marktdaten und wird nie ins Git-Repo gelegt.** Im Repo liegt nur der Bau-Code.

## Bauen

```bash
dotnet run --project src/TradingBot.AlphaLab -- export          # C#-Referenzsignale/-trades/-konten → <FOB_ALPHA_HOME>/export-staging/reference
python -I research/alpha/export/build_research_export.py --out D:/ALPHA_RESEARCH_EXPORT
```

Ergebnis auf `D:\ALPHA_RESEARCH_EXPORT\`:

| Datei | Inhalt | Weitergabe |
|---|---|---|
| `ALPHA_RESEARCH_EXPORT_FULL_<datum>.zip` (~24 MB) | alles, inkl. 1m-Bars, Footprint-Preisstufen, Volumenprofile der 448 Sessions | **nur lokal**, bis die Weitergaberechte der ATAS/CME-Daten geprüft sind (`LICENSE_NOTICE.md`) |
| `ALPHA_RESEARCH_EXPORT_SHAREABLE_<datum>.zip` (~0,8 MB) | ohne Rohmarktdaten: Session-Metadaten/Qualität, Referenzsignale, -trades, -konten, historische Ergebnisse, Konfigs, Python-Code | für externe Weitergabe gedacht |
| `*.zip.sha256` | Prüfsummen der ZIPs | |

Im Paket: `CHECKSUMS.sha256` (jede Datei), `manifest.json` (Daten-/Engine-Version, Zählungen, Lizenzhinweis, Privacy-Scan-Zählung).

## Prüfen

```bash
sha256sum -c CHECKSUMS.sha256
cd python && python reference_run.py --root ..     # unabhängige Python-Reimplementierung, erwartet "ALL IDENTICAL"
python examples.py --root ..
```

Stand 2026-12-13: V1 142 Trades / 3.880,74 USD (0,39) und 3.849,50 (0,50), B/R0 172 / 4.386,00 – Python und C# Trade für Trade identisch.

## Datenschutz

Der Bau scannt das Paket auf Werte aus der lokalen ATAS-Connector-Konfiguration und den Windows-Profilnamen (nur Zählung, nie Werte ausgeben) und
endet mit Exitcode 1, wenn etwas gefunden wird. Öffentliche Herstellernamen (z. B. „Rithmic“ aus den Beispiel-Gebührenkonfigs) sind ausgenommen.
Lokale Konfigs (`*.local.*`) werden nie kopiert.

Details zu Spalten: `research/alpha/export/package/DATA_DICTIONARY.md`; Reproduktion: `.../REPRODUCE.md`.
