using System.Globalization;
using System.Text.Json;

namespace TradingBot.DevDashboard.Services.Research.Nexus;

/// <summary>Kosten der virtuellen Blind-Replay-Trades – ausschließlich aus config/ (keine hardcodierten Gebühren/Tickwerte).</summary>
public sealed record NexusCosts(decimal FeePerSideUsd, decimal SlippageTicksPerSide, int Contracts, decimal TickSize, decimal TickValue, string Source);

/// <summary>
/// PROJECT NEXUS – Konfiguration (config/nexus/nexus(.local).json), Datenordner und Registerblock DEV.
/// Datenordner: ausdrücklicher Pfad (appsettings „Nexus:Root“ / Test) → FOB_NEXUS_ROOT → „dataRoot“ der Konfiguration →
/// „_state\nexus“ neben der GENESIS-Tickdatenbank. Nichts davon liegt im Repo. Keine Execution-Referenz, keine Orders.
/// </summary>
public sealed class NexusConfig
{
    public string? RepoRoot { get; }
    public string? Root { get; }
    public string RootSource { get; }
    public IReadOnlyDictionary<string, decimal> TickSizes { get; }
    public NexusCosts? Costs { get; }
    public string? CostError { get; }
    public DateOnly? DevFrom { get; }
    public DateOnly? DevTo { get; }
    public int TargetSessions { get; } = 50;
    public int PreRthMinutes { get; } = 60;
    public int OpeningRangeMinutes { get; } = 15;
    public int InitialBalanceMinutes { get; } = 60;
    public int OffsetUnitPoints { get; } = 100;
    public IReadOnlyDictionary<string, (decimal Lo, decimal Hi)> OffsetBands { get; }

    private NexusConfig(string? repoRoot, string? root, string rootSource, Dictionary<string, decimal> ticks, NexusCosts? costs, string? costError,
        DateOnly? devFrom, DateOnly? devTo, JsonElement? cfg)
    {
        RepoRoot = repoRoot; Root = root; RootSource = rootSource; TickSizes = ticks; Costs = costs; CostError = costError;
        DevFrom = devFrom; DevTo = devTo;
        var bands = new Dictionary<string, (decimal, decimal)>(StringComparer.Ordinal);
        if (cfg is { } c)
        {
            if (c.TryGetProperty("blind", out var b))
            {
                if (b.TryGetProperty("targetSessions", out var ts) && ts.TryGetInt32(out var t) && t > 0) TargetSessions = t;
                if (b.TryGetProperty("preRthMinutes", out var pr) && pr.TryGetInt32(out var p) && p >= 0) PreRthMinutes = p;
                if (b.TryGetProperty("priceOffset", out var po))
                {
                    if (po.TryGetProperty("unitPoints", out var u) && u.TryGetInt32(out var up) && up > 0) OffsetUnitPoints = up;
                    if (po.TryGetProperty("bands", out var bd) && bd.ValueKind == JsonValueKind.Object)
                        foreach (var kv in bd.EnumerateObject())
                            if (kv.Value.ValueKind == JsonValueKind.Array && kv.Value.GetArrayLength() == 2)
                                bands[kv.Name] = (kv.Value[0].GetDecimal(), kv.Value[1].GetDecimal());
                }
            }
            if (c.TryGetProperty("sessionWindows", out var w))
            {
                if (w.TryGetProperty("openingRangeMinutes", out var o) && o.TryGetInt32(out var om) && om > 0) OpeningRangeMinutes = om;
                if (w.TryGetProperty("initialBalanceMinutes", out var i) && i.TryGetInt32(out var im) && im > 0) InitialBalanceMinutes = im;
            }
        }
        OffsetBands = bands;
    }

    /// <summary>Lädt die Konfiguration. <paramref name="explicitRoot"/>: fester Datenordner (Test/appsettings);
    /// <paramref name="tickRoot"/>: GENESIS-Tickdatenbank (für den Standardordner daneben).</summary>
    public static NexusConfig Load(string? repoRoot, string? explicitRoot = null, Func<string?>? tickRoot = null)
    {
        JsonElement? cfg = null;
        if (repoRoot is not null)
            foreach (var n in new[] { "nexus.local.json", "nexus.json" })
            {
                var p = Path.Combine(repoRoot, "config", "nexus", n);
                if (!File.Exists(p)) continue;
                try { using var d = JsonDocument.Parse(File.ReadAllText(p)); cfg = d.RootElement.Clone(); break; }
                catch (Exception ex) when (ex is IOException or JsonException) { }
            }

        string? root; string src;
        var env = Environment.GetEnvironmentVariable("FOB_NEXUS_ROOT");
        if (!string.IsNullOrWhiteSpace(explicitRoot)) { root = explicitRoot; src = "fest konfiguriert"; }
        else if (!string.IsNullOrWhiteSpace(env)) { root = env; src = "FOB_NEXUS_ROOT"; }
        else if (cfg is { } c0 && c0.TryGetProperty("dataRoot", out var dr) && dr.ValueKind == JsonValueKind.String && dr.GetString() is { Length: > 0 } drs)
        { root = drs; src = "config/nexus"; }
        else
        {
            var tr = tickRoot?.Invoke();
            var parent = tr is null ? null : Directory.GetParent(Path.GetFullPath(tr))?.FullName;
            root = parent is null ? null : Path.Combine(parent, "_state", "nexus");
            src = root is null ? "nicht gefunden (GENESIS-Tickdatenbank fehlt)" : "neben der GENESIS-Tickdatenbank";
        }

        var ticks = new Dictionary<string, decimal>(StringComparer.Ordinal);
        NexusCosts? costs = null; string? costErr = null;
        if (cfg is { } c1 && repoRoot is not null && c1.TryGetProperty("instruments", out var ins))
        {
            foreach (var kv in ins.EnumerateObject())
                if (InstrumentValue(repoRoot, kv.Value, "tickSize") is { } ts && ts > 0) ticks[kv.Name] = ts;
            try
            {
                var co = c1.GetProperty("costs");
                var instr = co.GetProperty("instrument").GetString()!;
                var fee = co.GetProperty("feePerSideUsd").GetDecimal();
                var slip = co.GetProperty("slippageTicksPerSide").GetDecimal();
                var contracts = co.TryGetProperty("contracts", out var cc) && cc.TryGetInt32(out var ci) && ci > 0 ? ci : 1;
                var tv = InstrumentValue(repoRoot, ins.GetProperty(instr), "tickValue");
                if (tv is not { } tickValue || tickValue <= 0 || !ticks.TryGetValue(instr, out var tsz)) costErr = $"Tickwert/Tickgröße für {instr} fehlt in config/instruments.";
                else if (fee < 0 || slip < 0) costErr = "Negative Kosten in config/nexus/nexus.json.";
                else costs = new NexusCosts(fee, slip, contracts, tsz, tickValue,
                    $"config/nexus/nexus.json (Gebühr {fee.ToString("0.00", CultureInfo.InvariantCulture)} USD/Seite, Slippage {slip.ToString(CultureInfo.InvariantCulture)} Tick/Seite) + {ins.GetProperty(instr).GetProperty("config").GetString()}");
            }
            catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException) { costErr = "Kostenblock in config/nexus/nexus.json unvollständig."; }
        }
        else costErr = "config/nexus/nexus.json fehlt.";

        DateOnly? devFrom = null, devTo = null;
        if (repoRoot is not null)
        {
            var sp = Path.Combine(repoRoot, "research", "genesis-engine", "research_split.json");
            try
            {
                if (File.Exists(sp))
                {
                    using var d = JsonDocument.Parse(File.ReadAllText(sp));
                    foreach (var b in d.RootElement.GetProperty("blocks").EnumerateArray())
                        if (b.GetProperty("id").GetString() == "DEV")
                        {
                            devFrom = DateOnly.ParseExact(b.GetProperty("from").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                            devTo = DateOnly.ParseExact(b.GetProperty("to").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                        }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or FormatException) { devFrom = devTo = null; }
        }
        return new NexusConfig(repoRoot, root, src, ticks, costs, costErr, devFrom, devTo, cfg);
    }

    private static decimal? InstrumentValue(string repoRoot, JsonElement instrument, string key)
    {
        if (!instrument.TryGetProperty("config", out var rel) || rel.GetString() is not { } r) return null;
        var p = Path.GetFullPath(Path.Combine(repoRoot, r));
        if (!p.StartsWith(Path.GetFullPath(Path.Combine(repoRoot, "config")), StringComparison.OrdinalIgnoreCase) || !File.Exists(p)) return null;
        try
        {
            using var d = JsonDocument.Parse(File.ReadAllText(p));
            return d.RootElement.TryGetProperty(key, out var v) && v.TryGetDecimal(out var x) ? x : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException) { return null; }
    }

    /// <summary>Liegt der Tag im Registerblock DEV? Ohne Register: nein (fail closed).</summary>
    public bool IsDev(DateOnly day) => DevFrom is { } a && DevTo is { } b && day >= a && day <= b;

    public string? SessionsDir => Root is null ? null : Path.Combine(Root, "sessions");
    public string? BlindDir => Root is null ? null : Path.Combine(Root, "blind");
    public string? DecisionsDir => Root is null ? null : Path.Combine(Root, "decisions");
}
