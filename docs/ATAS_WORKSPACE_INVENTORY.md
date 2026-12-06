# Was sieht der Bot gleichzeitig in ATAS? – MNQ 1m, 5m, 4RXV (Stand 27.11.2026)

Die Bestandsaufnahme war nur lesend: Workspace, Indikatoreinstellungen und ATAS selbst blieben unverändert. Konten, Login und
Connector-Kennung stehen hier bewusst nicht.

**Stand:** Bridge 4 (nur dokumentierte Wege) ist gebaut, aber noch nicht in ATAS installiert. **Noch kein Wert ist gegen ATAS
gemessen.** Die Abnahme im Market Replay steht aus.

## Quellen

| Quelle | Was sie belegt | Was nicht |
|---|---|---|
| Prozess, Fensterliste, ATAS-Log | ATAS 8.0.15.306, Workspace **Trading321**, Kontrakt **MNQZ6@CME**, Zeitzone UTC+1 | Indikatoren im Chart (Vulkan-Grafik) |
| `Trading321.ws`, gespeichert **27.11.2026 06:13** | Instanzen je Chart mit Einstellungen, auch „Volume Profile & TPO“ (`MarketProfiliesSettings`) und Cluster-Einstellungen | Ungespeicherte Änderungen danach |
| Deine Screenshots | „Hinzugefügt (10)“ = **MNQ 4RXV**. 5m-Chart: Footprint, VAH, vPOC, CVD | Zahlen sind nur abgelesen |
| Katalog / Favoriten | Katalog 292, Favoriten 6 | **keine** benutzten Instanzen |

**Herkunft geklärt (aus dem Workspace 06:13):**
- **VAH und vPOC im 5m-Chart** stammen von „Volume Profile & TPO“. Es ist dort als Volumenprofil je **Woche** eingestellt, mit vPOC
  (`ShowMaximumLevel`) und VA-Linien VAH/VAL.
  - Im 4RXV-Chart läuft es je **15 min** mit Value Area, ohne vPOC.
  - Im 1m-Chart ebenfalls je 15 min, aber **ausgeblendet**.
- **Gelbe Footprint-Zellen** sind das Max-Level aus den Cluster-Einstellungen (`MaxVolColor` gelb). In 1m und 5m richtet es sich
  nach dem Volumen, in 4RXV nach der Anzahl der Trades.
  - Imbalance Ratio ist in allen drei Charts ausgeblendet und damit nicht die Quelle.

## Zugriff je aktiver Ausgabe (Bridge 4)

**Zugriffsarten**
- **Original:** Kerzen-/Footprint-Daten der Chartinstanz (`GetCandle`, `GetAllPriceLevels`, `MaxVolumePriceInfo`, `MaxTickPriceInfo`).
- **zweite Instanz:** gleich konfigurierter ATAS-Indikator in der Bridge. Gelesen werden nur seine öffentlichen Datenreihen. Das ist
  **nicht** die Originalinstanz.
- **Nachbau:** selbst aus Kerzen/Footprint berechnet.
- **nur visuell:** kein dokumentierter Zugriff gefunden.

| Chart | Ausgabe | Instanz + Einstellungen | Zugriff | Messnachweis | Status |
|---|---|---|---|---|---|
| alle drei | Kerze OHLC (4RXV: native 4RxV-Bar) | Chart | Original | keiner | noch ungeprüft |
| alle drei | Footprint Bid×Ask je Preisstufe | Chart (1m/5m: Bid×Ask; 4RXV: Delta-Cluster) | Original | keiner | noch ungeprüft |
| alle drei | gelbe Max-Level-Zelle | Cluster MaxVol (1m/5m Volumen, 4RXV Trades) | Original | keiner | noch ungeprüft |
| 1m, 4RXV | Delta / Max.Delta / Min.Delta / Volumen | Cluster Statistic | Original | keiner | noch ungeprüft |
| alle drei | Current price, Volume on the chart (5m: ausgeblendet) | – | Original | keiner | noch ungeprüft |
| alle drei | VWAP-Linie | VWAP/TWAP (Close, daily, total, 20 Tage) | zweite Instanz | keiner | noch ungeprüft |
| 4RXV | Delta-Panel und Absorptionspunkte | Delta (Bars, Filter 300, Punkte ab 250) | zweite Instanz | keiner | noch ungeprüft |
| 5m | CVD | CVD (candles, defaultSession) | zweite Instanz | keiner | noch ungeprüft |
| 5m | Super Trend | Super Trend (14, 1,7) | zweite Instanz | keiner | noch ungeprüft |
| alle drei | Imbalance-Bereiche (ausgeblendet) | Imbalance Ratio (1, 0, 0) | zweite Instanz | keiner | noch ungeprüft |
| 1m | OFK NQ Context Score | OFK (JSON `full_levels_NQ.json`, 5 min) | zweite Instanz | keiner | noch ungeprüft |
| alle drei | Vortageslinien O/H/L/C (1m: 2 gleiche Instanzen) | Daily Lines (previousDay) | Nachbau | keiner | noch ungeprüft |
| 4RXV / 1m | VAH/VAL/POC je 15 min | Volume Profile & TPO m15 | Nachbau | keiner | noch ungeprüft |
| 5m | vPOC/VAH/VAL der Woche | Volume Profile & TPO weekly | Nachbau | keiner | noch ungeprüft |
| alle drei | Heavy-Absorption-Marker | Heavy Absorption (Top 1,5 %, Lookback 100, nur Docht) | nur visuell | – | kein unterstützter Zugriff gefunden |
| alle drei | HVN-Zonen, POC | HVN Profile (4RXV m15, 5m h1, 1m m30) | nur visuell | – | kein unterstützter Zugriff gefunden |
| Fenster | MNQ Market Pressure | Volumen-Modus, Schwelle 78 | nur visuell | – | kein unterstützter Zugriff gefunden |
| Fenster *(ES)* | ES Smart Tape | Filter 150 | – | – | ES, nicht MNQ |

**Warum Heavy Absorption und HVN „nur visuell“ sind:** Beide stellen nur eine leere, versteckte Datenreihe bereit. Marker und
Zonen kommen aus privaten Feldern. Bridge 3 konnte diese lesen, Bridge 4 tut es auf Anweisung bewusst nicht. Möglich wären eine
Schnittstelle oder ein Export des Anbieters, oder ein Nachbau mit dokumentierter Regel. Beides ist heute nicht vorhanden.

## Gleichzeitigkeit (im Code geprüft, mit Tests)

- Der Empfänger nimmt mehrere Bridge-Verbindungen an. Jede Verbindung ist eine Quelle mit `chartKey` = Instrument|Charttyp|Zeitrahmen.
- Marktdaten werden je Instrument nur aus **einer** Quelle verbucht; Duplikate werden gezählt.
- Jede Wert-Nachricht trägt `tm`. Ein Schnappschuss oder eine Einzelkerze zur Zeit T zeigt nur Stände mit tm ≤ T.

## Werkzeuge

- `research/atas-inventory/parse_workspace.py`: liest eine Workspace-Kopie aus und lässt Konten und Connector-Kennungen weg.
- `research/atas-live-bridge/` – Bridge 4. Der Standard-Build ist dokumentiert lesend, `-Undocumented` nur für Untersuchungen.
