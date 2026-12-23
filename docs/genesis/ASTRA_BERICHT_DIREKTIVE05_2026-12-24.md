# Bericht für Astra – Direktive 05 §13 (14 Fragen)

**Stand:** 24.12.2026 · **Branch:** `feature/project-genesis` (gepusht, kein Merge nach main)

Grundsätze dieses Berichts:
- Keine Orders, kein Live-Handel, keine Änderung an installierten Strategien oder eingefrorenen Referenzen.
- Die Auslagerungsdatei wurde nicht verändert.

**Teststand (24.12. frisch ausgeführt):**

| Suite | Tests | Ergebnis |
|---|---:|---|
| `test_data_engine` | 73 | OK |
| `test_tickengine` | 24 | OK |
| `test_genesis_engine` | 24 | OK |
| `test_pulse_signals` | 6 | OK |
| `test_pulse_p1` | 6 | OK |
| `test_regime` | 3 | OK |
| `LucidEngineV2Tests` (C#) | 37 | OK |

Ausführliche Antworten auf die 42 GENESIS-Fragen stehen in [GENESIS_ABSCHLUSSBERICHT_2026-12-24.md](GENESIS_ABSCHLUSSBERICHT_2026-12-24.md).

---

**1. Ticks?**
2.113.078.906 echte MNQ-Einzeltrades vom 06.05.2019 bis 11.12.2026.
- Rohdaten 191,2 GB, als Parquet 5,51 GB (Faktor 34,7).
- Alle 1.967 Tagesdateien sind Trade für Trade und Byte für Byte gegen die Rohdaten geprüft.
- Backup auf D: (physisch getrennt).

**2. Vollständige Jahre?**
Alle Jahre sind vollständig heruntergeladen, aber **kein Jahr ist zu 100 % fehlerfrei**, weil jedes Jahr Quell-Lücken hat:

| Jahr | vollständige Tage | Handelstage |
|---|---:|---:|
| 2019 (ab 06.05.) | 163 | 171 |
| 2020 | 255 | 259 |
| 2021 | 257 | 259 |
| 2022 | 248 | 258 |
| 2023 | 254 | 258 |
| 2024 | 255 | 259 |
| 2025 | 252 | 258 |
| 2026 (bis 11.12.) | 233 | 246 |

**3. Problemtage?**
51 Tage:
- **49 PARTIAL:** Lücken der Quelle, zweimal identisch geladen. Die meisten sind 60–250-s-Lücken in der NY-Kernzeit; dazu kommen 3 innere Lücken und 1 später Start.
- **1 MISSING:** 2026-03-30, Quelle 0 Trades.
- **1 SOURCE_INVALID:** 2021-04-16, 24 Trades mit Menge 0; die Rohdatei ist aufbewahrt.

Neu seit dem letzten Bericht:
- **Regel „dünner Markt“** (`COMPLETE_THIN_MARKET`): Eine Lücke gilt nur dann als natürlich, wenn sie zur Handelsrate der 30 Minuten davor passt (≤ 3 erwartete Trades) und der Tag zweimal identisch geladen wurde. Kein Tag erfüllt das; es wurde nichts umgestuft.
- **5 CONTRACT_UNCERTAIN-Tage:**
  - Jeder Sprung wurde einzeln geprüft (Trades ±60 s, Niveau danach, Nachbartage); alle sind echte Marktereignisse.
  - 2020-03-16 und 2020-03-18: Limit-Down-Eröffnung.
  - 2026-10-14, 2026-11-23 und 2026-12-09: Velocity-Logic-Pausen von genau 5 bzw. 15 s.
  - Die Freigabe gilt nur für exakt diese Sprünge (Zeit und Größe). Ein neuer Sprung macht den Tag wieder unsicher.
  - Keiner der Tage liegt in DEV; P1 und ORACLE sind unverändert.

**4. on_tick fertig?**
**Ja.**
- `tickengine.py` hat getrennte Hooks: on_tick, bar, session, order, fill, position.
- Signal-, Order- und Fillzeit sind getrennt.
- `fastexec.py` (vektorisiert) stimmt mit der Tick-Engine überein: 80 Seeds und 530 echte DEV-Trades ohne Abweichung, `verify_trades` ohne Fehler.

**5. Strukturstop korrigiert?**
**Ja.** Bei schlechterem Fill bleibt der Stop an der Struktur und wandert nicht mit.
- Test `test_structural_stop_does_not_move_with_worse_fill` mit deinem Beispiel 28000/27990/28002.
- Ein Fill hinter dem Stop führt zum sofortigen Ausstieg.
- Das Ziel 2R wird vom tatsächlichen Fill gerechnet.

**6. Prefix-Test bestanden?**
**Ja.** Die Signale sind auf jedem Datenpräfix gleich (`PulseSignalPrefixTests`), auch unter Störung der Zukunft.
Die Mutationstests fanden diese eingebauten Zukunftsfehler:
- D3/D4-Globalquantil;
- Pivot zu früh;
- Kerze vor dem Bruchtrade;
- ONH vor 08:30;
- ABSORB-Referenz mit Zukunft.

**7. ATAS-4RxV-Bars verglichen?**
**Stufe 1 ja:** Rund 51.000 historische Kerzen aus 6 Sessions, Scale 2 und 4, stimmen zu 100 % überein, wo beide Quellen dieselben Trades haben.
- Jede Abweichung lag an fehlenden Trades auf ATAS-Seite.
- **Stufe 2 offen:** ≥ 20 Tage je Scale, Sommerzeit, Feiertage und Rolltage. Dafür braucht es einen neuen Referenzexport in ATAS durch den Nutzer.

**8. Status Regime-Engine?**
`regime.py` ist fertig, kausal und durch einen Mutationstest abgesichert.
- In P1 wird sie nur berichtet (`byRegime`), nicht als Filter eingesetzt.
- Der Filtereinsatz wäre P4, und P4 entfällt mangels P1-Überlebender.

**9. Offene Lucid-Regeln?**
15 Punkte (Q1–Q15 in `LUCID_RULES_2026-12-23.md`). Die wichtigsten:
- Q1: Basis der Flex-Maximalauszahlung (50 %);
- Q2: Pro-Auszahlungs-Caps;
- Q3: Nenner der Pro-Consistency;
- Q4: Basis der LucidScale-DLL;
- Q5: offene Verluste gegen MLL/DLL;
- Q8: Tagesende;
- Q10: Preise (nur inoffiziell).

Die Engine V2 setzt für Q1, Q3, Q4 und Q14 **keinen** Standard. Jedes Ergebnis muss die gewählte Lesart als Szenario-Kennung tragen.

**10. Implementierte Module?**
- **Daten:**
  - `tickdb2` (fob-tickdb-2, verlustfrei, Manifeste, Qualitätsregeln inkl. `COMPLETE_THIN_MARKET` und `jumpReview`);
  - `dlm` (Download-Manager mit Wiederaufnahme);
  - `globex` (Kalender 2019–2027);
  - `resource_guard`, `storage_guard`, `download_monitor`, `hw_sampler`.
- **Forschung:**
  - `tickengine`, `fastexec`, `verify_trades`, `backtest`, `features`, `regime`, `risk`;
  - `pulse_signals`, `pulse_p1`, `research_register`;
  - `rangexv` und `rangexv_parity`.
- **Lucid:** LucidTraderEngine V2 (C#, 37 Tests), getrennt von der eingefrorenen V1.
- **ORACLE:** unabhängige Nachrechnung `oracle_verify.py` mit Bericht und Mutationstests (außerhalb des Repos unter `A:\FOB-Research\ORACLE-1.0\claude\`).

**11. Eingefrorene Parameter?**
- **Forschungsregister v1.0** (07:03:48Z, vor jedem Ergebnis):

  | Block | Zeitraum | Nutzung |
  |---|---|---|
  | DEV | 2021-01 bis 2024-06 | Entwicklung |
  | VAL | 2. Halbjahr 2024 | Validierung |
  | FINAL | 2025 | einmalig |
  | CMP | 2026 | Vergleich |
  | FWD | ab 14.12.2026 | Forward |
  | 2019/2020 | – | nur Qualität und Beschreibung |

- **PULSE GLOBAL v1.0:** Spezifikation, JSON und Lock (07:38Z).
- **P1-Protokoll:** Freeze `75d1426e`. Einzige Korrektur ist die Aufwärmphase 21, gemacht vor der ersten Ergebnisansicht und dokumentiert.
- **P1-Primärkonfiguration:**
  - 1 Tick Slippage, 100 ms Latenz;
  - Strukturstop, Ziel 2R vom Fill;
  - 100 USD Risiko, 1–5 MNQ;
  - Gebühren aus der Konfiguration (0,39 USD pro Seite; Beispielwerte, keine Brokerabrechnung).
- **P1-Gates:** ≥ 200 Trades, PF ≥ 1,10, Erwartung > 0, netto positiv bei 2 Ticks, Zufallskontrolle p < 0,10, Holm ≤ 0,20.
- **ORACLE:** Lock v1.1.

**12. Restliche Phasen?**
- **P1:** abgeschlossen, **keine Überlebenden**. Alle 19 Varianten sind netto negativ (PF 0,77–0,86), Holm-p = 1.
- **P2–P4:** entfallen laut Protokoll.
- **VAL und FINAL:** ungeöffnet.
- **ORACLE:** abgeschlossen, „kein sichtbarer Zusatznutzen“. Flip 14,9 % gegen Kontrolle 19,8 % (−4,9 pp, Intervall [−9,3; −0,5]).
- **Offen:**
  - 4RxV-Stufe 2 (wartet auf den Nutzer);
  - eine neue, vorab registrierte Hypothese;
  - Lucid-Simulation erst mit einem P1-Überlebenden.

**13. Wann kann die erste robuste Strategiebewertung beginnen?**
**Die Infrastruktur ist bereit, und die erste Bewertung hat stattgefunden.**
- Ihr Ergebnis: PULSE GLOBAL v1.0 hat keine Kante.
- Eine neue Bewertung kann sofort beginnen, sobald eine neue Hypothese vor jedem Ergebnis registriert ist. An den Daten scheitert es nicht mehr.
- Ein P1-Lauf auf DEV dauert mit 4 Workern ca. 1 Stunde.
- Naheliegend aus den Befunden ist eine Gegen- bzw. Fade-Hypothese: Es gibt leichte adverse Selektion nach dem Impuls, und Flips erreichen das Ziel seltener.

**14. Was kann Astra unabhängig prüfen?**
Mit dem Audit-Paket `D:\ALPHA_RESEARCH_EXPORT\PROJECT_GENESIS_AUDIT.zip` (ohne Rohdaten):
- **P1:** alle Kennzahlen aus `p1_report.json` und dem Experimentlog nachrechnen (Gates, Holm, Kontrollen).
- **ORACLE:** das Ergebnis aus den aggregierten Tabellen nachvollziehen. Die eigene Nachrechnung ergab 1.241/1.241 Paare identisch.
- **Daten:** Datenqualität, Kalender und Rollprüfung aus dem Tagesinventar (Status, Trades, Gründe; keine Preise).
- **Regeln und Spezifikationen:** Spezifikationen, Register-Locks (SHA256) und Lucid-Regeln.

Die Rohtickdaten bleiben lokal. Wer Zugriff auf diesen Rechner hat, kann alles mit der Reproduktionsanleitung im Paket neu rechnen.
