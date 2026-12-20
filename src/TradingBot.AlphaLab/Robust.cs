using System.Globalization;
using System.Text;
using System.Text.Json;
using TradingBot.Alpha;

namespace TradingBot.AlphaLab;

/// <summary>
/// ALPHA3-ROBUST-01 (docs/alpha/ALPHA3_ROBUSTNESS.md): Diagnosen ohne neue Parameter. Jede Variante hat eine eindeutige ID
/// (variant|slip|stress|exec). Konten werden nach jeder Änderung VOLLSTÄNDIG neu simuliert (keine Subtraktion alter Gewinne).
/// (A) Einzeltage 25.06./15.07./31.07./20.10./13.11. einzeln und gemeinsam · (B) Leave-One-Month-Out · (C) Ausführungsstress: Slippage 0–4,
/// Gebühren 0,50–1,50 je Seite, Einstieg +1/+2/+3 min, verpasste Fills 10/20 % (Seed 13122026, 100 Wiederholungen), adverse Ausführung in
/// unvollständigen Sessions (nur 1-MNQ-Netto). Tagesreihen (daily.csv) für die Statistik (SPA/RC/PBO/DSR, Walk-Forward) in Python.
/// Die Daten 02.01.–24.11.2026 sind Forschungshistorie, kein Holdout.
/// </summary>
public static class Robust
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static readonly string[] KeyDays = { "2026-06-25", "2026-07-15", "2026-07-31", "2026-10-20", "2026-11-13" };

    public sealed record Row(string Id, string Variant, int Slip, string Stress, string Exec, int Trades, decimal Net, decimal MaxDd, int FairN, int FairPass, int FairLost,
        int FairBlocked, int AllPass30, int AllPass60, int NewPass, int LostPass, string Note);

    private static Row Measure(AlphaRunner run, Pair.Variant v, AlphaSpec spec, string stress, string exec, List<PairAccount>? p0Acc, string note,
        out List<PairAccount> acc, out List<AlphaTrade> taken)
    {
        (_, taken) = Pair.Decide(run, v, spec);
        var m = Pair.Measure(taken, run.Instrument.PointValue);
        acc = Pair.Accounts(run, v, spec, stress, out _);
        var f60 = acc.Where(a => a.Fair60 && a.Horizon == 60).ToList();
        int np = 0, lp = 0;
        if (p0Acc is not null)
        {
            var p0 = p0Acc.Where(a => a.Fair60 && a.Horizon == 60).ToDictionary(a => a.Start, a => a.Status == "passed");
            np = f60.Count(a => a.Status == "passed" && !p0[a.Start]); lp = f60.Count(a => a.Status != "passed" && p0[a.Start]);
        }
        string id = $"{v.Key}|{spec.SlipTicks}|{stress}|{exec}";
        return new Row(id, v.Key, spec.SlipTicks, stress, exec, m.Trades, m.Net, m.MaxDd, f60.Count, f60.Count(a => a.Status == "passed"), f60.Count(a => a.Status == "lost"),
            f60.Count(a => a.Status == "blocked"), acc.Count(a => a.Horizon == 30 && a.Status == "passed"), acc.Count(a => a.Horizon == 60 && a.Status == "passed"), np, lp, note);
    }

    public static int Run(AlphaRunner run, string home, string outDir, JsonSerializerOptions json)
    {
        Directory.CreateDirectory(outDir);
        var rows = new List<Row>();
        var days = run.Data.Days;
        var vP = Pair.Variants.ToDictionary(v => v.Key);
        var accOut = new StringBuilder("id,variant,slip,stress,start,horizon,fair60,status,pass_day,net_usd\n");
        void Keep(string id, List<PairAccount> acc)
        {
            foreach (var a in acc.Where(a => a.Horizon is 30 or 60))
                accOut.Append(string.Join(",", id, a.Variant, a.Slip, a.Stress, a.Start, a.Horizon, a.Fair60 ? 1 : 0, a.Status, a.PassDay ?? "", a.Net?.ToString("0.00", Inv) ?? "")).Append('\n');
        }

        // (A) Einzeltage – alle Varianten P0–P5, 1/2 Ticks
        var stresses = new List<(string Key, List<string>? Days)> { ("base", null) };
        stresses.AddRange(KeyDays.Select(d => ($"drop_{d[5..7]}{d[8..]}", (List<string>?)new List<string> { d })));
        stresses.Add(("drop_all5", KeyDays.ToList()));
        stresses.Add(("drop_three", new List<string> { "2026-06-25", "2026-07-31", "2026-10-20" }));
        foreach (var slip in new[] { 1, 2 })
            foreach (var (sk, drop) in stresses)
            {
                var r0 = Measure(run, vP["P0"], Pair.Spec(run, vP["P0"], slip, drop), sk, "ref", null, "", out var acc0, out _);
                rows.Add(r0); Keep(r0.Id, acc0);
                foreach (var v in Pair.Variants.Where(v => v.Key != "P0"))
                {
                    var r = Measure(run, v, Pair.Spec(run, v, slip, drop), sk, "ref", acc0, "", out var acc, out _);
                    rows.Add(r); Keep(r.Id, acc);
                }
            }
        Console.WriteLine($"(A) {rows.Count} Zeilen");

        // (B) Leave-One-Month-Out – P0/P1
        foreach (var slip in new[] { 1, 2 })
            foreach (var month in days.Select(d => d[..7]).Distinct())
            {
                var drop = days.Where(d => d.StartsWith(month)).ToList();
                var r0 = Measure(run, vP["P0"], Pair.Spec(run, vP["P0"], slip, drop), $"lomo_{month}", "ref", null, "", out var acc0, out _);
                rows.Add(r0);
                rows.Add(Measure(run, vP["P1"], Pair.Spec(run, vP["P1"], slip, drop), $"lomo_{month}", "ref", acc0, "", out _, out _));
            }
        Console.WriteLine($"(B) {rows.Count} Zeilen");

        // (C) Ausführungsstress – P0/P1
        foreach (var vk in new[] { "P0", "P1" })
        {
            var v = vP[vk];
            foreach (var slip in new[] { 0, 3, 4 }) rows.Add(Measure(run, v, Pair.Spec(run, v, slip, null), "base", $"slip{slip}", null, "", out _, out _));
            foreach (var fee in new[] { 0.75m, 1.00m, 1.50m })
                foreach (var slip in new[] { 1, 2 })
                    rows.Add(Measure(run, v, Pair.Spec(run, v, slip, null) with { FeePerSide = fee }, "base", $"fee{fee.ToString("0.00", Inv)}", null, "", out _, out _));
            foreach (var delay in new[] { 1, 2, 3 })
                foreach (var slip in new[] { 1, 2 })
                    rows.Add(Measure(run, v, Pair.Spec(run, v, slip, null) with { EntryDelayBars = delay }, "base", $"delay{delay}", null, "", out _, out _));
        }
        Console.WriteLine($"(C1) {rows.Count} Zeilen");

        // verpasste Fills: zufällige Signalmenge je Wiederholung (gleiche Menge für P0 und P1 derselben Wiederholung)
        var miss = new StringBuilder("rep,frac,variant,slip,trades,net,fair_pass60,fair_lost60\n");
        var ids = run.Signals.Select(s => s.Id).ToList();
        foreach (var frac in new[] { 0.10, 0.20 })
        {
            var rng = new Random(13122026 + (int)(frac * 100));
            for (int rep = 0; rep < 100; rep++)
            {
                var drop = ids.Where(_ => rng.NextDouble() < frac).ToList();
                foreach (var vk in new[] { "P0", "P1" })
                    foreach (var slip in new[] { 1, 2 })
                    {
                        var v = vP[vk]; var spec = Pair.Spec(run, v, slip, null) with { ExcludeSignals = drop };
                        var (_, taken) = Pair.Decide(run, v, spec);
                        var acc = Pair.Accounts(run, v, spec, "base", out _);
                        var f = acc.Where(a => a.Fair60 && a.Horizon == 60).ToList();
                        miss.Append(string.Join(",", rep, frac.ToString(Inv), vk, slip, taken.Count, taken.Sum(t => t.Lt.Net1).ToString(Inv), f.Count(a => a.Status == "passed"), f.Count(a => a.Status == "lost"))).Append('\n');
                    }
            }
        }
        Console.WriteLine("(C2) verpasste Fills fertig");

        // adverse Ausführung in unvollständigen Sessions: Trades dieser Sessions als voller Stop (R + Kosten) – nur 1-MNQ-Netto
        var thin = run.Data.Sessions.Where(s => s.Bars.Count < (s.W.EndUtc - s.W.StartUtc).TotalMinutes - 5).Select(s => (s.Day, s.W.Key)).ToHashSet();
        var adverse = new List<object>();
        foreach (var vk in new[] { "P0", "P1" })
            foreach (var slip in new[] { 1, 2 })
            {
                var v = vP[vk]; var (_, taken) = Pair.Decide(run, v, Pair.Spec(run, v, slip, null));
                decimal cost = 2m * 0.5m + 2m * slip * run.Instrument.TickSize * run.Instrument.PointValue;
                var hit = taken.Where(t => thin.Contains((t.Lt.Day, t.Lt.Session))).ToList();
                decimal net = taken.Sum(t => t.Lt.Net1) - hit.Sum(t => t.Lt.Net1) + hit.Sum(t => -(t.Lt.RPoints * run.Instrument.PointValue + cost));
                adverse.Add(new { id = $"{vk}|{slip}|base|adverse_gap", variant = vk, slip, affectedTrades = hit.Count, affectedNet = hit.Sum(t => t.Lt.Net1), netAdverse = net, netRef = taken.Sum(t => t.Lt.Net1) });
            }

        // Tagesreihen (1 MNQ, base) aller Varianten für die Python-Statistik
        var daily = new StringBuilder("day," + string.Join(",", Pair.Variants.SelectMany(v => new[] { $"{v.Key}_1", $"{v.Key}_2" })) + "\n");
        var series = new Dictionary<string, Dictionary<string, decimal>>();
        foreach (var v in Pair.Variants) foreach (var slip in new[] { 1, 2 })
            {
                var (_, taken) = Pair.Decide(run, v, Pair.Spec(run, v, slip, null));
                series[$"{v.Key}_{slip}"] = taken.GroupBy(t => t.Lt.Day).ToDictionary(g => g.Key, g => g.Sum(t => t.Lt.Net1));
            }
        foreach (var d in days)
            daily.Append(d).Append(',').Append(string.Join(",", series.Keys.Select(k => series[k].GetValueOrDefault(d).ToString(Inv)))).Append('\n');

        var sb = new StringBuilder("id,variant,slip,stress,exec,trades,net_usd_1c,max_dd_usd_1c,fair_n,fair_pass60,fair_lost60,fair_blocked60,all_pass30,all_pass60,new_pass_vs_p0,lost_pass_vs_p0,note\n");
        foreach (var r in rows)
            sb.Append(string.Join(",", r.Id, r.Variant, r.Slip, r.Stress, r.Exec, r.Trades, r.Net.ToString("0.00", Inv), r.MaxDd.ToString("0.00", Inv), r.FairN, r.FairPass, r.FairLost,
                r.FairBlocked, r.AllPass30, r.AllPass60, r.NewPass, r.LostPass, r.Note)).Append('\n');
        var runs = Path.Combine(AlphaHome.Runs(home), "ALPHA3-ROBUST-01"); Directory.CreateDirectory(runs);
        foreach (var dir in new[] { outDir, runs }.Distinct())
        {
            File.WriteAllText(Path.Combine(dir, "robustness.csv"), sb.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "robust_accounts.csv"), accOut.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "missed_fills.csv"), miss.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "daily.csv"), daily.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "adverse_gap.json"), JsonSerializer.Serialize(new { thinSessions = thin.Select(x => $"{x.Day} {x.Key}").OrderBy(x => x), adverse }, json), new UTF8Encoding(false));
        }
        return 0;
    }
}
