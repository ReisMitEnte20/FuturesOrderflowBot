using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TradingBot.DevDashboard.Services.DataCenter;

namespace TradingBot.DevDashboard.Services.Research;

/// <summary>
/// Nur lesend: GENESIS-Forschungsstand für das Dashboard.
/// Quellen: Experiment-Register (docs/genesis/register/EXPERIMENT_LOG.jsonl, append-only), Datenabdeckung der GENESIS-Tickdatenbank
/// (über <see cref="DataCenterService"/>, nur catalog/manifest) und die Kostenhülle G01 aus dem Studie-2-Bericht.
/// Startet keine Läufe, liest keine Parquet-Dateien, keine Execution-Referenz.
/// Forschungsordner: FOB_GENESIS_RESEARCH → Geschwisterordner der Tickdatenbank „_state\research“.
/// </summary>
public sealed class GenesisResearchService
{
    private readonly string? _repoRoot;
    private readonly DataCenterService _dc;
    private readonly string? _fixedResearchDir;

    public GenesisResearchService(string? repoRoot, DataCenterService dc, string? researchDir = null)
    { _repoRoot = repoRoot; _dc = dc; _fixedResearchDir = researchDir; }

    public sealed record Experiment(string Utc, string Study, string Strategy, string? ConfigId, string? From, string? To, string? Block,
        long? Trades, double? Net, double? Pf, double? PHolm, bool? Passed, JsonNode? Result);

    public sealed record StudyGroup(string Study, int Variants, int Passed, long Trades, double? BestNet, string? BestStrategy, string? LastUtc,
        IReadOnlyList<Experiment> Experiments, string? Protocol, string? ResultDoc, string? BestConfig = null);

    public sealed record YearCoverage(string Year, int Complete, int Partial, int Closed, int Other, long Trades);

    public sealed record Coverage(bool Configured, string? Root, int Days, int CompleteDays, long Trades, long Bytes, IReadOnlyList<YearCoverage> Years);

    public sealed record HorizonStat(string Segment, string Horizon, int Seconds, double Mean, double Median, double? Q75, double? Q90, bool Blocked, long N);

    public sealed record CostEnvelope(double CostRoundTurnTicks, double BlockFactor, IReadOnlyList<HorizonStat> Horizons, string Source);

    public sealed record Blocks(string Dev, string Val, string Final, string Cmp, string Fwd);

    public sealed record View(int RegisterEntries, int Survivors, IReadOnlyList<StudyGroup> Studies, Coverage Coverage, CostEnvelope? Cost,
        Blocks Blocks, string? Note);

    /// <summary>Forschungsordner (FOB_GENESIS_RESEARCH bzw. „_state\research“ neben der Tickdatenbank), ohne Scan.</summary>
    public string? ResearchDirectory() => ResearchDir(_dc.GenesisRoot());

    private string? ResearchDir(string? tickRoot)
    {
        if (_fixedResearchDir is not null) return _fixedResearchDir;
        var env = Environment.GetEnvironmentVariable("FOB_GENESIS_RESEARCH");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        var parent = tickRoot is null ? null : Directory.GetParent(Path.GetFullPath(tickRoot))?.FullName;
        return parent is null ? null : Path.Combine(parent, "_state", "research");
    }

    private static double? D(JsonNode? n, string k) => n?[k] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;
    private static long? L(JsonNode? n, string k) => n?[k] is JsonValue v && v.TryGetValue<long>(out var l) ? l : (D(n, k) is { } d ? (long)d : null);
    private static bool? B(JsonNode? n, string k) => n?[k] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;
    private static string? S(JsonNode? n, string k) => n?[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>Trades je Registerzeile: „trades“, ab Studie 34 teils „n“. Fehlt beides, bleibt es leer (nie geschätzt).</summary>
    public static long? TradesOf(JsonNode? res) => L(res, "trades") ?? L(res, "n");

    /// <summary>Netto (USD) je Registerzeile: „net“, ab Studie 40 „netUsd“; Studien 35–37 speichern nur „meanDayUsd“ über „days“
    /// Handelstage – dann ist das Netto genau deren Produkt (reine Umrechnung der Registerwerte, keine Hochrechnung).</summary>
    public static double? NetOf(JsonNode? res) =>
        D(res, "net") ?? D(res, "netUsd") ?? (D(res, "meanDayUsd") is { } m && D(res, "days") is { } d ? Math.Round(m * d, 2) : null);

    /// <summary>Liest das Register zeilenweise (Datei bleibt klein; defekte Zeilen werden übersprungen, nie repariert).</summary>
    public IReadOnlyList<Experiment> ReadRegister()
    {
        var list = new List<Experiment>();
        if (_repoRoot is null) return list;
        var p = Path.Combine(_repoRoot, "docs", "genesis", "register", "EXPERIMENT_LOG.jsonl");
        if (!File.Exists(p)) return list;
        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        string? line;
        while ((line = sr.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            JsonNode? n;
            try { n = JsonNode.Parse(Tolerant(line)); } catch (JsonException) { continue; }
            if (n is null) continue;
            var strategy = S(n, "strategy") ?? "?";
            var res = n["result"];
            var passed = B(res, "pass") ?? B(res, "passP1") ?? B(res, "passed");
            list.Add(new Experiment(S(n, "utc") ?? "", StudyOf(strategy), strategy, S(n, "configId"), S(n, "from"), S(n, "to"), S(n, "block"),
                TradesOf(res), NetOf(res), D(res, "pf"), D(res, "pHolm"), passed, res?.DeepClone()));
        }
        return list;
    }

    /// <summary>Studie = Präfix bis zum ersten „/“ (z. B. „PULSE/RETEST/T1D0“ → „PULSE“, „STUDY2/G05/OVR“ → „STUDY2“).
    /// Ab Studie 34 heißen Strategien „S34-…“; sie gehören zu „STUDY34“, damit Protokoll und Ergebnis gefunden werden.</summary>
    public static string StudyOf(string strategy)
    {
        var i = strategy.IndexOf('/');
        if (i > 0) return strategy[..i];
        var m = ShortStudy.Match(strategy);
        return m.Success ? "STUDY" + int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) : strategy;
    }

    private static readonly Regex ShortStudy = new(@"^S([0-9]{1,4})-", RegexOptions.CultureInvariant);

    private (string? protocol, string? result) Docs(string study)
    {
        if (_repoRoot is null) return (null, null);
        var dir = Path.Combine(_repoRoot, "docs", "genesis");
        string? Find(string pattern) => Directory.Exists(dir) ? Directory.GetFiles(dir, pattern).Select(Path.GetFileName).OrderBy(x => x).LastOrDefault() : null;
        if (study == "PULSE") return (Find("PULSE_GLOBAL_SPEC.md"), Find("PULSE_P1_ERGEBNIS*.md"));
        // „STUDY7“, „STUDY22B“, „TRAIL1720“: nur ASCII-Buchstaben/-Ziffern, damit der Name weder Suchmuster noch Pfad werden kann.
        if (study.Length == 0 || !study.All(char.IsAsciiLetterOrDigit)) return (null, null);
        var key = study.StartsWith("STUDY", StringComparison.Ordinal) && int.TryParse(study[5..], out var k) ? $"STUDY{k}" : study;
        return (Find($"{key}_PROTOKOLL.md"), Find($"{key}_ERGEBNIS*.md"));
    }

    /// <summary>Strategie + Konfiguration, deren Prüfblock (alles außer DEV, z. B. Y2019/Y2020, später VAL) durchgefallen ist.
    /// Ein DEV-Pass solcher Zeilen ist widerlegt und zählt nicht als bestanden – Studie 35: „DEV-Gate bestanden, Test 2019/2020
    /// nicht bestanden … nicht bestätigt. Kein Kandidat.“ (STUDY35_ERGEBNIS.md).</summary>
    public static HashSet<(string Strategy, string? ConfigId)> Refuted(IEnumerable<Experiment> reg) =>
        reg.Where(e => e.Block is { Length: > 0 } b && b != "DEV" && (e.Passed == false || B(e.Result, "verdictPooled") == false))
           .Select(e => (e.Strategy, e.ConfigId)).ToHashSet();

    public View Get(DateTimeOffset now)
    {
        var reg = ReadRegister();
        var refuted = Refuted(reg);
        bool Survives(Experiment e) => e.Passed == true && !refuted.Contains((e.Strategy, e.ConfigId));
        var studies = reg.GroupBy(e => e.Study).Select(g =>
        {
            var exps = g.ToList();
            // Die Oberfläche zeigt „bestes Netto (DEV)“: nur Einträge des Entwicklungsblocks zählen. Robustheits-/Stressjahre
            // (Y2019/Y2020) sind Prüfblöcke und dürfen nicht als bestes Ergebnis erscheinen (Audit 2026-12-25).
            var best = exps.Where(e => e.Net is not null && e.Block == "DEV").OrderByDescending(e => e.Net).FirstOrDefault();
            var (proto, resDoc) = Docs(g.Key);
            return new StudyGroup(g.Key, exps.Count, exps.Count(Survives), exps.Sum(e => e.Trades ?? 0), best?.Net, best?.Strategy,
                exps.Max(e => e.Utc), exps, proto, resDoc, best?.ConfigId);
        }).OrderBy(s => s.LastUtc, StringComparer.Ordinal).ToList();

        var dv = _dc.Get(now, DataCenterService.SourceGenesis);
        var years = dv.Days.GroupBy(d => d.Day[..4]).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new YearCoverage(g.Key,
            g.Count(d => DataCenterService.IsComplete(d.Status)), g.Count(d => d.Status == "PARTIAL"), g.Count(d => d.Status == "MARKET_CLOSED"),
            g.Count(d => !DataCenterService.IsComplete(d.Status) && d.Status is not ("PARTIAL" or "MARKET_CLOSED")), g.Sum(d => d.Trades ?? 0))).ToList();
        var cov = new Coverage(dv.Configured, dv.Root, dv.Days.Count, dv.CompleteDays, dv.TotalTrades, dv.TotalBytes, years);

        CostEnvelope? cost = null;
        var rdir = ResearchDir(dv.Root);
        if (rdir is not null)
        {
            var p = Path.Combine(rdir, "study2", "study2_report_DEV.json");
            try
            {
                if (File.Exists(p))
                {
                    using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    // Python schreibt „Infinity“/„NaN“ – für die Kostenhülle irrelevant, aber der Parser muss sie tolerieren.
                    var text = Tolerant(new StreamReader(fs).ReadToEnd());
                    var g01 = JsonNode.Parse(text)?["G01"];
                    if (g01?["horizons"] is JsonObject hz)
                    {
                        var hs = hz.Select(kv =>
                        {
                            var parts = kv.Key.Split('|');
                            var h = parts.Length > 1 ? parts[1] : kv.Key;
                            return new HorizonStat(parts[0], h, Seconds(h), D(kv.Value, "mean") ?? 0, D(kv.Value, "median") ?? 0, D(kv.Value, "q75"), D(kv.Value, "q90"),
                                B(kv.Value, "blocked") ?? false, L(kv.Value, "n") ?? 0);
                        }).OrderBy(h => h.Segment, StringComparer.Ordinal).ThenBy(h => h.Seconds).ToList();
                        cost = new CostEnvelope(D(g01, "C_RT_ticks") ?? 0, 3, hs, "Studie 2 / G01 (DEV)");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { cost = null; }
        }

        return new View(reg.Count, reg.Count(Survives), studies, cov, cost,
            new Blocks("2021-01-01 – 2024-06-30", "2. Hj. 2024", "2025 (einmalig)", "2026", "ab 2026-12-14"),
            _repoRoot is null ? "Repo-Wurzel nicht gefunden – Register nicht lesbar." : null);
    }

    /// <summary>Python-JSON kann Infinity/NaN enthalten (z. B. PF ohne Verlusttrade) – als null lesen statt die Zeile zu verlieren.</summary>
    public static string Tolerant(string json) => json.Replace("-Infinity", "null").Replace("Infinity", "null").Replace("NaN", "null");

    public static int Seconds(string h) =>
        h.EndsWith('s') && int.TryParse(h[..^1], out var s) ? s :
        h.EndsWith('m') && int.TryParse(h[..^1], out var m) ? m * 60 :
        h.EndsWith('h') && int.TryParse(h[..^1], out var hh) ? hh * 3600 : 0;
}
