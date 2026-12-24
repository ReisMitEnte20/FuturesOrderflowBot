using System.Globalization;
using System.Text.Json;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.DevDashboard.Services.Sessions;
using TradingBot.Quant.MonteCarlo;
using TradingBot.Quant.Report;

namespace TradingBot.DevDashboard.Services.Research;

/// <summary>Welche gespeicherten Trades simuliert werden: ein Tick-Lauf (mtf), ein Session-Lauf (session) oder eine Zelle der Strategiesuche
/// (search: Konfiguration × Session × Zeitraum, Slippage des Gebührenprofils).</summary>
public sealed record RobustnessScope(string Kind, string RunId, string? Config = null, string? Session = null, string? Period = null);

/// <summary>Gespeichertes Monte-Carlo-Ergebnis: gleiche Verfahren wie im Bericht (<see cref="TradeResampling"/>), auf den GESPEICHERTEN Netto-Ergebnissen je Trade.</summary>
public sealed record StoredMonteCarlo(string Key, string Kind, string RunId, string Scope, string CreatedUtc, int Trades, double OriginalNet,
    double OriginalMaxDrawdown, double InitialCapital, IReadOnlyList<SimulationResult> Methods, IReadOnlyList<string> Notes);

/// <summary>Kompakte Zeile der Strategiesuche (ohne Trades) für Ergebnisliste und Bericht.</summary>
public sealed record SearchRunSummary(string RunId, string CreatedUtc, string? Favorite, int Configs, IReadOnlyDictionary<string, int> DaysPerSessionPeriod,
    IReadOnlyDictionary<string, string> Periods, decimal FeePerSide, decimal SlippageTicks, int DevTrades, decimal DevNetBest, string DevBestConfig);

public sealed record SearchRunView(SearchRunSummary Summary, string Freeze, string DataNote, IReadOnlyList<string> SelectionLog, IReadOnlyList<string> Notes,
    IReadOnlyList<SearchCellView> Cells);

public sealed record SearchCellView(string ConfigId, string Label, string Session, string Period, decimal SlippageTicks, SearchFigures Figures,
    int InvalidStopSkips, int MissedEntrySkips, int ShadowMismatch);

/// <summary>
/// Robustheit für Lauftypen ohne eingebaute Robustheitsprüfung (Tick-Läufe, Session-Läufe, Strategiesuche). Rechnet NUR auf gespeicherten
/// Ergebnissen; Monte Carlo verwendet dieselbe Berechnung wie der Backtest-Bericht. Keine neuen Backtests, keine Orders.
/// </summary>
public sealed class RobustnessService
{
    public const int Iterations = 5000;
    public const int Seed = 20261204;
    public const double InitialCapital = 10_000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly MtfRunService? _mtf;
    private readonly SessionRunService? _sessions;
    private readonly string _searchDir, _outDir;
    private readonly object _gate = new();
    private (string Path, DateTime Stamp, StrategySearchResult Result)? _searchCache;

    /// <summary>Optional: Orderflow-Variantenläufe (Lauftyp „ofv“).</summary>
    public OrderflowVariantService? Ofv { get; set; }

    /// <summary>Optional: GENESIS-Forschungs-Ledger (Lauftyp „genesis“, runId = STUDIE__VARIANTE). Nur lesen.</summary>
    public ResearchLedgerService? Ledger { get; set; }

    public RobustnessService(MtfRunService? mtf, SessionRunService? sessions, string searchDir, string outDir)
    { _mtf = mtf; _sessions = sessions; _searchDir = searchDir; _outDir = outDir; }

    // ------------------------------------------------------------------ Strategiesuche (gespeichert)

    public IReadOnlyList<SearchRunSummary> ListSearchRuns() => !Directory.Exists(_searchDir) ? Array.Empty<SearchRunSummary>()
        : Directory.EnumerateFiles(_searchDir, "search-*.json").OrderByDescending(f => f, StringComparer.Ordinal)
            .Select(f => LoadSearch(Path.GetFileNameWithoutExtension(f))).Where(r => r is not null).Select(r => Summary(r!)).ToList();

    public SearchRunView? GetSearchRun(string runId)
    {
        var r = LoadSearch(runId);
        if (r is null) return null;
        return new SearchRunView(Summary(r), r.Freeze, r.DataNote, r.SelectionLog, r.Notes,
            r.Cells.Select(c => new SearchCellView(c.ConfigId, c.Label, c.Session, c.Period, c.SlippageTicks, c.Figures, c.InvalidStopSkips, c.MissedEntrySkips, c.ShadowMismatch)).ToList());
    }

    /// <summary>Trades einer Zelle; session = "Gesamt" fasst London und New York zusammen (zeitlich sortiert).</summary>
    public IReadOnlyList<SearchTrade>? SearchTrades(string runId, string config, string session, string period, decimal? slippage)
    {
        var r = LoadSearch(runId);
        if (r is null) return null;
        decimal slip = slippage ?? r.SlippageTicks;
        return r.Cells.Where(c => c.ConfigId == config && c.Period == period && c.SlippageTicks == slip && (session == "Gesamt" || c.Session == session))
            .SelectMany(c => c.Trades).OrderBy(t => t.ExitUtc, StringComparer.Ordinal).ToList();
    }

    private static SearchRunSummary Summary(StrategySearchResult r)
    {
        var dev = r.Cells.Where(c => c.Period == "Entwicklung" && c.SlippageTicks == r.SlippageTicks).ToList();
        var best = dev.GroupBy(c => c.ConfigId).Select(g => (Id: g.Key, Net: g.Sum(c => c.Figures.Net))).OrderByDescending(x => x.Net).FirstOrDefault();
        return new SearchRunSummary(r.RunId, r.CreatedUtc, r.Favorite, r.Cells.Select(c => c.ConfigId).Distinct().Count(), r.DaysPerSessionPeriod, r.Periods,
            r.FeePerSide, r.SlippageTicks, dev.Sum(c => c.Figures.Trades), best.Net, best.Id ?? "");
    }

    private StrategySearchResult? LoadSearch(string runId)
    {
        if (string.IsNullOrEmpty(runId) || runId.Any(ch => !(char.IsLetterOrDigit(ch) || ch == '-'))) return null;
        var p = Path.Combine(_searchDir, runId + ".json");
        if (!File.Exists(p)) return null;
        var stamp = File.GetLastWriteTimeUtc(p);
        lock (_gate)
        {
            if (_searchCache is { } c && c.Path == p && c.Stamp == stamp) return c.Result;
            using var fs = File.OpenRead(p);
            var r = JsonSerializer.Deserialize<StrategySearchResult>(fs, Json);
            if (r is null) return null;
            _searchCache = (p, stamp, r);
            return r;
        }
    }

    // ------------------------------------------------------------------ Monte Carlo auf gespeicherten Trades

    /// <summary>Netto je Trade in Ausstiegsreihenfolge – oder ein konkreter Grund, warum der Lauf nicht simulierbar ist.</summary>
    public (IReadOnlyList<double>? Nets, string Scope, string? Reason) TradeNets(RobustnessScope s)
    {
        switch (s.Kind)
        {
            case "mtf":
            {
                var r = _mtf?.Get(s.RunId);
                if (r is null) return (null, s.RunId, "Lauf nicht gefunden.");
                if (r.Status != "Completed") return (null, s.RunId, $"Lauf ist nicht abgeschlossen ({r.Status}).");
                return (r.Trades.OrderBy(t => t.ExitTimeUtc, StringComparer.Ordinal).Select(t => (double)t.NetPnL).ToList(), $"{r.Strategy} · {r.DataCheck?.Label}", null);
            }
            case "session":
            {
                var r = _sessions?.Get(s.RunId);
                if (r is null) return (null, s.RunId, "Lauf nicht gefunden.");
                return (r.Trades.OrderBy(t => t.ExitTimeUtc, StringComparer.Ordinal).Select(t => (double)t.NetPnL).ToList(), $"{r.StrategyName} · London + New York", null);
            }
            case "search":
            {
                if (s.Config is null || s.Session is null || s.Period is null) return (null, s.RunId, "Konfiguration, Session und Zeitraum angeben.");
                var t = SearchTrades(s.RunId, s.Config, s.Session, s.Period, null);
                if (t is null) return (null, s.RunId, "Strategiesuche nicht gefunden.");
                return (t.Select(x => (double)x.Net).ToList(), $"{s.Config} · {s.Session} · {s.Period}", null);
            }
            case "ofv":
            {
                // Orderflow am 1m-Schluss: Config = Varianten-Id, Session = London | NewYork | Beide; Basisslippage des Laufs.
                if (s.Config is null || s.Session is null) return (null, s.RunId, "Variante und Session angeben.");
                var r = Ofv?.Get(s.RunId);
                var cell = r?.Variants.FirstOrDefault(v => v.Def.Id == s.Config)?.Cells.FirstOrDefault(c => c.Session == s.Session && c.SlippageTicks == r.BaseSlippage);
                if (cell is null) return (null, s.RunId, "Variantenlauf oder Zelle nicht gefunden.");
                return (cell.Trades.OrderBy(t => t.ExitUtc, StringComparer.Ordinal).Select(t => (double)t.Net).ToList(), $"{s.Config} · {s.Session}", null);
            }
            case "genesis":
                return Ledger is null ? (null, s.RunId, "Forschungs-Ledger nicht verfügbar.") : Ledger.Nets(s.RunId);
            default: return (null, s.RunId, $"Unbekannter Lauftyp „{s.Kind}“.");
        }
    }

    public static string KeyOf(RobustnessScope s)
    {
        string raw = string.Join("_", new[] { s.Kind, s.RunId, s.Config, s.Session, s.Period }.Where(x => !string.IsNullOrEmpty(x)));
        return new string(raw.Select(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '-').ToArray());
    }

    public StoredMonteCarlo? Cached(RobustnessScope s)
    {
        var p = Path.Combine(_outDir, "mc-" + KeyOf(s) + ".json");
        return File.Exists(p) ? JsonSerializer.Deserialize<StoredMonteCarlo>(File.ReadAllText(p), Json) : null;
    }

    /// <summary>Permutation (Reihenfolge → Drawdown-Spannweite) und Bootstrap mit Zurücklegen (End-Netto-Spannweite), je 5000 Pfade, fester Seed.</summary>
    public (StoredMonteCarlo? Result, string? Reason) Compute(RobustnessScope s, CancellationToken ct = default)
    {
        var (nets, scope, reason) = TradeNets(s);
        if (nets is null) return (null, reason);
        if (nets.Count < 2) return (null, $"Zu wenige Trades ({nets.Count}) für eine Simulation (mind. 2).");
        double eq = 0, peak = 0, dd = 0;
        foreach (var x in nets) { eq += x; if (eq > peak) peak = eq; if (peak - eq > dd) dd = peak - eq; }
        var methods = new[]
        {
            TradeResampling.Run("permutation", "Reihenfolge (Permutation)", "Wie tief hätte der Drawdown bei anderer Reihenfolge derselben Trades sein können?",
                "Netto je Trade", nets, ResamplingMethod.Permutation, null, Iterations, Seed, InitialCapital, ct),
            TradeResampling.Run("bootstrap", "Bootstrap mit Zurücklegen", "Wie stark schwankt das End-Netto, wenn die Trades mit Zurücklegen neu gezogen werden?",
                "Netto je Trade", nets, ResamplingMethod.MovingBlock, 1, Iterations, Seed + 1, InitialCapital, ct),
        };
        var res = new StoredMonteCarlo(KeyOf(s), s.Kind, s.RunId, scope, DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture), nets.Count,
            Math.Round(eq, 2), Math.Round(dd, 2), InitialCapital, methods,
            new[] { "Gerechnet auf den gespeicherten Netto-Ergebnissen je Trade (nach Gebühren und Slippage), 1 Kontrakt fest.",
                    "Perzentile sind Szenarien aus dieser Stichprobe – keine Prognose und keine Verlustobergrenze." });
        Directory.CreateDirectory(_outDir);
        File.WriteAllText(Path.Combine(_outDir, "mc-" + res.Key + ".json"), JsonSerializer.Serialize(res, Json));
        return (res, null);
    }
}
