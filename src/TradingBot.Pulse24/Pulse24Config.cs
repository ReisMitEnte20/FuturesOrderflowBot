using System.Text.Json;

namespace TradingBot.Pulse24;

/// <summary>Kosten und Kontraktwerte – ausschließlich aus <c>config/</c> geladen (keine hardcodierten Fees/TickValues).</summary>
public sealed record Pulse24Costs(double TickSize, double TickValue, double FeePerSideUsd, int SlippageTicksMarket, int TargetTradeThroughTicks)
{
    public Pulse24Costs WithSlippage(int ticks) => this with { SlippageTicksMarket = ticks };
}

public sealed record Pulse24Risk(
    int MaxEntriesPerTradingDay, int PauseAfterLossMinutes, int DailyLossLimitTicks, int ReentrySameFamilyDirectionBars,
    int NoNewEntriesBeforeCloseMinutes, int FlattenBeforeCloseMinutes);

public sealed record Pulse24ExitSpec(int StopTicks, int TargetTicks, int MaxHoldMinutes);

public sealed record Pulse24Config(Pulse24Costs Costs, Pulse24Risk Risk, Pulse24ExitSpec PrimaryExit, string CalendarPath, bool OrderPermission)
{
    /// <summary>Lädt <c>config/strategies/pulse24.json</c> samt referenzierter Instrument-/Fee-Datei relativ zum Repo-Wurzelordner.</summary>
    public static Pulse24Config Load(string repoRoot, string relPath = "config/strategies/pulse24.json")
    {
        using var d = JsonDocument.Parse(File.ReadAllText(Path.Combine(repoRoot, relPath)));
        var r = d.RootElement;
        using var inst = JsonDocument.Parse(File.ReadAllText(Path.Combine(repoRoot, r.GetProperty("instrumentFile").GetString()!)));
        using var fee = JsonDocument.Parse(File.ReadAllText(Path.Combine(repoRoot, r.GetProperty("feeFile").GetString()!)));
        var c = r.GetProperty("costs");
        double feePerSide;
        if (c.TryGetProperty("feePerSideUsdOverride", out var ov) && ov.ValueKind == JsonValueKind.Number) feePerSide = ov.GetDouble();
        else
        {
            feePerSide = 0;
            foreach (var p in fee.RootElement.EnumerateObject())
                if (p.Name.EndsWith("PerSide", StringComparison.Ordinal) && p.Value.ValueKind == JsonValueKind.Number) feePerSide += p.Value.GetDouble();
        }
        var costs = new Pulse24Costs(
            inst.RootElement.GetProperty("tickSize").GetDouble(),
            inst.RootElement.GetProperty("tickValue").GetDouble(),
            feePerSide,
            c.GetProperty("slippageTicksMarket").GetInt32(),
            c.GetProperty("targetTradeThroughTicks").GetInt32());
        var k = r.GetProperty("risk");
        var risk = new Pulse24Risk(
            k.GetProperty("maxEntriesPerTradingDay").GetInt32(), k.GetProperty("pauseAfterLossMinutes").GetInt32(),
            k.GetProperty("dailyLossLimitTicks").GetInt32(), k.GetProperty("reentrySameFamilyDirectionBars").GetInt32(),
            k.GetProperty("noNewEntriesBeforeCloseMinutes").GetInt32(), k.GetProperty("flattenBeforeCloseMinutes").GetInt32());
        var e = r.GetProperty("primaryExit");
        var exit = new Pulse24ExitSpec(e.GetProperty("stopTicks").GetInt32(), e.GetProperty("targetTicks").GetInt32(), e.GetProperty("maxHoldMinutes").GetInt32());
        return new Pulse24Config(costs, risk, exit, Path.Combine(repoRoot, r.GetProperty("calendarFile").GetString()!), r.GetProperty("orderPermission").GetBoolean());
    }
}
