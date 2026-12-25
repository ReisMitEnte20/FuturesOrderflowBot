# Multi-Strategy-Architektur – Entwurf (Tranche 1, nicht umgesetzt)

> Nur Entwurf. Umsetzung (Phasen 8–16) in Folge-Tranchen. P0 (B/R0) und P1 bleiben unverändert und laufen weiter über ihren bestehenden Code.

## Ziel

Mehrere Strategien (P0 B/R0, P1 Shadow, PULSE 24 Familien, künftige) parallel auf demselben Marktdatenstrom, jede mit eigenem Status
„warum warte ich“, eigenem Journal und gemeinsamem, fail-closed Risiko auf Kontoebene. Strategien erzeugen nur Signale.

## Bausteine

```
Marktdaten (ATAS-Adapter / Tick-Recorder / Replay / Lab-Datei)
   └─► BarBuilder (1m, echtes Kauf-/Verkaufsvolumen, Qualitätsflags)
         └─► StrategyHost ── für jede registrierte Strategie:
               IStrategyCore.OnBarClosed(bar) → Signale + StrategyStatus
         └─► SignalArbiter (Priorität, Konflikte, max. 1 Position je Konto)
               └─► RiskGate (Konto): Tageslimit, Verlustgrenze, Kalender, Handelsschluss, Datenqualität
                     ├─► Shadow-Journal (immer)
                     └─► OrderManager (nur mit Freigabe je Strategie und Konto; nicht in TradingBot.Pulse24)
```

| Schnittstelle | Inhalt | Vorbild im Code |
|---|---|---|
| `IStrategyCore` | `Id`, `OnBarClosed(Bar1m)`, `Status` (Zustand + Begründung), `EmitFromUtc` | `Pulse24Core` (S1–S6), `Br0Core` (P0, unverändert über Adapter einbinden) |
| `StrategyStatus` | Warm-up · Daten unzureichend · Markt zu · wartet · Setup aktiv · Signal · historisch – jeweils mit Text | `FamilyStatus` |
| `SignalArbiter` | feste Priorität, Konfliktprotokoll („gleichzeitiges Signal einer niedriger priorisierten Familie“) | `Pulse24Backtest.Priority` |
| `RiskGate` | konto-weit, fail-closed, persistenter Tageszähler | `Pulse24RiskGate` + `Pulse24DailyLedger` |
| Kalender | eine Quelle für alle Strategien | `CmeEquityCalendar` + `cme-equity-holidays.json` (P0 nutzt heute `TickStore.CmeCalendar` in ET; Zusammenführung erst nach Prüfung, P0 nicht ändern) |
| Journal | Signal, Ablehnung mit Grund, virtueller/echter Fill, Exit – je Strategie und Konto | `Pulse24Backtest.Rejections`, `TradeResult` |

## Zustände, die das Dashboard zeigen soll (Live Decision Dashboard, Folge-Tranche)

Getrennt anzeigen: Tickdaten verfügbar · Bridge verbunden · Strategie geladen · gestartet · scharf (`EmitFromUtc` gesetzt) ·
tatsächlich orderfähig (Gate frei **und** Order-Freigabe). Je Strategie: aktueller Status mit Begründung, letztes Signal, letzte Ablehnung.
Preise getrennt: Signalpreis · erwarteter Fill (Bid/Ask + Slippage, mit Alter von Bid/Ask) · bestätigter Simulator-Fill.

## Ports und Isolation

Entwicklung im Worktree `A:\Projects\FOB-pulse24`, Backend 5134, Vite 5999. Die laufende Demo (5034/5036/5899) bleibt unberührt.

## Offene Entscheidungen

1. Ob P0 über einen Adapter in den `StrategyHost` kommt oder getrennt weiterläuft (empfohlen: getrennt, bis der Forward-Test von P0 abgeschlossen ist).
2. ET- vs. CT-Kalender zusammenführen (nur mit Paritätstest gegen die bestehende Demo).
3. Bars aus Ticks im Adapter vs. im Backend bauen (Parität zum Lab nötig).
