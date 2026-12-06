using System.Text.Json;
using FluentAssertions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Application.Strategies.Research.OrderflowV2;
using TradingBot.Application.Strategies.Research.SmartPoi;
using TradingBot.Backtesting.Ohlc;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Smart Orderflow V2 (docs/SMART_ORDERFLOW_V2_RULES.md): Regime und Signale ohne Rückwirkung, fehlende Daten ≠ nein,
/// Quellen/Prioritäten, Router, Ausstiege, Risikoregeln. Synthetische Werte – keine Marktdaten.</summary>
public class OrderflowV2Tests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 3, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = DateOnly.FromDateTime(T0.UtcDateTime);
    private const decimal Tick = 0.25m;
    private static string J(object o) => JsonSerializer.Serialize(o);

    private static Candle C(int i, decimal o, decimal h, decimal l, decimal c, DateTimeOffset? t0 = null) =>
        new() { Symbol = "MNQ", OpenTime = (t0 ?? T0).AddMinutes(i), CloseTime = (t0 ?? T0).AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 100 };

    private static (List<Candle>, List<MinuteFootprint?>) Walk(int n, int seed, decimal drift = 0m)
    {
        var rnd = new Random(seed);
        var bars = new List<Candle>(); var fps = new List<MinuteFootprint?>();
        decimal p = 100m;
        for (int i = 0; i < n; i++)
        {
            decimal o = p, c = o + rnd.Next(-6, 7) * Tick + drift;
            decimal h = Math.Max(o, c) + rnd.Next(0, 5) * Tick, l = Math.Min(o, c) - rnd.Next(0, 5) * Tick;
            var b = C(i, o, h, l, c); bars.Add(b);
            var lv = new List<(decimal, decimal, decimal, int)>();
            decimal ask = 0, bid = 0;
            for (decimal x = l; x <= h; x += Tick)
            {
                decimal bb = rnd.Next(1, 30) + (rnd.Next(0, 40) == 0 ? 300 : 0), aa = rnd.Next(1, 30) + (rnd.Next(0, 40) == 0 ? 300 : 0);
                lv.Add((x, bb, aa, 1)); bid += bb; ask += aa;
            }
            fps.Add(new MinuteFootprint(ask, bid, lv));
            p = c;
        }
        return (bars, fps);
    }

    private static Dictionary<decimal, decimal> Vol(decimal lo, decimal hi, decimal peak)
    {
        var d = new Dictionary<decimal, decimal>();
        for (decimal x = lo; x <= hi; x += Tick) d[x] = Math.Abs(x - peak) < 1 ? 200 : 40;
        return d;
    }

    private static SpProfileSource Src(string key, int back, decimal hi, decimal lo, Dictionary<decimal, decimal> v) => new(key, Day.AddDays(-back), T0.AddDays(-back).AddHours(-1), hi, lo, v);

    private static V2Context Ctx(List<Candle> bars, List<MinuteFootprint?> fps, IReadOnlyList<IReadOnlyList<FiveBar>>? prior = null)
    {
        var inp = new SpInput("London", Day, bars, fps, Tick, 1m, Src("London", 1, 104m, 96m, Vol(96m, 104m, 98m)), Src("NewYork", 1, 106m, 95m, Vol(95m, 106m, 102m)),
            Enumerable.Range(1, 5).Select(k => Src("London", k, 105m, 95m, Vol(95m, 105m, 100m + k % 3))).ToList());
        int id = 0;
        var r = SmartPoiEngine.Run(inp, ref id);
        var rg = MarketRegimeEngine.Run(bars, r.F.Volume, r.F.Vwap, r.F.DevPoc, 1m, T0, prior ?? Array.Empty<IReadOnlyList<FiveBar>>());
        return new V2Context(inp, r, rg);
    }

    [Theory]
    [InlineData(7, 150)]
    [InlineData(11, 170)]
    [InlineData(23, 133)]
    public void Prefix_run_equals_full_run_regime_zones_and_signals_have_no_look_ahead(int seed, int cut)
    {
        var (bars, fps) = Walk(240, seed);
        var full = Ctx(bars, fps);
        var part = Ctx(bars.Take(cut).ToList(), fps.Take(cut).ToList());
        J(part.Regimes).Should().Be(J(full.Regimes.Take(cut).ToArray()), "Regime nur aus geschlossenen 5m-Kerzen");
        int a = 1, b = 1;
        var sf = OrderflowV2Engine.Run(full, ref a);
        var sp = OrderflowV2Engine.Run(part, ref b);
        sf.Should().NotBeEmpty("der Zufallspfad soll Signale erzeugen");
        var pa = sp.Select(x => J(x with { Id = 0 })).ToList(); var fa = sf.Where(x => x.Bar < cut).Select(x => J(x with { Id = 0 })).ToList();
        for (int q = 0; q < Math.Min(pa.Count, fa.Count); q++) pa[q].Should().Be(fa[q], $"Signal {q}");
        pa.Count.Should().Be(fa.Count);
        for (int i = 1; i < cut; i += 17) J(part.ZonesAt(i).Select(z => new { z.Z.Id, z.Low, z.High, z.Touches, z.Breaks })).Should()
            .Be(J(full.ZonesAt(i).Select(z => new { z.Z.Id, z.Low, z.High, z.Touches, z.Breaks })), $"Zonen an Kerze {i} nur aus Wissen davor");
        sf.Should().OnlyContain(s => s.Long ? s.Stop < bars[s.Bar].Close : s.Stop > bars[s.Bar].Close);
        sf.Should().OnlyContain(s => s.DecidedAt == bars[s.Bar].CloseTime, "Entscheidung am Schluss der Signalkerze");
    }

    [Fact]
    public void Missing_data_is_not_a_no_and_s2_needs_evaluable_absorption()
    {
        var (bars, fps) = Walk(200, 5);
        for (int i = 60; i < 70; i++) fps[i] = null;
        var ctx = Ctx(bars, fps);
        var ev = ctx.Evidence(50, true, 99m, 100m, new[] { "prev-ny-poc" });
        ev.Single(x => x.Key == "ha").Status.Should().Be("n. a.", "Heavy Absorption braucht 100 Kerzen mit Footprint");
        ev.Single(x => x.Key == "delta-flip").Status.Should().NotBe("n. a.");
        ctx.Evidence(10, true, 99m, 100m, Array.Empty<string>()).Single(x => x.Key == "vol-spike").Status.Should().Be("n. a.", "Mittel20 braucht 20 Kerzen");
        int id = 1;
        var na = new Dictionary<string, int>();
        var sig = OrderflowV2Engine.Run(ctx, ref id, null, na);
        sig.Where(s => s.Strategy == "S2" && s.Variant is "voll" or "ha").Should().OnlyContain(s => s.Bar >= 100 && ctx.Result.F.HaEvaluable[s.Bar] || ctx.Result.F.HaEvaluable[s.Bar - 1]);
        sig.Where(s => s.Bar >= 60 && s.Bar < 74).Should().OnlyContain(s => s.DataGap, "Lücke im Footprint der letzten 5 Kerzen → Datenlücke markiert");
    }

    [Fact]
    public void Sources_count_one_measurement_once_and_priorities_follow_the_plan()
    {
        OrderflowV2Engine.SourceOf("prev-ny-poc").Should().Be(OrderflowV2Engine.SourceOf("prev-ny-vah")).And.Be(OrderflowV2Engine.SourceOf("ny-poc"));
        OrderflowV2Engine.SourceOf("vwap+1").Should().Be(OrderflowV2Engine.SourceOf("vwap"));
        OrderflowV2Engine.SourceOf("dev-poc").Should().Be(OrderflowV2Engine.SourceOf("hvn"));
        OrderflowV2Engine.SourceOf("prev-london-poc").Should().NotBe(OrderflowV2Engine.SourceOf("prev-ny-poc"));
        OrderflowV2Engine.PriorityOf("prev-ny-poc").Should().Be(1);
        OrderflowV2Engine.PriorityOf("dev-val").Should().Be(1);
        OrderflowV2Engine.PriorityOf("hvn").Should().Be(2);
        OrderflowV2Engine.PriorityOf("or-high").Should().Be(2);
        OrderflowV2Engine.PriorityOf("swing-low").Should().Be(3);
        OrderflowV2Engine.PriorityOf("ha-sell").Should().Be(3);
    }

    // ------------------------------------------------------------------ Regime
    private static List<Candle> Trend(int n, decimal step, DateTimeOffset t0, decimal start = 100m, decimal wiggle = 0.5m)
    {
        var l = new List<Candle>();
        decimal p = start;
        for (int i = 0; i < n; i++) { decimal o = p, c = p + step; l.Add(C(i, o, Math.Max(o, c) + wiggle, Math.Min(o, c) - wiggle, c, t0)); p = c; }
        return l;
    }

    private static decimal?[] Vwap(List<Candle> b)
    {
        var res = new decimal?[b.Count]; decimal pv = 0, v = 0;
        for (int i = 0; i < b.Count; i++) { pv += (b[i].High + b[i].Low + b[i].Close) / 3m * 100; v += 100; res[i] = pv / v; }
        return res;
    }

    [Fact]
    public void Clean_uptrend_is_bullish_flat_market_is_sideways_and_too_few_bars_unclear()
    {
        var up = Trend(60, 0.5m, T0);
        var vol = up.Select(_ => (decimal?)100m).ToList();
        var poc = up.Select(b => (decimal?)Math.Floor(b.Close)).ToArray();
        var rg = MarketRegimeEngine.Run(up, vol, Vwap(up), poc, 1m, T0, Array.Empty<IReadOnlyList<FiveBar>>());
        rg[18].Regime.Should().Be(MarketRegimeEngine.Unclear, "vor 4 geschlossenen 5m-Kerzen kein Regime");
        rg[^1].Regime.Should().Be(MarketRegimeEngine.Bull);
        rg[^1].RelVol.Should().BeNull("ohne 5 Vorsessions nicht verfügbar – zählt nicht als Ausbruch");

        var flat = Enumerable.Range(0, 60).Select(i => C(i, 100m, 101m, 99m, i % 2 == 0 ? 100.25m : 99.75m)).ToList();
        var rf = MarketRegimeEngine.Run(flat, vol, Vwap(flat), flat.Select(_ => (decimal?)100m).ToArray(), 1m, T0, Array.Empty<IReadOnlyList<FiveBar>>());
        rf[^1].Regime.Should().Be(MarketRegimeEngine.Range);

        var down = Trend(60, -0.5m, T0);
        MarketRegimeEngine.Run(down, vol, Vwap(down), down.Select(b => (decimal?)Math.Floor(b.Close)).ToArray(), 1m, T0, Array.Empty<IReadOnlyList<FiveBar>>())[^1]
            .Regime.Should().Be(MarketRegimeEngine.Bear);
    }

    [Fact]
    public void Volatility_breakout_needs_range_and_volume_versus_prior_sessions_of_the_same_slots()
    {
        var calmVol = Enumerable.Range(0, 60).Select(_ => (decimal?)100m).ToList();
        var prior = Enumerable.Range(1, 6).Select(k =>
        {
            var t0 = T0.AddDays(-k);
            var b = Trend(60, 0.05m, t0, 100m, 0.25m);
            return (IReadOnlyList<FiveBar>)MarketRegimeEngine.FiveBars(b, calmVol, t0);
        }).ToList();
        var wild = Trend(60, 1.5m, T0, 100m, 2m);
        var loud = wild.Select(_ => (decimal?)400m).ToList();
        var rg = MarketRegimeEngine.Run(wild, loud, Vwap(wild), wild.Select(b => (decimal?)Math.Floor(b.Close)).ToArray(), 1m, T0, prior);
        rg[^1].Regime.Should().Be(MarketRegimeEngine.Vol);
        rg[^1].RelVolume.Should().Be(4m);
        var quiet = MarketRegimeEngine.Run(wild, calmVol, Vwap(wild), wild.Select(b => (decimal?)Math.Floor(b.Close)).ToArray(), 1m, T0, prior);
        quiet[^1].Regime.Should().NotBe(MarketRegimeEngine.Vol, "ohne relatives Volumen kein Volatilitätsausbruch");
    }

    [Fact]
    public void Five_minute_bars_need_five_consecutive_minutes()
    {
        var b = Trend(15, 0.25m, T0);
        b.RemoveAt(7);
        var f = MarketRegimeEngine.FiveBars(b, b.Select(_ => (decimal?)1m).ToList(), T0);
        f.Select(x => x.Slot).Should().Equal(0, 2);
        f[0].Close.Should().Be(T0.AddMinutes(5));
        f[1].Volume.Should().Be(5m);
    }

    // ------------------------------------------------------------------ Router
    private static OfV2Row Row(int id, string strat, string variant, string regime, bool lg = true, string at = "2026-03-03T09:00:00Z") =>
        new(id, strat, variant, "London", "2026-03-03", lg, 10, at, 100m, lg ? 98m : 102m, null, regime,
            new V2Zone("Z", false, 99m, 100m, 1, new[] { "prev-ny-poc" }, new[] { "vor-ny" }, 1, null, null, 0, 0, null, 0, null, null, null), "-----------", false,
            Array.Empty<decimal?>(), Array.Empty<int?>(), null, null);

    [Fact]
    public void Router_follows_the_regime_hypothesis_with_fixed_priority_and_no_entry_when_unclear()
    {
        OrderflowV2Service.RegimeAllows("S3", MarketRegimeEngine.Bull, true).Should().BeTrue();
        OrderflowV2Service.RegimeAllows("S3", MarketRegimeEngine.Bull, false).Should().BeFalse("nur in Trendrichtung");
        OrderflowV2Service.RegimeAllows("S4", MarketRegimeEngine.Vol, false).Should().BeTrue();
        OrderflowV2Service.RegimeAllows("S2", MarketRegimeEngine.Range, true).Should().BeTrue();
        foreach (var s in new[] { "S1", "S2", "S3", "S4" }) OrderflowV2Service.RegimeAllows(s, MarketRegimeEngine.Unclear, true).Should().BeFalse();
        OrderflowV2Service.InConfig("router", Row(1, "S1", "ny-poc", MarketRegimeEngine.Range)).Should().BeTrue();
        OrderflowV2Service.InConfig("router", Row(2, "S1", "ny-vah", MarketRegimeEngine.Range)).Should().BeFalse("Router nutzt nur V1 aus S1");
        OrderflowV2Service.InConfig("router", Row(3, "S3", "any", MarketRegimeEngine.Unclear)).Should().BeFalse();
        var picked = OrderflowV2Service.Prioritize(new[] { Row(5, "S3", "any", MarketRegimeEngine.Bull), Row(6, "S4", "voll", MarketRegimeEngine.Bull), Row(7, "S1", "ny-poc", MarketRegimeEngine.Range) });
        picked.Should().ContainSingle().Which.Strategy.Should().Be("S1", "Priorität S1 > S2 > S4 > S3, je Einstieg nur eine Strategie");
        OrderflowV2Service.Configs.Should().HaveCount(22, "Versuchsplan: 22 Primärkonfigurationen (≤ 40)");
    }

    // ------------------------------------------------------------------ Ausstiege
    private static List<Candle> Path0(params (decimal O, decimal H, decimal L, decimal C)[] px) => px.Select((p, i) => C(i, p.O, p.H, p.L, p.C)).ToList();
    private static V2SimEntry E(bool lg, decimal stop, decimal? opp = null, bool bounds = true, int i = 0, decimal refPx = 100m, decimal? atr = null, bool gap = false, int id = 1, string day = "d1") =>
        new(id, lg, stop, opp, T0.AddMinutes(i), refPx, day, bounds, "S2", atr, gap);

    [Fact]
    public void V1_exit_equals_the_original_fixed_2r_simulator()
    {
        var (bars, _) = Walk(200, 3);
        var mine = new OrderflowV2Simulator(Tick, 2m, 0.62m, 1); var orig = new PoiTradeSimulator(Tick, 2m, 0.62m, 1, 2m);
        for (int k = 5; k < 190; k += 7)
        {
            bool lg = k % 2 == 0;
            decimal stop = lg ? bars[k - 1].Low - 1m : bars[k - 1].High + 1m;
            var a = mine.Simulate(bars, k, T0.AddMinutes(195), new V2SimEntry(k, lg, stop, null, bars[k].OpenTime, bars[k - 1].Close, "d", false, "S1"), V2Exit.V1, 1, out _);
            var b = orig.RunOne(bars, T0.AddMinutes(195), new PoiSimEntry(k, lg, stop, bars[k].OpenTime, bars[k - 1].Close, "d"), PoiExitPlan.Fixed2R, out _);
            (a?.Net, a?.ExitUtc, a?.ExitReason).Should().Be((b?.Net, b?.ExitUtc, b?.ExitReason), $"Einstieg {k}");
        }
    }

    [Fact]
    public void Time_exit_opposite_zone_bounds_and_trailing_behave_as_documented()
    {
        var bars = Path0((100, 100.5m, 99.5m, 100.25m), (100.25m, 101, 100, 100.75m), (100.75m, 102.5m, 101.5m, 102.25m), (102.25m, 102.5m, 101.25m, 101.5m),
            (101.5m, 101.75m, 101, 101.5m), (101.5m, 102.5m, 101.25m, 102.25m), (102.25m, 103, 102, 102.75m), (102.75m, 103.5m, 102.5m, 103.25m),
            (103.25m, 103.5m, 102.75m, 103), (103, 103.25m, 101.5m, 101.75m));
        var sim = new OrderflowV2Simulator(Tick, 2m, 0m, 0);
        var t5 = sim.Simulate(bars, 0, T0.AddHours(1), E(true, 98m), V2Exit.T5, 1, out _)!;
        t5.ExitReason.Should().Be("TimeExit"); t5.Bars.Should().Be(5); t5.Exit.Should().Be(101.5m);
        sim.Simulate(bars, 0, T0.AddHours(1), E(true, 98m, opp: 101m), V2Exit.Opp, 1, out var why).Should().BeNull();
        why.Should().Be("Gegenzone < 1R");
        sim.Simulate(bars, 0, T0.AddHours(1), E(true, 98m), V2Exit.Opp, 1, out _)!.Target.Should().Be(104m, "keine Gegenzone bekannt → Ziel 2R");
        sim.Simulate(bars, 0, T0.AddHours(1), E(true, 99.5m), V2Exit.V1, 1, out var w2).Should().BeNull(); w2.Should().Be("R < 1 Punkt");
        sim.Simulate(bars, 0, T0.AddHours(1), E(true, 99.5m, bounds: false), V2Exit.V1, 1, out _).Should().NotBeNull("S1/V1 ohne R-Grenzen");
        var tr = sim.Simulate(bars, 0, T0.AddHours(1), E(true, 98m), V2Exit.Trail, 1, out _)!;
        tr.StopChanges.Should().NotBeEmpty();
        tr.StopChanges.Select(x => x.To).Should().BeInAscendingOrder("Stop wird nur enger");
        tr.StopChanges.Should().OnlyContain(x => x.EffectiveFrom >= x.At && bars.Any(b => b.OpenTime == x.EffectiveFrom), "gültig erst ab der nächsten Kerze");
        var free = sim.Simulate(bars, 0, T0.AddHours(1), E(true, 98m), V2Exit.Free, 1, out _)!;
        free.MinutesToR[0].Should().Be(2, "0,5R = 101 erstmals in der 2. Kerze");
        free.MinutesToR[1].Should().Be(3, "1R = 102 erstmals in der 3. Kerze");
        tr.StopChanges.Single().To.Should().Be(100.75m, "höheres Tief 101 (5. Kerze), bestätigt nach 2 Kerzen, − 1 Tick");
    }

    // ------------------------------------------------------------------ Risiko
    private static List<V2SimSession> Losers(int n)
    {
        // jede Session: Einstieg Long bei 100, Stop 98, Kerze fällt auf 97 → Verlust
        return Enumerable.Range(0, n).Select(k =>
        {
            var t0 = T0.AddMinutes(10 * k);
            var bars = new List<Candle> { C(0, 100, 100, 99.5m, 99.75m, t0), C(1, 99.75m, 99.75m, 97, 97.25m, t0), C(2, 97.25m, 97.5m, 97, 97.25m, t0) };
            return new V2SimSession(bars, t0.AddMinutes(3), new[] { new V2SimEntry(k + 1, true, 98m, null, t0, 100m, "d1", true, "S2", 1.5m, k == 4) });
        }).ToList();
    }

    [Fact]
    public void Risk_limits_stop_trading_and_size_never_grows_after_losses()
    {
        var sim = new OrderflowV2Simulator(Tick, 2m, 0.5m, 0);
        sim.RunSequential(Losers(6), _ => V2Exit.V1).Trades.Should().HaveCount(6, "Basis: 1 MNQ ohne Grenzen");
        var (t1, s1) = sim.RunSequential(Losers(6), _ => V2Exit.V1, new V2RiskModel(DailyLossLimit: 8m));
        t1.Should().HaveCount(2); s1.Should().Contain(x => x.Reason == "Tagesverlustlimit erreicht");
        sim.RunSequential(Losers(6), _ => V2Exit.V1, new V2RiskModel(PauseAfterLosses: 3)).Trades.Should().HaveCount(3);
        sim.RunSequential(Losers(6), _ => V2Exit.V1, new V2RiskModel(DrawdownLimit: 15m)).Trades.Should().HaveCount(3);
        sim.RunSequential(Losers(6), _ => V2Exit.V1, new V2RiskModel(MaxTradesPerDay: 2)).Trades.Should().HaveCount(2);
        var gap = sim.RunSequential(Losers(6), _ => V2Exit.V1, new V2RiskModel(LockOnGap: true));
        gap.Trades.Should().HaveCount(5); gap.Skips.Should().ContainSingle(x => x.Reason.Contains("Datenlücke"));
        var sized = sim.RunSequential(Losers(6), _ => V2Exit.V1, new V2RiskModel(RiskPerTrade: 30m, MaxContracts: 5, ReduceAtDrawdown: 20m)).Trades;
        sized.Select(t => t.Qty).Should().BeInDescendingOrder("keine Vergrößerung nach Verlusten – im Drawdown kleiner");
        sized[0].Qty.Should().Be(5);
        sim.RunSequential(Losers(1), _ => V2Exit.V1, new V2RiskModel(RiskPerTrade: 3m)).Skips.Should().ContainSingle(x => x.Reason.Contains("Risikobudget"));
        var atr = sim.RunSequential(Losers(1), _ => V2Exit.V1, new V2RiskModel(AtrStop: true, AtrMult: 1m)).Trades.Single();
        atr.InitialStop.Should().Be(98.5m, "ATR-Stop: Signalkurs 100 − 1 × ATR 1,5");
    }
}
