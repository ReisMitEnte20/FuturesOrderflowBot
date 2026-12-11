using FluentAssertions;
using TradingBot.Application.Strategies.Research;
using TradingBot.Application.Strategies.Research.PoiPullback;
using TradingBot.Domain.Models;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>POI-Pullback V1 (docs/POI_PULLBACK_V1_RULES.md): Kern-Engine auf festgelegten synthetischen Kerzen (keine Marktdaten).</summary>
public class PoiPullbackTests
{
    private const decimal Tick = 0.25m;
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 9, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset S(int i) => T0.AddMinutes(i);

    private static PpBar Bar(int i, decimal o, decimal h, decimal l, decimal c, decimal delta) => new(i, S(i), S(i + 1), o, h, l, c, h, l, delta, i * 10);

    private static readonly PpZone Vwap = new("vwap", "vwap", "VWAP", 99.75m, 100.25m, T0);

    /// <summary>warm Aufwärmkerzen (|Δ| = 10, oberhalb der Zone), Kontakt k, Impuls, n Gegenkerzen (Tief der dritten 100,25).</summary>
    private static (PoiPullbackEngine E, int Next) Setup(bool barTrigger, int warm = 10, int counters = 3, PpZone? zone = null, decimal counter2Low = 100.5m)
    {
        var e = new PoiPullbackEngine(Tick, barTrigger);
        e.OnSessionStart("London", T0, null, "Test");
        var bars = new List<PpBar>();
        for (int i = 0; i < warm; i++) bars.Add(Bar(i, 102m, 103m, 101.5m, 102.5m, i % 2 == 0 ? 10 : -10));
        int k = warm;
        bars.Add(Bar(k, 101m, 101m, 100m, 100.5m, -30));                       // Kontakt (berührt VWAP 99,75–100,25)
        bars.Add(Bar(k + 1, 100.5m, 101.75m, 100.25m, 101.5m, 25));             // Gegenimpuls
        if (counters >= 1) bars.Add(Bar(k + 2, 101.5m, 101.75m, 100.75m, 101m, -5));   // Gegenkerze 1 (Hoch 101,75)
        if (counters >= 2) bars.Add(Bar(k + 3, 101m, 101.25m, counter2Low, 100.75m, -4));
        if (counters >= 3) bars.Add(Bar(k + 4, 100.75m, 101m, 100.25m, 100.5m, -3));
        PpBar? prev = null;
        foreach (var b in bars)
        {
            e.OnExecBarClosed(b);
            e.OnLocationBar(b, prev, new[] { zone ?? Vwap }, 0, b.End, b.ClosedEvent);
            prev = b;
        }
        return (e, warm + 2 + counters);
    }

    [Fact]
    public void Vierte_Gegenkerze_laesst_den_Kandidaten_verfallen()
    {
        var (e, i) = Setup(barTrigger: true);
        e.OnExecBarClosed(Bar(i, 100.5m, 100.75m, 100.25m, 100.3m, -2));
        var c = e.Cases.Single();
        c.Status.Should().Be("verfallen");
        c.EndReason.Should().StartWith("vierte Gegenkerze");
        c.BaseSignal.Should().BeFalse();
        c.Counters.Should().HaveCount(3);
    }

    [Fact]
    public void Strukturbruch_unter_dem_Reaktionsextrem_laesst_verfallen()
    {
        var (e, _) = Setup(barTrigger: true, counters: 2, counter2Low: 99.5m);
        var c = e.Cases.First();   // dieselbe Kerze berührt die Zone erneut → späterer, eigener Kandidat
        c.Status.Should().Be("verfallen");
        c.EndReason.Should().StartWith("Strukturbruch");
    }

    [Fact]
    public void Vollsignal_mit_Absorption_und_starkem_Deltaflip_Signal_am_Schluss()
    {
        var (e, i) = Setup(barTrigger: true);
        e.OnAbsorption(new PpAbsorption(S(13), S(14), null, "Sell", 100.25m, 300, 120, 100.25m));
        e.OnExecBarClosed(Bar(i, 100.5m, 102m, 100.5m, 101.9m, 20));
        var c = e.Cases.Single();
        c.Situation.Should().Be("A");
        c.BaseSignal.Should().BeTrue();
        c.TriggerLine.Should().Be(101.75m);
        c.LastCounterHigh.Should().Be(101m);
        c.DeltaRef.Should().Be(11.7m);       // Ø|Δ| der 10 Kerzen bis zur letzten Gegenkerze (5×10, 30, 25, 5, 4, 3)
        c.DeltaRequired.Should().Be(17.55m);
        c.DeltaResult.Should().Be("erfüllt");
        c.AbsorptionResult.Should().Be("erfüllt");
        c.FullSignal.Should().BeTrue();
        c.Stop.Should().Be(100m);            // tiefstes Gegenkerzen-Tief 100,25 − 1 Tick
        c.BreakTime.Should().Be(S(i + 1));   // Minutenpfad: bekannt erst am Kerzenschluss
        c.Steps.Select(s => s.Kind).Should().ContainInOrder("poi", "impuls", "gegen1", "gegen2", "gegen3", "absorption", "bruch", "signal");
    }

    [Fact]
    public void Schwaches_Delta_verwirft_mit_kurzem_Satz()
    {
        var (e, i) = Setup(barTrigger: true);
        e.OnAbsorption(new PpAbsorption(S(13), S(14), null, "Sell", 100.25m, 300, 120, 100.25m));
        e.OnExecBarClosed(Bar(i, 100.5m, 102m, 100.5m, 101.9m, 8));
        var c = e.Cases.Single();
        c.BaseSignal.Should().BeTrue();
        c.FullSignal.Should().BeFalse();
        c.Sentence.Should().Be("Long verworfen: Hoch 101,75 gebrochen, Delta beim Bruch +8, erforderlich +17,55.");
    }

    [Fact]
    public void Beruehrung_der_Linie_ist_kein_Bruch()
    {
        var (e, i) = Setup(barTrigger: true);
        e.OnExecBarClosed(Bar(i, 100.5m, 101.75m, 100.5m, 101.6m, 30));   // Hoch = Linie, nicht Linie + 1 Tick (Aufwärtskerze → keine Gegenkerze)
        e.Cases.Single().BaseSignal.Should().BeFalse();
        e.Cases.Single().Status.Should().Be("läuft");
    }

    [Fact]
    public void Marker_der_noch_offenen_Kerze_zaehlt_nicht()
    {
        var (e, i) = Setup(barTrigger: true);
        // Marker wird erst NACH dem Bruch bekannt (Kerze noch offen beim Bruch) → keine Absorption.
        e.OnAbsorption(new PpAbsorption(S(i), S(i + 2), null, "Sell", 100.5m, 300, 120, 100.5m));
        e.OnExecBarClosed(Bar(i, 100.5m, 102m, 100.5m, 101.9m, 20));
        var c = e.Cases.Single();
        c.AbsorptionResult.Should().Be("nicht erfüllt");
        c.FullSignal.Should().BeFalse();
    }

    [Fact]
    public void Zone_aus_der_Zukunft_erzeugt_keinen_Kontakt()
    {
        var future = Vwap with { KnownAt = S(10).AddSeconds(1) };
        var (e, _) = Setup(barTrigger: true, zone: future);
        e.Cases.Should().NotContain(c => c.ContactBarStart == S(10));   // erst die Folgekerze darf die dann bekannte Zone berühren
    }

    [Fact]
    public void Zu_wenig_Kerzen_fuer_die_Deltareferenz_ist_nicht_auswertbar()
    {
        var (e, i) = Setup(barTrigger: true, warm: 3);
        e.AbsorptionEvaluable = () => false;
        e.OnExecBarClosed(Bar(i, 100.5m, 102m, 100.5m, 101.9m, 50));
        var c = e.Cases.Single();
        c.DeltaResult.Should().Be("nicht auswertbar");
        c.FullEvaluable.Should().BeFalse();
        c.Sentence.Should().StartWith("Long nicht auswertbar");
    }

    [Fact]
    public void Echte_Ticks_gleiche_Zeitstempel_Bruch_genau_am_ueberschreitenden_Trade()
    {
        var (e, i) = Setup(barTrigger: false);
        var t = S(i).AddSeconds(5);
        e.OnPrice(t, 500, 101.75m, _ => 30);     // Berührung, kein Bruch
        e.Cases.Single().BaseSignal.Should().BeFalse();
        e.OnPrice(t, 501, 102m, _ => 30);        // gleicher Zeitstempel, nächster Trade = Linie + 1 Tick
        var c = e.Cases.Single();
        c.BaseSignal.Should().BeTrue();
        c.BreakEvent.Should().Be(501);
        c.BreakTime.Should().Be(t);
        c.BreakPrice.Should().Be(102m);
        c.DeltaAtBreak.Should().Be(30);
        e.BrokeNow.Should().ContainSingle();
        e.OnPrice(t, 502, 102.25m, _ => 30);     // ein Anlauf = höchstens ein Signal
        e.BrokeNow.Should().BeEmpty();
    }

    [Fact]
    public void Short_ist_spiegelbildlich()
    {
        var e = new PoiPullbackEngine(Tick, barTrigger: true);
        e.OnSessionStart("NewYork", T0, null);
        var zone = new PpZone("poc", "poc", "POC", 109.75m, 110.25m, T0);
        var bars = new List<PpBar>();
        for (int i = 0; i < 10; i++) bars.Add(Bar(i, 108m, 108.5m, 107m, 107.5m, i % 2 == 0 ? 10 : -10));
        bars.Add(Bar(10, 109m, 110m, 109m, 109.5m, 30));     // Kontakt von unten
        bars.Add(Bar(11, 109.5m, 109.75m, 108.25m, 108.5m, -25)); // Gegenimpuls abwärts
        bars.Add(Bar(12, 108.5m, 109.25m, 108.25m, 109m, 5)); // Gegenkerze 1 (Tief 108,25)
        PpBar? prev = null;
        foreach (var b in bars) { e.OnExecBarClosed(b); e.OnLocationBar(b, prev, new[] { zone }, 0, b.End, null); prev = b; }
        e.OnExecBarClosed(Bar(13, 109m, 109m, 108m, 108.1m, -20));
        var c = e.Cases.Single();
        c.Direction.Should().Be("Short");
        c.TriggerLine.Should().Be(108.25m);
        c.Stop.Should().Be(109.5m);          // höchstes Gegenkerzen-Hoch 109,25 + 1 Tick
        c.DeltaResult.Should().Be("erfüllt");
    }

    [Fact]
    public void Minutenpfad_liefert_Zonenstand_je_Kerze_und_Marker_erst_am_Kerzenschluss()
    {
        // „Mein Blick“ braucht Zonen und Heavy-Absorption-Marker so, wie der Lauf sie kannte: Zonen je Kerze (Lücke = null), Marker bekannt am Schluss.
        var bars = new List<Candle>();
        for (int i = 0; i < 8; i++) bars.Add(new Candle { Symbol = "MNQ", OpenTime = S(i), CloseTime = S(i + 1), Open = 100, High = 100.5m, Low = 99.5m, Close = 100.25m, Volume = 20 });
        var fps = bars.Select((b, i) => i == 5 ? null : (MinuteFootprint?)new MinuteFootprint(12, 8, new List<(decimal, decimal, decimal, int)> { (100m, 8, 12, 4) })).ToList();
        var r = PoiPullbackMinute.Run(new PpMinuteInput("London", new DateOnly(2026, 1, 5), bars, fps, Tick, 1m, S(60), Array.Empty<PoiLevel>()));
        r.ZonesAfter.Should().HaveCount(bars.Count);
        r.ZonesAfter[5].Should().BeNull();
        r.ZonesAfter[4]!.Should().Contain(z => z.Label == "VWAP");
        r.Markers.Should().OnlyContain(m => m.KnownAt == m.BarStart.AddMinutes(1));
        r.Markers.Count.Should().Be(r.AbsorptionMarkers);
    }
}
