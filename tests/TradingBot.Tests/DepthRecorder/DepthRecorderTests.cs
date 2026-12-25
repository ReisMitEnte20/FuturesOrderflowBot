using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using FobDepth;

namespace TradingBot.Tests.DepthRecorder;

/// <summary>
/// FOB Depth-Recorder (research/atas-depth-recorder): Format, Schreiber und Aufnahme-Logik laufen ohne ATAS – die Quelldateien
/// DepthFormat.cs und DepthRecorderCore.cs sind im Testprojekt verlinkt (keine ATAS-DLL). Der Indikator selbst wird nur auf
/// Nur-Lesen geprüft (Quelltext-Wächter).
/// </summary>
public sealed class DepthRecorderTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fob-depth-tests-" + Guid.NewGuid().ToString("N")[..8]);

    public DepthRecorderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    // ------------------------------------------------------------------ Format

    private static long E8(decimal v) { bool i = false; return DepthFormat.ToE8(v, ref i); }

    private static string GoldenHeader =>
        "{\"format\":\"fob-depth-1\",\"recorder\":\"golden-test\",\"instrument\":\"MNQH7\",\"contract\":\"MNQH7\",\"exchange\":\"CME\",\"tickSize\":0.25,\"mode\":\"live\",\"scale\":100000000,\"depthQuality\":\"multi_level\",\"real\":true}";

    /// <summary>Feste Datensatzfolge – identisch erwartet in research/data-engine/test_depth_reader.py (GOLDEN).</summary>
    private static void WriteGolden(DepthFileWriter w)
    {
        long t = T0.Ticks;
        w.Gap(GapReason.RecorderStart, t, 0, 0);
        w.Snapshot(SnapshotReason.Start, 0, t, t - 5000, new[] { new LevelE8(E8(21500.00m), E8(5)), new LevelE8(E8(21499.75m), E8(7)) },
            new[] { new LevelE8(E8(21500.25m), E8(3)), new LevelE8(E8(21500.50m), E8(9)) }, -1);
        w.Depth((byte)((int)DepthSide.Bid | ((int)DepthChange.Update << 1)), t + 10_000, t + 9_000, E8(21500.00m), E8(6));
        w.Depth((byte)((int)DepthSide.Ask | ((int)DepthChange.Delete << 1) | DepthFormat.FlagBatchEnd), t + 10_000, t + 9_000, E8(21500.25m), 0);
        w.Trade((byte)((int)TradeSide.Buy | DepthFormat.FlagBatchEnd), t + 20_000, t + 19_000, E8(21500.50m), E8(2));
        w.Bbo(DepthFormat.FlagSide, t + 20_000, t + 19_000, E8(21500.50m), E8(7));
        w.Depth((byte)((int)DepthSide.Ask | ((int)DepthChange.Update << 1) | DepthFormat.FlagBatchEnd), t + 20_000, t + 19_000, E8(21500.50m), E8(7));
        w.FlushBlock();
        w.Heartbeat(t + 50_000_000, t + 49_990_000, 2, 1, 3, 1);
        w.Gap(GapReason.NoDepthEvents, t + 400_000_000, t + 20_000, 0);
        w.Snapshot(SnapshotReason.AfterGap, 0, t + 400_000_000, t + 399_990_000, new[] { new LevelE8(E8(21499.75m), E8(4)) },
            new[] { new LevelE8(E8(21500.00m), E8(2)), new LevelE8(E8(21500.25m), E8(8)) }, -1);
        w.Depth((byte)((int)DepthSide.Bid | ((int)DepthChange.Add << 1) | DepthFormat.FlagBatchEnd), t + 400_010_000, t + 400_000_000, E8(21499.50m), E8(11));
        w.Trade((byte)((int)TradeSide.Sell | DepthFormat.FlagBatchEnd), t + 400_020_000, t + 400_010_000, E8(21499.75m), E8(1));
    }

    private static List<DepthRec> ReadAll(string path, out DepthReadResult result)
    {
        result = new DepthReadResult();
        return DepthFileReader.Read(path, result).ToList();
    }

    private static void ShouldBeGolden(IReadOnlyList<DepthRec> r)
    {
        long t = T0.Ticks;
        r.Should().HaveCount(12);
        r[0].Should().Be(new GapRec(t, GapReason.RecorderStart, 0, 0));
        var s = (SnapshotRec)r[1];
        (s.Reason, s.Mismatch, s.AtasTicks).Should().Be((SnapshotReason.Start, -1, t - 5000));
        s.Bids.Should().Equal(new LevelE8(E8(21500.00m), E8(5)), new LevelE8(E8(21499.75m), E8(7)));
        s.Asks.Should().Equal(new LevelE8(E8(21500.25m), E8(3)), new LevelE8(E8(21500.50m), E8(9)));
        r[2].Should().Be(new DepthUpdateRec(t + 10_000, t + 9_000, DepthSide.Bid, DepthChange.Update, false, false, E8(21500.00m), E8(6)));
        r[3].Should().Be(new DepthUpdateRec(t + 10_000, t + 9_000, DepthSide.Ask, DepthChange.Delete, true, false, E8(21500.25m), 0));
        r[4].Should().Be(new TradeRec(t + 20_000, t + 19_000, TradeSide.Buy, true, false, E8(21500.50m), E8(2)));
        r[5].Should().Be(new BboRec(t + 20_000, t + 19_000, DepthSide.Ask, false, E8(21500.50m), E8(7)));
        r[7].Should().Be(new HeartbeatRec(t + 50_000_000, t + 49_990_000, 2, 1, 3, 1));
        r[8].Should().Be(new GapRec(t + 400_000_000, GapReason.NoDepthEvents, t + 20_000, 0));
        ((SnapshotRec)r[9]).Asks.Should().HaveCount(2);
        r[10].Should().Be(new DepthUpdateRec(t + 400_010_000, t + 400_000_000, DepthSide.Bid, DepthChange.Add, true, false, E8(21499.50m), E8(11)));
        r[11].Should().Be(new TradeRec(t + 400_020_000, t + 400_010_000, TradeSide.Sell, true, false, E8(21499.75m), E8(1)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Roundtrip_of_all_record_types_raw_and_deflate(bool compress)
    {
        var path = Path.Combine(_dir, $"rt-{compress}.fobdepth");
        string final;
        using (var w = new DepthFileWriter(path, GoldenHeader, compress)) { WriteGolden(w); final = w.Close(); }
        final.Should().Be(path);
        File.Exists(path + ".part").Should().BeFalse("beim sauberen Schließen wird .part entfernt");
        var recs = ReadAll(path, out var res);
        res.HeaderJson.Should().Be(GoldenHeader);
        res.Problems.Should().BeEmpty();
        res.TruncatedTail.Should().BeFalse();
        ShouldBeGolden(recs);
    }

    /// <summary>Vertrag C# ↔ Python: roh = byteidentisch zur eingecheckten Datei; Deflate (zlib-Version je Laufzeit verschieden) = gleiche Datensätze.
    /// Neu erzeugen: Umgebungsvariable FOB_DEPTH_WRITE_GOLDEN=1.</summary>
    [Fact]
    public void Golden_files_match_the_python_contract()
    {
        var td = Path.Combine(RepoRoot(), "research", "atas-depth-recorder", "testdata");
        var raw = Path.Combine(_dir, "golden-v1-raw.fobdepth");
        var deflate = Path.Combine(_dir, "golden-v1-deflate.fobdepth");
        using (var w = new DepthFileWriter(raw, GoldenHeader, compress: false)) WriteGolden(w);
        using (var w = new DepthFileWriter(deflate, GoldenHeader, compress: true)) WriteGolden(w);
        if (Environment.GetEnvironmentVariable("FOB_DEPTH_WRITE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(td);
            File.Copy(raw, Path.Combine(td, "golden-v1-raw.fobdepth"), true);
            File.Copy(deflate, Path.Combine(td, "golden-v1-deflate.fobdepth"), true);
        }
        File.ReadAllBytes(Path.Combine(td, "golden-v1-raw.fobdepth")).Should().Equal(File.ReadAllBytes(raw));
        ShouldBeGolden(ReadAll(Path.Combine(td, "golden-v1-deflate.fobdepth"), out var res));
        res.Problems.Should().BeEmpty();
    }

    [Fact]
    public void Truncated_tail_keeps_every_complete_block()
    {
        var path = Path.Combine(_dir, "trunc.fobdepth");
        using (var w = new DepthFileWriter(path, GoldenHeader, compress: false)) WriteGolden(w);
        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes[..^7]);   // Absturz mitten im letzten Block
        var recs = ReadAll(path, out var res);
        res.TruncatedTail.Should().BeTrue();
        res.Problems.Should().BeEmpty();
        recs.Should().HaveCount(7, "der erste Block (7 Datensätze) ist vollständig");
    }

    [Fact]
    public void Corrupt_block_is_detected_by_crc_and_never_decoded()
    {
        var path = Path.Combine(_dir, "crc.fobdepth");
        using (var w = new DepthFileWriter(path, GoldenHeader, compress: false)) WriteGolden(w);
        var bytes = File.ReadAllBytes(path);
        bytes[^3] ^= 0x40;   // ein Bit im letzten Block
        File.WriteAllBytes(path, bytes);
        var recs = ReadAll(path, out var res);
        recs.Should().HaveCount(7);
        res.Problems.Should().ContainSingle().Which.Should().Contain("CRC");
    }

    [Fact]
    public void Header_crc_and_magic_are_checked()
    {
        var path = Path.Combine(_dir, "head.fobdepth");
        using (var w = new DepthFileWriter(path, GoldenHeader, compress: false)) WriteGolden(w);
        var bytes = File.ReadAllBytes(path);
        bytes[20] ^= 0x01;
        File.WriteAllBytes(path, bytes);
        var act = () => ReadAll(path, out _);
        act.Should().Throw<InvalidDataException>().WithMessage("*CRC*");
    }

    [Fact]
    public void Values_that_do_not_fit_the_scale_are_flagged_not_silently_rounded()
    {
        bool inexact = false;
        DepthFormat.ToE8(21500.25m, ref inexact).Should().Be(2_150_025_000_000L);
        inexact.Should().BeFalse();
        DepthFormat.ToE8(1.123456789m, ref inexact);
        inexact.Should().BeTrue();
        Crc32.Compute("123456789"u8).Should().Be(0xCBF43926u, "Standard-Prüfwert CRC-32/IEEE (= zlib.crc32)");
    }

    // ------------------------------------------------------------------ Aufnahme-Logik

    private sealed class FakeAtas
    {
        public readonly SortedDictionary<decimal, decimal> Bids = new(), Asks = new();
        public bool Fail;
        public int Calls;

        public BookSnapshot? Snapshot()
        {
            Calls++;
            if (Fail) throw new InvalidOperationException("kein Buch");
            return new BookSnapshot(Bids.Select(kv => new BookLevel(kv.Key, kv.Value)).ToList(), Asks.Select(kv => new BookLevel(kv.Key, kv.Value)).ToList(), T0);
        }

        /// <summary>Wie ATAS: erst ins eigene Buch übernehmen, dann melden.</summary>
        public void Apply(IEnumerable<DepthInput> batch)
        {
            foreach (var d in batch)
            {
                var s = d.IsAsk ? Asks : Bids;
                if (d.Volume <= 0) s.Remove(d.Price); else s[d.Price] = d.Volume;
            }
        }

        public void Book(int levels)
        {
            Bids.Clear(); Asks.Clear();
            for (int i = 0; i < levels; i++) { Bids[100m - 0.25m * i] = 10 + i; Asks[100.25m + 0.25m * i] = 20 + i; }
        }
    }

    private sealed class Rig : IDisposable
    {
        public DateTime Now = T0;
        public readonly FakeAtas Atas = new();
        public readonly DepthRecorderCore Core;
        public readonly string Root;

        public Rig(string root, string mode = "live", bool compress = false, bool trades = true)
        {
            Root = root;
            Atas.Book(3);
            Core = new DepthRecorderCore(new DepthCoreOptions
            {
                Root = root, Contract = "MNQH7", Instrument = "MNQH7", Exchange = "CME", TickSize = 0.25m, Mode = mode, Session = "test01",
                RecorderVersion = "test", Compress = compress, RecordTrades = trades,
            }, Atas.Snapshot, () => Now, () => Now.AddMilliseconds(-1));
        }

        public void Depth(params DepthInput[] batch) { Atas.Apply(batch); Core.OnDepth(batch); }
        public void Advance(TimeSpan d) => Now += d;
        public string[] Files(string pattern = "*.fobdepth") => Directory.GetFiles(Root, pattern, SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToArray();
        public void Dispose() => Core.Dispose();
    }

    private static DepthInput Bid(decimal p, decimal v) => new(false, p, v, T0);
    private static DepthInput Ask(decimal p, decimal v) => new(true, p, v, T0);

    [Fact]
    public void First_batch_opens_a_file_with_start_gap_snapshot_and_derived_change_types()
    {
        string file;
        using (var rig = new Rig(_dir))
        {
            rig.Core.Start();
            rig.Advance(TimeSpan.FromMilliseconds(5));
            rig.Depth(Bid(100m, 15), Ask(100.25m, 0), Bid(99m, 2), Ask(101.5m, 0), Bid(99.75m, 11));
            rig.Core.Quality.Should().Be("multi_level");
            rig.Core.Real.Should().BeTrue();
            file = rig.Core.CurrentFile!;
            file.Should().EndWith(".fobdepth.part").And.Contain(Path.Combine("MNQH7", "2026-12-01"));
        }
        var final = file[..^".part".Length];
        File.Exists(final).Should().BeTrue();
        var recs = ReadAll(final, out var res);
        res.Problems.Should().BeEmpty();
        using (var doc = JsonDocument.Parse(res.HeaderJson))
        {
            var h = doc.RootElement;
            h.GetProperty("format").GetString().Should().Be("fob-depth-1");
            h.GetProperty("instrument").GetString().Should().Be("MNQH7");
            h.GetProperty("tickSize").GetDecimal().Should().Be(0.25m);
            h.GetProperty("mode").GetString().Should().Be("live");
            h.GetProperty("depthAtOpen").GetProperty("bidLevels").GetInt32().Should().Be(4, "ATAS-Buch enthält das laufende Paket schon");
            h.GetProperty("depthQuality").GetString().Should().Be("multi_level");
        }
        recs[0].Should().BeOfType<GapRec>().Which.Reason.Should().Be(GapReason.RecorderStart);
        recs[1].Should().BeOfType<SnapshotRec>().Which.Reason.Should().Be(SnapshotReason.Start);
        var d = recs.OfType<DepthUpdateRec>().ToList();
        d.Select(x => x.Change).Should().Equal(DepthChange.Same, DepthChange.DeleteUnknown, DepthChange.Same, DepthChange.DeleteUnknown, DepthChange.Same);
        d.Select(x => x.BatchEnd).Should().Equal(false, false, false, false, true);
        d.Should().OnlyContain(x => x.RecvTicks == T0.AddMilliseconds(5).Ticks);
        // Meta: SHA-256 über die fertige Datei, sauber geschlossen
        var meta = JsonDocument.Parse(File.ReadAllText(final[..^".fobdepth".Length] + ".meta.json")).RootElement;
        meta.GetProperty("clean").GetBoolean().Should().BeTrue();
        meta.GetProperty("sha256").GetString().Should().Be(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(final))).ToLowerInvariant());
        meta.GetProperty("counts").GetProperty("depth").GetInt64().Should().Be(5);
    }

    [Fact]
    public void Change_types_follow_the_mirror_add_update_delete()
    {
        using var rig = new Rig(_dir);
        rig.Core.Start();
        rig.Depth(Bid(99.25m, 1));                     // Datei + Snapshot; danach im Spiegel
        rig.Depth(Bid(98m, 4), Bid(100m, 99), Ask(100.25m, 0), Ask(105m, 0));
        rig.Core.Dispose();
        var d = ReadAll(rig.Files().Single(), out _).OfType<DepthUpdateRec>().Skip(1).Select(x => x.Change);
        d.Should().Equal(DepthChange.Add, DepthChange.Update, DepthChange.Delete, DepthChange.DeleteUnknown);
    }

    [Fact]
    public void Hourly_rotation_starts_a_new_file_with_a_file_start_snapshot_that_matches_the_mirror()
    {
        using var rig = new Rig(_dir);
        rig.Now = new DateTime(2026, 12, 1, 10, 59, 59, DateTimeKind.Utc);
        rig.Core.Start();
        rig.Depth(Bid(100m, 12));
        rig.Now = rig.Now.AddSeconds(2);                // 11:00:01
        rig.Depth(Ask(100.5m, 30), Bid(99.5m, 0));
        rig.Core.Dispose();
        var files = rig.Files();
        files.Should().HaveCount(2);
        Path.GetFileName(files[1]).Should().StartWith("MNQH7_20261201T110001Z_test01_002");
        var second = ReadAll(files[1], out _);
        var snap = second[0].Should().BeOfType<SnapshotRec>().Subject;
        snap.Reason.Should().Be(SnapshotReason.FileStart);
        snap.Mismatch.Should().Be(0, "Spiegel und ATAS-Buch stimmen überein (Preise des laufenden Pakets zählen nicht)");
        rig.Files("*.meta.json").Should().HaveCount(2);
    }

    [Fact]
    public void Silence_over_the_threshold_writes_a_gap_and_a_fresh_snapshot_before_the_batch()
    {
        using var rig = new Rig(_dir);
        rig.Core.Start();
        rig.Depth(Bid(100m, 12));
        rig.Advance(TimeSpan.FromSeconds(31));
        rig.Depth(Ask(100.25m, 1));
        rig.Core.Dispose();
        var r = ReadAll(rig.Files().Single(), out _);
        var i = r.FindIndex(x => x is GapRec { Reason: GapReason.NoDepthEvents });
        i.Should().BeGreaterThan(0);
        ((GapRec)r[i]).SinceTicks.Should().Be(T0.Ticks);
        r[i + 1].Should().BeOfType<SnapshotRec>().Which.Reason.Should().Be(SnapshotReason.AfterGap);
        r[i + 2].Should().BeOfType<DepthUpdateRec>();
    }

    [Fact]
    public void Periodic_snapshot_reports_book_divergence_outside_the_current_batch()
    {
        using var rig = new Rig(_dir);
        rig.Core.Start();
        rig.Depth(Bid(100m, 12));
        rig.Atas.Asks[100.5m] = 77;                     // ATAS-Buch ändert sich ohne Meldung → Spiegel weicht ab
        for (int i = 0; i < 11; i++) { rig.Advance(TimeSpan.FromSeconds(28)); rig.Depth(Bid(99.5m, 20 + i)); }   // Buch bleibt aktiv (keine Lücke)
        rig.Core.Dispose();
        var snaps = ReadAll(rig.Files().Single(), out _).OfType<SnapshotRec>().ToList();
        snaps.Should().HaveCount(2);
        snaps[1].Reason.Should().Be(SnapshotReason.Periodic);
        snaps[1].Mismatch.Should().Be(1);
    }

    [Fact]
    public void Provider_change_marks_a_gap_and_takes_a_new_snapshot()
    {
        using var rig = new Rig(_dir);
        rig.Core.Start();
        rig.Depth(Bid(100m, 12));
        rig.Advance(TimeSpan.FromSeconds(1));
        rig.Core.OnProviderChanged();
        rig.Core.OnTrades(new[] { new TradeInput(TradeSide.Sell, 100m, 3, T0) });
        rig.Depth(Bid(100m, 9));
        rig.Core.Dispose();
        var r = ReadAll(rig.Files().Single(), out _);
        var g = r.FindIndex(x => x is GapRec { Reason: GapReason.ProviderChanged });
        r[g + 1].Should().BeOfType<TradeRec>("die Lücke steht vor dem nächsten Ereignis");
        r[g + 2].Should().BeOfType<SnapshotRec>().Which.Reason.Should().Be(SnapshotReason.ProviderChanged);
    }

    [Fact]
    public void Paused_recording_drops_and_counts_events_and_reports_them_as_gap()
    {
        using var rig = new Rig(_dir);
        rig.Core.Start();
        rig.Depth(Bid(100m, 12));
        rig.Core.SetPaused(true);
        rig.Advance(TimeSpan.FromSeconds(1));
        rig.Depth(Bid(100m, 13), Bid(100m, 14));
        rig.Core.OnTrades(new[] { new TradeInput(TradeSide.Buy, 100.25m, 1, T0) });
        rig.Core.SetPaused(false);
        rig.Advance(TimeSpan.FromSeconds(1));
        rig.Depth(Ask(100.25m, 5));
        rig.Core.Dispose();
        var files = rig.Files();
        files.Should().HaveCount(2);
        var r = ReadAll(files[1], out _);
        r[0].Should().Be(new GapRec(T0.AddSeconds(2).Ticks, GapReason.SpacePaused, T0.Ticks, 3));
        r[1].Should().BeOfType<SnapshotRec>().Which.Reason.Should().Be(SnapshotReason.Resume);
    }

    [Fact]
    public void Replay_with_one_level_per_side_is_insufficient_and_never_real()
    {
        using var rig = new Rig(_dir, mode: "replay");
        rig.Atas.Book(1);                               // CandlesAndGeneratedBestPrices: nur 1 DOM-Ebene je Seite
        rig.Core.Start();
        for (int i = 0; i < 210; i++) { rig.Advance(TimeSpan.FromMilliseconds(100)); rig.Depth(Bid(100m, 10 + i % 3)); }
        rig.Core.Quality.Should().Be("insufficient");
        rig.Core.Real.Should().BeFalse();
        rig.Core.Dispose();
        var meta = JsonDocument.Parse(File.ReadAllText(rig.Files("*.meta.json").Single())).RootElement;
        meta.GetProperty("depthQuality").GetString().Should().Be("insufficient");
        meta.GetProperty("real").GetBoolean().Should().BeFalse();
        meta.GetProperty("maxSnapshotLevels").GetProperty("bid").GetInt32().Should().Be(1);
    }

    [Fact]
    public void Live_mode_before_any_book_stays_unknown_and_not_real()
    {
        using var rig = new Rig(_dir);
        rig.Atas.Fail = true;
        rig.Core.Start();
        rig.Depth(Bid(100m, 12));
        rig.Core.Quality.Should().Be("unknown");
        rig.Core.Real.Should().BeFalse();
    }

    [Fact]
    public void Missing_book_is_written_as_unavailable_and_retried_never_invented()
    {
        using var rig = new Rig(_dir);
        rig.Atas.Fail = true;
        rig.Core.Start();
        rig.Depth(Bid(100m, 12));
        rig.Advance(TimeSpan.FromSeconds(3));
        rig.Depth(Bid(100m, 13));                       // innerhalb der Wartezeit: kein neuer Versuch
        rig.Atas.Fail = false;
        rig.Advance(TimeSpan.FromSeconds(8));
        rig.Depth(Bid(100m, 14));
        rig.Core.Dispose();
        var snaps = ReadAll(rig.Files().Single(), out _).OfType<SnapshotRec>().ToList();
        snaps.Should().HaveCount(2);
        snaps[0].Flags.Should().Be(DepthFormat.SnapUnavailable);
        snaps[0].Bids.Should().BeEmpty();
        snaps[0].Asks.Should().BeEmpty();
        snaps[1].Reason.Should().Be(SnapshotReason.Retry);
        snaps[1].Bids.Should().NotBeEmpty();
    }

    [Fact]
    public void Trades_and_bbo_use_the_same_clock_which_never_runs_backwards()
    {
        using var rig = new Rig(_dir, compress: true);
        rig.Core.Start();
        rig.Depth(Bid(100m, 12));
        rig.Advance(TimeSpan.FromMilliseconds(-50));    // Systemuhr springt zurück
        rig.Core.OnTrades(new[] { new TradeInput(TradeSide.Buy, 100.25m, 2, T0), new TradeInput(TradeSide.Unknown, 100.25m, 1, T0) });
        rig.Core.OnBbo(new BboInput(true, 100.25m, 18, T0));
        rig.Core.Dispose();
        var r = ReadAll(rig.Files().Single(), out var res);
        res.Problems.Should().BeEmpty();
        var recv = r.Where(x => x is not UnknownRec).Select(x => x.RecvTicks).ToList();
        recv.Should().BeInAscendingOrder();
        var trades = r.OfType<TradeRec>().ToList();
        trades.Select(t => t.Side).Should().Equal(TradeSide.Buy, TradeSide.Unknown);
        trades.Select(t => t.BatchEnd).Should().Equal(false, true);
        r.OfType<BboRec>().Single().Side.Should().Be(DepthSide.Ask);
        JsonSerializer.Serialize(rig.Core.Status()).Should().Contain("\"clockBackSteps\":2", "zwei Zeitstempel wurden auf die letzte Zeit angehoben");
    }

    [Fact]
    public void Trades_can_be_switched_off_without_touching_depth()
    {
        using var rig = new Rig(_dir, trades: false);
        rig.Core.Start();
        rig.Core.OnTrades(new[] { new TradeInput(TradeSide.Buy, 100.25m, 2, T0) });
        rig.Depth(Bid(100m, 12));
        rig.Core.Dispose();
        ReadAll(rig.Files().Single(), out _).OfType<TradeRec>().Should().BeEmpty();
    }

    [Fact]
    public void Idle_file_is_closed_with_heartbeats_and_the_next_file_starts_with_a_gap()
    {
        using var rig = new Rig(_dir);
        rig.Core.Start();
        rig.Depth(Bid(100m, 12));
        for (int i = 0; i < 12; i++) { rig.Advance(TimeSpan.FromSeconds(1)); rig.Core.OnTimer(); }
        rig.Advance(TimeSpan.FromMinutes(10));
        rig.Core.OnTimer();                             // 10 min ohne Daten → abschließen
        rig.Core.CurrentFile.Should().BeNull();
        rig.Advance(TimeSpan.FromMinutes(1));
        rig.Depth(Bid(100m, 13));
        rig.Core.Dispose();
        var files = rig.Files();
        files.Should().HaveCount(2);
        ReadAll(files[0], out _).OfType<HeartbeatRec>().Should().HaveCountGreaterThanOrEqualTo(2);
        var next = ReadAll(files[1], out _);
        next[0].Should().BeOfType<GapRec>().Which.Reason.Should().Be(GapReason.NoDepthEvents);
        next[1].Should().BeOfType<SnapshotRec>().Which.Reason.Should().Be(SnapshotReason.AfterGap);
    }

    // ------------------------------------------------------------------ Wächter

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "research", "atas-depth-recorder", "DepthFormat.cs"))) dir = Path.GetDirectoryName(dir);
        dir.Should().NotBeNull("Quelltext des Depth-Recorders muss im Repo liegen");
        return dir!;
    }

    [Fact]
    public void Depth_recorder_is_read_only_and_format_code_has_no_atas_types()
    {
        var src = Path.Combine(RepoRoot(), "research", "atas-depth-recorder");
        string Code(string f) => string.Join('\n', File.ReadAllLines(Path.Combine(src, f)).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
        var all = string.Join('\n', new[] { "FobDepthRecorder.cs", "DepthFormat.cs", "DepthRecorderCore.cs" }.Select(Code));
        foreach (var forbidden in new[] { "TradingManager", "OpenOrder", "ModifyOrder", "CancelOrder", "SendOrder", "Portfolio", "ChartStrategy",
                     "HttpClient", "WebRequest", "Socket", "Dns.", "Connectors.cnf", "Account" })
            all.Should().NotContain(forbidden);
        Code("FobDepthRecorder.cs").Should().Contain(": Indicator");
        foreach (var plain in new[] { "DepthFormat.cs", "DepthRecorderCore.cs" })
            Code(plain).Should().NotContain("using ATAS").And.NotContain("ATAS.Indicators").And.NotContain("ATAS.DataFeedsCore");
    }
}
