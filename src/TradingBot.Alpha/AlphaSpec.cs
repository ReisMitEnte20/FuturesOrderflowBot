using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TradingBot.Alpha;

/// <summary>Stopmodell. structural = Signalstop hinter der Struktur · fixed = Value Roh-Ticks ab Fill · atr = Value × ATR14(1m) ab Fill.</summary>
public sealed record AlphaStop(string Kind = "structural", decimal Value = 0m)
{
    public string Label => Kind switch { "fixed" => $"fest {Value:0} Ticks", "atr" => $"{Value:0.##}× ATR14", _ => "strukturell" };
}

/// <summary>Zielmodell. r = Value × R (R = |Fill − Stop|) · fixed = Value Roh-Ticks ab Fill · none = ohne Ziel (Stop, Zeit, Close-out).</summary>
public sealed record AlphaTarget(string Kind = "r", decimal Value = 2m)
{
    public string Label => Kind switch { "fixed" => $"Ziel {Value:0} Ticks", "none" => "ohne Ziel", _ => $"Ziel {Value:0.##}R" };
}

/// <summary>
/// Versionierte Versuchskonfiguration. Jeder Wert hat einen Standard = B/R0-Originalregel; ein Versuch ändert nur, was er ausdrücklich setzt.
/// Long-/Short-spezifische Werte (…Long/…Short) überschreiben den gemeinsamen Wert nur für diese Richtung.
/// </summary>
public sealed record AlphaSpec
{
    public string Schema { get; init; } = "alpha-spec-1";
    public string Strategy { get; init; } = "br0";          // v1 | oipp | br0
    public string Instrument { get; init; } = "MNQ";
    public string DataSource { get; init; } = "research-1m-footprint";
    public string Sessions { get; init; } = "both";         // both | London | NewYork
    public string Direction { get; init; } = "both";        // both | long | short
    public AlphaStop Stop { get; init; } = new();
    public AlphaStop? StopLong { get; init; }
    public AlphaStop? StopShort { get; init; }
    public AlphaTarget Target { get; init; } = new();
    public AlphaTarget? TargetLong { get; init; }
    public AlphaTarget? TargetShort { get; init; }
    /// <summary>Break-even: ab MFE ≥ BreakEvenR × R wird der Stop ab der nächsten Kerze auf Einstieg ± BreakEvenOffsetTicks gezogen (nur enger).</summary>
    public decimal? BreakEvenR { get; init; }
    public int BreakEvenOffsetTicks { get; init; }
    /// <summary>Zeitlimit in Minuten (1m-Kerzen) ab Einstieg; danach Ausstieg zum Schluss ∓ Slippage.</summary>
    public int? TimeLimitBars { get; init; }
    /// <summary>Maximal so viele Einstiege je Tag (null = unbegrenzt, Original).</summary>
    public int? MaxTradesPerDay { get; init; }
    public int Contracts { get; init; } = 1;
    /// <summary>Positionsgröße in der Kontosimulation: null = R0 (Contracts fest, Original) · "R1" = RiskBudget USD Risiko je Trade (Stop + Kosten), ganzzahlig abgerundet,
    /// begrenzt durch Tages-/MLL-Puffer und Prop-Limit. Kein Martingale, kein Aufstocken.</summary>
    public string? Sizing { get; init; }
    /// <summary>Nur B/R0, Forschung: Sperrbereich der Ergänzung nach V1. null = "day" (Referenz) · "session" · "side" · "none" (Tagesregel entfällt).</summary>
    public string? SupplementScope { get; init; }
    /// <summary>Stresstest: an diesen Tagen keine Einstiege (Kalendertage, Profile und Kontotage bleiben bestehen).</summary>
    public List<string>? ExcludeDays { get; init; }
    /// <summary>ALPHA3-ROBUST-01, Stress „verpasste Fills“: diese Signal-IDs werden nicht ausgeführt (null = alle).</summary>
    public List<int>? ExcludeSignals { get; init; }
    /// <summary>ALPHA3-ROBUST-01, Stress „verzögerte Ausführung“: Einstieg n Kerzen nach der planmäßigen Einstiegskerze (null/0 = Referenz).</summary>
    public int? EntryDelayBars { get; init; }
    public decimal? RiskBudget { get; init; }
    public decimal FeePerSide { get; init; } = 0.50m;
    public int SlipTicks { get; init; } = 1;
    /// <summary>Lucid-Kontosimulation: null = keine · Flex (DLL 1.200 wie Referenz) · FlexNoDll (Flex ohne DLL – DLL ist bei Flex optional) · Pro.</summary>
    public string? Lucid { get; init; }
    public int Seed { get; init; }

    public AlphaStop StopFor(bool lng) => (lng ? StopLong : StopShort) ?? Stop;
    public AlphaTarget TargetFor(bool lng) => (lng ? TargetLong : TargetShort) ?? Target;

    public string Label
    {
        get
        {
            var p = new List<string> { AlphaSignals.FamilyName(Strategy) };
            if (Sessions != "both") p.Add(Sessions == "London" ? "nur London" : "nur New York");
            if (Direction != "both") p.Add(Direction == "long" ? "nur Long" : "nur Short");
            p.Add(StopLong is null && StopShort is null ? Stop.Label : $"Stop L {StopFor(true).Label} / S {StopFor(false).Label}");
            p.Add(TargetLong is null && TargetShort is null ? Target.Label : $"Ziel L {TargetFor(true).Label} / S {TargetFor(false).Label}");
            if (BreakEvenR is { } be) p.Add($"BE ab {be:0.##}R");
            if (TimeLimitBars is { } t) p.Add($"max. {t} min");
            if (MaxTradesPerDay is { } m) p.Add($"max. {m} Trades/Tag");
            if (SupplementScope is { } sc) p.Add(sc switch { "none" => "ohne OIP-P-Tagesregel", "session" => "V1-Sperre nur gleiche Session", "side" => "V1-Sperre nur gleiche Richtung", _ => "V1-Sperre Tag" });
            if (ExcludeDays is { Count: > 0 } ex) p.Add($"ohne {string.Join(", ", ex)}");
            if (ExcludeSignals is { Count: > 0 } xs) p.Add($"{xs.Count} Signale verpasst");
            if (EntryDelayBars is > 0 and var dl) p.Add($"Einstieg +{dl} min");
            p.Add(Sizing == "R1" ? $"R1 {RiskBudget:0} USD Risiko je Trade" : $"{Contracts} MNQ");
            if (Lucid is { } lu) p.Add(lu switch { "Pro" => "LucidPro 50K", "FlexNoDll" => "LucidFlex 50K ohne DLL", _ => "LucidFlex 50K (DLL 1.200)" });
            return string.Join(" · ", p);
        }
    }

    private static readonly JsonSerializerOptions Canon = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, WriteIndented = false };
    public string ToJson() => JsonSerializer.Serialize(this, Canon);
    public static AlphaSpec FromJson(string json) => JsonSerializer.Deserialize<AlphaSpec>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
}

/// <summary>Eindeutige Versuchs-Id: Hash aus Codeversion, Datenversion, Konfiguration, Kostenprofil und Simulationsmodell.</summary>
public static class AlphaHash
{
    /// <summary>Version der Engine (Simulation + Kennzahlen). Bei jeder ergebnisrelevanten Änderung erhöhen – alte Ergebnisse werden dann nicht wiederverwendet.</summary>
    public const string EngineVersion = "alpha-engine-1";
    public const string SimModel = "ohlc-1m · Market zum Open der nächsten Kerze ± Slippage · Stop vor Ziel in mehrdeutiger Kerze · Close-out 5 min vor Sessionende";

    public static string Of(AlphaSpec spec, string dataVersion)
    {
        string cost = $"fee={spec.FeePerSide};slip={spec.SlipTicks}";
        string raw = string.Join("\n", EngineVersion, AlphaSignals.Version, dataVersion, spec.ToJson(), cost, SimModel);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..20].ToLowerInvariant();
    }
}
