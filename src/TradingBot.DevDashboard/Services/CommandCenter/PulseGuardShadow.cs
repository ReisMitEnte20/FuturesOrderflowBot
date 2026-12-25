using System.Globalization;
using PS = PulseSim;

namespace TradingBot.DevDashboard.Services.CommandCenter;

/// <summary>
/// Shadow-Rechnung PULSE R5 Guard 125 im Backend – derselbe Kern wie der ATAS-Adapter (research/atas-pulse-guard/Core, verlinkt),
/// gespeist aus der gemeinsamen Marktdatenquelle (<see cref="MarketHub"/>). Sendet nie Orders.
/// Einstieg im Modell: erster Trade der Folgeminute (≙ Minuten-Open, wie Adapter) höchstens 5 s nach Kerzenschluss, Modell-Fill ± 2 Ticks,
/// Ausstieg auf Ticks (Stop zuerst, Stop/Close-out ± 2 Ticks, Ziel als Limit), Tagesbuch wie Adapter (Risk.Apply, 1 USD Roundturn).
/// </summary>
public sealed class PulseGuardShadow
{
    public const string Id = PS.PulseTelemetry.StrategyId;
    public const int SlipTicks = 2;
    const decimal Tick = .25m;
    readonly Func<string> _root;
    readonly object _g = new();
    PS.Engine _e = new(); PS.Risk _book = new();
    string? _contract; DateOnly _day; string _profileSource = "";
    PS.AnchorSignal? _pending;
    Pos? _pos;
    decimal _last; long _lastMs;
    readonly List<CcDecision> _decisions = new();
    readonly List<CcTrade> _trades = new();
    readonly List<CcLevel> _history = new();
    public string Source => "Shadow im Backend · Recorder-Ticks → M1 (gemeinsame Marktdaten)";

    sealed record Pos(string Sig, string Setup, string Session, int Side, int Qty, decimal Ref, decimal Fill, decimal Stop, decimal Target, long EntryMs, long SignalMs, DateTimeOffset CloseOut, decimal Planned);

    public PulseGuardShadow(MarketHub hub, Func<string> tickRoot)
    {
        _root = tickRoot;
        hub.DayReset += OnDay;
        hub.BarClosed += OnBar;
        hub.TickAccepted += OnTick;
    }

    void OnDay(string contract, DateOnly day)
    {
        lock (_g)
        {
            _contract = contract; _day = day; _e = new(); _book = new PS.Risk { Day = PS.Engine.Day(DateTimeOffset.UtcNow).ToString("O") };
            _pending = null; _pos = null; _decisions.Clear(); _trades.Clear(); _history.Clear(); _last = 0; _lastMs = 0;
            var prior = day.AddDays(day.DayOfWeek == DayOfWeek.Monday ? -3 : -1);
            List<CcBar> bars;
            try { bars = MarketHub.LoadDayBars(_root(), contract, prior, out _profileSource); }
            catch (Exception ex) { bars = new(); _profileSource = "Vortag nicht lesbar: " + ex.Message; }
            foreach (var b in bars) Feed(b, record: false);
            _pending = null;
            Add(DateTimeOffset.UtcNow, null, "system", $"Shadow gestartet: {contract}, Handelstag {day:dd.MM.yyyy}, Vortag {prior:dd.MM.yyyy} aus {_profileSource}");
        }
    }

    void OnBar(CcBar bar, bool live) { lock (_g) Feed(bar, record: true); }

    void Feed(CcBar c, bool record)
    {
        var (b, levels) = ToBar(c);
        var t = DateTimeOffset.FromUnixTimeSeconds(c.T);
        var before = _e.WindowDay?.ToString("O") + _e.WindowSession;
        var a = _e.Add(b, PS.Engine.Window(t).session == "NewYork" ? levels : new List<(int, long)>());
        if (!record) return;
        var after = _e.WindowDay?.ToString("O") + _e.WindowSession;
        if (after != before && _e.WindowIndex >= 0)
            Add(t, t, "profile", $"{_e.WindowSession} {_e.WindowDay:dd.MM.}: POC {(_e.Poc > 0 ? P(_e.Poc / 4m) : "fehlt")} – {_e.PocReason}", price: _e.Poc > 0 ? _e.Poc / 4m : null);
        if (a is not null)
        {
            _pending = a;
            Add(DateTimeOffset.FromUnixTimeSeconds(a.T), DateTimeOffset.FromUnixTimeSeconds(a.T), "signal",
                $"Signal {(a.Side > 0 ? "Long" : "Short")} {a.Setup} am POC {P(a.Poc / 4m)}, Stop {P(a.Stop / 4m)} · {a.Votes}/3 Orderflow-Zeichen (nur Info)", a.Side, a.Stop / 4m);
            _history.Add(new($"sig-{a.T}", $"Signal {(a.Side > 0 ? "L" : "S")}{a.Setup}", "entry", "history", a.Stop / 4m, null, null, Iso(DateTimeOffset.FromUnixTimeSeconds(a.T)), null, Id));
        }
    }

    static (PS.Bar, List<(int, long)>) ToBar(CcBar c)
    {
        var m = new PS.Minute(c.T, (int)(c.O * 4));
        var levels = new List<(int, long)>();
        foreach (var (p, f) in c.Fp)
        {
            int px = (int)(p * 4);
            m.Add(px, (long)f.S, (long)f.B, (long)f.U);
            levels.Add((px, (long)(f.S + f.B + f.U)));
        }
        return (m.Done((int)(c.C * 4)), levels);
    }

    void OnTick(long ms, decimal p, decimal q, char a, bool live)
    {
        lock (_g)
        {
            _last = p; _lastMs = ms;
            var now = DateTimeOffset.FromUnixTimeMilliseconds(ms);
            if (_pending is { } sig && ms >= sig.T * 1000)
            {
                _pending = null;
                if (ms - sig.T * 1000 > 5000) { Add(now, DateTimeOffset.FromUnixTimeSeconds(sig.T), "block", "verworfen: kein Trade binnen 5 s nach Kerzenschluss", sig.Side); }
                else Enter(sig, p, now);
            }
            if (_pos is { } pos) Manage(pos, p, now);
        }
    }

    void Enter(PS.AnchorSignal a, decimal price, DateTimeOffset now)
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(a.T);
        var (s, i, end) = PS.Engine.Window(at);
        var day = PS.Engine.Day(at).ToString("O");
        if (_pos != null) { Add(now, at, "block", "verfällt: Shadow-Position offen (nicht nachgeholt)", a.Side); return; }
        if (_book.Day != day && !_book.Busy && _book.Open == 0) _book = new PS.Risk { Day = day };
        var sig = new PS.Br0Signal("G" + a.T, "V" + a.Setup, s, day, a.Side > 0, at, price, a.Stop / 4m, "");
        int qty = _book.Size(sig);
        if (qty == 0) { Add(now, at, "risk", "Risiko sperrt: " + (_book.Why(sig) ?? "Budget"), a.Side); return; }
        decimal fill = price + SlipTicks * Tick * a.Side;
        decimal stop = a.Stop / 4m;
        decimal target = PS.Br0Core.Target(a.Side > 0, fill, stop, Tick);
        var planned = PS.Risk.PerContract(sig) * qty;
        _pos = new("G" + a.T, a.Setup, s, a.Side, qty, price, fill, stop, target, now.ToUnixTimeMilliseconds(), a.T * 1000, at.AddMinutes(end - i), planned);
        _book.Apply(new PS.DemoEvent { Type = "entry-send" });
        _book.Apply(new PS.DemoEvent { Type = "fill", Tag = "P5:shadow:E", Qty = qty, Px = fill, Side = a.Side > 0 ? "Long" : "Short", Session = s, T = Iso(now) });
        Add(now, now, "order", $"Shadow-Einstieg {(a.Side > 0 ? "Long" : "Short")} {qty} MNQ: Open {P(price)} → Modell-Fill {P(fill)} (2 Ticks), Stop {P(stop)}, Ziel {P(target)}, geplant {planned:0.00} USD", a.Side, fill);
    }

    void Manage(Pos pos, decimal p, DateTimeOffset now)
    {
        int s = pos.Side; decimal? exit = null; string why = "";
        if (now >= pos.CloseOut) { exit = p - SlipTicks * Tick * s; why = "Close-out"; }
        else if (s > 0 ? p <= pos.Stop : p >= pos.Stop) { exit = pos.Stop - SlipTicks * Tick * s; why = "Stop"; }
        else if (s > 0 ? p >= pos.Target : p <= pos.Target) { exit = pos.Target; why = "Ziel"; }
        if (exit is not decimal x) return;
        _book.Apply(new PS.DemoEvent { Type = "fill", Tag = "P5:shadow:" + (why == "Ziel" ? "T" : why == "Stop" ? "S" : "X"), Qty = pos.Qty, Px = x, Side = s > 0 ? "Long" : "Short", Session = pos.Session, Mt = Iso(now), T = Iso(now) });
        _book.Apply(new PS.DemoEvent { Type = "exit" });
        decimal gross = (x - pos.Fill) * s * 2m * pos.Qty, fees = PS.Risk.FeePerRoundturn * pos.Qty, net = gross - fees;
        decimal r = (pos.Fill - pos.Stop) * s * 2m * pos.Qty is var risk && risk > 0 ? net / risk : 0;
        _trades.Add(new(pos.Sig, Id, "shadow", PS.Engine.Day(DateTimeOffset.FromUnixTimeMilliseconds(pos.SignalMs)).ToString("O"), pos.Session, s > 0 ? "Long" : "Short", pos.Qty,
            Iso(DateTimeOffset.FromUnixTimeMilliseconds(pos.SignalMs)), Iso(DateTimeOffset.FromUnixTimeMilliseconds(pos.EntryMs)), Iso(now), pos.Ref, pos.Ref, pos.Fill, x, pos.Stop, pos.Target,
            fees, gross, net, Math.Round(r, 2), null, null, why, "V" + pos.Setup, null, "ticks"));
        _pos = null;
        Add(now, now, "exit", $"Shadow-Ausstieg {why} {P(x)} · netto {net:+0.00;-0.00} USD ({r:+0.00;-0.00} R)", s, x);
    }

    void Add(DateTimeOffset t, DateTimeOffset? mt, string kind, string text, int? side = null, decimal? price = null)
    {
        if (_decisions.Count > 0 && _decisions[^1].Text == text && _decisions[^1].Kind == kind) { var l = _decisions[^1]; _decisions[^1] = l with { Count = l.Count + 1 }; return; }
        _decisions.Add(new(Iso(t), mt is null ? null : Iso(mt.Value), Id, kind, text, side is null ? null : side > 0 ? "Long" : "Short", price, 1, "shadow", null));
        if (_decisions.Count > 2000) _decisions.RemoveRange(0, 500);
    }

    static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    static string P(decimal x) => x.ToString("#,0.00", CultureInfo.GetCultureInfo("de-DE"));

    // ---------------- Lesesicht für die Kommandozentrale ----------------
    public sealed record View(string? Contract, string? Day, string ProfileSource, decimal Poc, string PocReason, string Note, string Session, int WindowIndex, int WindowEnd,
        List<PS.Cond> Conditions, List<CcLevel> Levels, List<CcDecision> Decisions, List<CcTrade> Trades, CcPosition? Position, CcRisk Risk, decimal Last, string? LastTickUtc,
        PS.SideState[] Sides, string? NextStep, string? WhyNoEntry);

    public View Read(DateTimeOffset now)
    {
        lock (_g)
        {
            var lastTick = _lastMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(_lastMs) : (DateTimeOffset?)null;
            var conds = PS.PulseTelemetry.Conditions(_e, _book, _last, now, lastTick, null, null, "Recorder-Ticks → M1 (Shadow)");
            var det = _e.Detector;
            var sides = new[] { PS.PulseTelemetry.Side(det, 1), PS.PulseTelemetry.Side(det, -1) };
            var levels = new List<CcLevel>();
            string from = _e.WindowDay is { } wd ? Iso(new DateTimeOffset(wd.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddHours(-7)) : Iso(now.AddHours(-12));
            if (_e.Poc > 0)
            {
                decimal poc = _e.Poc / 4m;
                levels.Add(new("poc", "NY-Vortags-POC", "poc", "decision", poc, null, null, from, null, Id));
                levels.Add(new("poc-zone", "POC-Zone ±1 Tick", "zone", "decision", null, poc + Tick, poc - Tick, from, null, Id));
            }
            foreach (var sd in sides.Where(x => x.Phase > 0))
            {
                if (sd.Trigger is decimal tr) levels.Add(new($"trigger-{sd.Side}", $"{sd.Side}: Trigger", "trigger", "decision", tr, null, null, null, null, Id));
                if (sd.Invalidation is decimal iv) levels.Add(new($"invalid-{sd.Side}", $"{sd.Side}: verworfen bei Schluss jenseits", "invalidation", "decision", iv, null, null, null, null, Id));
            }
            CcPosition? pos = null;
            if (_pos is { } p)
            {
                decimal unreal = (_last - p.Fill) * p.Side * 2m * p.Qty, riskUsd = (p.Fill - p.Stop) * p.Side * 2m * p.Qty;
                pos = new(p.Side > 0 ? "Long" : "Short", p.Qty, p.Fill, p.Stop, p.Target, _last, unreal, riskUsd > 0 ? Math.Round(unreal / riskUsd, 2) : null, "-", "-", null, "shadow");
                levels.Add(new("entry", "Shadow-Einstieg (Modell-Fill)", "entry", "decision", p.Fill, null, null, Iso(DateTimeOffset.FromUnixTimeMilliseconds(p.EntryMs)), null, Id));
                levels.Add(new("stop", "Stop", "stop", "decision", p.Stop, null, null, Iso(DateTimeOffset.FromUnixTimeMilliseconds(p.EntryMs)), null, Id));
                levels.Add(new("target", "Ziel 2R", "target", "decision", p.Target, null, null, Iso(DateTimeOffset.FromUnixTimeMilliseconds(p.EntryMs)), null, Id));
            }
            levels.AddRange(_history.TakeLast(40));
            var (s, i, end) = PS.Engine.Window(now);
            string? next = conds.FirstOrDefault(c => c.Required && c.State is "WAITING" && c.Next != null)?.Next
                ?? sides.Where(x => x.Phase >= 0).Select(x => x.Side + ": " + x.Next).FirstOrDefault();
            string? why = _pos != null ? "Position offen (Shadow)" : conds.FirstOrDefault(c => c.Required && c.State is "FAILED" or "BLOCKED")?.Reason
                ?? (sides.All(x => x.Phase <= 0) ? "Kein Setup aktiv: Markt hat die POC-Zone nicht nach den Regeln berührt bzw. durchbrochen" : "Setup läuft, Bestätigung steht aus");
            var day = PS.Engine.Day(now).ToString("O");
            var bk = _book.Day == day ? _book : new PS.Risk { Day = day };
            var risk = new CcRisk("Shadow-Tagesbuch (Modell-Fills, 1 USD Roundturn)", PS.Risk.DayTarget, PS.Risk.DayLoss, PS.Risk.PlanRisk, PS.Risk.MaxQty,
                bk.Open == 0 ? bk.Net : null, pos?.Unrealized, bk.Open == 0 ? bk.Net - PS.Risk.DayLoss : null, bk.Trades, PS.Risk.MaxTrades - bk.Trades, PS.Risk.MaxLondon - bk.London,
                _pos?.Planned, _pos is { } pp ? Math.Abs(pp.Fill - pp.Stop) * 2m * pp.Qty + pp.Qty : null, _pos is { } p3 ? Math.Abs(p3.Fill - p3.Stop) / Tick : null,
                bk.LastExit > 0 ? Iso(DateTimeOffset.FromUnixTimeSeconds((bk.LastExit / 60 + 2) * 60)) : null, null, bk.Locked,
                new() { "Shadow: Modell-Fills mit 2 Ticks Slippage, keine ATAS-Fills", "Stop und Tageslimit sind Planungsgrenzen" });
            return new(_contract, _contract is null ? null : _day.ToString("O"), _profileSource, _e.Poc / 4m, _e.PocReason, _e.Note, s, i, end, conds, levels,
                _decisions.ToList(), _trades.ToList(), pos, risk, _last, lastTick is null ? null : Iso(lastTick.Value), sides, next, why);
        }
    }
}
