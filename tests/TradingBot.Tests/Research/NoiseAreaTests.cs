using TradingBot.Application.Strategies.Research;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

public class NoiseAreaTests
{
    private static readonly DateTimeOffset T0 = new(2026, 6, 1, 13, 30, 0, TimeSpan.Zero);

    private static Candle?[] Day(Func<int, decimal> close, decimal open = 21000m, decimal vol = 10m)
    {
        var g = new Candle?[NoiseArea.Minutes];
        decimal prev = open;
        for (int m = 0; m < NoiseArea.Minutes; m++)
        {
            decimal c = close(m);
            g[m] = new Candle { Symbol = "MNQ", OpenTime = T0.AddMinutes(m), CloseTime = T0.AddMinutes(m + 1), Open = prev, High = Math.Max(prev, c) + 0.25m, Low = Math.Min(prev, c) - 0.25m, Close = c, Volume = vol };
            prev = c;
        }
        return g;
    }

    private static decimal?[] Flat(decimal s) => Enumerable.Repeat<decimal?>(s, NoiseArea.Minutes).ToArray();

    [Fact]
    public void Counterexample_40PointsAboveOpenInsideBand_NoTrade()
    {
        // Register-Gegenbeispiel: 10:30 steht 40 Punkte über der Eröffnung, σ(10:30) = 0,25 % ≈ 52,5 Punkte → im Rauschband, kein Trade.
        var g = Day(m => 21000m + Math.Min(40m, m * 1m));
        var pos = NoiseArea.Run(g, Flat(0.0025m), new[] { 30, 60, 90, 120 }, 145);
        Assert.Empty(pos);
    }

    [Fact]
    public void BreakBetweenChecks_IsIgnoredUntilCheckTime()
    {
        // 09:47 weit über dem Band, ab 09:52 zurück: zu den Prüfzeiten im Band → kein Trade.
        var g = Day(m => m is >= 15 and < 22 ? 21200m : 21000m);
        Assert.Empty(NoiseArea.Run(g, Flat(0.0025m), new[] { 30, 60, 90, 120 }, 145));
    }

    [Fact]
    public void BreakAboveBand_EntersAtCheckOpen_UsesOnlyPriorClose()
    {
        var g = Day(m => 21000m + m * 3m); // stetiger Anstieg, 10:00-Schluss (m=29) = 21087 > 21052,5
        var pos = NoiseArea.Run(g, Flat(0.0025m), new[] { 30, 60, 90, 120 }, 145);
        var p = Assert.Single(pos);
        Assert.True(p.Long);
        Assert.Equal(30, p.EntryMinute);
        Assert.Equal(g[29]!.Close, p.RefPrice);
        Assert.Equal(145, p.ExitMinute);
        Assert.Equal("Close-out", p.ExitReason);
    }

    [Fact]
    public void FutureBarsDoNotChangeEarlierDecision()
    {
        var a = Day(m => 21000m + m * 3m);
        var b = Day(m => m < 30 ? 21000m + m * 3m : 20000m);
        var pa = NoiseArea.Run(a, Flat(0.0025m), new[] { 30, 60, 90, 120 }, 145);
        var pb = NoiseArea.Run(b, Flat(0.0025m), new[] { 30, 60, 90, 120 }, 145);
        Assert.Equal(pa[0].EntryMinute, pb[0].EntryMinute);
        Assert.Equal(pa[0].RefPrice, pb[0].RefPrice);
        Assert.Equal(pa[0].StopLine, pb[0].StopLine);
    }

    [Fact]
    public void ReversalThroughOppositeBand_ExitsAndFlips()
    {
        var g = Day(m => m < 40 ? 21000m + m * 3m : 21000m - (m - 40) * 4m); // 10:00 long, 10:30 Schluss 20924 < 20947,5 → Umkehr
        var pos = NoiseArea.Run(g, Flat(0.0025m), new[] { 30, 60, 90, 120 }, 145);
        Assert.Equal("Umkehr", pos[0].ExitReason);
        Assert.Equal(60, pos[0].ExitMinute);
        Assert.False(pos[1].Long);
        Assert.Equal(60, pos[1].EntryMinute);
    }

    [Fact]
    public void MissingSigma_IsNotEvaluable()
    {
        var g = Day(m => 21000m + m * 3m);
        Assert.Empty(NoiseArea.Run(g, new decimal?[NoiseArea.Minutes], new[] { 30, 60, 90, 120 }, 145));
        var few = new List<Candle?[]> { g, g };
        Assert.All(NoiseArea.SigmaTod(few, 14), s => Assert.Null(s));
    }

    [Fact]
    public void SigmaTod_IsMeanAbsoluteMoveFromOpen()
    {
        var up = Day(m => 21000m + 21m);   // +0,1 %
        var dn = Day(m => 21000m - 42m);   // −0,2 %
        var s = NoiseArea.SigmaTod(new List<Candle?[]> { up, dn }, 2);
        Assert.Equal(0.0015m, Math.Round(s[50]!.Value, 6));
    }

    [Fact]
    public void Trade_UsesOpenFillsWithSlippage_AndHeldCandlesForOpenLoss()
    {
        var g = Day(m => 21000m + m * 3m);
        var p = new NoiseArea.NaPosition(30, true, g[29]!.Close, 21052.5m, 52.5m, 21052.5m, 20947.5m, 21040m, 145, "Close-out");
        var t = OrderflowV2Service.NaTrade(1, "2026-06-01", "NewYork", g, p, 0.25m, 2m, 0.39m, 1, "NA")!;
        Assert.Equal(g[30]!.Open + 0.25m, t.Entry);
        Assert.Equal(g[145]!.Open - 0.25m, t.Exit);
        Assert.Equal(Math.Round((t.Exit - t.Entry) * 2m - 0.78m, 2), t.Net1);
        Assert.True(t.OpenSurePoints >= 0m);
    }
}
