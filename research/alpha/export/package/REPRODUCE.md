# REPRODUCE – exakte Reproduktion der Referenzwerte

## Erwartete Werte (alle Sessions, 1 MNQ, 1 Tick Slippage)

| Prüfung | Erwartet |
|---|---|
| NY POC V1, 0,39 USD/Seite | 142 Trades, +3.880,74 USD, PF 1,87 |
| NY POC V1, 0,50 USD/Seite | 142 Trades, +3.849,50 USD, PF 1,86 |
| B/R0 (V1 + OIP-P), 0,50 USD/Seite | 172 Trades, +4.386,00 USD |
| Kandidaten (vor Positionslogik) | 146 V1 + 34 OIP-P |
| B/R0 LucidFlex 50K, 3 MNQ | Tag 30: 15 von 165 bestanden · Tag 60: 81 von 165 · fair60: 59 von 129 |
| A/R0 (V1) LucidFlex 50K, 3 MNQ | Tag 30: 9 von 165 |

## A) Python (nur dieses Paket, Vollpaket)

```bash
pip install pandas pyarrow
cd ALPHA_RESEARCH_EXPORT/python
python reference_run.py --root ..            # Exit-Code 0 + "ALL IDENTICAL"
python reference_run.py --root .. --export my_results.json   # standardisierter Ergebnisexport ohne Rohdaten
python examples.py --root ..
```

Der Python-Lauf implementiert Ausführung (Fills, Stop/Ziel, Close-out), Tagessteuerung und Summen **unabhängig** und vergleicht jeden Trade mit
`reference/trades_*.parquet`. Er nutzt die Referenzsignale als Eingabe; Signalerkennung (POC-Reaktion, Eröffnungs-Pullback) und die Lucid-Kontoengine
sind nicht nach Python portiert – Kontowerte stehen als Referenz in `reference/lucid_accounts_flex_3mnq.*`.

Prüfsummen: `sha256sum -c CHECKSUMS.sha256` (Linux/macOS) bzw. PowerShell `Get-FileHash`.

## B) C#-Engine (Repository ReisMitEnte20/FuturesOrderflowBot, .NET 8)

```bash
git clone https://github.com/ReisMitEnte20/FuturesOrderflowBot.git && cd FuturesOrderflowBot
# Forschungsdaten (data/v1/candles, data/v1/footprint1m) und Referenzläufe (reference/) in einen Ordner legen, z. B. D:/FOB-Alpha
set FOB_ALPHA_HOME=D:/FOB-Alpha
dotnet run --project src/TradingBot.AlphaLab -- repro          # alle Referenzwerte, Exit-Code 0
dotnet run --project src/TradingBot.AlphaLab -- study ALPHA-001
dotnet run --project src/TradingBot.AlphaLab -- export         # erzeugt reference/ dieses Pakets neu
```

`repro` vergleicht Kandidaten Trade für Trade mit dem gespeicherten Lauf `e30-20261210-192233` und die Konten je Start mit `e60-20261211-011303`.
Datenversion (SHA-256 über alle Datendateien, 16 Zeichen) steht in `manifest.json`; weicht sie ab, sind es andere Daten.

## Ohne Rohdaten (SHAREABLE-Paket)

Das teilbare Paket enthält keine Kerzen/Footprints. Reproduzierbar sind dann nur Auswertungen auf Trade-Ebene (`reference/`). Wer die Rohdaten
lokal besitzt, rechnet mit `reference_run.py --export` und gibt nur die Ergebnis-JSON weiter.

## Methodische Grenzen

- Alle 448 Sessions sind mehrfach verwendete **Forschungshistorie** (V1/OIP-P wurden darauf entworfen) – **kein Holdout**.
- 1m-Kerzen: Reihenfolge innerhalb der Minute unbekannt (mehrdeutige Kerzen konservativ). Kein laufendes Delta innerhalb der Minute.
- Überlappende Kontostarts teilen Markttage – keine unabhängigen Versuche.
