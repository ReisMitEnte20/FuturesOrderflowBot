namespace TradingBot.Application.Strategies.Research.OrderflowV2;

// Market Regime V2 + Zerlegung von „Unklarer Markt“ (docs/DAILY_TRADE_MANAGEMENT_RULES.md, Abschnitt 6).
// Eingabe: die Zustände des unveränderten MarketRegimeEngine V1 je 1m-Kerze (nur aus geschlossenen 5m-Kerzen, kausal).
// Erste zutreffende Regel gewinnt; jeder Zustand trägt seinen Begründungstext. „Unclassified“ bleibt bewusst bestehen.

public sealed record RegimeV2State(string State, string Reason);

public static class MarketRegimeV2
{
    public const string Insufficient = "Insufficient Data", Expansion = "Expansion", StrongUp = "Strong Uptrend", StrongDown = "Strong Downtrend",
        Reversal = "Reversal Transition", WeakUp = "Weak Uptrend", WeakDown = "Weak Downtrend", Compression = "Compression", Balanced = "Balanced Market",
        Rotation = "Rotation", Unclassified = "Unclassified";
    public static readonly string[] All = { StrongUp, WeakUp, StrongDown, WeakDown, Balanced, Rotation, Compression, Expansion, Reversal, Insufficient, Unclassified };

    public const string UMissing = "fehlende Daten", UHistory = "unzureichende Vorgeschichte", UConflict = "widersprüchliche Indikatoren",
        UTransition = "Übergang zwischen Marktphasen", UCompression = "Volatilitätskompression", UWeak = "geringe Trendstärke",
        UChop = "unruhige Seitwärtsbewegung", UNoRule = "fehlende Klassifikationsregel";
    public static readonly string[] UnclearReasons = { UMissing, UHistory, UConflict, UTransition, UCompression, UWeak, UChop, UNoRule };

    private static string F(decimal? x) => x is { } v ? v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "n. a.";

    /// <summary>V2-Zustand einer Kerze aus dem V1-Zustand (nur damals bekannte Größen).</summary>
    public static RegimeV2State Classify(RegimeState s)
    {
        if (s.Fives < 4 || s.Slope is null || s.Dist is null)
            return new(Insufficient, s.Fives < 4 ? $"erst {s.Fives} geschlossene 5m-Kerzen (< 4)" : "VWAP-Steigung/-Abstand nicht berechenbar");
        decimal slope = s.Slope.Value, dist = s.Dist.Value;
        int b = s.BullPoints, r = s.BearPoints, g = s.RangePoints;
        if (s.RelVol >= 1.5m && (Math.Abs(dist) >= 0.75m || Math.Abs(slope) >= 0.15m))
            return new(Expansion, $"relVol {F(s.RelVol)} ≥ 1,5 und gerichtete Bewegung (Abstand {F(dist)}, Steigung {F(slope)})");
        if (b >= 4 && r == 0) return new(StrongUp, $"Bull {b}/5, Bär 0");
        if (r >= 4 && b == 0) return new(StrongDown, $"Bär {r}/5, Bull 0");
        if (s.Structure == 1 && slope <= -0.15m) return new(Reversal, $"Struktur steigend, VWAP fällt (Steigung {F(slope)})");
        if (s.Structure == -1 && slope >= 0.15m) return new(Reversal, $"Struktur fallend, VWAP steigt (Steigung {F(slope)})");
        if ((b == 3 && r == 0) || (b >= 4 && r == 1)) return new(WeakUp, $"Bull {b}/5, Bär {r}");
        if ((r == 3 && b == 0) || (r >= 4 && b == 1)) return new(WeakDown, $"Bär {r}/5, Bull {b}");
        if (s.RelVol <= 0.6m && Math.Abs(slope) < 0.10m) return new(Compression, $"relVol {F(s.RelVol)} ≤ 0,6, flacher VWAP ({F(slope)})");
        if (g >= 4 && b <= 2 && r <= 2) return new(Balanced, $"Range {g}/5 (Bull {b}, Bär {r})");
        if (s.Structure == 0 && b >= 1 && r >= 1) return new(Rotation, $"keine Struktur, beidseitige Hinweise (Bull {b}, Bär {r})");
        return new(Unclassified, $"keine Regel trifft zu (Bull {b}, Bär {r}, Range {g}, relVol {F(s.RelVol)})");
    }

    /// <summary>
    /// Warum ist eine V1-Minute „Unklarer Markt“? <paramref name="recentClear"/> = in den 15 Minuten davor war das V1-Regime nicht „unklar“.
    /// Liefert null, wenn die Minute nicht unklar ist.
    /// </summary>
    public static string? UnclearReason(RegimeState s, bool recentClear)
    {
        if (s.Regime != MarketRegimeEngine.Unclear) return null;
        if (s.Fives == 0 || (s.Fives >= 4 && (s.Slope is null || s.Dist is null))) return UMissing;
        if (s.Fives < 4) return UHistory;
        int b = s.BullPoints, r = s.BearPoints, g = s.RangePoints;
        if ((b >= 4 && r >= 1) || (r >= 4 && b >= 1) || (b >= 2 && r >= 2)) return UConflict;
        if (recentClear) return UTransition;
        if (s.RelVol <= 0.6m) return UCompression;
        if ((b == 3 && r == 0) || (r == 3 && b == 0)) return UWeak;
        if (g == 3 || (g >= 4 && (b > 2 || r > 2))) return UChop;
        return UNoRule;
    }

    /// <summary>Gründe je Kerze einer Session (null = nicht unklar); „Übergang“ nur aus früheren Kerzen derselben Session.</summary>
    public static string?[] ReasonsFor(IReadOnlyList<RegimeState> states)
    {
        var res = new string?[states.Count];
        int lastClear = -1000;
        for (int i = 0; i < states.Count; i++)
        {
            res[i] = UnclearReason(states[i], i - lastClear <= 15);
            if (states[i].Regime != MarketRegimeEngine.Unclear) lastClear = i;
        }
        return res;
    }
}
