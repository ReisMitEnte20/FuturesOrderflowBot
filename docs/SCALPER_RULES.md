# MNQ Orderflow Scalper — Regeln (vor dem ersten Lauf festgelegt)

**Festgelegt:** 2026-12-06, **bevor** irgendein Scalper-Trade berechnet wurde. Keine Änderung nach Sicht der Ergebnisse; jede Änderung = neue
Version mit neuem Lauf. **NY POC REACTION V1 bleibt unverändert** (eigener Code, eigener Lauf, nur Vergleichsbasis).

**Daten:** die 448 bekannten Research-Sessions (London 08:00–11:00 UK, New York 09:30–12:00 ET, 02.01.–24.11.2026): 1m-OHLC und
Original-1m-Footprint (Bid/Ask je Rohpreis 0,25). Keine weiteren Daten, keine Tick-Reihenfolge, nichts erfunden. Fehlt der Footprint einer
Minute, sind Delta/VWAP/HA/HVN ab dort für diese Session „nicht belegt“ → keine Signale, die sie brauchen.

**Code:** `Application/Strategies/Research/ScalpDetector.cs` (Signale), `Backtesting/Ohlc/ScalpTradeSimulator.cs` (Ausführung/Management),
`DevDashboard/Services/Research/ScalperService.cs`, API `/api/backtest/scalp/*`. Nur Simulation – keine Orders, kein Paper.

Hinweis: Der im Auftrag genannte Ordner `MNQ-Scalper` (`CLAUDE_START.txt`, `README.md`, „mitgelieferte Scalping-Logik“) war auf dem Rechner
nicht auffindbar. Umgesetzt sind die sechs im Auftrag ausdrücklich genannten Varianten und ihre Kombination als eigenständiger Scalper.

## 1. Gemeinsame Begriffe (alles am 1m-Schluss bekannt)

Bezeichnungen für **Long**; Short spiegelbildlich (Hoch ↔ Tief, über ↔ unter, Bid ↔ Ask, Delta-Vorzeichen umgekehrt).

| Begriff | Festlegung |
|---|---|
| Delta | Ask − Bid der 1m-Kerze aus dem Footprint |
| CVD | Summe Delta ab Sessionbeginn inkl. Kerze |
| Volumen-Mittel | Mittel Volumen der 10 Kerzen davor (braucht 10 Vorgänger) |
| VWAP | Σ Preis·Volumen / Σ Volumen ab Sessionbeginn (Footprint), inkl. Kerze |
| ATR | Mittel der True Range der letzten 14 geschlossenen 1m-Kerzen der Session (braucht 14) |
| Richtungskerze | Schluss > Eröffnung und Schluss im oberen 30 % der Spanne |
| Raster | Footprint auf 1,0 Punkt gebündelt (wie ATAS 1m Scale 4) für Heavy Absorption und HVN |
| Heavy Absorption (HA) | eigener Nachbau `HeavyAbsorptionRule` (privates Modul; 100 Kerzen, Faktor 2,0, nur Docht; gegen ATAS 8/8 bestätigt). **Braucht 100 Kerzen mit Footprint in der Session** → London ab Minute 100, NY ab Minute 100. Long = Marker „Sell“ (großes Bid im unteren Docht) |
| HVN | eigener Nachbau `HvnProfileModel` (30-min-Profile, 70/80/5/3; gegen ATAS **nicht** geprüft). Zone handelbar ab dem Schluss, an dem sie erscheint, bis zur ersten Berührung |
| LVN | Regel aus POI_MOMENTUM_RULES (≤ 25 % Spitze, ≥ 2 Zeilen, ≥ 50 % ober- und unterhalb) auf dem Profil des **vorherigen NY-Fensters** (Raster 1,0), bekannt vor der Session |

## 2. Varianten (je eigenes Konto, Regeln fest)

**S1 Liquiditätssweep + Absorption + Delta-Umkehr** (`sweep`)
- Pool = tiefstes Tief der 20 Kerzen davor (braucht 20). Sweep: Tief der Kerze < Pool **und** Schluss > Pool.
- Absorption (Footprint, jede Kerze auswertbar): Bid-Volumen der untersten 3 Rohpreise (0,75 Pkt) der Kerze ≥ 30 % des Bid-Volumens der Kerze.
- Delta-Umkehr: Delta der Kerze > 0 und Delta der Vorkerze < 0.
- Stop: Tief der Kerze − 1 Tick.

**S2 Momentum-Ausbruch + Volumenanstieg** (`momentum`)
- Schluss > höchstes Hoch der 15 Kerzen davor (braucht 15); Volumen ≥ 1,5 × Volumen-Mittel; Delta > 0; Richtungskerze.
- Stop: Tief der Kerze − 1 Tick.

**S3 VWAP-Pullback in Trendrichtung** (`vwap`)
- Trend: VWAP jetzt > VWAP vor 10 Kerzen; ≥ 4 der 5 Kerzen davor schlossen über ihrem VWAP; letzte abgeschlossene 5m-Kerze schloss über VWAP.
- Pullback: Tief der Kerze ≤ VWAP vor der Kerze + 1 Tick; Schluss > VWAP; Richtungskerze; Delta > 0.
- Stop: Tief der Kerze − 1 Tick.

**S4 HVN-Rejection + Heavy Absorption** (`hvn-ha`)
- Aktive HVN-Zone (unberührt, bekannt). Vorkerze schloss über der Zone; Tief der Kerze ≤ Oberkante; Schluss > Oberkante.
- HA-Marker „Sell“ in dieser Kerze mit Preis in Zone ± 1 Punkt. Ohne HA-Auswertung (< 100 Kerzen) kein Signal.
- Stop: Tief der Kerze − 1 Tick.

**S5 LVN-Durchbruch + Delta-Momentum** (`lvn`)
- LVN-Zone des Vortags-NY-Profils. Vorkerze schloss ≤ Oberkante, Kerze schließt > Oberkante + 1 Tick.
- Delta > 0 und Delta ≥ 1,5 × Mittel |Delta| der 10 Kerzen davor; Richtungskerze.
- Stop: Tief der Kerze − 1 Tick.

**S6 Breakout + Retest einer abgeschlossenen 5m-Range** (`range5m`)
- Range = Hoch/Tief der zuletzt abgeschlossenen 5m-Kerze (5 × 1m, Raster :00/:05), Spanne ≥ 2 Punkte; beim Ausbruch eingefroren.
- Ausbruch: 1m-Schluss > Range-Hoch. Retest: innerhalb der 5 folgenden Kerzen Tief ≤ Range-Hoch + 1 Tick und Schluss > Range-Hoch; Trigger
  = diese Kerze, wenn Richtungskerze oder Schluss > Eröffnung. Kein Schluss < Range-Hoch zwischen Ausbruch und Trigger, sonst verworfen.
- Stop: Tief der Retestkerze − 1 Tick.

**SC Kombi-Scalper** (`combo`, eigenständig): alle Signale S1–S6 auf **einem** Konto, max. 1 Position. Mehrere Signale an derselben Kerze in
**derselben** Richtung → eines (feste Priorität S1 > S2 > S3 > S4 > S5 > S6). Gegenläufige Signale an derselben Kerze → kein Trade.

## 3. Ausführung (alle Varianten gleich)

| Punkt | Festlegung |
|---|---|
| Einstieg | Signal am 1m-Schluss, Market zum OPEN der nächsten 1m-Kerze ± Slippage; keine Einstiege ab Sessionende − 5 min |
| Stopabstand | R = |Fill − Stop|. **R < 1,0 Punkt oder R > 25 Punkte → kein Trade** (Fehlsignal bzw. zu weit für einen Scalp) |
| Basis-Exit | festes Ziel **1,5 R** (Limit), Stop-Market; berührt eine Kerze beides: Stop zuerst (gezählt als „mehrdeutig“) |
| Session-Ende | Close-Out 5 min vor Sessionende zum Schluss ∓ Slippage |
| Größe | 1 MNQ, max. 1 Position je Konto; Signale während offener Position verworfen |
| Konten | London und NY getrennt **und** beide auf einem Konto |
| Kosten | Gebühren `config/fees/amp-rithmic-mnq.example.json`, Slippage `estimatedSlippageTicks` je Seite, Stress 1/2/3 Ticks |

## 4. Trade-Management (separater Test, gleiche Einstiege)

| Plan | Regel |
|---|---|
| `fixed` | Ziel 1,5 R (Basis) |
| `be` | Ziel 1,5 R; ab erstem 1m-Schluss mit offenem Gewinn ≥ 1 R: Stop auf Einstieg, gültig ab nächster Kerze |
| `struct` | kein Ziel; ab +1 R Stop hinter bestätigtes höheres Tief (2 Kerzen links/rechts) − 1 Tick, nur enger, ab nächster Kerze |
| `atr` | kein Ziel; ab +1 R Stop = Schluss − 2 × ATR, nur enger, ab nächster Kerze |
| `time` | Ziel 1,5 R; spätestens Ausstieg zum Schluss der 10. Kerze nach dem Fill (∓ Slippage) |

Stopänderungen werden am Kerzenschluss berechnet und gelten nie rückwirkend. **Keine Positionsvergrößerung, kein Martingale.**

## 5. Auswertung

Je Variante und Konto: Netto nach Kosten, Trades/Session, Ø Haltedauer, PF, Trefferquote, Erwartung, MaxDD, Verlustserien, Monate,
Monte Carlo (Permutation, Bootstrap, Tagesblock, 10 000, Seed 20261206), Kostenstress 1/2/3 Ticks, ohne beste 5 Tage, mehrdeutige
Kerzen. Vergleich mit NY POC REACTION V1 (Lauf `nypoc-20261206-060156`). Die 448 Sessions sind bekannte Forschungsdaten – kein Holdout;
7 Varianten × 5 Management-Pläne = 35 Vergleiche → Mehrfachtest-Korrektur wird ausgewiesen.

## Ergebnis (nach dem Lauf)

Lauf `scalp-20261206-162621` (06.12.2026), alle 448 Sessions (London 228, New York 220), Footprint vollständig, 0 fehlende Minuten.
Gebühren 0,39 USD/Seite (Beispielprofil), Slippage 1 Tick je Seite, 1 MNQ, max. 1 Position. Dashboard: Backtesting → Ergebnisse → „MNQ Orderflow Scalper“.

**Urteil: Keine Variante ist profitabel. Alle verlieren nach Kosten, und auch vor Kosten gibt es keine Kante.**

Gemeinsames Konto, festes Ziel 1,5 R:

| Variante | Trades | je Session | Ø Halten | Netto | PF | Treffer | Erwartung | MaxDD | Verlustserie | mehrdeutig | 2 Ticks | 3 Ticks | ohne 5 beste Tage | MC-Verlust-P |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| **NY POC V1** (2 R) | 142 | 0,33 | 13,6 min | **+3.881** | 1,87 | 47,2 % | +27,33 | 476 | 7 | 0 | +3.735 | +3.705 | +1.839 | 0,1 % |
| S1 Sweep | 26 | 0,06 | 3,6 min | −8 | 0,95 | 38,5 % | −0,32 | 57 | 5 | 1 | −15 | −25 | −131 | 56 % |
| S2 Momentum | 1.418 | 3,17 | 7,1 min | −3.419 | 0,87 | 38,8 % | −2,41 | 3.643 | 11 | 2 | −4.598 | −5.903 | −4.485 | 99,4 % |
| S3 VWAP-Pullback | 441 | 0,98 | 4,6 min | −1.037 | 0,85 | 36,5 % | −2,35 | 1.607 | 12 | 1 | −1.359 | −1.808 | −1.606 | 91,5 % |
| S4 HVN + HA | 105 | 0,23 | 3,2 min | −147 | 0,88 | 41,9 % | −1,40 | 289 | 9 | 2 | −179 | −269 | −460 | 72,4 % |
| S5 LVN + Delta | 157 | 0,35 | 6,9 min | −634 | 0,79 | 36,9 % | −4,04 | 740 | 11 | 1 | −642 | −780 | −1.027 | 93 % |
| S6 5m-Retest | 2.342 | 5,23 | 3,1 min | −4.069 | 0,87 | 38,2 % | −1,74 | 4.396 | 13 | 41 | −5.986 | −8.025 | −5.261 | 99,6 % |
| SC Kombi | 3.765 | 8,40 | 4,8 min | −7.917 | 0,87 | 38,4 % | −2,10 | 8.416 | 14 | 38 | −10.696 | −14.229 | −9.287 | 100 % |

Gründe (aus den Daten geprüft):
- **Vor Kosten ≈ 0:** Ohne Gebühren und Slippage liegt der Ergebnis je Trade bei S2 −0,81, S3 −0,75, S5 −2,43, S6 −0,14 und Kombi −0,51 USD. Bei R ≈ 10–15 Punkten (20–30 USD) ist das Rauschen. Kosten von rund 1,60 USD je Trade machen daraus einen sicheren Verlust. Ziel-Trefferquote 35–39 %, Gewinnschwelle bei 1,5 R ≈ 40 %.
- **Häufigkeit erreicht, Kante nicht:** Der Kombi-Scalper handelt 8,4 Trades je Session statt 0,33 bei V1, also 26-mal so oft, verliert aber −7.917.
- **Management rettet nichts:** Alle 35 Zellen (7 × 5 Pläne) sind netto negativ, nur S1 + Zeitausstieg liegt bei +15 USD mit 26 Trades. Die beste Zelle mit ≥ 30 Trades ist S4 + Break-even mit t = −0,22. Holm p = 1, BH q = 1, Reality Check p = 1, 0 Zellen mit p < 0,05.
- **London/New York getrennt:** Keine Variante ist in einer Session robust positiv. S5 New York liegt bei +49 (38 Trades, PF 1,06) und ist damit nicht von null zu unterscheiden.
- **S1 fast ohne Signale (26):** Die vorab festgelegte Absorptionsschwelle (≥ 30 % des Bid-Volumens in den untersten 3 Ticks) kommt bei MNQ-1m-Kerzen praktisch nicht vor. Median ist 1–2 %, weil eine Kerze über 20–90 Punkte verteilt ist. Kerzen- und Footprint-Preise sind identisch geprüft (0 Abweichungen), es ist also kein Datenfehler. Eine andere Schwelle wäre eine neue Version mit neuem Lauf und weiterem Mehrfachtest.
- Mehrdeutige Kerzen (Stop und Ziel in derselben 1m-Kerze) sind selten: 38 von 3.765 im Kombi. Sie erklären das Ergebnis nicht.

Replay: Jeder Trade (alle Varianten und Pläne) ist über Ergebnisse → Journal → Zeile nachvollziehbar. Gezeigt werden Auslöser und Kontextwerte am Signal, die bekannten Werte je Kerze (Delta, CVD, VWAP, ATR, Volumen-Mittel, HA-Schwelle), HA-Marker, HVN ab Erscheinen, LVN Vortag-NY, Einstieg, Stop-Treppe, Ziel und Ausstieg. Der Einzeltrade wird beim Öffnen neu berechnet und gegen den gespeicherten Trade geprüft (`consistent`).
