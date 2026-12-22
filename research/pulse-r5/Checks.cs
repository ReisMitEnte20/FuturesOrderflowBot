namespace TradingBot.DevDashboard.Services.PulseLab;

static class Checks
{
    public static void Run()
    {
        int n = 0;
        void Check(bool ok, string msg) { if (!ok) throw new Exception(msg); n++; }
        Entry V(long t, int s = 1) => new("V", s, t, 1000 - s * 38, 1000, "Probe");
        Bar Price(long t, int p) => new(t, p, p, p, p, 10, 5, 0, 0, 0, 0);
        void Test(Account acct, long t, int top, int bottom, string name = "NewYork") =>
          acct.Step("2026-12-21", name, Price(t, 1000) with { H = top, L = bottom }, [V(t)], false);
        var a = new Account("V", false, 2);
        for (int j = 1; j <= 3; j++) Test(a, j * 300, 1100, 999);
        Check(a.Count == 2 && a.Today == 390, "Ziel sperrt");
        a.Reset(); Check(a.Count == 0 && a.Today == 0, "Reset");
        for (int j = 1; j <= 4; j++) Test(a, j * 300, 1100, 950);
        Check(a.Count == 3 && a.Today == -242 && a.Trades[^1].Qty == 1 && a.Trades[^1].Both, "5+5+1 und Budget");
        var b = new Account("V", false, 2);
        for (int j = 1; j <= 14; j++)
        {
            var name = j <= 4 ? "London" : "NewYork";
            Test(b, j * 300, 1000, 1000, name);
            b.Step("2026-12-21", name, Price(j * 300 + 60, 1006), [], true);
        }
        Check(b.London == 3 && b.Count == 10 && b.Today == 0, "Sessions und Limit");
        var c = new Account("V", false, 2);
        c.Step("d", "London", Price(299, 1000), [V(300)], false); Check(c.Count == 0, "Kein Vorgriff");
        c.Step("d", "London", Price(300, 1000), [V(300, -1)], false);
        c.Step("d", "London", Price(301, 1100), [], false);
        Check(c.Trades.Single().Exit == 1102 && c.Today < -250, "Stop-Gap");
        Check(Setups.Pick([V(300), V(300, -1) with { Kind = "H" }], "VH")?.Kind == "V", "Anker Vorrang");
        var f = new Setups(0);
        for (int i = 0; i < 15; i++) f.Close(Price(i * 60, 1000), 1000);
        var hit = f.Close(Price(900, 1000) with { H = 1020, C = 1019 }, 1004);
        Check(hit.Count == 0, "Kein direkter Ausbruch");
        hit = f.Close(Price(960, 1002) with { H = 1011, C = 1010, L = 999 }, 1004);
        Check(Setups.Pick(hit, "VH") is { Kind: "H", Time: 1020, Side: 1, Stop: 997 }, "Rücktest");
        var trap = new Setups(0);
        for (int i = 0; i < 15; i++) trap.Close(Price(i * 60, 1000), 1000);
        trap.Close(Price(900, 1000) with { H = 1004, C = 1003, L = 995, D = -3, LB = 4, LA = 1 }, 999);
        Check(trap.Close(Price(960, 1003) with { H = 1006, C = 1005 }, 1004).Any(x => x.Kind == "F" && x.Side == 1), "Falle");
        var start = new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeSpan.Zero);
        Print X(int i) => new(start.AddMinutes(i), 25000 + i % 2 * .25m, 1, "B");
        Print[] prints = Enumerable.Range(0, 150).Select(X).ToArray();
        var mon = start.Date.AddDays(3);
        Check(Profile.Compute(prints, mon) == 100000, "Freitag / POC");
        Check(Profile.Compute(prints.Skip(1), mon) == 0, "Fehlende Minute");
        Check(Tape.Window(start.AddMonths(-6).AddHours(-1)).i == 0, "Sommerzeit");
        var tape = new Tape(100000); tape.Push(X(0)); Test(tape.Models[0], 300, 1000, 1000);
        tape.Push(X(2)); Check(tape.Fault != null, "Datenlücke");
        var r = new Account("V", false, 2, 150);
        var v = new Account("V", false, 2);
        var big = V(300) with { Stop = 738 };
        foreach (var z in new[] { r, v }) z.Step("d", "London", Price(300, 1000), [big], false);
        Check(v.Count == 0 && r.Size == 1, "150 erlaubt breiteren Stop");
        var brake = new Account("V", false, 2, 125, 5, true);
        Test(brake, 300, 1010, 957); Test(brake, 600, 1010, 957);
        Check(brake.Trades[1].Qty == 3, "Bremse verkleinert");
        var safe = new Account("V", false, 3, 150, extraReserve: true);
        var stressed = new Account("V", false, 3, 150);
        var edge = V(300) with { Stop = 933 };
        foreach (var z in new[] { safe, stressed }) z.Step("d", "London", Price(300, 1000) with { L = 920 }, [edge], false);
        Check(safe.Size == 4 && stressed.Size == 4 && safe.Planned == 150 && safe.Today == -150, "3+3 reserve");
        safe.Reset(); stressed.Reset();
        edge = edge with { Stop = 932 };
        foreach (var z in new[] { safe, stressed }) z.Step("d", "London", Price(300, 1000) with { L = 920 }, [edge], false);
        Check(safe.Size == 3 && stressed.Size == 4 && safe.Today == -114 && stressed.Today == -152, "guard reduces stop exposure");
        Console.WriteLine($"{n} Prüfungen ok.");
    }
}
