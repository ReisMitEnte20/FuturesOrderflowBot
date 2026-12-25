using System.Globalization;
using System.Text.Json;
using TradingBot.TickStore;

namespace TradingBot.DevDashboard.Services.Demo;

/// <summary>Ein Punkt der Demo-Kontrollzentrale. State: ok | warn | bad | info. Hint = konkrete deutsche Handlungsanweisung (leer bei ok).</summary>
public sealed record DemoCheck(string Key, string Label, string State, string Value, string? Hint);

public sealed record DemoControl(string Overall, string Headline, string NoEntryReason, IReadOnlyList<DemoCheck> Checks, string UpdatedUtc,
    string TicksRoot, string TicksRootSource);

/// <summary>
/// NUR LESEND: fasst Adapter-Status (status.json), Tick-Recorder (recorder-status.json), Speicher und Journal zu einer Checkliste zusammen.
/// Keine Orders, keine Steuerung – Scharfschalten und alle Order-Aktionen bleiben ausschließlich in ATAS.
/// </summary>
public sealed class DemoControlService
{
    private readonly DemoJournalService _journal;
    private readonly TickDbService _ticks;
    public DemoControlService(DemoJournalService journal, TickDbService ticks) { _journal = journal; _ticks = ticks; }

    public DemoControl Get(DateTimeOffset now)
    {
        var view = _journal.Now(now);
        var raw = _journal.RawStatus(now);
        var tdb = _ticks.Get(now);
        var trades = _journal.Trades(false);
        var rolls = RollCalendar.TryLoad(RollsPath(_journal.RepoRoot), out _);
        return Build(view, raw?.Status, tdb, trades, now, TimeZoneInfo.Local, rolls);
    }

    /// <summary>Derselbe CME-Rollkalender wie Adapter, Recorder und Startskript.</summary>
    public static string RollsPath(string repoRoot) => Path.Combine(repoRoot, "config", "calendars", "cme-equity-rolls.json");

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static DemoControl Build(DemoNow v, JsonElement? st, TickDbService.TickDbView tdb, IReadOnlyList<DemoTradeRow> trades, DateTimeOffset now, TimeZoneInfo local,
        RollCalendar? rolls = null)
    {
        var tradingDay = new CmeCalendar().TradingDay(now.UtcDateTime);
        string? calFront = rolls?.Front(v.Chart?.ExpectedInstrument ?? "MNQ", tradingDay)?.Code;
        var c = new List<DemoCheck>();
        bool rep = v.AdapterReporting && st is not null;
        JsonElement S = st ?? default;
        const string addStrategy = "In ATAS einen MNQ-Chart öffnen (1 Minute, Scale 1) → Strategien → „FOB · NY-POC + Eröffnungs-Pullback · DEMO“ hinzufügen und starten.";

        // 1 ATAS verbunden
        bool connected = rep && Bool(S, "feed", "connected") == true;
        c.Add(!rep
            ? new("atas", "ATAS verbunden", "bad", v.StatusAgeText is null ? "kein Status vom Adapter" : $"letzter Status {v.StatusAgeText}",
                v.Install.Installed ? "ATAS starten (START-TRADING-DEMO.cmd startet es). " + addStrategy : "Adapter installieren: research\\atas-demo-strategy\\install.ps1 (ATAS vorher schließen).")
            : connected ? new("atas", "ATAS verbunden", "ok", "Adapter meldet, Datenverbindung steht", null)
            : new("atas", "ATAS verbunden", "bad", "Adapter meldet, aber ATAS hat keine Datenverbindung", "In ATAS oben links „Verbindungen“ öffnen und den Datenfeed verbinden (grüner Punkt)."));

        // 2 Echtzeitdaten
        c.Add(v.Feed switch
        {
            "lebt" => new("realtime", "Echtzeitdaten", "ok", v.FeedText, null),
            "ruhig" => new("realtime", "Echtzeitdaten", "warn", v.FeedText, "Kurz abwarten. Bleibt es ruhig: Markt geschlossen (Fr 23:00 – So 24:00 deutscher Zeit, täglich 23:00–00:00) oder Feed stockt – in ATAS neu verbinden."),
            _ => new("realtime", "Echtzeitdaten", "bad", v.FeedText, CmeCalendarClosed(now) ? "Markt ist gerade geschlossen (CME). Ab Sonntag 24:00 / Montag 00:00 deutscher Zeit kommen wieder Trades." : "Datenfeed in ATAS verbinden; MNQ-Chart muss live laufen (keine Wiedergabe/Replay)."),
        });

        // 3 Simulator eindeutig erkannt
        if (!rep) c.Add(new("sim", "Simulator eindeutig erkannt", "bad", "unbekannt (Adapter meldet nicht)", "Erst ATAS + Strategie starten."));
        else
        {
            bool ok = Bool(S, "account", "ok") == true;
            var bl = Arr(S, "account", "blockers");
            string kind = Str(S, "account", "kind") ?? Str(S, "accountKind") ?? "unbekannt";
            bool approvedSet = Bool(S, "account", "approvedSet") == true;
            // Herkunft ehrlich nennen: ATAS Sim meldet keine Kontoart – der Adapter leitet sie aus dem Besitzer-Connector ab (account.kindSource).
            string? src = Str(S, "account", "kindSource");
            string basis = src is null ? $"ATAS meldet Kontoart „{kind}“" : $"Kontoart „{kind}“ – {src}";
            c.Add(ok ? new("sim", "Simulator eindeutig erkannt", "ok", $"{basis}; kein Echtgeld, keine Wiedergabe; Portfolio freigegeben", null)
                : new("sim", "Simulator eindeutig erkannt", "bad", bl.FirstOrDefault() ?? $"Kontoart „{kind}“ – nicht freigegeben",
                    !approvedSet ? "In den Strategie-Einstellungen ein ATAS-Simulator-Portfolio wählen und dessen exakte Kennung unter „Freigegebenes Sim-Portfolio“ eintragen. Keine Prop-/Echtgeldkonten."
                    : "Portfolio der Strategie auf das ATAS-Simulator-Portfolio stellen, das unter „Freigegebenes Sim-Portfolio“ steht. Prop- oder Echtgeldkonten werden immer gesperrt."));
        }

        // 4 Strategie geladen (inkl. Versionsabgleich Installation ↔ laufender Adapter)
        string? runVer = rep ? Str(S, "adapterVersion") : null;
        if (!rep) c.Add(new("loaded", "Strategie geladen", "bad", v.Install.Installed ? $"installiert ({v.Install.Version}), aber nicht auf einem Chart aktiv" : "nicht installiert", addStrategy));
        else if (v.Install.Version is { } iv && runVer is not null && iv != runVer)
            c.Add(new("loaded", "Strategie geladen", "warn", $"läuft {runVer}, installiert ist {iv}", "ATAS neu starten, damit die installierte Version geladen wird (vorher prüfen, dass keine Position offen ist)."));
        else c.Add(new("loaded", "Strategie geladen", "ok", $"{v.Strategy} · Adapter {runVer} · B/R0 {v.StrategyVersion}", null));

        // 5 scharf oder gestoppt
        string atasState = rep ? Str(S, "atasStrategyState") ?? "?" : "?";
        if (!rep) c.Add(new("armed", "Strategie scharf / gestoppt", "info", "unbekannt", null));
        else if (atasState != "Started") c.Add(new("armed", "Strategie scharf / gestoppt", "warn", $"in ATAS nicht gestartet ({atasState}) – rechnet nicht live", "Im Strategie-Fenster von ATAS den Start-Schalter der Strategie einschalten. Scharf ist sie dann noch NICHT."));
        else if (v.Armed == true) c.Add(new("armed", "Strategie scharf / gestoppt", v.OrdersAllowed == true ? "ok" : "warn",
            v.OrdersAllowed == true ? "SCHARF – sendet B/R0-Orders nur an den ATAS-Simulator" : "scharf geschaltet, aber Orders gesperrt (siehe Grund unten)",
            v.OrdersAllowed == true ? null : "Gesperrte Punkte dieser Liste beheben."));
        else c.Add(new("armed", "Strategie scharf / gestoppt", "info", "gestartet, NICHT scharf – rechnet mit, sendet keine Orders",
            "Nur wenn du handeln willst: in ATAS Aktion „Neue Einstiege erlauben (scharf schalten)“ anhaken. Das passiert nie automatisch."));

        // 6 MNQ-Kontrakt, 7 Scale + Tickgröße
        var ch = v.Chart;
        if (ch is null) { c.Add(new("contract", "MNQ-Kontrakt", "bad", calFront is null ? "unbekannt" : $"erwartet {calFront} (CME-Rollkalender)", rep ? "Chart-Status fehlt – Strategie neu hinzufügen." : addStrategy + (calFront is null ? "" : $" Instrument: {calFront}."))); c.Add(new("scale", "Scale und Tickgröße", "bad", "unbekannt", "Chart: 1 Minute, Scale 1 (MNQ-Tick 0,25).")); }
        else
        {
            string inst = ch.Contract ?? v.Contract ?? ch.Instrument ?? "?";
            string exp = ch.ExpectedContract ?? calFront ?? ch.ExpectedInstrument ?? "MNQ";
            var cblock = ch.Blockers.FirstOrDefault(b => b.Contains("Monatskontrakt") || b.Contains("Front-Kontrakt") || b.Contains("Kontrakt gewechselt") || b.Contains("Quartalskontrakt") || b.Contains("Order-Kontrakt"));
            bool wrongRoot = ch.ExpectedInstrument is { } ei && !(v.Contract ?? ch.Instrument ?? "").StartsWith(ei, StringComparison.OrdinalIgnoreCase);
            if (calFront is not null && ch.ExpectedContract is not null && ch.ExpectedContract != calFront)
                c.Add(new("contract", "MNQ-Kontrakt", "bad", $"Adapter erwartet {ch.ExpectedContract}, CME-Rollkalender im Repo sagt {calFront}",
                    "Adapter mit dem aktuellen Rollkalender neu bauen und installieren (ATAS vorher schließen): research\\atas-demo-strategy\\build.ps1, dann install.ps1."));
            else if (rolls is null)
                c.Add(new("contract", "MNQ-Kontrakt", "bad", "CME-Rollkalender im Repo fehlt oder ist ungültig", "config/calendars/cme-equity-rolls.json wiederherstellen (git)."));
            else c.Add(cblock is null && !wrongRoot && ch.Contract is not null
                ? new("contract", "MNQ-Kontrakt", "ok", $"{inst} = Front-Kontrakt" + (ch.EngineContract is { } ec && ec != inst ? $" (Engine {ec})" : ""), null)
                : new("contract", "MNQ-Kontrakt", "bad", cblock ?? $"{v.Contract ?? ch.Instrument ?? "?"} (erwartet {exp})",
                    $"Im Chart das Instrument {exp} (Monatskontrakt, nicht den Endloskontrakt „MNQ“) wählen; Strategie und Recorder bleiben auf dem Chart und rechnen neu."));
            string sc = $"Scale {ch.Scale?.ToString("0.##", De) ?? "?"} · Tick {ch.PhysicalTick?.ToString("0.00", De) ?? "?"} (erwartet {ch.ExpectedTick?.ToString("0.00", De)}) · {ch.ChartType} {ch.TimeFrame}";
            var other = ch.Blockers.Where(b => !b.Contains("Instrument", StringComparison.OrdinalIgnoreCase) && !b.Contains("ontrakt", StringComparison.Ordinal)).ToList();
            c.Add(ch.Ok || other.Count == 0 && ch.Scale == 1 ? new("scale", "Scale und Tickgröße", "ok", sc, null)
                : new("scale", "Scale und Tickgröße", "bad", sc, (other.FirstOrDefault() ?? ch.Blockers.FirstOrDefault() ?? "Chart passt nicht") + " → Chart: Zeitrahmen 1 Minute, Scale 1."));
        }

        // 8 NY-Vortagsprofil, 9 aktuelle Session, 10 nächste Session
        if (rep && S.TryGetProperty("session", out var se) && se.ValueKind == JsonValueKind.Object)
        {
            var pr = se.TryGetProperty("profile", out var p0) ? p0 : default;
            bool? pok = pr.ValueKind == JsonValueKind.Object ? Bool(pr, "ok") : null;
            string? pday = pr.ValueKind == JsonValueKind.Object ? Str(pr, "day") : null, pfor = pr.ValueKind == JsonValueKind.Object ? Str(pr, "forSession") : null;
            decimal? lo = pr.ValueKind == JsonValueKind.Object ? Dec(pr, "lower") : null, hi = pr.ValueKind == JsonValueKind.Object ? Dec(pr, "upper") : null;
            string? pcon = pr.ValueKind == JsonValueKind.Object ? Str(pr, "contract") : null;
            // Nur ein Profil aus GENAU dem gehandelten Monatskontrakt zählt; sonst (oder Kontrakt unbekannt) rot – kein POC wird übertragen.
            if (pok == true && (pcon is null || v.Chart?.Contract is not { } tc || !string.Equals(pcon, tc, StringComparison.OrdinalIgnoreCase))) pok = false;
            c.Add(pok switch
            {
                true => new("profile", "NY-Vortagsprofil", "ok", $"NY-Session {DayDe(pday)} aus {pcon} · POC {lo?.ToString("0.00", De)}–{hi?.ToString("0.00", De)} (für {pfor})", null),
                false => new("profile", "NY-Vortagsprofil", "bad", (pr.ValueKind == JsonValueKind.Object ? Str(pr, "missing") : null) ?? (lo is not null ? $"Profil-Kontrakt {pcon ?? "unbekannt"} ≠ gehandelter Kontrakt {v.Chart?.Contract ?? "unbekannt"} – nicht verwendet" : $"NY-Session {DayDe(pday)} fehlt"),
                    "Im Chart mehr Historie laden (Chart-Einstellungen → Tage laden: mindestens 5), dann die Strategie neu berechnen lassen. V1 handelt ohne Vortagsprofil nicht."),
                _ => new("profile", "NY-Vortagsprofil", "info", "keine Session geplant", null),
            });
            string? cur = Str(se, "current"), nxt = Str(se, "next");
            c.Add(cur is null ? new("session", "Aktuelle Session", "info", "Pause (keine Session aktiv)", null)
                : new("session", "Aktuelle Session", "ok", $"{cur} · Close-out {Local(Str(se, "closeOutUtc"), local)} · Ende {Local(Str(se, "currentEndUtc"), local)}" + (Str(se, "phase") == "CloseOut" ? " · Close-out läuft (keine neuen Einstiege)" : ""), null));
            c.Add(nxt is null ? new("next", "Nächste Session", "warn", "keine geplant", "Sessionplan prüfen: config/sessions (FOB-Demo-lib\\config\\sessions.json).")
                : new("next", "Nächste Session", "info", $"{nxt} ab {Local(Str(se, "nextStartUtc"), local)}", null));
        }
        else
        {
            string h = rep ? "Kern nicht bereit (Konfiguration/Chart) – erste Sperre in der Liste beheben." : "Erst ATAS + Strategie starten.";
            c.Add(new("profile", "NY-Vortagsprofil", "bad", "unbekannt", h));
            c.Add(new("session", "Aktuelle Session", "info", "unbekannt", null));
            c.Add(new("next", "Nächste Session", "info", "unbekannt", null));
        }

        // 11 Tick-Recorder aktiv
        var rec = tdb.Recorder;
        double recAge = tdb.RecorderAgeSeconds ?? double.MaxValue;
        const string addRecorder = "In ATAS auf dem MNQ-Chart den Indikator „FOB Tick-Recorder (nur lesend)“ hinzufügen; Feld „Speicherordner“ leer lassen.";
        if (tdb.RootMismatch) c.Add(new("recorder", "Tick-Recorder aktiv", "bad", $"Recorder schreibt nach {tdb.RecorderRoot}, Dashboard liest {tdb.Overview.Root}", "In den Recorder-Einstellungen das Feld „Speicherordner“ leeren (dann gilt der gemeinsame Ordner) oder START-TRADING-DEMO.cmd erneut ausführen."));
        else if (rec is null) c.Add(new("recorder", "Tick-Recorder aktiv", "bad", "kein Recorder-Status im Tick-Ordner", addRecorder));
        else if (recAge > 30) c.Add(new("recorder", "Tick-Recorder aktiv", "bad", $"letzter Status vor {Age(recAge)}", "ATAS läuft nicht oder der Recorder wurde entfernt. " + addRecorder));
        else if (Bool(rec.Value, "secondInstance") == true) c.Add(new("recorder", "Tick-Recorder aktiv", "warn", "zweite Instanz – schreibt nicht", "Nur EINEN Tick-Recorder je Instrument verwenden; den zweiten entfernen."));
        else
        {
            string mode = Str(rec.Value, "mode") ?? "?";
            string recInst = Str(rec.Value, "instrument") ?? "?";
            string? traded = v.Chart?.Contract;
            string space = Str(rec.Value, "space", "level") ?? "Ok";
            c.Add(space == "Stopp" ? new("recorder", "Tick-Recorder aktiv", "bad", "pausiert – Laufwerk fast voll", "Platz auf dem Tick-Laufwerk schaffen oder anderes Laufwerk wählen (START-TRADING-DEMO.cmd). Vorhandene Aufnahmen bleiben unangetastet.")
                : calFront is not null && Str(rec.Value, "frontContract") is { } rf && rf != calFront ? new("recorder", "Tick-Recorder aktiv", "warn", $"Recorder-Rollkalender sagt Front {rf}, Repo-Kalender {calFront}", "Recorder neu bauen und kopieren (ATAS vorher schließen): research\\atas-tick-recorder\\build.ps1.")
                : recInst.EndsWith("_endlos", StringComparison.Ordinal) ? new("recorder", "Tick-Recorder aktiv", "warn", $"schreibt nach {recInst} – Endloskontrakt, Kontrakte gemischt", "Recorder auf den Chart mit dem Monatskontrakt legen (gleicher Chart wie die Strategie).")
                : mode == "live" && traded is not null && !string.Equals(recInst, traded, StringComparison.OrdinalIgnoreCase) ? new("recorder", "Tick-Recorder aktiv", "warn", $"nimmt {recInst} auf, Strategie handelt {traded}", $"Recorder auf den {traded}-Chart legen; die {recInst}-Daten bleiben getrennt erhalten.")
                : mode == "live" ? new("recorder", "Tick-Recorder aktiv", "ok", $"schreibt live {recInst} · Version {Str(rec.Value, "version")}" + Depth(rec.Value), null)
                : new("recorder", "Tick-Recorder aktiv", "warn", $"Modus: {mode} – getrennter Replay-Ordner", "Für echte Aufnahme den Chart live (nicht im Replay) laufen lassen."));
        }

        // 12 Trades empfangen
        long? got = rep ? Long(S, "tradesReceived") : null;
        long? written = rec is { } r1 ? Long(r1, "live", "written") : null;
        string lastAge = v.LastTradeMarketUtc is null ? "noch keiner" : "letzter " + LocalTime(v.LastTradeMarketUtc, local);
        c.Add((got ?? 0) > 0 || (written ?? 0) > 0
            ? new("trades", "Trades empfangen", v.Feed == "lebt" ? "ok" : "warn", $"Strategie {got?.ToString("N0", De) ?? "–"} · Recorder {written?.ToString("N0", De) ?? "–"} seit Start · {lastAge}", v.Feed == "lebt" ? null : "Feed prüfen (siehe Echtzeitdaten).")
            : new("trades", "Trades empfangen", "bad", "keine Trades seit Start", CmeCalendarClosed(now) ? "Markt geschlossen – Trades kommen ab Marktöffnung." : "Datenfeed in ATAS verbinden; Chart muss live laufen."));

        // 13 Datenqualität
        c.Add(Quality(tdb, rec, recAge, v));

        // 14 Freier Speicher
        var sp = tdb.Space;
        c.Add(new("disk", "Freier Speicher (Tick-Laufwerk)", sp.Level switch { SpaceLevel.Ok => "ok", SpaceLevel.Warnung => "warn", SpaceLevel.Stopp => "bad", _ => "warn" },
            $"{sp.Text} · Ordner {tdb.Overview.Root}",
            sp.Level switch
            {
                SpaceLevel.Ok => null,
                SpaceLevel.Warnung => "Bald Platz schaffen oder START-TRADING-DEMO.cmd mit größerem Laufwerk neu einrichten. Aufnahmen werden nie automatisch gelöscht.",
                SpaceLevel.Stopp => "Recorder pausiert. Platz schaffen oder anderes Laufwerk wählen – vorhandene Aufnahmen bleiben erhalten.",
                _ => "Ordner/Laufwerk prüfen (existiert das Laufwerk?).",
            }));

        // 15 Position
        if (!rep) c.Add(new("position", "Aktuelle Position", "info", "unbekannt", null));
        else if (v.Position is { } pos)
        {
            string side = Str(pos, "side") ?? "?"; int q = (int)(Dec(pos, "qty") ?? 0);
            bool tech = DemoJournalService.IsTech(null, Str(pos, "signalId"));
            c.Add(new("position", "Aktuelle Position", "info", $"{(tech ? "TECHNISCHER TEST · " : "")}{side} {q} MNQ @ {Dec(pos, "avg")?.ToString("0.00", De)} · Stop {Dec(pos, "stop")?.ToString("0.00", De)} · Ziel {Dec(pos, "target")?.ToString("0.00", De)}", null));
        }
        else
        {
            long? net = Long(S, "reportedNet");
            c.Add(net is null or 0 ? new("position", "Aktuelle Position", "ok", "flach (keine Bot-Position)", null)
                : new("position", "Aktuelle Position", "warn", $"ATAS meldet {net} Kontrakt(e), aber keine Bot-Position", "Fremde Position im Simulator-Portfolio – der Bot fasst sie nicht an. In ATAS selbst prüfen und ggf. manuell schließen."));
        }

        // 16 Tagesergebnis (nur B/R0, technische Tests getrennt)
        var t = v.Today;
        string localDay = TimeZoneInfo.ConvertTime(now, local).ToString("yyyy-MM-dd", Inv);
        int techToday = trades.Count(r => r.TechnicalTest && r.DecidedAt.StartsWith(t?.Day ?? localDay, StringComparison.Ordinal));
        c.Add(new("day", "Tagesergebnis", "info", t is null ? "–" : $"B/R0: {t.ClosedTrades} Trade(s), netto {t.NetUsd.ToString("+0.00;-0.00;0.00", De)} USD nach Gebühren · {t.Signals} Signal(e)" + (techToday > 0 ? $" · {techToday} techn. Test(s) getrennt" : ""), null));

        // 17 Letzte Entscheidung
        var last = trades.Where(r => !r.Decision.StartsWith("HISTORISCH", StringComparison.Ordinal)).OrderByDescending(r => r.DecidedAt, StringComparer.Ordinal).FirstOrDefault();
        c.Add(last is null ? new("decision", "Letzte Entscheidung", "info", "noch kein Signal im Journal", null)
            : new("decision", "Letzte Entscheidung", "info", $"{LocalTime(last.DecidedAt, local)} · {(last.TechnicalTest ? "TECHNISCHER TEST" : last.Kind)} {last.Side} · {last.Decision}" + (last.Blockers.Count > 0 ? $" ({last.Blockers[0]})" : ""), null));

        // 18 Warum gerade kein Einstieg
        string why = NoEntry(v, c);
        c.Add(new("why", "Warum gerade kein Einstieg", v.Position is not null ? "info" : v.OrdersAllowed == true ? "ok" : "info", why, null));

        string overall = c.Any(x => x.State == "bad") ? "bad" : c.Any(x => x.State == "warn") ? "warn" : "ok";
        string head = overall switch
        {
            "ok" => v.Armed == true ? "Alles bereit – Strategie ist scharf (nur ATAS-Simulator)" : "Alles bereit – Strategie beobachtet (nicht scharf)",
            "warn" => "Fast bereit – gelbe Punkte prüfen",
            _ => $"Nicht bereit – {c.Count(x => x.State == "bad")} Punkt(e) rot",
        };
        return new DemoControl(overall, head, why, c, Iso(now), tdb.Overview.Root, tdb.RootSource);
    }

    private static DemoCheck Quality(TickDbService.TickDbView tdb, JsonElement? rec, double recAge, DemoNow v)
    {
        if (rec is null || recAge > 30) return new("quality", "Datenqualität", "warn", "ohne laufenden Recorder nicht prüfbar", "Tick-Recorder starten (siehe oben).");
        var r = rec.Value;
        string? err = Str(r, "lastError");
        long older = Long(r, "live", "older") ?? 0;
        long dropped = Long(r, "space", "droppedLive") ?? 0;
        var today = tdb.Overview.Rows.Where(x => !x.Contract.EndsWith("_replay", StringComparison.Ordinal)).OrderByDescending(x => x.Day, StringComparer.Ordinal).FirstOrDefault();
        var parts = new List<string>();
        if (today is not null) parts.Add($"{today.Day}: {today.Status}" + (today.Count > 0 ? $", {today.Count.ToString("N0", De)} Ticks" : "") + (today.Gaps > 0 ? $", {today.Gaps} Lücke(n) {today.GapMinutes.ToString("0.#", De)} min" : ""));
        if (older > 0) parts.Add($"{older} verspätete Trades verworfen");
        if (dropped > 0) parts.Add($"{dropped.ToString("N0", De)} Trades wegen Speicher nicht geschrieben");
        if (err is not null) parts.Add("Fehler: " + err);
        string val = parts.Count == 0 ? "keine Auffälligkeiten" : string.Join(" · ", parts);
        if (err is not null || dropped > 0) return new("quality", "Datenqualität", "bad", val, "Recorder-Fehler beheben (Speicher/Ordner); fehlende Zeit wird beim Zusammenführen als Lücke geführt und später nachgeladen.");
        if (today is { Gaps: > 0 } || v.Feed is "ruhig" or "unterbrochen") return new("quality", "Datenqualität", "warn", val, "Lücken lädt der Recorder beim nächsten Start über die ATAS-Historie nach (sofern der Feed sie liefert).");
        return new("quality", "Datenqualität", "ok", val, null);
    }

    private static string NoEntry(DemoNow v, List<DemoCheck> c)
    {
        if (!v.AdapterReporting) return "Bot läuft nicht in ATAS.";
        if (v.Position is not null) return "Position offen – kein weiterer Einstieg, bis sie geschlossen ist.";
        var bad = c.FirstOrDefault(x => x.State == "bad");
        if (bad is not null) return $"{bad.Label}: {bad.Value}";
        if (v.Armed != true) return "Nicht scharf geschaltet – der Bot rechnet nur mit und sendet keine Orders (Absicht, Standard).";
        if (v.OrdersAllowed != true) return v.Blockers.FirstOrDefault() ?? "Orders gesperrt.";
        return string.IsNullOrWhiteSpace(v.Why) ? "Kein Signal – B/R0 wartet auf sein Setup." : "Kein Signal – " + v.Why;
    }

    /// <summary>Historientiefe, die der Datenfeed laut offizieller ATAS-API für den Anfrage-Modus des Recorders meldet.</summary>
    private static string Depth(JsonElement rec)
    {
        var m = Str(rec, "feed", "anfrageModus");
        var h = m is null ? null : Dec(rec, "feed", m, "maxDepthHours");
        var pending = (Long(rec, "hist", "planned") ?? 0) + (Long(rec, "hist", "pending") ?? 0);
        return (h is { } x ? $" · Feed-Historie {(x >= 48 ? (x / 24).ToString("0.#", De) + " Tage" : x.ToString("0.#", De) + " h")} ({m})" : "")
            + (pending > 0 ? $" · lädt nach: {pending} Stück(e) offen" : "");
    }

    private static bool CmeCalendarClosed(DateTimeOffset now) => new CmeCalendar().IsClosed(now.UtcDateTime);
    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv);
    private static string Age(double s) => s == double.MaxValue ? "unbekannt" : s < 90 ? $"{s:0} s" : s < 5400 ? $"{s / 60:0} min" : $"{s / 3600:0.#} h";
    private static string DayDe(string? iso) => iso is not null && DateOnly.TryParseExact(iso, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d) ? d.ToString("ddd dd.MM.", De) : "?";

    private static string Local(string? isoUtc, TimeZoneInfo tz)
    {
        if (isoUtc is null || !DateTimeOffset.TryParse(isoUtc, Inv, DateTimeStyles.AssumeUniversal, out var t)) return "?";
        var l = TimeZoneInfo.ConvertTime(t, tz);
        return l.ToString("ddd HH:mm", De) + " Uhr";
    }

    private static string LocalTime(string isoUtc, TimeZoneInfo tz) =>
        DateTimeOffset.TryParse(isoUtc, Inv, DateTimeStyles.AssumeUniversal, out var t) ? TimeZoneInfo.ConvertTime(t, tz).ToString("ddd HH:mm:ss", De) : isoUtc;

    private static JsonElement? Get(JsonElement e, params string[] path)
    {
        foreach (var k in path)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(k, out var n)) return null;
            e = n;
        }
        return e;
    }
    private static string? Str(JsonElement e, params string[] p) => Get(e, p) is { ValueKind: JsonValueKind.String } x ? x.GetString() : null;
    private static bool? Bool(JsonElement e, params string[] p) => Get(e, p) is { } x && x.ValueKind is JsonValueKind.True or JsonValueKind.False ? x.GetBoolean() : null;
    private static decimal? Dec(JsonElement e, params string[] p) => Get(e, p) is { ValueKind: JsonValueKind.Number } x ? x.GetDecimal() : null;
    private static long? Long(JsonElement e, params string[] p) => Get(e, p) is { ValueKind: JsonValueKind.Number } x && x.TryGetInt64(out var l) ? l : null;
    private static List<string> Arr(JsonElement e, params string[] p) =>
        Get(e, p) is { ValueKind: JsonValueKind.Array } x ? x.EnumerateArray().Select(a => a.GetString() ?? "").ToList() : new List<string>();
}
