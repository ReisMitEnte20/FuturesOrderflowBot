# NEXUS · NQ-Datenaudit (§1)

Stand: 26.12.2026. Geprüft auf `feature/project-nexus` (Basis `0a90f260`). Nur Lesen von Code, Manifesten und Ergebnisdokumenten, keine Marktauswertung.

## Ergebnis in einem Satz

In der lokalen Tick-DB gibt es **kein NQ**. Jede GENESIS-Studie, deren Text „NQ“ sagt, hat **MNQ-Ticks** (`MNQ.CONT`) gelesen. Laut Korrektur zu Direktive 08 werden keine NQ-Daten beschafft. NEXUS verwendet ab jetzt durchgängig die Bezeichnung **MNQ**.

## Befund

| Prüfpunkt | Befund | Beleg |
|---|---|---|
| Inhalt der Tick-DB | Nur die Serien `MNQ/MNQ.CONT` und `ES/ES.CONT` (je 1.967 bzw. 1.966 Tage, 2019-05-06 bis 2026-12-11) | Ordner `A:/FOB-Data/TickDB-Continuous/`: nur `ES`, `MNQ`, `catalog.json` |
| Datenquelle | Beide Serien: `atas_api_cumulative` (ATAS CumulativeTrades), Tickgröße 0,25, Zeitstempel in Millisekunden | Tages-Manifest, z. B. 2022-03-15 (`source`, `firstTradeUtc …00.018000000Z`) |
| Zugriff in `xmarket.py` | `INSTRUMENTS = ("MNQ", "ES", "MES")`; `tick_path(instr, day)` = `<root>/<instr>/<instr>.CONT/<Jahr>/<Tag>.parquet` | `research/genesis-engine/xmarket.py:29-36` |
| Zugriff in `bars1m.py` | `src_path(day)` liest fest `MNQ/MNQ.CONT` | `research/genesis-engine/bars1m.py:47-48` |
| „MES“ | Kein eigener Ordner. Studien rechnen mit ES-Preisen und MES-Kosten („ES-Preise, gehandelt als MES“) | `study41.py:47`, `study35` |

## Studien mit der Bezeichnung „NQ“

| Studie | Wo „NQ“ steht | Tatsächlich gelesen | Art der Merkmale | Folge für die Deutung |
|---|---|---|---|---|
| S21 (Divergenz/SMT) | Code 7×, Ergebnis 4× | `xm.load_ticks(g, "MNQ", day)` (`study21.py:202`) | Preis (Hochs/Tiefs) | Preise von MNQ und NQ sind praktisch identisch. Die Aussage gilt näherungsweise auch für NQ. |
| S30 (ES-Partner zu MNQ-Setups) | Code 4×, Ergebnis 8× | MNQ als Handelsmarkt, ES als Partner | Preis + Orderflow | Orderflow-Merkmale sind **MNQ-Flow**, nicht NQ-Flow. |
| S32 (2RxV, NQ/ES-Merkmale) | Code 10×, Ergebnis 26× | `P["instr"] = "MNQ"` (`study32.py:81`, `:253`) | überwiegend Orderflow (Delta, Absorption, Größe) | Alle „NQ-Merkmale“ sind **MNQ-Merkmale**. Ein Schluss auf NQ-Orderflow ist nicht zulässig. |
| S33–S40 | Code 1–2×, Ergebnis 1–3× | `TRD = "MNQ"` (z. B. `study34.py:53`: „Handel MNQ (NQ-Preise)“) | Preis-Stopps/-Ziele, ES-Signal | Stopps und Ziele auf MNQ-Preisen ≈ NQ-Preise. Ausführung und Kosten MNQ: korrekt. |
| S41 (NQ-ES-Spread) | Code 4×, Ergebnis 3× | `LEGS = ("MNQ", "ES")` (`study41.py:47`) | Preis (Log-Renditen) | Der Spread ist ein Preisspread. Mit MNQ-Preisen gilt er näherungsweise auch für NQ. |
| S5, S9, S24, S31 | Ergebnis je 1× | MNQ | – | nur Sprachgebrauch |
| Register, Mechanismus-Inventar, Grünauer-Auswertung | 5×, 3×, 15× | – | – | „NQ“ meint dort den Markt (Grünauer handelt NQ-Mini). Gemessen wurde MNQ. |

## Einordnung

- **Preise:**
  - MNQ und NQ notieren auf denselben Basiswert mit derselben Tickgröße (0,25 Indexpunkte); die Preise werden durch Arbitrage eng gekoppelt.
  - Preisbasierte Merkmale wie Niveaus, Renditen, Hochs/Tiefs, Spread und Stopps sind deshalb eine brauchbare NQ-Näherung.
  - Der Unterschied liegt unterhalb von Tickrauschen. Das ist plausibel, aber ohne NQ-Ticks **nicht nachgemessen**.
- **Orderflow:**
  - Volumen, Tradegrößen, Aggressor-Delta, große Trades, Absorption und Handelsfrequenz von MNQ und NQ unterscheiden sich grundsätzlich.
  - MNQ ist ein Kleinanleger-lastiger Markt mit 1/10 Kontraktgröße; NQ wird von institutionellem Fluss geprägt.
  - Jede Orderflow-Aussage der Studien gilt **nur für MNQ**.
- **Folgerung:**
  - NQ und MNQ werden in NEXUS nie als identische Märkte behandelt.
  - Alle neuen Dokumente schreiben „MNQ“.
  - Die eingefrorenen GENESIS-Dokumente bleiben unverändert. Dieses Audit hält die Bezeichnungsabweichung fest.
- **Korrektur zu Direktive 08:**
  - Keine Beschaffung von NQ, keine NQ-Datenbank.
  - G25 (NQ/MNQ-Divergenz) und alle Studien, die zwingend echte NQ-Ticks brauchen, **entfallen**.
  - MNQ bleibt Ausführungsmarkt, ES Informations- und Bestätigungsmarkt.

## Zeitstempel (wichtig für §5)

- Beide Serien haben Millisekunden-Zeitstempel aus derselben ATAS-Schnittstelle.
- Ob es Börsen- (Matching-Engine-) oder Empfangszeiten sind, ist **nicht dokumentiert**.
- Lead-Lag-Aussagen zwischen ES und MNQ sind daher frühestens ab dem 1-s-Horizont zulässig. Darunter gilt: UNKLAR.
