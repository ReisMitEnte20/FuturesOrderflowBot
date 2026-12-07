using TradingBot.Application.Sessions;
using TradingBot.Domain.Models;

namespace TradingBot.Application.Strategies.Research;

/// <summary>Ergebnis einer Session: Spur (Range, Aktivierung, Pullback, Bestätigung) und je Variante Signal oder Sperrgrund.</summary>
public sealed record OipSignal(bool Long, int PullbackBar, int ConfirmBar, DateTimeOffset DecidedAt, decimal RefPrice, decimal Stop);

public sealed record OipResult(
    string Session, string Day, decimal? RangeHigh, decimal? RangeLow, DateTimeOffset? RangeKnownAt,
    int? ActivationBar, DateTimeOffset? ActivationClose, bool? Long, int? PullbackBar, int? ConfirmBar,
    OipSignal? Price, string? PriceBlock, OipSignal? Delta, string? DeltaBlock, decimal?[] Vwap, decimal?[] DeltaPerBar);

/// <summary>
/// Erster Pullback nach bestätigtem Eröffnungsimpuls (docs/LUCID_21D_FREEZE.md, eingefroren 2026-12-07). Kausal: jede Entscheidung nutzt nur
/// Kerzen bis zu ihrem Schluss. Liefert nur Signale mit Stop – keine Orders. Fehlender Footprint = VWAP/Delta nicht verfügbar (nie 0).
/// </summary>
public static class OpeningImpulsePullback
{
    public const string Id = "oip";
    public const string Name = "Erster Pullback nach Eröffnungsimpuls";
    public const string RulesDoc = "docs/LUCID_21D_FREEZE.md";
    public const int RangeMinutes = 15, PullbackBars = 10;

    /// <summary>Kausaler Session-VWAP (Footprint-Stufen) und Delta je Kerze; ab der ersten Footprint-Lücke VWAP null.</summary>
    public static (decimal?[] Vwap, decimal?[] Delta) Features(IReadOnlyList<Candle> bars, IReadOnlyList<MinuteFootprint?> fps)
    {
        int n = bars.Count;
        var vw = new decimal?[n]; var dl = new decimal?[n];
        decimal pv = 0m, vv = 0m; bool ok = true;
        for (int i = 0; i < n; i++)
        {
            var fp = i < fps.Count ? fps[i] : null;
            if (fp is not null) dl[i] = fp.Delta;
            if (ok && fp is not null)
            {
                foreach (var (p, b, a, _) in fp.Levels) { pv += p * (a + b); vv += a + b; }
                if (vv > 0) vw[i] = pv / vv;
            }
            else ok = false;
        }
        return (vw, dl);
    }

    public static OipResult Detect(PlannedSessionWindow w, IReadOnlyList<Candle> bars, IReadOnlyList<MinuteFootprint?> fps, decimal tick)
    {
        var (vwap, delta) = Features(bars, fps);
        string day = w.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var at = new Dictionary<DateTimeOffset, int>(bars.Count);
        for (int k = 0; k < bars.Count; k++) at[bars[k].OpenTime] = k;
        OipResult Res(string why, decimal? hi = null, decimal? lo = null, DateTimeOffset? known = null, int? act = null, DateTimeOffset? actClose = null, bool? lg = null,
            int? p = null, int? c = null, OipSignal? price = null, string? priceWhy = null, OipSignal? dsig = null, string? deltaWhy = null) =>
            new(w.Key, day, hi, lo, known, act, actClose, lg, p, c, price, price is null ? priceWhy ?? why : null, dsig, dsig is null ? deltaWhy ?? priceWhy ?? why : null, vwap, delta);

        // 1. Eröffnungsrange: 15 lückenlose 1m-Kerzen ab Sessionstart
        decimal hi = decimal.MinValue, lo = decimal.MaxValue;
        for (int m = 0; m < RangeMinutes; m++)
        {
            if (!at.TryGetValue(w.StartUtc.AddMinutes(m), out var k)) return Res("Eröffnungsrange unvollständig");
            hi = Math.Max(hi, bars[k].High); lo = Math.Min(lo, bars[k].Low);
        }
        var known = w.StartUtc.AddMinutes(RangeMinutes);

        // 2. Aktivierung: erste vollständige 5m-Kerze mit Schluss jenseits Range und VWAP
        int act = -1; bool lg = false;
        for (var t5 = known; t5.AddMinutes(5) <= w.CloseOutUtc; t5 = t5.AddMinutes(5))
        {
            int last = -1;
            for (int m = 0; m < 5; m++)
            {
                if (!at.TryGetValue(t5.AddMinutes(m), out var k)) { last = -2; break; }
                last = k;
            }
            if (last == -2) return Res("Datenlücke vor Aktivierung", hi, lo, known);
            decimal cl = bars[last].Close;
            if (cl > hi || cl < lo)
            {
                if (vwap[last] is not { } v) return Res("VWAP nicht verfügbar (Footprint-Lücke)", hi, lo, known);
                if (cl > hi && cl > v) { act = last; lg = true; break; }
                if (cl < lo && cl < v) { act = last; lg = false; break; }
            }
            else if (vwap[last] is null) return Res("VWAP nicht verfügbar (Footprint-Lücke)", hi, lo, known);
        }
        if (act < 0) return Res("keine Aktivierung bis Close-Out", hi, lo, known);
        var actClose = bars[act].OpenTime.AddMinutes(1);
        decimal level = lg ? hi : lo;

        // 3. Pullback: erste Berührung innerhalb von 10 lückenlosen 1m-Kerzen
        int p = -1;
        for (int m = 0; m < PullbackBars; m++)
        {
            if (!at.TryGetValue(actClose.AddMinutes(m), out var k)) return Res("Datenlücke im Pullback-Fenster", hi, lo, known, act, actClose, lg);
            if (lg ? bars[k].Low <= level : bars[k].High >= level) { p = k; break; }
        }
        if (p < 0) return Res("kein Rücklauf in 10 Kerzen", hi, lo, known, act, actClose, lg);
        if (vwap[p] is not { } vp) return Res("VWAP nicht verfügbar (Footprint-Lücke)", hi, lo, known, act, actClose, lg, p);
        bool holds = lg ? bars[p].Close > level && bars[p].Close > vp : bars[p].Close < level && bars[p].Close < vp;
        if (!holds) return Res("erste Berührung hält nicht", hi, lo, known, act, actClose, lg, p);

        // 4. Bestätigung c = p + 1
        if (!at.TryGetValue(bars[p].OpenTime.AddMinutes(1), out var c)) return Res("Bestätigungskerze fehlt", hi, lo, known, act, actClose, lg, p);
        if (vwap[c] is not { } vc) return Res("VWAP nicht verfügbar (Footprint-Lücke)", hi, lo, known, act, actClose, lg, p, c);
        bool conf = lg ? bars[c].Close > bars[p].High && bars[c].Close > vc : bars[c].Close < bars[p].Low && bars[c].Close < vc;
        if (!conf) return Res("keine Bestätigung", hi, lo, known, act, actClose, lg, p, c);
        var decided = bars[c].OpenTime.AddMinutes(1);
        decimal stop = lg ? Math.Min(bars[p].Low, bars[c].Low) - tick : Math.Max(bars[p].High, bars[c].High) + tick;
        var sig = new OipSignal(lg, p, c, decided, bars[c].Close, stop);
        string? deltaWhy = null; OipSignal? dsig = null;
        if (delta[p] is not { } dp || delta[c] is not { } dc) deltaWhy = "Delta nicht verfügbar";
        else if (lg ? dp <= 0 && dc > 0 : dp >= 0 && dc < 0) dsig = sig;
        else deltaWhy = lg ? $"Delta-Bedingung nicht erfüllt (Pullback {dp:0}, Bestätigung {dc:0}; nötig ≤ 0 / > 0)"
            : $"Delta-Bedingung nicht erfüllt (Pullback {dp:0}, Bestätigung {dc:0}; nötig ≥ 0 / < 0)";
        return Res("", hi, lo, known, act, actClose, lg, p, c, sig, null, dsig, deltaWhy);
    }
}
