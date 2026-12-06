using System.Globalization;
using TradingBot.Application.MarketState;
using TradingBot.Application.MarketState.Parity;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research.SmartPoi;

// Smart POI Engine (docs/SMART_POI_RULES.md). Ablauf je 1m-Kerze i (am Schluss):
//   1. Merkmale bis einschließlich i        2. Strategien A–E mit Zonen, die VOR i bekannt waren (Grenzen wie vor i)
//   3. Zonenstatus mit Kerze i (Ereignisse)  4. neue POIs, die am Schluss von i bekannt werden (gelten ab i+1)
// Zonen ändern ihren Zustand nur über Ereignisse mit Kerzenindex – nie rückwirkend. Fehlende Daten = „nicht auswertbar“, nie „nein“.

public static class SmartPoiEngine
{
    public static readonly (string Id, string Label)[] Strategies =
    {
        ("A", "A Absorption Reversal"), ("B", "B Liquidity Sweep Reversal"), ("C", "C Trend Pullback"), ("D", "D Breakout Retest"), ("E", "E LVN Acceleration"),
    };
    public static readonly string[] ConfirmationNames =
    {
        "Heavy Absorption", "Delta-Divergenz", "CVD-Divergenz", "Delta-Flip", "Volumen ohne Fortschritt", "Stacked Imbalance", "Exhaustion", "Volumenspitze", "Momentum-Shift",
    };
    public static readonly (string Type, string Reason)[] UnavailableTypes =
    {
        ("Vortageshoch/-tief, Tagesprofil, Tages-VWAP", "Keine vollständige Globex-Historie (nur London- und NY-Fenster aufgenommen)."),
        ("Naked/Untested POC", "Zwischen den Fenstern wird nicht aufgezeichnet: eine Berührung außerhalb der Aufnahme ist nicht ausschließbar."),
        ("4RxV-Ausführung", "Für die 448 Sessions keine echten Ticks (17.11. im ATAS-Replay generiert; echte Ticks nur 03.12., außerhalb der Basis)."),
    };

    private static readonly HashSet<string> VolumeTypes = new() { "prev-london-poc", "prev-ny-poc", "composite-poc", "composite-node", "hvn" };
    private static readonly HashSet<string> LiquidityLong = new() { "prev-london-low", "prev-ny-low", "swing-low", "equal-lows", "or-low" };
    private static readonly HashSet<string> LiquidityShort = new() { "prev-london-high", "prev-ny-high", "swing-high", "equal-highs", "or-high" };
    private static readonly HashSet<string> LvnTypes = new() { "prev-london-lvn", "prev-ny-lvn", "composite-lvn" };

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(decimal d) => d.ToString("0.##", De);
    private static string Hm(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string TypeLabel(string type) => type switch
    {
        "prev-london-poc" => "Vor-London POC", "prev-london-vah" => "Vor-London VAH", "prev-london-val" => "Vor-London VAL", "prev-london-lvn" => "Vor-London LVN",
        "prev-london-shelf" => "Vor-London Shelf", "prev-ny-poc" => "Vor-NY POC", "prev-ny-vah" => "Vor-NY VAH", "prev-ny-val" => "Vor-NY VAL", "prev-ny-lvn" => "Vor-NY LVN",
        "prev-ny-shelf" => "Vor-NY Shelf", "prev-london-high" => "Vor-London Hoch", "prev-london-low" => "Vor-London Tief", "prev-ny-high" => "Vor-NY Hoch",
        "prev-ny-low" => "Vor-NY Tief", "composite-poc" => "Composite POC", "composite-node" => "Composite Node", "composite-lvn" => "Composite LVN", "hvn" => "HVN (30 min)",
        "swing-high" => "Swing-Hoch", "swing-low" => "Swing-Tief", "equal-highs" => "Equal Highs", "equal-lows" => "Equal Lows", "or-high" => "Opening-Range Hoch",
        "or-low" => "Opening-Range Tief", "failed-auction-high" => "Failed Auction Hoch", "failed-auction-low" => "Failed Auction Tief", "sweep-low" => "Sweep-Tief",
        "sweep-high" => "Sweep-Hoch", "ha-sell" => "HA-Zone (Bid)", "ha-buy" => "HA-Zone (Ask)", "delta-reaction" => "Delta-Reaktion", "vol-no-progress" => "Volumen ohne Fortschritt",
        "vwap" => "Session-VWAP", "vwap+1" => "VWAP +1σ", "vwap-1" => "VWAP −1σ", "vwap+2" => "VWAP +2σ", "vwap-2" => "VWAP −2σ", "avwap-high" => "AVWAP ab Swing-Hoch",
        "avwap-low" => "AVWAP ab Swing-Tief", "dev-poc" => "Developing POC", "dev-vah" => "Developing VAH", "dev-val" => "Developing VAL", _ => type,
    };

    /// <summary>Handelstage zwischen Quelltag und aktuellem Tag (Mo–Fr, Quelltag ausgeschlossen).</summary>
    public static int TradingDaysBetween(DateOnly src, DateOnly cur)
    {
        int n = 0;
        for (var d = src.AddDays(1); d <= cur; d = d.AddDays(1)) if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) n++;
        return n;
    }

    /// <summary>Profilzeilen (Raster) mit Lücken als 0 von der untersten bis zur obersten Zeile.</summary>
    public static List<(decimal P, decimal V)> Rows(IReadOnlyDictionary<decimal, decimal> volByRawPrice, decimal grid)
    {
        var rows = new SortedDictionary<decimal, decimal>();
        foreach (var (p, v) in volByRawPrice) { var r = Math.Floor(p / grid) * grid; rows[r] = rows.GetValueOrDefault(r) + v; }
        var all = new List<(decimal, decimal)>();
        if (rows.Count == 0) return all;
        for (decimal r = rows.Keys.First(); r <= rows.Keys.Last(); r += grid) all.Add((r, rows.GetValueOrDefault(r)));
        return all;
    }

    /// <summary>Shelf: Stufe k, an der das Mittel der 3 Zeilen darüber (k..k+2) und darunter (k−3..k−1) um Faktor ≥ 3 abweicht; benachbarte Treffer → stärkster.</summary>
    public static List<decimal> Shelves(List<(decimal P, decimal V)> rows)
    {
        var hits = new List<(int K, decimal Ratio)>();
        for (int k = 3; k + 3 <= rows.Count; k++)
        {
            decimal below = (rows[k - 1].V + rows[k - 2].V + rows[k - 3].V) / 3m, above = (rows[k].V + rows[k + 1].V + rows[k + 2].V) / 3m;
            decimal lo = Math.Min(below, above), hi = Math.Max(below, above);
            decimal ratio = lo <= 0 ? (hi > 0 ? decimal.MaxValue : 0) : hi / lo;
            if (hi > 0 && ratio >= 3m) hits.Add((k, ratio));
        }
        var res = new List<decimal>();
        int a = 0;
        while (a < hits.Count)
        {
            int b = a;
            while (b + 1 < hits.Count && hits[b + 1].K == hits[b].K + 1) b++;
            var best = hits.Skip(a).Take(b - a + 1).OrderByDescending(x => x.Ratio).ThenBy(x => x.K).First();
            res.Add(rows[best.K].P);
            a = b + 1;
        }
        return res;
    }

    /// <summary>Composite-Nodes: zusammenhängende Zeilen ≥ 70 % des Maximums, ≥ 2 Zeilen (Zeilenpreise unten/oben).</summary>
    public static List<(decimal Low, decimal High)> Nodes(List<(decimal P, decimal V)> rows)
    {
        var res = new List<(decimal, decimal)>();
        if (rows.Count == 0) return res;
        decimal max = rows.Max(x => x.V);
        if (max <= 0) return res;
        int i = 0;
        while (i < rows.Count)
        {
            if (rows[i].V < 0.7m * max) { i++; continue; }
            int j = i;
            while (j + 1 < rows.Count && rows[j + 1].V >= 0.7m * max) j++;
            if (j - i + 1 >= 2) res.Add((rows[i].P, rows[j].P));
            i = j + 1;
        }
        return res;
    }

    // =================================================================================================================
    public static SpSessionResult Run(SpInput inp, ref int candidateId)
    {
        var e = new Runner(inp);
        e.Execute(ref candidateId);
        return e.Result();
    }

    private sealed class Runner
    {
        private readonly SpInput _in;
        private readonly IReadOnlyList<Candle> _b;
        private readonly int _n;
        private readonly decimal _tick, _grid;
        private readonly string _day;
        private readonly SpFeatures _f;
        private readonly List<SpZone> _zones = new();
        private readonly List<SpSwing> _swings = new();
        private readonly List<SpCandidate> _cands = new();
        private readonly List<SpTouchOutcome> _touches = new();
        private readonly List<SpDynLevel>[] _dyn;
        private readonly List<string> _unavail = new();
        private readonly Dictionary<(string, string), int> _lastEpisode = new();
        private readonly HashSet<(string, int)> _usedBreakout = new();
        private int _zoneSeq;
        private readonly decimal[] _cumPv, _cumV;

        public Runner(SpInput inp)
        {
            _in = inp; _b = inp.Bars; _n = _b.Count; _tick = inp.Tick; _grid = inp.Grid; _day = inp.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            decimal?[] A() => new decimal?[_n];
            _f = new SpFeatures
            {
                Volume = A(), Bid = A(), Ask = A(), Delta = A(), Cvd = A(), Vwap = A(), Sd = A(), DevPoc = A(), DevVah = A(), DevVal = A(), VolMean20 = A(), Atr14 = A(),
                AvwapHigh = A(), AvwapLow = A(), Atrz = new decimal[_n], Trend5 = new int[_n], HaEvaluable = new bool[_n], HaThreshold = A(), Ha = new List<SpHaMark>[_n],
                DeltaDivLong = new bool[_n], DeltaDivShort = new bool[_n], CvdDivLong = new bool[_n], CvdDivShort = new bool[_n], Five = new(),
            };
            _dyn = new List<SpDynLevel>[_n];
            _cumPv = new decimal[_n]; _cumV = new decimal[_n];
        }

        public SpSessionResult Result() => new() { F = _f, Zones = _zones, Swings = _swings, Candidates = _cands, Touches = _touches, Dynamic = _dyn, Unavailable = _unavail };

        private decimal O(int i) => _b[i].Open;
        private decimal H(int i) => _b[i].High;
        private decimal L(int i) => _b[i].Low;
        private decimal C(int i) => _b[i].Close;
        private decimal PrevClose(int t) => t > 0 ? C(t - 1) : O(0);
        private bool Ov(int t, decimal lo, decimal hi) => H(t) >= lo && L(t) <= hi;
        private decimal Line(decimal p, bool lo) => lo ? p - _tick : p + _tick;

        // ---------------------------------------------------------------------------------------------- Ablauf
        public void Execute(ref int candidateId)
        {
            if (_n == 0) return;
            Five();
            SeedPrior();
            var ha = new HeavyAbsorptionRule();
            var hvn = new HvnProfileModel(_grid);
            var parity = new List<ParityBar>();
            var seenHvn = new HashSet<string>();
            var dev = new Dictionary<decimal, decimal>();
            decimal pv = 0, pv2 = 0, vv = 0, cvd = 0;
            bool ok = true, parityOk = true;
            for (int i = 0; i < _n; i++)
            {
                var c = _b[i];
                // ---- 1. Merkmale bis einschließlich i
                _f.Ha[i] = new List<SpHaMark>();
                if (ok && _in.Fps[i] is { } fp)
                {
                    foreach (var (p, bd, ak, _) in fp.Levels)
                    {
                        pv += p * (ak + bd); pv2 += p * p * (ak + bd); vv += ak + bd;
                        var g = Math.Floor(p / _grid) * _grid; dev[g] = dev.GetValueOrDefault(g) + ak + bd;
                    }
                    cvd += fp.Delta;
                    _f.Volume[i] = fp.Ask + fp.Bid; _f.Bid[i] = fp.Bid; _f.Ask[i] = fp.Ask; _f.Delta[i] = fp.Delta; _f.Cvd[i] = cvd;
                    if (vv > 0)
                    {
                        var vw = pv / vv; _f.Vwap[i] = vw;
                        var varr = pv2 / vv - vw * vw; _f.Sd[i] = varr > 0 ? (decimal)Math.Sqrt((double)varr) : 0m;
                    }
                    var prof = SessionContext.Profile(dev);
                    _f.DevPoc[i] = prof.Poc; _f.DevVah[i] = prof.Vah; _f.DevVal[i] = prof.Val;
                    _cumPv[i] = pv; _cumV[i] = vv;
                }
                else { ok = false; if (i > 0) { _cumPv[i] = _cumPv[i - 1]; _cumV[i] = _cumV[i - 1]; } }
                int a0 = Math.Max(0, i - 13);
                _f.Atrz[i] = Enumerable.Range(a0, i - a0 + 1).Average(k => TrueRange(k));
                if (i >= 13) _f.Atr14[i] = _f.Atrz[i];
                if (i >= 20 && Enumerable.Range(i - 20, 20).All(k => _f.Volume[k] is not null)) _f.VolMean20[i] = Enumerable.Range(i - 20, 20).Average(k => _f.Volume[k]!.Value);
                // Swings (2/2) – bekannt am Schluss der 2. rechten Kerze (= i)
                var newSwings = new List<SpSwing>();
                if (i >= 4)
                {
                    int j = i - 2;
                    if (L(j) < L(j - 1) && L(j) < L(j - 2) && L(j) < L(j + 1) && L(j) < L(j + 2)) newSwings.Add(new SpSwing(j, false, L(j), i));
                    if (H(j) > H(j - 1) && H(j) > H(j - 2) && H(j) > H(j + 1) && H(j) > H(j + 2)) newSwings.Add(new SpSwing(j, true, H(j), i));
                }
                // HA + HVN
                if (parityOk && _in.Fps[i] is { } f2)
                {
                    var pb = ToParity(c, f2, parity.Count);
                    parity.Add(pb);
                    var (thr, marks, _) = ha.Evaluate(parity, parity.Count - 1);
                    _f.HaEvaluable[i] = thr is not null; _f.HaThreshold[i] = thr;
                    _f.Ha[i] = marks.Select(m => new SpHaMark(i, m.Side, m.Price, m.Volume, m.Threshold)).ToList();
                    hvn.OnBarClosed(pb);
                }
                else parityOk = false;
                Trend(i);
                Divergences(i);
                _dyn[i] = DynamicAt(i);

                // ---- 2. Strategien (Zonen vor i)
                var bSweeps = new List<SpCandidate>();
                foreach (var (sid, _) in Strategies)
                {
                    var cand = Evaluate(sid, i, ref candidateId);
                    if (cand is null) continue;
                    _cands.Add(cand);
                    if (sid == "B") bSweeps.Add(cand);
                }

                // ---- 3. Zonenstatus mit Kerze i
                foreach (var z in _zones) if (z.CreatedBar < i && !z.Invalid) Update(z, i);

                // ---- 4. neue POIs am Schluss von i
                foreach (var s in newSwings) AddSwing(s, i);
                if (i == 14)
                {
                    decimal orh = Enumerable.Range(0, 15).Max(k => H(k)), orl = Enumerable.Range(0, 15).Min(k => L(k));
                    Add(M("or-high", "structure", Line(orh, true), Line(orh, false), i), i);
                    Add(M("or-low", "structure", Line(orl, true), Line(orl, false), i), i);
                }
                if (i >= 15)
                {
                    decimal rng = H(i) - L(i);
                    if (H(i) > Enumerable.Range(0, i).Max(k => H(k)) && C(i) <= L(i) + 0.4m * rng) Add(M("failed-auction-high", "structure", Line(H(i), true), Line(H(i), false), i), i);
                    if (L(i) < Enumerable.Range(0, i).Min(k => L(k)) && C(i) >= H(i) - 0.4m * rng) Add(M("failed-auction-low", "structure", Line(L(i), true), Line(L(i), false), i), i);
                }
                foreach (var s in bSweeps)
                    Add(s.Long ? M("sweep-low", "structure", Line(L(i), true), Line(L(i), false), i) : M("sweep-high", "structure", Line(H(i), true), Line(H(i), false), i), i);
                foreach (var m in _f.Ha[i])
                    Add(M(m.Side == "Sell" ? "ha-sell" : "ha-buy", "orderflow", m.Price, m.Price + _grid - _tick, i), i);
                if (DeltaReaction(i) is { } row) Add(M("delta-reaction", "orderflow", row, row + _grid - _tick, i), i);
                if ((Conf5(i, true) == true || Conf5(i, false) == true) && H(i) - L(i) <= 0.6m * _f.Atrz[i])
                    Add(M("vol-no-progress", "orderflow", H(i) > L(i) ? L(i) : L(i) - _tick, H(i) > L(i) ? H(i) : H(i) + _tick, i), i);
                if (parityOk)
                    foreach (var z in hvn.ZonesNow(null).Where(z => !z.ProfileOpen))
                    {
                        var key = $"{z.ProfileStart:HHmm}-{z.Low.ToString(CultureInfo.InvariantCulture)}";
                        if (!seenHvn.Add(key)) continue;
                        Add(M("hvn", "dev-profile", z.Low, z.High + _grid - _tick, i, $"HVN {Hm(z.ProfileStart)}–{Hm(z.ProfileStart.AddMinutes(30))}"), i);
                    }
                Avwap(i);   // nach Aufnahme der an i bestätigten Swings; genutzt erst als dynamisches Level der Kerze i+1
            }
            // offene Berührungen am Sessionende: ohne Ergebnis (nicht gezählt)
        }

        private decimal TrueRange(int k) => k == 0 ? H(0) - L(0) : Math.Max(H(k) - L(k), Math.Max(Math.Abs(H(k) - C(k - 1)), Math.Abs(L(k) - C(k - 1))));

        private ParityBar ToParity(Candle c, MinuteFootprint fp, int idx)
        {
            decimal G(decimal p) => Math.Floor(p / _grid) * _grid;
            var lv = new SortedDictionary<decimal, ParityLevel>();
            foreach (var (p, bid, ask, k) in fp.Levels)
            {
                var g = G(p);
                var o = lv.GetValueOrDefault(g);
                lv[g] = o is null ? new ParityLevel(bid, ask, bid + ask, k) : new ParityLevel(o.Bid + bid, o.Ask + ask, o.Volume + bid + ask, o.Trades + k);
            }
            return new ParityBar(idx, c.OpenTime, c.CloseTime.AddTicks(-1), true, G(c.Open), G(c.High), G(c.Low), G(c.Close), fp.Ask + fp.Bid, fp.Delta, fp.Delta, fp.Delta, lv);
        }

        private void Five()
        {
            foreach (var g in _b.GroupBy(x => x.OpenTime.AddTicks(-(x.OpenTime.UtcTicks % TimeSpan.FromMinutes(5).Ticks))).Where(g => g.Count() == 5))
            {
                var xs = g.OrderBy(x => x.OpenTime).ToList();
                _f.Five.Add((g.Key.AddMinutes(5), xs[0].Open, xs.Max(x => x.High), xs.Min(x => x.Low), xs[^1].Close));
            }
            _f.Five.Sort((a, b) => a.Close.CompareTo(b.Close));
        }

        private void Trend(int i)
        {
            if (_f.Vwap[i] is not { } vw) return;
            var done = _f.Five.Where(x => x.Close <= _b[i].CloseTime).ToList();
            if (done.Count < 4) return;
            decimal last = done[^1].C, back = done[^4].C;
            _f.Trend5[i] = last > back && last > vw ? 1 : last < back && last < vw ? -1 : 0;
        }

        private void Avwap(int i)
        {
            SpSwing? hi = null, lo = null;
            for (int k = _swings.Count - 1; k >= 0 && (hi is null || lo is null); k--)
            {
                var s = _swings[k];
                if (s.ConfirmBar > i) continue;
                if (s.High) hi ??= s; else lo ??= s;
            }
            decimal? Vw(SpSwing? s)
            {
                if (s is null || _f.Volume[i] is null) return null;
                decimal pv0 = s.Bar > 0 ? _cumPv[s.Bar - 1] : 0, v0 = s.Bar > 0 ? _cumV[s.Bar - 1] : 0, v = _cumV[i] - v0;
                return v > 0 ? (_cumPv[i] - pv0) / v : null;
            }
            _f.AvwapHigh[i] = Vw(hi); _f.AvwapLow[i] = Vw(lo);
        }

        private List<SpDynLevel> DynamicAt(int i)
        {
            var r = new List<SpDynLevel>();
            if (i == 0) return r;
            int k = i - 1;
            void A(string t, string fam, decimal? v) { if (v is { } x) r.Add(new SpDynLevel(t, fam, TypeLabel(t), Math.Round(x, 2))); }
            A("vwap", "vwap", _f.Vwap[k]);
            if (_f.Vwap[k] is { } vw && _f.Sd[k] is { } sd && sd > 0)
            { A("vwap+1", "vwap", vw + sd); A("vwap-1", "vwap", vw - sd); A("vwap+2", "vwap", vw + 2 * sd); A("vwap-2", "vwap", vw - 2 * sd); }
            A("avwap-high", "vwap", _f.AvwapHigh[k]); A("avwap-low", "vwap", _f.AvwapLow[k]);
            A("dev-poc", "dev-profile", _f.DevPoc[k]); A("dev-vah", "dev-profile", _f.DevVah[k]); A("dev-val", "dev-profile", _f.DevVal[k]);
            return r;
        }

        private (decimal Lo, decimal Hi) DynBounds(SpDynLevel d) => (d.Value - 2 * _tick, d.Value + 2 * _tick);

        /// <summary>Referenz-Swing für Divergenzen: letztes bestätigtes Swing-Tief/-Hoch mit Swingkerze ≥ i−30 und Bestätigung ≤ i−1.</summary>
        private SpSwing? RefSwing(int i, bool low)
        {
            for (int k = _swings.Count - 1; k >= 0; k--)
            {
                var s = _swings[k];
                if (s.High == low || s.ConfirmBar > i - 1) continue;
                return s.Bar >= i - 30 ? s : null;
            }
            return null;
        }

        private void Divergences(int i)
        {
            _f.DeltaDivLong[i] = Conf2(i, true) == true; _f.DeltaDivShort[i] = Conf2(i, false) == true;
            _f.CvdDivLong[i] = Conf3(i, true) == true; _f.CvdDivShort[i] = Conf3(i, false) == true;
        }

        private decimal? DeltaReaction(int i)
        {
            if (i < 30 || _f.Delta[i] is not { } d || !Enumerable.Range(i - 30, 30).All(k => _f.Delta[k] is not null) || _in.Fps[i] is not { } fp) return null;
            var xs = Enumerable.Range(i - 30, 30).Select(k => (double)Math.Abs(_f.Delta[k]!.Value)).ToList();
            double mean = xs.Average(), sd = Math.Sqrt(xs.Sum(x => (x - mean) * (x - mean)) / xs.Count);
            if ((double)Math.Abs(d) < mean + 2 * sd) return null;
            return fp.Levels.GroupBy(x => Math.Floor(x.Price / _grid) * _grid).Select(g => (P: g.Key, V: g.Sum(x => x.Bid + x.Ask)))
                .OrderByDescending(x => x.V).ThenBy(x => x.P).First().P;
        }

        // ---------------------------------------------------------------------------------------------- POIs + Zonen
        private SpMember M(string type, string fam, decimal lo, decimal hi, int bar, string? label = null) =>
            new(type, fam, label ?? $"{TypeLabel(type)} {N(lo)}–{N(hi)}", lo, hi, bar, bar >= 0 ? _b[bar].CloseTime : _b[0].OpenTime, _in.Day, 0);

        private void SeedPrior()
        {
            var ms = new List<SpMember>();
            void Profile(SpProfileSource? s, string pre)
            {
                if (s is null) { _unavail.Add($"{(pre == "prev-london" ? "Vor-London" : "Vor-NY")}-Profil: keine vorherige Session vor dem Start aufgenommen."); return; }
                int age = TradingDaysBetween(s.Day, _in.Day);
                SpMember P(string t, decimal lo, decimal hi, string fam) => new(t, fam, $"{TypeLabel(t)} {N(lo)}–{N(hi)} ({s.Day:dd.MM.})", lo, hi, -1, s.EndUtc, s.Day, age);
                var rows = Rows(s.VolumeByRawPrice, _grid);
                var prof = SessionContext.Profile(rows.Where(x => x.V > 0).ToDictionary(x => x.P, x => x.V));
                if (prof.Poc is { } poc) ms.Add(P($"{pre}-poc", poc, poc + _grid - _tick, pre));
                if (prof.Vah is { } vah) ms.Add(P($"{pre}-vah", vah, vah + _grid - _tick, pre));
                if (prof.Val is { } val) ms.Add(P($"{pre}-val", val, val + _grid - _tick, pre));
                foreach (var (lo, hi) in PoiCatalog.Lvn(s.VolumeByRawPrice, _grid)) ms.Add(P($"{pre}-lvn", lo, hi + _grid - _tick, pre));
                foreach (var sh in Shelves(rows)) ms.Add(P($"{pre}-shelf", sh - _tick, sh + _tick, pre));
                ms.Add(P($"{pre}-high", s.High - _tick, s.High + _tick, "prev-extremes"));
                ms.Add(P($"{pre}-low", s.Low - _tick, s.Low + _tick, "prev-extremes"));
            }
            Profile(_in.PrevLondon, "prev-london");
            Profile(_in.PrevNy, "prev-ny");
            if (_in.Composite.Count >= 5)
            {
                var vol = new Dictionary<decimal, decimal>();
                foreach (var s in _in.Composite) foreach (var (p, v) in s.VolumeByRawPrice) vol[p] = vol.GetValueOrDefault(p) + v;
                var oldest = _in.Composite.Min(x => x.Day);
                int age = TradingDaysBetween(oldest, _in.Day);
                var end = _in.Composite.Max(x => x.EndUtc);
                SpMember P(string t, decimal lo, decimal hi) => new(t, "composite", $"{TypeLabel(t)} {N(lo)}–{N(hi)} (5 Sessions ab {oldest:dd.MM.})", lo, hi, -1, end, oldest, age);
                var rows = Rows(vol, _grid);
                var prof = SessionContext.Profile(rows.Where(x => x.V > 0).ToDictionary(x => x.P, x => x.V));
                if (prof.Poc is { } poc) ms.Add(P("composite-poc", poc, poc + _grid - _tick));
                foreach (var (lo, hi) in Nodes(rows)) ms.Add(P("composite-node", lo, hi + _grid - _tick));
                foreach (var (lo, hi) in PoiCatalog.Lvn(vol, _grid)) ms.Add(P("composite-lvn", lo, hi + _grid - _tick));
            }
            else _unavail.Add($"Composite: nur {_in.Composite.Count} von 5 Sessions desselben Fensters vorhanden.");
            foreach (var m in ms.OrderBy(x => x.Low).ThenBy(x => x.High).ThenBy(x => x.Type, StringComparer.Ordinal)) Add(m, -1);
        }

        private void AddSwing(SpSwing s, int i)
        {
            decimal atr = _f.Atrz[i];
            // Equal Highs/Lows: früheres, seither nicht per Schluss überschrittenes Swing gleicher Art innerhalb max(2 Ticks, 0,1·ATRz)
            decimal tol = Math.Max(2 * _tick, 0.1m * atr);
            for (int k = _swings.Count - 1; k >= 0; k--)
            {
                var o = _swings[k];
                if (o.High != s.High || o.Bar >= s.Bar) continue;
                bool intact = Enumerable.Range(o.Bar + 1, i - o.Bar).All(t => s.High ? C(t) <= o.Price : C(t) >= o.Price);
                if (!intact || Math.Abs(o.Price - s.Price) > tol) continue;
                decimal lo = Math.Min(o.Price, s.Price) - _tick, hi = Math.Max(o.Price, s.Price) + _tick;
                Add(M(s.High ? "equal-highs" : "equal-lows", "structure", lo, hi, i), i);
                break;
            }
            _swings.Add(s);
            Add(M(s.High ? "swing-high" : "swing-low", "structure", s.Price - _tick, s.Price + _tick, i, $"{TypeLabel(s.High ? "swing-high" : "swing-low")} {N(s.Price)} ({Hm(_b[s.Bar].OpenTime)})"), i);
        }

        /// <summary>POI einordnen: Mitglied einer aktiven Zone (Abstand ≤ max(2 Ticks, 0,25·ATRz), Breite danach ≤ max(1 Pkt, ATRz)) oder neue Zone.</summary>
        private void Add(SpMember m, int bar)
        {
            decimal atr = bar >= 0 ? _f.Atrz[bar] : 2m;
            decimal tol = Math.Max(2 * _tick, 0.25m * atr), maxW = Math.Max(1m, atr);
            SpZone? best = null; decimal bestGap = decimal.MaxValue;
            foreach (var z in _zones)
            {
                if (z.Invalid) continue;
                decimal gap = Math.Max(0, Math.Max(z.Low - m.High, m.Low - z.High));
                decimal w = Math.Max(z.High, m.High) - Math.Min(z.Low, m.Low);
                if (gap <= tol && w <= maxW && gap < bestGap) { best = z; bestGap = gap; }
            }
            if (best is not null)
            {
                if (best.Members.Any(x => x.Type == m.Type && x.Low == m.Low && x.High == m.High)) return;
                best.Members.Add(m);
                decimal lo = Math.Min(best.Low, m.Low), hi = Math.Max(best.High, m.High);
                bool grew = lo != best.Low || hi != best.High;
                best.Low = lo; best.High = hi;
                best.Events.Add(new SpZoneEvent(bar, "Mitglied", best.Status, $"+ {m.Label}{(grew ? $" → Zone {N(lo)}–{N(hi)}" : "")}", lo, hi));
                return;
            }
            var nz = new SpZone { Id = $"Z{++_zoneSeq}", Low = m.Low, High = m.High, CreatedBar = bar, CreatedAt = m.KnownAt };
            nz.Members.Add(m);
            decimal refPx = bar >= 0 ? C(bar) : O(0);
            nz.RefSide = refPx > nz.High ? 1 : refPx < nz.Low ? -1 : 0;
            nz.Events.Add(new SpZoneEvent(bar, "Neu", SpStatus.New, $"Neue Zone {N(nz.Low)}–{N(nz.High)}: {m.Label}", nz.Low, nz.High));
            _zones.Add(nz);
        }

        private void SetStatus(SpZone z, int i, string st, string text)
        {
            if (z.Status == st) return;
            z.Status = st;
            z.Events.Add(new SpZoneEvent(i, "Status", st, text, z.Low, z.High));
        }

        private void EndTrack(SpZone z, int i, bool reaction, decimal? strength)
        {
            if (z.TrackBar < 0) return;
            if (z.TrackSide != 0)
                _touches.Add(new SpTouchOutcome(z.Id, z.TrackBar, z.Touches, z.TrackSide, z.Members.Select(x => x.Type).Distinct().ToList(),
                    z.Members.Select(x => x.Family).Distinct().ToList(), reaction, strength, z.TrackBroke, i));
            z.TrackBar = -1;
        }

        private void Update(SpZone z, int i)
        {
            bool ov = Ov(i, z.Low, z.High);
            decimal atr = _f.Atrz[i], thr = Math.Max(1m, atr);
            string? status = null;
            // Berührung (neue Episode)
            if (ov && !z.PrevOverlap)
            {
                EndTrack(z, i, false, null);
                z.Touches++;
                z.EpisodeStart = i;
                decimal pc = PrevClose(i);
                int side = pc > z.High ? 1 : pc < z.Low ? -1 : 0;
                z.TrackBar = i; z.TrackSide = side; z.TrackMax = 0; z.TrackBroke = false;
                z.Events.Add(new SpZoneEvent(i, "Berührung", z.Status, $"{z.Touches}. Berührung {(side > 0 ? "von oben" : side < 0 ? "von unten" : "von innen")}", z.Low, z.High, null, z.Touches));
                status = z.Breaks > 0 ? SpStatus.Retest : SpStatus.Touched;
            }
            else if (ov) status = z.Status is SpStatus.Touched or SpStatus.Retest or SpStatus.Reaction ? z.Status : (z.Breaks > 0 ? SpStatus.Retest : SpStatus.Touched);
            z.PrevOverlap = ov;
            // Durchbruch
            bool broke = false;
            if (z.RefSide == 0) z.RefSide = C(i) > z.High ? 1 : C(i) < z.Low ? -1 : 0;
            else if (z.RefSide > 0 ? C(i) <= z.Low - _tick : C(i) >= z.High + _tick)
            {
                z.Breaks++; broke = true; z.RefSide = -z.RefSide;
                z.Events.Add(new SpZoneEvent(i, "Durchbruch", SpStatus.Broken, $"{z.Breaks}. Durchbruch: Schluss {N(C(i))} {(z.RefSide < 0 ? "unter" : "über")} der Zone", z.Low, z.High));
                if (z.TrackBar >= 0) z.TrackBroke = true;
            }
            // Reaktion (binnen 5 Kerzen nach Berührung, vor einem Schluss jenseits der Gegenkante)
            bool reacted = false;
            if (z.TrackBar >= 0)
            {
                if (z.TrackSide == 0) { if (i > z.TrackBar + 5) EndTrack(z, i, false, null); }
                else
                {
                    bool opposite = z.TrackSide > 0 ? C(i) < z.Low : C(i) > z.High;
                    decimal d = z.TrackSide > 0 ? C(i) - z.High : z.Low - C(i);
                    z.TrackMax = Math.Max(z.TrackMax, d);
                    if (opposite) EndTrack(z, i, false, null);
                    else if (d >= thr && i <= z.TrackBar + 5)
                    {
                        decimal str = Math.Round(z.TrackMax / atr, 2);
                        z.Reactions.Add((i, str));
                        z.Events.Add(new SpZoneEvent(i, "Reaktion", SpStatus.Reaction, $"Reaktion {(z.TrackSide > 0 ? "nach oben" : "nach unten")}: Schluss {N(C(i))}, Stärke {N(str)} × ATR", z.Low, z.High, str));
                        EndTrack(z, i, true, str);
                        reacted = true;
                    }
                    else if (i >= z.TrackBar + 5) EndTrack(z, i, false, null);
                }
            }
            if (broke) status = SpStatus.Broken;
            else if (reacted) status = SpStatus.Reaction;
            else if (status is null)
            {
                decimal dist = C(i) > z.High ? C(i) - z.High : z.Low - C(i);
                if (dist <= thr) status = SpStatus.Approach;
                else if (z.Touches == 0) status = SpStatus.Untested;
            }
            if (status is not null) SetStatus(z, i, status, status switch
            {
                SpStatus.Approach => $"Annäherung: Schluss {N(C(i))} innerhalb {N(thr)} Pkt",
                SpStatus.Untested => "bekannt, noch nicht berührt",
                SpStatus.Touched => "Kerze überlappt die Zone",
                SpStatus.Retest => "erneute Überlappung nach Durchbruch",
                _ => status,
            });
            if (z.Breaks >= 2 || z.Touches >= 5)
            {
                EndTrack(z, i, false, null);
                z.InvalidReason = z.Breaks >= 2 ? "zweiter Durchbruch" : "5 Berührungen";
                z.InvalidBar = i;
                z.Status = SpStatus.Invalidated;
                z.Events.Add(new SpZoneEvent(i, "Status", SpStatus.Invalidated, $"Invalidiert: {z.InvalidReason}", z.Low, z.High));
            }
        }

        // ---------------------------------------------------------------------------------------------- Bestätigungen 1–9
        private bool? Conf1(int i, bool lg, decimal lo, decimal hi)
        {
            if (!_f.HaEvaluable[i]) return null;
            return _f.Ha[i].Any(m => m.Side == (lg ? "Sell" : "Buy") && m.Price >= lo - _grid && m.Price <= hi + _grid);
        }

        private bool? Conf2(int i, bool lg)
        {
            var r = RefSwing(i, lg);
            if (r is null || _f.Delta[i] is not { } d || _f.Delta[r.Bar] is not { } dr) return null;
            return lg ? L(i) < r.Price && d > dr && dr < 0 : H(i) > r.Price && d < dr && dr > 0;
        }

        private bool? Conf3(int i, bool lg)
        {
            var r = RefSwing(i, lg);
            if (r is null || _f.Cvd[i] is not { } c || _f.Cvd[r.Bar] is not { } cr) return null;
            return lg ? L(i) < r.Price && c > cr : H(i) > r.Price && c < cr;
        }

        private bool? Conf4(int i, bool lg)
        {
            if (i < 30 || _f.Delta[i] is not { } d || _f.Delta[i - 1] is not { } dp || !Enumerable.Range(i - 30, 30).All(k => _f.Delta[k] is not null)) return null;
            var xs = Enumerable.Range(i - 30, 30).Select(k => Math.Abs(_f.Delta[k]!.Value)).OrderBy(x => x).ToList();
            decimal p60 = xs[(int)Math.Ceiling(0.6 * xs.Count) - 1];
            return (lg ? d > 0 && dp < 0 : d < 0 && dp > 0) && Math.Abs(d) >= p60;
        }

        private bool? Conf5(int i, bool lg)
        {
            if (_f.VolMean20[i] is not { } m || _f.Volume[i] is not { } v || v <= 0) return null;
            decimal rng = H(i) - L(i), body = C(i) - O(i);
            bool side = lg ? _f.Bid[i]!.Value >= 0.55m * v && body >= -0.25m * rng : _f.Ask[i]!.Value >= 0.55m * v && body <= 0.25m * rng;
            return v >= 1.5m * m && side && rng <= _f.Atrz[i];
        }

        private bool? Conf6(int i, bool lg)
        {
            if (_in.Fps[i] is not { } fp || _f.Volume[i] is null) return null;
            var bid = new Dictionary<decimal, decimal>(); var ask = new Dictionary<decimal, decimal>();
            foreach (var (p, b, a, _) in fp.Levels) { bid[p] = bid.GetValueOrDefault(p) + b; ask[p] = ask.GetValueOrDefault(p) + a; }
            var hits = new List<decimal>();
            foreach (var p in fp.Levels.Select(x => x.Price).Distinct().OrderBy(x => x))
            {
                bool ok = lg ? ask.GetValueOrDefault(p) >= 10 && ask.GetValueOrDefault(p) >= 3 * bid.GetValueOrDefault(p - _tick)
                             : bid.GetValueOrDefault(p) >= 10 && bid.GetValueOrDefault(p) >= 3 * ask.GetValueOrDefault(p + _tick);
                if (ok) hits.Add(p);
            }
            int run = 0, best = 0;
            for (int k = 0; k < hits.Count; k++) { run = k > 0 && hits[k] - hits[k - 1] == _tick ? run + 1 : 1; best = Math.Max(best, run); }
            return best >= 3;
        }

        private bool? Conf7(int i, bool lg)
        {
            if (i < 3 || _f.Bid[i] is null || _f.Bid[i - 1] is null || _f.Bid[i - 2] is null) return null;
            if (lg)
                return L(i - 2) <= L(i - 3) && L(i - 1) <= L(i - 2) && L(i) <= L(i - 1) && _f.Bid[i - 2] > _f.Bid[i - 1] && _f.Bid[i - 1] > _f.Bid[i]
                    && H(i) - L(i) < H(i - 2) - L(i - 2) && L(i) >= L(i - 1) - _tick;
            return H(i - 2) >= H(i - 3) && H(i - 1) >= H(i - 2) && H(i) >= H(i - 1) && _f.Ask[i - 2] > _f.Ask[i - 1] && _f.Ask[i - 1] > _f.Ask[i]
                && H(i) - L(i) < H(i - 2) - L(i - 2) && H(i) <= H(i - 1) + _tick;
        }

        private bool? Conf8(int i) => _f.VolMean20[i] is { } m && _f.Volume[i] is { } v ? v >= 2m * m : null;

        private bool? Conf9(int i, bool lg)
        {
            if (i < 2 || _f.Delta[i] is not { } d) return null;
            return lg ? C(i) > Math.Max(H(i - 1), H(i - 2)) && d > 0 : C(i) < Math.Min(L(i - 1), L(i - 2)) && d < 0;
        }

        private bool?[] Confirmations(int i, bool lg, decimal lo, decimal hi) =>
            new[] { Conf1(i, lg, lo, hi), Conf2(i, lg), Conf3(i, lg), Conf4(i, lg), Conf5(i, lg), Conf6(i, lg), Conf7(i, lg), Conf8(i), Conf9(i, lg) };

        // ---------------------------------------------------------------------------------------------- Strategien A–E
        private sealed record Hit(string ZoneId, bool Dynamic, decimal Lo, decimal Hi, IReadOnlyList<string> Types, IReadOnlyList<string> Families, int Episode, decimal Stop,
            bool? Full, string FullText, List<SpFact> Facts, SpZone? Zone, int? BreakoutBar = null);

        private IEnumerable<SpZone> Known(int i) => _zones.Where(z => z.CreatedBar < i && !z.Invalid);

        /// <summary>Beginn der Überlappungsfolge, die Kerze t enthält (t muss überlappen).</summary>
        private int RunStart(int t, decimal lo, decimal hi) { while (t > 0 && Ov(t - 1, lo, hi)) t--; return t; }

        private SpCandidate? Evaluate(string sid, int i, ref int id)
        {
            if (i < 1) return null;
            var longs = new List<Hit>(); var shorts = new List<Hit>();
            foreach (var lg in new[] { true, false })
            {
                var list = lg ? longs : shorts;
                foreach (var z in Known(i))
                {
                    var h = sid switch { "A" => A(i, lg, z), "B" => B(i, lg, z), "C" => Cz(i, lg, z.Id, z.Low, z.High, z, false), "D" => D(i, lg, z), _ => E(i, lg, z) };
                    if (h is not null && Allowed(sid, h)) list.Add(h);
                }
                if (sid == "C")
                    foreach (var d in _dyn[i])
                    {
                        var (lo, hi) = DynBounds(d);
                        var h = Cz(i, lg, $"dyn:{d.Type}", lo, hi, null, true, d);
                        if (h is not null && Allowed(sid, h)) list.Add(h);
                    }
            }
            if (longs.Count == 0 && shorts.Count == 0) return null;
            if (longs.Count > 0 && shorts.Count > 0) return null;   // Long und Short derselben Strategie an derselben Kerze → kein Signal
            bool isLong = longs.Count > 0;
            var hit = (isLong ? longs : shorts).OrderBy(h => Math.Abs(C(i) - (h.Lo + h.Hi) / 2m)).ThenBy(h => h.ZoneId, StringComparer.Ordinal).First();
            _lastEpisode[(sid, hit.ZoneId)] = hit.Episode;
            if (hit.BreakoutBar is { } jb) _usedBreakout.Add((hit.ZoneId, jb));
            var conf = Confirmations(i, isLong, hit.Lo, hit.Hi);
            var (score, parts) = Score(i, isLong, hit);
            decimal? targetC = TargetC(i, isLong, hit.ZoneId);
            var facts = new List<SpFact>(hit.Facts);
            for (int k = 0; k < 9; k++)
                facts.Add(new SpFact($"B{k + 1} {ConfirmationNames[k]}", ConfText(k, i, isLong, hit), conf[k] is null ? "n. a." : conf[k]!.Value ? "ja" : "nein"));
            int touchNo = hit.Zone is { } zz ? (Ov(i, zz.Low, zz.High) && !zz.PrevOverlap ? zz.Touches + 1 : Math.Max(1, zz.Touches)) : 0;
            return new SpCandidate(id++, sid, _in.SessionKey, _day, isLong, i, _b[i].OpenTime, _b[i].CloseTime, hit.ZoneId, hit.Dynamic, hit.Lo, hit.Hi, hit.Types, hit.Families,
                touchNo, hit.Stop, targetC, hit.Full, hit.FullText, conf, score, parts, facts);
        }

        private bool Allowed(string sid, Hit h) =>
            (!_lastEpisode.TryGetValue((sid, h.ZoneId), out var last) || h.Episode > last) && (h.BreakoutBar is not { } j || !_usedBreakout.Contains((h.ZoneId, j)));

        private Hit Mk(SpZone z, int episode, decimal stop, bool? full, string fullText, List<SpFact> facts, int? jb = null) =>
            new(z.Id, false, z.Low, z.High, z.Members.Select(m => m.Type).Distinct().ToList(), z.Members.Select(m => m.Family).Distinct().ToList(), episode, stop, full, fullText, facts, z, jb);

        private Hit? A(int i, bool lg, SpZone z)
        {
            int t = -1;
            for (int k = i; k >= Math.Max(1, i - 2); k--) if (Ov(k, z.Low, z.High)) { t = k; break; }
            if (t < 0) return null;
            int s = RunStart(t, z.Low, z.High);
            if (lg ? !(PrevClose(s) > z.High && C(i) > z.High && C(i) > O(i)) : !(PrevClose(s) < z.Low && C(i) < z.Low && C(i) < O(i))) return null;
            decimal stop = lg ? Enumerable.Range(s, i - s + 1).Min(k => L(k)) - _tick : Enumerable.Range(s, i - s + 1).Max(k => H(k)) + _tick;
            var c1 = Conf1(i, lg, z.Low, z.High);
            var facts = new List<SpFact>
            {
                new("Berührung", $"Zone {N(z.Low)}–{N(z.High)} {(lg ? "von oben" : "von unten")} berührt ab {Hm(_b[s].OpenTime)} (Vorschluss {N(PrevClose(s))})", "ja"),
                new("Schluss", $"Schluss {N(C(i))} {(lg ? ">" : "<")} {(lg ? "Oberkante " + N(z.High) : "Unterkante " + N(z.Low))}, {(lg ? "grüne" : "rote")} Kerze", "ja"),
            };
            return Mk(z, s, stop, c1, "Heavy Absorption in der Zone", facts);
        }

        private Hit? B(int i, bool lg, SpZone z)
        {
            var liq = lg ? LiquidityLong : LiquidityShort;
            if (!z.Members.Any(m => liq.Contains(m.Type))) return null;
            bool ok = lg ? L(i) < z.Low - _tick && C(i) > z.Low && PrevClose(i) >= z.Low : H(i) > z.High + _tick && C(i) < z.High && PrevClose(i) <= z.High;
            if (!ok) return null;
            int s = RunStart(i, z.Low, z.High);
            var c2 = Conf2(i, lg);
            var facts = new List<SpFact>
            {
                new("Liquidität", string.Join(", ", z.Members.Where(m => liq.Contains(m.Type)).Select(m => m.Label).Distinct()), "ja"),
                new("Sweep", lg ? $"Tief {N(L(i))} < Unterkante {N(z.Low)} − 1 Tick, Schluss {N(C(i))} zurück darüber" : $"Hoch {N(H(i))} > Oberkante {N(z.High)} + 1 Tick, Schluss {N(C(i))} zurück darunter", "ja"),
            };
            return Mk(z, s, lg ? L(i) - _tick : H(i) + _tick, c2, "Delta-Divergenz zum letzten Swing", facts);
        }

        private Hit? Cz(int i, bool lg, string id, decimal lo, decimal hi, SpZone? z, bool dyn, SpDynLevel? d = null)
        {
            if (_f.Trend5[i] != (lg ? 1 : -1)) return null;
            if (lg ? !(C(i) > H(i - 1)) : !(C(i) < L(i - 1))) return null;
            int t = -1;
            (decimal Lo, decimal Hi) Bd(int k)
            {
                if (!dyn) return (lo, hi);
                var x = _dyn[k].FirstOrDefault(y => y.Type == d!.Type);
                return x is null ? (decimal.MaxValue, decimal.MinValue) : DynBounds(x);
            }
            for (int k = i; k >= Math.Max(1, i - 1); k--) { var bb = Bd(k); if (Ov(k, bb.Lo, bb.Hi)) { t = k; break; } }
            if (t < 0) return null;
            int s = t;
            while (s > 1) { var bb = Bd(s - 1); if (!Ov(s - 1, bb.Lo, bb.Hi)) break; s--; }
            var bs = Bd(s);
            if (lg ? !(PrevClose(s) > bs.Hi) : !(PrevClose(s) < bs.Lo)) return null;
            bool? full = _f.Bid[i] is { } bi && _f.Bid[i - 1] is { } bp && _f.Delta[i] is { } dl
                ? (lg ? bi < bp && dl > 0 : _f.Ask[i] < _f.Ask[i - 1] && dl < 0) : null;
            var facts = new List<SpFact>
            {
                new("5m-Trend", lg ? "aufwärts (5m-Schluss > 3 Kerzen davor und > VWAP)" : "abwärts (5m-Schluss < 3 Kerzen davor und < VWAP)", "ja"),
                new("Pullback", $"{(dyn ? d!.Label : "Zone")} {N(bs.Lo)}–{N(bs.Hi)} {(lg ? "von oben" : "von unten")} berührt ({Hm(_b[t].OpenTime)})", "ja"),
                new("Wiederaufnahme", lg ? $"Schluss {N(C(i))} > Hoch Vorkerze {N(H(i - 1))}" : $"Schluss {N(C(i))} < Tief Vorkerze {N(L(i - 1))}", "ja"),
            };
            decimal stop = lg ? Math.Min(L(i), L(i - 1)) - _tick : Math.Max(H(i), H(i - 1)) + _tick;
            string ft = lg ? "Bid fällt ggü. Vorkerze und Delta > 0" : "Ask fällt ggü. Vorkerze und Delta < 0";
            if (z is not null) return Mk(z, s, stop, full, ft, facts);
            var cur = Bd(i);
            return new Hit(id, true, cur.Lo, cur.Hi, new[] { d!.Type }, new[] { d.Family }, s, stop, full, ft, facts, null);
        }

        private Hit? D(int i, bool lg, SpZone z)
        {
            int j = -1;
            for (int k = i - 1; k >= Math.Max(1, i - 10); k--)
            {
                if (z.CreatedBar >= k) break;
                bool brk = lg ? C(k) >= z.High + _tick && PrevClose(k) <= z.High : C(k) <= z.Low - _tick && PrevClose(k) >= z.Low;
                if (brk) { j = k; break; }
            }
            if (j < 0) return null;
            bool ok = lg ? L(i) <= z.High + _tick && C(i) > z.High : H(i) >= z.Low - _tick && C(i) < z.Low;
            if (!ok) return null;
            int s = Ov(i, z.Low, z.High) ? RunStart(i, z.Low, z.High) : i;
            bool? full = _f.VolMean20[j] is { } m && _f.Volume[j] is { } vj && _f.Delta[i] is { } dl ? vj >= 1.5m * m && (lg ? dl > 0 : dl < 0) : null;
            var facts = new List<SpFact>
            {
                new("Ausbruch", $"1m {Hm(_b[j].OpenTime)} schloss bei {N(C(j))} {(lg ? "über" : "unter")} der Zone {N(z.Low)}–{N(z.High)}", "ja"),
                new("Retest", lg ? $"Tief {N(L(i))} ≤ Oberkante + 1 Tick, Schluss {N(C(i))} darüber" : $"Hoch {N(H(i))} ≥ Unterkante − 1 Tick, Schluss {N(C(i))} darunter", "ja"),
            };
            return Mk(z, s, lg ? L(i) - _tick : H(i) + _tick, full, "Ausbruchsvolumen ≥ 1,5 × Mittel20 und Delta in Richtung", facts, j);
        }

        private Hit? E(int i, bool lg, SpZone z)
        {
            if (!z.Members.Any(m => LvnTypes.Contains(m.Type))) return null;
            decimal rng = H(i) - L(i);
            bool dirCandle = rng > 0 && (lg ? C(i) > O(i) && C(i) >= H(i) - 0.3m * rng : C(i) < O(i) && C(i) <= L(i) + 0.3m * rng);
            bool ok = lg ? C(i - 1) <= z.Low && C(i) > z.Low + _tick : C(i - 1) >= z.High && C(i) < z.High - _tick;
            if (!ok || !dirCandle) return null;
            decimal need = 2m * _f.Atrz[i];
            var nxt = Known(i).Where(x => x.Id != z.Id && x.Members.Any(m => VolumeTypes.Contains(m.Type)) && (lg ? x.Low > C(i) : x.High < C(i)))
                .Select(x => lg ? x.Low - C(i) : C(i) - x.High).DefaultIfEmpty(decimal.MaxValue).Min();
            if (nxt < need) return null;
            int s = Ov(i, z.Low, z.High) ? RunStart(i, z.Low, z.High) : i;
            bool? full = null;
            if (_f.Delta[i] is { } dl && i >= 10 && Enumerable.Range(i - 10, 10).All(k => _f.Delta[k] is not null))
            {
                decimal mean = Enumerable.Range(i - 10, 10).Average(k => Math.Abs(_f.Delta[k]!.Value));
                full = (lg ? dl > 0 : dl < 0) && Math.Abs(dl) >= 1.5m * mean;
            }
            var facts = new List<SpFact>
            {
                new("LVN", string.Join(", ", z.Members.Where(m => LvnTypes.Contains(m.Type)).Select(m => m.Label).Distinct()), "ja"),
                new("Durchbruch", lg ? $"Vorschluss {N(C(i - 1))} ≤ Unterkante {N(z.Low)}, Schluss {N(C(i))} > Unterkante + 1 Tick" : $"Vorschluss {N(C(i - 1))} ≥ Oberkante {N(z.High)}, Schluss {N(C(i))} < Oberkante − 1 Tick", "ja"),
                new("Raum", nxt == decimal.MaxValue ? "kein HVN/POC in Richtung bekannt" : $"nächster HVN/POC in {N(nxt)} Pkt ≥ 2 × ATRz {N(need)}", "ja"),
            };
            return Mk(z, s, lg ? L(i) - _tick : H(i) + _tick, full, "Delta in Richtung und |Delta| ≥ 1,5 × Mittel der 10 Vorkerzen", facts);
        }

        private decimal? TargetC(int i, bool lg, string zoneId)
        {
            var xs = Known(i).Where(z => z.Id != zoneId && (lg ? z.Low > C(i) : z.High < C(i))).Select(z => lg ? z.Low : z.High).ToList();
            return xs.Count == 0 ? null : lg ? xs.Min() : xs.Max();
        }

        // ---------------------------------------------------------------------------------------------- Score
        private (int, List<SpScorePart>) Score(int i, bool lg, Hit h)
        {
            var parts = new List<SpScorePart>();
            var fams = new HashSet<string>(h.Families);
            var types = new HashSet<string>(h.Types);
            foreach (var d in _dyn[i])
            {
                var (lo, hi) = DynBounds(d);
                if (hi >= h.Lo && lo <= h.Hi) { fams.Add(d.Family); types.Add(d.Type); }
            }
            if (h.Dynamic)
                foreach (var z in Known(i)) if (z.High >= h.Lo && z.Low <= h.Hi) { foreach (var m in z.Members) { fams.Add(m.Family); types.Add(m.Type); } }
            int conf = Math.Min(3, fams.Count - 1);
            parts.Add(new("Konfluenz", conf, $"{fams.Count} unabhängige Familien ({string.Join(", ", fams.OrderBy(x => x, StringComparer.Ordinal))})"));
            bool vol = types.Any(t => VolumeTypes.Contains(t) || t == "dev-poc");
            parts.Add(new("Volumenkonzentration", vol ? 1 : 0, vol ? "POC / Composite-Node / HVN in der Zone" : "kein POC/HVN"));
            if (h.Zone is { } z0)
            {
                int no = Ov(i, z0.Low, z0.High) && !z0.PrevOverlap ? z0.Touches + 1 : Math.Max(1, z0.Touches);
                int fr = no == 1 ? 1 : no >= 3 ? -1 : 0;
                parts.Add(new("Frische", fr, $"{no}. Berührung"));
                int age = z0.Members.Max(m => m.AgeDays);
                parts.Add(new("Alter", age > 1 ? -1 : 0, $"ältestes Mitglied {age} Handelstag(e)"));
                var prior = z0.Reactions.Where(r => r.Bar < i).Select(r => r.Strength).DefaultIfEmpty(0).Max();
                parts.Add(new("frühere Reaktion", prior >= 1.5m ? 1 : 0, prior > 0 ? $"stärkste frühere Reaktion {N(prior)} × ATR" : "keine frühere Reaktion"));
            }
            else
            {
                parts.Add(new("Frische", 0, "dynamisches Level (keine Berührungshistorie)"));
                parts.Add(new("Alter", 0, "dynamisches Level"));
                parts.Add(new("frühere Reaktion", 0, "dynamisches Level"));
            }
            int tr = _f.Trend5[i];
            parts.Add(new("5m-Kontext", tr == 0 ? 0 : (tr > 0) == lg ? 1 : -1, tr == 0 ? "kein 5m-Trend / zu wenig Daten" : tr > 0 ? "5m aufwärts" : "5m abwärts"));
            decimal atr = _f.Atrz[i];
            var room = Known(i).Where(z => z.Id != h.ZoneId && (lg ? z.Low > C(i) : z.High < C(i))).Select(z => lg ? z.Low - C(i) : C(i) - z.High).DefaultIfEmpty(decimal.MaxValue).Min();
            int rp = room >= 3 * atr ? 1 : room < atr ? -1 : 0;
            parts.Add(new("Raum", rp, room == decimal.MaxValue ? "keine Gegenzone bekannt" : $"Gegenzone in {N(room)} Pkt (ATRz {N(Math.Round(atr, 2))})"));
            int vp = 0; string vt = "zu wenig Daten (30 Kerzen)";
            if (i >= 29 && _f.Atr14[i] is { } a14)
            {
                var xs = Enumerable.Range(13, i - 12).Select(k => _f.Atr14[k]!.Value).OrderBy(x => x).ToList();
                decimal med = xs.Count % 2 == 1 ? xs[xs.Count / 2] : (xs[xs.Count / 2 - 1] + xs[xs.Count / 2]) / 2m;
                vp = a14 > 2 * med ? -1 : 0; vt = $"ATR14 {N(Math.Round(a14, 2))} vs. Median {N(Math.Round(med, 2))}";
            }
            parts.Add(new("Volatilität", vp, vt));
            return (parts.Sum(p => p.Points), parts);
        }

        private string ConfText(int k, int i, bool lg, Hit h)
        {
            string dl = _f.Delta[i] is { } d ? N(d) : "n. a.";
            switch (k)
            {
                case 0:
                    if (!_f.HaEvaluable[i]) return "unter 100 Kerzen mit Footprint – nicht auswertbar";
                    var ms = _f.Ha[i].Where(m => m.Side == (lg ? "Sell" : "Buy")).ToList();
                    return ms.Count == 0 ? $"kein {(lg ? "Bid" : "Ask")}-Marker (Schwelle {N(Math.Round(_f.HaThreshold[i] ?? 0, 1))})"
                        : string.Join(", ", ms.Select(m => $"{(lg ? "Bid" : "Ask")} {N(m.Volume)} bei {N(m.Price)} (Schwelle {N(Math.Round(m.Threshold, 1))})"));
                case 1: case 2:
                    var r = RefSwing(i, lg);
                    if (r is null) return "kein bestätigtes Swing der letzten 30 Kerzen";
                    return k == 1 ? $"Ref. {(lg ? "Tief" : "Hoch")} {N(r.Price)} ({Hm(_b[r.Bar].OpenTime)}, Delta {(_f.Delta[r.Bar] is { } x ? N(x) : "n. a.")}) – jetzt Delta {dl}"
                        : $"Ref. {(lg ? "Tief" : "Hoch")} {N(r.Price)} (CVD {(_f.Cvd[r.Bar] is { } y ? N(y) : "n. a.")}) – jetzt CVD {(_f.Cvd[i] is { } cc ? N(cc) : "n. a.")}";
                case 3: return $"Delta {dl}, Vorkerze {(i > 0 && _f.Delta[i - 1] is { } p ? N(p) : "n. a.")}";
                case 4: case 7: return _f.VolMean20[i] is { } m ? $"Volumen {N(_f.Volume[i] ?? 0)} vs. Mittel20 {N(Math.Round(m, 0))}" : "unter 20 Kerzen – nicht auswertbar";
                case 5: return "≥ 3 benachbarte Rohpreise mit 3:1-Diagonal-Imbalance";
                case 6: return lg ? "3 tiefere Tiefs mit fallendem Bid-Volumen und kleiner werdender Spanne" : "3 höhere Hochs mit fallendem Ask-Volumen und kleiner werdender Spanne";
                default: return lg ? $"Schluss {N(C(i))} vs. Hoch der 2 Vorkerzen, Delta {dl}" : $"Schluss {N(C(i))} vs. Tief der 2 Vorkerzen, Delta {dl}";
            }
        }
    }
}
