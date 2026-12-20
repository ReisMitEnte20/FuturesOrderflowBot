# ALPHA IV – Literaturübersicht (Literature Discovery)

> **Nachtrag Phase 2 (20.12.2026):** Stand jetzt:
> - 2.060 deduplizierte Bewertungen mit mindestens selbst gelesenem Abstract (1.933 eigene + 127 aus ALPHA II/III).
> - 108 Volltextanalysen: 106 auf Stufe 4, 2 auf Stufe 5. Alle Volltexte waren rechtmäßig frei zugänglich und wurden nicht gespeichert; 3 Abrufe scheiterten.
> - 125 Mechanismen, davon 57 neu (L4-M69–M125).
> - Neue Mechanismen, die auf freien Daten geprüft wurden: N01, N02, N05 (alle verworfen).
>
> Siehe `ALPHA4_PHASE2_RESULTS.md` §7 und `research/alpha4/literature/mechanisms.json`.

Stand: 16.12.2026 · Branch `research/alpha4-autonomous-quant` · nur Research, keine Execution.
Erstellt vom Literatur-Agenten. Alle Zahlen sind aus `F:\FOB-Alpha\alpha4\lit\stats.json`, `reviews.jsonl` und
`mechanisms.json` gezählt. Es gilt strikt: **automatisch gescreent ≠ gelesen**.

## 1. Ehrliche Zählung

### Treffer je Quelle (Rohtreffer vor Dedupe)

| Quelle | Abfragen | Rohtreffer | eindeutige Einträge mit dieser Quelle |
|---|---|---|---|
| Crossref (`query.bibliographic`) | 204 | 40.015 | 30.326 |
| OpenAlex Suche | 45 Kernabfragen | 8.247 | 25.589 (inkl. Chaining/Enrich) |
| OpenAlex Citation Chaining (20 Seeds, cited_by + references) | 56 Seiten | 6.128 + 1.174 | (in OpenAlex enthalten) |
| OpenAlex Einzelabruf (Abstract-Anreicherung per DOI) | ~15.650 | 15.242 | (Anreicherung, kaum neue Titel) |
| arXiv (q-fin) | 204 | 7.233 | 4.869 |
| Semantic Scholar (Bulk) | 40 | 9.284 | 8.822 |
| ALPHA II/III Bestand (`library.jsonl`) | – | 1.883 | 1.868 |

### Bibliothek nach Dedupe (DOI, arXiv-ID, normierter Titel, Erstautor+Jahr+Titel)

- **Eindeutige Einträge: 51.775**
- mit Abstract: 29.582 · mit OA-Link: 19.938
- automatisch gescreent: alle 51.775 (29.582 auf Titel+Abstract, 22.193 nur auf Titel)
- Auto-Relevanz ≥40: 8.833 · ≥50: 5.220 · ≥60: 2.954 (grobes Keyword-Maß, siehe Grenzen)

### Zugriffsstufen (niemals hochgestuft)

| Stufe | Bedeutung | Anzahl | davon von ALPHA IV selbst |
|---|---|---|---|
| 1 | nur gefunden (unvollständige Metadaten) | 936 | – |
| 2 | Metadaten (inkl. Auto-Screening) | 50.409 | – |
| 3 | Abstract selbst gelesen | 389 | **261** (dazu 128 aus ALPHA II/III) |
| 4 | Volltext gelesen | 41 | **41** |
| 5+ | Methodik verstanden / repliziert | 0 | 0 |

- **Eigene Bewertungen ALPHA IV: 302** (`research/alpha4/literature/reviews.jsonl`): 261 Abstracts + 41 Volltexte.
- Zu Stufe 4: Volltexte wurden **abschnittsweise** gelesen (Abstract, Einleitung, Ergebnis-/Schlussteil; Feld
  `fulltext_sections_read`), nicht vollständig. Keine Stufe 5 vergeben: kein Paper wurde nachgerechnet.
- 26 der 302 eigenen Bewertungen sind als `irrelevant` markiert. Das zeigt, wie ungenau das Auto-Screening ist.
- Datenklassen der 302 Bewertungen: B 114 · A 61 · E 37 · D 32 · F 32 · C 26.

## 2. Suchstrategie

1. **16 Familien mit ~230 Abfragen** (`queries.py`): Intraday-Momentum, Mean Reversion, Volatilität/Regime,
   Mikrostruktur/Orderflow, Auction Market Theory/Volumenprofil, Kalender, Makro-Events, Optionen/Gamma,
   Cross-Asset, Index-Futures, Prop/Risiko, ML, Overfitting/Methodik, alternative Features, Citation Chain und
   eine eigene **Contra-Familie** (Replikationen, Negativresultate, „does not survive“, Post-Publikations-Verfall).
2. **Citation Chaining** ab 20 Kernpapieren (z. B. Gao et al. 2018, Moskowitz et al. 2012, Lucca/Moench 2015,
   Moreira/Muir 2017, Corsi 2009, Bailey/López de Prado PBO/DSR): zitierende und zitierte Arbeiten.
3. **Anreicherung**: Abstracts über kostenlose OpenAlex-Einzelabrufe; zuerst für die schon vorhandenen DOIs,
   dann nach Rang.
4. **Screening** (`screen.py`): Relevanz 0–100, Familien-Tags, Datenklasse A–F, `testable_without_ticks`,
   Hinweis auf Negativresultat. Danach eigene Lektüre gezielt nach Familie (SQL-Auswahl über `show.py`).

Datenklassen: A Tick/L1/L2/Aggressor · B Intraday-Minuten Futures/ETF · C Tages-Futures · D Tages-Aktien/ETF ·
E Makro/Optionen/VIX · F Methodik/Simulation/keine Marktdaten.

## 3. Grenzen und Fehlschläge

- **OpenAlex ohne Key**: Tagesbudget 0,10 $ (Suche = 10 Credits). Nur 45 Kernsuchen und das Chaining waren möglich.
  Einen Key hätte es nur mit E-Mail gegeben, was verboten ist. Die Abstract-Anreicherung lief über kostenlose Einzelabrufe.
- **Semantic Scholar**: viele 429-Antworten. Nur 40 Abfragen kamen durch, mit Backoff, ohne Key.
- **arXiv**: viele der kombinierten Abfragen fanden wenig. Die q-fin-Abdeckung ist gut, Journals fehlen dort.
- **Crossref** liefert viele Treffer ohne Abstract und viel Off-topic (Ingenieurwesen, Medizin).
- **Der Auto-Screening-Score sättigt**: viele Off-topic-Arbeiten bekommen trotzdem hohe Werte. Er taugt nur
  zum groben Vorsortieren, nicht als Qualitätsmaß.
- **Paywalls** wurden nicht umgangen. Volltexte gab es nur bei OA (arXiv, MDPI, Econstor, Repositorien).
  Gespeichert wurde nichts, nur eigene Zusammenfassungen.
- **Viele neue SSRN-/Zenodo-Arbeiten (2025/26) sind Einzelautor-Preprints ohne Peer Review.**
  Die Bewertungen markieren das (`publication_status`). Sehr hohe Sharpe-Werte sind dort skeptisch notiert.
- **Dedupe**: Versionen auf SSRN oder in Büchern haben mehrere DOIs. Die Auswahl des Repräsentanten ist jetzt
  deterministisch, und Reviews werden über alle DOIs einer Gruppe zugeordnet. Drei Review-IDs wurden auf den
  Repräsentanten umgeschlüsselt.
- Hindsight wurde nicht direkt aufgerufen. Es gibt nur die Warteschlangen-Datei (siehe §8).

## 4. Familien (Auto-Tags bei Relevanz ≥40, Mehrfachzuordnung)

Volatilität 3.993 · Mikrostruktur 3.403 · Cross-Asset 2.269 · Momentum 2.083 · Kalender 1.733 ·
Index-Futures 1.673 · ML 1.598 · Mean Reversion 1.588 · Prop/Risiko 1.525 · Regime 1.486 · Chain 1.460 ·
Overfitting 1.360 · Optionen 1.216 · Makro 971 · alternative Features 459 · AMT 429 · Contra 346.

## 5. Stärkste Mechanismen (Belege nach eigener Lektüre)

`research/alpha4/literature/mechanisms.json` enthält **68 Mechanismen** (L4-M01 … L4-M68) mit 195
Paper-Verweisen (Belege und Gegenbelege, jeweils mit Zugriffsstufe). Davon sind 17 neu gegenüber ALPHA II/III,
14 teilweise neu und 24 als implementierbar markiert. Teststatus im Endstand (Feld `alpha4_test_status`, laut Koordinator): 11 REJECTED, 1 NOT_TESTABLE, 12 WAITING_FOR_TICKS, 7 aus charge 1 ohne Verwerfungsangabe, 37 OPEN.

Die am besten belegten Mechanismen, die mit unseren Daten testbar sind:
- **Session-Vola-Spillover → Range-Prognose (M03, M20)**: über 40 % der Tagesvola entsteht in Index-Futures
  overnight. Overnight-RV verbessert die Prognose der Tages-RV deutlich (Zhang/Zhao). Die Faustregel
  VIX/√252 schätzt die einseitige Exkursion vom Nasdaq-RTH-Open etwa unverzerrt (Backhaus 2026).
  HAR-CJ/LHAR aus der Klassik (Andersen/Bollerslev/Diebold 2007, Corsi/Renò 2012).
- **Value-Area-Extreme / Failed Auction (M37)**: In einer vorregistrierten Studie auf ES/NQ/ZN/GC steigt die
  Rücklaufquote mit der Zahl der Tests am VA-Rand (Perry 2026). Auf signierten CME-Daten wird Flow ins
  Session-Extrem absorbiert, mittig nicht (Tolusic 2026). Das liegt nah an P0.
- **Fehlausbruchs-Merkmal (M09)**: Auf Nasdaq-100-Futures 1m sinkt die Fortsetzung um 12–24 Prozentpunkte,
  wenn der Kurs in die Range zurückkehrt und die Kerze einen dominanten Docht hat (Castillo Perdomo et al. 2026;
  kurze Stichprobe).
- **Event-Risiko (M22)**: Die Preisanpassung auf Makro-Releases passiert in der ersten Minute, die Vola bleibt
  etwa 15 Minuten erhöht (Ederington/Lee). Vor 9 von 20 Releases gibt es eine Drift ~30 Minuten vorher
  (Kurov et al.).
- **Vola als Zustand statt Richtung (M17, M20)**: ATR-normierte Extension sagt Pfadspanne und RV voraus, aber
  nicht die Richtung (Delgado 2026, ES/NQ). Im FX ist die Richtung auf allen Skalen unvorhersagbar, die Vola
  dagegen gut (AUC 0,87).

## 6. Widersprüche und Negativresultate (wichtig für die Priorisierung)

- **Opening-Range-Breakout**: In einer vorregistrierten Studie mit 225 Zellen auf 9 US-Futures (1m, 2010–2026)
  überlebt keine Variante 25 $ Roundtrip. Die Bruttoedge liegt im Median bei etwa null Ticks, die
  5-min-Range ist am schlechtesten (Fetna 2026). XAU-ORB: −0,03R über 2.457 Trades. Dagegen stehen positive
  Ergebnisse auf QQQ/TQQQ (Zarattini/Aziz; Replikation Demirev 2025, aber assetspezifisch), TORB 2003–13 und
  ein ORB nur an ereignisfreien Freitagen (DSR 0,78 QQQ). Fazit: ORB nur mit Friktionsgate (M59) und
  Random-Anchor-Kontrolle testen.
- **Intraday-Momentum / Noise-Band (M01, M07)**: Die unabhängige Replikation trifft das Original fast exakt
  (Sharpe ~1,3). Sep 2025 bis Aug 2026 ist es aber negativ (Sharpe −0,46; Delgado 2026). Technische
  30-min-Regeln auf S&P verlieren nach 2000 an Wirkung (Schulmeister 2008/09). Das passt zu charge 1.
- **Level-Magnete und runde Zahlen (M37, M40)**: Das nähere Hoch/Tief wird zu 72 % zuerst erreicht. Ein reines
  Distanzmodell sagt 70,5 % voraus, und kein Entry schlägt die Kosten (Tariq 2026). Runde Zahlen haben mehr
  Liquidität, aber keine längere Verweildauer. Die Rückkehr zum Anchored-VWAP in ES ist von +4,4 auf
  +1,3 Prozentpunkte gefallen. Pflicht: Distanz-Nullmodell, Spiegel-Placebo und Bewertung auf jüngsten Daten.
- **Session-Anomalien nach Kosten (M55)**: Overnight-Prämien in Rohstoff-ETFs überleben Holm/SPA und 2 bp
  Kosten nicht.
- **Methodik (M61–M63)**: Nach SPA/RC/PBO gibt es keine profitablen technischen Regeln in US-Futures. 1.000
  Zufallsregeln erreichen in-sample einen höheren Sharpe als alle echten Regeln. Leckage verschiebt
  Backtest-Renditen um 123–506 Prozentpunkte. t-0-Lookahead bei der Vola-Messung.
- **Candlesticks (M66)** und **ML-Richtungsprognosen (M67)**: überwiegend ohne Netto-Evidenz. Viele Arbeiten
  messen nur Accuracy oder Preisniveau-Fehler (Metrik-Falle, M62).

## 7. Neu gegenüber ALPHA II/III

Neu (17) bzw. teilweise neu (14). Abgeglichen wurde mit `docs/alpha4/WHAT_WE_ALREADY_TRIED.md` und der
ALPHA-II/III-Matrix. Schwerpunkte:
- Range-/Vola-Prognose aus London/Overnight als **Ziel und Sizing**, nicht als Richtung (M03, M20, M23).
- Short-only-Opening-Reversal und asymmetrische Erholung nach Abwärtsstößen (M12, M13), mit Vorzeichen getrennt.
- Fehlausbruchs-Mikromuster (M09) und Failed-Auction-Zähler am VA-Rand (M37-Erweiterung).
- KDE-Volumenprofil als Robustheitscheck für den P0-POC (M39). Orderflow-Entropie (M24, Minutenproxy).
- Prop-spezifisch: Tagesverlustlimit und Zeit-Exits (M57, M60). Friktionsgate (M59), Metrik- und
  Pipeline-Fallen (M62, M63).

## 8. Implementierbare Richtungen (24, aus `mechanisms.json`, `implementable_direction=true`)

„Jetzt testbar“ bedeutet: mit MNQ-1m 2026 (London 08–11 UTC + NY), freien NQ/QQQ/VIX-Tages- und
Stundendaten und dem einen Tick-Tag.

| ID | Kurzname | Datenklasse | jetzt testbar | Hinweis | Teststatus (laut Koordinator) |
|---|---|---|---|---|---|
| L4-M01 | Market Intraday Momentum | C | ja | charge 1 getestet; Vola-/News-Konditionierung offen | REJECTED (ALPHA IV charge 1/2) |
| L4-M02 | London-Open-Vorzeichen als Filter | B | ja | | REJECTED (ALPHA IV charge 1/2) |
| L4-M03 | Session-Range-Prognose London→NY | B | ja | stark belegt | OPEN |
| L4-M04 | Gap-Mitte als Magnet bis 11:00 ET | B | ja | charge-1-verwandt (gap fade) | REJECTED (ALPHA IV charge 1/2) |
| L4-M05 | Gap-Continuation-Short | B | ja | charge 1 (gap follow) | REJECTED (ALPHA IV charge 1/2) |
| L4-M09 | Trendregime + Fehlausbruchs-Merkmal | B | ja | neues Merkmal | OPEN |
| L4-M10 | TSMOM als Tages-Bias | C | ja | charge 1 | REJECTED (ALPHA IV charge 1/2) |
| L4-M11 | Intraday-Short-Bias | C | ja | charge 1 | REJECTED (ALPHA IV charge 1/2) |
| L4-M12 | Short-only Opening-Reversal | B | ja | | REJECTED (getestet als H4-C02) |
| L4-M13 | Asymmetrische Erholung nach Abwärtsstößen | B | ja | | REJECTED (getestet als H4-C03) |
| L4-M17 | Vola-Überraschung als Schalter | B | ja | | OPEN |
| L4-M20 | HAR-Semivarianz für Größe/Stop | B | ja | stark belegt (Klassik) | OPEN |
| L4-M22 | Event-Tag-Risikoskalierung | E | ja | öffentlicher Kalender | REJECTED (ALPHA IV charge P, H4-P01/P02) |
| L4-M23 | VIX/VXN/VIX1D als Tagesrisiko | E | ja | charge-1-verwandt (VIX spike) | tested in ALPHA IV charge 1 |
| L4-M24 | Orderflow-Entropie | A | nein (Tickversion) / Minutenproxy ja | | WAITING_FOR_TICKS |
| L4-M37 | VA-Rejection → POC (+Testzähler) | B | ja | P0-nah; Distanz-Nullmodell Pflicht | OPEN |
| L4-M38 | VA-Ausbruch flacher Pullback + Zeit-Exit | B | ja | ORB-Gegenbelege beachten | OPEN |
| L4-M39 | KDE-Volumenprofil | B | ja | Robustheit P0 | OPEN |
| L4-M55 | ETF-Overnight-Sentiment | D | ja | Gegenbeleg (Kosten) | NOT_TESTABLE (nur 3 Sektor-ETFs verfuegbar) |
| L4-M57 | Tagesverlustlimit (Prop) | F | ja | Simulator mit P0-Trades | REJECTED (ALPHA IV charge P, H4-P01/P02) |
| L4-M59 | Friktionsgate | F | ja | Vorab-Gate | OPEN |
| L4-M60 | Zeit-Exits / No-Progress | B | ja | | OPEN |
| L4-M62 | Metrik-Fallen | F | ja | Methodik | OPEN |
| L4-M63 | Pipeline-Biases | F | ja | Methodik | OPEN |

Teststatus laut Koordinator (gerechnet in charge 1/2/P, nicht vom Literatur-Agenten): **verworfen** sind M01,
M02, M04, M05, M06, M10, M11, M12 (als H4-C02), M13 (als H4-C03), M22 und M57 (als H4-P01/P02). **Nicht testbar**
ist M55 (nur 3 Sektor-ETFs). **WAITING_FOR_TICKS** gilt für alle Mikrostruktur-Mechanismen, 12 insgesamt (Familie
micro bzw. Datenklasse A, inkl. M24). Von den 24 implementierbaren sind **11 noch offen**: M03, M09, M17, M20,
M37, M38, M39, M59, M60, M62, M63.

Empfohlene Reihenfolge der offenen Richtungen, Literaturstärke × Testbarkeit (Vorschlag, keine Testergebnisse):
M03/M20 (Range-Ziel und Sizing für P0) → M37 mit Testzähler und Distanz-Nullmodell → M09 (Fehlausbruchs-Merkmal) →
M17 (Vola-Überraschung als Schalter) → M60 (Zeit-Exits) → M39 (KDE-Profil als P0-Robustheit). M38 erst nach dem
Friktionsgate M59, wegen der ORB-Gegenbelege. M62/M63 sind Methodikpflichten für jeden Test.

## 9. Dateien

| Datei | Inhalt |
|---|---|
| `research/alpha4/literature/queries.py` | Familien, Abfragen, Seeds |
| `research/alpha4/literature/harvest.py` | Harvester (resumable, je Modus eigener Checkpoint) |
| `research/alpha4/literature/screen.py` | Auto-Screening |
| `research/alpha4/literature/build_db.py` | Dedupe, Zugriffsstufen, DuckDB/Parquet/JSONL, stats |
| `research/alpha4/literature/show.py`, `add_review.py`, `fetch_fulltext.py` | Lektüre-Werkzeuge (Volltext nur im Speicher) |
| `research/alpha4/literature/library_meta.jsonl.gz` | 51.775 Einträge ohne Abstracts (6,3 MB) |
| `research/alpha4/literature/reviews.jsonl` | 302 eigene Bewertungen |
| `research/alpha4/literature/mechanisms.json` | 68 Mechanismen mit Paper-Mapping |
| `F:\FOB-Alpha\alpha4\lit\library.duckdb` / `library.parquet` / `library_full.jsonl.gz` | Vollbibliothek inkl. Abstracts (nicht im Repo) |
| `F:\FOB-Alpha\alpha4\lit\stats.json` | Zählungen |
| `F:\FOB-Alpha\alpha4\lit\hindsight_queue.jsonl` | 119 Einträge (50 Paper, 68 Mechanismen, 1 Zusammenfassung) |
| `F:\FOB-Alpha\alpha4\lit\raw\` | Rohantworten je Quelle (Metadaten, keine Volltexte) |
