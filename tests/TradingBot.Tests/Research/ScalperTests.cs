using FluentAssertions;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>MNQ Orderflow Scalper (docs/SCALPER_RULES.md): Regeln S1–S6, Kombi-Priorität, kein Rückgriff auf spätere Kerzen, Management-Pläne.</summary>
public class ScalperTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 3, 8, 0, 0, TimeSpan.Zero);
    private const decimal Tick = 0.25m;

    private static Candle C(int i, decimal o, decimal h, decimal l, decimal c) =>
        new() { Symbol = "MNQ", OpenTime = T0.AddMinutes(i), CloseTime = T0.AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 100 };

    private static PlannedSessionWindow W(int minutes = 180) => new("London", "London", DateOnly.FromDateTime(T0.UtcDateTime), T0, T0.AddMinutes(minutes), T0.AddMinutes(minutes - 5));

    /// <summary>Footprint: Bid/Ask gleichmäßig auf Tief und Hoch verteilt (genügt für Delta/Volumen/VWAP).</summary>
    private static MinuteFootprint Fp(Candle c, decimal bid, decimal ask) =>
        new(ask, bid, new List<(decimal, decimal, decimal, int)> { (c.Low, bid / 2, ask / 2, 1), (c.High, bid - bid / 2, ask - ask / 2, 1) });

    private static List<ScalpSignal> Detect(string v, List<Candle> bars, List<MinuteFootprint?> fps, IReadOnlyDictionary<decimal, decimal>? prevNy = null)
    {
        var f = ScalpDetector.Features(bars, fps, Tick, 1m, prevNy, T0);
        int id = 1;
        return ScalpDetector.Detect(v, W(), bars, fps, f, Tick, ref id);
    }

    [Fact]
    public void S1_sweep_needs_pool_break_absorption_on_the_bid_and_a_delta_flip()
    {
        var bars = new List<Candle>(); var fps = new List<MinuteFootprint?>();
        for (int i = 0; i < 25; i++) { var c = C(i, 100.5m, 101m, 100m, 100.5m); bars.Add(c); fps.Add(Fp(c, 60, 40)); }  // Delta −20
        var s = C(25, 100.5m, 100.75m, 99.5m, 100.75m);
        bars.Add(s);
        // 50 Bid ganz unten (99,5) = 50/70 ≥ 30 %; Delta = 80 − 70 = +10 nach Vorkerze −20
        fps.Add(new MinuteFootprint(80, 70, new List<(decimal, decimal, decimal, int)> { (99.5m, 50, 0, 3), (100.5m, 20, 80, 5) }));
        var sig = Detect("sweep", bars, fps).Should().ContainSingle().Subject;
        sig.Long.Should().BeTrue();
        sig.Stop.Should().Be(99.25m, "Tief − 1 Tick");
        sig.DecidedAt.Should().Be(s.CloseTime);
        sig.Facts.Where(f => f.Kind == "Auslöser").Select(f => f.Name).Should().Equal("Sweep", "Absorption", "Delta-Umkehr");

        // ohne Delta-Umkehr (Vorkerze ebenfalls positiv) → kein Signal
        fps[24] = Fp(bars[24], 40, 60);
        Detect("sweep", bars, fps).Should().BeEmpty();
    }

    [Fact]
    public void S2_momentum_requires_volume_surge_positive_delta_and_a_direction_candle()
    {
        var bars = new List<Candle>(); var fps = new List<MinuteFootprint?>();
        for (int i = 0; i < 20; i++) { var c = C(i, 100m, 101m, 99m, 100m); bars.Add(c); fps.Add(Fp(c, 50, 50)); }
        var b = C(20, 100m, 102m, 99.75m, 101.75m);   // Schluss > 101, oberes 30 %
        bars.Add(b); fps.Add(Fp(b, 40, 120));          // Volumen 160 ≥ 1,5 × 100, Delta +80
        Detect("momentum", bars, fps).Should().ContainSingle().Which.Stop.Should().Be(99.5m);
        fps[20] = Fp(b, 40, 80);                       // Volumen 120 < 150
        Detect("momentum", bars, fps).Should().BeEmpty();
    }

    [Fact]
    public void S6_breakout_and_retest_of_the_last_closed_5m_range()
    {
        var bars = new List<Candle>
        {
            C(0, 100, 101, 98.5m, 100), C(1, 100, 100.5m, 99, 100), C(2, 100, 100.5m, 99, 100), C(3, 100, 100.5m, 99, 100), C(4, 100, 100.5m, 99, 100), // 5m: 98,5–101
            C(5, 100.5m, 101.75m, 100.5m, 101.5m),    // Ausbruch: Schluss 101,5 > 101
            C(6, 101.5m, 101.75m, 101.25m, 101.5m),
            C(7, 101.5m, 101.75m, 101m, 101.5m),       // Retest: Tief 101 ≤ 101 + 1 Tick, Schluss darüber, grün nein → Schluss > Eröffnung? nein (gleich)
            C(8, 101.25m, 102m, 101m, 101.75m),        // Retest + Schluss > Eröffnung → Signal
        };
        var fps = bars.Select(c => (MinuteFootprint?)Fp(c, 50, 50)).ToList();
        var sig = Detect("range5m", bars, fps).Should().ContainSingle().Subject;
        sig.Long.Should().BeTrue();
        sig.DecidedAt.Should().Be(bars[8].CloseTime);
        sig.Stop.Should().Be(100.75m, "Tief der Retestkerze − 1 Tick");
        sig.Levels.Single().KnownAt.Should().Be(T0.AddMinutes(5), "5m-Kerze 08:00–08:05 ist ab 08:05 bekannt");

        // Schluss unter dem Level zwischen Ausbruch und Retest → verworfen (Kerze 8 ist dann nur ein neuer Ausbruch, kein Retest)
        bars[6] = C(6, 101.5m, 101.5m, 100.5m, 100.75m);
        bars[7] = C(7, 100.75m, 101m, 100.5m, 100.75m);
        Detect("range5m", bars, fps).Should().BeEmpty();
    }

    [Fact]
    public void S5_lvn_breakout_uses_the_previous_ny_profile_and_delta_momentum()
    {
        // Vortagsprofil: Spitze bei 95 und 105, dünn bei 100 → LVN um 100
        var vol = new Dictionary<decimal, decimal>();
        for (decimal p = 94; p <= 106; p += 0.25m) vol[p] = Math.Abs(p - 100) <= 1 ? 5 : 200;
        var bars = new List<Candle>(); var fps = new List<MinuteFootprint?>();
        for (int i = 0; i < 12; i++) { var c = C(i, 99m, 99.5m, 98.5m, 99m); bars.Add(c); fps.Add(Fp(c, 50, 55)); }   // |Delta| 5
        var f0 = ScalpDetector.Features(bars, fps, Tick, 1m, vol, T0);
        f0.Lvn.Should().NotBeEmpty();
        var z = f0.Lvn.OrderBy(x => Math.Abs(x.Low - 100)).First();
        var b = C(12, 99m, z.High + 1.5m, 98.75m, z.High + 1.25m);
        bars.Add(b); fps.Add(Fp(b, 20, 60));   // Delta +40 ≥ 1,5 × 5
        var sig = Detect("lvn", bars, fps, vol).Should().ContainSingle().Subject;
        sig.Levels.Single().Kind.Should().Be("lvn");
        Detect("lvn", bars, fps, null).Should().BeEmpty("ohne Vortagsprofil keine LVN");
    }

    [Fact]
    public void Missing_footprint_disables_footprint_rules_from_that_minute_on()
    {
        var bars = new List<Candle>(); var fps = new List<MinuteFootprint?>();
        for (int i = 0; i < 30; i++) { var c = C(i, 100m, 101m, 99m, 100m); bars.Add(c); fps.Add(i == 10 ? null : Fp(c, 50, 50)); }
        var f = ScalpDetector.Features(bars, fps, Tick, 1m, null, T0);
        f.Delta[9].Should().NotBeNull();
        f.Delta[11].Should().BeNull();
        f.Vwap[29].Should().BeNull();
        f.HaEvaluable.Should().AllSatisfy(x => x.Should().BeFalse("weniger als 100 Kerzen"));
        f.Atr[29].Should().NotBeNull("ATR braucht nur OHLC");
    }

    [Fact]
    public void Signals_do_not_depend_on_later_bars()
    {
        // Pseudozufälliger Verlauf; jedes Signal muss auf den bis zu seiner Kerze abgeschnittenen Daten identisch entstehen.
        var rnd = new Random(7);
        var bars = new List<Candle>(); var fps = new List<MinuteFootprint?>();
        decimal px = 20000m;
        for (int i = 0; i < 170; i++)
        {
            decimal o = px, move = (rnd.Next(-8, 9)) * Tick, c = o + move;
            decimal h = Math.Max(o, c) + rnd.Next(0, 5) * Tick, l = Math.Min(o, c) - rnd.Next(0, 5) * Tick;
            var bar = C(i, o, h, l, c); bars.Add(bar);
            var lv = new List<(decimal, decimal, decimal, int)>();
            for (decimal p = l; p <= h; p += Tick) lv.Add((p, rnd.Next(1, 40), rnd.Next(1, 40), 1));
            if (rnd.Next(0, 12) == 0) lv[0] = (l, 400, lv[0].Item3, 1);
            if (rnd.Next(0, 12) == 0) lv[^1] = (h, lv[^1].Item2, 400, 1);
            fps.Add(new MinuteFootprint(lv.Sum(x => x.Item3), lv.Sum(x => x.Item2), lv));
            px = c;
        }
        var vol = new Dictionary<decimal, decimal>();
        for (decimal p = 19990; p <= 20010; p += Tick) vol[p] = Math.Abs(p - 20000) <= 1 ? 3 : 100;
        int total = 0;
        foreach (var (v, _) in ScalpDetector.Variants)
        {
            var full = Detect(v, bars, fps, vol);
            total += full.Count;
            foreach (var s in full)
            {
                int k = bars.FindIndex(b => b.CloseTime == s.DecidedAt);
                var cut = Detect(v, bars.Take(k + 1).ToList(), fps.Take(k + 1).ToList(), vol);
                cut.Should().Contain(x => x.DecidedAt == s.DecidedAt && x.Long == s.Long && x.Stop == s.Stop, $"{v} @ {k} darf keine späteren Kerzen brauchen");
                var same = cut.First(x => x.DecidedAt == s.DecidedAt && x.Long == s.Long);
                same.Facts.Select(f => f.Text).Should().Equal(s.Facts.Select(f => f.Text));
            }
        }
        total.Should().BeGreaterThan(0, "der Testverlauf soll Signale erzeugen");
    }

    [Fact]
    public void Combo_prefers_the_higher_priority_and_skips_conflicting_bars()
    {
        ScalpSignal S(int id, string v, bool l, int bar) => new(id, v, "London", "2026-03-03", l, T0.AddMinutes(bar), T0.AddMinutes(bar + 1), 1, 1,
            Array.Empty<ScalpFact>(), Array.Empty<ScalpLevel>());
        var res = ScalperService.Combine(new[] { S(1, "range5m", true, 10), S(2, "momentum", true, 10), S(3, "vwap", true, 20), S(4, "sweep", false, 20), S(5, "lvn", false, 30) });
        res.Select(x => x.Id).Should().Equal(2, 5);
    }

    // ------------------------------------------------------------------ Simulator
    private static ScalpSimSession Sess(List<Candle> bars, params ScalpSimEntry[] e) =>
        new(bars, T0.AddMinutes(175), bars.Select(_ => (decimal?)2m).ToList(), e);
    private static ScalpSimEntry E(int id, int bar, decimal stop, bool l = true) => new(id, l, stop, T0.AddMinutes(bar), 0, "2026-03-03");
    private static ScalpTradeSimulator Sim(decimal slip = 0) => new(Tick, 2m, 0.39m, slip);

    [Fact]
    public void Fixed_target_is_one_and_a_half_r_from_the_fill_and_stop_wins_on_ambiguous_bars()
    {
        var bars = new List<Candle> { C(0, 100, 100, 100, 100), C(1, 100, 101, 99.5m, 100.5m), C(2, 100.5m, 103.5m, 100.25m, 103) };
        var t = Sim().Simulate(Sess(bars), 1, E(1, 1, 98), ScalpExitPlan.Fixed, out _)!;
        t.Entry.Should().Be(100); t.RPoints.Should().Be(2); t.Target.Should().Be(103);
        t.ExitReason.Should().Be("TakeProfit"); t.Exit.Should().Be(103);
        t.Net.Should().Be(3 * 2 - 0.78m);

        var amb = new List<Candle> { C(0, 100, 100, 100, 100), C(1, 100, 103.5m, 97.5m, 100) };
        var a = Sim().Simulate(Sess(amb), 1, E(1, 1, 98), ScalpExitPlan.Fixed, out _)!;
        a.ExitReason.Should().Be("StopLoss"); a.Ambiguous.Should().BeTrue(); a.Exit.Should().Be(98);
    }

    [Fact]
    public void Risk_outside_one_to_twenty_five_points_is_skipped()
    {
        var bars = new List<Candle> { C(0, 100, 100, 100, 100), C(1, 100, 101, 99.5m, 100.5m) };
        Sim().Simulate(Sess(bars), 1, E(1, 1, 99.25m), ScalpExitPlan.Fixed, out var why).Should().BeNull();
        why.Should().Contain("< 1");
        Sim().Simulate(Sess(bars), 1, E(1, 1, 74.75m), ScalpExitPlan.Fixed, out why).Should().BeNull();
        why.Should().Contain("> 25");
    }

    [Fact]
    public void Break_even_moves_the_stop_after_a_close_above_one_r_and_never_retroactively()
    {
        var bars = new List<Candle>
        {
            C(0, 100, 100, 100, 100),
            C(1, 100, 102.25m, 100, 102.25m),     // Schluss +2,25 ≥ 1 R (2) – Tief 100 = Einstieg, aber BE gilt erst ab nächster Kerze
            C(2, 102.25m, 102.5m, 99.75m, 100.5m), // BE-Stop 100 berührt
        };
        var t = Sim().Simulate(Sess(bars), 1, E(1, 1, 98), ScalpExitPlan.BreakEven, out _)!;
        t.ExitReason.Should().Be("BreakEven");
        t.Exit.Should().Be(100);
        t.StopChanges.Should().ContainSingle().Which.EffectiveFrom.Should().Be(bars[2].OpenTime);
    }

    [Fact]
    public void Atr_trail_only_tightens_and_structure_trail_needs_a_confirmed_swing()
    {
        var bars = new List<Candle> { C(0, 100, 100, 100, 100) };
        decimal[] closes = { 101, 102.5m, 104, 103, 105, 104.5m, 106, 105, 104, 103, 101 };
        for (int i = 0; i < closes.Length; i++) { decimal o = i == 0 ? 100 : closes[i - 1]; bars.Add(C(i + 1, o, Math.Max(o, closes[i]) + 0.25m, Math.Min(o, closes[i]) - 0.25m, closes[i])); }
        var atr = Sim().Simulate(Sess(bars), 1, E(1, 1, 98), ScalpExitPlan.AtrTrail, out _)!;
        atr.Target.Should().BeNull();
        atr.StopChanges.Should().NotBeEmpty();
        atr.StopChanges.Zip(atr.StopChanges.Skip(1)).Should().AllSatisfy(p => p.Second.To.Should().BeGreaterThan(p.First.To));
        atr.ExitReason.Should().Be("TrailingStop");

        var st = Sim().Simulate(Sess(bars), 1, E(1, 1, 98), ScalpExitPlan.StructureTrail, out _)!;
        st.StopChanges.Should().AllSatisfy(c => c.Text.Should().Contain("höheres Tief"));
        st.StopChanges.Should().AllSatisfy(c => c.EffectiveFrom.Should().BeAfter(c.At.AddTicks(-1)));
    }

    [Fact]
    public void Time_exit_closes_at_the_tenth_bar_and_sequencing_drops_signals_during_an_open_position()
    {
        var bars = new List<Candle> { C(0, 100, 100, 100, 100) };
        for (int i = 1; i <= 15; i++) bars.Add(C(i, 100, 100.5m, 99.5m, 100));
        var t = Sim().Simulate(Sess(bars), 1, E(1, 1, 98), ScalpExitPlan.TimeExit, out _)!;
        t.ExitReason.Should().Be("TimeExit");
        t.ExitUtc.Should().Be(bars[10].CloseTime);

        var (tr, sk) = Sim().RunSequential(new[] { Sess(bars, E(1, 1, 98), E(2, 5, 98), E(3, 12, 98)) }, ScalpExitPlan.TimeExit);
        tr.Select(x => x.EntryId).Should().Equal(1, 3);
        sk.Should().ContainSingle(x => x.EntryId == 2 && x.Reason == "Position offen");
    }
}
