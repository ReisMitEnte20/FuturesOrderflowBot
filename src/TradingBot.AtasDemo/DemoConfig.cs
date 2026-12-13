using System.Globalization;
using System.Text.Json;
using TradingBot.Application.Sessions;

namespace TradingBot.AtasDemo;

/// <summary>
/// Konfiguration des Demo-Adapters. build.ps1 kopiert config/instruments/mnq(.local|.example).json als instrument.json und
/// config/sessions/london-newyork(.local|.example).json als sessions.json nach FOB-Demo-lib\config. Fehlt etwas → null → Chart-Sperre (fail-closed).
/// Keine Tickgrößen, Tickwerte oder Sessionzeiten im Adapter-Code.
/// </summary>
public sealed record DemoConfig(InstrumentSpec Instrument, TradingSessionSchedule Plan, string PlanText, int CloseOutMinutes)
{
    public static DemoConfig? TryLoad(string dir, out string? error)
    {
        error = null;
        try
        {
            string ip = Path.Combine(dir, "instrument.json"), sp = Path.Combine(dir, "sessions.json");
            if (!File.Exists(ip)) { error = "instrument.json fehlt"; return null; }
            if (!File.Exists(sp)) { error = "sessions.json fehlt"; return null; }
            using var id = JsonDocument.Parse(File.ReadAllText(ip));
            var ir = id.RootElement;
            // CME-Rollkalender (build.ps1 kopiert config/calendars/cme-equity-rolls.json als rolls.json) – ohne ihn keine Signale.
            var rolls = TradingBot.TickStore.RollCalendar.TryLoad(Path.Combine(dir, "rolls.json"), out var rollErr);
            if (rolls is null) { error = rollErr + " – neu installieren (Kontraktwechsel nicht prüfbar)"; return null; }
            var spec = new InstrumentSpec(ir.GetProperty("symbol").GetString() ?? "", ir.GetProperty("tickSize").GetDecimal(), ir.GetProperty("tickValue").GetDecimal(), rolls);
            if (spec.Symbol.Length == 0 || spec.TickSize <= 0 || spec.TickValue <= 0) { error = "instrument.json unvollständig"; return null; }
            using var sd = JsonDocument.Parse(File.ReadAllText(sp));
            var sr = sd.RootElement;
            int closeOut = sr.TryGetProperty("closeOutMinutesBeforeEnd", out var co) ? co.GetInt32() : 0;
            var defs = new List<SessionDefinition>();
            var text = new List<string>();
            foreach (var s in sr.GetProperty("sessions").EnumerateArray())
            {
                var start = TimeOnly.ParseExact(s.GetProperty("start").GetString()!, "HH:mm", CultureInfo.InvariantCulture);
                var end = TimeOnly.ParseExact(s.GetProperty("end").GetString()!, "HH:mm", CultureInfo.InvariantCulture);
                string key = s.GetProperty("key").GetString()!, label = s.GetProperty("label").GetString() ?? key, tz = s.GetProperty("timeZone").GetString()!;
                defs.Add(new SessionDefinition(key, label, tz, start, end));
                text.Add($"{label} {start:HH\\:mm}–{end:HH\\:mm} {tz}");
            }
            if (defs.Count == 0) { error = "sessions.json ohne Sessions"; return null; }
            return new DemoConfig(spec, new TradingSessionSchedule(defs, TimeSpan.FromMinutes(closeOut)), string.Join(", ", text) + $", Close-out {closeOut} min vor Ende", closeOut);
        }
        catch (Exception ex) { error = ex.Message; return null; }
    }
}

/// <summary>
/// Genau EINE orderfähige Instanz je Simulator-Portfolio: exklusiv geöffnete Sperrdatei im Journal-Ordner. Nicht thread-gebunden (anders als ein Mutex,
/// den derselbe UI-Thread mehrfach betreten kann), gilt über Charts, ATAS-Fenster und Prozesse; das Betriebssystem gibt sie bei Prozessende frei.
/// </summary>
public sealed class DemoOrderLock : IDisposable
{
    private FileStream? _fs;
    private DemoOrderLock(FileStream fs) { _fs = fs; }

    public static DemoOrderLock? TryAcquire(string root, string simulatorId, string owner)
    {
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "order-instance-" + simulatorId + ".lock");
        try
        {
            var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            fs.SetLength(0);
            var b = System.Text.Encoding.UTF8.GetBytes(owner);
            fs.Write(b, 0, b.Length); fs.Flush(true);
            return new DemoOrderLock(fs);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public void Dispose() { _fs?.Dispose(); _fs = null; }
}
