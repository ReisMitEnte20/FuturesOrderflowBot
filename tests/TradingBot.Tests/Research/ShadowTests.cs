using System.Text.Json;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>ALPHA3-SHADOW-01: Richtungsfilter vor der Tagessteuerung, MAE/MFE-Näherung, Konfiguration ohne Orderberechtigung.</summary>
public class ShadowTests
{
    private static Candle C(int min, decimal o, decimal h, decimal l, decimal c)
    {
        var t = new DateTimeOffset(2026, 12, 14, 14, 30, 0, TimeSpan.Zero).AddMinutes(min);
        return new Candle { Symbol = "MNQ", OpenTime = t, CloseTime = t.AddMinutes(1), Open = o, High = h, Low = l, Close = c, Volume = 1 };
    }

    [Theory]
    [InlineData("short", true, false)]
    [InlineData("short", false, true)]
    [InlineData("both", true, true)]
    [InlineData("both", false, true)]
    [InlineData("long", false, false)]
    public void DirectionFilter(string dir, bool isLong, bool allowed) => Assert.Equal(allowed, OrderflowV2Service.ShadowAllows(dir, isLong));

    [Fact]
    public void Excursion_ShortTrade_UsesBarsBetweenEntryAndExit_MaeCappedAtStop()
    {
        var bars = new List<Candle> { C(0, 100, 130, 90, 100), C(1, 100, 104, 95, 96), C(2, 96, 99, 88, 90), C(3, 90, 140, 80, 120) };
        var entry = bars[1].OpenTime; var exit = bars[2].OpenTime.AddSeconds(30);
        var (mae, mfe) = OrderflowV2Service.ShadowExcursion(bars, entry, exit, false, 100m, 103m);
        Assert.Equal(3m, mae);   // Hoch 104 gegen Short-Einstieg 100 = 4, aber höchstens Stopabstand 3
        Assert.Equal(12m, mfe);  // Tief 88 → 12 Punkte günstig; Kerze 0 (vor Einstieg) und 3 (nach Ausstieg) zählen nicht
    }

    [Fact]
    public void Config_HasNoOrderPermission_AndBothStrategies()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "propfirms", "alpha3-shadow.json"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!, "config", "propfirms", "alpha3-shadow.json")));
        Assert.False(doc.RootElement.GetProperty("orderPermission").GetBoolean());
        var keys = doc.RootElement.GetProperty("strategies").EnumerateArray().Select(x => x.GetProperty("key").GetString()).ToList();
        Assert.Equal(new[] { "P0", "P1" }, keys);
        Assert.True(DateTimeOffset.Parse(doc.RootElement.GetProperty("freezeUtc").GetString()!) < new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero));
    }
    [Fact]
    public void ConfigHash_IgnoresLineEndings_AndMatchesRegister()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "propfirms", "alpha3-shadow.json"))) dir = Path.GetDirectoryName(dir);
        var raw = File.ReadAllBytes(Path.Combine(dir!, "config", "propfirms", "alpha3-shadow.json"));
        var lf = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(raw).Replace("\r\n", "\n"));
        var crlf = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(lf).Replace("\n", "\r\n"));
        Assert.Equal(OrderflowV2Service.ShadowConfigSha(lf), OrderflowV2Service.ShadowConfigSha(crlf));
        // Register docs/alpha/ALPHA3_FORWARD_REGISTER.md: eingefrorener Hash der Shadow-Konfiguration
        Assert.Equal("bff530614c0252503a9da6da871e57aafcbda45a1969a4cb36f75e435c3b55ea", OrderflowV2Service.ShadowConfigSha(raw));
    }
}
