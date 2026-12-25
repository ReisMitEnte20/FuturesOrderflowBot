using TradingBot.TickStore;
using Xunit;

namespace TradingBot.Tests.TickStore;

public sealed class TickStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fob-ticks-" + Guid.NewGuid().ToString("N"));
    private readonly CmeCalendar _cal = new();
    private static readonly DateOnly Day = new(2026, 12, 15); // Di; Session Mo 18:00 ET (23:00 UTC) – Di 17:00 ET (22:00 UTC)

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static DateTime U(int d, int h, int m, int s = 0, int ms = 0) => new(2026, 12, d, h, m, s, ms, DateTimeKind.Utc);
    private static Tick T(DateTime t, decimal p, decimal q = 1, Aggressor a = Aggressor.Buy) => new(t, p, q, a);

    [Fact]
    public void Trading_day_and_segments_follow_new_york_time_including_daylight_saving()
    {
        Assert.Equal(new DateOnly(2026, 12, 15), _cal.TradingDay(U(14, 23, 30)));   // Mo 18:30 ET → Di
        Assert.Equal(new DateOnly(2026, 12, 14), _cal.TradingDay(U(13, 23, 0)));    // So 18:00 ET → Mo
        Assert.True(_cal.IsClosed(U(11, 22, 30)));                                   // Fr 17:30 ET
        Assert.True(_cal.IsClosed(U(15, 22, 30)));                                   // Di 17:30 ET Pause
        Assert.False(_cal.IsClosed(U(15, 23, 5)));
        Assert.Equal("London", _cal.Segment(U(15, 8, 0)));                          // 03:00 ET
        Assert.Equal("New York", _cal.Segment(U(15, 14, 30)));                      // 09:30 ET
        Assert.Equal("Asien", _cal.Segment(U(15, 2, 0)));
        Assert.Equal("Spät", _cal.Segment(U(15, 21, 30)));
        var (s, e) = _cal.Bounds(new DateOnly(2026, 3, 9));                          // erster Tag Sommerzeit (8.3.)
        Assert.Equal(new DateTime(2026, 3, 8, 22, 0, 0, DateTimeKind.Utc), s);
        Assert.Equal(new DateTime(2026, 3, 9, 21, 0, 0, DateTimeKind.Utc), e);
        Assert.Equal(_cal.Bounds(Day), (U(14, 23, 0), U(15, 22, 0)));
    }

    [Fact]
    public void Line_format_round_trips_and_rejects_truncated_lines()
    {
        var t = T(U(15, 14, 30, 1, 234), 21500.25m, 3, Aggressor.Sell);
        var line = TickLine.Format(t);
        Assert.True(TickLine.TryParse(line, out var back));
        Assert.Equal(t, back);
        Assert.False(TickLine.TryParse(line[..^3], out _));
        Assert.True(TickLine.TryParse(TickLine.Format(T(t.TimeUtc, 1m, 1, Aggressor.Unknown)), out var u));
        Assert.Equal(Aggressor.Unknown, u.Side);
    }

    [Fact]
    public void Writer_keeps_each_part_sorted_and_counts_older_ticks()
    {
        using var w = new TickPartWriter(_root, "MNQZ6", "live", _cal);
        Assert.Equal(AddResult.Written, w.Add(T(U(15, 14, 30, 1), 100)));
        Assert.Equal(AddResult.Older, w.Add(T(U(15, 14, 30, 0), 100)));
        Assert.Equal(AddResult.Written, w.Add(T(U(15, 14, 30, 1), 100)));   // gleicher Zeitstempel ist erlaubt
        Assert.Equal(2, w.Written);
        Assert.Equal(1, w.Older);
        Assert.Contains(Day, w.Touched);
    }

    [Fact]
    public void Merge_removes_cross_source_duplicates_but_keeps_identical_trades_within_one_source()
    {
        using (var live = new TickPartWriter(_root, "MNQZ6", "live", _cal))
        using (var hist = new TickPartWriter(_root, "MNQZ6", "hist", _cal))
        {
            var t1 = U(15, 14, 30, 1);
            foreach (var w in new[] { live, hist })
            {
                w.Add(T(t1, 100)); w.Add(T(t1, 100));                  // zwei echte gleiche Trades im selben Zeitstempel
                w.Add(T(U(15, 14, 30, 2), 100.25m, 2, Aggressor.Sell));
            }
            hist.Add(T(U(15, 14, 30, 3), 100.5m));                     // nur in hist
            live.Add(T(U(15, 14, 30, 4), 100.75m));                    // nur in live
        }
        var meta = TickDayMerger.Merge(_root, "MNQZ6", Day, _cal, U(15, 15, 0));
        Assert.Equal(5, meta.Count);
        Assert.Equal(3, meta.Duplicates);
        Assert.Equal(0, meta.Conflicts);
        Assert.Equal("laufend", meta.Status);
        Assert.Equal(4m, meta.BuyQty);
        Assert.Equal(2m, meta.SellQty);
        var ticks = TickDayMerger.ReadDay(TickPaths.DayFile(_root, "MNQZ6", Day)).ToList();
        Assert.Equal(2, ticks.Count(t => t.Price == 100m));
        Assert.Equal(ticks.OrderBy(t => t.TimeUtc).Select(t => t.TimeUtc), ticks.Select(t => t.TimeUtc));
        Assert.False(Directory.Exists(TickPaths.PartDir(_root, "MNQZ6", Day)));   // Teil-Dateien nach Prüfung gelöscht
    }

    [Fact]
    public void Merge_never_deletes_the_part_file_the_live_writer_still_has_open()
    {
        // Regression 22.12.2026: Merge (includeToday nach dem Nachladen) löschte die offene Live-Datei; der Schreiber öffnet mit FileShare.Delete,
        // daher gelang File.Delete, und alle weiteren Live-Ticks gingen in eine gelöschte Datei.
        using var live = new TickPartWriter(_root, "MNQZ6", "live", _cal);
        live.Add(T(U(15, 14, 30, 1), 100));
        live.Flush();
        var file = live.CurrentFile!;
        Assert.True(TickDayMerger.InUse(file));
        var first = TickDayMerger.Merge(_root, "MNQZ6", Day, _cal, U(15, 15, 0));
        Assert.Equal(1, first.Count);
        Assert.True(File.Exists(file));                                   // bleibt, weil noch geöffnet
        live.Add(T(U(15, 14, 30, 2), 100.25m));
        live.Dispose();
        Assert.False(TickDayMerger.InUse(file));
        var second = TickDayMerger.Merge(_root, "MNQZ6", Day, _cal, U(15, 15, 0));
        Assert.Equal(2, second.Count);                                    // neuer Tick angekommen, alter nicht doppelt
        Assert.Equal(1, second.Duplicates);
        Assert.False(File.Exists(file));                                  // jetzt geschlossen → gelöscht
    }

    [Fact]
    public void Merge_resumes_from_existing_day_file_and_reports_gaps_and_status()
    {
        var (start, end) = _cal.Bounds(Day);
        using (var w = new TickPartWriter(_root, "MNQZ6", "live", _cal))
            for (var t = start.AddSeconds(5); t < start.AddHours(2); t = t.AddSeconds(20)) w.Add(T(t, 100));
        var first = TickDayMerger.Merge(_root, "MNQZ6", Day, _cal, start.AddHours(2));
        Assert.Equal("laufend", first.Status);
        var n1 = first.Count;

        // Neustart: überlappende Wiederholung der letzten Minute + Fortsetzung nach einer 5-Minuten-Lücke bis Session-Ende
        using (var w = new TickPartWriter(_root, "MNQZ6", "live", _cal))
        {
            for (var t = start.AddSeconds(5); t < start.AddHours(2); t = t.AddSeconds(20))
                if (t >= start.AddHours(2).AddMinutes(-1)) w.Add(T(t, 100));
            for (var t = start.AddHours(2).AddMinutes(5); t <= end.AddSeconds(-30); t = t.AddSeconds(20)) w.Add(T(t, 100));
        }
        var meta = TickDayMerger.Merge(_root, "MNQZ6", Day, _cal, end.AddMinutes(1));
        Assert.Equal(3, meta.Duplicates);                          // 3 Ticks der letzten Minute doppelt
        Assert.Equal("partial", meta.Status);
        var gap = Assert.Single(meta.Gaps);
        Assert.Equal("innen", gap.Where);
        Assert.True(gap.Seconds >= 300);
        Assert.Equal("Asien", gap.Segment);
        Assert.True(meta.Count > n1);
        Assert.Equal(100.0, meta.CoveragePct["New York"]);
        Assert.Equal(64, meta.Sha256.Length);
    }

    [Fact]
    public void Complete_day_needs_start_end_and_no_gap()
    {
        var (start, end) = _cal.Bounds(Day);
        using (var w = new TickPartWriter(_root, "MNQZ6", "live", _cal))
            for (var t = start.AddSeconds(1); t < end; t = t.AddSeconds(30)) w.Add(T(t, 100));
        var meta = TickDayMerger.Merge(_root, "MNQZ6", Day, _cal, end.AddHours(1));
        Assert.Equal("complete", meta.Status);
        Assert.Empty(meta.Gaps);
        Assert.All(meta.CoveragePct.Values, v => Assert.Equal(100.0, v));
    }

    [Fact]
    public void Broken_last_line_after_crash_is_counted_and_skipped()
    {
        string file;
        using (var w = new TickPartWriter(_root, "MNQZ6", "live", _cal)) { w.Add(T(U(15, 14, 30), 100)); file = w.CurrentFile!; }
        File.AppendAllText(file, "{\"t\":\"2026-12-15T14:30:01.0000000Z\",\"p\":10");
        var meta = TickDayMerger.Merge(_root, "MNQZ6", Day, _cal, U(15, 15, 0));
        Assert.Equal(1, meta.Count);
        Assert.Equal(1, meta.BrokenLines);
    }

    [Fact]
    public void Timestamps_that_never_match_are_reported_as_conflicts()
    {
        var a = new List<Tick> { T(U(15, 14, 30), 100), T(U(15, 14, 30), 101) };
        var b = new List<Tick> { T(U(15, 14, 30), 102) };
        var (merged, dups, conflicts) = TickDayMerger.Combine(new[] { a, b });
        Assert.Equal(3, merged.Count);
        Assert.Equal(0, dups);
        Assert.Equal(1, conflicts);
    }

    [Fact]
    public void Backfill_plan_covers_missing_days_continues_after_last_trade_and_respects_depth()
    {
        var now = U(15, 15, 0);
        var empty = TickStorage.PlanBackfill(_root, "MNQZ6", _cal, now, 2, DateTime.MinValue, TimeSpan.FromHours(1));
        Assert.Equal(new DateOnly(2026, 12, 14), empty[0].Day);              // Vortag (Mo) ganz
        Assert.Equal(U(13, 23, 0), empty[0].FromUtc);
        Assert.Equal(23 + 16, empty.Count);                                  // 23 h Mo + 16 h Di bis jetzt
        Assert.All(empty, r => Assert.True(r.ToUtc - r.FromUtc <= TimeSpan.FromHours(1)));

        using (var w = new TickPartWriter(_root, "MNQZ6", "live", _cal)) w.Add(T(U(15, 14, 0), 100));
        var resumed = TickStorage.PlanBackfill(_root, "MNQZ6", _cal, now, 1, DateTime.MinValue, TimeSpan.FromHours(1));
        var r1 = resumed[^1];                                                 // Fortsetzung nach dem letzten Trade
        Assert.Equal(U(15, 14, 0), r1.FromUtc);
        Assert.Equal("nach letztem Trade", r1.Reason);
        Assert.Single(resumed, r => r.Reason == "nach letztem Trade");
        Assert.Equal(15, resumed.Count(r => r.Reason == "Lücke Anfang (offener Tag)"));   // 1.3.3: fehlender Anfang 23:00–14:00

        var clipped = TickStorage.PlanBackfill(_root, "MNQZ6", _cal, now, 2, U(15, 10, 0), TimeSpan.FromHours(6));
        Assert.All(clipped, r => Assert.True(r.FromUtc >= U(15, 10, 0)));
    }

    [Fact]
    public void Open_day_with_late_first_trade_plans_the_missing_start()
    {
        // Start in der Tagespause, Verbindung bricht ab, erster Live-Trade erst 03:35Z: der Anfang 23:00–03:35 fehlt.
        var now = U(16, 3, 40);
        using (var w = new TickPartWriter(_root, "MNQZ6", "live", _cal)) { w.Add(T(U(16, 3, 35), 100)); w.Add(T(U(16, 3, 39), 101)); }
        Assert.Equal(U(16, 3, 35), TickStorage.FirstInParts(_root, "MNQZ6", new DateOnly(2026, 12, 16)));
        var plan = TickStorage.PlanBackfill(_root, "MNQZ6", _cal, now, 1, DateTime.MinValue, TimeSpan.FromHours(1));
        Assert.Equal(U(15, 23, 0), plan[0].FromUtc);
        Assert.Equal(U(16, 3, 35), plan[^1].ToUtc);
        Assert.All(plan, r => Assert.Equal("Lücke Anfang (offener Tag)", r.Reason));
        Assert.Equal(5, plan.Count);                                                     // 4 h 35 min in Stunden-Stücken
    }

    [Fact]
    public void Live_gap_from_recorder_start_to_a_late_first_trade_is_detected()
    {
        var g = TickStorage.LiveGap(U(15, 22, 22), U(16, 3, 35), _cal, 120);    // Start 22:22Z (Pause), erster Trade 03:35Z
        var r = Assert.Single(g);
        Assert.Equal((new DateOnly(2026, 12, 16), U(15, 23, 0), U(16, 3, 35)), (r.Day, r.FromUtc, r.ToUtc));
    }

    [Fact]
    public void Live_gap_inside_the_session_is_planned_for_backfill()
    {
        var g = TickStorage.LiveGap(U(15, 14, 30), U(15, 14, 45), _cal, 120);  // Di 09:30–09:45 ET: 15 min kein Trade
        var r = Assert.Single(g);
        Assert.Equal(new DateOnly(2026, 12, 15), r.Day);
        Assert.Equal(U(15, 14, 30), r.FromUtc);
        Assert.Equal(U(15, 14, 45), r.ToUtc);
        Assert.Equal("Live-Lücke", r.Reason);
    }

    [Fact]
    public void Short_pauses_daily_maintenance_break_and_weekend_are_not_live_gaps()
    {
        Assert.Empty(TickStorage.LiveGap(U(15, 14, 30), U(15, 14, 31), _cal, 120));            // 60 s – normal
        Assert.Empty(TickStorage.LiveGap(U(15, 21, 59, 30), U(15, 23, 0, 30), _cal, 120));    // tägliche Pause 17–18 ET (je Seite nur 30 s)
        Assert.Empty(TickStorage.LiveGap(U(11, 21, 59, 30), U(13, 23, 0, 30), _cal, 120));    // Fr 17:00 ET – So 18:00 ET
        Assert.Empty(TickStorage.LiveGap(U(15, 14, 30), U(15, 15, 0), _cal, 0));               // 0 = aus
    }

    [Fact]
    public void Live_gap_across_the_daily_break_is_split_per_trading_day()
    {
        var g = TickStorage.LiveGap(U(15, 21, 0), U(15, 23, 30), _cal, 120);   // Di 16:00 ET – Di 18:30 ET
        Assert.Equal(2, g.Count);
        Assert.Equal((new DateOnly(2026, 12, 15), U(15, 21, 0), U(15, 22, 0)), (g[0].Day, g[0].FromUtc, g[0].ToUtc));
        Assert.Equal((new DateOnly(2026, 12, 16), U(15, 23, 0), U(15, 23, 30)), (g[1].Day, g[1].FromUtc, g[1].ToUtc));
    }

    [Fact]
    public void Overview_lists_days_bytes_open_parts_and_status()
    {
        var (start, end) = _cal.Bounds(Day);
        using (var w = new TickPartWriter(_root, "MNQZ6", "live", _cal))
            for (var t = start.AddSeconds(1); t < end; t = t.AddSeconds(30)) w.Add(T(t, 100));
        TickDayMerger.Merge(_root, "MNQZ6", Day, _cal, end.AddHours(1));
        using (var w = new TickPartWriter(_root, "MNQZ6", "live", _cal)) w.Add(T(U(16, 14, 30), 100));

        var o = TickStorage.Overview(_root);
        Assert.True(o.Exists);
        Assert.Equal(2, o.Days);
        Assert.Equal(1, o.Complete);
        Assert.Equal(1, o.OpenParts);
        Assert.Equal(new[] { "MNQZ6" }, o.Contracts);
        Assert.Contains(o.Rows, r => r.Day == "2026-12-16" && r.Status == "offen");
        Assert.True(o.TotalBytes > 0);
        Assert.False(TickStorage.Overview(Path.Combine(_root, "fehlt")).Exists);
    }

    [Fact]
    public void Dashboard_service_reads_overview_and_recorder_status_only()
    {
        using (var w = new TickPartWriter(_root, "MNQZ6", "live", _cal)) w.Add(T(U(15, 14, 30), 100));
        File.WriteAllText(Path.Combine(_root, "recorder-status.json"), "{\"version\":\"1.0.0\",\"live\":{\"written\":1}}");
        var v = new TradingBot.DevDashboard.Services.Demo.TickDbService(_root).Get(DateTimeOffset.UtcNow);
        Assert.Equal(1, v.Overview.OpenParts);
        Assert.Equal("1.0.0", v.Recorder!.Value.GetProperty("version").GetString());
        Assert.NotNull(v.RecorderAgeSeconds);
        Assert.Null(new TradingBot.DevDashboard.Services.Demo.TickDbService(Path.Combine(_root, "x")).Get(DateTimeOffset.UtcNow).Recorder);
    }
}
