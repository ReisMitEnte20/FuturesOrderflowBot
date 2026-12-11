# MNQ Orderflow Confluence Scalper V1 — Freeze (vor dem ersten PnL-Lauf)

**Festgelegt:** 2026-12-07, bevor ein Confluence-Trade berechnet wurde. Werte: [`config/strategies/confluence-scalper-v1.json`](../config/strategies/confluence-scalper-v1.json)
(Version 1.0.0). Änderungen nach Sicht der Ergebnisse sind verboten; ein Fehlerfix bekommt eine neue Version, und die betroffenen Läufe werden neu gerechnet.

**Nur lokale Forschung.** Keine Orders, kein Paper-Start, keine Broker- oder Lucid-Verbindung, keine kostenpflichtigen Daten.

## 0. Herkunft der Regeln

| Quelle | Inhalt |
|---|---|
| **Nutzer (Aussage)** | 1 voller Einstieg, kein Nachkauf/Pyramiding/Martingale; weitere Bestätigung ändert weder Menge noch Stop noch Ziel |
| **Nutzer** | Reaktion baut sich über mehrere Kerzen auf; 2, manchmal 3 Bestätigungen gehören zusammen, nicht zwingend gleichzeitig |
| **Nutzer** | Einstieg in der offenen Kerze erlaubt, wenn die Daten die Entscheidung in dem Moment zulassen |
| **Nutzer** | Bestätigungen A Heavy Absorption an relevantem Preisbereich, B Delta-/CVD-Divergenz, C Gegenreaktion im 4RxV, D Aggressoren ohne Fortschritt trotz Volumen |
| **Nutzer** | Stop ≈ 40 Roh-Ticks, teils strukturell; Ziel oft 40–60 Roh-Ticks |
| **Nutzer** | Bei gutem Tagesgewinn manchmal Schluss nach 2 Trades – **kein** pauschales Limit |
| **Nutzer** | Aggressive Größe gilt nur für die Evaluation |
| **Modellannahme** (alles Weitere) | Zahlen, Fenster, Formeln, Reihenfolgen und Kostenmodell unten sind Präzisierungen dieses Freezes, keine Nutzeraussage |

## 1. Was frühere Läufe prüften und was hier neu ist

- Smart POI (`smartpoi-20261206-175916`, [SMART_POI_RULES.md](SMART_POI_RULES.md)): je Strategie **eine** Bestätigung am Schluss **derselben**
  Kerze (z. B. A = HA in der Zone, B = Delta-Divergenz), Ablation einzeln. Keine Kombination über mehrere Kerzen, kein Gedächtnis.
- NY POC V1 ([NY_POC_REACTION_V1.md](NY_POC_REACTION_V1.md)): Preisreaktion am Vor-NY-POC ohne Orderflow-Pflicht.
- **Neu hier:** zeitversetzte Erkennung. Eine Reaktion bekommt ein Gedächtnis: Die erste gültige Bestätigung öffnet ein festes 5-Minuten-Fenster,
  in dem die zweite oder dritte unabhängige Bestätigung hinzukommen darf. Zusätzlich die Unabhängigkeitsregel (A/D desselben Volumenschubs = 1).

## 2. Daten-Manifest und Spuren

### Spur H – historische Minuten (448 Sessions, 231 Tage, 02.01.–24.11.2026)

- 1m-OHLC und 1m-Footprint Bid×Ask je Rohpreis (1 Tick) aus `artifacts/strategy-research/candles` / `footprint1m` (lokal, nicht im Git).
  Herkunft: ATAS-Replay „CandlesAndGeneratedBestPrices“ ([SESSION_DATA_INVENTORY.md](SESSION_DATA_INVENTORY.md)). Bid/Ask je Stufe und Minute
  stammen aus Originaldaten (5m-Abgleich 275/276 identisch); die **Reihenfolge innerhalb der Minute ist erzeugt** → nie genutzt.
- Delta = Ask (Käufer-Aggressor) − Bid (Verkäufer-Aggressor) je Minute; CVD = Summe ab Sessionbeginn.
- Kennzeichnung: **„Minutenschluss-Näherung“**. A, B, D wo berechenbar; **C immer „nicht auswertbar“**; keine Intraminute-Reaktion.
- Kein Vorlauf vor Sessionbeginn: A (Lookback 100) erst ab der 100. Sessionkerze auswertbar (London ab 09:39, NY ab 11:09 Ortszeit); davor
  „nicht auswertbar“. Keine Globex-Tageslevel (keine vollständige Globex-Historie).
- Ausgeschlossen: NY 20.02. und 19.03. (unvollständig, nicht in den 448). Datenlücken für Startfenster: NY 20.02., 19.03., 19./20./23./24.11.
  Fehlende Aufnahmen sind **keine Nulltage**: Fenster, die eine Lücke enthalten, sind „nicht abgedeckt“.

### Spur T – echte Ticks

- Nur geordnete, ungruppierte Live-Rohtrades (Scale 1) mit Aggressor, Kontrakt, Reihenfolge und Lückenprüfung (`TickSessionInventory`:
  Empfang − Marktzeit ≤ 30 s, Abschnitte an Lücken > 60 s).
- Bestand (geprüft 2026-12-07): **London 03.12.** (`20261202-225508`, Abschnitt 02:23:57–11:10:17 UTC, 660.620 Trades, lückenlos über die Session)
  = einzige vollständige Session. **04.12.** (`20261204-031839`): Rohstrom 03:27–05:20 UTC, endet vor London 08:00 → keine Session.
  **NY 27.11.**: Fragment 14:44:29–14:55:02 UTC (10,5 min) → nur Einzelreaktionen, keine Konten. Übrige Aufnahmen: gruppiert/nicht live → ausgeschlossen.
- Ketten: 1m Scale 4, 5m Scale 6, 4RxV Periode 4 mit London Scale 2 / NY Scale 4. 4RxV-Bars nur nach eingeschwungener Kette
  (`RangeXvBarBuilder.Settled`) aus dem gesamten Vorlauf; ohne eingeschwungene Kette ist C „nicht auswertbar“.
- T wird **nie** mit H gepoolt. T-Fragmente erzeugen keine 21-Tage-Konten.
- Gegenprobe: derselbe Abschnitt läuft zusätzlich als Minutenschluss (H-Regeln auf den aus echten Trades gebauten Minuten) → Signale, die
  erscheinen, verschwinden oder sich verschieben, werden gelistet.

Jede Bestätigung je Reaktion: **erfüllt / nicht erfüllt / nicht auswertbar**. Ein fehlendes C macht aus „2 von 4“ nie „2 von 3“: H-Varianten
heißen „2 bzw. 3 von A/B/D“, T-Varianten „2/3/4 von A/B/C/D“.

## 3. Zonen (nur damals Bekanntes)

| Typ | Quelle | Breite | Verfügbar ab |
|---|---|---|---|
| Vor-London / Vor-NY POC, VAH, VAL | Volumenprofil (Footprint) der letzten **abgeschlossenen** London- bzw. NY-Session vor Sessionbeginn, Raster 1m Scale 4 (1,00) | Rasterzeile (4 Ticks) | Sessionbeginn |
| Vor-London / Vor-NY Hoch, Tief | Extrem derselben abgeschlossenen Session | ± 2 Ticks | Sessionbeginn |
| HVN | HVN-Nachbau (privat, ungeprüft gegen ATAS; 30-min-Profile, Workspace-Einstellungen 70/80/5/3) – **nur abgeschlossene Profile** | Zone des Nachbaus | Schluss der Kerze, an der das Profil abgeschlossen ist |
| Session-VWAP | Σp·v/Σv ab Sessionbeginn aus dem Footprint | Wert der Vorkerze ± 2 Ticks | ab Kerze 2 (dynamisch) |
| Opening Range Hoch/Tief | erste 15 Sessionminuten | ± 2 Ticks | Schluss der 15. Kerze |
| Swing-Hoch/-Tief | 2/2-Swing der Session, bestätigt am Schluss der 2. rechten Kerze | ± 2 Ticks | Bestätigungskerze |

Je Level gespeichert: Typ, Quelle, Raster, Unter-/Oberkante, Ursprung, erste Verfügbarkeit, Gültigkeit (bis Sessionende). Kein nachträgliches
Endprofil; ohne Footprint der Vorsession kein Vorprofil.

**Berührung (am 1m-Schluss):** Long, wenn Tief(i) ≤ Oberkante und Schluss(i−1) > Oberkante (Annäherung von oben); Short gespiegelt.
Zone muss vor Öffnung von i verfügbar sein. Gleichzeitig berührte, überlappende Zonen (Abstand ≤ 2 Ticks) bilden **einen** Kandidaten je Richtung
(Band = Vereinigung). Ist für diese Richtung bereits eine aktive Reaktion mit überlappendem Band offen, entsteht keine neue.
**Wiederfreigabe:** Nach einer Reaktion ist die Zone für diese Richtung gesperrt, bis eine Kerze ≥ 8 Ticks jenseits der Annäherungsseite schließt.

## 4. Bestätigungen (Formeln)

Verknüpfungsbereich der Reaktion = Band ± 8 Ticks. Nur Ereignisse ab der Berührungskerze, gleiche Richtung, Preis im Verknüpfungsbereich.

- **A Heavy Absorption** (Nachbau, privates Modul, Workspace: Lookback 100 inkl. laufender Kerze, Mittelwert + 2σ aller Bid/Ask-Stufen, nur Docht,
  1m Scale 4). Long: Verkäufer-Volumen (Bid) ≥ Schwelle in einer Stufe **unter** min(Open, Close) (unterer Docht); Short: Käufer-Volumen (Ask) über
  max(Open, Close). Zuordnung nach tatsächlicher Seite und Position, nicht nach Markerfarbe. Gespeichert: Schwelle, Seite, Stufe, Volumen.
  Lebensdauer: bis Fensterende; widerrufen, wenn eine spätere Kerze ≥ 8 Ticks jenseits der Markerstufe schließt.
  Ohne privates Modul oder vor 100 Kerzen Vorgeschichte: „nicht auswertbar“.
- **B Delta-/CVD-Divergenz** (eine Stimme). Long: Referenz = letztes bestätigtes Swing-Tief (2/2) mit Swingkerze s, i−30 ≤ s ≤ i−3,
  Bestätigung ≤ i−1. Tief(i) liegt 1–24 Ticks unter dem Referenztief **und** (Delta(i) > Delta(s) **oder** CVD(i) > CVD(s)). Kein vorweggenommener
  Pivot (i muss kein Swing werden). Widerruf: Schluss ≥ 8 Ticks unter Tief(i).
- **C 4RxV-Gegenreaktion** (nur Spur T). Long: nach bekannter Berührung die letzte **abgeschlossene** fallende 4RxV-Kerze (Schluss < Open),
  abgeschlossen nach der Berührung und vor dem Trigger-Trade; Trigger = erster Rohtrade mit Preis > deren Hoch, während das laufende Delta der
  offenen 4RxV-Kerze > 0 ist. Die Gegenkerze muss vor dem Trigger-Trade abgeschlossen sein (abschließendes Ereignis < Trigger-Index) und den
  Verknüpfungsbereich berühren. Geloggt: Preis, Scale, Rohtrade-Index/Zeit, Preiszeile. Kein rückwirkender Trigger. Widerruf: Schluss ≥ 8 Ticks
  unter dem Tief der Gegenkerze.
- **D Aggressoren ohne Fortschritt.** Long: Schubkerze b ∈ {i−1, i}: Bid(b) ≥ Mittelwert + 2σ der Bid-Volumina der 30 vorherigen Sessionkerzen
  (mindestens 20 mit Footprint; nur frühere Kerzen, keine Tagesperzentile); Fortschritt = max(0, min Tief(b−3…b−1) − Tief(b)) ≤ 8 Ticks;
  Rückeroberung: Schluss(i) ≥ Mitte(b). Ereignis-ID = Schubkerze. Short gespiegelt (Ask).

**Unabhängigkeit:** Jede Art zählt höchstens einmal je Reaktion (wiederholte Marker, Nachbarzonen, Delta+CVD, zwei Charts → 1).
A und D zählen nur dann als zwei Stimmen, wenn es ein A-Ereignis und ein D-Ereignis aus **verschiedenen** Kerzen gibt; stammen alle aus derselben
Schubkerze → eine Stimme. Rohflags, Ereignis-IDs und Grund werden gespeichert; gezählt wird, wie oft die Regel einen Einstieg verhindert.

## 5. Gedächtnis (Zustandsautomat je Reaktion)

POI berührt → beobachtet → 1./2./3. Bestätigung → eingestiegen / abgelaufen / ungültig / durch Kontoregel blockiert.

- Beobachtung: ohne erste Bestätigung innerhalb von 10 Kerzen nach der Berührung → abgelaufen.
- Die erste gültige Bestätigung startet ein festes **5-Minuten-Fenster** (nicht verlängerbar). Danach → abgelaufen.
- Ungültig: Schluss ≥ 8 Ticks jenseits des Bands (Zonenbruch), Gegensignal (A/B/D der Gegenrichtung im Verknüpfungsbereich), Datenlücke
  (fehlende Minute oder fehlender Footprint), Sessionende/Close-Out.
- Reihenfolge am selben Kerzenschluss: Datenlücke → Berührung → Zonenbruch → Bestätigungen A, B, D → Widerrufe → Gegensignal → Entscheidung →
  Fensterablauf (eine Bestätigung genau am Fensterende zählt noch). Erst der vollständige Zustand, dann die Entscheidung. Keine günstige
  Reihenfolge erfinden. In Spur T wird C intrabar beim Trigger-Trade verarbeitet (vor dem Schluss derselben Minute).
- H kennt nur geschlossene Kerzen: ein Marker kann nach dem Schluss nicht mehr verschwinden. Offene, wieder verschwindende Marker gibt es nur
  intrabar – sie werden in V1 nicht genutzt (A, B, D auch in T am 1m-Schluss).
- Ein Widerruf nach dem Einstieg löscht keinen Fill.
- Jede Variante steigt **einmal** an ihrer ersten Schwelle ein. H3/T3 ist ein eigener, späterer Einstieg (nie rückwirkend zum H2-Kurs).
  Kein Wiedereinstieg ohne neue Berührung.
- Kontrollbeispiel: 09:31 A, 09:32 B, 09:33 A erneut, 09:34 C → H2 nach B; T3 wartet auf C; verschwindet A vor B, kein A+B; B aus anderer Zone
  zählt nie; in H bleibt C unbekannt (Test `ConfluenceScalperTests`).

## 6. Ausführung und Kosten

- **H:** Entscheidung am Minutenschluss, Fill am Open der nächsten Minute ± Slippage. **T:** nächster tatsächlicher Rohtrade nach dem Trigger ± Slippage.
  Kein Fill an einem vergangenen Extrem, keine Queue-Aussage.
- Gebühr **0,50 USD je Seite und MNQ** (Lucid 11508978); Slippage 1 Tick je Market-Fill (Einstieg, Stop, Marktausstieg) im Hauptfall, Stress 2 und 3.
  Limit-Ziel ohne Slippage, keine künstliche Überschreitung. Einstiegstick nur einmal belastet. Brutto, Gebühren, Slippage, Netto getrennt.
- Zielregel Hauptfall **Berührung** (Hoch ≥ Ziel); Gegenprobe **Durchhandeln** (Hoch ≥ Ziel + 1 Tick).
- 1m-Mehrdeutigkeit (Stop und Ziel in derselben Minute): Hauptfall **Stop zuerst**; obere Schranke Ziel zuerst. Ist ein Ergebnis nur durch die
  Reihenfolge positiv → „mit diesen Daten unentschieden“. Gaps über den Stop → Open ∓ Slippage. Close-Out 5 min vor Sessionende → Marktausstieg.
- Ticks 0,25 Punkte (Instrumentprofil MNQ; CME-Seite am 07.12. nicht erreichbar, Wert aus `config`): 40/50/60 Ticks = 10/12,5/15 Punkte.
  Ein voller Ausstieg, keine Teilausstiege, kein Trailing.

| Exit | Stop | Ziel |
|---|---|---|
| E1 | Fill ∓ 40 Ticks | Fill ± 40 Ticks |
| **E2 (Hauptfall)** | Fill ∓ 40 Ticks | Fill ± 50 Ticks |
| E3 | Fill ∓ 40 Ticks | Fill ± 60 Ticks |
| E4 | 1 Tick jenseits des bei Signal bekannten Reaktionsextrems (Berührung … Signal) | Fill ± 50 Ticks; kein Einstieg, wenn der Stop auf der falschen Seite liegt |
| E5 | wie E4 | Fill ± 2 × (Fill − Stop), auf Tick gerundet |

**Zwei Sichten je Signal:** (1) offene Position bis Ausstieg: MFE, MAE (ohne Preise nach dem Ausstieg), Haltedauer, offener/realisierter Verlust;
(2) Gegenprobe bis 10 Minuten nach dem Fill (oder Sessionende): erster Treffer von +20/+40/+50/+60/+80 gegen −40 Ticks zu 1/3/5/10 Minuten.
Kategorien: Ziel zuerst, Stop zuerst, mehrdeutig (gleiche Minute), keiner, Daten fehlen. Werte nach dem echten Ausstieg = „hypothetisch“.

## 7. Konten

- Prüfprofil LucidFlex 50K ([LUCIDFLEX_50K_RULES.md](LUCIDFLEX_50K_RULES.md), Artikel 12945790/12945805/12945815/16226050/12945796 heute erneut
  gelesen): Ziel 3.000, Consistency 40 % nur Evaluation (erforderlich = max(3.000; bester Tag / 0,40)), DLL 1.200 (vom Nutzer aktiviert; Betrag nicht
  in der Doku) = Tagespause, MLL 2.000 EOD (Lock 50.100) = Kontoverlust, max. 40 Micros. Ein Tagesgewinn über 1.200 ist kein Verlust.
  Offener Verlust Hauptmodus „offen (sicher)“; unklare offene Verluste getrennt.
- Feste Szenarien **10 / 15 / 20 / 25 / 30 MNQ** (Vorauswahl 10), dazu 1 MNQ (Qualität) und 3 MNQ (Bezug zu alten Berichten). Je Konto neu
  gerechnet, nie multipliziert.
- **Vor jedem Einstieg:** Kontrakte × (geplantes Stop-Risiko in Punkten × 2 + 2 × Gebühr + 2 × Slippage + Stresspuffer 2 Ticks) ≥ verfügbarer Abstand
  zu DLL bzw. MLL → blockiert („nicht genug Puffer“), Trade wird nie verkleinert. Tatsächliche Überschreitungen (Gap) getrennt gezählt.
- **Funded:** nicht ausgewertet. Die aggressive Größe darf nicht übertragen werden; ein eigenes defensives Funded-Profil würde eine zweite
  Größenfrage eröffnen. Bericht = **nur Evaluation** (bestanden / verloren / offen); erste Auszahlung und Verluste nach Bestehen: nicht ausgewertet.
- Kein pauschales 2-Trade-Limit. Nebenanalyse nur für E2 bei 10 MNQ: Gewinnstopp (≥ 2 geschlossene Trades **und** Tagesnetto ≥ +2R) gegen ohne.
  **R = 22 USD je MNQ** = 40 Ticks × 0,50 + 2 × 0,50 Gebühr + 2 × 1 Tick Slippage → 220 USD bei 10 MNQ, Schwelle +440 USD realisiert.

## 8. Auswertung

- Startlisten je Horizont 3/7/14/21/30/45/60 **vor** der Simulation: Tag 1 = Start, Tag H = Start + (H − 1) Kalendertage; nur vollständig
  abgedeckte Fenster ohne Datenlücke; signalfreie Tage zählen als Zeit; gleicher Nenner für alle Größen. Hauptvergleich 21 Tage; 21 gegen 30 auf
  identischen 30-Tage-Starts.
- Je Größe bestanden / verloren / offen; paarweise Übergänge gegen 10 MNQ je Start; Tagespausen (DLL), Kontoverluste, Restpuffer, Blockaden.
  Nach einem Verlust endet das Konto (kein fiktiver Neukauf, kein Netto-Cashflow ohne Kaufpreis).
- Statistik: Trades, unabhängige Reaktionen und Tage, Trefferquote, Netto je Trade, PF, DD, Verlustserie, Zeit im Markt, Gebühren, Stopweiten,
  Anteil nicht auswertbar, London/NY, Long/Short, Monate, ohne die 5 besten Tage, Doppelerkennungen, Wirkung der dritten Bestätigung, Kostenstress,
  Kippen durch mehrdeutige Kerzen.
- Robustheit: Block-Bootstrap ganzer zusammenhängender Börsentage (London+NY gemeinsam, 5 Tage je Block, feste Seeds), Kontoregeln je Pfad neu;
  eine nicht überlappende Startfolge als Kontrolle. EV-Test je Variante × Exit (1 MNQ, 1 Tick): Block-Bootstrap des Tagesnettos gegen 0, Holm über
  alle 10 Kombinationen (H2/H3 × E1–E5). Keine Live-Wahrscheinlichkeiten.
- **Hauptvergleich vorab:** H2 · E2 · 10 MNQ · Tag 21. **Entscheidungsregel:** kein Sieger wegen des schnellsten Bestehens. Zuerst Einstiegsqualität bei
  1 MNQ nach Kosten (Netto je Trade > 0 bei 1 **und** 2 Ticks, Holm-p < 0,05); erst danach Größen als Abwägung Tempo gegen Verluste.
  Keine Parametersuche nach dem Lauf.
- Referenz: NY POC V1 = 142 Trades / +3.849,50 bei 0,50 USD/Seite (alt +3.880,74 bei 0,39). Abweichung → Ursache suchen, nicht hin optimieren.

## 9. Versionen und Fehlerfixes

| Version | Datum | Änderung | Betroffene Läufe |
|---|---|---|---|
| 1.0.0 | 2026-12-07 | eingefroren vor dem ersten PnL-Lauf | `cs1-20261207-051450` (nur intern, ersetzt) |
| 1.0.1 | 2026-12-07 | **Fehlerfix Spur T:** C wurde bei jedem weiteren auslösenden Rohtrade neu erzeugt, wenn die Gegenkerze nicht zur Reaktion passte oder nach Fensterende kam (85.923 C-Ereignisse in einer Session). Jetzt wird je Reaktion und Gegenkerze höchstens einmal geprüft. Zählzeile T wird regulär berechnet. Konto-Kennzahl „offen, festgefahren" ergänzt (letzte Entscheidung im Fenster = Konto-Veto; reine Zusatzspalte, ändert keinen Status). Keine Regel, kein Parameter, keine Schwelle geändert. | alle Läufe neu gerechnet |

Spur H ist vom Fix nicht betroffen (C ist dort nie auswertbar); die H-Ergebnisse müssen identisch bleiben – das wird beim Neulauf geprüft.

