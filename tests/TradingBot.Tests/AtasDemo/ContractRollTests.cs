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
    private static readonly InstrumentSpec Mnq = new("MNQ", 0.25m, 0.50m, TestRolls.Repo);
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

    private static readonly HashSet<DateOnly> UsHolidays2026_2027 = new()
    {
        // NYSE/CME-Börsenfeiertage (Aktienindex) 2023–2027 – nur zur Prüfung, dass kein Rolltermin auf einen Feiertag fällt
        new(2023, 1, 2), new(2023, 1, 16), new(2023, 2, 20), new(2023, 4, 7), new(2023, 5, 29), new(2023, 6, 19), new(2023, 7, 4), new(2023, 9, 4), new(2023, 11, 23), new(2023, 12, 25),
        new(2024, 1, 1), new(2024, 1, 15), new(2024, 2, 19), new(2024, 3, 29), new(2024, 5, 27), new(2024, 6, 19), new(2024, 7, 4), new(2024, 9, 2), new(2024, 11, 28), new(2024, 12, 25),
        new(2025, 1, 1), new(2025, 1, 9), new(2025, 1, 20), new(2025, 2, 17), new(2025, 4, 18), new(2025, 5, 26), new(2025, 6, 19), new(2025, 7, 4), new(2025, 9, 1), new(2025, 11, 27), new(2025, 12, 25),
        new(2026, 1, 1), new(2026, 1, 19), new(2026, 2, 16), new(2026, 4, 3), new(2026, 5, 25), new(2026, 6, 19), new(2026, 7, 3), new(2026, 9, 7), new(2026, 11, 26), new(2026, 12, 25),
        new(2027, 1, 1), new(2027, 1, 18), new(2027, 2, 15), new(2027, 3, 26), new(2027, 5, 31), new(2027, 6, 18), new(2027, 7, 5), new(2027, 9, 6), new(2027, 11, 25), new(2027, 12, 24),
    };

    [Fact]
    public void Repo_roll_calendar_covers_every_quarter_2026_2027_with_the_cme_monday_rule()
    {
        var cal = TestRolls.Repo;
        cal.Entries.Select(e => $"{e.Month}{e.Year}").Should().Equal("H2023", "M2023", "U2023", "Z2023", "H2024", "M2024", "U2024", "Z2024", "H2025", "M2025", "U2025", "Z2025", "H2026", "M2026", "U2026", "Z2026", "H2027", "M2027", "U2027", "Z2027");
        // Nutzerprüfung der offiziellen CME-Tabelle: Dezember 2026 rollt am Montag, 14.12.2026 (nicht am 10.12.)
        cal.Of(new FuturesContract("MNQ", 'Z', 2026))!.RollDate.Should().Be(D(2026, 12, 14));
        foreach (var e in cal.Entries)
        {
            var third = new FuturesContract("MNQ", e.Month, e.Year).Expiry;                  // dritter Freitag
            e.RollDate.Should().Be(third.AddDays(-4), $"{e.Month}{e.Year}: Montag vor dem dritten Freitag");
            e.RollDate.DayOfWeek.Should().Be(DayOfWeek.Monday);
            UsHolidays2026_2027.Should().NotContain(e.RollDate, $"{e.Month}{e.Year}: Rolltermin auf Feiertag");
            // letzter Handelstag = dritter Freitag, bei Feiertag der vorherige Börsentag
            var last = third; while (UsHolidays2026_2027.Contains(last)) last = last.AddDays(-1);
            e.LastTradeDate.Should().Be(last, $"{e.Month}{e.Year}: letzter Handelstag");
        }
        cal.Of(new FuturesContract("MNQ", 'M', 2026))!.LastTradeDate.Should().Be(D(2026, 6, 18));   // Juneteenth 19.06.2026
    }

    [Fact]
    public void Front_month_is_known_for_history_back_to_2023_and_fails_closed_before_the_first_roll()
    {
        var cal = TestRolls.Repo;
        cal.ValidFrom.Should().Be(D(2023, 3, 13));
        cal.Front("MNQ", D(2023, 3, 10)).Should().BeNull();                // vor dem ersten Rolltermin: Vorgänger unbekannt
        FuturesContract.Problem("MNQH3", "MNQ", D(2023, 3, 10), cal).Should().Contain("beginnt erst");
        cal.Front("MNQ", D(2023, 3, 13))!.Code.Should().Be("MNQM3");
        cal.Front("MNQ", D(2024, 6, 14))!.Code.Should().Be("MNQM4");      // Fr vor dem Roll 17.06.2024
        cal.Front("MNQ", D(2024, 6, 17))!.Code.Should().Be("MNQU4");
        cal.Front("MNQ", D(2025, 9, 15))!.Code.Should().Be("MNQZ5");      // U25-Roll 15.09.2025 (Sekundärquelle)
        cal.Front("MNQ", D(2025, 12, 12))!.Code.Should().Be("MNQZ5");
        cal.Front("MNQ", D(2025, 12, 15))!.Code.Should().Be("MNQH6");
        cal.Front("MNQ", D(2026, 1, 2))!.Code.Should().Be("MNQH6");       // erster Datentag des Datenbank-Primärzeitraums
    }

    [Fact]
    public void Front_month_follows_the_calendar_and_fails_closed_after_its_end()
    {
        var cal = TestRolls.Repo;
        cal.Front("MNQ", D(2026, 12, 11))!.Code.Should().Be("MNQZ6");    // Fr vor dem Roll: noch Z6
        cal.Front("MNQ", D(2026, 12, 14))!.Code.Should().Be("MNQH7");    // Rolltermin selbst: H7
        cal.Front("MNQ", D(2027, 3, 12))!.Code.Should().Be("MNQH7");
        cal.Front("MNQ", D(2027, 3, 15))!.Code.Should().Be("MNQM7");
        cal.Front("MNQ", D(2027, 12, 12))!.Code.Should().Be("MNQZ7");
        cal.Front("MNQ", D(2027, 12, 13)).Should().BeNull();               // hinter dem Kalender: kein Front → Sperre
        FuturesContract.Problem("MNQZ7", "MNQ", D(2027, 12, 13), cal).Should().Contain("Rollkalender endet");
        FuturesContract.Problem("MNQH7", "MNQ", D(2026, 12, 14), null).Should().Contain("Rollkalender fehlt");
        FuturesContract.Problem("MNQZ6", "MNQ", D(2026, 12, 11), cal).Should().BeNull();
        FuturesContract.Problem("MNQZ6", "MNQ", D(2026, 12, 14), cal).Should().Contain("seit dem CME-Rolltermin 14.12.2026");
    }

    [Fact]
    public void Adapter_recorder_backend_and_start_script_use_the_same_calendar_file()
    {
        var root = TestRolls.RepoRoot();
        File.ReadAllText(Path.Combine(root, "research", "atas-demo-strategy", "build.ps1")).Should().Contain(@"config\calendars\cme-equity-rolls.json");
        File.ReadAllText(Path.Combine(root, "research", "atas-tick-recorder", "build.ps1")).Should().Contain(@"config\calendars\cme-equity-rolls.json");
        File.ReadAllText(Path.Combine(root, "scripts", "start-trading-demo.ps1")).Should().Contain(@"config\calendars\cme-equity-rolls.json");
        DemoControlService.RollsPath(root).Should().Be(TestRolls.Path_);
        File.ReadAllText(Path.Combine(root, "config", "instruments", "mnq.example.json")).Should().NotContain("rollDaysBeforeExpiry");
        File.ReadAllText(Path.Combine(root, "src", "TradingBot.TickStore", "FuturesContract.cs")).Should().NotContain("rollDaysBeforeExpiry");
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
            var a = DemoControlService.Build(V(cont), status, ticks, Array.Empty<DemoTradeRow>(), now, TimeZoneInfo.Utc, TestRolls.Repo);
            a.Checks.Single(x => x.Key == "contract").State.Should().Be("bad");
            a.Checks.Single(x => x.Key == "contract").Hint.Should().Contain("MNQH7").And.Contain("Endloskontrakt");
            a.Checks.Single(x => x.Key == "scale").State.Should().Be("ok");   // Kontraktfehler wird nicht als Scale-Fehler gemeldet
            a.Checks.Single(x => x.Key == "profile").State.Should().Be("bad");
            a.Checks.Single(x => x.Key == "recorder").State.Should().Be("warn");

            var fc = TestRolls.Repo.Front("MNQ", new CmeCalendar().TradingDay(now.UtcDateTime))!.Code;   // Front laut Repo-Kalender (heute: MNQH7)
            var front = new DemoChart(true, Array.Empty<string>(), fc, 0.25m, 0.25m, 1m, "TimeFrame", "M1", "MNQ", 0.25m, fc, fc, fc);
            var b = DemoControlService.Build(V(front), status, ticks, Array.Empty<DemoTradeRow>(), now, TimeZoneInfo.Utc, TestRolls.Repo);
            b.Checks.Single(x => x.Key == "contract").State.Should().Be("ok");
            b.Checks.Single(x => x.Key == "profile").Value.Should().Contain("MNQZ6").And.Contain(fc);   // Z6-Profil wird für H7 NICHT verwendet
            var stale = front with { ExpectedContract = "MNQZ6" };                                       // Adapter mit altem Kalender installiert
            DemoControlService.Build(V(stale), status, ticks, Array.Empty<DemoTradeRow>(), now, TimeZoneInfo.Utc, TestRolls.Repo)
                .Checks.Single(x => x.Key == "contract").Hint.Should().Contain("neu bauen und installieren");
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
