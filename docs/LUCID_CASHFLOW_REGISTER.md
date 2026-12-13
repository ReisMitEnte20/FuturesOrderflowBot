# Funded-Cashflow – Vorab-Registrierung (13.12.2026, vor dem ersten Lauf)

Eingefroren in `config/propfirms/lucid-cashflow.json`. Beim Festlegen lag kein Ergebnis dieses Laufs vor.

**Was gerechnet wird:**
- Ein Funded-Konto je Start. Kein Neukauf, kein Reset.
- Strategie B/R0 unverändert, mit den Kandidaten aus `e60-20261211-011303`: 3 MNQ, Market-Einstieg, gleiche Tagessteuerung, DLL 1.200 USD.
- Gerechnet mit den Engine-Regeln (`LucidTraderEngine`, neuer Schalter `fundedOnly`). Das Funded-Konto startet direkt am Funded-Starttag; die Evaluation des jeweiligen Plans entfällt.
- So laufen Flex und Pro auf denselben Tagen.

**Startmengen:**
- **Primär:** alle verschiedenen Funded-Starttage der B/R0-Konten aus `mny-20261211-015000` (1 Tick, ohne Stress).
  - Beide Pläne und beide Slippage-Stufen laufen auf genau diesen Tagen.
  - Ausgewiesen werden sowohl die verschiedenen Tage als auch die Kontozahl (Gewichtung nach Eval-Starts).
- **Sensitivität:** jeder Handelstag als Funded-Start. Diese Starts überlappen und sind keine unabhängigen Fälle.

**Entnahmevarianten:**

| Variante | Regel |
|---|---|
| **A · frühestmöglich maximal** | Sobald alle Vertragsbedingungen erfüllt sind (Tagesende): sofort den zulässigen Höchstbetrag. |
| **B · frühestmöglich kleiner Betrag** | Sobald alle Vertragsbedingungen erfüllt sind: sofort nur den Mindestbetrag 500 USD brutto. |
| **C · erst Puffer aufbauen** | Erst beantragen, wenn nach Auszahlung des Höchstbetrags 1.000 USD **mehr** Abstand zur fixen Verlustgrenze 50.100 bleiben, als der Vertrag verlangt. Flex verlangt 0 → 1.000 USD. Pro verlangt 2.000 (Puffer 52.100) → 3.000 USD. |

**Flex, zwei Lesarten der 2. Auszahlung** (die offizielle Quelle ist unklar, beide werden gerechnet):
- „gesamt“: 50 % von (Kontostand − 50.000). So rechnete der Geldlauf.
- „zyklus“: 50 % des Gewinns seit der letzten Auszahlung.

**Feste Vertragsmechanik:**
- **Flex:** Die MLL wird **beim Antrag** auf 50.100 fixiert. Die Auszahlung senkt den Kontostand. Nach 5 Auszahlungen wird das Konto Live; das wird nicht weiter simuliert, Werte danach gelten als unbekannt.
- **Pro:** Die MLL ist fix, sobald der Tagesschluss 52.100 erreicht. Die DLL wird dann zur LucidScale-DLL (60 % des höchsten EOD-Gewinns). Die Zahl der Auszahlungen bis Live ist nicht dokumentiert und wird nicht begrenzt.
- **Beide:** Eingang = Antrag + 2 Werktage, 90 % Split.

**Ausgewiesen je Plan × Lesart × Variante × Slippage (1/2 Ticks) × Stichtag 30/60/90/120 Tage ab Funded-Start:**
- Konten: bekannt, verloren, noch aktiv, Daten fehlen. Null und unbekannt werden getrennt gezählt.
- Angekommenes Geld: Summe, Median, mittlere 50 %, Mittelwert.
- Konten mit ≥ 1 / ≥ 2 / ≥ 3 / ≥ 4 beantragten Auszahlungen.
- Verluste nach der ersten Auszahlung.
- Puffer (Kontostand − 50.100) direkt nach Auszahlung 1, 2 und 3: Median und Minimum.
- Mittlere überlebte Funded-Tage innerhalb des Beobachtungsfensters.

**Antworten, die vorher festgelegt sind:**
- „Höchster Cashflow“ = höchster Mittelwert bei Tag H auf derselben bekannten Kontomenge. Der Median wird daneben gezeigt.
- „Erhält das Konto am längsten“ = höchster Anteil nicht verlorener Konten bei Tag 120 unter den bekannten.
- Unterschiede unter 1 Konto oder unter 50 USD im Mittel gelten als „gleich“.

**Grenzen:**
- Rückschau auf Daten, auf denen B/R0 entwickelt wurde.
- Wenige verschiedene Funded-Starttage, und die Starts überlappen.
- Die Flex-DLL von 1.200 USD ist eine gewählte Option; offiziell ist kein Betrag genannt.
