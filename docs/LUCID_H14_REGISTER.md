# Forschungsregister H14 – neues Marktverhalten für LucidFlex 50K in 14 Kalendertagen

Eingefroren am 2026-12-10, **vor dem ersten Lauf**. Konfiguration: [`config/propfirms/lucid-h14.json`](../config/propfirms/lucid-h14.json).
Nur Simulation – keine Broker-Verbindung, keine Orders, keine Käufe. Ergebnisse auf bekannten Daten sind keine künftige Passrate.

## Frage

„Gibt es ein vor dem Einstieg erkennbares Marktverhalten, das auf zusätzlichen, unterschiedlichen Tagen nach Kosten positive Gelegenheiten liefert?“
Primäre Kennzahl: zusätzliche bestandene Flex-Konten **bis Tag 14** auf denselben beobachtbaren Starts gegenüber A/R0 (V1, 3 MNQ) **und** B/R0 (V1 + OIP-P, 3 MNQ).

## Bereits getestet (nicht wiederholen)

NY POC V1 (Reaktion am Vortages-POC), OIP-P/OIP-D (Eröffnungsimpuls-Pullback), Strategiesuche V2 (Fehlausbruch, **gewöhnlicher Ausbruch mit Rücktest**, Trend-Pullback – alle verworfen),
Confluence-Scalper, POI-Pullback/-Momentum, Smart POI, 1m-Orderflow-Varianten (Absorption/Delta-Filter am POI), Tagessteuerung V3 (D0–D5).
Neu sind hier: Preisfortschritt **je Delta** (H1), **Volumenakzeptanz** außerhalb der Vortages-Value-Area (H2), **Kompression** als Bedingung vor dem Rücktest (H3),
**gescheitertes Gegendelta** im Trend (H4). Der gewöhnliche Ausbruch mit Rücktest aus V2 dient bei H3 nur als Kontrolle.

## Daten und Auflösung

448 Session-Tage (London 08–11 Europe/London, New York 09:30–12 America/New_York), 1m-Kerzen + 1m-Footprint (Bid/Ask je Preis, **Minutensumme**, keine Tickreihenfolge).
Alle Tage sind bekannte Forschungshistorie – **kein Holdout**. Keine synthetischen Ticks, keine 4RxV-Einstiege. Merkmale, die eine Tickreihenfolge innerhalb der Minute
bräuchten, sind „nicht auswertbar“. Fehlt der Footprint einer benötigten Minute: kein Signal („Footprint fehlt“), nichts wird ergänzt.

## Gemeinsame Regeln (alle Konfigurationen)

- Entscheidung am **Schluss** der Signalkerze t mit Kerzen ≤ t; frühester Fill = Open der Kerze t+1 ± Slippage (bestehender `OrderflowV2Simulator`).
- Einstiege nur ab der 16. Sessionkerze (Index ≥ 15) und mit Entscheidung ≤ Close-Out − 20 min. R zwischen 1 und 25 Punkten, sonst übersprungen (protokolliert).
- **Fester Ausstieg für alle:** Ziel 2R, Stop strukturell (je Idee), Zeitausstieg nach 30 Minuten, spätestens Close-Out (`R2T30`). Stop und Ziel in derselben Minute: Stop zuerst.
- Je Konfiguration eine Position (nächstes Signal erst nach dem Ausstieg), höchstens 3 Einstiege je Session.
- Gebühr 0,50 USD je Seite (aus `lucid-eval30.json`), Slippage 1 / 2 Ticks, **3 Ticks Stress**. Größe in Stufe A: 1 MNQ.
- δ (Delta je Minute) = Ask-Volumen − Bid-Volumen der Minute (Footprint). Einheit Kontrakte.
- **Normalisierung nur mit Vergangenem:** „Vorpool“ = die letzten 20 Sessions mit demselben Schlüssel (London/NY) an **früheren** Tagen; < 10 Sessions → kein Signal (Anlauf).
  Perzentile werden je Session einmal aus dem Vorpool berechnet.

## Ideen (je Basis a, Alternative b, Preis-/Zeit-Kontrolle c)

### H1 – Preisfortschritt je Delta („Leichtigkeit“)
Messung: D5 = Σδ(t−4..t), P5 = Close(t) − Close(t−5) [Punkte], Effizienz e = |P5| / max(|D5|, 1) [Punkte je Kontrakt].
Warum nach Kosten: Bewegt wenig aggressives Volumen den Preis ungewöhnlich weit, ist das Buch dünn – Fortsetzung wird billig. Bekannt am Schluss von t.
- **H1a:** sign(P5) = sign(D5) ≠ 0, |D5| ≥ P60(|D5|), |P5| ≥ P60(|P5|), e ≥ P80(e | |D5| ≥ P60) – Einstieg in Richtung P5. Stop: Extrem der Kerzen t−4..t ± 1 Tick.
- **H1b (Alternative, Beständigkeit):** dieselbe Regel über 10 Kerzen (D10, P10, Perzentile der 10er-Werte); Stop wie a.
- **H1c (Kontrolle Preis + Zeit):** |P5| ≥ P80(|P5|), ohne Delta. Stop wie a.
Widerlegt, wenn H1 (gewählte Variante) nach Kosten nicht besser je Trade ist als H1c oder Netto ≤ 0.

### H2 – Akzeptanz außerhalb der Vortages-Value-Area
Messung: Value-Area (70 % um den POC) der **vorherigen Session desselben Schlüssels** am unmittelbar vorherigen Börsentag aus Footprint-Volumen; sonst kein Level.
t0 = erste Schlusskerze jenseits VAH (bzw. VAL). Akzeptanzanteil A = Volumen jenseits der Grenze seit t0 / Gesamtvolumen seit t0 [Anteil].
Warum: Baut sich jenseits alter Value echtes Volumen auf, wurde der neue Preis angenommen (nicht nur angesprungen) – Fortsetzung statt Rückkehr. Bekannt am Schluss von t.
- **H2a:** t ∈ [t0+10, t0+45], Close(t) jenseits der Grenze, A ≥ 0,60 → Einstieg in Ausbruchsrichtung. Stop: Grenze ∓ 2 Ticks (zurück in Value = These falsch).
- **H2b (Alternative):** statt A: der sich entwickelnde POC seit t0 liegt jenseits der Grenze.
- **H2c (Kontrolle Zeit):** Close(t0+10) noch jenseits der Grenze, ohne Volumenbedingung.
Je Seite und Session höchstens ein Signal.

### H3 – Kompression, dann erster gehaltener Rücktest
Messung: R15(t) = max High − min Low der Kerzen t−14..t [Punkte]; kompakt, wenn R15 ≤ 0,6 × Median R15 des Vorpools an **ähnlicher Sessionzeit** (Index ±10).
Box = Hoch/Tief des letzten kompakten 15er-Abschnitts. Ausbruch: Schluss > Box-Hoch + 1 Tick (bzw. < Box-Tief − 1 Tick) höchstens 20 Kerzen nach dem letzten kompakten Zeitpunkt.
Rücktest: innerhalb von 10 Kerzen eine Kerze mit Low ≤ Box-Hoch + 2 Ticks und Schluss > Box-Hoch (gehalten) → Einstieg. Stop: min(Low Rücktest, Box-Hoch) − 1 Tick.
Warum: Nach Energieaufbau (enge Range) setzt sich ein gehaltener Ausbruch weiter fort als ein gewöhnlicher. Bekannt am Schluss der Rücktestkerze.
- **H3a:** wie beschrieben (nur Preis).
- **H3b (Alternative):** zusätzlich δ der Rücktestkerze ≥ 0 (Long) bzw. ≤ 0 (Short).
- **H3c (Kontrolle = gewöhnlicher Ausbruch zur selben Zeit):** Box = beliebige letzte 15 Kerzen (ohne Kompression), sonst identisch.

### H4 – Gescheiterter Gegenimpuls
Messung: Trend P30 = Close(t) − Close(t−30), |P30| ≥ P60(|P30|). Gegenkerze c: δ(c) gegen den Trend mit |δ(c)| ≥ P85(|δ|), Gegenbewegung (Open − Close gegen Trend) ≤ 25 % der Kerzenrange.
Auslöser: innerhalb von 5 Kerzen schließt eine Kerze jenseits des Extrems von c in Trendrichtung → Einstieg. Stop: anderes Extrem von c ∓ 1 Tick.
Warum: Kräftige Gegenaggression ohne Preiswirkung wurde absorbiert; der Bruch zeigt, dass die Gegenseite gefangen ist. Bekannt am Schluss der Bruchkerze.
- **H4a:** wie beschrieben.
- **H4b (Alternative, 3 Kerzen):** Σδ über c−2..c ≥ P85 der 3er-Summen, Gegenbewegung der 3 Kerzen ≤ 25 % ihrer Range; Stop am Extrem der 3 Kerzen.
- **H4c (Kontrolle):** gleicher Trend, beliebige Gegenfarbenkerze, Bruch ihres Extrems, ohne Delta.

12 Konfigurationen insgesamt (4 × a/b/c). Alle werden berichtet, auch verworfene. Keine weitere Schwelle wird nach dem Lauf verändert.

## Zeitliche Trennung (rollierend, ohne Zukunft)

- Block 0 = 02.01.–31.03.2026: nur Entwicklung/Anlauf. Auswertungsblöcke = Kalendermonate April … November.
- Vor jedem Auswertungsblock k wird je Idee **nur aus Trades an Tagen vor Blockbeginn** (1 MNQ, 1 Tick) gewählt: Variante a oder b mit höherem Netto je Trade;
  die Idee ist im Block aktiv, wenn die gewählte Variante ≥ 30 Vor-Trades, Netto > 0, PF ≥ 1,10 hat und je Trade besser ist als ihre Kontrolle c. Sonst Block inaktiv.
- Der so entstehende **Walk-Forward-Strom** je Idee ist die einzige Form, die in Konten geht. Kontofenster beginnen frühestens am 01.04.2026;
  A/R0 und B/R0 werden auf genau denselben Starts gerechnet (V1/OIP wurden auf allen Daten entworfen – ihr Vorteil ist in-sample).

## Stufe A → B (vorab)

Ein Ideen-Strom geht in die Kontosimulation, wenn er in den Auswertungsblöcken bei **1 und 2 Ticks**: Netto > 0, PF ≥ 1,10, ≥ 40 Trades, Trades an ≥ 15 verschiedenen Tagen,
Netto ohne die 3 besten Tage > 0 und Netto je Trade über der Kontrolle (gleiche Blöcke). Zusätzlich berichtet: profitable Tage, an denen V1 nichts verdient.
Erfüllt keine Idee die Hürde, wird die Idee mit dem höchsten Netto (1 Tick) **nur zur Einordnung** als „nicht qualifiziert“ durch die Konten gerechnet; sie kann nicht Kandidat werden.

## Stufe B/C – Konten

LucidFlex 50K (Profil `lucidflex-50k.json`, DLL 1.200 = persönliche Grenze), Hauptmodus offener Verlust „sicher“, Spanne realisiert/maximal wie Eval30.
Modelle: A/R0, B/R0, N/R0 (Idee allein, 3 MNQ), V1+N/R0 (ein Konto, gleiche Prioritätsregeln wie B/R0: V1 bei gleicher Minute zuerst, Ergänzung nur vor dem V1-Einstieg).
Danach für das beste N-Modell genau zwei Größenmodelle: **S1 = Risikobudget 300 USD/Trade** (strikter Puffer, Größe am Signalkurs, max. 30), **S2 = 5 MNQ fest**.
Horizonte 7/14/21/30 Kalendertage (eigene Startliste je Horizont, nur vollständig beobachtbare Fenster, Datenlücken wie Eval30). Slippage 1/2/3.
„Beste neue Idee“ = N-Modell mit den meisten 14-Tage-Pässen bei 1 Tick (Gleichstand: weniger verloren + blockiert).
Funded: neues Konto ab dem nächsten Börsentag, 60 Kalendertage Beobachtung (wie Eval30).

## Auswahlregel (engere Liste)

Kandidat nur, wenn bei **1 und 2 Ticks** gilt: mehr 14-Tage-Pässe als A/R0 **und** B/R0 auf identischen Starts, nicht mehr verlorene und nicht mehr blockierte Konten als jede Referenz,
und die zusätzlichen Pässe gegenüber B/R0 entscheiden sich an **≥ 3 verschiedenen Markttagen**, keiner davon mit mehr als 50 % der zusätzlichen Pässe
(entscheidender Tag = Tag mit dem höchsten Tagesnetto im bestandenen Fenster). Sonst: **kein Kandidat – Stopp**.
