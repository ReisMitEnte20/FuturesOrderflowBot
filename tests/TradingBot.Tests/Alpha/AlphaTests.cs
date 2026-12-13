using TradingBot.Alpha;
using Xunit;

namespace TradingBot.Tests.Alpha;

/// <summary>PROJECT ALPHA: Hash/Deduplizierung, Statistik, Reproduktion der Referenz mit echten Forschungsdaten (übersprungen, wenn lokal nicht vorhanden).</summary>
public class AlphaTests
{
    [Fact]
    public void Hash_IsStable_AndChangesWithEveryResultRelevantField()
    {
        var a = new AlphaSpec { Strategy = "br0" };
        Assert.Equal(AlphaHash.Of(a, "d1"), AlphaHash.Of(new AlphaSpec { Strategy = "br0" }, "d1"));
        Assert.NotEqual(AlphaHash.Of(a, "d1"), AlphaHash.Of(a, "d2"));                                   // Datenversion
        Assert.NotEqual(AlphaHash.Of(a, "d1"), AlphaHash.Of(a with { Contracts = 2 }, "d1"));
        Assert.NotEqual(AlphaHash.Of(a, "d1"), AlphaHash.Of(a with { SlipTicks = 2 }, "d1"));
        Assert.NotEqual(AlphaHash.Of(a, "d1"), AlphaHash.Of(a with { Direction = "short" }, "d1"));
        Assert.NotEqual(AlphaHash.Of(a, "d1"), AlphaHash.Of(a with { Sizing = "R1", RiskBudget = 500 }, "d1"));
    }

    [Fact]
    public void Spec_OptionalFields_AreOmittedFromCanonicalJson()
    {
        // Neue optionale Felder dürfen bestehende Hashes nicht verändern (null wird nicht serialisiert).
        var json = new AlphaSpec().ToJson();
        Assert.DoesNotContain("Sizing", json);
        Assert.DoesNotContain("RiskBudget", json);
        Assert.DoesNotContain("Lucid", json);
        Assert.DoesNotContain("BreakEvenR", json);
    }

    [Fact]
    public void Holm_And_BH_MatchHandComputedValues()
    {
        var p = new double?[] { 0.01, 0.04, 0.03, null };
        var holm = AlphaStatsTests.Holm(p);
        Assert.Equal(0.03, holm[0]!.Value, 6);   // 0,01 × 3
        Assert.Equal(0.06, holm[2]!.Value, 6);   // max(0,03; 0,03 × 2)
        Assert.Equal(0.06, holm[1]!.Value, 6);   // max(0,06; 0,04 × 1)
        Assert.Null(holm[3]);
        var bh = AlphaStatsTests.BenjaminiHochberg(p);
        Assert.Equal(0.03, bh[0]!.Value, 6);     // 0,01 × 3/1
        Assert.Equal(0.04, bh[2]!.Value, 6);     // min(0,03 × 3/2; 0,04)
        Assert.Equal(0.04, bh[1]!.Value, 6);
    }

    [Fact]
    public void Permutation_IdenticalSamples_IsNotSignificant()
    {
        var x = Enumerable.Range(0, 40).Select(i => (double)(i % 7 - 3)).ToList();
        Assert.True(AlphaStatsTests.PermutationP(x, x, 2000, 1) > 0.5);
    }

    [Fact]
    public void Pbo_PureNoise_IsNearOneHalf_AndRealityCheck_NoEdge_IsNotSignificant()
    {
        var rng = new Random(3);
        var perf = Enumerable.Range(0, 200).Select(_ => Enumerable.Range(0, 10).Select(_ => rng.NextDouble() - 0.5).ToArray()).ToArray();
        var pbo = AlphaStatsTests.Pbo(perf)!.Value;
        Assert.InRange(pbo.Pbo, 0.25, 0.75);
        Assert.Equal(252, pbo.Splits);
        var daily = Enumerable.Range(0, 50).Select(_ => Enumerable.Range(0, 120).Select(_ => rng.NextDouble() - 0.5).ToArray()).ToArray();
        Assert.True(AlphaStatsTests.RealityCheck(daily, 300, 5, 1) > 0.05);
        Assert.Null(AlphaStatsTests.DeflatedSharpe(new double[10], 10, 0.01));
    }

    [Fact]
    public void Reference_IsReproduced_WithSharedEngine_AndRegistryDeduplicates()
    {
        var home = AlphaHome.Resolve();
        var repo = AlphaHome.RepoRoot(AppContext.BaseDirectory);
        if (repo is null || !Directory.Exists(Path.Combine(AlphaHome.Data(home), "candles"))) return;   // Forschungsdaten nur lokal – im öffentlichen Klon übersprungen
        var data = AlphaDataSet.Load(AlphaHome.Data(home), repo);
        var inst = AlphaInstrument.Load(repo);
        var runner = new AlphaRunner(data, AlphaSignals.Br0(data, inst.TickSize), inst, repo);

        var v1 = runner.Run(new AlphaSpec { Strategy = "v1", FeePerSide = 0.50m });
        Assert.Equal(142, v1.Stats.Trades);
        Assert.Equal(3849.50m, v1.Stats.Net);
        var br0 = runner.Run(new AlphaSpec { Strategy = "br0", FeePerSide = 0.50m, Contracts = 3, Lucid = "Flex" });
        Assert.Equal(172, br0.Stats.Trades);
        Assert.Equal(4386.00m * 3, br0.Stats.Net);
        Assert.Equal(59, br0.Lucid!.Counts["fair60"]["60"].Passed);
        Assert.Equal(129, br0.Lucid.Counts["fair60"]["60"].N);
        Assert.Equal(81, br0.Lucid.Counts["alle"]["60"].Passed);

        // Richtungsfilter vor der Positionslogik: Long + Short ≠ zwingend beidseitig, aber jede Seite enthält nur ihre Richtung
        var sh = runner.Run(new AlphaSpec { Strategy = "br0", FeePerSide = 0.50m, Direction = "short" });
        Assert.All(sh.Trades, t => Assert.False(t.Long));

        var db = Path.Combine(Path.GetTempPath(), $"alpha-test-{Guid.NewGuid():N}.db");
        try
        {
            using (var reg = new AlphaRegistry(db))
            {
                reg.Put("T", new[] { v1 }, data.Version, keepFull: true);
                reg.Put("T", new[] { v1 }, data.Version, keepFull: true);
                Assert.Equal(1, reg.Count());
                Assert.True(reg.Has(v1.Hash));
                Assert.Equal(v1.Stats.Net, reg.Full(v1.Hash)!.Stats.Net);
            }
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); File.Delete(db); }
    }
}
