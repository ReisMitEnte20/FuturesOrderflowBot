# Studie 41 – Version 2 (Fehlerbehebung vor jedem Ergebnis)

Version STUDY41-v2. Es gelten alle Regeln aus `STUDY41_PROTOKOLL.md` (v1) unverändert. Die Sperrdatei von v1 bleibt als Nachweis bestehen.

## Grund

- Der erste DEV-Lauf mit v1 brach am ersten Handelstag mit Signal ab. `day_trades` las den z-Wert für das Trade-Protokoll mit dem Sekunden-Index statt dem Minuten-Index (IndexError).
- Bis dahin war kein Trade berechnet. Es gab keine Rendite und keine Kennzahl. Geschrieben waren nur die ersten 5 DEV-Tage ohne Beta-Vorlauf, also ohne Trades. Diese Dateien wurden gelöscht, damit v2 vollständig neu läuft.

## Änderungen

- **`study41.py`:** z-Wert im Trade-Protokoll mit dem Minuten-Index; Sperrdatei `STUDY41_PROTOKOLL_v2.lock.json`.
- **`test_study41.py`:** neuer Integrationstest für `day_trades`. Er prüft:
  - Minuten-Index
  - Füllung im Trade der nächsten Sekunde
  - Paar-PnL und Größe
  - dass Ein- und Ausstieg auf vollen Minuten liegen
- Handelsregeln, Schwellen, Gate und VAL-Bedingung sind unverändert.
