using System.Text.Json;
using FluentAssertions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Application.Strategies.Research.SmartPoi;
using TradingBot.Backtesting.Ohlc;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Smart POI Orderflow Scalper (docs/SMART_POI_RULES.md): Zonen ohne Rückwirkung, Merge, Status, fehlende Daten ≠ nein, Ausstiege, Score-Test.
/// Synthetische Werte – keine Marktdaten.</summary>
public class SmartPoiTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 3, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = DateOnly.FromDateTime(T0.UtcDateTime);
    private const decimal Tick = 0.25m;

    private static Candle C(int i, decimal o, decimal h, decimal l, decimal c) =>
        new() { Symbol = "MNQ", OpenTime = T0.AddMinutes(i), CloseTime = T0.AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 100 };

    private static MinuteFootprint Fp(Candle c, decimal bid, decimal ask) =>
        new(ask, bid, new List<(decimal, decimal, decimal, int)> { (c.Low, bid / 2, ask / 2, 1), (c.High, bid - bid / 2, ask - ask / 2, 1) });

    private static SpProfileSource Src(string key, int daysBack, decimal hi, decimal lo, Dictionary<decimal, decimal> vol) =>
        new(key, Day.AddDays(-daysBack), T0.AddDays(-daysBack).AddHours(-1), hi, lo, vol);

    private static SpSessionResult Run(List<Candle> bars, List<MinuteFootprint?> fps, SpProfileSource? pl = null, SpProfileSource? pn = null, List<SpProfileSource>? comp = null)
    {
        int id = 1;
        return SmartPoiEngine.Run(new SpInput("London", Day, bars, fps, Tick, 1m, pl, pn, comp ?? new()), ref id);
    }

    [Fact]
    public void Nearby_prior_levels_merge_into_one_zone_distant_ones_stay_separate()
    {
        var bars = Enumerable.Range(0, 5).Select(i => C(i, 110, 110.5m, 109.5m, 110)).ToList();
        var fps = bars.Select(b => (MinuteFootprint?)Fp(b, 50, 50)).ToList();
        var r = Run(bars, fps, Src("London", 1, 100m, 90m, new() { [90m] = 10, [95m] = 100, [100m] = 10 }),
            Src("NewYork", 1, 100.25m, 80m, new() { [80m] = 10, [85m] = 100, [100.25m] = 10 }));
        var z = r.Zones.Single(x => x.Members.Any(m => m.Type == "prev-london-high"));
        z.Members.Select(m => m.Type).Should().Contain("prev-ny-high", "Linien 99,75–100,25 und 100–100,5 liegen innerhalb der Merge-Toleranz");
        z.Low.Should().Be(99.75m); z.High.Should().Be(100.5m);
        z.CreatedBar.Should().Be(-1, "Vorsession-Level sind ab Sessionbeginn bekannt");
        r.Zones.Single(x => x.Members.Any(m => m.Type == "prev-ny-low")).Members.Should().NotContain(m => m.Type == "prev-london-high");
        r.Unavailable.Should().Contain(x => x.StartsWith("Composite"), "ohne 5 Vorsessions desselben Fensters kein Composite");
    }

    [Fact]
    public void Zone_status_runs_touch_reaction_break_retest_invalidation_as_events_with_bar_index()
    {
        var px = new (decimal O, decimal H, decimal L, decimal C)[]
        {
            (103.5m, 104m, 103m, 103.5m), (103m, 103.5m, 102.5m, 103m), (102m, 102.5m, 101.5m, 102m), (101m, 101.5m, 100.5m, 101m),
            (100.5m, 101m, 100m, 100.5m), (101m, 102.25m, 100.75m, 102m), (102m, 102.5m, 101.5m, 102m), (101.5m, 101.75m, 99.25m, 99.5m),
            (99m, 99.5m, 98.5m, 99m), (99m, 100m, 98.75m, 99.75m), (100m, 101m, 99.75m, 100.75m),
        };
        var bars = px.Select((p, i) => C(i, p.O, p.H, p.L, p.C)).ToList();
        var fps = bars.Select(b => (MinuteFootprint?)Fp(b, 50, 50)).ToList();
        var r = Run(bars, fps, Src("London", 1, 100m, 50m, new() { [50m] = 100 }));
        var z = r.Zones.Single(x => x.Members.Any(m => m.Type == "prev-london-high"));
        z.Events.Should().Contain(e => e.Bar == 3 && e.Status == SpStatus.Approach);
        z.Events.Should().Contain(e => e.Bar == 4 && e.Kind == "Berührung" && e.Touch == 1 && e.Text.Contains("von oben"));
        var re = z.Events.Single(e => e.Kind == "Reaktion");
        re.Bar.Should().Be(5); re.Strength.Should().BeGreaterThan(1m);
        z.Events.Should().Contain(e => e.Bar == 7 && e.Kind == "Durchbruch");
        z.Events.Should().Contain(e => e.Bar == 9 && e.Status == SpStatus.Retest);
        z.InvalidReason.Should().Be("zweiter Durchbruch"); z.InvalidBar.Should().Be(10);
        z.Events.Select(e => e.Bar).Should().BeInAscendingOrder("Zustand nur über Ereignisse in Zeitfolge");
        r.Touches.Should().Contain(t => t.ZoneId == z.Id && t.Bar == 4 && t.Reaction && t.Side == 1);
    }

    private static (List<Candle>, List<MinuteFootprint?>) Walk(int n, int seed)
    {
        var rnd = new Random(seed);
        var bars = new List<Candle>(); var fps = new List<MinuteFootprint?>();
        decimal p = 100m;
        for (int i = 0; i < n; i++)
        {
            decimal o = p, c = o + (rnd.Next(-6, 7) * Tick);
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
        for (decimal x = lo; x <= hi; x += Tick) d[x] = Math.Abs(x - peak) < 1 ? 200 : Math.Abs(x - (lo + hi) / 2) < 0.6m ? 2 : 40;
        return d;
    }

    [Fact]
    public void Prefix_run_equals_full_run_up_to_the_cut_no_look_ahead_and_missing_history_is_not_a_no()
    {
        var (bars, fps) = Walk(160, 7);
        var pl = Src("London", 1, 104m, 96m, Vol(96m, 104m, 98m));
        var pn = Src("NewYork", 1, 106m, 95m, Vol(95m, 106m, 102m));
        var comp = Enumerable.Range(1, 5).Select(k => Src("London", k, 105m, 95m, Vol(95m, 105m, 100m + k % 3))).ToList();
        var full = Run(bars, fps, pl, pn, comp);
        const int cut = 120;
        var part = Run(bars.Take(cut).ToList(), fps.Take(cut).ToList(), pl, pn, comp);
        full.Candidates.Should().NotBeEmpty("der Zufallspfad soll Signale erzeugen");
        string J(object o) => JsonSerializer.Serialize(o);
        J(part.Candidates).Should().Be(J(full.Candidates.Where(c => c.Bar < cut).ToList()));
        foreach (var z in part.Zones)
        {
            var f = full.Zones.Single(x => x.Id == z.Id);
            J(z.Events).Should().Be(J(f.Events.Where(e => e.Bar < cut).ToList()), $"Zone {z.Id} darf sich nicht rückwirkend ändern");
            J(z.Members).Should().Be(J(f.Members.Where(m => m.KnownBar < cut).ToList()));
        }
        full.Candidates.Where(c => c.Bar < 99).Should().OnlyContain(c => c.Conf[0] == null, "HA braucht 100 Kerzen – vorher nicht auswertbar, nicht „nein“");
        full.Candidates.Where(c => c.Bar < 20).Should().OnlyContain(c => c.Conf[4] == null && c.Conf[7] == null);
        full.Candidates.Should().OnlyContain(c => c.Long ? c.Stop < bars[c.Bar].Close : c.Stop > bars[c.Bar].Close);
        full.Candidates.GroupBy(c => (c.Strategy, c.Bar)).Should().OnlyContain(g => g.Count() == 1, "höchstens ein Signal je Strategie und Kerze");
    }

    [Fact]
    public void Profile_helpers_find_shelves_and_composite_nodes()
    {
        var rows = new List<(decimal, decimal)> { (90, 10), (91, 10), (92, 10), (93, 100), (94, 100), (95, 100), (96, 100) };
        SmartPoiEngine.Shelves(rows).Should().Equal(93m);
        SmartPoiEngine.Nodes(new List<(decimal, decimal)> { (1, 10), (2, 80), (3, 100), (4, 20), (5, 75), (6, 10) }).Should().Equal((2m, 3m));
        SmartPoiEngine.TradingDaysBetween(new DateOnly(2026, 3, 6), new DateOnly(2026, 3, 9)).Should().Be(1, "Freitag → Montag = 1 Handelstag");
    }

    // ------------------------------------------------------------------ Ausführung
    private static SpSimSession Sess(params Candle[] bars) => new(bars, T0.AddMinutes(175), Array.Empty<SpSimEntry>());
    private static SpSimEntry Long(decimal stop, decimal? tc = null) => new(1, true, stop, tc, T0.AddMinutes(1), "2026-03-03");

    [Fact]
    public void Exit_A_hits_target_at_1_5_R_and_times_out_after_3_minutes()
    {
        var sim = new SmartPoiSimulator(Tick, 2m, 0m, 1m);
        var t = sim.Simulate(Sess(C(0, 100, 100, 100, 100), C(1, 100, 103.5m, 99, 103)), 1, Long(98.25m), SpExit.A, out _)!;
        t.Entry.Should().Be(100.25m); t.RPoints.Should().Be(2m); t.Target.Should().Be(103.25m); t.ExitReason.Should().Be("TakeProfit"); t.Exit.Should().Be(103.25m);
        var bars = new[] { C(0, 100, 100, 100, 100), C(1, 100, 101, 99.5m, 100.5m), C(2, 100.5m, 101, 99.5m, 100.75m), C(3, 100.75m, 101, 99.5m, 100.5m), C(4, 100.5m, 110, 100, 110) };
        var tx = sim.Simulate(Sess(bars), 1, Long(98.25m), SpExit.A, out _)!;
        tx.ExitReason.Should().Be("TimeExit"); tx.Bars.Should().Be(3); tx.Exit.Should().Be(100.25m, "Schluss der 3. Kerze − 1 Tick Slippage");
    }

    [Fact]
    public void Ambiguous_bar_counts_the_stop_and_risk_filters_skip()
    {
        var sim = new SmartPoiSimulator(Tick, 2m, 0.39m, 1m);
        var t = sim.Simulate(Sess(C(0, 100, 100, 100, 100), C(1, 100, 104, 98, 101)), 1, Long(98.25m), SpExit.A, out _)!;
        t.ExitReason.Should().Be("StopLoss"); t.Ambiguous.Should().BeTrue(); t.Net.Should().BeLessThan(0);
        sim.Simulate(Sess(C(0, 100, 100, 100, 100), C(1, 100, 101, 99.5m, 100)), 1, Long(99.75m), SpExit.A, out var why).Should().BeNull();
        why.Should().Be("R < 1 Punkt");
        sim.Simulate(Sess(C(0, 100, 100, 100, 100), C(1, 100, 101, 99.5m, 100)), 1, Long(98.25m, 101.5m), SpExit.C, out why).Should().BeNull();
        why.Should().Be("Ziel C: Gegenzone < 1 R");
        sim.Simulate(Sess(C(0, 100, 100, 100, 100), C(1, 100, 101, 99.5m, 100)), 1, Long(98.25m), SpExit.C, out why).Should().BeNull();
        why.Should().Be("Ziel C: keine Gegenzone bekannt");
        sim.Simulate(Sess(C(0, 100, 100, 100, 100), C(1, 100, 101, 99.5m, 100)), 1, Long(98.25m, 104m), SpExit.C, out _)!.Target.Should().Be(104m);
    }

    [Fact]
    public void Exit_D_trails_last_bar_low_from_plus_1R_only_from_the_next_bar()
    {
        var sim = new SmartPoiSimulator(Tick, 2m, 0m, 1m);
        var bars = new[] { C(0, 100, 100, 100, 100), C(1, 100, 102.75m, 99.5m, 102.5m), C(2, 102.5m, 103, 99.25m, 99.5m) };
        var t = sim.Simulate(Sess(bars), 1, Long(98.25m), SpExit.D, out _)!;
        t.StopChanges.Should().ContainSingle().Which.To.Should().Be(99.25m, "Tief 99,5 − 1 Tick, erst nach Schluss ≥ +1 R");
        t.StopChanges[0].EffectiveFrom.Should().Be(bars[2].OpenTime);
        t.ExitReason.Should().Be("TrailingStop"); t.Exit.Should().Be(99m, "Stop 99,25 − 1 Tick Slippage");
    }

    // ------------------------------------------------------------------ Varianten + Score-Test
    [Fact]
    public void Variant_filters_use_only_their_own_condition()
    {
        var conf = new bool?[] { null, true, false, null, null, null, null, null, null };
        SmartPoiService.Passes("basis", null, conf, 0).Should().BeTrue();
        SmartPoiService.Passes("voll", null, conf, 5).Should().BeFalse("nicht auswertbar ist kein Ja");
        SmartPoiService.Passes("c1", true, conf, 0).Should().BeFalse();
        SmartPoiService.Passes("c2", false, conf, 0).Should().BeTrue();
        SmartPoiService.Passes("komplett", true, conf, 2).Should().BeFalse();
        SmartPoiService.Passes("komplett", true, conf, 3).Should().BeTrue();
    }

    [Fact]
    public void Score_is_only_accepted_if_all_three_preregistered_criteria_hold()
    {
        var good = new List<(int, decimal, string)>();
        for (int s = -1; s <= 5; s++)
            for (int k = 0; k < 20; k++) { good.Add((s, s * 10 - 15 + k % 5, "London")); good.Add((s, s * 10 - 15 + k % 3, "NewYork")); }
        SmartPoiService.ScoreTest(good).Accepted.Should().BeTrue();
        var bad = good.Select(x => (x.Item1, x.Item3 == "NewYork" ? -x.Item2 : x.Item2, x.Item3)).ToList();
        var r = SmartPoiService.ScoreTest(bad);
        r.Accepted.Should().BeFalse(); r.Criterion3.Should().BeFalse(); r.Verdict.Should().StartWith("Score als Einstiegsfilter verworfen");
    }
}
