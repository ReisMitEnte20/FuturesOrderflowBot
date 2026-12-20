using System.Text.Json.Nodes;

namespace TradingBot.DevDashboard.Services.Alpha;

// PROJECT ALPHA IV – nur lesen: Dashboard-Dateien aus <AlphaHome>/alpha4/dashboard (erzeugt von
// research/alpha4/export/dashboard_export.py). Keine Rechnung, keine Prozessstarts, keine Orders.

public sealed record Alpha4Section(bool Exists, string? Hint, JsonNode? Data);
public sealed record Alpha4PaperPage(bool Exists, string? Hint, int Total, int Page, int PageSize, JsonNode? Levels, List<JsonNode> Rows);
public sealed record Alpha4PaperQuery(string? Q, bool? Reviewed, string? Family, int? MinAccess, int? YearFrom, string? Sort, int Page, int PageSize);

public sealed partial class AlphaLabService
{
    private static readonly HashSet<string> Alpha4Sections = new() { "summary", "board", "graveyard", "money" };

    private string Alpha4Dir => Path.Combine(Home, "alpha4", "dashboard");
    private string Alpha4Hint(string file) => File.Exists(Path.Combine(Alpha4Dir, file))
        ? $"ALPHA IV: {file} ist vorhanden, aber kein gültiges JSON (z. B. NaN). Neu erzeugen mit: python research/alpha4/export/dashboard_export.py"
        : $"ALPHA IV: {Path.Combine(Alpha4Dir, file)} fehlt. Erzeugen mit: python research/alpha4/export/dashboard_export.py";

    public Alpha4Section Alpha4(string section)
    {
        if (!Alpha4Sections.Contains(section))
            throw new InvalidOperationException($"Unbekannter Bereich '{section}'.");
        var node = Json(Path.Combine(Alpha4Dir, section + ".json"));
        return node is null ? new(false, Alpha4Hint(section + ".json"), null) : new(true, null, node);
    }

    public Alpha4PaperPage Alpha4Papers(Alpha4PaperQuery q)
    {
        var node = Json(Path.Combine(Alpha4Dir, "papers.json"));
        if (node?["rows"] is not JsonArray rows) return new(false, Alpha4Hint("papers.json"), 0, 1, q.PageSize, null, new());
        IEnumerable<JsonNode> sel = rows.Where(r => r is not null)!;
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var terms = q.Q.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            sel = sel.Where(r =>
            {
                var hay = ((string?)r["title"] ?? "") + " " + (r["authors"]?.ToJsonString() ?? "") + " " + ((string?)r["mechanism"] ?? "");
                return terms.All(t => hay.Contains(t, StringComparison.OrdinalIgnoreCase));
            });
        }
        if (q.Reviewed is { } rev) sel = sel.Where(r => ((bool?)r["reviewed"] ?? false) == rev);
        if (q.MinAccess is { } ma) sel = sel.Where(r => (r["access"]?.GetValue<int>() ?? 0) >= ma);
        if (q.YearFrom is { } yf) sel = sel.Where(r => r["year"] is JsonValue v && v.TryGetValue<int>(out var y) && y >= yf);
        if (!string.IsNullOrWhiteSpace(q.Family))
            sel = sel.Where(r => (r["family"]?.ToJsonString() ?? "").Contains(q.Family, StringComparison.OrdinalIgnoreCase));
        sel = q.Sort switch
        {
            "year" => sel.OrderByDescending(r => r["year"] is JsonValue v && v.TryGetValue<int>(out var y) ? y : 0),
            "access" => sel.OrderByDescending(r => r["access"]?.GetValue<int>() ?? 0),
            _ => sel.OrderByDescending(r => ((bool?)r["reviewed"] ?? false) ? 1 : 0)
                    .ThenByDescending(r => r["score"] is JsonValue v && v.TryGetValue<double>(out var s) ? s : 0)
        };
        var list = sel.ToList();
        var size = Math.Clamp(q.PageSize, 10, 200);
        var page = Math.Max(1, q.Page);
        var rowsOut = list.Skip((page - 1) * size).Take(size).Select(r => r.DeepClone()).ToList();
        return new(true, null, list.Count, page, size, node["levels"]?.DeepClone(), rowsOut);
    }
}
