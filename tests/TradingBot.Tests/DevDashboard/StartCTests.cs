using System.Globalization;
using FluentAssertions;
using TradingBot.Application.MarketState;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.DevDashboard;

public class StartCTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 27, 14, 47, 30, TimeSpan.Zero);
    private static MarketTick Tk(double ms, decimal p, decimal v, AggressorSide s) => new() { Symbol = "MNQ", Timestamp = T0.AddMilliseconds(ms), Price = p, Volume = v, Aggressor = s };

    [Fact]
    public void Start_C_then_raw_trades_gives_exactly_the_bar_a_builder_sees_that_observed_the_whole_bar()
    {
        var all = new[] { Tk(0, 26265.25m, 3, AggressorSide.Buy), Tk(5, 26264.75m, 2, AggressorSide.Sell), Tk(5, 26263.00m, 1, AggressorSide.Sell),
            Tk(9, 26266.50m, 4, AggressorSide.Buy), Tk(12, 26262.25m, 2, AggressorSide.Sell), Tk(20, 26267.00m, 1, AggressorSide.Buy) };
        var full = new RangeXvBarBuilder("r", 4, 0.25m, 4); full.ResumeAfter(26260m, +1);
        for (int i = 0; i < all.Length; i++) full.OnEvent(i, all[i]);
        // ATAS-Zwischenstand nach Trade 2 (alles bis einschließlich des Trades um +5 ms, Preis 26263)
        var refb = new RangeXvBarBuilder("r", 4, 0.25m, 4); refb.ResumeAfter(26260m, +1);
        for (int i = 0; i <= 2; i++) refb.OnEvent(i, all[i]);
        var c = refb.Current!;
        var seed = new RangeBarSeed(c.Start, c.Open, c.High, c.Low, c.Close, c.BuyVolume, c.SellVolume, c.Trades, c.Footprint.ToDictionary(x => x.Key, x => x.Value),
            c.MaxDelta, c.MinDelta, all[2].Timestamp, "Test");
        var bot = new RangeXvBarBuilder("r", 4, 0.25m, 4);
        bot.ResumeInBar(26260m, +1, seed, 3);
        for (int i = 3; i < all.Length; i++) bot.OnEvent(i, all[i]);
        var (a, b) = (full.Current!, bot.Current!);
        (b.Open, b.High, b.Low, b.Close, b.Volume, b.Delta, b.Trades).Should().Be((a.Open, a.High, a.Low, a.Close, a.Volume, a.Delta, a.Trades));
        b.Footprint.Should().BeEquivalentTo(a.Footprint);
        b.Seed.Should().NotBeNull("der übernommene Teil bleibt gekennzeichnet");
        bot.Settled.Should().BeTrue();
    }

    [Fact]
    public void A_seed_from_a_chart_with_another_scale_is_rejected_and_the_host_resumes_the_session_chain()
    {
        var b = new RangeXvBarBuilder("r", 4, 0.25m, 4);
        var bad = new RangeBarSeed(T0, 26265.50m, 26265.50m, 26265.50m, 26265.50m, 1, 0, 1, new Dictionary<decimal, (decimal, decimal)> { [26265.50m] = (0, 1) }, null, null, T0, "Scale 2");
        b.Invoking(x => x.ResumeInBar(26260m, 1, bad, 1)).Should().Throw<ArgumentException>().WithMessage("*Raster*");
        var host = new MultiTimeframeHost(new MtfFunctionTestStrategy(), 0.25m, 4, rangeScaleBySession: new Dictionary<string, int> { ["NewYork"] = 4 });
        host.OnTick(Tk(0, 26265m, 1, AggressorSide.Buy));          // Kaltstart-Kerze (nicht eingeschwungen)
        var ok = new RangeBarSeed(T0, 26265m, 26266m, 26264m, 26265m, 3, 2, 4, new Dictionary<decimal, (decimal, decimal)> { [26264m] = (2, 0), [26265m] = (0, 2), [26266m] = (0, 1) }, null, null, T0, "ATAS");
        host.ResumeRange(4, 26260m, +1, ok);
        host.RangeChain(4)!.Current!.Volume.Should().Be(5);
        host.RangeChain(4)!.Settled.Should().BeTrue();
    }

    // ------------------------------------------------------------------ Übergabe über Mitschnittdateien (wie die Bridge sie schreibt)

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture) + "Z";
    private static string Num(decimal d) => d.ToString(CultureInfo.InvariantCulture);

    private static string Capture(IReadOnlyList<(double Ms, decimal P, decimal V, string D)> raw, Func<DateTimeOffset, string> snapAndAfter, double snapRecvMs)
    {
        var dir = Path.Combine(Path.GetTempPath(), "startc-tests", Guid.NewGuid().ToString("N")); var cap = Path.Combine(dir, "cap"); Directory.CreateDirectory(cap);
        var r = new List<string> { "{\"type\":\"hello\",\"instrument\":\"MNQ\",\"tickSize\":0.25,\"chartType\":\"RangeXV\",\"timeFrame\":\"4\"}",
            $"{{\"type\":\"hb\",\"r\":\"{Iso(T0.AddSeconds(-1))}\",\"drops\":{{}}}}" };
        long seq = 1;
        foreach (var x in raw) r.Add($"{{\"type\":\"trade\",\"seq\":{seq++},\"t\":\"{Iso(T0.AddMilliseconds(x.Ms))}\",\"r\":\"{Iso(T0.AddMilliseconds(x.Ms + 100))}\",\"p\":{Num(x.P)},\"v\":{Num(x.V)},\"d\":\"{x.D}\"}}");
        r.Add($"{{\"type\":\"hb\",\"r\":\"{Iso(T0.AddSeconds(30))}\",\"drops\":{{}}}}");
        File.WriteAllLines(Path.Combine(cap, "source-6.ndjson"), r);
        var f = new List<string> { "{\"type\":\"hello\",\"instrument\":\"MNQ\",\"tickSize\":1,\"chartType\":\"RangeXV\",\"timeFrame\":\"4\"}",
            $"{{\"type\":\"bar\",\"seq\":1,\"bar\":10,\"closed\":true,\"hist\":false,\"t\":\"{Iso(T0.AddSeconds(-5))}\",\"tLast\":\"{Iso(T0.AddMilliseconds(-1))}\",\"o\":26260,\"h\":26265,\"l\":26259,\"c\":26264,\"v\":10,\"bid\":5,\"ask\":5,\"delta\":0,\"ticks\":10,\"fp\":[]}}",
            $"{{\"type\":\"hb\",\"r\":\"{Iso(T0)}\",\"drops\":{{}}}}",
            snapAndAfter(T0),
            $"{{\"type\":\"hb\",\"r\":\"{Iso(T0.AddMilliseconds(snapRecvMs))}\",\"drops\":{{}}}}" };
        File.WriteAllLines(Path.Combine(cap, "source-7.ndjson"), f);
        return dir;
    }

    private static string Snap(DateTimeOffset t0, double lastMs, decimal o, decimal h, decimal l, decimal c, decimal v, decimal bid, decimal ask, string fp) =>
        $"{{\"type\":\"bar\",\"seq\":2,\"bar\":11,\"closed\":false,\"hist\":false,\"t\":\"{Iso(t0)}\",\"tLast\":\"{Iso(t0.AddMilliseconds(lastMs))}\",\"o\":{o},\"h\":{h},\"l\":{l},\"c\":{c},\"v\":{v},\"bid\":{bid},\"ask\":{ask},\"delta\":{ask - bid},\"ticks\":0,\"fp\":[{fp}]}}";

    [Fact]
    public void A_snapshot_cut_inside_a_same_timestamp_group_is_resolved_by_volume_once_the_group_is_complete()
    {
        // Gruppe bei +3 ms: 26266 Buy 2 und 26266 Buy 1 – der Zwischenstand enthält nur den ersten Trade.
        var raw = new[] { (0d, 26265.25m, 1m, "Buy"), (2d, 26265.00m, 1m, "Sell"), (3d, 26266.00m, 2m, "Buy"), (3d, 26266.75m, 1m, "Buy"), (8d, 26264.50m, 1m, "Sell"), (9d, 26272.00m, 1m, "Buy") };
        var dir = Capture(raw, t => Snap(t, 3, 26265, 26266, 26265, 26266, 4, 1, 3, "{\"p\":26265,\"b\":1,\"a\":1},{\"p\":26266,\"b\":0,\"a\":2}"), 50);
        var rep = RangeXvStartC.Run(dir, "cap", 6, 7, 4, 0.25m, T0.AddMilliseconds(-1), afterNextBars: 0, prefixCheck: false);
        rep.Handover!.Resolved.Should().BeTrue();
        rep.Handover.CutAfterTrade.Should().Be(2, "der zweite Trade der Gruppe ist NICHT im Zwischenstand");
        rep.Handover.FirstBotTrade.Should().Be(3, "kein Trade fehlt, keiner zählt doppelt");
        rep.Handover.TradesAtCutTimestamp.Should().Be(2); rep.Handover.IncludedOfCutTimestamp.Should().Be(1);
        rep.Handover.GroupCompleteAtTrade.Should().Be(4, "erst der Trade bei +8 ms beweist, dass die Gruppe bei +3 ms vollständig ist");
        rep.Handover.UsableFromTrade.Should().BeGreaterThanOrEqualTo(4);
        rep.Ticks.Where(x => x.Trade < rep.Handover.UsableFromTrade).Should().OnlyContain(x => !x.UsableByStrategy, "keine rückdatierte Verwendung");
        rep.Ticks.First(x => x.Trade == 3).Bot.Volume.Should().Be(5);
    }

    [Fact]
    public void An_ambiguous_handover_stays_blocked()
    {
        // Zwei gleiche Trades bei Kerzenbeginn: Zwischenstand mit Volumen 1 passt auf beide → mehrdeutig.
        var raw = new[] { (0d, 26265.00m, 1m, "Buy"), (0d, 26265.00m, 1m, "Buy"), (8d, 26266.00m, 1m, "Buy") };
        var dir = Capture(raw, t => Snap(t, 0, 26265, 26265, 26265, 26265, 1, 0, 1, "{\"p\":26265,\"b\":0,\"a\":1}"), 50);
        var rep = RangeXvStartC.Run(dir, "cap", 6, 7, 4, 0.25m, T0.AddMilliseconds(-1), afterNextBars: 0, prefixCheck: false);
        rep.Blocked.Should().BeTrue();
        rep.Skipped.Should().ContainSingle(s => s.Contains("mehrdeutig"));
        rep.Ticks.Should().BeEmpty();
    }

    [Fact]
    public void Without_a_later_raw_trade_the_snapshot_is_not_used()
    {
        var raw = new[] { (0d, 26265.25m, 1m, "Buy"), (3d, 26266.00m, 2m, "Buy") };
        var dir = Capture(raw, t => Snap(t, 3, 26265, 26266, 26265, 26266, 3, 0, 3, "{\"p\":26265,\"b\":0,\"a\":1},{\"p\":26266,\"b\":0,\"a\":2}"), 50);
        var rep = RangeXvStartC.Run(dir, "cap", 6, 7, 4, 0.25m, T0.AddMilliseconds(-1), afterNextBars: 0, prefixCheck: false);
        rep.Blocked.Should().BeTrue();
        rep.Skipped.Should().ContainSingle(s => s.Contains("noch kein Rohtrade nach dem Zwischenstand"));
    }
}
