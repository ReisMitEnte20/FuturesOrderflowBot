using FluentAssertions;
using TradingBot.DevDashboard.Services.Live;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.DevDashboard;

public class DataOriginTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);

    private static AtasCapture Cap(double? lagFirst, double? lagLast, List<MarketTick> ticks) =>
        new("t", "", new[] { new CaptureSource(1, "MNQ|RangeXV|4", "MNQ", "RangeXV", "4", "OF Live Bridge 4", "atas", 0, 0, ticks.Count, 0, Array.Empty<CaptureBar>(), "rangeXV")
            { RecvLagFirstSec = lagFirst, RecvLagLastSec = lagLast } },
            new CaptureStreamCheck(1, ticks.Count, 0, 0, 0, 0, 0, "", Array.Empty<string>(), Array.Empty<string>()), ticks, ticks[0].Timestamp, ticks[^1].Timestamp);

    private static MarketTick Tk(DateTimeOffset t, decimal p) => new() { Symbol = "MNQ", Timestamp = t, Price = p, Volume = 1, Aggressor = AggressorSide.Buy };

    /// <summary>Wie CandlesAndGeneratedBestPrices: je Minute N Ticks, erster auf :00.0000000, Abstand 60/N.</summary>
    private static List<MarketTick> Generated(int minutes)
    {
        var res = new List<MarketTick>(); var rnd = new Random(1);
        for (int m = 0; m < minutes; m++)
        {
            int n = rnd.Next(50, 300); long step = TimeSpan.TicksPerMinute / n;
            for (int i = 0; i < n; i++) res.Add(Tk(T0.AddMinutes(m).AddTicks(i * step), 20000m + rnd.Next(0, 8) * 0.25m));
        }
        return res;
    }

    [Fact]
    public void Evenly_spaced_minute_ticks_from_a_replay_are_classified_as_generated()
    {
        var ticks = Generated(10);
        var (origin, evidence) = MtfRunService.CaptureOrigin(Cap(600000, 600000, ticks), ticks);
        origin.Should().Be(DataOrigin.Generated);
        evidence.Should().Contain("Zeitmuster generiert");
    }

    [Fact]
    public void A_live_capture_with_receive_time_close_to_market_time_counts_as_real_single_trades_even_with_the_same_grid()
    {
        var rnd = new Random(2); var ticks = new List<MarketTick>(); var t = T0.AddTicks(1234);
        for (int i = 0; i < 3000; i++) { t = t.AddTicks(rnd.Next(1, 400_000)); ticks.Add(Tk(t, 20000m + rnd.Next(0, 8) * 0.25m)); }
        MtfRunService.CaptureOrigin(Cap(0.3, 0.2, ticks), ticks).Origin.Should().Be(DataOrigin.Real);
    }

    [Fact]
    public void A_replay_without_generation_pattern_or_type_evidence_stays_unknown()
    {
        var rnd = new Random(3); var ticks = new List<MarketTick>(); var t = T0.AddTicks(77);
        for (int i = 0; i < 3000; i++) { t = t.AddTicks(rnd.Next(1, 400_000)); ticks.Add(Tk(t, 20000m)); }
        MtfRunService.CaptureOrigin(Cap(86400, 86400, ticks), ticks).Origin.Should().Be(DataOrigin.Unknown, "Preisraster oder fehlende Drops allein sind kein Herkunftsnachweis");
    }
}
