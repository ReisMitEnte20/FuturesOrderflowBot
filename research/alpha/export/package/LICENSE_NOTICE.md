# LICENSE_NOTICE – Nutzungshinweis Marktdaten

Die Dateien unter `data/` (`bars_1m`, `footprint_levels`, `volume_profiles`) sind **Rohmarktdaten**: eigene ATAS-Aufnahmen des CME-Datenstroms
(MNQ) des Kontoinhabers. Für CME-Marktdaten gelten die Bedingungen der CME (Market Data Policy), des Datenanbieters/Brokers und von ATAS.
Eine Weitergabe an Dritte – auch das Hochladen zu einem KI-Dienst – kann eine Redistribution sein.

- **FULL-Paket: nur lokale Nutzung**, bis die Weitergaberechte geprüft und bestätigt sind.
- **SHAREABLE-Paket:** keine Rohmarktdaten. Es enthält Konfiguration, Session-Metadaten, Referenzsignale, simulierte Trades, Kontoergebnisse,
  Studienberichte und den lokalen Runner. Auch Signal- und Tradepreise sind aus Marktdaten abgeleitet; ihre Weitergabe liegt in der
  Verantwortung des Kontoinhabers.

Nicht enthalten: Zugangsdaten, Konto- oder Portfoliokennungen, Broker-/ATAS-Konfiguration, private DLLs, persönliche Daten
(Prüfung beim Bau, nur Zählwerte). Wissenschaftliche Veröffentlichungen sind nur als Metadaten und eigene Kurzbeschreibung enthalten.
