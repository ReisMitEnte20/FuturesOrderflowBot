# atas-live-bridge/ – ATAS-Indikator „OF Live Bridge (read-only)“

Liveweg: **ATAS → Bridge (dieser Indikator) → Backend (`/api/marketdata/live`) → Dashboard (Marktdaten → Live)**.

- **Nur lesend.** Ein `Indicator`, keine `ChartStrategy`.
  - Kein `TradingManager`, keine Order-, Konto- oder Portfolio-Methoden. Ein Test prüft das im Quelltext.
  - Verbindung ausschließlich zu `127.0.0.1` (Standardport 5036). Nichts wird an ATAS zurückgesendet.
- **Unabhängig vom Recorder.**
  - Er nutzt dieselben, dort bewährten SDK-Callbacks: `OnNewTrade`, `OnCumulativeTrade`/`OnUpdateCumulativeTrade`,
    `OnBestBidAskChanged`, `MarketDepthChanged(s)`, `GetCandle` + `GetAllPriceLevels`.
  - Neu ist nur `MarketDepthInfo.GetMarketDepthSnapshot()` beim Verbindungsaufbau.
  - Aufnahme- und Archivpfad des Recorders (`../atas-recorder`) bleiben unverändert.

## Bauen und installieren

```
powershell -ExecutionPolicy Bypass -File research\atas-live-bridge\build.ps1
```

- Der Build läuft gegen die installierten ATAS-Bibliotheken (geprüft mit ATAS 8.0.15.306) und schreibt nach `out\`
  (gitignored). Er kopiert nichts nach ATAS.
- Zum Installieren `out\OrderFlowLiveBridge.dll` nach `%APPDATA%\ATAS\Indicators` kopieren. Unter Umständen lädt ATAS
  den Indikator erst nach einem Neustart.
- Danach im MNQ-Chart unter Indikatoren „OF Live Bridge (read-only)“ hinzufügen.
- Das Backend muss laufen (`dotnet run --project src\TradingBot.DevDashboard ...`).

## Protokoll `atas-live-1` (NDJSON, eine Zeile je Nachricht)

| type | Inhalt |
|---|---|
| `hello` | Quelle (`atas` bzw. `test`), Instrument und Börse laut `InstrumentInfo`, TickSize, Charttyp/Zeitrahmen, ATAS-Version, Sitzungs-ID |
| `trade` | Marktzeit `t`, Empfang `r`, Preis, Volumen, Aggressor (`Buy`/`Sell`/`Unknown`) |
| `bbo` / `dom` | Seite, Preis, Volumen (Volumen 0 = Level entfernt) |
| `domSnapshot` | volles Buch beim Verbindungsaufbau (neu nach jeder Wiederverbindung) |
| `cum` | kumulierter Trade: `id`, `ev` = new/update, kumuliertes Volumen. Das Backend **ersetzt** je `id` den Stand und zählt nie doppelt |
| `bar` | Kerze der Chartinstanz (geschlossen oder laufend): OHLC, Volumen, Bid/Ask, Delta, Ticks, Kerzen-VWAP, Footprint je Preis |
| `hb` | Heartbeat je Sekunde mit verworfenen Ereignissen je Stream (Puffer voll oder Backend offline) |
| `inst` *(Bridge 2)* | Zweite Instanz eines ATAS-Indikators (`VWAP#2`, `CVD#2`): gewünschte Einstellungen aus dem Workspace und tatsächlich wirksame Werte, nicht setzbare Felder |
| `ind` *(Bridge 2)* | Wert dieser zweiten Instanz je Kerze (erste zwei Datenreihen), `closed` = Kerze abgeschlossen, `ns` = ATAS-Sessionbeginn, `hist` = nachgesendet |
| `reset` *(Bridge 2)* | ATAS rechnet neu (Rücksprung oder Neustart im Replay, geänderte Einstellung). Das Backend beginnt ein neues Segment |

**Bridge 2:**
- Jede `bar`-Nachricht trägt zusätzlich `ns` (laut `IsNewSession`) und `hist`.
- Beim Verbinden sendet die Bridge die geschlossenen Kerzen ab dem letzten Sessionbeginn nach (ohne Footprint). Die
  eigene Rechnung beginnt damit an derselben Grenze wie ATAS.
- Die Originalinstanzen im Chart bleiben unlesbar. `VWAP#2` und `CVD#2` sind ausdrücklich **zweite Instanzen**.

**Bridge 3** (`OrderFlowLiveBridge.Inventory.cs`, **nicht im Repository** – liegt im privaten Modul `FOB-private/atas-bridge`, Lizenzlage ungeklärt; `build.ps1 -Undocumented` findet ihn dort):
- **Nachrichten:**
  - `chartinv` – Panels, Instanzen mit ATAS-Beschriftung, Einstellungen und Datenreihen, dazu weitere Panel-Objekte.
  - `chartvals` – Werte aller Datenreihen jeder Instanz je Kerze, offen oder geschlossen. Für Heavy Absorption, HVN und OFK
    zusätzlich ausgewählte **private Felder** als Rohwerte.
- **Zugriff:** Er ist **nicht dokumentiert** (Reflexion über ChartInfo → ChartCore.Data.Panels → IPanel.Indicators) und nur lesend.
- **Zeitmarke `tm`:** Jede Wert-Nachricht trägt sie, also die Marktzeit des zuletzt bekannten Trades. Ein Kerzenschluss gilt erst ab
  dem nächsten Trade als bekannt.
- **Mehrere Charts:** Das Backend nimmt beliebig viele Bridges gleichzeitig an. Marktdaten werden je Instrument nur aus einer Quelle
  verbucht.

**Bridge 4 – Standard-Build** (`OrderFlowLiveBridge.Documented.cs`):
- **Nur dokumentierte Wege.** Der Bridge-3-Teil (undokumentierte ATAS-Interna, private Felder) ist hinter `#if BRIDGE_UNDOCUMENTED`
  und wird nur mit `build.ps1 -Undocumented` übersetzt. Ein Test prüft, dass der Standard-Build ihn nicht enthält.
- **`chartvals` je Kerze, mit `access: "dokumentiert"`.** Jeder Eintrag trägt seine Zugriffsart `k`:
  - **Original**: Kerzen- und Footprint-Daten des Charts (`GetCandle`, `GetAllPriceLevels`, `MaxVolumePriceInfo`,
    `MaxTickPriceInfo`). Das sind Delta, Max/Min-Delta, Volumen, Bid×Ask und die gelbe Max-Level-Zelle.
  - **zweite Instanz**: VWAP, CVD, Delta (inklusive Absorptionspunkte), Super Trend, Imbalance Ratio und der OFK Context Score.
    Die Bridge legt sie wie im Workspace (27.11.2026 06:13) konfiguriert an und liest nur ihre öffentlichen Datenreihen.
    Diese Reihen sind ausgeblendet und zeichnen nichts in deinen Chart.
  - **Nachbau** aus Footprint und Kerzen:
    - Volumenprofil je 15 Minuten und je Woche: POC, VAH, VAL (Value Area laut `PlatformSettings.ValueAreaPercent`).
    - Vortageslinien (Session-Grenzen laut `IsNewSession`).
- **Nicht lesbar ohne private Felder:** Heavy Absorption und HVN (FuturesFlow) haben keine öffentliche Ausgabe. Im Dashboard stehen
  sie als „nur visuell“.
- **Backend:** `GET /api/marketdata/live/charts/{quelle}/bars` und `…/bars/{bar}?at=` liefern eine bestimmte Kerze so, wie sie zur
  Marktzeit bekannt war.

Sequenznummern sind lokal und monoton. Das Backend zählt Lücken; verlorene Ereignisse werden nie still verworfen.

## Ohne ATAS prüfen: `testfeed.py`

```
python research\atas-live-bridge\testfeed.py --seconds 150 [--disconnect-after 30] [--gap-every 500] [--twins [--twin-offset 0.5 --twin-offset-bar 1]]
```

Der Testfeed spricht dasselbe Protokoll, meldet sich aber als `source=test` mit Instrument `MNQ-TEST`. Das Dashboard
kennzeichnet dann alles als **TESTDATEN**. Seine Kerzen baut er aus den eigenen Trades; der Kerzenvergleich zeigt dabei
nur, dass der Datenweg stimmt. Er ist **kein** Vergleich mit ATAS.

## Grenzen (Stand dieser Version)

- **Nicht in ATAS geladen.**
  - Die DLL ist gebaut, aber noch nicht in ATAS installiert und nie mit einem echten Feed gelaufen. Die Live-Abnahme steht aus.
  - Live- oder Replay-Modus wird nur aus Zeitstempeln abgeleitet (Empfang − Marktzeit). Ein ATAS-Moduskennzeichen ist
    nicht ausgelesen.
- **Nicht zugänglich über die öffentliche Indikator-API:**
  - die eigene VWAP-Linie (andere Indikatorinstanzen lassen sich nicht auflisten); Bridge 2 rechnet dafür eine gleich
    konfigurierte zweite Instanz,
  - die Werte der CumulativeDelta-Originalinstanz (ebenso: zweite Instanz `CVD#2`),
  - TPO/Market Profile,
  - die Filter des Smart-Tape-Moduls.
- **Kontrakt:** Er steht so im Dashboard, wie ATAS ihn als `InstrumentInfo.Instrument` meldet. Nichts wird aus dem Datum
  abgeleitet.
