using FluentAssertions;
using TradingBot.Application.Strategies.Research;
using TradingBot.AtasDemo;
using Xunit;

namespace TradingBot.Tests.AtasDemo;

/// <summary>Absicherung des ATAS-Demo-Adapters: Chart-Scale/Instrument/Zeitrahmen, Konfiguration aus config/, Order-Sperre, Überfüllung.</summary>
public class AtasDemoHardeningTests
{
    private static readonly InstrumentSpec Mnq = new("MNQ", 0.25m, 0.50m, TestRolls.Repo);
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 15, 0, 0, TimeSpan.Zero);   // nach dem Rolltermin Z6 → H7
    private static ChartFacts Chart(decimal chartTick = 0.25m, string code = "MNQH7", decimal phys = 0.25m, decimal cost = 0.50m, string type = "TimeFrame", string tf = "M1") =>
        new("MNQ", code, phys, cost, chartTick, type, tf);

    [Fact]
    public void Scale_1_mnq_one_minute_chart_passes()
    {
        ChartGate.Blockers(Chart(), Mnq, Now).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0.50, "2")]
    [InlineData(1.00, "4")]
    public void Grouped_chart_tick_is_blocked_with_scale_in_reason(decimal chartTick, string scale)
    {
        // ATAS liefert bei Scale 2/4 InstrumentInfo.TickSize 0,50/1,00 – das darf nie die Kontrakt-Tickgröße ersetzen.
        var b = ChartGate.Blockers(Chart(chartTick), Mnq, Now);
        b.Should().ContainSingle(x => x.Contains($"Chart-Scale {scale}") && x.Contains("Scale 1"));
    }

    [Fact]
    public void Wrong_instrument_and_wrong_tick_value_are_blocked()
    {
        ChartGate.Blockers(new ChartFacts("NQ", "NQH7", 0.25m, 5m, 0.25m, "TimeFrame", "M1"), Mnq, Now)
            .Should().Contain(x => x.StartsWith("Falsches Instrument")).And.Contain(x => x.StartsWith("Tickwert"));
        ChartGate.Blockers(Chart(phys: 0m), Mnq, Now).Should().Contain(x => x.Contains("Physische Tickgröße"));
    }

    [Theory]
    [InlineData("TimeFrame", "M5")]
    [InlineData("RangeXV", "4")]
    [InlineData("", "")]
    public void Wrong_or_unreadable_timeframe_is_blocked(string type, string tf)
    {
        ChartGate.Blockers(Chart(type: type, tf: tf), Mnq, Now).Should().ContainSingle(x => x.StartsWith("Falscher Zeitrahmen"));
    }

    [Fact]
    public void Missing_config_blocks()
    {
        ChartGate.Blockers(Chart(), null, Now).Should().ContainSingle(x => x.Contains("Instrument-Konfiguration fehlt"));
    }

    [Fact]
    public void Chart_blockers_flow_into_the_order_gate()
    {
        var f = new SimulatorFacts("Simulator", false, false, "SIM-1", true, true, true);
        var g = DemoGate.Evaluate(f, "SIM-1", true, true, true, 0, ChartGate.Blockers(Chart(1.00m), Mnq, Now));
        g.OrdersAllowed.Should().BeFalse();
        g.Blockers[0].Should().Contain("Chart-Scale 4");
    }

    [Fact]
    public void Config_is_read_from_repository_config_files()
    {
        string root = FindRepo();
        string dir = Path.Combine(Path.GetTempPath(), "fob-cfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.Copy(Path.Combine(root, "config", "instruments", "mnq.example.json"), Path.Combine(dir, "instrument.json"));
            File.Copy(Path.Combine(root, "config", "sessions", "london-newyork.example.json"), Path.Combine(dir, "sessions.json"));
            DemoConfig.TryLoad(dir, out var errNoRolls).Should().BeNull();                 // ohne Rollkalender: gesperrt
            errNoRolls.Should().Contain("Rollkalender");
            File.Copy(Path.Combine(root, "config", "calendars", "cme-equity-rolls.json"), Path.Combine(dir, "rolls.json"));
            var c = DemoConfig.TryLoad(dir, out var err);
            err.Should().BeNull();
            (c!.Instrument.Symbol, c.Instrument.TickSize, c.Instrument.TickValue).Should().Be(("MNQ", 0.25m, 0.50m));
            c.Instrument.Rolls!.Front("MNQ", new DateOnly(2026, 12, 14))!.Code.Should().Be("MNQH7");
            c.CloseOutMinutes.Should().Be(5);
            c.Plan.Definitions.Select(d => d.Key).Should().Equal("London", "NewYork");
            DemoConfig.TryLoad(Path.Combine(dir, "fehlt"), out var err2).Should().BeNull();
            err2.Should().Contain("instrument.json");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Order_lock_admits_exactly_one_instance_even_on_the_same_thread()
    {
        string dir = Path.Combine(Path.GetTempPath(), "fob-lock-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var a = DemoOrderLock.TryAcquire(dir, "sim-abc", "A");
            a.Should().NotBeNull();
            DemoOrderLock.TryAcquire(dir, "sim-abc", "B").Should().BeNull();   // gleicher Thread, gleicher Prozess: trotzdem gesperrt
            using (var other = DemoOrderLock.TryAcquire(dir, "sim-other", "C")) other.Should().NotBeNull();
            a!.Dispose();
            using var b = DemoOrderLock.TryAcquire(dir, "sim-abc", "B");
            b.Should().NotBeNull();
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Overfill_when_stop_and_target_both_fill_is_flattened_and_halts()
    {
        var log = new List<DemoEvent>();
        var t0 = new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);
        var c = new DemoOrderController(0.25m, 3, "sim-x", "MNQ", "run", (_, _) => true, log.Add, _ => { });
        var s = new Br0Signal("br0-v1-newyork-20261214t1500", "V1", "NewYork", "2026-12-14", true, t0, 21000m, 20990m, "t");
        var e = c.OnSignal(s, t0.AddSeconds(1), t0.AddHours(2), new DemoGateResult(true, Array.Empty<string>(), "sim-x"), 21000m, 21000m)[0].Tag;
        var prot = c.OnFill(e, 3, 21000m, t0, t0.AddSeconds(2), null, "-", true);
        var stop = prot.OfType<PlaceStop>().Single(); var target = prot.OfType<PlaceLimit>().Single();
        c.OnFill(target.Tag, 3, 21020m, t0.AddMinutes(5), t0.AddMinutes(5), null, "-", true);
        // Ohne Server-OCO wird auch der Stop gefüllt, bevor das Storno ankommt → eigene Gegenposition −3
        var fix = c.OnFill(stop.Tag, 3, 20990m, t0.AddMinutes(5), t0.AddMinutes(5).AddSeconds(1), null, "-", true);
        c.ExpectedNet.Should().Be(-3);
        var m = fix.OfType<PlaceMarket>().Single();
        m.Buy.Should().BeTrue(); m.Qty.Should().Be(3); m.Tag.Should().EndWith(":R");
        c.OnFill(m.Tag, 3, 20991m, t0.AddMinutes(5), t0.AddMinutes(5).AddSeconds(2), null, "-", true);
        c.ExpectedNet.Should().Be(0);
        c.Phase.Should().Be(DemoPhase.Halted);
        c.HaltReason.Should().Contain("Überfüllung");
        log.Should().Contain(x => x.Type == "overfill");
    }

    private static string FindRepo()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "TradingBot.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Repo nicht gefunden");
    }
}
