namespace TradingBot.DevDashboard.Services.PulseLab;

record Entry(string Kind, int Side, long Time, int Stop, int Level, string Why);
class Setups(int prior)
{
    public string State => anchor.Note + " | " + (pending.Any(w => w.Kind == "H") ? "Rücktest ausstehend" : "Warte auf Impuls");
    readonly Detector anchor = new(prior);
    record Watch(string Kind, int Side, int Level, int Limit, int Stop, int Trigger);
    readonly List<Watch> pending = new();
    public List<Entry> Close(Bar x, int center)
    {
        var hits = new List<Entry>();
        var a = anchor.Add(x);
        if (a != null) hits.Add(new("V", a.Side, a.T, a.Stop, a.Poc, "NY-POC " + a.Setup));
        var bars = anchor.Bars;
        int i = bars.Count - 1;
        pending.RemoveAll(w => w.Limit < i);
        if (i < 15 || x.D is not long delta || x.H <= x.L || x.V == 0) return hits;
        var prev = bars[i - 1];
        var recent = bars.GetRange(i - 15, 15);
        int width = x.H - x.L;
        foreach (int s in new[] { 1, -1 })
        {
            int edge = s > 0 ? x.L : x.H, tip = s > 0 ? x.H : x.L;
            int level = s > 0 ? recent.Max(b => b.H) : recent.Min(b => b.L);
            bool direction = (x.C - x.O) * s > 0;
            bool flip = prev.D * s <= 0 && delta * s > 0;
            foreach (var w in pending.Where(w => w.Side == s).ToArray())
            {
                if (s * (edge - w.Stop) <= 0 || w.Kind != "F" && s * (x.C - w.Level) < -4) { pending.Remove(w); continue; }
                bool ok;
                if (w.Kind == "F")
                {
                    ok = direction && s * (x.C - w.Trigger) > 0 && s * delta > 0 && s * (x.C - w.Level) > 0;
                }
                else
                {
                    if (s * (edge - w.Level) > 4) continue;
                    ok = direction && s * (x.C - w.Level) > 2 && (flip || s * delta > .08 * x.V) && s * (tip - x.C) <= width * .35;
                    pending.Remove(w); // first contact only
                }
                if (!ok) continue;
                int stop = w.Kind == "F" ? w.Stop : edge - s * 2;
                hits.Add(new(w.Kind, s, x.T + 60, stop, w.Level, w.Kind switch
                {
                    "F" => "Fehlausbruch + Delta dreht",
                    "H" => "15-Min-Level hält",
                    _ => "Impuls-POC hält"
                }));
                pending.Remove(w);
            }
            long counter = s > 0 ? x.LB : x.HA, total = s > 0 ? x.LB + x.LA : x.HB + x.HA;
            int opposite = s > 0 ? recent.Min(b => b.L) : recent.Max(b => b.H);
            if (s * (edge - opposite) <= -2 && s * (x.C - opposite) >= 2 && s * delta < 0 &&
               total >= .08 * x.V && counter >= .60 * total && s * (tip - x.C) <= .50 * width)
            {
                pending.Add(new("F", s, opposite, i + 3, edge - 2 * s, tip));
            }
            if (s * (x.C - level) >= 3 && direction && s * (tip - x.C) <= .25 * width && s * delta >= .08 * x.V &&
               x.V >= recent.Average(b => b.V) && width >= recent.Average(b => b.H - b.L))
            {
                pending.Add(new("H", s, level, i + 5, edge - 2 * s, 0));
                if ((x.C - center) * s >= 4) pending.Add(new("P", s, center, i + 5, edge - 2 * s, 0));
            }
        }
        return hits;
    }
    public static Entry? Pick(List<Entry> hits, string mode)
    {
        if (mode.Contains('V') && hits.FirstOrDefault(e => e.Kind == "V") is { } anchor) return anchor;
        var valid = hits.Where(e => e.Kind != "V" && mode.Contains(e.Kind)).ToList();
        if (valid.Select(e => e.Side).Distinct().Count() != 1) return null;
        return valid.OrderBy(e => "FHP".IndexOf(e.Kind)).First();
    }
}
