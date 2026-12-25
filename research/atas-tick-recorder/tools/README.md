# Recorder-Rettungswerkzeuge (nur lesend)

Wurde eine Live-Datei gelöscht, während ATAS sie noch offen hält (Fehler im Recorder 1.3.0), liegt sie auf NTFS unter
`\$Extend\$Deleted\…`. Sie bleibt nur so lange erhalten, wie ATAS läuft. **ATAS erst schließen, nachdem gesichert wurde.**

1. Handles listen (PowerShell 5.1):
   ```powershell
   Add-Type -TypeDefinition (Get-Content -Raw research\atas-tick-recorder\tools\HandleRescue.cs) -Language CSharp
   [HandleRescue]::List((Get-Process OFT.Platform).Id, 'Extend')
   ```
2. Kopieren. Die Kopie läuft über ein **eigenes** Lese-Handle (`ReOpenFile`), damit der Dateizeiger von ATAS unberührt bleibt.
   Das Ziel muss neu sein:
   ```powershell
   [HandleRescue]::Copy(<pid>, <handle>, 'D:\FOB-Forward\backup\rescue-…\live.rescued.jsonl')
   ```
3. Gegen den Bridge-Mitschnitt prüfen. Der Vergleich ist exakt über ms, Preis, Menge und Seite:
   ```
   python -I research\atas-tick-recorder\tools\recover_compare.py <rescued.jsonl | contractDir> <yyyy-mm-dd> <source-N.ndjson> <vonIso> <bisIso>
   ```

**22.12.2026:** Aus dem Handle wurde `live-20261222T181443845-2517bf.jsonl` gerettet. Im Zeitraum 18:14:42–19:57:50 UTC stimmten alle
232.002 Ticks exakt mit dem Bridge-Mitschnitt überein (104 Minuten, keine Abweichung). Die Werkzeuge schreiben nie in ATAS-Dateien
oder in den Tick-Ordner. Was in den Bestand übernommen wird, entscheidet der Nutzer.
