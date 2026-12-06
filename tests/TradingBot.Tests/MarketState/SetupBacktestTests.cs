using FluentAssertions;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Setups;
using TradingBot.Backtesting;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using TradingBot.Tests.Backtesting;
using Xunit;

namespace TradingBot.Tests.MarketState;

/// <summary>Backtest der Regel V1 (Testmodell v1) und der Filtervariante – ausdrücklich SYNTHETISCHE Szenarien mit vorher festgelegten Werten,
/// über die echte Tick-Engine (Fill beim nächsten Ereignis, Slippage 1 Tick, MNQ-Profilwerte).</summary>
public sealed class SetupBacktestTests
{
    private static readonly InstrumentProfile Mnq = new()
    {
        Symbol = "MNQ", BrokerSymbol = "MNQ", Exchange = "CME", Currency = "USD", TickSize = 0.25m, TickValue = 0.50m, PointValue = 2.00m, ContractMultiplier = 2.00m,
        MaxContracts = 5, TradingTimezone = "UTC", SessionStart = new TimeOnly(0, 0), SessionEnd = new TimeOnly(23, 59)
    };
    private static readonly FeeProfile MnqFee = new()
    {
        BrokerName = "AMP Futures", ExecutionProvider = "Rithmic", Instrument = "MNQ", CommissionPerSide = 0.25m, ExchangeFeePerSide = 0.10m, ClearingFeePerSide = 0.02m,
        NfaFeePerSide = 0.02m, EstimatedSlippageTicks = 1m
    };

    internal static async Task<(BacktestResult Res, SetupBacktestStrategy Strat, MultiTimeframeHost Host)> Run(SetupScenario sc, bool filters, Action<SetupBacktestStrategy>? configure = null)
    {
        var strat = new SetupBacktestStrategy(filters) { TickSize = 0.25m };
        configure?.Invoke(strat);
        var host = new MultiTimeframeHost(strat, 0.25m, 4, defaultRangeScale: 4, m1Scale: 4, m5Scale: 6);
        bool up = sc.SeedDirection > 0;
        host.ResumeRange(4, sc.SeedPrevOpen, sc.SeedDirection, new RangeBarSeed(sc.Start, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, up ? 1 : 0, up ? 0 : 1, 1,
            new Dictionary<decimal, (decimal, decimal)> { [sc.SeedOpen] = up ? (0m, 1m) : (1m, 0m) }, null, null, sc.Start, "synthetisch"));
        var res = await new BacktestEngine().RunAsync(new BacktestRequest
        {
            MarketData = BacktestTestData.Provider(sc.Ticks), Symbol = "MNQ", Strategy = host, Instrument = Mnq, Fee = MnqFee, Broker = BacktestTestData.Broker(),
            Risk = BacktestTestData.Risk(), Account = BacktestTestData.Account(), Config = new BacktestConfiguration(),
            FillGuard = (o, p) => strat.CheckFill(o.Side == OrderSide.Buy, p),
        });
        strat.Finish();
        return (res, strat, host);
    }

    [Theory]
    [InlineData("long-ziel")]
    [InlineData("short-stop")]
    public async Task Synthetic_trade_matches_the_hand_calculation_fixed_before_the_run(string key)
    {
        var sc = SetupScenarios.Get(key);
        var calc = sc.Expected.Single();
        var (res, strat, _) = await Run(sc, filters: false);
        var t = res.Trades.Should().ContainSingle().Subject;
        var rec = strat.Rule.Candidates.Single(c => c.Trade?.Status == "beendet").Trade!;
        (rec.SignalEvent, rec.SignalRawPrice, rec.EntryEvent, rec.EntryPrice).Should().Be((calc.SignalEvent, calc.SignalPrice, (long?)calc.EntryEvent, (decimal?)calc.EntryPrice));
        (rec.Stop, rec.R, rec.Target, rec.ExitKind, rec.ExitTriggerEvent, rec.ExitEvent).Should().Be(((decimal?)calc.Stop, (decimal?)calc.R, (decimal?)calc.Target, calc.ExitKind, (long?)calc.ExitTriggerEvent, (long?)calc.ExitEvent));
        (t.Side.ToString(), t.EntryPrice, t.ExitPrice, t.GrossPnL, t.Fees, t.NetPnL).Should().Be((calc.Direction, calc.EntryPrice, calc.ExitPrice, calc.Gross, calc.Fees, calc.Net));
        t.EntryTime.Should().Be(sc.Ticks[(int)calc.EntryEvent - 1].Timestamp, "Fill beim nächsten Ereignis nach dem Signal");
        t.ExitTime.Should().Be(sc.Ticks[(int)calc.ExitEvent - 1].Timestamp);
    }

    [TwinFact]
    public async Task Both_variants_see_the_same_base_candidates_and_only_the_filters_change_the_entries()
    {
        var sc = SetupScenarios.Get("filter-vergleich");
        var (rb, sb, _) = await Run(sc, filters: false);
        var (rf, sf, _) = await Run(sc, filters: true);
        string Fp(SetupBacktestStrategy s) => string.Join("|", s.Rule.Candidates.SelectMany(c => c.Steps.Select(x => $"{c.Id}:{x.Kind}@{x.Event}")));
        Fp(sf).Should().Be(Fp(sb), "dieselben Basiskandidaten in beiden Varianten");

        var setups = sf.Rule.Candidates.Where(c => c.TriggerEvent is not null).OrderBy(c => c.BreakEvent).ToList();
        setups.Should().HaveCount(4, "A, B, C, D lösen den 4RxV-Trigger aus");
        var (a, b, c, d) = (setups[0], setups[1], setups[2], setups[3]);
        a.Filter!.Result.Should().Be(SetupVerdict.NotEvaluable, a.Filter.Text);
        b.Filter!.Result.Should().Be(SetupVerdict.Met, b.Filter.Text);
        (c.Filter!.Result, c.Filter.Hvn!.Result, c.Filter.Ha!.Result).Should().Be((SetupVerdict.NotMet, SetupVerdict.Met, SetupVerdict.NotMet), c.Filter.Text);
        (d.Filter!.Result, d.Filter.Hvn!.Result, d.Filter.Ha!.Result).Should().Be((SetupVerdict.NotMet, SetupVerdict.NotMet, SetupVerdict.Met), d.Filter.Text);
        b.Filter.Hvn!.Zone.Should().NotBeNull(); (b.Filter.Hvn.Zone!.Low, b.Filter.Hvn.Zone.High).Should().Be((19993m, 19997m));
        (b.Filter.Ha!.Price, b.Filter.Ha.Value, b.Filter.Ha.PresentAtClose).Should().Be(((decimal?)19997m, (decimal?)42m, (bool?)true), "Stufe 19997: Ausbruch 2 (19997,75) + Absorption 40");

        rb.Trades.Should().HaveCount(4, "Basis handelt alle vier Setups");
        rf.Trades.Should().ContainSingle("nur B besteht beide Filter");
        rf.Trades[0].EntryTime.Should().Be(rb.Trades[1].EntryTime, "derselbe Einstieg wie in der Basis bei B");
        sf.Rule.Candidates.Where(x => x.Trade?.Status == "nicht eingestiegen").Select(x => x.Trade!.Reason).Should().HaveCount(3);
    }

    [TwinTheory]
    [InlineData(19796.75, "erfüllt")]              // letzter Roh-Tick der Zeile 19796 (Oberkante der Zone 19792–19796)
    [InlineData(19797.00, "Filter nicht erfüllt")] // erster Roh-Tick darüber = Zeile 19797
    public async Task Hvn_zone_bounds_are_1m_rows_so_the_last_included_raw_tick_is_row_top(double breakRaw, string expected)
    {
        var sc = SetupScenarios.Get("filter-vergleich");
        var ticks = sc.Ticks.ToList();
        int i = ticks.FindIndex(t => t.Price == 19796.75m);   // Ausbruch von Fall C
        ticks[i] = ticks[i] with { Price = (decimal)breakRaw };
        var (_, s, _) = await Run(sc with { Ticks = ticks }, filters: true);
        var c = s.Rule.Candidates.Single(x => x.BreakTime == ticks[i].Timestamp);
        var h = c.Filter!.Hvn!;
        (h.Result, h.RowSize, h.ZoneRawLow, h.ZoneRawHigh, h.FirstRawAbove).Should().Be((expected, 1m, (decimal?)19792m, (decimal?)19796.75m, (decimal?)19797m), h.Text);
        (h.RowRawLow, h.RowRawHigh).Should().Be(((decimal)Math.Floor(breakRaw), (decimal)Math.Floor(breakRaw) + 0.75m));
    }

    [Theory]
    [InlineData(0, "Filter nicht erfüllt")]     // ATAS-1m-Chart hatte keine Kerze vor dem Footprint-Beginn → Profilverlauf vollständig
    [InlineData(-1440, "nicht auswertbar")]      // Chart hatte einen Tag Kerzen ohne Footprint → fehlender Treffer nicht belegbar
    public async Task Hvn_not_met_needs_the_originals_whole_chart_history_covered_by_footprints(int histOffsetMinutes, string expected)
    {
        var sc = SetupScenarios.Get("filter-vergleich");   // Fall A: Ausbruch nach 60 Kerzen, Preisstufe 20397 in keiner Zone
        var (_, s, _) = await Run(sc, filters: true, st => st.Filter!.ChartHistoryAt = _ => (sc.Start.AddMinutes(histOffsetMinutes), sc.Start));
        var a = s.Rule.Candidates.Where(c => c.TriggerEvent is not null).OrderBy(c => c.BreakEvent).First();
        var h = a.Filter!.Hvn!;
        (h.Result, h.HistoryCovered, h.ChartHistoryStart).Should().Be((expected, (bool?)(histOffsetMinutes >= 0), (DateTimeOffset?)sc.Start.AddMinutes(histOffsetMinutes)), h.Text);
        h.Coverage.Should().Contain("ATAS-1m-Chart geladen ab");
    }

    [Fact]
    public async Task A_fill_exactly_on_the_stop_is_rejected_at_the_possible_fill_instead_of_entered()
    {
        var sc = SetupScenarios.Get("long-ziel");
        var ticks = sc.Ticks.ToList();
        ticks[13] = ticks[13] with { Price = 20100.50m };   // #14: Fill wäre 20100,50 + 0,25 = 20100,75 = Stop → R = 0
        var (res, strat, _) = await Run(sc with { Ticks = ticks }, filters: false);
        res.Trades.Should().BeEmpty();
        var rec = strat.Rule.Candidates.Single(c => c.Trade is not null).Trade!;
        (rec.Status, rec.EntryEvent).Should().Be(("nicht eingestiegen", (long?)null));
        rec.Reason.Should().Contain("20100,75").And.Contain("R = 0");
    }
}
