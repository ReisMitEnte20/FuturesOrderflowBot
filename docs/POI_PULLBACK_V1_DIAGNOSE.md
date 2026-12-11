# POI-Pullback V1 — Handelt PP1 Antons Nasdaq-Pullback? (Diagnose 2026-12-10)

Grundlage:
- Gespeicherter Minutenlauf `pp1-20261210-012411` (448 Sessions, 1m-OHLC + ATAS-Replay-Footprint).
- Tick-Lauf `mtf-20261210-012328-ticks-20261203-pp-basis` (London 03.12.).
- Der tatsächlich ausgeführte Code (`PoiPullbackEngine`, `PoiPullbackMinute`, `PoiPullbackMtfStrategy`).

Es gab keinen neuen Variantenlauf. Kennzahlen und Signale sind unverändert. Neu ist nur der Prüfmodus im vorhandenen Replay.

## 1. Kohorten — was zu welchen Zahlen gehört

| Zahl | Kohorte laut Code |
|---|---|
| 6.919 Preisbrüche → 6.614 simulierte Trades | Nicht simuliert:<br>• 137 Brüche, bei denen das Open der Folgeminute jenseits des Stops lag<br>• 130 Brüche mit Fill nach der Close-Out-Grenze<br>• 38 Brüche ohne lückenlose Folgeminute |
| 2.232 auswertbare Brüche → **2.031** Trades | 201 ohne simulierten Fill (130 Close-Out, 37 Lücke, 34 Open jenseits Stop) |
| 203 Hauptmodell-Signale → **189** Trades | 13 mit Fill nach Close-Out, 1 Lücke |
| 6.614 → **5.454** (Konto, max. 1 Position) | 1.160 durch eine offene Position blockiert |
| 189 → **187** (Konto, max. 1 Position) | 2 durch eine offene Position blockiert |
| **4.687** nicht auswertbar | **alle** wegen fehlender Heavy-Absorption-Historie (< 100 1m-Kerzen):<br>• 4.614 im Abstand < 100 min nach Sessionbeginn<br>• 73 nach einer Datenlücke<br>• 353 zusätzlich mit < 10 Kerzen Deltareferenz |
| „Median Stop 65 Ticks“ | Baseline, **alle** 6.614 Trades — **nicht** das Hauptmodell (Hauptmodell: 88) |
| #33087 „verworfen“ | **in keiner Trade-Kohorte**: Bruch am Schluss 10:58, Fill läge nach der Close-Out-Grenze. Selbst die Baseline handelte ihn nicht. |

Die fehlende Historie ist echt, nicht künstlich:
- Kerzen- und Footprintbestand enthalten nur die Sessionfenster (London 08:00–10:59, NY 14:30–16:59 UTC).
- Davor gibt es keine Minuten, die sich lückenlos übernehmen ließen.

## 2. Die drei Fälle bis zur Entscheidung

### A · #33081 · London 27.01. · Minutenpfad · vom Hauptmodell genommen

| Zeit (UTC, bekannt am Minutenschluss) | im Chart bekannt | Entscheidung des Bots | Quelle |
|---|---|---|---|
| Schluss 10:20 / 10:21 / 10:22 | drei fallende Minuten 25.991,75 → 25.985,75 (Δ +91 / −47 / −23) | noch kein Kandidat; werden beim Kontakt rückwirkend als Gegenkerzen 1–3 übernommen (Situation B, Trend) | 1m-OHLC + Footprint |
| 10:24:00 (Schluss 10:23) | Kontaktminute: Tief 25.982,5 in VWAP+POC 25.983,5–25.985 (beide bekannt seit Schluss 10:22). Heavy Absorption Sell 83 auf 25.983 (Schwelle 74,7) | Kandidat Long B.<br>Triggerlinie **25.991,75** (Hoch der gesamten Folge); letzte Gegenkerze 25.989,25.<br>Strukturextrem 25.982,5 | 1m-Nachbau HA |
| Schluss 10:24–10:26 | Hochs 25.988,75 / 25.991,5 / 25.990,75 | kein Bruch: Linie + 1 Tick = 25.992 | |
| 10:28:00 (Schluss 10:27) | Hoch 25.996,5, Δ der Minute +190 | **Signal:** +190 ≥ Schwelle 99,45 (1,5 × 66,3), Absorption erfüllt | |
| Open 10:28 | Fill 25.992,75 | Stop 25.985,5 = Gegenkerzentief − 1 Tick (29 Ticks). **Die Blase (25.983) liegt unter dem Stop.** | Fillmodell |
| 10:51:00 | Ziel 26.005,25 | +23,22 USD | |

Nur als Hinweis, ohne Variantenlauf: Mit der Linie „Hoch der letzten Gegenkerze“ (25.989,25) wäre der Bruch schon am Schluss 10:25 gekommen. Dort betrug Δ +63 < 99,45; der Fall wäre also verworfen worden.

### B · #33087 · gleicher Tag · verworfen

| Zeit | im Chart bekannt | Entscheidung | Quelle |
|---|---|---|---|
| 10:56:00 (Schluss 10:55) | Doji; HA Sell 72 auf 26.000 im unteren Docht (Schwelle 71,8) | kein Kandidat | 1m-Nachbau HA |
| 10:57:00 (Schluss 10:56) | Fall auf 25.993 in VAH 25.994,5–25.995, Δ −245 | Kandidat Long B. Die Kontaktminute selbst ist Gegenkerze 1; Linie 26.001,75. **Die Absorption von 10:55 zählt (1 min Vorlauf), obwohl sie vor dem Abverkauf lag.** | |
| Schluss 10:57 | Hoch 25.999,75, Δ +17 | kein Bruch | |
| 10:59:00 (Schluss 10:58) | Hoch 26.002,0 = Linie + 1 Tick; Δ der ganzen Minute +63 | Bruch. +63 < **Schwelle 87** (1,5 × Ø\|Δ\| 58 der 10 Minuten bis 10:56) → verworfen | |
| Open 10:59 | – | kein simulierter Trade (Close-Out) | |

**+63 und +87 sind dieselbe Größe:** Kontrakte Delta je 1m-Kerze bzw. 1,5 × deren Mittel. Irreführend war nur die Beschriftung „Delta beim Bruch“. Gemessen wird das Delta der **ganzen** Bruchminute, erst am Schluss bekannt; das ist korrigiert, siehe §4.

Mit der Tick-Formel (Δ seit Schluss der letzten Gegenkerze) wäre der Wert 17 + 63 = +80, ebenfalls < 87.

### C · #159 · London 03.12. · echte Ticks · verworfen

| Zeit / Ereignis | im Chart bekannt | Entscheidung | Quelle |
|---|---|---|---|
| 09:32:00.010 / #504028 | 1m 09:31: Tief 27.375 berührt **HVN 09:00** 27.374–27.387,75 (Profil 09:00–09:30, abgeschlossen, bekannt ab 09:31) | Kandidat Long A | 1m + HVN-Nachbau |
| 09:31:33.846 / #503561 | 4RxV schließt über Open (27.377 → 27.381,5) | Gegenimpuls (beim Kontakt nachgeholt); Reaktionsextrem 27.375,25 | 4RxV (Bot-Bau, Scale 2) |
| 09:32–09:33 | 4RxV 2094–2099 steigen auf 27.407 | – | |
| 09:33:04.299 / #505186 | 4RxV 2100 (4 s) fällt 27.407 → 27.402,5, Δ −29 | Gegenkerze 1; Linie 27.407,75 (Rohhoch); Stop 27.402,25 | |
| 09:33:12.414 / #505336 | Trade 27.407,75 = Berührung; Δ laufend +129 | kein Bruch | Rohtrade |
| 09:33:12.415 / #505337 | Trade 27.408,0 | Bruch.<br>Δ +130 ≥ 56,7 (1,5 × 37,8) erfüllt.<br>**Kein Sell-Marker** in 1m 09:30–09:32; einziger bekannter Marker: Buy 241 auf 27.376 (1m 09:25) → „keine wirksame Absorption“ | 1m-Nachbau HA |
| #505338 → #505512 | nur Baseline: Fill 27.408,25 → Stop, Fill 27.401,75 | −13,78 USD | Engine |

Delta der Bruchkerze (4RxV 2101):

| Zeitpunkt | Delta |
|---|---|
| vor dem Bruch | +129 |
| beim Bruch | +130 |
| am Kerzenschluss (#505912) | +138 |

Die Schwelle war schon bei #505240 (+58) überschritten.

## 3. Vier mögliche Abweichungen

**A · Blase und Datenquelle**
- Im Workspace Trading321 läuft Heavy Absorption auf **allen drei** Charts (1m, 5m, 4RxV); der Zugriff ist „nur visuell“.
- PP1 liest in **beiden** Pfaden nur den **1m**-Nachbau. Der 1m-Nachbau ist geprüft (8/8 sichtbare Marker im Parity-Abgleich).
- Eine Blase auf deinem 4RxV-Chart ist eine andere Berechnung: andere Kerzen, andere 100 Bars, andere Zeilen.
- Zahlen wie 61/129 identifizieren den Marker nicht. Der Delta-Absorptionsindikator im 4RxV (Punkte ab 250) passt nicht zu diesen Werten, ist aber nicht ausgeschlossen.
- Die 100 Bars sind korrekt die letzten 100 1m-Kerzen derselben lückenlosen Folge. Die 4.687 Sperren stammen aus echter fehlender Historie (§1).
- Zwei inhaltliche Befunde unter den 203 Hauptmodell-Signalen:
  - Bei **74** liegt der tragende Marker jenseits des Stops, meist am POI-Tief vor der Reaktion statt im Rücksetzer.
  - Bei **34** stammt er aus der Minute vor dem Kontakt (wie #33087).

**B · Was „Delta flippt“ im Code heißt**
- **Tick:** Gemessen wird Δ seit Schluss der letzten Gegenkerze bis einschließlich Bruchtrade.
  - Der Trade, der eine 4RxV-Kerze schließt, eröffnet die neue Kerze mit seinem Volumen und Delta. Ins Hoch der Gegenkerze geht er nicht ein.
  - Verglichen wird mit der Linie aus bereits geschlossenen Gegenkerzen. Ein Endwert der Kerze wird nicht verwendet.
  - Liegen zwischen Gegenkerze und Bruch mehrere 4RxV-Kerzen, ist der Wert eine Summe, die gegen ein Mittel **je Kerze** verglichen wird. Bei #159 war es eine Kerze; im Tick-Lauf gibt es nur diesen einen Bruch.
- **Minute:** Gemessen wird Δ der ganzen Bruchminute am Schluss. Nicht beantwortbar sind:
  - Startet die Minute nur leicht positiv?
  - Entsteht beim Bruch wirklich Kaufdruck?
  - Welches Delta gilt im Moment des Bruchs?
  - Die Reihenfolge innerhalb der Minute ist im ATAS-Replay generiert. Eine animierte Minute ist kein Beleg.

**C · Stopdistanz (Roh-Ticks)**

| Kohorte | n | Median | Q1–Q3 | > 40 | > 50 | Stop → Linie (Median) | Linie → Fill (Median) |
|---|---|---|---|---|---|---|---|
| Baseline alle | 6.614 | 65 | 37–112 | 71 % | 61 % | 62 | 3 |
| Baseline auswertbar | 2.031 | 49 | 31–81 | 61 % | 48 % | 47 | 2 |
| **Hauptmodell** | **189** | **88** | **51–135** | **82 %** | **75 %** | **70** | **16** |

- Die Bestandteile addieren sich bei allen Trades exakt zur Stopdistanz (0 Abweichungen).
- Kosten je Trade: 2 × 0,39 USD Gebühren = 1,56 Ticks plus 1 Tick Slippage je Fill (Stress 2).
- Beim Hauptmodell liegt der Fill in 64 % mehr als 10 Ticks hinter der Linie: Eine Minute mit starkem Delta läuft weit.
- Der Stop ist also zuerst **breit wegen der Formation**: 1–3 **Minuten**-Gegenkerzen statt 1–3 4RxV-Kerzen. Bei #159 auf 4RxV waren es 24 Ticks.
- Erst danach kommt der späte Minuten-Fill.
- Bei 146 von 203 Signalen liegt das Reaktionsextrem (inkl. Kontaktkerze) jenseits des Stops, im Median 41 Ticks.

**D · Genommen vs. verworfen auf derselben Grundgesamtheit (2.031 Trades)**

| Gruppe | n | Treffer | Ø/Trade | Median Stop |
|---|---|---|---|---|
| genommen | 189 | 53,4 % | −6,30 | 88 |
| nur Delta verfehlt | 373 | 45,6 % | −3,47 | 48 |
| nur Absorption verfehlt | 539 | 53,1 % | −2,53 | 63 |
| beides verfehlt | 930 | 45,8 % | −1,11 | 41 |

Die Filter wählen die breiteren Formationen. Keine einzelne Kennzahl erklärt den Verlust.

Tick-Session London 03.12., 22 Kontakte:

| Grund | Anzahl | erstes Beispiel |
|---|---|---|
| 4. Gegenkerze | 12 | #143, Long B, 08:12:46 |
| Zone durchbrochen | 5 | #142, Short A |
| Strukturbruch | 4 | #141, Short A |
| Preisbruch, Hauptmodell verworfen | 1 | #159 |

## 4. Geändert (nur Anzeige und Prüfmodus; keine Signale, keine neue Lauf-ID)

- **Beschriftung Minutenpfad**
  - Vorher (#33087): „Delta beim Bruch +63, erforderlich +87“.
  - Nachher: „Δ der Bruchminute (ganze Minute, am Schluss) +63 · Schwelle 87 = 1,5 × Ø|Δ| 58 der 10 Minuten bis zur letzten Gegenkerze (gleiche Einheit: Kontrakte je 1m-Kerze)“.
  - Die Journalspalte heißt jetzt „Bruchminute (Schluss)“ und „Δ Bruchminute / Schwelle“.
- **Beschriftung Tick:** „Δ beim Bruch“ → „Δ seit Schluss der letzten Gegenkerze bis einschließlich Bruchtrade (laufend, 4RxV) · Schwelle … je 4RxV-Kerze“.
- **#33087** zeigt jetzt „Kein simulierter Trade: Fill läge nach der Close-Out-Grenze – zählt in keiner Trade-Kohorte“.
- **Ergebnisbericht:** Die Kohorte der 65 Ticks ist korrigiert.
- **Heavy-Absorption-Marker im Replay:** Vorher erschien nur der gewählte Marker. Jetzt erscheinen alle, die der Bot kannte, jeweils ab ihrem Schluss bzw. Ereignis.
  - Minutenpfad: Die Session wird beim Abruf mit identischer Eingabe wiederholt und gegen die gespeicherten Kandidaten geprüft („✓ reproduziert“).
- **Prüfmodus „Meine Entscheidung“** im vorhandenen PP1- und Tick-Replay:
  - „Mein Blick“ und „Bot einblenden“.
  - Long / Short / Auslassen / nicht beurteilbar; Trigger und Stop per Klick in den Chart.
  - „Mit Bot vergleichen“: Abstände in Roh-Ticks zu beiden Linien und beiden Stopankern.
  - Lokal gespeichert (`fob.pp.review.v1|Lauf|Kandidat`).
- Eine vorausgreifende Anzeige wurde in den bestehenden Replays nicht gefunden; der Normalmodus ist unverändert.

## 5. Blinde Sichtprobe (12 Fälle, Regel vor dem Ziehen festgelegt, `lib/ppReview.ts`)

- Auswahl: je 4 Fälle „angenommen“, „nur Delta verworfen“ und „nur Absorption verworfen“, je 2 Long und 2 Short.
- Höchstens ein Fall je Session; #33081 und #33087 sind ausgeschlossen. Die Reihenfolge folgt einem Hash; PnL wird nicht gelesen.
- Keine Kategorie hatte zu wenige Fälle.
- Die Stichprobe prüft die Übereinstimmung mit deinem Chartverständnis, nicht Trefferquote oder Rendite.

## 6. Urteil

**Nachweislich getestet** wurde eine mechanische **1m-Näherung**:
- Kontakt mit bekannten Zonen.
- 1–3 **Minuten**-Gegenkerzen.
- Bruch des äußeren Hochs am Minutenschluss.
- Delta der ganzen Bruchminute ≥ 1,5 × Mittel.
- Irgendein 1m-Heavy-Absorption-Marker zwischen Kontakt − 1 min und Linie.
- Fill am nächsten Open, Stop unter den Gegenkerzen.

Dieses Muster ist nach Kosten negativ; der Befund bleibt.

**Unbeobachtet** sind:
- deine 4RxV-Gegenkerzen (eine Minute enthält viele 4RxV-Kerzen, daher Formation und Stop ≈ 3–4 × größer);
- deine 4RxV-Blase (PP1 liest nur 1m);
- das laufende Delta im Moment des Bruchs (Minute: nicht feststellbar);
- dein tatsächlicher Fill und Stop.

Auf echten Ticks gibt es eine Session mit einem Bruch. Das belegt die Mechanik, ist aber kein Test.

**Nächster Schritt:** Du gehst die 12 Fälle der blinden Sichtprobe durch. Danach entscheidet die Übereinstimmung bei „angenommen“:
- Ist sie niedrig, ist der Minutenpfad kein Stellvertreter für dein Setup. Dann wird PP nur noch auf 4RxV mit weiteren Tick-Mitschnitten geprüft.
- Ist sie hoch, steht der negative Befund auch für dein Setup.
