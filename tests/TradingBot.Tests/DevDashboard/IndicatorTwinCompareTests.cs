using System.Globalization;
using FluentAssertions;
using TradingBot.DevDashboard.Services.Live;
using Xunit;

namespace TradingBot.Tests.DevDashboard;

/// <summary>Indikatorvergleich ATAS (zweite Instanz) ↔ Dashboard. Alle Nachrichten synthetisch – keine Marktdaten, kein ATAS.</summary>
public sealed class IndicatorTwinCompareTests
{
    private DateTimeOffset _now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    private AtasLiveFeed Feed() { var f = new AtasLiveFeed(() => _now, TimeSpan.FromSeconds(3), _ => "London"); f.OnConnected("127.0.0.1:1"); f.Ingest(Hello); return f; }

    private const string Hello = """{"type":"hello","schema":"atas-live-1","source":"atas","instrument":"MNQZ6","exchange":"CME","tickSize":0.25,"chartType":"TimeFrame","timeFrame":"1","atasVersion":"8.0.15.306","bridge":"OF Live Bridge 2","sessionId":"S1"}""";
    private const string Inst = """{"type":"inst","inst":"VWAP#2","indicator":"ATAS.Indicators.Technical.VWAP","source":"Trading321.ws","settings":[{"k":"Type","want":"daily","eff":"Daily"},{"k":"Period","want":"300","eff":"300"},{"k":"CustomSessionStart","want":"00:00:00","eff":"00:00:00"}],"failed":[]}""";
    private static string D(decimal d) => d.ToString(CultureInfo.InvariantCulture);
    private static string Bar(long seq, int bar, bool closed, bool ns, decimal vwap, decimal vol, decimal delta, bool hist = false) =>
        $$"""{"type":"bar","seq":{{seq}},"bar":{{bar}},"closed":{{(closed ? "true" : "false")}},"ns":{{(ns ? "true" : "false")}},"hist":{{(hist ? "true" : "false")}},"t":"2026-11-27T08:{{bar:00}}:00Z","tLast":"2026-11-27T08:{{bar:00}}:59Z","o":1,"h":1,"l":1,"c":1,"v":{{D(vol)}},"bid":0,"ask":0,"delta":{{D(delta)}},"ticks":1,"vwap":{{D(vwap)}},"maxDelta":0,"minDelta":0,"fp":[]}""";
    private static string Ind(long seq, string inst, int bar, bool closed, decimal? v) =>
        $$"""{"type":"ind","seq":{{seq}},"inst":"{{inst}}","bar":{{bar}},"closed":{{(closed ? "true" : "false")}},"ns":false,"hist":false,"t":"2026-11-27T08:{{bar:00}}:00Z","tLast":"2026-11-27T08:{{bar:00}}:59Z","vals":[{"i":0,"s":"VWAP","k":"ValueDataSeries","v":{{(v is { } x ? D(x) : "null")}}}]}""";

    [Fact]
    public void Matching_values_give_zero_difference_from_the_ATAS_session_start_on()
    {
        var f = Feed();
        f.Ingest(Inst);
        f.Ingest(Bar(1, 0, true, true, 100m, 10m, 4m));           // Sessionbeginn laut ATAS
        f.Ingest(Ind(2, "VWAP#2", 0, true, 100m));
        f.Ingest(Bar(3, 1, false, false, 110m, 30m, -1m));        // laufende Kerze: Zwischenstand
        f.Ingest(Ind(4, "VWAP#2", 1, false, 107.5m));             // (100·10 + 110·30) / 40
        var r = f.IndicatorCompare();
        r.Instances.Should().ContainSingle(i => i.Id == "VWAP#2" && i.Classification == "gleich konfigurierte zweite Instanz");
        r.Rows.Should().HaveCount(2);
        r.Rows[1].Should().Match<TwinCompareRow>(x => x.Closed == false && x.Atas == 107.5m && x.Dashboard == 107.5m && x.Difference == 0m);
        r.FirstDeviations.Should().BeEmpty();
        r.Chart.Should().Be("MNQZ6 · TimeFrame 1");
    }

    [Fact]
    public void The_first_deviation_is_reported_with_its_sequence_market_time_and_both_values()
    {
        var f = Feed();
        f.Ingest(Bar(1, 0, true, true, 100m, 10m, 4m));
        f.Ingest(Ind(2, "VWAP#2", 0, true, 100m));
        f.Ingest(Bar(3, 1, true, false, 110m, 30m, -1m));
        f.Ingest(Ind(4, "VWAP#2", 1, true, 107.25m));             // ATAS rechnet anders als unsere Annahme
        f.Ingest(Bar(5, 2, true, false, 90m, 10m, 2m));
        f.Ingest(Ind(6, "VWAP#2", 2, true, 104m));
        var first = f.IndicatorCompare().FirstDeviations.Should().ContainSingle().Subject;
        (first.Seq, first.Bar, first.TStart, first.Atas, first.Dashboard, first.Difference).Should().Be((4L, 1, "2026-11-27T08:01:00Z", 107.25m, 107.5m, 0.25m));
    }

    [Fact]
    public void Without_the_ATAS_session_start_there_is_no_dashboard_value_and_nothing_is_filled_in()
    {
        var f = Feed();
        f.Ingest(Bar(1, 5, true, false, 100m, 10m, 4m));          // Sessionbeginn liegt vor dem Empfang
        f.Ingest(Ind(2, "VWAP#2", 5, true, 99m));
        var row = f.IndicatorCompare().Rows.Should().ContainSingle().Subject;
        row.Dashboard.Should().BeNull();
        row.Difference.Should().BeNull();
        row.Basis.Should().Contain("Sessionbeginn (ns) nicht empfangen");
    }

    [Fact]
    public void A_missing_bar_between_session_start_and_the_compared_bar_blocks_the_dashboard_value()
    {
        var f = Feed();
        f.Ingest(Bar(1, 0, true, true, 100m, 10m, 4m));
        f.Ingest(Bar(2, 2, true, false, 100m, 10m, 4m));          // Kerze 1 fehlt
        f.Ingest(Ind(3, "CVD#2", 2, true, 8m));
        f.IndicatorCompare().Rows.Single().Basis.Should().Contain("nicht empfangen");
    }

    [Fact]
    public void A_reset_from_ATAS_starts_a_new_segment_and_old_rows_do_not_mix_in()
    {
        var f = Feed();
        f.Ingest(Bar(1, 0, true, true, 100m, 10m, 4m));
        f.Ingest(Ind(2, "CVD#2", 0, true, 4m));
        int before = f.IndicatorCompare().Segment;
        f.Ingest("""{"type":"reset","seq":3,"r":"2026-11-27T09:00:00Z"}""");
        var r = f.IndicatorCompare();
        r.Segment.Should().Be(before + 1);
        r.Rows.Should().BeEmpty();
    }

    [Fact]
    public void A_checkpoint_keeps_the_latest_row_per_instance_and_labels_a_hand_read_original_as_such()
    {
        var f = Feed();
        f.Ingest(Bar(1, 0, true, true, 100m, 10m, 4m));
        f.Ingest(Ind(2, "VWAP#2", 0, true, 100m));
        f.Ingest(Ind(3, "CVD#2", 0, true, 4m));
        var cp = f.IndicatorCheckpoint("Pause 1: laufende Kerze", "100,00");
        cp.Latest.Select(r => r.Inst).Should().Equal("CVD#2", "VWAP#2");
        cp.OriginalReading.Should().Be("100,00");
        cp.OriginalReadingNote.Should().Contain("nur im Bild sichtbar");
        f.IndicatorCompare().Checkpoints.Should().ContainSingle();
    }

    [Fact]
    public void Values_from_the_test_feed_are_never_labelled_as_an_ATAS_instance()
    {
        var f = new AtasLiveFeed(() => _now, TimeSpan.FromSeconds(3), _ => "London");
        f.OnConnected("x");
        f.Ingest(Hello.Replace("\"source\":\"atas\"", "\"source\":\"test\""));
        f.Ingest(Inst);
        f.IndicatorCompare().Instances.Single().Classification.Should().StartWith("TESTDATEN");
    }

    [Fact]
    public void A_setting_that_did_not_take_effect_marks_the_twin_as_differently_configured()
    {
        var f = Feed();
        f.Ingest("""{"type":"inst","inst":"VWAP#2","indicator":"x","source":"y","settings":[{"k":"Type","want":"daily","eff":"Weekly"}],"failed":[]}""");
        f.IndicatorCompare().Instances.Single().Classification.Should().Be("zweite Instanz – Konfiguration weicht ab");
    }

    [Fact]
    public void Bridge_source_embeds_second_instances_with_the_workspace_settings_and_stays_read_only()
    {
        var root = TradingBot.Tests.Sessions.SessionFixtures.RepoRoot();
        var dir = Path.Combine(root, "research", "atas-live-bridge");
        var s = File.ReadAllText(Path.Combine(dir, "OrderFlowLiveBridge.cs")) + File.ReadAllText(Path.Combine(dir, "OrderFlowLiveBridge.Documented.cs"));
        s.Should().Contain("new VWAP()").And.Contain("new CumulativeDelta()").And.Contain("Add(t.Ind)");
        s.Should().Contain("new Delta()").And.Contain("new SuperTrend()").And.Contain("new ImbalanceRatio()").And.Contain("(\"AbsorptionDeltaThreshold\", \"250\")")
            .And.Contain("(\"Multiplier\", \"1.7\")");
        s.Should().Contain("(\"Type\", \"daily\")").And.Contain("(\"VolumeMode\", \"total\")").And.Contain("(\"SessionCumDeltaMode\", \"defaultSession\")");
        s.Should().Contain("IsNewSession(i)").And.Contain("(\"type\", \"reset\")");
        s.Should().NotContain("TradingManager.").And.NotContain("TradingManager?.").And.NotContain("OpenOrder").And.NotContain("SendOrder");
    }
}
