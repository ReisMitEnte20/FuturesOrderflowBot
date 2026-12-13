using System.Text.Json;
using TradingBot.Application.Strategies.Research;
using TradingBot.Backtesting.Ohlc;
using TradingBot.Backtesting.PropFirm;

namespace TradingBot.DevDashboard.Services.Research;

// Neue Mechanismen M1–M3 (docs/AMT_IDEAS_REGISTER.md, config/propfirms/lucid-amt.json): Stufe 1 einzeln bei 1 MNQ gegen die Kontrolle c,
// Stufe 2 auf dem gemeinsamen Konto innerhalb von E60 (dieselben 165 Starts) gegen B/R0. Gleiche Kosten, gleicher Ausstieg R2T30. Nur Simulation.

public sealed record AmtAccountModel(string Key, string[] Kinds);
public sealed record AmtM1(decimal InventoryMin, int FirstBars, int LastBar);
public sealed record AmtM2(decimal BandSigma, int MaxBarsOutside);
public sealed record AmtM3(int Lookback, int RangeBars, decimal RangeFactor, int MaxBarsAfter, int GridTicks);
public sealed record AmtConfigFile(string Id, string FrozenAt, string Note, int[] SlipTicks, int MinBarIndex, int LastEntryBeforeCloseOutMin, int MaxEntriesPerSession,
    AmtM1 M1, AmtM2 M2, AmtM3 M3, string TestFrom, int TopDaysOut, List<AmtAccountModel> AccountModels, string Reference);

public sealed partial class OrderflowV2Service
{
    public async Task<E60Run> RunAmtAsync(CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) throw new InvalidOperationException("Es läuft bereits ein V2-/Lucid-Lauf.");
        try { return await Task.Run(() => RunAmtCore(ct), ct); }
        finally { _one.Release(); }
    }

    private AmtConfigFile LoadAmtConfig() => JsonSerializer.Deserialize<AmtConfigFile>(File.ReadAllText(Path.Combine(RepoRoot, "config", "propfirms", "lucid-amt.json")), CfgJson)
        ?? throw new InvalidOperationException("Konfiguration lucid-amt.json leer.");

    private E60Run RunAmtCore(CancellationToken ct)
    {
        var cf = LoadAmtConfig();
        var e60 = LoadE60Config();
        var src = GetE30(e60.SourceRun) ?? throw new InvalidOperationException($"Gespeicherter Lauf {e60.SourceRun} fehlt.");
        decimal tick = src.TickSize, pv = src.PointValue, fee = src.Config.FeePerSideUsd;
        var opt = new AmtOptions(cf.MinBarIndex, cf.LastEntryBeforeCloseOutMin, cf.M1.InventoryMin, cf.M1.FirstBars, cf.M1.LastBar, cf.M2.BandSigma, cf.M2.MaxBarsOutside,
            cf.M3.Lookback, cf.M3.RangeBars, cf.M3.RangeFactor, cf.M3.MaxBarsAfter, cf.M3.GridTicks);

        // ---------------- Sessions mit Footprint; London-Wert je Tag für das NY-Inventar
        var all = Sessions("MNQ");
        var amt = new AmtSession[all.Count]; var fpOk = new bool[all.Count];
        var london = new Dictionary<string, (decimal Vwap, decimal Range)?>();
        for (int i = 0; i < all.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var s = all[i]; var m = Footprint(s);
            fpOk[i] = m.Count > 0;
            var delta = s.Bars.Select(b => m.TryGetValue(b.OpenTime, out var f) ? f.Ask - f.Bid : (decimal?)null).ToList();
            var lv = s.Bars.Select(b => m.TryGetValue(b.OpenTime, out var f) ? (IReadOnlyList<(decimal, decimal, decimal)>)f.Levels.Select(x => (x.Price, x.Bid, x.Ask)).ToList() : null).ToList();
            amt[i] = new AmtSession(s.Bars, delta, lv, s.W.CloseOutUtc, s.W.Key == "NewYork", null, null);
            if (s.W.Key == "London") london[DayOf(s)] = fpOk[i] ? AuctionIdeas.LondonValue(s.Bars, lv) : null;
        }
        int nyNoLondon = 0;
        for (int i = 0; i < all.Count; i++)
            if (amt[i].IsNewYork)
            {
                if (london.GetValueOrDefault(DayOf(all[i])) is { } lw) amt[i] = amt[i] with { LondonVwap = lw.Vwap, LondonRange = lw.Range };
                else nyNoLondon++;
            }

        // ---------------- Rohsignale + Prüfung auf Zukunftswissen (gleiche Entscheidung mit Kerzen nur bis zur Signalkerze)
        var raw = AuctionIdeas.Configs.ToDictionary(c => c, _ => new List<(int S, AmtSignal G)>());
        int laChecked = 0, laBad = 0;
        for (int i = 0; i < all.Count; i++)
        {
            if (!fpOk[i]) continue;
            foreach (var c in AuctionIdeas.Configs)
                foreach (var g in AuctionIdeas.Detect(c, amt[i], tick, opt))
                {
                    raw[c].Add((i, g));
                    int n = g.Bar + 1;
                    var cut = amt[i] with { Bars = amt[i].Bars.Take(n).ToList(), Delta = amt[i].Delta.Take(n).ToList(), Levels = amt[i].Levels.Take(n).ToList() };
                    laChecked++;
                    if (!AuctionIdeas.Detect(c, cut, tick, opt).Any(x => x.Bar == g.Bar && x.Long == g.Long && x.Stop == g.Stop)) laBad++;
                }
        }
        var checks = new List<L21Check>
        {
            new("Kein Zukunftswissen: jedes Signal entsteht identisch mit Kerzen nur bis zur Signalkerze", $"{laChecked} von {laChecked}", $"{laChecked - laBad} von {laChecked}", laBad == 0),
        };

        // ---------------- Kandidaten je Slippage (eine Position je Konfiguration, höchstens n Einstiege je Session, R2T30, 1 MNQ)
        var stage1 = new List<NaStat>();
        var cands = new Dictionary<int, Dictionary<string, List<LtTrade>>>();
        var skipWhy = new Dictionary<string, int>();
        var nySessions = all.Count(s => s.W.Key == "NewYork");
        foreach (var slip in cf.SlipTicks)
        {
            var srcC = JsonSerializer.Deserialize<Dictionary<string, List<LtTrade>>>(File.ReadAllText(Path.Combine(E30Dir, e60.SourceRun, $"cands.{slip}.json")), Json)!;
            var v1Days = srcC["V1"].Select(t => t.Day).ToHashSet();
            var sim = new OrderflowV2Simulator(tick, pv, fee, slip);
            var c = new Dictionary<string, List<LtTrade>>();
            for (int q = 0; q < AuctionIdeas.Configs.Length; q++)
            {
                var cfg = AuctionIdeas.Configs[q]; var l = new List<LtTrade>();
                foreach (var grp in raw[cfg].GroupBy(x => x.S))
                {
                    var s = all[grp.Key]; var ix = OrderflowV2Simulator.Index(s.Bars);
                    DateTimeOffset busy = DateTimeOffset.MinValue; int n = 0, k = 0;
                    foreach (var (_, g) in grp.OrderBy(x => x.G.Bar))
                    {
                        k++;
                        if (n >= cf.MaxEntriesPerSession) break;
                        if (g.DecidedAt < busy) continue;
                        int id = 2_000_000 + q * 100_000 + grp.Key * 100 + Math.Min(k, 99);
                        var e = new V2SimEntry(id, g.Long, g.Stop, null, g.DecidedAt, g.RefPrice, DayOf(s), true, cfg);
                        var t = sim.Simulate(s.Bars, ix.TryGetValue(e.DecidedAt, out var kk) ? kk : -1, s.W.CloseOutUtc, e, V2Exit.R2T30, 1, out var why);
                        if (t is null) { if (slip == 1) skipWhy[cfg + ": " + (why ?? "kein Trade")] = skipWhy.GetValueOrDefault(cfg + ": " + (why ?? "kein Trade")) + 1; continue; }
                        l.Add(ToLt(t, DayOf(s), s.W.Key, cfg, g.RefPrice, g.Stop)); busy = t.ExitUtc; n++;
                    }
                }
                c[cfg] = l;
                int evalSessions = cfg.StartsWith("M1", StringComparison.Ordinal) ? nySessions : all.Count;
                stage1.Add(NaStatOf(cfg, slip, l, evalSessions, all.Count(x => !fpOk[all.IndexOf(x)]), v1Days, cf.TestFrom, cf.TopDaysOut));
            }
            cands[slip] = c;
        }

        // ---------------- Stufe 1: Gate je Idee (Hauptvariante a gegen Kontrolle c)
        NaStat S(string v, int slip) => stage1.First(x => x.Variant == v && x.Slip == slip);
        var gate = new List<L21Check>(); var ideaPass = new Dictionary<string, bool>();
        foreach (var idea in AuctionIdeas.Ideas)
        {
            var items = new List<L21Check>();
            foreach (var slip in cf.SlipTicks)
            {
                var a = S(idea + "a", slip); var cc = S(idea + "c", slip);
                items.Add(new($"{idea}a: Netto je Trade > 0 ({slip} Tick)", "> 0", $"{a.NetPerSignal:0.00} USD ({a.Signals} Trades)", a.Signals > 0 && a.NetPerSignal > 0));
                items.Add(new($"{idea}a: Netto > Kontrolle {idea}c ({slip} Tick)", $"> {cc.Net:0}", $"{a.Net:0}", a.Net > cc.Net));
                items.Add(new($"{idea}a: Netto ohne die {cf.TopDaysOut} besten Tage > 0 ({slip} Tick)", "> 0", $"{a.NetWithoutTop:0}", a.NetWithoutTop > 0));
                items.Add(new($"{idea}a: beide Zeitblöcke > 0 ({slip} Tick)", "vor / ab " + cf.TestFrom, $"{a.NetBefore:0} / {a.NetFrom:0}", a.NetBefore > 0 && a.NetFrom > 0));
            }
            ideaPass[idea] = items.All(x => x.Ok);
            gate.AddRange(items);
        }

        // ---------------- Stufe 2: gemeinsames Konto (E60 mit Zusatzmodellen), immer gerechnet, nur bei bestandenem Gate verwertbar
        static string IdeaOf(AmtAccountModel m) => m.Kinds.First(k => k.StartsWith('M'))[..2];
        string Name(string idea) => idea switch { "M1" => "London-Inventar", "M2" => "VWAP-Band-Rückkehr", _ => "POC-Wanderung" };
        var models = cf.AccountModels.Select(m => new E60Model(m.Key, (m.Kinds.Contains("V1") ? "NY-POC + Eröffnungs-Pullback + " : "") + Name(IdeaOf(m)) + " · 3 MNQ fest",
            m.Key.Replace('-', '/'), m.Kinds, "R0", 3, 0m, true)).ToList();
        var extraCands = cands.ToDictionary(kv => kv.Key, kv => kv.Value.Where(x => x.Key.EndsWith('a')).ToDictionary(x => x.Key, x => x.Value));
        var study = new Dictionary<string, object>
        {
            ["kind"] = "AMT", ["config"] = cf, ["stage1"] = stage1, ["gate1"] = gate, ["ideaPass"] = ideaPass, ["checks"] = checks,
            ["skips"] = skipWhy.OrderByDescending(kv => kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value), ["nyWithoutLondon"] = nyNoLondon,
        };
        var run = RunE60Core((models, extraCands, study), ct);

        // ---------------- Paarvergleich gegen B/R0 (Tage 14/30/45/60, alle + fair60, 1/2 Ticks)
        var pairs = new List<NaPair>();
        foreach (var m in cf.AccountModels)
            foreach (var slip in cf.SlipTicks)
                foreach (var view in E60Views)
                    foreach (var h in run.Config.Stichtage)
                    {
                        string hk = h.ToString(Inv);
                        var a = run.Accounts[$"{cf.Reference}|{slip}"].ToDictionary(x => x.Start);
                        var l = run.Accounts[$"{m.Key}|{slip}"].Where(x => view == "alle" || x.Fair60).ToList();
                        var add = l.Where(x => x.Status[hk] == SPassed && a[x.Start].Status[hk] != SPassed).ToList();
                        var lost = l.Where(x => x.Status[hk] != SPassed && a[x.Start].Status[hk] == SPassed).ToList();
                        var top = Count(add.Select(x => x.DecisiveDay));
                        pairs.Add(new NaPair(m.Key + " vs " + cf.Reference, slip, view, h, l.Count(x => a[x.Start].Status[hk] == SPassed), l.Count(x => x.Status[hk] == SPassed),
                            l.Count(x => a[x.Start].Status[hk] == SLost), l.Count(x => x.Status[hk] == SLost), l.Count(x => a[x.Start].Status[hk] == SBlocked),
                            l.Count(x => x.Status[hk] == SBlocked), add.Count, lost.Count, top.Count, top.Take(5).ToList(), add.Select(x => x.Start).ToList(), lost.Select(x => x.Start).ToList()));
                    }
        var sel = new List<L21Check>();
        foreach (var m in cf.AccountModels)
            foreach (var slip in cf.SlipTicks)
                foreach (var view in E60Views)
                {
                    var p = pairs.First(x => x.Model == m.Key + " vs " + cf.Reference && x.Slip == slip && x.View == view && x.H == 60);
                    sel.Add(new($"{m.Key}: mehr 60-Tage-Pässe als {cf.Reference}, nicht mehr verloren/blockiert ({slip} Tick, {view})",
                        $"> {p.PassRef}, ≤ {p.LostRef} verloren, ≤ {p.BlockedRef} blockiert", $"{p.PassNew}, {p.LostNew} verloren, {p.BlockedNew} blockiert",
                        p.PassNew > p.PassRef && p.LostNew <= p.LostRef && p.BlockedNew <= p.BlockedRef));
                    if (view == "alle")
                        sel.Add(new($"{m.Key}: Zusatzpässe von ≥ 3 verschiedenen entscheidenden Tagen ({slip} Tick)", "≥ 3", $"{p.DistinctDays} Tage", p.AddPass == 0 || p.DistinctDays >= 3));
                }
        var accepted = cf.AccountModels.Where(m => ideaPass[IdeaOf(m)] && sel.Where(x => x.Name.StartsWith(m.Key + ":", StringComparison.Ordinal)).All(x => x.Ok)).Select(m => m.Key).ToList();
        study["pairs"] = pairs; study["selection"] = sel; study["accepted"] = accepted;
        study["decision"] = accepted.Count > 0 ? "Kandidat(en): " + string.Join(", ", accepted) + " – nur beobachten, B/R0 bleibt im Demo" : "verwerfen – B/R0 bleibt";
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var final = run with { Study = study.ToDictionary(kv => kv.Key, kv => (object)JsonSerializer.SerializeToElement(kv.Value, web)) };
        File.WriteAllText(Path.Combine(E60Dir, run.RunId, "summary.json"), JsonSerializer.Serialize(final, Json));
        File.Copy(Path.Combine(RepoRoot, "config", "propfirms", "lucid-amt.json"), Path.Combine(E60Dir, run.RunId, "amt.frozen.json"), true);
        var reg = Path.Combine(RepoRoot, "docs", "AMT_IDEAS_REGISTER.md");
        if (File.Exists(reg)) File.Copy(reg, Path.Combine(E60Dir, run.RunId, "register.frozen.md"), true);
        return final;
    }
}
