using System.Text.Json;

namespace TradingBot.Alpha;

/// <summary>
/// Forschungsordner (außerhalb des Repos, nicht auf C: empfohlen): FOB_ALPHA_HOME → %APPDATA%\FOB\alpha-local.json {"home": "..."} → %USERPROFILE%\FOB-Alpha.
/// Inhalt: data\v1 (Snapshot der Forschungsdaten), cache, alpha.db (Registry), runs (Studienberichte), control (Pause/Stopp-Dateien), papers-raw.
/// Der Tick-Aufnahmeordner (TickRoot) wird nie benutzt.
/// </summary>
public static class AlphaHome
{
    public static string Resolve()
    {
        var env = Environment.GetEnvironmentVariable("FOB_ALPHA_HOME");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        var cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FOB", "alpha-local.json");
        if (File.Exists(cfg))
            try
            {
                using var d = JsonDocument.Parse(File.ReadAllText(cfg));
                if (d.RootElement.TryGetProperty("home", out var h) && h.GetString() is { Length: > 0 } s) return s;
            }
            catch (JsonException) { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "FOB-Alpha");
    }

    public static string Data(string home) => Path.Combine(home, "data", "v1");
    public static string Cache(string home) => Path.Combine(home, "cache");
    public static string Db(string home) => Path.Combine(home, "alpha.db");
    public static string Runs(string home) => Path.Combine(home, "runs");
    public static string Control(string home) => Path.Combine(home, "control");
    public static string Reference(string home) => Path.Combine(home, "reference");

    /// <summary>Repo-Wurzel: erster Elternordner mit TradingBot.sln.</summary>
    public static string? RepoRoot(string? start = null)
    {
        var d = new DirectoryInfo(start ?? AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "TradingBot.sln"))) d = d.Parent;
        return d?.FullName;
    }
}
