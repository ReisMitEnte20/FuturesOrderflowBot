using System.IO.Compression;
using System.Text.Json;
namespace TradingBot.DevDashboard.Services.PulseLab;

record Print(DateTimeOffset t, decimal p, long q, string a)
{
    public int Price()
    {
        if (q <= 0 || p <= 0 || p * 4 % 1 != 0 || a is not ("B" or "S" or "U")) throw new InvalidDataException("Ungültiger Tick");
        return checked((int)(p * 4));
    }
}
static class Profile
{
    public static IEnumerable<Print> Read(string path)
    {
        using var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var input = new StreamReader(path.EndsWith(".gz") ? (Stream)new GZipStream(src, CompressionMode.Decompress) : src);
        while (input.ReadLine() is { } row) yield return JsonSerializer.Deserialize<Print>(row)!;
    }
    static DateTime Prior(DateTime d) => d.AddDays(d.DayOfWeek == DayOfWeek.Monday ? -3 : -1);
    public static string[] Parts(string path, DateTime day)
    {
        string folder = Path.Combine(path, "parts", day.ToString("yyyy-MM-dd"));
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "live-*.jsonl").Order(StringComparer.Ordinal).ToArray() : [];
    }
    public static int Compute(IEnumerable<Print> previous, DateTime day)
    {
        var qty = new Dictionary<int, long>(); var seen = new HashSet<int>();
        DateTimeOffset? last = null;
        foreach (var x in previous)
        {
            if (Tape.Day(x.t) != Prior(day)) throw new InvalidDataException("Vortag prüfen");
            var (name, i, _) = Tape.Window(x.t);
            if (name != "NewYork") continue;
            if (last > x.t || last.HasValue && (x.t - last.Value).TotalSeconds > 60) return 0;
            last = x.t; seen.Add(i);
            int p = x.Price();
            qty[p] = qty.GetValueOrDefault(p) + x.q;
        }
        return seen.Count == 150 ? qty.OrderByDescending(x => x.Value).ThenBy(x => x.Key).First().Key : 0;
    }
    public static int Load(string path, DateTime day)
    {
        var prev = Prior(day);
        var whole = Path.Combine(path, prev.ToString("yyyy-MM-dd") + ".jsonl.gz");
        return Compute(File.Exists(whole) ? Read(whole) : Parts(path, prev).SelectMany(Read), day);
    }
}
