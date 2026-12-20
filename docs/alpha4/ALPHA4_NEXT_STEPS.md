# ALPHA IV – Nächste Schritte (priorisiert)

> **Nachtrag Phase 2 (20.12.2026):** Priorität nach Charge 3:
> 1. Forward-Daten ab 14.12.2026 erst nach dem Freeze-Ende auswerten, nur als echte Forward-Prüfung von P0/P1.
> 2. Eine längere 1m-Historie (freie Quelle, nicht gekauft) für einen Retest von H4-N03 Vola-Überraschung suchen.
> 3. V1 lässt sich nur mit historischen Footprint- oder Tickdaten unabhängig prüfen; die wären kostenpflichtig und brauchen eine Nutzerentscheidung.
> 4. Das Jump-Modell als Regimefilter für P0 vorregistrieren (explorativ). Den Teststärke-Check mit eingepflanztem Signal in die Pipeline aufnehmen.
> 5. Keine weiteren P0-Exit- oder Sizing-Varianten auf 2026, denn die Forschungshistorie ist verbraucht.

Grundsatz: P0 bleibt Referenz. Neue Handelslogik wird erst nach separater Freigabe installiert. Es gibt keine Orders und keinen Broker.

| # | Schritt | Warum | Aufwand | Freigabe nötig? |
|---|---|---|---|---|
| 1 | **Forward-Shadow-Lauf für P0/P1 tatsächlich starten** (`FOB_SHADOW_FORWARD_DIR` setzen, NY-Vortagsprofil bereitstellen) | einziger unvoreingenommener Test; aktuell 0 auswertbare Forward-Tage | klein | ja (Betrieb) |
| 2 | **Echte MNQ-Ticks (Klasse A) beschaffen bzw. Data-Engine-Jahreslauf** | alle Mikrostruktur-Mechanismen (OFI, VPIN, Absorption, 4RxV) warten darauf; aktuell 1 Tag PARTIAL | mittel | ja (Datenbezug/Lizenz) |
| 3 | P0-Zeit-Exit (L4-M38/M60) und Range-Ziel (L4-M03) als Charge P2 vorregistrieren und explorativ rechnen | einzige Literaturideen mit direktem P0-Bezug, die noch offen sind; braucht Preispfad je Trade aus den 1m-Kerzen | mittel | nein |
| 4 | L4-M17 (Vola-Überraschung als Schalter) auf NQ 1m vorregistrieren | letzter offener Richtungs-Mechanismus, testbar mit freien Daten | klein | nein |
| 5 | Lucid-Regelklärung K1–K12 (Auszahlungsbasis Flex, Pro-Grenzen, Pro-Consistency-Nenner) | Funded-Ergebnis schwankt je Variante zwischen 0 und 828 USD Mittel; Nachricht an Lucid nur durch den Nutzer | klein | ja (Nutzer schreibt selbst) |
| 6 | Weitere Sektor-ETFs laden (XLF, XLE, XLV, XLY, XLP, XLI, XLB, XLU, XLRE, XLC) | L4-M55 aktuell INSUFFICIENT_DATA | klein | nein |
| 7 | Statement-Uhrzeiten FOMC vor 2013 verifizieren; Pressekonferenz-Termine 2011–12 (12:30 ET?) | Voraussetzung für einen Intraday-FOMC-Test | klein | nein |
| 8 | MES-Tickdatei (`MESM26-CME.scid`, 2,16 GB, Dez 2025–Jun 2026) als Klasse-A-Proxy prüfen | echte Ticks, aber MES statt MNQ; nur Mikrostruktur-Methodik | mittel | nein (nur lesen) |

**Nicht empfohlen:** weitere Parameter auf P0 oder den 2026-Sessions zu suchen, ML auf ca. 170 Trades, und das Wiederaufnehmen verworfener Kalender-/Momentum-Effekte ohne neue Daten.
