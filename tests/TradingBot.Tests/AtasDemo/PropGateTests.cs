using FluentAssertions;
using TradingBot.AtasDemo;
using TradingBot.DevDashboard.Services.Demo;
using Xunit;

namespace TradingBot.Tests.AtasDemo;

/// <summary>Gate T (docs/PROP_READINESS_GATES.md) aus einem künstlichen Journal – kein Markt, kein Strategie-Trade, keine Orders.</summary>
public class PropGateTests
{
    private static string Repo(string root)
    {
        var repo = Path.Combine(root, "repo");
        Directory.CreateDirectory(Path.Combine(repo, "config", "instruments"));
        File.WriteAllText(Path.Combine(repo, "config", "instruments", "mnq.example.json"), "{\"pointValue\": 2.0, \"tickSize\": 0.25}");
        return repo;
    }

    /// <summary>Ein Lauf mit einem sauberen Long-Trade: scharf, Einstieg, Stop+Ziel nach 1 s, Ziel-Fill, Modell-Fill.</summary>
    private static void Trade(string jroot, DateTimeOffset t0, string contract = "MNQH7", double protectAfterS = 1, bool tech = false, decimal demoEntry = 21000.25m,
        bool reject = false, double exitAfterS = 600)
    {
        string run = "run-" + t0.ToString("yyyyMMddHHmm") + (tech ? "-tech" : "");
        string sig = (tech ? "TECH-" : "br0-v1-newyork-") + t0.ToString("yyyyMMddHHmm");
        using (var j = new DemoJournal(jroot, new DemoRunInfo { RunId = run, Contract = contract }))
        {
            string I(double s) => DemoJson.Iso(t0.AddSeconds(s));
            j.Write(new DemoEvent { T = I(-60), Type = "gate", Text = "Orders erlaubt", Blockers = Array.Empty<string>() });
            j.Write(new DemoEvent { T = I(0), Mt = I(0), Type = "signal", Sig = sig, Kind = tech ? "TECH-TEST" : "V1", Session = "NewYork", Day = t0.ToString("yyyy-MM-dd"), Side = "Long", Ref = 21000m, Stop = 20990m });
            j.Write(new DemoEvent { T = I(1), Type = "entry-send", Sig = sig, Qty = 3 });
            j.Write(new DemoEvent { T = I(2), Mt = I(2), Type = "fill", Sig = sig, FillKind = FillKinds.AtasDemo, Tag = sig + ":E", Qty = 3, Px = demoEntry });
            j.Write(new DemoEvent { T = I(2 + protectAfterS), Type = "protect-send", Sig = sig, Qty = 3, Stop = 20990m, Target = 21020m });
            j.Write(new DemoEvent { T = I(600), Mt = I(600), Type = "fill", Sig = sig, FillKind = FillKinds.AtasDemo, Tag = sig + ":T", Qty = 3, Px = 21020.75m });
            j.Write(new DemoEvent { T = I(exitAfterS), Type = "exit", Sig = sig, Reason = "Ziel" });
            j.Write(new DemoEvent { T = I(60), Mt = I(0), Type = "model-fill", Sig = sig, FillKind = FillKinds.Model, Qty = 3, Px = 21000.25m, Side = "Long" });
            j.Write(new DemoEvent { T = I(600), Mt = I(600), Type = "model-exit", Sig = sig, FillKind = FillKinds.Model, Qty = 3, Px = 21020.75m, Reason = "TakeProfit", Side = "Long" });
            if (reject) j.Write(new DemoEvent { T = I(700), Type = "order-reject", Sig = sig, Reason = "Testablehnung" });
        }
        if (tech) File.WriteAllText(Path.Combine(jroot, "runs", run, "TECHNICAL-TEST"), "");
    }

    private static IEnumerable<DateTimeOffset> Weekdays(int n)
    {
        var d = new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);   // 10:00 ET
        for (int k = 0; k < n; d = d.AddDays(1))
            if (d.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday) { yield return d; k++; }
    }

    private static PropGateStatus Eval(string root, string jroot)
    {
        var repo = Path.Combine(root, "repo");
        var rows = new DemoJournalService(repo, jroot).Trades(false);
        return PropGateService.EvaluateGateT(jroot, rows, PropGateService.TickSize(repo), TestRolls.Repo, new DateTimeOffset(2027, 1, 15, 22, 0, 0, TimeSpan.Zero),
            PropGateService.SessionEnds(TestRolls.RepoRoot()));
    }

    [Fact]
    public void Arming_by_the_technical_test_in_a_normal_run_is_not_an_armed_day()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-gate-tech-" + Guid.NewGuid().ToString("N"));
        var jroot = Path.Combine(root, "journal"); Repo(root);
        try
        {
            // Wie der echte Adapter: Test im normalen Lauf, OHNE TECHNICAL-TEST-Markierung.
            var t0 = new DateTimeOffset(2026, 12, 21, 7, 30, 0, TimeSpan.Zero);
            using (var j = new DemoJournal(jroot, new DemoRunInfo { RunId = "run-normal-tech", Contract = "MNQH7" }))
            {
                string I(double s) => DemoJson.Iso(t0.AddSeconds(s));
                j.Write(new DemoEvent { T = I(0), Type = "armed", Text = "Neue Einstiege erlaubt" });
                j.Write(new DemoEvent { T = I(0.1), Type = "tech-test", Text = "Technischer Test gestartet" });
                j.Write(new DemoEvent { T = I(4), Type = "gate", Text = "Orders erlaubt", Blockers = Array.Empty<string>() });
                j.Write(new DemoEvent { T = I(600), Type = "tech-test-end", Text = "Technischer Test beendet" });
                j.Write(new DemoEvent { T = I(604), Type = "gate", Text = "gesperrt", Blockers = new[] { "Nicht scharf" } });
                j.Write(new DemoEvent { T = I(3600), Type = "gate", Text = "Orders erlaubt", Blockers = Array.Empty<string>() });   // echtes Scharfschalten später
            }
            var c = Eval(root, jroot).Checks.Single(x => x.Key == "T1");
            c.Value.Should().Be("1 / 10");
            PropGateService.TechWindows(new[] { ("r", new DemoEvent { T = DemoJson.Iso(t0), Type = "tech-test-refused" }) })
                .Should().ContainSingle().Which.To.Should().Be(t0.AddSeconds(30));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    private static TradingBot.Application.Sessions.TradingSessionSchedule LnNy() => new(new[]
    {
        new TradingBot.Application.Sessions.SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new TradingBot.Application.Sessions.SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    /// <summary>21.12.2026 wie heute: London erst ab 09:09:47 scharf, NY mit 104 s Lücke (ATAS-Neustart) → Tag zählt NICHT (London unvollständig).
    /// 22.12.: beide Sessions voll, NY mit derselben kurzen Lücke → zählt (≥ 95 %).</summary>
    [Fact]
    public void Armed_day_counts_only_with_monitored_coverage_of_every_session()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-gate-cov-" + Guid.NewGuid().ToString("N"));
        var jroot = Path.Combine(root, "journal"); Repo(root);
        try
        {
            DateTimeOffset U(int d, int h, int m, int s = 0) => new(2026, 12, d, h, m, s, TimeSpan.Zero);
            void Run(string id, params (DateTimeOffset T, string Type, string? Text)[] ev)
            {
                using var j = new DemoJournal(jroot, new DemoRunInfo { RunId = id, Contract = "MNQH7" });
                foreach (var (t, ty, tx) in ev) j.Write(new DemoEvent { T = DemoJson.Iso(t), Type = ty, Text = tx, Blockers = Array.Empty<string>() });
            }
            Run("run-a", (U(21, 9, 9, 47), "gate", "Orders erlaubt"), (U(21, 14, 54, 41), "atas-stop", null), (U(21, 14, 54, 41), "run-end", null));
            Run("run-b", (U(21, 14, 56, 25), "gate", "Orders erlaubt"), (U(21, 18, 0), "gate", "gesperrt"));
            Run("run-c", (U(22, 7, 55), "gate", "Orders erlaubt"), (U(22, 14, 54, 41), "atas-stop", null));
            Run("run-d", (U(22, 14, 56, 25), "gate", "Orders erlaubt"), (U(22, 18, 0), "gate", "gesperrt"));
            var now = new DateTimeOffset(2026, 12, 23, 6, 0, 0, TimeSpan.Zero);
            var g = PropGateService.EvaluateGateT(jroot, Array.Empty<DemoTradeRow>(), 0.25m, TestRolls.Repo, now, null, LnNy());
            var t1 = g.Checks.Single(c => c.Key == "T1");
            t1.Value.Should().Be("1 / 10 (1 unvollständig)");
            t1.Details.Should().Contain(x => x.StartsWith("2026-12-21: zählt nicht") && x.Contains("08:00:00–09:09:47") && x.Contains("14:54:41–14:56:25"));
            t1.Details.Should().Contain(x => x.StartsWith("2026-12-22: zählt"));

            var iv = PropGateService.AllowedIntervals(jroot, new[] { ("x", new DemoEvent { T = DemoJson.Iso(U(21, 9, 0)), Type = "gate", Text = "Orders erlaubt" }),
                ("x", new DemoEvent { T = DemoJson.Iso(U(21, 9, 30)), Type = "tech-test" }) }, new List<(string, DateTimeOffset, DateTimeOffset)> { ("x", U(21, 9, 10), U(21, 9, 20)) }, ("x", U(21, 10, 0)));
            iv.Should().HaveCount(2);                                                                   // Lauf meldet noch → bis „jetzt“, Testfenster ausgeschnitten
            PropGateService.Coverage(iv, U(21, 9, 0), U(21, 10, 0), now).Share.Should().BeApproximately(50.0 / 60, 1e-9);
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void Ten_clean_forward_days_pass_gate_T()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-gate-ok-" + Guid.NewGuid().ToString("N"));
        var jroot = Path.Combine(root, "journal"); Repo(root);
        try
        {
            foreach (var d in Weekdays(10)) Trade(jroot, d, demoEntry: 21000.5m);
            var g = Eval(root, jroot);
            g.Checks.Where(c => c.State != "ok").Select(c => $"{c.Key}:{c.Value}").Should().BeEmpty();
            g.Overall.Should().Be("bestanden");
            g.Checks.Single(c => c.Key == "T7").Value.Should().StartWith("1.00 Ticks");
            g.Headline.Should().Contain("ausdrückliche Entscheidung");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void Pre_forward_and_technical_runs_do_not_count_and_violations_are_named()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-gate-bad-" + Guid.NewGuid().ToString("N"));
        var jroot = Path.Combine(root, "journal"); Repo(root);
        try
        {
            Trade(jroot, new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.Zero), contract: "MNQZ6");   // vor Forward-Start
            Trade(jroot, new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero), tech: true);          // technischer Test
            var days = Weekdays(4).ToList();
            Trade(jroot, days[0]);
            Trade(jroot, days[1], contract: "MNQZ6");                                                     // falscher Kontrakt nach dem Roll
            Trade(jroot, days[2], protectAfterS: 30, reject: true);                                       // Stop/Ziel zu spät, Ablehnung
            Trade(jroot, days[3], exitAfterS: 2.5 * 3600);                                                // NY-Ausstieg 12:30 ET – nach Sessionende 12:00
            var g = Eval(root, jroot);
            g.Overall.Should().Be("verletzt");
            var c = g.Checks.ToDictionary(x => x.Key);
            c["T1"].Value.Should().Be("4 / 10");
            c["T1"].State.Should().Be("offen");
            c["T2"].Value.Should().Be("4 / 8");
            c["T3"].State.Should().Be("verletzt");
            c["T3"].Details.Should().ContainSingle().Which.Should().Contain("30 s");
            c["T5"].State.Should().Be("verletzt");
            c["T5"].Details.Should().ContainSingle().Which.Should().Contain("MNQZ6 statt MNQH7");
            c["T8"].State.Should().Be("verletzt");
            c["T4"].State.Should().Be("verletzt");
            c["T4"].Details.Should().ContainSingle().Which.Should().Contain("12:30").And.Contain("NewYork 12:00");
            c["T6"].State.Should().Be("ok");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public void Empty_journal_is_open_not_passed()
    {
        var root = Path.Combine(Path.GetTempPath(), "fob-gate-empty-" + Guid.NewGuid().ToString("N"));
        Repo(root);
        try
        {
            var g = Eval(root, Path.Combine(root, "journal"));
            g.Overall.Should().Be("offen");
            g.Checks.Should().HaveCount(8);
            g.Checks.Should().NotContain(x => x.State == "verletzt");
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }
}
