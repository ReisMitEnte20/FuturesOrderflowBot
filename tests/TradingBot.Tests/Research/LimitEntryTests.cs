using FluentAssertions;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Limit-Einstieg (docs/LUCID_LIMIT_REGISTER.md): Berührung füllt nicht, 1 Tick Durchhandel füllt zum Limit ohne Slippage, Gap-Open füllt zum Open,
/// Verfall nach 5 Kerzen belegt den Platz bis dahin, mehrdeutige Fill-Minute (Ziel pessimistisch/optimistisch), Close-Out, Market-Pfad unverändert.</summary>
public class LimitEntryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 5, 4, 14, 0, 0, TimeSpan.Zero);
    private static Candle C(int i, decimal o, decimal h, decimal l, decimal c) =>
        new() { Symbol = "MNQ", OpenTime = T0.AddMinutes(i), CloseTime = T0.AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 100 };
    // Signal am Schluss von Kerze 0 (Long, Signalkurs 102, Stop 98, Triggerlinie 100); Limit aktiv ab Kerze 1.
    private static readonly V2SimEntry Long = new(1, true, 98m, null, T0.AddMinutes(1), 102m, "2026-05-04", false, "S1");
    private static readonly OrderflowV2Simulator Sim = new(0.25m, 2m, 0.5m, 1);
    private static readonly DateTimeOffset CloseOut = T0.AddMinutes(60);

    private static V2SimTrade? Lim(List<Candle> b, bool opt, out V2LimitFill f, int valid = 5, DateTimeOffset? closeOut = null) =>
        Sim.SimulateLimit(b, 1, closeOut ?? CloseOut, Long, 100m, valid, 1, opt, V2Exit.V1, 1, out f, out _);

    [Fact]
    public void Touch_alone_does_not_fill_one_tick_through_fills_at_limit_without_slippage()
    {
        var b = new List<Candle> { C(0, 101, 102, 100.5m, 102), C(1, 102, 102.5m, 100, 101), C(2, 101, 101, 99.75m, 100.5m), C(3, 100.5m, 109, 100.25m, 108.5m) };
        var t = Lim(b, false, out var f);
        f.Filled.Should().BeTrue();
        f.FillIndex.Should().Be(2);           // Kerze 1 berührt 100 nur
        f.Intrabar.Should().BeTrue();
        t!.Entry.Should().Be(100m);           // kein Slippage-Abzug
        t.Target.Should().Be(104m);           // 2R ab eigenem Fill: R = 2
        t.ExitReason.Should().Be("TakeProfit");
        t.Net.Should().Be(4m * 2m - 1m);      // +4 Punkte × 2 USD − 2 × 0,50
    }

    [Fact]
    public void Unfilled_limit_expires_after_five_bars_and_blocks_until_then()
    {
        var b = Enumerable.Range(0, 10).Select(i => C(i, 101, 102, 100, 101)).ToList();
        var t = Lim(b, false, out var f);
        t.Should().BeNull();
        f.Filled.Should().BeFalse();
        f.BusyUntil.Should().Be(T0.AddMinutes(6));   // Kerzen 1–5
        f.Reason.Should().Be("Limit nicht gefüllt");
    }

    [Fact]
    public void Gap_open_through_the_limit_fills_at_open_and_whole_bar_counts()
    {
        var b = new List<Candle> { C(0, 101, 102, 100.5m, 102), C(1, 99.5m, 104, 99.5m, 103.5m) };
        var t = Lim(b, false, out var f);
        f.Intrabar.Should().BeFalse();
        t!.Entry.Should().Be(99.5m);
        t.Target.Should().Be(102.5m);         // R = 1,5
        t.ExitReason.Should().Be("TakeProfit");
    }

    [Fact]
    public void Target_inside_the_intrabar_fill_minute_counts_only_in_the_optimistic_check()
    {
        // Kerze 1: Hoch 105 (Ziel 104 erreichbar – vielleicht vor dem Fill), Tief 99,75 → Fill im Inneren; danach seitwärts bis Close-Out.
        var b = new List<Candle> { C(0, 101, 102, 100.5m, 102), C(1, 101, 105, 99.75m, 101) };
        for (int i = 2; i < 8; i++) b.Add(C(i, 101, 101.5m, 100.5m, 101));
        var pes = Lim(b, false, out _, closeOut: T0.AddMinutes(8));
        var opt = Lim(b, true, out _, closeOut: T0.AddMinutes(8));
        pes!.ExitReason.Should().Be("SessionClose");
        opt!.ExitReason.Should().Be("TakeProfit");
        opt.Exit.Should().Be(104m);
    }

    [Fact]
    public void Stop_in_the_fill_minute_is_certain_and_wins_over_the_target()
    {
        var b = new List<Candle> { C(0, 101, 102, 100.5m, 102), C(1, 101, 105, 97, 99) };
        Lim(b, true, out _)!.ExitReason.Should().Be("StopLoss");
        Lim(b, false, out _)!.Exit.Should().Be(98m - 0.25m);   // Stop-Ausstieg trägt Slippage
    }

    [Fact]
    public void No_fill_from_the_close_out_on()
    {
        var b = new List<Candle> { C(0, 101, 102, 100.5m, 102), C(1, 101, 102, 100.5m, 101), C(2, 101, 101, 99, 100) };
        Lim(b, false, out var f, closeOut: T0.AddMinutes(2)).Should().BeNull();
        f.Filled.Should().BeFalse();
    }

    [Fact]
    public void Market_path_is_unchanged_next_open_plus_slippage()
    {
        var b = new List<Candle> { C(0, 101, 102, 100.5m, 102), C(1, 102, 111, 101.5m, 110) };
        var t = Sim.Simulate(b, 1, CloseOut, Long, V2Exit.V1, 1, out _);
        t!.Entry.Should().Be(102.25m);
        t.Target.Should().Be(110.75m);        // R = 4,25
        t.ExitReason.Should().Be("TakeProfit");
    }
}
