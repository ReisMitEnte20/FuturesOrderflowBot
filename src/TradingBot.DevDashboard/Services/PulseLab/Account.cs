namespace TradingBot.DevDashboard.Services.PulseLab;

record Trade(string Day, string Session, long Start, long End, int Open, int Fill, int Stop, int Target, int Exit, int Qty, double Net, string Reason, bool Both, Entry Setup);
class Account(string mode, bool tight, int slip, int risk = 125, int cap = 5, bool brake = false, bool extraReserve = false)
{
    public string Key => extraReserve ? $"Guard-{risk}-{slip}" : risk == 125 && cap == 5 && !brake ? $"{mode}-{(tight ? "Kurz" : "Struktur")}-{slip}" : $"V-{risk}-{cap}-{(brake ? 1 : 0)}-{slip}";
    public List<Trade> Trades = new();
    public Entry? Active;
    public int Count, London;
    public int Fill => fill; public int Stop => stop; public int Target => target; public int Size => qty;
    public double Today;
    public int Budget => brake && Today < 0 ? 75 : risk;
    public int Blocked;
    public string? LastBlock;
    public double Planned;
    long lastExit = -1000, start;
    int open, fill, stop, target, qty;
    public void Reset()
    {
        if (Active != null) throw new Exception("Offen über Nacht");
        Today = 0; Count = London = Blocked = 0; LastBlock = null; Planned = 0; lastExit = -1000;
    }
    public void Step(string day, string session, Bar b, List<Entry> candidates, bool close)
    {
        if (Active == null)
        {
            bool uk = session == "London";
            var e = Setups.Pick(candidates, mode);
            if (e == null) return;
            void Reject(string why) { Blocked++; LastBlock = why; }
            if (close) { Reject("Close-out"); return; }
            if (Count >= 10 || uk && London >= 3) { Reject("Trade-Limit"); return; }
            if (Today >= 350 || Today <= -250) { Reject("Tagesgrenze"); return; }
            if (b.T / 60 - lastExit / 60 <= 1) { Reject("Pause nach Ausstieg"); return; }
            if (b.T < e.Time || b.T >= e.Time + 60) { Reject("Signal abgelaufen"); return; }
            int dist = (b.O - e.Stop) * e.Side;
            if (!tight && dist <= 0) { Reject("Stop bereits überschritten"); return; }
            // Size once using the same ex ante reserve in all historical execution scenarios.
            double planned = ((tight ? 40 : dist + (extraReserve ? 3 : 2)) + 3) * .5 + 1;
            qty = Math.Min(cap, (int)Math.Floor(Math.Min(Budget, 250 + Today) / planned));
            if (qty <= 0) { Reject("Kein MNQ passt ins Restbudget"); return; }
            Planned = qty * planned;
            Active = e; start = b.T; Count++; if (uk) London++;
            open = b.O; fill = open + slip * e.Side;
            stop = tight ? fill - 40 * e.Side : e.Stop;
            target = fill + 2 * (fill - stop);
        }
        int s = Active.Side;
        void End(int px, string reason, bool both = false)
        {
            double net = qty * ((px - fill) * s * .5 - 1);
            Trades.Add(new(day, session, start, b.T, open, fill, stop, target, px, qty, net, reason, both, Active!));
            lastExit = b.T; Today += net; Active = null;
        }
        if ((b.O - stop) * s <= 0) End(b.O - s * slip, "Gap");
        else if ((b.O - target) * s >= 0) End(target, "Ziel/Open");
        else if (close || tight && b.T - start >= 600) End(b.O - s * slip, close ? "Fensterende" : "Zeit");
        else
        {
            bool loss = s > 0 ? b.L <= stop : b.H >= stop, win = s > 0 ? b.H >= target : b.L <= target;
            if (loss) End(stop - s * slip, "Stop", win);
            else if (win) End(target, "Ziel");
        }
    }
}
