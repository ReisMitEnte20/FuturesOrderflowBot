using System.Text.Json;
using FluentAssertions;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.AtasDemo;
using TradingBot.DevDashboard.Services.Demo;
using TradingBot.TickStore;
using Xunit;

namespace TradingBot.Tests.AtasDemo;

/// <summary>Gemeinsamer Tick-Ordner, Speicherschutz, Engine-Zustand (Session/Vortagsprofil) und die /demo-Checkliste. Künstliche Testdaten, kein Markt.</summary>
public sealed class DemoControlTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fob-ctl-" + Guid.NewGuid().ToString("N"));
    public DemoControlTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    // ---------- gemeinsamer Ordner ----------
    [Fact]
    public void Tick_root_resolves_setting_then_env_then_local_config_then_default()
    {
        var cfg = Path.Combine(_dir, "fob-local.json");
        Func<string, string?> noEnv = _ => null, env = k => k == TickRoot.EnvVar ? @"X:\env-ticks" : null;
        TickRoot.Resolve(@"Y:\set", cfg, env).Root.Should().Be(@"Y:\set");
        TickRoot.Resolve("  ", cfg, env).Root.Should().Be(@"X:\env-ticks");
        TickRoot.Resolve(null, cfg, noEnv).Root.Should().Be(TickRoot.DefaultRoot);
        File.WriteAllText(cfg, "{\"ticksRoot\": \"D:\\\\FOB-Ticks\"}");
        var r = TickRoot.Resolve(null, cfg, noEnv);
        r.Root.Should().Be(@"D:\FOB-Ticks");
        r.Source.Should().Be(cfg);
        File.WriteAllText(cfg, "{kaputt");
        TickRoot.Resolve(null, cfg, noEnv).Root.Should().Be(TickRoot.DefaultRoot);   // ungültig → Standard, nie Ausnahme
    }

    [Fact]
    public void Space_guard_warns_stops_and_resumes_only_with_headroom()
    {
        const long G = TickSpace.GB;
        TickSpace.Check(100 * G).Level.Should().Be(SpaceLevel.Ok);
        TickSpace.Check(19 * G).Level.Should().Be(SpaceLevel.Warnung);
        TickSpace.Check(4 * G).Level.Should().Be(SpaceLevel.Stopp);
        TickSpace.Check(5 * G + G / 2, currentlyStopped: true).Level.Should().Be(SpaceLevel.Stopp);   // kein Flattern an der Grenze
        TickSpace.Check(6 * G + 1, currentlyStopped: true).Level.Should().Be(SpaceLevel.Warnung);
        TickSpace.Check(null).Level.Should().Be(SpaceLevel.Unbekannt);
        TickSpace.Check(4 * G).Text.Should().Contain("keine Aufnahme wird gelöscht");
    }

    [Fact]
    public void Tick_service_flags_a_recorder_writing_to_another_folder()
    {
        File.WriteAllText(Path.Combine(_dir, "recorder-status.json"), JsonSerializer.Serialize(new { root = @"Q:\woanders", mode = "live" }));
        var v = new TickDbService(_dir).Get(DateTimeOffset.UtcNow);
        v.RootMismatch.Should().BeTrue();
        File.WriteAllText(Path.Combine(_dir, "recorder-status.json"), JsonSerializer.Serialize(new { root = _dir + "\\", mode = "live" }));
        new TickDbService(_dir).Get(DateTimeOffset.UtcNow).RootMismatch.Should().BeFalse();
    }

    // ---------- Engine ----------
    private static TradingSessionSchedule Plan() => new(new[]
    {
        new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    [Fact]
    public void Engine_facts_name_current_and_next_session_and_missing_previous_day_profile()
    {
        var e = new Br0LiveEngine(Plan(), 0.25m);
        var sun = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);          // Sonntag: Pause bis Montag London
        var f = e.Facts(sun);
        f.Current.Should().BeNull();
        f.Next.Should().Be("London");
        f.NextStartUtc.Should().Be(new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero));
        f.ProfileOk.Should().BeFalse();
        f.ProfileDay.Should().Be("2026-12-11");                                           // Vortag = Freitag
        f.ProfileMissing.Should().Contain("fehlt");
        var ny = new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);
        var g = e.Facts(ny);
        g.Current.Should().Be("New York");
        g.Next.Should().NotBe("New York");
    }

    // ---------- Checkliste ----------
    private static string Fc(DateTimeOffset now) => TestRolls.Repo.Front("MNQ", new CmeCalendar().TradingDay(now.UtcDateTime))!.Code;
    private static DemoInstall Inst(string? v = "1.2.0") => new(true, "x", v, "abc", null, "installiert");

    private TickDbService.TickDbView Ticks(object? recorder = null)
    {
        if (recorder is not null) File.WriteAllText(Path.Combine(_dir, "recorder-status.json"), JsonSerializer.Serialize(recorder));
        return new TickDbService(_dir).Get(DateTimeOffset.UtcNow);
    }

    [Fact]
    public void Without_atas_every_missing_item_has_a_german_action_hint()
    {
        var now = DateTimeOffset.UtcNow;
        var v = new DemoNow("aus", "Bot ist nicht aktiv", "x", false, null, "unbekannt", "kein Feed", null, null, Array.Empty<string>(), null, null, null, "B/R0", null, null, null, null, null,
            "j", Inst(), null, null, null, new DemoToday(now.ToString("yyyy-MM-dd"), 0, 0, 0, 0, 0m));
        var c = DemoControlService.Build(v, null, Ticks(), Array.Empty<DemoTradeRow>(), now, TimeZoneInfo.Utc);
        c.Overall.Should().Be("bad");
        c.Checks.Select(x => x.Key).Should().Contain(new[] { "atas", "realtime", "sim", "loaded", "armed", "contract", "scale", "profile", "session", "next", "recorder", "trades", "quality", "disk", "position", "day", "decision", "why" });
        c.Checks.Where(x => x.State is "bad" or "warn").Should().OnlyContain(x => !string.IsNullOrWhiteSpace(x.Hint));
        c.Checks.Single(x => x.Key == "recorder").Hint.Should().Contain("FOB Tick-Recorder");
        c.NoEntryReason.Should().Contain("läuft nicht");
    }

    [Fact]
    public void Ready_simulator_not_armed_is_ok_and_technical_tests_stay_out_of_the_day_result()
    {
        var now = DateTimeOffset.UtcNow;
        string iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        var status = JsonSerializer.SerializeToElement(new
        {
            updatedUtc = iso(now), adapterVersion = "1.2.0", atasStrategyState = "Started", armed = false, ordersAllowed = false, tradesReceived = 1234, reportedNet = 0,
            feed = new { connected = true, lastTradeWallUtc = iso(now) },
            account = new { ok = true, blockers = Array.Empty<string>(), kind = "Simulator", approvedSet = true },
            session = new { phase = "Open", current = "New York", currentEndUtc = iso(now.AddHours(1)), closeOutUtc = iso(now.AddMinutes(55)), next = "London", nextStartUtc = iso(now.AddHours(18)),
                profile = new { ok = true, lower = 21000.25m, upper = 21001.0m, day = "2026-12-11", forSession = "New York", contract = Fc(now) } },
        });
        var v = new DemoNow("nicht scharf", "h", "V1 wartet", true, "vor 1 s", "lebt", "Feed lebt", false, false, new[] { "Nicht scharf geschaltet" }, "sim", "ATAS-Simulator · keine Orders", "MNQ", "B/R0", "1",
            "1.2.0", "r", null, null, "j", Inst(), iso(now), iso(now),
            new DemoChart(true, Array.Empty<string>(), Fc(now), 0.25m, 0.25m, 1m, "TimeFrame", "M1", "MNQ", 0.25m, Fc(now), Fc(now), Fc(now)), new DemoToday(now.ToString("yyyy-MM-dd"), 0, 0, 0, 0, 0m));
        var tech = new DemoTradeRow("r", "TECH-1", "TECH-TEST", "Technischer Test", "d", "Long", iso(now), 1, 1, "gesendet", Array.Empty<string>(), null, 1, 2, 3, "Ziel", null, 1, 6, null,
            null, null, null, null, null, null, true, true, Array.Empty<DemoFillRow>(), true);
        var c = DemoControlService.Build(v, status, Ticks(new { root = _dir, mode = "live", instrument = Fc(now), version = "1.3.0", live = new { written = 1000, older = 0 } }), new[] { tech }, now, TimeZoneInfo.Utc, TestRolls.Repo);
        c.Checks.Single(x => x.Key == "sim").State.Should().Be("ok");
        c.Checks.Single(x => x.Key == "armed").State.Should().Be("info");
        c.Checks.Single(x => x.Key == "armed").Hint.Should().Contain("nie automatisch");
        c.Checks.Single(x => x.Key == "profile").State.Should().Be("ok");
        c.Checks.Single(x => x.Key == "recorder").State.Should().Be("ok");
        c.Checks.Single(x => x.Key == "day").Value.Should().Contain("B/R0: 0 Trade(s)").And.Contain("techn. Test");
        c.Checks.Single(x => x.Key == "decision").Value.Should().Contain("TECHNISCHER TEST");
        c.NoEntryReason.Should().Contain("Nicht scharf");
        c.Checks.Where(x => x.Key != "disk").Should().NotContain(x => x.State == "bad");
    }

    [Fact]
    public void Prop_or_unapproved_account_is_red_with_simulator_instruction()
    {
        var now = DateTimeOffset.UtcNow;
        var status = JsonSerializer.SerializeToElement(new
        {
            updatedUtc = now.UtcDateTime.ToString("o"), adapterVersion = "1.2.0", atasStrategyState = "Started", feed = new { connected = true },
            account = new { ok = false, blockers = new[] { "ATAS meldet keinen Simulator (Kontoart Real)" }, kind = "Real", approvedSet = true },
        });
        var v = new DemoNow("nicht scharf", "h", "w", true, "vor 1 s", "lebt", "Feed lebt", false, false, Array.Empty<string>(), "x", "m", "MNQ", "B/R0", "1", "1.2.0", "r", null, null, "j", Inst(), null, null);
        var c = DemoControlService.Build(v, status, Ticks(), Array.Empty<DemoTradeRow>(), now, TimeZoneInfo.Utc);
        var sim = c.Checks.Single(x => x.Key == "sim");
        sim.State.Should().Be("bad");
        sim.Hint.Should().Contain("Simulator").And.Contain("Prop");
    }

    [Fact]
    public void Simulator_check_names_the_real_basis_when_the_kind_is_derived_from_the_connector()
    {
        // ATAS Sim meldet keine Kontoart; der Adapter leitet sie aus dem Besitzer-Connector ab. Die Anzeige darf dann nicht „ATAS meldet“ behaupten.
        var now = DateTimeOffset.UtcNow;
        const string src = "ATAS Sim: Portfolio gehört dem ATAS-Emulations-Connector (OFT.Sbe.SbeConnector), keine Broker-FCM/IB";
        var status = JsonSerializer.SerializeToElement(new
        {
            updatedUtc = now.UtcDateTime.ToString("o"), adapterVersion = "1.3.4", atasStrategyState = "Started", feed = new { connected = true },
            account = new { ok = true, blockers = Array.Empty<string>(), kind = "Simulator", kindSource = src, approvedSet = true },
        });
        var v = new DemoNow("nicht scharf", "h", "w", true, "vor 1 s", "lebt", "Feed lebt", false, false, Array.Empty<string>(), "x", "m", "MNQ", "B/R0", "1", "1.3.4", "r", null, null, "j", Inst(), null, null);
        var sim = DemoControlService.Build(v, status, Ticks(), Array.Empty<DemoTradeRow>(), now, TimeZoneInfo.Utc).Checks.Single(x => x.Key == "sim");
        sim.State.Should().Be("ok");
        sim.Value.Should().Contain("„Simulator“").And.Contain("OFT.Sbe.SbeConnector").And.NotContain("ATAS meldet");
    }

    [Fact]
    public void Journal_marks_technical_test_signals_and_keeps_them_out_of_today()
    {
        var root = Path.Combine(_dir, "journal");
        var t0 = DateTimeOffset.UtcNow.AddMinutes(-5);
        var s = new Br0Signal("TECH-20261214-150000", "TECH-TEST", "Technischer Test", t0.ToString("yyyy-MM-dd"), true, t0, 21000m, 20990m, "test");
        using (var j = new DemoJournal(root, new DemoRunInfo { RunId = "run-t", Contract = "MNQ" }))
        {
            var c = new DemoOrderController(0.25m, 3, "sim-x", "MNQ", "run-t", j.TryClaim, j.Write, j.SaveOpenPosition);
            var e = c.OnSignal(s, t0.AddSeconds(1), t0.AddMinutes(10), new DemoGateResult(true, Array.Empty<string>(), "sim-x"), 21000m, 21000.25m)[0];
            c.OnAccepted(e.Tag, t0.AddSeconds(1));
            var prot = c.OnFill(e.Tag, 3, 21000.25m, t0.AddSeconds(2), t0.AddSeconds(2), null, "nicht gemeldet", true);
            var stop = prot.OfType<PlaceStop>().Single();
            c.OnFill(stop.Tag, 3, stop.Trigger, t0.AddMinutes(1), t0.AddMinutes(1), null, "nicht gemeldet", true);
        }
        var svc = new DemoJournalService(_dir, root);
        var row = svc.Trades().Single();
        row.TechnicalTest.Should().BeTrue();
        row.DemoNetUsd.Should().NotBeNull();
        svc.TodayOf(DateTimeOffset.UtcNow).ClosedTrades.Should().Be(0);
    }
}
