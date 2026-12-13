using System.Globalization;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.Alpha;

/// <summary>Kennzahlen einer chronologischen Tradefolge (1 Kontrakt × Contracts, nach Gebühren und Slippage).</summary>
public sealed record AlphaStats(int Trades, decimal Net, decimal Gross, decimal Fees, decimal? ProfitFactor, decimal WinRate, decimal Expectancy, decimal MaxDrawdown,
    decimal AvgWin, decimal AvgLoss, decimal AvgRMultiple, int Ambiguous, int Days, int TradeDays);

/// <summary>Robustheit ohne neue Simulation: Ergebnis ohne die besten Trades/Tage/Monate und je Teilmenge.</summary>
public sealed record AlphaRobust(decimal NetNoBest1, decimal NetNoBest3, decimal NetNoBest5, decimal NetNoBest10, decimal NetNoBestDay, decimal NetNoBest3Days,
    decimal NetNoBest5Days, decimal NetNoBestMonth, int PositiveMonths, int Months, string? BestDay, decimal BestDayNet, decimal BestDayShare);

public sealed record AlphaSplit(string Key, int Trades, decimal Net, decimal? ProfitFactor, decimal WinRate);

/// <summary>Kompakter Trade für Ergebnisspeicher und Trade Explorer (Replay wird deterministisch aus Konfiguration + Signal rekonstruiert).</summary>
public sealed record AlphaTradeRow(int SignalId, string Kind, string Session, string Day, bool Long, string EntryUtc, string ExitUtc, decimal Entry, decimal Stop, decimal? Target,
    decimal Exit, string ExitReason, decimal Net, decimal RPoints, decimal Mfe, decimal Mae, bool Ambiguous);

public sealed record AlphaResult(string Hash, AlphaSpec Spec, string Label, AlphaStats Stats, AlphaRobust Robust, List<AlphaSplit> Splits, Dictionary<string, decimal> Months,
    int Candidates, int Simulated, Dictionary<string, int> Skips, Dictionary<string, int> Blocks, List<AlphaTradeRow> Trades, AlphaLucidResult? Lucid, double Ms);

/// <summary>Führt eine <see cref="AlphaSpec"/> aus: Signale filtern → je Signal simulieren → Tagessteuerung (eine Position) → Kennzahlen → optional Lucid-Konten.</summary>
public sealed class AlphaRunner
{
    private readonly AlphaDataSet _data;
    private readonly IReadOnlyList<AlphaSignal> _signals;
    private readonly AlphaInstrument _inst;
    private readonly string _repoRoot;
    private readonly Dictionary<string, PropFirmProfile> _profiles = new();

    public AlphaRunner(AlphaDataSet data, IReadOnlyList<AlphaSignal> signals, AlphaInstrument inst, string repoRoot)
    {
        _data = data; _signals = signals; _inst = inst; _repoRoot = repoRoot;
    }

    public AlphaDataSet Data => _data;
    public AlphaInstrument Instrument => _inst;
    public IReadOnlyList<AlphaSignal> Signals => _signals;

    public PropFirmProfile Profile(string product)
    {
        lock (_profiles)
        {
            if (_profiles.TryGetValue(product, out var p)) return p;
            string file = product == "Pro" ? "lucidpro-50k.json" : "lucidflex-50k.json";
            var prof = PropFirmProfile.Load(Path.Combine(_repoRoot, "config", "propfirms", file));
            // Flex-DLL ist laut Lucid optional (Betrag nicht veröffentlicht); 1.200 ist die vom Nutzer gewählte Einstellung → Variante ohne DLL getrennt rechnen.
            if (product == "FlexNoDll") prof = prof with { DailyLossLimit = null };
            return _profiles[product] = prof;
        }
    }

    /// <summary>Kandidaten (je Signal einzeln simuliert) einer Konfiguration – vor der Tagessteuerung. Richtung/Session werden VOR der Positionslogik gefiltert,
    /// damit eine weggelassene Position spätere Signale tatsächlich freigibt (keine nachträgliche Tabellenfilterung).</summary>
    public (List<AlphaTrade> Cands, Dictionary<string, int> Skips, int Considered) Candidates(AlphaSpec spec)
    {
        var kinds = AlphaSignals.Families[spec.Strategy];
        var sim = new AlphaSim(_inst.TickSize, _inst.PointValue, spec.FeePerSide, spec.SlipTicks);
        var res = new List<AlphaTrade>(); var skips = new Dictionary<string, int>(); int n = 0;
        foreach (var s in _signals)
        {
            if (!kinds.Contains(s.Kind)) continue;
            if (spec.Sessions != "both" && s.Session != spec.Sessions) continue;
            if (spec.Direction == "long" && !s.Long || spec.Direction == "short" && s.Long) continue;
            if (spec.ExcludeDays is { } ex && ex.Contains(s.Day)) continue;
            if (spec.ExcludeSignals is { } xs && xs.Contains(s.Id)) continue;
            n++;
            var t = sim.Simulate(_data.Sessions[s.SessionIndex], s, spec, out var why);
            if (t is null) { skips[why ?? "kein Trade"] = skips.GetValueOrDefault(why ?? "kein Trade") + 1; continue; }
            res.Add(t);
        }
        return (res, skips, n);
    }

    public LtControlRules Rules(AlphaSpec spec, decimal plannedCost) =>
        new(spec.MaxTradesPerDay ?? int.MaxValue, null, new Dictionary<string, decimal?>(), true, plannedCost,
            SupplementOnlyBeforeV1: spec.Strategy == "br0" && spec.SupplementScope != "none", SupplementScope: spec.SupplementScope ?? "day");

    public static Dictionary<string, List<LtTrade>> ByDay(IEnumerable<LtTrade> l) =>
        l.GroupBy(t => t.Day).ToDictionary(g => g.Key, g => LtDayControl.Order(g));

    public AlphaResult Run(AlphaSpec spec, bool keepTrades = true)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var (cands, skips, considered) = Candidates(spec);
        decimal plannedCost = 2m * spec.FeePerSide + 2m * 1 * _inst.TickSize * _inst.PointValue;
        var byId = cands.ToDictionary(c => c.Lt.Id);
        var free = Rules(spec, plannedCost) with { Veto = false, CostPerContract = 0m };
        var (taken, sk) = LtDayControl.Continuous(_data.Days, ByDay(cands.Select(c => c.Lt)), free, spec.Contracts);
        var blocks = sk.GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.Count());
        var trades = taken.Select(t => byId[t.Id]).ToList();
        var (stats, robust, splits, months) = Measure(trades, spec.Contracts, _data.Days.Count, _inst.PointValue);
        AlphaLucidResult? lucid = spec.Lucid is { } prod ? AlphaLucid.Run(this, spec, cands.Select(c => c.Lt).ToList(), Profile(prod), plannedCost) : null;
        var rows = keepTrades ? trades.Select(Row).ToList() : new List<AlphaTradeRow>();
        return new AlphaResult(AlphaHash.Of(spec, _data.Version), spec, spec.Label, stats, robust, splits, months, considered, cands.Count, skips, blocks, rows, lucid,
            Math.Round(sw.Elapsed.TotalMilliseconds, 1));
    }

    public static AlphaTradeRow Row(AlphaTrade t) => new(t.Signal.Id, t.Lt.Kind, t.Lt.Session, t.Lt.Day, t.Lt.Long, Iso(t.Lt.EntryUtc), Iso(t.Lt.ExitUtc), t.Lt.Entry, t.Lt.Stop,
        t.Lt.Target, t.Lt.Exit, t.Lt.ExitReason, t.Lt.Net1, t.Lt.RPoints, t.MfePoints, t.MaePoints, t.Lt.Ambiguous);

    public static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    /// <summary>Kennzahlen einer bereits sequenzierten Tradefolge.</summary>
    public static (AlphaStats, AlphaRobust, List<AlphaSplit>, Dictionary<string, decimal>) Measure(IReadOnlyList<AlphaTrade> trades, int qty, int days, decimal pv)
    {
        var nets = trades.Select(t => t.Lt.Net1 * qty).ToList();
        decimal net = nets.Sum(), fees = trades.Sum(t => t.Lt.Fees1 * qty);
        decimal win = nets.Where(x => x > 0).Sum(), loss = -nets.Where(x => x < 0).Sum();
        decimal peak = 0m, eq = 0m, dd = 0m;
        foreach (var x in nets) { eq += x; peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq); }
        int nw = nets.Count(x => x > 0), nl = nets.Count(x => x < 0);
        decimal avgR = trades.Count == 0 ? 0m : trades.Average(t => t.Lt.RPoints > 0 ? t.Lt.Net1 / (t.Lt.RPoints * pv) : 0m);   // Netto in R (R = Stopabstand × Punktwert)
        var stats = new AlphaStats(trades.Count, R2(net), R2(net + fees), R2(fees), loss > 0 ? R2(win / loss) : null, trades.Count == 0 ? 0m : R2(100m * nw / trades.Count),
            trades.Count == 0 ? 0m : R2(net / trades.Count), R2(dd), nw == 0 ? 0m : R2(win / nw), nl == 0 ? 0m : R2(-loss / nl), Math.Round(avgR, 3), trades.Count(t => t.Lt.Ambiguous), days,
            trades.Select(t => t.Lt.Day).Distinct().Count());
        var sorted = nets.OrderByDescending(x => x).ToList();
        decimal NoBest(int n) => R2(net - sorted.Take(n).Where(x => x > 0).Sum());
        var byDay = trades.GroupBy(t => t.Lt.Day).Select(g => (Day: g.Key, Net: g.Sum(t => t.Lt.Net1 * qty))).OrderByDescending(x => x.Net).ToList();
        decimal NoBestDays(int n) => R2(net - byDay.Take(n).Where(x => x.Net > 0).Sum(x => x.Net));
        var months = trades.GroupBy(t => t.Lt.Day[..7]).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => R2(g.Sum(t => t.Lt.Net1 * qty)));
        decimal bestMonth = months.Count == 0 ? 0m : Math.Max(0m, months.Values.Max());
        var bd = byDay.FirstOrDefault();
        var robust = new AlphaRobust(NoBest(1), NoBest(3), NoBest(5), NoBest(10), NoBestDays(1), NoBestDays(3), NoBestDays(5), R2(net - bestMonth),
            months.Count(m => m.Value > 0), months.Count, bd.Day, R2(bd.Net), net > 0 && bd.Net > 0 ? R2(100m * bd.Net / net) : 0m);
        var splits = new List<AlphaSplit>();
        void Add(string key, Func<AlphaTrade, bool> f)
        {
            var l = trades.Where(f).Select(t => t.Lt.Net1 * qty).ToList();
            decimal w = l.Where(x => x > 0).Sum(), lo = -l.Where(x => x < 0).Sum();
            splits.Add(new AlphaSplit(key, l.Count, R2(l.Sum()), lo > 0 ? R2(w / lo) : null, l.Count == 0 ? 0m : R2(100m * l.Count(x => x > 0) / l.Count)));
        }
        Add("Long", t => t.Lt.Long); Add("Short", t => !t.Lt.Long);
        Add("London", t => t.Lt.Session == "London"); Add("New York", t => t.Lt.Session == "NewYork");
        Add("V1", t => t.Lt.Kind == "V1"); Add("OIP-P", t => t.Lt.Kind == "OIP-P");
        foreach (var dow in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
            Add(CultureInfo.GetCultureInfo("de-DE").DateTimeFormat.GetDayName(dow), t => DateTime.ParseExact(t.Lt.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayOfWeek == dow);
        Add("Entwicklung bis 31.08.", t => string.CompareOrdinal(t.Lt.Day, "2026-09-01") < 0);
        Add("ab 01.09.", t => string.CompareOrdinal(t.Lt.Day, "2026-09-01") >= 0);
        return (stats, robust, splits, months);
    }

    private static decimal R2(decimal d) => Math.Round(d, 2);
}
