using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TradingBot.DevDashboard.Services.Llm;

/// <summary>Eine wählbare Kontextquelle für die lokale KI.</summary>
public sealed record LlmContextSource(string Key, string Label, string Description, Func<string?> Load);

/// <summary>Angebotene Quelle mit Verfügbarkeit und Größe (für die Auswahl im Dashboard).</summary>
public sealed record LlmContextSourceInfo(string Key, string Label, string Description, bool Available, int Chars, int ApproxTokens, string? Note);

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

    private readonly List<LlmContextSource> _sources;
    private readonly int _maxPerSource;
    private readonly int _maxTotal;

    public LlmContextService(IEnumerable<LlmContextSource> sources, int maxCharsPerSource = 16_000, int maxCharsTotal = 40_000)
    {
        _sources = sources.ToList();
        _maxPerSource = Math.Max(500, maxCharsPerSource);
        _maxTotal = Math.Max(_maxPerSource, maxCharsTotal);
    }

    public IReadOnlyList<LlmContextSourceInfo> List() => _sources.Select(s =>
    {
        var (text, err) = TryLoad(s);
        int chars = text is null ? 0 : Math.Min(text.Length, _maxPerSource);
        return new LlmContextSourceInfo(s.Key, s.Label, s.Description, text is not null, chars, ApproxTokens(chars),
            err ?? (text is not null && text.Length > _maxPerSource ? "wird gekürzt" : null));
    }).ToList();

    /// <summary>Baut den Kontext aus den gewählten Quellen (Reihenfolge wie angeboten, Doppelte/Unbekannte ignoriert).</summary>
    public LlmContextBuild Build(IReadOnlyCollection<string>? keys)
    {
        if (keys is null || keys.Count == 0) return new LlmContextBuild(null, [], [], [], 0);
        var wanted = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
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
        if (sb.Length == 0) return new LlmContextBuild(null, used, missing, truncated, 0);
        var text2 =
            "Research-Kontext aus dem Projekt (nur gelesen, Stand der gespeicherten Dateien). Stütze Zahlen ausschließlich auf diesen Kontext, " +
            "nenne die Quelle (Abschnitt) und sag deutlich, wenn etwas darin nicht steht. Kein Ergebnis ist eine Handelsfreigabe.\n\n" + sb.ToString().TrimEnd();
        return new LlmContextBuild(text2, used, missing, truncated, text2.Length);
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
