# Strategie-Telemetrie (Command Center)

Strukturierte, prüfbare Zustände statt Freitext. Den Vertrag legt `dashboard/src/lib/ccApi.ts` fest; im Backend implementieren ihn
`Services/CommandCenter/CcModels.cs` und `CommandCenterService.cs`.

## Status (eine Zeile je Strategie)

`OFFLINE · INITIALIZING · WARMING_UP · OBSERVING · SHADOW · ARMED · WAITING_FOR_SETUP · SETUP_DETECTED · WAITING_FOR_CONFIRMATION ·
ENTRY_READY · ORDER_PENDING · PARTIALLY_FILLED · IN_POSITION · MANAGING_POSITION · COOLDOWN · DAILY_TARGET_REACHED ·
DAILY_LOSS_LIMIT_REACHED · DATA_STALE · RISK_BLOCKED · ACCOUNT_LOCKED · ERROR · SESSION_CLOSED · RESEARCH_ONLY`

Ableitung (Auszug):

- **B/R0:**

  | Adapterzustand | Status |
  |---|---|
  | Position | `IN_POSITION` |
  | Einstieg läuft | `ORDER_PENDING` |
  | schließt | `MANAGING_POSITION` |
  | gesperrt | `RISK_BLOCKED` |
  | wartet | `WAITING_FOR_SETUP` (Session offen) bzw. `SESSION_CLOSED` |
  | nicht scharf | `OBSERVING` |

  Sonderfälle: Ein Chart-Fehler ergibt `ERROR`, ein veralteter Status ergibt `DATA_STALE`.
- **PULSE:** Geprüft wird in dieser Reihenfolge, die erste zutreffende Zeile gilt:

  | Bedingung | Status |
  |---|---|
  | kein Status, Shadow läuft | `SHADOW` |
  | kein Status, Shadow ohne Daten | `OFFLINE` |
  | Status veraltet | `DATA_STALE` |
  | Fault | `ERROR` |
  | Phase ≠ Flat | `ORDER_PENDING` bzw. `MANAGING_POSITION` |
  | Tagessperre | `RISK_BLOCKED` |
  | Netto ≥ +350 | `DAILY_TARGET_REACHED` |
  | Netto ≤ −250 | `DAILY_LOSS_LIMIT_REACHED` |
  | scharf, außerhalb der Fenster | `SESSION_CLOSED` |
  | scharf, Setup läuft | `WAITING_FOR_CONFIRMATION` |
  | scharf, sonst | `WAITING_FOR_SETUP` |
  | nicht scharf | `OBSERVING` |
- **P1:** Normal `SHADOW`; ist die Diagnose abgebrochen, `ERROR`.
- **PULSE 24:** `RESEARCH_ONLY`.

## Schichten (strikt getrennt)

`atas.process · installed · loaded · started · data.fresh · sim.confirmed · armed · risk.allows · session.allows` (später auch
`signal · order.sent · order.ack · fill`).

Jede Schicht hat die Werte `yes`, `no`, `unknown` oder `n/a`, dazu Detail, Quelle und Alter. Ist die Quelle veraltet, wird jede von
ihr abhängige Schicht `unknown`, nie `yes`.

## Bedingungen

```
id, name, state, actual, expected, op, unit, timeUtc, source, reason, next, required, price
state ∈ PASSED | FAILED | WAITING | UNKNOWN | NOT_APPLICABLE | EXPIRED | BLOCKED
```

Die Zusammenfassung zählt nur Pflichtbedingungen („4 von 6 Bedingungen erfüllt“). **Verboten** sind Wahrscheinlichkeiten,
Konfidenzwerte und „Gedanken“. Ein Test im PULSE-Kern prüft das (Check 28: „keine Wahrscheinlichkeiten“).

### PULSE R5 Guard 125 (`research/atas-pulse-guard/Core/Telemetry.cs`)

| Id | Bedeutung | Pflicht |
|---|---|---|
| `data.fresh` | letzter Trade ≤ 5 s | ja |
| `session.window` | London 08:00–10:54 UK, NY 09:30–11:54 ET; außerhalb „Kein Handelsfenster“, im letzten Fensterschritt „Close-out-Phase“ | ja |
| `profile.poc` | NY-Vortagsprofil 150/150 Minuten, kein Rolltag → POC | ja |
| `data.m1` | M1-Kerzen im Fenster | nein |
| `setup.warmup` | Detektor hat genügend Kerzen | ja |
| `market.distance` | Abstand Preis ↔ POC in Ticks (nur Info) | nein |
| `setup.long` / `setup.short` | Phase des Detektors (Berührung/Rückeroberung bzw. Bruch/Retest) mit Trigger und Ungültigkeit | nein |
| `risk.day` | Trades, Netto, Budget, Sperren | ja |
| `atas.armed` | Freigabe in ATAS (nur Adapter) | ja |

Ist die ATAS-Telemetrie frisch (ab Adapter 1.1.0), stammen die Bedingungen aus ATAS (`source` beginnt mit „ATAS“). Sonst kommen sie
aus dem Backend-Shadow, und eine zusätzliche Zeile `atas.telemetry = EXPIRED` sagt das ausdrücklich.

### B/R0

Die Adapterzustände sind `data.fresh`, `feed`, `chart`, `session.window` und `atas.armed`. Dazu kommen die Schritte des Tages-Traces
der laufenden Session (`erfüllt` → PASSED, `nicht erfüllt` → FAILED, `offen` → WAITING, sonst UNKNOWN). Die Trace-Zeilen sind
nachgerechnet und keine Pflichtbedingungen.

## Entscheidungen (Feed)

`timeUtc, marketTimeUtc (Sprungziel im Chart), strategyId, kind, text, side, price, count (gleiche Meldung zusammengefasst), source, ref`

- `kind` ∈ `session, profile, setup, signal, risk, order, fill, exit, block, system`
- `source` ∈ `atas-sim, atas-observe, shadow, journal`

## Levels

`category`:

- `decision`: entscheidungsrelevant, standardmäßig sichtbar. Dazu gehören POC/Zone, Trigger, Ungültigkeit, Einstieg, Stop und Ziel.
- `analysis`: optional.
- `history`: vergangene Signale.

Levels gelten erst ab `fromUtc` und zeigen nie zukünftige Information.
