using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace TradingBot.Alpha;

/// <summary>Zeile der Ergebnistabelle (Leaderboard): Kennzahlen eines Versuchs.</summary>
public sealed record AlphaRow(string Hash, string Study, string Family, string Label, string Direction, string Sessions, int Contracts, int SlipTicks, int Trades,
    double Net, double? Pf, double WinRate, double Expectancy, double MaxDd, double AvgR, double NetLong, double NetShort, double NetNoBest5, double NetNoBestDay,
    int? Pass14, int? Pass30, int? Pass60, int? Lost60, int? Blocked60, int? Starts, int? FairPass60, int? FairN, int? Payouts, string Created, double Ms, string Spec);

/// <summary>Registrierte (vorab festgelegte) Studie.</summary>
public sealed record AlphaStudyRow(string Id, string Title, string Status, string Prereg, string Created, int Total, int Done, string? Summary);

/// <summary>
/// Lokale Forschungsdatenbank (SQLite, ein File, außerhalb des Repos). Speichert JEDEN Versuch einschließlich verworfener Varianten – Voraussetzung für die
/// Bewertung der gesamten Suchfamilie. Identische Versuche (gleicher Hash) werden nicht neu gerechnet. Vollständige Ergebnisse (mit Trades) nur auf Wunsch,
/// gzip-komprimiert; sonst nur Kennzahlen (Trades werden aus Konfiguration + Daten deterministisch rekonstruiert).
/// </summary>
public sealed class AlphaRegistry : IDisposable
{
    private readonly SqliteConnection _c;
    private readonly object _lock = new();
    public string Path { get; }

    public AlphaRegistry(string path, bool readOnly = false)
    {
        Path = path;
        if (!readOnly) Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        _c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate, Cache = SqliteCacheMode.Shared }.ToString());
        _c.Open();
        if (readOnly) return;
        Exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;");
        Exec(@"CREATE TABLE IF NOT EXISTS experiments(hash TEXT PRIMARY KEY, study TEXT NOT NULL, family TEXT, label TEXT, direction TEXT, sessions TEXT, contracts INT, slip INT,
            trades INT, net REAL, pf REAL, winrate REAL, expectancy REAL, maxdd REAL, avg_r REAL, net_long REAL, net_short REAL, nobest5 REAL, nobestday REAL,
            pass14 INT, pass30 INT, pass60 INT, lost60 INT, blocked60 INT, starts INT, fair_pass60 INT, fair_n INT, payouts INT, created TEXT, ms REAL, spec TEXT, engine TEXT, data TEXT, full BLOB);
            CREATE INDEX IF NOT EXISTS ix_exp_study ON experiments(study);
            CREATE TABLE IF NOT EXISTS studies(id TEXT PRIMARY KEY, title TEXT, status TEXT, prereg TEXT, created TEXT, total INT, done INT, summary TEXT);
            CREATE TABLE IF NOT EXISTS errors(at TEXT, study TEXT, hash TEXT, message TEXT);");
    }

    private void Exec(string sql) { using var cmd = _c.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery(); }

    public bool Has(string hash)
    {
        lock (_lock)
        {
            using var cmd = _c.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM experiments WHERE hash=$h"; cmd.Parameters.AddWithValue("$h", hash);
            return cmd.ExecuteScalar() is not null;
        }
    }

    public HashSet<string> Hashes(string? study = null)
    {
        lock (_lock)
        {
            using var cmd = _c.CreateCommand();
            cmd.CommandText = study is null ? "SELECT hash FROM experiments" : "SELECT hash FROM experiments WHERE study=$s";
            if (study is not null) cmd.Parameters.AddWithValue("$s", study);
            using var r = cmd.ExecuteReader(); var set = new HashSet<string>();
            while (r.Read()) set.Add(r.GetString(0));
            return set;
        }
    }

    private static byte[] Gz(string s)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest)) gz.Write(Encoding.UTF8.GetBytes(s));
        return ms.ToArray();
    }
    private static string UnGz(byte[] b)
    {
        using var gz = new GZipStream(new MemoryStream(b), CompressionMode.Decompress);
        using var sr = new StreamReader(gz, Encoding.UTF8);
        return sr.ReadToEnd();
    }

    /// <summary>Speichert Ergebnisse in einer Transaktion (vorhandene Hashes werden überschrieben – gleicher Hash = gleiches Ergebnis).</summary>
    public void Put(string study, IEnumerable<AlphaResult> results, string dataVersion, bool keepFull)
    {
        lock (_lock)
        {
            using var tx = _c.BeginTransaction();
            foreach (var res in results)
            {
                using var cmd = _c.CreateCommand(); cmd.Transaction = tx;
                cmd.CommandText = @"INSERT OR REPLACE INTO experiments VALUES($hash,$study,$family,$label,$dir,$sess,$qty,$slip,$trades,$net,$pf,$wr,$exp,$dd,$ar,$nl,$ns,$nb5,$nbd,
                    $p14,$p30,$p60,$l60,$b60,$starts,$fp60,$fn,$pay,$created,$ms,$spec,$engine,$data,$full)";
                var s = res.Stats; var sp = res.Spec; var l = res.Lucid;
                AlphaCount? C(string view, int h) => l?.Counts[view][h.ToString()];
                object N(object? o) => o ?? DBNull.Value;
                cmd.Parameters.AddWithValue("$hash", res.Hash); cmd.Parameters.AddWithValue("$study", study); cmd.Parameters.AddWithValue("$family", sp.Strategy);
                cmd.Parameters.AddWithValue("$label", res.Label); cmd.Parameters.AddWithValue("$dir", sp.Direction); cmd.Parameters.AddWithValue("$sess", sp.Sessions);
                cmd.Parameters.AddWithValue("$qty", sp.Contracts); cmd.Parameters.AddWithValue("$slip", sp.SlipTicks); cmd.Parameters.AddWithValue("$trades", s.Trades);
                cmd.Parameters.AddWithValue("$net", (double)s.Net); cmd.Parameters.AddWithValue("$pf", N(s.ProfitFactor is { } pf ? (double)pf : null));
                cmd.Parameters.AddWithValue("$wr", (double)s.WinRate); cmd.Parameters.AddWithValue("$exp", (double)s.Expectancy); cmd.Parameters.AddWithValue("$dd", (double)s.MaxDrawdown);
                cmd.Parameters.AddWithValue("$ar", (double)s.AvgRMultiple);
                cmd.Parameters.AddWithValue("$nl", (double)(res.Splits.FirstOrDefault(x => x.Key == "Long")?.Net ?? 0m));
                cmd.Parameters.AddWithValue("$ns", (double)(res.Splits.FirstOrDefault(x => x.Key == "Short")?.Net ?? 0m));
                cmd.Parameters.AddWithValue("$nb5", (double)res.Robust.NetNoBest5); cmd.Parameters.AddWithValue("$nbd", (double)res.Robust.NetNoBestDay);
                cmd.Parameters.AddWithValue("$p14", N(C("alle", 14)?.Passed)); cmd.Parameters.AddWithValue("$p30", N(C("alle", 30)?.Passed));
                cmd.Parameters.AddWithValue("$p60", N(C("alle", 60)?.Passed)); cmd.Parameters.AddWithValue("$l60", N(C("alle", 60)?.Lost));
                cmd.Parameters.AddWithValue("$b60", N(C("alle", 60)?.Blocked)); cmd.Parameters.AddWithValue("$starts", N(C("alle", 60)?.N));
                cmd.Parameters.AddWithValue("$fp60", N(C("fair60", 60)?.Passed)); cmd.Parameters.AddWithValue("$fn", N(C("fair60", 60)?.N));
                cmd.Parameters.AddWithValue("$pay", N(l?.FundedPayout));
                cmd.Parameters.AddWithValue("$created", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")); cmd.Parameters.AddWithValue("$ms", res.Ms);
                cmd.Parameters.AddWithValue("$spec", sp.ToJson()); cmd.Parameters.AddWithValue("$engine", AlphaHash.EngineVersion); cmd.Parameters.AddWithValue("$data", dataVersion);
                cmd.Parameters.AddWithValue("$full", keepFull ? Gz(JsonSerializer.Serialize(res)) : DBNull.Value);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public AlphaResult? Full(string hash)
    {
        lock (_lock)
        {
            using var cmd = _c.CreateCommand();
            cmd.CommandText = "SELECT full FROM experiments WHERE hash=$h"; cmd.Parameters.AddWithValue("$h", hash);
            return cmd.ExecuteScalar() is byte[] b ? JsonSerializer.Deserialize<AlphaResult>(UnGz(b)) : null;
        }
    }

    public List<AlphaRow> Rows(string? study = null, int limit = 100000)
    {
        lock (_lock)
        {
            using var cmd = _c.CreateCommand();
            cmd.CommandText = @"SELECT hash,study,family,label,direction,sessions,contracts,slip,trades,net,pf,winrate,expectancy,maxdd,avg_r,net_long,net_short,nobest5,nobestday,
                pass14,pass30,pass60,lost60,blocked60,starts,fair_pass60,fair_n,payouts,created,ms,spec FROM experiments" + (study is null ? "" : " WHERE study=$s") + " LIMIT $lim";
            if (study is not null) cmd.Parameters.AddWithValue("$s", study);
            cmd.Parameters.AddWithValue("$lim", limit);
            using var r = cmd.ExecuteReader(); var res = new List<AlphaRow>();
            int? I(int k) => r.IsDBNull(k) ? null : r.GetInt32(k);
            while (r.Read())
                res.Add(new AlphaRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8),
                    r.GetDouble(9), r.IsDBNull(10) ? null : r.GetDouble(10), r.GetDouble(11), r.GetDouble(12), r.GetDouble(13), r.GetDouble(14), r.GetDouble(15), r.GetDouble(16),
                    r.GetDouble(17), r.GetDouble(18), I(19), I(20), I(21), I(22), I(23), I(24), I(25), I(26), I(27), r.GetString(28), r.GetDouble(29), r.GetString(30)));
            return res;
        }
    }

    public void PutStudy(AlphaStudyRow s)
    {
        lock (_lock)
        {
            using var cmd = _c.CreateCommand();
            cmd.CommandText = "INSERT OR REPLACE INTO studies VALUES($id,$t,$st,$p,$c,$tot,$d,$sum)";
            cmd.Parameters.AddWithValue("$id", s.Id); cmd.Parameters.AddWithValue("$t", s.Title); cmd.Parameters.AddWithValue("$st", s.Status);
            cmd.Parameters.AddWithValue("$p", s.Prereg); cmd.Parameters.AddWithValue("$c", s.Created); cmd.Parameters.AddWithValue("$tot", s.Total);
            cmd.Parameters.AddWithValue("$d", s.Done); cmd.Parameters.AddWithValue("$sum", (object?)s.Summary ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    public List<AlphaStudyRow> Studies()
    {
        lock (_lock)
        {
            using var cmd = _c.CreateCommand();
            cmd.CommandText = "SELECT id,title,status,prereg,created,total,done,summary FROM studies ORDER BY id";
            using var r = cmd.ExecuteReader(); var res = new List<AlphaStudyRow>();
            while (r.Read()) res.Add(new AlphaStudyRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5), r.GetInt32(6), r.IsDBNull(7) ? null : r.GetString(7)));
            return res;
        }
    }

    public void Error(string study, string hash, string message)
    {
        lock (_lock)
        {
            using var cmd = _c.CreateCommand();
            cmd.CommandText = "INSERT INTO errors VALUES($a,$s,$h,$m)";
            cmd.Parameters.AddWithValue("$a", DateTime.UtcNow.ToString("o")); cmd.Parameters.AddWithValue("$s", study); cmd.Parameters.AddWithValue("$h", hash); cmd.Parameters.AddWithValue("$m", message);
            cmd.ExecuteNonQuery();
        }
    }

    public int Count(string? study = null)
    {
        lock (_lock)
        {
            using var cmd = _c.CreateCommand();
            cmd.CommandText = study is null ? "SELECT COUNT(*) FROM experiments" : "SELECT COUNT(*) FROM experiments WHERE study=$s";
            if (study is not null) cmd.Parameters.AddWithValue("$s", study);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    public void Dispose() => _c.Dispose();
}
