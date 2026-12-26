# NEXUS – Forschungsregister (Ideen A–O, Neuheitsprüfung, Testbudget)

Stand: 2026-12-26. Gilt mit der Korrektur zu Direktive 08: keine NQ-Beschaffung. A und N entfallen.
MNQ ist der Ausführungsmarkt, ES der Informations- und Bestätigungsmarkt.

## 1. Neuheitsprüfung gegen Studien 2–41

| Idee | nächste frühere Arbeit | Stand | Entscheidung |
|---|---|---|---|
| A NQ/MNQ-Orderflow-Divergenz | – | entfällt laut Korrektur | – |
| B Preisfindung ES/MNQ | S21/SMT, S30–S33 (ES-Partner, gescheitert) | **M1 beschreibend gemessen** (852 DEV-Tage): kein ES-Vorlauf; MNQ führt bei 1–15 s minimal (A = −0,05 bei 1 s), ab 30 s nichts | kein Timer. ES nur als langsames Zustandsveto (L5) |
| C Impuls mit langsamem Pullback | S7 K02 (Trendtag-VWAP-Pullback, knapp gescheitert), L4-M38 (verworfen) | Variante mit neuer Beteiligungsasymmetrie und Langsamkeitskriterium | **gewählt → N1** |
| D Vola-Kompression → Expansion | S7 K09, L4-M26 (Kompressionsausbruch verworfen) | als Einstieg getestet und gescheitert | nicht als Einstieg. Umgekehrt als Größen-Gate (L1) |
| E relative Volumenüberraschung je Tageszeit | S38 BURST, S6 Aktivität | Aktivität ist stark tageszeitstrukturiert (M1), Delta wirkt gleichzeitig | nicht gewählt (Budget). Möglicher Eingang für ein künftiges Größen-Gate |
| F Orderflow als Veto statt Einstieg | Absorption/Aufwand-Ergebnis S3/S5/S6 als Einstieg gescheitert | Rollentausch | **gewählt → L4** (Ablation noOF) |
| G Preisbewegung vs. aufgewendetes Volumen | S3/S5/S6, S38 ABSORB | vielfach getestet | nur als Teil der N1-Asymmetrie (Volumenrate, Delta), nicht eigenständig |
| H Persistenz der Aggressoren | S3/S5/S6 | getestet, gescheitert | nicht gewählt |
| I wiederholt gescheiterter Preisfortschritt | S40 RECLAIM (statische Niveaus, gescheitert), L4-M09 (OFFEN) | Umsetzung an dynamischer Struktur in Trendrichtung | **gewählt → N2** |
| J Änderung der Handelsgeschwindigkeit | S6 H09 | getestet | nicht gewählt |
| K Intraday-Trend, Halten 30–120 min | S24, S36, S7 K01–K09, S35 | als Einstieg gescheitert; die Literatur (Kurth et al.) zeigt den Trendkollaps nur täglich | als Tagesrichtung (L2) und Haltedauer ≤ 120 min, kein eigenes Signal |
| L Tradefrequenz je Regime | – | Ergebnisgröße | Architektur: L1 lässt Tage aus; max. 10 Trades/Tag, kein Minimum |
| M Zeit- vs. Volumenkerzen | – | MTF-V1.0 unterstützt Zeit-, Tick-, Volumen-, Range- und RangeXV-Kerzen kausal | Kern nutzt M1/M5/M15. Volumenkerzen-Variante nicht getestet (Budget) |
| N NQ/MNQ-Aktivität an POIs | – | entfällt laut Korrektur | – |
| O Bewegungsgröße statt Richtung | Literatur T1 (HAR, Tageszeitmuster, Invarianz) | als Gate neu | **gewählt → L1** (Tag auslassen bei Q < 0,8) |

Gewählt wurden drei Mechanismen (Obergrenze der Direktive): N1 (C), N2 (I) und das Größen-Gate L1 (O).
F ist kein eigener Mechanismus, sondern die Rolle des Orderflows (L4).

## 2. Testbudget und Registrierung

| Lauf | Zweck | Block | Konfigurationen | Primärtests | Lock |
|---|---|---|---|---|---|
| NEXUS/M1-MARKT | beschreibend | DEV | 1 | 0 (nur Beschreibung) | `locks/MARKT_ES_MNQ.lock.json` |
| NEXUS/CORE1 | development | DEV | 15 (10 Setups + 5 KOMBI) | 1 (KOMBI-FULL) | `locks/NEXUS_KERN.lock.json` |

Frequenz-QA vor dem Einfrieren:
- Blöcke Y2019 und Y2020 H2, Zweck qa.
- Nur Signalanzahl und Trichter. Keine Ausführung, keine PnL, kein Registereintrag als Experiment.

Budgetregel:
- In NEXUS höchstens 3 Primärtests auf DEV. Verbraucht: 1.
- Jede neue Version zählt als neuer Versuch und braucht ein eigenes Protokoll mit Lock.
- VAL bleibt geschlossen, bis ein DEV-Gate bestanden ist und Astra freigibt.
- FINAL, CMP und FWD bleiben geschlossen.

## 3. Bekannte Last der Mehrfachtests

Die bisherige Forschung umfasst etwa 90.950 registrierte Varianten (siehe `WHY_STRATEGIES_FAILED.md`).
Jeder neue DEV-Befund muss gegen dieses Rauschmaximum gelesen werden. Deshalb gilt für NEXUS:
- ein Primärtest, festes Gate, Zufallsrichtungskontrolle;
- kein Ergebnis ohne die Prüfung „ohne die besten Tage“.
