# Diagnose Demo-Bot B/R0 – 21.12.2026

Nur Diagnose. Strategie und Parameter sind unverändert. Datenquellen:
- Tick-Recorder `D:\FOB-Ticks\MNQH7` (Live-Teildateien vom 21.12.; historischer Tagesbestand 18.12. mit Status „complete“, 2.809.744 Trades, keine Lücken)
- Adapter-Journal `%APPDATA%\FOB\atas-demo\runs\…` (Kerzen mit Footprint, Ereignisse)
- OF-Live-Bridge `artifacts\atas-capture\20261221-055153`

Skripte: Scratchpad `poc18.py` und `oip0835.py`, nur lesend. Zeiten in UTC.

## 1. Datenlücke ≠ Handelsbereitschaft (ATAS-Neustart in NY)

| Zustand | bis | wieder ab | Dauer |
|---|---|---|---|
| Tick-Recorder (Einzeltrades) | 14:54:41.252 | 14:55:19.408 | 38,2 s |
| OF-Live-Bridge (Rohstrom) | 14:54:41.119 | 14:55:19.528 | 38,4 s, danach 0 % nicht-live |
| Strategie geladen (Lauf-Start) | 14:54:41 Lauf `…4ab859` endet | 14:55:19.850 Lauf `…c23477` | 39 s |
| Strategie in ATAS gestartet | 14:54:41 | ~14:55:54 (Sperrgrund „nicht gestartet“ entfällt) | 73 s |
| Abgleich Position/Orders | – | 14:56:20.698 „flach, keine eigenen Orders“ | – |
| Scharf (durch den Nutzer) | 14:54:41 | 14:56:20.699 | 99 s |
| **Tatsächlich orderfähig** (Gate „Orders erlaubt“) | 14:54:41 | **14:56:24.853** | **104 s** |

Wäre in dieser Zeit ein handelbares Signal entstanden? **Nein.**
- Entschieden wird nur am 1m-Schluss. Im Fenster schlossen die Kerzen 14:54 (Schluss 14:55:00) und 14:55 (Schluss 14:56:00).
- **V1:** Die NY-POC-Zone 27629,75–27630,25 lag 378 Punkte unter dem Sessiontief. Ohne Berührung der Zone ist keine Reaktion möglich.
- **OIP-P:**
  - Short-Aktivierung 14:50 (5m-Schluss 28064,5 unter dem Range-Tief 28112). Danach war ein Rücksetzer bis 28112 nötig, spätestens 15:00.
  - Hochs: 14:54 bei 28081,25, 14:55 bei 28078,25, Maximum im ganzen Fenster 14:50–14:59 bei 28104 (14:53).
  - Kein Rücksetzer, also kein Signal. OIP-P NY endete „kein Rücklauf in 10 Kerzen“.
- **Gegenprobe:** Der neue Lauf rechnet die Historie des Tages beim Start mit demselben Kern nach. Er meldete keine `history-signal` für den 21.12., nur zwei vom 18.12. Die Kerzen 14:45–14:53 sind in beiden Läufen identisch (Hoch, Tief, Schluss, Volumen).
- **Wichtig für die Zukunft:** Ein Signal, das in so einer Lücke am Kerzenschluss entsteht, wird nie nachgeholt. Das ist gewollt: Signale aus Historie werden nie gehandelt, und ein Signal älter als 90 s wird gesperrt. Es fehlt dann im Demo-Ergebnis, erscheint aber in der Nachrechnung (Tagesprotokoll, Spalte „Nachrechnung“).

**Gate T (T1)** zählt deshalb nicht mehr „Tag mit Orders erlaubt“, sondern **überwachte Sessionzeit**: Jede Session muss von Beginn bis Close-out zu ≥ 95 % orderfähig gewesen sein. Die Präzisierung steht in `docs/PROP_READINESS_GATES.md`, umgesetzt in `PropGateService.AllowedIntervals/Coverage`.
- 21.12. London: **81 %** orderfähig. Lücken laut Journal: 08:00:00–08:23:50, 08:39:24–08:46:52, 09:01:24–09:01:42 und weitere.
- 21.12. NY: **98 %** orderfähig. Lücken: 14:54:41–14:56:24 (ATAS-Neustart) und 16:29:31–16:30:31 (Fenster des technischen Tests, zählt nicht).
- Damit zählt der 21.12. **nicht** als scharfer Tag.

## 2. NY-POC vom 18.12. – unabhängige Rekonstruktion

| Prüfpunkt | Ergebnis |
|---|---|
| Kontrakt | MNQH7 (Tickdaten, Journal und Bot-Status). Am 18.12. ist das der Front-Monat laut Rollkalender (Roll auf H7 vor dem 18.12.). |
| Zeitfenster | NY 09:30–12:00 America/New_York = **14:30–17:00 UTC** (EST, UTC−5). Erster Trade 14:30:00.0002, letzter 16:59:59.98, größte Lücke 0,7 s. |
| Tickgröße | 0,25. Alle Preisabstände im Fenster sind 0,25. |
| Volumen | **1.284.112** Kontrakte (Buy 646.738 / Sell 637.374) aus 1.180.349 Einzeltrades. **Identisch** mit der Summe der Footprint-Stufen im Journal (1.284.112): Chart-Historie und Tick-Bestand stimmen überein. |
| POC | **27630,00** (2.140 Kontrakte). Die Bot-Zone 27629,75–27630,25 ist POC ± 1 Tick. Bestätigt. |
| Knappheit | Der zweitgrößte Preis 27620,00 hat 2.121 Kontrakte (−0,9 %). Der POC ist also knapp. Auf einem 1-Punkt-Raster läge der dichteste Block bei 27620,00–27620,75. Das ist kein Fehler, aber das Level ist weniger eindeutig, als die schmale Zone wirkt. |
| VAH / VAL (70 %) | VAH ≈ 27866, VAL ≈ 27520–27530 (Einzelpreis- und 2-Stufen-Verfahren). Sehr breite Value Area: Trendtag mit Range 27518,75–28060,00 (541 Punkte). |
| Schluss 18.12. NY (16:59) | 28028,75, also schon 399 Punkte über dem POC |
| Abstand 21.12. | London-Tief 28260 = 629,75 Punkte über der Zone; NY-Tief bis 15:00 bei 28008,25 = 378 Punkte |

**Bewertung:** Kein Daten- oder Kontraktfehler. Der große Abstand ist marktbedingt. Der POC entstand im unteren Teil eines starken Aufwärts-Trendtags; der Markt hat ihn schon am 18.12. weit hinter sich gelassen. V1 ist an solchen Tagen faktisch inaktiv. Das ist eine Eigenschaft der Regel, kein Defekt. Ob ein Abstandsfilter oder ein anderes Level sinnvoll wäre, ist eine Forschungsfrage und keine Änderung an B/R0.

## 3. OIP-P London 21.12., 08:35 – Rekonstruktion aus Ticks

Eröffnungsrange 08:00–08:15 aus Ticks: Hoch 28326,5, Tief **28276,25**. Gleich wie Journal und Engine.

| Zeit | Ereignis (echte Ticks / 1m-Kerzen) |
|---|---|
| 08:19 | erstes Tief unter dem Range-Tief (28273,25); Schluss 28278,75 noch innerhalb |
| 08:22 | erster 1m-Schluss unter dem Range-Tief (28273,5) |
| 08:26–08:28 | Schlüsse 28267,5 / 28263 / 28267,5, Sessiontief London 28260 (08:27) |
| 08:29 | Schluss 28278,5, wieder innerhalb. Damit schließt die 5m-Kerze 08:25–08:29 **innerhalb**: noch keine Aktivierung |
| 08:29:30.149 | erster Trade unter dem Range-Tief im untersuchten Tickausschnitt (28265) |
| 08:30–08:34 | 5m-Kerze; Schluss 08:34:59.024 bei **28276,00**, nur **1 Tick** unter dem Range-Tief, VWAP 28293,5. Damit **Aktivierung Short** (Regel: erste vollständige 5m-Kerze mit Schluss jenseits Range und VWAP) |
| 08:35:00.718 | erster Trade ≥ 28276,25, also Berührung („Rücksetzer“) **0,7 s nach der Aktivierung**. Im selben Moment Trade bei 28276,5: das Level ist verletzt |
| 08:35 Schluss | 28276,50 > 28276,25. Damit gilt „**erste Berührung hält nicht**“, und OIP-P London ist erledigt |
| danach | 08:37/08:38 noch einmal unter der Range, ab 08:39 Rally bis zum Sessionhoch 28342,5 |

- **Ablehnung korrekt?** Ja, nach der eingefrorenen Regel: Aktivierung auf dem 5m-Schluss, Rücksetzer als erste 1m-Kerze mit Berührung, Halten nur bei Schluss jenseits von Kante und VWAP.
- **Intrabar-Reihenfolge:** Kein Einfluss. Alle Entscheidungen hängen an 1m- bzw. 5m-Schlusskursen; der Schluss 28276,50 liegt eindeutig über der Kante. Tick-Daten und Journal-Kerzen stimmen überein.
- **Verwirft die Strategie zu früh?**
  - Formal gilt nur der *erste* Rücksetzer; das ist Teil der Regel.
  - Mechanisch auffällig: Der eigentliche Ausbruch lief 08:19–08:28, die Aktivierung kam erst am Ende, mit 1 Tick Abstand, während der Kurs schon zurücklief (Käufer-Aggression 08:34:57–08:34:59).
  - Bei so knapper Aktivierung ist die „Berührung“ in der nächsten Minute fast sicher, und das Setup verfällt sofort.
  - Hier hat das einen wahrscheinlichen Verlust vermieden: Nach 08:35 kam kein neues Tief mehr unter 28267,5, danach folgte die Rally.
  - **Forschungsfrage, keine Änderung:** Wie oft verfällt OIP-P historisch so, mit einem Aktivierungsabstand von 1–2 Ticks, und wie wären diese Fälle ausgegangen? Das gehört in einen eigenen, vorregistrierten Test und nicht in B/R0.

## 4. Orderausführung: Signalpreis, erwarteter Fill, Simulator-Fill

- **Risiko:** Stop = Signalstop (fest), Ziel = 2 R ab dem **tatsächlichen** Fill (`Br0Core.Target`), Menge 3 MNQ fest. Das reale Risiko ist |Fill − Stop| × 3 × Punktwert und hängt nur vom tatsächlichen Fill ab, nicht vom erwarteten Preis.
- **Wofür der erwartete Preis dient:** nur für die Vorprüfung „Stop liegt auf der Verlustseite“ (`DemoOrderController.OnSignal`). Fehlen Geld- oder Briefkurs (Adapter 1.3.4), wird mit dem Signalpreis (1m-Schluss) geprüft.
- **Kann das das geplante Risiko verfälschen?** Die Vorprüfung wird schwächer, das Risiko selbst nicht:
  - Liegt der Markt beim Senden schon jenseits des Stops (Gap), lässt die Vorprüfung mit dem Signalpreis die Order trotzdem durch.
  - Nach dem Fill greift die zweite Prüfung: Stop nicht auf der Verlustseite → **sofort glattstellen**. Kosten sind dann Slippage und Gebühren eines Mini-Trades, kein offenes Risiko.
  - Füllt der Markt schlechter als der Signalpreis, ist das reale Risiko größer als |Signalpreis − Stop|. Das gilt mit und ohne Briefkurs gleich, und genauso im Modell (Fill zum Open der nächsten Minute + Slippage).
  - Eine Obergrenze für das Risiko je Trade gibt es nicht; die Referenz hat auch keine. Wäre das eine Regeländerung: nur nach Freigabe.
- **Sichtbarkeit (neu, aktiv mit Adapter 1.3.5 und Backend-Neustart):**
  - Adapter: Status `quote` (Geld, Brief, Quelle „Security“ ohne Zeitstempel oder „BBO-Ereignis“ mit Alter in ms).
  - Ereignis `quote` je Live-Signal: Signalpreis, erwarteter Fill und dessen Quelle, oder „Rückfall Signalpreis“.
  - Dashboard „Jetzt“: Kachel „Geld / Brief“ mit Alter. Kurse älter als 30 s oder ein alter Status werden nie als frisch gezeigt.
  - Trades-Tabelle: getrennte Spalten „Signal → erwartet“, „ATAS-Demo-Fill“ und „Modell-Fill“.
