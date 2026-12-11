using TradingBot.Application.Sessions;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Vorwärtstest B/R0: Register einmalig, fehlende Session ist kein Nulltag, laufende Session ist offen, Lückenprüfung, Footprint ohne Erfindung, Entscheidungsmodus.</summary>
public class ForwardTests
{
    private static PlannedSessionWindow Win(string key, int day, int h0, int m0, int h1, int m1)
    {
        var d = new DateOnly(2026, 12, day);
        var s = new DateTimeOffset(2026, 12, day, h0, m0, 0, TimeSpan.Zero); var e = new DateTimeOffset(2026, 12, day, h1, m1, 0, TimeSpan.Zero);
        return new PlannedSessionWindow(key, key == "NewYork" ? "New York" : key, d, s, e, e.AddMinutes(-5));
    }
    private static PlannedSessionWindow Ld(int day) => Win("London", day, 8, 0, 11, 0);
    private static PlannedSessionWindow Ny(int day) => Win("NewYork", day, 14, 30, 17, 0);
    private static MarketTick T(DateTimeOffset t, decimal p, decimal v, AggressorSide a) => new() { Symbol = "MNQ", Timestamp = t, Price = p, Volume = v, Aggressor = a };

    [Fact]
    public void Register_ReimportDoesNotChangeLedger_FirstCloseWins()
    {
        var e = new FwdLedgerEntry("NewYork", "2026-12-14", OrderflowV2Service.FwdComplete, "lückenlos", "c1", "source-1.ndjson", "fp1", "t1", 150, 150, 1000);
        var (l1, r1) = OrderflowV2Service.FwdRegister(new(), e);
        var (l2, r2) = OrderflowV2Service.FwdRegister(l1, e with { RegisteredUtc = "t2", CaptureId = "c2" });
        var (l3, r3) = OrderflowV2Service.FwdRegister(l2, e with { Fingerprint = "fp2", Trades = 2000 });
        Assert.Equal("neu", r1); Assert.Equal("unverändert", r2); Assert.StartsWith("abgelehnt", r3);
        Assert.Single(l3);
        Assert.Equal(1000, l3[0].Trades); Assert.Equal("t1", l3[0].RegisteredUtc);
    }

    [Fact]
    public void MissingSession_IsNotAZeroDay_AccountIncompleteFromThere()
    {
        var wins = new[] { Ld(11), Ny(11), Ld(14), Ny(14), Ld(15), Ny(15), Ld(16), Ny(16) };
        var missing = new HashSet<PlannedSessionWindow> { Ld(11), Ld(15) };          // 11.12.: nur NY vollständig → Vorlauf, kein Kontostart
        var now = new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);
        var (start, days, from, why) = OrderflowV2Service.FwdAccountDays(wins, w => !missing.Contains(w), _ => false, _ => (true, null), _ => "nicht aufgenommen", now);
        Assert.Equal("2026-12-14", start);
        Assert.Equal(new[] { "2026-12-14" }, days);        // 15. und 16. zählen nicht – weder als Nulltag noch als Handelstag
        Assert.Equal("2026-12-15", from);
        Assert.Contains("London 15.12.", why);
    }

    [Fact]
    public void AccountStart_NeedsBothSessionsAndPriorNyProfile_EarlierSessionsArePrerun()
    {
        var wins = new[] { Ny(11), Ld(14), Ny(14), Ld(15), Ny(15) };
        var now = new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);
        // NY 11.12. fehlt → Montag hat kein NY-Vortagsprofil → Start erst Dienstag (Vortag Montag NY vollständig)
        (bool, string?) Prior(DateOnly d) => d == new DateOnly(2026, 12, 14) ? (false, "NY-Vortagsprofil 11.12.2026 fehlt") : (true, null);
        var (start, days, from, _) = OrderflowV2Service.FwdAccountDays(wins, w => w != Ny(11), _ => false, Prior, _ => "x", now);
        Assert.Equal("2026-12-15", start);
        Assert.Equal(new[] { "2026-12-15" }, days);
        Assert.Null(from);
    }

    [Fact]
    public void RunningSession_IsOpen_NotMissing_AndMarketClosedDayIsSkipped()
    {
        var wins = new[] { Ld(14), Ny(14), Ld(15), Ny(15) };
        var during = new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);     // London 15.12. läuft
        var (s1, d1, f1, _) = OrderflowV2Service.FwdAccountDays(wins, w => w.Day.Day == 14, _ => false, _ => (true, null), _ => "x", during);
        Assert.Equal("2026-12-14", s1); Assert.Equal(new[] { "2026-12-14" }, d1); Assert.Null(f1);
        var after = new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);
        var (_, d2, f2, _) = OrderflowV2Service.FwdAccountDays(wins, w => w.Day.Day == 14, d => d.Day == 15, _ => (true, null), _ => "x", after);
        Assert.Equal(new[] { "2026-12-14" }, d2); Assert.Null(f2);                   // geschlossene Börse: kein Nulltag und keine Lücke
    }

    [Fact]
    public void Coverage_RequiresFullWindow_NoGapOver60s()
    {
        var w = Ny(14);
        var full = Enumerable.Range(0, 152).Select(i => T(w.StartUtc.AddSeconds(5 + i * 59.5), 100, 1, AggressorSide.Buy)).ToList();
        Assert.True(OrderflowV2Service.FwdCoverage(full, w).Ok);
        Assert.False(OrderflowV2Service.FwdCoverage(full.Skip(3).ToList(), w).Ok);                         // beginnt zu spät
        Assert.False(OrderflowV2Service.FwdCoverage(full.Take(140).ToList(), w).Ok);                        // Feed bricht ab
        Assert.Contains("Lücke", OrderflowV2Service.FwdCoverage(full.Where((_, i) => i != 50 && i != 51).ToList(), w).Why);
        Assert.False(OrderflowV2Service.FwdCoverage(new List<MarketTick>(), w).Ok);
    }

    [Fact]
    public void Bars_FootprintFromAggressor_MinutesWithoutTradesAreNotInvented()
    {
        var t0 = new DateTimeOffset(2026, 12, 14, 14, 30, 0, TimeSpan.Zero);
        var ticks = new List<MarketTick> { T(t0.AddSeconds(1), 100, 2, AggressorSide.Buy), T(t0.AddSeconds(2), 100, 3, AggressorSide.Sell), T(t0.AddSeconds(30), 100.25m, 1, AggressorSide.Buy),
            T(t0.AddMinutes(2).AddSeconds(1), 99.75m, 4, AggressorSide.Sell) };
        var (bars, fp) = OrderflowV2Service.FwdBars(ticks, "MNQ");
        Assert.Equal(2, bars.Count);                                                   // Minute 14:31 ohne Trade fehlt
        Assert.Equal((100m, 100.25m, 100m, 100.25m, 6m), (bars[0].Open, bars[0].High, bars[0].Low, bars[0].Close, bars[0].Volume));
        Assert.Equal(3m, fp[0].Ask); Assert.Equal(3m, fp[0].Bid);
        Assert.Equal((100m, 3m, 2m, 2), fp[0].Lv[0]);                                  // Preis, Bid (Verkäufer), Ask (Käufer), Trades
        Assert.Equal(OrderflowV2Service.FwdFingerprint(ticks), OrderflowV2Service.FwdFingerprint(ticks.ToList()));
        Assert.NotEqual(OrderflowV2Service.FwdFingerprint(ticks), OrderflowV2Service.FwdFingerprint(ticks.Take(3).ToList()));
    }

    [Fact]
    public void DecisionMode_FromFacts_NotFromClaim()
    {
        var w = Ny(14); var m = w.StartUtc.AddMinutes(30);
        Assert.Equal(OrderflowV2Service.MLive, OrderflowV2Service.DecisionMode(w, m.AddSeconds(20), m, false, null, false));
        Assert.Equal(OrderflowV2Service.MBlind, OrderflowV2Service.DecisionMode(w, m.AddDays(1), m, false, m, false));
        Assert.Equal(OrderflowV2Service.MKnown, OrderflowV2Service.DecisionMode(w, m.AddDays(1), m, true, m, false));
        Assert.Equal(OrderflowV2Service.MKnown, OrderflowV2Service.DecisionMode(w, m.AddDays(1), m, false, m.AddMinutes(10), false));
        Assert.NotEqual(OrderflowV2Service.MLive, OrderflowV2Service.DecisionMode(w, m.AddSeconds(20), m, false, null, true));   // Übung ist nie „während der Session“
    }

    [Fact]
    public void Compare_NoMarks_IsNotRated_FreeMarkIsOnlyMe()
    {
        var rule = new FwdMatchRule(15, 40, "");
        var sig = new FwdSignal(1, "V1", "NewYork", "2026-12-14", true, "2026-12-14T15:00:00Z", 21000m, 20990m, null, null, null, null, null, true, 3, null, null);
        FwdDecision D(string verdict, decimal? trig, string t = "2026-12-14T15:05:00Z") =>
            new("m" + verdict + trig, "NewYork", "2026-12-14", t, "2026-12-15T10:00:00Z", "x", OrderflowV2Service.MBlind, "–", verdict, trig, null, null, null, false);
        Assert.Equal("nicht bewertet", OrderflowV2Service.ForwardCompare(new[] { sig }, Array.Empty<FwdDecision>(), rule, 0.25m));
        Assert.Equal("Bot und ich 1", OrderflowV2Service.ForwardCompare(new[] { sig }, new[] { D("Long", 21005m) }, rule, 0.25m));
        Assert.Equal("nur Bot 1 · nur ich 1", OrderflowV2Service.ForwardCompare(new[] { sig }, new[] { D("Long", 21011m) }, rule, 0.25m));   // 44 Ticks > 40
        Assert.Equal("nur ich 1", OrderflowV2Service.ForwardCompare(Array.Empty<FwdSignal>(), new[] { D("Short", 21000m) }, rule, 0.25m));
        Assert.Equal("nur Bot 1", OrderflowV2Service.ForwardCompare(new[] { sig }, new[] { D("Auslassen", null) }, rule, 0.25m));
    }
}
