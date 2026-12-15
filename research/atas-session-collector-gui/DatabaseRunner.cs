using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AtasSessionCollector;

/// <summary>
/// "Tick-Datenbank": startet/stoppt den Download-Manager bridge\dataengine\dlm.py (private Python-Laufzeit) und liest
/// seinen Fortschritt aus download_state.json. Ganze CME-Globex-Tage (18:00 ET Vortag bis 17:00 ET), je Tag eine
/// geprüfte Parquet-Datei. Die eigentliche Arbeit (Plan, Probe-Aufruf, Ingest, Status, Pause bei systematischen Fehlern,
/// Wiederaufnahme) liegt in Python; die Oberfläche zeigt nur an und schreibt die Stopp-Datei (kein Kill).
/// Der Download läuft als eigener Prozess weiter, auch wenn die Oberfläche geschlossen wird.
/// </summary>
public sealed class DatabaseRunner
{
    private readonly ToolPaths _tools;
    public string ConfigPath { get; }
    public string Script => Path.Combine(_tools.AppDir, "bridge", "dataengine", "dlm.py");
    public bool ScriptPresent => File.Exists(Script);

    public DatabaseRunner(ToolPaths tools)
    {
        _tools = tools;
        ConfigPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                  AppPaths.AppFolderName, "tickdb-download.json");
    }

    public JsonObject? LoadConfig()
    {
        try { return File.Exists(ConfigPath) ? JsonNode.Parse(File.ReadAllText(ConfigPath)) as JsonObject : null; }
        catch { return null; }
    }

    /// <summary>Konfiguration anlegen (nur wenn keine existiert) – Tick-DB unter dem Datenordner, Zustand darunter.</summary>
    public JsonObject EnsureConfig(string dataDir)
    {
        var c = LoadConfig();
        if (c != null) return c;
        var root = Path.Combine(dataDir, "TickDB");
        c = new JsonObject
        {
            ["from"] = "2026-01-02", ["to"] = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd"),
            ["instrument"] = "MNQ", ["contract"] = "auto", ["speed"] = "max", ["replayMode"] = "ticks",
            ["order"] = "newest_first", ["tickdbRoot"] = root, ["stateDir"] = Path.Combine(root, "_state"),
            ["probeExe"] = _tools.ProbeExe, ["python"] = _tools.Python, ["collectorScript"] = _tools.CollectorScript,
            ["maxRetries"] = 2, ["backoffSeconds"] = new JsonArray(60, 300), ["minFreeGB"] = 20,
            ["rawRetention"] = "keep", ["loadTimeoutSeconds"] = 600, ["estimatedSecondsPerDay"] = 1200,
            ["liveGuardMode"] = "stop",
            ["liveGuard"] = new JsonObject { ["weekdays"] = new JsonArray(0, 1, 2, 3, 4),
                                             ["blockedUtc"] = new JsonArray(new JsonArray("07:00", "21:30")) },
        };
        SaveConfig(c);
        return c;
    }

    public void SaveConfig(JsonObject c)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        var tmp = ConfigPath + ".tmp";
        File.WriteAllText(tmp, c.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, ConfigPath, overwrite: true);
    }

    public static string? Str(JsonObject c, string k) => c[k]?.GetValue<string>();
    public string? StateDir => LoadConfig() is { } c ? Str(c, "stateDir") : null;
    public string? TickDbRoot => LoadConfig() is { } c ? Str(c, "tickdbRoot") : null;

    /// <summary>Läuft ein Download (run.lock mit lebender PID)?</summary>
    public int? RunningPid()
    {
        var sd = StateDir; if (sd is null) return null;
        var lk = Path.Combine(sd, "run.lock");
        try
        {
            if (!File.Exists(lk)) return null;
            var pid = JsonNode.Parse(File.ReadAllText(lk))?["pid"]?.GetValue<int>() ?? 0;
            if (pid <= 0) return null;
            using var p = Process.GetProcessById(pid);
            return p.HasExited ? null : pid;
        }
        catch { return null; }
    }

    /// <summary>Download (cmd "run" oder "resume") als eigenständigen Prozess starten; Ausgabe in eine Logdatei.</summary>
    public string Start(bool resume)
    {
        var sd = StateDir ?? throw new InvalidOperationException("Konfiguration ohne stateDir");
        Directory.CreateDirectory(sd);
        var log = Path.Combine(sd, $"dlm_{DateTime.UtcNow:yyyyMMddTHHmmssZ}.log");
        var psi = new ProcessStartInfo(_tools.Python) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = sd };
        psi.ArgumentList.Add("-I");
        psi.ArgumentList.Add(Script);
        psi.ArgumentList.Add(resume ? "resume" : "run");
        psi.ArgumentList.Add("--config"); psi.ArgumentList.Add(ConfigPath);
        psi.ArgumentList.Add("--log"); psi.ArgumentList.Add(log);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Python nicht startbar: " + _tools.Python);
        return log;
    }

    /// <summary>Plan/Status einmalig (kurzer Aufruf, wartet).</summary>
    public (int code, string output) RunShort(string cmd)
    {
        var psi = new ProcessStartInfo(_tools.Python)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("-I"); psi.ArgumentList.Add(Script); psi.ArgumentList.Add(cmd);
        psi.ArgumentList.Add("--config"); psi.ArgumentList.Add(ConfigPath);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(120_000)) { try { p.Kill(true); } catch { } return (-1, "Zeitüberschreitung"); }
        return (p.ExitCode, o.Result + e.Result);
    }

    /// <summary>Kontrolliert stoppen: Stopp-Datei; die Probe beendet den laufenden Tag sauber, danach endet der Lauf.</summary>
    public void RequestStop()
    {
        var sd = StateDir; if (sd is null) return;
        Directory.CreateDirectory(sd);
        File.WriteAllText(Path.Combine(sd, "STOP"), DateTime.UtcNow.ToString("o"));
    }

    /// <summary>Einzeilige Fortschrittsanzeige aus download_state.json (null, wenn noch kein Zustand existiert).</summary>
    public string? Describe(out string? paused)
    {
        paused = null;
        var sd = StateDir; if (sd is null) return null;
        var p = Path.Combine(sd, "download_state.json");
        if (!File.Exists(p)) return null;
        try
        {
            using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(fs);
            var r = doc.RootElement;
            var cnt = new SortedDictionary<string, int>(StringComparer.Ordinal);
            string? cur = null;
            if (r.TryGetProperty("days", out var days) && days.ValueKind == JsonValueKind.Object)
                foreach (var d in days.EnumerateObject())
                {
                    var s = d.Value.TryGetProperty("status", out var st) ? st.GetString() ?? "?" : "?";
                    cnt[s] = cnt.TryGetValue(s, out var n) ? n + 1 : 1;
                    if (s == "DOWNLOADING") cur = d.Name;
                }
            if (r.TryGetProperty("paused", out var pz) && pz.ValueKind == JsonValueKind.String) paused = pz.GetString();
            string last = "";
            if (r.TryGetProperty("events", out var ev) && ev.ValueKind == JsonValueKind.Array && ev.GetArrayLength() > 0)
            {
                var e = ev.EnumerateArray().Last();
                last = $" | zuletzt {e.GetProperty("utc").GetString()}: {e.GetProperty("msg").GetString()}";
            }
            var counts = string.Join(" · ", cnt.Select(kv => $"{kv.Key} {kv.Value}"));
            return (cur is null ? "" : $"lädt {cur} | ") + counts + last;
        }
        catch (Exception ex) { return "Zustand nicht lesbar: " + ex.Message; }
    }

    /// <summary>tickdbRoot in %APPDATA%\FOB\fob-local.json eintragen, damit das Dashboard (Data Center) die Datenbank findet.
    /// Vorhandene Schlüssel werden NIE überschrieben.</summary>
    public static string? RegisterForDashboard(string tickdbRoot, string stateDir)
    {
        try
        {
            var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FOB", "fob-local.json");
            JsonObject o = File.Exists(p) ? (JsonNode.Parse(File.ReadAllText(p)) as JsonObject ?? new JsonObject()) : new JsonObject();
            bool changed = false;
            if (o["tickdbRoot"] is null) { o["tickdbRoot"] = tickdbRoot; changed = true; }
            if (o["tickdbState"] is null) { o["tickdbState"] = stateDir; changed = true; }
            if (!changed) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            if (File.Exists(p)) File.Copy(p, p + $".bak-{DateTime.Now:yyyyMMddHHmmss}");
            File.WriteAllText(p, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            return p;
        }
        catch (Exception ex) { return "nicht eingetragen: " + ex.Message; }
    }
}
