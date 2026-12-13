using System.Diagnostics;
using TradingBot.Alpha;

namespace TradingBot.AlphaLab;

public sealed record BenchRow(int Configs, double Seconds, double PerSecond, bool WithLucid, int Threads);
public sealed record BenchReport(string CreatedUtc, int Cores, double RamGb, int Threads, List<BenchRow> Rows, string Note);

/// <summary>Durchsatz der Engine: zufällige Konfigurationen aus dem ALPHA-002-Raum (Seed fest), ohne Speichern; dazu ein Lauf mit Lucid-Konten.</summary>
public static class Bench
{
    public static BenchReport Run(AlphaRunner runner, int threads)
    {
        var rng = new Random(42);
        AlphaSpec Rand()
        {
            var fam = Studies.Families[rng.Next(3)];
            var st = rng.Next(3) switch { 0 => new AlphaStop("structural"), 1 => new AlphaStop("fixed", Studies.FixedStops[rng.Next(Studies.FixedStops.Length)]), _ => new AlphaStop("atr", Studies.AtrStops[rng.Next(Studies.AtrStops.Length)]) };
            var tg = rng.Next(2) == 0 ? new AlphaTarget("r", Studies.RTargets[rng.Next(Studies.RTargets.Length)]) : new AlphaTarget("fixed", Studies.FixedTargets[rng.Next(Studies.FixedTargets.Length)]);
            return Studies.Base(runner, fam) with { Direction = Studies.Directions[rng.Next(3)], Stop = st, Target = tg, BreakEvenR = rng.Next(3) == 0 ? 1m : null };
        }
        var rows = new List<BenchRow>();
        runner.Run(Rand(), false);   // Aufwärmen
        foreach (var n in new[] { 100, 1000, 10000 })
        {
            var specs = Enumerable.Range(0, n).Select(_ => Rand()).ToList();
            var sw = Stopwatch.StartNew();
            Parallel.ForEach(specs, new ParallelOptions { MaxDegreeOfParallelism = threads }, s => runner.Run(s, false));
            rows.Add(new BenchRow(n, Math.Round(sw.Elapsed.TotalSeconds, 2), Math.Round(n / sw.Elapsed.TotalSeconds, 1), false, threads));
        }
        {
            var specs = Enumerable.Range(0, 50).Select(_ => Rand() with { Contracts = 3, Lucid = "Flex" }).ToList();
            var sw = Stopwatch.StartNew();
            Parallel.ForEach(specs, new ParallelOptions { MaxDegreeOfParallelism = threads }, s => runner.Run(s, false));
            rows.Add(new BenchRow(50, Math.Round(sw.Elapsed.TotalSeconds, 2), Math.Round(50 / sw.Elapsed.TotalSeconds, 1), true, threads));
        }
        double ram = 0;
        try { ram = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1e9; } catch (Exception) { }
        return new BenchReport(DateTime.UtcNow.ToString("o"), Environment.ProcessorCount, Math.Round(ram, 1), threads, rows,
            "Ein Backtest = Signale filtern, je Signal 1m-Simulation, Tagessteuerung, Kennzahlen. Mit Lucid = zusätzlich 165 Kontoläufe je Konfiguration.");
    }
}
