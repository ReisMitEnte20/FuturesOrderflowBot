# PROJECT ALPHA II – Literatur-Audit und neue Mechanismen (CLAUDE-CASH-01, Punkt 5)

Stand 13.12.2026. Worktree `A:\Projects\FOB-alpha`, Branch `research/alpha2-pair`. Daten: MNQ, 448 Sessions 02.01.–24.11.2026, DataVersion `a43d6e8dba26ad30`. Nur frei zugängliche Seiten/APIs; Rohantworten unter `F:\FOB-Alpha\papers-raw\alpha2\`.

## A) Audit der 37 Mechanismen (Quelle: `F:\FOB-Alpha\runs\ALPHA-004\report.json`, nicht der md-Text)

Zählung: **gerechnet**: 19, **nur erwähnt/verweist auf frühere Studie**: 6, **datenbedingt blockiert**: 11, **nicht getestet/unterbestimmt**: 1 (Summe 37).

Abweichungen zur Report-Zählung (Hinweis 2 / blocked 12 / nicht_getestet 7 / verworfen 16): M15 steht im Report als `blocked_by_data`, hat aber einen gerechneten DSR-Teil → hier *gerechnet* (teilweise); M12 (Simulation ohne p) → *gerechnet*; M32 (nur beschreibende Halbwertszeit) → *unterbestimmt*. M09 (n=2 bzw. 22) und M36 (n=1) wurden gerechnet, sind aber entartet. M16 ist nicht durch Marktdaten, sondern durch fehlende einheitliche Literatur-Effektgrößen blockiert. 21 Familientests, 0 nach Holm bestätigt.

| ID | Name | Status | Report-Urteil | Beleg (Feld in report.json) |
|---|---|---|---|---|
| M01 | Round-number stop-loss cascade (continuation after crossing) | gerechnet | verworfen | Sections.tests[M01.T1]: n=668, Effekt=-1,184, p roh=0,6563 |
| M02 | Round-number take-profit reversal (approach without cross) | gerechnet | verworfen | Sections.tests[M02.T1]: n=324, Effekt=-6,34, p roh=0,9296 |
| M03 | Illiquidity-conditioned early-session momentum | gerechnet | verworfen | Sections.tests[M03.T1]: n=79, Effekt=-0,0696, p roh=0,894 |
| M04 | European-open drift in index futures | gerechnet | verworfen | Sections.tests[M04.T1]: n=228, Effekt=3,484, p roh=0,2646; Sections.tests[M04.T2]: n=139, Effekt=-16,57, p roh=0,8749 |
| M05 | Cross-session momentum London -> New York | gerechnet | verworfen | Sections.tests[M05.T1]: n=215, Effekt=-0,0395, p roh=0,8781; Sections.tests[M05.T2]: n=197, Effekt=-0,0437, p roh=0,7281 |
| M06 | Flow toxicity (VPIN) as short-term volatility predictor | gerechnet | verworfen | Sections.tests[M06.T1]: n=25047, Effekt=-8,783, p roh=1; Sections.tests[M06.T2]: n=18006, Effekt=-9,377, p roh=0,9937 |
| M07 | Price-impact residual: thin-liquidity continuation | gerechnet | verworfen | Sections.tests[M07.T1]: n=324, Effekt=-4,332, p roh=0,9779 |
| M08 | Post-release price-pressure reversal (10:00 ET releases) | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M08].note: Kein Kalender der 10:00-ET-Veröffentlichungen im Export. |
| M09 | Relative-volume regime for opening trend persistence | gerechnet | verworfen | Sections.tests[M09.T1]: n=2, Effekt=0, p roh=0,5; Sections.tests[M09.T2]: n=22, Effekt=0,15, p roh=0,3519 – gerechnet, aber n entartet (faktisch nicht aussagekräftig) |
| M10 | Same-slot periodicity of returns | gerechnet | verworfen | Sections.tests[M10.T1]: n=2248, Effekt=-0,5214, p roh=0,9983 |
| M11 | Time-of-day volatility normalization | gerechnet | verworfen | Sections.tests[M11.T1]: n=169, Effekt=0,0187, p roh=0,1047 |
| M12 | Drawdown-floor proportional sizing | gerechnet | Hinweis (nur roh) | Sections.nonFamily[M12]: Simulation, pBreachFixed3=0,0876, pBreachProportional=0; kein p, nicht in Holm-Familie |
| M13 | Volatility-managed position sizing | gerechnet | verworfen | Sections.tests[M13.T1]: n=201, Effekt=-0,2697, p roh=0,7512 |
| M14 | Stop-loss value requires momentum | gerechnet | verworfen | Sections.tests[M14.T1]: n=172, Effekt=0,0799, p roh=0,4897 |
| M15 | Multiple-testing control of our strategy search (PBO/DSR/SPA) | gerechnet | blocked_by_data | Sections.nonFamily[M15]: DSR berechnet (N=15826: 0,0535; N=120: 0,5299); PBO/CSCV-Teil blocked – Report-Urteil 'blocked_by_data' |
| M16 | Post-publication decay of anomalies | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M16].note: Keine strukturierten, einheitengleichen Literatur-Effektgrößen im Export (library.jsonl enthält keine vergleichbaren Zahlen). |
| M17 | Opening range breakout / opening drive | nur erwähnt/verweist auf frühere Studie | nicht_getestet | Sections.mechanisms[M17].note: Regel verweist auf abgeschlossene ORB-Studien (OIP, V2 breakout, OR15 failure); keine neue prüfbare Regel. |
| M18 | Noise-band intraday momentum | nur erwähnt/verweist auf frühere Studie | nicht_getestet | Sections.mechanisms[M18].note: Verweis auf abgeschlossene Noise-Band-Studie. |
| M19 | VWAP trend state | nur erwähnt/verweist auf frühere Studie | nicht_getestet | Sections.mechanisms[M19].note: Verweis auf abgeschlossene VWAP-Studien. |
| M20 | Dealer gamma hedging momentum/reversal | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M20].note: Keine Optionsdaten (Open Interest/Gamma je Strike). |
| M21 | FOMC-cycle and pre-FOMC equity returns | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M21].note: Kein FOMC-Kalender im Export. |
| M22 | Turn-of-month / dash-for-cash | gerechnet | Hinweis (nur roh) | Sections.tests[M22.T1]: n=220, Effekt=76,49, p roh=0,03059 |
| M23 | End-of-day momentum and reversal | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M23].note: NY-Fenster endet 12:00 ET, letzte 30 min RTH fehlen. |
| M24 | High open reverses in the first hour | nur erwähnt/verweist auf frühere Studie | nicht_getestet | Sections.mechanisms[M24].note: Verweis auf verworfene M1-Studie; ausdrücklich 'not repeated'. |
| M25 | Liquidity-void revisits | gerechnet | verworfen | Sections.tests[M25.T1]: n=1010, Effekt=-0,0178, p roh=0,872 |
| M26 | Hidden liquidity / absorption | nur erwähnt/verweist auf frühere Studie | nicht_getestet | Sections.mechanisms[M26].note: Verweis auf abgeschlossene Absorptionsstudien. |
| M27 | Support/resistance as liquidity depth | nur erwähnt/verweist auf frühere Studie | nicht_getestet | Sections.mechanisms[M27].note: Verweis auf abgeschlossene POC-/Volumenknoten-Studien. |
| M28 | Probability of informed trading | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M28].note: Keine vorzeichenbehafteten Trade-Anzahlen (Footprint: Trades je Preis ohne Seite; nur Volumen ist signiert). |
| M29 | Macro-release volatility window as risk filter | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M29].note: Kein Kalender der Makro-Veröffentlichungen im Export. |
| M30 | Monthly time-series momentum | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M30].note: Keine lange Tageshistorie (11 Monate, nur zwei Session-Fenster). |
| M31 | Meta-labeling of primary signals | gerechnet | verworfen | Sections.tests[M31.T1]: n=142, Effekt=0,0606, p roh=0,1087 |
| M32 | Optimal exits from OU calibration | nicht getestet/unterbestimmt | nicht_getestet | Sections.nonFamily[M32]: nur Halbwertszeit beschreibend (London 54,2 / NY 54,4 min); Exit-Vergleich ohne Einstiegsregel unterbestimmt |
| M33 | Futures lead price discovery | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M33].note: Keine ETF-/Kassaindex-Daten. |
| M34 | Implied-volatility band reversion | gerechnet | verworfen | Sections.tests[M34.T1]: n=41, Effekt=-34,26, p roh=0,9634 |
| M35 | Passive vs aggressive entry | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M35].note: Keine Orderbuch-/Queue-Daten; 'queue-size proxy' ohne Buch nicht definierbar. |
| M36 | Gap/volume/volatility day classifier with peak giveback | gerechnet | verworfen | Sections.tests[M36.T1]: n=1, Effekt=-0,5, p roh=1 – gerechnet, aber n entartet (faktisch nicht aussagekräftig) |
| M37 | Event-free Friday ORB | datenbedingt blockiert | blocked_by_data | Sections.mechanisms[M37].note: Kein Ereigniskalender; laut mechanisms.json ohnehin zu wenige Trades. |

## B) Neue Mechanismen (Matrix `research/alpha/papers/alpha2_mechanism_matrix.csv`)

Sechs neue Mechanismen (N01–N06) plus ein Duplikatverdacht (N07, nicht gezählt). Lesetiefe ehrlich: überwiegend Abstract; Harris (1986) nur über eine Sekundärquelle (Volltext Fortune 1998).

| ID | Quelle | Lesetiefe | Mechanismus (kurz) | Mit unseren Daten | Nächster bestehender | Urteil |
|---|---|---|---|---|---|---|
| N01 | Harris (1986), https://doi.org/10.1016/0304-405x(86)90044-9 | Titel/Metadaten | Montags fallen die Kurse in den ersten 45 Handelsminuten und holen den Verlust im weiteren Montagshandel wieder auf (so Fortune 1998 über Ha… | ja (42 NY-Montage, 178 Kontrolltage; geringe Teststärke) | M22 Turn-of-month (Kalendereffekt, Hinweis nur roh) bzw. M37 Event-free Friday O | neu: kein Wochentagstest in ALPHA-004, ALPHA-007 (46 Merkmale ohne Woc |
| N02 | Stoll (1987), https://doi.org/10.2469/faj.v43.n2.16 | Abstract | Glattstellung von Index-Arbitrage zum Verfalls-Settlement erzeugt Preisdruck, der sich am Folgemorgen umkehrt (mittlerer Preiseffekt ca. 0,4… | teilweise: ca. 11 Verfallstage im Zeitraum, SOQ und Open Interest fehlen; Teststärke praktisch null | M20 Dealer gamma hedging (blocked: Optionsdaten); M37 Event-free Friday ORB | neu als Kalendervariante (nutzt nur Verfallsdatum, nicht Gamma); verwa |
| N03 | Campbell (1993), https://doi.org/10.2307/2118454 | Abstract | Die Autokorrelation der Renditen sinkt mit dem Volumen: Bewegungen bei hohem Volumen (nicht-informierter Druck, von risikoaversen Market Mak… | ja | M07 Price-impact residual (Fortsetzung bei dünner Liquidität, verworfen: -4,33 P | Teil-Duplikat: komplementäre Seite von M07 (Rendite x Volumen-Interakt |
| N04 | Xiao (2020), https://doi.org/10.1111/jfir.12223 | Abstract | Sprünge ohne News (57 %) werden mindestens 60 min umgekehrt; Sprünge auf geplante News ebenfalls Umkehr, auf ungeplante News Momentum; negat… | teilweise: Sprungerkennung auf 1m möglich, Trennung nach News fehlt (kein Kalender), 1m-Auflösung überschätzt Sprünge | M07 Price-impact residual; M01 Round-number cascade; OIP-P; ALPHA-007 ret1 | neu (statistisch definierte Sprünge), aber eng verwandt mit Kurzfrist- |
| N05 | Ariel (1990), https://doi.org/10.1111/j.1540-6261.1990.tb03731.x | Abstract | Am Handelstag vor Börsenfeiertagen steigen Aktien überproportional oft; Rendite 9-14-fach über dem Rest, über den ganzen Tag verteilt.… | nein (praktisch): nur ca. 7 Vor-Feiertage im Zeitraum (16.01., 13.02., 02.04., 22.05., 18.06., 02.07., 04.09.) | M22 Turn-of-month | neu (anderer Kalenderschlüssel) |
| N06 | Kamstra (2000), https://doi.org/10.1257/aer.90.4.1005 | Abstract | Freitag-zu-Montag-Rendite an Wochenenden der Zeitumstellung 200-500 % negativer als an anderen Wochenenden (Schlafstörung).… | nein: 4 Ereignisse, kein Freitagsschluss (keine Ganztagsdaten) | keiner (Kalender); am nächsten N01/M22 | neu |
| N07 | Grant (2005), https://doi.org/10.1016/j.jbankfin.2004.04.006 | nur Titel/Metadaten | Intraday-Preisumkehr in US-Index-Futures (Inhalt über den Titel hinaus nicht gelesen).… | unterbestimmt | OIP-P (Opening-Impulse-Pullback), M24 High open reverses, ALPHA-007 ret-Merkmale | Duplikatverdacht, nicht als neuer Mechanismus gezählt |

**Gegenstudien / gescheiterte Replikationen**

- N01: Connolly (1989) JFQA: Wochentags-/Wochenendeffekt methodenabhängig, ab 1975 verschwunden; Robins & Smith (2016) Critical Finance Review: nach 1975 insignifikant (-5bp/-1bp); Fortune (1998): negative Wochenend-Drift nach 1987 verschwunden (https://doi.org/10.2307/2330769 ; https://doi.org/10.1561/104.00000038 ; https://www.bostonfed.org/-/media/Documents/Workingpapers/PDF/wp98_6.pdf)
- N02: Chow, Yung & Zhang (2002) J. Futures Markets: Hongkong keine Preisumkehr nach Verfall; Suliga (2017) Managerial Economics: keine Umkehr bei WIG20/mWIG40-Indizes (nur bei Einzelaktien) (https://doi.org/10.1002/fut.10054 ; https://doi.org/10.7494/manage.2017.18.2.201)
- N03: Säfvenblad (2000/WP 1997) JBF: Index bestätigt, Einzelaktien zeigen das Gegenteil (Autokorrelation steigt mit Volumen), Index-Effekt passt auch zu Nonsynchronous Trading; Gervais, Kaniel & Mingelgrin (2001): High-volume return premium (andere Vorhersage; bereits in assessments.jsonl) (https://doi.org/10.1016/s0378-4266(99)00071-0 ; https://swopec.hhs.se/hastef/papers/hastef0191.pdf ; https://doi.org/10.1111/0022-1082.00349)
- N04: Christensen, Oomen & Podolskij (2014) JFE: auf Tickebene sind Sprünge selten, Sprungvarianz rund eine Größenordnung kleiner als üblich geschätzt (Volatilitätsschübe statt Sprünge); Miao et al. (2013): Großteil der ES-Sprünge 08:30/10:00 ET newsbedingt (https://doi.org/10.1016/j.jfineco.2014.07.007 ; https://arxiv.org/abs/2602.10925 ; https://doi.org/10.1002/fut.21627)
- N05: Vergin & McGinnis (1999) Applied Financial Economics: Feiertagseffekt 1987-1996 für große Firmen verschwunden (https://doi.org/10.1080/096031099332131)
- N06: Pinegar (2002) AER Comment: nur Herbst signifikant, getrieben von zwei Krisen-Ausreißern, Bayes-Odds bevorzugen H0; Worthington (2003): kein Effekt in Australien (https://doi.org/10.1257/00028280260344786 ; https://doi.org/10.1111/j.1759-3441.2003.tb01128.x)
- N07: keine gefunden; gesucht: OpenAlex/Crossref/Semantic Scholar nach DOI, IDEAS-Seite, WebSearch 'intraday price reversals index futures', SSRN (403) (keine URL)

Neue Bibliothekseinträge: 20 Datensätze an `research/alpha/papers/library.jsonl` angehängt (Dedupe über DOI/SSRN/arXiv/normalisierten Titel; NBER-Fassung von Campbell/Grossman/Wang als Titel-Duplikat übersprungen; Harris 1986, Junkus 1986, Herbst & Maberly 1990, Llorente et al. 2002, Gervais et al. 2001 waren schon vorhanden). Topic-Marker `alpha2_lit`.

Zugriffsprobleme: SSRN (Abstract- und Delivery-Seiten) und ScienceDirect lieferten HTTP 403; IDEAS ohne Abstract für Harris (1986) und Grant/Wolf/Yu (2005); Semantic Scholar ohne Abstracts für diese DOIs; Bohrium nur Bot-Schutz. Keine Umgehung versucht.

## C) Auswahl einer Hypothese

Kriterien: unabhängig von POI-/Orderflow-Logik, mit unseren Daten prüfbar, möglichst ohne freie Parameter. N02 (≈11 Verfallstage), N05 (≈7 Vor-Feiertage) und N06 (4 Ereignisse, kein Freitagsschluss) scheiden an der Fallzahl; N03 überschneidet sich mit M07 und hat mehrere freie Designparameter; N04 kann News- und No-News-Sprünge ohne Kalender nicht trennen. **Gewählt: N01 Montagmorgen-Effekt** – eine einzige, aus der Literatur festgelegte Regel (erste 45 Minuten, Montag gegen Di–Fr), keine Schwellen. Erwartung ehrlich: Die Gegenstudien (Connolly 1989, Fortune 1998, Robins & Smith 2016) sprechen für das Verschwinden; die Teststärke ist mit ≈42 Montagen gering.

### Vorregistrierung

SHA-256 von `F:\FOB-Alpha\runs\ALPHA2-LIT-01\prereg.json`: `06b499036f49308cafefb84774885997d593cb6451508dac9ea11f5bf8944336` (vor jeder Rechnung auf Ergebnisdaten geschrieben).

```json
{
  "Id": "ALPHA2-LIT-01",
  "Title": "Montagmorgen-Effekt (Harris 1986) auf MNQ, NY 09:31-10:15 ET",
  "Source": "Harris (1986) JFE 16(1) 99-117, doi:10.1016/0304-405x(86)90044-9 (Befund laut Fortune 1998, Boston Fed WP 98-6: Kursrückgang in den ersten 45 Handelsminuten am Montag); Matrix-ID N01",
  "Hypothesis": "Auf MNQ ist die Rendite in den ersten 45 Minuten der NY-Kassasitzung an Montagen niedriger als an Dienstag bis Freitag. Ein Short an Montagen 09:31->10:15 ET ist nach Kosten besser als derselbe Short an Dienstag bis Freitag und netto positiv.",
  "H0": "D = Mittel(Netto Montag-Short) - Mittel(Netto Di-Fr-Short) <= 0 (Punkte je Trade).",
  "Rule": {
    "Universe": "NY-Sessions aus sessions.parquet mit used = 1 und data_gap_day = 0.",
    "Weekday": "Wochentag des Börsentags (Feld day, America/New_York). Montag = Wochentag 0. Kein Ersatz-Montag nach Feiertagen.",
    "Decision": "Am Schluss der 1m-Kerze mit t_open 09:30 ET (Wochentag ist dann bekannt).",
    "Entry": "SHORT 1 MNQ zum Open der Kerze 09:31 ET; Fill = Open - 1 Tick (0,25 Punkte).",
    "Exit": "Zeit-Exit: Entscheidung am Schluss der Kerze 10:14 ET, Kauf zum Open der Kerze 10:15 ET; Fill = Open + 1 Tick. Kein Stop, kein Ziel.",
    "MissingMinutes": "Fehlt eine der Kerzen 09:30, 09:31 oder 10:15 ET, entfällt der Tag (Strategie und Kontrolle). Kein Verschieben auf die nächste vorhandene Minute.",
    "NetFormula": "net_usd = (entry_fill - exit_fill) * 2,00 - 2 * 0,50; net_pts = net_usd / 2,00. Brutto: gross_pts = Open(09:31) - Open(10:15)."
  },
  "Control": "Genau eine Kontrollregel: identischer Short (gleiche Zeiten, gleiche Kosten) an Dienstag bis Freitag.",
  "Costs": {
    "TickPoints": 0.25,
    "PointValueUsd": 2.0,
    "FeeUsdPerSide": 0.5,
    "SlippageTicksPerSide": 1,
    "RoundTripCostPoints": 1.0
  },
  "Statistics": {
    "Primary": "D = Mittel(net_pts Montag) - Mittel(net_pts Di-Fr).",
    "Bootstrap": "Day-Block-Bootstrap: Tag = Block (ein Trade je Tag); Ziehen mit Zurücklegen getrennt in Montags- und Kontrollgruppe, B = 10000, Seed 13122026 (numpy default_rng). Einseitiger p-Wert p_D = (1 + #{D*_b - D >= D}) / (B + 1). Analog p_M für Mittel(net_pts Montag) > 0.",
    "Descriptive": "n je Gruppe, Mittel brutto/netto, Trefferquote, Summe USD, t-Wert (Welch) nur beschreibend."
  },
  "DataWindow": "2026-01-02 bis 2026-11-24 (DataVersion a43d6e8dba26ad30), nur NewYork.",
  "Split": "dev = Tag < 2026-09-01, test = Tag >= 2026-09-01. Beide Hälften sind bekannte Forschungshistorie (andere Strategien wurden auf allen Sessions entworfen); test ist KEIN echtes Out-of-Sample.",
  "SuccessCriterion": "Bestätigt nur wenn alle gelten: (1) D > 0 und p_D < 0,05; (2) Mittel(net_pts Montag) > 0; (3) D > 0 sowohl in dev als auch in test. Sonst: nicht bestätigt.",
  "NumberOfTests": 1,
  "Power": "Ca. 42 Montage gegen ca. 178 Kontrolltage; kleine Effekte sind nicht nachweisbar. Nichtablehnung ist kein Beleg für Abwesenheit eines kleinen Effekts.",
  "NoVariants": "Keine Optimierung, keine weiteren Fenster, keine London-Variante, keine Stops/Ziele, keine Parametervariation.",
  "PriorInspection": "Vor der Registrierung wurden nur Abdeckungen geprüft (NY-Sessions je Wochentag: Mo 42, Di 46, Mi 46, Do 44, Fr 42; Kerzen 09:30/09:31/10:15 ET an allen 220 Tagen vorhanden; used = 1 und data_gap_day = 0 an allen 220 Tagen). Keine Renditen nach Wochentag angesehen. Bekannt war die ALPHA-007-Tabelle (46 Merkmale, kein Wochentagsmerkmal).",
  "Seed": 13122026,
  "RegisteredUtc": "2026-12-13T06:34:18Z"
}
```

### Ergebnis

Gerechnet nach der Registrierung mit `research/alpha/infocontent/alpha2_lit01.py --export F:\FOB-Alpha\export-staging\ALPHA_RESEARCH_EXPORT --out F:\FOB-Alpha\runs\ALPHA2-LIT-01`
(deterministisch, Seed 13122026, B = 10.000; zweimal gelaufen mit identischen Zahlen). Report: `F:\FOB-Alpha\runs\ALPHA2-LIT-01\report.json`, Engine `python-alpha2-lit-1`.

| Teil | n Mo / n Di–Fr | Mo-Short netto (Pkt/Trade) | Kontrolle netto (Pkt/Trade) | D (Pkt) | p (Bootstrap, einseitig) |
|---|---|---|---|---|---|
| gesamt | 42 / 178 | −22,34 (brutto −21,34; Summe −1.876,50 USD; Treffer 40,5 %) | +8,64 | −30,98 (95 %: −84,10 bis +21,11) | 0,876 |
| dev (< 01.09.) | 32 / 132 | −7,37 | +7,30 | −14,67 | 0,689 |
| test (≥ 01.09.) | 10 / 46 | −70,25 | +12,47 | −82,72 | 0,897 |

Kosten: 1 Tick Slippage + 0,50 USD je Seite = 1,0 Punkt je Round Turn. Keine Tage wegen fehlender Kerzen entfallen.
Kriterien (1) D > 0 und p < 0,05, (2) Montag netto > 0, (3) D > 0 in dev und test: **alle nicht erfüllt**.

**Urteil: nicht bestätigt.** Der Montagmorgen-Short ist auf MNQ 2026 nicht besser als derselbe Short an Di–Fr; das Vorzeichen liegt sogar entgegengesetzt
zu Harris (1986), passend zu den Gegenstudien. Die Gegenrichtung („Montag long“) wird **nicht** als Befund gewertet – sie wäre eine nachträgliche Hypothese
und ist bei p ≈ 0,12 (zweiseitig gelesen) ohnehin nicht belastbar. Teststärke gering (42 Montage, SD ≈ 158 Punkte je Trade); test-Hälfte nur 10 Montage.
Kein Kandidat, keine Varianten gerechnet.
