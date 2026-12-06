using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using TradingBot.Application.MarketState;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

// „Momentum am Preislevel“ auf den 448 Session-Tagen (Regeln vorab: docs/POI_MOMENTUM_RULES.md). Nur Simulation, keine Orders.

public sealed record PoiTradeRow(int ReactionId, string Session, string Day, string Side, string Setup, IReadOnlyList<string> PoiTypes, int Qty, string EntryUtc,
    decimal Entry, decimal InitialStop, decimal? Target, string ExitUtc, decimal Exit, string ExitReason, bool Ambiguous, decimal Gross, decimal Net, decimal RPoints,
    decimal MfePoints, decimal PlannedRisk, decimal FinalStop, string? TrailActiveUtc, IReadOnlyList<PoiStopChange> StopChanges);

public sealed record PoiCell(string Variant, string Plan, string Mode, string Session, string Setup, string Poi, int Sessions, int Touched, int Confirmed,
    SearchFigures Figures, decimal? NetPlus1Tick, int Blocked);

public sealed record PoiFilterComparison(string Variant, string Plan, string Session, int BaseTrades, int VariantTrades, decimal BaseNet, decimal VariantNet,
    decimal NetDiff, int AvoidedLosses, decimal AvoidedLossNet, int MissedWins, decimal MissedWinNet, int DataMissing, decimal DataMissingNet,
    decimal? BaseAvg, decimal? VariantAvg);

public sealed record PoiExitComparison(string Variant, string Session, int Pairs, decimal NetFixed, decimal NetTrail, decimal DdFixed, decimal DdTrail,
    decimal? PfFixed, decimal? PfTrail, decimal GivenBackFixed, decimal GivenBackTrail, int TrailBeyond2R, decimal TrailBeyond2RNet, decimal TrailBeyond2RExtra,
    int WinToLoss, decimal WinToLossNetDiff, int Helped, decimal HelpedSum, int Hurt, decimal HurtSum, IReadOnlyList<int> TopHelped, IReadOnlyList<int> TopHurt,
    decimal? AvgTrailR);

public sealed record PoiCoverage(string Type, string Label, string Group, string? BlockedReason, int London, int NewYork, int TotalLondon, int TotalNewYork,
    int Touched, int Reactions, int Confirmed, string? MissingExample);

public sealed record PoiTickPair(int ReactionId, string Direction, string Setup, IReadOnlyList<string> PoiTypes, string DecidedAt, string? Entry1mUtc, decimal? Entry1m,
    string? Entry4RxvUtc, decimal? Entry4Rxv, string? RxBar, decimal? NetFixed1m, decimal? NetFixed4Rxv, decimal? NetTrail1m, decimal? NetTrail4Rxv, string Note);

public sealed record PoiTickStudy(string SessionId, string Day, string CaptureId, string Scale, string Note, int Reactions, int Confirmed, IReadOnlyList<PoiTickPair> Pairs,
    IReadOnlyList<string> Unavailable);

public sealed record PoiSizingInfo(decimal RiskBudget, int MaxContracts, decimal? DailyLossLimit, decimal CostBufferPerContract, string Source);

public sealed record PoiRunResult(string RunId, string CreatedUtc, string RulesDoc, string DataNote, int Sessions, int London, int NewYork,
    decimal FeePerSide, decimal BaseSlippage, decimal RMultiple, PoiSizingInfo? Sizing, IReadOnlyList<PoiCoverage> Coverage, IReadOnlyList<PoiCell> Cells,
    IReadOnlyList<PoiFilterComparison> FilterComparisons, IReadOnlyList<PoiExitComparison> ExitComparisons, IReadOnlyList<string> Notes, int AbConflicts,
    IReadOnlyList<PoiReaction> Reactions, IReadOnlyDictionary<string, List<PoiTradeRow>> Independent, IReadOnlyDictionary<string, List<PoiTradeRow>> Sequential,
    IReadOnlyDictionary<string, List<PoiTradeRow>> SizedTrades, IReadOnlyDictionary<string, Dictionary<string, int>> SizedSkips, PoiTickStudy? TickStudy);

public sealed record PoiRunSummary(string RunId, string CreatedUtc, int Sessions, string Period, int Reactions, int Trades, decimal Net, int TradesTrail, decimal NetTrail);

public sealed class PoiMomentumService
{
    public const decimal RMultiple = 2m;
    public static readonly string[] Plans = { "fix2r", "trailing" };
    private readonly BacktestApiService _bt;
    private readonly TradingSessionSchedule _plan;
    private readonly string _candleDir, _freshDir, _footprintDir, _outDir, _captureRoot, _tickCache;
    private readonly decimal _zoneGrid;
    private readonly SemaphoreSlim _one = new(1, 1);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public PoiMomentumService(BacktestApiService bt, TradingSessionSchedule plan, string candleDir, string freshDir, string footprintDir, string outDir,
        string captureRoot, string tickCacheDir, int scale1m)
    {
        _bt = bt; _plan = plan; _candleDir = candleDir; _freshDir = freshDir; _footprintDir = footprintDir; _outDir = outDir; _captureRoot = captureRoot;
        _tickCache = tickCacheDir; _zoneGrid = 0.25m * (scale1m > 0 ? scale1m : 4);
    }

    public static string PlanLabel(string p) => p == "fix2r" ? "Initialstop + fest 2R" : "Trailing hinter bestätigtem Swing (ab +1R, ohne Ziel)";
    private static PoiExitPlan Plan(string p) => p == "fix2r" ? PoiExitPlan.Fixed2R : PoiExitPlan.TrailingSwing;

    public async Task<PoiRunResult> RunAsync(PoiSizing? sizing, string? sizingSource, CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein POI-Momentum-Lauf.");
        try { return await Task.Run(() => RunCore(sizing, sizingSource, ct), ct); }
        finally { _one.Release(); }
    }

    private sealed record SessionData(PlannedSessionWindow W, List<Candle> Bars);

    private async Task<PoiRunResult> RunCore(PoiSizing? sizing, string? sizingSource, CancellationToken ct)
    {
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        decimal tick = instrument.TickSize, pv = instrument.PointValue, bs = fee.EstimatedSlippageTicks;

        // ---- Sessions laden (448) ----
        var sessions = new List<SessionData>();
        foreach (var key in new[] { "London", "NewYork" })
        {
            var candles = new OhlcCsvImporter().ImportFile(Path.Combine(_candleDir, $"MNQ_1m_{key}.csv"), instrument.Symbol, 1).Candles;
            foreach (var g in candles.GroupBy(c => DateOnly.FromDateTime(c.OpenTime.UtcDateTime)))
            {
                var w = _plan.WindowsFor(g.Key).FirstOrDefault(x => x.Key == key);
                if (w is null) continue;
                var bars = g.Where(c => c.OpenTime >= w.StartUtc && c.OpenTime < w.EndUtc).OrderBy(c => c.OpenTime).ToList();
                if (bars.Count > 0) sessions.Add(new SessionData(w, bars));
            }
        }
        sessions.Sort((a, b) => a.W.StartUtc.CompareTo(b.W.StartUtc));
        var byKey = sessions.ToDictionary(s => (s.W.Key, s.W.Day));
        var volCache = new Dictionary<(string, DateOnly), IReadOnlyDictionary<decimal, decimal>?>();
        IReadOnlyDictionary<decimal, decimal>? Vol(string key, DateOnly day)
        {
            if (volCache.TryGetValue((key, day), out var v)) return v;
            var map = OrderflowVariantService.Load(Path.Combine(_footprintDir, $"{key}_{day:yyyy-MM-dd}.json.gz"));
            Dictionary<decimal, decimal>? res = null;
            if (map.Count > 0)
            {
                res = new Dictionary<decimal, decimal>();
                foreach (var m in map.Values) foreach (var (p, b, a, _) in m.Levels) res[p] = res.GetValueOrDefault(p) + a + b;
            }
            return volCache[(key, day)] = res;
        }
        PoiSessionData? Prev(string key, DateOnly day)
        {
            if (!byKey.TryGetValue((key, day), out var s)) return null;
            return new PoiSessionData(key, day, s.W.StartUtc, s.W.EndUtc, s.Bars.Max(b => b.High), s.Bars.Min(b => b.Low), Vol(key, day));
        }

        // ---- Reaktionen ----
        var det = new PoiReactionDetector(tick, _zoneGrid);
        var reactions = new List<PoiReaction>();
        var avail = PoiCatalog.Types.ToDictionary(t => t.Key, _ => (London: 0, NewYork: 0));
        var missingEx = new Dictionary<string, string>();
        var touchedBy = new Dictionary<(string Session, string Type), int>();
        int id = 0;
        foreach (var s in sessions)
        {
            ct.ThrowIfCancellationRequested();
            var day = s.W.Day;
            var pw = PrevWeekday(day);
            var prevL = s.W.Key == "London" ? Prev("London", pw) : Prev("London", day);
            var prevN = Prev("NewYork", pw);
            var (levels, missing) = PoiCatalog.StaticLevels(prevL, prevN, tick, _zoneGrid);
            foreach (var t in PoiCatalog.Types)
            {
                bool ok = t.Key is "hvn" or "vwap" ? true : !missing.ContainsKey(t.Key) && t.BlockedReason is null;
                if (ok) avail[t.Key] = s.W.Key == "London" ? (avail[t.Key].London + 1, avail[t.Key].NewYork) : (avail[t.Key].London, avail[t.Key].NewYork + 1);
                else if (missing.TryGetValue(t.Key, out var why)) missingEx.TryAdd(t.Key, $"{(s.W.Key == "London" ? "London" : "New York")} {day:dd.MM.}: {why}");
            }
            var fp = OrderflowVariantService.Load(Path.Combine(_footprintDir, $"{s.W.Key}_{day:yyyy-MM-dd}.json.gz"));
            var before = det.TouchedByType.ToDictionary(kv => kv.Key, kv => kv.Value);
            foreach (var r in det.Run(s.W, s.Bars, t => fp.GetValueOrDefault(t), levels)) { r.Id = ++id; reactions.Add(r); }
            foreach (var (k, v) in det.TouchedByType)
                touchedBy[(s.W.Key, k)] = touchedBy.GetValueOrDefault((s.W.Key, k)) + v - before.GetValueOrDefault(k);
        }

        // ---- Simulation ----
        var sessByKey = sessions.ToDictionary(s => s.W.Id);
        var confirmed = reactions.Where(r => r.Status == "bestätigt").ToList();
        PoiSimEntry Entry(PoiReaction r) => new(r.Id, r.Direction == "Long", r.Stop, r.DecidedAt, r.BarClose, r.Day);
        var rById = reactions.ToDictionary(r => r.Id);
        PoiTradeRow Row(PoiSimTrade t) { var r = rById[t.EntryId]; return ToRow(r, t); }

        var independent = new Dictionary<string, List<PoiTradeRow>>();     // plan → Trades (Basis-Slippage)
        var indepSlip = new Dictionary<string, Dictionary<int, decimal>>(); // plan → Reaktion → Netto (+1 Tick)
        foreach (var p in Plans)
            foreach (var slip in new[] { bs, bs + 1 })
            {
                var sim = new PoiTradeSimulator(tick, pv, feeSide, slip, RMultiple);
                var rows = new List<PoiTradeRow>();
                foreach (var r in confirmed)
                {
                    var s = sessByKey[r.SessionId];
                    if (sim.RunOne(s.Bars, s.W.CloseOutUtc, Entry(r), Plan(p), out _) is { } t) rows.Add(Row(t));
                }
                if (slip == bs) independent[p] = rows; else indepSlip[p] = rows.ToDictionary(x => x.ReactionId, x => x.Net);
            }

        var sequential = new Dictionary<string, List<PoiTradeRow>>();
        var seqSlip = new Dictionary<string, List<PoiTradeRow>>();
        var seqSkips = new Dictionary<string, int>();
        var sized = new Dictionary<string, List<PoiTradeRow>>();
        var sizedSkips = new Dictionary<string, Dictionary<string, int>>();
        foreach (var v in PoiReactionDetector.VariantIds)
        {
            var take = confirmed.Where(r => r.Variants[v] == "ja").GroupBy(r => r.SessionId).ToDictionary(g => g.Key, g => g.Select(Entry).ToList());
            IEnumerable<PoiSimSession> Sess() => sessions.Select(s => new PoiSimSession(s.Bars, s.W.CloseOutUtc, take.GetValueOrDefault(s.W.Id) ?? new List<PoiSimEntry>()));
            foreach (var p in Plans)
            {
                var (tr, sk) = new PoiTradeSimulator(tick, pv, feeSide, bs, RMultiple).RunSequential(Sess(), Plan(p));
                sequential[$"{v}|{p}"] = tr.Select(Row).ToList();
                seqSkips[$"{v}|{p}"] = sk.Count(x => x.Reason == "Position offen");
                seqSlip[$"{v}|{p}"] = new PoiTradeSimulator(tick, pv, feeSide, bs + 1, RMultiple).RunSequential(Sess(), Plan(p)).Trades.Select(Row).ToList();
                if (sizing is not null)
                {
                    var (st, ss) = new PoiTradeSimulator(tick, pv, feeSide, bs, RMultiple).RunSequential(Sess(), Plan(p), sizing);
                    sized[$"{v}|{p}"] = st.Select(Row).ToList();
                    sizedSkips[$"{v}|{p}"] = ss.GroupBy(x => x.Reason.StartsWith("1 MNQ", StringComparison.Ordinal) ? "1 MNQ passt nicht ins Budget" : x.Reason).ToDictionary(g => g.Key, g => g.Count());
                }
            }
        }

        // ---- Kennzahlen je Variante × Exit × Modus × Session × Setup × POI-Typ ----
        var types = PoiCatalog.Types.Where(t => t.BlockedReason is null).Select(t => t.Key).ToList();
        int nL = sessions.Count(s => s.W.Key == "London"), nN = sessions.Count(s => s.W.Key == "NewYork");
        var cells = new List<PoiCell>();
        foreach (var v in PoiReactionDetector.VariantIds)
            foreach (var p in Plans)
                foreach (var mode in new[] { "paarweise", "realistisch" })
                {
                    var ok = confirmed.Where(r => r.Variants[v] == "ja").Select(r => r.Id).ToHashSet();
                    var trades = mode == "paarweise" ? independent[p].Where(t => ok.Contains(t.ReactionId)).ToList() : sequential[$"{v}|{p}"];
                    var slipNet = mode == "paarweise" ? indepSlip[p] : null;
                    var slipTrades = mode == "realistisch" ? seqSlip[$"{v}|{p}"] : null;
                    foreach (var sess in new[] { "London", "NewYork", "Beide" })
                        foreach (var setup in new[] { "alle", "A", "B" })
                            foreach (var poi in types.Prepend("alle"))
                            {
                                bool M(string s0, string su, IReadOnlyList<string> pt) => (sess == "Beide" || s0 == sess) && (setup == "alle" || su == setup) && (poi == "alle" || pt.Contains(poi));
                                var tr = trades.Where(t => M(t.Session, t.Setup, t.PoiTypes)).ToList();
                                int nSess = poi == "alle" ? (sess == "London" ? nL : sess == "NewYork" ? nN : nL + nN)
                                    : sess == "London" ? avail[poi].London : sess == "NewYork" ? avail[poi].NewYork : avail[poi].London + avail[poi].NewYork;
                                int touched = touchedBy.Where(kv => (sess == "Beide" || kv.Key.Session == sess) && (poi == "alle" || kv.Key.Type == poi)).Sum(kv => kv.Value);
                                int conf = confirmed.Count(r => ok.Contains(r.Id) && M(r.Session, r.Setup, r.Hits.Select(h => h.Type).Distinct().ToList()));
                                decimal? plus1 = slipNet is not null ? tr.Sum(t => slipNet.GetValueOrDefault(t.ReactionId, t.Net))
                                    : slipTrades?.Where(t => M(t.Session, t.Setup, t.PoiTypes)).Sum(t => t.Net);
                                int blocked = mode == "realistisch" && sess == "Beide" && setup == "alle" && poi == "alle" ? seqSkips[$"{v}|{p}"] : 0;
                                cells.Add(new PoiCell(v, p, mode, sess, setup, poi, nSess, touched, conf, Fig(tr, nSess), plus1, blocked));
                            }
                }

        // ---- Momentum/VWAP gegen die Preisreaktion (paarweise, dieselben Reaktionen) ----
        var fcomps = new List<PoiFilterComparison>();
        foreach (var v in PoiReactionDetector.VariantIds.Where(x => x != "preis"))
            foreach (var p in Plans)
                foreach (var sess in new[] { "London", "NewYork", "Beide" })
                {
                    var baseT = independent[p].Where(t => sess == "Beide" || t.Session == sess).ToList();
                    var inV = baseT.Where(t => rById[t.ReactionId].Variants[v] == "ja").ToList();
                    var no = baseT.Where(t => rById[t.ReactionId].Variants[v] == "nein").ToList();
                    var miss = baseT.Where(t => rById[t.ReactionId].Variants[v] == "daten-fehlen").ToList();
                    fcomps.Add(new PoiFilterComparison(v, p, sess, baseT.Count, inV.Count, baseT.Sum(t => t.Net), inV.Sum(t => t.Net), inV.Sum(t => t.Net) - baseT.Sum(t => t.Net),
                        no.Count(t => t.Net < 0), no.Where(t => t.Net < 0).Sum(t => t.Net), no.Count(t => t.Net > 0), no.Where(t => t.Net > 0).Sum(t => t.Net),
                        miss.Count, miss.Sum(t => t.Net), baseT.Count > 0 ? Math.Round(baseT.Average(t => t.Net), 2) : null, inV.Count > 0 ? Math.Round(inV.Average(t => t.Net), 2) : null));
                }

        // ---- Trailing gegen fest 2R (paarweise, identische Einstiege) ----
        var xcomps = new List<PoiExitComparison>();
        foreach (var v in PoiReactionDetector.VariantIds)
            foreach (var sess in new[] { "London", "NewYork", "Beide" })
            {
                var fx = independent["fix2r"].Where(t => rById[t.ReactionId].Variants[v] == "ja" && (sess == "Beide" || t.Session == sess)).ToDictionary(t => t.ReactionId);
                var tl = independent["trailing"].Where(t => fx.ContainsKey(t.ReactionId)).ToDictionary(t => t.ReactionId);
                var pairs = fx.Keys.Where(tl.ContainsKey).OrderBy(k => fx[k].EntryUtc, StringComparer.Ordinal).ToList();
                var fxL = pairs.Select(k => fx[k]).ToList(); var tlL = pairs.Select(k => tl[k]).ToList();
                var ff = Fig(fxL, 0); var tf = Fig(tlL, 0);
                decimal Given(PoiTradeRow t) => (t.MfePoints - (t.Exit - t.Entry) * (t.Side == "Long" ? 1 : -1)) * pv * t.Qty;
                var beyond = pairs.Where(k => tl[k].RPoints > 0 && (tl[k].Exit - tl[k].Entry) * (tl[k].Side == "Long" ? 1 : -1) > RMultiple * tl[k].RPoints).ToList();
                var w2l = pairs.Where(k => fx[k].Net > 0 && tl[k].Net < 0).ToList();
                var diff = pairs.Select(k => (k, d: tl[k].Net - fx[k].Net)).ToList();
                var rs = tlL.Where(t => t.RPoints > 0).Select(t => (t.Exit - t.Entry) * (t.Side == "Long" ? 1 : -1) / t.RPoints).ToList();
                xcomps.Add(new PoiExitComparison(v, sess, pairs.Count, ff.Net, tf.Net, ff.MaxDrawdown, tf.MaxDrawdown, ff.ProfitFactor, tf.ProfitFactor,
                    Math.Round(fxL.Sum(Given), 2), Math.Round(tlL.Sum(Given), 2), beyond.Count, beyond.Sum(k => tl[k].Net), beyond.Sum(k => tl[k].Net - fx[k].Net),
                    w2l.Count, w2l.Sum(k => tl[k].Net - fx[k].Net), diff.Count(x => x.d > 0), diff.Where(x => x.d > 0).Sum(x => x.d), diff.Count(x => x.d < 0), diff.Where(x => x.d < 0).Sum(x => x.d),
                    diff.Where(x => x.d > 0).OrderByDescending(x => x.d).Take(5).Select(x => x.k).ToList(), diff.Where(x => x.d < 0).OrderBy(x => x.d).Take(5).Select(x => x.k).ToList(),
                    rs.Count > 0 ? Math.Round(rs.Average(), 2) : null));
            }

        // ---- Abdeckung je POI-Typ ----
        var coverage = PoiCatalog.Types.Select(t => new PoiCoverage(t.Key, t.Label, t.Group, t.BlockedReason, avail[t.Key].London, avail[t.Key].NewYork, nL, nN,
            touchedBy.Where(kv => kv.Key.Type == t.Key).Sum(kv => kv.Value), reactions.Count(r => r.Hits.Any(h => h.Type == t.Key)),
            confirmed.Count(r => r.Hits.Any(h => h.Type == t.Key)), missingEx.GetValueOrDefault(t.Key))).ToList();

        // ---- 4RxV auf echten Ticks (London 03.12.) ----
        PoiTickStudy? tickStudy = null;
        try { tickStudy = TickStudy(instrument, feeSide, bs, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { tickStudy = new PoiTickStudy("", "", "", "", "Tick-Studie fehlgeschlagen: " + ex.Message, 0, 0, Array.Empty<PoiTickPair>(), Array.Empty<string>()); }

        var res = new PoiRunResult($"poi-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}", Iso(DateTimeOffset.UtcNow), "docs/POI_MOMENTUM_RULES.md",
            "1m-OHLC (Collections) und Original-1m-Footprint (Bid/Ask je Rohpreis); Signal am 1m-Schluss, Fill am OPEN der nächsten 1m-Kerze. Keine Tick-Reihenfolge aus Footprints.",
            sessions.Count, nL, nN, feeSide, bs, RMultiple,
            sizing is null ? null : new PoiSizingInfo(sizing.RiskBudget, sizing.MaxContracts, sizing.DailyLossLimit, new PoiTradeSimulator(tick, pv, feeSide, bs).CostBufferPerContract, sizingSource ?? "im Lauf eingestellt"),
            coverage, cells, fcomps, xcomps,
            new[]
            {
                "Jan.–Nov. (448 Sessions) ist bekannte Forschungshistorie – kein frischer Holdout.",
                "Vortageshoch/-tief und Vortagsprofil: gesperrt (keine Quelle für den vollständigen Globex-Tag). Session-Levels heißen ausdrücklich London/NY.",
                "Supertrend: nicht verfügbar (Nachbau fehlt) – in keiner Variante verwendet.",
                "Ein Trade zählt bei jedem POI-Typ, den er getroffen hat; Summen „alle“ zählen ihn einmal.",
                "Paarweise = jede bestätigte Reaktion unabhängig (Exit-Wirkung); realistisch = höchstens eine offene Position.",
                "Stop vor Ziel, wenn eine Kerze beide berührt (konservativ, wie die Engine).",
            }, det.AbConflicts, reactions, independent, sequential, sized, sizedSkips, tickStudy);
        Directory.CreateDirectory(_outDir);
        await using (var f = File.Create(Path.Combine(_outDir, res.RunId + ".json")))
            await JsonSerializer.SerializeAsync(f, res, Json, ct);
        _cache = null;
        return res;
    }

    private static DateOnly PrevWeekday(DateOnly d)
    {
        var p = d.AddDays(-1);
        while (p.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) p = p.AddDays(-1);
        return p;
    }

    private static PoiTradeRow ToRow(PoiReaction r, PoiSimTrade t) => new(r.Id, r.Session, r.Day, r.Direction, r.Setup, r.Hits.Select(h => h.Type).Distinct().ToList(),
        t.Qty, Iso(t.EntryUtc), t.Entry, t.InitialStop, t.Target, Iso(t.ExitUtc), t.Exit, t.ExitReason, t.Ambiguous, t.Gross, t.Net, t.RPoints, t.MfePoints,
        Math.Round(t.PlannedRisk, 2), t.FinalStop, t.TrailActiveUtc is { } a ? Iso(a) : null, t.StopChanges);

    private static SearchFigures Fig(IReadOnlyList<PoiTradeRow> t, int days) => StrategySearchService.Figures(
        t.OrderBy(x => x.EntryUtc, StringComparer.Ordinal).Select((x, i) => new SearchTrade(i, x.Day, x.Side, x.EntryUtc, x.Entry, x.ExitUtc, x.Exit, x.InitialStop, x.Target ?? 0, x.Net, x.ExitReason, x.Ambiguous)).ToList(), days, 0);

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv);

    // ================================ 4RxV auf echten Ticks ================================
    private PoiTickStudy TickStudy(InstrumentProfile instrument, decimal feeSide, decimal slipTicks, CancellationToken ct)
    {
        var inv = TickSessionInventory.Build(_captureRoot, _tickCache, _plan, instrument.TickSize);
        var ts = inv.Sessions.FirstOrDefault(s => s.Status == TickSessionInventory.Suitable);
        if (ts is null) return new PoiTickStudy("", "", "", "", "Keine geeignete Tick-Session im Bestand.", 0, 0, Array.Empty<PoiTickPair>(), Array.Empty<string>());
        var day = DateOnly.ParseExact(ts.Day, "yyyy-MM-dd", Inv);
        var w = _plan.WindowsFor(day).First(x => x.Key == ts.Key);
        int scale = ts.Key == "London" ? 2 : 4;
        decimal tick = instrument.TickSize, slip = slipTicks * tick, pv = instrument.PointValue;
        var from = ts.CoverageFromUtc is { } cf ? DateTimeOffset.Parse(cf, Inv) : w.StartUtc.AddMinutes(-30);
        var ticks = TickSessionInventory.LoadTicks(_captureRoot, ts.CaptureId, ts.SourceFile, from, w.EndUtc, "MNQ");
        ct.ThrowIfCancellationRequested();

        // 1m-Kerzen + Footprint (Rohpreise) der Session aus den echten Trades
        var bars = new List<Candle>(); var fps = new Dictionary<DateTimeOffset, MinuteFootprint>();
        foreach (var g in ticks.Where(t => t.Timestamp >= w.StartUtc && t.Timestamp < w.EndUtc).GroupBy(t => new DateTimeOffset(t.Timestamp.UtcTicks - t.Timestamp.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero)))
        {
            var l = g.ToList();
            bars.Add(new Candle { Symbol = "MNQ", OpenTime = g.Key, CloseTime = g.Key.AddMinutes(1), Open = l[0].Price, High = l.Max(x => x.Price), Low = l.Min(x => x.Price), Close = l[^1].Price, Volume = l.Sum(x => x.Volume) });
            var lv = l.GroupBy(x => x.Price).Select(p => (p.Key, p.Where(x => x.Aggressor == AggressorSide.Sell).Sum(x => x.Volume), p.Where(x => x.Aggressor == AggressorSide.Buy).Sum(x => x.Volume), p.Count())).ToList();
            fps[g.Key] = new MinuteFootprint(lv.Sum(x => x.Item3), lv.Sum(x => x.Item2), lv);
        }
        bars.Sort((a, b) => a.OpenTime.CompareTo(b.OpenTime));

        // Vorherige Sessions (02.12.) aus candles-fresh (1m-Rohpreise, ohne Footprint)
        PoiSessionData? Fresh(string key, DateOnly d)
        {
            var p = Path.Combine(_freshDir, $"MNQ_1m_{key}.csv");
            if (!File.Exists(p)) return null;
            var ww = _plan.WindowsFor(d).FirstOrDefault(x => x.Key == key);
            if (ww is null) return null;
            var cs = new OhlcCsvImporter().ImportFile(p, "MNQ", 1).Candles.Where(c => c.OpenTime >= ww.StartUtc && c.OpenTime < ww.EndUtc).ToList();
            return cs.Count < 0.95 * (ww.EndUtc - ww.StartUtc).TotalMinutes ? null : new PoiSessionData(key, d, ww.StartUtc, ww.EndUtc, cs.Max(c => c.High), cs.Min(c => c.Low), null);
        }
        var pw = PrevWeekday(day);
        var (levels, missing) = PoiCatalog.StaticLevels(w.Key == "London" ? Fresh("London", pw) : Fresh("London", day), Fresh("NewYork", pw), tick, _zoneGrid);
        var det = new PoiReactionDetector(tick, _zoneGrid);
        var rx = det.Run(w, bars, t => fps.GetValueOrDefault(t), levels);
        int rid = 900_000;
        foreach (var r in rx) r.Id = ++rid;

        // 4RxV (Periode 4, Session-Scale) über den ganzen Vorlauf, damit die Kette eingeschwungen ist
        var rb = new RangeXvBarBuilder("4RxV", 4, tick, scale);
        var closedRx = new List<(FlowBar Bar, int ClosingTrade)>();
        for (int i = 0; i < ticks.Count; i++)
            if (rb.OnEvent(i, ticks[i]) is { } cb) closedRx.Add((cb, i));

        var pairs = new List<PoiTickPair>();
        foreach (var r in rx.Where(r => r.Status == "bestätigt"))
        {
            bool L = r.Direction == "Long";
            int i1 = ticks.FindIndex(t => t.Timestamp >= r.DecidedAt);
            var rxHit = closedRx.FirstOrDefault(c => c.Bar.ClosedAtTime > r.DecidedAt && c.Bar.ClosedAtTime <= r.DecidedAt.AddMinutes(1)
                && (L ? c.Bar.Close > c.Bar.Open && c.Bar.Delta > 0 : c.Bar.Close < c.Bar.Open && c.Bar.Delta < 0));
            int i4 = rxHit.Bar is null ? -1 : rxHit.ClosingTrade + 1 < ticks.Count ? rxHit.ClosingTrade + 1 : -1;
            decimal? n1f = null, n4f = null, n1t = null, n4t = null;
            if (i1 >= 0) { n1f = TickExit(i1, PoiExitPlan.Fixed2R); n1t = TickExit(i1, PoiExitPlan.TrailingSwing); }
            if (i4 >= 0) { n4f = TickExit(i4, PoiExitPlan.Fixed2R); n4t = TickExit(i4, PoiExitPlan.TrailingSwing); }
            pairs.Add(new PoiTickPair(r.Id, r.Direction, r.Setup, r.Hits.Select(h => h.Type).Distinct().ToList(), Iso(r.DecidedAt),
                i1 >= 0 ? IsoMs(ticks[i1].Timestamp) : null, i1 >= 0 ? (L ? ticks[i1].Price + slip : ticks[i1].Price - slip) : null,
                i4 >= 0 ? IsoMs(ticks[i4].Timestamp) : null, i4 >= 0 ? (L ? ticks[i4].Price + slip : ticks[i4].Price - slip) : null,
                rxHit.Bar is { } b ? $"4RxV #{b.Index} O {b.Open} S {b.Close} Δ {b.Delta} geschlossen {IsoMs(b.ClosedAtTime!.Value)}" : null,
                n1f, n4f, n1t, n4t, rxHit.Bar is null ? "Kein 4RxV-Trigger bis zum Schluss der nächsten 1m-Kerze – im 4RxV-Weg kein Trade." : "beide Einstiege gefüllt"));

            decimal? TickExit(int ie, PoiExitPlan plan)
            {
                decimal fill = L ? ticks[ie].Price + slip : ticks[ie].Price - slip, stop = r.Stop;
                if (L ? stop >= fill : stop <= fill) return null;
                decimal rr = Math.Abs(fill - stop);
                decimal? target = plan == PoiExitPlan.Fixed2R ? Math.Round((L ? fill + 2 * rr : fill - 2 * rr) / tick, MidpointRounding.AwayFromZero) * tick : null;
                decimal mfe = 0; bool active = false; decimal? next = null;
                var mins = new List<(decimal H, decimal Lo, DateTimeOffset Open)>();
                DateTimeOffset minute = new(ticks[ie].Timestamp.UtcTicks - ticks[ie].Timestamp.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero);
                decimal mh = decimal.MinValue, ml = decimal.MaxValue;
                // Vorkerzen (für die Swing-Prüfung j−1, j−2)
                foreach (var b0 in bars.Where(b => b.OpenTime < minute).TakeLast(2)) mins.Add((b0.High, b0.Low, b0.OpenTime));
                int entryMin = mins.Count;
                for (int k = ie; k < ticks.Count; k++)
                {
                    var t = ticks[k];
                    if (t.Timestamp >= w.CloseOutUtc) return Net(L ? t.Price - slip : t.Price + slip);
                    var m = new DateTimeOffset(t.Timestamp.UtcTicks - t.Timestamp.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero);
                    if (m != minute)
                    {
                        // Minute geschlossen: Aktivierung und Swing nur am Schluss, wirksam ab dem nächsten Trade
                        mins.Add((mh, ml, minute));
                        if (next is { } ns) { stop = ns; next = null; }
                        if (plan == PoiExitPlan.TrailingSwing)
                        {
                            if (!active && mfe >= rr) active = true;
                            int j = mins.Count - 3;
                            if (active && j >= entryMin && j - 2 >= 0)
                            {
                                bool sw = L ? mins[j].Lo < mins[j - 1].Lo && mins[j].Lo < mins[j - 2].Lo && mins[j].Lo <= mins[j + 1].Lo && mins[j].Lo <= mins[j + 2].Lo
                                            : mins[j].H > mins[j - 1].H && mins[j].H > mins[j - 2].H && mins[j].H >= mins[j + 1].H && mins[j].H >= mins[j + 2].H;
                                decimal c = L ? mins[j].Lo - tick : mins[j].H + tick;
                                if (sw && (L ? c > stop : c < stop)) stop = c;
                            }
                        }
                        minute = m; mh = decimal.MinValue; ml = decimal.MaxValue;
                    }
                    mh = Math.Max(mh, t.Price); ml = Math.Min(ml, t.Price);
                    if (k > ie)
                    {
                        if (L ? t.Price <= stop : t.Price >= stop) return Net(L ? t.Price - slip : t.Price + slip);
                        if (target is { } tg && (L ? t.Price >= tg : t.Price <= tg)) return Net(tg);
                    }
                    mfe = Math.Max(mfe, L ? t.Price - fill : fill - t.Price);
                }
                return Net(L ? ticks[^1].Price - slip : ticks[^1].Price + slip);
                decimal Net(decimal px) => Math.Round((px - fill) * (L ? 1 : -1) * pv - 2 * feeSide, 2);
            }
        }
        var unavailable = missing.Where(kv => PoiCatalog.Types.Any(t => t.Key == kv.Key && t.BlockedReason is null)).Select(kv => $"{PoiCatalog.Label(kv.Key)}: {kv.Value}").ToList();
        _tickReactions = rx;
        return new PoiTickStudy(w.Id, ts.Day, ts.CaptureId, $"4RxV Periode 4, Scale {scale} (Raster {(tick * scale).ToString("0.##", Inv)})",
            $"Echte Trade-Reihenfolge ({ts.Evidence}). 1m-Kerzen und Footprint aus diesen Trades; Session-Hoch/-Tief 02.12. aus candles-fresh. Stop: erster Trade auf/jenseits des Stops ∓ {slipTicks:0} Tick; Ziel: erster Trade auf/jenseits, Fill am Ziel.",
            rx.Count, rx.Count(r => r.Status == "bestätigt"), pairs, unavailable) { };
    }

    private List<PoiReaction>? _tickReactions;
    private static string IsoMs(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Inv);

    // ================================ Lesen ================================
    private (string Id, PoiRunResult Run)? _cache;

    public PoiRunResult? Get(string id)
    {
        if (id.Any(ch => !(char.IsLetterOrDigit(ch) || ch == '-'))) return null;
        if (_cache is { } c && c.Id == id) return c.Run;
        var p = Path.Combine(_outDir, id + ".json");
        if (!File.Exists(p)) return null;
        using var fs = File.OpenRead(p);
        var r = JsonSerializer.Deserialize<PoiRunResult>(fs, Json);
        if (r is not null) _cache = (id, r);
        return r;
    }

    public IReadOnlyList<PoiRunSummary> List()
    {
        if (!Directory.Exists(_outDir)) return Array.Empty<PoiRunSummary>();
        return Directory.GetFiles(_outDir, "poi-*.json").OrderByDescending(x => x).Select(f => Get(Path.GetFileNameWithoutExtension(f))).Where(r => r is not null)
            .Select(r =>
            {
                var a = r!.Cells.FirstOrDefault(c => c.Variant == "preis" && c.Plan == "fix2r" && c.Mode == "realistisch" && c.Session == "Beide" && c.Setup == "alle" && c.Poi == "alle");
                var b = r.Cells.FirstOrDefault(c => c.Variant == "preis" && c.Plan == "trailing" && c.Mode == "realistisch" && c.Session == "Beide" && c.Setup == "alle" && c.Poi == "alle");
                var days = r.Reactions.Select(x => x.Day).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
                string De(string d) => $"{d[8..10]}.{d[5..7]}.{d[..4]}";
                return new PoiRunSummary(r.RunId, r.CreatedUtc, r.Sessions, days.Count == 0 ? "" : $"{De(days[0])} – {De(days[^1])}", r.Reactions.Count,
                    a?.Figures.Trades ?? 0, a?.Figures.Net ?? 0, b?.Figures.Trades ?? 0, b?.Figures.Net ?? 0);
            }).ToList();
    }

    /// <summary>Kopf, Abdeckung, Kennzahlen und Vergleiche – ohne Reaktionen/Trades.</summary>
    public object? View(string id)
    {
        var r = Get(id);
        if (r is null) return null;
        return new
        {
            r.RunId, r.CreatedUtc, r.RulesDoc, r.DataNote, r.Sessions, r.London, r.NewYork, r.FeePerSide, r.BaseSlippage, r.RMultiple, r.Sizing, r.Coverage, r.Cells,
            r.FilterComparisons, r.ExitComparisons, r.Notes, r.AbConflicts, r.TickStudy,
            Variants = PoiReactionDetector.VariantIds.Select(v => new { id = v, label = PoiReactionDetector.VariantLabel(v) }),
            Plans = Plans.Select(p => new { id = p, label = PlanLabel(p) }),
            Types = PoiCatalog.Types.Select(t => new { t.Key, t.Label, t.Group, Blocked = t.BlockedReason is not null }),
            Reactions = r.Reactions.Count, Confirmed = r.Reactions.Count(x => x.Status == "bestätigt"),
            Sized = r.SizedTrades.ToDictionary(kv => kv.Key, kv => new
            {
                Trades = kv.Value.Count, Net = kv.Value.Sum(t => t.Net), Planned = kv.Value.Sum(t => t.PlannedRisk),
                Contracts = kv.Value.Sum(t => t.Qty), MaxQty = kv.Value.Count > 0 ? kv.Value.Max(t => t.Qty) : 0,
                OverPlan = kv.Value.Count(t => t.Net < 0 && -t.Net > t.PlannedRisk), OverPlanSum = kv.Value.Where(t => t.Net < 0 && -t.Net > t.PlannedRisk).Sum(t => -t.Net - t.PlannedRisk),
                WorstLoss = kv.Value.Count > 0 ? kv.Value.Min(t => t.Net) : 0, Dd = Fig(kv.Value, 0).MaxDrawdown,
                Skips = r.SizedSkips.GetValueOrDefault(kv.Key),
            }),
        };
    }

    /// <summary>Journal: Trades einer Auswahl (mode paarweise|realistisch|groesse).</summary>
    public object? Journal(string id, string variant, string plan, string mode, string session, string setup, string poi, string? ids)
    {
        var r = Get(id);
        if (r is null || !Plans.Contains(plan) || !PoiReactionDetector.VariantIds.Contains(variant)) return null;
        var rById = r.Reactions.ToDictionary(x => x.Id);
        IEnumerable<PoiTradeRow> src = mode switch
        {
            "realistisch" => r.Sequential.GetValueOrDefault($"{variant}|{plan}") ?? new(),
            "groesse" => r.SizedTrades.GetValueOrDefault($"{variant}|{plan}") ?? new(),
            _ => r.Independent[plan].Where(t => rById[t.ReactionId].Variants[variant] == "ja"),
        };
        var set = ids is { Length: > 0 } ? ids.Split(',').Select(x => int.TryParse(x, out var n) ? n : -1).ToHashSet() : null;
        var list = src.Where(t => (session == "Beide" || t.Session == session) && (setup == "alle" || t.Setup == setup) && (poi == "alle" || t.PoiTypes.Contains(poi))
                                  && (set is null || set.Contains(t.ReactionId)))
            .OrderBy(t => t.EntryUtc, StringComparer.Ordinal).Select(t => new
            {
                t.ReactionId, t.Session, t.Day, t.Side, t.Setup, t.PoiTypes, t.Qty, t.EntryUtc, t.Entry, t.InitialStop, t.Target, t.ExitUtc, t.Exit, t.ExitReason, t.Ambiguous, t.Net,
                t.PlannedRisk, StopChanges = t.StopChanges.Count, Other = r.Independent[plan == "fix2r" ? "trailing" : "fix2r"].FirstOrDefault(o => o.ReactionId == t.ReactionId)?.Net,
            }).ToList();
        return new { variant, plan, mode, session, setup, poi, trades = list };
    }

    /// <summary>Reaktion mit Entscheidungsspur und den unabhängigen Trades beider Exit-Pläne (gleicher Einstieg).</summary>
    public object? Trade(string id, int reactionId)
    {
        var r = Get(id);
        var rx = r?.Reactions.FirstOrDefault(x => x.Id == reactionId);
        if (r is null || rx is null) return null;
        return new
        {
            reaction = rx, fix2r = r.Independent["fix2r"].FirstOrDefault(t => t.ReactionId == reactionId), trailing = r.Independent["trailing"].FirstOrDefault(t => t.ReactionId == reactionId),
            variants = PoiReactionDetector.VariantIds.Select(v => new { id = v, label = PoiReactionDetector.VariantLabel(v), result = rx.Variants[v] }),
            slippage = r.BaseSlippage, rMultiple = r.RMultiple,
        };
    }

    /// <summary>1m-Kerzen einer Session mit Footprint-Zeilen (Raster 1m-Scale), Delta, CVD und Session-VWAP (inkl. Kerze).</summary>
    public object? Bars(string session, string day)
    {
        if (session is not ("London" or "NewYork") || !DateOnly.TryParseExact(day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out _)) return null;
        var p = Path.Combine(_footprintDir, $"{session}_{day}.json.gz");
        if (!File.Exists(p)) return null;
        decimal G(decimal x) => Math.Floor(x / _zoneGrid) * _zoneGrid;
        using var fs = File.OpenRead(p);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var doc = JsonDocument.Parse(gz);
        decimal cvd = 0, pvs = 0, vs = 0;
        var bars = new List<object>();
        foreach (var m in doc.RootElement.GetProperty("minutes").EnumerateArray())
        {
            decimal ask = m.GetProperty("ask").GetDecimal(), bid = m.GetProperty("bid").GetDecimal();
            cvd += ask - bid;
            var raw = m.GetProperty("lv").EnumerateArray().Select(l => (P: l[0].GetDecimal(), B: l[1].GetDecimal(), A: l[2].GetDecimal())).ToList();
            foreach (var (pp, b, a) in raw) { pvs += pp * (a + b); vs += a + b; }
            var rows = raw.GroupBy(x => G(x.P)).OrderBy(g => g.Key).Select(g => new[] { g.Key, g.Sum(x => x.B), g.Sum(x => x.A) }).ToList();
            bars.Add(new
            {
                t = m.GetProperty("t").GetString(), open = m.GetProperty("o").GetDecimal(), high = m.GetProperty("h").GetDecimal(), low = m.GetProperty("l").GetDecimal(),
                close = m.GetProperty("c").GetDecimal(), volume = ask + bid, delta = ask - bid, cvd, vwap = vs > 0 ? Math.Round(pvs / vs, 2) : (decimal?)null, rows,
            });
        }
        return new { session, day, grid = _zoneGrid, rawTick = 0.25m, note = "Footprint je Minute original (Bid/Ask je Preis); Reihenfolge in der Minute nicht belegt.", bars };
    }
}
