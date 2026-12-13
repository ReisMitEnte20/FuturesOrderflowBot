# ALPHA2-PAIR-01 · Register (Version 1)

Registriert **vor** jedem Lauf der Varianten P1–P5. Korrekturen erhalten eine neue Version mit Begründung unten; Version 1 bleibt unverändert.
Maschinenlesbar: `<FOB_ALPHA_HOME>/runs/ALPHA2-PAIR-01/register-v1.json` (gleicher Inhalt, SHA-256 im Bericht).

## Grundlagen

- Repo-Reproduktionsstand `0686e527`, Research-Branch `research/alpha2-pair`. Export `20261213`, Datenversion **a43d6e8dba26ad30** (Manifest + CHECKSUMS des FULL-Pakets geprüft: 448 Sessions, 74.016 Minuten, 02.01.–24.11.2026).
- Alle Daten sind mehrfach verwendete Forschungshistorie. Kein Holdout. Vorwärts-, Demo- und Recorderdaten werden nicht verwendet.
- Seed **13122026** (nur für Bootstrap-/Zufallsanteile; die Varianten selbst sind deterministisch).
- Kosten: 1 MNQ je Trade-Statistik, Tick 0,25 Punkte, 2 USD je Punkt, Gebühr 0,50 USD je Seite (aus `config/`), Slippage 1 und 2 Ticks je Market-Fill (Einstieg und Market-/Stop-Ausstieg wie Referenz).
- Ausführung: Signal am 1m-Schluss, Market zum Open der nächsten planmäßigen Minute ± Slippage; fehlt diese Minute, kein Einstieg (keine Verschiebung über Lücken).
  Stop strukturell, Ziel 2R ab Fill, Stop vor Ziel bei Mehrdeutigkeit, Close-out 5 min vor Sessionende, Gap-Regel wie Referenz (Stop nicht auf der Verlustseite → kein Trade).
  Eine offene Position; bei gleicher Zeit V1 vor OIP-P, dann Signal-ID. Ein Einstieg genau zur Ausstiegszeit der vorherigen Position ist erlaubt (Referenz: gesperrt nur, solange Einstieg < Ausstieg).
- Engine: `TradingBot.Alpha` (gemeinsame C#-Engine). Neue Research-Schalter nur in `AlphaSpec` (Standard = Referenz): `SupplementScope` (day/session/side/none), `ExcludeDays`.

## Varianten (je Variante ein eigenes chronologisches Konto, Filter vor der Tagesregel, nie nachkaufen)

| ID | Regel | Status |
|---|---|---|
| P0 | B/R0 unverändert: OIP-P nur vor dem ersten ausgeführten V1-Einstieg des Kontotags | Referenz |
| P1 | P0, nur Short (Richtungsfilter vor Tagesregel und Positionslogik) | bestätigend (ALPHA-001-Frage) |
| P2 | P0, nur Long | bestätigend |
| P3 | V1 + OIP-P beidseitig, Tagesregel für OIP-P entfällt; belegte Position sperrt weiter | **explorativ** (nach Sichtung von Signal 176) |
| P4 | P0, Sperre nach V1 nur innerhalb derselben Session | **explorativ** |
| P5 | P0, Sperre nach V1 nur für OIP-P in derselben Richtung | **explorativ** |

Stresstests (Konten komplett neu gerechnet, Kalendertage und vorher bekannte Profile bleiben, keine Einstiege an den Tagen): `drop_nov13` (13.11.2026), `drop_three` (25.06., 31.07., 20.10.2026).

## Kennzahlen

Fortlaufend (1 MNQ): Anzahl, Netto, Ø/Trade, PF, positive Monate, längste Verlustserie (Trades), realisierter MaxDD ab 0, Intraday-Risiko getrennt (größte offene Gegenbewegung je Trade und schlechtester Tagestiefpunkt inkl. offener Gegenbewegung), Netto ohne beste 5/10 Tage, bis 31.08. / ab 01.09., London/NY, 1/2 Ticks.
Konten (LucidFlex 50K, 3 MNQ fest, Kontoannahmen eingefroren wie Referenz E60: OpenSure, C0, P0, DLL 1.200): Starts wie Referenz (165 „alle“, 129 „fair60“), Stichtage 14/21/30/45/60/90, Status bestanden/verloren/zuletzt risikoblockiert/offen/fehlend.
Je Start gegen P0: neu bestanden, vorher bestanden und jetzt verfehlt; zusätzliche/verdrängte Trades, Zahl tatsächlich unterschiedlicher Markttage.

## Primärvergleich und Entscheidungsregel

Primär: P0 gegen P1–P5 auf den 129 fair60-Starts, Stichtag 60, **2 Ticks**; Kontrolle 1 Tick.
Beobachtungskandidat nur, wenn ALLE gelten: bei 1 und 2 Ticks mehr bestandene fair60-Starts als P0; verlorene und risikoblockierte fair60-Starts jeweils nicht mehr als P0;
Netto (1 MNQ, nach Kosten) > 0 bei beiden Kostenstufen; Vorteil (mehr bestandene fair60-Starts als P0 bei 2 Ticks) bleibt in `drop_nov13` und in `drop_three`.
Zusätzlich berichtet: Zahl einzigartiger Markttage, die den Unterschied tragen. Überlappende Starts sind keine unabhängigen Versuche; trägt der Unterschied ≤ 3 einzigartige Markttage oder ist er ≤ 3 Starts groß → Urteil **„unklar“**. Keine Live-Freigabe; B/R0 bleibt unverändert.

## Abbruchregeln

Reproduziert P0 die Kontrollwerte nicht (V1 142 / 3.849,50; B/R0 172 / 4.386,00 bei 1 Tick und 172 / 4.232,00 bei 2 Ticks; Konten 15/165 Tag 30, 81/165 und 59/129 Tag 60 bei 1 Tick)
oder weicht ein Trade (Signal-ID, Reihenfolge, Zeit, Preis, Grund, Stop, Ziel, Kosten, Netto) vom gespeicherten Referenzlauf ab → keine Rangliste; erste abweichende Entscheidung isolieren.

## Versuche dieser Registrierung

6 Varianten × 2 Kostenstufen × 3 Datenstände (base, drop_nov13, drop_three) = 36 Läufe, alle werden berichtet.

## Korrekturen

**v1.1 (2026-12-13, nach dem ersten Lauf – Klarstellung, keine Regeländerung zugunsten einer Variante):** Die Schwelle „Unterschied ≤ 3 Starts → unklar“
war mehrdeutig (nur Primärvergleich 2 Ticks oder beide Kostenstufen). Es gilt die **strengere** Lesart: kleinster Vorsprung über 1 **und** 2 Ticks;
zusätzlich „unklar“, wenn die neu bestandenen Starts an ≤ 3 verschiedenen Bestehenstagen hängen. Der Bericht weist die Lesart „nur 2 Ticks“
daneben aus. Begründung: Der Vorteil wird laut v1 bei beiden Kostenstufen verlangt; die strengere Lesart kann ein Ergebnis nur abwerten.
Alle 36 Läufe bleiben gezählt; keine Variante, Kennzahl oder Kontoannahme wurde geändert.
