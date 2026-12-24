using FluentAssertions;
using TradingBot.DevDashboard.Services.DataCenter;
using Xunit;

namespace TradingBot.Tests.DataCenter;

public sealed class DataCenterServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dc_test_" + Guid.NewGuid().ToString("N"));
    private readonly string _state;

    public DataCenterServiceTests()
    {
        _state = Path.Combine(_root, "_state");
        Directory.CreateDirectory(Path.Combine(_root, "MNQ", "MNQZ6", "2026"));
        Directory.CreateDirectory(_state);
        File.WriteAllText(Path.Combine(_root, "catalog.json"), """
        {"schema":"fob-tickdb-1","days":[
          {"tradingDay":"2026-12-03","instrument":"MNQ","contract":"MNQZ6","status":"COMPLETE","statusReasons":[],"trades":600000,"volume":650000,"delta":120,
           "firstTradeUtc":"2026-12-02T23:00:00.1Z","lastTradeUtc":"2026-12-03T21:59:59Z","maxGapSeconds":12.5,"bytes":5000000,"dataSource":"atas_replay","replaySpeed":"100x","path":"MNQ/MNQZ6/2026/2026-12-03.parquet"},
          {"tradingDay":"2026-12-04","instrument":"MNQ","contract":"MNQZ6","status":"PARTIAL","statusReasons":["letzter Trade 900 s vor Sitzungsende"],"trades":400000,"bytes":3000000,"dataSource":"atas_replay","replaySpeed":"100x","path":"x"}
        ]}
        """);
        File.WriteAllText(Path.Combine(_root, "MNQ", "MNQZ6", "2026", "2026-12-03.manifest.json"), """{"tradingDay":"2026-12-03","status":"COMPLETE","trades":600000}""");
        File.WriteAllText(Path.Combine(_state, "download_state.json"), """
        {"updatedUtc":"2026-12-15T04:00:00Z","paused":null,"events":[{"utc":"2026-12-15T04:00:00Z","kind":"start","msg":"2026-12-04"}],
         "days":{
          "2026-12-03":{"status":"COMPLETE","kind":"REGULAR","contract":"MNQZ6","probeSeconds":1200},
          "2026-12-04":{"status":"DOWNLOADING","kind":"REGULAR","contract":"MNQZ6"},
          "2026-12-25":{"status":"MARKET_CLOSED","kind":"CLOSED","contract":"MNQH7"},
          "2026-12-07":{"status":"MISSING","kind":"REGULAR","contract":"MNQZ6","lastError":{"kind":"transient","why":"Laden/Recorder-Instanz"}}
         }}
        """);
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    [Fact]
    public void Merges_catalog_and_download_state_manifest_wins_except_running_day()
    {
        var v = new DataCenterService(_root, _state).Get(DateTimeOffset.Parse("2026-12-15T04:10:00Z"));
        v.Configured.Should().BeTrue();
        v.Days.Select(d => d.Day).Should().Equal("2026-12-03", "2026-12-04", "2026-12-07", "2026-12-25");
        v.Days.Single(d => d.Day == "2026-12-03").Status.Should().Be("COMPLETE");
        v.Days.Single(d => d.Day == "2026-12-04").Status.Should().Be("DOWNLOADING");      // läuft gerade
        v.Days.Single(d => d.Day == "2026-12-04").HasManifest.Should().BeTrue();
        v.Days.Single(d => d.Day == "2026-12-07").LastError.Should().Be("Laden/Recorder-Instanz");
        v.Days.Single(d => d.Day == "2026-12-25").Status.Should().Be("MARKET_CLOSED");
        v.ByStatus["COMPLETE"].Should().Be(1);
        v.TotalTrades.Should().Be(1_000_000);
        v.Download!.Running.Should().BeTrue();
        v.Download.CurrentDay.Should().Be("2026-12-04");
        v.Download.SecondsPerDayAvg.Should().Be(1200);
        v.Download.OpenDays.Should().Be(2);
    }

    [Fact]
    public void Separate_probe_state_folder_is_merged_and_its_running_day_shown_as_progress()
    {
        var probe = Path.Combine(_root, "_state_probe");
        Directory.CreateDirectory(probe);
        File.WriteAllText(Path.Combine(probe, "download_state.json"), """
        {"updatedUtc":"2026-12-22T23:05:00Z","paused":null,"events":[],
         "days":{"2026-01-05":{"status":"DOWNLOADING","kind":"REGULAR","contract":"MNQH6"}}}
        """);
        var v = new DataCenterService(_root).Get(DateTimeOffset.Parse("2026-12-22T23:10:00Z"));
        v.StateDirs.Should().HaveCount(2);
        v.Days.Single(d => d.Day == "2026-01-05").Status.Should().Be("DOWNLOADING");
        v.Days.Single(d => d.Day == "2026-12-03").Status.Should().Be("COMPLETE");
        v.Download!.Running.Should().BeTrue();
        v.Download.CurrentDay.Should().Be("2026-01-05");
        v.ForwardFrom.Should().Be("2026-12-14");
    }

    [Fact]
    public void Day_manifest_only_for_validated_names()
    {
        var s = new DataCenterService(_root, _state);
        s.Day("2026-12-03", "MNQZ6")!.Value.GetProperty("trades").GetInt64().Should().Be(600000);
        s.Day("2026-12-05", "MNQZ6").Should().BeNull();
        FluentActions.Invoking(() => s.Day("..\\..\\x", "MNQZ6")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => s.Day("2026-12-03", "../MNQ")).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Unconfigured_root_is_reported_not_guessed()
    {
        var v = new DataCenterService(null, null);
        // ohne FOB_TICKDB / fob-local.json „tickdbRoot“: nicht konfiguriert (auf Entwickler-PCs kann der Schlüssel gesetzt sein)
        if (Environment.GetEnvironmentVariable("FOB_TICKDB") is null && !v.Get(DateTimeOffset.UtcNow).Configured)
            v.Get(DateTimeOffset.UtcNow).Note.Should().Contain("nicht konfiguriert");
    }

    [Fact]
    public void Genesis_statuses_count_as_complete_and_continuous_contract_is_accepted()
    {
        var root = Path.Combine(Path.GetTempPath(), "dc_gen_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "MNQ", "MNQ.CONT", "2023"));
            File.WriteAllText(Path.Combine(root, "catalog.json"), """
            {"schema":"fob-tickdb-2","days":[
              {"tradingDay":"2023-01-03","contract":"MNQ.CONT","status":"COMPLETE_SINGLE_SOURCE","trades":900000,"bytes":10},
              {"tradingDay":"2023-01-04","contract":"MNQ.CONT","status":"COMPLETE_THIN_MARKET","trades":1000,"bytes":1},
              {"tradingDay":"2023-01-05","contract":"MNQ.CONT","status":"PARTIAL","trades":500,"bytes":1},
              {"tradingDay":"2023-01-06","contract":"MNQ.CONT","status":"SOURCE_INVALID","trades":0,"bytes":0}
            ]}
            """);
            File.WriteAllText(Path.Combine(root, "MNQ", "MNQ.CONT", "2023", "2023-01-03.manifest.json"), """{"tradingDay":"2023-01-03","trades":900000}""");
            var state = Path.Combine(root, "_state");
            Directory.CreateDirectory(state);
            File.WriteAllText(Path.Combine(state, "download_state.json"), """
            {"updatedUtc":"2026-12-20T00:00:00Z","days":{
              "2023-01-03":{"status":"COMPLETE_SINGLE_SOURCE","probeSeconds":60},
              "2023-01-05":{"status":"PARTIAL"},
              "2023-01-09":{"status":"MISSING"}}}
            """);
            var s = new DataCenterService(root, state);
            var v = s.Get(DateTimeOffset.Parse("2026-12-20T01:00:00Z"));
            v.ByStatus["COMPLETE_SINGLE_SOURCE"].Should().Be(1);
            v.ByStatus["COMPLETE_THIN_MARKET"].Should().Be(1);
            v.ByStatus["SOURCE_INVALID"].Should().Be(1);
            v.CompleteDays.Should().Be(2);
            v.Download!.OpenDays.Should().Be(2);                 // PARTIAL + MISSING, COMPLETE_* zählt als erledigt
            v.Download.SecondsPerDayAvg.Should().Be(60);
            s.Day("2023-01-03", "MNQ.CONT")!.Value.GetProperty("trades").GetInt64().Should().Be(900000);
            FluentActions.Invoking(() => s.Day("2023-01-03", "MNQ.CONT/..")).Should().Throw<ArgumentException>();
            FluentActions.Invoking(() => s.Day("2023-01-03", "..CONT")).Should().Throw<ArgumentException>();
            DataCenterService.IsComplete("COMPLETE").Should().BeTrue();
            DataCenterService.IsComplete("CONTRACT_UNCERTAIN").Should().BeFalse();
            DataCenterService.NormalizeSource("REPLAY").Should().Be("replay");
            DataCenterService.NormalizeSource(null).Should().Be("genesis");
            DataCenterService.NormalizeSource("../x").Should().Be("genesis");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }
}
