using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Application.Sessions;
using TradingBot.DevDashboard.Services.Live;
using TradingBot.TickStore;

namespace TradingBot.DevDashboard.Services.Research;

// Forward-Import v2 (docs/FORWARD_INGEST_V2.md): reine ZUSATZBEWERTUNG je Vorwärtssession über ALLE Aufnahmedateien (Bridge-Neustarts
// beginnen neue Dateien). Liest das eingefrorene Register (ledger.json) nur, schreibt ausschließlich die eigene Datei
// (%APPDATA%\FOB\forward-ingest-v2.json). v1 (Forward.cs, ForwardIngest) bleibt maßgeblich für Gate T, Kontostart und Konto.
// Keine Orders, keine Broker-Verbindung, keine Strategieauswertung – nur Datenvollständigkeit.

public sealed record ForwardV2Gap(string FromUtc, string ToUtc, double Seconds, string Where);
public sealed record ForwardV2Seam(string Before, string After, string LastBeforeUtc, string FirstAfterUtc, double Seconds, bool AboveGap);
public sealed record ForwardV2Overlap(string A, string B, string FromUtc, string ToUtc, double Seconds);
public sealed record ForwardV2File(string CaptureId, string File, string? BridgeSessionId, long Bytes, string Sha256, string? FirstTradeUtc, string? LastTradeUtc,
    long InWindow, long Kept, long DuplicatesRemoved, long Unsorted, long Broken, bool TruncatedTail, long NotLive, string? FirstInWindowUtc, string? LastInWindowUtc,
    bool UsedByV1);
public sealed record ForwardV2Session(string Session, string Label, string Day, string StartUtc, string EndUtc,
    string V1Status, string? V1Reason, string? V1Source, long? V1Trades, int? V1Minutes, string? V1Fingerprint, bool? V1Reproduced, string? V1ReproducedNote,
    string V2Status, string V2Reason, long V2Trades, int V2Minutes, int Expected, double CoveragePct, string V2Fingerprint,
    string Difference, string Why, long Duplicates, long DuplicatesBySeq, long DuplicatesByContent, long Conflicts, long Unsorted, long Broken, long NotLive,
    List<ForwardV2Gap> Gaps, List<ForwardV2Seam> Seams, List<ForwardV2Overlap> Overlaps, List<ForwardV2File> Files);
public sealed record ForwardV2Report(string Version, string GeneratedUtc, string Rules, string Authority, string CaptureRoot, string? LedgerPath,
    string? LedgerSha256Before, string? LedgerSha256After, bool RegisterUnchanged, string FreezeUtc, int Sessions, int Same, int Different,
    List<ForwardV2Session> Rows, List<string> Notes);
public sealed record ForwardV2Envelope(bool Exists, string Path, ForwardV2Report? Report, string? Hint);

/// <summary>Bridge-Mitschnitte (&lt;captureRoot&gt;/&lt;run&gt;/source-*.ndjson) als Merger-Quellen: nur Rohstrom (MNQ, Instrument-Tickgröße),
/// nur Live-Trades (Empfang − Marktzeit ≤ 30 s, wie v1), Domäne = Bridge-sessionId, Sequenz = seq.</summary>
public static class BridgeCaptureFiles
{
    public sealed record Info(string CaptureId, string File, string Path, string? SessionId, string? Instrument, decimal? TickSize, long Bytes, DateTime LastWriteUtc,
        DateTime? FirstTradeUtc, DateTime? LastTradeUtc);

    private static readonly Dictionary<string, (long Len, DateTime W, Info I)> InfoCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (long Len, DateTime W, string Sha)> ShaCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object CacheLock = new();

    /// <summary>Alle Rohstrom-Dateien (gleiche Auswahl wie v1: hello.instrument beginnt mit MNQ, hello.tickSize = Instrument-Tick).</summary>
    public static List<Info> RawFiles(string captureRoot, decimal instrumentTick = 0.25m)
    {
        var res = new List<Info>();
        foreach (var id in AtasCaptureReader.List(captureRoot))
            foreach (var f in Directory.EnumerateFiles(Path.Combine(captureRoot, id), "source-*.ndjson").OrderBy(x => x, StringComparer.Ordinal))
                if (Describe(id, f) is { } i && i.Instrument is { } ins && ins.StartsWith("MNQ", StringComparison.OrdinalIgnoreCase) && i.TickSize == instrumentTick)
                    res.Add(i);
        return res;
    }

    /// <summary>Kopfzeile + erster/letzter Trade (Anfang streamend, Ende über das Dateiende) – je Dateistand zwischengespeichert.</summary>
    public static Info? Describe(string captureId, string path)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists) return null;
        lock (CacheLock)
            if (InfoCache.TryGetValue(path, out var c) && c.Len == fi.Length && c.W == fi.LastWriteTimeUtc) return c.I;
        string? sid = null, ins = null; decimal? tick = null; DateTime? first = null;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
        using (var sr = new StreamReader(fs, Encoding.UTF8))
        {
            var hello = sr.ReadLine();
            if (hello is null || !hello.StartsWith("{\"type\":\"hello\"", StringComparison.Ordinal)) return null;
            try
            {
                using var d = JsonDocument.Parse(hello);
                var e = d.RootElement;
                string? S(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                sid = S("sessionId"); ins = S("instrument");
                tick = e.TryGetProperty("tickSize", out var ts) && ts.ValueKind == JsonValueKind.Number ? ts.GetDecimal() : null;
            }
            catch (JsonException) { return null; }
            while (sr.ReadLine() is { } line)
                if (line.StartsWith("{\"type\":\"trade\"", StringComparison.Ordinal) && Time(line, "\"t\":\"") is { } t) { first = t; break; }
        }
        var info = new Info(captureId, Path.GetFileName(path), path, sid, ins, tick, fi.Length, fi.LastWriteTimeUtc, first, first is null ? null : LastTrade(path));
        lock (CacheLock) InfoCache[path] = (fi.Length, fi.LastWriteTimeUtc, info);
        return info;
    }

    private static DateTime? LastTrade(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        for (long take = 1 << 18; ; take *= 4)
        {
            long len = fs.Length, n = Math.Min(len, take);
            fs.Seek(len - n, SeekOrigin.Begin);
            var buf = new byte[n];
            fs.ReadExactly(buf);
            var lines = Encoding.UTF8.GetString(buf).Split('\n');
            for (int i = lines.Length - 1; i >= (n < len ? 1 : 0); i--)
            {
                var l = lines[i].TrimEnd('\r');
                if (l.StartsWith("{\"type\":\"trade\"", StringComparison.Ordinal) && l.EndsWith('}') && Time(l, "\"t\":\"") is { } t) return t;
            }
            if (n >= len || take >= 1 << 26) return null;
        }
    }

    public static string Sha256(string path)
    {
        var fi = new FileInfo(path);
        lock (CacheLock)
            if (ShaCache.TryGetValue(path, out var c) && c.Len == fi.Length && c.W == fi.LastWriteTimeUtc) return c.Sha;
        string sha;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
            sha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
        lock (CacheLock) ShaCache[path] = (fi.Length, fi.LastWriteTimeUtc, sha);
        return sha;
    }

    public static MergeSource Source(Info i) => new($"{i.CaptureId}/{i.File}", () => Read(i.Path), i.SessionId);

    /// <summary>Trade-Zeilen streamend. Andere vollständige Zeilentypen werden nicht gemeldet; eine Zeile ohne schließende Klammer
    /// (abgeschnitten) oder ein Trade ohne lesbare Zeit/Preis/Menge = Broken; nicht live (Empfang fehlt oder &gt; 30 s nach Marktzeit) = Skipped.</summary>
    public static IEnumerable<MergeRecord> Read(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);
        using var sr = new StreamReader(fs, Encoding.UTF8, false, 1 << 20);
        while (sr.ReadLine() is { } line)
        {
            if (line.Length == 0) continue;
            if (!line.EndsWith('}')) { yield return MergeRecord.Broken; continue; }
            if (!line.StartsWith("{\"type\":\"trade\"", StringComparison.Ordinal)) continue;
            yield return ParseTrade(line);
        }
    }

    public static MergeRecord ParseTrade(string line)
    {
        if (Time(line, "\"t\":\"") is not { } t) return MergeRecord.Broken;
        var r = Time(line, "\"r\":\"");
        if (r is null || (r.Value - t).TotalSeconds > TradingBot.DevDashboard.Services.Mtf.TickSessionInventory.LiveLagSeconds) return MergeRecord.Skipped;
        if (Num(line, "\"p\":") is not { } p || Num(line, "\"v\":") is not { } v) return MergeRecord.Broken;
        var d = Str(line, "\"d\":\"");
        var side = d == "Buy" ? Aggressor.Buy : d == "Sell" ? Aggressor.Sell : Aggressor.Unknown;
        long? seq = Num(line, "\"seq\":") is { } s && s == decimal.Truncate(s) ? (long)s : null;
        return MergeRecord.Trade(new Tick(t, p, v, side), seq);
    }

    private static string? Str(string line, string key)
    {
        int i = line.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        i += key.Length;
        int j = line.IndexOf('"', i);
        return j > i ? line[i..j] : null;
    }

    /// <summary>Zeit wie v1 (DateTimeOffset, als UTC angenommen und nach UTC gewandelt).</summary>
    private static DateTime? Time(string line, string key) =>
        Str(line, key) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var v)
            ? v.UtcDateTime : null;

    private static decimal? Num(string line, string key)
    {
        int i = line.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        i += key.Length;
        int e = i;
        while (e < line.Length && (char.IsDigit(line[e]) || line[e] is '.' or '-' or '+' or 'e' or 'E')) e++;
        return decimal.TryParse(line.AsSpan(i, e - i), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }
}

/// <summary>Berechnung, Speicherung und API der v2-Zusatzbewertung.</summary>
public sealed class ForwardIngestV2
{
    public const string Version = "forward-ingest-v2.0";
    public const string Rules =
        "Alle Rohstrom-Dateien (MNQ, Tick 0,25, live ≤ 30 s) aller Mitschnitte, die das Sessionfenster berühren, werden chronologisch zusammengeführt. " +
        "Duplikate: gleiche Bridge-sessionId + seq, sonst multiset-genau nach (Zeit, Preis, Menge, Aggressor). " +
        "vollständig = erster Trade ≤ Start + 60 s, letzter ≥ Ende − 60 s, keine Lücke > 60 s im zusammengeführten Strom (Grenzen wie v1/FwdCoverage).";
    public const string Authority = "v1 (eingefrorenes Register) bleibt maßgeblich für Gate T, Kontostart und Konto. v2 ist eine transparente Zusatzbewertung und verändert das Register nicht.";

    private readonly TradingSessionSchedule _plan;
    private readonly string _markerPath, _captureRoot, _repoRoot, _outputPath;
    private readonly SemaphoreSlim _one = new(1, 1);

    public ForwardIngestV2(TradingSessionSchedule plan, string markerPath, string captureRoot, string repoRoot, string outputPath)
    {
        _plan = plan; _markerPath = markerPath; _captureRoot = captureRoot; _repoRoot = repoRoot; _outputPath = outputPath;
    }

    public string OutputPath => _outputPath;

    public static string DefaultOutputPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FOB", "forward-ingest-v2.json");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static string Iso(DateTime t) => DateTime.SpecifyKind(t, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    private static string Iso(DateTimeOffset t) => Iso(t.UtcDateTime);

    /// <summary>Fingerabdruck wie v1 (FwdFingerprint): SHA256 über „UtcTicks;Preis;Menge;Aggressor\n“, erste 16 Hex-Zeichen – streamend.</summary>
    public sealed class Fingerprint : IDisposable
    {
        private readonly IncrementalHash _h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public long Count { get; private set; }
        public void Add(in Tick t)
        {
            _h.AppendData(Encoding.UTF8.GetBytes($"{t.TimeUtc.Ticks};{t.Price.ToString(CultureInfo.InvariantCulture)};{t.Qty.ToString(CultureInfo.InvariantCulture)};{(int)t.Side}\n"));
            Count++;
        }
        public string Hex() => Convert.ToHexString(_h.GetHashAndReset())[..16];
        public void Dispose() => _h.Dispose();
    }

    /// <summary>Eine Session über die gegebenen Dateien bewerten (rein bis auf das Lesen der Dateien). <paramref name="v1"/> = Registereintrag oder null.</summary>
    public static ForwardV2Session Evaluate(PlannedSessionWindow w, IReadOnlyList<BridgeCaptureFiles.Info> files, FwdLedgerEntry? v1, bool hashFiles = true)
    {
        var sources = files.Select(BridgeCaptureFiles.Source).ToList();
        int v1Idx = v1 is null ? -1 : files.ToList().FindIndex(f => f.CaptureId == v1.CaptureId && f.File == v1.SourceFile);
        using var fpAll = new Fingerprint();
        using var fpV1 = new Fingerprint();
        var opt = new SequenceMergeOptions(w.StartUtc.UtcDateTime, w.EndUtc.UtcDateTime);
        var rep = TickSequenceMerger.Analyze(sources, opt, t => fpAll.Add(t), (i, t) => { if (i == v1Idx) fpV1.Add(t); });
        string v2Fp = fpAll.Hex(), v1Fp = fpV1.Hex();

        string v2Status = rep.Count == 0 ? "keine Daten" : rep.Complete ? OrderflowV2Service.FwdComplete : OrderflowV2Service.FwdIncompleteS;
        string v2Reason = rep.Count == 0 ? (files.Count == 0 ? "keine Aufnahmedatei berührt das Fenster" : "keine Live-Rohtrades im Fenster")
            : rep.Complete ? $"lückenlos über {rep.Sources.Count(s => s.InWindow > 0)} Datei(en), {rep.MinutesWithTrades} von {rep.MinutesExpected} Minuten mit Trades" : rep.Verdict;

        string v1Status = v1?.Status ?? "nicht im Register";
        bool? reproduced = null; string? repNote = null;
        if (v1 is not null)
        {
            if (v1Idx < 0) repNote = "v1-Quelldatei nicht (mehr) im Mitschnittordner";
            else
            {
                reproduced = v1Fp == v1.Fingerprint;
                repNote = reproduced == true ? $"v1-Fingerabdruck aus {v1.CaptureId}/{v1.SourceFile} reproduziert ({v1Fp})"
                    : $"v1-Fingerabdruck NICHT reproduziert (Register {v1.Fingerprint}, jetzt {v1Fp}) – Datei seit dem Import verändert?";
            }
        }

        var seamText = rep.Seams.Count == 0 ? "keine Übergänge"
            : string.Join("; ", rep.Seams.Select(s => $"{s.Before} → {s.After}: {s.LastBeforeUtc:HH:mm:ss.fff}→{s.FirstAfterUtc:HH:mm:ss.fff} ({s.Seconds:0.0} s{(s.AboveGap ? ", > 60 s" : "")})"));
        string diff, why;
        bool v1Ok = v1?.Status == OrderflowV2Service.FwdComplete, v2Ok = rep.Complete;
        if (v1 is null && rep.Count == 0) { diff = "gleich"; why = "weder im Register noch Daten vorhanden"; }
        else if (v1 is null) { diff = "abweichend"; why = $"nicht im eingefrorenen Register (v1 hat diese Session nicht abgeschlossen); v2: {v2Reason}"; }
        else if (v1Ok == v2Ok) { diff = "gleich"; why = v2Ok ? "beide vollständig" : $"beide unvollständig – v1: {v1.Reason}; v2: {v2Reason}"; }
        else if (!v1Ok && v2Ok)
        {
            diff = "abweichend";
            why = $"v1 wertet nur {v1.CaptureId}/{v1.SourceFile} aus ({v1.Reason}). v2 führt {rep.Sources.Count(s => s.InWindow > 0)} Dateien zusammen; Übergänge: {seamText}; " +
                  "keine Lücke > 60 s, Anfang/Ende abgedeckt.";
        }
        else { diff = "abweichend"; why = $"v1 vollständig, v2 nicht: {v2Reason} (Dateien seit dem v1-Import verändert oder entfernt?)"; }

        var fileRows = new List<ForwardV2File>();
        for (int i = 0; i < files.Count; i++)
        {
            var f = files[i]; var s = rep.Sources[i];
            fileRows.Add(new ForwardV2File(f.CaptureId, f.File, f.SessionId, f.Bytes, hashFiles ? BridgeCaptureFiles.Sha256(f.Path) : "",
                f.FirstTradeUtc is { } a ? Iso(a) : null, f.LastTradeUtc is { } b ? Iso(b) : null, s.InWindow, s.Kept, s.DuplicatesRemoved, s.Unsorted, s.Broken,
                s.TruncatedTail, s.Skipped, s.FirstUtc is { } c ? Iso(c) : null, s.LastUtc is { } d ? Iso(d) : null, i == v1Idx));
        }

        return new ForwardV2Session(w.Key, w.Label, w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Iso(w.StartUtc), Iso(w.EndUtc),
            v1Status, v1?.Reason, v1 is null ? null : $"{v1.CaptureId}/{v1.SourceFile}", v1?.Trades, v1?.Minutes, v1?.Fingerprint, reproduced, repNote,
            v2Status, v2Reason, rep.Count, rep.MinutesWithTrades, rep.MinutesExpected, rep.CoveragePct, v2Fp, diff, why,
            rep.DuplicatesRemoved, rep.DuplicatesBySeq, rep.DuplicatesByContent, rep.Conflicts, rep.Unsorted, rep.Broken, rep.Skipped,
            rep.Gaps.Select(g => new ForwardV2Gap(Iso(g.FromUtc), Iso(g.ToUtc), g.Seconds, g.Where)).ToList(),
            rep.Seams.Select(s => new ForwardV2Seam(s.Before, s.After, Iso(s.LastBeforeUtc), Iso(s.FirstAfterUtc), s.Seconds, s.AboveGap)).ToList(),
            rep.Overlaps.Select(o => new ForwardV2Overlap(o.A, o.B, Iso(o.FromUtc), Iso(o.ToUtc), o.Seconds)).ToList(), fileRows);
    }

    /// <summary>Dateien, deren Trade-Zeitraum das Fenster berührt (Dateien ohne Trades nie).</summary>
    public static List<BridgeCaptureFiles.Info> Touching(IEnumerable<BridgeCaptureFiles.Info> files, PlannedSessionWindow w) =>
        files.Where(f => f.FirstTradeUtc is { } a && f.LastTradeUtc is { } b && a < w.EndUtc.UtcDateTime && b >= w.StartUtc.UtcDateTime)
            .OrderBy(f => f.FirstTradeUtc).ThenBy(f => f.CaptureId, StringComparer.Ordinal).ThenBy(f => f.File, StringComparer.Ordinal).ToList();

    /// <summary>Register nur lesen (FileShare.ReadWrite). Liefert Einträge, Pfad und SHA256 der Datei.</summary>
    public static (List<FwdLedgerEntry> Ledger, string? Path, string? Sha) ReadLedger(string markerPath)
    {
        var setup = ForwardAuto.LoadSetup(markerPath);
        if (setup?.RegisterDir is not { } dir) return (new(), null, null);
        var p = Path.Combine(dir, "ledger.json");
        if (!File.Exists(p)) return (new(), p, null);
        byte[] data;
        using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var ms = new MemoryStream()) { fs.CopyTo(ms); data = ms.ToArray(); }
        var list = JsonSerializer.Deserialize<List<FwdLedgerEntry>>(data, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        return (list, p, Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant());
    }

    private (DateTimeOffset Freeze, HashSet<string> Closed) ReadFreeze()
    {
        var p = Path.Combine(_repoRoot, "config", "propfirms", "lucid-forward.json");
        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var d = JsonDocument.Parse(fs);
        var r = d.RootElement;
        var freeze = DateTimeOffset.Parse(r.GetProperty("freezeUtc").GetString()!, CultureInfo.InvariantCulture);
        var closed = r.TryGetProperty("marketClosed", out var mc) && mc.ValueKind == JsonValueKind.Array
            ? mc.EnumerateArray().Select(x => x.GetString() ?? "").ToHashSet(StringComparer.Ordinal) : new HashSet<string>();
        return (freeze, closed);
    }

    /// <summary>Alle beendeten Vorwärtssessions (ab Freeze, Sessionende + 5 min vorbei, keine Börsenschließtage) bewerten. Schreibt nichts.</summary>
    public ForwardV2Report Compute(DateTimeOffset now)
    {
        var (freeze, closed) = ReadFreeze();
        var (ledger, ledgerPath, shaBefore) = ReadLedger(_markerPath);
        var files = BridgeCaptureFiles.RawFiles(_captureRoot);
        var notes = new List<string>();
        var rows = new List<ForwardV2Session>();
        foreach (var w in _plan.WindowsBetween(DateOnly.FromDateTime(freeze.UtcDateTime), DateOnly.FromDateTime(now.UtcDateTime)).OrderBy(x => x.StartUtc))
        {
            if (w.StartUtc < freeze || now < w.EndUtc.AddMinutes(5) || closed.Contains(w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))) continue;
            var v1 = ledger.FirstOrDefault(e => e.Session == w.Key && e.Day == w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            rows.Add(Evaluate(w, Touching(files, w), v1));
        }
        var (_, _, shaAfter) = ReadLedger(_markerPath);
        if (ledgerPath is null) notes.Add("Keine Festlegung des zentralen Registers gefunden – v1-Spalte leer.");
        if (shaBefore != shaAfter) notes.Add("Register hat sich während der Berechnung geändert (laufender v1-Import?) – v1-Spalte kann veraltet sein.");
        notes.Add($"{files.Count} Rohstrom-Datei(en) im Mitschnittordner; Sessions ohne berührende Datei erscheinen als „keine Daten“.");
        return new ForwardV2Report(Version, Iso(now), Rules, Authority, _captureRoot, ledgerPath, shaBefore, shaAfter, shaBefore == shaAfter, Iso(freeze),
            rows.Count, rows.Count(r => r.Difference == "gleich"), rows.Count(r => r.Difference != "gleich"), rows, notes);
    }

    /// <summary>Berechnen und atomar in die eigene v2-Datei schreiben (niemals in das Register).</summary>
    public async Task<ForwardV2Report> RunAsync(DateTimeOffset now, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            var rep = await Task.Run(() => Compute(now), ct);
            Save(_outputPath, rep);
            return rep;
        }
        finally { _one.Release(); }
    }

    public static void Save(string path, ForwardV2Report rep)
    {
        if (Path.GetFileName(path).Equals("ledger.json", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).Equals("forward-register.json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("v2 schreibt nie in das Register oder die Festlegung.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(rep, Json));
        File.Move(tmp, path, overwrite: true);
    }

    public ForwardV2Envelope Load()
    {
        if (!File.Exists(_outputPath)) return new(false, _outputPath, null, "Noch nicht berechnet – POST /api/forward/v2/run (nur lokal) rechnet und speichert.");
        using var fs = new FileStream(_outputPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var rep = JsonSerializer.Deserialize<ForwardV2Report>(fs, Json);
        return new(rep is not null, _outputPath, rep, rep is null ? "Datei unlesbar" : null);
    }

    /// <summary>API: GET /api/forward/v2/compare (gespeicherter Stand, read-only), POST /api/forward/v2/run (nur Loopback; rechnet, schreibt nur die v2-Datei).</summary>
    public static void Map(WebApplication app, ForwardIngestV2 svc, string corsPolicy)
    {
        var g = app.MapGroup("/api/forward/v2").RequireCors(corsPolicy);
        g.MapGet("/compare", () => Results.Ok(svc.Load()));
        g.MapPost("/run", async (HttpContext ctx, CancellationToken ct) =>
        {
            if (ctx.Connection.RemoteIpAddress is not { } ip || !IPAddress.IsLoopback(ip))
                return Results.Json(new { error = "nur lokal" }, statusCode: StatusCodes.Status403Forbidden);
            var rep = await svc.RunAsync(DateTimeOffset.UtcNow, ct);
            return Results.Ok(new ForwardV2Envelope(true, svc.OutputPath, rep, null));
        });
    }
}
