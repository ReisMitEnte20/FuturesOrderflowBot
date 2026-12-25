using TradingBot.Pulse24;
using Xunit;

namespace TradingBot.Tests.Pulse24;

/// <summary>PULSE 24: Kalender (America/Chicago, Feiertage, DST), Kausalität des Kerns, konservative Simulation, Risiko-Gate, Konfiguration.</summary>
public class Pulse24Tests
{
    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "TradingBot.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Repo nicht gefunden");
    }

    private static readonly Lazy<CmeEquityCalendar> RealCal = new(() => CmeEquityCalendar.Load(Path.Combine(Root(), "config", "calendars", "cme-equity-holidays.json")));
    private static CmeEquityCalendar Cal => RealCal.Value;
    private static DateTime Ct(int y, int mo, int d, int h, int mi) => Cal.FromCt(new DateTime(y, mo, d, h, mi, 0));

    // ---------------- Kalender ----------------

    [Fact]
    public void Calendar_RegularWeek_OpenCloseMaintenanceWeekend()
    {
        Assert.True(Cal.IsOpen(Ct(2024, 1, 10, 10, 0)));          // Mi 10:00 CT
        Assert.False(Cal.IsOpen(Ct(2024, 1, 10, 16, 30)));        // Wartung 16:00–17:00
        Assert.True(Cal.IsOpen(Ct(2024, 1, 10, 17, 0)));          // Wiedereröffnung
        Assert.False(Cal.IsOpen(Ct(2024, 1, 12, 16, 0)));         // Fr ab 16:00 zu
        Assert.False(Cal.IsOpen(Ct(2024, 1, 13, 12, 0)));         // Sa
        Assert.False(Cal.IsOpen(Ct(2024, 1, 14, 16, 59)));        // So vor 17:00
        Assert.True(Cal.IsOpen(Ct(2024, 1, 14, 17, 0)));          // So 17:00 offen
    }

    [Fact]
    public void Calendar_UsesChicagoTimeAcrossDst()
    {
        // 21:00 UTC = 15:00 CST (Winter, offen) bzw. 16:00 CDT (Sommer, Wartung)
        Assert.True(Cal.IsOpen(new DateTime(2024, 1, 10, 21, 0, 0, DateTimeKind.Utc)));
        Assert.False(Cal.IsOpen(new DateTime(2024, 7, 10, 21, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void Calendar_TradingDay_StartsAt17CtAndSkipsClosedDays()
    {
        Assert.Equal(new DateOnly(2024, 1, 15), Cal.TradingDay(Ct(2024, 1, 14, 17, 30)));   // So abends → Mo
        Assert.Equal(new DateOnly(2024, 1, 12), Cal.TradingDay(Ct(2024, 1, 12, 15, 0)));    // Fr nachmittags → Fr
        Assert.Equal(new DateOnly(2024, 1, 11), Cal.TradingDay(Ct(2024, 1, 10, 18, 0)));    // deutscher Kalendertag ≠ Börsentag
        Assert.Equal(new DateOnly(2024, 12, 26), Cal.TradingDay(Ct(2024, 12, 25, 17, 0)));  // nach Weihnachten
    }

    [Fact]
    public void Calendar_Holidays_ChristmasEveEarlyCloseNoEveningSession()
    {
        Assert.True(Cal.IsOpen(Ct(2024, 12, 24, 12, 0)));
        Assert.False(Cal.IsOpen(Ct(2024, 12, 24, 12, 15)));       // Frühschluss 12:15
        Assert.False(Cal.IsOpen(Ct(2024, 12, 24, 18, 0)));        // keine Abendsitzung
        Assert.False(Cal.IsOpen(Ct(2024, 12, 25, 10, 0)));        // Weihnachten zu
        Assert.True(Cal.IsOpen(Ct(2024, 12, 25, 17, 0)));         // Wiedereröffnung
        Assert.Equal(Ct(2024, 12, 24, 12, 15), Cal.NextCloseUtc(Ct(2024, 12, 24, 9, 0)));
    }

    [Fact]
    public void Calendar_Holidays_MondayHaltAndGoodFridayNfp()
    {
        Assert.True(Cal.IsOpen(Ct(2024, 1, 15, 11, 59)));         // MLK: bis 12:00
        Assert.False(Cal.IsOpen(Ct(2024, 1, 15, 12, 0)));
        Assert.True(Cal.IsOpen(Ct(2024, 1, 15, 17, 0)));
        Assert.Equal(Ct(2024, 1, 15, 12, 0), Cal.NextCloseUtc(Ct(2024, 1, 14, 20, 0)));
        // Karfreitag 2026 (NFP): Do 17:00 offen, Fr 08:15 Schluss
        Assert.True(Cal.IsOpen(Ct(2026, 4, 2, 18, 0)));
        Assert.Equal(Ct(2026, 4, 3, 8, 15), Cal.NextCloseUtc(Ct(2026, 4, 2, 18, 0)));
        Assert.False(Cal.IsOpen(Ct(2026, 4, 3, 9, 0)));
        // Karfreitag 2024 ganz zu, auch keine Do-Abendsitzung
        Assert.False(Cal.IsOpen(Ct(2024, 3, 28, 18, 0)));
        Assert.False(Cal.IsOpen(Ct(2024, 3, 29, 10, 0)));
    }

    [Fact]
    public void Calendar_FailClosedOutsideValidity()
    {
        Assert.False(Cal.IsOpen(Ct(2028, 1, 5, 10, 0)));
        Assert.True(Cal.Holidays.Count >= 60);
        Assert.Contains(Cal.Holidays, h => h.Date == new DateOnly(2025, 1, 9) && h.CloseCt == new TimeOnly(8, 30));
    }

    [Fact]
    public void Calendar_Segments()
    {
        Assert.Equal(MarketSegment.GlobexOpen, Cal.Segment(Ct(2024, 1, 10, 17, 30)));
        Assert.Equal(MarketSegment.Asia, Cal.Segment(Ct(2024, 1, 10, 22, 0)));
        Assert.Equal(MarketSegment.LondonEu, Cal.Segment(Ct(2024, 1, 11, 3, 0)));
        Assert.Equal(MarketSegment.NyOpen, Cal.Segment(Ct(2024, 1, 11, 8, 45)));
        Assert.Equal(MarketSegment.PostClose, Cal.Segment(Ct(2024, 1, 11, 15, 30)));
        Assert.Equal(MarketSegment.Closed, Cal.Segment(Ct(2024, 1, 11, 16, 30)));
    }

    // ---------------- Konfiguration ----------------

    [Fact]
    public void Config_CostsComeFromConfigFiles_AndOrdersAreOff()
    {
        var c = Pulse24Config.Load(Root());
        Assert.Equal(0.25, c.Costs.TickSize);
        Assert.Equal(0.50, c.Costs.TickValue);
        Assert.Equal(0.50, c.Costs.FeePerSideUsd);
        Assert.Equal(5, c.Risk.MaxEntriesPerTradingDay);
        Assert.False(c.OrderPermission);
    }

    [Fact]
    public void CoreAssembly_HasNoExecutionOrBrokerReference()
    {
        var refs = typeof(Pulse24Core).Assembly.GetReferencedAssemblies().Select(r => r.Name ?? "").ToList();
        Assert.DoesNotContain(refs, r => r.StartsWith("TradingBot.", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, r => r.Contains("ATAS", StringComparison.OrdinalIgnoreCase) || r.Contains("Rithmic", StringComparison.OrdinalIgnoreCase));
    }

    // ---------------- Kern ----------------

    private static List<Bar1m> Synthetic(int n, int seed, bool orderflow = false)
    {
        // Nur für Unit-Tests (deterministisch), nie als Forschungsbeleg.
        var rng = new Random(seed);
        var list = new List<Bar1m>(n);
        var t = Ct(2024, 2, 5, 17, 0); // Mo 17:00 CT
        double px = 17000;
        while (list.Count < n)
        {
            if (!Cal.IsOpen(t)) { t = t.AddMinutes(1); continue; }
            var o = px; var step = (rng.NextDouble() - 0.5) * (rng.NextDouble() < 0.03 ? 40 : 6);
            var c = Math.Round((o + step) * 4) / 4;
            var h = Math.Max(o, c) + Math.Round(rng.NextDouble() * 8) / 4; var l = Math.Min(o, c) - Math.Round(rng.NextDouble() * 8) / 4;
            var v = 100 + rng.Next(400) * (rng.NextDouble() < 0.05 ? 5 : 1);
            double? buy = orderflow ? Math.Round(v * rng.NextDouble()) : null;
            list.Add(new Bar1m(t, o, h, l, c, v, buy, orderflow ? v - buy : null));
            px = c; t = t.AddMinutes(1);
        }
        return list;
    }

    [Fact]
    public void Core_IsCausal_SignalsDoNotDependOnFutureBars()
    {
        var bars = Synthetic(30_000, 11);
        var full = new List<Pulse24Signal>(); var core = new Pulse24Core(Cal);
        foreach (var b in bars) full.AddRange(core.OnBarClosed(b));
        var cut = 20_000; var cutTime = bars[cut - 1].EndUtc;
        var prefix = new List<Pulse24Signal>(); var core2 = new Pulse24Core(Cal);
        foreach (var b in bars.Take(cut)) prefix.AddRange(core2.OnBarClosed(b));
        Assert.True(full.Count > 0);
        Assert.Equal(full.Where(s => s.BarCloseUtc <= cutTime).ToList(), prefix);
    }

    [Fact]
    public void Core_IsDeterministic()
    {
        var bars = Synthetic(8_000, 5);
        List<Pulse24Signal> Run() { var c = new Pulse24Core(Cal); return bars.SelectMany(b => c.OnBarClosed(b)).ToList(); }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Core_SuppressesHistoricalSignalsBeforeArming()
    {
        var bars = Synthetic(30_000, 11);
        var arm = bars[25_000].StartUtc;
        var core = new Pulse24Core(Cal) { EmitFromUtc = arm };
        var sigs = bars.SelectMany(b => core.OnBarClosed(b)).ToList();
        Assert.All(sigs, s => Assert.True(s.BarCloseUtc > arm));
    }

    [Fact]
    public void Core_WithoutOrderflow_S3ReportsInsufficientData_NeverInvents()
    {
        var bars = Synthetic(3_000, 3);
        var core = new Pulse24Core(Cal);
        var sigs = bars.SelectMany(b => core.OnBarClosed(b)).ToList();
        Assert.DoesNotContain(sigs, s => s.Family == Pulse24Family.S3AbsorptionReversal);
        Assert.Contains(core.Status[Pulse24Family.S3AbsorptionReversal].State, new[] { FamilyState.InsufficientData, FamilyState.MarketClosed });
        var core2 = new Pulse24Core(Cal);
        foreach (var b in Synthetic(3_000, 3, orderflow: true)) core2.OnBarClosed(b);
        Assert.NotEqual(FamilyState.InsufficientData, core2.Status[Pulse24Family.S3AbsorptionReversal].State);
    }

    [Fact]
    public void Core_WarmupVisibleBeforeEnoughHistory()
    {
        var core = new Pulse24Core(Cal);
        foreach (var b in Synthetic(10, 1)) core.OnBarClosed(b);
        Assert.All(core.Status.Values, s => Assert.Equal(FamilyState.Warmup, s.State));
    }

    // ---------------- Simulation ----------------

    private static readonly Pulse24Costs Costs = new(0.25, 0.50, 0.50, 1, 1);

    private static Pulse24Signal Sig(int dir, DateTime barStart) =>
        new(Pulse24Family.S1MomentumExpansion, dir, barStart, 100, 101, 99, 2, null, null, "test");

    [Fact]
    public void Simulator_AmbiguousBar_StopFirst_AndCostsApplied()
    {
        var t0 = Ct(2024, 1, 10, 10, 0);
        var bars = new List<Bar1m> { new(t0, 100, 100, 100, 100, 1), new(t0.AddMinutes(1), 100, 120, 80, 100, 1) };
        var plan = new ExitPlan("E3", ExitKind.Fixed, 40, 60, 60);
        var r = Pulse24Simulator.Simulate(bars, 1, Sig(1, t0), plan, Costs, t0.AddHours(5), MarketSegment.Midday, new DateOnly(2024, 1, 10));
        Assert.True(r.Ambiguous);
        Assert.StartsWith("Stop", r.ExitReason);
        // Einstieg 100,25 (1 Tick), Stop 90,25 − 1 Tick = 90,00 → −41 Ticks = −20,50 USD − 1,00 Gebühr
        Assert.Equal(-21.5, r.NetUsd, 6);
        var r2 = Pulse24Simulator.Simulate(bars, 1, Sig(1, t0), plan, Costs, t0.AddHours(5), MarketSegment.Midday, new DateOnly(2024, 1, 10), targetFirstOnAmbiguous: true);
        Assert.StartsWith("Ziel", r2.ExitReason);
    }

    [Fact]
    public void Simulator_TargetNeedsTradeThrough_AndGapStopFillsAtOpen()
    {
        var t0 = Ct(2024, 1, 10, 10, 0);
        // Einstieg 100,25; Ziel 115,25 → braucht Hoch ≥ 115,50
        var bars = new List<Bar1m> { new(t0, 100, 100, 100, 100, 1), new(t0.AddMinutes(1), 100, 115.25, 100, 110, 1), new(t0.AddMinutes(2), 85, 86, 84, 85, 1) };
        var r = Pulse24Simulator.Simulate(bars, 1, Sig(1, t0), new ExitPlan("E3", ExitKind.Fixed, 40, 60, 60), Costs, t0.AddHours(5), MarketSegment.Midday, new DateOnly(2024, 1, 10));
        Assert.Equal("Stop (Gap)", r.ExitReason);
        Assert.Equal(84.75, r.ExitPrice, 6);
    }

    [Fact]
    public void Simulator_BreakEvenActsOnlyFromNextBar_NeverRetroactive()
    {
        var t0 = Ct(2024, 1, 10, 10, 0);
        // Bar 1 erreicht +32 Ticks und fällt im selben Bar unter den Einstieg: BE darf hier noch nicht greifen
        var bars = new List<Bar1m> { new(t0, 100, 100, 100, 100, 1), new(t0.AddMinutes(1), 100, 108.25, 99, 101, 1), new(t0.AddMinutes(2), 101, 101, 99.5, 100, 1) };
        var plan = new ExitPlan("M2", ExitKind.Fixed, 40, 60, 60, Management.Be30);
        var r = Pulse24Simulator.Simulate(bars, 1, Sig(1, t0), plan, Costs, t0.AddHours(5), MarketSegment.Midday, new DateOnly(2024, 1, 10));
        Assert.Equal("Stop (BE/Trail)", r.ExitReason);
        Assert.Equal(t0.AddMinutes(3), r.ExitUtc);
    }

    [Fact]
    public void Simulator_FlattensBeforeClose()
    {
        var t0 = Ct(2024, 1, 10, 15, 50);
        var bars = Enumerable.Range(0, 8).Select(i => new Bar1m(t0.AddMinutes(i), 100, 100.5, 99.5, 100, 1)).ToList();
        var flatten = Cal.NextCloseUtc(t0).AddMinutes(-5);
        var r = Pulse24Simulator.Simulate(bars, 1, Sig(1, t0), new ExitPlan("E3", ExitKind.Fixed, 40, 60, 60), Costs, flatten, MarketSegment.PostClose, new DateOnly(2024, 1, 10));
        Assert.Equal("Flat vor Handelsschluss", r.ExitReason);
        Assert.Equal(Ct(2024, 1, 10, 15, 55), r.ExitUtc);
    }

    // ---------------- Risiko-Gate ----------------

    private static readonly Pulse24Risk Risk = new(5, 15, 120, 10, 15, 5);

    [Fact]
    public void Gate_MaxFiveEntriesPerTradingDay_SurvivesRestart()
    {
        var gate = new Pulse24RiskGate(Cal, Risk, Costs);
        var t = Ct(2024, 1, 10, 9, 0);
        for (var i = 0; i < 5; i++)
        {
            Assert.True(gate.Check(Pulse24Family.S4LiquiditySweep, i % 2 == 0 ? 1 : -1, t.AddMinutes(i * 30), false).Approved);
            gate.OnEntry(t.AddMinutes(i * 30));
            gate.OnExit(Pulse24Family.S4LiquiditySweep, 1, t.AddMinutes(i * 30), t.AddMinutes(i * 30 + 1), 5);
        }
        var path = Path.Combine(Path.GetTempPath(), $"pulse24-ledger-{Guid.NewGuid():N}.json");
        try
        {
            gate.Ledger.Save(path);
            var restarted = new Pulse24RiskGate(Cal, Risk, Costs, Pulse24DailyLedger.LoadOrNew(path));
            var d = restarted.Check(Pulse24Family.S6DirectionalChange, 1, t.AddHours(4), false);
            Assert.False(d.Approved);
            Assert.Contains("Tageslimit", d.Reason);
            // neuer Börsentag (ab 17:00 CT) → wieder frei
            Assert.True(restarted.Check(Pulse24Family.S6DirectionalChange, 1, Ct(2024, 1, 10, 17, 30), false).Approved);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Gate_FailClosed_Rules()
    {
        var gate = new Pulse24RiskGate(Cal, Risk, Costs);
        Assert.False(gate.Check(Pulse24Family.S1MomentumExpansion, 1, Ct(2024, 1, 10, 10, 0), positionOpen: true).Approved);
        Assert.False(gate.Check(Pulse24Family.S1MomentumExpansion, 1, Ct(2024, 1, 10, 15, 50), false).Approved);   // < 15 min vor Schluss
        Assert.False(gate.Check(Pulse24Family.S1MomentumExpansion, 1, Ct(2024, 1, 13, 10, 0), false).Approved);    // Samstag
        var t = Ct(2024, 1, 10, 10, 0);
        gate.OnEntry(t); gate.OnExit(Pulse24Family.S1MomentumExpansion, 1, t, t.AddMinutes(2), -20);
        Assert.Contains("Pause", gate.Check(Pulse24Family.S2MomentumPullback, 1, t.AddMinutes(10), false).Reason);
        gate.OnEntry(t.AddMinutes(30)); gate.OnExit(Pulse24Family.S2MomentumPullback, 1, t.AddMinutes(30), t.AddMinutes(31), -45);
        Assert.Contains("Tagesverlustgrenze", gate.Check(Pulse24Family.S4LiquiditySweep, -1, t.AddHours(2), false).Reason);
    }

    [Fact]
    public void Stats_Holm_IsMonotoneAndUsesFixedM()
    {
        var adj = Pulse24Stats.Holm(new[] { 0.01, 0.04, 0.03 }, 5);
        Assert.Equal(0.05, adj[0], 6);
        Assert.Equal(0.12, adj[2], 6);
        Assert.Equal(0.12, adj[1], 6);
    }
}
