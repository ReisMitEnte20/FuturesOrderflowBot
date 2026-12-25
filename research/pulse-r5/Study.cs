using System.Text.Json;
namespace TradingBot.DevDashboard.Services.PulseLab;

static class Study
{
    public record Row(string Day, string Session, long T, int O, int H, int L, int C, string Tape);
    static Row Parse(string line)
    {
        var a = line.Split(',');
        return new(a[0], a[1], long.Parse(a[2]), int.Parse(a[3]), int.Parse(a[4]), int.Parse(a[5]), int.Parse(a[6]), a[7]);
    }
    public static int Poc(Dictionary<int, long> levels) => levels.OrderByDescending(x => x.Value).ThenBy(x => x.Key).First().Key;
    static readonly string[] Roll = ["2026-03-16", "2026-06-15", "2026-09-14", "2026-12-14"];
    public static void Run(string file, string dir)
    {
        if (Directory.Exists(dir)) throw new IOException("Zielordner existiert schon.");
        var accounts = (from r in new[] { (75, 5, false), (100, 5, false), (125, 5, false), (150, 5, false), (125, 3, false), (125, 5, true) }
                        from slip in new[] { 1, 2, 3 }
                        select new Account("V", false, slip, r.Item1, r.Item2, r.Item3)).Concat(from risk in new[] { 125, 150 } from slip in new[] { 1, 2, 3 } select new Account("V", false, slip, risk, extraReserve: true)).ToArray();
        var days = new List<string>();
        var profiles = new Dictionary<string, int>();
        bool Valid(Row[] bars, int n) => bars.Length == n && bars.Select((b, i) => b.T == bars[0].T + i * 60).All(x => x);
        int skipped = 0;
        foreach (var day in File.ReadLines(file).Skip(1).Select(Parse).GroupBy(x => x.Day).OrderBy(g => g.Key))
        {
            var london = day.Where(x => x.Session == "London").ToArray();
            var ny = day.Where(x => x.Session == "NewYork").ToArray();
            if (!Valid(ny, 150)) { skipped++; continue; }
            bool paired = Valid(london, 180);
            if (paired) days.Add(day.Key); else skipped++;
            foreach (var e in accounts) e.Reset();
            var date = DateTime.ParseExact(day.Key, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var prev = date.AddDays(date.DayOfWeek == DayOfWeek.Monday ? -3 : -1).ToString("yyyy-MM-dd");
            var prior = Roll.Contains(day.Key) ? 0 : profiles.GetValueOrDefault(prev);
            foreach (var session in paired ? new[] { london, ny } : new[] { ny })
            {
                var core = new Setups(prior);
                var profile = new Dictionary<int, long>();
                List<Entry> previous = [];
                for (int i = 0; i < session.Length; i++)
                {
                    var x = session[i]; var minute = new Minute(x.T, x.O);
                    int center = 0; long mass = -1;
                    foreach (var token in x.Tape.Split('|'))
                    {
                        var f = token.Split(':'); int p = int.Parse(f[0]); long sell = long.Parse(f[1]), buy = long.Parse(f[2]);
                        minute.Add(p, sell, buy);
                        if (sell + buy > mass || sell + buy == mass && p < center) { mass = sell + buy; center = p; }
                        profile[p] = profile.GetValueOrDefault(p) + sell + buy;
                    }
                    var b = minute.Done(x.C);
                    if (b.H != x.H || b.L != x.L || x.C > x.H || x.C < x.L) throw new InvalidDataException("OHLC");
                    if (!paired || i > session.Length - 5) continue;
                    foreach (var e in accounts) e.Step(x.Day, x.Session, b, previous, i == session.Length - 5);
                    previous = core.Close(b, center);
                }
                if (session == ny) profiles[day.Key] = Poc(profile);
                if (accounts.Any(e => e.Active != null)) throw new InvalidOperationException("Offener Trade");
            }
        }
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "days.txt"), days);
        foreach (var e in accounts) File.WriteAllText(Path.Combine(dir, e.Key + ".json"), JsonSerializer.Serialize(e.Trades));
        Console.WriteLine($"{dir}: {days.Count} Tage, {skipped} unvollständig, {accounts.Length} Läufe");
    }
}
