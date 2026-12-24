# Studie 16 — Kontext-Regelsuche an Zonen (Walk-Forward)

Vorab registriert und eingefroren (`STUDY16_PROTOKOLL.lock.json`, Version STUDY16-v1), **bevor ein Ergebnis von Studie 15 angesehen wurde**.
Runner: `research/genesis-engine/study16.py`, Tests: `test_study16.py`.

## Idee

Beim Scalping entscheidet man im Kontext: Welche Zone? Was macht der Orderflow dort (Absorption, große Orders, Delta, Abprall)? Wo steht der Markt (VWAP-Seite, Trend, Tageszeit, Volatilität, Anlauf-Tempo)?

Statt fester Einzelregeln werden bei **jeder Zonenberührung alle Merkmale gleichzeitig** erfasst. Dazu kommen für Fade und Durchbruch die tickgenau ausgeführten Ergebnisse. Eine Regelsuche über Kombinationen aus bis zu 3 Bedingungen wird **im Walk-Forward** geprüft: Gelernt wird nur auf der Vergangenheit, getestet auf dem nächsten, ungesehenen Jahr.

## Ereignisse

- **Zonen-Quellen:** wie Studie 15, d. h. HVN60/240/1440, Vortag/Vorwoche VAH/VAL/POC, überlappende LVN, VA5-Kanten. Bausteine unverändert aus `study14.py`/`study15.py`; beide Locks werden geprüft.
- **Zusammenfassung:** Berührungen mit gleicher Anlaufseite, ≤ 60 s nach der ersten und Zone ≤ 4 Ticks entfernt ergeben ein Ereignis. Die beteiligten Quellenfamilien werden gemerkt.
- **Entscheidung:** 60 s nach der Berührung (letzter Trade ≤ Berührung + 60 s), nur im Fenster 09:35–15:45 ET.

## Merkmale (17, binär, nur Daten bis zur Entscheidung)

| Merkmal | Bedeutung |
|---|---|
| z_multi | ≥ 2 verschiedene Quellenfamilien (Überlappung) |
| z_hvn, z_vp, z_lvn, z_va5 | Ereignis enthält HVN- / Vortag-Vorwoche- / LVN- / VA5-Zone |
| abs_f / abs_b | Heavy-Absorption-Kerze (1 Minute, L100, k2) an der Zone auf Fade- bzw. Durchbruch-Seite |
| bub_att / bub_fade | Bubble ≥ q 0,999 (Mittel der letzten 20 Tage) in Angriffs- bzw. Fade-Richtung zwischen Berührung und Entscheidung |
| dlt_f | Delta von Berührung bis Entscheidung in Fade-Richtung |
| rej | Preis bei der Entscheidung ≥ 2 Ticks in Fade-Richtung über dem Berührungspreis |
| pen | ≥ 3 Ticks Durchstich hinter die ferne Kante |
| vwap_f | Fade-Richtung liegt auf der richtigen VWAP-Seite (Long über dem Sitzungs-VWAP) |
| trend_f | 30-Minuten-Veränderung in Fade-Richtung |
| open90 | Entscheidung vor 11:00 ET |
| hivol | Tagesspanne (RTH bis jetzt) ≥ 0,5 × mittlere RTH-Spanne der letzten 20 Tage |
| fast | Anlauf: \|Preis jetzt − Preis 5 Minuten vor Berührung\| ≥ 0,15 × mittlere 20-Tage-Spanne |

## Ergebnisse je Ereignis (6, tickgenau)

- Richtung **F** (Fade, Stop 6 Ticks hinter der fernen Kante) bzw. **B** (Durchbruch, Stop 6 Ticks hinter der nahen Kante).
- Ausstieg R2 (30 Minuten), R3 (60 Minuten) oder T60.
- fastexec mit 100 ms Latenz und S1. Primär **S1G** (Gutschrift 0,8 Tick je Rundreise nach G26), S1 als Stresstest.
- Stopabstand 4–60 Ticks, sonst kein Trade.

## Regelsuche

- **Regeln:** Konjunktionen aus 1–3 Literalen (Merkmal = 1 oder = 0) über verschiedene Merkmale. Das sind 6.018 Regeln × 6 Kombinationen = **36.108 Regeln je Fold**.
- **Walk-Forward:**

  | Fold | Training | Test (ungesehen) |
  |---|---|---|
  | 1 | 2021 | 2022 |
  | 2 | 2021–2022 | 2023 |
  | 3 | 2021–2023 | 2024H1 |

- **Zulässig im Training:** Trades ≥ 60 je Trainingsjahr, PF(S1G) ≥ 1,10, Netto > 0. Ereignisse werden im Training unabhängig gezählt.
- **Auswahl je Fold:** höchste t-Statistik der Tages-PnL (S1G).
- **Test:** höchstens eine offene Position; Ereignisse während eines offenen Trades entfallen.

## Gate (zusammengesetzter OOS-Teil 2022 + 2023 + 2024H1)

1. OOS-Trades ≥ 150; PF(S1G) ≥ 1,15; Netto S1 > 0 (Stresstest).
2. Jedes der 3 OOS-Jahre netto (S1G) > 0.
3. Block-Bootstrap der OOS-Tages-PnL: p < 0,05.
4. **Zufallsregel-Kontrolle:** 1.000-mal je Fold eine zufällige zulässige Regel; OOS-Netto der Auswahl besser als 90 % (p < 0,10).
5. **Zufallsrichtung:** gleiche Ereignisse, Richtung je Trade zufällig F/B (1.000-mal), p < 0,10.
6. Beta-Überschuss gegenüber Halten gleicher Seite und Dauer > 0 mit p < 0,10 (Basis S1).

## Grenzen (ehrlich)

- Die Merkmale wurden in Kenntnis der Studien 9–15 gewählt; leichte Kontamination.
- Die OOS-Jahre 2022–2024H1 wurden in früheren Studien als DEV gesehen, aber nie von **dieser** Auswahlprozedur.
- Ein Bestehen ist ein Kandidat für VAL 2H2024; deren Öffnung braucht die ausdrückliche Freigabe des Nutzers.
- Keine Orders, kein Scharfschalten.

## Prüfungen vor dem Einfrieren

- **Unit-Tests:** Regelanzahl, Maske/Name, Nicht-Überlappung, Ereignis-Zusammenfassung. Ein dabei gefundener Fehler wurde vor dem Einfrieren behoben: Ereignisse mit > 60 s Abstand fielen weg.
- **Synthetischer End-to-End-Test** mit Zufallsdaten, keine Marktdaten:
  - Ein eingebautes Muster (z_multi & abs_f, F|R2) wird in allen 3 Folds gefunden, und das Gate besteht.
  - Bei reinem Rauschen erreicht die beste Trainingsregel t = 3,6 und fällt OOS durch; Gate nicht bestanden.
- **Probelauf** 2021-02-01..03, nur Anzahlen und Laufzeit, **keine PnL angesehen**: etwa 83–94 Ereignisse/Tag, etwa 2 s/Tag.
