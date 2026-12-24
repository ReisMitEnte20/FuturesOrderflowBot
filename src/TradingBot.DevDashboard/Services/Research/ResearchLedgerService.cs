using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TradingBot.DevDashboard.Services.Research;

/// <summary>
/// Nur lesend: Forschungs-Trade-Ledger (erzeugt von research/genesis-engine/export_ledger.py) für das Dashboard.
/// Ordner: FOB_GENESIS_LEDGER → „ledger“ im GENESIS-Forschungsordner. Dateien: _index.json, &lt;STUDIE&gt;__&lt;VARIANTE&gt;.json,
/// bars/&lt;JJJJ&gt;/&lt;Tag&gt;.json (1m-Balken nur der Ledger-Tage). Keine Berechnung, keine Execution-Referenz, keine Orders.
/// Fehlende Dateien sind kein Fehler: Antworten tragen dann <c>configured=false</c> bzw. 404.
/// </summary>
public sealed partial class ResearchLedgerService
{
    private readonly GenesisResearchService? _genesis;
    private readonly string? _fixedDir;
    private readonly ConcurrentDictionary<string, (DateTime mtime, JsonObject doc)> _cache = new();

    public ResearchLedgerService(GenesisResearchService? genesis, string? ledgerDir = null) { _genesis = genesis; _fixedDir = ledgerDir; }

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,23}$")] private static partial Regex StudyRx();
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9\\-]{0,23}$")] private static partial Regex VariantRx();
    [GeneratedRegex("^\\d{4}-\\d{2}-\\d{2}$")] private static partial Regex DayRx();

    public string? Dir()
    {
        if (_fixedDir is not null) return _fixedDir;
        var env = Environment.GetEnvironmentVariable("FOB_GENESIS_LEDGER");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        var r = _genesis?.ResearchDirectory();
        return r is null ? null : Path.Combine(r, "ledger");
    }

    /// <summary>Varianten-Slug wie im Export: „/“ in der Variante wird zu „-“.</summary>
    public static string Slug(string study, string variant) => $"{study}__{variant.Replace('/', '-')}";

    public static bool ValidKey(string study, string variant) => StudyRx().IsMatch(study) && VariantRx().IsMatch(variant.Replace('/', '-'));

    private JsonObject? Load(string path)
    {
        if (!File.Exists(path)) return null;
        var mt = File.GetLastWriteTimeUtc(path);
        if (_cache.TryGetValue(path, out var c) && c.mtime == mt) return c.doc;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var doc = JsonNode.Parse(fs) as JsonObject;
        if (doc is null) return null;
        _cache[path] = (mt, doc);
        return doc;
    }

    /// <summary>Übersicht aller exportierten Varianten (+ Kandidat). Ohne Export: configured=false.</summary>
    public JsonObject Index()
    {
        var dir = Dir();
        var idx = dir is null ? null : Load(Path.Combine(dir, "_index.json"));
        if (idx is null) return new JsonObject { ["configured"] = false, ["dir"] = dir, ["items"] = new JsonArray() };
        var o = (JsonObject)idx.DeepClone();
        o["configured"] = true; o["dir"] = dir;
        return o;
    }

    /// <summary>Detail einer Variante ohne Trade-Liste (die kommt paginiert über <see cref="Trades"/>).</summary>
    public JsonObject? Variant(string study, string variant)
    {
        if (!ValidKey(study, variant)) throw new ArgumentException("Ungültige Studie/Variante.");
        var dir = Dir();
        var doc = dir is null ? null : Load(Path.Combine(dir, Slug(study, variant) + ".json"));
        if (doc is null) return null;
        var o = new JsonObject();
        foreach (var (k, v) in doc)
            if (k != "trades") o[k] = v?.DeepClone();
        o["tradeCount"] = (doc["trades"] as JsonArray)?.Count ?? 0;
        return o;
    }

    /// <summary>Trades einer Variante, optional gefiltert (Seite, Jahr, Ergebnis), paginiert.</summary>
    public JsonObject? Trades(string study, string variant, int skip, int take, string? side = null, string? year = null, string? result = null)
    {
        if (!ValidKey(study, variant)) throw new ArgumentException("Ungültige Studie/Variante.");
        var dir = Dir();
        var doc = dir is null ? null : Load(Path.Combine(dir, Slug(study, variant) + ".json"));
        if (doc?["trades"] is not JsonArray arr) return null;
        IEnumerable<JsonNode?> q = arr;
        if (side is "Long" or "Short") q = q.Where(t => (string?)t?["side"] == side);
        if (year is { Length: 4 }) q = q.Where(t => ((string?)t?["day"])?.StartsWith(year, StringComparison.Ordinal) == true);
        if (result is "win") q = q.Where(t => (double?)t?["netUsd"] > 0);
        else if (result is "loss") q = q.Where(t => (double?)t?["netUsd"] < 0);
        var list = q.ToList();
        skip = Math.Max(0, skip); take = Math.Clamp(take, 1, 5000);
        var page = new JsonArray(list.Skip(skip).Take(take).Select(t => t?.DeepClone()).ToArray());
        return new JsonObject { ["total"] = list.Count, ["skip"] = skip, ["take"] = take, ["items"] = page };
    }

    /// <summary>Netto je Trade (S1, nach Gebühren und Slippage) in Ausstiegsreihenfolge – Eingabe für Monte Carlo (Lauftyp „genesis“).
    /// runId = Ledger-Slug „STUDIE__VARIANTE“.</summary>
    public (IReadOnlyList<double>? Nets, string Scope, string? Reason) Nets(string slug)
    {
        var i = slug.IndexOf("__", StringComparison.Ordinal);
        if (i <= 0) return (null, slug, "Ungültige Ledger-Kennung (erwartet STUDIE__VARIANTE).");
        string study = slug[..i], variant = slug[(i + 2)..];
        if (!ValidKey(study, variant)) return (null, slug, "Ungültige Ledger-Kennung.");
        var dir = Dir();
        var doc = dir is null ? null : Load(Path.Combine(dir, Slug(study, variant) + ".json"));
        if (doc?["trades"] is not JsonArray arr) return (null, slug, "Für diese Variante gibt es kein Ledger (export_ledger.py).");
        var nets = arr.Where(t => t?["netUsd"] is not null)
            .OrderBy(t => (string?)t!["exitUtc"] ?? "", StringComparer.Ordinal).ThenBy(t => (int?)t!["n"] ?? 0)
            .Select(t => (double)t!["netUsd"]!).ToList();
        var block = (string?)doc["meta"]?["block"] ?? "";
        return (nets, $"Forschung {study} · {variant} · {block} · 1 MNQ · S1 (Gebühren + 1 Tick je Seite)", null);
    }

    /// <summary>1m-Balken eines Ledger-Tages (vom Export geschrieben). Nur Tage, für die ein Ledger existiert.</summary>
    /// Rohtext ohne Cache (viele Tage, je ~50 KB – nicht im Speicher halten).
    public string? Bars(string day)
    {
        if (!DayRx().IsMatch(day)) throw new ArgumentException("Tag im Format JJJJ-MM-TT.");
        var dir = Dir();
        if (dir is null) return null;
        var p = Path.Combine(dir, "bars", day[..4], day + ".json");
        if (!File.Exists(p)) return null;
        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        return sr.ReadToEnd();
    }

    /// <summary>Tage einer Variante mit Trades (für die Replay-Tagesauswahl).</summary>
    public IReadOnlyList<string> TradeDays(string study, string variant)
    {
        if (!ValidKey(study, variant)) throw new ArgumentException("Ungültige Studie/Variante.");
        var dir = Dir();
        var doc = dir is null ? null : Load(Path.Combine(dir, Slug(study, variant) + ".json"));
        if (doc?["trades"] is not JsonArray arr) return Array.Empty<string>();
        return arr.Select(t => (string?)t?["day"]).Where(d => d is not null).Select(d => d!).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList();
    }
}
