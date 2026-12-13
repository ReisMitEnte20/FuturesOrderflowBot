# Research-Lücken – was wurde nie geprüft?

Stand 13.12.2026. Maschinenlesbar: [`research/alpha/inventory/gaps.json`](../../research/alpha/inventory/gaps.json) (ID-Listen je Frage),
Bestand: [RESEARCH_INVENTORY.md](RESEARCH_INVENTORY.md) mit 120 Einträgen. Grundlage sind nur `docs/*.md` und `config/*`.
Alle Aussagen beziehen sich auf die 448 bekannten Research-Sessions (London 228, NY 220, 02.01.–24.11.2026, 1m-Kerzen + 1m-Footprint).
Die Sessions sind kein Holdout.

## Welche Parameter wurden nie variiert?
- 30 Einträge mit eingefrorenen Signalparametern, darunter beide Referenzen (`ny-poc-reaction-v1`, `b-r0`).
- **V1:** Berührungstoleranz ±1 Tick, Setup-Fenster (3/30 Kerzen Annäherung, 2 Rückeroberung, 5 Trigger, 10 Rücktest), Profilfenster
  09:30–12:00 ET des Vortags, Gleichstand „tieferer Preis“, Raster 0,25. Variiert wurden nur Ausstieg, Größe, Tagesregeln und Kontoregeln.
- **OIP-P:** 15-min-Range, 10-Kerzen-Pullback, Bestätigung = nächste Kerze, ein Versuch je Session.
- **H1–H4, M1–M3, Scalper, Smart POI, PP1, Confluence, Rauschband (VM = 1):** nur a/b/c bzw. vorab festgelegte Varianten, keine Schwellen.
- Beschreibende Sensitivität gab es nur für V2 S2–S4 und den Router. Keine Nachbarvariante wurde dort positiv.

## Wo gab es nur einen Stop?
- 106 von 120 Einträgen haben genau eine Stopdefinition, meist strukturell am Ungültigkeitspunkt bzw. Kerzenextrem ± 1 Tick.
- Mehrere Stops nur bei: V1 (Struktur gegen ATR-Stop, ATR schlechter: +1.612 statt +3.881), Scalper-Management (Break-even, Struktur-
  und ATR-Trailing) und Confluence (40 Ticks fest gegen Struktur).
- **Nie getestet für V1/B/R0:** Stop als fester Tickabstand, Stop am POC ± k Ticks, Stop mit Volatilitätspuffer.

## Wo gab es nur ein Ziel?
- 71 Einträge mit genau einem Ziel (meist 2R, R2T30 oder 50 Ticks).
- V1 hat 2R als Primärziel. Daneben gibt es nur Exitanalysen: Trailing, T5–T30, 2R30, Gegenzone, X30-E1/E2.
- **Nie getestet für V1/B/R0:** feste Ziele 1R, 1,5R, 3R; Teilausstieg (z. B. 1R + Rest 3R); Ziel am nächsten Profil-Level (VAH/VAL des Vortags).

## Wo wurden Long und Short nur zusammen getestet?
- In allen 120 Einträgen. Jede Strategie handelt Long und Short spiegelbildlich auf einem Konto.
- Richtungssplits gibt es nur beschreibend. V1: Long 71 / +784, Short 71 / +3.097 (NY_POC_REACTION_V1.md).
- Eine Long-only- oder Short-only-Variante wurde nie als eigenes, vorab registriertes Regelwerk gerechnet.

## Wo hatten beide Richtungen immer dieselbe Größe?
- In allen 120 Einträgen. Größenmodelle (1–5 MNQ fest, R0–R4, F3/F5, R300–R600, 10–30 MNQ) gelten symmetrisch.
- Asymmetrische Größe (z. B. Short 3 MNQ, Long 1 MNQ) wurde in keinem Dokument geprüft.

## Was wurde nie getrennt nach Session ausgewertet?
- 80 Einträge ohne dokumentierte London/NY-Trennung, oder es wurde nur eine Session gehandelt.
- Betroffen sind vor allem B/R0 und alle Lucid-Kontoläufe (nur kombiniertes Konto), H14, AMT, Tagesmanagement, die Limit-Studie und
  die V2-Konfigurationen. V2 hat London/NY zwar gerechnet, das Dokument zeigt aber nur das gemeinsame Konto.
- **Nie gerechnet:** V1 bzw. B/R0 nur in New York als Konto, obwohl NY 83 / +3.165 und London 59 / +716 trägt.

## Was lief nur auf Minutenkerzen?
- 108 Einträge: Entscheidung am 1m-Schluss, Fill am nächsten Open, bei Stop und Ziel in derselben Kerze zählt der Stop.
- Die Reihenfolge innerhalb der Minute ist auf allen 448 Sessions generiert (ATAS CandlesAndGeneratedBestPrices). 4RxV ist dort nicht verfügbar.

## Was wurde auf echten Ticks getestet?
- 7 Einträge, alle auf **einer** Session (London 03.12.2026):
  - `fehlausbruch-delta-v1` (10 Trades, +149,20) und drei Filtervarianten;
  - `fehlausbruch-v1-ohne-orderflow` (11 Trades);
  - POI-Momentum mit 4RxV (3 Reaktionen);
  - Confluence T2/T3 (13 bzw. 2 Signale).
- Dazu kommt der PP1-Tick-Pfad (1 Baseline-Trade, 0 Hauptmodell-Signale).
- Die 500-Tick-Läufe (Momentum, DeltaFlow, Fade) laufen auf **generierten** Ticks und zählen nicht als Tick-Test.

## Was wurde wegen fehlender Daten verworfen oder gesperrt?
- **Fehlausbruch-Filter HVN/HA:** Für eine Auswahl fehlen ≥ 30 Trades. HVN braucht 2.530 1m-Kerzen Vorlauf.
- **B/R0-Vorwärtstest:** 0 neue Sessions, weil das NY-Vortagsprofil fehlt.
- **M1:** echtes Overnight-Inventar ist nicht messbar; London diente nur als Ersatz.
- **Ohne eigenen Lauf gesperrt:**
  - Vortageshoch/-tief und Globex-Tagesprofil (kein vollständiger Globex-Tag aufgezeichnet);
  - Naked POC (Lücken zwischen Sessions);
  - Supertrend (kein geprüfter Nachbau);
  - Gamma/GEX (keine point-in-time-Daten);
  - Intraday-Momentum erste → letzte halbe Stunde (Daten enden um 12:00);
  - Makro-Drift vor 10:00-Meldungen (nur ~40 Ereignisse);
  - 4RxV auf den 448 Sessions.

## Wo gab es 0 Trades wegen technischer Sperren?
- `amt-m1-london-inventory`: alle 58 Signale (214 in der Kontrolle) durch die R-Grenze von 25 Punkten verworfen.
- `or15-kombi`: 0 Trades. `b-r0-forward-test`: 0 Sessions.
- PP1-Hauptmodell: im Tick-Pfad 0 Signale. Im Minutenpfad sind 4.687 Brüche nicht auswertbar, weil Heavy Absorption 100 Kerzen derselben
  Session braucht und die ersten 100 Minuten jeder Session damit gesperrt sind.
- **Fast gesperrt:**
  - H1 in New York (R-Grenze);
  - Scalper S1 mit 26 Trades (die 30-%-Absorptionsschwelle kommt kaum vor);
  - Limit-Einstieg mit 0 Pässen;
  - Fehlausbruch NY: keine Rohstrom-Session vorhanden.

## Welche Filter haben nur die Tradezahl gesenkt?
26 Einträge. Typisches Muster: Das Netto steigt nur, weil weniger Trades einer negativen Basis gehandelt werden, oder die Erwartung je Trade sinkt.
- **OFV-5m-Filter (Delta, HVN, HA):** London-Netto höher, je Trade schlechter. OR15 + Delta/HA senkt das Netto.
- **PP1 Absorption + Delta:** −6,30 statt −2,40 je Trade. Die dritte Confluence-Bestätigung hat nichts gerettet.
- **Regime-Filter und Router:** V1 schrumpft auf 19 Trades / −46. ST1 macht aus dem Portfolio +1.619 → −43,70.
- **Delta-Bedingung bei M2:** schlechter als ohne Delta. Smart-POI-Bestätigungen „reduzieren die Verluste, erzeugen aber keine Kante“.
- **Tradezahl-Limits D1–D3/D8 und Pauschallimit 2:** kosten V1 Netto (bis −600,60).

## Welche Filter haben die Erwartung je Trade verbessert?
Acht Einträge. Keiner davon ist robust:
- POI **Momentum + Volumen:** −2,18 → +0,65 je Trade, bei +1 Tick −356. VWAP-Lage: −2,18 → −1,08.
- **H3-Kompression** filtert besser als die Kontrolle; beide bleiben negativ.
- **OIP-Delta:** PF 1,78 → 1,94, aber weniger Pässe.
- **D9 auf V1:** +159,68, DD −93, Holm 1.
- **Rauschband** schlägt die Kontrollen K1/K2, hängt aber an 3 Tagen.
- **S3 nur Retest-Zone:** +547 bei 1 Tick, −259 bei 2 Ticks.
- **Nachträglich gefunden (Hypothesen, nie vorab geprüft):**
  - V1 mit Momentum-Shift: +41,8 statt −1,2 USD je Trade;
  - V1 mit Stacked Imbalance: +45,4 statt +6,7;
  - Zonen mit ≥ 3 unabhängigen Quellen: S1 +3,46 statt −3,39.

## Was fiel durch die vorab festgelegten Stopgrenzen heraus?
- 34 Einträge mit der Regel „R zwischen 1 und 25 Punkten“ (Scalper, Smart POI, V2 S2–S4, H14, AMT).
- **Dokumentierte Verluste durch die Regel:**
  - M1 komplett;
  - H1 in NY praktisch komplett;
  - H2 viele Signale (Stop an der VA-Grenze zu weit);
  - Router 253 übersprungene Fälle.
- V1, OIP und B/R0 haben bewusst **keine** R-Grenze. Weite Stops wurden dort über Größe bzw. Konto-Veto behandelt.

## Unerforschte Bereiche (nach Bedeutung geordnet)

1. **Richtung getrennt (Long-only / Short-only, asymmetrische Größe).** V1 verdient fast alles auf der Short-Seite (+3.097 gegen +784).
   Das wurde nie als eigene Hypothese registriert. Auf neuen Daten wäre das der billigste Test mit der größten Wirkung. Wegen der
   nachträglichen Auswahl muss er vorab registriert werden.
2. **Session getrennt als Konto (NY-only B/R0).** London trägt bei V1 nur +716 aus 59 Trades. Kein Kontolauf prüft, ob London die Pässe
   verzögert oder Drawdown hinzufügt. Das ändert die Eval-Geschwindigkeit direkt.
3. **Ziel- und Stopfläche für V1/B/R0.** Getestet ist nur ein Punkt: Strukturstop und 2R. Nie gerechnet wurde ein Raster aus
   1R/1,5R/2R/3R × Stoppuffer 0/2/4 Ticks. Ø MFE von V1 ist 2,36 R; 1R erreichen 60 %, 2R 40 % der Trades. Die Fläche zeigt, ob 2R zufällig
   gut liegt oder ob V1 eine stabile Zone hat.
4. **Echte Tickdaten in Menge.** Alle Tick-Aussagen beruhen auf einer Session. Orderflow-Merkmale, die die Reihenfolge in der Minute brauchen,
   sind ungeprüft: 4RxV-Trigger, Absorption beim Bruch, Max/Min-Delta. Der Tick-Recorder wurde am 13.12. gebaut; für einen aussagekräftigen Paarvergleich nennt STRATEGY_RESEARCH_V2_RESULTS.md etwa 20 Sessions.
5. **Volle Globex-Tage / Overnight.** Ohne Vortageshoch/-tief, Settlement, Asien/Overnight-Inventar und den 16:00-Schluss bleiben ganze
   Mechanismusklassen gesperrt: Gap-Logik, Rauschband im Original, Intraday-Momentum zum Schluss, echtes Overnight-Inventar.
6. **Sizing nach Signalqualität statt nach Kontopuffer.** Alle Größenmodelle skalieren nach Stopweite oder Puffer. Nie geprüft wurde eine
   kleinere Größe für die schwachen Untergruppen (Long, London, Trade 2 des Tages) bei gleicher Größe für den Rest.
7. **Parameter-Robustheit der Referenz.** Die Nachbarschaft von V1 wurde nie gerechnet: Toleranz ±0/1/2 Ticks, Setup-Fenster ±1 Kerze,
   POC-Raster 1 Punkt statt 0,25. Ohne sie bleibt offen, ob V1 ein Plateau oder eine Spitze aus 1.628 Zellen ist.
8. **Nachträgliche Indikator-Hypothesen auf neuen Daten.** V1 mit Momentum-Shift oder Stacked Imbalance, Zonen mit ≥ 3 Quellen, V1 mit
   strukturellem Trailing. Alle stehen als „erst auf neuen Daten prüfen“ in SMART_ORDERFLOW_V2_RESULTS.md und wurden nie registriert.
9. **Fade/Mean-Reversion auf echten Daten.** Der Fade-Proof (+32.282,82 auf 5 Tagen, generierte Ticks) ist sehr wahrscheinlich ein Artefakt.
   Er wurde aber nie widerlegt; ein Kurzlauf auf 1m-Daten oder echten Ticks würde das klären.
10. **Weitere Instrumente.** Alles ist MNQ, nur die Engine-Referenz lief auf MES. Ein Kreuztest von V1 auf MES/NQ würde zeigen, ob der
    POC-Effekt instrumentspezifisch ist. Die Daten dafür sind teilweise lokal vorhanden (Sierra MES-Ticks bis 18.06.2026).
