using FluentAssertions;
using TradingBot.Application.Sessions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.PropFirm;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>LucidFlex 21 Tage (docs/LUCID_21D_FREEZE.md): OIP-Detektor (Range, Aktivierung, Pullback, Bestätigung, Delta, fehlendes Delta, Sommerzeit),
/// gemeinsame Tagessteuerung (V1 zuerst, Ergänzung nur ohne V1, max. 2, D9, abgeschnittener Lauf), Startfenster (Tag 21/22, Lücken). Synthetische Werte.</summary>
public class Lucid21Tests
{
    private static readonly TradingSessionSchedule Plan = new(new[]
    {
        new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    private static PlannedSessionWindow W(int y, int m, int d, string key = "London") => Plan.WindowsFor(new DateOnly(y, m, d)).Single(x => x.Key == key);

    private static Candle C(DateTimeOffset t, decimal o, decimal h, decimal l, decimal c) =>
        new() { Symbol = "MNQ", OpenTime = t, CloseTime = t.AddMinutes(1), Open = o, High = h, Low = l, Close = c, Volume = 10 };

    /// <summary>Footprint mit Volumen am Schlusskurs: Ask/Bid ergeben das gewünschte Delta.</summary>
    private static MinuteFootprint F(decimal price, decimal delta) =>
        new(10m + Math.Max(0m, delta), 10m + Math.Max(0m, -delta), new[] { (price, 10m + Math.Max(0m, -delta), 10m + Math.Max(0m, delta), 1) });

    /// <summary>Lehrbuch-Long: Range 99–100 (15 min), 5m schließt 101, Pullback berührt 100 und schließt 100,5 (Δ −5), Bestätigung schließt 101,5 (Δ +5).</summary>
    private static (List<Candle> Bars, List<MinuteFootprint?> Fps) Long(PlannedSessionWindow w, decimal pullDelta = -5m, decimal confDelta = 5m, int? noFootprintAt = null,
        bool impulseTouchesLevel = false)
    {
        var bars = new List<Candle>(); var fps = new List<MinuteFootprint?>();
        var t = w.StartUtc;
        for (int i = 0; i < 15; i++) { bars.Add(C(t, 99.5m, 100m, 99m, 99.5m)); fps.Add(F(99.5m, 0m)); t = t.AddMinutes(1); }
        // 5m-Impuls 15–19: letzter Schluss 101 > Range-Hoch und > VWAP
        for (int i = 0; i < 5; i++)
        {
            decimal lo = impulseTouchesLevel && i == 4 ? 99.75m : 100.25m;
            bars.Add(C(t, 100.25m, 101m, lo, i == 4 ? 101m : 100.5m)); fps.Add(F(100.5m, 2m)); t = t.AddMinutes(1);
        }
        bars.Add(C(t, 101m, 101.25m, 100.5m, 101m)); fps.Add(F(101m, 1m)); t = t.AddMinutes(1);              // 20: keine Berührung
        bars.Add(C(t, 101m, 101m, 99.75m, 100.5m)); fps.Add(F(100.5m, pullDelta)); t = t.AddMinutes(1);      // 21: Pullback
        bars.Add(C(t, 100.5m, 101.75m, 100.25m, 101.5m)); fps.Add(F(101.5m, confDelta)); t = t.AddMinutes(1); // 22: Bestätigung
        for (int i = 0; i < 20; i++) { bars.Add(C(t, 101.5m, 102m, 101m, 101.5m)); fps.Add(F(101.5m, 0m)); t = t.AddMinutes(1); }
        if (noFootprintAt is { } k) fps[k] = null;
        return (bars, fps);
    }

    [Fact]
    public void Long_setup_gives_signal_with_and_without_delta_at_confirmation_close()
    {
        var w = W(2026, 6, 10);
        var (b, f) = Long(w);
        var r = OpeningImpulsePullback.Detect(w, b, f, 0.25m);
        r.RangeHigh.Should().Be(100m); r.RangeLow.Should().Be(99m);
        r.Long.Should().BeTrue();
        r.ActivationBar.Should().Be(19);
        r.PullbackBar.Should().Be(21); r.ConfirmBar.Should().Be(22);
        r.Price.Should().NotBeNull(); r.Delta.Should().NotBeNull();
        r.Price!.DecidedAt.Should().Be(b[22].CloseTime);
        r.Price.Stop.Should().Be(99.75m - 0.25m);
        r.Delta.Should().Be(r.Price, "Gegenprobe nutzt dieselbe Bestätigungskerze und denselben frühesten Zeitpunkt");
    }

    [Fact]
    public void Delta_condition_failing_keeps_price_signal_only()
    {
        var w = W(2026, 6, 10);
        var (b, f) = Long(w, pullDelta: 3m);
        var r = OpeningImpulsePullback.Detect(w, b, f, 0.25m);
        r.Price.Should().NotBeNull();
        r.Delta.Should().BeNull();
        r.DeltaBlock.Should().StartWith("Delta-Bedingung nicht erfüllt");
    }

    [Fact]
    public void Missing_footprint_is_never_zero_delta_and_blocks_both_variants()
    {
        var w = W(2026, 6, 10);
        // Footprint fehlt genau an der Pullback-Kerze: Delta wäre als 0 „erfüllt“ (≤ 0) – darf nicht passieren
        var (b, f) = Long(w, noFootprintAt: 21);
        var r = OpeningImpulsePullback.Detect(w, b, f, 0.25m);
        r.DeltaPerBar[21].Should().BeNull();
        r.Price.Should().BeNull(); r.Delta.Should().BeNull();
        r.PriceBlock.Should().Contain("VWAP nicht verfügbar");
        r.DeltaBlock.Should().Contain("VWAP nicht verfügbar");
    }

    [Fact]
    public void Impulse_bar_is_not_the_pullback()
    {
        var w = W(2026, 6, 10);
        var (b, f) = Long(w, impulseTouchesLevel: true);
        var r = OpeningImpulsePullback.Detect(w, b, f, 0.25m);
        r.PullbackBar.Should().Be(21, "die Berührung in der Aktivierungskerze (19) zählt nicht");
    }

    [Fact]
    public void Missing_opening_range_minute_blocks_session()
    {
        var w = W(2026, 6, 10);
        var (b, f) = Long(w);
        b.RemoveAt(7); f.RemoveAt(7);
        var r = OpeningImpulsePullback.Detect(w, b, f, 0.25m);
        r.Price.Should().BeNull();
        r.PriceBlock.Should().Be("Eröffnungsrange unvollständig");
    }

    [Fact]
    public void Daylight_saving_uses_local_exchange_time()
    {
        // 09.03.: USA schon Sommerzeit, UK noch nicht; 30.03.: beide Sommerzeit; 02.11.: USA Winterzeit, UK seit 25.10. Winterzeit
        W(2026, 3, 9, "NewYork").StartUtc.UtcDateTime.Hour.Should().Be(13);
        W(2026, 3, 9, "London").StartUtc.UtcDateTime.Hour.Should().Be(8);
        W(2026, 3, 30, "London").StartUtc.UtcDateTime.Hour.Should().Be(7);
        W(2026, 11, 2, "NewYork").StartUtc.UtcDateTime.Hour.Should().Be(14);
        var w = W(2026, 3, 9, "NewYork");
        var (b, f) = Long(w);
        var r = OpeningImpulsePullback.Detect(w, b, f, 0.25m);
        r.RangeKnownAt.Should().Be(new DateTimeOffset(2026, 3, 9, 13, 45, 0, TimeSpan.Zero));
        r.Price.Should().NotBeNull();
        // Kerzen eine Stunde zu früh (Winterzeit-Annahme): Range unvollständig, kein Signal
        var shifted = b.Select(x => x with { OpenTime = x.OpenTime.AddHours(1), CloseTime = x.CloseTime.AddHours(1) }).ToList();
        OpeningImpulsePullback.Detect(w, shifted, f, 0.25m).Price.Should().BeNull();
    }

    // ------------------------------------------------------------------ Tagessteuerung
    private static readonly DateTimeOffset T0 = new(2026, 6, 10, 7, 0, 0, TimeSpan.Zero);
    private static LtTrade T(int id, string day, int minute, int dur, decimal net, string kind = "V1", int dayOffset = 0) =>
        new(id, day, kind == "V1" ? "NewYork" : "London", T0.AddDays(dayOffset).AddMinutes(minute), T0.AddDays(dayOffset).AddMinutes(minute + dur), true, 100m, 90m, 120m,
            100m + net / 2m, net > 0 ? "TakeProfit" : "StopLoss", net, 1m, 10m, 5m, 5m, 5m, false, kind, 10m);
    private static LtControlRules Rules(decimal? r = null, int max = 2) => new(max, 2m, new Dictionary<string, decimal?> { ["d0"] = r, ["d1"] = r }, true, 2.5m);

    [Fact]
    public void Simultaneous_signals_take_V1_first_and_supplement_waits()
    {
        var l = LtDayControl.Order(new[] { T(600001, "d0", 60, 30, 50m, "OIP-D"), T(1, "d0", 60, 30, 40m) });
        l[0].Kind.Should().Be("V1");
        var (tk, sk) = LtDayControl.Continuous(new[] { "d0" }, new Dictionary<string, List<LtTrade>> { ["d0"] = l }, Rules());
        tk.Select(x => x.Id).Should().Equal(1);
        sk.Single().Code.Should().Be("POSITION_OPEN");
    }

    [Fact]
    public void Supplement_only_before_any_V1_entry_and_max_two_entries()
    {
        var l = LtDayControl.Order(new[] { T(1, "d0", 10, 10, -20m), T(600001, "d0", 30, 10, 50m, "OIP-D"), T(2, "d0", 50, 10, 30m), T(3, "d0", 70, 10, 30m) });
        var (tk, sk) = LtDayControl.Continuous(new[] { "d0" }, new Dictionary<string, List<LtTrade>> { ["d0"] = l }, Rules());
        tk.Select(x => x.Id).Should().Equal(1, 2);
        sk.Select(x => x.Code).Should().Equal("SUPPLEMENT_AFTER_V1", "MAX_ENTRIES");
        // Ergänzung zuerst: V1 später am Tag bleibt erlaubt (kein Wissen über die Zukunft nötig)
        var l2 = LtDayControl.Order(new[] { T(600001, "d0", 5, 10, 50m, "OIP-D"), T(1, "d0", 30, 10, 20m) });
        LtDayControl.Continuous(new[] { "d0" }, new Dictionary<string, List<LtTrade>> { ["d0"] = l2 }, Rules()).Taken.Select(x => x.Id).Should().Equal(600001, 1);
    }

    [Fact]
    public void D9_stops_the_day_at_minus_two_R_times_contracts()
    {
        var l = LtDayControl.Order(new[] { T(600001, "d0", 5, 10, -45m, "OIP-D"), T(1, "d0", 30, 10, 20m) });
        var by = new Dictionary<string, List<LtTrade>> { ["d0"] = l };
        LtDayControl.Continuous(new[] { "d0" }, by, Rules(r: 22.5m)).Skips.Single().Code.Should().Be("D9_STOP");
        LtDayControl.Continuous(new[] { "d0" }, by, Rules(r: 23m)).Taken.Should().HaveCount(2);
        LtDayControl.Continuous(new[] { "d0" }, by, Rules(r: null)).Taken.Should().HaveCount(2, "R_Tag nicht bestimmbar → D9 inaktiv");
    }

    private static readonly PropFirmProfile P = new("t", "LucidFlex 50K", "test", 50000m, 3000m, 2000m, 100m, 1200m, true, 0.40m, 3, 40, 0.90m, 5, 150m, 500m, 0.50m, 2000m, 5,
        new[] { new PropScalingTier(-1_000_000m, 20), new PropScalingTier(1000m, 30), new PropScalingTier(2000m, 40) });
    private static LtConfig Cfg(int q = 3, LtControlRules? r = null) =>
        new(LtOpenLoss.OpenSure, new LtRisk("R0", q, CostPerContract: 2.5m), "C0", StopWhenPassed: true, PointValue: 2m, KeepDetail: true, Control: r ?? Rules());

    [Fact]
    public void Cutting_the_run_before_a_later_V1_signal_does_not_change_earlier_decisions()
    {
        var days = new[] { "d0", "d1" };
        var d0 = LtDayControl.Order(new[] { T(600001, "d0", 5, 10, 60m, "OIP-D") });
        var d0Later = LtDayControl.Order(d0.Append(T(1, "d0", 200, 10, -40m)));
        var d1 = new List<LtTrade> { T(2, "d1", 30, 10, 80m, dayOffset: 1) };
        var cut = LucidTraderEngine.Run(P, days, new Dictionary<string, List<LtTrade>> { ["d0"] = d0 }, 0, Cfg(), 1);
        var full = LucidTraderEngine.Run(P, days, new Dictionary<string, List<LtTrade>> { ["d0"] = d0Later, ["d1"] = d1 }, 0, Cfg());
        cut.Taken.Single().Id.Should().Be(600001);
        full.Taken.Select(t => t.Id).Should().StartWith(new[] { 600001 }, "das spätere V1-Signal ändert die Morgenentscheidung nicht");
        full.Taken.Select(t => t.Id).Should().Equal(600001, 1, 2);
    }

    [Fact]
    public void Account_veto_uses_decision_risk_and_counts_gap_overruns()
    {
        // 3 MNQ × (10 Punkte × 2 + 2,5) = 67,5 USD Entscheidungsrisiko; Abstand zur DLL 1.200 → kein Veto. Ein Trade mit 300 Punkten Entscheidungsrisiko → Veto.
        var big = T(1, "d0", 10, 10, 20m) with { DecisionRiskPoints = 300m, RPoints = 300m };
        var r = LucidTraderEngine.Run(P, new[] { "d0" }, new Dictionary<string, List<LtTrade>> { ["d0"] = new() { big } }, 0, Cfg());
        r.Vetoes.Should().Be(1); r.Taken.Should().BeEmpty();
        r.Blocks["ACCOUNT_VETO"].Should().Be(1);
        // Entscheidung klein, echter Fill nach Gap groß: Trade läuft, Gap-Überschreitung gezählt
        var gap = T(2, "d0", 10, 10, 20m) with { DecisionRiskPoints = 10m, RPoints = 300m };
        var g = LucidTraderEngine.Run(P, new[] { "d0" }, new Dictionary<string, List<LtTrade>> { ["d0"] = new() { gap } }, 0, Cfg());
        g.Taken.Should().HaveCount(1); g.GapOverruns.Should().Be(1);
    }

    // ------------------------------------------------------------------ Startfenster
    [Fact]
    public void Start_windows_are_fixed_and_day_21_ends_at_start_plus_20()
    {
        var days = new List<string>();
        for (var d = new DateTime(2026, 1, 5); d <= new DateTime(2026, 3, 31); d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) days.Add(d.ToString("yyyy-MM-dd"));
        int i = days.IndexOf("2026-01-05");
        // Tag 21 = 25.01. (Sonntag) → letzter Handelstag 23.01.; Tag 22 = 26.01. gehört nicht dazu
        days[OrderflowV2Service.L21End(days, i, 21) - 1].Should().Be("2026-01-23");
        days[OrderflowV2Service.L21End(days, i, 22) - 1].Should().Be("2026-01-26");
        var s21 = OrderflowV2Service.L21Starts(days, 21, new[] { "2026-02-20" });
        s21.Select(k => days[k]).Should().NotContain(new[] { "2026-01-31", "2026-02-02", "2026-02-20", "2026-03-12" })
            .And.Contain(new[] { "2026-01-30", "2026-02-23", "2026-03-11" });
        // gleiche Liste unabhängig vom Modell/Ergebnis: Funktion hat keine Ergebnis-Eingabe; zweiter Aufruf identisch
        OrderflowV2Service.L21Starts(days, 21, new[] { "2026-02-20" }).Should().Equal(s21);
    }
}
