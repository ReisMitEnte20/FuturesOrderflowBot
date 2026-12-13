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

/// <summary>CLAUDE-CASH-01: modellierte Eingänge, Stichtage, fehlende Zeit, Zahlung nach Datenende, nach Verlust.</summary>
public class AlphaCashTests
{
    private static AlphaCash.Chain C(string start, string obs, string? fundedStart, IEnumerable<AlphaCash.Pay> pays, string? fundedLost = null, string? live = null) =>
        new(start, true, obs, fundedStart is null ? null : "2026-07-31", 1, fundedStart, new(), pays.ToList(), null, fundedLost, live, "", "h", false, false, false, false, false, new());

    private static AlphaCash.Pay P(int no, string req, decimal trader) =>
        new(no, req, AlphaCash.AddBusinessDays(DateTime.Parse(req, System.Globalization.CultureInfo.InvariantCulture), 2).ToString("yyyy-MM-dd"), trader / 0.9m, trader, 10);

    [Fact]
    public void Receipt_IsTwoBusinessDays_OverWeekend()
    {
        Assert.Equal(new DateTime(2026, 8, 21), AlphaCash.AddBusinessDays(new DateTime(2026, 8, 19), 2));   // Mi → Fr
        Assert.Equal(new DateTime(2026, 10, 20), AlphaCash.AddBusinessDays(new DateTime(2026, 10, 16), 2)); // Fr → Di
    }

    [Fact]
    public void PayoutRequestedOnLastDataDay_ReceiptAfterDataEnd_IsNeverCountedAsKnownMoney()
    {
        // Datenende 24.11. (Di): Antrag 24.11. → Eingang 26.11., liegt hinter jeder bekannten Grenze
        var c = C("2026-08-03", "2026-11-24", "2026-08-03", new[] { P(1, "2026-11-24", 500m) });
        Assert.Equal("2026-11-26", c.Payouts[0].Receipt);
        Assert.Null(AlphaCash.CumReceived(c, new DateTime(2026, 8, 3), 120));   // Stichtag 30.11. > Grenze → fehlend, nicht 0 und nicht 500
        Assert.Equal(0m, AlphaCash.CumReceived(c, new DateTime(2026, 8, 3), 90)); // Stichtag 31.10. bekannt, noch nichts angekommen
        Assert.DoesNotContain(AlphaCash.FullMonths(c, true), m => m.Month == "2026-11"); // November nicht voll beobachtet
    }

    [Fact]
    public void Bins_CountReceiptsByReceiptDate_AndMissingBinsAreNull()
    {
        // Funded ab 01.07.: Antrag Mi 29.07. → Eingang Fr 31.07. (= Tag 31 → Abschnitt 2); Antrag Do 27.08. → Eingang Mo 31.08. (Tag 62 → Abschnitt 3)
        var c = C("2026-06-01", "2026-09-15", "2026-07-01", new[] { P(1, "2026-07-29", 500m), P(2, "2026-08-27", 800m) });
        var f = new DateTime(2026, 7, 1);
        Assert.Equal(0m, AlphaCash.BinReceived(c, f, 1));     // Nullmonat zählt als 0
        Assert.Equal(500m, AlphaCash.BinReceived(c, f, 2));
        Assert.Null(AlphaCash.BinReceived(c, f, 3));          // endet 28.09. > Grenze 15.09. → fehlend, obwohl 800 schon angekommen sind
        Assert.Equal(new[] { "2026-07", "2026-08" }, AlphaCash.FullMonths(c, true).Select(m => m.Month));
        Assert.Equal(1300m, AlphaCash.FullMonths(c, true).Sum(m => m.Received));
    }

    [Fact]
    public void AfterLoss_OnlyPayoutsRequestedBeforeLossCount_AndLaterTimeIsKnownZero()
    {
        var c = C("2026-06-01", "2026-09-15", "2026-07-01", new[] { P(1, "2026-08-19", 500m), P(2, "2026-08-27", 800m) }, fundedLost: "2026-08-20");
        var f = new DateTime(2026, 7, 1);
        Assert.Equal(500m, AlphaCash.CumReceived(c, f, 120));  // Verlust vor dem Stichtag → bekannt (nicht fehlend), nur der vorher beantragte Betrag
        Assert.Equal(0m, AlphaCash.BinReceived(c, f, 3));      // nach Verlust: bekannte Null, auch hinter der Grenze
    }
}
