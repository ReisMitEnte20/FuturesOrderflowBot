using System.Text;
using TradingBot.TickStore;
using Xunit;

namespace TradingBot.Tests.TickStore;

/// <summary>Reiner Zusammenführer mehrerer Aufnahmedateien: Ordnung, Überschneidung, Duplikate (multiset-genau / per Sequenz), echte Lücken,
/// Neustart-Übergänge unter 60 s, unsortierte und abgeschnittene Zeilen, leere Dateien. Nur synthetische Dateien im Temp-Ordner.</summary>
public sealed class TickSequenceMergerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fob-merge-" + Guid.NewGuid().ToString("N"));
    public TickSequenceMergerTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static readonly DateTime T0 = new(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
    private static Tick K(double sec, decimal p = 100m, decimal q = 1m, Aggressor a = Aggressor.Buy) => new(T0.AddSeconds(sec), p, q, a);

    private string Part(string name, IEnumerable<Tick> ticks, string? tail = null)
    {
        var p = Path.Combine(_dir, name);
        var sb = new StringBuilder();
        foreach (var t in ticks) sb.Append(TickLine.Format(t)).Append('\n');
        if (tail is not null) sb.Append(tail);
        File.WriteAllText(p, sb.ToString());
        return p;
    }

    private static IEnumerable<Tick> Every(double from, double to, double step = 1) { for (double s = from; s <= to + 1e-9; s += step) yield return K(s, 100m + (decimal)s); }

    private (List<Tick> Ticks, MergeReport Rep) MergeDir(SequenceMergeOptions? o = null)
    {
        var m = TickPartsReader.ReadMerged(_dir, o);
        var list = m.Run().ToList();
        return (list, m.Report!);
    }

    [Fact]
    public void OverlappingFiles_DuplicatesRemoved_OverlapReported_Sorted()
    {
        Part("live-a.jsonl", Every(0, 30));
        Part("live-b.jsonl", Every(20, 50));
        var (ticks, r) = MergeDir();
        Assert.Equal(51, ticks.Count);                                           // 0..50 je einmal
        Assert.Equal(11, r.DuplicatesRemoved);                                   // 20..30 doppelt
        Assert.Equal(11, r.DuplicatesByContent);
        Assert.Equal(0, r.Conflicts);
        Assert.True(ticks.Zip(ticks.Skip(1)).All(p => p.First.TimeUtc < p.Second.TimeUtc));
        var ov = Assert.Single(r.Overlaps);
        Assert.Equal(10, ov.Seconds);
        Assert.Empty(r.Seams);
        Assert.Empty(r.Gaps);
        Assert.True(r.Complete);
        Assert.Equal(11, r.Sources.Single(s => s.Name == "live-b.jsonl").DuplicatesRemoved);
    }

    [Fact]
    public void RealGap_Over60s_IsGap_AndSeamAboveLimit()
    {
        Part("live-a.jsonl", Every(0, 10));
        Part("live-b.jsonl", Every(130, 140));
        var (_, r) = MergeDir();
        var g = Assert.Single(r.Gaps);
        Assert.Equal("innen", g.Where);
        Assert.Equal(120, g.Seconds);
        var s = Assert.Single(r.Seams);
        Assert.True(s.AboveGap);
        Assert.False(r.Complete);
        Assert.StartsWith("Lücke 10:00:10–10:02:10", r.Verdict);
    }

    [Fact]
    public void RestartGap_Under60s_IsSeamNotGap_WindowComplete()
    {
        Part("live-a.jsonl", Every(0, 100, 5));                     // 10:00:00 – 10:01:40
        Part("live-b.jsonl", Every(138.2, 300, 5));                 // Neustart: 38,2 s ohne Daten
        var o = new SequenceMergeOptions(T0, T0.AddSeconds(330));
        var (_, r) = MergeDir(o);
        Assert.Empty(r.Gaps);
        var s = Assert.Single(r.Seams);
        Assert.Equal(38.2, s.Seconds, 3);
        Assert.False(s.AboveGap);
        Assert.Equal("live-a.jsonl", s.Before);
        Assert.True(r.Complete);
        Assert.Contains("lückenlos über 2 Dateien", r.Verdict);
    }

    [Fact]
    public void SingleFile_StartsLate_IsIncomplete_LikeV1()
    {
        Part("live-b.jsonl", Every(138.2, 300, 5));
        var (_, r) = MergeDir(new SequenceMergeOptions(T0, T0.AddSeconds(330)));
        Assert.False(r.Complete);
        Assert.Equal("Anfang", r.Gaps[0].Where);
        Assert.StartsWith("erst ab 10:02:18 UTC", r.Verdict);
    }

    [Fact]
    public void UnsortedLine_CountedAndSkipped()
    {
        Part("live-a.jsonl", new[] { K(1), K(2), K(1.5, 99), K(3) });
        var (ticks, r) = MergeDir();
        Assert.Equal(3, ticks.Count);
        Assert.Equal(1, r.Unsorted);
        Assert.DoesNotContain(ticks, t => t.Price == 99);
    }

    [Fact]
    public void TruncatedLastLine_CountedAsBroken_TailFlagged()
    {
        Part("live-a.jsonl", Every(0, 5), tail: "{\"t\":\"2026-12-21T10:00:06.0000000Z\",\"p\":10");
        var (ticks, r) = MergeDir();
        Assert.Equal(6, ticks.Count);
        Assert.Equal(1, r.Broken);
        Assert.True(r.Sources[0].TruncatedTail);
    }

    [Fact]
    public void BrokenLineInMiddle_NotTail()
    {
        Part("live-a.jsonl", new[] { K(0) }, tail: "kaputt\n" + TickLine.Format(K(1)) + "\n");
        var (ticks, r) = MergeDir();
        Assert.Equal(2, ticks.Count);
        Assert.Equal(1, r.Broken);
        Assert.False(r.Sources[0].TruncatedTail);
    }

    [Fact]
    public void IdenticalLegitTradesInOneFile_Preserved_EvenWithOverlap()
    {
        var same = K(5, 101m, 2m, Aggressor.Sell);
        Part("live-a.jsonl", new[] { K(4), same, same, K(6) });                     // zwei echte gleiche Trades
        Part("live-b.jsonl", new[] { same, K(6) });                                  // Wiederholung aus Neustart-Überschneidung
        var (ticks, r) = MergeDir();
        Assert.Equal(2, ticks.Count(t => t == same));
        Assert.Equal(4, ticks.Count);
        Assert.Equal(2, r.DuplicatesRemoved);

        // Allein: beide gleichen Trades bleiben.
        File.Delete(Path.Combine(_dir, "live-b.jsonl"));
        var (solo, r2) = MergeDir();
        Assert.Equal(2, solo.Count(t => t == same));
        Assert.Equal(0, r2.DuplicatesRemoved);
    }

    [Fact]
    public void MoreCopiesInSecondFile_ExtraOnesKept()
    {
        var same = K(5, 101m, 1m, Aggressor.Buy);
        Part("live-a.jsonl", new[] { same });
        Part("live-b.jsonl", new[] { same, same, same });
        var (ticks, r) = MergeDir();
        Assert.Equal(3, ticks.Count);               // Maximum über die Quellen
        Assert.Equal(1, r.DuplicatesRemoved);
    }

    [Fact]
    public void SameTimestamp_DifferentContent_IsConflict_BothKept()
    {
        Part("live-a.jsonl", new[] { K(5, 100m) });
        Part("live-b.jsonl", new[] { K(5, 100.25m) });
        var (ticks, r) = MergeDir();
        Assert.Equal(2, ticks.Count);
        Assert.Equal(1, r.Conflicts);
    }

    [Fact]
    public void EmptyFile_Ignored_OnlyEmpty_IsLeer()
    {
        Part("live-0.jsonl", Array.Empty<Tick>());
        var (t1, r1) = MergeDir(new SequenceMergeOptions(T0, T0.AddMinutes(5)));
        Assert.Empty(t1);
        Assert.False(r1.Complete);
        Assert.Equal("leer", Assert.Single(r1.Gaps).Where);
        Assert.Equal(0, r1.Sources[0].Records);

        Part("live-a.jsonl", Every(0, 300, 10));
        var (t2, r2) = MergeDir(new SequenceMergeOptions(T0, T0.AddMinutes(5)));
        Assert.Equal(30, t2.Count);                                   // 0..290 s, Fensterende exklusiv
        Assert.True(r2.Complete);
        Assert.Equal(5, r2.MinutesExpected);
        Assert.Equal(5, r2.MinutesWithTrades);
    }

    [Fact]
    public void Window_FiltersAndStopsReading()
    {
        Part("live-a.jsonl", Every(0, 600, 10));
        var (ticks, r) = MergeDir(new SequenceMergeOptions(T0.AddSeconds(100), T0.AddSeconds(200)));
        Assert.Equal(10, ticks.Count);                                 // 100..190 (Ende exklusiv)
        Assert.True(r.Sources[0].StoppedAtWindowEnd);
        Assert.Equal(10, r.Sources[0].BeforeWindow);
    }

    [Fact]
    public void SeqDomain_SameSession_DuplicateBySeq_DistinctSeqKept()
    {
        // Gleiche Domäne: gleiche seq = derselbe Datensatz; gleicher Inhalt mit anderer seq = zwei echte Trades.
        var t = K(5);
        IEnumerable<MergeRecord> A() { yield return MergeRecord.Trade(t, 10); yield return MergeRecord.Trade(t, 11); }
        IEnumerable<MergeRecord> B() { yield return MergeRecord.Trade(t, 11); yield return MergeRecord.Trade(t, 12); }
        var r = TickSequenceMerger.Analyze(new[] { new MergeSource("a", A, "S1"), new MergeSource("b", B, "S1") });
        Assert.Equal(3, r.Count);
        Assert.Equal(1, r.DuplicatesBySeq);
        Assert.Equal(0, r.DuplicatesByContent);
    }

    [Fact]
    public void DifferentDomains_FallBackToContent()
    {
        var t = K(5);
        IEnumerable<MergeRecord> A() { yield return MergeRecord.Trade(t, 10); }
        IEnumerable<MergeRecord> B() { yield return MergeRecord.Trade(t, 900); }
        var r = TickSequenceMerger.Analyze(new[] { new MergeSource("a", A, "S1"), new MergeSource("b", B, "S2") });
        Assert.Equal(1, r.Count);
        Assert.Equal(1, r.DuplicatesByContent);
    }

    [Fact]
    public void SkippedRecords_Counted_NotEmitted()
    {
        IEnumerable<MergeRecord> A() { yield return MergeRecord.Skipped; yield return MergeRecord.Trade(K(1)); }
        var r = TickSequenceMerger.Analyze(new[] { new MergeSource("a", A) });
        Assert.Equal(1, r.Count);
        Assert.Equal(1, r.Skipped);
    }

    [Fact]
    public void Run_OnlyOnce()
    {
        var m = new TickSequenceMerger(Array.Empty<MergeSource>());
        _ = m.Run().ToList();
        Assert.Throws<InvalidOperationException>(() => m.Run().ToList());
    }

    [Fact]
    public void MissingPartDir_NoSources()
    {
        var m = TickPartsReader.ReadMerged(Path.Combine(_dir, "fehlt"));
        Assert.Empty(m.Run());
        Assert.Equal(0, m.Report!.Count);
    }

    [Fact]
    public void ReadMerged_ByRootContractDay_UsesPartDir()
    {
        var day = new DateOnly(2026, 12, 21);
        var pdir = TickPaths.PartDir(_dir, "MNQH7", day);
        Directory.CreateDirectory(pdir);
        File.WriteAllText(Path.Combine(pdir, "live-1.jsonl"), TickLine.Format(K(1)) + "\n" + TickLine.Format(K(2)) + "\n");
        File.WriteAllText(Path.Combine(pdir, "live-2.jsonl"), TickLine.Format(K(2)) + "\n" + TickLine.Format(K(3)) + "\n");
        var m = TickPartsReader.ReadMerged(_dir, "MNQH7", day);
        Assert.Equal(3, m.Run().Count());
        Assert.Equal(1, m.Report!.DuplicatesRemoved);
    }

    [Fact]
    public void OpenFileStillBeingWritten_CanBeRead()
    {
        var p = Path.Combine(_dir, "live-a.jsonl");
        using var w = new FileStream(p, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        var b = Encoding.UTF8.GetBytes(TickLine.Format(K(1)) + "\n{\"t\":\"2026");
        w.Write(b); w.Flush();
        var (ticks, r) = MergeDir();
        Assert.Single(ticks);
        Assert.True(r.Sources[0].TruncatedTail);
    }
}
