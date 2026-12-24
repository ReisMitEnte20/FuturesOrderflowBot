# GENESIS Studie 7 – Vorregistrierung (Fortsetzungs-/Trend-Familie, RTH, 9 Hypothesen auf dem 1-Minuten-Cache)

**Status:** vorab registriert am 24.12.2026, **vor** jedem Ergebnis dieser Studie. Die Hypothesen wurden ausgewählt, **bevor** DEV-Renditen für
diese Studie angesehen wurden.

**Lock:** `STUDY7_PROTOKOLL.lock.json` mit SHA256 dieses Dokuments, `research/genesis-engine/study7.py` und `test_study7.py`. Die
genutzten Studie-6-Module `bars1m.py` und `batch1m.py` sind unverändert unter `STUDY6_PROTOKOLL.lock.json` eingefroren.

**Ausgangslage:**
- Studie 6: Umkehrregeln auf 30–60 min verlieren. Fortsetzungsregeln (H02, N03/LO, OF1/RET) sind leicht positiv.
- **Gefahr:** Das kann allein die Long-Drift 2021–2024 sein (N03: long +5,8k, short −0,35k).
- Diese Studie ist damit **durch Ergebnisse früherer Studien motiviert**. Das ist offengelegt und wird über N und die Pflicht-Kontrollen
  (a)–(c) berücksichtigt.

**Mehrfachtest:**
- N_bekannt = Konfigurationen im Log vor Studie 7 (49) + 9.
- N_konservativ = N_bekannt + 12 (Studie 8, Umfang beim Einfrieren unbekannt) + 18 (Vorauswahl aus Studie 5).
- Ist Studie 8 beim Bericht bereits im Log, zählt sie dort mit (der Bericht liest das Log).

## Ausschlüsse und Abgrenzung

Ausgeschlossen sind:
- ALPHA IV M01, M02, M04–M06, M10–M13, M22, M57;
- ORB/Gap (M08, Marx 2026), Noise-Band-Momentum M07, NR-Ausbruch M26, LETF-Tagesende M54;
- PULSE;
- die Studien 2–6 einschließlich H01–H11, N03, OF1, OFN;
- die Themen der Studie 8: Nicht-RTH-Sitzungen, Kalender- und strukturelle Flüsse.

Alle Hypothesen handeln nur RTH (Einstieg ≥ 10:00 ET), Haltedauer 30 min bis Schluss, höchstens 3 Trades je Tag (per Gate geprüft).

## 0. Gemeinsame Festlegungen

Wie Studie 6 (`batch1m`):
- Cache `bars1m`, nur DEV 2021-01-01..2024-06-30, `check_use("development")`;
- 40 Tage Aufwärmen, Schwellen expandierend aus Vortagen (≥ 40 Werte);
- `SD_h` und Katastrophen-Stop wie in Studie 6;
- Einstieg an der Eröffnung des ersten Balkens ≥ T, Stop ab Einstieg, Zeitausstieg/Flat 15:59;
- Gebühren aus `config/`, S1 = 1 Tick primär, S2 = 2 Ticks für das Gate, S3 nur Bericht;
- eine Position je Hypothese.

Ausführungsabgleich gegen `fastexec` (Studie 6): mittlere |Δ| 0,07 USD je Trade. Vor jeder VAL folgt eine tickgenaue Nachrechnung.

## 1. Hypothesen (Parameter ex ante, kein Raster)

| ID | Mechanismus / Literatur | Regel |
|---|---|---|
| **K01** | Market-Profile-Logik (Dalton): Erweiterung der Initial Balance zeigt Teilnehmer mit längerem Zeithorizont; Fortsetzung | IB = Hoch/Tief 09:30–10:30 (Breite ≥ 8). Erster Minutenschluss ≥ IBH + 0,5·Breite, also Spanne ≥ 1,5 × IB. **Long**, wenn das Delta seit 10:30 > 0 (Short gespiegelt). Je Seite der erste Schluss, sonst verfallen. Ausstieg Flat; Stop IBH − 2 (mindestens 8) |
| **K02** | Trendtag-Pullback: an Trendtagen ist der VWAP Referenz der Institutionen (Berkowitz/Logue/Noser 1988) | Ab 10:30 je Minute. **Long**, wenn: ≥ ⅔ der RTH-Minuten schlossen über dem laufenden RTH-VWAP; die Vorminute schloss darüber; die letzte Minute berührt den VWAP (Tief ≤ VWAP < Schluss). Short gespiegelt; je Seite einmal. Ausstieg Flat, Stop `SD_60` |
| **K03** | Mehrskalen-Einigkeit: gleichgerichtete Signale über mehrere Horizonte sind robuster als ein Horizont (Moskowitz/Ooi/Pedersen 2012, Intraday-Übertragung) | T ∈ {11:00, 12:30, 14:00}. sign(r15) = sign(r60) = sign(p − RTH-Eröffnung) = sign(CVD seit 09:30) ≠ 0 → Richtung. 60 min, Stop `SD_60` |
| **K04** | Bruch des Vortages-Hochs/-Tiefs mit hohem Volumen: Stopps und Momentumhändler beschleunigen (Osler 2003, Stop-Kaskaden) | 5-min-Raster 10:05–14:00. Erster Bruch in der RTH: Preis ≥ VH + 2, vorher kein RTH-Hoch ≥ VH + 2. Volumen der letzten 5 min ≥ q80 seines Halbstunden-Buckets. **Long** (Short gespiegelt mit VT). VH/VT stammen vom unmittelbar vorherigen Handelstag (sonst kein Signal). 60 min, Stop `SD_60` |
| **K05** | Trendtag-Erkennung: frühe Spannen-Expansion mit Schluss am Extrem kündigt Trendtage an (Market Profile; Crabel 1990) | 11:00: Spanne 09:30–11:00 / mittlere RTH-Spanne der 20 Vortage ≥ q80 (expandierend). **Long**, wenn die Schlusslage ≥ ⅔ und der Preis > RTH-Eröffnung (Short gespiegelt, ≤ ⅓). Ausstieg Flat, Katastrophen-Stop |
| **K06** | Absorptionsfreie Fortsetzung: Großorders in Trendrichtung ohne große Gegenorders zeigen informierte Nachfrage ohne passiven Widerstand (Chan/Fong 2000; Kyle 1985) | T ∈ {10:30, 12:00, 13:30}. Fenster 30 min: \|r30\| ≥ q60, sign(Delta30) = sign(r30), Großvolumen (≥ 10 Lots) mit dem Trend ≥ 10 und ≥ 2 × Großvolumen gegen den Trend. Fortsetzung 30 min, Stop `SD_30` |
| **K07** | Pfad-Effizienz (Kaufman 1995): ein effizienter Vormittagspfad zeigt geordneten Trend | 11:30: ER = \|p − RTH-Eröffnung\| / Σ\|Δp\| der Minuten 09:30–11:30 ≥ q80 → Richtung sign(p − Eröffnung). Ausstieg 13:00, Stop `SD_60` |
| **K08** | Neues RTH-Extrem mit gleichlaufendem Stundendelta: Ausbruch mit aggressiver Unterstützung | T ∈ {11:00, 12:30, 14:00}. Neues RTH-Hoch in [T−30, T) und Delta60 > 0 → **Long** (Short gespiegelt). 30 min, Stop `SD_30` |
| **K09** | Ausbruch aus der Mittagsspanne: die Nachmittagsbewegung folgt dem Fluss, der die ruhige Mittagsphase verlässt (Admati/Pfleiderer 1988, Liquiditätsballung) | Spanne 11:30–13:30. 5-min-Raster 13:35–15:00. Erster Preis ≥ Hoch + 2 mit Delta seit 13:30 > 0 → **Long** (Short gespiegelt); je Seite einmal. Ausstieg Flat, Stop `SD_60` |

### Offenlegung der Nähe zu verworfenen Hypothesen

- **K01/K04/K09 vs. ORB (M08, Marx):**
  - ORB handelt den ersten Bruch der 5–30-min-Eröffnungsspanne.
  - K01 verlangt eine bereits **erweiterte** Spanne (1,5 × 60-min-IB) nach 10:30 plus Flussbestätigung.
  - K04 nutzt das **Vortages**-Niveau mit Volumenfilter.
  - K09 nutzt die **Mittags**-Spanne am Nachmittag.
  - Alle drei bleiben verwandt (Ausbruchs-Familie); die Pflicht-Kontrollen gelten auch für sie.
- **K03/K05/K07 vs. M01, Studie 5 OF1/RET und M07:**
  - M01 sagt die letzte aus der ersten Halbstunde voraus. OF1/RET setzt die Erststunden-Rendite bis Schluss fort. M07 ist ein Noise-Band.
  - K03 verlangt die Einigkeit von vier Größen inklusive CVD und hält 60 min.
  - K05 bedingt auf Spannen-Expansion **und** Schlusslage; das ist am nächsten an OF1/RET.
  - K07 bedingt auf die Pfad-Effizienz und hält nur bis 13:00.
- **K06 vs. H08 (Studie 6):** H08 nutzt die Großorder-Imbalance ohne Preisbedingung (60/60 min). K06 verlangt eine Preisbewegung (q60), Gesamtdelta und Großorders in gleicher Richtung sowie das Fehlen großer Gegenorders (30/30 min).
- **K08 vs. H07 (Studie 6):** Dasselbe Ereignis „neues Extrem“, aber mit **gleichlaufendem** statt gegenläufigem Delta, 30-min-Fenster und 30 min Haltedauer. Gewählt im Wissen, dass H07 (Umkehr) verlor; das ist offengelegt.
- **K02 vs. M18 (VWAP-Reversion, verworfen):** K02 ist die entgegengesetzte Logik (Fortsetzung vom VWAP weg, nur an Trendtagen).

## 2. Kontrollen

1. **Zufallsrichtung** (20 Seeds; gleiche Einstiege/Stops/Ausstiege, Seite zufällig) → `p_dir`.
2. **Timing-Placebo** (20 Seeds; gleiche Seite, gleicher Stop, gleiche Haltedauer bzw. Flat, zufällige Entscheidungsminute) → `p_time`.

   | Hypothese | Fenster (ET) |
   |---|---|
   | K01 | 10:31–15:00 |
   | K02 | 10:30–14:30 |
   | K03 | 11:00–14:00 |
   | K04 | 10:05–14:00 |
   | K05 | 10:00–13:00 |
   | K06 | 10:30–13:30 |
   | K07 | 10:00–13:30 |
   | K08 | 11:00–14:00 |
   | K09 | 13:35–15:00 |

3. **Drift-/Beta-Basislinie:**
   - Je Trade: Netto minus „immer long zur selben Uhrzeit, gleiche Haltedauer, gleiche Kosten“.
   - Die Basislinie ist das Mittel über alle gehandelten DEV-Tage: Einstieg an der Eröffnung der ersten Minute ≥ T, Ausstieg an der Eröffnung der ersten Minute ≥ Ausstiegszeit (bzw. Flat), ohne Stop.
   - Tagesreihe des Überschusses; einseitiger zirkulärer Block-Bootstrap (5 Tage) → `p_beta`.
   - Nur berichtet, ohne Gate: Überschuss gegen „long am selben Tag“.
4. **Seiten-Symmetrie:**
   - Long und Short getrennt.
   - Einseitiger t-Test (Normalapproximation) `P(Mittel_short < 0)` → `p_short_neg`.

## 3. Gate (je Hypothese, alle Punkte Pflicht)

- **Gate wie Studie 2:**
  - ≥ 200 Trades;
  - PF ≥ 1,10 (S1);
  - Erwartung > 0;
  - Netto S2 > 0;
  - `p_dir` < 0,10;
  - Holm-p ≤ 0,20 über die 9 Hypothesen (Block-Bootstrap der Tagesnetto-Reihe S1);
  - Kill bei ≥ 2 negativen DEV-Jahren.
- **(a) Drift/Beta:** Überschuss über die Basislinie > 0 **und** `p_beta` < 0,10.
- **(b) Symmetrie:** Die Short-Seite allein ist **nicht** signifikant negativ; Verstoß, wenn Netto_short < 0 und `p_short_neg` < 0,10.
- **(c) Timing:** `p_time` < 0,10.
- **Häufigkeit:** höchstens 3 Trades an jedem Tag.
- **Nur berichtet:** Deflated Sharpe mit N_bekannt und N_konservativ; je Jahr, je Seite, Ausstiegsgründe.

## 4. Tests vor dem Einfrieren (`test_study7.py`, nur synthetische Daten)

- **Präfix-Kausalität:** Jedes Merkmal mit Zeit T bleibt identisch, wenn die Balken ab T fehlen oder verändert werden; das schließt die kumulativen VWAP-/CVD-Größen ein.
- **Historie nur aus Vortagen:** Ein Leck wäre erkennbar.
- **Signalgrenzen:** ≤ 3 je Tag, „erstes Ereignis“ je Seite; ein starker Aufwärtstrend ergibt bei K01/K03/K07 nur Longs.
- **Basislinie und Raster:** exakte Handrechnung; NaN-Tage fallen heraus.
- **Seiten-Test und Kontrollen:** 20 Seeds.
- **Vortag:** Montag → Freitag.
- **Mutationsprobe**, alle müssen erkannt werden:
  - Lookahead im Preis;
  - Lookahead in kumulativen Größen;
  - Historien-Leck;
  - Vorzeichen der Basislinie;
  - „erstes Ereignis“ entfernt;
  - Seiten-Test umgedreht;
  - Raster verschoben.

## 5. Ablauf

1. Lock, danach `study7.py run` (verweigert ohne gültigen Lock), dann `report --log`.
   - Das Log wird unter exklusiver Sperrdatei `EXPERIMENT_LOG.jsonl.lock` ergänzt und unmittelbar davor neu gelesen.
2. `STUDY7_ERGEBNIS_DEV.md` wird auch bei negativem Ergebnis geschrieben.
3. **Besteht eine Hypothese:** Stopp, keine VAL, Meldung an den Hauptstrang zur tickgenauen Nachrechnung mit `fastexec`.
4. **Besteht nichts:** Ergebnis dokumentieren, keine Nachoptimierung.
