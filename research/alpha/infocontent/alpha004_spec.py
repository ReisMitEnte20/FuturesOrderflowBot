"""ALPHA-004 pre-registration spec (frozen before any result was computed).

The success criteria are copied verbatim from research/alpha/papers/mechanisms.json at registration time
(field proposed_mnq_hypothesis). Everything below is the operationalisation of those rules for our data.
"""

GLOBAL = {
    "Costs": "1 MNQ; 0,50 USD je Seite (reference/strategy_params.json lucid_fee_per_side_usd) + 1 Tick Slippage je Seite "
             "(planned_slippage_ticks) = 2,00 USD = 1,00 Punkt Round Trip; Tick 0,25, Punktwert 2,00 (config/instruments).",
    "Causality": "Entscheidung am Schluss einer 1m-Kerze t; Einstieg/Forward-Rendite ab Open der Kerze t+1; Zielkerze muss in "
                 "derselben Session liegen (sonst verworfen). Sessionweite Werte (Range, POC, Rendite) nur für spätere Sessions. "
                 "Perzentile/Terzile/Medianwerte nur aus VORHERIGEN Sessions (expandierend bzw. rollierend 20).",
    "Inference": "Day-Block-Bootstrap (Tage mit Zurücklegen), B = 10.000, Seed 4004 (+ Testindex). p = Normalapproximation mit "
                 "Bootstrap-SE, einseitig in der Hypothesenrichtung (t = Effekt / Bootstrap-SE). Exakter Binomialtest nur bei "
                 "M36 (n sehr klein).",
    "Family": "Holm über ALLE 21 Mechanismus-Tests (Liste Tests), zusätzlich Benjamini-Hochberg q berichtet.",
    "Split": "dev = Tag < 2026-09-01, test = Tag ≥ 2026-09-01. BEIDE Hälften sind bekannte Forschungshistorie (V1/B/R0 wurden auf "
             "allen 448 Sessions entworfen) – der test-Teil ist KEIN echtes Out-of-Sample.",
    "Verdicts": {
        "bestätigt (Holm p<0,05 und Kriterium erfüllt)": "alle Pflichttests des Mechanismus Holm p < 0,05 UND alle Punktkriterien erfüllt",
        "Hinweis (nur roh)": "nicht bestätigt, aber Pflicht-Primärtest roh p < 0,05 in Hypothesenrichtung (oder bei Mechanismen ohne "
                             "inferenziellen Test: Kriterium erfüllt)",
        "verworfen": "sonst",
        "blocked_by_data": "benötigte Daten fehlen im Export (kein Erfinden)",
        "nicht_getestet": "mechanisms.json enthält keine neue prüfbare Regel (Verweis auf bereits abgeschlossene Studien) "
                          "oder die Regel ist unterbestimmt",
    },
    "ExpectedNull": "M13 und M31 formulieren eine erwartete Nullhypothese. Getestet wird der Effekt (Verbesserung); 'verworfen' heißt "
                    "dort: kein Effekt nachweisbar = konsistent mit der erwarteten Null.",
    "Bootstrap": 10000,
    "Seed": 4004,
}

ROUND_WINDOWS = "NY Entscheidungskerze Open 09:45–11:39 ET (Schluss ≤ 11:40), London 08:15–10:44 (Schluss ≤ 10:45)"

TESTS = [
    {"id": "M01.T1", "mech": "M01", "required": True,
     "test": "Ereignis: erster 1m-Schluss jenseits eines 100-Punkt-Vielfachen L in der Session (Kreuzung: Schluss[t-1] < L < Schluss[t] "
             "bzw. umgekehrt; erste Kerze vergleicht mit ihrem Open; nur erste Kreuzung je Level und Session zählt, nur wenn im "
             f"Fenster: {ROUND_WINDOWS}). Filter: Ask-Anteil der Kreuzungsminute ≥ 0,60 (aufwärts) bzw. ≤ 0,40 (abwärts). "
             "Rendite: Open t+1 → Schluss t+10 in Kreuzungsrichtung, netto −1,00 Pkt. Kontrolle: identische Regel für Level ≡ 25/50/75 "
             "mod 100 (Versatz 25/50 Punkte). Effekt = mittlere Netto-Rendite(100er) − mittlere Netto-Rendite(Kontrolle).",
     "h1": "Effekt > 0", "criterion_points": "Effekt ≥ 3 Punkte und t ≥ 3 (verworfen bei Effekt ≤ 0 oder t < 3)"},
    {"id": "M02.T1", "mech": "M02", "required": True,
     "test": "Ereignis: erste Berührung eines 100-Punkt-Vielfachen L in der Session ohne vorherigen Schluss jenseits L: von unten "
             "Hoch ∈ [L−0,5; L+0,5] und Schluss < L (von oben spiegelbildlich mit Tief); die erste Kerze, die L auf 2 Ticks erreicht, "
             f"verbraucht das Level. Fenster wie M01 ({ROUND_WINDOWS}). Rendite: Fade weg vom Level, Open t+1 → Schluss t+10, netto "
             "−1,00 Pkt. Kontrolle: identische Regel für Level ≡ 25/50/75 mod 100. Effekt = Netto(100er) − Netto(Kontrolle).",
     "h1": "Effekt > 0", "criterion_points": "Effekt ≥ 2 Punkte"},
    {"id": "M03.T1", "mech": "M03", "required": True,
     "test": "Nur NY. λ = OLS-Steigung (mit Achsenabschnitt) der 1m-Preisänderung (Schluss−Vorschluss; erste Kerze Schluss−Open) auf "
             "fp_delta über die Kerzen 09:30–09:59. Terzile von λ nur aus vorherigen NY-Tagen (expandierend, ≥ 20 Vortage). "
             "Signal sign(Schluss 09:59-Kerze − Open 09:30); Ergebnis: Einstieg Open 10:00, Ausstieg Schluss 11:59-Kerze (= 12:00) in "
             "Signalrichtung, netto −1,00 Pkt. Test: Trefferquote im oberen Terzil > 0,5.",
     "h1": "Trefferquote(oberes Terzil) > 0,5",
     "criterion_points": "Trefferquote oberes Terzil ≥ 56 % UND Netto-Mittel > 0 UND unteres Terzil 47–53 %"},
    {"id": "M04.T1", "mech": "M04", "required": True,
     "test": "Nur London. Rendite Open 08:00 → Schluss der 09:29-Kerze (= 09:30 London) in Punkten; Mittel > 0.",
     "h1": "Mittel > 0", "criterion_points": "t > 2"},
    {"id": "M04.T2", "mech": "M04", "required": True,
     "test": "Gleiche London-Rendite, gruppiert nach der NY-Rendite (Open 09:30 → Schluss 11:59) des letzten vorherigen Handelstags mit "
             "NY-Daten; Terzile expandierend aus vorherigen Tagen (≥ 20). Effekt = Mittel(nach unterem Terzil) − Mittel(nach oberem).",
     "h1": "Effekt > 0", "criterion_points": "Effekt > 0 (asymmetrische Umkehr)"},
    {"id": "M05.T1", "mech": "M05", "required": True,
     "test": "London-Rendite Open 08:00 → Schluss letzte London-Kerze; NY-Trade in deren Richtung: Einstieg Open 09:30, Ausstieg Schluss "
             "10:29-Kerze (= 10:30), netto −1,00 Pkt. Treffer = Vorzeichen gleich (Nullrenditen ausgeschlossen).",
     "h1": "Trefferquote > 0,5", "criterion_points": "Trefferquote ≥ 55 % UND Netto-Mittel > 0"},
    {"id": "M05.T2", "mech": "M05", "required": False,
     "test": "Zusatz: Trefferquote(London-Range > Median der 20 vorherigen London-Sessions) − Trefferquote(übrige).",
     "h1": "Differenz > 0", "criterion_points": "Differenz > 0 ('stärker')"},
    {"id": "M06.T1", "mech": "M06", "required": True,
     "test": "London. VPIN: Volumen-Buckets der Größe (mittleres Sessionvolumen der 20 vorherigen London-Sessions)/50 über die "
             "chronologisch verketteten London-Minuten (Minuten anteilig auf Buckets verteilt, Kauf = fp_ask, Verkauf = fp_bid); "
             "VPIN(t) = Σ|K−V| / ΣVol über die letzten 50 vollständigen Buckets. Oberes Quintil: VPIN ≥ 80. Perzentil aller VPIN-Werte "
             "vorheriger Sessions. Regression je Minute (t ≥ 29, t+30 in Session): Range(High−Low über t+1…t+30) = a + b·1[oberes Quintil] "
             "+ c·Volumen(t−29…t) + d·Range(t−29…t). Test b > 0.",
     "h1": "b > 0", "criterion_points": "t(b) > 3"},
    {"id": "M06.T2", "mech": "M06", "required": True, "test": "Wie M06.T1 für New York.", "h1": "b > 0",
     "criterion_points": "t(b) > 3"},
    {"id": "M07.T1", "mech": "M07", "required": True,
     "test": "Nur NY, Entscheidungskerze Open 09:45–11:39. OLS Preisänderung (wie M03) auf fp_delta über die 60 vorherigen Minuten "
             "(t−60…t−1, nur vollständige 60 Minuten aus der Session → effektiv ab 10:30, da keine Daten vor 09:30). z = Residuum(t) / "
             "SD der Fenster-Residuen. Ereignis: z·sign(delta_t) > 2. Trade in Delta-Richtung Open t+1 → Schluss t+5, netto −1,00 Pkt.",
     "h1": "Netto-Mittel > 0", "criterion_points": "Netto-Mittel > 0"},
    {"id": "M09.T1", "mech": "M09", "required": True,
     "test": "Nur NY. RVOL = Volumen 09:30–09:44 / Median desselben Fensters der 20 vorherigen NY-Sessions. Signal sign(Schluss "
             "09:44-Kerze − Open 09:30); Einstieg Open 09:45, Ausstieg Schluss 11:59, netto −1,00 Pkt. Test: Trefferquote(RVOL ≥ 1,5) > 0,5.",
     "h1": "Trefferquote(RVOL≥1,5) > 0,5", "criterion_points": "Trefferquote(RVOL ≥ 1,5) ≥ 56 % UND Trefferquote(RVOL ≤ 0,8) ≤ 52 %"},
    {"id": "M09.T2", "mech": "M09", "required": False,
     "test": "Zusatz (Filter): Trefferquote(RVOL ≥ 1,5) − Trefferquote(RVOL ≤ 0,8).", "h1": "Differenz > 0",
     "criterion_points": "Differenz > 0"},
    {"id": "M10.T1", "mech": "M10", "required": True,
     "test": "30-min-Slots (London 6, NY 5), Slot-Rendite = Schluss letzte Slot-Kerze / Open erste − 1. Gepoolte OLS: heutige Slot-"
             "Rendite = a + b·Mittel derselben Slot-Rendite der 20 vorherigen Sessions desselben Typs.",
     "h1": "b > 0", "criterion_points": "b > 0 und t > 3"},
    {"id": "M11.T1", "mech": "M11", "required": True,
     "test": "Alle 180 B/R0-Signale (signals_reference), einzeln simuliert (Fillmodell DATA_DICTIONARY, Ziel 2R ab Fill). Fester Stop = "
             "mittlere strukturelle Stopdistanz d; zeitskaliert = d · m_i / mean(m), m_i = Median der 1m-Range derselben Sessionminute "
             "der 20 vorherigen Sessions desselben Typs (gleiches mittleres Risiko). Stop-out-Quote je 30-min-Bucket ab Sessionstart "
             "(Buckets mit ≥ 5 Trades); Effekt = Varianz(fest) − Varianz(skaliert) der Bucket-Quoten.",
     "h1": "Effekt > 0", "criterion_points": "Varianz(skaliert) < Varianz(fest)"},
    {"id": "M13.T1", "mech": "M13", "required": True,
     "test": "B/R0 tatsächliche Trades (trades_br0_fee050_slip1), Tages-PnL je Handelstag (Tage ohne Trade = 0). Gewicht w_t = "
             "expandierendes Mittel vorheriger σ² / σ²_t, σ²_t = Mittel der Session-Realized-Variance (Σ quadrierte 1m-Logrenditen) der "
             "20 Sessions vor Tag t (≥ 20 Vorwerte). Effekt = Sharpe(w·PnL) − Sharpe(PnL) auf denselben Tagen.",
     "h1": "Effekt > 0 (Verbesserung)", "criterion_points": "Erwartete Null: keine Verbesserung"},
    {"id": "M14.T1", "mech": "M14", "required": True,
     "test": "B/R0 tatsächliche Trades: gepoolte Autokorrelation (Lag 1…5, Mittel) der richtungsbereinigten 1m-Renditen nach Einstieg "
             "(erste = Schluss−Open der Einstiegskerze, danach Schluss−Vorschluss bis einschließlich Ausstiegskerze). Enger Stop = 0,75 × ursprüngliche Stopdistanz, Ziel unverändert; jeder "
             "Trade einzeln neu simuliert. Effekt = (Netto eng − Netto original) · (+1 falls ACF > 0, sonst −1).",
     "h1": "Effekt > 0 (Richtung wie vorhergesagt)", "criterion_points": "Vorzeichen der Erwartungswertänderung = Vorzeichen der ACF"},
    {"id": "M22.T1", "mech": "M22", "required": True,
     "test": "Handelstage = Tage im Export. TOM = letzter Handelstag des Monats + erste 3 Handelstage des Folgemonats. NY-Rendite "
             "Open 09:30 → Schluss 11:59 (Punkte). Effekt = Mittel(TOM) − Mittel(übrige).",
     "h1": "Effekt > 0", "criterion_points": "Effekt > 0 (explorativ, geringe Power)"},
    {"id": "M25.T1", "mech": "M25", "required": True,
     "test": "Nur NY. Zu jeder Kerze t und k ∈ {1,2,3}: Preisraster 0,25 zwischen min Tief und max Hoch der letzten k Kerzen; Level-"
             "Volumen = kumuliertes Footprint-Volumen der Session bis t; Schwelle = 10 % des Medians der Level-Volumen (>0) der Session "
             "bis t. Leere = längster Lauf ≥ 8 aufeinanderfolgender Level unter Schwelle; neue Leere nur, wenn sie keine frühere Leere "
             "derselben Session überlappt. Revisit: Mitte wird in t+1…t+60 (innerhalb Session) gehandelt. Kontrolle: Spiegel-Level "
             "2·Schluss_t − Mitte (gleiche Distanz). Effekt = Revisit-Quote(Leere) − Quote(Kontrolle).",
     "h1": "Effekt > 0", "criterion_points": "Effekt ≥ 10 Prozentpunkte"},
    {"id": "M31.T1", "mech": "M31", "required": True,
     "test": "180 B/R0-Signale, Label = Kandidat netto > 0 (candidates_br0_fee050_slip1). Merkmale zum Signalzeitpunkt: long, NY, "
             "Sessionminute, ATR14, Stopdistanz/ATR14, Signalkerzen-Delta/Volumen (richtungsbereinigt), Delta/Volumen der letzten 5 Kerzen "
             "(richtungsbereinigt), Signalkerzen-Range/ATR14, V1 vs OIP-P. Logistische Regression (L2, λ = 1, Standardisierung aus "
             "Trainingsdaten). Walk-forward nach Monaten: Training = alle Signale vor dem Testmonat, erster Testmonat April 2026. "
             "Gepoolte OOS-AUC; p per Permutation der OOS-Labels (10.000).",
     "h1": "AUC > 0,5", "criterion_points": "Erwartete Null: OOS-AUC ≤ 0,55"},
    {"id": "M34.T1", "mech": "M34", "required": True,
     "test": "Nur NY. Band = Open 09:30 ± Median der NY-Morgen-Range (Hoch−Tief 09:30–12:00) der 20 vorherigen NY-Sessions. Erste "
             "Bandverletzung mit Kerzen-Open vor 11:00 (beide Seiten in einer Kerze → verworfen). Fade: Open t+1 → Schluss t+30, netto "
             "−1,00 Pkt. Rückkehr = Open 09:30 wird bis 12:00 wieder gehandelt.",
     "h1": "Netto-Fade-Mittel > 0", "criterion_points": "Rückkehrquote ≥ 60 % UND Netto-30-min-Fade > 0"},
    {"id": "M36.T1", "mech": "M36", "required": True,
     "test": "Nur NY. |NY-Open − letzter London-Schluss|, |Schluss 09:59 − Open 09:30| und RVOL der ersten Minute (vs Median 20 Vor-"
             "Sessions) jeweils > 90. Perzentil aller VORHERIGEN Tage (expandierend, ≥ 20). Giveback = (Extrem in Richtung 09:30–10:00 − "
             "Schluss 11:59) / Morgen-Range > 0,5. Exakter Binomialtest gegen 0,5.",
     "h1": "Quote > 0,5", "criterion_points": "Quote ≥ 70 %"},
]

NON_FAMILY = {
    "M12": "Kein inferenzieller Test (Eigenschaft einer Bootstrap-Simulation): B/R0 Tages-PnL (1 MNQ, trades_br0_fee050_slip1), "
           "stationärer Block-Bootstrap (mittlere Blocklänge 5 Handelstage, 5.000 Pfade à 231 Handelstage, Seed 4012). LucidFlex-50K-"
           "Trailing-Floor EOD (maxLossLimit 2.000, Lock bei Start+100). Fest 3 MNQ vs. Größe = 3 · k · (Equity − Floor)/2.000 "
           "(fraktional), k per Bisektion so, dass der mittlere End-PnL gleich ist. Kriterium: P(Bruch, proportional) < P(Bruch, fest). "
           "Erfüllt → 'Hinweis (nur roh)', sonst 'verworfen'.",
    "M15": "PBO/CSCV-Teil blocked_by_data (keine Varianten-Renditeledger der ORB-/Noise-Band-Familien im Export). DSR-Teil: B/R0 "
           "Tages-PnL (alle Handelstage), DSR nach Bailey/López de Prado mit V[SR] = 1/T (Null ohne Können), N = 15.826 (ALPHA-001 54 + "
           "ALPHA-002 5.400 + ALPHA-003 252 + ALPHA-008 10.000 + 120 Inventar-Strategien); Sensitivität N = 120. Kriterium DSR > 0,95. "
           "Nicht in der Holm-Familie (selbst eine Mehrfachtest-Korrektur).",
    "M32": "Nur beschreibend: AR(1) der Abweichung Schluss − Session-VWAP (gepoolt je Session-Typ), Halbwertszeit = −ln2/ln φ. Der "
           "Exit-Vergleich (OTR vs. Grid) ist unterbestimmt (keine Einstiegsregel) → nicht_getestet.",
}

BLOCKED = {
    "M08": "Kein Kalender der 10:00-ET-Veröffentlichungen im Export.",
    "M16": "Keine strukturierten, einheitengleichen Literatur-Effektgrößen im Export (library.jsonl enthält keine vergleichbaren Zahlen).",
    "M20": "Keine Optionsdaten (Open Interest/Gamma je Strike).",
    "M21": "Kein FOMC-Kalender im Export.",
    "M23": "NY-Fenster endet 12:00 ET, letzte 30 min RTH fehlen.",
    "M28": "Keine vorzeichenbehafteten Trade-Anzahlen (Footprint: Trades je Preis ohne Seite; nur Volumen ist signiert).",
    "M29": "Kein Kalender der Makro-Veröffentlichungen im Export.",
    "M30": "Keine lange Tageshistorie (11 Monate, nur zwei Session-Fenster).",
    "M33": "Keine ETF-/Kassaindex-Daten.",
    "M35": "Keine Orderbuch-/Queue-Daten; 'queue-size proxy' ohne Buch nicht definierbar.",
    "M37": "Kein Ereigniskalender; laut mechanisms.json ohnehin zu wenige Trades.",
}

NOT_RETESTED = {
    "M17": "Regel verweist auf abgeschlossene ORB-Studien (OIP, V2 breakout, OR15 failure); keine neue prüfbare Regel.",
    "M18": "Verweis auf abgeschlossene Noise-Band-Studie.",
    "M19": "Verweis auf abgeschlossene VWAP-Studien.",
    "M24": "Verweis auf verworfene M1-Studie; ausdrücklich 'not repeated'.",
    "M26": "Verweis auf abgeschlossene Absorptionsstudien.",
    "M27": "Verweis auf abgeschlossene POC-/Volumenknoten-Studien.",
}
