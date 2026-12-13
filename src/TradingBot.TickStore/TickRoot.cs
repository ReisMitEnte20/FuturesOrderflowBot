using System.Text.Json;

namespace TradingBot.TickStore;

/// <summary>
/// EIN gemeinsamer Speicherordner für Tick-Recorder (ATAS) und Backend (Dashboard). Reihenfolge:
/// 1. ausdrücklich gesetzter Ordner (Recorder-Einstellung „Speicherordner“), 2. Umgebungsvariable FOB_TICKS,
/// 3. %APPDATA%\FOB\fob-local.json {"ticksRoot": "..."} (schreibt START-TRADING-DEMO.cmd), 4. %USERPROFILE%\FOB-Ticks.
/// Liest nur – legt nichts an und löscht nichts.
/// </summary>
public static class TickRoot
{
    public const string EnvVar = "FOB_TICKS";

    public static string ConfigFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FOB", "fob-local.json");

    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "FOB-Ticks");

    public sealed record Resolved(string Root, string Source);

    public static Resolved Resolve(string? explicitRoot = null, string? configFile = null, Func<string, string?>? env = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitRoot)) return new(explicitRoot.Trim(), "Recorder-Einstellung");
        var e = (env ?? Environment.GetEnvironmentVariable)(EnvVar);
        if (!string.IsNullOrWhiteSpace(e)) return new(e.Trim(), "Umgebungsvariable " + EnvVar);
        var cfg = configFile ?? ConfigFile;
        if (ReadConfig(cfg) is { } c) return new(c, cfg);
        return new(DefaultRoot, "Standard (%USERPROFILE%\\FOB-Ticks)");
    }

    /// <summary>ticksRoot aus der lokalen Konfiguration, oder null (fehlt/ungültig).</summary>
    public static string? ReadConfig(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var d = JsonDocument.Parse(fs);
            return d.RootElement.TryGetProperty("ticksRoot", out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
                ? v.GetString()!.Trim() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
}

public enum SpaceLevel { Ok, Warnung, Stopp, Unbekannt }

/// <summary>Speicherplatz-Ampel: unter <see cref="TickSpace.WarnBytes"/> Warnung, unter <see cref="TickSpace.StopBytes"/> schreibt der Recorder
/// nichts mehr (die fehlende Zeit wird beim Zusammenführen als Lücke sichtbar). Wieder frei erst ab Stopp-Grenze + 1 GB (kein Flattern).</summary>
public sealed record SpaceState(long? FreeBytes, SpaceLevel Level, string Text);

public static class TickSpace
{
    public const long GB = 1024L * 1024 * 1024;
    public const long WarnBytes = 20 * GB;
    public const long StopBytes = 5 * GB;
    public const long ResumeExtra = 1 * GB;

    public static SpaceState Check(long? free, bool currentlyStopped = false, long warn = WarnBytes, long stop = StopBytes)
    {
        if (free is not { } f) return new(null, SpaceLevel.Unbekannt, "Freier Speicher nicht ermittelbar");
        string gb = (f / (double)GB).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) + " GB frei";
        if (f < stop || (currentlyStopped && f < stop + ResumeExtra))
            return new(f, SpaceLevel.Stopp, $"{gb} – Aufnahme pausiert (unter {stop / GB} GB). Platz schaffen oder anderes Laufwerk wählen; keine Aufnahme wird gelöscht.");
        if (f < warn) return new(f, SpaceLevel.Warnung, $"{gb} – wird knapp (unter {warn / GB} GB)");
        return new(f, SpaceLevel.Ok, gb);
    }

    public static long? Free(string root)
    {
        try
        {
            var drive = Path.GetPathRoot(Path.GetFullPath(root));
            return string.IsNullOrEmpty(drive) ? null : new DriveInfo(drive).AvailableFreeSpace;
        }
        catch (Exception) { return null; }
    }
}
