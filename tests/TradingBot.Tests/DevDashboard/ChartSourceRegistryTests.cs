using FluentAssertions;
using TradingBot.DevDashboard.Services.Live;
using Xunit;

namespace TradingBot.Tests.DevDashboard;

/// <summary>Drei MNQ-Charts gleichzeitig (1m, 5m, 4RxV). Alle Nachrichten synthetisch – keine Marktdaten, kein ATAS.</summary>
public sealed class ChartSourceRegistryTests
{
    private readonly DateTimeOffset _now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    private static string Hello(string session, string chartType, string tf) =>
        $$"""{"type":"hello","schema":"atas-live-1","source":"atas","instrument":"MNQZ6","exchange":"CME","tickSize":0.25,"chartType":"{{chartType}}","timeFrame":"{{tf}}","atasVersion":"8.0.15.306","bridge":"OF Live Bridge 3","sessionId":"{{session}}","chartKey":"MNQZ6|{{chartType}}|{{tf}}"}""";
    private static string Trade(long seq, string t, decimal p) =>
        $$"""{"type":"trade","seq":{{seq}},"t":"{{t}}","r":"{{t}}","p":{{p.ToString(System.Globalization.CultureInfo.InvariantCulture)}},"v":1,"d":"Buy"}""";
    private static string Bar(long seq, int bar, bool closed, string t, string tLast, string tm, decimal c) =>
        $$"""{"type":"bar","seq":{{seq}},"bar":{{bar}},"closed":{{(closed ? "true" : "false")}},"ns":false,"hist":false,"t":"{{t}}","tLast":"{{tLast}}","tm":"{{tm}}","o":1,"h":1,"l":1,"c":{{c}},"v":5,"bid":2,"ask":3,"delta":1,"ticks":5,"vwap":1,"maxDelta":2,"minDelta":-1,"fp":[{"p":1,"b":2,"a":3}]}""";

    private (ChartSourceRegistry R, AtasLiveFeed F) Three()
    {
        var f = new AtasLiveFeed(() => _now, TimeSpan.FromSeconds(3), _ => "London");
        var r = new ChartSourceRegistry(f, () => _now);
        r.OnConnected(1, "a"); r.Ingest(1, Hello("S1", "TimeFrame", "1"));
        r.OnConnected(2, "b"); r.Ingest(2, Hello("S2", "TimeFrame", "5"));
        r.OnConnected(3, "c"); r.Ingest(3, Hello("S3", "RangeXV", "4"));
        return (r, f);
    }

    [Fact]
    public void Three_charts_send_in_parallel_without_replacing_each_other_and_trades_are_booked_once()
    {
        var (r, f) = Three();
        foreach (var id in new[] { 1, 2, 3 })
            for (int k = 1; k <= 4; k++) r.Ingest(id, Trade(k, $"2026-11-27T08:00:0{k}Z", 20000 + k));
        f.Snapshot().Counters.Trades.Should().Be(4, "dieselben Markttrades kommen dreimal an, werden aber nur einmal verbucht");
        var src = r.Sources();
        src.Should().HaveCount(3).And.OnlyContain(s => s.Connected);
        src.Count(s => s.IsMarketSource).Should().Be(1);
        src.Where(s => !s.IsMarketSource).Should().OnlyContain(s => s.DuplicateMarketLines == 4 && s.MarketLinesUsed == 0);
        src.Select(s => s.ChartKey).Should().BeEquivalentTo("MNQZ6|TimeFrame|1", "MNQZ6|TimeFrame|5", "MNQZ6|RangeXV|4");
    }

    [Fact]
    public void Bars_stay_with_their_chart_instance()
    {
        var (r, _) = Three();
        r.Ingest(1, Bar(1, 10, false, "2026-11-27T08:00:00Z", "2026-11-27T08:00:30Z", "2026-11-27T08:00:30Z", 101));
        r.Ingest(3, Bar(1, 77, false, "2026-11-27T08:00:20Z", "2026-11-27T08:00:30Z", "2026-11-27T08:00:30Z", 303));
        var snap = r.Snapshot(AtasLiveFeed.ParseTime("2026-11-27T08:00:30Z"));
        snap.Charts.Single(c => c.Source.ChartKey == "MNQZ6|TimeFrame|1").Bar!.Close.Should().Be(101);
        snap.Charts.Single(c => c.Source.ChartKey == "MNQZ6|RangeXV|4").Bar!.Close.Should().Be(303);
        snap.Charts.Single(c => c.Source.ChartKey == "MNQZ6|TimeFrame|5").Bar.Should().BeNull();
    }

    [Fact]
    public void A_snapshot_at_a_market_time_never_shows_a_close_or_value_that_became_known_later()
    {
        var (r, _) = Three();
        // laufende Kerze um 08:00:30 bekannt, Schluss erst mit dem ersten Trade der nächsten Kerze (08:01:02) bekannt
        r.Ingest(1, Bar(1, 10, false, "2026-11-27T08:00:00Z", "2026-11-27T08:00:30Z", "2026-11-27T08:00:30Z", 101));
        r.Ingest(1, Bar(2, 10, true, "2026-11-27T08:00:00Z", "2026-11-27T08:00:58Z", "2026-11-27T08:01:02Z", 105));
        var at = r.Snapshot(AtasLiveFeed.ParseTime("2026-11-27T08:00:59Z")).Charts.Single(c => c.Source.SourceId == 1).Bar!;
        (at.Closed, at.Close, at.Tm).Should().Be((false, 101m, "2026-11-27T08:00:30Z"));
        var later = r.Snapshot(AtasLiveFeed.ParseTime("2026-11-27T08:01:02Z")).Charts.Single(c => c.Source.SourceId == 1).Bar!;
        (later.Closed, later.Close).Should().Be((true, 105m));
    }

    [Fact]
    public void Without_a_time_the_snapshot_uses_the_latest_market_time_all_connected_charts_have_reached()
    {
        var (r, _) = Three();
        r.Ingest(1, Bar(1, 10, false, "2026-11-27T08:00:00Z", "2026-11-27T08:00:40Z", "2026-11-27T08:00:40Z", 1));
        r.Ingest(2, Bar(1, 10, false, "2026-11-27T08:00:00Z", "2026-11-27T08:00:35Z", "2026-11-27T08:00:35Z", 1));
        r.Ingest(3, Bar(1, 10, false, "2026-11-27T08:00:00Z", "2026-11-27T08:00:38Z", "2026-11-27T08:00:38Z", 1));
        var s = r.Snapshot();
        s.At.Should().Be("2026-11-27T08:00:35.0000000Z");
        s.AtBasis.Should().Contain("Minimum");
    }

    [Fact]
    public void When_the_market_source_disconnects_another_chart_takes_over_and_the_gap_is_reported()
    {
        var (r, f) = Three();
        int market = r.Sources().Single(s => s.IsMarketSource).SourceId;
        r.OnDisconnected(market, "ATAS-Chart geschlossen");
        var now = r.Sources();
        now.Single(s => s.SourceId == market).Connected.Should().BeFalse();
        now.Count(s => s.IsMarketSource).Should().Be(1);
        f.Snapshot().Status.Should().Be("verbunden");
        r.Snapshot().Notes.Should().Contain(n => n.Contains("Marktquelle") && n.Contains("können fehlen"), "ein Quellenwechsel ist eine mögliche Lücke im Trade-Strom");
    }

    [Fact]
    public void A_marker_drawn_for_an_earlier_bar_is_recorded_with_the_moment_it_first_became_visible()
    {
        var (r, _) = Three();
        string Vals(long seq, int bar, string tm, string window) =>
            "{\"type\":\"chartvals\",\"seq\":" + seq + ",\"chartKey\":\"MNQZ6|RangeXV|4\",\"bar\":" + bar + ",\"closed\":false,\"hist\":false,\"t\":\"2026-11-27T08:00:00Z\",\"tLast\":\"" + tm +
            "\",\"tm\":\"" + tm + "\",\"inst\":[{\"id\":\"HeavyAbsorptionIndicator#1\",\"p\":0,\"v\":[],\"probe\":{\"_bigTrades\":{\"count\":1,\"window\":{" + window + "}}}}]}";
        r.Ingest(3, Vals(1, 5, "2026-11-27T08:00:10Z", ""));
        r.Ingest(3, Vals(2, 7, "2026-11-27T08:00:20Z", "\"5\":[20001.25,40,1,2,true,false]"));
        r.Ingest(3, Vals(3, 8, "2026-11-27T08:00:30Z", "\"5\":[20001.25,55,1,2,true,false]"));
        var m = r.Snapshot(AtasLiveFeed.ParseTime("2026-11-27T08:00:30Z")).Charts.Single(c => c.Source.SourceId == 3).Markers.Single();
        (m.MarkerBar, m.CurrentBarAtFirstSight, m.AfterItsBar, m.FirstTm, m.Changes).Should().Be((5, 7, true, "2026-11-27T08:00:20Z", 1));
        r.Snapshot(AtasLiveFeed.ParseTime("2026-11-27T08:00:15Z")).Charts.Single(c => c.Source.SourceId == 3).Markers.Should().BeEmpty();
    }

    [Fact]
    public void The_chart_inventory_is_kept_per_chart()
    {
        var (r, _) = Three();
        r.Ingest(2, """{"type":"chartinv","seq":1,"chartKey":"MNQZ6|TimeFrame|5","panels":[{"i":0,"id":"p0","isChart":true,"visible":true,"objects":[],"indicators":[{"id":"CumulativeDelta#a","type":"ATAS.Indicators.Technical.CumulativeDelta","label":"CVD - Cumulative Volume Delta (Bars, True)","self":false,"settings":{},"series":[],"probes":[]}]}]}""");
        var c = r.Snapshot(_now).Charts.Single(x => x.Source.SourceId == 2);
        c.Source.HasInventory.Should().BeTrue();
        c.Inventory!.Value.GetProperty("panels")[0].GetProperty("indicators")[0].GetProperty("label").GetString().Should().StartWith("CVD");
        r.Snapshot(_now).Charts.Single(x => x.Source.SourceId == 1).Inventory.Should().BeNull();
    }

    private static string Vals(long seq, int bar, bool closed, string tm, string dots) =>
        "{\"type\":\"chartvals\",\"seq\":" + seq + ",\"chartKey\":\"MNQZ6|RangeXV|4\",\"access\":\"dokumentiert\",\"bar\":" + bar + ",\"closed\":" + (closed ? "true" : "false")
        + ",\"hist\":false,\"t\":\"" + tm + "\",\"tLast\":\"" + tm + "\",\"tm\":\"" + tm + "\",\"inst\":["
        + "{\"id\":\"Kerze\",\"k\":\"Original\",\"v\":{\"delta\":-44,\"maxDelta\":11,\"minDelta\":-48,\"volume\":202,\"maxVolPrice\":26831.5}},"
        + "{\"id\":\"Delta#2\",\"k\":\"zweite Instanz\",\"v\":{\"Delta\":-44},\"markers\":{\"Absorption Dots\":{\"window\":" + dots + "}}}]}";

    [Fact]
    public void Markers_from_a_public_data_series_are_recorded_with_first_sighting_and_flagged_when_drawn_after_their_bar()
    {
        var (r, _) = Three();
        r.Ingest(3, Vals(1, 40, false, "2026-11-27T08:10:00Z", "{}"));
        r.Ingest(3, Vals(2, 41, false, "2026-11-27T08:10:20Z", "{\"40\":[1,2,3,4]}"));
        var early = r.Snapshot(AtasLiveFeed.ParseTime("2026-11-27T08:10:05Z")).Charts.Single(c => c.Source.SourceId == 3);
        early.Markers.Should().BeEmpty("der Absorptionspunkt war um 08:10:05 noch nicht bekannt");
        var m = r.Snapshot(AtasLiveFeed.ParseTime("2026-11-27T08:10:20Z")).Charts.Single(c => c.Source.SourceId == 3).Markers.Single();
        (m.Instance, m.Field, m.MarkerBar, m.CurrentBarAtFirstSight, m.AfterItsBar).Should().Be(("Delta#2", "Absorption Dots", 40, 41, true));
    }

    [Fact]
    public void A_specific_bar_is_returned_as_known_at_the_market_time_with_its_original_candle_values()
    {
        var (r, _) = Three();
        r.Ingest(3, Bar(1, 40, false, "2026-11-27T08:10:00Z", "2026-11-27T08:10:10Z", "2026-11-27T08:10:10Z", 26830));
        r.Ingest(3, Vals(2, 40, false, "2026-11-27T08:10:10Z", "{}"));
        r.Ingest(3, Bar(3, 40, true, "2026-11-27T08:10:00Z", "2026-11-27T08:10:19Z", "2026-11-27T08:10:20Z", 26831));
        var open = r.BarDetail(3, 40, AtasLiveFeed.ParseTime("2026-11-27T08:10:15Z"))!;
        (open.Bar!.Closed, open.Bar.Close, open.Values!.Seq).Should().Be((false, 26830m, 2L));
        var closed = r.BarDetail(3, 40)!;
        (closed.Bar!.Closed, closed.Bar.Close, closed.Bar.Footprint.Single().Bid).Should().Be((true, 26831m, 2m));
        r.RecentBars(3, 5).Single().Should().Match<ChartBarRef>(b => b.Bar == 40 && b.Closed);
        r.BarDetail(99, 1).Should().BeNull();
    }
}
