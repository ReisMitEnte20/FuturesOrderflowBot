# NEXUS · Engine-Audit und Fähigkeitsmatrix (§3)

Stand: 26.12.2026, `feature/project-nexus`.

**Quellen:**
- Lese-Inventar eines Explore-Agenten mit `datei:zeile`-Belegen.
- Stichproben von mir nachgeprüft: `fastexec.py:79` (Latenz ab t[i]), `:149-162` (Zeit- und Flat-Ausstieg ohne Latenz), `test_tickengine.py:391-395` (Äquivalenztest hinter `unittest.main()`), kein Test für `RangeXvStream`.
- Eigene neue Module: `research/nexus/exec_v2.py`, `exec_v21.py`, `mtf_bars.py`.

**Pfadkürzel:** GE = `research/genesis-engine/`, NX = `research/nexus/`, APP = `src/TradingBot.Application/`, BT = `src/TradingBot.Backtesting/`, TST = `tests/TradingBot.Tests/`.

**Status:** **G** = implementiert und geprüft (Test/Parität benannt) · **U** = implementiert, ungeprüft · **T** = nur theoretisch/dokumentiert · **N** = nicht implementiert.

## 1 Fähigkeitsmatrix

| Kerzen-/Datenart | Python vor NEXUS | **Python NEXUS (MTF-V1.0)** | C# |
|---|---|---|---|
| Tick | **G**: tickengine/fastexec; Präfix- und Äquivalenztests | **G**: EXEC-V2.0/2.1 auf Tickebene | **G**: BacktestEngine |
| Sekunden | **U**: `study4.sec_bars`, kein Test | **G**: `time_bars(1 s)`, Präfix-Test | **T**: TimeBarBuilder, nicht verdrahtet |
| 1 min | **G**: bars1m, gegen Rohticks validiert | **G** | **G**: MTF-Host |
| 3 / 5 min | **U**: study14 T3/T5 | **G** | 5 min **G**, 3 min **T** |
| 15 / 30 / 60 min | **T**: nur generisch | **G**: Raster frei wählbar, kausales `avail` | **T** |
| Tag/Session | **G**: Sessiondefinition CME 18–17 ET (`globex`); kein Tageskerzenbauer | **G**: `session_bar` (CME-Tag, RTH beliebig), `avail` = Sessionende | **N** |
| Range (klassisch) | **G**: study14 R10/R20/R40 | **G**: `range_bars` | **N** |
| 4RxV (RangeXV P4) | **G**: `rangexv.build_session`, rund 51 k native ATAS-Kerzen, Scale 2/4. **`RangeXvStream` ungetestet** | **G**: über `build_session`; `avail` = Bruchtrade; Präfix-Test | **G** mit Abweichungen (R13/R14, Startmenge) |
| Andere RangeXV-Werte | **U**: Period/Scale frei | **G** strukturell (Präfix-Test P6/S2); ATAS-Parität nur P4 | **U** |
| Volumenkerzen | **N** | **G**: `volume_bars` | **U**: Aggregator, nicht verdrahtet |
| Tickanzahl-Kerzen | **N** | **G**: `tick_bars` | **G** |
| Footprint | **G** (study14 Zellen); rangexv-fp **U** | **G**: `footprint()` für jede Kerzenart, Summen = Kerzen-Bid/Ask (Test) | **G**: ATAS-Parität je Stufe |
| Renko | **N** | **N** | **N** |
| MTF in einem Lauf | **U**: Studien bauen offline, ohne Kreuzprüfung | **G**: `standard_set` (1 s, 1/3/5/15/30/60 min, 4RxV) aus denselben Ticks; `closed_count`/`forming` je Reihe | **G**: 1m/5m/4RxV |
| MNQ+ES synchron | **G** nur Datenausrichtung (`xmarket`), Ausführung nur MNQ | **G**: gemeinsame UTC-Uhr; jede Reihe nur `avail ≤ T`. Ausführung MNQ (EXEC-V2.x) | **N** |

**Kausalregel MTF-V1.0:**
- Eine Entscheidung bei T sieht in jeder Reihe nur Kerzen mit `avail ≤ T` plus die laufende Kerze aus Trades ≤ T.
- Zeitkerzen schließen per Uhr am Rasterende; ein Trade genau auf der Grenze gehört zur Folgekerze.
- Range und RangeXV schließen beim Bruchtrade. Volumen- und Tickkerzen schließen mit dem füllenden Trade.
- Die letzte Kerze ohne Abschlussereignis ist nie abgeschlossen.
- Präfix-Invarianz: über 1.100 Prüfungen auf 12 Kerzenarten, bei abgeschnittenen und vollen Daten identisch (`test_mtf_bars.py`).
- **Grenze:** Die laufende RangeXV-Kerze wird aus Rohpreisen gebildet, nicht im gerasterten ATAS-Preis. Abgeschlossene Kerzen sind ATAS-genau.

## 2 Ausführungsmodell (Python vor NEXUS → NEXUS)

| Frage | Vorher (tickengine/fastexec) | EXEC-V2.0 / V2.1 |
|---|---|---|
| Latenzuhr | ab Zeitstempel des übergebenen Trades t[i]; zu früh, wenn die Entscheidung auf einer Uhr oder dem Fremdmarkt beruht (S34: 457/1.212 Fills zu früh; S12/S14-Zeitkerzen statisch) | Signal trägt die echte Entscheidungszeit t_dec; Fill = erster Trade ≥ t_dec + max(Latenz, 1 ns) |
| Fill mit gleichem Zeitstempel wie die Entscheidung | möglich bei Latenz 0 (Standard 0) | nie, auch bei Latenz 0 streng später |
| Stop | Berührung, Fill = min(Trade, Stop) − Schlupf; Rest des gleichzeitigen Bursts ignoriert (A1 F3: −5,4 % bei S26) | V2.0 unverändert; **V2.1: schlechtester Burst-Preis** |
| Ziel | Durchhandeln um 1 Tick, Fill zum Limit | unverändert |
| BE / Trailing | wirksam ab t_i + Latenz | unverändert |
| Zeit- und Flat-Ausstieg | erster Trade ≥ Zeit, **ohne** Latenz | erster Trade ≥ Zeit + Latenz |
| Gleichzeitige Signale / eine Position | erstes Signal je Index; Signale bei offener Position ignoriert | erstes je (t_dec, i_ref); gleiche Positionsregel |
| Kontraktwechsel | Endloskontrakt unbereinigt; Session einzeln; `rollguard` nur ab S25 | NEXUS-Kern muss `rollguard.same_contract` für alle Vortags-/Vorwochenbezüge nutzen (Pflicht im Protokoll) |
| Tageswechsel | eine Datei = eine CME-Session; Flat und Risiko-Reset am Ende | gleich |
| Kerzenzeitstempel | Öffnungszeit; RangeXV-Schluss erst beim Bruchtrade (`t_last` ≠ Schlusszeit) | eigenes Feld `avail` je Kerze |

**Gleichheit:**
- EXEC-V2.0 ≡ fastexec für t_dec = t[i], Latenz > 0, ohne Zeit-/Flat-Ausstieg: 60 Zufallsfälle, über 300 Trades.
- EXEC-V2.1 ≡ V2.0 ohne Bursts: 40 Fälle.
- V2.0 füllt nie früher als das Muster-A-Verhalten: 200 Fälle, davon über 20 echt später.

## 3 Befunde und Status

| Nr. | Befund | Status |
|---|---|---|
| D1 | Latenz ab Entscheidungstrade statt Entscheidungszeit | **behoben** in EXEC-V2.0 (neue Datei; fastexec unverändert). Alte Studien bleiben gültig dokumentiert; DIAG34 hat die Wirkung für S34 gemessen (Urteil unverändert) |
| D2 | Latenz standardmäßig 0 → Fill im selben Zeitstempel möglich | **behoben** (min. 1 ns, NEXUS-Studien nutzen 100 ms) |
| D3 | Zeit-/Flat-/Sessionende-Ausstieg ohne Latenz | **behoben** für Zeit und Flat; Sessionende bleibt beim letzten Trade (kein späterer Trade existiert) |
| D4 | Stop ignoriert den restlichen Burst | **behoben** in EXEC-V2.1 |
| D5 | `RangeXvStream` ohne Test | **umgangen**: MTF-V1.0 nutzt `build_session`; Streamtest bleibt offen (betrifft nur tickengine) |
| D6 | Rollguard-Lücken in study14-Vortagsniveaus | offen für alte Studien; für NEXUS Pflicht |
| D7 | fastexec-Äquivalenztest steht hinter `unittest.main()` | offen (eingefrorene Testdatei); läuft nur mit `-m unittest` |
| D8–D12 | C#: keine zeitbasierte Latenz, Fill bei Berührung, Stop/Ziel/BE nicht verdrahtet, RangeXV-Abweichungen, kein Multi-Instrument/Tageskerzen/Roll | **außerhalb von NEXUS**; die C#-Engine wird für NEXUS-Ergebnisse nicht verwendet |
| D13 | Dashboard-4RxV (`cc/bars.ts`) Scale 1, Neustart nach 60 s Pause | nur Anzeige; NEXUS-Dashboard nutzt exportierte, kausale Kerzen |

**Locks:**
- `docs/nexus/locks/EXEC_V2_MTF_V1.lock.json` für EXEC-V2.0 und MTF-V1.0.
- `docs/nexus/locks/EXEC_V21.lock.json` für EXEC-V2.1.
- NEXUS-Strategiestudien verwenden EXEC-V2.1 mit 100 ms Latenz.
