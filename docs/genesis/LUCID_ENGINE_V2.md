# LucidTraderEngine V2 – Regelkorrekturen A1–A17 (Stand 2026-12-23)

Nur Research und Simulation. Keine Orders, kein Live-Handel, keine Broker- oder Kontoverbindung, keine Kaufempfehlung.

Grundlage: `docs/genesis/LUCID_RULES_2026-12-23.md` (offizielle Regeln, Quellen-IDs in Abschnitt 0, Konflikte Q1–Q15) und
`docs/genesis/LUCID_CONFIG_V2_CHANGES.md` (Tabelle A1–A17). Freigabe: Direktive 05 (Astra), „acht erforderliche Lucid-Codeänderungen
innerhalb einer separat versionierten LucidTraderEngine V2“.

## 1. Was gebaut wurde

| Datei | Inhalt |
|---|---|
| `src/TradingBot.Backtesting/PropFirm/LucidTraderEngineV2.cs` (neu) | `LucidTraderEngineV2.Run` (Kopie der V1-Logik plus Korrekturen), Szenario-Record `LucidV2Rules`, Regelwerte `LtV2Params`, Ergebnis `LtV2Result`, Haushaltsmodell `LucidHouseholdV2` (A12). Version `LucidTraderEngineV2/2026-12-23` |
| `config/propfirms/lucidflex-50k.v2-2026-12-23.json`, `lucidpro-50k.v2-2026-12-23.json` | **nur neuer Block `v2Rules`** angehängt (Inaktivität, Haushaltsgrenzen, Flex-Add-on-Prozente). Alle bisherigen Schlüssel unverändert in Wert und Bedeutung; `PropFirmProfile.Load` ignoriert den Block |
| `tests/TradingBot.Tests/Research/LucidEngineV2Tests.cs` (neu) | 37 Regressionstests (Abschnitt 4) |

**Unverändert (byte-identisch, per `git diff` geprüft):** `LucidTraderEngine.cs` (V1, FROZEN), `LucidFlexSimulator.cs` (Altsimulator,
enthält auch `PropFirmProfile`), `OrderflowV2Service.Forward.cs`, `OrderflowV2Service.Shadow.cs`, `lucid-forward.json`, `alpha3-shadow.json`,
`lucidflex-50k.json`, `lucidpro-50k.json` und alle bisherigen Laufausgaben. Kein bestehender Aufrufer nutzt V2; bisherige Läufe bleiben
reproduzierbar. Alle bestehenden Tests laufen unverändert.

### Aufbau

- V2 verwendet die öffentlichen Typen von V1 (`LtTrade`, `LtConfig`, `LtResult`, `LtDay`, `LtEvent`, `LtPayout`, …) und die V1-Größenberechnung
  `LucidTraderEngine.Size` unverändert. Das V1-Ergebnis steckt unverändert in `LtV2Result.Core`; neu sind `EvalPassAt`, `EvalPassTradeId`,
  `InactiveOn`, `InactivePhase`, `MllLockDayEval/Funded`, `ScaleDllActiveFrom`, Intervall-Indizes für A12 und `Flags`.
- **Konflikt-Szenarien haben keinen Standardwert.** `LucidV2Rules(FlexPayoutBase, ProConsistencyDenominator, ScaleDllBase, Inactivity, Params, …)`
  verlangt Q1, Q3, Q4 und Q14 ausdrücklich. Die Engine bevorzugt keine Lesart. Die Kennung `LucidV2Rules.Scenario`
  (z. B. `S1b·S3a·S4a·S14a·AddOn-off·lock>·scale>·nofloor·pass-rt`) gehört in jedes Register.
- Standardwerte gibt es nur für **belegte** Korrekturen: `LockStrictlyAbove = true` (A9), `ScaleDllStrictlyAbove = true` (A5),
  `ScaleDllFixedFloor = false` (A5, P-DLL „replaced“), `PassTiming = Realtime` (A10), `PayoutMllGuard = true` (Verhaltensannahme, siehe A8).
- `LucidV2Rules.V1Compatible(config)` schaltet alles auf V1 zurück (≥-Vergleiche, Untergrenze 1.200, Bestehen am Tagesschluss, keine
  Inaktivität, kein Guard). Damit rechnet V2 **exakt** wie V1 (Test mit 3.360 Läufen, JSON-identisch).
- Szenario-Matrix für Forschungsläufe: Q1 {S1a, S1b, S1c} × Q3 {S3a, S3b} × Q4 {S4a, S4b, S4c, S4d} × Q14 {S14a, S14b} × Add-on {aus, S11a, S11b}.
  Flex-Läufe brauchen nur Q1/Q14/Add-on, Pro-Läufe nur Q3/Q4/Q14; die übrigen Achsen wirken dort nicht.

## 2. Szenario-Optionen (Konflikte ohne bevorzugte Lesart)

| Konflikt | Option in `LucidV2Rules` | Varianten | Beleg für eine Lesart |
|---|---|---|---|
| Q1 Flex-Auszahlungsbasis (F-PAY) | `FlexPayoutBase` | `S1a_Total`, `S1b_Cycle`, `S1c_Balance` | keiner (Widerspruch im selben Artikel) |
| Q3 Pro-Consistency-Nenner (P-PAY ↔ P-CONS) | `ProConsistencyDenominator` | `S3a_Cycle`, `S3b_Account` | keiner |
| Q4 LucidScale-DLL-Basis (P-DLL ↔ P-FUND) | `ScaleDllBase` | `S4a_PeakMinusStart`, `S4b_PeakMinusTrail`, `S4c_PeakBalance`, `S4d_PeakMinusStartResetAfterPayout` | keiner |
| Q14 Inaktivität, Grenztag (R-INACT) | `Inactivity` | `Off`, `S14a_TradeByDayNMinus1`, `S14b_TradeByDayN` | keiner |
| Q11 Flex-50-%-Cushion (F-CONS) | `FlexAddOn` | `None`, `S11a_Pct50`, `S11b_CushionSensitivity` | 50 % belegt; Cushion-Formel NICHT BELEGT |
| Q5 offene Verluste | `LtConfig.OpenLoss` (V1, unverändert) | `Realized`, `OpenSure`, `OpenMax`, `RawMae` | keiner |

Das Regeldokument nennt jeweils eine „primäre“ (strengere) Lesart. Das ist eine Vorsichtsregel, kein Beleg. V2 übernimmt sie deshalb nicht
als Standard.

## 3. Die 17 Abweichungen

Legende Status: **V2** = in LucidTraderEngine V2 umgesetzt · **Config** = über die v2-Profile (ohne Code) · **keine Änderung** = keine
belegte Korrektur oder keine Abweichung. Testergebnis = tatsächlicher Lauf vom 2026-12-23 (Abschnitt 5).

### A1 – Pro: Anzahl Auszahlungen
- **Alte Regel:** `lucidpro-50k.json` `maxPayouts` 99 (praktisch unbegrenzt).
- **Neue Regel:** höchstens 5 Sim-Auszahlungen, danach Live-Review-Pool (nicht garantiert).
- **Quelle:** LIVE-NEW (P-PAY schweigt). **Kontotyp:** Pro.
- **Auswirkung:** Pro-Cashflow endet nach Payout 5; Langläufe werden nicht mehr überschätzt.
- **Implementierungsstatus:** Config (`lucidpro-50k.v2-2026-12-23.json` `maxPayouts` 5, schon vor V2). V2 übernimmt die V1-Abbruchlogik
  (`LucidTraderEngineV2.cs:602`, Status `Live`).
- **Beispielrechnung:** 5. Auszahlung am Tag T → Funded-Simulation endet am Tag T, Status „5 Auszahlungen → Live (nicht simuliert)“.
- **Testergebnis:** `V2_profiles_load_unchanged_core_values_and_the_new_v2Rules_block` (Pro v2 `MaxPayouts == 5`) – bestanden.

### A2 – Pro: veraltete Notiz
- **Alte Regel:** `note` „Anzahl Auszahlungen bis Live nicht dokumentiert“. **Neue Regel:** Notiz nennt LIVE-NEW / Payout 5.
- **Quelle:** LIVE-NEW. **Kontotyp:** Pro. **Auswirkung:** nur Text.
- **Implementierungsstatus:** Config (schon vor V2). **Beispielrechnung:** entfällt. **Testergebnis:** entfällt (kein Rechenwert).

### A3 – Pro: Auszahlungs-Caps
- **Alte Regel:** `payoutCaps` [2.000, 2.500]. **Neue Regel:** unverändert; Konflikt Q2 (P-PAY Caps ↔ P-FUND „No simulated payout caps“).
- **Quelle:** P-PAY, P-FUND. **Kontotyp:** Pro.
- **Auswirkung:** Ohne Caps wären Auszahlungen ab Stand > 54.100 höher.
- **Implementierungsstatus:** keine Änderung (keine Code-Korrektur nötig). Die Variante S2b „nocap“ ist ohne Code möglich, indem ein
  Forschungslauf `payoutCaps` auf einen sehr großen Wert setzt; sie ist **nicht** angelegt, weil sie keine Korrektur ist.
- **Beispielrechnung:** Stand 55.000, 1. Auszahlung: S2a min(2.000; 55.000 − 52.100) = 2.000; S2b 2.900.
- **Testergebnis:** indirekt in `A4_cycle_two_account_profit_denominator_allows_an_earlier_payout` (Cap 2.500 der 2. Auszahlung greift nicht, 1.400) – bestanden.

### A4 – Pro-Funded-Consistency: Nenner (Code)
- **Alte Regel:** bester Zyklustag ≤ 0,40 × **Zyklusgewinn** (fest in V1).
- **Neue Regel:** zwei Szenarien. S3a Nenner = Zyklusgewinn (P-PAY). S3b Nenner = Kontogewinn = Stand − 50.000 nach früheren
  Auszahlungen (P-CONS „Account Profit“). Zähler in beiden: bester Tag des laufenden Zyklus (Reset nach Auszahlung ist offiziell, P-PAY).
  Ob P-CONS ausgezahlte Beträge im „Account Profit“ mitzählt, ist NICHT BELEGT; V2 nimmt den sichtbaren Kontostand.
- **Quelle:** P-PAY, P-CONS, Q3. **Kontotyp:** Pro.
- **Auswirkung:** Im 1. Zyklus identisch. Ab dem 2. Zyklus erlaubt S3b frühere Auszahlungen.
- **Implementierungsstatus:** V2 (`LucidTraderEngineV2.cs:557`, Option `ProConsistencyDenominator`).
- **Beispielrechnung:** Zyklus 1: +1.200, +1.200, +600 → 3.000; 1.200 ≤ 0,4 × 3.000 = 1.200 → Auszahlung min(2.000; 53.000 − 52.100) = 900
  (Stand 52.100). Mit +1.200,01: 1.200,01 > 1.200,004 → keine. Zyklus 2: +1.400 → Stand 53.500. S3b: 1.400 ≤ 0,4 × 3.500 = 1.400 → Auszahlung
  min(2.500; 1.400) = 1.400. S3a: 1.400 ≤ 0,4 × 1.400 = 560? nein. Mit +1.400,01 auch S3b nein (1.400,01 > 1.400,004).
- **Testergebnis:** `A4_cycle_one_is_identical_in_both_readings_with_boundary_at_exactly_40_percent`, `A4_cycle_two_account_profit_denominator_allows_an_earlier_payout` – bestanden.

### A5 – Pro: LucidScale-DLL (Code)
- **Alte Regel:** aktiv bei Tagesschluss-Hoch **≥** 52.100; DLL = max(1.200; 0,6 × (Hoch − 50.000)).
- **Neue Regel:** aktiv erst bei Schluss **> 52.100** („closes above“, belegt → Standard). Basis als Szenario S4a–S4d (Q4). Die
  Untergrenze 1.200 ist eine Repo-Annahme; offiziell wird die feste DLL „replaced“ → Standard ohne Untergrenze (`ScaleDllFixedFloor = false`),
  mit Untergrenze nur als V1-Kompatibilität. Wirkung von Auszahlungen: nur S4d setzt das Maximum zurück (Annahme: Neustart beim Stand nach
  der Auszahlung). Gilt nur im Funded (wie V1; P-EVAL nennt nur 1.200).
- **Quelle:** P-DLL, P-FUND, Q4. **Kontotyp:** Pro.
- **Auswirkung:** Aktivierung nur bei exakt 52.100 verschieden. Basis-Varianten ändern die DLL stark (S4b strenger, S4c faktisch keine DLL).
- **Implementierungsstatus:** V2 (`FundedDllAmount`, `LucidTraderEngineV2.cs:195`).
- **Beispielrechnung:** Schluss genau 52.100: V1 DLL 1.260 (Level 50.840), V2 1.200 (Level 50.900). Schluss 52.100,01: V2 S4a
  round(0,6 × 2.100,01; 2) = 1.260,01. Höchster Schluss 54.000: S4a 2.400, S4b 1.140 (mit Untergrenze 1.200), S4c 32.400, S4d ohne Auszahlung
  2.400. S4d nach Auszahlung (4 × +800, Auszahlung 1.100 bei 53.200 → 52.100): S4a 0,6 × 3.200 = 1.920, S4d 0,6 × 2.100 = 1.260.
- **Testergebnis:** `A5_scale_dll_activates_only_when_the_close_is_above_52100`, `A5_scale_dll_base_scenarios_for_peak_close_54000` (5 Fälle),
  `A5_S4d_restarts_the_peak_after_a_payout` – bestanden.

### A6 – Flex: DLL-Betrag
- **Alte Regel:** `dailyLossLimit` 1.200, `dailyLossInFunded` true. **Neue Regel:** unverändert; Betrag offiziell NICHT BELEGT (nur
  inoffiziell 1.200), Option On/Off offiziell (Q9: S9a Off, S9b 1.200).
- **Quelle:** F-EVAL, F-CUST, U-SOPF. **Kontotyp:** Flex.
- **Auswirkung:** Variante Off erlaubt größere Tagesverluste.
- **Implementierungsstatus:** keine Änderung. Variante Off ohne Code möglich (`profile with { DailyLossLimit = null }`), nicht als Datei angelegt.
- **Beispielrechnung:** Tagesstart 51.000: S9b Sperre bei 49.800; S9a keine Tagessperre, nur MLL.
- **Testergebnis:** entfällt (keine Korrektur).

### A7 – Flex: Mindesthandelstage und 50-%-Add-on (Code nur für das Add-on)
- **Alte Regel:** `minTradingDays` 3, `consistencyPct` 0,40, kein Add-on.
- **Neue Regel:** `minTradingDays` 1 (Config, schon vor V2). Add-on als Szenario: S11a = 50 % (veröffentlicht). S11b = 52 % nur als
  Sensitivität aus dem Beispiel 1.560 / 3.000. Die Cushion-Formel ist **NICHT BELEGT** („not a fixed dollar amount“). Ob der Cushion
  prozentual oder anders wirkt, ist unbekannt; S11b setzt ein Flag mit diesem Hinweis. Für Pro wird das Add-on abgelehnt.
- **Quelle:** F-EVAL, F-CONS, F-CUST, Q11. **Kontotyp:** Flex (Evaluation).
- **Auswirkung:** Mit 50 % ist Bestehen ab 2 Gewinntagen möglich (mit 40 % ab 3).
- **Implementierungsstatus:** V2 teilweise: S11a umgesetzt; S11b nur Sensitivität; echte Cushion-Formel nicht umsetzbar
  (`EffectiveProfile`, `LucidTraderEngineV2.cs:389`; Prozentwerte aus `v2Rules`).
- **Beispielrechnung:** +1.500, +1.500: 40 % → erforderlich 1.500 / 0,4 = 3.750 → nicht bestanden; S11a → 1.500 / 0,5 = 3.000 → bestanden am
  2. Tag. +1.500,01 / +1.499,99 → erforderlich 3.000,02 → nicht bestanden. S11b: +1.560, +1.440 → 1.560 / 0,52 = 3.000 → bestanden (S11a nicht);
  +1.560,01 / +1.439,99 → nicht bestanden.
- **Testergebnis:** `A7_addon_50_percent_allows_passing_in_two_days`, `A7_S11b_cushion_is_only_a_sensitivity_from_the_1560_example`,
  `A7_addon_is_rejected_for_pro_and_without_a_configured_percentage` – bestanden.

### A8 – Flex: Basis der Maximalauszahlung (Code)
- **Alte Regel:** V1 kennt `total` und `cycle` (`LtConfig.FlexProfitBase`), der Altsimulator nur `total`.
- **Neue Regel:** drei Szenarien (Q1): S1a 0,5 × Gesamtgewinn, S1b 0,5 × min(Gesamt; Zyklus), S1c 0,5 × Kontostand; jeweils Cap 2.000. In V2
  wählt `LucidV2Rules.FlexPayoutBase` die Basis; `LtConfig.FlexProfitBase` gilt nur im V1-Kompatibilitätsmodus.
  Verhaltensannahme (keine Regelquelle): Ein Antrag, der den Stand sofort auf oder unter die gelockte MLL 50.100 drückt, wird nicht
  gestellt (`PayoutMllGuard`). Das tritt nur in S1c auf; der Fall wird als Flag `PAYOUT_WOULD_BREACH_MLL` ausgewiesen.
- **Quelle:** F-PAY, Q1. **Kontotyp:** Flex (Funded).
- **Auswirkung:** Ab der 2. Auszahlung große Unterschiede.
- **Implementierungsstatus:** V2 (`LucidTraderEngineV2.cs:565`). Der Altsimulator `LucidFlexSimulator.cs` bleibt unverändert (nur `total`);
  Forschung mit S1b/S1c nutzt V2.
- **Beispielrechnung (Regeldokument Q1):** 5 × +800 → Auszahlung 1 = 2.000 (54.000 → 52.000). 5 × +200 → 53.000. S1a 1.500 (→ 51.500), S1b 500
  (→ 52.500), S1c 2.000 (→ 51.000). Guard: 5 × +420 = 52.100, S1c 2.000 → 50.100 ≤ 50.100 → kein Antrag (S1a zahlt 1.050). 5 × +420,01 →
  50.100,05 → S1c zahlt 2.000.
- **Testergebnis:** `A8_flex_payout_base_matches_the_rules_document_example` (3 Fälle), `A8_V1_engine_is_unchanged_for_total_and_cycle`,
  `A8_S1c_payout_that_would_reach_the_locked_mll_is_not_requested` – bestanden.

### A9 – MLL-Lock „exceeds“ (Code)
- **Alte Regel:** Lock bei Tagesschluss-Hoch **≥** 52.100 (V1, Altsimulator, `sim.py`).
- **Neue Regel:** Lock erst bei Schluss **> 52.100** (belegt → Standard).
- **Quelle:** F-DD, P-DD. **Kontotyp:** beide.
- **Auswirkung:** Auf den MLL-Wert **keine**: Bei Hoch ≥ 52.100 ist min(Hoch − 2.000; 50.100) = 50.100 in beiden Lesarten. V2 weist den
  Lock-Tag aus (`MllLockDayEval/Funded`). Der Lock durch einen Auszahlungsantrag (Flex) bleibt wie in V1.
- **Implementierungsstatus:** V2 (`Acc.EndOfDay`, `LucidTraderEngineV2.cs:156`, Option `LockStrictlyAbove`).
- **Beispielrechnung:** Schluss 52.100,00 → V2 kein Lock, V1 Lock; MLL in beiden 50.100. 52.100,01 → Lock. 52.099,99 → kein Lock, MLL 50.099,99.
- **Testergebnis:** `A9_mll_locks_only_when_the_close_exceeds_the_initial_trail_balance` – bestanden.

### A10 – Bestehen in Echtzeit (Code)
- **Alte Regel:** Altsimulator prüft nur am Tagesschluss. V1 prüft nach jedem Trade nur mit `StopWhenPassed = true`, sonst am Tagesschluss.
- **Neue Regel:** Real-time ist Standard. Die Evaluation endet mit dem Trade, nach dem die Kriterien erfüllt sind, unabhängig von
  `StopWhenPassed`. Spätere Trades des Tages zählen nicht mehr. Zeitpunkt und Trade-ID stehen in `EvalPassAt` / `EvalPassTradeId`.
  Annahme (Q13, unverändert): Funded startet am nächsten Handelstag. Geprüft wird der realisierte Stand nach dem Trade; ob offene Gewinne
  zählen, ist NICHT BELEGT.
- **Quelle:** F-EVAL, P-EVAL, Q13. **Kontotyp:** beide (Evaluation).
- **Auswirkung:** Ein Tag mit Ziel zuerst und Verlust danach besteht jetzt.
- **Implementierungsstatus:** V2 (`LucidTraderEngineV2.cs:453`, Option `PassTiming`). Altsimulator unverändert.
- **Beispielrechnung:** Pro-Eval, Tag 1: +3.000, dann −500. V1 ohne StopWhenPassed: Schluss 52.500 < 53.000 → nicht bestanden. V2: bestanden
  nach Trade 1 (14:10 UTC), Stand 53.000, Trade 2 gesperrt. +2.999,99 → nicht bestanden. +2.999,99 und +0,01 → bestanden nach Trade 2.
- **Testergebnis:** `A10_evaluation_passes_in_real_time_after_the_trade_that_meets_the_target` – bestanden.

### A11 – Inaktivität 30 Kalendertage (Code)
- **Alte Regel:** nicht modelliert.
- **Neue Regel:** Konto gelöscht, wenn 30 Kalendertage kein Trade mit |Netto| ≥ 1 USD stattfindet. Die Zählweise am Grenztag (Q14) ist offen
  und deshalb als zwei Szenarien umgesetzt. **S14a:** Der nächste Trade muss spätestens am 29. Tag nach dem letzten qualifizierenden Trade
  kommen; Schließung am 30. Tag. **S14b:** Ein Trade am 30. Tag genügt; Schließung am 31. Tag. Werte aus `v2Rules`
  (`inactivityCalendarDays` 30, `inactivityMinAbsNetUsd` 1). Netto je Position = Netto 1 Kontrakt × Kontrakte, als Betrag (Verlust zählt).
  Annahmen (NICHT BELEGT): Die Frist der Evaluation beginnt am Starttag (Kontoeröffnung). Die Frist des Funded-Kontos beginnt am Tag des
  Bestehens. Die Tagesliste muss lückenlos sein und das Format yyyy-MM-dd haben, sonst bricht V2 ab.
- **Quelle:** R-INACT, Q14. **Kontotyp:** beide, Evaluation und Funded.
- **Auswirkung:** Strategien mit seltenen Signalen können Konten verlieren (Status `inaktiv gelöscht (R-INACT)`).
- **Implementierungsstatus:** V2 (`InactivityClosure`, `LucidTraderEngineV2.cs:400`, Option `Inactivity`).
- **Beispielrechnung:** Letzter Trade 02.03. S14a: Trade am 31.03. (Abstand 29) hält das Konto; am 01.04. (Abstand 30) ist es schon gelöscht.
  S14b: Trade am 01.04. hält das Konto; ohne Trade wird es am 02.04. gelöscht. Ein Trade mit 0,99 USD am 20.03. setzt nichts zurück
  (S14a gelöscht am 01.04.); 1,00 oder −1,00 USD setzt zurück. Pro: bestanden am 02.03., Funded-Trade 31.03., dann Abstand 30 → Funded
  gelöscht am 30.04.
- **Testergebnis:** `A11_inactivity_boundary_day_in_both_scenarios` (4 Fälle), `A11_only_trades_with_at_least_one_dollar_net_reset_the_clock`
  (3 Fälle), `A11_opening_day_starts_the_clock_and_funded_clock_starts_on_the_pass_day`, `A11_requires_parameters_and_calendar_dates` – bestanden.

### A12 – Live-Übergang und Haushaltsgrenzen (Code, nur der deterministische Teil)
- **Alte Regel:** nicht modelliert.
- **Neue Regel:** `LucidHouseholdV2.Apply` über mehrere V2-Ergebnisse auf einer gemeinsamen Tagesliste: höchstens 10 Konten
  (Eval + Funded) gleichzeitig offen, höchstens 5 Funded gleichzeitig (Werte aus `v2Rules`). Erreicht ein Konto Payout 5, wird der
  **früheste mögliche** Live-Übergang an diesem Tag angenommen. Alle übrigen Sim-Konten werden geschlossen, ihre Auszahlungen ab diesem
  Tag entfallen. Am selben Tag entfallen sie ebenfalls, weil die Reihenfolge unbekannt ist (konservativ). Danach wird kein neues Konto
  eröffnet.
  **Nicht simulierbar:** Der Live-Übergang liegt im Ermessen des Lucid-Risikoteams (früher, später oder gar nicht, Q6 S6b). Auch die Auswahl
  des Kontos ist Ermessen, und ob ein bestandenes Konto ohne freien Funded-Platz wartet oder verfällt, ist nicht beschrieben.
  V2 nimmt an: kein Funded-Konto. Live-Cash-out (Q7) wird nicht modelliert.
- **Quelle:** LIVE-NEW, MAXACC, Q6, Q7. **Kontotyp:** beide (Haushalt).
- **Auswirkung:** Der Mehrkonten-Cashflow ist nach oben begrenzt; Auszahlungen anderer Konten nach dem Live-Tag fallen weg.
- **Implementierungsstatus:** V2 teilweise: deterministischer Teil umgesetzt (`LucidHouseholdV2`, `LucidTraderEngineV2.cs:648`), der
  Ermessensteil nicht.
- **Beispielrechnung:** Konto A erreicht Payout 5 am Tag 10. Konto B (Auszahlungen an Tag 5, 10, 12) behält nur Tag 5. Konto D (Eval 3–14) wird
  am Tag 10 geschlossen. Konto C (Start Tag 11) wird nicht eröffnet. Behaltener Trader-Anteil 5 × 900 + 720 = 5.220. Grenzen: 5 Funded →
  alle aktiviert, das 6. nicht. 10 Konten → alle offen, das 11. nicht.
- **Testergebnis:** `A12_at_most_five_funded_accounts_at_the_same_time` (2 Fälle), `A12_at_most_ten_eval_plus_funded_accounts_open` (2 Fälle),
  `A12_live_transition_closes_all_other_sim_accounts`, `A12_household_input_from_an_engine_result` – bestanden.

### A13 – Flat-Zeit
- **Alte Regel:** flat 15:40 ET (`docs/PROP_READINESS_GATES.md:44`). **Neue Regel:** unverändert; Widerspruch 16:45 EST (R-TIMES) ↔ 15:45 ET
  (F-CUST/P-CUST), Q8.
- **Quelle:** R-TIMES, F-CUST, P-CUST. **Kontotyp:** beide. **Auswirkung:** keine, 15:40 ET liegt vor beiden Lesarten.
- **Implementierungsstatus:** keine Änderung (Sache der Strategie/Session-Logik, nicht der Konto-Engine). **Beispielrechnung:** entfällt.
  **Testergebnis:** entfällt.

### A14 – Hedging-Auslegung
- **Alte Regel:** `research/alpha4/prop/lucid_rules.json:158` „gegenläufig im selben Konto erlaubt“. **Neue Regel:** long und short im selben
  Kontrakt verboten, auch im selben Konto.
- **Quelle:** R-HEDGE. **Kontotyp:** beide. **Auswirkung:** keine für Ein-Positions-Strategien. V2 hält wie V1 nie gleichzeitig long und short.
- **Implementierungsstatus:** keine Änderung (Freitext in einer Research-Altdatei ohne Rechenwirkung). **Beispielrechnung:** entfällt.
  **Testergebnis:** entfällt.

### A15 – Eval-Preis
- **Alte Regel:** `lucid-money.json` `evalPriceUsd` null. **Neue Regel:** unverändert (kein offizieller Preis, Q10).
- **Quelle:** FEE, lucidtrading.com (HTTP 403). **Kontotyp:** beide. **Auswirkung:** keine.
- **Implementierungsstatus:** keine Änderung. **Beispielrechnung:** entfällt. **Testergebnis:** entfällt.

### A16 – Pro: MLL nach Auszahlung gelockt
- **Alte Regel:** V1 lockt die MLL bei jeder Auszahlung, auch für Pro. **Neue Regel:** für Pro NICHT BELEGT; keine belegte Korrektur.
- **Quelle:** P-DD. **Kontotyp:** Pro. **Auswirkung:** praktisch keine (Auszahlung braucht Stand ≥ 52.600, die MLL ist dann schon gelockt).
- **Implementierungsstatus:** keine Änderung, V2 verhält sich wie V1. **Beispielrechnung:** Stand 53.200, Auszahlung 1.100 → MLL 50.100
  in beiden Lesarten. **Testergebnis:** entfällt.

### A17 – Offene Verluste gegen MLL/DLL
- **Alte Regel:** Varianten `LtOpenLoss` (konservativ „offen zählt“). **Neue Regel:** unverändert, offiziell nicht geregelt (Q5).
- **Quelle:** F-DD, P-DD, Q5. **Kontotyp:** beide. **Auswirkung:** keine Änderung.
- **Implementierungsstatus:** keine Änderung; V2 übernimmt alle V1-Varianten. **Beispielrechnung:** siehe V1-Tests
  `Open_loss_modes_and_certainty_classes`. **Testergebnis:** im V1-Paritätstest mit allen vier Varianten – bestanden.

## 4. Übersicht der acht Code-Punkte

| # | Status in V2 | Grund, falls nicht vollständig |
|---|---|---|
| A4 | umgesetzt (S3a/S3b) | – |
| A5 | umgesetzt (Aktivierung >, S4a–S4d, Untergrenze schaltbar) | – |
| A7 | teilweise: S11a umgesetzt, S11b nur Sensitivität | Cushion-Formel NICHT BELEGT |
| A8 | umgesetzt (S1a/S1b/S1c) in V2 | Altsimulator unverändert (nicht freigegeben, V2 ersetzt ihn für neue Läufe) |
| A9 | umgesetzt (Lock >) | keine Wirkung auf den MLL-Wert, nur Lock-Tag |
| A10 | umgesetzt (Real-time Standard) | offene Gewinne beim Bestehen NICHT BELEGT, realisiert angenommen |
| A11 | umgesetzt (S14a/S14b) | Fristbeginn bei Eröffnung/Bestehen ist Annahme |
| A12 | teilweise: Haushaltsgrenzen und frühester Live-Übergang | Zeitpunkt nach Ermessen nicht simulierbar |

## 5. Tests (Lauf 2026-12-23, Worktree `FOB-genesis`, Branch `feature/project-genesis`)

- `LucidEngineV2Tests`: 37 von 37 bestanden (Theory-Fälle einzeln gezählt).
- V1 unverändert: `V2_in_V1_compatible_mode_reproduces_V1_exactly` (3.360 Läufe: Flex, Flex mit 3 Mindesttagen, Pro × 4 Offen-Verlust-Modi ×
  4 Risikomodelle × 5 Kombinationen aus Auszahlungspolitik, Consistency-Schutz, StopWhenPassed und FlexProfitBase × mit/ohne fundedOnly ×
  7 Starttage; Ergebnis JSON-identisch) und `V2_default_rules_differ_from_V1_only_where_a_correction_applies` – bestanden. Alle bestehenden
  Lucid-Tests laufen unverändert.
- `dotnet build`: 0 Fehler.
- `dotnet test --filter "FullyQualifiedName~Lucid|FullyQualifiedName~Eval30|FullyQualifiedName~Cashflow|FullyQualifiedName~X30"`: 93 von 93 bestanden
  (davon 37 V2).
- `dotnet test` (ganze Suite): 1.452 von 1.452 bestanden, 0 übersprungen.

## 6. Nutzung (Beispiel)

```csharp
var dir = Path.Combine(repoRoot, "config", "propfirms");
var p = PropFirmProfile.Load(Path.Combine(dir, "lucidflex-50k.v2-2026-12-23.json"));
var prm = LtV2Params.Load(Path.Combine(dir, "lucidflex-50k.v2-2026-12-23.json"));
foreach (var s1 in Enum.GetValues<LtV2FlexPayoutBase>())
foreach (var s14 in new[] { LtV2Inactivity.S14a_TradeByDayNMinus1, LtV2Inactivity.S14b_TradeByDayN })
{
    var rules = new LucidV2Rules(s1, LtV2ProConsistencyDenominator.S3a_Cycle, LtV2ScaleDllBase.S4a_PeakMinusStart, s14, prm);
    var r = LucidTraderEngineV2.Run(p, rules, days, byDay, start, config);   // r.Scenario ins Register schreiben
}
```

Bei Flex wirken S3/S4 nicht; die Werte dort sind Platzhalter und gehören trotzdem in die Szenario-Kennung.
