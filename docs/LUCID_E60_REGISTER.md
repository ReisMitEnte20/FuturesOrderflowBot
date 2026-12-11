# LucidFlex 50K – 60 Tage (E60) und Idee „Rauschband“ (NA): Vorab-Register

Stand 2026-12-11. Nur Nasdaq (MNQ). Nur Simulation – keine Orders, keine Broker-Verbindung.
Konfiguration: `config/propfirms/lucid-e60.json` (vor dem ersten Lauf eingefroren), `config/propfirms/lucid-na.json`.

## Teil 1 – Fortführung derselben Konten (E60)

- Quelle: gespeicherter Lauf `e30-20261210-192233`. Kandidaten (`cands.1/2.json`), Startliste (165 Starts) und
  Flex-Profil werden unverändert geladen. Gleiche Engine (`LucidTraderEngine.Run`), gleiche Kontoregeln, gleiche Tagessteuerung.
- Kein neues Konto an Tag 31: Jeder Start läuft durchgehend mit seinem Kontostand, bestem Tag, Verlustgrenze und Regelstatus weiter.
- Beobachtungsgrenze je Start: min(Start + 59 Kalendertage, Tag vor der nächsten Datenlücke, letzter Datentag 24.11.2026).
  Datenlücken (NY): 20.02., 19.03., 19.–24.11.2026.
- Pflichtkontrolle vor jeder Auswertung: Status an Tag 30 je Start identisch mit dem gespeicherten Lauf
  (A/R0 9 bestanden / 156 offen, B/R0 15 / 150, 0 verloren, 0 blockiert, beide Slippages).

### Status am Stichtag (14 / 30 / 45 / 60 Kalendertage)

| Status | Definition |
|---|---|
| bestanden | Ziel 3.000 USD, 40 % Consistency, ≥ 3 Handelstage, bis zum Stichtag erreicht |
| verloren | Max Loss Limit (2.000 USD, EOD-trailing) bis zum Stichtag verletzt |
| zuletzt risikoblockiert | (bisher „festgefahren“) weder bestanden noch verloren, und der **letzte Kandidat bis zum Stichtag** wurde vom Konto-Risiko gesperrt (`WAITING_FOR_SETUP` / `ACCOUNT_VETO`). Dass das Konto nie wieder handeln könnte, ist **nicht** belegt – daher nicht „endgültig“. |
| vorübergehend gesperrt | einzelne Signale gesperrt oder persönliches Tageslimit 1.200 USD erreicht, danach wieder gehandelt → zählt als **offen** |
| offen | bis zum Stichtag lückenlos beobachtet, handlungsfähig |
| Daten fehlen | Beobachtungsgrenze liegt vor dem Stichtag, Status bis dahin unentschieden |

### Perspektiven

- (a) **alle** 165 ursprünglichen Starts, so weit beobachtbar („Daten fehlen“ getrennt ausgewiesen).
- (b) **fair60**: nur Starts, deren 60-Tage-Fenster nach derselben ergebnisunabhängigen Regel wie Eval30
  (`L21Starts(days, 60, gaps)`) vollständig und lückenlos in den Daten liegt.

### Funded

Für Pässe bis Tag 60: neues Konto ab dem nächsten Börsentag, 60 Kalendertage Beobachtung nur auf späteren lückenlosen Daten.
Ergebnis: erste Auszahlung erreicht / vorher verloren / unentschieden / nicht genug Daten. Keine Monatseinkommens-Aussage.

## Teil 3/4 – Idee „Rauschband“ (NA), festgelegt vor dem ersten PnL-Lauf

**Quelle:** Zarattini, Aziz, Barbon (2024), *Beat the Market: An Effective Intraday Momentum Strategy for S&P500 ETF (SPY)*,
SSRN 4824172 / SFI RP 24-97. Markt SPY, 1-Minuten-Daten 2007–2024, Halten bis 16:00.
**Mechanismus laut Paper:** Nachfrage-/Angebotsungleichgewicht, verstärkt durch Absicherung von Händlern mit negativem Gamma;
eine Bewegung, die über das **für diese Uhrzeit übliche** Rauschen hinausgeht, setzt sich eher fort.
**Übertragbarkeit auf MNQ:** Band und Prüfzeiten aus unseren 1m-Daten berechenbar. Nicht übertragbar: Gap-Anpassung über den
16:00-Schluss (kein Globex-Tag) und Halten bis 16:00 (Daten enden 12:00) → bewusste Abweichung: ohne Gap-Anpassung, Close-out 11:55.
**Gamma:** interessant, mit unserem Bestand nicht prüfbar (kein freier point-in-time NDX/QQQ-Gamma-Verlauf; GEX wird nicht aus Kerzen erfunden).

### Regeln (nur NY 09:30–12:00 ET, 1 MNQ, Kosten aus Config)

1. Minute m = Minuten seit 09:30 (0…149). O = Eröffnung der Minute 0.
2. σ(m) = Mittel über die **14 vorherigen** NY-Sessions mit ≥ 143 von 150 Minuten von |Close(m) / Open(0) − 1|.
   Fehlt die Minute m oder 0 in einer davon, zählt diese Session für m nicht; weniger als 14 → „nicht auswertbar“.
3. Band: oben = O·(1 + σ(m)), unten = O·(1 − σ(m)) (VM = 1, Basisfall des Papers).
4. Prüfzeiten nur 10:00, 10:30, 11:00, 11:30. Entscheidung mit dem Schluss der Minute davor (m = 29/59/89/119);
   Einstieg zum Open der Prüfminute ± Slippage (Market). Keine Kenntnis späterer Kerzen.
5. Flat: Schluss > oberes Band → Long; Schluss < unteres Band → Short.
6. In Position (nur an den Prüfzeiten): Long schließt, wenn Schluss < max(oberes Band, VWAP); Short, wenn Schluss > min(unteres Band, VWAP).
   Liegt der Schluss jenseits des Gegenbandes, wird gedreht (wie im Paper). VWAP = Σ(typischer Preis·Volumen)/ΣVolumen ab 09:30.
7. Close-out zum Open der Close-out-Minute (11:55). Keine Pyramidisierung, nie mehr als eine Position.
8. Deklariertes Risiko je Kontrakt (für Kontoprüfungen) = max(|Schluss − Stoplinie|, O·σ(m)). Offener Verlust = schlechtestes
   Kerzenextrem, solange die Position vollständig offen war (Ausstieg immer zum Open → keine Reihenfolge-Unsicherheit).

### Kontrollen (müssen geschlagen werden)

- **K1 Volatilitäts-Kontrolle (einfacher Ausbruch ohne Tageszeit-Profil):** gleiche Regeln, aber
  σ_rw(m) = σ̄ · √((m+1)/150), σ̄ = 14-Tage-Mittel von |Close(149)/Open(0) − 1|. Isoliert, ob das Tageszeit-Profil etwas beiträgt.
- **K2 Uhrzeit-Kontrolle:** Richtung = Vorzeichen 09:30→10:00, Einstieg 10:00, Halten bis 11:55.

### Gegenbeispiel (bewusst kein Trade)

Um 10:30 steht MNQ 40 Punkte über der Eröffnung; im Chart sieht das wie ein klarer Ausbruch aus. Waren die letzten 14 Sitzungen
um 10:30 im Mittel 0,25 % (≈ 52 Punkte bei 21.000) von der Eröffnung entfernt, liegt der Kurs **im Rauschband** → kein Trade.
Ebenso: 09:47 deutlich über dem Band → kein Trade, weil nur zu den Prüfzeiten entschieden wird. (Unit-Test `NoiseAreaTests`.)

### Vorab festgelegte Auswahl

- **Stufe 1 (NA allein, 1 MNQ):** Netto je Signal > 0 bei 1 **und** 2 Ticks; Netto > K1 und > K2 bei beiden Slippages;
  Netto ohne die 3 besten Tage > 0; beide Zeitblöcke (vor / ab 01.08.2026) > 0. Sonst: verwerfen.
- **Stufe 2 (gemeinsames Konto, 3 MNQ fest wie A/R0, B/R0):** Modelle „A/R0 + NA“ (V1, NA) und „B/R0 + NA“ (V1, OIP-P, NA).
  Priorität bei gleichzeitigen Signalen: nach Einstiegszeit, bei Gleichstand V1 vor OIP-P vor NA (`LtDayControl.Order`);
  Zusatzsignale nur vor dem ersten V1-Trade des Tages (wie Eval30). Kein Nachkaufen, keine stille Kontraktvergrößerung.
  Persönliches 1.200-USD-Tageslimit unverändert (Konfiguration), optionaler 600-USD-Strategiestopp unverändert aus.
- **Annahme nur, wenn** gegenüber der stärkeren bestehenden Referenz (B/R0 bei 60 Tagen) bei 1 **und** 2 Ticks mehr 60-Tage-Pässe,
  nicht mehr verlorene und nicht mehr zuletzt risikoblockierte Konten, und die Zusatzpässe nicht nur an 1–2 Markttagen hängen.
  Gezeigt werden außerdem Paarwechsel (neu bestanden / bisherige Pässe verloren) bei 14, 30, 60 Tagen.
- Zeitlich: Starts vor / ab 01.08.2026 getrennt; das ist **kein** Holdout (alle Daten sind Forschungshistorie).
