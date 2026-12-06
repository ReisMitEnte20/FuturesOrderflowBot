using TradingBot.Domain.Enums;
using TradingBot.Domain.Models;

namespace TradingBot.Application.MarketState.Setups;

/// <summary>Vor dem Lauf festgelegte Handrechnung eines synthetischen Trades (MNQ-Profil: Tick 0,25 = 0,50 USD, Gebühr 0,39 USD je Seite,
/// Slippage 1 Tick je Fill). Ereignisse = laufende Nummer des Trades im Datensatz (1-basiert).</summary>
public sealed record SetupHandCalc(string Case, string Direction, long SignalEvent, decimal SignalPrice, long EntryEvent, decimal EntryPrice, decimal Stop, decimal R,
    decimal Target, string ExitKind, long ExitTriggerEvent, long ExitEvent, decimal ExitPrice, decimal Gross, decimal Fees, decimal Net, string Calculation);

/// <summary>Ausdrücklich SYNTHETISCHE Datensätze für die Abnahme (keine Marktdaten). Seed = 4RxV-Startzustand vor dem ersten Trade (wie Start C).</summary>
public sealed record SetupScenario(string Key, string Label, string Description, DateTimeOffset Start, DateTimeOffset End, IReadOnlyList<MarketTick> Ticks,
    decimal SeedOpen, decimal SeedPrevOpen, int SeedDirection, IReadOnlyList<SetupHandCalc> Expected, IReadOnlyList<string> ExpectedVerdicts);

public static class SetupScenarios
{
    public static readonly IReadOnlyList<(string Key, string Label)> All = new[]
    {
        ("long-ziel", "Synthetisch: Long mit Zielausstieg"),
        ("short-stop", "Synthetisch: Short mit Stopausstieg"),
        ("filter-vergleich", "Synthetisch: Filtervergleich HVN + Heavy Absorption (4 Kandidaten)"),
    };

    private static readonly DateTimeOffset T0 = new(2026, 1, 15, 14, 30, 0, TimeSpan.Zero);
    private const AggressorSide B = AggressorSide.Buy, S = AggressorSide.Sell;
    private static MarketTick Tk(DateTimeOffset t0, double sec, decimal p, decimal v = 1, AggressorSide s = B) =>
        new() { Symbol = "MNQ", Timestamp = t0.AddSeconds(sec), Price = p, Volume = v, Aggressor = s };

    public static SetupScenario Get(string key) => key switch
    {
        "long-ziel" => LongTarget(),
        "short-stop" => ShortStop(),
        "filter-vergleich" => FilterComparison(),
        _ => throw new ArgumentException($"Unbekanntes synthetisches Szenario: {key}"),
    };

    // Long (dieselben ersten 13 Trades wie der Regeltest): Level 20103 (5m 14:30), Ausbruch #5, 1m-Bestätigung #8 (Rohtief 20101),
    // 4RxV-Kerze #9–#11 Δ +3 Hoch 20110, Trigger #13 = 20110,50. Danach steigt der Kurs bis zum Ziel.
    private static SetupScenario LongTarget()
    {
        var t = new List<MarketTick>
        {
            Tk(T0, 0, 20103), Tk(T0, 120, 20104), Tk(T0, 299, 20103, 1, S), Tk(T0, 300, 20104),
            Tk(T0, 310, 20102, 1, S), Tk(T0, 320, 20101, 1, S), Tk(T0, 340, 20104), Tk(T0, 360, 20104),
            Tk(T0, 365, 20105), Tk(T0, 370, 20107, 2), Tk(T0, 380, 20110), Tk(T0, 382, 20110),
            Tk(T0, 385, 20110.50m),            // #13 Signal
            Tk(T0, 390, 20111),                // #14 Einstieg
            Tk(T0, 400, 20120),                // #15
            Tk(T0, 410, 20132.25m),            // #16 Ziel erreicht (≥ 20132,25)
            Tk(T0, 415, 20133),                // #17 Ausstieg
            Tk(T0, 420, 20133),                // #18
        };
        var calc = new SetupHandCalc("Long → Ziel", "Long", 13, 20110.50m, 14, 20111.25m, 20100.75m, 10.50m, 20132.25m, "Ziel", 16, 17, 20132.75m, 43.00m, 0.78m, 42.22m,
            "Signal #13 20110,50 · Fill #14 = 20111 + 1 Tick Slippage = 20111,25 · Stop = Rohtief 1m 14:35 (20101) − 0,25 = 20100,75 · R = 20111,25 − 20100,75 = 10,50 · "
            + "Ziel = 20111,25 + 2 × 10,50 = 20132,25 · #16 20132,25 ≥ Ziel → Marktorder · Fill #17 = 20133 − 0,25 = 20132,75 · "
            + "Brutto = (20132,75 − 20111,25) × 2 USD/Punkt = 43,00 · Gebühren = 2 × 0,39 = 0,78 · Netto = 42,22");
        return new SetupScenario("long-ziel", "Synthetisch: Long mit Zielausstieg", "Ein Long-Fall mit vorher festgelegtem Signal-, Fill- und Ausstiegstrade (keine Marktdaten).",
            T0, T0.AddHours(1), t, 20100m, 20096m, +1, new[] { calc }, Array.Empty<string>());
    }

    private static SetupScenario ShortStop()
    {
        var t = new List<MarketTick>
        {
            Tk(T0, 0, 20106), Tk(T0, 120, 20105, 1, S), Tk(T0, 299, 20106), Tk(T0, 300, 20105, 1, S),
            Tk(T0, 310, 20107), Tk(T0, 320, 20108), Tk(T0, 340, 20105, 1, S), Tk(T0, 360, 20105, 1, S),
            Tk(T0, 365, 20101, 1, S), Tk(T0, 370, 20099, 2, S), Tk(T0, 380, 20096, 1, S), Tk(T0, 382, 20096, 1, S),
            Tk(T0, 385, 20095.75m, 1, S),      // #13 Signal
            Tk(T0, 390, 20095, 1, S),          // #14 Einstieg
            Tk(T0, 400, 20100),                // #15
            Tk(T0, 410, 20108.25m),            // #16 Stop erreicht (≥ 20108,25)
            Tk(T0, 415, 20109),                // #17 Ausstieg
            Tk(T0, 420, 20109),                // #18
        };
        var calc = new SetupHandCalc("Short → Stop", "Short", 13, 20095.75m, 14, 20094.75m, 20108.25m, 13.50m, 20067.75m, "Stop", 16, 17, 20109.25m, -29.00m, 0.78m, -29.78m,
            "Signal #13 20095,75 · Fill #14 = 20095 − 1 Tick Slippage = 20094,75 · Stop = Rohhoch 1m 14:35 (20108) + 0,25 = 20108,25 · R = 20108,25 − 20094,75 = 13,50 · "
            + "Ziel = 20094,75 − 2 × 13,50 = 20067,75 · #16 20108,25 ≥ Stop → Marktorder · Fill #17 = 20109 + 0,25 = 20109,25 · "
            + "Brutto = (20094,75 − 20109,25) × 2 USD/Punkt = −29,00 · Gebühren = 2 × 0,39 = 0,78 · Netto = −29,78");
        return new SetupScenario("short-stop", "Synthetisch: Short mit Stopausstieg", "Ein Short-Fall mit vorher festgelegtem Signal-, Fill- und Ausstiegstrade (keine Marktdaten).",
            T0, T0.AddHours(1), t, 20106m, 20110m, -1, new[] { calc }, Array.Empty<string>());
    }

    // Filtervergleich: ~45 h 1m-Historie (2 Trades je Minute, 5 Kontrakte), damit HVN (2500 Bars + Profil) und Heavy Absorption (100 Bars)
    // vollständig auswertbar sind. Vier Long-Setups mit identischem Ablauf; nur Zone/Absorption/Vorgeschichte unterscheiden sich:
    //   A (Minute 55)   – Vorgeschichte fehlt (55 Kerzen) → „nicht auswertbar“
    //   B (Minute 2600) – HVN-Zone 19993–19997 (Profil 05:30–06:00) UND Absorptionsmarker → zugelassen
    //   C (Minute 2640) – HVN-Zone 19792–19796 (Profil 05:00–05:30), KEIN Marker → verworfen (nur HVN)
    //   D (Minute 2680) – keine Zone, Marker vorhanden → verworfen (nur Heavy Absorption)
    private static SetupScenario FilterComparison()
    {
        var d0 = new DateTimeOffset(2026, 1, 12, 0, 0, 0, TimeSpan.Zero);
        var t = new List<MarketTick>();
        void Park(int from, int to, decimal p) { for (int m = from; m <= to; m++) { t.Add(Tk(d0, m * 60, p, 5, B)); t.Add(Tk(d0, m * 60 + 30, p, 5, S)); } }
        void Setup(int m0, decimal L, decimal breakRaw, bool absorb)
        {
            for (int m = m0; m < m0 + 5; m++) { t.Add(Tk(d0, m * 60, L + 3, 5, B)); t.Add(Tk(d0, m * 60 + 30, L, 5, S)); }   // 5m-Kerze: Tief L, Hoch L+3
            int b = (m0 + 5) * 60;
            t.Add(Tk(d0, b, L + 1.5m, 5, B));                       // schließt die 5m-Kerze → Level L
            t.Add(Tk(d0, b + 10, breakRaw, 2, S));                  // Ausbruch unter L
            if (absorb) t.Add(Tk(d0, b + 20, L - 4, 40, S));        // Absorption im unteren Docht
            t.Add(Tk(d0, b + 40, L + 1, 5, B)); t.Add(Tk(d0, b + 50, L + 1, 5, B));   // 1m schließt bei L+1 > L
            int c = (m0 + 6) * 60;
            t.Add(Tk(d0, c, L + 1, 5, B));                          // Bestätigung (1m-Schluss bekannt)
            for (int k = 0; k < 480; k++) t.Add(Tk(d0, c + 1 + k * 0.1, L + 1.25m + k * 0.25m, 1, B));   // Anstieg bis L+121: 4RxV-Trigger, Ziel
        }
        void Band(int from, int to, decimal L) { for (int m = from; m <= to; m++) { t.Add(Tk(d0, m * 60, L + 3, 5, B)); t.Add(Tk(d0, m * 60 + 30, L, 5, S)); } }
        // Schrittweiser Weg (1 Punkt je Trade) statt Sprung: die 4RxV-Kette folgt dem Kurs, die offene Kerze hat danach nahe Grenzen.
        void Walk(int fromMin, int toMin, decimal from, decimal to)
        {
            int n = (int)Math.Abs(to - from); double dt = (toMin - fromMin + 1) * 60.0 / (n + 1);
            for (int k = 1; k <= n; k++) t.Add(Tk(d0, fromMin * 60 + k * dt, from + Math.Sign(to - from) * k, 1, to < from ? S : B));
        }
        Band(0, 54, 20400); Setup(55, 20400m, 20397.75m, true);
        Walk(63, 63, 20521, 21000); Park(64, 294, 21000);
        Walk(295, 299, 21000, 19794);
        Park(300, 328, 19794); Walk(329, 329, 19794, 19995);   // Profil 05:00–05:30 → Zone 19792–19796 (für C)
        Park(330, 358, 19995); Walk(359, 359, 19995, 21000);   // Profil 05:30–06:00 → Zone 19993–19997 (für B); Weg nach oben berührt C nicht
        Park(360, 2564, 21000);
        Walk(2565, 2569, 21000, 20004); Band(2570, 2599, 20001); Setup(2600, 20001m, 19997.75m, true);
        Walk(2608, 2612, 20122, 19803); Band(2613, 2639, 19800); Setup(2640, 19800m, 19796.75m, false);
        Walk(2648, 2652, 19921, 19602); Band(2653, 2679, 19599); Setup(2680, 19599m, 19596.75m, true);
        Park(2688, 2700, 19719);
        return new SetupScenario("filter-vergleich", "Synthetisch: Filtervergleich HVN + Heavy Absorption (4 Kandidaten)",
            "Vier gleich ablaufende Long-Setups nach ~45 h synthetischer 1m-Historie; nur HVN-Zone, Absorptionsmarker und Vorgeschichte unterscheiden sich (keine Marktdaten).",
            d0, d0.AddMinutes(2760), t, 20403m, 20399m, +1, Array.Empty<SetupHandCalc>(),
            new[] { "A (Ausbruch 12.01. 01:00): nicht auswertbar, Vorgeschichte fehlt", "B (13.01. 19:25): HVN + Heavy Absorption erfüllt → Trade", "C (13.01. 20:05): nur HVN erfüllt → kein Trade", "D (13.01. 20:45): nur Heavy Absorption erfüllt → kein Trade" });
    }
}
