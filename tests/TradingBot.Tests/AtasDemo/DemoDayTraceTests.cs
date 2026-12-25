using System.Globalization;
using System.Text;
using FluentAssertions;
using TradingBot.Application.Sessions;
using TradingBot.DevDashboard.Services.Demo;
using Xunit;
using Xunit.Abstractions;

namespace TradingBot.Tests.AtasDemo;

/// <summary>Tagesprotokoll des Demo-Bots: nachgerechnet aus Journal-Kerzen, auch ohne Trade nachvollziehbar. Künstliche Testdaten, kein Markt.</summary>
public sealed class DemoDayTraceTests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fob-trace-" + Guid.NewGuid().ToString("N"));
    public DemoDayTraceTests(ITestOutputHelper output) { _out = output; Directory.CreateDirectory(_dir); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static TradingSessionSchedule Plan() => new(new[]
    {
        new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    private static string Bar(DateTimeOffset t, decimal o, decimal h, decimal l, decimal c, decimal pocPrice, decimal pocVol)
    {
        string N(decimal x) => x.ToString("0.00", CultureInfo.InvariantCulture);
        return $"{{\"t\":\"{t.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff'Z'}\",\"o\":{N(o)},\"h\":{N(h)},\"l\":{N(l)},\"c\":{N(c)},\"v\":{N(pocVol + 20)},\"live\":false,"
             + $"\"fp\":[[{N(l)},5,5],[{N(pocPrice)},{N(pocVol / 2)},{N(pocVol / 2)}],[{N(h)},5,5]]}}";
    }

    /// <summary>Fr 18.12. New York um 100 (POC 100), Mo 21.12. London ruhig um 200 innerhalb der Eröffnungsrange.</summary>
    private string WriteRun()
    {
        var run = Path.Combine(_dir, "runs", "run-20261221-075500-abcdef");
        Directory.CreateDirectory(run);
        var sb = new StringBuilder();
        var ny = new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeSpan.Zero);
        for (int m = 0; m < 150; m++) sb.AppendLine(Bar(ny.AddMinutes(m), 100m, 101m, 99m, 100m, 100m, 400));
        var lo = new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);
        for (int m = 0; m < 180; m++)
        {
            decimal h = m < 15 ? 201m : 200.5m, l = m < 15 ? 199m : 199.5m;   // nach der Range nur innerhalb → keine Aktivierung
            sb.AppendLine(Bar(lo.AddMinutes(m), 200m, h, l, 200m, 200m, 100));
        }
        File.WriteAllText(Path.Combine(run, "bars.jsonl"), sb.ToString());
        File.WriteAllText(Path.Combine(run, "events.jsonl"), "");
        File.WriteAllText(Path.Combine(run, "run.json"), "{\"runId\":\"run-20261221-075500-abcdef\",\"contract\":\"MNQH7\"}");
        return run;
    }

    [Fact]
    public void Parse_bar_takes_footprint_levels_and_sums_bid_and_ask()
    {
        var (bar, fp) = DemoDayTraceService.ParseBar("{\"t\":\"2026-12-21T08:00:00.000Z\",\"o\":1,\"h\":2,\"l\":0.5,\"c\":1.5,\"v\":30,\"live\":true,\"fp\":[[1.00,4,6],[1.25,10,10]]}");
        bar.OpenTime.Should().Be(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero));
        bar.CloseTime.Should().Be(bar.OpenTime.AddMinutes(1));
        fp!.Levels.Should().HaveCount(2);
        fp.Bid.Should().Be(14); fp.Ask.Should().Be(16); fp.Delta.Should().Be(2);
        DemoDayTraceService.ParseBar("{\"t\":\"2026-12-21T08:00:00.000Z\",\"o\":1,\"h\":2,\"l\":0.5,\"c\":1.5,\"v\":30,\"live\":true}").Fp.Should().BeNull();
    }

    [Fact]
    public void Day_without_trade_explains_both_setups_with_levels_and_reasons()
    {
        WriteRun();
        var svc = new DemoDayTraceService(new DemoJournalService(_dir, _dir), Plan(), 0.25m);
        var now = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);   // London beendet, NY noch nicht begonnen
        var t = svc.Trace(now, "2026-12-21");

        t.RunId.Should().Be("run-20261221-075500-abcdef");
        t.Contract.Should().Be("MNQH7");
        var lon = t.Sessions.Single(s => s.Key == "London");
        lon.Phase.Should().Be("beendet");
        lon.Bars.Should().Be(180); lon.Coverage.Should().StartWith("lückenlos");
        lon.PocLower.Should().NotBeNull();
        lon.PocLower!.Value.Should().BeLessThan(101m);
        var v1 = lon.Setups.Single(s => s.Kind == "V1");
        v1.State.Should().Be("kein Signal");
        v1.Summary.Should().Contain("Zone nicht erreicht");
        v1.Steps.Should().Contain(s => s.Label == "Preis an der Zone" && s.State == DemoDayTraceService.NotMet);
        var oip = lon.Setups.Single(s => s.Kind == "OIP-P");
        oip.State.Should().Be("kein Signal");
        oip.Steps[0].State.Should().Be(DemoDayTraceService.Met);       // Range bekannt
        oip.Steps[0].Text.Should().Contain("Hoch 201").And.Contain("Tief 199");
        oip.Summary.Should().Contain("keine Aktivierung");
        lon.Verdict.Should().StartWith("Kein Trade.");
        lon.Recomputed.Should().BeEmpty();                                 // Nachrechnung: kein Signal – stimmt mit leerem Journal überein

        var ny = t.Sessions.Single(s => s.Key == "NewYork");
        ny.Phase.Should().Be("geplant");
        ny.PocLower.Should().Be(lon.PocLower);                              // derselbe NY-Vortags-POC gilt für beide Sessions des Tages
        ny.Setups.Single(s => s.Kind == "V1").Triggers.Should().HaveCount(2);
        t.NextTrade.Should().Contain("New York").And.Contain("14:30");
    }

    [Fact]
    public void Running_session_waits_and_names_trigger_prices_instead_of_a_data_gap()
    {
        WriteRun();
        var svc = new DemoDayTraceService(new DemoJournalService(_dir, _dir), Plan(), 0.25m);
        var now = new DateTimeOffset(2026, 12, 21, 8, 30, 0, TimeSpan.Zero);
        // Journal enthält Kerzen bis 10:59 – für „jetzt = 08:30“ zählt die Engine aber alle; daher eigenen Lauf mit Kerzen nur bis 08:29 anlegen.
        var run = Directory.GetDirectories(Path.Combine(_dir, "runs")).Single();
        var lines = File.ReadAllLines(Path.Combine(run, "bars.jsonl")).Where(l => string.CompareOrdinal(l[6..30], "2026-12-21T08:30:00.000Z") < 0).ToArray();
        File.WriteAllLines(Path.Combine(run, "bars.jsonl"), lines);
        var lon = svc.Trace(now, "2026-12-21").Sessions.Single(s => s.Key == "London");
        lon.Phase.Should().Be("läuft");
        var oip = lon.Setups.Single(s => s.Kind == "OIP-P");
        oip.State.Should().Be("wartet");
        oip.Triggers.Select(x => x.Price).Should().BeEquivalentTo(new[] { 201m, 199m });
        lon.Setups.Single(s => s.Kind == "V1").State.Should().Be("wartet");
    }

    /// <summary>Nur lokal: echtes Journal lesend nachrechnen (FOB_TRACE_REAL=1). Schreibt nichts.</summary>
    [Fact]
    public void Real_journal_smoke_read_only()
    {
        if (Environment.GetEnvironmentVariable("FOB_TRACE_REAL") != "1") return;
        var repo = Environment.GetEnvironmentVariable("FOB_TRACE_REPO")!;
        var schedule = TradingBot.DevDashboard.Services.Sessions.SessionScheduleFile.Load(repo).File.Schedule();
        var svc = new DemoDayTraceService(new DemoJournalService(repo), schedule);
        var t = svc.Trace(DateTimeOffset.UtcNow, Environment.GetEnvironmentVariable("FOB_TRACE_DAY"));
        _out.WriteLine(System.Text.Json.JsonSerializer.Serialize(t, new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
}
