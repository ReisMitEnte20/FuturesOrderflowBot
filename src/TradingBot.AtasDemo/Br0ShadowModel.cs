using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Domain.Models;

namespace TradingBot.AtasDemo;

/// <summary>
/// Shadow-Engine: rechnet zu jedem Signal den Modell-Fill exakt wie Forschung/Vorwärtstest (<see cref="OrderflowV2Simulator.Simulate"/>, Ausstieg V1,
/// Market zum Open der nächsten Minute ± Slippage, Stop zuerst bei Mehrdeutigkeit) – unabhängig davon, ob die Demo-Order gesendet wurde. Sendet NIE Orders.
/// Eine Modellposition (wie Referenz): Signale während einer offenen Modellposition verfallen; OIP-P nur vor dem ersten V1 des Tages.
/// Gebühren rechnet erst das Dashboard aus config/fees (hier 0) – Modell-Fill = Preis.
/// </summary>
public sealed class Br0ShadowModel
{
    private sealed class Pending { public required Br0Signal S; public required PlannedSessionWindow W; public bool Filled; }

    private readonly OrderflowV2Simulator _sim;
    private readonly decimal _tick;
    private readonly int _qty;
    private readonly Action<DemoEvent> _log;
    private readonly Br0DayGate _day = new();
    private Pending? _p;
    private int _ids;

    public Br0ShadowModel(decimal tick, decimal pointValue, decimal slippageTicks, int qty, Action<DemoEvent> log)
    {
        _sim = new OrderflowV2Simulator(tick, pointValue, 0m, slippageTicks);
        _tick = tick; _qty = qty; _log = log;
    }

    /// <summary>Signal vom Kern (gleiches Objekt wie für den Demo-Controller).</summary>
    public void OnSignal(Br0Signal s, PlannedSessionWindow w, DateTimeOffset now)
    {
        var block = _p is not null ? "Modellposition offen – Signal verfällt" : _day.Block(s, s.DecidedAt, w.CloseOutUtc);
        if (block is not null) { _log(new DemoEvent { T = DemoJson.Iso(now), Type = "model-skip", Sig = s.Id, Kind = s.Kind, Session = s.Session, Day = s.Day, Reason = block }); return; }
        _p = new Pending { S = s, W = w };
    }

    /// <summary>Nach jeder geschlossenen Kerze mit allen Kerzen der Session bis jetzt aufrufen – VOR <see cref="OnSignal"/> derselben Kerze
    /// (Referenz: ein Signal genau zur Ausstiegszeit ist wieder erlaubt).</summary>
    public void OnBars(IReadOnlyList<Candle> sessionBars, DateTimeOffset now)
    {
        if (_p is null) return;
        var s = _p.S;
        int k0 = -1;
        for (int k = 0; k < sessionBars.Count; k++) if (sessionBars[k].OpenTime == s.DecidedAt) { k0 = k; break; }
        if (k0 < 0)
        {
            // Einstiegskerze noch nicht da – oder übersprungen (Lücke): erst entscheiden, wenn eine spätere Kerze existiert.
            if (sessionBars.Count > 0 && sessionBars[^1].OpenTime > s.DecidedAt) { Skip("Einstiegskerze fehlt (Lücke oder Sessionende)", now); }
            else if (sessionBars.Count > 0 && sessionBars[^1].CloseTime >= _p.W.EndUtc) Skip("Einstiegskerze fehlt (Sessionende)", now);
            return;
        }
        var e = new V2SimEntry(++_ids, s.Long, s.Stop, null, s.DecidedAt, s.RefPrice, s.Day, false, s.Kind);
        var t = _sim.Simulate(sessionBars, k0, _p.W.CloseOutUtc, e, V2Exit.V1, _qty, out var why);
        if (t is null) { Skip(why ?? "kein Trade", now); return; }
        string side = s.Long ? "Long" : "Short";
        if (!_p.Filled)
        {
            _p.Filled = true;
            _day.Entered(s);
            _log(new DemoEvent { T = DemoJson.Iso(now), Mt = DemoJson.Iso(t.EntryUtc), Type = "model-fill", Sig = s.Id, Kind = s.Kind, Session = s.Session, Day = s.Day, Side = side,
                FillKind = FillKinds.Model, Qty = _qty, Px = t.Entry, Stop = t.InitialStop, Target = t.Target, Text = "Modell: Market zum Open der nächsten Minute ± Slippage" });
        }
        if (t.ExitReason == "EndOfData") return;
        _log(new DemoEvent { T = DemoJson.Iso(now), Mt = DemoJson.Iso(t.ExitUtc), Type = "model-exit", Sig = s.Id, Kind = s.Kind, Session = s.Session, Day = s.Day, Side = side,
            FillKind = FillKinds.Model, Qty = _qty, Px = t.Exit, Reason = t.ExitReason, Text = t.Ambiguous ? "Stop und Ziel in derselben Kerze – Stop gewertet" : null });
        _day.Flat();
        _p = null;
    }

    private void Skip(string why, DateTimeOffset now)
    {
        var s = _p!.S;
        _log(new DemoEvent { T = DemoJson.Iso(now), Type = "model-skip", Sig = s.Id, Kind = s.Kind, Session = s.Session, Day = s.Day, Reason = why });
        _p = null;
    }
}
