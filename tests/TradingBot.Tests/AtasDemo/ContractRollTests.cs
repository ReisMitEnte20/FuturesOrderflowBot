using System.Text.Json;
using FluentAssertions;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.AtasDemo;
using TradingBot.DevDashboard.Services.Demo;
using TradingBot.TickStore;
using Xunit;

namespace TradingBot.Tests.AtasDemo;

/// <summary>Kontraktwechsel MNQZ6 → MNQH7 (Dezember 2026): Monatskontrakt-Erkennung, Front-Monat, Sperren, kein Profil-Übertrag,
/// Positions-Abgleich nur im selben Kontrakt, Anzeige. Technischer Test: Ende entschärft genau einmal.</summary>
public sealed class ContractRollTests
{
    private static readonly InstrumentSpec Mnq = new("MNQ", 0.25m, 0.50m, 8);
    private static DateOnly D(int y, int m, int d) => new(y, m, d);
    private static ChartFacts Chart(string instrument, string? code) => new(instrument, code, 0.25m, 0.50m, 0.25m, "TimeFrame", "M1");
    private static readonly DateTimeOffset Mon = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);   // Mo 14.12.2026, NY offen

    [Fact]
    public void Parses_month_contracts_and_rejects_continuous_or_foreign_roots()
    {
        var r = D(2026, 12, 14);
        FuturesContract.TryParse("MNQH7", "MNQ", r, out var h).Should().BeTrue();
        h.Code.Should().Be("MNQH7"); h.Year.Should().Be(2027);
        FuturesContract.TryParse("mnqz6@CME", "MNQ", r, out var z).Should().BeTrue();
        z.Year.Should().Be(2026);
        FuturesContract.TryParse("MNQH27", "MNQ", r, out var h2).Should().BeTrue();
        h2.Code.Should().Be("MNQH7");
        FuturesContract.TryParse("MNQ", "MNQ", r, out _).Should().BeFalse();
        FuturesContract.TryParse("MNQ@CME", "MNQ", r, out _).Should().BeFalse();
        FuturesContract.TryParse("NQH7", "MNQ", r, out _).Should().BeFalse();
        FuturesContract.TryParse(null, "MNQ", r, out _).Should().BeFalse();
    }

    [Fact]
    public void Front_month_rolls_eight_days_before_the_third_friday()
    {
        new FuturesContract("MNQ", 'Z', 2026).Expiry.Should().Be(D(2026, 12, 18));
        new FuturesContract("MNQ", 'Z', 2026).RollDate(8).Should().Be(D(2026, 12, 10));
        FuturesContract.Front("MNQ", D(2026, 12, 9), 8).Code.Should().Be("MNQZ6");
        FuturesContract.Front("MNQ", D(2026, 12, 10), 8).Code.Should().Be("MNQH7");
        FuturesContract.Front("MNQ", D(2026, 12, 14), 8).Code.Should().Be("MNQH7");
        FuturesContract.Front("MNQ", D(2026, 12, 14), 3).Code.Should().Be("MNQZ6");    // andere Rollregel aus config → anderes Ergebnis, nichts fest verdrahtet
        FuturesContract.Front("MNQ", D(2027, 3, 11), 8).Code.Should().Be("MNQM7");
    }

    [Fact]
    public void Chart_gate_blocks_continuous_and_expired_contract_and_passes_front_month()
    {
        ChartGate.Blockers(Chart("MNQ", "MNQ"), Mnq, Mon).Should().ContainSingle(b => b.Contains("Kein Monatskontrakt") && b.Contains("MNQH7"));
        ChartGate.Blockers(Chart("MNQZ6", "MNQZ6"), Mnq, Mon).Should().ContainSingle(b => b.Contains("nicht mehr Front-Kontrakt") && b.Contains("MNQH7"));
        ChartGate.Blockers(Chart("MNQZ6", "MNQH7"), Mnq, Mon).Should().ContainSingle(b => b.Contains("≠ Order-Kontrakt"));
        ChartGate.Blockers(Chart("MNQH7", "MNQH7"), Mnq, Mon).Should().BeEmpty();
        ChartGate.Blockers(Chart("MNQ", "MNQH7"), Mnq, Mon).Should().BeEmpty();   // Instrument nur als Wurzel gemeldet, Order-Kontrakt eindeutig
        ChartGate.TradedContract(Chart("MNQ", "MNQ"), Mnq, Mon).Should().BeNull();
        // Sonntagabend 18:00 ET gehört schon zum Handelstag Montag
        ChartGate.Blockers(Chart("MNQZ6", "MNQZ6"), Mnq, new DateTimeOffset(2026, 12, 13, 23, 30, 0, TimeSpan.Zero)).Should().NotBeEmpty();
    }

    private static TradingSessionSchedule Plan() => new(new[]
    {
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    [Fact]
    public void Engine_is_bound_to_one_contract_and_reports_it_with_the_profile()
    {
        var e = new Br0LiveEngine(Plan(), 0.25m, "MNQH7");
        e.Accepts("MNQH7").Should().BeTrue();
        e.Accepts("mnqh7").Should().BeTrue();
        e.Accepts("MNQZ6").Should().BeFalse();
        e.Accepts(null).Should().BeFalse();
        new Br0LiveEngine(Plan(), 0.25m).Accepts("MNQH7").Should().BeFalse();   // ohne Kontrakt nie handelsfähig
        e.Facts(Mon).ProfileContract.Should().Be("MNQH7");
    }

    [Fact]
    public void Saved_position_of_another_contract_is_never_adopted()
    {
        var log = new List<DemoEvent>();
        var c = new DemoOrderController(0.25m, 3, "sim-x", "MNQH7", "run-b", (_, _) => true, log.Add, _ => { });
        var rec = new OpenPositionRecord("br0-v1-x", "V1", "NewYork", "2026-12-11", true, 3, 21000m, 20990m, 21020m, "2026-12-14T16:55:00Z", "sim-x", "MNQZ6",
            "FOB:x:E", "FOB:x:S", "FOB:x:T", "run-a");
        c.Restore(rec, 0, Array.Empty<string>(), 0, Mon).Should().BeEmpty();
        c.Phase.Should().Be(DemoPhase.Halted);
        c.HaltReason.Should().Contain("MNQZ6").And.Contain("MNQH7").And.Contain("nicht übernommen");
        c.Position.Should().BeNull();
    }

    [Fact]
    public void Technical_test_end_is_reported_once_and_disarms()
    {
        var t = new DemoTechGuard();
        var arming = new DemoArming();
        var sim = new SimulatorFacts("Simulator", false, false, "SIM-1", true, true, true);
        arming.TryArm(sim, "SIM-1").Should().BeTrue();
        t.Started(DemoPhase.EntryPending).Should().BeTrue();
        t.EndNow(DemoPhase.Open).Should().BeFalse();
        t.EndNow(DemoPhase.Flat).Should().BeTrue();
        arming.Disarm("Technischer Test beendet");
        t.EndNow(DemoPhase.Flat).Should().BeFalse();   // genau einmal
        arming.Armed.Should().BeFalse();
        new DemoTechGuard().Started(DemoPhase.Flat).Should().BeFalse();   // abgelehnt → läuft nicht, sofort entschärfen
        var h = new DemoTechGuard(); h.Started(DemoPhase.Open); h.EndNow(DemoPhase.Halted).Should().BeTrue();
    }

    [Fact]
    public void Control_center_flags_continuous_chart_foreign_profile_and_mixed_recorder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "fob-roll-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var now = DateTimeOffset.UtcNow;
            string iso(DateTimeOffset x) => x.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            File.WriteAllText(Path.Combine(dir, "recorder-status.json"), JsonSerializer.Serialize(new { root = dir, mode = "live", instrument = "MNQ_endlos", live = new { written = 5 } }));
            var ticks = new TickDbService(dir).Get(now);
            var status = JsonSerializer.SerializeToElement(new
            {
                updatedUtc = iso(now), adapterVersion = "1.3.0", atasStrategyState = "Started", feed = new { connected = true }, tradesReceived = 5,
                account = new { ok = true, blockers = Array.Empty<string>(), kind = "Simulator", approvedSet = true },
                session = new { phase = "Open", current = "New York", next = "London", nextStartUtc = iso(now.AddHours(10)),
                    profile = new { ok = true, lower = 21000m, upper = 21001m, day = "2026-12-11", forSession = "New York", contract = "MNQZ6" } },
            });
            var inst = new DemoInstall(true, "x", "1.3.0", "abc", null, "installiert");
            DemoNow V(DemoChart ch) => new("nicht scharf", "h", "w", true, "vor 1 s", "lebt", "Feed lebt", false, false, Array.Empty<string>(), "s", "m", ch.Contract ?? "MNQ", "B/R0", "1", "1.3.0", "r",
                null, null, "j", inst, iso(now), iso(now), ch, new DemoToday(now.ToString("yyyy-MM-dd"), 0, 0, 0, 0, 0m));

            var cont = new DemoChart(false, new[] { "Kein Monatskontrakt: „MNQ“ (Endloskontrakt oder unbekannter Name). … Chart auf MNQH7 umstellen." }, "MNQ", 0.25m, 0.25m, 1m, "TimeFrame", "M1", "MNQ", 0.25m,
                null, "MNQH7", null);
            var a = DemoControlService.Build(V(cont), status, ticks, Array.Empty<DemoTradeRow>(), now, TimeZoneInfo.Utc);
            a.Checks.Single(x => x.Key == "contract").State.Should().Be("bad");
            a.Checks.Single(x => x.Key == "contract").Hint.Should().Contain("MNQH7").And.Contain("Endloskontrakt");
            a.Checks.Single(x => x.Key == "scale").State.Should().Be("ok");   // Kontraktfehler wird nicht als Scale-Fehler gemeldet
            a.Checks.Single(x => x.Key == "profile").State.Should().Be("bad");
            a.Checks.Single(x => x.Key == "recorder").State.Should().Be("warn");

            var front = new DemoChart(true, Array.Empty<string>(), "MNQH7", 0.25m, 0.25m, 1m, "TimeFrame", "M1", "MNQ", 0.25m, "MNQH7", "MNQH7", "MNQH7");
            var b = DemoControlService.Build(V(front), status, ticks, Array.Empty<DemoTradeRow>(), now, TimeZoneInfo.Utc);
            b.Checks.Single(x => x.Key == "contract").State.Should().Be("ok");
            b.Checks.Single(x => x.Key == "profile").Value.Should().Contain("MNQZ6").And.Contain("MNQH7");   // Z6-Profil wird für H7 NICHT verwendet
            b.Checks.Single(x => x.Key == "profile").State.Should().Be("bad");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void Journal_rows_carry_the_contract_of_their_run()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-roll-j-" + Guid.NewGuid().ToString("N"));
        try
        {
            var t0 = DateTimeOffset.UtcNow.AddMinutes(-3);
            foreach (var (run, code) in new[] { ("run-z", "MNQZ6"), ("run-h", "MNQH7") })
                using (var j = new DemoJournal(root, new DemoRunInfo { RunId = run, Contract = code }))
                    j.Write(new DemoEvent { T = DemoJson.Iso(t0), Mt = DemoJson.Iso(t0), Type = "signal", Sig = "br0-" + run, Kind = "V1", Session = "NewYork", Day = "2026-12-14", Side = "Long", Ref = 1, Stop = 0 });
            var rows = new DemoJournalService(root, root).Trades();
            rows.Single(r => r.RunId == "run-z").Contract.Should().Be("MNQZ6");
            rows.Single(r => r.RunId == "run-h").Contract.Should().Be("MNQH7");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }
}
