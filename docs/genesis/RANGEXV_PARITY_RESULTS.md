# 4RxV-Parität: Python-Engine gegen native ATAS-Kerzen (Stufe 1)

**Stand:** 23.12.2026
**Engine:** [research/genesis-engine/rangexv.py](../../research/genesis-engine/rangexv.py), Regeln R1–R14 aus [RANGEXV_SPEC.md](RANGEXV_SPEC.md), mit Session-Reset R13
**Prüfskript:** [research/genesis-engine/rangexv_parity.py](../../research/genesis-engine/rangexv_parity.py)
- liest den Mitschnitt zeilenweise;
- liest die Tickdaten tageweise über den Resource Guard;
- vergleicht Kerze n gegen Kerze n.

**Eingang der Engine:**
- nur unsere API-Tickdaten (fob-tickdb-2, `MNQ.CONT`), in Zeilenreihenfolge;
- Anker = erster Trade der Session;
- **keine** ATAS-Werte als Eingabe.

**Pflichtfelder:** O, H, L, C, V, Bid, Ask, Delta, Trades. Footprint wurde nicht verglichen: Historische native Kerzen haben keinen Footprint.

## Ergebnis

| Session (Handelstag) | Scale | Referenz (Mitschnitt/Quelle) | native Kerzen hist + live | gleich ab Sessionbeginn | Bewertung |
|---|---|---|---|---|---|
| 27.11.2026 (Fr. nach Thanksgiving) | 4 | 20261127-154739 / 3 | 2.871 + 356 | **3.227 / 3.227** | GLEICH, auch live |
| 30.11.2026 (Sonntagsöffnung) | 4 | 20261130-170426 / 3 | 3.200 + 7 | **3.206** (alle historischen) | Abweichung erst bei der letzten Live-Kerze am Mitschnittende |
| 30.11.2026 (Sonntagsöffnung) | 2 | 20261130-192153 / 3 | 13.900 + 63 | **12.709**, dann Lücke im ATAS-Chart | ATAS fehlen Trades zwischen ca. 17:20:30 und 17:21:19 UTC (Sprung ohne Zwischenkerzen); API lückenlos (max. Pause 0,5 s) |
| 02.12.2026 | 2 | 20261202-225508 / 5 | 9.529 + 0 | **9.528 / 9.529** | eine Kerze (19:39:47 UTC): ATAS 5 Trades / 5 Kontrakte weniger, OHLC gleich, alle Folgekerzen wieder gleich |
| 03.12.2026 | 2 | 20261202-225508 / 5 | 0 + 4.026 | **894** bis 01:16:25 UTC | bekannter Ausfall des Live-Feeds (SPEC §7.3), danach erwartungsgemäß ungleich |
| 04.12.2026 | 2 | 20261204-031839 / 16 | 3.222 + 1.182 | **3.222** (alle historischen) | Abweichung erst im Live-Teil |
| 07.12.2026 (Sonntagsöffnung) | 2 | 20261207-212312 / 3 | 19.456 + 54 | **19.456** (alle historischen) | Abweichung erst in den letzten Live-Kerzen |

**Summe:** rund **51.000 historische Kerzen** in 6 Sessions, Scale 2 und 4, darunter zwei Sonntagsöffnungen und ein verkürzter Tag.
- Die Engine stimmt bei allen Kerzen, deren Trades in beiden Quellen gleich sind, zu **100 %** überein.
- Jede Abweichung liegt an **fehlenden Trades auf ATAS-Seite** (Lücke im Chart bzw. Live-Feed-Ausfall).
- Keine Abweichung geht auf eine Regel zurück.

## Folgerungen

1. **R13 (Session-Reset) ist erneut bestätigt** und gilt nicht nur für Scale 2: Scale 4 läuft ab Sessionbeginn ebenfalls 3.227/3.227 bzw. 3.200/3.200.
2. **Die ATAS-Chart-Historie kann Trades verlieren**, die die ATAS-API liefert (30.11. ca. 49 s; 02.12. 5 Trades).
   - Für Backtests ist die API-Tickdatenbank daher die bessere Grundlage als ein ATAS-Chart.
   - Wer Live-Bot und Backtest vergleicht, muss solche Stellen erwarten.
3. **Offen:**
   - Welche 5 Trades am 02.12. fehlen, lässt sich ohne Neuladen der ATAS-Historie nicht klären.
   - Die Sommerzeit-Verankerung (22:00 UTC), echte Feiertage und Rolltage sind noch ungeprüft. Dafür braucht es Stufe 2 (neuer Referenzexport aus ATAS, nur mit Freigabe).
4. **Abnahme laut SPEC §8.4:**
   - Erfüllt für die geprüften Tage ohne Datenlücke, Scale 2 und 4.
   - Der Nachweis über ≥ 20 Tage je Scale (Stufe 2) steht aus.
