using TradingBot.DevDashboard.Services.CommandCenter;
using TradingBot.Tests.AtasDemo;
using TradingBot.TickStore;
using Xunit;

namespace TradingBot.Tests.CommandCenter;

/// <summary>Recorder-Watchdog: ein steigender Zähler allein ist nie „Aufnahme ok“ (Fehlerbild Recorder 1.3.0, 22.12.2026).</summary>
public sealed class RecorderWatchdogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fob-wd-" + Guid.NewGuid().ToString("N")[..8]);
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 15, 0, 0, TimeSpan.Zero);
    private const string File1 = "live-20261222T140000000-abcdef.jsonl";
    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private void Status(DateTimeOffset now, long written, DateTimeOffset last) =>
        WriteText(Path.Combine(_root, "recorder-status.json"),
            $$$"""{"version":"1.3.x","updatedUtc":"{{{now:O}}}","frontContract":"MNQH7","live":{"enabled":true,"written":{{{written}}},"lastUtc":"{{{last:O}}}","file":"{{{File1}}}"}}""");

    private static void WriteText(string p, string s) { Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, s); }
    private string LivePath => Path.Combine(TickPaths.PartDir(_root, "MNQH7", new DateOnly(2026, 12, 22)), File1);
    private void Append(DateTimeOffset t, int n)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LivePath)!);
        File.AppendAllLines(LivePath, Enumerable.Range(0, n).Select(i => TickLine.Format(new Tick(t.UtcDateTime.AddMilliseconds(i), 27000m, 1, Aggressor.Buy))));
    }

    private RecorderWatchdog Dog(DateTimeOffset? adapterTrade) =>
        new(() => _root, new MarketHub(_root, TestRolls.RepoRoot()), _ => (adapterTrade, true));

    [Fact]
    public void Counter_rising_but_file_missing_is_an_error_not_a_recording()
    {
        var dog = Dog(T0);
        Status(T0, 1000, T0); dog.Tick(T0);
        Status(T0.AddSeconds(60), 5000, T0.AddSeconds(60));
        var v = dog.Tick(T0.AddSeconds(60));
        Assert.Equal("ok", v.Levels.Single(l => l.Id == "processed").State);     // Zähler steigt …
        Assert.Equal("error", v.Levels.Single(l => l.Id == "on-disk").State);   // … aber die Datei fehlt
        Assert.Equal("error", v.Overall);
        Assert.Contains("NICHT", v.Levels.Single(l => l.Id == "on-disk").Value);
    }

    [Fact]
    public void Visible_readable_growing_file_is_ok_for_the_recording_levels()
    {
        var dog = Dog(T0);
        Append(T0.AddSeconds(-1), 10); Status(T0, 10, T0); dog.Tick(T0);
        Append(T0.AddSeconds(59), 10); Status(T0.AddSeconds(60), 20, T0.AddSeconds(59));
        var v = dog.Tick(T0.AddSeconds(60));
        Assert.Equal("ok", v.Levels.Single(l => l.Id == "on-disk").State);
        Assert.Equal("ok", v.Levels.Single(l => l.Id == "readable").State);
        Assert.Equal("ok", v.Levels.Single(l => l.Id == "growing").State);
    }

    [Fact]
    public void Counter_rising_while_file_stays_the_same_size_is_flagged()
    {
        var dog = Dog(T0);
        Append(T0.AddSeconds(-1), 10); Status(T0, 10, T0); dog.Tick(T0);
        Status(T0.AddSeconds(60), 500, T0.AddSeconds(59));
        var v = dog.Tick(T0.AddSeconds(60));
        Assert.Equal("error", v.Levels.Single(l => l.Id == "growing").State);
        Assert.Contains("Zähler steigt, Datei NICHT", v.Levels.Single(l => l.Id == "growing").Value);
        Assert.NotEqual("ok", v.Overall);
    }

    [Fact]
    public void Quiet_market_is_idle_not_error()
    {
        var dog = Dog(T0.AddHours(-2));
        Append(T0.AddHours(-2), 3); Status(T0, 3, T0.AddHours(-2)); dog.Tick(T0);
        var v = dog.Tick(T0.AddSeconds(60));
        Assert.Equal("idle", v.Levels.Single(l => l.Id == "growing").State);
        Assert.NotEqual("ok", v.Overall);
    }

    [Fact]
    public void Missing_recorder_status_is_an_error()
    {
        var v = Dog(null).Tick(T0);
        Assert.Equal("error", v.Overall);
    }
}
