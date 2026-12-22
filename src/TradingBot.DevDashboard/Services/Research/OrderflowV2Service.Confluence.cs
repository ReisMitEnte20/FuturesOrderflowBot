using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Application.MarketState;
using TradingBot.Application.Strategies.Research;
using TradingBot.Application.Strategies.Research.Confluence;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

// MNQ Orderflow Confluence Scalper V1 (docs/CONFLUENCE_SCALPER_V1_FREEZE.md): Spur H (448 Sessions, Minutenschluss) und Spur T (echte Ticks),
// Einstiegsqualität je Variante × Exit, Konten 1/3/10/15/20/25/30 MNQ (LucidFlex 50K, nur Evaluation), Robustheit. Nur Simulation – keine Orders.

public sealed record CsCfgZones(int LineHalfTicks, int LinkTicks, int BreakTicks, int ReleaseTicks, int OrMinutes);
public sealed record CsCfgMemory(int ObserveBars, int WindowMinutes);
public sealed record CsCfgA(int Lookback, decimal StdevMultiplier, bool WickOnly, int Scale1m);
public sealed record CsCfgB(int SwingSide, int MinAgeBars, int MaxAgeBars, int MinUndercutTicks, int MaxUndercutTicks);
public sealed record CsCfgD(int Lookback, int MinHistory, decimal Z, int ProgressTicks);
public sealed record CsCfgC(int Period, int ScaleLondon, int ScaleNewYork);
public sealed record CsCfgVariant(string Key, string Track, int Votes, string Label);
public sealed record CsCfgExit(string Key, string Label, int? StopTicks, int? TargetTicks, bool Structural, decimal? RMultiple);
public sealed record CsCfgProbe(int[] Minutes, int[] LevelsTicks, int StopTicks);
public sealed record CsCfgProfitStop(int MinTrades, decimal R, int Contracts);
public sealed record CsConfigFile(string Id, string Version, string FrozenAt, string Note, decimal FeePerSideUsd, string FeeSource, int[] SlipTicks, int StressBufferTicks,
    int[] Contracts, int QualityContracts, int LegacyContracts, int DefaultContracts, int[] Horizons, int MainHorizon, int MonthHorizon, CsCfgZones Zones, CsCfgMemory Memory,
    CsCfgA A, CsCfgB B, CsCfgD D, CsCfgC C, List<CsCfgVariant> Variants, List<CsCfgExit> Exits, string MainVariant, string MainExit, CsCfgProbe CounterCheck,
    CsCfgProfitStop ProfitStop, V3McCfg MonteCarlo, V3BootCfg Bootstrap, List<L21Gap> DataGaps);

/// <summary>Füllvarianten: main = 1 Tick, Berührung, Stop zuerst; s2/s3 = Slippage-Stress; thru = Ziel erst bei Durchhandeln; opt = Ziel zuerst (obere Schranke).</summary>
public sealed record CsFillKey(string Key, string Label, int Slip, bool Through, bool TargetFirst);

public sealed record CsInvRow(string Track, string Day, string Session, string Status, string Use, int Minutes, int MissingFootprint, string Source, string Note);
public sealed record CsCheck(string Name, string Expected, string Actual, bool Ok);
public sealed record CsQuality(string Variant, string Exit, string Fill, int Signals, int Trades, int Skipped, Dictionary<string, int> SkipReasons, int Wins, int Losses, decimal WinRate,
    decimal Gross, decimal Fees, decimal Slippage, decimal Net, decimal? NetPerTrade, decimal? Pf, decimal AvgMfeTicks, decimal AvgMaeTicks, decimal AvgHoldMin, int Ambiguous,
    decimal AvgStopTicks, decimal MaxStopTicks, decimal NetLondon, decimal NetNy, decimal NetLong, decimal NetShort, Dictionary<string, decimal> Months, decimal WithoutBest5Days);
public sealed record CsCont(string Variant, string Exit, string Fill, int Trades, decimal Net, decimal? Pf, decimal WinRate, decimal MaxDd, int LossStreak, int ActiveDays, decimal MinutesInMarket,
    int BlockedPositionOpen);
public sealed record CsFlip(string Variant, string Exit, int Ambiguous, int Flipped, decimal NetMain, decimal NetOptimistic, string Verdict);
public sealed record CsProbeAgg(string Variant, int LevelTicks, int Minute, int N, Dictionary<string, int> Categories, int Hypothetical);
public sealed record CsComboRow(string Variant, string Combo, int Signals, int Trades, decimal Net, decimal? NetPerTrade, decimal WinRate, decimal? MedianWaitSec);
public sealed record CsThird(int Reactions, int BothEntered, int OnlyH2, decimal MedianWaitSec, decimal MeanEntryShiftTicks, int WorseEntry, int BetterEntry, int MissedWinners,
    decimal MissedWinnersNet, int AvoidedLosers, decimal AvoidedLosersNet, decimal NetH2Same, decimal NetH3Same, string Exit);
public sealed record CsCounts(string Track, int Sessions, int Reactions, Dictionary<string, int> EndReasons, Dictionary<string, int> States, int WithFirstConfirmation,
    Dictionary<string, int> Evidence, int RejectedHaMarkers, Dictionary<string, Dictionary<string, int>> KindStatus, Dictionary<string, int> Signals,
    Dictionary<string, int> IndependentReactions, Dictionary<string, int> SignalDays, Dictionary<string, int> MergeBlocked, int Raw3Events, int H3AfterMerge,
    Dictionary<string, Dictionary<string, int>> Combos);
public sealed record CsAgg(string Variant, string Exit, int Qty, string Fill, string Mode, int H, int N, int NotCovered, int Passed, int Lost, int Open, int DllHits, int Vetoes,
    int GapOverruns, decimal? MedianPassCal, decimal MeanActiveDays, decimal MeanTrades, decimal MeanMinBuffer, decimal MeanNet, int AccountsWithVeto, int AccountsWithDll,
    int UncertainLosses, int Stuck);
public sealed record CsTrans(string Variant, int Qty, int H, int N, int NewlyPassed, int PassMissed, int NewlyLost, int LossPrevented, int LossEvents, List<string> NewlyLostStarts);
public sealed record CsMcRow(string Variant, string Exit, int Qty, int H, int Len, int Paths, int Passed, int Lost, int Open, int Stuck = 0);
public sealed record CsTest(string Variant, string Exit, decimal MeanDayNet, decimal Total, double P, double PHolm, bool Significant);
public sealed record CsNonOverlap(string Variant, int Qty, int H, int N, int Passed, int Lost, int Stuck = 0);
public sealed record CsProfitStopRow(string Variant, string Rule, int H, int N, int Passed, int Lost, int Open, int Blocked, decimal BlockedNet, decimal ContNet, decimal ContMaxDd);
public sealed record CsExample(string Kind, string Text, string Day, string Session, int? SignalId, int? ReactionId, string? Start, string? Variant, string? Exit);
public sealed record CsTSignal(string Variant, int SignalId, int ReactionId, string DecidedAt, bool Long, string Combo, bool ByC, decimal? Fill, decimal? Net, string? ExitReason,
    string? Skip, Dictionary<string, string> Probe);
public sealed record CsTCompare(int ReactionKey, string Touch, bool Long, string Zones, string? H2At, string? T2At, string? H3At, string? T3At, string Change2, string Change3);
public sealed record CsTickTrack(string Day, string Session, string CaptureId, string Scale, int Trades, string? RxSettledAt, int RxBars, int Reactions, Dictionary<string, int> Evidence,
    List<CsTSignal> Signals, List<CsTCompare> Compare, List<string> Unavailable, string Note);
public sealed record CsRun(string RunId, string CreatedUtc, string Version, string ConfigHash, string DataHash, CsConfigFile Config, PropFirmProfile Profile, decimal TickSize,
    decimal PointValue, int Days, string FirstDay, string LastDay, List<CsFillKey> Fills, List<CsInvRow> Inventory, List<CsCheck> Checks, List<CsCounts> Counts,
    List<CsQuality> Quality, List<CsCont> Continuous, List<CsFlip> Flips, List<CsProbeAgg> Probes, List<CsComboRow> Combos, CsThird? Third, Dictionary<string, int> StartsPerH,
    Dictionary<string, int> ExcludedPerH, List<CsAgg> Aggregates, List<CsTrans> Transitions, List<CsMcRow> MonteCarlo, List<CsTest> Tests, List<CsNonOverlap> NonOverlap,
    List<CsProfitStopRow> ProfitStop, List<CsTickTrack> Ticks, List<CsExample> Examples, List<string> Notes, double Seconds);
public sealed record CsRunSummary(string RunId, string CreatedUtc, string Version, int SignalsH2, decimal NetH2E2);

/// <summary>Journalzeile (isolierter Trade, Hauptfüllung) mit Gegenprobe.</summary>
public sealed record CsJournalRow(int SignalId, int ReactionId, string Variant, string ExitKey, string Day, string Session, bool Long, string DecidedAt, string FirstConfAt, string Combo,
    int Votes, int RawKinds, int RawSignals, string Zones, decimal RefPrice, decimal Extreme, string? EntryUtc, decimal? Entry, decimal? Stop, decimal? Target, string? ExitUtc,
    decimal? Exit, string? ExitReason, bool Ambiguous, decimal? Gross, decimal? Fees, decimal? Slippage, decimal? Net, decimal? NetOptimistic, decimal? MfeTicks, decimal? MaeTicks,
    decimal? HoldMin, string? Skip, List<CsProbe> Probe, decimal? RPoints = null, decimal? MaePoints = null, decimal? OpenSurePoints = null, decimal? OpenMaxPoints = null,
    decimal? DecisionRiskPoints = null);

public sealed partial class OrderflowV2Service
{
    public const string CsDoc = "docs/CONFLUENCE_SCALPER_V1_FREEZE.md";
    private string CsDir => Path.Combine(Path.GetDirectoryName(_outDir)!, "confluence-runs");
    private string CsConfigPath => Path.Combine(RepoRoot, "config", "strategies", "confluence-scalper-v1.json");
    private static bool ValidCsId(string id) => id.StartsWith("cs1-", StringComparison.Ordinal) && id.All(c => char.IsLetterOrDigit(c) || c == '-');
    private static readonly CsFillKey[] CsFills =
    {
        new("main", "1 Tick · Berührung · Stop zuerst", 1, false, false), new("s2", "2 Ticks", 2, false, false), new("s3", "3 Ticks", 3, false, false),
        new("thru", "Ziel erst bei Durchhandeln", 1, true, false), new("opt", "Ziel zuerst (obere Schranke)", 1, false, true),
    };
    private string? _tickCacheDir;
    private string TickCacheDir => _tickCacheDir ??= Path.Combine(RepoRoot, "artifacts", "tick-sessions");
    // Ort der Bridge-Mitschnitte: Standard artifacts/atas-capture des Repos; maschinenlokal verlegbar (ForwardAutoIngest.cs, docs/FORWARD_OPERATIONS.md) –
    // gleicher Rohstrom, nur ein anderes Verzeichnis (z. B. Datenlaufwerk mit genug Platz).
    private string CaptureRoot => CaptureRootOverride ?? Path.Combine(RepoRoot, "artifacts", "atas-capture");

    public async Task<CsRun> RunCsAsync(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-/Confluence-Lauf.");
        try { return await Task.Run(() => RunCsCore(ct), ct); }
        finally { _one.Release(); }
    }

    private CsConfigFile LoadCsConfig(out string hash)
    {
        if (!File.Exists(CsConfigPath)) throw new InvalidOperationException("Konfiguration fehlt: config/strategies/confluence-scalper-v1.json");
        var text = File.ReadAllText(CsConfigPath);
        hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n"))))[..16];
        return JsonSerializer.Deserialize<CsConfigFile>(text, CfgJson) ?? throw new InvalidOperationException("Konfiguration leer.");
    }

    public static CsParams CsParamsOf(CsConfigFile c) => new(c.Zones.LineHalfTicks, c.Zones.LinkTicks, c.Zones.BreakTicks, c.Zones.ReleaseTicks, c.Zones.OrMinutes,
        c.Memory.ObserveBars, c.Memory.WindowMinutes, c.A.Lookback, c.A.StdevMultiplier, c.B.MinAgeBars, c.B.MaxAgeBars, c.B.MinUndercutTicks, c.B.MaxUndercutTicks,
        c.D.Lookback, c.D.MinHistory, c.D.Z, c.D.ProgressTicks, c.C.Period);

    private static CsExitSpec Spec(CsCfgExit x) => new(x.Key, x.StopTicks, x.TargetTicks, x.Structural, x.RMultiple);

    /// <summary>R je MNQ für Gewinnstopp/Veto: Stop 40 Ticks × Tickwert + 2 × Gebühr + 2 × Slippage (1 Tick).</summary>
    /// <summary>Replay-Dokumente (sessions/, ticks/): einheitlich camelCase; Wörterbuch-Schlüssel (A/B/C/D, Ticks) bleiben unverändert.</summary>
    private static readonly JsonSerializerOptions CsDocJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static decimal CsRPerContract(decimal tick, decimal pv, decimal fee, int stopTicks, int slip) => stopTicks * tick * pv + 2m * fee + 2m * slip * tick * pv;

    /// <summary>Kosten je Kontrakt für das Vor-Einstiegs-Veto: Gebühren + Slippage beider Seiten + Stresspuffer.</summary>
    public static decimal CsVetoCost(decimal tick, decimal pv, decimal fee, int slip, int stressTicks) => 2m * fee + 2m * slip * tick * pv + stressTicks * tick * pv;

    private static CsProfileSource? CsSource(Sess? s, IReadOnlyDictionary<decimal, decimal>? vol) =>
        s is null || vol is null ? null : new CsProfileSource(s.W.Key, s.W.Day, s.W.EndUtc, s.Bars.Max(b => b.High), s.Bars.Min(b => b.Low), vol);

    private sealed record CsSessOut(int Index, Sess S, CsSessionResult R);

    private async Task<CsRun> RunCsCore(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var cf = LoadCsConfig(out var cfgHash);
        var prm = CsParamsOf(cf);
        var profile = PropFirmProfile.Load(ProfilePath);
        var (instrument, _, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal tick = instrument.TickSize, pv = instrument.PointValue, fee = cf.FeePerSideUsd;
        decimal grid = tick * cf.A.Scale1m;
        var all = Sessions("MNQ");
        var days = all.Select(DayOf).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var runId = "cs1-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", Inv);
        var dir = Path.Combine(CsDir, runId); Directory.CreateDirectory(dir); Directory.CreateDirectory(Path.Combine(dir, "sessions"));
        var notes = new List<string>(); var checks = new List<CsCheck>(); var inventory = new List<CsInvRow>();
        var po = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
        var exits = cf.Exits.ToDictionary(x => x.Key);
        var hVariants = cf.Variants.Where(v => v.Track == "H").ToList();
        var tVariants = cf.Variants.Where(v => v.Track == "T").ToList();

        // ---------------- Referenz NY POC V1 (gleicher Weg wie V3)
        {
            var src = List().FirstOrDefault(r => r.Standard)?.RunId;
            var rows = src is null ? null : Rows(src);
            if (rows is null) checks.Add(new("NY POC V1 (Referenz)", "142 / 3.849,50", "V2-Standardlauf fehlt", false));
            else
            {
                var sel = SelectRows("s1-ny-poc", rows);
                var (cands, _, _) = L21Candidates(sel, all, new List<(OipResult R, Sess S)>(), tick, pv, fee, 1);
                var by = cands["V1"].GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
                var (tk, _) = LtDayControl.Continuous(days, by, new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), false, 0m, null, 0, false));
                decimal net = tk.Sum(t => t.Net1);
                checks.Add(new("NY POC V1 (Referenz, 0,50 USD/Seite, 1 Tick)", "142 / 3.849,50", $"{tk.Count} / {net:N2}", tk.Count == 142 && net == 3849.50m));
            }
        }

        // ---------------- Spur H: Inventar + Profile der Vorsessions (Pass 1)
        var vols = new IReadOnlyDictionary<decimal, decimal>?[all.Count];
        var missFp = new int[all.Count];
        Parallel.For(0, all.Count, po, i =>
        {
            var map = Footprint(all[i]);
            vols[i] = VolumeOf(map);
            missFp[i] = all[i].Bars.Count(b => !map.ContainsKey(b.OpenTime));
        });
        for (int i = 0; i < all.Count; i++)
        {
            var s = all[i]; int expected = (int)(s.W.EndUtc - s.W.StartUtc).TotalMinutes;
            inventory.Add(new CsInvRow("H", DayOf(s), s.W.Key, vols[i] is null ? "ohne Footprint" : "nutzbar", "A, B, D (C nicht auswertbar)", s.Bars.Count, missFp[i],
                "ATAS-Replay CandlesAndGeneratedBestPrices (Bid/Ask je Stufe original, Reihenfolge in der Minute erzeugt)",
                s.Bars.Count < expected ? $"{expected - s.Bars.Count} Minuten fehlen" : ""));
        }
        foreach (var g in cf.DataGaps) inventory.Add(new CsInvRow("H", g.Day, g.Session, "fehlt", "Datenlücke – Fenster mit diesem Tag sind nicht abgedeckt", 0, 0, "–", "keine Aufnahme / unvollständig"));

        // ---------------- Spur H: Signale (Pass 2)
        var outs = new CsSessOut?[all.Count];
        Parallel.For(0, all.Count, po, i =>
        {
            var s = all[i];
            int Last(string key) { for (int k = i - 1; k >= 0; k--) if (all[k].W.Key == key && all[k].W.EndUtc <= s.W.StartUtc) return k; return -1; }
            int pl = Last("London"), pn = Last("NewYork");
            var map = Footprint(s);
            var fps = s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null).ToArray();
            var inp = new CsInput(s.W.Key, s.W.Day, s.Bars, fps, tick, grid, s.W.CloseOutUtc, pl >= 0 ? CsSource(all[pl], vols[pl]) : null, pn >= 0 ? CsSource(all[pn], vols[pn]) : null);
            int ev = i * 100000, rx = i * 1000, sg = i * 1000;
            var res = new ConfluenceScalperV1(prm, hVariants.Select(v => v.Votes).ToList()).Run(inp, ref ev, ref rx, ref sg);
            outs[i] = new CsSessOut(i, s, res);
        });
        ct.ThrowIfCancellationRequested();
        var sessOut = outs.Select(o => o!).ToList();
        string VarOf(int votes, string track) => cf.Variants.First(v => v.Track == track && v.Votes == votes).Key;

        // ---------------- Ausstiege (isoliert, je Signal) für alle Füllvarianten
        var trades = new ConcurrentDictionary<(string V, string X, string F), ConcurrentBag<(CsSignal S, Sess Ss, CsSimTrade? T, string? Skip)>>();
        var probes = new ConcurrentDictionary<int, List<CsProbe>>();
        Parallel.ForEach(sessOut, po, o =>
        {
            foreach (var sig in o.R.Signals)
            {
                string v = VarOf(sig.Threshold, "H");
                int k0 = sig.Bar + 1;
                decimal? st = sig.Long ? sig.Extreme - tick : sig.Extreme + tick;
                CsSimTrade? e2 = null;
                foreach (var x in cf.Exits)
                    foreach (var f in CsFills)
                    {
                        var t = ConfluenceExitSim.RunBars(o.S.Bars, k0 < o.S.Bars.Count ? k0 : -1, o.S.W.CloseOutUtc, sig.Long, x.Structural ? st : null, Spec(x),
                            new CsFillCfg(tick, pv, fee, f.Slip, f.Through, f.TargetFirst), out var why);
                        trades.GetOrAdd((v, x.Key, f.Key), _ => new()).Add((sig, o.S, t, why));
                        if (x.Key == cf.MainExit && f.Key == "main") e2 = t;
                    }
                if (e2 is not null)
                    probes[sig.Id] = ConfluenceExitSim.ProbeBars(o.S.Bars, k0, o.S.W.EndUtc, sig.Long, e2.Entry, cf.CounterCheck.LevelsTicks, cf.CounterCheck.StopTicks, tick,
                        cf.CounterCheck.Minutes.Max(), e2.HeldMinutes);
            }
        });
        List<(CsSignal S, Sess Ss, CsSimTrade? T, string? Skip)> Tr(string v, string x, string f) =>
            trades.TryGetValue((v, x, f), out var b) ? b.OrderBy(q => q.S.DecidedAt).ThenBy(q => q.S.Id).ToList() : new();
        LtTrade ToLtCs(CsSignal s, Sess ss, CsSimTrade t, string v, CsCfgExit x) =>
            new(s.Id, DayOf(ss), ss.W.Key, t.EntryUtc, t.ExitUtc, t.Long, t.Entry, t.Stop, t.Target, t.Exit, t.ExitReason, t.Net, t.Fees, t.RPoints, t.MaePoints, t.OpenSurePoints,
                t.OpenMaxPoints, t.Ambiguous, v, x.Structural ? Math.Abs(s.RefPrice - (s.Long ? s.Extreme - tick : s.Extreme + tick)) : (x.StopTicks ?? 40) * tick);
        Dictionary<string, List<LtTrade>> ByDayCs(string v, string x, string f) =>
            Tr(v, x, f).Where(q => q.T is not null).Select(q => ToLtCs(q.S, q.Ss, q.T!, v, exits[x])).GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));

        // ---------------- Einstiegsqualität (isoliert) und fortlaufend (max. 1 Position, 1 MNQ)
        var quality = new List<CsQuality>(); var cont = new List<CsCont>(); var flips = new List<CsFlip>();
        var noRules = new LtControlRules(int.MaxValue, null, new Dictionary<string, decimal?>(), false, 0m, null, 0, false);
        foreach (var v in hVariants)
            foreach (var x in cf.Exits)
            {
                foreach (var f in CsFills)
                {
                    var l = Tr(v.Key, x.Key, f.Key);
                    var tk = l.Where(q => q.T is not null).ToList();
                    var nets = tk.Select(q => q.T!.Net).ToList();
                    decimal gp = nets.Where(n => n > 0).Sum(), gl = -nets.Where(n => n < 0).Sum();
                    var dayNet = tk.GroupBy(q => DayOf(q.Ss)).Select(g => g.Sum(q => q.T!.Net)).OrderByDescending(n => n).ToList();
                    decimal Avg(Func<CsSimTrade, decimal> fn) => tk.Count > 0 ? Math.Round(tk.Average(q => fn(q.T!)), 2) : 0m;
                    quality.Add(new CsQuality(v.Key, x.Key, f.Key, l.Count, tk.Count, l.Count - tk.Count,
                        l.Where(q => q.T is null).GroupBy(q => q.Skip ?? "–").ToDictionary(g => g.Key, g => g.Count()), nets.Count(n => n > 0), nets.Count(n => n <= 0),
                        tk.Count > 0 ? Math.Round(100m * nets.Count(n => n > 0) / tk.Count, 1) : 0m, Math.Round(tk.Sum(q => q.T!.Gross), 2), Math.Round(tk.Sum(q => q.T!.Fees), 2),
                        Math.Round(tk.Sum(q => q.T!.Slippage), 2), Math.Round(nets.Sum(), 2), tk.Count > 0 ? Math.Round(nets.Average(), 2) : null, gl > 0 ? Math.Round(gp / gl, 2) : null,
                        Avg(t => t.MfePoints / tick), Avg(t => t.MaePoints / tick), Avg(t => t.HeldMinutes), tk.Count(q => q.T!.Ambiguous), Avg(t => t.RPoints / tick),
                        tk.Count > 0 ? tk.Max(q => q.T!.RPoints / tick) : 0m, Math.Round(tk.Where(q => q.Ss.W.Key == "London").Sum(q => q.T!.Net), 2),
                        Math.Round(tk.Where(q => q.Ss.W.Key == "NewYork").Sum(q => q.T!.Net), 2), Math.Round(tk.Where(q => q.S.Long).Sum(q => q.T!.Net), 2),
                        Math.Round(tk.Where(q => !q.S.Long).Sum(q => q.T!.Net), 2),
                        tk.GroupBy(q => DayOf(q.Ss)[..7]).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => Math.Round(g.Sum(q => q.T!.Net), 2)),
                        Math.Round(nets.Sum() - dayNet.Take(5).Where(n => n > 0).Sum(), 2)));
                    var by = ByDayCs(v.Key, x.Key, f.Key);
                    var (ct1, sk1) = LtDayControl.Continuous(days, by, noRules);
                    decimal eq = 0, peak = 0, dd = 0; int st = 0, mst = 0;
                    foreach (var t in ct1.OrderBy(t => t.ExitUtc)) { eq += t.Net1; peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq); st = t.Net1 < 0 ? st + 1 : 0; mst = Math.Max(mst, st); }
                    decimal cgp = ct1.Where(t => t.Net1 > 0).Sum(t => t.Net1), cgl = -ct1.Where(t => t.Net1 < 0).Sum(t => t.Net1);
                    cont.Add(new CsCont(v.Key, x.Key, f.Key, ct1.Count, Math.Round(eq, 2), cgl > 0 ? Math.Round(cgp / cgl, 2) : null,
                        ct1.Count > 0 ? Math.Round(100m * ct1.Count(t => t.Net1 > 0) / ct1.Count, 1) : 0m, Math.Round(dd, 2), mst, ct1.Select(t => t.Day).Distinct().Count(),
                        Math.Round((decimal)ct1.Sum(t => (t.ExitUtc - t.EntryUtc).TotalMinutes), 0), sk1.Count(s => s.Code == "POSITION_OPEN")));
                }
                var main = Tr(v.Key, x.Key, "main").Where(q => q.T is not null).ToDictionary(q => q.S.Id, q => q.T!);
                var opt = Tr(v.Key, x.Key, "opt").Where(q => q.T is not null).ToDictionary(q => q.S.Id, q => q.T!);
                int amb = main.Values.Count(t => t.Ambiguous), flipped = main.Count(kv => opt.TryGetValue(kv.Key, out var o) && Math.Sign(o.Net) != Math.Sign(kv.Value.Net));
                decimal nm = main.Values.Sum(t => t.Net), no = opt.Values.Sum(t => t.Net);
                flips.Add(new CsFlip(v.Key, x.Key, amb, flipped, Math.Round(nm, 2), Math.Round(no, 2),
                    nm > 0 ? "positiv auch mit Stop zuerst" : no > 0 ? "mit diesen Daten unentschieden" : "negativ auch mit Ziel zuerst"));
            }

        // ---------------- Gegenprobe (Hauptfüllung, Fill = Open nach dem Signal)
        var probeAgg = new List<CsProbeAgg>();
        foreach (var v in hVariants)
        {
            var ids = sessOut.SelectMany(o => o.R.Signals).Where(s => VarOf(s.Threshold, "H") == v.Key).Select(s => s.Id).Where(probes.ContainsKey).ToList();
            foreach (var lvl in cf.CounterCheck.LevelsTicks)
                foreach (var m in cf.CounterCheck.Minutes)
                {
                    var cats = ids.Select(id => probes[id].First(p => p.LevelTicks == lvl)).ToList();
                    probeAgg.Add(new CsProbeAgg(v.Key, lvl, m, cats.Count, new[] { "ziel", "stop", "mehrdeutig", "keiner", "daten" }.ToDictionary(c => c, c => cats.Count(p => p.At(m) == c)),
                        cats.Count(p => p.Hypothetical && p.Minute <= m)));
                }
        }

        // ---------------- Zählungen, Kombinationen, dritte Bestätigung
        var counts = new List<CsCounts> { Counts("H", sessOut.Select(o => o.R).ToList(), hVariants, days.Count) };
        var combos = new List<CsComboRow>();
        foreach (var v in hVariants)
        {
            var l = Tr(v.Key, cf.MainExit, "main");
            foreach (var g in l.GroupBy(q => q.S.Combo).OrderByDescending(g => g.Count()))
            {
                var tk = g.Where(q => q.T is not null).ToList();
                combos.Add(new CsComboRow(v.Key, g.Key, g.Count(), tk.Count, Math.Round(tk.Sum(q => q.T!.Net), 2), tk.Count > 0 ? Math.Round(tk.Average(q => q.T!.Net), 2) : null,
                    tk.Count > 0 ? Math.Round(100m * tk.Count(q => q.T!.Net > 0) / tk.Count, 1) : 0m,
                    Median(g.Select(q => (decimal)(q.S.DecidedAt - q.S.FirstConfAt).TotalSeconds).ToList())));
            }
        }
        CsThird? third = null;
        if (hVariants.Count >= 2)
        {
            var h2 = Tr(hVariants[0].Key, cf.MainExit, "main").ToDictionary(q => q.S.ReactionId);
            var h3 = Tr(hVariants[1].Key, cf.MainExit, "main").ToDictionary(q => q.S.ReactionId);
            var both = h3.Keys.Where(h2.ContainsKey).ToList();
            var onlyH2 = h2.Keys.Where(k => !h3.ContainsKey(k)).ToList();
            var shifts = both.Where(k => h2[k].T is not null && h3[k].T is not null).Select(k => (h3[k].T!.Entry - h2[k].T!.Entry) * (h2[k].S.Long ? 1 : -1) / tick).ToList();
            var missed = onlyH2.Where(k => h2[k].T is { } t && t.Net > 0).ToList(); var avoided = onlyH2.Where(k => h2[k].T is { } t && t.Net <= 0).ToList();
            third = new CsThird(h2.Count, both.Count, onlyH2.Count, Median(both.Select(k => (decimal)(h3[k].S.DecidedAt - h2[k].S.DecidedAt).TotalSeconds).ToList()) ?? 0m,
                shifts.Count > 0 ? Math.Round(shifts.Average(), 1) : 0m, shifts.Count(x => x > 0), shifts.Count(x => x < 0), missed.Count, Math.Round(missed.Sum(k => h2[k].T!.Net), 2),
                avoided.Count, Math.Round(avoided.Sum(k => h2[k].T!.Net), 2), Math.Round(both.Sum(k => h2[k].T?.Net ?? 0m), 2), Math.Round(both.Sum(k => h3[k].T?.Net ?? 0m), 2), cf.MainExit);
        }

        // ---------------- Journal- und Replay-Dateien
        foreach (var v in hVariants)
            foreach (var x in cf.Exits)
            {
                var main = Tr(v.Key, x.Key, "main"); var opt = Tr(v.Key, x.Key, "opt").ToDictionary(q => q.S.Id, q => q.T);
                var rows = main.Select(q => Journal(q.S, q.Ss, q.T, q.Skip, v.Key, x.Key, opt.GetValueOrDefault(q.S.Id)?.Net, probes.GetValueOrDefault(q.S.Id) ?? new(), tick)
                    with { DecisionRiskPoints = q.T is null ? null : ToLtCs(q.S, q.Ss, q.T, v.Key, x).DecisionRiskPoints }).ToList();
                File.WriteAllText(Path.Combine(dir, $"journal.{v.Key}.{x.Key}.json"), JsonSerializer.Serialize(rows, Json));
            }
        Parallel.ForEach(sessOut, po, o => File.WriteAllText(Path.Combine(dir, "sessions", $"{DayOf(o.S)}_{o.S.W.Key}.json"), JsonSerializer.Serialize(SessionDoc(o.R, tick), CsDocJson)));

        // ---------------- Konten (feste Startlisten vor der Simulation)
        var gapDays = cf.DataGaps.Select(g => g.Day).Distinct().ToList();
        var starts = cf.Horizons.ToDictionary(h => h, h => L21Starts(days, h, gapDays));
        var startsPerH = starts.ToDictionary(kv => kv.Key.ToString(Inv), kv => kv.Value.Count);
        var excludedPerH = cf.Horizons.ToDictionary(h => h.ToString(Inv), h => Enumerable.Range(0, days.Count)
            .Count(i => D(days[i]).AddDays(h - 1) <= D(days[^1]) && !starts[h].Contains(i)));
        var sizes = new[] { cf.QualityContracts, cf.LegacyContracts }.Concat(cf.Contracts).Distinct().OrderBy(q => q).ToList();
        var inputs = new ConcurrentDictionary<(string V, string X, string F), Dictionary<string, List<LtTrade>>>();
        Dictionary<string, List<LtTrade>> In(string v, string x, string f) => inputs.GetOrAdd((v, x, f), _ => ByDayCs(v, x, f));
        var jobs = new List<(string V, string X, int Q, string F, string Mode, string Rule)>();
        foreach (var v in hVariants)
        {
            foreach (var x in cf.Exits) foreach (var q in sizes) jobs.Add((v.Key, x.Key, q, "main", "OpenSure", "none"));
            foreach (var q in sizes)
            {
                foreach (var f in new[] { "s2", "s3", "opt" }) jobs.Add((v.Key, cf.MainExit, q, f, "OpenSure", "none"));
                foreach (var m in new[] { "OpenMax", "Realized" }) jobs.Add((v.Key, cf.MainExit, q, "main", m, "none"));
            }
            jobs.Add((v.Key, cf.MainExit, cf.ProfitStop.Contracts, "main", "OpenSure", "profit"));
        }
        foreach (var j in jobs) In(j.V, j.X, j.F);
        decimal rPer = CsRPerContract(tick, pv, fee, cf.CounterCheck.StopTicks, 1);
        var rDict = days.ToDictionary(d => d, _ => (decimal?)rPer);
        var aggBag = new ConcurrentBag<CsAgg>();
        var keep = new ConcurrentDictionary<(string V, string X, int Q, string Rule, int H), List<LtResult>>();
        Parallel.ForEach(jobs, po, j =>
        {
            var by = In(j.V, j.X, j.F);
            var f = CsFills.First(z => z.Key == j.F);
            decimal cost = CsVetoCost(tick, pv, fee, f.Slip, cf.StressBufferTicks);
            var rules = j.Rule == "profit"
                ? new LtControlRules(int.MaxValue, null, rDict, true, cost, cf.ProfitStop.R, cf.ProfitStop.MinTrades, false)
                : new LtControlRules(int.MaxValue, null, rDict, true, cost, null, 0, false);
            var cfgL = L21Cfg(Enum.Parse<LtOpenLoss>(j.Mode), j.Q, cost, pv, f.Slip, tick, rules);
            foreach (var h in cf.Horizons)
            {
                var list = starts[h].Select(i => LucidTraderEngine.Run(profile, days, by, i, cfgL, L21End(days, i, h))).ToList();
                aggBag.Add(CsAggOf(j.V, j.X, j.Q, j.F, j.Mode + (j.Rule == "profit" ? "+Gewinnstopp" : ""), h, list, excludedPerH[h.ToString(Inv)]));
                if (j.F == "main" && j.Mode == "OpenSure") keep[(j.V, j.X, j.Q, j.Rule, h)] = list;
            }
        });
        var aggs = aggBag.OrderBy(a => a.Variant).ThenBy(a => a.Exit).ThenBy(a => a.Qty).ThenBy(a => a.Fill).ThenBy(a => a.Mode).ThenBy(a => a.H).ToList();
        foreach (var ((v, x, q, rule, h), list) in keep)
            if (rule == "none") File.WriteAllText(Path.Combine(dir, $"outcomes.{v}.{x}.{q}.{h}.json"), JsonSerializer.Serialize(list.Select(r => Outcome(r, r.Start)), Json));

        // Übergänge gegen 10 MNQ (Hauptexit) je Start
        var trans = new List<CsTrans>();
        foreach (var v in hVariants)
            foreach (var h in cf.Horizons)
            {
                var A = keep[(v.Key, cf.MainExit, cf.DefaultContracts, "none", h)];
                foreach (var q in sizes.Where(q => q != cf.DefaultContracts))
                {
                    var B = keep[(v.Key, cf.MainExit, q, "none", h)];
                    int np = 0, pm = 0, nl = 0, lp = 0; var nls = new List<string>(); var events = new HashSet<string>();
                    for (int k = 0; k < A.Count; k++)
                    {
                        bool ap = A[k].EvalStatus == LucidTraderEngine.Passed, bp = B[k].EvalStatus == LucidTraderEngine.Passed;
                        bool al = A[k].EvalStatus == LucidTraderEngine.Failed, bl = B[k].EvalStatus == LucidTraderEngine.Failed;
                        if (bp && !ap) np++; if (ap && !bp) pm++; if (al && !bl) lp++;
                        if (bl && !al) { nl++; nls.Add(B[k].Start); if (B[k].Breaches.LastOrDefault(b => b.Phase == "Evaluation") is { } br) events.Add($"{br.Day}#{br.TradeId}"); }
                    }
                    trans.Add(new CsTrans(v.Key, q, h, A.Count, np, pm, nl, lp, events.Count, nls));
                }
            }

        // Gewinnstopp-Nebenanalyse (E2, 10 MNQ)
        var pstop = new List<CsProfitStopRow>();
        foreach (var v in hVariants)
        {
            var by = In(v.Key, cf.MainExit, "main");
            var (tkA, _) = LtDayControl.Continuous(days, by, noRules);
            var (tkB, skB) = LtDayControl.Continuous(days, by, new LtControlRules(int.MaxValue, null, rDict, false, 0m, cf.ProfitStop.R, cf.ProfitStop.MinTrades, false));
            var blocked = skB.Where(s => s.Code == "PROFIT_STOP").ToList();
            decimal ddA = LucidV3Analytics.MaxDd(tkA.OrderBy(t => t.ExitUtc).Select(t => t.Net1 * cf.ProfitStop.Contracts));
            decimal ddB = LucidV3Analytics.MaxDd(tkB.OrderBy(t => t.ExitUtc).Select(t => t.Net1 * cf.ProfitStop.Contracts));
            foreach (var h in new[] { cf.MainHorizon, cf.MonthHorizon })
            {
                CsAgg A = aggs.First(a => a.Variant == v.Key && a.Exit == cf.MainExit && a.Qty == cf.ProfitStop.Contracts && a.Fill == "main" && a.Mode == "OpenSure" && a.H == h);
                CsAgg B = aggs.First(a => a.Variant == v.Key && a.Exit == cf.MainExit && a.Qty == cf.ProfitStop.Contracts && a.Fill == "main" && a.Mode == "OpenSure+Gewinnstopp" && a.H == h);
                pstop.Add(new CsProfitStopRow(v.Key, "ohne", h, A.N, A.Passed, A.Lost, A.Open, 0, 0m, Math.Round(tkA.Sum(t => t.Net1) * cf.ProfitStop.Contracts, 2), ddA));
                pstop.Add(new CsProfitStopRow(v.Key, $"≥ {cf.ProfitStop.MinTrades} Trades und ≥ +{cf.ProfitStop.R:0.#}R", h, B.N, B.Passed, B.Lost, B.Open, blocked.Count,
                    Math.Round(blocked.Sum(s => s.T.Net1) * cf.ProfitStop.Contracts, 2), Math.Round(tkB.Sum(t => t.Net1) * cf.ProfitStop.Contracts, 2), ddB));
            }
        }

        // ---------------- Robustheit: EV-Test (Holm), Monte Carlo, nicht überlappend
        var raw = new List<(string V, string X, decimal Mean, decimal Total, double P)>();
        foreach (var v in hVariants)
            foreach (var x in cf.Exits)
            {
                var (tk, _) = LtDayControl.Continuous(days, In(v.Key, x.Key, "main"), noRules);
                var dn = tk.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Net1));
                var series = days.Select(d => dn.GetValueOrDefault(d)).ToList();
                raw.Add((v.Key, x.Key, series.Average(), series.Sum(), LucidV3Analytics.BootstrapP(series, cf.Bootstrap.Resamples, cf.Bootstrap.BlockDays, cf.Bootstrap.Seed)));
            }
        var holm = LucidV3Analytics.Holm(raw.Select(x => x.P).ToList());
        var tests = raw.Select((x, k) => new CsTest(x.V, x.X, Math.Round(x.Mean, 2), Math.Round(x.Total, 2), Math.Round(x.P, 4), Math.Round(holm[k], 4), holm[k] < cf.Bootstrap.Alpha)).ToList();

        var mcH = new[] { cf.MainHorizon, cf.MonthHorizon };
        var mcLen = mcH.ToDictionary(h => h, h => (int)Median(starts[h].Select(i => (decimal)(L21End(days, i, h) - i)).ToList())!.Value);
        var paths = mcH.ToDictionary(h => h, h =>
        {
            var rng = new Random(cf.MonteCarlo.Seed + h);
            return Enumerable.Range(0, cf.MonteCarlo.Paths).Select(_ => LucidV3Analytics.BlockPath(rng, days.Count, mcLen[h], cf.MonteCarlo.BlockDays)).ToList();
        });
        var synth = Enumerable.Range(0, mcLen.Values.Max()).Select(k => "x" + k.ToString("000", Inv)).ToList();
        var mcJobs = hVariants.SelectMany(v => cf.Contracts.Select(q => (V: v.Key, Q: q))).ToList();
        var mcBag = new ConcurrentBag<CsMcRow>();
        Parallel.ForEach(mcJobs, po, j =>
        {
            var by = In(j.V, cf.MainExit, "main");
            decimal cost = CsVetoCost(tick, pv, fee, 1, cf.StressBufferTicks);
            foreach (var h in mcH)
            {
                int len = mcLen[h], pass = 0, lost = 0, open = 0, stuck = 0;
                foreach (var path in paths[h])
                {
                    var map = new Dictionary<string, List<LtTrade>>();
                    for (int k = 0; k < len; k++) if (by.TryGetValue(days[path[k]], out var l)) map[synth[k]] = l;
                    var cfgL = L21Cfg(LtOpenLoss.OpenSure, j.Q, cost, pv, 1, tick, new LtControlRules(int.MaxValue, null, rDict, true, cost, null, 0, false));
                    var r = LucidTraderEngine.Run(profile, synth, map, 0, cfgL, len);
                    if (r.EvalStatus == LucidTraderEngine.Passed) pass++; else if (r.EvalStatus == LucidTraderEngine.Failed) lost++; else { open++; if (CsStuck(r)) stuck++; }
                }
                mcBag.Add(new CsMcRow(j.V, cf.MainExit, j.Q, h, len, paths[h].Count, pass, lost, open, stuck));
            }
        });
        var mc = mcBag.OrderBy(r => r.Variant).ThenBy(r => r.H).ThenBy(r => r.Qty).ToList();
        var non = new List<CsNonOverlap>();
        foreach (var h in mcH)
        {
            var pick = new List<int>(); DateTime next = DateTime.MinValue;
            foreach (var i in starts[h]) { if (D(days[i]) < next) continue; pick.Add(starts[h].IndexOf(i)); next = D(days[i]).AddDays(h); }
            foreach (var v in hVariants)
                foreach (var q in sizes)
                {
                    var l = keep[(v.Key, cf.MainExit, q, "none", h)];
                    non.Add(new CsNonOverlap(v.Key, q, h, pick.Count, pick.Count(k => l[k].EvalStatus == LucidTraderEngine.Passed), pick.Count(k => l[k].EvalStatus == LucidTraderEngine.Failed), pick.Count(k => l[k].EvalStatus == LucidTraderEngine.Incomplete && CsStuck(l[k]))));
                }
        }

        // ---------------- Spur T (echte Ticks)
        var ticks = new List<CsTickTrack>();
        var tRes = new List<CsSessionResult>();
        try { ticks = TickTrack(cf, prm, instrument, inventory, dir, tRes, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { notes.Add("Spur T fehlgeschlagen: " + ex.Message); }

        // ---------------- Beispiele für Direktlinks
        var examples = new List<CsExample>();
        {
            var main = Tr(cf.MainVariant, cf.MainExit, "main");
            if (main.FirstOrDefault(q => q.T is { ExitReason: "TakeProfit" }) is { } w)
                examples.Add(new("winner", $"Gewinner {w.S.Combo} {(w.S.Long ? "Long" : "Short")} {w.T!.Net:+0.00;-0.00} USD", DayOf(w.Ss), w.Ss.W.Key, w.S.Id, w.S.ReactionId, null, cf.MainVariant, cf.MainExit));
            if (main.FirstOrDefault(q => q.T is { ExitReason: "StopLoss" }) is { } lo)
                examples.Add(new("loser", $"Verlierer {lo.S.Combo} {(lo.S.Long ? "Long" : "Short")} {lo.T!.Net:+0.00;-0.00} USD", DayOf(lo.Ss), lo.Ss.W.Key, lo.S.Id, lo.S.ReactionId, null, cf.MainVariant, cf.MainExit));
            foreach (var o in sessOut)
            {
                var r = o.R.Reactions.FirstOrDefault(r => r.EndReason == "WINDOW" && r.SignalIds.Count == 0 && r.Evidence.Count > 0);
                if (r is null) continue;
                examples.Add(new("rejected", $"Abgelehnt: nur {string.Join("+", r.Evidence.Select(e => e.Kind).Distinct())} – 5-Minuten-Fenster ohne 2. unabhängige Bestätigung abgelaufen",
                    DayOf(o.S), o.S.W.Key, null, r.Id, null, cf.MainVariant, cf.MainExit));
                break;
            }
            var acc = keep[(cf.MainVariant, cf.MainExit, cf.DefaultContracts, "none", cf.MainHorizon)];
            foreach (var r in acc)
            {
                var vs = r.Skips.FirstOrDefault(s => s.Code == "ACCOUNT_VETO");
                if (vs is null) continue;
                var o = sessOut.FirstOrDefault(o => o.R.Signals.Any(s => s.Id == vs.Id));
                examples.Add(new("blocked", $"Konto-Veto bei {cf.DefaultContracts} MNQ (Start {r.Start}): Stoprisiko ≥ Abstand zur Verlustgrenze", vs.Day, o?.S.W.Key ?? "", vs.Id,
                    o?.R.Signals.First(s => s.Id == vs.Id).ReactionId, r.Start, cf.MainVariant, cf.MainExit));
                break;
            }
        }

        // ---------------- Daten-Hash (Footprint-Index + Kerzendateien)
        string dataHash;
        {
            var sb = new StringBuilder();
            var idx = Path.Combine(_footprintDir, "index.json");
            if (File.Exists(idx)) sb.Append(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(idx))));
            foreach (var k in new[] { "London", "NewYork" }) { var p = Path.Combine(_candleDir, $"MNQ_1m_{k}.csv"); if (File.Exists(p)) sb.Append(new FileInfo(p).Length).Append(k); }
            dataHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
        }
        notes.Add($"{days.Count} Börsentage ({days[0]} – {days[^1]}), {all.Count} Sessions; bekannte Forschungsdaten, kein Holdout. Überlappende Fenster sind nicht unabhängig.");
        notes.Add("Spur H = Minutenschluss-Näherung: C ist dort nie auswertbar; A erst ab der 100. Sessionkerze (kein Vorlauf). H und T werden nie gepoolt.");
        notes.Add($"R je MNQ = {rPer:0.00} USD (40 Ticks × {tick * pv:0.00} + 2 × {fee:0.00} + 2 × 1 Tick); Veto-Kosten je MNQ = {CsVetoCost(tick, pv, fee, 1, cf.StressBufferTicks):0.00} USD inkl. {cf.StressBufferTicks} Ticks Stresspuffer.");
        notes.Add("Funded nicht ausgewertet (Freeze §7): Bericht = nur Evaluation; erste Auszahlung und Verluste nach Bestehen: nicht ausgewertet.");
        notes.Add($"Monte Carlo: {cf.MonteCarlo.Paths} Pfade, Blöcke zu {cf.MonteCarlo.BlockDays} Börsentagen (London+NY gemeinsam), Seeds fest; Anteil der Pfade, keine Zukunftswahrscheinlichkeit.");
        var hTotal = sessOut.Sum(o => o.R.Signals.Count);
        var run = new CsRun(runId, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv), cf.Version, cfgHash, dataHash, cf, profile, tick, pv, days.Count, days[0], days[^1],
            CsFills.ToList(), inventory, checks, (tRes.Count > 0 ? counts.Append(Counts("T", tRes, cf.Variants.Where(v => v.Track == "T").ToList(), tRes.Count)) : counts).ToList(),
            quality, cont, flips, probeAgg, combos, third, startsPerH, excludedPerH, aggs, trans, mc, tests, non, pstop, ticks, examples, notes, Math.Round(sw.Elapsed.TotalSeconds, 1));
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, Json));
        return run;
    }

    private static CsAgg CsAggOf(string v, string x, int q, string f, string mode, int h, List<LtResult> list, int notCovered)
    {
        var pass = list.Where(r => r.EvalStatus == LucidTraderEngine.Passed).ToList();
        var cals = pass.Select(r => (decimal)((D(r.PassDay!) - D(r.Start)).Days + 1)).ToList();
        decimal Mean(IEnumerable<decimal> xs) { var l = xs.ToList(); return l.Count > 0 ? Math.Round(l.Average(), 2) : 0m; }
        return new CsAgg(v, x, q, f, mode, h, list.Count, notCovered, pass.Count, list.Count(r => r.EvalStatus == LucidTraderEngine.Failed),
            list.Count(r => r.EvalStatus == LucidTraderEngine.Incomplete), list.Sum(r => r.DllHitsEval), list.Sum(r => r.Vetoes), list.Sum(r => r.GapOverruns), Median(cals),
            Mean(list.Select(r => (decimal)r.EvalTradingDays)), Mean(list.Select(r => (decimal)r.EvalTrades)), Mean(list.Select(r => r.MinBufferEval)),
            Mean(list.Select(r => r.Taken.Where(t => t.Phase == "Evaluation").Sum(t => t.Net))), list.Count(r => r.Vetoes > 0), list.Count(r => r.DllHitsEval > 0),
            list.Count(r => r.EvalStatus == LucidTraderEngine.Failed && r.EvalCertainty != "sicher"), list.Count(r => r.EvalStatus == LucidTraderEngine.Incomplete && CsStuck(r)));
    }

    /// <summary>Offen, aber festgefahren: die letzte Entscheidung im Fenster war ein Konto-Veto (kein Trade danach) – bei dieser Größe praktisch nicht mehr bestehbar.</summary>
    internal static bool CsStuck(LtResult r)
    {
        var ls = r.Skips.Where(x => x.Phase == "Evaluation").LastOrDefault();
        if (ls is null || ls.Code != "ACCOUNT_VETO") return false;
        var lt = r.Taken.Where(x => x.Phase == "Evaluation").LastOrDefault();
        return lt is null || string.CompareOrdinal(ls.Day, lt.Day) > 0 || (ls.Day == lt.Day && ls.Id > lt.Id);
    }

    private static CsCounts Counts(string track, List<CsSessionResult> rs, List<CsCfgVariant> variants, int days)
    {
        var rx = rs.SelectMany(r => r.Reactions).ToList();
        var sig = rs.SelectMany(r => r.Signals).ToList();
        string Var(int th) => variants.FirstOrDefault(v => v.Votes == th)?.Key ?? $"{track}{th}";
        var kindStatus = new Dictionary<string, Dictionary<string, int>>();
        foreach (var k in new[] { "A", "B", "C", "D" })
            kindStatus[k] = rx.Where(r => r.FirstConfAt is not null).GroupBy(r => r.Evidence.Any(e => e.Kind == k) ? "erfüllt" : r.NotEvaluable.Contains(k) ? "nicht auswertbar" : "nicht erfüllt")
                .ToDictionary(g => g.Key, g => g.Count());
        int raw3 = rx.Count(r => r.MergeBlocked.Contains(3) || r.SignalIds.ContainsKey(3));
        return new CsCounts(track, rs.Count, rx.Count, rx.GroupBy(r => r.EndReason ?? "–").ToDictionary(g => g.Key, g => g.Count()),
            rx.GroupBy(r => r.State).ToDictionary(g => g.Key, g => g.Count()), rx.Count(r => r.FirstConfAt is not null),
            rs.SelectMany(r => r.Evidence).GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count()), rs.Sum(r => r.Rejected.Count(x => x.Kind == "A")), kindStatus,
            sig.GroupBy(s => Var(s.Threshold)).ToDictionary(g => g.Key, g => g.Count()), sig.GroupBy(s => Var(s.Threshold)).ToDictionary(g => g.Key, g => g.Select(s => s.ReactionId).Distinct().Count()),
            sig.GroupBy(s => Var(s.Threshold)).ToDictionary(g => g.Key, g => g.Select(s => s.DecidedAt.UtcDateTime.Date).Distinct().Count()),
            variants.ToDictionary(v => v.Key, v => rx.Count(r => r.MergeBlocked.Contains(v.Votes) && !r.SignalIds.ContainsKey(v.Votes))), raw3, sig.Count(s => s.Threshold == 3),
            sig.GroupBy(s => Var(s.Threshold)).ToDictionary(g => g.Key, g => g.GroupBy(s => s.Combo).ToDictionary(x => x.Key, x => x.Count())));
    }

    private static CsJournalRow Journal(CsSignal s, Sess ss, CsSimTrade? t, string? skip, string v, string x, decimal? netOpt, List<CsProbe> probe, decimal tick) =>
        new(s.Id, s.ReactionId, v, x, DayOf(ss), ss.W.Key, s.Long, Iso(s.DecidedAt), Iso(s.FirstConfAt), s.Combo, s.Votes, s.RawKinds, s.RawSignals, string.Join(", ", s.ZoneTypes),
            s.RefPrice, s.Extreme, t is null ? null : Iso(t.EntryUtc), t?.Entry, t?.Stop, t?.Target, t is null ? null : Iso(t.ExitUtc), t?.Exit, t?.ExitReason, t?.Ambiguous ?? false,
            t?.Gross, t?.Fees, t?.Slippage, t?.Net, netOpt, t is null ? null : Math.Round(t.MfePoints / tick, 1), t is null ? null : Math.Round(t.MaePoints / tick, 1),
            t is null ? null : Math.Round(t.HeldMinutes, 1), skip, probe, t?.RPoints, t?.MaePoints, t?.OpenSurePoints, t?.OpenMaxPoints);

    private static object SessionDoc(CsSessionResult r, decimal tick) => new
    {
        zones = r.Zones,
        evidence = r.Evidence.Select(e => new { e.Id, e.Kind, e.Long, e.Bar, e.EventBar, knownAt = Iso(e.KnownAt), e.Price, e.PriceHi, e.Source, e.Quality, e.Detail, e.Volume, e.Threshold,
            e.TradeIndex, revokedAt = e.RevokedAt is { } ra ? Iso(ra) : null, e.RevokeReason }),
        reactions = r.Reactions.Select(x => new
        {
            x.Id, x.Long, x.Lo, x.Hi, x.ZoneIds, x.ZoneTypes, x.TouchBar, touchAt = Iso(x.TouchAt), x.Extreme, firstConfAt = x.FirstConfAt is { } fc ? Iso(fc) : null,
            windowEnd = x.WindowEnd is { } we ? Iso(we) : null, x.State, x.EndReason, endAt = x.EndAt is { } ea ? Iso(ea) : null, evidence = x.Evidence.Select(e => e.Id),
            steps = x.Steps.Select(st => new { at = Iso(st.At), st.Kind, st.Text }), signals = x.SignalIds,
            status = new[] { "A", "B", "C", "D" }.ToDictionary(k => k, k => x.Evidence.Any(e => e.Kind == k) ? "erfüllt" : x.NotEvaluable.Contains(k) ? "nicht auswertbar" : "nicht erfüllt"),
            mergeBlocked = x.MergeBlocked,
        }),
        signals = r.Signals.Select(s => new { s.Id, s.ReactionId, s.Threshold, s.Long, s.Bar, decidedAt = Iso(s.DecidedAt), s.RefPrice, s.Extreme, s.Votes, s.RawKinds, s.RawSignals,
            s.Combo, s.EvidenceIds, firstConfAt = Iso(s.FirstConfAt), s.ByC, s.TriggerTrade }),
        haMarks = r.HaMarks,
        vwap = r.Vwap, delta = r.Delta, cvd = r.Cvd, haEvaluable = r.HaEvaluable, unavailable = r.Unavailable,
        rejected = r.Rejected.Select(x => new { x.Bar, knownAt = Iso(x.KnownAt), x.Kind, x.Text }),
    };

    // ------------------------------------------------------------------ Spur T
    private List<CsTickTrack> TickTrack(CsConfigFile cf, CsParams prm, InstrumentProfile instrument, List<CsInvRow> inventory, string runDir, List<CsSessionResult> tOut, CancellationToken ct)
    {
        var res = new List<CsTickTrack>();
        var inv = TickSessionInventory.Build(CaptureRoot, TickCacheDir, _plan, instrument.TickSize);
        foreach (var s in inv.Sessions)
            inventory.Add(new CsInvRow("T", s.Day, s.Key, s.Status, s.Use, (int)Math.Round((DateTimeOffset.Parse(s.EndUtc, Inv) - DateTimeOffset.Parse(s.StartUtc, Inv)).TotalMinutes), 0,
                $"Mitschnitt {s.CaptureId}/{s.SourceFile}", $"{s.Evidence}; Trades {s.SessionTrades:N0}; Vorlauf {s.WarmupMinutes:0} min" + (s.DuplicateOf is { } d ? $"; Doppel von {d}" : "")));
        decimal tick = instrument.TickSize, pv = instrument.PointValue, fee = cf.FeePerSideUsd, grid = tick * cf.A.Scale1m;
        foreach (var ts in inv.Sessions.Where(s => s.Status == TickSessionInventory.Suitable && s.DuplicateOf is null))
        {
            ct.ThrowIfCancellationRequested();
            var day = DateOnly.ParseExact(ts.Day, "yyyy-MM-dd", Inv);
            var w = _plan.WindowsFor(day).First(x => x.Key == ts.Key);
            int scale = ts.Key == "London" ? cf.C.ScaleLondon : cf.C.ScaleNewYork;
            var from = ts.CoverageFromUtc is { } cfu ? DateTimeOffset.Parse(cfu, Inv) : w.StartUtc.AddMinutes(-30);
            var trades = TickSessionInventory.LoadTicks(CaptureRoot, ts.CaptureId, ts.SourceFile, from, w.EndUtc, "MNQ").Where(t => t.Timestamp < w.EndUtc).ToList();
            var bars = new List<Candle>(); var fps = new List<MinuteFootprint?>();
            foreach (var g in trades.GroupBy(t => new DateTimeOffset(t.Timestamp.UtcTicks - t.Timestamp.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero)))
            {
                var l = g.ToList();
                bars.Add(new Candle { Symbol = "MNQ", OpenTime = g.Key, CloseTime = g.Key.AddMinutes(1), Open = l[0].Price, High = l.Max(x => x.Price), Low = l.Min(x => x.Price), Close = l[^1].Price, Volume = l.Sum(x => x.Volume) });
                var lv = l.GroupBy(x => x.Price).OrderBy(p => p.Key).Select(p => (p.Key, p.Where(x => x.Aggressor == AggressorSide.Sell).Sum(x => x.Volume), p.Where(x => x.Aggressor == AggressorSide.Buy).Sum(x => x.Volume), p.Count())).ToList();
                fps.Add(new MinuteFootprint(lv.Sum(x => x.Item3), lv.Sum(x => x.Item2), lv));
            }
            int s0 = bars.FindIndex(b => b.OpenTime >= w.StartUtc);
            if (s0 < 0) continue;
            var inT = new CsInput(ts.Key, day, bars, fps, tick, grid, w.CloseOutUtc, null, null, s0, trades, scale);
            var inH = inT with { Trades = null };
            int e1 = 9_000_000, r1 = 900_000, g1 = 900_000, e2 = 9_500_000, r2 = 950_000, g2 = 950_000;
            var rt = new ConfluenceScalperV1(prm, cf.Variants.Where(v => v.Track == "T").Select(v => v.Votes).ToList()).Run(inT, ref e1, ref r1, ref g1);
            var rh = new ConfluenceScalperV1(prm, cf.Variants.Where(v => v.Track == "H").Select(v => v.Votes).ToList()).Run(inH, ref e2, ref r2, ref g2);
            tOut.Add(rt);
            var x2 = Spec(cf.Exits.First(x => x.Key == cf.MainExit));
            var sigs = new List<CsTSignal>();
            foreach (var s in rt.Signals)
            {
                int fill = s.TriggerTrade is { } tt ? (int)tt + 1 : trades.FindIndex(t => t.Timestamp >= s.DecidedAt);
                decimal? st = s.Long ? s.Extreme - tick : s.Extreme + tick;
                var t = ConfluenceExitSim.RunTicks(trades, fill, w.CloseOutUtc, s.Long, x2.Structural ? st : null, x2, new CsFillCfg(tick, pv, fee, 1), out var why);
                var pr = t is null ? new List<CsProbe>() : ConfluenceExitSim.ProbeTicks(trades, fill, w.EndUtc, s.Long, t.Entry, cf.CounterCheck.LevelsTicks, cf.CounterCheck.StopTicks, tick,
                    cf.CounterCheck.Minutes.Max(), t.HeldMinutes);
                sigs.Add(new CsTSignal(cf.Variants.First(v => v.Track == "T" && v.Votes == s.Threshold).Key, s.Id, s.ReactionId, Iso(s.DecidedAt), s.Long, s.Combo, s.ByC, t?.Entry, t?.Net,
                    t?.ExitReason, why, pr.ToDictionary(p => p.LevelTicks.ToString(Inv), p => p.Category + (p.Minute is { } m ? $"@{m}" : ""))));
            }
            // Gegenprobe Minutenschluss: Reaktionen sind in beiden Läufen identisch gebaut (Berührung am 1m-Schluss) → Abgleich über Berührung, Richtung, Band
            var cmp = new List<CsTCompare>();
            foreach (var r in rt.Reactions.Where(r => r.SignalIds.Count > 0)
                         .Concat(rh.Reactions.Where(r => r.SignalIds.Count > 0)).GroupBy(r => (r.TouchBar, r.Long, r.Lo, r.Hi)))
            {
                var a = rt.Reactions.FirstOrDefault(x => x.TouchBar == r.Key.TouchBar && x.Long == r.Key.Long && x.Lo == r.Key.Lo && x.Hi == r.Key.Hi);
                var b = rh.Reactions.FirstOrDefault(x => x.TouchBar == r.Key.TouchBar && x.Long == r.Key.Long && x.Lo == r.Key.Lo && x.Hi == r.Key.Hi);
                string? At(CsSessionResult rr, CsReaction? x, int th) => x is not null && x.SignalIds.TryGetValue(th, out var id) ? Iso(rr.Signals.First(q => q.Id == id).DecidedAt) : null;
                string Ch(string? h, string? t) => h is null && t is null ? "–" : h is null ? "erscheint nur mit Ticks" : t is null ? "verschwindet mit Ticks" : h == t ? "gleich" :
                    string.CompareOrdinal(t, h) < 0 ? "früher mit Ticks" : "später mit Ticks";
                string h2 = At(rh, b, 2) ?? "", t2 = At(rt, a, 2) ?? "", h3 = At(rh, b, 3) ?? "", t3 = At(rt, a, 3) ?? "";
                cmp.Add(new CsTCompare(r.Key.TouchBar, Iso(bars[r.Key.TouchBar].CloseTime), r.Key.Long, string.Join(", ", (a ?? b)!.ZoneTypes), h2 == "" ? null : h2, t2 == "" ? null : t2,
                    h3 == "" ? null : h3, t3 == "" ? null : t3, Ch(h2 == "" ? null : h2, t2 == "" ? null : t2), Ch(h3 == "" ? null : h3, t3 == "" ? null : t3)));
            }
            res.Add(new CsTickTrack(ts.Day, ts.Key, ts.CaptureId, $"4RxV Periode {cf.C.Period}, Scale {scale}; 1m Scale {cf.A.Scale1m}", trades.Count,
                rt.RxSettledAt is { } rs ? Iso(rs) : null, rt.RxBars, rt.Reactions.Count, rt.Evidence.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count()), sigs, cmp, rt.Unavailable,
                "Echte Rohtrades mit Aggressor (Live, Scale 1); 1m-Kerzen und Footprint daraus gebaut; Vorlauf ab Abschnittsbeginn nur für HA/HVN/4RxV. Einzelsession – keine Konten, nicht mit H gepoolt."));
            Directory.CreateDirectory(Path.Combine(runDir, "ticks"));
            var tdoc = new { day = ts.Day, session = ts.Key, track = "T", startUtc = Iso(w.StartUtc), endUtc = Iso(w.EndUtc), closeOutUtc = Iso(w.CloseOutUtc), tick, grid,
                rx = RxBars(trades, cf.C.Period, tick, scale, w.StartUtc, w.EndUtc), bars = bars.Skip(s0).Select((b, i) => new { t = Iso(b.OpenTime), open = b.Open, high = b.High, low = b.Low, close = b.Close,
                    delta = fps[s0 + i]?.Delta, vwap = rt.Vwap[s0 + i] }), s0, doc = SessionDoc(rt, tick), docH = SessionDoc(rh, tick),
                fp = fps.Skip(s0).Select(f => f?.Levels.GroupBy(l => Math.Floor(l.Price / grid) * grid).Select(g => new[] { g.Key, g.Sum(l => l.Bid), g.Sum(l => l.Ask) }).ToList()), signals = sigs };
            File.WriteAllText(Path.Combine(runDir, "ticks", $"{ts.Day}_{ts.Key}.json"), JsonSerializer.Serialize(tdoc, CsDocJson));
        }
        return res;
    }

    /// <summary>Geschlossene 4RxV-Bars im Sessionfenster (Kette ab Abschnittsbeginn eingeschwungen).</summary>
    private static List<object> RxBars(List<MarketTick> trades, int period, decimal tick, int scale, DateTimeOffset from, DateTimeOffset to)
    {
        var rb = new RangeXvBarBuilder("4RxV", period, tick, scale);
        var res = new List<object>();
        for (int i = 0; i < trades.Count; i++)
            if (rb.OnEvent(i, trades[i]) is { } b && rb.Settled && b.Start >= from && b.Start < to)
                res.Add(new { i = b.Index, t = Iso(b.Start), closedAt = b.ClosedAtTime is { } c ? Iso(c) : null, open = b.Open, high = b.High, low = b.Low, close = b.Close, delta = b.Delta, volume = b.Volume });
        return res;
    }

    // ------------------------------------------------------------------ Leser
    public CsRun? GetCs(string id)
    {
        if (!ValidCsId(id)) return null;
        var p = Path.Combine(CsDir, id, "summary.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<CsRun>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<CsRunSummary> ListCs()
    {
        if (!Directory.Exists(CsDir)) return Array.Empty<CsRunSummary>();
        return Directory.GetDirectories(CsDir, "cs1-*").OrderByDescending(x => x).Select(d => GetCs(Path.GetFileName(d))).Where(r => r is not null)
            .Select(r => new CsRunSummary(r!.RunId, r.CreatedUtc, r.Version, r.Counts.FirstOrDefault(c => c.Track == "H")?.Signals.GetValueOrDefault(r.Config.MainVariant) ?? 0,
                r.Quality.FirstOrDefault(q => q.Variant == r.Config.MainVariant && q.Exit == r.Config.MainExit && q.Fill == "main")?.Net ?? 0m)).ToList();
    }

    private static bool CsKeys(CsRun run, string v, string x) => run.Config.Variants.Any(q => q.Key == v && q.Track == "H") && run.Config.Exits.Any(q => q.Key == x);

    public IReadOnlyList<CsJournalRow>? CsJournal(string id, string v, string x)
    {
        var run = GetCs(id);
        if (run is null || !CsKeys(run, v, x)) return null;
        var p = Path.Combine(CsDir, id, $"journal.{v}.{x}.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<List<CsJournalRow>>(File.ReadAllText(p), Json) : null;
    }

    public IReadOnlyList<L21Outcome>? CsOutcomes(string id, string v, string x, int q, int h)
    {
        var run = GetCs(id);
        if (run is null || !CsKeys(run, v, x) || !run.Config.Horizons.Contains(h)) return null;
        var p = Path.Combine(CsDir, id, $"outcomes.{v}.{x}.{q}.{h}.json");
        return File.Exists(p) ? JsonSerializer.Deserialize<List<L21Outcome>>(File.ReadAllText(p), Json) : null;
    }

    /// <summary>Ein Konto im Detail (Form wie 21-Tage-Studie): Kandidaten aus dem gespeicherten Journal (Hauptfüllung) neu gerechnet.</summary>
    public object? CsAccount(string id, string v, string x, string start, int q, int h)
    {
        var run = GetCs(id);
        if (run is null || !CsKeys(run, v, x) || q is < 1 or > 40 || h is < 1 or > 60) return null;
        var rows = CsJournal(id, v, x);
        if (rows is null) return null;
        var ex = run.Config.Exits.First(e => e.Key == x);
        decimal tick = run.TickSize, pv = run.PointValue;
        var by = rows.Where(r => r.Net is not null).Select(r => new LtTrade(r.SignalId, r.Day, r.Session, DateTimeOffset.Parse(r.EntryUtc!, Inv), DateTimeOffset.Parse(r.ExitUtc!, Inv), r.Long,
                r.Entry!.Value, r.Stop!.Value, r.Target, r.Exit!.Value, r.ExitReason!, r.Net!.Value, r.Fees!.Value, r.RPoints ?? 0m, r.MaePoints ?? 0m, r.OpenSurePoints ?? 0m,
                r.OpenMaxPoints ?? 0m, r.Ambiguous, v, r.DecisionRiskPoints ?? (ex.StopTicks ?? 40) * tick))
            .GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));
        var days = Sessions("MNQ").Select(DayOf).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList();
        int i = days.IndexOf(start);
        if (i < 0) return null;
        decimal cost = CsVetoCost(tick, pv, run.Config.FeePerSideUsd, 1, run.Config.StressBufferTicks);
        var rDict = days.ToDictionary(d => d, _ => (decimal?)CsRPerContract(tick, pv, run.Config.FeePerSideUsd, run.Config.CounterCheck.StopTicks, 1));
        var r = LucidTraderEngine.Run(run.Profile, days, by, i, L21Cfg(LtOpenLoss.OpenSure, q, cost, pv, 1, tick, new LtControlRules(int.MaxValue, null, rDict, true, cost, null, 0, false), keep: true),
            L21End(days, i, h));
        var ids = r.Taken.Select(t => t.Id).ToHashSet();
        var trades = by.Values.SelectMany(t => t).Where(t => ids.Contains(t.Id)).OrderBy(t => t.EntryUtc).ToList();
        var skipIds = r.Skips.Select(s => s.Id).ToHashSet();
        var skipped = by.Values.SelectMany(t => t).Where(t => skipIds.Contains(t.Id)).OrderBy(t => t.EntryUtc)
            .Select(t => new { t.Id, t.Kind, t.Day, t.Session, entryUtc = Iso(t.EntryUtc), t.Long, net1 = t.Net1, code = r.Skips.First(s => s.Id == t.Id).Code }).ToList();
        var calendar = Enumerable.Range(0, h).Select(k => D(start).AddDays(k).ToString("yyyy-MM-dd", Inv)).ToList();
        return new { model = $"{v}-{x}", start, qty = q, slip = 1, mode = "OpenSure", h, cutoff = D(start).AddDays(h - 1).ToString("yyyy-MM-dd", Inv), result = r, trades, skipped, calendar,
            dayR = calendar.ToDictionary(d => d, d => rDict.GetValueOrDefault(d)) };
    }

    /// <summary>Replay einer Session: 1m/5m, Footprint je Minute (Raster 1m Scale 4), Zonen, Bestätigungen, Reaktionen mit Schritten, Signale und Trades (Exit x).</summary>
    public object? CsSession(string id, string day, string session, string x)
    {
        var run = GetCs(id);
        if (run is null || session is not ("London" or "NewYork") || !run.Config.Exits.Any(e => e.Key == x) || day.Length != 10 || day.Any(c => !(char.IsDigit(c) || c == '-'))) return null;
        var p = Path.Combine(CsDir, id, "sessions", $"{day}_{session}.json");
        if (!File.Exists(p)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(p));
        var s = Sessions("MNQ").FirstOrDefault(q => DayOf(q) == day && q.W.Key == session);
        if (s is null) return null;
        decimal grid = run.TickSize * run.Config.A.Scale1m;
        var map = Footprint(s);
        var b = s.Bars;
        var fives = new List<object>();
        for (var t5 = s.W.StartUtc; t5 < s.W.EndUtc; t5 = t5.AddMinutes(5))
        {
            var g = b.Where(q => q.OpenTime >= t5 && q.OpenTime < t5.AddMinutes(5)).ToList();
            if (g.Count == 0) continue;
            fives.Add(new { t = Iso(t5), close = Iso(t5.AddMinutes(5)), open = g[0].Open, high = g.Max(q => q.High), low = g.Min(q => q.Low), closePx = g[^1].Close, complete = g.Count == 5 });
        }
        var trades = new List<CsJournalRow>();
        foreach (var v in run.Config.Variants.Where(q => q.Track == "H"))
            trades.AddRange((CsJournal(id, v.Key, x) ?? new List<CsJournalRow>()).Where(r => r.Day == day && r.Session == session));
        return new
        {
            day, session, track = "H", startUtc = Iso(s.W.StartUtc), endUtc = Iso(s.W.EndUtc), closeOutUtc = Iso(s.W.CloseOutUtc), tick = run.TickSize, grid,
            bars = b.Select(q => new { t = Iso(q.OpenTime), open = q.Open, high = q.High, low = q.Low, close = q.Close }),
            fives,
            footprint = b.Select(q => map.TryGetValue(q.OpenTime, out var m) ? m.Levels.GroupBy(l => Math.Floor(l.Price / grid) * grid).OrderBy(g => g.Key).Select(g => new[] { g.Key, g.Sum(l => l.Bid), g.Sum(l => l.Ask) }).ToList() : null),
            detail = doc.RootElement.Clone(),
            trades,
        };
    }

    /// <summary>Spur-T-Session (echte Ticks) eines Laufs.</summary>
    public string? CsTickSession(string id, string day, string session)
    {
        if (!ValidCsId(id) || session is not ("London" or "NewYork") || day.Length != 10 || day.Any(c => !(char.IsDigit(c) || c == '-'))) return null;
        var p = Path.Combine(CsDir, id, "ticks", $"{day}_{session}.json");
        return File.Exists(p) ? File.ReadAllText(p) : null;
    }
}
