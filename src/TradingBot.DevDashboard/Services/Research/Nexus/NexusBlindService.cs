using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TradingBot.DevDashboard.Services.Research.Nexus;

public sealed record NexusStartRequest(bool? PriceOffset, string? StartAt);
public sealed record NexusAdvanceRequest(int? ToMs, int? ByMs);
public sealed record NexusDecideRequest(string? Action, decimal? StopPx, decimal? TargetPx, string? Reason, int? Confidence, int? ReplacesSeq);

/// <summary>Fachlicher Fehler des Blind-Protokolls mit HTTP-Status.</summary>
public sealed class NexusBlindException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>
/// PROJECT NEXUS – Blind Replay „Mensch vs. Algorithmus“ (§13). Serverseitiges Protokoll:
/// <list type="bullet">
/// <item>Zufällige, noch nie gespielte Sitzung aus dem Blind-Pool, NUR Registerblock DEV (doppelt geprüft: Export und hier).</item>
/// <item>Der Server liefert Daten ausschließlich bis zum gewährten Cursor; der Cursor läuft nur vorwärts und wird vor jeder
/// Datenlieferung gespeichert. Datum, Wochentag und absolute Zeit verlassen den Server erst nach Sitzungsende (Aufdecken).</item>
/// <item>Jede Entscheidung wird sofort append-only in &lt;NEXUS&gt;/blind/runs/&lt;run&gt;.jsonl geschrieben – mit vom Server
/// vergebener Cursorzeit, Wanduhrzeit und SHA-256-Hashkette über den Vordatensatz – bevor weitere Zukunft gewährt wird.
/// Nach einer Cursorbewegung ist sie unveränderlich (Ersetzen nur am selben Cursor, als neuer Datensatz).</item>
/// <item>Virtuell: keine Orders, keine Broker-Anbindung, keine Kontodaten. Der Strategiekern liest diesen Speicher nie
/// (eigener Ordner, keine API aus dem Blind-Speicher in Strategiecode).</item>
/// </list>
/// </summary>
public sealed class NexusBlindService
{
    public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";
    private readonly NexusLabService _lab;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();
    private Dictionary<string, Run>? _runs;

    public NexusBlindService(NexusLabService lab, Func<DateTimeOffset>? clock = null) { _lab = lab; _clock = clock ?? (() => DateTimeOffset.UtcNow); }

    internal sealed class Run
    {
        public required string RunId { get; init; }
        public required string SessionId { get; init; }
        public required int SessionLenMs { get; init; }
        public int StartCursorMs { get; init; }
        public int CursorMs { get; set; }
        public string Status { get; set; } = "active";
        public bool OffsetEnabled { get; init; }
        public Dictionary<string, int> Offsets { get; init; } = new(StringComparer.Ordinal);
        public string StartAt { get; init; } = "preRth";
        public string StartedUtc { get; init; } = "";
        public string? FinishedUtc { get; set; }
        public bool Early { get; set; }
        public bool Revealed { get; set; }
        public List<Decision> Decisions { get; } = new();
        public string LastHash { get; set; } = Genesis;
        public int NextSeq { get; set; }
        public string? Corrupt { get; set; }
    }

    internal sealed record Decision(int Seq, int CursorMs, string WallUtc, string Action, int? StopTicks, int? TargetTicks, decimal? StopShown,
        decimal? TargetShown, string Reason, int? Confidence, int? ReplacesSeq);

    internal sealed record SimTrade(int Seq, int Side, int DecisionMs, int StopTicks, int? TargetTicks, string State, int? EntryMs, int? EntryTicks,
        int? ExitMs, int? ExitTicks, string? ExitReason, int? Confidence, string Reason);

    // ------------------------------------------------------------------------------------------------ Hashkette
    /// <summary>SHA-256 (hex) über die kompakte JSON-Form eines Datensatzes OHNE Feld „hash“ (enthält prevHash).</summary>
    public static string RecordHash(JsonObject recordWithoutHash)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recordWithoutHash.ToJsonString()))).ToLowerInvariant();

    /// <summary>Prüft eine JSONL-Hashkette: fortlaufende seq, prevHash = Hash des Vorgängers, eigener Hash stimmt.</summary>
    public static (bool Ok, int Records, string LastHash, string? Error) VerifyChain(IEnumerable<string> lines)
    {
        var prev = Genesis; var n = 0;
        foreach (var raw in lines)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            JsonObject o;
            try { o = JsonNode.Parse(raw) as JsonObject ?? throw new JsonException("kein Objekt"); }
            catch (JsonException ex) { return (false, n, prev, $"Datensatz {n}: kein JSON ({ex.Message})"); }
            var hash = o["hash"]?.GetValue<string>();
            o.Remove("hash");
            if (o["seq"]?.GetValue<int>() != n) return (false, n, prev, $"Datensatz {n}: seq fehlt oder springt");
            if (o["prevHash"]?.GetValue<string>() != prev) return (false, n, prev, $"Datensatz {n}: prevHash passt nicht");
            if (hash is null || RecordHash(o) != hash) return (false, n, prev, $"Datensatz {n}: Hash stimmt nicht (verändert?)");
            prev = hash; n++;
        }
        return (true, n, prev, null);
    }

    private string? RunsDir => _lab.Config.BlindDir is { } b ? Path.Combine(b, "runs") : null;
    private string NowText() => _clock().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private void Append(Run r, JsonObject rec)
    {
        var dir = RunsDir ?? throw new NexusBlindException(503, "NEXUS-Datenordner nicht konfiguriert.");
        Directory.CreateDirectory(dir);
        rec["prevHash"] = r.LastHash;
        var h = RecordHash(rec);
        rec["hash"] = h;
        var bytes = Encoding.UTF8.GetBytes(rec.ToJsonString() + "\n");
        using (var fs = new FileStream(Path.Combine(dir, r.RunId + ".jsonl"), FileMode.Append, FileAccess.Write, FileShare.Read))
        {
            fs.Write(bytes);
            fs.Flush(true);                                   // auf dem Datenträger, bevor geantwortet wird
        }
        r.LastHash = h; r.NextSeq++;
    }

    private void SaveState(Run r)
    {
        var dir = RunsDir ?? throw new NexusBlindException(503, "NEXUS-Datenordner nicht konfiguriert.");
        Directory.CreateDirectory(dir);
        var p = Path.Combine(dir, r.RunId + ".state.json");
        var tmp = p + ".tmp";
        File.WriteAllText(tmp, new JsonObject
        {
            ["runId"] = r.RunId, ["cursorMs"] = r.CursorMs, ["status"] = r.Status, ["lastHash"] = r.LastHash, ["updatedUtc"] = NowText(),
        }.ToJsonString());
        File.Move(tmp, p, overwrite: true);
    }

    private Dictionary<string, Run> Runs()
    {
        if (_runs is not null) return _runs;
        var runs = new Dictionary<string, Run>(StringComparer.Ordinal);
        if (RunsDir is { } dir && Directory.Exists(dir))
            foreach (var f in Directory.GetFiles(dir, "*.jsonl"))
            {
                var id = Path.GetFileNameWithoutExtension(f);
                if (NexusLabService.ValidId(id) && LoadRun(f, id) is { } r) runs[id] = r;
            }
        return _runs = runs;
    }

    private static Run? LoadRun(string path, string id)
    {
        string[] lines;
        try { lines = File.ReadAllLines(path); } catch (IOException) { return null; }
        var chk = VerifyChain(lines);
        var recs = new List<JsonObject>();
        foreach (var l in lines.Where(x => !string.IsNullOrWhiteSpace(x)))
            try { if (JsonNode.Parse(l) is JsonObject o) recs.Add(o); } catch (JsonException) { break; }
        if (recs.Count == 0 || recs[0]["type"]?.GetValue<string>() != "start") return null;
        var s = recs[0];
        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        if (s["offsetTicks"] is JsonObject oo) foreach (var (k, v) in oo) offsets[k] = v!.GetValue<int>();
        var r = new Run
        {
            RunId = id, SessionId = s["sessionId"]!.GetValue<string>(), SessionLenMs = s["sessionLenMs"]!.GetValue<int>(),
            StartCursorMs = s["cursorMs"]!.GetValue<int>(), CursorMs = s["cursorMs"]!.GetValue<int>(), OffsetEnabled = s["offsetEnabled"]?.GetValue<bool>() ?? false,
            Offsets = offsets, StartAt = s["startAt"]?.GetValue<string>() ?? "preRth", StartedUtc = s["wallUtc"]?.GetValue<string>() ?? "",
            LastHash = chk.LastHash, NextSeq = chk.Records, Corrupt = chk.Ok ? null : chk.Error,
        };
        foreach (var o in recs.Skip(1).Take(Math.Max(0, chk.Records - 1)))
        {
            var cur = o["cursorMs"]?.GetValue<int>() ?? r.CursorMs;
            if (cur > r.CursorMs) r.CursorMs = cur;
            switch (o["type"]?.GetValue<string>())
            {
                case "decide":
                    r.Decisions.Add(new Decision(o["seq"]!.GetValue<int>(), cur, o["wallUtc"]?.GetValue<string>() ?? "", o["action"]!.GetValue<string>(),
                        o["stopTicksTrue"]?.GetValue<int>(), o["targetTicksTrue"]?.GetValue<int>(), o["stopPx"]?.GetValue<decimal>(), o["targetPx"]?.GetValue<decimal>(),
                        o["reason"]?.GetValue<string>() ?? "", o["confidence"]?.GetValue<int>(), o["replacesSeq"]?.GetValue<int>()));
                    break;
                case "finish": r.Status = "finished"; r.FinishedUtc = o["wallUtc"]?.GetValue<string>(); r.Early = o["early"]?.GetValue<bool>() ?? false; break;
                case "reveal": r.Revealed = true; break;
            }
        }
        var sp = Path.ChangeExtension(path, ".state.json");
        try
        {
            if (File.Exists(sp) && JsonNode.Parse(File.ReadAllText(sp))?["cursorMs"] is JsonValue cv && cv.TryGetValue<int>(out var c) && c > r.CursorMs)
                r.CursorMs = Math.Min(c, r.SessionLenMs);         // gewährter Cursor überlebt einen Neustart (nie kleiner)
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return r;
    }

    // ------------------------------------------------------------------------------------------------ Pool
    /// <summary>Zulässige Blind-Sitzungen: Eintrag in mapping.json, Paket mit pool = blind, reguläre Sitzung, Tag im Block DEV.</summary>
    internal List<NexusLabService.IndexEntry> EligibleSessions()
    {
        var list = new List<NexusLabService.IndexEntry>();
        foreach (var e in _lab.BlindMapping())
        {
            if (!_lab.Config.IsDev(e.Day)) continue;                    // VAL/FINAL/CMP/FWD und Y2019/Y2020 nie
            var meta = _lab.PackageDir(e.Id) is { } d ? NexusSessionPackage.ReadMeta(d) : null;
            if (meta?["pool"]?.GetValue<string>() != "blind" || meta["sessionKind"]?.GetValue<string>() != "REGULAR") continue;
            list.Add(e);
        }
        return list;
    }

    private NexusSessionPackage Pkg(Run r)
    {
        try { return _lab.Package(r.SessionId) ?? throw new NexusBlindException(404, "Sitzungspaket fehlt."); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or KeyNotFoundException or InvalidOperationException or OverflowException)
        { throw new NexusBlindException(422, "Sitzungspaket ungültig: " + ex.Message); }
    }

    private Run GetRun(string runId)
    {
        if (!NexusLabService.ValidId(runId)) throw new NexusBlindException(400, "Ungültige Lauf-Kennung.");
        if (!Runs().TryGetValue(runId, out var r)) throw new NexusBlindException(404, "Lauf nicht gefunden.");
        if (r.Corrupt is not null) throw new NexusBlindException(409, "Protokoll dieses Laufs ist beschädigt: " + r.Corrupt);
        return r;
    }

    private Run ActiveRun(string runId)
    {
        var r = GetRun(runId);
        if (r.Status != "active") throw new NexusBlindException(409, "Die Sitzung ist beendet – keine weiteren Entscheidungen oder Daten.");
        return r;
    }

    private int OffsetTicks(string instr, NexusSessionPackage pkg)
    {
        if (!_lab.Config.OffsetBands.TryGetValue(instr, out var band) || !pkg.Instruments.TryGetValue(instr, out var ins)) return 0;
        decimal unit = _lab.Config.OffsetUnitPoints, tick = ins.TickSize;
        var lo = (int)Math.Ceiling(band.Lo / unit); var hi = (int)Math.Floor(band.Hi / unit);
        if (hi < lo) return 0;
        var target = RandomNumberGenerator.GetInt32(lo, hi + 1) * unit;
        var trueOpen = pkg.FirstPrice(instr) * tick;
        var offPts = target - Math.Round(trueOpen / unit, MidpointRounding.AwayFromZero) * unit;   // ganzzahliges Vielfaches von unit
        return (int)(offPts / tick);
    }

    // ------------------------------------------------------------------------------------------------ Protokoll
    public JsonObject Status()
    {
        lock (_gate)
        {
            var runs = Runs();
            var pool = EligibleSessions();
            var played = runs.Values.Select(r => r.SessionId).ToHashSet(StringComparer.Ordinal);
            var map = _lab.BlindMapping().ToDictionary(e => e.Id, StringComparer.Ordinal);
            var active = runs.Values.FirstOrDefault(r => r.Status == "active" && r.Corrupt is null);
            var list = new JsonArray();
            foreach (var r in runs.Values.OrderBy(x => x.StartedUtc, StringComparer.Ordinal))
            {
                var o = new JsonObject
                {
                    ["runId"] = r.RunId, ["status"] = r.Corrupt is not null ? "beschädigt" : r.Status, ["startedUtc"] = r.StartedUtc,
                    ["finishedUtc"] = r.FinishedUtc, ["decisions"] = r.Decisions.Count, ["early"] = r.Early,
                };
                if (r.Status == "finished" && r.Revealed && map.TryGetValue(r.SessionId, out var e))
                { o["day"] = NexusDecisionLog.DayText(e.Day); o["weekday"] = NexusLabService.WeekdayDe(e.Day); o["sessionId"] = r.SessionId; }
                list.Add(o);
            }
            return new JsonObject
            {
                ["configured"] = _lab.Config.Root is not null, ["devBlock"] = _lab.Config.DevFrom is { } a && _lab.Config.DevTo is { } b ? $"{NexusDecisionLog.DayText(a)}..{NexusDecisionLog.DayText(b)}" : null,
                ["costsOk"] = _lab.Config.Costs is not null, ["costsError"] = _lab.Config.CostError,
                ["progress"] = ProgressJson(runs), ["poolSize"] = pool.Count, ["available"] = pool.Count(e => !played.Contains(e.Id)),
                ["active"] = active is null ? null : new JsonObject { ["runId"] = active.RunId, ["cursorMs"] = active.CursorMs, ["sessionLenMs"] = active.SessionLenMs, ["startedUtc"] = active.StartedUtc },
                ["runs"] = list,
            };
        }
    }

    private JsonObject ProgressJson(Dictionary<string, Run>? runs = null)
    {
        runs ??= Runs();
        var done = runs.Values.Count(r => r.Status == "finished" && r.Corrupt is null);
        return new JsonObject { ["finished"] = done, ["target"] = _lab.Config.TargetSessions, ["early"] = runs.Values.Count(r => r.Status == "finished" && r.Early) };
    }

    /// <summary>Undurchsichtige Kennungen des Blind-Pools (ohne Datum) und ob schon gespielt.</summary>
    public JsonObject Sessions()
    {
        lock (_gate)
        {
            var played = Runs().Values.Select(r => r.SessionId).ToHashSet(StringComparer.Ordinal);
            return new JsonObject { ["items"] = new JsonArray(EligibleSessions().OrderBy(e => e.Id, StringComparer.Ordinal)
                .Select(e => (JsonNode)new JsonObject { ["id"] = e.Id, ["played"] = played.Contains(e.Id) }).ToArray()) };
        }
    }

    /// <summary>Ids aller aufgedeckten Blind-Sitzungen (für die Lab-Liste).</summary>
    public IReadOnlySet<string> RevealedSessionIds()
    {
        lock (_gate) return Runs().Values.Where(r => r.Status == "finished" && r.Revealed && r.Corrupt is null).Select(r => r.SessionId).ToHashSet(StringComparer.Ordinal);
    }

    public byte[] Start(NexusStartRequest req)
    {
        lock (_gate)
        {
            if (_lab.Config.Root is null) throw new NexusBlindException(503, "NEXUS-Datenordner nicht konfiguriert.");
            var runs = Runs();
            if (runs.Values.FirstOrDefault(r => r.Status == "active" && r.Corrupt is null) is { } active) return WindowResponse(active, 0, active.CursorMs, true);
            if (_lab.Config.DevFrom is null) throw new NexusBlindException(503, "Forschungsregister (research_split.json) nicht gefunden – Blind Replay gesperrt.");
            if (_lab.Config.Costs is null) throw new NexusBlindException(503, "Kosten nicht konfiguriert: " + _lab.Config.CostError);
            var played = runs.Values.Select(r => r.SessionId).ToHashSet(StringComparer.Ordinal);
            var pool = EligibleSessions().Where(e => !played.Contains(e.Id)).ToList();
            if (pool.Count == 0)
                throw new NexusBlindException(409, "Keine ungespielte Blind-Sitzung verfügbar. Weitere DEV-Sitzungen exportieren: research/nexus/session_export.py pick --pool blind --n 8 --seed …");
            var pick = pool[RandomNumberGenerator.GetInt32(pool.Count)];
            var pkg = _lab.Package(pick.Id) ?? throw new NexusBlindException(404, "Sitzungspaket fehlt.");
            if (pkg.Pool != "blind") throw new NexusBlindException(409, "Paket gehört nicht zum Blind-Pool.");
            var offsetOn = req.PriceOffset ?? true;
            var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var n in pkg.Instruments.Keys) offsets[n] = offsetOn ? OffsetTicks(n, pkg) : 0;
            var startAt = req.StartAt == "session" ? "session" : "preRth";
            var startMs = startAt == "session" ? 0 : Math.Max(0, (pkg.RthOpenMs - _lab.Config.PreRthMinutes * 60_000) / 1000 * 1000);
            var run = new Run
            {
                RunId = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant(), SessionId = pick.Id, SessionLenMs = pkg.SessionLenMs,
                StartCursorMs = startMs, CursorMs = startMs, OffsetEnabled = offsetOn, Offsets = offsets, StartAt = startAt, StartedUtc = NowText(),
            };
            var c = _lab.Config.Costs;
            Append(run, new JsonObject
            {
                ["seq"] = 0, ["type"] = "start", ["runId"] = run.RunId, ["sessionId"] = run.SessionId, ["cursorMs"] = startMs, ["wallUtc"] = run.StartedUtc,
                ["sessionLenMs"] = pkg.SessionLenMs, ["startAt"] = startAt, ["offsetEnabled"] = offsetOn,
                ["offsetTicks"] = new JsonObject(offsets.Select(kv => new KeyValuePair<string, JsonNode?>(kv.Key, kv.Value))),
                ["block"] = "DEV", ["costs"] = new JsonObject { ["feePerSideUsd"] = c.FeePerSideUsd, ["slippageTicksPerSide"] = c.SlippageTicksPerSide, ["tickValue"] = c.TickValue, ["contracts"] = c.Contracts },
            });
            runs[run.RunId] = run;
            SaveState(run);
            return WindowResponse(run, 0, startMs, false);
        }
    }

    public byte[] Advance(string runId, NexusAdvanceRequest req)
    {
        lock (_gate)
        {
            var r = ActiveRun(runId);
            long want = req.ToMs ?? (long)r.CursorMs + (req.ByMs ?? 1000);
            var target = (int)Math.Clamp(want / 1000 * 1000, r.CursorMs, r.SessionLenMs);   // nur vorwärts, volle Sekunden
            var old = r.CursorMs;
            if (target > old) { r.CursorMs = target; SaveState(r); }                       // erst speichern, dann liefern
            return WindowResponse(r, old, r.CursorMs, false);
        }
    }

    /// <summary>Alles bis zum gewährten Cursor (z. B. nach Neuladen der Seite); nach dem Ende auf Wunsch die ganze Sitzung.</summary>
    public byte[] Window(string runId, bool full)
    {
        lock (_gate)
        {
            var r = GetRun(runId);
            var to = full && r.Status == "finished" ? r.SessionLenMs : r.CursorMs;
            return WindowResponse(r, 0, to, true);
        }
    }

    private byte[] WindowResponse(Run r, int fromMs, int toMs, bool resumed)
    {
        var pkg = Pkg(r);
        return _lab.WindowJson(pkg, fromMs, toMs, r.Offsets, fromMs == 0, w =>
        {
            w.WriteString("mode", "blind");
            w.WriteString("runId", r.RunId);
            w.WriteNumber("cursorMs", r.CursorMs);
            w.WriteString("status", r.Status);
            w.WriteBoolean("resumed", resumed);
            w.WriteBoolean("priceOffset", r.OffsetEnabled);
            w.WriteBoolean("ended", r.CursorMs >= r.SessionLenMs);
            w.WriteNumber("startCursorMs", r.StartCursorMs);
            w.WritePropertyName("position"); PositionJson(r, pkg, Math.Min(toMs, r.CursorMs)).WriteTo(w);
            w.WritePropertyName("decisions"); DecisionsJson(r).WriteTo(w);
            w.WritePropertyName("progress"); ProgressJson().WriteTo(w);
        });
    }

    private static IReadOnlyList<Decision> Effective(Run r, int? excludeSeq = null)
    {
        var replaced = r.Decisions.Where(d => d.ReplacesSeq is not null).Select(d => d.ReplacesSeq!.Value).ToHashSet();
        if (excludeSeq is { } x) replaced.Add(x);
        return r.Decisions.Where(d => !replaced.Contains(d.Seq)).OrderBy(d => d.Seq).ToList();
    }

    private int Slip() => (int)Math.Round(_lab.Config.Costs?.SlippageTicksPerSide ?? 0m, MidpointRounding.AwayFromZero);

    public JsonObject Decide(string runId, NexusDecideRequest req)
    {
        lock (_gate)
        {
            var r = ActiveRun(runId);
            var pkg = Pkg(r);
            var mnq = pkg.Instruments["MNQ"];
            var tick = mnq.TickSize; var off = r.Offsets.GetValueOrDefault("MNQ");
            var action = (req.Action ?? "").Trim().ToLowerInvariant();
            if (action is not ("long" or "short" or "skip" or "exit")) throw new NexusBlindException(400, "Entscheidung muss long, short, skip oder exit sein.");
            var reason = (req.Reason ?? "").Trim();
            if (reason.Length > 1000) throw new NexusBlindException(400, "Begründung höchstens 1000 Zeichen.");
            if (req.Confidence is { } cf && (cf < 1 || cf > 5)) throw new NexusBlindException(400, "Sicherheit muss zwischen 1 und 5 liegen.");
            if (action != "exit" && req.Confidence is null) throw new NexusBlindException(400, "Sicherheit (1–5) angeben.");
            Decision? replaced = null;
            if (req.ReplacesSeq is { } rs)
            {
                replaced = r.Decisions.FirstOrDefault(d => d.Seq == rs) ?? throw new NexusBlindException(404, "Zu ersetzende Entscheidung nicht gefunden.");
                if (replaced.CursorMs != r.CursorMs) throw new NexusBlindException(409, "Entscheidung ist unveränderlich – der Cursor ist seit ihr weitergelaufen.");
                if (r.Decisions.Any(d => d.ReplacesSeq == rs)) throw new NexusBlindException(409, "Diese Entscheidung wurde bereits ersetzt.");
            }
            var sims = Simulate(mnq, Effective(r, replaced?.Seq), r.CursorMs, r.SessionLenMs, Slip());
            var open = sims.LastOrDefault(s => s.State is "open" or "pending");
            int? stopT = null, targetT = null;
            if (action is "long" or "short")
            {
                if (open is not null) throw new NexusBlindException(409, "Es ist bereits eine virtuelle Position offen (erst Ausstieg markieren oder Stopp/Ziel abwarten).");
                if (req.StopPx is not { } sp) throw new NexusBlindException(400, "Stopp angeben.");
                stopT = TrueTicks(sp, tick, off);
                if (req.TargetPx is { } tp) targetT = TrueTicks(tp, tick, off);
                var lastIdx = mnq.SecKnown(r.CursorMs) - 1;
                if (lastIdx < 0) throw new NexusBlindException(409, "Noch kein Kurs bekannt.");
                var last = mnq.Sec["c"][lastIdx];
                var side = action == "long" ? 1 : -1;
                if (side == 1 ? stopT >= last : stopT <= last) throw new NexusBlindException(400, side == 1 ? "Long: Stopp muss unter dem letzten Kurs liegen." : "Short: Stopp muss über dem letzten Kurs liegen.");
                if (targetT is { } tt && (side == 1 ? tt <= last : tt >= last)) throw new NexusBlindException(400, side == 1 ? "Long: Ziel muss über dem letzten Kurs liegen." : "Short: Ziel muss unter dem letzten Kurs liegen.");
            }
            if (action == "exit")
            {
                if (open is null) throw new NexusBlindException(409, "Keine offene virtuelle Position.");
                if (open.State == "pending") throw new NexusBlindException(409, "Der Einstieg ist noch nicht ausgeführt (nächste Sekunde abwarten).");
            }
            var now = NowText();
            var seq = r.NextSeq;
            var rec = new JsonObject
            {
                ["seq"] = seq, ["type"] = "decide", ["runId"] = r.RunId, ["cursorMs"] = r.CursorMs, ["wallUtc"] = now, ["action"] = action,
                ["stopPx"] = action is "long" or "short" ? req.StopPx : null, ["targetPx"] = action is "long" or "short" ? req.TargetPx : null,
                ["stopTicksTrue"] = stopT, ["targetTicksTrue"] = targetT, ["reason"] = reason, ["confidence"] = req.Confidence, ["replacesSeq"] = req.ReplacesSeq,
            };
            Append(r, rec);                                                         // gespeichert, bevor irgendetwas weiterläuft
            r.Decisions.Add(new Decision(seq, r.CursorMs, now, action, stopT, targetT, action is "long" or "short" ? req.StopPx : null,
                action is "long" or "short" ? req.TargetPx : null, reason, req.Confidence, req.ReplacesSeq));
            return new JsonObject
            {
                ["ok"] = true, ["seq"] = seq, ["cursorMs"] = r.CursorMs, ["wallUtc"] = now, ["hash"] = r.LastHash,
                ["position"] = PositionJson(r, pkg, r.CursorMs), ["decisions"] = DecisionsJson(r),
            };
        }
    }

    private static int TrueTicks(decimal shownPx, decimal tick, int offsetTicks)
    {
        var q = shownPx / tick;
        if (shownPx <= 0 || q != decimal.Truncate(q)) throw new NexusBlindException(400, $"Preis {shownPx.ToString(CultureInfo.InvariantCulture)} liegt nicht auf dem Tickraster.");
        return checked((int)q - offsetTicks);
    }

    public JsonObject Finish(string runId)
    {
        lock (_gate)
        {
            var r = ActiveRun(runId);
            var now = NowText();
            var early = r.CursorMs < r.SessionLenMs;
            Append(r, new JsonObject { ["seq"] = r.NextSeq, ["type"] = "finish", ["runId"] = r.RunId, ["cursorMs"] = r.CursorMs, ["wallUtc"] = now, ["early"] = early });
            r.Status = "finished"; r.FinishedUtc = now; r.Early = early;
            SaveState(r);
            return new JsonObject { ["ok"] = true, ["status"] = r.Status, ["early"] = early, ["progress"] = ProgressJson() };
        }
    }

    public JsonObject Verify(string runId)
    {
        lock (_gate)
        {
            if (!NexusLabService.ValidId(runId) || RunsDir is null) throw new NexusBlindException(400, "Ungültige Lauf-Kennung.");
            var p = Path.Combine(RunsDir, runId + ".jsonl");
            if (!File.Exists(p)) throw new NexusBlindException(404, "Lauf nicht gefunden.");
            var v = VerifyChain(File.ReadAllLines(p));
            return new JsonObject { ["ok"] = v.Ok, ["records"] = v.Records, ["lastHash"] = v.LastHash, ["error"] = v.Error };
        }
    }

    // ------------------------------------------------------------------------------------------------ Virtuelle Trades
    /// <summary>
    /// Virtuelle MNQ-Trades aus den Entscheidungen, nur mit Mikrobalken, die bei <paramref name="horizonMs"/> bekannt sind.
    /// Einstieg: Eröffnung der ersten Sekunde ab dem Entscheidungs-Cursor ± Slippage. Stopp vor Ziel in derselben Sekunde
    /// (konservativ); Kurslücke über den Stopp: Ausstieg zur Eröffnung. Jede Ausführung (Ein- und Ausstieg) mit Slippage.
    /// Am Sitzungsende (Horizont = Sitzungslänge) wird zum letzten Kurs geschlossen.
    /// </summary>
    internal static List<SimTrade> Simulate(NexusInstrument m, IReadOnlyList<Decision> eff, int horizonMs, int sessionLenMs, int slip)
    {
        var S = m.Sec["s"]; var O = m.Sec["o"]; var H = m.Sec["h"]; var L = m.Sec["l"]; var C = m.Sec["c"];
        var known = m.SecKnown(horizonMs);
        var res = new List<SimTrade>();
        for (var k = 0; k < eff.Count; k++)
        {
            var d = eff[k];
            if (d.Action is not ("long" or "short") || d.StopTicks is not { } stop) continue;
            var side = d.Action == "long" ? 1 : -1;
            int? exitDecisionMs = null;
            for (var j = k + 1; j < eff.Count; j++)
            {
                if (eff[j].Action is "long" or "short") break;
                if (eff[j].Action == "exit") { exitDecisionMs = eff[j].CursorMs; break; }
            }
            var e = m.SecKnown(d.CursorMs);
            if (e >= known)
            {
                res.Add(new SimTrade(d.Seq, side, d.CursorMs, stop, d.TargetTicks, "pending", null, null, null, null, null, d.Confidence, d.Reason));
                continue;
            }
            var entry = O[e] + side * slip;
            var xIdx = exitDecisionMs is { } xm ? m.SecKnown(xm) : int.MaxValue;
            int? exitIdx = null; int exitRaw = 0; string? why = null;
            for (var i = e; i < known; i++)
            {
                if (i == xIdx) { exitIdx = i; exitRaw = O[i]; why = "manuell"; break; }
                if (side == 1)
                {
                    if (O[i] <= stop) { exitIdx = i; exitRaw = O[i]; why = "stop"; break; }
                    if (L[i] <= stop) { exitIdx = i; exitRaw = stop; why = "stop"; break; }
                    if (d.TargetTicks is { } tg && H[i] >= tg) { exitIdx = i; exitRaw = tg; why = "target"; break; }
                }
                else
                {
                    if (O[i] >= stop) { exitIdx = i; exitRaw = O[i]; why = "stop"; break; }
                    if (H[i] >= stop) { exitIdx = i; exitRaw = stop; why = "stop"; break; }
                    if (d.TargetTicks is { } tg && L[i] <= tg) { exitIdx = i; exitRaw = tg; why = "target"; break; }
                }
            }
            if (exitIdx is null && horizonMs >= sessionLenMs && known > 0)
            { exitIdx = known - 1; exitRaw = C[known - 1]; why = "session_end"; }
            if (exitIdx is { } xi)
                res.Add(new SimTrade(d.Seq, side, d.CursorMs, stop, d.TargetTicks, "closed", S[e] * 1000, entry, why == "session_end" ? sessionLenMs : S[xi] * 1000,
                    exitRaw - side * slip, why, d.Confidence, d.Reason));
            else
                res.Add(new SimTrade(d.Seq, side, d.CursorMs, stop, d.TargetTicks, "open", S[e] * 1000, entry, null, null, null, d.Confidence, d.Reason));
        }
        return res;
    }

    private (decimal Gross, decimal Fees, decimal Net)? Pnl(SimTrade t)
    {
        if (t.State != "closed" || _lab.Config.Costs is not { } c || t.EntryTicks is not { } en || t.ExitTicks is not { } ex) return null;
        var gross = (ex - en) * t.Side * c.TickValue * c.Contracts;
        var fees = 2 * c.FeePerSideUsd * c.Contracts;
        return (gross, fees, gross - fees);
    }

    private JsonObject TradeJson(SimTrade t, decimal tick, int off, bool withTrue)
    {
        decimal? Px(int? ticks, int o) => ticks is { } x ? (x + o) * tick : null;
        var o = new JsonObject
        {
            ["seq"] = t.Seq, ["side"] = t.Side, ["state"] = t.State, ["decisionMs"] = t.DecisionMs, ["entryMs"] = t.EntryMs, ["entryPx"] = Px(t.EntryTicks, off),
            ["stopPx"] = Px(t.StopTicks, off), ["targetPx"] = Px(t.TargetTicks, off), ["exitMs"] = t.ExitMs, ["exitPx"] = Px(t.ExitTicks, off),
            ["exitReason"] = t.ExitReason, ["confidence"] = t.Confidence, ["reason"] = t.Reason,
        };
        if (Pnl(t) is { } p) { o["grossUsd"] = p.Gross; o["feesUsd"] = p.Fees; o["netUsd"] = p.Net; }
        if (withTrue)
        {
            o["entryPxTrue"] = Px(t.EntryTicks, 0); o["stopPxTrue"] = Px(t.StopTicks, 0); o["targetPxTrue"] = Px(t.TargetTicks, 0); o["exitPxTrue"] = Px(t.ExitTicks, 0);
        }
        return o;
    }

    private JsonObject PositionJson(Run r, NexusSessionPackage pkg, int horizonMs)
    {
        var mnq = pkg.Instruments["MNQ"];
        var off = r.Offsets.GetValueOrDefault("MNQ");
        var sims = Simulate(mnq, Effective(r), horizonMs, r.SessionLenMs, Slip());
        var trades = new JsonArray(sims.Select(t => (JsonNode)TradeJson(t, mnq.TickSize, off, false)).ToArray());
        var open = sims.LastOrDefault(s => s.State is "open" or "pending");
        decimal realized = 0; foreach (var t in sims) if (Pnl(t) is { } p) realized += p.Net;
        var lastIdx = mnq.SecKnown(horizonMs) - 1;
        int? openTicks = open is { State: "open", EntryTicks: { } en } && lastIdx >= 0 ? (mnq.Sec["c"][lastIdx] - en) * open.Side : null;
        return new JsonObject
        {
            ["open"] = open is not null, ["openState"] = open?.State, ["openTicks"] = openTicks, ["realizedNetUsd"] = realized, ["trades"] = trades,
        };
    }

    private static JsonArray DecisionsJson(Run r)
    {
        var replaced = r.Decisions.Where(d => d.ReplacesSeq is not null).Select(d => d.ReplacesSeq!.Value).ToHashSet();
        return new JsonArray(r.Decisions.OrderBy(d => d.Seq).Select(d => (JsonNode)new JsonObject
        {
            ["seq"] = d.Seq, ["cursorMs"] = d.CursorMs, ["wallUtc"] = d.WallUtc, ["action"] = d.Action, ["stopPx"] = d.StopShown, ["targetPx"] = d.TargetShown,
            ["reason"] = d.Reason, ["confidence"] = d.Confidence, ["replacesSeq"] = d.ReplacesSeq, ["replaced"] = replaced.Contains(d.Seq),
            ["editable"] = d.CursorMs == r.CursorMs && r.Status == "active" && !replaced.Contains(d.Seq),
        }).ToArray());
    }

    // ------------------------------------------------------------------------------------------------ Aufdecken + Vergleich
    public JsonObject Reveal(string runId)
    {
        lock (_gate)
        {
            var r = GetRun(runId);
            if (r.Status != "finished") throw new NexusBlindException(409, "Aufdecken erst nach Sitzungsende.");
            var entry = _lab.BlindMapping().FirstOrDefault(e => e.Id == r.SessionId) ?? throw new NexusBlindException(404, "Sitzung nicht im Blind-Pool.");
            if (!r.Revealed)
            {
                Append(r, new JsonObject { ["seq"] = r.NextSeq, ["type"] = "reveal", ["runId"] = r.RunId, ["cursorMs"] = r.CursorMs, ["wallUtc"] = NowText() });
                r.Revealed = true;
                SaveState(r);
            }
            var pkg = Pkg(r);
            var mnq = pkg.Instruments["MNQ"]; var tick = mnq.TickSize; var off = r.Offsets.GetValueOrDefault("MNQ");
            var user = Simulate(mnq, Effective(r), r.SessionLenMs, r.SessionLenMs, Slip());
            var userNet = user.Select(Pnl).Where(p => p is not null).Sum(p => p!.Value.Net);
            var eff = Effective(r);
            var c = _lab.Config.Costs!;
            var res = new JsonObject
            {
                ["runId"] = r.RunId, ["sessionId"] = r.SessionId, ["day"] = NexusDecisionLog.DayText(entry.Day), ["weekday"] = NexusLabService.WeekdayDe(entry.Day),
                ["anchorUtcMs"] = entry.StartNs / 1_000_000, ["early"] = r.Early, ["finishedCursorMs"] = r.CursorMs,
                ["priceOffset"] = new JsonObject
                {
                    ["enabled"] = r.OffsetEnabled,
                    ["ticks"] = new JsonObject(r.Offsets.Select(kv => new KeyValuePair<string, JsonNode?>(kv.Key, kv.Value))),
                    ["points"] = new JsonObject(r.Offsets.Select(kv => new KeyValuePair<string, JsonNode?>(kv.Key, kv.Value * pkg.Instruments[kv.Key].TickSize))),
                },
                ["costs"] = new JsonObject
                {
                    ["feePerSideUsd"] = c.FeePerSideUsd, ["slippageTicksPerSide"] = c.SlippageTicksPerSide, ["tickValue"] = c.TickValue, ["tickSize"] = c.TickSize,
                    ["contracts"] = c.Contracts, ["source"] = c.Source,
                },
                ["user"] = new JsonObject
                {
                    ["trades"] = new JsonArray(user.Select(t => (JsonNode)TradeJson(t, tick, off, true)).ToArray()), ["netUsd"] = userNet,
                    ["decisions"] = eff.Count, ["skips"] = eff.Count(d => d.Action == "skip"),
                },
            };
            var (found, log, errs) = _lab.LoadDecisionLog(r.SessionId, entry.Day, entry.StartNs, pkg);
            if (!found) { res["bot"] = new JsonObject { ["available"] = false, ["reason"] = NexusLabService.NoDecisions }; res["comparison"] = new JsonObject { ["available"] = false, ["reason"] = NexusLabService.NoDecisions }; }
            else if (log is null)
            {
                res["bot"] = new JsonObject { ["available"] = false, ["invalid"] = true, ["reason"] = "Entscheidungsprotokoll abgelehnt (Formfehler)", ["errors"] = new JsonArray(errs.Select(x => (JsonNode)x).ToArray()) };
                res["comparison"] = new JsonObject { ["available"] = false, ["reason"] = "Entscheidungsprotokoll ungültig" };
            }
            else
            {
                var bot = log.ToClient(entry.StartNs, off, tick, true);
                var truth = log.ToClient(entry.StartNs, 0, tick, true)["trades"]!.AsArray();
                var bt = bot["trades"]!.AsArray();
                for (var i = 0; i < bt.Count; i++)
                    foreach (var k in new[] { "entryPx", "stopPx", "targetPx", "exitPx" }) bt[i]![k + "True"] = truth[i]![k]?.DeepClone();
                bot["netUsd"] = log.Trades.Sum(t => t.NetUsd);
                res["bot"] = bot;
                res["comparison"] = Compare(user, log, entry.StartNs, tick);
            }
            res["chain"] = Verify(r.RunId);
            res["progress"] = ProgressJson();
            return res;
        }
    }

    private JsonObject Compare(List<SimTrade> user, NexusDecisionLog log, long anchorNs, decimal tick)
    {
        var closed = user.Where(u => u.State == "closed").ToList();
        bool Overlaps(long a0, long a1) => closed.Any(u => u.EntryMs <= a1 && (u.ExitMs ?? int.MaxValue) >= a0);
        decimal missed = 0, avoided = 0;
        var pairs = new JsonArray(); var botOnly = new JsonArray();
        var usedUser = new HashSet<int>();
        for (var i = 0; i < log.Trades.Count; i++)
        {
            var b = log.Trades[i];
            long be = NexusDecisionLog.RelMs(b.EntryT, anchorNs), bx = NexusDecisionLog.RelMs(b.ExitT, anchorNs);
            var overlap = Overlaps(be, bx);
            if (!overlap) { if (b.NetUsd > 0) missed += b.NetUsd; else avoided += -b.NetUsd; }
            var u = closed.Where(x => x.Side == b.Side && !usedUser.Contains(x.Seq) && Math.Abs((long)x.EntryMs!.Value - be) <= 30 * 60_000)
                .OrderBy(x => Math.Abs((long)x.EntryMs!.Value - be)).FirstOrDefault();
            var botEntryTicks = (int)(b.EntryPx / tick); var botStopDist = (int)Math.Abs((b.EntryPx - b.StopPx) / tick);
            if (u is null) { botOnly.Add(new JsonObject { ["botIndex"] = i, ["side"] = b.Side, ["entryMs"] = be, ["netUsd"] = b.NetUsd, ["userHadPosition"] = overlap }); continue; }
            usedUser.Add(u.Seq);
            pairs.Add(new JsonObject
            {
                ["botIndex"] = i, ["userSeq"] = u.Seq, ["side"] = b.Side, ["entryDeltaS"] = (u.EntryMs!.Value - be) / 1000.0,
                ["entryDeltaTicks"] = (u.EntryTicks!.Value - botEntryTicks) * b.Side,               // > 0: Mensch ungünstiger eingestiegen
                ["stopDistUserTicks"] = Math.Abs(u.EntryTicks.Value - u.StopTicks), ["stopDistBotTicks"] = botStopDist,
                ["netUserUsd"] = Pnl(u)?.Net, ["netBotUsd"] = b.NetUsd,
            });
        }
        var userOnly = new JsonArray(closed.Where(x => !usedUser.Contains(x.Seq)).Select(x => (JsonNode)new JsonObject
        { ["userSeq"] = x.Seq, ["side"] = x.Side, ["entryMs"] = x.EntryMs, ["netUsd"] = Pnl(x)?.Net }).ToArray());
        var userNet = closed.Select(Pnl).Where(p => p is not null).Sum(p => p!.Value.Net);
        var botNet = log.Trades.Sum(t => t.NetUsd);
        return new JsonObject
        {
            ["available"] = true, ["missedGainsUsd"] = missed, ["avoidedLossesUsd"] = avoided, ["userNetUsd"] = userNet, ["botNetUsd"] = botNet,
            ["netDiffUsd"] = userNet - botNet, ["pairs"] = pairs, ["botOnly"] = botOnly, ["userOnly"] = userOnly,
            ["matchWindowMinutes"] = 30,
            ["note"] = "Bot-Netto laut Strategiekern (eigene Kostenannahme im Protokoll); Mensch-Netto mit config/nexus (Gebühr je Seite, Slippage je Ausführung).",
        };
    }
}
