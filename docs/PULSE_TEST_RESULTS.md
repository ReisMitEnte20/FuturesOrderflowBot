# PULSE R5 Guard 125 – Testergebnisse

Stand 22.12.2026. Jede Zeile ist nach Prüftiefe gekennzeichnet:

- **P** = programmiert
- **A** = automatisch getestet
- **M** = mit echten Marktdaten geprüft
- **ATAS** = in ATAS bestätigt
- **offen** = noch nicht bestätigt

| Prüfung | Ergebnis | Tiefe |
|---|---|---|
| Kern-Checks 1–18 (Codex) + 19–28 (1.1.0: Halt-Latch, Fault-Reset, Rolltag, Tagessperre, Begründungen, Telemetrie, keine Wahrscheinlichkeiten) | 28/28 OK | A |
| Build gegen ATAS-Bibliotheken, Byte-Load, Konstruktor | OK, SHA256 `A79B7D4F…8BFA1B8` | A |
| Parität 1.1.0 ↔ Studie, Slippage 1/2/3 Ticks | 106/106, 107/107, 107/107 identisch, 0 Abweichungen | M (historische M1-Footprints) |
| Parität Codex 1.0.0 ↔ Studie | 107/107 + 2 zusätzliche Trades am Rolltag 16.03.2026 | M |
| Unabhängige Studien-Reproduktion | Guard-125 (2 Ticks): 107 Trades / 3449,50 USD / DD 701 USD | M |
| ATAS-Adapter 1.0.0 geladen und gestartet (22.12. 03:54–04:01Z) | started, MNQH7, POC 27 630,00 (= eigene Tick-Rekonstruktion vom 18.12.), Blocker „ATAS Sim / Freigabe prüfen“, nicht scharf | ATAS (nur Beobachtung) |
| Adapter 1.1.0 in ATAS | nicht installiert | offen |
| Sim-Order, Fill, Schutzorders, OCO, Ausstieg | keine Testorder (ohne Freigabe verboten) | offen |
| Backend-Shadow auf Recorder-Daten 22.12. | 2 036 238 Ticks → 1154 M1, POC 28 032,00 aus NY 21.12. (150/150), 0 Signale, 0 Trades | M (Forward-Tag; nur Technik, keine Strategiebewertung) |
| MarketHub: Tagesdatei + überlappende Teile, wachsende Datei, halbe Zeile, Lücke > 60 s, gelöschte Teile, keine Daten | 6/6 | A |
| Recorder-Merge löscht offene Live-Datei nicht mehr | Regressionstest schlägt ohne Fix fehl, mit Fix grün | A (+ Fehlerbild in Echt beobachtet) |
| Gesamt-Testsuite | 1400/1400 grün | A |

Daten ab 14.12.2026 sind Forward-Daten. Sie wurden nur technisch genutzt (Datenqualität, Parität, Telemetrie) und nie zur Bewertung
der Strategie.
