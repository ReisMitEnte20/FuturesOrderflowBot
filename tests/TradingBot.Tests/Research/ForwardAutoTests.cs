using System.Text;
using TradingBot.Application.Sessions;
using TradingBot.DevDashboard.Services.Research;
using Xunit;

namespace TradingBot.Tests.Research;

/// <summary>Betrieb des Vorwärtsregisters: genau ein zentrales Register importiert automatisch, Zeitplan nach Sessionende,
/// Ergebnisse werden ehrlich gezählt, Sicherung überschreibt nie, Mitschnittordner verlegbar ohne Änderung der eingefrorenen Pfade.</summary>
public class ForwardAutoTests
{
    private static readonly TradingSessionSchedule Plan = new(new[]
    {
        new SessionDefinition("London", "London", "Europe/London", new TimeOnly(8, 0), new TimeOnly(11, 0)),
        new SessionDefinition("NewYork", "New York", "America/New_York", new TimeOnly(9, 30), new TimeOnly(12, 0)),
    }, TimeSpan.FromMinutes(5));

    private static DateTimeOffset U(int d, int h, int m) => new(2026, 12, d, h, m, 0, TimeSpan.Zero);

    [Fact]
    public void NextRun_IsSessionEndPlusBuffer_SkipsWeekend()
    {
        var a = ForwardAuto.NextRun(Plan, U(21, 6, 30), ForwardAuto.AfterSessionEnd)!.Value;   // Montag früh
        Assert.Equal(U(21, 11, 10), a.At); Assert.Equal("London 2026-12-21 beendet", a.Why);
        var b = ForwardAuto.NextRun(Plan, U(21, 11, 10), ForwardAuto.AfterSessionEnd)!.Value;  // genau fällig → nächste Session
        Assert.Equal(U(21, 17, 10), b.At); Assert.StartsWith("NewYork 2026-12-21", b.Why);
        var c = ForwardAuto.NextRun(Plan, U(18, 17, 30), ForwardAuto.AfterSessionEnd)!.Value;  // Freitagabend → Montag London
        Assert.Equal(U(21, 11, 10), c.At);
        var d = ForwardAuto.NextRun(Plan, U(21, 11, 5), ForwardAuto.AfterSessionEnd)!.Value;   // 5 min nach London-Ende: noch London fällig
        Assert.Equal(U(21, 11, 10), d.At);
    }

    [Fact]
    public void Count_ReadsTheRegisterResults_NotGuesses()
    {
        var res = new[]
        {
            "London 2026-12-21: neu (vollständig: lückenlos, 180 von 180 Minuten mit Trades)",
            "NewYork 2026-12-18: unverändert (vollständig: lückenlos)",
            "London 2026-12-18: abgelehnt: anderer Datenstand für eine bereits abgeschlossene Session – der erste Abschluss bleibt (unvollständig: …)",
            "NewYork 2026-12-21: läuft noch – wird nach Sessionende abgeschlossen",
        };
        Assert.Equal((1, 1, 1, 1), ForwardAuto.Count(res));
        Assert.Equal((0, 0, 0, 0), ForwardAuto.Count(Array.Empty<string>()));
    }

    [Fact]
    public void OnlyTheCentralRegister_ImportsAutomatically()
    {
        var own = @"A:\Projects\X\artifacts\strategy-research\forward\b-r0";
        var setup = new ForwardSetupFile(@"a:\projects\x\artifacts\strategy-research\forward\b-r0\", @"D:\FOB-Forward\atas-capture", @"D:\FOB-Forward\backup", null);
        Assert.True(ForwardAuto.Central(setup, own, true).Enabled);                                   // gleicher Ort (Groß/Klein, Schrägstrich egal)
        Assert.False(ForwardAuto.Central(setup with { RegisterDir = @"A:\Projects\Y\artifacts\strategy-research\forward\b-r0" }, own, true).Enabled);
        Assert.Contains("nicht das zentrale Register", ForwardAuto.Central(setup with { RegisterDir = @"A:\Projects\Y\b-r0" }, own, true).Reason);
        Assert.False(ForwardAuto.Central(null, own, true).Enabled);                                   // ohne Festlegung: aus (manuell weiter möglich)
        Assert.False(ForwardAuto.Central(setup, own, false).Enabled);                                 // per Konfiguration aus
        Assert.False(ForwardAuto.Central(setup with { RegisterDir = null }, own, true).Enabled);
    }

    [Fact]
    public void Setup_Parse_IsTolerant_AndCaptureRootPrecedence()
    {
        var s = ForwardAuto.ParseSetup("{\"registerDir\":\"A:\\\\r\",\"captureRoot\":\"D:\\\\c\",\"backupDir\":\"\",\"note\":\"x\"}")!;
        Assert.Equal(@"A:\r", s.RegisterDir); Assert.Equal(@"D:\c", s.CaptureRoot); Assert.Null(s.BackupDir);
        Assert.Null(ForwardAuto.ParseSetup("kein json"));
        Assert.Null(ForwardAuto.ParseSetup(""));
        Assert.Equal(@"E:\cfg", ForwardAuto.CaptureRoot(@"E:\cfg", s, @"A:\repo\artifacts\atas-capture"));   // Konfiguration gewinnt
        Assert.Equal(@"D:\c", ForwardAuto.CaptureRoot(null, s, @"A:\repo\artifacts\atas-capture"));          // dann Festlegung
        Assert.Equal(@"A:\repo\artifacts\atas-capture", ForwardAuto.CaptureRoot(null, null, @"A:\repo\artifacts\atas-capture"));
    }

    [Fact]
    public void Backup_AppendOnly_NeverOverwrites_SnapshotsOnlyOnChange()
    {
        var root = Directory.CreateTempSubdirectory("fob-fwd-auto-").FullName;
        try
        {
            var reg = Path.Combine(root, "reg"); var sh = Path.Combine(root, "shadow"); var bk = Path.Combine(root, "backup");
            Directory.CreateDirectory(Path.Combine(reg, "sessions")); Directory.CreateDirectory(sh);
            File.WriteAllText(Path.Combine(reg, "sessions", "London_2026-12-21.json.gz"), "A");
            File.WriteAllText(Path.Combine(reg, "ledger.json"), "[1]");
            File.WriteAllText(Path.Combine(sh, "journal.ndjson"), "j1\n");

            Assert.Equal(3, ForwardAuto.Backup(reg, sh, bk, U(21, 11, 10)));                       // Session + Ledger + Journal
            Assert.Equal(0, ForwardAuto.Backup(reg, sh, bk, U(21, 11, 20)));                       // nichts geändert → nichts kopiert

            var copied = Path.Combine(bk, "b-r0", "sessions", "London_2026-12-21.json.gz");
            File.WriteAllText(Path.Combine(reg, "sessions", "London_2026-12-21.json.gz"), "B");     // Quelle verändert (darf nie passieren)
            Assert.Equal(0, ForwardAuto.Backup(reg, sh, bk, U(21, 11, 30)));
            Assert.Equal("A", File.ReadAllText(copied));                                              // Sicherung bleibt der erste Stand

            File.WriteAllText(Path.Combine(reg, "ledger.json"), "[1,2]");                             // neuer Abschluss → neuer Schnappschuss
            Assert.Equal(1, ForwardAuto.Backup(reg, sh, bk, U(21, 17, 10)));
            var snaps = Directory.GetFiles(Path.Combine(bk, "b-r0"), "ledger-*.json").OrderBy(x => x).ToArray();
            Assert.Equal(2, snaps.Length);
            Assert.Equal("[1]", File.ReadAllText(snaps[0])); Assert.Equal("[1,2]", File.ReadAllText(snaps[1]));
        }
        finally { Directory.Delete(root, true); }
    }

    private static string Src(params string[] rel)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "TradingBot.sln")) && !Directory.Exists(Path.Combine(dir, "src", "TradingBot.DevDashboard"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(new[] { dir! }.Concat(rel).ToArray()), Encoding.UTF8);
    }

    [Fact]
    public void Service_UsesOnlyTheFrozenPaths_NoOrdersNoOwnIngest()
    {
        var s = Src("src", "TradingBot.DevDashboard", "Services", "Research", "ForwardAutoIngest.cs");
        Assert.Contains("_svc.ForwardIngest()", s);
        Assert.Contains("_svc.ShadowCompare()", s);
        Assert.DoesNotContain("TradingBot.Execution", s);
        Assert.DoesNotContain("TickSessionInventory", s);          // kein eigenes Einlesen neben dem eingefrorenen Pfad
        Assert.DoesNotContain("FwdRegister(", s);                  // keine eigene Registerlogik
        Assert.DoesNotContain("File.Delete", s);                   // Sicherung/Protokoll löschen nie
        Assert.Contains("overwrite: false", s);
        Assert.Contains("FileMode.CreateNew", s);
        // Mitschnittordner: Einlesen und Shadow-Diagnose lesen denselben Ort.
        Assert.Contains("CaptureRootOverride ?? Path.Combine(RepoRoot, \"artifacts\", \"atas-capture\")", Src("src", "TradingBot.DevDashboard", "Services", "Research", "OrderflowV2Service.Confluence.cs"));
        Assert.Contains("ForwardAuto.SamePath(srcDir, FwdDir) ? CaptureRoot", Src("src", "TradingBot.DevDashboard", "Services", "Research", "OrderflowV2Service.ShadowStatus.cs"));
    }
}
