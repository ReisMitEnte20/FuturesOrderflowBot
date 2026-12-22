# PULSE 24 – Vorregistrierung (Register PULSE24-R1)

> **Status:** eingefroren am 2026-12-21, **vor** jedem Backtest-Lauf (Commit dieses Dokuments ist der Zeitstempel).
> Änderungen nach dem ersten Lauf nur als datierter Nachtrag unten; die Regeln oben bleiben unverändert.
> Branch `feature/pulse24-multistrategy`, Worktree `A:\Projects\FOB-pulse24`. Research/Shadow, keine Orders.

## 1. Ziel und Rahmen

- Neue Strategie **„FOB · PULSE 24 · Adaptive Orderflow Scalper · DEMO“**: ein kausaler Signal-Kern für alle regulären
  MNQ-Handelszeiten (CME Globex, Börsenzeit America/Chicago). B/R0 (P0) bleibt Referenz, P1 bleibt Shadow. Beide werden nicht verändert.
- Strategie erzeugt nur Signale. Ausführung im Backtest ist eine konservative Simulation. Live gilt der Shadow-Modus ohne Orders.
- Negatives Ergebnis ist gültig. Keine Nachoptimierung nach dem ersten Lauf.

## 2. Datenbasis und Split (aus `PULSE24_DATA_AUDIT.md`)

| Pfad | Daten | Klasse | Verwendung |
|---|---|---|---|
| **H (Haupt, 24h)** | NQ 1m OHLCV 24h, Kaggle (tgtanalytics), 2022-12-27 … 2025-12-11, rückwärts additiv rolladjustiert | D | einzige 24h-Historie; nur Preis-/Volumenfamilien |
| T (Tick) | MNQZ6 03.12.2026, 3,57 Mio. echte Trades mit Aggressor (PARTIAL, letzte 25 min fehlen) | B | **nur Funktionsprüfung** des Kerns inkl. Orderflow-Familie, kein Beweis (1 Tag) |
| F (Forward) | MNQH7 ab 14.12.2026 (D:\FOB-Ticks, Live-Bridge) | A | **reserviert**, nicht für Forschung oder Parameterwahl |

Split von Pfad H nach **CME-Handelstag** (Beginn 17:00 CT des Vortags):

| Teil | Zeitraum | Zweck |
|---|---|---|
| DEV (Entwicklung) | 2023-01-03 … 2024-06-28 | Prüfung Kriterium 1, explorative Exit-/Management-Auswertung |
| VAL (Prüfung) | 2024-07-01 … 2025-03-31 | nur Familien, die DEV bestehen, unverändert |
| HO (Holdout) | 2025-04-01 … 2025-12-11 | **wird nur geöffnet, wenn mindestens eine Familie VAL besteht**, dann genau eine vorab bestimmte Konfiguration |

Hinweis Vorbelastung: Pfad H wurde in ALPHA IV (Charge 2/3, H4-O01) mit 60/40-Split für **andere** Hypothesen genutzt.
Er ist also nicht jungfräulich. Darum gelten strengere Schwellen (siehe 6).

## 3. Familien (Dublettenprüfung gegen `docs/alpha4/WHAT_WE_ALREADY_TRIED.md`, ALPHA IV Register)

Gemeinsame Größen (alle kausal, nur geschlossene 1m-Bars bis einschließlich t):
- `ATR15` = Mittel der True Range der letzten 15 Bars; `ATR60` analog über 60 Bars.
- `RelVol` = Volumen(t) / Median des Volumens derselben CT-Minute über die letzten 20 CME-Handelstage (mind. 10 vorhanden, sonst „Daten unzureichend“).
- Segment (CT): Globex-Eröffnung 17:00–18:00, Asien 18:00–02:00, London/EU 02:00–07:00, US-Premarket 07:00–08:30, NY-Open 08:30–09:30,
  Midday 09:30–13:00, Nachmittag 13:00–14:30, Close 14:30–15:00, Post-Close 15:00–16:00.
- Einstieg immer zum **Open des nächsten Bars** (Market, Slippage siehe 5).

| ID | Familie | Regel (feste Parameter, kein Raster) | Dublettenstatus | testbar auf |
|---|---|---|---|---|
| **S1** | Momentum Expansion | Schluss(t) > Hoch der Bars t−30…t−1 (Long) bzw. < Tief (Short); Range(t) ≥ 1,5·ATR15; Körper ≥ 0,6·Range(t); RelVol ≥ 2,0 | Domänen-Erweiterung der verworfenen Ausbruchsfamilie (OR15, NA, H3, Kerzen V2) – früher nur London 08–11 UTC/NY 09:30–12:00 ET getestet. Literatur L04 (MNQ-OHLCV-Momentum scheitert an Kosten) spricht dagegen | H |
| **S2** | Momentum Pullback | Nach einem S1-Ereignis (ohne Einstieg) innerhalb von 20 Bars: Low ≤ EMA20 (Long) ohne Schluss unter dem Open des Ereignisbars; Einstieg, sobald ein Bar über dem Hoch des Vorbars schließt. Ereignis verfällt nach 20 Bars oder nach Einstieg | Domänen-Erweiterung von OIP-P / Kerzen C (OIP-P auf Kaggle RTH nicht bestätigt, H4-O01) | H |
| **S3** | Absorption Reversal | Bar mit \|Delta\| ≥ 2,5·Median\|Delta\|(60), Fortschritt (Schluss−Open in Delta-Richtung) ≤ 0,1·ATR15, Hoch (bei Kaufdruck) bzw. Tief (bei Verkaufsdruck) am 60-Bar-Extrem (±1 Tick) → Gegenrichtung | Dublette auf Minuten-Footprint (Smart POI A, Scalper S1, V2-S2, Confluence: alle verworfen). Neu nur mit echten Aggressor-Ticks | **nicht testbar** (Klasse A/B: 1 Forschungstag). Nur Funktionsprüfung T, Shadow |
| **S4** | Liquidity Sweep über Session-Extreme | Level = Hoch/Tief des letzten abgeschlossenen Segments Asien, London/EU, NY-RTH (08:30–15:00) und des Vortages. Sweep: Hoch(t) ≥ Level + 2 Ticks und Schluss(t) < Level → Short (spiegelbildlich Long). Jedes Level nur einmal je Handelstag (verbrauchte Formation) | Domänen-Erweiterung der Fehlausbruch-Familie (#1, #3); Session-übergreifende Levels und Asien/Overnight wurden nie getestet | H |
| **S5** | Transient-Impact-Reversal in dünnen Stunden | Nur 17:00–08:30 CT (außerhalb RTH): Bewegung des Bars \|Schluss−Open\| ≥ 3·ATR60 und RelVol ≥ 3,0 → Gegenrichtung (Liquiditäts-Erholung, L08/L11/L14/L15) | Teilüberlappung mit H4-C03 (RTH, z-normiert, nur Long, verworfen). RTH ist hier ausgeschlossen, symmetrisch | H |
| **S6** | Directional-Change-Overshoot | Intrinsische Zeit auf 1m-Schlüssen (L26). θ(t) = 2·ATR60. Aufwärts-DC bestätigt, wenn Schluss ≥ letztes Tief + θ (Abwärts spiegelbildlich). Einstieg in Richtung des neuen Trends. Hypothese: mittlerer Overshoot ≈ θ | neu (nie getestet, keine Dublette) | H |

Zufallskontrolle **K0**: je CME-Tag dieselbe Zahl Einstiege wie die Familie, zufällige Minute innerhalb derselben Segmente, zufällige Richtung, gleiche Exits;
200 Seeds (fest 1…200). Bericht: Verteilung und 95-%-Quantil.

## 4. Exits

- **Primärer Exit (konfirmatorisch):** S1, S2, S4, S5: Stop 40 Ticks, Ziel 60 Ticks, max. Haltedauer 60 Minuten (Time-Exit Market).
  S6: Stop = Ziel = θ zum Signalzeitpunkt (in Ticks gerundet, mind. 8 Ticks), max. 60 Minuten.
- **Explorativ, nur DEV, auf denselben Einstiegen:** E1 20/30, E2 30/40, E3 40/60 (= primär), E4 40/80, E5 vol (Stop 1,5·ATR15, Ziel 2,25·ATR15, mind. 8 Ticks),
  E6 strukturell (Stop = Extrem des Signalbars ± 2 Ticks, Ziel 1,5 R). Kein kartesisches Produkt.
- **Management, nur DEV, auf E3:** M0 keines; M1/M2/M3 Break-even bei +20/+30/+40 Ticks (Stop auf Einstieg); M4 kostenbereinigter BE (+30 → Einstieg + 2 Ticks);
  M5 fester Trail 30 Ticks ab +30 (Ziel 120); M6 ATR-Trail 2·ATR15 ab +30 (Ziel 120); M7 strukturell (Tief/Hoch der letzten 3 Bars ab +30, Ziel 120);
  M8 stufenweise (ab +40 Stop +20, ab +60 Stop +40, Ziel 120).
  Ausgewertet wird u. a.: Wie viele spätere Gewinner killt BE +30? Wie viele Verlierer verhindert BE? Wie viel offener Gewinn wird zurückgegeben (MFE − realisiert)?
  Ist Trailing besser als das feste Ziel?

## 5. Ausführung, Kosten, Tageslogik

- 1 MNQ, max. 1 Position, kein Pyramidisieren/Nachkaufen/Martingale.
- **Max. 5 Einstiege je CME-Handelstag (alle Familien zusammen im Portfolio; je Familie einzeln im Familientest)**, Variante 3 (explorativ).
  Pause 15 Minuten nach einem Verlust. Tagesverlustgrenze 120 Ticks (= 3 Stops) → keine neuen Einstiege. Gleiche Familie und Richtung frühestens 10 Bars nach dem Ausstieg.
  Der Tageszähler ist persistent (überlebt Neustarts, Test).
- Kosten aus `config/strategies/pulse24.json` → `config/fees/*.json` und `config/instruments/mnq.example.json` (Tick 0,25 / 0,50 USD).
  Forschungs-Standard wie ALPHA: **0,50 USD je Seite** und **1 Tick Slippage je Market-Fill** (Einstieg, Stop, Time-Exit, Flat-Zwang); Limit-Ziel ohne Slippage,
  aber nur gefüllt, wenn der Preis das Ziel um **1 Tick durchhandelt** (konservativ). Stops nie rückwirkend. Gap über Stop → Fill zum Open minus Slippage.
- Mehrdeutige Minute (Stop und Ziel im selben Bar): **Stop zuerst**; Sensitivität „Ziel zuerst“ wird berichtet.
- Börsenzeiten aus `config/calendars/cme-equity-holidays.json` (Quellen dort): keine neuen Einstiege in den letzten 15 Minuten vor Handelsschluss
  (regulär 16:00 CT, verkürzte Tage laut Kalender), Flat-Zwang 5 Minuten vor Schluss, keine Einstiege an geschlossenen Tagen/in der Wartungspause.
- Warm-up: 60 Bars für Bar-Größen, 10 Handelstage für RelVol. Vorher keine Signale („Vorgeschichte fehlt“ sichtbar). Live: keine Signale aus Bars vor dem Scharfschalten.
- NQ-Preise werden als MNQ-Proxy verwendet (gleicher Index, gleiche Tickgröße). Einschränkung: MNQ ist dünner, die Slippage ist eher höher → Stress 2/3 Ticks.

## 6. Entscheidungsregeln (konfirmatorisch)

1. **DEV-Kriterium** je Familie (primärer Exit, 1 Tick, 0,50 USD/Seite): n ≥ 150, Netto > 0, PF ≥ 1,10, Netto je Trade ≥ 2,00 USD.
2. **VAL-Kriterium** (nur DEV-Besteher, unverändert): Netto > 0, PF ≥ 1,05, Tages-Block-Bootstrap (B = 5.000) einseitig p < 0,05, **Holm über 5 Familien**
   (S1, S2, S4, S5, S6; S3 nicht testbar), Netto über dem 95-%-Quantil von K0, Netto bei 2 Ticks > 0.
3. **HO:** nur wenn ≥ 1 Familie VAL besteht. Dann genau die Familie mit dem höchsten VAL-PF, unverändert, einmalig. Ergebnis wird berichtet, egal wie es ausfällt.
   Besteht keine Familie VAL, **bleibt HO versiegelt**.
4. Robustheit (für alles, was DEV besteht, sonst beschreibend auf DEV): Slippage 1/2/3 Ticks, Verzögerung +1 Bar, ohne 3/5/10 beste Tage,
   Tages-Block-Bootstrap, Monte Carlo mit Tagesstruktur, Look-ahead-Prüfung (Kausalitätstest: Signal bei t unabhängig von Bars > t).
5. Mehrfachtest-Zählung: 5 konfirmatorische Tests in PULSE24-R1. Exit-/Management-Auswertungen sind explorativ (6 + 9 Varianten) und
   werden nicht als Beleg gezählt. Vorbelastung des Projekts: N ≥ 18.530 Konfigurationen auf den 448 Sessions (anderer Datensatz).
6. Vergleich P0/P1: Auf Pfad H nicht rechenbar (P0 braucht das Footprint-Profil, OIP-P-Teil auf Kaggle nicht bestätigt, H4-O01).
   Berichtet werden die dokumentierten Referenzzahlen mit dem Hinweis „anderer Datensatz, nicht direkt vergleichbar“.

## 7. Nicht testbar in Tranche 1 (ehrlich)

- S3 und alle Merkmale mit Aggressor/Delta (CVD, Delta-Acceleration/Flip/Divergence, Imbalances, Aggression vs. Fortschritt, Price Impact je Trade,
  Trade Arrival Rate) auf historischer Breite: nur 1 Forschungs-Ticktag. Bid/Ask: in den Ticks generiert, also nicht nutzbar. L2: nicht vorhanden.
- Profil-Levels (POC/VAH/VAL/HVN/LVN) auf Pfad H: aus OHLC nicht seriös ableitbar (wäre erfunden) → nicht verwendet.

## Nachträge

- **2026-12-22, nach Lauf R1 (DEV):** Keine Regel geändert. Ergänzt wurden (1) eine Normalisierung der Ablehnungsgründe (Uhrzeit aus „Pause nach Verlust bis …“
  entfernt, nur Zählung; Trades bitgleich reproduziert) und (2) eine **explorative** Signal-Diagnose je CME-Segment ohne Tageslimit (`pulse24lab signals`, nur DEV).
  Diese Diagnose ist kein konfirmatorischer Test und öffnet VAL/HO nicht. Ergebnis R1: keine Familie besteht DEV → VAL und HO bleiben versiegelt.
