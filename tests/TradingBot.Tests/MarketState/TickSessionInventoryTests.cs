using System.Globalization;
using System.Text;
using FluentAssertions;
using TradingBot.Application.MarketState.Setups;
using TradingBot.Application.Sessions;
using TradingBot.DevDashboard.Services.Mtf;
using Xunit;

namespace TradingBot.Tests.MarketState;

/// <summary>Welche Sessions echte Tick-Reihenfolge haben – SYNTHETISCHE Bridge-Dateien (keine Marktdaten) in einem Temp-Ordner.</summary>
public sealed class TickSessionInventoryTests : IDisposable
{
    private static readonly TradingSessionSchedule Plan = new(new[]
    {
        new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    private readonly string _root = Path.Combine(Path.GetTempPath(), "fob-tickinv-" + Guid.NewGuid().ToString("N"));
    private string Cache => Path.Combine(_root, "_cache");
    private string Captures => Path.Combine(_root, "captures");

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    /// <summary>Bridge-Datei: hello + ein Live-Trade alle <paramref name="stepSeconds"/> s in [from, to], ausgenommen die Lücke.</summary>
    private void Capture(string id, string file, decimal tickSize, DateTimeOffset from, DateTimeOffset to, int stepSeconds = 20, (DateTimeOffset, DateTimeOffset)? gap = null,
        double lagSeconds = 0.2)
    {
        var dir = Path.Combine(Captures, id); Directory.CreateDirectory(dir);
        var sb = new StringBuilder();
        sb.Append("{\"type\":\"hello\",\"instrument\":\"MNQZ6\",\"tickSize\":").Append(tickSize.ToString(CultureInfo.InvariantCulture)).Append(",\"chartType\":\"Time\",\"timeFrame\":\"1\"}\n");
        for (var t = from; t <= to; t = t.AddSeconds(stepSeconds))
        {
            if (gap is { } g && t > g.Item1 && t < g.Item2) continue;
            string T(DateTimeOffset x) => x.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            sb.Append("{\"type\":\"trade\",\"t\":\"").Append(T(t)).Append("\",\"r\":\"").Append(T(t.AddSeconds(lagSeconds))).Append("\",\"p\":20000.25,\"v\":1,\"d\":\"Buy\"}\n");
        }
        File.WriteAllText(Path.Combine(dir, file), sb.ToString());
    }

    private static DateTimeOffset Utc(int d, int h, int m) => new(2026, 1, d, h, m, 0, TimeSpan.Zero);

    [Fact]
    public void A_gapless_live_raw_stream_with_warm_up_makes_the_London_session_suitable_and_duplicates_count_once()
    {
        // London Januar = UTC: 08:00–11:00, Close-Out 10:55.
        Capture("20260113-060000", "source-1.ndjson", 0.25m, Utc(13, 6, 0), Utc(13, 11, 5));
        Capture("20260113-070000", "source-3.ndjson", 0.25m, Utc(13, 7, 0), Utc(13, 10, 30));   // zweite Aufnahme derselben Session, endet vor Close-Out
        var inv = TickSessionInventory.Build(Captures, Cache, Plan, 0.25m);
        var london = inv.Sessions.Where(s => s.Key == "London" && s.Day == "2026-01-13").ToList();
        london.Should().ContainSingle(s => s.Status == TickSessionInventory.Suitable).Which.CaptureId.Should().Be("20260113-060000");
        london.Where(s => s.Status != TickSessionInventory.Suitable).Should().OnlyContain(s => s.Status == "Doppel");
    }

    [Fact]
    public void A_gap_over_60_seconds_inside_the_session_or_a_grouped_stream_is_not_suitable()
    {
        Capture("20260114-060000", "source-1.ndjson", 0.25m, Utc(14, 6, 0), Utc(14, 11, 5), gap: (Utc(14, 9, 0), Utc(14, 9, 3)));
        Capture("20260115-060000", "source-2.ndjson", 0.5m, Utc(15, 6, 0), Utc(15, 11, 5));   // gruppiert (Scale 2) – keine Rohpreise
        var inv = TickSessionInventory.Build(Captures, Cache, Plan, 0.25m);
        inv.Sessions.Single(s => s.Key == "London" && s.Day == "2026-01-14").Status.Should().Be("teilweise");
        inv.Sessions.Should().NotContain(s => s.Day == "2026-01-15");
        inv.Notes.Should().Contain(n => n.StartsWith("20260115-060000") && n.Contains("kein Rohstrom"));
    }

    [Fact]
    public void A_replayed_history_stream_is_not_live_and_never_counts()
    {
        Capture("20260116-060000", "source-1.ndjson", 0.25m, Utc(16, 6, 0), Utc(16, 11, 5), lagSeconds: 3600);
        var inv = TickSessionInventory.Build(Captures, Cache, Plan, 0.25m);
        inv.Sessions.Should().BeEmpty();
        inv.Notes.Should().Contain(n => n.Contains("nicht live"));
    }

    [Fact]
    public void Loading_ticks_returns_only_live_trades_in_the_range_in_market_time_order()
    {
        Capture("20260113-060000", "source-1.ndjson", 0.25m, Utc(13, 6, 0), Utc(13, 7, 0));
        var ticks = TickSessionInventory.LoadTicks(Captures, "20260113-060000", "source-1.ndjson", Utc(13, 6, 30), Utc(13, 6, 40), "MNQ");
        ticks.Should().HaveCount(31).And.BeInAscendingOrder(t => t.Timestamp);
        ticks.Should().OnlyContain(t => t.Symbol == "MNQ" && t.Price == 20000.25m);
    }

    [Theory]
    [InlineData("fehlausbruch-delta-v1", SetupFilterMode.None, false)]
    [InlineData("fehlausbruch-delta-v1-hvn-ha", SetupFilterMode.HvnAndHa, true)]
    [InlineData("fehlausbruch-delta-v1-hvn", SetupFilterMode.HvnOnly, true)]
    [InlineData("fehlausbruch-delta-v1-ha", SetupFilterMode.HaOnly, true)]
    public void Each_frozen_variant_id_maps_to_exactly_one_filter_mode(string id, SetupFilterMode mode, bool filters)
    {
        SetupBacktestStrategy.IsSetupId(id).Should().BeTrue();
        var s = SetupBacktestStrategy.ForId(id);
        (s.Mode, s.WithFilters).Should().Be((mode, filters));
        MtfRunService.UsesPaperPath(new MtfRunRequest { Dataset = "tick-sessions" }).Should().BeTrue("Backtest auf echten Tick-Sessions = Paper-Pfad");
    }
}
