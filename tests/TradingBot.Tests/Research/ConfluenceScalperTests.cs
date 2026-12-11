using FluentAssertions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Application.Strategies.Research.Confluence;
using TradingBot.Backtesting.Ohlc;
using TradingBot.DevDashboard.Services.Research;
using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Confluence Scalper V1 (docs/CONFLUENCE_SCALPER_V1_FREEZE.md): Gedächtnis (zeitversetzt A+B, Kontrollbeispiel), A/D-Doppelzählung, Widerruf,
/// Fensterablauf, Gegensignal, falsche Zone, fehlendes C, gleiche Zeitstempel, Datenlücke, genau ein Einstieg; Ausstiege (Stop+Ziel in einer Minute,
/// Gebühren, Rohtrades trotz Scale, abgeschnittener Strom), Kosten-/R-Werte, Startfenster. Synthetische Daten, vorgegebene Bestätigungen.</summary>
public class ConfluenceScalperTests
{
    private static readonly DateTimeOffset T0 = new(2026, 6, 10, 13, 30, 0, TimeSpan.Zero);
    private const decimal Tk = 0.25m;

    private static Candle B(int i, decimal o, decimal h, decimal l, decimal c) =>
        new() { Symbol = "MNQ", OpenTime = T0.AddMinutes(i), CloseTime = T0.AddMinutes(i + 1), Open = o, High = h, Low = l, Close = c, Volume = 20 };

    /// <summary>Zone 99–99,75 (Vor-London POC/VAH/VAL), Berührung von oben in Kerze 1, danach seitwärts im Verknüpfungsbereich.</summary>
    private static List<Candle> Bars(int n = 12, Action<List<Candle>>? edit = null)
    {
        var l = new List<Candle> { B(0, 101, 101.5m, 100.75m, 101), B(1, 101, 101, 99.5m, 100.25m) };
        for (int i = 2; i < n; i++) l.Add(B(i, 100.25m, 100.5m, 99.75m, 100.25m));
        edit?.Invoke(l);
        return l;
    }

    private static CsEvidence E(List<Candle> bars, int id, string kind, int bar, decimal price, bool lg = true, int? eventBar = null) =>
        new() { Id = id, Kind = kind, Long = lg, Bar = bar, EventBar = eventBar ?? bar, KnownAt = bars[bar].CloseTime, Price = price, PriceHi = price, Source = "Test", Quality = "Test", Detail = kind };

    private static CsSessionResult Run(List<Candle> bars, params CsEvidence[] inj)
    {
        var fps = bars.Select(b => (MinuteFootprint?)new MinuteFootprint(10, 10, new List<(decimal, decimal, decimal, int)> { (b.Close, 10, 10, 1) })).ToList();
        var prev = new CsProfileSource("London", new DateOnly(2026, 6, 10), T0.AddHours(-3), 150, 50, new Dictionary<decimal, decimal> { [99m] = 1000m });
        var inp = new CsInput("NewYork", new DateOnly(2026, 6, 10), bars, fps, Tk, 1m, T0.AddHours(2), prev, null, Injected: inj);
        int e = 0, r = 0, s = 0;
        return new ConfluenceScalperV1(new CsParams(), new[] { 2, 3 }).Run(inp, ref e, ref r, ref s);
    }

    [Fact]
    public void Kontrollbeispiel_H2_nach_B_dritte_Bestaetigung_wartet_auf_C()
    {
        var b = Bars();
        var r = Run(b, E(b, 1, "A", 1, 99.5m), E(b, 2, "B", 2, 99.5m), E(b, 3, "A", 3, 99.5m), E(b, 4, "C", 4, 99.6m));
        r.Reactions.Should().HaveCount(1, "drei überlappende Zonen derselben Berührung = ein Kandidat je Richtung");
        var s2 = r.Signals.Single(s => s.Threshold == 2);
        s2.Bar.Should().Be(2); s2.Combo.Should().Be("A+B"); s2.Votes.Should().Be(2);
        var s3 = r.Signals.Single(s => s.Threshold == 3);
        s3.Bar.Should().Be(4, "3-Variante ist ein eigener, späterer Einstieg"); s3.Combo.Should().Be("A+B+C");
        s3.RawSignals.Should().Be(4, "4 Rohsignale, davon A zweimal");
    }

    [Fact]
    public void A_verschwindet_vor_B_kein_A_plus_B()
    {
        var b = Bars(edit: l => l[2] = B(2, 100, 100, 97.25m, 97.4m));   // Schluss ≥ 8 Ticks unter A (99,5) – Zone (99) noch nicht gebrochen
        var r = Run(b, E(b, 1, "A", 1, 99.5m), E(b, 2, "B", 3, 97.5m));
        r.Signals.Should().BeEmpty();
        r.Evidence.Single(e => e.Id == 1).RevokedAt.Should().Be(b[2].CloseTime);
        r.Reactions.Single(x => x.Long).EndReason.Should().NotBe("ZONE_BREAK");
        r.Reactions.Should().Contain(x => !x.Long, "Schluss unter der Zone, danach Berührung von unten = eigene Short-Reaktion");
    }

    [Fact]
    public void B_aus_anderer_Zone_zaehlt_nie()
    {
        var b = Bars();
        var r = Run(b, E(b, 1, "A", 1, 99.5m), E(b, 2, "B", 2, 105m));
        r.Signals.Should().BeEmpty();
        r.Reactions.Single().Evidence.Select(e => e.Kind).Should().Equal(new[] { "A" }, "B liegt außerhalb des Verknüpfungsbereichs");
    }

    [Fact]
    public void Fenster_5_Minuten_nicht_verlaengerbar()
    {
        var b = Bars();
        var r = Run(b, E(b, 1, "A", 1, 99.5m), E(b, 2, "B", 8, 99.5m));
        r.Signals.Should().BeEmpty();
        var x = r.Reactions.Single();
        x.EndReason.Should().Be("WINDOW"); x.EndAt.Should().Be(b[6].CloseTime, "erste Bestätigung 13:32 → Fenster bis 13:37");
        x.State.Should().Be("abgelaufen");
    }

    [Fact]
    public void Gegensignal_beendet_die_Reaktion()
    {
        var b = Bars();
        var r = Run(b, E(b, 1, "A", 1, 99.5m), E(b, 2, "B", 2, 99.5m, lg: false));
        r.Signals.Should().BeEmpty();
        r.Reactions.Single().EndReason.Should().Be("COUNTER_SIGNAL");
    }

    [Fact]
    public void A_und_D_derselben_Schubkerze_zaehlen_einmal_spaetere_Welle_zaehlt()
    {
        var b = Bars();
        var r = Run(b, E(b, 1, "A", 2, 99.5m), E(b, 2, "D", 2, 99.5m, eventBar: 2), E(b, 3, "D", 4, 99.5m, eventBar: 4));
        var x = r.Reactions.Single();
        x.MergeBlocked.Should().Contain(2, "Rohflags A und D, aber nur eine unabhängige Bestätigung");
        var s = r.Signals.Single(q => q.Threshold == 2);
        s.Bar.Should().Be(4); s.Combo.Should().Be("A+D");
        var (v, raw, _, combo) = ConfluenceScalperV1.Votes(x.Evidence.Where(e => e.Bar <= 2), b[2].CloseTime, x.WindowEnd);
        (v, raw, combo).Should().Be((1, 2, "A/D"));
    }

    [Fact]
    public void Gleiche_Zeitstempel_erst_Zustand_dann_Entscheidung_genau_ein_Einstieg()
    {
        var b = Bars();
        var r = Run(b, E(b, 1, "A", 2, 99.5m), E(b, 2, "B", 2, 99.5m), E(b, 3, "B", 3, 99.5m), E(b, 4, "A", 4, 99.5m));
        r.Signals.Should().ContainSingle(s => s.Threshold == 2).Which.Bar.Should().Be(2);
        r.Signals.Should().NotContain(s => s.Threshold == 3, "wiederholte A/B sind keine dritte unabhängige Bestätigung");
    }

    [Fact]
    public void Ohne_Ticks_ist_C_nicht_auswertbar_und_wird_nicht_zu_2_von_3()
    {
        var b = Bars();
        var r = Run(b, E(b, 1, "A", 1, 99.5m));
        var x = r.Reactions.Single();
        x.NotEvaluable.Should().Contain("C");
        r.Unavailable.Should().Contain(u => u.StartsWith("C 4RxV"));
        r.Signals.Should().BeEmpty();
    }

    [Fact]
    public void Datenluecke_setzt_die_Reaktion_zurueck()
    {
        var b = Bars(edit: l => l.RemoveAt(3));
        var r = Run(b, E(b, 1, "A", 1, 99.5m), E(b, 2, "B", 3, 99.5m));
        r.Reactions.First().EndReason.Should().Be("DATA_GAP");
        r.Signals.Should().BeEmpty();
    }

    [Fact]
    public void Stimmen_Delta_und_CVD_ein_B_wiederholte_Marker_eine_Stimme()
    {
        var b = Bars();
        var ev = new[] { E(b, 1, "B", 1, 99.5m), E(b, 2, "B", 2, 99.5m), E(b, 3, "A", 2, 99.5m), E(b, 4, "A", 3, 99.5m) };
        ConfluenceScalperV1.Votes(ev, b[3].CloseTime, null).Should().Be((2, 2, 4, "A+B"));
    }

    // ------------------------------------------------------------------ Ausstiege
    private static readonly CsExitSpec E2 = new("E2", 40, 50, false, null);

    [Fact]
    public void Stop_und_Ziel_in_derselben_Minute_Stop_zuerst_obere_Schranke_Ziel()
    {
        var bars = new List<Candle> { B(0, 100, 100.5m, 99.5m, 100), B(1, 100, 113, 89, 100) };
        var main = ConfluenceExitSim.RunBars(bars, 0, T0.AddHours(2), true, null, E2, new CsFillCfg(Tk, 2m, 0.5m, 1), out _)!;
        main.ExitReason.Should().Be("StopLoss"); main.Ambiguous.Should().BeTrue();
        main.Entry.Should().Be(100.25m); main.Stop.Should().Be(90.25m); main.Target.Should().Be(112.75m); main.Exit.Should().Be(90m);
        (main.Gross, main.Slippage, main.Fees, main.Net).Should().Be((-19.5m, 1.0m, 1.0m, -21.5m));
        var opt = ConfluenceExitSim.RunBars(bars, 0, T0.AddHours(2), true, null, E2, new CsFillCfg(Tk, 2m, 0.5m, 1, TargetFirst: true), out _)!;
        opt.ExitReason.Should().Be("TakeProfit"); opt.Net.Should().Be(24.0m);
    }

    [Fact]
    public void Ziel_Beruehrung_gegen_Durchhandeln()
    {
        var bars = new List<Candle> { B(0, 100, 100.5m, 99.75m, 100), B(1, 100, 112.75m, 100, 112), B(2, 112, 112.5m, 111, 111) };
        ConfluenceExitSim.RunBars(bars, 0, T0.AddHours(2), true, null, E2, new CsFillCfg(Tk, 2m, 0.5m, 1), out _)!.ExitReason.Should().Be("TakeProfit");
        ConfluenceExitSim.RunBars(bars, 0, T0.AddHours(2), true, null, E2, new CsFillCfg(Tk, 2m, 0.5m, 1, TargetThrough: true), out _)!.ExitReason.Should().Be("EndOfData");
    }

    [Fact]
    public void Strukturstop_auf_falscher_Seite_kein_Einstieg()
    {
        var bars = new List<Candle> { B(0, 100, 100.5m, 99.75m, 100) };
        ConfluenceExitSim.RunBars(bars, 0, T0.AddHours(2), true, 100.5m, new CsExitSpec("E4", null, 50, true, null), new CsFillCfg(Tk, 2m, 0.5m, 1), out var why).Should().BeNull();
        why.Should().Contain("falschen Seite");
        var e5 = ConfluenceExitSim.RunBars(new List<Candle> { B(0, 100, 100, 99.5m, 100), B(1, 100, 100, 100, 100) }, 0, T0.AddHours(2), true, 98m,
            new CsExitSpec("E5", null, null, true, 2m), new CsFillCfg(Tk, 2m, 0.5m, 1), out _)!;
        e5.Stop.Should().Be(98m); e5.Target.Should().Be(104.75m, "Fill 100,25 + 2 × 2,25");
    }

    private static MarketTick Tr(int sec, decimal p) => new() { Symbol = "MNQ", Timestamp = T0.AddSeconds(sec), Price = p, Volume = 1, Aggressor = AggressorSide.Buy };

    [Fact]
    public void Rohtrades_trotz_Scale_Fill_am_Rohpreis_Stop_am_ausloesenden_Trade()
    {
        var tr = new List<MarketTick> { Tr(0, 100.25m), Tr(1, 100.5m), Tr(2, 95m), Tr(3, 89.5m), Tr(4, 89m) };
        var t = ConfluenceExitSim.RunTicks(tr, 1, T0.AddHours(2), true, null, E2, new CsFillCfg(Tk, 2m, 0.5m, 1), out _)!;
        t.Entry.Should().Be(100.75m, "Rohpreis 100,50 + 1 Tick, nicht auf das 4RxV-Raster gerundet");
        t.ExitReason.Should().Be("StopLoss"); t.Exit.Should().Be(89.25m, "erster Trade jenseits des Stops (89,5) − 1 Tick – kein Fill am Stopkurs");
    }

    [Fact]
    public void Abgeschnittener_Strom_EndOfData_und_Gegenprobe_Daten_fehlen()
    {
        var tr = new List<MarketTick> { Tr(0, 100m), Tr(10, 100.5m), Tr(70, 101m) };
        var t = ConfluenceExitSim.RunTicks(tr, 0, T0.AddHours(2), true, null, E2, new CsFillCfg(Tk, 2m, 0.5m, 1), out _)!;
        t.ExitReason.Should().Be("EndOfData");
        var pr = ConfluenceExitSim.ProbeTicks(tr, 0, T0.AddHours(2), true, t.Entry, new[] { 20 }, 40, Tk, 10, t.HeldMinutes);
        pr.Single().Category.Should().Be("daten");
        pr.Single().At(1).Should().Be("keiner"); pr.Single().At(5).Should().Be("daten");
    }

    [Fact]
    public void Gegenprobe_auf_Minuten_Ziel_Stop_mehrdeutig()
    {
        var bars = new List<Candle> { B(0, 100, 101, 99.5m, 100.5m), B(1, 100.5m, 110.5m, 100, 110), B(2, 110, 125, 85, 100) };
        var pr = ConfluenceExitSim.ProbeBars(bars, 0, T0.AddHours(2), true, 100m, new[] { 20, 40, 80 }, 40, Tk, 10, 1m);
        pr[0].Category.Should().Be("ziel"); pr[0].Minute.Should().Be(2); pr[0].Hypothetical.Should().BeTrue("Treffer nach dem echten Ausstieg (Minute 1)");
        pr[1].Category.Should().Be("ziel");
        pr[2].Category.Should().Be("mehrdeutig"); pr[2].Minute.Should().Be(3);
        pr[0].At(1).Should().Be("keiner", "Minute 1 beobachtet, Treffer erst in Minute 2");
        pr[0].At(5).Should().Be("ziel");
        pr[0].Covered.Should().Be(3, "nur 3 von 10 Minuten in den Daten");
    }

    [Fact]
    public void Kosten_und_R_je_MNQ_wie_im_Freeze()
    {
        OrderflowV2Service.CsRPerContract(Tk, 2m, 0.5m, 40, 1).Should().Be(22m);
        OrderflowV2Service.CsVetoCost(Tk, 2m, 0.5m, 1, 2).Should().Be(3m);
        foreach (var (q, loss, w50) in new[] { (10, 200m, 250m), (15, 300m, 375m), (20, 400m, 500m), (25, 500m, 625m), (30, 600m, 750m) })
        {
            (40 * Tk * 2m * q).Should().Be(loss); (50 * Tk * 2m * q).Should().Be(w50);
        }
    }

    [Fact]
    public void Startfenster_ohne_Ergebnisbezug_und_ohne_Datenluecke()
    {
        var days = Enumerable.Range(0, 60).Select(k => new DateTime(2026, 1, 1).AddDays(k)).Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .Select(d => d.ToString("yyyy-MM-dd")).ToList();
        var s = OrderflowV2Service.L21Starts(days, 21, new[] { "2026-01-20" });
        s.Should().NotBeEmpty();
        foreach (var i in s)
        {
            var start = DateTime.Parse(days[i]);
            (start.AddDays(20) <= DateTime.Parse(days[^1])).Should().BeTrue();
            (DateTime.Parse("2026-01-20") >= start && DateTime.Parse("2026-01-20") <= start.AddDays(20)).Should().BeFalse();
        }
        OrderflowV2Service.L21Starts(days, 21, new[] { "2026-01-20" }).Should().Equal(s, "dieselbe Liste für alle Größen");
    }
}
