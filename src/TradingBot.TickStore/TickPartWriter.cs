using System.Text;

namespace TradingBot.TickStore;

public enum AddResult { Written, Older }

/// <summary>Schreibt Ticks einer Quelle (z. B. „live“ oder „hist“) vorwärts in eine Teil-Datei je Handelstag:
/// <c>&lt;root&gt;/&lt;kontrakt&gt;/parts/&lt;tag&gt;/&lt;quelle&gt;-&lt;start&gt;.jsonl</c>. Jede Teil-Datei ist zeitlich sortiert;
/// ältere Ticks als der zuletzt geschriebene werden gezählt und nicht geschrieben. Zusammenführen und Duplikate: <see cref="TickDayMerger"/>.</summary>
public sealed class TickPartWriter : IDisposable
{
    private readonly string _root, _contract, _source;
    private readonly CmeCalendar _cal;
    private readonly object _gate = new();
    private StreamWriter? _w;
    private DateOnly _day;
    private DateTime _last = DateTime.MinValue;
    private int _unflushed;

    public long Written { get; private set; }
    public long Older { get; private set; }
    public DateTime? LastUtc => _last == DateTime.MinValue ? null : _last;
    public string? CurrentFile { get; private set; }
    public DateOnly? CurrentDay => _w is null ? null : _day;
    /// <summary>Handelstage, für die diese Instanz Teil-Dateien geschrieben hat.</summary>
    public HashSet<DateOnly> Touched { get; } = new();

    public TickPartWriter(string root, string contract, string source, CmeCalendar cal)
    {
        _root = root; _contract = TickPaths.Safe(contract); _source = TickPaths.Safe(source); _cal = cal;
    }

    public AddResult Add(in Tick t)
    {
        lock (_gate)
        {
            if (t.TimeUtc < _last) { Older++; return AddResult.Older; }
            var day = _cal.TradingDay(t.TimeUtc);
            if (_w is null || day != _day) Open(day);
            _w!.Write(TickLine.Format(t));
            _w.Write('\n');
            _last = t.TimeUtc;
            Written++;
            if (++_unflushed >= 500) FlushLocked();
            return AddResult.Written;
        }
    }

    public void Flush() { lock (_gate) FlushLocked(); }

    /// <summary>Aktuelle Teil-Datei schließen (z. B. vor dem Zusammenführen eines abgeschlossenen Tages).</summary>
    public void CloseFile() { lock (_gate) { FlushLocked(); _w?.Dispose(); _w = null; CurrentFile = null; } }

    private void FlushLocked() { _w?.Flush(); _unflushed = 0; }

    private void Open(DateOnly day)
    {
        FlushLocked();
        _w?.Dispose();
        var dir = TickPaths.PartDir(_root, _contract, day);
        Directory.CreateDirectory(dir);
        CurrentFile = Path.Combine(dir, $"{_source}-{DateTime.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid().ToString("N")[..6]}.jsonl");
        var fs = new FileStream(CurrentFile, FileMode.CreateNew, FileAccess.Write, FileShare.Read | FileShare.Delete);
        _w = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = false };
        _day = day;
        Touched.Add(day);
    }

    public void Dispose() => CloseFile();
}

public static class TickPaths
{
    public static string Safe(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_');
        return sb.Length == 0 ? "unbekannt" : sb.ToString();
    }

    public static string ContractDir(string root, string contract) => Path.Combine(root, Safe(contract));
    public static string PartDir(string root, string contract, DateOnly day) => Path.Combine(ContractDir(root, contract), "parts", Key(day));
    public static string DayFile(string root, string contract, DateOnly day) => Path.Combine(ContractDir(root, contract), Key(day) + ".jsonl.gz");
    public static string MetaFile(string root, string contract, DateOnly day) => Path.Combine(ContractDir(root, contract), Key(day) + ".meta.json");
    public static string Key(DateOnly day) => day.ToString("yyyy-MM-dd");
}
