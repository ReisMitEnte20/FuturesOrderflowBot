namespace PulseSim;

record AnchorSignal(long T, int Side, string Setup, int Stop, bool Abs, bool Flip, bool Div, int Poc)
{
    public int Votes => (Abs ? 1 : 0) + (Flip ? 1 : 0) + (Div ? 1 : 0);
}
class Detector(int poc, bool early = false)
{
    public List<Bar> Bars = new();
    public string Note = "Vorlauf";
    public AnchorSignal? Last;
    sealed class Track
    {
        public int Phase, Touch, Reclaim, Break, Test;
    }
    readonly Track[] tracks = [new(), new()];
    /// <summary>1.1.0, nur lesend (Telemetrie): Phase je Seite. 0 = wartet, 1 = Kontakt, 2 = zurückerobert, 3 = Durchbruch, 4 = Rücktest.</summary>
    public (int Phase, int Touch, int Reclaim, int Break, int Test) TrackOf(int side)
    { var t = tracks[side > 0 ? 0 : 1]; return (t.Phase, t.Touch, t.Reclaim, t.Break, t.Test); }
    public int Poc => poc;
    public AnchorSignal? Add(Bar bar)
    {
        int i = Bars.Count;
        Bars.Add(bar);
        if (poc == 0) { Note = "Kein gültiger Vortags-POC"; return null; }
        if (i < 5) { Note = "Vorlauf · 5 Minuten"; return null; }
        var a = Advance(i, 1, tracks[0]); var b = Advance(i, -1, tracks[1]);
        if (a != null && b != null) { Note = "Richtungskonflikt"; return null; }
        Last = a ?? b;
        Note = Last != null ? Last.Setup + " · " + Last.Votes + "/3 Orderflow-Zeichen" :
          tracks.Any(t => t.Phase == 3) ? "Durchbruch · warte auf Rücktest" :
          tracks.Any(t => t.Phase != 0) ? "Kontakt · warte auf Bestätigung" : "Warte auf NY-POC-Reaktion";
        return Last;
    }
    AnchorSignal? Advance(int i, int s, Track t)
    {
        int C(int j) => s * Bars[j].C;
        int L(int j) => s > 0 ? Bars[j].L : -Bars[j].H;
        int H(int j) => s > 0 ? Bars[j].H : -Bars[j].L;
        int upper = poc * s + 1, lower = poc * s - 1;
        bool touch = L(i) <= upper, lost = C(i) < lower, held = C(i) > upper;
        if (t.Phase == 0)
        {
            if (!touch && !held) return null;
            int five = C(i / 5 * 5 - 1);
            bool a = touch && five > upper, b = held && five <= upper;
            for (int j = i - 3; j < i; j++) { a &= C(j) > upper; b &= C(j) <= upper; }
            if (a)
            {
                for (int j = Math.Max(0, i - 30); j < i; j++) if (C(j) < lower) return null;
                t.Touch = i; t.Phase = 1;
            }
            else if (b)
            {
                for (int j = Math.Max(0, i - 15); j < i; j++) if (C(j) < lower) { t.Break = i; t.Phase = 3; break; }
                return null;
            }
            else return null;
        }
        if (lost) { t.Phase = 0; return null; }
        switch (t.Phase)
        {
            case 1:
                if (held) { t.Reclaim = i; t.Phase = 2; if (early) return Fire("A"); }
                else if (i >= t.Touch + 2) t.Phase = 0;
                break;
            case 2:
                if (C(i) > H(t.Reclaim)) return Fire("A");
                if (i >= t.Reclaim + 5) t.Phase = 0;
                break;
            case 3:
                if (touch) { t.Touch = t.Test = i; t.Phase = 4; if (early && held) return Fire("B"); }
                else if (i >= t.Break + 10) t.Phase = 0;
                break;
            case 4:
                if (early ? held : C(i) > H(t.Test)) return Fire("B");
                if (touch) t.Test = i;
                if (i >= t.Touch + 5) t.Phase = 0;
                break;
        }
        return null;
        AnchorSignal Fire(string setup)
        {
            t.Phase = 0;
            int j = t.Touch, ext = j;
            for (int k = j + 1; k <= i; k++) if (L(k) < L(ext)) ext = k;
            var c = Bars[j];
            long pressure = s > 0 ? c.LB : c.HA, total = s > 0 ? c.LB + c.LA : c.HA + c.HB;
            bool abs = c.D != null && total > 0 && 5 * pressure >= 3 * total && 2 * C(j) >= H(j) + L(j) && H(j) > L(j);
            int prev = j - 1;
            for (int k = j - 2; k >= Math.Max(0, j - 10); k--) if (L(k) < L(prev)) prev = k;
            bool div = L(j) < L(prev) && c.D * s > Bars[prev].D * s;
            var ds = Bars.GetRange(Math.Max(0, i - 10), Math.Min(10, i)).Select(x => x.D).ToArray();
            bool flip = false;
            if (ds.All(x => x.HasValue) && Bars[i].D is long d)
            {
                var z = ds.Select(x => Math.Abs(x!.Value)).Order().ToArray();
                flip = ds[^1] * s <= 0 && d * s > 0 && 2 * d * s >= z[z.Length / 2] + z[(z.Length - 1) / 2];
            }
            return new(Bars[i].T + 60, s, setup, (L(ext) - 1) * s, abs, flip, div, poc);
        }
    }
}
