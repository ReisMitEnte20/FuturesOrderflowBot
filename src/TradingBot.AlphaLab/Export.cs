using System.Globalization;
using System.Text;
using System.Text.Json;
using TradingBot.Alpha;
using TradingBot.Application.Strategies.Research;

namespace TradingBot.AlphaLab;

/// <summary>
/// Referenzteil des Research-Exports (docs/alpha/RESEARCH_EXPORT.md): Signale, NY-POC-Level, Kandidaten, sequenzierte Trades und Lucid-Konten aus der
/// C#-Engine als CSV (UTF-8, Punkt als Dezimaltrenner, Zeiten ISO-8601 UTC). Rohdaten (Kerzen, Footprints) baut scripts/alpha/build_research_export.py.
/// Keine Konto-, Zugangs- oder Personendaten.
/// </summary>
public static class Export
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string Q(string? s) => s is null ? "" : s.Contains(',') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    private static string D(decimal? d) => d?.ToString(Inv) ?? "";
    private static string T(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv);

    public static void Run(AlphaRunner run, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var data = run.Data; var inst = run.Instrument;
        // Signale
        var sigs = AlphaSignals.Cached(data, inst.TickSize, Path.Combine(outDir, "..", "_cache"));
        var sb = new StringBuilder("signal_id,kind,session,day,long,decided_at_utc,ref_price,struct_stop,atr14,reason\n");
        foreach (var s in sigs) sb.Append($"{s.Id},{s.Kind},{s.Session},{s.Day},{(s.Long ? 1 : 0)},{T(s.DecidedAt)},{D(s.RefPrice)},{D(s.StructStop)},{D(s.Atr14)},{Q(s.Reason)}\n");
        File.WriteAllText(Path.Combine(outDir, "signals_reference.csv"), sb.ToString());

        // Sessions + NY-POC-Level je Session (Vortagsprofil der New-York-Session)
        var byKey = data.Sessions.Select((s, i) => (s, i)).ToDictionary(x => (x.s.Key, x.s.W.Day), x => x.i);
        var prof = new Dictionary<int, PoiSessionData?>();
        PoiSessionData? Profile(int? i)
        {
            if (i is not { } ix) return null;
            if (prof.TryGetValue(ix, out var p)) return p;
            var s = data.Sessions[ix]; var map = data.Footprint(s);
            return prof[ix] = Br0Core.Profile(s.W, s.Bars, s.Bars.Select(b => map.TryGetValue(b.OpenTime, out var m) ? m : null));
        }
        var lv = new StringBuilder("session_id,session,day,start_utc,end_utc,close_out_utc,bars,prev_weekday,ny_poc_lower,ny_poc_upper,ny_poc_source,ny_poc_missing,data_gap_day\n");
        foreach (var (s, i) in data.Sessions.Select((s, i) => (s, i)))
        {
            var pd = NyPocReactionV1.PreviousWeekday(s.W.Day);
            int? Find(string k) => byKey.TryGetValue((k, pd), out var ix) ? ix : null;
            var (lvl, missing) = Br0Core.NyPoc(Profile(Find("London")), Profile(Find("NewYork")), inst.TickSize);
            lv.Append($"{s.W.Id},{s.Key},{s.Day},{T(s.W.StartUtc)},{T(s.W.EndUtc)},{T(s.W.CloseOutUtc)},{s.Bars.Count},{pd:yyyy-MM-dd},{D(lvl?.Lower)},{D(lvl?.Upper)},{Q(lvl?.Profile)},{Q(missing)},{(data.GapDays.Contains(s.Day) ? 1 : 0)}\n");
        }
        File.WriteAllText(Path.Combine(outDir, "sessions_levels.csv"), lv.ToString());

        // Kandidaten und sequenzierte Trades
        const string th = "signal_id,kind,session,day,long,entry_utc,exit_utc,entry,stop,target,exit,exit_reason,net_usd_1c,fees_usd_1c,r_points,mfe_points,mae_points,open_sure_points,open_max_points,ambiguous\n";
        string Row(AlphaTrade t) => $"{t.Signal.Id},{t.Lt.Kind},{t.Lt.Session},{t.Lt.Day},{(t.Lt.Long ? 1 : 0)},{T(t.Lt.EntryUtc)},{T(t.Lt.ExitUtc)},{D(t.Lt.Entry)},{D(t.Lt.Stop)},{D(t.Lt.Target)},{D(t.Lt.Exit)},{t.Lt.ExitReason},{D(t.Lt.Net1)},{D(t.Lt.Fees1)},{D(t.Lt.RPoints)},{D(t.MfePoints)},{D(t.MaePoints)},{D(t.Lt.OpenSurePoints)},{D(t.Lt.OpenMaxPoints)},{(t.Lt.Ambiguous ? 1 : 0)}\n";
        foreach (var slip in new[] { 1, 2 })
        {
            var (c, _, _) = run.Candidates(new AlphaSpec { Strategy = "br0", FeePerSide = inst.LucidFeePerSide, SlipTicks = slip });
            File.WriteAllText(Path.Combine(outDir, $"candidates_br0_fee050_slip{slip}.csv"), th + string.Concat(c.Select(Row)));
        }
        var summary = new List<object>();
        foreach (var (name, spec) in new[]
        {
            ("trades_v1_fee039_slip1", new AlphaSpec { Strategy = "v1", FeePerSide = inst.BrokerFeePerSide, SlipTicks = 1 }),
            ("trades_v1_fee050_slip1", new AlphaSpec { Strategy = "v1", FeePerSide = inst.LucidFeePerSide, SlipTicks = 1 }),
            ("trades_br0_fee050_slip1", new AlphaSpec { Strategy = "br0", FeePerSide = inst.LucidFeePerSide, SlipTicks = 1 }),
            ("trades_br0_fee050_slip2", new AlphaSpec { Strategy = "br0", FeePerSide = inst.LucidFeePerSide, SlipTicks = 2 }),
        })
        {
            var (cands, _, _) = run.Candidates(spec);
            var r = run.Run(spec);
            var ids = r.Trades.Select(t => t.SignalId).ToHashSet();
            File.WriteAllText(Path.Combine(outDir, name + ".csv"), th + string.Concat(cands.Where(t => ids.Contains(t.Signal.Id)).OrderBy(t => t.Lt.EntryUtc).Select(Row)));
            summary.Add(new { file = name + ".csv", spec = spec, trades = r.Stats.Trades, net_usd = r.Stats.Net, profit_factor = r.Stats.ProfitFactor, max_drawdown_usd = r.Stats.MaxDrawdown, hash = r.Hash });
        }

        // Lucid-Konten (LucidFlex 50K, 3 MNQ fest, 1 Tick) – B/R0 und NY POC V1
        var acc = new StringBuilder("model,start,fair60,observed_to,status_d7,status_d14,status_d21,status_d30,status_d45,status_d60,status_d90,pass_day,pass_cal_days,lost_day,lost_cal_days,block_reason,profit_end_usd,best_day_usd,trades,funded,first_payout_day,payout_trader_usd_60d\n");
        foreach (var (key, fam) in new[] { ("B-R0", "br0"), ("A-R0", "v1") })
        {
            var r = run.Run(new AlphaSpec { Strategy = fam, Contracts = 3, FeePerSide = inst.LucidFeePerSide, SlipTicks = 1, Lucid = "Flex" }, false);
            foreach (var a in r.Lucid!.Accounts)
                acc.Append($"{key},{a.Start},{(a.Fair60 ? 1 : 0)},{a.ObservedTo},{string.Join(",", AlphaLucid.Horizons.Select(h => Q(a.Status[h.ToString(Inv)])))},{a.PassDay},{a.PassCal},{a.LostDay},{a.LostCal},{Q(a.BlockReason)},{D(a.ProfitEnd)},{D(a.BestDayEnd)},{a.Trades},{Q(a.Funded)},{a.FirstPayoutDay},{D(a.PayoutTrader60)}\n");
            summary.Add(new { file = "lucid_accounts_flex_3mnq.csv", model = key, counts = r.Lucid.Counts });
        }
        File.WriteAllText(Path.Combine(outDir, "lucid_accounts_flex_3mnq.csv"), acc.ToString());

        // Strategieparameter
        var p = new
        {
            strategy_id = Br0Core.StrategyId, name = Br0Core.Name, version = Br0Core.Version, contracts = Br0Core.Contracts, target_r = Br0Core.TargetR, zone_grid_ticks = Br0Core.ZoneGridTicks,
            rules = Br0Core.Rules, tick_size = inst.TickSize, point_value = inst.PointValue, tick_value = inst.TickValue, broker_fee_per_side_usd = inst.BrokerFeePerSide,
            lucid_fee_per_side_usd = inst.LucidFeePerSide, planned_slippage_ticks = 1, close_out_minutes_before_end = 5, data_version = data.Version, engine = AlphaHash.EngineVersion,
            signal_version = AlphaSignals.Version, sim_model = AlphaHash.SimModel, data_gap_days = data.GapDays,
        };
        var json = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(Path.Combine(outDir, "strategy_params.json"), JsonSerializer.Serialize(p, json));
        File.WriteAllText(Path.Combine(outDir, "reference_summary.json"), JsonSerializer.Serialize(summary, json));
        Console.WriteLine($"Export-Referenz: {outDir}");
    }
}
