using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TradingBot.Application.Strategies.Research;
using TradingBot.DevDashboard.Services.Alpha;
using TradingBot.TickStore;

namespace TradingBot.DevDashboard.Services.Research;

// ALPHA3-SHADOW-01 – Diagnose AUSSERHALB des eingefrorenen Pfads (nicht in Abschnitt 3 des Registers).
// Ändert weder Shadow.cs noch Forward.cs noch deren Verhalten. Liest die Quelle nur (FileShare.ReadWrite, kein Sperren laufender Aufnahmen),
// ruft den registrierten ShadowCompare unverändert auf und prüft danach, was der Aufruf behauptet: Datenbereitschaft getrennt von technischen Kontrollen.
// Eigene Schreibvorgänge nur im Diagnoseordner (forward/alpha3-shadow/diag): Journal-Kontrollpunkt für den Append-only-Nachweis.

public sealed record ShadowSessionState(string Day, string Session, string StartUtc, string EndUtc, string State, string Stage, string ExpectedContract, string Contract,
    string? CaptureId, long? RawTrades, int? Minutes, int? ExpectedMinutes, string? LedgerStatus, string? LedgerReason, string? RegisteredUtc, bool? SessionFileReadable,
    string? NyPriorDay, string NyPrior, int RawSignals, int TakenP0, int TakenP1, int DroppedP1, string Detail);
public sealed record ShadowCheck(string Name, string Kind, string State, string Expected, string Actual);
public sealed record ShadowReadiness(string GeneratedUtc, string Status, string StatusText, string Tone, string? BlockReason, string NextStep, string? FirstMissingStage,
    string SourceDir, bool SourceFromEnv, bool SourceExists, int LedgerEntries, int CompleteSessions, int AccountDays, string? AccountStart, string? IncompleteFrom,
    int TradesP0, int TradesP1, string? LastIngestUtc, int JournalLines, string? LastJournalUtc, bool InterimAllowed, bool DecisionAllowed, string ShadowFreezeUtc,
    List<ShadowSessionState> Sessions, List<ShadowCheck> Technical, List<ShadowCheck> Data, List<string> Notes, string? Error);

/// <summary>Reine Prüffunktionen der Shadow-Diagnose (testbar ohne Dienst, Daten oder Netz).</summary>
public static class ShadowDiag
{
    public const string SPlanned = "geplant", SRunning = "laufende Session", SClosed = "Börse geschlossen", SNoRecording = "Aufnahme fehlt", SNoImport = "Import fehlt",
        SIncomplete = "Session unvollständig", SFileBroken = "Sessionsdatei fehlt/unlesbar", SProfile = "Profil fehlt", SPrerun = "Vorlauf (vor Kontostart)",
        SNoSignal = "vollständig ohne Signal", SDropped = "verworfen", STraded = "gehandelt", SJournal = "Journalfehler", SAccountIncomplete = "Konto unvollständig",
        SComplete = "vollständig";
    public const string Ok = "ok", Fail = "Fehler", NoData = "keine Daten", Hint = "Hinweis";
    public const string Technical = "technisch", DataKind = "Daten";

    public sealed record LedgerIn(string Session, string Day, string Status, string Reason, string CaptureId, string SourceFile, string RegisteredUtc, int Minutes, int Expected, long Trades);
    public sealed record SignalIn(string Strategy, string Kind, int Id, string Session, string Day, bool Long, string Decision, decimal RefPrice, decimal Stop);

    /// <summary>Zustand einer erwarteten Session. Reihenfolge der Stufen: Aufnahme → Import → Vollständigkeit → Sessionsdatei → Profil → Konto → Journal.
    /// Eine Lücke ist NIE ein Nulltag; eine laufende Session ist offen.</summary>
    public static (string State, string Stage) SessionState(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now, bool closed, LedgerIn? le, bool captureSeen,
        bool fileReadable, bool isAccountDay, bool afterIncomplete, bool profileOk, int rawSignals, int traded, int dropped, bool journalOk)
    {
        if (closed) return (SClosed, "–");
        if (now < start) return (SPlanned, "–");
        if (now < end.AddMinutes(5)) return (SRunning, "–");
        if (le is null) return captureSeen ? (SNoImport, "Import") : (SNoRecording, "Aufnahme");
        if (le.Status != OrderflowV2Service.FwdComplete) return (SIncomplete, "Vollständigkeit");
        if (!fileReadable) return (SFileBroken, "Sessionsdatei");
        if (afterIncomplete) return (SAccountIncomplete, "Konto");
        if (!profileOk) return (SProfile, "Profil");
        if (!isAccountDay) return (SPrerun, "Konto");
        if (!journalOk) return (SJournal, "Journal");
        if (traded > 0) return (STraded, "–");
        if (dropped > 0 || rawSignals > 0) return (SDropped, "–");
        return (SNoSignal, "–");
    }

    /// <summary>P1 hat tatsächlich keinen Long genommen. Ohne P1-Entscheidungen: keine Daten (nicht ok).</summary>
    public static ShadowCheck P1NoLongTaken(IReadOnlyList<SignalIn> s)
    {
        var p1 = s.Where(x => x.Strategy == "P1").ToList();
        if (p1.Count == 0) return new("P1 genommene Longs = 0", Technical, NoData, "0", "keine P1-Entscheidungen");
        int longs = p1.Count(x => x.Long && x.Decision == OrderflowV2Service.ShDecTaken);
        return new("P1 genommene Longs = 0", Technical, longs == 0 ? Ok : Fail, "0", longs.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>P0 und P1 sehen dieselben Rohkandidaten (Art, Id, Tag, Session, Richtung, Signalkurs, Stop). Ob P0 einen P1-Trade genommen hat, ist KEIN Kriterium
    /// (P1 kann einen von P0 per Tagesregel gesperrten Short nehmen, z. B. OIP-P #176 am 13.11.2026).</summary>
    public static ShadowCheck RawCandidatesEqual(IReadOnlyList<SignalIn> s)
    {
        string K(SignalIn x) => string.Join('|', x.Kind, x.Id, x.Day, x.Session, x.Long, x.RefPrice.ToString(CultureInfo.InvariantCulture), x.Stop.ToString(CultureInfo.InvariantCulture));
        var a = s.Where(x => x.Strategy == "P0").Select(K).ToHashSet();
        var b = s.Where(x => x.Strategy == "P1").Select(K).ToHashSet();
        if (a.Count == 0 && b.Count == 0) return new("P1-Rohkandidaten = P0-Rohkandidaten", Technical, NoData, "identisch", "0 Rohkandidaten");
        bool eq = a.SetEquals(b);
        return new("P1-Rohkandidaten = P0-Rohkandidaten", Technical, eq ? Ok : Fail, "identisch", eq ? $"{a.Count} identisch" : $"P0 {a.Count} / P1 {b.Count}, {a.Except(b).Count() + b.Except(a).Count()} abweichend");
    }

    public static string JournalKey(string strategy, string kind, int id, string day) => $"{strategy}|{kind}|{id}|{day}";

    /// <summary>Journalabgleich: erwartete Schlüssel (Signale an Kontotagen) gegen vorhandene Zeilen; Dubletten; lesbar; letzter Eintrag.</summary>
    public static (int Expected, int Present, List<string> Missing, int Lines, int Duplicates, bool Readable, string? LastLogged) JournalCheck(IReadOnlyList<string> lines,
        IReadOnlyList<SignalIn> signals, IReadOnlySet<string> accountDays)
    {
        var have = new HashSet<string>(); int dup = 0; bool ok = true; string? last = null;
        foreach (var l in lines.Where(l => l.Length > 0))
        {
            try
            {
                using var d = JsonDocument.Parse(l); var r = d.RootElement;
                var k = JournalKey(r.GetProperty("Strategy").GetString()!, r.GetProperty("Kind").GetString()!, r.GetProperty("Id").GetInt32(), r.GetProperty("Day").GetString()!);
                if (!have.Add(k)) dup++;
                var lg = r.TryGetProperty("Logged", out var x) ? x.GetString() : null;
                if (lg is not null && (last is null || string.CompareOrdinal(lg, last) > 0)) last = lg;
            }
            catch (JsonException) { ok = false; }
            catch (KeyNotFoundException) { ok = false; }
            catch (InvalidOperationException) { ok = false; }
        }
        var exp = signals.Where(s => accountDays.Contains(s.Day)).Select(s => JournalKey(s.Strategy, s.Kind, s.Id, s.Day)).Distinct().ToList();
        var miss = exp.Where(k => !have.Contains(k)).ToList();
        return (exp.Count, exp.Count - miss.Count, miss, lines.Count(l => l.Length > 0), dup, ok, last);
    }

    /// <summary>Git-Blob-ID (SHA-1 über "blob n\0" + Inhalt) mit LF-Zeilenenden – wie `git hash-object` bei core.autocrlf=true.</summary>
    public static string GitBlobSha1(byte[] raw)
    {
        var lf = new List<byte>(raw.Length);
        for (int i = 0; i < raw.Length; i++) if (!(raw[i] == (byte)'\r' && i + 1 < raw.Length && raw[i + 1] == (byte)'\n')) lf.Add(raw[i]);
        var head = Encoding.ASCII.GetBytes($"blob {lf.Count}\0");
        return Convert.ToHexString(SHA1.HashData(head.Concat(lf).ToArray())).ToLowerInvariant();
    }

    /// <summary>Geschützte Dateien und Konfig-Hash aus dem Registertext (Abschnitt 3).</summary>
    public static (Dictionary<string, string> Files, string? ConfigSha) ParseRegister(string md)
    {
        var files = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(md, @"^\|\s*`([^`]+)`[^|]*\|\s*`([0-9a-f]{40})`\s*\|", RegexOptions.Multiline)) files[m.Groups[1].Value] = m.Groups[2].Value;
        var c = Regex.Match(md, @"`([0-9a-f]{64})`");
        return (files, c.Success ? c.Groups[1].Value : null);
    }

    /// <summary>Gesamtstatus: „läuft“ (grün) NUR mit gestartetem, lückenlosem Konto, gelesener Quelle und fehlerfreien technischen Kontrollen. 4/4 allein reicht nie.</summary>
    public static (string Status, string Text, string Tone) Overall(bool sourceExists, string? error, IReadOnlyList<ShadowCheck> technical, string? accountStart, string? incompleteFrom,
        string? firstStage)
    {
        if (error is not null) return ("Fehler", "Auswertung abgebrochen: " + error, "bad");
        if (!sourceExists) return ("Quelle fehlt", "Das Quellregister existiert nicht. Ohne Quelle gibt es keinen Vergleich.", "bad");
        var bad = technical.Where(c => c.State == Fail).ToList();
        if (bad.Count > 0) return ("Fehler", "Technische Kontrolle fehlgeschlagen: " + string.Join("; ", bad.Select(c => c.Name)), "bad");
        if (incompleteFrom is not null) return ("Konto unvollständig", $"Lücke ab {incompleteFrom}. Dieses Register ist ab hier beendet; ein Neustart braucht ein neues Register mit neuem Freeze.", "bad");
        if (accountStart is null) return ("wartet auf Daten", "Konto nicht gestartet" + (firstStage is null ? "." : $" – erste fehlende Stufe: {firstStage}."), "warn");
        return ("läuft", "Konto läuft auf vollständigen Vorwärtssessions.", "ok");
    }

    /// <summary>Kernfix-Baustein (NICHT aktiviert; Shadow.cs bleibt unverändert): Anhängen mit gemeldetem Fehler statt verschluckter IOException.</summary>
    public static (bool Ok, int Written, string? Error) AppendJournal(string path, IReadOnlyList<string> lines)
    {
        if (lines.Count == 0) return (true, 0, null);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, string.Concat(lines.Select(l => l + "\n")));
            return (true, lines.Count, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (false, 0, e.GetType().Name + ": " + e.Message); }
    }

    /// <summary>Monatskontrakte im Text (z. B. MNQH7, MNQZ26), normalisiert auf Monat + letzte Jahresziffer.</summary>
    public static HashSet<string> Contracts(string text)
    {
        var set = new HashSet<string>();
        foreach (Match m in Regex.Matches(text, @"MNQ([FGHJKMNQUVXZ])(\d{1,2})(?!\d)")) set.Add($"MNQ{m.Groups[1].Value}{m.Groups[2].Value[^1]}");
        return set;
    }
}

public sealed partial class OrderflowV2Service
{
    private string ShadowDiagDir => Path.Combine(ShadowDir, "diag");

    // Eigenes Register: dieselben Mitschnitte, aus denen ForwardIngest liest (auch wenn sie maschinenlokal verlegt sind).
    private string ShadowCaptureRoot(string srcDir) => Environment.GetEnvironmentVariable("FOB_SHADOW_CAPTURE_DIR") is { Length: > 0 } c ? c
        : ForwardAuto.SamePath(srcDir, FwdDir) ? CaptureRoot
        : Path.GetFullPath(Path.Combine(srcDir, "..", "..", "..", "atas-capture"));

    private static string? Sha256File(string path)
    {
        if (!File.Exists(path)) return null;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    private static List<string> ReadLinesShared(string path)
    {
        var res = new List<string>();
        if (!File.Exists(path)) return res;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8);
        while (sr.ReadLine() is { } l) res.Add(l);
        return res;
    }

    /// <summary>Mitschnitte (nur Metadaten): Start aus der hello-Zeile, Ende = letzte Änderung der Quelldatei. Offen mit FileShare.ReadWrite.</summary>
    private static List<(string Id, string File, DateTimeOffset Start, DateTimeOffset End)> ShadowCaptures(string root)
    {
        var res = new List<(string, string, DateTimeOffset, DateTimeOffset)>();
        if (!Directory.Exists(root)) return res;
        foreach (var dir in Directory.EnumerateDirectories(root))
            foreach (var f in Directory.EnumerateFiles(dir, "source-*.ndjson"))
            {
                try
                {
                    string? first;
                    using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs)) first = sr.ReadLine();
                    if (first is null) continue;
                    using var d = JsonDocument.Parse(first);
                    if (!d.RootElement.TryGetProperty("startedUtc", out var st) || !DateTimeOffset.TryParse(st.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var s)) continue;
                    res.Add((Path.GetFileName(dir), Path.GetFileName(f), s, new DateTimeOffset(File.GetLastWriteTimeUtc(f), TimeSpan.Zero)));
                }
                catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
            }
        return res;
    }

    private static string ContractOf(string root, string captureId, string sourceFile)
    {
        var p = Path.Combine(root, captureId, sourceFile);
        if (!File.Exists(p)) return "nicht verifizierbar (Mitschnitt nicht lesbar)";
        var set = new HashSet<string>();
        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        while (sr.ReadLine() is { } l) if (l.Contains("MNQ", StringComparison.Ordinal)) set.UnionWith(ShadowDiag.Contracts(l));
        return set.Count == 0 ? "nicht verifizierbar (Mitschnitt nennt keinen Monatskontrakt)" : set.Count == 1 ? set.First() : "mehrdeutig: " + string.Join("/", set.OrderBy(x => x));
    }

    private bool SessionFileReadable(string path)
    {
        try { _ = ReadFwdBars(path, "MNQ"); return true; }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Diagnose des registrierten Vergleichs (lesend; ruft ShadowCompare unverändert auf und prüft das Ergebnis gegen die Quelle).</summary>
    public ShadowReadiness ShadowStatus(DateTimeOffset? nowOverride = null)
    {
        var now = nowOverride ?? DateTimeOffset.UtcNow;
        string srcDir = ShadowSourceDir; bool fromEnv = Environment.GetEnvironmentVariable("FOB_SHADOW_FORWARD_DIR") is { Length: > 0 };
        bool srcExists = Directory.Exists(srcDir);
        var ledgerPath = Path.Combine(srcDir, "ledger.json");
        var journalPath = Path.Combine(ShadowDir, "journal.ndjson");
        var tech = new List<ShadowCheck>(); var data = new List<ShadowCheck>(); var notes = new List<string>();
        string? error = null;

        // Quelle vor dem Aufruf
        string? ledgerShaBefore = Sha256File(ledgerPath);
        var srcFilesBefore = srcExists ? Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories).Select(f => (f, File.GetLastWriteTimeUtc(f).Ticks, new FileInfo(f).Length)).OrderBy(x => x.f).ToList() : new();
        List<ShadowDiag.LedgerIn> ledger = new(); bool ledgerReadable = true;
        if (ledgerShaBefore is not null)
            try
            {
                ledger = (JsonSerializer.Deserialize<List<FwdLedgerEntry>>(string.Join('\n', ReadLinesShared(ledgerPath)), CfgJson) ?? new())
                    .Select(e => new ShadowDiag.LedgerIn(e.Session, e.Day, e.Status, e.Reason, e.CaptureId, e.SourceFile, e.RegisteredUtc, e.Minutes, e.Expected, e.Trades)).ToList();
            }
            catch (JsonException) { ledgerReadable = false; }

        // registrierter Aufruf (unverändert)
        ShadowView? v = null;
        try { v = ShadowCompare(now); }
        catch (Exception e) when (e is IOException or InvalidOperationException or JsonException or KeyNotFoundException or UnauthorizedAccessException) { error = e.GetType().Name + ": " + e.Message; }

        // Quelle nach dem Aufruf
        string? ledgerShaAfter = Sha256File(ledgerPath);
        var srcFilesAfter = srcExists ? Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories).Select(f => (f, File.GetLastWriteTimeUtc(f).Ticks, new FileInfo(f).Length)).OrderBy(x => x.f).ToList() : new();
        bool srcUnchanged = ledgerShaBefore == ledgerShaAfter && srcFilesBefore.SequenceEqual(srcFilesAfter);

        // ---------------- technische Kontrollen (echt geprüft)
        tech.Add(new("Quelle vorhanden", ShadowDiag.Technical, srcExists ? ShadowDiag.Ok : ShadowDiag.Fail, "Verzeichnis vorhanden", srcExists ? "vorhanden" : "fehlt"));
        tech.Add(new("Ledger lesbar", ShadowDiag.Technical, !srcExists ? ShadowDiag.NoData : ledgerShaBefore is null ? ShadowDiag.NoData : ledgerReadable ? ShadowDiag.Ok : ShadowDiag.Fail,
            "JSON lesbar", ledgerShaBefore is null ? "ledger.json fehlt" : ledgerReadable ? $"{ledger.Count} Einträge" : "nicht lesbar"));
        tech.Add(new("Quelle durch den Aufruf unverändert", ShadowDiag.Technical, srcExists ? (srcUnchanged ? ShadowDiag.Ok : ShadowDiag.Fail) : ShadowDiag.NoData,
            "SHA-256 und Dateiliste vorher = nachher", srcExists ? $"{srcFilesAfter.Count} Dateien, ledger {(ledgerShaAfter ?? "–")[..Math.Min(12, (ledgerShaAfter ?? "–").Length)]}" : "keine Quelle"));
        var regPath = Path.Combine(RepoRoot, "docs", "alpha", "ALPHA3_FORWARD_REGISTER.md");
        if (File.Exists(regPath))
        {
            var (files, cfgShaReg) = ShadowDiag.ParseRegister(File.ReadAllText(regPath));
            var diffs = files.Where(kv => !File.Exists(Path.Combine(RepoRoot, kv.Key)) || ShadowDiag.GitBlobSha1(File.ReadAllBytes(Path.Combine(RepoRoot, kv.Key))) != kv.Value).Select(kv => kv.Key).ToList();
            tech.Add(new("Geschützte Dateien = Register", ShadowDiag.Technical, files.Count > 0 && diffs.Count == 0 ? ShadowDiag.Ok : ShadowDiag.Fail, $"{files.Count} Objekt-IDs",
                diffs.Count == 0 ? $"{files.Count} identisch" : "abweichend: " + string.Join(", ", diffs.Select(Path.GetFileName))));
            tech.Add(new("Konfig-Hash = Register", ShadowDiag.Technical, v is not null && v.ConfigSha256 == cfgShaReg ? ShadowDiag.Ok : v is null ? ShadowDiag.NoData : ShadowDiag.Fail,
                cfgShaReg?[..12] ?? "–", v?.ConfigSha256[..12] ?? "–"));
        }
        else tech.Add(new("Geschützte Dateien = Register", ShadowDiag.Technical, ShadowDiag.Fail, "Register vorhanden", "Register fehlt"));
        if (v is not null)
        {
            tech.Add(new("Keine Orderberechtigung", ShadowDiag.Technical, v.Config.OrderPermission ? ShadowDiag.Fail : ShadowDiag.Ok, "false", v.Config.OrderPermission.ToString().ToLowerInvariant()));
            var c1 = v.Checks.FirstOrDefault(c => c.Name.StartsWith("Shadow-Pfad", StringComparison.Ordinal));
            if (c1 is not null) tech.Add(new("Shadow-Pfad = Referenzpfad (historische Kontrolltage)", ShadowDiag.Technical, c1.Ok ? ShadowDiag.Ok : ShadowDiag.Fail, c1.Expected, c1.Actual));
        }
        var sigs = v?.Signals.Select(s => new ShadowDiag.SignalIn(s.Strategy, s.Kind, s.Id, s.Session, s.Day, s.Long, s.Decision, s.RefPrice, s.Stop)).ToList() ?? new();
        tech.Add(ShadowDiag.P1NoLongTaken(sigs));
        tech.Add(ShadowDiag.RawCandidatesEqual(sigs));

        // Journal (append-only per Kontrollpunkt im Diagnoseordner)
        var accSet = (v?.AccountDays ?? new()).ToHashSet();
        var jl = ReadLinesShared(journalPath);
        var j = ShadowDiag.JournalCheck(jl, sigs, accSet);
        string jState = !j.Readable || j.Duplicates > 0 || j.Missing.Count > 0 ? ShadowDiag.Fail : j.Expected == 0 && j.Lines == 0 ? ShadowDiag.NoData : ShadowDiag.Ok;
        tech.Add(new("Journal vollständig (alle Entscheidungen an Kontotagen)", ShadowDiag.Technical, jState, $"{j.Expected} Schlüssel",
            !j.Readable ? "nicht lesbar" : $"{j.Present} vorhanden, {j.Missing.Count} fehlen, {j.Duplicates} Dubletten, {j.Lines} Zeilen"));
        string cpPath = Path.Combine(ShadowDiagDir, "journal_checkpoint.json");
        string content = string.Join('\n', jl);
        if (File.Exists(cpPath))
        {
            using var cd = JsonDocument.Parse(File.ReadAllText(cpPath));
            int n = cd.RootElement.GetProperty("lines").GetInt32(); string h = cd.RootElement.GetProperty("prefixSha256").GetString()!; string at = cd.RootElement.GetProperty("utc").GetString()!;
            bool prefixOk = jl.Count >= n && Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', jl.Take(n))))).ToLowerInvariant() == h;
            tech.Add(new("Journal nur angehängt (seit Kontrollpunkt)", ShadowDiag.Technical, prefixOk ? (n == 0 && jl.Count == 0 ? ShadowDiag.NoData : ShadowDiag.Ok) : ShadowDiag.Fail,
                $"erste {n} Zeilen unverändert seit {at}", prefixOk ? $"{jl.Count} Zeilen" : "Anfang verändert"));
        }
        else tech.Add(new("Journal nur angehängt (seit Kontrollpunkt)", ShadowDiag.Technical, ShadowDiag.NoData, "Kontrollpunkt", "erster Aufruf – Kontrollpunkt angelegt"));
        try
        {
            Directory.CreateDirectory(ShadowDiagDir);
            File.WriteAllText(cpPath, JsonSerializer.Serialize(new { lines = jl.Count, prefixSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant(), utc = Iso(now) }));
        }
        catch (IOException e) { notes.Add("Journal-Kontrollpunkt nicht geschrieben: " + e.Message); }

        // ---------------- Sessions ab Shadow-Freeze
        var cf = LoadFwdConfig();
        var sc = File.Exists(ShadowConfigPath) ? JsonSerializer.Deserialize<ShadowConfigFile>(File.ReadAllText(ShadowConfigPath), CfgJson) : null;
        var freeze = DateTimeOffset.Parse(sc?.FreezeUtc ?? "2026-12-13T16:00:00Z", Inv);
        var rolls = RollCalendar.TryLoad(Path.Combine(RepoRoot, "config", "calendars", "cme-equity-rolls.json"), out _);
        string Front(DateOnly d) => rolls?.Front("MNQ", d) is { } fc ? $"MNQ{fc.Month}{fc.Year % 10}" : "unbekannt (Rollkalender)";
        var capRoot = ShadowCaptureRoot(srcDir);
        var caps = ShadowCaptures(capRoot);
        var byLedger = ledger.GroupBy(x => (x.Session, x.Day)).ToDictionary(g => g.Key, g => g.First());
        var contractCache = new Dictionary<(string, string), string>();
        string ContractFor(string sess, string day)
        {
            if (!byLedger.TryGetValue((sess, day), out var le)) return "nicht verifizierbar (nicht importiert)";
            if (!contractCache.TryGetValue((sess, day), out var c)) contractCache[(sess, day)] = c = ContractOf(capRoot, le.CaptureId, le.SourceFile);
            return c;
        }
        var sessions = new List<ShadowSessionState>();
        for (var d = DateOnly.FromDateTime(freeze.UtcDateTime); d <= DateOnly.FromDateTime(now.UtcDateTime).AddDays(1); d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            string ds = d.ToString("yyyy-MM-dd", Inv); bool closed = FwdClosed(cf, d);
            var pd = NyPocReactionV1.PreviousWeekday(d); string pds = pd.ToString("yyyy-MM-dd", Inv);
            string exp = Front(d), expPrior = Front(pd);
            bool priorComplete = byLedger.TryGetValue(("NewYork", pds), out var ple) && ple.Status == FwdComplete;
            string priorContract = priorComplete ? ContractFor("NewYork", pds) : "–";
            bool sameContract = expPrior == exp;
            bool profileOk = FwdClosed(cf, pd) || (priorComplete && sameContract && !priorContract.StartsWith("mehrdeutig", StringComparison.Ordinal)
                && (priorContract.StartsWith("nicht verifizierbar", StringComparison.Ordinal) || priorContract == exp));
            string nyPrior = FwdClosed(cf, pd) ? $"Vortag {pd:dd.MM.} Börse geschlossen"
                : !sameContract ? $"{pd:dd.MM.} NY = {expPrior}, Handelstag = {exp}: anderer Monatskontrakt – nicht übertragbar"
                : !priorComplete ? $"NY {pd:dd.MM.} nicht vollständig im Register"
                : $"NY {pd:dd.MM.} vollständig, Kontrakt {priorContract}";
            foreach (var w in _plan.WindowsFor(d).Where(w => w.Key is "London" or "NewYork" && w.StartUtc >= freeze).OrderBy(w => w.StartUtc))
            {
                byLedger.TryGetValue((w.Key, ds), out var le);
                bool seen = caps.Any(c => c.Start <= w.EndUtc && c.End >= w.StartUtc);
                var sp = Path.Combine(srcDir, "sessions", $"{w.Key}_{ds}.json.gz");
                bool? readable = le is null ? null : File.Exists(sp) && SessionFileReadable(sp);
                var daySig = sigs.Where(s => s.Day == ds && s.Session == w.Key).ToList();
                int raw = daySig.Where(s => s.Strategy == "P0").Count();
                int t0 = daySig.Count(s => s.Strategy == "P0" && s.Decision == ShDecTaken), t1 = daySig.Count(s => s.Strategy == "P1" && s.Decision == ShDecTaken);
                int dr = daySig.Count(s => s.Strategy == "P1" && s.Decision == ShDecDropped);
                bool jOk = !j.Missing.Any(k => k.EndsWith("|" + ds, StringComparison.Ordinal));
                bool after = v?.IncompleteFrom is { } inc && string.CompareOrdinal(ds, inc) >= 0;
                var (st, stage) = ShadowDiag.SessionState(w.StartUtc, w.EndUtc, now, closed, le, seen, readable ?? false, accSet.Contains(ds), after, profileOk,
                    raw, t0 + t1, dr, jOk);
                string contract = le is null ? (seen ? "nicht verifizierbar (nicht importiert)" : "–") : ContractFor(w.Key, ds);
                string detail = st switch
                {
                    ShadowDiag.SNoRecording => "Kein Mitschnitt deckt das Fenster ab (ATAS/Bridge/Backend liefen nicht).",
                    ShadowDiag.SNoImport => "Mitschnitt vorhanden, aber nicht ins B/R0-Register eingelesen.",
                    ShadowDiag.SIncomplete => le?.Reason ?? "",
                    ShadowDiag.SProfile => nyPrior,
                    ShadowDiag.SPrerun => "Vollständig, aber vor dem Kontostart (Profilaufbau).",
                    ShadowDiag.SAccountIncomplete => v?.IncompleteWhy ?? "",
                    _ => le?.Reason ?? "",
                };
                sessions.Add(new ShadowSessionState(ds, w.Key, Iso(w.StartUtc), Iso(w.EndUtc), st, stage, exp, contract, le?.CaptureId, le?.Trades, le?.Minutes, le?.Expected,
                    le?.Status, le?.Reason, le?.RegisteredUtc, readable, pds, nyPrior, raw, t0, t1, dr, detail));
            }
        }
        sessions = sessions.Where(s => string.CompareOrdinal(s.StartUtc, Iso(now.AddHours(24))) <= 0).ToList();

        // ---------------- Datenbereitschaft (getrennt)
        string freezeDay = freeze.UtcDateTime.ToString("yyyy-MM-dd", Inv);
        int complete = ledger.Count(e => e.Status == FwdComplete && string.CompareOrdinal(e.Day, freezeDay) >= 0);
        int accDays = v?.AccountDays.Count ?? 0;
        int tP0 = v?.Sides.FirstOrDefault(s => s.Strategy == "P0")?.Primary.Trades ?? 0, tP1 = v?.Sides.FirstOrDefault(s => s.Strategy == "P1")?.Primary.Trades ?? 0;
        data.Add(new("Abgeschlossene vollständige Vorwärtssessions", ShadowDiag.DataKind, complete > 0 ? ShadowDiag.Ok : ShadowDiag.NoData, "> 0", complete.ToString(Inv)));
        data.Add(new("Konto gestartet", ShadowDiag.DataKind, v?.AccountStart is null ? ShadowDiag.NoData : ShadowDiag.Ok, "Starttag", v?.AccountStart ?? "nicht gestartet"));
        data.Add(new("Keine Lücke seit Kontostart", ShadowDiag.DataKind, v?.IncompleteFrom is null ? (v?.AccountStart is null ? ShadowDiag.NoData : ShadowDiag.Ok) : ShadowDiag.Fail, "keine", v?.IncompleteFrom ?? "keine"));
        bool interim = accDays >= 20 && tP1 >= 10, decision = accDays >= 120;
        data.Add(new("Zwischenstand erlaubt (20 Kontotage und 10 P1-Trades)", ShadowDiag.DataKind, interim ? ShadowDiag.Ok : ShadowDiag.Hint, "20 / 10", $"{accDays} / {tP1}"));
        data.Add(new("Entscheidung erlaubt (120 Kontotage)", ShadowDiag.DataKind, decision ? ShadowDiag.Ok : ShadowDiag.Hint, "120", accDays.ToString(Inv)));

        var firstBad = sessions.FirstOrDefault(s => s.Stage is not "–" && s.State != ShadowDiag.SPrerun);
        var (status, text, tone) = ShadowDiag.Overall(srcExists, error, tech, v?.AccountStart, v?.IncompleteFrom, firstBad?.Stage);
        string? block = status == "läuft" ? (interim ? null : $"Zwischenstand gesperrt: {accDays} von 20 Kontotagen, {tP1} von 10 P1-Trades") : text;
        var running = sessions.FirstOrDefault(s => s.State == ShadowDiag.SRunning);
        var nextPlanned = sessions.FirstOrDefault(s => s.State == ShadowDiag.SPlanned);
        string next = !srcExists ? "Quellpfad setzen: FOB_SHADOW_FORWARD_DIR auf …\\FOB-atas-bridge\\artifacts\\strategy-research\\forward\\b-r0 (nur lesend) und Forschungs-Backend neu starten."
            : firstBad?.State == ShadowDiag.SNoImport ? "Dashboard 5899 → /backtesting?view=results&e60=e60-20261211-011303 → Abschnitt Vorwärtstest → „Neue Sessions einlesen“."
            : running is not null ? $"Session {running.Session} {running.Day} läuft: ATAS + OF Live Bridge + Backend 5034 bis {running.EndUtc[11..16]} UTC laufen lassen, danach „Neue Sessions einlesen“."
            : nextPlanned is not null ? $"Vor {nextPlanned.StartUtc[11..16]} UTC ({nextPlanned.Session} {nextPlanned.Day}): START-TRADING-DEMO.cmd ausführen (startet Backend, Dashboard, ATAS; schaltet nie scharf), Demo-Chart mit OF Live Bridge offen lassen. Nach Sessionende „Neue Sessions einlesen“."
            : "Nächste Session abwarten.";
        if (v?.AccountStart is null)
        {
            // frühester möglicher Kontostart: erster Tag, dessen London/NY noch bevorstehen und dessen NY-Vortag (gleicher Kontrakt) noch aufnehmbar oder schon vollständig ist
            string? earliest = null;
            for (var d = DateOnly.FromDateTime(now.UtcDateTime); d <= DateOnly.FromDateTime(now.UtcDateTime).AddDays(14) && earliest is null; d = d.AddDays(1))
            {
                if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || FwdClosed(cf, d)) continue;
                var ws = _plan.WindowsFor(d).Where(w => w.Key is "London" or "NewYork").ToList();
                if (ws.Count < 2 || ws.Any(w => w.StartUtc < now)) continue;
                var pd = NyPocReactionV1.PreviousWeekday(d);
                var pny = _plan.WindowsFor(pd).FirstOrDefault(w => w.Key == "NewYork");
                bool pOk = FwdClosed(cf, pd) || (Front(pd) == Front(d) && pny is not null && (pny.StartUtc >= now || byLedger.TryGetValue(("NewYork", pd.ToString("yyyy-MM-dd", Inv)), out var x) && x.Status == FwdComplete));
                if (pOk) earliest = $"{d:dd.MM.yyyy} (wenn NY {pd:dd.MM.} sowie London und NY am {d:dd.MM.} vollständig in {Front(d)} aufgenommen werden)";
            }
            notes.Add("Frühester möglicher Kontostart: " + (earliest ?? "nicht bestimmbar"));
        }
        if (firstBad?.State == ShadowDiag.SNoRecording) notes.Add($"Erste fehlende Stufe: Aufnahme ({firstBad.Session} {firstBad.Day}). Verpasste Sessions sind nicht nachholbar; vor dem Kontostart verschieben sie nur den Start.");
        notes.Add("Kontostart = erster Tag mit vollständigem London UND New York UND vollständigem NY-Vortagsprofil desselben Monatskontrakts. Vor dem Start ist eine fehlende Session kein Nulltag und keine Lücke, sondern verschiebt den Start.");
        notes.Add($"Quelle: {(fromEnv ? "FOB_SHADOW_FORWARD_DIR (Prozessumgebung)" : "eigenes FwdDir des Forschungs-Worktrees (FOB_SHADOW_FORWARD_DIR nicht gesetzt)")}; Mitschnitte: {capRoot} ({caps.Count} Quelldateien).");
        notes.Add("GET /forward/shadow (registriert) hängt Entscheidungen an Kontotagen an das eigene Shadow-Journal an; das B/R0-Register wird nie geschrieben (siehe Kontrolle „Quelle durch den Aufruf unverändert“).");

        return new ShadowReadiness(Iso(now), status, text, tone, block, next, firstBad?.Stage, srcDir, fromEnv, srcExists, ledger.Count, complete, accDays, v?.AccountStart, v?.IncompleteFrom,
            tP0, tP1, ledger.Count == 0 ? null : ledger.Max(e => e.RegisteredUtc), j.Lines, j.LastLogged, interim, decision, Iso(freeze), sessions, tech, data, notes, error);
    }
    /// <summary>Replay einer abgeschlossenen Vorwärtssession aus dem Quellregister (nur lesend) mit den Shadow-Entscheidungen dieses Tages.
    /// Ziel = 2R ab Einstieg (laut Register; im Journal nicht gespeichert, daher abgeleitet).</summary>
    public Alpha3Session ShadowSession(string day, string session)
    {
        var p = Path.Combine(ShadowSourceDir, "sessions", $"{session}_{day}.json.gz");
        if (!File.Exists(p)) return new Alpha3Session(false, $"Keine Vorwärtsdaten für {session} {day} im Quellregister.", day, session, "", new(), new());
        var bars = new List<Alpha3Bar>(); string src;
        using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress))
        using (var doc = JsonDocument.Parse(gz))
        {
            src = doc.RootElement.TryGetProperty("source", out var so) ? so.GetString() ?? "" : "";
            foreach (var m in doc.RootElement.GetProperty("minutes").EnumerateArray())
            {
                decimal ask = m.GetProperty("ask").GetDecimal(), bid = m.GetProperty("bid").GetDecimal();
                var lv = m.GetProperty("lv").EnumerateArray().Select(x => new[] { x[0].GetDecimal(), x[1].GetDecimal(), x[2].GetDecimal() }).ToArray();
                bars.Add(new Alpha3Bar(m.GetProperty("t").GetString()!, m.GetProperty("o").GetDecimal(), m.GetProperty("h").GetDecimal(), m.GetProperty("l").GetDecimal(),
                    m.GetProperty("c").GetDecimal(), m.GetProperty("v").GetDecimal(), ask - bid, lv));
            }
        }
        var v = ShadowCompare();
        var trades = v.Signals.Where(s => s.Day == day && s.Session == session).Select(s =>
        {
            decimal? target = s.Entry is { } e && s.StopPts is { } r ? e + (s.Long ? 2m : -2m) * r : null;
            return new Alpha3Trade(s.Strategy, v.Config.PrimarySlip, s.Id, s.Day, s.Session, s.Kind, s.Long ? "long" : "short", s.Decision == ShDecTaken ? "taken" : s.Decision,
                s.Reason ?? s.Decision, s.EntryUtc, s.ExitUtc, s.Entry, s.Stop, target, s.Exit, s.ExitReason, s.Net is { } n ? Math.Round(n / Math.Max(1, s.Qty), 2) : null);
        }).ToList();
        return new Alpha3Session(true, null, day, session, "Vorwärts · B/R0-Register (nur lesend) · " + src, bars, trades);
    }
}
