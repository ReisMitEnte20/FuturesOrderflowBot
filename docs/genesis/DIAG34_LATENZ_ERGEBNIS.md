# DIAG34 – Latenz-Uhr in Studie 34: Ergebnis (DEV, R2)

**Stand 26.12.2026. Diagnose einer bestehenden Studie, keine neue Studie und kein neuer Erfolg.**

- Protokoll: [DIAG34_LATENZ_PROTOKOLL.md](DIAG34_LATENZ_PROTOKOLL.md), eingefroren vor dem ersten Ergebnis.
- Lock: `DIAG34_LATENZ_PROTOKOLL.lock.json` (DIAG34-v1), Commit `cdcc16a8`.
- Code: `research/genesis-engine/diag34_latency.py`, Tests: `test_diag34_latency.py` (15/15).
- Register: Zeile 226, `S34-GRUENAUER-ES-FAILED-HIGH` / `R2|DIAG-LAT-v1`, Zweck `qa`, Block DEV.
- Eingefrorene Dateien sind unverändert. Die Korrektur lief nur in einer Laufzeitkopie von `fastexec.run_signals`, in der genau eine Zeile ersetzt war.

## Kurzfassung

- Der Fehler ist echt: **457 der 1.212 S34-Trades (37,7 %) wurden früher gefüllt als ES-Entscheidung + 100 ms**.
  - Vorlauf: Median 35,7 ms, p95 99,0 ms, Maximum 99,9 ms.
  - Im schlimmsten Fall lag der Fill also praktisch auf dem Zeitpunkt der ES-Entscheidung.
- Die Wirkung auf das Ergebnis ist vernachlässigbar:
  - Netto vorher −6.123,50 USD, nachher **−6.078,50 USD** (Differenz +45,00 USD).
  - Je Tag +0,10 USD im Mittel, t = 0,31.
  - Kein Trade fiel weg, keiner kam hinzu.
- **Das Urteil zu S34 bleibt: negativ.** Die Korrektur macht S34 weder besser noch schlechter im Sinne einer Entscheidung.

## Zeitbegriffe (wie im Protokoll)

| Begriff | Definition |
|---|---|
| Referenz `t_ref` | letzter MNQ-Trade mit Zeit ≤ ES-Entscheidung (`Ticks.before(t_dec + 1)`); bleibt unverändert |
| letzte benötigte Information `t_dec` | Zeit des ES-Trades, der das Setup entscheidet |
| Orderzeit | `t_dec` |
| früheste Fillzeit | `t_dec` + 100 ms |
| alte Ausführung | erster MNQ-Trade mit Index > k und Zeit ≥ `t_ref` + 100 ms |
| korrigierte Ausführung | erster MNQ-Trade mit Index > k und Zeit ≥ max(`t_ref`, `t_dec`) + 100 ms |

Die Latenz wird nicht doppelt addiert, nichts wird zurückdatiert. Die Referenz sieht keine späteren MNQ-Preise.

## Reproduktion und Parität

| Prüfung | Ergebnis |
|---|---|
| Tage mit S34-Setups (von 878 DEV-Tagesdateien) | 466 |
| Parität alte Regel ↔ gespeichertes R2 | **466 von 466 Tagen**, 1.212 = 1.212 Trades, netto −6.123,50 = −6.123,50 |
| ES-Setups neu berechnet (20 Stichprobentage) | 20 von 20 identisch |
| Kandidaten / ausgeführte Trades | 1.318 / 1.212 |
| zwei Setups auf demselben MNQ-Index | 0 |
| zweiter, einfacher sequenzieller Leser | stimmt mit alter und neuer Regel in 1.212 von 1.212 Fill-Indizes überein |
| Zählung allein aus gespeicherten Trades (ohne Neulauf) | 457 zu früh, gleiche Verteilung, 0 nicht zuordenbar, 0 mehrdeutig |
| Verstöße der korrigierten Regel (Fill < `t_dec` + 100 ms) | 0 |

**Hinweis zum Register:** Dort steht `preliminary: true`, weil das vor dem Lauf fest im Code stand. Der Auftrag verlangte
„vorläufig“ nur bei fehlender Parität. Die Parität hielt vollständig. Die Zahlen sind für diese Diagnose deshalb belastbar.

## Wirkung der Korrektur

| Größe | Wert |
|---|---|
| zu früh gefüllte Trades | 457 von 1.212 (37,7 %) |
| Vorlauf p50 / p95 / Max. | 35,7 / 99,0 / 99,9 ms |
| Abstand letzter MNQ-Trade → ES-Entscheidung, alle Trades, p50 / p95 / Max. | 19,2 / 173,9 / 4.383 ms |
| MNQ-Trade mit exakt gleicher Zeit wie die ES-Entscheidung | 208 |
| andere Fillzeit | 457 |
| anderer Fillpreis | 353 |
| anderer Ausstieg (Zeit oder Preis) | 99, davon anderer Ausstiegsgrund 5 |
| durch die Positionssperre blockiert / zusätzlich | 0 / 0 |
| netto alt → neu | −6.123,50 → −6.078,50 USD (+45,00); die gesamte Differenz stammt aus den 457 Trades |
| je Tag (466 Tage, 209 mit Änderung) | Mittel +0,097 USD, t = 0,31 |
| mittleres netR alt → neu | −0,2465 → −0,2488 |

**Einordnung:**
- Die Richtung der Verzerrung war hier nicht günstig für die Studie. Die korrigierte Fassung ist sogar um 45 USD besser.
- Der Effekt ist statistisch nicht von null zu unterscheiden.
- Im R-Maß sinkt das Mittel leicht, weil sich mit dem Fillpreis bei festem Stoppreis auch das Risiko und damit das 2R-Ziel ändern.

**Gleichstände:** Bei 208 Trades hat der letzte MNQ-Trade dieselbe Zeit wie die ES-Entscheidung.
- Die Fillzeit ist dort in beiden Regeln korrekt.
- Ob dieser MNQ-Print zur Entscheidung schon bekannt war, lässt sich aus zwei Feeds mit identischem Zeitstempel nicht entscheiden.
- Er beeinflusst nur den Referenzpreis für Stoppabstand und Ziel, nicht die Fillzeit.
- Nicht separat nachgerechnet. Das wäre eine neue Version mit eigener Registrierung.

## Fünf reale DEV-Fälle (anonymisiert)

- Auswahl: Minimum, Quartile und Maximum des Vorlaufs unter den 457 betroffenen Trades.
- Datum entfernt.
- Zeiten in ms relativ zur ES-Entscheidung (= 0). Preise als Fill minus Referenzpreis in MNQ-Ticks, inklusive 1 Tick Schlupf.
- Die Fill-Indizes bestätigt der zweite sequenzielle Leser.

| Fall | Seite | letzter MNQ-Trade | frühester erlaubter Fill | alter Fill | korrigierter Fill | Ticks alt → neu | Ausstieg alt → neu | netto alt → neu (USD) |
|---|---|---|---|---|---|---|---|---|
| 1 | Short | −0,001 ms (1 µs davor) | +100 ms | +99,999 ms | +105,0 ms | 2 → 2 | Stopp → Stopp | −33,00 → −33,00 |
| 2 | Long | −17,0 ms | +100 ms | +87,0 ms | +139,0 ms | −2 → −1 | Zeit → Zeit | −29,50 → −29,00 |
| 3 | Short | −54,4 ms | +100 ms | +64,3 ms | +192,8 ms | −1 → −2 | Stopp → Stopp | −11,50 → −12,00 |
| 4 | Long | −72,5 ms | +100 ms | +27,5 ms | +104,5 ms | 14 → 20 | Ziel → Ziel | +41,00 → +47,00 |
| 5 | Long | −291,8 ms | +100 ms | +0,1 ms | +100,5 ms | 1 → 5 | Stopp → Stopp | −19,50 → −21,50 |

Zu Fall 1: Der letzte MNQ-Trade lag 1 µs vor der ES-Entscheidung. Der alte Fill kam deshalb 1 µs vor der Grenze. In der Summary
steht gerundet +100,0 ms. Das ist das Minimum der Verteilung und wirtschaftlich bedeutungslos. Typisch ist ein Vorlauf um den
Median von 36 ms; Fall 3 liegt mit 36 ms genau dort.

## Verwandte Aufrufer (nur statisch geprüft)

Geprüft wurde jede Stelle, die einen Signalindex an `fastexec.run_signals` gibt (direkt oder über `study14.execute`) oder dieselbe
Fill-Formel nachbaut. Es gab keinen Lauf und keine Änderung. Stichproben habe ich selbst nachgelesen: S16, S22 und S40.

**Gemeinsame Schranke für Muster A:** `f = max(i + 1, …)`, und i + 1 ist der erste Trade nach der Entscheidung.
- Ein Fill kommt deshalb nie vor der Entscheidung.
- Er liegt höchstens min(100 ms, t_dec − t[i]) zu früh.

| Klasse | Bedeutung | Studien bzw. Stellen |
|---|---|---|
| **A, gleicher Pfad** | Index = letzter Trade vor einer Entscheidung auf anderer Uhr; Latenz ab t[i] | S34 (gemessen: DIAG34); S12 X01/X02 (Ende der Nachrichtenminute); S14 Konfigurationen auf Zeitkerzen T1/T3/T5; S15 ZABS-ABS1, ABUB, ABSF-T5, BUBA; S16 (Berührung + 60 s); S22/S22B (Minutenschluss; schon im Audit vom 25.12. vermerkt). Dazu die Zeit-Placebos in `study12.controls` und `study14.controls`. |
| **B, konservativ** | erster Trade nach der Entscheidung, Fill eher zu spät | S2, S3, S4 (Limit), S5, S21, S24, S37 |
| **C, ereignisgetrieben** | der Trade am Index entscheidet selbst; nicht betroffen | S12 X03–X08; S14 Range-, Bubble- und BREAK-Konfigurationen, darunter der einzige geprüfte S14-Kandidat; S15 BUBI/BRKB/BRKR; S17, S19, S20, S23, S25; S26–S28, S30–S32; S4 G06MKT; PULSE P1 |
| **D, eigene korrekte Uhr** | Fill = erster Trade ab Entscheidung + 100 ms | S18, S35, S36, S38, S39, **S40, S41** |
| ohne Latenz (by design) | `latency_ms = 0`, Paritätsprüfungen | `batch1m.py` (execcheck), `audit_c02.py` |

**Einordnung:**
- Alle gegateten oder ausgewählten Kandidaten mit Muster A sind im Register bereits gescheitert: S12 X01/X02, S15 ABUB und BUBA,
  S16, S22/S22B, S34.
- Gemessen ist der Effekt nur für S34. Dort ist er vernachlässigbar.
- Für die anderen Studien gilt nur die statische Schranke. Eine pauschale Ungültigkeit folgt daraus nicht.
- S40 und S41 nutzen eine eigene, korrekte Uhr und sind nicht betroffen.

**Nebenbefund, nicht Teil des Auftrags:** In `run_signals` füllen Zeit- und Flat-Ausstiege am ersten Trade ab dem Timer, ohne
Latenz. Die eigene Ausführung von S35–S41 addiert dort 100 ms. Ungemessen, nur notiert.

## Grenzen

- Nur DEV, nur Ausstiegsvariante R2, keine Schwellenänderung, keine weiteren Jahre.
- Die anderen S34-Varianten (R1, T5, T60) wurden nicht nachgerechnet.
  - Sie nutzen dieselbe Einstiegslogik, also ist ein ähnlicher Anteil zu früher Fills zu erwarten.
  - Wegen anderer Ausstiege und der Positionssperre sind die ausgeführten Trades aber nicht dieselben.
  - Zahl und Nettoeffekt sind dort ungemessen.
- MNQ und ES sind Endlosreihen, keine echten Feeds. Die Uhrzeiten beider Märkte stammen aus derselben Datenquelle; Feed-Laufzeiten
  zwischen den Börsenstandorten sind darin nicht abgebildet.
