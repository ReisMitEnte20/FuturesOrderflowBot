using FluentAssertions;
using TradingBot.Application.Strategies.Research;
using TradingBot.AtasDemo;
using Xunit;

namespace TradingBot.Tests.AtasDemo;

/// <summary>Regression: Nach JEDEM beendeten oder abgelehnten technischen Test ist die Strategie entschärft – jeder Abbruchpfad.
/// Entschärfen storniert nie Schutzorders. Testdaten künstlich, keine Orders, kein Markt.</summary>
public sealed class TechTestGuardTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);
    private static readonly DemoGateResult Open = new(true, Array.Empty<string>(), "sim-x");

    /// <summary>Attrappe des Adapters mit echtem <see cref="DemoArming"/> und echtem <see cref="DemoOrderController"/>.</summary>
    private sealed class Rig
    {
        public readonly DemoArming Arming = new();
        public readonly List<DemoEvent> Journal = new();
        public readonly List<DemoCmd> Sent = new();
        public readonly List<string> Disarms = new(), Logs = new();
        public readonly DemoOrderController Ctl;
        public readonly DemoTechGuard Guard = new();
        public DateTimeOffset Now = T0;
        public decimal? Ask = 21000.25m, Bid = 21000m;
        public bool ArmAllowed = true, ClaimAllowed = true;
        public DemoGateResult GateResult = Open;
        public Func<IReadOnlyList<DemoCmd>, IReadOnlyList<DemoCmd>>? SignalHook;
        public Action<IReadOnlyList<DemoCmd>>? ExecHook;
        public Rig() => Ctl = new DemoOrderController(0.25m, 3, "sim-x", "MNQH7", "run-t", (_, _) => ClaimAllowed, Journal.Add, _ => { });

        private static readonly SimulatorFacts Sim = new("Simulator", false, false, "sim-x", true, true, true);
        public DemoTechPorts Ports => new()
        {
            CoreReady = () => true,
            Phase = () => Ctl.Phase,
            IsArmed = () => Arming.Armed,
            Arm = () => { if (ArmAllowed) Arming.TryArm(Sim, "sim-x"); },
            Gate = () => Arming.Armed ? GateResult : new DemoGateResult(false, new[] { "nicht scharf" }, "sim-x"),
            Ask = () => Ask, Bid = () => Bid,
            Tick = () => 0.25m,
            Day = () => "2026-12-14",
            Now = () => Now,
            Signal = (s, now, co, g, bid, ask) => { var c = Ctl.OnSignal(s, now, co, g, bid, ask); return SignalHook is null ? c : SignalHook(c); },
            Exec = c => { ExecHook?.Invoke(c); Sent.AddRange(c); },
            Disarm = why => { Disarms.Add(why); Arming.Disarm(why); },
            Log = (t, x) => Logs.Add(t + ": " + x),
        };
        public string Run() => Guard.Run(Ports);
        /// <summary>Adapter-Schleife (Gate/Tick): Testende → entschärfen.</summary>
        public void Tick() { if (Guard.EndNow(Ctl.Phase, Now) is { } why) { Disarms.Add(why); Arming.Disarm(why); } }
        public void ArmBefore() => Arming.TryArm(Sim, "sim-x").Should().BeTrue();
    }

    [Theory]
    [InlineData("ask-null")]
    [InlineData("ask-zero")]
    [InlineData("gate")]
    [InlineData("signal-throws")]
    [InlineData("exec-throws")]
    [InlineData("rejected")]
    public void Every_abort_path_disarms_even_if_armed_before(string path)
    {
        var r = new Rig();
        r.ArmBefore();   // vorher bewusst scharf – nach einem abgelehnten Test trotzdem entschärft
        switch (path)
        {
            case "ask-null": r.Ask = null; break;
            case "ask-zero": r.Ask = 0m; break;
            case "gate": r.GateResult = new DemoGateResult(false, new[] { "Keine Echtzeitdaten" }, "sim-x"); break;
            case "signal-throws": r.SignalHook = _ => throw new InvalidOperationException("Kurs fehlt"); break;
            case "exec-throws": r.ExecHook = _ => throw new InvalidOperationException("ATAS-Ausnahme"); break;
            case "rejected": r.ClaimAllowed = false; break;   // echter Controller lehnt das Signal ab (Signal-Id vergeben) – Phase bleibt Flat
        }
        var res = r.Run();
        res.Should().NotBe("läuft");
        r.Arming.Armed.Should().BeFalse($"Pfad {path}: keine Handelsfreigabe darf stehen bleiben");
        r.Disarms.Should().ContainSingle();
        r.Guard.Running.Should().BeFalse();
        r.Logs.Should().Contain(l => l.StartsWith("tech-test-refused"));
        r.Sent.Should().BeEmpty();
    }

    [Fact]
    public void Missing_core_open_position_and_refused_arming_disarm_too()
    {
        var a = new Rig { ArmAllowed = false };
        a.Run().Should().Contain("Scharfschalten");
        a.Arming.Armed.Should().BeFalse();
        a.Disarms.Should().ContainSingle();

        var b = new Rig(); b.ArmBefore();
        var ports = b.Ports;
        new DemoTechGuard().Run(new DemoTechPorts
        {
            CoreReady = () => false, Phase = ports.Phase, IsArmed = ports.IsArmed, Arm = ports.Arm, Gate = ports.Gate, Ask = ports.Ask, Bid = ports.Bid, Tick = ports.Tick,
            Day = ports.Day, Now = ports.Now, Signal = ports.Signal, Exec = ports.Exec, Disarm = ports.Disarm, Log = ports.Log,
        }).Should().Be("Kern nicht bereit");
        b.Arming.Armed.Should().BeFalse();
    }

    [Fact]
    public void Successful_test_stays_armed_only_while_running_and_disarms_once_when_flat()
    {
        var r = new Rig();
        r.Run().Should().Be("läuft");
        r.Arming.Armed.Should().BeTrue();          // nur für den laufenden Test
        r.Guard.Running.Should().BeTrue();
        var entry = r.Sent.OfType<PlaceMarket>().Single();
        r.Journal.Should().Contain(e => e.Type == "signal" && e.Kind == DemoTechGuard.Kind);
        r.Ctl.OnAccepted(entry.Tag, T0);
        var prot = r.Ctl.OnFill(entry.Tag, 3, 21000.25m, T0.AddSeconds(1), T0.AddSeconds(1), null, "x", true);
        r.Tick(); r.Arming.Armed.Should().BeTrue();   // Position offen: Test läuft
        var stop = prot.OfType<PlaceStop>().Single();
        foreach (var c in r.Ctl.OnFill(stop.Tag, 3, stop.Trigger, T0.AddMinutes(2), T0.AddMinutes(2), null, "x", true).OfType<CancelOrder>()) r.Ctl.OnCanceled(c.Tag, T0.AddMinutes(2));
        r.Ctl.Phase.Should().Be(DemoPhase.Flat);
        r.Tick();
        r.Arming.Armed.Should().BeFalse();
        r.Tick();
        r.Disarms.Should().ContainSingle();         // genau einmal
    }

    [Fact]
    public void Order_rejection_after_send_ends_the_test_and_disarms()
    {
        var r = new Rig();
        r.Run().Should().Be("läuft");
        var entry = r.Sent.OfType<PlaceMarket>().Single();
        r.Ctl.OnRejected(entry.Tag, T0.AddSeconds(1), "Simulator lehnt ab");
        r.Tick();
        r.Arming.Armed.Should().BeFalse();
        r.Guard.Running.Should().BeFalse();
    }

    [Fact]
    public void Timeout_disarms_but_keeps_protective_orders_and_position()
    {
        var r = new Rig();
        r.Run().Should().Be("läuft");
        var entry = r.Sent.OfType<PlaceMarket>().Single();
        r.Ctl.OnAccepted(entry.Tag, T0);
        r.Ctl.OnFill(entry.Tag, 3, 21000.25m, T0.AddSeconds(1), T0.AddSeconds(1), null, "x", true);
        var protectTags = r.Ctl.ActiveOwnTags.ToList();
        protectTags.Should().HaveCount(2);           // Stop + Ziel
        r.Now = T0 + DemoTechGuard.MaxDuration + TimeSpan.FromSeconds(1);
        int sentBefore = r.Sent.Count;
        r.Tick();
        r.Arming.Armed.Should().BeFalse();
        r.Disarms.Should().ContainSingle(d => d.Contains("Zeitgrenze"));
        r.Sent.Count.Should().Be(sentBefore);        // Entschärfen sendet nichts, storniert nichts
        r.Ctl.ActiveOwnTags.Should().BeEquivalentTo(protectTags);
        r.Ctl.Position.Should().NotBeNull();
    }

    [Fact]
    public void Disarm_alone_never_cancels_protection_of_an_open_position()
    {
        var r = new Rig();
        r.Run();
        var entry = r.Sent.OfType<PlaceMarket>().Single();
        r.Ctl.OnAccepted(entry.Tag, T0);
        r.Ctl.OnFill(entry.Tag, 3, 21000.25m, T0.AddSeconds(1), T0.AddSeconds(1), null, "x", true);
        var tags = r.Ctl.ActiveOwnTags.ToList();
        r.Arming.Disarm("Nutzer: Neue Einstiege stoppen");
        r.Ctl.OnClock(T0.AddMinutes(1)).Should().BeEmpty();   // vor Close-out: keine Storno-Kommandos
        r.Ctl.ActiveOwnTags.Should().BeEquivalentTo(tags);
    }

    [Fact]
    public void Second_trigger_while_running_is_refused_and_disarms_without_touching_the_running_test()
    {
        var r = new Rig();
        r.Run().Should().Be("läuft");
        r.Run().Should().Contain("läuft bereits");
        r.Arming.Armed.Should().BeFalse();
        r.Guard.Running.Should().BeTrue();            // laufender Test wird weiter überwacht (Ende → erneut entschärft, harmlos)
        r.Sent.OfType<PlaceMarket>().Should().ContainSingle();
    }
}
