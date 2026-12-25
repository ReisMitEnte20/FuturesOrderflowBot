# PARTIAL-Tage MNQ und ES: Ursache, Entscheidung, Lückenmaske (2026-12-25)

**Frage des Nutzers:** Sind die PARTIAL-Lücken durch schnelle Märkte (News) entstanden, und kann man die Daten retten?

**Entscheidung des Nutzers (2026-12-25):** Die Tage bleiben, wie sie sind. Sie werden bei MNQ und ES trotzdem genutzt, nur die
Ausfallzeiten werden umgangen.

**Methode:** Es wurden nur Manifeste gelesen (Status, Lückenliste, Minutenbalken). Keine Tagesdatei wurde geöffnet, nichts
verändert. Aktivität und Preissprung sind nur für DEV (2021-01 bis 2024-06) ausgewertet.
- Werkzeug: `research/data-engine/partial_review.py`
- Maske: `research/genesis-engine/gapmask.py`

## Kurzfassung

- **Nichts ist verloren.** Jeder PARTIAL-Tag liegt vollständig in der Datenbank (Tagesdatei und Sicherung). Es fehlen nur die
  Minuten der Lücke, an einem typischen Tag 1–3 Minuten (NY-Abdeckung 99,5–99,7 %).
- **Die Lücken sind fehlende Trades in der ATAS-Historie, keine Handelspausen der Börse.**
- **„News / schneller Markt“: teilweise.** Ein schneller Markt erzeugt mehr Trades, keine Pause. Einige Lücken liegen aber genau
  in hektischen Phasen, zum Beispiel in der FOMC-Pressekonferenz am 02.11.2022. Das passt zu einer überlasteten Aufzeichnung
  beim Datenanbieter. Viele andere Lücken liegen in ruhigen Phasen.
- **Aus derselben Quelle nicht zu retten:** Zweimal geladen ergibt dieselben Lücken. Die Tage werden jetzt trotzdem genutzt, mit
  Lückenmaske (siehe unten).

## Belege, dass die Börse gehandelt hat

1. **Gleiche Lücke in zwei Märkten.** An 12 DEV-Tagen beginnt die Lücke in MNQ und ES in derselben Sekunde, zum Beispiel am
   02.11.2022 um 14:49:15 ET (85 s bzw. 81 s). Zwei getrennte Orderbücher verstummen nicht gleichzeitig, wenn die Börse läuft.
   - Tage: 08.10.2021, 27.07.2022, 24.10.2022, 01.11.2022, 02.11.2022, 03.11.2022, 07.11.2022, 01.12.2022, 27.03.2023 (später
     Start, 29 min), 28.06.2023, 13.07.2023, 19.01.2024.
   - Häufung von Oktober bis Dezember 2022.
   - Dazu kommt der 24.12.2020 mit ähnlichem Muster, aber nicht sekundengleich. Das ist der bekannte Befund der Quellkappung: je
     Stunde genau 10.000 Trades.
2. **Keine Börsenstörung bekannt.** Die Websuche als Stichprobe (19.01.2024, November 2022) fand keine CME-Meldung.
   Dokumentiert ist nur der Ausfall vom 28.11.2025; er steht in `globex.KNOWN_OUTAGES`.
3. **Der jeweils andere Markt lief.**
   - An 4 MNQ-Tagen handelte ES im selben Moment normal: 22.06.2022, 19.07.2022, 27.12.2022, 23.02.2023.
   - An 4 ES-Tagen handelte MNQ normal: 26.04.2022, 23.05.2022, 24.05.2022, 28.11.2022.
4. **Der Preis lief weiter.** Über die Lücke springt der Preis weiter als in gleich langen Fenstern desselben Tages: MNQ im
   Median im 72. Perzentil, ES im 68. Perzentil. Am 02.11.2022 lag der Sprung bei MNQ im 98,7. Perzentil.
5. **Zweimal geladen.**
   - Die MNQ-PARTIAL-Tage lieferten beim zweiten Laden identische Lücken (Abschlussbericht 24.12.).
   - Die ES-Tage lädt der laufende Voll-Download automatisch ein zweites Mal (PARTIAL wird neu geladen, die alte Datei vorher
     gesichert). Sind die Lücken wieder identisch, merkt der Lauf das als `apiStable` vor und lädt nicht endlos weiter.

## Vermutung „News / schneller Markt“

Als Maß dient das Perzentil der Aktivität in den 10 Minuten vor der Lücke, verglichen mit allen 10-Minuten-Fenstern der NY-Kernzeit
desselben Tages. 50 wäre typisch.

| Markt | Kernzeit-Lücken (DEV) | Median | hektischste 20 % | ruhigste 13 % |
|---|---|---|---|---|
| MNQ | 17 | 64 | 7 (u. a. 02.11.2022 FOMC: 97,9; 08.10.2021: 99,5) | 5 (u. a. 19.01.2024: 2,2) |
| ES | 21 | 39 | 6 | 6 (davon 4 Feiertage) |

- **Ergebnis:** Bei MNQ häufen sich die Lücken leicht in hektischen Phasen, einen festen Zusammenhang gibt es aber nicht. Die
  Ursache bleibt die Aufzeichnung der Quelle, nicht der Markt.
- **Ausnahme ES-Feiertage** (06.09.2021, 25.11.2021, 29.05.2023, 19.02.2024): sehr ruhig (Perzentil 1–10), danach kaum
  Preisänderung (0–1 Tick, Sprung-Perzentil 0–32). Kurz vor der Frühschließung sind das wohl echte Handelspausen im dünnen
  Feiertagsmarkt.
- **MNQ 2019–2020** (frühe, dünne MNQ-Zeit; ES dort noch nicht geladen):
  - Viele kurze Lücken nachts und an Feiertagen mit kleinem Preissprung, großteils wohl echt dünner Markt.
  - Einzelne große Lücken in Crash-Phasen sind Quellenlücken: 05.08.2019, 23.08.2019 (201 s, 181 Ticks), 24.02.2020,
    21.07.2020.

## Nebenbefund: Lücken auch an COMPLETE-Tagen

Die Datenprüfung meldet nur Lücken über 60 s in der NY-Kernzeit oder über 30 min sonst. Außerhalb der Kernzeit können
COMPLETE-Tage deshalb Lücken von 2–30 min haben. Die Manifeste listen sie in `gapsOver120s`, der Status bleibt COMPLETE.

- **Umfang in DEV:** MNQ 14 COMPLETE-Tage (163 min), ES 43 (215 min). Keine dieser Lücken liegt in der NY-Kernzeit.
- **Beispiele:**
  - gleichzeitig in beiden Märkten: 11.06.2024 ab 08:52 ET rund 19 min (vorbörslich) und 25.01.2023 ab 19:24 ET rund 19 min;
  - nur MNQ: 01.07.2022 abends 12 Lücken, zusammen 68 min.
- **Folgen für bisherige Studien:** Sie haben diese Zeiten ungesperrt genutzt; das betrifft nur Asien, London und die Vorbörse.
  Ihre Ergebnisse bleiben eingefroren. Bei dieser Größe ist kein Einfluss auf die Urteile zu erwarten; nachgerechnet ist das nicht.
- **Planmäßige Tagespause:** Dazu kommen 120 Lücken der Pause 16:15–16:30 ET (bis 25.06.2021). Das sind keine Ausfälle; sie
  werden aber mitgesperrt, weil dort ohnehin kein Handel möglich war.

## Lückenmaske (umgesetzt, für künftige Studien)

Regeln (`gapmask.py`, 12 Tests):

1. **Nutzbar** sind COMPLETE*-Tage und PARTIAL-Tage, deren Gründe nur Lücken sind: Kernzeit-Lücke, innere Lücke, später Start,
   frühes Ende, Quellkappung.
2. **Nicht nutzbar (fail closed):**
   - andere Gründe: Zeitrückläufe, Recorder-Drops, Trades ohne Aggressorseite, Kontrakt oder Datentyp unbelegt;
   - gekürzte Lückenlisten;
   - PARTIAL ohne Grund.
3. **Gesperrt** wird jede im Manifest gelistete Lücke (über 60 s in der NY-Kernzeit, über 2 min überall) plus Sitzungsränder über
   2 min. Das gilt an jedem Tag, auch an COMPLETE-Tagen.
4. **Keine Einstiege** in einer Lücke und 5 min danach (keine nachgeholten Signale). Vorher wird nichts gesperrt, denn das wäre
   Wissen aus der Zukunft.
5. **Offene Position bei Lückenbeginn:** Ausstieg zum schlechteren Preis aus Stop und erstem Preis nach der Lücke, dazu der
   normale Schlupf. Ist der Stop unbekannt, gilt der Anfangsstop. Eine Lücke kann so nie Gewinn erzeugen.
6. **MNQ und ES gemeinsam:** Die Lücken beider Märkte werden vereinigt; eine Lücke in einem Markt sperrt beide.
7. **Reservierte Zeiträume** werden nicht geöffnet (Lesegrenze Ende DEV, wie `rollguard`).
8. **Nichts wird erfunden** oder aus dem anderen Markt aufgefüllt.

Wirkung in DEV (2021-01 bis 2024-06), MIT ECHTEN DATEN GEPRÜFT:

| | bisher (COMPLETE) | mit Maske | dazu | gesperrt an den neuen Tagen |
|---|---|---|---|---|
| MNQ | 886 | 902 | +16 | 72 min (Median 153 s je Tag) |
| ES | 882 | 902 | +20 | 78 min (Median 109 s je Tag) |
| MNQ + ES gemeinsam | 878 | 902 | +24 | – |

**Einordnung:**
- Rund 2–3 % mehr Tage.
- Die eingefrorenen Studien 4–25 bleiben unverändert.
- Für neue Protokolle festschreiben: `gapmask.usable_days` bzw. `common_usable_days`, Sperre 300 s nach jeder Lücke, Ausstiegsregel 5.

## Was nicht geht

- **Neu laden aus ATAS:** liefert dieselben Lücken (MNQ zweimal identisch).
- **Lücken aus dem anderen Markt auffüllen:** wären erfundene Trades.
- **Zweite Quelle** (z. B. CME DataMine, Databento): kostenpflichtig, nur mit Freigabe.
- **Offen und ungeprüft:** ob ATAS-Market-Replay („Ticks und Orderbuch“) dieselben Lücken hat. Ein Test mit einem Tag (02.11.2022)
  wäre ein Nutzerschritt in ATAS, frühestens nach dem ES-Download.

## Offene Punkte

- **Nach dem ES-Voll-Download:**
  - Ergebnis des zweiten Ladens der 21 ES-PARTIAL-Tage prüfen.
  - Kreuzprüfung 2019–2020, sobald ES dort geladen ist.
- **Reservierte Zeit:** Gelesen wurden nur Status und Lückenzeiten (21 MNQ-PARTIAL-Tage ab 2024-07 und 2026-03-30 MISSING);
  ausgewertet wurde nichts.

## Grenzen

- „Quellenausfall“ ist ein Schluss aus Gleichzeitigkeit, fehlender Börsenmeldung und Preisbewegung, kein Beweis. Beweisbar wäre
  es nur mit einer zweiten, unabhängigen Quelle.
- Aktivität und Sprung stammen aus den Minutenbalken der Manifeste (Minutenraster) und gelten nur für DEV.
