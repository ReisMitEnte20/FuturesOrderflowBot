using System.Globalization;
using System.Text.Json;
using TradingBot.Alpha;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.AlphaLab;

public sealed record ReproCheck(string Name, string Expected, string Actual, bool Ok, string? Note = null);
public sealed record ReproReport(string CreatedUtc, string DataVersion, string Engine, int Sessions, int Days, List<ReproCheck> Checks, bool AllOk);

/// <summary>
/// Reproduktion der Referenzwerte mit der gemeinsamen Alpha-Engine – Pflicht vor jeder neuen Forschung. Vergleicht (1) die Signale/Kandidaten Trade für Trade
/// mit dem gespeicherten Lauf e30-20261210-192233 (cands.1/2.json), (2) NY POC V1 sequenziell (142 Trades / +3.880,74 bzw. +3.849,50),
/// (3) die Lucid-Konten je Start mit dem gespeicherten E60-Lauf (B/R0 Tag 30: 15 bestanden, Tag 60: 81 von 165, fair60 59 von 129).
/// </summary>
public static class Repro
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static string N(decimal d) => d.ToString("N2", De);

    public static ReproReport Run(AlphaRunner run, string refDir)
    {
        var checks = new List<ReproCheck>();
        var inst = run.Instrument;
        string e30 = Path.Combine(refDir, "lucid-eval30-runs", "e30-20261210-192233");
        string e60 = Path.Combine(refDir, "lucid-eval60-runs", "e60-20261211-011303");
        var json = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        // (1) Kandidaten je Trade
        foreach (var slip in new[] { 1, 2 })
        {
            var refC = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(e30, $"cands.{slip}.json")), json)!;
            var spec = new AlphaSpec { Strategy = "br0", FeePerSide = inst.LucidFeePerSide, SlipTicks = slip };
            var (mine, _, _) = run.Candidates(spec);
            foreach (var kind in new[] { "V1", "OIP-P" })
            {
                string K(LtTrade t) => $"{t.Kind}|{t.Session}|{t.Day}|{t.EntryUtc.UtcDateTime:O}|{t.Long}|{t.Entry:0.00}|{t.Stop:0.00}|{t.Exit:0.00}|{t.ExitReason}|{t.Net1:0.00}|{t.Ambiguous}";
                var a = refC[kind].Select(K).ToList();
                var b = mine.Where(t => t.Lt.Kind == kind).Select(t => K(t.Lt)).ToList();
                var bs = b.ToHashSet(); var asSet = a.ToHashSet();
                int onlyRef = a.Count(x => !bs.Contains(x)), onlyMine = b.Count(x => !asSet.Contains(x));
                checks.Add(new($"Kandidaten {kind} ({slip} Tick, {inst.LucidFeePerSide.ToString("0.00", De)} USD/Seite) Trade für Trade = gespeicherter Lauf e30",
                    $"{a.Count} Trades, 0 Abweichungen", $"{b.Count} Trades, {onlyRef} nur Referenz, {onlyMine} nur Alpha", onlyRef == 0 && onlyMine == 0 && a.Count == b.Count,
                    onlyRef + onlyMine > 0 ? "Beispiele: " + string.Join(" ; ", a.Where(x => !bs.Contains(x)).Take(2).Concat(b.Where(x => !asSet.Contains(x)).Take(2))) : null));
            }
        }

        // (2) NY POC V1 sequenziell ohne Konto
        foreach (var (fee, exp, label) in new[] { (inst.BrokerFeePerSide, 3880.74m, "ursprüngliches Gebührenprofil"), (inst.LucidFeePerSide, 3849.50m, "0,50 USD je Seite") })
        {
            var r = run.Run(new AlphaSpec { Strategy = "v1", FeePerSide = fee, SlipTicks = 1 }, keepTrades: false);
            checks.Add(new($"NY POC V1 · 1 MNQ · 1 Tick · {label} ({fee.ToString("0.00", De)} USD/Seite)", $"142 Trades / {N(exp)} USD",
                $"{r.Stats.Trades} Trades / {N(r.Stats.Net)} USD · PF {r.Stats.ProfitFactor?.ToString("0.00", De)}", r.Stats.Trades == 142 && r.Stats.Net == exp));
        }

        // (3) Lucid-Konten B/R0 und A/R0 (LucidFlex 50K, 3 MNQ fest, 1 Tick) je Start gegen E60
        var e60Run = JsonDocument.Parse(File.ReadAllText(Path.Combine(e60, "summary.json")));
        foreach (var (fam, key) in new[] { ("br0", "B-R0"), ("v1", "A-R0") })
        {
            var spec = new AlphaSpec { Strategy = fam, Contracts = 3, FeePerSide = inst.LucidFeePerSide, SlipTicks = 1, Lucid = "Flex" };
            var res = run.Run(spec, keepTrades: false);
            var l = res.Lucid!;
            var saved = e60Run.RootElement.GetProperty("Accounts").GetProperty($"{key}|1").EnumerateArray()
                .ToDictionary(a => a.GetProperty("Start").GetString()!, a => a.GetProperty("Status"));
            int diff = 0; var ex = new List<string>();
            foreach (var a in l.Accounts)
            {
                if (!saved.TryGetValue(a.Start, out var st)) { diff++; continue; }
                foreach (var h in new[] { "14", "30", "45", "60" })
                    if (st.GetProperty(h).GetString() != a.Status[h]) { diff++; if (ex.Count < 3) ex.Add($"{a.Start} Tag {h}: Referenz {st.GetProperty(h).GetString()}, Alpha {a.Status[h]}"); }
            }
            var c30 = l.Counts["alle"]["30"]; var c60 = l.Counts["alle"]["60"]; var f60 = l.Counts["fair60"]["60"];
            string expTxt = key == "B-R0" ? "Tag 30: 15 von 165 · Tag 60: 81 von 165 · fair60: 59 von 129" : "Tag 30: 9 von 165";
            bool ok = diff == 0 && l.Accounts.Count == saved.Count && (key != "B-R0" || (c30.Passed == 15 && c30.N == 165 && c60.Passed == 81 && f60.Passed == 59 && f60.N == 129))
                      && (key != "A-R0" || c30.Passed == 9);
            checks.Add(new($"{key} LucidFlex 50K · 3 MNQ · 1 Tick: Status je Start (Tag 14/30/45/60) = gespeicherter Lauf e60",
                expTxt + " · 0 Abweichungen", $"Tag 30: {c30.Passed} von {c30.N} · Tag 60: {c60.Passed} von {c60.N} · fair60: {f60.Passed} von {f60.N} · {diff} Abweichungen",
                ok, ex.Count > 0 ? string.Join(" ; ", ex) : null));
        }
        return new ReproReport(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"), run.Data.Version, AlphaHash.EngineVersion, run.Data.Sessions.Count, run.Data.Days.Count, checks,
            checks.All(c => c.Ok));
    }
}
