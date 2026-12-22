// Paritätsprüfung PULSE R5 Guard 125: ATAS-Kern gegen Studie. Liest bars.csv (research/pulse-r5/export.py) und die
// Studien-Trades (Guard-125-2.json). Simuliert Einstieg/Ausstieg exakt wie Account (Open der Folgeminute ± Slippage,
// Stop zuerst), aber Signal, Profil, Fenster und Größe kommen ausschließlich aus dem ATAS-Kern (Engine + Risk).
using System.Globalization;
using System.Text.Json;
using PulseSim;

if (args.Length < 2) { Console.WriteLine("Parity <bars.csv> <Guard-125-2.json> [slip=2]"); return 2; }
int slip = args.Length > 2 ? int.Parse(args[2]) : 2;
var rows = File.ReadLines(args[0]).Skip(1).Select(l => l.Split(',')).Select(a => (Day: a[0], Session: a[1], T: long.Parse(a[2]),
    O: int.Parse(a[3]), H: int.Parse(a[4]), L: int.Parse(a[5]), C: int.Parse(a[6]), Tape: a[7])).OrderBy(r => r.T).ToList();

// Studien-Tagesfilter nachbilden: Handel nur an Tagen mit vollständigem London (180) und NY (150).
bool Valid(IEnumerable<long> ts, int n) { var a = ts.ToArray(); return a.Length == n && a.Select((t, i) => t == a[0] + i * 60).All(x => x); }
var paired = rows.GroupBy(r => r.Day).Where(g => Valid(g.Where(x => x.Session == "NewYork").Select(x => x.T), 150) && Valid(g.Where(x => x.Session == "London").Select(x => x.T), 180)).Select(g => g.Key).ToHashSet();

var engine = new Engine();
var book = new Risk();
var mine = new List<(string Day, long Start, int Side, int Qty, int Fill, int Stop, int Exit, double Net, string Why)>();
var signals = new List<(long T, int Side, int Stop, string Setup, string Day, bool Paired)>();
AnchorSignal? pending = null; string pendDay = "";
(int side, int qty, int fill, int stop, int target, long start, string day, string session)? open = null;
var bars = new List<Bar>();
for (int k = 0; k < rows.Count; k++)
{
    var r = rows[k];
    var m = new Minute(r.T, r.O);
    var levels = new List<(int, long)>();
    foreach (var tok in r.Tape.Split('|')) { var f = tok.Split(':'); int p = int.Parse(f[0]); long s = long.Parse(f[1]), b = long.Parse(f[2]); m.Add(p, s, b); levels.Add((p, s + b)); }
    var bar = m.Done(r.C);
    var t = DateTimeOffset.FromUnixTimeSeconds(r.T);
    var (sess, idx, end) = Engine.Window(t);
    // 1) Offene Position auf dieser Minute führen (wie Account.Step)
    if (open is { } o)
    {
        int s = o.side; int? px = null; string why = "";
        bool close = sess != o.session || idx >= end;
        if ((bar.O - o.stop) * s <= 0) { px = bar.O - s * slip; why = "Gap"; }
        else if ((bar.O - o.target) * s >= 0) { px = o.target; why = "Ziel/Open"; }
        else if (close) { px = bar.O - s * slip; why = "Fensterende"; }
        else
        {
            bool loss = s > 0 ? bar.L <= o.stop : bar.H >= o.stop, win = s > 0 ? bar.H >= o.target : bar.L <= o.target;
            if (loss) { px = o.stop - s * slip; why = "Stop"; } else if (win) { px = o.target; why = "Ziel"; }
        }
        if (px is int x)
        {
            double net = o.qty * ((x - o.fill) * s * .5 - 1);
            mine.Add((o.day, o.start, s, o.qty, o.fill, o.stop, x, net, why));
            book.Apply(new DemoEvent { Type = "fill", Tag = "P5:x:S", Qty = o.qty, Px = x / 4m, Side = s > 0 ? "Long" : "Short", Session = o.session, Mt = DemoJson.Iso(t) });
            book.Apply(new DemoEvent { Type = "exit" });
            open = null;
        }
    }
    // 2) Signal der Vorminute zum Open dieser Minute ausführen (wie Adapter.Enter: RefPrice = Open der neuen Minute)
    if (pending is { } a && open is null && a.T == r.T && paired.Contains(pendDay))
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(a.T);
        var (s2, i2, end2) = Engine.Window(at);
        var day = Engine.Day(at).ToString("O");
        if (book.Day != day && !book.Busy && book.Open == 0) book = new Risk { Day = day };
        var sig = new Br0Signal("G" + a.T, "V" + a.Setup, s2, day, a.Side > 0, at, bar.O / 4m, a.Stop / 4m, "");
        int qty = book.Size(sig);
        if (qty > 0 && i2 >= 0 && i2 < end2)
        {
            int fill = bar.O + slip * a.Side;
            int target = fill + 2 * (fill - a.Stop);
            book.Apply(new DemoEvent { Type = "entry-send" });
            book.Apply(new DemoEvent { Type = "fill", Tag = "P5:x:E", Qty = qty, Px = fill / 4m, Side = a.Side > 0 ? "Long" : "Short", Session = s2 });
            open = (a.Side, qty, fill, a.Stop, target, r.T, pendDay, s2);
            // gleiche Minute kann sofort Stop/Ziel treffen → erneut prüfen
            var o2 = open.Value; int s = o2.side; int? px = null; string why = "";
            if ((bar.O - o2.stop) * s <= 0) { px = bar.O - s * slip; why = "Gap"; }
            else
            {
                bool loss = s > 0 ? bar.L <= o2.stop : bar.H >= o2.stop, win = s > 0 ? bar.H >= o2.target : bar.L <= o2.target;
                if (loss) { px = o2.stop - s * slip; why = "Stop"; } else if (win) { px = o2.target; why = "Ziel"; }
            }
            if (px is int x)
            {
                double net = o2.qty * ((x - o2.fill) * s * .5 - 1);
                mine.Add((o2.day, o2.start, s, o2.qty, o2.fill, o2.stop, x, net, why));
                book.Apply(new DemoEvent { Type = "fill", Tag = "P5:x:S", Qty = o2.qty, Px = x / 4m, Side = s > 0 ? "Long" : "Short", Session = o2.session, Mt = DemoJson.Iso(t) });
                book.Apply(new DemoEvent { Type = "exit" });
                open = null;
            }
        }
    }
    pending = null;
    // 3) Kerze schließen → Engine (Signal gilt für die nächste Minute)
    var sigA = engine.Add(bar, sess == "NewYork" ? levels : new());
    if (sigA != null) { pending = sigA; pendDay = r.Day; signals.Add((sigA.T, sigA.Side, sigA.Stop, sigA.Setup, r.Day, paired.Contains(r.Day))); }
}
var study = JsonDocument.Parse(File.ReadAllText(args[1])).RootElement.EnumerateArray()
    .Select(x => (Day: x.GetProperty("Day").GetString()!, Start: x.GetProperty("Start").GetInt64(), Side: x.GetProperty("Setup").GetProperty("Side").GetInt32(),
        Qty: x.GetProperty("Qty").GetInt32(), Fill: x.GetProperty("Fill").GetInt32(), Stop: x.GetProperty("Stop").GetInt32(), Exit: x.GetProperty("Exit").GetInt32(), Net: x.GetProperty("Net").GetDouble())).ToList();
var keyS = study.ToDictionary(x => x.Start); var keyM = mine.ToDictionary(x => x.Start);
int same = 0; var diffs = new List<string>();
foreach (var s in study)
{
    if (!keyM.TryGetValue(s.Start, out var m)) { diffs.Add($"nur Studie  {s.Day} {DateTimeOffset.FromUnixTimeSeconds(s.Start):HH:mm} side={s.Side} qty={s.Qty} net={s.Net}"); continue; }
    if (m.Side == s.Side && m.Qty == s.Qty && m.Fill == s.Fill && m.Stop == s.Stop && m.Exit == s.Exit && Math.Abs(m.Net - s.Net) < 1e-9) same++;
    else diffs.Add($"abweichend {s.Day} {DateTimeOffset.FromUnixTimeSeconds(s.Start):HH:mm} Studie qty={s.Qty} fill={s.Fill} stop={s.Stop} exit={s.Exit} net={s.Net} | Kern qty={m.Qty} fill={m.Fill} stop={m.Stop} exit={m.Exit} net={m.Net}");
}
foreach (var m in mine) if (!keyS.ContainsKey(m.Start)) diffs.Add($"nur Kern    {m.Day} {DateTimeOffset.FromUnixTimeSeconds(m.Start):HH:mm} side={m.Side} qty={m.Qty} net={m.Net} ({m.Why})");
double Dd(IEnumerable<double> n) { double c = 0, pk = 0, dd = 0; foreach (var x in n) { c += x; pk = Math.Max(pk, c); dd = Math.Max(dd, pk - c); } return dd; }
Console.WriteLine($"Signale Kern: {signals.Count} (an Studientagen {signals.Count(s => s.Paired)})");
Console.WriteLine($"Studie: {study.Count} Trades, Netto {study.Sum(x => x.Net):0.00}, DD {Dd(study.Select(x => x.Net)):0.00}");
Console.WriteLine($"Kern:   {mine.Count} Trades, Netto {mine.Sum(x => x.Net):0.00}, DD {Dd(mine.Select(x => x.Net)):0.00}");
Console.WriteLine($"identisch: {same} | Abweichungen: {diffs.Count}");
foreach (var d in diffs.Take(40)) Console.WriteLine("  " + d);
return diffs.Count == 0 ? 0 : 1;
