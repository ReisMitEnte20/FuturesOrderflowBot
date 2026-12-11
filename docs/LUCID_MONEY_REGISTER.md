# Geldrechnung EIN LucidFlex-50K-Konto – Vorab-Register

Stand 2026-12-11, festgelegt **vor** dem ersten Geld-Lauf. Konfiguration: `config/propfirms/lucid-money.json`.
Nur Simulation; alle Zahlungseingänge sind **modelliert** (heutige Regeln auf historische Kurse), keine beobachteten Auszahlungen.

## Strategie (unverändert)

- **B/R0** = NY-POC V1 + OIP-P (ohne Delta), Market-Einstieg, 3 MNQ fest, bestehende Stops/Ziele/Zeitfenster.
  Tagessteuerung wie Eval30: eine Position, Zusatzsignale nur vor dem ersten V1-Trade des Tages. Gehandelt wird in London und New York.
- **A/R0** = NY-POC V1 allein, 3 MNQ fest (Vergleich).
- Kandidaten unverändert aus `e60-20261211-011303` (`cands.1/2.json`). Kein 600-USD-Tagesstopp, kein Limit-Einstieg, kein Rauschband, kein anderes Risikoprofil.
- Vertragliche Grenzen: MLL 2.000 EOD-trailing, Lock 52.100 → 50.100, Lucid-DLL 1.200 (bei Kauf gewählte Option, Soft Breach).
  Persönliche Grenze: keine.
- Gebühr 0,50 USD/Seite, Slippage 1 bzw. 2 Ticks je Fill. Fingerabdruck der Eingaben (SHA-256) wird je Lauf gespeichert.

## Ereigniskette je Konto (ein Konto je Start, kein Neukauf, kein Reset)

Eval gestartet → bestanden (Tagesende) → Funded handelbar (nächster Börsentag; keine Aktivierungsgebühr) → Auszahlung regelkonform möglich →
beantragt (Regel P0) → **modellierter** Zahlungseingang = Antragstag + 2 Werktage („within 2 business days“).
Nach endgültigem Verlust gibt es keine Trades und keine Auszahlungen mehr; bereits beantragte Auszahlungen bleiben erhalten.
Nach der 5. Auszahlung → Live (nicht simuliert); danach unbekannt.

## Entnahmeregel P0 (fest, wird nicht verändert)

An jedem Tagesende, an dem alle Bedingungen erfüllt sind, wird sofort der zulässige Höchstbetrag beantragt:
- Bedingungen: 5 qualifizierende Tage ≥ 150 USD im Zyklus, Zyklus-Netto > 0, Betrag ≥ 500.
- Betrag: min(2.000; 50 % des Gewinns über 50.000), auf Cent abgerundet.

Danach gilt:
- Der Kontostand sinkt um den Betrag.
- Die MLL ist fest bei 50.100.
- Qualifizierende Tage und Zyklus-Netto beginnen bei 0.
- Derselbe Gewinn kann nicht erneut ausgezahlt werden.

Es gibt keine Wartestrategie und keine nachträgliche Auswahl eines günstigeren Tages.

## Geld

- Zahlung an dich = 90 % der Auszahlung (Split einmal).
- Persönlicher Cashflow vor Steuern = Zahlungen an dich − Eval-Kaufpreis.
  - Aktivierungsgebühr: keine (belegt).
  - Laufende Gebühren und Auszahlungsgebühren: nicht dokumentiert → 0, als Lücke ausgewiesen.
- Der Listenpreis ist nicht belegbar (Preisseite HTTP 403). Der Bericht zeigt „vor Kaufpreis“ und die Formel „− Kaufpreis“; der eigene Preis ist einstellbar.
- Handelsgebühren und Slippage stecken bereits im Trade-Netto und werden nicht doppelt abgezogen.

## Auswertung

- **Stichtage** 30/60/90/120 Kalendertage, (A) ab Eval-Start und (B) ab Funded-Start (bedingt auf bestandene Konten).
- **Zustände** (schließen sich aus): noch Eval · Funded ohne Zahlung · mit Zahlung · verloren · Daten fehlen.
  - „ohne Zahlung bis Stichtag“ ist eine **übergreifende** Kennzahl (überschneidet sich mit noch Eval / Funded ohne Zahlung / verloren).
  - Beantragt, aber am Stichtag nicht eingegangen, zählt **nicht** als Zahlung.
- **Fehlende Zukunft** ist unbekannt (nicht 0). Ein früher endgültiger Verlust ist bekannt.
  - Zusätzlich gibt es eine feste Startmenge je Horizont (Fenster vollständig in den Daten, ergebnisunabhängig).
- **Kennzahlen:** Median, P25–P75 (lineares Quantil) und Mittelwert der bei dir angekommenen Summe; Nullkonten zählen mit 0.
- **1.400 USD:** nicht überlappende 30-Tage-Abschnitte 1–4 (ab Eval- bzw. Funded-Start).
  - Je Abschnitt: Trading-PnL, beantragter Betrag, Zahlungseingang nach Split.
  - Zwei aufeinanderfolgende Abschnitte mit jeweils ≥ 1.400 USD werden getrennt gezählt.
- **Beispiele:** B/R0, 1 Tick, ab Eval-Start, Tag 90, beobachtbare Starts.
  - Je P25 / Median / P75 der angekommenen Summe das Konto mit dem nächstliegenden Betrag; bei Gleichstand das früheste Startdatum.
  - Nachtrag nach dem ersten Lauf (mny-…-014155): P25 und Median waren beide 0 und trafen dasselbe Konto. Ein schon gezeigtes Konto wird übersprungen; es gilt das nächstfrühe mit gleichem Abstand. Am Ergebnis ändert das nichts.
  - Nachtrag: Handels-PnL am Auszahlungstag = Tagesergebnis vor Entnahme (die Engine-Tageszeile zieht die Auszahlung schon ab). Betraf nur die PnL-Spalten, nicht Auszahlungen oder Status.
- **Empfindlichkeit:** 1 und 2 Ticks.
  - Stresstest: an 25.06., 31.07. und 20.10. keine Trades. Eval und Funded laufen vollständig neu.
  - Das ist keine Handelsregel.

## Vorwärtstest

- **Stichtag (Freeze):** 2026-12-11 12:00 UTC.
- **Klassen:** bereits für Forschung verwendet · vor dem Freeze vorhanden, für B/R0 unangesehen · echte neue Session nach dem Freeze.
- **Voraussetzungen:**
  - Rohpreise mit ≥ 95 % der Sessionminuten.
  - Vollständige NY-Vortags-Session mit Footprint für das NY-POC-Level.
  - Fehlt etwas → gesperrt mit Grund. Es werden keine POCs und keine Tickreihenfolge erfunden.
- **Ledger:** `artifacts/strategy-research/forward/ledger.json`, jede Session genau einmal.
  - Gleicher Fingerabdruck → unverändert; anderer → abgelehnt.
