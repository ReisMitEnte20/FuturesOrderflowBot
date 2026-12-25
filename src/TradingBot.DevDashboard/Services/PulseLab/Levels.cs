namespace TradingBot.DevDashboard.Services.PulseLab;

record Level(string Name, int P);
record Bar(long T, int O, int H, int L, int C, long V, long? D, long LB, long LA, long HB, long HA);
class Minute(long stamp, int open)
{
    public long T => stamp;
    readonly int first = open;
    int hi = open, lo = open, last = open;
    long vol; long? d = 0;
    public readonly Dictionary<int, (long S, long B)> Flow = new();
    public void Add(int p, long sell, long buy, long unknown = 0)
    {
        if (p <= 0 || sell < 0 || buy < 0 || unknown < 0) throw new InvalidDataException("Preis oder Volumen");
        hi = Math.Max(hi, p); lo = Math.Min(lo, p); last = p; vol += sell + buy + unknown;
        if (unknown > 0) d = null; else d += buy - sell;
        var f = Flow.GetValueOrDefault(p); Flow[p] = (f.S + sell + unknown, f.B + buy);
    }
    public Bar Done(int? close = null)
    {
        long lb = 0, la = 0, hb = 0, ha = 0;
        foreach (var (p, f) in Flow)
        {
            if (4 * (p - lo) <= hi - lo) { lb += f.S; la += f.B; }
            if (4 * (hi - p) <= hi - lo) { hb += f.S; ha += f.B; }
        }
        return new(T, first, hi, lo, close ?? last, vol, d, lb, la, hb, ha);
    }
}
