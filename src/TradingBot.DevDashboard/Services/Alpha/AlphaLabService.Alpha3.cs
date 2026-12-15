using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using TradingBot.Alpha;

namespace TradingBot.DevDashboard.Services.Alpha;

// PROJECT ALPHA III – nur lesen: Ergebnisse aus runs/ALPHA3-* und ALPHA2-PAIR-01, Sessiondaten (1m + Delta) für das Trade-Replay.
// Keine Rechnung, keine Prozessstarts, keine Orders. Historische Forschung (Jan.–Nov. 2026) – getrennt vom Vorwärts-Shadow.

public sealed record Alpha3Overview(bool Exists, string? Hint, JsonNode? Xval, JsonNode? Stats, JsonNode? Mech, JsonNode? Ml, JsonNode? Adverse,
    List<JsonObject> Robustness, List<JsonObject> Daily, JsonNode? Money, List<JsonObject> Inventory, JsonNode? Blocks = null, JsonNode? MlDiag = null);
public sealed record Alpha3Trade(string Variant, int Slip, int SignalId, string Day, string Session, string Kind, string Side, string Decision, string? Reason,
    string? EntryUtc, string? ExitUtc, decimal? Entry, decimal? Stop, decimal? Target, decimal? Exit, string? ExitReason, decimal? Net1);
/// <summary>1m-Kerze; Lv = Footprint je Preis [Preis, Bid-Volumen, Ask-Volumen] (Minutensumme, keine Reihenfolge).</summary>
public sealed record Alpha3Bar(string T, decimal O, decimal H, decimal L, decimal C, decimal V, decimal Delta, decimal[][] Lv);
public sealed record Alpha3Session(bool Exists, string? Hint, string Day, string Session, string Source, List<Alpha3Bar> Bars, List<Alpha3Trade> Trades);

public sealed partial class AlphaLabService
{
    private static readonly HashSet<string> Alpha3Variants = new() { "P0", "P1", "P2", "P3", "P4", "P5" };

    private List<JsonObject> CsvObjects(string path)
    {
        var res = new List<JsonObject>();
        if (!File.Exists(path)) return res;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        var head = sr.ReadLine() is { } h0 ? SplitCsv(h0) : null;
        if (head is null) return res;
        string? line;
        while ((line = sr.ReadLine()) is not null)
        {
            if (line.Length == 0) continue;
            var c = SplitCsv(line);
            var o = new JsonObject();
            for (int i = 0; i < head.Length && i < c.Length; i++)
            {
                var x = c[i];
                bool dateLike = x.Length > 1 && x.IndexOf('-', 1) > 0;
                o[head[i]] = !dateLike && decimal.TryParse(x, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? JsonValue.Create(d) : JsonValue.Create(x);
            }
            res.Add(o);
        }
        return res;
    }

    /// <summary>Eine CSV-Zeile mit Anführungszeichen (RFC 4180, ohne Zeilenumbrüche im Feld).</summary>
    public static string[] SplitCsv(string line)
    {
        var res = new List<string>(); var sb = new System.Text.StringBuilder(); bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (q) { if (ch == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(ch); }
            else if (ch == '"') q = true;
            else if (ch == ',') { res.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        res.Add(sb.ToString());
        return res.ToArray();
    }

    /// <summary>Alle ALPHA3-Ergebnisse in einer Antwort (für Command Center, Vergleich, Geld, Research Lab, Datenqualität).</summary>
    public Alpha3Overview Alpha3()
    {
        if (!HomeExists) return new(false, HomeHint, null, null, null, null, null, new(), new(), null, new());
        var runs = AlphaHome.Runs(Home);
        string R(string id, string f) => Path.Combine(runs, id, f);
        if (!Directory.Exists(Path.Combine(runs, "ALPHA3-ROBUST-01")))
            return new(false, "ALPHA3 noch nicht gerechnet (runs/ALPHA3-ROBUST-01 fehlt). Lokal: AlphaLab robust und money ausführen.", null, null, null, null, null, new(), new(), null, new());
        var xval = Json(R("ALPHA3-XVAL-01", "xval.json"))?.DeepClone();
        if (xval is JsonObject xo)
            foreach (var k in new[] { "decisions", "accounts", "funded_same_starts", "extra_july" })
                if (xo[k] is JsonObject t) t.Remove("first_difference_per_group");
        var money = Json(R("ALPHA3-MONEY-01", "money.json"));
        var inv = CsvObjects(Path.Combine(Home, "alpha3", "data_inventory.csv"));
        return new(true, null, xval, Json(R("ALPHA3-STATS-01", "stats.json")), Json(R("ALPHA3-MECH-01", "mech.json")), Json(R("ALPHA3-ML-01", "ml.json")),
            Json(R("ALPHA3-ROBUST-01", "adverse_gap.json")), CsvObjects(R("ALPHA3-ROBUST-01", "robustness.csv")), CsvObjects(R("ALPHA3-ROBUST-01", "daily.csv")),
            money, inv, Json(R("ALPHA3-MONEY-BLOCKS-01", "blocks_summary.json")), Json(R("ALPHA3-ML-DIAG-01", "ml_diag.json")));
    }

    private IEnumerable<Alpha3Trade> PairDecisions()
    {
        var rows = Csv(Path.Combine(PairDir, "decisions.csv")) ?? new();
        static string? N(string s) => s.Length == 0 ? null : s;
        foreach (var r in rows.Where(r => r.Length >= 18))
            yield return new Alpha3Trade(r[0], int.Parse(r[1], CultureInfo.InvariantCulture), int.Parse(r[2], CultureInfo.InvariantCulture), r[3], r[4], r[5], r[6], r[7], N(r[8]),
                N(r[10]), N(r[11]), Dec(r[12]), Dec(r[13]), Dec(r[14]), Dec(r[15]), N(r[16]), Dec(r[17]));
    }

    /// <summary>Entscheidungen (genommen und nicht genommen) einer Variante – Grundlage des Trade Explorers.</summary>
    public List<Alpha3Trade> Alpha3Trades(string? variant, int? slip)
    {
        string v = variant ?? "P0"; int s = slip ?? 1;
        if (!Alpha3Variants.Contains(v) || s is not (1 or 2) || !HomeExists) return new();
        return PairDecisions().Where(t => t.Variant == v && t.Slip == s).ToList();
    }

    /// <summary>1m-Kerzen mit Delta (Ask − Bid je Minute) einer Forschungssession und die P0/P1-Entscheidungen dieses Tages. Keine Intrabar-Ticks.</summary>
    public Alpha3Session Alpha3Session(string? day, string? session)
    {
        string d = day ?? "", s = session ?? "";
        if (!DayRx.IsMatch(d) || s is not ("London" or "NewYork")) return new(false, "Ungültige Auswahl.", d, s, "", new(), new());
        if (!HomeExists) return new(false, HomeHint, d, s, "", new(), new());
        var f = Path.Combine(AlphaHome.Data(Home), "footprint1m", $"{s}_{d}.json.gz");
        if (!File.Exists(f)) return new(false, $"Keine Footprint-Datei für {s} {d} (Session nicht im Datensatz oder unvollständig).", d, s, "", new(), new());
        var bars = new List<Alpha3Bar>();
        using (var fs = File.OpenRead(f))
        using (var gz = new GZipStream(fs, CompressionMode.Decompress))
        using (var doc = JsonDocument.Parse(gz))
            foreach (var m in doc.RootElement.GetProperty("minutes").EnumerateArray())
                bars.Add(new Alpha3Bar(m.GetProperty("t").GetString()!, m.GetProperty("o").GetDecimal(), m.GetProperty("h").GetDecimal(), m.GetProperty("l").GetDecimal(),
                    m.GetProperty("c").GetDecimal(), m.GetProperty("v").GetDecimal(), m.GetProperty("ask").GetDecimal() - m.GetProperty("bid").GetDecimal(),
                    m.TryGetProperty("lv", out var lv) ? lv.EnumerateArray().Select(x => new[] { x[0].GetDecimal(), x[1].GetDecimal(), x[2].GetDecimal() }).ToArray() : Array.Empty<decimal[]>()));
        var trades = PairDecisions().Where(t => t.Day == d && t.Session == s && t.Slip == 1 && (t.Variant is "P0" or "P1")).ToList();
        return new(true, null, d, s, "ATAS-Replay „CandlesAndGeneratedBestPrices“ → 1m-Footprint (Bid/Ask je Minute original; Reihenfolge innerhalb der Minute nicht belegt)", bars, trades);
    }
}
