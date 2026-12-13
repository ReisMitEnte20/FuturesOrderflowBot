using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using TradingBot.Alpha;
using TradingBot.DevDashboard.Services.Alpha;
using Xunit;

namespace TradingBot.Tests.DevDashboard;

/// <summary>
/// Research Lab (/api/alpha): nur lesend. Fehlt der Forschungsordner (frischer Clone), liefern alle Methoden leere, wohlgeformte Antworten
/// mit deutschem Hinweis statt Ausnahmen. Mit einer kleinen Registry im Temp-Ordner: Filter, Sortierung, Seiten, Badges, vollständiges Ergebnis.
/// Keine Marktdaten, keine Execution-Referenz.
/// </summary>
public sealed class AlphaLabServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fob-alpha-lab-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    private AlphaLabService Empty() => new(Path.Combine(_root, "gibt-es-nicht"), Path.Combine(_root, "repo-leer"));

    [Fact]
    public void Missing_home_gives_empty_but_well_formed_answers_with_german_hint()
    {
        var s = Empty();

        var o = s.Overview();
        o.HomeExists.Should().BeFalse();
        o.Hint.Should().Contain("Forschungsordner").And.Contain("nicht gefunden");
        o.Registry.Exists.Should().BeFalse();
        o.Registry.Experiments.Should().Be(0);
        o.Repro.Should().BeNull();
        o.Studies.Select(x => x.Id).Should().BeEquivalentTo(AlphaLabService.ExpectedStudies);
        o.Studies.Should().OnlyContain(x => !x.HasReport && x.Verdict == null);
        o.Data.Exists.Should().BeFalse();
        o.Notes.Should().Contain(n => n.Contains("kein unberührtes Holdout"));

        var page = s.Experiments(new AlphaExperimentQuery());
        page.Exists.Should().BeFalse();
        page.Rows.Should().BeEmpty();
        page.Total.Should().Be(0);
        page.Hint.Should().NotBeNullOrWhiteSpace();

        s.Study("ALPHA-001").Exists.Should().BeFalse();
        s.Study("ALPHA-001").Hint.Should().NotBeNullOrWhiteSpace();
        s.Study("../../etc").Hint.Should().Contain("Ungültige");
        s.Experiment("0123456789abcdef0123").Should().BeNull();
        s.Experiment("nicht-hex").Should().BeNull();
        s.PaperSearch(new AlphaPaperQuery()).Exists.Should().BeFalse();
        s.Mechanisms().Exists.Should().BeFalse();
        s.Strategies().Exists.Should().BeFalse();
        s.PropFirms().Should().HaveCount(2).And.OnlyContain(p => !p.Exists);
        s.Control().Status.Should().BeNull();
        s.Control().Starters.Should().HaveCount(4).And.OnlyContain(x => !x.Exists);
        s.Forward().Exists.Should().BeFalse();
        s.DataQuality().Missing.Should().NotBeEmpty();
        s.SpecSchema().Defaults["Schema"]!.GetValue<string>().Should().Be("alpha-spec-1");
    }

    [Fact]
    public void Answers_serialize_with_camelCase_contract_for_the_dashboard()
    {
        // Gleiche Namensregel wie die Minimal-API (JsonSerializerDefaults.Web) – das React-Dashboard liest diese Schlüssel.
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var s = Empty();
        using var o = JsonDocument.Parse(JsonSerializer.Serialize(s.Overview(), web));
        foreach (var k in new[] { "home", "homeExists", "hint", "repro", "bench", "status", "registry", "studies", "data", "notes" })
            o.RootElement.TryGetProperty(k, out _).Should().BeTrue(k);
        using var p = JsonDocument.Parse(JsonSerializer.Serialize(s.Experiments(new AlphaExperimentQuery()), web));
        foreach (var k in new[] { "exists", "total", "page", "pageSize", "rows", "facets" })
            p.RootElement.TryGetProperty(k, out _).Should().BeTrue(k);
    }

    private static byte[] Gz(string s)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest)) gz.Write(Encoding.UTF8.GetBytes(s));
        return ms.ToArray();
    }

    private (AlphaLabService S, string Home) WithRegistry()
    {
        var home = Path.Combine(_root, "home");
        using (new AlphaRegistry(AlphaHome.Db(home))) { }   // legt das Schema an
        using var c = new SqliteConnection($"Data Source={AlphaHome.Db(home)}");
        c.Open();
        void Row(string hash, string study, string family, string dir, int qty, int trades, double net, double? pf, string spec, string? full)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = @"INSERT INTO experiments(hash,study,family,label,direction,sessions,contracts,slip,trades,net,pf,winrate,expectancy,maxdd,avg_r,net_long,net_short,
                nobest5,nobestday,created,ms,spec,engine,data,full) VALUES($h,$st,$f,$l,$d,'both',$q,1,$t,$n,$pf,50,1,100,0.2,0,0,0,0,'2026-12-13T00:00:00Z',1,$spec,'e','v',$full)";
            cmd.Parameters.AddWithValue("$h", hash); cmd.Parameters.AddWithValue("$st", study); cmd.Parameters.AddWithValue("$f", family);
            cmd.Parameters.AddWithValue("$l", $"{family} {dir} {qty} MNQ"); cmd.Parameters.AddWithValue("$d", dir); cmd.Parameters.AddWithValue("$q", qty);
            cmd.Parameters.AddWithValue("$t", trades); cmd.Parameters.AddWithValue("$n", net); cmd.Parameters.AddWithValue("$pf", (object?)pf ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$spec", spec); cmd.Parameters.AddWithValue("$full", full is null ? DBNull.Value : Gz(full));
            cmd.ExecuteNonQuery();
        }
        string reference = new AlphaSpec { Strategy = "v1" }.ToJson();
        string atr = new AlphaSpec { Strategy = "br0", Stop = new AlphaStop("atr", 3m), Lucid = "Pro" }.ToJson();
        Row("aaaaaaaaaaaaaaaaaaaa", "ALPHA-001", "v1", "both", 1, 142, 3849.5, 1.86, reference, "{\"Hash\":\"aaaaaaaaaaaaaaaaaaaa\",\"Robust\":{\"PositiveMonths\":11,\"Months\":11},\"Trades\":[]}");
        Row("bbbbbbbbbbbbbbbbbbbb", "ALPHA-002", "br0", "both", 1, 105, 4108, 1.64, atr, null);
        Row("cccccccccccccccccccc", "ALPHA-002", "oipp", "short", 3, 17, -544.5, null, new AlphaSpec { Strategy = "oipp", Direction = "short", Contracts = 3 }.ToJson(), null);
        c.Close();
        SqliteConnection.ClearAllPools();   // Schreibverbindung wirklich schließen (WAL-Checkpoint), bevor gelesen wird
        // Bericht mit Kandidat → Badge „candidate“
        var dir = Path.Combine(AlphaHome.Runs(home), "ALPHA-002");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "report.json"), """
            {"Id":"ALPHA-002","Title":"Fläche","Prereg":{"Id":"ALPHA-002","Title":"Fläche","Hypothesis":"H1"},"Total":3,"Done":3,"Seconds":1,"Verdict":"1 Forschungskandidat(en)",
             "Summary":["a"],"Sections":{"groups":[]},"Candidates":[{"Hash":"bbbbbbbbbbbbbbbbbbbb","Label":"B/R0 3× ATR","Group":"br0|both","Why":"Regel"}],
             "CreatedUtc":"2026-12-13T00:00:00Z","DataVersion":"v","Engine":"e","Stopped":false}
            """);
        return (new AlphaLabService(home, Path.Combine(_root, "repo-leer")), home);
    }

    [Fact]
    public void Registry_is_read_only_paged_sorted_filtered_and_badged()
    {
        var (s, home) = WithRegistry();
        var before = File.GetLastWriteTimeUtc(AlphaHome.Db(home));

        var all = s.Experiments(new AlphaExperimentQuery(Sort: "net", Desc: true, PageSize: 2));
        all.Exists.Should().BeTrue();
        all.Total.Should().Be(3);
        all.Rows.Select(r => r.Hash).Should().Equal("bbbbbbbbbbbbbbbbbbbb", "aaaaaaaaaaaaaaaaaaaa");
        all.Rows[0].Badge.Should().Be("candidate");
        all.Rows[0].CandidateOf.Should().Contain("ALPHA-002");
        all.Rows[0].Lucid.Should().Be("Pro");
        all.Rows[1].Badge.Should().Be("reference");
        all.Rows[1].PositiveMonths.Should().Be(11);
        all.Facets.Studies.Should().Equal("ALPHA-001", "ALPHA-002");

        var page2 = s.Experiments(new AlphaExperimentQuery(Sort: "net", Desc: true, Page: 2, PageSize: 2));
        page2.Rows.Should().ContainSingle(r => r.Hash == "cccccccccccccccccccc" && r.Badge == "trial");

        s.Experiments(new AlphaExperimentQuery(Contracts: 1, MinTrades: 30)).Total.Should().Be(2);
        s.Experiments(new AlphaExperimentQuery(Lucid: "none")).Total.Should().Be(2);
        s.Experiments(new AlphaExperimentQuery(Study: "ALPHA-002", Direction: "short")).Rows.Should().ContainSingle();
        // Unbekannte Sortierspalte → Standard (kein SQL aus Nutzereingabe)
        s.Experiments(new AlphaExperimentQuery(Sort: "net; DROP TABLE experiments")).Sort.Should().Be("net");

        s.Experiment("aaaaaaaaaaaaaaaaaaaa").Should().Contain("\"PositiveMonths\":11");
        s.Experiment("bbbbbbbbbbbbbbbbbbbb").Should().BeNull();   // nur Kennzahlen gespeichert

        var studies = s.Studies();
        studies.Single(x => x.Id == "ALPHA-002").HasReport.Should().BeTrue();
        studies.Single(x => x.Id == "ALPHA-002").Candidates.Should().Be(1);
        studies.Single(x => x.Id == "ALPHA-002").RegistryTrials.Should().Be(2);
        s.Study("alpha-002").Report!["Verdict"]!.GetValue<string>().Should().StartWith("1 Forschungskandidat");

        SqliteConnection.ClearAllPools();
        File.GetLastWriteTimeUtc(AlphaHome.Db(home)).Should().Be(before);
    }

    [Fact]
    public void Reference_badge_only_for_original_rule()
    {
        AlphaLabService.IsReference(new AlphaSpec { Strategy = "br0", Contracts = 3, Lucid = "Flex", SlipTicks = 2 }.ToJson()).Should().BeTrue();
        AlphaLabService.IsReference(new AlphaSpec { Target = new AlphaTarget("r", 2.5m) }.ToJson()).Should().BeFalse();
        AlphaLabService.IsReference(new AlphaSpec { Direction = "long" }.ToJson()).Should().BeFalse();
        AlphaLabService.IsReference(new AlphaSpec { BreakEvenR = 1m }.ToJson()).Should().BeFalse();
        AlphaLabService.IsReference("kein json").Should().BeFalse();
    }
}
