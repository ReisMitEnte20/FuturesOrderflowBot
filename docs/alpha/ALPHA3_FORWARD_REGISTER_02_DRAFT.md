# ALPHA3 – Vorwärtsregister 02 (ENTWURF, NICHT AKTIV)

**Status: Entwurf vom 15.12.2026. Nicht eingefroren, nicht aktiviert.** Das gültige Register bleibt `ALPHA3_FORWARD_REGISTER.md`.
Seine Dateien, Ergebnisse und sein Freeze bleiben unverändert. Dieser Entwurf wird nur wirksam, wenn der Nutzer ihn ausdrücklich freigibt.
Er bekommt dann einen eigenen Freeze **vor** seiner ersten Session. Vorher und nachher werden nie zusammengerechnet.

Anlass: Die Prüfung vom 15.12.2026 (`ALPHA3_FORWARD_CHECK.md`) fand Mängel im eingefrorenen Shadow-Pfad. Bis dahin gab es 0 Vorwärtstage.
Kein Ergebnis konnte also die folgenden Festlegungen beeinflussen.

## 1. Unverändert gegenüber Register 01

- Kandidaten P0 (Referenz) und P1 (nur Short, nur virtuell)
- alle Handels-, Kosten-, Konto- und Auszahlungsparameter
- Mindestumfang: 20 Kontotage und 10 P1-Trades; Entscheidung nach 120 Kontotagen
- Abbruch bei MLL-Bruch
- Regel für fehlende Sessions: kein Nulltag, Lücke beendet das Register
- kein automatischer Wechsel

## 2. Kernfixes (eigener Commit, mit Tests, erst mit Freeze dieses Registers aktiv)

| Nr. | Mangel in Register 01 | Fix |
|---|---|---|
| F1 | „Quelle nur lesend“ ist konstant `true` | Hash von Ledger und Dateiliste vor und nach jeder Auswertung; Prüfung „Quelle vorhanden“. Fehlende Quelle → Status „Quelle fehlt“, nie „läuft“. |
| F2 | P1 ⊆ P0 ist trivial | Zwei Prüfungen: P1 hat 0 genommene Longs, und die P1-Rohkandidaten gleichen den P0-Rohkandidaten (Art, Tag, Session, Richtung, Referenzpreis, Stop). Ohne Daten gilt „keine Daten“, nicht ok. Dass P0 jeden P1-Trade nimmt, wird **nicht** verlangt. |
| F3 | IOException beim Journal wird verschluckt | Anhängen mit gemeldetem Fehler (`ShadowDiag.AppendJournal`). Ein Schreibfehler setzt den Status „Journalfehler“. Das Journal wird nur angehängt; das prüft ein Präfix-Hash am Kontrollpunkt. |
| F4 | GET schreibt ins Journal | Lesen schreibt nicht. Das Journal schreibt nur ein ausdrücklicher Auswerteschritt nach dem Einlesen. |
| F5 | NY-Vortagsprofil ohne Kontraktprüfung | Das Profil zählt nur, wenn sein Monatskontrakt dem Frontmonat des Handelstags laut `cme-equity-rolls.json` gleicht. Über den Roll wird nichts übertragen, sonst gilt „Profil fehlt“. Ist der Kontrakt einer Session nicht belegt, ist die Session „nicht verifizierbar“ und zählt nicht als vollständig. |
| F6 | Signal-IDs hängen von der Importreihenfolge ab | ID = Tag + Session + Art + Signalzeit; stabil, auch wenn eine Session spät eingelesen wird |
| F7 | Shadow-Quelle hängt an einer flüchtigen Umgebungsvariablen | Quellpfad in der Shadow-Konfiguration, die zum Register-Hash gehört. Abweichung → „Quelle fehlt“. |

## 3. Entscheidungs-Bootstrap (Festlegung)

Register 01 nennt „einseitig, Day-Block, B = 10 000, Seed 13122026“, legt aber weder Blocklänge noch Nullhypothese fest. Dieser Entwurf legt fest:

- Daten: tägliche Differenz d_t = Netto(P1) − Netto(P0) je Kontotag. Basis: 3 MNQ, 1 Tick, nach Kosten, gepaart.
- Verfahren: stationärer Bootstrap nach Politis/Romano, zirkulär, **mittlere Blocklänge 5 Kontotage**. Das ist dieselbe Wahl wie in der Forschungshistorie (`alpha3_stats.py`).
- B = 10 000, Seed 13122026, NumPy `default_rng`.
- Statistik: Mittelwert m̄ von d_t. Bootstrap-Mittel b̄ aus zentrierten Daten (d_t − m̄).
- **P1 ersetzt P0 nur, wenn alles zutrifft:**
  - H0: E[d] ≤ 0 wird verworfen; p₊ = Anteil b̄ ≥ m̄, mit p₊ < 0,05.
  - P1 hat kein Konto verloren.
  - Kein Tag trägt mehr als 20 % der Summe von d_t.
  - Selbst dann gilt das nur als Freigabe für einen neuen, getrennten Demo-Test.
- **P1 wird verworfen:** H0: E[d] ≥ 0 wird verworfen (p₋ = Anteil b̄ ≤ m̄, p₋ < 0,05) oder das virtuelle P1-Konto geht verloren.
- Sonst: unklar.
- Zwischenstände nach 20 und 60 Kontotagen bleiben beschreibend und führen zu keinem Test-Entscheid.

## 4. Freeze-Vorgehen (bei Freigabe)

1. Kernfix-Commit mit Tests, Build und Test grün.
2. Dieses Dokument umbenennen zu `ALPHA3_FORWARD_REGISTER_02.md`, Objekt-IDs und Config-Hash eintragen, Freeze-Zeitpunkt vor der nächsten Session.
3. Neues Journal `alpha3-shadow-02/journal.ndjson`. Das Journal von Register 01 bleibt unverändert.
4. Kontostart wie in Register 01, frühestens am ersten Tag nach dem neuen Freeze mit vollständigem London, New York und kontraktgleichem NY-Profil.
