using System.Threading.Channels;
using FluentAssertions;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Setups;
using TradingBot.Application.Sessions;
using TradingBot.Backtesting;
using TradingBot.Core.Interfaces;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using TradingBot.Tests.Backtesting;
using Xunit;

namespace TradingBot.Tests.MarketState;

/// <summary>Paper-Sessionregel auf einem durchgehenden Strom – SYNTHETISCHE Szenarien (keine Marktdaten) über die echte Tick-Engine.
/// Live-Kanal und Wiederholung über die mitgeschriebenen Trades müssen dieselben Entscheidungen treffen.</summary>
public sealed class PaperSessionGateTests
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
    // London 08:00–11:00 Europe/London, New York 09:30–12:00 America/New_York, Close-Out 5 min (wie config/sessions/london-newyork.example.json).
    private static readonly TradingSessionSchedule Plan = new(new[]
    {
        new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    // Die synthetischen Szenarien haben bewusst Handelspausen von 2–3 Minuten; die echte Lückenschwelle (60 s) prüft ein eigener Test.
    private const double SyntheticGap = 600;

    private static async Task<(BacktestResult Res, PaperSessionGate Gate)> Run(SetupScenario sc, IReadOnlyList<MarketTick> ticks, DateTimeOffset entriesFrom, bool liveChannel = false,
        double gapSeconds = SyntheticGap)
    {
        var strat = new SetupBacktestStrategy(withFilters: false) { TickSize = 0.25m };
        var host = new MultiTimeframeHost(strat, 0.25m, 4, rangeScaleBySession: new Dictionary<string, int> { ["London"] = 2, ["NewYork"] = 4 }, defaultRangeScale: 2, m1Scale: 4, m5Scale: 6);
        bool up = sc.SeedDirection > 0;
        var start = ticks[0].Timestamp;
        host.ResumeRange(4, sc.SeedPrevOpen, sc.SeedDirection, new RangeBarSeed(start, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, up ? 1 : 0, up ? 0 : 1, 1,
            new Dictionary<decimal, (decimal, decimal)> { [sc.SeedOpen] = up ? (0m, 1m) : (1m, 0m) }, null, null, start, "synthetisch"));
        var gate = new PaperSessionGate(host, strat, Plan, entriesFrom, gapSeconds);
        IMarketDataProvider md;
        if (liveChannel)
        {
            var ch = Channel.CreateUnbounded<MarketTick>();
            _ = Task.Run(async () => { foreach (var t in ticks) { ch.Writer.TryWrite(t); await Task.Yield(); } ch.Writer.Complete(); });
            md = new ChannelTickProvider(ch.Reader);
        }
        else md = BacktestTestData.Provider(ticks.ToList());
        var res = await new BacktestEngine().RunAsync(new BacktestRequest
        {
            MarketData = md, Symbol = "MNQ", Strategy = gate, Instrument = Mnq, Fee = MnqFee, Broker = BacktestTestData.Broker(),
            Risk = BacktestTestData.Risk(), Account = BacktestTestData.Account(), Config = new BacktestConfiguration(),
            FillGuard = (o, p) => strat.CheckFill(o.Side == OrderSide.Buy, p),
        });
        strat.Finish();
        return (res, gate);
    }

    private static List<MarketTick> Shift(SetupScenario sc, TimeSpan by) => sc.Ticks.Select(t => t with { Timestamp = t.Timestamp + by }).ToList();

    [Fact]
    public async Task Inside_the_New_York_window_the_paper_trade_equals_the_backtest_hand_calculation()
    {
        var sc = SetupScenarios.Get("long-ziel");   // 15.01.2026 14:30 UTC = 09:30 New York
        var calc = sc.Expected.Single();
        var (res, gate) = await Run(sc, sc.Ticks, sc.Start);
        var t = res.Trades.Should().ContainSingle().Subject;
        (t.EntryPrice, t.ExitPrice, t.NetPnL).Should().Be((calc.EntryPrice, calc.ExitPrice, calc.Net));
        gate.Window!.Key.Should().Be("NewYork");
        gate.Host.RangeScaleOf(gate.Host.SessionKey).Should().Be(4, "New York nutzt Range-Scale 4");
    }

    [Fact]
    public async Task Live_channel_and_replay_of_the_recorded_trades_make_identical_decisions()
    {
        var sc = SetupScenarios.Get("long-ziel");
        var (a, ga) = await Run(sc, sc.Ticks, sc.Start, liveChannel: true);
        var (b, gb) = await Run(sc, sc.Ticks, sc.Start, liveChannel: false);
        a.Trades.Should().ContainSingle();
        MtfRunService.Fingerprint(ga.Host.Traces, ga.Host.Transitions, a.Trades).Should().Be(MtfRunService.Fingerprint(gb.Host.Traces, gb.Host.Transitions, b.Trades));
    }

    [Fact]
    public async Task During_the_session_pause_no_entry_is_made_and_the_real_reason_is_kept()
    {
        var sc = SetupScenarios.Get("long-ziel");
        var ticks = Shift(sc, TimeSpan.FromHours(4));   // 18:30 UTC: New York schon geschlossen, London erst morgen
        var (res, gate) = await Run(sc, ticks, ticks[0].Timestamp);
        res.Trades.Should().BeEmpty();
        gate.RuleState!.Phase.Should().Be(SessionPhase.Pause);
        gate.Strategy.Rule.Candidates.Where(c => c.Trade is not null).Should().OnlyContain(c => c.Trade!.Status == "nicht eingestiegen");
    }

    [Fact]
    public async Task A_data_gap_over_60_seconds_restarts_charts_and_candidates_so_no_entry_spans_the_gap()
    {
        var sc = SetupScenarios.Get("long-ziel");
        var (res, gate) = await Run(sc, sc.Ticks, sc.Start, gapSeconds: 60);
        res.Trades.Should().BeEmpty("nach jeder Lücke > 60 s beginnen Bars, 4RxV-Kette und Kandidaten neu – fehlende Daten erfüllen keine Bedingung");
        gate.Incidents.Should().Contain(x => x.Kind == "Datenlücke");
        gate.DataSegments.Should().BeGreaterThan(1);
    }

    [Fact]
    public async Task Before_paper_start_signals_only_warm_up_the_charts()
    {
        var sc = SetupScenarios.Get("long-ziel");
        var (res, _) = await Run(sc, sc.Ticks, sc.Start.AddMinutes(30));
        res.Trades.Should().BeEmpty("Ausbruch lag vor dem Paper-Start (Vorlauf)");
    }

    [Fact]
    public async Task At_the_close_out_border_an_open_position_is_flattened_once_by_the_session_close_rule()
    {
        var sc = SetupScenarios.Get("long-ziel");
        // Ablauf auf 16:45 UTC verschieben (5m/1m-Raster bleiben), Signal 16:51:25, Fill 16:51:30; danach kein Ziel/Stop, erster Trade nach 16:55 (Close-Out).
        var ticks = Shift(sc, TimeSpan.FromMinutes(135)).Take(14).ToList();
        var co = new DateTimeOffset(2026, 1, 15, 16, 55, 0, TimeSpan.Zero);
        ticks.Add(new MarketTick { Symbol = "MNQ", Timestamp = co.AddSeconds(1), Price = 20115m, Volume = 1, Aggressor = AggressorSide.Buy });
        ticks.Add(new MarketTick { Symbol = "MNQ", Timestamp = co.AddSeconds(5), Price = 20116m, Volume = 1, Aggressor = AggressorSide.Buy });
        var (res, gate) = await Run(sc, ticks, ticks[0].Timestamp);
        var t = res.Trades.Should().ContainSingle().Subject;
        t.ExitTime.Should().Be(co.AddSeconds(5), "Flat-Signal am ersten Trade nach Close-Out, Fill beim nächsten Trade");
        gate.Incidents.Should().ContainSingle(x => x.Kind == "Session-Close");
        gate.Strategy.Rule.Candidates.Single(c => c.Trade?.Status == "beendet").Trade!.ExitKind.Should().Be("Session-Close");
    }

    [Fact]
    public async Task After_paper_stop_no_new_entry_is_made()
    {
        var sc = SetupScenarios.Get("long-ziel");
        var (res, gate) = await RunWithStop(sc, sc.Ticks[11].Timestamp);   // gestoppt nach Trade #12, Signal käme mit #13
        res.Trades.Should().BeEmpty();
        gate.EntrySignalsSuppressed.Should().Be(1);
    }

    private static async Task<(BacktestResult, PaperSessionGate)> RunWithStop(SetupScenario sc, DateTimeOffset stopAt)
    {
        var strat = new SetupBacktestStrategy(withFilters: false) { TickSize = 0.25m };
        var host = new MultiTimeframeHost(strat, 0.25m, 4, rangeScaleBySession: new Dictionary<string, int> { ["London"] = 2, ["NewYork"] = 4 }, defaultRangeScale: 2, m1Scale: 4, m5Scale: 6);
        bool up = sc.SeedDirection > 0;
        host.ResumeRange(4, sc.SeedPrevOpen, sc.SeedDirection, new RangeBarSeed(sc.Start, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, sc.SeedOpen, up ? 1 : 0, up ? 0 : 1, 1,
            new Dictionary<decimal, (decimal, decimal)> { [sc.SeedOpen] = up ? (0m, 1m) : (1m, 0m) }, null, null, sc.Start, "synthetisch"));
        var gate = new PaperSessionGate(host, strat, Plan, sc.Start, SyntheticGap) { StopAtUtc = stopAt };
        var res = await new BacktestEngine().RunAsync(new BacktestRequest
        {
            MarketData = BacktestTestData.Provider(sc.Ticks.ToList()), Symbol = "MNQ", Strategy = gate, Instrument = Mnq, Fee = MnqFee, Broker = BacktestTestData.Broker(),
            Risk = BacktestTestData.Risk(), Account = BacktestTestData.Account(), Config = new BacktestConfiguration(),
            FillGuard = (o, p) => strat.CheckFill(o.Side == OrderSide.Buy, p),
        });
        return (res, gate);
    }
}
