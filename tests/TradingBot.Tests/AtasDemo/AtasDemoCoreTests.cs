using FluentAssertions;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.AtasDemo;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.AtasDemo;

public class AtasDemoGateTests
{
    private static SimulatorFacts Sim(string? kind = "Simulator", string id = "SIM-1", bool real = false, bool replay = false) =>
        new(kind, real, replay, id, Connected: true, SupportsStopOrders: true, SupportsServerOco: true);

    [Fact]
    public void Allows_only_positive_simulator_with_approved_portfolio_when_armed_and_realtime()
    {
        DemoGate.Evaluate(Sim(), "SIM-1", armed: true, realtime: true, positionClear: true, foreignActiveOrders: 0).OrdersAllowed.Should().BeTrue();
    }

    [Theory]
    [InlineData("Demo")]
    [InlineData("Prop")]
    [InlineData("Live")]
    [InlineData("Unknown")]
    [InlineData(null)]
    public void Blocks_every_account_kind_except_simulator_regardless_of_name(string? kind)
    {
        // Kontoname mit „Sim“/„Demo“ zählt nie – nur die von ATAS gemeldete Kontoart.
        var r = DemoGate.Evaluate(Sim(kind, id: "Sim-Demo-Account"), "Sim-Demo-Account", true, true, true, 0);
        r.OrdersAllowed.Should().BeFalse();
        r.Blockers.Should().Contain(b => b.Contains("kein Simulator-Konto"));
    }

    [Fact]
    public void Blocks_replay_real_account_unapproved_portfolio_history_and_foreign_orders()
    {
        DemoGate.Evaluate(Sim(replay: true), "SIM-1", true, true, true, 0).OrdersAllowed.Should().BeFalse();
        DemoGate.Evaluate(Sim(real: true), "SIM-1", true, true, true, 0).OrdersAllowed.Should().BeFalse();
        DemoGate.Evaluate(Sim(), "SIM-2", true, true, true, 0).OrdersAllowed.Should().BeFalse();
        DemoGate.Evaluate(Sim(), "", true, true, true, 0).OrdersAllowed.Should().BeFalse();
        DemoGate.Evaluate(Sim(), "SIM-1", false, true, true, 0).OrdersAllowed.Should().BeFalse();
        DemoGate.Evaluate(Sim(), "SIM-1", true, false, true, 0).OrdersAllowed.Should().BeFalse();
        DemoGate.Evaluate(Sim(), "SIM-1", true, true, false, 0).OrdersAllowed.Should().BeFalse();
        DemoGate.Evaluate(Sim(), "SIM-1", true, true, true, 1).OrdersAllowed.Should().BeFalse();
        DemoGate.Evaluate(Sim() with { SupportsStopOrders = false }, "SIM-1", true, true, true, 0).OrdersAllowed.Should().BeFalse();
        DemoGate.Evaluate(Sim() with { Connected = false }, "SIM-1", true, true, true, 0).OrdersAllowed.Should().BeFalse();
    }

    [Fact]
    public void Simulator_id_is_hashed_and_contains_no_account_text()
    {
        var id = DemoGate.SimulatorId("MY-ACCOUNT-123");
        id.Should().StartWith("sim-").And.NotContain("ACCOUNT").And.NotContain("123");
        id.Should().Be(DemoGate.SimulatorId("MY-ACCOUNT-123"));
    }

    [Fact]
    public void Arming_is_off_by_default_refuses_non_simulator_and_drops_on_portfolio_change()
    {
        var a = new DemoArming();
        a.Armed.Should().BeFalse();
        a.TryArm(Sim("Prop"), "SIM-1").Should().BeFalse();
        a.Armed.Should().BeFalse();
        a.TryArm(Sim(), "SIM-1").Should().BeTrue();
        a.Observe("SIM-1"); a.Armed.Should().BeTrue();
        a.Observe("OTHER"); a.Armed.Should().BeFalse();
    }
}

public class AtasDemoControllerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CloseOut = new(2026, 12, 14, 16, 55, 0, TimeSpan.Zero);
    private static readonly DemoGateResult Ok = new(true, Array.Empty<string>(), "sim-x");

    private sealed class Rig
    {
        public readonly List<DemoEvent> Log = new();
        public readonly HashSet<string> Claims = new();
        public OpenPositionRecord? Saved;
        public readonly DemoOrderController C;
        public Rig() => C = new DemoOrderController(0.25m, 3, "sim-x", "MNQ", "run-t", (id, _) => Claims.Add(id), Log.Add, r => Saved = r);
    }

    private static Br0Signal Sig(string id = "br0-v1-newyork-20261214t1500", bool lg = true, decimal rf = 21000m, decimal stop = 20990m, string kind = "V1") =>
        new(id, kind, "NewYork", "2026-12-14", lg, T0, rf, stop, "test");

    [Fact]
    public void Happy_path_entry_protection_from_actual_worse_fill_then_stop_exit()
    {
        var r = new Rig();
        var c1 = r.C.OnSignal(Sig(), T0.AddSeconds(2), CloseOut, Ok, 21000m, 21000.25m);
        c1.Should().ContainSingle().Which.Should().BeOfType<PlaceMarket>().Which.Qty.Should().Be(3);
        var tag = c1[0].Tag;
        r.C.OnAccepted(tag, T0.AddSeconds(2));
        // Schlechterer Demo-Fill als das Modell: 21001.00 – Ziel MUSS ab diesem Fill rechnen.
        var c2 = r.C.OnFill(tag, 3, 21001m, T0.AddSeconds(3), T0.AddSeconds(3), 1.5m, "ATAS", orderDone: true);
        var stop = c2.OfType<PlaceStop>().Single();
        var target = c2.OfType<PlaceLimit>().Single();
        stop.Qty.Should().Be(3); stop.Buy.Should().BeFalse(); stop.Trigger.Should().Be(20990m);
        target.Price.Should().Be(21001m + 2 * 11m);
        stop.Oco.Should().Be(target.Oco);
        r.C.Phase.Should().Be(DemoPhase.Open);
        r.Saved.Should().NotBeNull();
        r.Log.Should().Contain(e => e.Type == "fill" && e.FillKind == FillKinds.AtasDemo && e.Px == 21001m);

        var c3 = r.C.OnFill(stop.Tag, 3, 20989.75m, T0.AddMinutes(4), T0.AddMinutes(4), 1.5m, "ATAS", orderDone: true);
        c3.OfType<CancelOrder>().Should().ContainSingle(x => x.Tag == target.Tag);
        r.C.OnCanceled(target.Tag, T0.AddMinutes(4));
        r.C.Phase.Should().Be(DemoPhase.Flat);
        r.C.ExpectedNet.Should().Be(0);
        r.Saved.Should().BeNull();
        r.Log.Should().Contain(e => e.Type == "exit" && e.Reason == "Stop");
    }

    [Fact]
    public void Partial_fills_size_protection_to_filled_quantity()
    {
        var r = new Rig();
        var tag = r.C.OnSignal(Sig(), T0.AddSeconds(1), CloseOut, Ok, 21000m, 21000m)[0].Tag;
        var c1 = r.C.OnFill(tag, 1, 21000m, T0, T0.AddSeconds(2), null, "nicht gemeldet", orderDone: false);
        c1.OfType<PlaceStop>().Single().Qty.Should().Be(1);
        r.C.Phase.Should().Be(DemoPhase.EntryPending);
        var c2 = r.C.OnFill(tag, 2, 21001m, T0, T0.AddSeconds(3), null, "nicht gemeldet", orderDone: true);
        c2.OfType<ModifyOrder>().Should().HaveCount(2).And.OnlyContain(m => m.Qty == 3);
        r.C.Phase.Should().Be(DemoPhase.Open);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Rejected_or_externally_removed_protection_closes_and_stays_halted(bool rejected)
    {
        // Regression: HaltReason wurde gesetzt, Finish() schaltete danach auf Flat – der nächste Einstieg wäre erlaubt gewesen.
        var r = new Rig();
        var tag = r.C.OnSignal(Sig(), T0.AddSeconds(1), CloseOut, Ok, 21000m, 21000m)[0].Tag;
        r.C.OnAccepted(tag, T0.AddSeconds(1));
        var prot = r.C.OnFill(tag, 3, 21000m, T0.AddSeconds(2), T0.AddSeconds(2), null, "nicht gemeldet", orderDone: true);
        var stop = prot.OfType<PlaceStop>().Single(); var target = prot.OfType<PlaceLimit>().Single();
        r.C.OnAccepted(stop.Tag, T0.AddSeconds(2)); r.C.OnAccepted(target.Tag, T0.AddSeconds(2));
        var close = rejected ? r.C.OnRejected(stop.Tag, T0.AddSeconds(3), "abgelehnt") : r.C.OnCanceled(stop.Tag, T0.AddSeconds(3));
        var x = close.OfType<PlaceMarket>().Single();
        x.Buy.Should().BeFalse(); x.Qty.Should().Be(3);   // Long glattstellen = verkaufen
        r.C.OnAccepted(x.Tag, T0.AddSeconds(3));
        r.C.OnFill(x.Tag, 3, 20999m, T0.AddSeconds(4), T0.AddSeconds(4), null, "nicht gemeldet", orderDone: true);
        r.C.OnCanceled(target.Tag, T0.AddSeconds(4));
        r.C.Phase.Should().Be(DemoPhase.Halted);
        r.C.HaltReason.Should().Contain("Abgleich");
        r.C.OnSignal(Sig("br0-v1-newyork-20261214t1510"), T0.AddMinutes(10).AddSeconds(1), CloseOut, Ok, 21000m, 21000m).Should().BeEmpty();
    }

    [Fact]
    public void Rejected_entry_consumes_signal_and_never_resends()
    {
        var r = new Rig();
        var tag = r.C.OnSignal(Sig(), T0.AddSeconds(1), CloseOut, Ok, null, null)[0].Tag;
        r.C.OnRejected(tag, T0.AddSeconds(2), "Margin");
        r.C.Phase.Should().Be(DemoPhase.Flat);
        r.C.OnSignal(Sig(), T0.AddSeconds(3), CloseOut, Ok, null, null).Should().BeEmpty();
        r.Log.Should().Contain(e => e.Type == "signal-blocked" && e.Blockers!.Any(b => b.Contains("beansprucht")));
    }

    [Fact]
    public void Old_history_signal_is_never_sent()
    {
        var r = new Rig();
        r.C.OnSignal(Sig(), T0.AddMinutes(5), CloseOut, Ok, null, null).Should().BeEmpty();
        r.Claims.Should().BeEmpty();
    }

    [Fact]
    public void Gate_blockers_prevent_entry_and_are_journaled()
    {
        var r = new Rig();
        var gate = new DemoGateResult(false, new[] { "Nicht scharf geschaltet" }, "sim-x");
        r.C.OnSignal(Sig(), T0.AddSeconds(1), CloseOut, gate, null, null).Should().BeEmpty();
        r.Log.Last().Blockers.Should().Contain("Nicht scharf geschaltet");
    }

    [Fact]
    public void Stop_not_on_loss_side_after_fill_flattens_immediately()
    {
        var r = new Rig();
        var tag = r.C.OnSignal(Sig(stop: 20990m), T0.AddSeconds(1), CloseOut, Ok, 20999m, 20999.25m)[0].Tag;
        var c = r.C.OnFill(tag, 3, 20989m, T0, T0.AddSeconds(2), null, "x", true);
        c.OfType<PlaceMarket>().Single().Buy.Should().BeFalse();
        c.OfType<PlaceStop>().Should().BeEmpty();
    }

    [Fact]
    public void Foreign_position_mismatch_halts_after_grace_and_blocks_next_signal()
    {
        var r = new Rig();
        r.C.OnReportedPosition(2, T0);
        r.C.Phase.Should().Be(DemoPhase.Flat);
        r.C.OnReportedPosition(2, T0.AddSeconds(6));
        r.C.Phase.Should().Be(DemoPhase.Halted);
        r.C.OnSignal(Sig(id: "x2"), T0.AddSeconds(7), CloseOut, Ok, null, null).Should().BeEmpty();
        r.C.TryClearHalt(2, T0.AddSeconds(8)).Should().BeFalse();
        r.C.TryClearHalt(0, T0.AddSeconds(9)).Should().BeTrue();
    }

    [Fact]
    public void Close_out_cancels_protection_and_flattens_own_quantity()
    {
        var r = new Rig();
        var tag = r.C.OnSignal(Sig(), T0.AddSeconds(1), CloseOut, Ok, 21000m, 21000m)[0].Tag;
        r.C.OnFill(tag, 3, 21000m, T0, T0.AddSeconds(2), null, "x", true);
        r.C.OnClock(CloseOut.AddSeconds(-1)).Should().BeEmpty();
        var c = r.C.OnClock(CloseOut);
        c.OfType<CancelOrder>().Should().HaveCount(2);
        var x = c.OfType<PlaceMarket>().Single();
        x.Qty.Should().Be(3); x.Buy.Should().BeFalse();
        r.C.OnFill(x.Tag, 3, 21005m, CloseOut, CloseOut.AddSeconds(1), null, "x", true);
        foreach (var cc in c.OfType<CancelOrder>()) r.C.OnCanceled(cc.Tag, CloseOut.AddSeconds(1));
        r.C.Phase.Should().Be(DemoPhase.Flat);
        r.Log.Should().Contain(e => e.Type == "exit" && e.Reason == "Close-out");
    }

    [Fact]
    public void Flatten_own_never_touches_position_that_differs_from_own_fills()
    {
        var r = new Rig();
        var tag = r.C.OnSignal(Sig(), T0.AddSeconds(1), CloseOut, Ok, 21000m, 21000m)[0].Tag;
        r.C.OnFill(tag, 3, 21000m, T0, T0.AddSeconds(2), null, "x", true);
        var c = r.C.FlattenOwn(T0.AddSeconds(30), reportedNet: 5);
        c.Should().OnlyContain(x => x is CancelOrder);
        r.C.Phase.Should().Be(DemoPhase.Halted);
    }

    [Fact]
    public void Second_signal_while_position_open_expires()
    {
        var r = new Rig();
        var tag = r.C.OnSignal(Sig(), T0.AddSeconds(1), CloseOut, Ok, 21000m, 21000m)[0].Tag;
        r.C.OnFill(tag, 3, 21000m, T0, T0.AddSeconds(2), null, "x", true);
        r.C.OnSignal(Sig(id: "b"), T0.AddSeconds(3), CloseOut, Ok, null, null).Should().BeEmpty();
    }

    [Fact]
    public void Restart_with_unknown_position_halts_and_with_matching_journal_adopts()
    {
        var r = new Rig();
        r.C.Restore(null, 3, Array.Empty<string>(), 0, T0);
        r.C.Phase.Should().Be(DemoPhase.Halted);

        var r2 = new Rig();
        var rec = new OpenPositionRecord("s1", "V1", "NewYork", "2026-12-14", true, 3, 21000m, 20990m, 21020m, DemoJson.Iso(CloseOut), "sim-x", "MNQ",
            "FOB:s1:E", "FOB:s1:S", "FOB:s1:T", "run-old");
        r2.C.Restore(rec, 3, new[] { "FOB:s1:S", "FOB:s1:T" }, 0, T0).Should().BeEmpty();
        r2.C.Phase.Should().Be(DemoPhase.Open);
        r2.C.ExpectedNet.Should().Be(3);

        var r3 = new Rig();
        var c = r3.C.Restore(rec, 3, new[] { "FOB:s1:S" }, 0, T0);
        c.OfType<PlaceStop>().Should().ContainSingle(); c.OfType<PlaceLimit>().Should().ContainSingle();

        var r4 = new Rig();
        r4.C.Restore(rec, -1, Array.Empty<string>(), 0, T0);
        r4.C.Phase.Should().Be(DemoPhase.Halted);
    }
}

public class AtasDemoJournalAndEngineTests
{
    [Fact]
    public void Claim_is_atomic_across_instances_and_open_position_roundtrips()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-demo-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            DemoJournal.TryClaim(root, "sig-1", "a").Should().BeTrue();
            DemoJournal.TryClaim(root, "sig-1", "b").Should().BeFalse();
            using var j = new DemoJournal(root, new DemoRunInfo { RunId = "run-1", Contract = "MNQ" });
            j.TryClaim("sig-1", "c").Should().BeFalse();
            var rec = new OpenPositionRecord("s", "V1", "NewYork", "2026-12-14", false, 3, 1m, 2m, 0m, "2026-12-14T16:55:00.000Z", "sim", "MNQ", "e", "s", "t", "run-1");
            j.SaveOpenPosition(rec);
            DemoJournal.LoadOpenPosition(root).Should().Be(rec);
            j.SaveOpenPosition(null);
            DemoJournal.LoadOpenPosition(root).Should().BeNull();
            j.Write(new DemoEvent { T = "x", Type = "signal" });
            DemoJournal.ReadLines(Path.Combine(j.RunDir, "events.jsonl")).Should().ContainSingle().Which.Should().Contain("\"type\":\"signal\"");
            DemoJournal.ReadEvents(j.RunDir).Single().Type.Should().Be("signal");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    private static TradingSessionSchedule Plan() => new(new[]
    {
        new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    private static Candle Bar(DateTimeOffset t, decimal p) => new() { Symbol = "MNQ", OpenTime = t, CloseTime = t.AddMinutes(1), Open = p, High = p + 1, Low = p - 1, Close = p, Volume = 10 };

    [Fact]
    public void Engine_maps_windows_ignores_out_of_order_bars_and_reports_missing_previous_profile()
    {
        var e = new Br0LiveEngine(Plan(), 0.25m);
        var ny = new DateTimeOffset(2026, 12, 14, 14, 30, 0, TimeSpan.Zero); // 09:30 ET (Winterzeit)
        e.WindowOf(ny)!.Key.Should().Be("NewYork");
        e.WindowOf(ny.AddMinutes(-1)).Should().BeNull();
        e.OnClosedBar(Bar(ny, 21000m), null);
        e.OnClosedBar(Bar(ny, 21000m), null).Should().BeEmpty();
        e.IgnoredOutOfOrder.Should().Be(1);
        var (lvl, missing) = e.LevelFor(e.WindowOf(ny)!);
        lvl.Should().BeNull();
        missing.Should().Contain("fehlt");
        e.WaitingText(ny.AddMinutes(1)).Should().Contain("V1 aus");
    }
}
