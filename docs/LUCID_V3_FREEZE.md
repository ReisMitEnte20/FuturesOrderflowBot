# LucidFlex Adaptive Trader V3 – Regeln vor dem Lauf (Freeze)

Festgelegt am 2026-12-07 **vor** dem ersten V3-Ergebnislauf. Konfiguration: `config/propfirms/lucidflex-v3.json`.
Nur Simulation auf den bekannten 448 Sessions (London 228, New York 220, 231 Börsentage, 02.01.–24.11.2026). Die Daten sind
mehrfach untersucht und **kein unabhängiger Holdout**. Keine Orders, kein Paper-Start, keine Broker- oder Lucid-Verbindung.

Anlass: Die bisherige Tagessteuerung (max. 2 Einstiege je Kontotag + D9) hat V1 31 Trades und 509 USD gekostet. Gewollt war:
**nach zwei Trades aufhören, wenn der Tag bereits gut im Gewinn ist** – nicht pauschal nach zwei Trades.

## 1. Unveränderte Grundlagen

- V1 = NY POC Reaction V1 (`s1-ny-poc`, V2-Standardlauf), Ausstieg 2R-Ziel bis Close-out, Fill nächste Kerze ± Slippage, Stop zuerst
  bei Mehrdeutigkeit. Referenz: 142 Trades, +3.849,50 USD (1 MNQ, 0,50 USD/Seite, 1 Tick).
- Opening Impulse Pullback (OIP-P ohne Delta, OIP-D mit Delta) unverändert aus `docs/LUCID_21D_FREEZE.md`.
- Konto: LucidFlex 50K aus `config/propfirms/lucidflex-50k.json` (Ziel 3.000, EOD-MLL 2.000, DLL 1.200, Consistency 40 %,
  mind. 3 Handelstage, Auszahlung nach 5 qualifizierenden Tagen). Gebühr 0,50 USD je MNQ und Seite. Keine Lockerung.
- Größe fest: **3 MNQ** (Haupt) und **1 MNQ** (Kontrolle). Keine Martingale, keine Erhöhung nach Verlusten, keine Aufholregel,
  kein Mindestumsatz.
- Eine Position gleichzeitig; ein Signal während offener Position verfällt. Bei gleicher Entscheidungszeit hat V1 Vorrang.
  Keine Kenntnis späterer Signale.

## 2. R-Definition (eindeutig, vorab)

**R_Tag** = Median des geplanten Risikos (|Signalkurs − Stop| × Punktwert + 2 × Gebühr + 2 × Slippage × Tick × Punktwert) der
letzten 50 **V1-Signale vor dem Tag** (nur V1, für alle Kombinationen gleich). Weniger als 10 Signale → R unbekannt, die
R-Regeln (D9, Gewinnstopp) sind an diesem Tag inaktiv. Schwelle in USD = Faktor × R_Tag × Kontrakte.
Tagesergebnis = **nur realisiert** (Kontostand vor dem Einstieg − Tagesanfang; die vorige Position ist dann immer geschlossen).

## 3. Tagessteuerung D0–D5 (Phase 2)

| Key | Regel (gilt je Kontotag) |
|---|---|
| D0 | V1 original – keine Tagesregel |
| D1 | D9: kein Einstieg mehr, sobald Tagesnetto ≤ −2 R |
| D2 | max. 2 Einstiege, unabhängig vom Ergebnis |
| D3 | kein Einstieg mehr, sobald **≥ 2 Trades** abgeschlossen **und** Tagesnetto ≥ **+2 R** |
| D4 | kein Einstieg mehr, sobald **≥ 2 Trades** abgeschlossen **und** Tagesnetto ≥ **+1,5 R** |
| D5 | kein Einstieg mehr, sobald Tagesnetto ≥ **+2 R** (Tradezahl egal) |
| ALT | Referenz: bisherige Steuerung (max. 2 + D9, Ergänzung nur ohne vorherigen V1-Einstieg) |

D3–D5 enthalten nur den Gewinnstopp (kein D9, kein Pauschallimit). Die Kontogrenzen (DLL, MLL, Bestehensstopp) gelten immer;
das Konto-Veto (Stoprisiko ≥ Abstand zur Verlustgrenze) gilt in allen Kontosimulationen.

## 4. Kombinationen (Phase 3)

A = V1 allein · B = V1 + OIP ohne Delta · C = V1 + OIP mit Delta. Jede Kombination mit jeder Variante D0–D5 (18 Konfigurationen)
plus ALT als Referenz. Hauptvergleich der Kombinationen unter D0. Mehrwert-Zerlegung gegen A: zusätzliche Gewinntage, zusätzliche
Verlusttage, verschobene Tage, verdrängte V1-Trades.

## 5. Phase 1 – die entfernten V1-Trades

Gegenüberstellung A-D0 (ungesteuert) und A-ALT (bisherige Steuerung), fortlaufend, 1 MNQ, 1 Tick. Je entferntem Trade: Sperrcode,
Gewinner/Verlierer, Tagesnetto vor dem Signal, bereits abgeschlossene Trades des Tages, Marktphase (`Regime` des V2-Signals),
Session, zusätzlicher Drawdown (MaxDD(ALT ∪ Trade) − MaxDD(ALT)), verhinderter Gewinn/Verlust. Effektzerlegung über fortlaufende
Läufe: D9 allein (D1), Pauschallimit allein (D2), beide (ALT), Wechselwirkung = ALT − D1 − D2 + D0; Positions-/Konto-Veto aus den
Kontosimulationen (Anzahl ACCOUNT_VETO).

## 6. Phase 4 – Gründe je Fenster (Priorität fest)

Fenster: alle festen Starts für 21 und 30 Kalendertage (Startliste wie 21-Tage-Studie: Fenster vollständig in den Daten, ohne
NY-Datenlücke). 3 MNQ, 1 Tick, „offen (sicher)“. Erforderlich = max(3.000, bester Tag / 0,40). Hauptgrund = erster zutreffender:

1. bestanden
2. **(6) Verluste zu groß** – Konto verloren
3. **(7) Consistency blockiert** – Gewinn ≥ 3.000, aber unter dem Erforderlichen (oder < 3 Handelstage)
4. **(4) Handelskosten zu hoch** – Gewinn + Kosten der ausgeführten Trades ≥ Erforderlich
5. **(5) Handelstage zu früh beendet** – Gewinn + Netto der durch Tagesregeln gesperrten Kandidaten (Einzelsimulation) ≥ Erforderlich
6. **(1) zu wenige Signale** – verfügbare Kandidaten × Stichproben-Erwartung je Kandidat (Kombination, D0, 1 Tick) × Kontrakte < 3.000
7. **(2) zu wenige Gewinntage** – weniger als 3 Gewinntage
8. **(3) Erwartung zu niedrig** – sonst

**(8) Fehlende Daten** = ausgeschlossene Starts (Lücke/Datenende), gesondert gezählt. Zusätzlich Mehrfach-Kennzeichen je Fenster.

## 7. Phase 5 – Konten

Horizonte 3/7/14/21/30/45/60 Kalendertage, feste Startlisten je Horizont (alle Varianten exakt dieselben Starts), 1 und 3 MNQ,
1/2/3 Ticks, Modi „offen (sicher)“ (Haupt), „nur realisiert“, „offen (höchstens)“. Je Variante: bestanden, verloren, offen,
erste mögliche Auszahlung, Funded-Verluste, simulierter Trader-Anteil (90 %).

## 8. Phase 6 – Robustheit

- **Monte Carlo**: 10.000 Pfade je Konfiguration (3 MNQ, 1 Tick), zusammenhängende Börsentage in Blöcken zu 5 (zirkulär),
  Pfadlänge = Median der Börsentage der festen 21- bzw. 30-Tage-Fenster, Seed fest. Ergebnis = Anteil der Pfade, nicht
  Zukunftswahrscheinlichkeit.
- Kosten 1/2/3 Ticks; ohne besten Tag; ohne 5 beste Tage; je Monat; London und New York getrennt.
- **Mehrfachtest**: gepaarter Block-Bootstrap (Block 5 Tage, 10.000 Ziehungen) der täglichen Nettodifferenz jeder Konfiguration
  gegen A-D0, einseitig; **Holm-Korrektur** über alle 17 Vergleiche, α = 0,05.
- Nicht überlappende 21- und 30-Tage-Fenster als Gegenprobe.

## 9. „Robuste Verbesserung“ (vorab)

Eine Konfiguration gilt nur als robust besser als A-D0, wenn **alle** zutreffen: Netto höher bei 1, 2 und 3 Ticks; Holm-korrigiert
signifikant; ohne die eigenen 5 besten Tage höher als A-D0 ohne seine 5 besten Tage; bestandene 21-Tage-Starts ≥ A-D0 und
verlorene Konten ≤ A-D0; Max. Drawdown ≤ 1,25 × A-D0. Auch dann keine Live-Freigabe.

Nicht erlaubt: nachträgliche Parameteränderung, neue Varianten, Auswahl nach Ergebnis.
