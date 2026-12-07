using FluentAssertions;
using TradingBot.Backtesting.PropFirm;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>LucidFlex Intelligent Trader (docs/LUCIDFLEX_INTELLIGENT_TRADER.md): Parität mit LucidFlexSimulator, offene Verluste (sicher/höchstens),
/// Sicherheitsklassen, Evaluation Mode (keine Trades nach Bestehen), Consistency C1–C4 sperren nur Einstiege, Risikomodelle R1–R4 ohne Erhöhung,
/// Auszahlungspolitik P0–P3. Synthetische Werte.</summary>
public class LucidTraderTests
{
    private static readonly PropFirmProfile P = new("t", "LucidFlex 50K", "test", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 3, 40, 0.90m, 5, 150m, 500m, 0.50m, 2000m, 5,
        new[] { new PropScalingTier(-1_000_000m, 20), new PropScalingTier(1000m, 30), new PropScalingTier(2000m, 40) });
    /// <summary>Ohne Tagesgrenze: sonst liquidiert die DLL (über der MLL) die Position vorher – Soft Breach statt Kontoverlust.</summary>
    private static readonly PropFirmProfile NoDll = P with { DailyLossLimit = null };
    private static readonly DateTimeOffset T0 = new(2026, 3, 2, 14, 0, 0, TimeSpan.Zero);

    private record struct X(decimal Net, decimal R = 20m, decimal Sure = 0m, decimal Max = -1m, decimal Raw = -1m, int PerDay = 1, string Exit = "TakeProfit");

    /// <summary>Tage d00, d01, … mit je PerDay Trades (Netto 1 Kontrakt, Stopabstand R, offener Verlust sicher/höchstens/Altwert in Punkten).</summary>
    private static (List<string> Days, Dictionary<string, List<LtTrade>> By) Seq(params X[] xs)
    {
        var days = xs.Select((_, i) => $"d{i:00}").ToList();
        var by = new Dictionary<string, List<LtTrade>>();
        int id = 1;
        for (int i = 0; i < xs.Length; i++)
        {
            var x = xs[i];
            if (x.Net == 0m && x.Sure == 0m) continue;
            by[days[i]] = Enumerable.Range(0, x.PerDay).Select(k => new LtTrade(id++, days[i], "NewYork", T0.AddDays(i).AddMinutes(30 * k), T0.AddDays(i).AddMinutes(30 * k + 10), true,
                100m, 100m - x.R, 100m + 2 * x.R, 100m + x.Net / 2m, x.Exit, x.Net, 1m, x.R, x.Raw < 0 ? Math.Max(x.Sure, x.Max) : x.Raw, x.Sure, x.Max < 0 ? x.Sure : x.Max, false)).ToList();
        }
        return (days, by);
    }
    private static LtConfig Cfg(LtOpenLoss m = LtOpenLoss.OpenSure, string risk = "R0", int q = 1, decimal budget = 250m, string cons = "C0", bool stop = true, string pay = "P0") =>
        new(m, new LtRisk(risk, q, budget, CostPerContract: 2.78m), cons, 1000m, 600m, stop, pay, 1000m, 750m, 10, 2m, true);

    [Fact]
    public void Matches_LucidFlexSimulator_with_raw_mae_and_end_of_day_pass()
    {
        var rnd = new Random(7);
        var xs = Enumerable.Range(0, 120).Select(_ => rnd.Next(5) == 0 ? new X(0m) : new X(rnd.Next(-260, 420), 20m, rnd.Next(0, 60), -1m, rnd.Next(0, 160))).ToArray();
        var s = Seq(xs);
        var props = s.By.ToDictionary(kv => kv.Key, kv => kv.Value.Select(t => new PropTrade(t.Id, t.Day, t.Session, t.EntryUtc, t.ExitUtc, t.Net1, t.Fees1, t.MaeRawPoints, t.Ambiguous)).ToList());
        foreach (var q in new[] { 1, 3, 5 })
            foreach (var open in new[] { true, false })
                for (int i = 0; i < s.Days.Count; i += 7)
                {
                    var o = LucidFlexSimulator.Run(P, s.Days, props, i, new PropSimOptions(q, open, 2m), keepDays: false);
                    var n = LucidTraderEngine.Run(P, s.Days, s.By, i, new LtConfig(open ? LtOpenLoss.RawMae : LtOpenLoss.Realized, new LtRisk("R0", q), StopWhenPassed: false, PointValue: 2m));
                    n.EvalStatus.Should().Be(o.EvalStatus, $"q={q} open={open} start={i}");
                    n.PassDay.Should().Be(o.EvalEnd);
                    n.FundedStatus.Should().Be(o.FundedStatus);
                    n.Payouts.Count.Should().Be(o.Payouts);
                }
    }

    [Fact]
    public void Open_loss_modes_and_certainty_classes()
    {
        // DLL 48.800, MLL 48.000; Gewinntrade mit sicher 650 Punkten offen (1.300 USD), höchstens 1.100 Punkte (2.200 USD)
        var s = Seq(new X(300m, 20m, 650m, 1100m, 1200m));
        LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(LtOpenLoss.Realized)).Breaches.Should().BeEmpty("realisiert +300");
        var sure = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(LtOpenLoss.OpenSure));
        sure.Breaches.Should().ContainSingle().Which.Kind.Should().Be("DLL", "1.301 offen > 1.200 Tagesgrenze, < 2.000 Puffer → Soft Breach");
        sure.EvalStatus.Should().NotBe(LucidTraderEngine.Failed);
        LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(LtOpenLoss.OpenMax)).Breaches.Should().ContainSingle().Which.Kind.Should().Be("DLL", "die DLL liegt über der MLL und greift zuerst");
        var max = LucidTraderEngine.Run(NoDll, s.Days, s.By, 0, Cfg(LtOpenLoss.OpenMax));
        max.EvalStatus.Should().Be(LucidTraderEngine.Failed, "ohne DLL: 2.201 offen > 2.000 Puffer");
        max.Breaches.Last().Certainty.Should().Be("möglich");
    }

    [Fact]
    public void Breach_is_sure_when_open_loss_before_exit_bar_crosses_the_limit_and_possible_when_only_the_exit_bar_does()
    {
        var a = Seq(new X(400m, 20m, 1050m, 1050m));          // 2.100 USD sicher offen > 2.000 Puffer
        var ra = LucidTraderEngine.Run(NoDll, a.Days, a.By, 0, Cfg(LtOpenLoss.OpenSure));
        ra.EvalStatus.Should().Be(LucidTraderEngine.Failed);
        ra.Breaches.Last().Certainty.Should().Be("sicher");
        var b = Seq(new X(400m, 20m, 100m, 1050m));            // sicher nur 200 USD, Ausstiegskerze bis 2.100
        LucidTraderEngine.Run(NoDll, b.Days, b.By, 0, Cfg(LtOpenLoss.OpenSure)).EvalStatus.Should().NotBe(LucidTraderEngine.Failed);
        var rb = LucidTraderEngine.Run(NoDll, b.Days, b.By, 0, Cfg(LtOpenLoss.OpenMax));
        rb.EvalStatus.Should().Be(LucidTraderEngine.Failed);
        rb.Breaches.Last().Certainty.Should().Be("möglich");
    }

    [Fact]
    public void Evaluation_mode_stops_new_entries_after_pass_within_the_day()
    {
        // 3 Tage je 2 Trades à +700: nach Trade 1 an Tag 3 ist Gewinn 3.500 ≥ max(3.000; 1.400/0,4 = 3.500) → zweiter Trade entfällt
        var s = Seq(new X(700m, PerDay: 2), new X(700m, PerDay: 2), new X(700m, PerDay: 2), new X(700m, PerDay: 2));
        var on = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(stop: true));
        on.EvalStatus.Should().Be(LucidTraderEngine.Passed);
        on.PassDay.Should().Be("d02");
        on.EvalTrades.Should().Be(5);
        on.Events!.Should().Contain(e => e.Kind == "Übersprungen" && e.Status == "EVALUATION_PASSED");
        var off = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(stop: false));
        off.EvalTrades.Should().Be(6);
    }

    [Fact]
    public void Target_without_consistency_is_not_a_pass()
    {
        var s = Seq(new X(2500m), new X(300m), new X(300m), new X(0m));
        var r = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg());
        r.EvalStatus.Should().Be(LucidTraderEngine.Incomplete, "3.100 ≥ 3.000, aber bester Tag 2.500 / 0,4 = 6.250 erforderlich");
        r.Days!.Last(d => d.Trades > 0).Status.Should().Be("CONSISTENCY_PENDING");
    }

    [Theory]
    [InlineData("C1", 2)]   // nach 2 Gewinnern in Folge keine neuen Einstiege
    [InlineData("C2", 2)]   // ab realisiertem Tagesgewinn ≥ 1.000
    [InlineData("C3", 2)]   // ab Tagesziel 600
    [InlineData("C4", 2)]   // nach ≥ 2 Trades mit positivem Tagesergebnis
    public void Consistency_variants_only_block_new_entries(string cons, int expectedTrades)
    {
        var s = Seq(new X(550m, PerDay: 4));
        var r = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(cons: cons));
        r.EvalTrades.Should().Be(expectedTrades);
        r.Events!.Where(e => e.Kind == "Ausstieg").Should().OnlyContain(e => e.Net == 550m, "laufende Trades behalten ihren Ausstieg");
        r.Events!.Should().Contain(e => e.Kind == "Übersprungen" && e.Status == "DAILY_TARGET_REACHED" && e.Reason.Contains(cons));
    }

    [Fact]
    public void Risk_models_size_by_budget_skip_when_one_contract_is_too_large_and_never_raise_after_losses()
    {
        var t = new LtTrade(1, "d", "NewYork", T0, T0, true, 100m, 80m, 140m, 100m, "StopLoss", 0m, 1m, 20m, 0m, 0m, 0m, false);   // 1 Kontrakt = 20·2 + 2,78 = 42,78
        var rk = new LtRisk("R1", Budget: 250m, CostPerContract: 2.78m);
        LucidTraderEngine.Size(rk, t, 50000m, 48000m, 48800m, 0m, null, 40, 2m, out _, out _).Should().Be(5);
        LucidTraderEngine.Size(rk with { Budget = 40m }, t, 50000m, 48000m, 48800m, 0m, null, 40, 2m, out _, out var why).Should().Be(0);
        why.Should().Contain("Risikobudget");
        LucidTraderEngine.Size(rk with { Model = "R3" }, t, 49400m, 48000m, 48600m, 600m, null, 40, 2m, out _, out _).Should().Be(2, "nach 600 Drawdown halbes Budget: 125 / 42,78");
        LucidTraderEngine.Size(rk with { Model = "R4" }, t, 48500m, 48000m, 47300m, 0m, null, 40, 2m, out _, out _).Should().Be(2, "Budget ≤ 25 % von 500 Abstand = 125");
        LucidTraderEngine.Size(rk with { Model = "R2" }, t with { RPoints = 40m }, 50000m, 48000m, 48800m, 0m, 20m, 40, 2m, out _, out _).Should().Be(1, "weiter Stop → halbes Budget 125 / 82,78");
        LucidTraderEngine.Size(rk, t, 48150m, 48000m, 47000m, 0m, null, 40, 2m, out _, out _).Should().Be(1, "MLL-Puffer 150 − 100 Mindestabstand = 50");
        LucidTraderEngine.Size(rk with { Budget = 10_000m }, t, 50000m, 48000m, null, 0m, null, 3, 2m, out _, out _).Should().Be(3, "Prop-Limit kappt");
        // Verlustserie: Größe steigt nie
        var s = Seq(new X(-200m, 20m, 30m), new X(-200m, 20m, 30m), new X(-200m, 20m, 30m), new X(-200m, 20m, 30m));
        var r = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(risk: "R1", budget: 250m));
        var q = r.Events!.Where(e => e.Kind == "Einstieg").Select(e => e.Qty).ToList();
        q.Should().BeInDescendingOrder();
    }

    [Fact]
    public void Payout_policies_P0_to_P3()
    {
        // Evaluation in 3 Tagen bestehen, danach Funded-Tage mit +400
        var xs = new List<X> { new(1100m), new(1100m), new(1100m) };
        xs.AddRange(Enumerable.Repeat(new X(400m), 30));
        var s = Seq(xs.ToArray());
        var p0 = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(pay: "P0"));
        p0.EvalStatus.Should().Be(LucidTraderEngine.Passed);
        p0.Payouts.Should().NotBeEmpty();
        p0.Payouts[0].FundedDay.Should().Be(5, "5 qualifizierende Tage ≥ 150");
        var p1 = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(pay: "P1"));
        p1.Payouts.Should().OnlyContain(x => x.BufferAfter >= 1000m);
        var p2 = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(pay: "P2"));
        p2.Payouts.Should().OnlyContain(x => x.BufferAfter >= 750m);
        var p3 = LucidTraderEngine.Run(P, s.Days, s.By, 0, Cfg(pay: "P3"));
        p3.Payouts.Zip(p3.Payouts.Skip(1)).Should().OnlyContain(z => z.Second.FundedDay - z.First.FundedDay >= 10);
        p0.Payouts.Should().OnlyContain(x => x.Trader == Math.Round(x.Gross * 0.9m, 2));
    }
}
