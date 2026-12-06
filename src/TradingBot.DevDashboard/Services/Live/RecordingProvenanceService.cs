using System.Text.Json;

namespace TradingBot.DevDashboard.Services.Live;

/// <summary>Herkunft einer Aufnahme laut lokalem Datenqualitäts-Audit (research/data-bridge/atas_data_audit.py).</summary>
public sealed record RecordingProvenance(
    string RecordingId, bool AuditFound, string? AuditFile, string? ReplayType, string? ReplayTypeEvidence, string Banner,
    IReadOnlyDictionary<string, string> Streams, IReadOnlyDictionary<string, string> Evidence, string? TradesLabel, IReadOnlyList<string> Notes);

/// <summary>
/// Liest den neuesten lokalen Audit-Bericht (artifacts/data-audit/*/datenqualitaet.json, gitignored) und liefert je Aufnahme die
/// belegte Herkunft der Streams. Schreibt nichts; alte Berichte und Aufnahmen bleiben unverändert. Ohne Audit: „ungeklärt“.
/// </summary>
/// <summary>Datenherkunft eines Segments in drei Klassen (Inventar je Aufnahme, Live-Erkennung je Mitschnitt).</summary>
public static class DataOrigin
{
    public const string Generated = "Generierte Replay-Ticks";
    public const string Real = "Echte Einzeltrades belegt";
    public const string Unknown = "Herkunft unbekannt";
}

public sealed record RecordingOrigin(string Origin, string Evidence, long? Drops, string? InventoryFile);

public sealed class RecordingProvenanceService
{
    private (string File, DateTime Stamp, Dictionary<string, RecordingOrigin> Rows)? _originCache;

    /// <summary>Herkunft laut neuestem Inventar (artifacts/data-audit/*/herkunft_inventar.json, nur lesend erzeugt). Ohne Eintrag: unbekannt.</summary>
    public RecordingOrigin Origin(string? recordingId)
    {
        if (string.IsNullOrEmpty(recordingId)) return new RecordingOrigin(DataOrigin.Unknown, "keine Aufnahme", null, null);
        lock (_lock)
        {
            var file = Directory.Exists(_auditRoot)
                ? Directory.EnumerateFiles(_auditRoot, "herkunft_inventar.json", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
            if (file is null) return new RecordingOrigin(DataOrigin.Unknown, "kein Herkunftsinventar unter artifacts/data-audit", null, null);
            var stamp = File.GetLastWriteTimeUtc(file);
            if (_originCache is not { } c || c.File != file || c.Stamp != stamp)
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
                var rows = new Dictionary<string, RecordingOrigin>();
                foreach (var row in doc.RootElement.GetProperty("rows").EnumerateArray())
                    rows[row.GetProperty("recordingId").GetString()!] = new RecordingOrigin(row.GetProperty("origin").GetString() ?? DataOrigin.Unknown,
                        row.GetProperty("evidence").GetString() ?? "", row.TryGetProperty("drops", out var d) && d.ValueKind == JsonValueKind.Number && d.TryGetInt64(out var dv) ? dv : null, file);
                _originCache = (file, stamp, rows);
            }
            return _originCache!.Value.Rows.TryGetValue(recordingId, out var o) ? o : new RecordingOrigin(DataOrigin.Unknown, "Aufnahme nicht im Herkunftsinventar", null, file);
        }
    }

    public const string GeneratedBanner = "ATAS-Minutenhistorie · Tickfolge im Replay generiert";
    private readonly string _auditRoot;
    private (string File, DateTime Stamp, Dictionary<string, JsonElement> Rows)? _cache;
    private readonly object _lock = new();

    public RecordingProvenanceService(string auditRoot) => _auditRoot = auditRoot;

    public RecordingProvenance Get(string recordingId)
    {
        var (file, rows) = Load();
        if (file is null || !rows.TryGetValue(recordingId, out var r))
            return new RecordingProvenance(recordingId, false, file, null, null,
                "Herkunft ungeklärt – für diese Aufnahme liegt kein Audit-Eintrag vor",
                new Dictionary<string, string> { ["Trades"] = "ungeklärt", ["Tape"] = "ungeklärt", ["BBO"] = "ungeklärt", ["DOM"] = "ungeklärt" },
                new Dictionary<string, string>(), "Replay-Ereignisse (Herkunft ungeklärt)",
                new[] { file is null ? "Kein Audit-Bericht unter artifacts/data-audit gefunden." : "Aufnahme nicht im Audit-Bericht." });
        var prov = r.GetProperty("provenance").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "ungeklärt");
        var ev = r.GetProperty("evidence").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "");
        string? rt = r.TryGetProperty("replay_type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        string? rte = r.TryGetProperty("replay_type_evidence", out var te) && te.ValueKind == JsonValueKind.String ? te.GetString() : null;
        bool generated = prov.GetValueOrDefault("Trades", "").StartsWith("Minutenaggregat", StringComparison.Ordinal);
        string banner = generated ? GeneratedBanner
            : prov.GetValueOrDefault("Trades") == "historisch" ? "Historische Trades laut Replay-Typ (belegt)" : "Herkunft der Tickfolge ungeklärt";
        return new RecordingProvenance(recordingId, true, file, rt, rte, banner, prov, ev,
            generated ? "Replay-Ereignisse (aus ATAS-Minutenkerzen generiert, keine einzelnen Börsentrades)" : prov.GetValueOrDefault("Trades") == "historisch" ? "Trades" : "Replay-Ereignisse (Herkunft ungeklärt)",
            new[] { $"Audit: {Path.GetFileName(Path.GetDirectoryName(file))}" });
    }

    private (string? File, Dictionary<string, JsonElement> Rows) Load()
    {
        lock (_lock)
        {
            var file = Directory.Exists(_auditRoot)
                ? Directory.EnumerateFiles(_auditRoot, "datenqualitaet.json", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                : null;
            if (file is null) return (null, new());
            var stamp = File.GetLastWriteTimeUtc(file);
            if (_cache is { } c && c.File == file && c.Stamp == stamp) return (file, c.Rows);
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            var rows = new Dictionary<string, JsonElement>();
            foreach (var row in doc.RootElement.GetProperty("rows").EnumerateArray())
                if (row.TryGetProperty("recording_id", out var id) && id.GetString() is { } s) rows[s] = row.Clone();
            _cache = (file, stamp, rows);
            return (file, rows);
        }
    }
}
