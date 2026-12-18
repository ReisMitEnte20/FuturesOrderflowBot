using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TradingBot.DevDashboard.Services.Llm;

/// <summary>Eine wählbare Kontextquelle für die lokale KI.</summary>
public sealed record LlmContextSource(string Key, string Label, string Description, Func<string?> Load);

/// <summary>Angebotene Quelle mit Verfügbarkeit und Größe (für die Auswahl im Dashboard).</summary>
public sealed record LlmContextSourceInfo(string Key, string Label, string Description, bool Available, int Chars, int ApproxTokens, string? Note);

/// <summary>Ein gespeicherter Lauf, der einzeln als Kontext gewählt werden kann. Key = "run:&lt;kind&gt;:&lt;id&gt;".</summary>
public sealed record LlmRunInfo(string Key, string Kind, string KindLabel, string Id, string Title, string? CreatedUtc, string? Summary);

/// <summary>
/// Ein geladener Lauf: <paramref name="Run"/> OHNE Trade-Liste (wird verdichtet) und alle Trades für die Statistik.
/// <paramref name="Trades"/> null = Lauf hat keine auswertbare Trade-Liste.
/// </summary>
public sealed record LlmRunData(object Run, IReadOnlyList<LlmTrade>? Trades = null, string TradeBasis = "",
    IReadOnlyList<LlmRunSection>? Sections = null);

/// <summary>Zusätzlicher, bereits berechneter Abschnitt eines Laufs (z. B. Out-of-Sample-Statistik); wird ungekürzt vor dem Lauf eingefügt.</summary>
public sealed record LlmRunSection(string Title, object Data);

/// <summary>Eine Art gespeicherter Läufe (Backtesting-Bericht, Session-Lauf, MTF-Lauf): Liste + Laden eines Laufs.</summary>
public sealed record LlmRunProvider(
    string Kind,
    string Label,
    Func<CancellationToken, Task<IEnumerable<(string Id, string Title, string? CreatedUtc, string? Summary)>>> List,
    Func<string, CancellationToken, Task<LlmRunData?>> Load);

/// <summary>Zusammengesetzter Kontext: Text für den System-Prompt und was tatsächlich drin ist.</summary>
public sealed record LlmContextBuild(string? Text, IReadOnlyList<string> Used, IReadOnlyList<string> Missing, IReadOnlyList<string> Truncated, int Chars);

/// <summary>
/// Stellt Research-Ergebnisse als Text-Kontext für die lokale KI zusammen. Liest nur (Repo-Dokumente, gespeicherte Läufe,
/// Research-Lab-Status), schreibt nichts, startet nichts. Keine Rohdaten/Ticks: nur Ergebnis-Zusammenfassungen.
/// </summary>
public sealed class LlmContextService
{
    /// <summary>Grobe Schätzung: ~3,5 Zeichen je Token (deutsch/Zahlen).</summary>
    public static int ApproxTokens(int chars) => (int)Math.Ceiling(chars / 3.5);

    private static readonly JsonSerializerOptions Compact = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public const string RunPrefix = "run:";

    private readonly List<LlmContextSource> _sources;
    private readonly List<LlmRunProvider> _runs;
    private readonly int _maxPerSource;
    private readonly int _maxTotal;

    public LlmContextService(IEnumerable<LlmContextSource> sources, int maxCharsPerSource = 16_000, int maxCharsTotal = 40_000,
        IEnumerable<LlmRunProvider>? runs = null)
    {
        _sources = sources.ToList();
        _runs = runs?.ToList() ?? new List<LlmRunProvider>();
        _maxPerSource = Math.Max(500, maxCharsPerSource);
        _maxTotal = Math.Max(_maxPerSource, maxCharsTotal);
    }

    public static string RunKey(string kind, string id) => $"{RunPrefix}{kind}:{id}";

    /// <summary>Gespeicherte Läufe aller Arten, neueste zuerst. Eine defekte Art wird übersprungen.</summary>
    public async Task<IReadOnlyList<LlmRunInfo>> ListRunsAsync(string? kind, string? query, int limit, CancellationToken ct)
    {
        var all = new List<LlmRunInfo>();
        foreach (var p in _runs.Where(p => string.IsNullOrEmpty(kind) || p.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                foreach (var r in await p.List(ct))
                    all.Add(new LlmRunInfo(RunKey(p.Kind, r.Id), p.Kind, p.Label, r.Id, r.Title, r.CreatedUtc, r.Summary));
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { /* Art nicht lesbar: weglassen */ }
        }
        IEnumerable<LlmRunInfo> q = all;
        if (!string.IsNullOrWhiteSpace(query))
        {
            var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            q = q.Where(r => terms.All(t => $"{r.Id} {r.Title} {r.Summary} {r.KindLabel}".Contains(t, StringComparison.OrdinalIgnoreCase)));
        }
        return q.OrderByDescending(r => r.CreatedUtc ?? "", StringComparer.Ordinal).Take(Math.Clamp(limit, 1, 500)).ToList();
    }

    public IReadOnlyList<LlmContextSourceInfo> List() => _sources.Select(s =>
    {
        var (text, err) = TryLoad(s);
        int chars = text is null ? 0 : Math.Min(text.Length, _maxPerSource);
        return new LlmContextSourceInfo(s.Key, s.Label, s.Description, text is not null, chars, ApproxTokens(chars),
            err ?? (text is not null && text.Length > _maxPerSource ? "wird gekürzt" : null));
    }).ToList();

    /// <summary>
    /// Baut den Kontext: feste Quellen (Reihenfolge wie angeboten), danach einzelne Läufe ("run:…", Reihenfolge der Auswahl).
    /// Doppelte ignoriert, Unbekannte/nicht Ladbare unter Missing.
    /// </summary>
    public async Task<LlmContextBuild> BuildAsync(IReadOnlyCollection<string>? keys, CancellationToken ct = default)
    {
        if (keys is null || keys.Count == 0) return new LlmContextBuild(null, [], [], [], 0);
        var runKeys = keys.Where(k => k.StartsWith(RunPrefix, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal).ToList();
        var wanted = new HashSet<string>(keys.Where(k => !k.StartsWith(RunPrefix, StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
        var used = new List<string>(); var missing = new List<string>(); var truncated = new List<string>();
        var sb = new StringBuilder();
        foreach (var s in _sources.Where(s => wanted.Contains(s.Key)))
        {
            var (text, _) = TryLoad(s);
            if (string.IsNullOrWhiteSpace(text)) { missing.Add(s.Key); continue; }
            int room = _maxTotal - sb.Length;
            if (room < 200) { truncated.Add(s.Key); continue; }
            var limit = Math.Min(_maxPerSource, room - 100);
            if (text.Length > limit) { text = text[..limit] + "\n[… gekürzt]"; truncated.Add(s.Key); }
            sb.Append("### ").Append(s.Label).Append('\n').Append(text.Trim()).Append("\n\n");
            used.Add(s.Key);
        }
        foreach (var k in wanted.Where(k => !_sources.Any(s => s.Key.Equals(k, StringComparison.OrdinalIgnoreCase)))) missing.Add(k);
        foreach (var key in runKeys)
        {
            var (label, json, stats, sections) = await LoadRunAsync(key, ct);
            if (json is null) { missing.Add(key); continue; }
            int room = _maxTotal - sb.Length;
            if (room < 300) { truncated.Add(key); continue; }
            var limit = Math.Min(_maxPerSource, room - 100);
            sb.Append("### ").Append(label).Append('\n');
            bool cut = false;
            if (stats is not null)
            {
                // Statistik aus ALLEN Trades vollständig (begrenzte Größe), der Rest des Laufs teilt sich das verbleibende Budget.
                var st = FitSection(stats, limit - 200, ref cut);
                sb.Append("Trade-Statistik (aus allen ").Append(stats.Trades).Append(" Trades berechnet, keine Stichprobe):\n").Append(st).Append('\n');
                limit -= st.Length + 60;
            }
            foreach (var sec in sections)
            {
                var st = FitSection(sec.Data, limit - 200, ref cut);
                sb.Append(sec.Title).Append(":\n").Append(st).Append('\n');
                limit -= st.Length + sec.Title.Length + 4;
            }
            if (limit >= 200)
            {
                var (text, c) = JsonDigest.Fit(json, limit);
                cut |= c;
                sb.Append(stats is not null ? "Lauf ohne Einzeltrades" : "Gespeicherter Lauf")
                  .Append(" als verdichtetes JSON (lange Listen gekürzt: Anfang/Ende + \"_ausgelassen\"; Zahlenreihen als count/first/last/min/max):\n")
                  .Append(text).Append('\n');
            }
            else cut = true;
            sb.Append('\n');
            if (cut) truncated.Add(key);
            used.Add(key);
        }
        if (sb.Length == 0) return new LlmContextBuild(null, used, missing, truncated, 0);
        var text2 =
            "Research-Kontext aus dem Projekt (nur gelesen, Stand der gespeicherten Dateien). Stütze Zahlen ausschließlich auf diesen Kontext, " +
            "nenne die Quelle (Abschnitt) und sag deutlich, wenn etwas darin nicht steht. Kein Ergebnis ist eine Handelsfreigabe.\n\n" + sb.ToString().TrimEnd();
        return new LlmContextBuild(text2, used, missing, truncated, text2.Length);
    }

    /// <summary>Abschnitt vollständig, wenn er passt; sonst als gültiges JSON stufenweise verdichtet (nie mitten im JSON abgeschnitten).</summary>
    private static string FitSection(object data, int budget, ref bool cut)
    {
        var full = JsonSerializer.Serialize(data, Compact);
        if (full.Length <= budget) return full;
        cut = true;
        return JsonDigest.Fit(JsonSerializer.SerializeToNode(data, Compact)!, Math.Max(200, budget)).Text;
    }

    private async Task<(string Label, JsonNode? Json, LlmTradeStatistics? Stats, IReadOnlyList<LlmRunSection> Sections)> LoadRunAsync(string key, CancellationToken ct)
    {
        var rest = key[RunPrefix.Length..];
        int colon = rest.IndexOf(':');
        if (colon <= 0 || colon == rest.Length - 1) return (key, null, null, []);
        var (kind, id) = (rest[..colon], rest[(colon + 1)..]);
        var p = _runs.FirstOrDefault(x => x.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase));
        if (p is null) return (key, null, null, []);
        try
        {
            var data = await p.Load(id, ct);
            if (data is null) return (key, null, null, []);
            var node = data.Run as JsonNode ?? JsonSerializer.SerializeToNode(data.Run, Compact);
            var stats = data.Trades is null ? null : LlmTradeStats.Compute(data.Trades, data.TradeBasis);
            return ($"{p.Label} {id}", node, stats, data.Sections ?? []);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { return (key, null, null, []); }
    }

    private static (string? Text, string? Error) TryLoad(LlmContextSource s)
    {
        try { return (s.Load(), null); }
        // Eine defekte Quelle (fehlender Ordner, gesperrte Datei, kaputtes JSON, Datenbankfehler) darf den Chat nie blockieren.
        catch (Exception ex) when (ex is not OperationCanceledException)
        { return (null, "nicht lesbar: " + ex.Message); }
    }

    // ---------- Bausteine für Quellen ----------

    /// <summary>Markdown-Datei relativ zum Repo (oder null, wenn nicht vorhanden).</summary>
    public static Func<string?> RepoFile(string? repoRoot, string relativePath) => () =>
    {
        if (repoRoot is null) return null;
        var p = Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(p) ? File.ReadAllText(p) : null;
    };

    /// <summary>Oberster Abschnitt (bis zur zweiten "## "-Überschrift) einer Markdown-Datei – z. B. aktueller Handoff.</summary>
    public static Func<string?> RepoFileTopSection(string? repoRoot, string relativePath, int sections = 1) => () =>
    {
        if (repoRoot is null) return null;
        var p = Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(p)) return null;
        var sb = new StringBuilder();
        int seen = 0;
        foreach (var line in File.ReadLines(p))   // streamend: nur bis zum gewünschten Abschnitt lesen
        {
            if (line.StartsWith("## ", StringComparison.Ordinal) && ++seen > sections) break;
            sb.AppendLine(line);
        }
        return sb.ToString();
    };

    /// <summary>Liste als kompakte JSON-Zeilen (eine je Eintrag), höchstens <paramref name="max"/> Einträge.</summary>
    public static Func<string?> JsonLines<T>(Func<IEnumerable<T>?> items, int max, string? header = null) => () =>
    {
        var list = items()?.Take(max).ToList();
        if (list is null || list.Count == 0) return null;
        var sb = new StringBuilder();
        if (header is not null) sb.AppendLine(header);
        foreach (var i in list) sb.AppendLine(JsonSerializer.Serialize(i, Compact));
        return sb.ToString();
    };
}

/// <summary>
/// Verdichtet gespeicherte Lauf-JSONs für die KI: Nullen/Leeres weg, lange Listen auf Anfang/Ende + Anzahl, reine Zahlenreihen
/// (Equity-Kurven) auf count/first/last/min/max, lange Texte gekürzt. Wird schrittweise strenger, bis es in die Grenze passt.
/// </summary>
public static class JsonDigest
{
    private static readonly JsonSerializerOptions Out = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static (string Text, bool Truncated) Fit(JsonNode node, int maxChars)
    {
        // Stufen: immer weniger Listeneinträge, flachere Tiefe, kürzere Texte. Tiefe 1 = nur noch die obersten Einzelwerte.
        var stages = new[] { (10, 10, 400), (6, 8, 240), (4, 6, 160), (2, 5, 100), (1, 4, 60), (1, 3, 40), (1, 2, 30), (1, 1, 30) };
        foreach (var (items, depth, str) in stages)
        {
            var t = Digest(node, items, depth, str)?.ToJsonString(Out) ?? "null";
            if (t.Length <= maxChars) return (t, items < 10);
        }
        // Letzter Ausweg: gültiges JSON mit Hinweis statt mitten im JSON abzuschneiden.
        var full = node.ToJsonString(Out).Length;
        var note = new JsonObject { ["_gekürzt"] = $"Abschnitt zu groß ({full} Zeichen) für das Kontextbudget ({maxChars} Zeichen)." };
        var n = note.ToJsonString(Out);
        return (n.Length <= maxChars ? n : "{}", true);
    }

    public static JsonNode? Digest(JsonNode? node, int maxItems, int maxDepth, int maxString, int depth = 0)
    {
        switch (node)
        {
            case null: return null;
            case JsonValue v:
                if (v.TryGetValue<string>(out var s))
                    return s.Length > maxString ? JsonValue.Create(s[..maxString] + "…") : JsonValue.Create(s);
                return v.DeepClone();
            case JsonObject o:
            {
                if (depth >= maxDepth) return JsonValue.Create("{…}");
                var res = new JsonObject();
                foreach (var (k, child) in o)
                {
                    var d = Digest(child, maxItems, maxDepth, maxString, depth + 1);
                    if (d is null || d is JsonArray { Count: 0 } || d is JsonObject { Count: 0 }) continue;
                    if (d is JsonValue dv && dv.TryGetValue<string>(out var ds) && ds.Length == 0) continue;
                    res[k] = d;
                }
                return res;
            }
            case JsonArray a:
            {
                if (a.Count == 0) return new JsonArray();
                if (a.Count > 12 && a.All(x => x is JsonValue xv && xv.TryGetValue<double>(out _)))
                {
                    var nums = a.Select(x => x!.GetValue<double>()).ToList();
                    return new JsonObject { ["count"] = nums.Count, ["first"] = nums[0], ["last"] = nums[^1], ["min"] = nums.Min(), ["max"] = nums.Max() };
                }
                if (depth >= maxDepth) return JsonValue.Create($"[{a.Count} Einträge]");
                var res = new JsonArray();
                if (a.Count <= maxItems)
                {
                    foreach (var x in a) res.Add(Digest(x, maxItems, maxDepth, maxString, depth + 1));
                    return res;
                }
                int head = Math.Max(1, maxItems - Math.Max(1, maxItems / 3)), tail = maxItems - head;
                for (int i = 0; i < head; i++) res.Add(Digest(a[i], maxItems, maxDepth, maxString, depth + 1));
                res.Add(new JsonObject { ["_ausgelassen"] = a.Count - head - tail, ["_gesamt"] = a.Count });
                for (int i = a.Count - tail; i < a.Count; i++) res.Add(Digest(a[i], maxItems, maxDepth, maxString, depth + 1));
                return res;
            }
            default: return node.DeepClone();
        }
    }
}
