using System.Globalization;
using System.Text.Json;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;

namespace TradingBot.DevDashboard.Services.Research;

public sealed record SearchTrade(int Index, string Day, string Side, string EntryUtc, decimal Entry, string ExitUtc, decimal Exit, decimal Stop, decimal Target,
    decimal Net, string Exit_, bool Ambiguous);

public sealed record SearchFigures(int Days, int Trades, decimal Net, decimal? AvgNet, decimal? ProfitFactor, decimal MaxDrawdown, int LongestLosingStreak,
    int Wins, int Ambiguous, int OppositeSignalExits, decimal? NetWithoutBestDay, string? BestDay, decimal? BestDayNet, decimal? NetWithoutBestTrade);

public sealed record SearchCell(string ConfigId, string Label, string Session, string Period, decimal SlippageTicks, SearchFigures Figures,
    int Signals, int InvalidStopSkips, int MissedEntrySkips, int ShadowMismatch, IReadOnlyList<SearchTrade> Trades);

public sealed record StrategySearchResult(string RunId, string CreatedUtc, string Freeze, string DataNote, IReadOnlyDictionary<string, string> Periods,
    IReadOnlyDictionary<string, int> DaysPerSessionPeriod, decimal FeePerSide, decimal SlippageTicks, IReadOnlyList<SearchCell> Cells,
    string? Favorite, IReadOnlyList<string> SelectionLog, IReadOnlyList<string> Notes);

/// <summary>
/// Strategiesuche V2 auf der Kerzenhistorie (docs/STRATEGY_RESEARCH_V2_FREEZE.md): 6 eingefrorene Konfigurationen × London/New York ×
/// Entwicklung/Schluss über die bestehende <see cref="OhlcBacktestEngine"/>, Kosten aus config/. Die Auswahl verwendet ausschließlich die
/// Entwicklung; der Schlusszeitraum wird danach nur ausgewertet. Keine Orders, keine Broker-Anbindung.
/// </summary>
public sealed class StrategySearchService
{
    public static readonly DateOnly DevFrom = new(2026, 1, 2), DevTo = new(2026, 8, 31), HoldFrom = new(2026, 9, 1), HoldTo = new(2026, 11, 24);
    public const int MinDevTrades = 100;
    public const decimal MinDevProfitFactor = 1.10m;

    private readonly BacktestApiService _bt;
    private readonly TradingSessionSchedule _plan;
    private readonly string _candleDir, _outDir;

    public StrategySearchService(BacktestApiService bt, TradingSessionSchedule plan, string candleDir, string outDir)
    {
        _bt = bt; _plan = plan; _candleDir = candleDir; _outDir = outDir;
    }

    public string CandleFile(string session) => Path.Combine(_candleDir, $"MNQ_1m_{session}.csv");

    public async Task<StrategySearchResult> RunAsync(CancellationToken ct = default)
    {
        var (instrument, fee, _, _) = await _bt.ResolveProfilesAsync(new BacktestRunRequest { Symbol = "MNQ", DataSourceId = "csv" }, ct);
        decimal feeSide = fee.CommissionPerSide + fee.ExchangeFeePerSide + fee.ClearingFeePerSide + fee.RoutingFeePerSide + fee.NfaFeePerSide + fee.OtherFeePerSide;
        var engine = new OhlcBacktestEngine();
        var cells = new List<SearchCell>();
        var days = new Dictionary<string, int>();
        var periods = new Dictionary<string, (DateOnly From, DateOnly To)> { ["Entwicklung"] = (DevFrom, DevTo), ["Schluss"] = (HoldFrom, HoldTo) };
        foreach (var session in new[] { "London", "NewYork" })
        {
            var imp = new OhlcCsvImporter().ImportFile(CandleFile(session), instrument.Symbol, 1);
            foreach (var (pname, (from, to)) in periods)
            {
                var candles = imp.Candles.Where(c => DateOnly.FromDateTime(c.OpenTime.UtcDateTime) is var d && d >= from && d <= to).ToList();
                days[$"{session}/{pname}"] = candles.Select(c => c.OpenTime.UtcDateTime.Date).Distinct().Count();
                foreach (var cfg in CandleStrategyCatalog.All)
                    foreach (var slip in new[] { fee.EstimatedSlippageTicks, fee.EstimatedSlippageTicks + 1 })
                    {
                        ct.ThrowIfCancellationRequested();
                        var strat = CandleStrategyCatalog.Create(cfg.Id, _plan, session).WithExecution(instrument.TickSize, slip);
                        var res = engine.Run(candles, strat, instrument, fee, new OhlcBacktestConfig
                        {
                            Quantity = 1, InitialBalance = 10_000m, SlippageTicksOverride = slip, ApplyFees = true, ExcludePartialEdges = false,
                            StopLossTicks = 1, TakeProfitTicks = 1,   // nur Pflichtwerte der Engine; jede Strategie gibt Stop-Preis und R-Ziel vor
                        }, $"Collections-Kerzen {session} (1m aus CandlesAndGeneratedBestPrices)", 1);
                        var trades = res.Trades.Select((t, i) => new SearchTrade(i, t.EntryTime.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                            t.Side.ToString(), Iso(t.EntryTime), t.EntryPrice, Iso(t.ExitTime), t.ExitPrice, t.StopLossPrice, t.TakeProfitPrice, t.NetPnL,
                            t.ExitReason.ToString(), t.Ambiguous)).ToList();
                        int shadowMismatch = Math.Abs(strat.SignalsSent - res.InvalidStopSkips - res.MissedEntrySkips - res.Trades.Count);
                        cells.Add(new SearchCell(cfg.Id, cfg.Label, session, pname, slip, Figures(trades, days[$"{session}/{pname}"], res.Trades.Count(t => t.ExitReason == OhlcExitReason.OppositeSignal)),
                            res.SignalsGenerated, res.InvalidStopSkips, res.MissedEntrySkips, shadowMismatch, trades));
                    }
            }
        }

        // ---- Auswahl NUR auf der Entwicklung (1 Tick), Regel vorab eingefroren ----
        var log = new List<string>();
        decimal baseSlip = fee.EstimatedSlippageTicks;
        string? fav = null; decimal favNet = decimal.MinValue, favPf = 0;
        foreach (var cfg in CandleStrategyCatalog.All)
        {
            var dev = cells.Where(c => c.ConfigId == cfg.Id && c.Period == "Entwicklung" && c.SlippageTicks == baseSlip).SelectMany(c => c.Trades).ToList();
            var f = Figures(dev, 0, 0);
            bool ok = f.Trades >= MinDevTrades && f.Net > 0 && f.ProfitFactor >= MinDevProfitFactor;
            log.Add($"{cfg.Id}: Entwicklung {f.Trades} Trades, Netto {f.Net:0.00}, PF {(f.ProfitFactor?.ToString("0.00", CultureInfo.InvariantCulture) ?? "–")} → {(ok ? "Kandidat" : "kein Kandidat")}");
            if (ok && (f.Net > favNet || (f.Net == favNet && (f.ProfitFactor ?? 0) > favPf))) { fav = cfg.Id; favNet = f.Net; favPf = f.ProfitFactor ?? 0; }
        }
        log.Add(fav is null ? "Kein Favorit: keine Konfiguration erfüllt ≥ 100 Trades, Netto > 0 und PF ≥ 1,10 in der Entwicklung." : $"Favorit (vor Öffnen des Schlusszeitraums): {fav}");

        var result = new StrategySearchResult($"search-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}", Iso(DateTimeOffset.UtcNow), "docs/STRATEGY_RESEARCH_V2_FREEZE.md",
            "Kerzenvarianten: 1m-OHLC aus ATAS-Collections (CandlesAndGeneratedBestPrices). Keine Tick-Reihenfolge, kein Delta, kein 4RxV.",
            periods.ToDictionary(p => p.Key, p => $"{p.Value.From:yyyy-MM-dd} – {p.Value.To:yyyy-MM-dd}"), days, feeSide, baseSlip, cells, fav, log,
            new[]
            {
                "Ausstiege per FlattenAtClose (Close-Out und Zeitablauf) führt die Engine als 'SessionClose'.",
                "Idee A: Bricht eine 1m-Kerze beide Seiten des Levels und schließt innerhalb, entsteht kein Signal (gezählt).",
                "Idee C: Die Trendrichtung braucht EMA9 und ihren Wert von vor 3 Kerzen → ab der 12. geschlossenen 5m-Kerze der Session.",
            });
        Directory.CreateDirectory(_outDir);
        await File.WriteAllTextAsync(Path.Combine(_outDir, result.RunId + ".json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = false }), ct);
        return result;
    }

    public static SearchFigures Figures(IReadOnlyList<SearchTrade> trades, int days, int opposite)
    {
        decimal net = trades.Sum(t => t.Net), win = trades.Where(t => t.Net > 0).Sum(t => t.Net), loss = -trades.Where(t => t.Net < 0).Sum(t => t.Net);
        decimal eq = 0, peak = 0, dd = 0; int streak = 0, longest = 0;
        foreach (var t in trades.OrderBy(t => t.ExitUtc, StringComparer.Ordinal))
        {
            eq += t.Net; peak = Math.Max(peak, eq); dd = Math.Max(dd, peak - eq);
            streak = t.Net < 0 ? streak + 1 : 0; longest = Math.Max(longest, streak);
        }
        var byDay = trades.GroupBy(t => t.Day).Select(g => (Day: g.Key, Net: g.Sum(x => x.Net))).OrderByDescending(x => x.Net).ToList();
        return new SearchFigures(days, trades.Count, net, trades.Count > 0 ? Math.Round(net / trades.Count, 2) : null,
            loss > 0 ? Math.Round(win / loss, 2) : null, dd, longest, trades.Count(t => t.Net > 0), trades.Count(t => t.Ambiguous), opposite,
            byDay.Count > 0 ? net - byDay[0].Net : null, byDay.Count > 0 ? byDay[0].Day : null, byDay.Count > 0 ? byDay[0].Net : null,
            trades.Count > 0 ? net - trades.Max(t => t.Net) : null);
    }

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
