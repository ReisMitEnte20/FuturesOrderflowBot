using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using TradingBot.Alpha;

namespace TradingBot.DevDashboard.Services.Alpha;

// PROJECT ALPHA – „Research Lab“ (nur lesen). Liest den Forschungsordner (AlphaHome: runs/, control/, alpha.db, data/v1/candles/days.json)
// und die Repo-Dateien (research/alpha, config/propfirms). Startet keine Prozesse, schreibt nichts, keine Orders, keine Execution-Referenz.
// Fehlt der Forschungsordner oder eine Datei, liefern alle Methoden eine leere, wohlgeformte Antwort mit deutschem Hinweis (frischer Clone).

public sealed record AlphaCountItem(string Key, int Count);
public sealed record AlphaRegistryInfo(bool Exists, int Experiments, List<AlphaCountItem> PerStudy, string? Error);
public sealed record AlphaStudyInfo(string Id, string Title, bool Expected, bool HasReport, bool HasPrereg, string? Verdict, List<string> Summary, int? Total, int? Done,
    string? CreatedUtc, int Candidates, string? RegistryStatus, int RegistryTrials, bool Stopped, JsonNode? Prereg);
public sealed record AlphaUnusedDay(string Session, string Day, string? Reason, string? Coverage);
public sealed record AlphaDataInfo(bool Exists, string? Hint, string? Version, int Sessions, int Days, int London, int NewYork, string? First, string? Last,
    List<string> GapDays, List<AlphaUnusedDay> Unused, int FootprintFiles, string? SourceNote, string? Created, int JobsSeen, int DuplicatesDropped, double? MinCoverage,
    string Source, List<string> Missing);
public sealed record AlphaOverview(string Home, bool HomeExists, string? Hint, double? FreeGb, string? RepoRoot, JsonNode? Repro, JsonNode? Bench, JsonNode? Status,
    AlphaRegistryInfo Registry, List<AlphaStudyInfo> Studies, AlphaDataInfo Data, List<string> Notes);
public sealed record AlphaStudyDetail(string Id, bool Exists, string? Hint, JsonNode? Prereg, JsonNode? Report);

public sealed record AlphaExperimentQuery(string? Study = null, string? Family = null, string? Direction = null, string? Sessions = null, int? Contracts = null,
    int? Slip = null, string? Lucid = null, int? MinTrades = null, string? Q = null, string? Sort = null, bool Desc = true, int Page = 1, int PageSize = 50);
public sealed record AlphaExperimentRow(string Hash, string Study, string Family, string Label, string Direction, string Sessions, int Contracts, int Slip, int Trades,
    double Net, double? Pf, double WinRate, double Expectancy, double MaxDd, double AvgR, double NetLong, double NetShort, double NetNoBest5, double NetNoBestDay,
    int? Pass30, int? Pass60, int? Lost60, int? FairPass60, int? FairN, int? Payouts, string? Lucid, int? PositiveMonths, int? Months, string Badge, string? CandidateOf, bool HasFull);
public sealed record AlphaFacets(List<string> Studies, List<string> Families, List<string> Directions, List<string> Sessions, List<int> Contracts, List<int> Slips, List<string> Lucid);
public sealed record AlphaExperimentPage(bool Exists, string? Hint, int Total, int Page, int PageSize, string Sort, bool Desc, List<AlphaExperimentRow> Rows, AlphaFacets Facets);

public sealed record AlphaPaper(string Id, string Title, List<string> Authors, int? Year, string? Doi, string? SsrnId, string? ArxivId, string? Url, string? Venue,
    string? Status, List<string> Topics, string? SourceApi, int? CitationCount, bool Assessed, string? Category);
public sealed record AlphaPaperQuery(string? Q = null, string? Topic = null, string? Status = null, string? Category = null, bool? Assessed = null,
    int? YearFrom = null, int? YearTo = null, string? Sort = null, int Page = 1, int PageSize = 50);
public sealed record AlphaPaperPage(bool Exists, string? Hint, int Total, int Page, int PageSize, List<AlphaPaper> Rows, List<AlphaCountItem> Topics,
    List<AlphaCountItem> Statuses, List<AlphaCountItem> Categories, int LibraryCount, int AssessedCount);
public sealed record AlphaMechanism(string Id, string Name, string? Description, List<string> SupportingPaperIds, List<string> ContradictingPaperIds, string Testable,
    string? RequiredData, string? Hypothesis, int? Priority, string TestStatus, bool InAlpha004);
public sealed record AlphaMechanismList(bool Exists, string? Hint, bool Alpha004Report, List<AlphaMechanism> Rows);
public sealed record AlphaAssessmentDetail(bool Exists, string? Hint, JsonNode? Assessment, AlphaPaper? Paper, List<AlphaMechanism> Mechanisms);
public sealed record AlphaStrategies(bool Exists, string? Hint, JsonNode? Strategies, JsonNode? Gaps, List<AlphaCountItem> StatusCounts, List<AlphaCountItem> Families);
public sealed record AlphaPropFirm(string File, bool Exists, string? Name, string? SourceUrl, string? SourceDate, JsonNode? Rules);
public sealed record AlphaStarter(string Name, bool Exists, string Purpose);
public sealed record AlphaControlInfo(bool Exists, string? Hint, JsonNode? Status, double? StatusAgeSeconds, bool PauseRequested, bool StopRequested, double? FreeGb,
    List<AlphaStarter> Starters, List<string> Commands, List<AlphaCountItem> TrialsPerStudy, JsonNode? Bench);
public sealed record AlphaOption(string Key, string Label);
public sealed record AlphaSpecSchema(JsonNode Defaults, string Engine, string SimModel, List<AlphaOption> Strategies, List<AlphaOption> Sessions, List<AlphaOption> Directions,
    List<AlphaOption> StopKinds, List<AlphaOption> TargetKinds, List<AlphaOption> Sizing, List<AlphaOption> Lucid, List<string> Notes);
public sealed record AlphaForward(string Cutoff, bool Exists, string? Folder, int Files, string Note, List<string> Rules);

public sealed partial class AlphaLabService
{
    /// <summary>Registrierte bzw. angekündigte Studien – fehlende werden als „noch kein Bericht“ gezeigt.</summary>
    public static readonly string[] ExpectedStudies = { "ALPHA-001", "ALPHA-002", "ALPHA-003", "ALPHA-004", "ALPHA-006", "ALPHA-007", "ALPHA-008" };
    private static readonly Regex StudyId = new("^ALPHA-[0-9]{3}$", RegexOptions.Compiled);
    private static readonly Regex HashRx = new("^[0-9a-f]{20}$", RegexOptions.Compiled);
    private static readonly Regex UrlRx = new(@"https?://[^\s,;)]+", RegexOptions.Compiled);
    private static readonly Regex DateRx = new(@"\b(20[0-9]{2}-[0-9]{2}-[0-9]{2})\b", RegexOptions.Compiled);
    /// <summary>Letzter Tag der Forschungshistorie; alles danach ist Vorwärtsdaten (nie in der Optimierung).</summary>
    public const string ResearchCutoff = "2026-11-24";

    private static readonly Dictionary<string, string> SortColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        ["net"] = "net", ["pf"] = "pf", ["trades"] = "trades", ["maxdd"] = "maxdd", ["winrate"] = "winrate", ["avgr"] = "avg_r", ["expectancy"] = "expectancy",
        ["nobest5"] = "nobest5", ["nobestday"] = "nobestday", ["netlong"] = "net_long", ["netshort"] = "net_short", ["pass60"] = "pass60", ["fairpass60"] = "fair_pass60",
        ["created"] = "created", ["label"] = "label", ["study"] = "study", ["family"] = "family", ["hash"] = "hash", ["contracts"] = "contracts",
    };

    private readonly ConcurrentDictionary<string, (DateTime T, long L, object V)> _cache = new();
    private readonly ConcurrentDictionary<string, (int Pos, int Months)> _months = new();

    public string Home { get; }
    public string? RepoRoot { get; }

    public AlphaLabService(string home, string? repoRoot)
    {
        Home = home;
        RepoRoot = repoRoot;
    }

    private bool HomeExists => Directory.Exists(Home);
    private string HomeHint => $"Forschungsordner {Home} nicht gefunden. PROJECT ALPHA ist lokal: FOB_ALPHA_HOME setzen oder %APPDATA%\\FOB\\alpha-local.json anlegen und START-ALPHA-RESEARCH.cmd ausführen.";
    private string? Repo(params string[] parts) => RepoRoot is null ? null : Path.Combine(new[] { RepoRoot }.Concat(parts).ToArray());

    // ------------------------------------------------------------------ Datei-Cache (Pfad + Änderungszeit + Länge)

    private T? Cached<T>(string? path, Func<string, T> load) where T : class
    {
        if (path is null) return null;
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists) return null;
            if (_cache.TryGetValue(path, out var c) && c.T == fi.LastWriteTimeUtc && c.L == fi.Length && c.V is T t) return t;
            var v = load(path);
            _cache[path] = (fi.LastWriteTimeUtc, fi.Length, v);
            return v;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { return null; }
    }

    private JsonNode? Json(string? path) => Cached(path, p =>
    {
        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonNode.Parse(fs, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true }) ?? throw new JsonException("leer");
    });

    private string? Text(string? path) => Cached(path, p =>
    {
        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8);
        return sr.ReadToEnd();
    });

    /// <summary>JSONL zeilenweise (gestreamt) lesen; defekte Zeilen werden übersprungen.</summary>
    private List<JsonNode>? Jsonl(string? path) => Cached(path, p =>
    {
        var list = new List<JsonNode>();
        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8);
        string? line;
        while ((line = sr.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try { if (JsonNode.Parse(line) is { } n) list.Add(n); }
            catch (JsonException) { /* defekte Zeile überspringen */ }
        }
        return list;
    });

    private static string? S(JsonNode? n, string key) => n is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is JsonValue jv
        ? (jv.TryGetValue<string>(out var s) ? s : jv.ToJsonString()) : null;
    private static int? I(JsonNode? n, string key) => n is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is JsonValue jv
        ? (jv.TryGetValue<int>(out var i) ? i : jv.TryGetValue<double>(out var d) ? (int)d : null) : null;
    private static bool B(JsonNode? n, string key) => n is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is JsonValue jv && jv.TryGetValue<bool>(out var b) && b;
    private static List<string> Strs(JsonNode? n, string key) => n is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is JsonArray a
        ? a.Select(x => x is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : x?.ToJsonString() ?? "").Where(s => s.Length > 0).ToList() : new();

    private static double? FreeGbOf(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(root)) return null;
            var d = new DriveInfo(root);
            return d.IsReady ? Math.Round(d.AvailableFreeSpace / 1e9, 1) : null;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    // ------------------------------------------------------------------ SQLite (nur lesend)

    private SqliteConnection? OpenDb()
    {
        var db = AlphaHome.Db(Home);
        if (!File.Exists(db)) return null;
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        c.Open();
        return c;
    }

    public AlphaRegistryInfo Registry()
    {
        try
        {
            using var c = OpenDb();
            if (c is null) return new(false, 0, new(), HomeExists ? $"Registry {AlphaHome.Db(Home)} fehlt – noch keine Studie gerechnet." : HomeHint);
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT study, COUNT(*) FROM experiments GROUP BY study ORDER BY study";
            using var r = cmd.ExecuteReader();
            var list = new List<AlphaCountItem>();
            while (r.Read()) list.Add(new(r.GetString(0), r.GetInt32(1)));
            return new(true, list.Sum(x => x.Count), list, null);
        }
        catch (SqliteException ex) { return new(false, 0, new(), $"Registry nicht lesbar: {ex.Message}"); }
    }

    private Dictionary<string, (string Title, string Status)> RegistryStudies()
    {
        var res = new Dictionary<string, (string, string)>();
        try
        {
            using var c = OpenDb();
            if (c is null) return res;
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT id, title, status FROM studies";
            using var r = cmd.ExecuteReader();
            while (r.Read()) res[r.GetString(0)] = (r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2));
        }
        catch (SqliteException) { /* ältere oder leere Registry */ }
        return res;
    }

    // ------------------------------------------------------------------ Übersicht + Studien

    private JsonNode? Report(string id) => Json(Path.Combine(AlphaHome.Runs(Home), id, "report.json"));
    private JsonNode? Prereg(string id) => Json(Path.Combine(AlphaHome.Runs(Home), id, "prereg.json"));

    private List<string> StudyIds()
    {
        var ids = new SortedSet<string>(ExpectedStudies, StringComparer.Ordinal);
        try
        {
            var runs = AlphaHome.Runs(Home);
            if (Directory.Exists(runs))
                foreach (var d in Directory.EnumerateDirectories(runs))
                    if (StudyId.IsMatch(Path.GetFileName(d))) ids.Add(Path.GetFileName(d));
        }
        catch (IOException) { }
        return ids.ToList();
    }

    public List<AlphaStudyInfo> Studies()
    {
        var reg = Registry();
        var regStudies = RegistryStudies();
        var res = new List<AlphaStudyInfo>();
        foreach (var id in StudyIds())
        {
            var rep = Report(id);
            var pre = rep?["Prereg"] ?? Prereg(id);
            regStudies.TryGetValue(id, out var rs);
            var title = S(rep, "Title") ?? S(pre, "Title") ?? (string.IsNullOrEmpty(rs.Title) ? id : rs.Title);
            int cands = rep?["Candidates"] is JsonArray ca ? ca.Count : 0;
            res.Add(new AlphaStudyInfo(id, title, ExpectedStudies.Contains(id), rep is not null, pre is not null, S(rep, "Verdict"), Strs(rep, "Summary"), I(rep, "Total"),
                I(rep, "Done"), S(rep, "CreatedUtc"), cands, rs.Status is { Length: > 0 } ? rs.Status : null, reg.PerStudy.FirstOrDefault(x => x.Key == id)?.Count ?? 0,
                B(rep, "Stopped"), pre));
        }
        return res;
    }

    public AlphaStudyDetail Study(string id)
    {
        id = (id ?? "").ToUpperInvariant();
        if (!StudyId.IsMatch(id)) return new(id, false, "Ungültige Studien-ID (erwartet ALPHA-000).", null, null);
        if (!HomeExists) return new(id, false, HomeHint, null, null);
        var rep = Report(id);
        var pre = Prereg(id);
        string? hint = rep is null
            ? pre is null ? $"Für {id} liegt noch kein Bericht vor (runs\\{id}\\report.json fehlt) – Studie noch nicht gerechnet oder läuft gerade." : $"{id} ist registriert, der Bericht fehlt noch (Studie läuft oder wurde angehalten)."
            : null;
        return new(id, rep is not null, hint, pre, rep);
    }

    public AlphaOverview Overview()
    {
        bool exists = HomeExists;
        var runs = AlphaHome.Runs(Home);
        var repro = Json(Path.Combine(runs, "repro-latest.json"));
        var bench = Json(Path.Combine(runs, "bench-latest.json"));
        var status = Json(Path.Combine(AlphaHome.Control(Home), "status.json"));
        var studies = Studies();
        var data = DataQuality();
        var notes = new List<string>
        {
            $"Alle {(data.Sessions > 0 ? data.Sessions.ToString(CultureInfo.InvariantCulture) : "448")} Sessions sind Forschungshistorie – es gibt kein unberührtes Holdout.",
            "Keine Strategie ist zum Handel freigegeben. Ranglisten und Kandidaten sind Forschungsbefunde, keine Empfehlung.",
            "Alle Ergebnisse sind Simulationen auf 1m-Kerzen + 1m-Footprint (Reihenfolge innerhalb der Minute unbekannt; Stop vor Ziel bei Mehrdeutigkeit).",
            $"Vorwärtsdaten nach dem {De(ResearchCutoff)} sind von jeder Optimierung ausgeschlossen.",
        };
        if (repro is not null && repro["AllOk"] is JsonValue ok && ok.TryGetValue<bool>(out var allOk) && !allOk)
            notes.Insert(0, "REPRODUKTION ABWEICHEND – neue Forschungsergebnisse sind nicht freigegeben, bis die Referenz wieder exakt reproduziert wird.");
        return new AlphaOverview(Home, exists, exists ? null : HomeHint, exists ? FreeGbOf(Home) : null, RepoRoot, repro, bench, status, Registry(), studies, data, notes);
    }

    private static string De(string iso) => iso.Length >= 10 ? $"{iso[8..10]}.{iso[5..7]}.{iso[..4]}" : iso;

    // ------------------------------------------------------------------ Optimizer / Steuerung (nur anzeigen)

    public AlphaControlInfo Control()
    {
        var ctl = AlphaHome.Control(Home);
        var statusPath = Path.Combine(ctl, "status.json");
        var status = Json(statusPath);
        double? age = null;
        try { if (File.Exists(statusPath)) age = Math.Round((DateTime.UtcNow - File.GetLastWriteTimeUtc(statusPath)).TotalSeconds); } catch (IOException) { }
        var starters = new (string Name, string Purpose)[]
        {
            ("START-ALPHA-RESEARCH.cmd", "Referenz reproduzieren, danach alle registrierten Studien rechnen (fortsetzbar)."),
            ("START-ALPHA-OPTIMIZER.cmd", "Breite Suche (Optimizer-Studie) rechnen; fertige Versuche werden übersprungen."),
            ("PAUSE-ALPHA-RESEARCH.cmd", "Laufende Studie nach dem aktuellen Block anhalten (PAUSE-Datei)."),
            ("RESUME-ALPHA-RESEARCH.cmd", "Pause aufheben (PAUSE-Datei entfernen)."),
        }.Select(s => new AlphaStarter(s.Name, RepoRoot is not null && File.Exists(Path.Combine(RepoRoot, s.Name)), s.Purpose)).ToList();
        var commands = new List<string>
        {
            "dotnet run --project src\\TradingBot.AlphaLab -c Release -- repro",
            "dotnet run --project src\\TradingBot.AlphaLab -c Release -- study all",
            "dotnet run --project src\\TradingBot.AlphaLab -c Release -- study ALPHA-008 --threads 8 --priority idle",
            "dotnet run --project src\\TradingBot.AlphaLab -c Release -- bench",
            "dotnet run --project src\\TradingBot.AlphaLab -c Release -- status",
        };
        return new AlphaControlInfo(Directory.Exists(ctl), HomeExists ? (status is null ? "Keine status.json – derzeit läuft bzw. lief keine Studie in diesem Forschungsordner." : null) : HomeHint,
            status, age, File.Exists(Path.Combine(ctl, "PAUSE")), File.Exists(Path.Combine(ctl, "STOP")), HomeExists ? FreeGbOf(Home) : null, starters, commands,
            Registry().PerStudy, Json(Path.Combine(AlphaHome.Runs(Home), "bench-latest.json")));
    }

    // ------------------------------------------------------------------ Registry: Leaderboard / Versuche

    private Dictionary<string, string> CandidateHashes()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var id in StudyIds())
            if (Report(id)?["Candidates"] is JsonArray a)
                foreach (var c in a)
                    if (S(c, "Hash") is { } h) map.TryAdd(h, $"{id} · {S(c, "Group")}");
        return map;
    }

    /// <summary>Originalregel = Strukturstop, Ziel 2R, beide Sessions/Richtungen, ohne BE/Zeitlimit/Tageslimit/R1 (Größe, Slippage und Lucid-Produkt beliebig).</summary>
    public static bool IsReference(string specJson)
    {
        try
        {
            var s = AlphaSpec.FromJson(specJson);
            return s.Stop.Kind == "structural" && s.Target.Kind == "r" && s.Target.Value == 2m && s.StopLong is null && s.StopShort is null && s.TargetLong is null
                   && s.TargetShort is null && s.BreakEvenR is null && s.TimeLimitBars is null && s.MaxTradesPerDay is null && s.Sizing is null
                   && s.Sessions == "both" && s.Direction == "both";
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { return false; }
    }

    public AlphaExperimentPage Experiments(AlphaExperimentQuery q)
    {
        int page = Math.Max(1, q.Page), size = Math.Clamp(q.PageSize, 1, 500);
        var sortKey = q.Sort is not null && SortColumns.ContainsKey(q.Sort) ? q.Sort.ToLowerInvariant() : "net";
        var empty = new AlphaFacets(new(), new(), new(), new(), new(), new(), new());
        try
        {
            using var c = OpenDb();
            if (c is null) return new(false, HomeExists ? "Noch keine Registry (alpha.db) – zuerst START-ALPHA-RESEARCH.cmd ausführen." : HomeHint, 0, page, size, sortKey, q.Desc, new(), empty);
            var where = new List<string>();
            using var cmd = c.CreateCommand();
            void Eq(string col, string name, object? v) { if (v is null || v is string { Length: 0 }) return; where.Add($"{col} = {name}"); cmd.Parameters.AddWithValue(name, v); }
            Eq("study", "$study", q.Study); Eq("family", "$family", q.Family); Eq("direction", "$dir", q.Direction); Eq("sessions", "$sess", q.Sessions);
            Eq("contracts", "$qty", q.Contracts); Eq("slip", "$slip", q.Slip);
            if (q.MinTrades is { } mt) { where.Add("trades >= $mt"); cmd.Parameters.AddWithValue("$mt", mt); }
            if (!string.IsNullOrWhiteSpace(q.Lucid))
            {
                if (q.Lucid == "none") where.Add("json_extract(spec,'$.Lucid') IS NULL");
                else { where.Add("json_extract(spec,'$.Lucid') = $lucid"); cmd.Parameters.AddWithValue("$lucid", q.Lucid); }
            }
            if (!string.IsNullOrWhiteSpace(q.Q)) { where.Add("(label LIKE $q OR hash LIKE $q)"); cmd.Parameters.AddWithValue("$q", $"%{q.Q.Trim()}%"); }
            string w = where.Count == 0 ? "" : " WHERE " + string.Join(" AND ", where);
            var col = SortColumns[sortKey];
            string dir = q.Desc ? "DESC" : "ASC";

            cmd.CommandText = $"SELECT COUNT(*) FROM experiments{w}";
            int total = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);

            cmd.CommandText = $@"SELECT hash,study,family,label,direction,sessions,contracts,slip,trades,net,pf,winrate,expectancy,maxdd,avg_r,net_long,net_short,nobest5,nobestday,
                pass30,pass60,lost60,fair_pass60,fair_n,payouts,spec,(full IS NOT NULL) FROM experiments{w} ORDER BY ({col} IS NULL), {col} {dir}, hash LIMIT $lim OFFSET $off";
            cmd.Parameters.AddWithValue("$lim", size);
            cmd.Parameters.AddWithValue("$off", (page - 1) * size);
            var cands = CandidateHashes();
            var rows = new List<AlphaExperimentRow>();
            using (var r = cmd.ExecuteReader())
            {
                int? N(int k) => r.IsDBNull(k) ? null : r.GetInt32(k);
                double D(int k) => r.IsDBNull(k) ? 0 : r.GetDouble(k);
                string T(int k) => r.IsDBNull(k) ? "" : r.GetString(k);
                while (r.Read())
                {
                    var hash = r.GetString(0);
                    var spec = T(25);
                    string? lucid = null;
                    try { using var sd = JsonDocument.Parse(spec.Length > 0 ? spec : "{}"); if (sd.RootElement.TryGetProperty("Lucid", out var lu) && lu.ValueKind == JsonValueKind.String) lucid = lu.GetString(); }
                    catch (JsonException) { }
                    cands.TryGetValue(hash, out var candOf);
                    string badge = candOf is not null ? "candidate" : IsReference(spec) ? "reference" : "trial";
                    rows.Add(new AlphaExperimentRow(hash, T(1), T(2), T(3), T(4), T(5), r.IsDBNull(6) ? 0 : r.GetInt32(6), r.IsDBNull(7) ? 0 : r.GetInt32(7), r.IsDBNull(8) ? 0 : r.GetInt32(8),
                        D(9), r.IsDBNull(10) ? null : r.GetDouble(10), D(11), D(12), D(13), D(14), D(15), D(16), D(17), D(18), N(19), N(20), N(21), N(22), N(23), N(24),
                        lucid, null, null, badge, candOf, !r.IsDBNull(26) && r.GetInt64(26) == 1));
                }
            }
            // Positive Monate stehen nur im vollständigen Ergebnis: nur für die angezeigte Seite entpacken (je Hash gecacht, Hash = unveränderliches Ergebnis).
            for (int i = 0; i < rows.Count; i++)
            {
                if (!rows[i].HasFull) continue;
                if (!_months.TryGetValue(rows[i].Hash, out var pm) && FullJson(c, rows[i].Hash) is { } full)
                {
                    try
                    {
                        using var fd = JsonDocument.Parse(full);
                        if (fd.RootElement.TryGetProperty("Robust", out var rb) && rb.TryGetProperty("PositiveMonths", out var p) && rb.TryGetProperty("Months", out var m))
                            _months[rows[i].Hash] = pm = (p.GetInt32(), m.GetInt32());
                    }
                    catch (JsonException) { }
                }
                if (pm != default) rows[i] = rows[i] with { PositiveMonths = pm.Pos, Months = pm.Months };
            }
            return new(true, null, total, page, size, sortKey, q.Desc, rows, Facets(c));
        }
        catch (SqliteException ex) { return new(false, $"Registry nicht lesbar: {ex.Message}", 0, page, size, sortKey, q.Desc, new(), empty); }
    }

    private static AlphaFacets Facets(SqliteConnection c)
    {
        List<string> Str(string sql)
        {
            using var cmd = c.CreateCommand(); cmd.CommandText = sql;
            using var r = cmd.ExecuteReader(); var l = new List<string>();
            while (r.Read()) if (!r.IsDBNull(0)) l.Add(r.GetValue(0).ToString()!);
            return l;
        }
        return new AlphaFacets(Str("SELECT DISTINCT study FROM experiments ORDER BY 1"), Str("SELECT DISTINCT family FROM experiments ORDER BY 1"),
            Str("SELECT DISTINCT direction FROM experiments ORDER BY 1"), Str("SELECT DISTINCT sessions FROM experiments ORDER BY 1"),
            Str("SELECT DISTINCT contracts FROM experiments ORDER BY 1").Select(int.Parse).ToList(), Str("SELECT DISTINCT slip FROM experiments ORDER BY 1").Select(int.Parse).ToList(),
            Str("SELECT DISTINCT json_extract(spec,'$.Lucid') FROM experiments WHERE json_extract(spec,'$.Lucid') IS NOT NULL ORDER BY 1"));
    }

    private static string? FullJson(SqliteConnection c, string hash)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT full FROM experiments WHERE hash=$h";
        cmd.Parameters.AddWithValue("$h", hash);
        if (cmd.ExecuteScalar() is not byte[] b) return null;
        using var gz = new GZipStream(new MemoryStream(b), CompressionMode.Decompress);
        using var sr = new StreamReader(gz, Encoding.UTF8);
        return sr.ReadToEnd();
    }

    /// <summary>Vollständiges Ergebnis eines Versuchs (gzip-JSON aus der Registry, unverändert) oder null.</summary>
    public string? Experiment(string hash)
    {
        if (string.IsNullOrEmpty(hash) || !HashRx.IsMatch(hash)) return null;
        try
        {
            using var c = OpenDb();
            return c is null ? null : FullJson(c, hash);
        }
        catch (Exception ex) when (ex is SqliteException or InvalidDataException or IOException) { return null; }
    }

    // ------------------------------------------------------------------ Paper Library

    private sealed record PaperIndex(List<AlphaPaper> Papers, Dictionary<string, JsonNode> Assessments);

    private PaperIndex Papers()
    {
        var lib = Jsonl(Repo("research", "alpha", "papers", "library.jsonl")) ?? new();
        var ass = Jsonl(Repo("research", "alpha", "papers", "assessments.jsonl")) ?? new();
        var amap = new Dictionary<string, JsonNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in ass) if (S(a, "id") is { } id) amap[id] = a;
        var papers = lib.Select(p =>
        {
            var id = S(p, "id") ?? "";
            amap.TryGetValue(id, out var a);
            return new AlphaPaper(id, S(p, "title") ?? "", Strs(p, "authors"), I(p, "year"), S(p, "doi"), S(p, "ssrn_id"), S(p, "arxiv_id"), S(p, "url"), S(p, "venue"),
                S(p, "status"), Strs(p, "topics"), S(p, "source_api"), I(p, "citation_count"), B(p, "assessed") || a is not null, S(a, "category"));
        }).ToList();
        return new PaperIndex(papers, amap);
    }

    public AlphaPaperPage PaperSearch(AlphaPaperQuery q)
    {
        int page = Math.Max(1, q.Page), size = Math.Clamp(q.PageSize, 1, 500);
        var idx = Papers();
        if (idx.Papers.Count == 0)
            return new(false, "research/alpha/papers/library.jsonl nicht gefunden – die Paper Library ist Teil des Repos (Ordner research/alpha).", 0, page, size, new(), new(), new(), new(), 0, 0);
        IEnumerable<AlphaPaper> f = idx.Papers;
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var terms = q.Q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            f = f.Where(p => terms.All(t => p.Title.Contains(t, StringComparison.OrdinalIgnoreCase) || p.Authors.Any(a => a.Contains(t, StringComparison.OrdinalIgnoreCase))
                                            || (p.Venue?.Contains(t, StringComparison.OrdinalIgnoreCase) ?? false) || p.Id.Contains(t, StringComparison.OrdinalIgnoreCase)));
        }
        if (!string.IsNullOrWhiteSpace(q.Topic)) f = f.Where(p => p.Topics.Contains(q.Topic));
        if (!string.IsNullOrWhiteSpace(q.Status)) f = f.Where(p => p.Status == q.Status);
        if (!string.IsNullOrWhiteSpace(q.Category)) f = f.Where(p => p.Category == q.Category);
        if (q.Assessed is { } asd) f = f.Where(p => p.Assessed == asd);
        if (q.YearFrom is { } yf) f = f.Where(p => p.Year >= yf);
        if (q.YearTo is { } yt) f = f.Where(p => p.Year <= yt);
        var list = f.ToList();
        list = (q.Sort ?? "year") switch
        {
            "citations" => list.OrderByDescending(p => p.CitationCount ?? -1).ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            "title" => list.OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            "category" => list.OrderBy(p => p.Category ?? "Z").ThenByDescending(p => p.Year ?? 0).ToList(),
            "yearAsc" => list.OrderBy(p => p.Year ?? 9999).ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => list.OrderByDescending(p => p.Year ?? 0).ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList(),
        };
        List<AlphaCountItem> Count(IEnumerable<string?> keys) => keys.Where(k => !string.IsNullOrEmpty(k)).GroupBy(k => k!).Select(g => new AlphaCountItem(g.Key, g.Count()))
            .OrderByDescending(x => x.Count).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
        return new(true, null, list.Count, page, size, list.Skip((page - 1) * size).Take(size).ToList(), Count(idx.Papers.SelectMany(p => p.Topics)),
            Count(idx.Papers.Select(p => p.Status)), Count(idx.Papers.Select(p => p.Category)).OrderBy(x => x.Key).ToList(), idx.Papers.Count, idx.Papers.Count(p => p.Assessed));
    }

    public AlphaMechanismList Mechanisms()
    {
        var arr = Json(Repo("research", "alpha", "papers", "mechanisms.json")) as JsonArray;
        var rep004Path = Path.Combine(AlphaHome.Runs(Home), "ALPHA-004", "report.json");
        var rep004 = Text(rep004Path);
        // Urteil je Mechanismus aus ALPHA-004 (Sections.mechanisms[].id/verdict), sonst nur „im Bericht erwähnt“.
        var verdicts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Report("ALPHA-004")?["Sections"]?["mechanisms"] is JsonArray ma)
            foreach (var x in ma) if (S(x, "id") is { } mid && S(x, "verdict") is { } mv) verdicts[mid] = mv;
        if (arr is null) return new(false, "research/alpha/papers/mechanisms.json nicht gefunden.", rep004 is not null, new());
        var rows = arr.Select(m =>
        {
            var id = S(m, "id") ?? "";
            var testable = m?["testable_with_our_data"] is JsonValue tv ? (tv.TryGetValue<bool>(out var b) ? (b ? "ja" : "nein") : tv.TryGetValue<string>(out var s) ? (s == "partial" ? "teilweise" : s) : "?") : "?";
            bool in004 = verdicts.ContainsKey(id) || (rep004 is not null && id.Length > 0 && Regex.IsMatch(rep004, $@"\b{Regex.Escape(id)}\b"));
            string status = verdicts.TryGetValue(id, out var vd) ? $"ALPHA-004: {vd.Replace('_', ' ')}"
                : in004 ? "in ALPHA-004 erwähnt" : testable == "nein" ? "mit unseren Daten nicht testbar" : rep004 is null ? "noch nicht geprüft (ALPHA-004 ohne Bericht)" : "nicht in ALPHA-004 enthalten";
            return new AlphaMechanism(id, S(m, "name") ?? id, S(m, "description"), Strs(m, "supporting_paper_ids"), Strs(m, "contradicting_paper_ids"), testable,
                S(m, "required_data"), S(m, "proposed_mnq_hypothesis"), I(m, "priority"), status, in004);
        }).ToList();
        return new(true, null, rep004 is not null, rows);
    }

    public AlphaAssessmentDetail Assessment(string id)
    {
        var idx = Papers();
        if (idx.Papers.Count == 0 && idx.Assessments.Count == 0) return new(false, "Paper Library nicht gefunden.", null, null, new());
        idx.Assessments.TryGetValue(id ?? "", out var a);
        var paper = idx.Papers.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        var mech = Mechanisms().Rows.Where(m => m.SupportingPaperIds.Contains(id ?? "", StringComparer.OrdinalIgnoreCase) || m.ContradictingPaperIds.Contains(id ?? "", StringComparer.OrdinalIgnoreCase)).ToList();
        return new(a is not null || paper is not null, a is null ? "Zu diesem Eintrag gibt es keine Bewertung (nur Bibliothekseintrag)." : null, a, paper, mech);
    }

    // ------------------------------------------------------------------ Strategien, Prop-Firm-Regeln, Spec-Baukasten

    public AlphaStrategies Strategies()
    {
        var s = Json(Repo("research", "alpha", "inventory", "strategies.json"));
        var g = Json(Repo("research", "alpha", "inventory", "gaps.json"));
        if (s is not JsonArray arr) return new(false, "research/alpha/inventory/strategies.json nicht gefunden.", null, g, new(), new());
        List<AlphaCountItem> Count(string key) => arr.Select(x => S(x, key) ?? "?").GroupBy(x => x).Select(x => new AlphaCountItem(x.Key, x.Count())).OrderByDescending(x => x.Count).ToList();
        return new(true, null, s, g, Count("status"), Count("family"));
    }

    public List<AlphaPropFirm> PropFirms()
    {
        var res = new List<AlphaPropFirm>();
        foreach (var f in new[] { "lucidflex-50k.json", "lucidpro-50k.json" })
        {
            var j = Json(Repo("config", "propfirms", f));
            var src = S(j, "source");
            res.Add(new AlphaPropFirm(f, j is not null, S(j, "name"), src is null ? null : UrlRx.Match(src) is { Success: true } u ? u.Value : null,
                src is null ? null : DateRx.Match(src) is { Success: true } d ? d.Groups[1].Value : null, j));
        }
        return res;
    }

    public AlphaSpecSchema SpecSchema()
    {
        var defaults = JsonNode.Parse(new AlphaSpec().ToJson())!;
        return new AlphaSpecSchema(defaults, AlphaHash.EngineVersion, AlphaHash.SimModel,
            new[] { "v1", "oipp", "br0" }.Select(k => new AlphaOption(k, AlphaSignals.FamilyName(k))).ToList(),
            new() { new("both", "London + New York"), new("London", "nur London"), new("NewYork", "nur New York") },
            new() { new("both", "Long + Short"), new("long", "nur Long"), new("short", "nur Short") },
            new() { new("structural", "strukturell (Signalstop hinter der Struktur)"), new("fixed", "fest (Ticks ab Fill)"), new("atr", "ATR14 × Faktor ab Fill") },
            new() { new("r", "Vielfaches von R"), new("fixed", "fest (Ticks ab Fill)"), new("none", "ohne Ziel (Stop, Zeit, Close-out)") },
            new() { new("R0", "R0 – feste Kontraktzahl (Original)"), new("R1", "R1 – Risikobudget USD je Trade") },
            new() { new("", "keine Kontosimulation"), new("Flex", "LucidFlex 50K (DLL 1.200)"), new("FlexNoDll", "LucidFlex 50K ohne DLL"), new("Pro", "LucidPro 50K") },
            new()
            {
                "Gebühren und Tickwerte kommen aus config/ (FeePerSide ist der Versuchsparameter des Kostenprofils, Standard aus der Engine).",
                "Nur gesetzte Werte weichen von der Originalregel (B/R0) ab; Long-/Short-Werte überschreiben den gemeinsamen Wert nur für diese Richtung.",
                "Ein neuer Versuch gehört in eine VOR dem Rechnen registrierte Studie (prereg) – sonst zählt er nicht zur bewerteten Suchfamilie.",
            });
    }

    // ------------------------------------------------------------------ Datenqualität + Vorwärtstest

    public AlphaDataInfo DataQuality()
    {
        var missing = new List<string>
        {
            "Ganzer Handelstag: nur London 08:00–11:00 und New York 09:30–12:00 aufgenommen.",
            "Echte Tickreihenfolge: nur 1m-Kerzen + 1m-Footprint (Bid/Ask je Preis als Minutensumme).",
            "Optionsdaten (Gamma, Open Interest, 0DTE) fehlen vollständig.",
            "Orderbuch (Markttiefe, Iceberg/Absorption auf Quote-Ebene) fehlt.",
        };
        const string source = "ATAS-Aufzeichnung · MNQ · 1m-Kerzen + 1m-Footprint (Replay CandlesAndGeneratedBestPrices)";
        var days = Json(Path.Combine(AlphaHome.Data(Home), "candles", "days.json"));
        var gaps = new List<string>();
        if (Json(Repo("config", "propfirms", "lucid-eval30.json"))?["dataGaps"] is JsonArray ga)
            foreach (var g in ga) if (S(g, "day") is { } d) gaps.Add($"{d} {S(g, "session")}".Trim());
        var repro = Json(Path.Combine(AlphaHome.Runs(Home), "repro-latest.json"));
        var version = S(repro, "DataVersion") ?? StudyIds().Select(id => S(Report(id), "DataVersion")).FirstOrDefault(v => v is not null);
        int fp = 0;
        try { var fpDir = Path.Combine(AlphaHome.Data(Home), "footprint1m"); if (Directory.Exists(fpDir)) fp = Directory.EnumerateFiles(fpDir, "*.json.gz").Count(); } catch (IOException) { }
        if (days?["days"] is not JsonArray arr)
            return new(false, HomeExists ? "Datensatz-Index data\\v1\\candles\\days.json fehlt." : HomeHint, version, I(repro, "Sessions") ?? 0, I(repro, "Days") ?? 0, 0, 0, null, null,
                gaps, new(), fp, null, null, 0, 0, null, source, missing);
        var used = arr.Where(d => B(d, "used")).ToList();
        var dayList = used.Select(d => S(d, "day") ?? "").Where(d => d.Length > 0).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList();
        var unused = arr.Where(d => !B(d, "used")).Select(d => new AlphaUnusedDay(S(d, "session") ?? "", S(d, "day") ?? "", S(d, "reason"), S(d, "coverage"))).ToList();
        double? minCov = days["minCoverage"] is JsonValue mc && mc.TryGetValue<double>(out var m) ? m : null;
        return new(true, null, version, used.Count, dayList.Count, used.Count(d => S(d, "session") == "London"), used.Count(d => S(d, "session") == "NewYork"),
            dayList.FirstOrDefault(), dayList.LastOrDefault(), gaps, unused, fp, S(days, "note"), S(days, "created"), I(days, "jobsSeen") ?? 0, I(days, "duplicatesDropped") ?? 0,
            minCov, source, missing);
    }

    public AlphaForward Forward()
    {
        var rules = new List<string>
        {
            $"Forschungshistorie endet am {De(ResearchCutoff)}. Alles danach Aufgenommene ist Vorwärtsdaten.",
            "Vorwärtsdaten gehen in keine Optimierung, keine Auswahl und keinen Versuchs-Hash der Forschungsdaten (data\\v1) ein.",
            "Ausgewertet werden nur vorab eingefrorene Kandidaten – unverändert, mit denselben Kosten; Ergebnisse werden getrennt ausgewiesen.",
            "Keine Vermischung: Forschungs- und Vorwärtszahlen werden nie zu einer gemeinsamen Kennzahl addiert.",
        };
        foreach (var dir in new[] { Path.Combine(Home, "forward"), Path.Combine(Home, "data", "forward") })
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                int n = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count();
                return new(ResearchCutoff, n > 0, dir, n, n > 0 ? $"{n} Datei(en) im Vorwärtsordner – Auswertung nur für eingefrorene Kandidaten." : "Vorwärtsordner vorhanden, aber leer.", rules);
            }
            catch (IOException) { }
        }
        return new(ResearchCutoff, false, null, 0, HomeExists ? "Noch keine Vorwärtsdaten im Forschungsordner (forward\\ fehlt) – das ist erwartet, solange nichts eingefroren wurde." : HomeHint, rules);
    }
}
