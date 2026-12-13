using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TradingBot.Alpha;

namespace TradingBot.AlphaLab;

public sealed record StudyCandidate(string Hash, string Label, string Group, string Why);
public sealed record StudyAnalysis(string Verdict, List<string> Summary, Dictionary<string, object> Sections, List<StudyCandidate> Candidates, int ExtraTrials = 0);
public sealed record StudyPrereg(string Id, string Title, string Hypothesis, string SearchSpace, int MaxTrials, string Budget, string Abort, string Selection, string Validation,
    string ArmsHash, int Arms, string RegisteredUtc, string Engine, string Signals, string Data);
public sealed record StudyReport(string Id, string Title, StudyPrereg Prereg, int Total, int Done, double Seconds, string Verdict, List<string> Summary,
    Dictionary<string, object> Sections, List<StudyCandidate> Candidates, string CreatedUtc, string DataVersion, string Engine, bool Stopped);

public sealed class StudyContext
{
    public required StudyDef Def { get; init; }
    public required AlphaRunner Runner { get; init; }
    public required List<(StudyArm Arm, AlphaResult Res)> Results { get; init; }
    public required AlphaRegistry Registry { get; init; }
    public int Extra { get; private set; }

    /// <summary>Zusätzlicher (nach Regel festgelegter) Versuch, z. B. Kostenstress der gewählten Zelle – wird gespeichert und als Versuch der Familie gezählt.</summary>
    public AlphaResult RunExtra(AlphaSpec spec)
    {
        var hash = AlphaHash.Of(spec, Runner.Data.Version);
        var r = Registry.Full(hash) ?? Runner.Run(spec);
        Registry.Put(Def.Id, new[] { r }, Runner.Data.Version, keepFull: true);
        Extra++;
        return r;
    }
}

public static class StudyRunner
{
    public static StudyReport Run(StudyDef def, AlphaRunner runner, AlphaRegistry reg, AlphaControl ctl, int threads, string runsDir, JsonSerializerOptions json)
    {
        var sw = Stopwatch.StartNew();
        var arms = def.Arms(runner);
        if (arms.Count > def.MaxTrials) throw new InvalidOperationException($"{def.Id}: {arms.Count} Versuche > registrierte Maximalzahl {def.MaxTrials}.");
        string armsHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", arms.Select(a => a.Group + "|" + a.Cell + "|" + a.Spec.ToJson())))))[..16];
        var dir = Path.Combine(runsDir, def.Id); Directory.CreateDirectory(dir);
        var preregPath = Path.Combine(dir, "prereg.json");
        var prereg = new StudyPrereg(def.Id, def.Title, def.Hypothesis, def.SearchSpace, def.MaxTrials, def.Budget, def.Abort, def.Selection, def.Validation, armsHash, arms.Count,
            DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"), AlphaHash.EngineVersion, AlphaSignals.Version, runner.Data.Version);
        if (File.Exists(preregPath))
        {
            var old = JsonSerializer.Deserialize<StudyPrereg>(File.ReadAllText(preregPath))!;
            bool same = old.Hypothesis == prereg.Hypothesis && old.SearchSpace == prereg.SearchSpace && old.Selection == prereg.Selection && old.Validation == prereg.Validation
                        && old.ArmsHash == prereg.ArmsHash && old.Data == prereg.Data;
            if (!same) throw new InvalidOperationException($"{def.Id}: Registrierung weicht von {preregPath} ab – Auswahlregeln dürfen nach der Registrierung nicht geändert werden. " +
                "Neue Studie mit neuer ID anlegen.");
            prereg = old;
        }
        else File.WriteAllText(preregPath, JsonSerializer.Serialize(prereg, json));
        reg.PutStudy(new AlphaStudyRow(def.Id, def.Title, "läuft", JsonSerializer.Serialize(prereg), prereg.RegisteredUtc, arms.Count, 0, null));

        // ---- Versuche rechnen (vorhandene Hashes werden geladen, nicht neu gerechnet); Blöcke → Checkpoint in der Registry
        var have = reg.Hashes();
        var results = new ConcurrentDictionary<int, AlphaResult>();
        var todo = new List<int>();
        for (int i = 0; i < arms.Count; i++)
        {
            var h = AlphaHash.Of(arms[i].Spec, runner.Data.Version);
            if (have.Contains(h) && reg.Full(h) is { } r) results[i] = r; else todo.Add(i);
        }
        int done0 = results.Count; bool stopped = false;
        const int block = 200;
        for (int b = 0; b < todo.Count; b += block)
        {
            if (!ctl.Gate(m => Console.WriteLine($"{def.Id}: {m}"))) { stopped = true; break; }
            int par = AlphaControl.AtasRunning() ? Math.Max(1, threads / 2) : threads;
            var chunk = todo.Skip(b).Take(block).ToList();
            var outp = new ConcurrentBag<AlphaResult>();
            Parallel.ForEach(chunk, new ParallelOptions { MaxDegreeOfParallelism = par }, i =>
            {
                try { var r = runner.Run(arms[i].Spec); results[i] = r; outp.Add(r); }
                catch (Exception ex) { reg.Error(def.Id, AlphaHash.Of(arms[i].Spec, runner.Data.Version), ex.Message); }
            });
            reg.Put(def.Id, outp, runner.Data.Version, keepFull: true);
            double rate = (results.Count - done0) / Math.Max(0.001, sw.Elapsed.TotalSeconds);
            ctl.Status(new { study = def.Id, done = results.Count, total = arms.Count, threads = par, perSecond = Math.Round(rate, 1),
                etaSeconds = rate > 0 ? Math.Round((arms.Count - results.Count) / rate) : (double?)null, memoryMb = GC.GetTotalMemory(false) / 1_000_000, freeGb = Math.Round(ctl.FreeGb(), 1),
                updatedUtc = DateTime.UtcNow.ToString("o") });
            Console.WriteLine($"{def.Id}: {results.Count}/{arms.Count} · {rate:0.0}/s · Threads {par}");
        }
        if (stopped)
        {
            reg.PutStudy(new AlphaStudyRow(def.Id, def.Title, "angehalten", JsonSerializer.Serialize(prereg), prereg.RegisteredUtc, arms.Count, results.Count, null));
            return new StudyReport(def.Id, def.Title, prereg, arms.Count, results.Count, sw.Elapsed.TotalSeconds, "angehalten (STOP) – Fortsetzen mit demselben Befehl",
                new(), new(), new(), DateTime.UtcNow.ToString("o"), runner.Data.Version, AlphaHash.EngineVersion, true);
        }

        // ---- Auswertung nach der registrierten Regel
        var ctx = new StudyContext { Def = def, Runner = runner, Registry = reg, Results = Enumerable.Range(0, arms.Count).Where(results.ContainsKey).Select(i => (arms[i], results[i])).ToList() };
        var an = def.Analyze(ctx);
        var rep = new StudyReport(def.Id, def.Title, prereg, arms.Count + ctx.Extra, results.Count + ctx.Extra, Math.Round(sw.Elapsed.TotalSeconds, 1), an.Verdict, an.Summary,
            an.Sections, an.Candidates, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"), runner.Data.Version, AlphaHash.EngineVersion, false);
        File.WriteAllText(Path.Combine(dir, "report.json"), JsonSerializer.Serialize(rep, json));
        reg.PutStudy(new AlphaStudyRow(def.Id, def.Title, "abgeschlossen", JsonSerializer.Serialize(prereg), prereg.RegisteredUtc, rep.Total, rep.Done, an.Verdict));
        return rep;
    }
}
