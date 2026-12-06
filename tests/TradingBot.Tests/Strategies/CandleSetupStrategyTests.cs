using FluentAssertions;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Setups;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using TradingBot.Tests.Backtesting;
using Xunit;

namespace TradingBot.Tests.Strategies;

/// <summary>Strategiesuche V2 – Kerzenvarianten A/B/C auf SYNTHETISCHEN 1m-Kerzen über die bestehende OHLC-Engine, plus die Tick-Vergleichsvariante
/// „ohne Orderflow“. Keine Marktdaten.</summary>
public sealed class CandleSetupStrategyTests
{
    private static readonly InstrumentProfile Mnq = new()
    {
        Symbol = "MNQ", BrokerSymbol = "MNQ", Exchange = "CME", Currency = "USD", TickSize = 0.25m, TickValue = 0.50m, PointValue = 2.00m, ContractMultiplier = 2.00m,
        MaxContracts = 5, TradingTimezone = "UTC", SessionStart = new TimeOnly(0, 0), SessionEnd = new TimeOnly(23, 59)
    };
    private static readonly FeeProfile Fee = new()
    {
        BrokerName = "AMP Futures", ExecutionProvider = "Rithmic", Instrument = "MNQ", CommissionPerSide = 0.25m, ExchangeFeePerSide = 0.10m, ClearingFeePerSide = 0.02m,
        NfaFeePerSide = 0.02m, EstimatedSlippageTicks = 1m
    };
    private static readonly TradingSessionSchedule Plan = new(new[]
    {
        new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));
    private static readonly DateTimeOffset T0 = new(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);   // London Winter = 08:00 UTC

    private static Candle C(int minute, decimal o, decimal h, decimal l, decimal c) => new()
    {
        Symbol = "MNQ", OpenTime = T0.AddMinutes(minute), CloseTime = T0.AddMinutes(minute + 1), Open = o, High = h, Low = l, Close = c, Volume = 10
    };

    private static OhlcBacktestResult Run(string id, IReadOnlyList<Candle> candles, out SessionCandleSetupStrategy s)
    {
        s = CandleStrategyCatalog.Create(id, Plan, "London").WithExecution(0.25m, 1m);
        return new OhlcBacktestEngine().Run(candles, s, Mnq, Fee, new OhlcBacktestConfig { StopLossTicks = 1, TakeProfitTicks = 1, ExcludePartialEdges = false }, "synthetisch", 1);
    }

    /// <summary>08:00–08:04 bilden die 5m-Kerze 100–105; 08:05 unterschreitet 100 und schließt wieder darüber.</summary>
    private static List<Candle> FailedBreakoutDay()
    {
        var l = new List<Candle> { C(0, 102, 105, 100, 103), C(1, 103, 104, 101, 102), C(2, 102, 103, 101, 102), C(3, 102, 104, 101, 103), C(4, 103, 104, 102, 103) };
        l.Add(C(5, 101, 101.5m, 99.5m, 101));          // Ausbruch unter 100, Schluss 101 > 100 → Long-Signal, Stop 99.25
        l.Add(C(6, 101, 103.5m, 100.5m, 103));         // Fill 101.25 (Open + 1 Tick), R = 2.00, Ziel 1R = 103.25 → in derselben Kerze erreicht
        for (int m = 7; m < 15; m++) l.Add(C(m, 103, 103.5m, 102.5m, 103));
        return l;
    }

    [Fact]
    public void A_failed_breakout_fills_at_the_next_open_with_stop_below_the_signal_bar_and_target_one_r()
    {
        var res = Run("kerzen-a-fehlausbruch-1r", FailedBreakoutDay(), out var s);
        var t = res.Trades.Should().ContainSingle().Subject;
        (t.Side, t.EntryTime, t.EntryPrice, t.StopLossPrice, t.TakeProfitPrice, t.ExitReason).Should()
            .Be((PositionSide.Long, T0.AddMinutes(6), 101.25m, 99.25m, 103.25m, OhlcExitReason.TakeProfit));
        t.NetPnL.Should().Be(2.00m * 2 - 0.78m);
        s.SignalsSent.Should().Be(1);
        res.Trades.Should().NotContain(x => x.ExitReason == OhlcExitReason.OppositeSignal);
    }

    [Fact]
    public void A_before_the_first_complete_5m_bar_there_is_no_level_and_no_signal()
    {
        // Bruch unter das Tief der ersten Minute schon INNERHALB der ersten 5m-Kerze: es gibt noch kein bekanntes Level.
        var day = new List<Candle> { C(0, 102, 105, 100, 103), C(1, 103, 104, 99, 102), C(2, 102, 103, 101, 102), C(3, 102, 104, 101, 103), C(4, 103, 104, 102, 103), C(5, 103, 103.5m, 102.5m, 103) };
        var res = Run("kerzen-a-fehlausbruch-2r", day, out var s);
        res.Trades.Should().BeEmpty();
        s.SignalsSent.Should().Be(0);
    }

    [Fact]
    public void A_open_position_is_flattened_at_the_close_out_bar_and_no_signal_comes_after_close_out()
    {
        // gleiche Struktur kurz vor dem Close-Out (10:55 UTC): Signal 10:50, Fill 10:51, weder Stop noch Ziel → Glattstellung am Schluss der Kerze 10:54.
        var day = FailedBreakoutDay().Take(7).Select(c => c with { OpenTime = c.OpenTime.AddMinutes(165), CloseTime = c.CloseTime.AddMinutes(165) }).ToList();
        for (int m = 172; m < 180; m++) day.Add(C(m, 101, 101.5m, 100.75m, 101.25m));
        var res = Run("kerzen-a-fehlausbruch-2r", day, out var s);
        var t = res.Trades.Should().ContainSingle().Subject;
        (t.ExitReason, t.ExitTime).Should().Be((OhlcExitReason.SessionClose, T0.AddMinutes(175)));
        s.CloseOuts.Should().Be(1);
    }

    [Fact]
    public void B_breakout_close_and_held_retest_gives_a_long_signal()
    {
        var l = new List<Candle>();
        for (int m = 0; m < 30; m++) l.Add(C(m, 100, 101, 99, 100));      // 6 × 5m-Kerzen, Level-Hoch 101
        l.Add(C(30, 100, 102, 100, 101.75m));                             // Schluss über 101 → Ausbruch
        l.Add(C(31, 101.75m, 102, 101, 101.5m));                          // Tief 101 ≤ Level, Schluss 101.5 > Level → Signal, Stop 100.75
        l.Add(C(32, 101.5m, 103, 101.25m, 102.5m));                       // Fill 101.75, R 1.00, Ziel 2R = 103.75 → nicht erreicht
        for (int m = 33; m < 40; m++) l.Add(C(m, 102.5m, 104, 102, 103.5m)); // 33: Hoch 104 ≥ 103.75 → Ziel
        var res = Run("kerzen-b-ruecktest-2r", l, out _);
        var t = res.Trades.Should().ContainSingle().Subject;
        (t.Side, t.EntryPrice, t.StopLossPrice, t.TakeProfitPrice, t.ExitReason).Should().Be((PositionSide.Long, 101.75m, 100.75m, 103.75m, OhlcExitReason.TakeProfit));
    }

    [Fact]
    public void C_pullback_needs_the_5m_trend_two_counter_bars_and_a_close_above_the_previous_high()
    {
        var l = new List<Candle>();
        decimal px = 100;
        for (int m = 0; m < 60; m++) { l.Add(C(m, px, px + 0.75m, px - 0.25m, px + 0.5m)); px += 0.5m; }   // 12 steigende 5m-Kerzen → Aufwärtstrend ab 12. Kerze
        l.Add(C(60, px, px + 0.25m, px - 1, px - 0.75m));                 // Gegenkerze 1
        l.Add(C(61, px - 0.75m, px - 0.5m, px - 2, px - 1.5m));           // Gegenkerze 2 (Tief px−2)
        l.Add(C(62, px - 1.5m, px, px - 1.75m, px - 0.25m));              // Schluss über Hoch der Vorkerze (px−0.5) → Signal, Stop px−2.25
        for (int m = 63; m < 75; m++) l.Add(C(m, px, px + 0.5m, px - 0.5m, px));
        var res = Run("kerzen-c-pullback-1r", l, out var s);
        s.SignalsSent.Should().Be(1);
        var t = res.Trades.Should().ContainSingle().Subject;
        (t.Side, t.EntryTime, t.StopLossPrice).Should().Be((PositionSide.Long, T0.AddMinutes(63), px - 2.25m));
    }

    [Fact]
    public async Task Without_orderflow_the_same_candidate_enters_right_after_the_1m_close_and_before_the_4rxv_entry()
    {
        var sc = SetupScenarios.Get("long-ziel");
        async Task<BacktestResult> RunTick(SetupBacktestStrategy strat)
        {
            strat.TickSize = 0.25m;
            var host = new MultiTimeframeHost(strat, 0.25m, 4, rangeScaleBySession: new Dictionary<string, int> { ["London"] = 2, ["NewYork"] = 4 }, defaultRangeScale: 2, m1Scale: 4, m5Scale: 6);
            bool up = sc.SeedDirection > 0;
            host.ResumeRange(4, sc.SeedPrevOpen, sc.SeedDirection, new RangeBarSeed(sc.Start, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, up ? 1 : 0, up ? 0 : 1, 1,
                new Dictionary<decimal, (decimal, decimal)> { [sc.SeedOpen] = up ? (0m, 1m) : (1m, 0m) }, null, null, sc.Start, "synthetisch"));
            var gate = new PaperSessionGate(host, strat, Plan, sc.Start, 600);
            var res = await new BacktestEngine().RunAsync(new BacktestRequest
            {
                MarketData = BacktestTestData.Provider(sc.Ticks.ToList()), Symbol = "MNQ", Strategy = gate, Instrument = Mnq, Fee = Fee, Broker = BacktestTestData.Broker(),
                Risk = BacktestTestData.Risk(), Account = BacktestTestData.Account(), Config = new BacktestConfiguration(),
                FillGuard = (o, p) => strat.CheckFill(o.Side == OrderSide.Buy, p),
            });
            strat.Finish();
            return res;
        }
        var v1 = SetupBacktestStrategy.ForId(SetupBacktestStrategy.IdBase);
        var noOf = SetupBacktestStrategy.ForId(SetupBacktestStrategy.IdWithoutOrderflow);
        var a = await RunTick(v1); var b = await RunTick(noOf);
        a.Trades.Should().ContainSingle();
        var candV1 = v1.Rule.Candidates.Single(c => c.Trade?.Status == "beendet");
        var cand = noOf.Rule.Candidates.Single(c => c.Status == "ausgelöst");
        (cand.Direction, cand.Level, cand.BreakTime).Should().Be((candV1.Direction, candV1.Level, candV1.BreakTime), "derselbe Basiskandidat in beiden Varianten");
        (cand.TriggerEvent, cand.TriggerBarIndex).Should().Be((cand.ConfirmEvent, (int?)null), "ohne Orderflow fällt das Signal beim bestätigenden 1m-Schluss");
        candV1.TriggerEvent.Should().BeGreaterThan(candV1.ConfirmEvent!.Value, "V1 wartet nach der 1m-Bestätigung auf eine 4RxV-Kerze mit Delta");
        cand.TriggerEvent.Should().BeLessThan(candV1.TriggerEvent!.Value, "ohne 4RxV liegt das Signal vor dem V1-Signal");
        // Im kurzen synthetischen Szenario liegt der 1m-Schluss noch vor der ersten vollständigen 4RxV-Kerze seit dem Seed: das bestehende
        // Einschwing-Gate sperrt den Fill für BEIDE Varianten gleich (fail-closed). Auf echten Sessions ist es dann längst offen.
        b.Trades.Should().BeEmpty();
        cand.Trade!.Reason.Should().Contain("Einstieg gesperrt");
    }
}
