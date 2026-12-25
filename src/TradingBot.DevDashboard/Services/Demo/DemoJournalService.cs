using System.Globalization;
using System.Text.Json;
using TradingBot.AtasDemo;

namespace TradingBot.DevDashboard.Services.Demo;

// Nur LESEN: Journal des ATAS-Demo-Adapters (%APPDATA%\FOB\atas-demo bzw. FOB_DEMO_JOURNAL). Keine Orders, keine ATAS-/Broker-Verbindung.

public sealed record DemoNow(string State, string Headline, string Why, bool AdapterReporting, string? StatusAgeText, string Feed, string FeedText,
    bool? Armed, bool? OrdersAllowed, IReadOnlyList<string> Blockers, string? Account, string? Mode, string? Contract, string? Strategy, string? StrategyVersion,
    string? AdapterVersion, string? RunId, JsonElement? Position, string? HaltReason, string JournalRoot, DemoInstall Install, string? LastTradeMarketUtc, string? UpdatedUtc,
    DemoChart? Chart = null, DemoToday? Today = null, DemoQuote? Quote = null);

/// <summary>Geld/Brief laut Adapter (ab 1.3.5): Quelle „Security“ (Alter unbekannt) oder „BBO-Ereignis“ mit Alter in ms. Null = Adapter meldet keine Kurse.</summary>
public sealed record DemoQuote(decimal? Bid, decimal? Ask, string? BidSource, string? AskSource, double? BidAgeMs, double? AskAgeMs, double? MaxAgeSeconds, double StatusAgeSeconds);

/// <summary>Chart-Prüfung des Adapters (Instrument, Zeitrahmen, Scale). Scale = Chart-Tick / Kontrakt-Tick (MNQ: 0,25 → 1; 1,00 → 4).</summary>
public sealed record DemoChart(bool Ok, IReadOnlyList<string> Blockers, string? Instrument, decimal? PhysicalTick, decimal? ChartTick, decimal? Scale,
    string? ChartType, string? TimeFrame, string? ExpectedInstrument, decimal? ExpectedTick,
    string? Contract = null, string? ExpectedContract = null, string? EngineContract = null);

/// <summary>Tagesergebnis aus dem Journal (nur ATAS-Demo-Fills; UTC-Kalendertag).</summary>
public sealed record DemoToday(string Day, int Signals, int Sent, int Blocked, int ClosedTrades, decimal NetUsd);

public sealed record DemoInstall(bool Installed, string StrategiesDir, string? Version, string? Git, string? BuiltUtc, string Note);

public sealed record DemoFillRow(string Kind, string Role, string Time, int Qty, decimal Price, decimal? Fee, string? FeeSource, string? Tag);

public sealed record DemoTradeRow(string RunId, string SignalId, string Kind, string Session, string Day, string Side, string DecidedAt, decimal Ref, decimal Stop,
    string Decision, IReadOnlyList<string> Blockers, string? SignalText,
    decimal? DemoEntry, decimal? DemoExit, int DemoQty, string? DemoExitReason, string? DemoExitTime, decimal? DemoPoints, decimal? DemoNetUsd, string? DemoFeeSource,
    decimal? ModelEntry, decimal? ModelExit, string? ModelExitReason, string? ModelSkip, decimal? ModelPoints, decimal? ModelNetUsd,
    bool HasTicks, bool HasBars, IReadOnlyList<DemoFillRow> Fills, bool TechnicalTest, string? Contract = null,
    decimal? ExpectedFill = null, string? ExpectedSource = null, string? QuoteText = null);

public sealed record DemoReplayBar(string T, decimal O, decimal H, decimal L, decimal C, decimal V);
public sealed record DemoReplayTick(long T, decimal P, decimal V, int S);
public sealed record DemoReplayEvent(long T, string Type, string Label, decimal? Px, decimal? Stop, decimal? Target, string? FillKind, string? Side);
public sealed record DemoReplay(DemoTradeRow Trade, string Resolution, string ResolutionText, long StartMs, long EndMs, IReadOnlyList<DemoReplayBar> Bars,
    IReadOnlyList<DemoReplayTick> Ticks, IReadOnlyList<DemoReplayEvent> Events, string DataRef);

public sealed class DemoJournalService
{
    private readonly string _root;
    private readonly string _repo;
    public DemoJournalService(string repoRoot, string? root = null)
    {
        _repo = repoRoot;
        _root = root ?? Environment.GetEnvironmentVariable("FOB_DEMO_JOURNAL") ?? DemoJournal.DefaultRoot;
    }
    public string Root => _root;
    public string RepoRoot => _repo;
    /// <summary>Getrennter Ordner für HISTORISCHE Beispiele (nie mit Demo-Trades vermischt).</summary>
    public string HistoryRoot => Path.Combine(_root, "historisch");
    private string RootOf(bool history) => history ? HistoryRoot : _root;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------------- Kosten aus config (keine hardcodierten Gebühren/Tickwerte) ----------------
    private (decimal PointValue, decimal FeePerSide, string FeeSource) Costs()
    {
        decimal pv = 2m, fee = 0m; string src = "keine Gebührendatei gefunden – 0 angesetzt";
        string? Pick(string dir, string stem) => new[] { $"{stem}.local.json", $"{stem}.json", $"{stem}.example.json" }.Select(n => Path.Combine(_repo, "config", dir, n)).FirstOrDefault(File.Exists);
        if (Pick("instruments", "mnq") is { } ip)
            using (var d = JsonDocument.Parse(File.ReadAllText(ip))) if (d.RootElement.TryGetProperty("pointValue", out var v)) pv = v.GetDecimal();
        if (Pick("fees", "amp-rithmic-mnq") is { } fp)
        {
            using var d = JsonDocument.Parse(File.ReadAllText(fp));
            foreach (var k in new[] { "commissionPerSide", "exchangeFeePerSide", "clearingFeePerSide", "routingFeePerSide", "nfaFeePerSide", "otherFeePerSide" })
                if (d.RootElement.TryGetProperty(k, out var v)) fee += v.GetDecimal();
            src = $"Annahme aus {Path.GetFileName(fp)} ({fee.ToString("0.00", Inv)} USD/Seite/Kontrakt)";
        }
        return (pv, fee, src);
    }

    // ---------------- Installation ----------------
    public DemoInstall Install()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ATAS", "Strategies");
        string dll = Path.Combine(dir, "FobBr0DemoStrategy.dll"), man = Path.Combine(dir, "FOB-Demo-lib", "install-manifest.json");
        if (!File.Exists(dll)) return new DemoInstall(false, dir, null, null, null, "Adapter nicht installiert (research/atas-demo-strategy/install.ps1).");
        string? v = null, g = null, b = null;
        try
        {
            using var d = JsonDocument.Parse(File.ReadAllText(man));
            v = d.RootElement.GetProperty("adapterVersion").GetString(); g = d.RootElement.GetProperty("git").GetString(); b = d.RootElement.GetProperty("builtUtc").GetString();
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException) { }
        return new DemoInstall(true, dir, v, g, b, "installiert");
    }

    /// <summary>Roher Adapter-Status (status.json) und sein Alter in Sekunden, oder null.</summary>
    public (JsonElement Status, double AgeSeconds)? RawStatus(DateTimeOffset now)
    {
        string p = Path.Combine(_root, "status.json");
        try
        {
            if (!File.Exists(p)) return null;
            using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var d = JsonDocument.Parse(fs);
            var st = d.RootElement.Clone();
            double age = st.TryGetProperty("updatedUtc", out var u) && u.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(u.GetString(), Inv, DateTimeStyles.AssumeUniversal, out var t)
                ? (now - t).TotalSeconds : double.MaxValue;
            return (st, age);
        }
        catch (Exception ex) when (ex is IOException or JsonException) { return null; }
    }

    // ---------------- Jetzt ----------------
    public DemoNow Now(DateTimeOffset now)
    {
        var inst = Install();
        string p = Path.Combine(_root, "status.json");
        if (!File.Exists(p))
            return new DemoNow("aus", "Bot ist nicht aktiv", inst.Installed ? "In ATAS ist die Strategie noch nicht auf einem Chart gestartet (kein Status vom Adapter)." : "Adapter ist nicht installiert.",
                false, null, "unbekannt", "Kein Feed-Status (Adapter meldet nicht)", null, null, Array.Empty<string>(), null, null, null, Br0NameOrNull(), null, null, null, null, null, _root, inst, null, null, null, TodayOf(now));
        JsonElement st;
        using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var d = JsonDocument.Parse(fs)) st = d.RootElement.Clone();
        string? S(string k) => st.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool? B(string k) => st.TryGetProperty(k, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
        var upd = S("updatedUtc") is { } u ? DateTimeOffset.Parse(u, Inv) : (DateTimeOffset?)null;
        double age = upd is { } x ? (now - x).TotalSeconds : double.MaxValue;
        bool reporting = age <= 30;
        string? lastTradeMarket = null, lastTradeWall = null; bool connected = false;
        if (st.TryGetProperty("feed", out var feed))
        {
            lastTradeWall = feed.TryGetProperty("lastTradeWallUtc", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
            lastTradeMarket = feed.TryGetProperty("lastTradeMarketUtc", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            connected = feed.TryGetProperty("connected", out var c) && c.ValueKind == JsonValueKind.True;
        }
        var blockers = st.TryGetProperty("blockers", out var bl) && bl.ValueKind == JsonValueKind.Array ? bl.EnumerateArray().Select(e => e.GetString() ?? "").ToList() : new List<string>();
        double tradeAge = lastTradeWall is { } lw ? (now - DateTimeOffset.Parse(lw, Inv)).TotalSeconds : double.MaxValue;
        // Feed lebt / unterbrochen / ruhig: unterscheidbar machen
        string feedState, feedText;
        if (!reporting) { feedState = "unbekannt"; feedText = $"Adapter meldet seit {Age(age)} nicht – ATAS geschlossen oder Strategie entfernt"; }
        else if (!connected) { feedState = "unterbrochen"; feedText = "Feed unterbrochen: ATAS meldet keine Verbindung"; }
        else if (tradeAge <= 30) { feedState = "lebt"; feedText = $"Feed lebt (letzter Trade vor {Age(tradeAge)})"; }
        else if (tradeAge <= 300) { feedState = "ruhig"; feedText = $"Verbunden, aber seit {Age(tradeAge)} kein Trade (ruhiger Markt oder Feed stockt)"; }
        else { feedState = "unterbrochen"; feedText = tradeAge == double.MaxValue ? "Verbunden, aber noch kein Trade empfangen" : $"Feed unterbrochen: seit {Age(tradeAge)} kein Trade"; }

        DemoChart? chart = null;
        if (st.TryGetProperty("chart", out var ch) && ch.ValueKind == JsonValueKind.Object)
        {
            string? CS(string k) => ch.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            decimal? CD(string k) => ch.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
            var cb = ch.TryGetProperty("blockers", out var cbl) && cbl.ValueKind == JsonValueKind.Array ? cbl.EnumerateArray().Select(e => e.GetString() ?? "").ToList() : new List<string>();
            chart = new DemoChart(cb.Count == 0, cb, CS("instrument"), CD("physicalTick"), CD("chartTick"), CD("scale"), CS("chartType"), CS("timeFrame"), CS("expectedInstrument"), CD("expectedTick"),
                CS("contract"), CS("expectedContract"), CS("engineContract"));
        }
        string state = !reporting ? "aus" : S("state") ?? "unbekannt";
        string head = state switch
        {
            "Position" => "Bot hält eine Demo-Position",
            "gesperrt" => "Bot ist gesperrt",
            "wartet" => feedState == "lebt" ? "Feed lebt, kein Signal – Bot wartet" : "Bot wartet – Feed prüfen",
            "nicht scharf" => "Bot rechnet mit, sendet aber keine Orders (nicht scharf)",
            "Einstieg läuft" => "Einstieg wird ausgeführt",
            "schließt" => "Position wird geschlossen",
            "aus" => "Bot meldet nicht",
            _ => state,
        };
        if (reporting && chart is { Ok: false }) head = "Chart passt nicht – Bot rechnet nicht und handelt nicht";
        string why = reporting && chart is { Ok: false } ? chart.Blockers[0] : state switch
        {
            "gesperrt" => S("haltReason") ?? "Sperre",
            "nicht scharf" => blockers.FirstOrDefault() ?? "nicht scharf",
            "aus" => $"Letzter Status vor {Age(age)}",
            _ => S("waiting") ?? "",
        };
        JsonElement? pos = st.TryGetProperty("position", out var pe) && pe.ValueKind == JsonValueKind.Object ? pe.Clone() : null;
        // Kontoart: ab Adapter 1.3.3 unter account.kind (abgeleitet + Herkunft account.kindSource); ältere Adapter schrieben accountKind auf oberster Ebene.
        string? kind = S("accountKind") ?? (st.TryGetProperty("account", out var acc) && acc.ValueKind == JsonValueKind.Object
            && acc.TryGetProperty("kind", out var ak) && ak.ValueKind == JsonValueKind.String ? ak.GetString() : null);
        string mode = kind == "Simulator" ? (B("ordersAllowed") == true ? "ATAS-Simulator · Orders erlaubt" : "ATAS-Simulator · keine Orders") : kind is null ? "Kontoart unbekannt · keine Orders" : $"Kontoart {kind} · keine Orders (nur Simulator erlaubt)";
        return new DemoNow(state, head, why, reporting, upd is null ? null : $"vor {Age(age)}", feedState, feedText, B("armed"), B("ordersAllowed"), blockers,
            S("simulatorId"), mode, S("contract"), S("strategy"), S("strategyVersion"), S("adapterVersion"), S("runId"), pos, S("haltReason"), _root, inst, lastTradeMarket, S("updatedUtc"), chart, TodayOf(now),
            QuoteOf(st, age));
    }

    private static DemoQuote? QuoteOf(JsonElement st, double statusAge)
    {
        if (!st.TryGetProperty("quote", out var q) || q.ValueKind != JsonValueKind.Object) return null;
        decimal? D(string k) => q.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;
        double? F(string k) => q.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
        string? S(string k) => q.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return new DemoQuote(D("bid"), D("ask"), S("bidSource"), S("askSource"), F("bidAgeMs"), F("askAgeMs"), F("maxAgeSeconds"), statusAge);
    }

    /// <summary>Heute (UTC-Tag): Signale, gesendete und gesperrte Einstiege, abgeschlossene Demo-Trades und deren Netto nach Gebühren.</summary>
    public DemoToday TodayOf(DateTimeOffset now)
    {
        string day = now.UtcDateTime.ToString("yyyy-MM-dd", Inv);
        var rows = Trades(false).Where(r => !r.TechnicalTest && r.DecidedAt.StartsWith(day, StringComparison.Ordinal)).ToList();
        var closed = rows.Where(r => r.DemoNetUsd is not null).ToList();
        return new DemoToday(day, rows.Count, rows.Count(r => r.Decision == "gesendet"), rows.Count(r => r.Decision.Contains("gesperrt")), closed.Count, closed.Sum(r => r.DemoNetUsd!.Value));
    }

    private static string? Br0NameOrNull() => TradingBot.Application.Strategies.Research.Br0Core.Name;

    private static string Age(double s) => s == double.MaxValue ? "unbekannt" : s < 90 ? $"{s:0} s" : s < 5400 ? $"{s / 60:0} min" : $"{s / 3600:0.#} h";

    // ---------------- Trades ----------------
    public IReadOnlyList<DemoTradeRow> Trades(bool history = false)
    {
        var runs = Path.Combine(RootOf(history), "runs");
        if (!Directory.Exists(runs)) return Array.Empty<DemoTradeRow>();
        var costs = Costs();
        var res = new List<DemoTradeRow>();
        foreach (var dir in Directory.EnumerateDirectories(runs))
        {
            string run = Path.GetFileName(dir);
            bool tech = File.Exists(Path.Combine(dir, "TECHNICAL-TEST"));
            bool hist = File.Exists(Path.Combine(dir, "HISTORICAL"));
            bool hasTicks = new FileInfo(Path.Combine(dir, "ticks.jsonl")) is { Exists: true, Length: > 0 };
            bool hasBars = new FileInfo(Path.Combine(dir, "bars.jsonl")) is { Exists: true, Length: > 0 };
            string? contract = RunContract(dir);   // Kontrakt des Laufs (run.json) – ein Lauf hat genau einen Kontrakt, Replay-Daten liegen im selben Ordner
            foreach (var g in DemoJournal.ReadEvents(dir).Where(e => e.Sig is not null).GroupBy(e => e.Sig!))
                if (Build(run, g.Key, g.ToList(), costs, hasTicks, hasBars, tech) is { } row0 && (row0 with { Contract = contract }) is var row) res.Add(hist ? row with { Decision = "HISTORISCH – keine Order, kein ATAS-Demo-Fill" } : row);
        }
        return res.OrderByDescending(r => r.DecidedAt).ToList();
    }

    private static DemoTradeRow? Build(string run, string sig, List<DemoEvent> ev, (decimal Pv, decimal Fee, string Src) costs, bool hasTicks, bool hasBars, bool tech)
    {
        var s = ev.FirstOrDefault(e => e.Type is "signal" or "history-signal");
        if (s is null) return null;
        bool lg = s.Side == "Long";
        int sign = lg ? 1 : -1;
        string decision = ev.Any(e => e.Type == "entry-send") ? "gesendet" : ev.Any(e => e.Type == "history-signal") ? "nicht gehandelt (Historie/Warm-up)" : ev.Any(e => e.Type == "signal-blocked") ? "nicht gehandelt (gesperrt)" : "offen";
        var blockers = ev.Where(e => e.Type == "signal-blocked").SelectMany(e => e.Blockers ?? Array.Empty<string>()).Distinct().ToList();
        var fills = ev.Where(e => e.Type == "fill" && e.FillKind == FillKinds.AtasDemo).ToList();
        var entryF = fills.Where(f => f.Tag?.EndsWith(":E", StringComparison.Ordinal) == true).ToList();
        var fixF = fills.Where(f => f.Tag?.EndsWith(":R", StringComparison.Ordinal) == true).ToList();   // Überfüllungs-Korrektur (Einstiegsrichtung)
        var exitF = fills.Except(entryF).Except(fixF).ToList();
        decimal? Avg(List<DemoEvent> fs) => fs.Sum(f => f.Qty ?? 0) is var q and > 0 ? fs.Sum(f => (f.Qty ?? 0) * (f.Px ?? 0)) / q : null;
        int qty = entryF.Sum(f => f.Qty ?? 0);
        decimal? de = Avg(entryF), dx = Avg(exitF);
        var exit = ev.LastOrDefault(e => e.Type == "exit");
        decimal? dPts = de is { } a && dx is { } b ? (b - a) * sign : null;
        bool feeReported = fills.Any(f => f.Fee is not null);
        decimal fees = feeReported ? fills.Sum(f => f.Fee ?? 0) : 2 * costs.Fee * qty;
        // Netto über tatsächliche Geldflüsse aller eigenen Fills (auch Überfüllung + Korrektur), nur wenn die eigene Position wieder 0 ist.
        int netQty = entryF.Sum(f => f.Qty ?? 0) + fixF.Sum(f => f.Qty ?? 0) - exitF.Sum(f => f.Qty ?? 0);
        decimal gross = entryF.Concat(fixF).Sum(f => -sign * (f.Qty ?? 0) * (f.Px ?? 0)) + exitF.Sum(f => sign * (f.Qty ?? 0) * (f.Px ?? 0));
        if (!feeReported) fees = costs.Fee * fills.Sum(f => f.Qty ?? 0);
        decimal? dNet = qty > 0 && exitF.Count > 0 && netQty == 0 ? gross * costs.Pv - fees : null;
        var quote = ev.FirstOrDefault(e => e.Type == "quote");   // ab Adapter 1.3.5: Geld/Brief + erwarteter Fill zum Signalzeitpunkt
        var mf = ev.FirstOrDefault(e => e.Type == "model-fill");
        var mx = ev.FirstOrDefault(e => e.Type == "model-exit");
        var ms = ev.FirstOrDefault(e => e.Type == "model-skip");
        decimal? mPts = mf?.Px is { } me && mx?.Px is { } mxx ? (mxx - me) * sign : null;
        int mq = mf?.Qty ?? 0;
        decimal? mNet = mPts is { } mp ? mp * costs.Pv * mq - 2 * costs.Fee * mq : null;
        var rows = new List<DemoFillRow>();
        foreach (var f in fills) rows.Add(new DemoFillRow(FillKinds.AtasDemo, entryF.Contains(f) ? "Einstieg" : "Ausstieg", f.Mt ?? f.T, f.Qty ?? 0, f.Px ?? 0, f.Fee, f.FeeSource, f.Tag));
        if (mf is not null) rows.Add(new DemoFillRow(FillKinds.Model, "Einstieg", mf.Mt ?? mf.T, mf.Qty ?? 0, mf.Px ?? 0, null, null, null));
        if (mx is not null) rows.Add(new DemoFillRow(FillKinds.Model, "Ausstieg", mx.Mt ?? mx.T, mx.Qty ?? 0, mx.Px ?? 0, null, null, null));
        return new DemoTradeRow(run, sig, s.Kind ?? "", s.Session ?? "", s.Day ?? "", s.Side ?? "", s.Mt ?? s.T, s.Ref ?? 0, s.Stop ?? 0, decision, blockers, s.Text,
            de, dx, qty, exit?.Reason, exit?.T, dPts, dNet is null ? null : Math.Round(dNet.Value, 2), qty == 0 ? null : feeReported ? "ATAS-Simulator (gemeldet)" : costs.Src,
            mf?.Px, mx?.Px, mx?.Reason, ms?.Reason, mPts, mNet is null ? null : Math.Round(mNet.Value, 2), hasTicks, hasBars, rows, tech || IsTech(s.Kind, sig),
            null, quote?.Px, quote?.Info?.GetValueOrDefault("expectedSource"), quote?.Text);
    }

    private static string? RunContract(string runDir)
    {
        try
        {
            var p = Path.Combine(runDir, "run.json");
            if (!File.Exists(p)) return null;
            using var d = JsonDocument.Parse(File.ReadAllText(p));
            foreach (var k in new[] { "contract", "Contract" })
                if (d.RootElement.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String) return v.GetString();
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return null;
    }

    /// <summary>Technischer Simulator-Test (Aktion im Adapter): nie B/R0, nie in Ergebnis/Statistik.</summary>
    public static bool IsTech(string? kind, string? sig) => kind == "TECH-TEST" || (sig?.StartsWith("TECH-", StringComparison.Ordinal) ?? false);

    // ---------------- Replay ----------------
    public DemoReplay Replay(string run, string sig, bool history = false)
    {
        if (run.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || run.Contains("..")) throw new ArgumentException("Ungültiger Lauf.");
        string dir = Path.Combine(RootOf(history), "runs", run);
        if (!Directory.Exists(dir)) throw new FileNotFoundException("Lauf nicht gefunden: " + run);
        var trade = Trades(history).FirstOrDefault(t => t.RunId == run && t.SignalId == sig) ?? throw new FileNotFoundException("Signal nicht im Journal: " + sig);
        var ev = DemoJournal.ReadEvents(dir).Where(e => e.Sig == sig).ToList();
        var decided = DateTimeOffset.Parse(trade.DecidedAt, Inv);
        var lastEv = ev.Select(e => DateTimeOffset.Parse(e.Mt ?? e.T, Inv)).DefaultIfEmpty(decided).Max();
        var start = decided.AddMinutes(-15);
        var end = (trade.DemoExitTime is { } x ? DateTimeOffset.Parse(x, Inv) : lastEv).AddMinutes(10);
        if (end < decided.AddMinutes(20)) end = decided.AddMinutes(20);
        var bars = new List<DemoReplayBar>();
        foreach (var l in DemoJournal.ReadLines(Path.Combine(dir, "bars.jsonl")))
        {
            using var d = JsonDocument.Parse(l);
            var r = d.RootElement;
            var t = DateTimeOffset.Parse(r.GetProperty("t").GetString()!, Inv);
            if (t < start || t >= end) continue;
            bars.Add(new DemoReplayBar(r.GetProperty("t").GetString()!, r.GetProperty("o").GetDecimal(), r.GetProperty("h").GetDecimal(), r.GetProperty("l").GetDecimal(), r.GetProperty("c").GetDecimal(), r.GetProperty("v").GetDecimal()));
        }
        var ticks = new List<DemoReplayTick>();
        foreach (var l in DemoJournal.ReadLines(Path.Combine(dir, "ticks.jsonl")))
        {
            using var d = JsonDocument.Parse(l);
            var r = d.RootElement;
            var t = DateTimeOffset.Parse(r.GetProperty("t").GetString()!, Inv);
            if (t < start || t >= end) continue;
            string side = r.GetProperty("d").GetString() ?? "-";
            ticks.Add(new DemoReplayTick(t.ToUnixTimeMilliseconds(), r.GetProperty("p").GetDecimal(), r.GetProperty("v").GetDecimal(), side == "B" ? 1 : side == "S" ? -1 : 0));
        }
        // Tick-Abdeckung: nur Tickreplay, wenn die Ticks den ganzen Zeitraum ab Signal−15 min tragen (sonst offen: nur Minutendaten).
        bool tickOk = ticks.Count > 0 && ticks[0].T <= start.AddMinutes(2).ToUnixTimeMilliseconds();
        var events = new List<DemoReplayEvent>();
        foreach (var e in ev)
        {
            long t = DateTimeOffset.Parse(e.Mt ?? e.T, Inv).ToUnixTimeMilliseconds();
            string? label = e.Type switch
            {
                "signal" or "history-signal" => $"Signal {e.Kind} {e.Side}",
                "entry-send" => "Order gesendet",
                "order-ack" => "ATAS bestätigt",
                "order-reject" => "abgelehnt: " + e.Reason,
                "fill" => $"{FillKinds.AtasDemo} {e.Qty} @ {e.Px?.ToString("0.00", Inv)}",
                "protect-send" => $"Schutz: Stop {e.Stop?.ToString("0.00", Inv)} / Ziel {e.Target?.ToString("0.00", Inv)}",
                "protect-change" => "Schutz geändert: " + e.Text,
                "model-fill" => $"{FillKinds.Model} {e.Px?.ToString("0.00", Inv)}",
                "model-exit" => $"{FillKinds.Model} Ausstieg {e.Px?.ToString("0.00", Inv)} ({e.Reason})",
                "model-skip" => "Modell: kein Trade – " + e.Reason,
                "exit" => "Ausstieg: " + e.Reason,
                "signal-blocked" => "nicht gehandelt: " + e.Reason,
                "closing" => "Schließen: " + e.Reason,
                _ => null,
            };
            if (label is null) continue;
            events.Add(new DemoReplayEvent(t, e.Type, label, e.Px ?? (e.Type is "signal" or "history-signal" ? e.Ref : null), e.Stop, e.Target, e.FillKind, e.Side));
        }
        events.Sort((a, b) => a.T.CompareTo(b.T));
        string res = tickOk ? "ticks" : bars.Count > 0 ? "minuten" : "keine";
        string resText = tickOk ? $"Tick für Tick ({ticks.Count} echte Trades aus dem Chart-Feed)" : bars.Count > 0
            ? "Nur Minutendaten: für diesen Zeitraum liegen keine vollständigen Ticks im Journal – Kerzen erscheinen je Minute ganz, nicht Tick für Tick."
            : "Keine Marktdaten im Journal für diesen Zeitraum.";
        return new DemoReplay(trade, res, resText, start.ToUnixTimeMilliseconds(), end.ToUnixTimeMilliseconds(), bars, tickOk ? ticks : Array.Empty<DemoReplayTick>(), events,
            $"Journal {run}: bars.jsonl/ticks.jsonl {start:yyyy-MM-dd HH:mm}–{end:HH:mm} UTC");
    }
}
