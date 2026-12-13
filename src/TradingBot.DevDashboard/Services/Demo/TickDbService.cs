using System.Text.Json;
using TradingBot.TickStore;

namespace TradingBot.DevDashboard.Services.Demo;

/// <summary>Nur lesend: Speicherübersicht der lokalen Nasdaq-Tickdatenbank und Status des ATAS-Tick-Recorders.
/// Ordner: <see cref="TickRoot.Resolve"/> – exakt dieselbe Auflösung wie im Recorder (FOB_TICKS → %APPDATA%\FOB\fob-local.json → %USERPROFILE%\FOB-Ticks).
/// Liest keine Ticks, nur Meta-Dateien.</summary>
public sealed class TickDbService
{
    private readonly string? _fixed;
    public TickDbService(string? root = null) => _fixed = root;

    /// <summary>Bei jedem Aufruf neu aufgelöst – ändert START-TRADING-DEMO die Konfiguration, gilt sie ohne Backend-Neustart.</summary>
    public TickRoot.Resolved Where => _fixed is null ? TickRoot.Resolve() : new TickRoot.Resolved(_fixed, "fest (Test)");
    public string Root => Where.Root;

    public sealed record TickDbView(TickStorageOverview Overview, JsonElement? Recorder, double? RecorderAgeSeconds, string RootSource, SpaceState Space,
        string? RecorderRoot, bool RootMismatch);

    public TickDbView Get(DateTimeOffset now)
    {
        var where = Where;
        var o = TickStorage.Overview(where.Root);
        JsonElement? rec = null;
        double? age = null;
        var p = Path.Combine(where.Root, "recorder-status.json");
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
        string? recRoot = rec is { } r0 && r0.TryGetProperty("root", out var rr) && rr.ValueKind == JsonValueKind.String ? rr.GetString() : null;
        bool mismatch = recRoot is not null && !SamePath(recRoot, where.Root);
        return new TickDbView(o, rec, age, where.Source, TickSpace.Check(o.FreeBytes), recRoot, mismatch);
    }

    private static bool SamePath(string a, string b)
    {
        try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
        catch (Exception) { return false; }
    }
}
