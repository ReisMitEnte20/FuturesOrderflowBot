using System.IO.Compression;
using System.Text;
using TradingBot.DevDashboard.Services.CommandCenter;
using TradingBot.Tests.AtasDemo;
using TradingBot.TickStore;
using Xunit;

namespace TradingBot.Tests.CommandCenter;

/// <summary>Gemeinsame Marktdaten (MarketHub): Tagesdatei + wachsende Live-Teile, Duplikate, Lücken, Kerzen. Nur temporäre Dateien.</summary>
public sealed class MarketHubTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fob-hub-" + Guid.NewGuid().ToString("N")[..8]);
    private static readonly DateOnly Day = new(2026, 12, 22);
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 15, 0, 0, TimeSpan.Zero);
    private const string C = "MNQH7";
    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static DateTime U(int h, int m, int s = 0, int ms = 0) => new(2026, 12, 22, h, m, s, ms, DateTimeKind.Utc);
    private static Tick T(DateTime t, decimal p, decimal q = 1, Aggressor a = Aggressor.Buy) => new(t, p, q, a);

    private void WriteDay(params Tick[] ticks)
    {
        var f = TickPaths.DayFile(_root, C, Day);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        using var fs = File.Create(f);
        using var gz = new GZipStream(fs, CompressionLevel.Fastest);
        using var w = new StreamWriter(gz, new UTF8Encoding(false));
        foreach (var t in ticks) w.WriteLine(TickLine.Format(t));
    }

    private string Part(string name)
    {
        var d = TickPaths.PartDir(_root, C, Day);
        Directory.CreateDirectory(d);
        return Path.Combine(d, name);
    }

    private MarketHub Hub() => new(_root, TestRolls.RepoRoot());

    [Fact]
    public void Rewritten_day_file_after_recorder_backfill_is_reloaded_so_backfilled_minutes_appear()
    {
        WriteDay(T(U(14, 30, 1), 100), T(U(14, 30, 2), 101));
        var f = TickPaths.DayFile(_root, C, Day);
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddMinutes(-10));
        File.WriteAllLines(Part("live-a.jsonl"), new[] { TickLine.Format(T(U(14, 40, 0), 110)) });
        var hub = Hub();
        hub.Poll(Now);
        Assert.Equal(3, hub.Get(Now).Seq);

        // Recorder hat nach dem Nachladen 14:31–14:39 in die Tagesdatei zusammengeführt (Live-Teil bleibt offen und wächst)
        WriteDay(T(U(14, 30, 1), 100), T(U(14, 30, 2), 101), T(U(14, 33, 0), 104), T(U(14, 36, 0), 107), T(U(14, 40, 0), 110));
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(-5));
        hub.Poll(Now);
        var st = hub.Get(Now);
        Assert.Equal(5, st.Seq);                                         // neu aufgebaut: 14:33 und 14:36 sind jetzt da, 14:40 nicht doppelt
        Assert.Contains(hub.BarsSnapshot(), b => b.T == new DateTimeOffset(U(14, 33, 0)).ToUnixTimeSeconds());
    }

    [Fact]
    public void Day_file_being_written_right_now_is_not_reloaded_yet()
    {
        WriteDay(T(U(14, 30, 1), 100));
        var f = TickPaths.DayFile(_root, C, Day);
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddMinutes(-10));
        var hub = Hub();
        hub.Poll(Now);
        WriteDay(T(U(14, 30, 1), 100), T(U(14, 33, 0), 104));
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow);                    // gerade geschrieben → erst nach 2 s Ruhe neu laden
        hub.Poll(Now);
        Assert.Equal(1, hub.Get(Now).Seq);
    }

    [Fact]
    public void Day_file_then_overlapping_live_part_drops_duplicates_and_builds_minutes()
    {
        WriteDay(T(U(14, 30, 1), 100), T(U(14, 30, 2), 101, 2, Aggressor.Sell), T(U(14, 31, 5), 102));
        // Live-Teil wiederholt die letzten beiden Ticks (Neustart-Überlappung) und setzt fort
        File.WriteAllLines(Part("live-a.jsonl"), new[] { T(U(14, 30, 2), 101, 2, Aggressor.Sell), T(U(14, 31, 5), 102), T(U(14, 32, 0), 103) }.Select(t => TickLine.Format(t)));
        var hub = Hub();
        hub.Poll(Now);
        var st = hub.Get(Now);
        Assert.Equal(C, st.Contract);
        Assert.Equal(4, st.Seq);
        Assert.Equal(2, st.Duplicates);
        var bars = hub.BarsSnapshot();
        Assert.Equal(2, bars.Count);                                   // 14:30 und 14:31 geschlossen, 14:32 bildet sich
        Assert.Equal(100m, bars[0].O); Assert.Equal(101m, bars[0].C); Assert.Equal(3m, bars[0].V);
        Assert.Equal(1m - 2m, bars[0].Delta);
        Assert.Equal(103m, hub.Forming()!.C);
        Assert.Equal(103m, st.Last);
    }

    [Fact]
    public void Growing_live_part_is_read_incrementally_and_a_half_written_line_waits()
    {
        var p = Part("live-b.jsonl");
        File.WriteAllText(p, TickLine.Format(T(U(14, 30, 1), 100)) + "\n" + TickLine.Format(T(U(14, 30, 2), 100.25m))[..10]);
        var hub = Hub();
        hub.Poll(Now);
        Assert.Equal(1, hub.Get(Now).Seq);                             // halbe Zeile noch nicht übernommen
        File.AppendAllText(p, TickLine.Format(T(U(14, 30, 2), 100.25m))[10..] + "\n");
        hub.Poll(Now);
        var st = hub.Get(Now);
        Assert.Equal(2, st.Seq);
        Assert.Equal(0, st.BadLines);
        Assert.Equal(100.25m, st.Last);
    }

    [Fact]
    public void Gap_over_60_seconds_is_reported_and_identical_trades_in_one_file_are_kept()
    {
        File.WriteAllLines(Part("live-c.jsonl"), new[] { T(U(14, 30, 1), 100), T(U(14, 30, 1), 100), T(U(14, 32, 30), 100.5m) }.Select(t => TickLine.Format(t)));
        var hub = Hub();
        hub.Poll(Now);
        var st = hub.Get(Now);
        Assert.Equal(3, st.Seq);                                       // zwei gleiche echte Trades in einer Datei bleiben
        Assert.Equal(0, st.Duplicates);
        var g = Assert.Single(st.Gaps);
        Assert.Equal(149, (g.To - g.From).TotalSeconds);
    }

    [Fact]
    public void Part_deleted_by_recorder_merge_does_not_break_the_reader()
    {
        var p = Part("live-d.jsonl");
        File.WriteAllLines(p, new[] { TickLine.Format(T(U(14, 30, 1), 100)) });
        var hub = Hub();
        hub.Poll(Now);
        File.Delete(p);
        hub.Poll(Now);
        var st = hub.Get(Now);
        Assert.Null(st.Error);
        Assert.Equal(1, st.Seq);
    }

    [Fact]
    public void No_data_is_an_explicit_error_not_silence()
    {
        var hub = Hub();
        hub.Poll(Now);
        var st = hub.Get(Now);
        Assert.Equal(0, st.Seq);
        Assert.Contains("Noch keine Ticks", st.Error);
    }

    [Fact]
    public void Shadow_follows_the_hub_and_reports_conditions_without_probabilities()
    {
        File.WriteAllLines(Part("live-e.jsonl"), Enumerable.Range(0, 30).Select(i => TickLine.Format(T(U(14, 30).AddSeconds(i * 10), 100 + i * .25m))));
        var hub = Hub();
        var shadow = new PulseGuardShadow(hub, () => _root);
        hub.Poll(Now);
        var v = shadow.Read(Now);
        Assert.Equal(C, v.Contract);
        Assert.Equal("2026-12-22", v.Day);
        Assert.NotEmpty(v.Conditions);
        Assert.Contains(v.Conditions, c => c.Id == "profile.poc" && c.State == "FAILED");    // kein Vortagsprofil → kein POC → keine Einstiege
        Assert.Empty(v.Trades);
        Assert.DoesNotContain(v.Conditions, c => (c.Actual ?? "").Contains('%') || (c.Reason ?? "").Contains("Wahrscheinlich"));
    }
}
