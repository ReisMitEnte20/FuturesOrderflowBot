using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

public class Eval60Tests
{
    private static readonly DateTime Last = new(2026, 11, 24);
    private static readonly DateTime[] Gaps = { new(2026, 2, 20), new(2026, 3, 19), new(2026, 11, 19) };

    [Fact]
    public void ObsLimit_IsDayBeforeNextGap_OrDataEnd()
    {
        var (l1, w1) = OrderflowV2Service.E60ObsLimit(new DateTime(2026, 1, 2), Last, Gaps);
        Assert.Equal(new DateTime(2026, 2, 19), l1);
        Assert.Contains("20.02.2026", w1);
        var (l2, _) = OrderflowV2Service.E60ObsLimit(new DateTime(2026, 6, 2), Last, Gaps);
        Assert.Equal(new DateTime(2026, 11, 18), l2);
        var (l3, w3) = OrderflowV2Service.E60ObsLimit(new DateTime(2026, 11, 20), Last, Gaps);
        Assert.Equal(Last, l3);
        Assert.Contains("Datenende", w3);
    }

    [Fact]
    public void StatusAt_PassedBeforeLostBeforeNoData_AndNoLookAhead()
    {
        var st = new DateTime(2026, 6, 2);
        // Pass an Kalendertag 60 ist an Tag 30 und 45 noch nicht bekannt.
        Assert.Equal(OrderflowV2Service.SOpen, OrderflowV2Service.E60StatusAt(st, 30, new DateTime(2026, 11, 18), "2026-07-31", null, false));
        Assert.Equal(OrderflowV2Service.SOpen, OrderflowV2Service.E60StatusAt(st, 45, new DateTime(2026, 11, 18), "2026-07-31", null, false));
        Assert.Equal(OrderflowV2Service.SPassed, OrderflowV2Service.E60StatusAt(st, 60, new DateTime(2026, 11, 18), "2026-07-31", null, false));
        Assert.Equal(OrderflowV2Service.SLost, OrderflowV2Service.E60StatusAt(st, 30, new DateTime(2026, 11, 18), null, "2026-06-20", false));
        Assert.Equal(OrderflowV2Service.SBlocked, OrderflowV2Service.E60StatusAt(st, 30, new DateTime(2026, 11, 18), null, null, true));
    }

    [Fact]
    public void StatusAt_ObservationEndBeforeStichtag_IsNoData_NotOpenOrLost()
    {
        var st = new DateTime(2026, 1, 2);
        var lim = new DateTime(2026, 2, 19);
        Assert.Equal(OrderflowV2Service.SOpen, OrderflowV2Service.E60StatusAt(st, 30, lim, null, null, false));
        Assert.Equal(OrderflowV2Service.SNoData, OrderflowV2Service.E60StatusAt(st, 60, lim, null, null, false));
        Assert.Equal(OrderflowV2Service.SNoData, OrderflowV2Service.E60StatusAt(st, 60, lim, null, null, true));
        // Ein Pass innerhalb der Beobachtung bleibt bestanden, auch wenn danach Daten fehlen.
        Assert.Equal(OrderflowV2Service.SPassed, OrderflowV2Service.E60StatusAt(st, 60, lim, "2026-02-10", null, false));
    }
}
