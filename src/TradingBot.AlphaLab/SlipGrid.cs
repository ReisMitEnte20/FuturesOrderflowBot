using System.Globalization;
using System.Text;
using System.Text.Json;
using TradingBot.Alpha;

namespace TradingBot.AlphaLab;

/// <summary>
/// ALPHA IV Phase 2: P0 (B/R0) und P1 (B/R0 nur Short, Richtungsfilter VOR Tagesregel und Positionslogik = echte chronologische
/// Neusimulation, wie ALPHA2-PAIR-01) mit 1, 2 und 3 Ticks Slippage. Schreibt je Variante/Slippage die genommenen Trades mit allen
/// Spalten des Referenzexports plus eine Zusammenfassung mit Gegenprüfung gegen die Engine (run.Run). Nur Simulation auf gespeicherten
/// Forschungsdaten, Ausgabe nur in den privaten Forschungsordner.
/// </summary>
public static class SlipGrid
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string D(decimal? d) => d?.ToString(Inv) ?? "";
    private static string T(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv);

    /// <summary>
    /// H4-E04 (Charge 3): Value Area 70 % / POC der New-York-Session des vorherigen Wochentags (Original-1m-Footprint, gleiche Profilquelle wie V1)
    /// je Session als CSV. Kein Volumen aus OHLC; fehlt der Footprint, bleibt die Zeile leer.
    /// </summary>
    public static void Levels(AlphaRunner run, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var data = run.Data;
        var byKey = data.Sessions.Select((s, i) => (s, i)).ToDictionary(x => (x.s.Key, x.s.W.Day), x => x.i);
        var sb = new StringBuilder("session,day,prev_ny_day,vah,poc,val,missing\n");
        foreach (var s in data.Sessions)
        {
            var pd = TradingBot.Application.Strategies.Research.NyPocReactionV1.PreviousWeekday(s.W.Day);
            string miss = "";
            decimal? vah = null, poc = null, val = null;
            if (!byKey.TryGetValue(("NewYork", pd), out var ix)) miss = "Vortags-NY-Session fehlt";
            else
            {
                var ns = data.Sessions[ix]; var map = data.Footprint(ns);
                var prof = TradingBot.Application.Strategies.Research.Br0Core.Profile(ns.W, ns.Bars, ns.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null));
                if (prof?.VolumeByPrice is not { Count: > 0 } vbp) miss = "kein Footprint";
                else { var p = TradingBot.Application.MarketState.SessionContext.Profile(vbp); vah = p.Vah; poc = p.Poc; val = p.Val; }
            }
            sb.Append($"{s.Key},{s.Day},{pd:yyyy-MM-dd},{D(vah)},{D(poc)},{D(val)},{miss}\n");
        }
        File.WriteAllText(Path.Combine(outDir, "va_levels_prev_ny.csv"), sb.ToString());
        Console.WriteLine($"VA-Level geschrieben: {data.Sessions.Count} Sessions");
    }

    public static int Run(AlphaRunner run, string outDir, JsonSerializerOptions json)
    {
        Directory.CreateDirectory(outDir);
        const string th = "signal_id,kind,session,day,long,entry_utc,exit_utc,entry,stop,target,exit,exit_reason,net_usd_1c,fees_usd_1c,r_points,mfe_points,mae_points,open_sure_points,open_max_points,ambiguous\n";
        string Row(AlphaTrade t) => $"{t.Signal.Id},{t.Lt.Kind},{t.Lt.Session},{t.Lt.Day},{(t.Lt.Long ? 1 : 0)},{T(t.Lt.EntryUtc)},{T(t.Lt.ExitUtc)},{D(t.Lt.Entry)},{D(t.Lt.Stop)},{D(t.Lt.Target)},{D(t.Lt.Exit)},{t.Lt.ExitReason},{D(t.Lt.Net1)},{D(t.Lt.Fees1)},{D(t.Lt.RPoints)},{D(t.MfePoints)},{D(t.MaePoints)},{D(t.Lt.OpenSurePoints)},{D(t.Lt.OpenMaxPoints)},{(t.Lt.Ambiguous ? 1 : 0)}\n";
        var summary = new List<object>(); var problems = new List<string>();
        foreach (var v in Pair.Variants.Where(x => x.Key is "P0" or "P1"))
        foreach (var slip in new[] { 1, 2, 3 })
        {
            var spec = Pair.Spec(run, v, slip, null);
            var (rows, taken) = Pair.Decide(run, v, spec);
            var engine = run.Run(spec);
            var net = taken.Sum(t => t.Lt.Net1);
            if (engine.Stats.Trades != taken.Count) problems.Add($"{v.Key}/{slip}: Engine {engine.Stats.Trades} Trades vs. Entscheidungen {taken.Count}");
            if (engine.Stats.Net != net) problems.Add($"{v.Key}/{slip}: Engine {engine.Stats.Net} vs. Entscheidungen {net}");
            var name = $"trades_{v.Key.ToLowerInvariant()}_fee050_slip{slip}.csv";
            File.WriteAllText(Path.Combine(outDir, name), th + string.Concat(taken.OrderBy(t => t.Lt.EntryUtc).Select(Row)));
            summary.Add(new
            {
                variant = v.Key, slip, file = name, trades = taken.Count, net_usd = net, engine_trades = engine.Stats.Trades, engine_net = engine.Stats.Net,
                profit_factor = engine.Stats.ProfitFactor, max_drawdown_usd = engine.Stats.MaxDrawdown, hash = engine.Hash,
                skipped = rows.Where(r => r.Decision != "taken").GroupBy(r => r.Reason).ToDictionary(g => g.Key, g => g.Count()),
            });
        }
        File.WriteAllText(Path.Combine(outDir, "slipgrid_summary.json"), JsonSerializer.Serialize(new { engine = AlphaHash.EngineVersion, summary, problems }, json));
        foreach (dynamic s in summary) Console.WriteLine($"{s.variant} {s.slip} Tick(s): {s.trades} Trades, Netto {s.net_usd} (Engine {s.engine_trades}/{s.engine_net})");
        foreach (var p in problems) Console.WriteLine("ABWEICHUNG " + p);
        return problems.Count == 0 ? 0 : 1;
    }
}
