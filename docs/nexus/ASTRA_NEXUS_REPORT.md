# PROJECT NEXUS – Abschlussbericht an Astra (Direktive 08 mit Korrektur)

Stand: 2026-12-26.
- Branch `feature/project-nexus`, Sicherungsbranch `backup/genesis-vor-nexus-20261226`.
- Kein Merge nach main. Keine Orders, keine Käufe, keine Kontoanbindung.
- Korrektur zu Direktive 08: keine NQ-Beschaffung; MNQ ist der Ausführungsmarkt, ES der Bestätigungsmarkt.
  Fragen, die echte NQ-Ticks voraussetzen, sind mit „entfällt laut Korrektur“ beantwortet und, wo sinnvoll, mit dem MNQ/ES-Gegenstück.

## Kurzfassung

1. **Kein handelbarer Kandidat.**
   - Der einzige Primärtest, KOMBI-FULL (5-Ebenen-Architektur, N1 ∪ N2), ist auf DEV positiv: 140 Trades, +1.313 USD, Profitfaktor 1,51, p = 0,024.
   - Kontrollen bestanden: Zufallsrichtung, Kostenstress, Latenz.
   - Er ist trotzdem **VERWORFEN**: Ohne die 10 besten Tage liegt er bei −195,50 USD. Der Gewinn hängt an wenigen Tagen, an Short-Trades und am Jahr 2022.
2. **ES ist kein Timer für MNQ.** Auf 852 DEV-Tagen führt ES nicht. MNQ führt bei 1–15 s minimal, wirtschaftlich bedeutungslos.
3. **Orderflow wirkt gleichzeitig, nicht vorhersagend.** Als Filter reduziert er nur die Tradezahl.
4. **Die Engine ist kausal korrigiert.** EXEC-V2.0/2.1 führen Fills streng nach der Entscheidungszeit aus. Die MTF-Kerzen sind präfix-invariant.
   Die früheren Fehlschläge lagen nicht an der Latenz, sondern an falscher Richtung (70 % der Varianten waren schon vor Kosten bei brutto ≤ 0) und an Selektion.
5. **Dashboard NEXUS Research Lab und Blind Replay:** siehe Antworten 32–33.

## Antworten

**1. Haben wir tatsächlich echte NQ-Ticks?**
Nein. Die Tick-DB enthält nur `MNQ.CONT` und `ES.CONT` (ATAS CumulativeTrades, ms-Zeitstempel). Laut Korrektur wird nichts beschafft. → `NQ_DATA_AUDIT.md`

**2. Wie weit reichen sie historisch zurück?**
NQ: entfällt laut Korrektur. MNQ hat 1.967 Tage, ES 1.966 Tage, jeweils 2019-05-06 bis 2026-12-11.

**3. Wie vollständig sind die NQ-Daten?**
NQ: entfällt.
- MNQ/ES: Für M1 waren 852 von 852 regulären DEV-Tagen mit beiden Instrumenten verfügbar.
- MNQ ist 2019 noch dünn gehandelt (Einführung im Mai 2019).
- Die Zeilen sind Einzelfills: MNQ zu 91–94 % 1-Lot.

**4. Wie viel Speicher benötigen sie?**
NQ: entfällt. MNQ belegt 5,6 GB, ES 3,5 GB (Parquet-Tagesdateien).

**5. Welche Studien haben bisher MNQ statt NQ benutzt?**
- Alle Tick-Studien: S21 (`load_ticks("MNQ")`), S32 (`instr = "MNQ"`), S34 (`TRD = "MNQ"`, als „NQ-Preise“ bezeichnet), S41 (Beine MNQ/ES).
- Dazu `bars1m` (fest MNQ).
- Preismerkmale sind nur eine NQ-Näherung. Orderflow-Aussagen gelten nur für MNQ. → `NQ_DATA_AUDIT.md`

**6. Welche Funktionen unterstützt die Engine wirklich?**
Python-Pfad:
- Tick-Ausführung mit RiskManager (fail-closed).
- Strukturelle, feste und ATR-Stops; R-Ziele; Break-even und Trailing; Zeit- und Flat-Ausstieg.
- Kosten aus `config/`.
- NEXUS ergänzt Kerzen (Zeit, Tick, Volumen, Range, RangeXV), alle kausal mit Verfügbarkeitszeit, sowie Footprint aus Aggressorseite.
- Nicht unterstützt: Bid/Ask-Quotes, Orderbuch, Queue-Position.
- Die C#-Engine wird für Forschungsergebnisse nicht verwendet (D8–D12). → `ENGINE_CAPABILITIES.md`

**7. Welche Fehler wurden gefunden?**

| Fehler | Inhalt | Status |
|---|---|---|
| D1 | Latenz ab Entscheidungstrade statt Entscheidungszeit | behoben (EXEC-V2.0) |
| D2 | Latenz 0 erlaubte Fill im selben Zeitstempel | behoben |
| D3 | Zeit-/Flat-Ausstieg ohne Latenz | behoben |
| D4 | Stop ignorierte den restlichen Burst | behoben (EXEC-V2.1) |
| D5 | RangeXV-Stream ungetestet | umgangen |
| D6 | Rollguard-Lücken in alten Vortagsniveaus | für NEXUS durch Rollguard-Pflicht abgedeckt |
| D7 | Äquivalenztest nur über `-m unittest` | offen |
| D8–D12 | C#-Ausführungslücken | außerhalb von NEXUS |
| D13 | Anzeige-Abweichung 4RxV im alten Dashboard | nur Anzeige |

Alte Dateien wurden nicht verändert. Korrekturen sind eigene Versionen.

**8. Warum scheiterten die bisherigen Strategien?**
- Falsche Richtung: 70,3 % der auswertbaren Varianten lagen schon vor Kosten bei brutto ≤ 0.
- Die kurzfristige Information (2–5 min, 0,2–3 Ticks) liegt unter der Kostenhürde von 4 Ticks bei MNQ.
- Selektion statt Edge: Der Profitfaktor fiel von 1,62 im Training auf 0,79 im OOS.
- Regimewechsel und Abhängigkeit von Einzeltagen.
- Latenz war keine Ursache.
→ `WHY_STRATEGIES_FAILED.md`

**9. Welche waren vor Kosten positiv?**
- Klasse 2 (brutto +, netto −): S3 G11, S16, S36, S40.
- Klasse 3 (nur zeitweise/Regime): S5 OF1/OFN, S7 K02, S11 C01/C03, C02, S22, S23, S24, S26, S27, S35, S37.
- Klasse 4: S2 G05.
- Klasse 5 (nur Stichprobe): S5 N03, S39.
- Klasse 6 (Information, nicht handelbar): S12 X03, S38, S41.

**10. Welche scheiterten ausschließlich an Kosten?**
- Streng genommen nur S2 G05 (Break-even 3,66–4,13 Ticks; mit niedrigeren Kosten ≈ +1 Tick, hypothetisch).
- Dazu die Klasse 6: Information vorhanden, aber brutto < Kosten (X03, S38, S41).

**11. Ist NQ hinsichtlich Gebühren interessanter?**
Rechnerisch ja. Mit dem bestehenden Risikorahmen ist NQ aber nicht nutzbar.

| Instrument | Gebühr je Seite | entspricht | Kosten Rundturn inkl. 1 Tick Schlupf je Seite |
|---|---|---|---|
| NQ (Beispielkonfiguration) | ≈ 2,15 USD | 0,43 Ticks | ≈ 2,9 Ticks |
| MNQ (Lucid) | 0,50 USD | 1,0 Tick | ≈ 4 Ticks |

- Mit 125 USD Planrisiko erlaubt NQ höchstens 25 Ticks (6,25 Punkte) Stop. Die strukturellen Stops liegen bei 12–249 MNQ-Ticks und passen damit nicht.
- Die Gebührenwerte sind Beispielwerte, keine Abrechnung.
- Strategievergleich mit NQ-Ticks: entfällt.

**12. Welcher Markt reagiert zuerst?**
- ES nicht.
- MNQ reagiert bei 1–15 s minimal früher: Asymmetrie −0,051 [−0,053; −0,048] bei 1 s, −0,009 bei 15 s, ab 30 s nicht von 0 verschieden. Gleiches Vorzeichen in DEV-A und DEV-B.
- Wirtschaftlich bedeutungslos. → `MARKT_ES_MNQ_ERGEBNIS.md`

**13. Liefert NQ gegenüber MNQ zusätzliche Informationen?**
Entfällt laut Korrektur (keine NQ-Ticks). Gegenstück ES zu MNQ: ES-Delta sagt MNQ nicht voraus (|r| ≤ 0,007).

**14. Funktioniert G25?**
Entfällt laut Korrektur (NQ/MNQ-Divergenz braucht echte NQ-Ticks).

**15. Welche weiteren Mechanismen sind tatsächlich neu?**
Teilweise neu sind drei:
- N1: Impuls mit langsamem Pullback plus Beteiligungsasymmetrie; verwandt mit K02.
- N2: gescheiterte Gegenbewegung an dynamischer M15-Struktur in Trendrichtung; Umsetzung von L4-M09, verwandt mit S40.
- L1: Größen-Gate, das Tage auslässt.
Der Rest der Ideen A–O ist bereits getestet oder entfällt. → `NEXUS_RESEARCH_REGISTER.md`

**16. Welche Hinweise liefert die Literatur?**
- Die Break-even-Korrelation liegt für MNQ bei ≈ 1,9 % (30 min) bzw. 0,9 % (120 min). Auf langen Horizonten ist die Teststärke der Engpass, nicht die Kosten.
- Aussichtsreich ohne eigene Kante: Größen-Gate (Volatilitätsprognose), Tagestyp um 10:30, Informations- vs. Liquiditätsbewegung.
- Der Trendkollaps (Kurth et al. 2026) gilt nur für tägliche Signale.
- Keine Studie zu Micro-E-mini-Preisfindung und Intraday-Pullbacks.
→ `NEXUS_LITERATURE.md` (56 Quellen)

**17. Wie viele Trades entstehen durchschnittlich?**
KOMBI-FULL:
- 0,16 Trades je DEV-Tag (140 auf 852 Tagen), an 122 aktiven Tagen.
- 241 Tage hat der Tagesfilter bewusst ausgelassen.
- Verteilung je Tag: 105 Tage mit 1 Trade, 16 Tage mit 2, 1 Tag mit 3. Erlaubt wären bis zu 10 Trades/Tag.

**18. Wie hoch ist der Erwartungswert nach Kosten?**
+9,38 USD je Trade (+0,19 R) auf DEV, nach 1,00 USD Gebühr und 1 Tick Schlupf je Seite. Das Ergebnis ist verworfen, weil es an den besten Tagen hängt.

**19. Wie hoch ist der Profit Factor?**
1,51 gesamt; DEV-A 1,92, DEV-B 1,15.

**20. Wie hoch ist der maximale Drawdown?**
338 USD auf Tagesbasis (bei 5 Ticks Schlupf 402 USD). Die Tagesverlustgrenze von 250 USD greift je Tag.

**21. Wie stabil ist das Ergebnis über verschiedene Jahre?**
Instabil.

| Jahr | netto USD |
|---|---|
| 2021 | +140,50 |
| 2022 | +972,00 |
| 2023 | +166,50 |
| 2024H1 | +34,00 |

Long: +233,50 · Short: +1.079,50.

**22. Was passiert bei 2, 3 und 5 Ticks Slippage?**

| Schlupf je Seite | netto USD | PF |
|---|---|---|
| 2 Ticks | +1.283 | 1,48 |
| 3 Ticks | +1.069 | 1,38 |
| 5 Ticks | +993 | 1,33 |

Ohne die besten 10 Tage ist das Ergebnis in jeder Variante negativ.

**23. Was passiert ohne die besten fünf Tage?**
+421,50 USD (ohne beste 10 Tage −195,50 USD).

**24. Was passiert bei zusätzlicher Latenz?**
Praktisch nichts: 250 ms +1.310,50 · 500 ms +1.367 · 1 s +1.328,50 · 2 s +1.396,50 USD. Bei 30–120 min Haltedauer ist das Timing nicht kritisch.

**25. Welche Tageszeiten sind interessant?**
- KOMBI handelt erst ab 11 Uhr ET.
- 12–14 Uhr: +1.279,50 USD auf 74 Trades. 14–15 Uhr: −161 USD.
- Das ist eine Rückschau, kein Filter.
- M1: Die Volatilität je Tageszeit ist stark strukturiert. OPEN hat die höchste Wirkung je Kontrakt (MNQ 1,37 bp je 1.000 Kontrakte).

**26. Welche Marktphasen funktionieren und welche nicht?**
- Hohe Volatilität (D20-Terzil): +833,50 USD.
- Niedrige Volatilität: +122,50 USD.
- 2022 (Abwärtstrend) trägt den Großteil.
- Ruhige Tage lässt L1 aus.

**27. Welchen Zusatznutzen hat ES?**
- Als Timer keinen (M1).
- Als Teil des Vetos L5 (zusammen mit Überdehnung und Raum): +422 USD [−703; +1.509], nicht belegt.
- Der ES-Anteil wurde nicht einzeln getestet (Budget).

**28. Welche Filter helfen tatsächlich?**
Keiner ist belegt; alle Ablations-KI enthalten 0. In die erwartete Richtung zeigen:

| Ebene | FULL − Variante ohne Ebene |
|---|---|
| L2 Tagesrichtung | +453 USD |
| L5 Veto | +422 USD |
| L1 Tagesfilter | +155 USD |

**29. Welche Filter reduzieren nur die Tradezahl?**
Der Orderflow-Filter L4: 203 → 140 Trades, Ergebnis −165 USD gegenüber der Variante ohne Orderflow.

**30. Welche Strategie ist der beste Forschungskandidat?**
- Keiner ist freigabefähig.
- Am nächsten kommt KOMBI-FULL: 8 von 9 Gate-Bedingungen erfüllt.
- Die Kontrollen zeigen aber: Das Zeit-Placebo mit gleicher Richtung ist ebenfalls positiv (+187 USD). Der Beitrag kommt eher aus Tagesrichtung und Regime als aus dem Setup-Timing.

**31. Welche Strategie wurde verworfen und warum?**

| Strategie | Grund |
|---|---|
| KOMBI-FULL | ohne beste 10 Tage negativ |
| N2-FULL (sekundär) | DEV-B −12 USD, ohne beste 10 Tage negativ |
| N1-FULL (sekundär) | nur 13 Trades, unterpowert |
| ES als Timer | kein Vorlauf (M1) |
| Orderflow als Einstieg | frühere Studien plus L4-Ablation |

**32. Ist das Dashboard komplett nutzbar?**
Ja, für Forschung und Blind Replay. Es ist rein lesend und virtuell, ohne Order-Knöpfe und ohne `TradingBot.Execution`.

LAB:
- Sitzungen mit MNQ und ES.
- Zeitebenen 1 min bis Tag plus zweite Zeitebene.
- 4RxV, Footprint, VWAP (Sitzung/RTH), Volumenprofil, POIs (Vortag, Value Area, ON).
- Delta/CVD.
- Kausales Abspielen: laufende Kerzen nur aus Trades vor dem Cursor.
- Entscheidungsprotokoll des Kerns.

Prüfungen:
- `dotnet test` 1533/1533, davon 20 NEXUS-Tests.
- `npm test` 404/404, Produktions-Build ok, Python 13/13.
- Kausalitätsskript: 256 Prüfungen, 0 Abweichungen.
- Sichtprüfung von LAB und Blind-Start im Browser.

Grenzen:
- Auflösung 1 Sekunde, kein Tape/DOM.
- Bot-Trades nur MNQ.
- Nur reguläre Sitzungen.
- Blind-Pool: 6 von geplanten 50 Sitzungen exportiert. Weitere in Schritten ≤ 8 mit `session_export.py pick` exportieren.

→ `NEXUS_DASHBOARD.md`

**33. Wie starte ich den Blind-Replay-Modus?**
1. API-Host aus dem NEXUS-Branch starten:
   `dotnet run --project src\TradingBot.DevDashboard\TradingBot.DevDashboard.csproj --launch-profile http`
2. React-Dashboard aus dem NEXUS-Branch starten: `cd dashboard && npm run dev`.
3. `http://127.0.0.1:5899/nexus?view=blind` öffnen (Menü „NEXUS Lab“ → „Blind Replay“).
   Derzeit läuft die NEXUS-Oberfläche auf `http://127.0.0.1:5900/nexus?view=blind`, weil auf 5899 noch das ältere GENESIS-Dashboard läuft.
4. „Zufällige DEV-Sitzung starten“ wählen (Preisversatz optional, Start 60 min vor RTH).
5. Abspielen und Entscheidungen markieren (Long/Short mit Pflicht-Stop, Skip, Ausstieg; Begründung, Sicherheit 1–5).
6. Beenden und aufdecken: Datum, Versatz, Kosten, eigene Trades gegen Bot-Trades, Prüfung der Hashkette.

→ `BLIND_REPLAY.md`

**34. Was muss ich selbst noch machen?**
1. Den Pull Request prüfen. Kein Merge durch mich.
2. ATAS läuft. Das Replay-Fenster zeigt „Wiedergabe gestoppt“ (Stand 26.12. abends).
   - Den Replay-Modus hat der Nutzer geöffnet, ich habe ihn nicht bedient.
   - Bitte selbst schließen, wenn er nicht mehr gebraucht wird.
   - Der Tick-Recorder steht im Modus „live“ und schreibt wegen des geschlossenen Marktes derzeit nichts.
3. Direktive 06 (Orderbuch) ist pausiert:
   - Der FobDepthRecorder ist installiert, aber an keinen Chart angehängt.
   - Es gibt keine Tiefendaten, und es lief kein Replay-Test.
   - Das ATAS-Update 8.0.16.387 wurde nicht eingespielt.
   - Er kann installiert bleiben (inaktiv). Wer ihn entfernen will: ATAS schließen und die Datei im Indikatorordner löschen. Die Sicherung liegt in `D:\FOB-Forward\backup\install-20261226-120908-depth\`.
4. Entscheiden, wie es weitergeht (Antwort 35).

**35. Was empfiehlt Astra als nächsten Schritt?**
Meine Empfehlung zur Entscheidung durch Astra:
- a) VAL nicht öffnen, denn das Gate ist verfehlt.
- b) Kein Retten von KOMBI über neue Filter. Die Tageszeit- und Phasenmuster sind Rückschau.
- c) Falls weitergeforscht wird: eine vorregistrierte NEXUS-CORE-2-Studie zur **Tagesrichtung allein**, minimal formuliert, mit Größen-Gate und Halten ≤ 120 min.
  Das Zeit-Placebo deutet dorthin. Die Nähe zu K05/S24/S36 muss offen ausgewiesen werden, und es gilt dasselbe Gate.
- d) Ein beschreibender Schattenlauf von KOMBI-FULL im Forward-Block ab 2026-12-14: nur Entscheidungsprotokoll, keine Orders. Das sammelt echte Out-of-Sample-Daten. Er braucht Astras Freigabe, weil FWD bisher nur für qa offen ist.
- e) Y2019/Y2020 nicht für einen verworfenen Kandidaten verbrauchen.

## Dateien (`docs/nexus/`)

| Datei | Inhalt |
|---|---|
| `ASTRA_NEXUS_REPORT.md` | dieser Bericht |
| `NQ_DATA_AUDIT.md` | NQ-Datenaudit |
| `ENGINE_CAPABILITIES.md` | Engine-Fähigkeiten und Fehler |
| `WHY_STRATEGIES_FAILED.md` | Diagnose der früheren Fehlschläge |
| `NEXUS_RESEARCH_REGISTER.md` | Ideen A–O, Neuheit, Testbudget |
| `NEXUS_LITERATURE.md` | Literatur |
| `NEXUS_DASHBOARD.md`, `BLIND_REPLAY.md` | Dashboard und Blind Replay |
| `MARKT_ES_MNQ_PROTOKOLL.md` / `_ERGEBNIS.md` | M1 ES/MNQ |
| `NEXUS_KERN_PROTOKOLL.md` / `_ERGEBNIS.md` | NEXUS-Kern |
| `NEXUS_KERN_STRESS_PROTOKOLL.md` | Stressauswertung |
| `locks/` | Locks |

Register `docs/genesis/register/EXPERIMENT_LOG.jsonl` (Kopie im NEXUS-Branch):
- NEXUS/M1-MARKT
- 15 × NEXUS/CORE1
- NEXUS/CORE1-STRESS
