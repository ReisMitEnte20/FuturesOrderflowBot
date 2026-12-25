using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TradingBot.DevDashboard.Services.Research;

/// <summary>
/// Nur lesend: einzelne Forschungs-Trades mit Tick-Band, Footprint, Signal-Kontext, Ausführung und unabhängiger Nachrechnung
/// (erzeugt von research/genesis-engine/export_trades.py außerhalb des Repos) für das Trade-Replay im Dashboard.
/// Ordner: FOB_GENESIS_TRADES → „trades“ im GENESIS-Forschungsordner; je Studie &lt;STUDIE&gt;/_index.json und &lt;id&gt;.json.
/// Keine Berechnung, keine Execution-Referenz, keine Orders. Fehlende Dateien sind kein Fehler (leere Liste bzw. null).
/// </summary>
public sealed partial class ResearchTradeReplayService
{
    private readonly GenesisResearchService? _genesis;
    private readonly string? _fixedDir;

    public ResearchTradeReplayService(GenesisResearchService? genesis, string? tradesDir = null) { _genesis = genesis; _fixedDir = tradesDir; }

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,23}$")] private static partial Regex StudyRx();
    [GeneratedRegex("^\\d{4}-\\d{2}-\\d{2}_[A-Za-z0-9_\\-]{1,48}$")] private static partial Regex IdRx();

    public string? Dir()
    {
        if (_fixedDir is not null) return _fixedDir;
        var env = Environment.GetEnvironmentVariable("FOB_GENESIS_TRADES");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        var r = _genesis?.ResearchDirectory();
        return r is null ? null : Path.Combine(r, "trades");
    }

    public static bool ValidStudy(string study) => StudyRx().IsMatch(study);
    public static bool ValidId(string id) => IdRx().IsMatch(id);

    private static string? ReadText(string path)
    {
        if (!File.Exists(path)) return null;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        return sr.ReadToEnd();
    }

    /// <summary>Alle Studien mit exportierten Trades (Kopfdaten ohne Trade-Liste).</summary>
    public JsonObject Studies()
    {
        var dir = Dir();
        var items = new JsonArray();
        if (dir is not null && Directory.Exists(dir))
        {
            foreach (var sd in Directory.GetDirectories(dir).OrderBy(x => x, StringComparer.Ordinal))
            {
                var study = Path.GetFileName(sd);
                if (!ValidStudy(study)) continue;
                var txt = ReadText(Path.Combine(sd, "_index.json"));
                if (txt is null) continue;
                JsonNode? n;
                try { n = JsonNode.Parse(txt); } catch (System.Text.Json.JsonException) { continue; }
                if (n is not JsonObject o) continue;
                items.Add(new JsonObject
                {
                    ["study"] = study, ["title"] = o["title"]?.DeepClone(), ["count"] = o["count"]?.DeepClone(),
                    ["checkedOk"] = o["checkedOk"]?.DeepClone(), ["createdUtc"] = o["createdUtc"]?.DeepClone(), ["note"] = o["note"]?.DeepClone(),
                });
            }
        }
        return new JsonObject { ["configured"] = dir is not null && Directory.Exists(dir), ["items"] = items };
    }

    /// <summary>Trade-Liste einer Studie (Index-Datei, unverändert). Null, wenn nicht exportiert.</summary>
    public string? Index(string study)
    {
        if (!ValidStudy(study)) throw new ArgumentException("Ungültige Studie.");
        var dir = Dir();
        return dir is null ? null : ReadText(Path.Combine(dir, study, "_index.json"));
    }

    /// <summary>Ein Trade (Rohtext, ohne Cache – Dateien sind einige hundert KB groß). Null, wenn nicht vorhanden.</summary>
    public string? Trade(string study, string id)
    {
        if (!ValidStudy(study) || !ValidId(id)) throw new ArgumentException("Ungültige Studie oder Trade-Kennung.");
        var dir = Dir();
        return dir is null ? null : ReadText(Path.Combine(dir, study, id + ".json"));
    }
}
