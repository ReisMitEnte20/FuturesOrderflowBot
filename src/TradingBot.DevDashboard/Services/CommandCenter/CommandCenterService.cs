using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using TradingBot.Application.Sessions;
using TradingBot.DevDashboard.Services.Demo;
using TradingBot.DevDashboard.Services.Research;

namespace TradingBot.DevDashboard.Services.CommandCenter;

/// <summary>
/// Kommandozentrale: fasst B/R0 (ATAS-Sim), PULSE R5 Guard 125 (ATAS-Sim + Backend-Shadow), P1 Short Only (Shadow) und PULSE 24 (Research)
/// zu einer read-only Sicht zusammen. Jede Strategie wird getrennt beobachtet; Zahlen tragen ihre Quelle. Kein Endpunkt hier sendet Orders.
/// Grundsatz: veraltete Telemetrie (&gt; <see cref="StaleAfterSeconds"/>) ist „veraltet“ und nie orderfähig. Unklarer Zustand → nicht orderfähig.
/// </summary>
public sealed class CommandCenterService
{
    public const double StaleAfterSeconds = 10;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    readonly string _repo;
    readonly DemoJournalService _br0;
    readonly DemoDayTraceService? _trace;
    readonly TickDbService _tickDb;
    readonly MarketHub _hub;
    readonly PulseGuardShadow _shadow;
    readonly Func<OrderflowV2Service?> _ofv2;
    readonly TradingSessionSchedule? _plan;
    readonly string _pulseRoot;
    readonly string _strategiesDir;
    readonly object _lk = new();
    (DateTimeOffset At, ShadowReadiness? V, string? Err)? _p1Cache;
    (DateTimeOffset At, DemoDayTrace? V)? _traceCache;
    (DateTime Mtime, JsonDocument Doc)? _registry;
    /// <summary>Recorder-Watchdog (6 Stufen); ersetzt in der Infrastruktur die reine Altersprüfung des Recorder-Status.</summary>
    public RecorderWatchdog? Watchdog { get; init; }
    /// <summary>Ordner der PULSE-R5-Studienläufe (Guard-125-&lt;slip&gt;.json, days.txt) – privat, nicht im Repo. Fehlt er, bleibt der Backtest leer.</summary>
    public string? PulseStudyDir { get; init; }

    public CommandCenterService(string repoRoot, DemoJournalService br0, DemoDayTraceService? trace, TickDbService tickDb, MarketHub hub, PulseGuardShadow shadow,
        Func<OrderflowV2Service?> ofv2, TradingSessionSchedule? plan, string? pulseRoot = null, string? strategiesDir = null)
    {
        _repo = repoRoot; _br0 = br0; _trace = trace; _tickDb = tickDb; _hub = hub; _shadow = shadow; _ofv2 = ofv2; _plan = plan;
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        _pulseRoot = pulseRoot ?? Path.Combine(appData, "FOB", "pulse-guard");
        _strategiesDir = strategiesDir ?? Path.Combine(appData, "ATAS", "Strategies");
    }

    // ======================================================================= öffentliche Sichten
    sealed record Built(CcStrategySummary S, CcLogic Logic, List<CcCondition> Conds, List<CcLevel> Levels, CcRisk? Risk, List<CcDecision> Decisions, List<CcTrade> Trades,
        Dictionary<string, object?> Config, List<CcDiag> Diag, string? Next, string? Why, List<CcPnl> Pnl);

    public List<CcStrategySummary> Strategies(DateTimeOffset now) => BuildAll(now).Select(b => b.S).ToList();

    public CcStrategyDetail? Detail(string id, DateTimeOffset now)
    {
        var b = BuildAll(now).FirstOrDefault(x => x.S.Id == id);
        return b is null ? null : CcStrategyDetail.From(b.S, b.Logic, b.Conds, b.Levels, b.Risk, b.Decisions.OrderByDescending(d => d.TimeUtc, StringComparer.Ordinal).Take(400).ToList(),
            b.Trades, b.Config, b.Diag, b.Next, b.Why);
    }

    public List<CcDecision> Feed(DateTimeOffset now, string? since, string? strategy, int max = 500)
    {
        var all = BuildAll(now).Where(b => strategy is null || b.S.Id == strategy).SelectMany(b => b.Decisions);
        if (since is not null) all = all.Where(d => string.CompareOrdinal(d.TimeUtc, since) > 0);
        return all.OrderByDescending(d => d.TimeUtc, StringComparer.Ordinal).Take(max).ToList();
    }

    public CcOverview Overview(DateTimeOffset now)
    {
        var built = BuildAll(now);
        var hub = _hub.Get(now);
        var db = SafeTickDb(now);
        var infra = Infra(now, hub, db);
        var sum = built.Select(b => b.S).ToList();
        string? recFront = db?.Recorder is { } r && r.TryGetProperty("frontContract", out var fc) ? fc.GetString() : null;
        return new CcOverview(Iso(now), infra, Session(now),
            new CcContract(hub.Contract ?? recFront, hub.Contract is not null ? "CME-Rollkalender (config/calendars) · Front-Monat" : "Recorder-Status"),
            new CcMarket(hub.Last, hub.LastTickUtc is { } lt ? Iso(lt) : null, hub.LastTickUtc is { } l2 ? Math.Round((now - l2).TotalMilliseconds) : null, hub.TicksPerSecond,
                "Tick-Recorder (ATAS-Bridge) – gemeinsame Marktdaten"),
            new CcBots(sum.Count(s => s.Mode != "research"), sum.Count(s => s.Layers.Any(l => l.Id == "started" && l.State == "yes")),
                sum.Count(s => s.Layers.Any(l => l.Id == "armed" && l.State == "yes")), sum.Count(s => s.OrderCapable)),
            built.SelectMany(b => b.Pnl).ToList(), sum);
    }

    List<Built> BuildAll(DateTimeOffset now)
    {
        var list = new List<Built>();
        foreach (var e in Registry())
        {
            string id = Str(e, "id") ?? "?";
            try
            {
                list.Add(id switch
                {
                    "br0" => Br0(e, now),
                    PulseGuardShadow.Id => Pulse(e, now),
                    "p1-short-shadow" => P1(e, now),
                    _ => Research(e, now),
                });
            }
            catch (Exception ex)
            {
                // Fehler einer Quelle darf die anderen nicht verdecken – Eintrag wird als ERROR gezeigt, nie als aktiv.
                list.Add(Plain(e, "ERROR", "Quelle nicht lesbar: " + ex.Message, stale: true, age: null, layers: new(), diag: new() { new("Fehler", ex.Message, "error") }));
            }
        }
        return list;
    }

    // ======================================================================= Registry
    IEnumerable<JsonElement> Registry()
    {
        string p = Path.Combine(_repo, "config", "strategies", "command-center.json");
        lock (_lk)
        {
            var mt = File.GetLastWriteTimeUtc(p);
            if (_registry is null || _registry.Value.Mtime != mt)
            {
                _registry?.Doc.Dispose();
                _registry = (mt, JsonDocument.Parse(File.ReadAllText(p)));
            }
            return _registry.Value.Doc.RootElement.GetProperty("strategies").EnumerateArray().Select(x => x.Clone()).ToList();
        }
    }

    static CcLogic Logic(JsonElement e)
    {
        var l = e.TryGetProperty("logic", out var x) ? x : default;
        List<string> A(string k) => l.ValueKind == JsonValueKind.Object && l.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(i => i.GetString() ?? "").ToList() : new();
        string S(string k) => l.ValueKind == JsonValueKind.Object && l.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
        return new CcLogic(S("summary"), A("pois"), S("long"), S("short"), A("invalid"), S("sizing"), S("stop"), S("exit"), A("limits"), A("notes"));
    }

    static Dictionary<string, object?> Config(JsonElement e)
    {
        var d = new Dictionary<string, object?>();
        if (e.TryGetProperty("config", out var c) && c.ValueKind == JsonValueKind.Object)
            foreach (var p in c.EnumerateObject()) d[p.Name] = p.Value.Clone();
        if (e.TryGetProperty("sources", out var s)) d["quellen"] = s.Clone();
        return d;
    }

    Built Plain(JsonElement e, string status, string text, bool stale, double? age, List<CcLayer> layers, List<CcDiag> diag, string mode = "")
    {
        string id = Str(e, "id") ?? "?";
        var s = new CcStrategySummary(id, Str(e, "name") ?? id, Str(e, "version") ?? "", Str(e, "instrument") ?? "", mode == "" ? Str(e, "mode") ?? "research" : mode,
            Str(e, "origin") ?? "", status, text, stale, age, false, layers, null, null, null, null, null, null, Detail(id));
        return new Built(s, Logic(e), new(), new(), null, new(), new(), Config(e), diag, null, null, new());
    }

    static string Detail(string id) => "/strategies/" + Uri.EscapeDataString(id);   // Route im Dashboard (src/router.tsx)

    // ======================================================================= B/R0 (ATAS-Simulator, Adapter 1.3.x)
    Built Br0(JsonElement e, DateTimeOffset now)
    {
        var n = _br0.Now(now);
        var raw = _br0.RawStatus(now);
        double? age = raw?.AgeSeconds is double a && a < 1e9 ? Math.Round(a, 1) : null;
        bool stale = age is null || age > StaleAfterSeconds;
        string src = "ATAS-Adapter status.json (%APPDATA%\\FOB\\atas-demo)";
        string? atasState = raw is { } r0 ? Str(r0.Status, "atasStrategyState") : null;
        bool? orderInstance = raw is { } r1 && r1.Status.TryGetProperty("orderInstance", out var oi) && oi.ValueKind is JsonValueKind.True or JsonValueKind.False ? oi.GetBoolean() : null;
        string? phase = raw is { } r2 ? Str(r2.Status, "phase") : null;
        bool simOk = n.Mode?.StartsWith("ATAS-Simulator", StringComparison.Ordinal) == true;
        var sess = _plan?.StateAt(now);

        var layers = new List<CcLayer>
        {
            AtasLayer(now),
            new("installed", "Installiert", n.Install.Installed ? "yes" : "no", n.Install.Version is null ? n.Install.Note : $"Adapter {n.Install.Version}", "ATAS\\Strategies + install-manifest.json"),
            new("loaded", "Geladen", raw is null ? "no" : stale ? "unknown" : "yes", raw is null ? "kein Status vom Adapter" : $"Lauf {n.RunId}", src, age),
            new("started", "Gestartet", stale ? "unknown" : atasState == "Started" ? "yes" : "no", atasState is null ? null : $"ATAS-Zustand {atasState}", src, age),
            new("data.fresh", "Daten frisch", stale ? "unknown" : n.Feed == "lebt" ? "yes" : "no", n.FeedText, src, age),
            new("sim.confirmed", "Simulator bestätigt", stale ? "unknown" : simOk ? "yes" : "no", n.Mode, src, age),
            new("armed", "Scharf", stale ? "unknown" : n.Armed == true ? "yes" : "no", n.Armed == true ? "Freigabe in ATAS gesetzt" : n.Blockers.FirstOrDefault(), src, age),
            new("risk.allows", "Risiko erlaubt", stale ? "unknown" : n.OrdersAllowed == true ? "yes" : "no", n.HaltReason ?? n.Blockers.FirstOrDefault(), src, age),
            new("session.allows", "Session erlaubt", sess is null ? "unknown" : sess.NewEntriesAllowed ? "yes" : "no", sess?.Reason, "Sessionplan (config/sessions)"),
        };
        bool orderCapable = !stale && n.Armed == true && n.OrdersAllowed == true && orderInstance == true && simOk && atasState == "Started";

        // Tages-Trace (Setups, Bedingungen, Entscheidungen) – höchstens alle 5 s neu, damit die Seite nicht jede Abfrage neu rechnet.
        DemoDayTrace? trace = null;
        lock (_lk)
        {
            if (_traceCache is { } tc && (now - tc.At).TotalSeconds < 5) trace = tc.V;
            else { try { trace = _trace?.Trace(now); } catch { trace = null; } _traceCache = (now, trace); }
        }
        var conds = new List<CcCondition>
        {
            new("data.fresh", "Adapter meldet aktuell", stale ? "FAILED" : "PASSED", age is null ? "kein Status" : $"{age:0.#} s", $"≤ {StaleAfterSeconds:0} s", "≤", "s", n.UpdatedUtc, src,
                stale ? "Telemetrie veraltet – Zustand unbekannt" : null, stale ? "ATAS/Strategie prüfen" : null, true, null),
            new("feed", "Marktdaten-Feed", stale ? "UNKNOWN" : n.Feed == "lebt" ? "PASSED" : n.Feed == "ruhig" ? "WAITING" : "FAILED", n.FeedText, "lebt", "=", null, n.LastTradeMarketUtc, src, null, null, true, null),
            new("chart", "Chart passt (MNQ, M1, Tick 0,25)", n.Chart is null ? "UNKNOWN" : n.Chart.Ok ? "PASSED" : "FAILED", n.Chart is null ? null : $"{n.Chart.Instrument} {n.Chart.TimeFrame} {n.Chart.ChartTick}",
                "MNQ-Front, M1, 0,25", "=", null, null, src, n.Chart?.Blockers.FirstOrDefault(), null, true, null),
            new("session.window", "Session-Fenster", sess is null ? "UNKNOWN" : sess.NewEntriesAllowed ? "PASSED" : "WAITING", sess?.Reason, "London/NY offen, vor Close-out", "∈", null, null, "Sessionplan", null,
                sess?.Next is { } nx ? $"{nx.Label} ab {nx.StartUtc:HH:mm} UTC" : null, true, null),
            new("atas.armed", "In ATAS scharf geschaltet", stale ? "UNKNOWN" : n.Armed == true ? "PASSED" : "BLOCKED", n.Armed == true ? "ja" : "nein", "ja (nur bewusst in ATAS)", "=", null, null, src,
                n.Armed == true ? null : n.Blockers.FirstOrDefault() ?? "nicht scharf", n.Armed == true ? null : "Freigabe nur manuell in ATAS", true, null),
        };
        var levels = new List<CcLevel>();
        var decisions = new List<CcDecision>();
        var cur = trace?.Sessions.FirstOrDefault(s => s.Phase is "läuft" or "Close-out") ?? trace?.Sessions.LastOrDefault(s => s.Bars > 0);
        if (trace is not null)
        {
            foreach (var s in trace.Sessions)
            {
                if (s.PocLower is decimal lo && s.PocUpper is decimal hi)
                    levels.Add(new($"poc-{s.Key}", $"{s.Label}: NY-Vortags-POC", "zone", s == cur ? "decision" : "history", (lo + hi) / 2, hi, lo, s.StartUtc, s.EndUtc, "br0"));
                foreach (var st in s.Setups)
                {
                    foreach (var tr in st.Triggers)
                        levels.Add(new($"trg-{s.Key}-{st.Kind}-{tr.Label}", $"{st.Name}: {tr.Label}", "trigger", s == cur ? "decision" : "history", tr.Price, null, null, s.StartUtc, s.EndUtc, "br0"));
                    if (s != cur) continue;
                    int i = 0;
                    foreach (var step in st.Steps)
                        conds.Add(new($"{st.Kind}.{++i}", $"{st.Name}: {step.Label}", step.State switch
                        {
                            DemoDayTraceService.Met => "PASSED", DemoDayTraceService.NotMet => "FAILED", DemoDayTraceService.Open => "WAITING", _ => "UNKNOWN",
                        }, step.Text, null, null, null, step.Time, "Tages-Trace (Adapter-Kerzen, nachgerechnet)", step.State == DemoDayTraceService.NotMet ? step.Text : null, null, false, step.Price));
                }
                foreach (var d in s.Decisions)
                    decisions.Add(new(NormIso(d.Time), NormIso(d.Time), "br0", d.Decision.Contains("gesendet", StringComparison.OrdinalIgnoreCase) ? "order" : d.Decision.Contains("gesperrt", StringComparison.OrdinalIgnoreCase) ? "block" : "signal",
                        $"{s.Label} · {d.Kind} {d.Side}: {d.Decision} – {d.Text}", d.Side is "Long" or "Short" ? d.Side : null, null, 1, "journal", trace.RunId));
            }
        }

        // Position (planned ≠ confirmed: Adapter 1.3.x meldet den Schutzorder-Zustand nicht → „-“, Hinweis in den Notizen)
        CcPosition? pos = null;
        if (n.Position is { } pe && pe.ValueKind == JsonValueKind.Object)
        {
            decimal D(string k) => pe.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : 0m;
            string side = Str(pe, "side") ?? "Long"; int q = (int)D("qty"); decimal avg = D("avg"), stp = D("stop"), tgt = D("target");
            decimal? last = _hub.Get(now).Last; int sg = side == "Long" ? 1 : -1;
            decimal? un = last is decimal l ? (l - avg) * sg * 2m * q : null; decimal risk = (avg - stp) * sg * 2m * q;
            pos = new(side, q, avg, stp, tgt, last, un, un is decimal u && risk > 0 ? Math.Round(u / risk, 2) : null, "-", "-", null, "atas-sim");
            levels.Add(new("entry", "Einstieg (ATAS-Fill)", "entry", "decision", avg, null, null, null, null, "br0"));
            levels.Add(new("stop", "Stop", "stop", "decision", stp, null, null, null, null, "br0"));
            levels.Add(new("target", "Ziel 2R", "target", "decision", tgt, null, null, null, null, "br0"));
        }

        var rows = _br0.Trades();
        var trades = rows.Where(t => t.DemoEntry is not null).Select(t =>
        {
            decimal? r = t.DemoNetUsd is decimal nu && t.DemoEntry is decimal en && Math.Abs(en - t.Stop) * 2m * t.DemoQty is var rk && rk > 0 ? Math.Round(nu / rk, 2) : null;
            return new CcTrade(t.SignalId, "br0", "atas-sim", t.Day, t.Session, t.Side, t.DemoQty, NormIso(t.DecidedAt), t.Fills.FirstOrDefault()?.Time, t.DemoExitTime, t.Ref, t.ExpectedFill,
                t.DemoEntry, t.DemoExit, t.Stop, null, t.Fills.Sum(f => f.Fee ?? 0m), t.DemoPoints is decimal pt ? pt * 2m * t.DemoQty : null, t.DemoNetUsd, r, null, null,
                t.DemoExitReason, (t.TechnicalTest ? "TECH " : "") + t.Kind, $"/api/demo/replay?run={Uri.EscapeDataString(t.RunId)}&sig={Uri.EscapeDataString(t.SignalId)}", t.HasTicks ? "ticks" : "m1");
        }).OrderByDescending(t => t.EntryUtc, StringComparer.Ordinal).ToList();
        var today = n.Today ?? _br0.TodayOf(now);
        var todays = trades.Where(t => t.Day == today.Day && t.ExitUtc is not null).ToList();

        string status, text;
        if (raw is null) { status = "OFFLINE"; text = n.Why; }
        else if (stale) { status = "DATA_STALE"; text = $"veraltet: letzte Meldung {n.StatusAgeText} – Zustand unbekannt, nicht orderfähig"; }
        else
        {
            (status, text) = n.State switch
            {
                "Position" => ("IN_POSITION", n.Headline),
                "Einstieg läuft" => ("ORDER_PENDING", n.Headline),
                "schließt" => ("MANAGING_POSITION", n.Headline),
                "gesperrt" => ("RISK_BLOCKED", n.Why),
                "wartet" => (sess?.NewEntriesAllowed == true ? "WAITING_FOR_SETUP" : "SESSION_CLOSED", n.Why),
                "nicht scharf" => ("OBSERVING", $"nicht scharf · {n.Why}"),
                _ => ("OBSERVING", n.Headline),
            };
            if (n.Chart is { Ok: false }) { status = "ERROR"; text = n.Chart.Blockers.FirstOrDefault() ?? "Chart passt nicht"; }
        }
        var lastDec = decisions.OrderByDescending(d => d.TimeUtc, StringComparer.Ordinal).FirstOrDefault();
        var req = conds.Where(c => c.Required).ToList();
        var sum = new CcStrategySummary("br0", Str(e, "name")!, n.Install.Version is { } v ? $"Adapter {v} · {n.StrategyVersion}" : Str(e, "version") ?? "", n.Contract ?? Str(e, "instrument") ?? "MNQ",
            "atas-sim", Str(e, "origin") ?? "", status, text, stale, age, orderCapable, layers, lastDec, pos, today.NetUsd, "ATAS-Sim-Fills (Journal), netto nach Gebührenannahme",
            todays.Count, new CcPassed(req.Count(c => c.State == "PASSED"), req.Count), Detail("br0"));
        var riskView = new CcRisk("B/R0-Regeln (feste Größe, kein Tagesstopp)", null, null, null, 3, today.NetUsd, pos?.Unrealized, null, todays.Count, null, null,
            pos is null ? null : Math.Abs(pos.Avg - pos.Stop) * 2m * pos.Qty, null, pos is null ? null : Math.Abs(pos.Avg - pos.Stop) / .25m, null, sess?.Next is { } nx2 ? Iso(nx2.StartUtc) : null,
            n.HaltReason, new() { "Schutzorder-Zustand meldet Adapter 1.3.x nicht – Stop/Ziel sind Planwerte, nicht bestätigt", "Tageszahl = ATAS-Sim-Fills, nicht Modell" });
        var diag = new List<CcDiag>
        {
            new("Adapter", n.AdapterVersion ?? "?"), new("Lauf", n.RunId ?? "-"), new("Simulator", n.Account ?? "-"), new("Kontoart", n.Mode ?? "unbekannt", simOk ? "ok" : "warn"),
            new("Status-Alter", age is null ? "unbekannt" : $"{age:0.#} s", stale ? "error" : "ok"), new("Orderinstanz (Lock)", orderInstance == true ? "ja" : "nein"), new("Phase", phase ?? "-"),
            new("Quote", n.Quote is { } qv ? $"{qv.Bid} / {qv.Ask} ({qv.BidSource})" : "-"), new("Journal", n.JournalRoot),
        };
        var pnl = new List<CcPnl> { new("atas-sim", "br0", "B/R0 · ATAS-Sim", today.NetUsd, pos?.Unrealized, todays.Count, todays.Count(t => t.Net > 0), todays.Count(t => t.Net < 0),
            null, null, null, null, pos is null ? 0 : 1, 0, Iso(now)) };
        string? why = orderCapable ? null : stale ? "Telemetrie veraltet" : n.Chart is { Ok: false } ? n.Chart.Blockers.FirstOrDefault() : n.Armed != true ? "nicht scharf (Freigabe nur in ATAS)" : n.Why;
        return new Built(sum, Logic(e), conds, levels, riskView, decisions, trades, Config(e), diag, n.Why, why, pnl);
    }

    // ======================================================================= PULSE R5 Guard 125 (ATAS-Sim + Shadow)
    (JsonElement St, double Age, string File)? PulseStatus(DateTimeOffset now)
    {
        if (!Directory.Exists(_pulseRoot)) return null;
        string? f = File.Exists(Path.Combine(_pulseRoot, "status.json")) ? Path.Combine(_pulseRoot, "status.json")
            : Directory.GetFiles(_pulseRoot, "run-*.json").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (f is null) return null;
        try
        {
            using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var d = JsonDocument.Parse(fs);
            var st = d.RootElement.Clone();
            double age = Str(st, "utc") is { } u && DateTimeOffset.TryParse(u, Inv, DateTimeStyles.AssumeUniversal, out var t) ? (now - t).TotalSeconds : double.MaxValue;
            return (st, age, f);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    Built Pulse(JsonElement e, DateTimeOffset now)
    {
        const string id = PulseGuardShadow.Id;
        var ps = PulseStatus(now);
        var sh = _shadow.Read(now);
        double? age = ps is { } p0 && p0.Age < 1e9 ? Math.Round(p0.Age, 1) : null;
        bool stale = age is null || age > StaleAfterSeconds;
        string src = "PULSE-Adapter " + (ps is { } pf ? Path.GetFileName(pf.File) : "status.json") + " (%APPDATA%\\FOB\\pulse-guard)";
        JsonElement st = ps?.St ?? default;
        bool has = ps is not null;
        string? ver = has ? Str(st, "adapterVersion") : null;
        bool? started = has ? Bool(st, "started") : null, armed = has ? Bool(st, "armed") : null;
        string? blocker = has ? Str(st, "blocker") : null, fault = has ? Str(st, "fault") : null, phase = has ? Str(st, "phase") : null;
        string dll = Path.Combine(_strategiesDir, "FobPulseGuard.dll");
        bool installed = File.Exists(dll);
        var sess = _plan?.StateAt(now);
        bool simOk = has && blocker is null or "" ? true : blocker?.Contains("Sim", StringComparison.OrdinalIgnoreCase) != true;
        if (has && Str(st, "simulatorId") is null && ver is null) simOk = false; // 1.0.0 meldet keine Simulator-Kennung → nicht bestätigt

        var layers = new List<CcLayer>
        {
            AtasLayer(now),
            new("installed", "Installiert", installed ? "yes" : "no", installed ? $"FobPulseGuard.dll · {File.GetLastWriteTime(dll):dd.MM. HH:mm}" : "nicht in ATAS\\Strategies", "ATAS\\Strategies"),
            new("loaded", "Geladen", !has ? "no" : stale ? "unknown" : "yes", has ? $"Adapter {ver ?? "1.0.0 (Codex, ohne Versionsfeld)"}" : "kein Status vom Adapter", src, age),
            new("started", "Gestartet", stale ? "unknown" : started == true ? "yes" : "no", has ? Str(st, "atasState") ?? (started == true ? "gestartet" : "nicht gestartet") : null, src, age),
            new("data.fresh", "Daten frisch", stale ? "unknown" : Num(st, "tickAgeMs") is double ta && ta <= 5000 ? "yes" : "no", has && Str(st, "lastTick") is { } lt ? $"letzter Tick {lt}" : null, src, age),
            new("sim.confirmed", "Simulator bestätigt", stale ? "unknown" : simOk && Str(st, "simulatorId") is not null ? "yes" : "no", has ? Str(st, "simulatorId") ?? "keine Simulator-Kennung gemeldet" : null, src, age),
            new("armed", "Scharf", stale ? "unknown" : armed == true ? "yes" : "no", armed == true ? "Freigabe in ATAS gesetzt" : blocker, src, age),
            new("risk.allows", "Risiko erlaubt", stale ? "unknown" : fault is null && Str(st, "locked") is null && Str(st, "haltReason") is null ? "yes" : "no", fault ?? Str(st, "locked") ?? Str(st, "haltReason"), src, age),
            new("session.allows", "Session erlaubt", sh.Session == "" ? "no" : "yes", sh.Session == "" ? "außerhalb London 08:00–10:55 UK / NY 09:30–11:55 ET" : $"{sh.Session} Minute {sh.WindowIndex + 1}/{sh.WindowEnd + 1}", "PULSE-Fenster (Kern)"),
        };
        bool orderCapable = !stale && armed == true && started == true && string.IsNullOrEmpty(blocker) && fault is null && Str(st, "simulatorId") is not null;

        // Bedingungen: ATAS-Telemetrie, wenn frisch (ab 1.1.0); sonst Backend-Shadow mit derselben Kernlogik – Quelle steht an jeder Zeile.
        List<CcCondition> conds;
        string condSrc;
        if (!stale && st.ValueKind == JsonValueKind.Object && st.TryGetProperty("conditions", out var cj) && cj.ValueKind == JsonValueKind.Array)
        {
            condSrc = "ATAS";
            conds = cj.EnumerateArray().Select(c => new CcCondition(Str(c, "id") ?? "", Str(c, "name") ?? "", Str(c, "state") ?? "UNKNOWN", Str(c, "actual"), Str(c, "expected"), Str(c, "op"), Str(c, "unit"),
                Str(st, "utc"), "ATAS · " + (Str(c, "source") ?? ""), Str(c, "reason"), Str(c, "next"), Bool(c, "required") ?? false, Dec(c, "price"))).ToList();
        }
        else
        {
            condSrc = "Shadow";
            conds = sh.Conditions.Select(c => new CcCondition(c.Id, c.Name, c.State, c.Actual, c.Expected, c.Op, c.Unit, Iso(now), "Shadow · " + c.Source, c.Reason, c.Next, c.Required, c.Price)).ToList();
            conds.Add(new("atas.telemetry", "ATAS-Telemetrie", has ? "EXPIRED" : "UNKNOWN", age is null ? "keine" : $"{age:0} s alt", $"≤ {StaleAfterSeconds:0} s", "≤", "s", has ? Str(st, "utc") : null, src,
                has ? "ATAS-Adapter meldet nicht aktuell – Bedingungen aus dem Backend-Shadow" : "PULSE läuft nicht in ATAS", "PULSE in ATAS auf MNQ-M1-Chart starten", false, null));
        }

        var decisions = new List<CcDecision>(sh.Decisions);
        decisions.AddRange(ObserveEvents(st, has).Select(ev => ev));
        var trades = new List<CcTrade>(sh.Trades);
        trades.AddRange(AccountTrades());
        CcPosition? pos = null;
        if (!stale && st.ValueKind == JsonValueKind.Object && st.TryGetProperty("position", out var pj) && pj.ValueKind == JsonValueKind.Object)
        {
            string side = Str(pj, "side") ?? "Long"; int q = (int)(Dec(pj, "qty") ?? 0); decimal avg = Dec(pj, "avg") ?? 0, stp = Dec(pj, "stop") ?? 0, tgt = Dec(pj, "target") ?? 0;
            decimal? last = Dec(st, "latest"); int sg = side == "Long" ? 1 : -1; decimal? un = last is decimal l ? (l - avg) * sg * 2m * q : null; decimal rk = (avg - stp) * sg * 2m * q;
            pos = new(side, q, avg, stp, tgt, last, un, un is decimal u && rk > 0 ? Math.Round(u / rk, 2) : null, Prot(Str(pj, "stopOrder")), Prot(Str(pj, "targetOrder")), Str(pj, "oco"), "atas-sim");
        }
        var levels = sh.Levels.ToList();

        string status, text;
        if (!has) { status = sh.Contract is null ? "OFFLINE" : "SHADOW"; text = "nicht in ATAS gestartet · Backend-Shadow rechnet mit"; }
        else if (stale) { status = "DATA_STALE"; text = $"ATAS-Telemetrie veraltet ({FmtAge(age)}) – nicht orderfähig · Shadow: {sh.Note}"; }
        else if (fault is not null) { status = "ERROR"; text = fault; }
        else if (phase is not null and not "Flat") { status = pos is null ? "ORDER_PENDING" : "MANAGING_POSITION"; text = $"Phase {phase}"; }
        else if (Str(st, "locked") is { } lk) { status = "RISK_BLOCKED"; text = lk; }
        else if (Dec(st, "net") is decimal nt && nt >= PulseSim.Risk.DayTarget) { status = "DAILY_TARGET_REACHED"; text = $"Tagesziel erreicht ({nt:0.00} USD)"; }
        else if (Dec(st, "net") is decimal nl && nl <= -PulseSim.Risk.DayLoss) { status = "DAILY_LOSS_LIMIT_REACHED"; text = $"Tagesverlustgrenze erreicht ({nl:0.00} USD)"; }
        else if (armed == true) { status = sh.Session == "" ? "SESSION_CLOSED" : sh.Sides.Any(x => x.Phase > 0) ? "WAITING_FOR_CONFIRMATION" : "WAITING_FOR_SETUP"; text = Str(st, "setup") ?? sh.Note; }
        else { status = "OBSERVING"; text = "nicht scharf · " + (blocker ?? Str(st, "setup") ?? sh.Note); }

        var req = conds.Where(c => c.Required).ToList();
        var lastDec = decisions.OrderByDescending(d => d.TimeUtc, StringComparer.Ordinal).FirstOrDefault();
        var shadowClosed = sh.Trades.Where(t => t.Day == PulseSim.Engine.Day(now).ToString("O")).ToList();
        decimal? atasNet = !stale ? Dec(st, "net") : null;
        var inst = PulseInstalled();
        var s = new CcStrategySummary(id, Str(e, "name")!, ver is not null ? $"Adapter {ver}" : inst ?? (has ? "Adapter 1.0.0 (Codex) – letzter Lauf" : Str(e, "version") ?? ""), Str(st, "contract") ?? sh.Contract ?? "MNQ",
            "atas-sim", Str(e, "origin") ?? "", status, text, stale, age, orderCapable, layers, lastDec, pos,
            atasNet ?? (shadowClosed.Count > 0 ? shadowClosed.Sum(t => t.Net ?? 0) : null), atasNet is not null ? "ATAS-Sim (Adapter-Tagesbuch)" : shadowClosed.Count > 0 ? "Shadow-Modell (keine echten Fills)" : null,
            atasNet is not null ? (int?)Int(st, "trades") : shadowClosed.Count, new CcPassed(req.Count(c => c.State == "PASSED"), req.Count), Detail(id));

        var risk = !stale && has ? new CcRisk("ATAS-Adapter-Tagesbuch", PulseSim.Risk.DayTarget, PulseSim.Risk.DayLoss, PulseSim.Risk.PlanRisk, PulseSim.Risk.MaxQty, atasNet, pos?.Unrealized,
                atasNet is decimal an ? an + PulseSim.Risk.DayLoss : null, Int(st, "trades"), Int(st, "trades") is int tr ? PulseSim.Risk.MaxTrades - tr : null,
                Int(st, "london") is int ln ? PulseSim.Risk.MaxLondon - ln : null,
                st.TryGetProperty("plan", out var pl) && pl.ValueKind == JsonValueKind.Object ? Dec(pl, "planned") : null, null, null, null, null, Str(st, "locked"),
                new() { "Geplant (Plan) ≠ bestätigt: Schutzorder-Zustände siehe Position", "Tageslimit-Grenzen sind Planungsgrenzen, keine Garantie gegen Slippage" })
            : sh.Risk;
        var diag = new List<CcDiag>
        {
            new("ATAS-Status-Datei", ps is { } pp ? Path.GetFileName(pp.File) : "keine", has ? "ok" : "warn"), new("Status-Alter", FmtAge(age), stale ? "error" : "ok"),
            new("Adapter (letzter Lauf)", ver ?? (has ? "1.0.0 (Codex)" : "-")), new("Adapter installiert", inst ?? "unbekannt"), new("Bedingungen aus", condSrc),
            new("Shadow", $"{sh.Contract ?? "-"} · Handelstag {sh.Day ?? "-"} · Profil {sh.ProfileSource}"), new("Shadow-POC", sh.Poc > 0 ? sh.Poc.ToString("#,0.00", De) + " (" + sh.PocReason + ")" : sh.PocReason),
            new("Shadow letzter Tick", sh.LastTickUtc ?? "-"), new("ATAS-POC", has && Dec(st, "poc") is decimal ap ? ap.ToString("#,0.00", De) : "-"),
            new("Footprint-Abweichungen (ATAS)", has && Int(st, "fpMismatch") is int fm ? fm.ToString(Inv) : "-", has && Int(st, "fpMismatch") is > 0 ? "warn" : null),
        };
        if (!stale && Dec(st, "poc") is decimal apoc && apoc > 0 && sh.Poc > 0 && apoc != sh.Poc)
            diag.Add(new("POC-Abgleich", $"ATAS {apoc:0.00} ≠ Shadow {sh.Poc:0.00} – Datenquellen prüfen", "warn"));
        var pnl = new List<CcPnl>
        {
            new("shadow", id, "PULSE Guard · Shadow-Modell", shadowClosed.Sum(t => t.Net ?? 0), sh.Position?.Unrealized, shadowClosed.Count, shadowClosed.Count(t => t.Net > 0), shadowClosed.Count(t => t.Net < 0),
                PulseSim.Risk.DayTarget, PulseSim.Risk.DayLoss, sh.Risk.LossBudgetLeft, null, sh.Position is null ? 0 : 1, 0, Iso(now)),
        };
        if (atasNet is not null)
            pnl.Insert(0, new("atas-sim", id, "PULSE Guard · ATAS-Sim", atasNet, pos?.Unrealized, Int(st, "trades") ?? 0, 0, 0, PulseSim.Risk.DayTarget, PulseSim.Risk.DayLoss,
                atasNet + PulseSim.Risk.DayLoss, null, pos is null ? 0 : 1, 0, Iso(now)));
        return new Built(s, Logic(e), conds, levels, risk, decisions, trades, Config(e), diag, sh.NextStep, orderCapable ? null : sh.WhyNoEntry ?? blocker, pnl);
    }

    static string Prot(string? s) => s switch { "Active" or "bestätigt" => "bestätigt", "Placed" or "gesendet" => "gesendet", "Canceled" or "Rejected" or "abgelehnt" => "abgelehnt", "geplant" => "geplant", _ => "-" };

    (DateTime Stamp, string? Text) _pulseInst;
    /// <summary>Installierte PULSE-DLL: entspricht sie dem Repo-Build, wird dessen Version (AdapterVersion im Quelltext) gemeldet,
    /// sonst nur „installiert, nicht der Repo-Build“. Nur lesend, Ergebnis je Dateistand zwischengespeichert.</summary>
    string? PulseInstalled()
    {
        try
        {
            var dll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ATAS", "Strategies", "FobPulseGuard.dll");
            if (!File.Exists(dll)) return null;
            var stamp = File.GetLastWriteTimeUtc(dll);
            if (_pulseInst.Stamp == stamp) return _pulseInst.Text;
            var build = Path.Combine(_repo, "research", "atas-pulse-guard", "out", "FobPulseGuard.dll");
            var src = Path.Combine(_repo, "research", "atas-pulse-guard", "Adapter", "FobPulseGuard.cs");
            static string H(string f) { using var fs = File.OpenRead(f); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fs)); }
            string? v = File.Exists(src) ? System.Text.RegularExpressions.Regex.Match(File.ReadAllText(src), "AdapterVersion\\s*=\\s*\"([^\"]+)\"").Groups[1].Value : null;
            string text = File.Exists(build) && H(build) == H(dll) && !string.IsNullOrEmpty(v) ? $"Adapter {v} – installiert" : "Adapter installiert – nicht der Repo-Build";
            _pulseInst = (stamp, text);
            return text;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    IEnumerable<CcDecision> ObserveEvents(JsonElement st, bool has)
    {
        string? run = has ? Str(st, "run") : null;
        if (run is null) yield break;
        string f = Path.Combine(_pulseRoot, "observe", "runs", run, "events.jsonl");
        foreach (var l in Tail(f, 300))
        {
            JsonElement ev;
            try { using var d = JsonDocument.Parse(l); ev = d.RootElement.Clone(); } catch (JsonException) { continue; }
            string type = Str(ev, "type") ?? "system";
            string kind = type switch { "signal" => "signal", "decision" => "block", "window" => "session", "arm" or "disarm" => "system", _ => "system" };
            yield return new(Str(ev, "t") ?? "", Str(ev, "mt"), PulseGuardShadow.Id, kind, "ATAS: " + (Str(ev, "text") ?? type), Str(ev, "side"), Dec(ev, "stop"), 1, "atas-observe", run);
        }
    }

    /// <summary>Sim-Trades aus dem PULSE-Kontojournal (&lt;root&gt;/&lt;hash&gt;/runs/*/events.jsonl, Fills mit Tag P5:&lt;Signal&gt;:E|S|T|X).</summary>
    IEnumerable<CcTrade> AccountTrades()
    {
        if (!Directory.Exists(_pulseRoot)) yield break;
        foreach (var acct in Directory.GetDirectories(_pulseRoot, "sim-*"))
        {
            var runs = Path.Combine(acct, "runs");
            if (!Directory.Exists(runs)) continue;
            foreach (var rd in Directory.GetDirectories(runs))
            {
                var fills = new Dictionary<string, List<JsonElement>>();
                var meta = new Dictionary<string, JsonElement>();
                foreach (var l in Tail(Path.Combine(rd, "events.jsonl"), int.MaxValue))
                {
                    JsonElement ev;
                    try { using var d = JsonDocument.Parse(l); ev = d.RootElement.Clone(); } catch (JsonException) { continue; }
                    string? sig = Str(ev, "sig");
                    if (Str(ev, "type") == "fill" && Str(ev, "tag") is { } tag && tag.StartsWith("P5:", StringComparison.Ordinal))
                    {
                        var parts = tag.Split(':'); if (parts.Length < 3) continue;
                        (fills.TryGetValue(parts[1], out var fl) ? fl : fills[parts[1]] = new()).Add(ev);
                    }
                    else if (sig is not null && Str(ev, "type") is "signal" or "entry-send") meta[sig] = ev;
                }
                foreach (var (sig, fl) in fills)
                {
                    var en = fl.Where(f => Str(f, "tag")!.EndsWith(":E", StringComparison.Ordinal)).ToList();
                    var ex = fl.Except(en).ToList();
                    if (en.Count == 0) continue;
                    int q = en.Sum(f => Int(f, "qty") ?? 0), qx = ex.Sum(f => Int(f, "qty") ?? 0);
                    decimal avg = en.Sum(f => (Dec(f, "px") ?? 0) * (Int(f, "qty") ?? 0)) / Math.Max(1, q);
                    decimal? avx = qx > 0 ? ex.Sum(f => (Dec(f, "px") ?? 0) * (Int(f, "qty") ?? 0)) / qx : null;
                    string side = Str(en[0], "side") ?? "Long"; int sg = side == "Long" ? 1 : -1;
                    decimal fees = fl.Sum(f => Dec(f, "fee") ?? 0);
                    decimal? gross = avx is decimal x && qx == q ? (x - avg) * sg * 2m * q : null;
                    meta.TryGetValue(sig, out var m);
                    decimal? stop = m.ValueKind == JsonValueKind.Object ? Dec(m, "stop") : null;
                    decimal? r = gross is decimal g && stop is decimal sp && Math.Abs(avg - sp) * 2m * q is var rk && rk > 0 ? Math.Round((g - fees) / rk, 2) : null;
                    yield return new(sig, PulseGuardShadow.Id, "atas-sim", Str(en[0], "day") ?? (Str(en[0], "t") ?? "").Split('T')[0], Str(en[0], "session"), side, q,
                        m.ValueKind == JsonValueKind.Object ? Str(m, "mt") ?? Str(m, "t") : null, Str(en[0], "t"), ex.Count > 0 ? Str(ex[^1], "t") : null,
                        m.ValueKind == JsonValueKind.Object ? Dec(m, "ref") : null, null, avg, avx, stop, m.ValueKind == JsonValueKind.Object ? Dec(m, "target") : null,
                        fees, gross, gross - fees, r, null, null, ex.Count > 0 ? Str(ex[^1], "fillKind") ?? Str(ex[^1], "tag") : null, m.ValueKind == JsonValueKind.Object ? Str(m, "kind") : null, null, "m1");
                }
            }
        }
    }

    // ======================================================================= P1 Short Only (eingefrorener Shadow)
    Built P1(JsonElement e, DateTimeOffset now)
    {
        ShadowReadiness? r; string? err;
        lock (_lk)
        {
            if (_p1Cache is { } c && (now - c.At).TotalSeconds < 60) { r = c.V; err = c.Err; }
            else
            {
                try { r = _ofv2()?.ShadowStatus(now); err = r is null ? "Orderflow-V2-Dienst nicht registriert" : null; } catch (Exception ex) { r = null; err = ex.Message; }
                _p1Cache = (now, r, err);
            }
        }
        if (r is null) return Plain(e, "ERROR", err ?? "unbekannt", true, null, new(), new() { new("Fehler", err ?? "-", "error") });
        bool p1Err = r.Error is not null;
        double? ingestAge = r.LastIngestUtc is { } li && DateTimeOffset.TryParse(li, Inv, DateTimeStyles.AssumeUniversal, out var t) ? Math.Round((now - t).TotalSeconds) : null;
        var layers = new List<CcLayer>
        {
            new("data.fresh", "Daten importiert", r.LastIngestUtc is null ? "no" : "yes", r.LastIngestUtc is null ? "noch kein Import" : $"letzter Import {r.LastIngestUtc}", "Forward-Register (eingefroren)", ingestAge),
            new("session.allows", "Auswertung", "n/a", "nach Sessionende aus Import – kein Live-Signal", "OrderflowV2 Shadow"),
            new("armed", "Scharf", "n/a", "Shadow – sendet nie Orders", "Registry"),
        };
        var conds = r.Technical.Concat(r.Data).Select((c, i) => new CcCondition($"p1.{i}", $"{c.Name} ({c.Kind})",
            c.State == ShadowDiag.Ok ? "PASSED" : c.State == ShadowDiag.Fail ? "FAILED" : c.State == ShadowDiag.NoData ? "UNKNOWN" : "NOT_APPLICABLE",
            c.Actual, c.Expected, "=", null, r.GeneratedUtc, "OrderflowV2 Shadow-Diagnose", c.State == ShadowDiag.Fail ? c.Actual : null, null, true, null)).ToList();
        var diag = new List<CcDiag>
        {
            new("Status", r.StatusText, r.Tone switch { "good" or "ok" => "ok", "bad" or "error" => "error", _ => "warn" }), new("Nächster Schritt", r.NextStep),
            new("Register-Einträge", r.LedgerEntries.ToString(Inv)), new("Vollständige Sessions", r.CompleteSessions.ToString(Inv)), new("Account-Tage", r.AccountDays.ToString(Inv)),
            new("Trades P0 / P1", $"{r.TradesP0} / {r.TradesP1}"), new("Letzter Import", r.LastIngestUtc ?? "-"), new("Shadow eingefroren seit", r.ShadowFreezeUtc),
            new("Zwischenauswertung erlaubt", r.InterimAllowed ? "ja" : "nein"), new("Entscheidung erlaubt", r.DecisionAllowed ? "ja" : "nein"),
        };
        diag.AddRange(r.Notes.Select(n => new CcDiag("Hinweis", n)));
        var s = new CcStrategySummary("p1-short-shadow", Str(e, "name")!, Str(e, "version") ?? "", Str(e, "instrument") ?? "MNQ", "shadow", Str(e, "origin") ?? "",
            p1Err ? "ERROR" : "SHADOW", r.StatusText, false, ingestAge, false, layers, null, null, null, null, r.TradesP1,
            conds.Count == 0 ? null : new CcPassed(conds.Count(c => c.State == "PASSED"), conds.Count), Detail("p1-short-shadow"));
        return new Built(s, Logic(e), conds, new(), null, new(), new(), Config(e), diag, r.NextStep, "Shadow – Auswertung nach Sessionende, keine Orders", new());
    }

    // ======================================================================= Research-Kandidaten (PULSE 24 u. a.)
    Built Research(JsonElement e, DateTimeOffset now)
    {
        var layers = new List<CcLayer> { new("armed", "Scharf", "n/a", "Research – deaktiviert, nicht installierbar", "Registry") };
        return Plain(e, "RESEARCH_ONLY", Str(e, "statusText") ?? "Research-Kandidat – nicht für Orders freigegeben", false, null, layers,
            new() { new("Status", Str(e, "statusText") ?? "Research") }, "research");
    }

    // ======================================================================= Vergleich (Trades je Strategie und Quelle, nie zusammengerechnet)
    public CcCompare Compare(DateTimeOffset now, string? from, string? to)
    {
        bool In(string? day) => day is not null && (from is null || string.CompareOrdinal(day, from) >= 0) && (to is null || string.CompareOrdinal(day, to) <= 0);
        var list = new List<CcCompareStrategy>();
        var built = BuildAll(now).ToDictionary(b => b.S.Id);
        // B/R0: Sim-Fills aus dem Journal
        if (built.TryGetValue("br0", out var b0))
        {
            var t = b0.Trades.Where(x => In(x.Day)).ToList();
            list.Add(new("br0", b0.S.Name, "atas-sim", "ticks", "ATAS-Simulator-Fills aus dem Demo-Journal (netto nach Gebührenannahme). Backtest-Referenz: docs/pulse24/PULSE24_RESULTS.md §6 (172 Trades 2026, +4.386 USD bei 1 Tick).",
                t.Select(x => x.Day).Distinct().OrderBy(x => x).ToList(), t));
        }
        // PULSE R5 Guard 125: Studie (Backtest, M1-Footprints) + Shadow heute
        if (built.TryGetValue(PulseGuardShadow.Id, out var bp))
        {
            var (bt, days, note) = PulseStudy(In);
            list.Add(new(PulseGuardShadow.Id, bp.S.Name + " · Studie", "backtest", "m1", note, days, bt));
            var sh = bp.Trades.Where(x => x.Source == "shadow" && In(x.Day)).ToList();
            list.Add(new(PulseGuardShadow.Id + ":shadow", bp.S.Name + " · Shadow", "shadow", "ticks", "Backend-Shadow auf Recorder-Ticks (Modell-Fills ±2 Ticks, 1 USD Roundturn); nur der laufende Handelstag",
                sh.Select(x => x.Day).Distinct().ToList(), sh));
            var sim = bp.Trades.Where(x => x.Source == "atas-sim" && In(x.Day)).ToList();
            list.Add(new(PulseGuardShadow.Id + ":sim", bp.S.Name + " · ATAS-Sim", "atas-sim", "m1", "Sim-Fills aus dem PULSE-Kontojournal", sim.Select(x => x.Day).Distinct().ToList(), sim));
        }
        if (built.TryGetValue("p1-short-shadow", out var p1))
            list.Add(new("p1-short-shadow", p1.S.Name, "shadow", "m1", "Shadow im eingefrorenen Forward-Register; Trades je Session im Register (keine Trade-Liste über diese Schnittstelle). Backtest-Referenz: 86 Trades 2026, +4.553 USD (1 Tick).",
                new(), new()));
        if (built.TryGetValue("pulse24", out var p24))
            list.Add(new("pulse24", p24.S.Name, "backtest", "m1", "Research, Tranche 1 ohne Edge (DEV PF Portfolio 0,76, alle Familien netto negativ) – Trades privat unter F:\\FOB-Alpha\\pulse24\\runs\\R1, nicht ausgeliefert.",
                new(), new()));
        return new CcCompare(Iso(now), list);
    }

    (List<CcTrade> Trades, List<string> Days, string Note) PulseStudy(Func<string?, bool> inRange)
    {
        string dir = PulseStudyDir ?? "";
        string f = Path.Combine(dir, "Guard-125-2.json");
        if (dir == "" || !File.Exists(f)) return (new(), new(), "Studienläufe nicht gefunden (CommandCenter:PulseStudyDir) – Kennzahlen siehe docs/PULSE_GUARD_ATAS.md");
        var trades = new List<CcTrade>();
        using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var d = JsonDocument.Parse(fs))
            foreach (var t in d.RootElement.EnumerateArray())
            {
                string day = Str(t, "Day") ?? ""; if (!inRange(day)) continue;
                var su = t.GetProperty("Setup"); int side = su.GetProperty("Side").GetInt32(); int q = t.GetProperty("Qty").GetInt32();
                decimal P(string k) => t.GetProperty(k).GetInt64() / 4m;
                decimal net = t.GetProperty("Net").GetDecimal(), fill = P("Fill"), stop = P("Stop");
                decimal risk = Math.Abs(fill - stop) * 2m * q;
                string Ts(long u) => Iso(DateTimeOffset.FromUnixTimeSeconds(u));
                trades.Add(new($"study-{t.GetProperty("Start").GetInt64()}", PulseGuardShadow.Id, "backtest", day, Str(t, "Session"), side > 0 ? "Long" : "Short", q,
                    Ts(su.GetProperty("Time").GetInt64()), Ts(t.GetProperty("Start").GetInt64()), Ts(t.GetProperty("End").GetInt64()), P("Open"), null, fill, P("Exit"), stop, P("Target"),
                    q * PulseSim.Risk.FeePerRoundturn, net + q * PulseSim.Risk.FeePerRoundturn, net, risk > 0 ? Math.Round(net / risk, 2) : null, null, null, Str(t, "Reason"),
                    "V " + (Str(su, "Why") ?? ""), null, "m1"));
            }
        var days = new List<string>();
        var df = Path.Combine(dir, "days.txt");
        if (File.Exists(df)) foreach (var l in File.ReadLines(df)) { var x = l.Trim(); if (x.Length == 10 && inRange(x)) days.Add(x); }
        return (trades, days, "R5-Studie Guard 125, 2 Ticks Slippage, 1 USD Roundturn, M1-Footprints Jan–Nov 2026 (206 Tage, bereits verwendete Forschungsdaten – kein Out-of-Sample)");
    }

    // ======================================================================= Infrastruktur + Session
    static CcLayer AtasLayer(DateTimeOffset now)
    {
        bool up = AtasRunning(out var started);
        return new("atas.process", "ATAS läuft", up ? "yes" : "no", up ? $"OFT.Platform seit {started:dd.MM. HH:mm}" : "kein ATAS-Prozess", "Windows-Prozessliste");
    }

    static bool AtasRunning(out DateTime started)
    {
        started = default;
        var ps = Process.GetProcessesByName("OFT.Platform");
        try
        {
            if (ps.Length == 0) return false;
            try { started = ps[0].StartTime; } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            return true;
        }
        finally { foreach (var p in ps) p.Dispose(); }
    }

    TickDbService.TickDbView? SafeTickDb(DateTimeOffset now) { try { return _tickDb.Get(now); } catch { return null; } }

    List<CcInfra> Infra(DateTimeOffset now, MarketHub.Stats hub, TickDbService.TickDbView? db)
    {
        var list = new List<CcInfra>();
        bool atas = AtasRunning(out var started);
        list.Add(new("atas", "ATAS", atas ? "ok" : "error", atas ? "läuft" : "aus", atas ? $"seit {started:dd.MM. HH:mm}" : null, null, "Windows-Prozessliste (OFT.Platform)"));
        JsonElement rec = db?.Recorder ?? default;
        double? recAge = db?.RecorderAgeSeconds is double ra ? Math.Max(0, Math.Round(ra, 1)) : null;   // Recorder-Uhr kann wenige Sekunden vorgehen
        string? liveLast = rec.ValueKind == JsonValueKind.Object && rec.TryGetProperty("live", out var lv) && lv.ValueKind == JsonValueKind.Object ? Str(lv, "lastUtc") : null;
        double? liveAge = liveLast is not null && DateTimeOffset.TryParse(liveLast, Inv, DateTimeStyles.AssumeUniversal, out var lt) ? Math.Max(0, Math.Round((now - lt).TotalSeconds, 1)) : null;
        list.Add(new("bridge", "ATAS-Bridge", liveAge is null ? "unknown" : liveAge <= 30 ? "ok" : liveAge <= 300 ? "warn" : "error",
            liveAge is null ? "kein Live-Tick" : $"letzter Live-Tick vor {FmtAge(liveAge)}", liveAge > 30 ? "ruhiger Markt oder Bridge unterbrochen" : null, liveAge, "recorder-status.json · live.lastUtc"));
        if (Watchdog?.Current(now) is { } wd)
            list.Add(new("recorder", "Tick-Recorder", wd.Overall switch { "ok" => "ok", "idle" => "off", "warn" => "warn", _ => "error" },
                $"{wd.RecorderVersion ?? "?"} · {wd.Headline}", string.Join(" · ", wd.Levels.Select(l => $"{l.N} {l.Label}: {l.State}")), recAge, "Recorder-Watchdog (6 Stufen, /api/cc/recorder)"));
        else
            list.Add(new("recorder", "Tick-Recorder", recAge is null ? "error" : recAge <= 30 ? "warn" : "error", recAge is null ? "kein Status" : $"{Str(rec, "version")} · meldet vor {FmtAge(recAge)} (nur Status, Datei ungeprüft)",
                db?.RecorderRoot, recAge, "recorder-status.json"));
        // Recorder schreibt frisch, aber der Hub sieht seit Minuten nichts: Live-Datei fehlt (Recorder 1.3.0 löscht sie beim Zusammenführen nach dem Nachladen)
        double? hubAge = hub.LastTickUtc is { } hl ? Math.Max(0, (now - hl).TotalSeconds) : null;
        if (liveAge is <= 30 && (hubAge is null || hubAge > 120))
            list.Add(new("market", "Marktdaten lesbar", "error", hubAge is null ? "keine Ticks lesbar" : $"letzter lesbarer Tick vor {FmtAge(Math.Round(hubAge.Value))}",
                "Recorder meldet frische Live-Ticks, die Live-Teildatei fehlt aber auf der Platte (bekannter Fehler Recorder 1.3.0: Merge nach dem Nachladen löscht die offene Datei – behoben in 1.3.1, Installation nur mit Freigabe)",
                hubAge, "Marktdaten-Hub vs. recorder-status.json"));
        list.Add(new("backend", "Backend", "ok", "läuft", $"Marktdaten-Hub: {hub.Seq:#,0} Ticks, {hub.Bars} Kerzen, {hub.Duplicates} Duplikate verworfen" + (hub.Backfilling ? " · lädt nach" : ""), 0, "dieser Prozess"));
        var br0 = _br0.Now(now);
        list.Add(new("simulator", "Konto", br0.AdapterReporting ? (br0.Mode?.StartsWith("ATAS-Simulator", StringComparison.Ordinal) == true ? "ok" : "warn") : "unknown",
            br0.AdapterReporting ? br0.Mode ?? "unbekannt" : "unbekannt (B/R0-Adapter meldet nicht)", br0.Account, null, "B/R0-Adapter (Kontoart, gehashte Kennung)"));
        string? front = rec.ValueKind == JsonValueKind.Object ? Str(rec, "frontContract") : null;
        bool mismatch = hub.Contract is not null && front is not null && hub.Contract != front || br0.AdapterReporting && br0.Contract is not null && hub.Contract is not null && br0.Contract != hub.Contract;
        list.Add(new("contract", "Kontrakt", hub.Contract is null ? "unknown" : mismatch ? "warn" : "ok", hub.Contract ?? front ?? "?",
            mismatch ? $"Abweichung: Hub {hub.Contract}, Recorder {front}, ATAS {br0.Contract}" : "Hub, Recorder und ATAS gleich", null, "CME-Rollkalender + Recorder + Adapter"));
        var sess = Session(now);
        list.Add(new("session", "Session", sess.Phase is "läuft" ? "ok" : sess.Phase is "Close-out" ? "warn" : "off", $"{sess.Name} · {sess.Phase}",
            sess.Next is { } nx ? $"nächste: {nx.Name} {nx.StartUtc}" : null, null, "Sessionplan (config/sessions)"));
        string? spaceText = db?.Space is { } sp ? sp.ToString() : null;
        string? level = rec.ValueKind == JsonValueKind.Object && rec.TryGetProperty("space", out var spj) && spj.ValueKind == JsonValueKind.Object ? Str(spj, "level") : null;
        string? text = rec.ValueKind == JsonValueKind.Object && rec.TryGetProperty("space", out var spt) && spt.ValueKind == JsonValueKind.Object ? Str(spt, "text") : null;
        list.Add(new("disk", "Speicher", level switch { "Ok" => "ok", null => "unknown", "Warn" or "Warning" => "warn", _ => "error" }, text ?? "unbekannt", db?.RecorderRoot, null, "recorder-status.json · space"));
        if (hub.Gaps.Count > 0)
            list.Add(new("gaps", "Datenlücken heute", "warn", $"{hub.Gaps.Count} Lücke(n) > 60 s", string.Join(", ", hub.Gaps.TakeLast(3).Select(g => $"{g.From:HH:mm:ss}–{g.To:HH:mm:ss}")), null, "Marktdaten-Hub"));
        return list;
    }

    public CcSession Session(DateTimeOffset now)
    {
        if (_plan is null) return new("unbekannt", "Pause", null, null, null, null);
        var st = _plan.StateAt(now);
        var cur = st.Current;
        var next = st.Next is { } n ? new CcNextSession(n.Label, Iso(n.StartUtc)) : null;
        if (cur is null) return new("keine Session", "Pause", null, null, null, next);
        return new(cur.Label, st.Phase switch { SessionPhase.Open => "läuft", SessionPhase.CloseOut => "Close-out", _ => "Pause" }, Iso(cur.StartUtc), Iso(cur.EndUtc), Iso(cur.CloseOutUtc), next);
    }

    // ======================================================================= Hilfen
    /// <summary>Liest höchstens die letzten <paramref name="max"/> Zeilen streamend (Datei darf vom Adapter gleichzeitig geschrieben werden).</summary>
    static IEnumerable<string> Tail(string path, int max)
    {
        if (!File.Exists(path)) return Array.Empty<string>();
        var q = new Queue<string>();
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            string? l;
            while ((l = sr.ReadLine()) is not null) { if (l.Length == 0) continue; q.Enqueue(l); if (q.Count > max) q.Dequeue(); }
        }
        catch (IOException) { }
        return q;
    }

    static string? Str(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static bool? Bool(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
    static decimal? Dec(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
    static double? Num(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    static int? Int(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
    static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Inv);
    static string NormIso(string? s) => s is not null && DateTimeOffset.TryParse(s, Inv, DateTimeStyles.AssumeUniversal, out var t) ? Iso(t) : s ?? "";
    static string FmtAge(double? s) => s is not double x ? "unbekannt" : x < 90 ? $"{x:0} s" : x < 5400 ? $"{x / 60:0} min" : x < 172800 ? $"{x / 3600:0.#} h" : $"{x / 86400:0.#} Tagen";
}
