using FluentAssertions;
using TradingBot.DevDashboard.Services.Research;
using Xunit;
using D = TradingBot.DevDashboard.Services.Research.ShadowDiag;
using S = TradingBot.DevDashboard.Services.Research.OrderflowV2Service;

namespace TradingBot.Tests.Research;

/// <summary>ALPHA3-SHADOW-01 Diagnose: leere Daten, fehlende Quelle und Schreibfehler ergeben nie „läuft“; vollständige Session ohne Signal ist legitim;
/// P1 wird auf genommene Longs = 0 und identische Rohkandidaten geprüft, NICHT darauf, dass P0 jeden P1-Trade genommen hat.</summary>
public class ShadowStatusTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero), End = new(2026, 12, 15, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset After = End.AddHours(1);
    private static D.LedgerIn Le(string status = S.FwdComplete) => new("London", "2026-12-15", status, "x", "cap", "source-1.ndjson", "2026-12-15T11:10:00Z", 180, 180, 50000);

    private static (string State, string Stage) St(DateTimeOffset now, D.LedgerIn? le = null, bool seen = false, bool readable = true, bool acc = true, bool after = false,
        bool profile = true, int raw = 0, int traded = 0, int dropped = 0, bool journal = true, bool closed = false)
        => D.SessionState(Start, End, now, closed, le, seen, readable, acc, after, profile, raw, traded, dropped, journal);

    [Fact]
    public void Session_states_follow_the_stages_and_a_gap_is_never_a_zero_day()
    {
        St(Start.AddHours(-1)).State.Should().Be(D.SPlanned);
        St(Start.AddHours(1)).State.Should().Be(D.SRunning);
        St(After, closed: true).State.Should().Be(D.SClosed);
        St(After).Should().Be((D.SNoRecording, "Aufnahme"));
        St(After, seen: true).Should().Be((D.SNoImport, "Import"));
        St(After, Le(S.FwdIncompleteS)).State.Should().Be(D.SIncomplete);
        St(After, Le(), readable: false).State.Should().Be(D.SFileBroken);
        St(After, Le(), profile: false).State.Should().Be(D.SProfile);
        St(After, Le(), acc: false).State.Should().Be(D.SPrerun);
        St(After, Le(), after: true).State.Should().Be(D.SAccountIncomplete);
        St(After, Le(), journal: false).State.Should().Be(D.SJournal);
        St(After, Le(), raw: 1, traded: 1).State.Should().Be(D.STraded);
        St(After, Le(), raw: 1, dropped: 1).State.Should().Be(D.SDropped);
    }

    [Fact]
    public void Complete_session_without_signal_is_legitimate()
        => St(After, Le(), raw: 0).Should().Be((D.SNoSignal, "–"));

    private static List<ShadowCheck> AllOk() => new() { new("Quelle vorhanden", D.Technical, D.Ok, "", ""), new("Keine Orderberechtigung", D.Technical, D.Ok, "", ""),
        new("Shadow-Pfad = Referenzpfad", D.Technical, D.Ok, "", ""), new("Konfig-Hash = Register", D.Technical, D.Ok, "", "") };

    [Fact]
    public void Four_green_checks_with_empty_data_never_mean_running()
    {
        var o = D.Overall(true, null, AllOk(), accountStart: null, incompleteFrom: null, "Aufnahme");
        o.Status.Should().Be("wartet auf Daten"); o.Tone.Should().NotBe("ok");
    }

    [Fact]
    public void Missing_source_error_and_failed_checks_are_never_running()
    {
        D.Overall(false, null, AllOk(), "2026-12-16", null, null).Status.Should().Be("Quelle fehlt");
        D.Overall(true, "IOException: x", AllOk(), "2026-12-16", null, null).Status.Should().Be("Fehler");
        var bad = AllOk(); bad.Add(new("Journal vollständig", D.Technical, D.Fail, "1", "0"));
        D.Overall(true, null, bad, "2026-12-16", null, null).Status.Should().Be("Fehler");
        D.Overall(true, null, AllOk(), "2026-12-16", "2026-12-18", null).Status.Should().Be("Konto unvollständig");
        D.Overall(true, null, AllOk(), "2026-12-16", null, null).Should().Be(("läuft", "Konto läuft auf vollständigen Vorwärtssessions.", "ok"));
    }

    private static D.SignalIn Sig(string st, string kind, int id, bool lng, string dec, string day = "2026-11-13", string sess = "NewYork")
        => new(st, kind, id, sess, day, lng, dec, 25000m, 25010m);

    [Fact]
    public void P1_check_counts_taken_longs_and_reports_no_data_instead_of_ok()
    {
        D.P1NoLongTaken(new List<D.SignalIn>()).State.Should().Be(D.NoData);
        D.P1NoLongTaken(new List<D.SignalIn> { Sig("P1", "V1", 175, true, S.ShDecDropped, sess: "London") }).State.Should().Be(D.Ok);
        D.P1NoLongTaken(new List<D.SignalIn> { Sig("P1", "V1", 1, true, S.ShDecTaken) }).State.Should().Be(D.Fail);
    }

    [Fact]
    public void Raw_candidates_must_match_but_P0_need_not_have_taken_each_P1_trade()
    {
        // 13.11.2026: P0 nimmt V1-Long #175 in London und sperrt damit OIP-P-Short #176 in New York; P1 verwirft #175 und nimmt #176.
        var s = new List<D.SignalIn>
        {
            Sig("P0", "V1", 175, true, S.ShDecTaken, sess: "London"), Sig("P0", "OIP-P", 176, false, S.ShDecRejected),
            Sig("P1", "V1", 175, true, S.ShDecDropped, sess: "London"), Sig("P1", "OIP-P", 176, false, S.ShDecTaken),
        };
        D.RawCandidatesEqual(s).State.Should().Be(D.Ok);
        D.P1NoLongTaken(s).State.Should().Be(D.Ok);
        D.RawCandidatesEqual(new List<D.SignalIn> { Sig("P0", "V1", 1, true, S.ShDecTaken), Sig("P1", "V1", 2, false, S.ShDecTaken) }).State.Should().Be(D.Fail);
        D.RawCandidatesEqual(new List<D.SignalIn>()).State.Should().Be(D.NoData);
    }

    [Fact]
    public void Journal_check_finds_missing_duplicate_and_unreadable_lines()
    {
        var sig = new List<D.SignalIn> { Sig("P0", "V1", 1, true, S.ShDecTaken, "2026-12-16"), Sig("P1", "V1", 1, true, S.ShDecDropped, "2026-12-16") };
        var acc = new HashSet<string> { "2026-12-16" };
        const string l0 = "{\"Strategy\":\"P0\",\"Kind\":\"V1\",\"Id\":1,\"Day\":\"2026-12-16\",\"Logged\":\"2026-12-16T17:10:00Z\"}";
        var r = D.JournalCheck(new[] { l0 }, sig, acc);
        r.Expected.Should().Be(2); r.Missing.Should().ContainSingle(); r.LastLogged.Should().Be("2026-12-16T17:10:00Z");
        D.JournalCheck(new[] { l0, l0 }, sig, acc).Duplicates.Should().Be(1);
        D.JournalCheck(new[] { "{kaputt" }, sig, acc).Readable.Should().BeFalse();
        D.JournalCheck(Array.Empty<string>(), sig, new HashSet<string>()).Expected.Should().Be(0);   // vor dem Kontostart wird nichts erwartet
    }

    [Fact]
    public void Journal_append_reports_write_errors_instead_of_swallowing_them()
    {
        var dir = Path.Combine(Path.GetTempPath(), "fob-shadow-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var asDir = Path.Combine(dir, "journal.ndjson"); Directory.CreateDirectory(asDir);    // Zielpfad ist ein Ordner → Schreibfehler
            var bad = D.AppendJournal(asDir, new[] { "{}" });
            bad.Ok.Should().BeFalse(); bad.Written.Should().Be(0); bad.Error.Should().NotBeNullOrEmpty();
            var good = D.AppendJournal(Path.Combine(dir, "ok", "journal.ndjson"), new[] { "{\"a\":1}", "{\"a\":2}" });
            good.Should().Be((true, 2, (string?)null));
            File.ReadAllLines(Path.Combine(dir, "ok", "journal.ndjson")).Should().HaveCount(2);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Git_blob_id_matches_git_and_ignores_line_endings()
    {
        D.GitBlobSha1("hello\n"u8.ToArray()).Should().Be("ce013625030ba8dba906f756967f9e9ca394464a");
        D.GitBlobSha1("hello\r\n"u8.ToArray()).Should().Be("ce013625030ba8dba906f756967f9e9ca394464a");
    }

    [Fact]
    public void Contract_tokens_are_normalised()
        => D.Contracts("x MNQH7 y MNQZ26 MNQZ6").Should().BeEquivalentTo(new[] { "MNQH7", "MNQZ6" });

    [Fact]
    public void Protected_files_still_match_the_frozen_register()
    {
        var root = RepoRoot();
        var (files, cfg) = D.ParseRegister(File.ReadAllText(Path.Combine(root, "docs", "alpha", "ALPHA3_FORWARD_REGISTER.md")));
        files.Should().HaveCount(6);
        cfg.Should().Be("bff530614c0252503a9da6da871e57aafcbda45a1969a4cb36f75e435c3b55ea");
        foreach (var (path, id) in files) D.GitBlobSha1(File.ReadAllBytes(Path.Combine(root, path))).Should().Be(id, path);
    }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "TradingBot.sln")) && !Directory.Exists(Path.Combine(d.FullName, ".git")) && !File.Exists(Path.Combine(d.FullName, ".git"))) d = d.Parent;
        return d!.FullName;
    }
}
