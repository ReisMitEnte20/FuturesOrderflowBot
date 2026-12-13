# ALPHA3 – Vorwärtsregister (unveränderlich)

**Eingefroren: 13.12.2026, Freeze-Zeitpunkt `2026-12-13T16:00:00Z`** – vor der ersten neuen Session (London, Montag 14.12.2026, 08:00 UTC).
Diese Datei wird nach dem ersten Commit **nicht mehr geändert**. Korrekturen oder neue Kandidaten erhalten ein neues Register mit eigenem
Freeze. Daten vor dem Freeze zählen nie als Vorwärtsdaten, auch nicht nachträglich.

> Ein guter Tag ist keine Bestätigung. Ein schlechter Tag ist keine Widerlegung.

## 1. Was beobachtet wird

| Kennung | Strategie | Regeln | Rolle |
|---|---|---|---|
| **P0** | B/R0 unverändert | wie installierte Demo (V1 s1-ny-poc + Opening-Pullback OIP-P ohne Delta, Pullback nur, solange heute noch kein V1-Trade lief), Referenzlauf `e60-20261211-011303` | Demo-Strategie; im Shadow identisch nachgerechnet |
| **P1** | B/R0 nur Short | dieselben Signale wie P0; **Long-Signale werden vor Positions- und Tagessteuerung verworfen**; sonst identisch | **nur virtueller Shadow** |
| – | kein dritter Kandidat | Alle fünf neuen Mechanismen (K1–K5) und alle ML-Modelle sind verworfen (`ALPHA3_RESEARCH.md`). Das Register lässt den Platz bewusst leer. | – |

**P1 handelt ausschließlich virtuell.** Keine Orderberechtigung (`orderPermission: false`, die Engine bricht sonst ab), keine Verbindung zu
Echtgeld- oder Prop-Konten, keine Änderung der installierten ATAS-Demo-Strategie, keine Last auf dem Order-Controller. Der Shadow liest nur die
abgeschlossenen Vorwärtssessions des B/R0-Registers (`forward/b-r0/ledger.json` + `sessions/*.json.gz`). Er hat keinen eigenen
Recorder-Zugriff und kein eigenes Einlesen.

## 2. Festgeschriebene Parameter

| Parameter | Wert |
|---|---|
| Instrument | MNQ, Tickgröße 0,25, Punktwert 2 USD |
| Größe | 3 MNQ fest (R0), höchstens 30 Kontrakte laut Profil |
| Einstieg / Ausstieg | Market auf das Open der nächsten 1m-Kerze; struktureller Stop; Ziel 2R; Close-Out vor Sessionende |
| Sessions | London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York (Sessionplan des Repos) |
| Gebühr | 0,50 USD je Seite und Kontrakt (`lucid-eval30`, Quelle `lucidflex-21d.json`) |
| Slippage | primär 1 Tick je Fill; Stress 2 Ticks; Journal zusätzlich 0 und 3 Ticks |
| Konto | LucidFlex 50K (`config/propfirms/lucidflex-50k.json`): Ziel 3000, MLL 2000 EOD-trailing, Lock 50 100, DLL 1200 als Modellannahme (für Flex nicht veröffentlicht), Consistency 40 % |
| Risiko | Tagessteuerung wie Eval30 (`LtDayControl`), offene Verluste OpenSure |
| Auszahlung | Antrag laut Engine, Eingang Antrag + 2 Werktage, 90 % Split |
| Kontostart | erster Tag nach dem Freeze, an dem London **und** New York vollständig sind und das NY-Vortagsprofil vorliegt (für P0 und P1 derselbe Tag) |

## 3. Versionen und Prüfsummen

Code-Version: der Commit, der diese Datei einführt (`git log --diff-filter=A -- docs/alpha/ALPHA3_FORWARD_REGISTER.md`) (Branch `research/alpha2-pair`, nach `0867e434`).
Git-Objekt-IDs (zeilenendenunabhängig, `git hash-object`):

| Datei | Objekt-ID |
|---|---|
| `config/propfirms/alpha3-shadow.json` | `c94e70f4f0440770d0d86d4fbc4a98903aadafb4` |
| `src/TradingBot.DevDashboard/Services/Research/OrderflowV2Service.Shadow.cs` | `d43f8e4876ae2c974d3fade785ab11ba770fb5b4` |
| `src/TradingBot.DevDashboard/Services/Research/OrderflowV2Service.Forward.cs` (B/R0, unverändert) | `7cab2192bc9ad9cc8d39d4ebf900692183faf633` |
| `config/propfirms/lucid-forward.json` (B/R0-Register, unverändert) | `8574687ab0399ae8cefa86da0ef68568d12817a9` |
| `config/propfirms/lucidflex-50k.json` | `48b087739785f25d4f82f3baccab8fd23c916b3c` |
| `src/TradingBot.Backtesting/PropFirm/LucidTraderEngine.cs` | `f264a35bb36679e1f29567561d2f4010da0490af` |

Config-Hash, den die API ausgibt (SHA256 der Shadow-Konfiguration mit LF-Zeilenenden):
`bff530614c0252503a9da6da871e57aafcbda45a1969a4cb36f75e435c3b55ea`. Ein Test prüft ihn (`ShadowTests.ConfigHash_IgnoresLineEndings_AndMatchesRegister`).
Die Referenzartefakte des B/R0-Registers sind unverändert (SHA256 von `e60-20261211-011303/summary.json` und `cands.1.json` geprüft am 13.12.2026).

## 4. Kennzahlen

**Primär** (vorab festgelegt):
1. tägliche Differenz der Nettoergebnisse **P1 − P0** je Kontotag (3 MNQ, 1 Tick, nach Kosten), gepaart über dieselben Tage;
2. Kontostatus beider virtueller Konten (Evaluation läuft / bestanden / verloren).

**Sekundär:**
- Netto gesamt und je Session;
- maximaler Drawdown und Restpuffer;
- Zahl der Trades, Trefferquote, MAE/MFE in R;
- entgangene Long-Trades von P1;
- Netto bei 0/2/3 Ticks;
- Abweichung echter Demo-Fills von den virtuellen P0-Fills (aus dem getrennten Demo-Journal, nur Ausführungskontrolle).

## 5. Mindestumfang und Termine

- Ohne **20 Kontotage und 10 P1-Trades** wird nichts bewertet, nur angezeigt.
- Zwischenstände (nur beschreibend, keine Entscheidung): nach 20 und 60 Kontotagen.
- **Entscheidungstermin: nach 120 Kontotagen** (bei etwa 21 Handelstagen je Monat frühestens Anfang Juni 2027).
- Warum so lange: Historisch schwankt die Tagesdifferenz P1 − P0 stark (95 %-Intervall des Mittels über 231 Tage: −8,7 bis +9,7 USD je MNQ).
  Ein realistischer Vorteil ist selbst in 120 Tagen nur zu erkennen, wenn er groß ist. Das Register sagt das vorab.

Entscheidungsregeln am Termin (einseitiger Day-Block-Bootstrap, B = 10 000, Seed 13122026):
- **P1 ersetzt P0 nur**, wenn der Mittelwert P1 − P0 > 0 mit p < 0,05 **und** P1 kein Konto verloren hat **und** der Vorteil nicht von einem
  einzelnen Tag getragen wird (kein Tag > 20 % der Differenz). Selbst dann gilt das nur als Freigabe für einen neuen, getrennten Demo-Test – nicht für echtes Geld.
- **P1 wird verworfen**, wenn P1 − P0 < 0 mit p < 0,05 oder das virtuelle P1-Konto verloren geht.
- Sonst: **unklar**, Shadow läuft weiter. Ein neues Register entscheidet über eine Verlängerung.

## 6. Abbruchkriterien

- Virtuelles Konto P0 oder P1 verliert (MLL-Bruch) → dieser Pfad ist für dieses Register beendet und wird als Ergebnis berichtet. Kein Neustart.
- Kontrollen der API schlagen fehl: Shadow-Pfad ≠ Referenzpfad, Orderberechtigung ≠ false oder P1 ⊄ P0 → Auswertung ungültig, bis die Ursache behoben ist.
  Behobene Fehler werden dokumentiert, die Daten werden nicht neu „passend“ gerechnet.
- Codeänderung an einer der Dateien in Abschnitt 3 → neues Register erforderlich.

## 7. Fehlende Sessions

- Wie im B/R0-Register: Eine fehlende oder unvollständige Session ist **kein Nulltag**. Das Konto ist ab diesem Tag „unvollständig“ und wird nicht weitergeführt.
- Börse geschlossen (gepflegte Liste in `lucid-forward.json`) zählt nicht als fehlend.
- Noch laufende Sessions sind offen.
- Ein Neustart nach einer Lücke braucht ein neues Register mit neuem Freeze. Vorher und nachher werden nie zusammengerechnet.

## 8. Trennung

- Historische Forschung (Jan.–Nov. 2026), Vorwärts-Shadow und echte Demo-Fills werden getrennt gespeichert und angezeigt.
- Das Shadow-Journal (`artifacts/strategy-research/forward/alpha3-shadow/journal.ndjson`) wird nur fortgeschrieben, nie überschrieben.
