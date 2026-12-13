using TradingBot.Alpha;
using TradingBot.Backtesting.PropFirm;
using Xunit;

namespace TradingBot.Tests.Alpha;

/// <summary>ALPHA2-PAIR-01: Tages- vs. Session- vs. Richtungssperre, gleichzeitige Signale, Stichtage/fehlende Tage. Synthetische Trades, keine Marktdaten.</summary>
public class Alpha2PairTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);

    private static LtTrade Tr(int id, string kind, string session, int entryMin, int exitMin, bool isLong, string day = "2026-11-13") =>
        new(id, day, session, T0.AddMinutes(entryMin), T0.AddMinutes(exitMin), isLong, 100m, 99m, 102m, 99m, "StopLoss", -10m, 1m, 1m, 1m, 1m, 1m, false, kind);

    private static LtControlRules Rules(string scope, bool supplementRule = true) =>
        new(int.MaxValue, null, new Dictionary<string, decimal?>(), false, 0m, SupplementOnlyBeforeV1: supplementRule, SupplementScope: scope);

    /// <summary>Fall 13.11.: V1 London Long (09:32–09:56), danach OIP-P NY Short (14:56).</summary>
    private static (LtTrade V1, LtTrade Oip) Nov13() => (Tr(175, "V1", "London", 9 * 60 + 32, 9 * 60 + 56, true), Tr(176, "OIP-P", "NewYork", 14 * 60 + 56, 15 * 60 + 13, false));

    [Theory]
    [InlineData("day", true, "SUPPLEMENT_AFTER_V1")]        // P0: Tagesregel sperrt
    [InlineData("session", true, null)]                      // P4: andere Session → frei
    [InlineData("side", true, null)]                         // P5: andere Richtung → frei
    [InlineData("day", false, null)]                         // P3: Tagesregel aus
    public void Nov13_LockScope_DecidesSupplement(string scope, bool rule, string? expected)
    {
        var (v1, oip) = Nov13();
        var ctl = new LtDayControl(Rules(scope, rule));
        ctl.NewDay("2026-11-13");
        Assert.Null(ctl.Block(v1, 0m, 1));
        ctl.Taken(v1);
        var b = ctl.Block(oip, 0m, 1);
        Assert.Equal(expected, b?.Code);
        if (expected is not null) Assert.Equal(175, ctl.LastBlockingId);
    }

    [Fact]
    public void SessionAndSideScopes_StillBlockSameSessionOrSameDirection()
    {
        var v1 = Tr(151, "V1", "London", 7 * 60 + 17, 7 * 60 + 27, true);
        var oip = Tr(152, "OIP-P", "London", 7 * 60 + 27, 7 * 60 + 34, true);   // gleiche Session, gleiche Richtung (21.10.)
        foreach (var (scope, code) in new[] { ("session", "SUPPLEMENT_AFTER_V1_SESSION"), ("side", "SUPPLEMENT_AFTER_V1_SIDE"), ("day", "SUPPLEMENT_AFTER_V1") })
        {
            var ctl = new LtDayControl(Rules(scope));
            ctl.NewDay("2026-10-21"); ctl.Taken(v1);
            Assert.Equal(code, ctl.Block(oip, 0m, 1)?.Code);
            Assert.Equal(151, ctl.LastBlockingId);
        }
    }

    [Fact]
    public void DayRule_IsSeparateFromOpenPosition_AndExitAtNewEntryIsAllowed()
    {
        var ctl = new LtDayControl(Rules("day", supplementRule: false));
        ctl.NewDay("2026-10-21");
        var a = Tr(1, "V1", "London", 60, 90, true);
        ctl.Taken(a);
        var during = Tr(2, "OIP-P", "London", 80, 100, true);
        Assert.Equal("POSITION_OPEN", ctl.Block(during, 0m, 1)?.Code);           // offene Position sperrt auch ohne Tagesregel
        Assert.Equal(1, ctl.LastBlockingId);
        Assert.Null(ctl.Block(Tr(3, "OIP-P", "London", 90, 120, true), 0m, 1)); // Ausstieg 90 = Einstieg 90 → erlaubt (wie Referenz)
    }

    [Fact]
    public void DayRule_ResetsOnNewDay_ButNotOnNewSession()
    {
        var ctl = new LtDayControl(Rules("day"));
        ctl.NewDay("2026-11-13"); ctl.Taken(Tr(1, "V1", "London", 60, 70, true));
        Assert.Equal("SUPPLEMENT_AFTER_V1", ctl.Block(Tr(2, "OIP-P", "NewYork", 900, 910, false), 0m, 1)?.Code);
        ctl.NewDay("2026-11-16");
        Assert.Null(ctl.Block(Tr(3, "OIP-P", "NewYork", 900 + 3 * 1440, 910 + 3 * 1440, false, "2026-11-16"), 0m, 1));
    }

    [Fact]
    public void SimultaneousSignals_V1First_ThenStableId()
    {
        var l = LtDayControl.Order(new[] { Tr(9, "OIP-P", "London", 60, 70, true), Tr(7, "V1", "London", 60, 70, true), Tr(5, "OIP-P", "London", 60, 70, true), Tr(8, "V1", "London", 60, 70, false) });
        Assert.Equal(new[] { 7, 8, 5, 9 }, l.Select(t => t.Id));
        // Kontinuierlich: der V1 gewinnt, die gleichzeitigen übrigen sind „busy“ (nie nachgeholt)
        var (taken, skips) = LtDayControl.Continuous(new[] { "2026-11-13" }, new Dictionary<string, List<LtTrade>> { ["2026-11-13"] = l }, Rules("day"));
        Assert.Equal(new[] { 7 }, taken.Select(t => t.Id));
        Assert.All(skips, s => Assert.Equal("POSITION_OPEN", s.Code));
    }

    [Fact]
    public void StatusAt_CutDates_MissingIsNotZero()
    {
        var start = new DateTime(2026, 9, 1); var obs = new DateTime(2026, 10, 15);
        Assert.Equal(AlphaLucid.SPassed, AlphaLucid.StatusAt(start, 60, obs, "2026-10-10", null, false));   // bestanden vor Datenende zählt
        Assert.Equal(AlphaLucid.SNoData, AlphaLucid.StatusAt(start, 60, obs, null, null, false));          // offen + Stichtag hinter Datenende → fehlend, nicht offen
        Assert.Equal(AlphaLucid.SNoData, AlphaLucid.StatusAt(start, 60, obs, null, null, true));           // auch risikoblockiert → fehlend
        Assert.Equal(AlphaLucid.SOpen, AlphaLucid.StatusAt(start, 30, obs, "2026-10-10", null, false));    // Bestehen nach dem Stichtag zählt nicht
        Assert.Equal(AlphaLucid.SLost, AlphaLucid.StatusAt(start, 45, obs, null, "2026-10-01", false));
        Assert.Equal(AlphaLucid.SBlocked, AlphaLucid.StatusAt(start, 30, obs, null, null, true));
    }

    [Fact]
    public void ObsLimit_EndsBeforeFirstGap_AndStartsSkipWindowsWithGaps()
    {
        var gap = new DateTime(2026, 7, 3);
        var (lim, why) = AlphaLucid.ObsLimit(new DateTime(2026, 6, 1), new DateTime(2026, 11, 24), new[] { gap });
        Assert.Equal(new DateTime(2026, 7, 2), lim);
        Assert.Contains("Datenlücke", why);
        var days = new[] { "2026-06-29", "2026-06-30", "2026-07-01", "2026-07-02", "2026-07-06", "2026-07-07" };
        var starts = AlphaLucid.Starts(days, 3, new[] { "2026-07-03" });
        Assert.DoesNotContain(2, starts);   // 01.–03.07. enthält die Lücke
        Assert.Contains(0, starts);
    }

    [Fact]
    public void Spec_NewResearchSwitches_AreOmittedWhenNull_SoReferenceHashesStay()
    {
        var json = new AlphaSpec { Strategy = "br0" }.ToJson();
        Assert.DoesNotContain("SupplementScope", json);
        Assert.DoesNotContain("ExcludeDays", json);
        var a = new AlphaSpec { Strategy = "br0" };
        Assert.NotEqual(AlphaHash.Of(a, "d"), AlphaHash.Of(a with { SupplementScope = "session" }, "d"));
        Assert.NotEqual(AlphaHash.Of(a, "d"), AlphaHash.Of(a with { ExcludeDays = new() { "2026-11-13" } }, "d"));
    }
}
