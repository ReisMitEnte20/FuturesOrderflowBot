using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

public class MoneyTests
{
    private static readonly MoneyPayout P1 = new(1, "2026-06-05", "2026-06-09", 1500m, 1350m, 51500m, 1400m, 10); // Fr → Di
    private static readonly List<(DateTime, decimal)> Pnl = new() { (new DateTime(2026, 6, 1), 3000m), (new DateTime(2026, 6, 10), 200m) };

    [Fact]
    public void Receipt_IsTwoBusinessDaysAfterRequest()
    {
        Assert.Equal(new DateTime(2026, 6, 9), OrderflowV2Service.AddBusinessDays(new DateTime(2026, 6, 5), 2));   // Freitag → Dienstag
        Assert.Equal(new DateTime(2026, 6, 4), OrderflowV2Service.AddBusinessDays(new DateTime(2026, 6, 2), 2));   // Dienstag → Donnerstag
    }

    [Fact]
    public void RequestedButNotReceived_IsNotCountedAsPayment()
    {
        var c = OrderflowV2Service.MoneyCutAt(new DateTime(2026, 6, 8), new DateTime(2026, 11, 18), "2026-05-20", null, null, null, new[] { P1 }, Pnl, false);
        Assert.True(c.Known);
        Assert.Equal(0m, c.Received);
        Assert.Equal(1500m, c.Requested);
        Assert.Equal(1350m, c.Pending);
        Assert.Equal(OrderflowV2Service.MFundedNoPay, c.State);
        var d = OrderflowV2Service.MoneyCutAt(new DateTime(2026, 6, 9), new DateTime(2026, 11, 18), "2026-05-20", null, null, null, new[] { P1 }, Pnl, false);
        Assert.Equal(1350m, d.Received);
        Assert.Equal(OrderflowV2Service.MPaid, d.State);
    }

    [Fact]
    public void MissingFutureData_IsUnknown_NotZero_ButEarlyLossIsKnown()
    {
        var open = OrderflowV2Service.MoneyCutAt(new DateTime(2026, 12, 1), new DateTime(2026, 11, 18), null, null, null, null, Array.Empty<MoneyPayout>(), Pnl, false);
        Assert.False(open.Known);
        Assert.Equal(OrderflowV2Service.MNoData, open.State);
        var lost = OrderflowV2Service.MoneyCutAt(new DateTime(2026, 12, 1), new DateTime(2026, 11, 18), "2026-05-20", null, "2026-06-20", null, new[] { P1 }, Pnl, false);
        Assert.True(lost.Known);
        Assert.Equal(OrderflowV2Service.MLost, lost.State);
        Assert.Equal(1350m, lost.Received); // bereits beantragte Auszahlung bleibt erhalten
    }

    [Fact]
    public void FullyObservedWithoutPayout_CountsAsZero()
    {
        var c = OrderflowV2Service.MoneyCutAt(new DateTime(2026, 7, 1), new DateTime(2026, 11, 18), null, null, null, null, Array.Empty<MoneyPayout>(), Pnl, false);
        Assert.True(c.Known);
        Assert.Equal(OrderflowV2Service.MEval, c.State);
        Assert.Equal(0m, c.Received);
    }

    [Fact]
    public void Quantile_IsLinear_AndZeroMedianPossibleWithPositiveMean()
    {
        var v = new List<decimal> { 0, 0, 0, 0, 1800 };
        Assert.Equal(0m, OrderflowV2Service.Quantile(v, 0.5m));
        Assert.Equal(0m, OrderflowV2Service.Quantile(v, 0.75m));
        Assert.Equal(360m, v.Average());
        Assert.Equal(15m, OrderflowV2Service.Quantile(new List<decimal> { 10, 20 }, 0.5m));
    }

    [Fact]
    public void ForwardLedger_StoresEachSessionOnce()
    {
        var e = new OrderflowV2Service.ForwardLedgerEntry("NewYork", "2026-12-14", "fp1", "t", "auswertbar", "ok", 1);
        var (l1, r1) = OrderflowV2Service.ForwardRegister(new(), e);
        var (l2, r2) = OrderflowV2Service.ForwardRegister(l1, e with { RegisteredUtc = "t2" });
        var (l3, r3) = OrderflowV2Service.ForwardRegister(l2, e with { Fingerprint = "fp2", Trades = 2 });
        Assert.Equal("neu", r1); Assert.Equal("unverändert", r2); Assert.StartsWith("abgelehnt", r3);
        Assert.Single(l3);
        Assert.Equal(1, l3[0].Trades);
    }
}
