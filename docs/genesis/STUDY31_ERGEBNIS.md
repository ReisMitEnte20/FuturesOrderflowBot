# Studie 31 – Ergebnis: Kontext-Score aus dem Atlas → keine Regel (K = 0)

Protokoll `STUDY31_PROTOKOLL.md` (STUDY31-v1, eingefroren 25.12.2026 23:16 UTC, Commit `26b74546`). Das Protokoll wurde eingefroren, bevor Studie 30 fertig war.

## Ergebnis

Die mechanische Ableitung aus dem fertigen Studie-30-Bericht ergibt **K = 0**. Kein Kontextmerkmal erfüllt alle Bedingungen:

1. gleiche Richtung in beiden DEV-Hälften und bei beiden Ausstiegen
2. dieselbe oberste und unterste Klasse überall
3. min(Vorzeichen × t) ≥ 1,0 über DEV-A/DEV-B × T60/R2

Das beste Merkmal war „NQ und ES uneinig am Extrem“ (`smt30_al`) mit 0,86.

Damit gilt Punkt „K = 0“ des Protokolls: **keine Regel und kein Lauf.** Das Ergebnis lautet: *Kein Kontextmerkmal trägt in beiden Hälften.*

| Prüfgröße | Wert |
|---|---|
| Spezifikation | `A:/FOB-Data/_state/research/study31/spec.json` (lokal) |
| SHA-256 des Studie-30-Berichts | `364cabd219ce6d18d2fc0b0120edb13b93a8011485b1125a1e27d0cbdcfcda09` |
| Gleichheitsprüfung (`check`, 8 DEV-Tage gegen S30-Zeilen) | ok, vor der Ableitung |
| Lauf auf Y2019/Y2020 | **nicht ausgeführt** (K = 0) |
| Registereinträge | keine, weil nichts getestet wurde. Das Register steht unverändert bei 130 Läufen. |

## Einordnung

- Der Zufallsvergleich in `STUDY30_ERGEBNIS_DEV.md`, Abschnitt 6, zeigt: In 26 % der Zufallswelten hätte schon ein einziges Merkmal das Kriterium erfüllt. Auch ein K ≥ 1 wäre also nur ein schwacher Hinweis gewesen. Darum war der Test auf 2019/2020 vorgesehen.
- Die Blöcke Y2019 und Y2020 wurden nicht erneut benutzt. Sie bleiben für eine spätere, vorab festgelegte Hypothese verfügbar. Zu bedenken: Die Studien 28 und 29 haben sie schon einmal genutzt.
- VAL, FINAL, CMP und FWD sind unberührt.

## Was daraus folgt

- Aus diesem Atlas gibt es keinen Kandidaten und keinen Antrag auf VAL.
- Die nächste sinnvolle Prüfung braucht mehr Ereignisse und genau eine vorab festgelegte Hypothese. Siehe Nachtbericht, Abschnitt „Wie weiter“.
