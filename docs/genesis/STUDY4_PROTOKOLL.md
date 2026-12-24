# GENESIS Studie 4 – Vorregistrierung (G06 Support/Resistance mit Gedächtnis, Limit-Einstieg)

**Status:** vorab registriert am 24.12.2026, **vor** jedem Ergebnis dieser Studie.

**Grundlagen:**
- `literature/GENESIS_MECHANISMS_PRIORITIZED.md` (Rang 8 G06), `PULSE_GLOBAL_SPEC.md` §7.6;
- Studien 2 und 3: kleine Brutto-Edges auf mehreren Skalen, jeweils von `C_RT` = 3,56 Ticks aufgefressen.

**Lock:** `STUDY4_PROTOKOLL.lock.json` mit den SHA256 dieses Dokuments, `research/genesis-engine/study4.py` und `test_study4.py`.
Jede Änderung nach dem ersten Ergebnis ist eine neue Version mit Begründung.

## Warum G06 mit Limit-Einstieg

- **Kostenhebel:** Studie 4 greift die beiden Kostenhebel direkt an.
  - **Einstieg:** ruhendes Limit an einem Niveau statt Markt, also keine Einstiegs-Slippage.
  - **Ziel:** ≫ `C_RT`, hier 14 Ticks = 2R.
- **Mechanismus (Garzarelli et al. 2014, Osler 2000):** Kurzfrist-Extrema, an denen der Preis schon einmal abgeprallt ist, ziehen
  ruhende Liquidität an. Die Abprallwahrscheinlichkeit steigt mit der Zahl früherer Abpraller. G06 ist bisher **nicht** getestet.
  - **Abgrenzung:** Profil-/Session-/Rundzahl-Niveaus (ALPHA-004 M01/M02/M25, H4-E04, POI-Momentum, PULSE24 S4) sind verworfen. G06
    nutzt **mikrostrukturelle 60-s-Extrema mit Gedächtniszähler**.
  - Holm-Zählung in der Level-Familie: Die Mehrfachtest-Bilanz wird im Bericht genannt; vor dieser Studie 29 Konfigurationen.
- **Konservatives Fill-Modell:** Es gibt keine Bid/Ask-, Queue- oder Buchdaten. Das Fill-Modell ist deshalb bewusst konservativ und
  rein trade-basiert. Es wird nichts erfunden.

## 0. Gemeinsame Festlegungen

| Punkt | Festlegung |
|---|---|
| Daten | `MNQ.CONT` fob-tickdb-2, nur `COMPLETE_SINGLE_SOURCE`/`COMPLETE` |
| Zeitraum | **nur DEV 01.01.2021–30.06.2024** (`check_use(..., "development")`); VAL/FINAL nur nach bestandenem Gate über eigenen Pfad |
| Aufwärmen | die ersten 40 gültigen DEV-Tage werden nicht gehandelt; Niveaus werden trotzdem fortgeschrieben, damit die Studien vergleichbar bleiben |
| Kosten | Gebühren aus `config/fees/amp-rithmic-mnq.example.json`, 1 MNQ fest |
| Primär | Stop-/Zeit-/Flat-Ausstieg mit Slippage 1 Tick, Latenz 250 ms |
| Sensitivität | Slippage 2/3/5; Latenz 100/500 ms; ohne 5 beste Tage; je Jahr; Long/Short; RTH/Nacht |
| Risiko | je Variante höchstens eine offene Position **oder** ein ruhender Auftrag; keine bindende Tagesgrenze |
| Kausalität | Niveaus, Zähler und Entscheidungen nur aus Trades bis zur Entscheidung; Entscheidung am ersten Trade nach dem Ende der auslösenden Sekunde |

## 1. Niveaus (σ = 60 s)

- **1-s-Balken** (nur Sekunden mit Trades): Hoch, Tief, letzter Preis.
- **Swing-Hoch in Sekunde u:**
  - Bedingung: `H_u ≥ max H[u−60, u)` und `H_u > max H(u, u+60]`.
  - Bestätigt am Ende der Sekunde `u+60`, aktiv ab der nächsten Sekunde mit Trades.
  - Daraus wird ein Widerstand `L = H_u`. Swing-Tiefs gelten spiegelbildlich und ergeben eine Unterstützung.
- **Duplikate:** gleicher Preis und gleiche Seite bei bestehendem Niveau → kein neues Niveau.
- **Lebensdauer:** Niveaus der laufenden und der vorherigen Globex-Sitzung. Bei Durchbruch wird das Niveau gelöscht.
- **Abstände relativ zum Niveau** (Widerstand; Unterstützung spiegelbildlich):
  - `adv` = Hoch − L, also wie weit der Preis jenseits des Niveaus war;
  - `fav` = L − Tief.
- **Zustände je Niveau:**
  - **Berührung:** `adv ≥ 0`.
  - **Durchbruch:** `adv ≥ 6`. Das Niveau ist gelöscht.
  - **Abprall:** nach einer Berührung `fav ≥ 16`, bevor ein Durchbruch kommt. Fallen beide in dieselbe Sekunde, zählt der Durchbruch.
    Dann gilt `b += 1`.
  - **Nicht aufgelöst:** Ohne Auflösung nach 15 min ist die Berührung wieder frei, `b` bleibt.
- **Gedächtnis:** `b` = Zahl der Abpraller seit der Entstehung. Die Entstehung selbst zählt nicht.

## 2. Handelsregel (`G06/LIM`, Primär)

- **Scharf:** Niveau mit `b ≥ 1`, nicht in einer offenen Berührung und „entfernt“, d. h. seit dem letzten Auftrag bzw. der Entstehung
  war `fav ≥ 16`.
- **Annäherung:** Sekunde mit `adv ≥ −7`, also Preis innerhalb 6 Ticks vom Limitpreis. Es entsteht **ein** Limit-Auftrag je Annäherung.
- **Richtung:** am Widerstand Short, an der Unterstützung Long.
- **Limitpreis:** `E = L − 1` am Widerstand bzw. `E = L + 1` an der Unterstützung, also 1 Tick vor dem Niveau.
- **Aktiv** ab dem Entscheidungs-Trade + Latenz, **gültig 120 s**. Danach verfällt er.
- **Fill (konservativ, nur Trades):**
  - Gefüllt nur, wenn ein späterer Trade **strikt durch** den Limitpreis druckt, um ≥ 1 Tick: Short bei Trade ≥ E+1, Long bei
    Trade ≤ E−1.
  - Fill zum Limitpreis, Einstiegs-Slippage 0.
- **Stop:** `L ± 6` (7 Ticks vom Einstieg), ausgelöst wie in `fastexec` durch einen Trade auf/jenseits des Stops. Ausstieg Markt
  + Slippage. Der Fill-Trade selbst zählt bereits für den Stop (konservativ).
- **Ziel:** 14 Ticks vom Einstieg (2R), Limit mit Trade-Through: ≥ 1 Tick jenseits, Fill zum Zielpreis.
- **Zeitausstieg:** 15 min nach dem Fill. Kein Auftrag ab Sitzungsende − 16 min; Flat 1 min vor Sitzungsende.
- **Bericht:** Fill-Quote (gefüllt/platziert) und Adverse Selection (MFE/MAE nach dem Fill).

## 3. Varianten

| ID | Inhalt | Rolle |
|---|---|---|
| `G06/LIM` | wie §2 | **Primär**, einziger Kandidat |
| `G06/PLC` | Platzebo: jedes neue Niveau um ±8 Ticks verschoben (Vorzeichen deterministisch aus Tag/Sekunde/Seite). Seite nach Lage zum letzten Preis: darüber Widerstand, darunter Unterstützung. Gleiche Regeln (eigene Zähler, Limit, Ausstieg) | Kontrast, Mechanismus |
| `G06/MKT` | Ausführungs-Sensitivität: dieselben Ereignisse wie die gefüllten `G06/LIM`-Aufträge (M0); Markt-Einstieg über `fastexec` am ersten Trade ≥ Durchdruck-Trade + Latenz mit Slippage. Stop `L ± 6` strukturell, Ziel 14 Ticks vom Fill, 15 min | **kein Kandidat**, nur Ausführungsvergleich |

## 4. Kontrollen und Mechanismus

- **(1) Zufallsrichtung** (`G06/LIM`): 20 Seeds, gleiche Fill-Zeitpunkte und -preise, Seite zufällig. Stop 7 Ticks und Ziel 14 Ticks
  vom Fill. `p_ctrl` = Anteil der Seeds mit Netto ≥ echtem Netto.
  - Bekannte Verzerrung **zugunsten** der Kontrolle: Die Gegenseite bekommt einen günstigen Fill. Der Test ist dadurch konservativ.
- **(2) Mechanismus:** Welch, einseitig, `E[Netto je Trade | LIM] > E[Netto je Trade | PLC]` (M0). Ergebnis: `p_mech`.
- **(3) Beschreibend:** `P(Abprall | b)` für b = 0, 1, 2, ≥ 3, echt gegen Platzebo. Literatur-Kill: echt − Platzebo < 3 Prozentpunkte
  bei b ≥ 1.

## 5. Gate (nur `G06/LIM`)

- ≥ 200 Trades
- PF ≥ 1,10
- Erwartung > 0
- netto > 0 bei 2 Ticks Slippage
- `p_ctrl` < 0,10
- Holm-p ≤ 0,20: Block-Bootstrap auf die Tagesnetto-Reihe, eine Primärhypothese, Holm = Roh-p
- `p_mech` < 0,10
- **Kill:** netto negativ in ≥ 2 der 4 DEV-Jahre

## 6. Tests vor dem Einfrieren (`test_study4.py`)

- Swing-Erkennung
- Trade-Through-Fill: Ein Trade genau am Limit füllt **nicht**, erst einer 1 Tick jenseits; Verfall nach 120 s
- Ausstiegs-Parität mit `fastexec` für Markt-Einstiege
- Zustandsautomat: Berührung, Abprall, Durchbruch
- **Präfix-Kausalität** der Aufträge
- Platzebo-Verschiebung
- Tageslauf mit 20 Kontroll-Seeds
- Mutationsprobe

**Stand vor dem Einfrieren:** 9 Tests grün.

**Mutationsprobe:** Alle 7 Mutanten werden erkannt.
- Fill schon bei einem Trade genau am Limit
- Entscheidung innerhalb der Sekunde
- Gedächtnis-Bedingung entfernt
- Durchbruch-Schwelle verschoben
- Fill-Trade zählt nicht für den Stop
- Swing rechts nicht strikt
- Ziel ohne Trade-Through

**Offenlegung:**
- Vor dem Einfrieren lief eine Laufzeit- und Plausibilitätsprobe auf **einem** DEV-Tag (2023-03-15): 6,4 s je Tag, gleiche
  Auftragszahl echt/Platzebo als Zufall geprüft.
- Kein Parameter wurde danach geändert.

## 7. Ablauf nach dem Ergebnis

1. Bericht `STUDY4_ERGEBNIS_DEV.md` und Experimentlog `STUDY4/<ID>`, auch bei negativem Ergebnis.
2. **Besteht `G06/LIM`:** Stopp und Rückmeldung; über VAL entscheidet der Hauptstrang.
3. **Besteht nichts:** dokumentieren, keine Nachoptimierung.
