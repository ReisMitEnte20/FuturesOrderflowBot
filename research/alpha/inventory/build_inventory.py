# -*- coding: utf-8 -*-
"""Erzeugt research/alpha/inventory/strategies.json und gaps.json aus handkuratierten Dokumentwerten.
Jede Zahl stammt aus den in source_docs genannten Dateien. Aufruf: python -I build_inventory.py <repo-root>"""
import json, sys, os

ROOT = sys.argv[1]

KEYS = ["id", "family", "version", "source_docs", "signal_definition", "long_rules", "short_rules", "sessions",
        "instrument", "data_resolution", "stop_loss", "take_profit", "position_size", "entry_model", "exit_model",
        "filters", "data_quality_notes", "cost_profile", "trades", "gross_usd", "net_usd", "profit_factor",
        "max_drawdown_usd", "eval_results", "funded_results", "status", "rejection_reason",
        "robustness_checks_done", "directions_tested", "stops_tested", "targets_tested", "sizes_tested",
        "sessions_evaluated_separately", "tick_data_used", "notes"]

M1 = "1m-Kerzen + 1m-Footprint (Bid/Ask je Preis, Minutensumme), keine Tickreihenfolge"
LNY = "London 08:00–11:00 Europe/London + New York 09:30–12:00 America/New_York, ein gemeinsames Konto"
C039 = "0,39 USD/Seite (config/fees/amp-rithmic-mnq.example.json, Beispielwert), 1 Tick Slippage je Market-Fill"
C050 = "0,50 USD/Seite (config/propfirms/lucid-eval30.json bzw. lucidflex-21d.json), 1 Tick Slippage je Market-Fill"
ENTRY = "Signal am 1m-Schluss, Market zum Open der nächsten 1m-Kerze ± 1 Tick (adverse)"
DQ448 = ("448 bekannte Research-Sessions (London 228, NY 220, 02.01.–24.11.2026), kein Holdout; Reihenfolge innerhalb der Minute "
         "unbekannt (ATAS-Replay CandlesAndGeneratedBestPrices); Stop und Ziel in derselben Kerze = Stop zuerst")
MIRROR = "Short spiegelbildlich zu Long"

DEF = dict(version="1", instrument="MNQ", data_resolution=M1, sessions=LNY, position_size="1 MNQ fest, max. 1 Position",
           entry_model=ENTRY, data_quality_notes=DQ448, cost_profile=C039, trades=None, gross_usd=None, net_usd=None,
           profit_factor=None, max_drawdown_usd=None, eval_results=None, funded_results=None, rejection_reason=None,
           robustness_checks_done=[], directions_tested="both_combined", stops_tested=[], targets_tested=[],
           sizes_tested=["1 MNQ fest"], sessions_evaluated_separately="unknown", tick_data_used=False, notes=None,
           short_rules=MIRROR, filters=None)

S = []
def add(**kw):
    d = dict(DEF); d.update(kw)
    missing = [k for k in KEYS if k not in d]
    if missing: raise SystemExit(f"{kw.get('id')}: fehlende Felder {missing}")
    S.append({k: d[k] for k in KEYS})

# ---------------------------------------------------------------- NY POC
V1_SIG = ("POC (Volumen je Preis aus 1m-Footprint, Raster 0,25, Gleichstand tieferer Preis) des aufgenommenen NY-Fensters 09:30–12:00 ET "
          "des vorherigen Wochentags; Berührungstoleranz ±1 Tick; Setup A Rücksetzer mit Trend oder Setup B Durchbruch+Rücktest; "
          "Bestätigung = Trigger, keine Zusatzfilter")
V1_LONG = ("A: 3 Schlüsse über U⁺, 30 Kerzen ohne Schluss unter U⁻, letzte 5m über U⁺; Berührung Tief ≤ U⁺; Rückeroberung binnen 2; "
           "Trigger: Schluss über Hoch der Rückeroberungskerze binnen 5. B: Durchbruch Schluss > U⁺, Rücktest binnen 10, Trigger binnen 5 "
           "über Hoch der letzten Rücktestkerze")
add(id="ny-poc-reaction-v1", family="NY POC Reaction", version="V1 (eingefroren 2026-12-06)",
    source_docs=["docs/NY_POC_REACTION_V1.md", "docs/SMART_ORDERFLOW_V2_RESULTS.md", "docs/LUCID_21D_RESULTS.md",
                 "docs/LUCID_LIMIT_RESULTS.md", "docs/LUCID_EVAL30_RESULTS.md", "docs/LUCID_E60_RESULTS.md",
                 "docs/LUCIDFLEX_50K_RESULTS.md", "docs/LUCIDFLEX_INTELLIGENT_TRADER.md", "docs/POI_MOMENTUM_RULES.md"],
    signal_definition=V1_SIG, long_rules=V1_LONG,
    stop_loss="Ungültigkeitspunkt (tiefstes Tief Berührung/Rücktest…Trigger − 1 Tick), Stop-Market; keine R-Grenzen",
    take_profit="fest 2R ab Fill (Limit), kein Trailing", exit_model="Stop / 2R-Ziel / Close-Out 5 min vor Sessionende",
    cost_profile=C039 + "; Gegenprobe 0,50 USD/Seite = 142 / +3.849,50",
    trades=142, gross_usd=4519, net_usd=3880.74, profit_factor=1.87, max_drawdown_usd=476.44,
    eval_results=("A/R0 (3 MNQ fest, LucidFlex 50K, 1 Tick): 0/165 bis Tag 14, 2/165 bis Tag 21, 9/165 bis Tag 30 (Eval30); "
                  "60/165 bis Tag 60, fair 40/129 (E60); 2 Ticks 57 bzw. 37. 21-Tage-Lauf: 0/183 (mit max. 2 Einstiegen + D9). "
                  "LucidFlex-50K-Erstlauf (231 Starts, Datenende als Horizont): 1/2/3 MNQ 128/162/184 bestanden."),
    funded_results=("LucidFlex 50K Erstlauf: bei 1 MNQ 0 Auszahlungen; A·3 MNQ 162 von 184 Funded mit ≥1 Auszahlung (offen). "
                    "Eval30: A/R0-Auszahlungen nicht beurteilbar (Pässe Okt/Nov, danach keine Daten)."),
    status="reference",
    robustness_checks_done=["Slippage 1/2/3 Ticks (+3.881/+3.735/+3.705)", "ohne beste 1/3/5/10 Tage (+3.112/+2.355/+1.839/+713)",
                            "Monate (11/11 positiv), Halbjahre H1 +915 / H2 +2.966", "Monte Carlo 10.000 Tagesblock (P5 +1.591, Verlust-W. 0,11 %)",
                            "Mehrfachtest: Bonferroni/Holm 1,0, BH q 0,89, Reality Check p 0,74 im Quelllauf (1.628 Zellen)",
                            "Reproduktion im V2-Simulator (identisch)", "Gebührenprofil 0,50 USD/Seite"],
    directions_tested="both_combined",
    stops_tested=["Strukturstop am Ungültigkeitspunkt − 1 Tick (Primär)", "ATR-Stop in V2-Beispiel B: +1.612, DD 652 (schlechter)",
                  "Stops 2 Ticks schlechter als Stress (LucidFlex Intelligent Trader)"],
    targets_tested=["2R fix (Primär)", "strukturelles Trailing: +4.423 sequenziell, DD 890 (V2-Exitanalyse)",
                    "Zeitausstiege T5/T10/T15/T30 (T10 bester PF 2,11, weniger Netto)", "2R max. 30 min", "Gegenzone OPP (nur 26 von 146 mit ≥ 1R Raum)",
                    "X30: E1 Trailing ab +1R, E2 2R max. 30 min (Kontoebene)"],
    sizes_tested=["1 MNQ fest", "300 USD/Trade, max. 5 MNQ: +12.225,66, DD 1.616,16", "V2-Beispiel A max. 3 MNQ: +5.179, DD 821",
                  "1–5 MNQ fest (LucidFlex 50K)", "R1 150/250/400, R2/R3/R4 250 USD (Intelligent Trader)", "R1 300 / R2 450 USD (Eval30)",
                  "F3/F5, R300/R450/R600 (X30)"],
    sessions_evaluated_separately=True,
    notes=("Long 71 / +784, Short 71 / +3.097, London 59 / +716, NY 83 / +3.165, Setup A 46 / +1.036, Setup B 96 / +2.845 – nur beschreibend. "
           "Aus ~370 bzw. 1.628 Zellen des POI-Momentum-Laufs ausgewählt (Auswahlbias). PF bei 0,50 USD/Seite: 1,86, MaxDD 482,00 (LUCID_LIMIT_RESULTS.md). "
           "Lauf nypoc-20261206-060156."))

add(id="ny-poc-v1-exit-trailing", family="NY POC Reaction", version="Exitanalyse V2 (nicht eingefroren)",
    source_docs=["docs/SMART_ORDERFLOW_V2_RESULTS.md", "docs/SMART_ORDERFLOW_V2_RULES.md"],
    signal_definition="Identische V1-Einstiege", long_rules="wie ny-poc-reaction-v1",
    stop_loss="Initialstop wie V1", take_profit="kein Ziel; ab MFE ≥ 1R Stop hinter letztem bestätigtem 1m-Swing − 1 Tick",
    exit_model="TRAIL", net_usd=4423, max_drawdown_usd=890,
    status="open", robustness_checks_done=["unabhängig vs. sequenziell (+4.524 vs. +3.997 bzw. +4.423 vs. +3.881)"],
    stops_tested=["Strukturstop V1"], targets_tested=["strukturelles Trailing"],
    notes="Als Hypothese für neue Daten notiert, keine Änderung an V1. Trailing kostet 3 Gewinner, verhindert 5 Verluste. Nachträglich gefunden.")

add(id="ny-poc-v1-exit-time-opp", family="NY POC Reaction", version="Exitanalyse V2",
    source_docs=["docs/SMART_ORDERFLOW_V2_RESULTS.md"], signal_definition="Identische V1-Einstiege", long_rules="wie V1",
    stop_loss="Initialstop wie V1", take_profit="T5/T10/T15/T30 Zeitausstieg, 2R30, OPP (Gegenzone)", exit_model="je Kürzel",
    status="rejected", rejection_reason="Kein Ausstieg besser als 2R im Netto; T10 nur höherer PF (2,11); OPP: nur 26/146 Signale mit ≥ 1R Raum",
    targets_tested=["T5", "T10", "T15", "T30", "2R30", "OPP"],
    notes="Exakte Netto-Werte je Zeitausstieg stehen nicht im Dokument (nur Dashboard).")

add(id="ny-poc-v1-atr-stop", family="NY POC Reaction", version="V2-Risikobeispiel B",
    source_docs=["docs/SMART_ORDERFLOW_V2_RESULTS.md"], signal_definition="V1-Einstiege", long_rules="wie V1",
    stop_loss="ATR-basierter Stop", take_profit="wie V1", exit_model="wie V1", net_usd=1612, max_drawdown_usd=652,
    position_size="Risikobeispiel B (Beispielwerte, nicht Nutzereinstellung)",
    status="rejected", rejection_reason="ATR-Stop schlechter als Strukturstop", stops_tested=["ATR-Stop"])

add(id="ny-poc-v1-limit-entry", family="NY POC Reaction", version="LIM (Register 2026-12-11)",
    source_docs=["docs/LUCID_LIMIT_REGISTER.md", "docs/LUCID_LIMIT_RESULTS.md"],
    signal_definition="V1-Signale; Einstieg per Limit auf der Triggerlinie, 5 min gültig, Fill erst bei 1 Tick Durchhandel",
    long_rules="Buy-Limit auf Triggerlinie (Setup A: Hoch Rückeroberungskerze; B: Hoch letzte Rücktestkerze)",
    stop_loss="Signal-Stop", take_profit="2R ab Limit-Fill", exit_model="wie V1",
    entry_model="Limit an der Triggerlinie, 5 Minuten gültig", cost_profile=C050,
    trades=103, net_usd=940.50, profit_factor=1.35, max_drawdown_usd=447.0,
    eval_results="3 MNQ: 0/198 bis Tag 14, 0/165 bis Tag 30 (Market: 9/165)",
    status="rejected", rejection_reason="Limit verpasst 39 Signale, davon 29 Gewinner (−4.162,50); Nettoeffekt −19,85 USD je Ursprungssignal",
    robustness_checks_done=["1/2 Ticks", "pessimistische/optimistische Fill-Minute"],
    notes="Market chronologisch 142 / 3.849,50, PF 1,86, DD 482,00.")

for key, n, gross, net, pf, dd, t2, t3, m5 in [
    ("s1-ny-vah", 145, -42, -214, 0.96, 936, -691, -758, -1660),
    ("s1-ny-val", 149, -71, -373, 0.94, 1810, -438, -600, -1882),
    ("s1-london-poc", 118, -834, -980, 0.82, 1702, -1143, -1199, -2470),
    ("s1-london-vah", 122, -1363, -1564, 0.71, 1923, -1670, -1723, -2309),
    ("s1-london-val", 106, -759, -886, 0.80, 1276, -930, -974, -2176)]:
    lvl = key.replace("s1-", "").replace("-", " ").upper()
    add(id=key, family="NY POC Reaction (andere Profil-Level)", version="Smart Orderflow V2, Konfiguration S1",
        source_docs=["docs/SMART_ORDERFLOW_V2_RULES.md", "docs/SMART_ORDERFLOW_V2_RESULTS.md"],
        signal_definition=f"V1-Logik (Setup A/B) unverändert, aber am Level Vor-{lvl} der Session des vorherigen Wochentags",
        long_rules="wie ny-poc-reaction-v1", stop_loss="Ungültigkeitspunkt wie V1 (keine R-Grenzen)", take_profit="2R",
        exit_model="V1 (2R bis Close-Out)", trades=n, gross_usd=gross, net_usd=net, profit_factor=pf, max_drawdown_usd=dd,
        status="rejected", rejection_reason="Netto negativ bei 1/2/3 Ticks; Holm 1",
        robustness_checks_done=[f"2/3 Ticks ({t2}/{t3})", f"ohne 5 beste Tage ({m5})", "Monte Carlo", "Drittel", "Holm über 22 Konfigurationen"],
        targets_tested=["2R"], stops_tested=["Ungültigkeitspunkt"])

add(id="ny-poc-v1-regime-sideways", family="NY POC Reaction", version="V2 Konfiguration 17",
    source_docs=["docs/SMART_ORDERFLOW_V2_RESULTS.md"], signal_definition="V1 nur im Regime Seitwärtsmarkt (MarketRegimeEngine)",
    long_rules="wie V1 + Regime = Seitwärts", stop_loss="wie V1", take_profit="2R", exit_model="V1", filters="Regime Seitwärts",
    trades=19, gross_usd=-24, net_usd=-46, profit_factor=0.93, max_drawdown_usd=300,
    status="rejected", rejection_reason="Regime-Filter entfernt die profitablen V1-Trades (herausgefiltert +4.043); 80 V1-Trades lagen in 'Unklarer Markt'")

# ---------------------------------------------------------------- Tagesmanagement (DTM) auf V1
DTM_DOC = ["docs/DAILY_TRADE_MANAGEMENT_RULES.md", "docs/DAILY_TRADE_MANAGEMENT_RESULTS.md"]
for key, rule, n, net, dnet, dd in [
    ("D1", "≥ 2 Trades am Tag → Tagesstopp", 112, 3280.14, -600.60, 483),
    ("D2", "≥ 3 Trades am Tag → Tagesstopp", 132, 3658.54, -222.20, 468),
    ("D3", "≥ 2 Trades in der Session → Sessionstopp", 125, 3522.50, -358.24, 468),
    ("D4", "2 Gewinner in Folge → Tagesstopp", 136, 3815.42, -65.32, 476),
    ("D5", "≥ 2 Trades und Tagesnetto ≥ +2R → Tagesstopp", 136, 3877.42, -3.32, 476),
    ("D6", "Tagesnetto ≥ +2R → Tagesstopp", 132, 3813.04, -67.70, 468),
    ("D7", "Tagesnetto ≥ +3R → Tagesstopp", 135, 3828.70, -52.04, 476),
    ("D8", "2 Verluste in Folge → Tagesstopp", 130, 3712.10, -168.64, 468),
    ("D9", "Tagesnetto ≤ −2R → Tagesstopp", 136, 4040.42, 159.68, 383),
    ("D10", "Tageshoch ≥ +2R und Rückgang ≥ 1R → Tagesstopp", 140, 3942.30, 61.56, 476),
    ("ST1", "SELECTIVE TRADER V1 = D2 ∪ D4 ∪ D8 ∪ D5 ∪ D9", 120, 3872.90, -7.84, 383)]:
    status = "rejected"
    reason = f"Δ Netto {dnet:+.2f} gegen D0; kein Vergleich signifikant (kleinstes Holm-p 0,246 über 77 Vergleiche)"
    note = None
    if key == "D9":
        note = ("Einzige Regel mit Netto-Plus und DD −93; nicht signifikant (Holm 1). Später als 'B' (V1+D9) in LucidFlex-Läufen und als "
                "D1 in V3 (+161,00 bei 0,50 USD/Seite) weiterverwendet; Bestandteil der Tagessteuerung von B/R0 (LUCID_21D_FREEZE.md §4).")
        status = "open"
        reason = None
    if key == "ST1":
        note = "Portfolio ohne Regime +1.618,76 → −43,70 mit ST1. In LucidFlex Intelligent Trader als V1+ST1 bei 3/4 MNQ gerechnet (201/206 bestanden)."
    add(id=f"dtm-{key.lower()}-on-v1", family="Tagesmanagement (DTM)", version="Regeln 2026-12-07",
        source_docs=DTM_DOC, signal_definition="NY POC V1 unverändert (Signale aus ofv2-20261206-201634) + Tagesregel",
        long_rules=f"V1 + {key}: {rule}", short_rules="wie Long (Tagesregel richtungsunabhängig)",
        stop_loss="wie V1", take_profit="2R wie V1", exit_model="V1 + Tagesstopp", filters=f"{key}: {rule}",
        trades=n, net_usd=net, max_drawdown_usd=dd, status=status, rejection_reason=reason,
        robustness_checks_done=["gepaarter Tages-Bootstrap 5.000", "Holm über 77 Vergleiche", "Bonferroni über 2.106 Zellen"],
        notes=note)

# ---------------------------------------------------------------- LucidFlex-Kontoläufe auf V1
add(id="lucidflex50k-a-v1-fixed", family="Lucid-Kontosimulation", version="LucidFlex 50K Erstlauf (lucid-20261207-000539)",
    source_docs=["docs/LUCIDFLEX_50K_RULES.md", "docs/LUCIDFLEX_50K_RESULTS.md"],
    signal_definition="Variante A = NY POC V1 unverändert", long_rules="wie V1", stop_loss="wie V1", take_profit="2R",
    exit_model="V1 + Kontoregeln (Ziel 3.000, MLL 2.000 EOD, DLL 1.200, Consistency 40 %)",
    position_size="1–5 MNQ fest (Netto × n)", trades=142, net_usd=3880.74,
    eval_results=("231 Starts je Größe, Horizont = Datenende. Offen-Modus bestanden 1/2/3/4/5 MNQ: 128/162/184/151/119, verloren 0/0/0/55/89. "
                  "Realisiert-Modus: 128/162/184/206/170. Median HT bis Bestehen 1 MNQ 58."),
    funded_results="≥1 Auszahlung (offen): 1 MNQ 0/128, 2 MNQ 140/162, 3 MNQ 162/184, 4 MNQ 109/151, 5 MNQ 90/119",
    status="rejected", rejection_reason="Keine Strategie-Entscheidung; Bestehen dauert bei 1 MNQ ~56 Handelstage, Größe erhöht Verluste",
    robustness_checks_done=["Slippage 1/2/3", "offen vs. realisiert"], sizes_tested=["1", "2", "3", "4", "5 MNQ fest"],
    notes="Gebühr hier 0,39 USD/Seite (nicht Lucid-Gebühr 0,50). Überlappende Starts, keine Wahrscheinlichkeit.")
add(id="lucidflex50k-b-v1-d9", family="Lucid-Kontosimulation", version="LucidFlex 50K Erstlauf, Variante B",
    source_docs=["docs/LUCIDFLEX_50K_RESULTS.md", "docs/LUCIDFLEX_INTELLIGENT_TRADER.md"],
    signal_definition="V1 + Tageslimit −2R (D9)", long_rules="wie V1 + D9", stop_loss="wie V1", take_profit="2R",
    exit_model="V1 + D9 + Kontoregeln", position_size="1–5 MNQ fest", trades=136, net_usd=4040.42,
    eval_results="Offen: 1–5 MNQ bestanden 129/162/184/206/153, verloren 0/0/0/0/53. Intelligent Trader (OpenSure): 3 MNQ 204, 4 MNQ 206.",
    funded_results="B·4 MNQ realisiert: einziges Szenario mit 5 Auszahlungen (6 Konten); Einzelkonto realisiert 6.156,04 USD Trader-Anteil",
    status="rejected", rejection_reason="Wirkung nur bei 4–5 MNQ und pfadabhängig an wenigen Tagen; D9 im DTM-Lauf nicht signifikant",
    sizes_tested=["1", "2", "3", "4", "5 MNQ fest"], robustness_checks_done=["Slippage 1/2/3", "offen vs. realisiert"],
    notes="Gebühr 0,39 USD/Seite.")
add(id="lucid-itv1-consistency-c1-c4", family="Lucid-Kontosimulation", version="Intelligent Trader V1 (ltr-20261207-010658)",
    source_docs=["docs/LUCIDFLEX_INTELLIGENT_TRADER.md"], signal_definition="V1 + Consistency-Bremsen C1–C4",
    long_rules="C1: Stopp nach 2 Gewinnern; C2: ab +1.000 Tagesgewinn; C3: ab Tagesziel +600; C4: nach ≥ 2 Trades mit positivem Tag",
    stop_loss="wie V1", take_profit="2R", exit_model="V1 + C-Regel", position_size="3 bzw. 4 MNQ fest",
    eval_results="OpenSure 3 MNQ bestanden C1/C2/C3/C4: 204/204/204/127 (C4 46 verloren); 4 MNQ: 179/152/180/121",
    status="rejected", rejection_reason="Keine Verbesserung gegen R0; C4 verliert Konten", sizes_tested=["3 MNQ", "4 MNQ"])
add(id="lucid-itv1-risk-r1-r4", family="Lucid-Kontosimulation", version="Intelligent Trader V1",
    source_docs=["docs/LUCIDFLEX_INTELLIGENT_TRADER.md"], signal_definition="V1 mit Risikomodellen",
    long_rules="R1 festes Budget; R2 halbes Budget bei weitem Stop; R3 halbes Budget ab 500 DD; R4 Budget ≤ 25 % Abstand zur Grenze",
    stop_loss="wie V1", take_profit="2R", exit_model="V1 + Kontoregeln", position_size="Risikobudget (150/250/400 USD)",
    eval_results="OpenSure bestanden: R1-150 142, R1-250 145, R1-400 120 (111 offen), R2-250 127, R3-250 177, R4-250 182; 0 Kontoverluste",
    status="rejected", rejection_reason="Langsamer oder viele unentschiedene Starts; keine Empfehlung",
    sizes_tested=["R1 150", "R1 250", "R1 400", "R2 250", "R3 250", "R4 250", "V1+D9 R1 250"])
add(id="lucid-itv1-payout-p0-p3", family="Lucid-Kontosimulation", version="Intelligent Trader V1",
    source_docs=["docs/LUCIDFLEX_INTELLIGENT_TRADER.md"], signal_definition="V1 (A-R0-2/3, B-R0-4) mit Auszahlungspolitik",
    long_rules="P0 frühestmöglich; P1 nur mit 1.000 Restabstand; P2 Teilbetrag mit 750 Puffer; P3 alle 10 Börsentage",
    stop_loss="wie V1", take_profit="2R", exit_model="Kontoregeln", position_size="2/3/4 MNQ fest",
    funded_results="A-R0-3: P0 162 mit Auszahlung, Verlust nach Ausz. 16; P1 0 Verluste nach Ausz., Ø Trader je Funded 2.410,17",
    status="rejected", rejection_reason="Reine Entnahmepolitik, keine Strategieänderung; keine Empfehlung")

# ---------------------------------------------------------------- OIP / 21 Tage
OIP_SIG = ("Opening-Impulse-Pullback: 15-min-Eröffnungsrange; erste vollständige 5m-Kerze schließt jenseits der Range und des VWAP; "
           "erster Rücklauf binnen 10 1m-Kerzen berührt die Range und hält; Bestätigungskerze c = p+1 schließt über Hoch(p) und VWAP")
add(id="oip-d-standalone", family="Opening-Impulse-Pullback (OIP)", version="21D-Freeze 2026-12-07, Modell M2",
    source_docs=["docs/LUCID_21D_FREEZE.md", "docs/LUCID_21D_RESULTS.md"], signal_definition=OIP_SIG + "; zusätzlich Delta(p) ≤ 0 und Delta(c) > 0",
    long_rules="Aktivierung Long, Pullback-Berührung Range-Hoch, Delta-Bedingung, max. 1 Versuch je Session",
    stop_loss="min(Tief p, Tief c) − 1 Tick; keine R-Grenzen", take_profit="2R ab Fill", exit_model="Stop/2R/Close-Out",
    cost_profile=C050, trades=13, net_usd=855.00, profit_factor=2.68, max_drawdown_usd=311.0, filters="Delta (OIP-Δ)",
    eval_results="3 MNQ: 0/183 bis Tag 21, 0/165 bis Tag 30",
    status="rejected", rejection_reason="13 Signale in 448 Sessions; Plus hängt am November; ohne 5 beste Tage −437",
    robustness_checks_done=["1/2/3 Ticks (855/854/853)", "ohne 5 beste Tage"], sessions_evaluated_separately=True,
    notes="London 103 / NY 752. Abdeckung: Aktivierung 442, Rücklauf 310, OIP-P 34, OIP-D 13.")
add(id="v1-plus-oip-p-m3", family="Opening-Impulse-Pullback (OIP)", version="21D Modell M3 (= Signal B)",
    source_docs=["docs/LUCID_21D_RESULTS.md", "docs/LUCID_V3_RESULTS.md"], signal_definition="V1 + OIP-P (ohne Delta), OIP nur ohne V1-Einstieg am Kontotag",
    long_rules="V1-Regeln + OIP-P", stop_loss="V1-Stop bzw. min(Tief p, c) − 1 Tick", take_profit="2R", exit_model="Stop/2R/Close-Out",
    position_size="1 MNQ (fortlaufend) bzw. 3 MNQ (Konto); Tagessteuerung max. 2 Einstiege + D9",
    cost_profile=C050, trades=138, net_usd=3678.00, profit_factor=1.78, max_drawdown_usd=790.0,
    eval_results="3 MNQ: 4/183 bis Tag 21, 13/165 bis Tag 30, 0 verloren",
    status="rejected", rejection_reason="Ziel (mehr 21-Tage-Pässe als bei Delta-Variante robust) verfehlt; als B ohne Pauschallimit weitergeführt → B/R0",
    robustness_checks_done=["1/2/3 Ticks (3.678/3.530/3.498)", "ohne 5 beste Tage 1.478,50"], sessions_evaluated_separately=True,
    notes="London 792 / NY 2.886. 30 Ergänzungstrades (+536,50), 3 verdrängte V1-Trades.")
add(id="v1-plus-oip-d-m4", family="Opening-Impulse-Pullback (OIP)", version="21D Modell M4 (= Signal C in V3)",
    source_docs=["docs/LUCID_21D_RESULTS.md", "docs/LUCID_V3_RESULTS.md"], signal_definition="V1 + OIP-Δ (mit Delta)",
    long_rules="V1 + OIP-Δ", stop_loss="wie V1 / OIP", take_profit="2R", exit_model="Stop/2R/Close-Out",
    position_size="1 MNQ fortlaufend / 3 MNQ Konto, max. 2 Einstiege + D9", cost_profile=C050,
    trades=123, net_usd=3728.50, profit_factor=1.94, max_drawdown_usd=604.50,
    eval_results="3 MNQ: 0/183 bis Tag 21, 8/165 bis Tag 30. V3 C-D5: 9/183, 18/165, 57/129 bis Tag 60",
    status="rejected", rejection_reason="Ziel verfehlt (0 zusätzliche 21-Tage-Pässe, DD höher als M1); V3: nicht signifikant (C-D1 p 0,07, Holm 1)",
    robustness_checks_done=["1/2/3 Ticks", "ohne 5 beste Tage 1.777,50", "Holm (V3)"], sessions_evaluated_separately=True,
    notes="London 823,50 / NY 2.905. Delta halbiert die Ergänzung (30 → 12 Trades), hebt PF 1,78 → 1,94.")
add(id="v1-daycontrol-alt", family="NY POC Reaction", version="21D Modell M1 / V3 A-ALT",
    source_docs=["docs/LUCID_21D_RESULTS.md", "docs/LUCID_V3_RESULTS.md"], signal_definition="V1 mit Tagessteuerung max. 2 Einstiege je Kontotag + D9",
    long_rules="wie V1", stop_loss="wie V1", take_profit="2R", exit_model="V1 + Tagessteuerung", cost_profile=C050,
    trades=111, net_usd=3340.50, profit_factor=1.97, max_drawdown_usd=486.50,
    eval_results="3 MNQ: 0/183 bis Tag 21, 0/165 bis Tag 30, 33/129 bis Tag 60",
    status="rejected", rejection_reason="Pauschallimit kostete 30 Trades und −594 USD (V3: 'V1 unnötig beschränkt')",
    sessions_evaluated_separately=True, notes="London 720,50 / NY 2.620.")

V3_DOC = ["docs/LUCID_V3_FREEZE.md", "docs/LUCID_V3_RESULTS.md"]
add(id="lucid-v3-a-v1-d0-d5", family="Lucid V3 Tagessteuerung", version="Adaptive Trader V3 (lv3-20261207-043012)",
    source_docs=V3_DOC, signal_definition="A = V1 allein × Tagesregel D0–D5 (D0 keine, D1 = D9, D2 max. 2, D3 ≥2 Trades & +2R, D4 ≥2 Trades & +1,5R, D5 +2R)",
    long_rules="V1 + Dx", stop_loss="wie V1", take_profit="2R", exit_model="V1 + Tagesregel", cost_profile=C050,
    position_size="1 MNQ fortlaufend, 3 MNQ Konto", trades=142, net_usd=3849.50, max_drawdown_usd=482.0,
    eval_results=("3 MNQ bestanden Tag 21/30/60: D0 2/9/40, D1 2/9/42, D2 0/0/26, D3 2/9/45, D4 2/9/49, D5 4/7/49 (Starts 183/165/129). "
                  "Netto D1 4.010,50 (DD 384), D2 3.255,50, D3 3.847,50, D4 3.760, D5 3.784 (DD 469)"),
    funded_results="A-D0: Auszahlung ≤ 60 T bei 4 Konten; 0 Funded verloren",
    status="rejected", rejection_reason="Keine Konfiguration robust besser als A-D0 (Holm 1,0 überall)",
    robustness_checks_done=["Monte Carlo 10.000 (5-Tage-Blöcke)", "ohne beste Tage", "Holm über 17 Vergleiche", "nicht überlappende Fenster", "2/3 Ticks"],
    sessions_evaluated_separately=True, notes="Netto/DD-Werte in der Zeile = A-D0. Engpass laut Dokument: zu wenige Signale (180 von 183 Fenstern).")
add(id="lucid-v3-b-v1-oipp-d0-d5", family="Lucid V3 Tagessteuerung", version="V3",
    source_docs=V3_DOC, signal_definition="B = V1 + OIP ohne Delta × D0–D5", long_rules="V1 + OIP-P + Dx", stop_loss="wie V1/OIP",
    take_profit="2R", exit_model="Tagesregel", cost_profile=C050, net_usd=4777.00, max_drawdown_usd=785.50,
    eval_results="B-D0 8/13/55, B-D5 10/21/56 (Tag 21/30/60); MC 21/30 Tage B-D5 2,3 %/9,0 %",
    status="rejected", rejection_reason="Nicht signifikant (B-D0 p 0,12, Holm 1); DD > 1,25 × 482",
    notes="Netto/DD = B-D0 (fortlaufend, 1 MNQ). B-D0 ist die Signalbasis von B/R0 ohne Pauschallimit.")
add(id="lucid-v3-c-v1-oipd-d0-d5", family="Lucid V3 Tagessteuerung", version="V3",
    source_docs=V3_DOC, signal_definition="C = V1 + OIP mit Delta × D0–D5", long_rules="V1 + OIP-Δ + Dx", stop_loss="wie V1/OIP",
    take_profit="2R", exit_model="Tagesregel", cost_profile=C050, net_usd=4865.50, max_drawdown_usd=482.50,
    eval_results="C-D0 6/11/45, C-D1 6/11/50, C-D3 7/11/54, C-D5 9/18/57",
    status="rejected", rejection_reason="Kleinstes p 0,069 (C-D1), Holm 1; Plus hängt am November",
    notes="Netto/DD = C-D1 (bester Wert, +1.016 gegen A-D0).")

# ---------------------------------------------------------------- Eval30 / E60
E30 = ["docs/LUCID_EVAL30_FREEZE.md", "docs/LUCID_EVAL30_RESULTS.md", "docs/LUCID_E60_REGISTER.md", "docs/LUCID_E60_RESULTS.md"]
add(id="eval30-a-r0", family="Lucid Eval30/E60", version="Eval30 (e30-20261210-192233) + E60",
    source_docs=E30, signal_definition="A = NY POC V1", long_rules="wie V1", stop_loss="wie V1", take_profit="2R", exit_model="V1 + Kontoregeln",
    position_size="3 MNQ fest", cost_profile=C050, net_usd=11548.50,
    eval_results="LucidFlex 50K: ≤T7 0, ≤T14 0, ≤T21 2, ≤T30 9 von 165; Tag 45 38; Tag 60 60/165 (fair 40/129); 2 Ticks 57/37; LucidPro ≤T30 11",
    funded_results="Pässe Okt/Nov → Auszahlung nicht beurteilbar",
    status="reference", rejection_reason=None, sizes_tested=["3 MNQ fest"],
    notes="Netto = 3 MNQ fortlaufend ohne Kontoregeln (Eval30-Kontrolle). Referenzmodell für A/R0, schwächer als B/R0.")
add(id="eval30-a-r1-300usd", family="Lucid Eval30/E60", version="Eval30", source_docs=E30,
    signal_definition="V1 mit Größe floor(300 USD / Risiko je Kontrakt)", long_rules="wie V1", stop_loss="wie V1", take_profit="2R",
    exit_model="V1 + Kontoregeln", position_size="R1 Budget 300 USD", cost_profile=C050,
    eval_results="≤T21 3, ≤T30 16 von 165, 0 verloren, 27 blockiert; 90 % der Zusatzpässe auf 3 Tagen",
    status="rejected", rejection_reason="Mehr Pässe nur durch Ballung auf wenigen Tagen, 27 blockierte Konten", sizes_tested=["R1 300 USD"])
add(id="eval30-a-r2-450usd", family="Lucid Eval30/E60", version="Eval30", source_docs=E30,
    signal_definition="V1 mit Größe floor(450 USD / Risiko je Kontrakt)", long_rules="wie V1", stop_loss="wie V1", take_profit="2R",
    exit_model="V1 + Kontoregeln", position_size="R2 Budget 450 USD", cost_profile=C050,
    eval_results="≤T14 6, ≤T21 17, ≤T30 40 von 165, 17 verloren (alle am 08.10.), 21 blockiert",
    funded_results="26 beobachtbar: 12 Auszahlung, 14 vorher verloren",
    status="rejected", rejection_reason="17 Kontoverluste an einem Tag; Größe nutzt Puffer ohne Raum für Fill-Slippage", sizes_tested=["R2 450 USD"])
add(id="b-r0", family="NY POC + Eröffnungs-Pullback (B/R0)", version="Eval30 B/R0, eingefroren; E60; ATAS-Demo 1.0.0+9c76e1bd",
    source_docs=E30 + ["docs/LUCID_MONEY_RESULTS.md", "docs/LUCID_FORWARD_REGISTER.md", "docs/ATAS_DEMO_STRATEGY.md",
                       "docs/AMT_IDEAS_RESULTS.md", "docs/EVAL_SEARCH_2026-12-11.md"],
    signal_definition="V1 (NY-POC Vortag) + OIP-P (Eröffnungsimpuls-Pullback ohne Delta); OIP-P nur vor dem ersten V1-Einstieg des Tages; eine Position",
    long_rules="V1-Regeln oder OIP-P-Regeln (LUCID_21D_FREEZE.md §2 Regeln 1–6, 8, 9)",
    stop_loss="Signalstop (V1-Ungültigkeitspunkt bzw. OIP min(Tief p, c) − 1 Tick)", take_profit="2R ab tatsächlichem Fill",
    exit_model="Stop / 2R / Close-Out; DLL 1.200 (Kontomodell); kein persönlicher Tagesstopp", position_size="3 MNQ fest",
    cost_profile=C050,
    eval_results=("LucidFlex 50K, 1 Tick: 0/165 bis Tag 14, 10/165 bis Tag 21, 15/165 bis Tag 30, 49 bis Tag 45, 81/165 bis Tag 60 "
                  "(0 verloren, 1 zuletzt risikoblockiert, 14 Daten fehlen), fair 59/129. 2 Ticks: 15 / 73 / 51. LucidPro ≤T30 32. "
                  "H14 (Starts ab 01.04.): 0 bis Tag 14."),
    funded_results=("E60: 81 Pässe, 40 beobachtbar → 40 erste Auszahlung, 0 verloren (1 Tick); 2 Ticks 26 von 35. Geldlauf: Median an "
                    "dich bis Tag 90 = 0 USD, Tag 120 = 504,90; 0 von 129 Konten mit zwei Folgeblöcken ≥ 1.400 USD."),
    status="reference",
    robustness_checks_done=["1/2 Ticks", "Paarung gegen A/R0 auf identischen Starts", "Konzentration auf entscheidende Tage",
                            "Stresstest ohne 25.06./31.07./20.10. (Geldlauf)", "Kontrollreproduktion in E60/H14/AMT/Money"],
    stops_tested=["Signalstop"], targets_tested=["2R"], sizes_tested=["3 MNQ fest (R0)", "R1 300 USD", "R2 450 USD"],
    sessions_evaluated_separately=False,
    notes=("Zusatzpässe gegen A/R0 (Tag 30): 6, zu 100 % auf 20.10. und 31.07.; die 66 nachträglichen Pässe bis Tag 60 hängen an 3 Tagen "
           "(20.10., 31.07., 25.06.). Fortlaufendes 1-MNQ-Netto nicht direkt ausgewiesen; nächster Wert V3 B-D0 4.777,00 / DD 785,50. "
           "Vorwärtstest: 0 neue Sessions (Stand Register). ATAS-Demo: 0 Demo-Trades nachgewiesen."))
add(id="eval30-b-r1-300usd", family="Lucid Eval30/E60", version="Eval30 + E60", source_docs=E30,
    signal_definition="V1 + OIP-P, Größe floor(300 USD / Risiko)", long_rules="wie B/R0", stop_loss="wie B/R0", take_profit="2R",
    exit_model="Kontoregeln", position_size="R1 300 USD", cost_profile=C050,
    eval_results="≤T21 2, ≤T30 28/165 (29 blockiert); Tag 60 64 · 0 verloren/55 blockiert; 2 Ticks 57 · 39/30; fair 51/44",
    status="rejected", rejection_reason="Bis Tag 60 weniger Pässe als B/R0 und 55 risikoblockierte Konten", sizes_tested=["R1 300 USD"])
add(id="eval30-b-r2-450usd", family="Lucid Eval30/E60", version="Eval30 + E60", source_docs=E30,
    signal_definition="V1 + OIP-P, Größe floor(450 USD / Risiko)", long_rules="wie B/R0", stop_loss="wie B/R0", take_profit="2R",
    exit_model="Kontoregeln", position_size="R2 450 USD", cost_profile=C050,
    eval_results="≤T14 5, ≤T21 22, ≤T30 47/165, 0 verloren, 42 blockiert (2 Ticks: 18 verloren); Tag 60 74 · 1/54; 2 Ticks 71 · 33/37; fair 66/63",
    funded_results="40 beobachtbar → 30 Auszahlung (7 verschiedene Tage), 10 offen",
    status="rejected", rejection_reason="Bei 2 Ticks 18 Kontoverluste am 09.10.; viele blockierte Konten; Tage mit −1.148 bis −1.200",
    sizes_tested=["R2 450 USD"])

# ---------------------------------------------------------------- X30
X30 = ["docs/LUCID_X30_REGISTER.md", "docs/LUCID_X30_RESULTS.md"]
add(id="x30-a-e0-r450-d600", family="Lucid X30 Variantengitter", version="X30 (x30-20261210-225100), Auswahl aus 120",
    source_docs=X30, signal_definition="V1 · Ziel 2R · ≤ 450 USD Risiko je Trade · eigener Tagesstopp 600 USD",
    long_rules="wie V1", stop_loss="wie V1", take_profit="2R", exit_model="E0 + persönlicher Tagesstopp 600 USD",
    position_size="R450 (max. 30 Kontrakte)", cost_profile=C050,
    eval_results="Entwicklung (Ende ≤ 31.07., 87 Starts) Score 10; Prüfung ab 01.08. (57 Starts, 30 Tage): 1 Tick 19 bestanden (B/R0 13), 2 Ticks 7 (B/R0 13)",
    status="rejected", rejection_reason="Vorteil hängt an 1 Tick; bei 2 Ticks weniger Pässe als B/R0",
    robustness_checks_done=["zeitliche Trennung Entwicklung/Prüfung", "1/2/3 Ticks"], sizes_tested=["F3", "F5", "R300", "R450", "R600"],
    stops_tested=["V1-Stop"], targets_tested=["E0 2R", "E1 Trailing ab +1R", "E2 2R max. 30 min"])
add(id="x30-b-r2-personal-daystop", family="Lucid X30 Variantengitter", version="X30", source_docs=X30,
    signal_definition="B/R2 (V1 + OIP-P, ≤ 450 USD) mit persönlichem Tagesstopp D450/D600/D900", long_rules="wie B/R2",
    stop_loss="wie B/R0", take_profit="2R", exit_model="Tagesstopp LtRisk.DayStopUsd", position_size="R450", cost_profile=C050,
    eval_results=("30 Tage, 165 Starts, bestanden/verloren/festgefahren: ohne 47/0/42 (2T 39/18/25); D450 41/12/23 (2T 28/30/5); "
                  "D600 48/0/28 (2T 34/0/28); D900 49/0/43 (2T 36/18/25)"),
    status="open", rejection_reason=None,
    notes="D600 entfernt bei 2 Ticks alle 18 Verluste; nicht in B/R0 übernommen (LUCID_MONEY_REGISTER: kein 600-USD-Tagesstopp).")
add(id="x30-exit-grid-e1-e2", family="Lucid X30 Variantengitter", version="X30", source_docs=X30,
    signal_definition="A/B × E1 (Trailing ab +1R) / E2 (2R max. 30 min) × Größe × Tagesstopp", long_rules="wie V1 bzw. B",
    stop_loss="wie V1", take_profit="E1 Trailing ab +1R ohne Ziel; E2 2R max. 30 min", exit_model="E1/E2", cost_profile=C050,
    eval_results="Mittel über Varianten (Pässe/verloren): E0 30,8/3,0 (2T 24,7/8,4); E1 31,2/4,6 (2T 29,3/5,9); E2 28,4/3,3 (2T 30,5/6,9)",
    status="rejected", rejection_reason="Kein Ausstieg erzeugt einen Kandidaten; Trailing hilft nur bei höherer Slippage etwas",
    targets_tested=["E0", "E1", "E2"])

# ---------------------------------------------------------------- H14
H14 = ["docs/LUCID_H14_REGISTER.md", "docs/LUCID_H14_RESULTS.md"]
H14C = "Exit R2T30 (2R, Strukturstop, Zeitausstieg 30 min); R 1–25 Punkte; Einstieg ab Kerzenindex 15; max. 3 Einstiege/Session"
for hid, sig, lr, stop, a, b, c, extra in [
    ("h1-efficiency-per-delta", "Preisfortschritt je Delta (Leichtigkeit): e = |P5| / max(|D5|,1)",
     "sign(P5)=sign(D5), |D5| ≥ P60, |P5| ≥ P60, e ≥ P80 → Einstieg in Richtung P5", "Extrem der Kerzen t−4..t ± 1 Tick",
     "H1a 259 Tr / −324,00 / PF 0,95", "H1b 485 / −1.346,50 / 0,87", "H1c 350 / −95,50 / 0,99",
     "NY praktisch ohne Trades wegen R ≤ 25 Punkte → H1 in New York nicht beurteilt"),
    ("h2-acceptance-outside-va", "Akzeptanz außerhalb der Vortages-Value-Area (Volumenanteil jenseits VAH/VAL ≥ 0,60)",
     "t ∈ [t0+10, t0+45], Close jenseits Grenze, A ≥ 0,60 → Ausbruchsrichtung", "Grenze ∓ 2 Ticks",
     "H2a 31 / −119,50 / 0,81", "H2b 38 / +27,50 / 1,04", "H2c 18 / +201,00 / 1,89",
     "Viele Signale durch R-Grenze (Stop an VA-Grenze zu weit) verloren; 15 Sessions ohne Vorsession-VA"),
    ("h3-compression-retest", "Kompression (R15 ≤ 0,6 × Median) dann erster gehaltener Rücktest",
     "Ausbruch über Box-Hoch + 1 Tick binnen 20, Rücktest binnen 10 gehalten", "min(Low Rücktest, Box-Hoch) − 1 Tick",
     "H3a 260 / −858,00 / 0,72", "H3b 140 / −255,00 / 0,86", "H3c 871 / −2.667,00 / 0,79",
     "Kompression filtert etwas besser als Kontrolle, beide negativ"),
    ("h4-failed-counter-impulse", "Gescheiterter Gegenimpuls: starke Gegen-Delta-Kerze ohne Preiswirkung im Trend, danach Bruch",
     "|P30| ≥ P60, Gegenkerze |δ| ≥ P85, Bruch ihres Extrems binnen 5 → Trendrichtung", "anderes Extrem der Gegenkerze ∓ 1 Tick",
     "H4a 24 / +10,00 / 1,02", "H4b 3 / +57,50 / 2,19", "H4c 585 / +231,50 / 1,02",
     "H4b als 'nicht qualifiziert' durch Konten gerechnet: 0 Pässe in allen Horizonten")]:
    add(id=hid, family="H14 Marktverhalten", version="H14-Register 2026-12-10 (a/b/c)", source_docs=H14,
        signal_definition=sig, long_rules=lr, stop_loss=stop, take_profit="2R, Zeitausstieg 30 min", exit_model=H14C,
        cost_profile=C050, eval_results=f"Walk-Forward April–November: 0 von 8 Monaten freigegeben. Stufe A (1 MNQ, 1 Tick): {a}; {b}; {c}",
        status="rejected", rejection_reason="Walk-Forward-Gate nie bestanden; jede positive Zeile ohne 3 beste Tage negativ",
        robustness_checks_done=["rollierender Walk-Forward (Monatsblöcke)", "1/2/3 Ticks", "ohne 3 beste Tage", "Kontrolle c", "kein Zukunftswissen 28.608/28.608"],
        stops_tested=[stop], targets_tested=["R2T30"], notes=extra)

# ---------------------------------------------------------------- AMT M1–M3
AMT = ["docs/AMT_IDEAS_REGISTER.md", "docs/AMT_IDEAS_RESULTS.md"]
AMTX = "R2T30 (2R, Strukturstop, Zeitausstieg 30 min), R 1–25 Punkte, Einstieg ab Index 15"
add(id="amt-m1-london-inventory", family="AMT-Mechanismen", version="AMT-Register 2026-12-13", source_docs=AMT,
    signal_definition="London-Inventar I = (Open NY − London-VWAP) / London-Range; I ≥ +0,5 und Bruch unter Tief Kerzen 0–4 (Index 5–30) + Σδ(t−2..t) < 0 → Short",
    long_rules="spiegelbildlich bei I ≤ −0,5", short_rules="I ≥ +0,5, Bruch unter Eröffnungstief, Delta negativ", sessions="nur New York 09:30–12:00 ET",
    stop_loss="höchstes Hoch Kerzen 0..t + 1 Tick", take_profit="2R", exit_model=AMTX, cost_profile=C050, trades=0,
    eval_results="58 Rohsignale (M1a), 214 in Kontrolle – alle mit Stop > 25 Punkten verworfen",
    status="no_trades", rejection_reason="Alle Stops über der gemeinsamen R-Grenze 25 Punkte; engerer Stop wäre neues Register",
    notes="Echtes Overnight-Inventar mangels Daten nicht messbar; London nur Ersatz.")
add(id="amt-m2-vwap-band-return", family="AMT-Mechanismen", version="AMT-Register", source_docs=AMT,
    signal_definition="Rückkehr ins VWAP ± 2σ-Band nach ≤ 10 Kerzen außerhalb, δ(t) < 0 → Short (a); b ohne Delta; c Kontrolle ohne Volumen",
    long_rules="spiegelbildlich unten", stop_loss="Extrem seit Beginn des Ausflugs + 1 Tick", take_profit="2R", exit_model=AMTX,
    cost_profile=C050, trades=739, net_usd=-2251, filters="Delta (a)",
    eval_results="M2a 1/2 Ticks −2.251/−2.779; M2b 846 / −1.849; M2c 869 / −1.517. Konto B/R0+M2: Tag 30 34 statt 15, Tag 60 61 statt 81, 10 verloren, 51 blockiert",
    status="rejected", rejection_reason="Negativ und schlechter als eigene Kontrolle; Delta macht es schlechter",
    robustness_checks_done=["1/2 Ticks", "ohne 3 beste Tage", "vor/ab 01.08.", "Kontrolle c"])
add(id="amt-m3-poc-migration", family="AMT-Mechanismen", version="AMT-Register", source_docs=AMT,
    signal_definition="POC-Wanderung P(t) − P(t−20) ≥ 0,5 × OR; erster gehaltener Rücklauf zum neuen POC mit δ ≥ 0 → Long",
    long_rules="binnen 15 Kerzen nach Wanderung nach oben: Low ≤ P + 1 Tick, Close > P, δ ≥ 0", stop_loss="min(Low, P) − 1 Tick",
    take_profit="2R", exit_model=AMTX, cost_profile=C050, trades=487, net_usd=-3319, filters="Delta (a)",
    eval_results="M3a 1/2 Ticks −3.319/−3.701; M3b 563 / −2.903; M3c 1.040 / −3.824. Konto B/R0+M3: Tag 60 59 statt 81",
    status="rejected", rejection_reason="Negativ; je Trade schlechter als Kontrolle", robustness_checks_done=["1/2 Ticks", "ohne 3 beste Tage", "vor/ab 01.08.", "Kontrolle c"])

# ---------------------------------------------------------------- Rauschband
add(id="noise-area-na", family="Rauschband (Zarattini/Aziz/Barbon 2024)", version="E60-Register 2026-12-11",
    source_docs=["docs/LUCID_E60_REGISTER.md", "docs/LUCID_E60_RESULTS.md"],
    signal_definition="Band O·(1 ± σ(m)), σ(m) = Mittel |Close(m)/Open(0) − 1| der 14 vorherigen NY-Sessions; Prüfung nur 10:00/10:30/11:00/11:30",
    long_rules="Flat und Schluss > oberes Band → Long; Ausstieg wenn Schluss < max(oberes Band, VWAP); Drehen jenseits Gegenband",
    sessions="nur New York 09:30–12:00 ET, Close-out 11:55", stop_loss="Band/VWAP-Linie (deklariertes Risiko max(|Schluss − Stoplinie|, O·σ))",
    take_profit="kein Ziel; Ausstieg an Band/VWAP oder 11:55", exit_model="Band/VWAP an Prüfzeiten, Close-out 11:55",
    entry_model="Entscheidung mit Schluss der Minute vor der Prüfzeit, Market zum Open der Prüfminute", cost_profile=C050,
    trades=161, net_usd=1741.50, max_drawdown_usd=3174,
    eval_results="B/R0+NA Tag 60: 86 Pässe, 37 verloren, 28 blockiert (Ref. 81/0/1); A/R0+NA 96 / 11 verloren",
    status="rejected", rejection_reason="Stufe-1-Gate: ohne 3 beste Tage −847,50; Kontomodell mit mehr verlorenen/blockierten Konten",
    robustness_checks_done=["1/2 Ticks (1.741,50/1.580,50)", "ohne 3 beste Tage", "vor/ab 01.08. (228,50/1.513)", "Kontrollen K1 (552) und K2 (−833)"],
    notes="Schlägt beide Kontrollen; 3 Tage tragen das Ergebnis. Gap-Anpassung und Halten bis 16:00 nicht übertragbar (Daten enden 12:00).")

# ---------------------------------------------------------------- Geld / Cashflow / Vorwärts
add(id="b-r0-money-p0", family="NY POC + Eröffnungs-Pullback (B/R0)", version="Geldlauf mny-20261211-015000",
    source_docs=["docs/LUCID_MONEY_REGISTER.md", "docs/LUCID_MONEY_RESULTS.md"], signal_definition="B/R0 unverändert; Entnahmeregel P0",
    long_rules="wie B/R0", stop_loss="wie B/R0", take_profit="2R", exit_model="Kontoregeln + P0", position_size="3 MNQ fest", cost_profile=C050,
    eval_results="Pässe bis Tag 60: B 81 / A 60 (Kontrolle gegen E60 bestanden)",
    funded_results="Ab Eval-Start an dich: Tag 30/60/90/120 Median 0/0/0/504,90, Mittel 0/35,31/178,13/637,86; 2 Ticks 19 Evals verloren",
    status="reference", notes="Kein neues Signal – Geldmodell der Referenz. Kaufpreis nicht belegt (HTTP 403).")
add(id="b-r0-cashflow-abc", family="NY POC + Eröffnungs-Pullback (B/R0)", version="Cashflow cfl-20261212-235836",
    source_docs=["docs/LUCID_CASHFLOW_REGISTER.md", "docs/LUCID_CASHFLOW_RESULTS.md", "docs/LUCID_FLEX_VS_PRO.md"],
    signal_definition="B/R0 Funded; Entnahme A sofort Maximum, B sofort 500, C erst mit 1.000 Zusatzpuffer; Flex vs. Pro",
    long_rules="wie B/R0", stop_loss="wie B/R0", take_profit="2R", exit_model="Funded-Regeln", position_size="3 MNQ fest", cost_profile=C050,
    funded_results="Mittel je Konto Tag 120 (jeder Handelstag als Start): Flex gesamt C 2.481 / A 1.888 / B 895; Pro A 1.958; Flex A Restpuffer min. 412 nach 1. Auszahlung; Pro verliert kein Konto",
    status="reference", notes="Nur 15 verschiedene Funded-Starttage in der Primärbasis. Lesart 'gesamt' vs. 'zyklus' ungeklärt.")
add(id="b-r0-forward-test", family="NY POC + Eröffnungs-Pullback (B/R0)", version="Vorwärtstest (Freeze 2026-12-11T02:30Z)",
    source_docs=["docs/LUCID_FORWARD_REGISTER.md", "docs/HANDOFF_CURRENT_STATE.md"],
    signal_definition="B/R0 unverändert auf neuen Live-Sessions (ATAS-Rohstrom)", long_rules="wie B/R0", stop_loss="wie B/R0",
    take_profit="2R", exit_model="wie B/R0", position_size="3 MNQ fest, ein Konto", cost_profile=C050,
    data_resolution="1m aus echten Einzeltrades (Live-Mitschnitt)", trades=0,
    status="blocked_by_data", rejection_reason=None,
    data_quality_notes="Session zählt nur vollständig (Lücken ≤ 60 s) und mit NY-Vortagsprofil; sonst 'Daten fehlen'",
    notes="Stand Handoff: 0 neue Sessions, 0 Trades, Konto nicht gestartet (NY-Vortagsprofil fehlt bzw. nur gruppierte Kerzen).")

# ---------------------------------------------------------------- POI-Momentum
POI = ["docs/POI_MOMENTUM_RULES.md"]
POISIG = "POI-Katalog (prev London/NY Hoch/Tief, Profile VAH/POC/VAL, LVN, HVN, Session-VWAP), Reaktion Setup A/B am Level (1m)"
for pid, var, n, net, pert, pf, dd, t1, note, status, reason in [
    ("poi-mom-preis-2r", "preis (keine Zusatzbedingung), Ziel 2R", 2626, -5727.28, -2.18, 0.94, 11807, -8133,
     "Realistisch (max. 1 Position): −2.704, DD 7.450. Positionsgröße-Beispiel 300 USD/5 MNQ/1.000 Tageslimit: 1.517 Trades, −8.331,36, DD 18.838.",
     "rejected", "Netto negativ; Basis vor Kosten nahe 0"),
    ("poi-mom-preis-trailing", "preis, Trailing (höheres Tief nach +1R) statt 2R", 2626, -6883.28, -2.62, 0.93, 13670, None,
     "London Trailing besser (−2.837 → −1.086), NY schlechter (−2.890 → −5.797); realistisch −2.898, DD 6.046.",
     "rejected", "Schlechter als 2R gesamt"),
    ("poi-mom-momentum", "+ Momentum (Richtungskerze + Delta)", 2151, -5657.28, -2.63, None, None, None, None,
     "rejected", "Momentum verschlechtert Erwartung je Trade"),
    ("poi-mom-momentum-vol", "+ Momentum + Volumen ≥ Mittel10", 1084, 709.48, 0.65, 1.01, None, -356,
     "Größe-Beispiel: 781 Trades, +2.304,32, DD 10.258.", "rejected", "Nicht robust gegen +1 Tick (−356)"),
    ("poi-mom-vwap", "+ VWAP-Lage", 1915, -2069.20, -1.08, None, None, None, None, "rejected", "Netto negativ"),
    ("poi-mom-momentum-vwap", "+ Momentum + VWAP-Lage", 1560, -1209.30, -0.78, None, None, None, None, "rejected", "Netto negativ")]:
    add(id=pid, family="POI-Momentum", version="Lauf poi-20261204-185534 (paarweise)", source_docs=POI,
        signal_definition=POISIG + f"; Variante {var}", long_rules="Setup A Rücksetzer / Setup B Durchbruch+Rücktest am POI (wie V1, aber alle POIs)",
        stop_loss="Ungültigkeitspunkt − 1 Tick", take_profit="2R" if "trailing" not in pid else "Trailing ab +1R",
        exit_model="2R / Trailing / Close-Out", filters=var, trades=n, net_usd=net, profit_factor=pf, max_drawdown_usd=dd,
        status=status, rejection_reason=reason,
        robustness_checks_done=(["+1 Tick Slippage"] if t1 is not None else []) + ["paarweise und realistisch (max. 1 Position)"],
        targets_tested=["2R", "Trailing"], sessions_evaluated_separately=True,
        notes=(note or "") + f" Netto je Trade {pert}. Paarweise Zählung (Überlappungen erlaubt); ~370 Zellen mit n ≥ 30 gleichzeitig betrachtet.")
add(id="poi-mom-cell-ny-poc", family="POI-Momentum", version="Zelle ny-poc, preis, 2R (Quelle von V1)", source_docs=POI + ["docs/NY_POC_REACTION_V1.md"],
    signal_definition="POI-Typ ny-poc (Vortages-NY-POC), Preisreaktion, 2R, paarweise", long_rules="Setup A/B", stop_loss="Ungültigkeitspunkt (bei Bündelung weitester Treffer)",
    take_profit="2R", exit_model="2R / Close-Out", trades=146, net_usd=4117.12,
    status="candidate", robustness_checks_done=["+1 Tick (+3.971)", "ohne Top-5-Tage (+2.066)", "Monate (11/11 positiv)"],
    sessions_evaluated_separately=True, notes="London 62 / +774, NY 84 / +3.343. Als NY POC REACTION V1 eingefroren (142 / +3.880,74 ausführbar).")
add(id="poi-mom-cells-other-levels", family="POI-Momentum", version="Zellen ≥ 30 Trades, preis, 2R", source_docs=POI + ["docs/SMART_ORDERFLOW_V2_RESULTS.md"],
    signal_definition="Weitere positive POI-Typ-Zellen: london-val, hvn, london-poc, ny-hoch; VWAP negativ", long_rules="Setup A/B",
    stop_loss="Ungültigkeitspunkt", take_profit="2R", exit_model="2R",
    eval_results=None, status="rejected",
    rejection_reason="london-val 166/+2.277,52 (H1 negativ); hvn 138/+1.036 (ohne Top-5 negativ); london-poc 195/+835 (ohne Top-3 negativ); ny-hoch 120/+297; VWAP 692 Reaktionen −3.325",
    notes="London-Profil-Level als V1-Logik in V2 nachgeprüft: alle negativ (s1-london-*).")
add(id="poi-mom-4rxv-ticks-london-0312", family="POI-Momentum", version="4RxV-Trigger auf echten Ticks", source_docs=POI,
    signal_definition="Bestätigte POI-Reaktion + erste 4RxV-Kerze (Periode 4, Scale 2) in Handelsrichtung mit Delta in Richtung",
    long_rules="wie poi-mom-preis-2r + 4RxV-Trigger", stop_loss="Ungültigkeitspunkt", take_profit="2R", exit_model="Tick-Reihenfolge",
    sessions="nur London 03.12.2026 (eine Session)", data_resolution="echte Einzeltrades (ATAS-Live-Mitschnitt) → 4RxV/1m",
    entry_model="nächster Rohtrade ± 1 Tick", trades=3, tick_data_used=True, status="blocked_by_data",
    rejection_reason=None, notes="4RxV-Fill gegenüber 1m-Fill: −5, −2, −14 USD (2R). Eine Session – kein statistisches Ergebnis.")

# ---------------------------------------------------------------- Smart POI (A–E)
SPOI = ["docs/SMART_POI_RULES.md"]
SPX = "Ausstiege A (1,5R max. 3 min), B (2R max. 5 min), C (Gegenzone, max. 5 min), D (Trailing, max. 5 min); R 1–25 Punkte"
for sid, name, sig, stop, basis, voll, komplett, extra in [
    ("spoi-a-absorption-reversal", "A Absorption Reversal", "Zone von oben berührt, Schluss > Oberkante, Richtungskerze; Voll + Heavy Absorption",
     "tiefstes Tief seit erster Berührung − 1 Tick", "10.887 / −21.267", "−455", "+17 (29 Trades)", None),
    ("spoi-b-liquidity-sweep", "B Liquidity Sweep Reversal", "Zone mit Liquidität; Tief < Unterkante − 1 Tick, Schluss > Unterkante; Voll + Delta-Divergenz",
     "Tief(i) − 1 Tick", "5.660 / −10.539", "−3.188", "+179 (126)",
     "Beste Zelle B-komplett-C: 103 Trades, +491, PF 1,42; 1/2/3 Ticks 491/419/369; ohne 5 beste Tage −253; MC-Verlust 13,3 %; Holm 1; Reality Check 0,9998. NY B-komplett-C 51 / +487 (PF 1,62)."),
    ("spoi-c-trend-pullback", "C Trend Pullback", "5m-Trend, Zone von oben berührt, Schluss > Hoch(i−1); Voll + Bid fällt und Delta > 0",
     "min(Tief i, Tief i−1) − 1 Tick", "3.365 / −5.985", "−3.717", "−1.005", None),
    ("spoi-d-breakout-retest", "D Breakout Retest", "Schluss ≥ 1 Tick über Zone, Retest binnen 10; Voll + Volumen ≥ 1,5 × Mittel20 und Delta > 0",
     "Tief(i) − 1 Tick", "8.111 / −21.043", "−1.737", "−661", "London D-c3-C: 77 Trades, +313, PF 1,55 (Einzelergebnis ohne Mehrfachtest-Bestand)."),
    ("spoi-e-lvn-acceleration", "E LVN Acceleration", "LVN-Durchbruch mit Richtungskerze und Raum ≥ 2·ATRz; Voll + Delta ≥ 1,5 × Mittel",
     "Tief(i) − 1 Tick", "517 / −884", "−416", "+47 (14)", None)]:
    add(id=sid, family="Smart POI Orderflow Scalper", version="Lauf smartpoi-20261206-175916", source_docs=SPOI,
        signal_definition=f"{name}: {sig}", long_rules=sig, stop_loss=stop, take_profit="je Ausstieg A–D", exit_model=SPX,
        eval_results=None, net_usd=None,
        status="rejected", rejection_reason=f"Basis A Trades/Netto {basis}; Voll A {voll}; Komplett A {komplett}. Basissignale vor Kosten ≈ 0",
        robustness_checks_done=["Stress 1/2/3 Ticks", "ohne beste 5 Tage", "Monte Carlo Tagesblock", "Holm/BH/Reality Check über 260 Zellen", "Indikator-Ablation B1–B9"],
        targets_tested=["1,5R/3 min", "2R/5 min", "Gegenzone/5 min", "Trailing/5 min"], sessions_evaluated_separately=True,
        filters="Bestätigungen B1–B9 einzeln + Score ≥ 3", notes=extra)
add(id="spoi-quality-score-filter", family="Smart POI Orderflow Scalper", version="Score-Test vorab", source_docs=SPOI,
    signal_definition="POI-Qualitätsscore −4…+8 (Konfluenz, Volumen, Frische, Alter, Reaktion, 5m-Kontext, Raum, Volatilität) als Filter",
    long_rules="Score ≥ 3", stop_loss="je Strategie", take_profit="Ausstieg A", exit_model="A", filters="Score ≥ 3",
    status="rejected", rejection_reason="Spearman ρ 0,002 (p 0,357); alle Buckets ≤0…≥4 negativ (Ø −1,8 bis −2,5)")

# ---------------------------------------------------------------- Smart Orderflow V2 S2–S4, Regime, Router, Portfolio
V2 = ["docs/SMART_ORDERFLOW_V2_RULES.md", "docs/SMART_ORDERFLOW_V2_RESULTS.md"]
V2ROB = ["1/2/3 Ticks", "ohne 5/10 beste Tage", "Monte Carlo 10.000 Tagesblock", "Drittel", "Holm über 22", "Bonferroni über 1.965 Zellen"]
for vid, name, sig, stop, exit_, n, gross, net, t2, t3, pf, dd, m5, mc, filt in [
    ("v2-s2-absorption-trap-voll", "S2 Absorption Trap voll", "Swing-Tief in Zone gebrochen, HA-Bid-Marker, Delta-Divergenz, Reclaim", "min(Tief i−1, i) − 1 Tick", "OPP", 195, -38, -438, -583, -660, 0.81, 501, -896, "88 %", "HA + Divergenz"),
    ("v2-s2-nur-ha", "S2 nur HA", "wie S2 ohne Divergenz", "min(Tief i−1, i) − 1 Tick", "OPP", 445, -74, -864, -1258, -1601, 0.84, 1174, -1506, "92 %", "HA"),
    ("v2-s2-nur-divergenz", "S2 nur Divergenz", "wie S2 ohne HA", "min(Tief i−1, i) − 1 Tick", "OPP", 1688, 1032, -1705, -3156, -4379, 0.92, 2045, -2742, "92 %", "Divergenz"),
    ("v2-s3-any", "S3 Trend Continuation alle", "5m > VWAP, VWAP steigt, Pullback an VWAP/HVN/Retest, Bid fällt, Delta > 0, Schluss > Hoch(i−1)", "min Tief 3 Kerzen − 1 Tick", "2R", 1000, 188, -1456, -2239, -2566, 0.93, 2146, -2491, "86 %", "Kontext + Druck"),
    ("v2-s3-vwap", "S3 VWAP", "S3 nur am VWAP", "min Tief 3 Kerzen − 1 Tick", "2R", 308, -681, -1222, -1355, -1323, 0.81, 1539, -1947, "95 %", "Level VWAP"),
    ("v2-s3-hvn", "S3 HVN", "S3 nur an HVN-Zone", "min Tief 3 Kerzen − 1 Tick", "2R", 503, -234, -1232, -1742, -2029, 0.88, 1525, -2011, "90 %", "Level HVN"),
    ("v2-s3-retest", "S3 Ausbruch-Retest", "S3 nur an Retest-Zone", "min Tief 3 Kerzen − 1 Tick", "2R", 641, 1430, 547, -259, -544, 1.04, 735, -356, "31 %", "Level Retest"),
    ("v2-s4-breakout-acceptance-voll", "S4 Breakout Acceptance voll", "Ausbruch über Zone mit Volumen ≥ 1,5 × Mittel20 und Delta > 0, Retest, Raum ≥ 1,5R", "min Tief j..i − 1 Tick", "OPP", 384, -835, -1386, -1652, -2006, 0.78, 1534, -2120, "97 %", "Volumen + Delta"),
    ("v2-s4-ohne-volumen", "S4 ohne Volumen", "S4 ohne Volumenbedingung", "min Tief j..i − 1 Tick", "OPP", 2371, -1175, -4713, -6531, -8978, 0.88, 4996, -6782, "99 %", "Delta"),
    ("v2-s4-ohne-delta", "S4 ohne Delta", "S4 ohne Deltabedingung", "min Tief j..i − 1 Tick", "OPP", 393, -702, -1267, -1540, -1902, 0.80, 1530, -1981, "96 %", "Volumen"),
    ("v2-s2-voll-seitwaerts", "S2 voll nur Seitwärts", "S2 voll + Regime Seitwärtsmarkt", "wie S2", "OPP", 29, 180, 1, -69, -36, 1.00, 122, -286, "52 %", "Regime"),
    ("v2-s3-trend-direction", "S3 nur Trend in Richtung", "S3 any + Regime Trend in Richtung", "wie S3", "2R", 325, -617, -1200, -1367, -1407, 0.83, 1334, -1996, "94 %", "Regime"),
    ("v2-s4-trend-volbreakout", "S4 nur Trend/Vol.-Ausbruch", "S4 voll + Regime Trend oder Volatilitätsausbruch", "wie S4", "OPP", 133, -116, -318, -406, -609, 0.87, 490, -924, "77 %", "Regime"),
    ("v2-router", "Router (Regime → Strategie)", "Regime bestimmt erlaubte Strategie (S1 > S2 > S4 > S3)", "je Strategie", "je Strategie", 473, -328, -1237, -1522, -1717, 0.87, 1460, -2179, "90 %", "Regime-Router"),
    ("v2-portfolio-no-regime", "Portfolio ohne Regime (S1+S2+S3+S4)", "S1 NY POC + S2 voll + S3 alle + S4 voll, Priorität, max. 1 Position", "je Strategie", "je Strategie", 1508, 4286, 1619, 244, -476, 1.06, 1755, -534, "22 %", None)]:
    reason = "Netto ≤ 0 oder nicht robust (2 Ticks negativ); Holm 1" if net > 0 else "Netto negativ; Holm 1"
    if vid == "v2-router": reason = "Regime-Hypothese widerlegt: Router −1.237 statt Portfolio +1.619"
    if vid == "v2-portfolio-no-regime": reason = "Gewinn fast ganz aus V1-Trades (Tageskorrelation 0,71); 3 Ticks −476; DTM: ST1 macht daraus −43,70"
    add(id=vid, family="Smart Orderflow V2", version="Lauf ofv2-20261206-201634", source_docs=V2,
        signal_definition=f"{name}: {sig}", long_rules=sig, stop_loss=stop + " (R 1–25 Punkte)",
        take_profit=exit_, exit_model=exit_ + " (Primärausstieg)", trades=n, gross_usd=gross, net_usd=net, profit_factor=pf,
        max_drawdown_usd=dd, filters=filt, status="rejected", rejection_reason=reason,
        robustness_checks_done=V2ROB + [f"2/3 Ticks ({t2}/{t3})", f"ohne 5 beste Tage ({m5})", f"MC-Verlust {mc}"],
        targets_tested=["Primär " + exit_, "Exitanalyse V1/T5/T10/T15/T30/2R30/OPP/TRAIL (unabhängig)"],
        notes=("Sensitivität (beschreibend) S2 Swing-Toleranz 0,15/0,35, S3 Pullback 2/4, S4 Volumen 1,25/1,75 und Raum 1,0/2,0, "
               "Router Steigung/relVol – keine Nachbarvariante positiv." if vid in ("v2-s2-absorption-trap-voll", "v2-s3-any", "v2-s4-breakout-acceptance-voll", "v2-router") else None))

# ---------------------------------------------------------------- Scalper S1–S6 + Kombi
SC = ["docs/SCALPER_RULES.md"]
SCROB = ["2/3 Ticks", "ohne 5 beste Tage", "Monte Carlo (Permutation/Bootstrap/Tagesblock)", "Holm/BH/Reality Check über 35 Zellen", "Management-Pläne fixed/be/struct/atr/time"]
for cid, name, sig, n, net, pf, dd, t2, t3, m5, mc in [
    ("scalp-s1-sweep", "S1 Liquiditätssweep + Absorption + Delta-Umkehr", "Sweep unter 20-Kerzen-Tief, Bid in untersten 3 Ticks ≥ 30 %, Delta-Umkehr", 26, -8, 0.95, 57, -15, -25, -131, "56 %"),
    ("scalp-s2-momentum", "S2 Momentum-Ausbruch + Volumen", "Schluss > Hoch 15 Kerzen, Volumen ≥ 1,5 × Mittel10, Delta > 0, Richtungskerze", 1418, -3419, 0.87, 3643, -4598, -5903, -4485, "99,4 %"),
    ("scalp-s3-vwap-pullback", "S3 VWAP-Pullback", "VWAP-Trend, Pullback an VWAP, Richtungskerze, Delta > 0", 441, -1037, 0.85, 1607, -1359, -1808, -1606, "91,5 %"),
    ("scalp-s4-hvn-ha", "S4 HVN-Rejection + Heavy Absorption", "Ablehnung an unberührter HVN mit HA-Marker", 105, -147, 0.88, 289, -179, -269, -460, "72,4 %"),
    ("scalp-s5-lvn-delta", "S5 LVN-Durchbruch + Delta-Momentum", "LVN des Vortags-NY durchbrochen, Delta ≥ 1,5 × Mittel", 157, -634, 0.79, 740, -642, -780, -1027, "93 %"),
    ("scalp-s6-range5m-retest", "S6 Breakout + Retest 5m-Range", "Ausbruch über 5m-Range (≥ 2 Punkte), Retest binnen 5", 2342, -4069, 0.87, 4396, -5986, -8025, -5261, "99,6 %"),
    ("scalp-sc-combo", "SC Kombi-Scalper", "alle Signale S1–S6, Priorität S1 > … > S6", 3765, -7917, 0.87, 8416, -10696, -14229, -9287, "100 %")]:
    add(id=cid, family="MNQ Orderflow Scalper", version="Lauf scalp-20261206-162621", source_docs=SC,
        signal_definition=f"{name}: {sig}", long_rules=sig, stop_loss="Tief der Signalkerze − 1 Tick (R 1–25 Punkte)",
        take_profit="1,5R fest (Basis)", exit_model="1,5R / Stop / Close-Out; Management-Pläne getrennt", trades=n, net_usd=net,
        profit_factor=pf, max_drawdown_usd=dd, status="rejected",
        rejection_reason="Netto negativ, vor Kosten ≈ 0; alle 35 Zellen negativ (nur S1+Zeitausstieg +15 bei 26 Trades)",
        robustness_checks_done=SCROB + [f"2/3 Ticks ({t2}/{t3})", f"ohne 5 beste Tage ({m5})", f"MC-Verlust {mc}"],
        stops_tested=["Kerzenextrem − 1 Tick", "Break-even ab +1R (be)", "Struktur-Trailing (struct)", "ATR-Trailing 2×ATR (atr)"],
        targets_tested=["1,5R", "kein Ziel + Trailing", "1,5R + Zeitausstieg 10 Kerzen"], sessions_evaluated_separately=True,
        notes=("Absorptionsschwelle ≥ 30 % kommt praktisch nicht vor (Median 1–2 %)." if cid == "scalp-s1-sweep" else
               "NY allein +49 (38 Trades, PF 1,06)." if cid == "scalp-s5-lvn-delta" else None))

# ---------------------------------------------------------------- Confluence Scalper
CS = ["docs/CONFLUENCE_SCALPER_V1_FREEZE.md", "docs/CONFLUENCE_SCALPER_V1_RESULTS.md", "config/strategies/confluence-scalper-v1.json"]
add(id="confluence-h2", family="Confluence Scalper", version="V1.0.1 (cs1-20261207-052127)", source_docs=CS,
    signal_definition="Zone + 2 unabhängige Bestätigungen aus A Heavy Absorption, B Delta-/CVD-Divergenz, D Aggressoren ohne Fortschritt (C 4RxV auf Minuten nie auswertbar)",
    long_rules="2 von A/B/D an bekannter Zone, Einstieg einmal an erster Schwelle", stop_loss="E2: Fill − 40 Ticks (Hauptfall); E4/E5 strukturell",
    take_profit="E2: +50 Ticks", exit_model="E1 40/40, E2 40/50, E3 40/60, E4 Struktur/50, E5 Struktur/2R", cost_profile=C050,
    trades=597, net_usd=-991.0,
    eval_results="LucidFlex-Evaluation 10–30 MNQ: Tag 21 max. 7/183 (25 MNQ) bei 167 festgefahrenen; Tag 30 max. 11/165 (20 MNQ)",
    status="rejected", rejection_reason="40/50/60 Ticks vor −40 unter Gewinnschwelle schon vor Kosten; kein Test signifikant (Holm 1)",
    robustness_checks_done=["2/3 Ticks (−1.288/−1.743)", "Ziel-zuerst-Schranke", "Block-Bootstrap je Tag, Holm über 10", "nicht überlappende Fenster"],
    stops_tested=["40 Ticks fest", "Reaktionsextrem + 1 Tick"], targets_tested=["40", "50", "60 Ticks", "2R"],
    sizes_tested=["1 MNQ", "10", "15", "20", "25", "30 MNQ (nur Evaluation)"],
    notes="E1 −1.198,50, E3 −1.374, E4 −989, E5 −1.231. Konto: DLL laut Ergebnis 'bei LucidFlex aus (0 Treffer)'. Funded nicht ausgewertet.")
add(id="confluence-h3-and-ticks", family="Confluence Scalper", version="V1.0.1", source_docs=CS,
    signal_definition="H3: 3 unabhängige Bestätigungen (Minuten); T2/T3: 2/3 von A/B/C/D auf echten Ticks (London 03.12.)",
    long_rules="dritte Bestätigung als eigener späterer Einstieg", stop_loss="wie H2", take_profit="wie H2", exit_model="E1–E5",
    cost_profile=C050, trades=7, net_usd=53.50, tick_data_used=True,
    status="rejected", rejection_reason="H3 nur 7 Trades (p 0,33); dritte Bestätigung verschlechtert Einstieg; T-Spur nur eine Session",
    notes="H3 E5 +53,50 auf 7 Trades. T2 13 Signale (+39 USD), T3 2 (+2 USD); 11 von 13 T2-Signalen nur mit Ticks.")

# ---------------------------------------------------------------- POI-Pullback PP1
PP = ["docs/POI_PULLBACK_V1_RULES.md", "docs/POI_PULLBACK_V1_RESULTS.md", "docs/POI_PULLBACK_V1_DIAGNOSE.md"]
PPSIG = "POI-Kontakt (VWAP, entwickelndes Profil, HVN, POI-Katalog), Rücksetzer 1–3 Gegenkerzen, Bruch der Triggerlinie (höchstes Hoch der Gegenkerzen) + 1 Tick"
add(id="pp1-baseline", family="POI-Pullback (PP1)", version="V1 (pp1-20261210-012411)", source_docs=PP,
    signal_definition=PPSIG, long_rules="Annäherung von oben, Situation A/B, Rücksetzer, Preisbruch", stop_loss="Rücksetzerextrem − 1 Tick (Median 65 Ticks)",
    take_profit="+50 Rohticks", exit_model="Stop / +50 Ticks / Close-Out", trades=6614, net_usd=-14725.92, max_drawdown_usd=14930.32,
    status="rejected", rejection_reason="Baseline nach Kosten negativ; Stop (Median 65) größer als Ziel (50)",
    robustness_checks_done=["2 Ticks (−21.339,92)", "Konto max. 1 Position (5.454 / −13.074,12)"],
    stops_tested=["Rücksetzerextrem − 1 Tick"], targets_tested=["50 Ticks"],
    notes="Auswertbare Teilmenge 2.031 Trades −4.884,18. Tick-Pfad London 03.12.: 1 Trade −13,78.")
add(id="pp1-main-absorption-delta", family="POI-Pullback (PP1)", version="V1 Hauptmodell", source_docs=PP,
    signal_definition=PPSIG + " + Heavy-Absorption-Sell-Marker + Δ_Bruch ≥ 1,5 × Mittel|Δ|10",
    long_rules="Baseline + Absorption + Deltaflip", stop_loss="Rücksetzerextrem − 1 Tick (Median 88 Ticks)", take_profit="+50 Rohticks",
    exit_model="Stop / +50 / Close-Out", trades=189, net_usd=-1190.92, max_drawdown_usd=1319.84, filters="Heavy Absorption + Delta",
    status="rejected", rejection_reason="Ø −6,30 je Trade statt −2,40 (Baseline auf denselben Kandidaten); Filter wählen breitere Formationen",
    robustness_checks_done=["2 Ticks (−1.379,92)", "Konto 187 / −1.195,36", "Diagnose genommen vs. verworfen"],
    stops_tested=["Rücksetzerextrem − 1 Tick"], targets_tested=["50 Ticks"],
    data_quality_notes=DQ448 + "; 4.687 Brüche nicht auswertbar (HA braucht 100 1m-Kerzen derselben Session)",
    notes="Tick-Pfad London 03.12.: 0 Hauptmodell-Signale (keine wirksame Absorption).")

# ---------------------------------------------------------------- Fehlausbruch V1 (echte Ticks)
FV1 = ["docs/STRATEGY_V1_FREEZE.md", "docs/STRATEGY_V1_RESULTS.md", "docs/STRATEGY_RESEARCH_V2_RESULTS.md"]
FVSIG = ("Level = Hoch/Tief der letzten geschlossenen 5m-Kerze; Rohtrade jenseits; 1m-Kerze schließt wieder diesseits; "
         "Trigger = erste 4RxV-Kerze (Periode 4, London Scale 2) mit Delta in Richtung binnen 5 min; Signal beim Bruch des Triggerlevels")
TICKDATA = "echte Einzeltrades (ATAS-Live-Rohstrom Scale 1), 4RxV + 1m + 5m"
for fid, var, n, net, pf, dd, status, reason, note in [
    ("fehlausbruch-delta-v1", "Basis", 10, 149.20, 2.02, 50.28, "candidate", None,
     "Entscheidung laut Dokument: unverändert auf Paper beobachten; kein Edge-Nachweis (1 Session, ohne 2 beste Trades −33,24). Nie auf weiteren Tick-Sessions fortgesetzt dokumentiert."),
    ("fehlausbruch-delta-v1-hvn-ha", "Basis + HVN + Heavy Absorption", 1, 44.72, None, 0, "blocked_by_data", None,
     "HVN braucht 2.530 1m-Kerzen Profilverlauf; Filterauswahl erst ab 30 Trades."),
    ("fehlausbruch-delta-v1-hvn", "Basis + nur HVN (Entwicklung)", 1, 44.72, None, 0, "blocked_by_data", None, "Nur 2 von 14 Kandidaten auswertbar."),
    ("fehlausbruch-delta-v1-ha", "Basis + nur Heavy Absorption (Entwicklung)", 4, -39.12, 0.53, 67.06, "blocked_by_data", None, "< 30 Trades; HA vermied 2 Verluste, verpasste 5 Gewinne.")]:
    add(id=fid, family="Fehlausbruch Delta (Ticks)", version="V1 Freeze 2026-12-04", source_docs=FV1,
        signal_definition=FVSIG + f"; Variante {var}", long_rules="Ausbruch unter 5m-Tief, 1m schließt darüber, 4RxV-Delta > 0, Bruch Triggerhoch",
        sessions="nur London 03.12.2026 geeignet (keine NY-Session mit Rohstrom)", data_resolution=TICKDATA,
        stop_loss="Rohtief der bestätigenden 1m-Kerze − 1 Tick", take_profit="2R ab Fill", exit_model="Stop/2R auf Rohtrades, Close-Out",
        entry_model="Marktorder, Fill beim nächsten Trade ± 1 Tick", trades=n, net_usd=net, profit_factor=pf, max_drawdown_usd=dd,
        filters=None if var == "Basis" else var, status=status, rejection_reason=reason,
        robustness_checks_done=["2 Ticks (Basis +144,70)", "ohne besten/zwei beste Trades"], tick_data_used=True,
        data_quality_notes="Eine geeignete Tick-Session (660.620 Trades); Schlussprüfung (London 04.12., erste NY-Session) laut Dokument zurückgehalten",
        stops_tested=["1m-Extrem − 1 Tick"], targets_tested=["2R"], notes=note)
add(id="fehlausbruch-v1-ohne-orderflow", family="Fehlausbruch Delta (Ticks)", version="Tick-Paarvergleich V2", source_docs=["docs/STRATEGY_RESEARCH_V2_RESULTS.md"],
    signal_definition="Gleiche Basiskandidaten, Einstieg schon beim bestätigenden 1m-Schluss (ohne 4RxV/Delta)", long_rules="wie Basis ohne 4RxV-Trigger",
    sessions="nur London 03.12.2026", data_resolution=TICKDATA, stop_loss="1m-Extrem − 1 Tick", take_profit="2R", exit_model="Stop/2R",
    trades=11, net_usd=129.42, tick_data_used=True, status="blocked_by_data",
    notes="10 gemeinsame Kandidaten: ohne Orderflow +126,20 vs. mit 4RxV +149,20 (+2,30 je Trade); 4RxV 4× besser, 6× schlechter. Ab ~20 Sessions aussagekräftig.")

# ---------------------------------------------------------------- Strategiesuche V2 A/B/C
SR = ["docs/STRATEGY_RESEARCH_V2_FREEZE.md", "docs/STRATEGY_RESEARCH_V2_RESULTS.md", "src/TradingBot.Application/Strategies/Research/CandleStrategyCatalog.cs"]
SRD = "1m-OHLC (ATAS-Collections), 5m daraus; kein Delta, kein 4RxV"
for rid, name, sig, stop, tp, n, net, pf, fin, ln, ny in [
    ("kerzen-a-fehlausbruch-1r", "A Fehlausbruch 1R", "1m-Kerze bricht Hoch/Tief der letzten 5m-Kerze und schließt wieder innerhalb", "Signalkerzenextrem ∓ 1 Tick", "1R", 4176, -9045.78, 0.83, -3093.10, "London 2.296 / −4.144,38", "NY 1.880 / −4.901,40"),
    ("kerzen-a-fehlausbruch-2r", "A Fehlausbruch 2R", "wie A", "Signalkerzenextrem ∓ 1 Tick", "2R", 3800, -1770.00, 0.97, -2399.54, "London 2.090 / −2.604,70", "NY 1.710 / +834,70 (2 Ticks −397,18)"),
    ("kerzen-b-ruecktest-1r", "B Ausbruch mit Rücktest 1R", "Schluss über Hoch der letzten 6 5m-Kerzen, Rücktest binnen 10 gehalten", "Rücktestkerze ∓ 1 Tick", "1R, Zeitstop 60 min", 961, -2829.58, 0.76, -94.88, "London 513 / −1.312,64", "NY 448 / −1.516,94"),
    ("kerzen-b-ruecktest-2r", "B Ausbruch mit Rücktest 2R", "wie B", "Rücktestkerze ∓ 1 Tick", "2R, Zeitstop 60 min", 922, -2175.16, 0.84, 159.38, "London 494 / −1.315,82", "NY 428 / −859,34"),
    ("kerzen-c-pullback-1r", "C Trend-Pullback 1R", "5m-EMA9-Trend, ≥ 2 fallende 1m-Schlüsse, Bestätigung Schluss > Vorkerzenhoch", "Rücksetzertief − 1 Tick", "1R, Zeitstop 60 min", 1652, 484.44, 1.01, -158.00, "London 964 / −1.391,42", "NY 688 / +1.875,86 (Schluss −549,50)"),
    ("kerzen-c-pullback-2r", "C Trend-Pullback 2R", "wie C", "Rücksetzertief − 1 Tick", "2R, Zeitstop 60 min", 1235, -1353.80, 0.96, -25.64, "London 718 / −2.340,54", "NY 517 / +986,74")]:
    add(id=rid, family="Strategiesuche V2 (Kerzen)", version="Freeze 2026-12-04 (search-20261204-045146)", source_docs=SR,
        signal_definition=f"{name}: {sig}", long_rules=sig, data_resolution=SRD, stop_loss=stop, take_profit=tp,
        exit_model=f"Stop / {tp} / Close-Out", trades=n, net_usd=net, profit_factor=pf,
        eval_results=None, status="rejected",
        rejection_reason=f"Auswahlregel (≥ 100 Trades, Netto > 0, PF ≥ 1,10) in Entwicklung verfehlt; Schlusszeitraum 01.09.–24.11. Netto {fin}",
        robustness_checks_done=["chronologischer Split Entwicklung 02.01.–31.08. / Schluss 01.09.–24.11.", "2 Ticks", "Mehrdeutigkeits-Obergrenze", "ohne besten Tag (Kandidaten)"],
        targets_tested=["1R", "2R"], stops_tested=[stop], sessions_evaluated_separately=True,
        data_quality_notes="448 Session-Tage; einziger echter zeitlicher Split im Projekt – Schlusszeitraum jetzt verbraucht",
        notes=f"Trades/Netto = Entwicklung beide Sessions. {ln}; {ny}.")

# ---------------------------------------------------------------- Fehlausbruch am 1m-Schluss (OFV)
OFV = ["docs/ORDERFLOW_1M_VARIANTS.md", "docs/OR15_FRESH_DAYS_FREEZE.md", "docs/HANDOFF_CURRENT_STATE.md"]
for oid, lvl, var, n, net, pf, ln, ny, status, reason, note in [
    ("ofv-l5-delta", "5m-Level", "+ Delta (Schlussdelta in Richtung)", 1514, -2538.42, 0.92, "868 / −1.644,04", "646 / −894,38", "rejected", "Netto negativ; je Trade schlechter als Preisregel", None),
    ("ofv-l5-hvn", "5m-Level", "+ HVN", 722, -2469.16, 0.77, "489 / −1.385,92", "233 / −1.083,24", "rejected", "Netto negativ; HVN 'nicht erfüllt' kaum belegbar", None),
    ("ofv-l5-ha", "5m-Level", "+ Heavy Absorption", 611, -1043.58, 0.88, "357 / −569,46", "254 / −474,12", "rejected", "Netto negativ; hebt London-Netto nur durch Streichen von Trades", None),
    ("ofv-l5-kombi", "5m-Level", "Delta + HVN + HA", 6, -51.68, None, "3 / −92,34", "3 / +40,66", "rejected", "6 Trades", None),
    ("or15-preis", "15-min-Opening-Range", "Preisregel allein", 300, 608.50, 1.11, "173 / +162,06", "127 / +446,44", "rejected",
     "Ohne 3 beste Tage negativ (Beide −146,04); NY +266,44 an einem Tag; ungenutzte Tage 2 Trades −30,06",
     "2 Ticks +404,00. Auf 3 ungenutzten Sessions (London 27.11./02.12., NY 02.12.) geprüft – ohne Aussagekraft."),
    ("or15-delta", "15-min-Opening-Range", "+ Delta", 46, -582.88, 0.61, "24 / −220,72", "22 / −362,16", "rejected", "Filter senkt Netto", None),
    ("or15-hvn", "15-min-Opening-Range", "+ HVN", 1, 24.22, None, "1 / +24,22", "0 / 0", "no_trades", "1 Trade", None),
    ("or15-ha", "15-min-Opening-Range", "+ Heavy Absorption", 14, -91.42, None, "9 / −23,52", "5 / −67,90", "rejected", "Filter senkt Netto", None),
    ("or15-kombi", "15-min-Opening-Range", "Delta + HVN + HA", 0, 0.0, None, "0", "0", "no_trades", "0 Trades", None)]:
    add(id=oid, family="Fehlausbruch am 1m-Schluss (OFV)", version="Lauf ofv-20261204-174125", source_docs=OFV,
        signal_definition=f"Fehlausbruch am {lvl}: 1m-Tief < Level-Tief und Schluss > Level-Tief (Long); Variante {var}",
        long_rules=f"{lvl}, 1m-Durchbruch und Rückkehr; {var}", stop_loss="Signalkerzenextrem ∓ 1 Tick", take_profit="2R",
        exit_model="Stop / 2R / Close-Out", trades=n, net_usd=net, profit_factor=pf, filters=None if var == "Preisregel allein" else var,
        status=status, rejection_reason=reason, robustness_checks_done=["2 Ticks", "London/NY/Beide getrennt"],
        stops_tested=["Signalkerzenextrem ∓ 1 Tick"], targets_tested=["2R"], sessions_evaluated_separately=True,
        notes=f"London {ln}; New York {ny}. " + (note or "") + (" l5-preis = kerzen-a-fehlausbruch-2r (identisch, 5.168 Trades, −4.169,54 über 448)." if oid == "ofv-l5-delta" else ""))

# ---------------------------------------------------------------- Generierte-Tick-Läufe (500-Tick-Bars)
GT = ["docs/MNQ_NEWYORK_20261026_30_RUNS.md", "docs/HANDOFF_CURRENT_STATE.md", "src/TradingBot.Application/Strategies/OrderFlow/MultiStrategyProofStrategies.cs"]
mom = [(-9153.14, 788), (-7136.48, 641), (-5894.88, 521), (-12606.20, 940), (-10774.48, 841)]
dfl = [(-3070.86, 387), (-2252.30, 335), (-1610.30, 285), (-4454.46, 432), (-3948.58, 436)]
fad = [(6347.86, 788), (4854.52, 641), (4040.12, 521), (9259.80, 940), (7780.52, 841)]
def tot(x): return round(sum(a for a, _ in x), 2), sum(b for _, b in x)
GTQ = ("ATAS-Collection (CandlesAndGeneratedBestPrices): Ticks innerhalb der Minute generiert (gleichverteilte Zeitstempel) – "
       "N-Tick-Bars testen einen generierten Ablauf, kein Edge-Nachweis (HANDOFF 2026-11-25)")
for gid, name, sig, data in [
    ("proof-momentum-price", "Momentum(Price)", "Close > Open → Long, Close < Open → Short, Doji kein Signal (Stop-and-Reverse)", mom),
    ("proof-deltaflow-of", "DeltaFlow(OF)", "Bar-Delta jenseits Schwelle ±30 → Richtung", dfl),
    ("proof-fade-price", "Fade(Price)", "Gegenrichtung zu Momentum: Close > Open → Short", fad)]:
    net, n = tot(data)
    add(id=gid, family="Proof-Strategien auf generierten Ticks", version="OrderflowRun 2026-11-06", source_docs=GT,
        signal_definition=f"{name}: {sig}", long_rules=sig, short_rules="symmetrisch (Signal dreht Position)", sessions="nur New York 09:30–12:00 ET, 26.–30.10.2026 (5 Tage)",
        data_resolution="500-Tick-Bars aus generierten Ticks", stop_loss=None, take_profit=None, exit_model="Gegensignal (Always-in)",
        entry_model="nächster Tick ± 1 Tick Slippage", trades=n, net_usd=net, status="rejected",
        rejection_reason="Technischer Lauf auf generierter Tickreihenfolge; nicht als Strategie bewertet" if gid != "proof-fade-price" else None,
        data_quality_notes=GTQ,
        notes=("Netto/Trades = Summe der 5 Tageswerte (berechnet aus dem Dokument), offene Endpositionen ausgeschlossen. " +
               ("Zusätzlich LN+NY-Lauf 17.11.2026: 667 Trades, London −121,14, NY −8.553,12 (LONDON_NEW_YORK.md)." if gid == "proof-deltaflow-of" else
                "Positives Ergebnis auf generierten Ticks nie auf echten Ticks oder 1m-Daten nachgeprüft." if gid == "proof-fade-price" else "")))
S[-1]["status"] = "open"  # Fade: nie bewertet, Artefakt wahrscheinlich, aber unentschieden
if "LONDON_NEW_YORK" not in " ".join(S[-2]["source_docs"]): S[-2]["source_docs"].append("docs/LONDON_NEW_YORK.md")

# ---------------------------------------------------------------- Engine-Referenzen
add(id="sma-crossover-reference", family="Engine-Referenz", version="OHLC-Engine-Prüfrunde 2026-09-26",
    source_docs=["docs/HANDOFF_CURRENT_STATE.md", "docs/QUANT_RESEARCH.md"], signal_definition="SMA-Crossover (Referenz-/Teststrategie, keine Edge)",
    long_rules="schnelle SMA kreuzt langsame nach oben", instrument="MES", sessions="MES 2026-06-12 → 06-17 (Globex, 884 Bars)",
    data_resolution="Zeitkerzen aus Sierra-Ticks (Last-Preise), ~5 Minuten", stop_loss="SL je Trade (Engine)", take_profit="TP je Trade (Engine)",
    exit_model="SL/TP/Gegensignal", entry_model="Bar-Schluss → Open des Folgebars", cost_profile="0,39 USD/Seite (51 × 0,78 = 39,78 Gebühren)",
    trades=51, net_usd=-524.78, max_drawdown_usd=536.22, status="open",
    data_quality_notes="Nur Engine-Validierung (0 Abweichungen je Trade), keine Research-Bewertung",
    notes="Nicht MNQ. Dient nur als Referenzlauf der Engine.")
add(id="donchian-breakout-reference", family="Engine-Referenz", version="Unified Research 2026-09-30",
    source_docs=["docs/HANDOFF_CURRENT_STATE.md"], signal_definition="Donchian-Kanalausbruch (Param Channel), als Referenz gekennzeichnet",
    long_rules="Schluss über Kanalhoch", instrument=None, sessions=None, data_resolution="OHLC (Sierra-Datensatz)",
    stop_loss=None, take_profit=None, exit_model=None, status="open",
    notes="Keine Ergebniszahlen in den Dokumenten; nur Plattform-/Vergleichsreferenz.")

# ---------------------------------------------------------------- Ausgabe
ids = [s["id"] for s in S]
dup = {i for i in ids if ids.count(i) > 1}
if dup: raise SystemExit(f"Doppelte IDs: {dup}")
out = os.path.join(ROOT, "research", "alpha", "inventory")
os.makedirs(out, exist_ok=True)
with open(os.path.join(out, "strategies.json"), "w", encoding="utf-8", newline="\n") as f:
    json.dump(S, f, ensure_ascii=False, indent=2); f.write("\n")

def pick(pred): return [s["id"] for s in S if pred(s)]
G = {
 "_meta": {"generated": "2026-12-13", "source": "research/alpha/inventory/strategies.json", "strategy_count": len(S),
           "note": "Jede Liste enthält Strategie-IDs aus strategies.json; Erklärung im Feld 'explanation'. Grundlage sind nur docs/*.md und config/*."},
 "params_never_varied": {"ids": ["ny-poc-reaction-v1", "b-r0", "oip-d-standalone", "v1-plus-oip-p-m3", "amt-m1-london-inventory", "amt-m2-vwap-band-return",
     "amt-m3-poc-migration", "h1-efficiency-per-delta", "h2-acceptance-outside-va", "h3-compression-retest", "h4-failed-counter-impulse", "noise-area-na",
     "pp1-baseline", "pp1-main-absorption-delta", "confluence-h2", "fehlausbruch-delta-v1", "or15-preis"] + pick(lambda s: s["family"] in ("MNQ Orderflow Scalper", "Smart POI Orderflow Scalper")),
     "explanation": ("Signalparameter wurden vor dem Lauf eingefroren und nie variiert (Level-Toleranz ±1 Tick, Setup-Fenster 2/5/10/30 Kerzen, NY-Fenster 09:30–12:00 bei V1; "
                     "15-min-Range und 10-Kerzen-Pullback bei OIP; Perzentil-/Schwellenwerte bei H1–H4, M1–M3, Scalper, Smart POI; VM = 1 beim Rauschband). "
                     "Variiert wurden nur Ausstieg, Größe, Tagesregeln und Kontomodell. Beschreibende Sensitivität gab es nur für V2 S2–S4/Router.")},
 "only_one_stop": {"ids": [s["id"] for s in S if len(s["stops_tested"]) <= 1 and s["family"] not in ("Lucid-Kontosimulation",)],
     "explanation": "Nur eine Stopdefinition (meist strukturell am Ungültigkeitspunkt/Kerzenextrem ± 1 Tick). Mehrere Stops nur bei V1 (Struktur vs. ATR), Scalper-Management (BE/Struktur/ATR) und Confluence (40 Ticks vs. Struktur)."},
 "only_one_target": {"ids": [s["id"] for s in S if len(s["targets_tested"]) <= 1 and s["family"] not in ("Lucid-Kontosimulation",)],
     "explanation": "Nur ein Ziel (meist 2R, R2T30 oder 50 Ticks). Für V1 nie getestet: feste 1R/1,5R/3R-Ziele; Trailing und Zeitausstiege nur in Exitanalysen."},
 "only_long_short_combined": {"ids": [s["id"] for s in S if s["directions_tested"] == "both_combined"],
     "explanation": ("Alle Strategien handeln Long und Short spiegelbildlich in einem Konto. Kein Long-only/Short-only-Regelwerk wurde je als eigene Variante getestet. "
                     "Richtungssplits existieren nur beschreibend (V1: Long 71/+784, Short 71/+3.097).")},
 "only_equal_size_per_direction": {"ids": ids,
     "explanation": "Kein Dokument testet unterschiedliche Größen je Richtung (z. B. Short 3 MNQ, Long 1 MNQ). Größenmodelle (R0–R4, F3/F5, R300–R600) gelten symmetrisch."},
 "never_session_split": {"ids": [s["id"] for s in S if s["sessions_evaluated_separately"] is not True],
     "explanation": ("Keine getrennte London-/NY-Auswertung dokumentiert (oder nur eine Session gehandelt). Insbesondere B/R0 und alle Kontomodelle laufen nur kombiniert; "
                     "eine NY-only-Variante von V1/B/R0 als Konto wurde nie gerechnet, obwohl NY 83/+3.165 und London 59/+716 trägt.")},
 "only_minute_bars": {"ids": [s["id"] for s in S if not s["tick_data_used"] and s["family"] not in ("Proof-Strategien auf generierten Ticks", "Engine-Referenz")],
     "explanation": "Entscheidung und Fills auf 1m-Kerzen (Fill am nächsten Open, Stop zuerst bei Mehrdeutigkeit). Keine Tickreihenfolge; 4RxV auf den 448 Sessions nicht verfügbar."},
 "tested_on_real_ticks": {"ids": [s["id"] for s in S if s["tick_data_used"]],
     "explanation": "Nur London 03.12.2026 (eine Live-Session mit Rohstrom). Höchstens 10–13 Trades je Variante – keine Statistik. Die 500-Tick-Proof-Läufe nutzen generierte Ticks und zählen nicht."},
 "rejected_for_missing_data": {"ids": ["fehlausbruch-delta-v1-hvn-ha", "fehlausbruch-delta-v1-hvn", "fehlausbruch-delta-v1-ha", "fehlausbruch-v1-ohne-orderflow",
     "poi-mom-4rxv-ticks-london-0312", "b-r0-forward-test", "amt-m1-london-inventory"],
     "explanation": ("Strategien/Ideen, die wegen fehlender Daten nicht beurteilt wurden. Zusätzlich ohne eigenen Lauf verworfen bzw. gesperrt (keine ID): Vortageshoch/-tief und Globex-Tagesprofil (kein vollständiger Globex-Tag), "
                     "Naked POC (Lücken zwischen Sessions), Supertrend (kein geprüfter Nachbau), Gamma/GEX (keine point-in-time-Daten), Intraday-Momentum erste→letzte halbe Stunde (Daten enden 12:00), "
                     "echtes Overnight-Inventar (kein Overnight), 4RxV auf den 448 Sessions (keine echten Ticks), Makro-Drift vor 10:00-Meldungen (nur ~40 Ereignisse).")},
 "zero_trades_due_to_technical_locks": {"ids": ["amt-m1-london-inventory", "or15-kombi", "b-r0-forward-test", "pp1-main-absorption-delta"],
     "explanation": ("M1: alle 58 (+214 Kontrolle) Signale durch R ≤ 25 Punkte gesperrt; or15-kombi 0 Trades; Vorwärtstest 0 Sessions (NY-Vortagsprofil fehlt); "
                     "PP1-Hauptmodell im Tick-Pfad 0 Signale (Absorption fehlt) und 4.687 Minutenbrüche nicht auswertbar (HA braucht 100 Kerzen). "
                     "Weitere Sperren mit wenigen Trades: H1 in NY durch R-Grenze praktisch ohne Trades; Scalper S1 26 Trades (30-%-Schwelle kommt kaum vor); Limit-Einstieg 0 Pässe; fehlausbruch NY 0 (keine Rohstrom-Session).")},
 "filters_only_reducing_trade_count": {"ids": ["ofv-l5-delta", "ofv-l5-hvn", "ofv-l5-ha", "or15-delta", "or15-ha", "pp1-main-absorption-delta", "confluence-h3-and-ticks",
     "ny-poc-v1-regime-sideways", "v2-s2-voll-seitwaerts", "v2-s3-trend-direction", "v2-s4-trend-volbreakout", "v2-router", "dtm-st1-on-v1",
     "amt-m2-vwap-band-return", "amt-m3-poc-migration", "poi-mom-momentum", "fehlausbruch-delta-v1-ha"] + pick(lambda s: s["family"] == "Smart POI Orderflow Scalper" and s["id"] != "spoi-quality-score-filter") + ["dtm-d1-on-v1", "dtm-d2-on-v1", "dtm-d3-on-v1", "dtm-d8-on-v1"],
     "explanation": ("Filter, die Netto nur durch weniger Trades einer negativen Basis 'verbessern' oder die Erwartung je Trade verschlechtern: OFV-5m-Filter (London-Netto steigt, je Trade schlechter), "
                     "PP1-Absorption+Delta (−6,30 statt −2,40 je Trade), dritte Confluence-Bestätigung, Regime-Filter/Router, ST1 auf schwachen Strategien, Delta bei M2 (schlechter als ohne), "
                     "Smart-POI-Bestätigungen ('reduzieren Verluste, keine Kante'), Tradezahl-Limits D1–D3/D8 auf V1.")},
 "filters_improving_expectancy": {"ids": ["poi-mom-momentum-vol", "poi-mom-vwap", "poi-mom-momentum-vwap", "h3-compression-retest", "v1-plus-oip-d-m4", "dtm-d9-on-v1", "noise-area-na", "v2-s3-retest"],
     "explanation": ("Filter mit besserer Erwartung je Trade, aber nie robust: Momentum+Volumen (−2,18 → +0,65, bei +1 Tick −356); VWAP-Lage (−2,18 → −1,08, weiter negativ); "
                     "H3-Kompression vs. Kontrolle (beide negativ); OIP-Delta (PF 1,78 → 1,94, weniger Pässe); D9 auf V1 (+159,68, Holm 1); Rauschband schlägt K1/K2, aber Gate verfehlt; "
                     "S3 nur Retest-Zone (+547, 2 Ticks −259). Nachträglich (Hypothesen, kein Filter): V1 mit Momentum-Shift (+41,8 vs. −1,2 je Trade), Stacked Imbalance (+45,4 vs. +6,7), Zonen ≥ 3 Quellen (S1 +3,46 vs. −3,39).")},
 "excluded_by_prefixed_stop_limits": {"ids": ["amt-m1-london-inventory", "amt-m2-vwap-band-return", "amt-m3-poc-migration", "h1-efficiency-per-delta", "h2-acceptance-outside-va",
     "h3-compression-retest", "h4-failed-counter-impulse"] + pick(lambda s: s["family"] in ("MNQ Orderflow Scalper", "Smart POI Orderflow Scalper") and s["id"] != "spoi-quality-score-filter") +
     [i for i in ids if i.startswith("v2-s") or i in ("v2-router", "v2-portfolio-no-regime")],
     "explanation": ("Vorab-Regel R zwischen 1 und 25 Punkten (Scalper, Smart POI, V2 S2–S4, H14, AMT). Dokumentierte Ausschlüsse: M1 alle Signale (> 25 Punkte), H1 NY praktisch keine Trades, "
                     "H2 viele Signale (Stop an VA-Grenze), Router 253 übersprungene Fälle. V1/OIP/B/R0 haben bewusst keine R-Grenze.")},
}
with open(os.path.join(out, "gaps.json"), "w", encoding="utf-8", newline="\n") as f:
    json.dump(G, f, ensure_ascii=False, indent=2); f.write("\n")

print("strategies:", len(S))
from collections import Counter
print(Counter(s["status"] for s in S))
print(Counter(s["family"] for s in S))
for gid in ("proof-momentum-price", "proof-deltaflow-of", "proof-fade-price"):
    s = next(x for x in S if x["id"] == gid); print(gid, s["trades"], s["net_usd"])
