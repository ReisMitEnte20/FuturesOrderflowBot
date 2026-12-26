# NEXUS M1 · Marktbeschreibung ES gegen MNQ – Protokoll MKT-V1.0 (vor dem ersten Ergebnis eingefroren)

- **Auftrag:** Astra-Direktive 08 §5, mit der Korrektur: NQ entfällt, nur ES gegen MNQ.
- **Code:** `research/nexus/market_es_mnq.py`.
- **Tests:** `research/nexus/test_market_es_mnq.py`, 12 Tests mit synthetischen Daten.
- **Lock:** `docs/nexus/locks/MARKT_ES_MNQ.lock.json`.

## 1 Zweck und Grenzen

- **Rein beschreibend:**
  - Registerzweck `descriptive`, Block **DEV** (2021-01-01 bis 2024-06-30).
  - Der Code verweigert jeden anderen Tag selbst (`assert_dev_day`). VAL, FINAL, CMP, FWD und Y2019/2020 bleiben unberührt.
- **Keine Strategie:** keine Einstiegsregel, keine Kosten, kein Gewinn.
- **Keine Horizontwahl:** Es wird kein „bester Horizont“ ausgewählt, alle Horizonte und Fenster werden berichtet.
- **Spätere Nutzung:** Jede Strategie auf Basis dieser Zahlen braucht eine eigene Vorregistrierung. Auswahl auf DEV-A, Bestätigung auf DEV-B, danach VAL.
- **Datengrundlage:** nur Trades mit Aggressorseite (ATAS CumulativeTrades). Kein Bid/Ask, kein Orderbuch.
- **Zeitstempel:**
  - Millisekunden; ob Börsen- oder Empfangszeit, ist undokumentiert.
  - Kleinster Horizont deshalb 1 s. Darunter keine Aussage.
  - 1-s- und 5-s-Ergebnisse gelten nur mit Vorbehalt: Nicht-synchroner Handel (veralteter letzter Preis des weniger aktiven Marktes) erzeugt mechanisch einen scheinbaren Vorlauf des aktiveren Marktes.

## 2 Fragen (vorab festgelegt)

| Nr. | Frage | Kennzahlen |
|---|---|---|
| F1 | Aktivität und Tradegröße | Trades/Tag, Volumen/Tag, mittlere Größe, Volumen- und Tradeanteile je Größenklasse (1, 2, 3–4, 5–9, 10–19, 20–49, 50–99, ≥ 100), aktive Sekunden |
| F2 | Volatilität und Preis je Volumen | RV aus 1-min-Log-Renditen, Σ\|r₁ₘ\| / Volumen (Punkte je 1.000 Kontrakte), \|Delta\|/Volumen je Minute (Ungleichgewicht), Käuferanteil |
| F3 | Preisentdeckung: Wer bewegt sich zuerst? | Korrelationen der Log-Renditen, gleichzeitig sowie ES(t)→MNQ(t+1), MNQ(t)→ES(t+1), Lag 2 in beide Richtungen; Asymmetrie A = corr(ES_t, MNQ_t+1) − corr(MNQ_t, ES_t+1) |
| F4 | Marktübergreifender Orderflow | corr(Delta_ES,t; r_MNQ,t+1), corr(Delta_MNQ,t; r_ES,t+1), eigenes Delta → eigene Folgerendite, gleichzeitige Delta-Rendite-Kopplung |
| F5 | Eigene Autokorrelation je Horizont (Fortsetzung gegen Umkehr) | corr(r_t, r_t+1) je Instrument |

## 3 Daten und Aufbereitung

- **Tage:** gemeinsame gute Tage beider Serien (`xmarket.common_days`, Status COMPLETE*), nur Sessions vom Typ `REGULAR` (`globex`). Verkürzte Tage ausgeschlossen.
- **Raster:**
  - 1-s-Raster im Fenster [max(erster Trade beider Serien), min(letzter Trade)] innerhalb der CME-Session (18:00–17:00 ET).
  - Letzter Preis je Sekunde; Delta, Volumen und Trades je Sekunde.
- **Aktiv:** Ein Intervallende zählt, wenn **beide** Märkte in den letzten 120 s gehandelt haben. Eine Rendite zählt nur, wenn beide Enden aktiv sind.
- **Horizonte:** 1, 5, 15, 30, 60, 300, 900 und 1800 s (1 s bis 30 min), Raster ab Fensterbeginn.
- **Delta:** je Tag, Instrument und Horizont durch den quadratischen Mittelwert standardisiert.
- **Tageszeitfenster (ET, Ende des x-Intervalls):**

| Fenster | Zeit |
|---|---|
| ASIA | 18:00–02:00 |
| LONDON | 02:00–08:30 |
| PRE | 08:30–09:30 |
| OPEN | 09:30–10:30 |
| MID | 10:30–14:00 |
| AFT | 14:00–15:00 |
| CLOSE | 15:00–16:00 |
| POST | 16:00–17:00 |

- **Volatilitätsregime (kausal):**
  - Grundlage: RTH-Realvolatilität (1 min) von MNQ am Vortag, geteilt durch den Median der 20 Tage davor.
  - Einteilung: niedrig < 0,8; mittel 0,8–1,25; hoch > 1,25.
  - Die ersten 21 Tage bleiben ohne Einteilung.

## 4 Statistik

- **Gepoolte Korrelation** aus Tagessummen (n, Σx, Σy, Σx², Σy², Σxy), je Horizont × Paar × Fenster und gesamt.
- **Unsicherheit:** Tag-Block-Bootstrap mit 2.000 Wiederholungen (Seed 20261226; Regime 1.000) → 95-%-Intervalle.
- **p-Wert der Asymmetrie:** zweiseitig, 2·min(P(A* ≤ 0), P(A* ≥ 0)).
- **Mehrfachtests:** Holm über alle 64 Asymmetrietests (8 Horizonte × 8 Fenster).
- **Stabilität:** DEV-A (2021–2022) gegen DEV-B (2023–2024H1) getrennt berichtet.
- **Kriterium „belegt“:** Holm-p < 0,05 **und** 95-%-Intervall ohne 0 **und** gleiches Vorzeichen in DEV-A und DEV-B, bei Horizont ≥ 15 s. Sonst „nicht belegt“. Bei 1–5 s höchstens „Hinweis, mechanisch verzerrbar“.
- **Anzahl Versuche:** 0 Strategieversuche, 64 registrierte Asymmetrietests. Ein Registereintrag `NEXUS/M1-MARKT`, configId `MKT-V1.0`, Zweck `descriptive`.

## 5 Negativtests (synthetisch, vor dem Einfrieren grün)

1. ES führt MNQ um 5 s → A(5 s) > 0,8. MNQ führt → Vorzeichen kehrt sich um.
2. Unabhängige Irrfahrten → alle Korrelationen innerhalb von ~4,5 Standardfehlern um 0.
3. Gleichzeitige Bewegung ohne Verzug → Korrelation ≈ 1, kein Vorlauf.
4. Delta unabhängig vom Preis → keine Delta-Rendite-Korrelation.
5. Tagessummen addieren exakt zur Korrelation der Gesamtreihe.
6. Nicht-DEV-Tage (VAL, FINAL, CMP, 2019, 2020) → `RegisterViolation`.
7. Fenstergrenzen, Mindesthorizont 1 s, inaktive Intervallenden ausgeschlossen.
8. Regime-Einteilung kausal: Künftige Werte ändern kein Label.
9. Holm und Bootstrap reproduzierbar.

**Technische QA vor dem Einfrieren:**
- Ein Tag aus Y2019 (2019-09-17), Zweck `qa`.
- Geprüft wurden nur Laufzeit (0,7 s Laden, 0,1 s Rechnen), Formen und Zellbelegung (820 von 832 Zellen besetzt). Keine Kennzahl angesehen.

## 6 Ressourcen und Ablauf

- Zwei Prozesse (`run --chunk 0/1 --chunks 2`), je Tag beide Tagesdateien über `ResearchGuard`, Checkpoint je Tag.
- Ablage: `A:/FOB-Data/_state/nexus/mkt_v1/days/<Tag>.npz`, nie im Repo. Keine globale Abfrage.
- Danach `report --log` → `report.json`. Das Ergebnisdokument `docs/nexus/MARKT_ES_MNQ_ERGEBNIS.md` entsteht erst daraus.
- **Fehler nach dem Einfrieren:** nur als neue Version (MKT-V1.1) mit eigenem Lock und Registereintrag.
