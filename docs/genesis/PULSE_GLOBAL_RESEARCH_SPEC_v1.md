# PULSE GLOBAL – Forschungsspezifikation v1.0 (eingefroren vor jedem Ergebnis)

**Entscheidung:** Astra, Direktive 05 (23.12.2026). **Rahmen:** `PULSE_GLOBAL_SPEC.md` v0.1 (Entwurf, bleibt als Historie).
**Parameter (maschinenlesbar, vom Code gelesen):** `research/genesis-engine/pulse_global_v1.json`.
**Einfrieren:** SHA-256 beider Dateien in `docs/genesis/PULSE_GLOBAL_RESEARCH_SPEC_v1.lock.json`. Änderungen nur als neue
Version mit Begründung; jede Version zählt im Forschungsbudget.

Diese Hypothesen sind **keine Behauptung über Profitabilität**. Ein negatives Ergebnis ist ein gültiges Ergebnis.

Bis zur ersten Auswertung wurde **kein** Strategieergebnis auf Tickdaten berechnet (Experiment-Log: 0 Läufe).

---

## 0. Vorrang und Abweichungen gegenüber v0.1

Wo v1.0 etwas regelt, gilt v1.0. Sonst gilt v0.1 (Segmente §1.2, Normierung §1.3, POI-Katalog §1.4, Impuls/Pullback
§1.5, Regimefilter RF1 §1.6, Kostenmodell §1.8, Verwerfungskriterien §8.2).

| Thema | v0.1 | v1.0 (Astra) |
|---|---|---|
| RETEST-Triggerlinie | höchstes Hoch der Gegenkerzenfolge | **primär T1 = Hoch/Tief der letzten abgeschlossenen Gegenkerze**; T2 = Extrem der Folge als registrierte Gegenvariante |
| Stop | S_pb − 1 τ | **2 Ticks** hinter dem vollständigen Pullback-Extrem (Anker `PULLBACK_EXTREME`, verschiebt sich beim Fill nicht) |
| Ziel | E-Z15/E-Z25/E-T | **2R vom tatsächlichen Fill** (`R_MULTIPLE_ACTUAL_FILL`, r = 2) |
| Größe | 1 MNQ | **Risiko 100 USD je Trade, 1–5 MNQ**, Größe vor der Order mit 2 Ticks Slippage-Reserve |
| Tageslimits | D_stop, 6/Tag | **max. 10 Trades/Tag, Tagesverlust 250 USD, Tagesgewinn 350 USD**; kein Einstieg, wenn Risiko + Kostenreserve nicht mehr ins Tagesbudget passen |
| Raster | 24/52/48/48/8 Konfigurationen | **Phasen statt Raster:** erst Signalqualität (P1, 19 Hypothesen), dann Exit (P2), dann Risiko (P3), dann Regime (P4) |
| Delta-Flip | k_Δ·M_δ | **D0–D4 + D2P** (unten, vollständig definiert) |
| Absorption | ein Rasterparameter-Satz | **A0–A3** als Vergleichsleiter + Kennzahlen |
| Ausführung | Fill nach λ | Tick-Engine: Signal beim Ereignistrade, Fill frühestens beim nächsten Trade **und** nach Latenz λ = 100 ms (Sensitivität 50/250/500 ms) |

## 1. Gemeinsame Definitionen

Notation wie v0.1 §1.1. d ∈ {+1, −1} Handelsrichtung, τ = 1 Tick, k = Index des aktuellen Trades, ε_j q_j vorzeichenbehaftete
Aggressor-Größe.

- **Laufendes Kerzendelta:** Δ_k = Σ_{j = i0(b) .. k} ε_j q_j über die offene 4RxV-Kerze b (inkl. Trade k).
- **D0:** keine Bedingung.
- **D1 (Vorzeichenwechsel):** min_{i0(b) ≤ j ≤ k} d·Δ_j < 0 **und** d·Δ_k > 0. Das Delta der offenen Kerze war gegen d und ist jetzt in d.
- **D2:** D1 **und** |Δ_k| > Q_0,75{ |δ_c| : c = letzte 20 geschlossene Kerzen derselben Kette }.
  Bewusst wie von Astra formuliert: Vergleich mit **vollständigen** Kerzen (benachteiligt junge Kerzen; daher D2P).
- **D2P (fortschrittsgleich):** D1 **und** |Δ_k| > Q_0,75{ |Δ_c(v_k)| }, v_k = kumuliertes Volumen der offenen Kerze bis k,
  Δ_c(v) = laufendes Delta der Kerze c in dem Moment, in dem ihr kumuliertes Volumen erstmals ≥ v war
  (hatte c weniger Volumen, ihr Enddelta).
- **D3 (Zeitfenster-Zuwachs):** W = 10 s. g_k = Σ_{j: t_k − W < t_j ≤ t_k} ε_j q_j.
  Referenz R_k = { |G_s| : s volle Sekunde, t_k − 30 min < s ≤ t_k − W }, G_s = Σ der ε q im Fenster (s − W, s].
  D3 ⇔ D1 ∧ d·g_k ≥ Q_0,90(R_k) ∧ |R_k| ≥ 600. Unabhängig vom Kerzenalter.
- **D4 (aggressiv mit Fortschritt):** im selben Fenster W: Kaufanteil a_k = B/(B+S) (Short: S/(B+S)) ≥ 0,65 ∧
  V_W ≥ Q_0,75{ V_s } (10-s-Volumina der letzten 30 min, wie D3) ∧ d·(p_k − p_{erster Trade im Fenster}) ≥ 2 τ ∧ D1.
- **5-min-Struktur (kausal):** 5-min-Zeitkerzen aus Trades. Pivot-Hoch = Kerze, deren Hoch über den 2 Kerzen davor und
  danach liegt, bekannt erst nach Schluss der 2. Kerze danach. Trend AUF ⇔ letztes Pivot-Hoch > vorheriges und letztes
  Pivot-Tief > vorheriges; AB gespiegelt; sonst NEUTRAL. **Struktur gültig (Long):** Trend ≠ AB und p_k > letztes
  bestätigtes Pivot-Tief.
- **POIs (nur vorher bekannt):** PDH/PDL (Vortag NY-RTH 08:30–15:00 CT), PSH/PSL (voriger Börsentag gesamt), NY-POC, VAH,
  VAL (70 %), HVN/LVN (Vortags-RTH-Profil, ±4 τ geglättet; HVN lokale Maxima ≥ 1,5 × Mittel, LVN lokale Minima ≤ 0,5 ×
  Mittel, je max. 5), ONH/ONL (17:00–08:30 CT, bekannt ab 08:30 CT), VWAP (laufend seit Sessionbeginn, Stand der letzten
  geschlossenen Kerze), ORH/ORL (08:30–08:45 CT, bekannt ab 08:45 CT). Zone ±2 τ. Am Rolltag nur intraday-POIs.

## 2. Modul RETEST (12 Varianten = T1/T2 × D0, D1, D2, D2P, D3, D4)

1. POI-Reaktion oder -Ausbruch: Kerze mit POI-Kontakt (v0.1 §1.4) höchstens 3 Kerzen vor Impulsbeginn.
2. Impuls: ≥ 2 aufeinanderfolgende geschlossene Kerzen in d.
3. Pullback: 1–3 Gegenkerzen; die 4. macht das Setup ungültig.
4. Struktur gültig (5-min).
5./6. Delta-Bedingung D0–D4 zum Signaltrade.
7. Trigger: erster Roh-Trade mit d·(p_k − Λ) ≥ 1 τ; Λ = T1 (Hoch/Tief der letzten abgeschlossenen Gegenkerze) bzw. T2
   (Extrem der Folge).
8. Signal genau bei diesem Trade (Tick-Engine). 9. Fill frühestens danach (nächster Trade und ≥ 100 ms).

Das Setup verfällt, wenn die Delta-Bedingung am ersten Triggerbruch nicht erfüllt ist (kein zweiter Anlauf), nach 15 min ab
Impulsende, bei einer Datenlücke > 60 s, beim Scale-Wechsel 08:30 CT oder bei Strukturbruch (Trade jenseits des
Impulsursprungs). Stop: Pullback-Extrem (alle Trades seit Impulsende) − 2 τ. Ziel 2R vom Fill.

## 3. Modul ABSORB (A0–A3)

Kontext Long: POI-Kontakt von oben (Kerze b_c). Fenster W = Trades von b_c bis vor den Triggerbruch.
Trigger: erster Trade ≥ Hoch der letzten abgeschlossenen Gegenkerze + 1 τ, höchstens 10 Kerzen nach b_c.

- **Absorptions-Proxy A_k:** es gibt ein Teilfenster aus N = 100 Trades in W mit −d·E_N ≥ Q_0,95(|E_N|-Referenz),
  d·R_N ≥ −1 τ und Tiefstkurs des Teilfensters in [S, S + 2 τ] (S = Extrem seit b_c). E_N = mittleres Vorzeichen,
  R_N = Preisweg. Referenz: |E_N| der laufenden Session, alle 100 Trades abgetastet, mindestens 50 Werte.
- A0 Preisreaktion allein · A1 A0 + Absorptions-Proxy · A2 A0 + D1 · A3 A0 + Proxy + D1.
- Stop: S − 2 τ. Ziel 2R vom Fill.
- **Kennzahlen (je Signal protokolliert, beschreibend, keine Filter):**
  - Absorption Efficiency AE = (S_vol − B_vol) / max(1, Preisrückgang in τ) im stärksten Teilfenster;
  - Signed Price Impact SPI = d·ΔP / (B_vol − S_vol);
  - Aggressor Volume Concentration AVC = Anteil des Gegen-Aggressorvolumens auf den 3 meistgehandelten Preisstufen;
  - Volume Without Progress VWP = Volumen in [S, S + 2 τ] / mittleres Kerzenvolumen der letzten 10 Kerzen;
  - Rejection Strength RS = (p_k − S) / (max − S) im Fenster;
  - Delta Reversal Intensity DRI = d·Δ_flip / |Δ_gegen|;
  - Post-Absorption Momentum PAM = d·(p_k − S) in τ zum Signal.
- **Keine Aussage über Icebergs oder nachgefüllte Limitorders** (kein Orderbuch).

## 4. Module IMPULSE, SWEEP, FLOW (je 1 Primärvariante)

- **IMPULSE:** v0.1 §2 mit L_min = 3, q_v = 0,80 fest. Hypothese: informierter, schneller Fluss aus einem POI setzt sich
  fort. Stop: Umkehrgrenze der offenen Kerze − 2 τ (fest). Ziel 2R.
- **SWEEP:** v0.1 §5 mit s = 2, q_c = 0,99, W_ret = 120 s. Hypothese: temporärer Impact eines aggressiven Durchstoßes
  über ein bekanntes Extrem kehrt zurück (G07). Stop: Sweep-Peak + 2 τ. Ziel 2R.
- **FLOW:** v0.1 §6 mit w = 60 s, q_s = 0,99, Time-Exit 15 min; Vorzeichenmodell online (rekursiv, nur Vergangenheit).
  Hypothese: nur der überraschende Fluss bewegt den Preis (Falsifikationsmodul). Stop: Umkehrgrenze − 2 τ. Ziel 2R.

Kein Modul ist eine Umbenennung eines anderen: RETEST = Fortsetzung nach Pullback, ABSORB = Umkehr nach absorbierter
Gegen-Aggression am POI, IMPULSE = Fortsetzung ohne Pullback, SWEEP = Umkehr nach Durchstoß, FLOW = zeitbasierte
Überraschung ohne Strukturbedingung.

## 5. Trade-Management (P2, nur für P1-Überlebende)

Referenz M0: Strukturstop, 2R, kein Break-even, kein Trailing. Registrierte Gegenvarianten (kein kartesisches Produkt):
BE20, BE30, BE40 (Ticks), BE1R, BECOST (BE inkl. Kosten ab 1R), TRSTRUCT, TRVOL, TP30, TP40, TP60, TP80, MOMX.
Zusätzlich für jede Konfiguration: Anteil der Trades, die +10/20/30/40/50/60/80/100 Ticks **vor** dem ursprünglichen Stop
erreichen; Wirkung eines BE bei +30 Ticks (vorzeitig beendete spätere Gewinner, verhinderte Verluste, Nettoeffekt nach
Kosten).

## 6. Regime-Engine (P4, kausal)

TREND/RANGE (Effizienzquote 60 min: ≥ 0,30 / ≤ 0,15), COMPRESSION/EXPANSION (ATR 15 min / ATR 120 min ≤ 0,7 / ≥ 1,3),
HIGH/LOW VOLATILITY (Spanne 60 min gegen gleiche Uhrzeit der 20 Vortage, ≥ Q80 / ≤ Q20), HIGH/LOW ACTIVITY (Trades
15 min gegen Median gleicher Uhrzeit der 20 Vortage, ≥ 1,5 / ≤ 0,67). Vorab festgelegte Zuordnung siehe JSON `mapping`.
Jedes Modul wird zuerst **ohne** Regimefilter bewertet.

## 7. Phasen, Gates, Statistik

- P1 (DEV): 19 Hypothesen + Zufallskontrolle je Modul (20 Seeds, gleiche Einstiegszahl je Tag und Segment, gleiche Stops/Ziele).
- **Gate P1:** ≥ 200 Trades, PF ≥ 1,10, Erwartungswert > 0, netto auch bei 2 Ticks Slippage positiv, besser als die
  Zufallskontrolle (gepaarter Tages-Block-Bootstrap, p < 0,10), Holm-korrigiertes p (mittlerer Tagesnettowert > 0) ≤ 0,20
  über alle P1-Hypothesen. BH-q und Deflated Sharpe werden berichtet.
- P2/P3/P4 nur für Überlebende, je Vergleich gepaarter Bootstrap gegen die Referenz (p < 0,10).
- VAL nur einmal für eingefrorene Kandidaten; FINAL einmal; FWD nie für Optimierung.
- **PARTIAL-Tage:** in allen Phasen ausgeschlossen und gesondert berichtet (Anzahl, Lücken in aktiven Zeiten, Ergebnis mit
  und ohne). Keine Auffüllung fehlender Trades.
- **Pflichtkennzahlen je Strategie:** Trades, Trades/Woche, Trefferquote, Ø Gewinn, Ø Verlust, PF, Erwartungswert, Netto,
  Drawdown, max. Tagesverlust, Verlustserien, MAE/MFE, je Jahr/Segment/Richtung/Regime, ohne beste Tage, Slippage 1/2/3/5,
  Latenz 50/100/250/500 ms, konservative Limit-Annahmen (nur Ziele), Block-Bootstrap, Mehrfachtest-Korrektur.
