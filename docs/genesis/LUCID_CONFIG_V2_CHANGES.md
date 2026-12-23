# Lucid-Konfiguration v2 – Umsetzung der 17 Abweichungen (Stand 2026-12-23)

Grundlage: `docs/genesis/LUCID_RULES_2026-12-23.md`, Abschnitt 2 (A1–A17) und Abschnitt 3 (Q1–Q15).
Nur Simulation. Keine Orders, keine Kontodaten, keine Kaufempfehlung.

## Neue Dateien (versioniert, keine bestehende Datei geändert)

| Datei | Basis | Geänderte Werte |
|---|---|---|
| `config/propfirms/lucidpro-50k.v2-2026-12-23.json` | `lucidpro-50k.json` (unverändert) | `maxPayouts` 99 → 5, `id`, `source`, `note` |
| `config/propfirms/lucidflex-50k.v2-2026-12-23.json` | `lucidflex-50k.json` (FROZEN, unverändert) | `minTradingDays` 3 → 1, `id`, `source`, `note` |

- Das Schema ist identisch: dieselben Schlüssel in derselben Reihenfolge und mit denselben Typen (per Skript geprüft).
  **Nachtrag 2026-12-23 (LucidTraderEngine V2):** Beide v2-Dateien haben am Ende einen neuen Block `v2Rules` (Inaktivität, Haushaltsgrenzen,
  Flex-Add-on-Prozente) für `LucidTraderEngineV2`. Die bisherigen Schlüssel sind in Wert und Bedeutung unverändert; `PropFirmProfile.Load`
  ignoriert den Block. Details: `docs/genesis/LUCID_ENGINE_V2.md`.
  Beide Dateien lädt der vorhandene Loader `PropFirmProfile.Load` (`src/TradingBot.Backtesting/PropFirm/LucidFlexSimulator.cs:17`)
  fehlerfrei.
- Kein Code liest die v2-Dateien automatisch. Alle Lader nennen den Dateinamen fest (`lucidflex-50k.json` oder `lucidpro-50k.json`).
  Bisherige Läufe, Register und Hashes bleiben deshalb unverändert reproduzierbar. Eine v2-Datei wirkt erst, wenn ein **neuer**
  Lauf sie ausdrücklich angibt.
- Nicht angefasst wurden `lucidflex-50k.json`, `lucid-forward.json` (Hash auf `lucidflex-50k.json` bleibt gültig: Git-Blob
  = `776e92d9…`), `alpha3-shadow.json`, `LucidTraderEngine.cs`, `OrderflowV2Service.Forward.cs` und `Shadow.cs`. Auch die
  übrigen `lucid-*.json` wurden nicht geändert.

## Tabelle der 17 Punkte

„Quelle“ verweist auf die Quellen-IDs aus Abschnitt 0 des Regeldokuments. „Code nötig“ heißt: Die Korrektur lässt sich mit den
vorhandenen Config-Schlüsseln nicht ausdrücken. Ein neuer Schlüssel wurde dafür **nicht** erfunden.

| # | Punkt | Alter Wert | Neuer Wert | Quelle | Umgesetzt? (Grund) | Code nötig |
|---|---|---|---|---|---|---|
| A1 | Pro: Anzahl Auszahlungen (`lucidpro-50k.json` `maxPayouts`) | 99 | **5** | LIVE-NEW (OFFIZIELL: „Payout 5“ als letzte Sim-Stufe für Flex, Pro und Direct). P-PAY schweigt dazu | **umgesetzt** in Pro v2. 5 ist eine Obergrenze und nicht garantiert. Ein früherer Live-Übergang nach Ermessen (Q6 S6b) ist nicht modellierbar | nein |
| A2 | Pro: `note` „Anzahl Auszahlungen bis Live nicht dokumentiert“ | veraltete Notiz | Notiz nennt LIVE-NEW / Payout 5 und die offenen Konflikte | LIVE-NEW | **umgesetzt** in Pro v2 (nur Text) | nein |
| A3 | Pro: Auszahlungs-Caps `payoutCaps` | [2000, 2500] | [2000, 2500] (unverändert) | KONFLIKT P-PAY (Caps) gegen P-FUND („No simulated payout caps“), Q2 | **nicht umgesetzt**: offizieller Konflikt. Beibehalten wird die strengere und jüngere Lesart P-PAY (primär S2a). Die Variante „nocap“ wäre technisch ohne neuen Schlüssel möglich, wurde aber nicht angelegt, weil sie keine Korrektur ist | nein (nur für eine Variante) |
| A4 | Pro-Funded-Consistency: Nenner (`consistencyPct` 0,40 und Nenner `cycleNet` in `LucidTraderEngine.cs:448`) | 0,40 / Zyklusgewinn | 0,40 / Zyklusgewinn (unverändert) | KONFLIKT P-PAY (Zyklus) gegen P-CONS („Account Profit“), Q3 | **nicht umgesetzt**: Konflikt. 0,40 ist offiziell. Der Nenner ist fest im Code (FROZEN-Engine) und nicht konfigurierbar | **ja** (Variante S3b „account profit“ braucht einen Code-Schalter) |
| A5 | Pro: LucidScale-DLL (`scaleDllPct`, Aktivierung `>=`, Basis `HighEod − Start`, Untergrenze 1.200 in `LucidTraderEngine.cs:164-165`) | 0,60, Aktivierung ≥ 52.100, Basis max EOD − 50.000 | 0,60 (unverändert) | P-DLL (60 %, „closes above“), P-FUND („60% of Peak EOD Balance“), KONFLIKT der Basis, Q4 | **nicht umgesetzt**: 0,60 ist offiziell und richtig. Aktivierung „>“ statt „≥“ (offiziell, wirkt nur bei exakt 52.100) und Basis-Varianten S4b–S4d liegen im Code. Die Basis ist offiziell ungeklärt | **ja** (Vergleichsoperator und Basis-Varianten nur im Code, FROZEN-Engine) |
| A6 | Flex: Daily Loss Limit `dailyLossLimit` (+ `dailyLossInFunded`) | 1200 / true | 1200 / true (unverändert) | F-EVAL, F-CUST: Option On/Off OFFIZIELL, Betrag NICHT BELEGT, 1.200 nur INOFFIZIELL (U-SOPF), Q9 | **nicht umgesetzt**: Der Betrag ist offiziell nicht belegt, deshalb bleibt der alte Wert als Nutzerannahme stehen. Die Variante „Off“ (`dailyLossLimit: null`) ginge ohne neuen Schlüssel, ist aber keine Korrektur und wurde nicht angelegt | nein |
| A7 | Flex: Mindesthandelstage `minTradingDays` (und `consistencyPct` 0,40) | 3 / 0,40 | **1** / 0,40 | F-EVAL: keine eigene Mindesttage-Regel. „Pass in as few as 3 days with 40% … or 2 days with the 50% … add-on“. F-CONS: Standard 40 % | **teilweise umgesetzt**: `minTradingDays` 3 → 1, weil es offiziell keine Tagesregel gibt. Bei 0,40 **ohne Wirkung**: Bestehen braucht mathematisch ≥ 3 Gewinntage, das prüfen beide Engines (`LucidTraderEngine.cs:363/388`, `LucidFlexSimulator.cs:162`). `consistencyPct` 0,40 bleibt, denn das 50-%-Add-on ist eine Kaufoption und keine Korrektur | **ja**, nur für die Add-on-Variante: Der Cushion (1.500 → 1.560, „not a fixed dollar amount“, Q11) hat keine veröffentlichte Formel und keinen Schlüssel |
| A8 | Flex: Basis der Maximalauszahlung (`maxPayoutPct` 0,50, `maxPayout` 2000) | 0,50 / 2000, Basis „total“ | 0,50 / 2000 (unverändert) | KONFLIKT innerhalb F-PAY: Tabelle „50% of Profit“, Fließtext „50% of their account balance“, Q1 | **nicht umgesetzt**: Konflikt. Die Basis ist kein Config-Schlüssel. Sie wird über die Engine-Option `FlexProfitBase` ("total"/"cycle", `LucidTraderEngine.cs:37/452`) gewählt. Primär laut Regeldokument: S1b „cycle“ (strenger), dazu S1a | **ja** für `LucidFlexSimulator.cs:192` (kennt nur „total“) und für die Variante S1c „balance“. In der Engine sind „total“ und „cycle“ schon vorhanden |
| A9 | Lock der MLL bei Schluss `>=` 52.100 (`LucidTraderEngine.cs:94`, `LucidFlexSimulator.cs:79`, `research/alpha4/prop/sim.py:145`) | ≥ | (unverändert) | F-DD, P-DD: „exceeds“, also > (OFFIZIELL) | **nicht umgesetzt**: Vergleichsoperator im Code, kein Config-Schlüssel. Wirkung an der MLL vernachlässigbar | **ja** |
| A10 | Bestehen der Eval nur am Tagesende (`LucidFlexSimulator.cs:162`) | Tagesschluss | (unverändert) | F-EVAL, P-EVAL: Real-time-Aktivierung (OFFIZIELL) | **nicht umgesetzt**: Logik im Altsimulator. `LucidTraderEngine.cs:363` prüft bereits nach jedem Trade | **ja** (nur Altsimulator) |
| A11 | Inaktivität: 30 Kalendertage ohne Trade mit ≥ 1 USD Netto → Konto gelöscht | nicht modelliert | – | R-INACT (OFFIZIELL). Zählweise am Grenztag offen (Q14) | **nicht umgesetzt**: kein Schlüssel vorhanden, kein Schlüssel erfunden | **ja** (neuer Schlüssel + Engine-Logik) |
| A12 | Live-Übergang schließt alle Sim-Konten; Haushaltsgrenze 5 Funded | nicht modelliert | – | LIVE-NEW, MAXACC (OFFIZIELL; Übergang nach Ermessen) | **nicht umgesetzt**: Mehrkonten-Modell existiert nicht. Der Zeitpunkt nach Ermessen ist nicht simulierbar | **ja** |
| A13 | Flat-Zeit 15:40 ET (`docs/PROP_READINESS_GATES.md:44`) | 15:40 ET | (unverändert) | R-TIMES 16:45 EST gegen F-CUST/P-CUST Session bis 15:45 ET, Q8 | **nicht umgesetzt**: keine Abweichung, 15:40 ET ist konservativ (vor beiden Lesarten). Der offizielle Widerspruch bleibt offen | nein |
| A14 | Hedging-Auslegung in `research/alpha4/prop/lucid_rules.json:158` („gegenläufig im selben Konto erlaubt“) | gegenläufig erlaubt | (unverändert) | R-HEDGE 16.11.2026 (OFFIZIELL): long und short im selben Kontrakt verboten, auch im selben Konto | **nicht umgesetzt**: Das ist eine Altdatei der Vorgänger-Erhebung (Abruf 2026-12-15), kein Profil-Config. Das Regeldokument ändert sie bewusst nicht und ersetzt sie durch seinen Abschnitt 4. Das Feld ist Freitext ohne Rechenwirkung. Für Ein-Positions-Strategien irrelevant | nein (nur Text in einer Research-Datei) |
| A15 | Eval-Preis `lucid-money.json:6` `evalPriceUsd` | null | null (unverändert) | lucidtrading.com HTTP 403, kein offizieller Preis (Q10) | **nicht umgesetzt**: keine Abweichung, `null` ist korrekt. Inoffizielle Preise gehören nicht in die Config | nein |
| A16 | Pro: MLL nach Auszahlung gelockt (`LucidTraderEngine.cs:469`) | gelockt | (unverändert) | P-DD: für Pro nicht genannt (NICHT BELEGT) | **nicht umgesetzt**: Es gibt keine belegte Korrektur. Praktisch wirkungslos, weil eine Auszahlung Stand ≥ 52.600 braucht und die MLL dann schon gelockt ist | nein (wäre nur im Code, FROZEN-Engine) |
| A17 | MLL/DLL gegen offene Verluste (`LtOpenLoss`, `sim.py` MAE) | Varianten vorhanden, konservativ „offen zählt“ | (unverändert) | offiziell nicht geregelt (Q5) | **nicht umgesetzt**: keine Abweichung. Die konservative Variante bleibt | nein |

## Zusammenfassung

- **Umgesetzt (2):** A1 (Pro `maxPayouts` 5) und A2 (Pro-Notiz).
- **Teilweise umgesetzt (1):** A7 (Flex `minTradingDays` 1, bei 40 % ohne Rechenwirkung).
- **Offen wegen offiziellem Konflikt oder fehlendem Beleg (5):** A3, A4, A5, A6, A8. Der alte Wert bleibt jeweils stehen.
- **Keine Abweichung, nichts zu tun (4):** A13, A15, A16, A17.
- **Nur Text in einer Research-Altdatei (1):** A14.
- **Code-Änderung nötig (8):** A4, A5, A7 (Add-on-Cushion), A8, A9, A10, A11, A12. Betroffen sind teilweise die FROZEN-Engine
  `LucidTraderEngine.cs` und der Altsimulator `LucidFlexSimulator.cs`. Eine Engine-Änderung braucht eine eigene Freigabe und eine
  neue Engine-Version. Die FROZEN-Datei darf nicht geändert werden.

## Prüfung (2026-12-23, Worktree `FOB-genesis`, Branch `feature/project-genesis`)

- Python `json.load`: Beide v2-Dateien lassen sich parsen. Schlüssel, Reihenfolge und Typen sind identisch mit dem jeweiligen Original.
- Echter Loader `PropFirmProfile.Load` (Wegwerf-Konsolenprojekt außerhalb des Repos): Beide v2-Dateien laden fehlerfrei. Die Werte
  sind wie erwartet (Pro `MaxPayouts=5`, Flex `MinTradingDays=1`, alles Übrige gleich dem Original).
- `dotnet build`: 0 Fehler. `dotnet test --filter` auf LucidFlexTests, LucidTraderTests, Eval30Tests und CashflowTests: 29 von 29
  bestanden. Der Test `Profile_from_config_matches_the_documented_50k_values` bestätigt die unveränderte FROZEN-Datei.
  Kein vorhandener Test lädt alle Configs oder prüft die v2-Dateien.
