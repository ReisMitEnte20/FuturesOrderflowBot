using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TradingBot.Alpha;

namespace TradingBot.DevDashboard.Services.Alpha;

// ALPHA2-PAIR-01 + CLAUDE-CASH-01 („Vergleich & Auszahlungen“) – nur lesen aus runs/ALPHA2-PAIR-01 und runs/CLAUDE-CASH-01 im Forschungsordner.
public sealed record AlphaPairStartRow(string Start, bool Fair60, string Status, string? PassDay, decimal? Net, decimal? BestDay, decimal? Buffer);
public sealed record AlphaPairOverview(bool Exists, string? Hint, JsonNode? Result, JsonNode? Cash, JsonNode? Register);
public sealed record AlphaPairStarts(bool Exists, string? Hint, string Variant, int Slip, string Stress, int Horizon, List<AlphaPairStartRow> Rows);
public sealed record AlphaPairAccount(bool Exists, string? Hint, string Variant, int Slip, string Start, JsonNode? Detail, List<JsonObject> Trades, JsonNode? Chain);

public sealed partial class AlphaLabService
{
    private static readonly Regex VariantRx = new("^P[0-5]$", RegexOptions.Compiled);
    private static readonly Regex DayRx = new("^20[0-9]{2}-[0-9]{2}-[0-9]{2}$", RegexOptions.Compiled);
    private static readonly HashSet<string> PairStresses = new() { "base", "drop_nov13", "drop_three" };
    private static readonly HashSet<string> PairStatuses = new() { "passed", "lost", "blocked", "open", "missing" };
    private string PairDir => Path.Combine(AlphaHome.Runs(Home), "ALPHA2-PAIR-01");
    private string PairHint => $"ALPHA2-PAIR-01 noch nicht gerechnet ({Path.Combine("runs", "ALPHA2-PAIR-01")} fehlt). Lokal: AlphaLab pair und AlphaLab cash ausführen.";

    public AlphaPairOverview Pair()
    {
        if (!HomeExists) return new(false, HomeHint, null, null, null);
        var res = Json(Path.Combine(PairDir, "result.json"));
        if (res is null) return new(false, PairHint, null, null, null);
        var cash = Json(Path.Combine(AlphaHome.Runs(Home), "CLAUDE-CASH-01", "cash.json"))?.DeepClone();
        if (cash is JsonObject co) co.Remove("chains");   // Ketten nur je Konto (pair/account)
        return new(true, cash is null ? "Auszahlungsteil (CLAUDE-CASH-01) noch nicht gerechnet." : null, res, cash, Json(Path.Combine(PairDir, "register-v1.json")));
    }

    private List<string[]>? Csv(string path) => Cached(path, p =>
    {
        var l = new List<string[]>();
        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        sr.ReadLine();
        string? line;
        while ((line = sr.ReadLine()) is not null) if (line.Length > 0) l.Add(line.Split(','));
        return l;
    });

    private static decimal? Dec(string s) => decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;

    public AlphaPairStarts PairStarts(string? variant, int? slip, string? stress, int? horizon, string? status)
    {
        string v = variant ?? "P0", st = stress ?? "base"; int s = slip ?? 2, h = horizon ?? 60;
        if (!VariantRx.IsMatch(v) || s is not (1 or 2) || !PairStresses.Contains(st) || h is not (14 or 21 or 30 or 45 or 60 or 90) || (status is not null && !PairStatuses.Contains(status)))
            return new(false, "Ungültige Auswahl (Variante P0–P5, 1/2 Ticks, base/drop_nov13/drop_three, Tag 14/21/30/45/60/90).", v, s, st, h, new());
        if (!HomeExists) return new(false, HomeHint, v, s, st, h, new());
        var rows = Csv(Path.Combine(PairDir, "accounts.csv"));
        if (rows is null) return new(false, PairHint, v, s, st, h, new());
        string hs = h.ToString(CultureInfo.InvariantCulture), ss = s.ToString(CultureInfo.InvariantCulture);
        // variant,slip,stress,start,horizon,fair60,status,pass_day,net_usd,best_day_usd,remaining_buffer_usd
        var list = rows.Where(r => r.Length >= 11 && r[0] == v && r[1] == ss && r[2] == st && r[4] == hs && (status is null || r[6] == status))
            .Select(r => new AlphaPairStartRow(r[3], r[5] == "1", r[6], r[7].Length > 0 ? r[7] : null, Dec(r[8]), Dec(r[9]), Dec(r[10]))).ToList();
        return new(true, null, v, s, st, h, list);
    }

    public AlphaPairAccount PairAccount(string? variant, int? slip, string? start)
    {
        string v = variant ?? "P0"; int s = slip ?? 2;
        if (!VariantRx.IsMatch(v) || s is not (1 or 2) || start is null || !DayRx.IsMatch(start)) return new(false, "Ungültige Auswahl.", v, s, start ?? "", null, new(), null);
        if (!HomeExists) return new(false, HomeHint, v, s, start, null, new(), null);
        var starts = Json(Path.Combine(PairDir, "starts.json"));
        if (starts is null) return new(false, PairHint, v, s, start, null, new(), null);
        var det = (starts[$"{v}|{s}"] as JsonArray)?.FirstOrDefault(x => S(x, "Start") == start);
        if (det is null) return new(false, $"Start {start} ist kein Kontostart dieser Auswertung.", v, s, start, null, new(), null);
        // Tradedetails (1 Kontrakt) aus decisions.csv: variant,slip,signal_id,day,session,kind,side,decision,reason,blocking,entry_utc,exit_utc,entry,stop,target,exit,exit_reason,net_usd_1c
        var ids = (det["Taken"] as JsonArray ?? new()).Select(t => I(t, "Id")).Where(x => x is not null).Select(x => x!.Value.ToString(CultureInfo.InvariantCulture)).ToHashSet();
        string ss = s.ToString(CultureInfo.InvariantCulture);
        var trades = (Csv(Path.Combine(PairDir, "decisions.csv")) ?? new()).Where(r => r.Length >= 18 && r[0] == v && r[1] == ss && ids.Contains(r[2]))
            .Select(r => new JsonObject
            {
                ["signalId"] = int.Parse(r[2], CultureInfo.InvariantCulture), ["day"] = r[3], ["session"] = r[4], ["kind"] = r[5], ["side"] = r[6], ["entryUtc"] = r[10], ["exitUtc"] = r[11],
                ["entry"] = Dec(r[12]), ["stop"] = Dec(r[13]), ["target"] = Dec(r[14]), ["exit"] = Dec(r[15]), ["exitReason"] = r[16], ["net1"] = Dec(r[17]),
            }).ToList();
        JsonNode? chain = null;
        var cash = Json(Path.Combine(AlphaHome.Runs(Home), "CLAUDE-CASH-01", "cash.json"));
        if (cash?["chains"]?[$"{v}-Flex-{s}T"] is JsonArray ca) chain = ca.FirstOrDefault(x => S(x, "Start") == start)?.DeepClone();
        return new(true, null, v, s, start, det.DeepClone(), trades, chain);
    }
}
