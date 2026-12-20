using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using TradingBot.Alpha;
using TradingBot.AlphaLab;

// PROJECT ALPHA – lokales Forschungsprogramm. Nur Simulation auf gespeicherten Forschungsdaten; keine Orders, kein Broker, kein Netzwerk.
//   repro                 Referenzwerte mit der gemeinsamen Engine reproduzieren (Pflicht vor neuer Forschung)
//   study <ID|all>        vorab registrierte Studie(n) rechnen (ALPHA-001 …)
//   bench                 Backtests pro Sekunde messen (100 / 1.000 / 10.000 Konfigurationen)
//   status                Registry-Stand ausgeben
//   pause | resume | stop Steuerdateien setzen/entfernen (ohne Daten zu laden)
// Optionen: --home <Ordner> (Standard AlphaHome.Resolve()) · --threads N (Standard: Kerne/2) · --priority normal|below|idle (Standard below)

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
var opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
var pos = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    if (args[i].StartsWith("--", StringComparison.Ordinal)) opts[args[i]] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "true";
    else pos.Add(args[i]);
}
string cmd = pos.Count > 0 ? pos[0].ToLowerInvariant() : "help";
string home = opts.GetValueOrDefault("--home") ?? AlphaHome.Resolve();
string repo = opts.GetValueOrDefault("--repo") ?? AlphaHome.RepoRoot() ?? AlphaHome.RepoRoot(Environment.CurrentDirectory)
    ?? throw new InvalidOperationException("Repo-Wurzel nicht gefunden (--repo angeben).");
int threads = opts.TryGetValue("--threads", out var th) ? int.Parse(th) : Math.Max(1, Environment.ProcessorCount / 2);
try
{
    var pr = opts.GetValueOrDefault("--priority", "below");
    Process.GetCurrentProcess().PriorityClass = pr switch { "normal" => ProcessPriorityClass.Normal, "idle" => ProcessPriorityClass.Idle, _ => ProcessPriorityClass.BelowNormal };
}
catch (Exception) { /* Priorität ist optional */ }

if (cmd is "help" or "-h" or "--help")
{
    Console.WriteLine("AlphaLab – Befehle: repro | study <ID|all> | bench | export [--out DIR] | status | pause | resume | stop   (Optionen: --home, --threads, --priority)");
    return 0;
}
// Steuerung ohne Datenladen: Dateien im control-Ordner (laufende Studien prüfen sie nach jedem Block).
if (cmd is "pause" or "resume" or "stop")
{
    var c = new AlphaControl(AlphaHome.Control(home));
    if (cmd == "pause") { File.WriteAllText(c.PauseFile, DateTime.UtcNow.ToString("o")); Console.WriteLine($"PAUSE gesetzt ({c.PauseFile}) – laufende Studie hält nach dem aktuellen Block an."); }
    else if (cmd == "stop") { File.WriteAllText(c.StopFile, DateTime.UtcNow.ToString("o")); Console.WriteLine($"STOP gesetzt ({c.StopFile}) – Studie endet nach dem aktuellen Block; Fortschritt bleibt erhalten."); }
    else
    {
        foreach (var f in new[] { c.PauseFile, c.StopFile }) if (File.Exists(f)) File.Delete(f);
        Console.WriteLine("PAUSE/STOP entfernt – pausierte Studie läuft weiter; eine gestoppte Studie mit demselben Befehl neu starten (fertige Versuche werden übersprungen).");
    }
    return 0;
}

Console.WriteLine($"PROJECT ALPHA · Home {home} · Repo {repo} · Threads {threads}");
var sw = Stopwatch.StartNew();
var data = AlphaDataSet.Load(AlphaHome.Data(home), repo);
var inst = AlphaInstrument.Load(repo);
var signals = AlphaSignals.Cached(data, inst.TickSize, AlphaHome.Cache(home));
var runner = new AlphaRunner(data, signals, inst, repo);
Console.WriteLine($"Daten {data.Version}: {data.Sessions.Count} Sessions, {data.Days.Count} Börsentage, {signals.Count} Signale ({sw.Elapsed.TotalSeconds:0.0} s)");
Directory.CreateDirectory(AlphaHome.Runs(home));
var jsonOut = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

switch (cmd)
{
    case "repro":
    {
        var rep = Repro.Run(runner, AlphaHome.Reference(home));
        foreach (var c in rep.Checks) Console.WriteLine($"[{(c.Ok ? "OK " : "ABW")}] {c.Name}\n       erwartet {c.Expected}\n       Alpha    {c.Actual}" + (c.Note is null ? "" : $"\n       {c.Note}"));
        File.WriteAllText(Path.Combine(AlphaHome.Runs(home), "repro-latest.json"), JsonSerializer.Serialize(rep, jsonOut));
        Console.WriteLine(rep.AllOk ? "REPRODUKTION: alle Referenzwerte exakt reproduziert." : "REPRODUKTION: ABWEICHUNG – keine neue Forschung freigeben.");
        return rep.AllOk ? 0 : 1;
    }
    case "study":
    {
        string id = pos.Count > 1 ? pos[1].ToUpperInvariant() : "ALL";
        using var reg = new AlphaRegistry(AlphaHome.Db(home));
        var ctl = new AlphaControl(AlphaHome.Control(home));
        foreach (var st in Studies.All.Where(s => id == "ALL" || s.Id == id))
        {
            var rep = StudyRunner.Run(st, runner, reg, ctl, threads, AlphaHome.Runs(home), jsonOut);
            Console.WriteLine($"{st.Id}: {rep.Done}/{rep.Total} Versuche · {rep.Seconds:0.0} s · {rep.Verdict}");
            if (rep.Stopped) return 3;
        }
        return 0;
    }
    case "bench":
    {
        var rep = Bench.Run(runner, threads);
        File.WriteAllText(Path.Combine(AlphaHome.Runs(home), "bench-latest.json"), JsonSerializer.Serialize(rep, jsonOut));
        foreach (var r in rep.Rows) Console.WriteLine($"{r.Configs,6} Konfigurationen · {r.Seconds,7:0.00} s · {r.PerSecond,8:0.0} Backtests/s · Lucid: {r.WithLucid}");
        return 0;
    }
    case "export":
    {
        Export.Run(runner, opts.GetValueOrDefault("--out") ?? Path.Combine(home, "export-staging", "reference"));
        return 0;
    }
    case "pair":
    {
        // ALPHA2-PAIR-01: P0–P5 × 1/2 Ticks × base/drop_nov13/drop_three – Ausgabe nur in den privaten Forschungsordner (nie ins Repo).
        var outDir = opts.GetValueOrDefault("--out") ?? Path.Combine(home, "export-staging", "ALPHA2_PAIR_CLAUDE");
        return Pair.Run(runner, home, outDir, jsonOut);
    }
    case "slipgrid":
    {
        // ALPHA IV Phase 2: P0/P1 × 1/2/3 Ticks, echte chronologische Simulation – Ausgabe nur in den privaten Forschungsordner.
        var outDir = opts.GetValueOrDefault("--out") ?? Path.Combine(home, "alpha4", "runs", "slipgrid");
        return SlipGrid.Run(runner, outDir, jsonOut);
    }
    case "valevels":
    {
        // ALPHA IV Charge 3 H4-E04: VA/POC des Vortags-NY-Profils je Session – Ausgabe nur in den privaten Forschungsordner.
        SlipGrid.Levels(runner, opts.GetValueOrDefault("--out") ?? Path.Combine(home, "alpha4", "runs", "charge3"));
        return 0;
    }
    case "cash":
    {
        // CLAUDE-CASH-01: Auszahlungskette, getrennte Nenner, Monatsbeträge – Ausgabe nur in den privaten Forschungsordner.
        var outDir = opts.GetValueOrDefault("--out") ?? Path.Combine(home, "export-staging", "ALPHA2_PAIR_CLAUDE");
        return Cash.Run(runner, home, outDir, jsonOut);
    }
    case "money":
    {
        // ALPHA3-MONEY-01: Geld-Audit (Ebenen, Nenner, Horizonte, Perzentile) – Ausgabe nur privat.
        var outDir = opts.GetValueOrDefault("--out") ?? Path.Combine(home, "export-staging", "ALPHA3_MONEY");
        var prices = new List<(string, decimal)>();
        var pf = Path.Combine(repo, "config", "propfirms", "lucid-alpha3-money.json");
        if (File.Exists(pf))
            foreach (var e in System.Text.Json.JsonDocument.Parse(File.ReadAllText(pf)).RootElement.GetProperty("evalPrices").EnumerateArray())
                prices.Add((e.GetProperty("key").GetString()!, e.GetProperty("usd").GetDecimal()));
        return Money.Run(runner, home, outDir, jsonOut, prices);
    }
    case "robust":
    {
        // ALPHA3-ROBUST-01: Einzeltage, Leave-One-Month-Out, Ausführungsstress, Tagesreihen – Ausgabe nur privat.
        var outDir = opts.GetValueOrDefault("--out") ?? Path.Combine(home, "export-staging", "ALPHA3_ROBUST");
        return Robust.Run(runner, home, outDir, jsonOut);
    }
    case "status":
    {
        using var reg = new AlphaRegistry(AlphaHome.Db(home));
        Console.WriteLine($"Registry {reg.Path}: {reg.Count()} Versuche");
        foreach (var s in reg.Studies()) Console.WriteLine($"  {s.Id} · {s.Status} · {s.Done}/{s.Total} · {s.Title}");
        return 0;
    }
    default:
        Console.Error.WriteLine($"Unbekannter Befehl: {cmd}");
        return 2;
}
