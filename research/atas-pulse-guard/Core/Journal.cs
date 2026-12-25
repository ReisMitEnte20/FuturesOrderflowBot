using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PulseSim;

/// <summary>Die drei getrennten Fill-Namen – nie vermischen.</summary>
public static class FillKinds
{
    /// <summary>Vom ATAS-Simulator bestätigte Ausführung (MyTrade). Wird NIE durch einen Modellpreis ersetzt.</summary>
    public const string AtasDemo = "ATAS-Demo-Fill";
    /// <summary>Preis des Rechenmodells (Open der nächsten Minute ± Slippage, Ausstieg nach V1-Regel auf Minutenkerzen).</summary>
    public const string Model = "Modell-Fill";
    /// <summary>Kontoregeln (LucidFlex) auf die Trades angewendet – reine Rechnung, kein Fill.</summary>
    public const string LucidSim = "Lucid-Kontosimulation";
}

/// <summary>Eine Journalzeile (JSONL). T = Wanduhr UTC beim Eintrag, Mt = Marktzeit (letzter Trade / Kerzenschluss), wenn bekannt.</summary>
public sealed record DemoEvent
{
    public string T { get; init; } = "";
    public string Type { get; init; } = "";
    public string? Mt { get; init; }
    public string? Sig { get; init; }
    public string? Kind { get; init; }
    public string? Session { get; init; }
    public string? Day { get; init; }
    public string? Side { get; init; }
    public string? Tag { get; init; }
    public string? FillKind { get; init; }
    public int? Qty { get; init; }
    public decimal? Px { get; init; }
    public decimal? Ref { get; init; }
    public decimal? Stop { get; init; }
    public decimal? Target { get; init; }
    public decimal? Fee { get; init; }
    public string? FeeSource { get; init; }
    public string? Reason { get; init; }
    public string? Text { get; init; }
    public string[]? Blockers { get; init; }
    public Dictionary<string, string>? Info { get; init; }
}

/// <summary>Kopfdaten eines Laufs (run.json). Keine Kontonummer, kein Name – nur gehashte Simulator-Kennung.</summary>
public sealed record DemoRunInfo
{
    public string RunId { get; init; } = "";
    public string StrategyId { get; init; } = "";
    public string StrategyVersion { get; init; } = "";
    public string AdapterVersion { get; init; } = "";
    public string Contract { get; init; } = "";
    public decimal TickSize { get; init; }
    public string DataSource { get; init; } = "";
    public string SimulatorId { get; init; } = "";
    public string SessionPlan { get; init; } = "";
    public string StartedUtc { get; init; } = "";
    public string Machine { get; init; } = "lokal";
}

/// <summary>Offene eigene Position (open-position.json) für den Abgleich nach Neustart. Gelöscht, sobald flach.</summary>
public sealed record OpenPositionRecord(string SignalId, string Kind, string Session, string Day, bool Long, int Qty, decimal AvgFill, decimal Stop, decimal Target,
    string CloseOutUtc, string SimulatorId, string Contract, string EntryTag, string StopTag, string TargetTag, string RunId);

public static class DemoJson
{
    public static readonly JsonSerializerOptions Opt = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
    };
    public static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}

/// <summary>
/// Persistentes, neustartfestes Journal: &lt;root&gt;/runs/&lt;runId&gt;/{run.json, events.jsonl, bars.jsonl, ticks.jsonl}, &lt;root&gt;/claims/&lt;signalId&gt;.claim,
/// &lt;root&gt;/open-position.json, &lt;root&gt;/status.json. Jede Zeile wird sofort geschrieben und geleert (Absturz verliert höchstens die laufende Zeile).
/// </summary>
public sealed class DemoJournal : IDisposable
{
    private readonly object _gate = new();
    private readonly StreamWriter _events, _bars, _ticks;
    public string Root { get; }
    public string RunDir { get; }
    public string RunId { get; }

    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FOB", "atas-demo");

    public DemoJournal(string root, DemoRunInfo info)
    {
        Root = root; RunId = info.RunId;
        RunDir = Path.Combine(root, "runs", info.RunId);
        Directory.CreateDirectory(RunDir);
        Directory.CreateDirectory(Path.Combine(root, "claims"));
        File.WriteAllText(Path.Combine(RunDir, "run.json"), JsonSerializer.Serialize(info, DemoJson.Opt), new UTF8Encoding(false));
        _events = Open("events.jsonl"); _bars = Open("bars.jsonl"); _ticks = Open("ticks.jsonl");
    }

    private StreamWriter Open(string name) =>
        new(new FileStream(Path.Combine(RunDir, name), FileMode.Append, FileAccess.Write, FileShare.Read), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

    public static string NewRunId(DateTimeOffset now) => "run-" + now.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..6];

    public void Write(DemoEvent e) { lock (_gate) _events.WriteLine(JsonSerializer.Serialize(e, DemoJson.Opt)); }

    /// <summary>Geschlossene 1m-Kerze mit Footprint (Preis, Bid, Ask) – Grundlage für Replay und Shadow-Nachrechnung.</summary>
    public void WriteBar(DateTimeOffset openUtc, decimal o, decimal h, decimal l, decimal c, decimal v, IEnumerable<(decimal P, decimal B, decimal A)>? fp, bool live)
    {
        var sb = new StringBuilder(256);
        sb.Append("{\"t\":\"").Append(DemoJson.Iso(openUtc)).Append("\",\"o\":").Append(N(o)).Append(",\"h\":").Append(N(h)).Append(",\"l\":").Append(N(l))
          .Append(",\"c\":").Append(N(c)).Append(",\"v\":").Append(N(v)).Append(",\"live\":").Append(live ? "true" : "false");
        if (fp is not null)
        {
            sb.Append(",\"fp\":[");
            bool first = true;
            foreach (var (p, b, a) in fp) { if (!first) sb.Append(','); first = false; sb.Append('[').Append(N(p)).Append(',').Append(N(b)).Append(',').Append(N(a)).Append(']'); }
            sb.Append(']');
        }
        sb.Append('}');
        lock (_gate) _bars.WriteLine(sb.ToString());
    }

    /// <summary>Einzelner Trade aus dem Echtzeit-Feed (Marktzeit, Preis, Volumen, Aggressor B/S/-).</summary>
    public void WriteTick(DateTimeOffset t, decimal p, decimal v, char aggressor)
    {
        lock (_gate) _ticks.WriteLine("{\"t\":\"" + DemoJson.Iso(t) + "\",\"p\":" + N(p) + ",\"v\":" + N(v) + ",\"d\":\"" + aggressor + "\"}");
    }

    /// <summary>Signal-Id atomar beanspruchen (Datei neu anlegen). false = schon von einem anderen Chart oder früheren Lauf beansprucht → nie erneut senden.</summary>
    public bool TryClaim(string signalId, string text) => TryClaim(Root, signalId, text);

    public static bool TryClaim(string root, string signalId, string text)
    {
        var dir = Path.Combine(root, "claims");
        Directory.CreateDirectory(dir);
        try
        {
            using var fs = new FileStream(Path.Combine(dir, signalId + ".claim"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            var b = new UTF8Encoding(false).GetBytes(text);
            fs.Write(b, 0, b.Length);
            return true;
        }
        catch (IOException) { return false; }
    }

    public static bool IsClaimed(string root, string signalId) => File.Exists(Path.Combine(root, "claims", signalId + ".claim"));

    public void SaveOpenPosition(OpenPositionRecord? r)
    {
        var p = Path.Combine(Root, "open-position.json");
        lock (_gate)
        {
            if (r is null) { if (File.Exists(p)) File.Delete(p); return; }
            var tmp = p + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(r, DemoJson.Opt), new UTF8Encoding(false));
            File.Move(tmp, p, overwrite: true);
        }
    }

    public static OpenPositionRecord? LoadOpenPosition(string root)
    {
        var p = Path.Combine(root, "open-position.json");
        if (!File.Exists(p)) return null;
        try { return JsonSerializer.Deserialize<OpenPositionRecord>(File.ReadAllText(p), DemoJson.Opt); } catch (JsonException) { return null; }
    }

    /// <summary>Momentaufnahme für „Jetzt“ im Dashboard (status.json, atomar ersetzt).</summary>
    public void SaveStatus(object status)
    {
        var p = Path.Combine(Root, "status.json");
        var tmp = p + ".tmp";
        lock (_gate)
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(status, DemoJson.Opt), new UTF8Encoding(false));
            File.Move(tmp, p, overwrite: true);
        }
    }

    private static string N(decimal d) => d.ToString(CultureInfo.InvariantCulture);

    /// <summary>Zeilen lesen, während ATAS weiterschreibt (FileShare.ReadWrite, streamend). Unvollständige letzte Zeile wird übersprungen.</summary>
    public static IEnumerable<string> ReadLines(string path)
    {
        if (!File.Exists(path)) yield break;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var r = new StreamReader(fs, new UTF8Encoding(false));
        string? line;
        while ((line = r.ReadLine()) is not null)
        {
            if (line.Length == 0 || line[^1] != '}') continue;
            yield return line;
        }
    }

    public static IEnumerable<DemoEvent> ReadEvents(string runDir)
    {
        foreach (var l in ReadLines(Path.Combine(runDir, "events.jsonl")))
        {
            DemoEvent? e;
            try { e = JsonSerializer.Deserialize<DemoEvent>(l, DemoJson.Opt); } catch (JsonException) { continue; }
            if (e is not null) yield return e;
        }
    }

    public void Dispose()
    {
        lock (_gate) { _events.Dispose(); _bars.Dispose(); _ticks.Dispose(); }
    }
}

public sealed class DemoOrderLock : IDisposable
{
    private FileStream? _fs;
    private DemoOrderLock(FileStream fs) { _fs = fs; }

    public static DemoOrderLock? TryAcquire(string root, string simulatorId, string owner)
    {
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "order-instance-" + simulatorId + ".lock");
        try
        {
            var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            fs.SetLength(0);
            var b = System.Text.Encoding.UTF8.GetBytes(owner);
            fs.Write(b, 0, b.Length); fs.Flush(true);
            return new DemoOrderLock(fs);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public void Dispose() { _fs?.Dispose(); _fs = null; }
}

