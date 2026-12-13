using TradingBot.Application.Strategies.Research;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

public sealed class AuctionIdeasTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 14, 30, 0, TimeSpan.Zero);
    private const decimal Tick = 0.25m;

    private static Candle C(int i, decimal o, decimal h, decimal l, decimal c) =>
        new() { Symbol = "MNQ", OpenTime = T0.AddMinutes(i), CloseTime = T0.AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 10 };

    private static AmtSession Sess(List<Candle> bars, List<decimal?> delta, bool ny = true, decimal? lv = null, decimal? lr = null) =>
        new(bars, delta, bars.Select(b => (IReadOnlyList<(decimal, decimal, decimal)>?)new List<(decimal, decimal, decimal)> { (b.Close, 5m, 5m) }).ToList(),
            T0.AddMinutes(150), ny, lv, lr);

    [Fact]
    public void Vwap_sigma_and_developing_poc_use_only_bars_so_far_and_stop_at_missing_footprint()
    {
        var lv = new List<IReadOnlyList<(decimal, decimal, decimal)>?>
        {
            new List<(decimal, decimal, decimal)> { (100m, 1m, 1m) },
            new List<(decimal, decimal, decimal)> { (102m, 0m, 2m) },
            null,
            new List<(decimal, decimal, decimal)> { (90m, 5m, 5m) },
        };
        var vb = AuctionIdeas.VwapBands(lv);
        Assert.Equal(100m, vb[0].Vwap); Assert.Equal(0m, vb[0].Sigma);
        Assert.Equal(101m, vb[1].Vwap); Assert.Equal(1m, vb[1].Sigma);
        Assert.Null(vb[2].Vwap); Assert.Null(vb[3].Vwap);                         // nach Lücke nichts ergänzt
        var poc = AuctionIdeas.DevelopingPoc(lv, 1m);
        Assert.Equal(100m, poc[0]);
        Assert.Equal(100m, poc[1]);                                                // Gleichstand 2:2 → tiefere Stufe
        Assert.Null(poc[2]);
    }

    [Fact]
    public void M1_needs_inventory_for_a_and_b_but_control_fires_without()
    {
        var bars = new List<Candle>();
        for (int i = 0; i < 5; i++) bars.Add(C(i, 110, 111, 109, 110));
        bars.Add(C(5, 110, 110.5m, 109.25m, 109.5m));
        bars.Add(C(6, 109.5m, 109.75m, 107.5m, 108));                           // schließt unter dem Eröffnungstief 109
        for (int i = 7; i < 40; i++) bars.Add(C(i, 108, 108.5m, 107.5m, 108));
        var delta = bars.Select(_ => (decimal?)-5m).ToList();
        var o = new AmtOptions();
        var longInv = Sess(bars, delta, true, 100m, 10m);                         // I = (110 − 100) / 10 = 1,0
        var a = Assert.Single(AuctionIdeas.Detect("M1a", longInv, Tick, o));
        Assert.False(a.Long);
        Assert.Equal(6, a.Bar);
        Assert.Equal(111m + Tick, a.Stop);
        Assert.Single(AuctionIdeas.Detect("M1b", longInv, Tick, o));
        var flat = Sess(bars, delta, true, 108m, 10m);                            // I = 0,2 → kein Inventar
        Assert.Empty(AuctionIdeas.Detect("M1a", flat, Tick, o));
        Assert.Single(AuctionIdeas.Detect("M1c", flat, Tick, o));
        var buying = Sess(bars, bars.Select(_ => (decimal?)5m).ToList(), true, 100m, 10m);
        Assert.Empty(AuctionIdeas.Detect("M1a", buying, Tick, o));               // Delta widerspricht
        Assert.Empty(AuctionIdeas.Detect("M1a", Sess(bars, delta, false, 100m, 10m), Tick, o));   // nur New York
    }

    [Fact]
    public void M2_short_after_failed_excursion_above_the_vwap_band()
    {
        var bars = new List<Candle>();
        for (int i = 0; i < 20; i++) { decimal p = i % 2 == 0 ? 99 : 101; bars.Add(C(i, p, p + 0.25m, p - 0.25m, p)); }
        bars.Add(C(20, 101, 105.5m, 101, 105));                                   // Ausflug über das Band
        bars.Add(C(21, 105, 105.25m, 100.5m, 101));                               // zurück ins Band
        for (int i = 22; i < 40; i++) bars.Add(C(i, 100, 100.25m, 99.75m, 100));
        var delta = bars.Select((_, i) => (decimal?)(i == 21 ? -8m : 1m)).ToList();
        var s = Sess(bars, delta);
        var a = AuctionIdeas.Detect("M2a", s, Tick, new AmtOptions()).First(x => x.Bar == 21);
        Assert.False(a.Long);
        Assert.Equal(105.5m + Tick, a.Stop);
        var pos = Sess(bars, bars.Select(_ => (decimal?)1m).ToList());
        Assert.DoesNotContain(AuctionIdeas.Detect("M2a", pos, Tick, new AmtOptions()), x => x.Bar == 21);   // ohne Verkaufsdelta kein a
        Assert.Contains(AuctionIdeas.Detect("M2b", pos, Tick, new AmtOptions()), x => x.Bar == 21);
    }

    [Fact]
    public void Signals_are_identical_when_future_bars_are_removed()
    {
        var rnd = new Random(7);
        var bars = new List<Candle>(); decimal p = 21000;
        for (int i = 0; i < 150; i++) { var c = p + (decimal)(rnd.Next(-8, 9)) * Tick; bars.Add(C(i, p, Math.Max(p, c) + Tick, Math.Min(p, c) - Tick, c)); p = c; }
        var delta = bars.Select(_ => (decimal?)rnd.Next(-20, 21)).ToList();
        var s = Sess(bars, delta, true, 20990m, 30m);
        foreach (var cfg in AuctionIdeas.Configs)
            foreach (var g in AuctionIdeas.Detect(cfg, s, Tick, new AmtOptions()))
            {
                int n = g.Bar + 1;
                var cut = s with { Bars = s.Bars.Take(n).ToList(), Delta = s.Delta.Take(n).ToList(), Levels = s.Levels.Take(n).ToList() };
                Assert.Contains(AuctionIdeas.Detect(cfg, cut, Tick, new AmtOptions()), x => x.Bar == g.Bar && x.Long == g.Long && x.Stop == g.Stop);
            }
    }
}
