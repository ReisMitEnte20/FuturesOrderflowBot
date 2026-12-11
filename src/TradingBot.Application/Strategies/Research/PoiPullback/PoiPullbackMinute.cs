using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Parity;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research.PoiPullback;

// POI-Pullback V1 – Minutenpfad (Näherung auf 1m-Kerzen + Original-Footprint der ATAS-Replays). Ausführungschart = Locationchart = 1m.
// Je Kerze k in dieser Reihenfolge: (1) Bruch/Gegenkerze mit k (Signal am Schluss von k), (2) Heavy-Absorption-Marker von k werden bekannt,
// (3) Kontaktprüfung von k mit den vor k bekannten Zonen, (4) Zonen/Profil um k fortschreiben. Fill frühestens am Open von k+1.

public sealed record PpMinuteInput(string Session, DateOnly Day, IReadOnlyList<Candle> Bars, IReadOnlyList<MinuteFootprint?> Fps, decimal Tick, decimal Grid,
    DateTimeOffset CloseOutUtc, IReadOnlyList<PoiLevel> Static);

/// <summary>Unabhängig simulierter Trade eines Preisbruchs (Rohpreise, ohne Kosten).</summary>
public sealed record PpMinuteTrade(int CaseId, bool Long, DateTimeOffset SignalAt, DateTimeOffset EntryAt, decimal EntryRaw, decimal Stop, decimal Target, decimal StopTicks,
    string ExitKind, DateTimeOffset ExitAt, decimal ExitRaw, bool Ambiguous);

public sealed class PpMinuteResult
{
    public List<PpCase> Cases { get; } = new();
    public List<PpMinuteTrade> Trades { get; } = new();
    /// <summary>Preisbrüche ohne Einstieg (Grund).</summary>
    public List<(int CaseId, string Reason)> Skipped { get; } = new();
    public int AbsorptionMarkers { get; set; }
    /// <summary>Alle Heavy-Absorption-Marker, die der Lauf kannte (je abgeschlossener 1m-Kerze, bekannt am Kerzenschluss) – für „Mein Blick“ im Replay.</summary>
    public List<PpAbsorption> Markers { get; } = new();
    /// <summary>Zonenstand nach dem Schluss von Kerze i (gilt für die Kontaktprüfung von i+1); null = Lücke/ohne Footprint.</summary>
    public List<IReadOnlyList<PpZone>?> ZonesAfter { get; } = new();
    public int HaEvaluableBars { get; set; }
    public int GapBars { get; set; }
}

public static class PoiPullbackMinute
{
    public const int TargetTicks = 50;

    public static PpMinuteResult Run(PpMinuteInput inp, int idBase = 0, PpConfig? cfg = null)
    {
        var res = new PpMinuteResult();
        var b = inp.Bars; decimal t = inp.Tick, g = inp.Grid;
        var eng = new PoiPullbackEngine(t, barTrigger: true, cfg) { IdStart = idBase };
        var ha = new HeavyAbsorptionRule();
        var hvn = new HvnProfileModel(g);
        var parity = new List<ParityBar>();
        eng.AbsorptionEvaluable = () => parity.Count >= ha.Lookback;
        eng.OnSessionStart(inp.Session, b.Count > 0 ? b[0].OpenTime : default, null, "Sessionbeginn");
        var vol = new Dictionary<decimal, decimal>();
        decimal pv = 0, vv = 0;
        List<PpZone> zones = new();
        PpBar? prev = null;
        var fives = new List<(DateTimeOffset Start, DateTimeOffset End, decimal Close)>();
        DateTimeOffset? fStart = null; decimal fClose = 0;
        var segStart = b.Count > 0 ? b[0].OpenTime : default;

        for (int i = 0; i < b.Count; i++)
        {
            var c = b[i]; var fp = inp.Fps[i];
            bool gap = i > 0 && (c.OpenTime != b[i - 1].OpenTime.AddMinutes(1) || fp is null);
            if (gap || fp is null)
            {
                res.GapBars++;
                eng.OnSessionStart(inp.Session, c.OpenTime, null, "Datenlücke (fehlende Minute/Footprint)");
                parity.Clear(); prev = null; zones = new(); segStart = c.OpenTime;
                hvn = new HvnProfileModel(g);
                if (fp is null) { res.ZonesAfter.Add(null); continue; }
            }
            var k = new PpBar(i, c.OpenTime, c.CloseTime, c.Open, c.High, c.Low, c.Close, c.High, c.Low, fp.Delta, null);
            // (1) Bruch / Gegenkerze
            eng.OnExecBarClosed(k);
            // (2) Heavy Absorption der geschlossenen Kerze k
            var pb = ToParity(c, fp, parity.Count, g);
            parity.Add(pb);
            if (parity.Count >= ha.Lookback)
            {
                res.HaEvaluableBars++;
                var window = parity.Skip(parity.Count - ha.Lookback).ToList();
                var (thr, marks, _) = ha.Evaluate(window, window.Count - 1);
                if (thr is { } th)
                    foreach (var m in marks)
                    {
                        bool ok = m.Side == "Sell" ? m.Price < Math.Min(pb.Open, pb.Close) : m.Price > Math.Max(pb.Open, pb.Close);
                        if (!ok) continue;
                        res.AbsorptionMarkers++;
                        var pa = new PpAbsorption(c.OpenTime, c.CloseTime, null, m.Side, m.Price, m.Volume, th, m.Price + g - t);
                        res.Markers.Add(pa);
                        eng.OnAbsorption(pa);
                    }
            }
            hvn.OnBarClosed(pb);
            hvn.Touch(pb, c.CloseTime);
            // 5m-Kontext (geschlossene 5m-Kerzen bis zum Schluss von k)
            var f0 = new DateTimeOffset(c.OpenTime.Year, c.OpenTime.Month, c.OpenTime.Day, c.OpenTime.Hour, c.OpenTime.Minute / 5 * 5, 0, TimeSpan.Zero);
            if (fStart != f0) { fStart = f0; }
            fClose = c.Close;
            if (c.CloseTime >= f0.AddMinutes(5)) fives.Add((f0, f0.AddMinutes(5), fClose));
            var known5 = fives.Where(x => x.End <= c.CloseTime && x.Start >= segStart).ToList();
            int mom = known5.Count >= 4 ? Math.Sign(known5[^1].Close - known5[^4].Close) : 0;
            // (3) Kontakt mit den VOR k bekannten Zonen
            eng.OnLocationBar(k, prev, zones, mom, c.CloseTime, null);
            prev = k;
            // (4) Zonen für k+1: VWAP/Profil inkl. k, HVN abgeschlossener Profile, statische Levels
            foreach (var (p, bd, ak, _) in fp.Levels) { vol[p] = vol.GetValueOrDefault(p) + bd + ak; pv += p * (bd + ak); vv += bd + ak; }
            zones = new List<PpZone>();
            var at = c.CloseTime;
            if (vv > 0) { var v = Math.Round(pv / vv / t) * t; zones.Add(new PpZone("vwap", "vwap", "VWAP", v - t, v + t, at)); }
            var prof = SessionContext.Profile(vol);
            void L(string id, string lab, decimal? v) { if (v is { } x) zones.Add(new PpZone(id, id, lab, x - t, x + t, at)); }
            L("poc", "POC", prof.Poc); L("vah", "VAH", prof.Vah); L("val", "VAL", prof.Val);
            int curIdx = pb.Index;
            foreach (var h in hvn.ZonesNow(null).Where(h => !h.Touched && !h.ProfileOpen && h.ProfileStart >= segStart && (h.EndBar < 0 || h.EndBar >= curIdx - 2500)))
                zones.Add(new PpZone($"hvn-{h.ProfileStart:HHmm}-{h.Low}", "hvn", $"HVN {h.ProfileStart:HH:mm}", h.Low, h.High + g - t, at));
            foreach (var s in inp.Static.Where(s => s.KnownAt <= c.CloseTime))
                zones.Add(new PpZone(s.Id, s.Type, s.Label, s.Lower, s.Upper, s.KnownAt));
            res.ZonesAfter.Add(zones);

            // Einstieg/Ausstieg je Preisbruch (unabhängig): Fill am Open von k+1.
            foreach (var cs in eng.BrokeNow) Simulate(cs, i, inp, res);
        }
        eng.Finish(b.Count > 0 ? b[^1].CloseTime : default, null);
        res.Cases.AddRange(eng.Cases);
        return res;
    }

    private static void Simulate(PpCase cs, int i, PpMinuteInput inp, PpMinuteResult res)
    {
        var b = inp.Bars; decimal t = inp.Tick; bool lg = cs.Long;
        if (i + 1 >= b.Count || b[i + 1].OpenTime != b[i].OpenTime.AddMinutes(1) || inp.Fps[i + 1] is null) { res.Skipped.Add((cs.Id, "keine lückenlose Folgeminute für den Fill")); return; }
        var e = b[i + 1];
        if (e.OpenTime >= inp.CloseOutUtc) { res.Skipped.Add((cs.Id, "Fill läge nach der Close-Out-Grenze")); return; }
        decimal entry = e.Open, stop = cs.Stop!.Value;
        if (lg ? entry <= stop : entry >= stop) { res.Skipped.Add((cs.Id, "Open der Folgeminute liegt jenseits des Stops")); return; }
        decimal target = lg ? entry + TargetTicks * t : entry - TargetTicks * t;
        for (int j = i + 1; j < b.Count; j++)
        {
            var x = b[j];
            if (j > i + 1 && (x.OpenTime != b[j - 1].OpenTime.AddMinutes(1) || x.OpenTime >= inp.CloseOutUtc))
            { var px = b[j - 1]; res.Trades.Add(new(cs.Id, lg, cs.BreakTime!.Value, e.OpenTime, entry, stop, target, Math.Abs(entry - stop) / t, "Session-Close", px.CloseTime, px.Close, false)); return; }
            bool hitS = lg ? x.Low <= stop : x.High >= stop, hitT = lg ? x.High >= target : x.Low <= target;
            if (hitS || hitT)
            {
                // Stop zuerst, wenn beide in derselben Minute liegen; Gap über den Stop → Ausführung am Open.
                decimal px = hitS ? (lg ? Math.Min(stop, x.Open) : Math.Max(stop, x.Open)) : (lg ? Math.Max(target, x.Open) : Math.Min(target, x.Open));
                if (hitS && (lg ? x.Open > stop : x.Open < stop)) px = stop;
                if (!hitS && (lg ? x.Open < target : x.Open > target)) px = target;
                res.Trades.Add(new(cs.Id, lg, cs.BreakTime!.Value, e.OpenTime, entry, stop, target, Math.Abs(entry - stop) / t, hitS ? "Stop" : "Ziel", x.CloseTime, px, hitS && hitT));
                return;
            }
        }
        var last = b[^1];
        res.Trades.Add(new(cs.Id, lg, cs.BreakTime!.Value, e.OpenTime, entry, stop, target, Math.Abs(entry - stop) / t, "Session-Close", last.CloseTime, last.Close, false));
    }

    private static ParityBar ToParity(Candle c, MinuteFootprint fp, int idx, decimal g)
    {
        decimal G(decimal p) => Math.Floor(p / g) * g;
        var lv = new SortedDictionary<decimal, ParityLevel>();
        foreach (var (p, bid, ask, k) in fp.Levels)
        {
            var r = G(p);
            var o = lv.GetValueOrDefault(r);
            lv[r] = o is null ? new ParityLevel(bid, ask, bid + ask, k) : new ParityLevel(o.Bid + bid, o.Ask + ask, o.Volume + bid + ask, o.Trades + k);
        }
        return new ParityBar(idx, c.OpenTime, c.CloseTime.AddTicks(-1), true, G(c.Open), G(c.High), G(c.Low), G(c.Close), fp.Ask + fp.Bid, fp.Delta, fp.Delta, fp.Delta, lv);
    }
}
