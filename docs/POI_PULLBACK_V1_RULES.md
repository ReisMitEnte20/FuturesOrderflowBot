# POI-Pullback mit Absorption und Momentum V1 – Regeln (vor dem ersten Lauf festgelegt)

Festgelegt am 2026-12-10, **vor** dem ersten Lauf. Nur Simulation, keine Orders. Visuelles Vorbild: zwei ATAS-Screenshots des Nutzers
(gelbe Boxen, Marker „129“ und „61“ sind Beschriftungen, **keine** Schwellen). Die Screenshots liegen dem Repository nicht vor; der
07.12. ist nicht als Tick-Mitschnitt vorhanden (Mitschnitt `20261207-212312` beginnt 21:23 UTC, nach beiden Sessions) – es gibt daher
keinen Bild-/Replay-Abgleich mit genau diesen Fällen. Ein Kern (`PoiPullbackEngine`) für beide Datenpfade.

Beschrieben für **Long**; Short spiegelbildlich (Hoch ↔ Tief, über ↔ unter, Sell- ↔ Buy-Marker, Delta-Vorzeichen umgekehrt).

## 1. Ausgangssituation (Location auf 1m)

- **POI-Kontakt:** abgeschlossene 1m-Kerze k mit Tief ≤ Oberkante und Hoch ≥ Unterkante einer Zone, die **vor** dem Beginn von k bekannt war;
  Schluss(k−1) > Oberkante (Annäherung von oben). Alle in derselben Kerze berührten Zonen bilden **einen** Kandidaten. Je Richtung höchstens ein
  laufender Kandidat.
- **Zonen:** Session-VWAP (±1 Tick, Stand Vorkerze), entwickelndes Volumenprofil POC/VAH/VAL (±1 Tick, Stand Vorkerze), HVN-Zonen
  abgeschlossener 30-min-Profile (Nachbau), im Minutenpfad zusätzlich der POI-Katalog (`docs/POI_MOMENTUM_RULES.md` §1: vorherige
  London/NY-Hochs/-Tiefs, Profile VAH/POC/VAL, LVN). Keine später fertigen Tagesprofile.
- **Situation:** **B (Fortsetzung)**, wenn der letzte abgeschlossene 5m-Schluss über dem Schluss drei 5m-Kerzen davor liegt (Momentum in
  Handelsrichtung); sonst **A (Umkehr)**. Gleiche Entry-Logik.

## 2. Rücksetzer auf dem Ausführungschart

Ausführungschart: echte Ticks → 4RxV (Session-Scale aus der Engine, London 2 / NY 4); Minutenpfad → 1m.
- **A:** Reaktionsextrem S = tiefstes Rohtief ab Beginn von k. Erster Gegenimpuls = erste abgeschlossene Kerze mit Schluss > Open. Danach
  Gegenkerzen (Schluss < Open).
- **B:** Der Rücklauf in die Zone ist bereits der Rücksetzer: die unmittelbar vor/bis zum Kontakt geschlossenen, aufeinanderfolgenden
  Gegenkerzen zählen als Gegenkerzen 1…n; S = tiefstes Rohtief dieser Kerzen und von k. Ohne solche Kerzen wartet B wie A auf Gegenkerzen.
- **1, 2 oder 3 Gegenkerzen** (gezählt ab dem Gegenimpuls, nicht zwingend aufeinanderfolgend). **Vierte Gegenkerze** → verfallen.
  **Strukturbruch** (Rohpreis bzw. Rohtief < S) → verfallen. Schluss unter der Zonen-Unterkante vor dem Gegenimpuls (A) → verfallen.
  Höchstens 15 Minuten ab Beginn von k, sonst verfallen; Sessionende/Datenlücke → verfallen.

## 3. Einstieg D

- **Triggerlinie (Annahme V1, ausdrücklich):** höchstes **Rohhoch der gesamten Gegenkerzenfolge**. Das Hoch der letzten Gegenkerze wird
  zusätzlich angezeigt.
- **Bruch:** Rohtrade ≥ Triggerlinie + 1 Tick (Berührung reicht nicht). Minutenpfad: Rohhoch der Kerze ≥ Linie + 1 Tick, Signal am
  Kerzenschluss, Fill frühestens zum nächsten Open.
- **Delta beim Bruch (Formel aus `docs/SMART_POI_RULES.md` §5 E übernommen):** Δ_Bruch = Delta seit Schluss der letzten Gegenkerze bis
  einschließlich des Bruchtrades (echte Ticks; laufend, nicht das spätere Schlussdelta) bzw. Delta der Bruchkerze (Minutenpfad, erst am
  Schluss bekannt). Referenz R = Mittel |Δ| der 10 abgeschlossenen Ausführungskerzen bis einschließlich der letzten Gegenkerze.
  **Erforderlich: Δ_Bruch > 0 und Δ_Bruch ≥ 1,5 × R.** Weniger als 10 Kerzen → nicht auswertbar. Keine Anpassung nach dem Ergebnis.
- **Absorption:** Heavy-Absorption-**Sell**-Marker (Bid ≥ Schwelle unter dem Kerzenkörper) einer **abgeschlossenen** 1m-Kerze (Marker der
  laufenden Kerze zählen nicht – sie können verschwinden), Kerze beginnt frühestens 1 min vor k und ist vor dem Bruch geschlossen, Markerpreis
  zwischen S − 1 Tick und Triggerlinie + 1 Tick. Quelle: Nachbau der FuturesFlow-Regel (privates Modul; 8/8 Marker im geprüften Ausschnitt).
  Ob die Blasen der Screenshots dieselbe Quelle sind, ist nicht belegt → **Annäherung**. Weniger als 100 1m-Kerzen Chartverlauf →
  nicht auswertbar.
- **Delta-Divergenz (nur protokolliert):** tiefstes Gegenkerzen-Tief > S und Σ Delta der Gegenkerzen > Σ Delta der Kerzen vom Kontakt bis
  zum Extrem. Ersetzt weder Absorption noch Momentum.

## 4. Modelle (gleiche Kandidaten, gleicher Bruch)

- **Baseline:** POI + Struktur + Rücksetzer + Preisbruch.
- **Hauptmodell:** Baseline + wirksame Absorption + Δ_Bruch ≥ 1,5 R. Ein Anlauf = höchstens ein Einstieg; kein Nachkauf; max. eine Position.

## 5. Ausführung und Kosten

1 MNQ. Stop = Rücksetzerextrem (tiefstes Rohtief der Gegenkerzen) − 1 Tick; Ziel = Fill + 50 Rohticks. Echte Ticks: Marktorder, Fill beim
nächsten Ereignis (Engine), Stop/Ziel auf Rohtrades, Ausstieg beim nächsten Ereignis. Minutenpfad: Fill am nächsten 1m-Open, Stop/Ziel auf
OHLC, beide in derselben Minute = Stop zuerst. Gebühren aus dem Profil, 1 Tick Slippage je Fill, Stress 2 Ticks. Session-Close wie bisher.

## Ergebnis (nach dem Lauf)

siehe `docs/POI_PULLBACK_V1_RESULTS.md`.
