using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Application.Sessions;
using TradingBot.DevDashboard.Services.Mtf;
using TradingBot.DevDashboard.Services.Research;
using Xunit;
using Xunit.Abstractions;

namespace TradingBot.Tests.Research;

/// <summary>Forward-Import v2: Zusatzbewertung über mehrere Bridge-Dateien je Session. v1 wird nachgerechnet (gleicher Fingerabdruck),
/// das Register nur gelesen, Abweichungen begründet ausgewiesen. Synthetische Mitschnitte im Temp-Ordner; Echt-Daten nur mit FOB_INGEST_REAL=1.</summary>
public sealed class ForwardIngestV2Tests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fob-fwd-v2-" + Guid.NewGuid().ToString("N"));
    public ForwardIngestV2Tests(ITestOutputHelper output) { _out = output; Directory.CreateDirectory(_root); }
    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static readonly TradingSessionSchedule Plan = new(new[]
    {
        new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    private static readonly DateOnly Day = new(2026, 12, 21);
    private static PlannedSessionWindow London => Plan.WindowsFor(Day).Single(w => w.Key == "London");
    private static DateTime U(int h, int m, double s) => new DateTime(2026, 12, 21, h, m, 0, DateTimeKind.Utc).AddSeconds(s);
    private static string Iso(DateTime t) => t.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    /// <summary>Bridge-Datei wie OF Live Bridge 4: hello, inst, Trades (seq, t, r, p, v, d).</summary>
    private string Bridge(string run, string file, string sessionId, decimal tick, DateTime from, DateTime to, double step, long seq0 = 1, string instrument = "MNQH7",
        string? extraTail = null)
    {
        var dir = Path.Combine(_root, "capture", run);
        Directory.CreateDirectory(dir);
        var sb = new StringBuilder();
        sb.Append("{\"type\":\"hello\",\"schema\":\"atas-live-1\",\"instrument\":\"").Append(instrument).Append("\",\"tickSize\":")
          .Append(tick.ToString(CultureInfo.InvariantCulture)).Append(",\"chartType\":\"TimeFrame\",\"timeFrame\":\"M1\",\"sessionId\":\"").Append(sessionId)
          .Append("\",\"startedUtc\":\"").Append(Iso(from)).Append("\"}\n");
        sb.Append("{\"type\":\"inst\",\"inst\":\"VWAP#2\"}\n");
        long seq = seq0; int i = 0;
        var times = new List<DateTime>();
        for (var t = from; t <= to; t = t.AddSeconds(step)) times.Add(t);
        if (times[^1] < to) times.Add(to);                                   // letzter Trade genau auf „to“
        foreach (var t in times)
        {
            var p = 28270m + (i % 8) * 0.25m;
            sb.Append("{\"type\":\"trade\",\"seq\":").Append(seq++).Append(",\"t\":\"").Append(Iso(t)).Append("\",\"r\":\"").Append(Iso(t.AddMilliseconds(210)))
              .Append("\",\"p\":").Append(p.ToString("0.00", CultureInfo.InvariantCulture)).Append(",\"v\":1,\"d\":\"").Append(i % 3 == 0 ? "Sell" : "Buy").Append("\"}\n");
            i++;
        }
        if (extraTail is not null) sb.Append(extraTail);
        var path = Path.Combine(dir, file);
        File.WriteAllText(path, sb.ToString());
        return path;
    }

    private string CaptureRoot => Path.Combine(_root, "capture");

    /// <summary>v1 exakt wie ForwardIngest: LoadTicks der einen Datei, FwdCoverage, FwdFingerprint.</summary>
    private FwdLedgerEntry V1(PlannedSessionWindow w, string run, string file)
    {
        var ticks = TickSessionInventory.LoadTicks(CaptureRoot, run, file, w.StartUtc, w.EndUtc, "MNQ").Where(t => t.Timestamp < w.EndUtc).ToList();
        var (ok, why) = OrderflowV2Service.FwdCoverage(ticks, w);
        return new FwdLedgerEntry(w.Key, w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ok ? OrderflowV2Service.FwdComplete : OrderflowV2Service.FwdIncompleteS,
            ok ? "lückenlos" : why, run, file, OrderflowV2Service.FwdFingerprint(ticks), "2026-12-21T11:10:00Z", 0, 180, ticks.Count);
    }

    private void LondonWithRestart()
    {
        Bridge("20261221-055153", "source-1.ndjson", "S1", 0.25m, U(7, 40, 0), U(8, 39, 22.265), 7);
        Bridge("20261221-055153", "source-3.ndjson", "S3", 1.5m, U(8, 0, 0), U(11, 0, 0), 30);              // gruppierter Chart: nie Rohstrom
        Bridge("20261221-055153", "source-4.ndjson", "S2", 0.25m, U(8, 39, 37.965), U(11, 0, 30), 7);
    }

    [Fact]
    public void RawFiles_OnlyMnqAtInstrumentTick()
    {
        LondonWithRestart();
        Bridge("20261221-055153", "source-9.ndjson", "S9", 0.25m, U(8, 0, 0), U(8, 1, 0), 5, instrument: "ES");
        var files = BridgeCaptureFiles.RawFiles(CaptureRoot);
        Assert.Equal(new[] { "source-1.ndjson", "source-4.ndjson" }, files.Select(f => f.File).ToArray());
        Assert.Equal(U(8, 39, 22.265), files[0].LastTradeUtc);
        Assert.Equal(U(8, 39, 37.965), files[1].FirstTradeUtc);
    }

    [Fact]
    public void RestartInLondon_V1Incomplete_V2Complete_Abweichend_V1Reproduced()
    {
        LondonWithRestart();
        var w = London;
        var v1 = V1(w, "20261221-055153", "source-4.ndjson");
        Assert.Equal(OrderflowV2Service.FwdIncompleteS, v1.Status);
        Assert.StartsWith("erst ab 08:39:37 UTC", v1.Reason);

        var files = ForwardIngestV2.Touching(BridgeCaptureFiles.RawFiles(CaptureRoot), w);
        var s = ForwardIngestV2.Evaluate(w, files, v1);
        Assert.Equal(OrderflowV2Service.FwdComplete, s.V2Status);
        Assert.Equal("abweichend", s.Difference);
        Assert.Contains("source-1.ndjson", s.Why);
        Assert.Contains("v1 wertet nur", s.Why);
        Assert.True(s.V1Reproduced);                                     // v2-Leser = v1-Leser für die v1-Datei
        var seam = Assert.Single(s.Seams);
        Assert.Equal(15.7, seam.Seconds, 3);
        Assert.False(seam.AboveGap);
        Assert.Empty(s.Gaps);
        Assert.Equal(2, s.Files.Count);
        Assert.True(s.Files.Single(f => f.File == "source-4.ndjson").UsedByV1);
        Assert.All(s.Files, f => Assert.Equal(64, f.Sha256.Length));
        Assert.Equal(180, s.Expected);
        Assert.Equal(180, s.V2Minutes);
    }

    [Fact]
    public void SingleFile_V2StatusEqualsV1Coverage()
    {
        Bridge("run-a", "source-1.ndjson", "S1", 0.25m, U(7, 50, 0), U(11, 0, 30), 11);
        var w = London;
        var v1 = V1(w, "run-a", "source-1.ndjson");
        var s = ForwardIngestV2.Evaluate(w, ForwardIngestV2.Touching(BridgeCaptureFiles.RawFiles(CaptureRoot), w), v1);
        Assert.Equal(v1.Status, s.V2Status);
        Assert.Equal("gleich", s.Difference);
        Assert.Equal(v1.Fingerprint, s.V2Fingerprint);                   // eine Datei: v2-Strom = v1-Strom
        Assert.Equal(v1.Trades, s.V2Trades);
    }

    [Fact]
    public void RealGapOver60s_StaysIncomplete_InV2()
    {
        Bridge("run-a", "source-1.ndjson", "S1", 0.25m, U(7, 50, 0), U(9, 0, 0), 5);
        Bridge("run-a", "source-2.ndjson", "S2", 0.25m, U(9, 2, 0), U(11, 0, 30), 5);    // 120 s ohne Daten
        var w = London;
        var s = ForwardIngestV2.Evaluate(w, ForwardIngestV2.Touching(BridgeCaptureFiles.RawFiles(CaptureRoot), w), V1(w, "run-a", "source-2.ndjson"));
        Assert.Equal(OrderflowV2Service.FwdIncompleteS, s.V2Status);
        Assert.Equal("gleich", s.Difference);
        var g = Assert.Single(s.Gaps);
        Assert.Equal(120, g.Seconds, 3);
        Assert.Contains("Lücke 09:00:00–09:02:00", s.V2Reason);
    }

    [Fact]
    public void SameBridgeSession_ContinuedFile_DuplicatesBySeq_NotLiveSkipped_TruncatedTail()
    {
        // Backend-Neustart: dieselbe ATAS-Instanz (sessionId S1) schreibt in eine neue Datei weiter, die ersten Sekunden doppelt.
        Bridge("run-a", "source-1.ndjson", "S1", 0.25m, U(7, 50, 0), U(9, 0, 0), 5, seq0: 1);
        int n1 = (int)((U(9, 0, 0) - U(7, 50, 0)).TotalSeconds / 5) + 1;
        long seqAt0850 = 1 + (long)((U(8, 50, 0) - U(7, 50, 0)).TotalSeconds / 5);
        var notLive = "{\"type\":\"trade\",\"seq\":999999,\"t\":\"2026-12-21T10:59:59.0000000Z\",\"r\":\"2026-12-21T11:05:00.0000000Z\",\"p\":1.00,\"v\":1,\"d\":\"Buy\"}\n";
        // Endet vor dem Fensterende (10:59:50 ≤ Ende − 60 s erfüllt), damit der Leser die Dateiendzeilen erreicht.
        Bridge("run-b", "source-1.ndjson", "S1", 0.25m, U(8, 50, 0), U(10, 59, 50), 5, seq0: seqAt0850, extraTail: notLive + "{\"type\":\"trade\",\"seq\":1000000,\"t\":\"2026-12");
        var w = London;
        var s = ForwardIngestV2.Evaluate(w, ForwardIngestV2.Touching(BridgeCaptureFiles.RawFiles(CaptureRoot), w), null);
        long overlap = n1 - seqAt0850 + 1;                                // 08:50:00–09:00:00 in beiden Dateien
        Assert.Equal(overlap, s.DuplicatesBySeq);
        Assert.Equal(0, s.DuplicatesByContent);
        Assert.Equal(OrderflowV2Service.FwdComplete, s.V2Status);
        Assert.Single(s.Overlaps);
        Assert.Equal("abweichend", s.Difference);                         // nicht im Register
        Assert.Equal("nicht im Register", s.V1Status);
        Assert.Equal(1, s.NotLive);
        var b = s.Files.Single(f => f.CaptureId == "run-b");
        Assert.Equal(1, b.Broken);
        Assert.True(b.TruncatedTail);
        Assert.Equal(1, b.NotLive);
    }

    [Fact]
    public void Compute_ReadsRegisterOnly_WritesOwnFile()
    {
        LondonWithRestart();
        var repo = Path.Combine(_root, "repo");
        Directory.CreateDirectory(Path.Combine(repo, "config", "propfirms"));
        File.WriteAllText(Path.Combine(repo, "config", "propfirms", "lucid-forward.json"), "{\"freezeUtc\":\"2026-12-18T02:30:00Z\",\"marketClosed\":[]}");
        var reg = Path.Combine(_root, "register", "b-r0");
        Directory.CreateDirectory(reg);
        var ledgerPath = Path.Combine(reg, "ledger.json");
        File.WriteAllText(ledgerPath, JsonSerializer.Serialize(new[] { V1(London, "20261221-055153", "source-4.ndjson") }, new JsonSerializerOptions { WriteIndented = true }));
        var before = File.ReadAllBytes(ledgerPath); var mtime = File.GetLastWriteTimeUtc(ledgerPath);
        var marker = Path.Combine(_root, "forward-register.json");
        File.WriteAllText(marker, JsonSerializer.Serialize(new { registerDir = reg, captureRoot = CaptureRoot }));
        var outPath = Path.Combine(_root, "out", "forward-ingest-v2.json");

        var svc = new ForwardIngestV2(Plan, marker, CaptureRoot, repo, outPath);
        var rep = svc.RunAsync(new DateTimeOffset(2026, 12, 21, 17, 10, 0, TimeSpan.Zero), CancellationToken.None).GetAwaiter().GetResult();

        Assert.Equal(ForwardIngestV2.Version, rep.Version);
        Assert.True(rep.RegisterUnchanged);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(before)).ToLowerInvariant(), rep.LedgerSha256Before);
        Assert.Equal(before, File.ReadAllBytes(ledgerPath));
        Assert.Equal(mtime, File.GetLastWriteTimeUtc(ledgerPath));
        // 18.12. (Fr) und 21.12. (Mo): je London + New York beendet.
        Assert.Equal(4, rep.Sessions);
        var lon = rep.Rows.Single(r => r.Session == "London" && r.Day == "2026-12-21");
        Assert.Equal("abweichend", lon.Difference);
        var ny = rep.Rows.Single(r => r.Session == "NewYork" && r.Day == "2026-12-21");
        Assert.Equal("keine Daten", ny.V2Status);
        Assert.Equal("gleich", ny.Difference);
        Assert.Equal(1, rep.Different);

        var env = svc.Load();
        Assert.True(env.Exists);
        Assert.Equal(rep.Rows.Count, env.Report!.Rows.Count);
        Assert.Equal("abweichend", env.Report.Rows.Single(r => r.Session == "London" && r.Day == "2026-12-21").Difference);
    }

    [Fact]
    public void Save_RefusesRegisterFiles()
    {
        var rep = new ForwardV2Report(ForwardIngestV2.Version, "x", "", "", "", null, null, null, true, "", 0, 0, 0, new(), new());
        Assert.Throws<InvalidOperationException>(() => ForwardIngestV2.Save(Path.Combine(_root, "ledger.json"), rep));
        Assert.Throws<InvalidOperationException>(() => ForwardIngestV2.Save(Path.Combine(_root, "forward-register.json"), rep));
    }

    [Fact]
    public void Load_Missing_HasHint()
    {
        var svc = new ForwardIngestV2(Plan, Path.Combine(_root, "none.json"), CaptureRoot, _root, Path.Combine(_root, "fehlt.json"));
        var env = svc.Load();
        Assert.False(env.Exists);
        Assert.NotNull(env.Hint);
    }

    /// <summary>Echte Capture-Kopien vom 21.12.2026 (nur mit FOB_INGEST_REAL=1; liest das Register nur, schreibt nichts).</summary>
    [Fact]
    public void Real_20261221_LondonAndNewYork()
    {
        if (Environment.GetEnvironmentVariable("FOB_INGEST_REAL") != "1") { _out.WriteLine("übersprungen (FOB_INGEST_REAL != 1)"); return; }
        var marker = ForwardAuto.DefaultMarkerPath();
        var setup = ForwardAuto.LoadSetup(marker);
        Assert.NotNull(setup?.CaptureRoot);
        var (ledger, lp, sha0) = ForwardIngestV2.ReadLedger(marker);
        var files = BridgeCaptureFiles.RawFiles(setup!.CaptureRoot!);
        _out.WriteLine($"Register {lp} sha {sha0}; Rohstrom-Dateien: {string.Join(", ", files.Select(f => $"{f.CaptureId}/{f.File} {f.FirstTradeUtc:HH:mm:ss.fff}–{f.LastTradeUtc:HH:mm:ss.fff}"))}");
        foreach (var w in Plan.WindowsFor(Day))
        {
            var v1 = ledger.FirstOrDefault(e => e.Session == w.Key && e.Day == "2026-12-21");
            var s = ForwardIngestV2.Evaluate(w, ForwardIngestV2.Touching(files, w), v1);
            _out.WriteLine(JsonSerializer.Serialize(s, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            if (v1 is not null) Assert.True(s.V1Reproduced, s.V1ReproducedNote);
        }
        var (_, _, sha1) = ForwardIngestV2.ReadLedger(marker);
        Assert.Equal(sha0, sha1);
    }
}
