using System.Text.Json;
using TradingBot.TickStore;

namespace TradingBot.DevDashboard.Services.Demo;

/// <summary>Nur lesend: Speicherübersicht der lokalen Nasdaq-Tickdatenbank und Status des ATAS-Tick-Recorders.
/// Ordner: FOB_TICKS oder %USERPROFILE%\FOB-Ticks (gleiche Vorgabe wie im Recorder). Liest keine Ticks, nur Meta-Dateien.</summary>
public sealed class TickDbService
{
    public string Root { get; }
    public TickDbService(string? root = null) =>
        Root = root ?? Environment.GetEnvironmentVariable("FOB_TICKS")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "FOB-Ticks");

    public sealed record TickDbView(TickStorageOverview Overview, JsonElement? Recorder, double? RecorderAgeSeconds);

    public TickDbView Get(DateTimeOffset now)
    {
        var o = TickStorage.Overview(Root);
        JsonElement? rec = null;
        double? age = null;
        var p = Path.Combine(Root, "recorder-status.json");
        try
        {
            if (File.Exists(p))
            {
                using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var doc = JsonDocument.Parse(fs);
                rec = doc.RootElement.Clone();
                age = Math.Round((now - File.GetLastWriteTimeUtc(p)).TotalSeconds, 0);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return new TickDbView(o, rec, age);
    }
}
