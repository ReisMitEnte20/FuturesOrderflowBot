using TradingBot.TickStore;

namespace TradingBot.Tests.AtasDemo;

/// <summary>Der ECHTE Rollkalender aus config/calendars/cme-equity-rolls.json (dieselbe Datei wie Adapter, Recorder, Dashboard, Startskript).</summary>
internal static class TestRolls
{
    public static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "TradingBot.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Repo nicht gefunden");
    }
    public static string Path_ => Path.Combine(RepoRoot(), "config", "calendars", "cme-equity-rolls.json");
    public static readonly RollCalendar Repo = RollCalendar.Parse(File.ReadAllText(Path_), "repo");
}
