# FOB RangeXV Export (read-only): Referenzexport für die 4RxV-Parität Stufe 2

Dieser Indikator liest nur. Er schreibt nach dem Laden der Chart-Historie **einmal** alle geschlossenen Kerzen des Charts in
eine Datei.
- Format: JSON Lines, wie die Bar-Zeilen der Live-Bridge, inklusive Footprint.
- Er hat kein Netzwerk und keine Order-, Konto- oder Portfolio-Funktionen.
- Er greift auf keine anderen Indikatoren zu und zeichnet nichts.
- Grundlage: `docs/genesis/RANGEXV_SPEC.md` §8.3. Die Auswertung macht `research/genesis-engine/rangexv_parity.py`.

## Bauen (macht Claude; kopiert nichts nach ATAS)

```powershell
powershell -ExecutionPolicy Bypass -File research\atas-rangexv-export\build.ps1
```

Ergebnis: `research\atas-rangexv-export\out\FobRangeXvExport.dll`. Die SHA-256 wird beim Bauen ausgegeben.

## Installation und Export (macht nur der Nutzer)

Recorder, Bridge und Demo-Strategie dürfen dafür **nicht** unterbrochen werden. Darum:

1. **DLL nur kopieren, wenn ATAS ohnehin geschlossen ist.** Nicht dafür neu starten.
   - Ziel: `%APPDATA%\ATAS\Indicators\`.
   - Datei: `FobRangeXvExport.dll`.
2. Nach dem nächsten regulären ATAS-Start einen **neuen, separaten Arbeitsbereich bzw. ein neues Chartfenster** öffnen.
   Laufende Charts mit Recorder, Bridge oder Demo nicht verändern.
3. Chart 1 einrichten:
   - Instrument wie in unserer Tick-DB: Endloskontrakt `MNQ`, also dieselbe Quelle wie der Recorder.
   - Charttyp **RangeXV**, Period **4**, Scale **4**, `ScaleByLowerValue = true`.
   - Ladetiefe: so viele Tage, dass der **26.10.2026** enthalten ist, also mindestens 60 Kalendertage.
4. Indikator **„FOB RangeXV Export (read-only)“** hinzufügen.
   - Er schreibt nach dem Laden einmal in `Dokumente\FOB-RangeXvExport\rangexv-….ndjson`.
   - Die Datei ist fertig, sobald keine `.tmp`-Datei mehr daneben liegt.
5. Dasselbe mit **Scale 2** in einem zweiten Chart.
   - Das ist deutlich mehr Kerzen, rund 14.000 je Tag.
   - Falls ATAS dabei spürbar langsamer wird, abbrechen und Bescheid geben.
6. Danach beide Charts schließen. Den Indikator kann man wieder entfernen.
7. Claude Bescheid geben. Die Auswertung läuft dann ohne ATAS:
   `python rangexv_parity.py --capture <datei>.ndjson`.

## Warum diese Tage (26.10.–11.12.2026, alle in der Tick-DB)

Der Zeitraum enthält:
- mehr als 20 vollständige Handelstage;
- alle Sonntagsöffnungen;
- die **Sommerzeitumstellung** am 01.11.2026: Session-Anker 22:00 → 23:00 UTC, also 30.10. gegen 02.11.;
- **Thanksgiving** (26.11.) und den verkürzten 27.11.;
- das **Rollfenster** Z6 → H7 (09.–11.12.);
- FOMC- und CPI-Tage im Oktober, November und Dezember.

Tage mit Status `CONTRACT_UNCERTAIN` in der Tick-DB werden getrennt ausgewiesen: 23.11. und 09.12.
