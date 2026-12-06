using System.Globalization;
using TradingBot.Application.MarketState.Parity;
using TradingBot.Application.Sessions;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

// MNQ Orderflow Scalper (docs/SCALPER_RULES.md, vor dem Lauf festgelegt). Sechs Varianten S1–S6 auf 1m-Kerzen + Original-1m-Footprint.
// Alles wird am 1m-Schluss entschieden und nur aus Daten bis zu diesem Schluss berechnet. Liefert Signale (Stop + Begründung) – keine Orders.

/// <summary>Ein Wert der Entscheidungsspur. Kind: "Auslöser" (Regel der Variante) oder "Kontext" (nur gezeigt).</summary>
public sealed record ScalpFact(string Name, string Kind, string Text, decimal? Value, decimal? Threshold, string Result);
/// <summary>Preislevel/Zone, die zum Signal gehört (bekannt ab <see cref="KnownAt"/>).</summary>
public sealed record ScalpLevel(string Label, string Kind, decimal Low, decimal High, DateTimeOffset KnownAt);
public sealed record ScalpSignal(int Id, string Variant, string Session, string Day, bool Long, DateTimeOffset SignalBarOpen, DateTimeOffset DecidedAt,
    decimal Stop, decimal RefPrice, IReadOnlyList<ScalpFact> Facts, IReadOnlyList<ScalpLevel> Levels);
public sealed record ScalpHaMark(int Bar, string Side, decimal Price, decimal Volume, decimal Threshold);

/// <summary>Merkmale je 1m-Kerze, jeweils bekannt am Schluss dieser Kerze (null = nicht belegt).</summary>
public sealed class ScalpFeatures
{
    public required decimal?[] Delta, Cvd, Vwap, VwapBefore, Atr, VolMean10, AbsDeltaMean10, Volume, HaThreshold;
    public required bool[] HaEvaluable;
    public required List<ScalpHaMark>[] Ha;
    /// <summary>Vor Kerze i bekannte, unberührte HVN-Zonen (Unter-/Oberkante in Preisen, bekannt ab).</summary>
    public required List<ScalpLevel>[] HvnBefore;
    public required List<ScalpLevel> Lvn;
    /// <summary>Abgeschlossene 5m-Kerzen (Schlusszeit, O, H, L, C).</summary>
    public required List<(DateTimeOffset Close, decimal O, decimal H, decimal L, decimal C)> Five;
}

public static class ScalpDetector
{
    public static readonly (string Id, string Label)[] Variants =
    {
        ("sweep", "S1 Liquiditätssweep + Absorption + Delta-Umkehr"), ("momentum", "S2 Momentum-Ausbruch + Volumenanstieg"),
        ("vwap", "S3 VWAP-Pullback in Trendrichtung"), ("hvn-ha", "S4 HVN-Rejection + Heavy Absorption"),
        ("lvn", "S5 LVN-Durchbruch + Delta-Momentum"), ("range5m", "S6 Breakout + Retest 5m-Range"),
    };
    public const string ComboId = "combo", ComboLabel = "SC Kombi-Scalper (S1–S6, ein Konto)";

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(decimal d) => d.ToString("0.##", De);
    private static string T(DateTimeOffset t) => t.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Merkmale einer Session. grid = Raster für HA/HVN (1,0); prevNyVolume = Volumen je Rohpreis des vorherigen NY-Fensters (LVN).</summary>
    public static ScalpFeatures Features(IReadOnlyList<Candle> bars, IReadOnlyList<MinuteFootprint?> fps, decimal tick, decimal grid,
        IReadOnlyDictionary<decimal, decimal>? prevNyVolume, DateTimeOffset prevNyEnd)
    {
        int n = bars.Count;
        var f = new ScalpFeatures
        {
            Delta = new decimal?[n], Cvd = new decimal?[n], Vwap = new decimal?[n], VwapBefore = new decimal?[n], Atr = new decimal?[n], VolMean10 = new decimal?[n],
            AbsDeltaMean10 = new decimal?[n], Volume = new decimal?[n], HaThreshold = new decimal?[n], HaEvaluable = new bool[n], Ha = new List<ScalpHaMark>[n],
            HvnBefore = new List<ScalpLevel>[n], Lvn = new List<ScalpLevel>(), Five = new(),
        };
        decimal pv = 0, vv = 0, cvd = 0; bool ok = true;
        var ha = new HeavyAbsorptionRule();
        var hvn = new HvnProfileModel(grid);
        var seen = new Dictionary<string, DateTimeOffset>();
        var parity = new List<ParityBar>();
        bool parityOk = true;
        for (int i = 0; i < n; i++)
        {
            var c = bars[i];
            f.VwapBefore[i] = ok && vv > 0 ? pv / vv : null;
            // HVN: vor Kerze i bekannte, unberührte, abgeschlossene Zonen
            f.HvnBefore[i] = parityOk
                ? hvn.ZonesNow(null).Where(z => !z.ProfileOpen && !z.Touched)
                    .Select(z => (z, id: $"{z.ProfileStart:HHmm}-{z.Low.ToString(CultureInfo.InvariantCulture)}"))
                    .Where(x => seen.ContainsKey(x.id))
                    .Select(x => new ScalpLevel($"HVN {T(x.z.ProfileStart)}–{T(x.z.ProfileStart.AddMinutes(30))}", "hvn", x.z.Low, x.z.High + grid - tick, seen[x.id])).ToList()
                : new List<ScalpLevel>();
            f.Ha[i] = new List<ScalpHaMark>();
            if (fps[i] is { } fp && ok)
            {
                foreach (var (p, b, a, _) in fp.Levels) { pv += p * (a + b); vv += a + b; }
                cvd += fp.Delta;
                f.Delta[i] = fp.Delta; f.Cvd[i] = cvd; f.Volume[i] = fp.Ask + fp.Bid; f.Vwap[i] = vv > 0 ? pv / vv : null;
            }
            else ok = false;   // fehlende Minute → ab hier keine footprint-basierten Werte
            if (i >= 10 && Enumerable.Range(i - 10, 10).All(k => f.Volume[k] is not null))
            {
                f.VolMean10[i] = Enumerable.Range(i - 10, 10).Average(k => f.Volume[k]!.Value);
                f.AbsDeltaMean10[i] = Enumerable.Range(i - 10, 10).Average(k => Math.Abs(f.Delta[k]!.Value));
            }
            if (i >= 13)
                f.Atr[i] = Enumerable.Range(i - 13, 14).Average(k => k == 0 ? bars[k].High - bars[k].Low
                    : Math.Max(bars[k].High - bars[k].Low, Math.Max(Math.Abs(bars[k].High - bars[k - 1].Close), Math.Abs(bars[k].Low - bars[k - 1].Close))));
            // HA + HVN-Modell mit Kerze i (Raster grid)
            if (fps[i] is { } f2 && parityOk)
            {
                var pb = ToParity(c, f2, parity.Count, grid);
                parity.Add(pb);
                var (thr, marks, _) = ha.Evaluate(parity, parity.Count - 1);
                f.HaEvaluable[i] = thr is not null; f.HaThreshold[i] = thr;
                f.Ha[i] = marks.Select(m => new ScalpHaMark(i, m.Side, m.Price, m.Volume, m.Threshold)).ToList();
                hvn.OnBarClosed(pb);
                hvn.Touch(pb, c.CloseTime);
                foreach (var z in hvn.ZonesNow(null).Where(z => !z.ProfileOpen))
                    seen.TryAdd($"{z.ProfileStart:HHmm}-{z.Low.ToString(CultureInfo.InvariantCulture)}", c.CloseTime);
            }
            else parityOk = false;
        }
        foreach (var g in bars.GroupBy(b => b.OpenTime.AddTicks(-(b.OpenTime.UtcTicks % TimeSpan.FromMinutes(5).Ticks))).Where(g => g.Count() == 5))
        {
            var xs = g.OrderBy(x => x.OpenTime).ToList();
            f.Five.Add((g.Key.AddMinutes(5), xs[0].Open, xs.Max(x => x.High), xs.Min(x => x.Low), xs[^1].Close));
        }
        f.Five.Sort((a, b) => a.Close.CompareTo(b.Close));
        if (prevNyVolume is not null)
            foreach (var (lo, hi) in PoiCatalog.Lvn(prevNyVolume, grid))
                f.Lvn.Add(new ScalpLevel($"LVN Vortag-NY {N(lo)}–{N(hi + grid - tick)}", "lvn", lo, hi + grid - tick, prevNyEnd));
        return f;
    }

    private static ParityBar ToParity(Candle c, MinuteFootprint fp, int idx, decimal grid)
    {
        decimal G(decimal p) => Math.Floor(p / grid) * grid;
        var lv = new SortedDictionary<decimal, ParityLevel>();
        foreach (var (p, bid, ask, k) in fp.Levels)
        {
            var g = G(p);
            var o = lv.GetValueOrDefault(g);
            lv[g] = o is null ? new ParityLevel(bid, ask, bid + ask, k) : new ParityLevel(o.Bid + bid, o.Ask + ask, o.Volume + bid + ask, o.Trades + k);
        }
        return new ParityBar(idx, c.OpenTime, c.CloseTime.AddTicks(-1), true, G(c.Open), G(c.High), G(c.Low), G(c.Close), fp.Ask + fp.Bid, fp.Delta, fp.Delta, fp.Delta, lv);
    }

    /// <summary>Alle Signale einer Session für eine Variante. idStart: fortlaufende Ids über Sessions.</summary>
    public static List<ScalpSignal> Detect(string variant, PlannedSessionWindow w, IReadOnlyList<Candle> bars, IReadOnlyList<MinuteFootprint?> fps, ScalpFeatures f,
        decimal tick, ref int idStart)
    {
        var res = new List<ScalpSignal>();
        int n = bars.Count;
        string day = w.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        // S6-Zustand je Richtung
        (int Brk, decimal Lvl, decimal Lo, decimal Hi, DateTimeOffset Known)? armL = null, armS = null;
        for (int i = 1; i < n; i++)
        {
            var c = bars[i];
            if (c.CloseTime > w.CloseOutUtc) break;       // keine Signale, deren Einstieg nach dem Close-Out läge
            foreach (var isLong in new[] { true, false })
            {
                var trig = new List<ScalpFact>(); var lv = new List<ScalpLevel>();
                decimal? stop = variant switch
                {
                    "sweep" => Sweep(i, isLong, trig, lv),
                    "momentum" => Momentum(i, isLong, trig, lv),
                    "vwap" => Vwap(i, isLong, trig, lv),
                    "hvn-ha" => HvnHa(i, isLong, trig, lv),
                    "lvn" => Lvn(i, isLong, trig, lv),
                    "range5m" => Range5(i, isLong, trig, lv),
                    _ => throw new ArgumentException(variant),
                };
                if (stop is not { } s) continue;
                var facts = trig.Concat(Context(i, isLong)).ToList();
                res.Add(new ScalpSignal(idStart++, variant, w.Key, day, isLong, c.OpenTime, c.CloseTime, s, c.Close, facts, lv));
            }
        }
        return res;

        bool Dir(int k, bool l) => l ? bars[k].Close > bars[k].Open && bars[k].Close >= bars[k].Low + 0.7m * (bars[k].High - bars[k].Low)
                                     : bars[k].Close < bars[k].Open && bars[k].Close <= bars[k].High - 0.7m * (bars[k].High - bars[k].Low);
        decimal Ext(int k, bool l) => l ? bars[k].Low - tick : bars[k].High + tick;
        ScalpFact F(string name, string text, decimal? v, decimal? thr, bool okk) => new(name, "Auslöser", text, v, thr, okk ? "erfüllt" : "nicht erfüllt");

        decimal? Sweep(int i, bool l, List<ScalpFact> t, List<ScalpLevel> lv)
        {
            if (i < 20 || fps[i] is not { } fp || f.Delta[i] is not { } d || f.Delta[i - 1] is not { } d1) return null;
            var c = bars[i];
            decimal pool = l ? Enumerable.Range(i - 20, 20).Min(k => bars[k].Low) : Enumerable.Range(i - 20, 20).Max(k => bars[k].High);
            bool swept = l ? c.Low < pool && c.Close > pool : c.High > pool && c.Close < pool;
            if (!swept) return null;
            decimal side = l ? fp.Bid : fp.Ask;
            decimal edge = l ? fp.Levels.Where(x => x.Price <= c.Low + 2 * tick).Sum(x => x.Bid) : fp.Levels.Where(x => x.Price >= c.High - 2 * tick).Sum(x => x.Ask);
            decimal share = side > 0 ? edge / side : 0;
            if (share < 0.30m) return null;
            if (l ? !(d > 0 && d1 < 0) : !(d < 0 && d1 > 0)) return null;
            t.Add(F("Sweep", $"{(l ? "Tief" : "Hoch")} {N(l ? c.Low : c.High)} {(l ? "unter" : "über")} dem {(l ? "tiefsten Tief" : "höchsten Hoch")} der 20 Kerzen davor ({N(pool)}), Schluss {N(c.Close)} wieder {(l ? "darüber" : "darunter")}.", l ? c.Low : c.High, pool, true));
            t.Add(F("Absorption", $"{(l ? "Bid" : "Ask")}-Volumen der äußersten 3 Rohpreise {N(edge)} = {N(share * 100)} % des {(l ? "Bid" : "Ask")}-Volumens der Kerze (≥ 30 %).", Math.Round(share * 100, 1), 30, true));
            t.Add(F("Delta-Umkehr", $"Delta {N(d)} {(l ? "> 0" : "< 0")} nach Vorkerze {N(d1)}.", d, 0, true));
            lv.Add(new ScalpLevel($"Pool {N(pool)}", "pool", pool, pool, bars[i - 1].CloseTime));
            return Ext(i, l);
        }

        decimal? Momentum(int i, bool l, List<ScalpFact> t, List<ScalpLevel> lv)
        {
            if (i < 15 || f.Delta[i] is not { } d || f.VolMean10[i] is not { } vm || f.Volume[i] is not { } v) return null;
            var c = bars[i];
            decimal ext = l ? Enumerable.Range(i - 15, 15).Max(k => bars[k].High) : Enumerable.Range(i - 15, 15).Min(k => bars[k].Low);
            if (l ? c.Close <= ext : c.Close >= ext) return null;
            if (v < 1.5m * vm || (l ? d <= 0 : d >= 0) || !Dir(i, l)) return null;
            t.Add(F("Ausbruch", $"Schluss {N(c.Close)} {(l ? "über dem höchsten Hoch" : "unter dem tiefsten Tief")} der 15 Kerzen davor ({N(ext)}).", c.Close, ext, true));
            t.Add(F("Volumenanstieg", $"Volumen {N(v)} ≥ 1,5 × Mittel der 10 Kerzen davor ({N(vm)}).", v, Math.Round(1.5m * vm, 1), true));
            t.Add(F("Delta", $"Delta {N(d)} {(l ? "> 0" : "< 0")}.", d, 0, true));
            t.Add(F("Richtungskerze", $"Schluss im {(l ? "oberen" : "unteren")} 30 % der Spanne, {(l ? "grün" : "rot")}.", null, null, true));
            lv.Add(new ScalpLevel($"15-Kerzen-{(l ? "Hoch" : "Tief")} {N(ext)}", "range", ext, ext, bars[i - 1].CloseTime));
            return Ext(i, l);
        }

        decimal? Vwap(int i, bool l, List<ScalpFact> t, List<ScalpLevel> lv)
        {
            if (i < 15 || f.Vwap[i] is not { } vw || f.VwapBefore[i] is not { } vb || f.Vwap[i - 10] is not { } vw10 || f.Delta[i] is not { } d) return null;
            var c = bars[i];
            if (l ? vw <= vw10 : vw >= vw10) return null;
            int side = Enumerable.Range(i - 5, 5).Count(k => f.Vwap[k] is { } v && (l ? bars[k].Close > v : bars[k].Close < v));
            if (side < 4) return null;
            var five = f.Five.LastOrDefault(x => x.Close <= c.CloseTime);
            if (five == default) return null;
            int k5 = -1; for (int k = 0; k <= i; k++) if (bars[k].CloseTime == five.Close) k5 = k;
            if (k5 < 0 || f.Vwap[k5] is not { } v5 || (l ? five.C <= v5 : five.C >= v5)) return null;
            if (l ? c.Low > vb + tick : c.High < vb - tick) return null;
            if ((l ? c.Close <= vw : c.Close >= vw) || !Dir(i, l) || (l ? d <= 0 : d >= 0)) return null;
            t.Add(F("Trend", $"VWAP {N(vw)} {(l ? ">" : "<")} VWAP vor 10 Kerzen {N(vw10)}; {side}/5 Schlüsse {(l ? "über" : "unter")} VWAP; 5m {T(five.Close)} schloss {N(five.C)} {(l ? "über" : "unter")} VWAP {N(v5)}.", vw, vw10, true));
            t.Add(F("Pullback", $"{(l ? "Tief" : "Hoch")} {N(l ? c.Low : c.High)} berührt VWAP vor der Kerze {N(vb)} (± 1 Tick).", l ? c.Low : c.High, vb, true));
            t.Add(F("Rückeroberung", $"Schluss {N(c.Close)} {(l ? "über" : "unter")} VWAP {N(vw)}, Richtungskerze, Delta {N(d)}.", c.Close, vw, true));
            lv.Add(new ScalpLevel($"VWAP {N(vb)}", "vwap", vb, vb, bars[i - 1].CloseTime));
            return Ext(i, l);
        }

        decimal? HvnHa(int i, bool l, List<ScalpFact> t, List<ScalpLevel> lv)
        {
            if (!f.HaEvaluable[i] || f.HvnBefore[i].Count == 0) return null;
            var c = bars[i]; var p = bars[i - 1];
            foreach (var z in f.HvnBefore[i])
            {
                bool rej = l ? p.Close > z.High && c.Low <= z.High && c.Close > z.High : p.Close < z.Low && c.High >= z.Low && c.Close < z.Low;
                if (!rej) continue;
                var m = f.Ha[i].FirstOrDefault(x => x.Side == (l ? "Sell" : "Buy") && x.Price >= z.Low - 1 && x.Price <= z.High + 1);
                if (m is null) continue;
                t.Add(F("HVN-Rejection", $"Vorkerze schloss {N(p.Close)} {(l ? "über" : "unter")} der Zone {N(z.Low)}–{N(z.High)}; Kerze berührt sie und schließt {N(c.Close)} wieder {(l ? "darüber" : "darunter")}.", c.Close, l ? z.High : z.Low, true));
                t.Add(F("Heavy Absorption", $"Marker „{m.Side}“ bei {N(m.Price)}: {N(m.Volume)} Kontrakte ≥ Schwelle {N(m.Threshold)} (100 Kerzen, Mittel + 2σ, nur Docht).", m.Volume, Math.Round(m.Threshold, 1), true));
                lv.Add(z);
                return Ext(i, l);
            }
            return null;
        }

        decimal? Lvn(int i, bool l, List<ScalpFact> t, List<ScalpLevel> lv)
        {
            if (f.Lvn.Count == 0 || f.Delta[i] is not { } d || f.AbsDeltaMean10[i] is not { } am) return null;
            var c = bars[i]; var p = bars[i - 1];
            foreach (var z in f.Lvn)
            {
                bool brk = l ? p.Close <= z.High && c.Close > z.High + tick : p.Close >= z.Low && c.Close < z.Low - tick;
                if (!brk) continue;
                if ((l ? d <= 0 : d >= 0) || Math.Abs(d) < 1.5m * am || !Dir(i, l)) return null;
                t.Add(F("LVN-Durchbruch", $"Schluss {N(c.Close)} {(l ? "über" : "unter")} der LVN {N(z.Low)}–{N(z.High)} (Vorkerze {N(p.Close)} noch nicht).", c.Close, l ? z.High : z.Low, true));
                t.Add(F("Delta-Momentum", $"|Delta| {N(Math.Abs(d))} ≥ 1,5 × Mittel |Delta| der 10 Kerzen davor ({N(am)}), Vorzeichen in Richtung.", Math.Abs(d), Math.Round(1.5m * am, 1), true));
                t.Add(F("Richtungskerze", "Schluss im äußeren 30 % der Spanne.", null, null, true));
                lv.Add(z);
                return Ext(i, l);
            }
            return null;
        }

        decimal? Range5(int i, bool l, List<ScalpFact> t, List<ScalpLevel> lv)
        {
            var c = bars[i];
            ref var arm = ref (l ? ref armL : ref armS);
            if (arm is { } a)
            {
                bool lost = l ? c.Close < a.Lvl : c.Close > a.Lvl;
                if (i > a.Brk + 5 || lost) arm = null;
                else
                {
                    bool retest = l ? c.Low <= a.Lvl + tick && c.Close > a.Lvl : c.High >= a.Lvl - tick && c.Close < a.Lvl;
                    if (retest && (Dir(i, l) || (l ? c.Close > c.Open : c.Close < c.Open)))
                    {
                        arm = null;
                        t.Add(F("5m-Range", $"Abgeschlossene 5m-Kerze bis {T(a.Known)}: {N(a.Lo)}–{N(a.Hi)} (Spanne {N(a.Hi - a.Lo)} ≥ 2).", a.Hi - a.Lo, 2, true));
                        t.Add(F("Ausbruch", $"1m {T(bars[a.Brk].OpenTime)} schloss {N(bars[a.Brk].Close)} {(l ? "über" : "unter")} {N(a.Lvl)}.", bars[a.Brk].Close, a.Lvl, true));
                        t.Add(F("Retest", $"{i - a.Brk}. Kerze danach: {(l ? "Tief" : "Hoch")} {N(l ? c.Low : c.High)} am Level (± 1 Tick), Schluss {N(c.Close)} {(l ? "darüber" : "darunter")}; kein Schluss jenseits seit dem Ausbruch.", l ? c.Low : c.High, a.Lvl, true));
                        lv.Add(new ScalpLevel($"5m-Range {N(a.Lo)}–{N(a.Hi)}", "range", a.Lo, a.Hi, a.Known));
                        return Ext(i, l);
                    }
                    return null;
                }
            }
            var five = f.Five.LastOrDefault(x => x.Close <= c.OpenTime);
            if (five == default || five.H - five.L < 2) return null;
            decimal lvl = l ? five.H : five.L;
            if (l ? c.Close > lvl && bars[i - 1].Close <= lvl : c.Close < lvl && bars[i - 1].Close >= lvl)
                arm = (i, lvl, five.L, five.H, five.Close);
            return null;
        }

        IEnumerable<ScalpFact> Context(int i, bool l)
        {
            var c = bars[i];
            string Dirn(bool ok) => ok ? "in Richtung" : "gegen Richtung";
            if (f.Delta[i] is { } d) yield return new("Delta", "Kontext", $"Delta der Kerze {N(d)}.", d, null, Dirn(l ? d > 0 : d < 0));
            if (f.Cvd[i] is { } cv) yield return new("CVD", "Kontext", $"Session-CVD {N(cv)}.", cv, null, Dirn(l ? cv > 0 : cv < 0));
            if (f.Volume[i] is { } v) yield return new("Volumen", "Kontext", f.VolMean10[i] is { } vm ? $"Volumen {N(v)} gegen Mittel 10 {N(Math.Round(vm, 1))}." : $"Volumen {N(v)} (weniger als 10 Vorgänger).",
                v, f.VolMean10[i] is { } vm2 ? Math.Round(vm2, 1) : null, f.VolMean10[i] is { } vm3 ? (v >= vm3 ? "über Mittel" : "unter Mittel") : "nicht auswertbar");
            if (f.Vwap[i] is { } vw) yield return new("VWAP", "Kontext", $"Schluss {N(c.Close)} gegen Session-VWAP {N(Math.Round(vw, 2))}.", Math.Round(vw, 2), null, Dirn(l ? c.Close > vw : c.Close < vw));
            else yield return new("VWAP", "Kontext", "Footprint lückenhaft – VWAP nicht belegt.", null, null, "nicht auswertbar");
            yield return f.Atr[i] is { } at ? new("ATR 14", "Kontext", $"Mittlere True Range der 14 Kerzen bis jetzt {N(Math.Round(at, 2))} Punkte.", Math.Round(at, 2), null, "gemessen")
                : new("ATR 14", "Kontext", "Weniger als 14 Kerzen in der Session.", null, null, "nicht auswertbar");
            if (!f.HaEvaluable[i]) yield return new("Heavy Absorption", "Kontext", $"Nicht auswertbar: {i + 1} von 100 Kerzen mit Footprint in der Session.", null, 100, "nicht auswertbar");
            else
            {
                var m = f.Ha[i].FirstOrDefault(x => x.Side == (l ? "Sell" : "Buy"));
                yield return new("Heavy Absorption", "Kontext", m is null ? $"Kein Marker auf der {(l ? "Bid" : "Ask")}-Seite (Schwelle {N(Math.Round(f.HaThreshold[i] ?? 0, 1))})."
                    : $"Marker „{m.Side}“ bei {N(m.Price)}: {N(m.Volume)} ≥ {N(Math.Round(m.Threshold, 1))}.", m?.Volume, f.HaThreshold[i] is { } th ? Math.Round(th, 1) : null, m is null ? "kein Marker" : "Marker");
            }
            var hz = f.HvnBefore[i].FirstOrDefault(z => c.Close >= z.Low - 2 && c.Close <= z.High + 2);
            yield return new("HVN", "Kontext", f.HvnBefore[i].Count == 0 ? "Keine aktive HVN-Zone (Nachbau, gegen ATAS ungeprüft)." : hz is null ? $"{f.HvnBefore[i].Count} aktive HVN-Zonen, keine innerhalb 2 Pkt."
                : $"Schluss nahe {hz.Label} {N(hz.Low)}–{N(hz.High)}.", null, null, f.HvnBefore[i].Count == 0 ? "keine" : hz is null ? "nicht nahe" : "nahe");
            var lz = f.Lvn.FirstOrDefault(z => c.Close >= z.Low - 2 && c.Close <= z.High + 2);
            yield return new("LVN", "Kontext", f.Lvn.Count == 0 ? "Keine LVN im Vortags-NY-Profil (oder Profil fehlt)." : lz is null ? $"{f.Lvn.Count} LVN im Vortagsprofil, keine innerhalb 2 Pkt." : $"Schluss nahe {lz.Label}.",
                null, null, f.Lvn.Count == 0 ? "keine" : lz is null ? "nicht nahe" : "nahe");
        }
    }
}
