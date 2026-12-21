namespace TradingBot.DevDashboard.Services.PulseLab;
// The recorder is input only. These independent model accounts never send orders.
class Tape(int poc)
{
    public readonly Account[] Models = [new("V", false, 2), new("V", false, 2, 150), new("V", false, 2, 125, extraReserve: true), new("V", false, 2, 150, extraReserve: true)];
    Setups core = new(poc);
    public readonly Queue<Print> Recent = new();
    public long Prints, Unknown, Gaps;
    public DateTimeOffset? Time;
    Minute? candle;
    readonly List<Bar> chart = new();
    DateTime? tradeDate;
    string window = "Start", day = "", note = "Warte auf Daten";
    public string? Fault;
    bool partial, dayPartial, closing, londonDone;
    readonly List<object> events = new();
    static readonly TimeZoneInfo ET = TimeZoneInfo.FindSystemTimeZoneById("America/New_York"),
       UK = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
    public static DateTime Day(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, ET).DateTime.AddHours(6).Date;
    public static (string name, int i, int end) Window(DateTimeOffset t)
    {
        var ny = TimeZoneInfo.ConvertTime(t, ET);
        if (ny.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return ("Pause", -1, 0);
        int n = ny.Hour * 60 + ny.Minute - 570;
        if (n >= 0 && n < 150) return ("NewYork", n, 145);
        var uk = TimeZoneInfo.ConvertTime(t, UK);
        int l = uk.Hour * 60 + uk.Minute - 480;
        return l >= 0 && l < 180 ? ("London", l, 175) : ("Beobachtung", -1, 0);
    }
    public void Push(Print x)
    {
        if (Fault != null) return;
        if (Time > x.t) throw new InvalidDataException("Rückläufige Tickzeit");
        int p = x.Price();
        long sec = x.t.ToUnixTimeSeconds(), m = sec - sec % 60;
        if (x.a == "U") Unknown++;
        bool gap = Time != null && (x.t - Time.Value).TotalSeconds > 60;
        if (Time == null) { tradeDate = Day(x.t); day = tradeDate.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); }
        if (Day(x.t) != tradeDate) throw new InvalidDataException("Falscher Börsentag");
        Prints++; Time = x.t; Recent.Enqueue(x); if (Recent.Count > 40000) Recent.Dequeue();
        if (gap)
        {
            Gaps++;
            if (Models.Any(e => e.Active != null)) { Fault = "Lücke in Position · Ausgang unbekannt"; return; }
            if (window is "London" or "NewYork" && !closing) partial = dayPartial = true;
        }
        List<Entry>? hits = null;
        if (candle?.T != m)
        {
            var (name, i, end) = Window(x.t);
            var prev = candle?.Done();
            if (prev != null) { chart.Add(prev); if (chart.Count > 70) chart.RemoveAt(0); }
            if (name != window)
            {
                if (Models.Any(e => e.Active != null)) { Fault = "Fensterende fehlt"; return; }
                if (name == "NewYork" && !londonDone) dayPartial = true;
                window = name; partial = i > 0 || i == 0 && x.t.ToUnixTimeSeconds() - m > 5; core = new(poc);
            }
            if (i > 0 && prev?.T != m - 60) partial = true;
            if (partial) dayPartial = true;
            closing = i < 0 || i >= end;
            if (window == "London" && i == end && !partial) londonDone = true;
            note = i < 0 ? "Außerhalb London / NY" : partial ? "Session unvollständig · gesperrt" : closing ? "Fensterende" : poc == 0 ? "Vortags-POC fehlt · gesperrt" : "Vorlauf";
            if (i > 0 && !partial && !closing && poc > 0)
            {
                var volume = candle!.Flow.ToDictionary(z => z.Key, z => z.Value.S + z.Value.B);
                hits = core.Close(prev!, volume.MaxBy(x => (x.Value, -x.Key)).Key);
                note = core.State;
            }
            candle = new(m, p);
        }
        candle.Add(p, x.a == "S" ? x.q : 0, x.a == "B" ? x.q : 0, x.a == "U" ? x.q : 0);
        for (int k = 0; k < Models.Length; k++)
        {
            var e = Models[k];
            if (e.Active == null && hits == null) continue;
            var prior = e.Active;
            var setup = hits == null ? null : Setups.Pick(hits, "V");
            e.Step(day, window, new(sec, p, p, p, p, x.q, null, 0, 0, 0, 0), hits ?? [], closing);
            if (prior != null && e.Active == null) Log(sec, k, e.Trades[^1].Reason + " · " + e.Trades[^1].Net + " USD");
            if (prior == null && setup != null) Log(sec, k, setup.Why + (e.Active != null ? " · Einstieg" : " · ausgelassen: " + e.LastBlock));
        }
    }
    void Log(long t, int k, string text)
    {
        events.Add(new { t, k, text }); if (events.Count > 60) events.RemoveAt(0);
    }
    public object View() => new
    {
        Prints,
        Unknown,
        Gaps,
        Time,
        Fault,
        Forming = candle?.Done(),
        Events = events,
        Session = window,
        Poc = poc,
        Bars = chart,
        Partial = dayPartial,
        Models = Models.Select((e, k) => new
        {
            Name = (k >= 2 ? "Guard " : "V ") + e.Budget,
            e.Count,
            DayNet = e.Today,
            Side = e.Active?.Side ?? 0,
            e.Trades,
            e.London,
            Entry = e.Fill,
            Stop = e.Stop,
            Target = e.Target,
            Size = e.Size,
            e.Budget,
            e.Blocked,
            e.LastBlock,
            e.Planned,

            Note = Fault ?? (e.Active != null ? e.Active.Why + " · offen" : e.Count >= 10 ? "10 Einstiege erreicht" :
          e.Today >= 350 ? "Tagesziel erreicht" : e.Today <= -250 ? "Verlustbudget erreicht" :
          window == "London" && e.London >= 3 ? "London-Limit erreicht" : note.Split(" | ")[0])
        })
    };
}
