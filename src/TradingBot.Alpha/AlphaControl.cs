namespace TradingBot.Alpha;

/// <summary>
/// Steuerung laufender Studien über Dateien im Ordner control (funktioniert ohne Dashboard und nach Neustart):
/// PAUSE → nach dem aktuellen Block anhalten, bis die Datei entfernt wird · STOP → nach dem aktuellen Block sauber beenden (Fortschritt bleibt in der Registry) ·
/// status.json → Fortschritt, Restzeit, Speicher. Freier Platz unter MinFreeGb auf dem Forschungslaufwerk → automatische Pause.
/// ATAS-Betrieb: läuft OFT.Platform, wird die Parallelität halbiert (Rechner bleibt benutzbar, Aufnahmen werden nicht beeinträchtigt).
/// </summary>
public sealed class AlphaControl
{
    public string Dir { get; }
    public double MinFreeGb { get; init; } = 10;
    public AlphaControl(string dir) { Dir = dir; Directory.CreateDirectory(dir); }
    public string PauseFile => Path.Combine(Dir, "PAUSE");
    public string StopFile => Path.Combine(Dir, "STOP");
    public string StatusFile => Path.Combine(Dir, "status.json");

    public bool StopRequested => File.Exists(StopFile);
    public bool PauseRequested => File.Exists(PauseFile);

    public double FreeGb()
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Dir))!).AvailableFreeSpace / 1e9; }
        catch (Exception) { return double.MaxValue; }
    }

    public static bool AtasRunning()
    {
        try { return System.Diagnostics.Process.GetProcessesByName("OFT.Platform").Length > 0; }
        catch (Exception) { return false; }
    }

    /// <summary>Wartet bei PAUSE oder Speicherknappheit; liefert false, wenn STOP angefordert ist.</summary>
    public bool Gate(Action<string>? report = null)
    {
        while (true)
        {
            if (StopRequested) return false;
            bool low = FreeGb() < MinFreeGb;
            if (!PauseRequested && !low) return true;
            report?.Invoke(low ? $"pausiert: nur {FreeGb():0.0} GB frei (< {MinFreeGb} GB)" : "pausiert (PAUSE-Datei)");
            Thread.Sleep(2000);
        }
    }

    public void Status(object s) => File.WriteAllText(StatusFile, System.Text.Json.JsonSerializer.Serialize(s));
}
