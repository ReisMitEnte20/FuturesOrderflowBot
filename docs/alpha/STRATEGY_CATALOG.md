# PROJECT ALPHA – Strategiekatalog

Stand 2026-12-13. Vollständiger Bestand früherer Arbeit (120 Varianten, 23 Familien, Quelle je Eintrag): [RESEARCH_INVENTORY.md](RESEARCH_INVENTORY.md),
maschinenlesbar `research/alpha/inventory/strategies.json`; Lücken: [RESEARCH_GAPS.md](RESEARCH_GAPS.md).
Status früherer Varianten: 5 Referenz · 98 verworfen · 6 offen · 6 blockiert durch Daten · 3 ohne Trades · 2 Kandidat (beide nur auf Tickdaten/1 Session).

## Familien in der gemeinsamen Engine (`AlphaSpec.Strategy`)

| Familie | Signal (unverändert aus `Br0Core`) | Status |
|---|---|---|
| `v1` NY POC Reaction V1 | Reaktion am NY-Volumen-POC des Vortags (Berührung + Rückeroberung bzw. Durchbruch + gehaltener Rücktest), Entscheidung am 1m-Schluss | Referenz, positiv (142 / 3.849,50) |
| `oipp` Opening Impulse Pullback | Eröffnungsimpuls → Rücksetzer → Bestätigungskerze, ohne Deltafilter | Referenz, klein (34 / 852) |
| `br0` B/R0 | V1 + OIP-P, OIP-P nur vor V1-Einstieg, max. 1 Position | **installierte Demo-Strategie**, Benchmark (172 / 4.386) |

## Ausführungsraum je Familie (alle Studien gemeinsam)

Richtung beide/Long/Short (vor der Positionslogik) · Session beide/London/NY · Stop strukturell / fest 12–200 Roh-Ticks / ATR14 × 0,5–3 (je Richtung getrennt möglich) ·
Ziel R 0,5–5 / fest 20–300 Ticks / ohne · Break-even ab 0,5–2R (+ Offset) · Zeitlimit 10–150 min · max. Trades/Tag · 1–20 MNQ fest oder R1-Risikobudget 100–1.000 USD ·
Lucid Flex (mit/ohne DLL) / Pro. Ganze Kontrakte, kein Martingale, kein Aufstocken, keine Größenerhöhung nach Verlusten.

## Ergebnisse (Details: [EVALUATION_RESULTS.md](EVALUATION_RESULTS.md))

| Frage | Antwort |
|---|---|
| Besser als B/R0? | Nein – keine Variante besteht die registrierten Kriterien belastbar. |
| Long vs. Short | Short stärker in allen Familien, nach Holm nicht signifikant. |
| Stop/Ziel | Strukturstop/2R bleibt; ATR 2,2–3× mit 2–5R ist die einzige wiederkehrende Region (Hypothese für den Vorwärtstest). |
| Größe | V1 4–5 MNQ formaler Kandidat ggü. V1 3 MNQ, aber nicht besser als B/R0 3 MNQ; B/R0-Größen nicht robust. |

## Neue Familien aus der Literatur (ALPHA-004)

37 Mechanismen aus 136 bewerteten Arbeiten ([PAPER_LIBRARY.md](PAPER_LIBRARY.md), `research/alpha/papers/mechanisms.json`); Informationsgehalt-Tests:
[ALPHA-004_MECHANISMS.md](ALPHA-004_MECHANISMS.md). Eine neue Familie wird erst in die Engine aufgenommen, wenn ihr Mechanismus den Informationstest nach Holm besteht
(keine Umbenennung bestehender Ideen).

## Persönliche Orderflow-Strategie (eigener Forschungszweig)

Sequenz: POI → Reaktion → Pullback → Absorption → Delta-Flip → Fortsetzung. **Status: blockiert durch Daten.** Echte 4RxV/Absorption braucht Tick-Reihenfolge
und Aggressor je Trade; vorhanden ist nur 1m-Footprint (eine Session mit echten Ticks). Eine 1m-Footprint-Annäherung ist möglich, wäre aber eine andere Strategie und
wird nicht als „die“ Strategie bewertet. Voraussetzung: mehrere Wochen Tick-Aufnahmen (Recorder läuft, `D:\FOB-Ticks`), danach eigene registrierte Studie.
