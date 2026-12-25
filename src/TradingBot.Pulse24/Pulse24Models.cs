namespace TradingBot.Pulse24;

/// <summary>
/// Geschlossener 1-Minuten-Bar. <c>StartUtc</c> = Beginn der Minute. Kauf-/Verkaufsvolumen nur, wenn echte Aggressor-Daten vorliegen
/// (Klasse A/B); sonst <c>null</c> → Orderflow-Familien melden „Daten unzureichend“. Nichts wird erfunden.
/// </summary>
public readonly record struct Bar1m(DateTime StartUtc, double Open, double High, double Low, double Close, double Volume,
    double? BuyVolume = null, double? SellVolume = null)
{
    public DateTime EndUtc => StartUtc.AddMinutes(1);
    public bool HasOrderflow => BuyVolume.HasValue && SellVolume.HasValue;
    public double? Delta => HasOrderflow ? BuyVolume!.Value - SellVolume!.Value : null;
    public double Range => High - Low;
}

public enum Pulse24Family { S1MomentumExpansion, S2MomentumPullback, S3AbsorptionReversal, S4LiquiditySweep, S5TransientImpactReversal, S6DirectionalChange }

public static class Pulse24FamilyNames
{
    public static string Code(this Pulse24Family f) => f switch
    {
        Pulse24Family.S1MomentumExpansion => "S1",
        Pulse24Family.S2MomentumPullback => "S2",
        Pulse24Family.S3AbsorptionReversal => "S3",
        Pulse24Family.S4LiquiditySweep => "S4",
        Pulse24Family.S5TransientImpactReversal => "S5",
        _ => "S6",
    };

    public static string Title(this Pulse24Family f) => f switch
    {
        Pulse24Family.S1MomentumExpansion => "Momentum Expansion",
        Pulse24Family.S2MomentumPullback => "Momentum Pullback",
        Pulse24Family.S3AbsorptionReversal => "Absorption Reversal",
        Pulse24Family.S4LiquiditySweep => "Liquidity Sweep",
        Pulse24Family.S5TransientImpactReversal => "Transient-Impact-Reversal",
        _ => "Directional-Change-Overshoot",
    };

    public static Pulse24Family Parse(string code) => code.ToUpperInvariant() switch
    {
        "S1" => Pulse24Family.S1MomentumExpansion,
        "S2" => Pulse24Family.S2MomentumPullback,
        "S3" => Pulse24Family.S3AbsorptionReversal,
        "S4" => Pulse24Family.S4LiquiditySweep,
        "S5" => Pulse24Family.S5TransientImpactReversal,
        "S6" => Pulse24Family.S6DirectionalChange,
        _ => throw new ArgumentException($"Unbekannte Familie {code}"),
    };
}

/// <summary>Warum eine Familie gerade (nicht) signalisiert – für Journal und Live-Decision-Dashboard.</summary>
public enum FamilyState { Warmup, InsufficientData, MarketClosed, Waiting, SetupActive, Signal, Historical }

public sealed record FamilyStatus(Pulse24Family Family, FamilyState State, string Reason);

/// <summary>
/// Handelssignal (keine Order). Einstieg ist für das Open des nächsten Bars gedacht.
/// <c>NativeStopTicks/NativeTargetTicks</c> nur bei Familien mit eigenem Exit (S6: θ); sonst null → primärer Exit aus der Konfiguration.
/// </summary>
public sealed record Pulse24Signal(
    Pulse24Family Family,
    int Direction,
    DateTime BarStartUtc,
    double SignalPrice,
    double SignalBarHigh,
    double SignalBarLow,
    double Atr15,
    int? NativeStopTicks,
    int? NativeTargetTicks,
    string Reason)
{
    public DateTime BarCloseUtc => BarStartUtc.AddMinutes(1);
}
